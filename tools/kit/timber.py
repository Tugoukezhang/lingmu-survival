"""python -B tools/kit/timber.py [name ...]: things of wood for the kit: split logs and corner stumps round the farm beds, flower tubs for the town.
Bark below, a pale sawn face above, light worn edges between them, year rings at the ends."""
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import aspect, cell
from kit import Mesh, bake, card, euler, fan, lin, shell, skin, solid, tube, unit, write

UP = np.array([0, 1., 0])
BARK, BARK_LOW, SAWN, EDGE = lin(232, 186, 146), lin(128, 100, 104), lin(255, 238, 206), lin(255, 246, 222)


def grain(rng, row, metres=2.4, across=.24):
    """Boards: the grain runs along local x of the piece. row: which of the eight painted boards."""
    u0, v0, u1, v1 = cell('planks', 0, row); s = rng.uniform(0, 1)
    def uv(q, n, kind):
        side = np.cross(n, [1., 0, 0]) if abs(n[0]) < .8 else np.array([0, 0, 1.]); side = unit(side); d = q @ side; d = d - d.min(); d = d / max(across, np.ptp(d) * 1.02)
        return np.stack((s + q[:, 0] / metres, v0 + (v1 - v0) * (.06 + .88 * d)), 1)
    return uv


def wood(rng, tint=(1, 1, 1), high=1., vary=.08):
    """Paint of a sawn piece: planes a little apart, upper edges worn pale, lower edges only just lighter."""
    g = rng.uniform(1 - vary, 1 + vary); t = np.array(tint, float) * g
    def colour(q, n, kind):
        up = np.clip(n[1], -1, 1)
        if kind == 'face': return t * lin(255, 246, 230) * (.92 + .20 * max(0, up) - .22 * max(0, -up))
        return np.minimum(2, t * EDGE * (1.30 + .32 * max(0, up)))
    return colour


def disc(mesh, centre, normal, radius, colour, spoke=12, name='rings', turn=0.):
    """A round face with the painted year rings, radius per spoke."""
    n = unit(np.array(normal, float)); a = unit(np.cross(n, [.1, 1, .2])); b = np.cross(n, a); t = np.linspace(0, 2 * np.pi, spoke, endpoint=False); r = np.broadcast_to(radius, spoke); p = np.asarray(centre) + (np.cos(t) * r)[:, None] * a + (np.sin(t) * r)[:, None] * b
    u0, v0, u1, v1 = cell(name, inset=12); m = np.array([(u0 + u1) / 2, (v0 + v1) / 2]); h = np.array([(u1 - u0) / 2, (v1 - v0) / 2]); e = m + np.stack((np.cos(t + turn), np.sin(t + turn)), 1) * h * .97
    for i in range(spoke): j = (i + 1) % spoke; mesh.add([[centre, p[i], p[j]]], n, [[m, e[i], e[j]]], colour)
    return p


def moss_pad(mesh, rng, at, normal, size, tint=1.):
    """A small soft cushion that has settled on a piece."""
    n = unit(np.array(normal, float)); a = unit(np.cross(n, [.3, .1, 1])); b = np.cross(n, a); k = 9; t = np.linspace(0, 2 * np.pi, k, endpoint=False); lob = size * (1 + .22 * np.sin(3 * t + rng.uniform(0, 6)) + rng.uniform(-.10, .10, k)); u0, v0, u1, v1 = cell('moss'); c = np.array([rng.uniform(u0 + .12, u1 - .12), rng.uniform(v0 + .06, v1 - .06)]); P = []
    for f, h in ((0, .30), (.55, .26), (1, -.04)): P.append(np.asarray(at) + (np.cos(t) * lob * f)[:, None] * a * 1.25 + (np.sin(t) * lob * f)[:, None] * b * .85 + n * size * h)
    N = [np.tile(n, (k, 1)), unit(n + .5 * unit(P[1] - at)), unit(.35 * n + unit(P[2] - at))]; C = [lin(255, 255, 224) * 1.2, lin(246, 253, 214) * 1.04, lin(170, 194, 160) * .72]
    for r in range(2):
        for i in range(k):
            j = (i + 1) % k
            for tri in (((r, i), (r + 1, i), (r + 1, j)), ((r, i), (r + 1, j), (r, j))):
                if r == 0 and tri[2] == (0, j): continue
                q = np.array([P[x][y] for x, y in tri]); m = np.array([N[x][y] for x, y in tri])
                if np.cross(q[1] - q[0], q[2] - q[0]) @ m.sum(0) < 0: tri = tri[::-1]
                mesh.add([[P[x][y] for x, y in tri]], [[N[x][y] for x, y in tri]], [[c + ((P[x][y] - at) @ np.stack((a, b), 1)) * [.45, .22] for x, y in tri]], [[C[x] * tint for x, y in tri]])


