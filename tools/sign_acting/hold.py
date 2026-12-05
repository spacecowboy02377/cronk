"""Life_SignHold: the overhead hold every other clip starts from or returns to."""
from .core import OVERHEAD, POINT, _add, _plate, _pose, _scale, _view, pinch_board


def overhead(p, squat=0.0, hop=0.0, lift=0.0, rock=0.0, sway=0.0):
    """The overhead hold: the board's bottom edge on his crest, both paws pinching it. With
    no arguments it is Life_SignHold's first frame, the pose every clip hands the sign over in."""
    p.turn("Belly", yaw=OVERHEAD["yaw"])
    _, head_rest = p.world(p.lookup["Head"])
    p.crouch(.022 * max(0.0, squat))
    p.bounce(.018 * hop)
    p.turn("Belly", roll=-6 * sway, pitch=3 * squat)
    for side in "RL":
        p.move("Shoulder." + side, y=OVERHEAD["shrug"] * POINT)
    # The board sits on his head and rides with it, pushed up off the crest on the pop.
    _, head = p.world(p.lookup["Head"])
    right, up, _ = _view()
    centre = _add(_plate(*OVERHEAD["centre"]), _add(head, _scale(head_rest, -1)),
                  _scale(up, 9 * POINT * lift), _scale(right, 4 * POINT * rock))
    pinch_board(p, "bottom", centre, OVERHEAD["inset"], OVERHEAD["stretch"], roll=-7 * rock)


def hold_act(p):
    """Life_SignHold, a 2.5 s loop of him showing you the sign over his head: a squat and a
    little pop that lifts the board off his crest, a happy landing, then a proud sway with the
    board rocking a beat behind him. His body leads; the board, head and tail follow."""
    squat = p.keys((8, 0), (20, 1), (27, -.4), (35, -.55), (45, .3), (54, 0))
    hop = max(0.0, -squat)
    lift = p.keys((22, 0), (31, 1), (40, .85), (49, 0), (54, -.2), (60, 0))
    sway = p.keys((60, 0), (78, 1), (98, -1), (118, .75), (135, -.2), (146, 0))
    rock = p.keys((60, 0), (78, 1), (98, -1), (118, .75), (135, -.2), (146, 0), delay=5)
    beam = p.keys((40, 0), (47, 1), (58, .8), (70, 0))
    overhead(p, squat, hop, lift, rock, sway)
    p.look(yaw=0.0, tilt=6 * p.keys((60, 0), (78, 1), (98, -1), (118, .75), (135, -.2), (146, 0), delay=8),
           nod=-6 - 5 * hop + 3 * max(0.0, squat))
    p.turn("LowerJaw", pitch=16 + 8 * hop + 4 * beam)
    p.cheek = .75 + .2 * beam
    p.lid = .55 * beam
    p.tail(((24, 0), (34, .8), (50, -.4), (78, .6), (98, -.6), (118, .5), (136, -.2)), yaw=14)


def held_board(beat):
    return _pose(grip="bottom", inset=OVERHEAD["inset"], push=0.0, lift=0.0)
