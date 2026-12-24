"""The 暖云 wordmark, redrawn clean (12-23, owner: "主界面暖云……噪点实在太多了").

The painted mark had cloth grain, dry-brush whiskers and a grey halo baked in. This keeps its letter shapes and nothing else:
the strokes are taken as a mask, healed and smoothed, and every colour, outline and the cloud, the sun and the curl are drawn
again from distances and curves. Five layers on one canvas so the title can move them apart. Each layer is computed only
inside its own window.

    python -B tools/ui/wordmark.py <old WarmMark.png> <out folder>
"""
import sys
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd
from skimage.measure import find_contours

K = 2                      # working scale over the 1774 x 887 canvas
W, H = 1774, 887


def lin(h):
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], np.float32)


def curve(points, step=1.0):
    """Catmull-Rom through the rows. None marks a corner: the curve stops there and starts again."""
    runs, run = [], []
    for p in points:
        if p is None:
            runs.append(run)
            run = [run[-1]]
        else:
            run.append(np.array(p, np.float64))
    if len(run) > 1:
        runs.append(run)
    out = []
    for r in runs:
        q = [2 * r[0] - r[1]] + r + [2 * r[-1] - r[-2]]
        for i in range(1, len(q) - 2):
            a, b, c, d = q[i - 1:i + 3]
            n = max(2, int(np.hypot(*(c - b)[:2]) / step))
            t = np.linspace(0, 1, n, endpoint=False)[:, None]
            out.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3))
        out.append(r[-1][None])
    return np.concatenate(out)


def cover(d, w=.5):
    """Coverage of the inside of a distance field, one canvas pixel wide at the edge."""
    return np.clip(.5 - d / (2 * w), 0, 1)


def sdf(mask, soft=1.3):
    """Signed distance in canvas pixels, negative inside, with the stair steps smoothed out."""
    d = nd.distance_transform_edt(~mask).astype(np.float32) - nd.distance_transform_edt(mask).astype(np.float32)
    return nd.gaussian_filter(d, soft) / K


def smooth(mask, rounds=3, sigma=3.2):
    m = mask.astype(np.float32)
    for _ in range(rounds):
        m = (nd.gaussian_filter(m, sigma) > .5).astype(np.float32)
    return m > .5


def iron(mask, wide=17, near=4.5):
    """Take the small waves out of a contour along its own length. Tips and corners, where that would pull the line away, stay."""
    out = Image.new('L', mask.shape[::-1])
    pen = ImageDraw.Draw(out)
    rings = []
    for c in find_contours(np.pad(mask, 1).astype(np.float32), .5):
        c = c[:-1] - 1
        if len(c) < 60:
            continue
        step = np.hypot(*np.diff(np.vstack([c, c[:1]]), axis=0).T)
        at = np.concatenate([[0], np.cumsum(step)])
        n = int(at[-1])
        c = np.stack([np.interp(np.arange(n), at, np.append(c[:, i], c[0, i])) for i in (0, 1)], 1)
        a, b = (np.stack([nd.gaussian_filter1d(c[:, i], g * K / 2, mode='wrap') for i in (0, 1)], 1) for g in (wide, near))
        k = nd.gaussian_filter1d(np.clip((np.hypot(*(a - b).T) - 2.2) / 4.5, 0, 1), 9, mode='wrap')
        k = np.clip(k * 1.6, 0, 1)[:, None]
        c = a * (1 - k) + b * k
        area = np.dot(c[:, 0], np.roll(c[:, 1], 1)) - np.dot(c[:, 1], np.roll(c[:, 0], 1))
        rings.append((abs(area), c))
    # largest first; a ring inside another one is a hole
    for _, c in sorted(rings, key=lambda r: -r[0]):
        y, x = np.clip(c[0].round().astype(int), 0, np.array(mask.shape) - 1)
        inside = np.asarray(out)[y, x] > 0
        pen.polygon([(q[1], q[0]) for q in c], fill=0 if inside else 255)
    return np.array(out) > 127


def disc(r):
    y, x = np.mgrid[-r:r + 1, -r:r + 1]
    return x * x + y * y <= r * r


def ramp(stops, t):
    t = np.clip(t, 0, 1)
    xs = [s[0] for s in stops]
    cols = np.array([lin(s[1]) for s in stops])
    return np.stack([np.interp(t, xs, cols[:, i]) for i in range(3)], -1).astype(np.float32)


