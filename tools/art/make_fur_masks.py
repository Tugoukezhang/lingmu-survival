# 12-06 (质感大修 2, owner: "宠物毛发，还有那个 boss 毛发一定要做好"): where the fur shells (Shaders/LingmuFurShell.shader) may
# grow, as a 512 px mask per model atlas (white = fur), Resources/Textures/Fur/<texture name>_fur.png. No fur on:
#   - the eyes: where the eyes-closed atlas differs from the open one (the blink textures), widened;
#   - pupils, noses, mouths: the darkest paint;
#   - the boss's gold (collar, bells, lantern, wing tips): saturated yellow. Not on the pets: the fox's fur is yellow-orange.
#   python tools/art/make_fur_masks.py
import glob, os, colorsys
import numpy as np
from PIL import Image, ImageFilter

ROOT = os.path.join(os.path.dirname(__file__), '..', '..', 'unity', 'Assets')
OUT = os.path.join(ROOT, 'Resources', 'Textures', 'Fur')
MODELS = {'P00_fox': {}, 'P02_pup': {}, 'P03_acorn': {}, 'P05_starbear': {}, 'P06_shadecat': {'dark': .06},
          'B01_fog_guardian': {'gold': True, 'dark': .44}}
N = 1024

def load(p):
    return np.asarray(Image.open(p).convert('RGB').resize((N, N), Image.LANCZOS)).astype(np.float64) / 255

def grow(mask, px, blur):
    im = Image.fromarray((mask * 255).astype(np.uint8))
    if px: im = im.filter(ImageFilter.MaxFilter(px * 2 + 1))
    if blur: im = im.filter(ImageFilter.GaussianBlur(blur))
    return np.asarray(im).astype(np.float64) / 255

for name, opt in MODELS.items():
    texs = sorted(glob.glob(os.path.join(ROOT, 'Art', 'Characters', name, 'Textures', '*.jpg')))
    base = [t for t in texs if 'eyes_closed' not in t][0]
    closed = [t for t in texs if 'eyes_closed' in t]
    a = load(base)
    lum = a @ np.array([.3, .59, .11])
    no = np.zeros((N, N))
    if closed:
        diff = np.abs(a - load(closed[0])).sum(-1)
        no = np.maximum(no, grow((diff > .10).astype(np.float64), 5, 2))   # 建议
    no = np.maximum(no, grow((lum < opt.get('dark', .17)).astype(np.float64), 2, 1.2))
    if opt.get('gold'):
        hsv = np.vectorize(colorsys.rgb_to_hsv, otypes=[float, float, float])(a[..., 0], a[..., 1], a[..., 2])
        h, s, v = hsv
        gold = (h > 30 / 360) & (h < 60 / 360) & (s > .42) & (v > .5)
        no = np.maximum(no, grow(gold.astype(np.float64), 2, 1.2))
    fur = np.clip(1 - no, 0, 1)
    img = Image.fromarray((fur * 255).astype(np.uint8), 'L').resize((512, 512), Image.LANCZOS)
    stem = os.path.splitext(os.path.basename(base))[0]
    img.save(os.path.join(OUT, stem + '_fur.png'))
    print(name, stem[:40], 'fur share', round(float(fur.mean()), 3))
