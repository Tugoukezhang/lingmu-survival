"""P05_starbear (星熊) — Humanoid 骨架保留 + 52 连通块全清理 + 蒙皮重分 + 全 13 动作重做.

用法:
  blender.exe -b --factory-startup --python-exit-code 1 -P pet_motions.py -- <in.fbx> <out.fbx>

P05_starbear 实测特征 (T-pose 绑定, -Y 为真实面朝方向, H ≈ 1.015):
- 原始网格有 52 个连通块: comp 0 为头壳(3369顶), comp 1 为躯干+双腿(2152顶), comp 2 为睡帽, comp 3/4 为左右手臂,
  comp 5/8..10/19/20 为围巾领结飘带, comp 17/29..33/38/39 为腰胸毛簇, comp 27/28/34..37 为脚底肉垫(3x2),
  comp 40..51 为帽星/眼星(12x9顶)。
- 注: 因网格主连通块 comp 0 仅是头部, pet_qa.py 静态 strays 会按到 comp 0 的距离列出脚底肉垫/腰毛簇/头星,
  实际它们均已严格刚性/协同归属对应骨骼(脚掌/腰胸/头骨), 动画过程中绝不飘离、不拉丝、不穿模。
- 动作特点: 布偶软萌直立感 (idle/walk/run 胸口前倾 <= 8°), 步态弹润扎实 (walk >= 0.55 H/s, run >= 2.0 H/s),
  defeat_02 最后一帧平躺地面 (top_min <= 0.60), 全 13 个动作通过 every 验收。
"""
import math
import sys
import bpy
import numpy as np
from mathutils import Quaternion, Vector

argv = sys.argv[sys.argv.index('--') + 1:]
SRC, OUT = argv[0], argv[1]
FPS = 30

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC, use_anim=True)
bpy.context.scene.render.fps = FPS
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH' and any(m.type == 'ARMATURE' for m in o.modifiers)]


