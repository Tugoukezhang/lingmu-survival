"""python -B tools/kit/houses.py [name ...]: the houses. The cottage is the one of the title painting (Resources/UI/Title/title_island.png): cream plaster, a
bell-cast roof of terracotta scales, an arched plank door with a round window, a stone chimney, a lean-to with a small arched window.
Every house faces -z and stands on y = 0; the middle of its doorway is at x = 0. Walls and roofs are grids of points: the shade baked into the corners
would run over a whole wall if only its four corners carried it."""
from functools import lru_cache
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import aspect, cell
from camp import normals, sheet
from harbour import hoop, lathe, limb, loft, pane, patchy, smooth_ring
from kit import Mesh, bake, box, card, euler, lin, shell, skin, solid, tone, turn, unit, write
from timber import UP, bloom, moss_pad, tub, wood
from town import BRASS, CLAY, CREAM, apple, arc, awning, ball, boards, cabbages, cloud, crate, ears, heapup, lantern, lashing, paintwork, pegs, plank, plate, pumpkin, rope, sack, star, stone, swatch, tiles

PLASTER, HONEYWOOD, TAN = (240, 220, 188), (214, 158, 100), (196, 140, 88)
TERRA = ((206, 104, 76), (216, 118, 86), (196, 94, 72), (224, 130, 96), (204, 98, 78), (212, 110, 78))
ROOFBED = (120, 66, 56)
SHADE = lin(172, 142, 134)                                                          # what the baked shade of a house tends to: warm, or a plastered gable goes grey
F180, W90, E90 = turn((0, 1, 0), 180), turn((0, 1, 0), 90), turn((0, 1, 0), -90)      # a front looking to +z, to -x, to +x


# ---- walls -------------------------------------------------------------------------------------------------------------------------------------------
def drift(rng, P, metres=.7):
    """Soft blotches between -1 and 1 that run over every wall of the house alike."""
    k = 0
    for i in range(5): d = unit(rng.normal(size=3)); k = k + np.sin(P @ d * 2 * np.pi / (metres * rng.uniform(.6, 1.6)) + rng.uniform(0, 6)) / 5
    return k * 1.8


def plaster(m, rng, a, b, top, out, rgb=PLASTER, low=0., cols=18, rows=12, belly=.010):
    """A wall between two points of the ground plan. top: height as a function of the way along (0..1). Hand-smoothed: it swells a little, is darker at the
    foot, warmer under the eaves, and its colour wanders."""
    a, b = np.array([a[0], 0, a[1]], float), np.array([b[0], 0, b[1]], float); out = unit(np.array([out[0], 0, out[1]], float)); f = np.linspace(0, 1, cols + 1); high = np.array([top(x) for x in f]); v = np.linspace(0, 1, rows + 1)[:, None]
    y = low + (high[None] - low) * v; P = a + (b - a) * f[None, :, None] + UP * y[..., None]; edge = np.minimum(1, np.minimum(f, 1 - f) * np.linalg.norm(b - a) / .15)[None] * np.minimum(1, v * 6); P = P + out * (belly * drift(rng, P, .9) * edge)[..., None]
    N = normals(P, np.broadcast_to(out, P.shape)); k = drift(rng, P, .8)[..., None]; c = np.minimum(2, tone(CLAY, *rgb)) * (1 + .045 * k) * (1 + np.array([.02, 0, -.05]) * k); foot = np.clip(1 - (y - low) / .55, 0, 1)[..., None] ** 1.6
    c = c * (1 - foot * np.array([.16, .22, .30])); return sheet(m, P, N, patchy(rng, P, 'clay', 1.1), np.minimum(2, c))


def bricks(m, rng, at, way, out, rows=((-.10, .10), (-.19, 0, .19), (-.10, .10), (0,)), rgb=((214, 140, 104), (226, 160, 122), (202, 124, 94))):
    """A few bricks where the plaster has come off."""
    way, out = unit(np.array(way, float)), unit(np.array(out, float)); R = np.stack((way, UP, -out), 1); R = R if np.linalg.det(R) > 0 else R @ np.diag([-1., 1, 1])
    for j, row in enumerate(rows):
        for x in row: w, h = .172 + rng.uniform(-.012, .012), .074; plate(m, np.array([[-w / 2, -h / 2], [w / 2, -h / 2], [w / 2, h / 2], [-w / 2, h / 2]]) + rng.uniform(-.004, .004, (4, 2)), .040, .014, paintwork(CLAY, rgb[int(rng.integers(len(rgb)))]), swatch('clay', rng), R, np.asarray(at, float) + way * (x + rng.uniform(-.006, .006)) + UP * (j * .088), back=False)


def footing(m, rng, a, b, out, size=(.23, .17, .13)):
    """Worn stones along the foot of a wall."""
    into, m = m, Mesh()
    a, b = np.array([a[0], 0, a[1]], float), np.array([b[0], 0, b[1]], float); long = np.linalg.norm(b - a); n = max(2, round(long / size[0])); out = unit(np.array([out[0], 0, out[1]], float))
    for i in range(n): k = rng.uniform(.82, 1.14); stone(m, rng, a + (b - a) * ((i + .5) / n) + out * rng.uniform(.0, .025) + UP * .015, (long / n * .60, size[1] * k, size[2] * rng.uniform(.85, 1.1)), np.degrees(np.arctan2(-(b - a)[2], (b - a)[0])) + rng.uniform(-6, 6))
    into.join(m, tint=np.array([1.62, 1.36, 1.10]))


def post(m, rng, x, z, y0, y1, w=.145, row=2, tint=(1.10, 1.03, .95), rows=9):
    """A hewn post with corners all the way up, so that only its foot and its head lie in the shade."""
    b = .020; h = w / 2; c = np.array([(h - b, -h), (h, -h + b), (h, h - b), (h - b, h), (-h + b, h), (-h, h - b), (-h, -h + b), (-h + b, -h)]); u0, v0, u1, v1 = cell('planks', 0, row); y = np.linspace(y0, y1, rows); off = rng.uniform(.2, 1.2); wob = rng.uniform(-.004, .004, (rows, 2))
    for i in range(8):
        p, q = c[i], c[(i + 1) % 8]; d = q - p; n = unit(np.array([d[1], 0, -d[0]])); worn = i % 2 == 0; P = np.stack([np.array([[x + s[0] + o[0], t, z + s[1] + o[1]] for s in (p, q)]) for t, o in zip(y, wob)]); T = np.stack((np.broadcast_to((off + y / 1.9)[:, None], (rows, 2)), np.broadcast_to(v0 + (v1 - v0) * (np.array([.45, .55]) if worn else np.array([.08, .92])), (rows, 2))), -1)
        if n @ [p[0] + q[0], 0, p[1] + q[1]] < 0: n = -n
        sheet(m, P, np.broadcast_to(n, P.shape), T, np.minimum(2, lin(255, 246, 230) * np.array(tint) * (1.45 if worn else 1.) * rng.uniform(.95, 1.05)))


def blocks(m, rng, size, at, rows, rgb=((204, 182, 158), (188, 168, 148), (214, 194, 168), (180, 162, 148))):
    """A square stack of dressed stones, four to a course, the joints turning round."""
    w, h, d = size; hh = h / rows; joint = .006
    for r in range(rows):
        s = rng.uniform(.52, .64); t = r % 2; y = at[1] + r * hh
        parts = [(-w / 2, -w / 2 + w * s, -d / 2, 0), (-w / 2 + w * s, w / 2, -d / 2, 0), (-w / 2, w / 2 - w * s, 0, d / 2), (w / 2 - w * s, w / 2, 0, d / 2)] if t else [(-w / 2, 0, -d / 2, -d / 2 + d * s), (-w / 2, 0, -d / 2 + d * s, d / 2), (0, w / 2, -d / 2, d / 2 - d * s), (0, w / 2, d / 2 - d * s, d / 2)]
        for x0, x1, z0, z1 in parts:
            g = rng.uniform(.0, .012, 2); q = box((x1 - x0 - joint, hh - joint, z1 - z0 - joint), (0, 0, 0), (1, 1), 0, rng, .006); solid(m, shell(q, .020, 24.), paintwork(CLAY, rgb[int(rng.integers(len(rgb)))], 1.14), swatch('clay', rng, .5), None, ((at[0] + (x0 + x1) / 2) + np.sign(x0 + x1) * g[0], y, at[2] + (z0 + z1) / 2 + np.sign(z0 + z1) * g[1]))
    return m


# ---- roofs ------------------------------------------------------------------------------------------------------------------------------------------
class Eave:
    """The profile of one side of a roof: how high it is at each step away from the ridge. Steep at first, then it swings out."""
    def __init__(self, ridge, reach, steep, flat, bend):
        x = np.linspace(0, reach, 121); k = np.clip((x - bend) / (reach - bend), 0, 1); s = steep + (flat - steep) * (k * k * (3 - 2 * k)); y = ridge - np.r_[0, np.cumsum((s[1:] + s[:-1]) / 2 * np.diff(x))]
        self.x, self.y, self.s = x, y, np.r_[0, np.cumsum(np.hypot(np.diff(x), np.diff(y)))]; self.long = self.s[-1]
    def high(self, x): return np.interp(np.abs(x), self.x, self.y)
    def at(self, s): return np.array([np.interp(s, self.s, self.x), np.interp(s, self.s, self.y)])


def scales(m, rng, eave, side, z0, z1, rows, count, colours=TERRA, ridge=0., thick=.050):
    """The tiles of one side; side -1 falls to -x, 1 to +x. The ridge runs along z at x = ridge."""
    step = (eave.long - .02) / rows; mid = (z0 + z1) / 2
    for r in range(rows):
        a, b = eave.at(r * step), eave.at((r + 1) * step); down = np.array([side * (b[0] - a[0]), b[1] - a[1], 0]); tiles(m, rng, z1 - z0, 1, count, (ridge + side * a[0], a[1], mid), (0, 0, side), down, colours, (0, step), thick, .016, 1.34, r, (3.2, 5.2))
    s = np.linspace(0, eave.long - .03, 9); q = np.array([eave.at(x) for x in s]); z = np.linspace(z0 + .02, z1 - .02, max(8, int((z1 - z0) / .16)))
    for up, rgb, drop in ((1, ROOFBED, .012), (-1, (176, 124, 84), .055)):                                       # what lies under the tiles, and the boards one sees from below
        P = np.stack(np.broadcast_arrays(ridge + side * q[:, None, 0], q[:, None, 1] - drop, z[None]), -1); loft(m, rng, P, np.broadcast_to([side * .6 * up, float(up), 0], P.shape), np.minimum(2, tone(CLAY, *rgb)))


def caps(m, rng, y, z0, z1, n, x=0., r=.105, colours=TERRA):
    """Round tiles along the ridge, each a little over the next."""
    long = (z1 - z0) / n
    for i in range(n): a, b = z0 + i * long - .02, z0 + (i + 1) * long + .045; k = rng.uniform(.96, 1.05); limb(m, rng, [(x, y, a), (x, y + .006, a + .03), (x, y - .004, (a + b) / 2), (x, y - .012, b)], [r * .96 * k, r * 1.06 * k, r * 1.0 * k, r * .90 * k], colours[int(rng.integers(len(colours)))], 10)


def verge(m, rng, eave, z, ridge=0., wide=.16, drop=-.055, thick=.070, tint=(1.10, 1.02, .94), row=2, sides=(-1, 1)):
    """The board under the edge of a gable roof, following its swing."""
    for side in sides:
        s = np.linspace(0, eave.long - .06, 12); q = np.array([eave.at(x) for x in s]); up = q - [0, drop]; low = q - [0, drop + wide * 1.32]; low[0, 1] -= .02; low[-1] = up[-1] + [-.035, -wide * .86]
        o = np.concatenate((up, low[::-1])) * [side, 1] + [ridge, 0]; u0, v0, u1, v1 = cell('planks', 0, row); off = rng.uniform(.2, 1.2)
        def uv(p, n, kind, e=eave): x = np.abs(p[:, 0] - ridge); return np.stack((off + np.interp(x, e.x, e.s) / 1.9, v0 + (v1 - v0) * np.clip(.5 + (p[:, 1] - e.high(x) + drop + wide * .66) / (wide * 1.6), .06, .94)), 1)
        plate(m, o, thick, .013, wood(rng, tint), uv, None, (0, 0, z))


# ---- openings ---------------------------------------------------------------------------------------------------------------------------------------
def arched(w, y0, y1, n=9):
    """A doorway: straight sides, a round head."""
    r = w / 2; return np.concatenate(([[-r, y0], [r, y0]], arc(0, y1 - r, r, 0, 180, n)))


