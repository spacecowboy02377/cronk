using System.Diagnostics;
using Cronk.Core;
using Cronk.Core.Art;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// One prop plate to draw: <see cref="Source"/> of its clip's <see cref="Sheet"/>, upright into
/// <see cref="Placement"/> in the actor's 194-point square (y up). The sheet is shared and owned by
/// <see cref="PropArt"/>: don't dispose it.
/// </summary>
internal sealed record PropPlate(SKImage Sheet, SKRect Source, RectD Placement);

/// <summary>
/// The lit 3D props he holds, one WebP sheet of plates per clip (Sources/PropArt.swift). Sheets are premultiplied
/// once as they load; the two most recently used are cached, and the two most recently drawn are pinned past
/// that so preloading the next beats never evicts a sheet mid-clip.
/// </summary>
/// <remarks>
/// <see cref="Frame"/> belongs to the UI thread (it moves the pins); draw the plate it returns before the next
/// call, which may let an unpinned sheet go. <see cref="Has"/>, <see cref="Prepare"/> and <see cref="DrawBerry"/>
/// are safe from any thread drawing on its own canvas, but <see cref="Dispose"/> (UI thread) frees the berry and
/// the sheets: stop drawing first. A sheet still loading in the background when it runs is let go as it lands.
/// </remarks>
internal sealed class PropArt : IDisposable
{
    private const int CacheLimit = 2, PinLimit = 2;                 // Sources/PropArt.swift:29, 68

    private readonly string _folder;
    private readonly PropIndex _index;
    private readonly SKImage _berry;
    private readonly object _cacheGate = new(), _loaderGate = new();
    private readonly LinkedList<(string Name, SKImage Sheet)> _cache = new();   // most recently used first
    private readonly HashSet<string> _pending = [];
    private readonly List<SKImage> _retired = [];
    private List<(string Name, SKImage Sheet)> _pinned = [];
    private bool _disposed;                                             // guarded by _cacheGate

    /// <summary>Reads props/index.json and props/berry.png; throws for missing or broken art (Sources/PropArt.swift:16-30).</summary>
    public PropArt(string propsFolder)
    {
        _folder = propsFolder;
        _index = PropIndex.Load(propsFolder);
        _berry = ImageFiles.DecodeImage(Path.Combine(propsFolder, BerrySheet.FileName));
        if (_berry.Width != BerrySheet.Side || _berry.Height != BerrySheet.Side)
        {
            _berry.Dispose();
            throw new InvalidDataException($"{Path.Combine(propsFolder, BerrySheet.FileName)} isn't {BerrySheet.Side}×{BerrySheet.Side}");
        }
    }

    /// <summary>Whether the clip has prop plates (Sources/PropArt.swift:63).</summary>
    public bool Has(string name) => _index.Has(name);

    /// <summary>Starts loading the clip's sheet in the background unless it is cached (Sources/PropArt.swift:72-75).</summary>
    public void Prepare(string name)
    {
        lock (_cacheGate)
        {
            if (_disposed || !Has(name) || _cache.Any(entry => entry.Name == name) || !_pending.Add(name)) return;
        }
        Task.Run(() =>
        {
            try { Load(name); }
            catch (ObjectDisposedException) { }                         // let go while it loaded
            catch (Exception e) when (e is IOException or InvalidDataException or ArtMissingException or UnauthorizedAccessException)
            {
                Trace.WriteLine($"Cronk: couldn't preload the props of {name}: {e.Message}");
            }
            finally
            {
                lock (_cacheGate) _pending.Remove(name);
            }
        });
    }

