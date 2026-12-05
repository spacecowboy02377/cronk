using Cronk.Core.Art;
using Cronk.Core.Motion;

namespace Cronk.Core.Tests.Motion;

/// <summary>
/// The geometry of the desk accents (Sources/DeskMotion.swift:101-382: star, angerVein, puff, marchMarks,
/// stompDust, slamBurst, poofNote and drawAccents) as marks for the App to stroke and fill. Expected values
/// are worked by hand from the Swift.
/// </summary>
public class DeskAccentsTests
{
    private static readonly RectD Picture = new(25, -4, 194, 194);
    private const double W = 194;

    private static PointD At(double x, double y, bool mirrored = false) => new(25 + (mirrored ? 1 - x : x) * W, -4 + y * W);

    private static void Near(PointD expected, PointD actual)
    {
        Assert.Equal(expected.X, actual.X, 9);
        Assert.Equal(expected.Y, actual.Y, 9);
    }

    private static void Near(Ink expected, Ink actual)
    {
        Assert.Equal(expected.Rgb, actual.Rgb);
        Assert.Equal(expected.Alpha, actual.Alpha, 9);
    }

    private static void Near(RectD expected, RectD actual)
    {
        Near(expected.Origin, actual.Origin);
        Assert.Equal(expected.Width, actual.Width, 9);
        Assert.Equal(expected.Height, actual.Height, 9);
    }

    private static void Near(Cubic expected, Cubic actual)
    {
        Near(expected.Start, actual.Start); Near(expected.Control1, actual.Control1);
        Near(expected.Control2, actual.Control2); Near(expected.End, actual.End);
    }

    private static ClipInfo Clip(string name, int frames = 200) => new(name, frames, 60, 288, 8, null);

    private static ClipInfo Routine(string name, IReadOnlyList<double[]> accent, IReadOnlyList<double>? beats = null) =>
        Clip(name) with { Routine = new RoutineInfo("t", "f", false) { Accent = accent, Beats = beats } };

    [Fact] public void AStarAlternatesLongPointsAndShortOnesAQuarterAsLong()
    {
        var points = DeskAccents.Star(new PointD(10, 20), 4);
        Assert.Equal(8, points.Count);
        Near(new PointD(14, 20), points[0]);
        Near(new PointD(10 + Math.Cos(Math.PI / 4) * 1.04, 20 + Math.Sin(Math.PI / 4) * 1.04), points[1]);
        Near(new PointD(10, 24), points[2]);
        Near(new PointD(6, 20), points[4]);
        Near(new PointD(10, 16), points[6]);
    }

    [Fact] public void TheVeinIsFourCurvesTurnedAQuarterEach()
    {
        var strokes = DeskAccents.AngerVein(new PointD(0, 0), 10);
        Assert.Equal(4, strokes.Count);
        Near(new Cubic(new(9.5, 2.2), new(5, 2.2), new(2.2, 4.6), new(2.2, 9.5)), strokes[0]);
        Near(new Cubic(new(-2.2, 9.5), new(-2.2, 5), new(-4.6, 2.2), new(-9.5, 2.2)), strokes[1]);
        Near(new Cubic(new(-9.5, -2.2), new(-5, -2.2), new(-2.2, -4.6), new(-2.2, -9.5)), strokes[2]);
        var vein = new VeinMark(new PointD(0, 0), 10, 0.4);
        Assert.Equal(2.6, vein.Width, 12);
        Assert.Equal(new Ink(0xe76165, 0.4), vein.Ink);
    }

    [Fact] public void APuffIsThreeLobesWithARimThatNeverThins()
    {
        var dust = new PuffMark(new PointD(100, 50), 10, PuffKind.Dust);
        Near(new RectD(87, 42.5, 15, 15), dust.Ovals[0]);
        Near(new RectD(90, 43, 20, 20), dust.Ovals[1]);
        Near(new RectD(98, 42.5, 15, 15), dust.Ovals[2]);
        Assert.Equal((0xa38a63, 0xeee4cb), (dust.Rim, dust.Fill));
        Assert.Equal(2.6, dust.RimWidth, 12);
        var steam = new PuffMark(new PointD(100, 50), 2, PuffKind.Steam);
        Near(new RectD(98.8 - 1.6, 48.4, 3.2, 3.2), steam.Ovals[0]);
        Near(new RectD(98, 48.7, 4, 4), steam.Ovals[1]);
        Near(new RectD(101.2 - 1.6, 48.4, 3.2, 3.2), steam.Ovals[2]);
        Assert.Equal((0x8d9ea3, 0xfbfaf6, 1.2), (steam.Rim, steam.Fill, steam.RimWidth));
    }

