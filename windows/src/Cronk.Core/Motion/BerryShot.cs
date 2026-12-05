namespace Cronk.Core.Motion;

/// <summary>
/// A berry you give him (Sources/DeskMotion.swift:22-50): its arc is solved so it reaches his lips on the bite frame
/// of his catch. Points are wherever the caller keeps them (the desk: physical pixels, y up); <see cref="Scale"/> is
/// those units per design point.
/// </summary>
public sealed record BerryShot(PointD Origin, PointD Target, string Clip, bool Mirrored, double Scale, double BiteTime)
{
    /// <summary>The shortest toss, in design points: a cursor closer than this to his lips is pushed out.</summary>
    public const double MinimumToss = 120;                                         // Sources/DeskMotion.swift:29

    /// <summary>The lob: how far the arc rises above the straight line (mid-flight, lob · scale · T² / 4).</summary>
    public const double Lob = 260;                                                 // Sources/DeskMotion.swift:31

    /// <summary>
    /// The forward cone a berry starts in, in degrees from his lips (0 is straight in front, up is positive): from a
    /// little below his lips, never from under his feet, to well above his head.
    /// </summary>
    public const double LowestAngle = -20, HighestAngle = 60;                      // Sources/DeskMotion.swift:34

    /// <summary>The berry's radius in design points, as it flies (Sources/Companion.swift:351).</summary>
    public const double Radius = 8.5;

    /// <summary>
    /// Where a berry from <paramref name="cursor"/> starts: in front of his face, inside the forward cone, and never
    /// closer to his lips than the minimum toss. A cursor already there is where it starts; a cursor on his cheek or
    /// his belly still gives a full toss that reads as a toss (Sources/DeskMotion.swift:38-43).
    /// </summary>
    public static PointD Start(PointD cursor, PointD target, double scale, bool facingLeft)
    {
        double ahead = Math.Abs(cursor.X - target.X), dy = cursor.Y - target.Y, d = double.Hypot(ahead, dy);
        var angle = d < 1 ? 0 : Math.Min(HighestAngle * Math.PI / 180, Math.Max(LowestAngle * Math.PI / 180, Math.Atan2(dy, ahead)));
        var reach = Math.Max(d, MinimumToss * scale);
        return new PointD(target.X + (facingLeft ? -1 : 1) * reach * Math.Cos(angle), target.Y + reach * Math.Sin(angle));
    }

    /// <summary>Where the berry is <paramref name="time"/> seconds after it pops in: exactly <see cref="Target"/> at <see cref="BiteTime"/>.</summary>
    public PointD Point(double time)
    {
        var t = time / BiteTime;
        return new PointD(Origin.X + (Target.X - Origin.X) * t,
                          Origin.Y + (Target.Y - Origin.Y) * t + Lob * Scale * time * (BiteTime - time)); // Sources/DeskMotion.swift:46-49
    }
}
