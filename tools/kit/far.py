"""python -B tools/kit/far.py [piece ...]: light twins (<piece>_far.bytes) of the heavy pieces, shown from a dozen metres on (Scripts/World/KitDetail.cs).
Blender collapses the solid part (tools/kit/far_blender.py) at several strengths; the strongest that stays within 1.5 cm of the old surface wins. Normals come from
the old corners close by, cards lose their fold. The crowns of the trees are made by trees.py --far. After a change to a listed piece run this again for it.
Needs Blender: the variable BLENDER, or the portable one on D:."""
import glob
import os
import shutil
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

import numpy as np
from scipy.spatial import cKDTree

HOME = Path(__file__).resolve().parents[2]; KIT = OUT = str(HOME / 'unity/Assets/Resources/Kit').replace('\\', '/') + '/'; WORK = ''
BLENDER = os.environ.get('BLENDER', 'D:/ClaudeTools/blender/blender-4.2.23-windows-x64/blender.exe')
PIECES = """shop_0 workshop_0 cottage_0 lab_0 bridge_0 bridge_1 lighthouse_0 ship_boat ship_bag pier_0
tent_0 stall_0 gate_0 fountain_0 seedstand_0 thorn_0 thorn_1 board_0 bank_0 shipbox_0 islet_0 islet_1 islet_2 islet_3 mailbox_0
chest_0_base chest_1_base chest_0_lid chest_1_lid caps_0 caps_1 caps_2 crop_pumpkin_3 plotsign_0 post_lamp
lamp_0 tub_0 tub_1 bench_0 hearth_0 soil_0 soil_1 soil_2 soil_heap_0 soil_heap_1 soil_heap_2""".split()
RATIOS = [.60, .45, .33, .24, .17, .12, .08]
unit = lambda v: v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)

def read(name, folder=KIT):
    d = open(folder + name + '.bytes', 'rb').read(); n, a, b = struct.unpack('<3i', d[4:16]); mid, half = np.frombuffer(d, '<f4', 3, 16), np.frombuffer(d, '<f4', 3, 28)
    rec = np.frombuffer(d, np.dtype([('p', '<i2', 3), ('n', 'i1', 4), ('t', '<u2', 2), ('c', 'u1', 4)]), n, 40); idx = np.frombuffer(d, '<u2', a + b, 40 + 18 * n).astype(np.int64)
    return dict(p=mid + rec['p'] / 32767. * half, n=rec['n'][:, :3] / 127., w=rec['n'][:, 3] / 127., uv=rec['t'] * 4. / 65535, c=rec['c'].astype(float), solid=idx[:a].reshape(-1, 3), cards=idx[a:].reshape(-1, 3))

def write(name, tris, layer, folder=OUT):
    """tris: dict of (m,3,·) arrays p n w uv c; layer 0 = solid, 1 = cards."""
    p = tris['p']; lo, hi = p.reshape(-1, 3).min(0), p.reshape(-1, 3).max(0); mid, half = (lo + hi) / 2, np.maximum((hi - lo) / 2, 1e-4)
    row = np.concatenate((np.round((p - mid) / half * 32767), np.round(unit(tris['n']) * 127), np.round(np.clip(tris['w'], 0, 1) * 127)[..., None], np.round(np.clip(tris['uv'] / 4, 0, 1) * 65535), np.round(np.clip(tris['c'], 0, 255))), 2).reshape(-1, 13).astype(np.int64)
    v, idx = np.unique(row, axis=0, return_inverse=True); idx = idx.reshape(-1, 3); a, b = idx[layer == 0].reshape(-1), idx[layer == 1].reshape(-1)
    rec = np.zeros(len(v), dtype=[('p', '<i2', 3), ('n', 'i1', 4), ('t', '<u2', 2), ('c', 'u1', 4)]); rec['p'], rec['n'], rec['t'], rec['c'] = v[:, :3], v[:, 3:7], v[:, 7:9], v[:, 9:13]
    os.makedirs(folder, exist_ok=True); open(folder + name + '.bytes', 'wb').write(b'KIT1' + struct.pack('<3i6f', len(v), len(a), len(b), *mid, *half) + rec.tobytes() + a.astype('<u2').tobytes() + b.astype('<u2').tobytes()); return len(a) // 3, len(b) // 3, len(v)

