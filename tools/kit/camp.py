"""python -B tools/kit/camp.py [name ...]: the hero's camp, piece by piece: tent, chests, shipping crate, letter box, camp fire, plot sign, food bowl.
They came from an image-to-mesh service before (one melted skin each, blurred at arm's length) or were boxes and cylinders. Same hand as town.py:
thick peeled wood with pale worn edges, rope where two poles meet, cloth sewn from panels, round pegs. Pieces face -z and stand on y = 0."""
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from atlas import aspect, cell
from kit import Mesh, bake, box, card, euler, lin, shell, skin, solid, tone, tube, turn, unit, write
from timber import EDGE, UP, bloom, disc, moss_pad, wood
from town import (BRASS, CLAY, CLOTH, CREAM, HONEY, ROSE, apple, arc, awning, ball, boards, cabbage, carrot, cloud, crate, lashing, leaf, paintwork, pegs, pillow, plank, plate, pole, rope, sack, star, stone, swatch, tiles)

SKY, CANVAS, WINE, INK = (122, 172, 208), (250, 240, 218), (196, 92, 84), (92, 70, 66)


# ---- cloth ----------------------------------------------------------------------------------------------------------------------------------
def weave(rng, P, metres=.9):
    """Coordinates in the painted cloth that follow the surface; they run to and fro so that no seam shows."""
    u0, v0, u1, v1 = cell('cloth', inset=10); a = np.concatenate((np.zeros((1, P.shape[1])), np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=2), 0))); b = np.concatenate((np.zeros((P.shape[0], 1)), np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=2), 1)), 1)
    saw = lambda t: np.abs((t % 2) - 1); return np.stack((u0 + (u1 - u0) * saw(b / metres + rng.uniform(0, 1)), v0 + (v1 - v0) * saw(a / metres + rng.uniform(0, 1))), -1)


def normals(P, out):
    a, b = np.gradient(P, axis=0), np.gradient(P, axis=1); n = np.cross(a, b); n = unit(n + 1e-12); s = np.sign(np.einsum('ijk,ijk->ij', n, np.broadcast_to(out, P.shape))); return n * np.where(s == 0, 1, s)[..., None]


def sheet(mesh, P, N, T, C, w=0., layer=0):
    """A grid of points as triangles, wound towards its normals."""
    n, m = P.shape[:2]; i, j = np.meshgrid(np.arange(n - 1), np.arange(m - 1), indexing='ij'); i, j = i.ravel(), j.ravel(); C = np.broadcast_to(C, P.shape); w = np.broadcast_to(w, (n, m))
    I = np.concatenate((np.stack((i, i, i + 1), 1), np.stack((i, i + 1, i + 1), 1))); J = np.concatenate((np.stack((j, j + 1, j + 1), 1), np.stack((j, j + 1, j), 1))); q = P[I, J]
    flip = np.einsum('ij,ij->i', np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]), N[I, J].mean(1)) < 0; I, J = np.where(flip[:, None], I[:, ::-1], I), np.where(flip[:, None], J[:, ::-1], J)
    keep = np.linalg.norm(np.cross(P[I, J][:, 1] - P[I, J][:, 0], P[I, J][:, 2] - P[I, J][:, 0]), axis=1) > 1e-9; I, J = I[keep], J[keep]; return mesh.add(P[I, J], N[I, J], T[I, J], C[I, J], w[I, J], layer)


def drape(mesh, rng, P, out, rgb, inner=None, thick=.008, metres=.9, fold=.20, top=.14):
    """A piece of cloth over a grid of points: crests of its folds light, valleys dark, the inside in its own colour."""
    P = np.asarray(P, float); N = normals(P, out); base = np.asarray(rgb, float); base = np.minimum(2, tone(CLOTH, *base)) if base.ndim == 1 else base
    lap = np.zeros(P.shape[:2]); lap[:, 1:-1] = np.einsum('ijk,ijk->ij', P[:, 1:-1] - (P[:, :-2] + P[:, 2:]) / 2, N[:, 1:-1]); lap[1:-1] += np.einsum('ijk,ijk->ij', P[1:-1] - (P[:-2] + P[2:]) / 2, N[1:-1]); k = np.clip(lap / max(1e-4, np.abs(lap).max()), -1, 1)[..., None]
    T = weave(rng, P, metres); sheet(mesh, P + N * thick / 2, N, T, np.minimum(2, base * (1 + fold * k + top * N[..., 1:2])))
    if inner is not None: c = np.minimum(2, tone(CLOTH, *inner)); sheet(mesh, P - N * thick / 2, -N, T, np.minimum(2, c * (1 - fold * k)))
    return mesh


def hem(mesh, rng, path, r=.014, rgb=ROSE, sides=5, squash=1.):
    """A rolled edge sewn to cloth."""
    path = np.asarray(path, float); pos, nrm, run = tube(path, r, sides); u0, v0, u1, v1 = cell('cloth', inset=10); s = np.linspace(0, 1, sides + 1); saw = np.abs((run / .5) % 2 - 1)
    uv = np.stack((np.broadcast_to((u0 + (u1 - u0) * saw)[:, None], pos.shape[:2]), np.broadcast_to(v0 + (v1 - v0) * (.2 + .25 * s), pos.shape[:2])), -1); c = np.minimum(2, tone(CLOTH, *rgb)); return skin(mesh, pos, nrm, uv, np.minimum(2, c * (.82 + .34 * (nrm[..., 1:2] * .5 + .5))), close=(r * .5, r * .5))


def stitches(mesh, a, b, out, step=.05, size=(.024, .0065), rgb=(255, 252, 236)):
    """A row of short threads from a to b that lie on the cloth."""
    a, b, out = np.asarray(a, float), np.asarray(b, float), unit(np.asarray(out, float)); d = b - a; L = np.linalg.norm(d); d /= L; s = unit(np.cross(out, d)); u0, v0, u1, v1 = cell('cloth', inset=20); t = np.array([[(u0 + u1) / 2, (v0 + v1) / 2]] * 3); c = np.minimum(2, tone(CLOTH, *rgb) * 1.1)
    for i in range(int(L / step)):
        m = a + d * (i + .5) * step + out * .006; x, y = d * size[0] / 2, s * size[1] / 2; q = np.array([m - x - y, m + x - y, m + x + y, m - x + y])
        for tri in ((0, 1, 2), (0, 2, 3)):
            p = q[list(tri)]; p = p if np.cross(p[1] - p[0], p[2] - p[0]) @ out > 0 else p[::-1]; mesh.add([p], out, [t], c)


def stake(mesh, rng, at, lean, high=.17):
    """A tent peg: a hewn stick with a notch for the line."""
    a = np.asarray(at, float); w = unit(np.asarray(lean, float)); pole(mesh, rng, [a - w * .05, a + w * high * .55, a + w * high], [.017, .020, .022], 6, '3', (1.02, .98, .92))


