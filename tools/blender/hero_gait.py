"""python -B tools/blender/hero_gait.py <Blender 4.2 io_scene_fbx folder> <out.fbx>                 the hero
python -B tools/blender/hero_gait.py <Blender 4.2 io_scene_fbx folder> <out.fbx> B02_npc_ali     a resident: FOLK

2026-12-22 (Claude): H01's walk / jog / run, authored from scratch instead of patching the old captured presets.
The old clips never rolled the foot, and the motion file's own avatar took a mid-stride frame for the T-pose, so the
hero ran on tiptoe with stiff arms (docs/35).

Each clip is two strides. Phase 0 is the LEFT foot's mid-stance in every clip, so neighbours in the blend tree have the
same leg on the ground. A planted foot goes heel -> flat -> ball -> toe, and the sole keeps still over the ground at the
clip's own speed (GAITS[..]['speed'], metres per second in the game). PlayerMover.Gaits holds the same numbers.

Units: 1 = the hero's height (1.183 m in the game: ModelLibrary.Place fits the pose the model file opens in, arms and
all, into HeroHeight 1.35, which leaves the standing boy that tall). Armature space: +x his left, -y forward, +z up.
Only curves are written; the bones, their rest pose and their names are H01_hero.fbx's own. No mesh goes into the file.

The residents share those bone names, so FOLK gives each of them a walk and a run of their own. Their clips live inside
their model file: the result is the whole file with those two takes replaced. NpcIdle.Gaits holds the same numbers.
"""
from array import array
from collections import Counter
from pathlib import Path
import sys

import numpy as np
from scipy.interpolate import CubicSpline
from scipy.spatial.transform import Rotation as R

sys.path.insert(0, str(Path(__file__).resolve().parent))
from qvh_hold import Motion, unit                                  # registers Blender's FBX codec from argv[1]
from anim_v4_fbx import AnimationFile, FPS, SECOND, SOURCE, aliases, child, encode_element, label
from io_scene_fbx import encode_bin

METRES = 1.183
OVER = 4                       # keys per 24 fps frame: a run stride lasts 10 frames, too coarse for a foot roll
TOE_BEND = 48
SIDES = (('Left_', '.L', 1), ('Right_', '.R', -1))

# frames  two strides at 24 fps            duty   share of a stride one foot is on the ground
# drop    pelvis below its standing height  bob    (rise at mid-stance: + walk, - run, phase lag)
# strike  sole pitch at contact, toe up +   flat / rise   share of the stance when it is flat / when the heel leaves
# off     sole pitch at toe-off             reach  how far the stance is centred ahead of (+) or behind (-) the hip
# swing   (share of the swing, x ahead of the hip, ankle height, sole pitch)
# pelvis  (lean, wave of the lean, turn, tip)   chest (lean, turn, tip)   head (nod, tip)
# arm     (middle, swing, fold of the elbow, held off the body, turned in)   whip: the elbow opens behind and closes in front by so much
# drag    how late the elbow, the hand and the head are (shares of a stride). 12-24 (Claude, owner: "人物动作还是僵硬死板"): the trunk hardly moved and
#         every joint arrived at once. Now the hips swing, the chest answers against them, elbows, hands and head follow one after the other.
GAITS = {
    'walk': dict(frames=36, speed=.80, duty=.60, drop=.0145, bob=(.0150, .0), strike=19, flat=.17, rise=.54, off=-48,
                 reach=-.006, spread=.056, toe_out=7, sway=.021, pelvis=(2.5, 1.8, 10.0, 5.6), chest=(2.0, -11.0, 3.6),
                 head=(-.5, 4.6), arm=(-2, 34, 17, 15, -8), whip=13, drag=(.055, .115, .11), shoulder=(6.0, 2.0), fist=.26,
                 swing=[(.30, -.098, .140, -48), (.58, .026, .132, -14), (.85, .118, .102, 15)]),
    'jog': dict(frames=28, speed=1.5, duty=.44, drop=.030, bob=(-.0165, .02), strike=11, flat=.15, rise=.46, off=-52,
                reach=-.016, spread=.053, toe_out=6, sway=.014, pelvis=(5.5, 2.4, 11.0, 5.2), chest=(8.0, -14.0, 4.0),
                head=(-3.0, 4.8), arm=(-6, 43, 52, 19, 2), whip=21, drag=(.055, .115, .11), shoulder=(8.5, 3.0), fist=.42,
                swing=[(.28, -.165, .172, -64), (.57, .020, .152, -35), (.83, .135, .116, 2)]),
    # full stick: GameSession.SwapHero sets 2.4 m/s
    'run': dict(frames=24, speed=2.4, duty=.32, drop=.040, bob=(-.0255, .025), strike=7, flat=.13, rise=.42, off=-55,
                reach=-.020, spread=.048, toe_out=5, sway=.010, pelvis=(10.0, 3.8, 14.0, 7.0), chest=(17.5, -19.0, 6.0),
                head=(-8.0, 6.0), arm=(-10, 57, 80, 20, 9), whip=27, drag=(.055, .110, .11), shoulder=(12.0, 4.2), fist=.56,
                swing=[(.27, -.190, .236, -90), (.55, .030, .206, -56), (.81, .172, .152, -6)]),
}


