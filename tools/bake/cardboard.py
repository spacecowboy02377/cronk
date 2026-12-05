"""Croco's hand-cut sign, shared by the prop bake and the workshop GLB."""
import json
import math
from pathlib import Path
import struct

import numpy as np


# Clockwise on the painted face, with (0, 0) at its top left. The lower edge
# follows the exposed flutes at u=.68–.82. Keep the middle of each grip edge.
OUTLINE = (
    (.019, .013), (.052, .002), (.18, .012), (.29, .004), (.43, .001),
    (.59, .014), (.71, .006), (.805, .010), (.847, .023), (.885, .012),
    (.955, .005), (.974, .018), (.991, .064), (.997, .116),
    (.989, .199), (.999, .269), (.996, .446), (1., .50), (.995, .695),
    (.987, .771), (.994, .826), (.995, .919), (.986, .964), (.965, .985),
    (.878, .992), (.823, .981), (.815, .963), (.801, .984),
    (.784, .989), (.776, .972), (.764, .986), (.744, .991), (.730, .973),
    (.716, .985), (.699, .982), (.688, .966), (.677, .977), (.657, .991),
    (.550, .998), (.50, 1.), (.384, .988), (.266, .995), (.152, .981),
    (.066, .992), (.032, .983), (.011, .956), (.003, .916), (.006, .745),
    (.014, .677), (.003, .612), (0., .50), (.007, .357), (.004, .205),
    (.010, .146), (.004, .103), (.007, .055),
)


def add_view(doc, binary, data, target=None):
    binary.extend(b"\0" * (-len(binary) % 4))
    view = dict(buffer=0, byteOffset=len(binary), byteLength=len(data))
    if target:
        view["target"] = target
    binary.extend(data)
    doc["bufferViews"].append(view)
    return len(doc["bufferViews"]) - 1


def add(doc, binary, array, kind, component, target=None, bounds=False):
    view = add_view(doc, binary, array.tobytes(), target)
    accessor = dict(bufferView=view, componentType=component, type=kind, count=len(array))
    if bounds:
        accessor["min"] = array.min(axis=0).tolist() if array.ndim > 1 else [float(array.min())]
        accessor["max"] = array.max(axis=0).tolist() if array.ndim > 1 else [float(array.max())]
    doc["accessors"].append(accessor)
    return len(doc["accessors"]) - 1


def write_glb(path, doc, binary):
    binary.extend(b"\0" * (-len(binary) % 4))
    doc["buffers"][0]["byteLength"] = len(binary)
    js = json.dumps(doc, separators=(",", ":")).encode()
    js += b" " * (-len(js) % 4)
    Path(path).write_bytes(struct.pack("<4sII", b"glTF", 2, 28 + len(js) + len(binary)) +
                           struct.pack("<I4s", len(js), b"JSON") + js +
                           struct.pack("<I4s", len(binary), b"BIN\0") + binary)


def append_board(doc, binary):
    positions, normals, uvs, indices = [], [], [], []

    def vertex(uv, z, normal):
        u, v = uv
        positions.append((u - .5, .5 - v, z))
        normals.append(normal)
        uvs.append(uv)

    # Fan from above the torn edge, where every flute is visible to the fan.
    # The face UVs still span the original rectangle used for the handwriting.
    for z in (.5, -.5):
        centre = len(positions)
        vertex((.70, .5), z, (0, 0, 2 * z))
        for i, uv in enumerate(OUTLINE):
            vertex(uv, z, (0, 0, 2 * z))
            a, b = centre + 1 + i, centre + 1 + (i + 1) % len(OUTLINE)
            indices.extend((centre, b, a) if z > 0 else (centre, a, b))

    # Split the side normals at each cut so the board has a lit rim when turned.
    for a, b in zip(OUTLINE, OUTLINE[1:] + OUTLINE[:1]):
        nx, ny = b[1] - a[1], b[0] - a[0]
        length = math.hypot(nx, ny)
        normal = (nx / length, ny / length, 0)
        start = len(positions)
        for uv, z in ((a, .5), (b, .5), (b, -.5), (a, -.5)):
            vertex(uv, z, normal)
        indices.extend(start + i for i in (0, 1, 2, 0, 2, 3))

    paint = (Path(__file__).parent / "textures/sign_cardboard.png").read_bytes()
    view = add_view(doc, binary, paint)
    doc.setdefault("images", []).append(dict(bufferView=view, mimeType="image/png"))
    doc.setdefault("textures", []).append(dict(source=len(doc["images"]) - 1))
    doc.setdefault("materials", []).append(dict(name="Painted cardboard", pbrMetallicRoughness=dict(
        baseColorTexture=dict(index=len(doc["textures"]) - 1), metallicFactor=0, roughnessFactor=.92)))
    attributes = dict(POSITION=add(doc, binary, np.asarray(positions, "<f4"), "VEC3", 5126, 34962, True),
                      NORMAL=add(doc, binary, np.asarray(normals, "<f4"), "VEC3", 5126, 34962),
                      TEXCOORD_0=add(doc, binary, np.asarray(uvs, "<f4"), "VEC2", 5126, 34962))
    primitive = dict(attributes=attributes, material=len(doc["materials"]) - 1,
                     indices=add(doc, binary, np.asarray(indices, "<u2"), "SCALAR", 5123, 34963))
    doc["meshes"].append(dict(name="Sign_Board", primitives=[primitive]))
    return len(doc["meshes"]) - 1


def write_board(path):
    doc = dict(asset=dict(version="2.0"), buffers=[{}], bufferViews=[], accessors=[], meshes=[],
               nodes=[dict(mesh=0)], scenes=[dict(nodes=[0])], scene=0)
    binary = bytearray()
    append_board(doc, binary)
    write_glb(path, doc, binary)
