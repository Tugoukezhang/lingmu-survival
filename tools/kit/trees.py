"""python -B tools/kit/trees.py [name ...]: the trees. A crown is a few leaf umbrellas in tiers: every umbrella is laid with rows of broad leaves
like a tiled roof, the lowest row hangs free, and between the tiers the boughs show. Pines are skirts of long leaves round a mast.
Two pieces a tree, so that a crown can sway and step aside by itself: tree_0..2 / crown_0..2 and pine_0..1 / crown_pine_0..1.
Authored three metres high (the pines 3.4); leaves come from tools/kit/leaves.py. felled_0 / crown_felled_0: the stump of a three-metre tree."""
from pathlib import Path
import sys

import numpy as np
from scipy.interpolate import CubicSpline
from scipy.spatial import ConvexHull

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import cell
from kit import Mesh, bake, lin, skin, tone, tube, turn, unit, write
from leaves import LEAVES, MEAN

UP = np.array([0, 1., 0]); BARK = (168, 128, 98); H = 3.0
way = lambda a: np.array([np.cos(a), 0, np.sin(a)])


def curve(points, n, dense=1.):
    p = np.array(points, float); s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]; return CubicSpline(s / s[-1], p)(np.linspace(0, 1, n) ** dense)


# ---- wood ----------------------------------------------------------------------------------------------------------------------------
def limb(mesh, rng, path, r, sides, low, high, lobes=None, close=(None, .01), long=1.25):
    """A stem with the bark strip along it, darker below and lit along its back. lobes(ring, angle) swells it (roots, ridges)."""
    n = len(path); pos, nrm, run = tube(path, r, sides, .05); a = np.linspace(0, 2 * np.pi, sides + 1); swell = np.ones((n, sides + 1)) if lobes is None else lobes(run[:, None], a[None]); swell[:, -1] = swell[:, 0]
    pos = path[:, None] + (pos - path[:, None]) * swell[..., None]
    if lobes is not None:                                           # normals of the swollen surface
        da = np.gradient(pos[:, :-1], axis=1); da[:, 0] = (pos[:, 1] - pos[:, -2]) / 2; da[:, -1] = (pos[:, 0] - pos[:, -3]) / 2; dr = np.gradient(pos[:, :-1], axis=0); q = unit(np.cross(da, dr)); q *= np.sign((q * nrm[:, :-1]).sum(-1, keepdims=True)); nrm = np.concatenate((q, q[:, :1]), 1)
    u0, v0, u1, v1 = cell('bark'); s = a / (2 * np.pi); uv = np.stack((np.broadcast_to(run[:, None] / long + rng.uniform(0, 1), (n, sides + 1)), np.broadcast_to(v0 + (v1 - v0) * (.06 + .88 * np.abs(2 * s - 1)), (n, sides + 1))), -1)
    h = np.clip(run / run[-1], 0, 1)[:, None, None]; back = np.clip(nrm[..., 1:2], -.4, 1); c = (np.asarray(low) * (1 - h) + np.asarray(high) * h) * (.92 + .42 * back) * (.80 + .20 * np.clip((swell[..., None] - .92) / .25, 0, 1.2)); skin(mesh, pos, nrm, uv, np.broadcast_to(c, (n, sides + 1, 3)), close=close); return pos


def trunk(rng, path, foot, neck, roots=5, sides=15, rings=11):
    """Broad foot on five toes, a waist, and ridges that run up from the toes."""
    m = Mesh(); p = curve(path, rings, 1.35); y = np.clip(p[:, 1], 0, None); k = np.exp(-y / (.085 * H)); f = np.linspace(0, 1, rings); r = (neck + (foot - neck) * (1 - f) ** 1.6) * (1 + .62 * k); r[-1] *= .55; a0 = rng.uniform(0, 6.28); off = rng.uniform(-.25, .25, roots)
    def lobes(run, a):
        out = np.zeros(np.broadcast(run, a).shape)
        for i in range(roots): d = np.angle(np.exp(1j * (a - a0 - i * 2 * np.pi / roots - off[i]))); out = np.maximum(out, np.exp(-(d / .34) ** 2))
        low = np.exp(-np.clip(run - .05 * H, 0, None) / (.075 * H)); return 1 + low * (.50 * out - .10) + .05 * (1 - low) * np.sin(a * 5 + run * 1.7 + a0)
    limb(m, rng, p, r, sides, tone(BARK, 142, 98, 74), tone(BARK, 188, 138, 98), lobes); return m, p, r


