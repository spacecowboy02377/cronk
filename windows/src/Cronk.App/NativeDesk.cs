using System.Runtime.InteropServices;

namespace Cronk.App;

/// <summary>The Win32 calls the berry desk and the pinch cursor need: monitor DPI, process ownership, cursors.</summary>
internal static partial class Native
{
    public const uint MONITOR_DEFAULTTONEAREST = 2;
    public const int MDT_EFFECTIVE_DPI = 0;
    public const int SW_HIDE = 0;
    public const int SW_SHOWNOACTIVATE = 4;
    public const uint SWP_SHOWWINDOW = 0x0040;

    [StructLayout(LayoutKind.Sequential)]
    public struct ICONINFO
    {
        [MarshalAs(UnmanagedType.Bool)] public bool fIcon;
        public uint xHotspot, yHotspot;
        public IntPtr hbmMask, hbmColor;
    }

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

    [DllImport("shcore.dll")]
    public static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("gdi32.dll")]
    public static extern IntPtr CreateBitmap(int nWidth, int nHeight, uint nPlanes, uint nBitCount, byte[] lpBits);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool fAttach);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    /// <summary>
    /// Brings one of our windows to the front. When the foreground lock refuses, this thread shares the front
    /// window's input state for the moment it takes to ask again, the usual way round it. False if it still isn't
    /// in front.
    /// </summary>
    public static bool TakeForeground(IntPtr hwnd)
    {
        if (SetForegroundWindow(hwnd)) return true;
        var front = GetForegroundWindow();
        var frontThread = front == IntPtr.Zero ? 0 : GetWindowThreadProcessId(front, out _);
        var ours = GetCurrentThreadId();
        if (frontThread == 0 || frontThread == ours || !AttachThreadInput(ours, frontThread, true)) return false;
        try { return SetForegroundWindow(hwnd); }
        finally { AttachThreadInput(ours, frontThread, false); }
    }

    /// <summary>Physical pixels per point (96 dpi) on the monitor nearest a physical screen pixel.</summary>
    public static double DpiScaleAt(int x, int y)
    {
        var monitor = MonitorFromPoint(new POINT(x, y), MONITOR_DEFAULTTONEAREST);
        return monitor != IntPtr.Zero && GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1;
    }

    /// <summary>Physical pixels per point on a screen.</summary>
    public static double DpiScale(Screen screen)
    {
        var b = screen.Bounds;
        return DpiScaleAt(b.X + b.Width / 2, b.Y + b.Height / 2);
    }

    /// <summary>Whether a window belongs to this process.</summary>
    public static bool IsOurs(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var process);
        return process == (uint)Environment.ProcessId;
    }
}
