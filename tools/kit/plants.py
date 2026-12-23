"""python -B tools/kit/plants.py [name ...]: what grows. The bramble that blocks a path (thorn_0, thorn_1; one metre and a bit across, .95 m
high): thick canes arch out of a dark tangle and dip back to the ground, set with hooked thorns; leaf sprays, berries, a few blossoms.
Berry bushes (berry_*) and flowering garden bushes (bush_*), a metre high; tall grass (sward_*), a whole patch of it to mow (glade_*); small flower
clumps (tuft_*)."""
from pathlib import Path
import sys

import numpy as np
from scipy.interpolate import CubicSpline

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import aspect, cell
from kit import Mesh, bake, card, lin, skin, tone, tube, unit, write

UP = np.array([0, 1., 0])
BARK = (168, 128, 98)                                               # mean colour of the painted bark strip


def curve(points, n):
    p = np.array(points, float); s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]; return CubicSpline(s / s[-1], p)(np.linspace(0, 1, n))


def cane(mesh, rng, path, r0, r1, sides=5, low=tone(BARK, 78, 62, 58), high=tone(BARK, 158, 112, 88)):
    """A tapered stem with the bark strip along it: umber in the tangle, warm and lit where it arches, paler along the back."""
    n = len(path); r = np.linspace(r0, r1, n) * (1 + .10 * np.sin(np.linspace(0, 7, n) + rng.uniform(0, 6))); pos, nrm, run = tube(path, r, sides, .12)
    u0, v0, u1, v1 = cell('bark'); s = np.linspace(0, 1, sides + 1); uv = np.stack((np.broadcast_to(run[:, None] / 1.3 + rng.uniform(0, 1), (n, sides + 1)), np.broadcast_to(v0 + (v1 - v0) * (.06 + .88 * np.abs(2 * s - 1)), (n, sides + 1))), -1)
    h = np.clip(path[:, 1:2, None] / .8, 0, 1); back = np.clip(nrm[..., 1:2], 0, 1); c = low * (1 - h) + high * h; c = np.broadcast_to(c, (n, sides + 1, 3)) * (.80 + .30 * h) * (.80 + .50 * back)
    skin(mesh, pos, nrm, uv, c, close=(None, r1 * .6)); return pos, nrm, run


def thorn(mesh, rng, root, out, along, size):
    """A hooked thorn: broad oval foot, bent back along the stem, pale at the tip."""
    out, along = unit(out), unit(along); t = np.array([0, .45, 1.])[:, None]; path = root + out * (size * t) - along * (size * .55 * t ** 2); r = np.array([.30, .17, .035]) * size; pos, nrm, _ = tube(path, r, 4)
    side = np.linspace(0, 1, 5); u0, v0, u1, v1 = cell('clay'); uv = np.stack((np.broadcast_to(u0 + (u1 - u0) * side, (3, 5)), np.broadcast_to(v0 + (v1 - v0) * t, (3, 5))), -1)
    c = (lin(176, 84, 104) * (1 - t) + lin(255, 232, 200) * t)[:, None] * np.array([.95, 1.15, 1.45])[:, None, None]; skin(mesh, pos, nrm, uv, np.broadcast_to(c, (3, 5, 3)), close=(None, None))


def leaf(mesh, rng, at, out, size, which=None, tint=1., droop=.4, lift=.45):
    """A spray from the bramble sheet, facing outwards and up."""
    i, j, *own = which or [(0, 0), (1, 0), (3, 0), (0, 0), (1, 0), (2, 0), (0, 1)][rng.integers(7)]; own = own[0] if own else 'bramble'; a = aspect(own, i, j); out = unit(np.asarray(out, float) * [1, .2, 1]); g = rng.uniform(.86, 1.16) * tint; spin = rng.uniform(-.5, .5); side = np.cross(UP, out)
    card(mesh, cell(own, i, j), (size * a, size), at, unit(out + UP * .55), unit(UP * lift + out * .8 + side * spin), lin(255, 255, 232) * g * 1.18, (.15, 1.), droop, 2, normal=unit(out * .5 + UP), flip=rng.random() < .5, foot=lin(176, 196, 170) * g)


