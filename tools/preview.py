"""Export Croco's desk loop and app icon from the actual animation frames."""
from pathlib import Path
import json
from PIL import Image, ImageDraw, ImageOps

root = Path(__file__).resolve().parents[1]
art = root / "art"
clips = json.loads((art / "clips.json").read_text())


def frames(name):
    sheet = Image.open(art / (name + ".webp"))
    spec = clips[name]
    size, cols = spec["side"], spec["columns"]
    for tick in range(round(spec["frames"] * 24 / spec["fps"])):
        i = min(spec["frames"]-1, round(tick * spec["fps"] / 24))
        x, y = i % cols * size, i // cols * size
        yield ImageOps.mirror(sheet.crop((x, y, x+size, y+size)))


def sprite_gif(image):
    view = Image.new("RGBA", (244, 268))
    # The grounding shadow is a solid dither-free tint at GIF's one-bit transparency.
    draw = ImageDraw.Draw(view)
    draw.ellipse((57, 242, 182, 253), fill=(157, 163, 137, 255))
    view.alpha_composite(image, (-22, -16))
    pal = view.convert("RGB").quantize(colors=255, method=Image.Quantize.MEDIANCUT)
    pal.paste(255, mask=view.getchannel("A").point(lambda a: 255 if a < 120 else 0))
    return pal


loop = [sprite_gif(frame) for name in ("Seated_Belly_Pat", "Stand_Up", "Snack_Nip_Catch", "Sit_Down")
        for frame in frames(name)]
(root / "preview").mkdir(exist_ok=True)
loop[0].save(root / "preview/Croco.gif", save_all=True, append_images=loop[1:], loop=0, disposal=2,
             transparency=255, optimize=False, duration=[40,40,40,40,50,40] * (len(loop)//6) + [40]*(len(loop)%6))
icon = Image.new("RGBA", (512, 512))
draw = ImageDraw.Draw(icon)
draw.rounded_rectangle((32, 32, 480, 480), radius=96, fill="#d9e8b9", outline="#889975", width=3)
draw.ellipse((126, 374, 391, 411), fill="#c1cf9f")
head = list(frames("Seated_Belly_Pat"))[14]
head = head.crop((31, 48, 256, 273)).resize((433, 433), Image.Resampling.LANCZOS)
icon.alpha_composite(head, (40, 27))
icon.save(art / "Croco.icns", format="ICNS")
