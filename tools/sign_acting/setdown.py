"""Life_SignSetDown: the note leaning (or lying flat) at his feet."""
import math

from .core import (
    BOARD_H,
    BOARD_T,
    BOARD_W,
    LOOK,
    OVERHEAD,
    POINT,
    _add,
    _arm,
    _blend,
    _cross,
    _facing,
    _held,
    _io,
    _path,
    _plate,
    _pose,
    _rest,
    _scale,
    _track,
    _turn_to_you,
    grip_to,
)
from .hold import held_board, overhead


# Life_SignSetDown (card §3, restaged 2026-12-02): from the overhead hold he pops the board forward
# off his crest; it falls in front of his face and his near paw snatches its top edge low, below
# his chin (his far paw can't reach that side, and at chin height his paw can't reach far enough
# out to clear his jowls). Square-on to it, he sets it on the desk in front of his near foot, face
# to you, tips it back toward his tummy, lets go, pats its top edge twice, glances at it and at
# you, and settles into standing rest. The board's last frame is the one the app keeps drawing at
# his feet while he waits.
#
# Motion pass: the blocking's key poses, eased, as in Write: one board path that the pop hands to
# the air and the catch hands to his near paw, which carries it down to the desk.
SETDOWN_RELEASE = 16   # both paws let go at the top of the pop
SETDOWN_FREE = 26      # his arms have left the overhead hold
SETDOWN_CATCH = 34     # his near paw snatches the top edge
SETDOWN_LETGO = 66     # it leans at his feet and he lets go
# The falling board's centre (plate points): up off his crest, forward over his snout, down in
# front of his face, into his paw low; it flutters a little as it falls (degrees of tilt).
SETDOWN_FALL = [
    (SETDOWN_RELEASE, (100.0, 182.0, -5.0)), (19, (94.0, 188.0, 14.0)), (23, (72.0, 166.0, 66.0)),
    (27, (50.0, 116.0, 88.0)), (31, (38.0, 78.0, 80.0)), (SETDOWN_CATCH, (34.0, 52.0, 60.0))]
# The catch gives: his paw rides the board on down a few points before carrying it to the desk.
# The fall and the carry share these keys around the catch, so it arrives in his paw still moving.
SETDOWN_GIVE = [(31, SETDOWN_FALL[-2][1]), (SETDOWN_CATCH, SETDOWN_FALL[-1][1]), (37, (34.0, 46.0, 61.0)),
                (42, (34.0, 49.0, 61.0))]
SETDOWN_FLUTTER = [(SETDOWN_RELEASE, 0.0), (21, -8.0), (27, 6.0), (31, -3.0), (SETDOWN_CATCH, 0.0)]
# Where it rests: its centre's plate x, its bottom edge on the desk this far toward you from the
# camera's look point (plate points, level; the camera looks down, so on the desk that is ~15 pt
# less plate depth), leaning back this many degrees toward his tummy, and his near paw's pinch
# this far in from its end on his left.
REST_BOARD = dict(x=36.0, depth=62.0, tilt=12.0, inset=15.0)
# His face through the clip (yaw, tilt, nod, jaw, cheek, lid, pout): the hold's first frame, eyes
# down to the spot, the pop, watching it fall, the catch, careful placing, pats, a glance at it,
# a smug look at you ("there."), standing rest.
SETDOWN_FACE = [
    (0, (0, 0, -6, 16, .75, 0, 0)), (8, (-10, 0, 6, 10, .6, 0, 0)), (14, (0, 0, -8, 22, .8, 0, 0)),
    (20, (-10, 0, 4, 24, .6, 0, 0)), (28, (-6, 0, 10, 24, .6, 0, 0)), (36, (-10, 0, 12, 14, .5, 0, 0)),
    (50, (-8, 0, 14, 6, .4, .3, .4)), (60, (-8, 0, 14, 6, .4, .3, .5)), (68, (-8, 0, 12, 8, .5, .2, .2)),
    (76, (-8, 4, 12, 10, .6, .3, 0)), (84, (-8, 4, 12, 10, .6, .3, 0)), (94, (-12, 0, 14, 8, .6, .2, 0)),
    (102, (-16, 6, -2, 8, .85, .3, 0)), (112, (0, 0, 0, 0, 0, 0, 0))]


def _stepped(beat, keys):
    """Blocking: hold each key until the next."""
    value = keys[0][1]
    for frame, key in keys:
        if beat >= frame:
            value = key
    return value


def _board_frame(centre, tilt):
    """An upright board facing you, leaning its top back `tilt` degrees: its centre (world) and
    across, up and normal (toward you) axes."""
    across, up, n = _facing()
    a = math.radians(tilt)
    upright = _add(_scale(up, math.cos(a)), _scale(n, -math.sin(a)))
    normal = _add(_scale(n, math.cos(a)), _scale(up, math.sin(a)))
    return centre, across, upright, normal


def _resting_centre(tilt):
    """The resting board's centre (world) with its bottom edge on the desk, leaning `tilt`."""
    across, up, n = _facing()
    on_desk = _add(LOOK, _scale(across, (REST_BOARD["x"] - 97) * POINT), _scale(n, REST_BOARD["depth"] * POINT))
    on_desk = (on_desk[0], 0.0, on_desk[2])
    a = math.radians(tilt)
    return _add(on_desk, _scale(_add(_scale(up, math.cos(a)), _scale(n, -math.sin(a))), BOARD_H / 2))


# Lying flat it reaches 55 pt toward you, and the pet window cuts 4 pt off the plate's bottom:
# its far edge lies 5 pt in front of his near toes (they reach 35 pt toward you), not on the
# resting note's line (62 pt), so all of it shows.
FLAT_DEPTH = 40.0


