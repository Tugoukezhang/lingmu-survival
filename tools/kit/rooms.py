"""python -B tools/kit/rooms.py [name ...]: the inside of the cottage. room_*: what belongs to the house and hangs on or stands in its walls (a hearth, curtains,
a shelf of jars, the bed, the night table, the great braided rug, the flower bed by the step). furn_*: what the player buys and sets down. Honey-coloured oak,
cream, coral and sage; nothing glossy. Every piece faces -z and stands on y = 0; the bed lies along x with its head at -x."""
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from camp import SKY, drape, hem, normals, sheet, stitches
from harbour import hoop, lathe as _lathe, limb, patchy
from houses import arched, bricks, climber, drift, footing, pot, relief
from kit import Mesh, bake, box as _box, lin, shell, solid, tone, turn, unit, write, euler
from stones import blades
from timber import UP, bloom, wood
from town import BRASS, CLAY, CLOTH, CREAM, HONEY, LEAFY, ROSE, apple, arc, ball, boards, cloud, paintwork, pegs, pillow, plank as _plank, plate, pole, rope, star, stone, swatch

OAK = (1.12, 1.05, .95); SAGE, CORAL = (150, 178, 132), (226, 126, 104); WARM = lin(168, 136, 122); X = turn((0, 1, 0), 90)
upright = turn((0, 0, 1), 90)


def box(size, at=(0, 0, 0), taper=(1, 1)): return _box(size, (at[0], at[1] - size[1] / 2, at[2]), taper)               # here a block hangs on its middle


def plank(m, rng, size, at, rot=None, row=2, bevel=.012, tint=OAK, rough=.003):
    down = np.array([0, -size[1] / 2, 0]); return _plank(m, rng, size, np.asarray(at, float) + (down if rot is None else rot @ down), rot, row, bevel, tint, rough)


def lathe(m, rng, parts, *rest):
    """A step between two parts is closed by a flat ring."""
    out = [list(parts[0])]
    for a, b in zip(parts, parts[1:]): out.append(([a[-1]] if a[-1] != b[0] else []) + list(b))
    return _lathe(m, rng, out, *rest)


def finish(m, reach=.30, count=34, foot=.10): return bake(m, reach, count, shade=WARM, foot=foot)
def cloth(rgb): return np.minimum(2, tone(CLOTH, *rgb))
def board(m, rng, outline, thick, at, rot=None, row=2, along=0, tint=OAK, bevel=.013): plate(m, np.asarray(outline, float), thick, bevel, wood(rng, tint), boards(rng, row, along), rot, at)


def turned_leg(m, rng, x, z, high, r=.045, tint=OAK):
    """A fat leg from the lathe: a foot, a belly, a collar, a square head."""
    lathe(m, rng, [[(0, r * .62), (.03, r * .82), (.06, r * .60)], [(.06, r * .60), (high * .30, r * .98), (high * .52, r * .80), (high * .62, r * .62)], [(high * .62, r * .92), (high * .66, r * .92)]], (222, 172, 116), 10, upright, (x, 0, z)); plank(m, rng, (r * 1.9, high * .35, r * 1.9), (x, high * .825, z), None, 2, .012, tint)


def book(m, rng, at, size, rgb, rot=None):
    q = Mesh(); w, h, d = size; solid(q, shell(box((w, h, d), (0, 0, 0)), .008), paintwork(CLAY, rgb, 1.20), swatch('clay', rng)); solid(q, shell(box((w * .82, h * .95, d * .96), (0, 0, d * .035)), .003), paintwork(CLOTH, (252, 244, 224), 1.05), swatch('cloth', rng))
    for y in (-.28, .28): solid(q, shell(box((w * 1.04, h * .045, d * .2), (0, h * y, -d * .42)), .002), paintwork(CLAY, BRASS), swatch('clay', rng))
    m.join(q, rot, at)


def shelfful(m, g, rng, x0, x1, y, z, high=.26):
    """Books, some leaning, on a shelf from x0 to x1."""
    x = x0; k = int(rng.integers(6)); colours = (CORAL, SAGE, (120, 156, 190), (240, 206, 130), (188, 138, 160), (246, 228, 196))
    while x < x1 - .05:
        w = rng.uniform(.040, .068); h = high * rng.uniform(.74, 1.); lean = 0 if x + .14 < x1 else -13; book(m, rng, (x + w / 2 + (.02 if lean else 0), y + h / 2, z), (w, h, .17), colours[k % 6], turn((0, 0, 1), -lean)); x += w + .004; k += 1


def table(seed=1101):
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh(); W, D, H = 1.62, .78, .74
    for x in (-.68, .68):
        for z in (-.27, .27): turned_leg(m, rng, x, z, H - .05, .056)
    for s in (-1, 1): board(m, rng, [[-.63, 0], [-.40, 0], [-.30, .035], [.30, .035], [.40, 0], [.63, 0], [.63, .115], [-.63, .115]], .034, (0, H - .165, s * .285), None, 3)
    for x in (-.69, .69): plank(m, rng, (.034, .105, .46), (x, H - .105, 0), None, 3, .008, OAK)
    for i, z in enumerate((-.29, -.097, .097, .29)): plank(m, rng, (W, .050, .190), (rng.uniform(-.006, .006), H - .022, z), None, (1, 2, 1, 2)[i], .015, OAK, .003)
    # a runner that hangs over both ends
    t = np.array([-1.16, -1.06, -1.0, -.98, -.5, 0, .5, .98, 1.0, 1.06, 1.16]); a = np.linspace(-1, 1, 7); P = np.array([[[np.clip(u, -1, 1) * (W / 2 + .012) + np.sign(u) * .012 * (abs(u) > 1), H + .010 - max(0, abs(u) - 1.) * 1.35 + .006 * np.sin(u * 9) * (abs(u) > 1), v * .165 + .008 * np.sin(u * 11 + v)] for v in a] for u in t]); base = np.broadcast_to(cloth(CREAM), P.shape).copy(); base[:, [0, 1, 5, 6]] = cloth(CORAL); drape(m, rng, P, np.where(np.abs(t)[:, None, None] > 1.01, np.sign(t)[:, None, None] * np.array([1., .2, 0]), UP), base, None, .007, .7, .10)
    # a jug of flowers, a cup, an open notebook
    lathe(m, rng, [[(0, .050), (.03, .072), (.085, .078), (.135, .050), (.170, .056)], [(.170, .050), (.150, .040)]], (232, 240, 236), 16, upright, (.10, H + .012, .02)); hoop(m, rng, (.10, H + .10, .02), UP, .0775, .006, SKY, 18, 4)
    for i in range(9): e = np.radians(i * 137.5); o = np.array([np.cos(e), 0, np.sin(e)]) * (.02 + .010 * i); bloom(g, rng, np.array([.10, H + .20 + .035 * (i % 3), .02]) + o, unit(UP + o * 6), (.12, .15)[i % 2], ((1, 0), (2, 1), (0, 0), (1, 1))[i % 4], 1.)
    for i in range(6): e = np.radians(60 * i + 20); o = np.array([np.cos(e), .5, np.sin(e)]); bloom(g, rng, np.array([.10, H + .19, .02]) + o * .05, unit(o), .16, (0, 3), .85)
    lathe(m, rng, [[(0, .028), (.012, .040), (.062, .046)], [(.062, .040), (.050, .036), (.049, .001)]], [(250, 226, 172), (150, 96, 66)], 14, upright, (.50, H + .008, -.14)); hoop(m, rng, (.555, H + .042, -.14), (0, 0, 1), .020, .007, (250, 226, 172), 10, 5)
    for s in (-1, 1): solid(m, shell(box((.135, .014, .19), (s * .070 - .48, H + .017, -.08), (1, 1)), .005), paintwork(CLOTH, (254, 246, 226), 1.08), swatch('cloth', rng), turn((0, 1, 0), 8))
    m = finish(m); bake(g, .1, 8, ground=False); m.join(g); return m


