"""Pet motions for Tripo quadruped rigs (round-2 models, docs/21).

The Tripo website only has a "walk" preset for four-legged characters, and its text-to-motion only makes human
motions. This script keeps Tripo's mesh, skin and walk, works out the body parts from where the bones are (the bone
names Tripo gives quadrupeds are not reliable), and keyframes the other motions the game needs:

  idle (loop) · run (loop) · attack · hit · faint · happy · sleep (loop) · eat (loop)

Body parts: legs = the four chains that reach the ground (front / back from the head side, left / right from the
spine line); tail = the chain that starts behind the back legs and stays high; head = the highest bone over the front
legs, neck = its parent chain; ears = children of the head that end above it. Rotations are given about world axes in
the rest pose and turned into each bone's local space, so the same motion code works for every pet.

The rig is turned to face Blender +Y before export (Unity +Z forward with the default FBX axes, see memory notes).

usage: blender -b --factory-startup -P pet_motions.py -- <in.fbx> <out.fbx> [preview_dir]
"""
import bpy, sys, math, functools
print = functools.partial(print, flush=True)
from mathutils import Vector, Quaternion, Matrix

argv = sys.argv[sys.argv.index('--') + 1:]
SRC, OUT = argv[0], argv[1]
import os
PREVIEW = os.path.abspath(argv[2]) if len(argv) > 2 else None   # absolute: Blender resolves relative render paths from elsewhere
FPS = 30

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.scene.render.fps = FPS
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH']

# Clean any tiny stray disconnected Tripo mesh chips (< 0.12% of vertices, e.g. P02_pup's floating speck near ear)
# without touching UV coordinates or vertex weights of the character body!
import bmesh
for m in meshes:
    if len(m.data.vertices) < 500:
        continue
    bm = bmesh.new()
    bm.from_mesh(m.data)
    bm.verts.ensure_lookup_table()
    visited = set()
    comps = []
    for v in bm.verts:
        if v.index in visited:
            continue
        comp = []
        stack = [v]
        visited.add(v.index)
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.link_edges:
                nb = e.other_vert(cur)
                if nb.index not in visited:
                    visited.add(nb.index)
                    stack.append(nb)
        comps.append(comp)
    if len(comps) > 1:
        main_comp = max(comps, key=len)
        mzs = [v.co.z for v in main_comp]
        char_h = max(max(mzs) - min(mzs), 1e-4)
        from mathutils.kdtree import KDTree
        kd = KDTree(len(main_comp))
        for idx_v, mv in enumerate(main_comp):
            kd.insert(mv.co, idx_v)
        kd.balance()
        drop = []
        for c in comps:
            if c is main_comp:
                continue
            if len(c) < max(30, int(0.004 * len(bm.verts))):
                min_gap = min(kd.find(v.co)[2] for v in c)
                if min_gap > 0.012 * char_h:
                    drop.extend(c)
        if drop:
            print(f'Removed {len(drop)} stray floating mesh vertices from {m.name}')
            bmesh.ops.delete(bm, geom=drop, context='VERTS')
            bm.to_mesh(m.data)
            m.data.update()
    bm.free()

# ---------- face +Y ----------
# where the head is tells which way the model faces; turn the armature (meshes follow as children) to face +Y
def world_head(b): return arm.matrix_world @ b.head_local
def world_tail(b): return arm.matrix_world @ b.tail_local

