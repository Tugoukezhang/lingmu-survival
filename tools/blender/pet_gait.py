"""python -B tools/blender/pet_gait.py <Blender 4.2 io_scene_fbx folder> <in.fbx> <out.fbx> [walk,trot,run]

2026-12-22 (Claude, owner: "宠物站着和动起来都很死板"): the pets' walk, trot and run, authored on their own skeletons.
The old clips swung straight legs from the hip under one stiff block of a body, and the run was the walk played wider.

Here every paw is set on the ground and stays there while the body travels over it; the leg is solved from hip to paw, so
knees and elbows bend, the paw folds on its way forward and spreads on contact. On four legs the hips and the chest are two
blocks joined by a bending back: they roll and turn against each other in the walk, and arch and stretch in the gallop. The
shark and the star bear waddle on two short legs. Ears, tail tips and fur get their own swing at run time (SpringBones).

Units: 1 = one unit of the model file (its height, bar the shadow cat's .873). Armature space, +z up, ground at z = 0.
speed = units a second: PetClips.Ground holds the same numbers. The pose the clips start from is the first frame of idle.
A base form and its evolved form share one skeleton, so a species has one set of numbers; the paws are fitted to each skin.
Only the curves of these takes change; a missing trot is added as a copy of the run.
"""
from collections import Counter
from pathlib import Path
import sys

import numpy as np
from scipy.interpolate import CubicSpline
from scipy.spatial.transform import Rotation as R

sys.path.insert(0, str(Path(__file__).resolve().parent))
from qvh_hold import Motion, unit                                  # registers Blender's FBX codec from argv[1]
from anim_v4_fbx import AnimationFile, SECOND, child, encode_element, label
from hero_gait import frame, mix, smooth, write
from io_scene_fbx import encode_bin

FPS, OVER = 30, 4                                                   # frames below are 30 fps; OVER keys for each of them
T = 'tripo::'

# ahead: which way the model looks along y. legs: hip/shoulder, knee/elbow, hock/wrist, toes. L and R are the pet's own.
RIGS = {
    'fox': dict(ahead=1, pelvis=[T + 'Root'], mid=[(T + 'Spine_0', .45)], chest=[T + 'Spine_1'], neck=T + 'Head_0', head=T + 'Head_1',
                tail=['bone_1', 'CloudTip'],
                legs=dict(LF=[T + '0_Right_Limb_%d' % i for i in range(4)], RF=[T + 'Spine_2', 'bone_24', 'bone_25', 'bone_26'],
                          LH=[T + '0_Left_Limb_%d' % i for i in range(4)], RH=['bone_6'] + [T + '1_Right_Limb_%d' % i for i in range(3)])),
    'pup': dict(ahead=1, pelvis=[T + 'Spine_0'], mid=[(T + 'Spine_1', .25), (T + 'Spine_2', .55)], chest=[T + 'Head_0'], neck=None, head=T + 'Head_1',
                tail=['bone_29', 'bone_30', T + 'Tail_0'],
                legs=dict(LF=[T + '0_Left_Limb_%d' % i for i in range(4)], RF=[T + '0_Right_Limb_%d' % i for i in range(4)],
                          LH=[T + '1_Left_Limb_%d' % i for i in range(3)], RH=[T + '1_Right_Limb_%d' % i for i in range(4)])),
    'shadecat': dict(ahead=1, pelvis=[T + 'Root', T + 'Head_0'], mid=[(T + 'Head_1', .22), (T + 'Spine_0', .58)],
                     chest=[T + 'Spine_1', T + 'Spine_2', 'bone_24', 'bone_29'], neck='bone_6', head='bone_7', tail=['bone_34', 'CloudTip'],
                     legs=dict(LF=[T + '1_Right_Limb_%d' % i for i in range(4)], RF=[T + '1_Left_Limb_%d' % i for i in range(4)],
                               LH=['bone_35', T + '0_Right_Limb_0', T + '0_Right_Limb_1'], RH=[T + '0_Left_Limb_%d' % i for i in range(4)])),
    'acorn': dict(ahead=1, pelvis=['Hips'], mid=[('Spine', .5)], chest=['Chest'], neck=None, head='Head', tail=['Tail1', 'Tail2', 'Tail3'],
                  legs=dict(LF=['UpperArm.L', 'LowerArm.L', 'Hand.L'], RF=['UpperArm.R', 'LowerArm.R', 'Hand.R'],
                            LH=['Thigh.L', 'Shin.L', 'Foot.L'], RH=['Thigh.R', 'Shin.R', 'Foot.R'])),
    'shark': dict(ahead=-1, tail=['CloudFin']), 'starbear': dict(ahead=-1, tail=[]),
}
for two in ('shark', 'starbear'):
    RIGS[two].update(pelvis=['Hips'], mid=[('Spine', .25), ('Chest', .65)], chest=['UpperChest'], neck='Neck', head='Head',
                     legs=dict(LH=['Left_UpperLeg', 'Left_LowerLeg', 'Left_Foot', 'Left_Toes'], RH=['Right_UpperLeg', 'Right_LowerLeg', 'Right_Foot', 'Right_Toes']),
                     arms=dict(L=['Left_Shoulder', 'Left_UpperArm', 'Left_LowerArm', 'Left_Hand'], R=['Right_Shoulder', 'Right_UpperArm', 'Right_LowerArm', 'Right_Hand']))

