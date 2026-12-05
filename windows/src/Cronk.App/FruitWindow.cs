using Cronk.Core;

namespace Cronk.App;

/// <summary>
/// The berry in flight (Sources/BerryDesk.swift, <c>FruitView</c> and its panel): a 64-point layered window that
/// clicks pass through, never activated, kept above his window. UI thread.
/// </summary>
internal sealed class FruitWindow : Form
{
    private const int Side = 64;                                    // points: Sources/BerryDesk.swift:18

    private readonly PropArt _props;
    private LayeredSurface? _surface;

    /// <summary>Where the berry was last drawn: a desk point (Sources/BerryDesk.swift:34).</summary>
    public PointD Centre { get; private set; }

    public FruitWindow(PropArt props)
    {
        _props = props;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Text = "Cronk berry";
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style = Native.WS_POPUP;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW
                | Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT;
            return cp;
        }
    }

    /// <summary>
    /// Shows the berry centred at a desk point (pixels, y up), <paramref name="radius"/> px, turned
    /// <paramref name="spin"/> radians (Sources/BerryDesk.swift:26-30).
    /// </summary>
    public void ShowBerry(PointD position, double radius, double spin)
    {
        Centre = position;
        double x = position.X, yDown = -position.Y;
        var side = (int)Math.Round(Side * Native.DpiScaleAt((int)Math.Round(x), (int)Math.Round(yDown)));
        if (_surface is null || _surface.Width != side)
        {
            _surface?.Dispose();
            _surface = new LayeredSurface(side, side);
        }
        int left = (int)Math.Floor(x - side / 2.0), top = (int)Math.Floor(yDown - side / 2.0);
        var canvas = _surface.Canvas;
        canvas.ResetMatrix();
        canvas.Clear(SkiaSharp.SKColors.Transparent);
        canvas.Translate(0, side);
        canvas.Scale(1, -1);
        // Drawn at its exact spot, not snapped to the window's whole-pixel origin.
        _props.DrawBerry(canvas, new PointD(x - left, side - (yDown - top)), radius, spin);
        // While hidden, WinForms' own idea of where the window is must match the layered one, or Show moves it back.
        if (!Visible) Bounds = new Rectangle(left, top, side, side);
        _surface.Present(Handle, left, top);
        if (Visible) return;
        Show();
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    /// <summary>Hides the berry (Sources/BerryDesk.swift:31).</summary>
    public void Conceal()
    {
        if (Visible) Hide();
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Native.WM_MOUSEACTIVATE:
                m.Result = Native.MA_NOACTIVATE;
                return;
            case Native.WM_DPICHANGED:
                m.Result = IntPtr.Zero;   // sized for the screen under it on every show
                return;
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _surface?.Dispose();
            _surface = null;
        }
        base.Dispose(disposing);
    }
}
