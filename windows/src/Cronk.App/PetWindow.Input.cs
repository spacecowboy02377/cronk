using System.Diagnostics;
using Cronk.Core;
using Cronk.Core.Desk;
using Cronk.Core.Sessions;

namespace Cronk.App;

// The mouse, the two-finger swipe and his menus (Sources/Companion.swift:710-778, Sources/Desktop.swift:200-330).
internal sealed partial class PetWindow
{
    /// <summary>Wheel units per point of swipe: a notch (120) is 20 points, so two quick notches send him off.</summary>
    private const double WheelUnitsPerPoint = 6;

    private ContextMenuStrip? _menu;
    private IntPtr _beforeMenu;
    private bool _readerOffline;

    private PointD CursorOnDesk =>
        DeskSpace.Point(new PointD(System.Windows.Forms.Cursor.Position.X, System.Windows.Forms.Cursor.Position.Y));

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Native.WM_MOUSEACTIVATE:
                m.Result = Native.MA_NOACTIVATE;   // clicking him never takes focus from your editor
                return;
            case Native.WM_DPICHANGED:
                OnDpiChanged(m);
                m.Result = IntPtr.Zero;
                return;
            case Native.WM_MOUSEHWHEEL:
                OnHorizontalWheel((short)((m.WParam.ToInt64() >> 16) & 0xFFFF));
                m.Result = IntPtr.Zero;
                return;
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || _pet.IsPressed) return;
        _pet.BeginDrag(CursorOnDesk);
        if (_pet.IsPressed) Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pet.IsPressed) _pet.Drag(CursorOnDesk);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right)
        {
            if (!_pet.IsPadded && !_pet.IsPressed) ShowMenu(previews: ModifierKeys.HasFlag(Keys.Alt));
            return;
        }
        if (e.Button != MouseButtons.Left || !_pet.IsPressed) return;
        Capture = false;
        _pet.Release(CursorOnDesk);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        // Another window took the mouse mid-press: set him down where the cursor is.
        if (!Capture && _pet.IsPressed) _pet.Release(CursorOnDesk);
    }

    /// <summary>
    /// A horizontal scroll over him: a touchpad's two-finger swipe, or a tilt wheel. He follows your fingers, as
    /// on the Mac with natural scrolling: fingers moving right scroll the page left (a negative delta).
    /// </summary>
    private void OnHorizontalWheel(short delta) => _pet.Scroll(-delta / WheelUnitsPerPoint);

    private void ShowMenu(bool previews)
    {
        _menu?.Dispose();
        _menu = PetMenu.Build(DeskMenu.Context(MenuState(previews)), Run);
        _beforeMenu = Native.GetForegroundWindow();
        _menu.Closed += (_, e) =>
        {
            // The menu needed focus to close on an outside click. Esc hands it back; a click elsewhere already moved
            // it; a chosen line hands it back once its work (maybe a dialog) is done, in Run.
            if (e.CloseReason is ToolStripDropDownCloseReason.Keyboard or ToolStripDropDownCloseReason.CloseCalled)
                GiveFocusBack();
        };
        _menu.Show(System.Windows.Forms.Cursor.Position);
        Native.SetForegroundWindow(_menu.Handle);
    }

    /// <summary>What his menus depend on now; <paramref name="previews"/> when Alt is held.</summary>
    private DeskMenuState MenuState(bool previews) =>
        DeskMenuState.For(_pet, _hiding, previews, _readerOffline, _store.Current.SizePercent);

    private void Run(MenuLine line)
    {
        if (line.Command == DeskCommand.Workshop) _beforeMenu = IntPtr.Zero;   // the browser takes the focus
        try { Do(line.Command, line.Percent); }
        finally { GiveFocusBack(); }
    }

    /// <summary>Returns the keyboard to the window that had it before his menu opened.</summary>
    private void GiveFocusBack()
    {
        var previous = _beforeMenu;
        _beforeMenu = IntPtr.Zero;
        if (previous != IntPtr.Zero && Native.IsWindow(previous) && !Native.IsOurs(previous)) Native.SetForegroundWindow(previous);
    }

    private void Do(DeskCommand command, int percent)
    {
        switch (command)
        {
            case DeskCommand.Feed: _pet.GiveBerry(CursorOnDesk); break;   // the berry comes from where you clicked
            case DeskCommand.ToggleQuiet: _pet.ToggleQuiet(); break;
            case DeskCommand.GoHome: _hiding.GoHome(); break;
            case DeskCommand.CallBack: _hiding.CallBack(); break;
            case DeskCommand.Rehearse: _hiding.Rehearse(); break;
            case DeskCommand.PreviewSign: _pet.PreviewSign(); break;
            case DeskCommand.PreviewCalm: _pet.PreviewCalm(); break;
            case DeskCommand.PreviewReading: _pet.PreviewActivity("Read"); break;
            case DeskCommand.Size: ApplySize(percent); break;
            case DeskCommand.Connect: Connect(); break;
            case DeskCommand.ConnectHermes: ConnectHermes(); break;
            case DeskCommand.Workshop: Open(DeskMenu.WorkshopUrl); break;
            case DeskCommand.Quit: Quit(); break;
        }
    }

    private static void Open(Uri link)
    {
        try { Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Problem("Couldn’t open the page", $"Windows couldn’t open {link.AbsoluteUri} in your browser.");
        }
    }

    /// <summary>"Connect project approval alerts…" (Sources/Desktop.swift, <c>connect</c>).</summary>
    private void Connect()
    {
        using var picker = new FolderBrowserDialog
        {
            Description = "Choose a coding project. Cronk adds local approval hooks to its .codex\\hooks.json and .claude\\settings.local.json.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
        };
        if (picker.ShowDialog() != DialogResult.OK || string.IsNullOrEmpty(picker.SelectedPath)) return;
        try
        {
            new HookConnector(Environment.ProcessPath ?? Application.ExecutablePath).Connect(picker.SelectedPath);
            MessageBox.Show(
                "Open this project in Codex and review Cronk’s command in /hooks. Start a fresh Claude Code session in the project to load its hooks.",
                "Approval hooks connected", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException
            or System.Text.Json.JsonException)
        {
            Problem("Couldn’t update the hooks", $"The connector couldn’t change this project’s hook files.\n\n{e.Message}");
        }
    }

    /// <summary>"Connect Hermes alerts…": Cronk's relay as a shell hook in every Hermes Agent profile (tools/connect.py --hermes).</summary>
    private static void ConnectHermes()
    {
        try
        {
            var outcome = new HermesConnector(Environment.ProcessPath ?? Application.ExecutablePath).Connect();
            if (outcome.Profiles.Count == 0)
            {
                Problem("Hermes isn’t set up here", $"Cronk couldn’t find Hermes Agent’s settings (config.yaml) in {HermesConnector.DefaultHome}.");
                return;
            }
            var skipped = outcome.Skipped.Count == 0 ? ""
                : "\n\nLeft as they are, because Cronk couldn’t read their hooks safely:\n" + string.Join("\n", outcome.Skipped);
            var connected = outcome.Profiles.Count - outcome.Skipped.Count;
            MessageBox.Show(
                $"Cronk now follows Hermes sessions in {connected} profile{(connected == 1 ? "" : "s")}. Hermes picks the hooks up within about 30 seconds; "
                + "check with: hermes hooks list. To take them out again, run Cronk.exe --disconnect-hermes." + skipped,
                "Hermes alerts connected", MessageBoxButtons.OK, outcome.Skipped.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Problem("Couldn’t update Hermes", $"The connector couldn’t change Hermes’s settings.\n\n{e.Message}");
        }
    }

    private static void Problem(string title, string detail) =>
        MessageBox.Show(detail, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
