using System.Runtime.InteropServices;

namespace Cronk.Core.Motion;

/// <summary>An offset in texture units (Sources/DragWarp.h, <c>CrocoOffset</c>): x right, y down the sprite.</summary>
public readonly record struct CrocoOffset(float X, float Y);

/// <summary>The pose the skin is warped into (Sources/DragWarp.h, <c>CrocoDeform</c>).</summary>
public readonly record struct CrocoDeform(CrocoOffset Pin, CrocoOffset Weight, CrocoOffset Lag, CrocoOffset TailLag,
                                          CrocoOffset Look, float Breath, float Amount, float Match);

/// <summary>
/// The carry's skin warp, ported from Sources/DragWarp.c as unsafe C# over spans. Single-precision float
/// arithmetic in the C's order of operations, with C's <c>fminf</c>/<c>fmaxf</c> and truncating casts, so the
/// output matches the C byte for byte up to the platform's <c>expf</c> (and clang contracting a*b+c into
/// fused multiply-adds on arm64, which the C# JIT never does).
/// </summary>
public static class DragWarp
{
    /// <summary>Transparent margin round the warped sprite, in pixels (Sources/DragWarp.h:7).</summary>
    public const int CrocoPad = 48;
    /// <summary>Side of the material, pick and follow maps (Sources/DragWarp.h:7).</summary>
    public const int CrocoMask = 48;
    private const int Cells = 32;                                                       // Sources/DragWarp.c:62

    /// <summary>The side of the warp's output for a sprite of <paramref name="side"/> pixels.</summary>
    public static int PaddedSide(int side) => side + 2 * CrocoPad;

    private readonly record struct Vertex(float X, float Y, float U, float V);

    // C's fminf/fmaxf: a NaN operand yields the other operand.
    private static float FMin(float a, float b) => float.IsNaN(a) ? b : float.IsNaN(b) ? a : a < b ? a : b;
    private static float FMax(float a, float b) => float.IsNaN(a) ? b : float.IsNaN(b) ? a : a > b ? a : b;
    private static float Clamp(float x, float hi) => FMin(hi, FMax(0, x));               // Sources/DragWarp.c:6
    private static float Limit(float x, float bound) => FMin(bound, FMax(-bound, x));    // Sources/DragWarp.c:7