def split_log(seed, length=.97, r=.082):
    """Half a trunk lying on its bark, the sawn face up. Along x, foot at y = 0."""
    rng = np.random.default_rng(seed); m = Mesh(); n = 7; x = np.linspace(-length / 2, length / 2, n); bend = .012 * np.sin(x * 4 + rng.uniform(0, 6)); rad = r * (1 + .07 * np.sin(x * 9 + rng.uniform(0, 6)) + rng.uniform(-.03, .03, n)); cy = r * .80
    ang = np.radians(np.linspace(-208, 28, 11)); face_y = cy + r * .47; ring = np.zeros((n, 11, 3)); nrm = np.zeros((n, 11, 3))
    for i in range(n): ring[i] = np.stack((np.full(11, x[i]), cy + np.sin(ang) * rad[i], bend[i] + np.cos(ang) * rad[i]), 1); nrm[i] = np.stack((np.zeros(11), np.sin(ang), np.cos(ang)), 1)
    u0, v0, u1, v1 = cell('bark'); s = np.linspace(0, 1, 11); uv = np.stack((np.broadcast_to(x[:, None] / 1.5 + rng.uniform(0, 1), (n, 11)), np.broadcast_to(v0 + (v1 - v0) * (.04 + .92 * s), (n, 11))), -1)
    h = np.clip(ring[..., 1:2] / (cy + r * .5), 0, 1); c = BARK_LOW * (1 - h) + BARK * h; c = c * (.80 + .42 * h); skin(m, ring, nrm, uv, c, close=(None, None))
    lip = .013; left, right = ring[:, 0], ring[:, -1]; a = left + np.array([0, lip * .8, 0]) + (right - left) * .085; b = right + np.array([0, lip * .8, 0]) - (right - left) * .085; row = int(rng.integers(0, 3)); g0, g1 = cell('planks', 0, row)[1], cell('planks', 0, row)[3]; off = rng.uniform(0, 1)
    def strip(p, q, np_, nq, cp, cq, vp, vq):
        for i in range(n - 1):
            U = [off + x[i] / 2.4, off + x[i + 1] / 2.4]; Q = [p[i], q[i], q[i + 1]], [p[i], q[i + 1], p[i + 1]]; T = [(U[0], vp), (U[0], vq), (U[1], vq)], [(U[0], vp), (U[1], vq), (U[1], vp)]; NN = [np_, nq, nq], [np_, nq, np_]; CC = [cp, cq, cq], [cp, cq, cp]
            for tri, t, nn, cc in zip(Q, T, NN, CC):
                tri = np.array(tri)
                if np.cross(tri[1] - tri[0], tri[2] - tri[0]) @ np.sum(nn, 0) < 0: tri, t, nn, cc = tri[::-1], t[::-1], nn[::-1], cc[::-1]
                m.add([tri], [nn], [t], [cc])
    v = lambda f: g0 + (g1 - g0) * f; pale = SAWN * 1.10
    strip(left, a, unit(np.array([0, .5, -1.])), UP, EDGE * 1.05, EDGE * 1.50, v(.02), v(.10)); strip(a, b, UP, UP, pale, pale, v(.12), v(.88)); strip(b, right, UP, unit(np.array([0, .5, 1.])), EDGE * 1.50, EDGE * 1.05, v(.90), v(.98))
    for e, way in ((0, -1), (n - 1, 1)):                            # the ends: a bevel, then the rings
        rim = np.concatenate((ring[e], [b[e], a[e]])); mid = rim.mean(0); inner = mid + (rim - mid) * .86 + np.array([way * .014, 0, 0]); w = np.array([way, 0, 0.]); k = len(rim); cu0, cv0, cu1, cv1 = cell('rings', inset=14); cc = np.array([(cu0 + cu1) / 2, (cv0 + cv1) / 2]); sc = np.array([cu1 - cu0, cv1 - cv0]) / 2 / (r * 1.05)
        tex = lambda p: cc + np.stack(((p[..., 2] - mid[2]), (p[..., 1] - mid[1])), -1) * sc * .9
        for i in range(k):
            j = (i + 1) % k
            for tri, col in (([rim[i], rim[j], inner[j]], [EDGE * .95, EDGE * .95, EDGE * 1.25]), ([rim[i], inner[j], inner[i]], [EDGE * .95, EDGE * 1.25, EDGE * 1.25]), ([mid + w * .014, inner[i], inner[j]], [SAWN * 1.12] * 3)):
                tri = np.array(tri); nn = unit(w * 1.2 + (tri.mean(0) - mid) * (6 if col[0][0] != col[-1][0] else 0)); order = slice(None) if np.cross(tri[1] - tri[0], tri[2] - tri[0]) @ w > 0 else slice(None, None, -1); m.add([tri[order]], nn, [tex(tri[order])], [np.array(col)[order]])
    for _ in range(1 + seed % 2): z = rng.choice([-1, 1]); px = rng.uniform(-.4, .4) * length; moss_pad(m, rng, np.array([px, cy + r * .36, z * r * .92]), [0, .7, z * 1.], rng.uniform(.026, .038), .92)
    return bake(m, .22, 36, foot=.05)


