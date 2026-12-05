using Cronk.Core.Art;
using SkiaSharp;

namespace Cronk.App;

/// <summary>Decodes his WebP and PNG art with SkiaSharp, premultiplied once, as the Mac does on its loader queues.</summary>
internal static class ImageFiles
{
    /// <summary>A file's pixels as premultiplied RGBA, row 0 at the top (Sources/Art.swift:56-69). Any thread.</summary>
    public static unsafe byte[] DecodeRgba(string path, out int width, out int height)
    {
        using var codec = Open(path);
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var pixels = new byte[info.BytesSize64 <= int.MaxValue ? info.BytesSize : throw new InvalidDataException($"{path} is too big")];
        fixed (byte* p = pixels) Check(codec.GetPixels(info, (IntPtr)p), path);
        (width, height) = (info.Width, info.Height);
        return pixels;
    }

    /// <summary>
    /// A file as an immutable raster image in the screen's byte order, premultiplied once here rather than on
    /// every draw (Sources/PropArt.swift:39-54). Any thread.
    /// </summary>
    public static SKImage DecodeImage(string path)
    {
        using var codec = Open(path);
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKImageInfo.PlatformColorType, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        Check(codec.GetPixels(info, bitmap.GetPixels()), path);
        bitmap.SetImmutable();
        return SKImage.FromBitmap(bitmap) ?? throw new InvalidDataException($"{path} can't be made into an image");
    }

    private static SKCodec Open(string path)
    {
        if (!File.Exists(path)) throw new ArtMissingException(path);
        return SKCodec.Create(path) ?? throw new InvalidDataException($"{path} can't be decoded");
    }

    private static void Check(SKCodecResult result, string path)
    {
        if (result != SKCodecResult.Success) throw new InvalidDataException($"{path} can't be decoded: {result}");
    }
}