def frame(m, rng, w, y0, y1, wide, thick, rgb, rot, at, sill=False, n=9):
    """A smooth moulding round an arched opening. sill: closed at the bottom as well."""
    outer, inner = arched(w + 2 * wide, y0 - (wide if sill else 0), y1 + wide, n), arched(w, y0, y1, n); u = lambda q: np.concatenate((q[1:], q[:1]))      # from the right foot over the head to the left foot
    o = np.concatenate((u(outer), u(inner)[::-1])); paint = paintwork(CLAY, rgb, 1.16); plate(m, o, thick, .016, paint, swatch('clay', rng, .9), rot, at, back=False)
    if sill: plate(m, np.array([[-w / 2 - wide * 1.35, y0 - wide * 1.02], [w / 2 + wide * 1.35, y0 - wide * 1.02], [w / 2 + wide * 1.35, y0 + .004], [-w / 2 - wide * 1.35, y0 + .004]]), thick * 1.7, .014, paint, swatch('clay', rng, .9), rot, at, back=False)


def sash(m, g, rng, w, y0, y1, rot, at, bars=(1, 1), rgb=(150, 200, 224), wide=.055, trim=HONEYWOOD, proud=.03):
    """An arched window: moulding, cross bars, and its pane (g: a mesh of its own for the glowing glass)."""
    rot = np.asarray(rot, float); at = np.asarray(at, float); frame(m, rng, w, y0, y1, wide, .085, trim, rot, at, True); o = arched(w + .01, y0 - .004, y1 + .004); high = y1 - y0
    glow = lambda q, n, k: np.minimum(2, tone(CLAY, *rgb) * (.80 + .36 * (q[:, 1:2] - y0) / high)); q = lambda p: np.array([*p, 0.]); u0, v0, u1, v1 = cell('clay', inset=24)
    flat = lambda p, n, k: np.stack((u0 + (u1 - u0) * (.35 + .3 * p[:, 0] / w), v0 + (v1 - v0) * (.3 + .4 * (p[:, 1] - y0) / high)), 1); plate(g, o, .02, .004, glow, flat, rot, at + rot @ np.array([0, 0, -proud + .012]), back=False)
    for dx, ww in ((-.10, .16), (.10, .07)):                                                                    # two slanting gleams
        p = np.array([[dx - ww / 2 - .16, .22], [dx + ww / 2 - .16, .22], [dx + ww / 2 + .10, .74], [dx - ww / 2 + .10, .74]]) * [w, high] + [0, y0]; t = ears(p)[:, ::-1]; z = np.concatenate((p, np.full((4, 1), -proud - .002)), 1); g.add(z[t] @ rot.T + at, [rot @ np.array([0, 0, -1.])], [(u0 + u1) / 2, (v0 + v1) / 2], np.full(3, 1.9))
    paint, uv = paintwork(CLAY, trim, 1.16), swatch('clay', rng, .9)
    for i in range(bars[0]): x = w * ((i + 1) / (bars[0] + 1) - .5); t = np.sqrt(max(0, (w / 2) ** 2 - x * x)); plate(m, np.array([[x - .014, y0], [x + .014, y0], [x + .014, y1 - w / 2 + t], [x - .014, y1 - w / 2 + t]]), .032, .007, paint, uv, rot, at + rot @ np.array([0, 0, -proud - .008]), back=False)
    for i in range(bars[1]): y = y0 + (high - w * .22) * (i + 1) / (bars[1] + 1) + .02; plate(m, np.array([[-w / 2, y - .014], [w / 2, y - .014], [w / 2, y + .014], [-w / 2, y + .014]]), .032, .007, paint, uv, rot, at + rot @ np.array([0, 0, -proud - .010]), back=False)


def shutter(m, rng, w, y0, y1, side, rot, at, rgb, gap):
    """One leaf of a pair, open against the wall: a shouldered board with two rails and a cut-out heart. side: -1 left, 1 right of the window."""
    q = np.array([[0, y0], [w, y0], [w, y1 - .07], [w * .80, y1 - .015], [w * .5, y1], [0, y1 + .01]]) * [side, 1]; q = q[::side]; x = side * gap; rot = np.asarray(rot, float); R = rot @ turn((0, 1, 0), side * 9); a = np.asarray(at, float) + rot @ np.array([x, 0, -.035]); plate(m, q, .036, .010, paintwork(CLAY, rgb, 1.18), swatch('clay', rng, .8), R, a)
    for y in (y0 + .07, y1 - .15): plate(m, np.array([[.018, y], [w - .018, y], [w - .018, y + .045], [.018, y + .045]])[::side] * [side, 1], .020, .007, paintwork(CLAY, tuple(np.array(rgb) * .92), 1.2), swatch('clay', rng), R, a + R @ np.array([0, 0, -.026]), back=False)
    t = np.linspace(0, 2 * np.pi, 13)[:-1]; h = np.stack((np.sin(t) ** 3, (13 * np.cos(t) - 5 * np.cos(2 * t) - 2 * np.cos(3 * t) - np.cos(4 * t)) / 16), 1) * .030 + [side * w / 2, (y0 + y1) / 2 - .01]; plate(m, h, .010, .003, paintwork(CLAY, CREAM), swatch('clay', rng), R, a + R @ np.array([0, 0, -.021]), back=False)


def flowerbox(m, g, rng, w, at, rot, blooms_, rgb=HONEYWOOD, deep=.15, high=.12):
    """A trough under a window, brimming."""
    rot = np.asarray(rot, float); at = np.asarray(at, float); q = Mesh(); solid(q, shell(box((w, high, deep), (0, 0, 0), (1.04, 1.10)), .014), paintwork(CLAY, rgb, 1.18), swatch('clay', rng, .8)); [plank(q, rng, (.045, .09, .07), (s * w * .36, -.085, .02), None, 4, .010) for s in (-1, 1)]; m.join(q, rot, at)
    put = lambda x, y, z: at + rot @ np.array([x, y, z]); front = rot @ np.array([0, 0, -1.]); n = max(3, round(w / .085))
    for i in range(n * 2):
        x = (i / (2 * n - 1) - .5) * w * 1.02; z = rng.uniform(-.09, .05); bloom(g, rng, put(x, high + rng.uniform(.0, .06), z), unit(front + UP * rng.uniform(.4, 1.1) + rot[:, 0] * rng.uniform(-.4, .4)), rng.uniform(.17, .22), (0, 3), rng.uniform(.66, .92), (.05, .3))
    for i in range(n): x = ((i + .5) / n - .5) * w; s = rng.uniform(.17, .25); c = cell('blooms', 2, 3); card(g, c, (s * aspect('blooms', 2, 3), s), put(x + rng.uniform(-.02, .02), high * .95, -deep / 2 - .025), front, -UP + front * .15, lin(240, 250, 226) * rng.uniform(.85, 1.1), (.05, .6), 0, 1, normal=unit(front + UP * .6), foot=lin(200, 218, 190))
    for i in range(n + 2): x = (i / (n + 1) - .5) * w * .98; bloom(g, rng, put(x, high + rng.uniform(.05, .12), -.035 - rng.uniform(0, .055)), unit(front + UP * rng.uniform(.3, .9) + rot[:, 0] * rng.uniform(-.3, .3)), rng.uniform(.105, .14), blooms_[i % len(blooms_)], rng.uniform(.95, 1.06))


def climber(m, g, rng, path, out, size=.24, every=.085, cells=((2, 3), (0, 3)), flowers=(), spread=.10):
    """Ivy up a wall: a thin stem with leaves lying over each other like shingles."""
    path = np.asarray(path, float); out = unit(np.array(out, float)); s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]; t = np.arange(0, s[-1], .10); fine = np.stack([np.interp(t, s, path[:, i]) for i in range(3)], 1); limb(m, rng, fine + out * .016, np.linspace(.016, .006, len(t)), (150, 112, 82), 5); side = unit(np.cross(UP, out))
    for i, x in enumerate(np.arange(.04, s[-1] + .03, every)):
        p = np.array([np.interp(x, s, path[:, k]) for k in range(3)]); k = x / s[-1]; w = (1 - .45 * k) * spread; j = i % len(cells); z = size * rng.uniform(.8, 1.12) * (1 - .22 * k)
        for d in (-1, 1) if i % 3 else (-1, 0, 1):
            at = p + side * (d * w * rng.uniform(.6, 1.3)) + out * rng.uniform(.030, .060) + UP * rng.uniform(-.02, .03); up = unit(-UP * (.55 if d else 1.) + side * (d * 1.0) + out * .22) if j == 0 else unit(UP + side * d * .8); a = aspect('blooms', *cells[j]); card(g, cell('blooms', *cells[j]), (z * a * .9, z * .9), at, unit(out + UP * .25), up, lin(246, 255, 226) * rng.uniform(.86, 1.16), (.0, .25), .10, 1, normal=unit(out + UP * .55 + side * d * .25), foot=lin(206, 222, 196) * .92, pivot=(.5, .12))
        if flowers and i % 2: bloom(g, rng, p + side * rng.uniform(-w, w) + out * .075, unit(out + UP * .5), rng.uniform(.10, .13), flowers[i % len(flowers)])


def pot(m, rng, at, r, high, rgb, neck=.0):
    """A pot turned on a wheel; neck: how far a jug draws in."""
    up = turn((0, 0, 1), 90); k = high; parts = [[(0, r * .60), (k * .06, r * .70), (k * .38, r * (.95 if not neck else 1.08)), (k * .80, r * (1.0 - neck))]] + ([[(k * .80, r * 1.14), (k * 1.0, r * 1.18)], [(k * 1.0, r * 1.18), (k * 1.0, r * .86)], [(k * 1.0, r * .86), (k * .86, r * .84)]] if not neck else [[(k * .80, r * (1 - neck)), (k * .92, r * (1.06 - neck)), (k * 1.0, r * (1.16 - neck))], [(k * 1.0, r * (1.16 - neck)), (k * .98, r * (.9 - neck)), (k * .80, r * (.72 - neck))]])
    lathe(m, rng, parts, rgb, 14, up, at)


# ---- the cottage ------------------------------------------------------------------------------------------------------------------------------------
HALF, FRONT, BACK = 1.38, -1.15, 1.45                                                # the plastered block
EAVE = Eave(3.46, 1.76, 1.16, .66, .95)
SHED = (1.38, 2.10, -.70, 1.20)                                                      # the lean-to: x and z
SHEDROOF = (np.array([1.34, 1.655]), np.array([2.38, 1.02]))                         # its upper and lower edge
LAMP = np.array([-.86, 1.245, -1.47])
DOOR, SILL, HEAD = .76, .24, 1.52                                                    # width, threshold, top of the arch
FLUE = np.array([.70, 4.08, .42])
UPPER = (.40, 2.13, 2.66)                                                            # the window in the gable


def shed_high(x): a, b = SHEDROOF; return a[1] + (b[1] - a[1]) * (x - a[0]) / (b[0] - a[0])


