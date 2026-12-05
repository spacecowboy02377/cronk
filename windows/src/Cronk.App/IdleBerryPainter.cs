using Cronk.Core;
using Cronk.Core.Art;
using Cronk.Core.Life;
using Cronk.Core.Motion;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// The berry he plays with in the berry routines (Sources/IdleLife.swift:173-207, <c>drawHeldOrFlying</c>): the
/// plate, squashed, with its impact streaks, then his curled pads repainted over it. Any thread drawing on its own
/// canvas, in his window's y-up design space.
/// </summary>
internal static class IdleBerryPainter
{
    /// <summary>
    /// Draws <paramref name="berry"/>, then <paramref name="sprite"/> again inside the frame's pads, so they hold it.
    /// <paramref name="picture"/> and <paramref name="mirrored"/> are where and how his frame is drawn.
    /// </summary>
    public static void Draw(SKCanvas canvas, IdleBerry berry, PropArt props, SKImage? sprite, RoutineInfo? routine,
                            int frame, RectD picture, bool mirrored)
    {
        DrawBerry(canvas, berry, props);
        if (sprite is null) return;
        var pads = IdleBerry.Pads(routine, frame, picture, mirrored);
        if (pads.Count == 0) return;
        canvas.Save();
        canvas.ClipRect(YUpCanvas.Rect(berry.PadClip), SKClipOperation.Intersect, antialias: true);
        using (var outline = new SKPath())
        {
            foreach (var polygon in pads) outline.AddPoly([.. polygon.Select(YUpCanvas.Point)], close: true);
            canvas.ClipPath(outline, SKClipOperation.Intersect, antialias: true);
        }
        YUpCanvas.DrawCroco(canvas, sprite, picture, mirrored);
        canvas.Restore();
    }

    /// <summary>The plate in its squashed space, and two streaks on a hard hit (Sources/IdleLife.swift:193-206).</summary>
    private static void DrawBerry(SKCanvas canvas, IdleBerry berry, PropArt props)
    {
        canvas.Save();
        canvas.Translate((float)berry.Center.X, (float)berry.Center.Y);
        canvas.Scale((float)berry.SquashX, (float)berry.SquashY);
        props.DrawBerry(canvas, new PointD(0, 0), berry.Radius, berry.Spin);
        if (berry.HasImpactStreaks)
        {
            using var paint = new SKPaint
            {
                IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round,
                StrokeWidth = (float)berry.StreakWidth, Color = YUpCanvas.Color(new Ink(IdleBerry.StreakRgb, berry.Impact)),
            };
            foreach (var (from, to) in berry.ImpactStreaks()) canvas.DrawLine(YUpCanvas.Point(from), YUpCanvas.Point(to), paint);
        }
        canvas.Restore();
    }
}
