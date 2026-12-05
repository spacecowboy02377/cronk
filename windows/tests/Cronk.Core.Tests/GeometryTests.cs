namespace Cronk.Core.Tests;

public class GeometryTests
{
    [Fact] public void RectEdgesAndMiddles()
    {
        var r = new RectD(10, 20, 30, 40);
        Assert.Equal((10.0, 20.0, 40.0, 60.0, 25.0, 40.0), (r.MinX, r.MinY, r.MaxX, r.MaxY, r.MidX, r.MidY));
    }

    [Fact] public void OffsetInsetAndUnion()
    {
        var r = new RectD(10, 20, 30, 40);
        Assert.Equal(new RectD(13, 16, 30, 40), r.OffsetBy(3, -4));
        Assert.Equal(new RectD(-2, 8, 54, 64), r.InsetBy(-12, -12));
        Assert.Equal(new RectD(0, 20, 40, 45), r.Union(new RectD(0, 50, 5, 15)));
    }

    [Fact] public void PointArithmetic()
    {
        Assert.Equal(new PointD(4, 6), new PointD(1, 2) + new PointD(3, 4));
        Assert.Equal(new PointD(-2, -2), new PointD(1, 2) - new PointD(3, 4));
        Assert.Equal(new PointD(2, 4), new PointD(1, 2) * 2);
        Assert.Equal(5, new PointD(3, 4).Length);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0.5, 0.5)]
    [InlineData(2, 1)]
    public void UnitClamps(double t, double expected) => Assert.Equal(expected, Easing.Unit(t));

    [Fact] public void SmoothIsSmoothstep()
    {
        Assert.Equal(0, Easing.Smooth(-3));
        Assert.Equal(0.5, Easing.Smooth(0.5));
        Assert.Equal(0.15625, Easing.Smooth(0.25));
        Assert.Equal(1, Easing.Smooth(4));
    }
}