# frames at 30 fps = one stride. phase = middle of each paw's time on the ground, duty = that time's share of the stride.
# lift: how high a paw is carried (front, hind); fold: how far it curls under (deg); off: its pitch as it leaves (deg);
# reach: middle of the ground stroke ahead of (+) or behind (-) the place where the paw stands.
# vault: how far (chest, hips) rise over a standing leg. bob / pitch / flex: keys (phase, value) of a closed curve; pitch > 0
# lifts the nose; flex +1 = back arched, -1 = stretched; arch: degrees (hips, chest) bend at flex 1; pull: how much it shortens.
# roll, yaw: (hips, chest) degrees; nod: head degrees; tail: (sideways, up and down, carried higher by) degrees; sway: towards the standing side.
TROT = dict(LF=.0, RH=-.03, RF=.5, LH=.47)                          # diagonal pairs, the hind paw a touch first
WALK = dict(LH=.47, LF=.75, RH=.97, RF=.25)                         # one paw at a time, each forepaw after the hind one on its side
LEAP = dict(RH=0, LH=.075, LF=.42, RF=.52)                          # hind pair, long reach, fore pair, gathered under the body
def bound(a, b, low=1.): return dict(bob=[(.04, -a * low), (.235, a * 1.25), (.47, -a * 1.1 * low), (.76, b)],
                                     flex=[(-.06, .70), (.235, -1.0), (.50, .10), (.78, 1.0)])
