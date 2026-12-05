using Cronk.Core;
using Cronk.Core.Art;
using Cronk.Core.Motion;
using Cronk.Core.Sign;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// Drawing the Mac's way up. The painters draw on a canvas whose matrix maps y-up points to pixels, as a Core
/// Graphics context does; images and text, which Skia draws y down, are flipped back upright locally.
/// </summary>
internal static class YUpCanvas
{
    /// <summary>The Mac's <c>interpolationQuality = .high</c>, as his window draws his frames.</summary>
    public static readonly SKSamplingOptions High = new(SKCubicResampler.Mitchell);

    /// <summary>
    /// Sets the canvas so y-up design points (<see cref="DesignSpace.Design"/>, 244 × 224) fill a
    /// <paramref name="pixelWidth"/> × <paramref name="pixelHeight"/> surface. Resets the matrix first.
    /// </summary>
    public static void Design(SKCanvas canvas, int pixelWidth, int pixelHeight)
    {
        canvas.ResetMatrix();
        canvas.Scale((float)(pixelWidth / DesignSpace.Design.Width), (float)(-pixelHeight / DesignSpace.Design.Height));
        canvas.Translate(0, (float)-DesignSpace.Design.Height);
    }

    /// <summary>
    /// From the picture's y-up space into the actor's 194-point square, mirrored when he faces the other way
    /// (Sources/IdleStage.swift:130-131 and 166-167). Pair it with Save/Restore.
    /// </summary>
    public static void ActorSpace(SKCanvas canvas, RectD picture, bool mirrored)
    {
        canvas.Translate((float)(mirrored ? picture.MaxX : picture.MinX), (float)picture.MinY);
        canvas.Scale((float)((mirrored ? -1 : 1) * picture.Width / PropIndex.ActorSide), (float)(picture.Height / PropIndex.ActorSide));
    }

    /// <summary>Draws <paramref name="source"/> of an image upright into a y-up rect: Core Graphics' <c>draw(_:in:)</c>.</summary>
    public static void DrawUpright(SKCanvas canvas, SKImage image, SKRect source, RectD rect, SKPaint? paint = null)
    {
        canvas.Save();
        canvas.Translate((float)rect.MinX, (float)rect.MaxY);
        canvas.Scale(1, -1);
        canvas.DrawImage(image, source, SKRect.Create((float)rect.Width, (float)rect.Height), High, paint);
        canvas.Restore();
    }

    /// <summary>Draws a whole image upright into a y-up rect.</summary>
    public static void DrawUpright(SKCanvas canvas, SKImage image, RectD rect, SKPaint? paint = null) =>
        DrawUpright(canvas, image, SKRect.Create(image.Width, image.Height), rect, paint);

    /// <summary>
    /// Draws a mirrorable frame the way drawCroco does (Sources/Art.swift:185-195): upright into the rect, flipped
    /// about its middle when <paramref name="mirrored"/>.
    /// </summary>
    public static void DrawCroco(SKCanvas canvas, SKImage image, RectD rect, bool mirrored, SKPaint? paint = null)
    {
        canvas.Save();
        if (mirrored)
        {
            canvas.Translate((float)(rect.MidX * 2), 0);
            canvas.Scale(-1, 1);
        }
        DrawUpright(canvas, image, rect, paint);
        canvas.Restore();
    }

    /// <summary>
    /// AppKit's <c>NSString.draw(at:)</c> in an unflipped view: the text's layout box has its lower-left corner at
    /// <paramref name="origin"/>, so the baseline sits the font's descent (and leading) above it.
    /// </summary>
    public static void DrawText(SKCanvas canvas, string text, PointD origin, SKFont font, SKPaint paint)
    {
        var metrics = font.Metrics;
        canvas.Save();
        canvas.Translate((float)origin.X, (float)origin.Y + metrics.Descent + metrics.Leading);
        canvas.Scale(1, -1);
        canvas.DrawText(text, 0, 0, font, paint);
        canvas.Restore();
    }

    public static SKPoint Point(PointD p) => new((float)p.X, (float)p.Y);

    public static SKRect Rect(RectD r) => SKRect.Create((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height);

    /// <summary>The Mac's <c>color(_:_:)</c> (Sources/Art.swift:170-173), its alpha times <paramref name="alpha"/>.</summary>
    public static SKColor Color(Ink ink, double alpha = 1) =>
        new((byte)((ink.Rgb >> 16) & 255), (byte)((ink.Rgb >> 8) & 255), (byte)(ink.Rgb & 255), Byte(ink.Alpha * alpha));

    public static SKColor Color(SrgbColor c) => new(Byte(c.Red), Byte(c.Green), Byte(c.Blue), Byte(c.Alpha));

    /// <summary>White at an alpha: an image paint's opacity.</summary>
    public static SKColor Opacity(double alpha) => SKColors.White.WithAlpha(Byte(alpha));

    private static byte Byte(double unit) => (byte)Math.Round(Math.Clamp(unit, 0, 1) * 255);
}
