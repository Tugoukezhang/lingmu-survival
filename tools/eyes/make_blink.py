# Closed-eye textures for blinking (World/Blink.cs swaps them in for a moment).
#
# For each model in eyes.json: the eye is found in the front view (face_render.py, flat texture colours) from a rough
# centre + radius, the triangles under it are mapped from texture pixels to the front view (dump_mesh.py), and in a copy of
# the texture the eye is filled with the surrounding colour and a soft "︶" lid line is drawn across it. Everything is
# decided in the front view, so the lid line is level and curved the right way whatever the texture layout is.
#
#   python -I tools/eyes/make_blink.py [model ...]        (inputs in D:/ClaudeTools/eyes/<model>/, see eyes.json)
# writes  unity/Assets/Art/Characters/<model>/Textures/<texture>_eyes_closed.jpg
# and     D:/ClaudeTools/eyes/<model>/blink_check.png   (front view: eye outline + lid line | open | closed)
import sys, json, glob, os
import numpy as np
from PIL import Image
from scipy import ndimage as ndi

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
WORK = 'D:/ClaudeTools/eyes'
LID = np.array([0.24, 0.14, 0.10], np.float32)   # warm dark brown, like the toon outline


def project(P, face, side):
    c = face['centre']; v = face['views'][side]; size, res, camY = v['size'], v['res'], v['cam'][1]
    X, Y, Z = P[..., 0], P[..., 1], P[..., 2]
    if side == 'neg': sx, dz = (X - c[0]) / size * res + res / 2, Y - camY
    else: sx, dz = (c[0] - X) / size * res + res / 2, camY - Y
    return sx, res / 2 - (Z - c[2]) / size * res, dz


def raster(tri, w, h):
    """pixel centres inside a 2D triangle: (ix, iy, barycentric weights)"""
    lo = np.floor(tri.min(0) - 0.5).astype(int); hi = np.ceil(tri.max(0) + 0.5).astype(int)
    x0, y0 = max(lo[0], 0), max(lo[1], 0); x1, y1 = min(hi[0], w - 1), min(hi[1], h - 1)
    if x1 < x0 or y1 < y0: return None
    X, Y = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
    a, b, c = tri
    area = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
    if abs(area) < 1e-9: return None
    w0 = ((b[0] - X) * (c[1] - Y) - (b[1] - Y) * (c[0] - X)) / area
    w1 = ((c[0] - X) * (a[1] - Y) - (c[1] - Y) * (a[0] - X)) / area
    w2 = 1 - w0 - w1
    ins = (w0 >= -1e-4) & (w1 >= -1e-4) & (w2 >= -1e-4)
    if not ins.any(): return None
    return (X[ins] - 0.5).astype(int), (Y[ins] - 0.5).astype(int), np.stack([w0[ins], w1[ins], w2[ins]], 1)


def segment(img, cx, cy, r, thresh, maxr=1.35):
    """the eye as a filled blob in the front view, grown from a rough centre and radius"""
    res = img.shape[0]; R = int(r * 1.9)
    y0, y1, x0, x1 = max(int(cy) - R, 0), min(int(cy) + R, res), max(int(cx) - R, 0), min(int(cx) + R, res)
    win = img[y0:y1, x0:x1]
    yy, xx = np.mgrid[y0:y1, x0:x1] + 0.5
    d = np.hypot(xx - cx, yy - cy)
    ref = np.median(win[(d > 1.4 * r) & (d < 1.8 * r)], axis=0)
    lab, n = ndi.label(np.linalg.norm(win - ref, axis=2) > thresh)
    if n == 0: raise SystemExit(f'no eye near {cx},{cy}')
    near = ndi.sum(d < 0.6 * r, lab, index=np.arange(1, n + 1))
    m = ndi.binary_fill_holes(lab == 1 + int(np.argmax(near)))
    m = ndi.binary_fill_holes(ndi.binary_closing(m & (d < maxr * r), iterations=2))
    full = np.zeros(img.shape[:2], bool); full[y0:y1, x0:x1] = m
    return full, ref


def lid_curve(m, sag, drop, width):
    ys, xs = np.nonzero(m)
    xl, xr = np.percentile(xs, 2) + 0.5, np.percentile(xs, 98) + 0.5
    yt, yb = np.percentile(ys, 2) + 0.5, np.percentile(ys, 98) + 0.5
    h = yb - yt; xc, hw = (xl + xr) / 2, (xr - xl) / 2 * width
    t = np.linspace(-1, 1, 48)
    pts = np.stack([xc + t * hw, (yt + yb) / 2 + drop * h + sag * h * (1 - t * t)], 1)
    return pts, max(2.0, 0.10 * h)


