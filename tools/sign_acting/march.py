"""Life_SignMarch: the protest march, ending with the note thrown flat at his feet."""
import math

from .core import (
    BOARD_H,
    BOARD_T,
    OVERHEAD,
    POINT,
    STICK_ABOVE,
    STICK_R,
    _add,
    _arm,
    _blend,
    _dot,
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
    _unit,
    _view,
    fist_on_stick,
    grip_to,
)
from .setdown import REST_BOARD, _board_frame, _flat_centre, _resting_board, _resting_centre, _top_pinch


# Life_SignMarch (card §5; restaged 2026-12-02 to Walter's direction: "an angry stompy
# little march in a circle … a very cartoony anime stompy tiny protest feel", then after the first
# blocking: "start with the picket, the picket should turn with him, and he should march in a tiny
# circle, like a protest more, stomping his feet in a regular rhythm, forward, turn around, forward,
# turn around, and en brandissant le sign", then: "the walk should be sideways" and his sign arm
# raised, not his empty one). He snatches the note from his feet, tosses it up and catches it on a
# picket in his near fist; then he pickets across the screen in profile: a hop-turn to face across,
# four stomps, a hop-turn, four stomps back, twice, his sign arm pumping the sign up on every stomp
# and his empty fist calm at his side. The sign turns with him, held out to his near side so that
# walking across it faces you. Facing you again, he winds up and throws it down on the ground in
# front of him (Walter: "finish by him throwing the picket sign on the ground", "can it lay flat on
# the ground?"): it slaps down flat, face up, in front of where it stood, and lies there until you
# answer, so the ladder needs no SetDown after the march and he marches once per alert.
#
# Motion pass: the blocking's keys, eased. One board path runs from his paw through the toss onto
# the stick and one off the stick over his head onto his crest; the pump, the brandish, his face
# and tail are curves through the stomps' keys.
MARCH_GRAB = 12     # his near paw pinches the resting note's top edge
MARCH_HEAVE = 22    # he tosses it up out of his paw
MARCH_SHOVE = 33    # shing: his near fist catches it on a picket
MARCH_FLING = 429   # coming down from his jump, he hurls it down off the picket, the stick gone
MARCH_LANDS = 435   # it slaps down flat on the desk in front of his near foot, as his far foot stomps
MARCH_SETTLED = 446 # it has stopped bouncing and lies flat there
MARCH_SLAM_DUST = 16   # frames the app's dust bursts out from under the note as it slams down
MARCH_END = 480
MARCH_BEAT = 18                                              # frames per stomp
# Walter: "pace wider". He paces either side of his spot, out to your right, across to your left,
# back to your right and home: his snout leaves the sprite past 24 pt right of his spot, 11 left.
MARCH_WALKS = (24.0, 35.0, 35.0, 24.0)                       # plate points each walk carries him
MARCH_HIPS = (0.0, 0.17, -0.06)                              # his hips' joint at standing rest (world)
# Sideways across the screen: a hop-turn to face your right, then walk, turn around, walk, turn
# around, twice, and a last hop-turn back to face you. Each walk is four stomps; each turn a hop,
# half a turn back and forth so his face sweeps past you.
MARCH_ACROSS = math.degrees(math.atan2(_view()[0][0], _view()[0][2]))   # his heading to walk to your right
MARCH_MOVES = [("hop", 42, 58, MARCH_ACROSS),
               ("walk", 58, 130, MARCH_WALKS[0] * POINT), ("hop", 130, 148, -180.0),
               ("walk", 148, 220, MARCH_WALKS[1] * POINT), ("hop", 220, 238, 180.0),
               ("walk", 238, 310, MARCH_WALKS[2] * POINT), ("hop", 310, 328, -180.0),
               ("walk", 328, 400, MARCH_WALKS[3] * POINT), ("hop", 400, 418, 180.0 - MARCH_ACROSS)]
MARCH_SIDE = -MARCH_ACROSS  # degrees the sign turns on its stick once he walks across: out to his near
                            # side, so walking to your right it faces you square-on
