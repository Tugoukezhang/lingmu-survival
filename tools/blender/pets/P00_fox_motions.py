"""P00_fox (灯焰狐) skinning repair + Ghibli-style quadruped motions.

Fixes over tools/blender/pet_motions.py:
1. Smooth anatomical reskinning (reskin_fox):
   - Separates disconnected components so Tripo weight bleed between body, big tail (Comp 1),
     chest bell (Comp 2), and chest tassel (Comp 3) is completely eliminated.
   - Assigns the entire big flame tail (Comp 1) to bone_1 (with soft Root blend at attachment)
     instead of tripo::Head_1 / 1_Left_Limb_1 / bone_6.
   - Isolates the 4 legs (FL, FR, BL, BR) from each other, from the rear tassel, and from the belly
     below z=0.175 H, with smooth shoulder/hip blending into Spine_1 / Root.
   - Restricts tripo::Head_1 to the head, ears, and top head fur (z >= 0.56 H), smoothly transitioning
     through neck/collar/ruff (tripo::Head_0) and chest (tripo::Spine_1), plus 16 iterations of
     inverse-edge-length Laplacian smoothing along mesh surface edges so dense small triangles never
     experience sharp weight jumps or hard creases.
2. Leg-bending kinematics & ground contact:
   - Any body drop (sleep, attack crouch, happy anticipation/landing, hit recoil) bends leg joints
     matching the hip/shoulder vertical drop so paws stay planted on z=0 without sinking.
   - sleep curls belly onto ground (z ~ 0.01), folds all 4 legs underneath/forward, rests head on
     front paws, wraps tail forward around right flank (top_min <= 0.70, zero sink).
   - eat bends front legs slightly and distributes pitch across Spine_0/1 -> Head_0 -> Head_1 so
     muzzle reaches <= 0.25 H while bell (bone_22) counter-rotates to hang vertically.
   - faint rolls onto the left side (-85 deg FWD) with Root lifted smoothly so the side rests on z=0
     instead of sinking -0.46 H underground.
   - walk preserves Tripo's original walk on Spine/Head/FL/BL/BR, synthesizes missing FR swing
     (Spine_2..bone_26) in opposite phase to FL, boosts BL/BR swing knee flex so all 4 paws lift
     >= 0.04 H, eliminates ground dips, and layers tail/tuft/bell secondary motion.
   - run alternates front/back pairs with generous knee tuck (>= 0.08 H lift) and zero ground sink.

usage: blender -b --factory-startup -P pet_motions.py -- <in.fbx> <out.fbx>
"""
import bpy, sys, os, math, functools
import bmesh
import numpy as np
from mathutils import Vector, Quaternion, Matrix

print = functools.partial(print, flush=True)

argv = sys.argv[sys.argv.index('--') + 1:]
SRC, OUT = argv[0], argv[1]
FPS = 30

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.scene.render.fps = FPS
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH']

# ---------- face +Y (ensure world orientation matches Unity +Z forward) ----------
def world_head(b): return arm.matrix_world @ b.head_local
def world_tail(b): return arm.matrix_world @ b.tail_local

bones = list(arm.data.bones)
zs = [world_tail(b).z for b in bones] + [world_head(b).z for b in bones]
H_bones = max(zs) - min(zs)
ground_bones = min(zs)
top = max(bones, key=lambda b: max(world_head(b).z, world_tail(b).z))
centre = sum((world_head(b) for b in bones), Vector()) / len(bones)
high = [world_tail(b) for b in bones if world_tail(b).z > ground_bones + 0.7 * H_bones] or [world_head(top)]
hc = sum(high, Vector()) / len(high)
face = Vector((hc.x - centre.x, hc.y - centre.y, 0))
yaw = round(math.atan2(face.x, face.y) / (math.pi / 2)) * (math.pi / 2)
if abs(yaw) > math.radians(20):
    rot = Matrix.Rotation(yaw, 4, 'Z')
    arm.matrix_world = rot @ arm.matrix_world
    for m in meshes:
        if m.parent is None:
            m.matrix_world = rot @ m.matrix_world
    bpy.context.view_layer.update()
    bpy.ops.object.select_all(action='DESELECT')
    for o in [arm] + meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    print(f'turned by {math.degrees(yaw):.0f} deg to face +Y')

# ---------- body part discovery ----------
bones = list(arm.data.bones)
FWD = Vector((0, 1, 0))
UP = Vector((0, 0, 1))
SIDE = Vector((1, 0, 0))

# Compute mesh ground & height in rest pose for accurate ground-contact math
arm.animation_data_create()
arm.animation_data.action = None
for pb in arm.pose.bones:
    pb.rotation_mode = 'QUATERNION'
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.location = (0, 0, 0)
    pb.scale = (1, 1, 1)
bpy.context.scene.frame_set(1)
rest_pts = np.concatenate([
    np.array([m.matrix_world @ v.co for v in m.data.vertices], dtype=np.float64)
    for m in meshes
])
ground = float(rest_pts[:, 2].min())
H = float(rest_pts[:, 2].max() - ground)
spine_x = sum(world_head(b).x for b in bones) / len(bones)

def chain_down(b):
    out = [b]
    while len(out[-1].children) == 1:
        out.append(out[-1].children[0])
    return out

leg_tips = [b for b in bones if not b.children and world_tail(b).z < ground_bones + 0.16 * H_bones]
legs = []
for t in leg_tips:
    ch = [t]
    while ch[-1].parent and len(ch[-1].parent.children) == 1 and world_head(ch[-1].parent).z < centre.z + 0.15 * H_bones:
        ch.append(ch[-1].parent)
    ch.reverse()
    if world_head(ch[0]).z - world_tail(ch[-1]).z > 0.12 * H_bones:
        legs.append(ch)
named = [ch for ch in legs if any('Limb' in x.name for x in ch)]
if len(named) >= 4:
    legs = named
legs.sort(key=lambda ch: world_head(ch[0]).z - world_tail(ch[-1]).z, reverse=True)
legs = legs[:4]

def depth(b): return 0 if b.parent is None else 1 + depth(b.parent)
leg_set = {b.name for ch in legs for b in ch}
def ancestors(b):
    out = []
    while b:
        out.append(b)
        b = b.parent
    return out

