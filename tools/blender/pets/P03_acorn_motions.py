"""P03_acorn (橡果刺猬) — 蒙皮重分 + 全 9 个动作精修 / Reskin & Animation Overhaul.

用法:
  blender.exe -b --factory-startup --python-exit-code 1 -P pet_motions.py -- <in.fbx> <out.fbx>

P03_acorn 骨架与结构特点（实测 P03_acorn_in.fbx，H=1.000，+Y 为真实面朝方向）：
- 顶点总数 11281（与游戏内 P03_acorn.fbx 完全一致）；comp 1..32（共 32 个小组件，z=0.52..0.94）是
  帽檐、护目镜框/镜片、侧扣（含 comp 18/19/27/28，附着于 comp 1/2/14 护目镜上）及背壳刺鳞片。
  全部 32 个组件均属于头部帽壳（tripo::Head_2），保留全部 11281 顶点并 1.0 刚性绑定到 Head_2。
- 实际有 6 条腿：
  1) 前双腿 FL/FR（x≈±0.125, y≈+0.221, z=0..0.228）：tripo::0_Left/Right_Limb_0..3（挂在 bone_1 下）
  2) 中内双腿 BL_in/BR_in（x≈±0.094, y≈-0.072, z=0..0.170）：tripo::1_Left/Right_Limb_0..2（挂在 bone_1 下）
     注意 Tripo 原权重错误地把 BR_in（+X）几乎全绑给了 1_Left_Limb_2（-X），本脚本已按左右分明重分。
  3) 后外双腿 OutR（x≈+0.24, y≈-0.13, z=0..0.36）与 OutL（x≈-0.26, y≈-0.15, z=0..0.30）：
     OutR 对应 bone_23..26（挂在 Spine_0 下），OutL 无独立骨骼故温和随 1_Left_Limb_0/1 协同，顶部平稳过渡进躯干。
- 蒙皮策略：
  * 胸腹过渡带加宽（z=0.14..0.34），前胸外缘不硬切在 bone_1/Head_0 上，避免攻击/受击抬头拉伸。
  * Spine_0/1 收敛至后臀与小短尾（y<-0.06, |x|<0.22；Spine_1 仅管 y<-0.28, |x|<0.11 短尾尖），防止低头吃食背壳撕裂。
- 动作说明（世界轴右手法则：+X=SIDE，+pitch 将向下腿向前抬 / 将向上头向后仰；-pitch 将向下腿向后摆 / 将向上头向前低）。
"""
import math
import sys
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

argv = sys.argv[sys.argv.index('--') + 1:]
SRC, OUT = argv[0], argv[1]
FPS = 24

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH' and any(m.type == 'ARMATURE' for m in o.modifiers)]


def bone_by(name):
    return arm.data.bones.get(name)


root = bone_by('tripo::Root')
chassis = bone_by('bone_1')
head0 = bone_by('tripo::Head_0')
head1 = bone_by('tripo::Head_1')
head2 = bone_by('tripo::Head_2')
ear_l = bone_by('bone_18')
ear_r = bone_by('bone_19')
spine0 = bone_by('tripo::Spine_0')
spine1 = bone_by('tripo::Spine_1')
outr_chain = [bone_by(n) for n in ('bone_23', 'bone_24', 'bone_25', 'bone_26')]

fl_chain = [bone_by(f'tripo::0_Left_Limb_{i}') for i in range(4)]
fr_chain = [bone_by(f'tripo::0_Right_Limb_{i}') for i in range(4)]
bl_chain = [bone_by(f'tripo::1_Left_Limb_{i}') for i in range(3)]
br_chain = [bone_by(f'tripo::1_Right_Limb_{i}') for i in range(3)]

# Evaluate idle f1 ground & H
arm.animation_data_create()
orig_walk = next((a for a in bpy.data.actions if 'walk' in a.name.lower()), None)
idle_act = next((a for a in bpy.data.actions if 'idle' in a.name.lower()), None)
if idle_act:
    arm.animation_data.action = idle_act
    bpy.context.scene.frame_set(int(idle_act.frame_range[0]))
else:
    bpy.context.scene.frame_set(1)
bpy.context.view_layer.update()

dg = bpy.context.evaluated_depsgraph_get()
rest_z = []
muzzle_idx = []
all_idx = 0
for o in meshes:
    ev = o.evaluated_get(dg)
    me = ev.to_mesh()
    mw = o.matrix_world
    for vi, v in enumerate(me.vertices):
        wp = mw @ v.co
        rest_z.append(wp.z)
        if wp.y > 0.44 and 0.45 < wp.z < 0.65:
            muzzle_idx.append((o.name, vi))
    ev.to_mesh_clear()
ground = min(rest_z)
H = max(rest_z) - ground
print(f'P03_acorn H={H:.4f} ground={ground:.4f} real_muzzle_verts={len(muzzle_idx)}')

arm.animation_data.action = None
for pb in arm.pose.bones:
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.rotation_euler = (0, 0, 0)
    pb.location = (0, 0, 0)
    pb.scale = (1, 1, 1)
