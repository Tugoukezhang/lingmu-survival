"""2026-12-23 (Claude, owner: "贴图质量和各个模型的精细度……逐个的去刻画"): the prop kit. Modelling in numpy: every piece is a list of
faces with painted corners, written as a small binary mesh that Scripts/World/KitMesh.cs reads.

Rules of the look (docs/35): chunky shapes, every hard edge is a real bevel and the bevel is painted lighter, so the worn edge
stays crisp at any distance; dark cool feet, warm light tops; occlusion is baked into the corners by ray casting; the fine
brushwork comes from one shared sheet (tools/kit/atlas.py). Units are metres, y up, z forward, foot at y = 0.

A corner carries: position, normal, uv into the sheet, colour (linear multiplier: tint x occlusion) and sway (0 = rigid, 1 = a free tip).
Two layers a mesh: 0 solid, 1 cut-out cards (leaves, flowers, blades), drawn from both sides.
"""
from pathlib import Path
import struct

import numpy as np

HOME = Path(__file__).resolve().parents[2]
OUT = HOME / 'unity/Assets/Resources/Kit'


def unit(v): return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)


def lin(*rgb):
    """0..255 screen colour to a linear multiplier."""
    c = np.array(rgb, float) / 255; return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)


def tone(cell_mean, *rgb):
    """The multiplier that turns a painted swatch of this mean colour into the wanted one."""
    return lin(*rgb) / lin(*cell_mean)


def turn(axis, deg):
    x, y, z = unit(np.array(axis, float)); a = np.radians(deg); c, s = np.cos(a), np.sin(a); k = 1 - c
    return np.array([[c + x * x * k, x * y * k - z * s, x * z * k + y * s], [y * x * k + z * s, c + y * y * k, y * z * k - x * s], [z * x * k - y * s, z * y * k + x * s, c + z * z * k]])


def euler(x=0, y=0, z=0): return turn((0, 1, 0), y) @ turn((1, 0, 0), x) @ turn((0, 0, 1), z)


class Mesh:
    """Triangles with their own corners; welding happens when the file is written."""
    def __init__(self): self.p, self.n, self.uv, self.c, self.w, self.layer = [], [], [], [], [], []

    def add(self, p, n, uv, c, w=0, layer=0):
        """Triangles (k, 3, 3) with normals, uvs, colours of the same corners; scalars and single rows are spread."""
        p = np.asarray(p, float).reshape(-1, 3, 3); k = len(p)
        self.p.append(p); self.n.append(np.broadcast_to(n, (k, 3, 3)).astype(float)); self.uv.append(np.broadcast_to(uv, (k, 3, 2)).astype(float))
        self.c.append(np.broadcast_to(c, (k, 3, 3)).astype(float)); self.w.append(np.broadcast_to(w, (k, 3)).astype(float)); self.layer.append(np.full(k, layer))
        return self

    def join(self, other, rot=None, at=(0, 0, 0), scale=1., tint=None):
        """Another mesh, turned, scaled and set down here."""
        rot = np.eye(3) if rot is None else rot; scale = np.broadcast_to(np.asarray(scale, float), 3)
        for p, n, uv, c, w, l in zip(other.p, other.n, other.uv, other.c, other.w, other.layer):
            self.p.append((p * scale) @ rot.T + np.asarray(at, float)); self.n.append(unit((n / scale) @ rot.T))
            self.uv.append(uv); self.c.append(c * (1 if tint is None else tint)); self.w.append(w); self.layer.append(l)
        return self

    def packed(self):
        return [np.concatenate(x) if x else np.zeros((0, 3) + s) for x, s in ((self.p, (3,)), (self.n, (3,)), (self.uv, (2,)), (self.c, (3,)), (self.w, ()))] + [np.concatenate(self.layer) if self.layer else np.zeros(0, int)]

    @property
    def size(self): return sum(len(p) for p in self.p)


