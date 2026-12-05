import json
import math
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))

import idle_life  # noqa: E402
import sign_acting  # noqa: E402
from sign_acting import BOARD_H, BOARD_W, BoardPose, board_corners, ink_frames, normalize_board  # noqa: E402

NEAR, FAR = (-0.18, 0.62, 0.30), (0.18, 0.62, 0.30)
FORWARD, UP = (0.0, 0.0, 1.0), (0.0, 1.0, 0.0)


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def length(a):
    return math.sqrt(dot(a, a))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def held(**changes):
    base = dict(grip="both", flip=0.0, tilt=0.0, lift=0.0, offset=(0.0, 0.0, 0.0), stick=False, visible=True)
    base.update(changes)
    return BoardPose(**base)


class SignGeometry(unittest.TestCase):
    def test_board_is_rectangle(self):
        for pose in (held(), held(flip=63, tilt=-12, lift=0.05), held(grip="R", offset=(0.1, 0.2, 0.05))):
            tl, tr, br, bl = board_corners(pose, NEAR, FAR, FORWARD, UP)
            self.assertAlmostEqual(length(sub(tr, tl)), BOARD_W, places=6)
            self.assertAlmostEqual(length(sub(bl, tl)), BOARD_H, places=6)
            self.assertAlmostEqual(dot(sub(tr, tl), sub(bl, tl)), 0.0, places=6)
            self.assertAlmostEqual(dot(sub(br, tr), sub(tl, tr)), 0.0, places=6)

    def test_two_paw_board_stays_upright(self):
        # Whichever way the paw line runs, the top edge stays above the bottom one.
        for near, far in ((NEAR, FAR), (FAR, NEAR)):
            tl, tr, br, bl = board_corners(held(), near, far, FORWARD, UP)
            self.assertGreater(tl[1], bl[1])
            self.assertGreater(dot(cross(sub(tr, tl), sub(tl, bl)), FORWARD), 0)

    def test_picket_rides_above_paws(self):
        low = (0.02, 0.58, 0.32)
        for lean in (0.0, 20.0, -15.0):
            # The stick runs from the grip socket in his paw up through a second point on it.
            a = math.radians(lean)
            high = (low[0] - 0.1 * math.sin(a), low[1] + 0.1 * math.cos(a), low[2])
            tl, tr, br, bl = board_corners(held(grip="picket", stick=True), low, high, FORWARD, UP)
            axis = sub(tl, bl)
            angle = math.degrees(math.acos(dot(axis, UP) / length(axis)))
            self.assertAlmostEqual(angle, abs(lean), places=4)
            # A stick leaning to the viewer's left carries the placard's top that way.
            if lean > 0:
                self.assertLess(tl[0], bl[0])
            bottom = tuple((a + b) / 2 for a, b in zip(bl, br))
            self.assertGreater(bottom[1], low[1])    # where the stick meets the board, above his paw
            self.assertGreater(dot(cross(sub(tr, tl), sub(tl, bl)), FORWARD), 0)
            grip = low                                 # the near (R) paw holds the stick
            off_line = sub(sub(bottom, grip), tuple(c * dot(sub(bottom, grip), axis) / dot(axis, axis) for c in axis))
            self.assertLess(length(off_line), 0.03)   # the stick runs from his paws to the board

    def test_picket_stays_upright_when_the_grip_points_down(self):
        low, below = (0.02, 0.58, 0.32), (0.02, 0.48, 0.32)
        tl, _, _, bl = board_corners(held(grip="picket", stick=True), low, below, FORWARD, UP)
        self.assertGreater(tl[1], bl[1])

    def _mid_plane(self, corners):
        tl, tr, br, bl = corners
        x, y = sub(tr, tl), sub(tl, bl)
        x, y = tuple(c / length(x) for c in x), tuple(c / length(y) for c in y)
        n = cross(x, y)
        n = tuple(c / length(n) for c in n)
        back = lambda p: tuple(a - sign_acting.BOARD_T / 2 * c for a, c in zip(p, n))
        return [back(c) for c in corners], x, y, n

    def _off_line(self, point, a, b):
        d = sub(b, a)
        d = tuple(c / length(d) for c in d)
        o = sub(point, a)
        return length(tuple(oc - dot(o, d) * dc for oc, dc in zip(o, d)))

    def test_sides_grip_puts_each_socket_on_a_side_edge(self):
        # HELP: his paws hold the board's two side edges, `inset` below its top.
        near, far = (-0.40, 0.50, 0.40), (0.40, 0.50, 0.40)
        corners = board_corners(held(grip="sides", inset=0.1), near, far, FORWARD, UP)
        (tl, tr, br, bl), x, y, n = self._mid_plane(corners)
        self.assertLess(self._off_line(near, tl, bl), 1e-6)
        self.assertLess(self._off_line(far, tr, br), 1e-6)
        self.assertAlmostEqual(dot(sub(tl, near), y), 0.1, places=6)
        self.assertAlmostEqual(length(sub(tr, tl)), sign_acting.BOARD_W, places=6)
        self.assertGreater(dot(n, FORWARD), 0.999)

    def test_bottom_grip_puts_both_sockets_on_the_bottom_edge(self):
        # Overhead: both paws on the bottom edge, `inset` in from each corner.
        near, far = (-0.35, 1.10, 0.10), (0.35, 1.10, 0.10)
        corners = board_corners(held(grip="bottom", inset=0.05), near, far, FORWARD, UP)
        (tl, tr, br, bl), x, y, n = self._mid_plane(corners)
        for paw in (near, far):
            self.assertLess(self._off_line(paw, bl, br), 1e-6)
        self.assertAlmostEqual(dot(sub(near, bl), x), 0.05, places=6)
        self.assertAlmostEqual(dot(sub(br, far), x), 0.05, places=6)
        self.assertGreater(dot(n, FORWARD), 0.999)
        self.assertGreater(tl[1], bl[1])

    def test_edge_grips_face_you_whichever_paw_is_on_your_left(self):
        # Mirrored, his near paw is on your right: the board still faces you, upright.
        near, far = (0.40, 0.50, 0.40), (-0.40, 0.50, 0.40)
        for grip in ("sides", "bottom"):
            (tl, tr, br, bl), x, y, n = self._mid_plane(board_corners(held(grip=grip, inset=0.05), near, far, FORWARD, UP))
            self.assertGreater(dot(n, FORWARD), 0.999)
            self.assertGreater(tl[1], bl[1])

    def test_hinge_grip_swings_the_board_about_its_bottom_edge(self):
        # Writing: his far paw pinches the bottom edge, inset from the right corner, and the
        # board swings about that edge: upright facing you, or out over his face, face down.
        socket = (0.30, 1.10, 0.0)
        for tilt in (0.0, 90.0):
            corners = board_corners(held(grip="hinge", inset=0.2, tilt=tilt), socket, socket, FORWARD, UP)
            (tl, tr, br, bl), x, y, n = self._mid_plane(corners)
            self.assertLess(self._off_line(socket, bl, br), 1e-6)
            self.assertAlmostEqual(dot(sub(br, socket), x), 0.2, places=6)
            if tilt == 0.0:
                self.assertGreater(dot(n, FORWARD), 0.999)
                self.assertGreater(tl[1], bl[1])
            else:
                self.assertGreater(-dot(n, UP), 0.999)              # his writing side faces down at him
                self.assertGreater(dot(sub(tl, bl), FORWARD), 0.0)  # reaching out over his face

    def test_top_grip_hangs_the_board_from_his_far_paw(self):
        # Writing in front of him: his far (left, +x) paw pinches the top edge, `inset` from the
        # corner on its side; the board hangs below, facing `turn` from his forward.
        socket = (0.40, 0.70, 0.30)
        for turn in (0.0, 180.0):
            corners = board_corners(held(grip="top", inset=0.1, turn=turn), (-0.2, 0.6, 0.3), socket, FORWARD, UP)
            (tl, tr, br, bl), x, y, n = self._mid_plane(corners)
            self.assertLess(self._off_line(socket, tl, tr), 1e-6)
            paw_corner = tr if dot(x, (1.0, 0.0, 0.0)) > 0 else tl
            self.assertAlmostEqual(length(sub(paw_corner, socket)), 0.1, places=6)
            self.assertGreater(dot(n, FORWARD) * (1 if turn == 0.0 else -1), 0.999)
            self.assertGreater(tl[1], bl[1])

    def test_one_paw_board_turns_with_his_paw(self):
        # A board in one paw rides that paw's edge socket, orientation included: if his wrist
        # turns, the board turns with it (no flesh slipping into the cardboard mid-blend).
        socket = (0.40, 0.70, 0.30)
        tip = math.radians(12)
        axis = (math.cos(tip), math.sin(tip), 0.0)          # along the edge, tipped 12 deg
        normal = (0.0, 0.0, -1.0)                           # his fingers' side faces him
        for grip in ("top", "hinge"):
            # His far paw's edge axis runs the other way when it pinches the bottom edge.
            paw_axis = axis if grip == "top" else tuple(-c for c in axis)
            corners = board_corners(held(grip=grip, hand="L", inset=0.1, turn=180.0), socket, socket, FORWARD, UP,
                                    paw=(paw_axis, normal))
            (tl, tr, br, bl), x, y, n = self._mid_plane(corners)
            self.assertGreater(dot(n, normal), 0.999999)
            self.assertGreater(abs(dot(x, axis)), 0.999999)
            edge = (tl, tr) if grip == "top" else (bl, br)
            self.assertLess(self._off_line(socket, *edge), 1e-6)
            self.assertGreater(dot(sub(tl, bl), UP) / length(sub(tl, bl)), 0.9)

    def test_near_paw_board_hangs_from_its_top_edge(self):
        # His near paw pinches the top edge with its fingers on the face toward you: the board
        # hangs below the socket, facing you, the pinch `inset` in from the end on his left (the
        # board off to his right, as SetDown leans it by his near foot).
        socket = (-0.30, 0.50, 0.40)
        normal = (0.0, 0.0, 1.0)                            # his fingers' side faces you
        axis = (1.0, 0.0, 0.0)                              # the near paw: axis x normal points into the board
        corners = board_corners(held(grip="top", hand="R", inset=0.1), socket, socket, FORWARD, UP, paw=(axis, normal))
        (tl, tr, br, bl), x, y, n = self._mid_plane(corners)
        self.assertGreater(dot(n, normal), 0.999999)
        self.assertLess(self._off_line(socket, tl, tr), 1e-6)
        self.assertGreater(dot(sub(tl, bl), UP) / length(sub(tl, bl)), 0.999)
        left_end = tl if tl[0] > tr[0] else tr                 # he faces +z, so his left is +x
        self.assertAlmostEqual(length(sub(socket, left_end)), 0.1, places=6)

    def test_grip_codes_name_the_holding_paw(self):
        code = sign_acting.grip_code
        self.assertEqual(code(held(grip="top", hand="L")), 7.0)
        self.assertEqual(code(held(grip="hinge", hand="L")), 6.0)
        self.assertEqual(code(held(grip="top", hand="R")), 9.0)
        self.assertEqual(code(held(grip="hinge", hand="R")), 8.0)
        self.assertEqual(code(held(grip="picket", hand="L")), 3.0)
        self.assertEqual(code(held(grip="air")), 0.0)

    def test_air_grip_puts_the_board_where_it_flies(self):
        # Tossed: no paw holds it; its centre is `offset`, spun `flip` about its upright axis.
        centre = (0.1, 1.0, 0.0)
        corners = board_corners(held(grip="air", offset=centre, flip=90.0), centre, centre, FORWARD, UP)
        (tl, tr, br, bl), x, y, n = self._mid_plane(corners)
        mid = tuple(sum(c) / 4 for c in zip(tl, tr, br, bl))
        self.assertLess(length(sub(mid, centre)), 1e-6)
        self.assertLess(abs(dot(n, FORWARD)), 1e-6)          # edge-on mid-spin

    def test_picket_stick_follows_the_fist_axis_toward_the_viewer(self):
        # The stick runs exactly through his fist along its grip axis, even when that axis
        # tips toward you: the placard is mounted on the stick, not the stick on the placard.
        near = (0.02, 0.58, 0.32)
        a = tuple(c / length((0.1, 1.0, 0.5)) for c in (0.1, 1.0, 0.5))
        far = tuple(n + 0.1 * c for n, c in zip(near, a))
        tl, tr, br, bl = board_corners(held(grip="picket", stick=True), near, far, FORWARD, UP)
        x, y = sub(tr, tl), sub(tl, bl)
        x, y = tuple(c / length(x) for c in x), tuple(c / length(y) for c in y)
        normal = (x[1] * y[2] - x[2] * y[1], x[2] * y[0] - x[0] * y[2], x[0] * y[1] - x[1] * y[0])
        behind = sign_acting.STICK_R + sign_acting.BOARD_T
        foot = tuple((b + r) / 2 - behind * n for b, r, n in zip(bl, br, normal))
        offset = sub(near, foot)
        along = dot(offset, y)
        self.assertLess(length(tuple(o - along * c for o, c in zip(offset, y))), 1e-6)
        self.assertAlmostEqual(abs(dot(y, a)), 1.0, places=6)

    def test_picket_stick_is_as_thick_as_his_fist_closes(self):
        # The fist's ring was fitted round the parade pennant's 1.45 pt staff.
        self.assertAlmostEqual(sign_acting.STICK_R * 194 / 1.42, 1.45, places=6)

    def test_picket_stick_runs_on_past_his_paw(self):
        # Held high, the stick is longer: it always reaches a little handle below his paw.
        low, high = (0.02, 0.58, 0.32), (-0.02, 0.66, 0.32)
        for reach in (0.0, 0.3):
            pose = held(grip="picket", stick=True, reach=reach)
            self.assertAlmostEqual(sign_acting.stick_length(pose, low, high),
                                   sign_acting.STICK_ABOVE + reach + sign_acting.TAIL)
        self.assertAlmostEqual(sign_acting.stick_length(held(grip="R", stick=True), low, high), 58 * 1.42 / 194)

    def test_picket_turns_with_him(self):
        # The placard turns about its stick: exactly `turn` on an upright stick, and on a
        # leaning one its face stays square to the stick.
        def normal(low, high, turn):
            tl, tr, _, bl = board_corners(held(grip="picket", stick=True, turn=turn), low, high, FORWARD, UP)
            n = cross(sub(tr, tl), sub(tl, bl))
            return tuple(c / length(n) for c in n)
        low, upright = (0.02, 0.58, 0.32), (0.02, 0.68, 0.32)
        self.assertAlmostEqual(math.degrees(math.acos(dot(normal(low, upright, 30.0), normal(low, upright, 0.0)))),
                               30.0, places=4)
        leaning = (-0.02, 0.66, 0.32)
        stick = sub(leaning, low)
        for turn in (0.0, 30.0):
            self.assertAlmostEqual(dot(normal(low, leaning, turn), stick), 0.0, places=9)

    def test_flip_reverses_facing(self):
        def facing(pose):
            tl, tr, _, bl = board_corners(pose, NEAR, FAR, FORWARD, UP)
            return dot(cross(sub(tr, tl), sub(tl, bl)), FORWARD)
        self.assertGreater(facing(held(flip=0)), 0)
        self.assertLess(facing(held(flip=180)), 0)

    def test_ink_windows_inside_clips(self):
        for name, windows in sign_acting.INK.items():
            frames = idle_life.CATALOG[name][1]
            for start, end, part in windows:
                self.assertTrue(0 <= start < end <= frames, (name, start, end, frames))
                self.assertIn(part, (0, 1, 2))

    def test_sign_clips_registered(self):
        self.assertEqual(sign_acting.SIGN_CLIPS, ("Life_SignWrite", "Life_SignHold", "Life_SignSetDown",
                                                 "Life_SignPoint", "Life_SignMarch", "Life_SignDone",
                                                 "Life_SignPutAway"))
        for name in sign_acting.SIGN_CLIPS:
            self.assertIn(name, idle_life.CATALOG)
            self.assertEqual(idle_life.CATALOG[name][0]["family"], "Sign")
            self.assertIn(name, sign_acting.POSES)

    def test_normalize_board_range(self):
        rows = [(40.0, 120.0, 5.0), (150.0, 120.0, 5.0), (150.0, 60.0, 5.0), (40.0, 60.0, 5.0)]
        flat = normalize_board(rows)
        self.assertEqual(len(flat), 8)
        self.assertTrue(all(0.0 <= v <= 1.0 for v in flat))
        # Exported values are rounded to 5 decimals to keep clips.json small.
        self.assertAlmostEqual(flat[0], 40 / 194, places=4)
        self.assertAlmostEqual(flat[1], 120 / 194, places=4)

    def test_board_track_one_row_per_frame(self):
        beats = [float(i) for i in range(0, 300, 7)]
        n = len(beats)
        track = sign_acting.board_track("Life_SignWrite", beats, [NEAR] * n, [FAR] * n, [FORWARD] * n, UP)
        self.assertEqual(len(track), n)
        corners, flags = track[beats.index(105.0)]
        self.assertEqual(len(corners), 4)
        pose = sign_acting.POSES["Life_SignWrite"](105.0)
        code = {"both": 1.0, "sides": 4.0, "bottom": 5.0, "hinge": 6.0, "top": 7.0}.get(pose.grip, 0.0)
        self.assertEqual(flags, (1.0, 0.0, code))  # mid-scribble: out, no stick, his grip
        self.assertEqual(track[0][1][0], 0.0)     # the board is not out before his arms come forward
        stick = (NEAR, (NEAR[0], NEAR[1] + 0.2, NEAR[2]))  # a picket stands upright in his fist
        _, march = sign_acting.board_track("Life_SignMarch", [300.0], [stick[0]], [stick[1]], [FORWARD], UP)[0]
        self.assertEqual(march, (1.0, 1.0, 2.0))  # on the picket: out, the stick on, in his near fist

    def test_write_board_flies_without_jumps(self):
        # Motion pass: once his far paw lets go, the board travels a smooth arc to his crest.
        write, point = sign_acting.POSES["Life_SignWrite"], sign_acting.POINT
        release, land = sign_acting.WRITE_RELEASE, sign_acting.WRITE_LAND
        self.assertEqual(write(release - 0.5).grip, "top")
        flight = [write(b / 2) for b in range(2 * release, 2 * land)]
        self.assertTrue(all(p.grip == "air" and p.visible for p in flight))
        steps = [math.dist(a.offset, b.offset) / point for a, b in zip(flight, flight[1:])]
        self.assertLess(max(steps), 8.0)   # plate points per half beat
        landing = sign_acting._plate(*sign_acting.OVERHEAD["centre"])
        self.assertLess(math.dist(write(land - 0.01).offset, landing) / point, 0.5)
        self.assertEqual(write(land), sign_acting.held_board(land))

    def test_write_board_spins_half_a_turn_in_flight(self):
        write = sign_acting.POSES["Life_SignWrite"]
        flips = [write(b / 2).flip for b in range(2 * sign_acting.WRITE_RELEASE, 2 * sign_acting.WRITE_LAND)]
        self.assertAlmostEqual(flips[0], 180.0, delta=1.0)    # still facing him as it leaves his paw
        self.assertAlmostEqual(flips[-1], 0.0, delta=1.0)     # facing you as it lands
        self.assertTrue(all(a >= b for a, b in zip(flips, flips[1:])))
        self.assertLess(max(a - b for a, b in zip(flips, flips[1:])), 12.0)

    def test_write_pen_writes_each_line_without_jumps(self):
        for start, end, _ in sign_acting.INK["Life_SignWrite"]:
            tips = [sign_acting.write_pen(b / 2) for b in range(2 * start, 2 * end + 1)]
            steps = [math.dist(a, b) for a, b in zip(tips, tips[1:])]
            self.assertLess(max(steps), 2.5, (start, end))     # plate points per half beat
            self.assertEqual(sign_acting.write_pen((start + end) / 2)[2], 0.0)   # felt on the board

    def test_write_pen_lifts_between_lines(self):
        (_, first, _), (second, _, _) = sign_acting.INK["Life_SignWrite"][:2]
        self.assertGreater(sign_acting.write_pen((first + second) / 2)[2], 1.5)

    def test_handoffs_blend_the_board_into_the_air(self):
        # A paw lets go at frame 6 and the baked air path starts 3 pt off where the paw had it:
        # the first air frames ease from the held board's continuation onto the path.
        box = ((0.0, 1.0), (2.0, 1.0), (2.0, 0.0), (0.0, 0.0))
        corners = [[(f + x, y + (3.0 if f >= 6 else 0.0), 0.0) for x, y in box] for f in range(14)]
        flags = [(1.0, 0.0, 7.0)] * 6 + [(1.0, 0.0, 0.0)] * 8
        out = sign_acting.smooth_handoffs(corners, flags)
        self.assertEqual([list(map(tuple, c)) for c in out[:6]], corners[:6])
        self.assertLess(abs(out[6][0][1] - (1.0 + 0.0)), 0.5)     # continues the held board
        steps = [out[f + 1][0][1] - out[f][0][1] for f in range(5, 11)]
        self.assertLess(max(map(abs, steps)), 1.0)
        self.assertEqual([list(map(tuple, c)) for c in out[11:]], corners[11:])

    def test_handoffs_blend_the_air_into_a_catch(self):
        box = ((0.0, 1.0), (2.0, 1.0), (2.0, 0.0), (0.0, 0.0))
        corners = [[(f + x + (-3.0 if f >= 8 else 0.0), y, 0.0) for x, y in box] for f in range(14)]
        flags = [(1.0, 0.0, 0.0)] * 8 + [(1.0, 0.0, 5.0)] * 6
        out = sign_acting.smooth_handoffs(corners, flags)
        self.assertEqual([list(map(tuple, c)) for c in out[8:]], corners[8:])   # held frames stay put
        steps = [out[f + 1][0][0] - out[f][0][0] for f in range(3, 9)]
        self.assertLess(max(abs(s - 1.0) for s in steps), 1.0)                 # no sideways pop
        self.assertEqual([list(map(tuple, c)) for c in out[:4]], corners[:4])

    def test_set_down_board_falls_without_jumps(self):
        # Motion pass: from the pop to the catch the board falls along one smooth path.
        set_down, point = sign_acting.POSES["Life_SignSetDown"], sign_acting.POINT
        release, catch = sign_acting.SETDOWN_RELEASE, sign_acting.SETDOWN_CATCH
        self.assertEqual(set_down(release - 0.5).grip, "bottom")
        flight = [set_down(b / 2) for b in range(2 * release, 2 * catch)]
        self.assertTrue(all(p.grip == "air" and p.visible for p in flight))
        steps = [math.dist(a.offset, b.offset) / point for a, b in zip(flight, flight[1:])]
        self.assertLess(max(steps), 9.0)   # plate points per half beat
        caught = set_down(catch)
        self.assertEqual((caught.grip, caught.hand), ("top", "R"))

    def test_set_down_board_rests_still_after_he_lets_go(self):
        # The last frames' board is what the app keeps drawing at his feet: once he lets go it
        # stands still at the resting spot.
        set_down = sign_acting.POSES["Life_SignSetDown"]
        letgo, end = sign_acting.SETDOWN_LETGO, idle_life.CATALOG["Life_SignSetDown"][1]
        rest = set_down(end)
        self.assertEqual(rest.grip, "air")
        for beat in range(letgo, end + 1):
            self.assertEqual(set_down(float(beat)), rest)

    def test_point_leaves_the_resting_board_where_it_is(self):
        # He waves at you and points at the note; nothing touches it, so it stays exactly where
        # SetDown left it.
        point, set_down = sign_acting.POSES["Life_SignPoint"], sign_acting.POSES["Life_SignSetDown"]
        rest = set_down(float(idle_life.CATALOG["Life_SignSetDown"][1]))
        for beat in range(idle_life.CATALOG["Life_SignPoint"][1] + 1):
            self.assertEqual(point(float(beat)), rest)

    def test_march_picks_the_note_up_where_it_rests(self):
        # March starts with the note leaning at his feet, where SetDown (or Point) left it.
        march, set_down = sign_acting.POSES["Life_SignMarch"], sign_acting.POSES["Life_SignSetDown"]
        self.assertEqual(march(0.0), set_down(float(idle_life.CATALOG["Life_SignSetDown"][1])))

    def test_march_ends_with_the_note_flat_at_his_feet(self):
        # Walter: he throws the picket sign down and it lies flat on the ground, face up, in front of
        # where it stood, and stays there.
        m = sign_acting
        march = m.POSES["Life_SignMarch"]
        flat = march(float(m.MARCH_SETTLED))
        for beat in range(m.MARCH_SETTLED, idle_life.CATALOG["Life_SignMarch"][1] + 1):
            self.assertEqual(march(float(beat)), flat, beat)
        corners = m.board_corners(flat, (0.0, 0.0, 0.0), (0.0, 0.0, 0.0), (0.0, 0.0, 1.0))
        self.assertLess(max(c[1] for c in corners) - min(c[1] for c in corners), 1e-9)    # flat
        self.assertAlmostEqual(corners[0][1], m.BOARD_T)                                   # on the desk
        _, _, toward_you = m._view()
        top, bottom = (m._add(corners[0], corners[1]), m._add(corners[2], corners[3]))
        self.assertLess(dot(top, toward_you), dot(bottom, toward_you))                     # face up, top edge far
        # In the pet window, which cuts 4 pt off the plate's bottom (petPicture), clear of his near
        # toes (they reach 35 pt toward you).
        right, up, _ = m._view()
        plate_y = [97 + dot(m._add(c, m._scale(m.LOOK, -1)), up) / m.POINT for c in corners]
        self.assertGreaterEqual(min(plate_y), 5.0)
        far = dot(m._add(m._scale(m._add(corners[0], corners[1]), 0.5), m._scale(m.LOOK, -1)), m._facing()[2]) / m.POINT
        self.assertGreater(far, 38.0)

    def test_march_has_a_picket_only_between_the_shove_and_the_fling(self):
        # The stick pops on as his near fist catches the shoved note and is gone once he flings it
        # up for the bonk.
        march = sign_acting.POSES["Life_SignMarch"]
        shove, fling = sign_acting.MARCH_SHOVE, sign_acting.MARCH_FLING
        for beat in range(idle_life.CATALOG["Life_SignMarch"][1] + 1):
            pose = march(float(beat))
            self.assertEqual(pose.grip == "picket", shove <= beat < fling, beat)
            self.assertEqual(pose.stick, pose.grip == "picket", beat)
        self.assertEqual(march(float(shove)).hand, "R")

    def test_march_hands_the_note_over_through_the_air(self):
        # From his paw to the picket and from the picket to his head, the note flies free long
        # enough for his fingers to let go of one grip and close on the other (the finger rig eases
        # grips over 11 frames).
        march = sign_acting.POSES["Life_SignMarch"]
        m = sign_acting
        self.assertGreaterEqual(m.MARCH_SHOVE - m.MARCH_HEAVE, 11)
        self.assertTrue(all(march(float(b)).grip == "air" for b in range(m.MARCH_HEAVE, m.MARCH_SHOVE)))
        end = idle_life.CATALOG["Life_SignMarch"][1]
        self.assertTrue(all(march(float(b)).grip == "air" for b in range(m.MARCH_FLING, end + 1)))   # thrown, not caught

    def test_march_paces_across_and_back_to_his_spot(self):
        # Sideways across the screen: a hop-turn to face across, then walk, turn around, walk,
        # turn around, twice; he turns only in the hops and ends on his spot, facing the way he
        # started.
        m = sign_acting
        end = idle_life.CATALOG["Life_SignMarch"][1]
        across = m.MARCH_ACROSS
        self.assertEqual([a for kind, _, _, a in m.MARCH_MOVES if kind == "hop"],
                         [across, -180.0, 180.0, -180.0, 180.0 - across])
        right, _, _ = sign_acting._view()
        level = (right[0], 0.0, right[2])
        for kind, start, stop, _ in m.MARCH_MOVES:
            if kind == "walk":
                self.assertEqual(m.march_heading(float(start)), m.march_heading(float(stop)))
                d = [b - a for a, b in zip(m.march_place(float(start)), m.march_place(float(stop)))]
                self.assertGreater(abs(dot(d, level)) / (length(d) * length(level)), 0.999)
        self.assertEqual(m.march_heading(0.0), 0.0)
        self.assertAlmostEqual(m.march_heading(float(end)), 0.0)
        for a in m.march_place(float(end)):
            self.assertAlmostEqual(a, 0.0)

    def test_march_raises_the_sign_on_every_stomp(self):
        # His sign arm pumps the sign on the beat: up as each foot stomps, down between.
        m = sign_acting
        self.assertGreaterEqual(m.MARCH_RAISED["up"][1] - m.MARCH_RAISED["down"][1], 8.0)
        for kind, start, stop, _ in m.MARCH_MOVES:
            if kind != "walk":
                continue
            for s, c, *_ in (step for step in m.MARCH_STEPS if start <= step[0] < stop):
                self.assertEqual(m.march_raise(float(c)), 1.0)
                self.assertEqual(m.march_raise(float((s + c) // 2)), 0.0)

    def test_march_stomps_in_a_regular_rhythm(self):
        # Every walking step is the same stomp, one every MARCH_BEAT frames, feet alternating.
        m = sign_acting
        for kind, start, stop, _ in m.MARCH_MOVES:
            if kind != "walk":
                continue
            steps = [s for s in m.MARCH_STEPS if start <= s[0] < stop]
            self.assertEqual(len(steps), 4)
            self.assertEqual([b[1] - a[1] for a, b in zip(steps, steps[1:])], [m.MARCH_BEAT] * 3)
            self.assertEqual([s[2] for s in steps], ["R", "L", "R", "L"])

    def test_march_picket_turns_with_him(self):
        # While he walks the sign keeps one facing on his body (out to his near side, so walking
        # across it faces you), turning as he turns; brandishing only shakes it about the stick.
        m = sign_acting
        march = m.POSES["Life_SignMarch"]
        twists = set()
        for kind, start, stop, _ in m.MARCH_MOVES:
            if kind == "walk":
                twists |= {march(float(b)).turn - m._turn_to_you() - m.MARCH_SIDE for b in range(start, stop)}
        self.assertLessEqual(max(abs(t) for t in twists), 20.0)
        self.assertGreater(len(twists), 1)      # he does shake it

    def test_march_swaps_the_text_while_the_note_faces_away(self):
        # The app swaps the words at the ink window's middle beat: he is walking away then, the
        # sign's back to you, on the picket.
        (start, stop, part), = sign_acting.INK["Life_SignMarch"]
        swap = (start + stop) // 2
        self.assertEqual(part, 0)
        self.assertLess(sign_acting.MARCH_SHOVE, swap)
        self.assertLess(swap, sign_acting.MARCH_FLING)
        self.assertLess(math.cos(math.radians(sign_acting.march_heading(float(swap)))), -0.5)

    def test_march_carries_the_note_up_into_the_toss_smoothly(self):
        # Motion pass: his near paw lifts the note from where it rests, down into the wind-up and
        # up into the toss along one path.
        m = sign_acting
        path = [m.march_carried(b / 2)[0] for b in range(2 * m.MARCH_GRAB, 2 * m.MARCH_HEAVE + 1)]
        self.assertLess(math.dist(path[0], m._resting_centre(m.REST_BOARD["tilt"])) / m.POINT, 0.01)
        steps = [math.dist(a, b) / m.POINT for a, b in zip(path, path[1:])]
        self.assertLess(max(steps), 9.0)   # plate points per half beat

    def test_march_tosses_the_note_onto_the_picket_without_jumps(self):
        # It leaves his paw where he had it, flies one arc up beside his head and drops onto the
        # stick as his fist comes up under it.
        m = sign_acting
        march = m.POSES["Life_SignMarch"]
        flight = [march(b / 2) for b in range(2 * m.MARCH_HEAVE, 2 * m.MARCH_SHOVE)]
        self.assertTrue(all(p.grip == "air" and p.visible for p in flight))
        steps = [math.dist(a.offset, b.offset) / m.POINT for a, b in zip(flight, flight[1:])]
        self.assertLess(max(steps), 9.0)
        self.assertLess(math.dist(flight[0].offset, m.march_carried(float(m.MARCH_HEAVE))[0]) / m.POINT, 0.5)
        caught = march(m.MARCH_SHOVE - 0.01).offset
        self.assertLess(math.dist(caught, m.march_picket_centre(float(m.MARCH_SHOVE))) / m.POINT, 0.5)

    def test_march_throws_the_note_down_at_his_feet_without_jumps(self):
        # Off the stick from where it was, hurled down in front of him: it lands on its bottom
        # edge where it rests, bounces and tips back into its resting lean.
        m = sign_acting
        march = m.POSES["Life_SignMarch"]
        flight = [march(b / 2) for b in range(2 * m.MARCH_FLING, 2 * m.MARCH_SETTLED)]
        self.assertTrue(all(p.grip == "air" and p.visible for p in flight))
        steps = [math.dist(a.offset, b.offset) / m.POINT for a, b in zip(flight, flight[1:])]
        self.assertLess(max(steps), 22.0)   # hurled flat to the desk in 6 frames (~160 pt): plate points per half beat; a cut jumps 30+
        self.assertLess(math.dist(flight[0].offset, m.march_picket_centre(float(m.MARCH_FLING))) / m.POINT, 0.5)
        landed = march(float(m.MARCH_LANDS))
        self.assertLess(math.dist(landed.offset, march(float(m.MARCH_SETTLED)).offset) / m.POINT, 0.5)   # slapped down flat
        self.assertAlmostEqual(landed.tilt, -90.0)
        settling = [march(b / 2) for b in range(2 * m.MARCH_LANDS, 2 * m.MARCH_SETTLED + 1)]
        self.assertLess(max(abs(b.tilt - a.tilt) for a, b in zip(settling, settling[1:])), 4.0)

    def test_march_throws_it_down_angrily(self):
        # Walter: "Can it be an angrier throw?" He jumps into the wind-up with the sign up high and
        # comes down with the throw; it slaps down flat in a tenth of a second, he slams into a deep
        # squash, it bounces, and he stomps again in a tantrum.
        m = sign_acting
        march = m.POSES["Life_SignMarch"]
        self.assertLessEqual(m.MARCH_LANDS - m.MARCH_FLING, 6)
        self.assertGreaterEqual(max(m._track(b / 2, m.MARCH_HOPS) for b in range(2 * 421, 2 * m.MARCH_FLING)), 3.0)
        self.assertEqual(m.march_raise(float(m.MARCH_FLING - 3)), 1.0)
        self.assertGreaterEqual(m._track(float(m.MARCH_LANDS), m.MARCH_SQUASH) + m._march_bob(float(m.MARCH_LANDS)), 0.034)
        rest_height = march(float(m.MARCH_SETTLED)).offset[1]
        bounces = [b / 2 for b in range(2 * m.MARCH_LANDS, 2 * m.MARCH_SETTLED)]
        heights = [march(b).offset[1] - rest_height for b in bounces]
        peaks = [h for a, h, c in zip(heights, heights[1:], heights[2:]) if h > a and h >= c and h > 0.5 * m.POINT]
        self.assertGreaterEqual(len(peaks), 1)
        tantrum = [s for s in m.MARCH_STOMPS if s[0] >= m.MARCH_LANDS]
        self.assertEqual(len(tantrum), 1)

    def test_march_slams_dust_out_from_under_the_note(self):
        # The app bursts dust out from under the note's bottom edge as it hits, gone before it settles.
        m = sign_acting
        self.assertEqual(m.march_slam(float(m.MARCH_LANDS)), 0.0)
        self.assertTrue(0.0 < m.march_slam(m.MARCH_LANDS + 6.0) < 1.0)
        self.assertEqual(m.march_slam(m.MARCH_LANDS - 1.0), -1.0)
        self.assertEqual(m.march_slam(float(m.MARCH_LANDS + m.MARCH_SLAM_DUST)), -1.0)

    def test_march_pumps_and_shakes_the_sign_smoothly(self):
        # The pump, the rock and the twist are curves through the stomps' keys, never cuts.
        m = sign_acting
        march = m.POSES["Life_SignMarch"]
        beats = [b / 2 for b in range(2 * m.MARCH_SHOVE, 2 * m.MARCH_FLING)]
        pump = [m.march_raise(b) for b in beats]
        self.assertLess(max(abs(b - a) for a, b in zip(pump, pump[1:])), 0.25)
        shake = [m._march_shake(b) for b in beats]
        self.assertLess(max(abs(b[0] - a[0]) for a, b in zip(shake, shake[1:])), 3.0)   # degrees of rock
        self.assertLess(max(abs(b[1] - a[1]) for a, b in zip(shake, shake[1:])), 6.0)   # degrees of twist
        turns = [march(b).turn for b in beats]
        self.assertLess(max(abs(b - a) for a, b in zip(turns, turns[1:])), 6.0)

    def test_march_paces_wide_across_his_window(self):
        # Walter: "Pace wider" — he paces ~35 pt of his window, either side of his spot (his
        # snout leaves the sprite past 24 pt to the right of it, 11 to the left).
        m = sign_acting
        right, _, _ = m._view()
        along = [dot(m.march_place(float(b)), right) / m.POINT for b in range(0, 481, 2)]
        self.assertGreaterEqual(max(along) - min(along), 34.0)
        self.assertLessEqual(max(along), 24.5)
        self.assertGreaterEqual(min(along), -11.5)

    def test_march_stomps_slam_down(self):
        # "... and stompier": a high knee, the foot up quickly and slammed down faster than it
        # rose, and a deep squash as it lands.
        m = sign_acting
        lifts = [m.march_foot_lift(u / 100) for u in range(101)]
        self.assertGreaterEqual(max(lifts), 0.08)
        self.assertLess(lifts.index(max(lifts)), 45)
        self.assertEqual(lifts[0], 0.0)
        self.assertAlmostEqual(lifts[-1], 0.0)
        _, landing, *_ = m.MARCH_STEPS[0]
        self.assertGreaterEqual(m._march_bob(float(landing)), 0.024)

    def test_march_marks_each_stomp_at_the_stomping_foot(self):
        # The app kicks up dust at the foot that stomps, starting as it lands, gone before the next.
        m = sign_acting
        for _, landing, side, *_ in m.MARCH_STEPS:
            self.assertEqual(m.march_stomp(float(landing)), (side, 0.0))
            who, age = m.march_stomp(landing + 4.0)
            self.assertEqual(who, side)
            self.assertTrue(0.0 < age < 1.0)
            self.assertEqual(m.march_stomp(landing + 11.0), (None, -1.0))
        self.assertEqual(m.march_stomp(float(m.MARCH_SHOVE)), (None, -1.0))

    def test_march_vein_throbs_through_the_march(self):
        # The anger vein pops on as he glares at the note, stays through the march and the
        # steaming glare, and is gone by the time SetDown takes over.
        m = sign_acting
        end = idle_life.CATALOG["Life_SignMarch"][1]
        veins = [m.march_vein(b / 2) for b in range(2 * end + 1)]
        self.assertEqual(veins[0], 0.0)
        self.assertEqual(veins[-1], 0.0)
        self.assertEqual(m.march_vein(200.0), 1.0)
        self.assertLess(max(abs(b - a) for a, b in zip(veins, veins[1:])), 0.1)

    def test_march_puffs_steam_on_every_stomp(self):
        # A huff of steam from his nostrils starts as each foot stomps and fades before the next.
        m = sign_acting
        for _, landing, *_ in m.MARCH_STEPS:
            self.assertEqual(m.march_puff(float(landing)), 0.0)
            self.assertTrue(0.0 < m.march_puff(landing + 6.0) < 1.0)
            self.assertEqual(m.march_puff(landing + m.MARCH_BEAT - 0.5), -1.0)
        self.assertEqual(m.march_puff(float(m.MARCH_SHOVE)), -1.0)   # none while he picks it up

    def test_put_away_ground_poofs_the_waiting_note(self):
        # Walter: "Poof it". Answered while the note waits at his feet, leaning or flat, he dusts his
        # paws and it vanishes in a puff: the app keeps drawing the waiting note until the puff, so
        # the clip never draws its own.
        m = sign_acting
        name = "Life_SignPutAwayGround"
        end = idle_life.CATALOG[name][1]
        self.assertNotIn(name, m.SIGN_CLIPS)                                # it carries no note of its own
        self.assertEqual(idle_life.CATALOG[name][0]["family"], "Sign")
        self.assertFalse(m.put_away_gone(float(m.PUTAWAY_PUFF - 1)))
        self.assertTrue(m.put_away_gone(float(m.PUTAWAY_PUFF)))
        self.assertEqual(m.put_away_puff(float(m.PUTAWAY_PUFF - 1)), -1.0)
        self.assertEqual(m.put_away_puff(float(m.PUTAWAY_PUFF)), 0.0)
        self.assertTrue(0.0 < m.put_away_puff(m.PUTAWAY_PUFF + 8.0) < 1.0)
        self.assertEqual(m.put_away_puff(float(end)), -1.0)

    def test_the_poof_flipbook_plays_out_inside_the_clip(self):
        # The app plays the baked dust poof (art/fx) frame for frame over the puff, so the puff
        # lasts exactly as long as the flipbook, and ends before Life_SignPutAwayGround does.
        m = sign_acting
        name = "Life_SignPutAwayGround"
        end = idle_life.CATALOG[name][1]
        meta = json.loads((ROOT / "art" / "fx" / "poof.json").read_text())
        self.assertEqual(meta["fps"], 60)
        self.assertEqual(m.PUTAWAY_PUFF_LENGTH, meta["frames"])
        self.assertLessEqual(m.PUTAWAY_PUFF + m.PUTAWAY_PUFF_LENGTH, end)
        self.assertGreater(m.put_away_puff(float(end - 1)), 0.9)               # its last frames show

    def test_put_away_tucks_the_note_away_from_the_hold(self):
        # From the overhead hold (after Write, the show loop or Done) it goes behind his back.
        put_away = sign_acting.POSES["Life_SignPutAway"]
        self.assertEqual(put_away(0.0), sign_acting.POSES["Life_SignHold"](0.0))
        end = idle_life.CATALOG["Life_SignPutAway"][1]
        self.assertFalse(put_away(float(end)).visible)

    def test_put_away_lifts_the_note_back_over_his_head_smoothly(self):
        # Motion pass: from the hold the note's middle follows one eased path, up off his crest,
        # back over his head and down behind it, his paws on its bottom edge.
        m = sign_acting
        put_away = m.POSES["Life_SignPutAway"]
        path = [m.put_away_centre(b / 2) for b in range(0, 2 * m.PUTAWAY_LETGO + 1)]
        self.assertEqual(path[0], m.OVERHEAD["centre"])
        self.assertLess(math.dist(path[0], path[1]), 0.3)                       # eased out of the hold
        self.assertLess(max(math.dist(a, b) for a, b in zip(path, path[1:])), 3.0)   # plate points per half beat
        self.assertLess(path[-1][2], -50.0)                                       # behind him
        self.assertGreater(max(c[1] for c in path), m.OVERHEAD["centre"][1])     # lifted up first
        for beat in range(0, m.PUTAWAY_LETGO):
            self.assertEqual(put_away(float(beat)).grip, "bottom")

    def test_put_away_drops_the_note_behind_his_back_out_of_sight(self):
        # It doesn't blink out above his head: he lets go and it falls straight down behind his
        # back, faster and faster, and is gone only once his body hides it.
        m = sign_acting
        put_away = m.POSES["Life_SignPutAway"]
        fall = [m.put_away_centre(float(b)) for b in range(m.PUTAWAY_LETGO, m.PUTAWAY_GONE + 1)]
        drops = [a[1] - b[1] for a, b in zip(fall, fall[1:])]
        self.assertTrue(all(d > 0 for d in drops))                               # always falling
        self.assertGreater(drops[-2], 2 * drops[0])                              # faster and faster
        self.assertTrue(all(c[2] < -50.0 for c in fall))                         # behind his back
        self.assertLess(fall[-1][1] + m.BOARD_H / m.POINT / 2, 130.0)            # its top below his crest
        for beat in range(m.PUTAWAY_LETGO, m.PUTAWAY_GONE):
            pose = put_away(float(beat))
            self.assertEqual((pose.grip, pose.visible), ("air", True))
        self.assertFalse(put_away(float(m.PUTAWAY_GONE)).visible)

    def test_done_writes_to_himself_then_reveals(self):
        # Walter: "Write, then reveal". Like Write, he writes "done! ♥" on the side facing him, then
        # tosses it round into the overhead hold: it reads only as it turns to you, all written.
        m = sign_acting
        done = m.POSES["Life_SignDone"]
        (start, stop, part), *_ = m.INK["Life_SignDone"]
        self.assertEqual(part, 0)
        for beat in range(start, stop + 1, 4):
            pose = done(float(beat))
            self.assertTrue(pose.visible, beat)
            self.assertAlmostEqual((pose.turn - m._turn_to_you()) % 360.0, 180.0, delta=1.0)   # facing him
            self.assertTrue(m.MARKERS["Life_SignDone"](float(beat)), beat)
        facing_you = [b for b in range(stop, idle_life.CATALOG["Life_SignDone"][1] + 1)
                      if abs((done(float(b)).turn + done(float(b)).flip - m._turn_to_you() + 180.0) % 360.0 - 180.0) < 30.0]
        self.assertTrue(facing_you and min(facing_you) > stop)        # all written before it turns to you
        end = idle_life.CATALOG["Life_SignDone"][1]
        self.assertEqual(done(float(end)), m.POSES["Life_SignHold"](0.0))
        self.assertFalse(done(0.0).visible)

    def test_done_ink_hides_the_small_line_and_flourish_until_it_is_written(self):
        # Review: only the main line had an ink window, so the small line and the underline showed
        # fully written on the stand-in frames before the board is out (32-35, front-facing) as it
        # swings in. Like Write, all three parts are written in turn on the side facing him: none
        # opens before the board is out, and each ends before the note turns to you.
        m = sign_acting
        done = m.POSES["Life_SignDone"]
        windows = {part: (start, stop) for start, stop, part in m.INK["Life_SignDone"]}
        self.assertEqual(sorted(windows), [0, 1, 2])
        end = idle_life.CATALOG["Life_SignDone"][1]
        first_out = min(b for b in range(end + 1) if done(float(b)).visible)

        def faces_you(b):
            pose = done(float(b))
            return pose.visible and abs((pose.turn + pose.flip - m._turn_to_you() + 180.0) % 360.0 - 180.0) < 30.0
        turned = min(b for b in range(first_out, end + 1) if faces_you(b))
        for part, (start, stop) in windows.items():
            self.assertGreaterEqual(start, first_out, part)            # unwritten until the board is out
            self.assertLess(stop, turned, part)                        # written before it turns to you
            self.assertLess(start, stop, part)
        self.assertLessEqual(windows[0][1], windows[1][0])             # in order: main, small, flourish
        self.assertLessEqual(windows[1][1], windows[2][0])

    def test_handoffs_leave_a_deliberate_jump_alone(self):
        # Blocking steps a board between held keys: a 30 pt jump at a hand-off is the cut, not
        # the bake's few-point residue, and blending it would drag the board through him.
        box = ((0.0, 1.0), (2.0, 1.0), (2.0, 0.0), (0.0, 0.0))
        corners = [[(x, y + (30.0 if f >= 6 else 0.0), 0.0) for x, y in box] for f in range(12)]
        flags = [(1.0, 0.0, 5.0)] * 6 + [(1.0, 0.0, 0.0)] * 6
        out = sign_acting.smooth_handoffs(corners, flags)
        self.assertEqual([list(map(tuple, c)) for c in out], corners)

    def test_ink_frames_monotonic(self):
        beats = [i * 0.5 for i in range(601)]  # a clip slowed to half speed
        for name in sign_acting.INK:
            for start, end, part in ink_frames(name, beats):
                self.assertTrue(0 <= start <= end < len(beats), (name, start, end))
                self.assertIn(part, (0, 1, 2))


if __name__ == "__main__":
    unittest.main()
