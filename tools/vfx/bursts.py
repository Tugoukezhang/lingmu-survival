"""python -B tools/vfx/bursts.py [name ...]: the drawn effects of the battle and the islands, sixteen frames each (Resources/Flip/<name>.png).
Drawn like cel animation: a few flat tones, a thin outline, shapes that swell fast, break up and shrink. Colours come from the game."""
from pathlib import Path
import os
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
from draw import LIGHT, N, X, Y, Cel, bands, billow, blade, circle, drop, ease, heart, join, noise, out, rock, sheet, show, smin, spark, star, unit, way

OUT = Path(os.environ.get('FLIP_OUT') or Path(__file__).resolve().parents[2] / 'unity/Assets/Resources/Flip')
TAU = 2 * np.pi


def cloud(cel, balls, z=0., seed=0, line=.015, tones=(.36, .68, .97), heat=0., wob=.13, edges=(-.10, .40), alpha=1., fold=.42):
    """Many balls as one body of smoke: one outline round all of them, each ball lit by itself, soft creases where they meet.
    balls: (x, y, radius, how far in front) or with (hole x, hole y, hole radius) behind."""
    top = np.full((N, N), -9., np.float32); second = top.copy(); lit = np.zeros((N, N), np.float32); f = np.full((N, N), 9., np.float32); at = lambda v: int(np.clip((v + 1) / 2 * N, 0, N))
    for i, b in enumerate(balls):
        cx, cy, r, front = b[:4]
        if r <= .004: continue
        q = slice(at(-cy - 1.35 * r - .02), at(-cy + 1.35 * r + .02)), slice(at(cx - 1.35 * r - .02), at(cx + 1.35 * r + .02)); xx, yy = X[q], Y[q]      # only the piece of the picture the ball can reach
        if xx.size == 0: continue
        px, py = xx - cx, yy - cy; d = np.hypot(px, py); w = wob * r * billow(1.15 / max(r, .06), seed + 3 * i, px, py, z); e = d - r + w
        if len(b) > 4 and b[6] > 0: e = np.maximum(e, b[6] - np.hypot(xx - b[4], yy - b[5]) + w * .8)
        z2 = np.clip(1 - (d / r) ** 2, 0, 1); h = np.where(e < 0, front + r * np.sqrt(z2), -9.); l = px / r * LIGHT[0] + py / r * LIGHT[1] + np.sqrt(z2) * LIGHT[2]
        new = h > top[q]; second[q] = np.where(new, top[q], np.maximum(second[q], h)); lit[q] = np.where(new, l, lit[q]); top[q] = np.where(new, h, top[q]); f[q] = np.minimum(f[q], e)
    crease = np.clip(1 - (top - second) / .045, 0, 1) * (second > -5); lit = lit - fold * crease; tone = bands(lit, edges, tones, .13 * billow(4.5, seed + 77, z=z)); return cel.put(f, tone, heat, line=line, alpha=alpha)


def puff():
    """Smoke: a few broad lobes that swell together into one soft cloud, drift apart and are eaten from inside until only thin crescents are left."""
    rng = np.random.default_rng(19); n = 8; a = np.arange(n) * TAU / n + rng.uniform(-.17, .17, n) + .25; far = rng.uniform(.36, .50, n); size = np.array([.36, .27, .33, .25, .35, .28, .32, .26]); late = np.array([.10, .0, .16, .03, .07, .14, .02, .11]); frames = []; crumbs = [(rng.uniform(0, TAU), rng.uniform(.66, .92), rng.uniform(.030, .055), rng.uniform(.10, .30)) for _ in range(7)]
    for k in range(16):
        t = (k + .7) / 16; c = Cel(); balls = []
        if 0 < k < 4:                                                # a few strokes of speed ahead of the smoke
            for i in range(6): o = way(i * TAU / 6 + .55) * [1, .85]; r0 = .56 + .10 * k; c.put(blade(o * r0, o * (r0 + .17 * (1 - k / 5)), .014 * (1 - k / 5), belly=.2), .97)
        for i in range(n):
            o = way(a[i]) * [1, .84]; r = size[i] * (out(t * 6.0, 2) * .96 + .04) * (1 - .36 * ease(.38, 1, t)); p = o * far[i] * out(t * 1.25, 3.0) * (1 + .22 * t) + [0, .16 * t * t]; bite = ease(.40 + late[i], .97 + late[i] * .5, t) * 1.52 * size[i]
            balls.append((*p, r, .05 * np.sin(2.4 * i) - .10 * o[1], *(p - o * r * .56 + way(a[i] + 1.9) * r * .22), bite))
        for i, (x, y, r) in enumerate(((-.10, .06, .33), (.13, -.02, .30), (.02, .17, .28))): u = 1 - ease(.10, .46, t); balls.append((x, y + .10 * t, r * out(t * 7, 2) * u, .16 + .02 * i))
        cloud(c, sorted(balls, key=lambda b: b[3]), k * .14, 5, line=.012 - .005 * t, tones=(.38, .70, .97), wob=.10, edges=(-.20, .20), fold=.22)
        for b, d, r, born in crumbs:
            u = (t - born) / .62
            if 0 < u < 1: c.put(circle(way(b) * [1, .84] * d * (.80 + .24 * out(u)) + [0, .10 * u], r * np.sin(np.pi * min(1, .3 + .7 * u)) ** .8), .97, line=.008, line_tone=.2)
        frames.append(c)
    return frames


def lump(cel, p, r, turn, seed, tones=(.36, .68, .97), line=.013):
    """A crumb of earth, stone or wood: five or six corners, a light side and a dark one."""
    q = np.random.default_rng(seed); n = 5 + seed % 2; a = np.arange(n) * TAU / n + q.uniform(-.28, .28, n) + turn; e = p + np.stack((np.cos(a), np.sin(a)), 1) * (r * q.uniform(.78, 1.12, n))[:, None] * [1, .92]; f = rock(e); l = ((X - p[0]) * LIGHT[0] + (Y - p[1]) * LIGHT[1]) / r; k = q.uniform(-.12, .10); cel.put(f, np.where(l > .20 + k, tones[2], np.where(l > -.34 + k, tones[1], tones[0])), line=line)


