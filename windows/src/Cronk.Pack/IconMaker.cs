using System.Buffers.Binary;
using SkiaSharp;

namespace Cronk.Pack;

/// <summary>
/// Cronk.exe's icon from his Mac app icon (<c>art/Croco.icns</c>, written by tools/app_icon.py): the largest PNG in the
/// .icns, cropped to the rounded body and its shadow on Apple's 1024 px layout (Windows icons carry little margin),
/// written as an .ico with the sizes Explorer, the taskbar and the tray ask for.
/// </summary>
public static class IconMaker
{
    /// <summary>The sizes in the .ico, in pixels.</summary>
    public static readonly IReadOnlyList<int> Sizes = [16, 20, 24, 32, 40, 48, 64, 256];

    /// <summary>Apple's icon body is 824 px at (100, 100) on 1024 (tools/app_icon.py); 16 px more keeps its shadow.</summary>
    private const double Canvas = 1024, Crop = 84;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static void Make(string icnsPath, string icoPath)
    {
        using var source = SKBitmap.Decode(LargestPng(File.ReadAllBytes(icnsPath), icnsPath))
            ?? throw new InvalidDataException($"{icnsPath}: its largest image can't be decoded");
        var margin = (int)Math.Round(Crop / Canvas * source.Width);
        using var body = new SKBitmap(source.Width - 2 * margin, source.Height - 2 * margin);
        if (!source.ExtractSubset(body, new SKRectI(margin, margin, source.Width - margin, source.Height - margin)))
            throw new InvalidDataException($"{icnsPath}: its image is too small to crop");
        var frames = Sizes.Select(size => (size, Png(body, size))).ToList();
        var temp = icoPath + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(icoPath))!);
        File.WriteAllBytes(temp, Ico(frames));
        File.Move(temp, icoPath, overwrite: true);
    }

    /// <summary>The biggest PNG among an .icns file's images (each: a 4-byte type, a big-endian length, the data).</summary>
    public static byte[] LargestPng(byte[] icns, string name = "the .icns")
    {
        ArgumentNullException.ThrowIfNull(icns);
        if (icns.Length < 8 || icns[0] != 'i' || icns[1] != 'c' || icns[2] != 'n' || icns[3] != 's')
            throw new InvalidDataException($"{name} isn't an .icns file");
        // Lengths are read as long: a corrupt one near 4 GB must not wrap round past the bounds checks.
        var total = Math.Min(icns.Length, (long)BinaryPrimitives.ReadUInt32BigEndian(icns.AsSpan(4)));
        byte[]? best = null;
        var bestWidth = 0u;
        for (var at = 8; at + 8 <= total;)
        {
            long length = BinaryPrimitives.ReadUInt32BigEndian(icns.AsSpan(at + 4));
            if (length < 8 || length > total - at) throw new InvalidDataException($"{name} has a broken image at byte {at}");
            var data = icns.AsSpan(at + 8, (int)length - 8);
            if (data.Length >= 24 && data[..8].SequenceEqual(PngSignature))
            {
                var width = BinaryPrimitives.ReadUInt32BigEndian(data[16..]);
                if (width > bestWidth) { bestWidth = width; best = data.ToArray(); }
            }
            at += (int)length;
        }
        return best ?? throw new InvalidDataException($"{name} holds no PNG image");
    }

    /// <summary><paramref name="image"/> at <paramref name="size"/> px as a PNG, halved step by step so no detail aliases.</summary>
    private static byte[] Png(SKBitmap image, int size)
    {
        var current = image;
        try
        {
            while (current.Width >= size * 2)
            {
                var half = Resize(current, current.Width / 2);
                if (!ReferenceEquals(current, image)) current.Dispose();
                current = half;
            }
            using var final = Resize(current, size);
            using var encoded = final.Encode(SKEncodedImageFormat.Png, 100);
            return encoded.ToArray();
        }
        finally
        {
            if (!ReferenceEquals(current, image)) current.Dispose();
        }
    }

    private static SKBitmap Resize(SKBitmap from, int side) =>
        from.Resize(from.Info.WithSize(side, side), new SKSamplingOptions(SKCubicResampler.Mitchell))   // premultiplied: no fringes
        ?? throw new InvalidDataException($"couldn't resize the icon to {side} px");

    /// <summary>An .ico holding PNG frames: a 6-byte header, a 16-byte entry per frame, then the PNGs.</summary>
    public static byte[] Ico(IReadOnlyList<(int Size, byte[] Png)> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)frames.Count);
        var offset = 6 + 16 * frames.Count;
        foreach (var (size, png) in frames)
        {
            var side = (byte)(size >= 256 ? 0 : size);   // 0 stands for 256
            writer.Write(side); writer.Write(side); writer.Write((byte)0); writer.Write((byte)0);
            writer.Write((ushort)1); writer.Write((ushort)32);
            writer.Write(png.Length); writer.Write(offset);
            offset += png.Length;
        }
        foreach (var (_, png) in frames) writer.Write(png);
        writer.Flush();
        return stream.ToArray();
    }
}
