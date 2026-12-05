using Cronk.Core;
using Cronk.Core.Art;
using Cronk.Core.Motion;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// Strokes and fills <see cref="AccentMark"/>s the way the Core Graphics calls of Sources/DeskMotion.swift,
/// Sources/IdleStage.swift and Sources/IdleHandProps.swift do, on a canvas whose matrix maps the marks' y-up points
/// to pixels (his window's design space for desk accents, the actor's 194 square for stage marks). Any thread
/// drawing on its own canvas.
/// </summary>
internal static class MarkPainter
{
    /// <summary>
    /// Draws <paramref name="marks"/> in order. <paramref name="sprite"/> is the frame a <see cref="SilhouetteMark"/>
    /// casts; without it the silhouette is skipped.
    /// </summary>
    public static void Draw(SKCanvas canvas, IEnumerable<AccentMark> marks, SKImage? sprite = null)
    {
        ArgumentNullException.ThrowIfNull(marks);
        foreach (var mark in marks) Draw(canvas, mark, 1, sprite);
    }

    /// <summary>One mark, every alpha in it times <paramref name="alpha"/> (Core Graphics' global alpha).</summary>
    private static void Draw(SKCanvas canvas, AccentMark mark, double alpha, SKImage? sprite)
    {
        switch (mark)
        {
            case StarMark star: Fill(canvas, Polygon(star.Points), star.Ink, alpha); break;                       // Sources/DeskMotion.swift:102-111
            case VeinMark vein:                                                                                  // Sources/DeskMotion.swift:114-125
                foreach (var stroke in vein.Strokes) Stroke(canvas, Path([stroke]), vein.Width, vein.Ink, alpha, SKStrokeJoin.Miter);
                break;
            case PuffMark puff: DrawPuff(canvas, puff, alpha); break;
            case LineMark line: Stroke(canvas, Line(line.From, line.To), line.Width, line.Ink, alpha, SKStrokeJoin.Miter); break;
            case OvalMark oval: Fill(canvas, Oval(oval.Rect), oval.Ink, alpha); break;
            case DropMark drop: Fill(canvas, Closed(Path(drop.Outline)), drop.Ink, alpha); break;
            case GlyphMark glyph: DrawGlyph(canvas, glyph, alpha); break;
            case PathMark path: Stroke(canvas, Path(path.Path), path.Width, path.Ink, alpha, SKStrokeJoin.Round); break; // Sources/IdleStage.swift:61-63
            case LayerMark layer: DrawLayer(canvas, layer, alpha, sprite); break;
            case PlacedMark placed: DrawPlaced(canvas, placed, alpha, sprite); break;
            case SilhouetteMark silhouette: DrawSilhouette(canvas, silhouette, alpha, sprite); break;
            default: throw new ArgumentException($"No painter for {mark.GetType().Name}", nameof(mark));
        }
    }

    /// <summary>The cloud's lobes as one path: the rim stroked, then the fill over it, so only the outline shows (Sources/DeskMotion.swift:126-140).</summary>
    private static void DrawPuff(SKCanvas canvas, PuffMark puff, double alpha)
    {
        using var cloud = new SKPath();
        foreach (var lobe in puff.Ovals) cloud.AddOval(YUpCanvas.Rect(lobe));
        Stroke(canvas, cloud, puff.RimWidth, new Ink(puff.Rim), alpha, SKStrokeJoin.Miter, SKStrokeCap.Butt, dispose: false);
        Fill(canvas, cloud, new Ink(puff.Fill), alpha, dispose: false);
    }

    /// <summary>AppKit's <c>NSString.draw(at:)</c> in the rounded system font (Sources/Art.swift:175-183).</summary>
    private static void DrawGlyph(SKCanvas canvas, GlyphMark glyph, double alpha)
    {
        if (!(glyph.Size > 0)) return;
        using var font = RoundedFaces.Font(RoundedFaces.For(glyph.Weight), glyph.Size);
        using var paint = new SKPaint { IsAntialias = true, Color = YUpCanvas.Color(glyph.Ink, alpha) };
        YUpCanvas.DrawText(canvas, glyph.Text, glyph.Origin, font, paint);
    }