MARCH_KNEE = 0.085          # world units a stomping foot lifts (Walter: "stompier")
MARCH_SLAM = 0.73           # the lift's timing: up quickly, slammed down faster than it rose
MARCH_DUST = 10             # frames the app's dust kicks up at a stomping foot
MARCH_HOP_HEIGHT = 0.040    # world units his feet leave the desk in a hop-turn
# As he spins, his picket fist comes forward and a little down and the sign whirls about the stick:
# behind him the sign reads higher in the plate (the camera looks down) and would pass the plate's
# top or slice his head, and a fist swung down behind him bends his wrist past his pads' strain.
MARCH_DIP = 10.0            # plate points the picket swings down at the top of the hop
MARCH_SPIN = (2.0, -30.0)   # degrees it leans (back upright: tipped in, the stick meets his belly) and twists
                            # about the stick at the top of the hop
MARCH_SPIN_FORWARD = 12.0   # plate points his picket fist comes forward at the top of the hop
# The note's centre (plate points, his spot facing you): lifted from where it rests, dipped low in
# his near paw (the toss's wind-up, SetDown's catch 7 pt right), swung up and let go, up beside his
# head; the stick catches it at MARCH_SHOVE. Off the stick at MARCH_FLING it is hurled down out in
# front of his face and belly (MARCH_THROWN), flipping face up as it goes, slaps down flat in front
# of where it stood and bounces.
MARCH_TOSS = [(17, (41.0, 46.0, 61.0)), (MARCH_HEAVE, (46.0, 104.0, 70.0)), (25, (38.0, 148.0, 72.0)),
              (28, (46.0, 180.0, 52.0)), (30, (52.0, 176.0, 44.0))]     # out in front until it clears his head
MARCH_THROWN = [(431, (50.0, 118.0, 84.0)), (433, (42.0, 60.0, 86.0))]   # out in front of his face
MARCH_CARRY_TILT = [(MARCH_GRAB, 12.0), (17, 0.0)]       # degrees it leans back in his paw (it rests at 12)
MARCH_TOSS_FLUTTER = [(MARCH_HEAVE, 0.0), (26, -8.0), (30, 5.0), (MARCH_SHOVE, 0.0)]     # degrees of tilt in flight
MARCH_FLAT = -90.0   # its tilt lying flat, face up, its top edge away from you
MARCH_THROW_TILT = [(MARCH_FLING, 0.0), (432, -10.0), (434, -60.0), (MARCH_LANDS, MARCH_FLAT), (438, -84.0), (441, MARCH_FLAT),
                    (443, -88.0), (MARCH_SETTLED, MARCH_FLAT)]   # flipping face up once past his face, then flapping as it bounces
MARCH_CATCHING = 27   # his arms leave the toss for the picket
MARCH_HURLED = 432    # his arms have left the picket for the throw's follow-through
MARCH_PICKET = dict(lean=-1.0, reach=0.26)   # a short picket: pumped up beside his head, a longer stick
                                              # carries the note past the plate's top
# His sign arm pumps the sign on the beat: the picket fist up beside his head as each foot stomps,
# down at his shoulder between (plate, facing you; carried round with him). Raised straight up beside
# his head, the fist bends his wrist past his pads' strain; held out ahead of him it stays easy. Held
# out to his side, the stick clears his cheek going up and the handle's end clears his belly.
MARCH_RAISED = dict(up=(36.0, 96.0, 14.0), down=(32.0, 86.0, 10.0))
MARCH_ARM_FORWARD = 36.0    # plate points his sign fist sits forward of those, along the way he faces
MARCH_FREE = (152.0, 98.0, 6.0)   # his empty far fist, calm at his side (plate, facing you)
# Brandishing: on each stomp the sign's top rocks to your right, a little on his right foot and
# further on his left, and it twists about the stick one way, then the other, like a shaken flag.
# Walking left his sign arm is on his far side, where the camera looking down reads the note higher:
# the bigger rock on the left-foot stomp keeps it under the plate's top.
MARCH_SHAKE = (-8.0, -12.0)        # degrees of lean (+ = top to your left): right-foot stomp, left-foot stomp
MARCH_TWIST = 8.0                  # degrees it twists about the stick each way
MARCH_BRANDISH = {38: (-5.0, -20.0), 421: (-5.0, -20.0)}  # facing you, at the catch and at the end (twisted
                                                          # the other way, its corner swings onto his head)