def clods():
    """Earth, chips or grit thrown out of one spot: angular crumbs on their arcs, a low skirt of dust that is gone before they land."""
    rng = np.random.default_rng(23); frames = []; base = -.56; n = 13; x = np.linspace(-1, 1, n) + rng.uniform(-.06, .06, n); high = rng.uniform(.70, 1.26, n) * (1 - .42 * np.abs(x)); r = rng.uniform(.045, .105, n); r[[2, 6, 9]] = (.125, .140, .118); flight = rng.uniform(.62, .86, n); spin = rng.uniform(-7, 7, n); order = np.argsort(-r)
    for k in range(16):
        c = Cel(); t = (k + .6) / 16; dust = []
        for side in (-1, 1):                                         # low dust that rolls away to both sides and is eaten from behind
            u = np.clip(t * 1.05, 0, 1); go = .10 + .50 * out(u * 1.1, 2.6)
            for i, (dx, dy, r0) in enumerate(((0, .085, .160), (.150, .010, .115), (-.125, .005, .125), (.030, -.030, .110))):
                wide = r0 * out(u * 6, 2) * (1 - .25 * ease(.3, 1, u)); p = np.array([side * (go + dx), base + dy + .10 * u * u]); dust.append((*p, wide, .05 * (i % 2) + .02 * dy, p[0] - side * wide * .55, p[1] + wide * .10, 1.55 * wide * ease(.16 + .05 * i, .74, u)))
        cloud(c, dust, k * .2, 29, line=.010, tones=(.60, .84, .98), edges=(-.20, .22), fold=.15)
        for i in order:
            u = t / flight[i]
            if u >= 1.12: continue
            v = min(u, 1); p = np.array([x[i] * .84 * out(v * .98, 1.35), base + 1.02 * high[i] * 4 * v * (1 - v) * .98 + .03]); s = r[i] * out(t * 9, 2) * (1 - ease(.92, 1.12, u))
            if s > .010: lump(c, p, s, spin[i] * v, 40 + i)
        for i in range(9):                                           # fine grit
            q = np.random.default_rng(640 + i); v = (t - .02) / q.uniform(.5, .8)
            if 0 < v < 1: s = q.uniform(-1, 1); c.put(circle((s * .98 * out(v, 1.5), base + q.uniform(.6, 1.35) * (1 - .4 * abs(s)) * 4 * v * (1 - v)), q.uniform(.012, .022) * (1 - .5 * v)), .55 + .4 * (i % 2))
        frames.append(c)
    return frames


def splinter(cel, p, long, wide, turn, seed, tones=(.36, .68, .97), line=.011):
    """A chip of wood: a long wedge with a slanted break at each end, the split face light, its edge dark."""
    q = np.random.default_rng(seed); o, s = way(turn), way(turn + np.pi / 2); a, b, c, d = q.uniform(.55, 1.05, 4); e = np.array([p + o * long * a + s * wide * .9, p - o * long * b + s * wide * q.uniform(.5, 1), p - o * long * c - s * wide * .8, p + o * long * d - s * wide * q.uniform(.5, 1)]); f = rock(e); y = ((X - p[0]) * s[0] + (Y - p[1]) * s[1]) / wide; up = 1 if s[1] > 0 else -1
    cel.put(f, np.where(y * up > -.18, tones[2], tones[1] if q.random() < .5 else tones[0]), line=line, line_tone=.04)


def chips():
    """The axe bites: splinters and wedges jump out of the notch to both sides, tumble and drop out of the picture. No dust: the notch hangs in the air."""
    rng = np.random.default_rng(57); frames = []; n = 17; x = np.linspace(-.93, .93, n) + rng.uniform(-.04, .04, n); side = np.sign(x); high = np.where(np.arange(n) % 2 == 0, rng.uniform(.52, .80, n), rng.uniform(.14, .42, n)) * (1.12 - .42 * np.abs(x)); long = rng.uniform(.040, .082, n); long[[2, 7, 10, 14]] = (.118, .128, .112, .124); wide = long * rng.uniform(.30, .52, n); turn = rng.uniform(0, TAU, n); spin = rng.uniform(5, 13, n) * -side; order = np.argsort(-long)
    for k in range(16):
        c = Cel(); t = (k + .7) / 16
        if k < 4:                                                    # strokes of speed out of the notch
            for i in range(7): a = np.pi * (i + .5) / 7; o = way(a) * [1, .8]; r0 = .10 + .13 * k; c.put(blade(o * r0, o * (r0 + .22 * (1 - k / 5)), .016 * (1 - k / 5), belly=.2), .97)
        for i in order:
            u = t * 1.06; p = np.array([x[i] * out(u, 1.35), high[i] * 4 * u * (1 - u) * 1.02 - .80 * np.clip(u - .55, 0, 1) ** 1.6 * 1.4]); s = out(t * 10, 2) * (1 - ease(.80, 1.0, t))
            if s > .05: splinter(c, p, long[i] * s, wide[i] * s, turn[i] + spin[i] * u, 70 + i)
        for i in range(12):
            q = np.random.default_rng(720 + i); v = t / q.uniform(.5, .85)
            if 0 < v < 1: s = q.uniform(-1, 1); c.put(circle((s * .95 * out(v, 1.5), q.uniform(.15, .62) * (1 - .4 * abs(s)) * 4 * v * (1 - v) - .30 * v * v), q.uniform(.010, .019) * (1 - .5 * v)), .55 + .4 * (i % 2))
        frames.append(c)
    return frames


def stalk(cel, p, long, wide, turn, bend, dark):
    """A cut blade of grass: pointed, bowed, one half in shadow."""
    o, s = way(turn), way(turn + np.pi / 2); a, b = p - o * long * .5, p + o * long * .5; x = ((X - p[0]) * s[0] + (Y - p[1]) * s[1]) / wide; w = ((X - p[0]) * o[0] + (Y - p[1]) * o[1]) / long * 2; bow = 1 - np.clip(w * w, 0, 1)
    cel.put(blade(a, b, wide, bend=bend, belly=.30), np.where(x - bend * long / wide * bow > 0, .66 if dark else .97, .36 if dark else .66), line=.006, line_tone=.08)