GAITS = {
    'fox': dict(
        walk=dict(frames=15, speed=.92, duty=.58, phase=WALK, lift=(.062, .050), fold=(58, 38), off=(-32, -30), reach=(.004, -.010), drop=.010,
                  vault=(.008, .006), roll=(3.0, 2.6), yaw=(4.5, 5.0), nod=2.2, tail=(9, 3), sway=.012),
        trot=dict(frames=12, speed=2.05, duty=.34, phase=TROT, lift=(.105, .085), fold=(82, 56), off=(-42, -40), reach=(.006, -.004), drop=.016,
                  bob=[(0, -.020), (.25, .026), (.5, -.020), (.75, .026)], pitch=[(.08, -1.2), (.33, 1.5), (.58, -1.2), (.83, 1.5)],
                  roll=(2.6, 2.0), yaw=(4.0, 4.5), nod=3.2, tail=(6, 8), sway=.007),
        run=dict(frames=12, speed=4.05, duty=.205, phase=LEAP, lift=(.145, .120), fold=(104, 72), off=(-52, -48), reach=(.006, .018), drop=.026,
                 pitch=[(.015, 2.5), (.215, 7.5), (.475, -7.0), (.765, 1.0)], arch=(17, 11), pull=.030, roll=(2.0, 1.6), yaw=(2.6, 2.6), nod=5.5, tail=(6, 13), sway=.004,
                 **bound(.027, .050))),
    'pup': dict(
        walk=dict(frames=16, speed=.92, duty=.57, phase=WALK, lift=(.070, .058), fold=(56, 38), off=(-30, -30), reach=(.004, -.008), drop=.012,
                  vault=(.010, .008), roll=(4.2, 3.4), yaw=(5.5, 5.5), nod=3.0, tail=(16, 4), sway=.015),
        trot=dict(frames=12, speed=2.05, duty=.34, phase=TROT, lift=(.120, .098), fold=(80, 56), off=(-42, -40), reach=(.006, -.004), drop=.020,
                  bob=[(0, -.024), (.25, .032), (.5, -.024), (.75, .032)], pitch=[(.08, -1.6), (.33, 1.9), (.58, -1.6), (.83, 1.9)],
                  roll=(3.4, 2.6), yaw=(5.0, 5.0), nod=4.2, tail=(13, 9), sway=.009),
        run=dict(frames=12, speed=4.05, duty=.21, phase=LEAP, lift=(.160, .135), fold=(100, 70), off=(-50, -48), reach=(.006, .018), drop=.030,
                 pitch=[(.015, 3.0), (.215, 8.5), (.475, -8.0), (.765, 1.0)], arch=(15, 10), pull=.028, roll=(2.4, 2.0), yaw=(3.0, 3.0), nod=6.5, tail=(8, 14), sway=.005,
                 **bound(.031, .056))),
    # the cat: shoulders and hips slide under a head that stays level, paws set down softly
    'shadecat': dict(
        walk=dict(frames=17, speed=.86, duty=.60, phase=dict(LH=.47, LF=.72, RH=.97, RF=.22), lift=(.056, .044), fold=(62, 42), off=(-34, -34), reach=(.008, -.008), drop=.016,
                  vault=(.007, .006), roll=(3.8, 4.8), yaw=(6.5, 7.0), nod=1.2, tail=(14, 2), sway=.016),
        trot=dict(frames=12, speed=1.95, duty=.36, phase=TROT, lift=(.088, .070), fold=(86, 60), off=(-44, -42), reach=(.008, -.004), drop=.022,
                  bob=[(0, -.014), (.25, .018), (.5, -.014), (.75, .018)], pitch=[(.08, -.8), (.33, 1.0), (.58, -.8), (.83, 1.0)],
                  roll=(2.8, 3.0), yaw=(5.0, 5.5), nod=1.8, tail=(9, 6), sway=.010),
        run=dict(frames=12, speed=3.75, duty=.20, phase=LEAP, lift=(.130, .105), fold=(108, 76), off=(-54, -50), reach=(.010, .022), drop=.030,
                 pitch=[(.015, 2.0), (.215, 7.0), (.475, -6.5), (.765, .5)], arch=(21, 14), pull=.042, roll=(1.8, 1.5), yaw=(2.2, 2.2), nod=4.5, tail=(5, 15), sway=.004,
                 **bound(.026, .044))),
    # short legs under a heavy coat: quick steps and a waddle; in a hurry it hops, flat out it bounds like a ball
    'acorn': dict(
        walk=dict(frames=11, speed=.60, duty=.55, phase=WALK, lift=(.040, .034), fold=(34, 30), off=(-22, -28), reach=(.004, -.012), drop=.006,
                  vault=(.007, .006), roll=(5.6, 4.6), yaw=(7.0, 5.5), nod=2.4, tail=(17, 4), sway=.015),
        trot=dict(frames=9, speed=1.60, duty=.26, phase=TROT, lift=(.066, .058), fold=(50, 40), off=(-32, -34), reach=(.004, -.010), drop=.008,
                  bob=[(0, -.014), (.25, .026), (.5, -.014), (.75, .026)], pitch=[(.08, -1.8), (.33, 2.2), (.58, -1.8), (.83, 2.2)],
                  roll=(4.2, 3.4), yaw=(6.0, 5.0), nod=3.2, tail=(12, 6, 12), sway=.010),
        run=dict(frames=10, speed=3.30, duty=.120, phase=LEAP, lift=(.092, .082), fold=(66, 48), off=(-38, -36), reach=(.004, -.004), drop=.010,
                 pitch=[(.015, 2.0), (.215, 6.0), (.475, -8.0), (.765, 0.0)], arch=(6, 7), pull=.014, roll=(2.8, 2.4), yaw=(3.0, 3.0), nod=5.0, tail=(7, 7, 36), sway=.004,
                 **bound(.018, .052, .8))),
    # two short legs under a round body. lean: how far it tips forward; arm: (forward, swing, out, flap, elbow) degrees
    'shark': dict(
        walk=dict(frames=13, speed=.60, duty=.56, phase=dict(LH=0, RH=.5), lift=(0, .034), fold=(0, 20), off=(0, -20), reach=(0, -.002), drop=0, spread=-.010,
                  bob=[(0, .009), (.25, -.003), (.5, .009), (.75, -.003)], lean=(3, 1.5), roll=(4.5, 8.0), yaw=(8, -5), nod=2.6, tail=(16, 5), sway=.026, arm=(4, 22, 6, 5, 6)),
        trot=dict(frames=11, speed=1.65, duty=.24, phase=dict(LH=0, RH=.5), lift=(0, .056), fold=(0, 34), off=(0, -30), reach=(0, -.004), drop=.006, spread=-.014,
                  bob=[(0, -.010), (.25, .026), (.5, -.010), (.75, .026)], lean=(9, 2.5), roll=(4.5, 7.5), yaw=(9, -6), nod=3.4, tail=(18, 9), sway=.020, arm=(-8, 30, 22, 10, 10)),
        run=dict(frames=9, speed=3.30, duty=.135, phase=dict(LH=0, RH=.5), lift=(0, .072), fold=(0, 46), off=(0, -38), reach=(0, -.006), drop=.008, spread=-.018,
                 bob=[(0, -.012), (.25, .034), (.5, -.012), (.75, .034)], lean=(17, 3), roll=(4.0, 6.0), yaw=(9, -7), nod=3.6, tail=(16, 12), sway=.014, arm=(-34, 18, 46, 12, 8))),
    'starbear': dict(
        walk=dict(frames=15, speed=.70, duty=.56, phase=dict(LH=0, RH=.5), lift=(0, .046), fold=(0, 30), off=(0, -30), reach=(0, -.004), drop=.006, spread=-.022,
                  bob=[(0, .010), (.25, -.009), (.5, .010), (.75, -.009)], lean=(2, 1.5), roll=(3.5, 5.5), yaw=(8, -7), nod=2.4, tail=(0, 0), sway=.022, arm=(4, 26, 5, 3, 16)),
        trot=dict(frames=12, speed=1.75, duty=.27, phase=dict(LH=0, RH=.5), lift=(0, .076), fold=(0, 48), off=(0, -40), reach=(0, -.008), drop=.012, spread=-.028,
                  bob=[(0, -.012), (.25, .026), (.5, -.012), (.75, .026)], lean=(7, 2.5), roll=(3.4, 5.0), yaw=(9, -9), nod=3.2, tail=(0, 0), sway=.015, arm=(-2, 34, 10, 4, 38)),
        run=dict(frames=11, speed=3.20, duty=.165, phase=dict(LH=0, RH=.5), lift=(0, .100), fold=(0, 64), off=(0, -46), reach=(0, -.010), drop=.016, spread=-.032,
                 bob=[(0, -.015), (.25, .032), (.5, -.015), (.75, .032)], lean=(14, 3), roll=(3.0, 4.0), yaw=(10, -11), nod=3.4, tail=(0, 0), sway=.010, arm=(-8, 40, 14, 5, 56))),
}


NEAR = dict(H=.52, F=.45)


