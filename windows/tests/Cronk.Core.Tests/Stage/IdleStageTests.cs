using Cronk.Core.Art;
using Cronk.Core.Stage;
using static Cronk.Core.Tests.Stage.Close;

namespace Cronk.Core.Tests.Stage;

/// <summary>
/// The stage's clock and sockets (Sources/IdleStage.swift:5-18: <c>frame</c>, <c>socket</c>, <c>time</c>, <c>hold</c>)
/// and drawIdleActor's guard (Sources/IdleStage.swift:125-126). Everything is in the unmirrored 194-point actor square.
/// </summary>
public class IdleStageTests
{
    private static RoutineInfo With(double[]? beats = null, double[]? travel = null, double[][]? accent = null) =>
        new("t", "f", false) { Beats = beats, Travel = travel, Accent = accent };

    [Fact] public void TheFrameIsTheSourceBeatRoundedHalfAwayFromZero()
    {
        var routine = With(beats: [0, 0.5, 1.49, 2.5]);
        Assert.Equal(new[] { 0, 1, 1, 3 }, Enumerable.Range(0, 4).Select(s => new IdleStage("x", s, routine).Frame));
    }

    [Fact] public void ASocketIsAnAccentPairScaledIntoTheActorSquare()
    {
        var stage = new IdleStage("x", 0, With(accent: [[0.1, 0.2, 0.3, 0.4]]));
        Assert.Equal(194, IdleStage.Side);
        Near(new PointD(19.4, 38.8), stage.Socket(0));
        Near(new PointD(58.2, 77.6), stage.Socket(1));
        Assert.Equal(default, stage.Socket(2));                                         // the row is too short
        Assert.Equal(default, new IdleStage("x", 3, stage.Routine).Socket(0));          // no row for that sample
        Assert.Equal(default, new IdleStage("x", 0, With()).Socket(0));                 // no accent
    }

    [Fact] public void ASocketAtABeatReadsTheNearestSampleAndKeepsHisWalkRelativeUnmirrored()
    {
        var routine = With(beats: [0, 2, 4], travel: [0, 0.1, 0.25], accent: [[0.5, 0.5], [0.6, 0.25], [0.7, 0.75]]);
        var stage = new IdleStage("x", 1, routine);
        Near(new PointD(116.4, 48.5), stage.Socket(0));
        Near(new PointD(135.8 + 29.1, 145.5), stage.Socket(0, beat: 4));                // walked 0.15 widths on since
        Near(new PointD(97 - 19.4, 97), stage.Socket(0, beat: 0));                      // and 0.1 before
    }

    [Fact] public void TimeRunsAcrossItsBeatsAndHoldEasesInThenOut()
    {
        static IdleStage At(int sample) => new("x", sample, With());
        Assert.Equal(0.5, At(5).Time(0, 10), 12);
        Assert.Equal(0, At(5).Time(10, 20));
        Assert.Equal(1, At(5).Time(-10, 0));
        Assert.Equal(0.5, At(5).Hold(0, 10, 20, 30), 12);
        Assert.Equal(1, At(15).Hold(0, 10, 20, 30), 12);
        Assert.Equal(0.5, At(25).Hold(0, 10, 20, 30), 12);
        Assert.Equal(0, At(30).Hold(0, 10, 20, 30), 12);
        Assert.Equal(0.25, new IdleStage("x", 1, With(beats: [0, 2.5])).Time(0, 10), 12);   // the beat, not the rounded frame
    }

    [Fact] public void TheStageIsUsedForSixNumberAccentRowsOrAPropPlate()
    {
        Assert.True(IdleStageMarks.UsesStage(StageArt.Routine("Life_ShadowBox"), hasProps: false));
        var twoNumbers = With(accent: [[0.1, 0.2]]);
        Assert.False(IdleStageMarks.UsesStage(twoNumbers, hasProps: false));
        Assert.True(IdleStageMarks.UsesStage(twoNumbers, hasProps: true));
        Assert.True(IdleStageMarks.UsesStage(With(), hasProps: true));
        Assert.False(IdleStageMarks.UsesStage(With(), hasProps: false));
        Assert.False(IdleStageMarks.UsesStage(With(accent: []), hasProps: false));
        Assert.False(IdleStageMarks.UsesStage(null, hasProps: true));                    // no routine, no stage
    }
}
