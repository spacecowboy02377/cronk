"""Cronk's app icon: a rig render placed on Apple's macOS icon layout, and its iconset sizes."""
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
TOOL = ROOT / "tools/app_icon.py"
try:
    from PIL import Image
except ImportError:  # Apple's /usr/bin/python3 has no Pillow; Homebrew's python3 does
    Image = None

ICONSET = {"icon_16x16.png": 16, "icon_16x16@2x.png": 32, "icon_32x32.png": 32, "icon_32x32@2x.png": 64,
           "icon_128x128.png": 128, "icon_128x128@2x.png": 256, "icon_256x256.png": 256,
           "icon_256x256@2x.png": 512, "icon_512x512.png": 512, "icon_512x512@2x.png": 1024}


@unittest.skipUnless(Image, "needs Pillow")
class AppIconTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.dir = Path(self.folder.name)
        self.render = self.dir / "render.png"
        Image.new("RGBA", (512, 512), (40, 160, 40, 255)).save(self.render)

    def tearDown(self):
        self.folder.cleanup()

    def compose(self, *extra):
        out = self.dir / "icon.png"
        result = subprocess.run([sys.executable, "-B", str(TOOL), str(self.render), str(out),
                                 "--top", "#e3f1d0", "--bottom", "#c9e2b0", *map(str, extra)],
                                capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        return Image.open(out).convert("RGBA")

    def test_icon_layout(self):
        icon = self.compose()
        self.assertEqual(icon.size, (1024, 1024))
        self.assertEqual(icon.getpixel((20, 20))[3], 0)          # outside the body: clear
        self.assertLess(icon.getpixel((110, 110))[3], 10)        # outside the rounded corner: at most the faint shadow
        self.assertEqual(icon.getpixel((512, 512)), (40, 160, 40, 255))   # the render, in the middle
        self.assertEqual(icon.getpixel((512, 112))[3], 255)      # the body's top edge, opaque
        top, bottom = icon.getpixel((512, 104)), icon.getpixel((512, 918))
        self.assertGreater(sum(top[:3]), sum(bottom[:3]))        # the gradient runs light to darker

    def test_iconset_files(self):
        folder = self.dir / "Cronk.iconset"
        self.compose("--iconset", folder)
        self.assertEqual(sorted(p.name for p in folder.iterdir()), sorted(ICONSET))
        for name, side in ICONSET.items():
            with Image.open(folder / name) as size:
                self.assertEqual(size.size, (side, side), name)

    def test_bad_colour_fails_clearly(self):
        out = self.dir / "bad.png"
        result = subprocess.run([sys.executable, "-B", str(TOOL), str(self.render), str(out), "--top", "green", "--bottom", "#c9e2b0"],
                                capture_output=True, text=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("colour", result.stderr)
        self.assertFalse(out.exists())


if __name__ == "__main__":
    unittest.main()
