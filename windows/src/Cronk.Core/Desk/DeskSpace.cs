namespace Cronk.Core.Desk;

/// <summary>
/// Desk coordinates: physical screen pixels with y up, the point (x, −y) of a y-down screen pixel, so his
/// Mac maths (window origins at the bottom-left, y growing upward) carries over unchanged. Both conversions
/// are their own inverse.
/// </summary>
public static class DeskSpace
{
    /// <summary>A y-down screen point on the desk, or a desk point on the screen.</summary>
    public static PointD Point(PointD point) => new(point.X, -point.Y);

    /// <summary>A y-down screen rect (origin top-left) on the desk (origin bottom-left), or back.</summary>
    public static RectD Rect(RectD rect) => rect with { Y = -(rect.Y + rect.Height) };

    /// <summary>
    /// <c>visibleDeskOrigin</c> on the desk: where a window at <paramref name="frame"/> goes to stay on a work area
    /// (see <see cref="Placement.Clamp"/>). Work areas and bounds are y-down screen rects, the primary first.
    /// </summary>
    public static PointD VisibleOrigin(RectD frame, PointD? release, IReadOnlyList<RectD> workAreas, IReadOnlyList<RectD> bounds)
    {
        var topLeft = Placement.Clamp(Rect(frame), workAreas, release is { } r ? Point(r) : null, bounds);
        return new PointD(topLeft.X, -(topLeft.Y + frame.Height));
    }

    /// <summary>The screen (desk rect) holding <paramref name="point"/>, else the nearest one.</summary>
    public static RectD ScreenAt(PointD point, IReadOnlyList<RectD> screens)
    {
        if (screens.Count == 0) throw new ArgumentException("no screens", nameof(screens));
        var pixel = Point(point);
        foreach (var screen in screens)
            if (Rect(screen).Contains(pixel)) return screen;   // y-down, so its top row is inside as Windows counts it
        return screens.MinBy(s => Distance(s, point));
    }

    private static double Distance(RectD rect, PointD p)
    {
        double dx = Math.Max(0, Math.Max(rect.MinX - p.X, p.X - rect.MaxX));
        double dy = Math.Max(0, Math.Max(rect.MinY - p.Y, p.Y - rect.MaxY));
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
