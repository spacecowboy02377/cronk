using System.Diagnostics;
using Cronk.Core.Art;
using Cronk.Core.Life;
using Cronk.Core.Motion;
using Cronk.Core.Sign;

namespace Cronk.Core.Pet;

/// <summary>How a <see cref="Companion"/> is made: its clocks and dice, which the checks replace.</summary>
public sealed record CompanionSetup
{
    /// <summary>Seconds on a monotonic clock (the Mac's <c>CACurrentMediaTime</c>); null for the Stopwatch.</summary>
    public Func<double>? Clock { get; init; }

    /// <summary>Seconds since 1970, to age a request's <c>at</c>; null for the wall clock.</summary>
    public Func<double>? UnixNow { get; init; }

    public Random? Random { get; init; }

    /// <summary>Where his routine deck survives restarts; null keeps it for this run.</summary>
    public IRepertoireMemory? Repertoire { get; init; }
}

/// <summary>
/// Cronk himself: what he plays, frame by frame, and what he does next (Sources/Companion.swift, <c>PetView</c>),
/// without the drawing. The App calls <see cref="Advance"/> once a display frame, feeds it session updates, the
/// mouse and the menu, and draws <see cref="Scene"/>. Positions on the desk are desk coordinates (see
/// <see cref="IPetWindow"/>); inside the window they are the 244 × 224 design points, y up.
/// </summary>
public sealed partial class Companion
{
    /// <summary>A press counts as a click (a pat) until it moves this far or is held this long; then he is picked up.</summary>
    public const double ClickSlop = 6, ClickHold = 0.35;     // Sources/Companion.swift:107

    private static readonly RectD Standing = new(72, 9, 99, 10);   // the ground shadow, Sources/Companion.swift:643

    private readonly IPetArt _art;
    private readonly Func<double> _now;
    private readonly Func<double> _unixNow;
    private readonly Random _random;
    private readonly IdleRepertoire _repertoire;
    private readonly IReadOnlyList<ActivityFamily> _activities;
    private double? _tickTime;
    private double _started;

    public Companion(IPetArt art, CompanionSetup? setup = null)
    {
        ArgumentNullException.ThrowIfNull(art);
        setup ??= new CompanionSetup();
        _art = art;
        _now = setup.Clock ?? (() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        _unixNow = setup.UnixNow ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0);
        _random = setup.Random ?? Random.Shared;
        _picker = new VariantPicker((ulong)_random.NextInt64(1, long.MaxValue));
        _repertoire = new IdleRepertoire(art.Clips, setup.Repertoire, _random);
        _activities = ActivityFamily.Families(art.Clips
            .Where(c => c.Value.Routine?.Family == "Activity")
            .ToDictionary(c => c.Key, c => c.Value.Routine!.Seated, StringComparer.Ordinal));
        var now = _now();
        _started = now;
        _lastActivity = now;
        Calm = new CalmLife(now, roll: Roll);
        RefreshFrame();
    }

    /// <summary>The clip playing and its frame.</summary>
    public string Clip { get; private set; } = "Desk_Idle";
    public int FrameNumber { get; private set; }

    /// <summary>He faces left (his art faces right), as he starts.</summary>
    public bool Mirrored { get; set; } = true;

    /// <summary>Crossing the screen to hide or come back: the desk drives him.</summary>
    public bool Travelling { get; set; }

    /// <summary>Hidden off screen.</summary>
    public bool Away { get; set; }

    /// <summary>His calm life: what he does when nothing else (an alert, a berry, a carry) wants him.</summary>
    public CalmLife Calm { get; }

    /// <summary>Seconds since the last keyboard or mouse input (asleep when you're away); checks replace it.</summary>
    public Func<double> InputIdle { get; set; } = () => 0;

    /// <summary>His window; null leaves him off the desk (the checks), where desk points equal design points.</summary>
    public IPetWindow? Window { get; set; }

    public IBerryDesk? BerryDesk { get; set; }

    /// <summary>Called first thing every display frame with the clock (the desk's crossings run off it).</summary>
    public Action<double>? OnTick { get; set; }

    /// <summary>A sideways swipe: −1 left, 1 right.</summary>
    public Action<double>? OnDismiss { get; set; }

    /// <summary>A new request came in.</summary>
    public Action? OnNewAlert { get; set; }

    /// <summary>He landed somewhere new.</summary>
    public Action? OnMoved { get; set; }

    /// <summary>Something he looks like changed; the App draws and clears it.</summary>
    public bool NeedsDisplay { get; set; }

    /// <summary>Whether the window should take the mouse now: the cursor is on his fur.</summary>
    public bool WantsMouse { get; private set; }

    /// <summary>The logical design rect the window shows: (0, 0, 244, 224), grown while carried so his swing fits.</summary>
    public RectD Bounds { get; private set; } = new(0, 0, DesignSpace.Design.Width, DesignSpace.Design.Height);

    private double Clock => _tickTime ?? _now();

