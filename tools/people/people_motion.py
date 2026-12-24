"""2026-12-24 (Claude, owner: "所有人物和人物动作……还是僵硬死板"): whole-body performances for the hero and the residents, written as key poses.

A clip says at which second the weight, the pelvis, the chest, the head, each hand and each foot are where. Nothing is copied from frame to frame:
  * every part has its own timeline, and the parts follow each other (pelvis, chest, shoulders, elbows, hands; the eyes and the head lead when somebody looks)
  * a part does not stop dead: it runs through a damped spring, so it passes its mark a little and comes back (overlap and settle)
  * while a pose is held it still breathes and drifts by a degree or two (a moving hold)
  * feet stand on the ground; when one is set elsewhere it is lifted, carried and rolled down; a heel comes up by itself when the leg would be too short

Space as in hero_gait.py: 1 = the person's height, +x their left, -y ahead, +z up. Angles in degrees:
  pelvis, chest, head: (nod: + forwards, turn: + to their left, tip: + to their left)
  hips: (to their left, ahead, up) away from the standing pose
Hands: Hold(wrist, fingers, palm, pole, fist, shrug) in the frame of the chest, for either side: (outwards, up, ahead); the wrist from the shoulder joint in arm lengths.
"""
import sys, numpy as np
from pathlib import Path
from scipy.interpolate import PchipInterpolator
from scipy.signal import lfilter
HERE = Path(__file__).resolve().parent
for p in (HERE.parent / 'blender', Path('D:/Codex/lingmu-survival/tools/blender')):
    if p.exists(): sys.path.insert(0, str(p)); break
import hero_gait as G
from hero_gait import R, SIDES, Rig, frame, mix, rx, ry, rz, smooth, unit

FPS = 24


class Hold:
    def __init__(s, wrist, fingers, palm, pole=(.55, -.6, -.7), fist=.25, shrug=0., point=0.):
        s.v = np.r_[wrist, fingers, palm, pole, fist, shrug, point].astype(float)
    def but(s, wrist=None, fingers=None, palm=None, pole=None, fist=None, shrug=None):
        h = Hold(s.v[0:3], s.v[3:6], s.v[6:9], s.v[9:12], *s.v[12:]); 
        for k, a, b in ((wrist, 0, 3), (fingers, 3, 6), (palm, 6, 9), (pole, 9, 12)):
            if k is not None: h.v[a:b] = k
        if fist is not None: h.v[12] = fist
        if shrug is not None: h.v[13] = shrug
        return h
    def move(s, x=0, y=0, z=0): h = s.but(); h.v[:3] += (x, y, z); return h


def track(keys, t, loop):
    """keys: [(second, value)]; between them the value eases, at a turning point it rests for a moment."""
    keys = sorted(((float(a), np.atleast_1d(np.asarray(b, float))) for a, b in keys), key=lambda k: k[0]); T = t[-1]
    if loop:
        n = len(keys); keys = [(a - T, b) for a, b in keys[-min(n, 4):]] + keys + [(a + T, b) for a, b in keys[:min(n, 4)]]
    x = np.array([k[0] for k in keys]); y = np.stack([k[1] for k in keys])
    keep = np.r_[True, np.diff(x) > 1e-6]; x, y = x[keep], y[keep]
    if len(x) == 1: return np.repeat(y, len(t), 0)
    return PchipInterpolator(x, y, axis=0)(np.clip(t, x[0], x[-1]))


def follow(y, dt, beats, damping, loop):
    """What comes after a part on a spring: `beats` a second, damping 1 = no overshoot."""
    if beats <= 0: return y
    w = 2 * np.pi * beats; m = 8; h = dt / m; n = len(y); src = np.repeat(np.concatenate((y[:-1], y[:-1], y) if loop else (np.repeat(y[:1], 4, 0), y)), m, 0)
    # semi-implicit steps written as a recursive filter: x[k+1] = (2 - 2 z w h - w2h2) x[k] - (1 - 2 z w h) x[k-1] + w2h2 y[k]
    a1, a2, b = 2 - 2 * damping * w * h - (w * h) ** 2, -(1 - 2 * damping * w * h), (w * h) ** 2
    out = np.empty_like(src)
    for c in range(src.shape[1]):
        s = src[:, c]; o = s[0]; out[:, c] = lfilter([0, b], [1, -a1, -a2], s - o) + o
    out = out[::m]; return out[-n:]


