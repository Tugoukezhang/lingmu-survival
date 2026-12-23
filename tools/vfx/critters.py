"""python -B tools/vfx/critters.py: what drifts and flutters over the islands (Textures/Fx/AmbientFx.png, 4 x 2 cells). Glow, star, ring, puff and wave stay
as they were painted; petal, leaf and butterfly are drawn anew at twice the size with clean edges. The butterfly is grey: the game tints it."""
from pathlib import Path
import subprocess
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
from draw import N, X, Y, bands, billow, blade, circle, ease, noise, smin, way

ROOT = Path(__file__).resolve().parents[2]; FILE = ROOT / 'unity/Assets/Resources/Textures/Fx/AmbientFx.png'
PX = 1.6 / N; C = lambda *c: np.array(c, np.float32)


def fill(im, f, colour, alpha=1.):
    """Lay a colour (a triple or a picture) over im where the distance f is negative."""
    k = (np.clip(.5 - f / (2 * PX), 0, 1) * alpha)[..., None]; colour = np.broadcast_to(np.asarray(colour, np.float32), im.shape[:2] + (3,)); im[..., :3] = np.where(k > 0, (im[..., :3] * im[..., 3:] * (1 - k) + colour * k) / np.maximum(im[..., 3:] * (1 - k) + k, 1e-4), im[..., :3]); im[..., 3:] = im[..., 3:] + (1 - im[..., 3:]) * k; return im


def egg(c, a, b, turn, x=None, y=None):
    x, y = (X if x is None else x) - c[0], (Y if y is None else y) - c[1]; q, w = np.cos(turn), np.sin(turn); u, v = (x * q + y * w) / a, (y * q - x * w) / b; r = np.hypot(u, v); return (r - 1) * min(a, b)


def mix(a, b, t): return a + (b - a) * np.clip(t, 0, 1)[..., None]


def butterfly():
    im = np.zeros((N, N, 4), np.float32); x = np.abs(X); fine = .5 + .5 * billow(5, 11)
    low = smin(egg((.36, -.36), .36, .27, np.radians(-48), x), egg((.24, -.22), .24, .20, np.radians(-20), x), .05); tail = blade((.40, -.55), (.52, -.86), .055, x=x); low = smin(low, tail, .05)
    top = smin(egg((.46, .38), .47, .27, np.radians(40), x), egg((.62, .30), .24, .26, np.radians(75), x), .06)
    for f, light, spots in ((low, .86, ((.57, -.43, .024), (.50, -.57, .022), (.35, -.62, .020))), (top, 1.0, ((.80, .60, .025), (.835, .46, .024), (.80, .33, .022), (.72, .69, .020)))):
        fill(im, f, C(58, 48, 60)); r = np.hypot(x, Y - (.06 if light == 1 else -.10)); a = np.arctan2(Y, x); wing = mix(C(255, 255, 255) * light, C(205, 205, 212) * light, (r - .30) / .55 + .25 * (fine - .5)); fill(im, f + .030, wing)
        veins = np.abs(np.sin(a * 6.5 + .5)) * r * .15 - .010; fill(im, np.maximum(veins, f + .085), C(168, 166, 178) * light, .8); fill(im, np.maximum(-(f + .082), f + .030), C(104, 96, 112), .92)
        for sx, sy, sr in spots: fill(im, circle((sx, sy), sr, x), C(255, 255, 255))
        fill(im, np.maximum(f + .13, circle((.17, .10 if light == 1 else -.14), .17, x)), C(255, 255, 255), .7)
    fill(im, egg((0, .0), .052, .30, 0), C(52, 42, 50)); fill(im, circle((0, .30), .062), C(58, 46, 54)); fill(im, np.abs(np.hypot(x - .25, Y - .36) - .22) - .010 + 9 * ((x > .19) | (Y < .30)), C(58, 46, 54)); fill(im, circle((.17, .565), .024, x), C(58, 46, 54)); return im


