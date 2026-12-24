# 12-23 (Claude, owner: "人物面部表情、贴图很差劲，尤其是npc"): draws what LingmuToon paints on a face: lashes, brows, cheeks (FaceBrush), the iris (Iris)
# and the mouths (Murmur for the residents, Vowels for the traveller). The old sheets were painted with a dry brush; at the size of a face on a phone that
# is grain. These are clean shapes with soft colour inside. Cell centres and scales are those of the shader (Portrait, FaceDab, the mouth block in frag).
#   python -B tools/art/face_art.py <out folder> [--only FaceBrush] [--look picture.jpg]
# --look draws the faces as the shader does, on a flat head, so that a change can be judged without the engine.
import sys, os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

N, SS = 1024, 3


def hexc(h): return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])
def smooth(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def curve(pts, closed=False, n=24):
    # Catmull-Rom through the points
    p = np.array(pts, float); out = []
    m = len(p); idx = range(m if closed else m - 1)
    for i in idx:
        a = p[(i - 1) % m] if closed or i > 0 else 2 * p[0] - p[1]
        b, c = p[i], p[(i + 1) % m]
        d = p[(i + 2) % m] if closed or i + 2 < m else 2 * p[-1] - p[-2]
        for t in np.linspace(0, 1, n, endpoint=False):
            out.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    if not closed: out.append(p[-1])
    return np.array(out)


class Sheet:
    def __init__(s, w, h):
        s.w, s.h = w, h; s.rgb = np.zeros((h, w, 3)); s.a = np.zeros((h, w))
        s.cx, s.cy, s.ux, s.uy = 0, 0, 1, 1

    def cell(s, u, v, ux, uy):               # centre of the cell and one drawing unit, both in texture coordinates (v up)
        s.cx, s.cy, s.ux, s.uy = u * s.w, (1 - v) * s.h, ux * s.w, uy * s.h
        y, x = np.mgrid[0:s.h, 0:s.w]; s.X = (x + .5 - s.cx) / s.ux; s.Y = -(y + .5 - s.cy) / s.uy
        return s

    def mask(s, *polys):
        px = [np.stack([s.cx + np.asarray(p)[:, 0] * s.ux, s.cy - np.asarray(p)[:, 1] * s.uy], 1) for p in polys]; every = np.concatenate(px)      # only the box the shape fills
        x0, y0 = np.maximum(np.floor(every.min(0)).astype(int) - 2, 0); x1, y1 = np.minimum(np.ceil(every.max(0)).astype(int) + 2, (s.w, s.h)); out = np.zeros((s.h, s.w))
        im = Image.new('L', ((x1 - x0) * SS, (y1 - y0) * SS), 0); d = ImageDraw.Draw(im)
        for p in px: d.polygon([((x - x0) * SS, (y - y0) * SS) for x, y in p], fill=255)
        out[y0:y1, x0:x1] = np.asarray(im.resize((x1 - x0, y1 - y0), Image.BOX), float) / 255; return out

    def stroke(s, pts, widths, n=24):        # a line whose width follows `widths` (same count as pts), round ends
        c = curve(pts, n=n); t = np.linspace(0, 1, len(c)); w = np.interp(t, np.linspace(0, 1, len(widths)), widths)
        w = np.convolve(np.pad(w, 9, mode='edge'), np.ones(19) / 19, 'valid') if len(widths) > 2 else w
        g = np.gradient(c, axis=0); k = np.stack([-g[:, 1], g[:, 0]], 1); k /= np.linalg.norm(k, axis=1, keepdims=True) + 1e-9
        body = np.concatenate([c + k * w[:, None] / 2, (c - k * w[:, None] / 2)[::-1]])
        a = np.linspace(0, 2 * np.pi, 28)
        ends = [np.stack([p[0] + np.cos(a) * r / 2, p[1] + np.sin(a) * r / 2], 1) for p, r in ((c[0], w[0]), (c[-1], w[-1]))]
        return s.mask(body, *ends)

    def lay(s, m, colour, alpha=1.0):        # normal "over" with straight alpha
        colour = np.broadcast_to(colour, s.rgb.shape); m = np.clip(m * alpha, 0, 1); out = m + s.a * (1 - m)
        k = np.where(out > 1e-6, m / np.maximum(out, 1e-6), 0)[..., None]
        s.rgb = s.rgb * (1 - k) + colour * k; s.a = out

    def blur(s, m, px): return np.asarray(Image.fromarray((np.clip(m, 0, 1) * 255).astype('uint8')).filter(ImageFilter.GaussianBlur(px)), float) / 255

    def save(s, path):
        # colour of the nearest ink under the clear pixels, or the smaller mip sizes mix in black
        rgb, a = s.rgb.copy(), s.a.copy(); im = Image.fromarray((np.clip(np.dstack([rgb * a[..., None], a]), 0, 1) * 255).astype('uint8'), 'RGBA')
        for r in (4, 12, 32, 80):
            f = np.asarray(im.filter(ImageFilter.GaussianBlur(r)), float) / 255; empty = a < .004
            fill = f[..., :3] / np.maximum(f[..., 3:], 1e-4); ok = empty & (f[..., 3] > .012) & (rgb.sum(2) == 0); rgb[ok] = np.clip(fill[ok], 0, 1)
        out = (np.clip(np.dstack([rgb, a]), 0, 1) * 255 + .5).astype('uint8'); Image.fromarray(out, 'RGBA').save(path, optimize=True); return out


LASH, LASH_END = hexc('351910'), hexc('7A3A26')


def face_brush():
    s = Sheet(N, N)
    # ---- the open eye: right is the outer corner. One unit = half the width (shader: lid * (.149, .176))
    s.cell(.229, .728, .149, .176)
    inner = [(.955, -.13), (.90, .12), (.77, .37), (.50, .585), (.12, .69), (-.32, .645), (-.68, .43), (-.89, .13), (-.975, -.15)]
    lower = [(-.975, -.15), (-.90, -.45), (-.67, -.70), (-.28, -.845), (.16, -.86), (.57, -.735), (.86, -.45), (.955, -.13)]
    white = s.mask(np.concatenate([curve(inner), curve(lower)]))
    under = np.interp(s.X.ravel(), curve(inner)[::-1, 0], curve(inner)[::-1, 1]).reshape(s.X.shape) - s.Y     # how far below the lash
    c = hexc('FFFAF2') * (1 - .0 * under[..., None]); shade = 1 - smooth(-.02, .52, under)
    c = c + (hexc('C3B3C6') - c) * (shade * .92)[..., None]
    corner = smooth(.62, .98, np.abs(s.X)) * .45; c = c + (hexc('EFC9C0') - c) * corner[..., None]
    s.lay(white, c)
    # lash: a full band that thins towards the nose and ends in two flicks
    outer = [(-1.00, -.20), (-.985, .10), (-.83, .46), (-.50, .755), (-.04, .895), (.42, .84), (.78, .61)]
    flick = [(.78, .61), (.95, .47), (1.12, .43), (1.33, .52)]
    back = [(1.33, .52), (1.20, .31), (1.09, .235)]
    second = [(1.09, .235), (1.19, .215), (1.28, .245)]; ret = [(1.28, .245), (1.16, .08), (1.01, -.04), (.955, -.16)]
    lash = np.concatenate([curve(outer), curve(flick), curve(back), curve(second), curve(ret), curve(inner)])
    end = np.clip(smooth(.62, 1.25, s.X) + smooth(.70, 1.0, -s.X) * .8, 0, 1) * .75
    light = smooth(.10, .02, np.abs(s.Y - (.80 - .36 * (s.X - .02) ** 2))) * smooth(.55, .1, np.abs(s.X + .12)) * .22      # a soft sheen along the band
    s.lay(s.mask(lash), LASH + (LASH_END - LASH) * np.clip(end + light, 0, 1)[..., None])
    # lower rim: a fine line all along, fuller at the outer corner; without it the iris ends on the cheek like a cut
    s.lay(s.stroke([(-.965, -.20), (-.90, -.46), (-.67, -.715), (-.28, -.865), (.16, -.88), (.57, -.755), (.88, -.46), (.99, -.10)], [.028, .034, .032, .030, .034, .046, .060, .064]), LASH_END + (hexc('A8604A') - LASH_END) * smooth(.55, -.35, s.X)[..., None], .90)
    # the fold of the upper lid
    s.lay(s.stroke([(-.56, .93), (-.20, 1.045), (.22, 1.055), (.62, .915), (.90, .70)], [.010, .030, .036, .030, .008]), hexc('5E2415'), .50)

    # ---- the shut eye (e.x * .202, arc * .204), an arch; the shader turns it over for a blink
    s.cell(.750, .740, .202, .204)
    arch = s.stroke([(-.98, -.235), (-.74, .06), (-.36, .285), (.06, .355), (.46, .255), (.78, .02), (.94, -.17)], [.045, .100, .140, .155, .150, .125, .070], 30)
    tips = [s.stroke([(.74, .07), (.94, -.02), (1.09, .015)], [.10, .062, .008]), s.stroke([(.86, -.07), (1.00, -.165), (1.125, -.175)], [.085, .052, .008])]
    m = np.maximum(arch, np.maximum(*tips)); end = np.clip(smooth(.58, 1.1, s.X) + smooth(.6, 1.0, -s.X), 0, 1) * .75
    s.lay(m, LASH + (LASH_END - LASH) * end[..., None])

    # ---- the brow: full at the nose, a point at the temple (offsets in texture units)
    s.cell(.251, .265, 1, 1)
    m = s.stroke([(-.196, -.046), (-.120, .000), (-.030, .031), (.070, .026), (.176, -.030)], [.040, .054, .050, .036, .006], 34)
    # two hairs stand out at the start
    m = np.maximum(m, np.maximum(s.stroke([(-.182, -.022), (-.150, .028), (-.128, .040)], [.020, .014, .003]), s.stroke([(-.140, .012), (-.104, .052), (-.080, .060)], [.018, .012, .003])))
    s.lay(s.blur(m, 1.1), hexc('6E3D28') + (hexc('8E5638') - hexc('6E3D28')) * smooth(.02, .19, s.X)[..., None])

    # ---- the cheek: a breath of pink, three light strokes
    s.cell(.743, .250, 1, 1)
    r = (s.X / .118) ** 2 + (s.Y / .082) ** 2; glow = np.exp(-r * .92) * smooth(.222, .17, np.abs(s.X)) * smooth(.190, .14, np.abs(s.Y))
    s.lay(glow, hexc('F68E86'), .96)
    for i in (-1, 0, 1): s.lay(s.blur(s.stroke([(i * .040 - .014, -.026), (i * .040 + .014, .026)], [.0075, .0060]), 1.6), hexc('E5625F'), .62)
    return s


def iris():
    s = Sheet(N, N); s.cell(.494, .496, .372, .372); x, y = s.X, s.Y; r = np.hypot(x, y); a = np.arctan2(y, x)
    top, mid, low = hexc('3A170C'), hexc('9A4A1C'), hexc('F2A24A')
    c = top + (mid - top) * smooth(.78, .02, y)[..., None]; c = c + (low - c) * smooth(.22, -.86, y)[..., None]
    # soft petals round the pupil, stronger where the light falls in
    petals = (np.sin(a * 23 + .6 * np.sin(a * 5)) * .6 + np.sin(a * 37 + 1.3) * .4) * smooth(.40, .62, r) * smooth(.95, .74, r) * smooth(.35, -.55, y)
    c = c * (1 + .115 * petals[..., None])
    # the light collects in a crescent opposite the window
    cres = smooth(.50, .70, r) * smooth(.92, .78, r) * smooth(-.18, -.72, y / np.maximum(r, 1e-6)); c = c + (hexc('FFD688') - c) * (.62 * cres)[..., None]
    ring = smooth(.60, .44, np.hypot(x / .96, (y - .04) / 1.08)); c = c * (1 - .42 * ring[..., None])
    pupil = smooth(.435, .375, np.hypot(x / .92, (y - .05) / 1.10)); c = c + (hexc('1C0904') - c) * pupil[..., None]
    rim = smooth(.83, .965, r); c = c + (hexc('2E1109') - c) * (.86 * rim)[..., None]
    s.lay(smooth(1.004, .990, r), c)
    return s


DARK, DEEP, GUM, TONGUE, TEETH = hexc('54241A'), hexc('6E1A22'), hexc('A93A3E'), hexc('F28C82'), hexc('FFF8EF')


def mouth(s, top, bottom, teeth=0.0, tongue=.45, line=.092):
    # top: from the left corner to the right one; bottom: back again
    t, b = curve(top), curve(bottom); shape = np.concatenate([t, b]); m = s.mask(shape)
    lo, hi = shape[:, 1].min(), shape[:, 1].max(); k = np.clip((s.Y - lo) / (hi - lo), 0, 1)
    s.lay(m, GUM + (DEEP - GUM) * smooth(.25, .95, k)[..., None])
    if tongue > 0:
        w = shape[:, 0].max(); cx, cy = 0, lo - .10 * (hi - lo); ry = tongue * (hi - lo) + .10 * (hi - lo); rx = w * .66
        d = np.hypot((s.X - cx) / rx, (s.Y - cy) / ry); d2 = np.hypot((s.X - .10 * w) / (rx * .52), (s.Y - cy - .12 * ry) / (ry * .62))
        c = TONGUE + (hexc('FFB4A6') - TONGUE) * (smooth(1.0, .2, d2) * .85)[..., None]
        s.lay(m * smooth(1.02, .97, d), c)
    if teeth > 0:
        edge = np.interp(s.X.ravel(), t[:, 0], t[:, 1]).reshape(s.X.shape) - s.Y; w = t[:, 0].max()
        depth = teeth * np.sqrt(np.clip(1 - (s.X / (w * .97)) ** 2, 0, 1))
        s.lay(m * smooth(.012, -.012, edge - depth), TEETH + (hexc('E3CFCB') - TEETH) * smooth(.55, 1.0, np.abs(s.X) / w)[..., None])
    n = len(t); wt = [line * f for f in (1.0, 1.15, .95, .85, .95, 1.15, 1.0)]
    s.lay(s.stroke(top, wt), DARK); s.lay(s.stroke(bottom, [line * f for f in (1.0, .72, .62, .60, .62, .72, 1.0)]), DARK)


def smile(s, pts, w=.112, lip=.30, down=-.47):
    s.lay(s.blur(s.stroke([(-lip, down + .035), (0, down), (lip, down + .035)], [.02, .085, .02]), 2.2), hexc('C9806C'), .42)
    s.lay(s.stroke(pts, [w * .55, w * .92, w, w * .92, w * .55], 30), DARK)


def murmur():
    s = Sheet(1536, 1024)
    s.cell(.166, .724, .132, .206)
    smile(s, [(-.80, .165), (-.46, -.045), (0, -.135), (.46, -.045), (.80, .165)])
    for k in (-1, 1): s.lay(s.stroke([(k * .755, .225), (k * .835, .150), (k * .865, .075)], [.020, .058, .016]), DARK, .85)      # the corner tucks into the cheek
    s.cell(.498, .710, .118, .206)
    mouth(s, [(-.60, .20), (-.32, .185), (0, .150), (.32, .185), (.60, .20)], [(.60, .20), (.46, -.12), (0, -.335), (-.46, -.12), (-.60, .20)], teeth=.105, tongue=.42)
    s.cell(.832, .724, .118, .206)
    mouth(s, [(-.76, .335), (-.42, .27), (0, .245), (.42, .27), (.76, .335)], [(.76, .335), (.58, -.16), (0, -.555), (-.58, -.16), (-.76, .335)], teeth=.190, tongue=.46)
    s.cell(.166, .237, .132, .206)
    smile(s, [(-.60, -.115), (-.34, .015), (0, .060), (.34, .010), (.60, -.115)], .104, .24, -.27)
    s.cell(.498, .237, .118, .206)
    mouth(s, [(-.52, -.10), (-.34, .115), (0, .190), (.34, .115), (.52, -.10)], [(.52, -.10), (.28, -.165), (0, -.180), (-.28, -.165), (-.52, -.10)], teeth=.0, tongue=.36)
    s.cell(.832, .237, .118, .206)
    mouth(s, [(-.315, .02), (-.225, .275), (0, .375), (.225, .275), (.315, .02)], [(.315, .02), (.235, -.27), (0, -.375), (-.235, -.27), (-.315, .02)], teeth=0, tongue=.40)
    return s


def vowels():
    s = Sheet(N, N); u = .089
    s.cell(.250, .716, u, u)
    smile(s, [(-.96, .205), (-.56, -.075), (0, -.205), (.56, -.075), (.96, .205)], .125, .34, -.66)
    s.cell(.747, .716, u, u)
    mouth(s, [(-.86, .285), (-.46, .245), (0, .185), (.46, .245), (.86, .285)], [(.86, .285), (.64, -.18), (0, -.47), (-.64, -.18), (-.86, .285)], teeth=.150, tongue=.42, line=.105)
    s.cell(.250, .246, u, u)
    mouth(s, [(-.94, .62), (-.52, .52), (0, .485), (.52, .52), (.94, .62)], [(.94, .62), (.74, -.22), (0, -.80), (-.74, -.22), (-.94, .62)], teeth=.27, tongue=.44, line=.105)
    s.cell(.747, .246, u, u)
    mouth(s, [(-.45, .04), (-.32, .46), (0, .63), (.32, .46), (.45, .04)], [(.45, .04), (.33, -.45), (0, -.62), (-.33, -.45), (-.45, .04)], teeth=0, tongue=.40, line=.105)
    return s


# ------------------------------------------------------------------------------------------------ the shader's Portrait() on a flat head
def lin(c): return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
def srgb(c): c = np.clip(c, 0, 1); return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)