    /// <summary>His clock now: the display frame's time inside <see cref="Advance"/>, else the real clock.</summary>
    public double Now => Clock;

    /// <summary>Window pixels per design point.</summary>
    private double Scale => Window is { } window ? window.Frame.Width / Bounds.Width : 1;

    private IReadOnlyDictionary<string, ClipInfo> Clips => _art.Clips;

    /// <summary>Where his picture is drawn: roaming routines walk it sideways, and a drop brings it home.</summary>
    public RectD Picture
    {
        get
        {
            var dx = Clips.GetValueOrDefault(Clip)?.Routine?.Offset(FrameNumber, DesignSpace.PetPicture.Width, Mirrored) ?? 0;
            var remaining = _dropping is { } drop ? 1 - Easing.Smooth(_dropAge / drop.Duration) : 1;
            return DesignSpace.PetPicture.OffsetBy(dx * remaining, 0);
        }
    }

    /// <summary>Steps him to <paramref name="timestamp"/>: one display frame.</summary>
    public void Advance(double timestamp)
    {
        _tickTime = timestamp;
        try { Tick(); }
        finally { _tickTime = null; }
    }

    /// <summary>Runs <paramref name="body"/> as if it happened at <paramref name="timestamp"/> (the checks' simulated time).</summary>
    public void At(double timestamp, Action body)
    {
        _tickTime = timestamp;
        try { body(); }
        finally { _tickTime = null; }
    }

    /// <summary>Plays frame <paramref name="frame"/> of <paramref name="name"/> facing left or right (the desk's crossings).</summary>
    public void Act(string name, int frame, bool facingLeft)
    {
        if (name == Clip && FrameNumber == frame && Mirrored == facingLeft) return;
        Clip = name; FrameNumber = frame; Mirrored = facingLeft; RefreshFrame();
    }

    /// <summary>Back from a crossing: he stands, and a waiting request gets its sign.</summary>
    public void Rest()
    {
        Travelling = false; Away = false; _lastActivity = Clock; Play("Standing_Idle");
        if (Waiting.Count > 0) ChooseNext();
    }

    /// <summary>Before he hides: the note, a carry, a berry and what he was doing go with him.</summary>
    public void QuietForTrip()
    {
        _ladder.EndRun(); _runMessage = null; _restPlacement = null;   // the note goes with him
        CancelCarry();
        _pendingRoutine = null;
        _attention = new DeskAttention();
        EndTreat(); _celebration = null; _activity = null;
    }

    private void Play(string name)
    {
        Clip = name;
        _started = Clock;
        FrameNumber = 0;
        RefreshFrame();
    }

    private void RefreshFrame() => NeedsDisplay = true;

    private double Roll(ClosedRange range) => range.LowerBound + _random.NextDouble() * (range.UpperBound - range.LowerBound);

    private void Tick()
    {
        OnTick?.Invoke(Clock);
        if (_calmPreviewEnds is { } ends && Clock >= ends) { _calmPreviewEnds = null; Calm.Retime(CalmTiming.Live, Clock); }
        if (Away || Travelling) return;
        if (Clock - _squishedAt < 0.5) NeedsDisplay = true;
        if (_hanging is not null) { Swing(); return; }
        if (_pickupFrame is not null)
        {
            if (Clock - _dragBegan >= ClickHold) Lift();
            return;
        }
        if (_dropping is not null && StepDrop()) return;
        if (_shot is not null) TreatFlight();
        if (_cutAt is { } cut) { NeedsDisplay = true; if (Clock - cut >= CutFade) _cutAt = null; }
        if (_previewAlert is not null && Clock > _previewEnds) { _previewAlert = null; _ladder.Timing = SignTiming.Live; }
        if (Clips.TryGetValue(Clip, out var info))
        {
            var index = Math.Max(0, (int)((Clock - _started) * info.Fps + 0.000001));
            if (index >= info.Frames) ChooseNext();
            else if (index != FrameNumber) { FrameNumber = index; RefreshFrame(); }
        }
        if (_pickupFrame is null && Window is { } window) FollowCursor(window);
    }

    /// <summary>The click-through test and noticing your cursor (Sources/Companion.swift:604-614).</summary>
    private void FollowCursor(IPetWindow window)
    {
        if (window.Cursor is not { } cursor) return;
        var p = FromDesk(cursor);
        var picture = Picture;
        WantsMouse = picture.Contains(p) && _art.Hits(Clip, FrameNumber)?.Hit(p, picture, Mirrored) == true;
        NoticePointer(WantsMouse, picture.InsetBy(-12, -12).Contains(p), Clock);
    }

    /// <summary>A design point on the desk (<c>window.convertPoint(toScreen:)</c>); itself off the desk.</summary>
    private PointD Global(PointD point) =>
        Window is { } window ? window.Frame.Origin + (point - Bounds.Origin) * Scale : point;

    /// <summary>The design point under a desk point.</summary>
    private PointD FromDesk(PointD point) =>
        Window is { } window ? (point - window.Frame.Origin) * (1 / Scale) + Bounds.Origin : point;
}
