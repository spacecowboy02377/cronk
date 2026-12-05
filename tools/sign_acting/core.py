"""Croco's cardboard sign, shared parts: the board pose, its corners and grips, the vector helpers
and the tweening both arms and the board use. The clip families import from here.

Licensed CC BY-NC-SA 4.0 with the rest of Croco's acting (see LICENSES.md).
"""
from dataclasses import dataclass, replace
import math


SIGN_CLIPS = ("Life_SignWrite", "Life_SignHold", "Life_SignSetDown", "Life_SignPoint",
              "Life_SignMarch", "Life_SignDone", "Life_SignPutAway")   # the clips that carry the note

# World units, where the bake camera's 1.42 spans the 194-pt plate. Starting values,
# tuned in review so the main line stays readable at Classic size.
BOARD_W = 0.80
BOARD_H = 0.40
BOARD_T = 0.012
HOLD_GAP = 0.02  # air between his palms' front and the board's back
STICK_ABOVE = 0.10   # picket: from his grip to the board's bottom edge, along the stick
STICK_R = 1.45 * 1.42 / 194   # picket stick radius: the ring his fist closes (the pennant staff's)


@dataclass(frozen=True)
class BoardPose:
    grip: str            # "picket" (stick in one paw), "sides"/"bottom" (edges in both paws), "hinge"
                         # (far paw pinches the bottom edge, the board swung `tilt` about it), "top" (far
                         # paw pinches the top edge, the board hanging), "air" (tossed: centre at
                         # `offset`), "both", "R", "L"
    flip: float          # degrees about the board's vertical axis; 0 = front faces away from his chest
    tilt: float          # degrees about the board's horizontal axis; negative tips the top towards him
    lift: float          # world units along up
    offset: tuple        # world-space nudge of the board centre
    stick: bool          # the picket stick taped to the back (protest march)
    visible: bool        # whether the board is out at all
    push: float = 0.0    # world units along his facing, to clear the belly
    turn: float = 0.0    # picket: degrees the board turns about up from the way his hips face
    hand: str = "R"      # picket, hinge, top: the one paw holding it ("R" near, "L" far)
    reach: float = 0.0   # picket: extra stick length between his paw and the board
    inset: float = 0.0   # sides: how far below the top edge his paws hold; bottom: in from each corner;


# Clip -> board pose at a source beat (60 Hz authored frames). Real acting lands clip by clip.
POSES = {}
# Clip -> [(start_beat, end_beat, part)]; part 0 = main line, 1 = sub line, 2 = flourish.
INK = {}
# Clip -> beat -> whether his near fist holds the felt marker. A chunky marker as thick as the
# picket stick, clutched like a toddler's crayon: the felt tip MARKER_TIP out under his little
# finger along the fist's grip axis, the cap MARKER_CAP out past his thumb. (His forearm leaves
# the paw angled toward the thumb end, so a tip out that end bends his wrist ~105 deg to write
# upward and drives the cap into his forearm.)
MARKERS = {}
PAW_SHAPES = {}   # clip -> (side, beat) -> "fist", "point", "open" or None (the paw's other shapes)
MARKER_TIP = 12 * 1.42 / 194
# His arms may stretch up to 26 pt (OVERHEAD["stretch"], ~90 % of his 29 pt arm, approved by
# Walter 2026-12-01). At that stretch his shoulder skin reaches 3.8x / 5.0x its rest length at
# the 95th / 99th percentile, so sign clips get this shoulder allowance in the strain gate.
STRETCH_STRAIN = (4.0, 5.2)
# The same stretch pulls one armpit edge of his flank 85 mm past the gate's 1.6x spike limit in
# the overhead hold (94 mm in a landing squash) when measured from his rest pose, as Write must
# be; the hold itself passes only because its first frame is already overhead.
STRETCH_PEAK = 0.100   # metres of excess over 1.6x allowed for one edge (the gate's default 0.080)
MARKER_CAP = 6 * 1.42 / 194


def _vec(a):
    return tuple(float(v) for v in a)


def _add(*vs):
    return tuple(sum(c) for c in zip(*vs))


def _scale(v, s):
    return tuple(c * s for c in v)


