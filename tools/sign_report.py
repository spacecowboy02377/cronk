"""Summarise the sign lab's per-frame board numbers (written by polish.py with SIGN_LAB_REPORT).

Usage: python3 tools/sign_report.py .build/sign-lab/report.json
"""
import json
import sys


def summary(name, frames):
    shown = [f for f in frames if f["visible"]]
    if not shown:
        return f"{name}: board never out"
    clear = [f["clear"] for f in shown if f["clear"] is not None]
    paws = [max(g for g in f["paws"] if g is not None) for f in shown if any(g is not None for g in f["paws"])]
    worst = min(range(len(frames)), key=lambda i: frames[i]["clear"] if frames[i]["visible"] and frames[i]["clear"] is not None else 1e9)
    return (f"{name}: belly clearance min {min(clear) if clear else 'n/a'} pt at frame {worst} (negative cuts) | "
            f"worst paw gap {max(paws):.1f} pt | facing {min(f['facing'] for f in shown):.0f}-{max(f['facing'] for f in shown):.0f} deg "
            f"from the viewer | top edge vs lip {min(f['top_vs_lip'] for f in shown):.0f}..{max(f['top_vs_lip'] for f in shown):.0f} pt | "
            f"board spans x {min(f['left'] for f in shown):.0f}..{max(f['right'] for f in shown):.0f}, top {max(f['top'] for f in shown):.0f} (plate 0..194)"
            + stick(shown))


def stick(shown):
    sticks = [f for f in shown if f.get("stick_clear") is not None]
    if not sticks:
        return ""
    return (f" | stick clears his body by {min(f['stick_clear'] for f in sticks):.1f} pt, leans "
            f"{min(f['lean'] for f in sticks):.0f}..{max(f['lean'] for f in sticks):.0f} deg (+ = top to your left)")


if __name__ == "__main__":
    for clip, rows in json.load(open(sys.argv[1])).items():
        print(summary(clip, rows))