bones = list(arm.data.bones)
zs = [world_tail(b).z for b in bones] + [world_head(b).z for b in bones]
H = max(zs) - min(zs)                      # model height
ground = min(zs)
top = max(bones, key=lambda b: max(world_head(b).z, world_tail(b).z))
centre = sum((world_head(b) for b in bones), Vector()) / len(bones)
high = [world_tail(b) for b in bones if world_tail(b).z > ground + 0.7 * H] or [world_head(top)]
hc = sum(high, Vector()) / len(high)
face = Vector((hc.x - centre.x, hc.y - centre.y, 0))
yaw = math.atan2(face.x, face.y)           # angle from +Y
yaw = round(yaw / (math.pi / 2)) * (math.pi / 2)
if abs(yaw) > math.radians(20):
    rot = Matrix.Rotation(yaw, 4, 'Z')     # turning by +yaw brings the face onto +Y
    arm.matrix_world = rot @ arm.matrix_world
    for m in meshes:
        if m.parent is None: m.matrix_world = rot @ m.matrix_world
    bpy.context.view_layer.update()
    bpy.ops.object.select_all(action='DESELECT')
    for o in [arm] + meshes: o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    print(f'turned by {math.degrees(yaw):.0f} deg to face +Y')

bones = list(arm.data.bones)
FWD = Vector((0, 1, 0)); UP = Vector((0, 0, 1)); SIDE = Vector((1, 0, 0))   # +X = the pet's right when facing +Y
spine_x = sum(world_head(b).x for b in bones) / len(bones)

# ---------- body parts ----------
def chain_down(b):
    out = [b]
    while len(out[-1].children) == 1: out.append(out[-1].children[0])
    return out

def tip(chain): return world_tail(chain[-1])

# legs: chains (starting at a bone whose parent does not reach the ground) whose tip is near the floor
leg_tips = [b for b in bones if not b.children and world_tail(b).z < ground + 0.16 * H]
legs = []
for t in leg_tips:
    ch = [t]
    while ch[-1].parent and len(ch[-1].parent.children) == 1 and world_head(ch[-1].parent).z < centre.z + 0.15 * H:
        ch.append(ch[-1].parent)
    ch.reverse()
    if world_head(ch[0]).z - world_tail(ch[-1]).z > 0.12 * H: legs.append(ch)     # a real leg drops a good way
named = [ch for ch in legs if any('Limb' in x.name for x in ch)]
if len(named) >= 4: legs = named                       # Tripo's limb chains, when it marked four (the hedgehog has a fifth prong)
legs.sort(key=lambda ch: world_head(ch[0]).z - world_tail(ch[-1]).z, reverse=True)
legs = legs[:4]
# head and neck: Tripo names its head chain Head_0 (neck, at the shoulders), Head_1 (the head) …; otherwise the bone at
# the front with the most bones under it that sits high
def depth(b): return 0 if b.parent is None else 1 + depth(b.parent)
leg_set = {b.name for ch in legs for b in ch}
def ancestors(b):
    out = []
    while b: out.append(b); b = b.parent
    return out
high_front = [b for b in bones if world_tail(b).z > ground + 0.72 * H and world_head(b).y > centre.y - 0.05 * H and b.name not in leg_set]
if high_front:
    common = set(a.name for a in ancestors(high_front[0]))
    for b in high_front[1:]: common &= set(a.name for a in ancestors(b))
    head = max((arm.data.bones[n] for n in common), key=depth)
    if head in high_front and head.parent and len(high_front) > 1: head = head.parent if not head.children else head
else:
    head = max([b for b in bones if world_head(b).y > centre.y], key=lambda b: len(b.children_recursive) + world_head(b).z, default=top)
def moves_leg(b): return any(c.name in leg_set for c in b.children_recursive) or b.name in leg_set
if moves_leg(head):                                   # the head bone itself carries legs: use the deepest branch above them
    branch = [c for c in head.children if not moves_leg(c) and len(c.children_recursive) >= 2]
    if branch: head = max(branch, key=lambda c: len(c.children_recursive))
neck_b = head.parent if head.parent and not moves_leg(head.parent) and head.parent.parent is not None else None
front_y = world_head(head).y
leg_info = []
mid_y = (min(world_head(ch[0]).y for ch in legs) + max(world_head(ch[0]).y for ch in legs)) / 2 if legs else centre.y
for ch in legs:
    p = world_head(ch[0])
    leg_info.append({'chain': ch, 'front': p.y > mid_y, 'right': p.x > spine_x})