def _dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def _cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def _unit(v):
    n = math.sqrt(_dot(v, v))
    if n < 1e-12:
        raise ValueError("degenerate board axis")
    return _scale(v, 1 / n)


def _rotate(v, axis, degrees):
    """Rodrigues rotation of v about a unit axis."""
    a = math.radians(degrees)
    c, s = math.cos(a), math.sin(a)
    return _add(_scale(v, c), _scale(_cross(axis, v), s), _scale(axis, _dot(axis, v) * (1 - c)))


def board_corners(pose, near, far, forward, up=(0.0, 1.0, 0.0), paw=None):
    """Front-face corners (TL, TR, BR, BL) seen from the front, in the space of the inputs.

    near/far are the two pinch pads (or the gripping wrist twice for one-hand grips); for a
    picket, near is the grip socket in the holding paw and far a point further up the stick,
    forward points out of his chest towards the viewer, up is world up.
    """
    near, far, forward, up = _vec(near), _vec(far), _unit(_vec(forward)), _unit(_vec(up))
    if pose.grip == "picket":
        # One paw closes around the stick at `near`; `far` is further along it. The stick runs
        # exactly along his fist's grip axis and the placard is mounted on it, turning about
        # the stick to face you as nearly as it can.
        level = _unit(_add(forward, _scale(up, -_dot(forward, up))))
        facing = _rotate(level, up, pose.turn)
        y = _unit(_add(far, _scale(near, -1)))
        if _dot(y, up) < 0:
            y = _scale(y, -1)
        normal = _unit(_add(facing, _scale(y, -_dot(facing, y))))
        x = _unit(_cross(y, normal))
        grip = near
        centre = _add(grip, _scale(y, STICK_ABOVE + pose.reach + BOARD_H / 2), _scale(normal, STICK_R + BOARD_T / 2))
        return _corners(pose, centre, x, y, normal, up)
    if pose.grip in ("sides", "bottom"):
        return _corners(pose, *_edge_frame(pose, near, far, forward, up), up)
    if pose.grip in ("hinge", "top") and paw is not None:
        return _corners(replace(pose, tilt=0.0), *_paw_frame(pose, far, paw, forward, up), up)
    if pose.grip == "hinge":
        return _corners(replace(pose, tilt=0.0), *_hinge_frame(pose, far, forward, up), up)
    if pose.grip == "top":
        return _corners(replace(pose, tilt=0.0), *_top_frame(pose, far, forward, up), up)
    if pose.grip == "air":
        level = _unit(_add(forward, _scale(up, -_dot(forward, up))))
        facing = _rotate(level, up, pose.turn)
        x = _cross(up, facing)
        return _corners(replace(pose, offset=(0.0, 0.0, 0.0)), _vec(pose.offset), x, up, facing, up)
    if pose.grip == "both":
        # Held between his paws, the board faces out along the perpendicular of the paw line,
        # so it turns when he turns his upper body to present it.
        centre = _scale(_add(near, far), 0.5)
        span = _add(far, _scale(near, -1))
        x = _unit(_add(span, _scale(up, -_dot(span, up))))
        facing = _unit(_cross(x, up))   # x right, y up, so x × up points at the viewer
        if _dot(facing, forward) < 0:
            facing = _scale(facing, -1)
            x = _scale(x, -1)
        forward = facing
        centre = _add(centre, _scale(forward, BOARD_T / 2 + HOLD_GAP))
    else:
        centre = near if pose.grip == "R" else far
        x = _unit(_cross(up, forward))
    normal = forward
    y = _unit(_cross(normal, x))
    return _corners(pose, centre, x, y, normal, up)


def _edge_frame(pose, near, far, forward, up):
    """Board held by its edges: near/far are his paws' edge sockets on the board's mid-plane,
    on its side edges ("sides") or its bottom edge ("bottom"). Returns centre, x, y, normal."""
    x = _unit(_add(far, _scale(near, -1)))
    y = _unit(_add(up, _scale(x, -_dot(up, x))))
    if _dot(_cross(x, y), forward) < 0:      # his near paw is on your right: read it from the other side
        x = _scale(x, -1)
    normal = _cross(x, y)
    mid = _scale(_add(near, far), 0.5)
    if pose.grip == "sides":
        centre = _add(mid, _scale(y, pose.inset - BOARD_H / 2))
    else:
        centre = _add(mid, _scale(y, BOARD_H / 2))
    return centre, x, y, normal


