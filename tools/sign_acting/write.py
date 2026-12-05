"""Life_SignWrite: he writes the note to himself, then tosses it round into the hold."""
import math

from .core import (
    BOARD_H,
    BOARD_T,
    BOARD_W,
    OVERHEAD,
    POINT,
    _add,
    _arm,
    _blend,
    _cross,
    _decel,
    _dot,
    _facing,
    _held,
    _io,
    _path,
    _plate,
    _pose,
    _rest,
    _scale,
    _snap,
    _track,
    _turn_to_you,
    _unit,
    _view,
    grip_to,
    marker_to,
)
from .hold import held_board, overhead


# Life_SignWrite (card §2; restaged 2026-12-01 to Walter's direction: he writes in front of
# him, then flips the sign and holds it up). The board leans just in front of his belly, writing
# side toward him, his far paw pinching its top edge; his near fist writes behind its left end,
# where his round belly leaves room for it. Then he flicks the marker away, dips and tosses the
# board: it spins half a turn above his head and he catches it overhead.
#
# Motion pass: the blocking's key poses, eased. Each arm blends between keyed states on top of
# his body, and the board's centre follows one path that his far paw carries up to the release
# and the tossed board continues after it, so nothing jumps.
WRITE_BOARD = dict(centre=(95.0, 55.0, 48.0), pinch=140.0)   # plate: board centre (mid-plane); his far paw's x on the top edge, near its end (his pads stretch least)
WRITE_INK = ((36, 100, 0), (104, 138, 1), (142, 158, 2))      # main line, small line, flourish
WRITE_LEAN = 2.0      # degrees his upper body leans in over the board while he writes
BOARD_OUT = 16        # the board appears in his far paw as it swings into place
WRITE_RELEASE = 180   # his far paw lets go of the tossed board
WRITE_CATCH = 194     # both paws start up to meet it
WRITE_LAND = 204      # it lands on his crest with both paws on its bottom edge
# The board's centre (plate points): it swings up into place in front of him and settles (never
# up toward his jowl), sits still while he writes, dips and is thrown out under his snout, rises
# in front of his face, crests above his head and drops onto it. The crest stays low enough that
# the spinning board's far corner, tipped up by the camera's 11 deg look down, keeps inside the frame.
WRITE_PATH = [
    (20, (95.0, 52.0, 50.0)), (27, (95.0, 55.5, 48.0)), (31, (95.0, 55.0, 48.0)),
    (160, (95.0, 55.0, 48.0)), (172, (95.0, 56.0, 48.0)), (176, (95.0, 50.0, 47.0)),
    (WRITE_RELEASE, (95.0, 57.0, 50.0)), (183, (95.0, 62.0, 72.0)), (187, (96.0, 94.0, 88.0)),
    (191, (97.0, 142.0, 88.0)), (194, (98.0, 170.0, 66.0)), (197, (99.0, 180.0, 32.0)),
    (200, (99.5, 178.0, 6.0)), (WRITE_LAND, OVERHEAD["centre"])]
# Its half turn (degrees of flip): facing him until it is above his eyes (a turning edge would
# sweep his face), edge-on at the top of the toss, facing you as it lands.
WRITE_SPIN = [(193, 180.0), (198, 90.0), (203, 0.0)]
# His felt tip behind the board's left end (plate points): two lines of quick up-down strokes
# with little cursive loops, the pen lifted for the carriage return, then one big loop.
# His fist reaches the board face from 57 pt up; further right and lower, his pads stretch less.
PEN_LINES = ((64.0, 4.0), (59.5, 2.5))      # per line: centre y, stroke half-height
PEN_REACH = (48.0, 58.0)                    # where along a line his fist can write
PEN_STROKE = 10.0                           # beats per up-down stroke
PEN_LIFT = 3.0                              # off the board for a carriage return
PEN_HOVER = 6.0                             # off the board before he starts and after he ends
FLOURISH = ((53.0, 62.0), 5.0, 5.0)         # the big loop: centre, x and y radius
GLANCES = ((64, 80), (122, 136))            # sneaky looks at you; his pen stops on the board
# Which way the felt tip points (world), measured on his skinned paw with the fist closed, so
# that the gate's paw-pad strain holds (his worst pad edge stretches ~9 % writing, ~3 % at his
# side) and the cap end stays clear of his thumb's root, which his forearm drags as the wrist
# bends. The blocking's tip, pointed up into the board, stretched his pads 23 %. Writing, the tip
# points down and out past the board's left end, 25 deg off its face, his fist hidden behind the
# board as in the blocking; at his side, it points back, a little out and down.
WRITE_MARKER = _unit(_add(_view()[2], _scale(_view()[1], -2.4), _scale(_view()[0], -2.1)))
ASIDE_MARKER = _unit(_add(_scale(_view()[2], -1.5), _scale(_view()[1], -0.3), _scale(_view()[0], -0.6)))


