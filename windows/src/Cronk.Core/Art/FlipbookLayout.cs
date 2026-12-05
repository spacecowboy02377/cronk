using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cronk.Core.Art;

/// <summary>A flipbook that can't be used (Sources/Flipbook.swift:13-23, <c>FlipbookError</c>), with the Swift's descriptions. An IOException, so the art-loading handlers catch it.</summary>
public sealed class FlipbookException : IOException
{
    private FlipbookException(string message, Exception? inner = null) : base(message, inner) { }

    /// <summary><c>unreadableSheet</c>: the sheet can't be decoded.</summary>
    public static FlipbookException UnreadableSheet(string path, Exception? inner = null) => new($"cannot decode {path}", inner);

    /// <summary><c>badLayout</c>: the layout file is wrong.</summary>
    public static FlipbookException BadLayout(string why, Exception? inner = null) => new($"bad flipbook layout: {why}", inner);
}

/// <summary>
/// How a baked effect flipbook (art/fx) is laid out (Sources/Flipbook.swift:3-11): equal cells in rows of
/// <see cref="Columns"/>, drawn at <see cref="PixelsPerPoint"/> pixels per plate point, each cell <see cref="Box"/>
/// plate points big with the effect's origin (where it happens, on the desk) at <see cref="Anchor"/>, measured from
/// the cell's bottom left. Played by age rather than by clock.
/// </summary>
public sealed record FlipbookLayout(int Frames, int Fps, int Columns, int PixelsPerPoint, SizeD Box, PointD Anchor)
{
    /// <summary>Reads and checks a layout file.</summary>
    public static FlipbookLayout Load(string path)
    {
        if (!File.Exists(path)) throw new ArtMissingException(path);
        return Parse(File.ReadAllText(path), path);
    }

    /// <summary>Parses and checks a layout (Sources/Flipbook.swift:29-35); <paramref name="source"/> is for the caller's logs.</summary>
    public static FlipbookLayout Parse(string json, string source)
    {
        _ = source;
        LayoutJson raw;
        try { raw = JsonSerializer.Deserialize<LayoutJson>(json) ?? throw FlipbookException.BadLayout("the layout is empty"); }
        catch (JsonException e) { throw FlipbookException.BadLayout(e.Message, e); }
        if (!(raw.Frames > 0 && raw.Columns > 0 && raw.PixelsPerPoint > 0 && raw.Fps > 0))
            throw FlipbookException.BadLayout("frames, columns, fps and px_per_pt must be positive");
        if (raw.Box is not { Length: 2 } box || raw.Anchor is not { Length: 2 } anchor || !box.All(v => v > 0))
            throw FlipbookException.BadLayout("box and anchor must be two numbers, the box positive");
        return new FlipbookLayout(raw.Frames, raw.Fps, raw.Columns, raw.PixelsPerPoint, new SizeD(box[0], box[1]), new PointD(anchor[0], anchor[1]));
    }

    /// <summary>A cell in sheet pixels: the box truncated to whole points, times the density (Sources/Flipbook.swift:40).</summary>
    public (int Width, int Height) CellPixels => ((int)Box.Width * PixelsPerPoint, (int)Box.Height * PixelsPerPoint);

    public int Rows => SheetGrid.Rows(Frames, Columns);

    /// <summary>Checks the sheet holds every cell (Sources/Flipbook.swift:40-48).</summary>
    public void CheckSheet(int width, int height)
    {
        var (w, h) = CellPixels;
        if (width < w * Columns || height < h * Rows)
            throw FlipbookException.BadLayout($"sheet {width}x{height} is smaller than {Columns}x{Rows} cells of {w}x{h}");
        if (w <= 0 || h <= 0) throw FlipbookException.BadLayout("could not cut every frame");   // an empty crop is nil on the Mac
    }

    /// <summary>Cell <paramref name="frame"/>'s pixels in the sheet, row 0 at the top (Sources/Flipbook.swift:46).</summary>
    public (int X, int Y, int Width, int Height) Cell(int frame)
    {
        var (w, h) = CellPixels;
        return (frame % Columns * w, frame / Columns * h, w, h);
    }

    /// <summary>The cell <paramref name="age"/> (0..1) of the way through; null outside 0..&lt;1 (Sources/Flipbook.swift:55-56).</summary>
    public int? CellAt(double age)
    {
        if (!(age >= 0 && age < 1)) return null;
        return Math.Min(Frames - 1, (int)(age * Frames));
    }

    /// <summary>
    /// Where a cell is drawn about the effect's origin, y up, at <paramref name="scale"/> points per plate point
    /// (Sources/Flipbook.swift:57-62); flip it left to right about the origin when mirrored.
    /// </summary>
    public RectD Destination(double scale) =>
        new(-Anchor.X * scale, -Anchor.Y * scale, Box.Width * scale, Box.Height * scale);

    private sealed record LayoutJson(
        [property: JsonPropertyName("frames"), JsonRequired] int Frames,
        [property: JsonPropertyName("fps"), JsonRequired] int Fps,
        [property: JsonPropertyName("columns"), JsonRequired] int Columns,
        [property: JsonPropertyName("px_per_pt"), JsonRequired] int PixelsPerPoint,
        [property: JsonPropertyName("box"), JsonRequired] double[] Box,
        [property: JsonPropertyName("anchor"), JsonRequired] double[] Anchor);
}
