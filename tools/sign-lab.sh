#!/bin/sh
# Fast review loop for the sign clips: author, polish and add the board for the workshop lab.
# Usage: sh tools/sign-lab.sh <workshop example dir> [comma-separated sign clips]
# Writes .build/sign-lab/sign-review.glb without touching the shipped art.
set -eu
root=$(cd "$(dirname "$0")/.." && pwd)
source_dir=$(cd "${1:?Pass the workshop example directory}" && pwd)
clips=${2:-Life_SignWrite,Life_SignHold,Life_SignSetDown,Life_SignPoint,Life_SignMarch,Life_SignDone,Life_SignPutAway}
lab="$root/.build/sign-lab"
mkdir -p "$lab/art"
cp "$root/art/clips.json" "$lab/art/clips.json"
python3 -B "$root/tools/desk_actions.py" "$source_dir" "$lab/desktop.glb"
clang -O3 -dynamiclib "$root/tools/surface.c" -o "$lab/surface.dylib"
CROCO_CLIPS="$clips" SIGN_LAB_REPORT="$lab/report.json" python3 -B "$root/tools/polish.py" "$lab/desktop.glb" "$lab/art" "$lab/surface.dylib" "$source_dir/croco.jiggle.json"
python3 -B "$root/tools/sign_report.py" "$lab/report.json"
python3 -B "$root/tools/sign_preview.py" "$lab/desktop.glb" "$lab/desktop.props.json" "$lab/sign-review.glb"
cat <<EOF

Review file: $lab/sign-review.glb
In the workshop lab: open $(dirname "$source_dir")/project.godot, press F5,
load sign-review.glb in A, pick the clip, and turn on Auto-reload.
Re-running this script refreshes the lab.
EOF
