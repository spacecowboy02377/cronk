using Cronk.Core.Art;
using Cronk.Core.Motion;
using Cronk.Core.Stage;
using static Cronk.Core.Tests.Stage.Close;

namespace Cronk.Core.Tests.Stage;

/// <summary>
/// What the stage draws over him and his prop plate (Sources/IdleStage.swift:50-110, <c>front</c>, and
/// Sources/IdleHandProps.swift:27-49). The hand-made routine has one sample per beat and the same accent row
/// throughout, so its sockets are (19.4, 38.8), (58.2, 77.6) and (97, 116.4).
/// </summary>
public class StageFrontTests
{
    private static readonly RoutineInfo Still = StageArt.Flat(240, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6);

    private static IReadOnlyList<AccentMark> Front(string name, int sample) => IdleStageMarks.Front(name, sample, Still);

    public static TheoryData<string, int[]> Windows => new()
    {
        { "Life_PawWash", [191, 209] },
        { "Life_Backpedal", [92, 109] },
        { "Life_CheekScratch", [15, 23, 25, 33, 36, 44, 50, 58, 65, 73] },
        { "Life_Hiccups", [19, 33, 51, 65, 144, 158] },
        { "Life_BellyPat", [24, 33, 35, 44, 47, 56, 58, 67, 69, 87, 125, 148] },
    };

    [Theory, MemberData(nameof(Windows))]
    public void RealMarksShowOnlyInsideTheirFrameWindows(string name, int[] windows)
    {
        var routine = StageArt.Routine(name);
        var shown = new bool[windows.Length / 2];
        for (var sample = 0; sample < routine.Accent!.Count; sample++)
        {
            var frame = StageArt.Frame(routine, sample);
            var window = Enumerable.Range(0, shown.Length).FirstOrDefault(k => frame >= windows[2 * k] && frame <= windows[2 * k + 1], -1);
            var marks = IdleStageMarks.Front(name, sample, routine);
            if (window < 0) Assert.Empty(marks);
            else if (marks.Count > 0) shown[window] = true;
        }
        Assert.DoesNotContain(false, shown);
    }

    [Fact] public void TheBellyPatsArcsGrowAndFadeAsTheSoundSpreads()
    {
        var radii = new List<double>();
        for (var sample = 24; sample <= 33; sample++)
        {
            double u = (sample - 24) / 10.0;
            var arc = Assert.IsType<PathMark>(Assert.Single(Front("Life_BellyPat", sample)));
            Near(Bezier.Arc(new PointD(19.4, 38.8), 4 + 7 * u, 216, 300), arc.Path);
            Assert.Equal(1.35 * (1 - u), arc.Width, 12);
            Near(new Ink(0xb17a3e, 0.9 * (1 - u)), arc.Ink);
            radii.Add((arc.Path[0].Start - new PointD(19.4, 38.8)).Length);
        }
        Assert.Equal(radii.Order(), radii);
        Assert.True(radii[^1] > radii[0] + 6);
        var far = Assert.IsType<PathMark>(Assert.Single(Front("Life_BellyPat", 40)));               // the far paw's pat at 35
        Near(Bezier.Arc(new PointD(58.2, 77.6), 7.5, 252, 336), far.Path);
        Assert.Equal(2, Front("Life_BellyPat", 78).Count);                                         // one fading as the next lands
        Assert.Empty(Front("Life_BellyPat", 34));
    }

    [Fact] public void TheBellyAnswersWithATwoStrokeTrillWhereTheNearPawPlayed()
    {
        double u = 11 / 23.0, alpha = Math.Sin(Math.PI * u);
        var marks = Front("Life_BellyPat", 136);
        Assert.Equal(2, marks.Count);
        for (var i = 0; i < 2; i++)
        {
            var line = Assert.IsType<PathMark>(marks[i]);
            var x = 19.4 - 4 - 3 * i - 4 * u;
            Near(Bezier.Quad(new PointD(x, 36.8), new PointD(x - 0.5, 43.8), via: new PointD(x - 2.6, 40.8)), Assert.Single(line.Path));
            Assert.Equal(1.15, line.Width);
            Near(new Ink(0x9a6b45, alpha * (i == 0 ? 1 : 0.65)), line.Ink);
        }
        Assert.Empty(Front("Life_BellyPat", 149));
    }

