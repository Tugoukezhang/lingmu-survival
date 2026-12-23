"""python -B tools/kit/atlas.py: pack the painted swatches (art/raw/kit, made by tools/ai/prompts/kit.py) into the kit's two sheets:
Resources/Kit/sheet.png (opaque trims, 1024 x 2048) and cuts.png (leaves, flowers, blades; 1024 x 2048 with alpha); for the farm
crops.png (leaves, flowers and fruit of the crops, 1024 x 1024 with alpha) and soil.png (tilled earth, repeats every 2.5 m).
cell(name, column, row) gives a piece's place as (u0, v0, u1, v1); strips that run the whole width may be repeated along u."""
import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

HOME = Path(__file__).resolve().parents[2]; RAW, OUT, RES = HOME / 'art/raw/kit', HOME / 'unity/Assets/Resources/Kit', HOME / 'unity/Assets/Resources'
W, H = 1024, 2048
# name: x, y, width, height in pixels, columns, rows
SHEET = dict(planks=(0, 0, 1024, 768, 1, 8), bark=(0, 768, 1024, 256, 1, 1), rock=(0, 1024, 512, 512, 1, 1), moss=(512, 1024, 512, 512, 1, 1), cloth=(0, 1536, 512, 512, 1, 1),
             clay=(512, 1536, 256, 256, 1, 1), rings=(768, 1536, 256, 256, 1, 1), iron=(512, 1792, 256, 256, 1, 1), rope=(768, 1792, 256, 256, 1, 1))
CUTS = dict(blooms=(0, 0, 1024, 1024, 4, 4), bramble=(0, 1024, 1024, 512, 4, 2), hang=(0, 1536, 1024, 256, 1, 1), blades=(0, 1792, 1024, 256, 1, 1))
FIELD = dict(crops=(0, 0, 1024, 1024, 4, 4))


def cell(name, i=0, j=0, inset=5):
    """Place of one picture: column i from the left, row j from the top."""
    x, y, w, h, nx, ny = (SHEET.get(name) or CUTS.get(name) or FIELD[name]); w, h = w / nx, h / ny; x, y = x + i * w, y + j * h; wide = w >= W; tall = W if name in FIELD else H
    return ((x + (0 if wide else inset)) / W, 1 - (y + h - inset) / tall, (x + w - (0 if wide else inset)) / W, 1 - (y + inset) / tall)


def aspect(name, i=0, j=0):
    """Width over height of a cut-out as it was painted: every piece is stretched to fill its cell."""
    return json.loads(Path(__file__).with_name('cuts.json').read_text())[name][j][i]


def raw(name, *old):
    for p in (*(RAW / d / (name + '.png') for d in 'abcd'), RAW / (name + '.png'), *(RES / o for o in old)):
        if p.exists(): return Image.open(p).convert('RGBA')
    print('missing', name); return Image.new('RGBA', (512, 512), (150, 150, 150, 255))