bpy.context.scene.frame_set(1)
bpy.context.view_layer.update()


# ---------- 1. Smooth Reskinning ----------
def smoothstep(edge0, edge1, x):
    if edge1 < edge0:
        t = np.clip((edge0 - x) / max(edge0 - edge1, 1e-8), 0.0, 1.0)
    else:
        t = np.clip((x - edge0) / max(edge1 - edge0, 1e-8), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def seg_dist_pts(pts, a, b):
    ab = b - a
    l2 = float(np.dot(ab, ab))
    if l2 < 1e-10:
        return np.linalg.norm(pts - a[None, :], axis=1)
    t = np.clip(((pts - a[None, :]) @ ab) / l2, 0.0, 1.0)
    proj = a[None, :] + t[:, None] * ab[None, :]
    return np.linalg.norm(pts - proj, axis=1)


arm_mw = arm.matrix_world
segs = {}
for b in arm.data.bones:
    h_w = np.array(arm_mw @ b.head_local, dtype=np.float64)
    t_w = np.array(arm_mw @ b.tail_local, dtype=np.float64)
    segs[b.name] = (h_w, t_w)


def reskin_mesh(m_obj):
    me = m_obj.data
    n_verts = len(me.vertices)
    mw = np.array(m_obj.matrix_world, dtype=np.float64)
    co = np.array([v.co for v in me.vertices], dtype=np.float64)
    co = co @ mw[:3, :3].T + mw[:3, 3]

    b_names = [b.name for b in arm.data.bones]
    b_idx = {n: i for i, n in enumerate(b_names)}
    n_bones = len(b_names)
    for bn in b_names:
        if bn not in m_obj.vertex_groups:
            m_obj.vertex_groups.new(name=bn)

    adj = [[] for _ in range(n_verts)]
    for e in me.edges:
        a, b = int(e.vertices[0]), int(e.vertices[1])
        dist = float(np.linalg.norm(co[a] - co[b]))
        ew = 1.0 / max(dist, 0.005)
        adj[a].append((b, ew))
        adj[b].append((a, ew))

    seen = [False] * n_verts
    comps = []
    for i in range(n_verts):
        if seen[i]:
            continue
        q = [i]
        seen[i] = True
        ci = []
        while q:
            u = q.pop()
            ci.append(u)
            for nb, _ in adj[u]:
                if not seen[nb]:
                    seen[nb] = True
                    q.append(nb)
        comps.append(ci)
    comps.sort(key=len, reverse=True)

    W = np.zeros((n_verts, n_bones), dtype=np.float64)

    # All 32 upper cap / goggles / quill-scale components stay 100% rigid on tripo::Head_2
    h2_i = b_idx['tripo::Head_2']
    for ci in comps[1:]:
        idx = np.array(ci, dtype=np.int64)
        W[idx, h2_i] = 1.0

    # Comp 0 (9163 verts): torso / shell / face + 6 legs cleanly partitioned
    idx0 = np.array(comps[0], dtype=np.int64)
    pts0 = co[idx0]
    x, y, z = pts0[:, 0], pts0[:, 1], pts0[:, 2]

    # Torso & shell:
    # Wide vertical arc bone_1 -> Head_0 -> Head_1 -> Head_2 across z=0.14..0.72.
    # Keep Spine_0/1 low & rear (y<-0.06, z<0.42; Spine_1 only y<-0.36, |x|<0.06) so Head_1 pitch in eat never tears upper quills.
    w_s0_base = (1.0 - smoothstep(-0.22, +0.04, y)) * (1.0 - smoothstep(0.28, 0.42, z))
    w_s1_base = w_s0_base * smoothstep(-0.32, -0.40, y) * (1.0 - smoothstep(0.04, 0.09, np.abs(x))) * 0.70
    w_s0 = np.clip(w_s0_base - w_s1_base, 0.0, 1.0)

    # Keep bone_1 on lower belly interior (away from extreme chest front y>0.26) so Head_0 tilt never shears chest!
    w_ch = (1.0 - smoothstep(0.14, 0.34, z)) * (1.0 - 0.55 * smoothstep(0.20, 0.36, y)) * (1.0 - 0.65 * w_s0_base)
    t_h0 = (1.0 - w_ch) * (1.0 - smoothstep(0.28, 0.54, z)) * (1.0 - 0.65 * w_s0_base)
    t_h1 = smoothstep(0.26, 0.50, z) * (1.0 - smoothstep(0.52, 0.70, z)) * (1.0 - 0.30 * w_s0_base)
    t_h2 = smoothstep(0.48, 0.68, z)

    W[idx0, b_idx['bone_1']] += w_ch
    W[idx0, b_idx['tripo::Head_0']] += t_h0
    W[idx0, b_idx['tripo::Head_1']] += t_h1
    W[idx0, b_idx['tripo::Head_2']] += t_h2
    W[idx0, b_idx['tripo::Spine_0']] += w_s0
    W[idx0, b_idx['tripo::Spine_1']] += w_s1_base

    # Light ear-tip blend (bone_18 L, bone_19 R) at ears (y>0.05, |x|>0.22)
    w_el = smoothstep(-0.22, -0.33, x) * smoothstep(0.04, 0.24, y) * smoothstep(0.45, 0.62, z) * (1.0 - smoothstep(0.68, 0.78, z)) * 0.45
    w_er = smoothstep(+0.22, +0.33, x) * smoothstep(0.04, 0.24, y) * smoothstep(0.45, 0.62, z) * (1.0 - smoothstep(0.68, 0.78, z)) * 0.45
    W[idx0, :] *= (1.0 - (w_el + w_er)[:, None])
    W[idx0, b_idx['bone_18']] += w_el
    W[idx0, b_idx['bone_19']] += w_er

    # Normalize torso before legs so legs blend smoothly on top of unit weights
    W[idx0] /= np.maximum(W[idx0].sum(axis=1, keepdims=True), 1e-8)

    # 6-Leg Capsule Reskinning on Comp 0
    limb_specs = [
        (
            [b.name for b in fl_chain],
            (x < -0.02) & (y > +0.06) & (z < 0.28),
            smoothstep(-0.04, -0.09, x) * smoothstep(0.08, 0.16, y),
            0.16, 0.26, 0.13,
        ),
        (
            [b.name for b in fr_chain],
            (x > +0.02) & (y > +0.06) & (z < 0.28),
            smoothstep(+0.04, +0.09, x) * smoothstep(0.08, 0.16, y),
            0.16, 0.26, 0.13,
        ),
        (
            [b.name for b in bl_chain],
            (((x < -0.01) & (x > -0.182) & (y < +0.05) & (y > -0.18) & (z < 0.23))
             | ((x <= -0.182) & (x > -0.34) & (y < -0.03) & (y > -0.26) & (z < 0.32))),
            np.where(
                x <= -0.182,
                smoothstep(-0.182, -0.225, x) * smoothstep(-0.26, -0.20, y) * smoothstep(-0.02, -0.08, y),
                smoothstep(-0.025, -0.065, x) * smoothstep(+0.04, -0.02, y) * smoothstep(-0.17, -0.11, y),
            ),
            0.18, 0.30, 0.14,
        ),
        (
            [b.name for b in br_chain],
            (x > +0.01) & (x < +0.175) & (y < +0.05) & (y > -0.18) & (z < 0.23),
            smoothstep(+0.025, +0.065, x) * smoothstep(+0.04, -0.02, y) * smoothstep(-0.17, -0.11, y),
            0.14, 0.23, 0.11,
        ),
        (
            [b.name for b in outr_chain],
            (x >= +0.182) & (x < +0.34) & (y < -0.03) & (y > -0.26) & (z < 0.34),
            smoothstep(+0.182, +0.215, x) * smoothstep(-0.26, -0.20, y) * smoothstep(-0.02, -0.07, y),
            0.22, 0.34, 0.185,
        ),
    ]

    for ch_names, mask, in_fade, z_lo, z_hi, z_full in limb_specs:
        if not mask.any():
            continue
        l_rows = np.where(mask)[0]
        l_pts = pts0[l_rows]
        if ch_names[0] == 'tripo::1_Left_Limb_0':
            l_pts_eff = l_pts.copy()
            is_outl = l_pts_eff[:, 0] <= -0.182
            l_pts_eff[is_outl, 0] = -0.100
            l_pts_eff[is_outl, 1] = -0.070
            l_dists = np.stack([seg_dist_pts(l_pts_eff, *segs[bn]) for bn in ch_names], axis=1)
        else:
            l_dists = np.stack([seg_dist_pts(l_pts, *segs[bn]) for bn in ch_names], axis=1)
        l_raw = np.exp(-(l_dists / 0.062) ** 2)
        for k in range(1, len(ch_names)):
            z_j = float(segs[ch_names[k]][0][2])
            l_raw[:, k] *= smoothstep(z_j + 0.020, z_j - 0.045, l_pts[:, 2])
        # Both OutL (1_Left_Limb_0) and OutR (bone_23) ride rigidly on their proximal hip bone below body blend
        # so zero mid-shaft knee kink or bone_24 tear occurs.
        if ch_names[0] == 'tripo::1_Left_Limb_0':
            outl_m = l_pts[:, 0] <= -0.182
            l_raw[outl_m, 0] = 1.0
            l_raw[outl_m, 1:] = 0.0
        elif ch_names[0] == 'bone_23':
            l_raw[:, 0] = 1.0
            l_raw[:, 1:] = 0.0
        l_raw /= np.maximum(l_raw.sum(axis=1, keepdims=True), 1e-8)

        z_fade = 1.0 - smoothstep(z_lo, z_hi, l_pts[:, 2])
        leg_blend = np.where(l_pts[:, 2] < z_full, 1.0, np.clip(z_fade * in_fade[l_rows], 0.0, 1.0))

        g_rows = idx0[l_rows]
        W[g_rows] *= (1.0 - leg_blend[:, None])
        for k, bn in enumerate(ch_names):
            W[g_rows, b_idx[bn]] += leg_blend * l_raw[:, k]

    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    is_comp0 = np.zeros(n_verts, dtype=bool)
    is_comp0[idx0] = True
    for p_idx in range(20):
        W_next = W.copy()
        for i in range(n_verts):
            if not is_comp0[i]:
                continue
            if p_idx >= 10 and co[i, 2] < 0.085:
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

    # Top-4 pruning
    W[W < 0.005] = 0.0
    if n_bones > 4:
        top4 = np.argpartition(-W, 4, axis=1)[:, :4]
        W_pruned = np.zeros_like(W)
        rows = np.arange(n_verts)[:, None]
        W_pruned[rows, top4] = W[rows, top4]
        W = W_pruned
    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    vg_by_idx = [m_obj.vertex_groups[bn] for bn in b_names]
    all_v = list(range(n_verts))
    for vg in vg_by_idx:
        vg.remove(all_v)
    for i in range(n_verts):
        nz = np.where(W[i] > 1e-5)[0]
        for j in nz:
            vg_by_idx[j].add([i], float(W[i, j]), 'REPLACE')
    print(f'Reskinned {m_obj.name}: {n_verts} verts across {len(comps)} components')


for m_obj in meshes:
    reskin_mesh(m_obj)

# ---------- 2. Animation Helpers ----------
WORLD_SIDE = Vector((1, 0, 0))
WORLD_FWD = Vector((0, 1, 0))
WORLD_UP = Vector((0, 0, 1))

bone_m_inv = {b.name: (arm_mw @ b.matrix_local).to_3x3().normalized().inverted() for b in arm.data.bones}


class Pose:
    def __init__(self):
        self.rot = {}
        self.scale = {}
        self.loc = Vector((0, 0, 0))

    def add(self, bone, world_axis, deg):
        if bone is None or abs(deg) < 1e-5:
            return self
        ax_local = (bone_m_inv[bone.name] @ world_axis).normalized()
        q = Quaternion(ax_local, math.radians(deg))
        prev = self.rot.get(bone.name)
        self.rot[bone.name] = q @ prev if prev is not None else q
        return self

    def set_world_scale(self, bone, sx, sy, sz):
        if bone is None:
            return self
        R = (arm_mw @ bone.matrix_local).to_3x3()
        D = R.inverted() @ Matrix.Diagonal((sx, sy, sz)) @ R
        self.scale[bone.name] = Vector((D[0][0], D[1][1], D[2][2]))
        return self


def key(seq, name, loop=True):
    has_scale = any(p.scale for _, p in seq)
    act = bpy.data.actions.new(name=name)
    act.use_fake_user = True
    arm.animation_data.action = act
    for f, p in seq:
        for pb in arm.pose.bones:
            pb.rotation_mode = 'QUATERNION'
            pb.rotation_quaternion = p.rot.get(pb.name, Quaternion((1, 0, 0, 0)))
            pb.location = bone_m_inv[pb.name] @ p.loc if pb.name == root.name else Vector((0, 0, 0))
            if has_scale:
                pb.scale = p.scale.get(pb.name, Vector((1, 1, 1)))
            pb.keyframe_insert('rotation_quaternion', frame=f, group=pb.name)
            if pb.name == root.name:
                pb.keyframe_insert('location', frame=f, group=pb.name)
            if has_scale:
                pb.keyframe_insert('scale', frame=f, group=pb.name)
    if loop:
        for fc in act.fcurves:
            fc.modifiers.new('CYCLES')
    return act


def bend_chain(p, ch, pitch0, pitch1, pitch2=0.0):
    if ch[0]:
        p.add(ch[0], WORLD_SIDE, pitch0)
    if len(ch) > 1 and ch[1]:
        p.add(ch[1], WORLD_SIDE, pitch1)
    if len(ch) > 2 and ch[2]:
        p.add(ch[2], WORLD_SIDE, pitch2)


def set_all_legs(p, fp0, fp1, fp2, bp0, bp1, bp2, sp0_p=0.0, override_outr=None):
    bend_chain(p, fl_chain, fp0, fp1, fp2)
    bend_chain(p, fr_chain, fp0, fp1, fp2)
    bend_chain(p, bl_chain, bp0, bp1, bp2)
    bend_chain(p, br_chain, bp0, bp1, bp2)
    # OutR is weighted 100% to bone_23 so it swings cleanly without internal bone_24 shear
    if outr_chain[0]:
        p.add(outr_chain[0], WORLD_SIDE, override_outr if override_outr is not None else (bp0 * 0.42 - sp0_p))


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

acts = []

# ---------- 3. Rewrite All 9 Motions ----------

# 1) idle (4.0s loop, 36 steps): gentle quill breathing, head tilt, ear twitch, tiny tail wag
fs = frames(4.0, 36)
seq = []
for i, f in enumerate(fs):
    t = i / 36.0
    br = S(TAU * t * 2.0)
    look = pulse(t, 0.30, 0.11) - 0.7 * pulse(t, 0.74, 0.10)
    p = Pose()
    p.add(head0, WORLD_SIDE, 1.5 * br).add(head0, WORLD_UP, 3.0 * look)
    p.add(head1, WORLD_SIDE, 2.0 * br).add(head1, WORLD_UP, 5.5 * look).add(head1, WORLD_FWD, 5.0 * look)
    p.add(head2, WORLD_SIDE, 1.2 * br)
    p.add(spine0, WORLD_SIDE, -1.2 * br).add(spine0, WORLD_UP, 3.5 * S(TAU * t * 2.0))
    p.add(spine1, WORLD_UP, 10.0 * S(TAU * t * 2.0 - 0.5))
    flick_l = pulse(t, 0.22, 0.03)
    flick_r = pulse(t, 0.68, 0.03)
    p.add(ear_l, WORLD_SIDE, 6.0 * flick_l).add(ear_l, WORLD_FWD, -6.0 * flick_l)
    p.add(ear_r, WORLD_SIDE, 6.0 * flick_r).add(ear_r, WORLD_FWD, +6.0 * flick_r)
    seq.append((f, p))
acts.append(key(seq, 'idle', True))

# 2) run (0.50s loop at 30fps, 15 steps): round bouncy gallop (FL+FR / BL+BR with flight arc, ground >= 4.5 H/s, paws >= 0.10 H)
fs = [i + 1 for i in range(16)]
seq = []
for i, f in enumerate(fs):
    t = i / 15.0
    p = Pose()
    # Front stance [0.00, 0.14] (frames 1,2,3), gather flight1 [0.14, 0.46], Hind stance [0.46, 0.60] (frames 8,9,10), extended flight2 [0.60, 1.00]
    air1 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.14) / 0.32))) if 0.14 <= t <= 0.46 else 0.0
    air2 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.60) / 0.40))) if t >= 0.60 else 0.0
    air = max(0.82 * air1, air2)
    compress = math.exp(-((t - 0.05) / 0.07) ** 2) + 0.8 * math.exp(-((t - 0.51) / 0.07) ** 2)
    if 0.00 <= t <= 0.14:
        surge = 0.048 * (1.0 - 2.0 * (t / 0.14))
    elif 0.14 < t < 0.46:
        surge = -0.048 + 0.096 * ((t - 0.14) / 0.32)
    elif 0.46 <= t <= 0.60:
        surge = 0.048 * (1.0 - 2.0 * ((t - 0.46) / 0.14))
    else:
        surge = -0.048 + 0.096 * ((t - 0.60) / 0.40)
    p.loc = Vector((0, surge * H, (0.002 + 0.118 * air - 0.005 * compress) * H))
    sp_ext = 2.0 * air2 - 1.5 * compress
    p.add(head0, WORLD_SIDE, sp_ext * 0.6)
    p.add(head1, WORLD_SIDE, -2.5 * C(TAU * (t - 0.18)))
    p.add(spine0, WORLD_SIDE, sp_ext * 0.4)
    p.add(spine1, WORLD_UP, 8.0 * S(TAU * t))
    p.add(ear_l, WORLD_SIDE, 4.0 * S(TAU * (t - 0.15))).add(ear_r, WORLD_SIDE, 4.0 * S(TAU * (t - 0.15)))

    def pair_sw_lift(t_u, st_a, st_b):
        span_st = st_b - st_a
        d_st = (t_u - st_a) % 1.0
        if d_st <= span_st:
            u = d_st / span_st
            return +37.0 - 74.0 * u, 0.0
        u = (d_st - span_st) / (1.0 - span_st)
        return -37.0 + 74.0 * (u * u * (3.0 - 2.0 * u)), math.sin(math.pi * u)

    sw_f, lift_f = pair_sw_lift(t, 0.00, 0.14)
    sw_b, lift_b = pair_sw_lift(t, 0.46, 0.60)
    for ch in (fl_chain, fr_chain):
        bend_chain(p, ch, +sw_f + 50.0 * lift_f, -0.15 * sw_f - 104.0 * lift_f, +26.0 * lift_f)
    for ch in (bl_chain, br_chain):
        bend_chain(p, ch, +sw_b - 42.0 * lift_b, -0.15 * sw_b + 88.0 * lift_b, -22.0 * lift_b)
    if outr_chain[0]:
        p.add(outr_chain[0], WORLD_SIDE, +0.48 * sw_b - 18.0 * lift_b)
    seq.append((f, p))