def _hinge_frame(pose, socket, forward, up):
    """Far paw pinches the bottom edge at `socket`, `inset` in from the right corner; the board
    faces `turn` from his forward and swings `tilt` degrees about that edge (positive brings
    its top toward you: at 90 it lies out over his face, writing side down)."""
    level = _unit(_add(forward, _scale(up, -_dot(forward, up))))
    facing = _rotate(level, up, pose.turn)
    x = _cross(up, facing)
    y, normal = _rotate(up, x, pose.tilt), _rotate(facing, x, pose.tilt)
    return _add(socket, _scale(x, -(BOARD_W / 2 - pose.inset)), _scale(y, BOARD_H / 2)), x, y, normal


def _paw_frame(pose, socket, paw, forward, up):
    """A board in one paw (`pose.hand`) rides that paw's edge socket: `paw` = (edge axis, face
    normal) in the world, as polish reads them off his posed wrist. The fingers are on the
    board's front; from the edge into the board is axis x normal for his near paw and
    -(axis x normal) for the far (mirrored) one — up from the bottom edge on a hinge, down from
    the top edge on a top grip. The pinch sits `inset` in from the board's end on his left
    (Write's far paw by his far side; SetDown's near paw, the board off to his right)."""
    axis, normal = _unit(_vec(paw[0])), _unit(_vec(paw[1]))
    near = pose.hand == "R"
    inward = _cross(axis, normal) if near else _scale(_cross(axis, normal), -1)
    y = inward if pose.grip == "hinge" else _scale(inward, -1)
    y = _unit(_add(y, _scale(normal, -_dot(y, normal))))
    x = _cross(y, normal)
    level = _unit(_add(forward, _scale(up, -_dot(forward, up))))
    side = 1.0 if _dot(x, _cross(up, level)) > 0 else -1.0     # +1: the board's x points to his left
    rise = BOARD_H / 2 if pose.grip == "hinge" else -BOARD_H / 2
    return _add(socket, _scale(x, -side * (BOARD_W / 2 - pose.inset)), _scale(y, rise)), x, y, normal


def _top_frame(pose, socket, forward, up):
    """Far paw pinches the top edge at `socket`, `inset` in from the corner on its side (his
    left, +x of his forward); the board hangs below it, facing `turn` from his forward."""
    level = _unit(_add(forward, _scale(up, -_dot(forward, up))))
    facing = _rotate(level, up, pose.turn)
    x = _cross(up, facing)
    y, normal = _rotate(up, x, pose.tilt), _rotate(facing, x, pose.tilt)
    side = 1.0 if _dot(x, _cross(up, level)) > 0 else -1.0     # which end of the board his left paw is at
    return _add(socket, _scale(x, -side * (BOARD_W / 2 - pose.inset)), _scale(y, -BOARD_H / 2)), x, y, normal


def _corners(pose, centre, x, y, normal, up):
    """Apply the shared nudges (lift, push, offset, flip, tilt) and return the front corners."""
    centre = _add(centre, _scale(up, pose.lift), _scale(normal, pose.push), _vec(pose.offset))
    x, normal = _rotate(x, y, pose.flip), _rotate(normal, y, pose.flip)
    y, normal = _rotate(y, x, pose.tilt), _rotate(normal, x, pose.tilt)
    face = _add(centre, _scale(normal, BOARD_T / 2))
    hx, hy = _scale(x, BOARD_W / 2), _scale(y, BOARD_H / 2)
    return [_add(face, _scale(hx, -1), hy), _add(face, hx, hy),
            _add(face, hx, _scale(hy, -1)), _add(face, _scale(hx, -1), _scale(hy, -1))]


def normalize_board(rows_194):
    """Corner rows already in the 194-pt plate space (y up) -> 8 floats in 0..1 for clips.json."""
    return [round(float(v) / 194, 5) for row in rows_194 for v in row[:2]]


