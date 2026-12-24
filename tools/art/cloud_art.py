# 12-23 (Claude, owner: "主界面暖云和主界面动画以及主界面图噪点实在太多了"): the clouds of the title, the first flight, the story and the evolution.
# A cloud is one body: a few big domes run into each other, their skin swells in billows of three sizes (rounded cells with creases between them, bent
# by a slow swirl so that none is a ball), crisp on the sunny side, loose at the foot. Light is sent through that body from above and a little from the
# left, and every pixel looks through the whole depth. So the shading is that of a real cloud, soft at the rim and without a grain: nothing here is
# random per pixel, no brush, no film. (The first version was a heap of balls. Large on the screen it read as popcorn.)
#   r  light of the sun (0 shade .. 1 full)    g  light of the open sky    b  how thin the cloud is there (light from behind shines through)    a  cover
# The colours are the engine's business (Resources/Shaders/SoftCloudCard): one sheet serves morning, dusk and the grey violet mist.
#   python -B tools/art/cloud_art.py <out.png> [--look picture.jpg] [--part n,n] [--half]
# Sheet 2048 x 2048: two rows of heaps (1024 x 640), one row of banks (1024 x 256), four round puffs (512 x 512). SoftCloud.cs holds the same table.
import math, os, sys, tempfile
import numpy as np
os.environ.setdefault('NUMBA_CACHE_DIR', os.path.join(tempfile.gettempdir(), 'lingmu-numba'))      # compiled once, kept out of the project
from numba import njit, prange
from PIL import Image, ImageFilter
from scipy.ndimage import gaussian_filter, label

CELLS = [('heap', 0, 0, 1024, 640, 0), ('heap', 1024, 0, 1024, 640, 1), ('heap', 0, 640, 1024, 640, 2), ('heap', 1024, 640, 1024, 640, 3),
         ('bank', 0, 1280, 1024, 256, 0), ('bank', 1024, 1280, 1024, 256, 1),
         ('puff', 0, 1536, 512, 512, 0), ('puff', 512, 1536, 512, 512, 1), ('puff', 1024, 1536, 512, 512, 2), ('puff', 1536, 1536, 512, 512, 3)]

# Domes: x, y (from the foot of the picture), z (away from the viewer), radius, and how flat (height / width). One unit is half the picture's width.
HEAPS = [
    # a tall head left of the middle, a long shoulder to the right
    [(-.16, .52, .06, .33, 1), (-.02, .83, .10, .235, 1), (-.52, .30, -.02, .255, .92), (.34, .36, .00, .285, .90), (.66, .23, .04, .185, .85), (-.80, .20, .06, .135, .8), (.10, .22, -.16, .25, .75), (-.28, .18, -.15, .20, .7), (.86, .17, .02, .10, .8)],
    # broad and calm, two heads of nearly one height
    [(-.36, .43, .04, .31, .95), (.24, .50, .08, .335, .95), (-.06, .30, -.12, .29, .8), (.62, .28, .00, .225, .88), (-.70, .24, .02, .195, .88), (.42, .20, -.17, .185, .7), (-.42, .17, -.17, .17, .7), (.86, .18, .05, .105, .8), (.36, .77, .14, .165, 1)],
    # leaning: climbs to the right
    [(.30, .56, .05, .315, 1), (.44, .85, .09, .20, 1), (-.10, .40, .00, .285, .92), (-.46, .27, .02, .22, .86), (.68, .33, .02, .225, .92), (-.76, .19, .05, .145, .8), (.14, .20, -.17, .23, .7), (.52, .18, -.15, .18, .7), (.88, .18, .02, .09, .8)],
    # low, one round dome in the middle
    [(.02, .44, .05, .36, .95), (-.18, .70, .12, .20, 1), (-.48, .28, .00, .235, .88), (.50, .29, .02, .245, .88), (.77, .19, .05, .145, .8), (-.77, .18, .03, .14, .8), (-.14, .19, -.18, .21, .7), (.26, .18, -.17, .20, .7), (.20, .75, .16, .15, 1)]]
BANKS = [
    [(-.74, .13, .02, .115, .85), (-.52, .19, .00, .175, .85), (-.22, .15, .03, .135, .80), (.04, .22, .02, .200, .85), (.34, .15, .00, .150, .80), (.57, .18, .03, .155, .88), (.80, .11, .01, .095, .80), (-.36, .10, -.08, .13, .6), (.18, .10, -.09, .15, .55), (.68, .09, -.06, .11, .6), (-.86, .09, .00, .07, .8)],
    [(-.80, .11, .02, .090, .80), (-.60, .15, .02, .130, .85), (-.34, .21, .01, .190, .86), (-.04, .14, .03, .140, .78), (.22, .16, .01, .150, .82), (.46, .23, .02, .185, .90), (.72, .14, .02, .125, .82), (-.16, .09, -.08, .14, .55), (.30, .09, -.09, .15, .55), (-.50, .09, -.08, .12, .6), (.87, .09, .00, .065, .8)]]
