using Cronk.Core.Motion;

namespace Cronk.Core.Pet;

/// <summary>The desk under his window, for his trips off screen. Rects and points are desk coordinates (y up).</summary>
public interface IHidingHost
{
    /// <summary>His window's frame.</summary>
    RectD Frame { get; }

    void SetOrigin(PointD origin);

    /// <summary>Shows his window, or takes it off the desk while he is away.</summary>
    void Show(bool visible);

    /// <summary>The whole screen (not its work area) holding <paramref name="point"/>, or the nearest one.</summary>
    RectD ScreenAt(PointD point);

    /// <summary>Where a window at <paramref name="frame"/> must go so enough of him stays on a screen.</summary>
    PointD VisibleOrigin(RectD frame);

    /// <summary>Window pixels per design point: how fast he runs.</summary>
    double Scale { get; }
}

/// <summary>
/// Going home, and coming back (Sources/Desktop.swift:73-147 and 285-305): a swipe or "Let Cronk go home" sends him
/// off the nearer edge; a new request, "Call Cronk back", opening Cronk.exe again or the preview brings him dashing
/// back to where he stood.
/// </summary>
public sealed class Hiding
{
    private readonly Companion _pet;
    private readonly IHidingHost _host;
    private double _edgeSign = 1;
    private double _tripStart;

    public Hiding(Companion pet, IHidingHost host)
    {
        ArgumentNullException.ThrowIfNull(pet);
        ArgumentNullException.ThrowIfNull(host);
        _pet = pet;
        _host = host;
        pet.OnTick = Travel;
        pet.OnDismiss = Dismiss;
        pet.OnNewAlert = () =>
        {
            if (!Snoozing) return;
            PreviewReturn = false;
            ComeBack();
        };
    }

    /// <summary>Home, or on his way out: an alert brings him back.</summary>
    public bool Snoozing { get; private set; }

    /// <summary>The trip under way, if any.</summary>
    public Crossing? Crossing { get; private set; }

    /// <summary>Where he stood before he left, and comes back to.</summary>
    public PointD Home { get; set; }

    /// <summary>He comes straight back once he's out of sight: the rehearsal, or a call made on his way out.</summary>
    public bool PreviewReturn { get; private set; }

    /// <summary>Sends him off the screen's left (−1) or right (1) edge.</summary>
    public void Dismiss(double direction)
    {
        if (Crossing is not null || Snoozing) return;
        _pet.CancelCarry();   // a drop still falling lands first, so home is where he lands
        Home = _host.Frame.Origin;
        _edgeSign = direction;
        var path = Trip(entering: false);
        _pet.QuietForTrip();
        _pet.Travelling = true;
        Snoozing = true;
        Crossing = path;
        _tripStart = _pet.Now;
    }

    /// <summary>Brings him back from the edge he left by.</summary>
    public void ComeBack()
    {
        if (!Snoozing) return;
        var path = Trip(entering: true);
        Snoozing = false;
        _pet.Away = false;
        _pet.Travelling = true;
        Crossing = path;
        _tripStart = _pet.Now;
        var (point, clip, frame) = path.Sample(0);
        _host.SetOrigin(point);
        _pet.Act(clip, frame, facingLeft: _edgeSign > 0);
        _host.Show(true);
    }

    /// <summary>
    /// "Let Cronk go home": he waves and leaves by the nearest screen edge, as a swipe sends him. He comes back for the
    /// next request, when you call him, or when you open Cronk.exe again.
    /// </summary>
    public void GoHome()
    {
        var frame = _host.Frame;
        Dismiss(frame.MidX > _host.ScreenAt(frame.Center).MidX ? 1 : -1);
    }

    /// <summary>
    /// "Call Cronk back", or Cronk.exe opened again: home, he sprints back to his spot; still walking off, he comes
    /// back the moment he is out of sight. Out on his spot, nothing changes.
    /// </summary>
    public void CallBack()
    {
        if (!Snoozing) return;
        if (Crossing is null) ComeBack();
        else PreviewReturn = true;
    }

    /// <summary>"Preview the alert comeback": out on his spot, he leaves and comes straight back. Away or on a trip, nothing.</summary>
    public void Rehearse()
    {
        if (Crossing is not null || Snoozing) return;
        PreviewReturn = true;
        GoHome();
        if (Crossing is null) PreviewReturn = false;   // no trip started
    }

    /// <summary>
    /// Screens came or went: a trip ends where it stands, and his home is kept on a screen. A call made on his way out
    /// still brings him back; a comeback cut short leaves no call behind. A berry in flight re-aims where he now stands.
    /// </summary>
    public void ScreensChanged()
    {
        _pet.CancelCarry();
        if (!Snoozing && Crossing is null) { Clamp(); _pet.RetargetTreat(); return; }
        _pet.EndTreat();
        _host.SetOrigin(Home);
        Clamp();
        Home = _host.Frame.Origin;
        Crossing = null;
        if (Snoozing)
        {
            _pet.Away = true; _host.Show(false);
            if (PreviewReturn) { PreviewReturn = false; ComeBack(); }
        }
        else { _pet.Rest(); PreviewReturn = false; }
    }

    private void Clamp()
    {
        var frame = _host.Frame;
        var origin = _host.VisibleOrigin(frame);
        if (origin != frame.Origin) _host.SetOrigin(origin);
    }

    private Crossing Trip(bool entering)
    {
        var frame = _host.Frame;
        var screen = _host.ScreenAt(new PointD(Home.X + frame.Width / 2, Home.Y + frame.Height / 2));
        var edge = _edgeSign < 0 ? screen.MinX - frame.Width : screen.MaxX;
        return new Crossing(frame.Origin, Home, edge, _host.Scale, entering, _edgeSign);
    }

    private void Travel(double now)
    {
        if (Crossing is not { } path) return;
        var elapsed = now - _tripStart;
        if (elapsed >= path.Length)
        {
            Crossing = null;
            if (path.Entering)
            {
                // Back at his spot, clamped on screen: a size picked while he was home can make it overhang.
                _host.SetOrigin(Home);
                Clamp();
                Home = _host.Frame.Origin;
                _pet.Rest();
                PreviewReturn = false;
                return;
            }
            _pet.Away = true;
            _host.Show(false);
            if (PreviewReturn) ComeBack();
            return;
        }
        var (point, clip, frameNumber) = path.Sample(elapsed);
        _host.SetOrigin(point);
        _pet.Act(clip, frameNumber, facingLeft: path.Entering ? _edgeSign > 0 : _edgeSign < 0);
    }
}