def chair(seed=1111):
    rng = np.random.default_rng(seed); m = Mesh()
    for x in (-.19, .19): turned_leg(m, rng, x, -.17, .40, .040)
    for x in (-.19, .19): limb(m, rng, [(x, 0, .20), (x, .40, .185), (x * 1.02, .66, .215), (x * 1.04, .90, .265)], [.030, .034, .031, .026], (222, 172, 116), 9); ball(m, (x * 1.04, .925, .268), .036, tone(CLAY, 226, 178, 122), rings=4, sides=9)
    board(m, rng, np.concatenate((arc(-.18, -.16, .06, 180, 270, 4), arc(.18, -.16, .06, 270, 360, 4), arc(.16, .17, .05, 0, 90, 4), arc(-.16, .17, .05, 90, 180, 4))), .045, (0, .415, .0), turn((1, 0, 0), 90), 1)
    for y, z, h in ((.60, .205, .085), (.80, .243, .150)):
        o = cloud(.37, h, [(0, h * .75, h * .55)]) if h > .1 else [[-.185, -h / 2], [.185, -h / 2], [.185, h / 2], [-.185, h / 2]]; board(m, rng, o, .030, (0, y, z), turn((1, 0, 0), 10), 2)
    relief(m, rng, star(.036, .55), CREAM, (0, .853, .230), .014, turn((1, 0, 0), 10))
    for z in (-.17, .19): plank(m, rng, (.36, .034, .028), (0, .16, z), None, 3, .008, OAK)
    pillow(m, rng, np.array([0, .475, -.005]), (.40, .095, .37), CORAL, None, CREAM); return finish(m)


def lamp(seed=1121):
    """Two pieces: the stand, and the shade of pleated cloth, which lights up."""
    rng = np.random.default_rng(seed); m, s = Mesh(), Mesh(); lathe(m, rng, [[(0, .19), (.022, .195), (.045, .165)], [(.045, .120), (.075, .105), (.10, .050)], [(.10, .040), (.30, .030), (.52, .036), (.56, .050), (.60, .034)], [(.60, .030), (.95, .024), (1.12, .024)], [(1.12, .040), (1.15, .040)]], [(206, 154, 102), (230, 184, 128), (222, 172, 116), (222, 172, 116), BRASS], 16, upright)
    n = 48; t = np.linspace(0, 2 * np.pi, n + 1); rows = np.array([(1.12, .270), (1.135, .268), (1.24, .232), (1.36, .186), (1.45, .150), (1.462, .150)]); P = np.stack([np.stack((np.cos(t) * r * (1 + .022 * np.cos(12 * t)), np.full(n + 1, y) - .016 * np.abs(np.sin(6 * t)) * (i < 2), np.sin(t) * r * (1 + .022 * np.cos(12 * t))), 1) for i, (y, r) in enumerate(rows)]); out = P * [1, 0, 1] + UP * .06; c = np.broadcast_to(cloth((255, 232, 178)), P.shape).copy(); c *= (1 + .10 * np.cos(12 * t))[None, :, None]; c[:2] = cloth(CORAL); drape(s, rng, P, out, c, (255, 238, 196), .006, .7, .06)
    ball(m, (0, 1.485, 0), .026, tone(CLAY, *BRASS), rings=3, sides=8)
    for i in range(12): a = np.radians(30 * i); ball(m, (np.cos(a) * .272, 1.092, np.sin(a) * .272), .014, tone(CLAY, 250, 214, 140), rings=3, sides=6)
    rope(m, np.array([[.13, 1.14, -.05], [.135, 1.02, -.055], [.13, .93, -.05]]), .005, 4); ball(m, (.13, .915, -.05), .017, tone(CLAY, *CORAL), rings=3, sides=7); return finish(m), bake(s, .2, 14, shade=WARM, ground=False)


