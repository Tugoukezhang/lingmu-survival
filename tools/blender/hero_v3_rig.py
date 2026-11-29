"""Hero v3 (H01_hero) reskin, joint volume helper bones, 21-clip transfer & baking, and FBX export.

Reuses tool-target IK logic and RESTORE_TAKE_NAMES from redo_hero_actions.py.

Usage:
  blender -b --factory-startup -P tools/blender/hero_v3_rig.py -- [--test-only]
"""
import bpy, sys, os, math, json, shutil
import numpy as np
from mathutils import Vector, Quaternion, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
TEST_ONLY = "--test-only" in argv

OLD_FBX = r"D:/ClaudeTools/review/hero_v3/backup/H01_hero.fbx"
NEW_FBX = r"D:/ClaudeTools/review/hero_v3/tripo_zip/tripo_convert_d1041f09-fbe9-4315-afee-3df2fb73fbe6.fbx"
NEW_TEX = r"D:/ClaudeTools/review/hero_v3/tripo_zip/tripo_convert_d1041f09-fbe9-4315-afee-3df2fb73fbe6.fbm/tripo_image_d1041f09-fbe9-4315-afee-3df2fb73fbe6_0_0.jpg"
OUT_DIR = r"D:/ClaudeTools/review/hero_v3/out"
OUT_TEX_DIR = os.path.join(OUT_DIR, "Textures")
OUT_FBX = os.path.join(OUT_DIR, "H01_hero.fbx")
TEST_NPZ = r"D:/ClaudeTools/review/hero_v3/new_rigged_test.npz"

HERO_H_UNITY = 1.35
FPS = 24.0

# Exact 63-byte FBX Take names expected by Unity H01_hero.fbx.meta
RESTORE_TAKE_NAMES = {
    "双手拿着一张网，稍微往后蓄力，然后用": "双手拿着一张网，稍微往后蓄力，然后用力把网",
    "站在原地，双手握住斧头的手柄放在右肩": "站在原地，双手握住斧头的手柄放在右肩后面，",
    "站在原地，双手握住镐子的手柄，把镐子": "站在原地，双手握住镐子的手柄，把镐子高高举",
    "一个小男孩开心地向前轻快奔跑，步子迈": "一个小男孩开心地向前轻快奔跑，步子迈得大，",
    "右手提着一个浇水壶，向前下方倾斜壶嘴": "右手提着一个浇水壶，向前下方倾斜壶嘴浇水，",
    "弯腰蹲下，用右手从地上捡起一个小东西": "弯腰蹲下，用右手从地上捡起一个小东西，站起",
    "站在原地，双手一前一后握住长柄锄头，": "站在原地，双手一前一后握住长柄锄头，把锄头",
}

TOOLS = {
    "tool_axe": (r"C:\Users\1\Desktop\lingmu-survival\unity\Assets\Art\Props\T01_axe\T01_axe.fbx", 0.44),
    "tool_pickaxe": (r"C:\Users\1\Desktop\lingmu-survival\unity\Assets\Art\Props\T02_pickaxe\T02_pickaxe.fbx", 0.46),
    "tool_hoe": (r"C:\Users\1\Desktop\lingmu-survival\unity\Assets\Art\Props\T03_hoe\T03_hoe.fbx", 0.78),
    "tool_can": (r"C:\Users\1\Desktop\lingmu-survival\unity\Assets\Art\Props\T04_can\T04_can.fbx", 0.34),
}

# Blender world axes for hero: L=+X, F=-Y, U=+Z
L_AX = Vector((1.0, 0.0, 0.0))
R_AX = Vector((-1.0, 0.0, 0.0))
F_AX = Vector((0.0, -1.0, 0.0))
B_AX = Vector((0.0, 1.0, 0.0))
U_AX = Vector((0.0, 0.0, 1.0))


