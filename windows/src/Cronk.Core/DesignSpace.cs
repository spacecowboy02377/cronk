namespace Cronk.Core;

/// <summary>
/// The Mac's design space: his window is 244×224 points at 100 %, drawn y-up. Windows is y-down;
/// <see cref="ToTopDown"/> is the one place that converts.
/// </summary>
public static class DesignSpace
{
    /// <summary>Sources/DeskMotion.swift:3, <c>designSize</c>.</summary>
    public static readonly SizeD Design = new(244, 224);

    /// <summary>Sources/DeskMotion.swift:4, <c>petPicture</c> (y-up design points).</summary>
    public static readonly RectD PetPicture = new(25, -4, 194, 194);

    /// <summary>
    /// His window at a size, rounding half away from zero like Swift's <c>rounded()</c>
    /// (Sources/Desktop.swift, <c>applySize</c>).
    /// </summary>
    public static (int Width, int Height) WindowPoints(int percent)
    {
        var scale = percent / 100.0;
        return ((int)Math.Round(Design.Width * scale, MidpointRounding.AwayFromZero),
                (int)Math.Round(Design.Height * scale, MidpointRounding.AwayFromZero));
    }

    /// <summary>Flips a y-up design rect to y-down within <see cref="Design"/>.</summary>
    public static RectD ToTopDown(RectD yUp) => yUp with { Y = Design.Height - (yUp.Y + yUp.Height) };

    /// <summary>Flips a y-up design point to y-down within <see cref="Design"/> (its own inverse).</summary>
    public static PointD ToTopDown(PointD yUp) => yUp with { Y = Design.Height - yUp.Y };
}