def shelf(seed=1131):
    """A low bookcase with a cloud-shaped back, two tiles wide."""
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh(); W, D, H = 1.72, .36, 1.26
    for s in (-1, 1): board(m, rng, [[-D / 2, .05], [D / 2, .05], [D / 2, H], [-D / 2 + .05, H], [-D / 2, H - .06]], .050, (s * W / 2, 0, 0), X, 2, 1); [ball(m, (s * (W / 2 - .01), .028, z), .036, tone(CLAY, 200, 148, 98), rings=3, sides=8) for z in (-.14, .14)]
    for i in range(9): plank(m, rng, (.182, H - .06, .022), (-W / 2 + .115 + .187 * i, .05 + (H - .06) / 2, D / 2 - .016), None, (1, 0, 1, 2)[i % 4], .006, (1.05, 1.02, .96))
    board(m, rng, cloud(W * .96, .12, [(0, .13, .12), (-.22, .09, .09), (.22, .09, .09)]), .034, (0, H + .01, D / 2 - .03), None, 1); relief(m, rng, star(.055, .55), HONEY, (0, H + .145, D / 2 - .052), .018)
    for y in (.10, .48, .86, H): plank(m, rng, (W + (.06 if y in (.10, H) else -.05), .042, D - .01), (0, y, -.004), None, 2, .010, OAK)
    plank(m, rng, (.034, .36, D - .05), (.18, .29, 0), None, 2, .008, OAK); plank(m, rng, (.034, .36, D - .05), (-.22, .67, 0), None, 2, .008, OAK)
    shelfful(m, g, rng, -.80, -.27, .50, -.02); shelfful(m, g, rng, .22, .60, .12, -.02); shelfful(m, g, rng, -.12, .30, .88, -.02, .25)
    for x, rgb in ((-.62, (226, 206, 180)), (-.18, (196, 214, 200))):                                                   # baskets below
        lathe(m, rng, [[(0, .11), (.02, .125), (.17, .140)], [(.17, .150), (.195, .150)], [(.195, .120), (.10, .110)]], [(222, 184, 128), (200, 152, 98), (150, 112, 76)], 14, upright, (x, .122, -.01)); pillow(m, rng, np.array([x, .315, -.01]), (.24, .10, .22), rgb)
    pot(m, rng, (.62, .50, -.02), .085, .15, (236, 214, 190)); [bloom(g, rng, np.array([.62 + .05 * np.cos(i * 1.05), .67 + .02 * (i % 2), -.02 + .05 * np.sin(i * 1.05)]), unit(np.array([np.cos(i * 1.05), .9, np.sin(i * 1.05)])), .17, (0, 3), .95) for i in range(6)]
    for i, rgb in enumerate(((236, 176, 96), (208, 104, 92), (150, 176, 106))): lathe(m, rng, [[(0, .050), (.012, .060), (.12, .060), (.145, .044)], [(.145, .050), (.175, .050), (.178, .001)]], [rgb, (238, 220, 190)], 12, upright, (-.06 + .14 * i, .50, -.02))
    lathe(m, rng, [[(0, .055), (.05, .075), (.12, .040), (.16, .046)]], SKY, 14, upright, (-.66, .88, -.02)); [bloom(g, rng, np.array([-.66 + .03 * k, 1.09 + .03 * abs(k), -.02]), unit(np.array([k * .4, 1, -.6])), .11, (1, 0), 1.) for k in (-1, 0, 1)]
    hoop(m, rng, (.58, .985, -.02), (0, 0, 1), .078, .014, BRASS, 18, 6); ball(m, (.58, .985, -.02), .062, tone(CLAY, 140, 190, 206), rings=5, sides=12); lathe(m, rng, [[(0, .055), (.018, .040), (.03, .012)]], BRASS, 12, upright, (.58, .88, -.02))
    m = finish(m, .24); bake(g, .1, 8, ground=False); m.join(g); return m


def plant(seed=1141):
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh(); pot(m, rng, (0, 0, 0), .20, .30, CORAL); hoop(m, rng, (0, .17, 0), UP, .197, .012, CREAM, 24, 5); lathe(m, rng, [[(.262, .165), (.275, .10), (.285, .001)]], (120, 88, 70), 16, upright)
    for i, (a, high, lean) in enumerate(((10, .62, .10), (130, .52, .16), (250, .70, .08), (320, .44, .20), (70, .40, .22), (190, .36, .22))):
        d = np.array([np.cos(np.radians(a)), 0, np.sin(np.radians(a))]); tip = d * lean + UP * high; limb(m, rng, [(d * .03 + UP * .27), d * lean * .55 + UP * (.27 + (high - .27) * .6), tip], [.012, .010, .007], (134, 158, 92), 5)
        for k in range(5): e = np.radians(a + 72 * k); o = np.array([np.cos(e), .55 + .3 * (k % 2), np.sin(e)]); bloom(g, rng, tip + o * .035, unit(o), rng.uniform(.22, .27), (0, 3), rng.uniform(.86, 1.08))
    m = finish(m); bake(g, .16, 14, ground=False); m.join(g); return m


def petbed(seed=1151):
    rng = np.random.default_rng(seed); m = Mesh(); n = 57; t = np.linspace(0, 2 * np.pi, n); wide = np.array([.74, 0, .38])
    for i, y in enumerate((.045, .105, .165, .222)):                                                                    # rolls of straw rope, the front one lower
        for j in range(1): path = np.stack((np.cos(t) * wide[0] * (1 + .035 * i), np.full(n, y) - .045 * (i / 3) ** 2 * np.exp(-((np.sin(t) + 1) / .35) ** 2) * 2, np.sin(t) * wide[2] * (1 + .05 * i)), 1); limb(m, rng, path, np.full(n, .042), (226, 188, 130) if i % 2 else (208, 164, 106), 7, close=False)
    for i in range(28): a = i * 2 * np.pi / 28; p = np.array([np.cos(a) * .80, 0, np.sin(a) * .425]); limb(m, rng, [p + UP * .03, p * 1.03 + UP * .13, p * 1.015 + UP * (.235 - .08 * (np.sin(a) < -.6))], [.011, .012, .010], (188, 140, 92), 4)
    q = np.linspace(0, 2 * np.pi, 29); k = np.linspace(.02, 1, 4)[:, None]; P = np.stack((np.cos(q) * .73 * k, .115 + 0 * q * k, np.sin(q) * .375 * k), -1); sheet(m, P, np.broadcast_to(UP, P.shape), patchy(rng, P, 'cloth', .8), np.broadcast_to(cloth((236, 214, 178)), P.shape))
    a = np.linspace(-1, 1, 15); U, V = np.meshgrid(a, a, indexing='ij'); q = np.stack((U * np.sqrt(1 - V * V / 2) * .735, .13 + .10 * (1 - (U * U + V * V) / 2) ** .5 + .012 * np.sin(U * 9) * np.sin(V * 7), V * np.sqrt(1 - U * U / 2) * .385), -1); drape(m, rng, q, UP, CREAM, None, .008, .6, .16)
    pillow(m, rng, np.array([-.42, .262, .03]), (.34, .13, .30), SKY, euler(0, 12, 10), CREAM)
    for k, (x, z) in enumerate(((.10, -.06), (.36, .08))): q = Mesh(); relief(q, rng, star(.055, .6), (HONEY, CORAL)[k], (0, 0, 0), .010); m.join(q, turn((1, 0, 0), 90) @ np.eye(3), (x, .240 - .02 * k, z))
    return finish(m)


