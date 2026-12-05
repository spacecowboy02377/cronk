using System.Text.Json;
using Cronk.Core.Life;

namespace Cronk.Core.Art;

/// <summary>
/// One prop plate of a frame (Sources/PropArt.swift:4-5): the part of a lit 3D prop the sprite camera sees, cut
/// from its clip's sheet at (<see cref="X"/>, <see cref="Y"/>) (pixels, row 0 at the top), placed
/// (<see cref="OffsetX"/>, <see cref="OffsetY"/>) pixels from the body plate's top-left, overscan included.
/// </summary>
public readonly record struct PropTile(int X, int Y, int Width, int Height, int OffsetX, int OffsetY)
{
    /// <summary>Where the plate is drawn in the actor's 194-point square, y up (Sources/PropArt.swift:83-85).</summary>
    public RectD Placement(int bodyPixels)
    {
        var scale = PropIndex.ActorSide / bodyPixels;
        return new RectD(OffsetX * scale, (bodyPixels - OffsetY - Height) * scale, Width * scale, Height * scale);
    }
}

/// <summary>art/props/index.json: per prop clip, per frame, <c>[x, y, w, h, ox, oy]</c> (Sources/PropArt.swift:8, 18-19).</summary>
public sealed class PropIndex
{
    public const string FileName = "index.json";

    /// <summary>The actor's square every plate is placed in (Sources/IdleStage.swift:9).</summary>
    public const double ActorSide = 194;

    private readonly Dictionary<string, int[][]> _entries;

    private PropIndex(Dictionary<string, int[][]> entries) => _entries = entries;

    public IReadOnlyCollection<string> Names => _entries.Keys;

    /// <summary>Reads <c>index.json</c> in a props folder.</summary>
    public static PropIndex Load(string propsFolder)
    {
        var path = Path.Combine(propsFolder, FileName);
        if (!File.Exists(path)) throw new ArtMissingException(path);
        return Parse(File.ReadAllText(path), path);
    }

    /// <summary>Parses the index; <paramref name="source"/> names it in errors.</summary>
    public static PropIndex Parse(string json, string source)
    {
        Dictionary<string, int[][]>? entries;
        try { entries = JsonSerializer.Deserialize<Dictionary<string, int[][]>>(json); }
        catch (JsonException e) { throw new InvalidDataException($"Cronk's prop index is corrupt at {source}: {e.Message}", e); }
        return new PropIndex(entries ?? throw new InvalidDataException($"Cronk's prop index is empty at {source}"));
    }

    /// <summary>Whether the clip has prop plates (Sources/PropArt.swift:63).</summary>
    public bool Has(string name) => _entries.ContainsKey(name);

    /// <summary>The frame's plate, or null when the clip has none that frame (Sources/PropArt.swift:78-80).</summary>
    public PropTile? Tile(string name, int index)
    {
        if (!_entries.TryGetValue(name, out var frames) || index < 0 || index >= frames.Length) return null;
        var t = frames[index];
        if (t is not { Length: 6 } || t[2] <= 0 || t[3] <= 0) return null;
        return new PropTile(t[0], t[1], t[2], t[3], t[4], t[5]);
    }
}

/// <summary>The spinning berry plate, art/props/berry.png: 8 × 8 cells of 96 px, one per 1/64 turn (Sources/PropArt.swift:20-28, 89-95).</summary>
public static class BerrySheet
{
    public const string FileName = "berry.png";
    public const int Side = 768, Cell = 96, Columns = 8, Count = 64;   // Sources/PropArt.swift:21, 24-25

    /// <summary>The cell showing a spin of <paramref name="spin"/> radians (Sources/PropArt.swift:91-92).</summary>
    public static int Index(double spin)
    {
        var turn = spin % (2 * Math.PI) / (2 * Math.PI);
        return ((int)Math.Round(turn * Count, MidpointRounding.AwayFromZero) + Count) % Count;
    }

    /// <summary>The cell's top-left pixel in the sheet (Sources/PropArt.swift:25).</summary>
    public static (int X, int Y) CellOrigin(int index) => (index % Columns * Cell, index / Columns * Cell);

    /// <summary>Where a berry of <paramref name="radius"/> about <paramref name="center"/> is drawn: 1.31 radii each way (Sources/PropArt.swift:93-94).</summary>
    public static RectD Rect(PointD center, double radius)
    {
        var half = radius * IdleBerry.PlateScale;
        return new RectD(center.X - half, center.Y - half, 2 * half, 2 * half);
    }
}
