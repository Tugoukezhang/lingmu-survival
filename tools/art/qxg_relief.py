# // 12-13 (QX-G, ground/stone): Bake periodic numeric masks for IslandTop. No source art or reference pixels are read. 建议
"""python -B tools/art/qxg_relief.py (numpy, scipy, Pillow). RG value residuals, BA XZ slope."""
from pathlib import Path
import math
import numpy as np
from scipy.ndimage import gaussian_filter
from PIL import Image

root = Path(__file__).resolve().parents[2]
size = 1024
rng = np.random.default_rng(121309)
roll = rng.uniform


# // 12-13 (QX-G, ground/stone): Wrap the actual dab rather than cross-fading opposite edges. 建议
def dab(field, x, y, a, length, width, weight, taper=0., bow=0.):
    c, s = math.cos(a), math.sin(a)
    radius = math.ceil(length + 1.7 * width)
    ix = np.arange(round(x)-radius, round(x)+radius+1)
    iy = np.arange(round(y)-radius, round(y)+radius+1)
    u, v = ix-x, iy[:, None]-y
    t = (u*c+v*s)/length
    w = ((v*c-u*s)/width - bow*(1-t*t))/np.maximum(.24, 1+taper*t)
    field[np.ix_(iy % size, ix % size)] += weight * np.clip((1-t*t-w*w)*3.4, 0, 1)


# // 12-13 (QX-G, ground/stone): Fans travel in families with a dark seat and a broken lit shoulder. Leave negative space. 建议
def tufts():
    field = np.zeros((size, size), np.float32)
    for _ in range(112):
        x, y = roll(0, size, 2)
        direction = roll(-1.85, -.8)
        for j in range(rng.integers(2, 6)):
            scale = roll(.52, 1.16) * (1 if j == 0 else .76)
            px, py = x+roll(-52, 52), y+roll(-28, 28)
            value = roll(.54, 1)
            dab(field, px, py+2, direction+1.35, 23*scale, 8*scale, -.39*value)
            for k in range(-1, 2):
                a = direction + k*roll(.46, .82)
                r = scale * (roll(13, 20) if k == 0 else roll(8, 14))
                cx, cy = px+r*.71*math.cos(a), py+r*.71*math.sin(a)
                dab(field, cx, cy, a, r, scale*roll(4, 7), value*roll(.37, .88), -.49, k*.26)
                if k == 0:
                    dab(field, cx+scale*2, cy+1, a, r*.71, 1.7*scale, -.32*value, -.52)
    return field


# // 12-13 (QX-G, ground/stone): Compress paired pebbles and dry brush drag into a second field, with no colour shift. 建议
def crumbs():
    field = np.zeros((size, size), np.float32)
    for _ in range(190):
        x, y = roll(0, size, 2)
        a = roll(-.6, .45)
        dab(field, x, y, a, roll(19, 53), roll(6, 16), roll(-.23, .17), .28, .25)
        for j in range(rng.integers(1, 5)):
            px, py = x+roll(-40, 40), y+roll(-18, 18)
            r = roll(6, 16) * (1 if j == 0 else .53)
            w = r*roll(.5, .9)
            dab(field, px+1, py+2, a, r*1.19, w*1.23, -.54, .13)
            dab(field, px, py, a, r, w, .79, .13)
            dab(field, px-r*.13, py-w*.37, a, r*.70, w*.41, .47, .24)
    return field


# // 12-13 (QX-G, ground/stone): Centre value at half, pack signed slopes with V increasing toward the top of the PNG. 建议
def bake():
    turf = gaussian_filter(tufts(), 1.2, mode="wrap")
    grit = gaussian_filter(crumbs(), 1.15, mode="wrap")
    height = gaussian_filter(grit, 1.8, mode="wrap")
    dx = np.roll(height, 2, axis=1)-np.roll(height, -2, axis=1)
    dz = np.roll(height, -2, axis=0)-np.roll(height, 2, axis=0)
    channels = np.stack((turf-turf.mean(), grit-grit.mean(), dx, dz), axis=-1)
    data = np.clip(np.rint(127.5 + channels*[125, 146, 212, 212]), 0, 255).astype(np.uint8)
    assert max(abs(data.mean(axis=(0, 1))-127.5)) < 1.5
    print("mean/std", data.mean((0, 1)), data.std((0, 1)))
    Image.fromarray(data).save(root/"unity/Assets/Resources/Textures/Ground/QxgRelief.png")


if __name__ == "__main__":
    bake()