    /// <summary>
    /// The clip's plate at a frame and where it goes in the 194 square, or null when there is none to draw
    /// (Sources/PropArt.swift:77-87). <paramref name="bodyPixels"/> is the clip's side. UI thread.
    /// </summary>
    public PropPlate? Frame(string name, int index, int bodyPixels)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
        if (_index.Tile(name, index) is not { } tile || Drawing(name) is not { } sheet) return null;
        // Core Graphics crops to the part of the rect inside the image.
        var source = SKRectI.Intersect(SKRectI.Create(tile.X, tile.Y, tile.Width, tile.Height), SKRectI.Create(sheet.Width, sheet.Height));
        if (source.IsEmpty) return null;
        return new PropPlate(sheet, source, tile.Placement(bodyPixels));
    }

    /// <summary>Draws a plate upright at its placement on a y-up canvas (Sources/IdleStage.swift:137-138).</summary>
    public static void DrawPlate(SKCanvas canvas, PropPlate plate, SKPaint? paint = null) =>
        YUpCanvas.DrawUpright(canvas, plate.Sheet, plate.Source, plate.Placement, paint);

    /// <summary>
    /// The berry, <paramref name="radius"/> round <paramref name="center"/>, turned <paramref name="spin"/> radians,
    /// on a y-up canvas (Sources/PropArt.swift:89-95).
    /// </summary>
    public void DrawBerry(SKCanvas canvas, PointD center, double radius, double spin)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
        if (!(radius > 0)) return;
        var (x, y) = BerrySheet.CellOrigin(BerrySheet.Index(spin));
        YUpCanvas.DrawUpright(canvas, _berry, SKRect.Create(x, y, BerrySheet.Cell, BerrySheet.Cell), BerrySheet.Rect(center, radius));
    }

    /// <summary>The sheet to draw from, pinning it (Sources/PropArt.swift:65-70).</summary>
    private SKImage? Drawing(string name)
    {
        foreach (var (pinnedName, pinnedSheet) in _pinned)
            if (pinnedName == name) return pinnedSheet;
        SKImage? sheet;
        try { sheet = Cached(name) ?? Load(name); }
        catch (Exception e) when (e is IOException or InvalidDataException or ArtMissingException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"Cronk: couldn't load the props of {name}: {e.Message}");
            return null;
        }
        _pinned = [(name, sheet), .. _pinned.Where(p => p.Name != name).Take(PinLimit - 1)];
        Sweep();
        return sheet;
    }

    /// <summary>Lets go of evicted sheets once they are no longer pinned either. UI thread.</summary>
    private void Sweep()
    {
        lock (_cacheGate)
        {
            for (var i = _retired.Count - 1; i >= 0; i--)
            {
                var sheet = _retired[i];
                if (_pinned.Any(p => ReferenceEquals(p.Sheet, sheet)) || _cache.Any(e => ReferenceEquals(e.Sheet, sheet))) continue;
                sheet.Dispose();
                _retired.RemoveAt(i);
            }
        }
    }

    private SKImage? Cached(string name)
    {
        lock (_cacheGate)
        {
            for (var node = _cache.First; node is not null; node = node.Next)
            {
                if (node.Value.Name != name) continue;
                _cache.Remove(node);
                _cache.AddFirst(node);
                return node.Value.Sheet;
            }
            return null;
        }
    }

    private SKImage Load(string name)
    {
        lock (_loaderGate)
        {
            if (Cached(name) is { } cached) return cached;
            var sheet = ImageFiles.DecodeImage(Path.Combine(_folder, name + ".webp"));
            lock (_cacheGate)
            {
                if (_disposed)
                {
                    sheet.Dispose();
                    throw new ObjectDisposedException(nameof(PropArt));
                }
                _cache.AddFirst((name, sheet));
                // An evicted sheet may still be pinned: the UI thread lets go of it once it isn't (Sweep).
                while (_cache.Count > CacheLimit) { _retired.Add(_cache.Last!.Value.Sheet); _cache.RemoveLast(); }
            }
            return sheet;
        }
    }

    public void Dispose()
    {
        lock (_cacheGate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var sheet in _cache.Select(e => e.Sheet).Concat(_retired).Distinct()) sheet.Dispose();
            _cache.Clear();
            _retired.Clear();
        }
        _pinned = [];
        _berry.Dispose();
    }
}
