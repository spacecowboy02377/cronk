using Cronk.Core.Art;

namespace Cronk.Core.Life;

/// <summary>
/// The berry he plays with in the four berry routines (Sources/IdleLife.swift:104-171), in y-up design
/// points. <see cref="Sample"/> says where it is at a frame; the drawing data the render pass needs
/// (Sources/IdleLife.swift:173-207, <c>drawHeldOrFlying</c>) comes from <see cref="ImpactStreaks"/>,
/// <see cref="PadClip"/> and <see cref="Pads"/>.
/// </summary>
/// <remarks>
/// Drawing, in order: the berry plate, translated to <see cref="Center"/> and scaled by
/// (<see cref="SquashX"/>, <see cref="SquashY"/>), at <see cref="Radius"/> and <see cref="Spin"/>; in that same
/// space the <see cref="ImpactStreaks"/>; then, if the frame has pads, his sprite again, clipped to
/// <see cref="PadClip"/> and to the <see cref="Pads"/> polygons (nonzero winding), so his curled pads hold the berry.
/// </remarks>
public readonly record struct IdleBerry(PointD Center, double Radius, double Spin, double SquashX = 1, double SquashY = 1, double Impact = 0)
{
    /// <summary>The plate's half-side, in radii (Sources/IdleLife.swift:179; PropArt.swift:93).</summary>
    public const double PlateScale = 1.31;

    /// <summary>The streaks' colour, at <see cref="Impact"/> alpha (Sources/IdleLife.swift:205).</summary>
    public const int StreakRgb = 0xa78853;

    private const double ArtWidth = 194;                     // Sources/IdleLife.swift:115, the picture's design width
    private const double BerryRadius = 6.2;                  // Sources/IdleLife.swift:115
    private const double StreakFrom = 0.16;                  // Sources/IdleLife.swift:199

    /// <summary>The berry at a rendered frame of a berry routine, or null when there is none to see.</summary>
    /// <param name="clip">The routine's name: Life_WallBall, Life_SkyToss, Life_Dribble or Life_NoseBalance.</param>
    /// <param name="frame">The rendered sample.</param>
    /// <param name="picture">Where his picture is drawn (y-up).</param>
    /// <param name="perch">His whole window, the wall the wall ball bounces off.</param>
    public static IdleBerry? Sample(string clip, ClipInfo info, int frame, RectD picture, RectD perch, bool mirrored)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (info.Routine is not { Sockets: { } sockets } routine || sockets.Count != info.Frames || frame < 0 || frame >= sockets.Count)
            return null;
        var paw = new Paw(routine, sockets, frame, picture, mirrored);
        var beat = routine.BeatAt(frame);
        var last = routine.BeatAt(info.Frames - 1) + 1;
        var show = Easing.Smooth((beat - 4) / 8) * (1 - Easing.Smooth((beat - last + 13) / 9));     // Sources/IdleLife.swift:124
        if (!(show > 0)) return null;
        var held = new IdleBerry(paw.Socket(), paw.R * show, 0);
        return clip switch
        {
            "Life_WallBall" => WallBall(paw, beat, perch) ?? held,
            "Life_SkyToss" => SkyToss(paw, beat, perch) ?? held,
            "Life_Dribble" => Dribble(paw, beat, picture) ?? held,
            "Life_NoseBalance" => NoseBalance(paw, beat) ?? held,
            _ => null,
        };
    }

    /// <summary>Two throws at the window's edge (Sources/IdleLife.swift:128-140).</summary>
    private static IdleBerry? WallBall(Paw paw, double beat, RectD perch)
    {
        IdleBerry? berry = null;
        foreach (var (release, catchFrame) in new[] { (32, 69), (96, 133) })                           // Sources/IdleLife.swift:129
        {
            if (!(release <= beat && beat <= catchFrame)) continue;
            double r = paw.R, sign = paw.Sign;
            PointD start = paw.Socket(release), end = paw.Socket(catchFrame);
            var wall = paw.Mirrored ? perch.MinX + r + 1 : perch.MaxX - r - 1;
            double outward = Math.Abs(wall - start.X), back = Math.Abs(wall - end.X), frames = catchFrame - release;
            var turn = Math.Max(1, Math.Min(frames - 1, Math.Round(frames * outward / Math.Max(1, outward + back), MidpointRounding.AwayFromZero))) / frames;
            var u = (beat - release) / (catchFrame - release);
            var p = Arc(start, end, u, 23 * paw.Scale);
            var x = u < turn ? start.X + (wall - start.X) * u / Math.Max(0.001, turn) : wall + (end.X - wall) * (u - turn) / Math.Max(0.001, 1 - turn);
            var hit = Math.Max(0, 1 - Math.Abs(u - turn) * (catchFrame - release) / 3);
            berry = new IdleBerry(new PointD(x + sign * 0.28 * r * hit, p.Y), r, sign * 7 * (u < turn ? u : 2 * turn - u) * (1 - hit),
                                  SquashX: 1 - 0.28 * hit, SquashY: 1 + 0.13 * hit, Impact: hit);
        }
        return berry;
    }

    /// <summary>Up and back down into his paws (Sources/IdleLife.swift:141-147).</summary>
    private static IdleBerry? SkyToss(Paw paw, double beat, RectD perch)
    {
        const int start = 40, end = 101;                                                                // Sources/IdleLife.swift:142
        if (!(start <= beat && beat <= end)) return null;
        PointD a = paw.Socket(start), b = paw.Socket(end);
        var u = (beat - start) / (end - start);
        var height = Math.Min(88 * paw.Scale, perch.MaxY - Math.Max(a.Y, b.Y) - 2 * paw.R);
        return new IdleBerry(Arc(a, b, u, height), paw.R, paw.Sign * 9 * u);
    }

    /// <summary>Three bounces off the floor (Sources/IdleLife.swift:148-157).</summary>
    private static IdleBerry? Dribble(Paw paw, double beat, RectD picture)
    {
        IdleBerry? berry = null;
        foreach (var start in new[] { 22, 58, 94 })                                                     // Sources/IdleLife.swift:149
        {
            if (!(start <= beat && beat <= start + 29)) continue;
            PointD a = paw.Socket(start), b = paw.Socket(start + 29);
            var u = (beat - start) / 29;
            var floor = picture.MinY + picture.Height * 0.085 + paw.R;
            var hit = 1 - Math.Abs(2 * u - 1);
            var fall = u <= 0.5;
            var y = fall ? a.Y + (floor - a.Y) * Math.Pow(2 * u, 2) : b.Y + (floor - b.Y) * Math.Pow(2 - 2 * u, 2);
            var tap = Math.Max(0, (hit - 0.79) / 0.21);
            berry = new IdleBerry(new PointD(a.X + (b.X - a.X) * u + paw.Sign * 14 * paw.Scale * hit, y), paw.R, paw.Sign * 4 * u,
                                  SquashX: 1 + 0.19 * tap, SquashY: 1 - 0.25 * tap);
        }
        return berry;
    }

    /// <summary>Onto his snout, balanced, and back down (Sources/IdleLife.swift:158-167).</summary>
    private static IdleBerry? NoseBalance(Paw paw, double beat)
    {
        if (17 <= beat && beat < 49)
        {
            var u = (beat - 17) / 32;
            return new IdleBerry(Arc(paw.Socket(17), paw.Socket(49, nose: true), u, 24 * paw.Scale), paw.R, u * 4);
        }
        if (49 <= beat && beat <= 106) return new IdleBerry(paw.Socket(nose: true), paw.R, 0.14 * Math.Sin(beat * 0.13));
        if (beat > 106 && beat <= 125)
        {
            var u = (beat - 106) / 19;
            return new IdleBerry(Arc(paw.Socket(106, nose: true), paw.Socket(125), u, 29 * paw.Scale), paw.R, u * 3);
        }
        return null;
    }

    private static PointD Arc(PointD a, PointD b, double u, double arch) =>
        new(a.X + (b.X - a.X) * u, a.Y + (b.Y - a.Y) * u + 4 * arch * u * (1 - u));

    /// <summary>His paw (and snout) sockets at a frame, in design points (Sources/IdleLife.swift:115-120).</summary>
    private readonly record struct Paw(RoutineInfo Routine, IReadOnlyList<double[]> Sockets, int Frame, RectD Picture, bool Mirrored)
    {
        public double Scale => Picture.Width / ArtWidth;
        public double R => BerryRadius * Scale;
        public double Sign => Mirrored ? -1 : 1;

        /// <summary>The socket at a source beat (or this frame), nudged so the berry sits in the paw or on the snout.</summary>
        public PointD Socket(int? cue = null, bool nose = false)
        {
            var uv = Sockets[cue is { } beat ? Routine.SampleAt(beat) : Frame];
            var k = nose ? 2 : 0;
            return new PointD(Picture.MinX + (Mirrored ? 1 - uv[k] : uv[k]) * Picture.Width + (nose ? 0 : Sign * 1.3 * Scale),
                              Picture.MinY + uv[k + 1] * Picture.Height + (nose ? R * 1.03 : R * 0.64));
        }
    }

    /// <summary>Two impact streaks are drawn on a hit harder than 0.16 (Sources/IdleLife.swift:199).</summary>
    public bool HasImpactStreaks => Impact > StreakFrom;

    /// <summary>
    /// Below and above the berry, in its own space (origin at <see cref="Center"/>, scaled by the squash):
    /// stroke at <see cref="StreakWidth"/>, round caps, <see cref="StreakRgb"/> at <see cref="Impact"/> alpha.
    /// Empty without a hard hit (Sources/IdleLife.swift:199-205).
    /// </summary>
    public IReadOnlyList<(PointD From, PointD To)> ImpactStreaks()
    {
        if (!HasImpactStreaks) return [];
        var radius = Radius;
        var impact = Impact;
        return [.. new[] { -1.0, 1.0 }.Select(side =>
            (new PointD(0, side * 1.48 * radius), new PointD(0, side * (1.5 + 0.72 * impact) * radius)))];
    }

    public double StreakWidth => Radius * 0.21;                                                         // Sources/IdleLife.swift:205

    /// <summary>The berry's squashed plate square: his pads are repainted only within it (Sources/IdleLife.swift:179-180).</summary>
    public RectD PadClip
    {
        get
        {
            double halfWidth = Radius * PlateScale * SquashX, halfHeight = Radius * PlateScale * SquashY;
            return new RectD(Center.X - halfWidth, Center.Y - halfHeight, 2 * halfWidth, 2 * halfHeight);
        }
    }

    /// <summary>
    /// His curled pads at a frame, as polygons in design points (y-up, mirrored with him): the sprite is
    /// repainted inside them over the berry. Empty when the frame has none (the berry is out of reach);
    /// polygons with fewer than three points or an odd coordinate are skipped (Sources/IdleLife.swift:176-189).
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<PointD>> Pads(RoutineInfo? routine, int frame, RectD picture, bool mirrored)
    {
        if (routine?.BerryRim is not { } rims || frame < 0 || frame >= rims.Count) return [];
        return [.. rims[frame].Where(polygon => polygon.Length >= 6 && polygon.Length % 2 == 0).Select(polygon =>
            (IReadOnlyList<PointD>)[.. Enumerable.Range(0, polygon.Length / 2).Select(i =>
                new PointD(picture.MinX + (mirrored ? 1 - polygon[2 * i] : polygon[2 * i]) * picture.Width,
                           picture.MinY + polygon[2 * i + 1] * picture.Height))])];
    }
}