# ---- shapes ------------------------------------------------------------------------------------------------------------------------
def shell(hull_points, bevel=.02, flat=11., wear=None):
    """Convex block from points: flat faces, a bevel strip on every edge and a small face on every corner. wear: a random generator, then
    every edge is worn to its own width. Returns
    [(polygon, kind)], kind 'face', 'edge' or 'corner', all wound outwards. Triangles that lean apart by less than `flat`
    degrees make one face, so a slightly crooked block does not get worn edges across its planes."""
    from scipy.spatial import ConvexHull
    pts = np.asarray(hull_points, float); h = ConvexHull(pts); eqs, near = h.equations[:, :3], np.cos(np.radians(flat)); T = pts[h.simplices]; area = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1); group = np.full(len(area), -1); faces = []
    for first in np.argsort(-area):
        if group[first] >= 0: continue
        group[first] = first; todo = [first]
        while todo:
            for g in h.neighbors[todo.pop()]:
                if group[g] < 0 and eqs[g] @ eqs[first] > near: group[g] = first; todo.append(g)
    simp = np.where((np.einsum('ij,ij->i', np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), eqs) < 0)[:, None], h.simplices[:, ::-1], h.simplices)
    for first in np.unique(group):                                  # the outline of a face: edges that no second triangle of it shares
        mine = group == first; own = {(int(s[i]), int(s[(i + 1) % 3])) for s in simp[mine] for i in range(3)}; after = {a: b for a, b in own if (b, a) not in own}; ids = [min(after)]
        while after[ids[-1]] != ids[0]: ids.append(after[ids[-1]])
        faces.append((unit((eqs[mine] * area[mine, None]).sum(0)), ids))
    inner, width = {}, {}                                           # corner of a face, drawn in along its two edges
    def worn(v, w):
        k = (min(v, w), max(v, w))
        if k not in width: width[k] = bevel * (1 if wear is None else wear.choice([.45, .7, 1., 1.5]) * wear.uniform(.85, 1.15))
        return width[k]
    for f, (n, ids) in enumerate(faces):
        m = len(ids)
        for i, v in enumerate(ids):
            a, b = pts[ids[i - 1]] - pts[v], pts[ids[(i + 1) % m]] - pts[v]; la, lb = np.linalg.norm(a), np.linalg.norm(b); a, b = a / la, b / lb
            s = np.sqrt(max(1e-6, 1 - np.dot(a, b) ** 2)); inner[f, v] = pts[v] + a * min(worn(v, ids[(i + 1) % m]) / s, .38 * la) + b * min(worn(v, ids[i - 1]) / s, .38 * lb)
    out = [(np.array([inner[f, v] for v in ids]), 'face') for f, (n, ids) in enumerate(faces)]
    edge = {}
    for f, (n, ids) in enumerate(faces):
        for i, v in enumerate(ids): edge[v, ids[(i + 1) % len(ids)]] = f
    for (a, b), f in edge.items():
        g = edge.get((b, a))
        if g is not None and a < b: out.append((np.array([inner[f, b], inner[f, a], inner[g, a], inner[g, b]]), 'edge'))
    for v in {v for _, ids in faces for v in ids}:                  # around the corner, face by face
        f0 = next(f for f, (n, ids) in enumerate(faces) if v in ids); ring, f = [], f0
        while True:
            ring.append(inner[f, v]); ids = faces[f][1]; prev = ids[ids.index(v) - 1]; f = edge[v, prev]
            if f == f0 or len(ring) > 12: break
        if len(ring) > 2: out.append((np.array(ring), 'corner'))
    return out


def box(size, at=(0, 0, 0), taper=(1, 1), skew=0, rng=None, rough=0.):
    """Eight corners of a block standing on at; taper: how wide the top is; rough: uneven sawing."""
    x, y, z = np.asarray(size, float) / 2
    q = np.array([[sx * x * (taper[0] if t else 1), 2 * y * t, sz * z * (taper[1] if t else 1)] for t in (0, 1) for sx in (-1, 1) for sz in (-1, 1)])
    q[:, 0] += skew * q[:, 1]
    if rough and rng is not None: q += rng.uniform(-rough, rough, q.shape)
    return q + np.asarray(at, float)


def fan(poly): return np.array([[poly[0], poly[i], poly[i + 1]] for i in range(1, len(poly) - 1)])


def solid(mesh, parts, paint, uv, rot=None, at=(0, 0, 0)):
    """Put the polygons of shell() into a mesh. The corners of a face keep its normal and the bevels lean over between them.
    paint(points, normal, kind) -> colour per point; uv(points, normal, kind) -> uv per point."""
    rot = np.eye(3) if rot is None else rot; at = np.asarray(at, float); near = {}
    def key(q): return tuple(np.round(q, 6))
    flat = [(q, k, unit(np.cross(q[1] - q[0], q[2] - q[0]))) for q, k in parts]
    for q, k, n in flat:
        if k == 'face':
            for v in q: near.setdefault(key(v), []).append(n)
    for q, k, n in flat:
        nn = np.array([n if k == 'face' or key(v) not in near else unit(np.mean(near[key(v)], axis=0)) for v in q])
        c = np.broadcast_to(paint(q, n, k), (len(q), 3)); t = uv(q, n, k); i = [(0, a, a + 1) for a in range(1, len(q) - 1)]
        w = q @ rot.T + at; mesh.add(w[i], (nn @ rot.T)[i], t[i], c[i])
    return mesh


