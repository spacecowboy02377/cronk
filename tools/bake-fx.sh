#!/bin/sh
set -eu
# Bake the app's flipbook effects (the dust poof) into art/fx. Needs only Godot, not the workshop rig.
root=$(cd "$(dirname "$0")/.." && pwd)
stage=$(mktemp -d)
cp "$root/tools/bake/project.godot" "$root/tools/bake/bake_fx.gd" "$stage/"
godot --path "$stage" --position 0,0 --rendering-method gl_compatibility --disable-vsync --quit-after 4000 \
    --script res://bake_fx.gd -- "$root/art/fx"
test -s "$root/art/fx/Poof.webp" && test -s "$root/art/fx/poof.json"
