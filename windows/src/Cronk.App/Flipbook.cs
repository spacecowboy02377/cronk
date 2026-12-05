using Cronk.Core;
using Cronk.Core.Art;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// A one-shot effect baked in Godot (tools/bake/bake_fx.gd), played by age rather than by clock
/// (Sources/Flipbook.swift:24-64): the dust poof the note at his feet vanishes in.
/// </summary>
internal sealed class Flipbook : IDisposable
{
    private readonly SKImage _sheet;

    private Flipbook(FlipbookLayout layout, SKImage sheet)
    {
        Layout = layout;
        _sheet = sheet;
    }

    public FlipbookLayout Layout { get; }

    /// <summary>The poof: art/fx/Poof.webp laid out by art/fx/poof.json (Sources/Art.swift:100-103).</summary>
    public static Flipbook LoadPoof(string artFolder) => Load(Path.Combine(artFolder, "fx"), "Poof", "poof.json");

    /// <summary>
    /// Loads a flipbook. Throws <see cref="FlipbookException"/> for a bad layout or an undecodable sheet and
    /// <see cref="ArtMissingException"/> for missing files; the Mac logs either and the note then just shrinks away.
    /// </summary>
    public static Flipbook Load(string folder, string sheet, string layoutFile)
    {
        var layout = FlipbookLayout.Load(Path.Combine(folder, layoutFile));
        var path = Path.Combine(folder, sheet + ".webp");
        SKImage image;
        try { image = ImageFiles.DecodeImage(path); }
        catch (InvalidDataException e) { throw FlipbookException.UnreadableSheet(path, e); }
        try { layout.CheckSheet(image.Width, image.Height); }
        catch { image.Dispose(); throw; }
        return new Flipbook(layout, image);
    }

    /// <summary>
    /// Draws the frame <paramref name="age"/> (0..1) of the way through on a y-up canvas, its origin at
    /// <paramref name="point"/>, <paramref name="scale"/> points per plate point, flipped left to right when
    /// mirrored. Ages outside 0..&lt;1 draw nothing (Sources/Flipbook.swift:52-63).
    /// </summary>
    public void Draw(SKCanvas canvas, double age, PointD point, double scale, bool mirrored)
    {
        if (Layout.CellAt(age) is not { } frame) return;
        var (x, y, w, h) = Layout.Cell(frame);
        canvas.Save();
        canvas.Translate((float)point.X, (float)point.Y);
        if (mirrored) canvas.Scale(-1, 1);
        YUpCanvas.DrawUpright(canvas, _sheet, SKRect.Create(x, y, w, h), Layout.Destination(scale));
        canvas.Restore();
    }

    public void Dispose() => _sheet.Dispose();
}