def tube(path, radius, sides=6, twist=0., cap=(True, True), up=None):
    """Rings along a path: positions (n, sides + 1, 3), normals, and the length run so far. The frame is carried along, so it never flips."""
    path = np.asarray(path, float); n = len(path); radius = np.broadcast_to(radius, n); t = unit(np.gradient(path, axis=0))
    u = np.array(up if up is not None else ([0, 1, 0] if abs(t[0][1]) < .9 else [1, 0, 0]), float); rows = []
    for i in range(n):
        u = unit(u - (u @ t[i]) * t[i]); v = np.cross(t[i], u); a = np.linspace(0, 2 * np.pi, sides + 1) + twist * i
        rows.append(np.outer(np.cos(a), u) + np.outer(np.sin(a), v))
    nrm = np.array(rows); run = np.r_[0, np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]
    return path[:, None] + nrm * radius[:, None, None], nrm, run


def skin(mesh, pos, nrm, uv, c, w=0., close=(0, 0), layer=0):
    """Triangles between the rings of tube(). uv, c, w are given per ring point; close: how far the round ends stand out."""
    n, m = pos.shape[:2]; c = np.broadcast_to(c, (n, m, 3)); w = np.broadcast_to(w, (n, m))
    a = np.array([[(i, j), (i, j + 1), (i + 1, j)] for i in range(n - 1) for j in range(m - 1)] + [[(i, j + 1), (i + 1, j + 1), (i + 1, j)] for i in range(n - 1) for j in range(m - 1)])
    I, J = a[..., 0], a[..., 1]
    P = pos[I, J]; flip = np.einsum('ij,ij->i', np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), nrm[I, J].mean(1)) < 0
    I, J = np.where(flip[:, None], I[:, ::-1], I), np.where(flip[:, None], J[:, ::-1], J)
    mesh.add(pos[I, J], nrm[I, J], uv[I, J], c[I, J], w[I, J], layer)
    for end, out in ((0, close[0]), (n - 1, close[1])):
        if out is None: continue
        ring = pos[end][:-1]; mid = ring.mean(0); way = unit(pos[end].mean(0) - pos[1 if end == 0 else n - 2].mean(0)); tip = mid + way * out; k = len(ring)
        for j in range(k):
            q = np.array([tip, ring[j], ring[(j + 1) % k]]); nn = np.array([way, *unit(nrm[end][[j, (j + 1) % k]] + way * .6)])
            t = np.array([uv[end][:-1].mean(0), uv[end][j], uv[end][j + 1]]); cc = np.array([c[end][:-1].mean(0), c[end][j], c[end][(j + 1) % k]]); ww = np.full(3, w[end][0])
            if np.cross(q[1] - q[0], q[2] - q[0]) @ way < 0: q, nn, t, cc = q[[0, 2, 1]], nn[[0, 2, 1]], t[[0, 2, 1]], cc[[0, 2, 1]]
            mesh.add(q, nn, t, cc, ww, layer)
    return mesh


def card(mesh, cell, size, at, out, up, colour=(1, 1, 1), sway=(0., 1.), bend=0., rows=1, normal=None, pivot=(.5, 0), flip=False, foot=None):
    """A painted cut-out: cell = (u0, v0, u1, v1) of the sheet, `out` = where it faces, `up` = where it grows. bend: how far the tip falls
    towards `out`, as a share of its height. normal: the direction that lights it (defaults to a mix of out and up)."""
    out, up = unit(np.asarray(out, float)), unit(np.asarray(up, float)); right = unit(np.cross(up, out)); up = np.cross(out, right); wdt, hgt = size
    n = unit(out * .55 + up * .55) if normal is None else unit(np.asarray(normal, float)); u0, v0, u1, v1 = cell
    if flip: u0, u1 = u1, u0
    s = np.linspace(0, 1, rows + 1); P = np.array([[np.asarray(at, float) + right * ((x - pivot[0]) * wdt) + up * ((y - pivot[1]) * hgt * (1 - .35 * bend * y)) + out * (bend * hgt * y * y) for x in (0, 1)] for y in s])
    T = np.array([[(u0 + (u1 - u0) * x, v0 + (v1 - v0) * y) for x in (0, 1)] for y in s]); foot = colour if foot is None else foot
    C = np.array([[np.asarray(foot, float) * (1 - y) + np.asarray(colour, float) * y] * 2 for y in s]); W = np.array([[sway[0] + (sway[1] - sway[0]) * y] * 2 for y in s])
    for i in range(rows):
        k = [(i, 0), (i, 1), (i + 1, 1)], [(i, 0), (i + 1, 1), (i + 1, 0)]
        for tri in k:
            a, b = zip(*tri); q = P[list(a), list(b)]
            if np.cross(q[1] - q[0], q[2] - q[0]) @ out < 0: a, b = a[::-1], b[::-1]
            mesh.add(P[list(a), list(b)], n, T[list(a), list(b)], C[list(a), list(b)], W[list(a), list(b)], 1)
    return mesh


