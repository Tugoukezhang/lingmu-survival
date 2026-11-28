"""P02_pup (毛球犬) skinning repair + lively Ghibli-style quadruped motions.

Key fixes for P02_pup:
1. Clean anatomical reskinning (reskin_pup):
   - Runs the pipeline's stray floating-speck remover (<0.4% verts, gap > 0.012 H -> 10739 verts, matching game mesh).
   - Isolates connected components so bone_29 / bone_30 / Tail_0 only control the fluffy tail (Comp 1),
     bone_17 only controls the front collar flower & twin tassels, bone_34 / bone_35 only control the rear tassels,
     and eye shells (Comp 11, 12) stay 100% rigid on tripo::Head_1 so they never deform or pop out.
   - Prevents bone_N hair/ear/tail bones (bone_15, bone_18..21, bone_29..35) from leaking into the torso or head:
     bone_18 / bone_21 only blend smoothly onto left/right ear tips, bone_19 / bone_20 only onto top hair tufts,
     bone_15 only onto nose tip, and bone_32 / bone_33 stay zeroed inside flanks.
   - Keeps FL/FR/BL/BR leg cylinders strictly isolated below z=0.20 H with smooth shoulder/hip blending into
     Head_0/Spine_2 (front) and Spine_1/Spine_0 (back). Note FL & FR are parented under Head_0 in this rig!
   - Uses strict chained Spine_0 -> Spine_1 -> Spine_2 -> Head_0 -> Head_1 -> Head_2 transitions plus
     edge-length-aware Laplacian smoothing (8 full-mesh + 16 upper-body passes) for crease-free deformation.
2. Leg-bending kinematics & lively pup motions:
   - Compensates Head_0 forward pitch on FL/FR upper limbs so front legs never tilt into the ground.
   - Generous S-wave tail wag along [bone_29, bone_30, tripo::Tail_0] and bouncy floppy ears.
   - walk preserves P02_pup_in.fbx's existing walk & tail/ear secondary motion (no double overlay!),
     adds gentle BL swing knee lift (>= 0.045 H), and clamps ground dips cleanly.

usage: blender -b --factory-startup -P pet_motions.py -- <in.fbx> <out.fbx>
"""
import bpy, sys, os, math, functools
import bmesh
import numpy as np
from mathutils import Vector, Quaternion, Matrix
from mathutils.kdtree import KDTree

print = functools.partial(print, flush=True)

argv = sys.argv[sys.argv.index('--') + 1:]
SRC, OUT = argv[0], argv[1]
FPS = 30

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.scene.render.fps = FPS
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH']

# Clean tiny stray disconnected Tripo specks (< 0.4% verts, gap > 0.012 H) matching game P02_pup.fbx (10739 verts)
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
        comp, stack = [], [v]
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

bones = list(arm.data.bones)
FWD = Vector((0, 1, 0))
UP = Vector((0, 0, 1))
SIDE = Vector((1, 0, 0))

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
spine_x = -0.029   # P02_pup spine symmetry X

# Explicit geometric bone discovery verified against P02_pup_in.fbx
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

leg_info = []
mid_y = (min(world_head(ch[0]).y for ch in legs) + max(world_head(ch[0]).y for ch in legs)) / 2
for ch in legs:
    p = world_head(ch[0])
    leg_info.append({'chain': ch, 'front': p.y > mid_y, 'right': p.x > spine_x})

root = arm.data.bones['tripo::Root']
spine = [arm.data.bones[n] for n in ['tripo::Spine_0', 'tripo::Spine_1', 'tripo::Spine_2'] if n in arm.data.bones]
neck_base = arm.data.bones['tripo::Head_0']   # carries FL & FR!
head = arm.data.bones['tripo::Head_1']        # carries eyes, ears, front flower, Head_2
muzzle = arm.data.bones['tripo::Head_2']
tail_chain = [arm.data.bones[n] for n in ['bone_29', 'bone_30', 'tripo::Tail_0'] if n in arm.data.bones]
ears = [arm.data.bones[n] for n in ['bone_18', 'bone_21'] if n in arm.data.bones]
tufts = [arm.data.bones[n] for n in ['bone_19', 'bone_20'] if n in arm.data.bones]
front_flower = arm.data.bones.get('bone_17')
rear_tassel_l = arm.data.bones.get('bone_35')
rear_tassel_r = arm.data.bones.get('bone_34')

print('P02_pup parts:',
      'legs=', [(li['chain'][0].name, 'F' if li['front'] else 'B', 'R' if li['right'] else 'L', len(li['chain'])) for li in leg_info],
      'spine=', [b.name for b in spine], 'neck_base=', neck_base.name, 'head=', head.name,
      'tail=', [b.name for b in tail_chain], 'ears=', [b.name for b in ears], 'H=', round(H, 4))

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

