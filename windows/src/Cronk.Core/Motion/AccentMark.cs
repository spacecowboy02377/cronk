namespace Cronk.Core.Motion;

/// <summary>An sRGB colour, 0xRRGGBB, at an alpha: the Mac's <c>color(_:_:)</c> (Sources/Art.swift:170-173).</summary>
public readonly record struct Ink(int Rgb, double Alpha = 1);

/// <summary>A cubic Bézier segment.</summary>
public readonly record struct Cubic(PointD Start, PointD Control1, PointD Control2, PointD End);

/// <summary>Which cloud a <see cref="PuffMark"/> is: the march's steam or a stomp's or slam's dust.</summary>
public enum PuffKind { Steam, Dust }

/// <summary>The weight of a <see cref="GlyphMark"/>'s rounded system font.</summary>
public enum GlyphWeight { Bold, Heavy }

/// <summary>
/// One thing an accent draws, in the picture's y-up design space: what the Core Graphics calls of
/// Sources/DeskMotion.swift draw, with every position, size and alpha worked out. The App strokes and fills it.
/// </summary>
public abstract record AccentMark;

/// <summary>An eight-pointed star filled with <see cref="Ink"/>: the polygon <see cref="Points"/> (Sources/DeskMotion.swift:102-111).</summary>
public sealed record StarMark(PointD Center, double Radius, Ink Ink) : AccentMark
{
    public IReadOnlyList<PointD> Points => DeskAccents.Star(Center, Radius);
}

/// <summary>
/// The anime anger vein (Sources/DeskMotion.swift:114-125): the four <see cref="Strokes"/>, each stroked
/// <see cref="Width"/> wide in <see cref="Ink"/> with round caps.
/// </summary>
public sealed record VeinMark(PointD Center, double Radius, double Alpha) : AccentMark
{
    public IReadOnlyList<Cubic> Strokes => DeskAccents.AngerVein(Center, Radius);
    public double Width => Radius * 0.26;                                              // Sources/DeskMotion.swift:123
    public Ink Ink => new(0xe76165, Alpha);                                             // Sources/DeskMotion.swift:123
}

/// <summary>
/// A three-lobed puff of cloud (Sources/DeskMotion.swift:126-140, <c>puff</c>): stroke the <see cref="Ovals"/> as one path,
/// <see cref="RimWidth"/> wide in <see cref="Rim"/>, then fill the same path in <see cref="Fill"/> over it, so only
/// the outer outline shows.
/// </summary>
public sealed record PuffMark(PointD Center, double Radius, PuffKind Kind) : AccentMark
{
    public IReadOnlyList<RectD> Ovals => DeskAccents.Puff(Center, Radius, Kind);
    public int Rim => Kind == PuffKind.Steam ? 0x8d9ea3 : 0xa38a63;                     // Sources/DeskMotion.swift:189, 202, 228
    public int Fill => Kind == PuffKind.Steam ? 0xfbfaf6 : 0xeee4cb;
    public double RimWidth => Math.Max(1.2, Radius * (Kind == PuffKind.Steam ? 0.28 : 0.26));  // Sources/DeskMotion.swift:138
}

/// <summary>A straight stroke with round caps.</summary>
public sealed record LineMark(PointD From, PointD To, double Width, Ink Ink) : AccentMark;

/// <summary>A filled oval in <see cref="Rect"/>.</summary>
public sealed record OvalMark(RectD Rect, Ink Ink) : AccentMark;

/// <summary>A filled drop: the closed path along <see cref="Outline"/>'s segments.</summary>
public sealed record DropMark(IReadOnlyList<Cubic> Outline, Ink Ink) : AccentMark;

/// <summary>
/// Text in the rounded system font at <see cref="Size"/> points: AppKit's <c>NSString.draw(at:)</c> with the
/// text's layout box's lower-left corner at <see cref="Origin"/> (Sources/Art.swift:175-183).
/// </summary>
public sealed record GlyphMark(string Text, PointD Origin, double Size, GlyphWeight Weight, Ink Ink) : AccentMark;

/// <summary>
/// <see cref="Marks"/> drawn into one transparency layer that is composited at <see cref="Alpha"/>, so overlapping
/// puffs read as one cloud.
/// </summary>
public sealed record LayerMark(double Alpha, IReadOnlyList<AccentMark> Marks) : AccentMark;

/// <summary>
/// The note vanishing (Sources/DeskMotion.swift:247-260): draw it scaled by <see cref="Shrink"/> about
/// <see cref="Centre"/> while that is above 0, and the poof flipbook at the same age at <see cref="Centre"/>,
/// at <see cref="Scale"/>.
/// </summary>
public readonly record struct NotePoof(PointD Centre, double Shrink, double Scale);

/// <summary>
/// One open path of connected <see cref="Path"/> segments (each starts where the last ended), stroked
/// <see cref="Width"/> wide in <see cref="Ink"/> with round caps and joins: an <c>NSBezierPath</c> stroke of
/// Sources/IdleStage.swift (<c>stroke</c>), arcs included as cubics.
/// </summary>
public sealed record PathMark(IReadOnlyList<Cubic> Path, double Width, Ink Ink) : AccentMark;

/// <summary>
/// <see cref="Marks"/> drawn translated to <see cref="Origin"/> and rotated by <see cref="Angle"/> radians
/// (counterclockwise, y up), each at <see cref="Alpha"/> times its own alpha: IdleHandProps' <c>place</c>
/// (Sources/IdleHandProps.swift:5-10).
/// </summary>
public sealed record PlacedMark(PointD Origin, double Angle, double Alpha, IReadOnlyList<AccentMark> Marks) : AccentMark;

/// <summary>
/// His silhouette as a cast shadow (Life_ShadowBox, Sources/IdleStage.swift:23-35): the sprite's alpha, drawn
/// into the 194-point actor square (0, 0, 194, 194) under the affine transform
/// <c>x' = A·x + C·y + Tx, y' = B·x + D·y + Ty</c> (Core Graphics' <c>CGAffineTransform(a, b, c, d, tx, ty)</c>),
/// filled with <see cref="Ink"/>. The App clips to the transformed sprite alpha and fills the square.
/// </summary>
public sealed record SilhouetteMark(double A, double B, double C, double D, double Tx, double Ty, Ink Ink) : AccentMark;
