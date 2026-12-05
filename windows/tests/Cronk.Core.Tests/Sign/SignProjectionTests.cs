using Cronk.Core.Sign;

namespace Cronk.Core.Tests.Sign;

/// <summary>tests/sign/main.swift:54-83: projecting the handwriting onto the board.</summary>
public class SignProjectionTests
{
    private static readonly Quad Front = new(new(40, 120), new(150, 126), new(150, 62), new(40, 58));
    private static readonly double FrontArea = SignProjection.Area(Front);

    [Fact] public void MirroredQuadReadsLeftToRight()
    {
        var map = SignProjection.Homography(SignProjection.Readable(Front, mirrored: true));
        PointD left = map(new(0, 0.5)), right = map(new(1, 0.5));
        // The canonical space is flipped x -> 194-x when he faces the other way.
        Assert.True(194 - left.X < 194 - right.X, "reads left to right after the mirror");
        var plain = SignProjection.Homography(Front);
        Assert.True(plain(new(0, 0)) == Front.Tl && plain(new(1, 1)).X == Front.Br.X, "corners map exactly");
    }

    [Fact] public void BackFaceHidden()
    {
        var back = new Quad(Front.Tr, Front.Tl, Front.Bl, Front.Br);
        Assert.True(SignProjection.FaceVisible(Front, reference: FrontArea), "front is visible");
        Assert.True(!SignProjection.FaceVisible(back, reference: FrontArea), "back shows no text");
    }

    [Fact] public void EdgeOnHidden()
    {
        var thin = new Quad(new(90, 120), new(92.5, 121), new(92.5, 61), new(90, 58));
        Assert.True(!SignProjection.FaceVisible(thin, reference: FrontArea), "edge-on board shows no text");
    }

    [Fact] public void FlatBoardThinsTheInk()
    {
        // A board tipped flat on the desk shows its words squashed: the marker thins with it, or the
        // strokes pile into a dark band. Facing you, or turned sideways, the ink keeps its width.
        var front = new Quad(new(0, 60), new(120, 60), new(120, 0), new(0, 0));
        var flat = new Quad(new(0, 12), new(120, 12), new(120, 0), new(0, 0));
        var turned = new Quad(new(0, 60), new(60, 62), new(60, 2), new(0, 0));
        Assert.True(Math.Abs(SignProjection.InkWidth(front) - 120) < 0.5, "facing you, the ink keeps its width");
        Assert.True(Math.Abs(SignProjection.InkWidth(turned) - double.Hypot(60, 2)) < 0.5, "turned sideways, as before: the top edge");
        var w = SignProjection.InkWidth(flat);
        Assert.True(w > 40 && w < 65, "tipped flat, the marker thins with the squash");
    }

    // Beyond the Swift checks: the board rows of clips.json and the largest front-facing area.

    [Fact] public void BoardRowsBecomeQuadsInTheDrawingSpace()
    {
        Assert.Equal(new Quad(new(2, 4), new(6, 8), new(10, 12), new(14, 16)),
            SignProjection.Quad([1, 2, 3, 4, 5, 6, 7, 8], scale: 2));
        Assert.Null(SignProjection.Quad([1, 2, 3, 4, 5, 6, 7], scale: 2));
    }

    [Fact] public void ReferenceIsTheLargestFaceInTheClip()
    {
        double[][] rows = [[0, 1, 1, 1, 1, 0, 0, 0], [0, 2, 2, 2, 2, 0, 0, 0], [1, 2, 3]];
        Assert.Equal(4, SignProjection.Reference(rows, scale: 1));
        Assert.Equal(0, SignProjection.Reference([], scale: 194));
    }

    [Fact] public void FrontFaceWindsClockwise()
    {
        Assert.True(FrontArea < 0);
        Assert.Equal(-FrontArea, SignProjection.Area(new Quad(Front.Tr, Front.Tl, Front.Bl, Front.Br)));
    }

    [Fact] public void ReadableOnlySwapsWhenMirrored()
    {
        Assert.Equal(Front, SignProjection.Readable(Front, mirrored: false));
        Assert.Equal(new Quad(Front.Tr, Front.Tl, Front.Bl, Front.Br), SignProjection.Readable(Front, mirrored: true));
    }
}