    [Fact] public void AStompKicksTwoCloudsOutAndFlicksThreeLinesForHalfItsLife()
    {
        var foot = new PointD(100, 50);
        var dust = DeskAccents.StompDust(foot, 0.25, 40);
        Assert.Equal(0.75, dust.Alpha, 12);
        Assert.Equal(5, dust.Marks.Count);
        var (left, right) = (Assert.IsType<PuffMark>(dust.Marks[0]), Assert.IsType<PuffMark>(dust.Marks[1]));
        Near(new PointD(75, 53.5), left.Center);
        Near(new PointD(125, 53.5), right.Center);
        Assert.Equal((5.9, PuffKind.Dust), (Math.Round(left.Radius, 12), left.Kind));
        var angles = new[] { 0.35, Math.PI / 2, Math.PI - 0.35 };
        for (var i = 0; i < 3; i++)
        {
            var line = Assert.IsType<LineMark>(dust.Marks[2 + i]);
            Near(new PointD(100 + Math.Cos(angles[i]) * 28, 60 + 0.6 * Math.Sin(angles[i]) * 28), line.From);
            Near(new PointD(100 + Math.Cos(angles[i]) * 34, 60 + 0.6 * Math.Sin(angles[i]) * 34), line.To);
            Assert.Equal(2.8, line.Width, 12);
            Assert.Equal(new Ink(0x8f7653), line.Ink);
        }
        Assert.Equal(2, DeskAccents.StompDust(foot, 0.5, 40).Marks.Count);
        Assert.Equal(0, DeskAccents.StompDust(foot, 0, 40).Alpha);
        Assert.Equal(1.2, Assert.IsType<LineMark>(DeskAccents.StompDust(foot, 0.25, 10).Marks[2]).Width);
    }

    [Fact] public void ASlamBurstsThreeCloudsAndTwoLinesFromUnderEachCorner()
    {
        var burst = DeskAccents.SlamBurst(new PointD(10, 0), new PointD(50, 0), 0.25, 20);
        Assert.Equal(0.75, burst.Alpha, 12);
        Assert.Equal(10, burst.Marks.Count);
        double[] reach = [3.5, 11.75, 20], rise = [1.9, 1.425, 0.95], size = [4.1, 3.198, 2.296];
        for (var k = 0; k < 3; k++)
        {
            var outward = Assert.IsType<PuffMark>(burst.Marks[k]);
            Near(new PointD(10 - reach[k], rise[k]), outward.Center);
            Assert.Equal(size[k], outward.Radius, 9);
            Near(new PointD(50 + reach[k], rise[k]), Assert.IsType<PuffMark>(burst.Marks[5 + k]).Center);
        }
        var line = Assert.IsType<LineMark>(burst.Marks[3]);
        Near(new PointD(10 - Math.Cos(0.25) * 10.5, 2 + Math.Sin(0.25) * 10.5), line.From);
        Near(new PointD(10 - Math.Cos(0.25) * 15, 2 + Math.Sin(0.25) * 15), line.To);
        Assert.Equal((1.6, new Ink(0x8f7653)), (Math.Round(line.Width, 12), line.Ink));
        Near(new PointD(50 + Math.Cos(0.75) * 10.5, 2 + Math.Sin(0.75) * 10.5), Assert.IsType<LineMark>(burst.Marks[9]).From);
        Assert.Equal(6, DeskAccents.SlamBurst(new PointD(10, 0), new PointD(50, 0), 0.5, 20).Marks.Count);
    }

    private static double[] MarchRowWith(double nx, double ny, double vein, double huff)
    {
        var row = Enumerable.Repeat(-1.0, MarchRow.Count).ToArray();
        (row[MarchRow.Nose], row[MarchRow.Nose + 1]) = (nx, ny);
        (row[MarchRow.Crown], row[MarchRow.Crown + 1]) = (0.5, 0.8);
        (row[MarchRow.Centre], row[MarchRow.Centre + 1]) = (0.5, 0.7);
        (row[MarchRow.Vein], row[MarchRow.Huff]) = (vein, huff);
        return row;
    }

