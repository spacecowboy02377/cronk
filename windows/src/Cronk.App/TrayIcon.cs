using System.Diagnostics;
using System.Reflection;
using Cronk.Core.Desk;

namespace Cronk.App;

/// <summary>
/// The Cronk icon in the tray (Sources/Desktop.swift:247-271, the menu bar icon): there while the app runs, the way
/// back when he has gone home and the place for Quit. A left or a right click opens its menu, rebuilt each time it
/// opens so Alt and where he is are current. It is rebuilt when the button goes down: WinForms places the menu (above
/// the cursor, clear of the taskbar) from its size before it raises Opening, so lines added only then would hang below
/// the cursor, under the taskbar. UI thread.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    /// <summary>NotifyIcon's own way of opening its menu on a right click (so a click elsewhere closes it), used for a left click too.</summary>
    private static readonly MethodInfo? OpenMenu =
        typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes);

    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu = new() { ShowImageMargin = false, ShowCheckMargin = true };
    private readonly Icon _image;
    private readonly Action _fill;

    /// <param name="lines">The menu's lines; true when Alt is held.</param>
    /// <param name="run">Runs a chosen line.</param>
    public TrayIcon(Func<bool, IReadOnlyList<MenuLine>> lines, Action<MenuLine> run)
    {
        if (OpenMenu is null) Trace.WriteLine("Cronk: NotifyIcon.ShowContextMenu is gone; a left click opens the menu at the cursor");
        _fill = () => PetMenu.Fill(_menu, lines(Control.ModifierKeys.HasFlag(Keys.Alt)), run);
        _menu.Opening += (_, e) =>
        {
            _fill();              // again, for a menu opened from the keyboard: the same lines keep its size
            e.Cancel = false;     // an empty menu starts out cancelled
        };
        _image = AppIcon(SystemInformation.SmallIconSize);
        // "Cronk" is also what screen readers say for it.
        _icon = new NotifyIcon { Icon = _image, Text = "Cronk", ContextMenuStrip = _menu, Visible = true };
        _icon.MouseDown += (_, _) => _fill();   // before a right button's release shows the menu
        _icon.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) ShowMenu(); };
    }

    /// <summary>His app icon (Cronk.ico, from art/Croco.icns) at <paramref name="size"/>, or Windows' own if it can't be read.</summary>
    public static Icon AppIcon(Size size)
    {
        try
        {
            using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("Cronk.ico");
            if (stream is not null) return new Icon(stream, size);
            Trace.WriteLine("Cronk: Cronk.ico isn't in the app");
        }
        catch (Exception e) when (e is ArgumentException or IOException)
        {
            Trace.WriteLine($"Cronk: Cronk.ico can't be read: {e.Message}");
        }
        return (Icon)SystemIcons.Application.Clone();
    }

    private void ShowMenu()
    {
        if (OpenMenu is not null) OpenMenu.Invoke(_icon, null);
        else _menu.Show(Cursor.Position);
    }

    public void Dispose()
    {
        _icon.Visible = false;   // no ghost icon left in the tray
        _icon.Dispose();
        _menu.Dispose();
        _image.Dispose();
    }
}