def horse(seed=1161):
    """Side on: the head looks to +x. Two cheeks of cream board, a coral saddle, rockers."""
    rng = np.random.default_rng(seed); m = Mesh(); coat = paintwork(CLAY, (250, 234, 206), 1.14); body = np.array([[-.30, .30], [-.24, .27], [.16, .27], [.24, .32], [.27, .46], [.30, .56], [.40, .54], [.455, .58], [.45, .655], [.36, .735], [.31, .80], [.27, .755], [.18, .72], [.10, .58], [.02, .515], [-.16, .52], [-.27, .53], [-.335, .46]])
    plate(m, body, .17, .030, coat, swatch('clay', rng, .9)); 
    for s in (-1, 1):
        for x, k in ((-.22, -14), (.18, 14)): board(m, rng, [[-.040, -.20], [.040, -.20], [.056, .12], [-.056, .12]], .046, (x + np.sin(np.radians(k)) * .10, .25, s * .105), turn((0, 0, 1), k), 1)
        r = np.radians(np.linspace(-46, 46, 11)); up = np.concatenate((np.stack((np.sin(r) * .68, .70 - np.cos(r) * .68), 1), np.stack((np.sin(r[::-1]) * .62, .705 - np.cos(r[::-1]) * .62), 1))); plate(m, up, .044, .010, paintwork(CLAY, CORAL, 1.2), swatch('clay', rng), None, (0, 0, s * .125)); ball(m, (.355, .665, s * .083), (.017, .021, .010), tone(CLAY, 74, 54, 50), rings=3, sides=8)
        ball(m, (.40, .605, s * .080), (.030, .022, .008), tone(CLAY, 246, 178, 158), rings=3, sides=8)
    for x in (-.36, .36): plank(m, rng, (.060, .030, .30), (x, .125 + .002, 0), None, 2, .008, OAK)
    seat = np.linspace(-1, 1, 9); g_ = np.array([[[-.06 + .13 * u, .535 + .030 * u * u - .12 * max(0, abs(v) - .5), v * .125 * (1 if abs(v) < .55 else 1.02)] for v in seat] for u in np.linspace(-1, 1, 7)]); drape(m, rng, g_, UP, CORAL, None, .012, .6, .1); lathe(m, rng, [[(-.18, .012), (-.17, .020), (.17, .020), (.18, .012)]], (222, 172, 116), 9, X, (.235, .655, 0))
    for s in (-1, 1): ball(m, (.300, .815, s * .050), (.024, .055, .018), tone(CLAY, 240, 214, 180), rings=4, sides=8, rot=euler(s * 12, 0, 14))
    for i in range(7): p = np.array([.27 - .030 * i, .80 - .040 * i, 0]); ball(m, p, (.045, .040, .050), tone(CLAY, 226, 158, 92), rings=4, sides=8)
    for i in range(4): ball(m, (-.335 - .022 * i, .47 - .050 * i, 0), (.036, .042, .036), tone(CLAY, 226, 158, 92), rings=4, sides=8)
    return finish(m)


def bedstead(seed=1171):
    """1.92 x 1.16 m along x, the head at -x; a patchwork quilt folded back over a cream sheet, two pillows."""
    rng = np.random.default_rng(seed); m = Mesh(); L, W = 1.88, 1.10
    for s, high, tall in ((-1, 1.02, .34), (1, .60, .16)):
        x = s * (L / 2 - .03)
        for z in (-W / 2 + .03, W / 2 - .03): lathe(m, rng, [[(0, .040), (.04, .052), (.10, .044)], [(.10, .048), (high * .55, .052), (high - .10, .046)], [(high - .10, .060), (high - .07, .060)], [(high - .07, .038), (high - .03, .056), (high + .03, .050), (high + .062, .001)]], [(200, 148, 98), (222, 172, 116), (236, 192, 136), (230, 184, 128)], 12, upright, (x, 0, z))
        board(m, rng, cloud(W - .10, high - .46, [(0, high - .52, tall * .62), (-.27, high - .54, tall * .40), (.27, high - .54, tall * .40)]), .045, (x, .30, 0), X, 1); relief(m, rng, star(.075, .55), CREAM, (x + (.028 if s < 0 else .030), high - .09 if s < 0 else .47, 0), .020, turn((0, 1, 0), -90))
    for z in (-W / 2 + .03, W / 2 - .03): plank(m, rng, (L - .10, .15, .040), (0, .27, z), None, 2, .012, OAK)
    a, b = np.linspace(-1, 1, 23), np.linspace(-1, 1, 17); U, V = np.meshgrid(a, b, indexing='ij'); lift = lambda U, V: .33 + .22 * np.clip((1 - np.abs(U) ** 8) * (1 - np.abs(V) ** 6), 0, 1) ** .35
    drape(m, rng, np.stack((U * (L / 2 - .07), lift(U, V), V * (W / 2 - .045)), -1), UP, (252, 246, 232), None, .008, .8, .10)
    quilts = ((228, 148, 126), CREAM, (168, 190, 150), (242, 208, 140), (170, 198, 212)); nx, nz = 7, 6
    def over(x, v): v = np.asarray(v, float); y = .565 + .028 * np.sin(x * 7 + v * 3) * np.sin(v * 5 + 1); hang = np.clip(np.abs(v) - .90, 0, 1); return np.stack((np.broadcast_to(x, v.shape), y - hang * .88 - .020 * (np.abs(v) > .8), np.sign(v) * (np.minimum(np.abs(v), .93) * (W / 2 + .012) + hang * .10)), -1)
    for i in range(nx):
        for j in range(nz): x, v = np.meshgrid(np.linspace(-.30 + i * .158, -.30 + (i + 1) * .158, 4), np.linspace(-1.16 + j * 2.32 / nz, -1.16 + (j + 1) * 2.32 / nz, 7), indexing='ij'); q = over(x, v); puff = np.outer(np.sin(np.linspace(0, np.pi, 4)), np.sin(np.linspace(0, np.pi, 7))) * .015; side = np.abs(v) > .95; q[..., 1] += puff * ~side; q[..., 2] += puff * side * np.sign(v); drape(m, rng, q, np.where(side[..., None], np.stack((0 * v, .2 + 0 * v, np.sign(v)), -1), UP), quilts[(i * 2 + j) % 5], None, .007, .6, .08)
    x, v = np.meshgrid(np.linspace(-.42, -.26, 6), np.linspace(-1.12, 1.12, 21), indexing='ij'); q = over(x, v); q[..., 1] += .030 * np.sin(np.linspace(0, np.pi, 6))[:, None] + .012; drape(m, rng, q, np.where((np.abs(v) > .95)[..., None], np.stack((0 * v, .2 + 0 * v, np.sign(v)), -1), UP), CREAM, None, .010, .7, .08)
    for z, r, c in ((-.25, 6, (252, 244, 226)), (.26, -9, (246, 214, 196))): pillow(m, rng, np.array([-.66, .665, z]), (.34, .17, .46), c, euler(0, r, 24))
    return finish(m, .32, 40)