    [Fact] public void InProfileTheVeinSitsBehindHisCrownAndTheSteamBlowsAlongHisSnout()
    {
        static PointD Plate(double x, double y) => new(100 * x, 100 * y);
        var marks = DeskAccents.MarchMarks(MarchRowWith(0.6, 0.7, 0.5, 0.36), 0, Plate);
        Assert.Equal(2, marks.Count);
        var vein = Assert.IsType<VeinMark>(marks[0]);
        Near(new PointD(46, 75.5), vein.Center);
        Assert.Equal((1.6, 0.5), (Math.Round(vein.Radius, 12), vein.Alpha));
        var steam = Assert.IsType<LayerMark>(marks[1]);
        Assert.Equal(0.95 * 0.64, steam.Alpha, 12);
        var (back, front) = (Assert.IsType<PuffMark>(steam.Marks[0]), Assert.IsType<PuffMark>(steam.Marks[1]));
        Near(new PointD(66.9, 71.26), back.Center);
        Assert.Equal((1.5232, PuffKind.Steam), (Math.Round(back.Radius, 12), back.Kind));
        var n = Math.Sqrt(1.25);
        Near(new PointD(60 + 6.9 / n, 70 + 0.5 * 6.9 / n + 1.26), front.Center);
        Assert.Equal(1.792, front.Radius, 12);
        // The vein throbs with the frame.
        Assert.Equal(1.6 * (1 + 0.13 * Math.Sin(10 * 0.27)), Assert.IsType<VeinMark>(DeskAccents.MarchMarks(MarchRowWith(0.6, 0.7, 0.5, -1), 10, Plate)[0]).Radius, 12);
    }

    [Fact] public void FacingYouTheSteamBlowsOutPastBothCheeks()
    {
        static PointD Plate(double x, double y) => new(100 * x, 100 * y);
        var marks = DeskAccents.MarchMarks(MarchRowWith(0.5, 0.65, 0, 0.36), 0, Plate);
        var steam = Assert.IsType<LayerMark>(Assert.Single(marks));       // no vein at strength 0
        var n = Math.Sqrt(1 + 0.15 * 0.15);
        const double reach = (0.15 + 0.35 + 0.54) * 10;
        Near(new PointD(50 - reach / n, 65 - 0.15 * reach / n + 0.36), Assert.IsType<PuffMark>(steam.Marks[0]).Center);
        Near(new PointD(50 + reach / n, 65 - 0.15 * reach / n + 0.36), Assert.IsType<PuffMark>(steam.Marks[1]).Center);
        Assert.Empty(DeskAccents.MarchMarks(MarchRowWith(0.5, 0.65, 0, -1), 0, Plate));
    }

