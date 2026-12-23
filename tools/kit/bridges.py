"""python -B tools/kit/bridges.py [name ...]: the ways over the clouds. bridge_0: the rope bridge, 4.325 m along +z from its near end at the origin;
bridge_1: what is left of the broken one; bank_0: the head of the bridge on the far side, its lip at z = 0; lighthouse_0 with its panes and its lamp:
the front looks to -z, 4.2 m high, the lamp at 3.09 and the gallery at 2.73 (LighthouseView.cs)."""
from functools import lru_cache
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import cell
from camp import normals, sheet
from harbour import hoop, lathe, limb, loft, pane, patchy
from houses import SHADE, STARRY, TAN, arched, belt, bracket_lamp, climber, drift, flowerbox, frame, relief, round_to, sash
from islets import RIM, SAND, way
from kit import Mesh, bake, box, card, lin, shell, solid, tone, turn, unit, write
from stones import blades, brush, cushion, cut, height, paint
from timber import UP, moss_pad, wood
from town import BRASS, CLAY, CREAM, arc, ball, boards, lantern, lashing, paintwork, plank, plate, pole, rope, star, stone, swatch

SPAN, HALF = 4.325, .60
sag = lambda t: -.022 - .24 * np.sin(np.clip(t, 0, 1) * np.pi)


def bridge(broken=False, seed=901):
    rng = np.random.default_rng(seed + broken); m = Mesh(); n = 19; last = 7 if broken else n; step = SPAN / n
    for i in range(last):
        t = (i + .5) / n; slope = np.degrees(np.arctan2(sag(t + .02) - sag(t - .02), .04 * SPAN)); at = np.array([rng.uniform(-.02, .02), sag(t) - .034, t * SPAN]); R = turn((1, 0, 0), -slope + rng.uniform(-2, 2)) @ turn((0, 1, 0), rng.uniform(-2.2, 2.2)); w = 1.16 + rng.uniform(-.05, .05)
        if broken and i == last - 2: w *= .74; at = at + [-.14, -.02, 0]; R = turn((0, 0, 1), 9) @ R
        if broken and i == last - 1: at = at + [.05, -.17, -.10]; R = turn((1, 0, 0), 48) @ turn((0, 0, 1), -14)
        plank(m, rng, (w, .052, step - .030), at, R, int(rng.integers(0, 4)), .013, tuple(np.array([1.08, 1.04, .98]) * rng.uniform(.93, 1.05)), .006)
        if i < last - 1:
            for s in (-1, 1): lashing(m, rng, at + R @ np.array([s * (HALF - .10), .026, 0]), R @ np.array([1., 0, 0]), .030, 2, .013)
    far = 1 if not broken else (last - 1.2) / n; T = np.linspace(0, far, 13 if not broken else 7)
    for s in (-1, 1):
        rope(m, [(s * (HALF - .10), sag(t) - .045, t * SPAN) for t in T], .024, 6)                                                       # the ropes that carry
        hand = lambda t: np.array([s * (HALF + .035), .76 - .30 * np.sin(np.clip(t, 0, 1) * np.pi) * .82, t * SPAN]); path = [hand(t) for t in T]
        if broken: e = path[-1]; path += [e + [s * .03, -.17, .10], e + [s * .05, -.42, .12], e + [s * .02, -.62, .09]]
        rope(m, path, .023, 6); low = lambda t: np.array([s * (HALF + .015), (sag(t) + hand(t)[1]) / 2, t * SPAN]); rope(m, [low(t) for t in T], .014, 5)
        for k in range(1, 12):                                                                                                            # hangers, knotted above and below
            t = k / 12
            if t > far - .02: break
            a, b = hand(t), np.array([s * (HALF - .06), sag(t) - .03, t * SPAN]); rope(m, [a, (a + b) / 2 + [s * .012, 0, 0], b], .011, 5); ball(m, a, (.032, .030, .036), tone((164, 145, 112), 214, 188, 138), 'rope', rings=3, sides=6)
        if broken: e = path[-1]; [rope(m, [e + [0, .03, 0], e + [np.sin(a) * .035, -.06, np.cos(a) * .035]], .007, 4) for a in (0, 2.1, 4.2)]
        for z in (0, SPAN) if not broken else (0,):
            f = -1 if z == 0 else 1; y = np.array([-.34, -.05, .30, .62, .90]); pole(m, rng, np.stack((s * (HALF + .055 + .018 * (y / .9)), y, z + f * (.07 + .05 * y)), 1), [.092, .086, .077, .073, .070], 9, '5', (1.10, 1.04, .98), low=.3); top = np.array([s * (HALF + .073), .915, z + f * .115]); ball(m, top, (.086, .040, .086), tone(CLAY, 236, 202, 152), rings=3, sides=9)
            lashing(m, rng, (s * (HALF + .068), .755, z + f * .105), (0, 1, 0), .078, 4, .021); lashing(m, rng, (s * (HALF + .058), .02, z + f * .07), (0, 1, 0), .088, 3, .021)
            [stone(m, rng, (s * (HALF + .07) + np.cos(a) * .13, -.03, z + f * .09 + np.sin(a) * .13), (.12, .08, .10), 70 * a) for a in (.3, 2.2, 4.4)]
    if broken:                                                                                                                            # and on the far side two posts with four planks
        for i in range(4): plank(m, rng, (1.14, .052, step - .030), (rng.uniform(-.03, .03), -.05 - .022 * i ** 1.5, SPAN - (i + .4) * step), turn((1, 0, 0), 3 + 6 * i) @ turn((0, 1, 0), rng.uniform(-3, 3)), int(rng.integers(0, 4)), .013, (1.06, 1.02, .96), .006)
        for s in (-1, 1):
            z = SPAN; y = np.array([-.34, -.05, .30, .62, .90]); pole(m, rng, np.stack((s * (HALF + .055 + .03 * (y / .9)), y, z + .07 + .05 * y), 1), [.092, .086, .077, .073, .070], 9, '5', (1.10, 1.04, .98), low=.3); ball(m, (s * (HALF + .085), .915, z + .115), (.086, .040, .086), tone(CLAY, 236, 202, 152), rings=3, sides=9); lashing(m, rng, (s * (HALF + .078), .755, z + .105), (0, 1, 0), .078, 4, .021); rope(m, [(s * (HALF + .07), .73, z + .03), (s * (HALF + .06), .52, z - .10), (s * (HALF + .03), .22, z - .13), (s * (HALF + .05), .02, z - .11)], .023, 6)
    # small pennants on the hand ropes, as on the notice board of the town
    for s, ks in ((-1, (2, 5, 8) if not broken else (1,)), (1, (3, 7, 10) if not broken else (2,))):
        for k in ks: t = k / 12 + .04; rgb = ((222, 122, 126), (242, 190, 100), (126, 162, 196))[k % 3]; p = np.array([s * (HALF + .035), .745 - .246 * np.sin(t * np.pi), t * SPAN]); plate(m, np.array([[-.085, 0], [.085, 0], [.012, -.20], [-.012, -.20]]), .010, .003, paintwork(CLAY, rgb, 1.15), swatch('clay', rng), turn((0, 1, 0), 90) @ turn((0, 0, 1), rng.uniform(-4, 4)), p)
    return bake(m, .26, 34, shade=lin(156, 136, 140), ground=False)


