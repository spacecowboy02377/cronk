using System.Diagnostics;
using Cronk.Core.Art;

namespace Cronk.App;

/// <summary>
/// Routine sprite sheets, decoded whole once per occupation, away from drawing (Sources/Art.swift:51-80, 89-91,
/// 107-125): a cache of the two most recently used sheets, filled ahead of time by <see cref="Prepare"/> on a
/// background thread. All members are thread-safe; decoding is serial, like the Mac's loader queue.
/// </summary>
internal sealed class RoutineSheets(string artFolder)
{
    /// <summary>A decoded sheet: premultiplied RGBA rows of <see cref="Stride"/> bytes, row 0 at the top.</summary>
    internal sealed record Sheet(byte[] Pixels, int Stride);

    private const int CacheLimit = 2;                       // Sources/Art.swift:107, sheets.countLimit

    private readonly object _cacheGate = new();
    private readonly object _loaderGate = new();
    private readonly LinkedList<(string Name, Sheet Sheet)> _cache = new();   // most recently used first
    private readonly HashSet<string> _pending = [];

    /// <summary>The sheet if it is decoded and cached.</summary>
    public Sheet? Cached(string name)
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

    /// <summary>Starts decoding the clip's sheet in the background unless it is cached or on its way (Sources/Art.swift:118-125).</summary>
    public void Prepare(ClipInfo clip)
    {
        lock (_cacheGate)
        {
            if (_cache.Any(entry => entry.Name == clip.Name) || !_pending.Add(clip.Name)) return;
        }
        Task.Run(() =>
        {
            try { Load(clip); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArtMissingException)
            {
                Trace.WriteLine($"Cronk: couldn't preload {clip.Name}: {e.Message}");
            }
            finally
            {
                lock (_cacheGate) _pending.Remove(clip.Name);
            }
        });
    }

    /// <summary>
    /// The clip's sheet, waiting for the loader and decoding it now if it isn't ready (the Mac's <c>loader.sync</c>).
    /// Throws <see cref="ArtMissingException"/> or <see cref="InvalidDataException"/> for missing or broken art.
    /// </summary>
    public Sheet Load(ClipInfo clip)
    {
        lock (_loaderGate)
        {
            if (Cached(clip.Name) is { } cached) return cached;
            var sheet = Decode(clip);
            lock (_cacheGate)
            {
                _cache.AddFirst((clip.Name, sheet));
                while (_cache.Count > CacheLimit) _cache.RemoveLast();
            }
            return sheet;
        }
    }

    private Sheet Decode(ClipInfo clip)
    {
        var path = Path.Combine(artFolder, clip.Name + ".webp");
        var pixels = ImageFiles.DecodeRgba(path, out var width, out var height);
        if (!SheetGrid.Fits(clip, width, height))
            throw new InvalidDataException(
                $"{path} is {width}×{height}, but clips.json wants {clip.Columns} columns of {clip.Side} px for {clip.Frames} frames");
        return new Sheet(pixels, width * 4);
    }
}