def mound(mesh, rng, radius, high, spokes=20):
    """The mossy hump the canes grow out of, flat at the rim so that it runs into the lawn."""
    a = np.linspace(0, 2 * np.pi, spokes + 1); lobe = 1 + .10 * np.sin(3 * a + rng.uniform(0, 6)) + .07 * np.sin(5 * a + rng.uniform(0, 6)); lobe[-1] = lobe[0]; f = np.array([0, .32, .60, .82, 1.0]); y = high * np.array([1, .90, .62, .28, -.12]); u0, v0, u1, v1 = cell('moss')
    P = np.stack([np.stack((np.cos(a) * lobe * radius * k, np.full(spokes + 1, h), np.sin(a) * lobe * radius * k), 1) for k, h in zip(f, y)]); N = unit(P * [1, 0, 1] / radius * (high * 2.6 / radius) + [0, 1., 0])
    T = np.stack((u0 + (u1 - u0) * (.5 + P[..., 0] / radius * .42), v0 + (v1 - v0) * (.5 + P[..., 2] / radius * .42)), -1); C = np.array([.62, .66, .78, .88, .80])[:, None, None] * lin(236, 246, 214)
    skin(mesh, P, N, T, np.broadcast_to(C, P.shape), close=(None, None))


def bramble(seed):
    """A tangle: three hoops with both feet in the ground, five canes that rise, lean out and curl back, three low loops; leaves all over."""
    rng = np.random.default_rng(seed); wood = Mesh(); green = Mesh(); a0 = rng.uniform(0, 6.28); stems = []; way = lambda a: np.array([np.cos(a), 0, np.sin(a)])
    for i, (top, thick) in enumerate(((.74, .050), (.60, .044), (.50, .040))):
        a = a0 + i * 2.2 + rng.uniform(-.2, .2); b = a + rng.uniform(2.3, 2.9); r, q = rng.uniform(.44, .54), rng.uniform(.46, .56); c = way(rng.uniform(0, 6.28)) * rng.uniform(.08, .18)
        path = curve([way(a) * r - UP * .06, way(a + .12) * r * .92 + UP * top * .56, c + UP * top, way(b - .16) * q * .90 + UP * top * .60, way(b) * q - UP * .06], 17); stems.append((path, *cane(wood, rng, path, thick, thick * .70)))
    for i in range(5):
        a = a0 + .6 + i * 1.257 + rng.uniform(-.22, .22); d, s = way(a), np.cross(UP, way(a)) * rng.choice([-1, 1]); h = (.92, .78, .86, .70, .80)[i]; w = rng.uniform(.50, .62); k = rng.uniform(.10, .15)
        path = curve([-d * .12 + s * .10 - UP * .06, -d * .10 + s * .05 + UP * h * .50, d * w * .30 + UP * h * .93, d * w * .72 - s * .05 + UP * h * .95, d * w - s * .09 + UP * (h - .17), d * (w - .03) - s * .11 + UP * (h - .17 - k), d * (w - k) - s * .10 + UP * (h - .20 - k), d * (w - k - .04) - s * .08 + UP * (h - .13 - k)], 22)
        stems.append((path, *cane(wood, rng, path, .050, .011)))
    for i in range(3):
        a = a0 + 1 + i * 2.1; d = way(a); s = np.cross(UP, d); path = curve([d * .50 - s * .32 - UP * .05, d * .52 - s * .14 + UP * .22, d * .42 + s * .12 + UP * .30, d * .48 + s * .36 + UP * .12, d * .44 + s * .44 - UP * .05], 12); stems.append((path, *cane(wood, rng, path, .040, .024, 6)))
    canes = wood.packed()[0]                                        # these cast the baked shadow; the thorns are too small to matter
    for path, pos, nrm, run in stems:
        t = unit(np.gradient(path, axis=0)); n = len(path); k = rng.uniform(.05, .12); turn = rng.uniform(0, 6)
        while k < run[-1] - .05:
            i = min(n - 2, np.searchsorted(run, k)); p = path[i]; turn += 2.4 + rng.uniform(-.5, .5); u = unit(np.cross(t[i], UP + .01)); o = np.cos(turn) * u + np.sin(turn) * np.cross(u, t[i]); r = np.linalg.norm(pos[i, 0] - p)
            if p[1] > .08: thorn(wood, rng, p + o * r * .72, o, t[i], np.clip(r * 2.4, .048, .112) * rng.uniform(.85, 1.15))
            k += rng.uniform(.085, .13)
        for i in range(1, n - 1):
            if path[i][1] < .10: continue
            o = unit(path[i] * [1, 0, 1] + rng.normal(0, .40, 3) * [1, .2, 1]); leaf(green, rng, path[i] + o * .02 + UP * .01, o, rng.uniform(.23, .33), tint=.92 + .42 * path[i][1])
    for ring, count, size in ((.60, 22, .25), (.42, 16, .33)):      # a skirt of leaves hides where the canes go in
        for i in range(count): a = a0 + i * 2 * np.pi / count + rng.uniform(-.15, .15); o = way(a); leaf(green, rng, o * ring * rng.uniform(.88, 1.06) + UP * rng.uniform(-.01, .05), o, size * rng.uniform(.88, 1.15), tint=.94 if ring > .5 else .84, lift=.9)
    for i in range(16):                                             # and a dark filling inside
        o = way(rng.uniform(0, 6.28)); leaf(green, rng, o * rng.uniform(.05, .34) + UP * rng.uniform(.08, .46), o, rng.uniform(.22, .32), tint=.46)
    for i in range(7):                                              # fruit hangs under the arches, blossoms sit on them
        path = stems[i % 8][0]; p = path[rng.integers(7, 12)]; o = unit(p * [1, 0, 1] + rng.normal(0, .3, 3) * [1, 0, 1]); a = aspect('bramble', 1, 1); s = rng.uniform(.18, .23)
        card(green, cell('bramble', 1, 1), (s * a, s), p + o * .06 - UP * .02, unit(o + UP * .15), UP, lin(255, 244, 240) * 1.25, (.3, .1), 0, 1, normal=unit(o + UP * .6), pivot=(.5, .95), flip=i % 2 == 0, foot=lin(230, 220, 226) * 1.1)
        if i < 6:
            q = path[rng.integers(5, 9)]; o = unit(q * [1, 0, 1] + UP * .7 + rng.normal(0, .3, 3)); card(green, cell('bramble', 2, 1), (.115, .115), q + o * .055, o, unit(np.cross(o, [1, 0, .3])), lin(255, 246, 246) * 1.45, (.2, .3), 0, 1, normal=o, pivot=(.5, .5))
    mound(wood, rng, .60, .13); bake(wood, .30, 40, low=.22, foot=.12, only=canes); bake(green, .28, 24, shade=lin(120, 140, 160), ground=False, only=canes, foot=.12, foot_tint=lin(168, 176, 176)); return wood.join(green)