def ink_frames(name, beats):
    """Convert a clip's ink windows from source beats to rendered frames."""
    def frame_at(cue):
        for i, b in enumerate(beats):
            if b >= cue:
                return i
        return len(beats) - 1
    return [[frame_at(start), frame_at(end), part] for start, end, part in INK.get(name, [])]


TAIL = 0.10   # the picket's handle below his paw


def _quat_from_basis(c0, c1, c2):
    """Unit quaternion (x, y, z, w) of the rotation whose matrix has columns c0, c1, c2."""
    m = [[c0[0], c1[0], c2[0]], [c0[1], c1[1], c2[1]], [c0[2], c1[2], c2[2]]]
    trace = m[0][0] + m[1][1] + m[2][2]
    if trace > 0:
        k = 2 * math.sqrt(1 + trace)
        q = ((m[2][1] - m[1][2]) / k, (m[0][2] - m[2][0]) / k, (m[1][0] - m[0][1]) / k, k / 4)
    else:
        i = max(range(3), key=lambda j: m[j][j])
        j, k_ = (i + 1) % 3, (i + 2) % 3
        k = 2 * math.sqrt(1 + m[i][i] - m[j][j] - m[k_][k_])
        q = [0.0, 0.0, 0.0, (m[k_][j] - m[j][k_]) / k]
        q[i], q[j], q[k_] = k / 4, (m[j][i] + m[i][j]) / k, (m[k_][i] + m[i][k_]) / k
        q = tuple(q)
    n = math.sqrt(sum(c * c for c in q))
    return tuple(c / n for c in q)


def _frame(axis, normal):
    a = _unit(_vec(axis))
    n = _unit(_add(_vec(normal), _scale(a, -_dot(_vec(normal), a))))
    return a, n, _cross(a, n)


def grip_to(p, side, socket, target, frame, stretch=0.183):
    """Reach `side`'s paw so its grip socket lands on `target` (world) turned to `frame`.

    socket = (point, axis, normal) in the right wrist's frame (the left paw mirrors x);
    frame = (axis, normal) the socket's axis and normal should take in the world. The wrist
    turns to the frame; the one-bone arm aims and slides out of his shoulder for whatever
    distance is left, at most `stretch` world units (at most 0.02 back in).
    Returns the stretch used."""
    r = p.rig
    mirror = (1.0 if side == "R" else -1.0, 1.0, 1.0)
    m = lambda v: tuple(a * b for a, b in zip(mirror, _vec(v)))
    point = m(socket[0])
    local = _frame(m(socket[1]), m(socket[2]))
    world = _frame(*frame)
    # The wrist's world rotation that carries the socket's own axes onto the frame.
    turn = r.multiply(_quat_from_basis(*world), tuple(-c if i < 3 else c for i, c in
                                                     enumerate(_quat_from_basis(*local))))
    arm, wrist = p.lookup["Shoulder." + side], p.lookup["Wrist." + side]
    inverse = lambda q: (-q[0], -q[1], -q[2], q[3])
    used = 0.0

    def place_wrist():
        parent, _ = p.world(arm)
        p.rot[wrist] = r.multiply(inverse(parent), turn)
    # The wrist's world turn is fixed, so the socket rides a fixed offset from the wrist joint:
    # aim and stretch the one-bone arm so the wrist joint lands that offset short of the target.
    joint_target = _add(_vec(target), _scale(r.rotate(turn, point), -1))
    for _ in range(3):
        _, origin = p.world(arm)
        _, joint = p.world(wrist)
        a = _unit(_add(joint, _scale(origin, -1)))
        b = _unit(_add(joint_target, _scale(origin, -1)))
        w = 1 + _dot(a, b)
        delta = (*_cross(a, b), w) if w > 1e-8 else (0.0, 0.0, 1.0, 0.0)
        delta = tuple(c / math.sqrt(sum(d * d for d in delta)) for c in delta)
        parent, _ = p.world(p.parents[arm])
        p.rot[arm] = r.multiply(r.multiply(inverse(parent), r.multiply(delta, parent)),
                                p.rot.get(arm, p.nodes[arm]["rotation"]))
        _, origin = p.world(arm)
        _, joint = p.world(wrist)
        reach = lambda v: math.sqrt(_dot(_add(v, _scale(origin, -1)), _add(v, _scale(origin, -1))))
        step = max(-0.02 - used, min(stretch - used, reach(joint_target) - reach(joint)))
        if abs(step) > 1e-9:
            parent, _ = p.world(p.parents[arm])
            p.move("Shoulder." + side, *r.rotate(inverse(parent), _scale(b, step)))
            used += step
    place_wrist()
    return used