def mown():
    """Grass under the scythe: a fan of cut blades leaps up, turns over and rains down, shorter ones first."""
    rng = np.random.default_rng(61); frames = []; n = 24; base = -.50; x = np.linspace(-.90, .90, n)[rng.permutation(n)] + rng.uniform(-.04, .04, n); top = rng.uniform(.30, 1.12, n) * (1 - .35 * np.abs(x)); long = rng.uniform(.18, .36, n); wide = rng.uniform(.021, .034, n); turn = np.pi / 2 - x * .7 + rng.uniform(-.3, .3, n); spin = rng.uniform(2.0, 6.5, n) * rng.choice((-1, 1), n); late = rng.uniform(0, .10, n); bend = rng.uniform(.10, .24, n) * rng.choice((-1, 1), n); start = x * .55
    for k in range(16):
        c = Cel(); t = (k + .6) / 16
        for i in range(n):
            u = (t - late[i]) / (.99 - late[i])
            if not 0 < u < 1: continue
            up = out(min(1, u / .40), 2.0); fall = max(0, u - .32) / .68; p = np.array([start[i] + (x[i] - start[i]) * out(u, 1.5) + .06 * np.sin(5 * fall + i), base + top[i] * up - (top[i] + .10) * fall ** 1.5]); s = out(u * 8, 2) * (1 - ease(.82, 1, u))
            if s > .06: stalk(c, p, long[i] * s, wide[i] * (.5 + .5 * s), turn[i] + spin[i] * max(0, u - .08), bend[i], i % 3 == 0)
        for i in range(10):
            q = np.random.default_rng(760 + i); v = (t - .02 * (i % 3)) / .62
            if 0 < v < 1: s = q.uniform(-1, 1); c.put(circle((s * .85 * out(v), base + q.uniform(.4, 1.1) * out(v, 1.7) - .35 * v * v), .014 * (1 - v) + .003), .97)
        frames.append(c)
    return frames


def leafpop():
    """Leaves shaken loose: they spring up together, turn over at the top and rock down, each at its own pace."""
    rng = np.random.default_rng(29); frames = []; n = 17; x = np.linspace(-.88, .88, n)[rng.permutation(n)] + rng.uniform(-.05, .05, n); top = rng.uniform(.10, .80, n) * (1 - .28 * np.abs(x)); size = rng.uniform(.080, .140, n); late = rng.uniform(0, .16, n); phase = rng.uniform(0, TAU, n)
    for k in range(16):
        c = Cel(); t = (k + .5) / 16
        if k < 3:
            for i in range(6): o = unit([(i - 2.5) / 2.5, .9]); r0 = .16 + .16 * k; c.put(blade(np.array([0, -.34]) + o * r0, np.array([0, -.34]) + o * (r0 + .20 * (1 - k / 4)), .016 * (1 - k / 4), belly=.2), .97)
        for i in range(n):
            u = (t - late[i]) / (.98 - late[i])
            if not 0 < u < 1: continue
            up = out(min(1, u / .34), 2.0); down = max(0, u - .30) / .70; sway = np.sin(phase[i] + 8.5 * down) * .13 * min(1, down * 3); p = np.array([x[i] * (.20 + .80 * out(u * 1.7, 1.9)) + sway, -.40 + (top[i] + .40) * up - (.52 + .30 * (i % 3) / 2) * down ** 1.25])
            flat = np.cos(phase[i] + 7 * u); s = size[i] * out(u * 6, 2) * (1 - ease(.78, 1, u)); turn_ = np.pi / 2 * (1 - up) + phase[i] * up + np.cos(phase[i] + 8.5 * down) * .7
            if s > .012: leaf_shape(c, p, turn_, s, np.sign(flat) * max(.40, abs(flat)))
        for i in range(8):
            q = np.random.default_rng(660 + i); v = (t - .03 * (i % 3)) / .60
            if 0 < v < 1: s = q.uniform(-1, 1); c.put(circle((s * .8 * out(v), -.30 + q.uniform(.4, .95) * out(v, 1.7) - .25 * v * v), .016 * (1 - v) + .003), .97)
        frames.append(c)
    return frames


def glint():
    """Something good has been found: a twinkle opens, two smaller ones answer beside it, sparks rise and go out."""
    rng = np.random.default_rng(33); frames = []; tw = ((0, -.02, .74, .0, .50), (-.46, .30, .34, .20, .42), (.44, .42, .40, .30, .44), (.30, -.36, .24, .42, .36), (-.34, -.30, .26, .36, .38)); dots = [(rng.uniform(-.62, .62), rng.uniform(-.45, .15), rng.uniform(.35, .75), rng.uniform(.020, .036), rng.uniform(.02, .45)) for _ in range(11)]; R = np.hypot(X, Y + .02)
    for k in range(16):
        c = Cel(); t = (k + .5) / 16
        if t < .55: u = t / .55; f = np.abs(R - .16 - .50 * out(u, 2.2)) - .016 * (1 - u) ** 1.2 - .001; c.put(np.maximum(f, (noise(6, 95, z=k * .3) + 1.9 * u - 1.05) * .05), .90, .3)
        for x, y, r, born, life in tw:
            u = (t - born) / life
            if 0 < u < 1: s = r * np.sin(np.pi * u ** .72) ** .85; c.put(spark((x, y + .06 * u), s, .12 * np.sin(6 * u)), .84, .4); c.put(spark((x, y + .06 * u), s * .66, .12 * np.sin(6 * u)), 1., 1.)
        for x, y, up, r, born in dots:
            u = (t - born) / .52
            if 0 < u < 1: c.put(circle((x + .05 * np.sin(8 * u + 9 * x), y + up * out(u, 1.5)), r * np.sin(np.pi * u) ** .7), .97, .7)
        frames.append(c)
    return frames


