# 12-05 (质感大修, owner: "我们石头完全没有纹理"): GPT repainted the boulder strip (moss cap over grey stone, same layout
# as tools/art/make_stone.py's procedural one) with chisel planes, cracks and clumped moss
# (D:/ClaudeTools/ai/qa1/rock_raw.png). This script fits it to the old 1024x512 layout, tones the lime moss down to the
# island's sage grass (Gemini: no candy saturation), warms the slate a touch, makes it wrap left to right exactly, and
# derives the normal map at the old map's strength.
#   python tools/art/make_rock_qa.py <raw.png> <out_rgb.png> <out_normal.png>
import sys
import colorsys
import numpy as np
from PIL import Image, ImageFilter

raw, out_rgb, out_n = sys.argv[1:4]
W, H = 1024, 512
img = np.asarray(Image.open(raw).convert('RGB').resize((W, H), Image.LANCZOS)).astype(np.float64)


def blur1d(a, r):
    k = np.exp(-np.linspace(-2.5, 2.5, 2 * r + 1) ** 2); k /= k.sum()
    pad = np.concatenate([a[-r:], a, a[:r]])
    return np.stack([np.convolve(pad[:, c], k, 'valid') for c in range(a.shape[1])], 1)


# left/right only (the strip wraps round the rock; top and bottom never meet)
d = blur1d(img[:, -1] - img[:, 0], 24)
ramp = .5 - np.arange(W) / (W - 1)
img += d[:, None, :] * ramp[None, :, None]
img = np.clip(img, 0, 255) / 255

# moss: a soft mask from greenness, then less saturation and a sage-ward hue
r, g, b = img[..., 0], img[..., 1], img[..., 2]
hsv = np.vectorize(colorsys.rgb_to_hsv, otypes=[float, float, float])(r, g, b)
hh, ss, vv = hsv
# by hue and saturation, so the yellow leaf tips count too (the grey stone has almost no saturation)
moss = np.clip((ss - .18) / .14, 0, 1) * np.clip((hh - .09) / .03, 0, 1) * np.clip((.47 - hh) / .04, 0, 1)
moss = np.asarray(Image.fromarray((moss * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2))) / 255
hh2 = hh + (0.26 - hh) * .45                     # toward a yellow-sage green (~97 deg)
ss2 = ss * .58                                    # 建议
vv2 = vv * .88                                    # 建议
m2 = np.dstack(np.vectorize(colorsys.hsv_to_rgb, otypes=[float, float, float])(hh2, ss2, vv2))
# stone: 12 % toward a warm grey so it sits with the sandy paths instead of reading blue
warm = img * .88 + np.array([.62, .58, .52]) * .12  # 建议
out = warm * (1 - moss[..., None]) + m2 * moss[..., None]
out = np.clip(out * 255, 0, 255)
Image.fromarray(out.astype(np.uint8), 'RGB').save(out_rgb)

# normal: light planes stand out, crevices sink; wrapped left/right, clamped top/bottom
lum = out @ np.array([.3, .59, .11])
h = np.asarray(Image.fromarray(lum.astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.6))).astype(np.float64) / 255
hp = np.pad(h, ((1, 1), (0, 0)), mode='edge'); hp = np.pad(hp, ((0, 0), (1, 1)), mode='wrap')
gx = (hp[1:-1, 2:] - hp[1:-1, :-2]) * .5
gy = (hp[2:, 1:-1] - hp[:-2, 1:-1]) * .5
mag = np.abs(np.dstack([gx, gy])).mean()
k = .032 / max(mag, 1e-6)
nx, ny = -gx * k, gy * k
nz = np.ones_like(nx)
ln = np.sqrt(nx ** 2 + ny ** 2 + nz ** 2)
n = np.dstack([nx / ln, ny / ln, nz / ln])
Image.fromarray(((n * .5 + .5) * 255).round().astype(np.uint8), 'RGB').save(out_n)
rows = [round(float((moss[y] > .5).mean()), 2) for y in range(0, H, 32)]
print('seam LR', np.abs(out[:, 0] - out[:, -1]).mean().round(2), '| moss rows', rows)
