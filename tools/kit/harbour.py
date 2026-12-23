"""python -B tools/kit/harbour.py [name ...]: the pier and the airship.
The airship is the one of the title painting (Resources/UI/Title/title_airship.png): a cream and honey striped envelope with a sage-green swag, brass
knobs, a round-bottomed boat with three portholes a side and a green roof, a brass engine, a coral pennant. Its bow looks to +x, its side to -z; the
keel rests on y = 0. The pier lies along z, its shore end at +z; y = 0 is the top of the boards."""
from pathlib import Path
import sys

import numpy as np
from scipy.interpolate import PchipInterpolator

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import cell
from camp import CANVAS, SKY, drape, hem, normals, sheet, weave
from kit import Mesh, bake, lin, skin, tone, tube, turn, unit, write
from timber import UP, moss_pad, wood
from town import (BRASS, CLAY, CLOTH, CREAM, HONEY, ROSE, apple, arc, ball, boards, cloud, crate, ears, lantern, lashing, paintwork, pegs, plank, plate, pole, rope, star, swatch)

SAGE, LEAF, CORAL, GOLD = (150, 176, 132), (126, 160, 112), (232, 122, 98), (236, 168, 88)
IVORY, STRIPE = (243, 224, 194), (248, 178, 92)                                    # the two paints of the envelope


# ---- shapes ---------------------------------------------------------------------------------------------------------------------------------
def patchy(rng, P, name='clay', metres=.7):
    """Coordinates that follow a surface through one painted swatch, to and fro."""
    u0, v0, u1, v1 = cell(name, inset=12); a = np.concatenate((np.zeros((1, P.shape[1])), np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=2), 0))); b = np.concatenate((np.zeros((P.shape[0], 1)), np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=2), 1)), 1)
    saw = lambda t: np.abs((t % 2) - 1); return np.stack((u0 + (u1 - u0) * saw(b / metres + rng.uniform(0, 1)), v0 + (v1 - v0) * saw(a / metres + rng.uniform(0, 1))), -1)


def loft(mesh, rng, P, out, colour, name='clay', metres=.7):
    P = np.asarray(P, float); N = normals(P, out); c = np.broadcast_to(colour, P.shape) * (1 + .16 * N[..., 1:2]); return sheet(mesh, P, N, patchy(rng, P, name, metres), np.minimum(2, c))


def limb(mesh, rng, path, r, rgb, sides=6, name='clay', mean=CLAY, top=.22, close=True):
    """A painted rail or pipe along a path."""
    path = np.asarray(path, float); r = np.broadcast_to(np.asarray(r, float), len(path)); pos, nrm, _ = tube(path, r, sides); c = np.minimum(2, tone(mean, *rgb)) * (1 + top * nrm[..., 1:2])
    return skin(mesh, pos, nrm, patchy(rng, pos, name, .5), np.minimum(2, c), close=(r[0] * .6, r[-1] * .6) if close else (None, None))


def hoop(mesh, rng, at, axis, R, r, rgb, n=16, sides=6, top=.26, name='clay', mean=CLAY, paint=None):
    """A ring. paint(angle 0..1) may give each part its own colour."""
    a = unit(np.asarray(axis, float)); u = unit(np.cross(a, UP if abs(a[1]) < .9 else [1., 0, 0])); v = np.cross(a, u); t, s = np.linspace(0, 2 * np.pi, n + 1), np.linspace(0, 2 * np.pi, sides + 1); O = np.outer(np.cos(t), u) + np.outer(np.sin(t), v)
    N = np.cos(s)[None, :, None] * O[:, None] + np.sin(s)[None, :, None] * a; P = np.asarray(at, float) + O[:, None] * R + N * r; base = np.stack([tone(mean, *(paint(x) if paint else rgb)) for x in t / (2 * np.pi)])[:, None]
    return skin(mesh, P, N, patchy(rng, P, name, .5), np.minimum(2, np.minimum(2, base) * (1 + top * N[..., 1:2])), close=(None, None))


def lathe(mesh, rng, parts, rgb, sides=14, rot=None, at=(0, 0, 0), top=.26, name='clay', mean=CLAY):
    """Turned parts along x: every part is a run of (x, radius) that is smooth in itself, with a sharp edge to the next. rgb: one colour or one a part."""
    rot = np.eye(3) if rot is None else rot; t = np.linspace(0, 2 * np.pi, sides + 1)
    for i, q in enumerate(parts):
        q = np.asarray(q, float); d = np.gradient(q, axis=0) if len(q) > 1 else q; nn = unit(np.stack((-d[:, 1], d[:, 0]), 1)); nn = nn * np.where(nn[:, 1:].sum() < 0, -1, 1); c = np.minimum(2, tone(mean, *(rgb[i % len(rgb)] if isinstance(rgb, list) else rgb)))
        P = np.stack([np.stack((np.full(sides + 1, x), np.sin(t) * r, np.cos(t) * r), 1) for x, r in q]) @ rot.T + np.asarray(at, float); N = np.stack([np.stack((np.full(sides + 1, a), np.sin(t) * b, np.cos(t) * b), 1) for a, b in nn]) @ rot.T
        skin(mesh, P, N, patchy(rng, P, name, .5), np.minimum(2, c * (1 + top * N[..., 1:2])), close=(None, None))
    return mesh


def smooth_ring(points, n):
    """A closed curve through the points."""
    p = np.asarray(points, float); k = len(p); t = np.arange(n) * k / n; i = t.astype(int); f = (t - i)[:, None]; a, b, c, d = p[(i - 1) % k], p[i % k], p[(i + 1) % k], p[(i + 2) % k]
    return .5 * (2 * b + (c - a) * f + (2 * a - 5 * b + 4 * c - d) * f ** 2 + (3 * b - a - 3 * c + d) * f ** 3)