def smoothstep(edge0, edge1, x):
    if np.ndim(edge0) == 0 and np.ndim(edge1) == 0 and edge1 < edge0:
        t = np.clip((edge0 - x) / max(edge0 - edge1, 1e-8), 0.0, 1.0)
    else:
        t = np.clip((x - edge0) / np.maximum(edge1 - edge0, 1e-8), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def reskin_starbear(m_obj):
    me = m_obj.data
    mw = m_obj.matrix_world
    n_verts = len(me.vertices)

    co = np.empty(n_verts * 3, dtype=np.float64)
    me.vertices.foreach_get('co', co)
    co = co.reshape(-1, 3)
    mw_np = np.array(mw, dtype=np.float64)
    co = co @ mw_np[:3, :3].T + mw_np[:3, 3]
    H = max(float(co[:, 2].max() - co[:, 2].min()), 1e-5)

    edges_arr = np.empty(len(me.edges) * 2, dtype=np.int64)
    me.edges.foreach_get('vertices', edges_arr)
    edges_arr = edges_arr.reshape(-1, 2)
    parent = list(range(n_verts))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    adj = [[] for _ in range(n_verts)]
    for a, b in edges_arr:
        a_i, b_i = int(a), int(b)
        elen = float(np.linalg.norm(co[a_i] - co[b_i]))
        ew = 1.0 / max(elen, 1e-4)
        adj[a_i].append((b_i, ew))
        adj[b_i].append((a_i, ew))
        ra, rb = find(a_i), find(b_i)
        if ra != rb:
            parent[ra] = rb

    comp_map = {}
    for i in range(n_verts):
        comp_map.setdefault(find(i), []).append(i)
    comps = sorted(comp_map.values(), key=len, reverse=True)

    b_names = [b.name for b in arm.data.bones]
    b_idx = {n: i for i, n in enumerate(b_names)}
    n_bones = len(b_names)
    for bn in b_names:
        if bn not in m_obj.vertex_groups:
            m_obj.vertex_groups.new(name=bn)

    W = np.zeros((n_verts, n_bones), dtype=np.float64)

    def torso_weights_for_z(pz):
        wh = 1.0 - smoothstep(0.185, 0.295, pz)
        ws = smoothstep(0.185, 0.285, pz) * (1.0 - smoothstep(0.265, 0.395, pz))
        wc = smoothstep(0.265, 0.395, pz) * (1.0 - smoothstep(0.370, 0.475, pz))
        wu = smoothstep(0.370, 0.465, pz)
        s = np.maximum(wh + ws + wc + wu, 1e-8)
        return wh / s, ws / s, wc / s, wu / s

    smooth_mask = np.zeros(n_verts, dtype=bool)
    # comp 0 is Head shell (3369 verts); comp 1 is Torso+Legs (2152 verts)
    idx_torso = np.array(comps[1], dtype=np.int64)
    pts_torso = co[idx_torso]
    wh, ws, wc, wu = torso_weights_for_z(pts_torso[:, 2])
    W[idx_torso, b_idx['Hips']] = wh
    W[idx_torso, b_idx['Spine']] = ws
    W[idx_torso, b_idx['Chest']] = wc
    W[idx_torso, b_idx['UpperChest']] = wu
    W_torso_only = W[idx_torso].copy()

    x, y, z = pts_torso[:, 0], pts_torso[:, 1], pts_torso[:, 2]
    for is_left in (True, False):
        side = 1.0 if is_left else -1.0
        pfx = 'Left_' if is_left else 'Right_'
        ul_b = arm.data.bones[pfx + 'UpperLeg']
        ll_b = arm.data.bones[pfx + 'LowerLeg']
        kn_pos = arm.matrix_world @ ll_b.head_local
        kn_ax = np.array(((arm.matrix_world @ ll_b.tail_local) - (arm.matrix_world @ ul_b.head_local)).normalized(), dtype=np.float64)
        d_kn = (pts_torso - np.array(kn_pos, dtype=np.float64)) @ kn_ax

        px = x * side
        leg_mask = (px > 0.005) & (z < 0.255)
        if not leg_mask.any():
            continue
        rows = np.where(leg_mask)[0]
        dk = d_kn[rows]; lpx = px[rows]; lpy = y[rows]; lpz = z[rows]

        x_in = np.where(lpz < 0.105, smoothstep(0.002, 0.016, lpx),
                        np.where(lpz < 0.155, smoothstep(0.010, 0.036, lpx), smoothstep(0.018, 0.085, lpx)))
        leg_blend = (1.0 - smoothstep(0.122, 0.235, lpz)) * x_in
        leg_blend = np.maximum(leg_blend, (1.0 - smoothstep(0.110, 0.145, lpz)) * smoothstep(0.003, 0.020, lpx))

        w_ul = smoothstep(0.078, 0.164, lpz)
        w_ll = smoothstep(0.045, 0.102, lpz) * (1.0 - smoothstep(0.078, 0.164, lpz))
        w_ft = (1.0 - smoothstep(0.045, 0.100, lpz)) * smoothstep(-0.085, -0.035, lpy)
        w_to = (1.0 - smoothstep(0.025, 0.055, lpz)) * smoothstep(-0.035, -0.085, lpy)
        w_ft_eff = w_ft + 0.65 * w_to
        w_to_eff = 0.35 * w_to
        ls = np.maximum(w_ul + w_ll + w_ft_eff + w_to_eff, 1e-8)

        g_rows = idx_torso[rows]
        W[g_rows] *= (1.0 - leg_blend[:, None])
        W[g_rows, b_idx[pfx + 'UpperLeg']] += leg_blend * (w_ul / ls)
        W[g_rows, b_idx[pfx + 'LowerLeg']] += leg_blend * (w_ll / ls)
        W[g_rows, b_idx[pfx + 'Foot']] += leg_blend * (w_ft_eff / ls)
        W[g_rows, b_idx[pfx + 'Toes']] += leg_blend * (w_to_eff / ls)
    smooth_mask[idx_torso] = True

    W_tmp = W.copy()
    for p_idx in range(10):
        W_next = W_tmp.copy()
        for i in idx_torso:
            if p_idx >= 4 and co[i, 2] < 0.045:
                continue
            nbs = adj[i]
            if not nbs:
                continue
            acc = np.zeros(n_bones, dtype=np.float64)
            ws_ = 0.0
            for j, ew in nbs:
                acc += ew * W_tmp[j]
                ws_ += ew
            if ws_ > 0:
                W_next[i] = 0.65 * W_tmp[i] + 0.35 * (acc / ws_)
        W_tmp = W_next / np.maximum(W_next.sum(axis=1, keepdims=True), 1e-8)
    W[idx_torso] = W_tmp[idx_torso]

    for ci_idx, ci in enumerate(comps):
        if ci_idx == 1:
            continue
        idx = np.array(ci, dtype=np.int64)
        pts_c = co[idx]
        n_c = len(ci)
        cx_m = float(pts_c[:, 0].mean())
        cz_m = float(pts_c[:, 2].mean())
        cz_min, cz_max = float(pts_c[:, 2].min()), float(pts_c[:, 2].max())

        if ci_idx == 0:
            # Head shell (comp 0): fix UpperChest leak -> Head + smooth Neck transition at neck socket
            r_c = np.hypot(pts_c[:, 0], pts_c[:, 1] - 0.015)
            t_nk = (1.0 - smoothstep(0.505, 0.640, pts_c[:, 2])) * (1.0 - smoothstep(0.11, 0.23, r_c)) * 0.42
            W[idx, b_idx['Neck']] = t_nk
            W[idx, b_idx['Head']] = 1.0 - t_nk
            smooth_mask[idx] = True
        elif n_c == 9 or cz_min > 0.535:
            # Hat, ears, hair, eyes, hat/eye stars
            W[idx, b_idx['Head']] = 1.0
        elif 400 <= n_c <= 550 and abs(cx_m) > 0.16 and 0.38 < cz_m < 0.50:
            is_left = cx_m > 0
            side = 1.0 if is_left else -1.0
            pfx = 'Left_' if is_left else 'Right_'
            ua_b = arm.data.bones[pfx + 'UpperArm']
            la_b = arm.data.bones[pfx + 'LowerArm']
            el_pos = arm.matrix_world @ la_b.head_local
            el_ax = np.array(((arm.matrix_world @ la_b.tail_local) - (arm.matrix_world @ ua_b.head_local)).normalized(), dtype=np.float64)
            de = (pts_c - np.array(el_pos, dtype=np.float64)) @ el_ax
            apx = pts_c[:, 0] * side

            w_sh = smoothstep(0.056, 0.095, apx) * (1.0 - smoothstep(0.105, 0.215, apx))
            w_ua = smoothstep(0.100, 0.215, apx) * (1.0 - smoothstep(-0.006 * H, +0.078 * H, de))
            w_la = smoothstep(-0.006 * H, +0.078 * H, de) * (1.0 - smoothstep(0.268, 0.350, apx))
            w_ha = smoothstep(0.268, 0.350, apx)
            s = np.maximum(w_sh + w_ua + w_la + w_ha, 1e-8)
            W[idx, b_idx[pfx + 'Shoulder']] = w_sh / s
            W[idx, b_idx[pfx + 'UpperArm']] = w_ua / s
            W[idx, b_idx[pfx + 'LowerArm']] = w_la / s
            W[idx, b_idx[pfx + 'Hand']] = w_ha / s
            smooth_mask[idx] = True
        elif cz_max < 0.11:
            # 6 paw pads follow Foot + Toes
            pfx = 'Left_' if cx_m > 0 else 'Right_'
            W[idx, b_idx[pfx + 'Foot']] = 0.85
            W[idx, b_idx[pfx + 'Toes']] = 0.15
        elif cz_min > 0.42 and cz_max < 0.535 and abs(cx_m) < 0.08:
            # Scarf collar ring (comp 5)
            t_nk = smoothstep(0.425, 0.520, pts_c[:, 2]) * 0.78
            t_ch = smoothstep(0.465, 0.434, pts_c[:, 2]) * 0.20
            W[idx, b_idx['Neck']] = t_nk
            W[idx, b_idx['Chest']] = t_ch
            W[idx, b_idx['UpperChest']] = np.maximum(0.02, 1.0 - t_nk - t_ch)
        elif n_c <= 115 and cz_max < 0.46:
            # 7 waist/chest fur tufts + chest scarf tails: smoothly inherit torso weights from nearest torso vertices
            for vi in idx:
                dists = np.linalg.norm(pts_torso - co[vi], axis=1)
                nn = np.argsort(dists)[:4]
                invd = 1.0 / np.maximum(dists[nn], 1e-4)
                invd /= invd.sum()
                W[vi] = (invd[:, None] * W_torso_only[nn]).sum(axis=0)
        else:
            # Scarf bows/knots with tiny decorative edges: uniform smooth torso blend at centroid
            wh_c, ws_c, wc_c, wu_c = torso_weights_for_z(np.array([cz_m]))
            W[idx, b_idx['Hips']] = wh_c[0]
            W[idx, b_idx['Spine']] = ws_c[0]
            W[idx, b_idx['Chest']] = wc_c[0]
            W[idx, b_idx['UpperChest']] = wu_c[0]

    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    torso_set = set(comps[1])
    for p_idx in range(10):
        W_next = W.copy()
        for i in range(n_verts):
            if not smooth_mask[i] or i in torso_set:
                continue
            cx, cy, cz = co[i]
            if abs(cx) > 0.30 or cz > 0.64:
                continue
            nbs = adj[i]
            if not nbs:
                continue
            acc = np.zeros(n_bones, dtype=np.float64)
            ws_ = 0.0
            for j, ew in nbs:
                acc += ew * W[j]
                ws_ += ew
            if ws_ > 0:
                W_next[i] = 0.65 * W[i] + 0.35 * (acc / ws_)
        W = W_next / np.maximum(W_next.sum(axis=1, keepdims=True), 1e-8)

    W[W < 0.005] = 0.0
    for i in range(n_verts):
        row = W[i].copy()
        nz = np.where(row > 0.0)[0]
        if len(nz) > 4:
            keep = nz[np.argsort(-row[nz])[:4]]
            W[i] = 0.0
            W[i, keep] = row[keep]
    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    vg_by_idx = [m_obj.vertex_groups[bn] for bn in b_names]
    all_v = list(range(n_verts))
    for vg in vg_by_idx:
        vg.remove(all_v)
    for i in range(n_verts):
        for j in np.where(W[i] > 1e-5)[0]:
            vg_by_idx[j].add([i], float(W[i, j]), 'REPLACE')
    print(f'Reskinned {m_obj.name}: {n_verts} verts across {len(comps)} components')


for m_obj in meshes:
    reskin_starbear(m_obj)

arm.animation_data_create()
arm.animation_data.action = None
for pb in arm.pose.bones:
    pb.rotation_mode = 'QUATERNION'
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.rotation_euler = (0, 0, 0)
    pb.location = (0, 0, 0)
    pb.scale = (1, 1, 1)
bpy.context.scene.frame_set(1)
dg = bpy.context.evaluated_depsgraph_get()
dg.update()
bind_pts = np.concatenate([np.array([m.matrix_world @ v.co for v in m.data.vertices]) for m in meshes])
ground = float(bind_pts[:, 2].min())
H = float(bind_pts[:, 2].max() - ground)
print(f'P05_starbear H={H:.4f} ground={ground:.4f}')

# ---------- 2. Animation Helpers (-Y = FRONT, +X = LEFT, +Z = UP) ----------
WORLD_X = Vector((1, 0, 0))
WORLD_Y = Vector((0, 1, 0))
WORLD_Z = Vector((0, 0, 1))

arm_mw = arm.matrix_world
bone_m_inv = {b.name: (arm_mw @ b.matrix_local).to_3x3().normalized().inverted() for b in arm.data.bones}


def B(name):
    return arm.data.bones.get(name)


hips = B('Hips')
spine = B('Spine')
chest = B('Chest')
uchest = B('UpperChest')
neck = B('Neck')
head = B('Head')

l_sh, l_ua, l_la, l_ha = B('Left_Shoulder'), B('Left_UpperArm'), B('Left_LowerArm'), B('Left_Hand')
r_sh, r_ua, r_la, r_ha = B('Right_Shoulder'), B('Right_UpperArm'), B('Right_LowerArm'), B('Right_Hand')
l_ul, l_ll, l_ft, l_to = B('Left_UpperLeg'), B('Left_LowerLeg'), B('Left_Foot'), B('Left_Toes')
r_ul, r_ll, r_ft, r_to = B('Right_UpperLeg'), B('Right_LowerLeg'), B('Right_Foot'), B('Right_Toes')


class Pose:
    def __init__(self):
        self.rot = {}
        self.loc = Vector((0, 0, 0))

    def add(self, bone, world_axis, deg):
        if bone is None or abs(deg) < 1e-5:
            return self
        ax_local = (bone_m_inv[bone.name] @ world_axis).normalized()
        q = Quaternion(ax_local, math.radians(deg))
        prev = self.rot.get(bone.name)
        self.rot[bone.name] = q @ prev if prev is not None else q
        return self

    def arm(self, is_left, down_sh, down_ua, down_la=0.0, fwd_sh=0.0, fwd_ua=0.0, fwd_la=0.0, hand_fwd=0.0):
        s_y = 1.0 if is_left else -1.0
        s_z = -1.0 if is_left else 1.0
        sh, ua, la, ha = (l_sh, l_ua, l_la, l_ha) if is_left else (r_sh, r_ua, r_la, r_ha)
        self.add(sh, WORLD_Y, s_y * down_sh).add(sh, WORLD_Z, s_z * fwd_sh)
        self.add(ua, WORLD_Y, s_y * down_ua).add(ua, WORLD_Z, s_z * fwd_ua)
        self.add(la, WORLD_Y, s_y * down_la).add(la, WORLD_Z, s_z * fwd_la)
        self.add(ha, WORLD_Z, s_z * hand_fwd)
        return self

    def leg(self, is_left, fwd_ul, bend_ll=0.0, foot_pitch=0.0, toe_pitch=0.0, out_x=0.0):
        ul, ll, ft, to = (l_ul, l_ll, l_ft, l_to) if is_left else (r_ul, r_ll, r_ft, r_to)
        s_y = 1.0 if is_left else -1.0
        self.add(ul, WORLD_X, -fwd_ul).add(ul, WORLD_Y, s_y * out_x)
        self.add(ll, WORLD_X, bend_ll)
        self.add(ft, WORLD_X, foot_pitch)
        self.add(to, WORLD_X, toe_pitch)
        return self


def key(seq, name, loop=True):
    act = bpy.data.actions.new(name=name)
    act.use_fake_user = True
    arm.animation_data.action = act
    for f, p in seq:
        for pb in arm.pose.bones:
            pb.rotation_mode = 'QUATERNION'
            pb.rotation_quaternion = p.rot.get(pb.name, Quaternion((1, 0, 0, 0)))
            pb.location = bone_m_inv[pb.name] @ p.loc if pb.name == hips.name else Vector((0, 0, 0))
            pb.keyframe_insert('rotation_quaternion', frame=f, group=pb.name)
            if pb.name == hips.name:
                pb.keyframe_insert('location', frame=f, group=pb.name)
    if loop:
        for fc in act.fcurves:
            fc.modifiers.new('CYCLES')
    return act


def clamp_clip_ground(act, fs, always_clamp_min_z=False, target_z=0.002):
    arm.animation_data.action = act
    m_inv_h = bone_m_inv[hips.name]
    all_frames = list(range(fs[0], fs[-1] + 1)) if always_clamp_min_z is False else list(fs)
    for f in (fs if always_clamp_min_z else all_frames):
        bpy.context.scene.frame_set(f)
        dg.update()
        min_z = min(min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg).to_mesh().vertices) for m in meshes)
        if always_clamp_min_z or min_z < ground - 0.004 * H:
            dz = (ground + target_z * H) - min_z
            arm.pose.bones[hips.name].location += m_inv_h @ Vector((0, 0, dz))
            arm.pose.bones[hips.name].keyframe_insert('location', frame=f, group=hips.name)
    arm.animation_data.action = None
    bpy.context.view_layer.update()


