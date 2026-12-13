"""Bake the current pet rigs in place in the FBX graph. Run with CPython, NumPy, SciPy and FBX_IO pointing
at Blender's scripts/addons_core/io_scene_fbx. Output is staged for review, never installed by this script.
"""
# // 12-13 (QW, owner feedback): Use Blender's binary reader without starting a graphics session or rebuilding any skin.
import os
import sys
import types
from pathlib import Path
from hashlib import sha256

import numpy as np
from scipy.spatial.transform import Rotation
from scipy.interpolate import PchipInterpolator

if "io_scene_fbx" not in sys.modules:
    package = sys.modules["io_scene_fbx"] = types.ModuleType("io_scene_fbx")
    package.__path__ = [os.environ["FBX_IO"]]
import anim_v4_fbx as fbx
from anim_v4_fbx import AnimationFile, child, label, encode_bin, encode_element

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / 'unity/Assets/Art/Characters'
CHECK = ROOT / 'art/raw/qwa_check'
TAU = np.pi * 2

# // 12-13 (QW, owner feedback): Map actual weighted clusters, including the fox's misnamed front paw and cat's backward spine. 建议
def limb(prefix, count):
    return [f"tripo::{prefix}_Limb_{i}" for i in range(count)]


def anatomy(code):
    if code == 'P00':
        return ('tripo::Spine_0', 'tripo::Head_1', ['bone_19', 'bone_20', 'tripo::Head_2'],
                ['bone_1'], [limb('0_Right', 4), ['tripo::Spine_2', 'bone_24', 'bone_25', 'bone_26'],
                             limb('0_Left', 4), ['bone_6'] + limb('1_Right', 3)])
    if code == 'P02':
        return ('tripo::Spine_1', 'tripo::Head_1', ['bone_18', 'bone_21', 'bone_19', 'bone_20'],
                ['bone_29', 'bone_30', 'tripo::Tail_0', 'bone_35'],
                [limb('0_Left', 4), limb('0_Right', 4), limb('1_Left', 3), limb('1_Right', 4)])
    if code == 'P06':
        return ('tripo::Spine_1', 'bone_7', ['bone_12', 'bone_17'], ['bone_34'],
                [limb('1_Right', 4), limb('1_Left', 4), ['bone_35'] + limb('0_Right', 2), limb('0_Left', 4)])
    if code in ('P04', 'P05'):
        return ('Chest', 'Head', [], [], [[side + '_' + joint for joint in ('UpperLeg', 'LowerLeg', 'Foot', 'Toes')]
                                         for side in ('Right', 'Left')])
    legs = [['Thigh.' + s, 'Shin.' + s, 'Foot.' + s] for s in 'LR']
    if code == 'P03':
        legs = [['UpperArm.' + s, 'LowerArm.' + s, 'Hand.' + s] for s in 'LR'] + legs
    return ('Spine', 'Head', ['Ear1.L', 'Ear1.R', 'Ear2.L', 'Ear2.R', 'Cap1', 'Cap2', 'Acorn1', 'Ribbon1', 'Star1'],
            ['Tail1', 'Tail2', 'Tail3'], legs)


# // 12-13 (QW, owner feedback): Work in the mesh bind frame. Never substitute a bone tip for the paw's weighted sole. 建议
def rot(deg):
    return Rotation.from_euler('xyz', deg, degrees=True).as_matrix()


def euler(matrices):
    angles = Rotation.from_matrix(matrices).as_euler('xyz')
    return np.degrees(np.unwrap(angles, axis=0))


def channels(a, name, samples):
    out = {}
    for (bone, kind, axis), curve in a.channels(name).items():
        times = np.asarray(child(curve, b'KeyTime').props[0]) / fbx.SECOND * fbx.FPS
        values = child(curve, b'KeyValueFloat').props[0]
        out.setdefault(bone, np.zeros((len(samples), 3, 3)))[:, kind, axis] = np.interp(samples, times, values)
    return out


