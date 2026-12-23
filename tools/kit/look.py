"""python -B tools/kit/look.py <out.jpg> <piece ...> [--views 30,150,270] [--size 420] [--high 20] [--tint r,g,b]: quick pictures of kit pieces without Unity:
points splatted into a z-buffer, lit like Shaders/KitPaint at noon. --across: how many pieces stand in a row."""
from pathlib import Path
import struct
import sys

import numpy as np
from PIL import Image, ImageDraw

sys.path.insert(0, str(Path(__file__).resolve().parent))
from kit import OUT, unit

SUN = unit(np.array([.42, .80, -.43])); SKY = np.array([.30, .36, .46]); SUNLIGHT = np.array([1.0, .96, .88])


def read(name):
    d = Path(name if str(name).endswith('.bytes') else OUT / (name + '.bytes')).read_bytes(); n, a, b = struct.unpack('<3i', d[4:16]); mid, half = np.frombuffer(d, '<f4', 3, 16), np.frombuffer(d, '<f4', 3, 28)
    r = np.frombuffer(d, [('p', '<i2', 3), ('n', 'i1', 4), ('t', '<u2', 2), ('c', 'u1', 4)], n, 40); i = np.frombuffer(d, '<u2', a + b, 40 + 18 * n).reshape(-1, 3)
    return dict(p=mid + r['p'] / 32767 * half, n=unit(r['n'][:, :3] / 127.), uv=r['t'] / 65535 * 4, c=(r['c'][:, :3] / 255.) ** 2 * 2, tri=i, solid=a // 3)


def joined(names):
    """wood+crown: the solid half of the first and the leaves of the second as one picture."""
    M = [read(n) for n in names.split('+')]; off = np.r_[0, np.cumsum([len(m['p']) for m in M])[:-1]]; T = [m['tri'].astype(np.int64) + o for m, o in zip(M, off)]
    return dict(**{k: np.concatenate([m[k] for m in M]) for k in ('p', 'n', 'uv', 'c')}, tri=np.concatenate([t[:m['solid']] for t, m in zip(T, M)] + [t[m['solid']:] for t, m in zip(T, M)]), solid=sum(m['solid'] for m in M))


def sheets():
    out = []
    for f in ('sheet.png', 'cuts.png', 'crops.png', 'soil.png', 'leaves.png'):
        im = Image.open(OUT / f).convert('RGBA') if (OUT / f).exists() else Image.new('RGBA', (4, 4), (190, 190, 190, 255))
        a = np.asarray(im).astype(np.float32) / 255; a = np.concatenate((np.where(a[..., :3] <= .04045, a[..., :3] / 12.92, ((a[..., :3] + .055) / 1.055) ** 2.4), a[..., 3:]), 2); out.append(a)
    return out


def halved(m, longest):
    """Long thin triangles are cut in two until none is much longer than wide, so that the points below cover them without gaps."""
    T, at = m['tri'], [m[k].astype(np.float32) for k in ('p', 'n', 'uv', 'c')]; solid = np.arange(len(T)) < m['solid']; A = [x[T] for x in at]
    for _ in range(12):
        P = A[0]; e = np.linalg.norm(P - np.roll(P, -1, 1), axis=2); far = e.max(1); high = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) / np.maximum(far, 1e-9); cut = (far > longest) & (far > 2.2 * high)
        if not cut.any(): break
        i = e.argmax(1)[cut]; r = np.arange(len(i)); B = [x[cut] for x in A]; one, two = [], []
        for x in B: a, b, c = x[r, i], x[r, (i + 1) % 3], x[r, (i + 2) % 3]; h = (a + b) / 2; one.append(np.stack((a, h, c), 1)); two.append(np.stack((h, b, c), 1))
        A = [np.concatenate((x[~cut], u, v)) for x, u, v in zip(A, one, two)]; solid = np.concatenate((solid[~cut], solid[cut], solid[cut]))
    o = np.argsort(~solid, kind='stable'); A = [x[o].reshape(-1, x.shape[2]) for x in A]; return dict(p=A[0], n=A[1], uv=A[2], c=A[3], tri=np.arange(len(A[0])).reshape(-1, 3), solid=int(solid.sum()))