def write_centre(beat):
    """The Write board's centre (plate points); his far paw carries it until the release."""
    return _path(beat, WRITE_PATH)


def _paused(beat, start, end, ramp=4.0):
    """Beats of writing lost by `beat` to a pause from `start` to `end`, eased over `ramp`."""
    def area(t):           # the integral of smoothstep from 0 to t
        t = min(max(t, 0.0), 1.0)
        return t ** 3 - t ** 4 / 2
    if beat <= start:
        return 0.0
    if beat <= start + ramp:
        return ramp * area((beat - start) / ramp)
    if beat <= end - ramp:
        return ramp / 2 + beat - start - ramp
    if beat <= end:
        return end - start - 1.5 * ramp + ramp * (0.5 - area((end - beat) / ramp))
    return end - start - ramp


def _write_clock(beat):
    """Beats of actual writing: his pen stops while he glances at you."""
    return beat - sum(_paused(beat, start, end) for start, end in GLANCES)


def write_pen(beat):
    """His felt tip at `beat`: (x, y, lift) in plate points on the board as it rests, lift
    toward him off its writing side."""
    def line(i, at):
        start, end, _ = WRITE_INK[i]
        cy, half = PEN_LINES[i]
        c, c0, c1 = _write_clock(at), _write_clock(start), _write_clock(end)
        u = min(max((c - c0) / (c1 - c0), 0.0), 1.0)
        phase = math.tau * (c - c0) / PEN_STROKE
        return PEN_REACH[0] + (PEN_REACH[1] - PEN_REACH[0]) * u + 1.2 * math.sin(phase), cy + half * math.sin(phase)

    def loop(at):
        start, end, _ = WRITE_INK[2]
        v = _io((at - start) / (end - start))
        (cx, cy), rx, ry = FLOURISH
        return cx + rx * math.sin(math.tau * v), cy + ry * math.cos(math.tau * v)

    def hop(a, b, u, lift):
        k = _io(u)
        return a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, lift * math.sin(math.pi * min(max(u, 0.0), 1.0))
    (s0, e0, _), (s1, e1, _), (s2, e2, _) = WRITE_INK
    if beat < s0:
        return (*line(0, s0), PEN_HOVER * (1 - _io((beat - (s0 - 6)) / 6)))
    if beat <= e0:
        return (*line(0, beat), 0.0)
    if beat < s1:
        return hop(line(0, e0), line(1, s1), (beat - e0) / (s1 - e0), PEN_LIFT)
    if beat <= e1:
        return (*line(1, beat), 0.0)
    if beat < s2:
        return hop(line(1, e1), loop(s2), (beat - e1) / (s2 - e1), PEN_LIFT)
    if beat <= e2:
        return (*loop(beat), 0.0)
    return (*loop(e2), PEN_HOVER * _io((beat - e2) / 4))


def _write_inset():
    """How far in from the corner on his far paw's side the pinch sits (world units)."""
    return (WRITE_BOARD["centre"][0] + BOARD_W / 2 / POINT - WRITE_BOARD["pinch"]) * POINT


def write_board(beat):
    if beat < BOARD_OUT:
        return _pose(grip="air", visible=False, push=0.0, lift=0.0)
    if beat < WRITE_RELEASE:
        return _pose(grip="top", hand="L", inset=_write_inset(), turn=_turn_to_you() + 180.0, push=0.0, lift=0.0)
    if beat < WRITE_LAND:
        return _pose(grip="air", offset=_plate(*write_centre(beat)), turn=_turn_to_you(),
                     flip=_track(beat, WRITE_SPIN), push=0.0, lift=0.0)
    return held_board(beat)


HANDOFF = 4         # frames a board's hand-off between a paw and the air blends over
HANDOFF_GAP = 8.0   # plate points: a bigger jump is a deliberate cut (blocking), not bake residue