class Pet:
    """The standing pose in armature space (first frame of idle), and the skin of every paw."""
    def __init__(self, fb, spec):
        self.fb, self.spec, self.loose = fb, spec, False              # loose: legs hidden in the coat may stretch to their paw
        world = {}
        for node in next(o for o in fb.objects if o.id == b'Pose').elems:
            if node.id == b'PoseNode':
                owner = fb.ids.get(child(node, b'Node').props[0])
                if owner is not None and owner.id == b'Model':
                    world[label(owner)] = np.array(child(node, b'Matrix').props[0]).reshape(4, 4).T
        base = np.linalg.inv(world['Armature'])
        self.parents = fb.parent_names()
        names = [b for b in fb.models if b in world and fb.models[b].props[2] == b'LimbNode']
        bind = {b: base @ world[b] for b in names}
        self.bones, seen = [], set()
        while len(self.bones) < len(names):                         # parents first
            for b in names:
                if b not in seen and (self.parents[b] not in names or self.parents[b] in seen):
                    self.bones.append(b); seen.add(b)
        idle = Motion(fb, 'Armature|idle')
        self.p, self.r = {}, {}
        for b in self.bones:
            up = self.parents[b]
            move = idle.track(b, 0)[0]
            self.r[b] = idle.rotation(b)[0]
            self.p[b] = self.p[up] + self.r[up].apply(move) if up in self.p else move
        self.f = np.array([0., spec['ahead'], 0.])                  # forward
        self.s = np.cross(self.f, [0, 0, 1.])                       # the pet's own right
        self.two = len(spec['legs']) == 2
        self.hold(world, base, bind)
        legs = spec['legs']
        self.centre = {e: np.mean([self.p[legs[s + e][0]] for s in 'LR'], axis=0) for e in 'HF' if 'L' + e in legs}
        self.paw = {}
        for k in legs:                                              # it rolls over the front half of the paw
            pts = self.stand[k]; low = pts[pts[:, 2] < pts[:, 2].min() + .02]; ahead = low @ self.f
            tip = low[ahead > np.quantile(ahead, .45)].mean(0)
            self.paw[k] = np.array([tip[0], tip[1], low[:, 2].min()])

    def hold(self, world, base, bind):
        """Skin points of each paw's underside, stored in the axes of the standing pose for every bone that pulls on them."""
        mesh = max((o for o in self.fb.objects if o.id == b'Geometry' and o.props[2] == b'Mesh'), key=lambda o: len(child(o, b'Vertices').props[0]))
        xyz = np.array(child(mesh, b'Vertices').props[0]).reshape(-1, 3)
        w, rest = {}, None
        for c in self.fb.objects:
            if c.id == b'Deformer' and c.props[2] == b'Cluster' and any(e.id == b'Weights' for e in c.elems):
                full = np.zeros(len(xyz)); full[np.array(child(c, b'Indexes').props[0])] = np.array(child(c, b'Weights').props[0])
                w[label(c)] = full
                if rest is None:
                    m = base @ np.array(child(c, b'TransformLink').props[0]).reshape(4, 4).T @ np.array(child(c, b'Transform').props[0]).reshape(4, 4).T
                    rest = xyz @ m[:3, :3].T + m[:3, 3]
        self.skin, self.rest, self.bind, self.total = w, rest, bind, np.maximum(sum(w.values()), 1e-9)
        self.sole, self.stand = {}, {}
        for k, v in self.spec['legs'].items():
            mine = self.share(v[2:])
            pts = np.flatnonzero(mine > .30); pts = pts[rest[pts, 2] < rest[pts, 2].min() + .07]
            if len(pts) > 260: pts = pts[np.argsort(rest[pts, 2])[:260]]
            self.sole[k] = self.patch(pts)
            self.stand[k] = sum(a * (local + self.p[b]) for b, a, local in self.sole[k])

    def share(self, bones):
        """How much of every vertex belongs to these bones."""
        return sum(self.skin.get(b, 0) for b in bones) / self.total

    def patch(self, pts):
        """Chosen vertices as (bone, weight, place in the axes of its standing pose)."""
        parts = []
        for b, full in self.skin.items():
            if b not in self.p or full[pts].max() <= 0: continue
            turn = R.from_matrix(self.bind[b][:3, :3] / np.linalg.norm(self.bind[b][:3, 0]))
            local = (self.r[b] * turn.inv()).apply(self.rest[pts] - self.bind[b][:3, 3])
            parts.append((b, (full[pts] / self.total[pts])[:, None], local))
        return parts

    def under(self, k, world):
        """Height of the lowest skin point of a paw (or of any patch) in every sample."""
        z = sum(a[:, 0] * (np.einsum('tj,vj->tv', world[b][0].as_matrix()[:, 2], local) + world[b][1][:, 2:3]) for b, a, local in (self.sole[k] if isinstance(k, str) else k))
        return z.min(1)

    def complete(self, out, n):
        """Turn (from the standing pose) and position of every bone; bones without a track of their own ride on their parent."""
        world, still = {}, R.from_quat(np.tile([0, 0, 0, 1.], (n, 1)))
        for b in self.bones:
            up = self.parents[b]
            if b in out: world[b] = out[b]
            elif up in world: world[b] = (world[up][0], world[up][1] + world[up][0].apply(np.tile(self.p[b] - self.p[up], (n, 1))))
            else: world[b] = (still, np.tile(self.p[b], (n, 1)))
        return world