# The residents. Feet: swing keys come from the hero's clip named in 'like', scaled to the resident's leg.
# lift = how much of the hero's step height; the rest as above. metres = the model's scale in Town.unity.
FOLK = {
    # short legs under a wide skirt, a stiff ankle joint high in the sock: small quick steps, elbows bent, rocking a little
    'B01_npc_granny': dict(metres=1.2851, walk=dict(like='walk', lift=.72, turn=.36, frames=34, speed=.58, duty=.66, drop=.010, bob=(.0065, 0),
        strike=7, flat=.2, rise=.62, off=-17, reach=.004, spread=.076, toe_out=9, sway=.026, pelvis=(1.5, 1.2, 6.5, 6.2), chest=(6.0, -7.0, 5.0),
        head=(-2.5, 4.6), arm=(7, 21, 40, 22, 2), whip=10, drag=(.05, .11, .12), shoulder=(4.0, 1.6), fist=.22),
        run=dict(like='jog', lift=.62, turn=.36, frames=26, speed=1.15, duty=.52, drop=.018, bob=(-.0050, .02), strike=5, flat=.18, rise=.5,
        off=-23, reach=-.004, spread=.074, toe_out=8, sway=.020, pelvis=(3, 1.8, 8.0, 6.0), chest=(9.0, -9, 4.6), head=(-2.0, 4.4),
        arm=(3, 27, 64, 23, 6), whip=13, drag=(.05, .11, .12), shoulder=(5.0, 2.2), fist=.35)),
    # a carpenter: long arms swinging from square shoulders, heavy boots set down wide
    'B02_npc_ali': dict(metres=1.3034, walk=dict(like='walk', lift=1.0, turn=1, frames=32, speed=.86, duty=.61, drop=.016, bob=(.0100, 0),
        strike=17, flat=.17, rise=.54, off=-42, reach=-.004, spread=.082, toe_out=12, sway=.025, pelvis=(1.5, 1.8, 11.0, 5.8), chest=(1.0, -13.0, 4.8),
        head=(-1, 3.2), arm=(-2, 37, 20, 17, -8), whip=13, drag=(.055, .12, .10), shoulder=(7.5, 2.6), fist=.42),
        run=dict(like='run', lift=1.0, turn=1, frames=22, speed=2.4, duty=.34, drop=.038, bob=(-.0165, .025), strike=7, flat=.13, rise=.42,
        off=-52, reach=-.022, spread=.074, toe_out=9, sway=.012, pelvis=(7.5, 3.0, 14, 6.0), chest=(13, -18, 5.0), head=(-4.5, 4.2),
        arm=(-10, 54, 76, 20, 6), whip=24, drag=(.055, .11, .11), shoulder=(11, 3.8), fist=.62)),
    # light on her feet, elbows tucked, hands a little in front of the wide cuffs and skirt
    'B03_npc_lumi': dict(metres=1.3257, walk=dict(like='walk', lift=.9, turn=1, frames=32, speed=.82, duty=.60, drop=.012, bob=(.0100, 0),
        strike=13, flat=.16, rise=.52, off=-46, reach=-.004, spread=.056, toe_out=3, sway=.021, pelvis=(1.0, 1.6, 10.0, 6.4), chest=(.5, -9, 4.2),
        head=(-1.0, 4.4), arm=(3, 25, 32, 22, 6), whip=12, drag=(.06, .13, .12), shoulder=(4.8, 1.8), fist=.18),
        run=dict(like='run', lift=.86, turn=.9, frames=22, speed=1.9, duty=.37, drop=.030, bob=(-.0145, .025), strike=8, flat=.13, rise=.42,
        off=-50, reach=-.018, spread=.054, toe_out=3, sway=.011, pelvis=(6.0, 2.8, 12, 5.6), chest=(9.5, -14, 4.4), head=(-3.5, 4.4),
        arm=(-3, 38, 76, 23, 9), whip=18, drag=(.06, .12, .12), shoulder=(8, 3.2), fist=.36)),
}


