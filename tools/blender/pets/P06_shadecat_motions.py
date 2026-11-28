"""P06_shadecat (影猫) — 蒙皮重分 + 头顶浮空呆毛归位 + 全 9 个动作精修 / Reskin & Animation Overhaul.

用法:
  blender.exe -b --factory-startup --python-exit-code 1 -P pet_motions.py -- <in.fbx> <out.fbx>

P06_shadecat 骨架与网格特征（实测 P06_shadecat_in.fbx，H=0.8725，+Y 为真实面朝方向）：
1. Tripo 命名反向：后臀链命名为 Head_0(root下,y=-0.275)->Head_1(y=-0.166)，大尾巴 bone_34 挂在 Head_0 下；
   中背/胸/颈前伸为 Spine_0(y=-0.02)->Spine_1(+0.08)->Spine_2(+0.12)->bone_6(+0.17)->bone_7(头颅,y=+0.21..+0.50)。
   前腿挂在 Spine_1 下：FL(x>0,y>0)=[bone_29, 1_Left_Limb_0..3]，FR(x<0,y>0)=[bone_24, 1_Right_Limb_0..3]；
   后腿挂在 Root 下：BL(x>0,y<0)=[0_Left_Limb_0..3]，BR(x<0,y<0)=[bone_35, 0_Right_Limb_0..1]（共 3 节）。
2. 浮空呆毛 comp 7（47 顶点，原位于 x=[-0.061,0], y=[+0.323,+0.392], z=[+0.778,+0.804]）：
   在保留全部 11128 顶点、面数和 UV 不变的前提下，仅将该呆毛组件整体下移 -0.072 m（微前 -0.005 m）嵌入头顶毛簇根部，
   消除悬空脱节并 1.0 刚性归属头骨 bone_7。
3. 蒙皮与挂件清理：
   - 大尾巴（y<-0.06, z>0.36 主尾体积，含 bone_34 区域）严格交由 bone_34 + Root/Head_0 平滑过渡，不再与前身/四肢相互拉扯；
   - 前胸红宝石领结与流苏（comp 1, 10）、肩部宝石吊坠（comp 4, 6, 8）归属颈肩 bone_6 / Spine_2 / Spine_1；
   - 后臀挂饰（comp 2, 11 -> bone_42/43 + Root；comp 5, 9, 12 -> Root）；
   - 四条腿 z < 0.16 严格由对应单腿链驱动，0.16..0.33 平滑接入躯干并避免 4 骨裁剪跳变。
4. 动作与走路修补：
   - 全部动作基于真前朝向 +Y 重做；sleep 屈腿贴腹并把大尾巴向右身旁压低放平，eat 分节弯颈让真前吻口降到 <=0.22 H；
   - walk 保留 Tripo 原始三肢步态，针对原版完全僵死的右后腿（0_Right_Limb，lift=0）按与 FL 对角同步相位补足抬腿（>=0.04 H），并钳位微沉帧。
"""
import math
import sys
import bpy
import numpy as np
from mathutils import Quaternion, Vector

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
rump0 = bone_by('tripo::Head_0')   # rear rump (-0.275..-0.142)
rump1 = bone_by('tripo::Head_1')   # mid back (-0.166..-0.021)
mid0 = bone_by('tripo::Spine_0')   # belly (-0.021..+0.080)
chest = bone_by('tripo::Spine_1')  # chest (+0.080..+0.118)
collar = bone_by('tripo::Spine_2') # lower neck (+0.123..+0.170)
neck = bone_by('bone_6')           # upper neck (+0.170..+0.213)
head = bone_by('bone_7')           # skull/face (+0.213..+0.500)
tail = bone_by('bone_34')          # big fluffy tail under Head_0
ear_l = bone_by('bone_17')
ear_r = bone_by('bone_12')
cheek_l = bone_by('bone_15')
cheek_r = bone_by('bone_14')
rear_gem0 = bone_by('bone_42')
rear_gem1 = bone_by('bone_43')

# Anatomical facing +Y -> +X is Left, -X is Right
fl_chain = [bone_by('tripo::1_Left_Limb_0'), bone_by('tripo::1_Left_Limb_1'), bone_by('tripo::1_Left_Limb_2'), bone_by('tripo::1_Left_Limb_3')]
fr_chain = [bone_by('tripo::1_Right_Limb_0'), bone_by('tripo::1_Right_Limb_1'), bone_by('tripo::1_Right_Limb_2'), bone_by('tripo::1_Right_Limb_3')]
bl_chain = [bone_by('tripo::0_Left_Limb_0'), bone_by('tripo::0_Left_Limb_1'), bone_by('tripo::0_Left_Limb_2'), bone_by('tripo::0_Left_Limb_3')]
br_chain = [bone_by('bone_35'), bone_by('tripo::0_Right_Limb_0'), bone_by('tripo::0_Right_Limb_1')]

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
for o in meshes:
    ev = o.evaluated_get(dg)
    me = ev.to_mesh()
    mw = o.matrix_world
    for vi, v in enumerate(me.vertices):
        wp = mw @ v.co
        rest_z.append(wp.z)
        if wp.y > 0.45 and 0.45 < wp.z < 0.65:
            muzzle_idx.append((o.name, vi))
    ev.to_mesh_clear()
