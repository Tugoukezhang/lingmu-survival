# 12-05 (R3 remainder, GPT prop review #10: "narrow parallel bands bend around corners like plywood layers"):
# GPT repainted the cliff rock as three broad, broken strata (D:/ClaudeTools/ai/r3tex/cliff_raw.png). This script
# makes it tile exactly (a smooth low-frequency correction, no cross-fade ghosts), derives the height alpha the shader
# blends with, and a matching normal map at the old map's strength.
#   python tools/art/make_cliff_r3.py <raw.png> <out_rgba.png> <out_normal.png>
import sys
import numpy as np
from PIL import Image, ImageFilter

raw, out_rgba, out_n = sys.argv[1:4]
N = 1024
img = np.asarray(Image.open(raw).convert('RGB').resize((N, N), Image.LANCZOS)).astype(np.float64)


def blur1d(a, r):
    k = np.exp(-np.linspace(-2.5, 2.5, 2 * r + 1) ** 2); k /= k.sum()
    pad = np.concatenate([a[-r:], a, a[:r]])
    return np.stack([np.convolve(pad[:, c], k, 'valid') for c in range(a.shape[1])], 1)


# left/right: per row, spread half the edge mismatch across the width (smoothed along the column, so no streaks)
d = blur1d(img[:, -1] - img[:, 0], 24)            # (rows, 3)
ramp = .5 - np.arange(N) / (N - 1)
img += d[:, None, :] * ramp[None, :, None]
# top/bottom: the same per column
d = blur1d(img[-1] - img[0], 24)                  # (cols, 3)
img += d[None, :, :] * ramp[:, None, None]
img = np.clip(img, 0, 255)

# height: light block faces stand out, the dark strata seams sink; same range as the old map (88..249)
lum = img @ np.array([.3, .59, .11])
h = np.asarray(Image.fromarray(lum.astype(np.uint8)).filter(ImageFilter.GaussianBlur(2.2))).astype(np.float64)
h = (h - np.percentile(h, 1)) / max(1e-6, np.percentile(h, 99) - np.percentile(h, 1))
h = np.clip(h, 0, 1)
alpha = 88 + h * (249 - 88)
Image.fromarray(np.dstack([img, alpha]).astype(np.uint8), 'RGBA').save(out_rgba)

# normal from the height, wrapped at the edges, scaled to the old map's mean |xy| (~0.03)
hp = np.pad(h, 1, mode='wrap')
gx = (hp[1:-1, 2:] - hp[1:-1, :-2]) * .5
gy = (hp[2:, 1:-1] - hp[:-2, 1:-1]) * .5
mag = np.abs(np.dstack([gx, gy])).mean()
k = .030 / max(mag, 1e-6)
nx, ny = -gx * k, gy * k          # Unity normal maps are +Y up (OpenGL); image rows grow downwards
nz = np.ones_like(nx)
ln = np.sqrt(nx ** 2 + ny ** 2 + nz ** 2)
n = np.dstack([nx / ln, ny / ln, nz / ln])
Image.fromarray(((n * .5 + .5) * 255).round().astype(np.uint8), 'RGB').save(out_n)
print('seams after: LR', np.abs(img[:, 0] - img[:, -1]).mean().round(2), 'TB', np.abs(img[0] - img[-1]).mean().round(2),
      '| normal |xy|', np.abs(n[:, :, :2]).mean().round(4))
