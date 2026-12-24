"""Clean replacements for the painted UI parts that had felt grain or were blown up from a few hundred pixels
(12-23, owner: "UI 方面，对比参考还是有小瑕疵" and "噪点太多"). Everything is drawn from shapes: flat colour, one darker lip,
no gloss, no fibre.

    python -B tools/ui/kit_art.py <out folder> [name ...]
"""
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

S = 4                      # drawn four times as large, then reduced


def rgb(h, a=255):
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (a,)


class Art:
    def __init__(self, w, h):
        self.w, self.h = w, h
        self.im = Image.new('RGBA', (w * S, h * S), (0, 0, 0, 0))

    def mask(self, draw):
        m = Image.new('L', self.im.size)
        draw(ImageDraw.Draw(m))
        return m

    def lay(self, mask, top, bottom=None, span=None, alpha=1.0):
        """Flat colour, or a plain vertical blend between two."""
        c0, c1 = np.array(rgb(top)[:3], float), np.array(rgb(bottom or top)[:3], float)
        y0, y1 = span or (0, self.h)
        t = np.clip((np.arange(self.h * S) / S - y0) / max(1, y1 - y0), 0, 1)[:, None, None]
        col = np.broadcast_to(c0 * (1 - t) + c1 * t, (self.h * S, self.w * S, 3))
        a = np.asarray(mask, float) * alpha
        self.im.alpha_composite(Image.fromarray(np.dstack([col, a]).round().astype(np.uint8), 'RGBA'))
        return self

    def poly(self, pts):
        return self.mask(lambda d: d.polygon([(x * S, y * S) for x, y in pts], fill=255))

    def pill(self, x0, y0, x1, y1, r):
        return self.mask(lambda d: d.rounded_rectangle([x0 * S, y0 * S, x1 * S, y1 * S], r * S, fill=255))

    def blobs(self, circles, base=None):
        def draw(d):
            for x, y, r in circles:
                d.ellipse([(x - r) * S, (y - r) * S, (x + r) * S, (y + r) * S], fill=255)
            if base:
                x0, y0, x1, y1, r = base
                d.rounded_rectangle([x0 * S, y0 * S, x1 * S, y1 * S], r * S, fill=255)
        return self.mask(draw)

    def line(self, pts, width):
        def draw(d):
            r = width * S / 2
            for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
                d.line([(x0 * S, y0 * S), (x1 * S, y1 * S)], fill=255, width=round(width * S))
            for x, y in pts:
                d.ellipse([x * S - r, y * S - r, x * S + r, y * S + r], fill=255)
        return self.mask(draw)

    def leaf(self, x, y, length, width, angle, light='A9CC6B', dark='86B24F'):
        """A leaf from its stalk at (x, y): two halves in two greens."""
        a = np.radians(angle)
        u, v = np.array([np.cos(a), np.sin(a)]), np.array([-np.sin(a), np.cos(a)])
        t = np.linspace(0, 1, 40)
        half = width * np.sin(np.pi * t ** .82) * (1 - .15 * t)
        spine = [(x, y) + u * length * k for k in t]
        one = [p + v * h for p, h in zip(spine, half)]
        two = [p - v * h for p, h in zip(spine, half)]
        self.lay(self.poly(one + spine[::-1]), dark)
        self.lay(self.poly(two + spine[::-1]), light)
        return self

    def cloud(self, x, y, s, rim='E9C98A', top='FFFFFF', low='FDEBD2', line=2.4):
        c = [(x - 26 * s, y + 3 * s, 13 * s), (x - 9 * s, y - 8 * s, 18 * s), (x + 13 * s, y - 3 * s, 15 * s), (x + 28 * s, y + 5 * s, 11 * s)]
        m = self.blobs(c, (x - 38 * s, y + 1 * s, x + 38 * s, y + 16 * s, 7.4 * s))
        self.lay(self.blobs([(p, q, r + line) for p, q, r in c],
                            (x - 38 * s - line, y + s - line, x + 38 * s + line, y + 16 * s + line, 7.4 * s + line)), rim)
        self.lay(m, top, low, (y - 22 * s, y + 16 * s))
        return self

    def save(self, path):
        im = self.im
        # premultiplied reduction: no dark rim round the light shapes
        a = np.asarray(im, np.float32) / 255
        a[..., :3] *= a[..., 3:]
        h, w = self.h, self.w
        a = a.reshape(h, S, w, S, 4).mean((1, 3))
        al = a[..., 3:]
        c = np.divide(a[..., :3], al, out=np.zeros_like(a[..., :3]), where=al > 1e-4)
        # a neighbour's colour in the clear pixels keeps bilinear filtering clean
        from scipy import ndimage as nd
        far = nd.distance_transform_edt(al[..., 0] < .02, return_distances=False, return_indices=True)
        c = c[far[0], far[1]]
        Image.fromarray((np.dstack([c, al]) * 255).round().astype(np.uint8), 'RGBA').save(path)


def arc(x0, x1, y, lift, n=60):
    t = np.linspace(0, 1, n)
    return [(x0 + (x1 - x0) * k, y - lift * (1 - (2 * k - 1) ** 2)) for k in t]