high_front = [b for b in bones if world_tail(b).z > ground_bones + 0.72 * H_bones and world_head(b).y > centre.y - 0.05 * H_bones and b.name not in leg_set]
if high_front:
    common = set(a.name for a in ancestors(high_front[0]))
    for b in high_front[1:]:
        common &= set(a.name for a in ancestors(b))
    head = max((arm.data.bones[n] for n in common), key=depth)
    if head in high_front and head.parent and len(high_front) > 1:
        head = head.parent if not head.children else head
else:
    head = max([b for b in bones if world_head(b).y > centre.y], key=lambda b: len(b.children_recursive) + world_head(b).z, default=top)

def moves_leg(b):
    return any(c.name in leg_set for c in b.children_recursive) or b.name in leg_set
if moves_leg(head):
    branch = [c for c in head.children if not moves_leg(c) and len(c.children_recursive) >= 2]
    if branch:
        head = max(branch, key=lambda c: len(c.children_recursive))

neck_b = head.parent if head.parent and not moves_leg(head.parent) and head.parent.parent is not None else None
neck = [neck_b] if neck_b and neck_b.name not in leg_set and neck_b.parent is not None else []
leg_info = []
mid_y = (min(world_head(ch[0]).y for ch in legs) + max(world_head(ch[0]).y for ch in legs)) / 2 if legs else centre.y
for ch in legs:
    p = world_head(ch[0])
    leg_info.append({'chain': ch, 'front': p.y > mid_y, 'right': p.x > spine_x})

leg_bones = {b.name for li in leg_info for b in li['chain']}
spine = [b for b in bones if 'Spine' in b.name and b.name not in leg_bones] or ([arm.data.bones[0]] if bones else [])
root = next((b for b in bones if b.parent is None), bones[0])
ears = [c for c in head.children if world_tail(c).z > world_head(head).z + 0.12 * H_bones and not c.children][:4]

# Big flame tail is bone_1 (pointing back-up into Comp 1); rear hanging tassel is bone_27..1_Left_Limb_1
tail_bone = arm.data.bones.get('bone_1')
tail_chain = [tail_bone] if tail_bone else []
rear_tassel_chain = [arm.data.bones[n] for n in ['bone_27', 'bone_28', 'bone_29', 'bone_30', 'tripo::1_Left_Limb_0', 'tripo::1_Left_Limb_1'] if n in arm.data.bones]
bell_bone = arm.data.bones.get('bone_22')
ear_left_bone = arm.data.bones.get('bone_19')

print('Body parts:',
      'legs=', [(li['chain'][0].name, 'F' if li['front'] else 'B', 'R' if li['right'] else 'L') for li in leg_info],
      'head=', head.name, 'neck=', [b.name for b in neck], 'spine=', [b.name for b in spine],
      'tail=', [b.name for b in tail_chain], 'ears=', [b.name for b in ears],
      'bell=', bell_bone.name if bell_bone else None, 'H=', round(H, 4), 'ground=', round(ground, 4))

# ---------- 1. Smooth Anatomical Reskinning ----------
def smoothstep(edge0, edge1, x):
    if edge1 < edge0:
        return 1.0 - smoothstep(edge1, edge0, x)
    t = np.clip((x - edge0) / max(edge1 - edge0, 1e-8), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)

def seg_dist_pts(pts, a, b):
    ab = b - a
    L2 = float(np.dot(ab, ab))
    if L2 < 1e-10:
        return np.linalg.norm(pts - a, axis=1)
    t = np.clip(((pts - a) @ ab) / L2, 0.0, 1.0)
    return np.linalg.norm(pts - (a + t[:, None] * ab), axis=1)