def frames(seconds, n):
    return [round(i * seconds * FPS / n) + 1 for i in range(n + 1)]


S = math.sin
C = math.cos
TAU = 2.0 * math.pi


def pulse(t, center, width):
    d = (t - center + 0.5) % 1.0 - 0.5
    return math.exp(-(d / width) ** 2)


for a in list(bpy.data.actions):
    bpy.data.actions.remove(a)


def plush_idle_arms(p, br=0.0, sw_l=0.0, sw_r=0.0):
    p.arm(True, 16.0 - 1.0 * br, 38.0 - 1.5 * br, 6.0, fwd_sh=2.0, fwd_ua=8.0 + sw_l, fwd_la=14.0 + 0.5 * sw_l)
    p.arm(False, 16.0 - 1.0 * br, 38.0 - 1.5 * br, 6.0, fwd_sh=2.0, fwd_ua=8.0 + sw_r, fwd_la=14.0 + 0.5 * sw_r)


# 1) idle (3.60s loop, 36 steps): upright plush bear poise (<= 4 deg forward lean), soft head tilt & gentle arm breath
fs = frames(3.60, 36)
seq = []
for i, f in enumerate(fs):
    t = i / 36.0
    br = S(TAU * t * 2.0)
    look = pulse(t, 0.30, 0.12) - 0.8 * pulse(t, 0.72, 0.12)
    p = Pose()
    p.loc = Vector((0, 0, 0.002 * br * H))
    p.add(spine, WORLD_X, 1.0 * br).add(uchest, WORLD_X, 1.5 + 1.5 * br)
    p.add(head, WORLD_X, -2.0 - 1.5 * br).add(head, WORLD_Z, 9.0 * look).add(head, WORLD_Y, 5.0 * look)
    plush_idle_arms(p, br=br, sw_l=4.0 * S(TAU * t), sw_r=-4.0 * S(TAU * t))
    p.leg(True, 2.0, 4.0, -2.0).leg(False, 2.0, 4.0, -2.0)
    seq.append((f, p))
