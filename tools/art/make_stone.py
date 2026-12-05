# Sunlit Studio Ghibli sandstone & clover-moss boulder texture (unity/Assets/Art/Stone/):
# Rock meshes map u around (0..1 periodic) and v from bottom (0) to top (1).
# Painted to match 05_游戏内HUD.jpg: warm golden-ochre & buff sandstone facets below, soft painterly gouache strata,
# and lush sunlit emerald-to-chartreuse moss creeping over the top crown.
#   stone.png / stone_n.png   python tools/art/make_stone.py <out_dir>
import sys, os
import numpy as np
from PIL import Image

out = sys.argv[1] if len(sys.argv) > 1 else 'unity/Assets/Art/Stone'
os.makedirs(out, exist_ok=True)
rng = np.random.default_rng(20261127)
W, H = 1024, 512
fx = np.fft.fftfreq(W)[None, :]
fy = np.fft.fftfreq(H)[:, None]

def noise(s):
    b = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((H, W))) * np.exp(-2 * (np.pi * s) ** 2 * (fx ** 2 + fy ** 2))))
    return (b - b.min()) / max(b.max() - b.min(), 1e-8)

def smooth(a, b, x):
    t = np.clip((x - a) / np.maximum(b - a, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)

v = (np.arange(H)[::-1] / (H - 1))[:, None] * np.ones((1, W))  # 0 at bottom, 1 at top
big, mid, brush, fine = noise(28), noise(10), noise(4.2), noise(1.6)
height = 0.48 * big + 0.30 * mid + 0.14 * brush + 0.08 * fine

# Warm Studio Ghibli sunlit sandstone palette (inspired by 05_游戏内HUD.jpg boulders)
stone_shadow = np.array([0.58, 0.46, 0.36])   # warm umber-taupe shadow
stone_mid    = np.array([0.76, 0.63, 0.47])   # warm buff ochre
stone_sun    = np.array([0.90, 0.79, 0.60])   # sunlit golden cream-sandstone
stone_rose   = np.array([0.73, 0.57, 0.46])   # subtle warm terracotta mineral blush

# Soft painterly gouache stepped facets instead of raw perlin grey
t_face = smooth(0.20, 0.78, height + 0.12 * (v - 0.35))
t_step = 0.65 * t_face + 0.35 * (np.floor(t_face * 5.0 + 0.5) / 5.0)
col = stone_shadow + (stone_mid - stone_shadow) * smooth(0.0, 0.55, t_step)[..., None]
col = col + (stone_sun - stone_mid) * smooth(0.45, 1.0, t_step)[..., None]

# Mineral gouache wash & subtle horizontal sedimentary brush strata
wash = noise(38)[..., None]
col = col * (1.0 - 0.22 * wash) + stone_rose * (0.22 * wash)
strata = np.sin((v + 0.05 * (big - 0.5)) * np.pi * 9.0) * 0.5 + 0.5
col *= 0.96 + 0.07 * strata[..., None]

# Subtle warm mineral flecks (never harsh black pepper)
speck = (fine > 0.86)[..., None]
col = np.where(speck, col * np.array([0.88, 0.84, 0.79]), col)
glint = (fine < 0.10)[..., None]
col = np.where(glint, np.minimum(1.0, col * 1.06), col)

# Soft warm crevices & ground-hugged base shade
crev = smooth(0.28, 0.10, height)[..., None]
col = col * (1.0 - 0.24 * crev) + np.array([0.44, 0.34, 0.28]) * (0.24 * crev)
base_ao = smooth(0.18, 0.0, v)[..., None]
col = col * (1.0 - 0.18 * base_ao) + np.array([0.42, 0.46, 0.32]) * (0.18 * base_ao)

# Moss cap over the top. 12-05 (review: "the same streaky green starburst on both domes reads like melon rind"):
# the rock UVs wrap u around the dome, so every column meets at the crown and fine moss detail turned into radial
# strands. Now: soft sage (not emerald), an uneven edge so it reads as two or three patches creeping down one side,
# and the moss detail fades to a flat tone towards the crown where the columns converge.
patch = smooth(0.25, 0.75, big)                                    # low-frequency, periodic in u: which sides get moss
moss_line = 0.74 - 0.16 * patch + 0.05 * (mid - 0.5) * 2.0 + 0.03 * (brush - 0.5)   # 建议
moss = smooth(moss_line - 0.03, moss_line + 0.03, v)[..., None]
moss_shade = np.array([0.42, 0.56, 0.36])   # 建议：鼠尾草绿
moss_mid   = np.array([0.53, 0.66, 0.41])
moss_sun   = np.array([0.65, 0.75, 0.48])
crown = smooth(0.66, 0.86, v)                                      # where u converges: no fine detail
mt = smooth(0.20, 0.90, 0.25 * brush + 0.75 * mid)
mt = (mt * (1 - crown) + 0.55 * crown)[..., None]
moss_col = moss_shade + (moss_mid - moss_shade) * smooth(0.0, 0.6, mt) + (moss_sun - moss_mid) * smooth(0.5, 1.0, mt)
# Tiny cream clover-bud flecks on top of moss
buds = ((fine > 0.92) & (v > moss_line + 0.05) & (v < 0.70))[..., None]
moss_col = np.where(buds, np.array([0.96, 0.94, 0.76]), moss_col)
# Soft warm moss rim transition
rim = ((v > moss_line - 0.045) & (v < moss_line + 0.01))[..., None]
col = np.where(rim, col * 0.92, col)
col = col * (1.0 - moss) + moss_col * moss

Image.fromarray((np.clip(col, 0, 1) * 255).astype(np.uint8), 'RGB').save(os.path.join(out, 'stone.png'))
h2 = height * 0.75 + moss[..., 0] * (0.10 + 0.08 * brush * (1 - crown))
gy, gx = np.gradient(h2)
n = np.dstack([-gx * 9.0, -gy * 9.0, np.ones_like(gx)])
n /= np.linalg.norm(n, axis=2, keepdims=True)
Image.fromarray(((n * 0.5 + 0.5) * 255).astype(np.uint8), 'RGB').save(os.path.join(out, 'stone_n.png'))
print('Ghibli sandstone & moss textures written to', out)
