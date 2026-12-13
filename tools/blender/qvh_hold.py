"""Python qvh_hold.py <Blender 4.2 io_scene_fbx directory>. Stage a rotation-only FBX for qvh_check.py."""
from array import array
from pathlib import Path
import sys
import types

import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.spatial.transform import Rotation as R

# // 12-13 (QV, review round 11): Run Blender's binary codec without starting a second DCC or exporting the rig.
sys.dont_write_bytecode = True
codec = types.ModuleType("io_scene_fbx")
codec.__path__ = [sys.argv[1]]
sys.modules[codec.__name__] = codec
from io_scene_fbx import encode_bin, fbx_utils_threading
from anim_v4_fbx import SOURCE, FPS, SECOND, AnimationFile, aliases, child, encode_element
fbx_utils_threading._MULTITHREADING_ENABLED = False
OUT = SOURCE.parents[5] / "art/raw/qvh_check"
# // 12-13 (QV, review round 11): Open the elbow while keeping long shafts in front and outside the hat. 建议
REST = (0, -6, 43, 21, 41, -23.4, 38, 12, -8, 21)

# // 12-13 (QV, review round 11): FBX frame, upper swing/spread, forearm swing/spread, handle elevation/cant,
# working face roll, free upper/forearm swing. Keep the wind-up visible past the live crossfade. 建议
KEYS = {
    "axe_chop": [
        REST, (12,-5,63,85,57,52,44,-14,12,58),
        (24,-69,60,185,66,131,26,-5,32,85),
        (29,-72,62,191,67,136,24,-7,35,87),
        (32,17,58,94,58,63,49,-6,15,68),
        (34.8,57,45,78,32,-21,-2,15,-29,23),
        (36.4,56,44,76,31,-22,-3,16,-30,21),
        (41,27,47,51,32,-21,19,17,-18,35), (51,*REST[1:])],
    "pick_strike": [
        REST, (15,-9,61,80,57,47,47,-9,4,54),
        (28,-64,60,183,65,131,26,-5,31,83),
        (33,-68,62,189,65,136,24,-7,33,85),
        (35,5,60,101,55,74,51,-6,15,61),
        (38.4,49,41,63,21,-39,-5,42,-24,18),
        (40,48,40,61,19,-40,-6,42,-25,18),
        (46,17,43,46,32,-34,32,27,-21,32), (60,*REST[1:])],
    "hoe_dig": [
        REST, (40,-7,59,74,57,35,47,-10,6,52),
        (50,-64,60,183,65,131,26,-5,26,74),
        (55,-68,62,189,65,136,24,-7,31,77),
        (58,0,56,99,53,61,48,-5,15,53),
        (61.2,38,42,66,26,-29,-4,0,-23,19),
        (63,39,42,65,25,-28,-4,0,-24,18),
        # // 12-13 (QV, review round 11): Let the long butt clear the belt before dropping back to rest. 建议
        (67,22,41,56,38,-20,10,-9,-19,33), (71,*REST[1:])],
    # // 12-13 (QV, review round 11): Lift the spout beside the shoulder and keep it outside the body on the pour. 建议
    "water": [
        (0,-6,43,21,46,-18,40,12,-8,21), (6,-45,75,120,66,39,127,37,4,53),
        (8,-38,74,111,65,35,123,39,8,57),
        # // 12-13 (QV, review round 11): Ease the can away from the outside seam during the pour and recovery. 建议
        (11,22,54,79,59,1,57,25,-6,36),
        (14.4,53,51,80,50,-40,-6,27,-26,12),
        (21,55,52,82,49,-44,-14,25,-26,13),
        (28,51,51,81,51,-41,3,27,-24,15),
        (34,24,46,59,50,-13,16,17,-19,25), (39,-6,43,21,46,-18,40,12,-8,21)],
    "net_throw": [
        REST, (7,3,60,70,57,36,47,-24,15,58),
        (14,-58,63,130,68,135,23,-6,28,81),
        (16.8,-67,64,139,70,144,21,-8,31,85),
        (19,5,62,105,58,68,50,-16,16,57),
        (23,44,50,73,34,-33,-3,-3,-27,18),
        (25,40,47,65,31,-35,-4,-3,-26,16),
        (30,23,44,49,12,-21,19,6,-19,24), (36,*REST[1:])],
}