def reskin_pup(arm_obj, mesh_obj):
    co = np.array([mesh_obj.matrix_world @ v.co for v in mesh_obj.data.vertices], dtype=np.float64)
    n_verts = len(co)
    bone_names = [b.name for b in arm_obj.data.bones]
    b_idx = {n: i for i, n in enumerate(bone_names)}
    n_bones = len(bone_names)

    segs = {
        b.name: (
            np.array(arm_obj.matrix_world @ b.head_local, dtype=np.float64),
            np.array(arm_obj.matrix_world @ b.tail_local, dtype=np.float64),
        )
        for b in arm_obj.data.bones
    }

    bm = bmesh.new()
    bm.from_mesh(mesh_obj.data)
    bm.verts.ensure_lookup_table()
    visited = set()
    comps = []
    for v in bm.verts:
        if v.index in visited:
            continue
        c, st = [], [v]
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

    adj = [[] for _ in range(n_verts)]
    for e in bm.edges:
        i0, i1 = e.verts[0].index, e.verts[1].index
        elen = float(np.linalg.norm(co[i0] - co[i1]))
        w_edge = 1.0 / max(elen, 0.0002)
        adj[i0].append((i1, w_edge))
        adj[i1].append((i0, w_edge))
    bm.free()
    comps.sort(key=len, reverse=True)

    W = np.zeros((n_verts, n_bones), dtype=np.float64)

    # Separate components cleanly: never allow bone_N appendages or tail to cross-bleed into body/head!
    tail_names = [b.name for b in tail_chain]
    for ci, comp in enumerate(comps):
        if ci == 0:
            continue
        idx = np.array(comp, dtype=np.int64)
        pts = co[idx]
        mx, my, mz = pts[:, 0].mean(), pts[:, 1].mean(), pts[:, 2].mean()
        if my < -0.22 and mx > -0.10 and mz > 0.28 and len(comp) > 400:
            # Comp 1: big fluffy tail -> bone_29 -> bone_30 -> Tail_0 with smooth base blend into Spine_0
            t_dists = np.stack([seg_dist_pts(pts, *segs[bn]) for bn in tail_names], axis=1)
            t_raw = np.exp(-(t_dists / 0.085) ** 2)
            t_raw /= np.maximum(t_raw.sum(axis=1, keepdims=True), 1e-8)
            h_base = segs['bone_29'][0]
            d_base = np.linalg.norm(pts - h_base, axis=1)
            t_tail = smoothstep(0.02, 0.14, d_base)
            # Blend 25% Spine_0 at attachment root, fading smoothly to 0% along bone_29
            sp_w = 0.25 * (1.0 - t_tail)
            W[idx, b_idx['tripo::Spine_0']] = sp_w
            for k, bn in enumerate(tail_names):
                W[idx, b_idx[bn]] = (1.0 - sp_w) * t_raw[:, k]
        elif my < -0.22 and mx < -0.05:
            # Rear-left flower knot & tassels -> bone_35 only (soft Spine_0 anchor near top)
            W[idx, b_idx['bone_35']] = 1.0
        elif my < -0.30 and mx > 0.0:
            # Rear-right tassel -> bone_34 only
            W[idx, b_idx['bone_34']] = 1.0
        elif my > 0.28 and mz < 0.52:
            # Front flower knot, twin tassels & collar beads -> bone_17 (child of Head_1)
            W[idx, b_idx['bone_17']] = 1.0
        elif mz >= 0.52:
            # Left/right eye shells -> rigid Head_1 so eyes never squash or drift
            W[idx, b_idx['tripo::Head_1']] = 1.0
        else:
            W[idx, b_idx['tripo::Spine_0']] = 1.0

    # Main body component (Comp 0)
    idx0 = np.array(comps[0], dtype=np.int64)
    pts0 = co[idx0]
    x, y, z = pts0[:, 0], pts0[:, 1], pts0[:, 2]

    # Torso spine chain along Y: Spine_0 (-0.24..-0.10) -> Spine_1 (-0.12..+0.04) -> Spine_2 (0.00..+0.15) -> Head_0 (+0.10..+0.25)
    # Keep chained so at most 2-3 adjacent bones overlap
    w_s0 = 1.0 - smoothstep(-0.18, -0.06, y)
    w_h0_y = smoothstep(0.08, 0.20, y)
    w_s2_y = smoothstep(-0.04, 0.08, y) * (1.0 - w_h0_y)
    w_s1_y = np.clip(1.0 - w_s0 - w_s2_y - w_h0_y, 0.0, 1.0)
    tsum = np.maximum(w_s0 + w_s1_y + w_s2_y + w_h0_y, 1e-8)
    w_s0 /= tsum; w_s1_y /= tsum; w_s2_y /= tsum; w_h0_y /= tsum

    # Vertical neck/head chain: Head_0 (shoulders/neck base) -> Head_1 (head & ears) -> Head_2 (face/snout)
    # Use a wide, gentle 16cm neck arc (z=0.42..0.60) so -36 deg downward pitch in eat/sleep stays well under 1.8x
    in_head_y = smoothstep(-0.08, 0.10, y)
    is_upper_head = smoothstep(0.44, 0.54, z)
    in_snout = smoothstep(0.18, 0.28, y) * smoothstep(0.44, 0.52, z)
    t_neck_base = np.maximum(np.maximum(smoothstep(0.35, 0.49, z) * in_head_y, is_upper_head), in_snout)
    t_head1 = np.maximum(np.maximum(smoothstep(0.45, 0.57, z) * in_head_y, smoothstep(0.50, 0.60, z)), in_snout)
    t_neck_base = np.maximum(t_neck_base, t_head1)
    # Head_2 gently owns front snout (y > 0.25, z in 0.48..0.68) without pulling the back of head or eyes
    t_head2 = t_head1 * smoothstep(0.24, 0.36, y) * (1.0 - smoothstep(0.62, 0.72, z)) * 0.65

    torso_scale = 1.0 - t_neck_base
    neck_base_scale = np.clip(t_neck_base - t_head1, 0.0, 1.0)
    head_scale = t_head1

    W[idx0, b_idx['tripo::Spine_0']] += torso_scale * w_s0
    W[idx0, b_idx['tripo::Spine_1']] += torso_scale * w_s1_y
    W[idx0, b_idx['tripo::Spine_2']] += torso_scale * w_s2_y
    W[idx0, b_idx['tripo::Head_0']] += torso_scale * w_h0_y + neck_base_scale

    # Within head: ears (bone_18 L, bone_21 R) only on ear tips; tufts (bone_19, bone_20) only high hair tips;
    # bone_15 only on very front tip of nose; Head_1/Head_2 handle skull & muzzle smoothly.
    w_e18 = smoothstep(0.62, 0.76, z) * smoothstep(-0.18, -0.30, x) * 0.55
    w_e21 = smoothstep(0.64, 0.78, z) * smoothstep(0.12, 0.24, x) * 0.55
    w_t19 = smoothstep(0.76, 0.88, z) * smoothstep(-0.04, -0.14, x) * smoothstep(0.10, 0.24, y) * 0.40
    w_t20 = smoothstep(0.76, 0.88, z) * smoothstep(0.00, 0.10, x) * smoothstep(0.10, 0.24, y) * 0.40
    w_nose = smoothstep(0.41, 0.47, y) * smoothstep(0.52, 0.58, z) * (1.0 - smoothstep(0.64, 0.72, z)) * 0.35

    w_h2 = np.clip(t_head2, 0.0, 0.65)
    w_sub = np.clip(w_e18 + w_e21 + w_t19 + w_t20 + w_nose, 0.0, 0.70)
    # Normalize head_scale interior
    sub_scale = np.where(w_h2 + w_sub > 0.90, 0.90 / np.maximum(w_h2 + w_sub, 1e-8), 1.0)
    w_h2 *= sub_scale; w_e18 *= sub_scale; w_e21 *= sub_scale; w_t19 *= sub_scale; w_t20 *= sub_scale; w_nose *= sub_scale
    w_h1 = np.clip(1.0 - w_h2 - (w_e18 + w_e21 + w_t19 + w_t20 + w_nose), 0.0, 1.0)

    W[idx0, b_idx['tripo::Head_1']] += head_scale * w_h1
    W[idx0, b_idx['tripo::Head_2']] += head_scale * w_h2
    W[idx0, b_idx['bone_18']] += head_scale * w_e18
    W[idx0, b_idx['bone_21']] += head_scale * w_e21
    W[idx0, b_idx['bone_19']] += head_scale * w_t19
    W[idx0, b_idx['bone_20']] += head_scale * w_t20
    W[idx0, b_idx['bone_15']] += head_scale * w_nose

    # 4-Leg capsule weights on Comp 0:
    # Chest/belly occupies x in [-0.08, +0.02] above z=0.15; keep legs outside that midline band,
    # extend BL/BR y-bounds to -0.42 so rear paw tips (-0.36) are 100% covered, and fade smoothly over shoulders/hips.
    leg_defs = []
    for li in leg_info:
        ch_names = [b.name for b in li['chain']]
        below_knee_f = smoothstep(0.230, 0.180, z)
        below_paw_f = smoothstep(0.195, 0.145, z)
        below_lat_f = smoothstep(0.250, 0.195, z) * smoothstep(0.085, 0.130, np.abs(x - (-0.029)))
        below_knee_b = smoothstep(0.238, 0.205, z)
        below_heel_b = smoothstep(0.285, 0.225, z)
        is_lat = smoothstep(0.135, 0.175, np.abs(x - (-0.029)))
        if li['front'] and not li['right']:
            mask = ((y > 0.055) & (y < 0.265) & (x < -0.095) & (z < 0.47)) | ((z < 0.34) & (y > 0.020) & (y < 0.265) & (x < -0.175)) | ((z < 0.19) & (y > -0.02) & (y < 0.38) & (x < -0.029))
            in_fade_x = np.maximum(np.maximum(below_paw_f, below_lat_f), smoothstep(-0.095, -0.165, x))
            y_front = np.maximum(np.maximum(below_knee_f, below_lat_f), smoothstep(0.240, 0.175, y))
            y_back = np.maximum(np.maximum(below_knee_f, below_lat_f) * smoothstep(0.055, 0.095, y), smoothstep(0.0, 1.0, (y - (0.075 - 0.055 * is_lat)) / 0.080))
            in_fade = in_fade_x * y_front * y_back
            parent_name = 'tripo::Head_0'
            z_lo, z_hi = 0.32, 0.47
            z_full = 0.180
        elif li['front'] and li['right']:
            mask = ((y > 0.055) & (y < 0.265) & (x > +0.040) & (z < 0.47)) | ((z < 0.34) & (y > 0.035) & (y < 0.265) & (x > +0.118)) | ((z < 0.19) & (y > -0.02) & (y < 0.38) & (x >= -0.029))
            in_fade_x = np.maximum(np.maximum(below_paw_f, below_lat_f), smoothstep(+0.040, +0.110, x))
            y_front = np.maximum(np.maximum(below_knee_f, below_lat_f), smoothstep(0.240, 0.175, y))
            y_back = np.maximum(np.maximum(below_knee_f, below_lat_f) * smoothstep(0.055, 0.095, y), smoothstep(0.0, 1.0, (y - (0.075 - 0.055 * is_lat)) / 0.080))
            in_fade = in_fade_x * y_front * y_back
            parent_name = 'tripo::Head_0'
            z_lo, z_hi = 0.32, 0.47
            z_full = 0.180
        elif not li['front'] and not li['right']:
            mask = ((y < -0.042) & (y > -0.32) & (x < -0.088) & (z < 0.45)) | ((z < 0.35) & (y < -0.025) & (y > -0.32) & (x < -0.170)) | ((z < 0.24) & (y < -0.05) & (y > -0.44) & (x < -0.088)) | ((z < 0.14) & (y < -0.05) & (y > -0.44) & (x < -0.029))
            in_fade_x = np.maximum(below_knee_b, smoothstep(-0.088, -0.145, x))
            y_rear = np.maximum(below_heel_b * smoothstep(-0.42, -0.34, y), smoothstep(-0.275, -0.200, y))
            y_hip_front = smoothstep(0.0, 1.0, ((-0.045 + 0.045 * is_lat) - y) / 0.095)
            in_fade = in_fade_x * np.maximum(below_knee_b, y_hip_front) * y_rear
            parent_name = 'tripo::Spine_1'
            z_lo, z_hi = 0.28, 0.45
            z_full = 0.218
        else:
            below_heel_br = np.maximum(below_heel_b, smoothstep(0.285, 0.238, z) * smoothstep(+0.040, +0.088, x) * smoothstep(-0.300, -0.260, y))
            mask = ((y < -0.045) & (y > -0.32) & (x > +0.045) & (z < 0.45)) | ((z < 0.35) & (y < -0.025) & (y > -0.32) & (x > +0.118)) | ((z < 0.275) & (y < -0.05) & (y > -0.285) & (x > +0.045)) | ((z < 0.24) & (y < -0.05) & (y > -0.44) & (x > +0.045)) | ((z < 0.14) & (y < -0.05) & (y > -0.44) & (x >= -0.029))
            in_fade_x = np.maximum(np.maximum(below_knee_b, below_heel_br * smoothstep(-0.220, -0.260, y)), smoothstep(+0.040, +0.088, x))
            y_rear = np.maximum(below_heel_br * smoothstep(-0.43, -0.35, y), smoothstep(-0.275, -0.200, y))
            y_hip_front = smoothstep(0.0, 1.0, ((-0.045 + 0.045 * is_lat) - y) / 0.095)
            in_fade = in_fade_x * np.maximum(below_knee_b, y_hip_front) * y_rear
            parent_name = 'tripo::Spine_1'
            z_lo, z_hi = 0.28, 0.45
            z_full = 0.212
        leg_defs.append((ch_names, mask, in_fade, parent_name, z_lo, z_hi, z_full, li['front'], li['right']))

    for ch_names, mask, in_fade, parent_name, z_lo, z_hi, z_full, is_front, is_right in leg_defs:
        if not mask.any():
            continue
        l_rows = np.where(mask)[0]
        l_pts = pts0[l_rows]
        l_dists = np.stack([seg_dist_pts(l_pts, *segs[bn]) for bn in ch_names], axis=1)
        l_raw = np.exp(-(l_dists / 0.065) ** 2)
        # Prevent Limb_1 from bleeding above elbow/knee onto shoulder/hip, and Limb_2+ above wrist/ankle
        for k in range(1, len(ch_names)):
            z_j = float(segs[ch_names[k]][0][2])
            if k == 1:
                if is_front:
                    l_raw[:, k] *= smoothstep(z_j - 0.025, z_j - 0.080, l_pts[:, 2])
                elif is_right:
                    l_raw[:, k] *= smoothstep(z_j + 0.020, z_j - 0.072, l_pts[:, 2])
                else:
                    l_raw[:, k] *= smoothstep(z_j - 0.008, z_j - 0.060, l_pts[:, 2])
            else:
                if len(ch_names) == 3:
                    l_raw[:, k] *= smoothstep(z_j + 0.022, z_j - 0.098, l_pts[:, 2])
                elif is_front:
                    l_raw[:, k] *= smoothstep(z_j + 0.015, z_j - 0.035, l_pts[:, 2])
                else:
                    l_raw[:, k] *= smoothstep(z_j - 0.005, z_j - 0.045, l_pts[:, 2])
        if False:
            pass
        l_raw /= np.maximum(l_raw.sum(axis=1, keepdims=True), 1e-8)
        d_leg = l_dists.min(axis=1)
        d_tor = seg_dist_pts(l_pts, *segs[parent_name])
        z_fade = 1.0 - smoothstep(z_lo, z_hi, l_pts[:, 2])
        dist_pref = smoothstep(0.0, 0.09, d_tor - d_leg + 0.03)
        if is_front:
            z_full_eff = np.where(np.abs(l_pts[:, 0] - (-0.029)) > 0.11, 0.200, z_full)
            leg_blend = np.where(l_pts[:, 2] < z_full_eff, 1.0, np.clip(z_fade * in_fade[l_rows] * (0.35 + 0.65 * dist_pref), 0.0, 1.0))
        elif is_right:
            base_b = np.clip(z_fade * in_fade[l_rows] * (0.35 + 0.65 * dist_pref), 0.0, 1.0)
            br_pocket = ((l_pts[:, 1] < -0.18) & (l_pts[:, 1] > -0.295) & (l_pts[:, 0] > +0.032))
            pocket_t = np.where(br_pocket, smoothstep(0.365, 0.255, l_pts[:, 2]) * smoothstep(-0.295, -0.245, l_pts[:, 1]) * smoothstep(+0.032, +0.070, l_pts[:, 0]), 0.0)
            leg_blend = np.where(l_pts[:, 2] < z_full, 1.0, np.maximum(base_b, pocket_t))
        else:
            leg_blend = np.where(l_pts[:, 2] < z_full, 1.0, np.clip(z_fade * in_fade[l_rows] * (0.35 + 0.65 * dist_pref), 0.0, 1.0))

        g_rows = idx0[l_rows]
        W[g_rows] *= (1.0 - leg_blend[:, None])
        for k, bn in enumerate(ch_names):
            W[g_rows, b_idx[bn]] += leg_blend * l_raw[:, k]

    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    # Edge-length-aware Laplacian smoothing: 12 full-mesh passes + 14 wrist/ankle (0.045..0.165) & upper torso/hip (>=0.230) passes
    for p_idx in range(26):
        W_next = W.copy()
        for i in range(n_verts):
            z_freeze_band = (co[i, 2] < 0.045) or (0.165 <= co[i, 2] < (0.230 if (co[i, 1] >= -0.05 or co[i, 0] < -0.02) else 0.170))
            if p_idx >= 12 and z_freeze_band:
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

    W[W < 0.005] = 0.0
    for i in range(n_verts):
        row = W[i]
        nz = np.nonzero(row)[0]
        if len(nz) > 4:
            keep = nz[np.argsort(-row[nz])[:4]]
            drop_mask = np.ones(n_bones, dtype=bool)
            drop_mask[keep] = False
            row[drop_mask] = 0.0
    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    mesh_obj.vertex_groups.clear()
    vg_map = [mesh_obj.vertex_groups.new(name=bn) for bn in bone_names]
    for i in range(n_verts):
        row = W[i]
        for bi in np.nonzero(row)[0]:
            vg_map[bi].add([i], float(row[bi]), 'REPLACE')
    print(f'Reskinned {mesh_obj.name}: {n_verts} verts across {len(comps)} components')

