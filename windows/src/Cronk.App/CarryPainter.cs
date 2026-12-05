using Cronk.Core.Motion;
using SkiaSharp;

namespace Cronk.App;

/// <summary>
/// Draws him while he is carried or dropped (Sources/BellyDrag.swift:253-318, <c>render</c>, which
/// <c>DeskDrop.draw</c> also ends in): each layer of a <see cref="CarryPicture"/> warped on the CPU, drawn upright
/// into its rect at its opacity (flipped about the rect's middle when mirrored), all under the picture's shift and
/// rotation about the pinch, and while blending inside one transparency layer with plus-lighter. Keeps one warp
/// buffer per layer between frames. One painter per window, used on that window's thread.
/// </summary>
internal sealed class CarryPainter : IDisposable
{
    private readonly List<SKBitmap> _buffers = [];

    /// <summary>Draws <paramref name="picture"/> on a canvas whose matrix maps the picture's y-up space to pixels.</summary>
    public void Draw(SKCanvas canvas, CarryPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        canvas.Save();
        canvas.Translate((float)picture.Shift.X, (float)picture.Shift.Y);
        canvas.Translate((float)picture.Pivot.X, (float)picture.Pivot.Y);
        canvas.RotateRadians((float)picture.Rotation);
        canvas.Translate((float)-picture.Pivot.X, (float)-picture.Pivot.Y);
        if (picture.Blending) canvas.SaveLayer();
        for (var i = 0; i < picture.Layers.Count; i++) DrawLayer(canvas, picture.Layers[i], Buffer(i, picture.Layers[i].Width), picture);
        if (picture.Blending) canvas.Restore();
        canvas.Restore();
    }

    private static void DrawLayer(SKCanvas canvas, CarryLayer layer, SKBitmap buffer, CarryPicture picture)
    {
        layer.Warp(Pixels(buffer));
        buffer.NotifyPixelsChanged();
        using var pixmap = buffer.PeekPixels();
        using var image = SKImage.FromPixels(pixmap);
        using var paint = new SKPaint
        {
            Color = YUpCanvas.Opacity(layer.Opacity),
            BlendMode = picture.Blending ? SKBlendMode.Plus : SKBlendMode.SrcOver,   // plus-lighter: Sources/BellyDrag.swift:305
        };
        YUpCanvas.DrawCroco(canvas, image, layer.Rect, picture.Mirrored, paint);
    }

    /// <summary>A premultiplied RGBA buffer for layer <paramref name="index"/>, <paramref name="side"/> pixels square.</summary>
    private SKBitmap Buffer(int index, int side)
    {
        while (_buffers.Count <= index) _buffers.Add(NewBuffer(side));
        if (_buffers[index].Width != side)
        {
            _buffers[index].Dispose();
            _buffers[index] = NewBuffer(side);
        }
        return _buffers[index];
    }

    private static SKBitmap NewBuffer(int side) => new(new SKImageInfo(side, side, SKColorType.Rgba8888, SKAlphaType.Premul));

    private static unsafe Span<byte> Pixels(SKBitmap bitmap) => new((void*)bitmap.GetPixels(), bitmap.ByteCount);

    public void Dispose()
    {
        foreach (var buffer in _buffers) buffer.Dispose();
        _buffers.Clear();
    }
}