def hit():
    """Contact: a pale core, a crooked star that is at its largest in the second frame, points that tear off and fly, a thin ring."""
    rng = np.random.default_rng(27); n = 13; a = np.arange(n) * TAU / n + rng.uniform(-.17, .17, n) + .2; long = rng.uniform(.52, .80, n); long[[0, 4, 8]] = (.97, .90, .95); wide = rng.uniform(.050, .085, n) * (1 + .25 * (long > .85)); frames = []; chips = [(i * TAU / 10 + rng.uniform(-.25, .25), rng.uniform(.55, .98), rng.uniform(.05, .11)) for i in range(10)]
    def shape(scale, fat, core, z): return join([circle((0, 0), core)] + [blade(way(a[i]) * .05, way(a[i]) * long[i] * scale, wide[i] * fat, belly=.24) for i in range(n)], .05) + .010 * billow(9, 3, z=z)
    for k in range(16):
        c = Cel(); t = k / 15
        if k < 5:
            grow, fat, core, hollow = ((.60, 1.25, .30, 0), (1., 1.12, .34, 0), (1., .86, .30, .17), (.96, .60, .36, .36), (.90, .36, .46, .50))[k]; hole = lambda f, m=1.: np.maximum(f, hollow * m - np.hypot(X, Y) + .05 * billow(5, 8, z=k)) if hollow else f
            c.put(hole(shape(grow, fat, core, k)), .30); c.put(hole(shape(grow * .88, fat * .74, core * .84, k), 1.10), .66, .2); c.put(hole(shape(grow * .70, fat * .46, core * .66, k), 1.25), 1., .9)
        if 2 <= k < 11:                                              # the ring runs ahead and thins out
            u = (k - 2) / 9; r = .60 + .34 * out(u, 2.4); w = .026 * (1 - u) ** 1.2 + .002; f = np.abs(np.hypot(X, Y) - r + .02 * noise(5, 31, z=k * .4)) - w * (1 + .8 * noise(4, 41, z=k * .4)); f = np.maximum(f, (noise(9, 43, z=k * .3) + 2.0 * u - 1.15) * .05); c.put(f, .96, .5 * (1 - u))
        if k >= 3:                                                   # torn-off points
            u = (k - 3) / 12
            for i in range(n):
                o = way(a[i]); r0 = long[i] * (.56 + .46 * out(u, 2.4)); l = .30 * long[i] * (1 - ease(0, .80, u))
                if l > .02: c.put(blade(o * r0, o * (r0 + l), .032 * (1 - u) + .005, belly=.3), .90, .5 * (1 - u))
        for i, (b, far, r) in enumerate(chips):
            u = (k - 2 - i % 3) / 11
            if 0 <= u < 1: c.put(spark(way(b) * far * (.55 + .40 * out(u, 2)) + [0, -.06 * u * u], r * np.sin(np.pi * min(1, u * .9 + .22)) ** .7, .2 * i), .99, .8)
        frames.append(c)
    return frames


def slash():
    """A cut through the air: the blade of light runs along its arc, then tears into brush strokes from behind."""
    frames = []; R = .82; yy = (Y + .30) * 1.08; a = np.arctan2(yy, X); r = np.hypot(X, yy); begin, end = np.pi * 1.04, -.04 * np.pi; s = (begin - a) / (begin - end); s = np.where(a < -np.pi / 2, s - TAU / (begin - end), s)     # 0 at the left end of the arc, 1 at the right
    hair = noise(30, 3, r * 3.0, s * .20) * .6 + noise(64, 5, r * 3.0, s * .33) * .4; flecks = [(q.uniform(.10, .30), q.uniform(.12, .98), q.uniform(0, .12), q.uniform(.10, .19)) for q in (np.random.default_rng(100 + i) for i in range(12))]
    for k in range(16):
        c = Cel(); t = k / 15; head = out((k + .8) / 3.6, 1.8) * 1.04; tail = -.05 + 1.05 * ease(.10, .84, t) ** 1.15; u = np.clip((s - tail) / max(1e-3, head - tail), 0, 1); fat = np.sin(np.pi * np.clip(u, 0, 1) ** 1.45) ** .75; wide = .32 * fat * (1 - .55 * ease(.12, .9, t)); outer = R + .06 * t + .02 * np.sin(s * 5); f = np.maximum(np.maximum(outer - wide - r, r - outer), np.maximum(tail - s, s - head) * .8)
        tear = ease(.06, .95, t); depth = np.clip((outer - r) / np.maximum(wide, 1e-3), 0, 1); f = np.maximum(f, (hair * (.45 + .6 * depth) + (depth - .5) * .8 + 1.9 * tear - 1.0 + .5 * (1 - u) * tear) * .05 - .010)
        if k < 15: c.put(f, np.where(depth < .20, 1., np.where(depth + .10 * hair < .52, .82, np.where(depth + .16 * hair < .80, .60, .40))), np.where(depth < .26, .95, .2) * (1 - .6 * t))
        for born, along, off, size in flecks:
            v = (t - born) / .64
            if not 0 <= v < 1: continue
            b = begin + (end - begin) * along; p = way(b) * (R - off + .20 * out(v)) / [1, 1.08] + [0, -.30 - .05 * v]; g = np.array([np.sin(b), -np.cos(b)]); c.put(blade(p, p + g * size * (1 - v), .017 * (1 - v) + .003), .97, .6)
        frames.append(c)
    return frames


def ring():
    """Lies on the ground: a brushed circle that races outwards and frays."""
    frames = []; a = np.arctan2(Y, X); r = np.hypot(X, Y); w1 = noise(5, 3, np.cos(a), np.sin(a)); w2 = noise(16, 9, np.cos(a) * .9, np.sin(a) * .9)
    for k in range(16):
        c = Cel(); t = k / 15; R = .22 + .70 * out(t * 1.05, 2.7); w = (.125 * (1 - t) ** 1.25 + .006) * (1 + .55 * w1); f = np.abs(r - R + .02 * w1) - w; grain = noise(46, 21, r * 1.6, a * .30); f = np.maximum(f, (w2 * .6 + grain * .5 + 2.3 * ease(.22, 1.04, t) - 1.25) * .07); d = (r - R + w) / np.maximum(2 * w, 1e-3) + .10 * grain; c.put(f, np.where(d > .62, 1., np.where(d > .3, .78, .5)), .35 * (1 - t)); frames.append(c)
    return frames


def flames(c, tongues, z, cool=0.):
    """Tongues of fire as one body: red skin, orange flesh, yellow heart that sits lower. tongues: (root, tip, radius, bend)."""
    f = join([drop(p, q, r, .004, bend=b) for p, q, r, b in tongues if r > .01] or [np.full((N, N), 9.)], .07) + .035 * billow(5, 51, y=Y - z * .9) + .012 * noise(17, 61, y=Y - z * 1.4)
    c.put(f, .30); c.put(f + .050 + .05 * cool, .62, .05); c.put(f + .105 + .10 * cool, .84, .30); c.put(f + .165 + .16 * cool, 1., .95); return f