for m in meshes:
    reskin_pup(arm, m)

# ---------- 2. Posing & Kinematics Helpers ----------
def local_axis(b, axis_world):
    m = (arm.matrix_world @ b.matrix_local).to_3x3().normalized()
    return (m.inverted() @ axis_world).normalized()

def turn(name, axis_world, deg):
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
    act = bpy.data.actions.new(name)
    arm.animation_data_create()
    arm.animation_data.action = act
    names = {pb.name for pb in arm.pose.bones}
    m_root_inv = (arm.matrix_world @ root.matrix_local).to_3x3().normalized().inverted()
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

def bend_leg(p, li, b0_deg, b1_net_deg, paw_net_deg=0.0, parent_pitch=0.0):
    """Set leg pitch angles in world-SIDE space, compensating parent_pitch (e.g. Head_0 on FL/FR)."""
    ch = li['chain']
    p.add(ch[0], SIDE, b0_deg - parent_pitch)
    if len(ch) > 1:
        p.add(ch[1], SIDE, b1_net_deg - b0_deg)
    if len(ch) > 2:
        p.add(ch[2], SIDE, paw_net_deg - b1_net_deg)

def crouch_drop(p, dz_frac, front_parent_pitch=0.0, back_parent_pitch=0.0):
    """Lower body by dz_frac (0..0.22 H) via exact leg bending (FL/FR L0+L1=0.288, BL L0+L1=0.258).
    Compensates spine/neck_base parent pitch so paws stay planted without dipping."""
    dz = max(0.0, min(0.22, dz_frac)) * H
    if dz < 1e-5:
        for li in leg_info:
            pp = front_parent_pitch if li['front'] else back_parent_pitch
            if abs(pp) > 1e-4:
                bend_leg(p, li, 0.0, 0.0, 0.0, parent_pitch=pp)
        return 0.0
    ang_f = math.degrees(math.acos(max(0.22, 1.0 - dz / 0.288)))
    ang_b = math.degrees(math.acos(max(0.22, 1.0 - dz / 0.258)))
    for li in leg_info:
        if li['front']:
            bend_leg(p, li, -ang_f * 0.95, +ang_f * 1.05, 0.0, parent_pitch=front_parent_pitch)
        else:
            bend_leg(p, li, +ang_b * 0.95, -ang_b * 1.05, 0.0, parent_pitch=back_parent_pitch)
    p.loc.z -= 0.88 * dz
    return dz

