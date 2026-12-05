"""Blender close-ups of each gripping paw, from your view and from both sides — the check
After the Wind's weapon mounts rely on (every mount error there was caught by a render).

Usage: blender -b --python tools/grip_closeups.py -- <sign-review.glb> <out dir> <frame> <paws, e.g. RL>
Writes <out dir>/<paw>-<view>.png. The GLB is sign_preview.py's review file.
"""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

EYE, LOOK = Vector((-2.4, 1.28, 2.8)), Vector((0.0, 0.55, 0.0))   # the bake camera (glTF axes)


def gltf(v):
    """glTF (y up) -> Blender (z up)."""
    return Vector((v.x, -v.z, v.y))


def main(glb, out, frame, paws):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = 60
    bpy.ops.import_scene.gltf(filepath=glb)
    scene.frame_set(frame)
    arm = next(o for o in scene.objects if o.type == "ARMATURE")
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_cavity = True
    scene.render.resolution_x = scene.render.resolution_y = 420
    scene.render.film_transparent = False
    world = bpy.data.worlds.new("bg")
    world.color = (0.96, 0.94, 0.89)
    scene.world = world
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 0.34
    toward_you = gltf(EYE - LOOK)
    toward_you.z = 0
    toward_you.normalize()
    side = toward_you.cross(Vector((0, 0, 1)))
    for paw in paws:
        bone = arm.pose.bones["Wrist." + paw]
        centre = arm.matrix_world @ bone.head
        for view, direction in (("front", toward_you), ("left", -side), ("right", side)):
            cam.location = centre + direction * 2.0 + Vector((0, 0, 0.02))
            cam.rotation_euler = (centre - cam.location).to_track_quat("-Z", "Y").to_euler()
            scene.render.filepath = str(Path(out) / f"{paw}-{view}.png")
            bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    main(args[0], args[1], int(args[2]), args[3])
