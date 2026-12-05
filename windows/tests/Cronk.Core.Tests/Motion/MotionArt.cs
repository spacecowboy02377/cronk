using System.Collections.Concurrent;
using Cronk.Core.Art;
using Cronk.Core.Motion;
using Cronk.Pack;
using SkiaSharp;

namespace Cronk.Core.Tests.Motion;

/// <summary>The carry's art over the packed test art: .frames for plain clips, WebP sheets for routines.</summary>
internal static class MotionArt
{
    private static readonly ConcurrentDictionary<string, CarryArt> Arts = new();

    public static CarryArt For(PackedArt packed) => Arts.GetOrAdd(packed.Folder, Create);

    private static CarryArt Create(string folder)
    {
        var clips = ClipManifest.Load(folder);
        var files = new ConcurrentDictionary<string, FramesFile>();
        return new CarryArt(clips, folder, (name, index) =>
        {
            var info = clips[name];
            if (info.Routine is not null)
            {
                using var sheet = SKBitmap.Decode(Path.Combine(folder, name + ".webp"));
                return SheetSlicer.Tiles(sheet, info.Side, info.Columns, info.Frames).ElementAt(index);
            }
            return files.GetOrAdd(name, n => FramesFile.Open(Path.Combine(folder, n + ".frames"), info.Side)).Frame(index);
        });
    }
}

/// <summary>
/// Composites a <see cref="CarryPicture"/> the way BellyDrag.render draws it (Sources/BellyDrag.swift:253-318),
/// standing in for Core Graphics in the checks: each layer's warp drawn into its rect (flipped when mirrored)
/// at its opacity, plus-lighter while blending, all under the picture's shift and rotation about the pinch.
/// Nearest-neighbour sampling; the canvas is premultiplied RGBA with row 0 at the bottom (y up).
/// </summary>
internal static class CarryCanvas
{
    public static byte[] Render(CarryPicture picture, int side)
    {
        var warps = picture.Layers.Select(layer => layer.Warp()).ToArray();
        var canvas = new byte[side * side * 4];
        Span<double> pixel = stackalloc double[4];
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                var p = picture.Inverse(new PointD(x + 0.5, y + 0.5));
                pixel.Clear();
                for (var i = 0; i < warps.Length; i++)
                {
                    var layer = picture.Layers[i];
                    var fx = (p.X - layer.Rect.MinX) / layer.Rect.Width;
                    if (picture.Mirrored) fx = 1 - fx;
                    var fy = (layer.Rect.MaxY - p.Y) / layer.Rect.Height;
                    if (fx < 0 || fx >= 1 || fy < 0 || fy >= 1) continue;
                    var at = 4 * ((int)(fy * layer.Width) * layer.Width + (int)(fx * layer.Width));
                    var alpha = warps[i][at + 3] * layer.Opacity / 255;
                    for (var k = 0; k < 4; k++)
                    {
                        var source = warps[i][at + k] * layer.Opacity / 255;
                        pixel[k] = picture.Blending ? Math.Min(1, pixel[k] + source) : source + pixel[k] * (1 - alpha);
                    }
                }
                for (var k = 0; k < 4; k++) canvas[4 * (y * side + x) + k] = (byte)Math.Round(pixel[k] * 255);
            }
        return canvas;
    }
}
