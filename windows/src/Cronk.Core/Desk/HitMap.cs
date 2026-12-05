namespace Cronk.Core.Desk;

/// <summary>
/// Where he is solid: a 32×32 map of his alpha, row 0 at the top, sampled under the cursor every frame
/// (Sources/Companion.swift:196-206 builds it, :608-611 reads it).
/// </summary>
public sealed class HitMap
{
    public const int Cells = 32;

    /// <summary>Alpha above this is fur (Sources/Companion.swift:611).</summary>
    public const int SolidAlpha = 36;

    private readonly byte[] _alpha;

    private HitMap(byte[] alpha) => _alpha = alpha;

    /// <summary>Box-averages the alpha of a side × side premultiplied RGBA frame into 32×32 cells.</summary>
    public static HitMap FromFrame(ReadOnlySpan<byte> rgbaPremul, int side)
    {
        if (side <= 0 || rgbaPremul.Length != side * side * 4)
            throw new ArgumentException($"Expected {side}×{side} RGBA pixels", nameof(rgbaPremul));
        var alpha = new byte[Cells * Cells];
        for (var row = 0; row < Cells; row++)
        {
            int top = row * side / Cells, bottom = Math.Max(top + 1, (row + 1) * side / Cells);
            for (var col = 0; col < Cells; col++)
            {
                int left = col * side / Cells, right = Math.Max(left + 1, (col + 1) * side / Cells);
                long sum = 0;
                for (var y = top; y < bottom; y++)
                    for (var x = left; x < right; x++)
                        sum += rgbaPremul[(y * side + x) * 4 + 3];
                alpha[row * Cells + col] = (byte)(sum / ((bottom - top) * (right - left)));
            }
        }
        return new HitMap(alpha);
    }

    /// <summary>
    /// Whether a y-up design point lands on fur. The picture is where the sprite is drawn (y-up);
    /// a mirrored sprite reads its columns right to left.
    /// </summary>
    public bool Hit(PointD designPoint, RectD pictureYUp, bool mirrored)
    {
        if (!pictureYUp.Contains(designPoint)) return false;
        var u = (designPoint.X - pictureYUp.X) / pictureYUp.Width;
        if (mirrored) u = 1 - u;
        var v = 1 - (designPoint.Y - pictureYUp.Y) / pictureYUp.Height;
        var col = Math.Clamp((int)(u * Cells), 0, Cells - 1);
        var row = Math.Clamp((int)(v * Cells), 0, Cells - 1);
        return _alpha[row * Cells + col] > SolidAlpha;
    }
}