# tail: a chain starting behind the body, mostly higher than the hips, not a leg
leg_bones = {b.name for li in leg_info for b in li['chain']}
back_y = min(world_head(li['chain'][0]).y for li in leg_info) if leg_info else centre.y
head_set = {c.name for c in head.children_recursive} | {head.name}
tails = [b for b in bones if b.name not in leg_bones and b.name not in head_set and 'Spine' not in b.name and world_head(b).y < back_y + 0.05 * H and world_tail(b).y < world_head(b).y - 0.02 * H]
tail_root = max(tails, key=lambda b: (world_head(b) - world_tail(b)).length) if tails else None
tail_chain = chain_down(tail_root) if tail_root else []
neck = [neck_b] if neck_b and neck_b.name not in leg_bones and neck_b.parent is not None else []
spine = [b for b in bones if 'Spine' in b.name and b.name not in leg_bones] or ([arm.data.bones[0]] if bones else [])
ears = [c for c in head.children if world_tail(c).z > world_head(head).z + 0.12 * H and not c.children][:4]
root = next((b for b in bones if b.parent is None), bones[0])
print('legs', [(li['chain'][0].name, 'F' if li['front'] else 'B', 'R' if li['right'] else 'L') for li in leg_info])
print('head', head.name, 'neck', [b.name for b in neck], 'tail', [b.name for b in tail_chain], 'ears', [b.name for b in ears], 'spine', [b.name for b in spine], 'root', root.name)

# ---------- posing helpers ----------
pose = arm.pose
for pb in pose.bones: pb.rotation_mode = 'QUATERNION'
def local_axis(b, axis_world):
    m = (arm.matrix_world @ b.matrix_local).to_3x3().normalized()
    return (m.inverted() @ axis_world).normalized()

def turn(name, axis_world, deg):
    """rotation about a world axis (rest pose), as a quaternion in the bone's local space"""
    b = arm.data.bones[name]
    return Quaternion(local_axis(b, axis_world), math.radians(deg))

class Pose:
    def __init__(self): self.rot = {}; self.loc = Vector()
    def add(self, bone, axis, deg):
        if bone is None or abs(deg) < 1e-4: return self
        q = turn(bone.name, axis, deg)
        self.rot[bone.name] = q @ self.rot.get(bone.name, Quaternion())
        return self

def key(action_poses, name, loop):
    """action_poses: list of (frame, Pose). Creates an action with every animated bone keyed on every given frame."""
    act = bpy.data.actions.new(name)
    arm.animation_data_create()
    arm.animation_data.action = act
    # every bone is keyed in every action (rest rotation where the motion leaves it alone): an unkeyed bone would keep
    # whatever another action left in the pose, and the FBX bake would freeze it (the faint's roll leaked into the rest)
    names = {pb.name for pb in pose.bones}
    for f, p in action_poses:
        for pb in pose.bones:
            if pb.name in names:
                pb.rotation_quaternion = p.rot.get(pb.name, Quaternion())
                pb.keyframe_insert('rotation_quaternion', frame=f, group=pb.name)
        rp = pose.bones[root.name]
        # root moves in its own local space: convert the world offset
        m = (arm.matrix_world @ root.matrix_local).to_3x3().normalized()
        rp.location = m.inverted() @ p.loc
        rp.keyframe_insert('location', frame=f, group=root.name)
    for fc in act.fcurves:
        for kp in fc.keyframe_points: kp.interpolation = 'BEZIER'
        if loop: fc.modifiers.new('CYCLES')
    act.use_fake_user = True
    act.frame_range = (action_poses[0][0], action_poses[-1][0])
    return act

def legs_where(front=None, right=None):
    return [li for li in leg_info if (front is None or li['front'] == front) and (right is None or li['right'] == right)]