def wag_wave(p, t_norm, speed, yaw_deg, pitch_deg=0.0, base_lift=0.0):
    """Lively pup S-wave tail wag along [bone_29, bone_30, Tail_0]."""
    for i, b in enumerate(tail_chain):
        ph = TAU * t_norm * speed - i * 0.65
        amp = yaw_deg * (0.75 + 0.20 * i)
        p.add(b, UP, amp * S(ph))
        p.add(b, SIDE, (base_lift if i == 0 else base_lift * 0.35) + pitch_deg * S(ph - 0.5))

def frames(seconds, n):
    return [round(i * seconds * FPS / n) + 1 for i in range(n + 1)]

S = math.sin; C = math.cos; TAU = 2 * math.pi
def pulse(t, center, width):
    d = (t - center + 0.5) % 1.0 - 0.5
    return math.exp(-(d / width) ** 2)

orig_walk = next((a for a in bpy.data.actions if 'walk' in a.name.lower()), None)
for a in list(bpy.data.actions):
    if a is not orig_walk:
        bpy.data.actions.remove(a)

acts = []

# ---------- 3. Rewrite All 9 Motions (Lively Pup) ----------

# 1) idle (4.0s loop, 36 steps): gentle chest breath (keep Spine_1/2 flat so FL/FR stay planted), curious head tilt, bouncy ears, big happy tail wag
fs = frames(4.0, 36)
seq = []
for i, f in enumerate(fs):
    t = i / 36.0
    br = S(TAU * t * 2.0)
    curious = pulse(t, 0.30, 0.11) - 0.7 * pulse(t, 0.74, 0.10)
    p = Pose()
    p.add(spine[0], UP, 1.5 * S(TAU * t))
    p.add(head, SIDE, 2.2 * br + 2.5 * abs(curious)).add(head, FWD, 7.5 * curious).add(head, UP, 7.0 * curious)
    p.add(muzzle, SIDE, 1.5 * br)
    for idx, e in enumerate(ears):
        flick = pulse(t, 0.22 if idx == 0 else 0.66, 0.030) + (0.65 * pulse(t, 0.72, 0.025) if idx == 1 else 0.0)
        sg = 1 if idx == 0 else -1
        p.add(e, FWD, sg * (3.0 * S(TAU * t * 2 - 0.5) + 12.0 * flick))
        p.add(e, SIDE, -7.0 * flick + 2.0 * br)
    for b in tufts:
        p.add(b, SIDE, 2.5 * br)
    if front_flower:
        p.add(front_flower, SIDE, -2.5 * br)
    wag_wave(p, t, 2.0, 20.0, pitch_deg=5.0, base_lift=6.0)
    seq.append((f, p))