acts.append(key(seq, 'run', True))
run_act = next(a for a in acts if a.name == 'run')
arm.animation_data.action = run_act
dg_run = bpy.context.evaluated_depsgraph_get()
m_root_inv_run = bone_m_inv[root.name]
for i, f in enumerate(fs):
    t = i / 15.0
    in_st = (0.00 <= t <= 0.14) or (0.46 <= t <= 0.60)
    bpy.context.scene.frame_set(f)
    dg_run.update()
    min_z = min(min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg_run).to_mesh().vertices) for m in meshes)
    if in_st or min_z < ground + 0.002 * H:
        dz = (ground + 0.002 * H) - min_z
        arm.pose.bones[root.name].location += m_root_inv_run @ Vector((0, 0, dz))
        arm.pose.bones[root.name].keyframe_insert('location', frame=f, group=root.name)

# 3) attack (1.20s one-shot, 24 steps): crouch coil -> forward headbutt lunge -> recover (zero sink!)
fs = frames(1.20, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    p = Pose()
    if t < 0.30:
        u = math.sin(math.pi * 0.5 * (t / 0.30))
        p.loc = Vector((0, -0.02 * u * H, -0.008 * u * H))
        set_all_legs(p, +24.0 * u, -42.0 * u, +18.0 * u, -22.0 * u, +38.0 * u, -16.0 * u, sp0_p=0.0)
        p.add(head0, WORLD_SIDE, +4.0 * u).add(head1, WORLD_SIDE, +14.0 * u)
    elif t < 0.60:
        u = math.sin(math.pi * ((t - 0.30) / 0.30))
        p.loc = Vector((0, 0.14 * u * H, (0.115 * u - 0.008 * (1.0 - u)) * H))
        set_all_legs(p, +16.0 * u, -14.0 * u, 0.0, -18.0 * u, +14.0 * u, 0.0, sp0_p=-8.0 * u)
        p.add(head0, WORLD_SIDE, -8.0 * u).add(head1, WORLD_SIDE, -18.0 * u).add(head2, WORLD_SIDE, -6.0 * u)
        p.add(spine0, WORLD_SIDE, -2.0 * u)
    else:
        u = 1.0 - (t - 0.60) / 0.40
        p.loc = Vector((0, 0, -0.004 * u * H))
        set_all_legs(p, +14.0 * u, -22.0 * u, +8.0 * u, -12.0 * u, +18.0 * u, -6.0 * u)
        p.add(head1, WORLD_SIDE, -6.0 * u)
    seq.append((f, p))
acts.append(key(seq, 'attack', False))

# 4) hit (0.60s one-shot, 16 steps): knockback recoil on head & quills, feet rooted above floor
fs = frames(0.60, 16)
seq = []
for i, f in enumerate(fs):
    t = i / 16.0
    env = math.sin(math.pi * min(1.0, t / 0.35)) if t < 0.35 else math.sin(math.pi * 0.5 * (1.0 - (t - 0.35) / 0.65))
    shudder = math.sin(TAU * t * 3.5) * max(0.0, 1.0 - t)
    p = Pose()
    p.loc = Vector((0, -0.025 * env * H, +0.004 * env * H))
    set_all_legs(p, +12.0 * env, -20.0 * env, +8.0 * env, -12.0 * env, +18.0 * env, -6.0 * env, sp0_p=4.0 * env)
    p.add(head0, WORLD_SIDE, +4.0 * env).add(head1, WORLD_SIDE, +16.0 * env).add(head2, WORLD_SIDE, +6.0 * env)
    p.add(head1, WORLD_UP, 8.0 * shudder).add(spine0, WORLD_SIDE, 0.0)
    p.add(ear_l, WORLD_SIDE, -12.0 * env).add(ear_r, WORLD_SIDE, -12.0 * env)
    seq.append((f, p))
acts.append(key(seq, 'hit', False))

# 5) faint (1.30s one-shot, 26 steps, holds on last frame): crouch -> roll onto side, resting flush on floor (0..0.02 H)
fs = frames(1.30, 26)
seq = []
for i, f in enumerate(fs):
    t = i / 26.0
    p = Pose()
    if t < 0.30:
        u = math.sin(math.pi * 0.5 * (t / 0.30))
        p.loc = Vector((0, 0, -0.006 * u * H))
        set_all_legs(p, +24.0 * u, -42.0 * u, +18.0 * u, -22.0 * u, +38.0 * u, -16.0 * u)
        p.add(head1, WORLD_SIDE, +8.0 * u)
    else:
        u = min(1.0, (t - 0.30) / 0.58)
        e = u * u * (3.0 - 2.0 * u)
        bounce = 0.012 * math.sin(math.pi * max(0.0, min(1.0, (t - 0.78) / 0.16))) if 0.78 <= t <= 0.94 else 0.0
        p.add(root, WORLD_FWD, 84.0 * e)
        p.loc = Vector((0, 0, (-0.006 * (1.0 - e) + 0.386 * e + bounce) * H))
        set_all_legs(p, +24.0 + 18.0 * e, -42.0 - 18.0 * e, +18.0, -22.0 - 12.0 * e, +38.0 + 16.0 * e, -16.0)
        p.add(head0, WORLD_SIDE, -6.0 * e)
        p.add(head1, WORLD_SIDE, 8.0 * (1.0 - e) - 14.0 * e)
    seq.append((f, p))
acts.append(key(seq, 'faint', False))

# 6) happy (1.20s one-shot, 24 steps): two lively hops + happy ear/tail wiggle, clean landing
fs = frames(1.20, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    p = Pose()
    if t < 0.44:
        u = math.sin(math.pi * (t / 0.44))
    elif t < 0.88:
        u = 0.85 * math.sin(math.pi * ((t - 0.44) / 0.44))
    else:
        u = 0.0
    crouch = max(0.0, -math.sin(TAU * t * 2.0)) * 0.006 * (1.0 - u)
    p.loc = Vector((0, 0, (0.165 * u - crouch) * H))
    c_t = crouch / 0.006 if crouch > 0 else 0.0
    set_all_legs(p, +14.0 * u + 20.0 * c_t, -18.0 * u - 34.0 * c_t, +14.0 * c_t,
                 -14.0 * u - 18.0 * c_t, +18.0 * u + 30.0 * c_t, -12.0 * c_t)
    p.add(head1, WORLD_SIDE, -6.0 * u + 4.0 * c_t).add(head1, WORLD_UP, 10.0 * S(TAU * t * 2.0))
    p.add(spine1, WORLD_UP, 24.0 * S(TAU * t * 4.0))
    p.add(ear_l, WORLD_FWD, -10.0 * u).add(ear_r, WORLD_FWD, +10.0 * u)
    seq.append((f, p))
acts.append(key(seq, 'happy', False))

# 7) sleep (3.60s loop, 24 steps): curled hedgehog quill-ball — head & all legs tucked into belly, rounder lower shell, gentle breathing
fs = frames(3.60, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    br = S(TAU * t)
    p = Pose()
    p.loc = Vector((0, 0, (-0.056 + 0.002 * br) * H))
    p.set_world_scale(root, 1.07 + 0.012 * br, 0.94 + 0.010 * br, 0.85 + 0.012 * br)
    set_all_legs(p, +48.0, -92.0, +42.0, -46.0, +88.0, -40.0, override_outr=-28.0)
    if len(outr_chain) > 2:
        p.add(outr_chain[1], WORLD_SIDE, +58.0).add(outr_chain[2], WORLD_SIDE, -28.0)
    for lb in (fl_chain[0], fr_chain[0], bl_chain[0], br_chain[0], outr_chain[0]):
        if lb:
            p.scale[lb.name] = Vector((0.88, 0.72, 0.88))
    p.add(head0, WORLD_SIDE, -8.0 + 1.0 * br)
    p.add(head1, WORLD_SIDE, -10.0 + 1.5 * br)
    p.add(head2, WORLD_SIDE, -12.0 + 1.0 * br)
    p.add(spine0, WORLD_SIDE, +8.0 - 1.0 * br)
    p.add(spine1, WORLD_SIDE, +6.0 - 1.0 * br)
    p.add(ear_l, WORLD_SIDE, +10.0).add(ear_r, WORLD_SIDE, +10.0)
    seq.append((f, p))
acts.append(key(seq, 'sleep', True))
sleep_act = next(a for a in acts if a.name == 'sleep')
arm.animation_data.action = sleep_act
dg_sl = bpy.context.evaluated_depsgraph_get()
m_root_inv_sl = bone_m_inv[root.name]
min_z_sl = min(
    (bpy.context.scene.frame_set(f), dg_sl.update(), min(min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg_sl).to_mesh().vertices) for m in meshes))[2]
    for f in fs
)
dz_sl = (ground + 0.002 * H) - min_z_sl
if abs(dz_sl) > 1e-4:
    for f in fs:
        bpy.context.scene.frame_set(f)
        arm.pose.bones[root.name].location += m_root_inv_sl @ Vector((0, 0, dz_sl))
        arm.pose.bones[root.name].keyframe_insert('location', frame=f, group=root.name)
    arm.animation_data.action = None
    bpy.context.view_layer.update()
    for pb in arm.pose.bones:
        pb.scale = Vector((1, 1, 1))

# 8) eat (2.20s loop, 22 steps): gentle leg bend + bow +Y snout cleanly down to ~0.16 H, feet planted
fs = frames(2.20, 22)
seq = []
for i, f in enumerate(fs):
    t = i / 22.0
    nibble = max(0.0, S(TAU * t * 4.0))
    p = Pose()
    p.loc = Vector((0, 0, -0.004 * H))
    set_all_legs(p, +22.0, -38.0, +16.0, -20.0, +34.0, -14.0, sp0_p=-34.0)
    p.add(head0, WORLD_SIDE, -18.0 - 2.0 * nibble)
    p.add(head1, WORLD_SIDE, -20.0 - 3.5 * nibble).add(head1, WORLD_FWD, 3.0 * S(TAU * t * 2.0))
    p.add(head2, WORLD_SIDE, -6.0 - 1.5 * nibble)
    p.add(spine0, WORLD_SIDE, -16.0)
    p.add(spine1, WORLD_UP, 10.0 * S(TAU * t * 2.0))
    seq.append((f, p))
acts.append(key(seq, 'eat', True))

# 9) walk (0.80s loop at 30fps, 24 steps): long-stride 4-beat hedgehog walk (ground >= 0.90 H/s, all 4 paws >= 0.05 H, gentle weight shift & head nod)
fs_w = [i + 1 for i in range(25)]
seq_w = []
for i, f in enumerate(fs_w):
    t = i / 24.0
    p = Pose()
    p.loc = Vector((0.010 * S(TAU * t) * H, 0, 0.004 * abs(S(TAU * t)) * H))
    p.add(head0, WORLD_SIDE, 1.5 * C(TAU * t * 2.0)).add(head0, WORLD_UP, 3.0 * S(TAU * t))
    p.add(head1, WORLD_SIDE, 2.0 * C(TAU * (t - 0.10) * 2.0)).add(head1, WORLD_UP, -2.0 * S(TAU * t))
    p.add(spine0, WORLD_UP, 5.0 * S(TAU * t)).add(spine1, WORLD_UP, 8.0 * S(TAU * t - 0.4))
    for is_f, is_l, ch in (
        (True, True, fl_chain),
        (True, False, fr_chain),
        (False, True, bl_chain),
        (False, False, br_chain),
    ):
        if is_f:
            ph_off = 0.00 if is_l else 0.50
        else:
            ph_off = 0.75 if is_l else 0.25
        ph_u = (t - ph_off) % 1.0
        if ph_u < 0.74:
            u = ph_u / 0.74
            sw = -38.5 + 77.0 * (u * u * (3.0 - 2.0 * u))
            lift = math.sin(math.pi * u)
        else:
            u = (ph_u - 0.74) / 0.26
            sw = +38.5 - 77.0 * u
            lift = 0.0
        if is_f:
            bend_chain(p, ch, +sw + 64.0 * lift, -0.05 * sw - 124.0 * lift, +32.0 * lift)
        else:
            bend_chain(p, ch, +sw - 52.0 * lift, -0.05 * sw + 104.0 * lift, -26.0 * lift)
    ph_or = (t - 0.25) % 1.0
    if ph_or < 0.74:
        u_or = ph_or / 0.74
        sw_or = -38.5 + 77.0 * (u_or * u_or * (3.0 - 2.0 * u_or))
        l_or = math.sin(math.pi * u_or)
    else:
        u_or = (ph_or - 0.74) / 0.26
        sw_or = +38.5 - 77.0 * u_or
        l_or = 0.0
    if outr_chain[0]:
        p.add(outr_chain[0], WORLD_SIDE, +0.48 * sw_or - 18.0 * l_or)
    seq_w.append((f, p))
acts.append(key(seq_w, 'walk', True))
walk_act = next(a for a in acts if a.name == 'walk')
arm.animation_data.action = walk_act
dg_w = bpy.context.evaluated_depsgraph_get()
m_root_inv_w = bone_m_inv[root.name]
for f in fs_w:
    bpy.context.scene.frame_set(f)
    dg_w.update()
    min_z = min(min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg_w).to_mesh().vertices) for m in meshes)
    dz = (ground + 0.002 * H) - min_z
    arm.pose.bones[root.name].location += m_root_inv_w @ Vector((0, 0, dz))
    arm.pose.bones[root.name].keyframe_insert('location', frame=f, group=root.name)

