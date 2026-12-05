using System.Collections.Concurrent;
using Cronk.Core.Art;

namespace Cronk.Core.Motion;

/// <summary>
/// What the carry reads where the Swift takes <c>Art</c>: the clip manifest, the art folder (its <c>grip/</c>
/// folder holds the carry maps) and a source of decoded frames, which the App backs with its frame cache.
/// Grip files are read once and kept, as the Mac maps them.
/// </summary>
public sealed class CarryArt
{
    private readonly Func<string, int, byte[]?> _frame;
    private readonly ConcurrentDictionary<string, byte[]?> _gripFiles = new(StringComparer.Ordinal);

    /// <param name="clips">The clip manifest (<see cref="ClipManifest.Load"/>).</param>
    /// <param name="folder">The art folder.</param>
    /// <param name="frame">A clip's frame as premultiplied RGBA, side × side × 4 bytes (null if unavailable). Indices arrive clamped to the clip.</param>
    public CarryArt(IReadOnlyDictionary<string, ClipInfo> clips, string folder, Func<string, int, byte[]?> frame)
    {
        Clips = clips;
        Folder = folder;
        _frame = frame;
    }

    public IReadOnlyDictionary<string, ClipInfo> Clips { get; }
    public string Folder { get; }
    public string GripFolder => Path.Combine(Folder, "grip");

    /// <summary>A frame's premultiplied RGBA, the index clamped to the clip like Art.frame (Sources/Art.swift:126-128); null for an unknown clip or a frame of the wrong size.</summary>
    public byte[]? Frame(string name, int index)
    {
        if (!Clips.TryGetValue(name, out var clip)) return null;
        var rgba = _frame(name, Math.Max(0, Math.Min(index, clip.Frames - 1)));
        return rgba is not null && rgba.Length == clip.Side * clip.Side * 4 ? rgba : null;
    }

    /// <summary>A file in the grip folder, or null if it is missing or unreadable (the Swift's <c>try?</c>).</summary>
    internal byte[]? GripFile(string name) => _gripFiles.GetOrAdd(name, file =>
    {
        try { return File.ReadAllBytes(Path.Combine(GripFolder, file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    });
}