def swing_legs(p, deg_front, deg_back, alt=True):
    """legs swing about the side axis; alt: diagonal pairs opposite (trot), else front pair vs back pair (bound)"""
    for li in leg_info:
        d = deg_front if li['front'] else deg_back
        if alt and li['right'] != li['front']: d = -d
        p.add(li['chain'][0], SIDE, d)
        if len(li['chain']) > 2: p.add(li['chain'][1], SIDE, -abs(d) * 0.6)   # knee flex
    return p

def wag_wave(p, t_norm, speed, yaw_deg, pitch_deg=0.0, base_lift=0.0):
    """Phase-delayed traveling S-wave along the tail chain so it flows like soft fur/flame rather than a rigid rod."""
    for i, b in enumerate(tail_chain):
        ph = TAU * t_norm * speed - i * 0.72
        amp = yaw_deg * (0.85 if i == 0 else 0.72 + 0.14 * i)
        p.add(b, UP, amp * S(ph))
        p.add(b, SIDE, (base_lift if i == 0 else base_lift * 0.35) + pitch_deg * S(ph - 0.55))
    return p

def frames(seconds, n):
    return [round(i * seconds * FPS / n) + 1 for i in range(n + 1)]

S = math.sin; C = math.cos; TAU = 2 * math.pi
def pulse(t, center, width):
    d = (t - center + 0.5) % 1.0 - 0.5
    return math.exp(-(d / width) ** 2)

# Capture Tripo's native 'walk' action first, before creating new actions
orig_walk = next((a for a in bpy.data.actions if 'walk' in a.name.lower()), None)
for a in list(bpy.data.actions):
    if a is not orig_walk:
        bpy.data.actions.remove(a)

# ---------- Studio Ghibli Quadruped Motions ----------
acts = []

# 1. idle (4.8s, 36 steps): gentle ribcage breathing, front-paw weight shift, curious asymmetric head tilt,
#    independent left/right ear flicks, and lush phase-delayed traveling S-wave tail!
fs = frames(4.8, 36)
seq = []
for i, f in enumerate(fs):
    t = i / 36.0
    br = S(TAU * t * 2.0)                  # 2 calm breaths per cycle
    shift = S(TAU * t)                     # subtle weight sway
    curious = pulse(t, 0.34, 0.11) - 0.65 * pulse(t, 0.76, 0.10)
    p = Pose()
    p.loc = Vector((0.008 * H * shift, 0, 0.007 * H * br))
    for b in spine[:1]:
        p.add(b, SIDE, 1.8 * br).add(b, UP, 2.0 * shift)
    for b in neck:
        p.add(b, SIDE, 2.2 * br + 3.0 * curious).add(b, UP, 3.5 * curious)
    p.add(head, FWD, 8.5 * curious + 2.5 * S(TAU * t + 0.7))
    p.add(head, SIDE, 3.2 * S(TAU * t * 2 + 1.1) + 4.0 * abs(curious))
    p.add(head, UP, 6.0 * curious)
    for idx, e in enumerate(ears):
        # Asymmetric ear twitches: left ear flicks at t=0.26, right ear double-flicks at t=0.68
        flick = pulse(t, 0.26 if idx % 2 == 0 else 0.68, 0.028) + (0.65 * pulse(t, 0.74, 0.024) if idx % 2 == 1 else 0.0)
        sg = 1 if idx % 2 == 0 else -1
        p.add(e, FWD, sg * (3.5 * S(TAU * t * 2 - 0.6) + 14.0 * flick))
        p.add(e, SIDE, -8.0 * flick + 2.5 * br)
    wag_wave(p, t, 2.0, 13.5, pitch_deg=3.8, base_lift=6.0)
    seq.append((f, p))
acts.append(key(seq, 'idle', True))

