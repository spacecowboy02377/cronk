namespace Cronk.Core.Motion;

/// <summary>
/// How to draw the carry, standing in for BellyDrag.render's Core Graphics calls (Sources/BellyDrag.swift:253-318).
/// Everything is in the y-up space of the rect the carry was asked for. Draw each layer of <see cref="Layers"/>
/// in order, bottom to top, under <see cref="Transform"/> (a translation by <see cref="Shift"/>, then a
/// counterclockwise rotation by <see cref="Rotation"/> about <see cref="Pivot"/>); while <see cref="Blending"/>,
/// draw them into one transparency layer with plus-lighter blending and composite that normally.
/// </summary>
public sealed record CarryPicture(PointD Pivot, double Rotation, PointD Shift, bool Blending, bool Mirrored, IReadOnlyList<CarryLayer> Layers)
{
    /// <summary>Where a point of the layers' space is drawn.</summary>
    public PointD Transform(PointD point)
    {
        double c = Math.Cos(Rotation), s = Math.Sin(Rotation), x = point.X - Pivot.X, y = point.Y - Pivot.Y;
        return new PointD(Shift.X + Pivot.X + c * x - s * y, Shift.Y + Pivot.Y + s * x + c * y);
    }

    /// <summary>The point of the layers' space drawn at <paramref name="drawn"/>.</summary>
    public PointD Inverse(PointD drawn)
    {
        double c = Math.Cos(Rotation), s = Math.Sin(Rotation);
        double x = drawn.X - Shift.X - Pivot.X, y = drawn.Y - Shift.Y - Pivot.Y;
        return new PointD(Pivot.X + c * x + s * y, Pivot.Y - s * x + c * y);
    }
}

/// <summary>
/// One warped texture of the carry (Sources/BellyDrag.swift:273-302): <see cref="Warp()"/> gives a
/// <see cref="Width"/> × <see cref="Width"/> premultiplied RGBA image (row 0 at the top), drawn upright into
/// <see cref="Rect"/> at <see cref="Opacity"/>, flipped about the rect's middle when the picture is mirrored.
/// </summary>
public sealed class CarryLayer
{
    private readonly byte[] _image, _weights;
    private readonly byte[]? _head, _picks, _triangles;
    private readonly HeldDrawing? _target;

    internal CarryLayer(RectD rect, double opacity, byte[] image, int side, byte[] weights, CrocoDeform pose,
                        byte[]? head, byte[]? picks, byte[]? triangles, HeldDrawing? target)
    {
        Rect = rect; Opacity = opacity; _image = image; Side = side; _weights = weights; Pose = pose;
        _head = head; _picks = picks; _triangles = triangles; _target = target;
    }

    /// <summary>Where the warped image goes, padding included (y up).</summary>
    public RectD Rect { get; }
    public double Opacity { get; }
    /// <summary>The source frame's side in pixels.</summary>
    public int Side { get; }
    /// <summary>The warped image's side in pixels: the frame plus the warp's padding.</summary>
    public int Width => DragWarp.PaddedSide(Side);
    /// <summary>The pose the frame is warped into.</summary>
    public CrocoDeform Pose { get; }

    /// <summary>Warps the frame into <paramref name="dest"/>, Width² × 4 bytes, which it clears first.</summary>
    public void Warp(Span<byte> dest)
    {
        if (dest.Length < Width * Width * 4) throw new ArgumentException($"The output must be {Width}² × 4 bytes", nameof(dest));
        dest[..(Width * Width * 4)].Clear();
        if (_picks is not null && _triangles is not null && _target is { } target)
        {
            var vertices = target.Track.FrameVertices(target.Frame);
            DragWarp.CrocoWarp(_image, dest, Side, _weights, Pose, _head, _picks, DragWarp.View<ushort>(_triangles),
                               HeldTrack.Shorts(vertices), new CrocoOffset((float)target.Pin.X, (float)target.Pin.Y));
        }
        else DragWarp.CrocoWarp(_image, dest, Side, _weights, Pose, _head, [], [], [], new CrocoOffset(0, 0));
    }

    /// <summary>The warped frame, Width² × 4 bytes.</summary>
    public byte[] Warp()
    {
        var dest = new byte[Width * Width * 4];
        Warp(dest);
        return dest;
    }
}