def smooth(x):
    k = np.clip(x, 0, 1)
    return k * k * (3 - 2 * k)


def rx(deg): return R.from_euler('x', np.reshape(np.asarray(deg, float), (-1, 1)), degrees=True)
def ry(deg): return R.from_euler('y', np.reshape(np.asarray(deg, float), (-1, 1)), degrees=True)
def rz(deg): return R.from_euler('z', np.reshape(np.asarray(deg, float), (-1, 1)), degrees=True)


def mix(a, b, k):
    """Part-way from rotation a to b (both arrays)."""
    return R.from_rotvec((b * a.inv()).as_rotvec() * k) * a


def frame(along, front):
    """Rotation whose columns are along, front made square to it, and their cross product."""
    a = unit(np.atleast_2d(along))
    f = np.atleast_2d(front)
    f = unit(f - np.sum(f * a, axis=-1, keepdims=True) * a)
    return R.from_matrix(np.stack((a, f, np.cross(a, f)), axis=-1))


class Rig:
    """Rest pose in armature space, read from the bind pose of the shipped hero."""
    def __init__(self, fb):
        pose = next(o for o in fb.objects if o.id == b'Pose')
        world = {}
        for node in pose.elems:
            if node.id == b'PoseNode':
                owner = fb.ids.get(child(node, b'Node').props[0])
                if owner is not None and owner.id == b'Model':
                    world[label(owner)] = np.array(child(node, b'Matrix').props[0]).reshape(4, 4).T
        base = np.linalg.inv(world['Armature'])
        self.parents = fb.parent_names()
        self.bones = [b for b in fb.models if b in world and fb.models[b].props[2] == b'LimbNode']
        self.p, self.r, self.scale = {}, {}, 1
        for b in self.bones:
            m = base @ world[b]
            size = np.linalg.norm(m[:3, 0])
            self.p[b], self.r[b] = m[:3, 3], R.from_matrix(m[:3, :3] / size)
        order, seen = [], set()
        while len(order) < len(self.bones):                         # parents first
            for b in self.bones:
                if b not in seen and (self.parents[b] == 'Armature' or self.parents[b] in seen):
                    order.append(b); seen.add(b)
        self.bones = order
        self.soles = {side: self.sole(fb, base, world, side) for side, _, _ in SIDES}

    def sole(self, fb, base, world, side):
        """Underside of a boot: points relative to the ankle (ahead, up) and how much of each one the toes carry."""
        mesh = max((o for o in fb.objects if o.id == b'Geometry' and o.props[2] == b'Mesh'),
                   key=lambda o: len(child(o, b'Vertices').props[0]))
        xyz = np.array(child(mesh, b'Vertices').props[0]).reshape(-1, 3)
        w = {}
        for c in fb.objects:
            if c.id == b'Deformer' and c.props[2] == b'Cluster' and label(c) in (side + 'Foot', side + 'Toes'):
                full = np.zeros(len(xyz))
                full[np.array(child(c, b'Indexes').props[0])] = np.array(child(c, b'Weights').props[0])
                bind = base @ np.array(child(c, b'TransformLink').props[0]).reshape(4, 4).T @ \
                    np.array(child(c, b'Transform').props[0]).reshape(4, 4).T
                w[label(c)] = full
                points = xyz @ bind[:3, :3].T + bind[:3, 3]
        foot, toes = w[side + 'Foot'], w[side + 'Toes']
        low = np.flatnonzero((foot + toes > .9) & (points[:, 2] < .016))
        ankle = self.p[side + 'Foot']
        return np.stack((ankle[1] - points[low, 1], points[low, 2] - ankle[2]), axis=1), (toes / np.maximum(foot + toes, 1e-6))[low]

    def under(self, side, pitch, bend):
        """Height of the boot's lowest point below the ankle, for a sole pitch and a toe bend in degrees."""
        pts, share = self.soles[side]
        toe = np.array([self.p[side + 'Foot'][1] - self.p[side + 'Toes'][1], self.p[side + 'Toes'][2] - self.p[side + 'Foot'][2]])
        def spin(v, deg):
            c, q = np.cos(np.radians(deg)), np.sin(np.radians(deg))
            return np.stack((c * v[:, 0] - q * v[:, 1], q * v[:, 0] + c * v[:, 1]), axis=1)
        low = np.empty(len(pitch))
        for i, (a, b) in enumerate(zip(pitch, bend)):
            foot = spin(pts, a)
            toes = spin(toe[None], a) + spin(pts - toe, a + b)
            low[i] = ((1 - share) * foot[:, 1] + share * toes[:, 1]).min()
        return low