PUFFS = [
    [(.00, .98, .06, .50, .95), (-.46, .92, .00, .34, .95), (.48, .98, .02, .33, .95), (.20, 1.36, .06, .31, 1), (-.24, 1.32, .08, .30, 1), (.24, .62, -.06, .31, .9), (-.22, .60, -.10, .30, .9)],
    [(-.04, 1.00, .06, .50, .95), (.44, 1.14, .02, .33, 1), (-.48, 1.06, .02, .32, .95), (.34, .70, -.08, .34, .9), (-.28, .66, -.04, .32, .9), (-.10, 1.40, .08, .29, 1), (.02, .82, -.24, .30, .9)],
    [(.04, .98, .05, .52, .92), (-.40, 1.20, .03, .33, 1), (.50, .92, .00, .31, .95), (-.46, .80, -.02, .32, .92), (.28, 1.32, .08, .31, 1), (.10, .60, -.08, .32, .9), (-.04, 1.42, .10, .24, 1)],
    [(-.02, 1.00, .05, .50, .95), (.42, .80, -.02, .35, .92), (-.46, .90, .00, .34, .95), (-.16, 1.38, .10, .30, 1), (.44, 1.22, .05, .30, 1), (-.12, .62, -.10, .31, .9), (.16, 1.12, -.20, .30, .95)]]
# cells of the billows per unit and how far they swell; the loose foot; how much the light loses on its way
STYLE = {'heap': ((3.9, 8.6, 19.0), (.135, .064, .017), .060), 'bank': ((6.8, 14.0, 30.0), (.078, .036, .010), .045), 'puff': ((3.0, 6.4, 14.0), (.175, .082, .020), .0)}


@njit(fastmath=True, inline='always')
def hash3(i, j, k, s):
    h = (i * 73856093) ^ (j * 19349663) ^ (k * 83492791) ^ (s * 2654435761 & 0xffffffff); h &= 0xffffffff
    h = ((h ^ (h >> 15)) * 2246822519) & 0xffffffff; h = ((h ^ (h >> 13)) * 3266489917) & 0xffffffff; h ^= h >> 16
    return (h & 1023) / 1023.0, ((h >> 10) & 1023) / 1023.0, ((h >> 20) & 1023) / 1023.0


NEAR = np.array(sorted(((i, j, k) for i in (-1, 0, 1) for j in (-1, 0, 1) for k in (-1, 0, 1)), key=lambda c: sum(map(abs, c))), np.int64)      # the own cell first


@njit(fastmath=True)
def cell(x, y, z, s):
    # 1 on the crown of a billow, 0 in the crease; two neighbours melt a little so that the crease is a valley, not a cut
    i0, j0, k0 = int(math.floor(x)), int(math.floor(y)), int(math.floor(z)); f, g, h = x - i0, y - j0, z - k0; a = 9.0; b = 9.0
    for n in range(27):
        i, j, k = NEAR[n, 0], NEAR[n, 1], NEAR[n, 2]
        ex = (1.12 - f if i > 0 else f + .12 if i < 0 else 0.0); ey = (1.12 - g if j > 0 else g + .12 if j < 0 else 0.0); ez = (1.12 - h if k > 0 else h + .12 if k < 0 else 0.0)
        if ex * ex + ey * ey + ez * ez >= b: continue
        u, v, w = hash3(i0 + i, j0 + j, k0 + k, s); dx, dy, dz = i + .12 + .76 * u - f, j + .12 + .76 * v - g, k + .12 + .76 * w - h; q = dx * dx + dy * dy + dz * dz
        if q < a: b = a; a = q
        elif q < b: b = q
    a = math.sqrt(a); b = math.sqrt(b); h = max(.22 - (b - a), 0.0) / .22; a -= h * h * .055
    return max(0.0, 1 - a * a * 1.15)