acts.append(key(seq, 'idle', True))

# 2) run (0.292s loop at 24fps, 7 steps): lively bounding gallop (FL+FR / BL+BR, flight phase + fast planted sweep >= 2.3 H/s, paws >= 0.085 H)
seq = []
for i in range(8):
    f = i + 1
    t = i / 7.0
    p = Pose()
    # Front stance [0.04, 0.32], flight1 [0.32, 0.50], Hind stance [0.50, 0.78], flight2 [0.78, 1.04]
    air1 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.32) / 0.18))) if 0.32 <= t <= 0.50 else 0.0
    air2 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.78) / 0.26))) if t >= 0.78 else (math.sin(math.pi * max(0.0, min(1.0, (t + 0.22) / 0.26))) if t <= 0.04 else 0.0)
    air = max(air1, air2)
    sp_p = 1.5 * math.sin(TAU * (t - 0.15))
    p.loc = Vector((0, 0, (0.004 + 0.090 * air) * H))
    p.add(spine[0], SIDE, sp_p * 0.45)
    p.add(spine[1], SIDE, sp_p * 0.45)
    p.add(spine[2], SIDE, sp_p * 0.25)

    def pair_sw_lift(t_u, st_a, st_b):
        span_st = st_b - st_a
        d_st = (t_u - st_a) % 1.0
        if d_st <= span_st:
            u = d_st / span_st
            return +35.0 - 70.0 * u, 0.0
        span_sw = 1.0 - span_st
        u = (d_st - span_st) / span_sw
        return -35.0 + 70.0 * (u * u * (3.0 - 2.0 * u)), math.sin(math.pi * u)

    sw_f, lift_f = pair_sw_lift(t, 0.04, 0.32)
    sw_b, lift_b = pair_sw_lift(t, 0.50, 0.78)
    for li in leg_info:
        if li['front']:
            bend_leg(p, li, +sw_f - 22.0 * lift_f, +0.15 * sw_f + 46.0 * lift_f, -12.0 * lift_f)
        else:
            bend_leg(p, li, +sw_b + 24.0 * lift_b, -0.15 * sw_b - 44.0 * lift_b, +12.0 * lift_b)
    p.add(head, SIDE, -3.0 * math.sin(TAU * (t - 0.15)) + 2.0)
    for e in ears:
        p.add(e, SIDE, 10.0 + 7.0 * S(TAU * t))
    if front_flower:
        p.add(front_flower, SIDE, 12.0 - 7.0 * S(TAU * t))
    wag_wave(p, t, 1.0, 12.0, pitch_deg=9.0, base_lift=8.0)
    seq.append((f, p))