def knot(mesh, rng, at, out, size):
    """Where a bough once was: a swollen ring round a dark hollow."""
    out = unit(out); side = unit(np.cross(UP, out)); up = np.cross(out, side); n = 9; a = np.linspace(0, 2 * np.pi, n + 1); ring = np.outer(np.cos(a), side) + np.outer(np.sin(a), up) * 1.25; u0, v0, u1, v1 = cell('bark'); T = lambda s: np.stack((a / 12 + .2, np.full(n + 1, v0 + (v1 - v0) * s)), 1)
    P = np.stack((at + ring * size * 1.7 - out * .03, at + ring * size * 1.15 + out * size * .26, at + ring * size * .72 + out * size * .20, at + ring * size * .55 - out * size * .04)); N = unit(np.stack((ring + out * .3, ring * .3 + out, -ring * .5 + out, -ring + out * .4)))
    C = np.array([.86, 1.12, .80, .34])[:, None, None] * tone(BARK, 188, 138, 98); skin(mesh, P, N, np.stack([T(s) for s in (.2, .4, .6, .8)]), np.broadcast_to(C, P.shape), close=(None, None)); tri = np.stack((np.broadcast_to(at, (n, 3)), P[3][:-1], P[3][1:]), 1)
    flip = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0]) @ out < 0; tri[flip] = tri[flip][:, [0, 2, 1]]; mesh.add(tri, out, [[(.3, (v0 + v1) / 2)]], tone(BARK, 52, 36, 40))


# ---- leaves --------------------------------------------------------------------------------------------------------------------------
def band(row, low=3, high=10): return 1 - (row + 1) / 4 + low / 1024, 1 - row / 4 - high / 1024


SOLID = (.56, 1 - .06)                                              # a spot of leaf without holes, for the dark undersides
TOP, MID, LOW = tone(MEAN, 146, 190, 78), tone(MEAN, 84, 148, 72), tone(MEAN, 40, 102, 80)


FAR = False                                                          # --far: the light crowns for trees in the distance (World/KitDetail.cs)


