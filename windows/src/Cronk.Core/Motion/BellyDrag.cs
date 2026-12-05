using static Cronk.Core.Easing;

namespace Cronk.Core.Motion;

/// <summary>How far into being held he is (Sources/BellyDrag.swift:175).</summary>
public enum LiftPhase { Startled, Yielding, Cradled }

/// <summary>A frame of a held take and where the pinch sits on it (Sources/BellyDrag.swift:176-189).</summary>
internal sealed class HeldDrawing
{
    private HeldDrawing(HeldTrack track, int frame, byte[] image, int side, byte[] weights, PointD pin, byte[]? head)
    {
        Track = track; Frame = frame; Image = image; Side = side; Weights = weights; Pin = pin; Head = head;
    }

    public HeldTrack Track { get; }
    public int Frame { get; }
    public byte[] Image { get; }
    public int Side { get; }
    public byte[] Weights { get; }
    public PointD Pin { get; }
    public byte[]? Head { get; }

    public static HeldDrawing? Create(CarryRig rig, HeldTrack track, int frame)
    {
        if (rig.Art.Frame(track.Name, frame) is not { } image || track.Materials.Frame(frame) is not { } weights) return null;
        return new HeldDrawing(track, frame, image, rig.Art.Clips[track.Name].Side, weights, rig.Contact.Location(track, frame),
                               track.Head?.Frame(frame, DragWarp.CrocoMask * DragWarp.CrocoMask * 3));
    }
}

/// <summary>What the drop hands the carry's render (Sources/BellyDrag.swift:321-325).</summary>
internal sealed record FallDrawing(HeldDrawing? Pose, byte[]? ReleasedPicks, byte[]? LandingPicks, double Progress, double Time);

/// <summary>
/// Carrying him by a pinch (Sources/BellyDrag.swift:191-319): he startles, sags from the pinch under his
/// weight, swings and looks with the drag, then yields and breathes in a held take registered to the pinch.
/// Immutable like the Swift value: <see cref="Step"/> returns the carry a moment later and leaves this one as
/// it was. Points are y-up; velocities are in design points a second.
/// </summary>
public sealed class BellyDrag
{
    private PointD _lastPoint;
    private double _lastTime;
    private readonly double _began;
    private PointD _cruising, _lag, _lagVelocity, _tail, _tailSpeed;
    private double _omega, _loadSpeed;
    private HeldDrawing? _held;

    /// <summary>Lifts him at <paramref name="point"/> (any y-up space) at <paramref name="time"/> seconds.</summary>
    public BellyDrag(CarrySurface surface, PointD point, double time)
    {
        Surface = surface; _lastPoint = point; _lastTime = time; _began = time;
    }

    public CarrySurface Surface { get; }
    /// <summary>The drag's velocity in design points a second, smoothed.</summary>
    public PointD Velocity { get; private set; }
    /// <summary>Where he looks, in picture fractions: toward where he's being taken.</summary>
    public PointD Look { get; private set; }
    /// <summary>How far he has sagged under his weight, in picture fractions.</summary>
    public double Load { get; private set; }
    /// <summary>His swing about the pinch in radians, counterclockwise.</summary>
    public double Angle { get; private set; }
    public double Age => Math.Max(0, _lastTime - _began);
    public LiftPhase Phase => Age < 0.32 ? LiftPhase.Startled : Age < 1.18 ? LiftPhase.Yielding : LiftPhase.Cradled;  // Sources/BellyDrag.swift:204
    /// <summary>The pinch on the held take's frame, once he's in it.</summary>
    public PointD? MaterialPin => _held?.Pin;
    /// <summary>The held take he's in, if any.</summary>
    public string? HeldClip => _held?.Track.Name;

    /// <summary>The held frame's pick map, which the drop matches its release take to.</summary>
    internal byte[]? ReleasePixels => _held?.Track.Picks?.Frame(_held.Frame);

    /// <summary>
    /// The carry once the pinch has moved to <paramref name="point"/> at <paramref name="time"/>;
    /// <paramref name="scale"/> converts the point's units to design points. This carry itself if time
    /// hasn't moved on (Sources/BellyDrag.swift:211-247).
    /// </summary>
    public BellyDrag Step(PointD point, double time, double scale, bool mirrored)
    {
        if (!(time > _lastTime)) return this;
        var next = (BellyDrag)MemberwiseClone();
        next.Advance(point, time, scale, mirrored);
        return next;
    }