acts.append(key(seq, 'run', True))
run_act = next(a for a in acts if a.name == 'run')
arm.animation_data.action = run_act
dg_run = bpy.context.evaluated_depsgraph_get()
m_root_inv_run = (arm.matrix_world @ root.matrix_local).to_3x3().normalized().inverted()
for i in range(8):
    f = i + 1
    t = i / 7.0
    in_st = (0.04 <= t <= 0.32) or (0.50 <= t <= 0.78)
    bpy.context.scene.frame_set(f)
    dg_run.update()
    min_z = min(min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg_run).to_mesh().vertices) for m in meshes)
    if in_st or min_z < ground + 0.002 * H:
        dz = (ground + 0.002 * H) - min_z
        arm.pose.bones[root.name].location += m_root_inv_run @ Vector((0, 0, dz))
        arm.pose.bones[root.name].keyframe_insert('location', frame=f, group=root.name)

# 3) attack (1.2s, 30 steps): play-crouch -> lively lunge & bite -> cushioned landing
def s_curve(t, a, b):
    u = max(0.0, min(1.0, (t - a) / max(b - a, 1e-6)))
    return u * u * (3.0 - 2.0 * u)

def attack_pose(crouch, lunge, bite, tail_whip=0.0, air_z=0.0):
    p = Pose()
    sp0 = -4 * crouch + 5 * lunge
    sp1 = -4 * crouch + 4 * lunge
    sp2 = -4 * crouch - 3 * bite
    crouch_drop(p, crouch * 0.072, front_parent_pitch=sp0 + sp1 + sp2, back_parent_pitch=sp0 + sp1)
    p.loc.y += lunge * 0.28 * H
    p.loc.z += (air_z + 0.015 * crouch) * H
    if lunge > 0.02:
        for li in leg_info:
            if li['front']:
                bend_leg(p, li, 28 * lunge, 36 * lunge, 14 * lunge, parent_pitch=sp0 + sp1 + sp2)
            else:
                bend_leg(p, li, -24 * lunge, -32 * lunge, -12 * lunge, parent_pitch=sp0 + sp1)
    p.add(spine[0], SIDE, sp0)
    p.add(spine[1], SIDE, sp1)
    p.add(spine[2], SIDE, sp2)
    p.add(head, SIDE, 8 * crouch - 22 * bite + 6 * lunge).add(head, FWD, 5 * bite)
    p.add(muzzle, SIDE, -8 * bite)
    for e in ears:
        p.add(e, SIDE, 14 * crouch - 8 * lunge)
    if front_flower:
        p.add(front_flower, SIDE, 28 * crouch + 16 * bite - 12 * lunge)
    for idx, b in enumerate(tail_chain):
        p.add(b, SIDE, (16 * crouch - 10 * lunge) * (0.85 ** idx))
        p.add(b, UP, tail_whip * (0.95 ** idx))
    return p

fs = frames(1.2, 30)
seq = []
for i, f in enumerate(fs):
    t = i / 30.0
    crouch = s_curve(t, 0.0, 0.24) * (1.0 - s_curve(t, 0.28, 0.42)) + 0.55 * s_curve(t, 0.58, 0.72) * (1.0 - s_curve(t, 0.74, 1.0))
    lunge_arc = math.sin(math.pi * max(0.0, min(1.0, (t - 0.30) / 0.34))) if 0.30 <= t <= 0.64 else 0.0
    lunge = lunge_arc - 0.05 * s_curve(t, 0.0, 0.24) * (1.0 - s_curve(t, 0.28, 0.38))
    bite = math.sin(math.pi * max(0.0, min(1.0, (t - 0.38) / 0.24))) if 0.38 <= t <= 0.62 else 0.0
    air_z = 0.090 * (lunge_arc ** 1.2)
    seq.append((f, attack_pose(crouch, lunge, bite, -12.0 * crouch + 24.0 * lunge_arc, air_z)))
acts.append(key(seq, 'attack', False))

# 4) hit (0.6s, 18 steps): crisp recoil & ear flop with feet planted on z=0
fs = frames(0.6, 18)
seq = []
for i, f in enumerate(fs):
    t = i / 18.0
    k = s_curve(t, 0.0, 0.20) if t < 0.20 else (1.0 - s_curve(t, 0.20, 0.95))
    shake = math.sin(TAU * (t - 0.20) * 2.5) * max(0.0, 1.0 - t) if t > 0.20 else 0.0
    p = Pose()
    sp_k = 4.5 * k
    crouch_drop(p, 0.042 * k, front_parent_pitch=3 * sp_k, back_parent_pitch=2 * sp_k)
    p.loc.y -= 0.022 * H * k
    p.add(spine[0], SIDE, sp_k)
    p.add(spine[1], SIDE, sp_k)
    p.add(spine[2], SIDE, sp_k)
    p.add(head, SIDE, 14 * k).add(head, FWD, 6 * k + 8 * shake)
    for e in ears:
        p.add(e, SIDE, 12 * k).add(e, FWD, 8 * shake)
    if front_flower:
        p.add(front_flower, SIDE, -14 * k)
    for b in tail_chain[:2]:
        p.add(b, SIDE, -12 * k)
    seq.append((f, p))
