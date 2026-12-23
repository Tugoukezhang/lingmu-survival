"""python -B tools/kit/stones.py [name ...]: twelve boulders, their small companions and shore cobbles for StoneKit.cs; sandstone ledges
(crag_*) that stick out of an island's wall under the turf, for TurfRim.cs.
A boulder is two or three broken blocks: every block is cut out by planes, all its edges are bevelled and the bevels painted light; a
cushion of moss hangs over the top, grass and pebbles sit at the foot. The footprints stay those of the old stones (rock_feet.json, taken
from StoneKit.Profile), so nothing changes for walking or for the arena."""
import json
from pathlib import Path
import sys

import numpy as np
from scipy.spatial import HalfspaceIntersection

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import aspect, cell
from kit import Mesh, bake, box, card, euler, lin, ribbon, shell, solid, unit, write

FEET = Path(__file__).with_name('rock_feet.json')
STONE, WARM, DARK, EDGE = lin(238, 230, 216), lin(248, 236, 212), lin(192, 188, 194), lin(255, 249, 234)


def strip(name): return aspect(name)


def cut(rng, radii, high, sides=8, tops=4, lean=(6, 22), flat=.5, low=-.10):
    """A block cut by planes: steep ones around, slanting ones above. radii: (x, z) at the foot."""
    P = [[0, -1, 0, low]]; a0 = rng.uniform(0, 2 * np.pi)
    for i in range(sides):
        a = a0 + (i + rng.uniform(-.28, .28)) * 2 * np.pi / sides; t = np.radians(rng.uniform(*lean)); n = np.array([np.cos(a) * np.cos(t), np.sin(t), np.sin(a) * np.cos(t)])
        r = np.hypot(radii[0] * n[0], radii[1] * n[2]) * rng.uniform(.90, 1.03); P.append([*n, -r])
    for i in range(tops):
        a = a0 + (i + rng.uniform(-.3, .3)) * 2 * np.pi / tops + .5; t = np.radians(rng.uniform(38, 66)); n = np.array([np.cos(a) * np.cos(t), np.sin(t), np.sin(a) * np.cos(t)])
        P.append([*n, -(high * n[1] * rng.uniform(.80, .97) + .30 * min(radii) * np.cos(t))])
    t = np.radians(rng.uniform(2, 13)); a = rng.uniform(0, 2 * np.pi); n = np.array([np.sin(t) * np.cos(a), np.cos(t), np.sin(t) * np.sin(a)]); P.append([*n, -high * n[1]])
    q = HalfspaceIntersection(np.array(P), np.array([0, high * .3, 0])).intersections
    keep = [];                                                      # corners that nearly coincide become one
    for v in q:
        if all(np.linalg.norm(v - k) > .028 * high / .5 for k in keep): keep.append(v)
    return np.array(keep)


def paint(rng, high, tint=(1, 1, 1), shift=0.):
    """Faces: warm and light above, cool and darker towards the foot, each plane a little different. Bevels: worn pale, most of all above."""
    def colour(q, n, kind):
        h = np.clip(q[:, 1:2] / high, 0, 1); up = np.clip(n[1], 0, 1); base = DARK * (1 - up) + STONE * up if kind == 'face' else STONE
        c = base * (.76 + .30 * h) * (1 + .10 * up); c = c * (1 - .35 * up) + c * WARM / STONE.mean() * .55 * up if kind == 'face' else c
        if kind == 'face': return c * rng.uniform(.90, 1.09) * tint
        return EDGE * (.66 + .34 * h) * (.92 + .22 * max(0, n[1])) * rng.uniform(.82, 1.08) * tint
    return colour


