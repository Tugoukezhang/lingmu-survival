# Closed-eye textures for blinking (World/Blink.cs swaps them in for a moment).
#
# For each model in eyes.json: the eye is found in the front view (face_render.py, flat texture colours) from a rough
# centre + radius, the triangles under it are mapped from texture pixels to the front view (dump_mesh.py), and in a copy of
# the texture the eye is filled with the surrounding colour and a soft "︶" lid line is drawn across it. Everything is
# decided in the front view, so the lid line is level and curved the right way whatever the texture layout is.
#
#   python tools/eyes/make_blink.py [model ...]           (inputs in D:/ClaudeTools/eyes/<model>/, see eyes.json)
# writes  unity/Assets/Art/Characters/<model>/Textures/<texture>_eyes_closed.jpg
# and     D:/ClaudeTools/eyes/<model>/blink_check.png   (front view: eye outline + lid line | open | closed render)
# Inputs: face_render.py + dump_mesh.py output for the CURRENT fbx (re-dump after any mesh change, e.g. a decimation).
# BLINK_OUT=<dir> writes the texture and check there instead (preview); BLINK_DEBUG=1 prints the lid detail choices and
# saves changed_debug.png (white = changed texels, red = padding). Models marked "frozen" are skipped unless named.
# // 12-12 (QT, precision round): Resident inputs live in art/raw/g5c_check/<name>. Install jpeglib in art/raw/tools for block-preserving output.
import sys, json, glob, os
import numpy as np
from PIL import Image
from scipy import ndimage as ndi

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
WORK = 'D:/ClaudeTools/eyes'
LID = np.array([0.24, 0.14, 0.10], np.float32)   # warm dark brown, like the toon outline
LUMA = np.array([0.3, 0.59, 0.11], np.float32)
PAD = 48   # texture padding round each changed piece that takes the closed lid, so the smaller mips don't pull the open eye back in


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


def fur_colours(px, k=3, share=0.12, seed=3):
    """the main colours of the fur round an eye: k-means, keeping clusters with at least `share` of the pixels"""
    rng = np.random.default_rng(seed)
    c = px[rng.choice(len(px), k, replace=False)]
    for _ in range(20):
        lab = np.argmin(((px[:, None] - c[None]) ** 2).sum(2), 1)
        c = np.stack([px[lab == i].mean(0) if (lab == i).any() else c[i] for i in range(k)])
    keep = np.bincount(lab, minlength=k) >= share * len(px)
    return c[keep]


def segment(img, cx, cy, r, thresh, maxr=1.35):
    """the eye as a filled blob in the front view, grown from a rough centre and radius"""
    res = img.shape[0]; R = int(r * 1.9)
    y0, y1, x0, x1 = max(int(cy) - R, 0), min(int(cy) + R, res), max(int(cx) - R, 0), min(int(cx) + R, res)
    win = img[y0:y1, x0:x1]
    yy, xx = np.mgrid[y0:y1, x0:x1] + 0.5
    d = np.hypot(xx - cx, yy - cy)
    ring = win[(d > 1.4 * r) & (d < 1.8 * r)]
    ref = np.median(ring, axis=0)
    # 12-05: faces with two fur colours round the eye (the pup: purple above, white below) have no single colour to
    # compare with; their median matched neither, and the purple fur beside the eye counted as eye. Compare with each of
    # the main fur colours in the ring instead (bright pixels only, so lash tips in the ring never count as fur).
    refs = fur_colours(ring[ring @ LUMA > 0.4]) if (ring @ LUMA > 0.4).sum() > 50 else ref[None]
    far = np.min(np.stack([np.linalg.norm(win - c, axis=2) for c in refs]), axis=0)
    lab, n = ndi.label(far > thresh)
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


