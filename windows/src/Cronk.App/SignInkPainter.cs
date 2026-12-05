using Cronk.Core.Sign;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// His handwriting on the board (Sources/IdleStage.swift:146-159, <c>drawSignInk</c>, and Sources/MarkerBrush.swift:33-50):
/// felt-tip marks painted into a layer, then cut by the board plate's alpha so paws in front of the board cover it.
/// Any thread drawing on its own canvas.
/// </summary>
internal static class SignInkPainter
{
    /// <summary>
    /// Writes on the board on a canvas in the actor's 194-point space (y up, already mirrored when he faces the other
    /// way: pass the same <paramref name="mirrored"/>, so the words still read left to right). <paramref name="row"/>
    /// is the frame's board row; <paramref name="plate"/> is the board's prop plate this frame. Draws nothing when the
    /// board shows its back or is edge-on.
    /// </summary>
    public static void Draw(SKCanvas canvas, SignOverlay sign, IReadOnlyList<double> row, PropPlate plate, bool mirrored)
    {
        ArgumentNullException.ThrowIfNull(sign);
        ArgumentNullException.ThrowIfNull(plate);
        if (sign.InkMarks(row, mirrored) is not { } marks) return;
        canvas.Save();
        canvas.SaveLayer();
        DrawMarks(canvas, marks);
        using (var cut = new SKPaint { BlendMode = SKBlendMode.DstIn })
            PropArt.DrawPlate(canvas, plate, cut);
        canvas.Restore();
        canvas.Restore();
    }

    /// <summary>
    /// MarkerBrush's strokes (Sources/MarkerBrush.swift:35-49): for each mark its landing pool filled, then each segment
    /// stroked on its own with round caps and joins at its own width, all in <see cref="MarkerBrush.Ink"/>.
    /// </summary>
    public static void DrawMarks(SKCanvas canvas, IReadOnlyList<InkMark> marks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        var ink = YUpCanvas.Color(MarkerBrush.Ink);
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = ink };
        using var stroke = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, Color = ink,
            StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
        };
        foreach (var mark in marks)
        {
            canvas.DrawCircle(YUpCanvas.Point(mark.Pool.Center), (float)mark.Pool.Radius, fill);
            foreach (var segment in mark.Segments)
            {
                stroke.StrokeWidth = (float)segment.Width;
                canvas.DrawLine(YUpCanvas.Point(segment.From), YUpCanvas.Point(segment.To), stroke);
            }
        }
    }
}
