namespace Cronk.Core.Desk;

/// <summary>Where his window sits across monitors, in y-down screen pixels.</summary>
public static class Placement
{
    /// <summary>Bottom right, 5 px above the bottom of the work area (Sources/Desktop.swift, <c>placeCompanion</c>).</summary>
    public static PointD Default(RectD primaryWorkArea, SizeD window) =>
        new(primaryWorkArea.Right - window.Width, primaryWorkArea.Bottom - window.Height - 5);

    /// <summary>
    /// Keeps him on a visible work area (Sources/Desktop.swift:3, <c>visibleDeskOrigin</c>). The screen is the
    /// one under the release point, else the one under his centre, else the primary (<paramref name="workAreas"/>[0]).
    /// Screens are picked by their full <paramref name="bounds"/> when given (same order as the work areas), as the
    /// Mac picks by frame, so a release over a taskbar stays on that monitor.
    /// </summary>
    public static PointD Clamp(RectD window, IReadOnlyList<RectD> workAreas, PointD? release, IReadOnlyList<RectD>? bounds = null)
    {
        if (workAreas.Count == 0) return new PointD(window.X, window.Y);
        var pickBy = bounds is not null && bounds.Count == workAreas.Count ? bounds : workAreas;
        int index = -1;
        if (release is PointD r) index = IndexContaining(pickBy, r);
        if (index < 0) index = IndexContaining(pickBy, window.Center);
        if (index < 0) index = 0;
        var area = workAreas[index];
        return new PointD(
            Math.Max(area.Left, Math.Min(window.X, area.Right - window.Width)),
            Math.Max(area.Top, Math.Min(window.Y, area.Bottom - window.Height)));
    }

    private static int IndexContaining(IReadOnlyList<RectD> rects, PointD p)
    {
        for (var i = 0; i < rects.Count; i++)
            if (rects[i].Contains(p)) return i;
        return -1;
    }
}