def smoothstep(edge0, edge1, x):
    if np.ndim(edge0) == 0 and np.ndim(edge1) == 0 and edge1 < edge0:
        t = np.clip((edge0 - x) / max(edge0 - edge1, 1e-8), 0.0, 1.0)
    else:
        t = np.clip((x - edge0) / np.maximum(edge1 - edge0, 1e-8), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def soft_ramp(edge0, edge1, x):
    lin = np.clip((x - edge0) / np.maximum(edge1 - edge0, 1e-8), 0.0, 1.0)
    return 0.55 * lin + 0.45 * (lin * lin * (3.0 - 2.0 * lin))


def sstep(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3.0 - 2.0 * t)


def ease_in(t, p=2.2):
    t = max(0.0, min(1.0, t))
    return t ** p


def ease_out(t, p=2.2):
    t = max(0.0, min(1.0, t))
    return 1.0 - (1.0 - t) ** p


def lerp(a, b, t):
    return a + (b - a) * t


def interp_keyframes(t, kfs, ease="smooth"):
    if t <= kfs[0][0]:
        return kfs[0][1]
    if t >= kfs[-1][0]:
        return kfs[-1][1]
    for i in range(len(kfs) - 1):
        t0, v0 = kfs[i]
        t1, v1 = kfs[i + 1]
        if t0 <= t <= t1:
            u = (t - t0) / max(1e-6, t1 - t0)
            mode = ease[i] if isinstance(ease, (list, tuple)) and i < len(ease) else (ease if isinstance(ease, str) else "smooth")
            if mode == "in":
                w = ease_in(u, 2.0)
            elif mode == "fast_in":
                w = ease_in(u, 2.6)
            elif mode == "out":
                w = ease_out(u, 2.2)
            elif mode == "linear":
                w = u
            else:
                w = sstep(u)
            return lerp(v0, v1, w)
    return kfs[-1][1]


def add_volume_helper_bones(arm):
    """Add extra non-Humanoid volume-preservation helper bones at knee, elbow, hip, shoulder."""
    helpers_spec = [
        ("knee_vol.L", "Left_UpperLeg", "Left_LowerLeg", "knee", 1.0),
        ("knee_vol.R", "Right_UpperLeg", "Right_LowerLeg", "knee", -1.0),
        ("elbow_vol.L", "Left_UpperArm", "Left_LowerArm", "elbow", 1.0),
        ("elbow_vol.R", "Right_UpperArm", "Right_LowerArm", "elbow", -1.0),
        ("hip_vol.L", "Hips", "Left_UpperLeg", "hip", 1.0),
        ("hip_vol.R", "Hips", "Right_UpperLeg", "hip", -1.0),
        ("shoulder_vol.L", "Left_Shoulder", "Left_UpperArm", "shoulder", 1.0),
        ("shoulder_vol.R", "Right_Shoulder", "Right_UpperArm", "shoulder", -1.0),
    ]

    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm.data.edit_bones

    # Make Right arm pivots symmetric with Left arm on the symmetric mesh and un-roll Right_LowerArm
    if "Right_UpperArm" in eb and "Left_UpperArm" in eb:
        eb["Right_UpperArm"].head.x = -eb["Left_UpperArm"].head.x
        eb["Right_Shoulder"].tail.x = -eb["Left_Shoulder"].tail.x
    if "Right_LowerArm" in eb and "Left_LowerArm" in eb:
        eb["Right_LowerArm"].head.x = -eb["Left_LowerArm"].head.x
        eb["Right_UpperArm"].tail.x = -eb["Left_UpperArm"].tail.x
        eb["Right_LowerArm"].align_roll(Vector((0.0, 0.0, 1.0)))

    for hname, pname, dname, kind, side in helpers_spec:
        if hname in eb:
            eb.remove(eb[hname])
        db = eb[dname]
        pb = eb[pname]
        hb = eb.new(hname)
        hb.parent = pb
        hb.use_connect = False
        hb.use_deform = True
        hb.head = db.head.copy()
        hb.tail = db.head + (db.tail - db.head).normalized() * 0.04
        hb.roll = db.roll
    bpy.ops.object.mode_set(mode="OBJECT")

    for hname, pname, dname, kind, side in helpers_spec:
        pb_h = arm.pose.bones[hname]
        pb_h.rotation_mode = "QUATERNION"
        arm.pose.bones[dname].rotation_mode = "QUATERNION"

        c_rot = pb_h.constraints.new("COPY_ROTATION")
        c_rot.name = "Vol_HalfRot"
        c_rot.target = arm
        c_rot.subtarget = dname
        c_rot.target_space = "LOCAL"
        c_rot.owner_space = "LOCAL"
        c_rot.mix_mode = "REPLACE"
        c_rot.influence = 0.5

        m_rest = (arm.matrix_world @ arm.data.bones[hname].matrix_local).to_3x3()
        inv_rest = m_rest.inverted()

        scale_amps = [0.0, 0.0, 0.0]
        if kind == "knee":
            out_local = (inv_rest @ Vector((0.0, -1.0, 0.0))).normalized()
            push_amp = 0.024
            scale_amps = [0.75, 0.0, 0.0]
            ref_ang = math.radians(120.0)
        elif kind == "elbow":
            out_local = (inv_rest @ Vector((0.0, 1.0, 0.0))).normalized()
            push_amp = 0.0
            scale_amps = [0.50, 0.0, 0.0]
            ref_ang = math.radians(120.0)
        elif kind == "hip":
            out_local = (inv_rest @ Vector((0.0, 0.0, -1.0))).normalized()
            push_amp = 0.002
            scale_amps = [0.52, 0.0, 0.0]
            ref_ang = math.radians(90.0)
        else:  # shoulder
            out_local = (inv_rest @ Vector((side * 0.5, 0.0, 0.86))).normalized()
            push_amp = 0.0
            scale_amps = [0.10, 0.0, 0.14]
            ref_ang = math.radians(75.0)

        def add_quat_angle_driver(prop_name, idx, expr_fn):
            fc = pb_h.driver_add(prop_name, idx)
            drv = fc.driver
            drv.type = "SCRIPTED"
            v = drv.variables.new()
            v.name = "qw"
            v.type = "SINGLE_PROP"
            v.targets[0].id = arm
            v.targets[0].data_path = f'pose.bones["{dname}"].rotation_quaternion[0]'
            u_expr = f"max(0.0, min(1.35, (2.0 * acos(min(1.0, abs(qw)))) / {ref_ang:.5f}))"
            drv.expression = expr_fn(u_expr)

        for ax in range(3):
            if abs(out_local[ax]) > 1e-4 and push_amp > 1e-6:
                amp = float(out_local[ax]) * push_amp
                add_quat_angle_driver("location", ax, lambda u, a=amp: f"{a:.6f} * ({u})")
            if scale_amps[ax] > 1e-4:
                sa = scale_amps[ax]
                add_quat_angle_driver("scale", ax, lambda u, s=sa: f"1.0 + {s:.6f} * ({u})")

    return [h[0] for h in helpers_spec]


def reskin_hero(arm, m_obj):
    """Assign clean, leak-free, >=0.05H-gradient skin weights with helper bone sharing (<=4 bones/vert)."""
    me = m_obj.data
    mw = np.array(m_obj.matrix_world, dtype=np.float64)
    n_verts = len(me.vertices)

    co = np.empty(n_verts * 3, dtype=np.float64)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3) @ mw[:3, :3].T + mw[:3, 3]
    H = max(float(co[:, 2].max() - co[:, 2].min()), 1e-5)

    b_names = [b.name for b in arm.data.bones]
    b_idx = {n: i for i, n in enumerate(b_names)}
    n_bones = len(b_names)

    orig_w = np.zeros((n_verts, n_bones), dtype=np.float64)
    vg_to_b = {g.index: b_idx[g.name] for g in m_obj.vertex_groups if g.name in b_idx}
    for v in me.vertices:
        for g in v.groups:
            if g.group in vg_to_b:
                orig_w[v.index, vg_to_b[g.group]] = g.weight

    edges_arr = np.empty(len(me.edges) * 2, dtype=np.int64)
    me.edges.foreach_get("vertices", edges_arr)
    edges_arr = edges_arr.reshape(-1, 2)
    parent = list(range(n_verts))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for a, b in edges_arr:
        ra, rb = find(int(a)), find(int(b))
        if ra != rb:
            parent[ra] = rb

    comp_map = {}
    for i in range(n_verts):
        comp_map.setdefault(find(i), []).append(i)
    comps = sorted(comp_map.values(), key=len, reverse=True)

    for bn in b_names:
        if bn not in m_obj.vertex_groups:
            m_obj.vertex_groups.new(name=bn)

    W = np.zeros((n_verts, n_bones), dtype=np.float64)

    def torso_weights_at(pts):
        z = pts[:, 2]
        u_hs = soft_ramp(0.432, 0.505, z)
        u_sc = soft_ramp(0.458, 0.580, z)
        u_cu = soft_ramp(0.520, 0.605, z)
        w_hip = 1.0 - u_hs
        w_sp = u_hs * (1.0 - u_sc)
        w_ch = u_sc * (1.0 - u_cu)
        w_uc = u_cu * (1.0 - smoothstep(0.598, 0.672, z))
        w_nk = smoothstep(0.590, 0.642, z) * (1.0 - smoothstep(0.648, 0.692, z)) * 0.55
        w_hd = smoothstep(0.618, 0.678, z)
        return w_hip, w_sp, w_ch, w_uc, w_nk, w_hd

    def apply_hip_shorts_blend(rows_idx, pts, force_side=None, z_min=0.0):
        x, y, z = pts[:, 0], pts[:, 1], pts[:, 2]
        m = (z >= z_min) & (z < 0.432)
        if not np.any(m):
            return
        zm = z[m]
        xm = x[m]
        ym = y[m]

        u_hip = soft_ramp(0.315, 0.432, zm)
        hip_vol_bell = 0.36 * (np.sin(np.pi * u_hip) ** 2)

        if force_side is not None:
            z_top = np.where(ym > -0.02, 0.432, 0.415)
            t_leg = 1.0 - soft_ramp(0.315, z_top, zm)
            w_l = np.ones_like(xm) if force_side > 0 else np.zeros_like(xm)
            w_r = 1.0 - w_l
            center_damp = 1.0
        else:
            # Wide L/R blend across crotch (-0.045..+0.045) + continuous 0.315 bottom matching Comp 1
            w_l = smoothstep(-0.045, 0.045, xm)
            w_r = 1.0 - w_l
            center_m = 1.0 - smoothstep(0.005, 0.045, np.abs(xm))
            center_damp = 1.0 - center_m
            z_bot = 0.315 - 0.015 * center_m
            z_top = np.where(ym > -0.02, 0.432, 0.415) - 0.045 * center_m
            t_leg = 1.0 - soft_ramp(z_bot, z_top, zm)

        hv = hip_vol_bell * center_damp
        w_h = (1.0 - hv) * (1.0 - t_leg)
        w_ul = (1.0 - hv) * t_leg

        g = rows_idx[m]
        W[g] = 0.0
        W[g, b_idx["Hips"]] = w_h
        W[g, b_idx["Left_UpperLeg"]] = w_ul * w_l
        W[g, b_idx["Right_UpperLeg"]] = w_ul * w_r
        W[g, b_idx["hip_vol.L"]] = hv * w_l
        W[g, b_idx["hip_vol.R"]] = hv * w_r

    # 1) Secondary components
    for ci in comps[1:]:
        idx = np.array(ci, dtype=np.int64)
        pts = co[idx]
        z_mean = float(pts[:, 2].mean())
        x_mean = float(pts[:, 0].mean())

        if z_mean > 0.70:
            W[idx, b_idx["Head"]] = 1.0
        elif 0.44 < z_mean < 0.58 and abs(x_mean) < 0.03:
            c = pts.mean(axis=0, keepdims=True)
            w_h, w_s, w_c, w_u, _, _ = torso_weights_at(c)
            ts = max(float(w_h[0] + w_s[0] + w_c[0] + w_u[0]), 1e-8)
            W[idx, b_idx["Hips"]] = float(w_h[0]) / ts
            W[idx, b_idx["Spine"]] = float(w_s[0]) / ts
            W[idx, b_idx["Chest"]] = float(w_c[0]) / ts
            W[idx, b_idx["UpperChest"]] = float(w_u[0]) / ts
        elif pts[:, 2].min() < 0.05:
            is_left = x_mean >= 0.0
            side = 1.0 if is_left else -1.0
            pfx = "Left_" if is_left else "Right_"
            vol_pfx = ".L" if is_left else ".R"
            x, y, z = pts[:, 0], pts[:, 1], pts[:, 2]

            u_knee = soft_ramp(0.170, 0.315, z)
            w_kvol = 0.44 * (np.sin(np.pi * u_knee) ** 2)

            z_ank = z - 0.12 * np.maximum(0.0, -0.05 - y)
            u_ank = soft_ramp(0.040, 0.115, z_ank)
            # Wide horizontal & vertical toe-box blend
            u_toe = (1.0 - smoothstep(-0.130, -0.060, y)) * (1.0 - smoothstep(0.062, 0.118, z))

            w_ul = (1.0 - w_kvol) * u_knee
            w_ll = (1.0 - w_kvol) * (1.0 - u_knee) * u_ank
            w_ft = (1.0 - u_ank) * (1.0 - u_toe)
            w_to = (1.0 - u_ank) * u_toe

            lsum = np.maximum(w_ul + w_kvol + w_ll + w_ft + w_to, 1e-8)
            W[idx, b_idx[pfx + "UpperLeg"]] = w_ul / lsum
            W[idx, b_idx["knee_vol" + vol_pfx]] = w_kvol / lsum
            W[idx, b_idx[pfx + "LowerLeg"]] = w_ll / lsum
            W[idx, b_idx[pfx + "Foot"]] = w_ft / lsum
            W[idx, b_idx[pfx + "Toes"]] = w_to / lsum

            apply_hip_shorts_blend(idx, pts, force_side=side, z_min=0.315)
        else:
            W[idx, b_idx["Head"]] = 1.0

    # 2) Main component (Comp 0)
    idx0 = np.array(comps[0], dtype=np.int64)
    pts0 = co[idx0]
    x, y, z = pts0[:, 0], pts0[:, 1], pts0[:, 2]

    w_hip, w_sp, w_ch, w_uc, w_nk, w_hd = torso_weights_at(pts0)

    hair_blend = soft_ramp(0.605, 0.685, z) * np.maximum(
        smoothstep(0.065, 0.095, np.abs(x)),
        smoothstep(0.015, 0.048, y),
    )
    w_hip = w_hip * (1.0 - hair_blend)
    w_sp = w_sp * (1.0 - hair_blend)
    w_ch = w_ch * (1.0 - hair_blend)
    w_uc = w_uc * (1.0 - hair_blend)
    w_nk = w_nk * (1.0 - hair_blend)
    w_hd = w_hd * (1.0 - hair_blend) + hair_blend

    tsum = np.maximum(w_hip + w_sp + w_ch + w_uc + w_nk + w_hd, 1e-8)
    W[idx0, b_idx["Hips"]] = w_hip / tsum
    W[idx0, b_idx["Spine"]] = w_sp / tsum
    W[idx0, b_idx["Chest"]] = w_ch / tsum
    W[idx0, b_idx["UpperChest"]] = w_uc / tsum
    W[idx0, b_idx["Neck"]] = w_nk / tsum
    W[idx0, b_idx["Head"]] = w_hd / tsum

    apply_hip_shorts_blend(idx0, pts0, force_side=None, z_min=0.0)

    for is_left in (True, False):
        side = 1.0 if is_left else -1.0
        pfx = "Left_" if is_left else "Right_"
        vol_pfx = ".L" if is_left else ".R"
        ua_b = arm.data.bones[pfx + "UpperArm"]
        la_b = arm.data.bones[pfx + "LowerArm"]
        ha_b = arm.data.bones[pfx + "Hand"]
        la_head = np.array(arm.matrix_world @ la_b.head_local, dtype=np.float64)
        ha_head = np.array(arm.matrix_world @ ha_b.head_local, dtype=np.float64)
        arm_ax = np.array(((arm.matrix_world @ ha_b.head_local) - (arm.matrix_world @ ua_b.head_local)).normalized(), dtype=np.float64)

        px = x * side
        # Sleeve begins past ribcage wall (apx > 0.088, z >= 0.529); gentle vertical ramp on ribcage side (0.505..0.590)
        arm_cand = (px > 0.045) & (z > 0.505) & (z < 0.635)
        if not arm_cand.any():
            continue
        rows = np.where(arm_cand)[0]
        apx = px[rows]
        apts = pts0[rows]
        az = apts[:, 2]
        ay = apts[:, 1]

        # Outer starts cleanly outside ribcage wall (0.086..0.114), eliminating the 14mm ribcage shelf
        z_gate = smoothstep(0.515, 0.590, az) * (1.0 - smoothstep(0.614, 0.635, az))
        y_gate = smoothstep(-0.118, -0.068, ay) * (1.0 - smoothstep(0.012, 0.048, ay))
        outer = soft_ramp(0.086, 0.114, apx) * smoothstep(0.505, 0.522, az)
        arm_blend = np.maximum(outer, soft_ramp(0.045, 0.096, apx) * z_gate * y_gate)
        arm_blend *= np.where(apx < 0.106, 1.0 - smoothstep(0.618, 0.635, az), 1.0)

        d_el = (apts - la_head) @ arm_ax
        d_wr = (apts - ha_head) @ arm_ax

        # Wide 0.050H shoulder->UpperArm (0.082..0.132); shoulder_vol wraps 360° around armpit & deltoid
        u_sh_ua = soft_ramp(0.082, 0.132, apx)
        w_svol = 0.34 * (np.sin(np.pi * u_sh_ua) ** 2)

        u_el = soft_ramp(-0.036 * H, 0.058 * H, d_el)
        w_evol = 0.42 * (np.sin(np.pi * soft_ramp(-0.036 * H, 0.050 * H, d_el)) ** 2)

        u_wr = smoothstep(-0.014 * H, 0.026 * H, d_wr)

        w_sh = (1.0 - w_svol) * (1.0 - u_sh_ua)
        w_ua = (1.0 - w_svol) * u_sh_ua * (1.0 - w_evol) * (1.0 - u_el)
        w_la = (1.0 - w_evol) * u_el * (1.0 - u_wr)
        w_ha = u_wr

        asum = np.maximum(w_sh + w_svol + w_ua + w_evol + w_la + w_ha, 1e-8)

        g_rows = idx0[rows]
        finger_mask = d_wr > 0.026 * H
        arm_only = ~finger_mask

        if arm_only.any():
            gr = g_rows[arm_only]
            ab = arm_blend[arm_only]
            # Smooth 65mm vertical torso->UpperChest blend before u_sh_ua settles
            torso_uc = soft_ramp(0.055, 0.088, apx[arm_only]) * soft_ramp(0.505, 0.545, az[arm_only])
            t_cur = W[gr].copy()
            t_sum_v = t_cur[:, b_idx["Hips"]] + t_cur[:, b_idx["Spine"]] + t_cur[:, b_idx["Chest"]] + t_cur[:, b_idx["UpperChest"]]
            W[gr] = t_cur * (1.0 - torso_uc[:, None])
            W[gr, b_idx["UpperChest"]] += t_sum_v * torso_uc

            W[gr] *= (1.0 - ab[:, None])
            W[gr, b_idx[pfx + "Shoulder"]] += ab * (w_sh[arm_only] / asum[arm_only])
            W[gr, b_idx["shoulder_vol" + vol_pfx]] += ab * (w_svol[arm_only] / asum[arm_only])
            W[gr, b_idx[pfx + "UpperArm"]] += ab * (w_ua[arm_only] / asum[arm_only])
            W[gr, b_idx["elbow_vol" + vol_pfx]] += ab * (w_evol[arm_only] / asum[arm_only])
            W[gr, b_idx[pfx + "LowerArm"]] += ab * (w_la[arm_only] / asum[arm_only])
            W[gr, b_idx[pfx + "Hand"]] += ab * (w_ha[arm_only] / asum[arm_only])

        if finger_mask.any():
            gr = g_rows[finger_mask]
            f_pts = apts[finger_mask]
            f_px = apx[finger_mask]
            f_y = f_pts[:, 1]
            # Diagonal cleft between Thumb and Index; delay u_tp past cleft blend so <=4 bones/vert holds cleanly
            th_p = np.array(arm.matrix_world @ arm.data.bones[pfx + "ThumbProximal"].head_local, dtype=np.float64)
            th_i = np.array(arm.matrix_world @ arm.data.bones[pfx + "ThumbIntermediate"].head_local, dtype=np.float64)
            th_d = np.array(arm.matrix_world @ arm.data.bones[pfx + "ThumbDistal"].head_local, dtype=np.float64)
            mp_x = abs(float((arm.matrix_world @ arm.data.bones[pfx + "MiddleProximal"].head_local).x))
            mi_x = abs(float((arm.matrix_world @ arm.data.bones[pfx + "MiddleIntermediate"].head_local).x))
            md_x = abs(float((arm.matrix_world @ arm.data.bones[pfx + "MiddleDistal"].head_local).x))

            thumb_cleft_y = -0.048 - 0.55 * np.maximum(0.0, f_px - 0.285)
            thumb_mask = (1.0 - smoothstep(thumb_cleft_y - 0.010, thumb_cleft_y + 0.006, f_y)) * (1.0 - smoothstep(0.312, 0.324, f_px))
            thumb_inner = smoothstep(0.15, 0.55, thumb_mask)
            th_ax = (th_d - th_p) / max(np.linalg.norm(th_d - th_p), 1e-6)
            d_th = (f_pts - th_p) @ th_ax
            u_tp = soft_ramp(-0.004 * H, 0.018 * H, d_th) * thumb_inner
            u_ti = soft_ramp(0.008 * H, 0.030 * H, d_th) * thumb_inner
            u_td = soft_ramp(0.020 * H, 0.042 * H, d_th) * thumb_inner
            w_th_h = (1.0 - u_tp)
            w_th_p = u_tp * (1.0 - u_ti)
            w_th_i = u_ti * (1.0 - u_td)
            w_th_d = u_td

            u_fp = soft_ramp(mp_x - 0.024 * H, mp_x + 0.016 * H, f_px)
            u_fi = soft_ramp(mi_x - 0.020 * H, md_x + 0.012 * H, f_px)
            u_fd = soft_ramp(md_x - 0.018 * H, md_x + 0.020 * H, f_px)
            w_f_h = (1.0 - u_fp)
            w_f_p = u_fp * (1.0 - u_fi)
            w_f_i = u_fi * (1.0 - u_fd)
            w_f_d = u_fd

            W[gr] = 0.0
            W[gr, b_idx[pfx + "Hand"]] = (1.0 - thumb_mask) * w_f_h + thumb_mask * w_th_h
            W[gr, b_idx[pfx + "MiddleProximal"]] = (1.0 - thumb_mask) * w_f_p
            W[gr, b_idx[pfx + "MiddleIntermediate"]] = (1.0 - thumb_mask) * w_f_i
            W[gr, b_idx[pfx + "MiddleDistal"]] = (1.0 - thumb_mask) * w_f_d
            W[gr, b_idx[pfx + "ThumbProximal"]] = thumb_mask * w_th_p
            W[gr, b_idx[pfx + "ThumbIntermediate"]] = thumb_mask * w_th_i
            W[gr, b_idx[pfx + "ThumbDistal"]] = thumb_mask * w_th_d

    # 2b) Localized 2-pass graph smoothing strictly in neck crease (without touching buttons/rigid head/hands/shoulder)
    adj = [[] for _ in range(n_verts)]
    for ed in me.edges:
        a, b = int(ed.vertices[0]), int(ed.vertices[1])
        adj[a].append(b)
        adj[b].append(a)
    sm_neck = (np.abs(co[:, 0]) < 0.065) & (co[:, 2] > 0.600) & (co[:, 2] < 0.682) & ~(W[:, b_idx["Head"]] > 0.99)
    sm_rows = np.flatnonzero(sm_neck)
    for _ in range(4):
        W_next = W.copy()
        for vi in sm_rows:
            nb = adj[vi]
            if nb:
                W_next[vi] = 0.65 * W[vi] + 0.35 * W[nb].mean(axis=0)
        W = W_next

    # 3) Enforce Unity 4-bone limit & exact normalization = 1.0
    for i in range(n_verts):
        row = W[i]
        nz = np.flatnonzero(row > 1e-4)
        if len(nz) == 0:
            row = np.zeros_like(row)
            row[b_idx["Hips"]] = 1.0
            W[i] = row
            continue
        if len(nz) > 4:
            top4 = nz[np.argsort(-row[nz])[:4]]
            keep = np.zeros_like(row)
            keep[top4] = row[top4]
            row = keep
        else:
            keep = np.zeros_like(row)
            keep[nz] = row[nz]
            row = keep
        row /= row.sum()
        W[i] = row

    for v in me.vertices:
        v_id = v.index
        for g in list(v.groups):
            m_obj.vertex_groups[g.group].remove([v_id])
        nz = np.flatnonzero(W[v_id] > 1e-4)
        for bi in nz:
            m_obj.vertex_groups[b_names[bi]].add([v_id], float(W[v_id, bi]), "REPLACE")
    print(f"RESKINNED {m_obj.name}: {n_verts} verts, max bones/vert={int((W > 1e-4).sum(1).max())}")