def night(seed=1181):
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh()
    for x in (-.17, .17):
        for z in (-.16, .16): plank(m, rng, (.046, .46, .046), (x, .23, z), None, 2, .010, OAK)
    solid(m, shell(box((.36, .23, .34), (0, .325, 0)), .010), wood(rng, OAK), boards(rng, 1, 0)); plank(m, rng, (.46, .036, .44), (0, .472, 0), None, 1, .012, OAK); plate(m, np.array([[-.145, -.075], [.145, -.075], [.145, .075], [-.145, .075]]), .022, .008, wood(rng, (1.2, 1.1, 1.0)), boards(rng, 0, 0), None, (0, .325, -.176)); ball(m, (0, .325, -.200), .020, tone(CLAY, *BRASS), rings=3, sides=8)
    q = np.array([[[u * .17, .496 - .10 * max(0, abs(u) - .9) * 5, v * .17] for v in np.linspace(-1, 1, 5)] for u in np.linspace(-1.0, 1.0, 7)]); drape(m, rng, q, UP, CREAM, None, .005, .5, .05)
    lathe(m, rng, [[(0, .030), (.012, .043), (.070, .047)], [(.070, .041), (.056, .037), (.055, .001)]], [(154, 188, 140), (132, 84, 58)], 14, upright, (-.05, .497, .05)); hoop(m, rng, (.008, .535, .05), (0, 0, 1), .021, .007, (154, 188, 140), 10, 5)
    lathe(m, rng, [[(0, .058), (.010, .062), (.018, .030)], [(.018, .024), (.085, .023), (.090, .001)]], [BRASS, (254, 244, 222)], 12, upright, (.10, .497, -.06)); return finish(m)


def stool(seed=1112):
    rng = np.random.default_rng(seed); m = Mesh()
    for i in range(3): a = np.radians(120 * i + 90); d = np.array([np.cos(a), 0, np.sin(a)]); limb(m, rng, [d * .215, d * .185 + UP * .20, d * .135 + UP * .41], [.026, .034, .030], (222, 172, 116), 9)
    hoop(m, rng, (0, .17, 0), UP, .178, .013, (206, 154, 102), 24, 6); lathe(m, rng, [[(.395, .20), (.405, .225), (.440, .225), (.450, .21), (.450, .001)]], (232, 186, 130), 22, upright); lathe(m, rng, [[(.452, .185), (.470, .200), (.492, .180), (.505, .10), (.507, .001)]], SAGE, 20, upright); hoop(m, rng, (0, .474, 0), UP, .197, .010, CREAM, 24, 5); return finish(m)


def windchime(seed=1141):
    """A bent branch on a foot, with a glass bell, a paper slip and three small tubes."""
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh(); lathe(m, rng, [[(0, .20), (.022, .21), (.050, .18)], [(.050, .075), (.085, .062), (.11, .034)]], [(206, 154, 102), (230, 184, 128)], 16, upright)
    bow = np.array([[0, .06, 0], [-.05, .45, 0], [-.075, .85, 0], [-.04, 1.20, 0], [.06, 1.38, 0], [.20, 1.40, 0], [.28, 1.32, 0]]); limb(m, rng, bow, [.034, .032, .030, .028, .026, .022, .016], (206, 158, 108), 9); ball(m, (.285, 1.305, 0), .026, tone(CLAY, *BRASS), rings=3, sides=8)
    rope(m, np.array([[.16, 1.40, 0], [.16, 1.20, 0]]), .006, 4); lathe(m, rng, [[(0, .095), (.05, .105), (.105, .080), (.14, .030), (.150, .001)]], (150, 206, 216), 16, upright, (.16, 1.06, 0)); hoop(m, rng, (.16, 1.064, 0), UP, .097, .009, CREAM, 20, 5); relief(m, rng, star(.040, .55), CORAL, (.16, 1.125, -.103), .008); ball(m, (.16, 1.055, 0), .024, tone(CLAY, *CORAL), rings=3, sides=8)
    rope(m, np.array([[.16, 1.05, 0], [.16, .90, 0]]), .004, 4); board = np.array([[-.045, -.24], [.045, -.24], [.045, 0], [-.045, 0]]); plate(m, board, .010, .002, paintwork(CLOTH, CREAM), swatch('cloth', rng), euler(0, 16, 4), (.16, .90, 0)); relief(m, rng, cloud(.05, .02, [(0, .02, .015)]), SAGE, (.16, .72, -.012), .006, euler(0, 16, 4))
    for i, (x, h) in enumerate(((.01, .26), (.055, .32), (.268, .22))): top = 1.385 - .012 * abs(x - .16) * 10; rope(m, np.array([[x, top, 0], [x, top - .11, 0]]), .004, 4); limb(m, rng, [(x, top - .11, 0), (x, top - .11 - h, 0)], .015, BRASS, 8)
    climber(m, g, rng, bow[:5] + np.array([0, 0, -.034]), (0, 0, -1), .08, .10, ((2, 3), (0, 3)), ((1, 0),), .03); m = finish(m); bake(g, .1, 8, ground=False); m.join(g); return m


def pictures(kind, seed=1241):
    """Two framed pictures, one above the other, .62 m wide; the lower edge at y = 0."""
    rng = np.random.default_rng(seed + kind); m = Mesh()
    def framed(y, w, h, sky, draw, tilt):
        q = Mesh(); plate(q, np.array([[-w / 2, -h / 2], [w / 2, -h / 2], [w / 2, h / 2], [-w / 2, h / 2]]), .020, .004, paintwork(CLAY, sky, 1.05), swatch('clay', rng), None, (0, 0, -.018)); draw(q)
        for s in (-1, 1): plank(q, rng, (w + .07, .045, .040), (0, s * h / 2, -.026), None, 2, .009, OAK); plank(q, rng, (.045, h - .04, .040), (s * w / 2, 0, -.026), None, 2, .009, OAK)
        m.join(q, turn((0, 0, 1), tilt), (0, y, 0))
    def hills(q): relief(q, rng, np.array([[-.25, -.155], [.25, -.155], [.25, -.02], [.10, .03], [-.05, -.04], [-.25, .01]]), (166, 192, 122), (0, 0, -.030), .006); relief(q, rng, np.array([[-.25, -.155], [.25, -.155], [.25, -.09], [-.02, -.06], [-.25, -.11]]), (134, 166, 100), (0, 0, -.036), .006); relief(q, rng, cloud(.15, .03, [(0, .03, .03), (-.04, .02, .025)]), (254, 250, 242), (.10, .08, -.030), .005)
    def paw(q):
        relief(q, rng, cloud(.11, .06, [(0, .055, .045)]), CORAL, (0, -.07, -.030), .010)
        for a in (-52, -18, 18, 52): t = np.linspace(0, 2 * np.pi, 11)[:-1]; relief(q, rng, np.stack((np.cos(t) * .022, np.sin(t) * .028), 1), CORAL, (np.sin(np.radians(a)) * .085, -.035 + np.cos(np.radians(a)) * .085, -.030), .010)
    def boat(q): relief(q, rng, np.array([[-.25, -.155], [.25, -.155], [.25, -.05], [-.25, -.05]]), (116, 176, 190), (0, 0, -.030), .006); relief(q, rng, np.array([[-.075, 0], [-.05, -.04], [.05, -.04], [.075, 0]]), (188, 124, 82), (0, -.035, -.036), .010); relief(q, rng, np.array([[-.004, 0], [.075, .015], [-.004, .13]]), CREAM, (0, -.03, -.036), .008); relief(q, rng, np.array([[-.012, .015], [-.012, .10], [-.055, .015]]), CORAL, (0, -.03, -.036), .008)
    def flower(q):
        limb(q, rng, [(0, -.12, -.034), (.008, -.03, -.034), (0, .03, -.034)], [.006, .006, .005], (120, 156, 88), 5)
        for a in range(6): e = np.radians(60 * a); t = np.linspace(0, 2 * np.pi, 11)[:-1]; relief(q, rng, np.stack((np.cos(t) * .026, np.sin(t) * .026), 1), (250, 214, 110), (np.cos(e) * .040, .05 + np.sin(e) * .040, -.030), .008)
        ball(q, (0, .05, -.040), (.024, .024, .010), tone(CLAY, 190, 120, 70), rings=3, sides=9)
    framed(.19, .50, .31, (170, 210, 224), (hills, boat)[kind], -1.2); framed(.60, .34, .30, (250, 238, 214), (paw, flower)[kind], 1.6); return m


