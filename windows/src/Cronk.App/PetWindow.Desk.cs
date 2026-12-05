using Cronk.Core;
using Cronk.Core.Desk;
using Cronk.Core.Pet;

namespace Cronk.App;

// The window on the desk: its frame in desk coordinates (physical pixels, y up), sizes, DPI and screen changes.
internal sealed partial class PetWindow : IPetWindow, IHidingHost
{
    private double _dpiScale = 1;

    /// <summary>The window's frame on the desk, kept exact; the OS gets it rounded to whole pixels.</summary>
    private RectD _frame;

    public RectD Frame => _frame;

    public double PixelsPerPoint => _dpiScale;

    PointD? IPetWindow.Cursor => DeskSpace.Point(new PointD(System.Windows.Forms.Cursor.Position.X, System.Windows.Forms.Cursor.Position.Y));

    /// <summary>Window pixels per design point at his size: how fast he runs off the screen.</summary>
    double IHidingHost.Scale => _store.Current.SizePercent / 100.0 * _dpiScale;

    /// <summary>The frame as a y-down pixel rect for the OS.</summary>
    private Rectangle PixelRect()
    {
        var r = DeskSpace.Rect(_frame);
        return new Rectangle((int)Math.Round(r.X), (int)Math.Round(r.Y),
            Math.Max(1, (int)Math.Round(r.Width)), Math.Max(1, (int)Math.Round(r.Height)));
    }

    public void SetOrigin(PointD origin)
    {
        var moved = PixelRect();
        _frame = _frame with { X = origin.X, Y = origin.Y };
        var now = PixelRect();
        if (now.Location != moved.Location && _surface is not null && _visible && !Dead) _surface.Present(Handle, now.X, now.Y);
    }

    public void SetFrame(RectD frame)
    {
        _frame = frame;
        _pet.NeedsDisplay = true;
    }

    public void ShowPinch(bool pinching)
    {
        var cursor = pinching ? _pinch.Cursor : Cursors.Default;
        base.Cursor = cursor;
        System.Windows.Forms.Cursor.Current = cursor;   // the window has the capture: no WM_SETCURSOR comes
    }

    public void Show(bool visible)
    {
        if (visible == _visible || Dead) return;
        _visible = visible;
        if (visible)
        {
            Render();
            Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
        }
        else Native.ShowWindow(Handle, Native.SW_HIDE);
    }

    public PointD VisibleOrigin(RectD frame, PointD? release)
    {
        var screens = Screens();
        return DeskSpace.VisibleOrigin(frame, release, screens.Select(s => Rect(s.WorkingArea)).ToArray(), screens.Select(s => Rect(s.Bounds)).ToArray());
    }

    public PointD VisibleOrigin(RectD frame) => VisibleOrigin(frame, null);

    public RectD ScreenAt(PointD point) => DeskSpace.ScreenAt(point, Screens().Select(s => DeskSpace.Rect(Rect(s.Bounds))).ToArray());

    private static Screen[] Screens() => Screen.AllScreens.OrderByDescending(s => s.Primary).ToArray();

    private static RectD Rect(Rectangle r) => new(r.X, r.Y, r.Width, r.Height);

    /// <summary>His window at this size and DPI, in pixels.</summary>
    private SizeD WindowSize(int percent)
    {
        var (w, h) = DesignSpace.WindowPoints(percent);
        return new SizeD(Math.Round(w * _dpiScale, MidpointRounding.AwayFromZero), Math.Round(h * _dpiScale, MidpointRounding.AwayFromZero));
    }

    /// <summary>Where he sat last time, else bottom right of the main screen (Sources/Desktop.swift, <c>placeCompanion</c>).</summary>
    private void PlaceAtStart()
    {
        var perch = _store.Current.Perch;
        var primary = (Screen.PrimaryScreen ?? Screen.AllScreens[0]).WorkingArea;
        // His size depends on the DPI of the monitor he sits on, not the one the window was created on.
        _dpiScale = perch is { } p ? Native.DpiScaleAt((int)p.X, (int)p.Y) : Native.DpiScaleAt(primary.Right - 1, primary.Bottom - 1);
        var size = WindowSize(_store.Current.SizePercent);
        var topLeft = perch ?? Placement.Default(Rect(primary), size);
        _frame = DeskSpace.Rect(new RectD(topLeft.X, topLeft.Y, size.Width, size.Height));
        _frame = _frame with { X = VisibleOrigin(_frame).X, Y = VisibleOrigin(_frame).Y };
        _hiding.Home = _frame.Origin;
    }

    /// <summary>Changes his size, keeping his feet where they are (Sources/Desktop.swift, <c>applySize</c>).</summary>
    private void ApplySize(int percent)
    {
        if (!Settings.Sizes.Any(s => s.Percent == percent) || _pet.IsPadded) return;
        _store.Update(s => s with { SizePercent = percent });
        KeepFeetAt(WindowSize(percent));
        SavePosition();
        _pet.RetargetTreat();   // a berry in flight re-aims at his mouth at the new size
    }

    /// <summary>Keeps the bottom centre (his feet) fixed while the window changes size.</summary>
    private void KeepFeetAt(SizeD size)
    {
        var x = Math.Round(_frame.MidX - size.Width / 2);
        _frame = new RectD(x, _frame.Y, size.Width, size.Height);
        _pet.NeedsDisplay = true;
    }

    /// <summary>Saves where he sits: his home while he is away (Sources/Desktop.swift, <c>savePosition</c>).</summary>
    private void SavePosition()
    {
        if (!_hiding.Snoozing && _hiding.Crossing is null)
        {
            var origin = VisibleOrigin(_frame);
            if (origin != _frame.Origin) SetOrigin(origin);
            _hiding.Home = _frame.Origin;
        }
        var home = DeskSpace.Rect(_frame with { X = _hiding.Home.X, Y = _hiding.Home.Y });
        _store.Update(s => s with { Perch = home.Origin });
    }

    private void OnDpiChanged(Message m)
    {
        var dpi = (int)(m.WParam.ToInt64() & 0xFFFF);
        _pet.CancelCarry();
        _dpiScale = dpi / 96.0;
        KeepFeetAt(WindowSize(_store.Current.SizePercent));   // drawn on the next tick, never inside a present
        _pet.RetargetTreat();
    }

    /// <summary>Screens came or went (Sources/Desktop.swift, <c>applicationDidChangeScreenParameters</c>).</summary>
    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (!IsHandleCreated || IsDisposed) return;
        try
        {
            BeginInvoke(() =>
            {
                if (Dead) return;
                _hiding.ScreensChanged();
                SavePosition();
                _pet.NeedsDisplay = true;
            });
        }
        catch (InvalidOperationException) { }   // closing as the screens changed: nothing left to place
    }
}