def flower(mesh, rng, at, out, size, cellno, tint=1., sway=(.3, .9)):
    """A blossom from the flower sheet that looks `out`."""
    i, j = cellno; a = aspect('blooms', i, j); out = unit(np.asarray(out, float)); up = unit(UP - out * out[1] + [1e-3, 0, 0]); spin = rng.uniform(-.4, .4); up = unit(up + np.cross(out, up) * spin)
    card(mesh, cell('blooms', i, j), (size * a, size), at, out, up, lin(255, 250, 240) * 1.28 * tint, sway, 0, 1, normal=unit(out + UP * .8), pivot=(.5, .5), foot=lin(228, 226, 226) * 1.05 * tint)


LEAFY = (0.0054, 0.6223)                                          # a plain spot in the middle of a painted leaf


def stem(mesh, foot, top, wide=.010, tint=1., sway=.5):
    """What a flower stands on: a thin bent ribbon, crossed, coloured by one spot of the sheet so that nothing of it is cut away."""
    foot, top = np.asarray(foot, float), np.asarray(top, float); P = np.array([foot, foot * .35 + top * .65 + [0, .02, 0], top]); w = np.array([1, .8, .6]) * wide / 2; C = np.array([lin(150, 178, 140) * .7, lin(214, 236, 190) * .95, lin(236, 250, 206) * 1.1]) * tint; S = np.array([0, .5, 1]) * sway
    for side in (np.array([1., 0, 0]), np.array([0, 0, 1.])):
        for i in range(2):
            a, b, c, d = P[i] - side * w[i], P[i] + side * w[i], P[i + 1] - side * w[i + 1], P[i + 1] + side * w[i + 1]; j = i + 1
            mesh.add([[a, b, d], [a, d, c]], UP, [[LEAFY]], [[C[i], C[i], C[j]], [C[i], C[j], C[j]]], [[S[i], S[i], S[j]], [S[i], S[j], S[j]]], 1)


