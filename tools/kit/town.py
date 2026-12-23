"""python -B tools/kit/town.py [name ...]: the street furniture of the little town: bench, lamp, notice board, market stall, folding sign, bridge gate with its
wind chime, garden fence, cabbages. They stood there as boxes and cylinders before (Editor/LingmuScenes.cs, BuildTownStreet).

One hand made them all: thick boards of warm wood with worn pale edges, cloud curls on arms and crests, pegs instead of screws, rope where two logs meet,
rose and cream cloth. Every piece faces -z (towards the walk) and stands on y = 0."""
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import aspect, cell
from kit import Mesh, bake, box, card, euler, lin, shell, skin, solid, tone, tube, turn, unit, write
from timber import BARK, BARK_LOW, EDGE, SAWN, UP, bloom, disc, grain, wood

CLOTH, CLAY, IRON = (186, 174, 160), (188, 176, 164), (150, 150, 156)
CREAM, ROSE, TEAL, HONEY, LEAFY, BRASS = (252, 240, 216), (222, 108, 98), (96, 160, 152), (246, 196, 104), (140, 176, 92), (226, 178, 92)


# ---- boards cut to any outline --------------------------------------------------------------------------------------------------------
def ears(q):
    """Triangles of a simple polygon given counter-clockwise."""
    idx, out = list(range(len(q))), []
    cross = lambda a, b, c: (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
    while len(idx) > 3:
        best = None
        for i in range(len(idx)):
            a, b, c = idx[i - 1], idx[i], idx[(i + 1) % len(idx)]; A, B, C = q[a], q[b], q[c]; s = cross(A, B, C)
            if s <= 1e-12: continue
            if any(cross(A, B, q[p]) > -1e-12 and cross(B, C, q[p]) > -1e-12 and cross(C, A, q[p]) > -1e-12 for p in idx if p not in (a, b, c)): continue
            la, lb, lc = np.linalg.norm(A - B), np.linalg.norm(B - C), np.linalg.norm(C - A); score = s / (la * la + lb * lb + lc * lc)    # the roundest ear first
            if best is None or score > best[0]: best = (score, i, (a, b, c))
        if best is None: break
        out.append(best[2]); idx.pop(best[1])
    if len(idx) == 3: out.append(tuple(idx))
    return np.array(out)


def arc(cx, cy, r, a0, a1, n): a = np.radians(np.linspace(a0, a1, n)); return np.stack((cx + r * np.cos(a), cy + r * np.sin(a)), 1)


def plate(mesh, outline, depth, bevel=.012, paint=None, uv=None, rot=None, at=(0, 0, 0), back=True, sharp=38.):
    """A board as thick as depth (z = -depth/2 is its front), cut along an outline in x and y, every edge worn. Round outlines are shaded round.
    paint and uv as in kit.solid. back=False leaves out what nobody sees."""
    q = np.asarray(outline, float); rot = np.eye(3) if rot is None else rot; at = np.asarray(at, float)
    if np.sum(q[:, 0] * np.roll(q[:, 1], -1) - np.roll(q[:, 0], -1) * q[:, 1]) < 0: q = q[::-1]
    n = len(q); e = unit(np.roll(q, -1, 0) - q); out = np.stack((e[:, 1], -e[:, 0]), 1); before = np.roll(out, 1, 0); mid = unit(out + before); k = np.maximum(.45, (mid * out).sum(1))
    inner = q - mid * (bevel / k)[:, None]; tri = ears(inner); soft = np.degrees(np.arccos(np.clip((out * before).sum(1), -1, 1))) < sharp
    first, last = np.where(soft[:, None], mid, out), np.where(np.roll(soft, -1)[:, None], np.roll(mid, -1, 0), out)      # normals at the two ends of edge i
    z = lambda p, d: np.concatenate((p, np.full((len(p), 1), d)), 1); h = depth / 2
    def put(P, N, kind, C=None):
        for a, nn in zip(P, N): c = np.broadcast_to(paint(a, unit(nn.mean(0)), kind), (3, 3)); mesh.add([a @ rot.T + at], [unit(nn) @ rot.T], [uv(a, unit(nn.mean(0)), kind)], [c])
    for side, d in ((-1, -h), (1, h)):
        if side > 0 and not back: continue
        f = z(inner, d); t = tri if side > 0 else tri[:, ::-1]; nn = np.array([0, 0, side], float)
        P = f[t]; T = uv(f, nn, 'face'); C = np.broadcast_to(paint(f, nn, 'face'), (n, 3)); mesh.add(P @ rot.T + at, nn @ rot.T, T[t], C[t])
        o, i2 = z(q, d - side * bevel), f
        for i in range(n):
            j = (i + 1) % n; a0, a1 = np.r_[first[i], side], np.r_[last[i], side]; w = [(o[i], a0), (o[j], a1), (i2[j], a1), (i2[i], a0)]
            for tr in ((0, 1, 2), (0, 2, 3)):
                p = np.array([w[x][0] for x in tr]); m = np.array([w[x][1] for x in tr])
                if np.cross(p[1] - p[0], p[2] - p[0]) @ m.sum(0) < 0: p, m = p[::-1], m[::-1]
                put([p], [m], 'edge')
    if depth > 2.2 * bevel:
        a, b = z(q, -h + bevel), z(q, h - bevel)
        for i in range(n):
            j = (i + 1) % n; n0, n1 = np.r_[first[i], 0], np.r_[last[i], 0]; w = [(a[i], n0), (a[j], n1), (b[j], n1), (b[i], n0)]
            for tr in ((0, 1, 2), (0, 2, 3)):
                p = np.array([w[x][0] for x in tr]); m = np.array([w[x][1] for x in tr])
                if np.cross(p[1] - p[0], p[2] - p[0]) @ m.sum(0) < 0: p, m = p[::-1], m[::-1]
                put([p], [m], 'face')
    return mesh


def boards(rng, row, along=0, metres=1.9, across=.20):
    """The grain of a painted board along one axis of the piece."""
    u0, v0, u1, v1 = cell('planks', 0, row); s = rng.uniform(.2, 1.2)
    def uv(q, n, kind):
        a = np.zeros(3); a[along] = 1
        if abs(n @ a) > .8: return np.stack((s + q[:, (along + 1) % 3] / metres, v0 + (v1 - v0) * np.clip(.5 + q[:, (along + 2) % 3] * 3, .06, .94)), 1)
        side = unit(np.cross(n, a)); side = side * (1 if side.sum() > 0 else -1); d = q @ side; f = ((d - DATUM[0]) / across) if DATUM else (d - d.min()) / max(across, np.ptp(d) * 1.02)
        return np.stack((s + q[:, along] / metres, v0 + (v1 - v0) * (.06 + .88 * np.clip(f - np.floor(f.min()), 0, 1))), 1)
    DATUM = None; return uv


def swatch(name, rng, metres=.6):
    """A quiet piece of a painted sheet, for cloth, plaster, metal and paper."""
    u0, v0, u1, v1 = cell(name, inset=10); a, b = rng.uniform(.0, .35), rng.uniform(.0, .35)
    def uv(q, n, kind):
        i = np.argsort(-np.abs(n)); x, y = q[:, i[1]], q[:, i[2]]; f = lambda t, s: np.clip(s + .3 + t / metres, .02, .98); return np.stack((u0 + (u1 - u0) * f(x, a), v0 + (v1 - v0) * f(y, b)), 1)
    return uv


def paintwork(mean, rgb, edge=1.22, top=.14):
    """One colour of paint, paler where the edge is worn."""
    c = np.minimum(2, tone(mean, *rgb))
    return lambda q, n, kind: np.minimum(2, c * ((1 + top * n[1]) if kind == 'face' else edge * (1 + .10 * n[1]) + .02))


def ball(mesh, at, size, colour, name='clay', rings=5, sides=8, squash=0., ribs=0, dark=.62, rot=None, dimple=0.):
    """A fruit, a peg or a knob: smooth, dark below, light on top. ribs: lobes of a pumpkin; dimple: how far the top sinks in."""
    size = np.broadcast_to(np.asarray(size, float), 3); a = np.linspace(-90, 90, rings + 2)[1:-1] * np.pi / 180; t = np.linspace(0, 2 * np.pi, sides + 1); lob = 1 + (.09 * np.cos(ribs * t) if ribs else 0 * t); rot = np.eye(3) if rot is None else rot
    P = np.stack([np.stack((np.cos(x) * np.cos(t) * lob, np.full(sides + 1, np.sin(x) - dimple * max(0, np.sin(x)) ** 6), np.cos(x) * np.sin(t) * lob), 1) for x in a]); N = unit(P / size[None, None]); u0, v0, u1, v1 = cell(name, inset=12)
    C = np.asarray(colour) * (dark + (1.12 - dark) * (np.sin(a)[:, None, None] * .5 + .5)); T = np.stack((np.broadcast_to(u0 + (u1 - u0) * (np.abs(t / np.pi - 1)), P.shape[:2]), np.broadcast_to(v0 + (v1 - v0) * np.linspace(.05, .95, rings)[:, None], P.shape[:2])), -1)
    pos = (P * size) @ rot.T + np.asarray(at, float); lid = (1 - np.sin(a[-1])) * size[1]
    return skin(mesh, pos, N @ rot.T, T, np.broadcast_to(C, P.shape), close=((1 - abs(np.sin(a[0]))) * size[1], lid - dimple * size[1] * 1.0))


def pole(mesh, rng, path, radius, sides=9, name='bark', tint=(1, 1, 1), ends=True, low=None, wob=.04):
    """A log or a turned post along a path, year rings at its ends."""
    path = np.asarray(path, float); radius = np.broadcast_to(np.asarray(radius, float), len(path)); pos, nrm, run = tube(path, radius, sides); m = pos.shape[1]; s = np.linspace(0, 1, m); t = np.linspace(0, 2 * np.pi, m)
    lob = 1 + wob * (np.sin(3 * t + rng.uniform(0, 6)) * .6 + np.sin(5 * t) * .4); pos = path[:, None] + (pos - path[:, None]) * lob[None, :, None]; grad = nrm[..., 1:2] * .5 + .5; tint = np.array(tint, float)
    if name == 'bark': u0, v0, u1, v1 = cell('bark'); v = v0 + (v1 - v0) * (.04 + .92 * np.abs(2 * s - 1)); c = (BARK_LOW * 1.25 * (1 - grad) + BARK * grad) * tint; scale = 1.3
    else: u0, v0, u1, v1 = cell('planks', 0, int(name)); v = v0 + (v1 - v0) * (.08 + .84 * np.abs(2 * s - 1)); c = lin(255, 246, 230) * tint * (.80 + .32 * grad); scale = 1.9
    if low is not None: k = np.clip(path[:, 1] / low, 0, 1)[:, None, None]; c = np.broadcast_to(c, pos.shape) * (.62 + .38 * k)
    skin(mesh, pos, nrm, np.stack((np.broadcast_to(run[:, None] / scale + rng.uniform(0, 1), pos.shape[:2]), np.broadcast_to(v, pos.shape[:2])), -1), np.broadcast_to(c, pos.shape), close=(None, None))
    if ends:
        for e, o in ((0, 1), (-1, -2)):
            way = unit(path[e] - path[o]); r = np.linalg.norm(pos[e][:-1] - path[e], axis=1); rim = pos[e]; inner = path[e] + (rim - path[e]) * .84 + way * radius[e] * .12; mid = path[e] + way * radius[e] * .12; cu0, cv0, cu1, cv1 = cell('rings', inset=12); cc = np.array([(cu0 + cu1) / 2, (cv0 + cv1) / 2]); hh = np.array([(cu1 - cu0) / 2, (cv1 - cv0) / 2]) * .95; ring = cc + np.stack((np.cos(t), np.sin(t)), 1) * hh
            for i in range(m - 1):
                for p, tt, col, nn in (([rim[i], rim[i + 1], inner[i + 1]], [ring[i], ring[i + 1], ring[i + 1]], EDGE * 1.18, None), ([rim[i], inner[i + 1], inner[i]], [ring[i], ring[i + 1], ring[i]], EDGE * 1.18, None), ([mid, inner[i], inner[i + 1]], [cc, ring[i] * .84 + cc * .16, ring[i + 1] * .84 + cc * .16], SAWN * 1.12, way)):
                    p = np.array(p); nn = unit(way + unit(p.mean(0) - path[e]) * .8) if nn is None else nn; order = slice(None) if np.cross(p[1] - p[0], p[2] - p[0]) @ way > 0 else slice(None, None, -1); mesh.add([p[order]], nn, [np.array(tt)[order]], col * tint)
    return mesh


def rope(mesh, path, r=.016, sides=5, tint=1.):
    path = np.asarray(path, float); n = len(path); pos, nrm, run = tube(path, r, sides); u0, v0, u1, v1 = cell('rope', inset=8); f = np.abs((run / .22) % 2 - 1); s = np.linspace(0, 1, sides + 1)
    uv = np.stack((np.broadcast_to((u0 + (u1 - u0) * (.04 + .92 * f))[:, None], (n, sides + 1)), np.broadcast_to(v0 + (v1 - v0) * (.1 + .4 * s), (n, sides + 1))), -1)
    return skin(mesh, pos, nrm, uv, lin(255, 246, 224) * tint * (.78 + .40 * (nrm[..., 1:2] * .5 + .5)), close=(r * .5, r * .5))


def lashing(mesh, rng, at, axis, r, turns=3, thick=.02, tint=1.):
    """Rope wound round a log whose axis runs along `axis`."""
    a = unit(np.array(axis, float)); u = unit(np.cross(a, [.2, .3, 1] if abs(a[2]) < .8 else [1, .2, 0])); v = np.cross(a, u); n = turns * 9 + 1; t = np.linspace(0, turns * 2 * np.pi, n)
    p = np.asarray(at) + np.outer(np.cos(t), u) * (r + thick * .55) + np.outer(np.sin(t), v) * (r + thick * .55) + np.outer((t / (2 * np.pi) - turns / 2) * thick * 1.85 + .003 * np.sin(t * 3 + rng.uniform(0, 6)), a); return rope(mesh, p, thick, 5, tint)


def star(r=1., inner=.52, points=5, turn_=90.): a = np.radians(turn_ + np.arange(points * 2) * 180 / points); k = np.where(np.arange(points * 2) % 2, inner, 1.) * r; return np.stack((np.cos(a) * k, np.sin(a) * k), 1)


def cloud(w, h, lobes, base=0., n=5):
    """The curly top of a board: from the left foot over round lobes to the right one. lobes: (centre as a share of w, radius, height of the centre)."""
    pts = []; x = np.linspace(-w / 2, w / 2, 181); y = np.full(181, -1.)
    for c, r, cy in lobes: d = r * r - (x - c * w) ** 2; y = np.maximum(y, np.where(d > 0, cy + np.sqrt(np.maximum(d, 0)), -1))
    y = np.maximum(y, h); keep = [0]                                # straight runs need no points in between
    for i in range(1, 180):
        a, b = np.array([x[i] - x[keep[-1]], y[i] - y[keep[-1]]]), np.array([x[i + 1] - x[i], y[i + 1] - y[i]]); bend = np.degrees(abs(np.arctan2(a[0] * b[1] - a[1] * b[0], a @ b)))
        if bend > 17: keep.append(i)
    keep.append(180); top = np.stack((x[keep], y[keep]), 1); return np.concatenate(([[-w / 2, base]], top[top[:, 1] > base + 1e-3], [[w / 2, base]]))[::-1]


def tiles(mesh, rng, width, rows, count, origin, right, down, colours, tile=(.0, .0), thick=.026, lift=.010, over=1.30, start=0, tilts=(4.5, 7.5)):
    """Rows of round-ended shingles on a slope. origin: the middle of its upper edge."""
    right, down = unit(np.array(right, float)), unit(np.array(down, float)); out = unit(np.cross(down, right)); out = out if out[1] > 0 else -out; w = width / count; h = tile[1]; R = np.stack((right, -down, np.cross(right, -down)), 1); flip = R[:, 2] @ out > 0
    for r in range(rows):
        odd = (r + start) % 2; m = count + odd
        for i in range(m):
            half = odd and i in (0, m - 1); x = (i - (m - 1) / 2) * w; wide = w * .97; o = np.concatenate(([[wide / 2, 0]], arc(0, -h * over + wide * .42, wide * .5, 0, -180, 6) * [1, .84] + [0, (-h * over + wide * .42) * .16], [[-wide / 2, 0]]))
            if half: o = o[np.r_[0:len(o)]]; o[:, 0] = np.clip(o[:, 0], *((-9, 9) if not odd else ((-w * .02, 9) if i == 0 else (-9, w * .02)))); o = o[np.r_[True, np.linalg.norm(np.diff(o, axis=0), axis=1) > 1e-4]]
            tilt = turn((1, 0, 0), (-1 if flip else 1) * rng.uniform(*tilts)) @ turn((0, 0, 1), rng.uniform(-1.8, 1.8)); c = np.minimum(2, tone(CLAY, *colours[int(rng.integers(len(colours)))]) * rng.uniform(.93, 1.07)); S = R @ np.diag([1, 1, -1. if flip else 1.])
            o = o if np.linalg.det(S) > 0 else o; q = Mesh(); plate(q, o, thick, .008, lambda p, n, k, c=c: np.minimum(2, c * ((1.0 + .16 * np.clip(-p[:, 1:2] / h, 0, 1.2)) if k == 'face' else 1.32)), swatch('clay', rng, .5), tilt, back=False)
            at = np.asarray(origin) + right * x + down * (r * h) + out * (lift + thick * .5)
            for P, N, T, C, W, L in zip(q.p, q.n, q.uv, q.c, q.w, q.layer):
                P, N = P @ S.T + at, N @ S.T
                if np.linalg.det(S) < 0: P, N, T, C, W = P[:, ::-1], N[:, ::-1], T[:, ::-1], C[:, ::-1], W[:, ::-1]
                mesh.p.append(P); mesh.n.append(N); mesh.uv.append(T); mesh.c.append(C); mesh.w.append(W); mesh.layer.append(L)
    return mesh


def pegs(mesh, spots, r=.017, tint=1.):
    for p, way in spots:
        way = unit(np.array(way, float)); q = Mesh(); ball(q, (0, 0, 0), (r, r * .62, r), lin(250, 222, 176) * 1.25 * tint, rings=2, sides=6, dark=.85); a = unit(np.cross(way, [.3, .2, 1])); mesh.join(q, np.stack((a, way, np.cross(a, way)), 1), p)


def plank(mesh, rng, size, at=(0, 0, 0), rot=None, row=2, bevel=.012, tint=(1, 1, 1), rough=.003, taper=(1, 1)):
    """A sawn board or post, standing on `at`; the grain follows its longest side."""
    size = np.asarray(size, float); a = int(np.argmax(size)); q = box(size, (0, 0, 0), taper, 0, rng, rough); return solid(mesh, shell(q, bevel), wood(rng, tint), boards(rng, row, a, 1.9, max(.12, np.sort(size)[1] * 1.05)), rot, at)


# ---- the pieces ----------------------------------------------------------------------------------------------------------------------------
def pillow(mesh, rng, at, size, rgb, rot=None, band=None):
    """A soft cushion: pinched corners, a round belly."""
    n = 9; a = np.linspace(-1, 1, n); X, Z = np.meshgrid(a, a, indexing='ij'); puff = (1 - np.abs(X) ** 3.2) * (1 - np.abs(Z) ** 3.2); pinch = 1 - .10 * (1 - np.abs(X) ** 2) * np.abs(Z) ** 4 - .10 * (1 - np.abs(Z) ** 2) * np.abs(X) ** 4; rot = np.eye(3) if rot is None else rot; uvf = swatch('cloth', rng, max(size[0], size[2]) * 1.5)
    for side in (1, -1):
        P = np.stack((X * size[0] / 2 * pinch, side * puff ** .55 * size[1] / 2, Z * size[2] / 2 * pinch), -1); gx, gz = np.gradient(P, axis=0), np.gradient(P, axis=1); N = unit(np.cross(gz, gx) * side); base = np.minimum(2, tone(CLOTH, *rgb)); c = np.broadcast_to(base * (.80 + .30 * (side * .5 + .5)), P.shape).copy()
        if band is not None: c[(np.abs(X) < .30)] = np.minimum(2, tone(CLOTH, *band)) * (.80 + .30 * (side * .5 + .5))
        T = uvf(P.reshape(-1, 3), np.array([0, 1., 0]), 'face').reshape(n, n, 2)
        for i in range(n - 1):
            for j in range(n - 1):
                for tr in (((i, j), (i, j + 1), (i + 1, j + 1)), ((i, j), (i + 1, j + 1), (i + 1, j))):
                    x, y = zip(*tr); p, m = P[list(x), list(y)], N[list(x), list(y)]
                    if np.cross(p[1] - p[0], p[2] - p[0]) @ m.sum(0) < 0: x, y = x[::-1], y[::-1]
                    mesh.add([P[list(x), list(y)] @ rot.T + at], [N[list(x), list(y)] @ rot.T], [T[list(x), list(y)]], [c[list(x), list(y)]])
    return mesh


def bench(seed=71):
    rng = np.random.default_rng(seed); m = Mesh(); side = turn((0, 1, 0), 90)     # plates drawn in (z, y) stand across the bench
    lean = turn((1, 0, 0), 9)
    for s in (-1, 1):
        x = s * .70; put = lambda o, d, row, along=1, z=0., y=0., r=np.eye(3): plate(m, o, d, .013, wood(rng, (1, .97, .93)), boards(rng, row, along), side @ r, (x, y, z))
        put(np.array([[-.050, 0], [.050, 0], [.046, .60], [-.046, .60]]), .082, 4, z=-.205)                                    # front leg
        post = np.concatenate(([[-.052, 0], [.052, 0], [.050, .86]], arc(0, .86, .050, 0, 180, 5)[1:])); plate(m, post, .082, .013, wood(rng, (1, .97, .93)), boards(rng, 4, 1), side @ turn((0, 0, 1), -8), (x, -.004, .150))      # back post
        put(np.array([[-.17, 0], [.17, 0], [.17, .085], [-.17, .085]]), .060, 4, 0, z=-.03, y=.310)                          # rail under the seat
        curl = np.concatenate((arc(-.235, .012, .058, -70, -290, 8), [[-.10, .046], [.06, .046], [.215, .040], [.215, -.022], [.02, -.024], [-.13, -.018]])); plate(m, curl, .115, .015, wood(rng, (1.04, 1.02, .98)), boards(rng, 2, 0), side, (x, .625, -.030))    # arm with its curl
        pegs(m, [((x + s * .058, .635, -.245), (s, 0, 0)), ((x + s * .042, .355, -.205), (s, 0, 0)), ((x + s * .042, .355, .175), (s, 0, 0))], .018)
    for i, z in enumerate((-.205, -.050, .105)): plank(m, rng, (1.58, .048, .146), (rng.uniform(-.006, .006), .395 + (.006 if i == 0 else 0), z), None, (2, 1, 2)[i], .014, rough=.004)
    back = lambda o, y, z, row: plate(m, o, .046, .013, wood(rng, (1.02, 1, .96)), boards(rng, row, 0, 1.9, .30), lean, (0, y, z))
    back(np.array([[-.73, -.062], [.73, -.062], [.73, .062], [-.73, .062]]), .565, .165, 3)
    back(cloud(1.50, .10, [(0, .175, .115), (-.155, .125, .085), (.155, .125, .085), (-.30, .085, .055), (.30, .085, .055)]), .665, .176, 2)
    q = Mesh(); plate(q, star(.066, .56), .026, .008, paintwork(CLAY, CREAM), swatch('clay', rng), back=False); m.join(q, lean, (0, .822, .172))
    pillow(m, rng, (-.40, .515, -.035), (.36, .135, .33), ROSE, euler(-6, 9, 0), CREAM)
    return bake(m, .34, 40, foot=.12)


def lantern(m, rng, at, scale=1., cap=((176, 92, 74), (196, 108, 84))):
    """The cage of a hanging lantern, its glass is a piece of its own (glass). at: middle of the glass."""
    at = np.asarray(at, float); s = scale; dark = wood(rng, (.98, .94, .90)); g = lambda: grain(rng, 5, 1.6, .12)
    for y, r, h in ((-.128, .092, .026), (.112, .098, .024)):
        a = np.linspace(0, 2 * np.pi, 9)[:-1] + np.pi / 8; q = np.array([[np.cos(t) * r * s * k, d * s, np.sin(t) * r * s * k] for d, k in ((0, 1.), (h, .92)) for t in a]); solid(m, shell(q, .006 * s), dark, g(), None, at + [0, y * s, 0])
    for t in np.arange(4) * np.pi / 2 + np.pi / 4: solid(m, shell(box((.017 * s, .236 * s, .017 * s)), .004 * s), dark, g(), turn((0, 1, 0), np.degrees(-t)), at + [np.cos(t) * .078 * s, -.112 * s, np.sin(t) * .078 * s])
    prof = [(.150, .128), (.156, .142), (.118, .196), (.066, .236), (.030, .252)]; t = np.linspace(0, 2 * np.pi, 9); P = np.stack([np.stack((np.cos(t) * r * s, np.full(9, y * s), np.sin(t) * r * s), 1) for r, y in prof]) + at; N = np.stack([np.stack((np.cos(t) * a, np.full(9, b), np.sin(t) * a), 1) for a, b in ((.6, -.8), (.9, .3), (.6, .8), (.5, .86), (.2, .98))])
    u0, v0, u1, v1 = cell('clay', inset=12); T = np.stack((np.broadcast_to(u0 + (u1 - u0) * np.abs(t / np.pi - 1), (5, 9)), np.broadcast_to(v0 + (v1 - v0) * np.linspace(.1, .9, 5)[:, None], (5, 9))), -1); c = np.minimum(2, tone(CLAY, *cap[1])); k = np.array([.62, 1.34, 1.0, 1.08, 1.3])[:, None, None] * (1 + .07 * np.cos(4 * t))[None, :, None]; skin(m, P, unit(N), T, np.broadcast_to(np.minimum(2, c * k), P.shape), close=(-.004, .004))
    ball(m, at + [0, .268 * s, 0], .024 * s, tone(CLAY, *BRASS), rings=3, sides=6); return m


def glass(seed=0):
    """The lit body of a lantern, drawn with the glowing material: a small barrel, brighter in the middle."""
    m = Mesh(); t = np.linspace(0, 2 * np.pi, 11); prof = [(.050, -.102), (.070, -.070), (.078, 0), (.070, .070), (.050, .108)]; P = np.stack([np.stack((np.cos(t) * r, np.full(11, y), np.sin(t) * r), 1) for r, y in prof]); N = np.broadcast_to(np.stack((np.cos(t), 0 * t, np.sin(t)), 1), P.shape); u0, v0, u1, v1 = cell('clay', inset=20)
    T = np.broadcast_to([(u0 + u1) / 2, (v0 + v1) / 2], P.shape[:2] + (2,)); return skin(m, P, N, T, np.broadcast_to(np.array([.72, .95, 1.1, .98, .80])[:, None, None] * np.ones(3), P.shape), close=(0, 0))


def lamp(seed=81):
    """A lamp post: a leaning pole on three stones, an arm with a cloud curl, a lantern on a short rope. The glass hangs at LAMP."""
    rng = np.random.default_rng(seed); m = Mesh(); y = np.array([0, .12, .55, 1.0, 1.42, 1.80]); pole(m, rng, np.stack((-.02 * np.sin(y * 1.6), y, 0 * y), 1), [.092, .074, .066, .061, .056, .052], 9, '5', (1.12, 1.06, 1.0), low=.35)
    ball(m, (-.005, 1.840, 0), (.066, .054, .066), tone(CLAY, *BRASS), rings=3, sides=8); lashing(m, rng, (-.018, 1.02, 0), (0, 1, 0), .063, 4, .015); lashing(m, rng, (-.012, 1.555, 0), (0, 1, 0), .057, 3, .015)
    o = np.concatenate(([[-.02, .000], [.06, -.045], [.18, -.030]], arc(.335, .010, .060, -120, 100, 8), [[.20, .062], [.06, .060], [-.02, .068]])); plate(m, o, .046, .011, wood(rng, (1.02, .98, .94)), boards(rng, 4, 0), None, (0, 1.655, 0))
    b = np.array([[.02, 0], [.05, 0], [.17, .125], [.125, .135]]); plate(m, b, .034, .008, wood(rng, (.98, .94, .90)), boards(rng, 5, 0), None, (0, 1.50, 0)); pegs(m, [((.335, 1.665, -.025), (0, 0, -1)), ((.02, 1.690, -.025), (0, 0, -1))], .015)
    rope(m, [LAMP + [0, .30, 0], (.315, 1.655, 0)], .009, 5); lantern(m, rng, LAMP, 1.12)
    for i, a in enumerate((.4, 2.4, 4.5)): stone(m, rng, (np.cos(a) * .105, 0, np.sin(a) * .105), (.125, .085, .105), 60 * i)
    return bake(m, .30, 40, foot=.12)


LAMP = np.array([.315, 1.335, 0])


def stone(m, rng, at, size, yaw=0.):
    """A pebble with worn edges, half sunk."""
    v = unit(rng.normal(size=(26, 3))); v = v[v[:, 1] > -.5] * [1, 1, 1] * np.asarray(size) * rng.uniform(.86, 1.05, (int((v[:, 1] > -.5).sum()), 1)); u0, v0, u1, v1 = cell('rock', inset=20); s = rng.uniform(.1, .6, 2); g = rng.uniform(.90, 1.10)
    paint = lambda q, n, k: np.minimum(2, np.array([1.16, 1.06, .92]) * g * (lin(214, 214, 224) * (1.0 + .34 * n[1]) if k == 'face' else lin(250, 246, 236) * (1.12 + .3 * max(0, n[1])))); uv = lambda q, n, k: np.stack((u0 + (u1 - u0) * np.clip(s[0] + q[:, 0] * .9 + q[:, 1] * .3, .02, .98), v0 + (v1 - v0) * np.clip(s[1] + q[:, 2] * .9 + q[:, 1] * .3, .02, .98)), 1)
    return solid(m, shell(v, .012, 24.), paint, uv, turn((0, 1, 0), yaw), at)


def note(m, rng, at, size, rgb, tilt, drawing):
    """A sheet of paper with a pin; its corners stand off the board. drawing: 0 lines, 1 a picture and lines, 2 a heart, 3 a star."""
    w, h = size; n = 5; a = np.linspace(-.5, .5, n); X, Y = np.meshgrid(a, a, indexing='ij'); lift = .003 + .016 * np.clip(np.abs(X) + np.abs(Y) - .60, 0, 1) ** 1.3 * (1.4 - Y); P = np.stack((X * w, Y * h, -lift), -1); R = turn((0, 0, 1), tilt); u0, v0, u1, v1 = cell('clay', inset=30); T = np.stack((u0 + (u1 - u0) * (X + .5), v0 + (v1 - v0) * (Y + .5)), -1); c = np.minimum(2, tone(CLAY, *rgb)); gx, gy = np.gradient(P, axis=0), np.gradient(P, axis=1); N = unit(-np.cross(gx, gy))
    for i in range(n - 1):
        for j in range(n - 1):
            for tr in (((i, j), (i, j + 1), (i + 1, j + 1)), ((i, j), (i + 1, j + 1), (i + 1, j))): x, y = [list(t) for t in zip(*tr)]; m.add([P[x, y] @ R.T + at], [N[x, y] @ R.T], [T[x, y]], [c * (.94 + .10 * (Y[x, y] + .5))[:, None]])
    ink = lambda rgb_: np.minimum(2, tone(CLAY, *rgb_)); flat = np.array([(u0 + u1) / 2, (v0 + v1) / 2])
    def mark(poly, colour, d):
        poly = np.asarray(poly, float); poly = poly if np.sum(poly[:, 0] * np.roll(poly[:, 1], -1) - np.roll(poly[:, 0], -1) * poly[:, 1]) > 0 else poly[::-1]; t = ears(poly)[:, ::-1]; q = np.concatenate((poly * [w, h], np.full((len(poly), 1), -.0045 - d)), 1); m.add(q[t] @ R.T + at, [0, 0, -1.], flat, ink(colour))
    line = lambda y, x0, x1, colour=(150, 120, 100): mark([[x0, y - .022], [x1, y - .022], [x1, y + .022], [x0, y + .022]], colour, .001)
    if drawing == 0:
        for y, x in ((.20, .30), (.06, .36), (-.08, .28), (-.22, .10)): line(y, -.34, x)
    if drawing == 1:
        mark([[-.36, -.04], [.36, -.04], [.36, .30], [-.36, .30]], (158, 206, 214), .0008); mark([[-.36, -.04], [.36, -.04], [.36, .06], [.10, .12], [-.14, .06], [-.36, .10]], (150, 186, 104), .0016); mark([[-.10, .02], [.12, .02], [.12, .14], [.01, .24], [-.10, .14]], (226, 120, 96), .0024)
        for y, x in ((-.16, .34), (-.28, .12)): line(y, -.34, x)
    if drawing == 2: t = np.linspace(0, 2 * np.pi, 15)[:-1]; mark(np.stack((np.sin(t) ** 3 * .30, (13 * np.cos(t) - 5 * np.cos(2 * t) - 2 * np.cos(3 * t) - np.cos(4 * t)) / 17 * .28 + .05), 1), (232, 110, 118), .001); line(-.32, -.24, .24)
    if drawing == 3: mark(star(.30, .5) + [0, .05], (244, 184, 82), .001); line(-.32, -.26, .26)
    pin = np.asarray(at) + R @ np.array([0, h * .43, -.012]); ball(m, pin, .0135, tone(CLAY, *((218, 84, 76), (84, 150, 178), (240, 180, 70))[int(rng.integers(3))]), rings=3, sides=6, dark=.8)


def board(seed=91):
    """The notice board: two logs, a framed panel, two notes of the neighbours, a shingle roof with a cloud in the gable."""
    rng = np.random.default_rng(seed); m = Mesh()
    for s in (-1, 1):
        x = s * .66; pole(m, rng, [(x, -.02, 0), (x + s * .004, .4, 0), (x, .9, 0), (x - s * .004, 1.755, 0)], [.080, .070, .066, .060], 9, 'bark', low=.3, ends=False)
        for i, a in enumerate((.3, 2.2, 4.0)): stone(m, rng, (x + np.cos(a) * .10, 0, np.sin(a) * .10), (.095, .065, .080), 80 * i)
    for i in range(5): plank(m, rng, (1.32, .143, .034), (0, .625 + i * .146, .018), None, (3, 2, 3, 4, 2)[i], .008, (1.02, 1, .97))
    for y in (.560, 1.345): plank(m, rng, (1.44, .086, .098), (0, y, 0), None, 4, .014)
    for s in (-1, 1): plank(m, rng, (.080, .72, .088), (s * .640, .635, 0), None, 4, .012)
    pegs(m, [((s * .640, y, -.050), (0, 0, -1)) for s in (-1, 1) for y in (.603, 1.388)], .019)
    # the middle is left for the painted plans of the bridge and the lighthouse (Textures/Town/rebuild_board, 1.20 x .66 m at z = -.006)
    note(m, rng, (-.500, .735, -.030), (.19, .20), (255, 214, 204), 5, 2); note(m, rng, (.045, .690, -.030), (.17, .17), (255, 236, 170), -6, 3)
    for s in (-1, 1): plank(m, rng, (.060, .070, .56), (s * .66, 1.500, 0), None, 4, .012); lashing(m, rng, (s * .66, 1.470, 0), (0, 1, 0), .066, 2, .013)    # what carries the eaves
    ridge = np.array([0, 1.80, 0.]); reds = ((206, 118, 88), (196, 104, 78), (216, 134, 100), (188, 98, 80), (210, 126, 104)); pitch = np.radians(37); long = .39
    for side in (-1, 1):
        down = np.array([0, -np.sin(pitch), side * np.cos(pitch)]); deck = np.stack(((1, 0, 0), -down, np.cross((1, 0, 0), -down)), 1).astype(float); q = box((1.72, long + .02, .026)); q[:, 1] -= long + .02; solid(m, shell(q, .008), wood(rng, (.95, .92, .9)), boards(rng, 5, 0, 1.9, .4), deck, ridge); tiles(m, rng, 1.74, 3, 9, ridge + np.array([0, .012, 0]), (1, 0, 0), down, reds, (0, .125), .030, .012)
    pole(m, rng, [(-.92, 1.822, 0), (0, 1.830, 0), (.92, 1.822, 0)], [.040, .040, .040], 7, '4', (1.1, 1.06, 1.0))
    for s in (-1, 1): plate(m, cloud(.36, .07, [(0, .085, .10), (-.27, .055, .075), (.27, .055, .075)]), .036, .010, paintwork(CLAY, CREAM), swatch('clay', rng), turn((0, 1, 0), 90), (s * .79, 1.515, 0))
    return bake(m, .34, 40, foot=.14)


def pennant(seed, rgb, mark):
    """A small flag for the notice board, hanging from y = 0."""
    rng = np.random.default_rng(seed); m = Mesh(); plate(m, np.array([[-.11, 0], [-.11, -.25], [0, -.185], [.11, -.25], [.11, 0]]), .018, .006, paintwork(CLOTH, rgb), swatch('cloth', rng, .5)); q = Mesh(); plate(q, star(.052, .5) if mark else arc(0, 0, .046, 0, 324, 10), .012, .004, paintwork(CLAY, CREAM), swatch('clay', rng), back=False); m.join(q, at=(0, -.095, -.012)); rope(m, [(-.12, 0, 0), (.12, 0, 0)], .011, 5); return bake(m, .12, 24, ground=False)


def crate(m, rng, at, size, rot=None, row=3):
    """An open box of slats."""
    w, h, d = size; rot = np.eye(3) if rot is None else rot; q = Mesh()
    for s in (-1, 1):
        for i in range(2): plank(q, rng, (w, h * .42, .022), (0, h * (.04 + .50 * i), s * (d / 2 - .011)), None, row, .007); plank(q, rng, (.022, h * .42, d - .05), (s * (w / 2 - .011), h * (.04 + .50 * i), 0), None, row + 1, .007)
        for t in (-1, 1): plank(q, rng, (.040, h * 1.06, .040), (s * (w / 2 - .024), 0, t * (d / 2 - .024)), None, row + 1, .008)
    plank(q, rng, (w - .04, .02, d - .04), (0, .02, 0), None, row + 2, .005); m.join(q, rot, at); return m


def heapup(m, g, rng, at, size, rot, make, n, layers=2):
    """Fruit piled in a crate: rows shifted against each other, the pile rises in the middle."""
    w, d = size; k = 0
    for y in range(layers):
        nx, nz = n[0] - y, n[1] - y
        for i in range(nx):
            for j in range(nz): p = np.array([(i - (nx - 1) / 2) * w / n[0] + rng.uniform(-.008, .008), y * .062 + rng.uniform(0, .010), (j - (nz - 1) / 2) * d / n[1] + rng.uniform(-.008, .008)]); make(m, g, rng, np.asarray(at) + rot @ p, k); k += 1


def leaf(g, at, out, size, tint, cellno=(0, 3), sheet='blooms', up=UP):
    a = aspect(sheet, *cellno); card(g, cell(sheet, *cellno), (size * a, size), at, out, up, lin(255, 255, 236) * 1.15 * np.asarray(tint), (0, .15), .2, 1, pivot=(.5, .1))


def apple(m, g, rng, at, k): c = ((222, 66, 52), (232, 92, 60), (240, 178, 74), (206, 52, 50))[k * 7 % 4]; r = rng.uniform(.046, .053); ball(m, at, (r, r * .93, r), np.minimum(2, tone(CLAY, *c)), rings=4, sides=7, dimple=.30, dark=.66, rot=euler(rng.uniform(-25, 25), rng.uniform(0, 90), rng.uniform(-25, 25))); rope(m, [np.asarray(at) + [0, r * .60, 0], np.asarray(at) + [.006, r * 1.35, .003]], .0045, 4, .45)


def cabbage(m, g, rng, at, r=.075, leaves=6):
    ball(m, np.asarray(at) + [0, r * .72, 0], (r, r * .86, r), np.minimum(2, tone(CLAY, 178, 206, 118)), rings=4, sides=9, dark=.70)
    for i in range(leaves + 3):
        ring = i >= leaves; a = i * 2 * np.pi / (leaves if not ring else 3) + rng.uniform(-.2, .2); o = np.array([np.cos(a), 0, np.sin(a)]); s = r * (2.1 if not ring else 1.5); b = aspect('crops', 0, 1) if False else 1.; k = r * (.62 if not ring else .50)
        up = unit(UP * (1.0 if not ring else 1.5) + o * (.75 if not ring else .1)); card(g, cell('blooms', 0, 3), (s * 1.05, s), np.asarray(at) + o * k + UP * (r * (.10 if not ring else .62)), unit(o + UP * .35), up, lin(255, 255, 232) * (1.5 if ring else 1.3), (0, .10), -.25, 2, normal=unit(o + UP * 1.1), pivot=(.5, .06), foot=lin(200, 214, 190))


def cabbages(m, g, rng, at, k): cabbage(m, g, rng, at, rng.uniform(.066, .074), 5)


def carrot(m, rng, at, rot, s=1.):
    y = np.array([0, .02, .09, .17, .22]) * s; pos, nrm, run = tube(np.stack((0 * y, y, 0 * y), 1), np.array([.018, .026, .021, .011, .003]) * s, 7); u0, v0, u1, v1 = cell('clay', inset=20); T = np.broadcast_to([(u0 + u1) / 2, (v0 + v1) / 2], pos.shape[:2] + (2,)); band = np.array([1.05, 1.1, .96, 1.06, 1.0])[:, None, None]; q = Mesh(); skin(q, pos, nrm, T, np.minimum(2, np.broadcast_to(tone(CLAY, 240, 134, 50) * band, pos.shape)), close=(.004, .004)); m.join(q, rot, at)


def pumpkin(m, g, rng, at, r=.13):
    at = np.asarray(at, float); ball(m, at + [0, r * .72, 0], (r, r * .76, r), np.minimum(2, tone(CLAY, 238, 142, 54)), rings=5, sides=16, ribs=8, dimple=.32, dark=.58); rope(m, [at + [0, r * 1.18, 0], at + [.01, r * 1.48, .004], at + [.035, r * 1.62, .01]], r * .13, 5, .55)


def sack(m, rng, at, r=.17, h=.34, rgb=(226, 204, 166)):
    """A linen sack, rolled open."""
    t = np.linspace(0, 2 * np.pi, 13); prof = [(.80, 0), (1.02, .10), (1.05, .35), (.94, .70), (.86, .92), (.98, 1.0), (.90, 1.05), (.76, .98), (.72, .86)]; fold = 1 + .035 * np.sin(5 * t + 1) + .02 * np.sin(8 * t); P = np.stack([np.stack((np.cos(t) * r * a * fold, np.full(13, h * b) + .010 * np.sin(3 * t) * (b > .8), np.sin(t) * r * a * fold), 1) for a, b in prof]) + at
    gx, gy = np.gradient(P, axis=0), np.gradient(P, axis=1); N = unit(np.cross(gx, gy)); N[:, -1] = N[:, 0] = unit(N[:, 0] + N[:, -1]); o = P - (np.asarray(at) + [0, h * .5, 0]); N = np.where((np.einsum('ijk,ijk->ij', N, np.stack((np.broadcast_to(np.cos(t), P.shape[:2]), 0 * P[..., 0], np.broadcast_to(np.sin(t), P.shape[:2])), -1)) < 0)[..., None] & (np.arange(9) < 6)[:, None, None], -N, N)
    u0, v0, u1, v1 = cell('cloth', inset=12); T = np.stack((np.broadcast_to(u0 + (u1 - u0) * np.abs(t / np.pi - 1), P.shape[:2]), np.broadcast_to(v0 + (v1 - v0) * np.linspace(.05, .30, 9)[:, None], P.shape[:2])), -1); c = np.minimum(2, tone(CLOTH, *rgb)) * np.array([.70, .84, .98, 1.02, 1.0, 1.16, 1.18, .80, .55])[:, None, None]
    skin(m, P, N, T, np.broadcast_to(c, P.shape), close=(0, None)); disc(m, np.asarray(at) + [0, h * .93, 0], UP, r * .74, lin(214, 170, 110) * 1.25, 10, 'clay')


def awning(m, rng, width, stripes, back, front, colours, drop=.135, sag=.055, thick=.022):
    """Striped cloth between two beams: it sags a little, and every stripe ends in a round flap. back, front: (y, z) of the beams."""
    w = width / stripes; n = 6; s = np.linspace(0, 1, n); y = back[0] + (front[0] - back[0]) * s - sag * np.sin(np.pi * s); z = back[1] + (front[1] - back[1]) * s; run = np.r_[0, np.cumsum(np.hypot(np.diff(y), np.diff(z)))]; ty, tz = np.gradient(y), np.gradient(z); nn = unit(np.stack((0 * s, np.abs(tz), np.abs(ty) * np.sign(front[1] - back[1])), 1)); u0, v0, u1, v1 = cell('cloth', inset=12)
    for i in range(stripes):
        rgb = colours[i % len(colours)]; c = np.minimum(2, tone(CLOTH, *rgb)); x0, x1 = -width / 2 + i * w, -width / 2 + (i + 1) * w; cols = np.linspace(x0, x1, 4); arch = .018 * np.sin(np.linspace(0, np.pi, 4))
        for side in (1, -1):
            P = np.array([[np.array([x, y[j] + arch[k] * np.sin(np.pi * s[j]) * .7 - (0 if side > 0 else thick), z[j]]) for k, x in enumerate(cols)] for j in range(n)]); N = np.broadcast_to(nn[:, None] * side, P.shape).copy(); N[:, 0, 0] -= .22 * side; N[:, -1, 0] += .22 * side; N = unit(N); C = np.broadcast_to(c * (1.05 if side > 0 else .60), P.shape).copy(); C[:, [0, -1]] *= .90; T = np.stack((np.broadcast_to(u0 + (u1 - u0) * (.05 + .28 * np.linspace(0, 1, 4)), (n, 4)), np.broadcast_to((v0 + (v1 - v0) * (.05 + .62 * s))[:, None], (n, 4))), -1)
            for j in range(n - 1):
                for k in range(3):
                    for tr in (((j, k), (j, k + 1), (j + 1, k + 1)), ((j, k), (j + 1, k + 1), (j + 1, k))):
                        a, b = [list(t) for t in zip(*tr)]
                        if np.cross(P[a, b][1] - P[a, b][0], P[a, b][2] - P[a, b][0]) @ N[a, b].sum(0) < 0: a, b = a[::-1], b[::-1]
                        m.add([P[a, b]], [N[a, b]], [T[a, b]], [C[a, b]])
        q = Mesh(); half = w / 2; o = np.concatenate(([[-half, 0], [-half, -drop + half * .72]], arc(0, -drop + half * .72, half, 180, 360, 9)[1:-1] * [1, .72] + [0, (-drop + half * .72) * .28], [[half, -drop + half * .72], [half, 0]])); o[:, 0] *= .985; plate(q, o, .026, .008, lambda p, n_, k, c=c: np.minimum(2, c * ((.96 + .10 * n_[1]) if k == 'face' else 1.16)), swatch('cloth', rng, .8)); m.join(q, turn((1, 0, 0), 5), ((x0 + x1) / 2, front[0] + .010, front[1] - .006))


def stall(seed=101):
    """The grocer's market stall: a table under a striped awning, two tilted crates of apples and cabbages, carrots between them, a sack and pumpkins below."""
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh()
    for s in (-1, 1):
        pole(m, rng, [(s * .84, -.01, .30), (s * .842, .9, .30), (s * .84, 1.80, .30)], [.054, .047, .043], 8, '4', (1.08, 1.03, .97), low=.3); pole(m, rng, [(s * .84, -.01, -.47), (s * .838, .8, -.47), (s * .84, 1.50, -.47)], [.050, .044, .040], 8, '4', (1.08, 1.03, .97), low=.3)
        ball(m, (s * .84, 1.838, .30), (.052, .044, .052), tone(CLAY, *BRASS), rings=3, sides=8); lashing(m, rng, (s * .84, 1.455, -.47), (0, 1, 0), .042, 2, .012); pole(m, rng, [(s * .84, .54, -.50), (s * .84, .54, .33)], [.034, .034], 7, '5', (1.05, 1, .95))
    pole(m, rng, [(-.98, 1.665, .31), (0, 1.660, .31), (.98, 1.665, .31)], [.040, .042, .040], 8, '3', (1.05, 1, .95)); pole(m, rng, [(-.98, 1.475, -.49), (0, 1.468, -.49), (.98, 1.475, -.49)], [.038, .040, .038], 8, '3', (1.05, 1, .95))
    awning(m, rng, 1.98, 7, (1.795, .40), (1.530, -.555), (ROSE, CREAM))
    for i, z in enumerate((-.42, -.255, -.09, .075, .24)): plank(m, rng, (1.80, .046, .158), (rng.uniform(-.008, .008), .565, z), None, (2, 1, 2, 3, 2)[i], .013, rough=.004)
    plate(m, np.concatenate(([[-.80, .0], [.80, .0]], cloud(1.60, .055, [(-.36, .085, .05), (-.18, .10, .06), (0, .115, .07), (.18, .10, .06), (.36, .085, .05)])[1:-1])) * [1, -1], .030, .010, wood(rng, (1.02, .99, .95)), boards(rng, 3, 0, 1.9, .24), None, (0, .562, -.462))
    tip = euler(-17, 0, 0); a = Mesh(); crate(a, rng, (0, 0, 0), (.64, .150, .42)); heapup(a, g_ := Mesh(), rng, (0, .115, 0), (.56, .36), np.eye(3), apple, (5, 3)); b = Mesh(); crate(b, rng, (0, 0, 0), (.64, .150, .42)); heapup(b, h_ := Mesh(), rng, (0, .070, 0), (.56, .34), np.eye(3), cabbages, (4, 2), 1)
    for q, l, x in ((a, g_, -.47), (b, h_, .47)): m.join(q, tip, (x, .655, -.170)); g.join(l, tip, (x, .655, -.170)); plank(m, rng, (.56, .080, .040), (x, .605, .020), None, 5, .008)
    for i in range(5): carrot(m, rng, (-.045 + .024 * i, .640 + .022 * (i % 2), -.36 + .012 * i), euler(82, rng.uniform(-14, 14) + 180, 0) if False else euler(96, rng.uniform(-14, 14), 0), 1.05)
    for i in range(5): leaf(g, (-.045 + .024 * i, .645 + .022 * (i % 2), -.350 + .012 * i), (0, 1, -.35), .15, (1.05, 1.1, .8), (1, 3), up=(rng.uniform(-.4, .4), .25, -1))
    sack(m, rng, (-.52, 0, -.12), .18, .34); pumpkin(m, g, rng, (-.05, 0, -.20), .15); pumpkin(m, g, rng, (.22, 0, -.05), .12); crate(m, rng, (.56, 0, -.05), (.46, .26, .36), turn((0, 1, 0), 7)); heapup(m, g, rng, (.56, .22, -.05), (.38, .28), np.eye(3), apple, (4, 2), 1)
    q = Mesh(); plate(q, np.concatenate((arc(0, 0, .115, 0, 340, 14),)), .026, .009, wood(rng, (1.08, 1.05, 1)), boards(rng, 1, 0, 1.9, .26)); plate(q, star(.066, .54), .018, .006, paintwork(CLAY, HONEY), swatch('clay', rng), None, (0, 0, -.018), back=False); m.join(q, None, (0, 1.265, -.50)); rope(m, [(-.05, 1.36, -.50), (-.085, 1.47, -.495)], .006, 4); rope(m, [(.05, 1.36, -.50), (.085, 1.47, -.495)], .006, 4)
    casters = m.packed()[0]; bake(m, .36, 40, foot=.12); bake(g, .25, 24, shade=lin(126, 142, 160), ground=False, only=casters); return m.join(g)


def sign(seed=111):
    """The folding sign in front of the shop: a slate board in a thick frame with a painted turnip."""
    rng = np.random.default_rng(seed); m = Mesh(); a = 13.
    for s in (-1, 1):
        R = turn((1, 0, 0), s * -a) if s < 0 else turn((1, 0, 0), -a); R = turn((1, 0, 0), a if s < 0 else -a); q = Mesh()
        for x in (-1, 1): plank(q, rng, (.078, .84, .052), (x * .235, 0, 0), None, 3, .013)
        plank(q, rng, (.41, .062, .040), (0, .14, 0), None, 4, .010); plate(q, cloud(.56, .07, [(0, .10, .055), (-.24, .070, .035), (.24, .070, .035)]), .050, .012, paintwork(CLAY, ROSE), swatch('clay', rng, .7), None, (0, .765, 0)); solid(q, shell(box((.42, .57, .022), (0, .20, .004)), .006), paintwork(CLAY, (74, 104, 92)), swatch('clay', rng, .7))
        if s < 0:
            f = lambda o, rgb, at, d=.016, b=.005: plate(q, o, d, b, paintwork(CLAY, rgb), swatch('clay', rng), None, at, back=False); t = np.linspace(0, 2 * np.pi, 15)[:-1]
            f(np.stack((.098 * np.cos(t) * (1 - .10 * np.sin(t)), .088 * np.sin(t) - .030 * np.maximum(0, -np.sin(t)) ** 5), 1), (250, 236, 226), (0, .455, -.014)); f(np.concatenate((arc(0, 0, .090, 20, 160, 8) * [1, .95],)), (226, 124, 158), (0, .462, -.020), .016)
            for turn_, h in ((-24, .115), (0, .140), (24, .115)): o = np.stack((.030 * np.sin(np.linspace(0, 2 * np.pi, 9)[:-1]), h * (.5 - .5 * np.cos(np.linspace(0, 2 * np.pi, 9)[:-1]))), 1); q2 = Mesh(); plate(q2, o, .014, .004, paintwork(CLAY, (132, 184, 92)), swatch('clay', rng), back=False); q.join(q2, turn((0, 0, 1), turn_), (0, .535, -.014))
            for y, w in ((.285, .20), (.245, .13)): f(np.array([[-w / 2, -.008], [w / 2, -.008], [w / 2, .008], [-w / 2, .008]]), CREAM, (0, y, -.010), .010, .003)
        m.join(q, R, (0, 0, s * .185))
    rope(m, [(-.262, .30, -.115), (-.262, .275, 0), (-.262, .30, .115)], .008, 5); rope(m, [(.262, .30, -.115), (.262, .275, 0), (.262, .30, .115)], .008, 5); pole(m, rng, [(-.30, .835, 0), (.30, .835, 0)], [.020, .020], 7, '4'); return bake(m, .28, 40, foot=.10)


def gate(seed=121):
    """The gate at the north bridge: two logs on boulders, a stout beam lashed to them, braces, a little shingle roof with its ridge, a cloud with a star
    under the eaves, a lantern on either side. Posts at x = -1.34 and 1.34; the chime hangs from the beam at y = 2.87."""
    rng = np.random.default_rng(seed); m = Mesh()
    for s in (-1, 1):
        x = s * 1.34; y = np.array([-.03, .25, .9, 1.7, 2.4, 3.10]); pole(m, rng, np.stack((x + s * .03 * np.sin(y), y, 0 * y), 1), [.185, .160, .146, .140, .136, .130], 11, 'bark', low=.5, ends=False)
        for i in range(6): a = i * 1.05 + rng.uniform(-.2, .2); stone(m, rng, (x + np.cos(a) * .225, 0, np.sin(a) * .225), np.array([.150, .130, .125]) * rng.uniform(.80, 1.15), 50 * i)
        t = np.linspace(0, 1, 5); pole(m, rng, np.stack((s * (1.30 - .60 * t), 2.26 + .62 * t - .05 * np.sin(np.pi * t), 0 * t), 1), [.078, .074, .072, .074, .078], 8, '4', (1.06, 1.02, .97), ends=False)
        lashing(m, rng, (x + s * .02, 2.70, 0), (0, 1, 0), .137, 3, .024); lashing(m, rng, (s * 1.13, 2.985, 0), (1, 0, 0), .142, 2, .024); lashing(m, rng, (s * 1.56, 2.985, 0), (1, 0, 0), .142, 2, .024)
        rope(m, [(s * 1.00, 2.86, -.02), (s * 1.00, 2.74, -.02)], .010, 5); lantern(m, rng, (s * 1.00, 2.42, -.02), 1.18)
        for z in (-1, 1): pole(m, rng, [(s * 1.34, 3.02, z * .06), (s * 1.34, 3.12, z * .50)], [.052, .048], 7, '4', (1.02, .99, .95), ends=True)    # what carries the eaves
    pole(m, rng, [(-1.84, 2.975, 0), (-.9, 2.99, 0), (0, 2.985, 0), (.9, 2.99, 0), (1.84, 2.975, 0)], [.136, .140, .142, .140, .136], 11, '3', (1.04, 1.0, .95))
    ridge = np.array([0, 3.52, 0.]); reds = ((206, 118, 88), (196, 104, 78), (216, 134, 100), (188, 98, 80), (210, 126, 104)); pitch = np.radians(33); long = .60
    for side in (-1, 1):
        down = np.array([0, -np.sin(pitch), side * np.cos(pitch)]); deck = np.stack(((1, 0, 0), -down, np.cross((1, 0, 0), -down)), 1).astype(float); q = box((3.62, long + .03, .034)); q[:, 1] -= long + .03; solid(m, shell(q, .010), wood(rng, (.95, .92, .9)), boards(rng, 5, 0, 1.9, .6), deck, ridge); tiles(m, rng, 3.66, 3, 14, ridge + np.array([0, .016, 0]), (1, 0, 0), down, reds, (0, .195), .036, .014)
    pole(m, rng, [(-1.92, 3.545, 0), (0, 3.555, 0), (1.92, 3.545, 0)], [.054, .054, .054], 8, '4', (1.1, 1.06, 1.0))
    for s in (-1, 1): plate(m, cloud(.62, .10, [(0, .14, .17), (-.27, .09, .12), (.27, .09, .12)]), .045, .012, paintwork(CLAY, CREAM), swatch('clay', rng), turn((0, 1, 0), 90), (s * 1.66, 3.125, 0))
    c = cloud(.92, .08, [(0, .19, .11), (-.22, .14, .08), (.22, .14, .08), (-.36, .09, .05), (.36, .09, .05)], base=-.10); plate(m, c * [1, -1], .060, .016, wood(rng, (1.12, 1.09, 1.04)), boards(rng, 1, 0, 1.9, .42), None, (0, 2.995, -.180)); q = Mesh(); plate(q, star(.105, .55), .040, .012, paintwork(CLAY, HONEY), swatch('clay', rng), back=False); m.join(q, None, (0, 2.905, -.222))
    return bake(m, .45, 40, foot=.25)


def chime(seed=131):
    """The big wind chime under the gate; hangs from y = 0."""
    rng = np.random.default_rng(seed); m = Mesh(); rope(m, [(0, .02, 0), (0, -.05, 0)], .012, 5); t = np.linspace(0, 2 * np.pi, 15)[:-1]; plate(m, np.stack((.25 * np.cos(t), .036 * np.sin(t)), 1), .16, .012, wood(rng, (1.06, 1.02, .97)), boards(rng, 3, 0), None, (0, -.085, 0))
    for i, (x, h) in enumerate(((-.175, .37), (-.058, .47), (.058, .52), (.175, .42))): rope(m, [(x, -.11, 0), (x, -.17, 0)], .006, 4); y = np.array([0, -.012, -h + .012, -h]); pos, nrm, run = tube(np.stack((0 * y + x, y - .165, 0 * y), 1), [.030, .036, .036, .030], 9); u0, v0, u1, v1 = cell('iron', inset=14); s = np.linspace(0, 1, 10); T = np.stack((np.broadcast_to(u0 + (u1 - u0) * np.abs(2 * s - 1), pos.shape[:2]), np.broadcast_to(v0 + (v1 - v0) * np.array([.1, .15, .85, .9])[:, None], pos.shape[:2])), -1); gleam = 1 + .28 * np.cos(np.linspace(0, 2 * np.pi, 10) * 2 + 1)[None, :, None]; skin(m, pos, nrm, T, np.minimum(2, np.broadcast_to(tone(IRON, *((230, 186, 104), (240, 200, 120), (222, 172, 96), (236, 192, 112))[i]) * gleam, pos.shape)), close=(None, .002))
    rope(m, [(0, -.11, .0), (0, -.60, 0), (0, -.78, 0)], .006, 4); q = Mesh(); plate(q, np.stack((.075 * np.cos(t), .075 * np.sin(t)), 1), .026, .008, wood(rng, (1.08, 1.04, 1)), boards(rng, 1, 0)); m.join(q, turn((1, 0, 0), 90), (0, -.52, 0)); q = Mesh(); plate(q, np.array([[-.08, 0], [-.095, -.21], [0, -.165], [.095, -.21], [.08, 0]]), .018, .006, paintwork(CLOTH, ROSE), swatch('cloth', rng, .5)); m.join(q, None, (0, -.77, 0)); return bake(m, .16, 24, ground=False)


def fence(seed, span=1.86, n=6):
    """A run of garden fence: pickets with round heads, two rails, one picket a little crooked."""
    rng = np.random.default_rng(seed); m = Mesh()
    for y in (.17, .385): plank(m, rng, (span, .074, .042), (0, y, .032), None, 4, .013, rough=.005)
    for i in range(n):
        x = (i - (n - 1) / 2) * (span - .10) / (n - 1); w = rng.uniform(.060, .068); h = rng.uniform(.47, .54) + (.06 if i in (0, n - 1) else 0); o = np.concatenate(([[-w, -.02], [w, -.02], [w, h]], arc(0, h, w, 0, 180, 6)[1:])); plate(m, o, .050, .013, wood(rng, (1.04, 1.01, .96)), boards(rng, int(rng.integers(1, 4)), 1), turn((0, 0, 1), rng.uniform(-2.5, 2.5)), (x, 0, -.012)); pegs(m, [((x, y + .030, -.034), (0, 0, -1)) for y in (.17, .385)], .012)
    return bake(m, .22, 36, foot=.10)


def head(seed):
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh(); cabbage(m, g, rng, (0, 0, 0), .115, 7); casters = m.packed()[0]; bake(m, .2, 30, foot=.05); bake(g, .2, 24, shade=lin(126, 142, 160), only=casters); return m.join(g)


PIECES = dict(bench_0=bench, lamp_0=lamp, lamp_glass=glass, board_0=board, flag_0=lambda: pennant(95, ROSE, 0), flag_1=lambda: pennant(96, HONEY, 1), stall_0=stall, sign_0=sign, gate_0=gate, chime_0=chime,
              fence_0=lambda: fence(141), fence_1=lambda: fence(142, 1.24, 4), cabbage_0=lambda: head(151), cabbage_1=lambda: head(152))
if __name__ == '__main__':
    import os
    out = dict(folder=Path(os.environ['KIT_OUT'])) if os.environ.get('KIT_OUT') else {}    # beside a running Unity the pieces go to another folder first
    for name in sys.argv[1:] or PIECES: write(name, PIECES[name](), **out)