def stance(g, rig, side):
    """One foot over one stride. Returns ankle x (ahead of the hip centre), ankle z, sole pitch, on-ground mask, toe bend."""
    n = g['n']
    phase = (np.arange(n) / g['per'] + .5) % 1 - .5                 # 0 = mid-stance
    ankle, toe = rig.p[side + 'Foot'], rig.p[side + 'Toes']
    tall = ankle[2]
    ball = np.array([ankle[1] - toe[1], toe[2]])                    # ahead of the ankle, height
    heel = np.array([g['heel'], 0.])                                # the rounded back edge of the boot
    travel = g['speed'] / g['metres'] * g['time']                   # ground covered in one stride
    half = g['duty'] / 2

    def pitch(s):
        down = g['strike'] * (1 - smooth(s / g['flat'])) if g['flat'] > 0 else 0
        k = np.clip((s - g['rise']) / (1 - g['rise']), 0, 1)
        return down + g['off'] * k ** 1.75

    def planted(ph):
        s = (ph + half) / (2 * half)
        x = g['reach'] - travel * ph                                # where the ankle would be with the sole flat
        a = np.radians(pitch(s))
        c, q = np.cos(a), np.sin(a)
        out = np.empty((len(ph), 2))
        for i in range(len(ph)):
            pivot = heel if a[i] > 0 else ball
            v = np.array([0., tall]) - pivot
            out[i] = np.array([x[i], 0]) + pivot + [c[i] * v[0] - q[i] * v[1], q[i] * v[0] + c[i] * v[1]]
        a = np.degrees(a)
        return out[:, 0], -rig.under(side, a, np.clip(-a, 0, TOE_BEND)), a

    e = 1e-4
    x0, z0, a0 = planted(np.array([half - e, half]))
    x1, z1, a1 = planted(np.array([-half, -half + e]))
    span = 1 - g['duty']
    v0 = [(k[1] - k[0]) / e * span for k in (x0, z0, a0)]
    v1 = [(k[1] - k[0]) / e * span for k in (x1, z1, a1)]
    v1[0] *= .82                                                    # the boot meets the ground almost at its speed
    v1[1] = -.16 if g['duty'] < .5 else -.10
    v1[2] = 0
    keys = np.array([(0, x0[1], z0[1], a0[1])] + g['swing'] + [(1, x1[0], z1[0], a1[0])], float)
    fly = [CubicSpline(keys[:, 0], keys[:, j + 1], bc_type=((1, v0[j]), (1, v1[j]))) for j in range(3)]

    on = np.abs(phase) <= half + 1e-9
    x, z, a = np.empty(n), np.empty(n), np.empty(n)
    x[on], z[on], a[on] = planted(phase[on])
    s = ((phase - half) % 1) / span
    for out, f in zip((x, z, a), fly):
        out[~on] = f(s[~on])
    # toes stay flat while the heel rises and straighten in the air; the tip must clear the ground on its way
    bend = np.clip(-a, 0, TOE_BEND) * np.where(on, 1, 1 - .75 * smooth(s / .38))
    floor = -rig.under(side, a, bend)
    soft = .007 * smooth(s / .12) * smooth((1 - s) / .12) + 1e-7
    z = np.where(on, z, floor + soft * np.logaddexp(0, (z - floor) / soft))
    return x, z, a, on, bend