@lru_cache
def cottage(seed=401):
    rng = np.random.default_rng(seed); m = Mesh(); g = Mesh(); under = .075
    gable = lambda f: EAVE.high((2 * f - 1) * HALF) - under; side = EAVE.high(HALF) - under
    plaster(m, rng, (-HALF, FRONT), (HALF, FRONT), gable, (0, -1), cols=24, rows=18); plaster(m, rng, (-HALF, BACK), (HALF, BACK), gable, (0, 1), cols=16, rows=12)
    plaster(m, rng, (-HALF, FRONT), (-HALF, BACK), lambda f: side, (-1, 0), cols=16, rows=10); plaster(m, rng, (HALF, FRONT), (HALF, BACK), lambda f: side, (1, 0), cols=12, rows=8)
    x0, x1, z0, z1 = SHED; lean = lambda f: shed_high(x0 + (x1 - x0) * f) - .055
    plaster(m, rng, (x0, z0), (x1, z0), lean, (0, -1), cols=8, rows=9); plaster(m, rng, (x0, z1), (x1, z1), lean, (0, 1), cols=6, rows=6); plaster(m, rng, (x1, z0), (x1, z1), lambda f: lean(1), (1, 0), cols=12, rows=8)
    # timber: posts at the corners, the ends of the beams under the gable, a tie across it
    for x, z, h in ((-HALF, FRONT, side), (HALF, FRONT, side), (-HALF, BACK, side), (HALF, BACK, side), (x1, z0, lean(1)), (x1, z1, lean(1))): post(m, rng, x - np.sign(x) * .035, z - np.sign(z) * .035, .0, h + .02)
    for z, s in ((FRONT, -1), (BACK, 1)):
        for x, y, w in ((0, EAVE.high(0) - .30, .150), (-.76, EAVE.high(.76) - .255, .115), (.76, EAVE.high(.76) - .255, .115), (-1.42, EAVE.high(1.42) - .22, .125), (1.42, EAVE.high(1.42) - .22, .125)): plank(m, rng, (w, w, .34), (x, y, z + s * .13), None, 3, .018, (1.06, 1.0, .93))
    # the roof
    f, b = FRONT - .32, BACK + .24
    for s in (-1, 1): scales(m, rng, EAVE, s, f, b, 7, 8)
    caps(m, rng, EAVE.high(0) + .010, f - .02, b + .02, 9)
    for z in (f + .02, b - .02): verge(m, rng, EAVE, z)
    for z, s in ((f - .010, -1), (b + .010, 1)): q = Mesh(); plate(q, np.concatenate((arc(0, 0, .105, 0, 330, 12),)), .050, .014, paintwork(CLAY, HONEYWOOD, 1.16), swatch('clay', rng)); plate(q, star(.062, .55), .070, .008, paintwork(CLAY, CREAM), swatch('clay', rng)); m.join(q, None, (0, EAVE.high(0) - .165, z))
    # the lean-to's own roof
    a, e = SHEDROOF; down = np.array([e[0] - a[0], e[1] - a[1], 0]); long = np.linalg.norm(down); rows = 4; step = (long - .01) / rows; d = unit(down); mid = (z0 + z1) / 2
    for r in range(rows): tiles(m, rng, z1 - z0 + .46, 1, 7, np.array([*a, mid]) + d * r * step, (0, 0, 1), down, TERRA, (0, step), .046, .014, 1.34, r, (3.2, 5.2))
    for up, rgb, drop in ((1, ROOFBED, .010), (-1, (176, 124, 84), .045)): s, z = np.linspace(0, long - .02, 5), np.linspace(z0 - .21, z1 + .21, 8); P = np.stack(np.broadcast_arrays(a[0] + d[0] * s[:, None], a[1] + d[1] * s[:, None] - drop, z[None]), -1); loft(m, rng, P, np.broadcast_to([.4 * up, float(up), 0], P.shape), np.minimum(2, tone(CLAY, *rgb)))
    for z in (z0 - .19, z1 + .19): n = np.array([-d[1], d[0]]); o = np.array([a + d[:2] * .06, e - d[:2] * .05]); o = np.concatenate((o - [0, .030], (o - [0, .155])[::-1])); plate(m, o, .048, .012, wood(rng, (1.10, 1.02, .94)), boards(rng, 2, 0, 1.9, .5), None, (0, 0, z))
    for z in np.linspace(z0 + .10, z1 - .10, 5): plank(m, rng, (.30, .070, .070), (x1 + .10, shed_high(x1 + .10) - .125, z), turn((0, 0, 1), np.degrees(np.arctan2(d[1], d[0]))), 3, .012, (1.05, 1, .93))
    for z in np.linspace(FRONT + .06, BACK - .10, 7): plank(m, rng, (.30, .078, .078), (-HALF - .13, EAVE.high(HALF + .13) - .150, z), turn((0, 0, 1), 36), 3, .012, (1.05, 1, .93))
    # the chimney
    fx, fz = FLUE[0], FLUE[2]; blocks(m, rng, (.46, 1.44, .46), (fx, 2.24, fz), 8); blocks(m, rng, (.58, .14, .58), (fx, 3.68, fz), 1, ((216, 196, 170), (206, 184, 160))); pot(m, rng, (fx, 3.81, fz), .125, .25, (210, 122, 88)); moss_pad(m, rng, np.array([fx - .14, 3.825, fz - .20]), (0, 1, -.1), .10, .95)
    for dx in (-.22, .0, .22): moss_pad(m, rng, np.array([fx + dx, EAVE.high(fx + dx) + .050, fz - .27]), (.75, 1, -.2), .095, .95)
    # doorway: a warm dark behind the leaf, a smooth arch, two steps
    plate(m, arched(DOOR + .02, SILL, HEAD), .020, .004, lambda q, n, k: np.minimum(2, tone(CLAY, 128, 82, 58) * (.62 + .8 * np.clip((HEAD - q[:, 1:2]) / 1.3, 0, 1))), swatch('clay', rng), None, (0, 0, FRONT - .008), back=False); frame(m, rng, DOOR, SILL, HEAD, .125, .165, HONEYWOOD, None, (0, 0, FRONT - .02), n=12)
    pegs(m, [((x, y, FRONT - .104), (0, 0, -1)) for x, y in ((-.442, .42), (.442, .42), (-.442, .98), (.442, .98), (0, HEAD + .062))], .019)
    for w, h, z, dd, n in ((1.36, .115, FRONT - .42, .40, 3), (1.12, .235, FRONT - .17, .36, 2)):
        for i in range(n): solid(m, shell(box((w / n - .010, h, dd), (0, 0, 0), (.97, .95), 0, rng, .010), .026, 24.), paintwork(CLAY, ((206, 188, 166), (196, 178, 158), (214, 198, 176))[(i + n) % 3], 1.14), swatch('clay', rng, .6), None, ((i - (n - 1) / 2) * w / n, 0, z))
    moss_pad(m, rng, np.array([-.60, .118, FRONT - .57]), (0, 1, -.2), .075, .95); moss_pad(m, rng, np.array([.63, .10, FRONT - .38]), (.3, 1, 0), .060, .95)
    # windows
    glass = Mesh(); w, y0, y1 = UPPER; at = (0, 0, FRONT - .015); sash(m, glass, rng, w, y0, y1, np.eye(3), at)
    for s in (-1, 1): shutter(m, rng, .225, y0 - .03, y1 - .10, s, np.eye(3), at, (222, 172, 112), w / 2 + .062)
    flowerbox(m, g, rng, .70, (0, y0 - .195, FRONT - .125), np.eye(3), ((1, 0), (2, 1), (0, 0), (1, 0)))
    sash(m, glass, rng, .32, .52, .98, np.eye(3), ((x0 + x1) / 2 + .02, 0, z0 - .012)); at = (-HALF - .015, 0, .20); sash(m, glass, rng, .44, .74, 1.30, W90, at)
    for s in (-1, 1): shutter(m, rng, .235, .71, 1.20, s, W90, at, (222, 172, 112), .44 / 2 + .062)
    flowerbox(m, g, rng, .72, (-HALF - .125, .545, .20), W90, ((2, 0), (2, 2), (1, 0))); sash(m, glass, rng, .40, .80, 1.32, F180, (-.45, 0, BACK + .012)); sash(m, glass, rng, .30, .48, .86, E90, (x1 + .012, 0, .30))
    # the lantern on its curled arm
    t = np.linspace(0, 1, 12); top = LAMP[1] + .31; path = np.stack((np.full(12, LAMP[0]), top + .05 + .13 * np.sin(t * np.pi * .92), FRONT - .01 + (LAMP[2] - FRONT) * t), 1); limb(m, rng, path, .030 - .010 * t, TAN, 7); plate(m, arc(0, 0, .072, 0, 330, 12), .040, .011, paintwork(CLAY, TAN, 1.2), swatch('clay', rng), None, (LAMP[0], top + .07, FRONT - .015)); ball(m, path[-1], .026, tone(CLAY, *BRASS), rings=3, sides=7); rope(m, [LAMP + [0, .27, 0], path[-1]], .009, 5); lantern(m, rng, LAMP, 1.05, ((168, 112, 72), (206, 150, 92)))
    # where the plaster came off; stones along the foot
    bricks(m, rng, (1.12, .92, FRONT - .012), (1, 0, 0), (0, 0, -1)); bricks(m, rng, (-1.10, 1.76, FRONT - .012), (1, 0, 0), (0, 0, -1), ((-.09, .09), (0,))); bricks(m, rng, (-HALF - .012, .45, .98), (0, 0, 1), (-1, 0, 0)); bricks(m, rng, (.62, .50, BACK + .012), (1, 0, 0), (0, 0, 1))
    for a_, b_, o in (((-HALF, FRONT - .02), (-.60, FRONT - .02), (0, -1)), ((.60, FRONT - .02), (HALF, FRONT - .02), (0, -1)), ((x0 + .06, z0 - .02), (x1, z0 - .02), (0, -1)), ((-HALF - .02, FRONT), (-HALF - .02, BACK), (-1, 0)), ((x1 + .02, z0), (x1 + .02, z1), (1, 0)), ((-HALF, BACK + .02), (x1, BACK - .05), (0, 1))): footing(m, rng, a_, b_, o)
    # ivy right of the door, up under the eaves and round the corner
    climber(m, g, rng, [(.93, .10, FRONT - .02), (.88, .55, FRONT - .02), (.96, 1.05, FRONT - .02), (.86, 1.50, FRONT - .02), (.70, 1.88, FRONT - .02), (.56, 2.14, FRONT - .02)], (0, 0, -1), .25); climber(m, g, rng, [(.95, 1.10, FRONT - .02), (1.14, 1.42, FRONT - .02), (1.24, 1.70, FRONT - .02)], (0, 0, -1), .21)
    climber(m, g, rng, [(.55, .10, BACK + .02), (.70, .8, BACK + .02), (.52, 1.5, BACK + .02), (.30, 2.1, BACK + .02)], (0, 0, 1), .27, .11)
    # pots right of the steps
    pot(m, rng, (1.05, 0, FRONT - .27), .135, .25, (214, 126, 88)); pot(m, rng, (1.40, 0, FRONT - .16), .125, .27, (188, 122, 84), .34); q = Mesh(); stone(q, rng, (.77, .02, FRONT - .26), (.125, .105, .11), 30); m.join(q, tint=np.array([1.62, 1.36, 1.10]))
    for i in range(12):
        a_ = i * 2.4; r = .035 + .010 * i; o = np.array([np.cos(a_), 0, np.sin(a_)]); at = np.array([1.05, .30 + .10 * (1 - (r / .16) ** 2), FRONT - .27]) + o * r * .95; bloom(g, rng, at - UP * .045, unit(o + UP * .9), .20, (0, 3), .86, (.05, .3))
        if i < 10: bloom(g, rng, at + UP * .035 + o * .02, unit(o * .9 + UP + np.array([0, 0, -.5])), .125, (2, 2), rng.uniform(.95, 1.05))
    casters = m.packed()[0]; bake(m, .36, 40, shade=SHADE, foot=.14); bake(g, .24, 24, shade=lin(126, 142, 160), ground=False, only=casters); m.join(g); return m, glass


def cottage_solid(): return cottage()[0]


def cottage_glass(): return cottage()[1]


def door(seed=411):
    """The leaf, hung at x = 0, z = 0 on its right side; it reaches to -x. Five boards, two straps, a round window with a cross, a brass knob."""
    rng = np.random.default_rng(seed); m = Mesh(); w, n = DOOR - .012, 5; r = w / 2; e = np.linspace(-r, r, n + 1); foot = SILL + .008; mid = HEAD - .006 - r; c = np.array([0, 1.10]); R = .135; off = np.array([-w / 2 - .006, 0, 0])
    head = lambda x: mid + np.sqrt(np.maximum(0, r * r - x * x))
    for i in range(n):
        a, b = e[i] + .003, e[i + 1] - .003; x = np.linspace(b, a, 6); q = np.concatenate(([[a, foot], [b, foot]], np.stack((x, head(x)), 1))); q = q[np.r_[True, np.linalg.norm(np.diff(q, axis=0), axis=1) > .004]]; plate(m, q, .050, .008, wood(rng, (1.08, 1.0, .92), vary=.10), boards(rng, (2, 3, 2, 3, 2)[i], 1), None, off)
    for y in (.44, .84): plate(m, np.concatenate((arc(-w * .30, y, .030, 90, 270, 6), [[w / 2 - .01, y - .024], [w / 2 - .01, y + .024]])), .016, .005, paintwork(CLAY, (150, 104, 74), 1.3), swatch('clay', rng), None, off + [0, 0, -.031], back=False); pegs(m, [(off + [x, y, -.040], (0, 0, -1)) for x in (-.20, .02, .24)], .011, .8)
    P = lambda z: off + [*c, z]; hoop(m, rng, P(-.028), (0, 0, 1), R, .024, HONEYWOOD, 20, 6); [plate(m, q, .020, .006, paintwork(CLAY, HONEYWOOD, 1.16), swatch('clay', rng), None, P(-.040), back=False) for q in (np.array([[-.012, -R], [.012, -R], [.012, R], [-.012, R]]), np.array([[-R, -.012], [R, -.012], [R, .012], [-R, .012]]))]
    ball(m, off + [-w * .38, .82, -.062], .036, tone(CLAY, 236, 178, 92) * 1.1, rings=4, sides=9, dark=.6); hoop(m, rng, off + [-w * .38, .82, -.030], (0, 0, 1), .030, .010, (206, 146, 74), 12, 5); return bake(m, .12, 32, ground=False)


def door_glass():
    m = Mesh(); return pane(m, (-(DOOR - .012) / 2 - .006, 1.10, -.030), (0, 0, -1), .130)


# ---- the shop of Granny Bell ----------------------------------------------------------------------------------------------------------------------------
ROSES = ((214, 104, 122), (226, 124, 138), (200, 92, 112), (232, 140, 148), (208, 110, 128))
SHOP_X, SHOP_F, SHOP_B = 2.02, -1.30, 1.36                                            # half its width; front and back wall
SHOP_EAVE = Eave(3.72, 1.80, 1.22, .56, .90)                                          # its ridge runs from side to side
SHOP_DOOR, SHOP_LAMP = -.72, np.array([-1.66, 1.36, -1.66])
GABLE = Eave(3.34, .98, 1.10, .70, .55)                                               # the little gable over the door


