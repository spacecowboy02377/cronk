using Cronk.Core.Desk;

namespace Cronk.Core.Tests;

public class PlacementTests
{
    static readonly RectD Primary = new(0, 0, 1920, 1040), Right = new(1920, 0, 2560, 1400);

    [Fact] public void StartsBottomRight() => Assert.Equal(new PointD(1676, 811), Placement.Default(Primary, new SizeD(244, 224)));

    [Fact] public void ReleaseChoosesTheScreen() =>
        Assert.Equal(new PointD(4236, 1176), Placement.Clamp(new RectD(4300, 1300, 244, 224), [Primary, Right], new PointD(4400, 1390)));

    [Fact] public void AVanishedMonitorBringsHimHome() =>   // he was on a screen that's gone
        Assert.Equal(new PointD(1676, 816), Placement.Clamp(new RectD(3000, 900, 244, 224), [Primary], release: null));

    [Fact] public void TheCentreChoosesWhenThereIsNoRelease() =>
        Assert.Equal(new PointD(1920, 500), Placement.Clamp(new RectD(1900, 500, 244, 224), [Primary, Right], release: null));

    [Fact] public void AReleaseOverTheTaskbarStaysOnThatMonitor()
    {
        // The release point is on the right monitor's taskbar: outside its work area, inside its bounds (as the Mac picks by frame).
        var rightBounds = new RectD(1920, 0, 2560, 1440);
        Assert.Equal(new PointD(3000, 1176),
            Placement.Clamp(new RectD(3000, 1300, 244, 224), [Primary, Right], new PointD(3100, 1420), bounds: [new RectD(0, 0, 1920, 1080), rightBounds]));
    }
}