def author(rig, g):
    """World rotation of every bone (samples x bones) and the pelvis track for one clip."""
    n, per = g['n'], g['per']
    t = np.arange(n) / per                                          # strides
    w = 2 * np.pi
    legs = {}
    for side, _, sign in SIDES:
        track = stance(g, rig, side)
        shift = 0 if sign > 0 else int(round(per / 2))
        legs[side] = [np.roll(v[:-1], shift) for v in track]
        legs[side] = [np.r_[v, v[:1]] for v in legs[side]]

    # ---- pelvis: rises over the leg in a walk, sinks into it in a run
    bob, lag = g['bob']
    height = rig.p['Hips'][2] - g['drop'] + bob * np.cos(2 * w * (t - lag))
    if bob < 0:                                                     # a run hangs a little longer in the air
        height += -bob * .22 * np.cos(4 * w * (t - lag))
    sway = g['sway'] * np.cos(w * (t - .02))                        # towards the leg that carries him
    hips = np.stack((rig.p['Hips'][0] + sway, np.full(n, rig.p['Hips'][1]), height), axis=1)
    surge = .006 * np.sin(2 * w * (t - .06))                        # slows on contact, speeds up on push-off
    hips[:, 1] += surge
    lean, wave, twist, roll = g['pelvis']
    # left leg forward at -.25 of its mid-stance: that hip leads (turn right = -z)
    lead = np.sin(w * t)                                            # +1 when the left leg trails
    hip_rot = rz(twist * np.sin(w * (t + .02))) * ry(-roll * np.cos(w * (t - .03))) * rx(lean + wave * np.cos(2 * w * (t - .12)))

    # ---- trunk: answers the pelvis, a little late
    c_lean, c_twist, c_roll = g['chest']
    chest = rz(c_twist * np.sin(w * (t - .025))) * ry(c_roll * np.cos(w * (t - .06))) * \
        rx(c_lean + wave * .9 * np.cos(2 * w * (t - .17)))
    nod, sway_h = g['head']; d_elbow, d_hand, d_head = g.get('drag', (.035, .075, .10))
    # the eyes stay on the way ahead; the head tips after the shoulders and dips a moment after each landing
    head = rz(-.12 * c_twist * np.sin(w * (t - .06))) * ry(-sway_h * np.cos(w * (t - d_head))) * \
        rx(nod + 1.15 * wave * np.cos(2 * w * (t - .17 - .6 * d_head)))
    D = {'Hips': hip_rot, 'Spine': mix(hip_rot, chest, .30), 'Chest': mix(hip_rot, chest, .66), 'UpperChest': chest,
         'Neck': mix(chest, head, .5), 'Head': head}

    # ---- legs
    pos = {'Hips': hips}
    centre = hips[:, 0] - sway
    need = np.zeros(n)
    leg = {}
    for side, _, sign in SIDES:
        x, z, a, on, _ = legs[side]
        a_len = np.linalg.norm(rig.p[side + 'LowerLeg'] - rig.p[side + 'UpperLeg'])
        b_len = np.linalg.norm(rig.p[side + 'Foot'] - rig.p[side + 'LowerLeg'])
        wide = np.full(n, g['spread'])
        lift = np.clip((z - rig.p[side + 'Foot'][2]) / .12, 0, 1)
        wide += .010 * lift                                         # the passing boot swings round the other one
        ankle = np.stack((centre + sign * wide, rig.p['Hips'][1] - x, z), axis=1)
        off = rig.p[side + 'UpperLeg'] - rig.p['Hips']
        hip = hips + hip_rot.apply(np.tile(off, (n, 1)))
        leg[side] = (ankle, a_len, b_len, off)
        d = ankle - hip
        flat = np.hypot(d[:, 0], d[:, 1])
        limit = (a_len + b_len) * .988
        need = np.maximum(need, -d[:, 2] - np.sqrt(np.maximum(0, limit ** 2 - flat ** 2)))
    if need.max() > 0:                                              # let the pelvis yield where a leg would over-reach
        ring = np.r_[need[:-1]]
        for _ in range(int(per * .06) or 1):
            ring = np.maximum(ring, .5 * (np.roll(ring, 1) + np.roll(ring, -1)))
        k = max(1, int(per * .05))
        kernel = np.hanning(2 * k + 3); kernel /= kernel.sum()
        ring = np.convolve(np.r_[ring, ring, ring], kernel, 'same')[len(ring):2 * len(ring)]
        hips[:, 2] -= np.r_[ring, ring[:1]]
    for side, suffix, sign in SIDES:
        ankle, la, lb, off = leg[side]
        x, z, a, on, bend = legs[side]
        hip = hips + hip_rot.apply(np.tile(off, (n, 1)))
        d = ankle - hip
        dist = np.minimum(np.linalg.norm(d, axis=1), (la + lb) * .9985)
        way = unit(d)
        front = unit(np.stack((np.full(n, sign * .16), np.full(n, -1.), np.full(n, .10)), axis=1))
        front = unit(front - np.sum(front * way, axis=1, keepdims=True) * way)
        cos = np.clip((la ** 2 + dist ** 2 - lb ** 2) / (2 * la * dist), -1, 1)
        knee = hip + way * (la * cos)[:, None] + front * (la * np.sqrt(1 - cos ** 2))[:, None]
        thigh0 = rig.p[side + 'LowerLeg'] - rig.p[side + 'UpperLeg']
        shin0 = rig.p[side + 'Foot'] - rig.p[side + 'LowerLeg']
        fore = np.array([0., -1, 0])
        shin = hip + way * dist[:, None] - knee
        D[side + 'UpperLeg'] = frame(knee - hip, front) * frame(thigh0, fore).inv()
        side_axis = np.cross(way, front)
        D[side + 'LowerLeg'] = frame(shin, np.cross(side_axis, unit(shin))) * frame(shin0, fore).inv()
        turn_out = rz(np.full(n, sign * g['toe_out']))
        D[side + 'Foot'] = turn_out * rx(-a)
        D[side + 'Toes'] = turn_out * rx(-a - bend)
        half = R.from_rotvec((D[side + 'UpperLeg'].inv() * D[side + 'LowerLeg']).as_rotvec() * .5)
        D['knee_vol' + suffix] = D[side + 'UpperLeg'] * half
        half = R.from_rotvec((hip_rot.inv() * D[side + 'UpperLeg']).as_rotvec() * .5)
        D['hip_vol' + suffix] = hip_rot * half

    # ---- arms: opposite the leg on the same side, shoulder first, elbow and wrist late
    mid, amp, fold, out, turn_in = g['arm']
    s_twist, s_lift = g['shoulder']
    run = np.clip((fold - 20) / 62, 0, 1)
    for side, suffix, sign in SIDES:
        # +1 = this arm is in front. The left arm leads with the right leg: that is when the left leg trails.
        def wave_at(late): return sign * np.sin(w * (t + .055 - late))
        fwd, late, last = wave_at(0), wave_at(d_elbow), wave_at(d_hand)
        clav = chest * rz(sign * -s_twist * fwd) * ry(sign * -s_lift * (.4 + .6 * np.abs(fwd)))
        D[side + 'Shoulder'] = clav
        # the back swing is shorter and opens the elbow, the front swing folds it
        swing = mid + amp * np.where(fwd > 0, .86, 1.) * fwd
        apart = out + (3 + 5 * run) * np.maximum(0, -fwd)
        bend = np.maximum(4, fold + g.get('whip', 6 + 9 * run) * late + (4 + 5 * run) * np.cos(2 * w * (t - .08)) * run)
        turn_arm = turn_in + 13 * run * np.maximum(0, late)
        # T-pose arm along +-x: lower it to the side, swing it about the hip axis, then roll it inwards
        lower = rx(-swing) * ry(sign * (90 - apart))
        upper = trunk_only(chest, .55) * lower * rx(turn_arm)
        D[side + 'UpperArm'] = upper
        fore_rot = upper * rz(-sign * bend)
        D[side + 'LowerArm'] = fore_rot
        # knuckles trail the forearm
        flick = (13 + 7 * run) * (last - late) * 2.2      # the hand hangs behind the forearm and catches up
        D[side + 'Hand'] = fore_rot * rz(-sign * (4 + flick)) * rx(np.full(n, 10 * (1 - run)))
        D['elbow_vol' + suffix] = upper * rz(-sign * bend * .5)
        D['shoulder_vol' + suffix] = mix(clav, upper, .5)
        curl = g['fist']
        for finger, k in (('Index', .92), ('Middle', 1.), ('Ring', 1.05), ('Pinky', 1.1)):
            total = np.zeros(n)
            for joint, deg in (('Proximal', 58), ('Intermediate', 78), ('Distal', 46)):
                total = total + deg * k * curl * (1 + .05 * last)
                D[side + finger + joint] = D[side + 'Hand'] * ry(sign * total)
        thumb = np.zeros(n)
        for joint, deg in (('Proximal', 14), ('Intermediate', 26), ('Distal', 30)):
            thumb = thumb + deg * curl
            D[side + 'Thumb' + joint] = D[side + 'Hand'] * rz(sign * thumb * .55) * ry(sign * thumb * .8)
    return D, hips, legs