# // 12-13 (QV, review round 11): Read source transforms on the original key grid including fractional contact keys.
class Motion:
    def __init__(self, fb, take):
        self.channels = fb.channels(take)
        self.parents = fb.parent_names()
        self.ticks = np.unique(np.concatenate([child(c, b"KeyTime").props[0] for c in self.channels.values()]))
        self.t = self.ticks * (FPS / SECOND)
        self.world = {}

    def track(self, bone, kind):
        curves = [self.channels[bone, kind, a] for a in range(3)]
        return np.column_stack([np.interp(self.ticks, child(c, b"KeyTime").props[0],
                                          child(c, b"KeyValueFloat").props[0]) for c in curves])

    def rotation(self, bone):
        if bone not in self.world:
            parent = self.parents.get(bone)
            base = self.rotation(parent) if parent else R.from_euler("x", 90, degrees=True)
            self.world[bone] = base * R.from_euler("xyz", self.track(bone, 1), degrees=True)
        return self.world[bone]

    def write(self, bone, rotation):
        # // 12-13 (QV, review round 11): Preserve every curve ID, interpolation flag and timestamp, including sparse axes.
        e = np.unwrap(rotation.as_euler("xyz"), axis=0)
        for axis in range(3):
            c = self.channels[bone, 1, axis]
            idx = np.searchsorted(self.ticks, child(c, b"KeyTime").props[0])
            vals = np.degrees(e[idx, axis])
            child(c, b"KeyValueFloat").props[0] = array("f", vals)
            child(c, b"Default").props[0] = float(np.float32(vals[0]))


# // 12-13 (QV, review round 11): Solve along the actual wrist and finger axes, independent of the orbit.
def unit(v):
    return v / np.linalg.norm(v, axis=-1, keepdims=True)


def basis(a, b):
    x = unit(a)
    z = unit(np.cross(x, b))
    return R.from_matrix(np.stack((x, np.cross(z, x), z), axis=-1))


def direction(swing, spread):
    s, a = np.radians(swing), np.radians(spread)
    return np.stack((-np.sin(a), -np.sin(s)*np.cos(a), -np.cos(s)*np.cos(a)), axis=-1)


def aim(start, target):
    axis = np.cross(start, target)
    dot = np.sum(start*target, axis=-1, keepdims=True)
    return R.from_quat(np.concatenate((axis, 1+dot), axis=-1))


# // 12-13 (QV, review round 11): Keep gait and breathing in the shared empty-hand clips. Preserve the left arm. 建议
def controls(clip, m):
    if clip in KEYS:
        table = np.array(KEYS[clip], float)
        return PchipInterpolator(table[:, 0], table[:, 1:])(np.minimum(m.t, table[-1, 0])).T
    rest = np.tile(np.array(REST[1:], float)[:, None], len(m.t))
    for j, (bone, tip) in enumerate((("UpperArm","LowerArm"), ("LowerArm","Hand"))):
        d = m.rotation("Right_"+bone).apply(m.track("Right_"+tip, 0))
        swing = np.degrees(np.arctan2(-d[:, 1], -d[:, 2]))
        amp = {"idle": .15, "walk": .88, "run": .53}[clip]
        rest[2*j] += (swing - swing.mean()) * amp
    if clip == "run":
        # // 12-13 (QV, review round 11): Keep the long heel and can clear of the advancing right thigh. 建议
        rest[1] = 41
        rest[2] += 22
        rest[3] = 49
        rest[4] = -22
        rest[5] = 36
    if clip != "idle":
        rest[4] += .9 * np.sin(m.t * (4*np.pi/m.t[-1]))
    return rest