    private void Advance(PointD point, double time, double scale, bool mirrored)
    {
        double elapsed = time - _lastTime, dt = Math.Min(0.08, elapsed), follow = 1 - Math.Exp(-24 * dt);      // Sources/BellyDrag.swift:213
        double vx = (point.X - _lastPoint.X) / elapsed / scale, vy = (point.Y - _lastPoint.Y) / elapsed / scale;
        var velocity = Velocity;
        velocity = new PointD(velocity.X + (Math.Max(-1800, Math.Min(1800, vx)) - velocity.X) * follow,          // Sources/BellyDrag.swift:215
                              velocity.Y + (Math.Max(-1800, Math.Min(1800, vy)) - velocity.Y) * follow);
        Velocity = velocity;
        var slow = 1 - Math.Exp(-4.6 * dt);                                                                    // Sources/BellyDrag.swift:217
        _cruising = new PointD(_cruising.X + (velocity.X - _cruising.X) * slow, _cruising.Y + (velocity.Y - _cruising.Y) * slow);
        var drive = new PointD(velocity.X - _cruising.X, velocity.Y - _cruising.Y);
        var glance = 1 - Math.Exp(-10 * dt);                                                                   // Sources/BellyDrag.swift:220
        Look = new PointD(Look.X + (0.57 * Math.Tanh((velocity.X + 0.42 * drive.X) / 300) - Look.X) * glance,   // Sources/BellyDrag.swift:221
                          Look.Y + (0.48 * Math.Tanh((velocity.Y + 0.42 * drive.Y) / 265) - Look.Y) * glance);  // Sources/BellyDrag.swift:222
        _lastPoint = point; _lastTime = time;
        double rx = (Surface.Mass.X - Surface.Pin.X) * (mirrored ? -1 : 1), ry = Surface.Pin.Y - Surface.Mass.Y;
        var rest = Math.Max(-2.48, Math.Min(2.48, Math.Atan2(-rx, -ry))) * Smooth((double.Hypot(rx, ry) - 0.025) / 0.27);  // Sources/BellyDrag.swift:225
        var target = rest * Smooth(Age / 0.40)                                                                 // Sources/BellyDrag.swift:226
                     + 0.94 * Math.Tanh(-drive.X / 275 - velocity.X / 860 + (drive.Y / 260 + velocity.Y / 840) * rx);
        var droop = (0.055 + 0.039 * Smooth((Age - 0.11) / 0.56)) * Smooth(Age / 0.15);                       // Sources/BellyDrag.swift:227
        var inertia = new PointD(-0.100 * Math.Tanh((drive.X + velocity.X * 0.55) / 360),                       // Sources/BellyDrag.swift:228
                                 -0.091 * Math.Tanh((drive.Y + velocity.Y * 0.55) / 340));                      // Sources/BellyDrag.swift:229
        Integrate(dt, target, droop, inertia);
        if (Surface.Rig is not { } rig) return;
        // Register the skin before he opens his mouth or sweeps a limb out of the source pose.
        var sample = Math.Max(0, (int)((Age - 0.13) * 60));                                                    // Sources/BellyDrag.swift:243
        var track = sample < rig.Entry.Count ? rig.Entry : rig.Loop;
        var index = sample < rig.Entry.Count ? sample : rig.LoopFrom + (sample - rig.Entry.Count) % (rig.Loop.Count - rig.LoopFrom);
        if (_held?.Track.Name == track.Name && _held?.Frame == index) return;
        if (HeldDrawing.Create(rig, track, index) is { } held) _held = held;
    }

    // Semi-implicit Euler at 120 Hz or finer: the swing, the sag, the body's lag and the tail's (Sources/BellyDrag.swift:230-240).
    private void Integrate(double dt, double target, double droop, PointD inertia)
    {
        int steps = Math.Max(1, (int)Math.Ceiling(dt * 120));
        var h = dt / steps;
        double angle = Angle, load = Load;
        for (var i = 0; i < steps; i++)
        {
            _omega += ((target - angle) * 105 - _omega * 11.5) * h; angle += _omega * h;                        // Sources/BellyDrag.swift:232
            _loadSpeed += ((droop - load) * 145 - _loadSpeed * 18) * h; load += _loadSpeed * h;                  // Sources/BellyDrag.swift:233
            _lagVelocity = new PointD(_lagVelocity.X + ((inertia.X - _lag.X) * 116 - 15 * _lagVelocity.X) * h,   // Sources/BellyDrag.swift:234
                                      _lagVelocity.Y + ((inertia.Y - _lag.Y) * 116 - 15 * _lagVelocity.Y) * h);  // Sources/BellyDrag.swift:235
            _lag = new PointD(_lag.X + _lagVelocity.X * h, _lag.Y + _lagVelocity.Y * h);
            _tailSpeed = new PointD(_tailSpeed.X + ((inertia.X - _tail.X) * 62 - _tailSpeed.X * 8) * h,          // Sources/BellyDrag.swift:237
                                    _tailSpeed.Y + ((inertia.Y - _tail.Y) * 62 - _tailSpeed.Y * 8) * h);         // Sources/BellyDrag.swift:238
            _tail = new PointD(_tail.X + _tailSpeed.X * h, _tail.Y + _tailSpeed.Y * h);
        }
        Angle = angle; Load = load;
    }

