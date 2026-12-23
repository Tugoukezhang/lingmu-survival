"""python -B tools/kit/leaves.py: paint the crown sheet Resources/Kit/leaves.png (1024 x 1024, alpha): rows of broad leaves that overlap like
roof tiles and end in a scalloped edge (0 and 1, for the round trees), rows of long pointed leaves (2, for the pines), and loose pieces
(row 3: a single leaf, a pair, a sprout, a spray of blossom). Every row repeats along u: LEAVES of them fill the width.

Painted, not photographed: each leaf is one flat green with a dark root, a light tip, a folded middle (one half lighter), a pale
midrib and an edge that catches the light, and it throws a soft shadow on the neighbour behind it. The greens stay near the middle of
the scale, because the corners of the mesh carry the colour of the tree."""
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

OUT = Path(__file__).resolve().parents[2] / 'unity/Assets/Resources/Kit'
SIZE, SS = 1024, 2                                                  # finished size, painted twice as large
LEAVES = (8, 8, 12)                                                 # leaves across the width: rows 0, 1 and 2
MEAN = (150, 178, 104)                                              # the mean colour the sheet is levelled to


def smooth(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def noise(rng, w, h, cells, wrap=True):
    """Soft noise that repeats along x."""
    cx, cy = cells; g = rng.normal(0, 1, (cy, cx)).astype(np.float32); g = np.concatenate((g, g, g), 1) if wrap else g
    im = Image.fromarray(g).resize((w * 3 if wrap else w, h), Image.BICUBIC); a = np.asarray(im); return a[:, w:2 * w] if wrap else a


def blur(a, r): return np.asarray(Image.fromarray(np.uint8(np.clip(a, 0, 1) * 255)).filter(ImageFilter.GaussianBlur(r))).astype(np.float32) / 255


def leaf(u, v, wide, long, tip, waist=.60, blunt=2.2):
    """Where a hanging leaf is: u across, v down from its root, in pixels. Returns the cover, the share of the length, the side (-1..1)."""
    s = v / long; k = np.clip(s, 0, 1); body = np.where(k < waist, .70 + .30 * smooth(0, waist, k), (1 - np.clip((k - waist) / (1 - waist), 0, 1) ** blunt) ** (1 / tip))
    half = wide * body; side = u / np.maximum(half, 1e-3); cover = np.clip((half - np.abs(u)) + .5, 0, 1) * (s < 1) * (s > -.2); return cover, s, side


def shade(s, side, wide, turn, fold, rng_light, long):
    """The painting of one leaf: value 0..1.3 and warmth, from its own coordinates."""
    a = np.abs(side); value = .72 + .24 * smooth(.05, .80, s) + .08 * smooth(.70, 1.0, s)
    value *= 1 + fold * np.tanh(side * 5)                            # the fold: one half looks at the sky
    vein = np.zeros_like(value)
    for i in range(5):                                              # side veins run up and out from the midrib
        at = .16 + i * .17; d = s - at + a * .20; vein += np.exp(-(d * long / 2.6) ** 2) * (1 - a) * .85
    rib = np.exp(-(side * wide / 3.4) ** 2) * (1 - smooth(.86, .98, s)); value += .085 * vein * (1 - .5 * smooth(.8, 1, s)) + .17 * rib
    edge = smooth(.80, .95, a) * (1 - smooth(.955, 1.0, a)) + .9 * smooth(.86, .95, s) * (1 - smooth(.965, 1.0, s)); value += .15 * np.clip(edge, 0, 1) * smooth(.30, .75, s)
    value -= .16 * smooth(.95, 1.0, a) * smooth(.2, .5, s)            # a thin darker outline keeps the leaves apart
    return value * rng_light


def row(seed, count, w, h, wide=1.36, length=.90, tip=1.7, waist=.60, blunt=2.2, layers=2, lean=.10, jitter=.10):
    """A row of leaves, the back layer first; w, h in painting pixels. Returns rgb (0..1.2), alpha."""
    rng = np.random.default_rng(seed); y, x = np.mgrid[0:h, 0:w].astype(np.float32); pitch = w / count; rgb = np.zeros((h, w, 3), np.float32); alpha = np.zeros((h, w), np.float32); brush = noise(rng, w, h, (110, 5)) * .030 + noise(rng, w, h, (260, 9)) * .022 + noise(rng, w, h, (14, 4)) * .030
    order = []
    for layer in range(layers):
        for i in range(count):
            if i % layers == layer: order.append((layer, i))
    for layer, i in order:
        back = layers - 1 - layer; cx = (i + .5 + rng.uniform(-jitter, jitter) * .6) * pitch; long = h * length * rng.uniform(.93, 1.03) * (1 - .10 * back); half = pitch * wide / 2 * rng.uniform(.94, 1.08); slant = rng.uniform(-lean, lean); fold = rng.choice([-1, 1]) * rng.uniform(.05, .10); light = rng.uniform(.94, 1.06) * (1 - .10 * back)
        at = np.arange(int(cx - 1.35 * pitch), int(cx + 1.35 * pitch)) % w; yy = y[:, :len(at)]; dx = (at[None].astype(np.float32) + .5 - cx + w / 2) % w - w / 2; u = dx - slant * yy - .06 * half * np.sin(yy / h * 5 + i); cover, s, side = leaf(u, yy, half, long, tip, waist, blunt)      # only the columns it can reach
        R, A = rgb[:, at], alpha[:, at]; soft = blur(cover, 13 * SS / 2); cast = np.roll(soft, (int(5 * SS), int(2 * SS)), (0, 1)) * (1 - cover); R = R * (1 - .42 * cast)[..., None]    # its shadow on what is already there
        v = shade(np.clip(s, 0, 1), np.clip(side, -1, 1), half, slant, fold, light, long) + brush[:, at]; warm = rng.uniform(-.05, .05) + .07 * smooth(.55, 1, s)
        c = np.stack((v * (.84 + warm), v * (1.0 + .08 * smooth(.3, 1, s)), v * (.62 - .07 * smooth(.2, 1, s) - warm * .4)), -1); rgb[:, at] = R * (1 - cover[..., None]) + c * cover[..., None]; alpha[:, at] = np.maximum(A, cover)
    under = smooth(.44, .30, y / h) * (1 - alpha); rgb = rgb * alpha[..., None] + np.array([.56, .70, .44]) * (1 - alpha[..., None]); alpha = np.maximum(alpha, np.where(under > .02, 1, 0) * (y / h < .40))      # nothing to look through between the stalks
    rgb *= (.92 + .08 * smooth(0, .30, y / h))[..., None]            # the root lies under the row above
    return rgb, alpha


def piece(seed, kind, w, h):
    """Loose pieces of the last row."""
    rng = np.random.default_rng(seed); y, x = np.mgrid[0:h, 0:w].astype(np.float32); rgb = np.zeros((h, w, 3), np.float32); alpha = np.zeros((h, w), np.float32); brush = noise(rng, w, h, (9, 9), False) * .025
    def put(foot, way, long, half, light=1., tint=(1, 1, 1), tip=1.5):
        nonlocal rgb, alpha
        d = np.array([np.sin(way), np.cos(way)]); px, py = x - foot[0], y - foot[1]; v = px * d[0] + py * d[1]; u = px * d[1] - py * d[0]; cover, s, side = leaf(u, v, half, long, tip); cover = cover * (v > -2)
        soft = blur(cover, 6 * SS); rgb *= (1 - .35 * np.roll(soft, 4 * SS, 0) * (1 - cover))[..., None]; q = shade(np.clip(s, 0, 1), np.clip(side, -1, 1), half, 0, rng.choice([-1, 1]) * .09, light, long) + brush
        c = np.stack((q * .88, q * 1.06, q * .52), -1) * tint; rgb = rgb * (1 - cover[..., None]) + c * cover[..., None]; alpha = np.maximum(alpha, cover)
    if kind == 'one': put((w * .5, h * .02), 0, h * .95, w * .36, 1.04)
    if kind == 'pair': put((w * .54, h * .88), np.pi * .80, h * .74, w * .17, .96); put((w * .46, h * .88), np.pi * 1.24, h * .72, w * .18, 1.08)
    if kind == 'sprout':
        for a, l in ((.70, .50), (1.30, .52), (.84, .72), (1.17, .74), (1.0, .88)): put((w * .5, h * .94), np.pi * a, h * l, w * .125, rng.uniform(.92, 1.10))
    if kind == 'bloom':
        for i in range(9):
            a = rng.uniform(0, 6.28); r = np.sqrt(rng.uniform(0, 1)) * .33; c = (w * (.5 + r * np.cos(a)), h * (.5 + r * np.sin(a)))
            for j in range(5): put(c, a + j * 1.257, h * .125, w * .052, 1.22, (1.18, .86, 1.62), 2.4)
            d = np.hypot(x - c[0], y - c[1]); k = np.clip(h * .022 - d + .5, 0, 1)[..., None]; rgb = rgb * (1 - k) + np.array([1.15, .92, .36]) * k; alpha = np.maximum(alpha, k[..., 0])
    return rgb, alpha


def bleed(rgb, alpha, rounds=60):
    """Push the colour of the edge outwards under the clear part, so that no mip pulls in a dark rim."""
    k = (alpha > .5).astype(np.float32); c = rgb * k[..., None]
    for _ in range(rounds):
        s = sum(np.roll(c, d, ax) for d, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1))); n = sum(np.roll(k, d, ax) for d, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1))); new = (k == 0) & (n > 0)
        c = np.where(new[..., None], s / np.maximum(n, 1)[..., None], c); k = np.where(new, 1, k)
    return np.where((k > 0)[..., None], c, rgb[alpha > .5].mean(0))


