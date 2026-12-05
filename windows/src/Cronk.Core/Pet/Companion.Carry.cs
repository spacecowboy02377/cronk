using Cronk.Core.Motion;
using Cronk.Core.Sign;

namespace Cronk.Core.Pet;

// Picking him up, carrying him and setting him down, and the sideways swipe: Sources/Companion.swift:575-602 and 688-787.
public sealed partial class Companion
{
    private const double SwipeDistance = 38;      // Sources/Companion.swift:779
    private const double SwipeGap = 0.25;         // Sources/Companion.swift:775
    private const int PinAlpha = 30;              // Sources/Companion.swift:722

    private RectD? _pickupFrame;
    private PointD _mouseStart, _dragPoint;
    private double _dragBegan;
    private double _squishedAt = double.NegativeInfinity;
    private double _scrollDistance, _lastScroll = double.NegativeInfinity;
    private BellyDrag? _hanging;
    private CarrySurface? _selected;
    private DeskDrop? _dropping;
    private double _dropTime, _dropAge;
    private bool _padded;
    private (RectD Rect, bool Mirrored)? _restPlacement;

    public bool IsCarrying => _hanging is not null;

    /// <summary>A press is down on him (a pat or the start of a carry).</summary>
    public bool IsPressed => _pickupFrame is not null;

    /// <summary>Falling back to his perch.</summary>
    public bool IsDropping => _dropping is not null;

    /// <summary>The window is grown for a carry: no swipes, no menu.</summary>
    public bool IsPadded => _padded;

    /// <summary>The pat squish now: (width, height) scale about his feet, (1, 1) at rest.</summary>
    public SizeD SquishScale => DeskMotion.Squish(Clock - _squishedAt);

    /// <summary>Where the pinch is on the desk while he is carried.</summary>
    public PointD? PinOnScreen => _hanging is { } carry ? Global(carry.Surface.Grip(Picture, Mirrored)) : null;

    /// <summary>A press on him at <paramref name="point"/> (desk): a pat if it ends soon and close, else a carry.</summary>
    public void BeginDrag(PointD point)
    {
        if (Travelling || Away || Feeding || _dropping is not null || Window is not { } window) return;
        CancelCarry();
        var picture = Picture;
        var p = FromDesk(point);
        double x = (p.X - picture.MinX) / picture.Width, y = (picture.MaxY - p.Y) / picture.Height;
        if (!(x >= 0 && x < 1 && y >= 0 && y < 1)) return;
        var pin = new PointD(Mirrored ? 1 - x : x, y);
        if (_art.Carry.Frame(Clip, FrameNumber) is not { } image || !Clips.TryGetValue(Clip, out var info)) return;
        int side = info.Side, row = Math.Min(side - 1, (int)(y * side)), column = Math.Min(side - 1, (int)(pin.X * side));
        if (image[(row * side + column) * 4 + 3] <= PinAlpha) return;
        if (CarrySurface.Create(_art.Carry, Clip, FrameNumber, image, pin) is not { } surface) return;
        _selected = surface; _pickupFrame = window.Frame; _dragBegan = Clock;
        _mouseStart = point; _dragPoint = point; _lastActivity = Clock;
    }

    public void Drag(PointD point)
    {
        _dragPoint = point;
        if (Distance(point, _mouseStart) > ClickSlop * (Window?.PixelsPerPoint ?? 1)) Lift();
    }

    /// <summary>The press ends at <paramref name="point"/> (desk): a pat, or he falls back to the desk.</summary>
    public void Release(PointD point)
    {
        if (_pickupFrame is not { } pickup) return;
        // A quick release can arrive before a drag event does.
        if (_hanging is null) Drag(point);
        if (_hanging is not null) { _dragPoint = point; Swing(); Window?.ShowPinch(false); }
        var drop = _hanging;
        _pickupFrame = null; _hanging = null; _selected = null; _lastActivity = Clock; ResumeFrame();
        if (drop is null) { Pat(); return; }
        if (drop.Phase == LiftPhase.Cradled && Waiting.Count == 0) _attention.Touch();

        // Land the visible pet. A roaming idle can be a few steps away from the centre of the unpadded window
        // where the pickup began.
        var roam = (Picture.MinX - DesignSpace.PetPicture.MinX) * pickup.Width / DesignSpace.Design.Width;
        var landing = pickup.OffsetBy(point.X - _mouseStart.X + roam, point.Y - _mouseStart.Y);
        var home = Window?.VisibleOrigin(landing, point) ?? landing.Origin;
        _dropping = new DeskDrop(drop, Global(new PointD(0, 0)), home, Scale);
        _dropTime = Clock; _dropAge = 0; WantsMouse = false; NeedsDisplay = true;
    }

