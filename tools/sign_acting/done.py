"""Life_SignDone, Life_SignPutAway and Life_SignPutAwayGround: a finished turn and tidying the note away."""
from .core import (
    BOARD_H,
    OVERHEAD,
    POINT,
    _add,
    _arm,
    _blend,
    _cross,
    _held,
    _io,
    _path,
    _plate,
    _pose,
    _reach_plate,
    _rest,
    _rotate,
    _scale,
    _track,
    _turn_to_you,
    grip_to,
    pinch_board,
)
from .hold import held_board
from .write import WRITE_CATCH, WRITE_INK, WRITE_LAND, _write_face, _write_free, _write_held, write_board
from .setdown import _board_frame


# Life_SignDone + Life_SignPutAway + Life_SignPutAwayGround (card §6, restaged 2026-12-02).
# A finished turn earns a proud "done! ♥". He can't write on the side facing you (held up, his
# snout overhangs the note; at his feet, his arm would pass through it), so Walter chose "write,
# then reveal": Done is Write retimed — a happy hop, then he writes on the side facing him and
# tosses it round into the hold, where it reads. PutAway tucks it behind his back from the hold;
# PutAwayGround poofs away the note waiting at his feet, leaning or flat (Walter: "Poof it").
# Motion pass: the blocking's key poses, eased — body, face and tail through shape-preserving
# tracks, each arm blending between keyed states, the tucked note along one path.
# Done's beat -> Write's beat: the hop holds Write's start; he writes "done! ♥" through Write's
# main line, a little slower; from the flick on it is Write's toss, catch and hold. The skip past
# Write's small line and flourish is hidden (the note faces him); his pen arm blends across it.
DONE_MAP = [(0, 0), (20, 0), (56, 36), (136, 100), (137, 158), (279, 300)]
DONE_END = 279
DONE_INK = (56, 136, 0)    # "done! ♥", written on the side facing him
DONE_HOP = [(0, 0.0), (6, -4.0), (8, -4.2), (13, 3.0), (15, 3.3), (19, -1.5), (23, 0.0)]   # plate points: crouch, hop, squash
DONE_HAPPY = [(0, 0.0), (6, 1.0), (18, 1.0), (26, 0.0)]
DONE_SKIP = (135, 141)     # Done beats his body blends across the skip in
PUTAWAY_END = 72
PUTAWAY_LETGO = 38     # his paws let go of it behind his head
PUTAWAY_GONE = 47      # dropped behind his back, his body hides it: the note is gone
# From the hold he dips, lifts it off his crest, pushes it back over his head and lowers it down
# behind his head, both paws on its bottom edge: brought down in front, or round his far hip, it
# would cut through his round body. Its top still shows above his head there, so he lets go and it
# drops straight down behind his back, out of sight; turning edge-on, an end would swing into him
# (plate centres of the note).
PUTAWAY_PATH = [(0, OVERHEAD["centre"]), (5, (100.0, 169.0, -5.0)), (13, (100.0, 179.0, -7.0)),
                (22, (104.0, 176.0, -34.0)), (32, (106.0, 158.0, -56.0)), (PUTAWAY_LETGO, (106.0, 157.0, -56.5)),
                (41, (102.0, 149.0, -58.0)), (44, (97.0, 124.0, -60.0)), (PUTAWAY_GONE, (93.0, 72.0, -63.0))]
PUTAWAY_TIP = [(PUTAWAY_LETGO, 0.0), (PUTAWAY_GONE, 10.0)]      # its top tipping away from him
PUTAWAY_FACE = [(0, (0, 0, -6, 16, .75, 0, 0)), (5, (0, 0, -4, 14, .7, .1, 0)), (13, (0, 0, -10, 12, .7, .2, 0)),
                (22, (0, 0, -2, 8, .6, .3, 0)), (32, (0, 0, 4, 6, .5, .4, .3)), (40, (0, 0, 0, 8, .7, .4, 0)),
                (54, (0, 0, -4, 14, .85, .5, 0)), (62, (0, 4, -6, 16, .9, .6, 0)), (72, (0, 0, 0, 0, 0, 0, 0))]
GROUND_END = 60
PUTAWAY_PUFF = 30      # on the flick of his near paw the waiting note vanishes in a puff (the app draws both)
PUTAWAY_PUFF_LENGTH = 30   # the baked dust poof's frames (art/fx/poof.json), ending with the clip
GROUND_FACE = [(0, (0, 0, 0, 0, 0, 0, 0)), (8, (-14, 0, 14, 4, .3, .2, .3)), (14, (-14, 0, 14, 4, .3, .2, .3)),
               (18, (-10, 0, 22, 4, .4, .3, .2)), (21, (-10, 0, 12, 4, .4, .3, .2)), (25, (-6, 0, 6, 8, .6, .5, .3)),
               (PUTAWAY_PUFF, (-8, 0, 12, 12, .7, .6, 0)), (34, (-6, 0, 8, 12, .75, .6, 0)), (40, (0, 0, -4, 14, .85, .5, 0)),
               (46, (0, 4, -2, 14, .85, .6, 0)), (50, (0, 4, -2, 14, .85, .6, 0)), (GROUND_END, (0, 0, 0, 0, 0, 0, 0))]