def hearth(seed=1191):
    """The chimney breast: 1.62 m wide, 3 m to the ceiling, .36 m deep, its back at z = 0. The hole is .24 m deep and stays clear of the panelling behind it."""
    rng = np.random.default_rng(seed); m, g, e = Mesh(), Mesh(), Mesh(); W, D = 1.62, .36; front = -D; wall = (240, 226, 202)
    n = 17; o = arched(.84, 0, .82, n); 
    def face(x0, x1, y0, y1, z, cols, rows, out=(0, 0, -1)): x, y = np.meshgrid(np.linspace(x0, x1, cols), np.linspace(y0, y1, rows), indexing='ij'); P = np.stack((x, y, np.full(x.shape, z) - .010 * drift(rng, np.stack((x, y, x * 0), -1), .5)), -1); return sheet(m, P, np.broadcast_to(np.array(out, float), P.shape), patchy(rng, P, 'clay', 1.1), np.broadcast_to(np.minimum(2, tone(CLAY, *wall)), P.shape) * (1 + .06 * drift(rng, P, .8))[..., None])
    # the breast above and beside the opening
    t = np.linspace(0, np.pi, 19); inner = np.stack((np.cos(t) * .42, .42 + np.sin(t) * .40), 1); inner = np.concatenate(([[.42, 0]], inner, [[-.42, 0]])); outer = np.concatenate(([[W / 2, 0]], np.stack((np.clip(np.cos(t) * 1.35, -1, 1) * W / 2, np.minimum(1.16, .42 + np.sin(t) * 1.05)), 1), [[-W / 2, 0]])); k = np.linspace(0, 1, 7)[:, None, None]; P = inner[None] * (1 - k) + outer[None] * k; P = np.concatenate((P, np.full(P.shape[:2] + (1,), front)), -1); P[..., 2] -= .008 * drift(rng, P, .5); sheet(m, P, np.broadcast_to(np.array([0, 0, -1.]), P.shape), patchy(rng, P, 'clay', 1.1), np.broadcast_to(np.minimum(2, tone(CLAY, *wall)), P.shape) * (1 + .05 * drift(rng, P, .7))[..., None]); face(-W / 2, W / 2, 1.14, 3.0, front, 13, 13)
    for s in (-1, 1): z, y = np.meshgrid(np.linspace(front, 0, 4), np.linspace(0, 3.0, 13), indexing='ij'); P = np.stack((np.full(z.shape, s * W / 2), y, z), -1); sheet(m, P, np.broadcast_to(np.array([s, 0, 0.]), P.shape), patchy(rng, P, 'clay', 1.1), np.broadcast_to(np.minimum(2, tone(CLAY, *wall)), P.shape) * .94)
    # the fire hole: soot, a floor, embers, three logs
    depth = np.linspace(front, front + .24, 5); P = np.stack([np.concatenate((inner, np.full((len(inner), 1), z)), 1) * [1 - .10 * i / 4, 1 - .05 * i / 4, 1] for i, z in enumerate(depth)]); mid = P.mean((0, 1)); out = mid - P; out[..., 2] = -.2; soot = np.linspace(.75, .22, 5)[:, None, None] * np.minimum(2, tone(CLAY, 150, 104, 84)); sheet(m, P, normals(P, out), patchy(rng, P, 'clay', .8), np.broadcast_to(soot, P.shape))
    x, y = np.meshgrid(np.linspace(-.40, .40, 5), np.linspace(0, .82, 5), indexing='ij'); P = np.stack((x, y, np.full(x.shape, front + .235)), -1); sheet(m, P, np.broadcast_to(np.array([0, 0, -1.]), P.shape), patchy(rng, P, 'clay', .8), np.broadcast_to(np.minimum(2, tone(CLAY, 92, 62, 56)), P.shape))
    for i, (x, a) in enumerate(((-.13, 12), (.14, -14))): R = turn((0, 1, 0), a) @ X; pole(m, rng, np.array([[x, .085, front - .02], [x + np.sin(np.radians(a)) * .1, .085, front + .17]]), [.052, .050], 8, tint=(.86, .74, .68))
    pole(m, rng, np.array([[-.24, .175, front + .08], [.25, .165, front + .06]]), [.050, .046], 8, tint=(.80, .68, .62))
    for i in range(16): a = i * 2.4; r = .20 * np.sqrt(i / 16); ball(e, (np.cos(a) * r * 1.5, .045 + .012 * (i % 3), front + .08 + np.sin(a) * r * .5), rng.uniform(.024, .040), np.minimum(2, tone(CLAY, 255, (150, 190, 120)[i % 3], 70)), rings=3, sides=6)
    # a ring of bricks round the arch, two columns of stone, the hearth slab
    for i in range(13):
        a = np.pi * i / 12; c = np.array([np.cos(a) * .50, .42 + np.sin(a) * .48]); q = Mesh(); solid(q, shell(box((.110, .150, .07), (0, 0, 0), (1.22, 1)), .014), paintwork(CLAY, ((214, 140, 104), (226, 160, 122), (202, 124, 94))[int(rng.integers(3))], 1.16), swatch('clay', rng, .5)); m.join(q, turn((0, 0, 1), np.degrees(a) - 90), (c[0], c[1], front - .022))
    for s in (-1, 1):
        for i in range(3): q = Mesh(); solid(q, shell(box((.150, .128, .07), (0, 0, 0)), .014), paintwork(CLAY, ((214, 140, 104), (226, 160, 122), (202, 124, 94))[(i + s) % 3], 1.16), swatch('clay', rng, .5)); m.join(q, None, (s * .50, .070 + .134 * i, front - .022))
    for i in range(5): stone(m, rng, (-.60 + .30 * i, .020, front - .17), (.29, .060, .30), rng.uniform(-3, 3))
    # the mantel and what stands on it
    plank(m, rng, (W + .16, .085, .22), (0, 1.185, front - .05), None, 2, .020, OAK, .006)
    for s in (-1, 1): board(m, rng, [[-.02, 0], [.10, .15], [.10, .20], [-.10, .20], [-.10, -.05], [-.06, -.05]], .075, (s * .66, .945, front - .05), X, 3)
    y = 1.228; z = front - .055; lathe(m, rng, [[(0, .085), (.03, .085)], [(.03, .070), (.23, .070)], [(.23, .085), (.255, .080), (.30, .030), (.31, .001)]], [(188, 130, 84), (236, 192, 136), (188, 130, 84)], 4, upright @ turn((1, 0, 0), 45), (0, y, z)); hoop(m, rng, (0, y + .14, z - .058), (0, 0, 1), .046, .008, BRASS, 16, 5); solid(m, shell(box((.080, .080, .008), (0, y + .14, z - .052)), .003), paintwork(CLAY, (254, 248, 230)), swatch('clay', rng)); limb(m, rng, [(0, y + .14, z - .064), (.004, y + .172, z - .064)], [.004, .003], (92, 70, 66), 4); limb(m, rng, [(0, y + .14, z - .064), (.022, y + .130, z - .064)], [.004, .003], (92, 70, 66), 4)
    for x, h in ((-.62, .15), (-.50, .10), (.62, .12)): lathe(m, rng, [[(0, .046), (.012, .050), (.022, .024)], [(.022, .024), (.022 + h, .023), (.026 + h, .001)]], [BRASS, (254, 244, 222)], 10, upright, (x, y, z)); ball(e, (x, y + .050 + h, z), (.011, .024, .011), np.minimum(2, tone(CLAY, 255, 206, 110)), rings=3, sides=6)
    pot(m, rng, (.38, y, z), .062, .10, SAGE); [bloom(g, rng, np.array([.38, y + .12, z]) + np.array([np.cos(a), .5, np.sin(a)]) * .035, unit(np.array([np.cos(a), .8, np.sin(a)])), .13, ((0, 3), (3, 0))[i % 2], .95) for i, a in enumerate(np.linspace(0, 5.6, 8))]
    # a round picture above: the lighthouse on its hill; a garland of leaves along the mantel
    lathe(m, rng, [[(0, .27), (.02, .285), (.045, .27), (.050, .225)]], (222, 172, 116), 28, turn((0, 1, 0), 90), (0, 2.02, front)); disc_ = lambda r, z, rgb, at=(0, 2.02), sq=1.: relief(m, rng, np.stack((np.cos(np.linspace(0, 2 * np.pi, 25)[:-1]) * r, np.sin(np.linspace(0, 2 * np.pi, 25)[:-1]) * r * sq), 1), rgb, (at[0], at[1], z), .006)
    disc_(.232, front - .026, (152, 200, 220)); relief(m, rng, np.concatenate((arc(0, 0, .226, 200, 340, 12), [[.10, -.03], [0, .0], [-.12, -.05]])), (150, 180, 104), (0, 2.02, front - .034), .008); relief(m, rng, [[-.036, -.03], [.036, -.03], [.024, .10], [-.024, .10]], (252, 240, 222), (0, 2.02, front - .042), .010); relief(m, rng, [[-.036, .10], [.036, .10], [0, .155]], CORAL, (0, 2.02, front - .044), .010); disc_(.030, front - .034, (255, 226, 150), (.12, 2.13)); relief(m, rng, cloud(.15, .03, [(0, .03, .03), (-.04, .02, .025), (.04, .02, .025)]), (252, 250, 244), (-.12, 2.09, front - .034), .008)
    line = np.array([[u * .84, 1.135 - .075 * abs(np.sin(u * np.pi * 1.5)) , front - .172] for u in np.linspace(-1, 1, 25)]); climber(m, g, rng, line, (0, 0, -1), .13, .05, ((2, 3), (0, 3)), ((1, 0), (2, 0), (0, 1)), .04)
    m = finish(m, .34, 40, .0); bake(g, .1, 8, ground=False); m.join(g); return m, e