    /// <summary>Drops any carry at once (a screen change, a trip, quitting).</summary>
    public void CancelCarry()
    {
        var home = _dropping?.Home;
        if (_hanging is not null) Window?.ShowPinch(false);
        if (_pickupFrame is not null || _dropping is not null) ResumeFrame();
        _hanging = null; _dropping = null; _selected = null; _pickupFrame = null; PadWindow(false);
        if (home is { } origin) Window?.SetOrigin(origin);
    }

    /// <summary>
    /// A horizontal two-finger scroll (WM_MOUSEHWHEEL) over him: 38 points one way sends him off that side
    /// (Sources/Companion.swift:771-783). <paramref name="delta"/> is in points, positive to the right.
    /// </summary>
    public void Scroll(double delta)
    {
        if (Travelling || _padded) return;
        if (Clock - _lastScroll > SwipeGap) _scrollDistance = 0;
        _lastScroll = Clock;
        _scrollDistance += delta;
        if (Math.Abs(_scrollDistance) <= SwipeDistance) return;
        var direction = _scrollDistance < 0 ? -1 : 1;
        _scrollDistance = 0; OnDismiss?.Invoke(direction);
    }

    private void Lift()
    {
        if (_pickupFrame is null || _hanging is not null || _selected is not { } surface) return;
        Window?.ShowPinch(true); PadWindow(true); _activity = null;   // a carry drops what he was doing
        _hanging = new BellyDrag(surface, _mouseStart, Clock - 1.0 / 60); Swing();
        _ = _ladder.Next(Clock, Alert, IsQuiet, carried: true);
    }

    private void Swing()
    {
        if (Window is not { } window || _hanging is not { } carry) return;
        var grab = (carry.Surface.Grip(Picture, Mirrored) - Bounds.Origin) * Scale;
        var origin = _dragPoint - grab;
        if (Distance(window.Frame.Origin, origin) > 0.4) window.SetOrigin(origin);
        _hanging = carry.Step(_dragPoint, Clock, Scale, Mirrored); NeedsDisplay = true;
    }

    /// <summary>One frame of the fall home; false once he has landed (and the tick goes on).</summary>
    private bool StepDrop()
    {
        var drop = _dropping!;
        var elapsed = Math.Max(0, Clock - _dropTime);
        if (elapsed < drop.Duration)
        {
            _dropAge = elapsed;
            var offset = (new PointD(0, 0) - Bounds.Origin) * Scale;
            Window?.SetOrigin(drop.Position(elapsed) - offset);
            NeedsDisplay = true;
            return true;
        }
        _dropping = null; PadWindow(false); Window?.SetOrigin(drop.Home);
        Clip = DeskDrop.Clip;
        _started = _dropTime + drop.Duration - DeskDrop.ContactFrame / 60.0;
        FrameNumber = DeskDrop.ContactFrame; RefreshFrame();
        if (_ladder.BoardAtFeet) _restPlacement = (Picture, Mirrored);   // the note is back at his feet, where he landed
        OnMoved?.Invoke();
        return false;
    }

    /// <summary>Grows the window round the pinch so his swing fits, or shrinks it back (Sources/Companion.swift:688-701).</summary>
    private void PadWindow(bool expand)
    {
        if (_padded == expand || Window is not { } window) return;
        var factor = Scale;
        var logical = new RectD(0, 0, DesignSpace.Design.Width, DesignSpace.Design.Height);
        if (expand && _selected is { } surface)
        {
            var pin = surface.Grip(Picture, Mirrored);
            var r = surface.Radius * Picture.Width;
            logical = Integral(logical.Union(new RectD(pin.X - r, pin.Y - r, 2 * r, 2 * r)));
        }
        var current = window.Frame;
        window.SetFrame(new RectD(current.MinX + (logical.MinX - Bounds.MinX) * factor, current.MinY + (logical.MinY - Bounds.MinY) * factor,
                                  Math.Round(logical.Width * factor), Math.Round(logical.Height * factor)));
        Bounds = logical; _padded = expand;
    }

    private void ResumeFrame() => _started = Clock - FrameNumber / (double)(Clips.GetValueOrDefault(Clip)?.Fps ?? 60);

    private static RectD Integral(RectD r)
    {
        double minX = Math.Floor(r.MinX), minY = Math.Floor(r.MinY);
        return new RectD(minX, minY, Math.Ceiling(r.MaxX) - minX, Math.Ceiling(r.MaxY) - minY);
    }

    private static double Distance(PointD a, PointD b) => double.Hypot(a.X - b.X, a.Y - b.Y);
}
