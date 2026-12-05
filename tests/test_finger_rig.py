"""Finger grips that must survive a clip's seams (needs numpy: run with python3)."""
from importlib.util import find_spec
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "tools"))


@unittest.skipUnless(find_spec("numpy"), "needs numpy")
class HeldGrips(unittest.TestCase):
    def setUp(self):
        import numpy as np
        import finger_rig
        self.np, self.rig = np, finger_rig

    def test_sign_hold_keeps_its_grip_through_the_loop_seam(self):
        # The hold loops while shown: an opening paw at the seam would loosen on the stick.
        beats = self.np.arange(151, dtype=float)
        for side in "RL":
            for digit in range(5):
                pose = self.rig.finger_pose("Life_SignHold", side, digit, beats)
                full = self.rig.sign_hand("Life_SignHold", side, beats)[:, digit]
                self.np.testing.assert_allclose(pose[0], full[0])
                self.np.testing.assert_allclose(pose[-1], full[-1])

    def test_set_down_takes_the_board_from_the_hold_closed(self):
        # SetDown starts in the overhead hold, both paws still pinching the board, and ends at
        # his standing rest with open paws.
        beats = self.np.arange(121, dtype=float)
        for side in "RL":
            for digit in range(5):
                pose = self.rig.finger_pose("Life_SignSetDown", side, digit, beats)
                hold = self.rig.finger_pose("Life_SignHold", side, digit, self.np.arange(151, dtype=float))
                self.np.testing.assert_allclose(pose[0], hold[0])
                self.np.testing.assert_allclose(pose[-1], 0, atol=1e-9)

    def test_point_points_with_his_near_paw(self):
        # He points at the sign with his near paw's index (the rest of it a fist), open at the
        # clip's ends; his far paw waves open.
        beats = self.np.arange(181, dtype=float)
        for digit in range(5):
            pose = self.rig.finger_pose("Life_SignPoint", "R", digit, beats)
            self.np.testing.assert_allclose(pose[90], self.rig.POINTING[digit])
            self.np.testing.assert_allclose(pose[0], 0, atol=1e-9)
            self.np.testing.assert_allclose(pose[-1], 0, atol=1e-9)
        self.np.testing.assert_allclose(self.rig.POINTING[1], 0)       # the index straight out

    def test_point_waves_with_an_open_paw_first(self):
        # His near paw waves open, fingers straight (not the curled book hand), before the same
        # paw points; his far paw stays relaxed and open throughout.
        beats = self.np.arange(181, dtype=float)
        for digit in range(5):
            for side in "RL":
                pose = self.rig.finger_pose("Life_SignPoint", side, digit, beats)
                self.np.testing.assert_allclose(pose[45], 0, atol=1e-9)
            far = self.rig.finger_pose("Life_SignPoint", "L", digit, beats)
            self.np.testing.assert_allclose(far[110], 0, atol=1e-9)

    def test_march_starts_and_ends_with_open_paws(self):
        # March starts at standing rest and, the note thrown down at his feet, ends there too.
        import idle_life
        frames = idle_life.CATALOG["Life_SignMarch"][1]
        beats = self.np.arange(frames + 1, dtype=float)
        for side in "RL":
            for digit in range(5):
                pose = self.rig.finger_pose("Life_SignMarch", side, digit, beats)
                self.np.testing.assert_allclose(pose[0], 0, atol=1e-9)
                self.np.testing.assert_allclose(pose[-1], 0, atol=1e-9)

    def test_march_fists_the_picket_and_punches_with_the_other_paw(self):
        # On the picket his near fist closes round the stick; his far paw is a fist for the punches.
        import sign_acting
        import idle_life
        frames = idle_life.CATALOG["Life_SignMarch"][1]
        beats = self.np.arange(frames + 1, dtype=float)
        mid = (sign_acting.MARCH_SHOVE + sign_acting.MARCH_FLING) // 2
        for side in "RL":
            for digit in range(5):
                pose = self.rig.finger_pose("Life_SignMarch", side, digit, beats)
                self.np.testing.assert_allclose(pose[mid], self.rig.HANDLE_POSES["Life_Patrol"][digit])

    def test_idle_grips_still_open_at_their_ends(self):
        beats = self.np.arange(228, dtype=float)
        pose = self.rig.finger_pose("Life_Patrol", "R", 1, beats)
        self.np.testing.assert_allclose(pose[0], 0, atol=1e-9)
        self.np.testing.assert_allclose(pose[-1], 0, atol=1e-9)


if __name__ == "__main__":
    unittest.main()
