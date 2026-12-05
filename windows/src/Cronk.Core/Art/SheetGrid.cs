namespace Cronk.Core.Art;

/// <summary>
/// A routine's sprite sheet (Sources/Art.swift, <c>IdleSheet</c>): side × side tiles, row-major, <c>columns</c>
/// per row, premultiplied RGBA, row 0 at the top. The sheet is decoded once; each frame copies its tile out.
/// </summary>
public static class SheetGrid
{
    /// <summary>Rows of tiles a clip needs.</summary>
    public static int Rows(int frames, int columns) => (frames + columns - 1) / columns;

    /// <summary>A sheet is exactly its columns wide and at least its rows tall (Sources/Art.swift:59).</summary>
    public static bool Fits(ClipInfo clip, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return width == clip.Columns * clip.Side && height >= Rows(clip.Frames, clip.Columns) * clip.Side;
    }

    /// <summary>The tile's top-left pixel.</summary>
    public static (int X, int Y) Origin(int index, int columns, int side) => (index % columns * side, index / columns * side);

    /// <summary>The byte offset of the tile's top-left pixel in rows of <paramref name="stride"/> bytes (Sources/Art.swift:71).</summary>
    public static int Offset(int index, int columns, int side, int stride) => index / columns * side * stride + index % columns * 4 * side;

    /// <summary>Copies tile <paramref name="index"/> of a sheet into <paramref name="tile"/>, side × side × 4 bytes (Sources/Art.swift:70-79).</summary>
    public static void CopyTile(ReadOnlySpan<byte> sheet, int stride, int index, int columns, int side, Span<byte> tile)
    {
        var row = 4 * side;
        if (tile.Length != row * side) throw new ArgumentException($"A tile is {row * side} bytes", nameof(tile));
        var start = Offset(index, columns, side, stride);
        if (index < 0 || index % columns * row + row > stride || start + (side - 1) * stride + row > sheet.Length)
            throw new ArgumentOutOfRangeException(nameof(index), $"Tile {index} is off the sheet");
        for (var y = 0; y < side; y++)
            sheet.Slice(start + y * stride, row).CopyTo(tile.Slice(y * row, row));
    }
}
