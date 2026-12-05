import ast
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[1]


class PolishNames(unittest.TestCase):
    def test_paw_pad_sets_are_never_rebound(self):
        # polish() builds `pads` once: his paw-pad vertex sets that the palm clearance walks for
        # every held and release clip. A routine that rebinds the name for its own pinch pads
        # (Life_ChinRest and friends) left an array there, and the next held clip crashed the
        # full bake ("'numpy.ndarray' object has no attribute 'items'").
        tree = ast.parse((ROOT / "tools" / "polish.py").read_text())
        polish = next(node for node in ast.walk(tree) if isinstance(node, ast.FunctionDef) and node.name == "polish")
        bound = [node.lineno for node in ast.walk(polish)
                 if isinstance(node, ast.Name) and node.id == "pads" and isinstance(node.ctx, ast.Store)]
        self.assertEqual(len(bound), 1, f"pads is bound on lines {bound}")


if __name__ == "__main__":
    unittest.main()
