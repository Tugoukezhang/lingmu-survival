"""python -B tools/blender/lumi_hand.py <Blender 4.2 io_scene_fbx folder> <in.fbx> <out.fbx>

2026-12-24 (Claude, owner: "所有人物……手臂僵硬怪异，并且带着弯曲"): puts Lumi's wrists and fingers where her hands really are.
The automatic rig had left her wrist joint deep inside the sleeve (6 cm short of the hand), the finger joints in the middle of the
palm, and had tied the outer frill of the cuff to the middle finger. Every bent wrist therefore broke inside the cloth and a bent
finger tore the cuff. Only positions and weights change: names, joint axes, mesh, UVs and the rotations of all takes stay.

Units and axes as in hero_gait.py: 1 = her height, +x her left, -y ahead, +z up.
"""
from array import array
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from hero_gait import Rig, smooth
from anim_v4_fbx import AnimationFile, child, encode_element, label
from io_scene_fbx import encode_bin

# her left side; the right one mirrors x. The four fingers are the ones LingmuHandBake.cs builds (14 thousandths apart).
SEAT = {
    'Hand': (.3440, -.0065, .5675),
    'ThumbProximal': (.3575, -.0350, .5590), 'ThumbIntermediate': (.3710, -.0405, .5545), 'ThumbDistal': (.3825, -.0445, .5505), 'ThumbDistalEnd': (.3925, -.0475, .5470),
    'IndexProximal': (.3995, -.0265, .5655), 'IndexIntermediate': (.4095, -.0272, .5655), 'IndexDistal': (.4175, -.0278, .5650), 'IndexDistalEnd': (.4248, -.0284, .5645),
    'MiddleProximal': (.3995, -.0125, .5665), 'MiddleIntermediate': (.4115, -.0127, .5665), 'MiddleDistal': (.4215, -.0129, .5660), 'MiddleDistalEnd': (.4298, -.0131, .5655),
    'RingProximal': (.3995, .0015, .5665), 'RingIntermediate': (.4105, .0017, .5665), 'RingDistal': (.4195, .0019, .5660), 'RingDistalEnd': (.4268, .0021, .5655),
    'PinkyProximal': (.3995, .0155, .5650), 'PinkyIntermediate': (.4085, .0160, .5645), 'PinkyDistal': (.4148, .0165, .5640), 'PinkyDistalEnd': (.4208, .0170, .5630),
}


def step(a, b, x): return smooth((x - a) / (b - a))


def shares(p):
    """How much of a point of the left sleeve or hand each bone carries."""
    x, y, z = p.T; r = np.hypot(y + .008, z - .567)
    frill = step(.031, .044, r) * (1 - step(.344, .350, x))                              # cloth standing off the wrist
    hand = step(.318, .345, x) * (1 - frill) + .30 * step(.300, .345, x) * frill
    finger = step(.384, .402, x) * (y > -.0372)
    bend, tip = step(.405, .417, x), step(.4145, .4235, x)
    return {'LowerArm': 1 - hand, 'Hand': hand * (1 - finger), 'MiddleProximal': hand * finger * (1 - bend), 'MiddleIntermediate': hand * finger * bend * (1 - tip), 'MiddleDistal': hand * finger * bend * tip}


def seat(fb):
    rig = Rig(fb); pose = next(o for o in fb.objects if o.id == b'Pose'); nodes, world = {}, {}
    for node in pose.elems:
        if node.id == b'PoseNode':
            owner = fb.ids.get(child(node, b'Node').props[0])
            if owner is not None and owner.id == b'Model': nodes[label(owner)] = node; world[label(owner)] = np.array(child(node, b'Matrix').props[0]).reshape(4, 4).T
    base = world['Armature']; old = {b: m.copy() for b, m in world.items()}; moved = {}
    for side, sign in (('Left_', 1), ('Right_', -1)):
        for name, (x, y, z) in SEAT.items():
            b = side + name
            if b in world: moved[b] = base @ np.array([x * sign, y, z, 1.]); world[b][:3, 3] = moved[b][:3]
    flat = lambda m: array('d', m.T.ravel())
    for b in moved: child(nodes[b], b'Matrix').props[0] = flat(world[b])
    # the local place of a joint, in the node and in every take
    for b in world:
        parent = rig.parents.get(b)
        if b not in moved and parent not in moved: continue
        t = (np.linalg.inv(world[parent]) @ world[b])[:3, 3]
        for p in child(fb.models[b], b'Properties70').elems:
            if p.props[0] == b'Lcl Translation': p.props[-3:] = list(map(float, t))
        for take in fb.stacks:
            channels = fb.channels(take)
            for axis in range(3):
                c = channels.get((b, 0, axis))
                if c is None: continue
                values = child(c, b'KeyValueFloat').props; values[0] = array('f', [t[axis]] * len(values[0])); child(c, b'Default').props[0] = float(t[axis])
    # the skin: rest matrices of the moved joints, then new shares beyond the middle of the forearm
    mesh = max((o for o in fb.objects if o.id == b'Geometry' and o.props[2] == b'Mesh'), key=lambda o: len(child(o, b'Vertices').props[0]))
    xyz = np.array(child(mesh, b'Vertices').props[0]).reshape(-1, 3); clusters = {label(c): c for c in fb.objects if c.id == b'Deformer' and c.props[2] == b'Cluster'}; full, points = {}, None
    for b, c in clusters.items():
        link, bind = (np.array(child(c, k).props[0]).reshape(4, 4).T for k in (b'TransformLink', b'Transform')); w = np.zeros(len(xyz)); index = next((e for e in c.elems if e.id == b'Indexes'), None)
        if index is not None:
            w[np.array(index.props[0])] = np.array(child(c, b'Weights').props[0])
            if points is None: m = np.linalg.inv(base) @ link @ bind; points = xyz @ m[:3, :3].T + m[:3, 3]
        full[b] = w
        if b in moved: child(c, b'TransformLink').props[0] = flat(world[b]); child(c, b'Transform').props[0] = flat(np.linalg.inv(world[b]) @ link @ bind)
    for side, sign in (('Left_', 1), ('Right_', -1)):
        k = points[:, 0] * sign > .262
        for w in full.values(): w[k] = 0
        for name, w in shares(points[k] * (sign, 1, 1)).items(): full[side + name][k] = w
    total = sum(full.values()); assert np.abs(total - 1).max() < 1e-3, (total.min(), total.max())
    for b, c in clusters.items():
        k = np.flatnonzero(full[b] > 1e-4); c.elems[:] = [e for e in c.elems if e.id not in (b'Indexes', b'Weights')]
        if len(k):
            template = next(e for e in child(mesh, b'Vertices').elems) if child(mesh, b'Vertices').elems else None
            at = next(i for i, e in enumerate(c.elems) if e.id == b'Transform'); kind = type(c.elems[at])
            c.elems[at:at] = [kind(b'Indexes', [array('l' if array('l').itemsize == 4 else 'i', k.tolist())], bytearray(b'i'), []), kind(b'Weights', [array('d', full[b][k].tolist())], bytearray(b'd'), [])]
    return moved, points, full


if __name__ == '__main__':
    source, out = Path(sys.argv[2]), Path(sys.argv[3]); fb = AnimationFile(source); moved, points, full = seat(fb)
    encode_bin.write(str(out), encode_element(fb.root), fb.version)
    after = Rig(AnimationFile(out)); print('joints moved', len(moved), 'left wrist', after.p['Left_Hand'].round(4), 'right index', after.p['Right_IndexProximal'].round(4), 'wrote', out)