def trunk_only(chest, k):
    """The arm hangs from the shoulders but keeps to gravity: take part of the chest's rotation."""
    return R.from_rotvec(chest.as_rotvec() * k)


def bake(fb, take, rig, g):
    """Write the clip's curves over a take of the hero file. g['pose']: ready made (rotations, hips), one sample a frame."""
    D, hips = g['pose'] if 'pose' in g else author(rig, g)[:2]
    n = g['n']
    ticks = np.round(np.arange(n) * SECOND / FPS / g.get('over', OVER)).astype(np.int64)
    channels = fb.channels(take)
    still = R.from_quat(np.tile([0, 0, 0, 1.], (n, 1)))
    world = {}
    for b in rig.bones:
        parent = rig.parents[b]
        d = D.get(b)
        if d is None:
            d = world[parent][1] if parent in world else still
        world[b] = (d * rig.r[b], d)
    arm = R.from_euler('x', -90, degrees=True)
    for b in list(rig.bones) + ['Armature']:
        if b == 'Armature':
            move, turn = np.zeros((n, 3)), np.tile([-90., 0, 0], (n, 1))
        else:
            parent = rig.parents[b]
            up = world[parent][0] if parent in world else still
            turn = np.degrees(np.unwrap((up.inv() * world[b][0]).as_euler('xyz'), axis=0))
            base = rig.r[parent].inv().apply(rig.p[b] - rig.p[parent]) if parent in rig.p else None
            move = hips if b == 'Hips' else np.tile(base, (n, 1))
        for kind, data in ((0, move), (1, turn), (2, np.ones((n, 3)))):
            for axis in range(3):
                c = channels.get((b, kind, axis))
                if c is not None:
                    write(c, ticks, data[:, axis])
    end = int(ticks[-1])
    for p in child(fb.stacks[take], b'Properties70').elems:
        if p.props[0] in (b'LocalStop', b'ReferenceStop'):
            p.props[-1] = end
    entry = next(t for t in fb.takes if t.props == [take.encode()])
    for name in (b'LocalTime', b'ReferenceTime'):
        child(entry, name).props[:] = [0, end]
    return arm


