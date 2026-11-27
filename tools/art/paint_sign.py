# Paints an emblem (transparent PNG) onto a building's signboard inside its texture, using the board data written by
# tools/blender/sign_uv.py.   python tools/art/paint_sign.py <board.json> <emblem.png> [fill=0.76]
import sys, json
import numpy as np
from PIL import Image, ImageDraw

d = json.load(open(sys.argv[1])); emb = Image.open(sys.argv[2]).convert('RGBA')
bb = emb.getchannel('A').point(lambda v: 255 if v > 24 else 0).getbbox(); emb = emb.crop(bb) if bb else emb   # painted area only
fill = float(sys.argv[3]) if len(sys.argv) > 3 else 0.74
path = d['texture']; tex = Image.open(path).convert('RGBA'); W, H = tex.size
arr = np.asarray(tex).astype(np.float32); e = np.asarray(emb).astype(np.float32); eh, ew = e.shape[:2]
amin, bmin, amax, bmax = d['board']; bw, bh = amax - amin, bmax - bmin; ca, cb = (amin + amax) / 2, (bmin + bmax) / 2
k = min(bw * fill / ew, bh * fill / eh); rw, rh = ew * k, eh * k
print('board %.3f x %.3f, emblem %.3f x %.3f' % (bw, bh, rw, rh))
painted = 0
for isl in d['islands']:
    if isl['err_uv'] * W > 6: print('island skipped (not planar in UV, %.1f px)' % (isl['err_uv'] * W)); continue
    M = np.array(isl['M'])
    mask = Image.new('L', (W, H), 0); dr = ImageDraw.Draw(mask)
    for poly in isl['polys']: dr.polygon([(u * W, (1 - v) * H) for u, v in poly], fill=255)
    ys, xs = np.nonzero(np.asarray(mask) > 0)
    if len(xs) == 0: continue
    uv = np.stack([(xs + .5) / W, 1 - (ys + .5) / H], 1)
    ab = (uv - M[2]) @ np.linalg.inv(M[:2])
    ex = (ab[:, 0] - (ca - rw / 2)) / rw * ew; ey = ((cb + rh / 2) - ab[:, 1]) / rh * eh
    ok = (ex >= 0) & (ex < ew - 1) & (ey >= 0) & (ey < eh - 1)
    if not ok.any(): continue
    ex, ey, xs, ys = ex[ok], ey[ok], xs[ok], ys[ok]
    x0, y0 = ex.astype(int), ey.astype(int); fx, fy = (ex - x0)[:, None], (ey - y0)[:, None]
    smp = e[y0, x0] * (1 - fx) * (1 - fy) + e[y0, x0 + 1] * fx * (1 - fy) + e[y0 + 1, x0] * (1 - fx) * fy + e[y0 + 1, x0 + 1] * fx * fy
    al = smp[:, 3:4] / 255 * .96
    under = arr[ys, xs, :3]; grain = np.clip((under.mean(1, keepdims=True) / max(1, under.mean())) ** .35, .82, 1.1)
    arr[ys, xs, :3] = under * (1 - al) + smp[:, :3] * grain * al          # a little wood grain shows through the paint
    painted += int(ok.sum())
print('painted texels', painted)
if painted:
    out = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), 'RGBA')
    (out.convert('RGB') if path.lower().endswith('.jpg') else out).save(path); print('SAVED', path)
