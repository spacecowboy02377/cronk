using Cronk.Core.Art;

namespace Cronk.Core.Tests.Art;

/// <summary>Routine sprite sheets: tiles row-major, <c>columns</c> per row (Sources/Art.swift, <c>IdleSheet</c>).</summary>
public class SheetGridTests
{
    private static ClipInfo Clip(int frames, int side, int columns) =>
        new("Test", frames, 60, side, columns, new RoutineInfo("Test", "Fidget", true));

    [Fact] public void RowsRoundUp()
    {
        Assert.Equal(1, SheetGrid.Rows(8, 8));
        Assert.Equal(2, SheetGrid.Rows(9, 8));
        Assert.Equal(23, SheetGrid.Rows(180, 8));
    }

    [Fact] public void ASheetMustBeExactlyAsWideAsItsColumnsAndTallEnough()
    {
        var clip = Clip(frames: 9, side: 4, columns: 8);
        Assert.True(SheetGrid.Fits(clip, 32, 8));
        Assert.True(SheetGrid.Fits(clip, 32, 12));    // spare rows are fine (Sources/Art.swift:59)
        Assert.False(SheetGrid.Fits(clip, 36, 8));    // the width must match exactly
        Assert.False(SheetGrid.Fits(clip, 32, 7));
    }

    [Fact] public void TilesRunAlongEachRowThenDown()
    {
        Assert.Equal((0, 0), SheetGrid.Origin(0, 8, 288));
        Assert.Equal((7 * 288, 0), SheetGrid.Origin(7, 8, 288));
        Assert.Equal((288, 288), SheetGrid.Origin(9, 8, 288));
    }

    [Fact] public void TheTileOffsetIsTheSwiftsByteOffset()
    {
        // Sources/Art.swift:71: (index/columns)·side·stride + (index%columns)·4·side.
        var stride = 8 * 288 * 4;
        Assert.Equal(0, SheetGrid.Offset(0, 8, 288, stride));
        Assert.Equal(3 * 4 * 288, SheetGrid.Offset(3, 8, 288, stride));
        Assert.Equal(2 * 288 * stride + 5 * 4 * 288, SheetGrid.Offset(21, 8, 288, stride));
    }

    [Fact] public void CopyTileTakesOneTileRowByRow()
    {
        // A 3-column, 2-row sheet of 2×2 tiles; every pixel's red is its tile, green its row in the tile.
        const int side = 2, columns = 3, width = side * columns, stride = width * 4;
        var sheet = new byte[stride * side * 2];
        for (var y = 0; y < side * 2; y++)
            for (var x = 0; x < width; x++)
            {
                var at = y * stride + x * 4;
                sheet[at] = (byte)(y / side * columns + x / side);
                sheet[at + 1] = (byte)(y % side);
                sheet[at + 2] = (byte)(x % side);
                sheet[at + 3] = 255;
            }
        var tile = new byte[side * side * 4];
        SheetGrid.CopyTile(sheet, stride, 4, columns, side, tile);
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
                Assert.Equal(new byte[] { 4, (byte)y, (byte)x, 255 }, tile.AsSpan((y * side + x) * 4, 4).ToArray());
    }

    [Fact] public void CopyTileRefusesTheWrongBufferOrATileOffTheSheet()
    {
        var sheet = new byte[2 * 2 * 4 * 2];
        Assert.Throws<ArgumentException>(() => SheetGrid.CopyTile(sheet, 16, 0, 2, 2, new byte[15]));
        Assert.Throws<ArgumentOutOfRangeException>(() => SheetGrid.CopyTile(sheet, 16, 2, 2, 2, new byte[16]));
    }
}