class Crown:
    """Umbrellas know each other: leaves that would hide inside a neighbour are left out."""
    def __init__(self, seed, high, tint=(1, 1, 1)): self.rng, self.high, self.tint, self.domes = np.random.default_rng(seed), high, np.array(tint, float), []

    def dome(self, at, radius, deep, lean=(0, 0), **more): self.domes.append(dict(at=np.array(at, float) * H, r=radius * H, h=deep * H, rot=turn((1, 0, 0), lean[0]) @ turn((0, 0, 1), lean[1]), **more)); return self

    def hidden(self, p, own, tight=.84):
        for i, d in enumerate(self.domes):
            if i == own: continue
            q = (p - d['at']) @ d['rot']; low = q[1] < 0; e = np.array([d['r'], d['h'] if not low else d['h'] * .35, d['r']]) * tight
            if ((q / e) ** 2).sum() < 1: return True
        return False

    def colour(self, p, d, t, fall):
        """Light on the shoulders, deep and cool under the rim; the whole crown does the same in the large."""
        big = np.clip((p[1] / self.high - .38) / .55, 0, 1); own = np.clip((p[1] - d['at'][1]) / d['h'], -.3, 1); k = np.clip(.40 * own + .46 * big + .12 + .10 * (t - .5), 0, 1); c = MID + (TOP - MID) * np.clip(k * 2 - 1, 0, 1) if k > .5 else LOW + (MID - LOW) * k * 2; return c * d['tint'] * self.tint * (1 - .10 * fall)

    def build(self, rows=((0, 0, 40), (1, 22, 61), (0, 44, 82), (1, 64, 104)), wide=.262, reach=.45):
        m = Mesh(); rng = self.rng; crown = np.mean([d['at'] for d in self.domes], axis=0) * [1, 1, 1]
        for i, d in enumerate(self.domes):
            d.setdefault('tint', np.array([rng.uniform(.93, 1.07), rng.uniform(.96, 1.04), rng.uniform(.90, 1.08)])); inward = np.arctan2(crown[2] - d['at'][2], crown[0] - d['at'][0]) + np.pi / 7
            for k, (row, a, b) in enumerate(d.get('rows', rows)): self.ring(m, i, d, d.get('kind', row), a, b, inward + rng.uniform(-.2, .2) + k * .2, d.get('wide', wide), crown, last=k == len(d.get('rows', rows)) - 1)
            self.under(m, i, d)
        hulls = Mesh(); ball = unit(np.random.default_rng(1).normal(0, 1, (90, 3)))
        for d in self.domes: q = np.where(ball[:, 1:2] < 0, ball * [.90, .30, .90], ball * .90) * [d['r'], d['h'], d['r']] @ d['rot'].T + d['at']; hulls.add(q[ConvexHull(q).simplices], UP, (0, 0), (1, 1, 1))
        return m, hulls.packed()[0]

    def ring(self, m, own, d, row, a, b, seam, wide, crown, last=False):
        """One row of leaves from polar angle a to b (degrees from the top of the umbrella). Each leaf is folded along its middle."""
        rng = self.rng; n = max(5, int(round(2 * np.pi * d['r'] * np.sin(np.radians(min(b, 90))) / (wide * (LEAVES[0] / LEAVES[row]) ** .8)))); v0, v1 = band(row); k0 = rng.integers(LEAVES[row]); cap = a == 0; spans = 2 if last or cap else 1; v1 = v0 + (v1 - v0) * (.62 if cap else 1); n += cap; drop = rng.uniform(-.09, .10, n); lift = rng.uniform(.8, 1.25, n); flare = d.get('flare', .10)
        def at(col, t):                                             # col: half leaves; odd = the middle of a leaf
            j = col // 2 % n; mid = col % 2; ang = seam + np.pi * col / n; more = drop[j] * t if mid else (drop[j - 1] + drop[j]) * .5 * t; up = lift[j] if mid else (lift[j - 1] + lift[j]) * .5
            f = np.radians(a + (b - a) * (t + more)); s, c = np.sin(f), np.cos(f); rad = s * (1 + flare * up * t ** 1.6 + (.045 if mid else -.02) * t) * (1 + (.012 if not last else 0)); y = (c if c > 0 else c * d.get('hang', 1.15)) + (.045 * t if cap else 0)
            p = np.array([np.cos(ang) * rad * d['r'], y * d['h'] + .015 * d['h'] * (1 - t), np.sin(ang) * rad * d['r']]) * (1 if cap else 1 - .13 * (1 - t) ** 1.4); q = unit(np.array([np.cos(ang) * s / d['r'], max(c, -.1) / d['h'] + .25 / d['r'], np.sin(ang) * s / d['r']])); return p @ d['rot'].T + d['at'], q @ d['rot'].T, more
        for j in range(n):
            if all(self.hidden(at(2 * j + 1, t)[0], own, d.get('bury', .88)) for t in (.35, .95)): continue
            for half in (0,) if FAR else (0, 1):                    # from afar a leaf is one flat piece, without its fold
                for s in range(1 if FAR else spans):
                    t0, t1 = (0, 1) if FAR else (s / spans, (s + 1) / spans); c0, c1 = 2 * j + half, 2 * j + (2 if FAR else half + 1); quad = [(c0, t0), (c1, t0), (c1, t1), (c0, t1)]; P, N = zip(*[at(c, t)[:2] for c, t in quad]); P, N = np.array(P), np.array(N)
                    N = unit(N * .72 + unit(P - (crown - UP * .25 * H)) * .42); T = np.array([(((k0 + j) % LEAVES[row] + c / 2 - j) / LEAVES[row], v1 - (v1 - v0) * t) for c, t in quad]); C = np.array([self.colour(p, d, t, t if last else 0) for p, (c, t) in zip(P, quad)]); W = np.array([(.75 if last else .28) * t ** 1.5 + .08 for c, t in quad])
                    for tri in ((0, 1, 2), (0, 2, 3)):
                        tri = list(tri)
                        if np.linalg.norm(np.cross(P[tri[1]] - P[tri[0]], P[tri[2]] - P[tri[0]])) < 1e-7: continue
                        if np.cross(P[tri[1]] - P[tri[0]], P[tri[2]] - P[tri[0]]) @ N[tri].sum(0) < 0: tri = tri[::-1]
                        m.add(P[tri], N[tri], T[tri], C[tri], W[tri], 1)

    def under(self, m, own, d, n=9):
        """What one sees from below: a dark ceiling behind the hanging leaves."""
        a = np.linspace(0, 2 * np.pi, n + 1); wide = .78 if FAR else .93; rim = np.stack((np.cos(a) * d['r'] * wide, np.full(n + 1, .10 * d['h']), np.sin(a) * d['r'] * wide), 1) @ d['rot'].T + d['at']; mid = d['at'] + d['rot'] @ np.array([0, .42 * d['h'], 0]); dark = tone(MEAN, 44, 92, 62) * d['tint'] * self.tint * .74
        for i in range(n): q = np.array([mid, rim[i], rim[i + 1]]); q = q if np.cross(q[1] - q[0], q[2] - q[0])[1] < 0 else q[[0, 2, 1]]; m.add(q, -UP + .001, [[SOLID]], dark, 0, 1)

    def loose(self, m, count, size=.15, sprout=True):
        """Single leaves that stand off the roof, and a sprout on the highest umbrella."""
        rng = self.rng; tops = sorted(range(len(self.domes)), key=lambda i: -self.domes[i]['at'][1])
        for i in range(count):
            d = self.domes[tops[i % len(tops)]]; a, f = rng.uniform(0, 6.28), np.radians(rng.uniform(12, 62)); q = np.array([np.cos(a) * np.sin(f), np.cos(f), np.sin(a) * np.sin(f)]); p = (q * [d['r'], d['h'], d['r']] * 1.0) @ d['rot'].T + d['at']
            if self.hidden(p, tops[i % len(tops)], .98): continue
            out = unit(q * [1, 1.4, 1]); along = unit(way(a) * 1.0 + UP * .55); self.card(m, 0, size * rng.uniform(.8, 1.2), p, out, along, self.colour(p, d, 1, 0) * 1.12)
        if not sprout: return
        d = self.domes[tops[0]]; p = d['at'] + d['rot'] @ np.array([0, d['h'] * .97, 0])
        for t in (0, 1.4): self.card(m, 1, size * 1.25, p, way(t + .4), UP + way(t) * .15, (TOP * .6 + MID * .4) * 1.05 * self.tint, down=False)

    def card(self, m, kind, size, at, out, up, c, down=True):
        """A loose piece from the last row of the sheet; the single leaf is painted hanging, so its root is at the top."""
        u0, u1 = kind / 4 + .006, (kind + 1) / 4 - .006; v0, v1 = .006, .25 - .006; out, up = unit(out), unit(up); right = unit(np.cross(up, out)); out = np.cross(right, up)
        P = np.array([at - right * size * .5 - up * .02, at + right * size * .5 - up * .02, at + right * size * .5 + up * size + out * size * .22, at - right * size * .5 + up * size + out * size * .22]); T = np.array([(u0, v1), (u1, v1), (u1, v0), (u0, v0)]) if down else np.array([(u0, v0), (u1, v0), (u1, v1), (u0, v1)])
        for tri in ([0, 1, 2], [0, 2, 3]): m.add(P[tri], unit(UP + out * .4), T[tri], [[c * .8, c * .8, c][0 if t < 2 else 2] for t in tri], [.1 if t < 2 else .9 for t in tri], 1)