def ribbon(mesh, top, low, out, name_cell, u, c_top, c_low, sway=(0., .6), layer=1):
    """A long strip of the painted fringe between two rows of points; u runs along it and may go on past 1."""
    top, low, out = (np.asarray(x, float) for x in (top, low, out)); _, v0, _, v1 = name_cell; n = len(top); c_top, c_low = np.broadcast_to(c_top, (n, 3)), np.broadcast_to(c_low, (n, 3)); u = np.asarray(u, float)
    for i in range(n - 1):
        j = i + 1; k = np.floor(min(u[i], u[j])); Q = np.array([[low[i], low[j], top[j]], [low[i], top[j], top[i]]]); T = np.array([[(u[i] - k, v0), (u[j] - k, v0), (u[j] - k, v1)], [(u[i] - k, v0), (u[j] - k, v1), (u[i] - k, v1)]]); N = np.array([[out[i], out[j], out[j]], [out[i], out[j], out[i]]]); C = np.array([[c_low[i], c_low[j], c_top[j]], [c_low[i], c_top[j], c_top[i]]]); W = np.array([[sway[1], sway[1], sway[0]], [sway[1], sway[0], sway[0]]])
        for q, t, m, c, w in zip(Q, T, N, C, W):
            if np.cross(q[1] - q[0], q[2] - q[0]) @ m.sum(0) < 0: q, t, m, c, w = q[::-1], t[::-1], m[::-1], c[::-1], w[::-1]
            mesh.add(q, m, t, c, w, layer)
    return mesh


# ---- light in the corners ------------------------------------------------------------------------------------------------------------
def rays(n=48, seed=3):
    """Directions over a hemisphere around +z, weighted by the cosine."""
    i = np.arange(n) + .5; r = np.sqrt(i / n); a = np.pi * (1 + 5 ** .5) * i + seed; return np.stack((r * np.cos(a), r * np.sin(a), np.sqrt(1 - i / n)), 1)


