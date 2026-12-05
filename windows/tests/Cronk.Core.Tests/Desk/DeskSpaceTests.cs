using Cronk.Core.Desk;

namespace Cronk.Core.Tests.Desk;

public class DeskSpaceTests
{
    private static readonly RectD Primary = new(0, 0, 1920, 1040), PrimaryBounds = new(0, 0, 1920, 1080);
    private static readonly RectD Right = new(1920, 0, 2560, 1400), RightBounds = new(1920, 0, 2560, 1440);

    [Fact]
    public void APointFlipsItsYAndBack()
    {
        Assert.Equal(new PointD(10, -20), DeskSpace.Point(new PointD(10, 20)));
        Assert.Equal(new PointD(10, 20), DeskSpace.Point(DeskSpace.Point(new PointD(10, 20))));
    }

    [Fact]
    public void ARectKeepsItsSizeAndItsBottomBecomesItsOrigin()
    {
        var window = new RectD(1676, 811, 244, 224);                 // y down: top-left corner
        var desk = DeskSpace.Rect(window);
        Assert.Equal(new RectD(1676, -1035, 244, 224), desk);        // y up: bottom-left corner
        Assert.Equal(window, DeskSpace.Rect(desk));
        Assert.True(desk.Contains(DeskSpace.Point(new PointD(1700, 1000))));
    }

    [Fact]
    public void TheVisibleOriginKeepsHimOnAWorkAreaInDeskCoordinates()
    {
        var off = DeskSpace.Rect(new RectD(3000, 900, 244, 224));     // on a screen that is gone
        Assert.Equal(DeskSpace.Rect(new RectD(1676, 816, 244, 224)).Origin,
            DeskSpace.VisibleOrigin(off, release: null, [Primary], [PrimaryBounds]));

        var overTaskbar = DeskSpace.Rect(new RectD(3000, 1300, 244, 224));
        Assert.Equal(DeskSpace.Rect(new RectD(3000, 1176, 244, 224)).Origin,
            DeskSpace.VisibleOrigin(overTaskbar, DeskSpace.Point(new PointD(3100, 1420)), [Primary, Right], [PrimaryBounds, RightBounds]));
    }

    [Fact]
    public void TheScreenAtAPointIsTheOneHoldingItElseTheNearest()
    {
        RectD[] bounds = [DeskSpace.Rect(PrimaryBounds), DeskSpace.Rect(RightBounds)];
        Assert.Equal(bounds[1], DeskSpace.ScreenAt(DeskSpace.Point(new PointD(2000, 100)), bounds));
        Assert.Equal(bounds[0], DeskSpace.ScreenAt(DeskSpace.Point(new PointD(-500, 100)), bounds));
        Assert.Equal(bounds[1], DeskSpace.ScreenAt(DeskSpace.Point(new PointD(5000, 1430)), bounds));
    }
}