def tap(tex, u, v):
    h, w = tex.shape[:2]; x = np.clip(u * w - .5, 0, w - 1.001); y = np.clip((1 - v) * h - .5, 0, h - 1.001)
    i, j = x.astype(int), y.astype(int); f, g = (x - i)[..., None], (y - j)[..., None]
    return (tex[j, i] * (1 - f) + tex[j, i + 1] * f) * (1 - g) + (tex[j + 1, i] * (1 - f) + tex[j + 1, i + 1] * f) * g


def portrait(tex, who, mood=(0, 0, 0), aim=(0, 0), curtain=0.0, lid=0.0, speech=(1, 0), size=420, old=False):
    # who: lips (4), cheek colour, eye paint (4), iris gap; mood: squeeze, smile, flush
    lips, cheek, eye, gap = who; fb, ir, mu, vo = tex; y, x = np.mgrid[0:size, 0:size]; x = (x + .5) / size * 2.1 - 1.05; y = -((y + .5) / size * 2.1 - 1.05)
    sat = lambda t: np.clip(t, 0, 1); elder = eye[3] < 0; joy = sat(mood[2] * 1.2); worry = sat(-mood[1] - max(0, -mood[0]) * .4); surprise = sat(-mood[0]); squeeze = sat(mood[0])
    ax = np.abs(x); ox, oy = ax - (.350 if elder else gap), y - (-.041 if elder else -.012); ex, ey = ox / eye[0], oy / eye[1]
    shut = 1 - lid if elder else curtain; arch = 1 if elder else smooth(.18, .59, joy); width = 1 + .045 * joy - .09 * shut; opened = (1 - shut) * (1 + .16 * surprise - .27 * squeeze)
    skin = np.broadcast_to(lin(np.array(cheek) / 255.), x.shape + (3,)).copy()
    temple = smooth(.32, .82, ax) + 1.55 * smooth(.12, .45, y) + .75 * smooth(.40, .72, -y); skin *= 1 - np.array([.072, .164, .176]) * temple[..., None]
    sh = smooth(.08, .43, y + .107 - .21 * sat(3 * ax)) * (.21 if elder else 1) + .76 * smooth(.34, .76, -y + .30 * ax * ax); skin *= 1 - np.array([.064, .135, .126]) * sh[..., None]
    def dab(cu, cv, dx, dy, bx, by):
        t = tap(fb, cu + np.clip(dx, -bx, bx), cv + np.clip(dy, -by, by)).copy(); t[..., 3] *= smooth(0, .012, np.minimum(bx - np.abs(dx), by - np.abs(dy))); return t
    c = dab(.743, .250, (ax - .481) * .99, (y + .258 - .019 * joy) * 1.33, .239, .205); pig = sat((c[..., 0] - c[..., 1]) * 1.64) * c[..., 3]
    skin *= 1 - np.array([.011, .34, .273]) * (pig * (.82 + .44 * joy))[..., None]
    nx, ny = ax * 19, (y + lips[0] * .510) * 38; skin *= 1 - np.array([.11, .37, .35]) * sat(1 - nx * nx - ny * ny)[..., None]
    height = (.298 if elder else .315 + .065 * eye[2]) + .048 * surprise - .027 * joy; slope = (.31 * worry + .093 * joy) * ox
    b = dab(.251, .265, (ox + .028 + .028 * worry) * 1.32, (y - height + slope) * (1.68 - .27 * max(0, eye[3])), .239, .123)
    tint = np.array([.87, .83, .76]) * (1 - eye[2]) + np.array([.76, 1.12, 2.33]) * eye[2]
    k = (b[..., 3] * ((.68 if old else .90) if elder else .94))[..., None]; skin = skin * (1 - k) + (np.array([.33, .236, .187] if old else [.262, .190, .160]) if elder else b[..., :3] * tint) * k
    yy = ey + .12 * worry * ex; seam = -.27 + (.035 + .27) * arch; lx, ly = ex / width, (yy - seam * shut) / max(.13, opened)
    rim = dab(.229, .728, lx * .149, ly * .176, .203, .214); white = smooth(.10, .44, rim[..., 1]); rim[..., 3] *= 1 - smooth(*((.73, 1) if old else (.95, 1.12)), -ly) * (1 - white)
    px, py = (ex * np.sign(x) - aim[0]) * (1.255 + .08 * surprise), (yy - .075 - aim[1]) * (1.082 + .075 * surprise)
    d = tap(ir, .494 + np.clip(np.abs(px) * .391, -.486, .486), .496 + np.clip(py * .391, -.486, .486)); am = d[..., :3]
    lilac = np.stack([.53 * am[..., 0], .19 * am[..., 0] + .39 * am[..., 1], .79 * am[..., 0] + .5 * am[..., 2]], -1); ink = am * np.array([.81, .90, 1]) * (1 - eye[2]) + lilac * eye[2]
    if old:
        fx, fy = px + .339, py - (.306 - .28 * squeeze - .164 * shut); f = tap(ir, .310 + np.clip(fx * .367, -.09, .09), .690 + np.clip(fy * .367, -.09, .09))[..., 2]
        bright = smooth(.16, .64, f) * (1 - smooth(.034, .072, fx * fx + fy * fy))
    else:
        ink = ink * (1 - np.array([.52, .50, .40]) * smooth(.22, .74, ly)[..., None])                                   # the lid's own shade
        fx, fy = (px + .315) / .245, (py - (.330 - .28 * squeeze - .164 * shut)) / .285; bright = smooth(1.10, .90, np.hypot(fx + .22 * fy, fy))
        gx, gy = px - .36, py + .36; bright = np.maximum(bright, .80 * smooth(.125, .095, np.hypot(gx, gy)))
    ink = ink * (1 - bright[..., None]) + np.array([1, .986, .95]) * bright[..., None]
    vis = smooth(.08, .32, opened) * rim[..., 3]; lash = rim[..., :3] * tint * .70 * (1 - white[..., None]) + rim[..., :3] * white[..., None]
    k = (d[..., 3] * white)[..., None]; lash = lash * (1 - k) + ink * k; skin = skin * (1 - vis[..., None]) + lash * vis[..., None]
    arc = (yy - seam) * (1.13 if arch > .5 else -1.51); cl = dab(.750, .740, ex * .202, arc * .204, .231, .143); k = (cl[..., 3] * (1 - smooth(.10, .42, opened)))[..., None]
    skin = skin * (1 - k) + cl[..., :3] * tint * .70 * k
    # the mouth of a resident (Murmur)
    mx, my = x, y + lips[0]; sp = speech[0]; rest = sp in (1, 5); narrow = sp in (2, 6)
    u, v = mx * (.132 if rest else .118) / lips[1] / (1 + .12 * mood[1]), my * .206 / lips[1] / (1 if rest else .32 + (1.055 - .32) * speech[1])
    if sp in (1, 3): co = np.clip(u / .116, -1, 1); sm = sat(mood[1]); v = v + co * co * (.026 + (-.002 - .026) * sm + .038 * sat(-mood[1] * 4)) - .009 * co * sm * max(0, eye[3])
    m = tap(mu, (.166 if rest else .498 if narrow else .832) + np.clip(u, -.149, .149), ((.710 if narrow else .724) if sp < 4 else .237) + np.clip(v, -.18, .18))
    skin = skin * (1 - m[..., 3:]) + m[..., :3] * m[..., 3:]
    head = smooth(1.0, .985, np.hypot(x / .98, y / .93))[..., None]; return srgb(skin * 1.02) * head + np.array([.42, .50, .54]) * (1 - head)


