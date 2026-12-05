"""Recover straight alpha from paired renders and pack trimmed frames for Core Graphics."""
import argparse
import json
from pathlib import Path
import shutil

import numpy as np
from PIL import Image

SIDE, BODY, COLS, WIDTH = 384, 288, 8, 1024


def cut(black, white, opacity):
    # The median is robust to a one-code-value mismatch at a coloured edge.
    black = np.asarray(black, dtype=np.int16)
    difference = np.asarray(white, dtype=np.int16) - black
    alpha = np.clip(255 - np.median(difference, axis=2), 0, 255)
    rgb = np.clip(black * (255.0 / np.maximum(alpha, 1))[:, :, None], 0, 255)
    alpha[alpha < 4] = 0
    return Image.fromarray(np.dstack((rgb, alpha * opacity)).round().astype(np.uint8))


def pack(plates, output, name, frames):
    opacity = json.loads((plates / (name + ".json")).read_text())
    if len(opacity) != frames:
        raise ValueError(f"{name}: expected {frames} frames, found {len(opacity)}")
    rows, tiles = [], []
    x = y = height = 0
    with Image.open(plates / (name + ".black.png")) as black, Image.open(plates / (name + ".white.png")) as white:
        expected = COLS * SIDE, (frames + COLS - 1) // COLS * SIDE
        if black.size != expected or white.size != expected:
            raise ValueError(f"{name}: invalid sheet dimensions")
        for i, fade in enumerate(opacity):
            left, top = SIDE * (i % COLS), SIDE * (i // COLS)
            box = (left, top, left + SIDE, top + SIDE)
            tile = cut(black.crop(box), white.crop(box), fade)
            bounds = tile.getchannel("A").getbbox()
            if not bounds:
                rows.append([0] * 6)
                continue
            if min(bounds[:2]) == 0 or max(bounds[2:]) == SIDE:
                raise ValueError(f"{name} frame {i}: geometry reaches the overscan border {bounds}")
            tile = tile.crop(bounds)
            w, h = tile.size
            if x + w > WIDTH:
                x, y, height = 0, y + height + 1, 0
            tiles.append((tile, (x, y)))
            margin = (SIDE - BODY) // 2
            rows.append([x, y, w, h, bounds[0] - margin, bounds[1] - margin])
            x += w + 1
            height = max(height, h)
    if not tiles:
        raise ValueError(f"{name}: the accessory never appeared")
    sheet = Image.new("RGBA", (WIDTH, y + height))
    for tile, origin in tiles:
        sheet.paste(tile, origin)
    sheet.save(output / (name + ".webp"), lossless=True, method=3)
    print(f"{name}: {frames} frames, {len(tiles)} visible", flush=True)
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("plates", type=Path)
    parser.add_argument("art", type=Path)
    parser.add_argument("names", nargs="*")
    parser.add_argument("--anchors", type=Path,
                        help="Require a completed render for every authored take in this bake")
    args = parser.parse_args()
    output = args.art / "props"
    output.mkdir(exist_ok=True, parents=True)
    path = output / "index.json"
    index = json.loads(path.read_text()) if path.exists() else {}
    clips = json.loads((args.art / "clips.json").read_text())
    names = args.names or sorted(file.stem for pattern in ("Life_*.json", "Calm_*.json") for file in args.plates.glob(pattern))
    if args.anchors:
        expected = set(json.loads(args.anchors.read_text()))
        if expected != set(names):
            raise ValueError(f"Accessory bake differs from authored takes: {sorted(expected ^ set(names))}")
    for name in names:
        index[name] = pack(args.plates, output, name, clips[name]["frames"])
    path.write_text(json.dumps(index, separators=(",", ":"), sort_keys=True))
    berry = args.plates / "berry.png"
    if berry.exists():
        shutil.copyfile(berry, output / "berry.png")


if __name__ == "__main__":
    main()
