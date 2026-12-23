"""python -B tools/kit/farm.py [name ...]: the farm. soil_0..2: one tilled plot, two rounded furrows with clods and pebbles (its own painted
sheet, Kit/soil). crop_<carrot|strawberry|sunflower|starwheat|pumpkin>_<0..3>: what stands on a plot, from the seedlings to the ripe crop;
leaves and flowers come from the painted crop sheet (Kit/crops), fruit is modelled. North is +z; the player looks north, so faces turn to -z."""
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import aspect, cell
from kit import Mesh, bake, card, lin, occlusion, shell, skin, solid, tone, tube, unit, write

UP = np.array([0, 1., 0]); ROWS = (.25, -.25)                       # furrows of neighbouring plots line up, half a metre apart
CLAY = (188, 176, 164)                                              # mean of the plain swatch that smooth fruit is painted with
STEM_LOW, STEM = tone(CLAY, 96, 128, 58), tone(CLAY, 150, 182, 82)


def way(a): return np.array([np.cos(a), 0, np.sin(a)])


def furrow(x, z, rng_shift):
    """Height of the tilled earth."""
    e = np.clip((.455 - np.maximum(np.abs(x), np.abs(z)) + .018 * np.sin(9 * x + 7 * z + rng_shift)) / .085, 0, 1); e = e * e * (3 - 2 * e); w = .012 * np.sin(6.3 * x + rng_shift) + .008 * np.sin(14 * x + 2 * rng_shift)
    return -.022 + e * (.050 + .050 * (.5 + .5 * np.cos(2 * np.pi * (z + w - .25) / .5)) ** 1.25 + .006 * np.sin(23 * x + 3 * z + rng_shift) + .005 * np.sin(17 * z - 11 * x))


def soil(index):
    rng = np.random.default_rng(1000 + index); m = Mesh(); n = 21; s = rng.uniform(0, 6); g = np.linspace(-.48, .48, n); X, Z = np.meshgrid(g, g, indexing='ij'); Y = furrow(X, Z, s); d = 1e-3
    N = unit(np.stack((-(furrow(X + d, Z, s) - Y) / d * 1.5, np.ones_like(Y), -(furrow(X, Z + d, s) - Y) / d * 1.5), -1)); P = np.stack((X, Y, Z), -1); shift = (rng.uniform(.25, 1), .2 * index)
    paint = lambda p: np.stack((p[..., 0] / 2.5 + shift[0], .885 + (p[..., 2] - .25) / 2.5 - shift[1]), -1); T = paint(P); h = np.clip((Y + .02) / .09, 0, 1)[..., None]; C = np.array([.98, .98, 1.0]) * (.86 + .26 * h)
    a = np.array([[(i, j), (i, j + 1), (i + 1, j + 1)] for i in range(n - 1) for j in range(n - 1)] + [[(i, j), (i + 1, j + 1), (i + 1, j)] for i in range(n - 1) for j in range(n - 1)]); I, J = a[..., 0], a[..., 1]; keep = (Y[I, J] > -.0215).any(1); I, J = I[keep], J[keep]
    m.add(P[I, J], N[I, J], T[I, J], C[I, J])
    for i in range(17):                                             # clods, mostly on the flanks of the furrows
        x, z = rng.uniform(-.42, .42), rng.choice(ROWS) + rng.choice([-1, 1]) * rng.uniform(.05, .19); r = rng.uniform(.016, .042); at = np.array([x, furrow(x, z, s) + r * .18, z]); q = unit(rng.normal(size=(9, 3))) * [r, r * .72, r * .9]; stone = i % 8 == 7
        light = tone((150, 90, 60), 196, 190, 182) if stone else np.array([1.12, 1.08, 1.04]); lift = np.array([0, .885 - shift[1] + (.012 if not stone else .0)])
        solid(m, shell(q, r * .20, 20.), lambda p, nn, k: light * rng.uniform(.88, 1.10) * (1.16 if k != 'face' else 1.) * (.80 + .24 * max(0, nn[1])), lambda p, nn, k: lift + [shift[0] + x / 2.5, 0] + p[:, [0, 2]] / 2.5, at=at)
    return bake(m, .16, 28, shade=lin(140, 118, 132), foot=.0, ground=False)


PEBBLE = (0.2036, 0.9546); GREY = (185, 159, 140)                              # the palest spot of the soil painting: the only place where light things can take their colour from


