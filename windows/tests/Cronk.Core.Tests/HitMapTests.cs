using Cronk.Core.Desk;

namespace Cronk.Core.Tests;

[Collection(nameof(PackedArt))]
public class HitMapTests(PackedArt packed)
{
    [Fact] public void HisBellyIsSolidAndTheCornerIsNot()
    {
        var map = HitMap.FromFrame(packed.Frame("Desk_Idle", 0), 288);
        var picture = DesignSpace.PetPicture;
        Assert.True(map.Hit(new PointD(picture.X + picture.Width / 2, picture.Y + picture.Height * 0.35), picture, mirrored: true));
        Assert.False(map.Hit(new PointD(picture.X + 2, picture.Y + picture.Height - 2), picture, mirrored: true));
        Assert.False(map.Hit(new PointD(-50, -50), picture, mirrored: true));
    }

    [Fact] public void MirroringFlipsTheSampledColumn()
    {
        var frame = new byte[64 * 64 * 4];
        for (var y = 0; y < 64; y++)
            for (var x = 0; x < 2; x++) frame[(y * 64 + x) * 4 + 3] = 255;   // a solid strip on the sprite's left edge
        var map = HitMap.FromFrame(frame, 64);
        var picture = new RectD(0, 0, 100, 100);
        Assert.True(map.Hit(new PointD(1, 50), picture, mirrored: false));
        Assert.False(map.Hit(new PointD(1, 50), picture, mirrored: true));
        Assert.True(map.Hit(new PointD(99, 50), picture, mirrored: true));
    }

    [Theory]
    [InlineData(false, false, false, true)]   // cursor away from him: clicks pass through
    [InlineData(true, false, false, true)]    // over the empty window: clicks pass through
    [InlineData(true, true, false, false)]    // over him: he takes the click
    [InlineData(false, false, true, false)]   // while dragging, never pass through
    public void ClickThroughRule(bool inWindow, bool hit, bool dragging, bool passThrough) =>
        Assert.Equal(passThrough, ClickThrough.Decide(inWindow, hit, dragging));
}