@njit(fastmath=True)
def swirl(x, y, z, s):
    # three slow, smooth numbers in -1..1
    i, j, k = int(math.floor(x)), int(math.floor(y)), int(math.floor(z)); f, g, h = x - i, y - j, z - k; f = f * f * (3 - 2 * f); g = g * g * (3 - 2 * g); h = h * h * (3 - 2 * h); p = 0.0; q = 0.0; r = 0.0
    for a in range(2):
        for b in range(2):
            for d in range(2):
                m = (f if a else 1 - f) * (g if b else 1 - g) * (h if d else 1 - h); u, v, w = hash3(i + a, j + b, k + d, s); p += m * u; q += m * v; r += m * w
    return 2 * p - 1, 2 * q - 1, 2 * r - 1


@njit(fastmath=True)
def outside(b, fr, am, s, x, y, z, melt):
    # distance to the skin, negative inside; good enough near it
    d = 9.0; reach = am[0] + am[1] + am[2]
    for i in range(b.shape[0]):
        dx, dy, dz = x - b[i, 0], (y - b[i, 1]) / b[i, 4], z - b[i, 2]; q = math.sqrt(dx * dx + dy * dy + dz * dz) - b[i, 3]; d = min(d, q)
    if d > reach + .12: return d - reach - .08                        # far from it, and deep in it, the skin does not matter
    if d < -.24: return d
    wx, wy, wz = swirl(x * 2.3, y * 2.3, z * 2.3, s); px = x + .055 * wx; py = y + .040 * wy; pz = z + .055 * wz
    d = 9.0
    for i in range(b.shape[0]):
        dx, dy, dz = px - b[i, 0], (py - b[i, 1]) / b[i, 4], pz - b[i, 2]; q = math.sqrt(dx * dx + dy * dy + dz * dz) - b[i, 3]
        h = max(melt - abs(q - d), 0.0) / melt; d = min(d, q) - h * h * melt * .25
    if d > reach + .03: return d - reach
    if d < -.16: return d
    big = cell(px * fr[0], py * fr[0], pz * fr[0], s + 1)
    wx, wy, wz = swirl(px * 7, py * 7, pz * 7, s + 5); qx = px + .020 * wx; qy = py + .020 * wy
    mid = cell(qx * fr[1], qy * fr[1], pz * fr[1], s + 2); low = cell(qx * fr[2], qy * fr[2], pz * fr[2], s + 3)
    # small billows sit on the crowns of the big ones, creases stay quiet
    return d + .35 * am[0] - am[0] * big - am[1] * mid * (.35 + .65 * big) - am[2] * low * (.3 + .7 * mid)


@njit(fastmath=True, inline='always')
def fill(d, y, foot, loose, x, z, s):
    # crisp above, loose towards the foot
    if loose <= 0: edge = .020; f = 1.0
    else:
        t = min(1.0, max(0.0, (y - foot) / (loose * 4.5))); edge = .016 + .075 * (1 - t) * (1 - t)
        f = min(1.0, max(0.0, (y - foot - loose * (.45 + .45 * swirl(x * 5.5, y * 3, z * 5.5, s + 9)[0])) / (loose * 1.7))); f = f * f * (3 - 2 * f)
    t = min(1.0, max(0.0, -d / edge)); return f * t * t * (3 - 2 * t)


@njit(parallel=True, fastmath=True)
def volume(b, fr, am, s, lo, step, nx, ny, nz, foot, loose, melt):
    v = np.zeros((nz, ny, nx), np.float32)
    for iz in prange(nz):
        z = lo[2] + (iz + .5) * step
        for iy in range(ny):
            y = lo[1] + (iy + .5) * step
            if loose > 0 and y < foot: continue
            for ix in range(nx):
                x = lo[0] + (ix + .5) * step; d = outside(b, fr, am, s, x, y, z, melt)
                if d < 0: v[iz, iy, ix] = fill(d, y, foot, loose, x, z, s)
    return v


@njit(fastmath=True, inline='always')
def tri(v, x, y, z):
    nz, ny, nx = v.shape
    x = min(max(x, 0.0), nx - 1.001); y = min(max(y, 0.0), ny - 1.001); z = min(max(z, 0.0), nz - 1.001)
    i, j, k = int(x), int(y), int(z); f, g, h = x - i, y - j, z - k
    a = (v[k, j, i] * (1 - f) + v[k, j, i + 1] * f) * (1 - g) + (v[k, j + 1, i] * (1 - f) + v[k, j + 1, i + 1] * f) * g
    c = (v[k + 1, j, i] * (1 - f) + v[k + 1, j, i + 1] * f) * (1 - g) + (v[k + 1, j + 1, i] * (1 - f) + v[k + 1, j + 1, i + 1] * f) * g
    return a * (1 - h) + c * h


