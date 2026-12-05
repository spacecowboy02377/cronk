using Cronk.Core.Art;

namespace Cronk.Core.Tests.Art;

/// <summary>The prop plates' index, art/props/index.json (Sources/PropArt.swift).</summary>
public class PropIndexTests
{
    private static readonly PropIndex Repo = PropIndex.Load(Path.Combine(RepoArt.Folder, "props"));

    [Fact] public void ReadsEveryPropClip()
    {
        Assert.True(Repo.Has("Calm_Read_Chuckle"));
        Assert.True(Repo.Has("Life_SignWrite"));
        Assert.False(Repo.Has("Desk_Idle"));
        Assert.Equal(29, Repo.Names.Count);
    }

    [Fact] public void ATileIsItsSheetRectAndItsOffsetFromTheBodyPlate()
    {
        Assert.Equal(new PropTile(0, 0, 105, 65, 138, 152), Repo.Tile("Calm_Read_Chuckle", 0));
        Assert.Equal(new PropTile(106, 0, 103, 64, 140, 153), Repo.Tile("Calm_Read_Chuckle", 1));
    }

    [Fact] public void EmptyTilesOutOfRangeFramesAndUnknownClipsHaveNoPlate()
    {
        Assert.Null(Repo.Tile("Calm_Read_Finish", 62));   // [0,0,0,0,0,0]: no prop that frame
        Assert.Null(Repo.Tile("Calm_Read_Chuckle", 180));
        Assert.Null(Repo.Tile("Calm_Read_Chuckle", -1));
        Assert.Null(Repo.Tile("Desk_Idle", 0));
    }

    [Fact] public void ShortRowsHaveNoPlate()
    {
        var index = PropIndex.Parse("""{"A":[[1,2,3,4,5],[1,2,3,4,5,6,7],[0,0,3,0,1,1]]}""", "test");
        Assert.Null(index.Tile("A", 0));
        Assert.Null(index.Tile("A", 1));
        Assert.Null(index.Tile("A", 2));
    }

    [Fact] public void ThePlacementIsInThe194SpaceYUp()
    {
        // Sources/PropArt.swift:83-85: x = ox·s, y = (body − oy − h)·s, s = 194 / body.
        var rect = new PropTile(0, 0, 105, 65, 138, 152).Placement(288);
        const double s = 194.0 / 288;
        Assert.Equal(138 * s, rect.X, 12);
        Assert.Equal((288 - 152 - 65) * s, rect.Y, 12);
        Assert.Equal(105 * s, rect.Width, 12);
        Assert.Equal(65 * s, rect.Height, 12);
    }

    [Fact] public void ACorruptIndexSaysWhere()
    {
        var e = Assert.Throws<InvalidDataException>(() => PropIndex.Parse("""{"A":[[1,"x"]]}""", "props/index.json"));
        Assert.Contains("props/index.json", e.Message);
        Assert.Throws<InvalidDataException>(() => PropIndex.Parse("null", "props/index.json"));
    }

    [Fact] public void AMissingIndexIsMissingArt() =>
        Assert.Throws<ArtMissingException>(() => PropIndex.Load(Path.Combine(RepoArt.Folder, "no-such-props")));
}

/// <summary>The berry plate sheet, art/props/berry.png: 8×8 cells of 96 px, 64 spin frames (Sources/PropArt.swift:20-28, 89-95).</summary>
public class BerrySheetTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(Math.PI / 32, 1)]              // one cell per 1/64 turn
    [InlineData(Math.PI, 32)]
    [InlineData(2 * Math.PI, 0)]               // a whole turn is back to the start
    [InlineData(-Math.PI / 32, 63)]            // backwards wraps round
    [InlineData(4 * Math.PI + Math.PI / 2, 16)]
    [InlineData(2 * Math.PI * 0.999, 0)]       // rounds to 64, which wraps
    [InlineData(2 * Math.PI * (1.6 / 64), 2)]  // to the nearest cell
    [InlineData(2 * Math.PI * (1.4 / 64), 1)]
    public void TheSpinPicksACell(double spin, int cell) => Assert.Equal(cell, BerrySheet.Index(spin));

    [Fact] public void CellsRunAlongRowsOf8()
    {
        Assert.Equal((0, 0), BerrySheet.CellOrigin(0));
        Assert.Equal((7 * 96, 0), BerrySheet.CellOrigin(7));
        Assert.Equal((96, 96), BerrySheet.CellOrigin(9));
        Assert.Equal((7 * 96, 7 * 96), BerrySheet.CellOrigin(63));
    }

    [Fact] public void TheBerryIsDrawn131RadiiEachWay()
    {
        var rect = BerrySheet.Rect(new PointD(10, 20), 8);
        Assert.Equal(10 - 8 * 1.31, rect.X, 12);
        Assert.Equal(20 - 8 * 1.31, rect.Y, 12);
        Assert.Equal(2 * 8 * 1.31, rect.Width, 12);
        Assert.Equal(rect.Width, rect.Height, 12);
    }

    [Fact] public void TheRepoSheetIsTheRightSize()
    {
        using var stream = File.OpenRead(Path.Combine(RepoArt.Folder, "props", BerrySheet.FileName));
        Span<byte> header = stackalloc byte[24];
        stream.ReadExactly(header);
        // PNG IHDR: width and height, big-endian, at bytes 16 and 20.
        Assert.Equal(BerrySheet.Side, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[16..]));
        Assert.Equal(BerrySheet.Side, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[20..]));
    }
}