class Rig:
    # // 12-13 (QW, owner feedback): Use bind offsets from the source skin, including different world units on A and P models. 建议
    def __init__(self, path):
        self.path, self.code = path, path.name[:3]
        self.old = self.code[0] == 'A'
        self.reverse = self.code in ('P04', 'P05')
        self.sign = -1 if self.reverse else 1
        self.file = a = AnimationFile(path)
        mode = next(p.props[-1] for p in child(child(a.root, b'GlobalSettings'), b'Properties70').elems if p.props[0] == b'TimeMode')
        self.fps = fbx.FPS = {11: 24, 6: 30}[mode]
        self.parent = a.parent_names()
        self.root = next(n for n, p in self.parent.items() if p == 'Armature')
        self.spine, self.head, ears, tail, self.legs = anatomy(self.code)
        self.ears, self.tail = ([n for n in group if n in self.parent] for group in (ears, tail))
        self.takes = {k.split('|')[-1]: k for k in a.stacks}
        # // 12-13 (QW, owner feedback): Constant object tracks can extend beyond the active take. Use its declared time span.
        self.frames = {k: round(child(next(x for x in a.takes if x.props == [take.encode()]), b'LocalTime').props[1]
                                * self.fps / fbx.SECOND) for k, take in self.takes.items()}
        self.rest = {}
        for n, model in a.models.items():
            local = {p.props[0]: p.props[4:] for p in child(model, b'Properties70').elems}
            self.rest[n] = np.array([local.get(key, [int(i == 2)] * 3) for i, key in enumerate(fbx.KINDS)], float)
        self.bind = self.world({n: v[None] for n, v in self.rest.items()})
        self.bind = {n: m[0] for n, m in self.bind.items()}
        geo, = [o for o in a.objects if o.id == b'Geometry' and o.props[-1] == b'Mesh']
        self.xyz = np.array(child(geo, b'Vertices').props[0]).reshape(-1, 3)
        self.h = np.ptp(self.xyz[:, 2])
        self.weights = {}
        self.skin = {}
        total = np.zeros(len(self.xyz))
        for o in a.objects:
            if o.id != b'Deformer' or o.props[-1] != b'Cluster':
                continue
            n = label(o)
            inv = np.array(child(o, b'Transform').props[0]).reshape(4, 4).T
            self.bind[n] = np.linalg.inv(inv)
            if not any(c.id == b'Indexes' for c in o.elems):
                continue
            idx = np.array(child(o, b'Indexes').props[0])
            w = self.weights[n] = np.zeros(len(self.xyz))
            w[idx] = child(o, b'Weights').props[0]
            total += w
            self.skin[n] = (idx, (np.c_[self.xyz[idx], np.ones(len(idx))] @ inv.T))
        # // 12-13 (QW, owner feedback): A model's default local transform can already be the first animated pose. 建议
        for n, parent in self.parent.items():
            local = np.linalg.solve(self.bind[parent], self.bind[n])
            self.rest[n] = np.array([local[:3, 3], euler(local[None, :3, :3])[0], np.ones(3)])
        assert min(total) > 0
        for n, (idx, pts) in self.skin.items():
            self.weights[n] /= total
            pts *= self.weights[n][idx, None]
        self.paws = []
        for bones in self.legs:
            weight = sum((self.weights.get(n, 0) for n in bones), np.zeros(len(self.xyz)))
            idx = np.flatnonzero(weight > .55)
            if len(idx) == 0:
                continue
            height = self.xyz[idx, 2]
            contact = idx[height < height.min() + self.h * .012]
            self.paws.append((bones, idx, contact))
        assert self.old or len(self.paws) == len(self.legs)
        self.neutral = {n: v[0] for n, v in channels(a, self.takes['idle'], [0]).items()}
        if not self.old:
            for bones in self.legs:
                for n in bones:
                    self.neutral[n] = self.rest[n]
            for n in (self.root, self.spine, self.head, *self.ears, *self.tail):
                self.neutral[n] = self.rest[n]

    # // 12-13 (QW, owner feedback): Evaluate the same local TRS hierarchy for both the original file and the round trip. 建议
    def world(self, pose):
        count = len(next(iter(pose.values())))
        out = {'Armature': np.broadcast_to(np.eye(4), (count, 4, 4))}
        for n, parent in self.parent.items():
            v = pose[n]
            local = np.zeros((count, 4, 4))
            local[:, :3, :3] = rot(v[:, 1]) * v[:, None, 2]
            local[:, :3, 3] = v[:, 0]
            local[:, 3, 3] = 1
            out[n] = out[parent] @ local
        return out

    def points(self, pose):
        world = self.world(pose)
        xyz = np.zeros((len(world[self.root]), len(self.xyz), 3))
        for n, (idx, pts) in self.skin.items():
            xyz[:, idx] += pts @ world[n][:, :3].transpose(0, 2, 1)
        return xyz

    def add(self, pose, name, pitch=0, roll=0, yaw=0):
        base = self.bind[self.parent[name]][:3, :3]
        angles = np.stack(np.broadcast_arrays(self.sign * np.asarray(pitch), self.sign * np.asarray(roll), yaw), -1)
        pose[name][:, 1] = euler(base.T @ rot(angles) @ base @ rot(pose[name][:, 1]))

    def shift(self, pose, name, delta, world):
        local = np.linalg.solve(world[self.parent[name]][:, :3, :3], delta[..., None])
        pose[name][:, 0] += local[..., 0]

    # // 12-13 (QW, owner feedback): Correct the weighted sole in parent space. Spread the error along the leg, including the knee. 建议
    def plant(self, pose, targets):
        world = self.world(pose)
        for step in range(3):
            points = self.points(pose)
            for (bones, idx, contact), target in zip(self.paws, targets):
                xyz = points[:, contact].mean(axis=1)
                xyz[:, 2] = points[:, idx, 2].min(axis=1)
                error = target - xyz
                parts = np.array([.28, .46, .20, .06][:len(bones)])
                influence = np.zeros(len(self.xyz))
                for n, gain in zip(bones, np.cumsum(parts)):
                    influence += self.weights.get(n, 0) * gain
                gains = influence[contact].mean()
                for n, fraction in zip(bones, parts):
                    self.shift(pose, n, error * fraction / gains, world)

    # // 12-13 (QW, owner feedback): Hold constant world velocity through stance. Return on a rounded path, with a different lead for each limb. 建议
    def gait(self, name, t, frames, i):
        run = name == 'run'
        pair = len(self.legs) == 2
        if pair:
            offset = .5 * i
        else:
            offset = [0, .50, .57, .07][i]
        duty = (.19 if not pair else .21) if run else .51
        if self.code == 'P04':
            duty = .18 if run else .44
        # // 12-13 (QW, owner feedback): Align the centres of walk and run support to avoid opposing paws in the blend tree. 建议
        if run:
            offset += ((.44 if self.code == 'P04' else .51) - duty) * .5
        phase = (t - offset) % 1
        stride = self.rate(name) * frames / self.fps
        swing = np.clip((phase - duty) / (1 - duty), 0, 1)
        # // 12-13 (QW, owner feedback): Match the toe's velocity through ground contact before reversing the airborne paw. 建议
        ease = swing**2 * (3 - 2*swing)
        extra = .070 * (1-duty) * np.tanh(np.minimum(swing, 1-swing)/.070)
        advance = np.where(phase <= duty, stride * (duty * .5 - phase),
                           stride * (duty + 2 * extra) * (ease - .5))
        up = np.sin(np.pi * swing) ** .8
        clearance = (.125 if run else .062) * (.77 if self.code in ('P03', 'P04') else 1)
        return advance, up * clearance, phase <= duty + 1e-6

    def rate(self, name):
        if name not in ('walk', 'run'):
            return 0
        if self.old:
            return .52 if name == 'walk' else 1.18
        return {'P00': (.912, 5.63), 'P02': (1.013, 5.325), 'P03': (.895, 4.841),
                'P04': (.977, 5.814), 'P05': (1.392, 3.664), 'P06': (1.077, 4.776)}[self.code][name == 'run']

    # // 12-13 (QW, owner feedback): Retain authored acting on folded and character-specific takes. Rebuild stance and locomotion from bind. 建议
    def animate(self, name):
        old = self.frames[name]
        fps = self.fps
        run, walk = name == 'run', name == 'walk'
        gait = walk or run
        idle = name == 'idle'
        joy = name in ('happy', 'cheer', 'jump')
        hit = name in ('hit', 'hit_to_body_01')
        fall = name in ('faint', 'defeat_02')
        leap = name in ('attack', 'box_01')
        loop = idle or gait or name in ('eat', 'sleep', 'look_around', 'swim')
        n = old
        if idle:
            n = round(fps * {'0': 3, '2': 2.7, '3': 3.25, '4': 2.8, '5': 3.4, '6': 3.1}[self.code[-1]])
        if gait:
            n = {'A': (18, 12), 'P00': (22, 12), 'P02': (20, 12), 'P03': (18, 10),
                 'P04': (18, 10), 'P05': (16, 14), 'P06': (20, 12)}['A' if self.old else self.code][run]
        if self.old and joy:
            n = 30
        # // 12-13 (QW, owner feedback): Extra keys only on fast running turns keep the interpolated sole above the plane. 建议
        density = 4 if run and not self.old else 1
        t = np.arange(n*density+1) / (n*density)
        phase = t * TAU
        sine = np.sin
        def bell(at, width):
            return np.exp(-((t - at) / width) ** 2)
        def curve(x, y):
            return PchipInterpolator(x, y)(t)
        def lag(values, frames):
            sample = (t - frames/n) % 1 if loop else np.maximum(0, t - frames/n)
            return np.interp(sample, t, values)
        def trail(values, frames):
            return lag(values, frames) * 1.24 - lag(values, frames + 2) * .24

        # // 12-13 (QW, owner feedback): Keep separate timing for the main accent, weight transfer and return to the floor. 建议
        soft = {'0': 1, '2': 1.12, '3': .72, '4': .89, '5': .82, '6': .94}[self.code[-1]]
        wave = sine(phase)
        weight = wave
        press, air, forward, sway, turn = (np.zeros_like(t) for _ in range(5))
        head = sine(phase - .65) * 2
        action = np.zeros_like(t)
        preserve = name in ('sleep', 'eat', 'sit', 'swim', 'clap', 'laugh_01', 'look_around', 'cast_a_spell') or fall
        if preserve:
            sample = t - (.039 if loop else .057) * sine(phase)
            pose = channels(self.file, self.takes[name], sample * old)
        else:
            pose = {k: np.repeat(v[None], len(t), axis=0) for k, v in self.neutral.items()}
        if self.reverse and (leap or joy or hit or gait):
            arms = channels(self.file, self.takes[name], t * old)
            for k in arms:
                if any(s in k for s in ('Shoulder', 'Arm', 'Hand')):
                    pose[k] = arms[k]

        # // 12-13 (QW, owner feedback): The bow, ballistic hop, front-paw brace and second smaller rebound have separate intervals. 建议
        if joy or leap:
            onset, land = (.205, .57) if joy else (.205, .53)
            u = np.clip((t - onset) / (land - onset), 0, 1)
            air = 4 * u * (1-u)
            press = curve([0, .14, onset, land, land+.072, .75, .91, 1], [0, .91, 0, 0, .78, -.16, .055, 0])
            action = air - press
            if leap:
                # // 12-13 (QW, owner feedback): Hold the chin up through launch, then snap at the front of the arc. 建议
                forward = .172 * air - .046 * bell(.14, .065) + .018 * bell(.59, .095)
                head = 10 * bell(.28, .075) - 12 * bell(.45, .055) + 8 * bell(.58, .09) - 6 * press
                turn = 5 * bell(.17, .10) - 4 * bell(.4, .12)
            else:
                head = 11 * air - 6 * press + 4 * bell(.82, .08)
                turn = 5 * sine(phase) * air
            sway = sine(phase) * .014 * air
        elif hit:
            action = curve([0, .13, .29, .49, .70, 1], [0, 1, .58, -.21, .065, 0])
            press = .55 * action + .4 * bell(.39, .1)
            forward = -.047 * action
            # // 12-13 (QW, owner feedback): The spine was cancelling the chin recoil at phone size. Lift it through the first two poses. 建议
            head = 21 * action - 5 * lag(action, 3)
            turn = 6 * action
            sway = -.018 * action
        elif idle:
            weight = .85 * wave - .15 * sine(phase * 2)
            press = -.21 * weight
            head = 3 * lag(weight, 3) + 3 * bell(.68, .073)
            turn = 3.5 * sine(phase - .33) + 5 * bell(.67, .1)
            sway = .009 * sine(phase - .57)
            action = .31 * weight
        elif gait:
            weight = -np.cos(phase * 2 - .9)
            action = weight
            press = -weight * (.61 if run else .28)
            sway = (.011 if run else .019) * sine(phase - .75)
            head = (5 if run else 3) * lag(weight, 1) + (4 if run else 1)
            turn = (2.8 if run else 4) * wave
        elif fall:
            action = sine(phase * 2) * (1-t)**2 - .65 * bell(.69, .11)
            head = 8 * action
            turn = 5 * action
        elif name == 'eat':
            action = bell(.19, .055) + .7 * bell(.38, .042) + .9 * bell(.71, .065)
            head = 5 * lag(action, 2) - 7 * action
            turn = -3 * wave
        elif name in ('sleep', 'sit'):
            action = .27 * wave
            head = 1.8 * lag(wave, 4)
            turn = 1.4 * wave
        elif name == 'cast_a_spell':
            action = bell(.49, .13) - .7 * bell(.22, .08) - .3 * bell(.73, .1)
            head = 6 * lag(action, 2)
            turn = -5 * action
        elif name == 'look_around':
            action = bell(.25, .1) - bell(.68, .13)
            head = 4 * lag(action, 3)
            turn = 6 * action
        else:
            action = sine(phase * (2 if name == 'swim' else 3))
            head = 3 * lag(action, 2)
            turn = 2.8 * wave

        # // 12-13 (QW, owner feedback): Extend from the chest instead of scaling the head, and let the skull counterbalance the turn. 建议
        up = ((.156 if joy else .125) * air - .037 * press) * soft
        if self.old and gait:
            q = np.clip((t - .16) / .56, 0, 1)
            air = 4 * q * (1-q)
            up = (.112 if run else .065) * air
            press = bell(.81, .08) + .45 * bell(.086, .058)
            action = air - press
            forward = self.rate(name) * n / fps * (q*q*(3-2*q) - t)
            sway *= air
        if not preserve:
            pose[self.root][:, 0] += self.h * np.column_stack([sway, self.sign * forward, up])
        pitch = (-5 * press + 3 * air - 2 * action if not preserve else 2 * action) * soft
        if run:
            pitch -= 5
        if leap:
            pitch -= 5 * air
        if hit:
            pitch += 8 * action
        self.add(pose, self.spine, pitch, sway * -130, turn * .54)
        chest = 'UpperChest' if self.reverse else 'Chest' if 'Chest' in pose else 'tripo::Spine_1' if self.code == 'P00' else 'tripo::Spine_2'
        if chest != self.spine:
            self.add(pose, chest, .47 * pitch, 1.1 * action, -.28 * turn)
            pose[chest][:, 0, 1] += self.h * (.011 * action if not preserve else .004 * action)
        self.add(pose, self.head, head * soft, (5 * sine(phase + .4) if idle else 4 * action) * soft, turn)
        # // 12-13 (QW, owner feedback): Delay ears, tufts, ornaments and each successive tail joint. Damped return after the main accent. 建议
        for i, ear in enumerate(self.ears):
            delay = 2 + i % 3
            flick = (bell(.32 if i % 2 else .73, .022) - .4 * bell(.77 if not i % 2 else .36, .028)) if idle else 0
            tilt = 11 * trail(action, delay) + (16 if run else 0) + 8 * flick
            self.add(pose, ear, tilt * soft, (-1)**i * (4 * lag(weight, delay) + 13 * flick), -1.3 * lag(turn, delay))
        for i, bone in enumerate(self.tail):
            delay = min(i+2, 4)
            gain = (.65 ** i if bone != 'bone_35' else .83) * soft
            # // 12-13 (QW, owner feedback): The old bear's tuft shares weight with the low haunch. A full wag levers both feet off the floor. 建议
            if self.code == 'A05':
                gain *= .18
            wag = sine((3 if joy else 2 if self.code == 'P02' and idle else 1) * phase - i*.61)
            if fall or name in ('sleep', 'sit'):
                wag *= .16
            lift = -9 * trail(action, delay) + (12 if run else 0)
            self.add(pose, bone, lift * gain, (8 * wag + 6 * trail(action, delay)) * gain,
                     (9 * wag - lag(turn, delay)) * gain)
        if self.code == 'P00':
            self.add(pose, 'bone_22', -pitch + 9 * trail(action, 3), -6 * lag(weight, 3), 3 * wave)
            self.add(pose, 'bone_29', -6 * trail(action, 4), 5 * lag(weight, 3), 3 * wave)
        if self.reverse:
            for i, side in enumerate(('Left_', 'Right_')):
                self.add(pose, side+'UpperArm', 4 * trail(action, 2+i), 3 * wave * (-1)**i)
                self.add(pose, side+'Hand', 7 * trail(action, 3+i), 5 * lag(weight, 3+i))
        if self.old:
            for i, side in enumerate('LR'):
                self.add(pose, 'UpperArm.'+side, 9 * trail(action, 2+i), 5 * wave * (-1)**i)

        # // 12-13 (QW, owner feedback): Counter-rotate the sole under the bent knee. Release paws during flight, folding and rolling only. 建议
        base = self.points({k: v[0:1] for k, v in pose.items()})[0] if preserve else self.xyz
        targets = []
        masks = []
        loose = fall or name in ('sleep', 'sit', 'swim')
        for i, (bones, idx, contact) in enumerate(self.paws):
            ctrl = base[contact].mean(axis=0)
            target = np.tile(ctrl, (len(t), 1))
            # // 12-13 (QW, owner feedback): Reserve the measured clearance consumed by interpolating the two bent legs. 建议
            target[:, 2] = (.0068 if gait else .002) * self.h
            mask = np.ones(len(t), bool)
            if gait and not self.old:
                travel, lift, mask = self.gait(name, t, n, i)
                target[:, 1] += self.sign * self.h * travel
                target[:, 2] += self.h * lift
                target[:, 0] += (-1)**i * lift * .105 * self.h
                # // 12-13 (QW, owner feedback): Limit counter-rotation at the ankle during the fast reversal of the stride. 建议
                angle = .58 * np.degrees(np.arctan2(travel, .15 if self.reverse else .245))
                bend = (-1 if self.reverse or i >= 2 else 1) * (lift * 160 + 4)
            elif loose:
                masks.append(np.zeros_like(mask))
                continue
            elif self.old:
                angle = (11 if run else 7) * lag(air, i) - 4 * press
                bend = -13 * air
                mask = air < .001
            else:
                reach = 1 if i < 2 or self.reverse else -1
                target[:, 2] += self.h * (up.clip(min=0) * (air > 0) + (.052 + .011*(i%2)) * air)
                target[:, 1] += self.sign * self.h * (forward * air + reach * .068 * air)
                angle = reach * (18 * air - 5 * press) if not preserve else np.zeros_like(t)
                bend = reach * (9 * press + 16 * lag(air, 1+i%2)) if not preserve else np.zeros_like(t)
                mask = air < .001
            if not preserve:
                self.add(pose, bones[0], angle - .44 * bend)
                self.add(pose, bones[1], bend)
                self.add(pose, bones[2], -angle - .56 * bend)
            targets.append(target)
            masks.append(mask)
        # // 12-13 (QW, owner feedback): Keep tucked toes under the sleeping torso. Let the planted foot leave only as the roll starts. 建议
        if loose and name != 'swim':
            tracks = self.points(pose)
            release = np.clip((t - .23) / .14, 0, 1) if fall else np.zeros_like(t)
            blend = release**2 * (3 - 2 * release)
            for i, (_, idx, contact) in enumerate(self.paws):
                xyz = tracks[:, contact].mean(axis=1)
                xyz[:, 2] = tracks[:, idx, 2].min(axis=1)
                anchor = xyz[0].copy()
                if fall:
                    anchor[2] = .002 * self.h
                targets.append(anchor + blend[:, None] * (xyz - anchor))
                masks[i] = release == 0
        # // 12-13 (QW, owner feedback): The A-series toys hop on asymmetric, already posed legs. Keep each sole's own rest clearance. 建议
        if self.old:
            tracks = self.points(pose)
            for i, (_, idx, contact) in enumerate(self.paws):
                pos = tracks[:, contact].mean(axis=1)
                pos[:, 2] = tracks[:, idx, 2].min(axis=1)
                drift = np.zeros_like(pos)
                drift[:, 1] = self.h * forward
                blend = air[:, None]
                targets[i] = (pos[:1] + drift) * (1-blend) + pos * blend
                targets[i][:, 2] = pos[:, 2]
                # // 12-13 (QW, owner feedback): Seat the supporting paw alongside the bear's haunch on both sides of a hop. 建议
                if self.code == 'A05' and i == 1:
                    targets[i][:, 2] -= (pos[:, 2] - tracks[:, :, 2].min(axis=1)) * (1 - air)
            del tracks
        if targets:
            self.plant(pose, targets)
        z = self.points(pose)[:, :, 2].min(axis=1)
        floor = self.h * .002
        delta = floor - z
        if not loose:
            delta = np.maximum(delta, 0)
        if self.old:
            delta = floor + self.h * air * (.14 if joy else .1 if run else .06) - z
        pose[self.root][:, 0, 2] += delta
        for v in pose.values():
            if loop:
                v[-1] = v[0]
            v[:, 1] = np.degrees(np.unwrap(np.radians(v[:, 1]), axis=0))
        return pose, masks, t*n

