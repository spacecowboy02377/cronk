"""Pose his skinned paw in the near wrist's own frame, for measuring grip sockets.

Replicates finger_rig.bind_hands: each digit's share of the wrist weight splits between a
knuckle joint and a tip joint that bend about fixed axes, so a socket measured here is
where the baked fingers actually close. Right paw only; the left mirrors x.
"""
from dataclasses import dataclass
import json
from pathlib import Path
import struct

import numpy as np

from finger_rig import DIGITS, influences, pad_masks


@dataclass(frozen=True)
class Paw:
    model: np.ndarray       # rest vertices, model space
    local: np.ndarray       # rest vertices in the R wrist's bind frame
    triangles: np.ndarray
    wrist: np.ndarray       # each vertex's Wrist.R weight
    lane: np.ndarray        # which digit a vertex follows
    free: np.ndarray        # how much of its wrist weight that digit takes
    distal: np.ndarray      # how much of that goes to the tip joint
    rotation: np.ndarray    # the wrist's bind rotation
    origin: np.ndarray      # the wrist's bind position


def _read_glb(path):
    raw = Path(path).read_bytes()
    size = struct.unpack_from("<I", raw, 12)[0]
    doc = json.loads(raw[20:20 + size])
    data = raw[28 + size:]

    def read(i):
        a = doc["accessors"][i]
        view = doc["bufferViews"][a["bufferView"]]
        start = view.get("byteOffset", 0) + a.get("byteOffset", 0)
        width = {"SCALAR": 1, "VEC3": 3, "VEC4": 4, "MAT4": 16}[a["type"]]
        kind = {5121: "B", 5123: "H", 5125: "I", 5126: "f"}[a["componentType"]]
        stride = view.get("byteStride", struct.calcsize("<" + kind * width))
        return np.array([struct.unpack_from("<" + kind * width, data, start + i * stride)
                         for i in range(a["count"])])
    return doc, read


def load_paw(example):
    """The near paw of the workshop example's croco.glb."""
    doc, read = _read_glb(Path(example) / "croco.glb")
    prim = doc["meshes"][0]["primitives"][0]
    model = read(prim["attributes"]["POSITION"])
    joints = read(prim["attributes"]["JOINTS_0"]).astype(int)
    weights = read(prim["attributes"]["WEIGHTS_0"])
    triangles = read(prim["indices"]).reshape(-1, 3).astype(int)
    skin = doc["skins"][0]
    names = [doc["nodes"][j]["name"] for j in skin["joints"]]
    k = names.index("Wrist.R")
    bind = np.linalg.inv(read(skin["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1)[k])
    rotation, origin = bind[:3, :3], bind[:3, 3]
    lane, free, distal = influences(model)
    return Paw(model=model, local=(model - origin) @ rotation, triangles=triangles,
               wrist=(weights * (joints == k)).sum(axis=1), lane=lane, free=free, distal=distal,
               rotation=rotation, origin=origin)


def _turn(axis, degrees):
    a = np.asarray(axis, float)
    a = a / np.linalg.norm(a)
    k = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]])
    t = np.radians(degrees)
    return np.eye(3) + np.sin(t) * k + (1 - np.cos(t)) * k @ k


def posed_paw(paw, pose):
    """Every vertex in the R wrist's frame with the fingers at `pose` (5 digits x
    proximal bend, distal bend in degrees, knuckle travel x, y, z in mm)."""
    pose = np.asarray(pose, float)
    v = paw.local
    out = v.copy()
    for digit, (knuckle, hinge, _, axes) in enumerate(DIGITS.values()):
        moved = paw.wrist * paw.free * (paw.lane == digit)
        if not moved.any():
            continue
        k, h = ((np.asarray(q) - paw.origin) @ paw.rotation for q in (knuckle, hinge))
        travel = pose[digit, 2:] * .001
        r0, r1 = _turn(axes[0], pose[digit, 0]), _turn(axes[1], pose[digit, 1])
        near = k + travel + (v - k) @ r0.T
        far = k + travel + r0 @ (h - k) + (v - h) @ (r0 @ r1).T
        out += moved[:, None] * ((1 - paw.distal)[:, None] * (near - v) + paw.distal[:, None] * (far - v))
    return out


def pad_faces(paw):
    """Triangles (vertex-id triples) of the five bearing pads, thumb to little finger."""
    return [paw.triangles[mask] for mask in pad_masks(paw.model, paw.triangles, "R")]


def pads(paw):
    """Vertex ids of the five bearing pads, thumb to little finger."""
    return [np.unique(faces) for faces in pad_faces(paw)]


def board_plane(paw):
    """The plane a board takes in his grip: (edge axis, face normal, inward), R wrist frame.

    The board slides into the C his fist closes round the pennant staff: its mid-plane runs
    along the staff through the staff's centre, its normal from the thumb's face to the
    fingers', and it reaches out of the grip (inward = axis x normal) away from his palm."""
    from broom_grip import AXIS
    from finger_rig import HANDLE_POSES, HANDLE_SOCKET
    from prop_contacts import shaft_distance
    posed = posed_paw(paw, HANDLE_POSES["Life_Patrol"])
    bearings = []
    for faces in pad_faces(paw):
        offset = posed[faces] - HANDLE_SOCKET
        distance, normal = shaft_distance(offset - (offset @ AXIS)[..., None] * AXIS, AXIS)
        bearings.append(normal[np.argmin(distance)])
    normal = np.mean(bearings[1:], axis=0) - bearings[0]
    normal -= AXIS * (normal @ AXIS)
    normal /= np.linalg.norm(normal)
    axis = AXIS.copy()
    inward = np.cross(axis, normal)
    if (posed[paw.wrist > 0.5] - HANDLE_SOCKET).mean(axis=0) @ inward > 0:
        axis, inward = -axis, -inward
    return axis, normal, inward


def edge_socket(paw, pose, axis, normal, through):
    """The board-edge socket for `pose`, with the board's mid-plane through `through` along
    `axis` (normal from the thumb's face to the fingers'): (point, axis, normal), R wrist frame.
    The point is on the mid-plane where the board's edge meets the crook of his paw."""
    from sign_acting import BOARD_T
    inward = np.cross(axis, normal)
    offset = posed_paw(paw, pose) - through
    # Pads resting on a face (within half a millimetre) touch the board; only flesh deeper
    # inside the cardboard's thickness stops it.
    slab = (paw.wrist > 0.05) & (np.abs(offset @ normal) < BOARD_T / 2 - 0.0005) & (np.abs(offset @ axis) < 0.08)
    edge = (offset[slab] @ inward).max() + 0.0005 if slab.any() else -0.03
    point = through + inward * max(edge, -0.03)
    return point - axis * ((point - through) @ axis), axis, normal