def dist_to_polyline(px, py, pts):
    best = np.full(px.shape, np.inf, np.float32)
    for a, b in zip(pts[:-1], pts[1:]):
        ab = b - a; L = max(ab @ ab, 1e-9)
        t = np.clip(((px - a[0]) * ab[0] + (py - a[1]) * ab[1]) / L, 0, 1)
        best = np.minimum(best, np.hypot(px - a[0] - t * ab[0], py - a[1] - t * ab[1]))
    return best


def fill_lid(img, hole, eyes, seed=7, below_only=False):
    """the closed lid in the front view. Above the lid line the colour comes from the fur above the eye, below it from the
    cheek under the eye (each hole pixel takes the nearby ring pixels on its own side, weighted by distance, so colour
    changes across the face carry on). Thin dark marks in the ring (lashes, lid lines) are left out by comparing each pixel
    with its local median, so broad dark fur still counts. A faint stroke texture as strong as the ring's own keeps the lid
    from reading as a smooth blur on a brushy texture. below_only (people: the fringe hangs over the eyes, so the colour
    above is hair): the whole lid takes the cheek colour from under the eye."""
    view = img.copy()
    lum = img @ np.array([0.3, 0.59, 0.11], np.float32)
    res = img.shape[0]; rng = np.random.default_rng(seed)
    for m, pts, thick, _ in eyes:
        ys, xs = np.nonzero(m); h = ys.max() - ys.min() + 1
        D = max(5.0, 0.35 * h); pad = int(D) + 8
        y0, y1, x0, x1 = max(ys.min() - pad, 0), min(ys.max() + pad + 1, res), max(xs.min() - pad, 0), min(xs.max() + pad + 1, res)
        dm = ndi.distance_transform_edt(~m[y0:y1, x0:x1])
        lmed = ndi.median_filter(lum[y0:y1, x0:x1], size=9)
        ring = (dm >= 1.5) & (dm <= D) & ~hole[y0:y1, x0:x1] & (lum[y0:y1, x0:x1] > lmed - 0.1)
        ry, rx = np.nonzero(ring); ry, rx = ry + y0, rx + x0
        lid = lambda x: np.interp(x + 0.5, pts[:, 0], pts[:, 1])
        r_up = ry + 0.5 < lid(rx)
        fills = []
        for side in (r_up, ~r_up):
            sy, sx = (ry[side], rx[side]) if side.any() else (ry, rx)
            col = img[sy, sx]; out = np.empty((len(ys), 3), np.float32)
            for a in range(0, len(ys), 2048):
                d2 = (ys[a:a + 2048, None] - sy[None]) ** 2 + (xs[a:a + 2048, None] - sx[None]) ** 2
                w = 1 / (d2 + 1.0) ** 2
                out[a:a + 2048] = (w @ col) / w.sum(1, keepdims=True)
            fills.append(out)
        t = np.clip((lid(xs) - (ys + 0.5)) / max(thick, 2.0) * 0.5 + 0.5, 0, 1)[:, None]   # 1 above the lid line
        if below_only: t = np.zeros_like(t)
        fill = fills[1] + (fills[0] - fills[1]) * t
        # stroke texture: noise stretched along x (the lid's direction), as strong as the ring's fine detail
        hp = lum[y0:y1, x0:x1] - ndi.gaussian_filter(lum[y0:y1, x0:x1], 2.5)
        src = ring.copy()
        if below_only:   # strength from the cheek side only (the hair above is far busier than skin)
            gy = np.arange(y0, y1)[:, None] + 0.5; gx = np.arange(x0, x1)[None, :]
            src &= gy >= lid(gx)
        amp = np.std(hp[src]) if src.any() else 0.02
        nz = ndi.gaussian_filter(rng.standard_normal((y1 - y0, x1 - x0)).astype(np.float32), (0.9, 2.6))
        nz *= min(amp, 0.05) * 0.8 / max(np.std(nz), 1e-6)
        view[ys, xs] = np.clip(fill * (1 + nz[ys - y0, xs - x0, None]), 0, 1)
    return view