def smooth_handoffs(corners, flags, frames=HANDOFF, limit=HANDOFF_GAP):
    """Blend a sign board across its hand-offs between a paw and the air (a toss, a catch).

    The baked paw holds the board a little off its authored path (his belly's spring moves his
    arms), so where the grip code switches between held and 0 (air) the board would pop. The air
    frames beside the switch slide by that gap, easing to nothing over `frames`; held frames
    never move, since a paw has the board there. A gap over `limit` plate points is a cut the
    animation means (blocking steps between keys) and stays. corners: per frame the four front
    corners; flags: per frame (visible, stick, grip code). Returns new corners."""
    out = [[tuple(map(float, c)) for c in frame] for frame in corners]
    code = [round(float(f[2])) if float(f[0]) > .5 else None for f in flags]
    centre = [_scale(_add(*frame), 1 / len(frame)) for frame in out]
    weights = [1 - _io((k + 1) / (frames + 1)) for k in range(frames)]
    n = len(out)

    def slide(f, gap, weight):
        out[f] = [_add(c, _scale(gap, weight)) for c in out[f]]
    for f in range(1, n):
        a, b = code[f - 1], code[f]
        if a is None or b is None or (a == 0) == (b == 0):
            continue
        if b == 0:      # a toss: the first air frames carry on from the held board
            moving = _add(centre[f - 1], _scale(centre[f - 2], -1)) if f >= 2 and code[f - 2] == a else (0.0, 0.0, 0.0)
            gap = _add(centre[f - 1], moving, _scale(centre[f], -1))
            frames_ = range(f, min(n, f + frames))
        else:           # a catch: the last air frames lead into the held board
            moving = _add(centre[f + 1], _scale(centre[f], -1)) if f + 1 < n and code[f + 1] == b else (0.0, 0.0, 0.0)
            gap = _add(centre[f], _scale(moving, -1), _scale(centre[f - 1], -1))
            frames_ = range(f - 1, max(-1, f - 1 - frames), -1)
        if math.sqrt(_dot(gap, gap)) > limit:
            continue
        for k, g in enumerate(frames_):
            if code[g] != 0:
                break
            slide(g, gap, weights[k])
    return out


def _pinch_top(p, centre):
    """His far paw pinches the top edge of the board centred at `centre` (plate points), its
    writing side toward him."""
    from finger_rig import EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL
    x, y, n = _facing()
    toward_him = _scale(n, -1)
    pinch = _add(_plate(*centre), _scale(y, BOARD_H / 2),
                 _scale(x, (WRITE_BOARD["pinch"] - WRITE_BOARD["centre"][0]) * POINT))
    grip_to(p, "L", (EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL), pinch, (_cross(_scale(y, -1), toward_him), toward_him),
            OVERHEAD["stretch"])


def _pen_on_board(p, beat):
    """His near fist puts the felt tip where write_pen says, riding the board as it moves."""
    across, upright, n = _facing()
    _, up, back = _view()
    x, y, lift = write_pen(beat)
    bx, by, _ = WRITE_BOARD["centre"]
    # On the writing side: an upright plane facing him, which the camera looks down on, so its
    # plate depth changes with height.
    tip = _add(_plate(*write_centre(beat)), _scale(across, (x - bx) * POINT), _scale(upright, (y - by) * POINT),
               _scale(n, -(BOARD_T / 2 + lift * POINT)))
    marker_to(p, tip, WRITE_MARKER)


def _marker_aside(p):
    """Clutched at his side, the tip out past his flank, a little down and back."""
    marker_to(p, _plate(34.0, 82.0, 10.0), ASIDE_MARKER)


def _arms_up(side):
    return lambda p: p.pose_to("Shoulder." + side, *((-39, -107, -21) if side == "R" else (39, 107, -21)), 1.0)