def dome(count, turn=0., low=.55):
    """Directions spread evenly over a dome, from the top down to `low` below its equator."""
    i = np.arange(count) + .5; y = 1 - (1 + low) * i / count; a = np.pi * (1 + 5 ** .5) * i + turn; r = np.sqrt(np.maximum(0, 1 - y * y)); return np.stack((np.cos(a) * r, y, np.sin(a) * r), 1)


def bush(seed, high=.95, radius=.50, leaves=((0, 0), (1, 0), (3, 0)), tint=(1, 1, 1), size=.27, fruit=0, blossom=(), count=0):
    """A round bush: short stems, a dark heart, leaf sprays in two coats that turn from deep green below to light above."""
    rng = np.random.default_rng(seed); wood, green = Mesh(), Mesh(); mid = np.array([0, high * .42, 0]); half = np.array([radius, high * .52, radius]); tint = np.array(tint, float)
    for i in range(5):
        a = i * 1.257 + rng.uniform(-.3, .3); d = np.array([np.cos(a), 0, np.sin(a)]); cane(wood, rng, curve([d * .05 - UP * .05, d * .10 + UP * high * .20, d * radius * .55 + UP * high * .52], 6), .024, .012, 6, tone(BARK, 104, 76, 66), tone(BARK, 158, 118, 88))
    lump = lambda d: 1 + .10 * np.sin(d @ np.array([4.1, 2.3, -3.2]) + seed) + .07 * np.sin(d @ np.array([-3.3, 5.1, 4.4]) + 2 * seed)
    for d in dome(30, seed):                                        # the dark heart
        o = unit(d + rng.normal(0, .2, 3)); leaf(green, rng, mid + d * half * .55, o, size * 1.25, leaves[0], .46 * tint, lift=.7)
    for coat, n, k, big in ((0, 44, .80, 1.10), (1, 62, 1.0, .94)):
        for d in dome(n, seed + 2.4 * coat):
            p = mid + d * half * k * lump(d) * (1 if d[1] > 0 else 1 - .10 * d[1] ** 2); h = np.clip(p[1] / high, 0, 1); o = unit(d + rng.normal(0, .13, 3)); g = (.60 + .50 * h) * (.84 + .16 * coat)
            leaf(green, rng, p - unit(o + UP * .5) * size * .42, o, size * big * rng.uniform(.86, 1.14), leaves[rng.integers(len(leaves))], g * tint, droop=.22, lift=1.0 + .9 * max(0, d[1]))
    spots = [d for d in dome(60, seed + 1.1) if -.30 < d[1] < .86]; rng.shuffle(spots)
    for d in spots[:fruit]:                                         # ripe clusters hang under the outer leaves
        a = aspect('bramble', 1, 1); s = rng.uniform(.17, .22); p = mid + d * half * .90 * lump(d); o = unit(d * [1, .2, 1]); card(green, cell('bramble', 1, 1), (s * a, s), p + o * .03, unit(o + UP * .15), UP, lin(255, 240, 240) * 1.36, (.3, .1), 0, 1, normal=unit(o + UP * .8), pivot=(.5, .95), flip=rng.random() < .5, foot=lin(236, 222, 230) * 1.18)
    for k, d in enumerate(spots[fruit:fruit + count]): flower(green, rng, mid + d * half * .90 * lump(d), unit(d + UP * .55), rng.uniform(.13, .19) * (1.25 if blossom[k % len(blossom)] == (1, 2) else 1), blossom[k % len(blossom)], rng.uniform(.92, 1.06))
    core = Mesh(); ball = np.array([mid + d * half * .62 for d in dome(40)]); from scipy.spatial import ConvexHull; core.add(ball[ConvexHull(ball).simplices], UP, (0, 0), (1, 1, 1)); core = core.packed()[0]
    bake(wood, .30, 24, only=core); return wood.join(bake(green, .30, 24, shade=lin(118, 142, 160), low=.22, foot=.16, foot_tint=lin(150, 164, 168), only=core))