# His paws stay off his belly: clapping in front of it, his far paw rests on it, and the bake's
# contact solve shoves that arm's shoulder away (and eases the shove back to the clip's start). So
# put-away ends with a "ta-da, all gone" spread, and the poof comes on a flick of his near paw.
# Plate points per paw (near R, far L); None keeps its rest. "round" brings his paws back from
# behind his head out by his ears, clear of it.
PAW_SPREAD = {"spread": ((34.0, 112.0, 30.0), (160.0, 112.0, 30.0)), "spread high": ((38.0, 126.0, 26.0), (156.0, 126.0, 26.0)),
              "round": ((40.0, 142.0, -18.0), (162.0, 142.0, -18.0)),
              "flick up": ((42.0, 120.0, 40.0), None), "flick": ((30.0, 92.0, 44.0), None)}


def _pinch_top_facing(p, side, centre, along, tilt=0.0, turn=0.0):
    """`side`'s paw pinches the top edge of a board centred at `centre` (plate points), facing you
    turned `turn` degrees about up (positive: toward his far side), its top leaning back `tilt`,
    `along` plate points from its middle along that edge (positive: your right)."""
    from finger_rig import EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL
    middle, across, upright, normal = _board_frame(_plate(*centre), tilt)
    across, normal = _rotate(across, (0.0, 1.0, 0.0), turn), _rotate(normal, (0.0, 1.0, 0.0), turn)
    pinch = _add(middle, _scale(upright, BOARD_H / 2), _scale(across, along * POINT))
    down = _scale(upright, -1)
    frame = (_cross(down, normal), normal) if side == "L" else (_cross(normal, down), normal)
    grip_to(p, side, (EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL), pinch, frame, OVERHEAD["stretch"])


def done_write_beat(beat):
    """The Write beat Done is acting at `beat`."""
    for (b0, w0), (b1, w1) in zip(DONE_MAP, DONE_MAP[1:]):
        if beat <= b1:
            return w0 + (w1 - w0) * max(0.0, beat - b0) / (b1 - b0)
    return DONE_MAP[-1][1] + (beat - DONE_MAP[-1][0])


def done_beat_for(write_beat):
    """The Done beat that acts Write's `write_beat`: `done_write_beat` run backwards."""
    for (b0, w0), (b1, w1) in zip(DONE_MAP, DONE_MAP[1:]):
        if w0 <= write_beat <= w1 and w1 > w0:
            return b0 + (b1 - b0) * (write_beat - w0) / (w1 - w0)
    return DONE_MAP[-1][0] + (write_beat - DONE_MAP[-1][1])


# Write's three ink windows, mapped through the same retiming as the clip: the main line is
# DONE_INK, and the small line and flourish (which Done skips past while the note faces him) are
# written in the hop between the main line and the catch, so they are unwritten while the board
# swings in and complete long before it turns to you.
def _done_ink():
    """Whole-frame windows in order, each at least one frame long."""
    windows, edge = [], 0
    for start, end, part in WRITE_INK:
        begin = max(round(done_beat_for(start)), edge)
        edge = max(round(done_beat_for(end)), begin + 1)
        windows.append((begin, edge, part))
    return tuple(windows)


DONE_WRITE_INK = _done_ink()
assert DONE_WRITE_INK[0] == DONE_INK


def done_board(beat):
    return write_board(done_write_beat(beat))


def _done_write(p, beat):
    """Write's acting at Done's `beat`."""
    w = done_write_beat(beat)
    if w >= WRITE_LAND:
        _write_held(p, w)
    elif w > WRITE_CATCH:
        _blend(p, lambda q: _write_free(q, w), lambda q: _write_held(q, w), _io((w - WRITE_CATCH) / (WRITE_LAND - WRITE_CATCH)))
    else:
        _write_free(p, w)
    _write_face(p, w)


def done_act(p):
    """Life_SignDone: a happy hop, then Write's writing, toss and catch, retimed."""
    beat = p.frame
    a, b = DONE_SKIP
    if a < beat < b:
        _blend(p, lambda q: _done_write(q, a), lambda q: _done_write(q, beat), _io((beat - a) / (b - a)))
    else:
        _done_write(p, beat)
    hop = _track(beat, DONE_HOP)
    p.crouch(POINT * max(0.0, -hop))
    p.bounce(POINT * max(0.0, hop))
    happy = _track(beat, DONE_HAPPY)
    p.turn("LowerJaw", pitch=10.0 * happy)
    p.cheek = max(p.cheek, 0.7 * happy)


def put_away_centre(beat):
    """The tucked note's middle (plate points) at `beat`, from the hold to behind his head."""
    return _path(beat, PUTAWAY_PATH)


