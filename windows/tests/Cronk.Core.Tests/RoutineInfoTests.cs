using Cronk.Core.Art;

namespace Cronk.Core.Tests;

/// <summary>Sources/Art.swift, <c>IdleRoutine.beat(at:)</c>, <c>sample(at:)</c> and <c>offset</c>.</summary>
public class RoutineInfoTests
{
    static RoutineInfo With(double[]? beats = null, double[]? travel = null) =>
        new("t", "f", false) { Beats = beats, Travel = travel };

    [Fact] public void WithoutBeatsAFrameIsItsBeat()
    {
        Assert.Equal(7, With().BeatAt(7));
        Assert.Equal(7, With().SampleAt(7));
    }

    [Fact] public void BeatsClampToTheirEnds()
    {
        var r = With(beats: [0, 2, 4, 6]);
        Assert.Equal(0, r.BeatAt(-3));
        Assert.Equal(4, r.BeatAt(2));
        Assert.Equal(6, r.BeatAt(99));
    }

    [Fact] public void SampleFindsTheNearestBeat()
    {
        var r = With(beats: [0, 3, 6]);
        Assert.Equal(0, r.SampleAt(0));
        Assert.Equal(0, r.SampleAt(1));
        Assert.Equal(1, r.SampleAt(2));
        Assert.Equal(1, r.SampleAt(3));
        Assert.Equal(2, r.SampleAt(40));
        Assert.Equal(1, With(beats: [0, 2, 4]).SampleAt(1));   // a tie keeps the later sample, as the Swift does
    }

    [Fact] public void TravelOffsetsByThePictureWidthAndFlipsWhenMirrored()
    {
        var r = With(travel: [0, 0.25]);
        Assert.Equal(48.5, r.Offset(1, 194, mirrored: false));
        Assert.Equal(-48.5, r.Offset(1, 194, mirrored: true));
        Assert.Equal(0, r.Offset(5, 194, mirrored: false));
    }
}