# ---- the tent -----------------------------------------------------------------------------------------------------------------------------------
def tent(seed=201):
    """2.2 m wide, 1.8 m high: two frames of peeled poles tied at the ridge, canvas sewn from cream and sky-blue panels that sags between them, a wine-red
    lining where the door is rolled aside, a made bed inside, a string of small flags, a cloud cut out of wood over the door."""
    rng = np.random.default_rng(seed); m = Mesh(); W, D, H = .98, .86, 1.50; pale = (1.06, 1.0, .92); dirt = Mesh()
    foot = lambda s, z: np.array([s * W, 0, z]); top = lambda z: np.array([0, H, z])
    for z, k in ((-D, 1.), (D, .96)):                                                                                                   # the two frames: poles that cross
        for s in (-1, 1):
            a = foot(s, z); d = unit(top(z) - a); L = np.linalg.norm(top(z) - a); off = np.array([0, 0, .034 * s * (1 if z < 0 else -1)]); p = np.stack([a - d * .06 + off, a + d * L * .33 + off + [s * .008, 0, .006], a + d * L * .7 + off + [-s * .006, 0, 0], a + d * (L + .27 * k) + off]); pole(m, rng, p, [.050, .047, .044, .039], 8, '3' if s > 0 else '2', pale, low=.35)
        lashing(m, rng, top(z) + [0, .004, 0], (0, .10, 1), .062, 4, .016)
        lashing(m, rng, top(z) + [0, -.02, 0], (1, .15, .2), .060, 3, .015)
    pole(m, rng, [top(-D - .16) - UP * .060, top(0) - UP * .078, top(D + .12) - UP * .062], [.034, .036, .033], 7, '3', pale)             # ridge pole
    for s in (-1, 1):                                                                                                                   # sills on the ground
        pole(m, rng, [[s * (W + .015), .045, -D - .11], [s * (W + .025), .050, 0], [s * (W + .015), .045, D + .11]], [.048, .052, .047], 8, '2', (1.0, .95, .88), low=.12)
        for z in (-D + .015, D - .015): lashing(m, rng, (s * (W - .012), .085, z), (0, 0, 1), .055, 2, .015)
    # canvas: seven panels from front to back, each a little sagged; the seams are welts
    widths = np.array([.17, .27, .22, .30, .22, .27, .17]); edges = np.r_[0, np.cumsum(widths)] / widths.sum() * (2 * D + .20) - (D + .10); colours = (SKY, CANVAS, SKY, CANVAS, SKY, CANVAS, SKY)
    def roof(s, z, t):
        """s: side, z: along the ridge, t: 0 ridge .. 1 hem."""
        z, t = np.broadcast_arrays(np.asarray(z, float), np.asarray(t, float)); hang = np.cos(np.clip(z / (D + .1), -1, 1) * np.pi / 2); pull = np.exp(-((np.abs(z) - .52) / .13) ** 2) * t ** 2; sag = .085 * hang * np.sin(np.pi * t) ** 1.1 + .034 * hang * t - .030 * pull; wave = .013 * np.sin(z * 17 + s) * t ** 2.5 + .007 * np.sin(z * 31) * t ** 3; a, b = np.array([0, H - .008]), np.array([W + .035, .075]); n = np.array([b[1] - a[1], -(b[0] - a[0])]); n = -n / np.linalg.norm(n)
        x = a[0] + (b[0] - a[0]) * t + n[0] * (.050 - sag + wave) * np.minimum(1, t * 8); y = a[1] + (b[1] - a[1]) * t + n[1] * (.050 - sag + wave) + .02 * (t < .01) - .030 * hang * (1 - t) ** 2; return np.stack((s * x, y, z), -1)
    t = np.array([0, .06, .16, .28, .41, .54, .67, .79, .90, 1.0])
    for s in (-1, 1):
        n = np.array([s * .82, .56, 0])
        for i, rgb in enumerate(colours):
            z = np.linspace(edges[i], edges[i + 1], 3); g = roof(s, z[None, :], t[:, None]); base = np.minimum(2, tone(CLOTH, *rgb)) * (1.04 - .20 * np.clip(t[:, None, None] - .55, 0, 1) - .10 * (t[:, None, None] > .97)); drape(m, rng, g, n, np.broadcast_to(base, g.shape), WINE, .010, .8, .10)
        for i in range(1, 7): p = roof(s, np.full(6, edges[i]), np.linspace(.0, 1, 6)); hem(m, rng, p + n * .006, .0070, (255, 248, 230), 4)
        low = roof(s, np.linspace(edges[0], edges[-1], 13), np.ones(13)); hem(m, rng, low, .019, HONEY, 5)                                  # a rope sewn into the hem
        for z in (edges[0] + .006, edges[-1] - .006): hem(m, rng, roof(s, np.full(8, z), np.linspace(.0, 1, 8)), .017, HONEY, 5)
        for z in (-.52, .52): p = roof(s, np.array([z]), np.array([1.]))[0]; q = np.array([s * (W + .30), .05, z * 1.12]); rope(m, np.stack([p, (p + q) / 2 - UP * .012, q]), .0085, 4); stake(m, rng, q - UP * .05, (s * .35, 1, 0))
    # a patch with a star, sewn over a tear on the right-hand slope near the front
    n = unit(np.array([.84, .55, 0])); skin_ = lambda z, t, up: roof(1, np.asarray(z, float), np.asarray(t, float)) + n * up; zz, tt = np.linspace(-.545, -.325, 5), np.linspace(.565, .705, 5); drape(m, rng, skin_(zz[None, :] + .012 * np.sin(tt[:, None] * 40), tt[:, None], .017), n, HONEY, None, .006, .8, .06)
    c4 = [skin_([z], [t], .021)[0] for z, t in ((-.530, .575), (-.340, .575), (-.340, .695), (-.530, .695))]
    for a, b in zip(c4, c4[1:] + c4[:1]): stitches(m, a, b, n, .030, (.018, .006), (232, 120, 96))
    o = star(.056, .55); mid = skin_([-.435], [.635], .026)[0]; along, down = np.array([0, 0, 1.]), unit(skin_([-.435], [.66], .02)[0] - skin_([-.435], [.61], .02)[0]); ring = mid + o[:, :1] * along - o[:, 1:] * down; c = np.minimum(2, tone(CLOTH, *CREAM) * 1.05); uv = swatch('cloth', rng)(ring, n, 'face')
    for i in range(10): j = (i + 1) % 10; q = np.array([mid, ring[i], ring[j]]); q = q if np.cross(q[1] - q[0], q[2] - q[0]) @ n > 0 else q[::-1]; m.add([q], n, [uv[[0, i, j]]], c)
    # the back: one triangle of canvas, laced down the middle
    for s in (-1, 1): g = np.stack([np.stack([[s * (W - .02) * u * v, H - .06 - (H - .09) * v, D - .015 + .022 * np.sin(np.pi * u) * v] for u in np.linspace(0, 1, 5)]) for v in np.linspace(.02, 1, 7)]); drape(m, rng, g, (0, 0, 1), CANVAS if s > 0 else (244, 232, 208), WINE, .010, .8, .10)
    # the door: two flaps, each swept to its pole and tied there
    for s in (-1, 1):
        rows = np.linspace(0, 1, 13); cols = np.linspace(0, 1, 13); tie = .60; g = np.zeros((13, 13, 3))
        for i, v in enumerate(rows):
            y = H - .070 - (H - .110) * v; pole_x = (W - .035) * (1 - (y - .02) / (H - .02)); pinch = np.exp(-((v - tie) / .13) ** 2); free = np.interp(v, [0, .12, .35, tie, .78, 1], [.985, .80, .52, .60, .44, .40]) * pole_x; amp = .020 + .026 * v - .012 * pinch
            for j, u in enumerate(cols): x = pole_x + (free - pole_x) * u; g[i, j] = [s * x, y + .012 * np.sin(u * np.pi) * (v > .95), -D + .030 - amp * np.sin(u * np.pi * 5.0 + .6) * min(1, v * 4) - .055 * pinch * np.sin(np.pi * u) - .020 * u * v]
        for rows_, cols_, rgb in ((slice(0, 11), slice(0, 11), CANVAS), (slice(10, 13), slice(0, 11), SKY), (slice(0, 13), slice(10, 13), WINE)): drape(m, rng, g[rows_, cols_], (0, 0, -1), rgb, WINE, .008, .8, .30)    # sewn from three cloths
        hem(m, rng, g[10, :11] + [0, 0, -.006], .0075, CREAM, 4); hem(m, rng, g[:, 10] + [0, 0, -.006], .0065, CREAM, 4); hem(m, rng, g[:, -1] + [0, 0, -.004], .012, WINE, 5)
        i = int(np.argmin(np.abs(rows - tie))); a, b = g[i, 0], g[i, -1]; c = (a + b) / 2 + [0, 0, -.035]; rx, rz = abs(a[0] - b[0]) / 2 + .030, .072; q = np.linspace(0, 2 * np.pi, 15); loop = c + np.stack((np.cos(q) * rx, .012 * np.sin(q * 2) - .04 * np.cos(q) * s, np.sin(q) * rz), 1); hem(m, rng, loop, .013, HONEY, 5)
        k = c + [0, 0, -rz - .004]; ball(m, k, .021, np.minimum(2, tone(CLOTH, *HONEY)), 'cloth', 3, 6)
        for d in (-1, 1): hem(m, rng, [k, k + [d * .030, -.050, -.012], k + [d * .040, -.115, -.004]], .0085, HONEY, 4)                             # the ends of the bow
    # inside: a plank floor, a made bed, a pillow, a book
    for i in range(6): plank(m, rng, (.285, .030, 2 * D - .16), (-.735 + .294 * i, .012 + rng.uniform(-.003, .003), .02), None, (2, 3, 4)[i % 3], .008, (.86, .80, .78))
    lie = lambda X, Z: np.stack((X * .62, .070 + .155 * np.clip((1 - np.abs(X) ** 4) * (1 - np.abs(Z) ** 4), 0, 1) ** .30 + .010 * np.sin(X * 7) * np.sin(Z * 6), .30 + Z * .36), -1); quilts = (ROSE, CREAM, SKY, HONEY)
    for i in range(6):                                                                                                                  # the quilt: square patches, each a little puffed
        for j in range(4):
            a, b = np.linspace(-1 + i / 3, -1 + (i + 1) / 3, 4), np.linspace(-1 + j / 2, -1 + (j + 1) / 2, 4); X, Z = np.meshgrid(a, b, indexing='ij'); g = lie(X, Z); g[..., 1] += .014 * np.outer(np.sin(np.linspace(0, np.pi, 4)), np.sin(np.linspace(0, np.pi, 4))); drape(m, rng, g, UP, quilts[(i + 2 * j + (i // 3)) % 4], None, .006, .6, .10)
    pillow(m, rng, np.array([.36, .285, .36]), (.38, .14, .28), CREAM, euler(8, 14, -10), SKY)
    # bunting along the front edges
    for s in (-1, 1):
        a, b = roof(s, np.array([edges[0] - .02]), np.array([.05]))[0], roof(s, np.array([edges[0] - .02]), np.array([.93]))[0]; line = np.stack([a + (b - a) * u - UP * (.060 * np.sin(np.pi * u)) + [s * .012, 0, -.030] for u in np.linspace(0, 1, 11)]); rope(m, line, .0065, 4)
        for i, u in enumerate((1.4, 3.0, 4.6, 6.2, 7.8)):
            j = int(u); p = line[j] + (line[j + 1] - line[j]) * (u - j); d = unit(line[j + 1] - line[j]); w = .058; q = np.stack([p - d * w, p + d * w, p - UP * .125 + d * rng.uniform(-.012, .012) + [0, 0, -.012]]); rgb = (HONEY, ROSE, CREAM, SKY, HONEY)[i]; c = np.minimum(2, tone(CLOTH, *rgb)); uv = swatch('cloth', rng, .5)(q, np.array([0, 0, 1.]), 'face')
            for nn, o in ((np.array([0, .1, -1.]), 1), (np.array([0, .1, 1.]), -1)):
                tri = q if np.cross(q[1] - q[0], q[2] - q[0]) @ nn > 0 else q[::-1]; m.add([tri], unit(nn), [uv if tri is q else uv[::-1]], [np.array([c * 1.1, c * 1.1, c * .92])[slice(None) if tri is q else slice(None, None, -1)]])
    # the cloud over the door, on two short cords
    q = Mesh(); plate(q, cloud(.40, .045, [(-.27, .058, .040), (.02, .100, .055), (.29, .062, .042)], -.030), .034, .010, paintwork(CLAY, CREAM), swatch('clay', rng), back=True); plate(q, star(.042, .55), .016, .005, paintwork(CLAY, HONEY), swatch('clay', rng), None, (.008, .070, -.022), back=False); m.join(q, turn((0, 0, 1), -3), (0, H - .35, -D - .115))
    for s in (-1, 1): rope(m, [[s * .13, H - .262, -D - .115], [s * .10, H - .165, -D - .100], [s * .045, H - .060, -D - .090]], .0065, 4)
    # a pennant on the left-hand pole
    tip = top(-D) + unit(top(-D) - foot(1, -D)) * .25 + [0, 0, .034 * -1 * -1]; n_ = 8; g = np.zeros((n_, 4, 3))
    for i, u in enumerate(np.linspace(0, 1, n_)):
        h = .105 * (1 - u) + .004
        for j, v in enumerate(np.linspace(1, -1, 4)): g[i, j] = tip + [-.30 * u, -.012 + v * h * .62 - .055 * u, .030 * np.sin(u * 5.2) * u]
    drape(m, rng, g, (0, 0, -1), ROSE, (206, 92, 84), .006, .5, .30)
    return bake(m, .42, 44, shade=lin(134, 118, 150), foot=.10)


# ---- painted wood and metal ------------------------------------------------------------------------------------------------------------------
PLANKS = ((229, 194, 146), (218, 175, 126), (206, 159, 110), (188, 140, 97), (164, 116, 82), (142, 97, 71), (116, 80, 60), (98, 68, 53))   # mean colour of each painted board
GILT = (232, 174, 86)                                               # brass, painted: warm, never green


def dyed(rng, rgb, row, vary=.05, bare=1.):
    """Boards painted in one colour; the paint has worn off the edges and the wood shows."""
    c = tone(PLANKS[row], *rgb) * rng.uniform(1 - vary, 1 + vary); c = c * min(1, 1.98 / c.max())      # what the sheet cannot give is darker, not greener
    return lambda q, n, kind: np.minimum(2, c * (.94 + .18 * max(0, n[1]) - .20 * max(0, -n[1])) if kind == 'face' else c * (1 - .72 * bare) + EDGE * (1.16 + .30 * max(0, n[1])) * .72 * bare)


def painted(mesh, rng, size, at, rgb, rot=None, row=1, bevel=.011, rough=.003, taper=(1, 1)):
    size = np.asarray(size, float); a = int(np.argmax(size)); return solid(mesh, shell(box(size, (0, 0, 0), taper, 0, rng, rough), bevel), dyed(rng, rgb, row), boards(rng, row, a, 1.9, max(.12, np.sort(size)[1] * 1.05)), rot, at)


def band(mesh, rng, path, out, side, width, thick, rgb=GILT, name='clay', mean=CLAY):
    """A flat strap bent along a path, its two edges rounded."""
    path = np.asarray(path, float); n = len(path); out = unit(np.broadcast_to(np.asarray(out, float), path.shape)); side = unit(np.asarray(side, float)); b = min(.007, width * .22); u0, v0, u1, v1 = cell(name, inset=8); run = np.r_[0, np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]
    prof = ((-width / 2, -.004), (-width / 2, thick - b * .7), (-width / 2 + b, thick), (width / 2 - b, thick), (width / 2, thick - b * .7), (width / 2, -.004)); lean = ((.15, -1), (.7, -.75), (1, -.18), (1, .18), (.7, .75), (.15, 1)); c = np.minimum(2, tone(mean, *rgb)); k = np.array([.62, 1.38, .98, .98, 1.38, .62])
    P = np.stack([path + side * x + out * y for x, y in prof], 1); N = unit(np.stack([out * a + side * d for a, d in lean], 1)); f = np.abs((run / .5 + rng.uniform(0, 1)) % 2 - 1); T = np.stack((np.broadcast_to((u0 + (u1 - u0) * f)[:, None], (n, 6)), np.broadcast_to(v0 + (v1 - v0) * np.array([.1, .2, .3, .7, .8, .9]), (n, 6))), -1)
    return skin(mesh, P, N, T, np.minimum(2, c * k[None, :, None] * (.90 + .20 * N[..., 1:2])), close=(None, None))


def rivets(mesh, spots, r=.013, rgb=(252, 220, 140)):
    for p, way in spots:
        way = unit(np.asarray(way, float)); q = Mesh(); ball(q, (0, 0, 0), (r, r * .6, r), np.minimum(2, tone(CLAY, *rgb) * 1.12), 'clay', 2, 6, dark=.8); a = unit(np.cross(way, [.3, .2, 1])); mesh.join(q, np.stack((a, way, np.cross(a, way)), 1), p)


def straw(g, rng, at, spread, n, size=.16, tint=(1.62, 1.22, .62)):
    """Wisps of hay that stick out."""
    for i in range(n): a = rng.uniform(0, 6.28); o = np.array([np.cos(a), 0, np.sin(a)]); r = np.sqrt(rng.uniform(0, 1)); p = np.asarray(at) + o * r * np.asarray(spread); card(g, cell('blooms', 1, 3), (size * aspect('blooms', 1, 3), size * rng.uniform(.7, 1.1)), p, unit(o + UP * .4), unit(UP * .55 + o), lin(255, 250, 220) * np.array(tint), (0, .1), .35, 2, normal=unit(UP + o * .4), foot=lin(210, 190, 150) * np.array(tint) * .7)


def clover(r):
    """A four-leaved clover: four hearts that meet in the middle."""
    out = []
    for k in range(4):
        a = np.radians(90 * k); t = np.radians(np.array([-26, -30, -20, -8, 0, 8, 20, 30, 26])); d = np.array([.45, .82, 1.0, .98, .86, .98, 1.0, .82, .45]) * r; out.append(np.stack((np.cos(a + t) * d, np.sin(a + t) * d), 1))
    return np.concatenate(out)


# ---- chests ---------------------------------------------------------------------------------------------------------------------------------
W, D, BASE, ARCH = .86, .58, .36, .245                              # both chests: width, depth, height of the box, height of the lid's arch
LOOK = (dict(board=None, frame=3, lid=None, mark='cloud', inside=(150, 190, 208)), dict(board=(84, 150, 158), frame=4, lid=(96, 166, 170), mark='star', inside=WINE))


def chest_base(kind, seed=211):
    """The box: three boards a side between corner posts, brass shoes and straps, a lock with a keyhole, rope handles, cloth inside."""
    rng = np.random.default_rng(seed + kind); m = Mesh(); L = LOOK[kind]; z0 = D / 2 - .022; x0 = W / 2 - .022
    put = lambda size, at, row: painted(m, rng, size, at, L['board'], None, row, .010) if L['board'] else plank(m, rng, size, at, None, row, .010, (1.04, 1.0, .94))
    for i in range(3):
        y = .024 + i * .106
        for s in (-1, 1): put((W - .07, .102, .036), (0, y, s * z0), (1, 2, 1)[i]); put((.036, .102, D - .07), (s * x0, y, 0), (2, 1, 2)[i])
    plank(m, rng, (W - .06, .030, D - .06), (0, .012, 0), None, 5, .006)
    for s in (-1, 1):
        for t in (-1, 1):
            c = np.array([s * (W / 2 - .030), 0, t * (D / 2 - .030)]); plank(m, rng, (.074, BASE - .010, .074), c, None, L['frame'], .012)
            for y, h in ((-.004, .070),): solid(m, shell(box((.094, h, .094)), .010), paintwork(CLAY, GILT, 1.25), swatch('clay', rng), None, c + [0, y, 0]); rivets(m, [(c + [0, y + h * .55, t * .049], (0, 0, t)), (c + [s * .049, y + h * .55, 0], (s, 0, 0))])
        plank(m, rng, (W + .014, .044, .060), (0, BASE - .044, s * (D / 2 - .026)), None, L['frame'], .012); plank(m, rng, (.060, .044, D - .10), (s * (W / 2 - .026), BASE - .044, 0), None, L['frame'], .012)
    for x in (-.215, .215):
        for s in (-1, 1): band(m, rng, [(x, .018, s * (D / 2 - .004)), (x, .17, s * (D / 2 - .004)), (x, BASE - .046, s * (D / 2 - .004))], (0, 0, s), (1, 0, 0), .056, .010); rivets(m, [((x, y, s * (D / 2 + .007)), (0, 0, s)) for y in (.055, .170, .285)])
    plate(m, np.concatenate((arc(0, -.052, .052, 180, 360, 7), arc(.052, .052, .022, -20, 90, 4), arc(-.052, .052, .022, 90, 200, 4))), .024, .008, paintwork(CLAY, (246, 196, 98), 1.2), swatch('clay', rng), None, (0, .238, -D / 2 - .010), back=False)
    ball(m, (0, .236, -D / 2 - .023), (.015, .015, .005), lin(92, 66, 58), 'clay', 3, 8); plate(m, np.array([[-.006, 0], [.006, 0], [.010, -.036], [-.010, -.036]]), .006, .002, paintwork(CLAY, (74, 52, 48), 1.), swatch('clay', rng), None, (0, .232, -D / 2 - .023), back=False)
    for s in (-1, 1):                                                                                                                      # rope handles
        x = s * (W / 2 + .012)
        for z in (-.095, .095): ball(m, (x, .240, z), (.020, .026, .026), np.minimum(2, tone(CLAY, *GILT) * 1.1), 'clay', 3, 8)
        a = np.linspace(0, np.pi, 9); rope(m, np.stack((x + s * (.008 + .030 * np.sin(a)), .236 - .078 * np.sin(a), -.095 * np.cos(a)), 1), .0150, 6)
    a, b, y1 = W / 2 - .044, D / 2 - .044, BASE - .006; grid = lambda p, q, r: np.stack([np.stack([np.asarray(p) + (np.asarray(q) - p) * u + (np.asarray(r) - p) * v for u in np.linspace(0, 1, 4)]) for v in np.linspace(0, 1, 3)])
    for s in (-1, 1): drape(m, rng, grid((-a, .10, s * b), (a, .10, s * b), (-a, y1, s * b)), (0, 0, -s), L['inside'], None, .002, .7, 0, 0); drape(m, rng, grid((s * a, .10, -b), (s * a, .10, b), (s * a, y1, -b)), (-s, 0, 0), L['inside'], None, .002, .7, 0, 0)
    u = np.linspace(-1, 1, 9); X, Z = np.meshgrid(u, u, indexing='ij'); g = np.stack((X * a, .135 + .055 * ((1 - X ** 4) * (1 - Z ** 4)) ** .5 - .020 * np.exp(-(X ** 2 + Z ** 2) * 14), Z * b), -1); drape(m, rng, g, UP, L['inside'], None, .002, .7, .12)
    if kind: moss_pad(m, rng, np.array([-.40, .050, -.30]), (-.4, .5, -1), .046, .95); moss_pad(m, rng, np.array([.33, .030, -.315]), (.2, .5, -1), .036, .9); moss_pad(m, rng, np.array([.445, .10, .10]), (1, .4, 0), .040, .9)
    return bake(m, .30, 40, foot=.08)


def chest_lid(kind, seed=214):
    """The lid, hung from its back edge: the hinge is the origin, the front lies at z = -D. Seven boards over an arch, brass over the ends and the straps."""
    rng = np.random.default_rng(seed + kind); m = Mesh(); L = LOOK[kind]; mid = -D / 2; point = lambda deg, k=1.: np.stack((0 * np.asarray(deg, float), np.sin(np.radians(deg)) * ARCH * k, mid - np.cos(np.radians(deg)) * D / 2 * k), -1); away = lambda deg: unit(np.stack((0 * np.asarray(deg, float), np.sin(np.radians(deg)) / ARCH, -np.cos(np.radians(deg)) / (D / 2)), -1))
    edge = np.degrees(np.interp(np.linspace(0, 1, 8), *(lambda t: (np.r_[0, np.cumsum(np.hypot(np.diff(np.cos(t)) * D / 2, np.diff(np.sin(t)) * ARCH))] / np.hypot(np.diff(np.cos(t)) * D / 2, np.diff(np.sin(t)) * ARCH).sum(), t))(np.linspace(np.radians(8), np.radians(172), 200)))); P = point(edge)
    for i in range(7):
        a, b = P[i], P[i + 1]; t = unit(b - a); n = unit(np.cross(t, (1., 0, 0))); n = n if n @ away((edge[i] + edge[i + 1]) / 2) > 0 else -n; R = np.stack((np.array([1., 0, 0]), t, np.cross((1., 0, 0), t)), 1); size = (W - .06, np.linalg.norm(b - a) * 1.03, .034); at = a - n * .017 - [0, .0, 0]
        if L['lid']: painted(m, rng, size, at, L['lid'] if i % 2 else L['board'], R, (1, 2)[i % 2], .010)
        else: plank(m, rng, size, at, R, (1, 0, 1, 2, 1, 0, 1)[i], .010, (1.05, 1.01, .95))
    half = np.degrees(np.linspace(np.radians(4), np.radians(176), 15)); q = point(half, .93); side = turn((0, 1, 0), 90)
    for s in (-1, 1): plate(m, np.stack(((q[:, 2] - mid) * -1, q[:, 1]), 1), .036, .008, dyed(rng, L['board'], 2) if L['board'] else wood(rng, (1.0, .96, .90)), boards(rng, 2, 0, 1.9, .24), side, (s * (W / 2 - .040), .006, mid))
    for s, z in ((-1, -D + .026), (1, -.026)): plank(m, rng, (W + .014, .042, .060), (0, .002, z), None, L['frame'], .012)
    for s in (-1, 1): plank(m, rng, (.060, .042, D - .10), (s * (W / 2 - .026), .002, mid), None, L['frame'], .012)
    arch = np.linspace(12, 168, 13)
    for x, w in ((-W / 2 + .034, .066), (W / 2 - .034, .066), (-.215, .056), (.215, .056)): band(m, rng, point(arch, 1.012) + [x, 0, 0], away(arch), (1, 0, 0), w, .011); rivets(m, [(point(d, 1.055) + [x, 0, 0], away(d)) for d in (30, 90, 150)])
    band(m, rng, [(0, .058, -D - .004), (0, .010, -D - .008), (0, -.050, -D - .018), (0, -.086, -D - .020)], (0, .1, -1), (1, 0, 0), .058, .011, (255, 206, 104)); a = np.linspace(0, 2 * np.pi, 13); rope(m, np.stack((np.sin(a) * .026, -.092 - .026 * np.cos(a) - .010, np.full(13, -D - .036)), 1), .0065, 5)
    d = 38.; n = away(d); up = unit(np.cross(n, (1., 0, 0))); up = up if up[1] > 0 else -up; R = np.stack((np.cross(up, -n), up, -n), 1); R = R if np.linalg.det(R) > 0 else R @ np.diag([-1., 1, 1]); at = point(d, 1.02)
    if L['mark'] == 'star': plate(m, arc(0, 0, .094, 0, 337, 16), .018, .007, paintwork(CLAY, CREAM, 1.1), swatch('clay', rng), R, at + n * .004, back=False); plate(m, star(.076, .54), .020, .007, paintwork(CLAY, (250, 196, 84), 1.2), swatch('clay', rng), R, at + n * .016, back=False)
    else: plate(m, cloud(.24, .030, [(-.24, .046, .020), (.02, .070, .030), (.28, .044, .018)], -.036), .022, .008, paintwork(CLAY, (252, 246, 232), 1.1), swatch('clay', rng), R, at + n * .008 - up * .02, back=False)
    if kind: moss_pad(m, rng, point(118, 1.0) + [.30, 0, 0], away(118), .050, .95)
    return bake(m, .24, 36, ground=False)


def shipbox(seed=221):
    """The shipping bin: an open crate on four round posts, half a lid, hay with a cabbage, carrots and apples in it, a clover badge on the front."""
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh(); w, d, h = .80, .66, .50
    for s in (-1, 1):
        for t in (-1, 1): pole(m, rng, [(s * w / 2, -.01, t * d / 2), (s * w / 2, .28, t * d / 2), (s * (w / 2 + .003), h + .055, t * d / 2)], [.048, .044, .041], 8, '3', (1.05, 1.0, .94), low=.2); lashing(m, rng, (s * w / 2, .430, t * d / 2), (0, 1, 0), .043, 2, .011)
        for i in range(3): plank(m, rng, (w - .02, .128, .032), (0, .030 + i * .148, s * (d / 2 - .012)), None, (2, 1, 2)[i], .010, (1.04, 1, .95)); plank(m, rng, (.032, .128, d - .02), (s * (w / 2 - .012), .030 + i * .148, 0), None, (1, 2, 1)[i], .010, (1.04, 1, .95))
    plank(m, rng, (w - .04, .03, d - .04), (0, .02, 0), None, 5, .006)
    for i in range(2): plank(m, rng, (w + .10, .034, .150), (0, h - .012 + .004 * i, d / 2 - .040 - .156 * i), None, (1, 2)[i], .012, (1.06, 1.02, .96), rough=.005)
    for s in (-1, 1): plank(m, rng, (.060, .026, .33), (s * .26, h + .022, d / 2 - .118), None, 4, .009); pegs(m, [((s * .26, h + .050, d / 2 - .040 - .156 * i), (0, 1, 0)) for i in range(2)], .013)
    u = np.linspace(-1, 1, 9); X, Z = np.meshgrid(u, u, indexing='ij'); hay = np.stack((X * (w / 2 - .034), .395 + .040 * (1 - np.maximum(np.abs(X), np.abs(Z)) ** 3) + .014 * np.sin(X * 9 + 1) * np.cos(Z * 8), Z * (d / 2 - .034)), -1); drape(m, rng, hay, UP, (226, 184, 104), None, .002, .35, .35)
    straw(g, rng, (0, .425, -.10), (.36, 1, .20), 12)
    cabbage(m, g, rng, (-.225, .415, -.130), .098, 6); cabbage(m, g, rng, (-.045, .405, -.215), .078, 5)
    for i, (x, z, a, b) in enumerate(((.10, -.19, 74, 30), (.17, -.12, 80, 12), (.23, -.21, 70, -14))): R = euler(-a, b, 0); carrot(m, rng, (x, .445 + .010 * i, z), R, 1.25); leaf(g, np.array([x, .445 + .010 * i, z]), unit(R @ np.array([.2, 0, 1])), .17, (1.05, 1.1, .8), (1, 3), up=R @ np.array([0, -1., .1]))
    for i, (x, z) in enumerate(((.30, -.06), (.21, -.02), (.29, .04))): apple(m, g, rng, (x, .468, z), i)
    c = np.array([0, .245, -d / 2 - .020]); plate(m, arc(0, 0, .128, 0, 345, 22), .026, .009, dyed(rng, CREAM, 0, 0., .6), boards(rng, 0, 0, 1.9, .28), None, c, back=False); plate(m, clover(.096), .022, .007, paintwork(CLAY, (122, 182, 92), 1.22), swatch('clay', rng), turn((0, 0, 1), 45), c - [0, 0, .016], back=False); band(m, rng, [c + [.010, -.020, -.024], c + [.026, -.062, -.024], c + [.056, -.094, -.022]], (0, 0, -1), (1, .4, 0), .014, .006, (98, 156, 76), 'clay', CLAY)
    for s in (-1, 1): a = np.linspace(0, np.pi, 9); x = s * (w / 2 + .010); rope(m, np.stack((x + s * .034 * np.sin(a), .300 - .070 * np.sin(a), -.090 * np.cos(a)), 1), .0145, 6)
    casters = m.packed()[0]; bake(m, .32, 40, foot=.10); bake(g, .20, 24, shade=lin(126, 142, 160), ground=False, only=casters); return m.join(g)


def packet(m, rng, at, size, rgb, mark, tilt=0., lean=8.):
    """A paper bag of seeds: folded top, a coloured band, a picture of what grows out of it."""
    w, h = size; R = euler(lean, tilt, 0); q = Mesh(); solid(q, shell(box((w, h, w * .32), taper=(.92, .45), rng=rng, rough=.002), .005), paintwork(CLAY, CREAM, 1.08), swatch('clay', rng)); solid(q, shell(box((w * .97, h * .18, w * .20), (0, h * .86, 0)), .004), paintwork(CLAY, rgb, 1.15), swatch('clay', rng)); plate(q, mark, .006, .002, paintwork(CLAY, rgb, 1.1), swatch('clay', rng), None, (0, h * .46, -w * .148), back=False); m.join(q, R, at)


def seedstand(seed=231):
    """The seed stall: a blue and cream awning on two posts, a counter with trays of seedlings and paper bags, sacks of seed below, a wooden sprout as its sign."""
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh(); x1 = .66
    for s in (-1, 1):
        pole(m, rng, [(s * x1, -.01, .24), (s * (x1 + .002), .8, .24), (s * x1, 1.60, .24)], [.050, .044, .040], 8, '3', (1.06, 1.02, .96), low=.3); pole(m, rng, [(s * x1, -.01, -.34), (s * (x1 - .002), .7, -.34), (s * x1, 1.33, -.34)], [.047, .042, .038], 8, '3', (1.06, 1.02, .96), low=.3)
        ball(m, (s * x1, 1.635, .24), (.046, .040, .046), tone(CLAY, *BRASS), rings=3, sides=8); lashing(m, rng, (s * x1, 1.290, -.34), (0, 1, 0), .040, 2, .012); pole(m, rng, [(s * x1, .500, -.37), (s * x1, .500, .27)], [.032, .032], 7, '4', (1.05, 1, .95))
    pole(m, rng, [(-.78, 1.480, .25), (0, 1.475, .25), (.78, 1.480, .25)], [.036, .038, .036], 8, '2', (1.05, 1, .95)); pole(m, rng, [(-.78, 1.305, -.36), (0, 1.298, -.36), (.78, 1.305, -.36)], [.034, .036, .034], 8, '2', (1.05, 1, .95))
    awning(m, rng, 1.60, 7, (1.600, .33), (1.355, -.425), (SKY, CREAM), .115)
    for i, z in enumerate((-.300, -.145, .010, .165)): plank(m, rng, (1.44, .044, .150), (rng.uniform(-.006, .006), .522, z), None, (1, 2, 1, 2)[i], .012, (1.03, 1, .96), rough=.004)
    plate(m, np.concatenate(([[-.62, .0], [.62, .0]], cloud(1.24, .050, [(-.36, .075, .045), (-.18, .09, .055), (0, .105, .065), (.18, .09, .055), (.36, .075, .045)])[1:-1])) * [1, -1], .030, .010, dyed(rng, CREAM, 0, 0., .7), boards(rng, 0, 0, 1.9, .24), None, (0, .520, -.350))
    # a tray of seedlings, two rows of three pots; a stepped rack with paper bags
    crate(m, rng, (-.375, .566, -.120), (.50, .085, .34)); drape(m, rng, np.stack(np.meshgrid(np.linspace(-.60, -.15, 5), [.0], np.linspace(-.265, .025, 4), indexing='ij'), -1)[:, 0] + np.array([0, .632, 0]), UP, (112, 82, 66), None, .002, .4, .2)
    for i in range(4):
        for j in range(3): p = np.array([-.55 + .117 * i, .632, -.235 + .115 * j]); leaf(g, p, (rng.uniform(-.3, .3), .5, -1), rng.uniform(.085, .115), (1.15, 1.2, .85), (0, 3)); leaf(g, p, (rng.uniform(-1, 1), .5, 1), .075, (.95, 1.05, .8), (0, 3))
    plank(m, rng, (.62, .070, .15), (.335, .566, -.020), None, 3, .010); plank(m, rng, (.62, .140, .14), (.335, .566, .125), None, 4, .010); t = np.linspace(0, 2 * np.pi, 13)[:-1]; round_ = np.stack((np.cos(t), np.sin(t)), 1); drop = np.stack((np.sin(t) * (.5 + .5 * np.cos(t * .5) ** 2), np.cos(t)), 1); sprout = np.array([[-.10, -.9], [.10, -.9], [.10, -.1], [.9, .15], [.75, .75], [.10, .30], [0, .30], [-.10, .30], [-.75, .75], [-.9, .15], [-.10, -.1]])
    marks = (round_, sprout, star(1., .5), drop); inks = ((236, 128, 72), (126, 178, 92), (240, 186, 76), (222, 96, 92), (110, 164, 200))
    for row, (y, z, n) in enumerate(((.568, -.205, 4), (.638, -.040, 4), (.708, .110, 4))):
        for i in range(n): packet(m, rng, (.085 + .165 * i + rng.uniform(-.006, .006), y, z), (.118, .160), inks[(i + row * 2) % 5], marks[(i + row) % 4] * [.034, .040], rng.uniform(-9, 9))
    sack(m, rng, (-.42, 0, -.12), .165, .32, (232, 214, 178)); sack(m, rng, (-.09, 0, -.16), .150, .27, (206, 220, 226)); sack(m, rng, (.24, 0, -.08), .165, .33, (234, 206, 186))
    for (x, z, r, h), rgb in zip(((-.42, -.12, .165, .32), (-.09, -.16, .150, .27), (.24, -.08, .165, .33)), ((244, 206, 120), (150, 104, 76), (236, 236, 214))):
        for k in range(9): a = k * 2.4; d = r * .62 * np.sqrt(k / 9); ball(m, (x + np.cos(a) * d, h * .955, z + np.sin(a) * d), (.026, .017, .022), np.minimum(2, tone(CLAY, *rgb)), rings=2, sides=6)
    crate(m, rng, (.50, 0, -.14), (.27, .22, .30), turn((0, 1, 0), -6)); straw(g, rng, (.50, .20, -.14), (.11, 1, .12), 5, .12)
    # the sign between the posts: a sprout cut out of wood
    q = Mesh(); plate(q, arc(0, 0, .118, 0, 345, 20), .026, .009, dyed(rng, CREAM, 0, 0., .7), boards(rng, 0, 0, 1.9, .28)); t = np.linspace(0, 2 * np.pi, 17)[:-1]; blade = np.stack(((np.cos(t) + 1) * .043, np.sin(t) * .027 * (1 - .32 * np.cos(t))), 1); a = np.radians(33)
    plate(q, np.array([[-.007, -.078], [.007, -.078], [.009, .014], [-.009, .014]]), .018, .005, paintwork(CLAY, (108, 164, 86), 1.2), swatch('clay', rng), None, (0, 0, -.018), back=False)
    for s in (-1, 1): plate(q, (blade @ np.array([[np.cos(a), np.sin(a)], [-np.sin(a), np.cos(a)]]) + [.002, -.002]) * [s, 1], .022, .007, paintwork(CLAY, (124, 184, 94) if s > 0 else (112, 170, 88), 1.2), swatch('clay', rng), None, (0, 0, -.019), back=False)
    m.join(q, None, (0, 1.090, -.385))
    for s in (-1, 1): rope(m, [(s * .050, 1.190, -.385), (s * .080, 1.300, -.372)], .006, 4)
    casters = m.packed()[0]; bake(m, .34, 40, foot=.12); bake(g, .22, 24, shade=lin(126, 142, 160), ground=False, only=casters); return m.join(g)


def mailbox(seed=241):
    """The letter box: a little house on a leaning post, roof of six shingles, a round-topped door with an envelope on it, grass and two stones at the foot."""
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh(); pole(m, rng, [(-.016, -.03, 0), (-.010, .30, 0), (.004, .56, 0), (.006, .66, 0)], [.062, .052, .048, .047], 9, '3', (1.05, 1.0, .94), low=.25); lashing(m, rng, (.004, .555, 0), (0, 1, 0), .049, 3, .013)
    for s in (-1, 1): plate(m, np.array([[.030, -.130], [.050, -.130], [.150, 0], [.030, 0]]) * [s, 1], .040, .009, wood(rng, (1, .96, .90)), boards(rng, 4, 0), None, (.004, .640, 0))
    plank(m, rng, (.40, .034, .50), (.004, .636, 0), None, 3, .010, (1.04, 1, .95)); y = .668; w, h, d = .320, .215, .410; gable = np.array([[-w / 2, 0], [w / 2, 0], [w / 2, h], [0, h + .150], [-w / 2, h]])
    for i in range(2):
        for s in (-1, 1): painted(m, rng, (.030, h / 2 - .003, d - .03), (.004 + s * (w / 2 - .015), y + i * h / 2, 0), (255, 238, 214), None, 0, .008)
    for z in (-1, 1): plate(m, gable * .985, .030, .009, dyed(rng, (255, 240, 218), 0, .02), boards(rng, 0, 0, 1.9, .34), None, (.004, y, z * (d / 2 - .016)))
    door = np.concatenate(([[-.108, 0], [.108, 0]], arc(0, .128, .108, 0, 180, 11))); f = -d / 2 - .010; plate(m, door * [1.16, 1.10] - [0, .006], .018, .007, wood(rng, (1.02, .98, .92)), boards(rng, 4, 1, 1.9, .28), None, (.004, y + .010, f + .006), back=False); plate(m, door, .024, .009, dyed(rng, (124, 170, 206), 0, .0), boards(rng, 0, 1, 1.9, .26), None, (.004, y + .012, f), back=False)
    q = Mesh(); plate(q, np.array([[-.062, -.042], [.062, -.042], [.062, .042], [-.062, .042]]), .012, .005, paintwork(CLAY, (255, 250, 236), 1.08), swatch('clay', rng), back=False); plate(q, np.array([[-.062, .042], [0, -.012], [.062, .042]]), .010, .003, paintwork(CLAY, (240, 226, 200), 1.08), swatch('clay', rng), None, (0, 0, -.006), back=False); t = np.linspace(0, 2 * np.pi, 15)[:-1]; plate(q, np.stack((np.sin(t) ** 3 * .017, (13 * np.cos(t) - 5 * np.cos(2 * t) - 2 * np.cos(3 * t) - np.cos(4 * t)) / 17 * .017), 1), .010, .003, paintwork(CLAY, (226, 96, 96), 1.15), swatch('clay', rng), None, (0, -.004, -.012), back=False); m.join(q, turn((0, 0, 1), -4), (.004, y + .118, f - .014))
    ball(m, (.004, y + .206, f - .020), (.016, .016, .012), np.minimum(2, tone(CLAY, *GILT) * 1.1), 'clay', 3, 8); reds = ((222, 122, 96), (210, 106, 84), (230, 138, 108), (204, 100, 82))
    for s in (-1, 1):
        a = np.array([.004, y + h + .172, 0]); down = unit(np.array([s * w / 2, -.150, 0])); deck = np.stack(((0, 0, 1.), -down, np.cross((0, 0, 1.), -down)), 1); q = box((.52, .275, .018)); q[:, 1] -= .275; solid(m, shell(q, .006), wood(rng, (.95, .92, .9)), boards(rng, 5, 0, 1.9, .3), deck, a - [0, .012, 0]); tiles(m, rng, .52, 3, 4, a, (0, 0, 1), down, reds, (0, .082), .024, .008)
    pole(m, rng, [(.004, y + h + .182, -.285), (.004, y + h + .186, 0), (.004, y + h + .182, .285)], [.026, .026, .026], 7, '3', (1.08, 1.04, .98))
    for i, (x, z, r) in enumerate(((.085, -.045, .070), (-.080, -.060, .052), (.02, .090, .060))): stone(m, rng, (x, 0, z), (r, r * .72, r * .9), 70 * i)
    for i in range(5): a = 1.2 * i; o = np.array([np.cos(a), 0, np.sin(a)]); card(g, cell('blooms', 1, 3), (.17 * aspect('blooms', 1, 3), .17), o * .085 - UP * .01, unit(o + [0, .1, -.3]), UP + o * .5, lin(244, 255, 222) * 1.15, (.05, .8), .3, 2, normal=unit(UP + o * .4), foot=lin(150, 178, 140) * .75)
    bloom(g, rng, (.120, .135, -.105), (.3, .5, -1), .085, (1, 0)); bloom(g, rng, (-.105, .110, -.120), (-.2, .5, -1), .070, (0, 2))
    casters = m.packed()[0]; bake(m, .26, 40, foot=.08); bake(g, .16, 24, shade=lin(126, 142, 160), ground=False, only=casters); return m.join(g)


def mailflag(seed=246):
    """The red flag of the letter box; it turns about its foot (the origin) and points up while there is post."""
    rng = np.random.default_rng(seed); m = Mesh(); ball(m, (.004, 0, 0), (.012, .017, .017), np.minimum(2, tone(CLAY, *GILT) * 1.1), 'clay', 3, 8); painted(m, rng, (.012, .165, .020), (.010, -.004, 0), (244, 232, 206), None, 1, .003); plate(m, np.array([[0, .092], [.098, .104], [.086, .130], [.100, .160], [0, .164]]), .014, .005, paintwork(CLAY, (226, 92, 82), 1.2), swatch('clay', rng), turn((0, 1, 0), -90), (.010, 0, 0)); return bake(m, .06, 20, ground=False)


def hearth(seed=251):
    """The camp fire's bed: ten stones with sooty inner faces, ash and embers, five charred logs leaning together. The flames are an effect of the game."""
    from stones import brush, paint
    rng = np.random.default_rng(seed); m = Mesh(); n = 10; turn_ = rng.uniform(0, 6)
    for i in range(n):
        a = turn_ + (i + rng.uniform(-.10, .10)) * 2 * np.pi / n; o = np.array([np.cos(a), 0, np.sin(a)]); s = np.array([rng.uniform(.120, .150), rng.uniform(.100, .135), rng.uniform(.088, .108)]); v = unit(rng.normal(size=(18, 3))) * s; v[:, 1] = np.maximum(v[:, 1], -s[1] * .45); q = Mesh(); solid(q, shell(v, .034, 24.), paint(rng, s[1], tint=(1.04, .99, .93)), brush(rng, metres=.8, round=True)); q.p, q.n, q.uv, q.c, q.w, q.layer = [[x] for x in q.packed()]; q.n = [unit(q.n[0] * .30 + .70 * unit(q.p[0] / s ** 2))]
        R = np.stack((np.array([-o[2], 0, o[0]]), UP, -o), 1); R = R if np.linalg.det(R) > 0 else R @ np.diag([-1., 1, 1]); k = m.size; m.join(q, R, o * .355 + UP * .035); P = m.p[-1]; soot = np.clip((.345 - np.linalg.norm(P[..., [0, 2]], axis=-1)) / .09, 0, 1) * np.clip(1.25 - P[..., 1] / .16, .25, 1); m.c[-1] = m.c[-1] * (1 - .62 * soot)[..., None] + np.array([.16, .05, .01]) * soot[..., None] * .5
    t = np.linspace(0, 2 * np.pi, 15); rings_ = (0, .10, .20, .30); P = np.stack([np.stack((np.cos(t) * r, np.full(15, .060 - .05 * (r / .30) ** 2) + .010 * np.sin(5 * t + r * 30), np.sin(t) * r), 1) for r in rings_]); C = np.stack([np.where(((np.arange(15) % 14 * 7 + k * 3) % 5 < 2)[:, None], lin(255, 150, 58) * 1.9, lin(118, 92, 88)) for k in range(4)]) * np.array([1.0, 1., .8, .6])[:, None, None]; C[:, -1] = C[:, 0]; u0, v0, u1, v1 = cell('soil' if False else 'clay', inset=10)
    skin(m, P, np.broadcast_to(UP, P.shape), np.stack((u0 + (u1 - u0) * (.5 + P[..., 0] * 1.4), v0 + (v1 - v0) * (.5 + P[..., 2] * 1.4)), -1), np.minimum(2, C), close=(None, None))
    for i in range(5):
        a = i * 2 * np.pi / 5 + .5; o = np.array([np.cos(a), 0, np.sin(a)]); foot, tip = o * .275 + UP * .055, -o * .035 + UP * .285 + np.array([-o[2], 0, o[0]]) * .03; f = np.linspace(0, 1, 5)[:, None]; q = Mesh(); pole(q, rng, foot + (tip - foot) * f, [.045, .046, .043, .040, .034], 7, 'bark', (1.05, .96, .90)); burnt = lambda P: np.clip((P[..., 1] - .10) / .12, 0, 1)
        for P, c in zip(q.p, q.c): b = burnt(P)[..., None]; m.p.append(P); m.c.append(c * (1 - .80 * b) + np.array([.14, .035, .01]) * b * (np.sin(P[..., :1] * 90 + P[..., 1:2] * 70) > .2) * 1.6)
        m.n += q.n; m.uv += q.uv; m.w += q.w; m.layer += q.layer
    return bake(m, .22, 40, foot=.06)


def woodpile(seed=256):
    """Split firewood stacked beside the fire, three below, two above, and a small axe-cut block. Their ends look at the walker."""
    rng = np.random.default_rng(seed); m = Mesh()
    for x, y, r, k in ((-.150, .078, .080, .60), (.012, .074, .076, .64), (.165, .078, .079, .58), (-.068, .212, .074, .60), (.092, .210, .076, .62)): z = rng.uniform(-.02, .02); pole(m, rng, [(x, y, z - k / 2), (x + rng.uniform(-.008, .008), y, z), (x + rng.uniform(-.008, .008), y, z + k / 2)], [r, r * .97, r], 9, 'bark', (1.06, .98, .92), wob=.06)
    moss_pad(m, rng, np.array([.10, .285, .10]), (.1, 1, 0), .040, .95); return bake(m, .20, 36, foot=.06)


def plotsign(seed=261):
    """The board on the plot for sale: two posts, three planks in a frame under a small roof of split wood, rope at the corners. The words are the game's (centre .76 m up)."""
    rng = np.random.default_rng(seed); m, g = Mesh(), Mesh()
    for s in (-1, 1): pole(m, rng, [(s * .300, -.03, .020), (s * .303, .45, .020), (s * .300, 1.045, .020)], [.045, .039, .035], 8, '3', (1.05, 1.0, .94), low=.25); lashing(m, rng, (s * .301, .590, .020), (0, 1, 0), .037, 2, .011)
    for i in range(3): painted(m, rng, (.60, .116, .026), (0, .585 + i * .118, -.022), (255, 238, 212), None, 0, .008)
    for y in (.560, .932): plank(m, rng, (.70, .044, .052), (0, y, -.026), None, 3, .011)
    for s in (-1, 1): plank(m, rng, (.046, .345, .048), (s * .322, .598, -.026), None, 3, .010); pegs(m, [((s * .322, y, -.054), (0, 0, -1)) for y in (.582, .954)], .013)
    for s in (-1, 1):
        down = unit(np.array([0, -.42, s * 1.])); deck = np.stack(((1., 0, 0), -down, np.cross((1., 0, 0), -down)), 1)
        for i in range(5): x = -.352 + .176 * i; q = box((.170, .205 + rng.uniform(-.012, .012), .022), rng=rng, rough=.004); q[:, 1] -= .20; solid(m, shell(q, .007), dyed(rng, ((222, 122, 96), (210, 108, 86))[i % 2], 2), boards(rng, 2, 1, 1.9, .2), deck, (x, 1.090, .010 - s * .004))
    pole(m, rng, [(-.46, 1.100, .010), (0, 1.104, .010), (.46, 1.100, .010)], [.024, .025, .024], 7, '3', (1.08, 1.04, .98))
    for x, s in ((-.33, .20), (.30, .24), (.35, .17)): o = np.array([np.sign(x), 0, -.6]); card(g, cell('blooms', 1, 3), (s * aspect('blooms', 1, 3), s), np.array([x, -.01, -.03]), unit(o), UP + unit(o) * .3, lin(244, 255, 222) * 1.15, (.05, .8), .3, 2, normal=unit(UP + o * .3), foot=lin(150, 178, 140) * .75)
    bloom(g, rng, (.350, .175, -.075), (.2, .5, -1), .085, (3, 0)); casters = m.packed()[0]; bake(m, .26, 40, foot=.08); bake(g, .16, 24, shade=lin(126, 142, 160), ground=False, only=casters); return m.join(g)


def bowl(seed=271):
    """The pets' bowl: thick glazed clay, a blue band with a paw, a heap of food, a bone beside it."""
    rng = np.random.default_rng(seed); m = Mesh(); t = np.linspace(0, 2 * np.pi, 21); prof = ((.150, 0, -.6), (.182, .018, -.1), (.196, .060, .1), (.190, .092, .4), (.176, .104, 1.), (.158, .096, .8), (.140, .062, .6)); rgb = (CREAM, SKY, SKY, CREAM, (255, 250, 236), (250, 240, 220), (226, 206, 180)); u0, v0, u1, v1 = cell('clay', inset=12)
    P = np.stack([np.stack((np.cos(t) * r, np.full(21, y), np.sin(t) * r), 1) for r, y, _ in prof]); N = unit(np.stack([np.stack((np.cos(t) * (1 if i < 5 else -.6), np.full(21, k), np.sin(t) * (1 if i < 5 else -.6)), 1) for i, (_, _, k) in enumerate(prof)])); C = np.stack([np.broadcast_to(np.minimum(2, tone(CLAY, *c)), (21, 3)) for c in rgb]) * np.array([.7, .95, 1.05, 1.05, 1.25, 1., .75])[:, None, None]
    skin(m, P, N, np.stack((np.broadcast_to(u0 + (u1 - u0) * np.abs(t / np.pi - 1), P.shape[:2]), np.broadcast_to(v0 + (v1 - v0) * np.linspace(.05, .95, 7)[:, None], P.shape[:2])), -1), np.minimum(2, C), close=(None, None)); disc(m, np.array([0, .064, 0]), UP, .144, np.minimum(2, tone(CLAY, 150, 98, 66)), 14, 'clay')
    for i in range(20): a = i * 2.4; r = .122 * np.sqrt(i / 20); ball(m, (np.cos(a) * r, .080 + .034 * (1 - (r / .13) ** 2), np.sin(a) * r), (.027, .020, .025), np.minimum(2, tone(CLAY, *((206, 142, 84), (190, 120, 72), (222, 164, 100))[i % 3])), rings=2, sides=6)
    f = lambda x, y: np.array([x, .052 + y, -np.sqrt(.200 ** 2 - x * x)])
    for x, y, a, b in ((0, -.008, .022, .018), (-.026, .014, .009, .011), (-.009, .024, .009, .012), (.009, .024, .009, .012), (.026, .014, .009, .011)): p = f(x, y); ball(m, p, (a, b, .006), np.minimum(2, tone(CLAY, 255, 250, 238)), rings=2, sides=7, dark=.9)
    c = np.minimum(2, tone(CLAY, 252, 242, 220)); a, b = np.array([.215, .022, -.075]), np.array([.305, .022, -.150]); d = unit(b - a); s = np.array([-d[2], 0, d[0]]); q = tube(np.stack((a, b)), .013, 7); skin(m, q[0], q[1], np.broadcast_to([(u0 + u1) / 2, (v0 + v1) / 2], q[0].shape[:2] + (2,)), c)
    for e in (a, b):
        for k in (-1, 1): ball(m, e + s * .015 * k, .018, c, rings=3, sides=7)
    return bake(m, .12, 32, foot=.04)


def rail(seed, span=1.0):
    """One length of the rustic fence: a stout post at the left end, two split rails that run into the next post."""
    rng = np.random.default_rng(seed); m = Mesh(); high = .50; tilt = rng.uniform(-.012, .012); pole(m, rng, [(-span / 2, -.03, 0), (-span / 2 + tilt * .5, .25, 0), (-span / 2 + tilt, high, 0)], [.076, .068, .064], 9, 'bark', (1.10, 1.0, .92), low=.2)
    for y, r in ((.180, .034), (.365, .036)): a, b = y + rng.uniform(-.010, .010), y + rng.uniform(-.010, .010); pole(m, rng, [(-span / 2 - .02, a, -.012), (0, (a + b) / 2 - .008, -.016), (span / 2 + .02, b, -.012)], [r, r * 1.04, r], 7, '2', (1.06, 1.01, .94), ends=False); lashing(m, rng, (-span / 2, y + .002, 0), (0, 1, 0), .069, 2, .013)
    if seed % 2: moss_pad(m, rng, np.array([-span / 2 + .02, high - .004, -.03]), (.2, 1, -.4), .032, .95)
    return bake(m, .22, 36, foot=.07)


PIECES = dict(tent_0=tent, **{f'chest_{k}_base': (lambda k=k: chest_base(k)) for k in (0, 1)}, **{f'chest_{k}_lid': (lambda k=k: chest_lid(k)) for k in (0, 1)}, shipbox_0=shipbox, seedstand_0=seedstand, mailbox_0=mailbox, mailbox_flag=mailflag, hearth_0=hearth, woodpile_0=woodpile, plotsign_0=plotsign, bowl_0=bowl, rail_0=lambda: rail(280), rail_1=lambda: rail(281), rail_2=lambda: rail(282))
if __name__ == '__main__':
    import os
    folder = Path(os.environ['KIT_OUT']) if 'KIT_OUT' in os.environ else None
    for name in sys.argv[1:] or PIECES: write(name, PIECES[name](), *([folder] if folder else []))