def bank(seed=931):
    """The head of the bridge on the other side: a small island, 8.6 m wide, whose lip lies at z = 0. Meadow at y = 0."""
    rng = np.random.default_rng(seed); m = Mesh(); mid = np.array([0, 0, 3.05]); wide = np.array([4.25, 1, 3.05]); q = Mesh()
    for j, (n, r, y0, y1) in enumerate(((17, .95, -.13, -.95), (13, .82, -.78, -1.95), (9, .58, -1.75, -3.15), (5, .32, -2.90, -4.45))):
        for i in range(n): a = j * .4 + (i + rng.uniform(-.12, .12)) * 2 * np.pi / n; boulder(q, rng, a, np.pi / n * rng.uniform(1.05, 1.20), r * rng.uniform(.95, 1.05), y0 + rng.uniform(-.06, .02) * (j > 0), y1 * rng.uniform(.90, 1.08), SAND[int(rng.integers(4))] * np.array([.93, .96, 1.18]) * (1 - .05 * j), wide)
    core = np.concatenate([way(t)[None] * .84 * wide + UP * -.08 for t in np.linspace(0, 6.28, 13)[:-1]] + [way(t)[None] * .40 * wide + UP * -2.6 for t in np.linspace(0, 6.28, 8)[:-1]] + [np.array([[.1, -4.3, 0]])]); solid(q, shell(core, .02, 14.), lambda p, n, k: SAND[2] * .58, brush(rng, metres=1.4)); m.join(q, None, mid); return m, mid, wide