def brush(rng, name='rock', metres=.92, round=False):
    """Each face takes its own piece of the painted swatch, laid flat in the plane of the face; round stones are wrapped in one piece."""
    u0, v0, u1, v1 = cell(name); move = rng.uniform(.2, .8, 2)
    def wrap(q, n, kind):
        k = np.argmax(np.abs(n) * [1, 1.3, 1]); p = np.delete(q, k, 1)[:, ::(1 if k else -1)] / metres + move; p = np.abs((p + 1) % 2 - 1) * .96 + .02; return np.stack((u0 + (u1 - u0) * p[:, 0], v0 + (v1 - v0) * p[:, 1]), 1)
    if round: return wrap
    def uv(q, n, kind):
        a = unit(np.cross([0, 1., .02], n)); b = np.cross(n, a); p = np.stack(((q @ a), (q @ b)), 1) / metres; size = np.ptp(p, 0); p = p - p.min(0)
        p = p / np.maximum(1, size.max() / .96) + rng.uniform(0, 1, 2) * np.maximum(0, .97 - np.minimum(size, .97)) + .015; return np.stack((u0 + (u1 - u0) * p[:, 0], v0 + (v1 - v0) * p[:, 1]), 1)
    return uv


def height(tris, x, z):
    """Highest surface under a point, or None."""
    a, b, c = tris[:, 0], tris[:, 1], tris[:, 2]; d = (b[:, 2] - c[:, 2]) * (a[:, 0] - c[:, 0]) + (c[:, 0] - b[:, 0]) * (a[:, 2] - c[:, 2]); d = np.where(np.abs(d) < 1e-9, 1e-9, d)
    u = ((b[:, 2] - c[:, 2]) * (x - c[:, 0]) + (c[:, 0] - b[:, 0]) * (z - c[:, 2])) / d; v = ((c[:, 2] - a[:, 2]) * (x - c[:, 0]) + (a[:, 0] - c[:, 0]) * (z - c[:, 2])) / d; w = 1 - u - v
    ok = (u > -1e-4) & (v > -1e-4) & (w > -1e-4) & (np.abs(d) > 1e-7); return (u * a[:, 1] + v * b[:, 1] + w * c[:, 1])[ok].max() if ok.any() else None


