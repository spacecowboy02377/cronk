"""Compose Cronk's app icon: a rig render placed on Apple's macOS icon layout.

The layout follows Apple's macOS app icon grid on a 1024 px canvas:
- an 824×824 rounded rectangle at (100, 100), corner radius 185;
- a vertical gradient from --top to --bottom;
- a soft drop shadow.

The render is scaled into --box (by default the body inset by 40 px) and clipped to the body.
--iconset writes the ten sizes macOS wants, and --icns also turns them into an .icns with iconutil.
Needs Pillow (Homebrew's python3).
"""
import argparse
from pathlib import Path
import re
import subprocess
import sys

from PIL import Image, ImageDraw, ImageFilter

CANVAS = 1024
BODY = (100, 100, 924, 924)
RADIUS = 185
INSET = 40
SHADOW_OFFSET, SHADOW_BLUR, SHADOW_ALPHA = 10, 24, 77   # 30% black, 10 px down, 24 px soft
ICONSET = [(16, 1), (16, 2), (32, 1), (32, 2), (128, 1), (128, 2), (256, 1), (256, 2), (512, 1), (512, 2)]


def colour(text):
    """An (r, g, b) from "#rrggbb"."""
    if not re.fullmatch(r"#[0-9a-fA-F]{6}", text):
        raise ValueError(f"colour {text!r} must look like #rrggbb")
    return tuple(int(text[i:i + 2], 16) for i in (1, 3, 5))


def body_mask():
    mask = Image.new("L", (CANVAS, CANVAS), 0)
    ImageDraw.Draw(mask).rounded_rectangle(BODY, RADIUS, fill=255)
    return mask


def drop_shadow(mask):
    shade = Image.new("L", (CANVAS, CANVAS), 0)
    shade.paste(mask.point(lambda v: v * SHADOW_ALPHA // 255), (0, SHADOW_OFFSET))
    shadow = Image.new("RGBA", (CANVAS, CANVAS), (0, 0, 0, 0))
    shadow.putalpha(shade.filter(ImageFilter.GaussianBlur(SHADOW_BLUR)))
    return shadow


def gradient(top, bottom):
    column = Image.new("RGBA", (1, CANVAS))
    for y in range(CANVAS):
        u = min(max((y - BODY[1]) / (BODY[3] - BODY[1]), 0.0), 1.0)
        column.putpixel((0, y), tuple(round(a + (b - a) * u) for a, b in zip(top, bottom)) + (255,))
    return column.resize((CANVAS, CANVAS))


def compose(render, top, bottom, box=None):
    """The 1024 px icon: shadow, then the gradient body with the render scaled into `box`, clipped."""
    x, y, w, h = box or (BODY[0] + INSET, BODY[1] + INSET, BODY[2] - BODY[0] - 2 * INSET, BODY[3] - BODY[1] - 2 * INSET)
    picture = render.convert("RGBA")
    scale = min(w / picture.width, h / picture.height)
    picture = picture.resize((max(1, round(picture.width * scale)), max(1, round(picture.height * scale))), Image.LANCZOS)
    face = gradient(top, bottom)
    face.alpha_composite(picture, (x + (w - picture.width) // 2, y + (h - picture.height) // 2))
    mask = body_mask()
    face.putalpha(mask)
    icon = drop_shadow(mask)
    icon.alpha_composite(face)
    return icon


def write_iconset(icon, folder):
    folder.mkdir(parents=True, exist_ok=True)
    for size, scale in ICONSET:
        name = f"icon_{size}x{size}{'@2x' if scale == 2 else ''}.png"
        icon.resize((size * scale,) * 2, Image.LANCZOS).save(folder / name)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("render", type=Path, help="a transparent PNG of him from tools/bake-icon.sh")
    p.add_argument("out", type=Path, help="the 1024 px icon PNG")
    p.add_argument("--top", required=True, help="gradient colour at the top, #rrggbb")
    p.add_argument("--bottom", required=True, help="gradient colour at the bottom, #rrggbb")
    p.add_argument("--box", type=int, nargs=4, metavar=("X", "Y", "W", "H"), help="where the render goes")
    p.add_argument("--iconset", type=Path, help="also write the ten iconset sizes here")
    p.add_argument("--icns", type=Path, help="with --iconset, also make this .icns with iconutil")
    args = p.parse_args()
    try:
        if args.icns and not args.iconset:
            raise ValueError("--icns needs --iconset")
        icon = compose(Image.open(args.render), colour(args.top), colour(args.bottom), tuple(args.box) if args.box else None)
        icon.save(args.out)
        if args.iconset:
            write_iconset(icon, args.iconset)
        if args.icns:
            subprocess.run(["iconutil", "-c", "icns", str(args.iconset), "-o", str(args.icns)], check=True)
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        sys.exit(f"app_icon: {error}")


if __name__ == "__main__":
    main()