def picture(m, tex, yaw, size=420, high=20, zoom=None, back=(104, 134, 92), tint=(1, 1, 1)):
    a, e = np.radians(yaw), np.radians(high); eye = np.array([np.sin(a) * np.cos(e), np.sin(e), np.cos(a) * np.cos(e)]); right = unit(np.cross([0, 1., 0], eye)); up = np.cross(eye, right)
    lo, hi = m['p'].min(0), m['p'].max(0); mid = (lo + hi) / 2; mid[1] = ((lo[1] if '--below' in sys.argv else max(lo[1], -.02)) + hi[1]) / 2; span = zoom or max(np.linalg.norm((hi - lo)[[0, 2]]), (hi - lo)[1]) * 1.06; k = size / span
    m = halved(m, 10 / k); T = m['tri']; P = m['p'][T].astype(np.float32); cross = np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]); seen = np.flatnonzero((np.arange(len(T)) >= m['solid']) | (cross @ eye > 0)); big = np.sqrt(np.linalg.norm(cross[seen], axis=1)) * k; rows, bary = [], []; steps = np.clip(np.ceil(big * 1.5) + 1, 1, 400).astype(int)
    for n in np.unique(steps):                                      # points spread over every triangle, about one a pixel
        hit = seen[steps == n]; i, j = np.meshgrid(np.arange(n), np.arange(n), indexing='ij'); ok = i + j < n; u, v = (i[ok] + .33) / n, (j[ok] + .33) / n; ok2 = i + j < n - 1; u, v = np.r_[u, (i[ok2] + .67) / n], np.r_[v, (j[ok2] + .67) / n]
        rows.append(np.repeat(hit, len(u))); bary.append(np.tile(np.stack((1 - u - v, u, v), 1).astype(np.float32), (len(hit), 1)))
    row, w = np.concatenate(rows), np.concatenate(bary); at = lambda x: sum(x.astype(np.float32)[T[row, c]] * w[:, c:c + 1] for c in range(3)); p, n, uv, c = at(m['p']), unit(at(m['n'])), at(m['uv']), at(m['c'])
    solid = row < m['solid']; col = np.zeros((len(row), 4), np.float32); keep = np.ones(len(row), bool)
    for t, pick in ((tex[0], solid), (tex[1], ~solid)): h, wd = t.shape[:2]; col[pick] = t[np.clip(((1 - uv[pick, 1] % 1) * h).astype(int), 0, h - 1), np.clip((uv[pick, 0] % 1 * wd).astype(int), 0, wd - 1)]
    keep &= col[:, 3] > .42; keep &= p[:, 1] > (-.002 if m['p'][:, 1].max() > .1 and '--below' not in sys.argv else -99); ndl = n @ SUN.astype(np.float32) * .5 + .5; s = lambda lo, hi, x: (lambda q: q * q * (3 - 2 * q))(np.clip((x - lo) / (hi - lo), 0, 1)); lit, deep = s(.30, .74, ndl)[:, None], s(.44, .06, ndl)[:, None]
    tone = (np.array([.66, .69, .83]) * (1 - deep * .7) + np.array([.51, .55, .71]) * deep * .7) * (1 - lit) + np.array([1.07, 1.025, .955]) * lit
    rgb = col[:, :3] * c * tint * (tone * SUNLIGHT + SKY * (.72 + .4 * (n[:, 1:2] * .5 + .5))); rgb = np.clip(rgb, 0, 1); rgb = np.where(rgb <= .0031308, rgb * 12.92, 1.055 * rgb ** (1 / 2.4) - .055)
    x, y = ((p - mid) @ right * k + size / 2).astype(int), (size / 2 - (p - mid) @ up * k).astype(int); keep &= (x >= 0) & (x < size) & (y >= 0) & (y < size); z = p @ eye; o = np.flatnonzero(keep); o = o[np.argsort(z[o], kind='stable')]
    im = np.full((size, size, 3), back, np.uint8); im[y[o], x[o]] = (rgb[o] * 255).astype(np.uint8); return im


if __name__ == '__main__':
    arg = sys.argv[1:]; opt = {k[2:]: arg.pop(arg.index(k) + 1) for k in list(arg) if k.startswith('--')}; arg = [a for a in arg if not a.startswith('--')]; tex = sheets(); size = int(opt.get('size', 420)); views = [float(v) for v in opt.get('views', '30,150,270').split(',')]; rows = []
    for name in arg[1:]:
        m = joined(name); stem = Path(name).stem; use = [tex[3 if stem.startswith('soil') else 0], tex[4 if 'crown_' in stem else 2 if stem.startswith('crop_') else 1]]; r = Image.fromarray(np.concatenate([picture(m, use, v, size, float(opt.get('high', 20)), float(opt['zoom']) if 'zoom' in opt else None, tint=[float(x) for x in opt.get('tint', '1,1,1').split(',')]) for v in views], 1)); ImageDraw.Draw(r).text((5, 4), f"{Path(name).stem}  {m['solid']} + {len(m['tri']) - m['solid']}", fill=(255, 255, 255)); rows.append(r)
    k = int(opt.get('across', 1)); w, h = rows[0].size; sheet = Image.new('RGB', (w * min(k, len(rows)), h * -(-len(rows) // k)))
    for i, r in enumerate(rows): sheet.paste(r, (i % k * w, i // k * h))
    sheet.save(arg[0], quality=90); print(sheet.size)
