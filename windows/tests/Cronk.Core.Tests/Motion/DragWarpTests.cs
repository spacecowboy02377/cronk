using Cronk.Core.Motion;

namespace Cronk.Core.Tests.Motion;

/// <summary>
/// The skin warp (Sources/DragWarp.c). No C compiler is available, so the expected values are derived by
/// reasoning through the C: an identity mesh at rest, a stationary vertex at the pinch, and displacements
/// of exactly the C's weights where the mesh is free (material all zero: sag 0.62, lag 0.21).
/// </summary>
public class DragWarpTests
{
    private const int Side = 200, Pad = DragWarp.CrocoPad, Width = Side + 2 * Pad;
    private static readonly byte[] NoMaterial = new byte[DragWarp.CrocoMask * DragWarp.CrocoMask * 4];

    /// <summary>An opaque square whose red is its column and green its row: a pixel names where it came from.</summary>
    private static byte[] Gradient()
    {
        var rgba = new byte[Side * Side * 4];
        for (var y = 0; y < Side; y++)
            for (var x = 0; x < Side; x++)
            {
                var i = 4 * (y * Side + x);
                (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = ((byte)x, (byte)y, 0, 255);
            }
        return rgba;
    }

    private static CrocoDeform Rest(float pinX = 0.5f, float pinY = 0.5f) =>
        new(new CrocoOffset(pinX, pinY), default, default, default, default, 0, 1, 0);

    private static byte[] Warp(byte[] src, CrocoDeform pose, byte[]? head = null, byte[]? picks = null,
                               ushort[]? triangles = null, short[]? vertices = null, CrocoOffset matched = default)
    {
        var dest = new byte[Width * Width * 4];
        DragWarp.CrocoWarp(src, dest, Side, NoMaterial, pose, head, picks, triangles, vertices, matched);
        return dest;
    }

    private static (int R, int G, int A) At(byte[] dest, int x, int y)
    {
        var i = 4 * (y * Width + x);
        return (dest[i], dest[i + 1], dest[i + 3]);
    }

    [Fact] public void AtRestTheWarpIsTheSpriteMovedIntoThePad()
    {
        var src = Gradient();
        var dest = Warp(src, Rest(0.37f, 0.61f));
        for (var y = 0; y < Width; y++)
            for (var x = 0; x < Width; x++)
            {
                var inside = x >= Pad && x < Pad + Side && y >= Pad && y < Pad + Side;
                for (var k = 0; k < 4; k++)
                {
                    var expected = inside ? src[4 * ((y - Pad) * Side + x - Pad) + k] : 0;
                    if (dest[4 * (y * Width + x) + k] != expected)
                        Assert.Fail($"({x}, {y})[{k}] is {dest[4 * (y * Width + x) + k]}, not {expected}");
                }
            }
    }

    [Fact] public void ATransparentSpriteDrawsNothing()
    {
        var pose = Rest() with { Weight = new CrocoOffset(0.1f, -0.2f) };
        Assert.All(Warp(new byte[Side * Side * 4], pose), b => Assert.Equal(0, b));
    }

    [Fact] public void ThePinchStaysPutHoweverHeIsPulled()
    {
        var pose = new CrocoDeform(new CrocoOffset(0.3f, 0.4f), new CrocoOffset(0.05f, 0.3f), new CrocoOffset(-0.2f, 0.1f),
                                   new CrocoOffset(0.1f, 0.1f), default, 0.016f, 1, 0);
        var dest = Warp(Gradient(), pose);
        var (r, g, a) = At(dest, Pad + 60, Pad + 80);
        Assert.InRange(r, 59, 61);
        Assert.InRange(g, 79, 81);
        Assert.Equal(255, a);
        // Far from the pinch he has moved: the pixel there came from elsewhere.
        var far = At(dest, Pad + 160, Pad + 180);
        Assert.NotEqual((160, 180), (far.R, far.G));
    }

    [Fact] public void WhereTheSkinIsFreeWeightSagsByPoint62AndLagByPoint21()
    {
        // Pin near the top; at (0.5, 0.8) free = 1 − e^(−0.36 / 0.153²) ≈ 1, so the skin there is translated
        // by (0.21 × lag.x, 0.62 × weight.y) of the side: (12.6, 24.8) px.
        var pose = Rest(0.5f, 0.2f) with { Weight = new CrocoOffset(0, 0.2f), Lag = new CrocoOffset(0.3f, 0) };
        AssertTranslated(Warp(Gradient(), pose), 100, 160, 0.21 * 0.3 * Side, 0.62 * 0.2 * Side);
    }

    [Fact] public void AmountScalesTheWholePose()
    {
        var pose = Rest(0.5f, 0.2f) with { Weight = new CrocoOffset(0, 0.2f), Lag = new CrocoOffset(0.3f, 0), Amount = 0.5f };
        AssertTranslated(Warp(Gradient(), pose), 100, 160, 0.5 * 0.21 * 0.3 * Side, 0.5 * 0.62 * 0.2 * Side);
        var none = pose with { Amount = 0 };
        Assert.Equal(Warp(Gradient(), Rest(0.5f, 0.2f)), Warp(Gradient(), none));
    }

    [Fact] public void TheMuzzleLeadsWhereTheFollowMapHasNose()
    {
        // Every channel of the follow map is 255 on the right half (+127/255 = k) and neutral (128) elsewhere;
        // the pinch is on the left, so it stays put and the right half turns by the C's first and second
        // order terms: x: look.x (k − ½ look.x k + 0.2 k), y: look.y (k − ½ look.y k) − 0.2 look.x k.
        var head = new byte[DragWarp.CrocoMask * DragWarp.CrocoMask * 3];
        for (var y = 0; y < DragWarp.CrocoMask; y++)
            for (var x = 0; x < DragWarp.CrocoMask; x++)
            {
                var i = 3 * (y * DragWarp.CrocoMask + x);
                var turned = (byte)(x >= DragWarp.CrocoMask / 2 ? 255 : 128);
                (head[i], head[i + 1], head[i + 2]) = (turned, turned, turned);
            }
        var pose = Rest(0.2f, 0.5f) with { Look = new CrocoOffset(0.2f, 0.1f) };
        var dest = Warp(Gradient(), pose, head);
        const double k = 127.0 / 255;
        AssertTranslated(dest, 170, 100, 0.2 * (k - 0.5 * 0.2 * k + 0.20 * k) * Side, (0.1 * (k - 0.5 * 0.1 * k) - 0.20 * 0.2 * k) * Side);
        AssertTranslated(dest, 40, 100, 0, 0);
    }

    [Fact] public void ThePinchIsAnExactVertexEvenWhereTheFollowMapTurnsSharply()
    {
        // The head turn isn't damped near the pinch, so a follow map that steps up just right of it moves
        // the regular knots there by pixels. The split knot sits exactly on the pinch, here on a pixel centre
        // (0.3025 × 200 = 60.5), which keeps that pixel's source exactly.
        var head = new byte[DragWarp.CrocoMask * DragWarp.CrocoMask * 3];
        for (var y = 0; y < DragWarp.CrocoMask; y++)
            for (var x = 0; x < DragWarp.CrocoMask; x++)
            {
                var i = 3 * (y * DragWarp.CrocoMask + x);
                var turned = (byte)(x >= 15 ? 255 : 128);
                (head[i], head[i + 1], head[i + 2]) = (turned, turned, turned);
            }
        var pose = Rest(0.3025f, 0.4025f) with { Look = new CrocoOffset(0.2f, 0.1f) };
        Assert.Equal((60, 80, 255), At(Warp(Gradient(), pose, head), Pad + 60, Pad + 80));
    }

    // Material channels (Sources/DragWarp.c:76-88): arm, leg, tail, belly. Arm and tail are distal; belly is
    // soft. Each widens the free zone (spread) and adds its own weight to sag, lag and trail.
    [Theory]
    [InlineData(0, 0.178, 0.62 + 0.23 + 0.29, 0.21 + 0.70, 0)]
    [InlineData(1, 0.153, 0.62 + 0.38, 0.21 + 0.47, 0.19)]
    [InlineData(2, 0.178, 0.62 + 0.23 + 0.48, 0.21, 0.97)]
    [InlineData(3, 0.208, 0.62 + 0.34 + 0.10, 0.21 + 0.23, 0)]
    public void EachMaterialChannelHasItsOwnWeights(int channel, double spread, double sag, double lag, double trail)
    {
        var material = new byte[DragWarp.CrocoMask * DragWarp.CrocoMask * 4];
        for (var i = channel; i < material.Length; i += 4) material[i] = 255;
        var pose = Rest(0.5f, 0.2f) with { Weight = new CrocoOffset(0, 0.1f), Lag = new CrocoOffset(0.1f, 0), TailLag = new CrocoOffset(0.1f, 0) };
        var dest = new byte[Width * Width * 4];
        DragWarp.CrocoWarp(Gradient(), dest, Side, material, pose, default, default, default, default, default);
        var free = 1 - Math.Exp(-0.36 / (spread * spread));
        AssertTranslated(dest, 100, 160, (0.1 * lag + 0.1 * trail) * free * Side, 0.1 * sag * free * Side);
    }

    [Fact] public void BreathingSwellsTheBellyAboutThePinch()
    {
        // With belly everywhere, breath moves free skin by breath × (its offset from the pinch): straight
        // down below the pinch, and out to the side as well off its column.
        var material = new byte[DragWarp.CrocoMask * DragWarp.CrocoMask * 4];
        for (var i = 3; i < material.Length; i += 4) material[i] = 255;
        var pose = Rest(0.5f, 0.2f) with { Breath = 0.1f };
        var dest = new byte[Width * Width * 4];
        DragWarp.CrocoWarp(Gradient(), dest, Side, material, pose, default, default, default, default, default);
        var free = 1 - Math.Exp(-0.36 / (0.208 * 0.208));
        AssertTranslated(dest, 100, 160, 0, 0.1 * 0.6 * free * Side, tolerance: 1);
        var aside = 1 - Math.Exp(-(0.09 + 0.36) / (0.208 * 0.208));
        AssertTranslated(dest, 160, 160, 0.1 * 0.3 * aside * Side, 0.1 * 0.6 * aside * Side, tolerance: 1);
    }
    [Fact] public void EveryPixelComesFromWhereTheCsFieldSendsIt()
    {
        // Uniform material (half tail, full belly), so every C term is in play across the whole sprite,
        // including where the free zone (its spread) is only partly free. A small sprite whose red and green
        // climb 4 levels a pixel names each pixel's source to an eighth of a pixel; pushing that source
        // through the C's displacement must land back on the pixel, to within that rounding stretched by
        // the field's slope and the mesh's linear cells.
        const int side = 64, width = side + 2 * Pad;
        var src = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
                (src[4 * (y * side + x)], src[4 * (y * side + x) + 1], src[4 * (y * side + x) + 3]) = ((byte)(4 * x), (byte)(4 * y), 255);
        double arm = 0, leg = 0, tail = 128 / 255.0, belly = 1;
        var material = new byte[DragWarp.CrocoMask * DragWarp.CrocoMask * 4];
        for (var i = 0; i < material.Length; i += 4) (material[i + 2], material[i + 3]) = (128, 255);
        var pose = Rest(0.5f, 0.3f) with { Weight = new CrocoOffset(0.05f, 0.15f), Lag = new CrocoOffset(-0.04f, 0.03f),
                                           TailLag = new CrocoOffset(0.06f, 0), Breath = 0.05f };
        var dest = new byte[width * width * 4];
        DragWarp.CrocoWarp(src, dest, side, material, pose, default, default, default, default, default);
        double soft = belly, distal = arm + tail, spread = .153 + .055 * soft + .025 * distal;
        PointD Moved(double u, double v)
        {
            double dx = u - pose.Pin.X, dy = v - pose.Pin.Y, free = 1 - Math.Exp(-(dx * dx + dy * dy) / (spread * spread));
            double sag = free * (.62 + .34 * soft + .23 * distal + .29 * arm + .38 * leg + .48 * tail + .10 * belly);
            double lag = free * (.21 + .70 * arm + .47 * leg + .23 * belly), trail = free * (.97 * tail + .19 * leg);
            return new PointD(u + pose.Weight.X * sag + pose.Lag.X * lag + pose.TailLag.X * trail + dx * belly * pose.Breath * free,
                              v + pose.Weight.Y * sag + pose.Lag.Y * lag + pose.TailLag.Y * trail + dy * belly * pose.Breath * free);
        }
        var checkedPixels = 0;
        var worst = 0.0;
        for (var y = 0; y < width; y++)
            for (var x = 0; x < width; x++)
            {
                var i = 4 * (y * width + x);
                if (dest[i + 3] != 255 || dest[i] is < 8 or > 244 || dest[i + 1] is < 8 or > 244) continue;
                // The gradient's value is 4 × (source coordinate − ½), rounded.
                var landed = Moved((dest[i] / 4.0 + 0.5) / side, (dest[i + 1] / 4.0 + 0.5) / side) * side;
                worst = Math.Max(worst, Math.Max(Math.Abs(landed.X - (x + 0.5 - Pad)), Math.Abs(landed.Y - (y + 0.5 - Pad))));
                checkedPixels++;
            }
        Assert.True(checkedPixels > side * side / 2);
        Assert.InRange(worst, 0, 0.4);
    }

    [Fact] public void SkinTurnedInsideOutIsNotDrawn()
    {
        // The head turn isn't damped: a follow map whose nose climbs across him, with look.x = −3, sends
        // every column back past the pinch, mirroring the whole mesh left to right. Every triangle is then
        // turned over and the C skips it (det < 0.0001): nothing is drawn. Turned the other way, he is
        // stretched instead, and drawn.
        var head = new byte[DragWarp.CrocoMask * DragWarp.CrocoMask * 3];
        for (var y = 0; y < DragWarp.CrocoMask; y++)
            for (var x = 0; x < DragWarp.CrocoMask; x++)
            {
                var i = 3 * (y * DragWarp.CrocoMask + x);
                (head[i], head[i + 1], head[i + 2]) = (128, 128, (byte)Math.Round(x * 255.0 / (DragWarp.CrocoMask - 1)));
            }
        Assert.All(Warp(Gradient(), Rest() with { Look = new CrocoOffset(-3, 0) }, head), b => Assert.Equal(0, b));
        Assert.Contains(Warp(Gradient(), Rest() with { Look = new CrocoOffset(1, 0) }, head), b => b != 0);
    }

    [Fact] public void AUniformFollowMapTurnsHimWholeSoItCancels()
    {
        var head = Enumerable.Repeat((byte)170, DragWarp.CrocoMask * DragWarp.CrocoMask * 3).ToArray();
        var pose = Rest(0.4f, 0.3f) with { Look = new CrocoOffset(0.3f, -0.2f) };
        var turned = Warp(Gradient(), pose, head);
        var plain = Warp(Gradient(), Rest(0.4f, 0.3f));
        Assert.True(turned.Zip(plain).All(p => Math.Abs(p.First - p.Second) <= 1));
    }

    [Fact] public void MatchingPullsTheSkinAtMostPoint27TowardTheTargetMesh()
    {
        // Every pick names face 0 at its first corner, which sits at (2, 2): far beyond the limit, so with
        // full match every free vertex moves by +0.27 of the side in both directions, even with no pose.
        var picks = new byte[DragWarp.CrocoMask * DragWarp.CrocoMask * 4];
        ushort[] triangles = [0, 1, 2];
        short[] vertices = [32767, 32767, 0, 0, 0, 0];
        var pose = Rest(0.1f, 0.1f) with { Amount = 0, Match = 1 };
        var dest = Warp(Gradient(), pose, picks: picks, triangles: triangles, vertices: vertices);
        AssertTranslated(dest, 120, 120, 0.27 * Side, 0.27 * Side);
        var half = Warp(Gradient(), pose with { Match = 0.5f }, picks: picks, triangles: triangles, vertices: vertices);
        AssertTranslated(half, 120, 120, 0.135 * Side, 0.135 * Side);
        // Without the target mesh, or with no match, nothing is pulled.
        Assert.Equal(Warp(Gradient(), Rest(0.1f, 0.1f)), Warp(Gradient(), pose, picks: picks));
        Assert.Equal(Warp(Gradient(), Rest(0.1f, 0.1f)), Warp(Gradient(), pose with { Match = 0 }, picks: picks, triangles: triangles, vertices: vertices));
    }

    [Fact] public void BuffersOfTheWrongSizeAreRefused()
    {
        var src = Gradient();
        Assert.Throws<ArgumentException>(() => DragWarp.CrocoWarp(src, new byte[10], Side, NoMaterial, Rest(), default, default, default, default, default));
        Assert.Throws<ArgumentException>(() => DragWarp.CrocoWarp(src.AsSpan(4), new byte[Width * Width * 4], Side, NoMaterial, Rest(), default, default, default, default, default));
        Assert.Throws<ArgumentException>(() => DragWarp.CrocoWarp(src, new byte[Width * Width * 4], Side, new byte[16], Rest(), default, default, default, default, default));
        Assert.Throws<ArgumentException>(() => DragWarp.CrocoWarp(src, new byte[Width * Width * 4], Side, NoMaterial, Rest(), new byte[3], default, default, default, default));
        Assert.Throws<ArgumentException>(() => DragWarp.CrocoWarp(src, new byte[Width * Width * 4], Side, NoMaterial, Rest(), default, new byte[4], default, default, default));
        Assert.Equal(Width, DragWarp.PaddedSide(Side));
    }

    /// <summary>
    /// Around source pixel (<paramref name="x"/>, <paramref name="y"/>) the warp is a translation by (dx, dy)
    /// pixels: the destination pixel there names the source position (dx, dy) back, rounded (the fixed-point blend
    /// of a gradient rounds to the nearest level).
    /// </summary>
    private static void AssertTranslated(byte[] dest, int x, int y, double dx, double dy, double tolerance = 0.51)
    {
        for (var j = -2; j <= 2; j++)
            for (var i = -2; i <= 2; i++)
            {
                int px = Pad + x + (int)Math.Round(dx) + i, py = Pad + y + (int)Math.Round(dy) + j;
                var (r, g, a) = At(dest, px, py);
                Assert.Equal(255, a);
                Assert.InRange((double)r, px - Pad - dx - tolerance, px - Pad - dx + tolerance);
                Assert.InRange((double)g, py - Pad - dy - tolerance, py - Pad - dy + tolerance);
            }
    }
}
