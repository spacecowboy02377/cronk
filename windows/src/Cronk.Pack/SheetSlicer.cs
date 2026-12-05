using SkiaSharp;

namespace Cronk.Pack;

public static class SheetSlicer
{
    /// <summary>
    /// The sheet's frames, row-major, each as side × side × 4 bytes of premultiplied RGBA
    /// (the layout the Mac's packer writes: tools/pack.swift).
    /// </summary>
    public static IEnumerable<byte[]> Tiles(SKBitmap sheet, int side, int columns, int frames)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var rows = (frames + columns - 1) / columns;
        if (sheet.Width < columns * side || sheet.Height < rows * side)
            throw new InvalidDataException($"A {sheet.Width}×{sheet.Height} sheet can't hold {frames} frames of {side} px in {columns} columns");
        return Slice(sheet, side, columns, frames);
    }

    private static IEnumerable<byte[]> Slice(SKBitmap sheet, int side, int columns, int frames)
    {
        var info = new SKImageInfo(side, side, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var pixmap = sheet.PeekPixels()
            ?? throw new InvalidDataException("The sheet's pixels can't be read");
        for (var i = 0; i < frames; i++)
        {
            var tile = new byte[info.BytesSize];
            unsafe
            {
                fixed (byte* dst = tile)
                {
                    if (!pixmap.ReadPixels(info, (IntPtr)dst, info.RowBytes, i % columns * side, i / columns * side))
                        throw new InvalidDataException($"Frame {i} can't be read from the sheet");
                }
            }
            yield return tile;
        }
    }
}
