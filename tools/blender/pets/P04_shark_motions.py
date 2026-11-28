"""P04_shark (鲨鱼熊) — Humanoid 骨架保留 + 蒙皮重分 + 全 13 动作修复 / Reskin & Animation Overhaul.

用法:
  blender.exe -b --factory-startup --python-exit-code 1 -P pet_motions.py -- <in.fbx> <out.fbx>

P04_shark 实测特征 (T-pose 绑定, -Y 为真实面朝方向, H ≈ 1.01):
- 13 个连通块: comp 0 为主躯干/鲨鱼背鳍与尾巴/手臂/短腿; comp 1/3/4/6 为水手领结/围巾;
  comp 2/5/7 为水手帽与锚徽章; comp 8..12 为眼睛/高光/腮红/嘴线。
- 蒙皮策略:
  * 头部(comp 2/5/7/8..12 及 comp 0 z>0.46 前颌/head_mask)归 Head, 喉领中心 r<0.16 平滑过渡 Neck->UpperChest;
  * 水手领结/围巾(comp 1/3/4/6)归 UpperChest/Chest, 绝不吃 Head 或 Shoulder 权重;
  * 严格分离 UpperChest -> Shoulder (|x| 0.145..0.215) -> UpperArm (|x|>=0.205), 保护腋下不折叠撕裂;
  * 短腿 z < 0.080 严格归腿链, UpperLeg/LowerLeg/Foot/Toes 平滑过渡且无空权重顶点.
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


def reskin_shark(m_obj):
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

    for ci in comps[1:]:
        idx = np.array(ci, dtype=np.int64)
        pts_c = co[idx]
        cz_mean = float(pts_c[:, 2].mean())
        if cz_mean > 0.52:
            W[idx, b_idx['Head']] = 1.0
        elif cz_mean > 0.425:
            # Sailor collar (comp 1) & knot (comp 6): UpperChest + gentle Neck/Chest/Shoulder rim blends
            r_c = np.hypot(pts_c[:, 0], pts_c[:, 1] + 0.015)
            t_nk = smoothstep(0.445, 0.485, pts_c[:, 2]) * (1.0 - smoothstep(0.13, 0.19, r_c)) * 0.25
            t_sh = smoothstep(0.155, 0.235, np.abs(pts_c[:, 0])) * 0.22
            t_ch = smoothstep(0.445, 0.405, pts_c[:, 2]) * 0.18
            W[idx, b_idx['Neck']] = t_nk
            for k in range(len(idx)):
                bn_sh = 'Left_Shoulder' if pts_c[k, 0] >= 0 else 'Right_Shoulder'
                W[idx[k], b_idx[bn_sh]] = t_sh[k]
            W[idx, b_idx['Chest']] = t_ch
            W[idx, b_idx['UpperChest']] = np.maximum(0.05, 1.0 - t_nk - t_sh - t_ch)
        else:
            t_uc = smoothstep(0.285, 0.415, pts_c[:, 2])
            W[idx, b_idx['Chest']] = 1.0 - t_uc
            W[idx, b_idx['UpperChest']] = t_uc

    idx0 = np.array(comps[0], dtype=np.int64)
    pts0 = co[idx0]
    x, y, z = pts0[:, 0], pts0[:, 1], pts0[:, 2]

    # Head/Neck/Torso clean continuous separation (gentle transition >=0.07H so look_around/sit/swim don't shear)
    jaw_shift = 0.045 * smoothstep(-0.02, -0.16, y)
    head_mask = smoothstep(0.435, 0.560, z + jaw_shift)
    nk_zone = smoothstep(0.390, 0.455, z) * (1.0 - smoothstep(0.495, 0.575, z)) * 0.45

    # Wide multi-bone torso gradients (breaks single-bone binding while keeping waist >= 0.07 H & swim <= 1.78)
    w_hip = 1.0 - smoothstep(0.095, 0.250, z)
    w_sp = smoothstep(0.085, 0.195, z) * (1.0 - smoothstep(0.190, 0.325, z))
    w_ch = smoothstep(0.170, 0.285, z) * (1.0 - smoothstep(0.275, 0.425, z))
    w_uc = smoothstep(0.265, 0.400, z) * (1.0 - smoothstep(0.450, 0.555, z))
    raw_sum = w_hip + w_sp + w_ch + w_uc + nk_zone + head_mask
    # Fallback safety: never allow zero weight anywhere on comp 0
    head_mask = np.where(raw_sum < 1e-6, np.where(z > 0.49, 1.0, 0.0), head_mask)
    w_uc = np.where(raw_sum < 1e-6, np.where(z <= 0.49, 1.0, 0.0), w_uc)
    tsum = np.maximum(w_hip + w_sp + w_ch + w_uc + nk_zone + head_mask, 1e-8)
    W[idx0, b_idx['Hips']] = w_hip / tsum
    W[idx0, b_idx['Spine']] = w_sp / tsum
    W[idx0, b_idx['Chest']] = w_ch / tsum
    W[idx0, b_idx['UpperChest']] = w_uc / tsum
    W[idx0, b_idx['Neck']] = nk_zone / tsum
    W[idx0, b_idx['Head']] = head_mask / tsum

    # Arms: UpperChest -> Shoulder -> UpperArm -> LowerArm -> Hand
    # Exclude shark head-hood/cheek (z>=0.492) while giving outer arm/hand (px>0.28, z<0.492) 100% arm_blend
    for is_left in (True, False):
        side = 1.0 if is_left else -1.0
        pfx = 'Left_' if is_left else 'Right_'
        ua_b = arm.data.bones[pfx + 'UpperArm']
        la_b = arm.data.bones[pfx + 'LowerArm']
        sh_pos = np.array(arm.matrix_world @ ua_b.head_local, dtype=np.float64)
        el_pos = np.array(arm.matrix_world @ la_b.head_local, dtype=np.float64)
        el_ax = np.array(((arm.matrix_world @ la_b.tail_local) - (arm.matrix_world @ ua_b.head_local)).normalized(), dtype=np.float64)

        r_sh_yz = np.hypot(pts0[:, 1] - sh_pos[1], pts0[:, 2] - sh_pos[2])
        d_el = (pts0 - el_pos) @ el_ax

        px = x * side
        arm_mask = (px > 0.095) & (z > 0.285) & (z < 0.492)
        if not arm_mask.any():
            continue
        rows = np.where(arm_mask)[0]
        rsyz = r_sh_yz[rows]; de = d_el[rows]; apx = px[rows]; az = z[rows]

        z_top = 1.0 - (1.0 - smoothstep(0.490, 0.445, az)) * (1.0 - smoothstep(0.225, 0.278, apx))
        z_bot = smoothstep(0.295, 0.355, az)
        r_arm = np.maximum(smoothstep(0.145 * H, 0.085 * H, rsyz), smoothstep(0.240, 0.285, apx))
        arm_blend = smoothstep(0.105, 0.195, apx) * r_arm * z_top * z_bot

        # UpperArm stays inside core arm sleeve; LowerArm spans [-0.015H, +0.075H] (>=0.055H trans_width, decoupled from Shoulder)
        ua_sleeve = np.maximum(smoothstep(0.105 * H, 0.062 * H, rsyz) * smoothstep(0.460, 0.422, az), smoothstep(0.225, 0.278, apx))
        w_sh = smoothstep(0.095, 0.140, apx) * (1.0 - smoothstep(0.180, 0.315, apx) * ua_sleeve)
        w_ua = smoothstep(0.130, 0.245, apx) * ua_sleeve * (1.0 - smoothstep(-0.015 * H, +0.075 * H, de))
        w_la = smoothstep(-0.015 * H, +0.075 * H, de) * (1.0 - smoothstep(0.340, 0.425, apx))
        w_ha = smoothstep(0.340, 0.425, apx)
        asum = np.maximum(w_sh + w_ua + w_la + w_ha, 1e-8)

        g_rows = idx0[rows]
        W[g_rows] *= (1.0 - arm_blend[:, None])
        W[g_rows, b_idx[pfx + 'Shoulder']] += arm_blend * (w_sh / asum)
        W[g_rows, b_idx[pfx + 'UpperArm']] += arm_blend * (w_ua / asum)
        W[g_rows, b_idx[pfx + 'LowerArm']] += arm_blend * (w_la / asum)
        W[g_rows, b_idx[pfx + 'Hand']] += arm_blend * (w_ha / asum)

    # Legs: Shark knee is at z=0.0566, ankle at z=0.0176 (y=-0.01); tilt cuts upward ONLY on outer foot/toes (lpx>0.06), not crotch belly
    for is_left in (True, False):
        side = 1.0 if is_left else -1.0
        pfx = 'Left_' if is_left else 'Right_'

        px = x * side
        leg_mask = (px > 0.005) & (z < 0.235) & (y > -0.220) & (y < 0.160)
        if not leg_mask.any():
            continue
        rows = np.where(leg_mask)[0]
        lpx = px[rows]; lpy = y[rows]; lpz = z[rows]

        x_in = np.where(lpz < 0.085, smoothstep(0.008, 0.052, lpx), smoothstep(0.012, 0.105, lpx))
        y_in = np.where(lpz < 0.075, 1.0, smoothstep(0.145, 0.045, lpy))
        leg_blend = (1.0 - smoothstep(0.045, 0.195, lpz)) * x_in * y_in
        leg_blend = np.maximum(leg_blend, (1.0 - smoothstep(0.040, 0.072, lpz)) * smoothstep(0.010, 0.038, lpx))

        foot_fwd = np.maximum(0.0, -0.055 - lpy) * smoothstep(0.055, 0.105, lpx)
        lpz_toe = lpz - 0.28 * foot_fwd
        w_ul = smoothstep(0.025, 0.101, lpz - 0.18 * foot_fwd)
        w_ll = smoothstep(0.014, 0.052, lpz_toe) * (1.0 - smoothstep(0.025, 0.101, lpz - 0.18 * foot_fwd))
        w_ft = 1.0 - smoothstep(0.014, 0.052, lpz_toe)
        w_to = (1.0 - smoothstep(0.008, 0.024, lpz)) * smoothstep(-0.085, -0.125, lpy)
        w_ft_eff = w_ft + 0.55 * w_to
        w_to_eff = 0.45 * w_to
        lsum = np.maximum(w_ul + w_ll + w_ft_eff + w_to_eff, 1e-8)

        g_rows = idx0[rows]
        W[g_rows] *= (1.0 - leg_blend[:, None])
        W[g_rows, b_idx[pfx + 'UpperLeg']] += leg_blend * (w_ul / lsum)
        W[g_rows, b_idx[pfx + 'LowerLeg']] += leg_blend * (w_ll / lsum)
        W[g_rows, b_idx[pfx + 'Foot']] += leg_blend * (w_ft_eff / lsum)
        W[g_rows, b_idx[pfx + 'Toes']] += leg_blend * (w_to_eff / lsum)

    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    is_comp0 = np.zeros(n_verts, dtype=bool)
    is_comp0[idx0] = True
    for p_idx in range(10):
        W_next = W.copy()
        for i in range(n_verts):
            if not is_comp0[i]:
                continue
            cx, cy, cz = co[i]
            if (p_idx >= 3 and cz < 0.038) or abs(cx) > 0.39 or (cz > 0.488 and abs(cx) > 0.22) or cz > 0.555:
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
                W_next[i] = 0.70 * W[i] + 0.30 * (acc / wt_sum)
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
    reskin_shark(m_obj)

# Measure bind ground & H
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
print(f'P04_shark H={H:.4f} ground={ground:.4f}')

# ---------- 2. Animation Helpers (-Y = FRONT, +X = LEFT, +Z = UP) ----------
WORLD_X = Vector((1, 0, 0))   # +pitch -> upright +Z leans forward (-Y); downward -Z swings back (+Y)
WORLD_Y = Vector((0, 1, 0))   # +roll  -> left +X drops down (-Z), right -X lifts up (+Z)
WORLD_Z = Vector((0, 0, 1))   # +yaw   -> front -Y turns right (-X); left +X swings back (+Y)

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
        # For +X Left arm: +WORLD_Y drops DOWN, -WORLD_Z swings FWD (-Y)
        # For -X Right arm: -WORLD_Y drops DOWN, +WORLD_Z swings FWD (-Y)
        s_y = 1.0 if is_left else -1.0
        s_z = -1.0 if is_left else 1.0
        sh, ua, la, ha = (l_sh, l_ua, l_la, l_ha) if is_left else (r_sh, r_ua, r_la, r_ha)
        self.add(sh, WORLD_Y, s_y * down_sh).add(sh, WORLD_Z, s_z * fwd_sh)
        self.add(ua, WORLD_Y, s_y * down_ua).add(ua, WORLD_Z, s_z * fwd_ua)
        self.add(la, WORLD_Y, s_y * down_la).add(la, WORLD_Z, s_z * fwd_la)
        self.add(ha, WORLD_Z, s_z * hand_fwd)
        return self

    def leg(self, is_left, fwd_ul, bend_ll=0.0, foot_pitch=0.0, toe_pitch=0.0, out_x=0.0):
        # For -Z leg: -WORLD_X swings FWD (-Y), +WORLD_X bends knee BACK (+Y)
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
    all_frames = list(fs) if always_clamp_min_z else list(range(fs[0], fs[-1] + 1))
    for f in all_frames:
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


def base_idle_arms(p, br=0.0, sw_l=0.0, sw_r=0.0):
    # Open relaxed mascot arm drop (~52 deg total -> zero armpit pinch at idle frame 1!)
    p.arm(True, 16.0 - 1.0 * br, 36.0 - 1.5 * br, 6.0, fwd_sh=2.0, fwd_ua=8.0 + sw_l, fwd_la=12.0 + 0.5 * sw_l)
    p.arm(False, 16.0 - 1.0 * br, 36.0 - 1.5 * br, 6.0, fwd_sh=2.0, fwd_ua=8.0 + sw_r, fwd_la=12.0 + 0.5 * sw_r)


# 1) idle (3.60s loop, 36 steps): upright chubby shark mascot breathing, gentle head look, clean open A-arms
fs = frames(3.60, 36)
seq = []
for i, f in enumerate(fs):
    t = i / 36.0
    br = S(TAU * t * 2.0)
    look = pulse(t, 0.30, 0.12) - 0.8 * pulse(t, 0.72, 0.12)
    p = Pose()
    p.loc = Vector((0, 0, 0.002 * br * H))
    p.add(spine, WORLD_X, 1.0 * br).add(uchest, WORLD_X, 2.0 + 1.5 * br)
    p.add(head, WORLD_X, -1.5 * br).add(head, WORLD_Z, 8.0 * look).add(head, WORLD_Y, 4.0 * look)
    base_idle_arms(p, br=br, sw_l=4.0 * S(TAU * t), sw_r=-4.0 * S(TAU * t))
    p.leg(True, 2.0, 4.0, -2.0).leg(False, 2.0, 4.0, -2.0)
    seq.append((f, p))
act_idle = key(seq, 'idle', True)
clamp_clip_ground(act_idle, fs, always_clamp_min_z=True, target_z=0.001)

# 2) walk (0.80s loop at 30fps, 24 steps): crisp mascot waddle-walk (ground >= 0.90 H/s, feet >= 0.05 H, gentle weight shift & head nod)
fs_w = [i + 1 for i in range(25)]
seq_w = []
for i, f in enumerate(fs_w):
    t = i / 24.0
    p = Pose()
    sway = S(TAU * t)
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
    stride_yaw = C(TAU * t)
    trans = 0.0 if (in_l or in_r) else (math.sin(math.pi * ((t - 0.40) / 0.10)) if t < 0.50 else math.sin(math.pi * ((t - 0.90) / 0.10)))
    bob = abs(S(TAU * t))
    p.loc = Vector((0.012 * sway * H, surge_w * H, (0.001 + 0.015 * trans + 0.005 * bob) * H))
    p.add(hips, WORLD_Z, -12.0 * stride_yaw - 3.5 * sway).add(hips, WORLD_Y, 3.0 * sway)
    p.add(spine, WORLD_X, 2.0).add(spine, WORLD_Z, 3.0 * stride_yaw)
    p.add(chest, WORLD_Z, 4.0 * stride_yaw)
    p.add(uchest, WORLD_X, 3.0).add(uchest, WORLD_Z, 5.0 * stride_yaw + 3.5 * sway)
    p.add(head, WORLD_X, -2.0 + 3.0 * C(TAU * (t - 0.12) * 2.0)).add(head, WORLD_Z, 2.0 * stride_yaw)

    def biped_walk_leg(t_u):
        if t_u <= 0.40:
            u = t_u / 0.40
            ul = 42.0 - 80.0 * u
            return ul, 5.0 * math.sin(math.pi * u), -2.0 + 4.0 * u
        u = (t_u - 0.40) / 0.60
        eu = u * u * (3.0 - 2.0 * u)
        swing_lift = math.sin(math.pi * u)
        ul = -38.0 + 80.0 * eu
        return ul, 5.0 + 42.0 * swing_lift, 2.0 - 4.0 * eu - 10.0 * swing_lift

    l_f, l_b, l_ft_p = biped_walk_leg(t)
    r_f, r_b, r_ft_p = biped_walk_leg((t - 0.50) % 1.0)
    p.leg(True, l_f, l_b, l_ft_p).leg(False, r_f, r_b, r_ft_p)
    arm_sw = math.cos(TAU * t)
    p.arm(True, 16.0, 34.0, 6.0, fwd_sh=-6.0 * arm_sw, fwd_ua=8.0 - 18.0 * arm_sw, fwd_la=14.0 - 8.0 * arm_sw)
    p.arm(False, 16.0, 34.0, 6.0, fwd_sh=6.0 * arm_sw, fwd_ua=8.0 + 18.0 * arm_sw, fwd_la=14.0 + 8.0 * arm_sw)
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

# 3) run (0.50s loop at 30fps, 15 steps): bouncy bipedal dash with flight phase, ground >= 3.6 H/s, body bob & head lag
fs_r = [i + 1 for i in range(16)]
seq_r = []
for i, f in enumerate(fs_r):
    t = i / 15.0
    p = Pose()
    # Left stance [0.00, 0.134] (frames 1,2,3), flight1 (0.134..0.466), Right stance [0.466, 0.601] (frames 8,9,10), flight2 (0.601..1.00)
    in_l = t <= 0.134
    in_r = 0.466 <= t <= 0.601
    air1 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.134) / 0.332))) if 0.134 < t < 0.466 else 0.0
    air2 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.601) / 0.399))) if t > 0.601 else 0.0
    air = max(air1, air2)
    compress = math.exp(-((t - 0.05) / 0.07) ** 2) + math.exp(-((t - 0.52) / 0.07) ** 2)
    # Shark faces -Y, so backward ground sweep is +Y during planted stances
    if in_l:
        surge = -0.115 + 0.230 * (t / 0.134)
    elif t < 0.466:
        u_f = (t - 0.134) / 0.332
        surge = +0.115 - 0.230 * (u_f * u_f * (3.0 - 2.0 * u_f))
    elif in_r:
        surge = -0.115 + 0.230 * ((t - 0.466) / 0.135)
    else:
        u_f = (t - 0.601) / 0.399
        surge = +0.115 - 0.230 * (u_f * u_f * (3.0 - 2.0 * u_f))
    p.loc = Vector((0, surge * H, (0.002 + 0.105 * air - 0.006 * compress) * H))
    sway = S(TAU * t)
    stride_yaw = C(TAU * (t - 0.04))
    p.add(hips, WORLD_Z, -16.0 * stride_yaw - 3.0 * sway)
    p.add(spine, WORLD_X, 3.0 + 2.0 * compress - 2.0 * air).add(spine, WORLD_Z, 4.0 * stride_yaw)
    p.add(chest, WORLD_Z, 5.0 * stride_yaw).add(uchest, WORLD_X, 4.0 + 2.0 * compress - 2.0 * air).add(uchest, WORLD_Z, 7.0 * stride_yaw + 3.0 * sway)
    p.add(head, WORLD_X, -3.0 + 3.5 * C(TAU * (t - 0.18) * 2.0))

    def biped_run_leg(t_u, st_span):
        if t_u <= st_span:
            u = t_u / st_span
            ul = 44.0 - 82.0 * u
            return ul, 3.0 * math.sin(math.pi * u), -3.0 + 6.0 * u
        u = (t_u - st_span) / (1.0 - st_span)
        eu = u * u * (3.0 - 2.0 * u)
        lift = math.sin(math.pi * u)
        ul = -38.0 + 82.0 * eu + 24.0 * lift
        return ul, 3.0 + 34.0 * lift, 3.0 - 6.0 * eu - 8.0 * lift

    l_f, l_b, l_ft_p = biped_run_leg(t, 0.134)
    r_f, r_b, r_ft_p = biped_run_leg((t - 0.466) % 1.0, 0.135)
    p.leg(True, l_f, l_b, l_ft_p).leg(False, r_f, r_b, r_ft_p)
    arm_sw = C(TAU * (t - 0.04))
    p.arm(True, 14.0, 30.0, 4.0, fwd_sh=-6.0 * arm_sw, fwd_ua=14.0 - 20.0 * arm_sw, fwd_la=22.0 - 8.0 * arm_sw)
    p.arm(False, 14.0, 30.0, 4.0, fwd_sh=6.0 * arm_sw, fwd_ua=14.0 + 20.0 * arm_sw, fwd_la=22.0 + 8.0 * arm_sw)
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

# 4) box_01 (1.10s one-shot, 22 steps): distributed spine twist wind-up -> forward shark punch -> clean recover
fs = frames(1.10, 22)
seq = []
for i, f in enumerate(fs):
    t = i / 22.0
    p = Pose()
    if t < 0.30:
        u = math.sin(math.pi * 0.5 * (t / 0.30))
        p.loc = Vector((0, 0.015 * u * H, -0.015 * u * H))
        p.add(spine, WORLD_X, 6.0 * u).add(spine, WORLD_Z, -5.0 * u).add(chest, WORLD_Z, -6.0 * u).add(uchest, WORLD_Z, -7.0 * u)
        p.arm(True, 14.0, 32.0, 4.0, fwd_ua=20.0 * u, fwd_la=35.0 * u)
        p.arm(False, 14.0, 32.0, 4.0, fwd_ua=-14.0 * u, fwd_la=30.0 * u)
        p.leg(True, 16.0 * u, 28.0 * u, -12.0 * u).leg(False, 10.0 * u, 20.0 * u, -10.0 * u)
    elif t < 0.62:
        u = math.sin(math.pi * ((t - 0.30) / 0.32))
        p.loc = Vector((0, -0.045 * u * H, -0.008 * H))
        p.add(spine, WORLD_X, 6.0 * u).add(spine, WORLD_Z, 6.0 * u).add(chest, WORLD_X, 6.0 * u).add(chest, WORLD_Z, 7.0 * u).add(uchest, WORLD_X, 6.0 * u).add(uchest, WORLD_Z, 9.0 * u)
        p.add(head, WORLD_X, -10.0 * u).add(head, WORLD_Z, -14.0 * u)
        p.arm(True, 16.0, 36.0, 6.0, fwd_ua=-12.0 * u, fwd_la=18.0 * u)
        p.arm(False, 12.0, 22.0, 4.0, fwd_sh=16.0 * u, fwd_ua=32.0 * u, fwd_la=16.0 * u)
        p.leg(True, 14.0, 24.0, -10.0).leg(False, -12.0 * u, 16.0, -4.0)
    else:
        u = 1.0 - (t - 0.62) / 0.38
        p.loc = Vector((0, 0, -0.008 * u * H))
        p.add(uchest, WORLD_X, 6.0 * u)
        base_idle_arms(p, sw_l=8.0 * u, sw_r=14.0 * u)
        p.leg(True, 10.0 * u, 20.0 * u, -10.0 * u).leg(False, 4.0 * u, 10.0 * u, -4.0 * u)
    seq.append((f, p))
act_box = key(seq, 'box_01', False)
clamp_clip_ground(act_box, fs, always_clamp_min_z=False)

# 5) cast_a_spell (1.50s one-shot, 24 steps): crouch gather -> raise arms & summon glow -> soft lower
fs = frames(1.50, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    p = Pose()
    if t < 0.30:
        u = math.sin(math.pi * 0.5 * (t / 0.30))
        p.loc = Vector((0, 0, -0.015 * u * H))
        p.add(spine, WORLD_X, 8.0 * u).add(uchest, WORLD_X, 8.0 * u).add(head, WORLD_X, 6.0 * u)
        p.arm(True, 16.0, 32.0, 4.0, fwd_ua=20.0 * u, fwd_la=24.0 * u)
        p.arm(False, 16.0, 32.0, 4.0, fwd_ua=20.0 * u, fwd_la=24.0 * u)
        p.leg(True, 16.0 * u, 30.0 * u, -14.0 * u).leg(False, 16.0 * u, 30.0 * u, -14.0 * u)
    elif t < 0.72:
        u = math.sin(math.pi * ((t - 0.30) / 0.42))
        p.loc = Vector((0, 0, (-0.015 * (1.0 - u) + 0.015 * u) * H))
        p.add(spine, WORLD_X, 8.0 * (1.0 - u) - 4.0 * u).add(uchest, WORLD_X, 8.0 * (1.0 - u) - 6.0 * u)
        p.add(head, WORLD_X, -10.0 * u)
        # Smooth open arm raise (~25 deg up above horizontal via Shoulder + UpperArm) -> zero armpit pinch!
        p.arm(True, 16.0 - 28.0 * u, 32.0 - 42.0 * u, 4.0, fwd_ua=22.0, fwd_la=18.0)
        p.arm(False, 16.0 - 28.0 * u, 32.0 - 42.0 * u, 4.0, fwd_ua=22.0, fwd_la=18.0)
        p.leg(True, 16.0 * (1.0 - u), 24.0 * (1.0 - u), -10.0 * (1.0 - u))
        p.leg(False, 16.0 * (1.0 - u), 24.0 * (1.0 - u), -10.0 * (1.0 - u))
    else:
        u = 1.0 - (t - 0.72) / 0.28
        base_idle_arms(p, sw_l=12.0 * u, sw_r=12.0 * u)
        p.leg(True, 2.0, 4.0, -2.0).leg(False, 2.0, 4.0, -2.0)
    seq.append((f, p))
act_cast = key(seq, 'cast_a_spell', False)
clamp_clip_ground(act_cast, fs, always_clamp_min_z=False)

# 6) hit_to_body_01 (0.65s one-shot, 16 steps): distributed spine recoil backward, arms flinch, feet rooted
fs = frames(0.65, 16)
seq = []
for i, f in enumerate(fs):
    t = i / 16.0
    env = math.sin(math.pi * min(1.0, t / 0.35)) if t < 0.35 else math.sin(math.pi * 0.5 * (1.0 - (t - 0.35) / 0.65))
    p = Pose()
    p.loc = Vector((0, 0.025 * env * H, -0.005 * env * H))
    p.add(hips, WORLD_X, -4.0 * env).add(spine, WORLD_X, -5.0 * env).add(chest, WORLD_X, -5.0 * env).add(uchest, WORLD_X, -4.0 * env)
    p.add(neck, WORLD_X, -4.0 * env).add(head, WORLD_X, -6.0 * env)
    p.arm(True, 12.0 - 8.0 * env, 32.0 - 16.0 * env, 4.0, fwd_ua=-14.0 * env)
    p.arm(False, 12.0 - 8.0 * env, 32.0 - 16.0 * env, 4.0, fwd_ua=-14.0 * env)
    p.leg(True, 12.0 * env, 20.0 * env, -8.0 * env).leg(False, 12.0 * env, 20.0 * env, -8.0 * env)
    seq.append((f, p))
act_hit = key(seq, 'hit_to_body_01', False)
clamp_clip_ground(act_hit, fs, always_clamp_min_z=False)

# 7) defeat_02 (1.30s one-shot, 26 steps, holds on last frame): tip forward onto belly/face cleanly, min_z ~ 0.01 H, top_min <= 0.60
fs = frames(1.30, 26)
seq = []
for i, f in enumerate(fs):
    t = i / 26.0
    p = Pose()
    if t < 0.28:
        u = math.sin(math.pi * 0.5 * (t / 0.28))
        p.loc = Vector((0, 0, -0.012 * u * H))
        p.add(spine, WORLD_X, 6.0 * u).add(head, WORLD_X, 10.0 * u)
        base_idle_arms(p, sw_l=-10.0 * u, sw_r=-10.0 * u)
        p.leg(True, 16.0 * u, 28.0 * u, -12.0 * u).leg(False, 16.0 * u, 28.0 * u, -12.0 * u)
    else:
        u = min(1.0, (t - 0.28) / 0.58)
        e = u * u * (3.0 - 2.0 * u)
        # Pitch Hips FORWARD (+92 deg around +X -> lies flat belly-down, dorsal fin profile low -> top_min <= 0.60!)
        p.add(hips, WORLD_X, 92.0 * e)
        p.loc = Vector((0, -0.14 * e * H, (0.20 * e - 0.012 * (1.0 - e)) * H))
        p.add(spine, WORLD_X, 6.0 * (1.0 - e) - 4.0 * e).add(uchest, WORLD_X, -4.0 * e).add(head, WORLD_X, 10.0 * (1.0 - e) - 10.0 * e)
        p.arm(True, 14.0 - 10.0 * e, 30.0 - 16.0 * e, 4.0, fwd_ua=20.0 * e, fwd_la=14.0 * e)
        p.arm(False, 14.0 - 10.0 * e, 30.0 - 16.0 * e, 4.0, fwd_ua=20.0 * e, fwd_la=14.0 * e)
        p.leg(True, 16.0 * (1.0 - e) - 10.0 * e, 28.0 * (1.0 - e) + 14.0 * e, -12.0 * (1.0 - e) + 12.0 * e)
        p.leg(False, 16.0 * (1.0 - e) - 14.0 * e, 28.0 * (1.0 - e) + 10.0 * e, -12.0 * (1.0 - e) + 12.0 * e)
    seq.append((f, p))
act_defeat = key(seq, 'defeat_02', False)
clamp_clip_ground(act_defeat, fs, always_clamp_min_z=False, target_z=0.005)
# Ensure last frame rests right on ground (0..0.02 H)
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

# 8) cheer (1.40s loop, 28 steps): two joyful hops + smooth high wave arms
fs = frames(1.40, 28)
seq = []
for i, f in enumerate(fs):
    t = i / 28.0
    p = Pose()
    hop = max(0.0, math.sin(TAU * t * 2.0))
    wave = math.sin(TAU * t * 4.0)
    p.loc = Vector((0, 0, (0.14 * hop - 0.004 * (1.0 - hop)) * H))
    p.add(uchest, WORLD_X, -4.0 * hop).add(head, WORLD_X, -8.0 * hop).add(head, WORLD_Z, 8.0 * wave)
    p.arm(True, 16.0 - 28.0 * hop, 32.0 - 38.0 * hop + 8.0 * wave, 4.0, fwd_ua=14.0)
    p.arm(False, 16.0 - 28.0 * hop, 32.0 - 38.0 * hop - 8.0 * wave, 4.0, fwd_ua=14.0)
    p.leg(True, 6.0 * (1.0 - hop), 14.0 * (1.0 - hop), -6.0 * (1.0 - hop))
    p.leg(False, 6.0 * (1.0 - hop), 14.0 * (1.0 - hop), -6.0 * (1.0 - hop))
    seq.append((f, p))
act_cheer = key(seq, 'cheer', True)
clamp_clip_ground(act_cheer, fs, always_clamp_min_z=False)

# 9) laugh_01 (1.20s loop, 24 steps): bouncy chuckles, gentle forward chuckle bow without sinking
fs = frames(1.20, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    p = Pose()
    ch = 0.5 + 0.5 * S(TAU * t * 4.0)
    p.loc = Vector((0, 0, (-0.008 * ch) * H))
    p.add(spine, WORLD_X, 6.0 + 4.0 * ch).add(uchest, WORLD_X, 4.0 + 6.0 * ch).add(head, WORLD_X, -8.0 + 8.0 * ch)
    p.arm(True, 16.0, 32.0 - 8.0 * ch, 6.0, fwd_ua=18.0 + 10.0 * ch, fwd_la=24.0)
    p.arm(False, 16.0, 32.0 - 8.0 * ch, 6.0, fwd_ua=18.0 + 10.0 * ch, fwd_la=24.0)
    p.leg(True, 12.0 * ch, 24.0 * ch, -12.0 * ch).leg(False, 12.0 * ch, 24.0 * ch, -12.0 * ch)
    seq.append((f, p))
act_laugh = key(seq, 'laugh_01', True)
clamp_clip_ground(act_laugh, fs, always_clamp_min_z=True, target_z=0.002)

# 10) sit (3.20s loop, 24 steps): sit/cuddle softly on floor (sleep/eat pose), legs forward, nodding gently
fs = frames(3.20, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    br = S(TAU * t * 2.0)
    p = Pose()
    p.loc = Vector((0, 0, -0.025 * H))
    p.add(spine, WORLD_X, 10.0 + 2.0 * br).add(uchest, WORLD_X, 10.0 + 2.0 * br)
    p.add(head, WORLD_X, 14.0 + 3.0 * br).add(head, WORLD_Z, 4.0 * S(TAU * t))
    p.arm(True, 16.0, 34.0, 8.0, fwd_ua=18.0, fwd_la=14.0)
    p.arm(False, 16.0, 34.0, 8.0, fwd_ua=18.0, fwd_la=14.0)
    p.leg(True, 42.0, 14.0, 6.0, out_x=12.0).leg(False, 42.0, 14.0, 6.0, out_x=12.0)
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
        p.add(spine, WORLD_X, 8.0 * u).add(uchest, WORLD_X, 6.0 * u)
        base_idle_arms(p, sw_l=-10.0 * u, sw_r=-10.0 * u)
        p.leg(True, 16.0 * u, 28.0 * u, -12.0 * u).leg(False, 16.0 * u, 28.0 * u, -12.0 * u)
    elif t < 0.78:
        u = math.sin(math.pi * ((t - 0.25) / 0.53))
        p.loc = Vector((0, 0, (0.22 * u - 0.012 * (1.0 - u)) * H))
        p.add(uchest, WORLD_X, -4.0 * u).add(head, WORLD_X, -8.0 * u)
        p.arm(True, 16.0 - 22.0 * u, 32.0 - 34.0 * u, 4.0, fwd_ua=12.0)
        p.arm(False, 16.0 - 22.0 * u, 32.0 - 34.0 * u, 4.0, fwd_ua=12.0)
        p.leg(True, 16.0 * (1.0 - u) - 10.0 * u, 28.0 * (1.0 - u) + 16.0 * u, -12.0 * (1.0 - u) + 10.0 * u)
        p.leg(False, 16.0 * (1.0 - u) - 10.0 * u, 28.0 * (1.0 - u) + 16.0 * u, -12.0 * (1.0 - u) + 10.0 * u)
    else:
        u = 1.0 - (t - 0.78) / 0.22
        p.loc = Vector((0, 0, -0.008 * u * H))
        base_idle_arms(p)
        p.leg(True, 10.0 * u, 20.0 * u, -10.0 * u).leg(False, 10.0 * u, 20.0 * u, -10.0 * u)
    seq.append((f, p))
act_jump = key(seq, 'jump', False)
clamp_clip_ground(act_jump, fs, always_clamp_min_z=False)

# 12) swim (1.20s loop, 24 steps): buoyant shark breaststroke above ground (zero underground sink!)
fs = frames(1.20, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    p = Pose()
    stroke = S(TAU * t)
    push = C(TAU * t)
    p.loc = Vector((0, 0, (0.045 + 0.02 * stroke) * H))
    p.add(spine, WORLD_X, 16.0).add(uchest, WORLD_X, 14.0).add(head, WORLD_X, -20.0)
    p.arm(True, 14.0 - 12.0 * stroke, 28.0 - 16.0 * stroke, 6.0, fwd_ua=20.0 * push, fwd_la=14.0)
    p.arm(False, 14.0 - 12.0 * stroke, 28.0 - 16.0 * stroke, 6.0, fwd_ua=20.0 * push, fwd_la=14.0)
    p.leg(True, -14.0 + 12.0 * stroke, 16.0 - 8.0 * push, 6.0)
    p.leg(False, -14.0 - 12.0 * stroke, 16.0 + 8.0 * push, 6.0)
    seq.append((f, p))
act_swim = key(seq, 'swim', True)
clamp_clip_ground(act_swim, fs, always_clamp_min_z=False)

# 13) look_around (2.80s loop, 28 steps): distributed neck/chest/head glances left & right
fs = frames(2.80, 28)
seq = []
for i, f in enumerate(fs):
    t = i / 28.0
    lk = pulse(t, 0.25, 0.10) - pulse(t, 0.72, 0.10)
    p = Pose()
    p.add(uchest, WORLD_X, 2.0).add(uchest, WORLD_Z, 10.0 * lk)
    p.add(neck, WORLD_Z, 8.0 * lk)
    p.add(head, WORLD_Z, 14.0 * lk).add(head, WORLD_Y, 5.0 * lk)
    base_idle_arms(p, sw_l=4.0 * lk, sw_r=-4.0 * lk)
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