def drift(t, T, seed, many=5):
    """Slow wandering that closes over the length of the clip, about -1 .. 1."""
    r = np.random.RandomState(seed); s = np.zeros_like(t)
    for k in range(1, many + 1): s += np.sin(2 * np.pi * (k + 1) * t / T + r.uniform(0, 6.28)) * r.uniform(.5, 1) / (1 + .35 * k)
    return s / 1.6


LAG = dict(hips=0, pelvis=0, chest=.05, head=.03, L=.07, R=.07)
SPRING = dict(hips=(3.4, .86), pelvis=(3.2, .72), chest=(2.7, .62), head=(2.5, .60), arm=(2.5, .58), hand=(3.4, .52))


class Clip:
    """Fill the timelines, then `solve`. `k(second, hips=…, chest=…)` sets any of them; `hold=True` keeps what they are."""
    def __init__(s, seconds, loop=True, breath=3.4, life=1.):
        s.T, s.loop, s.breath, s.life = seconds, loop, breath, life; s.keys = {k: [] for k in ('hips', 'pelvis', 'chest', 'head', 'L', 'R', 'footL', 'footR')}; s.spring = dict(SPRING); s.lag = dict(LAG); s.shake = []
    def k(s, at, **parts):
        for name, v in parts.items(): s.keys[name].append((at, v.v if isinstance(v, Hold) else v))
        return s
    def still(s, a, b, *parts):
        """These parts keep the value of key a until b."""
        for p in parts: v = dict(s.keys[p])[a]; s.keys[p].append((b, v))
        return s
    def beat(s, hand, a, b, times, move, bend=None):
        """A small repeated movement of a hand between a and b, `times` strokes: added to its place."""
        s.shake.append((hand, a, b, times, np.asarray(move, float), bend)); return s

    def solve(s, rig, style):
        n = int(round(s.T * FPS)) + 1; t = np.linspace(0, s.T, n); dt = t[1]; v = {}
        def get(name, d, sp=None):
            k = s.keys[name] or [(0, d)]; q = track([(a + s.lag.get(name, 0), b) for a, b in k], t, s.loop); f = s.spring.get(sp or name); return follow(q, dt, *f, s.loop) if f else q
        hips, pel, chest_, head_ = get('hips', (0, 0, 0)), get('pelvis', (0, 0, 0)), get('chest', (0, 0, 0)), get('head', (0, 0, 0))
        br = np.sin(2 * np.pi * round(s.T / s.breath) * t / s.T) if s.loop else np.sin(2 * np.pi * t / s.breath); late = np.roll(br, int(.35 * FPS)) if s.loop else np.sin(2 * np.pi * (t - .35) / s.breath); L = s.life
        w = lambda seed: drift(t, s.T, seed + int(style.get('seed', 0)) * 40)
        hips = hips + L * np.stack((.0022 * w(1), .0018 * w(2), .0022 * br - .0012 * np.abs(w(3))), 1)
        pel = pel + L * np.stack((.5 * w(4), .9 * w(5), .6 * w(6)), 1); chest_ = chest_ + L * np.stack((-1.5 * br + .5 * w(7), 1.1 * w(8), .7 * w(9)), 1); head_ = head_ + L * np.stack((.9 * late + 1.1 * w(10), 1.8 * w(11), 1.3 * w(12)), 1)
        def spin(e): return rz(e[:, 1]) * ry(e[:, 2] * 1.) * rx(e[:, 0])                # nod, then tip, then turn; +y turns the top towards +x (their left)
        P, C, H = spin(pel), spin(chest_), spin(head_); one = np.ones(n)
        D = {'Hips': P, 'Spine': mix(P, C, .34), 'Chest': mix(P, C, .70), 'UpperChest': C, 'Neck': mix(C, H, .45), 'Head': H}
        root = rig.p['Hips'] + np.stack((hips[:, 0], -hips[:, 1], hips[:, 2] + style.get('settle', -.006)), 1); where = {'Hips': root}
        def place(b):
            if b not in where: q = rig.parents[b]; where[b] = place(q) + D[q].apply(np.tile(rig.p[b] - rig.p[q], (n, 1)))
            return where[b]
        # ---- legs
        for side, suf, sg in SIDES:
            key = 'foot' + side[0]; rest = (sg * style['spread'], 0., 0., 0., sg * style['toes']); k = s.keys[key] or [(0, rest)]
            q = track(k, t, s.loop); ank = rig.p[side + 'Foot']; toe = rig.p[side + 'Toes']; ball = np.array([0, toe[1] - ank[1], toe[2] - ank[2]])
            turn = rz(q[:, 4]); hip = place('Hips') + P.apply(np.tile(rig.p[side + 'UpperLeg'] - rig.p['Hips'], (n, 1)))
            la, lb = (np.linalg.norm(rig.p[a] - rig.p[b]) for a, b in ((side + 'LowerLeg', side + 'UpperLeg'), (side + 'Foot', side + 'LowerLeg'))); far = (la + lb) * .992
            flat = np.stack((rig.p['Hips'][0] + q[:, 0], ank[1] - q[:, 1], ank[2] + q[:, 2]), 1); pitch = q[:, 3].copy()
            # the heel rises as far as the leg needs it (and as much as was asked for)
            base = flat + turn.apply(np.tile(ball, (n, 1)))
            def ankle(a): return base + (turn * rx(a)).apply(np.tile(-ball, (n, 1)))
            for _ in range(22): short = np.linalg.norm(ankle(pitch) - hip, axis=1) > far; pitch = np.where(short, pitch + 2.4, pitch)
            if s.loop: pitch = follow(pitch[:, None], dt, 7, 1, True)[:, 0]
            a = ankle(pitch); up = q[:, 2]
            D[side + 'Foot'] = turn * rx(pitch); D[side + 'Toes'] = turn * rx(np.where(up > .01, pitch * .4, 0))
            front = unit(turn.apply(np.tile([sg * .10, -1., .12], (n, 1)))); d = a - hip; long = np.minimum(np.linalg.norm(d, axis=1), (la + lb) * .9985); way = unit(d)
            front = unit(front - np.sum(front * way, 1, keepdims=True) * way); c = np.clip((la ** 2 + long ** 2 - lb ** 2) / (2 * la * long), -1, 1); knee = hip + way * (la * c)[:, None] + front * (la * np.sqrt(1 - c * c))[:, None]
            fore = np.array([0., -1, 0]); shin = hip + way * long[:, None] - knee; axis = np.cross(way, front)
            D[side + 'UpperLeg'] = frame(knee - hip, front) * frame(rig.p[side + 'LowerLeg'] - rig.p[side + 'UpperLeg'], fore).inv()
            D[side + 'LowerLeg'] = frame(shin, np.cross(axis, unit(shin))) * frame(rig.p[side + 'Foot'] - rig.p[side + 'LowerLeg'], fore).inv()
            D['knee_vol' + suf] = D[side + 'UpperLeg'] * half(D[side + 'UpperLeg'], D[side + 'LowerLeg']); D['hip_vol' + suf] = P * half(P, D[side + 'UpperLeg'])
        # ---- arms: the place on one spring, the hand on a quicker one behind it
        for side, suf, sg in SIDES:
            me = side[0]; k = s.keys[me] or [(0, style['rest'][me].v)]; raw = track([(a + s.lag[me], b) for a, b in k], t, s.loop); q = follow(raw, dt, *s.spring['arm'], s.loop); late_ = follow(np.roll(raw, 2, 0) if s.loop else np.concatenate((raw[:1], raw[:1], raw[:-2])), dt, *s.spring['hand'], s.loop)
            wr, fi, pa, po, fist, shrug = q[:, :3].copy(), late_[:, 3:6], late_[:, 6:9], q[:, 9:12], np.clip(late_[:, 12], 0, 1.05), q[:, 13] + 1.1 * L * br
            for hand, a, b, times, move, bend in s.shake:
                if hand != me: continue
                u = np.clip((t - a) / (b - a), 0, 1); env = smooth(u / .18) * smooth((1 - u) / .22); ph = 2 * np.pi * times * u; wr = wr + (np.sin(ph) * env)[:, None] * move
                if bend is not None: fi = fi + (np.sin(ph - .9) * env)[:, None] * np.asarray(bend, float)
            wr = wr + L * .010 * np.stack((w(20 + sg), .6 * w(24 + sg) + .5 * br, w(28 + sg)), 1)
            swap = lambda e: np.stack((sg * e[:, 0], -e[:, 2], e[:, 1]), 1)                 # (outwards, up, ahead) -> armature
            # an arm that hangs keeps to gravity; a raised one goes with the chest
            hang = np.clip((-wr[:, 1] - .45) / .45, 0, 1); carry = R.from_rotvec(C.as_rotvec() * (1 - .62 * hang)[:, None])
            raise_ = np.clip((wr[:, 1] + .25) / 1.1, 0, 1); clav = C * ry(-sg * (shrug + 17 * raise_)) * rz(-sg * 5 * np.clip(wr[:, 2] - .5, 0, .5) / .5 * 1.6); D[side + 'Shoulder'] = clav
            arm = sum(np.linalg.norm(rig.p[a] - rig.p[b]) for a, b in ((side + 'LowerArm', side + 'UpperArm'), (side + 'Hand', side + 'LowerArm'))); sh = place(side + 'UpperArm')
            goal = sh + carry.apply(swap(wr) * arm); swung = follow(goal, dt, 1.9, .42, s.loop); goal = goal + (swung - goal) * (.85 * hang)[:, None]      # a hanging arm is a pendulum
            up_, fo_, _ = limb(rig, side, sh, goal, carry.apply(swap(po)))
            hand = frame(carry.apply(swap(fi)), carry.apply(swap(pa))) * frame([sg, 0, 0], [0, 0, -1.]).inv()
            e = (fo_.inv() * hand).as_quat(); roll = np.degrees((np.unwrap(2 * np.arctan2(e[:, 0], e[:, 3])) + np.pi) % (2 * np.pi) - np.pi); fo_ = fo_ * rx(np.clip(roll, -110, 110) * .58)
            D[side + 'UpperArm'], D[side + 'LowerArm'], D[side + 'Hand'] = up_, fo_, hand; D['elbow_vol' + suf] = up_ * half(up_, fo_); D['shoulder_vol' + suf] = mix(clav, up_, .5)
            for finger, kf, z in (('Index', .84, 0), ('Middle', 1., 1), ('Ring', 1.08, 2), ('Pinky', 1.16, 3)):
                tot = np.zeros(n); f = np.clip(fist + .025 * L * w(33 + z), 0, 1.05)
                for joint, deg in (('Proximal', 60), ('Intermediate', 80), ('Distal', 48)): tot = tot + deg * kf * f; D[side + finger + joint] = hand * ry(sg * tot)
            th = np.zeros(n)
            for joint, deg in (('Proximal', 15), ('Intermediate', 28), ('Distal', 32)): th = th + deg * fist; D[side + 'Thumb' + joint] = hand * rz(sg * th * .55) * ry(sg * th * .8)
        return D, root


def half(a, b): return R.from_rotvec((a.inv() * b).as_rotvec() * .5)


def limb(rig, side, start, goal, pole):
    """Upper arm and forearm from the shoulder to the wrist, the elbow towards pole."""
    p0, p1, p2 = (rig.p[side + b] for b in ('UpperArm', 'LowerArm', 'Hand')); la, lb = np.linalg.norm(p1 - p0), np.linalg.norm(p2 - p1); d = goal - start; long = np.linalg.norm(d, axis=1); reach = np.clip(long, abs(la - lb) * 1.05 + .002, (la + lb) * .997); way = unit(d)
    pole = unit(pole - np.sum(pole * way, 1, keepdims=True) * way); c = np.clip((la ** 2 + reach ** 2 - lb ** 2) / (2 * la * reach), -1, 1); el = start + way * (la * c)[:, None] + pole * (la * np.sqrt(1 - c * c))[:, None]
    a, b = unit(el - start), unit(start + way * reach[:, None] - el); front = -pole; axis = np.cross(way, front); fore = np.array([0., -1, 0])
    return frame(a, np.cross(axis, a)) * frame(p1 - p0, fore).inv(), frame(b, np.cross(axis, b)) * frame(p2 - p1, fore).inv(), el
