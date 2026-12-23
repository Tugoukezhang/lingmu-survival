"""Repaint a pet's atlas on the surface of the model.

The generated atlases are hundreds of small charts with light, dirt and dark edges baked in, so the coat looks noisy next to the
hand-painted hero. Here every texel gets its place on the body; colour is averaged over neighbours on the *surface* (across chart
edges) that have a similar hue, light differences count little, so painted markings stay crisp and baked light goes. Eyes, nose and
small ornaments keep their own paint. Expression atlases follow the open-eyed one wherever they were the same.

python tools/art/pet_repaint.py <io_scene_fbx folder> <source folder> <out folder> P00_fox [...]
"""
import os, sys, glob, time
from pathlib import Path
import numpy as np
from PIL import Image, ImageFilter
from scipy.spatial import cKDTree
from scipy import ndimage
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/blender'))
import softview
from anim_v4_fbx import child

N = int(os.environ.get('SIZE', 2048))        # SIZE=1024 for a quick look
# chroma, lift of the darks (Lab L that black fur rises to), light contrast, how far yellow turns towards amber
LOOK = {'P00_fox': (.95, 34, .82, .45), 'P02_pup': (1.06, 40, .82, 0), 'P03_acorn': (.92, 32, .84, .2), 'P04_shark': (.90, 30, .90, 0),
        'P05_starbear': (.96, 33, .84, .15), 'P06_shadecat': (.88, 31, .92, 0)}
M = np.array([[.4124564, .3575761, .1804375], [.2126729, .7151522, .0721750], [.0193339, .1191920, .9503041]])
W = np.array([.95047, 1, 1.08883])

def lab(c):
    c = np.where(c > .04045, ((c + .055) / 1.055) ** 2.4, c / 12.92) @ M.T / W
    f = np.where(c > .008856, np.cbrt(c), 7.787 * c + 16 / 116)
    return np.stack([116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])], -1)

def rgb(l):
    y = (l[..., 0] + 16) / 116; f = np.stack([y + l[..., 1] / 500, y, y - l[..., 2] / 200], -1)
    c = np.where(f > .206893, f ** 3, (f - 16 / 116) / 7.787) * W @ np.linalg.inv(M).T
    c = np.clip(c, 0, 1); return np.where(c > .0031308, 1.055 * c ** (1 / 2.4) - .055, 12.92 * c)

def mesh(fbx):
    """Corner positions and UVs only."""
    fb = softview.AnimationFile(fbx)
    g = max((o for o in fb.objects if o.id == b'Geometry' and o.props[2] == b'Mesh'), key=lambda o: len(child(o, b'Vertices').props[0]))
    xyz = np.array(child(g, b'Vertices').props[0]).reshape(-1, 3); poly = np.array(child(g, b'PolygonVertexIndex').props[0])
    ends = np.flatnonzero(poly < 0); poly = np.where(poly < 0, ~poly, poly); c, s = [], 0
    for e in ends: c += [(s, k, k + 1) for k in range(s + 1, e)]; s = e + 1
    c = np.array(c); uv = child(g, b'LayerElementUV'); xy = np.array(child(uv, b'UV').props[0]).reshape(-1, 2)
    idx = np.array(child(uv, b'UVIndex').props[0]) if any(e.id == b'UVIndex' for e in uv.elems) else poly
    return xyz[poly[c]], xy[idx][c]

def place(p, uv):
    """Texel -> point on the body, face normal."""
    n = np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
    P = np.zeros((N, N, 3), np.float32); T = np.full((N, N), -1, np.int32)
    q = np.stack([uv[..., 0] * N - .5, (1 - uv[..., 1]) * N - .5], -1)
    for t, (a, b, c) in enumerate(q):
        x0, y0 = np.floor(np.minimum(np.minimum(a, b), c)).astype(int); x1, y1 = np.ceil(np.maximum(np.maximum(a, b), c)).astype(int)
        x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, N - 1), min(y1, N - 1)
        if x1 < x0 or y1 < y0: continue
        d = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
        if abs(d) < 1e-9: continue
        X, Y = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
        v = ((X - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (Y - a[1])) / d; w = ((b[0] - a[0]) * (Y - a[1]) - (X - a[0]) * (b[1] - a[1])) / d
        ok = (v >= -.02) & (w >= -.02) & (v + w <= 1.02)
        ys, xs = Y[ok], X[ok]; v, w = v[ok, None], w[ok, None]
        P[ys, xs] = p[t, 0] * (1 - v - w) + p[t, 1] * v + p[t, 2] * w; T[ys, xs] = t
    return P, T, n

def read(p, size=N): 
    im = Image.open(p).convert('RGB'); return np.asarray(im if im.width == size else im.resize((size, size), Image.LANCZOS)).astype(np.float32) / 255

def write(p, a, like):
    im = Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)); p.parent.mkdir(parents=True, exist_ok=True)
    im.save(p, **({'quality': 95, 'subsampling': 0} if str(like).endswith('.jpg') else {}))