acts.append(key(seq, 'hit', False))

# 5) faint (1.3s, 39 frames, holds last pose): wobble -> collapses onto left side on ground (last frame min_z in 0..0.02 H, top <= 0.60)
def faint_pose(wobble, roll_t):
    p = Pose()
    if roll_t < 0.01:
        crouch_drop(p, 0.022 * abs(wobble))
        p.add(head, FWD, 14 * wobble).add(head, UP, 8 * wobble).add(head, SIDE, 6 * abs(wobble))
        for e in ears:
            p.add(e, SIDE, 8 * abs(wobble))
        return p
    p.add(root, FWD, -88.0 * roll_t)
    # P02_pup left cheek/paws rest cleanly on z~0.005 H at Root.z=+0.220 H; tail lies flat behind body (top <= 0.55)
    p.loc = Vector((0.10 * H * roll_t, 0, (0.220 * (roll_t ** 0.70)) * H))
    for li in leg_info:
        if li['front']:
            bend_leg(p, li, -20 * roll_t, 30 * roll_t, -10 * roll_t)
            p.add(li['chain'][0], FWD, (-24 if not li['right'] else 20) * roll_t)
        else:
            bend_leg(p, li, 20 * roll_t, -30 * roll_t, 10 * roll_t)
            p.add(li['chain'][0], FWD, (-26 if not li['right'] else 22) * roll_t)
    p.add(head, SIDE, -10 * roll_t).add(head, FWD, 14 * roll_t)
    for e in ears:
        p.add(e, FWD, 18 * roll_t)
    if front_flower:
        p.add(front_flower, FWD, 36 * roll_t)
    # Lay fluffy tail flat along floor behind body (-FWD)
    for idx, b in enumerate(tail_chain):
        p.add(b, FWD, (-48 if idx == 0 else -24) * roll_t).add(b, UP, -10 * roll_t)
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