def boughs(wood, rng, crown, start, thick, below=.10, skip=()):
    """From the fork into the heart of each umbrella."""
    for i, d in enumerate(crown.domes):
        if i in skip: continue
        s = np.asarray(start(d), float); e = d['at'] + d['rot'] @ np.array([0, .30 * d['h'], 0]); bend = s * .42 + e * .58 - UP * below * H * .55; r = thick * np.clip(d['r'] / (.20 * H), .7, 1.2)
        limb(wood, rng, curve([s, bend, e], 5), np.linspace(r, r * .42, 5), 5, tone(BARK, 148, 104, 78), tone(BARK, 162, 114, 82))


def finish(wood, crown, hulls, shade=lin(112, 138, 158)):
    """Bake the corners dark: the crown shades the boughs, the umbrellas shade each other."""
    bake(crown, .62, 32, shade=shade, low=.22, ground=False, only=hulls); bake(wood, .55, 40, shade=lin(148, 132, 150), low=.24, foot=.08, only=np.concatenate((wood.packed()[0], hulls))); return wood, crown


# ---- the trees -----------------------------------------------------------------------------------------------------------------------
def broad(seed):
    rng = np.random.default_rng(200 + seed); c = Crown(210 + seed, H); a = rng.uniform(0, 6.28); lean = ((.02, -.02), (.085, .02), (-.03, .03))[seed]
    if seed == 0:                                                   # broad and even: five below, three above, one hat
        for i in range(5): q = a + i * 1.2566 + rng.uniform(-.10, .10); c.dome(way(q) * rng.uniform(.27, .31) + UP * rng.uniform(.455, .510), rng.uniform(.195, .225), .130, (np.sin(q) * 13, -np.cos(q) * 13))
        for i in range(3): q = a + .6 + i * 2.094 + rng.uniform(-.15, .15); c.dome(way(q) * .165 + UP * rng.uniform(.665, .705), rng.uniform(.190, .210), .132, (np.sin(q) * 9, -np.cos(q) * 9))
        c.dome((.01, .845, .0), .195, .150)
    if seed == 1:                                                   # leans to one side, a low branch reaches out
        for i, (q, r, y, s) in enumerate(((.0, .33, .50, .215), (1.15, .27, .455, .190), (2.35, .25, .52, .205), (3.70, .28, .465, .200), (5.0, .29, .53, .205))): c.dome(way(a + q) * r + UP * y + np.array([lean[0], 0, lean[1]]) * .5, s, .128, (np.sin(a + q) * 14, -np.cos(a + q) * 14))
        for q, r, y, s in ((.5, .17, .70, .205), (3.0, .16, .665, .195)): c.dome(way(a + q) * r + UP * y + np.array([lean[0], 0, lean[1]]), s, .132, (np.sin(a + q) * 9, -np.cos(a + q) * 9))
        c.dome((lean[0] * 1.5, .835, lean[1] * 1.5), .205, .155)
    if seed == 2:                                                   # two hats of different height
        for i in range(5): q = a + i * 1.2566 + rng.uniform(-.16, .16); c.dome(way(q) * rng.uniform(.25, .32) + UP * (.47 + .05 * (i % 2)), rng.uniform(.185, .215), .126, (np.sin(q) * 13, -np.cos(q) * 13))
        c.dome(way(a + .3) * .14 + UP * .71, .200, .140, (4, -4)); c.dome(way(a + 3.4) * .17 + UP * .66, .195, .135, (-4, 6)); c.dome(way(a + 1.9) * .15 + UP * .655, .170, .120); c.dome(way(a + .9) * .055 + UP * .875, .165, .135); c.dome(way(a + 3.9) * .115 + UP * .800, .150, .125, (0, 4))
    crown, hulls = c.build(); c.loose(crown, 7, sprout=seed == 1)
    top = np.array([lean[0], .74, lean[1]]) * H; path = [(0, -.05 * H, 0), (0, .02 * H, 0), (lean[0] * -.2 * H, .20 * H, lean[1] * -.2 * H), (lean[0] * .3 * H, .40 * H, lean[1] * .3 * H), top]; wood, p, r = trunk(rng, path, .102 * H, .042 * H)
    fork = lambda d: p[np.searchsorted(p[:, 1], (.33 if d['at'][1] < .58 * H else .52) * H)]; boughs(wood, rng, c, fork, .036 * H, skip=(len(c.domes) - 1,)); q = rng.uniform(0, 6.28); i = np.searchsorted(p[:, 1], .17 * H); knot(wood, rng, p[i] + way(q) * r[i] * .93, way(q) + UP * .12, .026 * H)
    return finish(wood, crown, hulls)