def make(name, spec):
    d = f'{WORK}/{name}'; side = spec['side']
    face = json.load(open(f'{d}/face.json'))
    img = np.asarray(Image.open(f'{d}/face_{side}.png').convert('RGB'), np.float32) / 255
    res = img.shape[0]
    texpath = next(p for p in glob.glob(f'{REPO}/unity/Assets/Art/Characters/{name}/Textures/*.jpg') if '_eyes_closed' not in p)
    tex = np.asarray(Image.open(texpath).convert('RGB'), np.float32) / 255; H, W = tex.shape[:2]
    mesh = np.load(f'{d}/mesh.npz'); P, UV = mesh['P'], mesh['UV']
    sx, sy, dz = project(P, face, side)

    eyes = []
    for cx, cy, r in spec['eyes']:
        m, ref = segment(img, cx, cy, r, spec.get('thresh', 0.2), spec.get('maxr', 1.35))
        m = ndi.binary_dilation(m, iterations=spec.get('grow', 3))
        pts, thick = lid_curve(m, spec.get('sag', 0.2), spec.get('drop', 0.08), spec.get('width', 1.0))
        eyes.append((m, pts, thick, (cx, cy, r)))

    # triangles under the eyes (generous box), front-most surface per screen pixel
    boxes = [(cx - 2.2 * r, cy - 2.2 * r, cx + 2.2 * r, cy + 2.2 * r) for cx, cy, r in spec['eyes']]
    smin = np.stack([sx.min(1), sy.min(1)], 1); smax = np.stack([sx.max(1), sy.max(1)], 1)
    sel = np.zeros(len(P), bool)
    for x0, y0, x1, y1 in boxes: sel |= (smax[:, 0] >= x0) & (smin[:, 0] <= x1) & (smax[:, 1] >= y0) & (smin[:, 1] <= y1)
    zbuf = np.full((res, res), np.inf, np.float32)
    for i in np.nonzero(sel)[0]:
        rr = raster(np.stack([sx[i], sy[i]], 1), res, res)
        if rr is None: continue
        ix, iy, w = rr
        np.minimum.at(zbuf, (iy, ix), w @ dz[i])

    # texture pixels of those triangles that are visible in the front view → where they land in the front view
    TX, TY, SX, SY = [], [], [], []
    for i in np.nonzero(sel)[0]:
        tri = np.stack([UV[i, :, 0] * W, (1 - UV[i, :, 1]) * H], 1)
        rr = raster(tri, W, H)
        if rr is None: continue
        ix, iy, w = rr
        px, py, pz = w @ sx[i], w @ sy[i], w @ dz[i]
        ok = (px >= 0) & (px < res) & (py >= 0) & (py < res)
        ix, iy, px, py, pz = ix[ok], iy[ok], px[ok], py[ok], pz[ok]
        vis = pz <= zbuf[py.astype(int), px.astype(int)] + 0.003 * face["views"][side]["size"]
        TX.append(ix[vis]); TY.append(iy[vis]); SX.append(px[vis]); SY.append(py[vis])
    TX, TY, SX, SY = (np.concatenate(a) for a in (TX, TY, SX, SY))

    print(name, f'{sel.sum()} triangles under the eyes, {len(TX)} texels mapped', flush=True)
    # the closed eye is painted in the front view, where the real fur is round the eye (in the texture an eye is often a
    # piece of its own with only a dark border round it): fill the eye from its surroundings there, then copy onto the
    # texture pixel by pixel. The lid line is measured per texture pixel so it stays crisp at texture resolution.
    hole_s = np.zeros((res, res), bool)
    for m, *_ in eyes: hole_s |= m
    view = fill_lid(img, hole_s, eyes, below_only=spec.get('lid') == 'below')
    soft = np.clip(ndi.gaussian_filter(hole_s.astype(np.float32), 0.8) * 1.3, 0, 1)
    cov_t = ndi.map_coordinates(soft, [SY - 0.5, SX - 0.5], order=1)
    near = cov_t > 0.01
    for m, pts, thick, _ in eyes:
        c0 = pts.mean(0); near |= np.hypot(SX - c0[0], SY - c0[1]) < np.ptp(pts[:, 0]) * 0.7
    TX, TY, SX, SY, cov_t = TX[near], TY[near], SX[near], SY[near], cov_t[near]
    lin_t = np.zeros(len(TX), np.float32)
    for m, pts, thick, _ in eyes:
        lin_t = np.maximum(lin_t, np.clip((thick / 2 - dist_to_polyline(SX, SY, pts)) / 0.9 + 0.5, 0, 1))
    k = (cov_t > 0.01) | (lin_t > 0)
    if not k.any(): raise SystemExit(f'{name}: the eyes map to no texture pixels')
    tx, ty, sxk, syk, cov_t, lin_t = TX[k], TY[k], SX[k], SY[k], cov_t[k], lin_t[k]
    fillc = np.stack([ndi.map_coordinates(view[..., c], [syk - 0.5, sxk - 0.5], order=1) for c in range(3)], 1)
    dark = tex[ty[cov_t > 0.5], tx[cov_t > 0.5]]
    dark = dark[np.argsort(dark.sum(1))[:max(1, len(dark) // 12)]].mean(0)   # the eye's own darkest colour
    col = 0.5 * LID + 0.5 * dark
    out = tex.copy()
    cur = out[ty, tx] * (1 - cov_t[:, None]) + fillc * cov_t[:, None]
    out[ty, tx] = cur * (1 - lin_t[:, None]) + col * lin_t[:, None]
    # carry the change 3 px into the padding round each piece of texture (pixels under no triangle at all), so texture
    # filtering at the seams doesn't pull the open eye back in
    changed = np.zeros((H, W), bool); changed[ty, tx] = True
    # 11-29 (hedgehog): texels that fall between the 768 px depth-buffer pixels can fail the visibility test and keep the
    # open eye, leaving a grid of dark dots in the closed lid; enclosed unchanged texels copy their nearest changed neighbour
    holes = ndi.binary_closing(changed, iterations=2) & ~changed
    if holes.any():
        _, (iy, ix) = ndi.distance_transform_edt(~changed, return_indices=True)
        out[holes] = out[iy[holes], ix[holes]]
        changed |= holes
    lab, n = ndi.label(ndi.binary_dilation(changed, iterations=4))
    tmin = np.stack([UV[:, :, 0].min(1) * W, (1 - UV[:, :, 1].max(1)) * H], 1); tmax = np.stack([UV[:, :, 0].max(1) * W, (1 - UV[:, :, 1].min(1)) * H], 1)
    for sl in ndi.find_objects(lab):
        y0, y1, x0, x1 = sl[0].start, sl[0].stop, sl[1].start, sl[1].stop
        inside = np.zeros((y1 - y0, x1 - x0), bool)
        for i in np.nonzero((tmax[:, 0] >= x0) & (tmin[:, 0] <= x1) & (tmax[:, 1] >= y0) & (tmin[:, 1] <= y1))[0]:
            rr = raster(np.stack([UV[i, :, 0] * W, (1 - UV[i, :, 1]) * H], 1), W, H)
            if rr is None: continue
            ix, iy, _ = rr; ok = (ix >= x0) & (ix < x1) & (iy >= y0) & (iy < y1)
            inside[iy[ok] - y0, ix[ok] - x0] = True
        ch = changed[y0:y1, x0:x1]
        pad = ndi.binary_dilation(ch, iterations=3) & ~inside & ~ch
        if pad.any():
            _, (iy, ix) = ndi.distance_transform_edt(~ch, return_indices=True)
            reg = out[y0:y1, x0:x1]; reg[pad] = reg[iy[pad], ix[pad]]

    dst = texpath[:-4] + '_eyes_closed.jpg'
    Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8)).save(dst, quality=92)

    # check sheet: front view with the eye outline + lid line, then open and closed (closed = texture pixels splatted back)
    xs = [e[3][0] for e in eyes]; ys = [e[3][1] for e in eyes]; rmax = max(e[3][2] for e in eyes)
    cx0, cx1 = int(max(min(xs) - 3 * rmax, 0)), int(min(max(xs) + 3 * rmax, res))
    cy0, cy1 = int(max(min(ys) - 2.5 * rmax, 0)), int(min(max(ys) + 2.5 * rmax, res))
    marked = img.copy()
    for m, pts, thick, _ in eyes:
        edge = m & ~ndi.binary_erosion(m); marked[edge] = (0, 0.8, 1)
        for x, y in pts.astype(int): marked[np.clip(y, 0, res - 1), np.clip(x, 0, res - 1)] = (1, 0, 0.6)
    closed = img.copy()
    closed[SY.astype(int), SX.astype(int)] = out[TY, TX]
    tiles = [a[cy0:cy1, cx0:cx1] for a in (marked, img, closed)]
    sheet = np.concatenate(tiles, 1)
    scale = max(1, int(360 / sheet.shape[0]))
    Image.fromarray((sheet * 255).astype(np.uint8)).resize((sheet.shape[1] * scale, sheet.shape[0] * scale), Image.NEAREST).save(f'{d}/blink_check.png')
    print('BLINK', name, os.path.basename(dst), f'{len(TX)} mapped texels')


if __name__ == '__main__':
    cfg = json.load(open(f'{HERE}/eyes.json', encoding='utf-8'))
    for name in sys.argv[1:] or [k for k in cfg if not k.startswith('_')]:
        make(name, cfg[name])