# 2. run (0.54s, 16 steps): expressive Ghibli bound/gallop with suspension & spine flexion/extension, streaming ears & whipping tail
fs = frames(0.54, 16)
seq = []
for i, f in enumerate(fs):
    t = i / 16.0
    s = S(TAU * t); c = C(TAU * t)
    air = max(0.0, s)
    p = Pose()
    p.loc = Vector((0, 0, (0.065 * air - 0.018 * max(0.0, -s)) * H))
    swing_legs(p, 34 * s, -34 * C(TAU * (t - 0.08)), alt=False)
    for b in spine[:1]: p.add(b, SIDE, 8.5 * c)
    for b in neck: p.add(b, SIDE, -5.0 * c + 4.0)
    p.add(head, SIDE, -6.5 * c + 4.0)
    for idx, e in enumerate(ears):
        p.add(e, SIDE, 14.0 + 10.0 * S(TAU * (t - 0.18)))
    wag_wave(p, t, 1.0, 9.0, pitch_deg=11.0, base_lift=14.0)
    seq.append((f, p))
acts.append(key(seq, 'run', True))

# 3. attack: anticipation crouch with pinned ears -> springy pounce arc & snap -> cushioned landing recovery
def attack_pose(crouch, lunge, bite, tail_whip=0.0):
    p = Pose()
    p.loc = Vector((0, lunge * 0.36 * H, (-crouch * 0.13 + max(0, lunge) * 0.10) * H))
    swing_legs(p, -22 * crouch + 28 * lunge, 22 * crouch - 32 * lunge, alt=False)
    for b in spine[:1]: p.add(b, SIDE, -10 * crouch + 8 * lunge)
    for b in neck: p.add(b, SIDE, -8 * crouch - 12 * bite)
    p.add(head, SIDE, -10 * crouch - 16 * bite).add(head, FWD, 5 * bite)
    for e in ears: p.add(e, SIDE, 26 * crouch - 8 * lunge)
    for idx, b in enumerate(tail_chain):
        p.add(b, SIDE, (22 * crouch - 12 * lunge) * (0.85 ** idx))
        p.add(b, UP, tail_whip * (1.1 ** idx))
    return p
seq = [
    (1, attack_pose(0, 0, 0)),
    (8, attack_pose(1.0, -0.06, 0, -14)),
    (11, attack_pose(0.85, 0.05, 0, -10)),
    (15, attack_pose(0.25, 0.85, 0.4, 16)),
    (18, attack_pose(0.10, 1.05, 1.0, 22)),
    (22, attack_pose(0.20, 0.70, 0.2, 8)),
    (29, attack_pose(0.35, 0.08, 0, -6)),
    (38, attack_pose(0, 0, 0)),
]
acts.append(key(seq, 'attack', False))

# 4. hit: crisp knockback jolt + shake-off recovery
def hit_pose(k, shake=0.0):
    p = Pose(); p.loc = Vector((0, -0.13 * H * k, 0.025 * H * max(0, k)))
    for b in spine[:1]: p.add(b, SIDE, 11 * k)
    p.add(head, SIDE, 22 * k).add(head, FWD, 9 * k + 12 * shake)
    swing_legs(p, -16 * k, 12 * k, alt=False)
    for e in ears: p.add(e, SIDE, 30 * k).add(e, FWD, 10 * shake)
    for b in tail_chain[:2]: p.add(b, SIDE, -18 * k)
    return p
seq = [(1, hit_pose(0)), (4, hit_pose(1.0)), (8, hit_pose(0.75, 0.6)), (13, hit_pose(0.35, -0.7)), (17, hit_pose(0.1, 0.3)), (22, hit_pose(0))]
acts.append(key(seq, 'hit', False))

# 5. faint: dizzy wobble -> gentle collapse onto side
def faint_pose(k, roll):
    p = Pose(); p.loc = Vector((0.18 * H * roll, 0, -0.13 * H * roll))
    if root: p.add(root, FWD, -82 * roll)
    p.add(head, SIDE, 14 * k - 24 * roll).add(head, UP, 10 * k * (1 - roll))
    swing_legs(p, 20 * roll, -20 * roll, alt=False)
    for b in tail_chain[:2]: p.add(b, UP, 26 * roll)
    for e in ears: p.add(e, SIDE, 34 * k)
    return p
