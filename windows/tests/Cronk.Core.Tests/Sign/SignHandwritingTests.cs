using Cronk.Core.Sign;
using static Cronk.Core.Tests.Sign.SignFixture;

namespace Cronk.Core.Tests.Sign;

/// <summary>tests/sign/main.swift:22-133: handwriting, layout and readability.</summary>
public class SignHandwritingTests
{
    [Fact] public void ParsesCubicAndRelative()
    {
        var lines = SVGPath.Polylines("M0 0 c 10 0 10 10 0 10 z", tolerance: 0.5);
        Assert.True(lines.Count == 1, "one subpath");
        Assert.True(lines[0][0] == lines[0][^1], "z closes the subpath");
        Assert.True(lines[0].Count > 4, "the curve is flattened");
        var open = SVGPath.Polylines("M10 0h5v5l-5 5M30 30s10 0 10 10", tolerance: 0.5);
        Assert.True(open.Count == 2 && open[0][^1] == new PointD(10, 10), "relative h, v and l");
    }

    [Fact] public void FontHasNeededGlyphs()
    {
        foreach (var c in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!?.,'·…♥")
            Assert.True(Font.Glyph(c.ToString()) is not null, $"glyph {c}");
        Assert.True(Font.Glyph(SignLayout.Berry) is not null, "berry glyph");
    }

    [Theory]
    [InlineData("проект")]
    [InlineData("データ")]
    [InlineData("🐊 api")]
    [InlineData("api-проект")]
    public void UndrawableProjectNamesFallBack(string name)
    {
        // Review: a Cyrillic, Japanese or emoji project name laid out as blank gaps (his font has no such
        // letters). The small line then says the session's source, or is dropped when there is none.
        var withSource = new SignMessage("need ur OK!", name, 7, "Claude");
        Assert.True(SignLayout.SubLine(withSource, Font, Aspect) == "Claude", $"{name}: falls back to the source name");
        var plan = SignLayout.Layout(withSource, Font, Aspect);
        Assert.True(plan.CapHeight(part: 1) > 0 && Points(plan, part: 1).Length > 0, $"{name}: the source is written");
        var bare = new SignMessage("need ur OK!", name, 7);
        Assert.True(SignLayout.SubLine(bare, Font, Aspect) is null, $"{name}: no source, no small line");
        var none = SignLayout.Layout(bare, Font, Aspect);
        Assert.True(none.CapHeight(part: 1) == 0 && Points(none, part: 1).Length == 0, $"{name}: nothing is drawn for the small line");
        Assert.True(Points(none, part: 0).Length > 0, $"{name}: the main line stays");
    }

    [Fact] public void DrawableProjectNamesAreKept()
    {
        Assert.True(SignLayout.SubLine(new SignMessage("need ur OK!", "tamagocode", 1, "Codex"), Font, Aspect) == "tamagocode",
            "a name he can write is kept");
        Assert.True(SignLayout.SubLine(new SignMessage("need ur OK!", "my api", 1), Font, Aspect) == "my api", "spaces are fine");
        Assert.True(Drawable(SignLayout.SubLine(new SignMessage("x", "データ", 1, "Codex"), Font, Aspect) ?? ""),
            "every glyph of the line exists");
    }

    [Theory]
    [InlineData("WWWWWWWWWWWWWWWWWWWW")]
    [InlineData("MMMMMMMMMMMMMMMMMMMMMMMM")]
    [InlineData("mmmmwwwwmmmmwwwwmmmmwwww")]
    public void WideNamesKeepAReadableSize(string name)
    {
        // Review: an 18-character wide name shrank the small line to ~3.8 pt. It keeps at least half the
        // main line's size and is middle-truncated instead, still inside the face.
        var plan = Layout("need ur OK!", name, 4);
        var ratio = plan.CapHeight(part: 1) / plan.CapHeight(part: 0);
        Assert.True(ratio >= SignLayout.SubFloor - 0.001, $"{name}: the small line keeps {SignLayout.SubFloor} of the main line (is {ratio})");
        Assert.True(plan.CapHeight(part: 1) * FaceHeight >= 4.5, $"{name}: at least 4.5 pt at Classic size");
        Assert.True(Points(plan).All(InsideFace), $"{name}: inside the face");
        Assert.True(SignLayout.SubLine(new SignMessage("need ur OK!", name, 4), Font, Aspect)!.Contains('…'), $"{name}: truncated, not shrunk");
    }

    [Fact] public void ALongOrdinaryNameKeepsTheFloorToo()
    {
        var plan = Layout("12 need u!", "a-very-long-project-name-2026", 3);
        Assert.True(plan.CapHeight(part: 1) / plan.CapHeight(part: 0) >= SignLayout.SubFloor - 0.001, "a long ordinary name keeps the floor too");
    }

    [Fact] public void LongProjectNameFitsFace()
    {
        var plan = Layout("need ur OK!", "a-very-long-project-name-2026", 7);
        Assert.True(Points(plan).All(InsideFace), "inside the face");
        var fitted = SignLayout.Fitted("a-very-long-project-name-2026", limit: 18);
        Assert.True(!fitted.EndsWith('…') && fitted.Contains('…'), "middle-truncated");
        Assert.True(SignLayout.Fitted("api", limit: 18) == "api", "short names untouched");
    }

    [Fact] public void ManyWaitingFits()
    {
        var plan = Layout("12 need u!", "api", 3);
        Assert.True(Points(plan, part: 0).All(p => p.X is >= 0.06 and <= 0.94), "count line fits");
    }

    [Fact] public void WobbleIsDeterministic()
    {
        var a = Points(Layout("done! ♥", null, 42));
        var b = Points(Layout("done! ♥", null, 42));
        var c = Points(Layout("done! ♥", null, 43));
        Assert.True(a.SequenceEqual(b), "same seed, same handwriting");
        Assert.True(!a.SequenceEqual(c), "another message gets its own wobble");
    }

    [Fact] public void RevealOrder()
    {
        var plan = Layout("need ur OK!", null, 1);
        var total = plan.Strokes.Where(s => s.Part == 0).Sum(s => Length(s.Points));
        var half = MarkerBrush.Revealed(plan, new Dictionary<int, double> { [0] = 0.5 }).Where(s => s.Part == 0).Sum(s => Length(s.Points));
        Assert.True(Math.Abs(half - total / 2) < total * 0.01, "half the reveal draws half the ink");
        Assert.True(MarkerBrush.Revealed(plan, new Dictionary<int, double> { [0] = 0 }).All(s => s.Part != 0), "nothing before the pen starts");
    }

    [Fact] public void ReadabilityBar()
    {
        var plan = Layout("need ur OK!", "tamagocode", 5);
        Assert.True(plan.CapHeight(part: 0) * FaceHeight >= 9, "main line cap height >= 9 pt at Classic size");
        Assert.True(plan.CapHeight(part: 1) * FaceHeight >= 6, "sub line cap height >= 6 pt at Classic size");
    }
}
