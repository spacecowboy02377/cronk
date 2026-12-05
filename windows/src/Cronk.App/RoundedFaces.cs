using Cronk.Core.Motion;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// The faces for his marks and the berry labels. The Mac draws them in the system font's rounded design
/// (Sources/Art.swift:179-183, <c>roundedFont</c>); Windows 10 and 11 ship no rounded UI face, so Segoe UI's heavier
/// cuts stand in, which keep the same friendly, compact weight: Semibold for .semibold, Bold for .bold and Black for
/// .heavy. They live as long as the app.
/// </summary>
internal static class RoundedFaces
{
    private const string Family = "Segoe UI";

    private static readonly Lazy<SKTypeface> SemiboldFace = new(() => Face(SKFontStyleWeight.SemiBold));
    private static readonly Lazy<SKTypeface> BoldFace = new(() => Face(SKFontStyleWeight.Bold));
    private static readonly Lazy<SKTypeface> HeavyFace = new(() => Face(SKFontStyleWeight.Black));

    public static SKTypeface Semibold => SemiboldFace.Value;
    public static SKTypeface Bold => BoldFace.Value;
    public static SKTypeface Heavy => HeavyFace.Value;

    public static SKTypeface For(GlyphWeight weight) => weight == GlyphWeight.Heavy ? Heavy : Bold;

    /// <summary>A font for drawing on a transparent layered window: greyscale antialiasing, never LCD subpixels.</summary>
    public static SKFont Font(SKTypeface face, double size) =>
        new(face, (float)size) { Edging = SKFontEdging.Antialias, Subpixel = true, Hinting = SKFontHinting.None };

    private static SKTypeface Face(SKFontStyleWeight weight) =>
        SKTypeface.FromFamilyName(Family, weight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright) ?? SKTypeface.Default;
}