def seamless(a, across=True, down=True):
    """Blend the borders with a half-shifted copy, so that both sides run on."""
    a = a.astype(np.float32); h, w = a.shape[:2]
    for axis, on, n in ((1, across, w), (0, down, h)):
        if not on: continue
        t = 1 - np.abs(2 * np.linspace(0, 1, n) - 1); r = np.clip((t - .10) / .22, 0, 1); r = r * r * (3 - 2 * r); r = r[None, :, None] if axis else r[:, None, None]
        a = a * r + np.roll(a, n // 2, axis) * (1 - r)
    return a


def level(a, mean, spread=1.):
    """Bring a swatch to a mean colour (0..255), keep its drawing, and flatten slow drifts of brightness."""
    g = np.asarray(Image.fromarray(np.uint8(np.clip(a, 0, 255))).filter(ImageFilter.GaussianBlur(min(a.shape[:2]) / 5))).astype(np.float32); return np.clip(np.array(mean, float) + (a - g * .7 - a.mean((0, 1)) * .3) * spread, 0, 255)


def unkey(im):
    """Cut the pieces out of a flat background: transparent already, or one pure colour that is unmixed from the edges."""
    a = np.asarray(im).astype(np.float32); corner = np.median(np.concatenate((a[:12, :12].reshape(-1, 4), a[-12:, -12:].reshape(-1, 4), a[:12, -12:].reshape(-1, 4))), axis=0)
    if corner[3] < 40: return a
    if corner[3] < 110 and np.percentile(a[..., 3], 99) > 200: t = np.clip(a[..., 3:] / 238, .35, 1); a[..., :3] = np.clip((a[..., :3] - 250 * (1 - t)) / t, 0, 255); a[..., 3] = np.clip((a[..., 3] - 120) / 100, 0, 1) * 255; return a    # painted on a faint white haze
    key = corner[:3]; d = np.linalg.norm(a[..., :3] - key, axis=2)
    if key.sum() < 60: k = np.clip((a[..., :3].max(2) - 10) / 46, 0, 1)
    else: k = np.clip((d - 60) / 130, 0, 1)
    c = (a[..., :3] - key * (1 - k[..., None])) / np.maximum(k[..., None], .05)
    if key[2] > 200 and key[0] < 60: c[..., 2] = np.where(k < .98, np.minimum(c[..., 2], np.maximum(c[..., 0], c[..., 1]) * 1.05), c[..., 2])
    return np.concatenate((np.clip(c, 0, 255), k[..., None] * 255), 2)


def bleed(a, rounds=24):
    """Push the colour of the edges outwards under the transparent part, so that mips never pull in a foreign rim."""
    c, k = a[..., :3].copy(), (a[..., 3:] > 100).astype(np.float32); c *= k
    for _ in range(rounds):
        s = sum(np.roll(c, d, ax) for d, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1))); n = sum(np.roll(k, d, ax) for d, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1)))
        new = (k == 0) & (n > 0); c = np.where(new, s / np.maximum(n, 1), c); k = np.where(new, 1, k)
    fill = a[..., :3][a[..., 3] > 200].mean(0) if (a[..., 3] > 200).any() else np.array([90, 120, 60]); return np.concatenate((np.where(k > 0, c, fill), a[..., 3:]), 2)


def fit(a, w, h): return np.asarray(Image.fromarray(np.uint8(np.clip(a, 0, 255))).resize((w, h), Image.LANCZOS)).astype(np.float32)