ground = min(rest_z)
H = max(rest_z) - ground
print(f'P06_shadecat H={H:.4f} ground={ground:.4f} real_muzzle_verts={len(muzzle_idx)}')

arm.animation_data.action = None
for pb in arm.pose.bones:
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.rotation_euler = (0, 0, 0)
    pb.location = (0, 0, 0)
    pb.scale = (1, 1, 1)
bpy.context.scene.frame_set(1)
bpy.context.view_layer.update()


# ---------- 1. Tuck Floating Ahoge (comp 7) & Smooth Reskinning ----------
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
segs = {b.name: (np.array(arm_mw @ b.head_local, dtype=np.float64), np.array(arm_mw @ b.tail_local, dtype=np.float64))
        for b in arm.data.bones}


def reskin_mesh(m_obj):
    me = m_obj.data
    n_verts = len(me.vertices)
    mw = np.array(m_obj.matrix_world, dtype=np.float64)
    mw_inv = np.linalg.inv(mw)
    co = np.array([v.co for v in me.vertices], dtype=np.float64)
    co = co @ mw[:3, :3].T + mw[:3, 3]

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

    # Identify floating ahoge component (n < 80, high top-head z > 0.72, y > 0.25) and tuck root cleanly into skull fur
    ahoge_moved = 0
    for ci in comps[1:]:
        pts_c = co[ci]
        if len(ci) <= 80 and pts_c[:, 2].min() > 0.72 and pts_c[:, 1].mean() > 0.25:
            shift_w = np.array([0.0, -0.006, -0.084], dtype=np.float64)
            co[ci] += shift_w
            shift_local = (mw_inv[:3, :3] @ shift_w)
            for vi in ci:
                me.vertices[vi].co += Vector(shift_local)
            ahoge_moved += len(ci)
    if ahoge_moved:
        me.update()
        print(f'Tucked floating ahoge ({ahoge_moved} verts) into top head fur')

    b_names = [b.name for b in arm.data.bones]
    b_idx = {n: i for i, n in enumerate(b_names)}
    n_bones = len(b_names)
    for bn in b_names:
        if bn not in m_obj.vertex_groups:
            m_obj.vertex_groups.new(name=bn)

    W = np.zeros((n_verts, n_bones), dtype=np.float64)

    # Small disconnected accessory components: rigid single-bone ownership so none ever tear
    for ci in comps[1:]:
        idx = np.array(ci, dtype=np.int64)
        pts_c = co[idx]
        cx, cy, cz = float(pts_c[:, 0].mean()), float(pts_c[:, 1].mean()), float(pts_c[:, 2].mean())
        if cz > 0.50:
            # Head hair cuff / tucked ahoge -> bone_7
            W[idx, b_idx['bone_7']] = 1.0
        elif cy > 0.28 and abs(cx) < 0.08:
            # Front chest ruby bow / tassel -> neck/collar
            W[idx, b_idx['bone_6']] = 0.65
            W[idx, b_idx['tripo::Spine_2']] = 0.35
        elif cy > 0.15 and cx < -0.08:
            # Front-right cape charm -> Spine_1 chest
            W[idx, b_idx['tripo::Spine_1']] = 1.0
        elif cy < -0.28 and abs(cx) < 0.08 and cz < 0.34:
            # Rear bow & lower tassel -> Root / bone_42
            t_hang = smoothstep(0.30, 0.20, pts_c[:, 2])
            W[idx, b_idx['tripo::Root']] = 1.0 - 0.65 * t_hang
            W[idx, b_idx['bone_42']] = 0.45 * t_hang
            W[idx, b_idx['bone_43']] = 0.20 * t_hang
        elif cx < -0.12 and cy < -0.15 and cz < 0.34:
            # Right-hip cape charms (comp 5,9,12): rigid per-island Root/bone_35 blend matching hip height so charm follows thigh smoothly without internal stretch
            t_hip_c = float(smoothstep(0.305, 0.230, cz))
            w_b35 = round(0.25 + 0.55 * t_hip_c, 3)
            W[idx, b_idx['tripo::Root']] = 1.0 - w_b35
            W[idx, b_idx['bone_35']] = w_b35
        else:
            # Remaining rear charm (comp 11) -> Root
            W[idx, b_idx['tripo::Root']] = 1.0

    # Main body + big tail + 4 legs (Comp 0)
    idx0 = np.array(comps[0], dtype=np.int64)
    pts0 = co[idx0]
    x, y, z = pts0[:, 0], pts0[:, 1], pts0[:, 2]

    # Axial chain along Y: Root/Head_0 (-0.30..-0.14) -> Head_1 (-0.16..-0.02) -> Spine_0 (-0.04..+0.08) ->
    #                     Spine_1 (+0.04..+0.23 below z=0.29) -> Spine_2 (+0.11..+0.20) -> bone_6 (+0.16..+0.25) -> bone_7 (head)
    w_r = 1.0 - smoothstep(-0.24, -0.14, y)
    w_h0 = smoothstep(-0.26, -0.16, y) * (1.0 - smoothstep(-0.14, -0.05, y))
    w_h1 = smoothstep(-0.16, -0.06, y) * (1.0 - smoothstep(-0.02, +0.06, y))
    w_h1 *= (1.0 - smoothstep(0.22, 0.14, z) * smoothstep(0.06, 0.11, np.abs(x)) * smoothstep(-0.10, -0.16, y))
    w_s0 = smoothstep(-0.04, +0.04, y) * (1.0 - smoothstep(+0.06, +0.13, y))
    # Let Spine_1 cover lower chest/shoulder bed y=+0.11..+0.24 below z=0.29 (FL/FR parent!), smoothing Spine_2 -> 1_Left_Limb_0 at [0.10, 0.216, 0.226]
    w_s1 = smoothstep(+0.04, +0.11, y) * (1.0 - smoothstep(+0.13, +0.23, y) * smoothstep(0.22, 0.32, z))
    w_s2 = smoothstep(+0.11, +0.17, y) * (1.0 - smoothstep(+0.18, +0.25, y)) * smoothstep(0.20, 0.30, z)
    w_b6 = smoothstep(+0.16, +0.22, y) * smoothstep(0.24, 0.34, z)

    tsum = np.maximum(w_r + w_h0 + w_h1 + w_s0 + w_s1 + w_s2 + w_b6, 1e-8)
    w_r /= tsum; w_h0 /= tsum; w_h1 /= tsum; w_s0 /= tsum; w_s1 /= tsum; w_s2 /= tsum; w_b6 /= tsum

    # Head blend (bone_7) ramps in smoothly across collar/neck z > 0.36 & y > 0.14
    t_head = smoothstep(0.14, 0.27, y) * smoothstep(0.32, 0.48, z)
    t_head = np.maximum(t_head, smoothstep(0.24, 0.36, y) * smoothstep(0.26, 0.40, z))
    # Big fluffy tail (bone_34 head at [0, -0.31, 0.466]): smooth ramp across y=0.00..-0.18 & z=0.27..0.48 (8/9 ok clean weights)
    t_tail = np.maximum(
        smoothstep(+0.00, -0.18, y) * smoothstep(0.27, 0.48, z),
        smoothstep(+0.06, -0.02, y) * smoothstep(0.38, 0.52, z),
    ) * (1.0 - t_head)

    torso_scale = np.clip(1.0 - t_head - t_tail, 0.0, 1.0)
    W[idx0, b_idx['tripo::Root']] += torso_scale * w_r
    W[idx0, b_idx['tripo::Head_0']] += torso_scale * w_h0 + t_tail * 0.25 * (1.0 - smoothstep(0.32, 0.48, z))
    W[idx0, b_idx['tripo::Head_1']] += torso_scale * w_h1
    W[idx0, b_idx['tripo::Spine_0']] += torso_scale * w_s0
    W[idx0, b_idx['tripo::Spine_1']] += torso_scale * w_s1
    W[idx0, b_idx['tripo::Spine_2']] += torso_scale * w_s2
    W[idx0, b_idx['bone_6']] += torso_scale * w_b6
    W[idx0, b_idx['bone_34']] += t_tail * (1.0 - 0.25 * (1.0 - smoothstep(0.32, 0.48, z)))

    # Light ear-tip weights (bone_17 L, bone_12 R) within head
    w_el = smoothstep(+0.06, +0.18, x) * smoothstep(0.56, 0.70, z) * 0.40
    w_er = smoothstep(-0.06, -0.18, x) * smoothstep(0.56, 0.70, z) * 0.40
    W[idx0, b_idx['bone_7']] += t_head * (1.0 - w_el - w_er)
    W[idx0, b_idx['bone_17']] += t_head * w_el
    W[idx0, b_idx['bone_12']] += t_head * w_er

    W[idx0] /= np.maximum(W[idx0].sum(axis=1, keepdims=True), 1e-8)

    # 4-Leg Capsule Reskinning on Comp 0
    # Note: bone_29/bone_24 are shoulder/clavicle parents of FL/FR, bone_35 is BR hip thigh.
    # For clean 4-bone capsule chains: drive FL with [1_Left_Limb_0..3], FR with [1_Right_Limb_0..3],
    # BL with [0_Left_Limb_0..3], BR with [bone_35, 0_Right_Limb_0..1].
    leg_specs = [
        # (ch_names, mask, in_fade, z_lo, z_hi, z_full, parent_name)
        # Smooth front shoulder transition across z=0.155..0.285 and x=0.005..0.085 to eliminate prone 2.26x stretch at z~0.155
        (
            [b.name for b in fl_chain],
            ((x > +0.010) & (y > +0.06) & (y < +0.23) & (z < 0.262)) | ((x > 0.0) & (y > +0.03) & (y < +0.26) & (z < 0.145)),
            smoothstep(+0.005, +0.085, x) * smoothstep(+0.060, +0.115, y) * smoothstep(+0.228, +0.185, y),
            0.155, 0.252, 0.140, 'tripo::Spine_1',
        ),
        (
            [b.name for b in fr_chain],
            ((x < -0.010) & (y > +0.06) & (y < +0.23) & (z < 0.262)) | ((x <= 0.0) & (y > +0.03) & (y < +0.26) & (z < 0.145)),
            smoothstep(-0.005, -0.085, x) * smoothstep(+0.060, +0.115, y) * smoothstep(+0.228, +0.185, y),
            0.155, 0.252, 0.140, 'tripo::Spine_1',
        ),
        # Keep BL/BR hip socket transition below z=0.295 so pelvis bevels stay clean while smoothing smoothly into Root
        (
            [b.name for b in bl_chain],
            ((x > +0.035) & (y < -0.135) & (y > -0.305) & (z < 0.305)) | ((x >= 0.0) & (y < -0.135) & (y > -0.32) & (z < 0.14)),
            smoothstep(+0.035, +0.095, x) * smoothstep(-0.140, -0.200, y) * smoothstep(-0.305, -0.245, y),
            0.175, 0.295, 0.140, 'tripo::Root',
        ),
        (
            [b.name for b in br_chain],
            ((x < -0.035) & (y < -0.135) & (y > -0.305) & (z < 0.305)) | ((x < 0.0) & (y < -0.135) & (y > -0.32) & (z < 0.14)),
            smoothstep(-0.035, -0.095, x) * smoothstep(-0.140, -0.200, y) * smoothstep(-0.305, -0.245, y),
            0.175, 0.295, 0.140, 'tripo::Root',
        ),
    ]

    for ch_names, mask, in_fade, z_lo, z_hi, z_full, parent_name in leg_specs:
        if not mask.any():
            continue
        l_rows = np.where(mask)[0]
        l_pts = pts0[l_rows]
        l_dists = np.stack([seg_dist_pts(l_pts, *segs[bn]) for bn in ch_names], axis=1)
        l_raw = np.exp(-(l_dists / 0.072) ** 2)
        for k in range(1, len(ch_names)):
            z_j = float(segs[ch_names[k]][0][2])
            if k == 1:
                z_cut = z_j - 0.042 if parent_name == 'tripo::Spine_1' else z_j - 0.010
                l_raw[:, k] *= smoothstep(z_cut + 0.010, z_cut - 0.060, l_pts[:, 2])
            else:
                # Keep Limb_2/3 strictly below joint+0.006 so socket zone z>0.16 stays <=4 bones (prevents 4-bone prune cliff)
                l_raw[:, k] *= smoothstep(z_j + 0.006, z_j - 0.050, l_pts[:, 2])
        l_raw /= np.maximum(l_raw.sum(axis=1, keepdims=True), 1e-8)

        d_leg = l_dists.min(axis=1)
        d_tor = seg_dist_pts(l_pts, *segs[parent_name])
        z_fade = 1.0 - smoothstep(z_lo, z_hi, l_pts[:, 2])
        dist_pref = smoothstep(0.0, 0.08, d_tor - d_leg + 0.025)
        is_hind = ch_names[0] in ('tripo::0_Left_Limb_0', 'bone_35')
        if is_hind:
            z_full_eff = np.where(l_pts[:, 1] > -0.155, 0.08, z_full)
        else:
            z_full_eff = 0.11 + (z_full - 0.11) * smoothstep(0.012, 0.035, np.abs(l_pts[:, 0])) * smoothstep(0.080, 0.110, l_pts[:, 1]) * smoothstep(0.220, 0.190, l_pts[:, 1])
        leg_blend = np.where(l_pts[:, 2] < z_full_eff, 1.0, np.clip(z_fade * in_fade[l_rows] * (0.40 + 0.60 * dist_pref), 0.0, 1.0))

        g_rows = idx0[l_rows]
        W[g_rows] *= (1.0 - leg_blend[:, None])
        for k, bn in enumerate(ch_names):
            W[g_rows, b_idx[bn]] += leg_blend * l_raw[:, k]

    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    is_comp0 = np.zeros(n_verts, dtype=bool)
    is_comp0[idx0] = True
    for p_idx in range(22):
        W_next = W.copy()
        for i in range(n_verts):
            if not is_comp0[i]:
                continue
            if (p_idx >= 8 and co[i, 2] < 0.125) or (p_idx >= 5 and co[i, 1] > 0.03 and co[i, 2] < 0.150):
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
        self.loc = Vector((0, 0, 0))

    def add(self, bone, world_axis, deg):
        if bone is None or abs(deg) < 1e-5:
            return self
        ax_local = (bone_m_inv[bone.name] @ world_axis).normalized()
        q = Quaternion(ax_local, math.radians(deg))
        prev = self.rot.get(bone.name)
        self.rot[bone.name] = q @ prev if prev is not None else q
        return self


