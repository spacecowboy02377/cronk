using Cronk.Core.Art;

namespace Cronk.Core.Tests.Art;

/// <summary>A baked effect flipbook's layout, art/fx/poof.json (Sources/Flipbook.swift).</summary>
public class FlipbookLayoutTests
{
    private const string Poof = """{"anchor":[70.0,28.0],"box":[140.0,92.0],"columns":6,"fps":60,"frames":30,"px_per_pt":2}""";

    private static FlipbookLayout Layout(string json) => FlipbookLayout.Parse(json, "poof.json");

    private static string Bad(string json) => Assert.Throws<FlipbookException>(() => Layout(json)).Message;

    [Fact] public void ReadsTheRepoPoof()
    {
        var layout = FlipbookLayout.Load(Path.Combine(RepoArt.Folder, "fx", "poof.json"));
        Assert.Equal((30, 60, 6, 2), (layout.Frames, layout.Fps, layout.Columns, layout.PixelsPerPoint));
        Assert.Equal(new SizeD(140, 92), layout.Box);
        Assert.Equal(new PointD(70, 28), layout.Anchor);
    }

    [Fact] public void CellsAreTheBoxInPixels()
    {
        var layout = Layout(Poof);
        Assert.Equal((280, 184), layout.CellPixels);
        Assert.Equal(5, layout.Rows);
        Assert.Equal((0, 0, 280, 184), layout.Cell(0));
        Assert.Equal((5 * 280, 0, 280, 184), layout.Cell(5));
        Assert.Equal((280, 184, 280, 184), layout.Cell(7));
    }

    [Fact] public void TheBoxIsTruncatedToWholePointsBeforeScaling()
    {
        // Sources/Flipbook.swift:140: Int(box[0]) · px_per_pt.
        var layout = Layout("""{"anchor":[0,0],"box":[10.9,5.5],"columns":1,"fps":60,"frames":1,"px_per_pt":3}""");
        Assert.Equal((30, 15), layout.CellPixels);
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.5, 15)]
    [InlineData(0.999, 29)]
    public void AgePicksTheCell(double age, int cell) => Assert.Equal(cell, Layout(Poof).CellAt(age));

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.0)]
    [InlineData(double.NaN)]
    public void AgesOutside0To1DrawNothing(double age) => Assert.Null(Layout(Poof).CellAt(age));

    [Fact] public void TheOriginSitsAtTheAnchor()
    {
        // Sources/Flipbook.swift:162: drawn at (−anchor·scale, box·scale) about the point.
        var rect = Layout(Poof).Destination(0.5);
        Assert.Equal(new RectD(-35, -14, 70, 46), rect);
    }

    [Fact] public void NonPositiveCountsAreABadLayout()
    {
        const string why = "bad flipbook layout: frames, columns, fps and px_per_pt must be positive";
        Assert.Equal(why, Bad("""{"anchor":[0,0],"box":[1,1],"columns":1,"fps":60,"frames":0,"px_per_pt":1}"""));
        Assert.Equal(why, Bad("""{"anchor":[0,0],"box":[1,1],"columns":0,"fps":60,"frames":1,"px_per_pt":1}"""));
        Assert.Equal(why, Bad("""{"anchor":[0,0],"box":[1,1],"columns":1,"fps":0,"frames":1,"px_per_pt":1}"""));
        Assert.Equal(why, Bad("""{"anchor":[0,0],"box":[1,1],"columns":1,"fps":60,"frames":1,"px_per_pt":0}"""));
    }

    [Fact] public void BoxAndAnchorMustBeTwoNumbersTheBoxPositive()
    {
        const string why = "bad flipbook layout: box and anchor must be two numbers, the box positive";
        Assert.Equal(why, Bad("""{"anchor":[0,0],"box":[1],"columns":1,"fps":60,"frames":1,"px_per_pt":1}"""));
        Assert.Equal(why, Bad("""{"anchor":[0],"box":[1,1],"columns":1,"fps":60,"frames":1,"px_per_pt":1}"""));
        Assert.Equal(why, Bad("""{"anchor":[0,0],"box":[1,-1],"columns":1,"fps":60,"frames":1,"px_per_pt":1}"""));
    }

    [Fact] public void MissingOrMistypedFieldsAreABadLayout()
    {
        Assert.StartsWith("bad flipbook layout: ", Bad("""{"anchor":[0,0],"box":[1,1],"columns":1,"fps":60}"""));
        Assert.StartsWith("bad flipbook layout: ", Bad("""{"anchor":"x"}"""));
        Assert.StartsWith("bad flipbook layout: ", Bad("not json"));
    }

    [Fact] public void TheSheetMustHoldEveryCell()
    {
        var layout = Layout(Poof);
        layout.CheckSheet(1680, 920);
        Assert.Equal("bad flipbook layout: sheet 1679x920 is smaller than 6x5 cells of 280x184",
                     Assert.Throws<FlipbookException>(() => layout.CheckSheet(1679, 920)).Message);
        Assert.Throws<FlipbookException>(() => layout.CheckSheet(1680, 919));
    }

    [Fact] public void ABoxUnderAPointCannotBeCut()
    {
        var layout = Layout("""{"anchor":[0,0],"box":[0.5,4],"columns":1,"fps":60,"frames":1,"px_per_pt":2}""");
        Assert.Equal("bad flipbook layout: could not cut every frame",
                     Assert.Throws<FlipbookException>(() => layout.CheckSheet(100, 100)).Message);
    }

    [Fact] public void AnUnreadableSheetNamesItsPath() =>
        Assert.Equal("cannot decode C:/art/fx/Poof.webp", FlipbookException.UnreadableSheet("C:/art/fx/Poof.webp").Message);

    [Fact] public void FlipbookErrorsAreIOErrors() =>
        Assert.IsAssignableFrom<IOException>(FlipbookException.BadLayout("x"));
}