def work(name, src, out):
    t0 = time.time(); folder = src / name; tex = folder / 'Textures'; base = name.replace('_evo', '')
    files = [f for f in sorted(tex.glob('*.*')) if f.suffix in ('.jpg', '.png')]
    main = next(f for f in files if 'eyes_closed' not in f.name); extra = [f for f in files if f != main] + sorted((tex / 'Resources/PetEyes').glob('*.jpg'))
    p, uv = mesh(folder / f'{name}.fbx'); P, T, nrm = place(p, uv); on = T >= 0
    size = np.ptp(p.reshape(-1, 3), axis=0).max()
    A = read(main); L = lab(A).astype(np.float32)
    # what must keep its own paint: eyes (where an expression differs), lids
    diff = np.zeros((N, N), np.float32)
    for f in extra: diff = np.maximum(diff, np.abs(read(f) - A).max(-1))
    keep = ndimage.binary_dilation(ndimage.binary_opening(diff > .10, iterations=2), iterations=7)
    keep = ndimage.gaussian_filter(keep.astype(np.float32), 3)
    # samples evenly over the surface
    ys, xs = np.nonzero(on); rng = np.random.default_rng(7)
    area = np.linalg.norm(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]), axis=1); share = np.bincount(T[on], minlength=len(area))
    pr = area[T[on]] / np.maximum(share[T[on]], 1); pr /= pr.sum(); pick = rng.choice(len(ys), min(140000 if N > 1024 else 60000, len(ys)), replace=False, p=pr)
    S = P[ys[pick], xs[pick]] / size; Sn = nrm[T[ys[pick], xs[pick]]].astype(np.float32)
    C0 = ndimage.uniform_filter(L, (3, 3, 1))[ys[pick], xs[pick]]; C = C0.copy()
    solid = 1 - keep[ys[pick], xs[pick]]
    tree = cKDTree(S); dist, nb = tree.query(S, 40 if N > 1024 else 24, workers=4); r = np.median(dist[:, -1])
    geo = np.exp(-(dist / (r * .75)) ** 2) * np.clip(np.einsum('ij,ikj->ik', Sn, Sn[nb]) + .35, 0, 1) * (solid[nb] + .02)
    for k in range(5):
        d = C[nb] - C[:, None]; w = geo * np.exp(-(d[..., 0] / 26) ** 2 - (d[..., 1] ** 2 + d[..., 2] ** 2) / 13 ** 2); w /= w.sum(1, keepdims=True)
        C = np.einsum('ij,ijk->ik', w, C[nb])
    # back to the texels: nearest samples whose own old colour resembles the texel's
    out_l = L.copy(); q = P[on] / size; own = ndimage.gaussian_filter(L, (.8, .8, 0))[on]; tn = nrm[T[on]].astype(np.float32); res = np.zeros_like(own)
    for i in range(0, len(q), 400000):
        s = slice(i, i + 400000); d, j = tree.query(q[s], 12, workers=4); e = C[j] - own[s][:, None]
        w = np.exp(-(d / (r * .33)) ** 2 - (e[..., 0] / 24) ** 2 - (e[..., 1] ** 2 + e[..., 2] ** 2) / 11 ** 2) * np.clip(np.einsum('ij,ikj->ik', tn[s], Sn[j]) + .4, .02, 1)
        t = w.sum(1, keepdims=True); f = np.einsum('ij,ijk->ik', w, C[j]) / np.maximum(t, 1e-9); a = np.clip(t / .05, 0, 1)
        res[s] = f * a + own[s] * (1 - a)
    # the palette of the world: softer colour, no black fur, and one broad light from above instead of baked spots
    chroma, floor, contrast, amber = LOOK[base]
    mid = np.median(res[:, 0]); l = mid + (res[:, 0] - mid) * contrast; l = floor + np.log1p(np.exp((l - floor) / 7)) * 7
    h = (q[:, 2] - q[:, 2].min()) / np.ptp(q[:, 2]); l += 5.0 * (h - .55) + 1.6 * tn[:, 2]
    sat = np.hypot(res[:, 1], res[:, 2]); hue = np.arctan2(res[:, 2], res[:, 1]); warm = np.clip((hue - 1.08) / .2, 0, 1) * (hue < 1.9) * np.clip((sat - 30) / 20, 0, 1)
    hue -= amber * warm * (hue - 1.08); res[:, 1], res[:, 2] = sat * np.cos(hue), sat * np.sin(hue); k = chroma * (1 - .16 * np.clip((sat - 45) / 40, 0, 1))
    res = np.stack([np.clip(l, 0, 96), res[:, 1] * k, res[:, 2] * k], -1)
    out_l[on] = res; B = rgb(out_l); m = keep[..., None]; B = A * m + B * (1 - m)
    # bleed past the chart edges so mip levels stay clean
    idx = ndimage.distance_transform_edt(~on, return_distances=False, return_indices=True); B = B[idx[0], idx[1]]
    rel = main.relative_to(src); write(out / rel, B, main)
    for f in extra:
        n = Image.open(f).width; V = read(f, n); a0 = A if n == N else read(main, n); b0 = B if n == N else np.asarray(Image.fromarray((np.clip(B, 0, 1) * 255).astype(np.uint8)).resize((n, n), Image.LANCZOS)) / 255.
        k = keep if n == N else np.asarray(Image.fromarray(keep).resize((n, n))); k = np.clip(k, 0, 1)[..., None]
        write(out / f.relative_to(src), V * k + b0 * (1 - k), f)
    print(f'{name}: texels {on.mean():.0%}, kept {keep[on].mean():.1%}, mean change {np.abs(B - A)[on].mean() * 255:.0f}/255, {time.time() - t0:.0f} s', flush=True)

if __name__ == '__main__':
    sys.path.insert(0, sys.argv[1])
    for n in sys.argv[4:]: work(n, Path(sys.argv[2]), Path(sys.argv[3]))