# Squashes (crouch, world units): the grab, the toss's wind-up, and the throw: down into it and
# out of it by the time the note tips back (moving, his belly's spring would sway it into the note
# resting 1.5 pt away). Rising onto his toes over-stretches his flanks: the toss and the catch hop
# instead (plate points his feet leave the desk).
MARCH_SQUASH = [(MARCH_GRAB, 0.0), (15, 0.011), (18, 0.030), (21, 0.0), (421, 0.0), (423, 0.014), (425, 0.0),
                (MARCH_FLING, 0.010), (MARCH_LANDS, 0.012), (440, 0.008), (448, 0.004), (456, 0.0)]
# Walter: "an angrier throw". He crouches and jumps into the wind-up, the sign up high, and comes
# down with the throw.
MARCH_HOPS = [(19, 0.0), (MARCH_HEAVE, 3.0), (25, 0.0), (MARCH_SHOVE, 0.0), (35, 3.0), (38, 0.0),
              (423, 0.0), (426, 4.0), (MARCH_FLING, 0.0)]
# The throw: he leans back as he winds up and only a little into the throw, turning square-on: his
# head over the note at his feet would dip into it (upright, it clears the resting note by 1.5 pt).
MARCH_WINDUP_PITCH = [(421, 0.0), (425, -6.0), (MARCH_FLING, 2.0)]
MARCH_THROW_PITCH = [(MARCH_FLING, 2.0), (432, 3.0), (440, 1.0), (448, 0.0)]
MARCH_THROW_YAW = [(MARCH_FLING, OVERHEAD["yaw"]), (450, 0.0)]
# Square-on at his spot for the pickup: his body keeps still until his paw has the note (moving, his
# belly's spring sways it into the note resting 1.5 pt away), then he leans into the wind-up and
# twists into the toss.
MARCH_PICKUP_YAW = [(18, 0.0), (MARCH_HEAVE, -16.0), (28, -28.0)]
MARCH_PICKUP_PITCH = [(MARCH_GRAB, 0.0), (15, 5.0), (18, 7.0), (MARCH_HEAVE, -4.0), (28, 0.0)]
# The anger vein pops on as he glares at the note and holds until the steaming glare is over; a
# huff of steam from his nostrils on each stomp and twice in the glare (app marks, in DeskMotion).
MARCH_VEIN = [(6, 0.0), (14, 1.0), (423, 1.0), (MARCH_FLING, 1.5), (449, 1.5), (458, 1.0), (464, 1.0), (476, 0.0)]   # swelling at the throw
MARCH_PUFF = 14       # frames a huff lasts
# His face per key (yaw, tilt, nod, jaw, cheek, lid, pout); the march's keys glare, cheeks puffed,
# nodding into each stomp. Square-on before the catch, his head turns 16 deg to see you.
MARCH_FACE = {
    0: (0, 0, 0, 0, 0, 0, 0), 6: (-16, 4, -2, 4, .8, .5, .9), MARCH_GRAB: (-8, 0, 14, 6, .8, .3, .6),
    18: (-6, 0, 8, 6, .9, .4, .7), MARCH_HEAVE: (-6, 0, -12, 14, .8, .2, .4), 28: (0, 0, -14, 12, .8, .2, .4),
    MARCH_SHOVE: (0, 0, -6, 8, 1.0, .4, .7), 38: (0, 4, -2, 4, 1.0, .55, .9), 421: (0, 4, -2, 4, 1.0, .55, .9),
    423: (0, 0, -4, 10, 1.0, .4, .7), 426: (0, 0, -10, 20, 1.0, .45, .5), MARCH_FLING: (0, 0, 8, 12, 1.0, .6, .9),
    MARCH_LANDS: (0, 0, 4, 2, 1.0, .75, 1.0), 441: (-4, 0, 4, 6, 1.0, .6, .9), 449: (-6, 0, 6, 2, 1.0, .7, 1.0),
    458: (0, 4, -2, 4, .95, .55, .85), 470: (0, 0, 0, 2, .5, .3, .4),
    MARCH_END: (0, 0, 0, 0, 0, 0, 0)}