def cushion(mesh, rng, tris, centre, radius, thick=.045, spokes=22, drip=.16, tint=1., cellname='moss'):
    """Moss lying over the top: rings around a centre, laid on whatever is below, with lobes that hang down the sides."""
    a = np.linspace(0, 2 * np.pi, spokes, endpoint=False); lobes = 1 + .16 * np.sin(3 * a + rng.uniform(0, 6)) + .12 * np.sin(5 * a + rng.uniform(0, 6)) + rng.uniform(-.03, .03, spokes)
    fr = [0, .30, .56, .78, .93, 1.0]; rise = [1, .98, .90, .74, .46, -.10]; P = np.zeros((len(fr), spokes, 3))
    for k, f in enumerate(fr):
        for i in range(spokes):
            r = radius * f * (1 + (lobes[i] - 1) * f); x, z = centre[0] + np.cos(a[i]) * r, centre[1] + np.sin(a[i]) * r; y = height(tris, x, z)
            if y is None: y = P[k - 1, i, 1] - .05 if k else 0; x, z = (P[k - 1, i, 0] + x) / 2, (P[k - 1, i, 2] + z) / 2
            if k and P[k - 1, i, 1] - y > drip: y = P[k - 1, i, 1] - drip * rng.uniform(.55, 1); x, z = P[k - 1, i, 0] * .45 + x * .55, P[k - 1, i, 2] * .45 + z * .55
            P[k, i] = [x, y + thick * rise[k], z]
    P[0] = P[0].mean(0); u0, v0, u1, v1 = cell(cellname); C = np.zeros_like(P); N = np.zeros_like(P); F = []
    for k in range(len(fr) - 1):
        for i in range(spokes):
            j = (i + 1) % spokes; F += [((k, i), (k + 1, j), (k + 1, i))] + ([((k, i), (k, j), (k + 1, j))] if k else [])
    for tri in F:
        q = np.array([P[t] for t in tri]); n = np.cross(q[1] - q[0], q[2] - q[0]); n = n if n[1] > 0 else -n
        for t in tri: N[t] += n
    N[0] = N[0].sum(0); N = unit(N); out = np.stack((np.cos(a), np.zeros(spokes), np.sin(a)), 1); N[-1] = unit(N[-1] * .4 + out + [0, -.35, 0]); N[-2] = unit(N[-2] + .7 * out)
    for k, (c, g) in enumerate(((lin(255, 255, 226), 1.18), (lin(252, 255, 222), 1.10), (lin(240, 252, 214), 1.0), (lin(222, 240, 200), .92), (lin(190, 216, 180), .80), (lin(120, 146, 132), .62))): C[k] = c * g * (1 + .10 * np.sin(4 * a + k)[:, None]) * tint
    lo = P.reshape(-1, 3).min(0); s = .94 / max(np.ptp(P[..., 0]), np.ptp(P[..., 2]), .6); T = np.stack((u0 + (u1 - u0) * (.03 + (P[..., 0] - lo[0]) * s), v0 + (v1 - v0) * (.03 + (P[..., 2] - lo[2] + (lo[1] - P[..., 1]) * .3) * s * .97).clip(0, 1)), -1)
    for tri in F:
        q = np.array([P[t] for t in tri]); n = np.array([N[t] for t in tri])
        if np.cross(q[1] - q[0], q[2] - q[0]) @ n.sum(0) < 0: tri = tri[::-1]
        I, J = zip(*tri); mesh.add(P[list(I), list(J)], N[list(I), list(J)], T[list(I), list(J)], C[list(I), list(J)])
    w = np.r_[np.arange(spokes), 0]; o = out[w]; rim = (P[4] * .7 + P[3] * .3) + [0, .014, 0]; hang = np.zeros_like(rim); far = drip * .85    # the fringe: it lies on what is below or hangs free where the stone falls away
    for i in range(spokes):
        s = P[5][i] + out[i] * far * .5; y = height(tris, s[0], s[2]); hang[i] = [s[0], y + .016, s[2]] if y is not None and rim[i, 1] - y < far * .9 else P[4][i] * [1, 0, 1] + out[i] * .045 + [0, rim[i, 1] - far, 0]
    rim, hang = rim[w], hang[w]
    run = np.r_[0, np.cumsum(np.linalg.norm(np.diff(rim, axis=0), axis=1))]; run = run / run[-1] * max(1, round(run[-1] / (drip * 1.05 * strip('hang')))); ribbon(mesh, rim, hang, unit(o + [0, 1.1, 0]), cell('hang'), run, lin(255, 255, 236) * 1.12 * tint, lin(236, 246, 226) * 1.05 * tint, (0., .5))


def blades(mesh, rng, spots, size=.20, tint=(1, 1, 1), lean=.35, which=((1, 3),), deep=.55):
    """Painted tufts, facing outwards. spots: (x, y, z, outward angle); which: pieces of the flower sheet to choose from."""
    for x, y, z, a in spots:
        i, j = which[rng.integers(len(which))]; k = size * rng.uniform(.75, 1.25); out = np.array([np.cos(a), 0, np.sin(a)]); g = rng.uniform(.88, 1.12) * np.array(tint)
        card(mesh, cell('blooms', i, j), (k * aspect('blooms', i, j), k), (x, y, z), out, np.array([0, 1, 0]) + out * lean, lin(255, 255, 236) * g * 1.1, (.05, 1.), .25, 2, normal=(out[0] * .3, 1, out[2] * .3), flip=rng.random() < .5, foot=lin(150, 178, 140) * g * deep / .55)