def boulder(m, rng, a, half, r, y0, y1, tint, wide):
    """One block of the island's belly, cut at its real size (a stretched one had stretched paint and looked like boards)."""
    q = []
    for s in (-1, -.15, .75):
        b = a + half * s + rng.uniform(-.08, .08) * half; k = rng.uniform(.93, 1.07)
        for t, f in ((0, .95), (rng.uniform(.32, .55), 1.05), (1, .76)): q.append(way(b) * r * k * f * rng.uniform(.97, 1.03) * wide + UP * (y0 + (y1 - y0) * t * rng.uniform(.94, 1.03)))
    for s in (-1, 1): q += [way(a + half * s * .8) * r * .42 * wide + UP * (y0 - .01), way(a + half * s * .6) * r * .34 * wide + UP * (y1 * .96 + y0 * .04)]
    q = np.array(q); mid = q.mean(0); g = rng.uniform(.90, 1.08)
    def colour(p, n, kind):
        up, down = np.clip(n[1], 0, 1), np.clip(-n[1], 0, 1); h = np.clip((p[:, 1:2] + mid[1] - y1) / (y0 - y1), 0, 1)
        return tint * g * (.80 + .22 * h) * (1 + .20 * up - .20 * down) if kind == 'face' else (tint * .80 + RIM * .20) * g * (1.04 + .14 * up - .12 * down)
    solid(m, shell(q - mid, .030, 14., rng), colour, brush(rng, 'clay', 1.7), at=mid)


def bank_piece(seed=931):
    m, mid, wide = bank(seed); rng = np.random.default_rng(seed + 1); pass
    # the meadow: a soft dome with a hanging lip
    t = np.linspace(0, 2 * np.pi, 61); wob = 1 + .035 * np.sin(3 * t + 1) + .026 * np.sin(5 * t); k = np.array([.02, .25, .5, .72, .88, .97, 1.015, 1.02, .995]); y = np.array([.055, .055, .05, .035, .01, -.035, -.10, -.17, -.24]); P = np.stack([np.stack((np.cos(t) * f * wob * wide[0], np.full(61, h) - (.07 * np.abs(np.sin(9 * t)) + .05 * np.abs(np.sin(14 * t + 1))) * (i == 8), np.sin(t) * f * wob * wide[2]), 1) + mid for i, (f, h) in enumerate(zip(k, y))]); out = np.stack([np.stack((np.cos(t) * max(0, f - .8) * 5, 0 * t + max(.05, 1 - max(0, f - .85) * 6.4), np.sin(t) * max(0, f - .8) * 5), 1) for f in k]); N = normals(P, out); N[:, 0] = N[:, -1] = unit(N[:, 0] + N[:, -1])
    d = drift(rng, P, 1.1); d[:, -1] = d[:, 0]; c = tone((128, 153, 74), 138, 172, 84) * (1 + .07 * d)[..., None] * np.array([1, 1, 1, 1.02, 1.05, 1.08, .96, .84, .70])[:, None, None]; top = Mesh(); sheet(top, P, N, patchy(rng, P, 'moss', 1.5), np.minimum(2, c))   # the game lays the big island's own lawn on it (HouseKit.Lawn)
    # stones at the landing and along the edge, steps of flat stone, tufts and flowers
    for x, z, s in ((-2.55, 1.35, .62), (-2.95, 1.75, .40), (2.70, 1.75, .70), (3.10, 2.35, .42), (1.15, 5.1, .50), (-1.7, 5.0, .36)): r = np.random.default_rng(int(abs(x * 100) + z * 10)); b = cut(r, (s, s * .92), s * 1.05, 8, 3); solid(m, shell(b, .022, 14., r), paint(r, s * 1.05), brush(r), at=np.array([x, -.03, z]))
    for i, (x, z) in enumerate(((.05, .42), (-.10, 1.0), (.12, 1.58), (-.02, 2.2))): stone(m, rng, (x, .035, z), (.40 - .03 * i, .055, .26), 25 * i)
    all_ = Mesh(); all_.join(m); all_.join(top); bake(m, .60, 26, shade=lin(150, 116, 118), low=.24, ground=False, only=all_.packed()[0]); spots = []
    for i in range(46):
        a = i * 2.39996; d = .93 * np.sqrt((i + .5) / 46); x, z = np.cos(a) * d * wide[0], np.sin(a) * d * wide[2] + mid[2]
        if abs(x) < .62 and z < 2.8: continue
        spots.append((x, .07 - .04 * d ** 4, z, a))
    blades(m, rng, spots[::3], .30, deep=.85); blades(m, rng, spots[1::3], .22, deep=.85, which=((1, 3), (3, 3))); blades(m, rng, spots[2::3], .18, which=((1, 0), (1, 1), (3, 0)), lean=.7); return m, top