def curtains(seed=1201):
    """For a window 1.62 m wide whose sill lies .95 above y = 0 here: the rod at 1.80, two halves drawn aside and tied, a scalloped valance."""
    rng = np.random.default_rng(seed); m = Mesh(); H, W = 1.80, 1.02
    lathe(m, rng, [[(-W - .06, .020), (W + .06, .020)]], (222, 172, 116), 9, None, (0, H, -.10)); [ball(m, (s * (W + .085), H, -.10), .040, tone(CLAY, *BRASS), rings=4, sides=9) for s in (-1, 1)]
    for s in (-1, 1):
        v = np.linspace(0, 1, 15); u = np.linspace(0, 1, 19); g = np.zeros((15, 19, 3)); tie = .58
        for i, a in enumerate(v):
            free = np.interp(a, [0, .25, tie, .75, 1], [.60, .46, .20, .28, .32]); y = H - .02 - a * 1.02
            for j, b in enumerate(u): g[i, j] = [s * (W - free * b), y, -.10 - .030 * np.sin(b * np.pi * 7) * (.6 + .4 * a) - .03 * np.exp(-((a - tie) / .1) ** 2)]
        c = np.broadcast_to(cloth((250, 236, 208)), g.shape).copy(); c[:, 15:] = cloth(CORAL); c[-2:] = cloth(CORAL); drape(m, rng, g, (0, 0, -1), c, None, .007, .8, .30); i = int(np.argmin(np.abs(v - tie))); p = (g[i, 0] + g[i, -1]) / 2; q = np.linspace(0, 2 * np.pi, 13); hem(m, rng, p + np.stack((np.cos(q) * .115, .010 * np.sin(q), np.sin(q) * .055), 1), .013, HONEY, 5)
    n = 61; b = np.linspace(-1, 1, n); rows = np.linspace(0, 1, 5); g = np.stack([np.stack((b * (W + .01), H + .030 - a * (.17 + .055 * np.abs(np.sin(b * np.pi * 3.5))), np.full(n, -.135) - .012 * np.sin(b * np.pi * 14) * a), 1) for a in rows]); c = np.broadcast_to(cloth(CORAL), g.shape).copy(); c[-1] = cloth(CREAM); drape(m, rng, g, (0, .1, -1), c, None, .007, .8, .20); return finish(m, .2, 20, .0)


