"""Life_SignPoint: he jabs at the note where it rests."""
import math

from .core import (
    BOARD_H,
    OVERHEAD,
    POINT,
    _add,
    _arm,
    _cross,
    _dot,
    _facing,
    _held,
    _io,
    _plate,
    _rest,
    _rotate,
    _scale,
    _track,
    _unit,
    _vec,
    grip_to,
)
from .setdown import REST_BOARD, _board_frame, _resting_board, _resting_centre


# Life_SignPoint (card §4; Walter, 2026-12-02): first he waves to get your attention; when that
# gets nothing, an angry anime point at the note — "Hey, LOOK AT THIS THING!" The note stays where
# SetDown left it and nothing touches it, so the ladder goes straight back to waiting.
WAVE_AT = (48.0, 128.0, 34.0)     # plate: his near paw raised beside his head, palm to you
WAVE_PERIOD = 20.0                # beats per wave
WAVE_SWING = (4.0, 26.0)          # degrees his whole arm swings from his shoulder: centre, each way (22 in, 30 out)
WAVE_ROCK = 20.0                  # degrees his open paw rocks at the wrist, a beat behind the arm (a whip)
POINT_SNAP = 97                   # the angry point lands
# His face (yaw, tilt, nod, jaw, cheek, lid, pout): noticing you, "hey! hey!" while he waves, a
# puffed-up beat when you don't look, the wind-up, glaring and shouting at you as he points,
# "THIS!" twice, a huffy "hmph", standing rest.
POINT_FACE = [
    (0, (0, 0, 0, 0, 0, 0, 0)), (10, (-16, 4, -2, 8, .3, 0, 0)), (22, (-16, 8, -4, 20, .5, 0, 0)),
    (40, (-16, -6, -4, 22, .55, 0, 0)), (56, (-16, 8, -4, 22, .6, 0, 0)), (70, (-16, 0, -2, 18, .6, 0, 0)),
    (80, (-18, 0, 0, 2, .9, .3, .6)), (90, (-8, -4, 6, 4, 1.0, .45, .8)), (POINT_SNAP, (-20, 6, -6, 8, 1.0, .6, .8)),
    (110, (-20, 6, -6, 8, 1.0, .6, .8)), (113, (-20, 8, -8, 16, .9, .55, .6)), (123, (-20, 4, -6, 8, 1.0, .6, .8)),
    (127, (-20, 4, -8, 16, .9, .55, .6)), (138, (-20, 4, -4, 6, 1.0, .6, .8)), (150, (18, -4, -10, 2, .9, .7, .6)),
    (166, (6, 0, -4, 0, .4, .3, .2)), (178, (0, 0, 0, 0, 0, 0, 0))]
POINT_JABS = [(POINT_SNAP, 0.0), (108, 0.0), (112, 0.6), (118, 0.0), (122, 0.0), (126, 0.7), (132, 0.0)]   # "THIS!"


def point_board(beat):
    return _resting_board(REST_BOARD["tilt"])


def point_at(p, side, tip, target, palm):
    """`side`'s paw points its index at `target` (world), fingertip at `tip`, palm facing `palm`."""
    from finger_rig import INDEX_TIP, INDEX_AXIS, INDEX_PALM
    grip_to(p, side, (INDEX_TIP, INDEX_AXIS, INDEX_PALM), tip, (_unit(_add(target, _scale(tip, -1))), palm),
            OVERHEAD["stretch"])


def _axis_angle(axis, degrees):
    a = _unit(axis)
    h = math.radians(degrees) / 2
    return (a[0] * math.sin(h), a[1] * math.sin(h), a[2] * math.sin(h), math.cos(h))


def twist_arm(p, side, facing):
    """Turn `side`'s one-bone arm about its own length until its palm faces `facing` as nearly as
    it can, the wrist untouched: his arm's skin takes the twist, not the pads of his paw."""
    from finger_rig import PALM_NORMAL
    r = p.rig
    arm, wrist = p.lookup["Shoulder." + side], p.lookup["Wrist." + side]
    _, origin = p.world(arm)
    q, joint = p.world(wrist)
    axis = _unit(_add(joint, _scale(origin, -1)))
    mirror = (1.0 if side == "R" else -1.0, 1.0, 1.0)
    palm = r.rotate(q, tuple(a * b for a, b in zip(mirror, PALM_NORMAL)))
    flat = lambda v: _unit(_add(v, _scale(axis, -_dot(v, axis))))
    a, b = flat(palm), flat(_vec(facing))
    angle = math.degrees(math.atan2(_dot(_cross(a, b), axis), _dot(a, b)))
    parent, _ = p.world(p.parents[arm])
    inverse = (-parent[0], -parent[1], -parent[2], parent[3])
    p.rot[arm] = r.multiply(r.multiply(inverse, r.multiply(_axis_angle(axis, angle), parent)), p.rot[arm])


def rock_paw(p, side, degrees):
    """Rock `side`'s open paw about its palm's normal (a wave's side-to-side), at the wrist."""
    from finger_rig import PALM_NORMAL
    wrist = p.lookup["Wrist." + side]
    mirror = (1.0 if side == "R" else -1.0, 1.0, 1.0)
    p.rot[wrist] = p.rig.multiply(p.rot.get(wrist, p.nodes[wrist]["rotation"]),
                                  _axis_angle(tuple(a * b for a, b in zip(mirror, PALM_NORMAL)), degrees))