def fire():
    """An explosion of flame that licks upwards, then tears off into drops of fire and a little soot."""
    rng = np.random.default_rng(31); n = 11; a = np.radians(np.linspace(-32, 212, n) + rng.uniform(-8, 8, n)); long = rng.uniform(.55, .86, n) * (1 + .15 * np.sin(a)); r = rng.uniform(.13, .19, n); late = rng.uniform(0, .22, n); frames = []
    for k in range(16):
        c = Cel(); t = (k + .6) / 16; tongues = []; soot = []
        for i in range(n):
            u = np.clip((t - late[i] * .3) / (1 - late[i] * .5), 0, 1); o = way(a[i]); lift = np.array([0, .40 * u * u]); go = out(u * 1.7, 2.2); cut_ = ease(.36, .92, u); p = o * (.62 * cut_ * long[i]) + lift + [0, -.22]; q = o * long[i] * (.25 + .75 * go) + lift * 1.35 + [.05 * np.sin(6 * u + 2 * i), -.22 + .20 * go * u]; tongues.append((p, q, r[i] * (.45 + .75 * out(u * 4, 2)) * (1 - ease(.40, 1.0, u)), .22 * np.sin(3 * i + 5 * u)))
            if i % 3 == 1 and u > .45: v = (u - .45) / .55; m = o * long[i] * .72 + [0, -.10 + .55 * v]; soot.append((*m, .085 * np.sin(np.pi * min(1, .25 + v * .75)), 0, *(m + [.05, -.05]), .10 * ease(.4, 1, v)))
        if soot: cloud(c, soot, k * .2, 9, line=.010, tones=(.02, .08, .16), alpha=.85)
        if k < 8: tongues.append((np.array([0, -.24]), np.array([0, .02 + .4 * t]), .30 * out(t * 7, 2) * (1 - ease(.22, .52, t)), 0))
        flames(c, tongues, k * .24, ease(.45, 1, t))
        for i in range(10):
            q = np.random.default_rng(300 + i); v = (t - .10 - .02 * i) / .72
            if 0 < v < 1: p = np.array([q.uniform(-.75, .75) * out(v), -.15 + q.uniform(.55, 1.05) * out(v, 1.6) + .03 * np.sin(9 * v + i)]); c.put(circle(p, .020 * (1 - v) + .003), .97, .7)
        frames.append(c)
    return frames


def water():
    """A splash: a crown of water with fingers, its beads fly up and come down again; foam runs out along the ground."""
    frames = []; T = .44
    def crown(seed, n, spread, tall, thick):
        rng = np.random.default_rng(seed); a = np.radians(np.linspace(10, 170, n) + rng.uniform(-5, 5, n)); return [(np.cos(q) * spread * rng.uniform(.88, 1.08), tall * rng.uniform(.66, 1.12) * (.50 + .50 * np.sin(q)), thick * rng.uniform(.8, 1.2)) for q in a]
    front, back = crown(37, 9, .80, 1.22, .082), crown(71, 7, .58, 1.36, .070); head = lambda p, t: np.array([p[0] * (.22 + .78 * out(t * 1.25, 1.7)), -.60 + p[1] * max(-.05, 1 - (t / T - 1) ** 2)])
    def body(group, t, z):
        parts = []; loose = ease(.30, .62, t); gone = 1 - ease(.66, .98, t)
        for i, p in enumerate(group):
            h = head(p, t); q = head(p, max(0, t - (.34 - .24 * loose))) if loose > 0 else np.array([p[0] * .30 * out(t * 5), -.60]); q = q * loose + np.array([p[0] * (.30 + .30 * out(t * 2)), -.60]) * (1 - loose); r = p[2] * gone * (.75 + .35 * loose); root = (.17 * (1 - ease(.16, .52, t)) + .016) * gone
            if r > .008: parts.append(drop(q, h, root, r * .62, bend=.10 * np.sign(p[0]) * (1 - loose))); parts.append(circle(h, r))
            if t > .34 and i % 2 == 0: parts.append(circle(head(p, t * .90) * [1.10, 1] + [0, .10], r * .46))
        return join(parts, .085 * (1 - .6 * loose) + .01) + .012 * billow(8, 73, z=z) if parts else np.full((N, N), 9.)
    shine = lambda f, d: np.where(f < -.016, -(np.roll(np.roll(f, d, 0), d, 1) + .030), 1)
    for k in range(16):
        c = Cel(); t = (k + .7) / 16
        g = body(back, t * 1.02, k * .4 + 9); thin = 1 - .75 * ease(.62, .95, t); c.put(g, .33, line=.012 * thin, line_tone=.04); c.put(shine(g, 8), .66)
        w = .30 + .52 * out(t * 1.6, 2); pool = np.hypot(X / w, (Y + .63) / (.125 * (1 - .35 * t))) - 1; pool = pool * .12 + .14 * ease(.62, .96, t); f = smin(body(front, t, k * .4), pool, .05); c.put(f, .66, line=.014 * thin, line_tone=.04); c.put(shine(f, 10), 1., .1)
        foam = []
        for i in range(12): q = np.random.default_rng(140 + i); s = (i + .5) / 12 * 2 - 1; r = (.050 + .030 * q.random()) * out(t * 6) * (1 - ease(.40, .95, t)); foam.append((s * w * 1.10, -.66 + .06 * abs(s) + .03 * q.uniform(-1, 1), r, .1 * q.random()))
        cloud(c, foam, k * .2, 17, line=.008, tones=(.70, .95, 1.))
        for i in range(12):
            q = np.random.default_rng(160 + i); v = (t - .06) / .80
            if 0 < v < 1: x = q.uniform(-1, 1); p = np.array([x * .92 * out(v, 1.7), -.55 + q.uniform(.9, 1.45) * (1 - .45 * abs(x)) * (1 - (v / .5 - 1) ** 2)]); c.put(circle(p, q.uniform(.012, .026) * (1 - v * .7)), .97)
        frames.append(c)
    return frames


def leaf_shape(c, p, turn, size, flat=1., tone=.64):
    o, s = way(turn), way(turn + np.pi / 2); x = (X - p[0]) * o[0] + (Y - p[1]) * o[1]; y = ((X - p[0]) * s[0] + (Y - p[1]) * s[1]) / max(.18, abs(flat)); L = size; w = .50 * size * np.clip(1 - (x / L) ** 2, 0, 1) ** .72 * (1 - .38 * x / L); f = np.where(np.abs(x) < L, np.abs(y) - w, 1.) * max(.18, abs(flat)); c.put(f, np.where(y * np.sign(flat + 1e-6) > 0, tone, tone - .27) + .16 * (np.abs(y) < .035 * size + .0), 0, line=.008, line_tone=.05)