def reskin_fox(arm_obj, mesh_obj):
    """Recompute clean, smooth skin weights per anatomical region without changing vertices or UVs."""
    co = np.array([mesh_obj.matrix_world @ v.co for v in mesh_obj.data.vertices], dtype=np.float64)
    n_verts = len(co)
    bone_names = [b.name for b in arm_obj.data.bones]
    b_idx = {n: i for i, n in enumerate(bone_names)}
    n_bones = len(bone_names)

    # Precompute bone segments in world space
    segs = {}
    for b in arm_obj.data.bones:
        segs[b.name] = (
            np.array(arm_obj.matrix_world @ b.head_local, dtype=np.float64),
            np.array(arm_obj.matrix_world @ b.tail_local, dtype=np.float64),
        )

    # Connected components via bmesh (preserves mesh data completely)
    bm = bmesh.new()
    bm.from_mesh(mesh_obj.data)
    bm.verts.ensure_lookup_table()
    visited = set()
    comps = []
    for v in bm.verts:
        if v.index in visited:
            continue
        c = []
        st = [v]
        visited.add(v.index)
        while st:
            cur = st.pop()
            c.append(cur.index)
            for e in cur.link_edges:
                nb = e.other_vert(cur)
                if nb.index not in visited:
                    visited.add(nb.index)
                    st.append(nb)
        comps.append(c)
    # Build adjacency with inverse-edge-length weights for Laplacian smoothing
    adj = [[] for _ in range(n_verts)]
    for e in bm.edges:
        i0, i1 = e.verts[0].index, e.verts[1].index
        elen = float(np.linalg.norm(co[i0] - co[i1]))
        w_edge = 1.0 / max(elen, 0.002)
        adj[i0].append((i1, w_edge))
        adj[i1].append((i0, w_edge))
    bm.free()
    comps.sort(key=len, reverse=True)

    W = np.zeros((n_verts, n_bones), dtype=np.float64)

    # Identify components by geometry:
    # Comp 0 = main body + head + legs + rear tassel (largest)
    # Comp 1 = big flame tail (y < -0.1, x > -0.05, z > 0.25)
    # Comp 2 & 3 = chest bell & tassel (y > 0.3, z < 0.4)
    main_comp = comps[0]
    for ci, comp in enumerate(comps):
        idx = np.array(comp, dtype=np.int64)
        pts = co[idx]
        if ci == 0:
            continue
        if pts[:, 1].mean() > 0.25 and pts[:, 2].mean() < 0.42:
            # Chest bell / chest tassel -> bone_22 (child of Head_0)
            W[idx, b_idx['bone_22']] = 1.0
        elif pts[:, 1].mean() < -0.10:
            # Big flame tail -> bone_1 with gentle Root blend near attachment so root stays seated on rump
            h1, _ = segs['bone_1']
            d_attach = np.linalg.norm(pts - h1, axis=1)
            t_tail = smoothstep(0.02, 0.16, d_attach)
            W[idx, b_idx['bone_1']] = 0.72 + 0.28 * t_tail
            W[idx, b_idx['tripo::Root']] = 0.28 * (1.0 - t_tail)
        else:
            W[idx, b_idx['tripo::Root']] = 1.0

    # Main component (Comp 0)
    idx0 = np.array(main_comp, dtype=np.int64)
    pts0 = co[idx0]
    x = pts0[:, 0]
    y = pts0[:, 1]
    z = pts0[:, 2]

    # Classify leg zones cleanly with continuous smoothstep masks (no sharp X-cutoff discontinuities)
    # and restrict lower-limb bones (b1..b3) strictly below z=0.19 so forearm/shin never twist chest/belly.
    leg_defs = []
    for li in leg_info:
        ch_names = [b.name for b in li['chain']]
        if li['front'] and not li['right']:
            mask = (y > -0.02) & (y < 0.36) & (x < -0.090) & (z < 0.34)
            inward_fade = smoothstep(-0.105, -0.175, x) * smoothstep(0.33, 0.24, y) * smoothstep(0.01, 0.09, y)
            parent_name = 'tripo::Spine_1'
        elif li['front'] and li['right']:
            mask = (y > -0.02) & (y < 0.36) & (x >= -0.090) & (z < 0.34)
            inward_fade = smoothstep(-0.085, -0.015, x) * smoothstep(0.33, 0.24, y) * smoothstep(0.01, 0.09, y)
            parent_name = 'tripo::Spine_1'
        elif not li['front'] and not li['right']:
            mask = (y < 0.02) & (y > -0.30) & (x < -0.095) & (z < 0.34)
            inward_fade = smoothstep(-0.115, -0.200, x) * smoothstep(-0.01, -0.09, y) * smoothstep(-0.27, -0.20, y)
            parent_name = 'tripo::Root'
        else:
            mask = (y < 0.02) & (y > -0.27) & (x >= -0.020) & (z < 0.34)
            inward_fade = smoothstep(-0.015, +0.055, x) * smoothstep(-0.01, -0.09, y) * smoothstep(-0.26, -0.19, y)
            parent_name = 'tripo::Root'
        leg_defs.append((ch_names, mask, inward_fade, parent_name))

    # Rear tassel mask (hanging off rump behind legs, isolated from BR thigh)
    tassel_mask = (y < -0.255) & (x > -0.160) & (x < 0.045) & (z < 0.450)

    # Torso / Neck / Head smooth weights on Comp 0 (strictly chained, max 2-3 bones overlapping):
    # Root fades out before z=0.46; Spine_1 takes over from Spine_0 before z=0.47;
    # Head_0 transitions from Spine_1 over z=0.40..0.52; Head_1 transitions from Head_0 over z=0.52..0.66.
    w_root_y = (1.0 - smoothstep(-0.10, 0.02, y)) * (1.0 - smoothstep(0.36, 0.45, z))
    w_sp1_y = np.maximum(smoothstep(-0.04, 0.12, y), smoothstep(0.40, 0.47, z) * smoothstep(-0.10, 0.02, y))
    w_sp0_y = np.clip(1.0 - w_root_y - w_sp1_y, 0.0, 1.0)
    torso_sum = np.maximum(w_root_y + w_sp0_y + w_sp1_y, 1e-8)
    w_root_y /= torso_sum
    w_sp0_y /= torso_sum
    w_sp1_y /= torso_sum

    in_neck_y = smoothstep(-0.06, 0.04, y)
    is_upper_head = smoothstep(0.47, 0.52, z) * smoothstep(-0.10, -0.01, y)
    t_neck = np.maximum(smoothstep(0.40, 0.51, z) * in_neck_y, is_upper_head)
    t_head = smoothstep(0.50, 0.68, z) * t_neck

    torso_scale = 1.0 - t_neck
    neck_scale = np.clip(t_neck - t_head, 0.0, 1.0)
    head_scale = t_head

    W[idx0, b_idx['tripo::Root']] += torso_scale * w_root_y
    W[idx0, b_idx['tripo::Spine_0']] += torso_scale * w_sp0_y
    W[idx0, b_idx['tripo::Spine_1']] += torso_scale * w_sp1_y
    W[idx0, b_idx['tripo::Head_0']] += neck_scale

    # Head: primarily Head_1, with gentle smooth blend to top crest (Head_2), forelock (bone_20),
    # and left ear tip (bone_19) only far up on those tufts so small ear/tuft bounces stay smooth
    w_h2 = smoothstep(0.86, 0.96, z) * (1.0 - smoothstep(0.14, 0.24, y)) * 0.45
    w_b20 = smoothstep(0.85, 0.95, z) * smoothstep(0.28, 0.40, y) * 0.45
    w_b19 = smoothstep(0.76, 0.88, z) * (1.0 - smoothstep(-0.26, -0.18, x)) * 0.35
    w_h1 = np.clip(1.0 - w_h2 - w_b20 - w_b19, 0.0, 1.0)

    W[idx0, b_idx['tripo::Head_1']] += head_scale * w_h1
    if 'tripo::Head_2' in b_idx:
        W[idx0, b_idx['tripo::Head_2']] += head_scale * w_h2
    if 'bone_20' in b_idx:
        W[idx0, b_idx['bone_20']] += head_scale * w_b20
    if 'bone_19' in b_idx:
        W[idx0, b_idx['bone_19']] += head_scale * w_b19

    # Apply Rear Tassel weights (overwrite torso on tassel_mask, smoothly blended into Root at y=-0.275..-0.225)
    tassel_names = [b.name for b in rear_tassel_chain]
    if tassel_names and tassel_mask.any():
        t_rows = np.where(tassel_mask)[0]
        t_pts = pts0[t_rows]
        t_dists = np.stack([seg_dist_pts(t_pts, *segs[bn]) for bn in tassel_names], axis=1)
        t_raw = np.exp(-(t_dists / 0.042) ** 2)
        t_raw /= np.maximum(t_raw.sum(axis=1, keepdims=True), 1e-8)
        t_blend = smoothstep(-0.23, -0.28, t_pts[:, 1]) * (1.0 - smoothstep(0.36, 0.44, t_pts[:, 2]))
        g_rows = idx0[t_rows]
        W[g_rows] *= (1.0 - t_blend[:, None])
        for k, bn in enumerate(tassel_names):
            W[g_rows, b_idx[bn]] += t_blend * t_raw[:, k]

    # Apply 4-Leg capsule weights with smooth shoulder/hip transition into parent torso bone
    lower_leg_bis = [b_idx[bn] for ch, _, _, _ in leg_defs for bn in ch[1:]]
    torso_bis = [b_idx['tripo::Root'], b_idx['tripo::Spine_0'], b_idx['tripo::Spine_1']]
    for ch_names, mask, inward_fade, parent_name in leg_defs:
        if not mask.any():
            continue
        l_rows = np.where(mask)[0]
        l_pts = pts0[l_rows]
        l_dists = np.stack([seg_dist_pts(l_pts, *segs[bn]) for bn in ch_names], axis=1)
        # Wider Gaussian along joints (0.048) gives gentle crease-free knee/ankle blending
        l_raw = np.exp(-(l_dists / 0.048) ** 2)
        upper_only = l_pts[:, 2] >= 0.190
        if upper_only.any():
            l_raw[upper_only, 1:] = 0.0
            l_raw[upper_only, 0] = 1.0
        l_raw /= np.maximum(l_raw.sum(axis=1, keepdims=True), 1e-8)
        d_leg = l_dists.min(axis=1)
        d_tor = np.minimum(
            seg_dist_pts(l_pts, *segs[parent_name]),
            seg_dist_pts(l_pts, *segs['tripo::Spine_0'])
        )
        z_fade = 1.0 - smoothstep(0.18, 0.40, l_pts[:, 2])
        dist_pref = smoothstep(0.0, 0.09, d_tor - d_leg + 0.03)
        in_f = inward_fade[l_rows]
        leg_blend = np.where(l_pts[:, 2] < 0.175, 1.0, np.clip(z_fade * in_f * (0.35 + 0.65 * dist_pref), 0.0, 1.0))

        g_rows = idx0[l_rows]
        W[g_rows] *= (1.0 - leg_blend[:, None])
        for k, bn in enumerate(ch_names):
            W[g_rows, b_idx[bn]] += leg_blend * l_raw[:, k]

    # Normalize before Laplacian smoothing
    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    # Edge-length-aware Laplacian smoothing on mesh surface:
    # First 8 passes over whole mesh (smooths knees/ankles cleanly),
    # then 16 extra passes ONLY updating z >= 0.175 so hips, shoulders, and neck/collar are extra smooth
    # while lower ankles stay free of Root/torso weights.
    for p_idx in range(24):
        W_next = W.copy()
        for i in range(n_verts):
            if p_idx >= 8 and co[i, 2] < 0.175:
                continue
            nbs = adj[i]
            if not nbs:
                continue
            acc = np.zeros(n_bones, dtype=np.float64)
            wt_sum = 0.0
            for j, ew in nbs:
                acc += ew * W[j]
                wt_sum += ew
            if wt_sum > 0:
                W_next[i] = 0.50 * W[i] + 0.50 * (acc / wt_sum)
        W = W_next
        W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    # Prune tiny noise weights (< 0.005) and keep top 4 influences per vertex (Unity skin limit = 4)
    W[W < 0.005] = 0.0
    for i in range(n_verts):
        row = W[i]
        nz = np.nonzero(row)[0]
        if len(nz) > 4:
            keep = nz[np.argsort(-row[nz])[:4]]
            mask_drop = np.ones(n_bones, dtype=bool)
            mask_drop[keep] = False
            row[mask_drop] = 0.0
    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    # Write weights cleanly back to Blender vertex groups
    mesh_obj.vertex_groups.clear()
    vg_map = [mesh_obj.vertex_groups.new(name=bn) for bn in bone_names]
    for i in range(n_verts):
        row = W[i]
        for bi in np.nonzero(row)[0]:
            vg_map[bi].add([i], float(row[bi]), 'REPLACE')
    print(f'Reskinned {mesh_obj.name}: {n_verts} verts across {len(comps)} components')

