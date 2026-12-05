using System.Buffers.Binary;
using System.Text;
using Cronk.Pack;
using SkiaSharp;

namespace Cronk.Core.Tests;

/// <summary>Cronk.exe's icon from art/Croco.icns: reading the .icns and writing the .ico.</summary>
public class IconMakerTests
{
    /// <summary>The start of a PNG <paramref name="width"/> pixels wide: its signature and IHDR, all LargestPng reads.</summary>
    private static byte[] FakePng(uint width)
    {
        var png = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(png, 0);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(8), 13);
        Encoding.ASCII.GetBytes("IHDR").CopyTo(png, 12);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), width);
        return png;
    }

    /// <summary>An .icns holding <paramref name="images"/>: "icns", the total length, then each type, length and data.</summary>
    private static byte[] Icns(params (string Type, byte[] Data)[] images)
    {
        using var stream = new MemoryStream();
        stream.Write("icns"u8);
        stream.Write(new byte[4]);
        foreach (var (type, data) in images)
        {
            stream.Write(Encoding.ASCII.GetBytes(type));
            var length = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(length, (uint)(data.Length + 8));
            stream.Write(length);
            stream.Write(data);
        }
        var bytes = stream.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), (uint)bytes.Length);
        return bytes;
    }

    [Fact]
    public void ItTakesTheWidestPngAndSkipsOtherImages()
    {
        var icns = Icns(("ic07", FakePng(128)), ("is32", new byte[40]), ("ic10", FakePng(1024)), ("ic08", FakePng(256)));
        Assert.Equal(FakePng(1024), IconMaker.LargestPng(icns));
    }

    [Fact]
    public void AFileThatIsntAnIcnsOrHoldsNoPngIsRefused()
    {
        Assert.Throws<InvalidDataException>(() => IconMaker.LargestPng("nope1234"u8.ToArray()));
        Assert.Throws<InvalidDataException>(() => IconMaker.LargestPng(Icns(("is32", new byte[40]))));
    }

    [Theory]
    [InlineData(4u)]            // shorter than its own header
    [InlineData(5000u)]         // past the end of the file
    [InlineData(0x7FFFFFFCu)]   // so large that an int sum would wrap round
    [InlineData(0xFFFFFFF0u)]
    public void ABrokenImageLengthIsReportedNotThrownAsACrash(uint length)
    {
        var icns = Icns(("ic10", FakePng(1024)));
        BinaryPrimitives.WriteUInt32BigEndian(icns.AsSpan(12), length);
        var error = Assert.Throws<InvalidDataException>(() => IconMaker.LargestPng(icns, "Croco.icns"));
        Assert.Contains("broken image at byte 8", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheIcoHasAHeaderAnEntryPerFrameAndThePngsAfter()
    {
        byte[] small = [1, 2, 3], large = [4, 5, 6, 7, 8];
        var ico = IconMaker.Ico([(16, small), (256, large)]);
        Assert.Equal([0, 0, 1, 0, 2, 0], ico[..6]);                                   // reserved, type 1 (icon), 2 images
        Assert.Equal([16, 16, 0, 0, 1, 0, 32, 0], ico[6..14]);                        // 16 × 16, 1 plane, 32 bpp
        Assert.Equal((3, 38), (BinaryPrimitives.ReadInt32LittleEndian(ico.AsSpan(14)), BinaryPrimitives.ReadInt32LittleEndian(ico.AsSpan(18))));
        Assert.Equal([0, 0], ico[22..24]);                                            // 256 is written as 0
        Assert.Equal((5, 41), (BinaryPrimitives.ReadInt32LittleEndian(ico.AsSpan(30)), BinaryPrimitives.ReadInt32LittleEndian(ico.AsSpan(34))));
        Assert.Equal([.. small, .. large], ico[38..]);
    }

    [Fact]
    public void HisAppIconMakesAnIcoWithEverySizeWindowsAsksFor()
    {
        var icns = Path.Combine(RepoArt.Folder, "Croco.icns");
        Assert.Equal(1024, SKBitmap.DecodeBounds(IconMaker.LargestPng(File.ReadAllBytes(icns))).Width);
        var ico = Path.Combine(TestTemp.Folder("icon-"), "Cronk.ico");
        IconMaker.Make(icns, ico);
        var bytes = File.ReadAllBytes(ico);
        Assert.Equal(IconMaker.Sizes.Count, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4)));
        for (var i = 0; i < IconMaker.Sizes.Count; i++)
        {
            var entry = bytes.AsSpan(6 + 16 * i);
            int length = BinaryPrimitives.ReadInt32LittleEndian(entry[8..]), offset = BinaryPrimitives.ReadInt32LittleEndian(entry[12..]);
            var info = SKBitmap.DecodeBounds(bytes.AsSpan(offset, length).ToArray());
            Assert.Equal((IconMaker.Sizes[i], IconMaker.Sizes[i]), (info.Width, info.Height));
        }
    }
}
