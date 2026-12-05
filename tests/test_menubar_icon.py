"""Cronk's menu bar silhouette: black, with his alpha, square, with a clear margin."""
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
TOOL = ROOT / "tools/menubar_icon.py"
try:
    from PIL import Image, ImageDraw
except ImportError:  # Apple's /usr/bin/python3 has no Pillow; Homebrew's python3 does
    Image = None


@unittest.skipUnless(Image, "needs Pillow")
class MenuBarIconTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.dir = Path(self.folder.name)

    def tearDown(self):
        self.folder.cleanup()

    def run_tool(self, source, *extra):
        out = self.dir / "icon.png"
        result = subprocess.run([sys.executable, "-B", str(TOOL), str(source), str(out), *map(str, extra)],
                                capture_output=True, text=True)
        return result, out

    def cut(self, source, *extra):
        result, out = self.run_tool(source, *extra)
        self.assertEqual(result.returncode, 0, result.stderr)
        return Image.open(out).convert("RGBA")

    def test_silhouette_is_black_with_source_alpha(self):
        source = Image.new("RGBA", (100, 60), (0, 0, 0, 0))
        ImageDraw.Draw(source).ellipse((10, 5, 90, 55), fill=(220, 30, 30, 255))
        path = self.dir / "source.png"
        source.save(path)
        icon = self.cut(path, "--crop", 0, 0, 100, 60)
        self.assertEqual(icon.size, (36, 36))
        pixels = icon.load()
        self.assertTrue(all(pixels[x, y][:3] == (0, 0, 0) for x in range(36) for y in range(36)))
        self.assertGreater(pixels[18, 18][3], 200)
        border = [(x, y) for x in range(36) for y in range(36) if min(x, y, 35 - x, 35 - y) < 2]
        self.assertTrue(all(pixels[p][3] == 0 for p in border))

    def test_crop_from_sheet_frame(self):
        sheet = Image.new("RGBA", (100, 50), (0, 0, 0, 0))
        ImageDraw.Draw(sheet).rectangle((60, 10, 90, 40), fill=(40, 160, 40, 255))
        path = self.dir / "sheet.webp"
        sheet.save(path, lossless=True)
        filled = self.cut(path, "--frame", 1, "--side", 50, "--columns", 2, "--crop", 0, 0, 50, 50)
        self.assertGreater(filled.getchannel("A").getextrema()[1], 0)
        empty = self.cut(path, "--frame", 0, "--side", 50, "--columns", 2, "--crop", 0, 0, 50, 50)
        self.assertEqual(empty.getchannel("A").getextrema()[1], 0)

    def test_carve_cuts_his_eye_and_smile_out(self):
        source = Image.new("RGBA", (40, 40), (0, 0, 0, 0))
        draw = ImageDraw.Draw(source)
        draw.rectangle((0, 0, 39, 39), fill=(110, 150, 80, 255))   # green skin
        draw.rectangle((0, 18, 39, 21), fill=(210, 60, 40, 255))   # the smile
        draw.rectangle((8, 6, 11, 9), fill=(30, 20, 15, 255))      # an eye
        path = self.dir / "face.png"
        source.save(path)
        plain = self.cut(path, "--crop", 0, 0, 40, 40).getchannel("A")
        carved = self.cut(path, "--crop", 0, 0, 40, 40, "--carve").getchannel("A")
        self.assertGreater(plain.getpixel((18, 18)), 200)   # the smile row, uncarved
        self.assertLess(carved.getpixel((18, 18)), 60)      # carved out
        self.assertLess(carved.getpixel((10, 8)), 120)      # the eye, carved
        self.assertGreater(carved.getpixel((28, 8)), 200)   # plain skin stays

    def test_bad_sheet_layout_fails_clearly(self):
        path = self.dir / "sheet.png"
        Image.new("RGBA", (100, 50), (0, 0, 0, 255)).save(path)
        result, out = self.run_tool(path, "--frame", 0, "--side", 50, "--columns", 0, "--crop", 0, 0, 10, 10)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("menubar_icon:", result.stderr)
        self.assertNotIn("Traceback", result.stderr)
        self.assertFalse(out.exists())

    def test_unwritable_output_fails_clearly(self):
        path = self.dir / "head.png"
        Image.new("RGBA", (20, 20), (0, 0, 0, 255)).save(path)
        out = self.dir / "no such folder" / "icon.png"
        result = subprocess.run([sys.executable, "-B", str(TOOL), str(path), str(out), *map(str, ("--crop", 0, 0, 20, 20))],
                                capture_output=True, text=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("menubar_icon:", result.stderr)
        self.assertNotIn("Traceback", result.stderr)

    def test_crop_outside_the_image_fails_clearly(self):
        path = self.dir / "small.png"
        Image.new("RGBA", (20, 20), (0, 0, 0, 255)).save(path)
        result, out = self.run_tool(path, "--crop", 10, 10, 20, 20)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("outside", result.stderr)
        self.assertFalse(out.exists())


if __name__ == "__main__":
    unittest.main()