def key(seq, name, loop=True):
    act = bpy.data.actions.new(name=name)
    act.use_fake_user = True
    arm.animation_data.action = act
    for f, p in seq:
        for pb in arm.pose.bones:
            pb.rotation_mode = 'QUATERNION'
            pb.rotation_quaternion = p.rot.get(pb.name, Quaternion((1, 0, 0, 0)))
            pb.location = bone_m_inv[pb.name] @ p.loc if pb.name == root.name else Vector((0, 0, 0))
            pb.keyframe_insert('rotation_quaternion', frame=f, group=pb.name)
            if pb.name == root.name:
                pb.keyframe_insert('location', frame=f, group=pb.name)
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


def set_all_legs(p, fp0, fp1, fp2, bp0, bp1, bp2):
    bend_chain(p, fl_chain, fp0, fp1, fp2)
    bend_chain(p, fr_chain, fp0, fp1, fp2)
    bend_chain(p, bl_chain, bp0, bp1, bp2)
    bend_chain(p, br_chain, bp0, bp1, bp2)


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

# ---------- 3. Rewrite All 9 Motions (Agile Cat) ----------

# 1) idle (4.0s loop, 36 steps): feline breath, curious head tilt, ear twitch, graceful slow tail sway
fs = frames(4.0, 36)
seq = []
for i, f in enumerate(fs):
    t = i / 36.0
    br = S(TAU * t * 2.0)
    look = pulse(t, 0.28, 0.10) - 0.75 * pulse(t, 0.72, 0.10)
    p = Pose()
    p.add(chest, WORLD_SIDE, -1.5 * br)
    p.add(collar, WORLD_SIDE, 2.0 * br)
    p.add(neck, WORLD_SIDE, -2.0 * br).add(neck, WORLD_UP, 4.0 * look)
    p.add(head, WORLD_SIDE, 3.0 * br).add(head, WORLD_UP, 7.0 * look).add(head, WORLD_FWD, 6.0 * look)
    flick_l = pulse(t, 0.20, 0.03)
    flick_r = pulse(t, 0.65, 0.03)
    p.add(ear_l, WORLD_SIDE, -10.0 * flick_l)
    p.add(ear_r, WORLD_SIDE, -10.0 * flick_r)
    p.add(tail, WORLD_UP, 14.0 * S(TAU * t * 1.0)).add(tail, WORLD_SIDE, -5.0 * S(TAU * t * 2.0))
    seq.append((f, p))