def clump(seed, fans=6, high=.30, radius=.16, extras=(), blossom=(), count=0, tint=(1, 1, 1), size=.11):
    """Grass blades in fans, outer ones leaning out; ferns or rosettes at the foot, a few flower heads among the tips."""
    rng = np.random.default_rng(seed); g = Mesh(); tint = np.array(tint, float); a0 = rng.uniform(0, 6.28)
    for ring, n, k, lean in ((0, max(2, fans // 3), .25, .15), (1, fans, 1.0, .55)):
        for i in range(n):
            a = a0 + (i + .5 * ring) * 2 * np.pi / n + rng.uniform(-.2, .2); o = np.array([np.cos(a), 0, np.sin(a)]); h = high * rng.uniform(.80, 1.15) * (1.12 if ring == 0 else .92)
            card(g, cell('blooms', 1, 3), (h * aspect('blooms', 1, 3), h), o * radius * k - UP * .015, o, UP + o * lean, lin(250, 255, 226) * 1.18 * tint * rng.uniform(.9, 1.1), (.05, 1.), .28, 2, normal=unit(UP + o * .35), flip=rng.random() < .5, foot=lin(150, 178, 140) * .72 * tint)
    for i, c in enumerate(extras):
        a = a0 + .7 + i * 2 * np.pi / len(extras); o = np.array([np.cos(a), 0, np.sin(a)]); h = high * (.95 if c == (3, 3) else .62) * rng.uniform(.9, 1.1); card(g, cell('blooms', *c), (h * aspect('blooms', *c), h), o * radius * 1.15 - UP * .01, o, UP + o * (.7 if c == (3, 3) else 1.0), lin(250, 255, 228) * 1.12 * tint, (.05, .8), .3, 2, normal=unit(UP + o * .4), foot=lin(160, 186, 150) * .74 * tint)
    for i in range(count):
        a = a0 + 1.9 + i * 2.4; r = radius * rng.uniform(.35, 1.15); o = np.array([np.cos(a), 0, np.sin(a)]); p = o * r + UP * high * rng.uniform(.62, .92); kind = blossom[i % len(blossom)]; big = size * rng.uniform(.85, 1.2); spike = kind == (0, 2); stem(g, o * r * .4, p - UP * big * (.42 if spike else .02)); flower(g, rng, p, unit((o * .8 + UP * 1.0) if not spike else np.array([o[0] * .5, .12, -1.])), big, kind, rng.uniform(.94, 1.06), (.5, .9))
    f = np.clip(g.packed()[0][..., 1:2] / (high * .5), 0, 1); g.c = [np.concatenate(g.c) * (.80 + .20 * f)]; g.p, g.n, g.uv, g.w, g.layer = [[np.concatenate(x)] for x in (g.p, g.n, g.uv, g.w, g.layer)]; return g


def glade(seed, blossom):
    """A patch of tall grass: a wide clump, two of middling height leaning away from it, low ones trailing out unevenly. Seen from above it must not close into a ball."""
    rng = np.random.default_rng(seed); g = Mesh(); a0 = rng.uniform(0, 6.28); way = lambda a: np.array([np.cos(a), 0, .82 * np.sin(a)])
    parts = [(np.zeros(3), 1.0, clump(seed * 7, 8, .47, .25, ((3, 3), (0, 3)), blossom, 4))]
    for i, (turn, r, k) in enumerate(((0, .40, .86), (2.2, .36, .74))): parts.append((way(a0 + turn) * r, k, clump(seed * 7 + 1 + i, 7, .52, .19, ((3, 3),), blossom[i % 2:], 2)))
    for i, (turn, r, k) in enumerate(((-.7, .66, .62), (.75, .70, .50), (2.9, .62, .56), (4.4, .46, .66))): parts.append((way(a0 + turn) * r * rng.uniform(.92, 1.06), k, clump(seed * 7 + 4 + i, 5, .44, .17, ((0, 3),) if i % 2 else (), blossom, 1 + i % 2)))
    for at, k, part in parts:
        a = rng.uniform(0, 6.28); c, s = np.cos(a), np.sin(a); lean = at * .30; turn = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]]); tilt = np.array([[1, lean[0], 0], [0, 1, 0], [0, lean[2], 1]])
        g.join(part, tilt @ turn, at - UP * .012, k, tint=rng.uniform(.90, 1.08) * np.array([.74, .97, .84]))   # the lawn's own green: straw yellow stood out as old hay
    return g