# // 12-13 (QW, owner feedback): Hash every non-animation object and the graph links, not just vertex or joint counts.
def protected(a):
    digest = sha256()
    def visit(node):
        digest.update(node.id)
        digest.update(bytes(node.props_type))
        for value in node.props:
            digest.update(value.tobytes() if hasattr(value, 'tobytes') else repr(value).encode())
        for c in node.elems:
            visit(c)
    for node in a.objects:
        if not node.id.startswith(b'Animation'):
            visit(node)
    visit(child(a.root, b'Connections'))
    return digest.hexdigest()


# // 12-13 (QW, owner feedback): Audit values come from the file on disk. Report measured velocity lag separately from authored delay. 建议
def measure(r, name, masks=None):
    take = r.takes[name]
    curves = r.file.channels(take)
    counts = [len(child(c, b'KeyTime').props[0]) for c in curves.values()]
    flags = {v for c in curves.values() for v in child(c, b'KeyAttrFlags').props[0]}
    n = r.frames[name]
    density = 4 if masks is not None and name == 'run' and not r.old else 1
    pose = channels(r.file, take, np.arange(n*density+1) / density)
    if not all(np.isfinite(v).all() for v in pose.values()):
        raise ValueError(name)
    xyz = r.points(pose)
    crown = xyz[:, r.weights[r.head] > .62].mean(1)
    centred = crown - crown.mean(0)
    axis = np.linalg.svd(centred, full_matrices=False)[2][0]
    arc = np.linalg.norm(centred - (centred @ axis)[:, None] * axis, axis=1).max()
    def speed(key):
        seq = Rotation.from_euler('xyz', pose[key][::density, 1], degrees=True)
        return np.degrees((seq[1:] * seq[:-1].inv()).magnitude())
    body = speed(r.spine)
    secondary = (r.tail or r.ears or ['Left_Hand'])[0]
    tip = speed(secondary)
    lag = '—'
    if np.std(body) > .005 and np.std(tip) > .005:
        corr = np.correlate(tip-tip.mean(), body-body.mean(), mode='full')
        lag = np.argmax(corr[n-7:n+6]) - 6
    # // 12-13 (QW, owner feedback): Probe halfway through every key interval with shortest-path quaternion interpolation. 建议
    half = {}
    for key, value in pose.items():
        half[key] = (value[1:] + value[:-1]) / 2
        q = Rotation.from_euler('xyz', value[:, 1], degrees=True).as_quat()
        sign = np.sign((q[1:]*q[:-1]).sum(axis=1, keepdims=True))
        half[key][:, 1] = euler(Rotation.from_quat(q[1:]+sign*q[:-1]).as_matrix())
    mid = r.points(half)
    floor = min(xyz[:, :, 2].min(), mid[:, :, 2].min())
    drift, hover, planted = [], [], 0
    for i, (_, idx, contact) in enumerate(r.paws):
        pos = np.empty((2*n*density+1, 2))
        pos[::2] = xyz[:, contact, :2].mean(1)
        pos[1::2] = mid[:, contact, :2].mean(1)
        pos[:, 1] += r.sign * r.rate(name) * r.h * np.arange(len(pos)) / (2*r.fps*density)
        low = xyz[:, idx, 2].min(1)
        active = low <= .012 if masks is None else masks[i]
        if name == 'swim':
            active[:] = False
        if name in ('faint', 'defeat_02'):
            active &= np.arange(n+1) <= n * .23
        if name in ('sleep', 'sit'):
            active = low <= .012
        if r.old:
            active = active & (low < .014)
        for run in np.split(np.where(active)[0], np.where(np.diff(np.where(active)[0]) > 1)[0]+1):
            if len(run) < 2:
                continue
            planted += len(run)
            d = pos[2*run[0]:2*run[-1]+1]
            drift.append(np.linalg.norm(d[:, None]-d[None], axis=2).max())
            hover.append(low[run].max())
    seam = np.max(np.linalg.norm(xyz[-1]-xyz[0], axis=1))
    return [n+1, min(counts), max(counts), sum(counts), '/'.join(map(str, sorted(flags))), secondary, lag,
            round(tip.max(), 2), round(arc*100, 3), planted, round(max(drift)*100, 3) if drift else '—',
            round(min(floor, 0)*100, 3), round(max(hover)*100, 3) if hover else '—', round(seam*100, 3)]