def closed(keys, t):
    """A smooth loop through (phase, value) keys."""
    keys = sorted((k[0] % 1, k[1]) for k in keys); x = np.array([k[0] for k in keys]); y = np.array([k[1] for k in keys], float)
    return CubicSpline(np.r_[x, x[0] + 1], np.r_[y, y[0]], bc_type='periodic')((t - x[0]) % 1 + x[0])


class Block:
    """A rigid piece of the body: turned about a point, then moved. One rotation and one shift for each sample."""
    def __init__(self, rot, pivot, shift): self.rot, self.pivot, self.shift = rot, pivot, shift
    def __call__(self, point): return self.rot.apply(np.tile(np.asarray(point, float) - self.pivot, (len(self.shift), 1))) + self.pivot + self.shift


def tilt(pet, pitch, roll, yaw):
    """Nose up, right side down, turned left; degrees, about the pet's own axes."""
    n = max(len(np.atleast_1d(v)) for v in (pitch, roll, yaw))
    def turn(axis, deg): return R.from_rotvec(np.outer(np.radians(np.broadcast_to(deg, n)), axis))
    return turn(np.array([0, 0, 1.]), yaw) * turn(pet.f, roll) * turn(pet.s, pitch)


def step(g, k, t):
    """One paw through a stride: how far it is ahead of its place, its height, its pitch (toes up +), on the ground?"""
    n = len(t); i = 1 if k[1] == 'H' else 0
    phase = (t - g['phase'][k] + .5) % 1 - .5
    half, travel = g['duty'] / 2, g['speed'] * g['time']
    off, lift, fold, reach = g['off'][i], g['lift'][i], g['fold'][i], g['reach'][i]
    def ground(ph):
        s = (ph + half) / g['duty']
        return reach - travel * ph, 8 * (1 - smooth(s / .16)) + off * np.clip((s - .60) / .40, 0, 1) ** 1.6
    e, span = 1e-4, 1 - g['duty']
    x0, a0 = ground(np.array([half - e, half])); x1, a1 = ground(np.array([-half, -half + e]))
    v0 = [(q[1] - q[0]) / e * span for q in (x0, a0)]; v1 = [(q[1] - q[0]) / e * span * m for q, m in ((x1, .8), (a1, 0))]
    size = x1[0] - x0[1]
    x_f = CubicSpline([0, .24, .62, .90, 1], [x0[1], x0[1] - .10 * size, reach + .16 * size, x1[0] + .07 * size, x1[0]], bc_type=((1, v0[0]), (1, v1[0])))
    a_f = CubicSpline([0, .22, .52, .84, 1], [a0[1], min(-fold, a0[1]), -fold * .62, 6, a1[0]], bc_type=((1, v0[1]), (1, v1[1])))
    z_f = CubicSpline([0, .30, .60, .88, 1], [0, lift, lift * .92, lift * .26, 0], bc_type=((1, lift * 2.0), (1, -lift * 1.6)))
    on = np.abs(phase) <= half + 1e-9; s = ((phase - half) % 1) / span
    x, z, a = np.empty(n), np.zeros(n), np.empty(n)
    x[on], a[on] = ground(phase[on]); x[~on], z[~on], a[~on] = x_f(s[~on]), np.maximum(0, z_f(s[~on])), a_f(s[~on])
    return x, z, a, on


def place(pet, g, k, x, z, a):
    """Hock / wrist track and the paw's turns for that path. The height is settled against the skin later."""
    v = pet.spec['legs'][k]; n = len(x); ankle, paw = pet.p[v[2]], pet.paw[k]
    curl = np.clip(-a, 0, 60) * (.62 if len(v) > 3 else 0)          # the toes stay flat while the heel lifts, then hang
    foot, toe = tilt(pet, a, 0, 0), tilt(pet, a + curl, 0, 0)
    spot = paw + np.outer(x, pet.f) + np.outer(np.full(n, g.get('spread', 0) * (1 if k[0] == 'R' else -1)), pet.s)
    pos = spot + foot.apply(np.tile(ankle - paw, (n, 1))); pos[:, 2] += z - paw[2]
    return [pos, foot, toe]


def softmax(a, b, k):
    """The larger of the two, with a rounded corner: exactly the larger one once they are k apart."""
    return np.maximum(a, b) + np.maximum(k - np.abs(a - b), 0) ** 2 / (4 * k)