seq = [(1, faint_pose(0, 0)), (8, faint_pose(1, 0)), (14, faint_pose(1, 0.12)), (26, faint_pose(1, 0.96)), (31, faint_pose(1, 1)), (40, faint_pose(1, 1))]
acts.append(key(seq, 'faint', False))

# 6. happy (1.2s, 24 steps): anticipation play-bow crouch -> two joyful hops with head tilt & fast S-wave tail wag!
fs = frames(1.2, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    hop_raw = S(TAU * t * 2.0)
    hop = max(0.0, hop_raw)
    crouch = max(0.0, -hop_raw) * (1.0 if t < 0.85 else 0.4)
    p = Pose()
    p.loc = Vector((0, 0, (0.155 * hop - 0.035 * crouch) * H))
    swing_legs(p, 20 * hop - 12 * crouch, -20 * hop + 10 * crouch, alt=False)
    for b in spine[:1]: p.add(b, SIDE, 6 * hop - 6 * crouch)
    p.add(head, SIDE, 10 + 8 * hop - 5 * crouch).add(head, FWD, 9 * S(TAU * t * 2.0))
    for idx, e in enumerate(ears):
        sg = 1 if idx % 2 == 0 else -1
        p.add(e, SIDE, -14 * hop + 8 * crouch).add(e, FWD, sg * 8 * hop)
    wag_wave(p, t, 4.0, 24.0, pitch_deg=7.0, base_lift=12.0)
    seq.append((f, p))
acts.append(key(seq, 'happy', False))

# 7. sleep (3.6s, 24 steps): cozy curled nap, slow deep ribcage breathing, soft dream ear-twitch
fs = frames(3.6, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    br = S(TAU * t)
    dream = pulse(t, 0.58, 0.035)
    p = Pose(); p.loc = Vector((0, 0, (-0.20 + 0.007 * br) * H))
    for li in leg_info:
        p.add(li['chain'][0], SIDE, 70 if li['front'] else -70)
        if len(li['chain']) > 1: p.add(li['chain'][1], SIDE, -40 if li['front'] else 40)
    for b in spine[:1]: p.add(b, SIDE, 2.4 * br)
    p.add(head, SIDE, -30 + 1.8 * br).add(head, FWD, 5.0)
    for b in neck: p.add(b, SIDE, -18)
    for idx, e in enumerate(ears):
        p.add(e, SIDE, 20 - (10 * dream if idx == 0 else 0))
    for idx, b in enumerate(tail_chain):
        p.add(b, UP, 52 + 3.0 * S(TAU * t - idx * 0.5))
    seq.append((f, p))
acts.append(key(seq, 'sleep', True))

# 8. eat (2.2s, 22 steps): happy rhythmic nibbling with contented S-wave tail swish & ear bob
fs = frames(2.2, 22)
seq = []
for i, f in enumerate(fs):
    t = i / 22.0
    nibble = max(0.0, S(TAU * t * 4.0))
    p = Pose(); p.loc = Vector((0, 0, (-0.025 - 0.008 * nibble) * H))
    swing_legs(p, -7, 5, alt=False)
    for b in neck: p.add(b, SIDE, -28 - 4 * nibble)
    p.add(head, SIDE, -24 - 10 * nibble).add(head, FWD, 3 * S(TAU * t * 2.0))
    for e in ears: p.add(e, SIDE, 6 + 6 * nibble)
    wag_wave(p, t, 2.0, 14.0, pitch_deg=3.0, base_lift=8.0)
    seq.append((f, p))
acts.append(key(seq, 'eat', True))

# 9. Upgrade Tripo's foot-planted 'walk' with lively Ghibli S-wave tail, ear bounce, and curious head counter-bob!
if orig_walk is not None:
    orig_walk.name = 'walk'
    orig_walk.use_fake_user = True
    arm.animation_data.action = orig_walk
    f0, f1 = int(round(orig_walk.frame_range[0])), int(round(orig_walk.frame_range[1]))
    span = max(1, f1 - f0)
    # Sample existing pose across frames, then layer expressive tail/ear/head secondary motion on non-leg bones
    sampled = []
    for f in range(f0, f1 + 1):
        bpy.context.scene.frame_set(f)
        rots = {pb.name: pb.rotation_quaternion.copy() for pb in pose.bones}
        rloc = pose.bones[root.name].location.copy()
        sampled.append((f, rots, rloc))
    sec_bones = set([b.name for b in tail_chain] + [e.name for e in ears] + [head.name]) - leg_bones
    for f, rots, rloc in sampled:
        t = ((f - f0) % span) / float(span)
        extra = Pose()
        extra.add(head, SIDE, 3.5 * S(TAU * t * 2.0)).add(head, FWD, 3.0 * S(TAU * t))
        for idx, e in enumerate(ears):
            sg = 1 if idx % 2 == 0 else -1
            extra.add(e, SIDE, 6.5 * S(TAU * t * 2.0 - 0.4)).add(e, FWD, sg * 4.0 * S(TAU * t))
        wag_wave(extra, t, 1.0, 16.0, pitch_deg=5.5, base_lift=9.0)
        for pb in pose.bones:
            q = rots[pb.name]
            if pb.name in sec_bones and pb.name in extra.rot:
                q = extra.rot[pb.name] @ q
            pb.rotation_quaternion = q
            pb.keyframe_insert('rotation_quaternion', frame=f, group=pb.name)
        pose.bones[root.name].location = rloc
        pose.bones[root.name].keyframe_insert('location', frame=f, group=root.name)
    acts.append(orig_walk)

# ---------- preview: a few frames of each motion as small Workbench renders ----------
if PREVIEW:
    import os
    os.makedirs(PREVIEW, exist_ok=True)
    sc = bpy.context.scene
    # Cycles on the CPU: Workbench / Eevee use the GPU, which crashes Blender on the dev PC (memory notes)
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.samples = 8; sc.cycles.use_denoising = False
    sc.render.resolution_x = 320; sc.render.resolution_y = 320
    world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[1].default_value = 1.2
    sun = bpy.data.lights.new('sun', 'SUN'); sun.energy = 3; so = bpy.data.objects.new('sun', sun); sc.collection.objects.link(so); so.rotation_euler = (0.8, 0.2, 0.6)
    cam_data = bpy.data.cameras.new('cam'); cam = bpy.data.objects.new('cam', cam_data); sc.collection.objects.link(cam); sc.camera = cam
    cam.location = Vector((1.6 * H, 1.2 * H, 0.7 * H)) + Vector((0, 0, ground))
    direction = Vector((0, 0, ground + 0.45 * H)) - cam.location
    cam.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    for a in [x for x in bpy.data.actions if x.use_fake_user]:
        arm.animation_data.action = a
        f0, f1 = int(a.frame_range[0]), int(a.frame_range[1])
        for j, f in enumerate([f0, (f0 + f1) // 2, f1 - 1 if f1 - 1 > f0 else f1]):
            sc.frame_set(f)
            sc.render.filepath = os.path.join(PREVIEW, f'{a.name}_{j}.png')
            bpy.ops.render.render(write_still=True)

# ---------- export: every action as its own take ----------
arm.animation_data.action = None
bpy.ops.object.select_all(action='DESELECT')
for o in [arm] + meshes: o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True,
                         bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True, path_mode='RELATIVE', embed_textures=False,
                         mesh_smooth_type='FACE', armature_nodetype='NULL')
print('ACTIONS', [a.name for a in bpy.data.actions if a.use_fake_user])
print('exported', OUT)