# // 12-13 (QW, owner feedback): Never export or reimport a mesh here. Only write the bone curves into a disposable review copy. 建议
def bake(path):
    import csv
    from copy import deepcopy
    r = Rig(path)
    a = r.file
    before = protected(a)
    masks, original = {}, {}
    for name, take in r.takes.items():
        original[name] = measure(r, name)
        pose, masks[name], ticks = r.animate(name)
        # // 12-13 (QW, owner feedback): Keep all object curves (including the importer armature) byte-for-byte unchanged.
        keep = [(curve, deepcopy(curve.elems)) for (n, _, _), curve in a.channels(take).items() if n not in r.parent]
        samples = [{key: value[i] for key, value in pose.items()} for i in range(len(pose[r.root]))]
        a.put(take, ticks, samples)
        for curve, elems in keep:
            curve.elems[:] = elems
    CHECK.mkdir(exist_ok=True, parents=True)
    target = CHECK / path.name
    encode_bin.write(str(target), encode_element(a.root), a.version)
    check = Rig(target)
    assert protected(check.file) == before and check.takes == r.takes, path
    titles = ['帧数含首尾','单曲线最少键','单曲线最多键','总键数','插值标记','跟随骨','实测相关峰滞后帧',
              '跟随峰值度每帧','头部偏弧厘米','承重掌帧数','最大滑移厘米','最低穿地厘米','承重最高厘米','首尾偏差厘米']
    with (CHECK / (r.code + '.csv')).open('w', newline='', encoding='utf-8-sig') as stream:
        out = csv.writer(stream)
        out.writerow(['骨架','动作','fps']+[p+c for p in ('原','新') for c in titles]+['非动画对象及连接SHA256'])
        for name in check.takes:
            result = measure(check, name, masks[name])
            out.writerow([r.code, name, r.fps, *original[name], *result, before])
            print(r.code, name, result[0], 'plant/slip/sink/hover/seam', result[9:], flush=True)


if __name__ == '__main__':
    for code in sys.argv[1:]:
        if code not in {group + '0' + num for group in 'AP' for num in '023456'}:
            raise ValueError(code)
        path, = ART.glob(code + '*/*.fbx')
        # // 12-13 (QW, owner feedback): Recheck the same source take after installation without layering the motion twice.
        before = CHECK / 'before' / path.name
        bake(before if before.exists() else path)