def weld(p, eps=2e-4):
    k = np.round(p / eps).astype(np.int64); _, first, back = np.unique(k, axis=0, return_index=True, return_inverse=True); return p[first], back.reshape(-1)

def prep(names):
    os.makedirs(WORK, exist_ok=True)
    for name in names:
        k = read(name); f = k['solid']
        if not len(f): continue
        v, back = weld(k['p']); g = back[f]; ok = (g[:, 0] != g[:, 1]) & (g[:, 1] != g[:, 2]) & (g[:, 0] != g[:, 2]); g, f = g[ok], f[ok]
        # the same three corners twice (the two sides of a sheet): one of them would be dropped by Blender; keep them apart with corners of their own
        s = np.sort(g, 1); _, i, c = np.unique(s, axis=0, return_index=True, return_counts=True); twin = np.ones(len(g), bool); twin[i] = False
        extra = v[g[twin]].reshape(-1, 3); g[twin] = len(v) + np.arange(len(extra)).reshape(-1, 3); v = np.concatenate((v, extra))
        col = np.concatenate((k['c'][f][..., :3] / 255, k['w'][f][..., None]), -1); np.savez(WORK + name + '.in.npz', v=v, f=g, uv=k['uv'][f], col=col, alpha=k['c'][f][..., 3]); print(name, len(f), 'twins', twin.sum())

def fold(k):
    """cards with a fold across become flat: two triangles instead of four"""
    f = k['cards']; 
    if not len(f): return f
    parent = np.arange(len(k['p'])); 
    def root(i):
        while parent[i] != i: parent[i] = parent[parent[i]]; i = parent[i]
        return i
    for a, b, c in f:
        a, b, c = root(a), root(b), root(c); m = min(a, b, c); parent[a] = parent[b] = parent[c] = m
    own = np.array([root(i) for i in f[:, 0]]); out = []
    for r in np.unique(own):
        t = f[own == r]; ids = np.unique(t)
        if len(ids) != 6 or len(t) != 4: out.append(t); continue
        # the rows across: the two corners that meet four or more triangles form the fold
        count = np.array([(t == i).sum() for i in ids]); mid = ids[np.argsort(-count)[:2]]; ends = [i for i in ids if i not in mid]
        one = [i for i in ends if any((mid[0] in q or mid[1] in q) and i in q for q in t)]; a = ends[0]; mate = next((i for i in ends[1:] if any(a in q and i in q for q in t)), None)
        if mate is None: out.append(t); continue
        b = [i for i in ends if i not in (a, mate)]; q = min(([a, mate, b[0], b[1]], [a, mate, b[1], b[0]]), key=lambda o: np.linalg.norm(k['p'][o[0]] - k['p'][o[3]]) + np.linalg.norm(k['p'][o[1]] - k['p'][o[2]])); n = k['n'][q].sum(0); new = [[q[0], q[1], q[2]], [q[0], q[2], q[3]]]
        want = np.cross(*(lambda x: (x[1] - x[0], x[2] - x[0]))(k['p'][t[0]])); new = [x if np.cross(k['p'][x[1]] - k['p'][x[0]], k['p'][x[2]] - k['p'][x[0]]) @ want > 0 else x[::-1] for x in new]; out.append(np.array(new))
    return np.concatenate(out)