def _write_free(p, beat):
    """Everything but the overhead catch: his body, the far paw on the board, the near fist."""
    p.turn("Belly", yaw=OVERHEAD["yaw"] * _track(beat, [(4, 0.0), (22, 1.0)]),
           pitch=_track(beat, [(20, 0.0), (36, WRITE_LEAN), (178, WRITE_LEAN), (186, 0.0)]))   # leaning in until the throw
    p.crouch(POINT * _track(beat, [(170, 0.0), (176, 5.0), (180, 0.0)]))
    p.bounce(POINT * _track(beat, [(178, 0.0), (182, 2.5), (188, 0.0)]))
    carry = lambda q: _pinch_top(q, write_centre(beat))
    let_go = lambda q: _pinch_top(q, write_centre(WRITE_RELEASE))
    _arm(p, "L", [(8, _rest, _io), (20, carry, _held), (WRITE_RELEASE, let_go, _decel), (190, _arms_up("L"), _io)], beat)
    write = lambda q: _pen_on_board(q, beat)
    _arm(p, "R", [(6, _rest, _io), (18, _marker_aside, _io), (24, _marker_aside, _io), (34, write, _io),
                  (160, write, _snap), (172, lambda q: q.pose_to("Shoulder.R", -40, -100, -20, 1.0), _io),
                  (186, _arms_up("R"), _io)], beat)


def _write_held(p, beat):
    """The overhead hold after the catch: the landing squashes him, the board bounces once on his
    crest, a proud sway, then still in Life_SignHold's first pose."""
    squat = _track(beat, [(WRITE_LAND, 0.0), (209, 0.9), (217, -0.25), (225, 0.08), (232, 0.0)])
    lift = _track(beat, [(208, 0.0), (212, 0.45), (217, 0.0)])
    swing = [(236, 0.0), (248, 0.6), (262, -0.45), (274, 0.2), (284, 0.0)]
    overhead(p, squat, max(0.0, -squat), lift, _track(beat - 5, swing), _track(beat, swing))


def _write_face(p, beat):
    """Head, face and tail: chin down and squinting while he writes, two sneaky glances, eyes on
    the board through the toss, a happy beam once it's up."""
    glance = _track(beat, [(64, 0.0), (69, 1.0), (75, 1.0), (80, 0.0), (122, 0.0), (127, 1.0), (131, 1.0), (136, 0.0)])
    writing = _track(beat, [(34, 0.0), (40, 1.0), (154, 1.0), (160, 0.0)])
    stroke = writing * (1 - glance) * math.sin(math.tau * _write_clock(beat) / PEN_STROKE)
    nod = _track(beat, [(0, 0.0), (10, 5.0), (18, 4.0), (30, 3.0), (160, 3.0), (166, -5.0), (172, -3.0),
                        (176, 3.0), (181, -8.0), (188, -16.0), (196, -22.0), (202, -14.0), (208, -3.0),
                        (216, -8.0), (224, -6.0)])
    tilt = _track(beat, [(30, 0.0), (40, 3.0), (152, 3.0), (160, 0.0), (166, -6.0), (178, 0.0)])
    p.look(yaw=-16.0 * glance, tilt=tilt + 3.0 * glance, nod=nod * (1 - glance) + 0.8 * stroke)
    beam = _track(beat, [(226, 0.0), (236, 1.0), (258, 1.0), (276, 0.0)])
    p.turn("LowerJaw", pitch=_track(beat, [(0, 0.0), (20, 4.0), (156, 4.0), (166, 10.0), (176, 6.0), (184, 18.0),
                                          (196, 22.0), (WRITE_LAND, 26.0), (212, 16.0)]) + 8.0 * beam)
    p.lid = _track(beat, [(26, 0.0), (40, 0.55), (156, 0.55), (162, 0.1), (176, 0.0)]) * (1 - glance) + 0.25 * glance + 0.55 * beam
    p.pout = _track(beat, [(26, 0.0), (40, 0.85), (156, 0.85), (164, 0.0)]) * (1 - glance) + 0.5 * glance
    p.cheek = _track(beat, [(0, 0.0), (14, 0.2), (156, 0.2), (166, 0.5), (184, 0.6), (WRITE_LAND, 0.7), (226, 0.75)]) \
        + 0.15 * glance + 0.2 * beam
    p.tail(((30, .3), (60, -.3), (90, .3), (120, -.3), (150, .2), (176, -.5), (186, .9), (WRITE_LAND, -.6),
            (220, .5), (240, -.3), (262, .2), (280, 0)), yaw=14)


def write_act(p):
    """Life_SignWrite: he writes in front of him, then tosses the sign up and holds it."""
    beat = p.frame
    if beat >= WRITE_LAND:
        _write_held(p, beat)
    elif beat > WRITE_CATCH:
        _blend(p, lambda q: _write_free(q, beat), lambda q: _write_held(q, beat),
               _io((beat - WRITE_CATCH) / (WRITE_LAND - WRITE_CATCH)))
    else:
        _write_free(p, beat)
    _write_face(p, beat)