def puff(mesh, rng, outline, thick, rgb, rot, at, rim=None, ribs=()):
    """A stuffed shape sewn along its edge (a fin). The outline lies in x and y; it must be round enough to be seen whole from its middle."""
    o = np.asarray(outline, float); c = o.mean(0); s = np.array([1, .95, .82, .55, .25, 0]); closed = np.concatenate((o, o[:1])); at = np.asarray(at, float)
    for side in (-1, 1):
        P = np.stack([np.concatenate((c + (closed - c) * k, np.full((len(closed), 1), side * thick / 2 * (1 - k ** 3.0) ** .5)), 1) for k in s]); out = np.broadcast_to([0, 0, float(side)], P.shape); N = normals(P, out); N[0] = unit(np.concatenate((unit(closed - c), np.full((len(closed), 1), side * .35)), 1)); N[-1] = [0, 0, side]
        P, N = P @ rot.T + at, N @ rot.T; base = np.minimum(2, tone(CLAY, *rgb)); sheet(mesh, P, N, patchy(rng, P, 'clay', .9), np.minimum(2, base * (1 + .20 * N[..., 1:2]) * np.array([.80, .94, 1, 1, 1, 1])[:, None, None]))
        for a, b in ribs:
            t = np.linspace(0, 1, 7)[:, None]; q = np.asarray(a, float) * (1 - t) + np.asarray(b, float) * t; edge = np.array([np.max([(p - c) @ d / max(1e-6, (w - c) @ d) for w, d in ((closed[np.argmax((unit(closed - c) * unit(p - c + 1e-9)).sum(1))], unit(p - c + 1e-9)),)]) for p in q]); z = side * (thick / 2 * np.sqrt(np.clip(1 - np.clip(edge, 0, 1) ** 3, 0, 1)) + .002); hem(mesh, rng, np.concatenate((q, z[:, None]), 1) @ rot.T + at, .0065, rim or CREAM, 4)
    if rim: hem(mesh, rng, np.concatenate((closed, np.zeros((len(closed), 1))), 1) @ rot.T + at, .016, rim, 5)
    return mesh


# ---- the airship ------------------------------------------------------------------------------------------------------------------------------
CY, RB = 1.93, .80                                                                  # the middle of the envelope and its greatest radius
KNOBS = (-.66, 0., .66)                                                             # where the ropes hang from it
girth = lambda x: RB * np.maximum(0, 1 - np.abs(np.asarray(x, float) / np.where(np.asarray(x) > 0, 1.48, 1.50)) ** 2.25) ** .56
_x = [-.92, -.80, -.50, 0, .45, .75, .95, 1.08, 1.14]
beam, sheer, keel = (PchipInterpolator(_x, v) for v in ([.26, .31, .345, .355, .32, .235, .135, .045, .010], [.52, .50, .475, .465, .485, .53, .59, .655, .70], [.13, .07, .02, 0, .02, .085, .20, .40, .60]))
LANTERN = np.array([1.235, .405, 0])                                                # the glass of the bow lantern
HUB = np.array([-1.235, .355, 0])                                                   # where the propeller turns
BOW = np.array([1.10, .62, 0])                                                      # the mooring line is made fast here


def env(x, phi, off=0.):
    """A point of the envelope: x along it, phi in degrees from the side towards -z over the top. Twelve panels, each a little puffed."""
    x, phi = np.broadcast_arrays(np.asarray(x, float), np.radians(np.asarray(phi, float))); r = girth(x) * (1 - .028 * (1 - np.abs(np.sin(6 * phi))) ** 3) + off; return np.stack((x, CY + r * np.sin(phi), -r * np.cos(phi)), -1)


def radial(P): d = P - np.array([0, CY, 0]); d[..., 0] *= .35; return unit(d)


def section(x, v, off=0.):
    """A point of the hull's side: v = 0 at the keel, 1 at the rail (the side towards -z)."""
    x, v = np.broadcast_arrays(np.asarray(x, float), np.asarray(v, float)); a, t, k = beam(x) + off, sheer(x), keel(x); return np.stack((x, k + (t - k) * v ** 1.6, -a * np.sin(v * np.pi / 2) ** .7), -1)


def lobes(circles, n=44):
    """The outline of overlapping circles (x, y, r), seen from the origin."""
    a = np.linspace(0, 2 * np.pi, n, endpoint=False); d = np.stack((np.cos(a), np.sin(a)), 1); far = np.zeros(n)
    for x, y, r in circles: b = d @ np.array([x, y]); k = b * b - (x * x + y * y - r * r); far = np.maximum(far, np.where(k > 0, b + np.sqrt(np.maximum(k, 0)), 0))
    return d * far[:, None]


PUFFY = lobes([(-.140, -.012, .058), (-.062, .048, .082), (.052, .052, .088), (.140, .000, .062), (.040, -.030, .066), (-.050, -.034, .064)])


