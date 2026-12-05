using System.Diagnostics;
using Cronk.Core.Art;
using Cronk.Core.Desk;
using Cronk.Core.Pet;
using Cronk.Core.Sessions;
using Cronk.Core.Sign;
using Microsoft.Win32;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// His window (Sources/Desktop.swift's panel and Sources/Companion.swift's PetView): borderless, layered (per-pixel
/// alpha), always on top, no taskbar button, never activated, and click-through except on his fur. Each display
/// frame steps <see cref="Companion"/> and draws his <see cref="PetScene"/>.
/// </summary>
internal sealed partial class PetWindow : Form
{
    private readonly ArtLibrary _art;
    private readonly SettingsStore _store;
    private readonly Companion _pet;
    private readonly Hiding _hiding;
    private readonly ScenePainter _painter;
    private readonly BerryDesk _berries;
    private readonly SessionReader _reader = new();
    private readonly PinchCursor _pinch;
    private TrayIcon? _tray;
    private LayeredSurface? _surface;
    private SKImage? _cut;
    private Thread? _pacer;
    private volatile bool _running;
    private volatile bool _resting;
    private int _tickPending;
    private Exception? _failure;
    private bool _closed;
    private bool _rendering;
    private bool _passThrough = true;
    private bool _visible = true;

    public PetWindow(ArtLibrary art, SettingsStore store)
    {
        _art = art;
        _store = store;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = "Cronk";
        AutoScaleMode = AutoScaleMode.None;
        _pet = new Companion(art, new CompanionSetup { Clock = Now, Repertoire = store })
        {
            InputIdle = Native.SecondsSinceInput,
            Window = this,
        };
        _hiding = new Hiding(_pet, this);
        _painter = new ScenePainter(art);
        _berries = new BerryDesk(art.Props);
        _pinch = PinchCursor.Create();
        _pet.BerryDesk = _berries;
        _pet.OnMoved = SavePosition;
        _pet.OnSoftCut = SnapshotForCut;
    }

    /// <summary>The clock he and his desk run on: seconds since boot, as Companion's default.</summary>
    private static double Now() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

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

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_pacer is not null)
        {
            // A recreated handle: everything below already runs. The new window starts click-through and blank.
            _passThrough = true;
            _pet.NeedsDisplay = true;
            return;
        }
        PlaceAtStart();
        _tray = new TrayIcon(previews => DeskMenu.Tray(MenuState(previews)), line => Do(line.Command, line.Percent));
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        _reader.Updated += update => { if (!Dead) _pet.Update(update); };
        _reader.WentOffline += () => _readerOffline = true;
        _reader.Start(SynchronizationContext.Current);
        Render();
        _running = true;
        _pacer = new Thread(Pace) { IsBackground = true, Name = "Cronk pacer", Priority = ThreadPriority.AboveNormal };
        _pacer.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _pet.CancelCarry();
        _pet.EndTreat();
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _running = false;
        _closed = true;   // callbacks already queued still run: they check Dead
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _reader.Dispose();
        SavePosition();
        _berries.Dispose();
        _painter.Dispose();
        _pinch.Dispose();
        _surface?.Dispose();
        _cut?.Dispose();
        _menu?.Dispose();
        _tray?.Dispose();
        base.OnFormClosed(e);
    }

    // ---- Pacing: a background thread waits for each composition, the UI thread does the work. ----

    private void Pace()
    {
        var useDwm = Native.DwmIsCompositionEnabled(out var on) == 0 && on;
        var timer = Stopwatch.StartNew();
        var last = 0.0;
        while (_running)
        {
            if (_resting) Thread.Sleep(100);   // hidden until the next alert: nothing to draw
            else if (!useDwm || Native.DwmFlush() != 0) Thread.Sleep(1);
            // DwmFlush returns at once when nothing is pending; never tick faster than ~240 Hz.
            while (_running && timer.Elapsed.TotalMilliseconds - last < 4) Thread.Sleep(1);
            last = timer.Elapsed.TotalMilliseconds;
            if (Interlocked.Exchange(ref _tickPending, 1) == 1) continue;   // the last tick is still running
            try { BeginInvoke(Tick); }
            catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
            {
                if (!_running || IsDisposed) return;
                Interlocked.Exchange(ref _tickPending, 0);   // no handle for a moment: try again shortly
                Thread.Sleep(50);
            }
        }
    }

    private void Tick()
    {
        try
        {
            if (!_running) return;
            _pet.Advance(Now());
            _resting = _pet.Away && _hiding.Crossing is null;
            if (_pet.NeedsDisplay && _visible) Render();
            UpdateClickThrough();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArtMissingException or SignFontError)
        {
            Fail(e);
        }
        finally
        {
            Interlocked.Exchange(ref _tickPending, 0);
        }
    }

    /// <summary>He can't go on: says why once, then closes. Also where unexpected errors on his thread end up.</summary>
    public void Fail(Exception e)
    {
        if (_failure is not null) return;
        _failure = e;
        _running = false;
        Trace.WriteLine($"Cronk: {e}");
        var known = e is IOException or InvalidDataException or ArtMissingException or SignFontError;
        MessageBox.Show(known ? e.Message : $"Cronk ran into a problem and has to go home.\n\n{e.Message}",
            "Cronk", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Environment.ExitCode = 1;
        Close();
    }

    // ---- Drawing ----

    /// <summary>Closed, or stopped by a failure: queued callbacks must not touch the window or its art.</summary>
    private bool Dead => _closed || _failure is not null;

    private void Render()
    {
        // Presenting can move him onto another monitor and send WM_DPICHANGED back in: draw that on the next tick.
        if (Dead || _rendering) return;
        _rendering = true;
        try
        {
            _pet.NeedsDisplay = false;
            var pixels = PixelRect();
            if (_surface is null || _surface.Width != pixels.Width || _surface.Height != pixels.Height)
            {
                _surface?.Dispose();
                _surface = null;
                _surface = new LayeredSurface(pixels.Width, pixels.Height);
            }
            var scene = _pet.Scene();
            if (scene.CutAlpha is null && _cut is not null) { _cut.Dispose(); _cut = null; }
            _painter.Draw(_surface.Canvas, pixels.Width, pixels.Height, scene, _cut);
            if (!_surface.Present(Handle, pixels.X, pixels.Y)) Trace.WriteLine("Cronk: UpdateLayeredWindow failed");
        }
        finally { _rendering = false; }
    }

    /// <summary>The frame he was cut away from, to fade out over the next (Sources/Companion.swift, <c>cutFrom</c>).</summary>
    private void SnapshotForCut()
    {
        _cut?.Dispose();
        _cut = _surface?.Snapshot();
    }

    // ---- Click-through: only his fur takes clicks ----

    private void UpdateClickThrough()
    {
        var takes = _pet.IsPressed || _pet.IsCarrying || _menu?.Visible == true
            || (!_pet.Travelling && !_pet.Away && !_pet.IsDropping && _pet.WantsMouse);
        var pass = !takes;
        if (pass == _passThrough) return;
        _passThrough = pass;
        var style = Native.ExStyle(Handle);
        Native.SetExStyle(Handle, pass ? style | Native.WS_EX_TRANSPARENT : style & ~Native.WS_EX_TRANSPARENT);
    }

    /// <summary>Closes after the menu item that asked has finished its click.</summary>
    public void Quit() => BeginInvoke(Close);

    /// <summary>Cronk.exe was opened again: as "Call Cronk back", he comes back if he went home (Sources/Desktop.swift:143-146).</summary>
    public void Reopen()
    {
        if (!Dead) _hiding.CallBack();
    }
}