@njit(parallel=True, fastmath=True)
def depth_to(v, step, lx, ly, lz):
    # how much cloud lies between a place and the light, layer by layer from above (ly must lead)
    nz, ny, nx = v.shape; t = np.zeros_like(v); sx, sz, long = lx / ly, lz / ly, step * math.sqrt(lx * lx + ly * ly + lz * lz) / ly
    for iy in range(ny - 2, -1, -1):
        for iz in prange(nz):
            for ix in range(nx):
                x, z = ix + sx, iz + sz
                if x < 0 or z < 0 or x > nx - 1.01 or z > nz - 1.01: continue
                i, k = int(x), int(z); f, h = x - i, z - k; p, q, r, w = (1 - f) * (1 - h), f * (1 - h), (1 - f) * h, f * h
                t[iz, iy, ix] = p * t[k, iy + 1, i] + q * t[k, iy + 1, i + 1] + r * t[k + 1, iy + 1, i] + w * t[k + 1, iy + 1, i + 1] \
                    + (p * v[k, iy + 1, i] + q * v[k, iy + 1, i + 1] + r * v[k + 1, iy + 1, i] + w * v[k + 1, iy + 1, i + 1]) * long
    return t


@njit(parallel=True, fastmath=True)
def look(b, fr, am, s, sun, sky, lo, step, w, h, foot, loose, melt, thick, dim):
    out = np.zeros((h, w, 4), np.float32); z0 = lo[2]; z1 = z0 + sun.shape[0] * step; fine = .0055
    for py in prange(h):
        y = (h - py - .5) * 2 / w
        if loose > 0 and y < foot: continue
        for px in range(w):
            x = (px + .5) * 2 / w - 1; left = 1.0; a0 = 0.0; g0 = 0.0; deep = 0.0; z = z0
            while z < z1:
                d = outside(b, fr, am, s, x, y, z, melt)
                if d > 0: z += max(fine, d * .62); continue
                go = fine if left > .02 else min(.03, max(fine, -d * .5)); c = fill(d, y, foot, loose, x, z, s); deep += c * go
                if left > .004 and c > 0:
                    a = 1 - math.exp(-c * thick * go); u, v, q = (x - lo[0]) / step - .5, (y - lo[1]) / step - .5, (z - z0) / step - .5; ts, tk = tri(sun, u, v, q), tri(sky, u, v, q)
                    a0 += left * a * (.62 * math.exp(-ts * 26 * dim) + .38 * math.exp(-ts * 6.5 * dim)); g0 += left * a * (.5 * math.exp(-tk * 9 * dim) + .5 * math.exp(-tk * 2.2 * dim)); left *= 1 - a
                z += go
            c = 1 - left
            if c <= .002: continue
            out[py, px, 0] = a0 / c; out[py, px, 1] = g0 / c; out[py, px, 2] = math.exp(-deep * 6.5); out[py, px, 3] = c
    return out