    /// <summary>A transparency layer composited at the layer's alpha (Sources/DeskMotion.swift:179, 197, 220).</summary>
    private static void DrawLayer(SKCanvas canvas, LayerMark layer, double alpha, SKImage? sprite)
    {
        var opacity = layer.Alpha * alpha;
        if (!(opacity > 0)) return;
        using var paint = new SKPaint { Color = YUpCanvas.Opacity(opacity) };
        canvas.SaveLayer(paint);
        // Inside a transparency layer Core Graphics draws at full alpha; the layer carries it.
        foreach (var mark in layer.Marks) Draw(canvas, mark, 1, sprite);
        canvas.Restore();
    }

    /// <summary>IdleHandProps' <c>place</c>: translated, rotated counterclockwise, at an alpha (Sources/IdleHandProps.swift:5-10).</summary>
    private static void DrawPlaced(SKCanvas canvas, PlacedMark placed, double alpha, SKImage? sprite)
    {
        if (!(placed.Alpha > 0)) return;
        canvas.Save();
        canvas.Translate((float)placed.Origin.X, (float)placed.Origin.Y);
        canvas.RotateRadians((float)placed.Angle);
        foreach (var mark in placed.Marks) Draw(canvas, mark, alpha * placed.Alpha, sprite);
        canvas.Restore();
    }

    /// <summary>
    /// The cast shadow (Sources/IdleStage.swift:25-32): under the affine, clip to the sprite's alpha drawn into the
    /// 194 square and fill the square. A layer holding the sprite, filled source-in, gives the same coverage.
    /// </summary>
    private static void DrawSilhouette(SKCanvas canvas, SilhouetteMark shadow, double alpha, SKImage? sprite)
    {
        if (sprite is null) return;
        var square = new RectD(0, 0, PropIndex.ActorSide, PropIndex.ActorSide);
        var affine = new SKMatrix((float)shadow.A, (float)shadow.C, (float)shadow.Tx,
                                  (float)shadow.B, (float)shadow.D, (float)shadow.Ty, 0, 0, 1);
        canvas.Save();
        canvas.Concat(in affine);
        canvas.SaveLayer(YUpCanvas.Rect(square), null);
        YUpCanvas.DrawUpright(canvas, sprite, square);
        using (var ink = new SKPaint { Color = YUpCanvas.Color(shadow.Ink, alpha), BlendMode = SKBlendMode.SrcIn })
            canvas.DrawRect(YUpCanvas.Rect(square), ink);
        canvas.Restore();
        canvas.Restore();
    }

    private static void Fill(SKCanvas canvas, SKPath path, Ink ink, double alpha, bool dispose = true)
    {
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = YUpCanvas.Color(ink, alpha) };
        canvas.DrawPath(path, paint);
        if (dispose) path.Dispose();
    }

    private static void Stroke(SKCanvas canvas, SKPath path, double width, Ink ink, double alpha, SKStrokeJoin join,
                               SKStrokeCap cap = SKStrokeCap.Round, bool dispose = true)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, Color = YUpCanvas.Color(ink, alpha),
            StrokeWidth = (float)width, StrokeCap = cap, StrokeJoin = join,
        };
        canvas.DrawPath(path, paint);
        if (dispose) path.Dispose();
    }

    private static SKPath Polygon(IReadOnlyList<PointD> points)
    {
        var path = new SKPath();
        path.AddPoly([.. points.Select(YUpCanvas.Point)], close: true);
        return path;
    }

    private static SKPath Line(PointD from, PointD to)
    {
        var path = new SKPath();
        path.MoveTo(YUpCanvas.Point(from));
        path.LineTo(YUpCanvas.Point(to));
        return path;
    }

    private static SKPath Oval(RectD rect)
    {
        var path = new SKPath();
        path.AddOval(YUpCanvas.Rect(rect));
        return path;
    }

    /// <summary>Connected cubics as one open path; a segment that doesn't start where the last ended starts a new contour.</summary>
    private static SKPath Path(IReadOnlyList<Cubic> segments)
    {
        var path = new SKPath();
        PointD? end = null;
        foreach (var c in segments)
        {
            if (end != c.Start) path.MoveTo(YUpCanvas.Point(c.Start));
            path.CubicTo(YUpCanvas.Point(c.Control1), YUpCanvas.Point(c.Control2), YUpCanvas.Point(c.End));
            end = c.End;
        }
        return path;
    }

    private static SKPath Closed(SKPath path)
    {
        path.Close();
        return path;
    }
}