def boulder(index, foot):
    rng = np.random.default_rng(100 + index); rim = np.array(foot['rim']); peak = foot['peak']; rx, rz = np.abs(rim[:, 0]).max(), np.abs(rim[:, 1]).max(); mid = np.array([rim[:, 0].max() + rim[:, 0].min(), rim[:, 1].max() + rim[:, 1].min()]) / 2
    kind = index % 4; blocks = []                                   # 0 one great block, 1 two leaning together, 2 low slab with a shoulder, 3 a cluster
    if kind == 0: blocks = [((0, 0), (.92, .94), 1.08, 9), ((.62, -.42), (.36, .40), .52, 7)]
    elif kind == 1: blocks = [((-.20, .06), (.70, .84), 1.16, 8), ((.44, -.14), (.52, .66), .74, 7)]
    elif kind == 2: blocks = [((.04, .02), (.95, .92), .74, 9), ((-.30, -.12), (.52, .56), 1.10, 7), ((.60, .40), (.30, .32), .44, 6)]
    else: blocks = [((-.12, -.10), (.72, .72), 1.14, 8), ((.46, .24), (.46, .50), .80, 7), ((-.42, .52), (.38, .34), .50, 6)]
    body = Mesh()
    for (x, z), (a, b), h, sides in blocks:
        c = np.array([mid[0] + x * rx, 0, mid[1] + z * rz]); high = peak * h; q = cut(rng, (a * rx, b * rz), high, sides, 4 if h > .6 else 3)
        solid(body, shell(q, .017 if h > .6 else .013, 14., rng), paint(rng, high), brush(rng), at=c)
    block = body.packed()[0].copy(); whole = Mesh().join(body); (bx, bz), _, bh, _ = blocks[0]; r = min(rx, rz)
    cushion(whole, rng, block, (mid[0] + bx * rx + rng.uniform(-.08, .08), mid[1] + bz * rz + rng.uniform(-.06, .06)), r * rng.uniform(.50, .64), .040)
    if len(blocks) > 1: (x, z), (a, b), h, _ = blocks[1]; cushion(whole, rng, block, (mid[0] + x * rx, mid[1] + z * rz), r * rng.uniform(.22, .30), .030, 14, .10)
    for i in range(4):                                              # pebbles that broke off
        a = rng.uniform(0, 2 * np.pi); s = rng.uniform(.045, .095); at = np.array([mid[0] + np.cos(a) * rx * .99, -.012, mid[1] + np.sin(a) * rz * .99]); q = unit(rng.normal(size=(11, 3))) * [s, s * .62, s * .85] + [0, s * .30, 0]
        solid(whole, shell(q, s * .16), paint(rng, s, tint=(1.0, .98, .95)), brush(rng), at=at)
    bake(whole, .42, 40, foot=.16)
    ang = np.arange(9) * 2 * np.pi / 9 + rng.uniform(-.25, .25, 9); spots = []
    for a in ang:
        w = rng.uniform(.96, 1.06); spots.append((mid[0] + np.cos(a) * rx * w, -.015, mid[1] + np.sin(a) * rz * w, a))
    blades(whole, rng, spots, which=((1, 3), (1, 3), (1, 3), (0, 3), (3, 3))); top = []
    for a in ang[:4] + .3: blades(whole, rng, [(mid[0] + np.cos(a) * rx * 1.10, 0, mid[1] + np.sin(a) * rz * 1.10, a)], .115, which=(((1, 0), (6 // 2, 0))[index % 2], (1, 3)), lean=.6)
    for k in range(9):                                              # a small meadow on the moss, higher in the middle
        a = k * 2.4 + rng.uniform(-.4, .4); far = r * .46 * np.sqrt((k + 1.2) / 10); x, z = mid[0] + bx * rx + np.cos(a) * far, mid[1] + bz * rz + np.sin(a) * far; y = height(block, x, z)
        if y is not None: top.append((x, y + .020, z, a))
    blades(whole, rng, top[:3], .15, deep=.8); blades(whole, rng, top[3:7], .10, deep=.8, which=((1, 3), (1, 3), (3, 3))); blades(whole, rng, top[7:], .085, which=((1, 0), (1, 1), (3, 0)), lean=.7); return whole


def cobble(index):
    """Small rounded stones: companions of the boulders, bedding of the crystals and the pond's shore."""
    rng = np.random.default_rng(300 + index); m = Mesh(); s = np.array([.50, .36, .44]) * rng.uniform(.9, 1.1, 3); q = unit(rng.normal(size=(20, 3))) * s; q[:, 1] = np.maximum(q[:, 1], -.10) + .02
    solid(m, shell(q, .085, 24.), paint(rng, s[1], tint=(1.02, 1., .97)), brush(rng, metres=1.15, round=True)); p = m.packed()
    m.n = [unit(p[1] * .16 + .84 * unit((p[0] - [0, .04, 0]) / s ** 2))]; return bake(m, .3, 32, foot=.10)


def pebbles(index):
    """A handful of river pebbles pressed into the ground, for the edges of paths: about .3 m across, worn round, of the island's own warm greys."""
    from scipy.spatial import ConvexHull
    rng = np.random.default_rng(560 + index); m = Mesh(); a0 = rng.uniform(0, 6.28); tones = ((.86, .76, .62), (.74, .73, .73), (.92, .84, .68), (.64, .65, .70)); gold = np.pi * (3 - 5 ** .5)
    for i in range(3 + index % 3):
        s = (.105, .074, .056, .044, .034)[i] * rng.uniform(.9, 1.12); a = a0 + i * 2.2; at = np.array([np.cos(a), 0, np.sin(a)]) * (.03 if i == 0 else .10 + .035 * i) + [0, s * .06, 0]; k = np.arange(16) + .5; y = 1 - 2 * k / 16
        half = np.array([s * rng.uniform(1.0, 1.25), s * .50, s * rng.uniform(.78, .95)]); q = unit(np.stack((np.sqrt(1 - y * y) * np.cos(gold * k + a), y, np.sqrt(1 - y * y) * np.sin(gold * k + a)), 1) + rng.normal(0, .10, (16, 3))) * half; q = q[q[:, 1] > -s * .30]; h = ConvexHull(q); part = Mesh(); T = q[h.simplices]
        T = T[h.equations[:, 1] > -.55] if len(T) > 6 else T; N = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); T = np.where((np.einsum('ij,ij->i', N, T.mean(1) - q.mean(0)) < 0)[:, None, None], T[:, ::-1], T); tint = np.array(tones[(i + index) % 4])
        solid(part, [(t, 'face') for t in T], lambda p, n, k: tint * (.62 + .30 * np.clip(n[1], 0, 1)) * rng.uniform(.97, 1.03), brush(rng, metres=.7, round=True))
        c, z = np.cos(a * 1.7), np.sin(a * 1.7); part.n = [unit(.85 * unit(p / half ** 2) + .15 * n) for p, n in zip(part.p, part.n)]; m.join(part, np.array([[c, 0, z], [0, 1, 0], [-z, 0, c]]), at)
    return bake(m, .08, 24, foot=.03)


def hewn(index):
    """Two or three pieces already split off, pale inside: this stone is worth a pickaxe. Lies before a boulder, towards +z."""
    rng = np.random.default_rng(500 + index); m = Mesh(); fresh = np.array([1.16, 1.06, .92])
    for x, z, s, y in (((-.13, .02, .150, 0), (.13, -.03, .125, 0), (.02, .17, .085, 0)), ((-.10, .05, .135, 0), (.12, .02, .140, 0), (.03, -.02, .100, .125)))[index % 2]:
        c = box((s * rng.uniform(1.5, 1.8), s * rng.uniform(.95, 1.15), s * rng.uniform(1.1, 1.35)), taper=(.86, .84), rng=rng, rough=s * .10); solid(m, shell(c, .011), paint(rng, s, tint=fresh), brush(rng, metres=.6), euler(rng.uniform(-6, 6), rng.uniform(0, 90), rng.uniform(-7, 7)), (x, y - .012, z))
    for i in range(5):
        a = rng.uniform(0, 6.28); s = rng.uniform(.018, .034); q = unit(rng.normal(size=(9, 3))) * [s, s * .6, s]; solid(m, shell(q, s * .2), paint(rng, s, tint=fresh), brush(rng), at=(np.cos(a) * rng.uniform(.20, .32), s * .3, np.sin(a) * rng.uniform(.16, .28)))
    return bake(m, .16, 32, foot=.05)


def shard(mesh, rng, base, axis, high, radius, sides, deep):
    """One crystal: a prism that swells a little, a chisel point, every plane its own tone, light running along the edges.
    The colours are neutral; the material gives the hue (sea blue, or violet for the rare ones)."""
    a0 = rng.uniform(0, 6.28); a = a0 + (np.arange(sides) + rng.uniform(-.16, .16, sides)) * 2 * np.pi / sides; d = np.stack((np.cos(a), np.zeros(sides), np.sin(a)), 1); up = np.array([0, 1., 0])
    lean = rng.uniform(.20, .34); tip = up * high + d[0] * radius * lean; q = np.concatenate((d * radius * .80 - up * .07, d * radius + up * high * .30, d * radius * .96 + up * (high * (.70 + .10 * d @ d[0] * -1))[:, None], [tip, tip + (d[1] - d[0]) * radius * .16 - up * high * .012]))
    n = unit(np.asarray(axis, float)); side = unit(np.cross(n, [.2, 0, 1.])); rot = np.stack((side, n, np.cross(side, n)), 1); tone = {}
    def colour(p, m, kind):
        t = np.clip(p[:, 1:2] / high, 0, 1); c = np.array(deep) * (1 - t ** .75) + 1.02 * t ** .75; c = c + np.clip((t - .55) / .45, 0, 1) ** 1.5 * [.34, .30, .24]
        return np.minimum(2, 2.0 * c * (rng.uniform(.74, 1.12) if kind == 'face' else rng.uniform(1.30, 1.50)))
    return solid(mesh, shell(q, radius * .085), colour, brush(rng, metres=.75), rot, base)


def crystal(index):
    rng = np.random.default_rng(700 + index); m = Mesh(); deep = (.26, .34, .44); a0 = rng.uniform(0, 6.28); count = 5 + index % 2
    shard(m, rng, (0, 0, 0), (rng.uniform(-.10, .10), 1, rng.uniform(-.10, .10)), rng.uniform(.84, .98), .150, 6, deep)
    for i in range(count):
        a = a0 + i * 2 * np.pi / count + rng.uniform(-.25, .25); o = np.array([np.cos(a), 0, np.sin(a)]); big = i % 2 == 0; t = np.radians(rng.uniform(17, 27) if big else rng.uniform(34, 50))
        shard(m, rng, o * (.115 if big else .16), o * np.sin(t) + [0, np.cos(t), 0], rng.uniform(.50, .68) if big else rng.uniform(.26, .38), rng.uniform(.088, .108) if big else rng.uniform(.058, .074), 6 if big else 5, deep)
    return bake(m, .22, 36, shade=lin(96, 104, 150), low=.18, foot=.07, foot_tint=lin(150, 150, 190))


def bed(index, dry=True):
    """Stones the crystals grow out of; on land with tufts and a few star flowers between them."""
    rng = np.random.default_rng(800 + index); m = Mesh(); a0 = rng.uniform(0, 6.28); n = 6; spots = []
    for i in range(n):
        a = a0 + i * 2 * np.pi / n + rng.uniform(-.2, .2); r = rng.uniform(.25, .34); s = np.array([rng.uniform(.105, .155), rng.uniform(.070, .105), rng.uniform(.095, .135)]); q = unit(rng.normal(size=(15, 3))) * s; at = np.array([np.cos(a) * r, s[1] * .42, np.sin(a) * r]); solid(m, shell(q, .016, 18.), paint(rng, s[1] * 2, tint=(.99, 1., 1.02)), brush(rng, metres=.7, round=True), euler(0, rng.uniform(0, 360), 0), at)
        spots.append((np.cos(a + .52) * .37, -.01, np.sin(a + .52) * .37, a + .52))
    bake(m, .20, 36, foot=.08)
    if dry: blades(m, rng, spots, .15, which=((1, 3), (1, 3), (0, 3))); blades(m, rng, [(np.cos(a) * .44, 0, np.sin(a) * .44, a) for a in rng.uniform(0, 6.28, 3)], .085, which=((1, 1), (3, 0)), lean=.8)
    return m


SAND = [lin(*c) / lin(176, 178, 186) for c in ((236, 196, 134), (214, 164, 108), (182, 132, 100), (228, 184, 124))]; RIM = lin(255, 228, 176) / lin(176, 178, 186); WARMER = np.array([1.10, 1.0, .84])


def crag(index):
    """Ledges of weathered sandstone under the turf: x along the island's edge, z outwards, top at y = 0, the back buried in the wall. Every
    ledge has a broken front of seven or eight planes and a belly; they are shoved sideways against each other, with a loose block beside."""
    rng = np.random.default_rng(900 + index); m = Mesh(); y, w, d, x0 = 0., rng.uniform(.95, 1.2), rng.uniform(.60, .72), 0.; order = rng.permutation(4); hand = rng.choice([-1, 1])
    def ledge(w, d, h, x0, z0, y, tint, roll=0.):
        n = int(rng.integers(7, 9)); a = np.radians(np.clip(np.linspace(6, 174, n) + rng.uniform(-10, 10, n), 3, 177)); r = rng.uniform(.80, 1.12, n); ring = np.concatenate((np.stack((np.cos(a) * w / 2 * r, (np.sin(a) * r - .40) * d * .86), 1), [[-w * .42, -d * .55], [w * .42, -d * .55]])); K = len(ring); push = rng.uniform(-.05, .05, (3, 1, 2)) * [w, d]
        q = np.concatenate([np.stack((ring[:, 0] * s, np.full(K, -h * t), ring[:, 1] * s), 1) + np.array([p[0, 0], 0, p[0, 1]]) + rng.uniform(-j, j, (K, 3)) for (t, s, j), p in zip(((0, rng.uniform(.84, .94), .022), (rng.uniform(.35, .6), 1.04, .026), (1, rng.uniform(.70, .88), .034)), push)])
        def colour(p, n, kind):
            up = np.clip(n[1], 0, 1); down = np.clip(-n[1], 0, 1); g = rng.uniform(.86, 1.08) * (.78 + .22 * np.clip(1 + p[:, 1:2] / h, 0, 1)); return tint * g * (1 + .20 * up - .20 * down) if kind == 'face' else (tint * .70 + RIM * .30) * g * (1.04 + .16 * up - .10 * down)
        solid(m, shell(q, .014, 15., rng), colour, brush(rng, metres=.95), euler(0, 0, roll), at=(x0, y, z0))
    for k in range(2 + (index % 4 > 1)):
        h = rng.uniform(.24, .42); ledge(w, d, h, x0, 0, y, SAND[order[k]], hand * rng.uniform(-4, 6)); y -= h * .90; x0 += hand * w * rng.uniform(.10, .22) * (-1) ** k; w *= rng.uniform(.62, .84); d *= rng.uniform(.80, .97)
    ledge(rng.uniform(.34, .46), .46, rng.uniform(.34, .52), -hand * rng.uniform(.50, .62), .02, -rng.uniform(.06, .14), SAND[order[3]], hand * rng.uniform(4, 12))
    bake(m, .26, 36, shade=lin(146, 116, 122), ground=False); s = np.clip((-m.p[0][..., 1:2] - .02) / .42, 0, 1); m.c = [m.c[0] * WARMER * (lin(186, 166, 158) + (1 - lin(186, 166, 158)) * s)]; return m    # under the turf it is shady


if __name__ == '__main__':
    feet = json.loads(FEET.read_text()); only = sys.argv[1:]
    for name, make, count in (('rock', lambda i: boulder(i, feet[i]), 12), ('cobble', cobble, 4), ('pebbles', pebbles, 4), ('hewn', hewn, 2), ('crystal', crystal, 6), ('bed', bed, 3), ('shoal', lambda i: bed(i, False), 2), ('crag', crag, 4)):
        for i in range(count):
            if not only or name in only or f'{name}_{i}' in only: write(f'{name}_{i}', make(i))