def voxels(tris, cell):
    """Which cells of a grid the triangles pass through: (grid, its corner)."""
    lo, hi = tris.min((0, 1)) - 2 * cell, tris.max((0, 1)) + 2 * cell; dim = np.ceil((hi - lo) / cell).astype(int) + 1; grid = np.zeros(dim, bool)
    long = np.linalg.norm(tris - np.roll(tris, 1, 1), axis=2).max(1); k = np.clip(np.ceil(long / cell * 1.25), 1, 400).astype(int)
    for m in np.unique(k):
        i, j = np.meshgrid(np.arange(m + 1), np.arange(m + 1), indexing='ij'); ok = i + j <= m; u, v = i[ok] / m, j[ok] / m; T = tris[k == m]
        for s in range(0, len(T), max(1, 400000 // len(u))):
            q = T[s:s + max(1, 400000 // len(u))]; x = q[:, None, 0] * (1 - u - v)[None, :, None] + q[:, None, 1] * u[None, :, None] + q[:, None, 2] * v[None, :, None]
            c = ((x.reshape(-1, 3) - lo) / cell).astype(int); grid[c[:, 0], c[:, 1], c[:, 2]] = True
    return grid, lo


def occlusion(p, n, tris, reach=.45, count=40, ground=True, soft=1., fine=130):
    """Share of the sky each point sees within `reach` metres; the ground plane y = 0 counts too. tris: what stands in the way. They are
    put into a grid of small cells and the rays walk through it, which takes a second where triangle by triangle takes minutes."""
    d0 = rays(count); a = np.where(np.abs(n[:, 1:2]) < .9, [[0, 1, 0]], [[1, 0, 0]]); u = unit(np.cross(a, n)); v = np.cross(n, u)
    D = (d0[None, :, 0:1] * u[:, None] + d0[None, :, 1:2] * v[:, None] + d0[None, :, 2:3] * n[:, None]).astype(np.float32); best = np.full((len(p), count), np.inf)
    if len(tris):
        cell = max(np.ptp(tris.reshape(-1, 3), axis=0).max() / fine, reach / 48); grid, lo = voxels(np.asarray(tris, float), cell); dim = np.array(grid.shape); t = ((np.arange(int(reach / cell)) + .5) * cell).astype(np.float32); O = (p + n * 1.7 * cell).astype(np.float32); step = max(1, int(1.6e6 // (count * len(t))))
        for s in range(0, len(p), step):
            q = ((O[s:s + step, None, None] + D[s:s + step, :, None] * t[:, None] - lo.astype(np.float32)) / cell).astype(np.int32); inside = ((q >= 0) & (q < dim)).all(-1); q = np.where(inside[..., None], q, 0)
            hit = grid[q[..., 0], q[..., 1], q[..., 2]] & inside; best[s:s + step] = np.where(hit.any(-1), t[hit.argmax(-1)], np.inf)
    if ground:
        down = np.where(D[..., 1] < -1e-3, p[:, None, 1] / np.maximum(-D[..., 1], 1e-3), np.inf); best = np.minimum(best, np.maximum(down, 0) * 1.3)
    return 1 - np.clip(1 - best / reach, 0, 1).mean(1) * soft


def bake(mesh, reach=.45, count=40, shade=lin(118, 122, 158), low=.30, foot=.0, foot_tint=lin(150, 150, 176), ground=True, only=None):
    """Multiply occlusion into the corner colours: shade = the colour the full shadow tends to. foot: metres of extra darkness above the ground."""
    p, n, uv, c, w, layer = mesh.packed(); pts, back = np.unique(np.round(np.concatenate((p.reshape(-1, 3), n.reshape(-1, 3)), 1), 4), axis=0, return_inverse=True); back = back.reshape(-1)
    casters = p[layer == 0] if only is None else only
    a = occlusion(pts[:, :3], unit(pts[:, 3:]), casters, reach, count, ground)[back].reshape(-1, 3); k = np.clip((a - low) / (1 - low), 0, 1)[..., None]
    c = c * (shade + (1 - shade) * k)
    if foot > 0:
        f = np.clip(1 - p[..., 1:2] / foot, 0, 1) ** 1.5; c = c * (1 + (foot_tint - 1) * f)
    mesh.p, mesh.n, mesh.uv, mesh.c, mesh.w, mesh.layer = [p], [n], [uv], [c], [w], [layer]; return mesh


# ---- file ------------------------------------------------------------------------------------------------------------------------------
def write(name, mesh, folder=OUT):
    """KIT1 | vertices | indices solid, cut-out | centre, half size | per vertex: 3 x int16 position, 3 x int8 normal + sway, 2 x uint16 uv (0..4), 4 x uint8 colour (square root of the multiplier / 2) | uint16 indices"""
    p, n, uv, c, w, layer = mesh.packed(); lo, hi = p.reshape(-1, 3).min(0), p.reshape(-1, 3).max(0); mid, half = (lo + hi) / 2, np.maximum((hi - lo) / 2, 1e-4)
    row = np.concatenate((np.round((p - mid) / half * 32767), np.round(unit(n) * 127), np.round(np.clip(w, 0, 1) * 127)[..., None], np.round(np.clip(uv / 4, 0, 1) * 65535),
                          np.round(np.sqrt(np.clip(c / 2, 0, 1)) * 255)), axis=2).reshape(-1, 12).astype(np.int64)
    v, idx = np.unique(row, axis=0, return_inverse=True); idx = idx.reshape(-1, 3); idx = idx[(idx[:, 0] != idx[:, 1]) & (idx[:, 1] != idx[:, 2]) & (idx[:, 0] != idx[:, 2])] if False else idx
    if len(v) > 65535: raise SystemExit(f'{name}: {len(v)} vertices')
    a, b = idx[layer == 0].reshape(-1), idx[layer == 1].reshape(-1)
    data = b'KIT1' + struct.pack('<3i6f', len(v), len(a), len(b), *mid, *half)
    rec = np.zeros(len(v), dtype=[('p', '<i2', 3), ('n', 'i1', 4), ('t', '<u2', 2), ('c', 'u1', 4)]); rec['p'], rec['n'], rec['t'], rec['c'][:, :3], rec['c'][:, 3] = v[:, :3], v[:, 3:7], v[:, 7:9], v[:, 9:12], 255
    folder.mkdir(parents=True, exist_ok=True); path = folder / (name + '.bytes'); path.write_bytes(data + rec.tobytes() + a.astype('<u2').tobytes() + b.astype('<u2').tobytes())
    print(f'{name}: {len(a) // 3} + {len(b) // 3} triangles, {len(v)} vertices, {np.round(hi - lo, 2)} m, {path.stat().st_size // 1024} KB'); return path