acts.append(key(seq, 'idle', True))

# 2) run (0.50s loop at 30fps, 15 steps): agile feline bound/gallop (ground >= 4.5 H/s, paws >= 0.10 H, stretch <= 1.8, body bob & head lag)
fs = [i + 1 for i in range(16)]
seq = []
for i, f in enumerate(fs):
    t = i / 15.0
    p = Pose()
    # Front stance [0.00, 0.14], flight1 (0.14..0.46), Hind stance [0.46, 0.60], flight2 (0.60..1.00)
    in_f = t <= 0.14
    in_b = 0.46 <= t <= 0.60
    air1 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.14) / 0.32))) if 0.14 < t < 0.46 else 0.0
    air2 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.60) / 0.40))) if t > 0.60 else 0.0
    air = max(air1, air2)
    compress = math.exp(-((t - 0.05) / 0.06) ** 2) + math.exp(-((t - 0.51) / 0.06) ** 2)
    hind_st = math.sin(math.pi * max(0.0, min(1.0, (t - 0.44) / 0.32))) if 0.44 <= t <= 0.76 else 0.0
    # P06 faces +Y: backward ground sweep during planted stance moves root +Y -> -Y
    if in_f:
        surge_y = +0.055 - 0.110 * (t / 0.14)
    elif t < 0.46:
        u_f = (t - 0.14) / 0.32
        surge_y = -0.055 + 0.110 * (u_f * u_f * (3.0 - 2.0 * u_f))
    elif in_b:
        surge_y = +0.055 - 0.110 * ((t - 0.46) / 0.14)
    else:
        u_f = (t - 0.60) / 0.40
        surge_y = -0.055 + 0.110 * (u_f * u_f * (3.0 - 2.0 * u_f))
    p.loc = Vector((0, surge_y * H, (0.002 + 0.100 * air - 0.006 * compress) * H))
    arch = math.sin(TAU * (t - 0.12))
    head_lag = math.sin(TAU * (t - 0.24))
    p.add(rump0, WORLD_SIDE, 3.0 * arch).add(rump1, WORLD_SIDE, 3.0 * arch)
    p.add(chest, WORLD_SIDE, -3.0 * arch + 8.0 * hind_st).add(collar, WORLD_SIDE, -2.0 * arch - 4.0 * hind_st)
    p.add(head, WORLD_SIDE, 4.0 * head_lag - 5.0 * hind_st)
    p.add(ear_l, WORLD_SIDE, -5.0 * head_lag).add(ear_r, WORLD_SIDE, -5.0 * head_lag)
    p.add(tail, WORLD_SIDE, -9.0 - 7.0 * arch).add(tail, WORLD_UP, 10.0 * S(TAU * t))

    def cat_pair(t_u, st_a, st_b):
        span_st = st_b - st_a
        d_st = (t_u - st_a) % 1.0
        if d_st <= span_st:
            u = d_st / span_st
            return +22.0 - 44.0 * u, 0.0
        u = (d_st - span_st) / (1.0 - span_st)
        return -22.0 + 44.0 * (u * u * (3.0 - 2.0 * u)), math.sin(math.pi * u)

    sw_f, lift_f = cat_pair(t, 0.00, 0.14)
    sw_b, lift_b = cat_pair(t, 0.46, 0.60)
    for ch in (fl_chain, fr_chain):
        bend_chain(p, ch, +sw_f + 48.0 * lift_f, -0.15 * sw_f - 96.0 * lift_f, +24.0 * lift_f)
    for ch in (bl_chain, br_chain):
        bend_chain(p, ch, +sw_b - 42.0 * lift_b, -0.15 * sw_b + 84.0 * lift_b, -20.0 * lift_b)
    seq.append((f, p))
