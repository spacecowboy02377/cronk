#!/bin/sh
set -eu
# Pass the "example" folder from the Creature Animation Workshop.
root=$(cd "$(dirname "$0")/.." && pwd)
source_dir=$(cd "${1:?Pass the workshop example directory}" && pwd)
stage=$(mktemp -d)
cp "$root/tools/bake/project.godot" "$root/tools/bake/bake.gd" "$stage/"
cp "$root/tools/bake/bake_props.gd" "$root/tools/bake/prop_models.gd" "$root/tools/bake/prop_performance.gd" "$stage/"
python3 -B "$root/tools/bake/prop_textures.py" "$stage/paint"
cp "$source_dir/../scripts/belly_jiggle.gd" "$source_dir/../scripts/belly_jiggle.gdshader" "$stage/"
python3 -B "$root/tools/desk_actions.py" "$source_dir" "$stage/desktop.glb"
clang -O3 -dynamiclib "$root/tools/surface.c" -o "$stage/surface.dylib"
python3 -B "$root/tools/polish.py" "$stage/desktop.glb" "$root/art" "$stage/surface.dylib" "$source_dir/croco.jiggle.json"
CROCO_JIGGLE_PROOF="$stage/rendered-spring.json" godot --path "$stage" --position 0,0 --rendering-method gl_compatibility --disable-vsync --quit-after 16000 --script res://bake.gd -- "$source_dir" "$root/art" "$stage/desktop.glb"
mkdir -p "$stage/plates"
godot --path "$stage" --position 0,0 --rendering-method gl_compatibility --disable-vsync --quit-after 25000 --script res://bake_props.gd -- "$source_dir" "$stage/plates" "$stage/desktop.glb"
python3 -B "$root/tools/pack_props.py" "$stage/plates" "$root/art" --anchors "$stage/desktop.props.json"

python3 -B "$root/tools/check_living_export.py" "$stage/desktop.glb" "$stage/rendered-spring.json" "$stage/surface.dylib" "$root/art" "$stage/plates"