def stick_length(pose, near, far):
    """How far the stick runs below the placard (world units): a picket reaches its handle
    below his paw however high he holds it; other sticks keep the bake's 58-point length."""
    if pose.grip == "picket":
        return STICK_ABOVE + pose.reach + TAIL
    return 58 * 1.42 / 194


def grip_code(pose):
    """The board's third flag, which paws must touch it: 1 = both on it, 2/3 = his R/L paw on
    the stick, 4/5 = both paws pinching its side/bottom edges, 6/7 = his far paw pinching its
    bottom/top edge, 8/9 = his near paw doing so, 0 = no paw on it (tossed, resting, a stub)."""
    if pose.grip == "picket":
        return 2.0 if pose.hand == "R" else 3.0
    if pose.grip in ("hinge", "top"):
        return (6.0 if pose.grip == "hinge" else 7.0) + (2.0 if pose.hand == "R" else 0.0)
    return {"both": 1.0, "sides": 4.0, "bottom": 5.0}.get(pose.grip, 0.0)


def board_track(name, beats, nears, fars, forwards, up=(0.0, 1.0, 0.0), paws=None):
    """Per rendered frame: (front-face corners, flags) where flags = (visible, stick, two-handed)."""
    track = []
    for i, (beat, near, far, forward) in enumerate(zip(beats, nears, fars, forwards)):
        pose = POSES[name](float(beat))
        flags = (1.0 if pose.visible else 0.0, 1.0 if pose.stick else 0.0, grip_code(pose))
        track.append((board_corners(pose, near, far, forward, up, paws[i] if paws else None), flags))
    return track


def board_metrics(corners, flags, body, paws, lip, stick=58.0):
    """Lab numbers for one frame, in plate points: the body's clearance behind the board's back
    (negative cuts through), each paw's gap to the board, how far it turns from the viewer, and
    its top edge against his mouth. `body` and each of `paws` are lists of plate-space points."""
    tl, tr, br, bl = [tuple(map(float, c)) for c in corners]
    x, y = _add(tr, _scale(tl, -1)), _add(tl, _scale(bl, -1))
    width, height = math.sqrt(_dot(x, x)), math.sqrt(_dot(y, y))
    x, y = _scale(x, 1 / width), _scale(y, 1 / height)
    n = _cross(x, y)
    thickness = BOARD_T * 194 / 1.42

    def local(p):
        d = _add(tuple(map(float, p)), _scale(bl, -1))
        return _dot(d, x), _dot(d, y), _dot(d, n)
    # Skin may pass in front of the board (his head before a raised picket) or behind it;
    # it cuts only inside the cardboard, or when it lies on both sides at once.
    clear, front, back = None, False, False
    for p in body:
        u, v, depth = local(p)
        if 1 < u < width - 1 and 1 < v < height - 1:
            gap = depth if depth >= 0 else -depth - thickness
            if -thickness < depth < 0:
                gap = -min(-depth, depth + thickness)
            front, back = front or depth > .5, back or depth < -thickness - .5
            clear = gap if clear is None else min(clear, gap)
    if front and back:
        clear = min(clear, -0.1)
    gaps = []
    holding = {2.0: 0, 3.0: 1}.get(round(float(flags[2])))
    def to_stick(p):
        u, v, depth = local(p)
        along = min(max(v, -stick), height / 2)
        return math.sqrt((u - width / 2) ** 2 + (v - along) ** 2 + (depth + behind) ** 2)
    picket = round(float(flags[2])) in (2, 3)
    behind = (BOARD_T + STICK_R) * 194 / 1.42   # stick axis behind the front face
    for points in paws:
        best = None
        for p in points:
            u, v, depth = local(p)
            if picket:
                d = to_stick(p)
            else:
                cu, cv = min(max(u, 0), width), min(max(v, 0), height)
                d = math.sqrt((u - cu) ** 2 + (v - cv) ** 2 + depth ** 2)
            best = d if best is None else min(best, d)
        gaps.append(None if best is None else round(best, 1))
    if holding is not None:
        gaps = [g if i == holding else None for i, g in enumerate(gaps)]
    corners_xy = [tl, tr, br, bl]
    stick_clear = None
    if picket:
        radius = STICK_R * 194 / 1.42
        stick_clear = round(min(to_stick(p) for p in body) - radius, 1)
        axis_deg = round(math.copysign(math.degrees(math.acos(max(-1.0, min(1.0, y[1])))), -y[0]), 1)
    else:
        axis_deg = 0.0
    return {"visible": float(flags[0]), "clear": None if clear is None else round(clear, 1), "paws": gaps,
            "stick_clear": stick_clear, "lean": axis_deg,
            "top": round(max(c[1] for c in corners_xy), 1), "left": round(min(c[0] for c in corners_xy), 1),
            "right": round(max(c[0] for c in corners_xy), 1),
            "facing": round(math.degrees(math.acos(max(-1.0, min(1.0, n[2])))), 1),
            "top_vs_lip": round(max(tl[1], tr[1]) - float(lip[1]), 1)}