def leg(pet, k, hip, ankle, foot, toe, out, splay=0, near=0, room=None):
    """Two-bone solve from the hip to the hock. Knees bend forward, elbows back; splay turns them outward by degrees.
    Knee and thigh turn about one hinge across the leg, so nothing flips when a short leg is drawn up or swings level.
    near: a paw in the air stays this far under its hip, in lengths of the leg; a stub leg carried high would pass through it.
    room: how far a paw may be pressed down for that (a stub leg must not be pushed back onto the ground in mid-swing).
    Returns how far the leg is stretched, and how much lower than asked the paw is carried."""
    v = pet.spec['legs'][k]; p = pet.p; n = len(ankle)
    a, b = np.linalg.norm(p[v[1]] - p[v[0]]), np.linalg.norm(p[v[2]] - p[v[1]])
    low = np.broadcast_to(near, n) * (a + b); d = ankle - hip; want = -d[:, 2]
    under = np.where(low > 0, softmax(want, np.sqrt(np.maximum(0, low ** 2 - d[:, 0] ** 2 - d[:, 1] ** 2)), .25 * (a + b) * np.clip(low / (.5 * (a + b)), 1e-3, 1)), want)
    if room is not None: under = want - softmax(want - under, -room, .02 * (a + b))
    ankle = ankle - np.outer(under - want, [0, 0, 1.]); d = ankle - hip; far = np.linalg.norm(d, axis=1); way = unit(d)
    dist = np.clip(far, abs(a - b) + .004, (a + b) * .9985)
    bend = (1 if k[1] == 'H' else -1) * pet.f
    wide = np.radians(np.broadcast_to(splay, n))[:, None]
    front = np.cos(wide) * bend + np.sin(wide) * pet.s * (1 if k[0] == 'R' else -1)
    front = unit(np.cross(np.cross(front, [0, 0, 1.]), way))
    cos = np.clip((a * a + dist ** 2 - b * b) / (2 * a * dist), -1, 1)
    knee = hip + way * (a * cos)[:, None] + front * (a * np.sqrt(1 - cos ** 2))[:, None]
    end = ankle if pet.loose else hip + way * dist[:, None]; side = np.cross(way, front)
    out[v[0]] = (frame(knee - hip, np.cross(side, unit(knee - hip))) * frame(p[v[1]] - p[v[0]], bend).inv(), hip)
    out[v[1]] = (frame(end - knee, np.cross(side, unit(end - knee))) * frame(p[v[2]] - p[v[1]], bend).inv(), knee)
    out[v[2]] = (foot, end)
    if len(v) > 3: out[v[3]] = (toe, end + foot.apply(np.tile(p[v[3]] - p[v[2]], (n, 1))))
    return far / (a + b), under - want


def plant(pet, g, paws, blocks, out, loop=True):
    """Solve the legs, lower the body where a standing leg falls short, and settle every paw's skin on its height."""
    n = len(next(iter(paws.values()))[0]); g['sunk'] = 0.
    for block, pair in blocks:
        need = np.zeros(n)
        for k in pair:
            v = pet.spec['legs'][k]; reach = (np.linalg.norm(pet.p[v[1]] - pet.p[v[0]]) + np.linalg.norm(pet.p[v[2]] - pet.p[v[1]])) * .985
            d = paws[k][0] - block(pet.p[v[0]]); flat = np.hypot(d[:, 0], d[:, 1])
            need = np.maximum(need, np.where(paws[k][4], -d[:, 2] - np.sqrt(np.maximum(0, reach ** 2 - np.minimum(flat, reach) ** 2)), 0))
        if need.max() > 0:                                          # a loop goes round; a single take starts and ends as it stands
            if loop: need = need[:-1]
            def beside(v): return (np.roll(v, 1), np.roll(v, -1)) if loop else (np.r_[v[:1], v[:-1]], np.r_[v[1:], v[-1:]])
            for _ in range(8): need = np.maximum(need, .5 * sum(beside(need)))
            for _ in range(8): need = (sum(beside(need)) + 2 * need) / 4
            if loop: need = np.r_[need, need[:1]]
            block.shift[:, 2] -= need
        g['sunk'] = max(g['sunk'], float(need.max()))
    for turn in range(5):
        far, pressed = {}, {}
        for block, pair in blocks:
            for k in pair:
                pos, foot, toe, z, on = paws[k]
                used, pressed[k] = leg(pet, k, block(pet.p[pet.spec['legs'][k][0]]), pos, foot, toe, out, g.get('splay', {}).get(k, 0), g.get('near', NEAR)[k[1]] * smooth(z / .04), .6 * np.maximum(z, 0) if pet.two else None)
                far[k] = float(used[on].max()) if on.any() else 0.
        world = pet.complete(out, n)
        gap = {k: paws[k][3] - pet.under(k, world) for k in paws}
        if turn < 4:
            for k in paws: paws[k][0][:, 2] += gap[k] - pressed[k]
    g['far'] = far
    down = {k: paws[k][4] for k in paws if paws[k][4].any()}
    g['slip'] = {k: float(np.linalg.norm((out[pet.spec['legs'][k][2]][1] - paws[k][0])[on, :2], axis=1).max()) for k, on in down.items()}
    g['gap'] = {k: (float(gap[k][on].min()), float(gap[k][on].max())) for k, on in down.items()}


def tail(pet, g, hips, out, t, lh):
    """The tail leaves the hips late, each joint later than the last."""
    side, high, carry = (*g['tail'], 0)[:3]; n = len(t); w = 2 * np.pi; prev = None
    beat = hips.shift[:, 2] - hips.shift[:, 2].mean(); beat = beat / max(1e-6, np.abs(beat).max())
    ring = lambda late: np.interp((t - late) % 1, t, beat)
    for i, b in enumerate(pet.spec['tail']):
        late = .10 + .09 * i
        curl = tilt(pet, -high * .55 * ring(late) - carry / len(pet.spec['tail']), 0, side * np.sin(w * (t - lh - late)) * (.6 + .4 * i))
        if prev is None: out[b] = (mix(hips.rot, R.from_quat(np.tile([0, 0, 0, 1.], (n, 1))), .8 if carry else .35) * curl, hips(pet.p[b]))
        else: out[b] = (out[prev][0] * curl, out[prev][1] + out[prev][0].apply(np.tile(pet.p[b] - pet.p[prev], (n, 1))))
        prev = b