def envelope(m, rng):
    edges = [-1.40, -1.20, -.80, -.42, .02, .46, .86, 1.44]; phi = np.linspace(-90, 270, 49)
    for i, rgb in enumerate((IVORY, STRIPE, IVORY, STRIPE, IVORY, STRIPE, IVORY)):
        n = (3, 4, 4, 4, 4, 4, 7)[i]; x = np.linspace(edges[i], edges[i + 1], n) if i < 6 else edges[6] + (edges[7] - edges[6]) * np.sin(np.linspace(0, np.pi / 2, n)); P = env(x[None, :], phi[:, None]); seam = (1 - np.abs(np.sin(6 * np.radians(phi)))) ** 3
        base = np.minimum(2, tone(CLAY, *rgb)) * (1.0 - .20 * seam[:, None, None]); loft(m, rng, P, radial(P.copy()), np.broadcast_to(base, P.shape), 'clay', 1.0)
    for x in edges[1:-1]: hem(m, rng, env(x, np.linspace(-90, 270, 37), .002), .0085, (255, 246, 224), 4)
    # the cloud of the title, sewn on where the ship looks at the pier
    for side in (0, 1):
        o = PUFFY; f = lambda q, up: env(.24 + q[:, 0], (22 + np.degrees(q[:, 1] / RB)) if side == 0 else 180 - (22 + np.degrees(q[:, 1] / RB)), up); tri = ears(o if np.sum(o[:, 0] * np.roll(o[:, 1], -1) - np.roll(o[:, 0], -1) * o[:, 1]) > 0 else o[::-1]); o = o if np.sum(o[:, 0] * np.roll(o[:, 1], -1) - np.roll(o[:, 0], -1) * o[:, 1]) > 0 else o[::-1]
        P = f(o, .016); N = radial(P.copy()); T = weave(rng, P[None], .5)[0]; c = np.minimum(2, tone(CLOTH, *SKY) * 1.05)
        for t in tri: q = P[t]; t = t if np.cross(q[1] - q[0], q[2] - q[0]) @ N[t].sum(0) > 0 else t[::-1]; m.add([P[t]], [N[t]], [T[t]], c * (1 + .10 * N[t][:, 1:2]))
        ring = np.concatenate((o, o[:1])); hem(m, rng, f(ring, .017), .0085, CREAM, 4)
        s = star(.066, .54) + [.004, .012]; P = f(np.concatenate((s, [[.004, .012]])), .022); N = radial(P.copy()); c = np.minimum(2, tone(CLOTH, *HONEY) * 1.05)
        for i in range(10): t = [10, i, (i + 1) % 10]; q = P[t]; t = t if np.cross(q[1] - q[0], q[2] - q[0]) @ N[t].sum(0) > 0 else t[::-1]; m.add([P[t]], [N[t]], [[T[0]] * 3], c)
    # the swag: four sagging cloths a side with a cream cord along the top
    xs = [-1.16, *KNOBS, 1.22]; u = np.linspace(0, 1, 11); v = np.linspace(0, 1, 5); s = np.sin(np.pi * u)
    for side in (0, 1):
        for k in range(4):
            x = xs[k] + (xs[k + 1] - xs[k]) * u; top = -5 - 8 * s; low = top - (3 + 25 * s ** .8); a = top[None] + (low - top)[None] * v[:, None]; off = .012 + .036 * np.sin(np.pi * v[:, None] * .85) * s[None] + .007 * np.sin(u * 25)[None] * v[:, None]; P = env(x[None], a if side == 0 else 180 - a, off)
            drape(m, rng, P, radial(P.copy()), SAGE, None, 0, .7, .30, .16); line = env(x, top if side == 0 else 180 - top, .022); limb(m, rng, line, .0165, CREAM, 5, 'cloth', CLOTH); hem(m, rng, P[-1], .0085, (118, 146, 104), 4)
        for x in xs[1:-1]: ball(m, env(x, -5 if side == 0 else 185, .034), .040, tone(CLAY, *GOLD) * 1.1, rings=4, sides=8, dark=.55)
    # fins, collar and nose
    fin = smooth_ring([(-.98, .60), (-1.20, .80), (-1.46, .93), (-1.70, .95), (-1.86, .82), (-1.88, .62), (-1.74, .44), (-1.52, .30), (-1.30, .30), (-1.08, .42)], 22)
    for a in (42, 138, 222, 318): d = np.array([0, np.sin(np.radians(a)), -np.cos(np.radians(a))]); puff(m, rng, fin, .11, SAGE, np.stack(((1., 0, 0), d, np.cross((1., 0, 0), d)), 1), (0, CY, 0), CREAM, (((-1.20, .46), (-1.66, .86)), ((-1.40, .40), (-1.78, .66))))
    lathe(m, rng, [[(-1.36, .315), (-1.44, .285)], [(-1.44, .285), (-1.455, .300), (-1.50, .300), (-1.515, .280)], [(-1.515, .255), (-1.62, .225), (-1.665, .190)], [(-1.665, .190), (-1.690, .120), (-1.695, .0)]], [CREAM, GOLD, CREAM, CREAM], 16, None, (0, CY, 0))
    lathe(m, rng, [[(1.405, .200), (1.425, .212), (1.455, .205)], [(1.455, .180), (1.500, .165), (1.540, .125), (1.560, .060), (1.565, .0)]], [GOLD, (236, 196, 112)], 14, None, (0, CY, 0)); ball(m, (1.585, CY, 0), (.036, .034, .034), tone(CLAY, *GOLD) * 1.1, rings=3, sides=8)
    return m