def forest():
    """A gust that winds up, two green brush strokes round an empty middle, leaves thrown out of it."""
    rng = np.random.default_rng(41); frames = []; a = np.arctan2(Y, X); r = np.hypot(X, Y * 1.12); leaves = [(i * TAU / 11 + rng.uniform(-.2, .2), rng.uniform(.50, .84), rng.uniform(.13, .20), rng.uniform(0, 6), rng.uniform(0, .16)) for i in range(11)]; hair = noise(30, 45, r * 2.2, a * .22) * .6 + noise(62, 47, r * 2.2, a * .3) * .4
    for k in range(16):
        c = Cel(); t = (k + .5) / 16
        for j, (base, span, R0, R1, wide, late) in enumerate(((.4, 3.9, .22, .74, .20, 0), (2.6, 3.4, .16, .56, .17, .05), (4.6, 2.8, .30, .88, .11, .10))):
            u = np.clip((t - late) / .80, 0, 1); head = base + 5.2 * out(u, 1.9); s = np.mod(head - a, TAU) / span; R = (R0 + (R1 - R0) * out(u, 2)) * (1 - .22 * np.clip(s, 0, 1)); w = wide * np.sin(np.pi * np.clip(s, 0, 1) ** .62) ** .8 * out(u * 6) * (1 - .4 * u); f = np.where(s < 1, np.abs(r - R) - w * .5, 1.); d = (r - R) / np.maximum(w, 1e-3) + .5; f = np.maximum(f, (hair + 2.2 * ease(.22, 1., u) - 1.1 + .7 * np.clip(s, 0, 1) * u) * .045)
            if 0 < u < 1: c.put(f, np.where(d > .62, .98, np.where(d > .30, .80, .58)), .15)
        for b, far, size, spin, late in leaves:
            u = (t - late) / (.98 - late)
            if 0 < u < 1: p = way(b + 1.7 * out(u, 1.6)) * far * out(u * 1.1, 2.0) * [1, .92] + [0, -.10 * u * u]; turn_ = np.cos(spin + 6 * u); leaf_shape(c, p, b + spin + 4 * u, size * np.sin(np.pi * min(1, .20 + .80 * u ** 1.3)) ** .6, np.sign(turn_) * max(.42, abs(turn_)))
        frames.append(c)
    return frames


def light():
    """A flower of light: the star opens, petals of light unfold round it, the glitter stays a moment longer."""
    rng = np.random.default_rng(43); frames = []; tw = [(rng.uniform(0, TAU), rng.uniform(.38, .92), rng.uniform(.07, .16), rng.uniform(.12, .55)) for _ in range(15)]; R = np.hypot(X, Y)
    for k in range(16):
        c = Cel(); t = (k + .5) / 16
        if t < .74:                                                   # petals, drawn as thin crescents of light
            u = t / .74; n = 8; reach = .30 + .48 * out(u * 1.15, 2.4); w = .115 * out(u * 5) * (1 - ease(.35, 1, u))
            for i in range(n): o = way(i * TAU / n + .39 + .35 * u); c.put(blade(o * reach * .42, o * reach * (1.05 if i % 2 else .84), w * (1 if i % 2 else .8), belly=.62), .62 if i % 2 else .80, .25)
        for i in range(12):                                           # rays
            u = np.clip((t - .02) / .55, 0, 1); o = way(i * TAU / 12 + .13); l = (.95, .62)[i % 2]
            if 0 < u < 1: c.put(blade(o * (.20 + .55 * out(u, 2) * l), o * (.30 + .66 * out(u * 1.4, 2) * l), .018 * (1 - u) + .003), .97, .7)
        if t < .60: u = t / .60; r = .88 * out(u * 4, 2) * (1 - .55 * ease(.30, 1, u)) * (1 - ease(.72, 1, u)); c.put(spark((0, 0), r, .0), .84, .4); c.put(spark((0, 0), r * .70, .0), 1., 1.); c.put(spark((0, 0), r * .46, np.pi / 4), 1., 1.)
        if .06 < t < .80: u = (t - .06) / .74; f = np.abs(R - .26 - .64 * out(u, 2.3)) - .020 * (1 - u) ** 1.3 - .002; c.put(np.maximum(f, (noise(7, 91, z=k * .3) + 1.9 * u - 1.1) * .05), .95, .6)
        for b, far, size, born in tw:
            u = (t - born) / .42
            if 0 < u < 1: c.put(spark(way(b) * far * (.75 + .25 * out(u)) + [0, .07 * u], size * np.sin(np.pi * u) ** .8, 0), 1., .9)
        frames.append(c)
    return frames


def dark():
    """Ink that whirls together, clenches, and flies apart in wisps with a violet edge."""
    rng = np.random.default_rng(47); frames = []; a = np.arctan2(Y, X); R = np.hypot(X, Y); wisps = [(i * TAU / 9 + rng.uniform(-.2, .2), rng.uniform(.62, .92), rng.uniform(.10, .16)) for i in range(9)]
    for k in range(16):
        c = Cel(); t = (k + .5) / 16
        if t < .56:
            u = t / .56; size = .84 * out(u * 3.2, 2) * (1 - .62 * ease(.62, 1, u)); arm = np.cos(3 * (a + 2.1 * np.log(np.maximum(R, .02)) + 7.5 * u)); f = R - size * (.70 + .30 * arm) + .09 * billow(5, 53, z=k * .5) * size; c.put(f, .10, 0, line=.022, line_tone=.78); g = R - size * (.46 + .30 * arm) + .06 * billow(6, 57, z=k * .5); c.put(np.maximum(g, -(R - size * (.32 + .28 * arm))), .46); c.put(np.abs(arm - .35 + .3 * noise(6, 59, z=k * .4)) * R * .30 + np.maximum(0, R - size * .86) - .010, .80, .2); c.put(circle((0, 0), .10 * size), 1., .9)
        else:
            u = (t - .56) / .44
            for i, (b, far, r) in enumerate(wisps):
                o = way(b); s = way(b + np.pi / 2); p = o * (.16 + far * out(u * 1.1, 2.2)); q = p - o * .36 * (1 - u) + s * .10 * np.sin(4 * u + i); f = drop(p, q, r * (1 - ease(.25, 1, u)), .003, bend=.30 * np.sin(i * 2 + 3 * u)) + .02 * billow(9, 61, z=k * .5)
                if r * (1 - ease(.25, 1, u)) > .01: c.put(f, .10, 0, line=.018, line_tone=.76)
            if u < .5: c.put(spark((0, 0), .52 * (1 - u * 2) ** .7, .4), .92, .5); f = np.abs(R - .24 - .66 * out(u * 1.6, 2)) - .022 * (1 - u * 2); c.put(f, .70, .1)
        for i in range(9):
            q = np.random.default_rng(500 + i); v = (t - q.uniform(.05, .5)) / .45
            if 0 < v < 1: b = q.uniform(0, TAU); c.put(circle(way(b + v) * (.30 + .60 * v) * q.uniform(.7, 1), .020 * np.sin(np.pi * v) + .002), .85, .3)
        frames.append(c)
    return frames


