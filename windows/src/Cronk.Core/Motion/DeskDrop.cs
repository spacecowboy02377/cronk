using static Cronk.Core.Easing;

namespace Cronk.Core.Motion;

/// <summary>
/// Letting go of him over the desk (Sources/BellyDrag.swift:327-377): he is thrown on with the drag's speed,
/// falls (or is lobbed up) onto his perch, rights himself through a release take and lands in Desk_Recover's
/// contact frame, where that clip then plays on. Positions are in whatever y-up space from and home are in.
/// </summary>
public sealed class DeskDrop
{
    /// <summary>The clip he lands into (Sources/BellyDrag.swift:328).</summary>
    public const string Clip = "Desk_Recover";
    /// <summary>The frame of <see cref="Clip"/> at touchdown (Sources/BellyDrag.swift:329).</summary>
    public const int ContactFrame = 16;
    private const double ReachStart = 0.69;                                             // Sources/BellyDrag.swift:365
    private static readonly Dictionary<string, string> Support = new()                  // Sources/BellyDrag.swift:348
    {
        ["Held_Paw_L"] = "Release_Left", ["Held_Paw_R"] = "Release_Right", ["Held_Tail"] = "Release_Tail",
    };

    private readonly PointD _releaseSpeed;
    private readonly double _rise;
    private readonly HeldTrack? _track, _releaseTrack;
    private readonly byte[]? _picks;

    /// <param name="carry">The carry at the moment he's let go.</param>
    /// <param name="from">Where the drop starts.</param>
    /// <param name="home">His perch, where it ends.</param>
    /// <param name="scale">Points of from and home per design point.</param>
    public DeskDrop(BellyDrag carry, PointD from, PointD home, double scale)
    {
        Carry = carry; From = from; Home = home;
        double dx = (home.X - from.X) / scale, dy = (home.Y - from.Y) / scale;
        Duration = Math.Min(0.98, Math.Max(0.34, Math.Sqrt((Math.Abs(dy) + 35) / 900) + Math.Min(0.24, Math.Abs(dx) / 1500)));  // Sources/BellyDrag.swift:342
        _releaseSpeed = new PointD(scale * Math.Max(-550, Math.Min(550, carry.Velocity.X)),                     // Sources/BellyDrag.swift:343
                                   scale * Math.Max(-350, Math.Min(550, carry.Velocity.Y)));                    // Sources/BellyDrag.swift:344
        _rise = scale * (dy > 0 ? Math.Min(55, 12 + 0.16 * dy) : Math.Min(22, 7 + Math.Abs(dx) * 0.04));        // Sources/BellyDrag.swift:345
        if (carry.Surface.Rig is { } rig)
        {
            var take = carry.Age < 0.58 ? "Release_Quick" : Support.GetValueOrDefault(rig.Entry.Name, "Release_Body");  // Sources/BellyDrag.swift:349
            _releaseTrack = HeldTrack.Load(take, rig.Art);
            _track = HeldTrack.Load(Clip, rig.Art);
        }
        _picks = carry.ReleasePixels;
    }

    public PointD From { get; }
    public PointD Home { get; }
    /// <summary>Seconds from letting go to touchdown.</summary>
    public double Duration { get; }
    /// <summary>The carry he was let go from.</summary>
    public BellyDrag Carry { get; }

    /// <summary>Where he is <paramref name="time"/> seconds after letting go (Sources/BellyDrag.swift:355-362).</summary>
    public PointD Position(double time)
    {
        double u = Unit(time / Duration), remaining = 1 - u;
        var x = From.X + (Home.X - From.X) * Smooth(u) + _releaseSpeed.X * Duration * u * remaining * remaining;
        // From below the perch, arc up and come down onto it. From above, accelerate into contact.
        var vertical = Home.Y > From.Y ? Smooth(u) : u * u;
        var y = From.Y + (Home.Y - From.Y) * vertical + _rise * 4 * u * remaining + _releaseSpeed.Y * Duration * u * remaining * remaining;
        return new PointD(x, y);
    }

    /// <summary>
    /// How to draw him <paramref name="time"/> seconds after letting go, in <paramref name="rect"/> (y up), flipped
    /// when <paramref name="mirrored"/> (Sources/BellyDrag.swift:363-376).
    /// </summary>
    public CarryPicture Picture(RectD rect, bool mirrored, double time)
    {
        if (time <= 0) return Carry.Picture(rect, mirrored);
        var p = Unit(time / Duration);
        HeldTrack? drawing;
        int frame;
        if (_releaseTrack is not null && p < ReachStart)
        {
            drawing = _releaseTrack; frame = (int)((p / ReachStart) * _releaseTrack.Count);
        }
        else
        {
            drawing = _track;
            frame = _releaseTrack is null ? (int)(p * ContactFrame) : 10 + (int)(Unit((p - ReachStart) / (1 - ReachStart)) * (ContactFrame - 10));  // Sources/BellyDrag.swift:371
        }
        var pose = Carry.Surface.Rig is { } rig && drawing is not null ? HeldDrawing.Create(rig, drawing, frame) : null;
        var sample = new FallDrawing(pose, _picks, p < 0.23 ? drawing?.Picks?.Frame(frame) : null, p, Math.Max(0, time));  // Sources/BellyDrag.swift:374
        return Carry.Render(rect, mirrored, sample);
    }
}
