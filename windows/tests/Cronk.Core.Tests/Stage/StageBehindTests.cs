using Cronk.Core.Art;
using Cronk.Core.Motion;
using Cronk.Core.Stage;
using static Cronk.Core.Tests.Stage.Close;

namespace Cronk.Core.Tests.Stage;

/// <summary>
/// What the stage draws before his sprite (Sources/IdleStage.swift:19-49, <c>behind</c>) and Life_ShadowBox's near
/// punch trails after it (Sources/IdleStage.swift:135, Sources/IdleHandProps.swift:12-25). Expected values are worked
/// by hand from the Swift, in the unmirrored 194-point actor square.
/// </summary>
public class StageBehindTests
{
    private const string ShadowBox = "Life_ShadowBox", SignMarch = "Life_SignMarch";

    // The near paw (pair 0) and the far paw (pair 1) move 0.01 of the square forward each beat.
    private static readonly RoutineInfo Jabbing =
        StageArt.Rows(200, s => [0.3 + 0.01 * s, 0.5, 0.4 + 0.01 * s, 0.6, 0, 0]);

    [Fact] public void TheShadowIsHisSilhouetteSkewedOntoTheFloor()
    {
        var shadow = Assert.IsType<SilhouetteMark>(IdleStageMarks.Behind(ShadowBox, 100, StageArt.Flat(200, 0.5, 0.5, 0.5, 0.5, 0, 0))[0]);
        Assert.Equal((0.91, 0.014, 0.57, 0.23), (shadow.A, shadow.B, shadow.C, shadow.D));
        Assert.Equal(7 - 0.57 * 20, shadow.Tx, 12);
        Assert.Equal(20 * (1 - 0.23) - 1, shadow.Ty, 12);
        Near(new Ink(0x41394e, 0.42), shadow.Ink);
    }

    [Fact] public void TheShadowFadesInAndOutAndLeavesNothingWhenGone()
    {
        var still = StageArt.Flat(200, 0.5, 0.5, 0.5, 0.5, 0, 0);
        Near(new Ink(0x41394e, 0.42 * 0.5), Assert.IsType<SilhouetteMark>(Assert.Single(IdleStageMarks.Behind(ShadowBox, 10, still))).Ink);
        Near(new Ink(0x41394e, 0.42 * 0.5), Assert.IsType<SilhouetteMark>(Assert.Single(IdleStageMarks.Behind(ShadowBox, 182, still))).Ink);
        Assert.Empty(IdleStageMarks.Behind(ShadowBox, 0, still));
        Assert.Empty(IdleStageMarks.Behind(ShadowBox, 1, still));
        Assert.Empty(IdleStageMarks.Behind(ShadowBox, 192, still));
        var real = StageArt.Routine(ShadowBox);
        var fading = real.SampleAt(10);                                                                // on a fractional beat
        var t = (real.BeatAt(fading) - 1) / 18;
        Assert.InRange(t, 0.4, 0.6);
        Near(new Ink(0x41394e, 0.42 * t * t * (3 - 2 * t)), Assert.IsType<SilhouetteMark>(IdleStageMarks.Behind(ShadowBox, fading, real)[0]).Ink);
        Assert.Empty(IdleStageMarks.Behind(ShadowBox, 0, real));
        Assert.Empty(IdleStageMarks.Behind(ShadowBox, real.Accent!.Count - 1, real));
    }

    [Fact] public void TheFarPawsJabStreaksBehindHimAfterTheShadow()
    {
        var marks = IdleStageMarks.Behind(ShadowBox, 45, Jabbing);
        Assert.Equal(3, marks.Count);
        Assert.IsType<SilhouetteMark>(marks[0]);
        // pad (164.9, 116.4), three beats back (159.08, 116.4): straight back along -x, 3.2592 long.
        var (upper, lower) = (Assert.IsType<LineMark>(marks[1]), Assert.IsType<LineMark>(marks[2]));
        Near(new PointD(157.9, 119.4), upper.From); Near(new PointD(157.9 - 3.2592, 119.4), upper.To);
        Near(new PointD(157.9, 114.0), lower.From); Near(new PointD(157.9 - 3.2592, 114.0), lower.To);
        Assert.Equal(1.0, upper.Width);
        Near(new Ink(0xa46e61, 0.77), upper.Ink);
        Assert.Empty(IdleStageMarks.OverSprite(ShadowBox, 45, Jabbing));
    }

    [Fact] public void TheNearPawsJabsStreakOverHim()
    {
        var marks = IdleStageMarks.OverSprite(ShadowBox, 26, Jabbing);
        Assert.Equal(2, marks.Count);
        var (upper, lower) = (Assert.IsType<LineMark>(marks[0]), Assert.IsType<LineMark>(marks[1]));
        Near(new PointD(101.64, 100), upper.From); Near(new PointD(101.64 - 3.2592, 100), upper.To);   // pad (108.64, 97)
        Near(new PointD(101.64, 94.6), lower.From); Near(new PointD(101.64 - 3.2592, 94.6), lower.To);
        Near(new Ink(0xa46e61, 0.77), lower.Ink);
        Assert.Equal(2, IdleStageMarks.OverSprite(ShadowBox, 92, Jabbing).Count);                     // the second jab
        Assert.Single(IdleStageMarks.Behind(ShadowBox, 26, Jabbing));                                    // only the shadow behind
    }