def ice():
    """Crystals that shoot out of one point, stand for a moment, crack and fall apart."""
    rng = np.random.default_rng(53); n = 9; a = np.radians(np.linspace(-8, 188, n) + rng.uniform(-7, 7, n)); long = rng.uniform(.56, .80, n) * (.86 + .28 * np.sin(np.clip(a, 0, np.pi))); wide = rng.uniform(.075, .115, n); order = np.argsort(-long); frames = []; root = np.array([0, -.42])
    def crystal(c, p, o, l, w, cover=1.):
        s = np.array([-o[1], o[0]]); q = [p - s * w * .55, p + s * w * .55, p + o * l * .72 + s * w, p + o * l + s * w * .15, p + o * l * .66 - s * w]; f = rock(q); side = (X - p[0]) * s[0] + (Y - p[1]) * s[1]; along = ((X - p[0]) * o[0] + (Y - p[1]) * o[1]) / l; c.put(f, np.where(side > w * .22, .33, np.where(side > -w * .40, 1., .66)) - .33 * (along < .18) * (side <= w * .22), .12, line=.012, line_tone=.08, alpha=cover)
    for k in range(16):
        c = Cel(); t = (k + .5) / 16; mist = []
        for i in range(9): u = np.clip(t * 1.1, 0, 1); b = np.radians(20 * i + 10); m = root + way(b) * [.74, .10] * out(u * 1.4, 2.4) + [0, -.07]; mist.append((*m, (.055 + .028 * (i % 3)) * out(u * 5) * (1 - ease(.45, 1, u)), 0))
        if t < .52:
            u = t / .52; grow = out(u * 3.4, 2.4) * (1 + .10 * np.sin(np.pi * np.clip(u * 2.6 - .5, 0, 1)))
            for i in order: crystal(c, root + way(a[i]) * .04, way(a[i]), long[i] * grow, wide[i] * out(u * 4))
            if u > .72:                                               # cracks run through them
                for i in order[:6]: o = way(a[i]); s = np.array([-o[1], o[0]]); p = root + o * long[i] * .42; c.put(blade(p - s * wide[i] * .9, p + s * wide[i] * .9 + o * .05, .011), .02)
        else:
            u = (t - .52) / .48
            for i in order:
                for j, (at, l) in enumerate(((.20, .34), (.52, .30), (.82, .24))):
                    q = np.random.default_rng(700 + 10 * i + j); o = way(a[i]); p = root + o * long[i] * at + o * (.22 + .30 * at) * out(u, 2) + [0, .10 * u - .62 * u * u]; m = way(a[i] + q.uniform(-2.6, 2.6) * u); s = 1 - ease(.40, 1, u)
                    if s > .04: crystal(c, p, m, long[i] * l * s, wide[i] * .78 * s)
        cloud(c, mist, k * .2, 13, line=.008, tones=(.70, .86, 1.), alpha=.92)
        for i in range(11):
            q = np.random.default_rng(800 + i); v = (t - .05 - .05 * i) / .40
            if 0 < v < 1: c.put(spark(root + way(q.uniform(.1, 3.0)) * q.uniform(.35, 1.1), .11 * np.sin(np.pi * v), 0), 1., .8)
        frames.append(c)
    return frames


def charge():
    """Loops: strokes fall into the middle, where a ball of light trembles."""
    rng = np.random.default_rng(59); n = 14; a = np.arange(n) * TAU / n + rng.uniform(-.16, .16, n); ph = rng.permutation(n) / n; frames = []
    for k in range(16):
        c = Cel(); t = k / 16
        for i in range(n):
            u = (t + ph[i]) % 1; o = way(a[i] + .55 * u); r = .70 * (1 - u ** 1.5) + .16; l = min(.36, .93 - r) * np.sin(np.pi * u) ** .8; c.put(blade(o * r, way(a[i] + .55 * u - .22) * (r + l), .030 * np.sin(np.pi * min(1, u + .1)) + .003, belly=.25), .82 if i % 3 else .98, .3 + .5 * u)
        p = np.sin(TAU * 2 * t); s = .185 + .018 * p; c.put(circle((0, 0), s) + .012 * noise(7, 67, z=(k % 8) * .5), .62, .2); c.put(circle((0, 0), s * .74), .95, .7); c.put(spark((0, 0), .44 + .07 * p, TAU / 4 * t), 1., 1.); frames.append(c)
    return frames


def hearts():
    """A friend is won: a heart springs up and bursts into small hearts and petals that float away."""
    rng = np.random.default_rng(61); frames = []; small = [(i * TAU / 9 + rng.uniform(-.2, .2), rng.uniform(.50, .86), rng.uniform(.085, .15), rng.uniform(-.4, .4)) for i in range(9)]; petals = [(rng.uniform(0, TAU), rng.uniform(.45, .92), rng.uniform(.05, .08), rng.uniform(0, 6)) for _ in range(12)]
    def draw(c, p, r, turn, wide=1.): c.put(heart(p, r, turn, wide), .60, line=.012, line_tone=.06); c.put(np.maximum(heart(p, r * .80, turn, wide), (X - p[0]) * .6 - (Y - p[1]) * .5 - r * .02), .84, .1); c.put(circle((p[0] - r * .36, p[1] + r * .40), r * .13), 1., .8)
    for k in range(16):
        c = Cel(); t = (k + .5) / 16
        for b, far, size, spin in petals:
            u = (t - .30) / .68
            if 0 < u < 1: leaf_shape(c, way(b) * far * out(u * 1.2, 2.2) + [.05 * np.sin(7 * u + spin), .14 * u - .10 * u * u], b + spin + 3 * u, size * np.sin(np.pi * min(1, .25 + .80 * u)) ** .6, np.cos(spin + 6 * u), .88)
        if t < .36: u = t / .36; r = .50 * (out(u * 2.2, 2.4) * (1 + .22 * np.sin(np.pi * np.clip(u * 1.9 - .3, 0, 1)))) * (1 + .18 * ease(.8, 1, u)); draw(c, (0, -.02), r, .06 * np.sin(9 * u), 1 + .10 * np.sin(8 * u))
        else:
            u = (t - .36) / .64
            if u < .45: f = np.abs(np.hypot(X, Y) - .30 - .60 * out(u * 1.7, 2.2)) - .024 * (1 - u / .45); c.put(f, .98, .5)
            for b, far, size, spin in small:
                s = size * out(u * 5) * (1 - ease(.55, 1, u))
                if s > .012: draw(c, way(b) * far * out(u * 1.25, 2.3) * [1, .88] + [.04 * np.sin(6 * u + b), .20 * u], s, spin * np.cos(5 * u), 1)
        for i in range(8):
            q = np.random.default_rng(900 + i); v = (t - .26 - .05 * i) / .36
            if 0 < v < 1: c.put(spark(way(q.uniform(0, TAU)) * q.uniform(.35, .85) + [0, .1 * v], .12 * np.sin(np.pi * v), 0), 1., .9)
        frames.append(c)
    return frames