def hull(m, rng):
    x = np.r_[np.linspace(-.92, .75, 9), .86, .95, 1.03, 1.09, 1.135]; steps = [0, .34, .52, .68, .84, 1.]; flip = np.array([1, 1, -1.])
    for side in (1, -1):
        S = flip if side < 0 else np.ones(3)
        for i in range(5):
            v = np.linspace(steps[i], steps[i + 1], 4 if i == 0 else 3); t = (v - v[0]) / (v[-1] - v[0]); P = section(x[None, :], v[:, None], (.017 * (1 - t))[:, None]) * S; out = np.broadcast_to(np.array([0, -.35 if i < 2 else .0, -1.]) * S, P.shape)
            if i < 2: loft(m, rng, P, out, np.minimum(2, tone(CLAY, *((244, 230, 204) if i else (234, 216, 188)))) * np.interp(t, [0, .75, 1], [1.04, 1, .74])[:, None, None])
            else:
                u0, v0, u1, v1 = cell('planks', 0, (0, 0, 4, 3, 4)[i]); N = normals(P, out); T = np.stack(np.broadcast_arrays((x / 1.9 + .6 + .37 * i + (side < 0) * .5)[None, :], v0 + (v1 - v0) * (.10 + .80 * t)[:, None]), -1); c = lin(255, 244, 226) * (1.10, 1.02, 1.12)[i - 2] * np.interp(t, [0, .10, .75, 1], [1.24, 1.02, .96, .66])[:, None, None]; sheet(m, P, N, T, np.minimum(2, c * (1 + .12 * N[..., 1:2])))
    # the transom and the inside of the fore deck
    v = np.linspace(0, 1, 9); a = section(np.full(9, -.92), v, .010); P = np.stack([a * [1, 1, k] for k in (1, .5, 0, -.5, -1)], 1); loft(m, rng, P, np.broadcast_to([-1., 0, 0], P.shape), np.minimum(2, tone(CLAY, 176, 128, 92)))
    xi = np.linspace(.10, 1.06, 8); fl = .335
    for side in (1, -1):
        S = flip if side < 0 else np.ones(3); vf = np.clip(((fl - keel(xi)) / (sheer(xi) - keel(xi))), 0, 1) ** (1 / 1.6); P = np.stack([section(xi, vf + (1 - vf) * k, -.026) * S for k in (0, .5, 1)]); u0, v0, u1, v1 = cell('planks', 0, 3); N = normals(P, np.broadcast_to(np.array([0, .1, 1.]) * S, P.shape)); sheet(m, P, N, np.stack(np.broadcast_arrays((xi / 1.9)[None], (v0 + (v1 - v0) * np.array([.1, .5, .9]))[:, None]), -1), lin(236, 216, 190) * np.array([.62, .8, 1.])[:, None, None])
    for i in range(5):                                                              # the boards of the fore deck run across
        a = .14 + .165 * i; w = lambda q: float(beam(q)) * np.sin(np.clip((fl - keel(q)) / (sheer(q) - keel(q)), 0, 1) ** (1 / 1.6) * np.pi / 2) ** .7 - .015; b = min(a + .155, 1.0); plate(m, np.array([[a, -w(a)], [b, -w(b)], [b, w(b)], [a, w(a)]]), .030, .006, wood(rng, (1.06, 1.0, .94)), boards(rng, 2 + i % 2, 1), turn((1, 0, 0), 90), (0, fl, 0), back=False)
    # the rail: cream paint, thick, up over the stem into a curl
    t = np.r_[np.linspace(-.93, .75, 11), .87, .97, 1.05]; right = np.stack((t, sheer(t) + .012, -beam(t) - .006), 1); tip = np.array([[1.105, .690, -.030]]); r = np.r_[np.full(11, .036), .037, .038, .040, .042]
    for S in (1, -1): limb(m, rng, np.concatenate((right, tip)) * [1, 1, S], r, IVORY, 7)
    b = -beam(-.93) - .006; limb(m, rng, [[-.935, sheer(-.92) + .012, b], [-.950, sheer(-.92) + .020, 0], [-.935, sheer(-.92) + .012, -b]], .036, IVORY, 7)
    limb(m, rng, [[1.045, .30, 0], [1.085, .44, 0], [1.115, .60, 0], [1.150, .725, 0], [1.205, .790, 0], [1.262, .770, 0], [1.268, .712, 0], [1.232, .695, 0]], [.034, .042, .050, .048, .040, .032, .026, .020], IVORY, 8)
    limb(m, rng, [[-.90, .10, 0], [-.60, .012, 0], [0, -.016, 0], [.50, .006, 0], [.80, .075, 0], [.97, .20, 0], [1.05, .31, 0]], [.030, .034, .036, .036, .034, .032, .032], (228, 208, 178), 6)
    # brass rings with a rope slung between them
    ring = lambda q, S: section(q, .80, .036) * [1, 1, S]; stops = (-.70, .02, .64, .98)
    for S in (1, -1):
        for q in stops[:3]: hoop(m, rng, ring(q, S), (0, .25, -S), .036, .0125, GOLD, 12, 5)
        for a, b in zip(stops, stops[1:]): f = np.linspace(0, 1, 8); p = np.stack([ring(a + (b - a) * k, S) * [1, 0, 1] + UP * (np.interp(k, [0, 1], [ring(a, S)[1], ring(b, S)[1]]) - .018 - (.105 if b - a > .5 else .05) * np.sin(np.pi * k)) + [0, 0, -S * .012] for k in f]); rope(m, p, .0135, 5)
        for q, k in zip(stops[:3], KNOBS):                                          # up to the envelope
            a, b = ring(q, S) + [0, .036, 0], env(k, -8 if S > 0 else 188, .040); f = np.linspace(0, 1, 7)[:, None]; rope(m, a + (b - a) * f + [0, 0, S * .022] * np.sin(np.pi * f), .0195, 6); ball(m, a + (b - a) * .10, (.034, .040, .034), lin(214, 180, 128) * 1.4, 'rope', 3, 6); ball(m, b + (a - b) * .03, (.032, .044, .032), lin(214, 180, 128) * 1.4, 'rope', 3, 6)
        for q in (-.34, .32): bag(m, rng, section(q, .86, .052) * [1, 1, S] - [0, .02, 0], S)
    return m


def bag(m, rng, at, side):
    """A sandbag on a short line."""
    R = turn((0, 0, 1), 90); prof = [[(0., .0), (.006, .036), (.034, .062), (.080, .066), (.120, .050), (.146, .022)], [(.146, .022), (.166, .034), (.176, .030)]]
    lathe(m, rng, [[(a - .176, b) for a, b in q] for q in prof], [(222, 196, 152), (236, 214, 176)], 9, R, at, .22, 'cloth', CLOTH); lashing(m, rng, np.asarray(at) - [0, .030, 0], UP, .017, 2, .008); rope(m, [np.asarray(at) - [0, .012, 0], np.asarray(at) + [0, .055, side * .026]], .0075, 4)