# // 12-13 (QV, review round 11): Carry the existing volume helpers through half the joint change so sleeves stay round. 建议
def pose(m, clip, idle):
    u, a, v, b, elev, out, roll, free_u, free_v = controls(clip, m)
    shaft = direction(elev+90, out)
    work = R.from_rotvec(shaft*np.radians(roll[:, None])).apply(direction(elev, np.zeros_like(out)))
    # // 12-13 (QV, review round 11): Turn the can around the shoulder rather than inverting the bucket. 建议
    if clip == "water":
        yaw = R.from_euler("z", -out[:, None], degrees=True)
        shaft = yaw.apply(direction(elev+90, np.zeros_like(out)))
        work = R.from_rotvec(shaft*np.radians(roll[:, None])).apply(yaw.apply(direction(elev, np.zeros_like(out))))
    # // 12-13 (QV, review round 11): Invert Hold's two grip rotations. The same palm frame must also clear the fishing net. 建议
    angle, diagonal = np.radians([7, 39])
    f = work*np.cos(angle) + shaft*np.sin(angle)
    h = shaft*np.cos(angle) - work*np.sin(angle)
    h = h*np.cos(diagonal) - np.cross(f, h)*np.sin(diagonal)
    # // 12-13 (QV, review round 11): Counterbalance the high arc with a small head tilt away from the grip. 建议
    if clip in KEYS and clip != "water":
        times = np.array(KEYS[clip][:6])[:, 0]
        lean = PchipInterpolator(times, [0, 6, 12, 13, 10, 0])(np.minimum(m.t, times[-1]))
        neck = m.rotation("UpperChest").inv()*R.from_euler("y", lean[:, None], degrees=True)*m.rotation("Neck")
        m.write("Neck", neck)
    palm = basis(idle.track("Right_MiddleProximal", 0)[0],
                 idle.track("Right_IndexProximal", 0)[0] - idle.track("Right_PinkyProximal", 0)[0])
    hand = basis(f, h) * palm.inv()
    for side, suffix in (("Right_", ".R"), ("Left_", ".L")):
        if suffix == ".L" and clip not in KEYS:
            continue
        # // 12-13 (QV, review round 11): Keep a soft counter-swing below the scarf on the free side. 建议
        upper, lower, end = (side+n for n in ("UpperArm","LowerArm","Hand"))
        d1, d2 = (direction(u, a), direction(v, b)) if suffix == ".R" else (
            direction(free_u, np.full_like(u, -31)), direction(free_v, np.full_like(v, -15)))
        old1, old2 = idle.rotation(upper)[0], idle.rotation(lower)[0]
        dir1, dir2 = (unit(q.apply(idle.track(n, 0)[0])) for q, n in ((old1, lower), (old2, end)))
        q1 = aim(dir1, d1)*old1
        q2 = aim(dir2, d2)*old2
        wrist = idle.rotation(lower)[0].inv()*idle.rotation(end)[0]
        if suffix == ".R":
            # // 12-13 (QV, review round 11): Share the grip twist with the forearm, not the elbow position. 建议
            dq = (hand*(q2*wrist).inv()).as_quat()
            spin = 2*np.arctan2(np.sum(dq[:, :3]*d2, axis=1), dq[:, 3])
            spin = np.unwrap(np.angle(np.exp(1j*spin)))
            q2 = R.from_rotvec(d2*(.62*spin[:, None]))*q2
            m.write(end, q2.inv()*hand)
        else:
            m.write(end, R.from_quat(np.tile(wrist.as_quat(), (len(m.t), 1))))
        for driver, helper, rot in ((upper, "shoulder_vol", m.rotation(side+"Shoulder").inv()*q1),
                                     (lower, "elbow_vol", q1.inv()*q2)):
            support = helper + suffix
            base = R.from_euler("xyz", idle.track(driver, 1)[0], degrees=True)
            delta = rot*base.inv()
            m.write(support, R.from_rotvec(delta.as_rotvec()*.5)*R.from_euler("xyz", idle.track(support, 1)[0], degrees=True))
            m.write(driver, rot)


# // 12-13 (QV, review round 11): Stage for inspection. Never re-export the mesh, mutate import settings or copy textures.
if __name__ == "__main__":
    fb = AnimationFile(SOURCE)
    names = aliases()
    idle = Motion(fb, names["idle"])
    for clip in ["walk", "run", *KEYS, "idle"]:
        motion = Motion(fb, names[clip])
        pose(motion, clip, idle)
        print(clip, len(motion.t), motion.t[-1], flush=True)
    OUT.mkdir(parents=True, exist_ok=True)
    encode_bin.write(str(OUT/"candidate.fbx"), encode_element(fb.root), fb.version)