def skull(pet, out, neck, head):
    """Neck and head on top of the chest."""
    n = len(head.as_quat()); spec = pet.spec; hold = spec['neck'] or spec['head']
    at = out[spec['chest'][0]]; at = at[1] + at[0].apply(np.tile(pet.p[hold] - pet.p[spec['chest'][0]], (n, 1)))
    if spec['neck']:
        out[spec['neck']] = (neck, at)
        at = at + neck.apply(np.tile(pet.p[spec['head']] - pet.p[spec['neck']], (n, 1)))
    out[spec['head']] = (head, at)


def four(pet, g, t):
    """Four legs: hips and chest as two blocks, the back bending between them."""
    n = len(t); w = 2 * np.pi; up = np.array([0, 0, 1.]); spec = pet.spec; lh, lf = g['phase']['LH'], g['phase']['LF']
    zero = np.zeros(n); keys = lambda name: closed(g[name], t) if name in g else zero
    bob, pitch, flex = keys('bob') - g['drop'], keys('pitch'), keys('flex')
    arch, pull, vault = g.get('arch', (0, 0)), g.get('pull', 0), g.get('vault', (0, 0))
    gallop = 'flex' in g
    # the hip whose leg swings forward leads and drops; the chest answers the other way
    def lead(ph): return np.sin(w * (t - ph))                       # that side's paw goes from front (-1) to back (+1)
    def over(ph): return np.cos(w * (t - ph))                       # +1 while that side carries
    span = np.linalg.norm((pet.centre['F'] - pet.centre['H'])[:2]); rise = np.sin(np.radians(pitch)) * span / 2
    hips = Block(tilt(pet, pitch - arch[0] * flex, -g['roll'][0] * over(lh), -g['yaw'][0] * lead(lh)), pet.centre['H'],
                 np.outer(bob - rise + vault[1] * np.cos(2 * w * (t - lh)), up) + np.outer(pull * flex, pet.f) - np.outer(g['sway'] * over(lh), pet.s))
    chest = Block(tilt(pet, pitch + arch[1] * flex, -g['roll'][1] * over(lf), -g['yaw'][1] * lead(lf)), pet.centre['F'],
                  np.outer(bob + rise + vault[0] * np.cos(2 * w * (t - lf)), up) - np.outer(pull * flex, pet.f) - np.outer(.7 * g['sway'] * over(lf), pet.s))
    paws = {}
    for k in spec['legs']:
        x, z, a, on = step(g, k, t); paws[k] = place(pet, g, k, x, z, a) + [z, on]
    out = {}
    def body():
        for b in spec['pelvis']: out[b] = (hips.rot, hips(pet.p[b]))
        for b, k in spec['mid']: out[b] = (mix(hips.rot, chest.rot, k), (1 - k) * hips(pet.p[b]) + k * chest(pet.p[b]))
        for b in spec['chest']: out[b] = (chest.rot, chest(pet.p[b]))
    body()
    blocks = ((hips, ('LH', 'RH')), (chest, ('LF', 'RF')))
    plant(pet, g, paws, blocks, out)
    body()
    # the head keeps its aim and nods a little after each beat of the shoulders
    beat = chest.shift[:, 2] - chest.shift[:, 2].mean(); beat = np.interp((t - .07) % 1, t, beat / max(1e-6, np.abs(beat).max()))
    calm = tilt(pet, .30 * (pitch + arch[1] * flex) - g['nod'] * beat, -.22 * g['roll'][1] * over(lf + .05), -.12 * g['yaw'][1] * lead(lf + .05))
    skull(pet, out, mix(chest.rot, calm, .5), calm)
    tail(pet, g, hips, out, t, lh)
    return out