def write(node, ticks, values):
    values = np.asarray(values, dtype=np.float32)
    if np.ptp(values) < 1e-6:
        ticks, values = ticks[[0, -1]], values[[0, -1]]
    for key, data in ((b'KeyTime', ticks.tolist()), (b'KeyValueFloat', values.tolist()), (b'KeyAttrFlags', [24836]),
                      (b'KeyAttrRefCount', [len(values)])):
        p = child(node, key).props
        p[0] = array(p[0].typecode, data)
    attr = child(node, b'KeyAttrDataFloat').props
    attr[0] = attr[0][:4]
    child(node, b'Default').props[0] = float(values[0])


def prepare(g):
    g.setdefault('metres', METRES)
    g.setdefault('heel', -.045)
    g['time'] = g['frames'] / FPS / 2                               # seconds per stride
    g['per'] = g['frames'] * OVER / 2                               # samples per stride
    g['n'] = g['frames'] * OVER + 1
    return g


def build(out, more=None):
    """The hero's motion file: walk, jog, run and whatever `more` holds ({clip: dict(pose=, n=, over=1)})."""
    fb = AnimationFile(SOURCE)
    rig = Rig(fb)
    takes = aliases()
    names = {'walk': takes['walk'], 'run': takes['run'], 'jog': 'Armature|jog'}
    fb.duplicate(takes['run'], names['jog'])
    for clip, g in GAITS.items():
        bake(fb, names[clip], rig, prepare(g))
    for clip, g in (more(rig) if more else {}).items():
        names[clip] = 'Armature|' + clip
        if names[clip] not in fb.stacks: fb.duplicate(takes['run'], names[clip])
        bake(fb, names[clip], rig, g)
    keep = {o.props[0] for o in fb.objects if o.id == b'NodeAttribute' or (o.id == b'Model' and o.props[2] != b'Mesh')}
    selected = set(names.values())
    for take in selected:
        nodes = [fb.stacks[take].props[0]]
        for node in nodes:
            nodes.extend(e.props[1] for e in fb.by_parent[node])
        keep.update(nodes)
    fb.objects[:] = [o for o in fb.objects if o.props[0] in keep]
    fb.links[:] = [e for e in fb.links if e.props[1] in keep and (not e.props[2] or e.props[2] in keep)]
    fb.takes[:] = [t for t in fb.takes if t.id == b'Current' or t.props[0].decode() in selected]
    # The nodes carry the rest pose too, so an importer that reads them instead of the avatar still finds a T-pose.
    for b in rig.bones:
        parent = rig.parents[b]
        up = rig.r[parent] if parent in rig.r else R.identity()
        euler = (up.inv() * rig.r[b]).as_euler('xyz', degrees=True)
        at = up.inv().apply(rig.p[b] - (rig.p[parent] if parent in rig.p else 0))
        for p in child(fb.models[b], b'Properties70').elems:
            if p.props[0] == b'Lcl Rotation': p.props[-3:] = list(map(float, euler))
            if p.props[0] == b'Lcl Translation': p.props[-3:] = list(map(float, at))
    counts = Counter(o.id for o in fb.objects)
    counts[b'GlobalSettings'] = 1
    defs = child(fb.root, b'Definitions')
    defs.elems[:] = [o for o in defs.elems if o.id != b'ObjectType' or o.props[0] in counts]
    for entry in defs.elems:
        if entry.id == b'ObjectType':
            child(entry, b'Count').props[0] = counts[entry.props[0]]
    child(defs, b'Count').props[0] = sum(counts.values())
    Path(out).parent.mkdir(parents=True, exist_ok=True)
    encode_bin.write(str(out), encode_element(fb.root), fb.version)
    after = AnimationFile(out)
    assert set(after.stacks) == selected and not any(o.id == b'Geometry' for o in after.objects)
    assert after.parent_names() == {k: v for k, v in fb.parent_names().items()}
    return names, rig