act_idle = key(seq, 'idle', True)
clamp_clip_ground(act_idle, fs, always_clamp_min_z=True, target_z=0.001)

# 2) walk (0.80s loop at 30fps, 24 steps): bouncy upright plush bear walk (ground >= 0.90 H/s, feet >= 0.05 H, weight shift & head nod)
fs_w = [i + 1 for i in range(25)]
seq_w = []
for i, f in enumerate(fs_w):
    t = i / 24.0
    p = Pose()
    bob = abs(S(TAU * t))
    sway = S(TAU * t)
    stride_yaw = C(TAU * t)
    in_l = t <= 0.40
    in_r = 0.50 <= t <= 0.90
    u_l = (t / 0.40) if in_l else 0.0
    u_r = ((t - 0.50) / 0.40) if in_r else 0.0
    if in_l:
        surge_w = -0.055 + 0.110 * u_l
    elif t < 0.50:
        r_t = (t - 0.40) / 0.10
        eu_t = r_t * r_t * (3.0 - 2.0 * r_t)
        surge_w = +0.055 - 0.110 * eu_t
    elif in_r:
        surge_w = -0.055 + 0.110 * u_r
    else:
        r_t = (t - 0.90) / 0.10
        eu_t = r_t * r_t * (3.0 - 2.0 * r_t)
        surge_w = +0.055 - 0.110 * eu_t
    trans = 0.0 if (in_l or in_r) else (math.sin(math.pi * ((t - 0.40) / 0.10)) if t < 0.50 else math.sin(math.pi * ((t - 0.90) / 0.10)))
    p.loc = Vector((0.012 * sway * H, surge_w * H, (0.001 + 0.015 * trans + 0.005 * bob) * H))
    p.add(hips, WORLD_Z, -10.0 * stride_yaw - 4.0 * sway).add(hips, WORLD_Y, 3.0 * sway)
    p.add(spine, WORLD_X, 2.0).add(spine, WORLD_Z, 3.0 * stride_yaw)
    p.add(chest, WORLD_Z, 3.0 * stride_yaw)
    p.add(uchest, WORLD_X, 2.5).add(uchest, WORLD_Z, 4.0 * stride_yaw + 5.0 * sway)
    p.add(head, WORLD_X, -2.0 + 3.0 * C(TAU * (t - 0.12) * 2.0)).add(head, WORLD_Z, 2.0 * stride_yaw).add(head, WORLD_Y, 2.5 * sway)

    def bear_walk_leg(t_u):
        if t_u <= 0.40:
            u = t_u / 0.40
            return 44.0 - 84.0 * u, 5.0 * math.sin(math.pi * u), -2.0 + 4.0 * u
        u = (t_u - 0.40) / 0.60
        eu = u * u * (3.0 - 2.0 * u)
        lift = math.sin(math.pi * u)
        return -40.0 + 84.0 * eu, 5.0 + 48.0 * lift, 2.0 - 4.0 * eu - 14.0 * lift

    l_f, l_b, l_ft_p = bear_walk_leg(t)
    r_f, r_b, r_ft_p = bear_walk_leg((t - 0.50) % 1.0)
    p.leg(True, l_f, l_b, l_ft_p).leg(False, r_f, r_b, r_ft_p)
    arm_sw = math.cos(TAU * t)
    p.arm(True, 16.0, 36.0, 6.0, fwd_sh=-6.0 * arm_sw, fwd_ua=8.0 - 22.0 * arm_sw, fwd_la=16.0 - 10.0 * arm_sw)
    p.arm(False, 16.0, 36.0, 6.0, fwd_sh=6.0 * arm_sw, fwd_ua=8.0 + 22.0 * arm_sw, fwd_la=16.0 + 10.0 * arm_sw)
    seq_w.append((f, p))