def cabin(m, rng):
    x0, x1, hw, lo, hi = -.80, .14, .285, .40, .835
    for S in (1, -1):
        R = np.eye(3) if S > 0 else turn((0, 1, 0), 180); n = 8; w = (x1 - x0) / n
        for i in range(n): plate(m, np.array([[-w / 2 + .002, lo], [w / 2 - .002, lo], [w / 2 - .002, hi], [-w / 2 + .002, hi]]), .034, .006, wood(rng, (1.12, 1.02, .93), vary=.10), boards(rng, (4, 3, 4)[i % 3], 1), R, (x0 + w * (i + .5), 0, -S * (hw - .017)), back=False)
        for q in PORTS: hoop(m, rng, (q, PORT_Y, -S * (hw + .006)), (0, 0, 1), .092, .0215, (250, 232, 198), 18, 6, .20); hoop(m, rng, (q, PORT_Y, -S * (hw + .017)), (0, 0, 1), .0735, .0085, GOLD, 16, 4)
        plank(m, rng, (x1 - x0 + .03, .040, .030), ((x0 + x1) / 2, .500, -S * (hw + .010)), None, 3, .007, (1.1, 1.04, .96))
    arch = lambda k: np.concatenate(([[-hw * k, lo], [hw * k, lo]], np.stack((np.cos(np.linspace(0, np.pi, 9)) * hw * k, hi - .035 + np.sin(np.linspace(0, np.pi, 9)) * .112), 1)))
    plate(m, arch(1.), .040, .008, wood(rng, (1.06, .98, .90)), boards(rng, 4, 1), turn((0, 1, 0), -90), (x1, 0, 0), back=False)
    # the wall towards the propeller: six boards with corners all the way up, or the shade baked under the roof would run over the whole wall; a round window
    n = 6; e = np.linspace(-hw, hw, n + 1); f = np.linspace(0, 1, 6); u0, v0, u1, v1 = cell('planks', 0, 3)
    for i in range(n):
        z = np.array([e[i] + .003, e[i + 1] - .003]); top = hi - .035 + .112 * np.sqrt(np.maximum(0, 1 - (z / hw) ** 2)); y = lo + (top[None] - lo) * f[:, None]; P = np.stack((np.full(y.shape, x0 - .020), y, np.broadcast_to(z, y.shape)), -1)
        T = np.stack((rng.uniform(.2, 1.2) + y / 1.9, np.broadcast_to(v0 + (v1 - v0) * np.array([.08, .92]), y.shape)), -1); sheet(m, P, np.broadcast_to([-1., .1, 0], P.shape), T, lin(255, 246, 230) * np.array([1.12, 1.02, .93]) * rng.uniform(.92, 1.08))
    hoop(m, rng, (x0 - .026, PORT_Y, 0), (1, 0, 0), .092, .0215, (250, 232, 198), 18, 6, .20); hoop(m, rng, (x0 - .037, PORT_Y, 0), (1, 0, 0), .0735, .0085, GOLD, 16, 4)
    # the door to the fore deck, its little window and a knob
    F = turn((0, 1, 0), -90); door = np.concatenate(([[-.120, .345], [.120, .345], [.120, .660]], arc(0, .660, .120, 0, 180, 8)[1:])); plate(m, door * [1.20, 1.05] - [0, .020], .026, .007, paintwork(CLAY, (250, 234, 204)), swatch('clay', rng), F, (x1 + .024, 0, 0), back=False); plate(m, door, .030, .007, wood(rng, (1.0, .92, .84)), boards(rng, 2, 1), F, (x1 + .034, 0, 0), back=False)
    hoop(m, rng, (x1 + .050, .665, 0), (1, 0, 0), .054, .011, GOLD, 14, 5); ball(m, (x1 + .062, .520, .080), .016, tone(CLAY, *GOLD) * 1.1, rings=3, sides=6)
    # the roof: a green shell with a cream rim and two ribs
    X = np.r_[-.905, -.88, -.80, -.62, -.36, -.10, .10, .19, .245, .262]; a = np.linspace(-1, 1, 13); mid = (X[0] + X[-1]) / 2; k = np.abs((X - mid) / (X[-1] - mid)); high = .225 * (1 - k ** 5 * .72); zz = np.sin(a * np.pi / 2) * .348; yy = .795 + np.cos(a * np.pi / 2)[:, None] ** .80 * high[None]; P = np.stack(np.broadcast_arrays(X[None], yy, zz[:, None] * (1 - .10 * k[None] ** 6)), -1); out = np.stack(np.broadcast_arrays(.5 * np.sign(X - mid)[None] * k[None] ** 5, .9 * np.ones(P.shape[:2]), np.sin(a * np.pi / 2)[:, None]), -1)
    loft(m, rng, P, out, np.minimum(2, tone(CLAY, *LEAF)) * 1.03); loft(m, rng, P - UP * .022, -out, tone(CLAY, 92, 106, 84)); edge = np.concatenate((P[0], P[1:-1, -1], P[-1, ::-1], P[1:-1, 0][::-1], P[:1, 0])) - UP * .010; limb(m, rng, edge, .0205, (196, 208, 158), 6, close=False)
    for i in (3, 5): limb(m, rng, P[:, i] + out[:, i] * .004, .0115, (158, 184, 134), 5)
    return m


PORTS, PORT_Y = (-.625, -.330, -.035), .672