def _hold_both(p, amount=1.0):
    """Stub stance: both forearms forward, palms on the board's back edges."""
    for side, sign in (("R", -1), ("L", 1)):
        p.reach(side, "Belly", (sign * .262, .300, .520), amount, max_extension=.056)
        p.turn("Wrist." + side, roll=sign * 6 * amount, pitch=-5 * amount)


def _pose(**changes):
    # Stub hold until each clip is acted: the board stands clear in front of his belly,
    # carried by the near paw. Two-pawed holds arrive with the acting (Tasks 8-13).
    base = dict(grip="R", flip=0.0, tilt=0.0, lift=0.06, offset=(0.0, 0.0, 0.0), stick=False, visible=True,
                push=0.62)
    base.update(changes)
    return BoardPose(**base)


# The sign is held from sockets in his paws.
POINT = 1.42 / 194
EYE, LOOK = (-2.4, 1.28, 2.8), (0.0, 0.55, 0.0)      # the bake camera (polish.camera_basis)


def _view():
    """World directions of the plate's x (right), y (up) and z (toward you)."""
    back = _unit(_add(EYE, _scale(LOOK, -1)))
    right = _unit(_cross((0.0, 1.0, 0.0), back))
    return right, _cross(back, right), back


def _plate(x, y, z):
    """A world point from plate points (x right 0..194, y up 0..194, z toward you)."""
    right, up, back = _view()
    return _add(LOOK, _scale(right, (x - 97) * POINT), _scale(up, (y - 97) * POINT), _scale(back, z * POINT))


def _facing(roll=0.0):
    """The board's world frame facing you upright, rolled `roll` degrees (positive tips its
    top to your left): x (your right), y (up), normal (to you)."""
    _, _, back = _view()
    normal = _unit((back[0], 0.0, back[2]))
    x, y = _cross((0.0, 1.0, 0.0), normal), (0.0, 1.0, 0.0)
    return _rotate(x, normal, roll), _rotate(y, normal, roll), normal


def pinch_board(p, grip, centre, inset, stretch, roll=0.0, frame=None):
    """Both paws pinch the board's edges (grip "sides" or "bottom") with the board's centre at
    `centre` (world), `inset` along the edge; the arms stretch up to `stretch` to reach. The
    board faces you unless `frame` gives its own x, y and normal (it turns with him)."""
    from finger_rig import EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL
    x, y, n = frame or _facing(roll)
    if grip == "sides":
        rise = BOARD_H / 2 - inset
        targets = (_add(centre, _scale(x, -BOARD_W / 2), _scale(y, rise)),
                   _add(centre, _scale(x, BOARD_W / 2), _scale(y, rise)))
        inwards = (x, _scale(x, -1))          # from each side edge into the board
    else:
        along = BOARD_W / 2 - inset
        targets = (_add(centre, _scale(x, -along), _scale(y, -BOARD_H / 2)),
                   _add(centre, _scale(x, along), _scale(y, -BOARD_H / 2)))
        inwards = (y, y)                      # up from the bottom edge
    for side, target, inward in zip("RL", targets, inwards):
        # Fingers on the front face, curling in from the edge. The left paw is a mirror image,
        # so its edge axis runs the other way for the same wrap.
        axis = _cross(n, inward) if side == "R" else _cross(inward, n)
        grip_to(p, side, (EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL), target, (axis, n), stretch)


