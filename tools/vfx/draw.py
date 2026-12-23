"""The drawing table for hand-drawn effects: shapes as distance fields, painted flat in a few tones like cel animation, frame by frame.
A frame holds tone (0 outline .. 1 brightest), heat (what glows) and cover (alpha); the game gives the colours (Shaders/ToonFlip).
Coordinates: x right, y up, the picture reaches from -1 to 1."""
import numpy as np
from PIL import Image

N = 512                                                             # drawn at twice the size it is kept in
_g = ((np.arange(N) + .5) / N * 2 - 1).astype(np.float32)
X, Y = np.meshgrid(_g, -_g)
LIGHT = np.array([-.52, .66, .54]); LIGHT = LIGHT / np.linalg.norm(LIGHT)


def ease(a, b, t): t = np.clip((np.asarray(t, float) - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def out(t, p=2.2): return 1 - (1 - np.clip(t, 0, 1)) ** p
def unit(v): v = np.asarray(v, float); return v / max(1e-9, np.hypot(*v))
def way(a): return np.array([np.cos(a), np.sin(a)])


_noise = {}
def noise(scale, seed=0, x=None, y=None, z=0.):
    """Smooth value noise, about -1 .. 1; `scale` cells across the picture; z moves it (a new lattice every whole step, blended)."""
    x = X if x is None else x; y = Y if y is None else y; k = int(np.floor(z)); f = z - k; f = f * f * (3 - 2 * f); total = 0
    for layer, w in ((k, 1 - f), (k + 1, f)):
        if w <= 0: continue
        if (seed, layer) not in _noise: _noise[seed, layer] = np.random.default_rng((seed * 7919 + layer * 104729) % 2 ** 32).uniform(-1, 1, (64, 64)).astype(np.float32)
        g = _noise[seed, layer]; u, v = (x + 9) * scale / 2, (y + 9) * scale / 2; i, j = np.floor(u).astype(int), np.floor(v).astype(int); a, b = u - i, v - j; a, b = a * a * (3 - 2 * a), b * b * (3 - 2 * b)
        total = total + w * ((g[j % 64, i % 64] * (1 - a) + g[j % 64, (i + 1) % 64] * a) * (1 - b) + (g[(j + 1) % 64, i % 64] * (1 - a) + g[(j + 1) % 64, (i + 1) % 64] * a) * b)
    return total


def billow(scale, seed, x=None, y=None, z=0.): return noise(scale, seed, x, y, z) * .6 + noise(scale * 2.1, seed + 1, x, y, z * 1.3) * .28 + noise(scale * 4.3, seed + 2, x, y, z * 1.7) * .14


def circle(c, r, x=None, y=None): return np.hypot((X if x is None else x) - c[0], (Y if y is None else y) - c[1]) - r


def drop(a, b, ra, rb, x=None, y=None, bend=0.):
    """A tapered stroke from a (radius ra) to b (rb), bent sideways."""
    x = X if x is None else x; y = Y if y is None else y; a, b = np.asarray(a, float), np.asarray(b, float); d = b - a; l2 = max(d @ d, 1e-9); t = np.clip(((x - a[0]) * d[0] + (y - a[1]) * d[1]) / l2, 0, 1)
    side = np.array([-d[1], d[0]]) * bend; w = 4 * t * (1 - t); return np.hypot(x - a[0] - d[0] * t - side[0] * w, y - a[1] - d[1] * t - side[1] * w) - (ra + (rb - ra) * t)


def blade(a, b, wide, x=None, y=None, bend=0., belly=.35):
    """A pointed stroke: thin at both ends, widest at `belly`."""
    x = X if x is None else x; y = Y if y is None else y; a, b = np.asarray(a, float), np.asarray(b, float); d = b - a; l2 = max(d @ d, 1e-9); t = np.clip(((x - a[0]) * d[0] + (y - a[1]) * d[1]) / l2, 0, 1)
    side = np.array([-d[1], d[0]]) * bend; w = 4 * t * (1 - t); r = wide * np.where(t < belly, np.sqrt(np.clip(1 - (1 - t / belly) ** 2, 0, 1)), np.clip(1 - (t - belly) / (1 - belly), 0, 1) ** .8)
    return np.hypot(x - a[0] - d[0] * t - side[0] * w, y - a[1] - d[1] * t - side[1] * w) - r


def smin(a, b, k): h = np.clip(.5 + .5 * (b - a) / k, 0, 1); return b * (1 - h) + a * h - k * h * (1 - h)
def join(fields, k=.08):
    f = fields[0]
    for g in fields[1:]: f = smin(f, g, k)
    return f


def star(c, r_in, r_out, points, turn=0., sharp=1., jag=None, x=None, y=None):
    """A star with straight points; `jag` = length of each point."""
    x = (X if x is None else x) - c[0]; y = (Y if y is None else y) - c[1]; a = (np.arctan2(y, x) - turn) / (2 * np.pi) * points; k = np.round(a).astype(int); f = np.abs(a - k) * 2; reach = r_out if jag is None else r_out * np.asarray(jag)[k % points]
    return np.hypot(x, y) - (r_in + (reach - r_in) * np.clip(1 - f, 0, 1) ** sharp)


def spark(c, r, turn=0., thin=.15):
    """A twinkle: four points with hollow sides."""
    x, y = X - c[0], Y - c[1]; q, w = np.cos(turn), np.sin(turn); a, b = np.abs(x * q + y * w), np.abs(y * q - x * w); return (np.sqrt(a) + np.sqrt(b)) ** 2 - r - thin * 0 + np.minimum(a, b) * 0


def heart(c, r, turn=0., wide=1.):
    """r: half its height."""
    x, y = X - c[0], Y - c[1]; q, w = np.cos(turn), np.sin(turn); x, y = np.abs(x * q + y * w) / (2 * r * wide), (y * q - x * w) / (2 * r) + .55
    round_ = np.hypot(x - .25, y - .75) - 2 ** .5 / 4; m = .5 * np.maximum(x + y, 0); flat = np.minimum(np.hypot(x, y - 1), np.hypot(x - m, y - m)) * np.sign(x - y); return np.where(x + y > 1, round_, flat) * 2 * r


def rock(points):
    """A convex polygon (counter-clockwise or not) as a distance field."""
    p = np.asarray(points, float); q = np.roll(p, -1, 0); s = np.sign(np.sum(p[:, 0] * q[:, 1] - q[:, 0] * p[:, 1])) or 1; f = np.full((N, N), -9., np.float32)
    for a, b in zip(p, q): d = unit(b - a); f = np.maximum(f, ((X - a[0]) * d[1] - (Y - a[1]) * d[0]) * s)
    return f


class Cel:
    """One drawing. put() lays a shape over what is there."""
    def __init__(s): s.tone, s.heat, s.a = (np.zeros((N, N), np.float32) for _ in range(3))

    def put(s, field, tone, heat=0., line=.0, line_tone=0., alpha=1., soft=1.6 / N):
        """field: distance (negative inside); tone: number or picture; line: width of the darker outline inside the edge."""
        k = np.clip(.5 - field / (2 * soft), 0, 1) * alpha; tone = np.broadcast_to(np.asarray(tone, float), field.shape)
        if np.any(np.asarray(line) > 0): e = np.clip(.5 + (field + line) / (2 * soft), 0, 1); tone = tone * (1 - e) + line_tone * e
        s.tone = s.tone * (1 - k) + tone * k; s.heat = s.heat * (1 - k) + np.asarray(heat, float) * k; s.a = s.a + (1 - s.a) * k; return s

    def cut(s, field, soft=1.6 / N): s.a = s.a * np.clip(.5 + field / (2 * soft), 0, 1); return s

    def small(s, size):
        k = N // size; f = lambda a: a.reshape(size, k, size, k).mean((1, 3)); a = f(s.a); d = np.maximum(a, 1e-4); return np.stack((f(s.tone * s.a) / d, f(s.heat * s.a) / d, a), -1)


def bands(light, edges=(-.12, .42), tones=(.34, .66, .96), rough=0., soft=.02):
    """Flat tones from a light value; `rough` moves the borders between them like a brush."""
    t = tones[0]
    for e, hi in zip(edges, tones[1:]): k = np.clip(.5 + (light + rough - e) / (2 * soft), 0, 1); t = t * (1 - k) + hi * k
    return t


def ball(cel, c, r, x=None, y=None, seed=0, z=0., line=.016, hole=None, heat=0., tones=(.34, .66, .96), squash=1., wob=.10, light=LIGHT):
    """A cartoon puff: round, lit from the upper left, with a soft uneven outline. `hole`: (centre, radius) eaten out of it."""
    x = X if x is None else x; y = Y if y is None else y; px, py = (x - c[0]) / squash, y - c[1]; d0 = np.hypot(px, py); w = wob * r * billow(3.2 / max(r, .05) * .30, seed, px, py, z); f = d0 - r + w
    if hole is not None: f = np.maximum(f, -(np.hypot(x - hole[0][0], y - hole[0][1]) - hole[1] + w * .8))
    nz = np.sqrt(np.clip(1 - (d0 / max(r, 1e-4)) ** 2, 0, 1)); l = px / max(r, 1e-4) * light[0] + py / max(r, 1e-4) * light[1] + nz * light[2]
    return cel.put(f, bands(l, rough=.16 * billow(5, seed + 9, x, y, z), tones=tones), heat, line=line, line_tone=.0)


def sheet(frames, columns, size=256, pad=2):
    """Frames in rows, from the upper left. RGB = tone, heat, 0 (tone runs on under the transparent part); A = cover."""
    rows = -(-len(frames) // columns); out_ = np.zeros((rows * size, columns * size, 4), np.float32)
    for i, f in enumerate(frames):
        q = f.small(size - 2 * pad) if (size - 2 * pad) * (N // (size - 2 * pad)) == N else np.asarray(Image.fromarray(np.uint8(255 * np.clip(f.small(size), 0, 1))).resize((size - 2 * pad,) * 2, Image.LANCZOS), np.float32) / 255
        r, c = divmod(i, columns); t = np.zeros((size, size, 4)); t[pad:-pad, pad:-pad, 0] = q[..., 0]; t[pad:-pad, pad:-pad, 1] = q[..., 1]; t[pad:-pad, pad:-pad, 3] = q[..., 2]; out_[r * size:(r + 1) * size, c * size:(c + 1) * size] = t
    k = (out_[..., 3:] > .35).astype(np.float32); c = out_[..., :3] * k                  # spread the tones outwards, so that smaller mips have no dark rim
    for _ in range(12):
        sc = sum(np.roll(c, d, ax) for d, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1))); n = sum(np.roll(k, d, ax) for d, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1))); new = (k == 0) & (n > 0); c = np.where(new, sc / np.maximum(n, 1), c); k = np.where(new, 1, k)
    out_[..., :3] = np.where(k > 0, c, .6); return np.uint8(np.clip(out_ * 255 + .5, 0, 255))


def show(png, colours, back=(112, 158, 84), path='flip.jpg', scale=1.):
    """Preview as the shader shows it: every value snapped to its level with a sharp edge. colours = outline, dark, mid, light, glow (0..255)."""
    big = Image.fromarray(png).resize((png.shape[1] * 2, png.shape[0] * 2), Image.BILINEAR); a = np.asarray(big, np.float32) / 255; soft = lambda v, at, w: np.clip((v - at) / w + .5, 0, 1)[..., None]; t = a[..., 0] * 3; ink = np.array(colours, np.float32)
    c = ink[0] + (ink[1] - ink[0]) * soft(t, .5, .25); c = c + (ink[2] - c) * soft(t, 1.5, .25); c = c + (ink[3] - c) * soft(t, 2.5, .25); c = c + (ink[4] - c) * soft(a[..., 1], .5, .2); k = soft(a[..., 3], .5, .3)
    im = Image.fromarray(np.uint8(np.clip(c * k + np.array(back, np.float32) * (1 - k), 0, 255))); im = im.resize((int(im.width * scale / 2), int(im.height * scale / 2)), Image.LANCZOS); im.save(path, quality=90); print(path, im.size)
