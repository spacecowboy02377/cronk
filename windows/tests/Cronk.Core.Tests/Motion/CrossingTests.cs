using Cronk.Core.Motion;

namespace Cronk.Core.Tests.Motion;

public class CrossingTests
{
    private static readonly PointD Home = new(600, 40);

    private static Crossing Leaving(double scale = 1, double edge = 1440) => new(Home, Home, edge, scale, false, 1);
    private static Crossing Entering(double scale = 1, double edge = 1440, double sign = 1) => new(new PointD(edge, Home.Y), Home, edge, scale, true, sign);

    [Fact] public void TheRunTakesItsDistanceAt920PointsASecondWithinLimits()
    {
        Assert.Equal(840 / 920.0, Leaving().RunTime, 12);
        Assert.Equal(0.60, Leaving(edge: 700).RunTime);           // a short hop still takes 0.6 s
        Assert.Equal(1.65, Leaving(edge: 9000).RunTime);          // a long one at most 1.65 s
        Assert.Equal(840 / (920 * 1.5), Leaving(1.5).RunTime, 12);
    }

    [Fact] public void ComingBackRunsThenSkidsFor74Frames()
    {
        var path = Entering();
        Assert.Equal(path.RunTime + 74.0 / 60, path.Length, 12);
        Assert.Equal(Math.Max(0.85, 0.24 + path.RunTime * 0.72), Leaving().Length, 12);
        Assert.Equal(0.85, Leaving(edge: 700).Length);
    }

    [Fact] public void LeavingSwipesAwayToTheEdgeWithAHop()
    {
        var path = Leaving();
        Assert.Equal((Home, "Swipe_Away", 0), path.Sample(0));
        Assert.Equal((Home, "Swipe_Away", 0), path.Sample(-2));       // before the trip starts
        Assert.Equal((Home, "Swipe_Away", 10), path.Sample(0.17));    // a beat's wind-up in place
        var (end, clip, frame) = path.Sample(path.Length);
        Assert.Equal(1440, end.X, 9);
        Assert.Equal(Home.Y, end.Y, 9);
        Assert.Equal(("Swipe_Away", 50), (clip, frame));                // the clip holds its last frame
        // Half-way, slide = 0.25 × (1.45 − 0.225) and the hop is at its 4 pt top.
        var half = 0.17 + (path.Length - 0.17) / 2;
        var mid = path.Sample(half).Point;
        Assert.Equal(Home.X + 840 * 0.25 * 1.225, mid.X, 9);
        Assert.Equal(Home.Y + 4, mid.Y, 9);
    }

    [Fact] public void ComingBackDashesInOvershootsAndSettles()
    {
        var path = Entering();
        Assert.Equal((new PointD(1440, Home.Y), "Alert_Dash", 0), path.Sample(0));
        var dash = path.Sample(path.RunTime / 2);
        Assert.Equal((1440 + Home.X) / 2, dash.Point.X, 9);
        Assert.Equal(("Alert_Dash", (int)(path.RunTime / 2 * 60) % 40), (dash.Clip, dash.Frame));
        Assert.Equal((Home, "Alert_Skid", 0), path.Sample(path.RunTime));
        // The overshoot peaks 0.3 s into the brake: −sign × min(57 × scale, a quarter of the run).
        var peak = path.Sample(path.RunTime + 0.30);
        Assert.Equal(Home.X - 57, peak.Point.X, 9);
        Assert.Equal("Alert_Skid", peak.Clip);
        Assert.InRange(peak.Frame, 17, 18);                         // 0.3 s in, give or take rounding
        var settled = path.Sample(path.Length);
        Assert.Equal(Home.X, settled.Point.X, 9);
        Assert.Equal(("Alert_Skid", 73), (settled.Clip, settled.Frame));
    }

    [Fact] public void TheOvershootScalesAndShrinksForShortRuns()
    {
        Assert.Equal(Home.X - 57 * 1.5, Entering(1.5).Sample(Entering(1.5).RunTime + 0.30).Point.X, 9);
        var near = Entering(edge: 700);                             // 100 pt away: a 25 pt overshoot
        Assert.Equal(Home.X - 25, near.Sample(near.RunTime + 0.30).Point.X, 9);
        var fromLeft = Entering(edge: -244, sign: -1);              // from the left edge it overshoots right
        Assert.Equal(Home.X + 57, fromLeft.Sample(fromLeft.RunTime + 0.30).Point.X, 9);
    }
}
