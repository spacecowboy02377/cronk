using Cronk.Core;

namespace Cronk.Core.Tests;

public class DesignSpaceTests
{
    [Theory]
    [InlineData(70, 171, 157)]
    [InlineData(100, 244, 224)]
    [InlineData(150, 366, 336)]
    public void WindowSizeRoundsLikeTheMac(int percent, int width, int height) =>
        Assert.Equal((width, height), DesignSpace.WindowPoints(percent));

    [Fact]
    public void PictureFlipsToTopDown() =>
        Assert.Equal(new RectD(25, 34, 194, 194), DesignSpace.ToTopDown(DesignSpace.PetPicture));  // 224 - (-4 + 194) = 34
}
