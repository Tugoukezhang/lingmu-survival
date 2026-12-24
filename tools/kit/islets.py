"""python -B tools/kit/islets.py [name ...]: small floating islands for the distance. Stones wedged into each other like an upturned cone, a cap of
meadow with a hanging fringe, bare roots under the lip and a few crumbs that have come loose and hover below. islet_0..2, about two metres wide;
the meadow lies at y = 0, a tree of the kit can be set on it. islet_3 is the one the evolution show stands on."""
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import cell
from kit import Mesh, bake, lin, shell, skin, solid, tone, tube, unit, write
from stones import SAND as DRY, WARMER, blades, brush, cushion, cut, height, paint

UP = np.array([0, 1., 0]); way = lambda a: np.array([np.cos(a), 0, np.sin(a)])
SAND = [c * WARMER for c in DRY]; RIM = lin(255, 236, 196) / lin(176, 178, 186)


def wedge(m, rng, a, half, r, y0, y1, tint, deep=.42, metres=.95):
    """One stone of a ring: broad outside, narrow towards the middle, its belly pulled in."""
    q = []
    for s in (-1, -.15, .75):
        b = a + half * s + rng.uniform(-.08, .08) * half; k = rng.uniform(.93, 1.07)
        for t, f in ((0, .95), (rng.uniform(.32, .55), 1.05), (1, .76)): q.append(way(b) * r * k * f * rng.uniform(.97, 1.03) + UP * (y0 + (y1 - y0) * t * rng.uniform(.94, 1.03) + rng.uniform(-.012, .012)))
    for s in (-1, 1): q += [way(a + half * s * .8) * r * deep + UP * (y0 - .01), way(a + half * s * .6) * r * deep * .8 + UP * (y1 * .96 + y0 * .04)]
    q = np.array(q); mid = q.mean(0)
    def colour(p, n, kind):
        up, down = np.clip(n[1], 0, 1), np.clip(-n[1], 0, 1); g = rng.uniform(.88, 1.08) * (.80 + .20 * np.clip((p[:, 1:2] + mid[1] - y1) / (y0 - y1), 0, 1)); return tint * g * (1 + .22 * up - .22 * down) if kind == 'face' else (tint * .62 + RIM * .38) * g * (1.05 + .16 * up - .12 * down)
    solid(m, shell(q - mid, .020, 15., rng), colour, brush(rng, metres=metres), at=mid)