def _march_steps():
    """(lift-off beat, landing beat, side, the beat whose pose his foot lands under, "stomp"): four
    even stomps per walk, near foot first, the last one closing his feet; one more facing you."""
    steps = []
    for kind, start, stop, _ in MARCH_MOVES:
        if kind == "walk":
            for k in range(4):
                s = start + k * MARCH_BEAT
                steps.append((s, s + 14, "RL"[k % 2], float(stop if k == 3 else min(stop, s + 23)), "stomp"))
    return steps


MARCH_STEPS = _march_steps()
# Every foot event in time order: his stomps, and the hop-turns that carry both feet round with him.
# As the note hits the desk his far foot stomps, in place (his near foot is behind the note), and
# stomps again in a tantrum.
MARCH_FINALE = (MARCH_FLING, MARCH_LANDS, "L", float(MARCH_LANDS), "stomp")
MARCH_TANTRUM = (441, 449, "L", 449.0, "stomp")
MARCH_STOMPS = MARCH_STEPS + [MARCH_FINALE, MARCH_TANTRUM]
MARCH_FOOTWORK = sorted(MARCH_STOMPS + [(start, stop, "both", float(stop), "hop")
                                       for kind, start, stop, _ in MARCH_MOVES if kind == "hop"])
# The pump: up as each foot stomps (rising fast into it, a beat's hold), down mid-step and mid-hop;
# up at the brandishes and the throw's wind-up; the throw swings it down.
def _march_raise_keys():
    keys = {MARCH_SHOVE: 0.5, 38: 1.0, 40: 1.0, 421: 1.0, 423: 1.0, 426: 1.0, MARCH_FLING: 0.3}   # up high through the jump
    for kind, start, _, _ in MARCH_MOVES:
        if kind == "hop":
            keys[start + 9] = 0.0
    for start, landing, *_ in MARCH_STEPS:
        keys.update({(start + landing) // 2: 0.0, landing - 3: 0.55, landing: 1.0, landing + 3: 0.97})
    return sorted(keys.items())


# The brandish (degrees of rock, of twist): it hits on each stomp and swings a little past as his arm
# stops, upright again mid-step; the hops whirl it (MARCH_SPIN, by how high he is).
def _march_shake_keys():
    keys = {MARCH_SHOVE: (0.0, 0.0), 426: (0.0, 0.0), MARCH_FLING: (0.0, 0.0)}
    for beat, (lean, twist) in MARCH_BRANDISH.items():
        keys.update({beat: (lean, twist), beat + 2: (1.1 * lean, 1.2 * twist)})
    for kind, start, stop, _ in MARCH_MOVES:
        if kind == "hop":
            keys.update({start + 3: (0.0, 0.0), stop: (0.0, 0.0)})
    for start, landing, side, *_ in MARCH_STEPS:
        lean, twist = (MARCH_SHAKE[0], MARCH_TWIST) if side == "R" else (MARCH_SHAKE[1], -MARCH_TWIST)
        keys.update({(start + landing) // 2: (0.0, 0.0), landing: (lean, twist), landing + 3: (1.1 * lean, 1.3 * twist)})
    items = sorted(keys.items())
    return [(t, v[0]) for t, v in items], [(t, v[1]) for t, v in items]


# His face (yaw, tilt, nod, jaw, cheek, lid, pout): a glare, nodding into each stomp, through the
# special keys; his tail swishes to the stomping foot's side.
def _march_face_tracks():
    keys = {}
    for start, landing, _, _, kind in MARCH_FOOTWORK:
        nod = 9 if kind == "stomp" else 5
        keys.update({landing: (0, 0, nod, 4, 1.0, .55, .9), (start + landing) // 2: (0, 0, -3, 4, 1.0, .55, .9)})
    keys.update(MARCH_FACE)
    items = sorted(keys.items())
    return [[(t, float(v[i])) for t, v in items] for i in range(7)]


MARCH_RAISE_KEYS = _march_raise_keys()
MARCH_ROCK, MARCH_TWISTS = _march_shake_keys()
MARCH_FACE_TRACKS = _march_face_tracks()
MARCH_SWISH = tuple(sorted({**{(s + c) // 2: 0.0 for s, c, *_ in MARCH_STEPS},
                            **{c: (.6 if side == "R" else -.6) for _, c, side, *_ in MARCH_STEPS},
                            MARCH_LANDS: .9, 442: -.5, 449: .6, 458: -.3, 470: 0.0}.items()))
MARCH_HUFFS = sorted({c for _, c, *_ in MARCH_STOMPS} | {466})


def march_heading(beat):
    """Degrees his hips have turned about up (negative: toward his near side): each hop-turn
    swings him half round while his feet are off the desk."""
    heading = 0.0
    for kind, start, stop, amount in MARCH_MOVES:
        if kind == "hop" and beat > start:
            heading += amount * _io((beat - start - 2) / (stop - start - 4))
    return heading


def march_place(beat):
    """His hips' offset on the desk from where he started (world): each walk carries him forward,
    the way he faces, at an even pace."""
    place = (0.0, 0.0, 0.0)
    for kind, start, stop, amount in MARCH_MOVES:
        if kind == "walk" and beat > start:
            forward = _rotate((0.0, 0.0, 1.0), (0.0, 1.0, 0.0), march_heading(start))
            place = _add(place, _scale(forward, amount * min(1.0, (beat - start) / (stop - start))))
    return place


def _march_carry(beat):
    """Map world points and directions from his standing rest to where the march has taken his
    hips by `beat`, so poses measured facing you turn and travel with him: (point, direction)."""
    heading, move = march_heading(beat), march_place(beat)
    up = (0.0, 1.0, 0.0)
    return (lambda x: _add(_rotate(_add(x, _scale(MARCH_HIPS, -1)), up, heading), MARCH_HIPS, move),
            lambda v: _rotate(v, up, heading))


def _march_foot(side, beat):
    """`side`'s foot: the beat whose pose it last landed under, and the event moving it now (or
    None while it is planted) with how far through it is."""
    at = 0.0
    for event in MARCH_FOOTWORK:
        start, landing, who, to, _ = event
        if who not in (side, "both"):
            continue
        if beat <= start:
            break
        if beat < landing:
            return at, event, (beat - start) / (landing - start)
        at = to
    return at, None, 0.0


def _march_bob(beat):
    """Crouch (world units; negative rises): up on his toes mid-stomp and a squash as it lands; a
    crouch before each hop-turn and a squash as he lands it."""
    for start, landing, _, _, kind in MARCH_FOOTWORK:
        if kind == "hop":
            if start <= beat < start + 3:
                return 0.018
            if landing <= beat < landing + 6:
                return 0.022 * (1 - (beat - landing) / 6)
        else:
            if start <= beat < landing:
                return -0.010 * math.sin(math.pi * (beat - start) / (landing - start))
            if landing <= beat < landing + 7:
                return 0.026 * (1 - _io((beat - landing) / 7))
    return 0.0


def _march_air(beat):
    """How high his feet are off the desk in a hop-turn (world units)."""
    for kind, start, stop, _ in MARCH_MOVES:
        if kind == "hop" and start + 3 <= beat < stop:
            return MARCH_HOP_HEIGHT * math.sin(math.pi * (beat - start - 3) / (stop - start - 3))
    return 0.0


def _march_walk(p, beat):
    """Carry his hips along the march and his feet from footprint to footprint: a stomping foot
    keeps the facing it landed with; in a hop-turn both feet turn round with him in the air."""
    r = p.rig
    heading, body = march_heading(beat), march_place(beat)
    # The window stays put (Walter): he paces about his own patch of the desk inside it.
    p.travel = 0.0
    p.move("Hips", *body)
    p.bounce(_march_air(beat))
    into_hips = r.quat(1, -heading)
    for side in "RL":
        i = p.lookup["Hip." + side]
        anchor = p.loc[i]

        def footprint(t):
            return r.add(march_place(t), r.rotate(r.quat(1, march_heading(t)), anchor))

        def local(world, t):
            return r.rotate(r.quat(1, -march_heading(t)), r.add(world, r.scale(march_place(t), -1)))
        at, event, u = _march_foot(side, beat)
        if event is None:
            here, lift, turned = r.rotate(into_hips, r.add(footprint(at), r.scale(body, -1))), 0.0, march_heading(at)
        elif event[4] == "hop":
            here = r.mix(local(footprint(at), event[0]), anchor, _io(u))
            lift, turned = 0.0, heading + (march_heading(at) - march_heading(event[0])) * (1 - _io(u))
        else:
            world = r.mix(footprint(at), footprint(event[3]), _io(u))
            here = r.rotate(into_hips, r.add(world, r.scale(body, -1)))
            lift, turned = march_foot_lift(u), march_heading(event[3])
        p.loc[i] = r.add(here, (0, lift, 0))
        p.turn("Hip." + side, yaw=turned - heading, pitch=-26 * lift / MARCH_KNEE)
    hips = p.lookup["Hips"]
    p.rot[hips] = r.multiply(p.rot[hips], r.quat(1, heading))


def march_raise(beat):
    """How high his sign arm holds the sign (0 down at his shoulder .. 1 up beside his head)."""
    return _track(beat, MARCH_RAISE_KEYS)


def march_side(beat):
    """Degrees the sign has turned on its stick from facing you: out to his near side once he faces
    across (the first hop-turn), back as he turns to face you (the last)."""
    hops = [(start, stop) for kind, start, stop, _ in MARCH_MOVES if kind == "hop"]
    (a, b), (c, d) = hops[0], hops[-1]
    return MARCH_SIDE * _io((beat - a - 2) / (b - a - 4)) * (1 - _io((beat - c - 2) / (d - c - 4)))


def _march_shake(beat):
    """How he brandishes the sign at `beat`: (degrees it leans, + = top to your left; degrees it
    twists about the stick)."""
    spin = _march_air(beat) / MARCH_HOP_HEIGHT
    return (_track(beat, MARCH_ROCK) + MARCH_SPIN[0] * spin, _track(beat, MARCH_TWISTS) + MARCH_SPIN[1] * spin)


def _march_turn(beat):
    """The picket sign's turn about up from his forward: out to his side, brandished."""
    return _turn_to_you() + march_side(beat) + _march_shake(beat)[1]


def _march_fist(beat, carry):
    """Where his picket fist grips the stick (world, before his chest's ride): pumped from his
    shoulder to beside his head, out ahead of him, swung forward and down at the top of a hop."""
    spin = _march_air(beat) / MARCH_HOP_HEIGHT
    u = march_raise(beat)
    fist = tuple(a + (b - a) * u for a, b in zip(MARCH_RAISED["down"], MARCH_RAISED["up"]))
    forward = MARCH_ARM_FORWARD * (1 - spin) + MARCH_SPIN_FORWARD * spin
    return _add(carry[0](_plate(*fist)), (0.0, -MARCH_DIP * POINT * spin, 0.0), carry[1]((0.0, 0.0, forward * POINT)))


def _march_stick(beat, carry):
    """The picket's stick through his fist (world, unit): tipped by its lean and the brandish's rock."""
    right, up, _ = _view()
    lean = math.radians(MARCH_PICKET["lean"] + _march_shake(beat)[0])
    return carry[1](_unit(_add(_scale(up, math.cos(lean)), _scale(right, -math.sin(lean)))))


def march_picket_centre(beat):
    """The note's centre on the picket at `beat` (world), from where his fist means to be: the toss
    drops it there and the fling throws it from there (as board_corners mounts it)."""
    carry = _march_carry(beat)
    axis = _march_stick(beat, carry)
    facing = _rotate(carry[1]((0.0, 0.0, 1.0)), (0.0, 1.0, 0.0), _march_turn(beat))
    normal = _unit(_add(facing, _scale(axis, -_dot(facing, axis))))
    return _add(_march_fist(beat, carry), _scale(axis, STICK_ABOVE + MARCH_PICKET["reach"] + BOARD_H / 2),
                _scale(normal, STICK_R + BOARD_T / 2))


MARCH_TOSS_PATH = ([(MARCH_GRAB, _resting_centre(REST_BOARD["tilt"]))] + [(t, _plate(*c)) for t, c in MARCH_TOSS]
                   + [(MARCH_SHOVE, march_picket_centre(float(MARCH_SHOVE)))])
MARCH_THROW_PATH = ([(426, march_picket_centre(426.0)), (MARCH_FLING, march_picket_centre(float(MARCH_FLING)))]
                    + [(t, _plate(*c)) for t, c in MARCH_THROWN]
                    + [(MARCH_LANDS, _flat_centre()), (438, _add(_flat_centre(), (0.0, 5 * POINT, 0.0))),
                       (441, _flat_centre()), (443, _add(_flat_centre(), (0.0, 1.5 * POINT, 0.0))), (MARCH_SETTLED, _flat_centre())])


def march_carried(beat):
    """The note in his near paw from the grab to the toss: (centre, world; degrees it leans back).
    The toss's flight carries on along the same path."""
    return _path(beat, MARCH_TOSS_PATH), _track(beat, MARCH_CARRY_TILT)


def march_vein(beat):
    """How strongly the app draws his anger vein (0..1)."""
    return _track(beat, MARCH_VEIN)


def march_puff(beat):
    """How far through a huff of steam from his nostrils he is (0..1), or -1 with none."""
    for huff in reversed(MARCH_HUFFS):
        if huff <= beat:
            age = (beat - huff) / MARCH_PUFF
            return age if age < 1.0 else -1.0
    return -1.0


def march_foot_lift(u):
    """How high a stomping foot is (world units) `u` of the way through its step: a high knee,
    up quickly and slammed down."""
    return MARCH_KNEE * math.sin(math.pi * max(0.0, min(1.0, u)) ** MARCH_SLAM)


def march_slam(beat):
    """How far through the dust bursting out from under the slammed-down note the app is (0..1),
    or -1 with none."""
    age = (beat - MARCH_LANDS) / MARCH_SLAM_DUST
    return age if 0.0 <= age < 1.0 else -1.0


def march_stomp(beat):
    """Which foot just stomped ("R"/"L") and how far through its dust the app is (0..1), or
    (None, -1) with none."""
    for _, landing, side, *_ in reversed(MARCH_STOMPS):
        if landing <= beat:
            age = (beat - landing) / MARCH_DUST
            return (side, age) if age < 1.0 else (None, -1.0)
    return None, -1.0


def _march_pickup(p, beat, crouch):
    """Square-on at his spot: a glare, his near paw snatches the note's top edge, dips it low (the
    wind-up) and swings it up into the toss, following through; his far arm comes up with it."""
    p.turn("Belly", yaw=_track(beat, MARCH_PICKUP_YAW), pitch=_track(beat, MARCH_PICKUP_PITCH))
    p.crouch(crouch)
    p.bounce(_track(beat, MARCH_HOPS) * POINT)

    def carrying(at):
        def pose(q):
            centre, tilt = march_carried(at)
            grip_to(q, "R", *_top_pinch(_board_frame(centre, tilt)), OVERHEAD["stretch"])
        return pose

    def reaching(side, point):
        return lambda q: _reach_plate(q, side, _plate(*point))
    _arm(p, "R", [(4, _rest, _io), (MARCH_GRAB, carrying(beat), _held), (MARCH_HEAVE, carrying(MARCH_HEAVE), _io),
                  (25, reaching("R", (50.0, 118.0, 50.0)), _io), (29, reaching("R", (52.0, 84.0, 8.0)), _held)], beat)
    _arm(p, "L", [(16, _rest, _io), (MARCH_HEAVE, reaching("L", (128.0, 130.0, 10.0)), _io),
                  (28, reaching("L", MARCH_FREE), _held)], beat)


def _march_picket(p, carry, beat, crouch):
    """The picket in his near fist (Task 8's side picket), turned and carried with him, pumped and
    brandished on the stomps; his empty far fist calm at his side."""
    p.turn("Belly", yaw=OVERHEAD["yaw"], pitch=_track(beat, MARCH_WINDUP_PITCH))
    _, chest_rest = p.world(p.lookup["Belly"])
    p.crouch(crouch)
    p.bounce(_track(beat, MARCH_HOPS) * POINT)
    _, chest = p.world(p.lookup["Belly"])
    ride = _add(chest, _scale(chest_rest, -1))
    fist_on_stick(p, _add(_march_fist(beat, carry), ride), MARCH_PICKET["lean"], _march_stick(beat, carry))
    _reach_plate(p, "L", _add(carry[0](_plate(*MARCH_FREE)), ride))


def _march_throw(p, carry, beat, crouch):
    """The throw's follow-through: his near arm swings on down after the note, his far arm out for
    balance; he straightens, turns square-on and both arms come home to standing rest."""
    p.turn("Belly", yaw=_track(beat, MARCH_THROW_YAW), pitch=_track(beat, MARCH_THROW_PITCH))
    p.crouch(crouch)

    def reaching(side, point):
        return lambda q: _reach_plate(q, side, carry[0](_plate(*point)))
    _arm(p, "R", [(MARCH_FLING, reaching("R", (46.0, 96.0, 34.0)), _io), (432, reaching("R", (40.0, 66.0, 58.0)), _io),
                  (440, reaching("R", (44.0, 74.0, 42.0)), _io), (456, _rest, _io)], beat)
    _arm(p, "L", [(MARCH_FLING, reaching("L", MARCH_FREE), _io), (434, reaching("L", (150.0, 100.0, -4.0)), _io),
                  (456, _rest, _io)], beat)


def _march_face(p, beat):
    yaw, tilt, nod, jaw, cheek, lid, pout = (_track(beat, keys) for keys in MARCH_FACE_TRACKS)
    p.look(yaw=yaw, tilt=tilt, nod=nod)
    p.turn("LowerJaw", pitch=jaw)
    p.cheek, p.lid, p.pout = cheek, lid, pout
    p.tail(MARCH_SWISH, yaw=14)


def march_board(beat):
    if beat < MARCH_GRAB:
        return _resting_board(REST_BOARD["tilt"])
    if beat < MARCH_HEAVE:
        return _pose(grip="top", hand="R", inset=REST_BOARD["inset"] * POINT, push=0.0, lift=0.0)
    if beat < MARCH_SHOVE:
        return _pose(grip="air", offset=_path(beat, MARCH_TOSS_PATH), turn=_turn_to_you(),
                     tilt=_track(beat, MARCH_TOSS_FLUTTER), push=0.0, lift=0.0)
    if beat < MARCH_FLING:
        return _pose(grip="picket", stick=True, hand="R", turn=_march_turn(beat), reach=MARCH_PICKET["reach"],
                     push=0.0, lift=0.0)
    if beat < MARCH_SETTLED:
        return _pose(grip="air", offset=_path(beat, MARCH_THROW_PATH), turn=_turn_to_you(),
                     tilt=_track(beat, MARCH_THROW_TILT), push=0.0, lift=0.0)
    return _pose(grip="air", offset=_flat_centre(), turn=_turn_to_you(), tilt=MARCH_FLAT, push=0.0, lift=0.0)


def march_act(p):
    """Life_SignMarch: onto the picket, a stomping picket line back and forth, thrown down."""
    beat = p.frame
    _march_walk(p, beat)
    carry = _march_carry(beat)
    crouch = _track(beat, MARCH_SQUASH) + _march_bob(beat)

    def pickup(q):
        _march_pickup(q, beat, crouch)

    def picket(q):
        _march_picket(q, carry, beat, crouch)

    def throw(q):
        _march_throw(q, carry, beat, crouch)
    if beat < MARCH_CATCHING:
        pickup(p)
    elif beat < MARCH_SHOVE:
        _blend(p, pickup, picket, _io((beat - MARCH_CATCHING) / (MARCH_SHOVE - MARCH_CATCHING)))
    elif beat < MARCH_FLING:
        picket(p)
    elif beat < MARCH_HURLED:
        _blend(p, picket, throw, _io((beat - MARCH_FLING) / (MARCH_HURLED - MARCH_FLING)))
    else:
        throw(p)
    _march_face(p, beat)
