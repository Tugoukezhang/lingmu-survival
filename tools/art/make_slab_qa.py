# 12-05 (质感大修, owner: "石板路是大问题，极其的丑"): the stepping stones were pale flat discs with a code-made mottle.
# GPT painted four stone faces as a 2x2 atlas (D:/ClaudeTools/ai/qa1/slab_raw.png). Fit it to 512x512, pull every cell
# down to a mid value (the path around them is pale sand, so a stone has to be darker and cooler to read), and even out
# each cell's broad light so a stone has no baked light direction; IslandTerrain.BuildStones maps one cell per stone.
#   python tools/art/make_slab_qa.py <raw.png> <out.png>
import sys
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

raw, out = sys.argv[1:3]
N = 512
img = np.asarray(Image.open(raw).convert('RGB').resize((N, N), Image.LANCZOS)).astype(np.float64) / 255
h = N // 2
TARGET = .70   # 建议: mean luminance of a stone face (the dirt path is ~.75)
# 12-06 (2nd, owner: "像斑点一样的石板"): the paving now sits in dark soil joints (IslandTerrain.StoneSeat), so the stones no
# longer need to be cold to read. Warm cream-grey like the town plaza, each cell a slightly different stone.
CAST = [np.array([.030, .012, -.030]), np.array([.020, .010, -.016]), np.array([.024, .010, -.026]), np.array([.016, .016, -.020])]
for ci, (cy, cx) in enumerate([(0, 0), (0, h), (h, 0), (h, h)]):
        c = img[cy:cy + h, cx:cx + h]
        lum = c @ np.array([.3, .59, .11])
        broad = gaussian_filter(lum, 40, mode='reflect')
        c = c * (lum.mean() / np.maximum(broad, 1e-3))[..., None]   # flatten the cell's broad light
        lum = c @ np.array([.3, .59, .11])
        detail = lum - lum.mean()
        c = c - lum.mean() + TARGET + detail[..., None] * .6           # mid value, details a little stronger
        # most of the colour kept, then each cell's own warm (or one cooler) cast
        grey = (c @ np.array([.3, .59, .11]))[..., None]
        c = grey + (c - grey) * .7 + CAST[ci]                          # 建议
        # dirt-tinted rim: each stone is mapped from its cell's centre, so the cell's outer ring lands on its edge
        yy, xx = np.mgrid[0:h, 0:h]
        rr = np.hypot(xx - (h - 1) / 2, yy - (h - 1) / 2) / (h / 2)
        edge = np.clip((rr - .52) / .42, 0, 1) ** 1.3 * .42                   # 建议
        c = c * (1 - edge[..., None]) + np.array([.47, .40, .31]) * edge[..., None]
        img[cy:cy + h, cx:cx + h] = c
Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8), 'RGB').save(out)
print('cell means', [round(float((img[y:y + h, x:x + h] @ np.array([.3, .59, .11])).mean()), 3) for y in (0, h) for x in (0, h)])