def tackle(m, rng):
    """What stands about: engine, flag, lantern bracket, a crate of apples, a coil of rope."""
    g = Mesh(); back = np.diag([-1., 1, -1.])
    lathe(m, rng, [[(.90, .176), (.92, .182), (1.00, .182), (1.015, .172)], [(1.015, .172), (1.016, .142)], [(1.016, .142), (1.095, .134), (1.105, .124)], [(1.105, .124), (1.106, .092)], [(1.106, .092), (1.175, .080), (1.190, .066)], [(1.190, .066), (1.225, .030)]], [GOLD, (196, 146, 72), (232, 190, 104), (196, 146, 72), GOLD, (196, 146, 72)], 16, back, (0, HUB[1], 0), .30)
    for i in range(8): a = i * np.pi / 4 + .3; ball(m, (-.96, HUB[1] + np.sin(a) * .184, np.cos(a) * .184), .0135, tone(CLAY, 246, 214, 140), rings=2, sides=5)
    # the pennant
    a, b = np.array([.985, .60, 0]), np.array([1.065, 1.150, 0]); limb(m, rng, [a, (a + b) / 2, b], [.021, .019, .016], (176, 122, 82), 7); ball(m, b + [.004, .022, 0], .030, tone(CLAY, *GOLD) * 1.1, rings=4, sides=8, dark=.55); hoop(m, rng, a + [.004, .03, 0], b - a, .026, .010, GOLD, 10, 5)
    u, v = np.linspace(0, 1, 11), np.linspace(0, 1, 5); d = unit(b - a); long = .44 - .13 * (1 - np.abs(2 * v - 1)) ** 1.0; hang = b - d * .012 - d * (.215 * v)[:, None]; P = hang[:, None] + np.stack(np.broadcast_arrays(long[:, None] * u[None] * .97, -.055 * u[None] ** 1.6 + .022 * np.sin(u * 8.5)[None] * u[None], .060 * np.sin(u * 7.0 + .5)[None] * u[None] ** .7), -1); w = np.broadcast_to(.10 + .85 * u[None] ** 1.3, P.shape[:2])
    for S in (-1, 1): N = normals(P, np.broadcast_to([0, 0, float(S)], P.shape)); sheet(m, P + N * .003, N, weave(rng, P, .6), np.minimum(2, tone(CLOTH, *CORAL)) * (1 + .22 * np.sin(u * 7.0 + 1.6)[None, :, None] * S), w)
    # the lantern under the curl of the stem
    rope(m, [LANTERN + [0, .200, 0], [1.236, .700, 0]], .0085, 5); lantern(m, rng, LANTERN, .78, ((112, 142, 100), (134, 164, 116)))
    crate(m, rng, (.355, .350, -.115), (.21, .15, .17), turn((0, 1, 0), 8)); [apple(m, g, rng, np.array([.355 + x, .505 + y, -.115 + z]), k) for k, (x, y, z) in enumerate(((-.055, 0, -.040), (.050, 0, -.045), (0, .006, .035), (-.060, .004, .040), (.058, .002, .040), (-.005, .055, -.005)))]
    lashing(m, rng, (.62, .385, .070), UP, .062, 3, .017); lashing(m, rng, (.62, .388, .070), UP, .030, 2, .015); m.join(g); return m


def ship_boat(seed=311):
    rng = np.random.default_rng(seed); m = Mesh(); hull(m, rng); cabin(m, rng); tackle(m, rng); return bake(m, .30, 40, ground=False)


def ship_bag(seed=312):
    rng = np.random.default_rng(seed); m = Mesh(); envelope(m, rng); return bake(m, .34, 40, ground=False)


def ship_prop(seed=313):
    """Four brass blades round a hub, turning about x."""
    rng = np.random.default_rng(seed); m = Mesh(); ball(m, (-.014, 0, 0), (.052, .046, .046), tone(CLAY, *GOLD) * 1.1, rings=5, sides=9, dark=.6); blade = smooth_ring([(-.016, .030), (.016, .030), (.050, .120), (.064, .200), (.046, .270), (0, .296), (-.046, .270), (-.064, .200), (-.050, .120)], 18)
    for i in range(4): plate(m, blade, .016, .005, lambda q, n, k: np.minimum(2, tone(CLAY, 238, 200, 122) * (1 if k == 'face' else 1.25)), swatch('clay', rng), turn((1, 0, 0), 90 * i + 20) @ turn((0, 1, 0), 90) @ turn((0, 1, 0), 24))
    return bake(m, .12, 32, ground=False)


def pane(m, at, way, r, rgb=(150, 200, 224), glare=True):
    """A round window: lighter at the top, a slanting gleam. Drawn with the glass material, which lights up at night."""
    at, way = np.asarray(at, float), unit(np.asarray(way, float)); u = unit(np.cross(UP, way)); v = np.cross(way, u); t = np.linspace(0, 2 * np.pi, 19); s = np.array([1, .72, .40, 0]); P = at + np.stack([(np.outer(np.cos(t), u) + np.outer(np.sin(t), v)) * r * k + way * r * .22 * (1 - k * k) for k in s]); N = unit(way + (P - at) / r * .5); u0, v0, u1, v1 = cell('clay', inset=24); high = ((P - at) @ v) / r
    T = np.stack((u0 + (u1 - u0) * (.3 + .3 * ((P - at) @ u) / r), v0 + (v1 - v0) * (.4 + .3 * high)), -1); c = np.minimum(2, tone(CLAY, *rgb)) * (.92 + .22 * high[..., None]) * np.array([.74, 1, 1.05, 1.05])[:, None, None]; sheet(m, P, N, T, np.minimum(2, c))
    if glare:
        for a, b, w in ((-.10, .52, .15), (.22, .30, .07)): q = lambda x, y: at + (u * x + v * y) * r + way * r * (.225 * (1 - x * x - y * y) + .02); p = np.array([[q(a - .34, -.18 * b * 2 + y0) for y0 in (0, w * 2)], [q(a + .22, b + y0) for y0 in (0, w * 2)]]); sheet(m, p, np.broadcast_to(way, p.shape), np.broadcast_to(T[-1, 0], (2, 2, 2)), np.full(3, 1.95))
    return m