def build_folk(name, out, more=None):
    """A resident's own model file with new walk and run takes; mesh, skin and every other take stay as they are."""
    who = FOLK[name]
    fb = AnimationFile(SOURCE.parents[1] / name / (name + '.fbx'))
    rig, hero = Rig(fb), Rig(AnimationFile(SOURCE))
    def leg(r): return sum(np.linalg.norm(r.p[b] - r.p[a]) for a, b in (('Left_UpperLeg', 'Left_LowerLeg'), ('Left_LowerLeg', 'Left_Foot')))
    k, tall, was = leg(rig) / leg(hero), rig.p['Left_Foot'][2], hero.p['Left_Foot'][2]
    clips = {}
    for clip in ('walk', 'run'):
        g = dict(who[clip], metres=who['metres'], heel=.8 * min(rig.soles[s][0][:, 0].min() for s, _, _ in SIDES))
        g['swing'] = [(s, x * k, tall + (z - was) * k * g['lift'], a * g['turn']) for s, x, z, a in GAITS[g['like']]['swing']]
        clips[clip] = prepare(g)
        bake(fb, 'Armature|' + clip, rig, g)
    for clip, g in (more(rig) if more else {}).items():
        take = 'Armature|' + clip
        if take not in fb.stacks: fb.duplicate('Armature|idle', take)
        bake(fb, take, rig, g)
    encode_bin.write(str(out), encode_element(fb.root), fb.version)
    return clips


if __name__ == '__main__':
    clips = GAITS
    if len(sys.argv) > 3: clips = build_folk(sys.argv[3], Path(sys.argv[2]))
    else: build(Path(sys.argv[2]))
    for clip, g in clips.items():
        step = g['speed'] * g['time'] / 2
        print(f"{clip}: {g['frames']} frames, stride {g['time']:.4f} s, {2 / g['time']:.2f} steps/s, step {step:.3f} m, duty {g['duty']}")
    print('wrote', sys.argv[2])