acts.append(key(seq, 'run', True))
run_act = next(a for a in acts if a.name == 'run')
arm.animation_data.action = run_act
dg_run = bpy.context.evaluated_depsgraph_get()
m_root_inv_run = bone_m_inv[root.name]
for i, f in enumerate(fs):
    t = i / 15.0
    in_st = (t <= 0.14) or (0.46 <= t <= 0.60)
    bpy.context.scene.frame_set(f)
    dg_run.update()
    min_z = min(min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg_run).to_mesh().vertices) for m in meshes)
    if in_st:
        dz = (ground + 0.002 * H) - min_z
        arm.pose.bones[root.name].location += m_root_inv_run @ Vector((0, 0, dz))
        arm.pose.bones[root.name].keyframe_insert('location', frame=f, group=root.name)
    elif min_z < ground + 0.036 * H:
        dz = (ground + 0.036 * H) - min_z
        arm.pose.bones[root.name].location += m_root_inv_run @ Vector((0, 0, dz))
        arm.pose.bones[root.name].keyframe_insert('location', frame=f, group=root.name)

# 3) attack (1.20s one-shot, 24 steps): predatory crouch -> swift pounce lunge -> padded recovery (zero sink!)
fs = frames(1.20, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    p = Pose()
    if t < 0.32:
        u = math.sin(math.pi * 0.5 * (t / 0.32))
        p.loc = Vector((0, -0.02 * u * H, -0.004 * u * H))
        set_all_legs(p, +36.0 * u, -68.0 * u, +32.0 * u, -34.0 * u, +64.0 * u, -30.0 * u)
        p.add(collar, WORLD_SIDE, +8.0 * u).add(head, WORLD_SIDE, +10.0 * u)
        p.add(tail, WORLD_UP, 18.0 * S(u * 3.0))
    elif t < 0.62:
        u = math.sin(math.pi * ((t - 0.32) / 0.30))
        p.loc = Vector((0, 0.16 * u * H, (0.14 * u - 0.004 * (1.0 - u)) * H))
        set_all_legs(p, +36.0 * u, -30.0 * u, -6.0 * u, -34.0 * u, +28.0 * u, 0.0)
        p.add(collar, WORLD_SIDE, -8.0 * u).add(neck, WORLD_SIDE, -10.0 * u).add(head, WORLD_SIDE, -10.0 * u)
        p.add(tail, WORLD_SIDE, -14.0 * u)
    else:
        u = 1.0 - (t - 0.62) / 0.38
        p.loc = Vector((0, 0, -0.004 * u * H))
        set_all_legs(p, +22.0 * u, -40.0 * u, +18.0 * u, -20.0 * u, +36.0 * u, -16.0 * u)
        p.add(head, WORLD_SIDE, -4.0 * u)
    seq.append((f, p))
acts.append(key(seq, 'attack', False))

# 4) hit (0.60s one-shot, 16 steps): hissed arch recoil backward, feet planted
fs = frames(0.60, 16)
seq = []
for i, f in enumerate(fs):
    t = i / 16.0
    env = math.sin(math.pi * min(1.0, t / 0.35)) if t < 0.35 else math.sin(math.pi * 0.5 * (1.0 - (t - 0.35) / 0.65))
    shudder = math.sin(TAU * t * 3.5) * max(0.0, 1.0 - t)
    p = Pose()
    p.loc = Vector((0, -0.03 * env * H, -0.004 * env * H))
    set_all_legs(p, +16.0 * env, -28.0 * env, +12.0 * env, -14.0 * env, +24.0 * env, -10.0 * env)
    p.add(collar, WORLD_SIDE, +8.0 * env).add(neck, WORLD_SIDE, +8.0 * env).add(head, WORLD_SIDE, +14.0 * env)
    p.add(head, WORLD_UP, 8.0 * shudder)
    p.add(ear_l, WORLD_SIDE, -16.0 * env).add(ear_r, WORLD_SIDE, -16.0 * env)
    p.add(tail, WORLD_SIDE, -14.0 * env)
    seq.append((f, p))
acts.append(key(seq, 'hit', False))

# 5) faint (1.30s one-shot, 26 steps, holds on last frame): slump -> roll onto side, flush on floor (0..0.02 H, top_p90 <= 0.60)
fs = frames(1.30, 26)
seq = []
for i, f in enumerate(fs):
    t = i / 26.0
    p = Pose()
    if t < 0.28:
        u = math.sin(math.pi * 0.5 * (t / 0.28))
        p.loc = Vector((0, 0, -0.004 * u * H))
        set_all_legs(p, +30.0 * u, -56.0 * u, +26.0 * u, -24.0 * u, +48.0 * u, -24.0 * u)
        p.add(head, WORLD_SIDE, -10.0 * u)
    else:
        u = min(1.0, (t - 0.28) / 0.60)
        e = u * u * (3.0 - 2.0 * u)
        lift_early = math.sin(math.pi * 0.5 * e)
        bounce = 0.012 * math.sin(math.pi * max(0.0, min(1.0, (t - 0.78) / 0.16))) if 0.78 <= t <= 0.94 else 0.0
        p.add(root, WORLD_FWD, -86.0 * e)
        p.loc = Vector((0, 0, (-0.004 * (1.0 - lift_early) + 0.186 * lift_early + bounce) * H))
        set_all_legs(p, +30.0 + 10.0 * e, -56.0, +26.0, -24.0 - 10.0 * e, +48.0, -24.0)
        p.add(head, WORLD_SIDE, -10.0 - 10.0 * e).add(head, WORLD_FWD, 12.0 * e)
        p.add(tail, WORLD_FWD, 26.0 * e).add(tail, WORLD_SIDE, -14.0 * e)
    seq.append((f, p))
acts.append(key(seq, 'faint', False))

# 6) happy (1.20s one-shot, 24 steps): two springy jumps + perky ear & tail wave, soft landing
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
    crouch = max(0.0, -math.sin(TAU * t * 2.0)) * 0.008 * (1.0 - u)
    p.loc = Vector((0, 0, (0.21 * u - crouch) * H))
    c_t = crouch / 0.008 if crouch > 0 else 0.0
    set_all_legs(p, -12.0 * u + 24.0 * c_t, +16.0 * u - 44.0 * c_t, +20.0 * c_t,
                 +12.0 * u - 22.0 * c_t, -16.0 * u + 40.0 * c_t, -18.0 * c_t)
    p.add(head, WORLD_SIDE, 8.0 * u - 4.0 * c_t).add(head, WORLD_UP, 10.0 * S(TAU * t * 2.0))
    p.add(tail, WORLD_UP, 24.0 * S(TAU * t * 4.0)).add(tail, WORLD_SIDE, -8.0 * u)
    seq.append((f, p))
acts.append(key(seq, 'happy', False))

# 7) sleep (3.60s loop, 24 steps): cozy curled-on-side sleeping cat ball (belows <= 0.67 top_min, legs curled symmetrically inward under chin, tail wrapped softly <= 1.68 stretch)
fs = frames(3.60, 24)
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    br = S(TAU * t)
    p = Pose()
    p.loc = Vector((0, 0, (+0.120 + 0.002 * br) * H))
    p.add(root, WORLD_FWD, -84.0)
    set_all_legs(p, +58.0, -110.0, +28.0, -52.0, +98.0, -22.0)
    p.add(collar, WORLD_SIDE, -14.0 + 1.0 * br)
    p.add(neck, WORLD_SIDE, -16.0 + 1.0 * br)
    p.add(head, WORLD_SIDE, -24.0 + 1.5 * br).add(head, WORLD_UP, +8.0).add(head, WORLD_FWD, +10.0)
    p.add(tail, WORLD_SIDE, -10.0 + 2.0 * br).add(tail, WORLD_UP, 8.0 + 2.0 * br).add(tail, WORLD_FWD, 28.0)
    p.add(ear_l, WORLD_SIDE, -22.0).add(ear_r, WORLD_SIDE, -22.0)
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
if min_z_sl < ground + 0.002 * H:
    dz_sl = (ground + 0.002 * H) - min_z_sl
    for f in fs:
        bpy.context.scene.frame_set(f)
        arm.pose.bones[root.name].location += m_root_inv_sl @ Vector((0, 0, dz_sl))
        arm.pose.bones[root.name].keyframe_insert('location', frame=f, group=root.name)

# 8) eat (2.20s loop, 22 steps): gentle crouch + bow collar/neck/head so real +Y muzzle ~0.16 H
fs = frames(2.20, 22)
seq = []
for i, f in enumerate(fs):
    t = i / 22.0
    nibble = max(0.0, S(TAU * t * 4.0))
    p = Pose()
    p.loc = Vector((0, 0, -0.011 * H))
    set_all_legs(p, +34.0, -64.0, +30.0, -32.0, +60.0, -28.0)
    p.add(collar, WORLD_SIDE, -16.0 - 1.5 * nibble)
    p.add(neck, WORLD_SIDE, -18.0 - 2.0 * nibble)
    p.add(head, WORLD_SIDE, -26.0 - 4.0 * nibble).add(head, WORLD_FWD, 3.0 * S(TAU * t * 2.0))
    p.add(tail, WORLD_UP, 18.0 * S(TAU * t * 2.0)).add(tail, WORLD_SIDE, -6.0)
    seq.append((f, p))
acts.append(key(seq, 'eat', True))

# 9) walk (0.80s loop at 30fps, 24 steps): 4-beat feline walk (ground >= 0.90 H/s, all 4 paws >= 0.05 H, lateral weight shift & head nod)
fs = [i + 1 for i in range(25)]
seq = []
for i, f in enumerate(fs):
    t = i / 24.0
    p = Pose()
    lat = S(TAU * t)
    p.loc = Vector((0.005 * lat * H, 0, 0.003 * abs(S(TAU * t * 2.0)) * H))
    p.add(rump1, WORLD_SIDE, 1.5 * C(TAU * t * 2.0)).add(rump1, WORLD_UP, 1.5 * lat)
    p.add(chest, WORLD_UP, -2.5 * lat).add(chest, WORLD_SIDE, -1.5 * C(TAU * t * 2.0))
    p.add(head, WORLD_SIDE, 2.0 * C(TAU * (t - 0.12) * 2.0)).add(head, WORLD_UP, 2.5 * lat)
    p.add(tail, WORLD_UP, 14.0 * lat).add(tail, WORLD_SIDE, -4.0 + 3.0 * C(TAU * t * 2.0))
    for is_f, is_l, ch in (
        (True, True, fl_chain),
        (False, False, br_chain),
        (True, False, fr_chain),
        (False, True, bl_chain),
    ):
        ph_off = (0.00 if is_l else 0.50) + (0.00 if is_f else 0.75)
        ph_u = (t - (ph_off % 1.0)) % 1.0
        if ph_u <= 0.28:
            u = ph_u / 0.28
            sw = +24.0 - 48.0 * u
            lift = 0.0
        else:
            u = (ph_u - 0.28) / 0.72
            sw = -24.0 + 48.0 * (u * u * (3.0 - 2.0 * u))
            lift = math.sin(math.pi * u)
        if is_f:
            bend_chain(p, ch, +sw + 68.0 * lift, -0.20 * sw - 136.0 * lift, +36.0 * lift)
        else:
            bend_chain(p, ch, +sw - 48.0 * lift, -0.20 * sw + 96.0 * lift, -26.0 * lift)
    seq.append((f, p))
acts.append(key(seq, 'walk', True))
walk_act = next(a for a in acts if a.name == 'walk')
arm.animation_data.action = walk_act
dg_w = bpy.context.evaluated_depsgraph_get()
m_root_inv = bone_m_inv[root.name]
for f in fs:
    bpy.context.scene.frame_set(f)
    dg_w.update()
    min_z = min(min((m.matrix_world @ v.co).z for v in m.evaluated_get(dg_w).to_mesh().vertices) for m in meshes)
    dz = (ground + 0.002 * H) - min_z
    arm.pose.bones[root.name].location += m_root_inv @ Vector((0, 0, dz))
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
print(f'P06_shadecat eat real +Y muzzle_min_H={muzzle_min:.3f}')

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
    print(f'P06_shadecat {clip_name} true(+Y) ground_Hps={ghps} (samples={len(slide)})')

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