def load(folder):
    out = []
    for n in ('FaceBrush', 'Iris', 'Murmur', 'Vowels'):
        a = np.asarray(Image.open(f'{folder}/{n}.png').convert('RGBA'), float) / 255; a[..., :3] = lin(a[..., :3]); out.append(a)
    return out


PEOPLE = {'granny': ((.352, .136, .245, .084), (243, 198, 166), (.150, .148, 0, -1), .30), 'ali': ((.396, .165, .345, .191), (246, 197, 161), (.190, .192, 0, 1), .37),
          'lumi': ((.352, .123, .182, .076), (245, 202, 172), (.178, .196, 1, 0), .40)}

if __name__ == '__main__':
    out = sys.argv[1]; os.makedirs(out, exist_ok=True)
    for name, make in (('FaceBrush', face_brush), ('Iris', iris), ('Murmur', murmur), ('Vowels', vowels)):
        if '--only' not in sys.argv or name in sys.argv: make().save(f'{out}/{name}.png'); print(name)
    if '--look' in sys.argv:
        tex = load(out); rows = []
        for who, p in PEOPLE.items():
            faces = [dict(lid=.86, speech=(1, 0), mood=(.1, .1, .16)), dict(lid=.9, mood=(.42, .9, 1), speech=(3, 1)), dict(lid=0, curtain=1, mood=(.42, .9, 1), speech=(3, .5)), dict(lid=1, mood=(-.75, -.2, .1), speech=(4, .8)), dict(lid=.6, mood=(.4, -.8, 0), speech=(5, 0)), dict(curtain=1.0, speech=(2, .7))]
            rows.append(np.concatenate([portrait(tex, p, **f) for f in faces], 1))
        Image.fromarray((np.clip(np.concatenate(rows), 0, 1) * 255).astype('uint8')).save(sys.argv[sys.argv.index('--look') + 1], quality=93)
