#!/bin/sh
set -eu
# Render still poses of Cronk for his app icon (the shots in tools/icon_shots.json), 1024 px each.
# Usage: sh tools/bake-icon.sh EXAMPLE OUT_DIR [STAGE]
#   EXAMPLE  the Creature Animation Workshop's "example" folder, read only: its croco.jiggle.json
#            drives his belly.
#   STAGE    optional: a folder an earlier tools/bake-art.sh run staged (desktop.glb, project.godot,
#            belly_jiggle.gd). Without it, the stage is built from EXAMPLE the way bake-art.sh does.
# Then compose the renders with tools/app_icon.py.
root=$(cd "$(dirname "$0")/.." && pwd)
source_dir=$(cd "${1:?Pass the workshop example directory}" && pwd)
mkdir -p "${2:?Pass the output directory}"
out=$(cd "$2" && pwd)
if [ -n "${3:-}" ]; then
    stage=$(cd "$3" && pwd)
    if [ ! -f "$stage/desktop.glb" ] || [ ! -f "$stage/project.godot" ]; then
        echo "bake-icon: $stage has no desktop.glb and project.godot from an earlier bake" >&2
        exit 1
    fi
else
    stage=$(mktemp -d)
    cp "$root/tools/bake/project.godot" "$stage/"
    cp "$source_dir/../scripts/belly_jiggle.gd" "$source_dir/../scripts/belly_jiggle.gdshader" "$stage/"
    python3 -B "$root/tools/desk_actions.py" "$source_dir" "$stage/desktop.glb"
    clang -O3 -dynamiclib "$root/tools/surface.c" -o "$stage/surface.dylib"
    ditto "$root/art" "$stage/art"   # polish.py gets a copy, so the icon bake never writes into art/
    python3 -B "$root/tools/polish.py" "$stage/desktop.glb" "$stage/art" "$stage/surface.dylib" "$source_dir/croco.jiggle.json"
fi
cp "$root/tools/bake/bake_icon.gd" "$stage/"
godot --path "$stage" --position 0,0 --rendering-method gl_compatibility --disable-vsync --quit-after 6000 \
    --script res://bake_icon.gd -- "$source_dir" "$out" "$stage/desktop.glb" "$root/tools/icon_shots.json"