def turned(m, rng, prof, paint_, cols=40, name='clay', metres=1.):
    """A body turned on the wheel, drawn as a grid: prof (radius, height); paint_(height, angle) gives its colour."""
    prof = np.asarray(prof, float); t = np.linspace(0, 2 * np.pi, cols + 1); P = np.stack([np.stack((np.sin(t) * r, np.full(cols + 1, y), -np.cos(t) * r), 1) for r, y in prof]); out = P - [0, 0, 0]; out[..., 1] = 0; out = unit(out + 1e-9); s = drift(rng, P, .8); s[:, -1] = s[:, 0]; P = P + out * (.007 * s)[..., None]; N = normals(P, out); N[:, 0] = N[:, -1] = unit(N[:, 0] + N[:, -1]); Y = np.broadcast_to(prof[:, 1:2], s.shape); A = np.broadcast_to(t, s.shape); return sheet(m, P, N, patchy(rng, P, name, metres), np.minimum(2, paint_(Y, A) * (1 + .045 * s)[..., None]))


@lru_cache
def lighthouse(seed=961):
    rng = np.random.default_rng(seed); m = Mesh(); g = Mesh(); glass = Mesh(); lamp = Mesh(); R = lambda y: .80 - .23 * np.clip((y - .1) / 2.45, 0, 1) ** .85; white, coral, blue = (np.minimum(2, tone(CLAY, *c)) for c in ((244, 232, 214), (226, 122, 112), (86, 126, 184)))
    # the wall: cream with two broad coral bands whose edges run like a brush
    def coat(Y, A): w = .020 * np.sin(5 * A) + .012 * np.sin(11 * A + 2); k = np.zeros(Y.shape); [np.maximum(k, np.clip((h / 2 - np.abs(Y + w - c)) / .030 + .5, 0, 1), out=k) for c, h in ((.98, .36), (1.92, .34))]; foot = np.clip(1 - (Y - .2) / .5, 0, 1)[..., None] ** 1.5; return (white * (1 - k[..., None]) + coral * k[..., None]) * (1 - foot * np.array([.20, .22, .22]))
    ys = np.linspace(.10, 2.56, 46); turned(m, rng, [(R(y), y) for y in ys], coat, 48)
    n = 15
    for j, (y0, y1, r) in enumerate(((-.05, .21, .93), (.20, .38, .855))):
        for i in range(n):
            a = 360 / n * (i + .5 * j)
            if min(a, 360 - a) < 21: continue
            w = 2 * np.pi * r / n - .012; q = Mesh(); solid(q, shell(box((w, y1 - y0 + rng.uniform(-.012, .012), .20), (0, 0, 0), (.97, .86), 0, rng, .008), .026, 24.), paintwork(CLAY, ((206, 192, 180), (194, 180, 172), (216, 204, 190))[int(rng.integers(3))], 1.16), swatch('clay', rng, .6)); m.join(q, round_to(a), round_to(a) @ np.array([0, y0, -r + .08]))
    # the gallery: brackets, a round floor of boards, a rail of posts and ropes
    belt(m, rng, R(2.50) - .01, 2.50, .09, .05, CREAM)
    for i in range(12): a = 30 * i + 15; q = Mesh(); plate(q, np.array([[0, 0], [.33, 0], [.33, -.05], [.07, -.26], [0, -.26]]), .066, .012, wood(rng, (1.10, 1.03, .95)), boards(rng, 3, 1), turn((0, 1, 0), 90)); m.join(q, round_to(a), round_to(a) @ np.array([0, 2.665, -R(2.5) + .01]))
    G, top = .945, 2.73; belt(m, rng, G - .02, top - .035, .075, .035, (226, 178, 118), 48)
    for i in range(24): a = 15 * i; b0, b1 = np.radians(7.1), .40; o = np.array([[-np.sin(b0) * b1, -b1], [np.sin(b0) * b1, -b1], [np.sin(b0) * G, -G], [-np.sin(b0) * G, -G]]); q = Mesh(); plate(q, o, .040, .007, wood(rng, tuple(np.array([1.12, 1.06, 1.0]) * rng.uniform(.93, 1.05))), boards(rng, int(rng.integers(0, 3)), 1), turn((1, 0, 0), -90)); m.join(q, turn((0, 1, 0), -a) @ np.diag([1, 1, 1.]), (0, top - .020, 0))
    turned(m, rng, [(.56, 2.56), (.70, 2.62), (.92, 2.672)], lambda Y, A: np.broadcast_to(np.minimum(2, tone(CLAY, 176, 130, 92)), Y.shape + (3,)), 32)
    for i in range(12): a = np.radians(30 * i + 15); d = np.array([np.sin(a), 0, -np.cos(a)]) * (G - .035); limb(m, rng, [d + UP * top, d + UP * (top + .285)], [.024, .020], (238, 224, 204), 6); ball(m, d + UP * (top + .30), .031, tone(CLAY, *BRASS), rings=3, sides=7)
    hoop(m, rng, (0, top + .262, 0), UP, G - .035, .017, (222, 178, 122), 48, 5); hoop(m, rng, (0, top + .135, 0), UP, G - .035, .011, (222, 178, 122), 48, 4)
    # the lamp room: a low wall, eight posts, panes, the light in its cage
    c0, c1, r = top - .01, 3.375, .405; turned(m, rng, [(r + .045, c0), (r + .045, c0 + .10), (r + .020, c0 + .13), (r - .03, c0 + .135)], lambda Y, A: np.broadcast_to(coral, Y.shape + (3,)), 32)
    for i in range(8): a = np.radians(45 * i + 22.5); d = np.array([np.sin(a), 0, -np.cos(a)]) * r; limb(m, rng, [d + UP * (c0 + .11), d + UP * (c1 + .03)], .024, (240, 226, 206), 6); d2 = np.array([np.sin(a + np.pi / 4), 0, -np.cos(a + np.pi / 4)]) * r; o = unit(d + d2); u = unit(d2 - d); w = np.linalg.norm(d2 - d) / 2 - .015; C = (d + d2) / 2 - o * .004; q = [C - u * w + UP * (c0 + .13), C + u * w + UP * (c0 + .13), C + u * w + UP * c1, C - u * w + UP * c1]
    lathe(lamp, rng, [[(-.20, .10), (-.15, .165), (-.05, .20), (.06, .195), (.16, .14), (.20, .07)]], (255, 236, 176), 16, turn((0, 0, 1), 90), (0, 3.09, 0)); hoop(m, rng, (0, 2.955, 0), UP, .185, .014, BRASS, 18, 4); lathe(m, rng, [[(0, .20), (.05, .18), (.08, .10)]], BRASS, 14, turn((0, 0, 1), 90), (0, c0 + .06, 0))
    # the roof: a blue bell with cream seams, a brass ball and a star
    e = [(.62, 3.355), (.635, 3.385), (.55, 3.455), (.44, 3.56), (.33, 3.69), (.21, 3.83), (.11, 3.945), (.045, 4.00)]; turned(m, rng, e, lambda Y, A: blue * (1.18 - .42 * np.clip((Y - 3.36) / .6, 0, 1))[..., None], 40, metres=.6); turned(m, rng, [(.38, 3.40), (.62, 3.352)][::-1], lambda Y, A: np.broadcast_to(np.minimum(2, tone(CLAY, 150, 122, 116)), Y.shape + (3,)), 32); belt(m, rng, .600, 3.372, .045, .040, CREAM, 40)
    for i in range(8): a = np.radians(45 * i + 22.5); limb(m, rng, [np.array([np.sin(a) * (r_ + .006), y, -np.cos(a) * (r_ + .006)]) for r_, y in e[1:]], np.linspace(.020, .012, 7), CREAM, 5)
    ball(m, (0, 4.03, 0), .055, tone(CLAY, *BRASS), rings=4, sides=9); q = Mesh(); plate(q, star(.105, .52), .034, .009, paintwork(CLAY, STARRY, 1.2), swatch('clay', rng)); m.join(q, None, (0, 4.16, 0))
    # the door with its steps; small windows that climb round the tower; a lantern
    z = -.80; frame(m, rng, .50, .16, .84, .085, .22, CREAM, None, (0, 0, z - .01), n=11); d = arched(.49, .165, .838, 12); plate(m, d, .040, .008, paintwork(CLAY, (92, 148, 148), 1.2), swatch('clay', rng, .7), None, (0, 0, z - .035), back=False); relief(m, rng, star(.075, .5) + [0, .60], STARRY, (0, 0, z - .056), .016); ball(m, (.15, .42, z - .075), .026, tone(CLAY, *BRASS), rings=3, sides=8)
    for y in (.27, .72)[:1]: relief(m, rng, np.array([[-.18, .24], [.18, .24], [.18, .29], [-.18, .29]]), (74, 122, 126), (0, 0, z - .056), .012)
    for r_, y, h_, off in ((.52, 0, .085, -.10), (.38, .085, .085, -.04)): lathe(m, rng, [[(0, r_), (h_ - .016, r_ - .003), (h_, r_ - .02)], [(h_, r_ - .02), (h_ + .001, .02)]], (208, 194, 184), 22, turn((0, 0, 1), 90), (0, y, -.84 + off))
    for a, y in ((34, 1.18), (-30, 1.60), (150, 1.30), (-150, .80), (8, 2.08)):
        M = round_to(a); sash(m, glass, rng, .23, y, y + .33, M, M @ np.array([0, 0, -R(y + .16) + .004]), trim=CREAM, bars=(0, 1))
    q = Mesh(); M = round_to(-40); bracket_lamp(q, rng, np.array([0, .98, -1.02]), -.735, ((86, 126, 184), (120, 156, 206))); m.join(q, M)
    for a0, y_, b_ in ((78, 1.55, 8), (108, .95, -7), (-104, 1.25, 7)): climber(m, g, rng, [(np.sin(np.radians(a0 + b_ * np.sin(y * 2.4))) * (R(y) + .02), y, -np.cos(np.radians(a0 + b_ * np.sin(y * 2.4))) * (R(y) + .02)) for y in np.linspace(.25, y_, 6)], (np.sin(np.radians(a0)), 0, -np.cos(np.radians(a0))), .18)
    for a in (25, 62, 130, 205, 262, 318): R_ = turn((0, 1, 0), -a); moss_pad(m, rng, R_ @ np.array([0, .03, -1.02]), UP, .10)
    casters = m.packed()[0]; bake(m, .34, 36, shade=SHADE, foot=.12); bake(g, .22, 22, shade=lin(126, 142, 160), ground=False, only=casters); m.join(g); return m, glass, lamp


