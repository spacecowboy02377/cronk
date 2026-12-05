using Cronk.Core.Sign;

namespace Cronk.Core.Tests.Sign;

/// <summary>
/// The setup of tests/sign/main.swift:8-20: his handwriting from the repo's fonts/ and art/, and a board
/// facing you at Classic size.
/// </summary>
internal static class SignFixture
{
    public static SignFont Font { get; } = new(
        Path.Combine(RepoArt.Root, "fonts", "relief-singleline", "ReliefSingleLineSVG-Regular.svg"),
        Path.Combine(RepoArt.Folder, "sign", "glyphs.svg"));

    /// <summary>sign_acting BOARD_W x BOARD_H in 194-pt plate points.</summary>
    public const double FaceWidth = 0.80 * 194 / 1.42, FaceHeight = 0.40 * 194 / 1.42;

    public const double Aspect = FaceWidth / FaceHeight;

    public static PointD[] Points(SignInkPlan plan, int? part = null) =>
        plan.Strokes.Where(s => part is null || s.Part == part).SelectMany(s => s.Points).ToArray();

    public static double Length(IReadOnlyList<PointD> line)
    {
        double total = 0;
        for (var i = 0; i + 1 < line.Count; i++)
            total += double.Hypot(line[i + 1].X - line[i].X, line[i + 1].Y - line[i].Y);
        return total;
    }

    public static bool InsideFace(PointD p) => p.X is >= 0.06 and <= 0.94 && p.Y is >= 0.04 and <= 0.96;

    /// <summary>Every letter is whitespace or one his handwriting has (tests/sign/main.swift:97).</summary>
    public static bool Drawable(string text)
    {
        var e = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext())
        {
            var c = e.GetTextElement();
            if (!char.IsWhiteSpace(c, 0) && Font.Glyph(c) is null) return false;
        }
        return true;
    }

    public static SignInkPlan Layout(string main, string? sub, ulong seed, string? subFallback = null) =>
        SignLayout.Layout(new SignMessage(main, sub, seed, subFallback), Font, Aspect);
}