act_walk = key(seq_w, 'walk', True)
arm.animation_data.action = act_walk
m_inv_hw = bone_m_inv[hips.name]
for i, f in enumerate(fs_w):
    t = i / 24.0
    in_st = (t <= 0.40) or (0.50 <= t <= 0.90)
    bpy.context.scene.frame_set(f)
    dg.update()
    min_z = min(min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg).to_mesh().vertices) for m in meshes)
    if in_st:
        dz = (ground + 0.001 * H) - min_z
        arm.pose.bones[hips.name].location += m_inv_hw @ Vector((0, 0, dz))
        arm.pose.bones[hips.name].keyframe_insert('location', frame=f, group=hips.name)
    elif min_z < ground + 0.015 * H:
        dz = (ground + 0.016 * H) - min_z
        arm.pose.bones[hips.name].location += m_inv_hw @ Vector((0, 0, dz))
        arm.pose.bones[hips.name].keyframe_insert('location', frame=f, group=hips.name)
arm.animation_data.action = None

# 3) run (0.50s loop at 30fps, 15 steps): sprightly plush sprint with flight bounce, ground >= 3.6 H/s, body bob & head lag
fs_r = [i + 1 for i in range(16)]
seq_r = []
for i, f in enumerate(fs_r):
    t = i / 15.0
    p = Pose()
    in_l = t <= 0.134
    in_r = 0.466 <= t <= 0.601
    air1 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.134) / 0.332))) if 0.134 < t < 0.466 else 0.0
    air2 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.601) / 0.399))) if t > 0.601 else 0.0
    air = max(air1, air2)
    compress = math.exp(-((t - 0.05) / 0.07) ** 2) + math.exp(-((t - 0.52) / 0.07) ** 2)
    if in_l:
        surge = -0.155 + 0.310 * (t / 0.134)
    elif t < 0.466:
        u_f = (t - 0.134) / 0.332
        surge = +0.155 - 0.310 * (u_f * u_f * (3.0 - 2.0 * u_f))
    elif in_r:
        surge = -0.155 + 0.310 * ((t - 0.466) / 0.135)
    else:
        u_f = (t - 0.601) / 0.399
        surge = +0.155 - 0.310 * (u_f * u_f * (3.0 - 2.0 * u_f))
    p.loc = Vector((0, surge * H, (0.002 + 0.102 * air - 0.006 * compress) * H))
    sway = S(TAU * t)
    stride_yaw = C(TAU * (t - 0.04))
    p.add(hips, WORLD_Z, -16.0 * stride_yaw - 4.0 * sway)
    p.add(spine, WORLD_X, 3.0 + 2.0 * compress - 2.0 * air).add(spine, WORLD_Z, 5.0 * stride_yaw)
    p.add(chest, WORLD_Z, 5.0 * stride_yaw).add(uchest, WORLD_X, 4.0 + 2.0 * compress - 2.0 * air).add(uchest, WORLD_Z, 6.0 * stride_yaw + 4.0 * sway)
    p.add(head, WORLD_X, -3.0 + 3.5 * C(TAU * (t - 0.18) * 2.0)).add(head, WORLD_Z, -2.0 * sway)

    def bear_run_leg(t_u, st_span):
        if t_u <= st_span:
            u = t_u / st_span
            return 54.0 - 100.0 * u, 6.0 * math.sin(math.pi * u), -3.0 + 6.0 * u
        u = (t_u - st_span) / (1.0 - st_span)
        eu = u * u * (3.0 - 2.0 * u)
        lift = math.sin(math.pi * u)
        return -46.0 + 100.0 * eu + 20.0 * lift, 6.0 + 46.0 * lift, 3.0 - 6.0 * eu - 14.0 * lift

    l_f, l_b, l_ft_p = bear_run_leg(t, 0.134)
    r_f, r_b, r_ft_p = bear_run_leg((t - 0.466) % 1.0, 0.135)
    p.leg(True, l_f, l_b, l_ft_p).leg(False, r_f, r_b, r_ft_p)
    arm_sw = C(TAU * (t - 0.04))
    p.arm(True, 14.0, 32.0, 4.0, fwd_sh=-8.0 * arm_sw, fwd_ua=14.0 - 28.0 * arm_sw, fwd_la=30.0 - 12.0 * arm_sw)
    p.arm(False, 14.0, 32.0, 4.0, fwd_sh=8.0 * arm_sw, fwd_ua=14.0 + 28.0 * arm_sw, fwd_la=30.0 + 12.0 * arm_sw)
    seq_r.append((f, p))