def ship_glass(seed=314):
    m = Mesh()
    for S in (1, -1): [pane(m, (q, PORT_Y, -S * .287), (0, 0, -S), .079) for q in PORTS]
    pane(m, (-.827, PORT_Y, 0), (-1, 0, 0), .079); return pane(m, (.187, .665, 0), (1, 0, 0), .050)


# ---- the pier -------------------------------------------------------------------------------------------------------------------------------------
PIER_LAMP = np.array([-1.035, 1.255, 1.26])                                         # the glass of its lantern


def pier(seed=321):
    """3.3 m of boards on two beams, held up by struts from the cliff; round posts with a rope rail, a lantern on the shore, a striped wind sock, a life ring, two bollards for the ship."""
    rng = np.random.default_rng(seed); m = Mesh(); L, n = 3.30, 13; pitch = L / n
    for i in range(n):
        z = L / 2 - pitch * (i + .5); new = i == 8; row = 1 if new else (3, 2, 4, 3, 3, 2, 4)[i % 7]; long = 1.33 + rng.uniform(-.055, .055); dx = rng.uniform(-.025, .025); y = rng.uniform(-.005, .004); R = turn((0, 1, 0), rng.uniform(-1.0, 1.0)) @ turn((0, 0, 1), rng.uniform(-.3, .3))
        plank(m, rng, (long, .058, pitch - .021), (dx, -.058 + y, z), R, row, .012, (1.10, 1.04, .98) if new else (1.06, 1.0, .95), .005)
        pegs(m, [((s * .47 + rng.uniform(-.012, .012), y + .001, z + k), (0, 1, 0)) for s in (-1, 1) for k in ((-.055, .055) if new else (rng.uniform(-.03, .03),))], .0155, .52)
    plank(m, rng, (.30, .020, .145), (.22, .002, L / 2 - pitch * 4.45), turn((0, 1, 0), 7), 0, .006, (1.0, .97, .92)); pegs(m, [((.22 + a, .023, L / 2 - pitch * 4.45 + b), (0, 1, 0)) for a, b in ((-.12, -.03), (-.12, .045), (.12, -.045), (.12, .03))], .010, .52)      # a board nailed over a crack
    for s in (-1, 1): plank(m, rng, (.105, .135, L - .10), (s * .43, -.193, 0), None, 4, .012, (.98, .92, .88))
    posts = (1.26, -.10, -1.44)
    for z in posts: pole(m, rng, [(-.86, -.250, z), (0, -.255, z), (.86, -.250, z)], [.060, .064, .060], 9, '4', (1.04, .98, .92))
    for s in (-1, 1): pole(m, rng, [(s * .43, -1.38, 1.60), (s * .43, -.80, .52), (s * .43, -.235, -.56)], [.060, .058, .054], 8, 'bark', (1.05, 1.0, .95))
    pole(m, rng, [(-.66, -.86, .56), (.66, -.86, .56)], .050, 8, 'bark', (1.05, 1, .95)); [lashing(m, rng, (s * .43, -.84, .57), (0, .46, -.88), .060, 3, .014) for s in (-1, 1)]
    # posts: a tall one for the lantern, rounded ones for the rail, two bollards
    x = .70
    def post(px, z, low, high, r, cap=True):
        pole(m, rng, [(px, low, z), (px + .006, (low + high) / 2, z), (px, high, z)], [r * 1.04, r, r * .94], 9, '4', (1.10, 1.04, .98), ends=True)
        if cap: ball(m, (px, high + r * .22, z), (r * 1.10, r * .74, r * 1.10), lin(250, 214, 166) * 1.05, rings=4, sides=9, dark=.72)
    for px, z in ((x, posts[0]), (-x, posts[1]), (x, posts[1])): post(px, z, -.56, .47, .060); lashing(m, rng, (px, .345, z), UP, .058, 3, .0155); lashing(m, rng, (px, -.215, z), (0, .7, 1), .070, 2, .015)
    for px in (-x, x): post(px, posts[2], -.52, .355, .104, False); lashing(m, rng, (px, .150, posts[2]), UP, .102, 4, .026); moss_pad(m, rng, np.array([px * 1.04, .372, posts[2] + .03]), (0, 1, .1), .055, .95)
    # rope rails; the side where the ship lies stays open
    for a, b, h in (((-x, posts[0]), (-x, posts[1]), (.350, .350)), ((-x, posts[1]), (-x, posts[2]), (.350, .215)), ((x, posts[0]), (x, posts[1]), (.350, .350))):
        f = np.linspace(0, 1, 9); rope(m, np.stack([np.full(9, a[0]) + .062 * np.sign(a[0]) * np.sin(np.pi * f) ** .3 * .3, h[0] + (h[1] - h[0]) * f - .085 * np.sin(np.pi * f), a[1] + (b[1] - a[1]) * f], 1), .0165, 5)
    # the lantern post
    z = posts[0]; pole(m, rng, [(-x, -.56, z), (-x + .010, .30, z), (-x - .008, 1.05, z), (-x + .006, 1.72, z)], [.084, .074, .064, .056], 9, '5', (1.14, 1.08, 1.02)); ball(m, (-x + .006, 1.755, z), (.070, .056, .070), tone(CLAY, *BRASS), rings=3, sides=8); lashing(m, rng, (-x, .345, z), UP, .072, 4, .0165); lashing(m, rng, (-x, 1.47, z), UP, .059, 3, .015); F = turn((0, 1, 0), 180)
    o = np.concatenate(([[-.02, .000], [.06, -.045], [.18, -.030]], arc(.335, .010, .060, -120, 100, 8), [[.20, .062], [.06, .060], [-.02, .068]])); plate(m, o, .046, .011, wood(rng, (1.04, 1.0, .96)), boards(rng, 4, 0), F, (-x, 1.575, z)); plate(m, np.array([[.02, 0], [.05, 0], [.17, .125], [.125, .135]]), .034, .008, wood(rng, (1.0, .96, .92)), boards(rng, 5, 0), F, (-x, 1.42, z))
    rope(m, [PIER_LAMP + [0, .30, 0], (-x - .335, 1.575, z)], .009, 5); lantern(m, rng, PIER_LAMP, 1.12)
    # a small board under the arm: an airship cut out of wood
    q = Mesh(); plate(q, np.concatenate((arc(.115, 0, .085, -90, 90, 7), arc(-.115, 0, .085, 90, 270, 7))), .024, .008, paintwork(CLAY, (250, 236, 208)), swatch('clay', rng), back=True); egg = arc(0, .022, .001, 0, 345, 18) * 0 + np.stack((np.cos(np.linspace(0, 2 * np.pi, 19)[:-1]) * .092, .022 + np.sin(np.linspace(0, 2 * np.pi, 19)[:-1]) * .046), 1)
    for f in (-1, 1): plate(q, egg, .010, .003, paintwork(CLAY, HONEY), swatch('clay', rng), None, (0, 0, f * .016), back=True); plate(q, np.array([[-.045, -.052], [.045, -.052], [.058, -.034], [-.058, -.034]]), .010, .003, paintwork(CLAY, (166, 112, 78)), swatch('clay', rng), None, (0, 0, f * .016), back=True); [plate(q, np.array([[a - .010, -.021], [a + .010, -.021], [a + .013, .064], [a - .013, .064]]), .012, .002, paintwork(CLAY, CREAM), swatch('clay', rng), None, (0, 0, f * .0165), back=True) for a in (-.036, .036)]
    m.join(q, turn((0, 0, 1), -2), (-x - .02, .905, z - .085)); [rope(m, [(-x - .02 + a, .985, z - .085), (-x - .02 + a * .35, 1.075, z - .060)], .0075, 4) for a in (-.10, .10)]
    # the wind sock the letters speak of: a hoop on a slender mast, five stripes of cloth that lift in the breeze
    z = posts[1]; mast = np.array([-x, 1.98, z]); pole(m, rng, [(-x, .40, z), (-x + .012, 1.2, z), mast], [.029, .025, .020], 7, '3', (1.12, 1.06, 1.0), ends=False); ball(m, mast + [0, .024, 0], .032, tone(CLAY, *GOLD) * 1.1, rings=4, sides=8, dark=.55); lashing(m, rng, (-x, .56, z), UP, .030, 3, .010)
    s = np.linspace(0, 1, 16); off = .055 + .62 * s; side = .05 * np.sin(s * 4); line = mast + np.stack((-.707 * (off + side), -.110 - .060 * s - .20 * s ** 2.2, .707 * (off - side)), 1); r = .098 - .046 * s; pos, nrm, _ = tube(line, r, 10, up=UP); hoop(m, rng, line[0], line[0] - line[1], .098, .0095, GOLD, 14, 5); limb(m, rng, [mast - UP * .030, line[0] + [0, .098, 0]], .0075, GOLD, 5); limb(m, rng, [mast - UP * .215, line[0] - [0, .098, 0]], .0075, GOLD, 5)
    for k in range(5):
        i = slice(3 * k, 3 * k + 4); fold = 1 + .05 * np.cos(np.arange(11) * 1.9)[None, :, None] * np.linspace(0, 1, 4)[:, None, None]; w = np.broadcast_to((s[i] ** 1.4 * .9)[:, None], (4, 11))
        for side in (1, -1): P = line[i][:, None] + (pos[i] - line[i][:, None]) * (1 if side > 0 else .965); sheet(m, P, nrm[i] * side, weave(rng, P, .5), np.minimum(2, tone(CLOTH, *(CORAL if k % 2 == 0 else CANVAS))) * fold * (1 + .18 * nrm[i][..., 1:2]) * (1 if side > 0 else .62), w)
    # a life ring on the post by the berth
    hoop(m, rng, (x - .004, .235, posts[1] - .098), (.10, .12, -1), .128, .043, CREAM, 24, 8, .22, paint=lambda t: CORAL if (t * 4) % 1 < .30 else (250, 240, 218)); rope(m, [(x - .06, .350, posts[1] - .085), (x, .455, posts[1] - .070), (x + .06, .350, posts[1] - .085)], .009, 4)
    return bake(m, .34, 40, ground=False)