def paint():
    n = SIZE * SS; band = n // 4; rgb, alpha = np.zeros((n, n, 3), np.float32), np.zeros((n, n), np.float32)
    for r, (seed, tip, waist, blunt, wide, length) in enumerate(((11, 1.75, .62, 2.3, 1.44, .92), (29, 1.75, .60, 2.2, 1.44, .92), (47, 1.10, .34, 1.55, 1.50, .95))):
        a, k = row(seed, LEAVES[r], n, band, wide, length, tip, waist, blunt); a = bleed(a, k); rgb[r * band:(r + 1) * band], alpha[r * band:(r + 1) * band] = a, k
    for i, kind in enumerate(('one', 'pair', 'sprout', 'bloom')):
        a, k = piece(60 + i, kind, band, band); m = 6 * SS; k[:m] = k[-m:] = 0; k[:, :m] = k[:, -m:] = 0; a = bleed(a, k, 24); rgb[3 * band:, i * band:(i + 1) * band], alpha[3 * band:, i * band:(i + 1) * band] = a, k
    leafy = rgb[:3 * band][alpha[:3 * band] > .5]; rgb = rgb * (np.array(MEAN) / 255 / leafy.mean(0))
    im = np.concatenate((np.clip(rgb, 0, 1), alpha[..., None]), -1); im = im.reshape(SIZE, SS, SIZE, SS, 4).mean((1, 3)); return Image.fromarray(np.uint8(im * 255 + .5), 'RGBA')


if __name__ == '__main__':
    import sys
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else OUT / 'leaves.png'; paint().save(out); print(out, out.stat().st_size // 1024, 'KB')