def _wave(p, beat):
    """His near paw up beside his head, open, palm to you, his whole arm swinging from the shoulder
    and the paw rocking a beat behind: the arm twists to face the palm out, so his wrist stays
    straight. (Rocking the paw alone moved its 10 pt by 4: too small to read as a wave.)"""
    _, _, n = _facing()
    build = _track(beat, [(20, 0.0), (30, 1.0)])
    phase = math.tau * (beat - 22) / WAVE_PERIOD
    _, shoulder = p.world(p.lookup["Shoulder.R"])
    centre, each = WAVE_SWING
    arm = _rotate(_add(_plate(*WAVE_AT), _scale(shoulder, -1)), n, centre * build + each * build * math.sin(phase))
    belly, origin = p.world(p.lookup["Belly"])
    p.reach("R", "Belly", p.rig.rotate((-belly[0], -belly[1], -belly[2], belly[3]), _add(_add(shoulder, arm), _scale(origin, -1))),
            1.0, max_extension=OVERHEAD["stretch"])
    twist_arm(p, "R", n)
    rock_paw(p, "R", WAVE_ROCK * build * math.sin(phase - 0.6))


def _point_frame():
    centre, across, upright, normal = _board_frame(_resting_centre(REST_BOARD["tilt"]), REST_BOARD["tilt"])
    words = _add(centre, _scale(upright, 6 * POINT))
    hover = _add(centre, _scale(across, 4 * POINT), _scale(upright, BOARD_H / 2 + 10 * POINT), _scale(normal, 12 * POINT))
    return words, hover


def _point(p, beat):
    """The angry point: his near arm out over the note, the index straight down at the words,
    pumping at them ("THIS!")."""
    words, hover = _point_frame()
    toward = _unit(_add(words, _scale(hover, -1)))
    _, up, _ = _facing()
    tip = _add(hover, _scale(toward, 6 * POINT * _track(beat, POINT_JABS)))
    point_at(p, "R", tip, words, _rotate(_scale(up, -1), toward, -30.0))   # the palm rolled where his pads stretch least


def _cocked(p):
    """Winding up: his near paw drawn in by his cheek, already aimed at the note."""
    words, _ = _point_frame()
    _, up, _ = _facing()
    tip = _plate(56.0, 100.0, 44.0)      # out from his cheek
    point_at(p, "R", tip, words, _rotate(_scale(up, -1), _unit(_add(words, _scale(tip, -1))), 60.0))


def _far_hang(p):
    """His far arm hanging calm by his side while he lunges (left alone it swings out with him)."""
    belly, origin = p.world(p.lookup["Belly"])
    p.reach("L", "Belly", p.rig.rotate((-belly[0], -belly[1], -belly[2], belly[3]),
                                       _add(_plate(160.0, 70.0, -14.0), _scale(origin, -1))), 1.0)


def point_act(p):
    """Life_SignPoint: he waves to get your attention, then points at the note with the same paw, angry."""
    beat = p.frame
    p.turn("Belly", yaw=_track(beat, [(0, 0.0), (12, -6.0), (24, -8.0), (72, -8.0), (84, -4.0), (92, 6.0),
                                     (POINT_SNAP, -16.0), (138, -14.0), (150, 0.0)]),
           pitch=_track(beat, [(84, 0.0), (92, -4.0), (POINT_SNAP, 7.0), (138, 6.0), (150, 0.0)]))
    p.crouch(POINT * _track(beat, [(90, 0.0), (POINT_SNAP, 3.0), (138, 3.0), (150, 0.0)]))
    hops = _track(beat, [(24, 0.0), (30, 1.0), (68, 1.0), (74, 0.0)])
    p.bounce(1.2 * POINT * hops * max(0.0, math.sin(math.tau * (beat - 22) / WAVE_PERIOD)))
    _arm(p, "R", [(10, _rest, _io), (24, lambda q: _wave(q, beat), _held), (74, lambda q: _wave(q, 74), _io),
                  (88, _cocked, _held), (92, _cocked, lambda u: u * u), (POINT_SNAP, lambda q: _point(q, beat), _held),
                  (140, lambda q: _point(q, 140), _io), (152, _rest, _io)], beat)
    _arm(p, "L", [(86, _rest, _io), (POINT_SNAP, _far_hang, _held), (138, _far_hang, _io), (150, _rest, _io)], beat)
    yaw, tilt, nod, jaw, cheek, lid, pout = (_track(beat, [(t, v[i]) for t, v in POINT_FACE]) for i in range(7))
    p.look(yaw=yaw, tilt=tilt, nod=nod)
    p.turn("LowerJaw", pitch=jaw)
    p.cheek, p.lid, p.pout = cheek, lid, pout
    p.tail(((16, .4), (26, -.6), (36, .6), (46, -.6), (56, .5), (66, -.4), (80, .2), (92, -.5), (POINT_SNAP, .9),
            (112, -.5), (126, .6), (140, -.4), (152, -.7), (166, .3), (178, 0)), yaw=14)