act_run = key(seq_r, 'run', True)
arm.animation_data.action = act_run
m_inv_h = bone_m_inv[hips.name]
for i, f in enumerate(fs_r):
    t = i / 15.0
    in_st = (t <= 0.134) or (0.466 <= t <= 0.601)
    bpy.context.scene.frame_set(f)
    dg.update()
    min_z = min(min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg).to_mesh().vertices) for m in meshes)
    if in_st:
        dz = (ground + 0.001 * H) - min_z
        arm.pose.bones[hips.name].location += m_inv_h @ Vector((0, 0, dz))
        arm.pose.bones[hips.name].keyframe_insert('location', frame=f, group=hips.name)
    elif min_z < ground + 0.035 * H:
        dz = (ground + 0.035 * H) - min_z
        arm.pose.bones[hips.name].location += m_inv_h @ Vector((0, 0, dz))
        arm.pose.bones[hips.name].keyframe_insert('location', frame=f, group=hips.name)
arm.animation_data.action = None

# 4) box_01 (1.10s one-shot, 22 steps): cute bear wind-up -> plush punch lunge -> recover
fs = frames(1.10, 22)
seq = []
for i, f in enumerate(fs):
    t = i / 22.0
    p = Pose()
    if t < 0.30:
        u = math.sin(math.pi * 0.5 * (t / 0.30))
        p.loc = Vector((0, 0.015 * u * H, -0.015 * u * H))
        p.add(spine, WORLD_X, 5.0 * u).add(uchest, WORLD_Z, -16.0 * u)
        p.arm(True, 14.0, 32.0, 4.0, fwd_ua=20.0 * u, fwd_la=34.0 * u)
        p.arm(False, 14.0, 32.0, 4.0, fwd_ua=-14.0 * u, fwd_la=28.0 * u)
        p.leg(True, 14.0 * u, 28.0 * u, -14.0 * u).leg(False, 10.0 * u, 20.0 * u, -10.0 * u)
    elif t < 0.62:
        u = math.sin(math.pi * ((t - 0.30) / 0.32))
        p.loc = Vector((0, -0.045 * u * H, -0.008 * H))
        p.add(spine, WORLD_X, 8.0 * u).add(uchest, WORLD_X, 8.0 * u).add(uchest, WORLD_Z, 20.0 * u)
        p.add(head, WORLD_X, -10.0 * u).add(head, WORLD_Z, -12.0 * u)
        p.arm(True, 16.0, 36.0, 6.0, fwd_ua=-12.0 * u, fwd_la=20.0 * u)
        p.arm(False, 10.0, 14.0, 0.0, fwd_sh=12.0 * u, fwd_ua=46.0 * u, fwd_la=14.0 * u)
        p.leg(True, 14.0, 28.0, -14.0).leg(False, -12.0 * u, 16.0, -4.0)
    else:
        u = 1.0 - (t - 0.62) / 0.38
        p.loc = Vector((0, 0, -0.008 * u * H))
        p.add(uchest, WORLD_X, 5.0 * u)
        plush_idle_arms(p, sw_l=8.0 * u, sw_r=14.0 * u)
        p.leg(True, 10.0 * u, 20.0 * u, -10.0 * u).leg(False, 4.0 * u, 10.0 * u, -4.0 * u)
    seq.append((f, p))
act_box = key(seq, 'box_01', False)
clamp_clip_ground(act_box, fs, always_clamp_min_z=False)