FRESH, ROUND = (1.50, 1.34, 1.05), ((0, 3, 'blooms'), (0, 3, 'blooms'), (0, 3, 'blooms'), (2, 3, 'blooms'))
PIECES = {'thorn_0': lambda: bramble(11), 'thorn_1': lambda: bramble(27),
          **{f'berry_{i}': (lambda i=i: bush(140 + i, .92, .50, tint=FRESH, fruit=11, blossom=((3, 0),), count=0)) for i in range(3)},
          'bush_0': lambda: bush(151, .84, .52, ROUND, (1.02, 1.04, 1.0), .24, blossom=((1, 2),), count=13), 'bush_1': lambda: bush(152, .90, .50, ROUND, (.94, .98, .90), .23, blossom=((2, 1), (2, 1), (0, 0)), count=17),
          'bush_2': lambda: bush(153, .80, .54, ROUND, (1.08, 1.08, .86), .24, blossom=((1, 0), (2, 2)), count=15),
          'sward_0': lambda: clump(161, 9, .56, .20, ((3, 3), (3, 3)), ((2, 2), (0, 2)), 5), 'sward_1': lambda: clump(162, 9, .60, .20, ((3, 3),), ((0, 2), (1, 0)), 5), 'sward_2': lambda: clump(163, 10, .54, .22, ((0, 3), (3, 3)), ((2, 2),), 4),
          'glade_0': lambda: glade(181, ((2, 2), (1, 0))), 'glade_1': lambda: glade(182, ((0, 2), (3, 1))), 'glade_2': lambda: glade(183, ((1, 0), (2, 2))),
          'tuft_0': lambda: clump(171, 6, .28, .13, ((0, 3),), ((1, 0),), 4), 'tuft_1': lambda: clump(172, 5, .30, .12, ((3, 3),), ((3, 0), (1, 1)), 4), 'tuft_2': lambda: clump(173, 6, .27, .13, ((0, 3),), ((3, 1), (2, 2)), 4),
          'tuft_3': lambda: clump(174, 5, .34, .12, ((3, 3),), ((0, 2),), 4, size=.17), 'tuft_4': lambda: clump(175, 7, .30, .14), 'tuft_5': lambda: clump(176, 5, .26, .12, ((3, 3), (0, 3)))}
if __name__ == '__main__':
    for name in sys.argv[1:] or PIECES: write(name, PIECES[name]())