    private static float Sample(ReadOnlySpan<byte> mat, float x, float y, int channel, int stride) // Sources/DragWarp.c:9-16
    {
        float mx = Clamp(x * CrocoMask - .5f, CrocoMask - 1), my = Clamp(y * CrocoMask - .5f, CrocoMask - 1);
        int ix = (int)mx, iy = (int)my, jx = (int)FMin(ix + 1, CrocoMask - 1), jy = (int)FMin(iy + 1, CrocoMask - 1);
        float fx = mx - ix, fy = my - iy;
        float a = mat[stride * (iy * CrocoMask + ix) + channel], b = mat[stride * (iy * CrocoMask + jx) + channel];
        float c = mat[stride * (jy * CrocoMask + ix) + channel], d = mat[stride * (jy * CrocoMask + jx) + channel];
        return ((a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy) / 255f;
    }

    private static float MaterialAt(ReadOnlySpan<byte> mat, float x, float y, int ch) => Sample(mat, x, y, ch, 4);

    // First and second order terms of a small turn. The muzzle leads because it sits forward of the neck.
    private static CrocoOffset HeadAt(ReadOnlySpan<byte> head, float u, float v, CrocoOffset look) // Sources/DragWarp.c:19-25
    {
        if (head.IsEmpty) return new CrocoOffset(0, 0);
        float x = Sample(head, u, v, 0, 3) - 128f / 255f, y = Sample(head, u, v, 1, 3) - 128f / 255f;
        float nose = Sample(head, u, v, 2, 3) - 128f / 255f;
        return new CrocoOffset(look.X * (nose - .5f * look.X * x + .20f * y),
                               look.Y * (nose - .5f * look.Y * y) - .20f * look.X * x);
    }

    private static CrocoOffset Correspondence(float u, float v, ReadOnlySpan<byte> picks, ReadOnlySpan<ushort> tris, ReadOnlySpan<short> verts) // Sources/DragWarp.c:27-34
    {
        int x = (int)Clamp(u * CrocoMask, CrocoMask - 1), y = (int)Clamp(v * CrocoMask, CrocoMask - 1);
        var pick = picks.Slice(4 * (y * CrocoMask + x), 4);
        var t = tris.Slice(3 * (pick[0] + 256 * pick[1]), 3);
        ReadOnlySpan<short> a = verts.Slice(2 * t[0], 2), b = verts.Slice(2 * t[1], 2), c = verts.Slice(2 * t[2], 2);
        float wb = pick[2] / 255f, wc = pick[3] / 255f, wa = 1 - wb - wc;
        return new CrocoOffset((wa * a[0] + wb * b[0] + wc * c[0]) / 16384f, (wa * a[1] + wb * b[1] + wc * c[1]) / 16384f);
    }

    // Rasterise the forward deformation. Each fragment samples the original, premultiplied sprite.
    // Every read and write is in bounds: x, y are clamped to the destination and ix + 1, iy + 1 to the source.
    private static unsafe void Triangle(Vertex a, Vertex b, Vertex c, byte* src, byte* dest, int side, int width) // Sources/DragWarp.c:37-60
    {
        float bx = b.X - a.X, by = b.Y - a.Y, cx = c.X - a.X, cy = c.Y - a.Y, det = bx * cy - by * cx;
        if (det < .0001f) return;
        int x0 = (int)Clamp(MathF.Ceiling(FMin(a.X, FMin(b.X, c.X)) - .5f), width - 1);
        int x1 = (int)Clamp(MathF.Floor(FMax(a.X, FMax(b.X, c.X)) - .5f), width - 1);
        int y0 = (int)Clamp(MathF.Ceiling(FMin(a.Y, FMin(b.Y, c.Y)) - .5f), width - 1);
        int y1 = (int)Clamp(MathF.Floor(FMax(a.Y, FMax(b.Y, c.Y)) - .5f), width - 1);
        float inv = 1f / det;
        for (int y = y0; y <= y1; y++)
        {
            float dx = x0 + .5f - a.X, dy = y + .5f - a.Y, u = (dx * cy - dy * cx) * inv, v = (bx * dy - by * dx) * inv;
            for (int x = x0; x <= x1; x++, u += cy * inv, v -= by * inv)
            {
                if (u < -.0001f || v < -.0001f || u + v > 1.0001f) continue;
                float sx = Clamp(a.U + u * (b.U - a.U) + v * (c.U - a.U) - .5f, side - 1.001f);
                float sy = Clamp(a.V + u * (b.V - a.V) + v * (c.V - a.V) - .5f, side - 1.001f);
                int ix = (int)sx, iy = (int)sy, wx = (int)((sx - ix) * 256), wy = (int)((sy - iy) * 256);
                byte* top = src + 4 * (iy * side + ix), bot = top + 4 * side;
                byte* output = dest + 4 * (y * width + x);
                for (int k = 0; k < 4; k++)
                {
                    int upper = top[k] * (256 - wx) + top[k + 4] * wx, lower = bot[k] * (256 - wx) + bot[k + 4] * wx;
                    output[k] = (byte)((upper * (256 - wy) + lower * wy + 32768) >> 16);
                }
            }
        }
    }

    // Splitting the cell at the actual pinch gives the mesh an exact, stationary vertex there.
    private static float Knot(int k, int split, float pin) // Sources/DragWarp.c:64-67
    {
        if (k == split) return pin;
        return (float)(k - (k > split ? 1 : 0)) / Cells;
    }

    /// <summary>
    /// Warps the premultiplied RGBA <paramref name="src"/> (<paramref name="side"/>² × 4 bytes) into
    /// <paramref name="dest"/> (<see cref="PaddedSide"/>² × 4 bytes, which the caller clears: pixels nothing
    /// covers are left as they were), Sources/DragWarp.c:68-107. <paramref name="material"/> is the clip
    /// frame's .grip map (48² × 4). An empty <paramref name="head"/> (the .follow map, 48² × 3) means no head
    /// turn; <paramref name="picks"/> (48² × 4), <paramref name="triangles"/> and <paramref name="vertices"/>
    /// (the target frame's int16 pairs) drive the match toward another pose and are ignored when any is empty.
    /// </summary>
    public static unsafe void CrocoWarp(ReadOnlySpan<byte> src, Span<byte> dest, int side, ReadOnlySpan<byte> material,
                                        CrocoDeform pose, ReadOnlySpan<byte> head, ReadOnlySpan<byte> picks,
                                        ReadOnlySpan<ushort> triangles, ReadOnlySpan<short> vertices, CrocoOffset matchedPin)
    {
        const int maskBytes = CrocoMask * CrocoMask;
        if (side < 2) throw new ArgumentException("The sprite must be at least 2 pixels", nameof(side));
        int width = side + 2 * CrocoPad;
        if (src.Length < side * side * 4) throw new ArgumentException($"The sprite must be {side}² × 4 bytes", nameof(src));
        if (dest.Length < width * width * 4) throw new ArgumentException($"The output must be {width}² × 4 bytes", nameof(dest));
        if (material.Length < maskBytes * 4) throw new ArgumentException($"The material map must be {CrocoMask}² × 4 bytes", nameof(material));
        if (!head.IsEmpty && head.Length < maskBytes * 3) throw new ArgumentException($"The follow map must be {CrocoMask}² × 3 bytes", nameof(head));
        if (!picks.IsEmpty && picks.Length < maskBytes * 4) throw new ArgumentException($"The pick map must be {CrocoMask}² × 4 bytes", nameof(picks));

        const int knots = Cells + 2;
        Span<Vertex> grid = stackalloc Vertex[knots * knots];
        int left = side, right = 0, top = side, bottom = 0;
        for (int y = 0; y < side; y++) for (int x = 0; x < side; x++) if (src[4 * (y * side + x) + 3] != 0)
        {
            if (x < left) left = x; if (x > right) right = x; if (y < top) top = y; if (y > bottom) bottom = y;
        }
        float soft = MaterialAt(material, pose.Pin.X, pose.Pin.Y, 3);                                          // Sources/DragWarp.c:76
        float distal = MaterialAt(material, pose.Pin.X, pose.Pin.Y, 0) + MaterialAt(material, pose.Pin.X, pose.Pin.Y, 2);
        float spread = .153f + .055f * soft + .025f * distal;                                                  // Sources/DragWarp.c:78
        CrocoOffset heldHead = HeadAt(head, pose.Pin.X, pose.Pin.Y, pose.Look);
        int splitX = (int)(pose.Pin.X * Cells) + 1, splitY = (int)(pose.Pin.Y * Cells) + 1;
        bool matching = !picks.IsEmpty && !triangles.IsEmpty && !vertices.IsEmpty && pose.Match > 0;
        for (int y = 0; y < knots; y++) for (int x = 0; x < knots; x++)
        {
            float u = Knot(x, splitX, pose.Pin.X), v = Knot(y, splitY, pose.Pin.Y);
            float dx = u - pose.Pin.X, dy = v - pose.Pin.Y;
            float free = 1 - MathF.Exp(-(dx * dx + dy * dy) / (spread * spread));
            float arm = MaterialAt(material, u, v, 0), leg = MaterialAt(material, u, v, 1), tail = MaterialAt(material, u, v, 2), belly = MaterialAt(material, u, v, 3);
            float sag = free * (.62f + .34f * soft + .23f * distal + .29f * arm + .38f * leg + .48f * tail + .10f * belly); // Sources/DragWarp.c:86
            float lag = free * (.21f + .70f * arm + .47f * leg + .23f * belly);                                // Sources/DragWarp.c:87
            float trail = free * (.97f * tail + .19f * leg);                                                   // Sources/DragWarp.c:88
            CrocoOffset gaze = HeadAt(head, u, v, pose.Look);
            float ox = pose.Weight.X * sag + pose.Lag.X * lag + pose.TailLag.X * trail + gaze.X - heldHead.X;
            float oy = pose.Weight.Y * sag + pose.Lag.Y * lag + pose.TailLag.Y * trail + gaze.Y - heldHead.Y;
            ox += dx * belly * pose.Breath * free; oy += dy * belly * pose.Breath * free;
            ox *= pose.Amount; oy *= pose.Amount;
            if (matching)
            {
                CrocoOffset m = Correspondence(u, v, picks, triangles, vertices);
                ox += Limit(m.X - matchedPin.X - dx, .27f) * pose.Match * free;                                // Sources/DragWarp.c:96
                oy += Limit(m.Y - matchedPin.Y - dy, .27f) * pose.Match * free;                                // Sources/DragWarp.c:97
            }
            grid[y * knots + x] = new Vertex((u + ox) * side + CrocoPad, (v + oy) * side + CrocoPad, u * side, v * side);
        }
        fixed (byte* source = src)
        fixed (byte* output = dest)
        {
            for (int y = 0; y <= Cells; y++) for (int x = 0; x <= Cells; x++)
            {
                Vertex a = grid[y * knots + x], b = grid[y * knots + x + 1], c = grid[(y + 1) * knots + x], d = grid[(y + 1) * knots + x + 1];
                if (d.U < left - 1 || a.U > right + 2 || d.V < top - 1 || a.V > bottom + 2) continue;
                Triangle(a, b, c, source, output, side, width); Triangle(b, d, c, source, output, side, width);
            }
        }
    }

    /// <summary>Reads int16 vertex pairs (or uint16 triangles) from little-endian art bytes.</summary>
    internal static ReadOnlySpan<T> View<T>(ReadOnlySpan<byte> bytes) where T : struct => MemoryMarshal.Cast<byte, T>(bytes);
}