def _flat_centre():
    """The board lying flat on the desk, face up, where the resting board stood but its far (top)
    edge just in front of his near toes."""
    across, up, n = _facing()
    on_desk = _add(LOOK, _scale(across, (REST_BOARD["x"] - 97) * POINT), _scale(n, FLAT_DEPTH * POINT))
    return _add((on_desk[0], 0.0, on_desk[2]), _scale(n, BOARD_H / 2), (0.0, BOARD_T / 2, 0.0))


def _setdown_carry(beat):
    """The board in his near paw: caught low, a little give, set on the desk, leaned back."""
    keys = [(t, _plate(*c), 0.0) for t, c in SETDOWN_GIVE] + [
        (50, _resting_centre(0.0), 0.0), (58, _resting_centre(REST_BOARD["tilt"]), REST_BOARD["tilt"])]
    return _board_frame(_path(beat, [(t, c) for t, c, _ in keys]), _track(beat, [(t, a) for t, _, a in keys]))


def _top_pinch(frame, rise=0.0):
    """His near paw's target on the board's top edge, REST_BOARD["inset"] in from its end on his
    left, fingers on the face toward you; `rise` lifts it off the edge (plate points)."""
    from finger_rig import EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL
    centre, across, upright, normal = frame
    point = _add(centre, _scale(upright, BOARD_H / 2 + rise * POINT),
                 _scale(across, BOARD_W / 2 - REST_BOARD["inset"] * POINT))
    down = _scale(upright, -1)
    return (EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL), point, (_cross(normal, down), normal)


def setdown_board(beat):
    if beat < SETDOWN_RELEASE:
        return held_board(beat)
    if beat < SETDOWN_CATCH:
        return _pose(grip="air", offset=_plate(*_path(beat, SETDOWN_FALL + SETDOWN_GIVE[2:3])), turn=_turn_to_you(),
                     tilt=_track(beat, SETDOWN_FLUTTER), push=0.0, lift=0.0)
    if beat < SETDOWN_LETGO:
        return _pose(grip="top", hand="R", inset=REST_BOARD["inset"] * POINT, push=0.0, lift=0.0)
    return _resting_board(REST_BOARD["tilt"])


def _setdown_held(p, beat):
    """The overhead hold's squat and the pop that tosses the board up off his crest."""
    squat = _track(beat, [(0, 0.0), (8, 1.0), (14, -0.5), (20, 0.0)])
    overhead(p, squat, max(0.0, -squat), _track(beat, [(6, 0.0), (15, 1.0)]))


def _setdown_free(p, beat):
    """Out of the hold: square-on, his near paw reaches down for the falling board, catches it,
    carries it to the desk, leans it, lets go and pats it twice, then comes home."""
    p.turn("Belly", yaw=_track(beat, [(70, 0.0), (76, -6.0), (92, -6.0), (104, 0.0)]),
           pitch=_track(beat, [(20, 0.0), (30, 3.0), (36, 6.0), (60, 6.0), (70, 4.0), (90, 4.0), (104, 0.0)]))
    p.crouch(POINT * _track(beat, [(30, 0.0), (37, 2.5), (43, 1.0), (50, 3.0), (60, 3.0), (72, 0.0)]))

    def paw(q, at):
        if at < SETDOWN_CATCH:      # reaching ahead of the board, meeting it at the catch
            pinch = _top_pinch(_setdown_carry(SETDOWN_CATCH), rise=_track(at, [(18, 14.0), (30, 2.0), (SETDOWN_CATCH, 0.0)]))
        elif at < SETDOWN_LETGO:
            pinch = _top_pinch(_setdown_carry(at))
        else:                       # off the edge, two pats, up
            pinch = _top_pinch(_setdown_carry(SETDOWN_LETGO),
                               rise=_track(at, [(SETDOWN_LETGO, 0.0), (70, 7.0), (73, 1.0), (76, 6.0), (79, 1.0), (83, 7.0)]))
        grip_to(q, "R", *pinch, OVERHEAD["stretch"])
    _arm(p, "R", [(SETDOWN_RELEASE, lambda q: paw(q, beat), _held), (84, lambda q: paw(q, 84), _io), (100, _rest, _io)], beat)


def _setdown_face(p, beat):
    yaw, tilt, nod, jaw, cheek, lid, pout = (_track(beat, [(t, v[i]) for t, v in SETDOWN_FACE]) for i in range(7))
    p.look(yaw=yaw, tilt=tilt, nod=nod)
    p.turn("LowerJaw", pitch=jaw)
    p.cheek, p.lid, p.pout = cheek, lid, pout
    p.tail(((10, -.4), (16, .7), (26, -.5), (36, .6), (50, -.3), (64, .3), (76, -.2), (84, .2), (100, -.2), (112, 0)), yaw=14)


def setdown_act(p):
    """Life_SignSetDown: he leaves you the note at his near foot."""
    beat = p.frame
    if beat < SETDOWN_RELEASE:
        _setdown_held(p, beat)
    elif beat < SETDOWN_FREE:
        _blend(p, lambda q: _setdown_held(q, beat), lambda q: _setdown_free(q, beat),
               _io((beat - SETDOWN_RELEASE) / (SETDOWN_FREE - SETDOWN_RELEASE)))
    else:
        _setdown_free(p, beat)
    _setdown_face(p, beat)


def _resting_board(tilt):
    """The note on the desk at his near foot, leaning back `tilt` degrees (SetDown's resting spot)."""
    return _pose(grip="air", offset=_resting_centre(tilt), turn=_turn_to_you(), tilt=-tilt, push=0.0, lift=0.0)
