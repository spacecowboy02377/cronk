using Cronk.Core.Sign;

namespace Cronk.Core.Tests.Sign;

/// <summary>Beyond tests/sign/main.swift: the marker's ink windows and the marks a renderer draws.</summary>
public class MarkerBrushTests
{
    private static readonly SignInkPlan Plan = new(
        [new SignStroke([new(0, 0), new(1, 0), new(2, 0)], 0.1, 0),
         new SignStroke([new(0, 1), new(0, 2)], 0.01, 0),
         new SignStroke([new(5, 5), new(6, 5)], 0.1, 1)],
        new Dictionary<int, double> { [0] = 0.4 });

    [Fact] public void InkWindowsRevealEachPartOverItsFrames()
    {
        int[][] ink = [[10, 20, 0], [30, 30, 1], [1, 2]];
        Assert.Equal(new Dictionary<int, double> { [0] = 0.5, [1] = 0 }, SignOverlay.RevealAt(ink, frame: 15));
        Assert.Equal(new Dictionary<int, double> { [0] = 0, [1] = 0 }, SignOverlay.RevealAt(ink, frame: 0));
        Assert.Equal(new Dictionary<int, double> { [0] = 1, [1] = 1 }, SignOverlay.RevealAt(ink, frame: 40));
        Assert.Empty(SignOverlay.RevealAt(null, frame: 3));
    }

    [Fact] public void PartsWithoutAWindowAreFullyWritten()
    {
        var all = MarkerBrush.Revealed(Plan, new Dictionary<int, double>());
        Assert.Equal(Plan.Strokes, all);
        var cut = MarkerBrush.Revealed(Plan, new Dictionary<int, double> { [0] = 0.25, [1] = 2 });
        Assert.Equal(2, cut.Count);   // a quarter of part 0's 3 units of ink: 0.75 of its first stroke
        Assert.Equal([new PointD(0, 0), new PointD(0.75, 0)], cut[0].Points);
        Assert.Same(Plan.Strokes[2], cut[1]);
    }

    [Fact] public void MarksPoolInkWhereThePenLandsAndWobbleTheWidth()
    {
        var marks = MarkerBrush.Marks(Plan, new Dictionary<int, double>(), p => new PointD(p.X * 2, p.Y * 2), faceWidth: 10);
        Assert.Equal(3, marks.Count);
        Assert.Equal(new InkDot(new PointD(0, 0), 1 * 1.25 / 2), marks[0].Pool);
        Assert.Equal(
            [new InkSegment(new(0, 0), new(2, 0), 1 * (1 + 0.12 * Math.Sin(0 * 0.9 + 0 * 1.7))),
             new InkSegment(new(2, 0), new(4, 0), 1 * (1 + 0.12 * Math.Sin(1 * 0.9 + 0 * 1.7)))],
            marks[0].Segments);
        // A hairline still shows: 0.01 x 10 is drawn 0.6 wide.
        Assert.Equal(0.6 * 1.25 / 2, marks[1].Pool.Radius);
        Assert.Equal(0.6 * (1 + 0.12 * Math.Sin(0 * 0.9 + 1 * 1.7)), marks[1].Segments[0].Width);
        Assert.Equal(new PointD(10, 10), marks[2].Pool.Center);
    }

    [Fact] public void TheMarkerIsDarkFeltTip() => Assert.Equal(new SrgbColor(0.122, 0.145, 0.2, 0.94), MarkerBrush.Ink);

    [Fact] public void OverlayInkFollowsTheBoardRow()
    {
        double[] row = [40 / 194.0, 120 / 194.0, 150 / 194.0, 126 / 194.0, 150 / 194.0, 62 / 194.0, 40 / 194.0, 58 / 194.0];
        var overlay = new SignOverlay(Plan, new Dictionary<int, double>(), SignProjection.Reference([row], scale: 194));
        var marks = overlay.InkMarks(row, mirrored: false)!;
        var face = SignProjection.Quad(row, scale: 194)!.Value;
        Assert.Equal(SignProjection.Homography(face)(new PointD(0, 0)), marks[0].Pool.Center);
        var width = Math.Max(0.6, 0.1 * SignProjection.InkWidth(face));
        Assert.Equal(width * 1.25 / 2, marks[0].Pool.Radius);
        var mirrored = overlay.InkMarks(row, mirrored: true)!;
        Assert.Equal(SignProjection.Homography(SignProjection.Readable(face, mirrored: true))(new PointD(0, 0)), mirrored[0].Pool.Center);
        // Its back to you, or edge-on: nothing is written.
        double[] back = [row[2], row[3], row[0], row[1], row[6], row[7], row[4], row[5]];
        Assert.Null(overlay.InkMarks(back, mirrored: false));
        Assert.Null(overlay.InkMarks([1, 2, 3], mirrored: false));
    }
}