def extend_marks(img, m, ref, cx, cy, r, lashr):
    """segment() stops at maxr x radius, which leaves the lashes and the anti-aliased dark outline round the eye standing
    next to the closed lid. Add dark pixels connected to the eye up to lashr x radius, and thin dark marks right round it."""
    res = img.shape[0]; R = int(r * (lashr + 0.3))
    y0, y1, x0, x1 = max(int(cy) - R, 0), min(int(cy) + R, res), max(int(cx) - R, 0), min(int(cx) + R, res)
    lum = img[y0:y1, x0:x1] @ LUMA; mm = m[y0:y1, x0:x1]
    yy, xx = np.mgrid[y0:y1, x0:x1] + 0.5
    dark = (lum < min(0.45, 0.55 * float(ref @ LUMA))) & (np.hypot(xx - cx, yy - cy) < lashr * r)   # lashes: about half the skin's brightness
    lab, _ = ndi.label(dark | mm)
    keep = np.unique(lab[mm]); ext = np.isin(lab, keep[keep > 0])
    thin = ndi.binary_dilation(ext, iterations=4) & (lum < ndi.median_filter(lum, size=9) - 0.08)
    out = m.copy(); out[y0:y1, x0:x1] |= ndi.binary_fill_holes(ext | thin)
    return out


def rsd(a):
    """robust spread of detail values (per channel, averaged): fur strokes count, the few strong edges of spots do not"""
    return max(float((1.4826 * np.median(np.abs(a - np.median(a, axis=0)), axis=0)).mean()), 1e-5)