def put_away_board(beat):
    if beat < PUTAWAY_LETGO:
        return held_board(beat)       # both paws on its bottom edge, the hold's grip
    if beat < PUTAWAY_GONE:
        return _pose(grip="air", offset=_plate(*put_away_centre(beat)), turn=_turn_to_you(),
                     tilt=_track(beat, PUTAWAY_TIP), push=0.0, lift=0.0)
    return _pose(grip="air", visible=False, push=0.0, lift=0.0)


def _reach(side, key):
    """A put-away gesture's state for `side`'s paw ("R", "L" or "RL"; PAW_SPREAD), its arm
    unstretched (the rubber-hose stretch the gate allows clips that carry the note is for
    reaching it); a paw without a point keeps its rest."""
    def state(q):
        for s in side:
            point = PAW_SPREAD[key]["RL".index(s)]
            if point:
                _reach_plate(q, s, _plate(*point), stretch=0.0)
    return state


def _face(p, beat, keys):
    yaw, tilt, nod, jaw, cheek, lid, pout = (_track(beat, [(t, v[i]) for t, v in keys]) for i in range(7))
    p.look(yaw=yaw, tilt=tilt, nod=nod)
    p.turn("LowerJaw", pitch=jaw)
    p.cheek, p.lid, p.pout = cheek, lid, pout


def put_away_act(p):
    """Life_SignPutAway: from the hold, a dip, up off his crest, back over his head and down behind
    it; he lets go and it drops behind his back; his paws come back round by his ears into "ta-da,
    all gone"."""
    beat = p.frame
    p.turn("Belly", yaw=OVERHEAD["yaw"] * _track(beat, [(38, 1.0), (54, 0.0)]),
           pitch=_track(beat, [(0, 0.0), (5, 2.0), (13, 0.0), (22, -4.0), (32, -5.0), (40, -3.0), (50, 0.0),
                               (56, -2.0), (62, -3.0), (72, 0.0)]))
    p.crouch(POINT * _track(beat, [(0, 0.0), (5, 2.0), (11, 0.0)]))
    p.bounce(POINT * _track(beat, [(8, 0.0), (12, 1.2), (17, 0.0), (52, 0.0), (58, 1.0), (64, 0.0)]))

    def tuck(q):
        for side in "RL":
            q.move("Shoulder." + side, y=OVERHEAD["shrug"] * POINT)
        pinch_board(q, "bottom", _plate(*put_away_centre(min(beat, PUTAWAY_LETGO))), OVERHEAD["inset"], OVERHEAD["stretch"])
    _arm(p, "RL", [(0, tuck, _held), (PUTAWAY_LETGO, tuck, _io), (48, _reach("RL", "round"), _io), (56, _reach("RL", "spread"), _io),
                   (63, _reach("RL", "spread high"), _io), (PUTAWAY_END, _rest, _io)], beat)   # on the note until he lets go
    _face(p, beat, PUTAWAY_FACE)
    p.tail(((13, .3), (26, -.3), (40, .2), (52, .8), (62, -.4)), yaw=14)


def put_away_gone(beat):
    """Whether the note waiting at his feet has vanished (the app stops drawing it)."""
    return beat >= PUTAWAY_PUFF


def put_away_puff(beat):
    """How far through the puff the note vanishes in the app is (0..1), or -1 with none."""
    age = (beat - PUTAWAY_PUFF) / PUTAWAY_PUFF_LENGTH
    return age if 0.0 <= age < 1.0 else -1.0


def put_away_ground_act(p):
    """Life_SignPutAwayGround: a glance at the note at his feet, a satisfied nod, a flick of his
    near paw (it poofs), "ta-da, all gone", a smile at you."""
    beat = p.frame
    p.turn("Belly", yaw=_track(beat, [(0, 0.0), (8, -5.0), (32, -6.0), (42, 0.0)]),
           pitch=_track(beat, [(36, 0.0), (40, -3.0), (48, -3.0), (56, 0.0)]))
    p.crouch(POINT * _track(beat, [(22, 0.0), (26, 1.5), (PUTAWAY_PUFF, 0.5), (34, 0.0)]))
    p.bounce(POINT * _track(beat, [(PUTAWAY_PUFF, 0.0), (33, 1.0), (37, 0.0)]))
    _arm(p, "R", [(14, _rest, _io), (23, _reach("R", "flick up"), _held), (26, _reach("R", "flick up"), _io),
                  (PUTAWAY_PUFF, _reach("R", "flick"), _io), (40, _reach("R", "spread"), _held),   # cocked, then snapped down
                  (46, _reach("R", "spread"), _io), (57, _rest, _io)], beat)
    _arm(p, "L", [(PUTAWAY_PUFF, _rest, _io), (40, _reach("L", "spread"), _held), (46, _reach("L", "spread"), _io),
                  (57, _rest, _io)], beat)
    _face(p, beat, GROUND_FACE)
    p.tail(((PUTAWAY_PUFF, 0), (34, .6), (40, -.5), (46, .5), (52, -.3), (58, 0)), yaw=14)