CREAM, GOLD = lin('FFF8E6'), lin('EFAE4B')


class Layer:
    """One window of the canvas (canvas pixels), painted premultiplied at K times the size."""

    def __init__(self, x0, y0, x1, y1):
        self.box = x0, y0, x1, y1
        self.w, self.h = (x1 - x0) * K, (y1 - y0) * K
        self.c = np.zeros((self.h, self.w, 3), np.float32)
        self.a = np.zeros((self.h, self.w), np.float32)
        self.y = (np.arange(self.h, dtype=np.float32)[:, None] + .5) / K + y0
        self.x = (np.arange(self.w, dtype=np.float32)[None] + .5) / K + x0

    def cut(self, a):
        x0, y0, x1, y1 = self.box
        return a[y0 * K:y1 * K, x0 * K:x1 * K]

    def shape(self, points):
        im = Image.new('1', (self.w, self.h))
        ImageDraw.Draw(im).polygon([((x - self.box[0]) * K, (y - self.box[1]) * K) for x, y in curve(points)[:, :2]], fill=1)
        return np.array(im)

    def stroke(self, points):
        """A tapering brush stroke: (x, y, half width) rows."""
        im = Image.new('1', (self.w, self.h))
        d = ImageDraw.Draw(im)
        for x, y, r in curve(points, step=.7):
            x, y, r = (x - self.box[0]) * K, (y - self.box[1]) * K, max(r, .3) * K
            d.ellipse([x - r, y - r, x + r, y + r], fill=1)
        return np.array(im)

    def paint(self, cov, colour):
        colour = np.asarray(colour, np.float32)
        self.c *= (1 - cov)[..., None]
        self.c += colour * cov[..., None]
        self.a = self.a * (1 - cov) + cov
        return self

    def outlined(self, d, edge, drop):
        """Gold thickness to the lower right, then the cream outline."""
        lip = np.full_like(d, 1e3)
        for i in range(1, drop + 1):
            s, t = i * K, int(i * K * .72)
            lip[s:, t:] = np.minimum(lip[s:, t:], d[:-s, :d.shape[1] - t])
        self.paint(cover(lip - edge), GOLD)
        self.paint(cover(d - edge), CREAM)

    def image(self):
        h, w = self.h // K, self.w // K
        a = self.a.reshape(h, K, w, K).mean((1, 3))
        c = self.c.reshape(h, K, w, K, 3).mean((1, 3))
        rgb = np.divide(c, a[..., None], out=np.zeros_like(c), where=a[..., None] > 1e-4)
        # colour carried past the edge, so filtering never brings in a dark or grey rim
        far = nd.distance_transform_edt(a < .02, return_distances=False, return_indices=True)
        rgb = rgb[far[0], far[1]]
        return Image.fromarray(np.dstack([np.clip(rgb, 0, 255), a * 255]).round().astype(np.uint8), 'RGBA')