def wallshelf(seed=1211):
    """1.3 m wide, for the free wall above the panelling: jars, books, a trailing plant, herbs hung to dry below. Its board lies at y = 0."""
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh(); plank(m, rng, (1.34, .044, .25), (0, 0, -.13), None, 2, .013, OAK); rod = np.array([[-.56, -.20, -.13], [.56, -.20, -.13]])
    for s in (-1, 1): board(m, rng, [[-.11, .0], [.11, .0], [.11, -.05], [.02, -.13], [.02, -.24], [-.03, -.24], [-.05, -.10], [-.11, -.05]][::-1], .042, (s * .52, -.022, -.13), turn((0, 1, 0), -90), 3)
    pole(m, rng, rod, .012, 7, '2', OAK)
    shelfful(m, g, rng, -.62, -.24, .022, -.12, .22)
    for i, rgb in enumerate(((236, 176, 96), (150, 176, 106), (206, 110, 96))): lathe(m, rng, [[(0, .044), (.012, .052), (.10, .052), (.125, .038)], [(.125, .044), (.150, .044), (.153, .001)]], [rgb, (238, 220, 190)], 12, upright, (-.12 + .125 * i, .022, -.13))
    pot(m, rng, (.50, .022, -.13), .070, .12, CREAM)
    for i in range(9): a = i * .7; bloom(g, rng, np.array([.50, .15, -.13]) + np.array([np.cos(a), .4, np.sin(a)]) * .04, unit(np.array([np.cos(a), .7, np.sin(a)])), .15, ((0, 3), (2, 3))[i % 2], .95)
    climber(m, g, rng, [(.54, .15, -.20), (.60, .06, -.26), (.62, -.10, -.24), (.60, -.26, -.23)], (0, 0, -1), .12, .05)
    for i, (x, c, tint) in enumerate(((-.40, (0, 2), 1.), (-.18, (2, 3), .9), (.06, (2, 0), 1.), (.28, (3, 0), 1.))):
        top = np.array([x, -.215, -.13]); hoop(m, rng, top - UP * .03, UP, .016, .006, (226, 196, 140), 8, 4)
        for k in range(5): d = unit(np.array([(k - 2) * .20, -.6, -1.0])); bloom(g, rng, top - UP * .10 + np.array([(k - 2) * .025, 0, -.02]), d, .17, c, tint)
    m = finish(m, .2, 24, .0); bake(g, .1, 8, ground=False); m.join(g); return m


def braid(seed=1221, wide=2.60, deep=1.65, rings=15):
    """The great rug: braided rings, 5.2 x 3.3 m, four millimetres thick, so everything can stand on it."""
    rng = np.random.default_rng(seed); m = Mesh(); n = 96 if rings > 9 else 60; t = np.linspace(0, 2 * np.pi, n + 1); colours = (CREAM, (232, 150, 124), CREAM, (170, 196, 150), (246, 214, 144), CREAM, (232, 150, 124), (156, 188, 200), CREAM, (170, 196, 150), CREAM, (246, 214, 144), (232, 150, 124), CREAM, (206, 122, 100)); sup = lambda a, k: np.sign(a) * np.abs(a) ** k
    for i in range(rings):
        r0, r1 = i / rings, (i + .985) / rings; r = np.array([r0, r0 + (r1 - r0) * .25, (r0 + r1) / 2, r0 + (r1 - r0) * .75, r1]); y = np.array([.0025, .0062, .0074, .0062, .0025]); P = np.stack([np.stack((sup(np.cos(t), .86) * wide * a, np.full(n + 1, b), sup(np.sin(t), .86) * deep * a), 1) for a, b in zip(r, y)]); N = np.broadcast_to(UP, P.shape); k = max(8, round(4 + i * 5.2)); weave_ = 1 + .11 * np.sign(np.sin(k * 2 * t[None, :] + np.array([0, .9, 1.8, 2.7, 3.6])[:, None])) * (i > 0); C = np.minimum(2, cloth(colours[i]) * weave_[..., None] * np.array([.70, .97, 1.05, .97, .70])[:, None, None]); sheet(m, P, N, patchy(rng, P, 'cloth', .9), C)
    return m


def border(seed=1231):
    """A flower bed 4.8 m long against the foot of the front wall; its back edge at z = 0."""
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh(); L = 4.8; x, z = np.meshgrid(np.linspace(-L / 2, L / 2, 31), np.linspace(-.62, 0, 7), indexing='ij'); P = np.stack((x, .10 * np.sin(np.clip(-z / .62, 0, 1) * np.pi) ** .6 + .03 * drift(rng, np.stack((x, x * 0, z), -1), .4), z), -1); sheet(m, P, normals(P, UP), patchy(rng, P, 'clay', .6), np.broadcast_to(np.minimum(2, tone(CLAY, 132, 98, 76)), P.shape) * (1 + .14 * drift(rng, P, .3))[..., None])
    from stones import brush, cut, paint
    x = -L / 2
    while x < L / 2: s = rng.uniform(.11, .17); r = np.random.default_rng(int(1e6 * rng.random())); q = Mesh(); solid(q, shell(cut(r, (s, s * .75), s * .95, 7, 2), .020, 14., r), paint(r, s), brush(r, metres=.8)); m.join(q, turn((0, 1, 0), rng.uniform(0, 360)), (x + s, -.03, -.66 + rng.uniform(-.03, .03))); x += s * 1.75
    spots = [(rng.uniform(-L / 2 + .1, L / 2 - .1), .06, rng.uniform(-.52, -.08), rng.uniform(0, 6)) for _ in range(60)]; blades(m, rng, spots[:24], .26, deep=.8); blades(m, rng, spots[24:44], .24, which=((1, 0), (0, 0), (1, 1), (2, 2)), lean=.4); blades(m, rng, spots[44:], .30, which=((0, 2), (3, 0), (3, 3)), lean=.3); return finish(m, .3, 24, .0)


PIECES = dict(furn_table=table, furn_chair=chair, furn_lamp=lambda: lamp()[0], furn_shade=lambda: lamp()[1], furn_shelf=shelf, furn_stool=stool, furn_chime=windchime, furn_rug=lambda: braid(1222, .95, .95, 7), room_art_0=lambda: pictures(0), room_art_1=lambda: pictures(1), furn_plant=plant, furn_petbed=petbed, furn_horse=horse, room_bed=bedstead, room_night=night, room_hearth=lambda: hearth()[0], room_embers=lambda: bake(hearth()[1], .1, 6, ground=False), room_curtains=curtains, room_wallshelf=wallshelf, room_rug=braid, room_border=border)

if __name__ == '__main__':
    import os, traceback
    folder = Path(os.environ['KIT_OUT']) if 'KIT_OUT' in os.environ else None
    for name in sys.argv[1:] or PIECES:
        try: write(name, PIECES[name](), *([folder] if folder else []))
        except Exception: print(name, traceback.format_exc().splitlines()[-5:])