def wisp():
    """Loops: a little ball of fog that has dozed off. It breathes, the curl on its head sways, once a round it peeps with one eye. The friends shoo it away."""
    frames = []
    for k in range(16):
        c = Cel(); t = k / 16; b = np.sin(TAU * t); wide, tall = 1 + .035 * b, 1 - .045 * b; y0 = -.17 + .030 * b
        for i in range(5):                                           # crumbs of fog that rise from it
            u = (t + i / 5) % 1; o = 2.4 * i + .9; c.put(circle(((.60 + .12 * np.sin(o * 3)) * np.cos(o), -.30 + 1.05 * u), .062 * np.sin(np.pi * u) + .002), .66, line=.013, line_tone=.20)
        sway = .20 * np.sin(TAU * t + .9); path = [np.array([.04, y0 + .34])]; a = np.pi / 2 + .25 + sway * .5
        for i in range(9): path.append(path[-1] + way(a) * (.105 - .006 * i)); a -= .20 + .085 * i + sway * .12
        curl = join([drop(path[i], path[i + 1], .110 - .0095 * i, .110 - .0095 * (i + 1)) for i in range(9)], .02); lit = np.clip((X - path[4][0]) * -.9 + (Y - path[4][1]) * 1.2 + .30, -1, 1); c.put(curl, bands(lit, (-.02, .42), (.36, .66, .96), .05 * noise(6, 71)), line=.017)
        body = [(0, .0, .46, .10), (-.43, -.15, .235, .0), (.43, -.14, .245, .02), (-.23, .27, .265, .02), (.24, .25, .275, .04), (-.24, -.27, .235, .08), (.23, -.28, .245, .10)]
        cloud(c, [(x * wide, y0 + y * tall, r, f) for x, y, r, f in body], .5 + .30 * np.sin(TAU * t), 73, line=.018, tones=(.36, .67, .97), wob=.07, edges=(-.22, .24))
        c.put(np.maximum(circle((0, y0 - .02), .33), -9), .955, soft=.05)                  # a clear place for the face
        for s in (-1, 1):
            ex, ey = s * .165 * wide, y0 + .035
            if s > 0 and k in (9, 10, 11, 12): c.put(circle((ex, ey), .055), 0.); c.put(circle((ex - .018, ey + .022), .018), 1.)
            else: c.put(np.maximum(np.abs(np.hypot(X - ex, Y - ey - .035) - .072) - .0155, Y - ey - .010), 0.)
            c.put(np.hypot((X - s * .275 * wide) / 1.25, Y - y0 + .085) - .050, .66, 1.)
        c.put(np.maximum(np.abs(np.hypot(X, Y - y0 + .045) - .034) - .0125, Y - y0 + .045), 0.); frames.append(c)
    return frames


SMOKE = [(196, 166, 138), (220, 198, 170), (239, 224, 198), (251, 243, 224), (255, 250, 236)]
MIST = [(122, 98, 176), (168, 143, 214), (211, 194, 242), (244, 236, 255), (255, 180, 210)]
BLOW = [(214, 78, 30), (246, 138, 44), (255, 208, 92), (255, 246, 200), (255, 252, 236)]
AIR = [(122, 176, 196), (176, 222, 226), (228, 248, 244), (255, 255, 250), (255, 255, 244)]
FIRE = [(170, 40, 24), (232, 84, 30), (255, 162, 52), (255, 232, 140), (255, 250, 220)]; WATER = [(26, 84, 152), (58, 146, 214), (134, 212, 242), (226, 250, 255), (255, 255, 255)]
WOOD = [(48, 100, 50), (108, 168, 62), (182, 222, 102), (244, 252, 196), (255, 255, 224)]; GLOW = [(222, 138, 40), (255, 196, 76), (255, 234, 150), (255, 252, 228), (255, 255, 246)]
NIGHT = [(48, 28, 84), (104, 66, 160), (178, 132, 224), (240, 214, 255), (255, 240, 255)]; FROST = [(62, 110, 178), (134, 186, 232), (204, 234, 250), (250, 255, 255), (255, 255, 255)]
LOVE = [(190, 58, 96), (244, 118, 146), (255, 176, 190), (255, 236, 236), (255, 255, 250)]; SOIL = [(94, 58, 40), (148, 96, 62), (192, 138, 92), (228, 188, 136), (244, 216, 172)]
LEAF = [(44, 106, 78), (88, 158, 90), (160, 206, 100), (224, 240, 156), (255, 255, 224)]; CHIP = [(140, 90, 50), (196, 140, 80), (236, 192, 128), (255, 232, 184), (255, 244, 216)]; GOLD = [(196, 116, 28), (242, 164, 48), (255, 206, 92), (255, 232, 158), (255, 244, 200)]
ALL = {'puff': (puff, SMOKE), 'hit': (hit, BLOW), 'slash': (slash, AIR), 'ring': (ring, SMOKE), 'fire': (fire, FIRE), 'water': (water, WATER), 'forest': (forest, WOOD), 'light': (light, GLOW), 'dark': (dark, NIGHT), 'ice': (ice, FROST), 'charge': (charge, GLOW), 'hearts': (hearts, LOVE), 'wisp': (wisp, MIST),
       'clods': (clods, SOIL), 'leafpop': (leafpop, LEAF), 'glint': (glint, GOLD), 'chips': (chips, CHIP), 'mown': (mown, LEAF)}

if __name__ == '__main__':
    OUT.mkdir(parents=True, exist_ok=True)
    for name in sys.argv[1:] or ALL:
        make, colours = ALL[name]; png = sheet(make(), 4); Image.fromarray(png, 'RGBA').save(OUT / f'{name}.png'); show(png, colours, path=f'D:/ClaudeTools/r33/v_{name}.jpg', scale=.75)