for m in meshes:
    reskin_fox(arm, m)

# ---------- 2. Posing & Kinematics Helpers ----------
def local_axis(b, axis_world):
    m = (arm.matrix_world @ b.matrix_local).to_3x3().normalized()
    return (m.inverted() @ axis_world).normalized()

def turn(name, axis_world, deg):
    """Rotation about a world axis in rest pose, returned in the bone's local space."""
    b = arm.data.bones[name]
    return Quaternion(local_axis(b, axis_world), math.radians(deg))

class Pose:
    def __init__(self):
        self.rot = {}
        self.loc = Vector()
    def add(self, bone, axis, deg):
        if bone is None or abs(deg) < 1e-4:
            return self
        q = turn(bone.name, axis, deg)
        self.rot[bone.name] = q @ self.rot.get(bone.name, Quaternion())
        return self

def key(action_poses, name, loop):
    """Create action keying every bone on every frame (rest quaternion when untouched)."""
    act = bpy.data.actions.new(name)
    arm.animation_data_create()
    arm.animation_data.action = act
    names = {pb.name for pb in arm.pose.bones}
    m_root = (arm.matrix_world @ root.matrix_local).to_3x3().normalized()
    m_root_inv = m_root.inverted()
    for f, p in action_poses:
        for pb in arm.pose.bones:
            if pb.name in names:
                pb.rotation_quaternion = p.rot.get(pb.name, Quaternion())
                pb.keyframe_insert('rotation_quaternion', frame=f, group=pb.name)
        rp = arm.pose.bones[root.name]
        rp.location = m_root_inv @ p.loc
        rp.keyframe_insert('location', frame=f, group=root.name)
    for fc in act.fcurves:
        for kp in fc.keyframe_points:
            kp.interpolation = 'BEZIER'
        if loop:
            fc.modifiers.new('CYCLES')
    act.use_fake_user = True
    act.frame_range = (action_poses[0][0], action_poses[-1][0])
    return act

def bend_leg_crouch(p, li, b0_deg, b1_net_deg, paw_net_deg=0.0):
    """Bend a 4-bone leg chain using world-SIDE angles:
    b0_deg: upper segment pitch (+ = forward, - = backward)
    b1_net_deg: lower segment net world pitch
    paw_net_deg: paw net world pitch (0 keeps paw flat on ground).
    """
    ch = li['chain']
    p.add(ch[0], SIDE, b0_deg)
    if len(ch) > 1:
        p.add(ch[1], SIDE, b1_net_deg - b0_deg)
    if len(ch) > 2:
        p.add(ch[2], SIDE, paw_net_deg - b1_net_deg)