def join(p, n, uv, c, w, near=.80):
    """corners of one place and one spot of the sheet that look about the same way become one"""
    m = len(p); P, U = np.round(p.reshape(-1, 3) / 2e-4), np.round(uv.reshape(-1, 2) * 2048); _, own = np.unique(np.concatenate((P, U), 1), axis=0, return_inverse=True); own = own.reshape(-1); order = np.argsort(own, kind='stable'); cut = np.flatnonzero(np.diff(own[order])) + 1
    n, c, w = n.reshape(-1, 3).copy(), c.reshape(-1, 4).copy(), w.reshape(-1).copy(); q = p.reshape(-1, 3).copy(); u = uv.reshape(-1, 2).copy()
    for ids in np.split(order, cut):
        left = ids
        while len(left) > 1:
            same = n[left] @ n[left[0]] > near; g = left[same]; k = n[g].sum(0); n[g] = k / max(np.linalg.norm(k), 1e-9); c[g] = c[g].mean(0); w[g] = w[g].mean(); q[g] = q[g[0]]; u[g] = u[g].mean(0); left = left[~same]
    return q.reshape(m, 3, 3), n.reshape(m, 3, 3), u.reshape(m, 3, 2), c.reshape(m, 3, 4), w.reshape(m, 3)

def pick(names, tol=.015):
    total = [0, 0]
    for name in names:
        k = read(name); f = k['solid']; parts = []; layer = []; before = len(f) + len(k['cards'])
        if len(f):
            src = cKDTree(k['p'][f].reshape(-1, 3)); best = None
            for r in RATIOS:
                path = f'{WORK}{name}.{r:.3f}.npz'
                if not os.path.exists(path): continue
                d = np.load(path); e, worst = d['err'][1:]
                if best is None or (e < tol and worst < 5 * tol): best = (r, d, e, worst)
            r, d, e, worst = best; p = d['p']; fn = unit(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0])); keep = np.linalg.norm(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]), axis=1) > 1e-8; p, fn = p[keep], fn[keep]
            # normals: of the old corners close by, those that agree with the face
            dist, i = src.query(p.reshape(-1, 3), k=10); n0 = k['n'][f].reshape(-1, 3)[i]; lean = np.einsum('ijk,ik->ij', n0, np.repeat(fn, 3, 0)); w = np.exp(-(dist / .03) ** 2) * np.clip(lean, 0, 1) ** 3 + 1e-9 * (lean > 0); n = (n0 * w[..., None]).sum(1); n = np.where(np.linalg.norm(n, axis=1, keepdims=True) < 1e-6, np.repeat(fn, 3, 0), n); n = unit(n).reshape(-1, 3, 3)
            alpha = k['c'][f][..., 3].reshape(-1)[i[:, 0]].reshape(-1, 3); p, n, uv, c, w = join(p, n, d['uv'][keep], np.concatenate((d['c'][keep][..., :3] * 255, alpha[..., None]), -1), d['c'][keep][..., 3]); parts.append(dict(p=p, n=n, w=w, uv=uv, c=c)); layer.append(np.zeros(len(p), int)); note = f'ratio {r:.2f} err {e * 100:.1f} cm worst {worst * 100:.1f}'
        else: note = ''
        g = fold(k)
        if len(g): parts.append(dict(p=k['p'][g], n=k['n'][g], w=k['w'][g], uv=k['uv'][g], c=k['c'][g])); layer.append(np.ones(len(g), int))
        tris = {key: np.concatenate([x[key] for x in parts]) for key in parts[0]}; a, b, v = write(name + '_far', tris, np.concatenate(layer)); total[0] += before; total[1] += a + b; print(f'{name:14s} {before:6d} -> {a + b:6d}  ({a} + {b}, {v} v) {note}')
    print('sum', total)

if __name__ == '__main__':
    names = sys.argv[1:] or PIECES; WORK = tempfile.mkdtemp(prefix='kit_far_').replace('\\', '/') + '/'
    try:
        prep(names); run = subprocess.run([BLENDER, '-b', '--factory-startup', '-noaudio', '-P', str(Path(__file__).with_name('far_blender.py')), '--', WORK, ','.join(f'{r:.2f}' for r in RATIOS)], capture_output=True, text=True)
        if not glob.glob(WORK + '*.0.*.npz'): raise SystemExit(run.stdout[-2000:] + run.stderr[-2000:])
        pick(names)
    finally: shutil.rmtree(WORK, ignore_errors=True)