    [Fact] public void HiccupPuffsArePlacedOvalsTiltedBack()
    {
        double u = 7 / 15.0, size = 0.68;
        var puff = Assert.IsType<PlacedMark>(Assert.Single(Front("Life_Hiccups", 26)));
        Near(new PointD(97 + 8 + 13 * u, 116.4 + 5 + 14 * u), puff.Origin);
        Assert.Equal(-0.3, puff.Angle);
        Assert.Equal(Math.Sin(Math.PI * u), puff.Alpha, 12);
        var ring = Assert.IsType<PathMark>(Assert.Single(puff.Marks));
        Near(Bezier.Oval(new RectD(-4 * size, -2.8 * size, (8 + 7 * u) * size, (5 + 4 * u) * size)), ring.Path);
        Assert.Equal(1.25 * (1 - u), ring.Width, 12);
        Near(new Ink(0xd1ae87), ring.Ink);
        var last = Assert.IsType<PlacedMark>(Assert.Single(Front("Life_Hiccups", 150)));            // the third is full size
        Near(Bezier.Oval(new RectD(-4, -2.8, 8 + 7 * 0.4, 5 + 4 * 0.4)), Assert.IsType<PathMark>(Assert.Single(last.Marks)).Path);
        Assert.Empty(Front("Life_Hiccups", 19));                                                   // not yet visible
        Assert.Empty(Front("Life_Hiccups", 34));
    }

    [Fact] public void ScratchMarksAreTwoHooksPlacedAtThePaw()
    {
        var u = 4 / 9.0;
        var scratch = Assert.IsType<PlacedMark>(Assert.Single(Front("Life_CheekScratch", 29)));
        Near(new PointD(16.4, 40.8), scratch.Origin);
        Assert.Equal(-0.4, scratch.Angle);
        Assert.Equal(Math.Sin(Math.PI * u), scratch.Alpha, 12);
        Assert.Equal(2, scratch.Marks.Count);
        for (var j = 0; j < 2; j++)
        {
            var hook = Assert.IsType<PathMark>(scratch.Marks[j]);
            double x = 3 * j - 5;
            Near(Bezier.Quad(new PointD(x, 6 + u * 3), new PointD(x - 1.6, 1 + u * 2), via: new PointD(x - 2.5, 4)), Assert.Single(hook.Path));
            Assert.Equal((1.15, new Ink(0xb17e4b)), (hook.Width, hook.Ink));
        }
        Assert.Empty(Front("Life_CheekScratch", 24));
        Assert.Empty(Front("Life_CheekScratch", 25));                                              // sin(0): not yet visible
    }

    [Fact] public void PawDropsFlickOffInTwoArcs()
    {
        var drops = Front("Life_PawWash", 200);
        Assert.Equal(2, drops.Count);
        Near(new RectD(12.9 - 0.85, 41.55 - 1.1, 1.7, 2.2), Assert.IsType<OvalMark>(drops[0]).Rect);
        Near(new RectD(8.4 - 0.65, 45.55 - 1.1, 1.3, 2.2), Assert.IsType<OvalMark>(drops[1]).Rect);
        Near(new Ink(0x8dd3d1, 0.5), Assert.IsType<OvalMark>(drops[1]).Ink);
        Near(new RectD(19.4 - 1.7, 38.8 - 2.2, 3.4, 4.4), Assert.IsType<OvalMark>(Front("Life_PawWash", 191)[0]).Rect);
        Assert.Empty(Front("Life_PawWash", 190));
        Assert.Empty(Front("Life_PawWash", 210));
    }

    [Fact] public void TheBubblePopsIntoSevenFallingStreaks()
    {
        double u = 8 / 17.0, d = 24 + 13 * u, fall = 6 * u * u;
        var centre = new PointD(97 + 24 * 0.89, 116.4 + 24 * 0.17);
        var streaks = Front("Life_Backpedal", 100);
        Assert.Equal(7, streaks.Count);
        for (var i = 0; i < 7; i++)
        {
            var streak = Assert.IsType<LineMark>(streaks[i]);
            double a = i * 2 * Math.PI / 7 + 0.16, dx = Math.Cos(a), dy = Math.Sin(a);
            Near(new PointD(centre.X + dx * d, centre.Y + dy * d - fall), streak.From);
            Near(new PointD(centre.X + dx * (d + 5 * (1 - u)), centre.Y + dy * (d + 5 * (1 - u)) - fall), streak.To);
            Assert.Equal(2 * (1 - u), streak.Width, 12);
            Near(new Ink(i % 2 == 0 ? 0xe9a4bb : 0xe98e88, 1 - u), streak.Ink);
        }
        Assert.Empty(Front("Life_Backpedal", 91));
        Assert.Empty(Front("Life_Backpedal", 110));
    }

    [Fact] public void OtherRoutinesDrawNothingInFront()
    {
        Assert.Empty(Front("Life_ShadowBox", 26));
        Assert.Empty(Front("Life_SignMarch", 100));
        Assert.Empty(Front("Life_Unknown", 100));
    }
}