@lru_cache
def shop(seed=501):
    rng = np.random.default_rng(seed); m = Mesh(); g = Mesh(); glass = Mesh(); mid = (SHOP_F + SHOP_B) / 2; half = (SHOP_B - SHOP_F) / 2; under = .075; wall = SHOP_EAVE.high(half) - under; X = SHOP_X; blush = (246, 224, 200); D = SHOP_DOOR
    plaster(m, rng, (-X, SHOP_F), (X, SHOP_F), lambda f: wall, (0, -1), blush, cols=30, rows=12); plaster(m, rng, (-X, SHOP_B), (X, SHOP_B), lambda f: wall, (0, 1), blush, cols=22, rows=10)
    for s in (-1, 1): plaster(m, rng, (s * X, SHOP_F), (s * X, SHOP_B), lambda f: SHOP_EAVE.high((2 * f - 1) * half) - under, (s, 0), blush, cols=18, rows=16)
    for x in (-X, X):
        for z in (SHOP_F, SHOP_B): post(m, rng, x - np.sign(x) * .035, z - np.sign(z) * .035, 0, wall + .03, .155)
    # wainscot of painted boards under the windows
    n = 13
    for i in range(n):
        a, b = X * (2 * i / n - 1) + .006, X * (2 * (i + 1) / n - 1) - .006
        if a < D + .56 and b > D - .56: continue
        plate(m, np.array([[a, .10], [b, .10], [b, .70], [a, .70]]), .030, .009, paintwork(CLAY, ((206, 120, 122), (214, 130, 130), (198, 112, 116))[i % 3], 1.2), swatch('clay', rng, .8), None, (0, 0, SHOP_F - .018), back=False)
    for a, b in ((-X, D - .56), (D + .56, X)): plank(m, rng, (b - a, .055, .075), ((a + b) / 2, .70, SHOP_F - .030), None, 2, .013, (1.1, 1.04, .97))
    # the big roof, opened where the gable stands
    q = Mesh(); f, b = -X - .30, X + .30
    for s in (-1, 1): scales(q, rng, SHOP_EAVE, s, f, b, 7, 13, ROSES)
    caps(q, rng, SHOP_EAVE.high(0) + .010, f - .02, b + .02, 13, colours=ROSES); r = Mesh(); r.join(q, W90, (0, 0, mid)); gone = 0
    for i in range(len(r.p)):
        c = r.p[i].mean(1); inside = (np.abs(c[:, 0] - D) < .80) & (c[:, 2] < mid - .25) & (c[:, 1] < GABLE.high(c[:, 0] - D) - .02) & (c[:, 1] > 1.2); keep = ~inside
        for k in ('p', 'n', 'uv', 'c', 'w', 'layer'): getattr(r, k)[i] = getattr(r, k)[i][keep]
    r.p, r.n, r.uv, r.c, r.w, r.layer = [[x for x, p in zip(getattr(r, k), r.p) if len(p)] for k in ('p', 'n', 'uv', 'c', 'w', 'layer')]; m.join(r)
    for s in (-1, 1): q = Mesh(); verge(q, rng, SHOP_EAVE, s * (X + .28)); m.join(q, W90, (0, 0, mid))
    for x in np.linspace(-X + .1, X - .1, 9):
        if abs(x - D) > .75: plank(m, rng, (.080, .080, .34), (x, SHOP_EAVE.high(half + .14) - .155, SHOP_F - .13), turn((1, 0, 0), -30), 3, .012, (1.05, 1, .93))
    for s in (-1, 1):
        for x, y, w in ((0, SHOP_EAVE.high(0) - .30, .15), (-.80, SHOP_EAVE.high(.80) - .26, .115), (.80, SHOP_EAVE.high(.80) - .26, .115)): plank(m, rng, (.32, w, w), (s * (X + .12), y, mid + x), None, 3, .018, (1.06, 1, .93))
    # the gable over the door: its own wall, roof and round window
    gx = .74; P0 = lambda f: GABLE.high((2 * f - 1) * gx) - .07; q = Mesh(); plaster(q, rng, (-gx, 0), (gx, 0), P0, (0, -1), blush, low=wall - .15, cols=12, rows=8); m.join(q, None, (D, 0, SHOP_F - .055))
    for s in (-1, 1): z = np.linspace(SHOP_F - .055, mid, 7); y = np.linspace(wall - .3, GABLE.high(gx) - .06, 4); P = np.stack(np.broadcast_arrays(D + s * gx, y[:, None], z[None]), -1); loft(m, rng, P, np.broadcast_to([float(s), 0, 0], P.shape), np.minimum(2, tone(CLAY, *blush)))
    deep = SHOP_F - .055 - .30; q = Mesh(); [scales(q, rng, GABLE, s, deep, mid - .05, 4, 5, ROSES, D, .046) for s in (-1, 1)]; caps(q, rng, GABLE.high(0) + .010, deep - .02, mid - .10, 5, D, .092, ROSES); verge(q, rng, GABLE, deep + .02, D, .14); m.join(q)
    for s in (-1, 1): plank(m, rng, (.10, .10, .30), (D + s * .70, GABLE.high(.70) - .235, SHOP_F - .19), None, 3, .016, (1.06, 1, .93))
    ring = lambda R: arc(0, 0, R, 0, 342, 20); at = np.array([D, 2.70, SHOP_F - .055]); pane(glass, at + [0, 0, -.014], (0, 0, -1), .155); hoop(m, rng, at + [0, 0, -.030], (0, 0, 1), .172, .034, CREAM, 22, 6); [plate(m, o, .024, .006, paintwork(CLAY, CREAM), swatch('clay', rng), None, at + [0, 0, -.062], back=False) for o in (np.array([[-.012, -.16], [.012, -.16], [.012, .16], [-.012, .16]]), np.array([[-.16, -.012], [.16, -.012], [.16, .012], [-.16, .012]]))]
    q = Mesh(); plate(q, arc(0, 0, .095, 0, 330, 12), .050, .013, paintwork(CLAY, HONEYWOOD, 1.16), swatch('clay', rng)); plate(q, star(.056, .55), .070, .008, paintwork(CLAY, CREAM), swatch('clay', rng)); m.join(q, None, (D, GABLE.high(0) - .155, deep + .01))
    # the sign: a board like a cloud, on it a bell and two clover leaves
    o = cloud(1.10, .15, [(0, .20, .11), (-.27, .15, .07), (.27, .15, .07), (-.42, .10, .05), (.42, .10, .05)], base=-.15); at = np.array([D, 2.06, SHOP_F - .115]); plate(m, o, .060, .016, wood(rng, (1.12, 1.06, .98)), boards(rng, 1, 0, 1.9, .46), None, at); plate(m, o * .87 + [0, .008], .020, .006, paintwork(CLAY, (206, 108, 118), 1.24), swatch('clay', rng, .8), None, at + [0, 0, -.036], back=False)
    bell = smooth_ring([(-.105, -.075), (-.085, -.055), (-.070, .02), (-.045, .080), (0, .100), (.045, .080), (.070, .02), (.085, -.055), (.105, -.075), (0, -.088)], 24); plate(m, bell, .030, .009, paintwork(CLAY, (246, 194, 98), 1.25), swatch('clay', rng), None, at + [0, .035, -.058], back=False); ball(m, at + [0, -.066, -.060], (.026, .024, .016), tone(CLAY, 214, 146, 70), rings=3, sides=8); hoop(m, rng, at + [0, .143, -.058], (0, 0, 1), .018, .008, (246, 194, 98), 10, 5)
    for s in (-1, 1):
        for k in range(3): a = np.radians(90 + 120 * k + s * 12); plate(m, arc(np.cos(a) * .030, np.sin(a) * .030, .028, 0, 324, 10), .016, .005, paintwork(CLAY, (150, 192, 108), 1.25), swatch('clay', rng), None, at + [s * .30, .0, -.052], back=False)
    # the door: painted sage, its upper half glazed
    w, y0, y1 = .80, .16, 1.60; at = np.array([D, 0, SHOP_F]); frame(m, rng, w, y0, y1, .115, .150, CREAM, None, at + [0, 0, -.020], n=12); q = arched(w - .01, y0 + .01, y1 - .005); plate(m, q, .040, .010, paintwork(CLAY, (134, 164, 130), 1.2), swatch('clay', rng, .9), None, at + [0, 0, -.030], back=False)
    for x in (-.185, .185): plate(m, np.array([[x - .135, .27], [x + .135, .27], [x + .135, .66], [x - .135, .66]]), .020, .010, paintwork(CLAY, (152, 182, 146), 1.2), swatch('clay', rng), None, at + [0, 0, -.052], back=False)
    sash(m, glass, rng, .50, .84, 1.42, np.eye(3), at + [0, 0, -.050], (1, 1), wide=.036, trim=CREAM); ball(m, at + [.315, .76, -.085], .034, tone(CLAY, 236, 178, 92) * 1.1, rings=4, sides=9); plate(m, np.array([[-.10, -.055], [.10, -.055], [.10, .055], [-.10, .055]]), .014, .005, paintwork(CLAY, CREAM), swatch('clay', rng), turn((0, 0, 1), -4), at + [-.02, .735, -.068], back=False)
    solid(m, shell(box((1.18, .155, .52), (0, 0, 0), (.97, .94), 0, rng, .010), .026, 24.), paintwork(CLAY, (208, 190, 168), 1.14), swatch('clay', rng, .6), None, (D, 0, SHOP_F - .20))
    # the shop window: three lights in a white frame, jars and loaves behind the panes, striped awning above
    wx, ww, y0, y1 = .92, 1.60, .82, 1.50; at = np.array([wx, 0, SHOP_F]); paint, uv = paintwork(CLAY, CREAM, 1.16), swatch('clay', rng, .9)
    glow = lambda q, n_, k: np.minimum(2, tone(CLAY, 168, 206, 214) * (.72 + .42 * (q[:, 1:2] - y0) / (y1 - y0))); u0, v0, u1, v1 = cell('clay', inset=24); flat = lambda p, n_, k: np.stack((u0 + (u1 - u0) * (.4 + .2 * p[:, 0] / ww), v0 + (v1 - v0) * (.3 + .4 * (p[:, 1] - y0) / (y1 - y0))), 1); plate(glass, np.array([[-ww / 2, y0], [ww / 2, y0], [ww / 2, y1], [-ww / 2, y1]]), .02, .004, glow, flat, None, at + [0, 0, -.010], back=False)
    for y, h, d, e in ((y0 - .07, .085, .15, .08), (y1 - .01, .085, .09, .05)): plank(m, rng, (ww + 2 * e, h, d), at + [0, y, -d / 2 + .02], None, 0, .014, (1.12, 1.10, 1.06))
    for x in (-ww / 2, -ww / 6, ww / 6, ww / 2): t = .070 if abs(x) > .6 else .042; plate(m, np.array([[x - t / 2, y0], [x + t / 2, y0], [x + t / 2, y1], [x - t / 2, y1]]), .066, .012, paint, uv, None, at + [0, 0, -.036], back=False)
    plate(m, np.array([[-ww / 2, y1 - .20], [ww / 2, y1 - .20], [ww / 2, y1 - .172], [-ww / 2, y1 - .172]]), .040, .008, paint, uv, None, at + [0, 0, -.030], back=False)
    for i in range(9):
        x = wx + (i - 4) * .168 + (.0 if i % 3 != 1 else .012); k = i % 4; z = SHOP_F - .040
        if k == 0: pot(m, rng, (x, y0, z), .040, .13, (238, 178, 84), .20); ball(m, (x, y0 + .140, z), (.038, .018, .038), tone(CLAY, *ROSES[1]), rings=3, sides=8)
        elif k == 1: ball(m, (x, y0 + .036, z), (.062, .040, .036), np.minimum(2, tone(CLAY, 226, 158, 88)), rings=4, sides=9)
        elif k == 2: pot(m, rng, (x, y0, z), .036, .10, (150, 186, 176), .25); ball(m, (x, y0 + .112, z), (.034, .018, .034), tone(CLAY, *CREAM), rings=3, sides=8)
        else: ball(m, (x, y0 + .034, z), .036, np.minimum(2, tone(CLAY, 224, 84, 68)), rings=4, sides=8, dimple=.3)
    q = Mesh(); awning(q, rng, 1.98, 9, (1.92, -.02), (1.615, -.66), (ROSES[0], CREAM)); m.join(q, None, (wx + .03, 0, SHOP_F))
    for s in (-1, 1): x = wx + .03 + s * .93; limb(m, rng, [(x, 1.60, SHOP_F - .63), (x, 1.44, SHOP_F - .30), (x, 1.36, SHOP_F - .01)], .017, (206, 146, 74), 6)
    # below the window: fruit in tilted crates, a pumpkin, a sack
    tip = euler(-15, 0, 0)
    for x, make, n_, y in ((.55, apple, (4, 3), .115), (1.16, cabbages, (3, 2), .070)): a, h = Mesh(), Mesh(); crate(a, rng, (0, 0, 0), (.54, .15, .38)); heapup(a, h, rng, (0, y, 0), (.47, .32), np.eye(3), make, n_, 1 if make is cabbages else 2); m.join(a, tip, (x, .26, SHOP_F - .30)); g.join(h, tip, (x, .26, SHOP_F - .30)); plank(m, rng, (.50, .23, .30), (x, 0, SHOP_F - .27), None, 4, .012)
    sack(m, rng, (1.68, 0, SHOP_F - .27), .175, .36); pumpkin(m, g, rng, (1.42, 0, SHOP_F - .52), .13); pumpkin(m, g, rng, (1.66, 0, SHOP_F - .60), .10)
    # sides, back, chimney
    for s, R in ((-1, W90), (1, E90)): at = (s * (X + .015), 0, mid); sash(m, glass, rng, .50, .86, 1.50, R, at, trim=CREAM); [shutter(m, rng, .26, .84, 1.40, d, R, at, (206, 120, 122), .25 + .062) for d in (-1, 1)]; flowerbox(m, g, rng, .80, (s * (X + .125), .665, mid), R, ((3, 0), (1, 0), (0, 0)), CREAM); q = Mesh(); pane(glass, (s * (X + .014), 2.62, mid), (s, 0, 0), .15); hoop(m, rng, (s * (X + .030), 2.62, mid), (1, 0, 0), .166, .032, CREAM, 20, 6)
    for x in (-.9, .9): sash(m, glass, rng, .48, .86, 1.48, F180, (x, 0, SHOP_B + .013), trim=CREAM)
    cx, cz = -1.36, .62; top = 3.62; blocks(m, rng, (.50, 1.62, .50), (cx, 2.10, cz), 8); blocks(m, rng, (.62, .14, .62), (cx, top + .09, cz), 1, ((216, 196, 170), (206, 184, 160))); [pot(m, rng, (cx + dx, top + .22, cz), .092, .19, (210, 122, 88)) for dx in (-.13, .13)]
    for dx in (-.25, 0, .25): moss_pad(m, rng, np.array([cx + dx, SHOP_EAVE.high(cz - .28 - mid) + .050, cz - .28]), (0, 1, -.75), .10, .95)
    for a_, b_, o in (((-X, SHOP_F - .02), (D - .6, SHOP_F - .02), (0, -1)), ((D + .62, SHOP_F - .02), (X, SHOP_F - .02), (0, -1)), ((-X - .02, SHOP_F), (-X - .02, SHOP_B), (-1, 0)), ((X + .02, SHOP_F), (X + .02, SHOP_B), (1, 0)), ((-X, SHOP_B + .02), (X, SHOP_B + .02), (0, 1))): footing(m, rng, a_, b_, o)
    # the lantern left of the door, lavender below, roses climbing at the corner
    L = SHOP_LAMP; t = np.linspace(0, 1, 12); top = L[1] + .33; path = np.stack((np.full(12, L[0]), top + .05 + .13 * np.sin(t * np.pi * .92), SHOP_F - .01 + (L[2] - SHOP_F) * t), 1); limb(m, rng, path, .030 - .010 * t, TAN, 7); plate(m, arc(0, 0, .072, 0, 330, 12), .040, .011, paintwork(CLAY, TAN, 1.2), swatch('clay', rng), None, (L[0], top + .07, SHOP_F - .015)); ball(m, path[-1], .026, tone(CLAY, *BRASS), rings=3, sides=7); rope(m, [L + [0, .29, 0], path[-1]], .009, 5); lantern(m, rng, L, 1.05, ((196, 92, 108), (222, 116, 130)))
    at = np.array([-1.62, 0, SHOP_F - .30]); pot(m, rng, at, .155, .27, (214, 126, 88))
    for i in range(14): a_ = i * 2.4; r_ = .03 + .010 * i; o = np.array([np.cos(a_), 0, np.sin(a_)]); card(g, cell('blooms', 0, 2), (.17 * aspect('blooms', 0, 2) * 1.6, .27), at + UP * .25 + o * r_, unit(o + [0, 0, -.6]), unit(UP + o * .35), lin(255, 250, 244) * 1.2, (.05, .6), 0, 1, normal=unit(o + UP * .8), foot=lin(190, 206, 180), pivot=(.5, .05))
    climber(m, g, rng, [(1.98, .10, SHOP_F - .02), (1.94, .8, SHOP_F - .02), (1.96, 1.5, SHOP_F - .02), (1.90, 1.95, SHOP_F - .02)], (.25, 0, -1), .22, .085, flowers=((2, 1), (0, 0)), spread=.07); climber(m, g, rng, [(-.35, .1, SHOP_B + .02), (-.2, .9, SHOP_B + .02), (.05, 1.6, SHOP_B + .02), (.1, 1.95, SHOP_B + .02)], (0, 0, 1), .27, .11)
    bricks(m, rng, (-X - .012, .55, mid + .85), (0, 0, 1), (-1, 0, 0)); bricks(m, rng, (X + .012, 1.75, mid - .80), (0, 0, 1), (1, 0, 0), ((-.10, .10), (0,)))
    casters = m.packed()[0]; bake(m, .36, 36, shade=SHADE, foot=.14); bake(g, .24, 24, shade=lin(126, 142, 160), ground=False, only=casters); m.join(g); return m, glass