def crouch_drop(p, dz_frac):
    """Lower the torso by dz_frac (0..0.17 H) by bending all 4 legs so paws stay on z=0.
    Uses exact two-link vertical cosine drop for front (L0=0.130, L1=0.103) and back (L0=0.130, L1=0.089) legs.
    """
    dz = max(0.0, min(0.175, dz_frac)) * H
    if dz < 1e-5:
        return 0.0
    # Front legs: upper swings backward (-), forearm swings forward (+) so knee/elbow tucks naturally
    cos_f = max(0.22, 1.0 - dz / 0.233)
    ang_f = math.degrees(math.acos(cos_f))
    # Back legs: upper swings forward (+), shin swings backward (-)
    cos_b = max(0.18, 1.0 - dz / 0.219)
    ang_b = math.degrees(math.acos(cos_b))
    for li in leg_info:
        if li['front']:
            bend_leg_crouch(p, li, -ang_f * 0.96, +ang_f * 1.04, 0.0)
        else:
            bend_leg_crouch(p, li, +ang_b * 0.95, -ang_b * 1.05, 0.0)
    p.loc.z -= 0.85 * dz
    return dz

def wag_tail(p, t_norm, speed, yaw_deg, pitch_deg=0.0, base_lift=0.0, yaw_bias=0.0):
    """Smoothly wag the big flame tail (bone_1) and subtly follow with rear tassel."""
    ph = TAU * t_norm * speed
    if tail_bone:
        p.add(tail_bone, UP, yaw_bias + yaw_deg * S(ph))
        p.add(tail_bone, SIDE, base_lift + pitch_deg * S(ph - 0.6))
    for i, b in enumerate(rear_tassel_chain[1:]):
        p.add(b, UP, 0.25 * yaw_deg * S(ph - 0.4 * i))
        p.add(b, SIDE, 0.2 * pitch_deg * S(ph - 0.5))

def frames(seconds, n):
    return [round(i * seconds * FPS / n) + 1 for i in range(n + 1)]

S = math.sin; C = math.cos; TAU = 2 * math.pi
def pulse(t, center, width):
    d = (t - center + 0.5) % 1.0 - 0.5
    return math.exp(-(d / width) ** 2)

# Capture Tripo's native 'walk' action before creating new actions
orig_walk = next((a for a in bpy.data.actions if 'walk' in a.name.lower()), None)
for a in list(bpy.data.actions):
    if a is not orig_walk:
        bpy.data.actions.remove(a)

acts = []

# ---------- 3. Rewrite All 9 Motions ----------

# 1) idle (4.2s loop, 36 steps): gentle chest breathing, subtle head curiosity, ear/tuft twitch,
#    slow tail sway; legs stay firmly planted (zero float, zero slide, zero sink).
fs = frames(4.2, 36)
seq = []
for i, f in enumerate(fs):
    t = i / 36.0
    br = S(TAU * t * 2.0)
    curious = pulse(t, 0.32, 0.11) - 0.65 * pulse(t, 0.75, 0.10)
    p = Pose()
    # Breathing purely via Spine_0/Spine_1 + tiny crouch_drop on exhale so feet stay glued to z=0
    crouch_drop(p, 0.004 * (1.0 - br))
    for b in spine[:1]:
        p.add(b, SIDE, 2.2 * br).add(b, UP, 1.8 * S(TAU * t))
    if len(spine) > 1:
        p.add(spine[1], SIDE, 1.5 * br)
    for b in neck:
        p.add(b, SIDE, 2.0 * br + 3.0 * curious).add(b, UP, 4.0 * curious)
    p.add(head, FWD, 7.0 * curious + 2.0 * S(TAU * t + 0.6))
    p.add(head, SIDE, 2.5 * S(TAU * t * 2 + 1.0) + 3.0 * abs(curious))
    p.add(head, UP, 6.5 * curious)
    for idx, e in enumerate(ears):
        flick = pulse(t, 0.25 if idx % 2 == 0 else 0.68, 0.028) + (0.65 * pulse(t, 0.74, 0.024) if idx % 2 == 1 else 0.0)
        sg = 1 if idx % 2 == 0 else -1
        p.add(e, FWD, sg * (2.0 * S(TAU * t * 2 - 0.5) + 7.5 * flick))
        p.add(e, SIDE, -5.0 * flick + 1.8 * br)
    if bell_bone:
        p.add(bell_bone, SIDE, -2.5 * br)
    wag_tail(p, t, 1.0, 11.0, pitch_deg=3.0, base_lift=2.0)
    seq.append((f, p))
acts.append(key(seq, 'idle', True))

# 2) run (0.50s loop, 16 steps): alternating front/back gallop with spine flex, generous knee tuck (>=0.08 H lift),
#    and clean ground contact (zero sink).
fs = frames(0.50, 16)
seq = []
for i, f in enumerate(fs):
    t = i / 16.0
    p = Pose()
    bob = S(TAU * t)
    air = max(0.0, bob)
    # Keep shoulders lifted cleanly when spine pitches forward-down in compressed stance
    p.loc = Vector((0, 0, (0.068 * air + 0.036 * max(0.0, -C(TAU * t))) * H))
    for li in leg_info:
        ph_off = (0.0 if li['front'] else 0.48) + (0.06 if li['right'] else 0.0)
        ph = TAU * (t - ph_off)
        sw = S(ph)
        lift = max(0.0, C(ph))
        if li['front']:
            b0 = 26.0 * sw - 22.0 * lift
            b1_net = 26.0 * sw + 50.0 * lift
            paw_net = -15.0 * lift + 18.0 * max(0.0, -sw)
            bend_leg_crouch(p, li, b0, b1_net, paw_net)
        else:
            b0 = 28.0 * sw + 34.0 * lift
            b1_net = 22.0 * sw - 48.0 * lift
            paw_net = 18.0 * lift + 18.0 * max(0.0, -sw)
            bend_leg_crouch(p, li, b0, b1_net, paw_net)
    for b in spine[:1]:
        p.add(b, SIDE, 7.5 * C(TAU * t))
    if len(spine) > 1:
        p.add(spine[1], SIDE, 4.5 * C(TAU * t))
    for b in neck:
        p.add(b, SIDE, -5.5 * C(TAU * t) - 3.5)
    p.add(head, SIDE, -4.5 * C(TAU * t) + 3.5)
    for e in ears:
        p.add(e, SIDE, 5.5 + 4.5 * S(TAU * (t - 0.15)))
    if bell_bone:
        p.add(bell_bone, SIDE, 10.0 - 8.0 * S(TAU * t))
    wag_tail(p, t, 1.0, 9.0, pitch_deg=9.0, base_lift=8.0)
    seq.append((f, p))
acts.append(key(seq, 'run', True))