def ribbon(out):
    """The title band. Cut at 40 % and 60 % of its width by UiKit.Ribbon: everything between is straight."""
    w, h = 880, 456
    a = Art(w, h)
    band_top, band_low = 92, 330
    for side in (0, 1):
        f = (lambda x: x) if side == 0 else (lambda x: w - x)
        tail = [(f(18), 180), (f(150), 156), (f(150), 408), (f(18), 424), (f(74), 300)]
        a.lay(a.poly(tail), 'E8A33F', 'DD9330', (156, 424))
        a.lay(a.poly([(f(84), 326), (f(150), 326), (f(150), 406)]), 'B9741F')
    lip = a.pill(80, band_top, w - 80, band_low + 12, 34)
    a.lay(lip, 'DB9430')
    a.lay(a.pill(80, band_top, w - 80, band_low, 34), 'FBD27B', 'F6BE55', (band_top, band_low))
    # 12-24: no stitches. The middle is stretched with the length of the title, so their steps came out uneven.
    # a sprout behind the far end
    a.lay(a.line([(778, 98), (774, 76), (776, 60)], 7), '86B24F')
    a.leaf(776, 66, 52, 17, -148)
    a.leaf(776, 66, 58, 18, -36)
    a.save(f'{out}/header_ribbon_honey.png')


def sunkey(out):
    """The one big key of the title: honey, a cream rim, a cloud at one end and a leaf at the other. 1032 x 384 with clear space for them."""
    w, h = 1032, 384
    a = Art(w, h)
    x0, y0, x1, y1 = 76, 86, w - 76, h - 92
    r = (y1 - y0) / 2
    # blurred small: it carries no detail
    shade = a.pill(x0 + 2, y0 + 20, x1 - 2, y1 + 26, r).resize((w, h), Image.BOX).filter(ImageFilter.GaussianBlur(9)).resize((w * S, h * S), Image.BILINEAR)
    a.lay(shade, '6A4420', alpha=.26)
    body = a.pill(x0, y0, x1, y1, r)
    a.lay(a.pill(x0 - 9, y0 - 9, x1 + 9, y1 + 18, r + 9), 'FFF9E8')
    a.lay(a.pill(x0, y0, x1, y1 + 9, r), 'E59E33')
    a.lay(body, 'FFDB73', 'F9C04C', (y0, y1))
    a.lay(a.pill(x0 + 40, y0 + 13, x1 - 40, y0 + 25, 6), 'FFF1BE', alpha=.75)
    a.cloud(x1 - 38, y1 - 6, 1.62, 'F0C06A')
    a.cloud(x1 - 116, y1 + 18, .86, 'F0C06A', line=2)
    a.lay(a.line([(x0 + 60, y0 + 6), (x0 + 50, y0 - 14)], 7), '7FAE4B')
    a.leaf(x0 + 52, y0 - 8, 62, 20, -162)
    a.leaf(x0 + 52, y0 - 8, 66, 21, -58)
    a.save(f'{out}/SunKey.png')


def pattern(out):
    """A quiet print for sheets: white clouds and sprouts on clear ground, repeating in both directions."""
    n = 512
    a = Art(n, n)
    def wrapped(draw, x, y):
        for dx in (-n, 0, n):
            for dy in (-n, 0, n):
                if -80 < x + dx < n + 80 and -80 < y + dy < n + 80:
                    draw(x + dx, y + dy)
    def cloud(x, y, s=1.0):
        m = a.blobs([(x - 24 * s, y + 4 * s, 12 * s), (x - 6 * s, y - 7 * s, 17 * s), (x + 17 * s, y + 0 * s, 14 * s)],
                    (x - 36 * s, y + 0 * s, x + 32 * s, y + 15 * s, 7.4 * s))
        a.lay(m, 'FFFFFF')
    def sprout(x, y):
        a.lay(a.line([(x, y + 20), (x, y)], 4.4), 'FFFFFF')
        a.leaf(x, y + 3, 30, 9, -150, 'FFFFFF', 'FFFFFF')
        a.leaf(x, y + 3, 30, 9, -30, 'FFFFFF', 'FFFFFF')
    def star(x, y, r=9):
        t = np.linspace(0, 2 * np.pi, 80, endpoint=False)
        k = r * (.32 + .68 * np.abs(np.cos(2 * t)) ** 2.6)
        a.lay(a.poly(list(zip(x + k * np.cos(t), y + k * np.sin(t)))), 'FFFFFF')
    for x, y, s in ((92, 84, 1.05), (348, 84 + 128, .92), (92 + 128, 84 + 256, 1.05), (92 + 384, 84 + 384, .92)):
        wrapped(lambda p, q, s=s: cloud(p, q, s), x, y)
    for x, y in ((222, 70), (476, 196), (92, 322), (346, 450)):
        wrapped(sprout, x, y)
    for x, y in ((350, 64), (222, 206), (476, 330), (92, 462)):
        wrapped(star, x, y)
    a.save(f'{out}/pattern_clouds_sprouts_cream.png')


PARTS = {'ribbon': ribbon, 'sunkey': sunkey, 'pattern': pattern}

if __name__ == '__main__':
    out = sys.argv[1]
    for name in sys.argv[2:] or PARTS:
        PARTS[name](out)
        print(name)