def petal():
    im = np.zeros((N, N, 4), np.float32); q = np.radians(-38); x, y = X * np.cos(q) - Y * np.sin(q), X * np.sin(q) + Y * np.cos(q); t = np.clip((y + .82) / 1.56, 0, 1); w = .56 * np.sin(np.pi * t ** .80) ** .70 * (1 - .10 * t); f = np.where((y > -.84) & (y < .76), np.abs(x + .05 * np.sin(3 * t)) - w, .4) * .8; f = np.maximum(f, .14 - np.hypot(x * 1.25 - .02, y - .80)); brush = billow(6, 21, x * .6, y * .3)
    fill(im, f, C(214, 104, 132)); body = mix(C(244, 142, 164), C(255, 220, 224), t * 1.15 - .12 + .10 * brush); fill(im, f + .030, body); fold = np.maximum(f + .030, (x + .05 - .20 * t + .02 * brush) * 1.); fill(im, fold, mix(C(255, 186, 198), C(255, 240, 238), t * 1.1), .85)
    for k in (-.22, .02, .25): fill(im, np.maximum(np.abs(x - k * (t ** .7) - .02) - .009 * (1 - t), np.maximum(f + .10, y - .42)), C(236, 128, 154), .55)
    return im


def leaf():
    im = np.zeros((N, N, 4), np.float32); q = np.radians(-45); x, y = X * np.cos(q) - Y * np.sin(q), X * np.sin(q) + Y * np.cos(q); t = np.clip((y + .82) / 1.70, 0, 1); w = .40 * np.sin(np.pi * t ** .74) ** .86; bow = .05 * np.sin(np.pi * t); f = np.where((y > -.84) & (y < .90), np.abs(x - bow) - w, .4) * .85; brush = billow(6, 31, x * .6, y * .3)
    fill(im, blade((0, -1.0), (0, -.62), .035, x=x, y=y), C(74, 120, 62)); fill(im, f, C(48, 110, 78)); fill(im, f + .028, mix(C(94, 162, 86), C(132, 196, 92), t + .15 * brush)); fill(im, np.maximum(f + .028, x - bow), mix(C(150, 208, 98), C(204, 232, 124), t + .15 * brush))
    fill(im, np.maximum(np.abs(x - bow) - .016 * (1.1 - t), np.maximum(-(y + .80), y - .74)), C(226, 240, 158))
    for k in range(5): y0 = -.52 + .24 * k; fill(im, np.maximum(np.abs(y - y0 - .62 * np.abs(x - bow)) - .008, np.maximum(f + .07, -np.abs(x - bow))), C(112, 176, 92), .7)
    return im


if __name__ == '__main__':
    old = Image.open(FILE).convert('RGBA')
    if old.width != 512:                                             # the painted original lies in the history of the project
        import io
        old = Image.open(io.BytesIO(subprocess.run(['git', '-C', str(ROOT), 'show', 'HEAD:unity/Assets/Resources/Textures/Fx/AmbientFx.png'], capture_output=True, check=True).stdout)).convert('RGBA')
    a = np.asarray(old, np.float32) / 255; a[..., :3] *= a[..., 3:]; big = np.stack([np.asarray(Image.fromarray(a[..., k]).resize((1024, 512), Image.LANCZOS)) for k in range(4)], -1); big[..., :3] /= np.maximum(big[..., 3:], 1e-3); big = np.clip(big, 0, 1) * 255
    for column, make in ((0, petal), (1, leaf), (2, butterfly)):
        im = make(); im[..., 3] *= 255; p = im.copy(); p[..., :3] *= p[..., 3:] / 255; k = N // 208 if N % 208 == 0 else None                              # 208 of 256 pixels: the game looks at the inner 224
        small = np.stack([np.asarray(Image.fromarray(p[..., c]).resize((212, 212), Image.LANCZOS)) for c in range(4)], -1); small[..., :3] /= np.maximum(small[..., 3:] / 255, 1e-3); cell = np.zeros((256, 256, 4), np.float32); cell[22:234, 22:234] = np.clip(small, 0, 255)
        m = (cell[..., 3:] > 40).astype(np.float32); c = cell[..., :3] * m                                                                          # colours run on under the clear part
        for _ in range(14): s = sum(np.roll(c, d, ax) for d, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1))); n = sum(np.roll(m, d, ax) for d, ax in ((1, 0), (-1, 0), (1, 1), (-1, 1))); new = (m == 0) & (n > 0); c = np.where(new, s / np.maximum(n, 1), c); m = np.where(new, 1, m)
        cell[..., :3] = c; big[256:512, column * 256:(column + 1) * 256] = cell
    out = Image.fromarray(np.uint8(big + .5), 'RGBA'); path = Path(sys.argv[1]) if len(sys.argv) > 1 else FILE; out.save(path); bg = Image.new('RGBA', out.size, (112, 158, 84, 255)); bg.alpha_composite(out); bg.convert('RGB').save('D:/ClaudeTools/r33/v_critters.jpg', quality=92); print(path, out.size)