def heap(index):
    """soil_heap_*: a place worth digging: loose earth in a low heap that has cracked open, clods and pebbles round it, grass pushed aside, and in
    the crack something that glints."""
    rng = np.random.default_rng(1700 + index); m = Mesh(); g = Mesh(); a = np.linspace(0, 2 * np.pi, 23); s = rng.uniform(0, 6); wide = np.array([.335, .285]); tall = .155
    lob = 1 + .07 * np.sin(3 * a + s) + .05 * np.sin(5 * a - 2 * s); crack = rng.uniform(-.5, .5)
    def top(x, z):
        r = np.hypot(x / wide[0], z / wide[1]) / np.interp(np.arctan2(z / wide[1], x / wide[0]) % (2 * np.pi), a, lob); e = np.clip(1 - r, 0, 1); body = tall * (1 - (1 - e) ** 2.1) + (.010 * np.sin(31 * x + s) * np.sin(27 * z + 2 * s) + .012 * np.sin(13 * x - 9 * z + s)) * np.clip(e * 3, 0, 1)
        q = x * np.sin(crack) - z * np.cos(crack) + .018 * np.sin(24 * (x * np.cos(crack) + z * np.sin(crack)) + s); along = np.abs(x * np.cos(crack) + z * np.sin(crack)) / .20; return body - .056 * np.exp(-(q / .026) ** 2) * np.clip(1.25 - along, 0, 1) - .012
    n = 26; gx = np.linspace(-.40, .40, n); X, Z = np.meshgrid(gx, gx, indexing='ij'); Y = top(X, Z); d = 2e-3; N = unit(np.stack((-(top(X + d, Z) - Y) / d, np.ones_like(Y), -(top(X, Z + d) - Y) / d), -1)); P = np.stack((X, Y, Z), -1); shift = rng.uniform(.35, 1); brush = lambda p: np.stack((p[..., 0] / 2.4 + shift, .912 + p[..., 2] * .25), -1)
    C = np.array([1.36, 1.27, 1.20]) * (.74 + .44 * np.clip((Y + .01) / tall, 0, 1))[..., None]; i, j = (v.reshape(-1, 1) for v in np.meshgrid(np.arange(n - 1), np.arange(n - 1), indexing='ij')); I, J = np.concatenate((i + [[0, 0, 1]], i + [[0, 1, 1]])), np.concatenate((j + [[0, 1, 1]], j + [[0, 1, 0]]))
    keep = (Y[I, J] > -.0105).any(1); I, J = I[keep], J[keep]; m.add(P[I, J], N[I, J], brush(P)[I, J], C[I, J]); spot = lambda p, nn, kind: np.tile([PEBBLE], (len(p), 1))
    def lump(x, z, r, light, stone=False, sink=.25, flat=.74):
        q = unit(rng.normal(size=(11, 3))) * [r, r * flat, r * .92]; at = np.array([x, max(0, float(top(np.array(x), np.array(z)))) + r * sink, z]); solid(m, shell(q, r * .17, 18.), lambda p, nn, kind: light * rng.uniform(.88, 1.10) * (1.18 if kind != 'face' else 1.) * (.76 + .30 * max(0, nn[1])), spot if stone else lambda p, nn, kind: brush(p + at * [1, 1, .6]), at=at)
    for i in range(14):
        b = rng.uniform(0, 6.28); far = rng.uniform(.62, 1.22); lump(np.cos(b) * wide[0] * far, np.sin(b) * wide[1] * far, rng.uniform(.018, .046), np.array([1.50, 1.40, 1.32]))
    for i in range(5): b = s + i * 1.3; far = rng.uniform(1.0, 1.28); lump(np.cos(b) * wide[0] * far, np.sin(b) * wide[1] * far, rng.uniform(.020, .034), tone(GREY, 178, 176, 172), True, .15, .62)
    along = np.array([np.cos(crack), 0, np.sin(crack)])                # what glints: two small amber crystals, half in the crack
    for off, high, w, tip in ((.012, .135, .030, .30), (-.052, .080, .021, -.42)):
        at = along * off; at = at + UP * (float(top(np.array(at[0]), np.array(at[2]))) + .004); axis = unit(UP + along * tip - np.array([0, 0, .25])); side = unit(np.cross(axis, [0, 0, 1.])); ring = np.linspace(0, 2 * np.pi, 6, endpoint=False) + rng.uniform(0, 1); q = np.array([[np.cos(v) * w * k, h * high, np.sin(v) * w * k] for h, k in ((-.25, .86), (.42, 1.0), (.70, .94)) for v in ring] + [[w * .28, high, w * .1]])
        def amber(p, nn, kind, high=high): t = np.clip(p[:, 1:2] / high, 0, 1); return np.minimum(2, (tone(GREY, 214, 118, 40) * (1 - t) + tone(GREY, 255, 226, 132) * t) * (rng.uniform(.80, 1.12) if kind == 'face' else 1.45))
        solid(m, shell(q, .0035, 8.), amber, spot, np.stack((side, axis, np.cross(side, axis)), 1), at)
    for i in range(7):                                              # tufts pushed outwards, two crossed cards each
        b = s + i * .9 + rng.uniform(-.2, .2); o = way(b); at = o * [wide[0] * 1.13, 0, wide[1] * 1.13]; h = rng.uniform(.085, .135)
        for turn_ in (.4, 1.97): card(g, cell('blooms', 1, 3), (h * 1.25, h), at - UP * .008, way(b + turn_), UP + o * .45, lin(226, 246, 204) * 1.02, (.0, .8), .10, 1, normal=UP + o * .3, foot=lin(146, 176, 128) * .8)
    casters = m.packed()[0]; bake(m, .14, 30, shade=lin(132, 108, 122), ground=False); return m.join(bake(g, .10, 18, shade=lin(134, 140, 158), ground=False, only=casters))