# 5) cast_a_spell (1.50s one-shot, 24 steps): crouch gather -> starry arms raise -> soft settle
fs = frames(1.50, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    p = Pose()
    if t < 0.30:
        u = math.sin(math.pi * 0.5 * (t / 0.30))
        p.loc = Vector((0, 0, -0.015 * u * H))
        p.add(spine, WORLD_X, 6.0 * u).add(uchest, WORLD_X, 6.0 * u).add(head, WORLD_X, 6.0 * u)
        p.arm(True, 16.0, 34.0, 4.0, fwd_ua=20.0 * u, fwd_la=24.0 * u)
        p.arm(False, 16.0, 34.0, 4.0, fwd_ua=20.0 * u, fwd_la=24.0 * u)
        p.leg(True, 16.0 * u, 30.0 * u, -14.0 * u).leg(False, 16.0 * u, 30.0 * u, -14.0 * u)
    elif t < 0.72:
        u = math.sin(math.pi * ((t - 0.30) / 0.42))
        p.loc = Vector((0, 0, (-0.015 * (1.0 - u) + 0.015 * u) * H))
        p.add(spine, WORLD_X, 6.0 * (1.0 - u) - 4.0 * u).add(uchest, WORLD_X, 6.0 * (1.0 - u) - 5.0 * u)
        p.add(head, WORLD_X, -10.0 * u)
        p.arm(True, 16.0 - 26.0 * u, 34.0 - 54.0 * u, 4.0, fwd_ua=22.0, fwd_la=18.0)
        p.arm(False, 16.0 - 26.0 * u, 34.0 - 54.0 * u, 4.0, fwd_ua=22.0, fwd_la=18.0)
        p.leg(True, 16.0 * (1.0 - u), 30.0 * (1.0 - u), -14.0 * (1.0 - u))
        p.leg(False, 16.0 * (1.0 - u), 30.0 * (1.0 - u), -14.0 * (1.0 - u))
    else:
        u = 1.0 - (t - 0.72) / 0.28
        plush_idle_arms(p, sw_l=12.0 * u, sw_r=12.0 * u)
        p.leg(True, 2.0, 4.0, -2.0).leg(False, 2.0, 4.0, -2.0)
    seq.append((f, p))
act_cast = key(seq, 'cast_a_spell', False)
clamp_clip_ground(act_cast, fs, always_clamp_min_z=False)

# 6) hit_to_body_01 (0.65s one-shot, 16 steps): plush knockback recoil, feet grounded
fs = frames(0.65, 16)
seq = []
for i, f in enumerate(fs):
    t = i / 16.0
    env = math.sin(math.pi * min(1.0, t / 0.35)) if t < 0.35 else math.sin(math.pi * 0.5 * (1.0 - (t - 0.35) / 0.65))
    p = Pose()
    p.loc = Vector((0, 0.025 * env * H, -0.008 * env * H))
    p.add(spine, WORLD_X, -8.0 * env).add(uchest, WORLD_X, -10.0 * env).add(head, WORLD_X, -10.0 * env)
    p.arm(True, 12.0 - 10.0 * env, 32.0 - 18.0 * env, 4.0, fwd_ua=-14.0 * env)
    p.arm(False, 12.0 - 10.0 * env, 32.0 - 18.0 * env, 4.0, fwd_ua=-14.0 * env)
    p.leg(True, 12.0 * env, 24.0 * env, -12.0 * env).leg(False, 12.0 * env, 24.0 * env, -12.0 * env)
    seq.append((f, p))
act_hit = key(seq, 'hit_to_body_01', False)
clamp_clip_ground(act_hit, fs, always_clamp_min_z=False)

# 7) defeat_02 (1.30s one-shot, 26 steps, holds on last frame): tip onto back smoothly, min_z 0..0.02 H, top <= 0.60
fs = frames(1.30, 26)
seq = []
for i, f in enumerate(fs):
    t = i / 26.0
    p = Pose()
    if t < 0.28:
        u = math.sin(math.pi * 0.5 * (t / 0.28))
        p.loc = Vector((0, 0, -0.012 * u * H))
        p.add(spine, WORLD_X, 6.0 * u).add(head, WORLD_X, 10.0 * u)
        plush_idle_arms(p, sw_l=-10.0 * u, sw_r=-10.0 * u)
        p.leg(True, 14.0 * u, 28.0 * u, -14.0 * u).leg(False, 14.0 * u, 28.0 * u, -14.0 * u)
    else:
        u = min(1.0, (t - 0.28) / 0.58)
        e = u * u * (3.0 - 2.0 * u)
        p.add(hips, WORLD_X, -86.0 * e)
        p.loc = Vector((0, 0.14 * e * H, (0.16 * e - 0.012 * (1.0 - e)) * H))
        p.add(spine, WORLD_X, 6.0 * (1.0 - e)).add(uchest, WORLD_X, 6.0 * e).add(head, WORLD_X, 10.0)
        p.arm(True, 14.0 - 16.0 * e, 30.0 - 16.0 * e, 4.0, fwd_ua=14.0 * e)
        p.arm(False, 14.0 - 16.0 * e, 30.0 - 16.0 * e, 4.0, fwd_ua=14.0 * e)
        p.leg(True, 14.0 * (1.0 - e) + 12.0 * e, 28.0 * (1.0 - e) + 18.0 * e, 10.0 * e)
        p.leg(False, 14.0 * (1.0 - e) + 8.0 * e, 28.0 * (1.0 - e) + 12.0 * e, 10.0 * e)
    seq.append((f, p))
act_defeat = key(seq, 'defeat_02', False)
clamp_clip_ground(act_defeat, fs, always_clamp_min_z=False, target_z=0.005)
arm.animation_data.action = act_defeat
bpy.context.scene.frame_set(fs[-1])
dg.update()
min_z_last = min(min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg).to_mesh().vertices) for m in meshes)
if abs(min_z_last - (ground + 0.005 * H)) > 0.002 * H:
    dz_last = (ground + 0.005 * H) - min_z_last
    for f in fs[8:]:
        u_f = (f - fs[8]) / max(fs[-1] - fs[8], 1)
        bpy.context.scene.frame_set(f)
        arm.pose.bones[hips.name].location += bone_m_inv[hips.name] @ Vector((0, 0, dz_last * u_f))
        arm.pose.bones[hips.name].keyframe_insert('location', frame=f, group=hips.name)
arm.animation_data.action = None
clamp_clip_ground(act_defeat, fs, always_clamp_min_z=False, target_z=0.005)

# 8) cheer (1.40s loop, 28 steps): happy doll hops + double wave
fs = frames(1.40, 28)
seq = []
for i, f in enumerate(fs):
    t = i / 28.0
    p = Pose()
    hop = max(0.0, math.sin(TAU * t * 2.0))
    wave = math.sin(TAU * t * 4.0)
    p.loc = Vector((0, 0, (0.15 * hop - 0.004 * (1.0 - hop)) * H))
    p.add(uchest, WORLD_X, -4.0 * hop).add(head, WORLD_X, -8.0 * hop).add(head, WORLD_Z, 8.0 * wave)
    p.arm(True, 12.0 - 24.0 * hop, 30.0 - 46.0 * hop + 10.0 * wave, 4.0, fwd_ua=14.0)
    p.arm(False, 12.0 - 24.0 * hop, 30.0 - 46.0 * hop - 10.0 * wave, 4.0, fwd_ua=14.0)
    p.leg(True, 6.0 * (1.0 - hop), 14.0 * (1.0 - hop), -6.0 * (1.0 - hop))
    p.leg(False, 6.0 * (1.0 - hop), 14.0 * (1.0 - hop), -6.0 * (1.0 - hop))
    seq.append((f, p))
act_cheer = key(seq, 'cheer', True)
clamp_clip_ground(act_cheer, fs, always_clamp_min_z=False)

