using System.Collections.Concurrent;
using System.Diagnostics;
using Cronk.Core.Art;
using Cronk.Core.Desk;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// His frames for drawing (Sources/Art.swift, <c>frame</c> and <c>prepareRoutine</c>). Plain clips come from packed
/// <c>.frames</c> files, inflated one frame at a time; routines (clips with a <c>routine</c> in clips.json) come from
/// their WebP sheets, decoded whole in the background by <see cref="Prepare"/> and kept while they play. Each frame
/// is copied into one reused bitmap and also gives its 32×32 hit map.
/// </summary>
/// <remarks>
/// <see cref="Frame"/>, <see cref="Hits"/> and <see cref="Prepare"/> belong to the UI thread; <see cref="Rgba"/> is
/// safe from any thread.
/// </remarks>
internal sealed class FrameSource : IDisposable
{
    private readonly string _artFolder;
    private readonly IReadOnlyDictionary<string, ClipInfo> _clips;
    private readonly ConcurrentDictionary<string, FramesFile> _files = new();
    private readonly RoutineSheets _sheets;
    private SKBitmap? _bitmap;
    private (string Clip, int Index)? _current;
    private Playing? _playing;

    /// <summary>The routine sheet on screen, kept through the end of its take even if the cache lets it go (Sources/Art.swift:91, 131-136).</summary>
    private sealed record Playing(string Clip, RoutineSheets.Sheet Sheet);

    public FrameSource(string artFolder, IReadOnlyDictionary<string, ClipInfo> clips)
    {
        _artFolder = artFolder;
        _clips = clips;
        _sheets = new RoutineSheets(artFolder);
    }

    public IReadOnlyDictionary<string, ClipInfo> Clips => _clips;

    /// <summary>The hit map of the frame <see cref="Frame"/> returned last.</summary>
    public HitMap? Hits { get; private set; }

    /// <summary>
    /// The frame's premultiplied RGBA pixels as a bitmap valid until the next call, the index clamped to the clip.
    /// Throws <see cref="ArtMissingException"/> or <see cref="InvalidDataException"/> on missing or corrupt art. UI thread.
    /// </summary>
    public SKBitmap Frame(string clip, int index)
    {
        if (!_clips.TryGetValue(clip, out var info)) throw new ArtMissingException(Path.Combine(_artFolder, clip));
        var i = Math.Clamp(index, 0, info.Frames - 1);
        if (_current == (clip, i) && _bitmap is not null) return _bitmap;
        if (_bitmap is null || _bitmap.Width != info.Side)
        {
            _bitmap?.Dispose();
            _bitmap = new SKBitmap(new SKImageInfo(info.Side, info.Side, SKColorType.Rgba8888, SKAlphaType.Premul));
        }
        _current = null;
        var pixels = Pixels(_bitmap);
        if (info.Routine is not null)
        {
            var sheet = _playing?.Clip == clip ? _playing.Sheet : _sheets.Cached(clip) ?? _sheets.Load(info);
            _playing = new Playing(clip, sheet);
            SheetGrid.CopyTile(sheet.Pixels, sheet.Stride, i, info.Columns, info.Side, pixels);
        }
        else
        {
            _playing = null;
            File(clip, info).Frame(i, pixels);
        }
        _bitmap.NotifyPixelsChanged();
        Hits = HitMap.FromFrame(pixels, info.Side);
        _current = (clip, i);
        return _bitmap;
    }

    /// <summary>
    /// Decodes a routine's sheet in the background so its first frame doesn't wait (Sources/Art.swift:118-125). Plain
    /// clips need nothing. The Mac also prepares the clip's prop plates here: call <see cref="PropArt.Prepare"/> too.
    /// </summary>
    public void Prepare(string clip)
    {
        if (_clips.TryGetValue(clip, out var info) && info.Routine is not null) _sheets.Prepare(info);
    }

    /// <summary>
    /// A copy of the frame's premultiplied RGBA, side × side × 4 bytes, the index clamped to the clip; null for an
    /// unknown clip or art that can't be read. Any thread: <c>CarryArt</c>'s frame source. A routine's sheet is
    /// cached as it is read, as the Mac's <c>frame</c> does (Sources/Art.swift:131-134): decoding a whole sheet per
    /// read would cost far more than the prepared sheet it may push out.
    /// </summary>
    public byte[]? Rgba(string clip, int index)
    {
        if (!_clips.TryGetValue(clip, out var info)) return null;
        var i = Math.Clamp(index, 0, info.Frames - 1);
        try
        {
            if (info.Routine is null) return File(clip, info).Frame(i);
            var playing = Volatile.Read(ref _playing);
            var sheet = playing?.Clip == clip ? playing.Sheet : _sheets.Cached(clip) ?? _sheets.Load(info);
            var rgba = new byte[info.Side * info.Side * 4];
            SheetGrid.CopyTile(sheet.Pixels, sheet.Stride, i, info.Columns, info.Side, rgba);
            return rgba;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArtMissingException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"Cronk: couldn't read {clip} frame {i}: {e.Message}");
            return null;
        }
    }

    /// <summary>Where a frame is solid, null when it can't be read (for <c>IPetArt.Hits</c>). Any thread.</summary>
    public HitMap? HitsAt(string clip, int index) =>
        _clips.TryGetValue(clip, out var info) && Rgba(clip, index) is { } rgba ? HitMap.FromFrame(rgba, info.Side) : null;

    private FramesFile File(string clip, ClipInfo info) => _files.GetOrAdd(clip, name =>
    {
        var file = FramesFile.Open(Path.Combine(_artFolder, name + ".frames"), info.Side);
        if (file.Count != info.Frames)
            throw new InvalidDataException($"{name}.frames has {file.Count} frames, clips.json says {info.Frames}");
        return file;
    });

    private static unsafe Span<byte> Pixels(SKBitmap bitmap) =>
        new((void*)bitmap.GetPixels(), bitmap.ByteCount);

    public void Dispose() => _bitmap?.Dispose();
}