# Verify true +Y muzzle minimum height in eat & true -Y backward ground_Hps in walk/run
eat_act = next(a for a in bpy.data.actions if a.name == 'eat')
arm.animation_data.action = eat_act
muzzle_min = 999.0
for f in range(int(eat_act.frame_range[0]), int(eat_act.frame_range[1]) + 1):
    bpy.context.scene.frame_set(f)
    dg.update()
    for o in meshes:
        ev = o.evaluated_get(dg)
        me = ev.to_mesh()
        mw = o.matrix_world
        for mn, vi in muzzle_idx:
            if mn == o.name:
                muzzle_min = min(muzzle_min, ((mw @ me.vertices[vi].co).z - ground) / H)
        ev.to_mesh_clear()
print(f'P03_acorn eat real +Y muzzle_min_H={muzzle_min:.3f}')

for clip_name in ('walk', 'run'):
    act = next(a for a in bpy.data.actions if a.name == clip_name)
    arm.animation_data.action = act
    f_a, f_b = int(round(act.frame_range[0])), int(round(act.frame_range[1]))
    prev_v = None
    slide = []
    for f in range(f_a, f_b + 1):
        bpy.context.scene.frame_set(f)
        dg.update()
        pts_w = []
        for o in meshes:
            ev = o.evaluated_get(dg)
            me = ev.to_mesh()
            mw = o.matrix_world
            pts_w.extend([mw @ v.co for v in me.vertices])
            ev.to_mesh_clear()
        v = np.array(pts_w, dtype=np.float64)
        z_h = (v[:, 2] - ground) / H
        if prev_v is not None:
            touch = (z_h < 0.012) & (prev_v[1] < 0.012)
            slide.extend(list(-(v[touch, 1] - prev_v[0][touch, 1]) / H))
        prev_v = (v, z_h)
    ghps = round(float(np.median(slide)) * FPS, 3) if len(slide) > 10 else None
    print(f'P03_acorn {clip_name} true(+Y) ground_Hps={ghps} (samples={len(slide)})')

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
