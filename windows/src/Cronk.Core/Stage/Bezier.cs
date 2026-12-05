using Cronk.Core.Motion;

namespace Cronk.Core.Stage;

/// <summary>
/// The NSBezierPath curves the stage strokes, as cubics: arcs, ovals and Sources/IdleStage.swift's quadratic
/// helper. Design points, y up, angles counterclockwise.
/// </summary>
public static class Bezier
{
    private const double MaxSegmentDegrees = 90;   // AppKit and Core Graphics cut arcs into quarter turns at most
    private const double FullTurn = 360;

    /// <summary>
    /// NSBezierPath's <c>appendArc(withCenter:radius:startAngle:endAngle:)</c> on an empty path: the arc from
    /// <paramref name="startDegrees"/> counterclockwise to <paramref name="endDegrees"/>, going on round through
    /// 360 when the end is below the start, and never more than a full turn. Each cubic spans a quarter turn at
    /// most, with its controls 4/3·tan(θ/4) of the radius along the tangents, so it meets the circle at its ends
    /// and its middle.
    /// </summary>
    public static IReadOnlyList<Cubic> Arc(PointD center, double radius, double startDegrees, double endDegrees)
    {
        var sweep = endDegrees - startDegrees;
        if (sweep < 0) sweep = sweep % FullTurn + FullTurn;
        sweep = Math.Min(sweep, FullTurn);
        var count = Math.Max(1, (int)Math.Ceiling(sweep / MaxSegmentDegrees - 1e-9));
        double step = sweep / count * Math.PI / 180, start = startDegrees * Math.PI / 180;
        var pull = 4.0 / 3 * Math.Tan(step / 4) * radius;
        var cubics = new Cubic[count];
        for (var i = 0; i < count; i++)
        {
            double a = start + i * step, b = a + step;
            PointD from = new(center.X + radius * Math.Cos(a), center.Y + radius * Math.Sin(a)),
                   to = new(center.X + radius * Math.Cos(b), center.Y + radius * Math.Sin(b));
            cubics[i] = new Cubic(from, new PointD(from.X - pull * Math.Sin(a), from.Y + pull * Math.Cos(a)),
                                  new PointD(to.X + pull * Math.Sin(b), to.Y - pull * Math.Cos(b)), to);
        }
        return cubics;
    }

    /// <summary>
    /// <c>quad(to:via:)</c> (Sources/IdleStage.swift:115-121): the quadratic from <paramref name="from"/> to
    /// <paramref name="to"/> pulled toward <paramref name="via"/>, as the cubic with both controls two thirds of
    /// the way to it.
    /// </summary>
    public static Cubic Quad(PointD from, PointD to, PointD via) =>
        new(from, new PointD((from.X + 2 * via.X) / 3, (from.Y + 2 * via.Y) / 3),                     // Sources/IdleStage.swift:118
            new PointD((to.X + 2 * via.X) / 3, (to.Y + 2 * via.Y) / 3), to);                            // Sources/IdleStage.swift:119

    /// <summary>
    /// <c>NSBezierPath(ovalIn:)</c>: the oval in <paramref name="rect"/> as four quarter arcs, counterclockwise
    /// from the middle of its right edge back to it.
    /// </summary>
    public static IReadOnlyList<Cubic> Oval(RectD rect)
    {
        double rx = rect.Width / 2, ry = rect.Height / 2;
        PointD Stretch(PointD p) => new(rect.MidX + rx * p.X, rect.MidY + ry * p.Y);
        return Arc(new PointD(0, 0), 1, 0, FullTurn)
            .Select(c => new Cubic(Stretch(c.Start), Stretch(c.Control1), Stretch(c.Control2), Stretch(c.End)))
            .ToArray();
    }
}