    [Fact] public void TheNotePoofsFromTheMiddleOfItsBoardAndShrinksAwayFirst()
    {
        double[] board = [0.2, 0.1, 0.6, 0.1, 0.6, 0.3, 0.2, 0.3];
        var poof = DeskAccents.PoofNote(board, Picture, false, 0.05)!.Value;
        Near(new PointD(25 + 0.4 * W, -4 + 0.2 * W), poof.Centre);
        Assert.Equal((0.5, 1.0), (poof.Shrink, poof.Scale));
        Near(new PointD(25 + 0.6 * W, -4 + 0.2 * W), DeskAccents.PoofNote(board, Picture, true, 0.05)!.Value.Centre);
        Assert.Equal(0, DeskAccents.PoofNote(board, Picture, false, 0.1)!.Value.Shrink);
        Assert.Equal(2, DeskAccents.PoofNote(board, new RectD(0, 0, 388, 388), false, 0.5)!.Value.Scale);
        Assert.Null(DeskAccents.PoofNote(board[..7], Picture, false, 0.05));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void SleepingOnHisBackTwoZsRiseAndFadeOutOfStep(bool mirrored)
    {
        var marks = DeskAccents.Accents("Sleep_Back", 0, Picture, mirrored, Clip("Sleep_Back"));
        Assert.Equal(2, marks.Count);
        var (first, second) = (Assert.IsType<GlyphMark>(marks[0]), Assert.IsType<GlyphMark>(marks[1]));
        Near(At(0.82, 0.48, mirrored), first.Origin);
        Assert.Equal(("z", GlyphWeight.Bold), (first.Text, first.Weight));
        Assert.Equal(W * 0.045, first.Size, 12);
        Near(new Ink(0x83a6a3, 0), first.Ink);
        Near(At(0.82 + 0.065 * 0.5, 0.48 + 0.07, mirrored), second.Origin);
        Assert.Equal(W * (0.045 + 0.017), second.Size, 12);
        Near(new Ink(0x83a6a3, 0.9), second.Ink);
    }

    [Fact] public void NudgesAskWaveOrFumeOnceTheyStartAndUntilTheyEnd()
    {
        var tap = Assert.IsType<GlyphMark>(Assert.Single(DeskAccents.Accents("Nudge_Tap", 14, Picture, false, Clip("Nudge_Tap", 60))));
        Near(At(0.70, 0.74), tap.Origin);
        Assert.Equal(("?", GlyphWeight.Heavy, new Ink(0x976a3b, 1)), (tap.Text, tap.Weight, tap.Ink));
        Assert.Equal(W * 0.115, tap.Size, 12);
        // Fading out over the last 17 frames: at 50 of 60, 1 − smooth(7 / 14).
        Assert.Equal(0.5, Assert.IsType<GlyphMark>(DeskAccents.Accents("Nudge_Tap", 50, Picture, false, Clip("Nudge_Tap", 60))[0]).Ink.Alpha, 12);
        var wave = DeskAccents.Accents("Nudge_Wave", 14, Picture, false, Clip("Nudge_Wave", 60)).Cast<LineMark>().ToList();
        Assert.Equal(3, wave.Count);
        Near(At(0.28, 0.68), wave[0].From);
        Near(At(0.23, 0.68), wave[0].To);
        Near(At(0.245, 0.75), wave[2].From);
        Near(At(0.195, 0.80), wave[2].To);
        Assert.Equal((W * 0.016, new Ink(0xf6b957, 1)), (wave[0].Width, wave[0].Ink));
        Assert.Empty(DeskAccents.Accents("Nudge_Fuss", 0, Picture, false, Clip("Nudge_Fuss", 60)));   // no vein before it starts
        foreach (var clip in new[] { "Nudge_Fuss", "Berry_Tantrum" })
        {
            var vein = Assert.IsType<VeinMark>(Assert.Single(DeskAccents.Accents(clip, 14, Picture, false, Clip(clip, 60))));
            Near(At(0.31, 0.72 + 0.014 * Math.Sin(14 * 0.19)), vein.Center);
            Assert.Equal((W * 0.036 * (1 + 0.13 * Math.Sin(14 * 0.27)), 1.0), (vein.Radius, vein.Alpha));
        }
    }

    [Theory, InlineData(false), InlineData(true)]
    public void ABiteSparklesFromHisLipForTwentyOneFrames(bool mirrored)
    {
        var info = Clip("Berry_Eat", 60) with { Bite = 10, Mouth = Enumerable.Repeat(new[] { 0.5, 0.4 }, 60).ToList() };
        Assert.Empty(DeskAccents.Accents("Berry_Eat", 9, Picture, mirrored, info));
        Assert.Empty(DeskAccents.Accents("Berry_Eat", 31, Picture, mirrored, info));
        Assert.Empty(DeskAccents.Accents("Berry_Eat", 10, Picture, mirrored, info));       // they pop from nothing
        var stars = DeskAccents.Accents("Berry_Eat", 20, Picture, mirrored, info).Cast<StarMark>().ToList();
        Assert.Equal(3, stars.Count);
        double t = 10.0 / 21, d = (0.035 + t * 0.10) * W, pop = Math.Sin(Math.PI * t);
        var mouth = DeskMotion.Lip(info, 10, Picture, mirrored);
        Near(new PointD(mouth.X + Math.Cos(1.03) * d * (mirrored ? -1 : 1), mouth.Y + Math.Sin(1.03) * d), stars[1].Center);
        Assert.Equal(0.037 * W * pop, stars[1].Radius, 12);
        Near(new Ink(0xffcd50, 1 - t), stars[1].Ink);
        Assert.Equal(0.021 * W * pop, stars[2].Radius, 12);
        Near(new Ink(0xfff0b9, 1 - t), stars[2].Ink);
    }

    [Fact] public void ARepliesHopAndANewChatSparkleThreeStarsAboutTheirPeaks()
    {
        Assert.Empty(DeskAccents.Accents("Reply_Hop", 15, Picture, false, Clip("Reply_Hop")));
        var stars = DeskAccents.Accents("Reply_Hop", 32, Picture, false, Clip("Reply_Hop")).Cast<StarMark>().ToList();
        Assert.Equal(3, stars.Count);
        for (var k = 0; k < 3; k++)
        {
            Near(At(0.22 + k * 0.27 + (k - 1) * 0.025, 0.68 + 0.13 * Math.Sin(k * 2) + 0.09), stars[k].Center);
            Assert.Equal(W * (k == 1 ? 0.030 : 0.023), stars[k].Radius, 12);
            Near(new Ink(k == 1 ? 0xf2a2a4 : 0xf5bd51, 1), stars[k].Ink);
        }
        // New_Chat peaks a second time at 44.
        var late = DeskAccents.Accents("New_Chat", 50, Picture, false, Clip("New_Chat")).Cast<StarMark>().ToList();
        Near(new Ink(0xf5bd51, Math.Sin(Math.PI * 6 / 34)), late[0].Ink);
        var early = DeskAccents.Accents("New_Chat", 41, Picture, false, Clip("New_Chat")).Cast<StarMark>().ToList();
        Near(new Ink(0xf5bd51, Math.Sin(Math.PI * 26 / 34)), early[0].Ink);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void ADashKicksUpPuffsBehindHimAndSweatsADrop(bool mirrored)
    {
        var marks = DeskAccents.Accents("Alert_Dash", 25, Picture, mirrored, Clip("Alert_Dash"));
        Assert.Equal(4, marks.Count);
        for (var i = 0; i < 3; i++)
        {
            var age = (0.25 + i / 3.0) % 1;
            var oval = Assert.IsType<OvalMark>(marks[i]);
            var p = At(0.22 - age * 0.15, 0.09 + 0.07 * age, mirrored);
            var r = (0.012 + age * 0.025) * W;
            Near(new RectD(p.X - r, p.Y - r / 2, 2 * r, r), oval.Rect);
            Near(new Ink(0xe5d5a2, (1 - age) * 0.70), oval.Ink);
        }
        var drop = Assert.IsType<DropMark>(marks[3]);
        var c = At(0.30 - 0.0125, 0.74, mirrored);
        var s = W * 0.017 * 0.93;
        Near(new Cubic(new(c.X, c.Y + 2 * s), new(c.X + s, c.Y + 0.3 * s), new(c.X + 1.5 * s, c.Y - s), new(c.X, c.Y - s)), drop.Outline[0]);
        Near(new Cubic(new(c.X, c.Y - s), new(c.X - 1.6 * s, c.Y - s), new(c.X - s, c.Y), new(c.X, c.Y + 2 * s)), drop.Outline[1]);
        Near(new Ink(0x99def0, 0.875), drop.Ink);
        Assert.Equal(3, DeskAccents.Accents("Swipe_Away", 25, Picture, mirrored, Clip("Swipe_Away")).Count);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void ASkidFlicksThreeStreaksForwardWhileItLasts(bool mirrored)
    {
        Assert.Empty(DeskAccents.Accents("Alert_Skid", 5, Picture, mirrored, Clip("Alert_Skid")));
        Assert.Empty(DeskAccents.Accents("Alert_Skid", 31, Picture, mirrored, Clip("Alert_Skid")));
        var lines = DeskAccents.Accents("Alert_Skid", 18, Picture, mirrored, Clip("Alert_Skid")).Cast<LineMark>().ToList();
        Assert.Equal(3, lines.Count);
        for (var i = 0; i < 3; i++)
        {
            var p = At(0.71 + 0.054 * i + 0.0225, 0.76 + 0.054 * (2 - i) + 0.03, mirrored);
            Near(p, lines[i].From);
            Near(new PointD(p.X + (mirrored ? -1 : 1) * W * 0.037, p.Y + W * 0.054), lines[i].To);
            Assert.Equal((W * 0.016, new Ink(0xffb94d, 1)), (lines[i].Width, lines[i].Ink));
        }
    }

    [Theory, InlineData(false), InlineData(true)]
    public void AToeCheckGlintsTwoStarsAtItsMark(bool mirrored)
    {
        var info = Routine("Life_ToeCheck", Enumerable.Repeat(new[] { 0.4, 0.2 }, 200).ToList());
        Assert.Empty(DeskAccents.Accents("Life_ToeCheck", 96, Picture, mirrored, info));
        var stars = DeskAccents.Accents("Life_ToeCheck", 110, Picture, mirrored, info).Cast<StarMark>().ToList();
        Assert.Equal(2, stars.Count);
        var shine = Math.Sin(Math.PI * 13 / 27);
        var p = At(0.4, 0.2, mirrored);
        Near(new PointD(p.X + (mirrored ? 1 : -1) * 0.026 * W, p.Y + 0.018 * W), stars[0].Center);
        Assert.Equal(W * 0.032 * shine, stars[0].Radius, 12);
        Assert.Equal(W * 0.019 * shine, stars[1].Radius, 12);
        Near(new Ink(0xffdb70, shine), stars[0].Ink);
        Near(new Ink(0xfff9d7, shine), stars[1].Ink);
    }

    [Fact] public void AccentsKeyOnTheSourceBeatRoundedHalfAway()
    {
        // Sample 5 shows beat 100.5: frame 101 (half away from zero), not 100.
        var beats = Enumerable.Range(0, 200).Select(i => i == 5 ? 100.5 : 0.0).ToList();
        var info = Routine("Life_ToeCheck", Enumerable.Repeat(new[] { 0.4, 0.2 }, 200).ToList(), beats);
        var star = Assert.IsType<StarMark>(DeskAccents.Accents("Life_ToeCheck", 5, Picture, false, info)[0]);
        Assert.Equal(W * 0.032 * Math.Sin(Math.PI * 4 / 27), star.Radius, 12);
    }

    [Fact] public void SquatsSweatADropThatFallsAndFades()
    {
        var info = Routine("Life_Squats", Enumerable.Repeat(new[] { 0, 0, 0, 0, 0, 0, 0.45, 0.25 }, 200).ToList());
        var drop = Assert.IsType<DropMark>(Assert.Single(DeskAccents.Accents("Life_Squats", 132, Picture, false, info)));
        var p = At(0.45, 0.25);
        p = new PointD(p.X - (0.033 + 0.011) * W, p.Y + (0.036 - 0.094 * 0.25) * W);
        var r = 0.017 * W;
        Near(new Cubic(new(p.X + r * 0.30, p.Y + r * 1.9), new(p.X - r * 0.35, p.Y + r * 0.88), new(p.X - r * 1.75, p.Y - r * 0.86), new(p.X, p.Y - r)), drop.Outline[0]);
        Near(new Cubic(new(p.X, p.Y - r), new(p.X + r * 1.3, p.Y - r), new(p.X + r * 0.93, p.Y + r), new(p.X + r * 0.30, p.Y + r * 1.9)), drop.Outline[1]);
        Assert.Equal(new Ink(0x9cd6e0), drop.Ink);
        // Only those two clips read an eight-value mark.
        Assert.Empty(DeskAccents.Accents("Life_Other", 132, Picture, false, info with { Name = "Life_Other" }));
    }

    [Fact] public void TheSignMarchFollowsItsRow()
    {
        var row = MarchRowWith(0.6, 0.7, 0.5, 0.36);
        var info = Routine("Life_SignMarch", Enumerable.Repeat(row, 200).ToList());
        var marks = DeskAccents.Accents("Life_SignMarch", 40, Picture, true, info);
        var expected = DeskAccents.MarchMarks(row, 40, (x, y) => At(x, y, true));
        Assert.Equal(expected.Count, marks.Count);
        Assert.Equal(Assert.IsType<VeinMark>(expected[0]), Assert.IsType<VeinMark>(marks[0]));
        Assert.Empty(DeskAccents.Accents("Life_SignMarch", 40, Picture, true, Routine("Life_SignMarch", [new double[18]])));
    }
}
