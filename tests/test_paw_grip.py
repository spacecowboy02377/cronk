"""Grip sockets measured on his skinned paw. Needs numpy and the workshop rig:
CROCO_EXAMPLE=<workshop>/example python3 -B -m unittest tests.test_paw_grip"""
from importlib.util import find_spec
import os
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "tools"))
EXAMPLE = Path(os.environ.get("CROCO_EXAMPLE", "/nonexistent"))
HAVE_RIG = find_spec("numpy") is not None and (EXAMPLE / "croco.glb").exists()
POINT = 1.42 / 194   # world units per plate point


@unittest.skipUnless(HAVE_RIG, "needs numpy and CROCO_EXAMPLE pointing at the workshop example")
class PawModel(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        import numpy as np
        import paw_grip
        cls.np, cls.grip = np, paw_grip
        cls.paw = paw_grip.load_paw(EXAMPLE)

    def test_open_pose_leaves_the_paw_at_rest(self):
        np = self.np
        posed = self.grip.posed_paw(self.paw, np.zeros((5, 5)))
        np.testing.assert_allclose(posed, self.paw.local, atol=1e-12)

    def test_handle_pose_closes_the_fingers_over_the_socket(self):
        # The parade pennant's grip, measured the way the bake gate does (pad triangles):
        # every pad bears on a 1.45 pt staff through the socket, the thumb from the far side.
        np = self.np
        from finger_rig import HANDLE_POSES, HANDLE_SOCKET
        from broom_grip import AXIS
        from prop_contacts import shaft_distance
        posed = self.grip.posed_paw(self.paw, HANDLE_POSES["Life_Patrol"])
        radius = 1.45 * POINT
        bearings = []
        for faces in self.grip.pad_faces(self.paw):
            offset = posed[faces] - HANDLE_SOCKET
            radial = offset - (offset @ AXIS)[..., None] * AXIS
            distance, normal = shaft_distance(radial, AXIS)
            k = np.argmin(distance)
            self.assertLessEqual(distance[k], radius + 0.25 * POINT)
            self.assertGreaterEqual(distance[k], radius - 0.05 * POINT)
            bearings.append(normal[k])
        self.assertLessEqual(min(bearings[0] @ b for b in bearings[1:4]), -0.6)

    def test_edge_grip_pinches_one_board_thickness(self):
        # Four finger pads on the board's front face, the thumb pad on its back, nothing
        # of his paw inside the cardboard where the board sits in his grip.
        np = self.np
        from finger_rig import EDGE, EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL
        from sign_acting import BOARD_T
        posed = self.grip.posed_paw(self.paw, EDGE)
        front = EDGE_SOCKET + EDGE_NORMAL * BOARD_T / 2
        back = EDGE_SOCKET - EDGE_NORMAL * BOARD_T / 2
        pads = self.grip.pads(self.paw)
        inward = np.cross(EDGE_AXIS, EDGE_NORMAL)
        # Middle and ring rest on the front face and the thumb on the back, each at least 2 mm
        # in from the edge. The index sits beside the thumb on his mitten and cannot press flat
        # while the thumb opposes: it stays within half a point, under a pixel at desk size.
        # The little finger, at the end of the mitten, may tuck under the edge.
        for ids, plane, sign, reach in [(pads[2], front, 1, 0.0015), (pads[3], front, 1, 0.0015),
                                        (pads[0], back, -1, 0.0015), (pads[1], front, 1, 0.5 * POINT)]:
            ids = ids[(posed[ids] - EDGE_SOCKET) @ inward > 0.002]
            self.assertTrue(len(ids), "a pad never reaches the board's face")
            self.assertLess((sign * (posed[ids] - plane) @ EDGE_NORMAL).min(), reach)
        depth = (posed - EDGE_SOCKET) @ EDGE_NORMAL
        on_board = ((self.paw.wrist > 0.05) & ((posed - EDGE_SOCKET) @ inward > 0.001)
                    & (np.abs((posed - EDGE_SOCKET) @ EDGE_AXIS) < 0.08))
        inside = on_board & (np.abs(depth) < BOARD_T / 2 - 0.001)
        self.assertFalse(inside.any(), f"{inside.sum()} paw vertices inside the board")

    def test_pointing_frame_matches_the_paw(self):
        # The pointing index (fist with the index out), in the near wrist's frame.
        np = self.np
        import finger_rig as f
        loc = lambda q: (np.asarray(q) - self.paw.origin) @ self.paw.rotation
        posed = self.grip.posed_paw(self.paw, f.POINTING)
        knuckle = loc(f.DIGITS["Index"][0])
        lane = (self.paw.lane == 1) & (self.paw.wrist * self.paw.free > .3)
        tip = posed[lane][np.argmax((posed[lane] - knuckle) @ np.array(f.INDEX_AXIS))]
        self.assertLess(np.linalg.norm(tip - f.INDEX_TIP), 0.0005)
        axis = (tip - knuckle) / np.linalg.norm(tip - knuckle)
        self.assertGreater(axis @ np.array(f.INDEX_AXIS), np.cos(np.radians(3)))
        fist = self.grip.posed_paw(self.paw, f.HANDLE_POSES["Life_Patrol"])
        rest = self.grip.posed_paw(self.paw, np.zeros((5, 5)))
        curl = (fist[self.paw.lane == 2] - rest[self.paw.lane == 2]).mean(axis=0)
        for along, normal in ((f.INDEX_AXIS, f.INDEX_PALM), (f.PALM_ALONG, f.PALM_NORMAL)):
            palm = curl - np.array(along) * (curl @ np.array(along))
            self.assertGreater(palm @ np.array(normal) / np.linalg.norm(palm), np.cos(np.radians(3)))
            self.assertLess(abs(np.array(along) @ np.array(normal)), 0.05)
        # The open paw's fingers run from his wrist to the middle fingertip.
        lane = (self.paw.lane == 2) & (self.paw.wrist * self.paw.free > .3)
        tip = rest[lane][np.argmax(np.linalg.norm(rest[lane], axis=1))]
        self.assertGreater(tip @ np.array(f.PALM_ALONG) / np.linalg.norm(tip), np.cos(np.radians(3)))

    def test_edge_socket_constants_match_the_fit(self):
        np = self.np
        from finger_rig import EDGE, EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL
        socket, axis, normal = self.grip.edge_socket(self.paw, EDGE, EDGE_AXIS, EDGE_NORMAL, EDGE_SOCKET)
        self.assertLess(np.linalg.norm(socket - EDGE_SOCKET), 0.001)
        self.assertGreater(abs(axis @ EDGE_AXIS), np.cos(np.radians(3)))
        self.assertGreater(normal @ EDGE_NORMAL, np.cos(np.radians(3)))



def standing_pose(example, frame=0, end=150, seated=False):
    """His standing (or seated) rest pose from the workshop rig, as idle_life authors every routine."""
    import json
    import struct
    import numpy as np
    sys.path.insert(0, str(Path(example) / "authoring"))
    import finish_croco as rig
    import idle_life
    raw = (Path(example) / "croco.glb").read_bytes()
    size = struct.unpack_from("<I", raw, 12)[0]
    doc, data = json.loads(raw[20:20 + size]), raw[28 + size:]
    nodes = doc["nodes"]
    lookup = {n["name"]: i for i, n in enumerate(nodes)}
    skin = doc["skins"][0]

    def read(i):
        a = doc["accessors"][i]
        view = doc["bufferViews"][a["bufferView"]]
        start = view.get("byteOffset", 0) + a.get("byteOffset", 0)
        width = {"VEC3": 3, "VEC4": 4, "MAT4": 16}[a["type"]]
        kind = "<" + str(width) + {5121: "B", 5123: "H", 5126: "f"}[a["componentType"]]
        stride = view.get("byteStride", struct.calcsize(kind))
        return [struct.unpack_from(kind, data, start + i * stride) for i in range(a["count"])]
    attr = doc["meshes"][0]["primitives"][0]["attributes"]
    verts, joints, weights = (read(attr[k]) for k in ("POSITION", "JOINTS_0", "WEIGHTS_0"))
    soles = {side: {(y, z) for (_, y, z), ids, ws in zip(verts, joints, weights) if y < .075 and
                    any(skin["joints"][j] == lookup["Hip." + side] and w > .99 for j, w in zip(ids, ws))}
             for side in ("L", "R")}
    return idle_life.Pose(rig, nodes, lookup, read(skin["inverseBindMatrices"]), soles, seated, frame, end)


def acted(example, name, frame):
    """The pose a clip authors at `frame` (rotations, translations, face), seated or standing as it is."""
    import idle_life
    spec, end, act = idle_life.CATALOG[name]
    p = standing_pose(example, frame, end, spec["seated"])
    act(p)
    return p


class SamePose:
    def assertSamePose(self, a, b):
        import numpy as np
        for joint in set(a.rot) | set(b.rot):
            qa, qb = (np.array(p.rot.get(joint, p.nodes[joint]["rotation"])) for p in (a, b))
            self.assertGreater(abs(qa @ qb), np.cos(np.radians(0.25)), a.nodes[joint]["name"])
        for joint in set(a.loc) | set(b.loc):
            la, lb = (np.array(p.loc.get(joint, p.nodes[joint]["translation"])) for p in (a, b))
            self.assertLess(np.linalg.norm(la - lb), 0.05 * POINT, a.nodes[joint]["name"])
        np.testing.assert_allclose((a.cheek, a.lid, a.pout), (b.cheek, b.lid, b.pout), atol=0.01)


READ_START, READ_FINISH = "Calm_Read_Start", "Calm_Read_Finish"
READ_QUIET, READ_EVENTS = ("Calm_Read_Scan", "Calm_Read_Ponder"), ("Calm_Read_Page", "Calm_Read_Chuckle", "Calm_Read_Nod")


@unittest.skipUnless(HAVE_RIG, "needs numpy and CROCO_EXAMPLE pointing at the workshop example")
class ReadChain(SamePose, unittest.TestCase):
    """Reading (calm-clips.md): opened from his seated rest, any middle after the start or another
    middle, closed back to his seated rest. Every seam is the one reading pose."""

    def end(self, name):
        import idle_life
        return idle_life.CATALOG[name][1]

    def test_reading_is_a_seated_activity(self):
        import idle_life
        for name in (READ_START, *READ_QUIET, *READ_EVENTS, READ_FINISH):
            spec = idle_life.CATALOG[name][0]
            self.assertEqual((spec["family"], spec["seated"]), ("Activity", True), name)

    def test_lengths_follow_the_card(self):
        # 60 Hz beats: open within 3 s, quiet reading about 6 s, small events 2-4.5 s, close within 2.5 s.
        self.assertLessEqual(self.end(READ_START), 180)
        self.assertLessEqual(self.end(READ_FINISH), 150)
        for name in READ_QUIET:
            self.assertTrue(300 <= self.end(name) <= 420, name)
        for name in READ_EVENTS:
            self.assertTrue(120 <= self.end(name) <= 270, name)

    def test_start_opens_from_his_seated_rest(self):
        end = self.end(READ_START)
        self.assertSamePose(acted(EXAMPLE, READ_START, 0), standing_pose(EXAMPLE, 0, end, seated=True))

    def test_finish_closes_to_his_seated_rest(self):
        end = self.end(READ_FINISH)
        self.assertSamePose(acted(EXAMPLE, READ_FINISH, end), standing_pose(EXAMPLE, end, end, seated=True))

    def travel(self, name):
        """Per pair of frames (every 2nd frame), how far his paws and snout move, in plate points per frame."""
        import math
        import sign_acting
        def points(f):
            p = acted(EXAMPLE, name, f)
            q, o = p.world(p.lookup["Head"])
            snout = [p.rig.add(o, p.rig.rotate(q, v)) for v in ((.12, 0, 0), (0, .12, 0), (0, 0, .12))]
            return [p.world(p.lookup[j])[1] for j in ("Wrist.R", "Wrist.L")], snout
        poses = [points(f) for f in range(0, self.end(name) + 1, 2)]
        paws = [max(math.dist(a, b) for a, b in zip(x[0] + x[1], y[0] + y[1])) / sign_acting.POINT / 2 for x, y in zip(poses, poses[1:])]
        snout = [max(math.dist(a, b) for a, b in zip(x[1], y[1])) / sign_acting.POINT for x, y in zip(poses, poses[1:])]
        return paws, snout

    def test_reading_moves_without_cuts_and_never_freezes(self):
        # Motion pass: no frame jumps more than 2 pt (the nod's jolt is the quickest), and every second
        # of every piece his snout travels at least 1.5 pt: a moving hold, never a frozen picture.
        for name in (READ_START, *READ_QUIET, *READ_EVENTS, READ_FINISH):
            paws, snout = self.travel(name)
            self.assertLessEqual(max(paws), 2.0, name)
            stillest = min(sum(snout[i:i + 30]) for i in range(len(snout) - 29))
            self.assertGreaterEqual(stillest, 1.5, name)

    def test_every_seam_is_the_reading_pose(self):
        reading = acted(EXAMPLE, READ_START, self.end(READ_START))
        self.assertSamePose(acted(EXAMPLE, READ_FINISH, 0), reading)
        for name in (*READ_QUIET, *READ_EVENTS):
            self.assertSamePose(acted(EXAMPLE, name, 0), reading)
            self.assertSamePose(acted(EXAMPLE, name, self.end(name)), reading)


@unittest.skipUnless(HAVE_RIG, "needs numpy and CROCO_EXAMPLE pointing at the workshop example")
class WriteChain(SamePose, unittest.TestCase):
    """Life_SignWrite starts at his standing rest and hands the board over in Life_SignHold's first pose."""

    def test_write_pen_touches_the_board_face(self):
        # The felt tip sits on the board's writing side (an upright plane the camera looks down
        # on), across both lines' strokes, not at one plate depth.
        import numpy as np
        import sign_acting
        from broom_grip import AXIS
        from finger_rig import HANDLE_SOCKET
        x, y, n = (np.array(v) for v in sign_acting._facing())
        for beat in (44, 47, 52, 110, 113, 150):
            p = acted(EXAMPLE, "Life_SignWrite", beat)
            q, o = p.world(p.lookup["Wrist.R"])
            rotate = lambda v: np.array(p.rig.rotate(q, tuple(map(float, v))))
            tip = np.array(o) + rotate(HANDLE_SOCKET) - rotate(AXIS) * sign_acting.MARKER_TIP
            face = np.array(sign_acting._plate(*sign_acting.write_centre(beat))) - n * sign_acting.BOARD_T / 2
            self.assertLess(abs((tip - face) @ n), 0.3 * POINT, beat)

    def test_write_starts_at_his_standing_rest(self):
        self.assertSamePose(acted(EXAMPLE, "Life_SignWrite", 0), standing_pose(EXAMPLE, 0, 300))

    def test_write_ends_in_the_holds_first_pose(self):
        self.assertSamePose(acted(EXAMPLE, "Life_SignWrite", 300), acted(EXAMPLE, "Life_SignHold", 0))

    def test_point_starts_and_ends_at_his_standing_rest(self):
        import idle_life
        end = idle_life.CATALOG["Life_SignPoint"][1]
        self.assertSamePose(acted(EXAMPLE, "Life_SignPoint", 0), standing_pose(EXAMPLE, 0, end))
        self.assertSamePose(acted(EXAMPLE, "Life_SignPoint", end), standing_pose(EXAMPLE, end, end))

    def test_march_starts_at_his_standing_rest(self):
        import idle_life
        end = idle_life.CATALOG["Life_SignMarch"][1]
        p = acted(EXAMPLE, "Life_SignMarch", 0)
        self.assertSamePose(p, standing_pose(EXAMPLE, 0, end))
        self.assertEqual(p.travel, 0.0)

    def test_done_starts_at_rest_and_ends_in_the_hold(self):
        import idle_life
        end = idle_life.CATALOG["Life_SignDone"][1]
        self.assertSamePose(acted(EXAMPLE, "Life_SignDone", 0), standing_pose(EXAMPLE, 0, end))
        self.assertSamePose(acted(EXAMPLE, "Life_SignDone", end), acted(EXAMPLE, "Life_SignHold", 0))

    def test_put_away_starts_in_the_hold_and_ends_at_rest(self):
        import idle_life
        end = idle_life.CATALOG["Life_SignPutAway"][1]
        self.assertSamePose(acted(EXAMPLE, "Life_SignPutAway", 0), acted(EXAMPLE, "Life_SignHold", 0))
        self.assertSamePose(acted(EXAMPLE, "Life_SignPutAway", end), standing_pose(EXAMPLE, end, end))

    def steps(self, name, frames):
        """How far (plate points) his paws and head move into each of `frames` from the frame before."""
        import math
        import sign_acting
        def points(f):
            p = acted(EXAMPLE, name, f)
            return [p.world(p.lookup[j])[1] for j in ("Wrist.R", "Wrist.L", "Head")]
        return {f: max(math.dist(a, b) for a, b in zip(points(f - 1), points(f))) / sign_acting.POINT for f in frames}

    def test_put_away_moves_without_cuts(self):
        # Motion pass: the blocking's held keys eased. Frame to frame his paws and head move at most
        # 12 pt (Life_SignPoint's snapped point moves 11.6), so nothing pops between keys.
        import idle_life
        for name in ("Life_SignPutAway", "Life_SignPutAwayGround"):
            moved = self.steps(name, range(1, idle_life.CATALOG[name][1] + 1))
            self.assertLessEqual(max(moved.values()), 12.0, (name, max(moved, key=moved.get)))

    def test_done_hops_and_skips_ahead_without_cuts(self):
        # The happy hop is eased, and the skip past Write's small line and flourish (hidden: the
        # note faces him) blends his pen arm across instead of cutting. Write's marker flick and
        # toss, accepted final, keep their own speed.
        import sign_acting
        moved = self.steps("Life_SignDone", list(range(1, 26)) + list(range(128, 140)))
        self.assertLessEqual(max(moved.values()), 3.5, max(moved, key=moved.get))
        self.assertEqual(sign_acting.done_write_beat(139.0), 160.0)      # the flick starts on Write's beat

    def test_put_away_ground_starts_and_ends_at_rest(self):
        import idle_life
        end = idle_life.CATALOG["Life_SignPutAwayGround"][1]
        self.assertSamePose(acted(EXAMPLE, "Life_SignPutAwayGround", 0), standing_pose(EXAMPLE, 0, end))
        self.assertSamePose(acted(EXAMPLE, "Life_SignPutAwayGround", end), standing_pose(EXAMPLE, end, end))

    def test_march_paces_inside_his_window(self):
        # Walter: the window doesn't follow him; he paces about his own little patch of the desk.
        import idle_life
        import sign_acting
        for beat in range(0, idle_life.CATALOG["Life_SignMarch"][1] + 1, 6):
            p = acted(EXAMPLE, "Life_SignMarch", beat)
            self.assertEqual(p.travel, 0.0, beat)
            _, hips = p.world(p.lookup["Hips"])
            place = sign_acting.march_place(float(beat))
            self.assertAlmostEqual(hips[0], sign_acting.MARCH_HIPS[0] + place[0], places=6)
            self.assertAlmostEqual(hips[2], sign_acting.MARCH_HIPS[2] + place[2], places=6)

    def test_march_ends_at_his_standing_rest(self):
        # Back on his spot with the note thrown down at his feet, he settles into standing rest,
        # as Point ends: the ladder goes back to waiting.
        import idle_life
        end = idle_life.CATALOG["Life_SignMarch"][1]
        p = acted(EXAMPLE, "Life_SignMarch", end)
        self.assertSamePose(p, standing_pose(EXAMPLE, end, end))
        self.assertEqual(p.travel, 0.0)

    def test_march_picket_faces_you_when_he_does(self):
        # The sign turns with him: walking across to your right it faces you, walking back its back does.
        import numpy as np
        import sign_acting
        march = sign_acting.POSES["Life_SignMarch"]
        _, _, back = sign_acting._view()
        level = np.array((back[0], 0.0, back[2])) / np.hypot(back[0], back[2])
        for beat, toward in ((sign_acting.MARCH_SHOVE, 1), (94, 1), (184, -1), (274, 1), (364, -1)):
            p = acted(EXAMPLE, "Life_SignMarch", beat)
            q, _ = p.world(p.lookup["Hips"])
            forward = np.array(p.rig.rotate(q, (0.0, 0.0, 1.0)))
            forward[1] = 0.0
            facing = sign_acting._rotate(tuple(forward / np.linalg.norm(forward)), (0.0, 1.0, 0.0), march(float(beat)).turn)
            self.assertGreater(toward * np.dot(facing, level), 0.95, beat)

    def test_march_holds_the_sign_up_high(self):
        # As each foot stomps his sign arm is up: the picket fist above his near shoulder.
        import idle_life
        import sign_acting
        for s, c, *_ in sign_acting.MARCH_STEPS[:4]:
            p = acted(EXAMPLE, "Life_SignMarch", c)
            _, wrist = p.world(p.lookup["Wrist.R"])
            _, shoulder = p.world(p.lookup["Shoulder.R"])
            self.assertGreater(wrist[1], shoulder[1], c)

    def test_march_carries_poses_with_his_hips(self):
        # The note's flights are authored from where his hips have walked to: the pure carry must
        # match the walk he acts.
        import numpy as np
        import sign_acting
        for beat in (0, 120, 209, 300, 434):
            p = acted(EXAMPLE, "Life_SignMarch", beat)
            q, o = p.world(p.lookup["Hips"])
            point, direction = sign_acting._march_carry(float(beat))
            np.testing.assert_allclose(np.array(o)[[0, 2]], np.array(point(sign_acting.MARCH_HIPS))[[0, 2]], atol=1e-9)   # on the desk; stomps squash him on top
            np.testing.assert_allclose(p.rig.rotate(q, (0.0, 0.0, 1.0)), direction((0.0, 0.0, 1.0)), atol=1e-9)

    def test_set_down_starts_in_the_holds_first_pose(self):
        self.assertSamePose(acted(EXAMPLE, "Life_SignSetDown", 0), acted(EXAMPLE, "Life_SignHold", 0))

    def test_set_down_ends_at_his_standing_rest(self):
        import idle_life
        end = idle_life.CATALOG["Life_SignSetDown"][1]
        self.assertSamePose(acted(EXAMPLE, "Life_SignSetDown", end), standing_pose(EXAMPLE, end, end))


@unittest.skipUnless(HAVE_RIG, "needs numpy and CROCO_EXAMPLE pointing at the workshop example")
class Reach(unittest.TestCase):
    def socket_world(self, p, side, socket):
        import numpy as np
        q, o = p.world(p.lookup["Wrist." + side])
        m = np.array([1 if side == "R" else -1, 1, 1])
        rotate = lambda v: np.array(p.rig.rotate(q, tuple(map(float, v * m))))
        return np.array(o) + rotate(socket[0]), rotate(socket[1]), rotate(socket[2])

    def test_grip_to_lands_the_socket_on_target(self):
        # Keep his paw's resting orientation, reach 40 pt out and 17 deg to the side: the arm
        # aims, then stretches only the 11-odd points his 29 pt arm is short.
        import numpy as np
        import sign_acting
        from finger_rig import EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL
        socket = (EDGE_SOCKET, EDGE_AXIS, EDGE_NORMAL)
        p = standing_pose(EXAMPLE)
        point, axis, normal = self.socket_world(p, "R", socket)
        frame = (tuple(axis), tuple(normal))
        shoulder = np.array(p.world(p.lookup["Shoulder.R"])[1])
        out = (point - shoulder) / np.linalg.norm(point - shoulder)
        side = np.cross(out, [0.0, 1.0, 0.0])
        target = shoulder + 40 * POINT * (out + 0.3 * side / np.linalg.norm(side)) / np.linalg.norm(out + 0.3 * side / np.linalg.norm(side))
        used = sign_acting.grip_to(p, "R", socket, tuple(target), frame)
        point, axis, normal = self.socket_world(p, "R", socket)
        self.assertLess(np.linalg.norm(point - target), 0.5 * POINT)
        self.assertGreater(axis @ np.array(frame[0]), np.cos(np.radians(3)))
        self.assertGreater(normal @ np.array(frame[1]), np.cos(np.radians(3)))
        self.assertTrue(0.07 < used < 0.183, used)
        far = standing_pose(EXAMPLE)
        self.assertAlmostEqual(sign_acting.grip_to(far, "R", socket, tuple(shoulder + out * 80 * POINT), frame), 0.183)

if __name__ == "__main__":
    unittest.main()