def leaf(m, rng, foot, out, size, c, rise=.6, tint=1., bend=.3, sway=(.1, 1.), dark=.62, spin=0.):
    """A leaf of the crop sheet: grows out of `foot`, `rise` 0 = flat, 1 = upright."""
    out = unit(np.asarray(out, float) * [1, 0, 1]); side = np.cross(UP, out); grow = unit(out * (1 - rise) + UP * rise + side * spin); face = unit(UP * (1.02 - rise) + out * rise * .9); g = rng.uniform(.90, 1.10) * tint
    card(m, cell('crops', *c), (size * aspect('crops', *c), size), foot, face, grow, lin(250, 253, 232) * 1.22 * g, sway, bend, 2, normal=unit(UP + out * .45), flip=rng.random() < .5, foot=lin(196, 212, 190) * 1.15 * g * dark / .62)


def stalk(m, rng, path, r0, r1, low=STEM_LOW, high=STEM, sway=0.):
    path = np.asarray(path, float); n = len(path); r = np.linspace(r0, r1, n); pos, nrm, run = tube(path, r, 5); u0, v0, u1, v1 = cell('clay'); s = np.linspace(0, 1, 6); t = np.linspace(0, 1, n)
    uv = np.stack((np.broadcast_to(u0 + (u1 - u0) * s, (n, 6)), np.broadcast_to(v0 + (v1 - v0) * t[:, None], (n, 6))), -1); c = (low * (1 - t[:, None]) + high * t[:, None])[:, None] * (.86 + .22 * nrm[..., 1:2]); skin(m, pos, nrm, uv, np.broadcast_to(c, pos.shape), sway * t[:, None] ** 2 * np.ones(6), close=(None, r1 * .5)); return path[-1]


def face(m, rng, at, out, size, c, tint=1., sway=(.6, .9), up=UP):
    """A flower or a fruit that looks `out`."""
    out = unit(np.asarray(out, float)); up = unit(up - out * (up @ out) + [1e-4, 0, 0]); card(m, cell('crops', *c), (size * aspect('crops', *c), size), at, out, up, lin(255, 250, 240) * 1.28 * tint, sway, 0, 1, normal=unit(out + UP * .7), pivot=(.5, .5), foot=lin(236, 230, 226) * 1.14 * tint)


def spots(rng, xs, zs=ROWS, jit=.03): return [np.array([x + rng.uniform(-jit, jit), .062, z + rng.uniform(-jit, jit) * .6]) for z in zs for x in xs]


def seedlings(m, rng, places, size=.12):
    for p in places: leaf(m, rng, p, way(rng.uniform(3.6, 5.8)), size * rng.uniform(.85, 1.15), (3, 0), .82, 1.06, .1)


