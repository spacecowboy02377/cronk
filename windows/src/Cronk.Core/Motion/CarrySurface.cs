namespace Cronk.Core.Motion;

/// <summary>
/// The frame he was picked up in, where he was pinched, and how he hangs (Sources/BellyDrag.swift:139-173).
/// </summary>
public sealed class CarrySurface
{
    private const int Stride = 4;                                                       // Sources/BellyDrag.swift:153-154
    private const double Slack = 0.30;                                                  // Sources/BellyDrag.swift:168

    private CarrySurface(byte[] image, int side, byte[] weights, PointD pin, PointD mass, double radius, CarryRig? rig)
    {
        Image = image; Side = side; Weights = weights; Pin = pin; Mass = mass; Radius = radius; Rig = rig;
    }

    /// <summary>The frame's premultiplied RGBA, Side × Side × 4 bytes.</summary>
    internal byte[] Image { get; }
    /// <summary>The frame's side in pixels.</summary>
    public int Side { get; }
    /// <summary>The frame's material map (.grip).</summary>
    internal byte[] Weights { get; }
    /// <summary>The pinch in texture coordinates (0..1), measured from the upper left.</summary>
    public PointD Pin { get; }
    /// <summary>His centre of mass in texture coordinates, measured from the upper left.</summary>
    public PointD Mass { get; }
    /// <summary>How far from the pinch he can reach as he swings, in picture widths (the window's padding).</summary>
    public double Radius { get; }
    internal CarryRig? Rig { get; }

    /// <summary>
    /// The surface for frame <paramref name="index"/> of <paramref name="clip"/>, whose premultiplied RGBA is
    /// <paramref name="image"/>, pinched at <paramref name="pin"/>; null if the pin is off the frame, the clip or
    /// its material map is missing, the image is the wrong size or he isn't in it.
    /// </summary>
    public static CarrySurface? Create(CarryArt art, string clip, int index, byte[] image, PointD pin)
    {
        if (!(pin.X >= 0 && pin.Y >= 0 && pin.X < 1 && pin.Y < 1)) return null;
        if (!art.Clips.TryGetValue(clip, out var info)) return null;
        if (GripAtlas.Create(art.GripFile(clip + ".grip"), info.Frames)?.Frame(index) is not { } material) return null;
        var side = info.Side;
        if (side <= 0 || image.Length != side * side * 4) return null;
        double mx = 0, my = 0, total = 0, far = 0;
        for (var y = 0; y < side; y += Stride)
            for (var x = 0; x < side; x += Stride)
            {
                var w = image[y * side * 4 + 4 * x + 3] / 255.0;
                mx += x * w; my += y * w; total += w;
                if (w > 0)
                {
                    double dx = (double)x / side - pin.X, dy = (double)y / side - pin.Y;
                    far = Math.Max(far, dx * dx + dy * dy);
                }
            }
        if (!(total > 0)) return null;
        var rig = CarryRig.Create(art, clip, index, pin);
        // Allow for the sampled mesh boundary, full weight drop and inertial overshoot.
        var radius = Math.Max(Math.Sqrt(far), rig?.SwingRadius() ?? 0) + Slack;
        return new CarrySurface((byte[])image.Clone(), side, material, pin,
                                new PointD(mx / total / side, my / total / side), radius, rig);
    }

    /// <summary>The pinch in <paramref name="rect"/> (y up), the picture drawn flipped when <paramref name="mirrored"/>.</summary>
    public PointD Grip(RectD rect, bool mirrored) =>
        new(rect.MinX + (mirrored ? 1 - Pin.X : Pin.X) * rect.Width, rect.MaxY - Pin.Y * rect.Height);
}