# ---- Ali's workshop ----------------------------------------------------------------------------------------------------------------------------------
AMBER = ((216, 118, 62), (226, 134, 76), (202, 104, 54), (232, 146, 88), (210, 112, 60))
WORK_C, WORK_H, WORK_F, WORK_B = -.42, 1.52, -1.30, 1.40                              # middle and half width of the gable; front and back wall
WORK_EAVE = Eave(3.84, 1.94, 1.20, .62, 1.0)
WORK_SHED = (np.array([1.04, 1.83]), np.array([2.52, 1.33]))                          # the open shed at its right
WORK_LAMP = np.array([-1.66, 1.38, -1.66])


def strut(m, rng, a, b, w, d, tint=(1.10, 1.03, .95), row=2):
    """A squared timber between two points of the front, lying flat on the wall."""
    a, b = np.asarray(a, float), np.asarray(b, float); v = b - a; long = np.linalg.norm(v); n = max(2, int(long / .28)); R = np.stack((np.cross(v / long, [0, 0, 1.]), v / long, [0, 0, 1.]), 1); q = Mesh(); post(q, rng, 0, 0, 0, long, w, row, tint, n + 1); m.join(q, R, a, (1, 1, d / w)); return m


def bracket_lamp(m, rng, at, wall, cap):
    """A lantern on a curled arm; wall: the z of the wall it hangs on."""
    t = np.linspace(0, 1, 12); top = at[1] + .33; path = np.stack((np.full(12, at[0]), top + .05 + .13 * np.sin(t * np.pi * .92), wall - .01 + (at[2] - wall) * t), 1); limb(m, rng, path, .030 - .010 * t, TAN, 7); plate(m, arc(0, 0, .072, 0, 330, 12), .040, .011, paintwork(CLAY, TAN, 1.2), swatch('clay', rng), None, (at[0], top + .07, wall - .015)); ball(m, path[-1], .026, tone(CLAY, *BRASS), rings=3, sides=7); rope(m, [at + [0, .29, 0], path[-1]], .009, 5); lantern(m, rng, at, 1.05, cap)


def relief(m, rng, outline, rgb, at, depth=.018, rot=None): plate(m, np.asarray(outline, float), depth, min(.006, depth * .35), paintwork(CLAY, rgb, 1.22), swatch('clay', rng), rot, at, back=False)