def two(pet, g, t):
    """Two short legs under a round body: it rocks from foot to foot, the arms answer the legs, the head comes last."""
    n = len(t); w = 2 * np.pi; up = np.array([0, 0, 1.]); spec = pet.spec
    side, lead = np.cos(w * (t - .02)), np.sin(w * t)               # +1 over the left foot; +1 as the right leg reaches out
    bob = closed(g['bob'], t) - g['drop']; dip = np.cos(2 * w * (t - .06))
    lean, wave = g['lean']
    root = pet.p['Hips']
    hips = Block(tilt(pet, -.5 * lean, -g['roll'][0] * side, g['yaw'][0] * lead), root,
                 np.outer(bob, up) - np.outer(g['sway'] * side, pet.s))
    late = np.cos(w * (t - .06))
    chest_rot = tilt(pet, -lean - wave * dip, -g['roll'][1] * late, g['yaw'][1] * np.sin(w * (t - .03)))
    paws = {}
    for k in spec['legs']:
        x, z, a, on = step(g, k, t); paws[k] = place(pet, g, k, x, z, a) + [z, on]
        paws[k][0] -= np.outer(.35 * g['sway'] * side * ~on, pet.s)
    out = {}
    def body():
        out['Hips'] = (hips.rot, hips(root)); prev, chain = 'Hips', [b for b, _ in spec['mid']] + spec['chest']
        for b, k in zip(chain, [k for _, k in spec['mid']] + [1]):
            out[b] = (mix(hips.rot, chest_rot, k), out[prev][1] + out[prev][0].apply(np.tile(pet.p[b] - pet.p[prev], (n, 1)))); prev = b
    body()
    plant(pet, g, paws, ((hips, ('LH', 'RH')),), out)
    body()
    calm = tilt(pet, -.35 * lean + g['nod'] * np.cos(2 * w * (t - .16)), .35 * g['roll'][1] * np.cos(w * (t - .12)) * -1, -.2 * g['yaw'][1] * lead)
    skull(pet, out, mix(chest_rot, calm, .5), calm)
    mid, amp, away, flap, elbow = g['arm']
    for key, sign in (('L', 1), ('R', -1)):                         # the left arm goes forward with the right leg
        clav, upper, lower, hand = spec['arms'][key]
        fwd, lag, last = (sign * np.sin(w * (t - q)) for q in (0, .05, .09))
        prev = spec['chest'][-1]
        turns = (chest_rot * tilt(pet, .12 * amp * fwd, sign * .3 * flap * dip, 0),
                 chest_rot * tilt(pet, mid + amp * fwd, sign * (away + flap * np.cos(2 * w * (t - .10))), 0))
        turns += (turns[1] * tilt(pet, elbow * (1 + .35 * lag), 0, 0),); turns += (turns[2] * tilt(pet, 8 * (last - lag), 0, 0),)
        for b, rot in zip((clav, upper, lower, hand), turns):
            out[b] = (rot, out[prev][1] + out[prev][0].apply(np.tile(pet.p[b] - pet.p[prev], (n, 1)))); prev = b
    tail(pet, g, hips, out, t, 0)
    return out


def bake(fb, take, pet, world, over=OVER):
    """Write world poses as local curves, `over` keys for every frame of 1/30 s."""
    n = len(next(iter(world.values()))[1]); ticks = np.round(np.arange(n) * SECOND / FPS / over).astype(np.int64); channels = fb.channels(take)
    for b in pet.bones:
        up = pet.parents[b]; turn, pos = world[b]
        if up in world:
            inv = (world[up][0] * pet.r[up]).inv(); local = inv * (turn * pet.r[b]); move = inv.apply(pos - world[up][1])
        else: local, move = turn * pet.r[b], pos
        euler = np.degrees(np.unwrap(local.as_euler('xyz'), axis=0))
        for kind, data in ((0, move), (1, euler), (2, np.ones((n, 3)))):
            for axis in range(3):
                c = channels.get((b, kind, axis))
                if c is not None: write(c, ticks, data[:, axis])
                elif kind < 2 and np.ptp(data[:, axis]) > 1e-4: raise SystemExit(f'{take}: no channel for {b} {kind} {axis}')
    for (b, kind, axis), c in channels.items():                     # the armature node itself and anything else that stands still
        if b not in world: write(c, ticks, np.full(n, float(child(c, b'KeyValueFloat').props[0][0])))
    end = int(ticks[-1])
    for q in child(fb.stacks[take], b'Properties70').elems:
        if q.props[0] in (b'LocalStop', b'ReferenceStop'): q.props[-1] = end
    entry = next((e for e in fb.takes if e.props == [take.encode()]), None)
    if entry is not None:
        for name in (b'LocalTime', b'ReferenceTime'): child(entry, name).props[:] = [0, end]


def species(path):
    name = Path(path).stem.lower()
    return next(s for s in RIGS if s in name)


def make(fb, pet, g):
    g['time'] = g['frames'] / FPS; n = g['frames'] * OVER + 1; t = np.arange(n) / (n - 1)
    return pet.complete((two if pet.two else four)(pet, g, t), n)


def build(fb, kind, clips=None):
    if 'Armature|trot' not in fb.stacks:
        fb.duplicate('Armature|run', 'Armature|trot')
        counts = Counter(o.id for o in fb.objects); defs = child(fb.root, b'Definitions')
        for e in defs.elems:
            if e.id == b'ObjectType' and e.props[0] in counts: child(e, b'Count').props[0] = counts[e.props[0]]
        child(defs, b'Count').props[0] = sum(child(e, b'Count').props[0] for e in defs.elems if e.id == b'ObjectType')
    pet = Pet(fb, RIGS[kind])
    for clip in clips or ('walk', 'trot', 'run'):
        g = dict(GAITS[kind][clip]); world = make(fb, pet, g)
        bake(fb, 'Armature|' + clip, pet, world)
        print(f"{kind:8s} {clip:4s} {g['frames']:2d} frames {g['speed']:.2f}/s stride {g['speed'] * g['time']:.2f} stance +-{g['speed'] * g['time'] * g['duty'] / 2:.3f} "
              f"sunk {g['sunk']:.3f} leg use " + ' '.join(f'{k} {v:.2f}' for k, v in g['far'].items()) +
              f"  paw off the ground {max(max(abs(a) for a in v) for v in g['gap'].values()) * 100:.1f}  slip {max(g['slip'].values()) * 100:.1f} (hundredths)", flush=True)


def main(build=build):
    fb = AnimationFile(sys.argv[2]); build(fb, species(sys.argv[2]), sys.argv[4].split(',') if len(sys.argv) > 4 else None)
    encode_bin.write(sys.argv[3], encode_element(fb.root), fb.version)


if __name__ == '__main__':
    main()