def post_lamp(seed=977):
    """A stick lashed to a post of the bridge (the post stands at the origin), with a lantern on its arm towards +x. The glass hangs at (.23, 1.07, 0)."""
    rng = np.random.default_rng(seed); m = Mesh(); y = np.array([.42, .75, 1.10, 1.44]); pole(m, rng, np.stack((.055 + .012 * np.sin(y * 4), y, 0 * y), 1), [.034, .033, .031, .028], 8, '5', (1.14, 1.07, 1.0))
    pole(m, rng, [(-.05, 1.33, 0), (.10, 1.375, 0), (.29, 1.385, 0)], [.027, .026, .022], 7, '5', (1.14, 1.07, 1.0)); lashing(m, rng, (.055, 1.35, 0), (0, 1, 0), .040, 3, .014)
    for h in (.55, .78): lashing(m, rng, (.02, h, 0), (0, 1, 0), .092, 3, .015)
    rope(m, [(.23, 1.07 + .26, 0), (.23, 1.385, 0)], .009, 5); lantern(m, rng, np.array([.23, 1.07, 0]), .9); return bake(m, .22, 30, shade=lin(156, 136, 140), ground=False)


PIECES = dict(post_lamp=lambda: post_lamp(), bridge_0=lambda: bridge(), bridge_1=lambda: bridge(True), bank_0=lambda: bank_piece()[0], bank_top=lambda: bank_piece()[1], lighthouse_0=lambda: lighthouse()[0], lighthouse_glass=lambda: lighthouse()[1], lighthouse_lamp=lambda: lighthouse()[2])

if __name__ == '__main__':
    import os
    folder = Path(os.environ['KIT_OUT']) if 'KIT_OUT' in os.environ else None
    for name in sys.argv[1:] or PIECES: write(name, PIECES[name](), *([folder] if folder else []))
