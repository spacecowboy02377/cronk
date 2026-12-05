"""Cut Cronk's menu bar silhouette: a 36×36 px PNG, black with his alpha, for an 18 pt template image.

The source is any RGBA image of him (a PNG of the rig render), or one frame of a sprite sheet with
--frame. The crop box picks his head; the silhouette is trimmed to what shows inside it, centred on a
square and given a 2 px clear margin. --carve cuts his eyes (dark) and smile (red) out of the
silhouette, so his face still reads at 18 pt. Needs Pillow (Homebrew's python3).
"""
import argparse
from pathlib import Path
import sys

from PIL import Image, ImageChops

SIZE = 36
MARGIN = 2


def sheet_frame(image, frame, side, columns):
    """One frame of a sprite sheet laid out `columns` wide in `side`-pixel cells."""
    if side <= 0 or columns <= 0:
        raise ValueError(f"--side ({side}) and --columns ({columns}) must be positive")
    x, y = (frame % columns) * side, (frame // columns) * side
    if frame < 0 or x + side > image.width or y + side > image.height:
        raise ValueError(f"frame {frame} is outside the {image.width}×{image.height} sheet")
    return image.crop((x, y, x + side, y + side))


def features(image):
    """A mask of his eyes and pupils (dark) and his mouth (red), to carve out of the silhouette."""
    red, green, _ = image.convert("RGB").split()
    dark = image.convert("L").point(lambda v: 255 if v < 70 else 0)
    mouth = ImageChops.multiply(red.point(lambda v: 255 if v > 170 else 0), green.point(lambda v: 255 if v < 110 else 0))
    return ImageChops.lighter(dark, mouth)


def silhouette(image, crop, carve=False):
    """The black, square, margined silhouette of what shows inside `crop` (x, y, width, height)."""
    x, y, width, height = crop
    if x < 0 or y < 0 or width <= 0 or height <= 0 or x + width > image.width or y + height > image.height:
        raise ValueError(f"crop {crop} falls outside the {image.width}×{image.height} image")
    part = image.convert("RGBA").crop((x, y, x + width, y + height))
    alpha = part.getchannel("A")
    if carve:
        alpha = ImageChops.subtract(alpha, features(part))
    canvas = Image.new("L", (SIZE, SIZE), 0)
    box = alpha.getbbox()
    if box:
        alpha = alpha.crop(box)
        side = max(alpha.size)
        square = Image.new("L", (side, side), 0)
        square.paste(alpha, ((side - alpha.width) // 2, (side - alpha.height) // 2))
        canvas.paste(square.resize((SIZE - 2 * MARGIN,) * 2, Image.LANCZOS), (MARGIN, MARGIN))
    icon = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    icon.putalpha(canvas)
    return icon


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("source", type=Path)
    p.add_argument("out", type=Path)
    p.add_argument("--frame", type=int, help="cut this frame of a sprite sheet first")
    p.add_argument("--side", type=int, default=288)
    p.add_argument("--columns", type=int, default=8)
    p.add_argument("--crop", type=int, nargs=4, required=True, metavar=("X", "Y", "W", "H"))
    p.add_argument("--carve", action="store_true", help="cut his eyes and smile out of the silhouette")
    args = p.parse_args()
    try:
        image = Image.open(args.source)
        if args.frame is not None:
            image = sheet_frame(image, args.frame, args.side, args.columns)
        silhouette(image, tuple(args.crop), args.carve).save(args.out)
    except (OSError, ValueError) as error:
        sys.exit(f"menubar_icon: {error}")


if __name__ == "__main__":
    main()