def pine(seed):
    high = 3.4; rng = np.random.default_rng(300 + seed); c = Crown(310 + seed, high, (.80, .92, 1.02)); tiers = ((.24, .345, .135), (.40, .295, .130), (.55, .240, .125), (.695, .180, .120), (.83, .118, .115)) if seed == 0 else ((.21, .330, .130), (.345, .300, .125), (.485, .250, .122), (.62, .205, .118), (.75, .150, .115), (.87, .095, .110))
    for i, (y, r, h) in enumerate(tiers): a = rng.uniform(0, 6.28); c.dome((way(a) * .012 + UP * y) * high / H, r * high / H, h * high / H, (rng.uniform(-4, 4), rng.uniform(-4, 4)), kind=2, flare=.16, hang=1.5, wide=.29, bury=.70, rows=((2, 0, 44), (2, 30, 74), (2, 55, 101)) if r > .14 else ((2, 0, 60), (2, 38, 103)))
    crown, hulls = c.build(); c.loose(crown, 2, sprout=seed == 1); path = [(0, -.05, 0), (0, .06, 0), (.03, .30 * high, .02), (-.02, .6 * high, 0), (0, .90 * high, 0)]; wood, p, r = trunk(rng, path, .064 * high, .026 * high, roots=4, sides=12, rings=11); return finish(wood, crown, hulls)


