# 12-06 (质感大修 2, owner: "雾妖……不是那种烟雾缭绕的特效"): GPT painted four smoke puffs as a 2x2 sheet on transparency
# (D:/ClaudeTools/ai/qb/smoke_raw.png). Fit to 512, make every cell fade to nothing well before its border (particles tile
# the sheet, a hard edge would show as a square), soften the solid middles a little so overlapping puffs stay smoky, and
# carry the puff colour out under the transparent texels so mipmaps never pull in a dark fringe.
#   python tools/art/make_smoke_qb.py <raw.png> <out.png>
import sys
import numpy as np
from PIL import Image, ImageFilter

raw, out = sys.argv[1:3]
N = 512; h = N // 2
im = np.asarray(Image.open(raw).convert('RGBA').resize((N, N), Image.LANCZOS)).astype(np.float64) / 255
rgb, a = im[..., :3], im[..., 3]
yy, xx = np.mgrid[0:h, 0:h]
rr = np.hypot(xx - (h - 1) / 2, yy - (h - 1) / 2) / (h / 2)
cell = np.clip((1 - rr) / .16, 0, 1) ** 1.5          # 建议: gone by 0.84 of the half cell
mask = np.tile(cell, (2, 2))
a = a * mask
a = np.minimum(a, .55 + .45 * a) * .9                 # 建议: solid middles to ~0.9, soft edges unchanged
# colour bleed: blurred colour weighted by alpha
w = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(10))
wa = np.asarray(w).astype(np.float64)[..., None] / 255 + 1e-4
cb = np.dstack([np.asarray(Image.fromarray((rgb[..., c] * a * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(10))).astype(np.float64) / 255 for c in range(3)])
fill = np.clip(cb / wa, 0, 1)
k = np.clip(a * 4, 0, 1)[..., None]
rgb = rgb * k + fill * (1 - k)
outp = np.dstack([rgb, a])
Image.fromarray((np.clip(outp, 0, 1) * 255).astype(np.uint8), 'RGBA').save(out)
print('alpha mean per cell', [round(float(a[y:y + h, x:x + h].mean()), 3) for y in (0, h) for x in (0, h)])