    /// <summary>
    /// How to draw him in <paramref name="rect"/> (the picture's rect, y up), flipped when
    /// <paramref name="mirrored"/>: Sources/BellyDrag.swift:251 <c>draw(in:mirrored:)</c>.
    /// </summary>
    public CarryPicture Picture(RectD rect, bool mirrored) => Render(rect, mirrored, null);

    /// <summary>Sources/BellyDrag.swift:253-318 without Core Graphics: the transform and layers to draw.</summary>
    internal CarryPicture Render(RectD rect, bool mirrored, FallDrawing? fall)
    {
        var pivot = Surface.Grip(rect, mirrored);
        double side = mirrored ? -1 : 1;
        var progress = fall?.Progress ?? 0;
        double righting = Smooth(progress), strength = 1 - Smooth(progress / 0.87);                            // Sources/BellyDrag.swift:257
        var rotation = (Angle + Math.Max(-0.42, Math.Min(0.42, _omega * (fall?.Time ?? 0)))) * (1 - righting); // Sources/BellyDrag.swift:258
        var shift = fall?.Pose is { } dest
            ? new PointD((dest.Pin.X - Surface.Pin.X) * side * rect.Width * righting, (Surface.Pin.Y - dest.Pin.Y) * rect.Height * righting)
            : new PointD(0, 0);
        CrocoOffset ToTexture(PointD world) =>
            new((float)((Math.Cos(rotation) * world.X + Math.Sin(rotation) * world.Y) * side),
                (float)(Math.Sin(rotation) * world.X - Math.Cos(rotation) * world.Y));
        var pickup = _held is null ? 0 : Smooth(Age / 0.15);                                                   // Sources/BellyDrag.swift:269
        var picked = Smooth((pickup - 0.35) / 0.65);                                                           // Sources/BellyDrag.swift:270
        var change = Smooth(progress / 0.23);                                                                  // Sources/BellyDrag.swift:271
        var landingMix = fall?.Pose is null ? 0 : Smooth((progress - 0.025) / 0.18);                           // Sources/BellyDrag.swift:272
        var breath = (float)(0.016 * (1 - Math.Cos(Age * 2.1)));                                               // Sources/BellyDrag.swift:279
        var layers = new List<CarryLayer>(3);
        void Layer(byte[] image, int imageSide, byte[] weights, PointD pin, byte[]? head, byte[]? picks, HeldDrawing? target, double match, double opacity)
        {
            if (!(opacity > 0.001)) return;                                                                    // Sources/BellyDrag.swift:275
            var pad = (double)DragWarp.CrocoPad / imageSide;
            var pose = new CrocoDeform(new CrocoOffset((float)pin.X, (float)pin.Y), ToTexture(new PointD(0, -Load)), ToTexture(_lag),
                                       ToTexture(_tail), ToTexture(Look), breath, (float)strength, (float)match);
            var aligned = rect.OffsetBy((Surface.Pin.X - pin.X) * rect.Width * side, (pin.Y - Surface.Pin.Y) * rect.Height);
            var matched = match > 0 && picks is not null && target is not null && Surface.Rig is not null;
            layers.Add(new CarryLayer(aligned.InsetBy(-pad * rect.Width, -pad * rect.Height), opacity, image, imageSide, weights, pose,
                                      head, matched ? picks : null, matched ? Surface.Rig!.Triangles : null, matched ? target : null));
        }
        // Both textures move toward the same projected skin before changing coverage.
        var blending = (picked > 0 && picked < 1) || (landingMix > 0 && landingMix < 1);
        var landing = fall?.Pose;
        Layer(Surface.Image, Surface.Side, Surface.Weights, Surface.Pin, null, Surface.Rig?.Picks, landing ?? _held,
              landing is null ? pickup : change, (1 - picked) * (1 - landingMix));
        if (_held is { } held)
            Layer(held.Image, held.Side, held.Weights, held.Pin, held.Head, fall?.ReleasedPicks, landing, change, picked * (1 - landingMix));
        if (landing is not null && landingMix > 0)
            Layer(landing.Image, landing.Side, landing.Weights, landing.Pin, landing.Head, fall?.LandingPicks, _held, 1 - change, landingMix);
        return new CarryPicture(pivot, rotation, shift, blending, mirrored, layers);
    }
}