def felled(seed=0):
    """What the axe leaves: the toes of the trunk, a slanting cut with its year rings, moss, two caps and a new sprout."""
    from timber import EDGE, SAWN, moss_pad
    rng = np.random.default_rng(420 + seed); m = Mesh(); g = Mesh(); high = .098 * H; ys = np.array([-.05, -.004, .022, .052, .098]) * H; p = np.stack((ys * .04, ys, ys * 0), 1); k = np.exp(-np.clip(ys, 0, None) / (.085 * H)); r = np.array([.102, .102, .099, .095, .092]) * H * (1 + .62 * k); a0 = rng.uniform(0, 6.28); off = rng.uniform(-.25, .25, 5); sides = 20
    def lobes(run, a):
        out = np.zeros(np.broadcast(run, a).shape)
        for i in range(5): d = np.angle(np.exp(1j * (a - a0 - i * 2 * np.pi / 5 - off[i]))); out = np.maximum(out, np.exp(-(d / .34) ** 2))
        return 1 + np.exp(-np.clip(run - .05 * H, 0, None) / (.075 * H)) * (.50 * out - .10)
    before = len(m.p); pos = limb(m, rng, p, r, sides, tone(BARK, 142, 98, 74), tone(BARK, 188, 138, 98), lobes, close=(None, None)); slant = lambda q: q + UP * ((q[..., :1] * .20 + q[..., 2:] * .09) * np.clip(q[..., 1:2] / high, 0, 1) ** 2)
    for i in range(before, len(m.p)): m.p[i] = slant(np.asarray(m.p[i]))
    top = slant(pos[-1][:-1]); mid = top.mean(0); n = unit(np.cross(top[5] - top[0], top[10] - top[0])); n = n if n[1] > 0 else -n; rim = mid + (top - mid) * .90 + n * .014; core = mid + n * .018; u0, v0, u1, v1 = cell('rings', inset=14); cc = np.array([(u0 + u1) / 2, (v0 + v1) / 2]); far = np.linalg.norm(top - mid, axis=1).max(); sc = np.array([u1 - u0, v1 - v0]) / 2 / far * .97; tex = lambda q: cc + (q - mid)[..., [0, 2]] * sc
    def face(q, normal, c): q = np.array(q); o = slice(None) if np.cross(q[1] - q[0], q[2] - q[0]) @ n > 0 else slice(None, None, -1); m.add([q[o]], normal, [tex(q[o])], [np.array(c)[o]])
    for i in range(sides):
        j = (i + 1) % sides; w = unit(n + unit(top[i] + top[j] - 2 * mid) * .8); face([top[i], top[j], rim[j]], w, [EDGE, EDGE, EDGE * 1.35]); face([top[i], rim[j], rim[i]], w, [EDGE, EDGE * 1.35, EDGE * 1.35]); face([core, rim[i], rim[j]], n, [SAWN * 1.16] * 3)
    def ring(a, y):                                                 # the bark at this angle and height
        angles = np.arctan2(pos[2, :-1, 2], pos[2, :-1, 0]); j = np.abs(np.angle(np.exp(1j * (angles - a)))).argmin(); return np.array([np.interp(y, pos[:, j, 1], pos[:, j, c]) for c in range(3)])
    for a, y, size in ((a0 + .75, .19, .085), (a0 + 2.6, .10, .070), (a0 + 3.3, .24, .055)): out = way(a); moss_pad(m, rng, ring(a, y) + out * .004, unit(out + UP * .75), size, .92)
    from town import ball
    for a, d, s in ((a0 + 1.62, .035, .058), (a0 + 1.90, .070, .040)):
        at = ring(a, .015) * [1, 0, 1] + way(a) * d; stem = np.array([at - UP * .02, at + UP * s * .7, at + UP * s * 1.15]); limb(m, rng, stem, np.array([.42, .32, .30]) * s, 7, lin(214, 190, 160), lin(255, 240, 214)); ball(m, at + UP * s * 1.42, (s * .92, s * .62, s * .92), lin(214, 112, 78), rings=5, sides=9)
    out = way(a0 + 4.1); c = Crown(1, H); at = ring(a0 + 4.1, .07) + out * .005; c.card(g, 1, .24, at, out, UP + out * .35, TOP * 1.02, down=False); c.card(g, 1, .19, at + np.cross(out, UP) * .03, unit(out + np.cross(out, UP)), UP + out * .15, MID * 1.15, down=False)
    bake(m, .30, 40, shade=lin(112, 104, 142), low=.24, foot=.08); return m, g


PIECES = {**{f'tree_{i}': (lambda i=i: broad(i)) for i in range(3)}, **{f'pine_{i}': (lambda i=i: pine(i)) for i in range(2)}, 'felled_0': felled}
if __name__ == '__main__':
    import os
    folder = Path(os.environ['KIT_OUT']) if 'KIT_OUT' in os.environ else None; put = (lambda n, m: write(n, m, folder)) if folder else write
    if '--far' in sys.argv: FAR = True; sys.argv.remove('--far'); _put = put; put = lambda n, m: _put(n + '_far', m) if n.startswith('crown') else None
    for name in sys.argv[1:] or PIECES: wood, crown = PIECES[name](); put(name, wood); put('crown_' + (name[5:] if name.startswith('tree') else name), crown)