def main(src, out):
    im = Image.open(src).convert('RGBA').resize((W * K, H * K), Image.BICUBIC)
    r, g, b, a = (np.asarray(im.getchannel(i), np.float32) for i in range(4))
    green = (a > 128) & (g - r > -6) & (np.maximum(np.maximum(r, g), b) < 215) & (b < 200)
    value = r * .3 + g * .59 + b * .11
    del im, r, g, b, a

    def letters(name, box, extra, top, bottom):
        lay = Layer(*box)
        mask = lay.cut(green).copy()
        if name == 'cloudy':
            mask &= ~((lay.x > 1545) & (lay.y > 560))
        # fill the dry-brush gaps, drop the whiskers, round the contour
        mask = nd.binary_closing(np.pad(mask, 24), disc(7), iterations=1)[24:-24, 24:-24]
        mask = nd.binary_opening(mask, disc(4))
        mask = smooth(mask | extra(lay), 2, 7.5)
        label, n = nd.label(mask)
        keep = np.zeros(n + 1, bool)
        for i, (size, mid) in enumerate(zip(nd.sum_labels(mask, label, range(1, n + 1)), nd.center_of_mass(mask, label, range(1, n + 1))), 1):
            keep[i] = size > 900 * K * K and ((mid[1] / K + box[0] < 900) == (name == 'warm'))
        mask = iron(keep[label])
        d = sdf(mask)
        lay.outlined(d, 10.5, 9)
        t = (lay.y - top) / (bottom - top) + .10 * (lay.x / W - .5)
        ink = ramp([(0, '2F9079'), (.45, '1E7566'), (1, '0F564F')], t)
        # the broad brush light of the painting, everything finer than 26 px thrown away
        m = (mask & lay.cut(green)).astype(np.float32)
        small = [z[::4, ::4] for z in (m, m * lay.cut(value))]
        wide = nd.gaussian_filter(small[1], 26 * K / 4) / (nd.gaussian_filter(small[0], 26 * K / 4) + 1e-4)
        k = nd.zoom(np.clip((wide - 58) / 50, 0, 1), (mask.shape[0] / wide.shape[0], mask.shape[1] / wide.shape[1]), order=1)
        k = (k * k * (3 - 2 * k))[..., None] * .20
        lay.paint(cover(d), ink * (1 - k) + lin('6CC39B') * k)
        return lay, d

    done = {}
    # three places where the dry brush had split the edge in two
    done['warm'], _ = letters('warm', (40, 60, 972, 880), lambda l:
        l.stroke([(150, 330, 16), (172, 296, 16), (212, 270, 18), (270, 252, 22), (330, 232, 18)]) |
        l.stroke([(92, 640, 12), (98, 690, 16), (124, 716, 14), (156, 726, 12)]) |
        l.stroke([(420, 700, 26), (368, 752, 25), (312, 792, 20), (250, 822, 13), (196, 836, 7), (150, 838, 1.5)]), 90, 850)

    def extra(l):
        curl = l.stroke([(1500, 706, 57), (1525, 717, 43), (1556, 729, 29), (1590, 733, 20.5), (1625, 728, 16), (1655, 713, 14),
                         (1678, 687, 12.8), (1690, 656, 12.2), (1685, 632, 12), (1667, 617, 12), (1645, 612, 11.5),
                         (1621, 618, 10.5), (1603, 635, 9), (1596, 655, 8), (1601, 670, 5.6), (1614, 677, 3.6), (1631, 673, .8)])
        # what the cloud hides of the first stroke is drawn through, so the cloud can drift
        return curl | l.shape([(1010, 292), (1100, 262), (1190, 238), (1300, 224), (1400, 214), (1470, 214), (1500, 226), (1513, 246),
                               (1512, 280), None, (1300, 300), (1010, 320), None, (1010, 292)])
    lay, d = letters('cloudy', (840, 180, 1750, 870), extra, 210, 830)
    # one clean lick of light along the tail in place of the dry strands
    lick = lay.stroke([(1446, 724, .5), (1490, 740, 2.6), (1545, 748, 4.2), (1600, 740, 4), (1640, 718, 2.6), (1664, 688, .5)])
    lay.paint(cover(sdf(lick)) * cover(d + 3), lin('FFEFC2'))
    done['cloudy'] = lay

    cx, cy, rad = 449, 207, 119
    lay = Layer(310, 60, 590, 350)
    d = np.hypot(lay.x - cx, lay.y - cy) - rad
    d = np.maximum(d, lay.y - 262)   # nothing of it shows between the strokes further down
    lay.paint(cover(d - 10.5), CREAM)
    lay.paint(cover(d), ramp([(0, 'FF8F52'), (.5, 'FFB25E'), (1, 'FFDA8C')], np.broadcast_to((lay.y - (cy - rad)) / (2 * rad), d.shape)))
    done['sun'] = lay

    lay = Layer(200, 0, 540, 200)
    for ang, near, far, half in ((196, 148, 216, 8.5), (219, 146, 222, 10), (248.5, 146, 210, 9.5), (279, 146, 196, 8.5)):
        u, v = np.cos(np.radians(ang)), np.sin(np.radians(ang))
        rd = sdf(lay.stroke([(cx + u * (near + (far - near) * t), cy + v * (near + (far - near) * t), half * w)
                             for t, w in ((0, .42), (.3, .80), (.62, 1), (.86, .86), (1, .55))]))
        lay.paint(cover(rd - 5), CREAM)
        lay.paint(cover(rd), ramp([(0, 'FFC65A'), (1, 'F5A93F')], np.broadcast_to(lay.y / 220, rd.shape)))
    done['rays'] = lay

    # the cloud: its contour again as curves
    lay = Layer(1016, 34, 1736, 280)
    body = smooth(lay.shape(
        [(1036, 250), (1058, 224), (1090, 204), (1128, 193), (1165, 194), (1202, 202), (1238, 196), (1262, 184), None,
         (1264, 152), (1286, 124), (1322, 111), (1362, 119), None,
         (1379, 84), (1412, 62), (1458, 54), (1502, 66), (1533, 94), (1545, 126), (1539, 142), None,
         (1563, 130), (1592, 134), (1613, 153), (1618, 178), (1606, 199), None,
         (1626, 207), (1646, 201), (1660, 188), None, (1660, 204), (1650, 217), None,
         (1678, 213), (1700, 197), (1713, 171), None,
         (1709, 205), (1684, 234), (1642, 252), (1600, 258), (1558, 255), (1520, 243), (1498, 226),
         (1474, 217), (1446, 223), (1420, 238), (1396, 245), (1372, 241), (1350, 228), None,
         (1326, 242), (1292, 252), (1256, 255), (1216, 249), (1184, 235), (1152, 221), (1118, 214), (1078, 224), (1036, 250)]), 1, 2)
    d = sdf(body)
    lay.paint(cover(d - 9), CREAM)
    lay.paint(cover(d), lin('F0B04E'))
    # the gold line swells to the lower right, as a brush would
    s = int(1.6 * K)
    inner = np.full_like(d, 1e3)
    inner[:-s, :-s] = d[s:, s:]
    inner = np.maximum(d + 3.4, inner + 5.0)
    lay.paint(cover(inner), ramp([(0, 'FFFFFF'), (.55, 'FFFBF2'), (1, 'FCE7CC')], np.broadcast_to((lay.y - 60) / 190, d.shape)))
    shade = lay.stroke([(1300, 214, 6), (1392, 214, 16), (1452, 186, 26), (1500, 180, 20), (1580, 206, 12)]).astype(np.float32)
    lay.paint(np.clip(nd.gaussian_filter(shade, 13 * K) * .9, 0, .55) * cover(inner), lin('F6DCC4'))
    lines = np.zeros_like(body)
    for line in ([(1322, 183, .5), (1342, 174, 2.2), (1360, 183, 3.4), (1363, 201, 3.6), (1348, 217, 3.2), (1322, 229, 2.6), (1286, 237, 1.7), (1240, 239, .5)],
                 [(1408, 235, .5), (1438, 214, 2.2), (1472, 200, 3.2), (1503, 206, 3.6), (1532, 224, 3.6), (1566, 237, 3.2), (1606, 242, 2.6), (1652, 234, 1.6), (1688, 214, .5)],
                 [(1486, 80, .4), (1509, 95, 1.7), (1523, 118, 2.0), (1527, 138, .5)],
                 [(1574, 149, .4), (1592, 160, 1.6), (1598, 178, .5)]):
        lines |= lay.stroke(line)
    lay.paint(cover(sdf(lines, 1.0)) * cover(inner), lin('F0B04E'))
    done['cloud'] = lay

    whole = Image.new('RGBA', (W, H))
    for name in ('rays', 'sun', 'warm', 'cloudy', 'cloud'):
        lay = done[name]
        pic = lay.image()
        whole.alpha_composite(pic, lay.box[:2])
        x0, y0, x1, y1 = Image.fromarray((np.array(pic)[..., 3] > 2).astype(np.uint8) * 255).getbbox()
        # a clear rim, and sides in blocks of four for the texture compressor
        x0, y0, x1, y1 = x0 - 4, y0 - 4, x1 + 4, y1 + 4
        x1, y1 = x0 + (x1 - x0 + 3) // 4 * 4, y0 + (y1 - y0 + 3) // 4 * 4
        pic.crop((x0, y0, x1, y1)).save(f'{out}/Mark_{name}.png')
        print('%-7s x %4d y %4d  %4d x %4d' % (name, x0 + lay.box[0], y0 + lay.box[1], x1 - x0, y1 - y0))
    whole.save(f'{out}/WarmMark.png')


if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