def stump(seed, r=.115, high=.30, rope=True):
    """The corner post of a bed: a barked stump with a sawn, slightly tilted top and two turns of rope."""
    rng = np.random.default_rng(seed); m = Mesh(); sides = 11; t = np.linspace(0, 2 * np.pi, sides + 1); lob = 1 + .05 * np.sin(3 * t + rng.uniform(0, 6)) + .035 * np.sin(5 * t); y = np.array([-.03, .04, .11, .20, high - .012]); w = np.array([1.30, 1.10, 1.0, .97, .99]) * r
    P = np.stack([np.stack((np.cos(t) * lob * k, np.full(sides + 1, h) + (h > .25) * .018 * np.cos(t), np.sin(t) * lob * k), 1) for h, k in zip(y, w)]); N = np.broadcast_to(np.stack((np.cos(t), np.full(sides + 1, .10), np.sin(t)), 1), P.shape); u0, v0, u1, v1 = cell('bark'); s = np.linspace(0, 1, sides + 1)
    uv = np.stack((np.broadcast_to(y[:, None] / 1.1 + rng.uniform(0, 1), P.shape[:2]), np.broadcast_to(v0 + (v1 - v0) * (.04 + .92 * np.abs(2 * s - 1)), P.shape[:2])), -1); h = np.clip(y / high, 0, 1)[:, None, None]; skin(m, P, N, uv, (BARK_LOW * (1 - h) + BARK * h) * (.80 + .36 * h), close=(None, None))
    top = P[-1][:-1]; mid = top.mean(0); inner = mid + (top - mid) * .86 + UP * .013; k = sides; u0, v0, u1, v1 = cell('rings', inset=14); cc = np.array([(u0 + u1) / 2, (v0 + v1) / 2]); sc = np.array([u1 - u0, v1 - v0]) / 2 / (r * 1.02); tex = lambda p: cc + np.stack((p[..., 0] - mid[0], p[..., 2] - mid[2]), -1) * sc
    for i in range(k):
        j = (i + 1) % k
        for tri, col, nn in (([top[i], top[j], inner[j]], [EDGE, EDGE, EDGE * 1.35], None), ([top[i], inner[j], inner[i]], [EDGE, EDGE * 1.35, EDGE * 1.35], None), ([mid + UP * .013, inner[i], inner[j]], [SAWN * 1.16] * 3, UP)):
            tri = np.array(tri); nn = unit(UP + unit(tri.mean(0) - mid) * .8) if nn is None else nn; o = slice(None) if np.cross(tri[1] - tri[0], tri[2] - tri[0]) @ UP > 0 else slice(None, None, -1); m.add([tri[o]], nn, [tex(tri[o])], [np.array(col)[o]])
    if rope:
        a = np.linspace(0, 4 * np.pi, 27); path = np.stack((np.cos(a) * r * 1.09, .165 + .030 * a / (2 * np.pi) + .004 * np.sin(a * 2), np.sin(a) * r * 1.09), 1); pos, nrm, run = tube(path, .0165, 6, up=[0, 1, 0]); q0, w0, q1, w1 = cell('rope'); s = np.linspace(0, 1, 7)
        f = (run[:, None] / .26) % 1; f = np.where(np.arange(27)[:, None] % 2, .98, .02); skin(m, pos, nrm, np.stack((np.broadcast_to(q0 + (q1 - q0) * f, (27, 7)), np.broadcast_to(w0 + (w1 - w0) * s * .5, (27, 7))), -1), lin(255, 244, 220) * 1.05, close=(.01, .01))
    a = rng.uniform(3.6, 5.6); moss_pad(m, rng, np.array([np.cos(a) * r * .90, high - .006, np.sin(a) * r * .90]), [np.cos(a) * .7, 1, np.sin(a) * .7], .030, .95); a += 2.3; moss_pad(m, rng, np.array([np.cos(a) * r * 1.10, .055, np.sin(a) * r * 1.10]), [np.cos(a), .5, np.sin(a)], .040, .85); return bake(m, .24, 36, foot=.07)