def islet(index):
    stage = index == 3; index %= 3          # islet_3: the ground of the evolution show. Lawn in the middle; stones and flowers only along the far rim (+z)
    rng = np.random.default_rng(1300 + index); m = Mesh(); turn_ = rng.uniform(0, 6.28); wide = (1.0, 1.0, 1.0)[index]; rings = (((7, .90, .02, -.36), (5, .70, -.30, -.74), (3, .45, -.66, -1.10)), ((8, .91, .02, -.30), (6, .76, -.25, -.60), (4, .52, -.54, -.92)), ((6, .89, .02, -.42), (4, .63, -.36, -.88), (2, .38, -.80, -1.22)))[index]
    core = np.concatenate([way(t)[None] * .80 + UP * -.04 for t in np.linspace(0, 6.28, 9)[:-1]] + [way(t)[None] * .34 + UP * rings[1][3] for t in np.linspace(0, 6.28, 6)[:-1]] + [np.array([[.05, rings[2][3] * .96, 0]])]); solid(m, shell(core, .02, 14.), lambda q, n, k: SAND[2] * .62, brush(rng, metres=1.1))
    for j, (n, r, y0, y1) in enumerate(rings):
        for i in range(n): a = turn_ + j * .55 + (i + rng.uniform(-.10, .10)) * 2 * np.pi / n; wedge(m, rng, a, np.pi / n * rng.uniform(1.04, 1.16), r * wide * rng.uniform(.93, 1.05) * (.95 if stage and not j else 1), y0 - .06 * (stage and not j) + rng.uniform(-.03, .02) * (j > 0), y1 * rng.uniform(.90, 1.08), SAND[int(rng.integers(4))] * (1 - .06 * j))
    low = rings[2][3]; tip = np.array([[*(way(t) * .24)[[0]], low * .84, way(t)[2] * .24] for t in (0, 1.3, 2.5, 3.8, 5.1)] + [[.10, low * .84 - .34, .03], [-.02, low * .84 - .26, -.05]]); solid(m, shell(tip - tip.mean(0), .016, 15., rng), lambda q, n, k: SAND[1] * (.78 if k == 'face' else .98), brush(rng), at=tip.mean(0))
    block = m.packed()[0].copy()
    for a, d, s in ((2.62, .80, .105), (2.38, .87, .065), (.44, .85, .080), (.62, .90, .050)) if stage else ((turn_ + 1.0, .60, .20), (turn_ + 1.5, .72, .12)):                                                                    # two stones on the meadow
        q = cut(rng, (s, s * .9), s * 1.15, 7, 3); at = way(a) * d + UP * .02; solid(m, shell(q, .012, 14., rng), paint(rng, s * 1.15), brush(rng), at=at)
    for i in range(4):                                                                                                                    # crumbs that hover
        a = rng.uniform(0, 6.28); s = rng.uniform(.045, .095); q = unit(rng.normal(size=(10, 3))) * [s, s * .8, s * .9]; solid(m, shell(q, s * .16, 14., rng), lambda q, n, k: SAND[i % 4] * (.86 if k == 'face' else 1.12), brush(rng), at=way(a) * rng.uniform(.16, .52) + UP * (low * rng.uniform(.95, 1.22) - .12))
    cushion(m, rng, block, (0, 0), 1.0 * wide, .085, 28, .24, np.array([1.34, 1.34, 1.02] if stage else [1.10, 1.14, .92]))
    for i in range(6):                                                                                                                    # roots that have lost the ground
        a = turn_ + i * 1.05 + rng.uniform(-.25, .25); r = .80 * rng.uniform(.86, 1.02); s = rng.uniform(.26, .52); side = way(a + np.pi / 2) * rng.uniform(-.12, .12); p = np.array([way(a) * r * .84 - UP * .05, way(a) * r * 1.12 - UP * (.16 + s * .15), way(a) * r * 1.10 + side - UP * (.14 + s * .62), way(a) * r * 1.02 + side * 1.8 - UP * (.12 + s)])
        pos, nrm, run = tube(p, np.array([.030, .024, .015, .005]), 5); u0, v0, u1, v1 = cell('bark'); t = np.linspace(0, 1, 6); skin(m, pos, nrm, np.stack((np.broadcast_to(run[:, None] / 1.2, (4, 6)), np.broadcast_to(v0 + (v1 - v0) * (.1 + .8 * np.abs(2 * t - 1)), (4, 6))), -1), tone((168, 128, 98), 150, 108, 80), close=(None, .004))
    bake(m, .34, 32, shade=lin(150, 116, 118), low=.24, ground=False); spots = []
    for i in range(15): a = .42 + 2.3 * ((i * .618) % 1) if stage else turn_ + i * 2.4 + rng.uniform(-.3, .3); d = rng.uniform(.70, .86) if stage else .84 * np.sqrt((i + .6) / 15); x, z = way(a)[0] * d, way(a)[2] * d; y = height(block, x, z); spots.append((x, (y if y is not None else 0) + .055, z, a))
    blades(m, rng, spots[4:11], .20, deep=.85); blades(m, rng, spots[:4], .14, deep=.85, which=((1, 3), (3, 3))); blades(m, rng, spots[11:], .12, which=((1, 0), (1, 1), (3, 0)), lean=.7); return m


if __name__ == '__main__':
    import os
    folder = Path(os.environ['KIT_OUT']) if 'KIT_OUT' in os.environ else None
    for name in sys.argv[1:] or [f'islet_{i}' for i in range(4)]: m = islet(int(name[-1])); write(name, m, folder) if folder else write(name, m)