def ribbed(m, at, r, squash=.74, ribs=10, warm=(240, 142, 48), deep=(196, 88, 32), turn=0., lie=0.):
    """A pumpkin: grooves between fat ribs, darker in the grooves and below, a curved five-sided stalk."""
    k = ribs * 4; a = np.linspace(0, 2 * np.pi, k + 1) + turn; t = np.radians(np.array([4, 22, 42, 62, 82, 102, 124, 146, 170])); bulge = np.abs(np.cos((a - turn) * ribs / 2)) ** .55; w = .86 + .14 * bulge
    dip = np.exp(-(np.sin(t) / .34) ** 2); R = np.sin(t)[:, None] * (1 - (1 - w) * np.sin(t)[:, None] ** .6); y = squash * np.cos(t) - .20 * dip * np.sign(np.cos(t)); P = np.stack((np.cos(a) * R, np.broadcast_to(y[:, None], R.shape), np.sin(a) * R), -1); d = np.gradient(P, axis=1); e = np.gradient(P, axis=0); N = unit(np.cross(d, e)); N *= np.sign((N * (P + [0, 1e-3, 0])).sum(-1, keepdims=True)); d2 = P[:, 1] - P[:, -2]; N[:, 0] = N[:, -1] = unit(N[:, 1] + N[:, -2])
    c, s = np.cos(lie), np.sin(lie); L = np.array([[1, 0, 0], [0, c, -s], [0, s, c]]); u0, v0, u1, v1 = cell('clay'); f = np.abs(2 * np.linspace(0, ribs, k + 1) % 2 - 1); uv = np.stack((np.broadcast_to(u0 + (u1 - u0) * f, R.shape), np.broadcast_to((v0 + (v1 - v0) * np.linspace(0, 1, len(t)))[:, None], R.shape)), -1)
    g = np.clip(bulge, 0, 1)[None, :, None]; col = tone(CLAY, *deep) * (1 - g) + tone(CLAY, *warm) * g; col = col * (.80 + .34 * np.clip(P[..., 1:2] + .35, 0, 1)); base = np.asarray(at) + UP * r * squash * .92; skin(m, base + (P * r) @ L.T, N @ L.T, uv, col, close=(None, None))
    top = base + L @ np.array([0, r * (squash - .24), 0]); h = r * .62; stalk(m, None, [top, top + L @ np.array([.02, .42, 0]) * h, top + L @ np.array([.14, .78, .05]) * h, top + L @ np.array([.36, 1.0, .12]) * h], r * .20, r * .10, tone(CLAY, 118, 122, 58), tone(CLAY, 178, 168, 96))


def carrot_top(m, at, r):
    """The orange shoulder of a carrot looking out of the earth, with its fine rings."""
    a = np.linspace(0, 2 * np.pi, 11); y = np.array([-.5, .1, .5, .85, 1.05, 1.02]) * r; w = np.array([.86, .96, 1.0, .90, .55, .22]) * r; P = np.stack([np.stack((np.cos(a) * k, np.full(11, h), np.sin(a) * k), 1) for h, k in zip(y, w)]); N = unit(np.stack([np.stack((np.cos(a) * c, np.full(11, s), np.sin(a) * c), 1) for c, s in ((1, -.1), (1, .05), (1, .3), (.8, .9), (.3, 1), (-.2, 1))]))
    u0, v0, u1, v1 = cell('clay'); s = np.linspace(0, 1, 11); uv = np.stack((np.broadcast_to(u0 + (u1 - u0) * s, (6, 11)), np.broadcast_to((v0 + (v1 - v0) * np.linspace(0, 1, 6))[:, None], (6, 11))), -1)
    c = np.array([tone(CLAY, 204, 96, 34), tone(CLAY, 226, 112, 40), tone(CLAY, 246, 138, 52), tone(CLAY, 255, 160, 74), tone(CLAY, 214, 150, 62), tone(CLAY, 110, 128, 52)]); skin(m, np.asarray(at) + P, N, uv, np.broadcast_to(c[:, None], P.shape), close=(None, None))


def carrot(stage):
    rng = np.random.default_rng(1100 + stage); m = Mesh()
    if stage == 0: seedlings(m, rng, spots(rng, (-.30, -.10, .10, .30))); return m
    for p in spots(rng, (-.29, 0, .29)):
        n, h = ((4, .24), (6, .40), (6, .42))[stage - 1]; a0 = rng.uniform(0, 6)
        if stage == 3: carrot_top(m, p - UP * .010, rng.uniform(.050, .060)); p = p + UP * .045
        for i in range(n): leaf(m, rng, p, way(a0 + i * 6.283 / n + rng.uniform(-.25, .25)), h * rng.uniform(.84, 1.14), (0, 0), rng.uniform(.62, .84), np.array([.70, .80, 1.05]), .42, dark=.8)
    return m


