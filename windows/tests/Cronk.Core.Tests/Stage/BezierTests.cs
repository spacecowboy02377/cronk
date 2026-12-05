using Cronk.Core.Motion;
using Cronk.Core.Stage;
using static Cronk.Core.Tests.Stage.Close;

namespace Cronk.Core.Tests.Stage;

/// <summary>
/// NSBezierPath's arcs (<c>appendArc(withCenter:radius:startAngle:endAngle:)</c>, degrees, counterclockwise),
/// ovals and Sources/IdleStage.swift's <c>quad(to:via:)</c> as cubics.
/// </summary>
public class BezierTests
{
    [Fact] public void AnArcIsQuarterTurnsAtMostAlongItsCircle()
    {
        var centre = new PointD(3, -2);
        var arc = Bezier.Arc(centre, 1, 30, 300);
        Assert.Equal(3, arc.Count);
        Near(OnCircle(centre, 1, 30), arc[0].Start, 12);
        Near(OnCircle(centre, 1, 300), arc[2].End, 12);
        for (var i = 0; i < arc.Count; i++)
        {
            Near(OnCircle(centre, 1, 120 + 90 * i), arc[i].End, 12);
            if (i > 0) Near(arc[i - 1].End, arc[i].Start, 12);
            Near(OnCircle(centre, 1, 75 + 90 * i), At(arc[i], 0.5), 9);      // counterclockwise: through the middle angle
            for (var t = 0.0; t <= 1; t += 0.05) Assert.Equal(1, (At(arc[i], t) - centre).Length, 1e-3);
        }
    }

    [Fact] public void ABellyPatArcIsOneCubicAcrossItsEightyFourDegrees()
    {
        var pad = new PointD(80, 60);
        var arc = Assert.Single(Bezier.Arc(pad, 11, 216, 300));
        Near(OnCircle(pad, 11, 216), arc.Start, 12);
        Near(OnCircle(pad, 11, 300), arc.End, 12);
        Near(OnCircle(pad, 11, 258), At(arc, 0.5), 9);
        for (var t = 0.0; t <= 1; t += 0.05) Assert.Equal(1, (At(arc, t) - pad).Length / 11, 1e-3);
    }

    [Fact] public void ACounterclockwiseArcEndingBelowItsStartGoesOnRoundThroughZero()
    {
        var origin = new PointD(0, 0);
        var arc = Assert.Single(Bezier.Arc(origin, 2, 300, 30));
        Near(OnCircle(origin, 2, 300), arc.Start, 12);
        Near(OnCircle(origin, 2, 30), arc.End, 12);
        Near(OnCircle(origin, 2, 345), At(arc, 0.5), 9);
        Assert.Equal(4, Bezier.Arc(origin, 2, 0, 720).Count);                   // a full turn at most
    }

    [Fact] public void AQuadPullsBothControlsTwoThirdsOfTheWayToItsControlPoint()
    {
        var quad = Bezier.Quad(new PointD(0, 0), new PointD(3, 0), via: new PointD(1.5, 3));
        Near(new Cubic(new(0, 0), new(1, 2), new(2, 2), new(3, 0)), quad);
        Near(new PointD(1.5, 1.5), At(quad, 0.5), 12);                          // the quadratic's own middle
    }

    [Fact] public void AnOvalIsFourQuarterArcsRoundItsRectFromItsRightEdge()
    {
        var oval = Bezier.Oval(new RectD(-4, -2.8, 8, 5));                       // centre (0, -0.3), radii 4 and 2.5
        Assert.Equal(4, oval.Count);
        Near(new PointD(4, -0.3), oval[0].Start, 12);
        Near(new PointD(0, 2.2), oval[0].End, 12);
        Near(new PointD(-4, -0.3), oval[1].End, 12);
        Near(new PointD(0, -2.8), oval[2].End, 12);
        Near(oval[0].Start, oval[3].End, 12);
        foreach (var segment in oval)
            for (var t = 0.0; t <= 1; t += 0.05)
            {
                var p = At(segment, t);
                double x = p.X / 4, y = (p.Y + 0.3) / 2.5;
                Assert.Equal(1, x * x + y * y, 1e-3);
            }
    }
}