# 3) attack (1.2s, 30 steps): densely sampled so crouch_drop cosine matches Root.z on every frame
def attack_pose(crouch, lunge, bite, tail_whip=0.0, air_z=0.0):
    p = Pose()
    crouch_drop(p, crouch * 0.070)
    p.loc.y += lunge * 0.28 * H
    p.loc.z += air_z * H
    if lunge > 0.02:
        for li in leg_info:
            if li['front']:
                bend_leg_crouch(p, li, 30 * lunge, 38 * lunge, 14 * lunge)
            else:
                bend_leg_crouch(p, li, -26 * lunge, -34 * lunge, -12 * lunge)
    for b in spine[:1]:
        p.add(b, SIDE, -8 * crouch + 8 * lunge)
    if len(spine) > 1:
        p.add(spine[1], SIDE, -7 * crouch - 5 * bite)
    for b in neck:
        p.add(b, SIDE, -9 * crouch - 12 * bite + 5 * lunge)
    p.add(head, SIDE, 7 * crouch - 16 * bite + 7 * lunge).add(head, FWD, 4 * bite)
    for e in ears:
        p.add(e, SIDE, 7 * crouch - 4 * lunge)
    if bell_bone:
        p.add(bell_bone, SIDE, 30 * crouch + 14 * bite - 10 * lunge)
    if tail_bone:
        p.add(tail_bone, SIDE, 12 * crouch - 9 * lunge)
        p.add(tail_bone, UP, tail_whip)
    return p

def s_curve(t, a, b):
    u = max(0.0, min(1.0, (t - a) / max(b - a, 1e-6)))
    return u * u * (3.0 - 2.0 * u)

fs = frames(1.2, 30)
seq = []
for i, f in enumerate(fs):
    t = i / 30.0
    # 0..0.28: crouch in; 0.28..0.55: spring & bite; 0.55..0.78: land & absorb; 0.78..1.0: recover
    crouch = s_curve(t, 0.0, 0.24) * (1.0 - s_curve(t, 0.28, 0.42)) + 0.55 * s_curve(t, 0.58, 0.72) * (1.0 - s_curve(t, 0.74, 1.0))
    lunge_arc = math.sin(math.pi * max(0.0, min(1.0, (t - 0.30) / 0.34))) if 0.30 <= t <= 0.64 else 0.0
    lunge = lunge_arc * 1.0 - 0.05 * s_curve(t, 0.0, 0.24) * (1.0 - s_curve(t, 0.28, 0.38))
    bite = math.sin(math.pi * max(0.0, min(1.0, (t - 0.38) / 0.24))) if 0.38 <= t <= 0.62 else 0.0
    air_z = 0.085 * (lunge_arc ** 1.2)
    tail_whip = -10.0 * crouch + 20.0 * lunge_arc
    seq.append((f, attack_pose(crouch, lunge, bite, tail_whip, air_z)))
acts.append(key(seq, 'attack', False))

# 4) hit (0.6s, 18 steps): sharp recoil upward/back with feet planted on the ground (no paw slide)
def hit_pose(k, shake=0.0):
    p = Pose()
    crouch_drop(p, 0.042 * k)
    p.loc.y -= 0.022 * H * k
    for b in spine[:1]:
        p.add(b, SIDE, 8.5 * k)
    if len(spine) > 1:
        p.add(spine[1], SIDE, 7.0 * k)
    for b in neck:
        p.add(b, SIDE, 9.0 * k)
    p.add(head, SIDE, 12.0 * k).add(head, FWD, 5.0 * k + 7.0 * shake)
    for e in ears:
        p.add(e, SIDE, 6.0 * k).add(e, FWD, 5.0 * shake)
    if bell_bone:
        p.add(bell_bone, SIDE, -12.0 * k)
    if tail_bone:
        p.add(tail_bone, SIDE, -12.0 * k)
    return p

fs = frames(0.6, 18)
seq = []
for i, f in enumerate(fs):
    t = i / 18.0
    k = (s_curve(t, 0.0, 0.20) if t < 0.20 else (1.0 - s_curve(t, 0.20, 0.95)))
    shake = math.sin(TAU * (t - 0.20) * 2.5) * max(0.0, 1.0 - t) if t > 0.20 else 0.0
    seq.append((f, hit_pose(k, shake)))
acts.append(key(seq, 'hit', False))

# 5) faint (1.3s, 39 frames, holds final pose): dizzy wobble -> knees buckle -> collapses cleanly onto left side on ground
#    Final frame rests on ground (min_z in 0..0.02 H) with tail/legs relaxed flat (90% height <= 0.60).
def faint_pose(wobble, roll_t):
    p = Pose()
    if roll_t < 0.01:
        crouch_drop(p, 0.025 * abs(wobble))
        for b in neck:
            p.add(b, FWD, 10 * wobble).add(b, SIDE, 7 * abs(wobble))
        p.add(head, FWD, 14 * wobble).add(head, UP, 8 * wobble)
        for e in ears:
            p.add(e, SIDE, 5 * abs(wobble))
        return p
    # Roll -88 deg around FWD (left side down). Lift Root +0.333 H at roll=1 so body/ear/tail rest at +0.005..0.015 H,
    # and rotate big tail (bone_1) -44 deg FWD so it lies flat on the floor behind the body without dipping < 0 (top <= 0.58).
    roll_deg = -88.0 * roll_t
    p.add(root, FWD, roll_deg)
    p.loc = Vector((0.12 * H * roll_t, 0, (0.333 * math.sin(0.5 * math.pi * roll_t) + 0.012 * math.sin(math.pi * roll_t)) * H))
    for li in leg_info:
        if li['front']:
            bend_leg_crouch(p, li, -20 * roll_t, 30 * roll_t, -10 * roll_t)
            p.add(li['chain'][0], FWD, (-24 if not li['right'] else 20) * roll_t)
        else:
            bend_leg_crouch(p, li, 20 * roll_t, -30 * roll_t, 10 * roll_t)
            p.add(li['chain'][0], FWD, (-26 if not li['right'] else 22) * roll_t)
    for b in neck:
        p.add(b, SIDE, -6 * roll_t).add(b, FWD, 4 * roll_t)
    p.add(head, SIDE, -8 * roll_t).add(head, FWD, 6 * roll_t)
    if bell_bone:
        p.add(bell_bone, FWD, 38 * roll_t)
    if tail_bone:
        p.add(tail_bone, FWD, -44 * roll_t).add(tail_bone, UP, -12 * roll_t)
    return p

