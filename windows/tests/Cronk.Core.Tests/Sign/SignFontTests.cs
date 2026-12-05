using Cronk.Core.Sign;
using static Cronk.Core.Tests.Sign.SignFixture;

namespace Cronk.Core.Tests.Sign;

/// <summary>Beyond tests/sign/main.swift: the font's metrics, its errors and the rest of the path grammar.</summary>
public sealed class SignFontTests : IDisposable
{
    private readonly string folder = TestTemp.Folder("cronk-sign-");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string Svg(string name, string body)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, $"<svg xmlns=\"http://www.w3.org/2000/svg\"><defs>{body}</defs></svg>");
        return path;
    }

    [Fact] public void MetricsComeFromTheBaseFontInEms()
    {
        Assert.Equal((0.68, 0.545), (Font.CapHeight, Font.XHeight));
        Assert.Equal(0.676, Font.Glyph("A")!.Advance);
        Assert.Equal(0.64, Font.Glyph("♥")!.Advance);   // art/sign/glyphs.svg adds the heart on top
        Assert.Equal(0.64, Font.Glyph(SignLayout.Berry)!.Advance);
        Assert.Null(Font.Glyph("д"));
    }

    [Fact] public void ExtrasKeepTheBaseMetricsAndAddGlyphs()
    {
        var font = new SignFont(
            Svg("base.svg", "<font horiz-adv-x=\"300\"><font-face units-per-em=\"500\" cap-height=\"350\" x-height=\"250\"/>" +
                            "<glyph unicode=\"a\" d=\"M0 0L100 0\"/><glyph unicode=\"b\" horiz-adv-x=\"200\" d=\"M0 0L0 100\"/>" +
                            "<glyph unicode=\"fi\" d=\"M0 0L1 1\"/></font>"),
            Svg("extras.svg", "<font><font-face units-per-em=\"1000\" cap-height=\"900\"/><glyph unicode=\"a\" d=\"M0 0L500 500\"/></font>"));
        Assert.Equal((0.7, 0.5), (font.CapHeight, font.XHeight));
        Assert.Equal(0.4, font.Glyph("b")!.Advance);   // 200 / 500 em
        Assert.Equal([new PointD(0, 0), new PointD(0, 0.2)], font.Glyph("b")!.Strokes[0]);
        Assert.Equal([new PointD(0, 0), new PointD(0.5, 0.5)], font.Glyph("a")!.Strokes[0]);   // the extra wins
        Assert.Equal(0.5, font.Glyph("a")!.Advance);   // its font's default advance, 500 / 1000 em
        Assert.Null(font.Glyph("fi"));   // only single letters
    }

    [Fact] public void CanonicallyEquivalentLettersFindTheSameGlyph()
    {
        var font = new SignFont(Svg("base.svg", "<font><glyph unicode=\"&#xe9;\" d=\"M0 0L1 1\"/></font>"),
                                Svg("extras.svg", "<font><glyph unicode=\"x\"/></font>"));
        Assert.Same(font.Glyph("\u00e9"), font.Glyph("e\u0301"));
        Assert.NotNull(font.Glyph("e\u0301"));
    }

    [Fact] public void MissingOrBrokenFilesAreUnreadable()
    {
        var good = Svg("good.svg", "<font><glyph unicode=\"x\"/></font>");
        var missing = Assert.Throws<SignFontError>(() => new SignFont(Path.Combine(folder, "nope.svg"), good));
        Assert.Equal(SignFontErrorKind.Unreadable, missing.Kind);
        var broken = Path.Combine(folder, "broken.svg");
        File.WriteAllText(broken, "<svg><font><glyph unicode=\"x\"></svg>");
        Assert.Equal(SignFontErrorKind.Unreadable, Assert.Throws<SignFontError>(() => new SignFont(good, broken)).Kind);
    }

    [Fact] public void AFontWithoutGlyphsIsEmpty()
    {
        var empty = Svg("empty.svg", "<font><font-face units-per-em=\"1000\"/></font>");
        var error = Assert.Throws<SignFontError>(() => new SignFont(empty, empty));
        Assert.Equal((SignFontErrorKind.Empty, empty), (error.Kind, error.Path));
    }

    [Fact] public void QuadraticsAndSmoothCurvesAreFlattened()
    {
        var q = SVGPath.Polylines("M0 0Q10 10 20 0T40 0", tolerance: 0.5);
        Assert.Single(q);
        Assert.Equal(new PointD(40, 0), q[0][^1]);
        Assert.True(q[0].Count > 6);
        Assert.Contains(q[0], p => p.Y < 0);   // T mirrors the control point below the line
    }

    [Fact] public void NumbersFollowTheSvgGrammar()
    {
        var lines = SVGPath.Polylines("M1e1,-.5 2.5.5 L-1E-1+3", tolerance: 1);
        Assert.Equal([new PointD(10, -0.5), new PointD(2.5, 0.5), new PointD(-0.1, 3)], lines[0]);
    }

    [Fact] public void ImplicitPairsAfterARelativeMoveAreRelativeLines()
    {
        Assert.Equal([new PointD(1, 1), new PointD(3, 1), new PointD(3, 4)], SVGPath.Polylines("m1 1 2 0 0 3", 1)[0]);
    }

    [Fact] public void MalformedDataKeepsWhatCameBefore()
    {
        var lines = SVGPath.Polylines("M0 0L5 0M9 9L1", tolerance: 1);
        Assert.Equal([[new PointD(0, 0), new PointD(5, 0)]], lines.Select(l => l.ToArray()));
        Assert.Empty(SVGPath.Polylines("M0 0L5 0X3", 1));   // an unknown command drops the open line, as in Swift
    }

    [Fact] public void NumbersAfterACloseDoNotHang()
    {
        // The Swift loops forever here (Z consumes nothing); the port stops as on other malformed data.
        var lines = SVGPath.Polylines("M0 0L4 0L4 4Z 5 5", tolerance: 1);
        Assert.Equal([[new PointD(0, 0), new PointD(4, 0), new PointD(4, 4), new PointD(0, 0)]], lines.Select(l => l.ToArray()));
    }
}
