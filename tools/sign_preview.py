"""Add an animated cardboard board to a polished desktop GLB for the workshop review lab.

The lab only shows nodes inside the GLB, while the app's board is a Godot prop baked
separately. This writes a review copy where the painted sign follows the exported
corners of every sign clip, so Walter can review body and board together.

Usage: python3 tools/sign_preview.py desktop.glb desktop.props.json sign-review.glb
"""
import json
from pathlib import Path
import struct
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from bake.cardboard import add, append_board, write_glb
from sign_acting import BOARD_T, SIGN_CLIPS, STICK_R  # noqa: E402

SCALE = 1.42 / 194          # plate points -> world units
TARGET = np.array([0.0, 0.55, 0.0])
EYE = np.array([-2.4, 1.28, 2.8])


def camera_axes():
    back = EYE - TARGET
    back /= np.linalg.norm(back)
    right = np.cross([0.0, 1.0, 0.0], back)
    right /= np.linalg.norm(right)
    return np.column_stack([right, np.cross(back, right), back])


def plate_to_world(points):
    """Inverse of the bake's plate space: x right, y up, z towards the camera, origin at 97,97."""
    return TARGET + (np.asarray(points) - [97.0, 97.0, 0.0]) @ camera_axes().T * SCALE


def board_trs(row):
    """One props.json row -> translation, rotation quaternion (xyzw), scale of a unit box."""
    values = np.asarray(row, dtype=float).reshape(-1, 3)
    tl, tr, br, bl = plate_to_world(values[7:11])
    visible = values[11][0] > 0.5
    x, y = tr - tl, tl - bl
    width, height = np.linalg.norm(x), np.linalg.norm(y)
    x, y = x / width, y / height
    z = np.cross(x, y)
    centre = (tl + br) * 0.5 - z * BOARD_T * 0.5
    scale = np.array([width, height, BOARD_T]) if visible else np.zeros(3)
    return centre, quaternion(np.column_stack([x, y, z])), scale


def stick_trs(row):
    """The picket stick behind the board (as prop_performance.gd builds it): a box from the
    board's middle down past his paw, or nothing when the board has no stick."""
    values = np.asarray(row, dtype=float).reshape(-1, 3)
    tl, tr, br, bl = plate_to_world(values[7:11])
    x, y = (tr - tl) / np.linalg.norm(tr - tl), (tl - bl) / np.linalg.norm(tl - bl)
    z = np.cross(x, y)
    below = values[12][0] * SCALE if len(values) > 12 else 58 * SCALE
    foot = (bl + br) * 0.5 - z * (BOARD_T + STICK_R)
    top = foot + y * np.linalg.norm(tl - bl) * 0.5
    shown = values[11][0] > 0.5 and values[11][1] > 0.5
    scale = np.array([2 * STICK_R, np.linalg.norm(tl - bl) * 0.5 + below, 2 * STICK_R]) if shown else np.zeros(3)
    return (top + foot - y * below) * 0.5, quaternion(np.column_stack([x, y, z])), scale


def quaternion(m):
    """Rotation matrix -> unit quaternion (x, y, z, w), stable for any rotation."""
    trace = m[0, 0] + m[1, 1] + m[2, 2]
    if trace > 0:
        s = 2 * np.sqrt(1 + trace)
        q = [(m[2, 1] - m[1, 2]) / s, (m[0, 2] - m[2, 0]) / s, (m[1, 0] - m[0, 1]) / s, s / 4]
    else:
        i = int(np.argmax([m[0, 0], m[1, 1], m[2, 2]]))
        j, k = (i + 1) % 3, (i + 2) % 3
        s = 2 * np.sqrt(1 + m[i, i] - m[j, j] - m[k, k])
        q = [0.0, 0.0, 0.0, (m[k, j] - m[j, k]) / s]
        q[i] = s / 4
        q[j] = (m[j, i] + m[i, j]) / s
        q[k] = (m[k, i] + m[i, k]) / s
    q = np.array(q)
    return q / np.linalg.norm(q)


