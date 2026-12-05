using System.Runtime.InteropServices;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// The pinching hand you carry him with (Sources/BellyDrag.swift:379-397, <c>pinchCursor</c>): the Mac's path, white
/// with a dark green outline, drawn with Skia into a 32-point square and made a Windows cursor with the same hot spot.
/// Owns its cursor handle. UI thread.
/// </summary>
internal sealed class PinchCursor : IDisposable
{
    private const int Side = 32;                                    // Sources/BellyDrag.swift:380
    private const int HotX = 6, HotY = 9;                           // from the top left: Sources/BellyDrag.swift:396
    private static readonly SKColor Outline = new(0x26, 0x37, 0x2e); // Sources/BellyDrag.swift:393
    private const float OutlineWidth = 1.6f;

    private readonly IntPtr _handle;

    private PinchCursor(IntPtr handle)
    {
        _handle = handle;
        Cursor = new Cursor(handle);
    }

    public Cursor Cursor { get; }

    /// <summary>The cursor at <paramref name="scale"/> pixels per point (1: 32 × 32 px).</summary>
    public static PinchCursor Create(double scale = 1)
    {
        var side = Math.Max(1, (int)Math.Round(Side * scale));
        var pixels = Render(side, side / (double)Side);
        var handle = MakeCursor(pixels, side, (int)Math.Round(HotX * scale), (int)Math.Round(HotY * scale));
        return new PinchCursor(handle);
    }

    /// <summary>The hand, straight-alpha BGRA rows top down, as Windows wants a cursor's colour bitmap.</summary>
    private static byte[] Render(int side, double scale)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)scale, (float)-scale);   // the Mac's y-up image
            canvas.Translate(0, -Side);
            using var hand = Hand();
            using var fill = new SKPaint { IsAntialias = true, Color = SKColors.White };
            canvas.DrawPath(hand, fill);
            using var stroke = new SKPaint
            {
                IsAntialias = true, Style = SKPaintStyle.Stroke, Color = Outline,
                StrokeWidth = OutlineWidth, StrokeJoin = SKStrokeJoin.Round,
            };
            canvas.DrawPath(hand, stroke);
        }
        var info = new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        var pixels = new byte[info.BytesSize];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            using var pixmap = bitmap.PeekPixels();
            if (!pixmap.ReadPixels(info, handle.AddrOfPinnedObject(), info.RowBytes, 0, 0))
                throw new InvalidOperationException("The pinch cursor couldn't be drawn");
        }
        finally { handle.Free(); }
        return pixels;
    }

    /// <summary>Sources/BellyDrag.swift:382-392, y up in a 32-point square.</summary>
    private static SKPath Hand()
    {
        var hand = new SKPath();
        hand.MoveTo(6, 24);
        hand.CubicTo(3, 28, 10, 31, 14, 29);
        hand.LineTo(24, 24);
        hand.CubicTo(27, 23, 29, 20, 28, 15);
        hand.LineTo(25, 8);
        hand.LineTo(18, 5);
        hand.LineTo(8, 13);
        hand.CubicTo(4, 17, 3, 22, 6, 22);
        hand.CubicTo(9, 24, 10, 16, 15, 16);
        hand.LineTo(18, 20);
        hand.LineTo(12, 24);
        hand.Close();
        return hand;
    }

    private static IntPtr MakeCursor(byte[] bgra, int side, int hotX, int hotY)
    {
        var header = new Native.BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<Native.BITMAPINFOHEADER>(),
            biWidth = side,
            biHeight = -side,   // top-down rows
            biPlanes = 1,
            biBitCount = 32,
        };
        var color = Native.CreateDIBSection(IntPtr.Zero, ref header, 0, out var bits, IntPtr.Zero, 0);
        // An all-zero AND mask: the colour bitmap's alpha decides what shows.
        var mask = Native.CreateBitmap(side, side, 1, 1, new byte[(side + 15) / 16 * 2 * side]);
        try
        {
            if (color == IntPtr.Zero || bits == IntPtr.Zero || mask == IntPtr.Zero)
                throw new InvalidOperationException("The pinch cursor's bitmaps couldn't be made");
            Marshal.Copy(bgra, 0, bits, bgra.Length);
            var info = new Native.ICONINFO { fIcon = false, xHotspot = (uint)hotX, yHotspot = (uint)hotY, hbmMask = mask, hbmColor = color };
            var cursor = Native.CreateIconIndirect(ref info);
            return cursor != IntPtr.Zero ? cursor : throw new InvalidOperationException("Windows refused the pinch cursor");
        }
        finally
        {
            if (color != IntPtr.Zero) Native.DeleteObject(color);
            if (mask != IntPtr.Zero) Native.DeleteObject(mask);
        }
    }

    public void Dispose()
    {
        Cursor.Dispose();
        Native.DestroyIcon(_handle);
    }
}