def fist_on_stick(p, fist, lean, axis=None):
    """His natural staff grip (the parade pennant's): the near fist at `fist` (world) on a stick
    leaning `lean` degrees out to your left (or along `axis`, world, when he has turned). The
    fist turns about the stick until his forearm leaves it the way it does at rest — a head-high
    fist bends his wrist ~85 deg; just below the shoulder it bends ~25."""
    from broom_grip import AXIS
    from finger_rig import HANDLE_SOCKET
    right, up, back = _view()
    lean = math.radians(lean)
    axis = _unit(axis or _add(_scale(up, math.cos(lean)), _scale(right, -math.sin(lean))))
    stick = _unit(AXIS)
    q, wrist = p.world(p.lookup["Wrist.R"])
    _, shoulder = p.world(p.lookup["Shoulder.R"])
    armward = p.rig.rotate((-q[0], -q[1], -q[2], q[3]), _add(shoulder, _scale(wrist, -1)))
    local_n = _unit(_add(armward, _scale(stick, -_dot(armward, stick))))
    toward = _add(shoulder, _scale(fist, -1))
    toward = _unit(_add(toward, _scale(axis, -_dot(toward, axis))))
    grip_to(p, "R", (HANDLE_SOCKET, stick, local_n), fist, (axis, toward))


# Life_SignHold: the board held over his head (Walter picked it from three stills, 2026-12-01).
# Its bottom edge rests on his crest; both paws pinch it 0.20 in from the corners, the arms
# stretching 18 and 12 pt. Board centre in plate points (mid-plane), measured in the lab.
OVERHEAD = dict(centre=(100.0, 172.0, -5.0), inset=0.20, yaw=-32.0, stretch=0.19, shrug=5.0)


def marker_to(p, tip, direction):
    """His near fist puts the felt marker's tip on `tip` (world), pointing along `direction`.
    The fist turns about the marker the way his forearm leaves it at rest (fist_on_stick)."""
    from broom_grip import AXIS
    from finger_rig import HANDLE_SOCKET
    direction = _unit(direction)
    stick = _unit(AXIS)
    q, wrist = p.world(p.lookup["Wrist.R"])
    _, shoulder = p.world(p.lookup["Shoulder.R"])
    armward = p.rig.rotate((-q[0], -q[1], -q[2], q[3]), _add(shoulder, _scale(wrist, -1)))
    local_n = _unit(_add(armward, _scale(stick, -_dot(armward, stick))))
    socket = _add(tip, _scale(direction, -MARKER_TIP))
    toward = _add(shoulder, _scale(socket, -1))
    toward = _unit(_add(toward, _scale(direction, -_dot(toward, direction))))
    # The tip leaves the fist along -AXIS (under his little finger).
    grip_to(p, "R", (HANDLE_SOCKET, stick, local_n), socket, (_scale(direction, -1), toward), OVERHEAD["stretch"])


def _turn_to_you():
    """Degrees from his forward (+z) to you, about up: the board's `turn` that faces the bake camera."""
    _, _, back = _view()
    return math.degrees(math.atan2(back[0], back[2]))


def _track(beat, keys):
    """Shape-preserving Hermite timing through (beat, value) keys, as idle_life's Pose.keys,
    but held flat beyond the first and last key instead of returning to zero."""
    if beat <= keys[0][0]:
        return keys[0][1]
    if beat >= keys[-1][0]:
        return keys[-1][1]

    def tangent(i):
        if i == 0 or i == len(keys) - 1:
            return 0.0
        (t0, a), (t1, b), (t2, c) = keys[i - 1], keys[i], keys[i + 1]
        left, right = (b - a) / (t1 - t0), (c - b) / (t2 - t1)
        return 2 * left * right / (left + right) if left * right > 0 else 0.0
    for i, ((t0, a), (t1, b)) in enumerate(zip(keys, keys[1:])):
        if beat <= t1:
            dt = t1 - t0
            u = (beat - t0) / dt
            return (1 - u) ** 2 * ((1 + 2 * u) * a + dt * u * tangent(i)) + u * u * ((3 - 2 * u) * b + dt * (u - 1) * tangent(i + 1))
    return keys[-1][1]