def bloom(mesh, rng, at, out, size, cellno, tint=1., sway=(.35, .9)):
    i, j = cellno; a = aspect('blooms', i, j); out = unit(np.asarray(out, float)); up = unit(UP - out * out[1] + [1e-3, 0, 0]); spin = rng.uniform(-.4, .4); up = unit(up + np.cross(out, up) * spin)
    card(mesh, cell('blooms', i, j), (size * a, size), at, out, up, lin(255, 250, 240) * 1.30 * tint, sway, 0, 1, normal=unit(out + UP * .7), pivot=(.5, .5), foot=lin(228, 226, 226) * 1.06 * tint)


def tub(seed, flowers, r=.43, high=.40):
    """A half barrel full of flowers: twelve staves, two iron hoops, a dome of leaves with blossoms on it and ivy over the rim."""
    rng = np.random.default_rng(seed); m = Mesh(); g = Mesh(); n = 12; row = [2, 3, 3, 4, 2, 4, 3, 2, 4, 3, 3, 2]
    for i in range(n):
        a = i * 2 * np.pi / n; w = 2 * r * np.sin(np.pi / n); top = high * rng.uniform(.965, 1.03); q = np.array([[y, z * w * k * .485, d] for y, k, bulge in ((0, .86, .0), (top * .5, 1.0, .036), (top, .96, .022)) for z in (-1, 1) for d in (r * k - .030 + bulge * .4, r * k + bulge * .4)])
        rot = np.stack((UP, np.array([-np.sin(a), 0, np.cos(a)]), np.array([np.cos(a), 0, np.sin(a)])), 1); solid(m, shell(q, .009), lambda p, nn, k, c=wood(rng, (1, .97, .92), 1., .11), R=rot: c(p @ R.T, R @ nn, k), grain(rng, row[i], 1.9, .22), rot)
    for y, k in ((.085, .905), (high * .74, 1.0)):
        a = np.linspace(0, 2 * np.pi, 25); R_ = r * k + .024; P = np.stack([np.stack((np.cos(a) * (R_ + d), np.full(25, y + h), np.sin(a) * (R_ + d)), 1) for d, h in ((-.012, -.024), (.004, -.021), (.004, .021), (-.012, .024))]); N = np.stack([np.stack((np.cos(a) * c, np.full(25, s), np.sin(a) * c), 1) for c, s in ((.3, -1), (1, -.25), (1, .35), (.2, 1))]); N = unit(N); u0, v0, u1, v1 = cell('iron')
        f = np.broadcast_to(np.where(np.arange(25) % 2, .95, .05), (4, 25)); skin(m, P, N, np.stack((u0 + (u1 - u0) * f, np.broadcast_to(v0 + (v1 - v0) * np.array([.1, .3, .6, .8])[:, None], (4, 25))), -1), np.array([lin(150, 150, 168), lin(196, 196, 210), lin(255, 252, 244) * 1.25, lin(255, 250, 240) * 1.5])[:, None], close=(None, None))
    disc(m, np.array([0, high - .045, 0]), UP, r * .93, lin(92, 74, 66), 14, 'moss'); bake(m, .30, 40, foot=.10)
    for k in range(3):                                              # leaves in three rings, darker below
        for i in range(9 - 2 * k):
            a = i * 2 * np.pi / (9 - 2 * k) + k * .4 + rng.uniform(-.15, .15); o = np.array([np.cos(a), 0, np.sin(a)]); at = o * r * (.78 - .28 * k) + UP * (high - .02 + .07 * k); bloom(g, rng, at + UP * .06, unit(o + UP * (.8 + .5 * k)), .30, (0, 3), .62 + .17 * k, (.1, .4))
    spots = [(a, .80, .10) for a in np.linspace(0, 2 * np.pi, 11, endpoint=False)] + [(a + .3, .52, .22) for a in np.linspace(0, 2 * np.pi, 8, endpoint=False)] + [(a, .20, .30) for a in np.linspace(0, 2 * np.pi, 4, endpoint=False)]
    for i, (a, d, h) in enumerate(spots):
        a += rng.uniform(-.12, .12); o = np.array([np.cos(a), 0, np.sin(a)]); at = o * r * d + UP * (high + h + rng.uniform(-.02, .03)); bloom(g, rng, at, unit(o * (.35 + d) + UP * (1.25 - .6 * d)), rng.uniform(.155, .20), flowers[i % len(flowers)], rng.uniform(.92, 1.06))
    for i in range(5):
        a = i * 2 * np.pi / 5 + rng.uniform(-.3, .3); o = np.array([np.cos(a), 0, np.sin(a)]); s = rng.uniform(.26, .34); asp = aspect('blooms', 2, 3); card(g, cell('blooms', 2, 3), (s * asp, s), o * (r + .035) + UP * (high + .02), o, -UP + o * .1, lin(240, 250, 226) * 1.05, (.1, .7), 0, 1, normal=unit(o + UP * .6), foot=lin(214, 230, 200))
    for i in range(4): a = i * 1.57 + rng.uniform(-.3, .3); o = np.array([np.cos(a), 0, np.sin(a)]); s = .30; card(g, cell('blooms', 1, 3), (s * aspect('blooms', 1, 3), s), o * r * .55 + UP * (high + .05), o, UP + o * .35, lin(246, 255, 226) * 1.2, (.1, 1.), .2, 2, foot=lin(150, 178, 140) * .8)
    casters = m.packed()[0]; bake(g, .30, 24, shade=lin(126, 142, 160), ground=False, only=casters); return m.join(g)


PIECES = {**{f'log_{i}': (lambda i=i: split_log(40 + i)) for i in range(3)}, 'stump_0': lambda: stump(51), 'stump_1': lambda: stump(58, .105, .27),
          'tub_0': lambda: tub(61, [(0, 0), (1, 0), (0, 2), (0, 0), (3, 0)]), 'tub_1': lambda: tub(67, [(2, 0), (0, 1), (2, 2), (1, 0), (1, 1)])}
if __name__ == '__main__':
    for name in sys.argv[1:] or PIECES: write(name, PIECES[name]())