def unit_box():
    faces = [((1, 0, 0), (0, 1, 0)), ((-1, 0, 0), (0, 1, 0)), ((0, 1, 0), (0, 0, 1)),
             ((0, -1, 0), (0, 0, 1)), ((0, 0, 1), (0, 1, 0)), ((0, 0, -1), (0, 1, 0))]
    positions, normals, indices = [], [], []
    for n, u in faces:
        n, u = np.array(n, float), np.array(u, float)
        v = np.cross(n, u)
        base = len(positions)
        for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            positions.append(0.5 * (n + a * u + b * v))
            normals.append(n)
        indices += [base, base + 1, base + 2, base, base + 2, base + 3]
    return np.array(positions, "<f4"), np.array(normals, "<f4"), np.array(indices, "<u2")


def read_glb(path):
    data = Path(path).read_bytes()
    length = struct.unpack_from("<I", data, 12)[0]
    doc = json.loads(data[20:20 + length])
    binary = bytearray(data[20 + length + 8:])
    return doc, binary


def main(glb, props, output):
    doc, binary = read_glb(glb)
    anchors = json.loads(Path(props).read_text())
    board_mesh = append_board(doc, binary)
    positions, normals, indices = unit_box()
    doc.setdefault("materials", []).append(dict(name="Sign stick", pbrMetallicRoughness=dict(
        baseColorFactor=[0.89, 0.77, 0.56, 1.0], metallicFactor=0.0, roughnessFactor=0.92)))
    primitive = dict(attributes=dict(POSITION=add(doc, binary, positions, "VEC3", 5126, 34962, True),
                                     NORMAL=add(doc, binary, normals, "VEC3", 5126, 34962)),
                     indices=add(doc, binary, indices, "SCALAR", 5123, 34963),
                     material=len(doc["materials"]) - 1)
    doc["meshes"].append(dict(name="Sign_Stick", primitives=[primitive]))
    props = {}
    for name, mesh, place in (("Sign_Board", board_mesh, board_trs),
                              ("Sign_Stick", len(doc["meshes"]) - 1, stick_trs)):
        doc["nodes"].append(dict(name=name, mesh=mesh, scale=[0, 0, 0]))
        props[len(doc["nodes"]) - 1] = place
        doc["scenes"][doc.get("scene", 0)]["nodes"].append(len(doc["nodes"]) - 1)
    found = 0
    for clip in doc["animations"]:
        rows = anchors.get(clip["name"])
        if clip["name"] not in SIGN_CLIPS or not rows:
            continue
        found += 1
        time = add(doc, binary, np.arange(len(rows), dtype="<f4") / 60, "SCALAR", 5126, bounds=True)
        for node, place in props.items():
            trs = [place(row) for row in rows]
            for path, values, kind in (("translation", [t for t, _, _ in trs], "VEC3"),
                                       ("rotation", [q for _, q, _ in trs], "VEC4"),
                                       ("scale", [s for _, _, s in trs], "VEC3")):
                output_accessor = add(doc, binary, np.asarray(values, "<f4"), kind, 5126)
                clip["samplers"].append(dict(input=time, output=output_accessor, interpolation="LINEAR"))
                clip["channels"].append(dict(sampler=len(clip["samplers"]) - 1, target=dict(node=node, path=path)))
    if not found:
        raise SystemExit("No sign clips with board anchors were found; run polish.py with them first.")
    # Keep only the sign clips so the lab's clip list opens straight onto them.
    doc["animations"] = [clip for clip in doc["animations"] if clip["name"] in SIGN_CLIPS]
    doc["animations"].sort(key=lambda clip: SIGN_CLIPS.index(clip["name"]))
    write_glb(output, doc, binary)
    print(f"Wrote {output} with the board on {found} sign clip(s).")


if __name__ == "__main__":
    if len(sys.argv) != 4:
        raise SystemExit(__doc__)
    main(*sys.argv[1:])
