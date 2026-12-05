using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// A premultiplied BGRA DIB section that SkiaSharp draws into, pushed to a layered window with
/// <c>UpdateLayeredWindow</c> for per-pixel alpha.
/// </summary>
internal sealed class LayeredSurface : IDisposable
{
    private readonly IntPtr _screenDc;
    private readonly IntPtr _memoryDc;
    private readonly IntPtr _bitmap;
    private readonly IntPtr _previous;

    public int Width { get; }
    public int Height { get; }
    public SKSurface Surface { get; }
    public SKCanvas Canvas => Surface.Canvas;

    public LayeredSurface(int width, int height)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        _screenDc = Native.GetDC(IntPtr.Zero);
        _memoryDc = Native.CreateCompatibleDC(_screenDc);
        var header = new Native.BITMAPINFOHEADER
        {
            biSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.BITMAPINFOHEADER>(),
            biWidth = Width,
            biHeight = -Height,   // top-down rows, as Skia writes them
            biPlanes = 1,
            biBitCount = 32,
        };
        _bitmap = Native.CreateDIBSection(_memoryDc, ref header, 0, out var bits, IntPtr.Zero, 0);
        if (_bitmap == IntPtr.Zero || bits == IntPtr.Zero)
        {
            Native.DeleteDC(_memoryDc);
            Native.ReleaseDC(IntPtr.Zero, _screenDc);
            throw new InvalidOperationException($"Couldn't make a {Width}×{Height} drawing surface");
        }
        _previous = Native.SelectObject(_memoryDc, _bitmap);
        Surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul), bits, Width * 4)
            ?? throw new InvalidOperationException("SkiaSharp couldn't wrap the drawing surface");
    }

    /// <summary>Shows the surface in the window at (x, y), also moving and sizing it there.</summary>
    public bool Present(IntPtr hwnd, int x, int y)
    {
        Canvas.Flush();
        var position = new Native.POINT(x, y);
        var size = new Native.SIZE(Width, Height);
        var source = new Native.POINT(0, 0);
        var blend = new Native.BLENDFUNCTION
        {
            BlendOp = Native.AC_SRC_OVER,
            SourceConstantAlpha = 255,
            AlphaFormat = Native.AC_SRC_ALPHA,
        };
        return Native.UpdateLayeredWindow(hwnd, _screenDc, ref position, ref size, _memoryDc, ref source, 0, ref blend, Native.ULW_ALPHA);
    }

    /// <summary>A copy of what the surface shows now, kept as later frames are drawn over it.</summary>
    public SKImage Snapshot()
    {
        Canvas.Flush();
        using var pixels = Surface.PeekPixels();
        return SKImage.FromPixelCopy(pixels);
    }

    public void Dispose()
    {
        Surface.Dispose();
        Native.SelectObject(_memoryDc, _previous);
        Native.DeleteObject(_bitmap);
        Native.DeleteDC(_memoryDc);
        Native.ReleaseDC(IntPtr.Zero, _screenDc);
    }
}