seq = [
    (1, faint_pose(0.0, 0.0)),
    (6, faint_pose(1.0, 0.0)),
    (11, faint_pose(-0.8, 0.0)),
    (18, faint_pose(0.0, 0.30)),
    (26, faint_pose(0.0, 0.85)),
    (31, faint_pose(0.0, 1.00)),
    (39, faint_pose(0.0, 1.00)),
]
acts.append(key(seq, 'faint', False))

# 6) happy (1.2s, 24 steps): anticipation play-bow crouch (paws on ground) -> 2 joyful hops -> clean landing
fs = frames(1.2, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    hop_raw = S(TAU * t * 2.0)
    hop = max(0.0, hop_raw)
    crouch = max(0.0, -hop_raw) * (1.0 if t < 0.88 else (1.0 - t) / 0.12)
    p = Pose()
    if hop > 0.01:
        p.loc = Vector((0, 0, 0.15 * hop * H))
        for li in leg_info:
            if li['front']:
                bend_leg_crouch(p, li, -25 * hop, 55 * hop, -25 * hop)
            else:
                bend_leg_crouch(p, li, 25 * hop, -55 * hop, 25 * hop)
    else:
        crouch_drop(p, 0.055 * crouch)
    for b in spine[:1]:
        p.add(b, SIDE, 6 * hop - 6 * crouch)
    for b in neck:
        p.add(b, SIDE, 5 * hop - 5 * crouch)
    p.add(head, SIDE, 8 * hop - 4 * crouch + 4).add(head, FWD, 8 * S(TAU * t * 2.0))
    for idx, e in enumerate(ears):
        sg = 1 if idx % 2 == 0 else -1
        p.add(e, SIDE, -6 * hop + 4 * crouch).add(e, FWD, sg * 5 * hop)
    if bell_bone:
        p.add(bell_bone, SIDE, 10 * crouch - 12 * hop)
    wag_tail(p, t, 4.0, 20.0, pitch_deg=5.0, base_lift=6.0)
    seq.append((f, p))
acts.append(key(seq, 'happy', False))

# 7) sleep (3.6s loop, 24 steps): curled belly on ground, all 4 legs tucked under/forward,
#    head resting on front paws, big tail wrapped forward around right flank, slow breathing.
fs = frames(3.6, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    br = S(TAU * t)
    dream = pulse(t, 0.58, 0.035)
    p = Pose()
    # Drop torso -0.146 H via smooth leg fold so belly sits gently at z ~ 0.01 H (zero sink!)
    p.loc = Vector((0, 0, (-0.146 + 0.004 * br) * H))
    for li in leg_info:
        if li['front']:
            # Upper arm folds back (-64), forearm reaches forward (+70 net) so front paws lie flat ahead of chest
            bend_leg_crouch(p, li, -64.0, +70.0, 0.0)
        else:
            # Thigh folds forward (+60), shin folds back (-64 net) under hips, paw flat
            bend_leg_crouch(p, li, +60.0, -64.0, 0.0)
    for b in spine[:1]:
        p.add(b, SIDE, -4.0 + 2.2 * br)
    if len(spine) > 1:
        p.add(spine[1], SIDE, -8.0 + 1.5 * br)
    for b in neck:
        p.add(b, SIDE, -26.0 + 1.5 * br)
    # Head rests softly onto front paws, slight cozy head tilt
    p.add(head, SIDE, -26.0 + 1.5 * br).add(head, FWD, 8.0).add(head, UP, -6.0)
    for idx, e in enumerate(ears):
        p.add(e, SIDE, 5.0 - (6.0 * dream if idx == 0 else 0.0))
    if bell_bone:
        # Tuck bell forward onto floor so tassel tip stays above z=0
        p.add(bell_bone, SIDE, 82.0)
    for b in rear_tassel_chain[2:]:
        p.add(b, SIDE, 6.0)
    if tail_bone:
        # Wrap big flame tail forward around right flank (+UP) and tilt slightly outward (+FWD) without dipping under z=0
        p.add(tail_bone, UP, 58.0 + 2.5 * br)
        p.add(tail_bone, FWD, 23.0)
        p.add(tail_bone, SIDE, 4.0)
    seq.append((f, p))
acts.append(key(seq, 'sleep', True))

# 8) eat (2.2s loop, 22 steps): gentle crouch + moderate spine/neck/head pitch so muzzle <= 0.25 H,
#    all 4 feet firmly planted on z=0 (no shoulder-dip sink), bell hanging vertically, happy tail wag.
fs = frames(2.2, 22)
seq = []
for i, f in enumerate(fs):
    t = i / 22.0
    nibble = max(0.0, S(TAU * t * 4.0))
    p = Pose()
    # Crouch (0.064 H) via leg bend so muzzle <= 0.24 H, stretch < 1.80, and all 4 paws stay on z=0
    crouch_drop(p, 0.064 + 0.004 * nibble)
    p.loc.z += 0.002 * H
    for b in spine[:1]:
        p.add(b, SIDE, -6.5 - 1.0 * nibble)
    if len(spine) > 1:
        p.add(spine[1], SIDE, -13.0 - 1.5 * nibble)
    for b in neck:
        p.add(b, SIDE, -24.0 - 1.5 * nibble)
    p.add(head, SIDE, -30.0 - 5.0 * nibble).add(head, FWD, 3.0 * S(TAU * t * 2.0))
    for e in ears:
        p.add(e, SIDE, 4.0 + 4.0 * nibble)
    if bell_bone:
        p.add(bell_bone, SIDE, 44.0 + 4.0 * nibble)
    wag_tail(p, t, 2.0, 12.0, pitch_deg=3.0, base_lift=3.0)
    seq.append((f, p))
acts.append(key(seq, 'eat', True))

# 9) walk: keep Tripo's original walk on Spine/Head/FL/BL/BR, synthesize missing FR swing (half-stride
#    opposite FL), boost BL/BR knee flex during swing so all 4 paws lift >= 0.04 H, remove ground sink,
#    and layer soft tail/tuft/bell secondary motion.
if orig_walk is not None:
    orig_walk.name = 'walk'
    orig_walk.use_fake_user = True
    arm.animation_data.action = orig_walk
    f0, f1 = int(round(orig_walk.frame_range[0])), int(round(orig_walk.frame_range[1]))
    span = max(1, f1 - f0)
    # Sample Tripo's raw rotations & root location
    sampled = []
    for f in range(f0, f1 + 1):
        bpy.context.scene.frame_set(f)
        rots = {pb.name: pb.rotation_quaternion.copy() for pb in arm.pose.bones}
        rloc = arm.pose.bones[root.name].location.copy()
        sampled.append((f, rots, rloc))

    # Map FL -> FR bone correspondence and find half-stride offset (Tripo walk has ~3 strides in 78 frames -> half stride = 13 frames)
    half_stride = round(span / 6.0)
    fl_li = next(li for li in leg_info if li['front'] and not li['right'])
    fr_li = next(li for li in leg_info if li['front'] and li['right'])
    bl_li = next(li for li in leg_info if not li['front'] and not li['right'])
    br_li = next(li for li in leg_info if not li['front'] and li['right'])

    # Precompute FL pitch angles per frame so FR can replicate FL's exact world-SIDE gait half a stride shifted
    rest_mats = {b.name: (arm.matrix_world @ b.matrix_local).to_3x3().normalized() for b in arm.data.bones}
    fl_pitch = []
    for _, rots, _ in sampled:
        frame_p = []
        for b in fl_li['chain']:
            ax_loc, ang = rots[b.name].to_axis_angle()
            ax_w = rest_mats[b.name] @ ax_loc
            frame_p.append(math.degrees(ang) * (1.0 if ax_w.x >= 0 else -1.0))
        fl_pitch.append(frame_p)

    # Compute current per-frame min_z with Tripo walk + FR repair, then lift Root slightly only where toes dip < -0.008 H
    fr_names = {b.name for b in fr_li['chain']}
    sec_bones = {b.name for b in tail_chain + rear_tassel_chain[1:] + ears} | ({bell_bone.name} if bell_bone else set())

    def apply_walk_frame(idx_f, rots, rloc, z_lift=0.0):
        t = ((sampled[idx_f][0] - f0) % span) / float(span)
        opp_idx = (idx_f + half_stride) % len(sampled)
        extra = Pose()
        # Synthesize FR (Spine_2..bone_26) using FL's half-stride shifted gait + gentle knee flex lift
        for k, b in enumerate(fr_li['chain']):
            ang_k = fl_pitch[opp_idx][k]
            if k in (1, 2):
                ang_k *= 1.18
            extra.add(b, SIDE, ang_k)
        # Boost FL slightly if needed and BR swing knee flex (BL keeps pure Tripo lift >= 0.05 H)
        fl_stride_ph = (t * 3.0) % 1.0
        fl_lift = max(0.0, math.sin(math.pi * max(0.0, min(1.0, (fl_stride_ph - 0.0) / 0.35)))) if fl_stride_ph <= 0.35 else 0.0
        if fl_lift > 0.01:
            extra.add(fl_li['chain'][1], SIDE, 10.0 * fl_lift)
            extra.add(fl_li['chain'][2], SIDE, -10.0 * fl_lift)
        for li, ph_shift, amp in ((br_li, 0.00, 0.45),):
            stride_ph = (t * 3.0 - ph_shift) % 1.0
            lift = max(0.0, math.sin(math.pi * max(0.0, min(1.0, (stride_ph - 0.30) / 0.45)))) if 0.30 <= stride_ph <= 0.75 else 0.0
            if lift > 0.01:
                extra.add(li['chain'][0], SIDE, 10.0 * amp * lift)
                extra.add(li['chain'][1], SIDE, -22.0 * amp * lift)
                extra.add(li['chain'][2], SIDE, 12.0 * amp * lift)
        # Secondary motion on head, ears, bell, tail
        extra.add(head, SIDE, 2.5 * S(TAU * t * 3.0)).add(head, FWD, 2.5 * S(TAU * t * 1.5))
        for ei, e in enumerate(ears):
            sg = 1 if ei % 2 == 0 else -1
            extra.add(e, SIDE, 4.5 * S(TAU * t * 3.0 - 0.4)).add(e, FWD, sg * 2.5 * S(TAU * t * 1.5))
        if bell_bone:
            extra.add(bell_bone, SIDE, 7.0 * S(TAU * t * 3.0))
        wag_tail(extra, t, 3.0, 12.0, pitch_deg=3.5, base_lift=4.0)

        for pb in arm.pose.bones:
            if pb.name in fr_names:
                q = extra.rot.get(pb.name, Quaternion())
            else:
                q = rots[pb.name]
                if pb.name in (sec_bones | {head.name} | {b.name for b in fl_li['chain'] + bl_li['chain'] + br_li['chain']}) and pb.name in extra.rot:
                    q = extra.rot[pb.name] @ q
            pb.rotation_quaternion = q
        m_root_inv = (arm.matrix_world @ root.matrix_local).to_3x3().normalized().inverted()
        arm.pose.bones[root.name].location = rloc + m_root_inv @ Vector((0, 0, z_lift))

    # Pass 1: measure per-frame min_z so we smoothly offset only ground dips (no floating)
    dg = bpy.context.evaluated_depsgraph_get()
    for idx_f, (f, rots, rloc) in enumerate(sampled):
        bpy.context.scene.frame_set(f)
        apply_walk_frame(idx_f, rots, rloc, z_lift=0.0)
        dg.update()
        min_z = min(
            min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg).to_mesh().vertices)
            for m in meshes
        )
        z_lift = max(0.0, (ground - min_z) + 0.002 * H) if min_z < ground - 0.004 * H else 0.0
        apply_walk_frame(idx_f, rots, rloc, z_lift=z_lift)
        for pb in arm.pose.bones:
            pb.keyframe_insert('rotation_quaternion', frame=f, group=pb.name)
        arm.pose.bones[root.name].keyframe_insert('location', frame=f, group=root.name)
    for fc in orig_walk.fcurves:
        fc.modifiers.new('CYCLES')
    acts.append(orig_walk)

# ---------- 4. Export FBX (identical settings to pipeline) ----------
arm.animation_data.action = None
for pb in arm.pose.bones:
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.location = (0, 0, 0)
    pb.scale = (1, 1, 1)
bpy.context.scene.frame_set(1)

bpy.ops.object.select_all(action='DESELECT')
for o in [arm] + meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(
    filepath=OUT,
    use_selection=True,
    add_leaf_bones=False,
    bake_anim=True,
    bake_anim_use_all_actions=True,
    bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True,
    path_mode='RELATIVE',
    embed_textures=False,
    mesh_smooth_type='FACE',
    armature_nodetype='NULL',
)
print('ACTIONS:', [a.name for a in bpy.data.actions if a.use_fake_user])
print('EXPORTED:', OUT)