def strawberry(stage):
    rng = np.random.default_rng(1200 + stage); m = Mesh()
    if stage == 0: seedlings(m, rng, spots(rng, (-.28, 0, .28))); return m
    for p in spots(rng, (-.22, .22)):
        n, h = ((5, .20), (9, .26), (9, .27))[stage - 1]; a0 = rng.uniform(0, 6)
        for i in range(n):
            a = a0 + i * 6.283 * .618; high = 1 - i / n; leaf(m, rng, p + UP * (.02 + .10 * high * (stage > 1)) + way(a) * .02, way(a), h * rng.uniform(.88, 1.12), (1, 0), .30 + .45 * high, .82 + .30 * high, .22)
        if stage == 2:
            for i in range(3): a = a0 + 1 + i * 2.1; leaf(m, rng, p + way(a) * .06 + UP * .03, way(a), .20, (2, 0), .72, 1.15, .1, dark=.9)
        if stage == 3:
            for i in range(5):
                a = -np.pi / 2 + (i - 2) * .72 + rng.uniform(-.15, .15); face(m, rng, p + way(a) * rng.uniform(.15, .20) + UP * rng.uniform(.045, .115), way(a) + UP * .30, rng.uniform(.115, .140), (1, 3), rng.uniform(.96, 1.08), (.2, .1))
            leaf(m, rng, p + way(a0) * .05 + UP * .04, way(a0), .20, (2, 0), .8, 1.15, .1, dark=.9)
    return m


def sunflower(stage):
    rng = np.random.default_rng(1300 + stage); m = Mesh()
    if stage == 0: seedlings(m, rng, spots(rng, (-.26, .02, .28)), .15); return m
    for k, (x, z) in enumerate(((-.21, .20), (.20, -.17))):
        h = ((.40, .36), (.78, .70), (.96, .82))[stage - 1][k]; p = np.array([x, .05, z]); lean = np.array([rng.uniform(-.05, .05), 0, -.05 * stage]); top = stalk(m, rng, [p, p + UP * h * .35 + lean * .1, p + UP * h * .7 + lean * .45, p + UP * h + lean], .021, .014, sway=.55); n = (4, 7, 8)[stage - 1]
        for i in range(n):
            t = .10 + .72 * i / n; a = k * 1.3 + i * 2.4; size = (.17, .24, .27)[stage - 1] * (1.12 - .5 * t); leaf(m, rng, p + UP * h * t + lean * t * t, way(a), size * rng.uniform(.9, 1.1), (0, 1), .38, .80 + .36 * t, .30, sway=(.55 * t * t, .55 * t * t + .4))
        if stage == 2: leaf(m, rng, top - UP * .02, way(-1.57), .19, (2, 1), .92, 1.05, 0, sway=(.55, .75), dark=.95)
        if stage == 3:
            o = unit(np.array([rng.uniform(-.15, .15), .30, -1.])); size = (.46, .40)[k]; b = top + o * .035; face(m, rng, b, o, size, (1, 1), 1., (.6, .8)); face(m, rng, b - o * .012, -o, size * .98, (1, 1), .52, (.6, .8)); a = np.linspace(0, 2 * np.pi, 13); s = unit(np.cross(UP, o)); u = np.cross(o, s); R = [(.20, -.030), (.215, -.004), (.13, .026)]
            P = np.stack([b + np.outer(np.cos(a), s) * r * size + np.outer(np.sin(a), u) * r * size + o * d for r, d in R]); N = np.stack([unit(np.outer(np.cos(a), s) + np.outer(np.sin(a), u) + o * q) for q in (-.6, .3, 2.2)]); u0, v0, u1, v1 = cell('crops', 1, 1); mid = np.array([(u0 + u1) / 2, (v0 + v1) / 2]); half = np.array([u1 - u0, v1 - v0]); ring = np.stack((np.cos(a), np.sin(a)), 1)
            T = np.stack([mid + ring * half * r for r in (.20, .205, .13)]); skin(m, P, N, T, np.array([.8, 1.15, 1.42])[:, None, None] * np.ones((3, 13, 3)), .6, close=(None, .004), layer=1)
    return m


