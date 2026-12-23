"""python -B tools/kit/arena.py [name ...]: what stands round the battle islet: posts that carry the flags, a garland of pennants, mushrooms.
The rim is planted with these and with the bushes, tall grass and stones of the islands (Scripts/World/GaleGarden.cs)."""
from pathlib import Path
import os
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import cell
from kit import Mesh, bake, euler, lin, skin, tone, turn, unit, write
from town import BRASS, CLAY, CLOTH, CREAM, HONEY, LEAFY, ROSE, TEAL, ball, lashing, paintwork, pegs, plate, pole, rope, star, stone, swatch


def post(seed, high=1.0):
    """A barked log with its feet between stones, two turns of rope under the top and a brass knob: the flags hang from its head."""
    rng = np.random.default_rng(seed); m = Mesh(); y = np.array([-.04, .10, .45, .80, 1.0]) * high; x = .018 * np.sin(y * 2.6 + rng.uniform(0, 6)); pole(m, rng, np.stack((x, y, 0 * y), 1), [.108, .092, .084, .080, .078], 9, 'bark', low=.35)
    top = np.array([x[-1], high, 0]); ball(m, top + [0, .030, 0], (.050, .040, .050), tone(CLAY, *BRASS), rings=3, sides=8); lashing(m, rng, top - [0, .105, 0], (0, 1, 0), .080, 3, .017); lashing(m, rng, (x[1], .16 * high + .05, 0), (0, 1, 0), .088, 2, .014)
    for i in range(4): a = i * 1.6 + rng.uniform(-.25, .25); stone(m, rng, (np.cos(a) * .125, 0, np.sin(a) * .125), np.array([.115, .082, .095]) * rng.uniform(.75, 1.15), 70 * i)
    return bake(m, .26, 36, foot=.14)


def garland(seed, colours, long=2.0, sag=.26, n=7):
    """Pennants on a sagging cord from (0, 0, 0) to (long, 0, 0); the game stretches it to the distance of its two posts."""
    rng = np.random.default_rng(seed); m = Mesh(); y = lambda t: -sag * 4 * t * (1 - t); t = np.linspace(0, 1, 15); rope(m, np.stack((t * long, y(t), 0 * t), 1), .013, 5)
    for i in range(n):
        u = (i + .75) / (n + .5); w = long / (n + .5) * .40; h = rng.uniform(.215, .245); slope = np.degrees(np.arctan2(-sag * 4 * (1 - 2 * u), long)); o = np.array([[-w, .012], [w, .012], [w * .86, -h * .55], [0, -h], [-w * .86, -h * .55]]); q = Mesh(); plate(q, o, .016, .005, paintwork(CLOTH, colours[i % len(colours)]), swatch('cloth', rng, .5))
        if i % 2 == 0: plate(q, star(.040, .52), .010, .003, paintwork(CLAY, CREAM), swatch('clay', rng), None, (0, -h * .40, -.010), back=False)
        m.join(q, turn((0, 0, 1), slope) @ turn((1, 0, 0), rng.uniform(-9, 9)), (u * long, y(u) - .008, 0))
    return bake(m, .12, 24, ground=False)


def caps(seed, rgb, spots=((0, 0, .175, .235), (.20, .07, .120, .150), (-.155, .115, .095, .120), (.07, -.15, .070, .085))):
    """A family of mushrooms: round caps with cream dots, pale gills, plump stems, moss at their feet. spots: x, z, radius of the cap, height."""
    rng = np.random.default_rng(seed); m = Mesh(); u0, v0, u1, v1 = cell('clay', inset=14); paint = lambda c: np.minimum(2, tone(CLAY, *c))
    for x, z, r, h in spots:
        lean = euler(rng.uniform(-9, 9), rng.uniform(0, 360), rng.uniform(-9, 9)); q = Mesh(); t = np.linspace(0, 2 * np.pi, 13)
        def lathe(prof, colours, flip=False):
            P = np.stack([np.stack((np.cos(t) * a * (1 + .025 * np.sin(3 * t + x * 9)), np.full(13, b), np.sin(t) * a * (1 + .025 * np.sin(3 * t + x * 9))), 1) for a, b in prof]); d = np.gradient(np.array(prof, float), axis=0); n2 = np.stack((d[:, 1], -d[:, 0]), 1) * (-1 if flip else 1); N = np.stack([np.stack((np.cos(t) * a, np.full(13, b), np.sin(t) * a), 1) for a, b in n2]); k = len(prof)
            T = np.stack((np.broadcast_to(u0 + (u1 - u0) * np.abs(t / np.pi - 1), (k, 13)), np.broadcast_to(v0 + (v1 - v0) * np.linspace(.08, .92, k)[:, None], (k, 13))), -1); return P, unit(N), T, np.minimum(2, np.stack(colours)[:, None] * np.ones((1, 13, 1)))
        stem = lathe([(.42 * r, -.01), (.34 * r, h * .35), (.29 * r, h * .80), (.33 * r, h)], [paint((214, 196, 168)) * k for k in (.72, .98, 1.02, .80)]); skin(q, *stem, close=(None, None))
        gill = lathe([(.30 * r, h + .02 * r), (.92 * r, h - .06 * r)], [paint((236, 208, 178)) * k for k in (.52, .84)], True); skin(q, gill[0], np.broadcast_to([0, -1., 0], gill[1].shape), gill[2], gill[3], close=(None, None))
        dome = lathe([(.92 * r, h - .06 * r), (1.02 * r, h + .04 * r), (.96 * r, h + .26 * r), (.74 * r, h + .52 * r), (.40 * r, h + .68 * r), (.10 * r, h + .735 * r)], [paint(rgb) * k for k in (.78, 1.22, .98, 1.02, 1.10, 1.16)]); skin(q, *dome, close=(None, .008 * r))
        for i in range(7):
            a = i * 2.4 + rng.uniform(-.3, .3); e = [.20, .85, .95, 1.02, .55, .62, 1.05][i]; o = np.array([np.cos(a) * np.sin(e), np.cos(e), np.sin(a) * np.sin(e)]); at = np.array([o[0] * r * .985, h + .02 * r + o[1] * r * .715, o[2] * r * .985]); s = r * rng.uniform(.11, .19); w = Mesh(); ball(w, (0, 0, 0), (s, s * .42, s), paint(CREAM), rings=2, sides=7, dark=.92); c = np.cross(unit(o), [.3, .1, 1]); c = unit(c); q.join(w, np.stack((c, unit(o * [1, 1.3, 1]), np.cross(c, unit(o * [1, 1.3, 1]))), 1), at)
        m.join(q, lean, (x, 0, z))
    return bake(m, .22, 40, foot=.07)


PIECES = dict(post_0=lambda: post(161), post_1=lambda: post(162, .62), garland_0=lambda: garland(171, (ROSE, CREAM, TEAL)), garland_1=lambda: garland(172, (HONEY, TEAL, CREAM)),
              caps_0=lambda: caps(181, (220, 74, 58)), caps_1=lambda: caps(182, (240, 156, 66), ((0, 0, .150, .200), (.17, -.05, .105, .135), (-.12, -.11, .080, .100))), caps_2=lambda: caps(183, (186, 140, 214), ((0, 0, .130, .210), (.15, .06, .095, .150), (-.13, .05, .085, .105), (.02, -.14, .060, .075))))
if __name__ == '__main__':
    out = dict(folder=Path(os.environ['KIT_OUT'])) if os.environ.get('KIT_OUT') else {}
    for name in sys.argv[1:] or PIECES: write(name, PIECES[name](), **out)