def gangplank(seed=331):
    """Two fresh boards with four cleats, laid from the pier's edge (x = 0) over the rail of the boat. World/AirshipMooring turns it with the swell."""
    rng = np.random.default_rng(seed); m = Mesh()
    for s, row in ((-1, 1), (1, 2)): plank(m, rng, (1.16, .034, .172), (.56, -.034, s * .089), turn((0, 1, 0), s * .3), row, .008, (1.12, 1.06, 1.0), .004)
    for i, x in enumerate((.17, .43, .69, .95)): plank(m, rng, (.036, .019, .33 + .01 * (i % 2)), (x, 0, rng.uniform(-.006, .006)), turn((0, 1, 0), rng.uniform(-2, 2)), 4, .006, (1.0, .96, .92)); pegs(m, [((x, .020, s * .118), (0, 1, 0)) for s in (-1, 1)], .0085, .52)
    for s in (-1, 1): lashing(m, rng, (.035, -.017, s * .089), (1, 0, 0), .052, 2, .013); hoop(m, rng, (1.115, .012, s * .118), (1, 0, 0), .030, .0085, GOLD, 12, 5)
    return bake(m, .16, 36, ground=False)


PIECES = dict(ship_boat=ship_boat, ship_bag=ship_bag, ship_prop=ship_prop, ship_glass=ship_glass, pier_0=pier, gangplank_0=gangplank)
if __name__ == '__main__':
    import os
    folder = Path(os.environ['KIT_OUT']) if os.environ.get('KIT_OUT') else None
    for name in sys.argv[1:] or PIECES: write(name, PIECES[name](), *([folder] if folder else []))