    [Fact] public void APunchTrailNeedsAJabBackwardFastEnough()
    {
        Assert.Empty(IdleStageMarks.OverSprite(ShadowBox, 10, Jabbing));                                // between jabs
        Assert.Empty(IdleStageMarks.OverSprite(ShadowBox, 26, StageArt.Flat(200, 0.5, 0.5, 0.5, 0.5, 0, 0)));
        var slow = StageArt.Rows(200, s => [0.3 + 0.005 * s, 0.5, 0.4, 0.6, 0, 0]);                    // 2.91 points in three beats
        Assert.Empty(IdleStageMarks.OverSprite(ShadowBox, 26, slow));
        var back = StageArt.Rows(200, s => [0.3 - 0.01 * s, 0.5, 0.4, 0.6, 0, 0]);                     // moving back, not jabbing
        Assert.Empty(IdleStageMarks.OverSprite(ShadowBox, 26, back));
    }

    [Fact] public void RealJabsStreakOnlyThroughTheirPunches()
    {
        var routine = StageArt.Routine(ShadowBox);
        HashSet<int> far = [], near = [];
        for (var sample = 0; sample < routine.Accent!.Count; sample++)
        {
            var frame = StageArt.Frame(routine, sample);
            var behind = IdleStageMarks.Behind(ShadowBox, sample, routine).OfType<LineMark>().ToArray();
            if (behind.Length > 0) { Assert.Equal(2, behind.Length); far.Add(frame); }
            var over = IdleStageMarks.OverSprite(ShadowBox, sample, routine);
            if (over.Count > 0) { Assert.All(over, m => Assert.IsType<LineMark>(m)); Assert.Equal(2, over.Count); near.Add(frame); }
        }
        Assert.NotEmpty(far);
        Assert.All(far, f => Assert.InRange(f, 40, 49));
        Assert.Contains(near, f => f is >= 22 and <= 29);
        Assert.Contains(near, f => f is >= 87 and <= 96);
        Assert.All(near, f => Assert.True(f is >= 22 and <= 29 or >= 87 and <= 96, $"near trail at {f}"));
    }

    [Fact] public void AStompKicksDustBehindTheStampingFoot()
    {
        var routine = StageArt.Routine(SignMarch);
        var rows = routine.Accent!;
        foreach (var (foot, sole) in new[] { (1.0, MarchRow.SoleR), (-1.0, MarchRow.SoleL) })
        {
            var sample = Enumerable.Range(0, rows.Count).First(s =>
                rows[s][MarchRow.StompAge] > 0 && rows[s][MarchRow.StompFoot] == foot && rows[s][MarchRow.SlamAge] < 0);
            var row = rows[sample];
            var head = 194 * double.Hypot(row[MarchRow.Crown] - row[MarchRow.Centre], row[MarchRow.Crown + 1] - row[MarchRow.Centre + 1]);
            var expected = DeskAccents.StompDust(new PointD(194 * row[sole], 194 * row[sole + 1]), row[MarchRow.StompAge], head);
            var dust = Assert.IsType<LayerMark>(Assert.Single(IdleStageMarks.Behind(SignMarch, sample, routine)));
            Assert.Equal(expected.Alpha, dust.Alpha, 12);
            Assert.Equal(expected.Marks, dust.Marks);
        }
    }

    [Fact] public void TheSlamBurstsFromUnderTheNotesCorners()
    {
        var routine = StageArt.Routine(SignMarch);
        var rows = routine.Accent!;
        var sample = Enumerable.Range(0, rows.Count).First(s => rows[s][MarchRow.SlamAge] > 0);
        var row = rows[sample];
        var head = 194 * double.Hypot(row[MarchRow.Crown] - row[MarchRow.Centre], row[MarchRow.Crown + 1] - row[MarchRow.Centre + 1]);
        var expected = DeskAccents.SlamBurst(new PointD(194 * row[MarchRow.NoteLeft], 194 * row[MarchRow.NoteLeft + 1]),
                                             new PointD(194 * row[MarchRow.NoteRight], 194 * row[MarchRow.NoteRight + 1]), row[MarchRow.SlamAge], head);
        var burst = Assert.IsType<LayerMark>(IdleStageMarks.Behind(SignMarch, sample, routine)[^1]);
        Assert.Equal(expected.Alpha, burst.Alpha, 12);
        Assert.Equal(expected.Marks, burst.Marks);
    }

    [Fact] public void TheMarchLeavesNothingBehindHimBetweenStompsAndSlams()
    {
        var routine = StageArt.Routine(SignMarch);
        var rows = routine.Accent!;
        var quiet = Enumerable.Range(0, rows.Count).Where(s => rows[s][MarchRow.StompAge] < 0 && rows[s][MarchRow.SlamAge] < 0).ToArray();
        Assert.NotEmpty(quiet);
        Assert.All(quiet, s => Assert.Empty(IdleStageMarks.Behind(SignMarch, s, routine)));
        var stomping = Enumerable.Repeat(0.5, MarchRow.Count).ToArray();                              // a stomp and a slam at once
        Assert.Equal(2, IdleStageMarks.Behind(SignMarch, 0, StageArt.Flat(1, stomping)).Count);
        Assert.Empty(IdleStageMarks.Behind(SignMarch, 0, StageArt.Flat(1, stomping[..^1])));         // not a march row
        Assert.Empty(IdleStageMarks.Behind(SignMarch, 3, StageArt.Flat(1, stomping)));               // no row for that sample
        Assert.Empty(IdleStageMarks.OverSprite(SignMarch, 0, StageArt.Flat(1, stomping)));
    }

    [Fact] public void OtherRoutinesLeaveNothingBehindOrOverHim()
    {
        var still = StageArt.Flat(200, 0.5, 0.5, 0.5, 0.5, 0.5, 0.5);
        foreach (var name in new[] { "Life_BellyPat", "Life_Hiccups", "Life_Unknown" })
        {
            Assert.Empty(IdleStageMarks.Behind(name, 100, still));
            Assert.Empty(IdleStageMarks.OverSprite(name, 100, still));
        }
    }
}