# // 12-12 (QT, precision round): Let the resident solve exclude highlights and the gold rim.
def fill_lid(img, hole, eyes, below_only=False, cheek=False):
    """the closed lid in the front view, in two layers:
    colour: a membrane fill (every lid pixel is the mean of its four neighbours) fixed to the clean fur colour right round
    the hole, so the lid meets the fur without a step (12-05: the old distance-weighted mean came out a paler, smoother
    disc with a visible edge). Neighbours on opposite sides of the lid line are not linked, so above the line the lid takes
    the fur above the eye and below it the cheek. below_only (people: the fringe hangs over the eyes, so the colour above
    is hair): the pixels above the eye are not fixed, and the whole lid takes the cheek colour.
    detail: the fine brush strokes of a nearby patch of fur (the hole's shape shifted onto plain fur of the same colour,
    away from both eyes, edges and the background), scaled to the strength of the fur round the eye."""
    from scipy.sparse import coo_matrix
    from scipy.sparse.linalg import spsolve
    view = img.copy()
    res = img.shape[0]
    lum = img @ LUMA
    bg = (img > 0.995).all(2)
    hf = img - ndi.gaussian_filter(img, (2.5, 2.5, 0))   # fine strokes only (a wider band copied whole strands with their outlines)
    edge = np.hypot(*np.gradient(ndi.gaussian_filter(lum, 1.5)))   # fine scale, so strand outlines count against a patch
    broad = ndi.gaussian_filter(img, (3.0, 3.0, 0))                  # patches with spots or bands in them (the pup's) lose too
    busy = ndi.binary_dilation(hole, iterations=4)
    for m, pts, thick, _ in eyes:
        ys, xs = np.nonzero(m); ext = max(np.ptp(ys), np.ptp(xs)) + 1
        pad = 8
        y0, y1, x0, x1 = max(ys.min() - pad, 0), min(ys.max() + pad + 1, res), max(xs.min() - pad, 0), min(xs.max() + pad + 1, res)
        M = m[y0:y1, x0:x1]; L = lum[y0:y1, x0:x1]
        gy, gx = np.mgrid[y0:y1, x0:x1]
        up = gy + 0.5 < np.interp(gx + 0.5, pts[:, 0], pts[:, 1])
        good = ~hole[y0:y1, x0:x1] & ~bg[y0:y1, x0:x1] & (L > ndi.median_filter(L, size=9) - 0.1)
        # // 12-12 (QT, precision round): Only peach samples belong to the cheek under the glasses. 建议
        if cheek:
            red, green, blue = img[y0:y1, x0:x1].transpose(2, 0, 1)
            good &= (red > .91) & (red - blue > .18) & (green > .51)
        w = good.astype(np.float32)
        clean = ndi.gaussian_filter(img[y0:y1, x0:x1] * w[..., None], (1.5, 1.5, 0)) / np.maximum(ndi.gaussian_filter(w, 1.5), 1e-4)[..., None]
        side = up.copy()
        if below_only: side[M] = False
        hy, hx = np.nonzero(M); n = len(hy)
        idx = np.full(M.shape, -1); idx[hy, hx] = np.arange(n)
        rows, cols, vals = [np.arange(n)], [np.arange(n)], []
        diag = np.zeros(n); b = np.zeros((n, 3))
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            qy, qx = hy + dy, hx + dx
            ok = (qy >= 0) & (qy < M.shape[0]) & (qx >= 0) & (qx < M.shape[1])
            qy, qx = np.clip(qy, 0, M.shape[0] - 1), np.clip(qx, 0, M.shape[1] - 1)
            link = np.where(side[hy, hx] == side[qy, qx], 1.0, 1e-3) * ok   # a faint link across keeps every part solvable
            inner = ok & M[qy, qx]
            rows.append(np.nonzero(inner)[0]); cols.append(idx[qy[inner], qx[inner]]); vals.append(-link[inner])
            diag += link
            outer = ok & ~M[qy, qx]
            b[outer] += link[outer, None] * clean[qy[outer], qx[outer]]
        A = coo_matrix((np.concatenate([diag] + vals), (np.concatenate(rows), np.concatenate(cols))), shape=(n, n)).tocsr()
        base = np.stack([spsolve(A, b[:, c]) for c in range(3)], 1)
        # // 12-12 (QT, precision round): The fur detail search picked up collar seams on these small faces.
        if cheek:
            view[hy + y0, hx + x0] = np.clip(base, 0, 1)
            continue
        # detail strength of the fur round the eye
        dm = ndi.distance_transform_edt(~M)
        ring = good & (dm >= 2) & (dm <= 0.35 * ext + 4)
        amp = rsd(hf[y0:y1, x0:x1][ring]) if ring.any() else 0.02
        det = np.zeros((n, 3))
        for s in (True, False):
            part = side[hy, hx] == s
            if not part.any(): continue
            py, px = hy[part] + y0, hx[part] + x0; want = base[part].mean(0)
            best = None
            for ang in np.radians(np.arange(0, 360, 15)):
                for k in (1.0, 1.25, 1.55, 1.9):
                    oy, ox = int(round(np.sin(ang) * k * ext)), int(round(np.cos(ang) * k * ext))
                    sy, sx = py + oy, px + ox
                    if sy.min() < 0 or sx.min() < 0 or sy.max() >= res or sx.max() >= res: continue
                    if busy[sy, sx].any() or bg[sy, sx].mean() > 0.01: continue
                    sd = rsd(hf[sy, sx])
                    score = (np.linalg.norm(img[sy, sx].mean(0) - want) + 2.0 * edge[sy, sx].mean() + 0.01 * abs(np.log(sd / amp))
                             + 1.0 * np.std(broad[sy, sx], axis=0).mean())
                    if best is None or score < best[0]: best = (score, sy, sx)
            if best is None:
                print(f'  lid detail: no clean fur patch for the {"upper" if s else "lower"} part', flush=True); continue
            src = hf[best[1], best[2]]
            sd = rsd(src)
            det[part] = np.clip(src, -2.0 * sd, 2.0 * sd) * np.clip(amp / sd, 0.5, 1.8)
            if os.environ.get('BLINK_DEBUG'):
                print(f'  lid detail {"upper" if s else "lower"}: {part.sum()} px, offset {best[1][0] - py[0]},{best[2][0] - px[0]}, '
                      f'score {best[0]:.3f}, ring {amp:.4f}, source {sd:.4f}', flush=True)
        view[hy + y0, hx + x0] = np.clip(base + det, 0, 1)
    return view


# // 12-12 (QT, precision round): Reuse the frozen hero's painted lid and lash tip, mirrored at the outer corner. 建议
def resident_lash():
    path, = glob.glob(f'{REPO}/unity/Assets/Art/Characters/H01_hero/Textures/tripo*_eyes_closed.jpg')
    with Image.open(path) as hero:
        hero.draft('RGB', (2048, 2048))
        ref = np.asarray(hero.crop((935, 1520, 1055, 1590)).rotate(180), np.float32)
    return np.clip((217 - ref[..., 0]) / 132, 0, 1), ref[35, 62] / 255