def cloud(kind, w, h, n):
    b = np.array({'heap': HEAPS, 'bank': BANKS, 'puff': PUFFS}[kind][n], np.float64); fr, am, loose = STYLE[kind]; fr, am = np.array(fr), np.array(am); high = 2 * h / w; swell = am.sum() * .72 + .03
    # fit: nothing may touch the edge of its cell
    lo, hi = np.r_[(b[:, 0] - b[:, 3]).min(), (b[:, 1] - b[:, 3] * b[:, 4]).min()] - swell, np.r_[(b[:, 0] + b[:, 3]).max(), (b[:, 1] + b[:, 3] * b[:, 4]).max()] + swell
    foot = .035 if kind != 'puff' else -9.0
    k = min(1.95 / (hi[0] - lo[0]), (high - .03) / (hi[1] - lo[1] if kind == 'puff' else hi[1])); mid = (lo + hi) / 2
    b[:, 0] = (b[:, 0] - mid[0]) * k; b[:, 1] = (b[:, 1] - mid[1]) * k + high / 2 if kind == 'puff' else b[:, 1] * k; b[:, 2] *= k; b[:, 3] *= k; am = am * k; fr = fr / k; swell *= k; melt = .11 * k * (1 if kind != 'bank' else .7)
    r = b[:, 3]; lo = np.array([-1.0, max(0.0, (b[:, 1] - r * b[:, 4]).min() - swell), (b[:, 2] - r).min() - swell]); hi = np.array([1.0, min(high, (b[:, 1] + r * b[:, 4]).max() + swell), (b[:, 2] + r).max() + swell])
    step = 2 / (150 if HALF else 230); nx, ny, nz = [int(math.ceil(v / step)) + 1 for v in hi - lo]; seed = {'heap': 11, 'bank': 41, 'puff': 71}[kind] + 6 * n
    v = volume(b, fr, am, seed, lo, step, nx, ny, nz, foot, loose, melt); sun = depth_to(v, step, -.62, 1.0, -.16); sky = depth_to(v, step, .10, 1.0, -.30)
    return look(b, fr, am, seed, sun, sky, lo, step, w // HALF if HALF else w, h // HALF if HALF else h, foot, loose, melt, 62.0, {'heap': 1.0, 'bank': 2.1, 'puff': .62}[kind])


def smooth(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def whole(c):
    # crumbs that broke off the skin go: only the body stays
    n, count = label(c[..., 3] > .10)
    if count > 1:
        size = np.bincount(n.ravel()); size[0] = 0; keep = n == size.argmax(); near = gaussian_filter(keep.astype(np.float32), 4) > .02; c[~near] = 0
    return c


def tidy(c):
    # a painter's tones: a clear light, a clear shade, a soft turn, and still a breath of form inside the light
    a = c[..., 3]; r = .80 * smooth(.05, .62, c[..., 0]) + .20 * np.clip(c[..., 0] / .95, 0, 1); g = .8 * smooth(.12, .86, c[..., 1]) + .2 * c[..., 1]; out = np.dstack([r, g, c[..., 2], a])
    im = Image.fromarray((np.clip(np.dstack([out[..., :3] * a[..., None], a]), 0, 1) * 255).astype('uint8'), 'RGBA')
    for radius in (3, 9, 27):          # light of the nearest cloud under the clear pixels, for the smaller mip sizes
        f = np.asarray(im.filter(ImageFilter.GaussianBlur(radius)), float) / 255; ok = (a < .004) & (f[..., 3] > .02) & (out[..., :3].sum(2) == 0); out[ok, :3] = np.clip(f[ok, :3] / f[ok, 3:], 0, 1)
    return out


def calm(s):
    """12-24: small hard shadows between the heads looked like flakes of blue paint in the sea of clouds. The light is blurred inside each cloud, the deepest
    shade is lifted; the outline, the thin rim and the large volumes stay."""
    a = s[..., 3]; m = (a > .5).astype(np.float32); near = gaussian_filter(m, 3) > .001; out = s.copy(); k = s.shape[0] / 2048
    for c, floor in ((0, .30), (1, .34)):
        soft = lambda r: gaussian_filter(s[..., c] * m, r * k) / np.maximum(gaussian_filter(m, r * k), 1e-3)
        v = .22 * s[..., c] + .48 * soft(8) + .30 * soft(24); v = np.where(m > 0, v, soft(8)); out[..., c] = np.where(near, floor + (1 - floor) * np.clip(v, 0, 1), s[..., c])
    return out


HALF = 2 if '--half' in sys.argv else 0      # a quick look

if __name__ == '__main__' and '--calm' in sys.argv:      # --calm <in> <out>: only the last step, on a sheet that exists
    f, g = sys.argv[sys.argv.index('--calm') + 1:][:2]; Image.fromarray((np.clip(calm(np.asarray(Image.open(f), np.float32) / 255), 0, 1) * 255 + .5).astype('uint8'), 'RGBA').save(g, compress_level=6); sys.exit()
if __name__ == '__main__':
    part = [int(v) for v in sys.argv[sys.argv.index('--part') + 1].split(',')] if '--part' in sys.argv else None; m = HALF or 1; sheet = np.zeros((2048 // m, 2048 // m, 4), np.float32); shown = []
    for i, (kind, x, y, w, h, n) in enumerate(CELLS):
        if part is not None and i not in part: continue
        c = tidy(whole(cloud(kind, w, h, n))); sheet[y // m:(y + h) // m, x // m:(x + w) // m] = c; shown.append(c); print(kind, n, flush=True)
    sheet = calm(sheet); Image.fromarray((np.clip(sheet, 0, 1) * 255 + .5).astype('uint8'), 'RGBA').save(sys.argv[1], optimize=False, compress_level=6)
    if '--look' in sys.argv:
        s = sheet if part is None or len(part) > 1 else shown[0]; white, shade, sky = np.array([1, .985, .95]), np.array([.62, .76, .94]), np.array([.40, .69, .90])
        k = np.clip(.74 * s[..., 0] + .26 * s[..., 1], 0, 1)[..., None]; col = shade + (white - shade) * k; col += (white - col) * .45 * s[..., 2:3]
        pic = sky * (1 - s[..., 3:]) + col * s[..., 3:]; Image.fromarray((np.clip(pic, 0, 1) * 255).astype('uint8')).save(sys.argv[sys.argv.index('--look') + 1], quality=92)