@lru_cache
def workshop(seed=601):
    rng = np.random.default_rng(seed); m = Mesh(); g = Mesh(); glass = Mesh(); c, h, F, B = WORK_C, WORK_H, WORK_F, WORK_B; under = .075; wall = WORK_EAVE.high(h) - under; chalk = (238, 222, 194); gable = lambda f: WORK_EAVE.high((2 * f - 1) * h) - under
    plaster(m, rng, (c - h, F), (c + h, F), gable, (0, -1), chalk, cols=24, rows=18); plaster(m, rng, (c - h, B), (c + h, B), gable, (0, 1), chalk, cols=16, rows=12)
    for s in (-1, 1): plaster(m, rng, (c + s * h, F), (c + s * h, B), lambda f: wall, (s, 0), chalk, cols=16, rows=10)
    # timber framing: posts, ties, braces
    for x in (c - h, c + h):
        for z in (F, B): post(m, rng, x - np.sign(x - c) * .04, z - np.sign(z) * .04, 0, wall + .03, .17, 3)
    for z, s in ((F, -1), (B, 1)):
        q = Mesh(); y = wall - .03; strut(q, rng, (-h, y, 0), (h, y, 0), .150, .10, row=3); strut(q, rng, (-h, .10, 0), (h, .10, 0), .13, .09, row=3) if s > 0 else None; top = WORK_EAVE.high(0) - .30
        if s > 0: strut(q, rng, (0, y, 0), (0, top, 0), .13, .08, row=3)
        for d in (-1, 1): strut(q, rng, (d * .98, y + .03, .012), (d * .47, WORK_EAVE.high(.47) - .32, .012), .11, .07, row=3); strut(q, rng, (d * (h - .10), 1.18, .012), (d * (h - .62), y - .04, .012), .10, .07, row=3)
        m.join(q, np.eye(3) if s < 0 else F180, (c, 0, z + s * .012))
    for s in (-1, 1): q = Mesh(); half = (B - F) / 2; [strut(q, rng, (x, .05, 0), (x, wall, 0), .11, .07, row=3) for x in (-.42, .42)]; strut(q, rng, (-half, .82, .01), (half, .82, .01), .10, .06, row=3); m.join(q, E90 if s > 0 else W90, (c + s * (h + .012), 0, (F + B) / 2))
    for z, s in ((F, -1), (B, 1)):
        for x, w in ((0, .16), (-.86, .12), (.86, .12), (-h - .05, .13), (h + .05, .13)): plank(m, rng, (w, w, .36), (c + x, WORK_EAVE.high(x) - .30, z + s * .14), None, 3, .018, (1.06, 1, .93))
    f, b = F - .34, B + .26
    for s in (-1, 1): scales(m, rng, WORK_EAVE, s, f, b, 7, 8, AMBER, c)
    caps(m, rng, WORK_EAVE.high(0) + .012, f - .02, b + .02, 9, c, .112, AMBER); [verge(m, rng, WORK_EAVE, z, c, .17, row=3) for z in (f + .02, b - .02)]
    for x in np.linspace(F + .06, B - .1, 7): plank(m, rng, (.32, .085, .085), (c - h - .13, WORK_EAVE.high(h + .13) - .155, x), turn((0, 0, 1), 34), 3, .012, (1.05, 1, .93))
    # barn doors: two leaves of boards with a Z of battens, long straps, a stout lintel
    w, y0, y1 = 1.34, .08, 1.50; plate(m, np.array([[-w / 2, y0], [w / 2, y0], [w / 2, y1], [-w / 2, y1]]), .02, .004, paintwork(CLAY, (96, 66, 54)), swatch('clay', rng), None, (c, 0, F - .008), back=False)
    for s in (-1, 1): q = Mesh(); post(q, rng, 0, 0, 0, y1 + .04, .13, 2); m.join(q, None, (c + s * (w / 2 + .065), 0, F - .05))
    q = Mesh(); strut(q, rng, (-w / 2 - .20, y1 + .09, 0), (w / 2 + .20, y1 + .09, 0), .17, .16); m.join(q, None, (c, 0, F - .055)); teal = ((104, 158, 142), (116, 170, 152), (96, 148, 134))
    for s in (-1, 1):
        lw = w / 2 - .012; X = lambda x: c + s * (.006 + x)
        for i in range(4): a, e = lw * i / 4 + .003, lw * (i + 1) / 4 - .003; o = np.array([[a, y0 + .02], [e, y0 + .02], [e, y1 - .01], [a, y1 - .01]]) * [s, 1]; plate(m, o[::s], .036, .008, paintwork(CLAY, teal[(i + (s > 0)) % 3], 1.22), swatch('clay', rng, .9), None, (c + s * .006, 0, F - .034), back=False)
        for y in (y0 + .16, y1 - .16): plate(m, (np.array([[.03, y - .045], [lw - .03, y - .045], [lw - .03, y + .045], [.03, y + .045]]) * [s, 1])[::s], .026, .008, paintwork(CLAY, (238, 222, 190), 1.18), swatch('clay', rng), None, (c + s * .006, 0, F - .062), back=False)
        plate(m, (np.array([[.05, y0 + .21], [.17, y0 + .21], [lw - .05, y1 - .21], [lw - .17, y1 - .21]]) * [s, 1])[::s], .022, .008, paintwork(CLAY, (238, 222, 190), 1.18), swatch('clay', rng), None, (c + s * .006, 0, F - .060), back=False)
        for y in (y0 + .16, y1 - .16): pegs(m, [((X(x), y, F - .078), (0, 0, -1)) for x in (.08, lw - .09)], .013, .9)
        hoop(m, rng, (X(.095), .80, F - .075), (0, 0, 1), .042, .011, BRASS, 14, 5)
    solid(m, shell(box((1.62, .085, .46), (0, 0, 0), (.98, .95), 0, rng, .010), .024, 24.), paintwork(CLAY, (204, 188, 168), 1.14), swatch('clay', rng, .6), None, (c, 0, F - .24))
    # the sign: a chestnut between hammer and saw
    o = np.concatenate((arc(.44, 0, .165, -90, 90, 8), arc(-.44, 0, .165, 90, 270, 8))); at = np.array([c, 1.845, F - .125]); plate(m, o, .055, .015, wood(rng, (1.14, 1.08, 1.0)), boards(rng, 1, 0, 1.9, .40), None, at); q = lambda o_, rgb, z=.040, d=.020, r=None, off=(0, 0): relief(m, rng, o_, rgb, at + [off[0], off[1], -z], d, r)
    nut = smooth_ring([(0, .100), (.052, .060), (.088, .000), (.070, -.062), (0, -.088), (-.070, -.062), (-.088, 0), (-.052, .060)], 20); q(nut, (158, 92, 60)); q(smooth_ring([(-.062, -.052), (0, -.040), (.062, -.052), (.040, -.076), (0, -.082), (-.040, -.076)], 14), (232, 196, 146), .054, .012); ball(m, at + [-.030, .024, -.052], (.016, .024, .006), tone(CLAY, 226, 168, 124), rings=3, sides=6)
    R = turn((0, 0, 1), 32); q(np.array([[-.014, -.13], [.014, -.13], [.014, .06], [-.014, .06]]), (206, 150, 96), r=R, off=(-.30, 0)); q(np.array([[-.062, .05], [.045, .05], [.062, .075], [.045, .108], [-.062, .108]]), (150, 158, 170), .046, r=R, off=(-.30, 0))
    R = turn((0, 0, 1), -20); teeth = np.array([[-.14 + .028 * i + (.014 if j else 0), -.045 + (.018 if j else 0)] for i in range(9) for j in (0, 1)]); q(np.concatenate((teeth, [[.115, .030], [-.14, .010]])), (196, 202, 210), .040, .014, R, (.29, 0)); q(smooth_ring([(.10, -.045), (.16, -.040), (.175, .0), (.155, .045), (.10, .040)], 14), (206, 150, 96), .046, .020, R, (.29, 0))
    # the hoist: a beam out of the loft, a wheel, a rope with a hook; two shutters before the loft
    y0, y1, w = 2.30, 2.92, .52; at = (c, 0, F - .015); frame(m, rng, w, y0, y1, .070, .095, (206, 146, 92), None, at, True); half = arched(w - .01, y0 + .006, y1 - .005, 12)
    for s in (-1, 1): o = half[(half[:, 0] * s) >= -1e-6]; o = np.concatenate((o, [[s * .004, y1 - .006], [s * .004, y0 + .006]])); a = np.arctan2(o[:, 1] - (y0 + y1) / 2, o[:, 0] - s * .12); o = o[np.argsort(a)]; o = o[np.linalg.norm(o - np.roll(o, 1, 0), axis=1) > .006]; plate(m, o, .030, .008, paintwork(CLAY, teal[s > 0], 1.22), swatch('clay', rng, .8), None, (c, 0, F - .030), back=False); hoop(m, rng, (c + s * .055, 2.55, F - .056), (0, 0, 1), .024, .007, BRASS, 10, 5)
    beam = np.array([c, 3.115, F - .30]); plank(m, rng, (.12, .12, .86), beam, None, 3, .018, (1.08, 1.02, .95)); e = beam + [0, -.075, -.34]; hoop(m, rng, e, (1, 0, 0), .058, .020, (206, 150, 96), 14, 6); ball(m, e, (.034, .020, .020), tone(CLAY, *BRASS), rings=3, sides=6); [limb(m, rng, [e + [s * .034, .10, 0], e + [s * .034, -.01, 0]], .010, (150, 158, 170), 5) for s in (-1, 1)]
    rope(m, [e + [0, .0, -.066], e + [0, -.30, -.068], e + [0, -.56, -.066]], .011, 5); rope(m, [e + [0, 0, .066], e + [0, -.20, .16], [c, 2.42, F - .06]], .011, 5); t = np.linspace(-.3, 3.9, 9); limb(m, rng, np.stack((np.full(9, e[0]), e[1] - .60 - .035 * np.sin(t) - .010 * t, e[2] - .066 + .035 * np.cos(t) - .03), 1), .010, (150, 158, 170), 5)
    # windows on the left and at the back
    sash(m, glass, rng, .46, .98, 1.58, W90, (c - h - .015, 0, (F + B) / 2), trim=(206, 146, 92)); sash(m, glass, rng, .46, .90, 1.50, F180, (c + .1, 0, B + .013), trim=(206, 146, 92))
    # the open shed: three posts, a tiled roof, boards behind
    a, e = WORK_SHED; z0, z1 = -1.15, 1.10; down = np.array([e[0] - a[0], e[1] - a[1], 0]); long = np.linalg.norm(down); d = unit(down); rows = 5; step = (long - .01) / rows; mid = (z0 + z1) / 2; roof = lambda x: a[1] + (e[1] - a[1]) * (x - a[0]) / (e[0] - a[0])
    for r in range(rows): tiles(m, rng, z1 - z0 + .50, 1, 8, np.array([*a, mid]) + d * r * step, (0, 0, 1), down, AMBER, (0, step), .046, .014, 1.34, r, (3.2, 5.2))
    for up, rgb, drop in ((1, ROOFBED, .010), (-1, (176, 124, 84), .045)): s, z = np.linspace(0, long - .02, 6), np.linspace(z0 - .23, z1 + .23, 9); P = np.stack(np.broadcast_arrays(a[0] + d[0] * s[:, None], a[1] + d[1] * s[:, None] - drop, z[None]), -1); loft(m, rng, P, np.broadcast_to([.4 * up, float(up), 0], P.shape), np.minimum(2, tone(CLAY, *rgb)))
    for z in (z0 - .23, z1 + .23): q = np.array([a + d[:2] * .05, e - d[:2] * .03]); q = np.concatenate((q + [0, .050], (q - [0, .125])[::-1])); plate(m, q, .060, .013, wood(rng, (1.10, 1.02, .94)), boards(rng, 3, 0, 1.9, .5), None, (0, 0, z))
    for z in (z0, z1): post(m, rng, 2.26, z, 0, roof(2.26) - .06, .13, 3); q = Mesh(); strut(q, rng, (1.10, roof(1.10) - .15, 0), (2.36, roof(2.36) - .13, 0), .11, .10, row=3); strut(q, rng, (1.90, roof(1.9) - .14, 0), (2.24, 1.02, 0), .08, .07, row=3); m.join(q, None, (0, 0, z))
    for i in range(7): x = 1.19 + i * .165; plate(m, np.array([[-.079, .04], [.079, .04], [.079, roof(x + .08) - .10], [-.079, roof(x - .08) - .10]]), .030, .008, wood(rng, (.98, .92, .86), vary=.12), boards(rng, (4, 3, 4, 5, 3, 4, 4)[i], 1), None, (x, 0, z1 - .06))
    # the bench in it: vice, plane, mallet, a board being cut, curls of shavings; tools on the wall, logs and planks
    bx, bz, by = 1.70, -.62, .56
    for i in range(3): plank(m, rng, (1.02, .070, .165), (bx, by, bz + (i - 1) * .170), None, (2, 1, 2)[i], .014, rough=.004)
    for s in (-1, 1): [plank(m, rng, (.090, by, .090), (bx + s * .41, 0, bz + k * .17), None, 4, .014) for k in (-1, 1)]; plank(m, rng, (.060, .080, .42), (bx + s * .41, .16, bz), None, 4, .012)
    plank(m, rng, (.80, .040, .36), (bx, .22, bz), None, 3, .010); plank(m, rng, (.20, .15, .06), (bx - .32, by - .08, bz - .285), None, 5, .012); limb(m, rng, [(bx - .32, by - .01, bz - .38), (bx - .32, by - .01, bz - .29)], .018, (150, 158, 170), 6); limb(m, rng, [(bx - .42, by - .01, bz - .385), (bx - .22, by - .01, bz - .385)], .011, TAN, 5)
    top = by + .070; plank(m, rng, (.78, .032, .13), (bx + .10, top, bz + .10), turn((0, 1, 0), 6), 1, .008); plank(m, rng, (.21, .055, .065), (bx + .16, top + .034, bz + .11), turn((0, 1, 0), 6), 4, .012); ball(m, (bx + .09, top + .112, bz + .115), .024, tone(CLAY, 206, 110, 84), rings=3, sides=7); limb(m, rng, [(bx + .23, top + .08, bz + .10), (bx + .25, top + .14, bz + .10)], .014, (206, 110, 84), 5)
    limb(m, rng, [(bx - .38, top + .022, bz + .02), (bx - .20, top + .022, bz - .10)], .014, TAN, 6); plank(m, rng, (.13, .070, .070), (bx - .195, top, bz - .105), turn((0, 1, 0), 125), 2, .014)
    for i in range(7): t = np.linspace(0, 5.2, 9); r = np.linspace(.030, .012, 9); o = np.array([bx + rng.uniform(-.42, .30), .010 if i > 2 else top + .034, bz + rng.uniform(-.42, -.24) if i > 2 else bz - .02 + rng.uniform(-.02, .04)]); limb(m, rng, np.stack((o[0] + r * np.cos(t), o[1] + .030 + r * np.sin(t), np.full(9, o[2]) + t * .006), 1), .0065, (246, 214, 160), 4)
    z = z1 - .085; limb(m, rng, [(1.42, 1.16, z), (1.42, .86, z)], .013, TAN, 6); plank(m, rng, (.15, .065, .05), (1.42, 1.14, z), None, 5, .012, (1.4, 1.5, 1.7)); teeth = np.array([[-.20 + .036 * i + (.018 if j else 0), -.05 + (.020 if j else 0)] for i in range(10) for j in (0, 1)]); relief(m, rng, np.concatenate((teeth, [[.17, .045], [-.20, .010]])), (206, 210, 216), (1.88, 1.10, z), .012, turn((0, 0, 1), -8)); relief(m, rng, smooth_ring([(.15, -.055), (.23, -.05), (.25, 0), (.22, .06), (.15, .05)], 14), TAN, (1.88, 1.10, z - .004), .024, turn((0, 0, 1), -8))
    from town import pole
    for i, (x, y) in enumerate(((1.30, .085), (1.48, .085), (1.66, .085), (1.39, .235), (1.57, .235))): pole(m, rng, [(x, y, .02 + .03 * (i % 2)), (x, y, .95)], .086, 9, 'bark', (1.06, 1.0, .95))
    for i in range(3): plank(m, rng, (.13, 1.42 - i * .12, .032), (1.98 + i * .10, 0, .78 - i * .05), turn((1, 0, 0), 9) @ turn((0, 0, 1), -3 + i * 2), (1, 2, 1)[i], .008)
    # left of the doors: sawn boards on two blocks, a lantern; chimney; ivy; stones
    bx, bz = c - 1.22, F - .30
    for k in (-1, 1): plank(m, rng, (.08, .08, .34), (bx + k * .24, 0, bz), None, 5, .012)
    for i in range(7): plank(m, rng, (.80 + rng.uniform(-.04, .04), .040, .135), (bx + rng.uniform(-.02, .02), .080 + .044 * (i // 2), bz + ((i % 2) - .5) * .15), turn((0, 1, 0), rng.uniform(-2, 2)), (1, 2, 0, 2, 1, 1, 0)[i], .009)
    bracket_lamp(m, rng, WORK_LAMP, F, ((112, 142, 100), (134, 164, 116)))
    cx, cz = c - .74, .55; blocks(m, rng, (.50, 1.66, .50), (cx, 2.30, cz), 8); blocks(m, rng, (.62, .14, .62), (cx, 3.94, cz), 1, ((216, 196, 170), (206, 184, 160))); pot(m, rng, (cx, 4.07, cz), .135, .24, (150, 156, 164)); [moss_pad(m, rng, np.array([cx + dx, WORK_EAVE.high(cx + dx - c) + .055, cz - .29]), (-.75, 1, -.2), .10, .95) for dx in (-.22, 0, .22)]
    climber(m, g, rng, [(c - h + .02, .10, B - .5), (c - h + .02 - .03, .8, B - .42), (c - h - .01, 1.6, B - .5)], (-1, 0, 0), .24); climber(m, g, rng, [(c - .9, .1, B + .02), (c - .75, .9, B + .02), (c - .95, 1.7, B + .02)], (0, 0, 1), .26)
    bricks(m, rng, (c - 1.18, .62, F - .012), (1, 0, 0), (0, 0, -1)); bricks(m, rng, (c + .98, 1.50, F - .012), (1, 0, 0), (0, 0, -1), ((-.09, .09), (0, .18)))
    for a_, b_, o in (((c - h, F - .02), (c - .80, F - .02), (0, -1)), ((c + .80, F - .02), (c + h, F - .02), (0, -1)), ((c - h - .02, F), (c - h - .02, B), (-1, 0)), ((c + h + .02, .4), (c + h + .02, B), (1, 0)), ((c - h, B + .02), (c + h, B + .02), (0, 1))): footing(m, rng, a_, b_, o)
    casters = m.packed()[0]; bake(m, .36, 36, shade=SHADE, foot=.14); bake(g, .24, 24, shade=lin(126, 142, 160), ground=False, only=casters); m.join(g); return m, glass


# ---- Lumi's laboratory ---------------------------------------------------------------------------------------------------------------------------------
LAB_R, LAB_H, LAB_LAMP = 1.60, 2.06, np.array([-.86, 1.40, -1.86])
NIGHT, LILAC, PLUM, STARRY = (74, 110, 172), (226, 214, 226), (150, 104, 140), (250, 206, 112)


def round_wall(m, rng, r, y0, y1, rgb, cols=48, rows=10, flare=.05):
    """A round tower: wider at the foot, plastered."""
    t = np.linspace(0, 2 * np.pi, cols + 1); y = np.linspace(y0, y1, rows + 1); k = ((y - y0) / (y1 - y0))[:, None]; R = r + flare * (1 - k) ** 2; P = np.stack((np.sin(t)[None] * R, np.broadcast_to(y[:, None], (rows + 1, cols + 1)), -np.cos(t)[None] * R), -1); out = np.stack(np.broadcast_arrays(np.sin(t)[None], .0, -np.cos(t)[None] + 0 * y[:, None]), -1); s = drift(rng, P, .9); s[:, -1] = s[:, 0]
    P = P + out * (.010 * s)[..., None]; N = normals(P, out); N[:, 0] = N[:, -1] = unit(N[:, 0] + N[:, -1]); d = drift(rng, P, .8)[..., None]; c = np.minimum(2, tone(CLAY, *rgb)) * (1 + .045 * d); foot = np.clip(1 - (P[..., 1:2] - y0) / .55, 0, 1) ** 1.6; return sheet(m, P, N, patchy(rng, P, 'clay', 1.1), np.minimum(2, c * (1 - foot * np.array([.20, .22, .22]))))


def belt(m, rng, r, y, high, thick, rgb, cols=48, name='clay', mean=CLAY):
    """A moulding round the tower."""
    t = np.linspace(0, 2 * np.pi, cols + 1); prof = [(r - .02, y - high / 2, -.3, -1), (r + thick * .8, y - high / 2, .4, -.9), (r + thick, y - high * .30, 1, -.2), (r + thick, y + high * .30, 1, .3), (r + thick * .8, y + high / 2, .5, .9), (r - .02, y + high / 2, 0, 1)]
    P = np.stack([np.stack((np.sin(t) * a, np.full(cols + 1, b), -np.cos(t) * a), 1) for a, b, _, _ in prof]); N = unit(np.stack([np.stack((np.sin(t) * a, np.full(cols + 1, b), -np.cos(t) * a), 1) for _, _, a, b in prof])); return sheet(m, P, N, patchy(rng, P, name, .8), np.minimum(2, tone(mean, *rgb) * np.array([.7, .85, 1, 1.08, 1.25, 1.15])[:, None, None]))


def round_to(a): return turn((0, 1, 0), -a)                                            # a front that stood at -z, carried a degrees round the tower towards +x


def paw(m, rng, at, s, rgb, rot=None, depth=.020):
    """A paw print, standing out: one pad, four toes."""
    pad = smooth_ring([(0, .040), (.040, .010), (.062, -.030), (.040, -.056), (0, -.046), (-.040, -.056), (-.062, -.030), (-.040, .010)], 18) * s; relief(m, rng, pad, rgb, at, depth, rot)
    for x, y, r in ((-.066, .032, .020), (-.026, .070, .022), (.026, .070, .022), (.066, .032, .020)): relief(m, rng, (arc(0, 0, r, 0, 330, 12) * [.86, 1.12] + [x, y]) * s, rgb, at, depth, rot)


@lru_cache
def lab(seed=701):
    rng = np.random.default_rng(seed); m = Mesh(); g = Mesh(); glass = Mesh(); R, H = LAB_R, LAB_H; round_wall(m, rng, R, 0, H, LILAC)
    # a ring of dressed stones for a foot; a belt; brackets under the cornice
    n = 26
    for i in range(n):
        a = 360 / n * (i + .5); f = min(a, 360 - a)
        if f < 26: continue
        q = Mesh(); w = 2 * np.pi * (R + .07) / n; high = .30 + (.05 if i % 2 else 0) + rng.uniform(-.015, .015); solid(q, shell(box((w - .010, high, .17), (0, 0, 0), (.97, .80), 0, rng, .008), .024, 24.), paintwork(CLAY, ((200, 184, 180), (188, 172, 172), (210, 196, 188))[i % 3], 1.14), swatch('clay', rng, .6)); m.join(q, round_to(a), round_to(a) @ np.array([0, 0, -R - .035]))
    belt(m, rng, R, H - .30, .075, .035, TAN); belt(m, rng, R + .10, H + .02, .16, .10, HONEYWOOD); belt(m, rng, R + .06, H + .135, .09, .07, CREAM)
    for i in range(16): a = 360 / 16 * (i + .5); q = Mesh(); plate(q, np.array([[0, 0], [.17, 0], [.17, -.055], [.055, -.23], [0, -.23]]), .080, .013, wood(rng, (1.10, 1.03, .95)), boards(rng, 3, 1), W90 @ np.diag([1., 1, 1])); m.join(q, round_to(a), round_to(a) @ np.array([0, H - .06, -R + .01]))
    # the dome: eight painted leaves between cream ribs, gold stars on the blue
    base, top, Rd, Hd = H + .16, 0, R + .055, 1.52; cols, rows = 48, 12; t = np.linspace(0, 2 * np.pi, cols + 1); s = np.linspace(0, .955, rows + 1) * np.pi / 2; bulge = lambda a: np.cos(a) ** .92; P = np.stack([np.stack((np.sin(t) * Rd * bulge(a), np.full(cols + 1, base + Hd * np.sin(a)), -np.cos(t) * Rd * bulge(a)), 1) for a in s]); out = P - [0, base - .15, 0]
    N = normals(P, out); N[:, 0] = N[:, -1] = unit(N[:, 0] + N[:, -1]); k = np.linspace(0, 1, rows + 1)[:, None, None]; low, mid_, hi = (np.minimum(2, tone(CLAY, *c)) for c in ((118, 142, 200), NIGHT, (56, 78, 146))); c = np.where(k < .5, low + (mid_ - low) * k * 2, mid_ + (hi - mid_) * (k * 2 - 1)) * (1 + .05 * drift(rng, P, .7)[..., None]); sheet(m, P, N, patchy(rng, P, 'clay', .9), np.minimum(2, c))
    at = lambda a, e, off=0.: np.array([np.sin(np.radians(a)) * (Rd * bulge(e) + off * np.cos(e)), base + Hd * np.sin(e) + off * np.sin(e), -np.cos(np.radians(a)) * (Rd * bulge(e) + off * np.cos(e))])
    for i in range(8): a = 22.5 + 45 * i; limb(m, rng, [at(a, e, .010) for e in np.linspace(0, .955, 11) * np.pi / 2], np.linspace(.052, .030, 11), CREAM, 6)
    def onto(a, e): o = unit(at(a, e, 1) - at(a, e)); x = np.array([np.cos(np.radians(a)), 0, np.sin(np.radians(a))]); return np.stack((x, np.cross(x, -o) * -1 if np.cross(x, -o)[1] < 0 else np.cross(x, -o), -o), 1)
    for a, e, z, r in ((-62, .34, .105, 10), (-30, .62, .070, -8), (-47, .92, .085, 20), (68, .30, .085, -14), (52, .66, .115, 6), (36, .30, .060, 0), (98, .50, .10, 12), (-104, .55, .11, -10), (140, .40, .10, 5), (180, .70, .12, 0), (-150, .36, .09, 14), (160, .95, .07, 0), (-82, .82, .06, 0), (84, .92, .065, 0)):
        o = star(z, .50); q = Mesh(); plate(q, o, .022, .006, paintwork(CLAY, STARRY, 1.22), swatch('clay', rng), turn((0, 0, 1), r), back=False); M = onto(a, e); M = M if np.linalg.det(M) > 0 else M @ np.diag([-1., 1, 1]); m.join(q, M, at(a, e, .006))
    # the opening of the dome with its shutters, and the great telescope looking out of it
    for s_ in (-1, 1): limb(m, rng, [at(s_ * (9.5 + 9 * (e / 1.5) ** 2), e, .016) for e in np.linspace(.04, 1.28, 9)], .040, HONEYWOOD, 6)
    e = np.linspace(.04, 1.28, 9); w = np.linspace(-1, 1, 5); P = np.stack([np.stack([at(x * (9.5 + 9 * (y / 1.5) ** 2), y, .012) for x in w]) for y in e]); sheet(m, P, unit(P - [0, base, 0]), patchy(rng, P, 'clay', .6), np.minimum(2, tone(CLAY, 44, 50, 92))); limb(m, rng, [at(x * 19, 1.28, .016) for x in w], .036, HONEYWOOD, 6)
    way = unit(np.array([0, .62, -.80])); u = np.array([1., 0, 0]); T = np.stack((way, np.cross(u, way) * 1., u), 1); T = T if np.linalg.det(T) > 0 else np.stack((way, -np.cross(u, way), u), 1); from_ = np.array([0, base + .55, -.55])
    lathe(m, rng, [[(0, .150), (.62, .165)], [(.62, .190), (.70, .190)], [(.70, .170), (1.12, .195)], [(1.12, .225), (1.24, .235)], [(1.24, .235), (1.24, .180)], [(1.24, .180), (1.16, .165)]], [(236, 222, 200), BRASS, (96, 130, 188), BRASS, (250, 214, 130), (120, 96, 76)], 18, T, from_); pane(glass, from_ + way * 1.165, way, .168)
    for x in (.18, 1.05): hoop(m, rng, from_ + way * x, way, .172 if x < .5 else .196, .014, BRASS, 18, 5)
    limb(m, rng, [from_ + way * .30 + [.0, .215, .165], from_ + way * .84 + [0, .215, .165]], .036, (96, 130, 188), 8); [limb(m, rng, [from_ + way * x + unit(np.array([0, .80, .62])) * .13, from_ + way * x + [0, .215, .165]], .014, BRASS, 5) for x in (.38, .76)]
    # a small planet with its ring on top
    y = base + Hd * np.sin(.955 * np.pi / 2); lathe(m, rng, [[(0, .185), (.05, .190), (.085, .150)], [(.085, .070), (.20, .050), (.26, .060)]], [CREAM, BRASS], 14, turn((0, 0, 1), 90), (0, y - .035, 0)); ball(m, (0, y + .355, 0), .135, np.minimum(2, tone(CLAY, 238, 168, 140)), rings=6, sides=12, dark=.66); ring = turn((0, 0, 1), 18) @ turn((1, 0, 0), 10) @ np.array([0, 1., 0]); hoop(m, rng, (0, y + .355, 0), ring, .225, .019, (250, 212, 124), 24, 5); q = Mesh(); plate(q, star(.070, .52), .030, .008, paintwork(CLAY, STARRY), swatch('clay', rng)); m.join(q, None, (0, y + .575, 0)); limb(m, rng, [(0, y + .47, 0), (0, y + .54, 0)], .012, BRASS, 5)
    # the porch: a deep arch, two leaves with paw prints, a round step
    w, y0, y1 = 1.02, .20, 1.50; z = -R + .02; frame(m, rng, w, y0, y1, .150, .34, (214, 202, 200), None, (0, 0, z - .03), n=13); frame(m, rng, w + .02, y0, y1 + .01, .062, .40, CREAM, None, (0, 0, z - .03), n=13); d = arched(w - .01, y0 + .01, y1 - .006, 14); plate(m, d, .030, .005, paintwork(CLAY, (92, 64, 88)), swatch('clay', rng), None, (0, 0, z - .06), back=False)
    for s in (-1, 1):
        o = d[(d[:, 0] * s) >= -1e-6]; o = np.concatenate((o, [[s * .005, y1 - .007], [s * .005, y0 + .01]])); a = np.arctan2(o[:, 1] - .80, o[:, 0] - s * .25); o = o[np.argsort(a)]; o = o[np.linalg.norm(o - np.roll(o, 1, 0), axis=1) > .006]; plate(m, o, .046, .011, paintwork(CLAY, PLUM, 1.22), swatch('clay', rng, .9), None, (0, 0, z - .085), back=False)
        relief(m, rng, np.array([[.060, .30], [.42, .30], [.42, .62], [.060, .62]][::s]) * [s, 1], (170, 122, 158), (0, 0, z - .112), .018); paw(m, rng, np.array([s * .245, .98, z - .114]), 1.25, (248, 222, 190)); ball(m, (s * .055, .78, z - .125), .032, tone(CLAY, 236, 178, 92) * 1.1, rings=4, sides=9)
    up = turn((0, 0, 1), 90)
    for r, y, h_, off in ((1.02, 0, .10, -.12), (.80, .10, .10, -.08)): lathe(m, rng, [[(0, r), (h_ - .02, r - .004), (h_, r - .025)], [(h_, r - .025), (h_ + .001, .02)]], (206, 192, 188), 30, up, (0, y, -R + off))
    # the sign over the arch: an oval with a paw between two stars
    at_ = np.array([0, 1.90, z - .20]); t = np.linspace(0, 2 * np.pi, 25)[:-1]; o = np.stack((np.cos(t) * .50, np.sin(t) * .195), 1); plate(m, o, .060, .017, wood(rng, (1.14, 1.08, 1.0)), boards(rng, 1, 0, 1.9, .42), None, at_); relief(m, rng, o * [.88, .80], (96, 124, 180), at_ + [0, 0, -.034], .020); paw(m, rng, at_ + [0, -.008, -.050], 1.18, CREAM, None, .024); [relief(m, rng, star(.052, .52) + [s * .27, 0], STARRY, at_ + [0, 0, -.048], .018) for s in (-1, 1)]; [limb(m, rng, [at_ + [s * .30, .16, .02], at_ + [s * .30, .13, .20]], .015, BRASS, 5) for s in (-1, 1)]
    # round the tower: arched windows with flower boxes
    for a, box_ in ((-58, 1), (58, 1), (118, 0), (180, 1), (-118, 0)):
        M = round_to(a); p = M @ np.array([0, 0, -R + .004]); sash(m, glass, rng, .46, .92, 1.52, M, p, trim=CREAM)
        if box_: flowerbox(m, g, rng, .62, M @ np.array([0, .735, -R - .100]), M, ((3, 0), (1, 1), (3, 2)), (150, 118, 150))
    # books and a bowl on the step, a telescope on its three legs, a lantern, ivy
    bx, bz = -.78, -R - .42
    for i, (w_, d_, c_) in enumerate((((.30), .22, (110, 144, 190)), (.27, .20, (226, 180, 96)), (.25, .19, (196, 104, 116)))): Ry = turn((0, 1, 0), (8, -10, 16)[i]); plank(m, rng, (w_, .050, d_), (bx, .10 + .054 * i, bz), Ry, 0, .008, (1.12, 1.12, 1.08)); [solid(m, shell(box((w_ + .02, .012, d_ + .02), (0, 0, 0)), .004), paintwork(CLAY, c_, 1.2), swatch('clay', rng), Ry, (bx, .095 + .054 * i + k * .046, bz)) for k in (0, 1)]
    pot(m, rng, (.62, .10, -R - .62), .110, .115, (238, 206, 150)); [ball(m, (.62 + dx, .215, -R - .62 + dz), .034, tone(CLAY, 176, 112, 82), rings=3, sides=6) for dx, dz in ((-.035, .02), (.035, .01), (0, -.035))]
    c0 = np.array([1.36, .93, -R - .16]); f = np.array([1.36, 0, -R - .16]); [limb(m, rng, [c0, f + [np.sin(a) * .27, 0, np.cos(a) * .27]], [.024, .018], TAN, 6) for a in (.4, 2.5, 4.6)]; ball(m, c0, .048, tone(CLAY, *BRASS), rings=3, sides=8); way = unit(np.array([.30, .46, -.82])); a = unit(np.cross(way, UP)); T = np.stack((way, np.cross(a, way), a), 1); T = T if np.linalg.det(T) > 0 else np.stack((way, np.cross(a, way), -a), 1); lathe(m, rng, [[(-.32, .036), (-.24, .040)], [(-.24, .054), (.06, .058)], [(.06, .072), (.10, .072)], [(.10, .068), (.34, .076)], [(.34, .092), (.41, .096)], [(.41, .096), (.41, .070)]], [BRASS, (96, 130, 188), BRASS, (236, 222, 200), BRASS, (250, 214, 130)], 14, T, c0 + UP * .055); pane(glass, c0 + UP * .055 + way * .395, way, .072)
    q = Mesh(); bracket_lamp(q, rng, np.array([0, LAB_LAMP[1], -R - .34]), -R - .01, ((96, 124, 180), (118, 148, 200))); M = round_to(-31); m.join(q, M)
    for a0, y_, bend in ((-88, 2.0, 7), (-96, 1.5, -6), (88, 1.7, 6), (150, 2.0, 5)): climber(m, g, rng, [(np.sin(np.radians(a0 + bend * np.sin(y * 2.2))) * (R + .02), y, -np.cos(np.radians(a0 + bend * np.sin(y * 2.2))) * (R + .02)) for y in np.linspace(.12, y_, 6)], (np.sin(np.radians(a0)), 0, -np.cos(np.radians(a0))), .24)
    casters = m.packed()[0]; bake(m, .36, 36, shade=lin(146, 134, 152), foot=.14); bake(g, .24, 24, shade=lin(126, 142, 160), ground=False, only=casters); m.join(g); return m, glass


# ---- the wishing fountain of the plaza -----------------------------------------------------------------------------------------------------------------
FOUNT_R, FOUNT_WATER = .950, .468                                                    # the inside of the basin; where WaterDisc draws the water


def fountain(seed=801):
    """A round basin of dressed stones with a rolled lip, a stone flower in the middle that carries the jet, coins on the floor."""
    rng = np.random.default_rng(seed); m = Mesh(); g = Mesh(); cream = ((214, 200, 186), (202, 188, 178), (224, 210, 194), (194, 184, 180)); up = turn((0, 0, 1), 90)
    def ring(n, r0, r1, y0, y1, shift, rgb, bevel, gap=.010, vary=.006, lean=1.):
        for i in range(n):
            a = 360 / n * (i + shift) + rng.uniform(-.6, .6); w = 2 * np.pi * r1 / n - gap; d = r1 - r0; q = Mesh(); solid(q, shell(box((w, y1 - y0 + rng.uniform(-vary, vary), d), (0, 0, 0), (lean, 1.), 0, rng, .006), bevel, 24.), paintwork(CLAY, rgb[int(rng.integers(len(rgb)))], 1.16), swatch('clay', rng, .7)); R = turn((0, 1, 0), -a); m.join(q, R, R @ np.array([0, y0, -(r0 + r1) / 2 + rng.uniform(-.005, .005)]))
    ring(20, 1.10, 1.42, -.05, .035, .0, ((196, 190, 186), (184, 178, 178), (206, 198, 190)), .016, .018); ring(24, 1.43, 1.72, -.05, .022, .5, ((186, 182, 180), (176, 172, 174), (198, 190, 184)), .014, .020)
    ring(15, .955, 1.090, -.02, .225, .0, cream, .022); ring(15, .955, 1.075, .220, .440, .5, cream, .022); ring(15, .900, 1.135, .432, .548, .2, ((218, 202, 184), (208, 192, 176), (226, 210, 190)), .034, .009, .003)
    # the inside: walls and floor of blue-green tiles
    t = np.linspace(0, 2 * np.pi, 37); c = np.stack((np.sin(t), 0 * t, -np.cos(t)), 1); ys = np.linspace(.27, .50, 5); P = np.stack([c * .944 + UP * y for y in ys]); sheet(m, P, np.broadcast_to(-c, P.shape), patchy(rng, P, 'clay', .6), np.minimum(2, tone(CLAY, 150, 190, 186)) * np.linspace(.72, 1.1, 5)[:, None, None]); P = np.stack([c * r + UP * .27 for r in np.linspace(.02, .955, 7)]); sheet(m, P, np.broadcast_to(UP, P.shape), patchy(rng, P, 'clay', .6), np.minimum(2, tone(CLAY, 168, 206, 196) * np.array([1, 1, 1.04, 1.06, 1.02, .92, .76])[:, None, None]))
    for i in range(13): a, r = rng.uniform(0, 6.28), rng.uniform(.30, .82); lathe(m, rng, [[(0, .030), (.010, .030)], [(.010, .030), (.0105, .004)]], (246, 200, 96), 9, up, (np.cos(a) * r, .272, np.sin(a) * r))
    # the flower: a turned stem, eight petals opening round a brass mouth
    lathe(m, rng, [[(0, .200), (.05, .200), (.08, .150)], [(.08, .150), (.16, .088), (.24, .100)]], cream[2], 18, up, (0, .27, 0))
    for k, (n, r_, h_, tilt, rgb) in enumerate(((8, .080, .150, 34, (244, 226, 206)), (8, .060, .130, 14, (238, 206, 190)))):
        for i in range(n):
            a = 360 / n * (i + .5 * k); w = .105 - .02 * k; o = np.array([[-w * .30, 0], [w * .30, 0], [w * .56, h_ * .45], [w * .42, h_ * .82], [0, h_], [-w * .42, h_ * .82], [-w * .56, h_ * .45]]); q = Mesh(); plate(q, smooth_ring([tuple(x) for x in o], 14), .024, .008, paintwork(CLAY, rgb, 1.2), swatch('clay', rng), turn((1, 0, 0), -tilt)); q2 = q; R = turn((0, 1, 0), -a); m.join(q2, R, R @ np.array([0, .475, -r_]))
    lathe(m, rng, [[(0, .058), (.075, .050), (.100, .058)], [(.100, .058), (.100, .030)]], BRASS, 12, up, (0, .478, 0))
    # stars let into every third stone, moss and flowers where the feet do not go
    for i in range(5): a = 72 * i + 12; R = turn((0, 1, 0), -a); relief(m, rng, star(.062, .50), STARRY, R @ np.array([0, .335, -1.079]), .020, R)
    for a in (28, 131, 208, 305): R = turn((0, 1, 0), -a); moss_pad(m, rng, R @ np.array([0, .545, -1.03]), UP, .10); moss_pad(m, rng, R @ np.array([.12, .10, -1.09]), R @ np.array([0, .3, -1.]), .09)
    for a, cs in ((20, ((1, 0), (1, 1))), (118, ((0, 0), (1, 0))), (196, ((1, 1), (3, 2))), (290, ((0, 0), (2, 2)))):
        for j in range(7): b = np.radians(a + rng.uniform(-13, 13)); o = np.array([np.sin(b), 0, -np.cos(b)]); cc = cs[j % 2] if j > 2 else (1, 3); h_ = rng.uniform(.15, .24); card(g, cell('blooms', *cc), (h_ * aspect('blooms', *cc), h_), o * rng.uniform(1.10, 1.16) + UP * .02, unit(o + [0, 0, -.5]), unit(UP + o * .4), lin(255, 250, 240) * 1.15, (.03, .5), 0, 1, normal=unit(o + UP), foot=lin(180, 200, 170), pivot=(.5, .04))
    casters = m.packed()[0]; bake(m, .24, 36, shade=lin(150, 142, 158), foot=.08); bake(g, .20, 20, shade=lin(126, 142, 160), ground=False, only=casters); m.join(g); return m


def chime_arm(seed=811):
    """The arm on the town's lamp posts that carries a wind chime: a beam to -x with a brace and a brass hook at (-.34, 0, 0)."""
    rng = np.random.default_rng(seed); m = Mesh(); plank(m, rng, (.44, .050, .044), (-.20, .010, 0), None, 4, .012, (1.04, 1.0, .95)); plate(m, np.array([[-.03, -.17], [-.055, -.17], [-.225, .014], [-.185, .014]]), .032, .008, wood(rng, (1.0, .96, .92)), boards(rng, 5, 0)); ball(m, (-.42, .036, 0), (.030, .034, .032), tone(CLAY, *BRASS), rings=3, sides=8); lashing(m, rng, (0, .035, 0), (0, 1, 0), .063, 3, .015); hoop(m, rng, (-.34, -.005, 0), (0, 0, 1), .018, .006, BRASS, 10, 4); return bake(m, .20, 30, ground=False)


PIECES = dict(fountain_0=fountain, chime_arm=chime_arm, lab_0=lambda: lab()[0], lab_glass=lambda: lab()[1], workshop_0=lambda: workshop()[0], workshop_glass=lambda: workshop()[1], shop_0=lambda: shop()[0], shop_glass=lambda: shop()[1], cottage_0=cottage_solid, cottage_glass=cottage_glass, cottage_door=door, cottage_pane=door_glass, cottage_tub=lambda: tub(421, ((1, 2), (1, 2), (0, 0)), .30, .36))

if __name__ == '__main__':
    import os
    folder = Path(os.environ['KIT_OUT']) if os.environ.get('KIT_OUT') else None
    for name in sys.argv[1:] or PIECES: write(name, PIECES[name](), *([folder] if folder else []))
