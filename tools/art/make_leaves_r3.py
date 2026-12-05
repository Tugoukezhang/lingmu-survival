# 12-05 (R3 remainder, GPT prop review #2: "isolated mint flecks against deep teal make noisy silhouettes"):
# GPT repainted the 2x2 leaf-clump atlas as fuller merged masses (D:/ClaudeTools/ai/r3tex/leaves_raw.png). Scale it to
# the atlas size and bleed the leaf colour into the transparent texels, so the alpha cut (0.45) and mip filtering never
# pull a dark or white fringe in from outside the leaves.
#   python tools/art/make_leaves_r3.py <raw.png> <out.png>
import sys
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

raw, out = sys.argv[1:3]
im = Image.open(raw).convert('RGBA').resize((2048, 2048), Image.LANCZOS)
a = np.asarray(im).astype(np.float64)
rgb, alpha = a[:, :, :3], a[:, :, 3]
solid = alpha > 140
fill = rgb * solid[:, :, None]
weight = solid.astype(np.float64)
for r in (2, 4, 8, 16, 32):     # widening blurs: each transparent texel takes the nearest leaf colour
    f = np.dstack([gaussian_filter(fill[:, :, c] * weight, r) for c in range(3)])
    w = gaussian_filter(weight, r)
    take = (weight < .5) & (w > 1e-3)
    fill[take] = f[take] / w[take][:, None]
    weight = np.maximum(weight, take.astype(np.float64))
rgb = np.where(solid[:, :, None], rgb, fill)
Image.fromarray(np.dstack([rgb, alpha]).clip(0, 255).astype(np.uint8), 'RGBA').save(out)
print('leaf share', round(float((alpha > 115).mean()), 3))