def _path(beat, keys):
    """A point track: each coordinate through its own shape-preserving keys."""
    return tuple(_track(beat, [(t, point[i]) for t, point in keys]) for i in range(3))


def _io(u):
    u = min(max(u, 0.0), 1.0)
    return u * u * (3 - 2 * u)


def _decel(u):
    u = min(max(u, 0.0), 1.0)
    return 1 - (1 - u) ** 2


def _held(u):
    """No blend: the segment keeps its first state (a carried prop)."""
    return 0.0


def _snap(u):
    """Ease in and out with a little wind-up and overshoot (a flick)."""
    u = min(max(u, 0.0), 1.0)
    c = 1.70158 * 1.525
    if u < 0.5:
        return (2 * u) ** 2 * ((c + 1) * 2 * u - c) / 2
    return ((2 * u - 2) ** 2 * ((c + 1) * (2 * u - 2) + c) + 2) / 2


def _snapshot(p):
    return dict(p.rot), dict(p.loc), (p.cheek, p.lid, p.pout)


def _restore(p, snap):
    p.rot, p.loc = dict(snap[0]), dict(snap[1])
    p.cheek, p.lid, p.pout = snap[2]


def _blend(p, a, b, u, bones=None):
    """Pose p as state `a` turned toward state `b` by `u`: each state poses p from its current
    pose; joint rotations nlerp, translations and face values lerp. With `bones`, only those
    joints blend (the states touch nothing else)."""
    if a is b or u <= 0.0:
        a(p)
        return
    if u >= 1.0:
        b(p)
        return
    base = _snapshot(p)
    a(p)
    first = _snapshot(p)
    _restore(p, base)
    b(p)
    second = _snapshot(p)
    joints = [p.lookup[bone] for bone in bones] if bones else set(first[0]) | set(second[0]) | set(first[1]) | set(second[1])
    for j in joints:
        qa, qb = (s[0].get(j, p.nodes[j].get("rotation", (0.0, 0.0, 0.0, 1.0))) for s in (first, second))
        if _dot(qa, qb) < 0:
            qb = _scale(qb, -1)
        q = _add(qa, _scale(_add(qb, _scale(qa, -1)), u))
        n = math.sqrt(_dot(q, q))
        p.rot[j] = tuple(c / n for c in q)
        la, lb = (s[1].get(j, p.nodes[j].get("translation", (0.0, 0.0, 0.0))) for s in (first, second))
        p.loc[j] = _add(la, _scale(_add(lb, _scale(la, -1)), u))
    if not bones:
        p.cheek, p.lid, p.pout = (x + (y - x) * u for x, y in zip(first[2], second[2]))


def _arm(p, side, keys, beat):
    """Blend `side`'s arm ("R", "L", or "RL" for both) through keyed states: keys =
    [(beat, state, ease)], each state a function posing that arm on his body, `ease` shaping the
    blend toward the next key."""
    bones = tuple(joint + "." + s for s in side for joint in ("Shoulder", "Wrist"))
    if beat <= keys[0][0]:
        keys[0][1](p)
        return
    for (t0, a, ease), (t1, b, _) in zip(keys, keys[1:]):
        if beat < t1:
            _blend(p, a, b, ease((beat - t0) / (t1 - t0)), bones)
            return
    keys[-1][1](p)


def _rest(p):
    pass


def _reach_plate(p, side, point, stretch=OVERHEAD["stretch"]):
    """Aim `side`'s free arm at `point` (world), stretching as far as `stretch` (the overhead hold's)."""
    belly, origin = p.world(p.lookup["Belly"])
    p.reach(side, "Belly", p.rig.rotate((-belly[0], -belly[1], -belly[2], belly[3]), _add(point, _scale(origin, -1))),
            1.0, max_extension=stretch)