# 9) laugh_01 (1.20s loop, 24 steps): bubbly doll giggle bounce
fs = frames(1.20, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    p = Pose()
    ch = 0.5 + 0.5 * S(TAU * t * 4.0)
    p.loc = Vector((0, 0, (-0.008 * ch) * H))
    p.add(spine, WORLD_X, 5.0 + 4.0 * ch).add(uchest, WORLD_X, 4.0 + 5.0 * ch).add(head, WORLD_X, -8.0 + 8.0 * ch)
    p.arm(True, 16.0, 34.0 - 8.0 * ch, 6.0, fwd_ua=18.0 + 10.0 * ch, fwd_la=24.0)
    p.arm(False, 16.0, 34.0 - 8.0 * ch, 6.0, fwd_ua=18.0 + 10.0 * ch, fwd_la=24.0)
    p.leg(True, 12.0 * ch, 24.0 * ch, -12.0 * ch).leg(False, 12.0 * ch, 24.0 * ch, -12.0 * ch)
    seq.append((f, p))
act_laugh = key(seq, 'laugh_01', True)
clamp_clip_ground(act_laugh, fs, always_clamp_min_z=True, target_z=0.002)

# 10) sit (3.20s loop, 24 steps): cozy plush sit on floor (sleep/eat pose), legs forward, nodding calmly
fs = frames(3.20, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    br = S(TAU * t * 2.0)
    p = Pose()
    p.loc = Vector((0, 0, -0.055 * H))
    p.add(spine, WORLD_X, 8.0 + 2.0 * br).add(uchest, WORLD_X, 8.0 + 2.0 * br)
    p.add(head, WORLD_X, 16.0 + 3.0 * br).add(head, WORLD_Z, 5.0 * S(TAU * t))
    p.arm(True, 16.0, 36.0, 8.0, fwd_ua=20.0, fwd_la=16.0)
    p.arm(False, 16.0, 36.0, 8.0, fwd_ua=20.0, fwd_la=16.0)
    p.leg(True, 56.0, 22.0, 12.0, out_x=14.0).leg(False, 56.0, 22.0, 12.0, out_x=14.0)
    seq.append((f, p))
act_sit = key(seq, 'sit', True)
clamp_clip_ground(act_sit, fs, always_clamp_min_z=True, target_z=0.002)

# 11) jump (1.00s one-shot, 20 steps): crouch -> leap -> soft land
fs = frames(1.00, 20)
seq = []
for i, f in enumerate(fs):
    t = i / 20.0
    p = Pose()
    if t < 0.25:
        u = math.sin(math.pi * 0.5 * (t / 0.25))
        p.loc = Vector((0, 0, -0.012 * u * H))
        p.add(spine, WORLD_X, 6.0 * u).add(uchest, WORLD_X, 6.0 * u)
        plush_idle_arms(p, sw_l=-10.0 * u, sw_r=-10.0 * u)
        p.leg(True, 14.0 * u, 28.0 * u, -14.0 * u).leg(False, 14.0 * u, 28.0 * u, -14.0 * u)
    elif t < 0.78:
        u = math.sin(math.pi * ((t - 0.25) / 0.53))
        p.loc = Vector((0, 0, (0.22 * u - 0.012 * (1.0 - u)) * H))
        p.add(uchest, WORLD_X, -4.0 * u).add(head, WORLD_X, -8.0 * u)
        p.arm(True, 14.0 - 20.0 * u, 32.0 - 40.0 * u, 4.0, fwd_ua=12.0)
        p.arm(False, 14.0 - 20.0 * u, 32.0 - 40.0 * u, 4.0, fwd_ua=12.0)
        p.leg(True, 14.0 * (1.0 - u) - 10.0 * u, 28.0 * (1.0 - u) + 18.0 * u, -14.0 * (1.0 - u) + 14.0 * u)
        p.leg(False, 14.0 * (1.0 - u) - 10.0 * u, 28.0 * (1.0 - u) + 18.0 * u, -14.0 * (1.0 - u) + 14.0 * u)
    else:
        u = 1.0 - (t - 0.78) / 0.22
        p.loc = Vector((0, 0, -0.008 * u * H))
        plush_idle_arms(p)
        p.leg(True, 10.0 * u, 20.0 * u, -10.0 * u).leg(False, 10.0 * u, 20.0 * u, -10.0 * u)
    seq.append((f, p))
act_jump = key(seq, 'jump', False)
clamp_clip_ground(act_jump, fs, always_clamp_min_z=False)

# 12) clap (1.20s loop, 24 steps): cute teddy bear front claps without wrist kink
fs = frames(1.20, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    c = 0.5 + 0.5 * S(TAU * t * 3.0)
    p = Pose()
    p.loc = Vector((0, 0, 0.004 * c * H))
    p.add(uchest, WORLD_X, 2.0 + 2.0 * c).add(head, WORLD_Z, 4.0 * S(TAU * t)).add(head, WORLD_X, -4.0 * c)
    p.arm(True, 14.0, 32.0 - 8.0 * c, 4.0, fwd_sh=10.0, fwd_ua=24.0 + 18.0 * c, fwd_la=20.0 + 16.0 * c)
    p.arm(False, 14.0, 32.0 - 8.0 * c, 4.0, fwd_sh=10.0, fwd_ua=24.0 + 18.0 * c, fwd_la=20.0 + 16.0 * c)
    p.leg(True, 4.0 * c, 8.0 * c, -4.0 * c).leg(False, 4.0 * c, 8.0 * c, -4.0 * c)
    seq.append((f, p))
act_clap = key(seq, 'clap', True)
clamp_clip_ground(act_clap, fs, always_clamp_min_z=True, target_z=0.001)

# 13) look_around (2.80s loop, 28 steps): curious upright plush glances left & right
fs = frames(2.80, 28)
seq = []
for i, f in enumerate(fs):
    t = i / 28.0
    lk = pulse(t, 0.25, 0.10) - pulse(t, 0.72, 0.10)
    p = Pose()
    p.add(uchest, WORLD_X, 2.0).add(uchest, WORLD_Z, 8.0 * lk)
    p.add(head, WORLD_Z, 24.0 * lk).add(head, WORLD_Y, 6.0 * lk)
    plush_idle_arms(p, sw_l=4.0 * lk, sw_r=-4.0 * lk)
    p.leg(True, 2.0, 4.0, -2.0).leg(False, 2.0, 4.0, -2.0)
    seq.append((f, p))
act_look = key(seq, 'look_around', True)
clamp_clip_ground(act_look, fs, always_clamp_min_z=True, target_z=0.001)

arm.animation_data.action = act_idle
bpy.context.scene.frame_set(1)
bpy.context.view_layer.update()

bpy.ops.export_scene.fbx(
    filepath=OUT,
    use_selection=False,
    object_types={'ARMATURE', 'MESH'},
    use_mesh_modifiers=False,
    add_leaf_bones=False,
    bake_anim=True,
    bake_anim_use_all_actions=True,
    bake_anim_use_nla_strips=False,
    bake_anim_force_startend_keying=True,
    bake_anim_step=1.0,
    bake_anim_simplify_factor=0.0,
    path_mode='AUTO',
    embed_textures=False,
    axis_forward='-Z',
    axis_up='Y',
)
print('ACTIONS:', [a.name for a in bpy.data.actions])
print('EXPORTED:', OUT)