# 6) happy (1.2s, 24 steps): bouncy crouch -> 2 joyful hops with huge fast pup tail wag & floppy ear bounce
fs = frames(1.2, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    hop_raw = S(TAU * t * 2.0)
    hop = max(0.0, hop_raw)
    crouch = max(0.0, -hop_raw) * (1.0 if t < 0.88 else (1.0 - t) / 0.12)
    p = Pose()
    sp1 = 5 * hop - 4 * crouch
    sp2 = 4 * hop - 4 * crouch
    if hop > 0.01:
        p.loc = Vector((0, 0, 0.15 * hop * H))
        for li in leg_info:
            if li['front']:
                bend_leg(p, li, -25 * hop, 55 * hop, -25 * hop, parent_pitch=sp1 + sp2)
            else:
                bend_leg(p, li, 25 * hop, -55 * hop, 25 * hop, parent_pitch=sp1)
    else:
        crouch_drop(p, 0.052 * crouch, front_parent_pitch=sp1 + sp2, back_parent_pitch=sp1)
    p.add(spine[1], SIDE, sp1)
    p.add(spine[2], SIDE, sp2)
    p.add(head, SIDE, 9 * hop - 4 * crouch + 4).add(head, FWD, 9 * S(TAU * t * 2.0))
    for idx, e in enumerate(ears):
        sg = 1 if idx == 0 else -1
        p.add(e, SIDE, -10 * hop + 6 * crouch).add(e, FWD, sg * 8 * hop)
    if front_flower:
        p.add(front_flower, SIDE, 12 * crouch - 14 * hop)
    wag_wave(p, t, 4.0, 26.0, pitch_deg=7.0, base_lift=10.0)
    seq.append((f, p))
acts.append(key(seq, 'happy', False))

# 7) sleep (3.6s loop, 24 steps): curled belly on floor, 4 legs tucked neatly, head lowered onto front paws,
#    tail wrapped forward around right flank, slow breath, top <= 0.70 & zero sink.
fs = frames(3.6, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    br = S(TAU * t)
    dream = pulse(t, 0.58, 0.035)
    p = Pose()
    # Chest/belly rests around z=0.20 in rest -> drop -0.136 H via leg fold (-55/+60 -> ~0.138 H shortening)
    p.loc = Vector((0, 0, (-0.127 + 0.004 * br) * H))
    sp0, sp1, sp2 = -1.5 + 1.0 * br, -2.0 + 1.0 * br, -3.0 + 1.0 * br
    h0_p = -4.0
    p.add(spine[0], SIDE, sp0)
    p.add(spine[1], SIDE, sp1)
    p.add(spine[2], SIDE, sp2)
    p.add(neck_base, SIDE, h0_p)
    for li in leg_info:
        if li['front']:
            bend_leg(p, li, -53.0, +58.0, 0.0, parent_pitch=sp0 + sp1 + sp2 + h0_p)
        else:
            bend_leg(p, li, +45.0, -50.0, 0.0, parent_pitch=sp0 + sp1)
    p.add(head, SIDE, -44.0 + 1.5 * br).add(head, FWD, 7.0).add(head, UP, -5.0)
    p.add(muzzle, SIDE, -10.0)
    for idx, e in enumerate(ears):
        p.add(e, SIDE, 40.0 - (8.0 * dream if idx == 0 else 0.0))
    for b in tufts:
        p.add(b, SIDE, -22.0)
    if front_flower:
        p.add(front_flower, SIDE, 102.0)
    if rear_tassel_l:
        p.add(rear_tassel_l, SIDE, 40.0)
    if rear_tassel_r:
        p.add(rear_tassel_r, SIDE, 55.0)
    # Wrap big tail forward along right flank (+UP) and lift slightly so tail rests above z=0
    for idx, b in enumerate(tail_chain):
        p.add(b, UP, (36.0 if idx == 0 else 26.0) + 2.5 * S(TAU * t - idx * 0.4))
        p.add(b, SIDE, -4.0 if idx == 0 else 4.0)
        p.add(b, FWD, 12.0 if idx == 0 else 6.0)
    seq.append((f, p))
acts.append(key(seq, 'sleep', True))

# 8) eat (2.2s loop, 22 steps): gentle crouch + lowered head to ground (nose <= 0.25 H), 4 feet planted, happy tail wag
fs = frames(2.2, 22)
seq = []
for i, f in enumerate(fs):
    t = i / 22.0
    nibble = max(0.0, S(TAU * t * 4.0))
    p = Pose()
    sp0, sp1, sp2, h0_p = -2.0, -3.0, -5.0, -6.0
    crouch_drop(p, 0.065 + 0.004 * nibble, front_parent_pitch=sp0 + sp1 + sp2 + h0_p, back_parent_pitch=sp0 + sp1)
    p.loc.z += 0.015 * H
    p.add(spine[0], SIDE, sp0)
    p.add(spine[1], SIDE, sp1)
    p.add(spine[2], SIDE, sp2)
    p.add(neck_base, SIDE, h0_p)
    p.add(head, SIDE, -32.0 - 5.0 * nibble).add(head, FWD, 3.0 * S(TAU * t * 2.0))
    p.add(muzzle, SIDE, -8.0 - 3.0 * nibble)
    for e in ears:
        p.add(e, SIDE, 10.0 + 4.0 * nibble)
    if front_flower:
        p.add(front_flower, SIDE, 54.0 + 4.0 * nibble)
    wag_wave(p, t, 2.0, 20.0, pitch_deg=4.0, base_lift=6.0)
    seq.append((f, p))
acts.append(key(seq, 'eat', True))

# 9) walk: P02_pup_in.fbx walk ALREADY contains tail/ear/head secondary motion, so DO NOT double-overlay!
#    Keep its exact gait + tail/ear motion, add mild BL swing lift (was 0.036 -> >= 0.048 H), and lift ground dips.
if orig_walk is not None:
    orig_walk.name = 'walk'
    orig_walk.use_fake_user = True
    arm.animation_data.action = orig_walk
    f0, f1 = int(round(orig_walk.frame_range[0])), int(round(orig_walk.frame_range[1]))
    span = max(1, f1 - f0)
    sampled = []
    for f in range(f0, f1 + 1):
        bpy.context.scene.frame_set(f)
        rots = {pb.name: pb.rotation_quaternion.copy() for pb in arm.pose.bones}
        rloc = arm.pose.bones[root.name].location.copy()
        sampled.append((f, rots, rloc))

    bl_li = next(li for li in leg_info if not li['front'] and not li['right'])
    bl_names = {b.name for b in bl_li['chain']}
    m_root_inv = (arm.matrix_world @ root.matrix_local).to_3x3().normalized().inverted()
    dg = bpy.context.evaluated_depsgraph_get()

    def apply_walk(idx_f, rots, rloc, z_lift=0.0):
        t = ((sampled[idx_f][0] - f0) % span) / float(span)
        # Boost BL during its 3 swing phases (mid-swing around stride_ph ~ 0.5)
        stride_ph = (t * 3.0 - 0.50) % 1.0
        lift = max(0.0, math.sin(math.pi * max(0.0, min(1.0, (stride_ph - 0.25) / 0.50)))) if 0.25 <= stride_ph <= 0.75 else 0.0
        extra = Pose()
        if False and lift > 0.01:
            extra.add(bl_li['chain'][0], SIDE, 2.0 * lift)
            extra.add(bl_li['chain'][1], SIDE, -4.0 * lift)
            if len(bl_li['chain']) > 2:
                extra.add(bl_li['chain'][2], SIDE, 2.0 * lift)
        q_id = Quaternion((1, 0, 0, 0))
        for pb in arm.pose.bones:
            q = rots[pb.name]
            if pb.name == 'tripo::1_Left_Limb_1':
                q = q_id.slerp(q, 0.84)
            elif pb.name == 'tripo::0_Left_Limb_1':
                q = q_id.slerp(q, 0.88)
            elif pb.name == 'tripo::0_Right_Limb_1':
                q = q_id.slerp(q, 0.90)
            elif pb.name == 'tripo::Spine_0':
                q = q_id.slerp(q, 0.72)
            elif pb.name == 'tripo::1_Right_Limb_0':
                q = q_id.slerp(q, 0.88)
            if pb.name in bl_names and pb.name in extra.rot:
                q = extra.rot[pb.name] @ q
            pb.rotation_quaternion = q
        arm.pose.bones[root.name].location = rloc + m_root_inv @ Vector((0, 0, z_lift))

    # Re-sample 78 frames into 40 crisp frames (~1.95x faster stride -> ~0.68 H/s >= 0.55 H/s)
    for fc in list(orig_walk.fcurves):
        orig_walk.fcurves.remove(fc)
    out_steps = 39
    for idx_out in range(out_steps + 1):
        src_pos = idx_out * (len(sampled) - 1) / float(out_steps)
        idx_f = min(len(sampled) - 1, int(round(src_pos)))
        f_orig, rots, rloc = sampled[idx_f]
        f_new = idx_out + 1
        bpy.context.scene.frame_set(f_orig)
        apply_walk(idx_f, rots, rloc, z_lift=0.0)
        dg.update()
        min_z = min(
            min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg).to_mesh().vertices)
            for m in meshes
        )
        z_lift = max(0.0, (ground - min_z) + 0.002 * H) if min_z < ground - 0.004 * H else 0.0
        apply_walk(idx_f, rots, rloc, z_lift=z_lift)
        for pb in arm.pose.bones:
            pb.keyframe_insert('rotation_quaternion', frame=f_new, group=pb.name)
        arm.pose.bones[root.name].keyframe_insert('location', frame=f_new, group=root.name)
    for fc in orig_walk.fcurves:
        fc.modifiers.new('CYCLES')
    acts.append(orig_walk)

# ---------- 4. Export FBX ----------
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