def starwheat(stage):
    rng = np.random.default_rng(1400 + stage); m = Mesh(); gold = np.array([1.42, .98, 1.75]); places = spots(rng, (-.33, -.11, .11, .33), (.30, .06, -.20), .04)
    for q, p in enumerate(places):
        a = rng.uniform(0, 6.28); h = (.15, .31, .50, .52)[stage] * rng.uniform(.88, 1.12); tint = np.array([1., 1, 1]) if stage < 3 else gold * rng.uniform(.88, 1.06)
        for i in range(2 if stage else 1): leaf(m, rng, p - UP * .01, way(a + i * 1.57), h, (0, 2), .97, tint * 1.05, .12, dark=.72)
        if stage < 2: continue
        for i in range(2):
            b = a + 1 + i * 2.6; o = way(b); size = (.21, .27)[stage - 2] * rng.uniform(.9, 1.1); c = ((2, 3), (1, 2))[stage - 2]; leaf(m, rng, p + o * .03 + UP * h * rng.uniform(.62, .80), o, size, c, .93, np.array([1., 1, 1]) * rng.uniform(.96, 1.10), .16, sway=(.55, 1.), dark=.95, spin=rng.uniform(-.12, .12))
    return m


def pumpkin(stage):
    rng = np.random.default_rng(1500 + stage); m = Mesh(); c = np.array([-.05, .06, .06])
    if stage == 0: seedlings(m, rng, [np.array([-.18, .062, .22]), np.array([.15, .062, .25]), np.array([0, .062, -.22])], .16); return m
    if stage == 3: ribbed(m, (.17, .045, -.15), .205, turn=.3, lie=.06); ribbed(m, (-.27, .050, -.24), .115, turn=1.1, lie=-.12)
    n, size, reach = ((5, .24, .16), (10, .32, .30), (10, .33, .33))[stage - 1]
    for i in range(n):
        a = .5 + i * 2.4; far = reach * (.35 + .65 * ((i + .5) / n) ** .6); h = (.10, .20, .21)[stage - 1] * (1.25 - .55 * i / n); o = way(a); e = c + o * far
        if stage == 3 and np.hypot(e[0] - .17, e[2] + .15) < .22: e, h = e - o * .16 + np.array([-.02, 0, .10]), h * 1.35
        tip = stalk(m, rng, [c + o * .03, c + (e - c) * .55 + UP * h * .75, e + UP * h], .0105, .0075, sway=.25); leaf(m, rng, tip - o * size * .22 - UP * .005, o, size * rng.uniform(.88, 1.12), (2, 2), .22, .84 + .34 * h / .25, .30, sway=(.25, .6), dark=.80)
    if stage > 1:
        for a, r, c2 in ((-1.1, .30, (3, 2)), (-2.5, .27, (3, 2))): face(m, rng, c + way(a) * r + UP * (.14 if stage == 2 else .12), way(a) * .7 + UP * .8, .15, c2, 1., (.3, .3))
        for a in (-.35, 2.9): leaf(m, rng, c + way(a) * .34 - UP * .01, way(a), .17, (0, 3), .55, 1.1, .1, dark=.95)
    return m


CROPS = dict(carrot=carrot, strawberry=strawberry, sunflower=sunflower, starwheat=starwheat, pumpkin=pumpkin)


def grown(name, stage):
    """The finished piece: soft shade between the leaves and towards the earth."""
    m = CROPS[name](stage); return bake(m, .16, 24, shade=lin(134, 140, 158), low=.24, foot=.0, ground=False) if stage and m.packed()[5].min() == 0 else fade(m)


def fade(m):
    """Leaves only: a little darker near the earth."""
    p, n, uv, c, w, layer = m.packed(); f = np.clip((p[..., 1:2] - .05) / .16, 0, 1); m.p, m.n, m.uv, m.c, m.w, m.layer = [p], [n], [uv], [c * (.78 + .22 * f)], [w], [layer]; return m


PIECES = {**{f'soil_{i}': (lambda i=i: soil(i)) for i in range(3)}, **{f'soil_heap_{i}': (lambda i=i: heap(i)) for i in range(3)}, **{f'crop_{k}_{s}': (lambda k=k, s=s: grown(k, s)) for k in CROPS for s in range(4)}}
if __name__ == '__main__':
    for name in sys.argv[1:] or PIECES: write(name, PIECES[name]())