def pack(): 
    OUT.mkdir(parents=True, exist_ok=True); s = np.zeros((H, W, 3), np.float32) + 128
    def put(name, a): x, y, w, h, *_ = SHEET[name]; s[y:y + h, x:x + w] = fit(a[..., :3], w, h)
    a = np.asarray(raw('planks')).astype(np.float32); n = len(a) // 8    # the painting is a fierce orange: each board gets a calm colour of its own, its drawing stays
    for r, c in enumerate(((228, 194, 148), (216, 176, 128), (204, 160, 112), (186, 140, 98), (164, 118, 84), (142, 98, 72), (118, 82, 62), (100, 70, 54))):
        q = a[r * n:(r + 1) * n]; mean = q[..., :3].reshape(-1, 3)[q[..., :3].mean(2).reshape(-1) > 40].mean(0); q[..., :3] = c + (q[..., :3] - mean) * [.95, .95, .85]
    put('planks', seamless(a, True, False))
    b = np.asarray(raw('bark', 'Trees/bark.png').convert('RGB')).astype(np.float32); put('bark', seamless(level(np.rot90(b), (168, 128, 98), .95)[:len(b) * 5 // 8], True, False))
    put('rock', level(np.asarray(raw('rockface', 'Terrain/slab_faces.png').convert('RGB')).astype(np.float32), (176, 178, 186), 1.05)); put('moss', level(np.asarray(raw('moss', 'Textures/Ground/BreezyMeadow.png').convert('RGB')).astype(np.float32), (128, 152, 74), 1.))
    put('cloth', level(np.asarray(raw('cloth').convert('RGB')).astype(np.float32), (186, 174, 160), 1.))
    ring = np.asarray(Image.open(RES / 'Terrain/CampTimber.png').convert('RGB')).astype(np.float32); ring = ring[40:847, 45:850]; put('rings', np.array([214, 172, 124]) + (ring - ring.reshape(-1, 3).mean(0)) * [.80, .85, .75])
    rng = np.random.default_rng(4)
    def noise(n, *scales):
        t = np.zeros((n, n))
        for k, amp in scales: t += amp * np.asarray(Image.fromarray(rng.normal(0, 1, (k, k)).astype(np.float32)).resize((n, n), Image.BICUBIC))
        return t[..., None]
    put('clay', np.array([188, 176, 164.]) + noise(256, (6, 9), (18, 6), (90, 4))); put('iron', np.array([150, 150, 156.]) + noise(256, (5, 12), (22, 8), (80, 7)))
    v, u = np.mgrid[0:256, 0:256] / 256; twist = np.sin(2 * np.pi * (u * 8 + v * 2)); put('rope', np.array([206, 182, 140.]) * (.80 + .17 * twist[..., None] + .02 * noise(256, (60, 1))))
    Image.fromarray(np.uint8(np.clip(s, 0, 255))).save(OUT / 'sheet.png')

    s, f = np.zeros((H, W, 4), np.float32), np.zeros((W, W, 4), np.float32); shapes = {}
    for name, s in (('blooms', s), ('bramble', s), ('crops', f)):
        x, y, w, h, nx, ny = CUTS.get(name) or FIELD[name]; a = unkey(raw(name)).astype(np.float32); gh, gw = a.shape[0] / ny, a.shape[1] / nx; cw, ch = w // nx, h // ny; shapes[name] = [[1.] * nx for _ in range(ny)]
        for j in range(ny):
            for i in range(nx):                                     # each piece by itself, drawn as large as its cell allows
                q = a[int(j * gh):int((j + 1) * gh), int(i * gw):int((i + 1) * gw)]; on = q[..., 3] > 60; r, c = np.flatnonzero(on.any(1)), np.flatnonzero(on.any(0))
                if not len(r): continue
                q = q[r[0]:r[-1] + 1, c[0]:c[-1] + 1]; shapes[name][j][i] = round(q.shape[1] / q.shape[0], 3); X, Y = x + i * cw, y + j * ch; s[Y + 6:Y + ch - 6, X + 6:X + cw - 6] = fit(bleed(q, 6), cw - 12, ch - 12)
        if name == 'bramble': cuts = s
    Image.fromarray(np.uint8(np.clip(bleed(f), 0, 255)), 'RGBA').save(OUT / 'crops.png'); s = cuts
    e = np.asarray(raw('soil').convert('RGB')).astype(np.float32); g = e.mean(2, keepdims=True); e = (g + (e - g) * .62) * [1.0, 1.06, 1.10] * 1.12; Image.fromarray(np.uint8(np.clip(fit(seamless(e), 1024, 1024), 0, 255))).save(OUT / 'soil.png')
    a = unkey(raw('fringe')); a = a[:, :a.shape[1] // 2]; half = a.shape[0] // 2    # the painting repeats itself after half its width: one round of it fills the sheet
    for name, part in (('hang', a[:half]), ('blades', a[half:])):
        r = np.flatnonzero((part[..., 3] > 100).any(1)); part = part[r[0]:r[-1] + 1]; x, y, w, h, *_ = CUTS[name]; shapes[name] = [[round(part.shape[1] / part.shape[0], 3)]]; m = part.shape[1] // 8; wide = np.concatenate((part[:, -m:], part, part[:, :m]), 1)
        side = round(w * m / part.shape[1]); s[y + 6:y + h - 6, x:x + w] = fit(bleed(wide, 10), w + 2 * side, h - 12)[:, side:side + w]
    Path(__file__).with_name('cuts.json').write_text(json.dumps(shapes)); s = bleed(s); Image.fromarray(np.uint8(np.clip(s, 0, 255)), 'RGBA').save(OUT / 'cuts.png'); print('packed')


if __name__ == '__main__': pack()