def extract_old_clips():
    """Import OLD_FBX and extract all 21 actions (rest bone quats, per-frame local rots, Hips shifts, leg len)."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=OLD_FBX, use_image_search=False, use_anim=True)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    sc = bpy.context.scene
    sc.render.fps = int(FPS)
    sc.render.fps_base = 1.0
    dg = bpy.context.evaluated_depsgraph_get()

    old_bones = {b.name: b for b in arm.data.bones}
    old_rest_q = {n: (arm.matrix_world @ b.matrix_local).to_quaternion().normalized() for n, b in old_bones.items()}
    old_leg_len = float(
        (arm.matrix_world @ old_bones["Left_UpperLeg"].head_local).z
        - (arm.matrix_world @ old_bones["Left_Foot"].tail_local).z
    )
    old_hips_rest_pos = (arm.matrix_world @ old_bones["Hips"].head_local).copy()

    clips = {}
    arm.animation_data_create()
    for act in list(bpy.data.actions):
        short = act.name.split("|")[-1]
        short = RESTORE_TAKE_NAMES.get(short, short)
        f0, f1 = int(round(act.frame_range[0])), int(round(act.frame_range[1]))
        arm.animation_data.action = act
        frames = {}
        for f in range(f0, f1 + 1):
            sc.frame_set(f)
            dg.update()
            world_rots = {}
            for pb in arm.pose.bones:
                world_rots[pb.name] = (arm.matrix_world @ pb.matrix).to_quaternion().normalized()
            hips_world_pos = (arm.matrix_world @ arm.pose.bones["Hips"].matrix).translation.copy()
            hips_delta_world = hips_world_pos - old_hips_rest_pos
            frames[f] = (world_rots, hips_delta_world)
        clips[short] = (f0, f1, frames)
        print(f"EXTRACTED_OLD {short!r}: frames {f0}..{f1}", flush=True)

    return old_rest_q, old_leg_len, clips


def write_bone_curves(act, frame_nums, rot_dict, loc_dict=None, scale_dict=None):
    """Fast bulk FCurve writer using keyframe_points.foreach_set instead of O(N^2) keyframe_insert."""
    n = len(frame_nums)
    f_arr = np.asarray(frame_nums, dtype=np.float32)

    def add_curve(data_path, idx, vals):
        fc = act.fcurves.find(data_path, index=idx)
        if fc is None:
            fc = act.fcurves.new(data_path=data_path, index=idx)
        else:
            fc.keyframe_points.clear()
        fc.keyframe_points.add(n)
        co = np.empty(n * 2, dtype=np.float32)
        co[0::2] = f_arr
        co[1::2] = np.asarray(vals, dtype=np.float32)
        fc.keyframe_points.foreach_set("co", co)
        for kp in fc.keyframe_points:
            kp.interpolation = "LINEAR"
        fc.update()

    for bn, arr in rot_dict.items():
        # arr shape: (n, 4)
        dp = f'pose.bones["{bn}"].rotation_quaternion'
        for idx in range(4):
            add_curve(dp, idx, arr[:, idx])
    if loc_dict:
        for bn, arr in loc_dict.items():
            dp = f'pose.bones["{bn}"].location'
            for idx in range(3):
                add_curve(dp, idx, arr[:, idx])
    if scale_dict:
        for bn, arr in scale_dict.items():
            dp = f'pose.bones["{bn}"].scale'
            for idx in range(3):
                add_curve(dp, idx, arr[:, idx])


def build_new_rig():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=NEW_FBX, use_image_search=False, use_anim=False)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    hero = next(o for o in bpy.data.objects if o.type == "MESH")
    arm.animation_data_create()
    sc = bpy.context.scene
    sc.render.fps = int(FPS)
    sc.render.fps_base = 1.0

    helpers = add_volume_helper_bones(arm)
    reskin_hero(arm, hero)
    return arm, hero, helpers


def dump_test_npz(arm, hero):
    bones = list(arm.data.bones)
    names = [b.name for b in bones]
    parent = np.array([names.index(b.parent.name) if b.parent else -1 for b in bones])
    mesh = hero.data
    dg = bpy.context.evaluated_depsgraph_get()

    def points():
        bpy.context.view_layer.update()
        dg.update()
        ev = hero.evaluated_get(dg)
        co = np.empty((len(mesh.vertices), 3), np.float32)
        ev.data.vertices.foreach_get("co", co.ravel())
        mat = np.array(ev.matrix_world)
        return (co @ mat[:3, :3].T + mat[:3, 3]).astype("f")

    def clear():
        arm.animation_data.action = None
        for p in arm.pose.bones:
            p.matrix_basis = Matrix.Identity(4)
        bpy.context.view_layer.update()

    clear()
    head = np.array([arm.matrix_world @ b.head_local for b in bones])
    tail = np.array([arm.matrix_world @ b.tail_local for b in bones])
    v = points()
    edges = np.array([tuple(e.vertices) for e in mesh.edges], np.int32)
    mesh.calc_loop_triangles()
    faces = np.array([tuple(t.vertices) for t in mesh.loop_triangles], np.int32)
    uv = np.array([u.uv[:] for u in mesh.uv_layers.active.data], np.float32)[np.array([tuple(t.loops) for t in mesh.loop_triangles])]
    w = np.zeros((len(v), len(bones)), np.float32)
    ids = {g.index: names.index(g.name) for g in hero.vertex_groups if g.name in names}
    for vert in mesh.vertices:
        for g in vert.groups:
            if g.group in ids:
                w[vert.index, ids[g.group]] = g.weight

    out = dict(v=v, edges=edges, faces=faces, uv=uv, names=names, w=w, head=head, tail=tail, parent=parent, front=-1)
    lut = {n: i for i, n in enumerate(names)}

    def rot(n, axis, deg):
        i = lut[n]
        orient = (arm.matrix_world @ bones[i].matrix_local).to_quaternion()
        p = arm.pose.bones[n]
        p.rotation_mode = "QUATERNION"
        p.rotation_quaternion = orient.inverted() @ Quaternion(Vector(axis), math.radians(deg)) @ orient

    def setdir(n, d):
        i = lut[n]
        src_v = Vector(tail[i] - head[i]).normalized()
        q = src_v.rotation_difference(Vector(d).normalized())
        rot(n, q.axis, math.degrees(q.angle))

    fwd = -1
    for key in ("tpose", "squat", "bend", "raise", "elbow"):
        clear()
        if key == "bend":
            rot("Spine", (1, 0, 0), -fwd * 45)
        for side in ("L", "R"):
            pfx = "Left_" if side == "L" else "Right_"
            a = pfx + "UpperArm"
            idx = lut[a]
            sgn = 1 if (tail[idx][0] - head[idx][0]) >= 0 else -1
            if key in ("tpose", "raise"):
                ang = math.radians(60 if key == "raise" else 0)
                setdir(a, (sgn * math.cos(ang), 0, math.sin(ang)))
            if key == "squat":
                rot(pfx + "UpperLeg", (1, 0, 0), fwd * 90)
                rot(pfx + "LowerLeg", (1, 0, 0), -fwd * 120)
                rot(pfx + "Foot", (1, 0, 0), fwd * 30)
            if key == "elbow":
                n = pfx + "LowerArm"
                i = lut[n]
                vec = Vector(tail[i] - head[i])
                axis = vec.cross(Vector((0, fwd, 0))).normalized()
                rot(n, axis, 120)
        out[key] = points()

    np.savez(TEST_NPZ, **out)
    print("WROTE_TEST_NPZ:", TEST_NPZ)


def transfer_and_adapt_clips(arm, hero, helpers, old_rest_q, old_leg_len, clips):
    """Transfer all 21 clips from old to new, adapt 6 labor clips via IK, ground-clamp, and bake helper bones."""
    sc = bpy.context.scene
    dg = bpy.context.evaluated_depsgraph_get()

    new_bones = {b.name: b for b in arm.data.bones}
    new_rest_q = {n: (arm.matrix_world @ b.matrix_local).to_quaternion().normalized() for n, b in new_bones.items()}
    new_leg_len = float(
        (arm.matrix_world @ new_bones["Left_UpperLeg"].head_local).z
        - (arm.matrix_world @ new_bones["Left_Foot"].tail_local).z
    )
    leg_ratio = new_leg_len / max(old_leg_len, 1e-5)
    print(f"LEG_LENGTH: old={old_leg_len:.5f}, new={new_leg_len:.5f}, ratio={leg_ratio:.4f}")

    hips_inv_rest_rot = new_rest_q["Hips"].inverted()
    # Topological parent-before-child ordering of common bones
    topo_bones = []
    def _walk(b):
        if b.name in old_rest_q:
            topo_bones.append(b.name)
        for ch in b.children:
            _walk(ch)
    for b in arm.data.bones:
        if b.parent is None:
            _walk(b)

    # Align world bone +Y axes while preserving each new bone's skinning roll around +Y
    roll_diff = {}
    y_axis = Vector((0.0, 1.0, 0.0))
    for n in topo_bones:
        old_y = old_rest_q[n] @ y_axis
        new_y = new_rest_q[n] @ y_axis
        q_swing = old_y.rotation_difference(new_y)
        roll_diff[n] = ((q_swing @ old_rest_q[n]).inverted() @ new_rest_q[n]).normalized()

    def solve_frame_local_quats(old_world_rots):
        world_posed = {}
        local_q = {}
        for bn in topo_bones:
            par = new_bones[bn].parent
            if par is None or par.name not in world_posed:
                base_q = new_rest_q[bn]
            else:
                base_q = (world_posed[par.name] @ (new_rest_q[par.name].inverted() @ new_rest_q[bn])).normalized()
            target_w = (old_world_rots[bn] @ roll_diff[bn]).normalized()
            ql = (base_q.inverted() @ target_w).normalized()
            local_q[bn] = ql
            world_posed[bn] = target_w
        return local_q

    def eval_min_z():
        bpy.context.view_layer.update()
        dg.update()
        ev = hero.evaluated_get(dg)
        me = ev.to_mesh()
        co = np.empty(len(me.vertices) * 3, np.float32)
        me.vertices.foreach_get("co", co)
        co = co.reshape(-1, 3)
        mw = np.array(hero.matrix_world, np.float32)
        z = (co @ mw[:3, :3].T + mw[:3, 3])[:, 2]
        ev.to_mesh_clear()
        return float(z.min()), float(z.max())

    # 1) Create & transfer all 21 actions onto the new rig matching world-space bone orientations
    for p in arm.pose.bones:
        p.rotation_mode = "QUATERNION"

    common_bones = topo_bones
    for a in list(bpy.data.actions):
        bpy.data.actions.remove(a)

    # First check idle frame 1 ground offset so grounded poses match z=0.0
    idle_f0, idle_f1, idle_frames = clips["idle.001"]
    for p in arm.pose.bones:
        p.matrix_basis = Matrix.Identity(4)
    wrots0, hdw0 = idle_frames[idle_f0]
    lq0 = solve_frame_local_quats(wrots0)
    for bn in common_bones:
        arm.pose.bones[bn].rotation_quaternion = lq0[bn]
    arm.pose.bones["Hips"].location = hips_inv_rest_rot @ (hdw0 * leg_ratio)
    idle_zmin, idle_zmax = eval_min_z()
    H_idle = idle_zmax - idle_zmin
    print(f"Transferred idle frame 1 before ground fix: zmin={idle_zmin:+.5f}, H={H_idle:.5f}")

    GROUNDED_CLIPS = {
        "idle.001", "look_around.001", "greet_01.001", "cheer.001", "wave_goodbye_01.001",
        "hit_to_body_01.001", "sit.001", "chop.001", "dig.001", "shovel.001",
        "双手拿着一张网，稍微往后蓄力，然后用力把网",
    }
    WALK_RUN_CLIPS = {"walk.001", "run.001", "一个小男孩开心地向前轻快奔跑，步子迈得大，"}
    LABOR_IK_CLIPS = {
        "站在原地，双手握住斧头的手柄放在右肩后面，",
        "站在原地，双手一前一后握住长柄锄头，把锄头",
        "站在原地，双手握住镐子的手柄，把镐子高高举",
        "弯腰蹲下，用右手从地上捡起一个小东西，站起",
        "dig.001",
        "右手提着一个浇水壶，向前下方倾斜壶嘴浇水，",
    }

    for act_name, (f0, f1, frames) in clips.items():
        act = bpy.data.actions.new(name=act_name)
        act.use_fake_user = True
        if act_name in LABOR_IK_CLIPS:
            continue  # will be generated cleanly via procedural IK below

        frame_nums = list(range(f0, f1 + 1))
        nf = len(frame_nums)
        rot_buf = {bn: np.empty((nf, 4), dtype=np.float32) for bn in common_bones}
        loc_buf = {"Hips": np.empty((nf, 3), dtype=np.float32)}
        prev_lq = {}

        for fi, f in enumerate(frame_nums):
            wrots, hdw = frames[f]
            lq = solve_frame_local_quats(wrots)
            for bn in common_bones:
                q = lq[bn]
                if bn in prev_lq and q.dot(prev_lq[bn]) < 0.0:
                    q = -q
                prev_lq[bn] = q
                rot_buf[bn][fi] = (q.w, q.x, q.y, q.z)
                arm.pose.bones[bn].rotation_quaternion = q
            hips_shift_w = hdw * leg_ratio
            arm.pose.bones["Hips"].location = hips_inv_rest_rot @ hips_shift_w
            zmin, _ = eval_min_z()

            # Prevent ground sinking (< -0.008 H) on ALL clips; snap grounded clips so feet don't float > 0.012 H
            dz_fix = 0.0
            if zmin < -0.008 * H_idle:
                dz_fix = -zmin - 0.002 * H_idle
            elif act_name in GROUNDED_CLIPS and zmin > 0.012 * H_idle:
                dz_fix = -zmin
            elif act_name in WALK_RUN_CLIPS and zmin > 0.025 * H_idle:
                dz_fix = -zmin + 0.018 * H_idle

            if abs(dz_fix) > 1e-5:
                hips_shift_w = hips_shift_w + Vector((0.0, 0.0, dz_fix))
            loc_final = hips_inv_rest_rot @ hips_shift_w
            loc_buf["Hips"][fi] = (loc_final.x, loc_final.y, loc_final.z)

        write_bone_curves(act, frame_nums, rot_buf, loc_buf)
        print(f"TRANSFERRED {act_name!r}: frames {f0}..{f1}", flush=True)

    # 2) Re-solve the 6 labor clips directly on the new skeleton using redo_hero_actions.py IK
    idle_act = bpy.data.actions["idle.001"]
    arm.animation_data.action = idle_act
    sc.frame_set(1)
    dg.update()

    ground_b, zmax_b = eval_min_z()
    H_b = zmax_b - ground_b
    scale_to_m = HERO_H_UNITY / H_b
    M2B = 1.0 / scale_to_m

    def pb_world_mat(bn):
        return arm.matrix_world @ arm.pose.bones[bn].matrix

    def pb_world_pos(bn):
        return pb_world_mat(bn).translation.copy()

    IDLE_Q = {pb.name: pb.rotation_quaternion.copy() for pb in arm.pose.bones}
    IDLE_LOC = {pb.name: pb.location.copy() for pb in arm.pose.bones}
    IDLE_WORLD_POS = {pb.name: pb_world_pos(pb.name) for pb in arm.pose.bones}
    IDLE_WORLD_Q = {pb.name: pb_world_mat(pb.name).to_quaternion() for pb in arm.pose.bones}

    TOOL_SPECS = {}
    for tkey, (tpath, target_len_m) in TOOLS.items():
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=tpath)
        new_objs = [o for o in bpy.data.objects if o not in before]
        tmesh = max([o for o in new_objs if o.type == "MESH"], key=lambda o: len(o.data.vertices))
        tmesh.data.transform(tmesh.matrix_world)
        vs = np.array([v.co[:] for v in tmesh.data.vertices])
        bmin, bmax = vs.min(0), vs.max(0)
        bsize = bmax - bmin
        bcenter = 0.5 * (bmin + bmax)
        order = sorted([0, 1, 2], key=lambda i: bsize[i], reverse=True)
        ai, wi = order[0], order[1]
        along = Vector([1 if i == ai else 0 for i in range(3)])
        work = Vector([1 if i == wi else 0 for i in range(3)])
        if Vector(bcenter).dot(along) < 0: along = -along
        if Vector(bcenter).dot(work) < 0: work = -work
        if tkey == "tool_can": work = -work
        tip_local = Vector(bcenter) + along * (bsize[ai] * 0.5) + work * (bsize[wi] * 0.16)
        target_len_b = target_len_m * M2B
        tool_scale = target_len_b / max(1e-4, float(bsize[ai]))
        src_side = work.cross(along).normalized()
        R_src = Matrix((src_side, along, work)).transposed()
        tip_in_basis = (R_src.inverted() @ tip_local) * tool_scale
        TOOL_SPECS[tkey] = tip_in_basis
        for o in new_objs:
            bpy.data.objects.remove(o, do_unlink=True)

    F_HAND_LEN = (IDLE_WORLD_POS["Right_MiddleProximal"] - IDLE_WORLD_POS["Right_Hand"]).length

    def pt_to_blender(fwd_m, right_m, height_m):
        return Vector((-right_m * M2B, -fwd_m * M2B, ground_b + height_m * M2B))

    def blender_to_m(v):
        return (-v.y * scale_to_m, -v.x * scale_to_m, (v.z - ground_b) * scale_to_m)

    def solve_hand_for_tool_tip(tkey, tip_target_b, hand_f_dir, hand_across_dir):
        f = hand_f_dir.normalized()
        ac = (hand_across_dir - f * hand_across_dir.dot(f)).normalized()
        palm = -(f.cross(ac)).normalized()
        tgt_work = (-f if tkey == "tool_can" else f).normalized()
        tgt_along = ac
        tgt_side = tgt_work.cross(tgt_along).normalized()
        tgt_work = tgt_along.cross(tgt_side).normalized()
        tip_b = TOOL_SPECS[tkey]
        tip_offset_from_grip = tgt_side * tip_b.x + tgt_along * tip_b.y + tgt_work * tip_b.z
        grip_offset_from_hand = f * (F_HAND_LEN * 0.55) + palm * (F_HAND_LEN * 0.28)
        return tip_target_b - tip_offset_from_grip - grip_offset_from_hand

    def measure_actual_tip(tkey):
        h = pb_world_pos("Right_Hand")
        f = (pb_world_pos("Right_MiddleProximal") - h)
        fl = max(0.02 * M2B, f.length)
        f.normalize()
        ac = (pb_world_pos("Right_IndexProximal") - pb_world_pos("Right_PinkyProximal"))
        ac = (ac - f * ac.dot(f)).normalized()
        palm = -(f.cross(ac)).normalized()
        pos = h + f * (fl * 0.55) + palm * (fl * 0.28)
        tgt_work = (-f if tkey == "tool_can" else f).normalized()
        tgt_along = ac
        tgt_side = tgt_work.cross(tgt_along).normalized()
        tgt_work = tgt_along.cross(tgt_side).normalized()
        tip_b = TOOL_SPECS[tkey]
        return pos + tgt_side * tip_b.x + tgt_along * tip_b.y + tgt_work * tip_b.z

    def reset_to_idle():
        for pb in arm.pose.bones:
            if pb.name in helpers:
                continue
            pb.rotation_mode = "QUATERNION"
            pb.rotation_quaternion = IDLE_Q[pb.name].copy()
            pb.location = IDLE_LOC[pb.name].copy()
            pb.scale = (1.0, 1.0, 1.0)
        dg.update()

    def rotate_bone_world_delta(bn, q_world_delta):
        pb = arm.pose.bones[bn]
        m_cur = arm.matrix_world @ pb.matrix
        q_new = (q_world_delta @ m_cur.to_quaternion()).normalized()
        m_new = Matrix.LocRotScale(m_cur.translation, q_new, m_cur.to_scale())
        pb.matrix = arm.matrix_world.inverted() @ m_new
        dg.update()

    def aim_bone_world(bn, target_dir):
        pb = arm.pose.bones[bn]
        m_cur = arm.matrix_world @ pb.matrix
        cur_y = m_cur.to_3x3().col[1].normalized()
        tgt_y = target_dir.normalized()
        dq = cur_y.rotation_difference(tgt_y)
        q_new = (dq @ m_cur.to_quaternion()).normalized()
        m_new = Matrix.LocRotScale(m_cur.translation, q_new, m_cur.to_scale())
        pb.matrix = arm.matrix_world.inverted() @ m_new
        dg.update()

    def solve_two_bone_ik(upper_bn, lower_bn, end_bn, target_pos, pole_dir, min_bend=0.06):
        p0 = pb_world_pos(upper_bn)
        p1 = pb_world_pos(lower_bn)
        p2 = pb_world_pos(end_bn)
        L1 = (p1 - p0).length
        L2 = (p2 - p1).length
        to_t = target_pos - p0
        d = to_t.length
        max_d = (L1 + L2) * 0.992
        min_d = abs(L1 - L2) + 0.01
        if d > max_d: d = max_d
        elif d < min_d: d = min_d
        dir_t = to_t.normalized() if to_t.length > 1e-6 else Vector((0, 0, -1))
        cos_a = max(-1.0, min(1.0, (L1 * L1 + d * d - L2 * L2) / (2.0 * L1 * d)))
        sin_a = math.sqrt(max(0.0, 1.0 - cos_a * cos_a))
        if sin_a < min_bend:
            sin_a = min_bend
            cos_a = math.sqrt(max(0.0, 1.0 - sin_a * sin_a))
        bend_plane = pole_dir - dir_t * pole_dir.dot(dir_t)
        if bend_plane.length < 1e-5:
            bend_plane = dir_t.cross(L_AX)
            if bend_plane.length < 1e-5:
                bend_plane = dir_t.cross(F_AX)
        bend_plane.normalize()
        p1_new = p0 + (dir_t * cos_a + bend_plane * sin_a) * L1
        p2_new = p0 + dir_t * d
        aim_bone_world(upper_bn, p1_new - p0)
        aim_bone_world(lower_bn, p2_new - p1_new)

    def orient_right_hand_world(f_dir, across_dir):
        f_tgt = f_dir.normalized()
        ac_tgt = (across_dir - f_tgt * across_dir.dot(f_tgt)).normalized()
        palm_tgt = -(f_tgt.cross(ac_tgt)).normalized()
        h = pb_world_pos("Right_Hand")
        f_cur = (pb_world_pos("Right_MiddleProximal") - h).normalized()
        ac_cur = (pb_world_pos("Right_IndexProximal") - pb_world_pos("Right_PinkyProximal"))
        ac_cur = (ac_cur - f_cur * ac_cur.dot(f_cur)).normalized()
        p_cur = -(f_cur.cross(ac_cur)).normalized()
        M_cur = Matrix((f_cur, ac_cur, p_cur)).transposed()
        M_tgt = Matrix((f_tgt, ac_tgt, palm_tgt)).transposed()
        R_delta = (M_tgt @ M_cur.inverted()).to_quaternion()
        rotate_bone_world_delta("Right_Hand", R_delta)

    def make_right_fist(curl=1.0):
        h = pb_world_pos("Right_Hand")
        f = (pb_world_pos("Right_MiddleProximal") - h).normalized()
        ac = (pb_world_pos("Right_IndexProximal") - pb_world_pos("Right_PinkyProximal"))
        ac = (ac - f * ac.dot(f)).normalized()
        palm = -(f.cross(ac)).normalized()
        axis_finger = -ac
        c = curl * 0.62
        for finger in ("Index", "Middle", "Ring", "Pinky"):
            rotate_bone_world_delta(f"Right_{finger}Proximal", Quaternion(axis_finger, c * 1.05))
            rotate_bone_world_delta(f"Right_{finger}Intermediate", Quaternion(axis_finger, c * 1.20))
            rotate_bone_world_delta(f"Right_{finger}Distal", Quaternion(axis_finger, c * 0.90))
        rotate_bone_world_delta("Right_ThumbProximal", Quaternion(ac, c * 0.22))
        rotate_bone_world_delta("Right_ThumbIntermediate", Quaternion(ac, c * 0.20))
        rotate_bone_world_delta("Right_ThumbDistal", Quaternion(ac, c * 0.15))

    def set_torso(pitch_fwd=0.0, roll_right=0.0, yaw_left=0.0, head_pitch=0.0, head_yaw=0.0):
        for bn, w in (("Spine", 0.28), ("Chest", 0.36), ("UpperChest", 0.36)):
            q = (Quaternion(U_AX, yaw_left * w)
                 @ Quaternion(F_AX, roll_right * w)
                 @ Quaternion(L_AX, pitch_fwd * w))
            rotate_bone_world_delta(bn, q)
        for bn, w in (("Neck", 0.35), ("Head", 0.65)):
            q = Quaternion(U_AX, head_yaw * w) @ Quaternion(L_AX, head_pitch * w)
            rotate_bone_world_delta(bn, q)

    def place_feet(hips_shift_b, l_foot_pos, r_foot_pos, l_yaw=0.1, r_yaw=-0.1, hips_yaw=0.0, hips_pitch=0.0, knee_out=0.25):
        pb_hips = arm.pose.bones["Hips"]
        new_hips_pos = IDLE_WORLD_POS["Hips"] + hips_shift_b
        q_hips = (Quaternion(U_AX, hips_yaw) @ Quaternion(L_AX, hips_pitch) @ IDLE_WORLD_Q["Hips"]).normalized()
        pb_hips.matrix = arm.matrix_world.inverted() @ Matrix.LocRotScale(new_hips_pos, q_hips, (1.0, 1.0, 1.0))
        dg.update()

        lq0 = IDLE_WORLD_Q["Left_Foot"]
        rq0 = IDLE_WORLD_Q["Right_Foot"]
        solve_two_bone_ik("Left_UpperLeg", "Left_LowerLeg", "Left_Foot", l_foot_pos,
                          (F_AX + L_AX * knee_out).normalized(), min_bend=0.10)
        solve_two_bone_ik("Right_UpperLeg", "Right_LowerLeg", "Right_Foot", r_foot_pos,
                          (F_AX + R_AX * knee_out).normalized(), min_bend=0.10)
        for bn, q0, yw in (("Left_Foot", lq0, l_yaw), ("Right_Foot", rq0, r_yaw)):
            pb = arm.pose.bones[bn]
            m_cur = arm.matrix_world @ pb.matrix
            q_tgt = Quaternion(U_AX, yw) @ q0
            m_new = Matrix.LocRotScale(m_cur.translation, q_tgt, m_cur.to_scale())
            pb.matrix = arm.matrix_world.inverted() @ m_new
        dg.update()

    LF0 = IDLE_WORLD_POS["Left_Foot"].copy()
    RF0 = IDLE_WORLD_POS["Right_Foot"].copy()

    def write_clip(action_name, frame_start, frame_end, eval_fn, f_range_end=None, check_frame=None, check_tool=None):
        act = bpy.data.actions[action_name]
        act.fcurves.clear()
        arm.animation_data.action = None
        key_bones = [pb.name for pb in arm.pose.bones if pb.name not in helpers]
        max_f = f_range_end if f_range_end is not None else frame_end
        frame_nums = list(range(1, max_f + 1))
        nf = len(frame_nums)
        rot_buf = {bn: np.empty((nf, 4), dtype=np.float32) for bn in key_bones}
        loc_buf = {"Hips": np.empty((nf, 3), dtype=np.float32)}

        for fi, f in enumerate(frame_nums):
            t_s = (f - 1) / FPS
            reset_to_idle()
            if frame_start <= f <= frame_end:
                eval_fn(t_s)
            zmin, _ = eval_min_z()
            if zmin < -0.005 * H_b:
                pb_hips = arm.pose.bones["Hips"]
                m_cur = arm.matrix_world @ pb_hips.matrix
                m_cur.translation.z += (-zmin - 0.001 * H_b)
                pb_hips.matrix = arm.matrix_world.inverted() @ m_cur
                dg.update()
            for bn in key_bones:
                pb = arm.pose.bones[bn]
                q = pb.rotation_quaternion
                rot_buf[bn][fi] = (q.w, q.x, q.y, q.z)
                if bn == "Hips":
                    loc = pb.location
                    loc_buf["Hips"][fi] = (loc.x, loc.y, loc.z)
            if check_frame == f:
                if check_tool:
                    tp = blender_to_m(measure_actual_tip(check_tool))
                    hp = blender_to_m(pb_world_pos("Right_Hand"))
                    print(f"CHECK {action_name[:12]} f={f}: tip={tuple(round(x,3) for x in tp)}m, hand={tuple(round(x,3) for x in hp)}m", flush=True)
                else:
                    mp = blender_to_m(pb_world_pos("Right_MiddleProximal"))
                    hp = blender_to_m(pb_world_pos("Right_Hand"))
                    print(f"CHECK {action_name[:12]} f={f}: mid={tuple(round(x,3) for x in mp)}m, hand={tuple(round(x,3) for x in hp)}m", flush=True)
        write_bone_curves(act, frame_nums, rot_buf, loc_buf)
        print(f"BAKED_IK {action_name}: frames 1..{max_f} (active {frame_start}..{frame_end})", flush=True)

    def eval_axe_chop(t):
        blend = sstep((t - 0.12) / 0.23) if t < 0.35 else (1.0 - sstep((t - 1.92) / 0.18) if t > 1.92 else 1.0)
        step_f = interp_keyframes(t, [(0.12, 0.0), (0.50, 0.10), (1.05, 0.12), (1.45, 0.18), (1.70, 0.14), (2.10, 0.0)])
        l_foot = LF0 + Vector((0.04 * M2B, -step_f * M2B, 0.0))
        r_foot = RF0 + Vector((-0.05 * M2B, 0.04 * M2B * blend, 0.0))
        hips_fwd = interp_keyframes(t, [(0.12, 0.0), (0.50, 0.02), (1.05, 0.0), (1.45, 0.18), (1.68, 0.12), (2.10, 0.0)],
                                    ease=["smooth", "smooth", "fast_in", "out", "smooth"])
        hips_right = interp_keyframes(t, [(0.12, 0.0), (1.05, 0.05), (1.45, -0.02), (1.68, 0.0), (2.10, 0.0)])
        hips_down = interp_keyframes(t, [(0.12, 0.0), (0.50, 0.04), (1.05, 0.05), (1.45, 0.09), (1.68, 0.07), (2.10, 0.0)])
        yaw = interp_keyframes(t, [(0.12, 0.0), (0.50, -0.35), (1.05, -0.85), (1.45, 0.42), (1.68, 0.20), (2.10, 0.0)],
                               ease=["smooth", "smooth", "fast_in", "out", "smooth"])
        pitch = interp_keyframes(t, [(0.12, 0.0), (0.50, 0.10), (1.05, 0.15), (1.45, 0.36), (1.68, 0.22), (2.10, 0.0)])
        roll = interp_keyframes(t, [(0.12, 0.0), (1.05, 0.12), (1.45, -0.10), (2.10, 0.0)])
        place_feet(Vector((-hips_right * M2B, -hips_fwd * M2B, -hips_down * M2B)), l_foot, r_foot,
                   l_yaw=0.18 * blend, r_yaw=-0.25 * blend, hips_yaw=yaw * 0.35, hips_pitch=pitch * 0.25)
        set_torso(pitch_fwd=pitch * 0.75, roll_right=roll, yaw_left=yaw * 0.65, head_pitch=-pitch * 0.55 + 0.05 * blend, head_yaw=-yaw * 0.85)
        tip_fwd = interp_keyframes(t, [(0.12, 0.28), (0.55, 0.05), (1.05, -0.15), (1.28, 0.40), (1.45, 0.90), (1.66, 0.70), (2.10, 0.28)],
                                   ease=["smooth", "smooth", "in", "fast_in", "out", "smooth"])
        tip_right = interp_keyframes(t, [(0.12, 0.24), (0.55, 0.42), (1.05, 0.48), (1.28, 0.46), (1.45, 0.04), (1.66, 0.26), (2.10, 0.24)],
                                     ease=["smooth", "smooth", "in", "fast_in", "out", "smooth"])
        tip_h = interp_keyframes(t, [(0.12, 0.50), (0.55, 0.72), (1.05, 0.86), (1.28, 0.68), (1.45, 0.61), (1.66, 0.64), (2.10, 0.50)],
                                 ease=["smooth", "smooth", "smooth", "smooth", "out", "smooth"])
        sw_ang = interp_keyframes(t, [(0.12, 0.2), (0.55, -1.2), (1.05, -2.1), (1.28, -0.8), (1.45, 0.08), (1.66, -0.40), (2.10, 0.2)],
                                  ease=["smooth", "smooth", "in", "fast_in", "out", "smooth"])
        el_ang = interp_keyframes(t, [(0.12, -0.2), (0.55, 0.3), (1.05, 0.55), (1.28, 0.15), (1.45, 0.0), (1.66, 0.08), (2.10, -0.2)])
        hand_across = (Quaternion(U_AX, sw_ang) @ (F_AX * math.cos(el_ang) + U_AX * math.sin(el_ang))).normalized()
        hand_f = (Quaternion(U_AX, sw_ang + 1.35) @ F_AX).normalized()
        hand_f = (hand_f - hand_across * hand_f.dot(hand_across)).normalized()
        tip_b = pt_to_blender(tip_fwd, tip_right, tip_h)
        hand_target = solve_hand_for_tool_tip("tool_axe", tip_b, hand_f, hand_across)
        sh_raise = interp_keyframes(t, [(0.12, 0.0), (1.05, 0.28), (1.45, 0.15), (2.10, 0.0)])
        rotate_bone_world_delta("Right_Shoulder", Quaternion(F_AX, -sh_raise))
        solve_two_bone_ik("Right_UpperArm", "Right_LowerArm", "Right_Hand", hand_target,
                          (R_AX * 0.75 + B_AX * 0.55 - U_AX * 0.25).normalized(), min_bend=0.08)
        orient_right_hand_world(hand_f, hand_across)
        make_right_fist(0.95)
        l_tgt = lerp(IDLE_WORLD_POS["Left_Hand"],
                     hand_target - hand_across * (0.015 * M2B) + Vector((0.02 * M2B, -0.01 * M2B, -0.01 * M2B)),
                     0.90 * blend)
        solve_two_bone_ik("Left_UpperArm", "Left_LowerArm", "Left_Hand", l_tgt,
                          (L_AX * 0.6 + B_AX * 0.4 - U_AX * 0.4).normalized(), min_bend=0.12)

    def eval_hoe_dig(t):
        blend = sstep((t - 1.05) / 0.30) if t < 1.35 else (1.0 - sstep((t - 2.82) / 0.14) if t > 2.82 else 1.0)
        step_f = interp_keyframes(t, [(1.05, 0.0), (1.60, 0.08), (2.05, 0.06), (2.55, 0.16), (2.75, 0.10), (2.96, 0.0)])
        l_foot = LF0 + Vector((0.03 * M2B, -step_f * M2B, 0.0))
        r_foot = RF0 + Vector((-0.04 * M2B, 0.04 * M2B * blend, 0.0))
        hips_fwd = interp_keyframes(t, [(1.05, 0.0), (1.55, 0.02), (2.05, -0.02), (2.55, 0.20), (2.74, 0.08), (2.96, 0.0)],
                                    ease=["smooth", "smooth", "fast_in", "out", "smooth"])
        hips_down = interp_keyframes(t, [(1.05, 0.0), (1.55, 0.03), (2.05, 0.02), (2.55, 0.15), (2.74, 0.10), (2.96, 0.0)])
        pitch = interp_keyframes(t, [(1.05, 0.0), (1.55, 0.06), (2.05, -0.08), (2.55, 0.68), (2.74, 0.40), (2.96, 0.0)],
                                 ease=["smooth", "smooth", "fast_in", "out", "smooth"])
        yaw = interp_keyframes(t, [(1.05, 0.0), (2.05, -0.32), (2.55, 0.12), (2.74, 0.06), (2.96, 0.0)])
        head_pitch = interp_keyframes(t, [(1.05, 0.0), (2.05, 0.25), (2.55, -0.10), (2.96, 0.0)])
        place_feet(Vector((0.0, -hips_fwd * M2B, -hips_down * M2B)), l_foot, r_foot,
                   l_yaw=0.12 * blend, r_yaw=-0.18 * blend, hips_yaw=yaw * 0.30, hips_pitch=pitch * 0.30)
        set_torso(pitch_fwd=pitch * 0.70, yaw_left=yaw * 0.70, head_pitch=head_pitch, head_yaw=-yaw * 0.6)
        tip_fwd = interp_keyframes(t, [(1.05, 0.25), (1.60, 0.10), (2.05, -0.08), (2.32, 0.55), (2.55, 0.90), (2.74, 0.56), (2.96, 0.25)],
                                   ease=["smooth", "smooth", "in", "fast_in", "out", "smooth"])
        tip_right = interp_keyframes(t, [(1.05, 0.20), (1.60, 0.25), (2.05, 0.22), (2.55, 0.02), (2.74, 0.05), (2.96, 0.20)])
        tip_h = interp_keyframes(t, [(1.05, 0.45), (1.60, 0.98), (2.05, 1.32), (2.32, 0.78), (2.55, -0.03), (2.74, 0.02), (2.96, 0.45)],
                                 ease=["smooth", "smooth", "in", "fast_in", "smooth", "smooth"])
        ang = interp_keyframes(t, [(1.05, 0.4), (1.60, 1.8), (2.05, 2.35), (2.32, 0.8), (2.55, -0.58), (2.74, -0.92), (2.96, 0.4)],
                               ease=["smooth", "smooth", "in", "fast_in", "out", "smooth"])
        hand_across = (F_AX * math.cos(ang) + U_AX * math.sin(ang) + R_AX * (0.10 * math.sin(ang))).normalized()
        hand_f = (F_AX * math.sin(ang) - U_AX * math.cos(ang)).normalized()
        tip_b = pt_to_blender(tip_fwd, tip_right, tip_h)
        hand_target = solve_hand_for_tool_tip("tool_hoe", tip_b, hand_f, hand_across)
        sh_raise = interp_keyframes(t, [(1.05, 0.0), (2.05, 0.42), (2.55, 0.18), (2.96, 0.0)])
        rotate_bone_world_delta("Right_Shoulder", Quaternion(F_AX, -sh_raise))
        solve_two_bone_ik("Right_UpperArm", "Right_LowerArm", "Right_Hand", hand_target,
                          (R_AX * 0.55 + B_AX * 0.75 + U_AX * 0.2).normalized(), min_bend=0.08)
        orient_right_hand_world(hand_f, hand_across)
        make_right_fist(0.95)
        l_tgt = lerp(IDLE_WORLD_POS["Left_Hand"],
                     hand_target + hand_across * (0.14 * M2B) + Vector((0.03 * M2B, 0.0, -0.02 * M2B)),
                     0.85 * blend)
        solve_two_bone_ik("Left_UpperArm", "Left_LowerArm", "Left_Hand", l_tgt,
                          (L_AX * 0.6 + B_AX * 0.4 - U_AX * 0.3).normalized(), min_bend=0.12)

    def eval_pick_strike(t):
        blend = sstep((t - 0.15) / 0.25) if t < 0.40 else (1.0 - sstep((t - 2.30) / 0.20) if t > 2.30 else 1.0)
        step_f = interp_keyframes(t, [(0.15, 0.0), (0.65, 0.08), (1.15, 0.06), (1.60, 0.18), (1.85, 0.13), (2.50, 0.0)])
        l_foot = LF0 + Vector((0.03 * M2B, -step_f * M2B, 0.0))
        r_foot = RF0 + Vector((-0.04 * M2B, 0.03 * M2B * blend, 0.0))
        hips_fwd = interp_keyframes(t, [(0.15, 0.0), (0.65, 0.02), (1.15, -0.02), (1.60, 0.19), (1.85, 0.12), (2.50, 0.0)],
                                    ease=["smooth", "smooth", "fast_in", "out", "smooth"])
        hips_down = interp_keyframes(t, [(0.15, 0.0), (0.65, 0.02), (1.15, 0.01), (1.60, 0.18), (1.85, 0.12), (2.50, 0.0)])
        pitch = interp_keyframes(t, [(0.15, 0.0), (0.65, 0.05), (1.15, -0.12), (1.60, 0.72), (1.85, 0.42), (2.50, 0.0)],
                                 ease=["smooth", "smooth", "fast_in", "out", "smooth"])
        yaw = interp_keyframes(t, [(0.15, 0.0), (1.15, -0.30), (1.60, 0.14), (1.85, 0.06), (2.50, 0.0)])
        head_pitch = interp_keyframes(t, [(0.15, 0.0), (1.15, 0.20), (1.60, -0.15), (2.50, 0.0)])
        place_feet(Vector((0.0, -hips_fwd * M2B, -hips_down * M2B)), l_foot, r_foot,
                   l_yaw=0.12 * blend, r_yaw=-0.18 * blend, hips_yaw=yaw * 0.30, hips_pitch=pitch * 0.28)
        set_torso(pitch_fwd=pitch * 0.72, yaw_left=yaw * 0.70, head_pitch=head_pitch, head_yaw=-yaw * 0.6)
        tip_fwd = interp_keyframes(t, [(0.15, 0.24), (0.65, 0.05), (1.15, -0.14), (1.40, 0.45), (1.60, 0.78), (1.82, 0.62), (2.50, 0.24)],
                                   ease=["smooth", "smooth", "in", "fast_in", "out", "smooth"])
        tip_right = interp_keyframes(t, [(0.15, 0.20), (0.65, 0.24), (1.15, 0.20), (1.60, 0.02), (1.82, 0.08), (2.50, 0.20)])
        tip_h = interp_keyframes(t, [(0.15, 0.45), (0.65, 0.98), (1.15, 1.28), (1.40, 0.85), (1.60, 0.28), (1.82, 0.50), (2.50, 0.45)],
                                 ease=["smooth", "smooth", "in", "fast_in", "out", "smooth"])
        ang = interp_keyframes(t, [(0.15, 0.2), (0.65, 1.85), (1.15, 2.45), (1.40, 0.85), (1.60, -0.35), (1.82, 0.15), (2.50, 0.2)],
                               ease=["smooth", "smooth", "in", "fast_in", "out", "smooth"])
        hand_across = (F_AX * math.cos(ang) + U_AX * math.sin(ang) + R_AX * (0.08 * math.sin(ang))).normalized()
        hand_f = (F_AX * math.sin(ang) - U_AX * math.cos(ang)).normalized()
        tip_b = pt_to_blender(tip_fwd, tip_right, tip_h)
        hand_target = solve_hand_for_tool_tip("tool_pickaxe", tip_b, hand_f, hand_across)
        sh_raise = interp_keyframes(t, [(0.15, 0.0), (1.15, 0.45), (1.60, 0.16), (2.50, 0.0)])
        rotate_bone_world_delta("Right_Shoulder", Quaternion(F_AX, -sh_raise))
        solve_two_bone_ik("Right_UpperArm", "Right_LowerArm", "Right_Hand", hand_target,
                          (R_AX * 0.55 + B_AX * 0.75 + U_AX * 0.2).normalized(), min_bend=0.08)
        orient_right_hand_world(hand_f, hand_across)
        make_right_fist(0.95)
        l_tgt = lerp(IDLE_WORLD_POS["Left_Hand"],
                     hand_target + hand_across * (0.09 * M2B) + Vector((0.03 * M2B, 0.0, -0.02 * M2B)),
                     0.85 * blend)
        solve_two_bone_ik("Left_UpperArm", "Left_LowerArm", "Left_Hand", l_tgt,
                          (L_AX * 0.6 + B_AX * 0.4 - U_AX * 0.3).normalized(), min_bend=0.12)

    def eval_pick_up(t):
        blend = sstep((t - 0.05) / 0.20) if t < 0.25 else (1.0 - sstep((t - 1.80) / 0.20) if t > 1.80 else 1.0)
        step_f = interp_keyframes(t, [(0.05, 0.0), (0.40, 0.04), (1.00, 0.07), (1.40, 0.05), (2.00, 0.0)])
        l_foot = LF0 + Vector((0.03 * M2B, -step_f * M2B, 0.0))
        r_foot = RF0 + Vector((-0.03 * M2B, -0.02 * M2B * blend, 0.0))
        hips_fwd = interp_keyframes(t, [(0.05, 0.0), (0.35, 0.02), (1.00, 0.14), (1.40, 0.07), (2.00, 0.0)])
        hips_down = interp_keyframes(t, [(0.05, 0.0), (0.35, 0.03), (1.00, 0.30), (1.40, 0.14), (2.00, 0.0)])
        pitch = interp_keyframes(t, [(0.05, 0.0), (0.35, 0.10), (1.00, 1.48), (1.40, 0.55), (2.00, 0.0)])
        yaw = interp_keyframes(t, [(0.05, 0.0), (1.00, 0.22), (2.00, 0.0)])
        place_feet(Vector((0.0, -hips_fwd * M2B, -hips_down * M2B)), l_foot, r_foot,
                   l_yaw=0.10 * blend, r_yaw=-0.12 * blend, hips_yaw=yaw * 0.20, hips_pitch=pitch * 0.38)
        set_torso(pitch_fwd=pitch * 0.62, yaw_left=yaw * 0.80, head_pitch=-0.52 * blend, head_yaw=-yaw * 0.6)
        h_fwd = interp_keyframes(t, [(0.05, 0.15), (0.35, 0.18), (1.00, 0.46), (1.40, 0.30), (2.00, 0.15)])
        h_right = interp_keyframes(t, [(0.05, 0.16), (0.35, 0.18), (1.00, 0.02), (1.40, 0.08), (2.00, 0.16)])
        h_z = interp_keyframes(t, [(0.05, 0.45), (0.35, 0.44), (1.00, 0.05), (1.40, 0.36), (2.00, 0.45)])
        hand_target = pt_to_blender(h_fwd, h_right, h_z)
        solve_two_bone_ik("Right_UpperArm", "Right_LowerArm", "Right_Hand", hand_target,
                          (R_AX * 0.4 + B_AX * 0.8 + U_AX * 0.2).normalized(), min_bend=0.05)
        hand_f = (F_AX * 0.55 - U_AX * 0.82).normalized()
        hand_ac = (R_AX * 0.85 + B_AX * 0.4).normalized()
        orient_right_hand_world(hand_f, hand_ac)
        curl = interp_keyframes(t, [(0.05, 0.2), (0.85, 0.15), (1.05, 0.85), (1.55, 0.75), (2.00, 0.2)])
        make_right_fist(curl)
        l_tgt = lerp(IDLE_WORLD_POS["Left_Hand"], pt_to_blender(0.24, -0.18, 0.26),
                     math.sin(math.pi * max(0.0, min(1.0, (t - 0.15) / 1.75))))
        solve_two_bone_ik("Left_UpperArm", "Left_LowerArm", "Left_Hand", l_tgt,
                          (L_AX * 0.6 + B_AX * 0.7).normalized(), min_bend=0.10)

    def eval_dig(t):
        blend = sstep((t - 1.15) / 0.25) if t < 1.40 else (1.0 - sstep((t - 2.82) / 0.18) if t > 2.82 else 1.0)
        step_f = interp_keyframes(t, [(1.15, 0.0), (1.55, 0.04), (1.90, 0.06), (2.40, 0.06), (3.00, 0.0)])
        l_foot = LF0 + Vector((0.03 * M2B, -step_f * M2B, 0.0))
        r_foot = RF0 + Vector((-0.03 * M2B, -0.02 * M2B * blend, 0.0))
        hips_fwd = interp_keyframes(t, [(1.15, 0.0), (1.55, 0.04), (1.90, 0.14), (2.40, 0.13), (3.00, 0.0)])
        hips_down = interp_keyframes(t, [(1.15, 0.0), (1.55, 0.06), (1.90, 0.30), (2.40, 0.28), (3.00, 0.0)])
        pitch = interp_keyframes(t, [(1.15, 0.0), (1.55, 0.20), (1.90, 1.45), (2.40, 1.38), (3.00, 0.0)])
        yaw = interp_keyframes(t, [(1.15, 0.0), (1.90, 0.20), (2.18, -0.05), (2.42, 0.12), (3.00, 0.0)])
        place_feet(Vector((0.0, -hips_fwd * M2B, -hips_down * M2B)), l_foot, r_foot,
                   l_yaw=0.10 * blend, r_yaw=-0.12 * blend, hips_yaw=yaw * 0.20, hips_pitch=pitch * 0.38)
        set_torso(pitch_fwd=pitch * 0.62, yaw_left=yaw * 0.80, head_pitch=-0.50 * blend, head_yaw=-yaw * 0.6)
        h_fwd = interp_keyframes(t, [(1.15, 0.15), (1.55, 0.24), (1.90, 0.44), (2.15, 0.40), (2.40, 0.44), (3.00, 0.15)])
        h_right = interp_keyframes(t, [(1.15, 0.16), (1.55, 0.10), (1.90, 0.02), (2.15, -0.07), (2.40, 0.06), (3.00, 0.16)])
        h_z = interp_keyframes(t, [(1.15, 0.45), (1.55, 0.36), (1.90, 0.05), (2.15, 0.10), (2.40, 0.06), (3.00, 0.45)])
        hand_target = pt_to_blender(h_fwd, h_right, h_z)
        solve_two_bone_ik("Right_UpperArm", "Right_LowerArm", "Right_Hand", hand_target,
                          (R_AX * 0.45 + B_AX * 0.8 + U_AX * 0.2).normalized(), min_bend=0.06)
        hand_f = (F_AX * 0.65 - U_AX * 0.75).normalized()
        hand_ac = (R_AX * 0.8 + B_AX * 0.5).normalized()
        orient_right_hand_world(hand_f, hand_ac)
        curl = interp_keyframes(t, [(1.15, 0.2), (1.55, 0.8), (1.90, 0.35), (2.40, 0.25), (3.00, 0.2)])
        make_right_fist(curl)
        l_tgt = lerp(IDLE_WORLD_POS["Left_Hand"], pt_to_blender(0.24, -0.18, 0.24),
                     math.sin(math.pi * max(0.0, min(1.0, (t - 1.25) / 1.65))))
        solve_two_bone_ik("Left_UpperArm", "Left_LowerArm", "Left_Hand", l_tgt,
                          (L_AX * 0.6 + B_AX * 0.7).normalized(), min_bend=0.10)

    def eval_water(t):
        blend = sstep(t / 0.20) if t < 0.20 else (1.0 - sstep((t - 1.38) / 0.22) if t > 1.38 else 1.0)
        step_f = interp_keyframes(t, [(0.0, 0.0), (0.28, 0.04), (0.60, 0.10), (1.15, 0.09), (1.60, 0.0)])
        l_foot = LF0 + Vector((0.02 * M2B, -step_f * M2B, 0.0))
        r_foot = RF0 + Vector((-0.03 * M2B, 0.03 * M2B * blend, 0.0))
        hips_fwd = interp_keyframes(t, [(0.0, 0.0), (0.28, 0.0), (0.60, 0.15), (1.15, 0.13), (1.60, 0.0)])
        hips_down = interp_keyframes(t, [(0.0, 0.0), (0.28, 0.03), (0.60, 0.09), (1.15, 0.08), (1.60, 0.0)])
        pitch = interp_keyframes(t, [(0.0, 0.0), (0.28, -0.02), (0.60, 0.40), (1.15, 0.35), (1.60, 0.0)])
        yaw = interp_keyframes(t, [(0.0, 0.0), (0.28, -0.10), (0.60, 0.10), (0.88, -0.08), (1.15, 0.08), (1.60, 0.0)])
        place_feet(Vector((0.0, -hips_fwd * M2B, -hips_down * M2B)), l_foot, r_foot,
                   l_yaw=0.08 * blend, r_yaw=-0.12 * blend, hips_yaw=yaw * 0.25, hips_pitch=pitch * 0.25)
        set_torso(pitch_fwd=pitch * 0.75, yaw_left=yaw * 0.75, head_pitch=0.08 * blend, head_yaw=-yaw * 0.6)
        tip_fwd = interp_keyframes(t, [(0.0, 0.26), (0.28, 0.28), (0.60, 0.64), (0.88, 0.62), (1.15, 0.63), (1.60, 0.26)])
        tip_right = interp_keyframes(t, [(0.0, 0.18), (0.28, 0.20), (0.60, 0.02), (0.88, -0.10), (1.15, 0.08), (1.60, 0.18)])
        tip_h = interp_keyframes(t, [(0.0, 0.56), (0.28, 0.64), (0.60, 0.30), (0.88, 0.28), (1.15, 0.31), (1.60, 0.56)])
        tilt_down = interp_keyframes(t, [(0.0, 0.05), (0.28, -0.12), (0.60, 0.78), (0.88, 0.80), (1.15, 0.74), (1.60, 0.05)])
        sweep_yaw = interp_keyframes(t, [(0.0, 0.0), (0.28, -0.15), (0.60, 0.05), (0.88, 0.22), (1.15, -0.12), (1.60, 0.0)])
        hand_across = (Quaternion(U_AX, sweep_yaw) @ (F_AX * math.cos(tilt_down) - U_AX * math.sin(tilt_down))).normalized()
        hand_f = (Quaternion(U_AX, sweep_yaw) @ (-U_AX * math.cos(tilt_down) - F_AX * math.sin(tilt_down))).normalized()
        tip_b = pt_to_blender(tip_fwd, tip_right, tip_h)
        hand_target = solve_hand_for_tool_tip("tool_can", tip_b, hand_f, hand_across)
        solve_two_bone_ik("Right_UpperArm", "Right_LowerArm", "Right_Hand", hand_target,
                          (R_AX * 0.70 + B_AX * 0.60 - U_AX * 0.20).normalized(), min_bend=0.08)
        orient_right_hand_world(hand_f, hand_across)
        make_right_fist(0.92)
        l_tgt = lerp(IDLE_WORLD_POS["Left_Hand"], pt_to_blender(-0.04, -0.22, 0.42), blend)
        solve_two_bone_ik("Left_UpperArm", "Left_LowerArm", "Left_Hand", l_tgt,
                          (L_AX * 0.6 + B_AX * 0.6 - U_AX * 0.2).normalized(), min_bend=0.12)

    write_clip("站在原地，双手握住斧头的手柄放在右肩后面，", 1, 56, eval_axe_chop, f_range_end=72, check_frame=36, check_tool="tool_axe")
    write_clip("站在原地，双手一前一后握住长柄锄头，把锄头", 25, 72, eval_hoe_dig, f_range_end=72, check_frame=62, check_tool="tool_hoe")
    write_clip("站在原地，双手握住镐子的手柄，把镐子高高举", 1, 64, eval_pick_strike, f_range_end=72, check_frame=39, check_tool="tool_pickaxe")
    write_clip("弯腰蹲下，用右手从地上捡起一个小东西，站起", 1, 54, eval_pick_up, f_range_end=72, check_frame=25, check_tool=None)
    write_clip("dig.001", 27, 75, eval_dig, f_range_end=394, check_frame=47, check_tool=None)
    write_clip("右手提着一个浇水壶，向前下方倾斜壶嘴浇水，", 1, 42, eval_water, f_range_end=72, check_frame=15, check_tool="tool_can")

    # 3) Bake all 8 volume helper bones into every single frame of all 21 actions!
    rest_rel = {
        h: (arm.data.bones[h].parent.matrix_local.inverted() @ arm.data.bones[h].matrix_local)
        for h in helpers
    }
    for act in sorted(bpy.data.actions, key=lambda a: a.name):
        arm.animation_data.action = act
        f0, f1 = int(round(act.frame_range[0])), int(round(act.frame_range[1]))
        frame_nums = list(range(f0, f1 + 1))
        nf = len(frame_nums)
        h_rot = {h: np.empty((nf, 4), dtype=np.float32) for h in helpers}
        h_loc = {h: np.empty((nf, 3), dtype=np.float32) for h in helpers}
        h_sca = {h: np.empty((nf, 3), dtype=np.float32) for h in helpers}
        for fi, f in enumerate(frame_nums):
            sc.frame_set(f)
            dg.update()
            for h in helpers:
                pb = arm.pose.bones[h]
                m_basis = rest_rel[h].inverted() @ (pb.parent.matrix.inverted() @ pb.matrix)
                loc, rot, sca = m_basis.decompose()
                h_loc[h][fi] = (loc.x, loc.y, loc.z)
                h_rot[h][fi] = (rot.w, rot.x, rot.y, rot.z)
                h_sca[h][fi] = (sca.x, sca.y, sca.z)
        write_bone_curves(act, frame_nums, h_rot, h_loc, h_sca)
    print(f"BAKED_HELPERS into {len(bpy.data.actions)} actions.", flush=True)

    # 4) Remove all constraints and drivers so exported FBX has ONLY keyframes (zero runtime constraints)
    for h in helpers:
        pb = arm.pose.bones[h]
        for c in list(pb.constraints):
            pb.constraints.remove(c)
        for prop in ("location", "rotation_quaternion", "scale"):
            for idx in range(3 if prop != "rotation_quaternion" else 4):
                try:
                    pb.driver_remove(prop, idx)
                except TypeError:
                    pass
    if arm.animation_data and arm.animation_data.drivers:
        for d in list(arm.animation_data.drivers):
            arm.animation_data.drivers.remove(d)
    print("REMOVED all constraints & drivers.")


def export_hero_fbx(arm, hero):
    os.makedirs(OUT_TEX_DIR, exist_ok=True)
    tex_dest = os.path.join(OUT_TEX_DIR, os.path.basename(NEW_TEX))
    shutil.copyfile(NEW_TEX, tex_dest)
    for img in bpy.data.images:
        if img.source == "FILE":
            img.filepath = tex_dest
            img.reload()

    from io_scene_fbx import fbx_utils, export_fbx_bin
    _orig_get_id_name = fbx_utils.get_blenderID_name

    def _clean_action_take_name(bid):
        if isinstance(bid, tuple) and len(bid) == 2 and isinstance(bid[1], bpy.types.Action):
            return bid[1].name
        return _orig_get_id_name(bid)

    fbx_utils.get_blenderID_name = _clean_action_take_name
    export_fbx_bin.get_blenderID_name = _clean_action_take_name

    arm.animation_data.action = bpy.data.actions["idle.001"]
    bpy.context.scene.frame_set(1)
    for o in bpy.data.objects:
        o.select_set(o in (arm, hero))
    bpy.context.view_layer.objects.active = arm

    bpy.ops.export_scene.fbx(
        filepath=OUT_FBX,
        use_selection=True,
        path_mode="RELATIVE",
        embed_textures=False,
        add_leaf_bones=False,
        bake_anim=True,
        bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True,
        bake_anim_force_startend_keying=True,
        apply_scale_options="FBX_SCALE_ALL",
        object_types={"ARMATURE", "MESH"},
    )
    print("EXPORTED_HERO:", OUT_FBX)


if TEST_ONLY:
    arm, hero, helpers = build_new_rig()
    dump_test_npz(arm, hero)
else:
    old_rest_q, old_leg_len, clips = extract_old_clips()
    arm, hero, helpers = build_new_rig()
    # Dump test npz with constraints active (for bend evaluation)
    dump_test_npz(arm, hero)
    transfer_and_adapt_clips(arm, hero, helpers, old_rest_q, old_leg_len, clips)
    export_hero_fbx(arm, hero)