# // 12-12 (QT, precision round): Keep each lash on a single surface. Ali's iris is well in front of the white backing. 建议
def sample_lash(lash, x, y, cx, top, r, res, width):
    u = 56 + np.sign(cx - res/2) * (x - cx) * 41 / (r * width)
    v = 23 + (y - top) * 30 / (r * max(.88, width))
    return ndi.map_coordinates(lash, [v, u], order=1)


# // 12-12 (QT, precision round): Recompress only touched 8x8 blocks of the H1 4:4:4 JPEG. Keep the original resolution, frames and cloth. 建议
def resident_jpeg(path, dst, pixels, mask):
    from scipy.fft import dctn, idctn
    import tempfile
    sys.path.insert(0, f'{REPO}/art/raw/tools')
    import jpeglib
    tempfile.tempdir = f'{REPO}/art/raw/g5c_check'
    jpeg = jpeglib.read_dct(path)
    assert jpeg.Y.shape == jpeg.Cb.shape == jpeg.Cr.shape == (512, 512, 8, 8)
    by, bx = np.nonzero(mask.reshape(512, 4, 512, 4).any((1, 3)))
    y = by[:, None, None]*8 + np.arange(8)[None, :, None]
    x = bx[:, None, None]*8 + np.arange(8)[None, None, :]
    inside = mask[y//2, x//2]
    coords = np.broadcast_arrays(y*.5-.25, x*.5-.25)
    planes = np.asarray(Image.fromarray(pixels).convert('YCbCr'))
    for c, band in enumerate((jpeg.Y, jpeg.Cb, jpeg.Cr)):
        qt = jpeg.qt[jpeg.quant_tbl_no[c]].astype(np.float32)
        old = idctn(band[by, bx]*qt, axes=(-2, -1), norm='ortho')
        new = ndi.map_coordinates(planes[..., c], coords, order=1, mode='nearest', output=np.float32) - 128
        block = np.where(inside, new, old)
        band[by, bx] = np.rint(dctn(block, axes=(-2, -1), norm='ortho')/qt)
    jpeg.write_dct(dst)
    print('  JPEG blocks:', len(bx), flush=True)


def make(name, spec):
    # // 12-12 (QT, precision round): Keep resident inputs and proof files in the checked-out tree, even when explicitly named.
    resident = '_npc_' in name
    d = f'{REPO}/art/raw/g5c_check/{name}' if resident else f'{WORK}/{name}'
    side = spec['side']
    face = json.load(open(f'{d}/face.json'))
    img = np.asarray(Image.open(f'{d}/face_{side}.png').convert('RGB'), np.float32) / 255
    if spec.get('already_closed'):
        # // 12-12 (QT, precision round): Show the existing smiling lashes in the proof without creating a redundant texture. 建议
        marked = img.copy()
        y, x = np.ogrid[:len(img), :len(img)]
        for cx, cy, r in spec['eyes']:
            lid = ((x-cx)**2 + (y-cy)**2 < (r+6)**2) & (img[..., 0] < .52)
            marked[lid & ~ndi.binary_erosion(lid)] = (0, .8, 1)
        sheet = np.concatenate([tile[150:250, 279:489] for tile in (marked, img, img)], 1)
        Image.fromarray((sheet * 255).astype(np.uint8)).resize((1890, 300), Image.NEAREST).save(f'{d}/blink_check.png')
        print(name, spec['frozen'])
        return
    res = img.shape[0]
    texpath = next(p for p in glob.glob(f'{REPO}/unity/Assets/Art/Characters/{name}/Textures/*.jpg') if '_eyes_closed' not in p)
    # // 12-12 (QT, precision round): Decode at the Android import size to bound the distance transform's peak memory. 建议
    with Image.open(texpath) as src:
        if resident: src.draft('RGB', (2048, 2048))
        tex = np.asarray(src.convert('RGB'), np.float32) / 255
    H, W = tex.shape[:2]
    mesh = np.load(f'{d}/mesh.npz'); P, UV = mesh['P'], mesh['UV']
    sx, sy, dz = project(P, face, side)

    eyes = []
    for cx, cy, r in spec['eyes']:
        m, ref = segment(img, cx, cy, r, spec.get('thresh', 0.2), spec.get('maxr', 1.35))
        grow = spec.get('grow', 3)
        # the lid line follows the eye itself; the hole also takes the lashes and the outline round it
        pts, thick = lid_curve(ndi.binary_dilation(m, iterations=grow), spec.get('sag', 0.2), spec.get('drop', 0.08), spec.get('width', 1.0))
        # halo: painted eyes sit in a soft socket shadow; fixing the lid colour to it made a darker disc (acorn)
        m = ndi.binary_dilation(extend_marks(img, m, ref, cx, cy, r, spec.get('lashr', 1.7)), iterations=grow + spec.get('halo', 3))
        # // 12-12 (QT, precision round): Include lower iris reflections that resemble skin, stopping inside Lumi's rims. 建议
        if resident:
            y, x = np.ogrid[:res, :res]
            # // 12-12 (QT, precision round): Ali's white inner socket extends past the visible iris when viewed from above. 建议
            radius = r + 1 + spec.get('lower_pad', 0) * (y >= cy)
            m |= (x+.5-cx)**2 + (y+.5-cy)**2 < radius**2
            if 'lens' in spec:
                lx, ly, lr = spec['lens'][len(eyes)]
                m &= (x+.5-lx)**2 + (y+.5-ly)**2 <= lr**2
            m = ndi.binary_fill_holes(m)
        eyes.append((m, pts, thick, (cx, cy, r)))

    # triangles under the eyes (generous box), front-most surface per screen pixel
    boxes = [(cx - 2.2 * r, cy - 2.2 * r, cx + 2.2 * r, cy + 2.2 * r) for cx, cy, r in spec['eyes']]
    smin = np.stack([sx.min(1), sy.min(1)], 1); smax = np.stack([sx.max(1), sy.max(1)], 1)
    sel = np.zeros(len(P), bool)
    for x0, y0, x1, y1 in boxes: sel |= (smax[:, 0] >= x0) & (smin[:, 0] <= x1) & (smax[:, 1] >= y0) & (smin[:, 1] <= y1)
    # // 12-12 (QT, precision round): Exclude foreground triangles (fringe, frames and the separate lens glints) before padding.
    if 'front_limit' in spec: sel &= P[..., 1].min(1) > spec['front_limit']
    zbuf = np.full((res, res), np.inf, np.float32)
    for i in np.nonzero(sel)[0]:
        rr = raster(np.stack([sx[i], sy[i]], 1), res, res)
        if rr is None: continue
        ix, iy, w = rr
        np.minimum.at(zbuf, (iy, ix), w @ dz[i])

    # texture pixels of those triangles that are visible in the front view → where they land in the front view
    TX, TY, SX, SY, ST = [], [], [], [], []
    tri_tex = []   # every texel of each triangle under the eyes, visible or not (for the rim pass below)
    for i in np.nonzero(sel)[0]:
        tri = np.stack([UV[i, :, 0] * W, (1 - UV[i, :, 1]) * H], 1)
        rr = raster(tri, W, H)
        if rr is None: continue
        ix, iy, w = rr
        tri_tex.append((ix, iy))
        px, py, pz = w @ sx[i], w @ sy[i], w @ dz[i]
        ok = (px >= 0) & (px < res) & (py >= 0) & (py < res)
        ix, iy, px, py, pz = ix[ok], iy[ok], px[ok], py[ok], pz[ok]
        # 12-05: 0.3 % of the view left out the socket walls round sculpted eyes (seen edge-on from the front, at a slant
        # in play), which kept a thin iris / outline ring round the closed lid; 2.5 % takes them in and still leaves the
        # back of the head (tens of % deeper) alone. Only texels that land in the eye hole change anyway.
        zf = zbuf[py.astype(int), px.astype(int)]; size = face["views"][side]["size"]
        vis = pz <= zf + spec.get('depth', 0.025) * size
        TX.append(ix[vis]); TY.append(iy[vis]); SX.append(px[vis]); SY.append(py[vis])
        ST.append((pz <= zf + 0.003 * size)[vis])   # the surface itself, as seen from the front (the lid line goes only there)
    TX, TY, SX, SY, ST = (np.concatenate(a) for a in (TX, TY, SX, SY, ST))

    print(name, f'{sel.sum()} triangles under the eyes, {len(TX)} texels mapped', flush=True)
    # the closed eye is painted in the front view, where the real fur is round the eye (in the texture an eye is often a
    # piece of its own with only a dark border round it): fill the eye from its surroundings there, then copy onto the
    # texture pixel by pixel. The lid line is measured per texture pixel so it stays crisp at texture resolution.
    hole_s = np.zeros((res, res), bool)
    for m, *_ in eyes: hole_s |= m
    # // 12-12 (QT, precision round): Use cheek sampling only on the resident atlases.
    view = fill_lid(img, hole_s, eyes, below_only=spec.get('lid') == 'below', cheek=resident)
    soft = np.clip(ndi.gaussian_filter(hole_s.astype(np.float32), 0.8) * 1.3, 0, 1)
    cov_t = ndi.map_coordinates(soft, [SY - 0.5, SX - 0.5], order=1)
    near = cov_t > 0.01
    for m, pts, thick, _ in eyes:
        c0 = pts.mean(0); near |= np.hypot(SX - c0[0], SY - c0[1]) < np.ptp(pts[:, 0]) * 0.7
    TX, TY, SX, SY, ST, cov_t = TX[near], TY[near], SX[near], SY[near], ST[near], cov_t[near]
    lin_t = np.zeros(len(TX), np.float32)
    # // 12-12 (QT, precision round): Fit the original lash to each socket before the existing UV and mip padding steps. 建议
    if resident: lash, ink = resident_lash()
    for m, pts, thick, (cx, cy, r) in eyes:
        if resident:
            lin_t = np.maximum(lin_t, sample_lash(lash, SX, SY, cx, pts[0, 1], r, res, spec.get('width', 1)))
        else:
            lin_t = np.maximum(lin_t, np.clip((thick / 2 - dist_to_polyline(SX, SY, pts)) / 0.9 + 0.5, 0, 1))
    lin_t *= ST   # socket walls near the line's ends would draw stray dark stubs at a slant
    k = (cov_t > 0.01) | (lin_t > 0)
    if not k.any(): raise SystemExit(f'{name}: the eyes map to no texture pixels')
    tx, ty, sxk, syk, cov_t, lin_t = TX[k], TY[k], SX[k], SY[k], cov_t[k], lin_t[k]
    fillc = np.stack([ndi.map_coordinates(view[..., c], [syk - 0.5, sxk - 0.5], order=1) for c in range(3)], 1)
    dark = tex[ty[cov_t > 0.5], tx[cov_t > 0.5]]
    dark = dark[np.argsort(dark.sum(1))[:max(1, len(dark) // 12)]].mean(0)   # the eye's own darkest colour
    # // 12-12 (QT, precision round): Match the hero's cocoa ink exactly for the townsfolk.
    col = ink if resident else 0.5 * LID + 0.5 * dark
    out = tex.copy()
    cur = out[ty, tx] * (1 - cov_t[:, None]) + fillc * cov_t[:, None]
    out[ty, tx] = cur * (1 - lin_t[:, None]) + col * lin_t[:, None]
    changed = np.zeros((H, W), bool); changed[ty, tx] = True
    # 11-29 (hedgehog): texels that fall between the 768 px depth-buffer pixels can fail the visibility test and keep the
    # open eye, leaving a grid of dark dots in the closed lid; enclosed unchanged texels copy their nearest changed neighbour
    holes = ndi.binary_closing(changed, iterations=2) & ~changed
    if holes.any():
        _, (iy, ix) = ndi.distance_transform_edt(~changed, return_indices=True)
        out[holes] = out[iy[holes], ix[holes]]
        changed |= holes
    # 12-05: where the painted eye curves into its socket the front view sees the surface edge-on, so a few texels of the
    # eye's own triangles were never reached and kept a thin iris / outline coloured rim round the closed lid. In
    # triangles that are at least half changed, the rest take their nearest changed neighbour.
    rim = np.zeros((H, W), bool)
    for ix, iy in tri_tex:
        c = changed[iy, ix]
        if c.mean() >= 0.5: rim[iy[~c], ix[~c]] = True
    if rim.any():
        ry, rx = np.nonzero(rim)
        y0, y1, x0, x1 = max(ry.min() - 8, 0), min(ry.max() + 9, H), max(rx.min() - 8, 0), min(rx.max() + 9, W)
        _, (iy, ix) = ndi.distance_transform_edt(~changed[y0:y1, x0:x1], return_indices=True)
        reg = out[y0:y1, x0:x1]; rr = rim[y0:y1, x0:x1]; reg[rr] = reg[iy[rr], ix[rr]]
        changed |= rim
        print(f'  rim: {len(ry)} texels of mostly-changed triangles filled', flush=True)
    padded = np.zeros((H, W), bool)
    lab, n = ndi.label(ndi.distance_transform_edt(~changed) <= PAD + 1)
    tmin = np.stack([UV[:, :, 0].min(1) * W, (1 - UV[:, :, 1].max(1)) * H], 1); tmax = np.stack([UV[:, :, 0].max(1) * W, (1 - UV[:, :, 1].min(1)) * H], 1)
    for sl in ndi.find_objects(lab):
        # a margin of PAD more, so a padding texel that is closer to another piece of texture sees that piece
        y0, y1, x0, x1 = max(sl[0].start - PAD, 0), min(sl[0].stop + PAD, H), max(sl[1].start - PAD, 0), min(sl[1].stop + PAD, W)
        inside = np.zeros((y1 - y0, x1 - x0), bool)
        for i in np.nonzero((tmax[:, 0] >= x0) & (tmin[:, 0] <= x1) & (tmax[:, 1] >= y0) & (tmin[:, 1] <= y1))[0]:
            rr = raster(np.stack([UV[i, :, 0] * W, (1 - UV[i, :, 1]) * H], 1), W, H)
            if rr is None: continue
            ix, iy, _ = rr; ok = (ix >= x0) & (ix < x1) & (iy >= y0) & (iy < y1)
            inside[iy[ok] - y0, ix[ok] - x0] = True
        ch = changed[y0:y1, x0:x1]
        # padding (under no triangle) within PAD of the change whose nearest texel of any piece is a changed one: the
        # changed piece's own margin, which filtering and the smaller mips read (the toon shader's brush term samples
        # 1.5 mips up, ~16-45 texels across; 12-05: with a 12 px margin the open eye's colour came back as a thin ring)
        _, (iy, ix) = ndi.distance_transform_edt(~(inside | ch), return_indices=True)
        pad = (ndi.distance_transform_edt(~ch) <= PAD) & ~inside & ~ch & ch[iy, ix]
        if pad.any():
            reg = out[y0:y1, x0:x1]; reg[pad] = reg[iy[pad], ix[pad]]
            # // 12-12 (QT, precision round): Include the mip apron when selecting blocks for lossless copy.
            if resident or os.environ.get('BLINK_DEBUG'): padded[y0:y1, x0:x1] |= pad

    if os.environ.get('BLINK_DEBUG'):
        dbg = np.zeros((H, W, 3), np.uint8); dbg[changed] = (255, 255, 255); dbg[padded] = (255, 0, 0)
        Image.fromarray(dbg).save(f'{d}/changed_debug.png')
    dst = texpath[:-4] + '_eyes_closed.jpg'
    if os.environ.get('BLINK_OUT'):   # preview somewhere else instead of the repo texture
        os.makedirs(os.environ['BLINK_OUT'], exist_ok=True); dst = os.path.join(os.environ['BLINK_OUT'], os.path.basename(dst))
    # // 12-12 (QT, precision round): Inspect the decoded result at phone resolution after merging the original JPEG blocks. 建议
    pixels = (np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8)
    if resident:
        del out, tex
        resident_jpeg(texpath, dst, pixels, changed | padded)
        with Image.open(dst) as closed_image:
            closed_image.draft('RGB', (W, H))
            out = np.asarray(closed_image, np.float32) / 255
    else:
        Image.fromarray(pixels).save(dst, quality=92)

    # check sheet: front view with the eye outline + lid line, then open and closed
    xs = [e[3][0] for e in eyes]; ys = [e[3][1] for e in eyes]; rmax = max(e[3][2] for e in eyes)
    cx0, cx1 = int(max(min(xs) - 3 * rmax, 0)), int(min(max(xs) + 3 * rmax, res))
    cy0, cy1 = int(max(min(ys) - 2.5 * rmax, 0)), int(min(max(ys) + 2.5 * rmax, res))
    marked = img.copy()
    # // 12-12 (QT, precision round): Mark the actual sampled eyelash instead of the approximate guide arc. 建议
    for m, pts, thick, (cx, cy, r) in eyes:
        edge = m & ~ndi.binary_erosion(m); marked[edge] = (0, 0.8, 1)
        if resident:
            sy0, sx0 = np.nonzero(m)
            line = sample_lash(lash, sx0+.5, sy0+.5, cx, pts[0, 1], r, res, spec.get('width', 1)) >= .5
            marked[sy0[line], sx0[line]] = (1, 0, .6)
            continue
        for x, y in pts.astype(int): marked[np.clip(y, 0, res - 1), np.clip(x, 0, res - 1)] = (1, 0, 0.6)
    # closed: a proper front render of the new texture (front-most triangle per pixel, its UV, bilinear), so seams and
    # walls show as they will, not just the texels that were mapped
    zr = np.full((res, res), np.inf, np.float32); uvr = np.zeros((res, res, 2), np.float32)
    inbox = (smax[:, 0] >= cx0) & (smin[:, 0] <= cx1) & (smax[:, 1] >= cy0) & (smin[:, 1] <= cy1)
    for i in np.nonzero(inbox)[0]:
        rr = raster(np.stack([sx[i], sy[i]], 1), res, res)
        if rr is None: continue
        ix, iy, w = rr; z = w @ dz[i]; uv = w @ UV[i]
        o = np.lexsort((z, iy * res + ix)); ix, iy, z, uv = ix[o], iy[o], z[o], uv[o]
        first = np.r_[True, (iy[1:] != iy[:-1]) | (ix[1:] != ix[:-1])]
        ix, iy, z, uv = ix[first], iy[first], z[first], uv[first]
        nearer = z < zr[iy, ix]; zr[iy[nearer], ix[nearer]] = z[nearer]; uvr[iy[nearer], ix[nearer]] = uv[nearer]
    hit = np.isfinite(zr)
    closed = img.copy()
    cu, cv = uvr[hit, 0] * W - 0.5, (1 - uvr[hit, 1]) * H - 0.5
    closed[hit] = np.stack([ndi.map_coordinates(out[..., c], [cv, cu], order=1, mode='nearest') for c in range(3)], 1)
    tiles = [a[cy0:cy1, cx0:cx1] for a in (marked, img, closed)]
    sheet = np.concatenate(tiles, 1)
    scale = max(1, int(360 / sheet.shape[0]))
    Image.fromarray((sheet * 255).astype(np.uint8)).resize((sheet.shape[1] * scale, sheet.shape[0] * scale), Image.NEAREST).save(os.path.join(os.environ.get('BLINK_OUT') or d, f'{name}_blink_check.png' if os.environ.get('BLINK_OUT') else 'blink_check.png'))
    print('BLINK', name, os.path.basename(dst), f'{len(TX)} mapped texels')


if __name__ == '__main__':
    cfg = json.load(open(f'{HERE}/eyes.json', encoding='utf-8'))
    for name in sys.argv[1:] or [k for k in cfg if not k.startswith('_') and not cfg[k].get('frozen')]:
        make(name, cfg[name])
