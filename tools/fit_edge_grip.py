"""One-off fitter: the edge grip that pinches the sign's cardboard (prints finger_rig constants).

The board slides into the C his fist closes round the pennant staff: its mid-plane runs along
the staff axis through the staff's centre, across from the thumb to the fingers. The fit bends
the digits until the four finger pads rest on the board's front face and the thumb pad on its
back, with nothing of the paw inside the cardboard.

Usage: python3 tools/fit_edge_grip.py <workshop example dir>
"""
import sys

import numpy as np

import paw_grip
from broom_grip import AXIS
from finger_rig import HANDLE_POSES, HANDLE_SOCKET
from sign_acting import BOARD_T

STAFF = 1.45 * 1.42 / 194


def frame(axis, normal, shift, roll):
    """The board's mid-plane slid `shift` across the grip and rolled `roll` degrees about its edge."""
    normal = paw_grip._turn(axis, roll) @ normal
    return HANDLE_SOCKET + normal * shift, normal, np.cross(axis, normal)


def score(paw, pose, axis, normal, inward, through, report=False):
    """Cost of a pose: the pads' distance from their faces, with the board pushed into his
    grip until its edge meets the crook of his paw (as paw_grip.edge_socket measures it)."""
    socket, _, _ = paw_grip.edge_socket(paw, pose, axis, normal, through)
    offset = paw_grip.posed_paw(paw, pose) - socket
    across, out, along = offset @ normal, offset @ inward, offset @ axis
    gaps = []
    for digit, ids in enumerate(paw_grip.pads(paw)[:4]):     # the little finger may tuck under the edge
        side = -1 if digit == 0 else 1
        # A pad point counts once it is 3 mm onto the face; short of that it pays the distance.
        short = np.clip(0.003 - out[ids], 0, None) + np.clip(np.abs(along[ids]) - 0.08, 0, None)
        gaps.append((np.abs(side * across[ids] - BOARD_T / 2) + 2 * short).min())
    if report:
        return dict(gaps_mm=[round(1000 * float(g), 2) for g in gaps], seated_mm=round(1000 * float((socket - through) @ inward), 1))
    return sum(g * g for g in gaps)


def nelder_mead(f, x0, step, iterations=2500):
    n = len(x0)
    simplex = [x0] + [x0 + np.asarray(step) * np.eye(n)[i] for i in range(n)]
    values = [f(x) for x in simplex]
    for _ in range(iterations):
        order = np.argsort(values)
        simplex, values = [simplex[i] for i in order], [values[i] for i in order]
        centre = np.mean(simplex[:-1], axis=0)
        reflected = centre + (centre - simplex[-1])
        fr = f(reflected)
        if fr < values[0]:
            expanded = centre + 2 * (centre - simplex[-1])
            fe = f(expanded)
            simplex[-1], values[-1] = (expanded, fe) if fe < fr else (reflected, fr)
        elif fr < values[-2]:
            simplex[-1], values[-1] = reflected, fr
        else:
            contracted = centre + .5 * (simplex[-1] - centre)
            fc = f(contracted)
            if fc < values[-1]:
                simplex[-1], values[-1] = contracted, fc
            else:
                simplex = [simplex[0] + .5 * (x - simplex[0]) for x in simplex]
                values = [f(x) for x in simplex]
    return simplex[int(np.argmin(values))]


def main(example):
    paw = paw_grip.load_paw(example)
    axis, normal, inward = paw_grip.board_plane(paw)
    start = HANDLE_POSES["Life_Patrol"].copy()

    def pose(x):
        p = start.copy()
        p[:, :2] = np.round(np.clip(x[:10].reshape(5, 2), 0, 100), 2)
        return p
    plane = lambda x: frame(axis, normal, float(np.clip(x[10], -0.012, 0.012)), float(np.clip(x[11], -45, 45)))

    def f(x):
        through, n, inward = plane(x)
        return score(paw, pose(x), axis, n, inward, through)
    rng = np.random.default_rng(11)
    best = None
    for _ in range(6):
        x0 = np.concatenate((start[:, :2].ravel() + rng.normal(0, 8, 10), [rng.uniform(-.006, .006), rng.uniform(-40, 10)]))
        x = nelder_mead(f, x0, np.concatenate((np.full(10, 6.0), [0.003, 8.0])))
        x = nelder_mead(f, x, np.concatenate((np.full(10, 2.0), [0.001, 2.0])))
        if best is None or f(x) < f(best):
            best = x
    edge = pose(best)
    through, normal, inward = plane(best)
    print("fit:", score(paw, edge, axis, normal, inward, through, report=True),
          f"shift {1000 * best[10]:.1f} mm, roll {best[11]:.1f} deg")
    print("EDGE = np.array([" + ",\n    ".join("(" + ",".join(f"{v:.2f}" for v in row) + ")" for row in edge) + "])")
    socket, axis, normal = paw_grip.edge_socket(paw, edge, axis, normal, through)
    for name, value in (("EDGE_SOCKET", socket), ("EDGE_AXIS", axis), ("EDGE_NORMAL", normal)):
        print(f"{name} = np.array([{', '.join(f'{v:.4f}' for v in value)}])")
    return edge, axis, normal


if __name__ == "__main__":
    main(sys.argv[1])
