"""Resident v3 rebuild: parameterized reskinning, volume helper bones, animation transfer, and FBX export.

Supports town NPCs with the 67-bone Tripo Humanoid skeleton (e.g. B01_npc_granny,
B02_npc_ali, B03_npc_lumi, B11_npc_innkeeper).

Usage:
  blender -b --factory-startup -P tools/blender/resident_v3_rig.py -- <input_fbx> <output_fbx> <name>
"""
import glob
import filecmp
import json
import math
import os
import shutil
import sys
from pathlib import Path
import numpy as np
import bpy
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
FPS = 24.0
HERO_FBX = r"C:/Users/1/Desktop/lingmu-survival/unity/Assets/Art/Characters/H01_hero/H01_hero.fbx"

# Skirt / cape topology flags; all joint heights/widths are read dynamically from the skeleton.
RESIDENT_CFG = {
    "B01_npc_granny": {"has_skirt": True, "has_cape": False, "gentle_happy": True, "game_height": 1.30},
    "B02_npc_ali": {"has_skirt": False, "has_cape": False, "gentle_happy": False, "game_height": 1.30},
    "B03_npc_lumi": {"has_skirt": True, "has_cape": True, "gentle_happy": False, "game_height": 1.30},
    "B11_npc_innkeeper": {"has_skirt": True, "has_cape": False, "gentle_happy": False, "game_height": 1.30},
}


def smoothstep(edge0, edge1, x):
    if np.ndim(edge0) == 0 and np.ndim(edge1) == 0 and edge1 < edge0:
        t = np.clip((edge0 - x) / max(edge0 - edge1, 1e-8), 0.0, 1.0)
    else:
        t = np.clip((x - edge0) / np.maximum(edge1 - edge0, 1e-8), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def soft_ramp(edge0, edge1, x):
    lin = np.clip((x - edge0) / np.maximum(edge1 - edge0, 1e-8), 0.0, 1.0)
    return 0.55 * lin + 0.45 * (lin * lin * (3.0 - 2.0 * lin))


def find_input_texture(input_fbx):
    """Locate the base RGB texture next to input_fbx or inside its .fbm folder."""
    base_dir = os.path.dirname(input_fbx)
    stem = os.path.splitext(os.path.basename(input_fbx))[0]
    fbm_dir = os.path.join(base_dir, stem + ".fbm")
    candidates = []
    for d in (fbm_dir, base_dir):
        if os.path.isdir(d):
            for pat in ("*rgb*.png", "*rgb*.jpg", "*.png", "*.jpg", "*.jpeg"):
                candidates.extend(sorted(glob.glob(os.path.join(d, pat))))
    for c in candidates:
        low = os.path.basename(c).lower()
        if "normal" not in low and "rough" not in low and "metal" not in low:
            return c
    return candidates[0] if candidates else None


def measure_skeleton_and_body(arm, m_obj):
    """Measure joint coordinates, ribcage width, and connected components dynamically."""
    me = m_obj.data
    mw = np.array(m_obj.matrix_world, dtype=np.float64)
    n_verts = len(me.vertices)
    co = np.empty(n_verts * 3, dtype=np.float64)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3) @ mw[:3, :3].T + mw[:3, 3]

    zmin = float(co[:, 2].min())
    zmax = float(co[:, 2].max())
    H = max(zmax - zmin, 1e-5)

    def bhead(name):
        return arm.matrix_world @ arm.data.bones[name].head_local

    def btail(name):
        return arm.matrix_world @ arm.data.bones[name].tail_local

    hips_z = float(bhead("Hips").z)
    spine_z = float(bhead("Spine").z)
    chest_z = float(bhead("Chest").z)
    uc_z = float(bhead("UpperChest").z)
    neck_z = float(bhead("Neck").z)
    head_z = float(bhead("Head").z)

    l_ua = bhead("Left_UpperArm")
    r_ua = bhead("Right_UpperArm")
    l_la = bhead("Left_LowerArm")
    r_la = bhead("Right_LowerArm")
    l_ha = bhead("Left_Hand")
    r_ha = bhead("Right_Hand")

    l_ul = bhead("Left_UpperLeg")
    r_ul = bhead("Right_UpperLeg")
    l_ll = bhead("Left_LowerLeg")
    r_ll = bhead("Right_LowerLeg")
    l_ft = bhead("Left_Foot")
    r_ft = bhead("Right_Foot")
    l_to = bhead("Left_Toes")
    r_to = bhead("Right_Toes")

    ua_x = 0.5 * (abs(float(l_ua.x)) + abs(float(r_ua.x)))
    ua_z = 0.5 * (float(l_ua.z) + float(r_ua.z))
    la_x = 0.5 * (abs(float(l_la.x)) + abs(float(r_la.x)))
    ul_z = 0.5 * (float(l_ul.z) + float(r_ul.z))
    ul_x = 0.5 * (abs(float(l_ul.x)) + abs(float(r_ul.x)))
    ul_y = 0.5 * (float(l_ul.y) + float(r_ul.y))
    knee_z = 0.5 * (float(l_ll.z) + float(r_ll.z))
    ankle_z = 0.5 * (float(l_ft.z) + float(r_ft.z))
    toe_y = 0.5 * (float(l_to.y) + float(r_to.y))

    # Measure true torso/ribcage lateral radius in chest-to-underarm band cleanly inside elbow X
    arm_band_z0 = max(chest_z, ua_z - 0.055 * H)
    arm_band_z1 = max(arm_band_z0 + 0.015 * H, ua_z - 0.022 * H)
    rib_pts = co[(co[:, 2] >= arm_band_z0) & (co[:, 2] <= arm_band_z1) & (np.abs(co[:, 0]) < la_x * 0.72)]
    rib_x = float(np.percentile(np.abs(rib_pts[:, 0]), 98)) if len(rib_pts) >= 12 else float(ua_x + 0.015 * H)
    rib_x = min(max(rib_x, ua_x + 0.005 * H), la_x * 0.72)

    # Capture Tripo's original Head+Neck weights before reskinning overwrites vertex groups
    orig_head_w = np.zeros(n_verts, dtype=np.float64)
    head_gids = {g.index for g in m_obj.vertex_groups if g.name in ("Head", "Neck")}
    if head_gids:
        for v in me.vertices:
            hw = sum(g.weight for g in v.groups if g.group in head_gids)
            if hw > 0.0:
                orig_head_w[v.index] = hw

    # Measure outer arm/sleeve bottom Z cleanly outside ribcage/skirt (only past 90% elbow X above spine+0.015H)
    sl_pts = co[(np.abs(co[:, 0]) > max(rib_x + 0.025 * H, la_x * 0.90)) & (co[:, 2] > spine_z + 0.015 * H) & (co[:, 2] < head_z)]
    sleeve_bot_z = float(sl_pts[:, 2].min()) if len(sl_pts) >= 8 else (ua_z - 0.065 * H)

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

    return {
        "co": co,
        "zmin": zmin,
        "zmax": zmax,
        "H": H,
        "hips_z": hips_z,
        "spine_z": spine_z,
        "chest_z": chest_z,
        "uc_z": uc_z,
        "neck_z": neck_z,
        "head_z": head_z,
        "ua_x": ua_x,
        "ua_z": ua_z,
        "la_x": la_x,
        "rib_x": rib_x,
        "sleeve_bot_z": sleeve_bot_z,
        "ul_z": ul_z,
        "ul_x": ul_x,
        "ul_y": ul_y,
        "knee_z": knee_z,
        "ankle_z": ankle_z,
        "toe_y": toe_y,
        "l_leg_pts": (np.array(l_ul), np.array(l_ll), np.array(l_ft)),
        "r_leg_pts": (np.array(r_ul), np.array(r_ll), np.array(r_ft)),
        "comps": comps,
        "edges_arr": edges_arr,
        "orig_head_w": orig_head_w,
        "btail_foot_l": float(btail("Left_Foot").z),
    }


def add_volume_helper_bones(arm):
    """Add 8 non-Humanoid volume-preservation helper bones at knee, elbow, hip, shoulder."""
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
        # Always match child bone roll so LOCAL->LOCAL COPY_ROTATION acts strictly in the joint's bend plane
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

        if kind == "knee":
            out_local = (inv_rest @ Vector((0.0, -1.0, 0.0))).normalized()
            push_amp = 0.014
            # Assign stronger scale along whichever local axis aligns with front-back depth (Y)
            w0, w2 = abs(m_rest.col[0].y), abs(m_rest.col[2].y)
            scale_amps = [0.64 if w0 >= w2 else 0.36, 0.0, 0.64 if w2 > w0 else 0.36]
            ref_ang = math.radians(120.0)
        elif kind == "elbow":
            out_local = (inv_rest @ Vector((0.0, 1.0, 0.0))).normalized()
            push_amp = 0.002
            w0, w2 = abs(m_rest.col[0].y), abs(m_rest.col[2].y)
            scale_amps = [0.48 if w0 >= w2 else 0.25, 0.0, 0.48 if w2 > w0 else 0.25]
            ref_ang = math.radians(120.0)
        elif kind == "hip":
            out_local = (inv_rest @ Vector((0.0, 0.0, -1.0))).normalized()
            push_amp = 0.002
            scale_amps = [0.34, 0.0, 0.28]
            ref_ang = math.radians(90.0)
        else:  # shoulder
            out_local = (inv_rest @ Vector((side * 0.5, 0.0, 0.86))).normalized()
            push_amp = 0.0
            scale_amps = [0.12, 0.0, 0.14]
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


def _bind_for_clip_transfer(arm, m_obj, info, cfg):
    """Parameterized bone-driven reskin with smooth >=0.05H transitions, skirt/cape handling, and <=4 bones/vert."""
    me = m_obj.data
    co = info["co"]
    H = info["H"]
    n_verts = len(me.vertices)
    b_names = [b.name for b in arm.data.bones]
    b_idx = {n: i for i, n in enumerate(b_names)}
    n_bones = len(b_names)

    for bn in b_names:
        if bn not in m_obj.vertex_groups:
            m_obj.vertex_groups.new(name=bn)

    W = np.zeros((n_verts, n_bones), dtype=np.float64)

    hips_z = info["hips_z"]
    spine_z = info["spine_z"]
    chest_z = info["chest_z"]
    uc_z = info["uc_z"]
    neck_z = info["neck_z"]
    head_z = info["head_z"]
    ua_x = info["ua_x"]
    ua_z = info["ua_z"]
    la_x = info["la_x"]
    rib_x = info["rib_x"]
    ul_z = info["ul_z"]
    knee_z = info["knee_z"]
    ankle_z = info["ankle_z"]
    toe_y = info["toe_y"]
    has_skirt = cfg["has_skirt"]
    has_cape = cfg["has_cape"]

    # Align waist cutoff with hs0 so Spine strictly begins above waist_cut_z (zero discontinuity)
    waist_cut_z = min(ul_z + 0.028 * H, hips_z + 0.015 * H)
    min_sp = 0.058 * H
    hs0 = waist_cut_z
    hs1 = max(hs0 + min_sp, 0.5 * (spine_z + chest_z) + 0.015 * H)
    sc0 = max(waist_cut_z + 0.020 * H, spine_z)
    sc1 = max(sc0 + min_sp, 0.5 * (chest_z + uc_z))
    cu0, cu1 = chest_z, max(chest_z + min_sp, 0.5 * (uc_z + neck_z))
    uh0, uh1 = max(uc_z, neck_z - 0.030 * H), max(head_z + 0.025 * H, neck_z + 0.045 * H)
    nk0, nk1 = neck_z - 0.025 * H, neck_z + 0.020 * H
    nk2, nk3 = max(nk0 + 0.035 * H, head_z - 0.010 * H), max(nk1 + 0.035 * H, head_z + 0.030 * H)

    def torso_weights_at(pts):
        z = pts[:, 2]
        u_hs = soft_ramp(hs0, hs1, z)
        u_sc = soft_ramp(sc0, sc1, z)
        u_cu = soft_ramp(cu0, cu1, z)
        w_hip = 1.0 - u_hs
        w_sp = u_hs * (1.0 - u_sc)
        w_ch = u_sc * (1.0 - u_cu)
        w_uc = u_cu * (1.0 - smoothstep(uh0, uh1, z))
        w_nk = smoothstep(nk0, nk1, z) * (1.0 - smoothstep(nk2, nk3, z)) * 0.55
        w_hd = smoothstep(nk0 + 0.018 * H, uh1, z)
        return w_hip, w_sp, w_ch, w_uc, w_nk, w_hd

    def write_leg_weights(g_rows, pts, side):
        """Lower limb weights from UpperLeg down through knee_vol, LowerLeg, Foot, and Toes."""
        pfx = "Left_" if side > 0 else "Right_"
        vol_pfx = ".L" if side > 0 else ".R"
        x, y, z = pts[:, 0], pts[:, 1], pts[:, 2]

        u_knee = soft_ramp(max(ankle_z + 0.025 * H, knee_z - 0.055 * H), min(ul_z - 0.010 * H, knee_z + 0.065 * H), z)
        w_kvol = 0.46 * (np.sin(np.pi * u_knee) ** 2)

        ank_low = max(0.022 * H, ankle_z - 0.032 * H)
        ank_high = max(ank_low + 0.055 * H, ankle_z + 0.042 * H)
        z_ank = z - 0.11 * np.maximum(0.0, (toe_y + 0.045 * H) - y)
        u_ank = soft_ramp(ank_low, ank_high, z_ank)

        u_toe = (1.0 - smoothstep(toe_y - 0.055 * H, toe_y + 0.035 * H, y)) * (
            1.0 - smoothstep(ankle_z - 0.008 * H, ankle_z + 0.048 * H, z)
        )

        w_ul = (1.0 - w_kvol) * u_knee
        w_ll = (1.0 - w_kvol) * (1.0 - u_knee) * u_ank
        w_ft = (1.0 - u_ank) * (1.0 - u_toe)
        w_to = (1.0 - u_ank) * u_toe

        lsum = np.maximum(w_ul + w_kvol + w_ll + w_ft + w_to, 1e-8)
        W[g_rows] = 0.0
        W[g_rows, b_idx[pfx + "UpperLeg"]] = w_ul / lsum
        W[g_rows, b_idx["knee_vol" + vol_pfx]] = w_kvol / lsum
        W[g_rows, b_idx[pfx + "LowerLeg"]] = w_ll / lsum
        W[g_rows, b_idx[pfx + "Foot"]] = w_ft / lsum
        W[g_rows, b_idx[pfx + "Toes"]] = w_to / lsum

    def apply_pelvis_or_skirt_blend(g_rows, pts, force_side=None, is_skirt=False, skirt_bot_z=0.14):
        """Smooth pelvis/thigh blend (for pants/legs) or cloth bell blend (for skirts)."""
        x, y, z = pts[:, 0], pts[:, 1], pts[:, 2]
        if is_skirt:
            # Smooth L/R skirt blend across center line so L/R legs average naturally in front/back panels
            half_w = max(0.105 * H, 1.35 * info["ul_x"])
            w_l = smoothstep(-half_w, half_w, x)
            w_r = 1.0 - w_l
            z_top = max(hips_z + 0.015 * H, ul_z + 0.030 * H)
            z_low = min(skirt_bot_z + 0.015 * H, knee_z + 0.020 * H)
            # Ramp UpperLeg follow down the bell up to ~0.78 near the hem so thighs don't poke through
            t_leg = 0.80 * (1.0 - soft_ramp(z_low, z_top, z))
            # Soft hip_vol around pelvis crest fading toward hem
            u_hip = soft_ramp(knee_z, z_top, z)
            center_m = 1.0 - smoothstep(0.01 * H, half_w * 0.7, np.abs(x))
            hv = 0.28 * (np.sin(np.pi * u_hip) ** 2) * (1.0 - 0.65 * center_m)
            w_h = (1.0 - hv) * (1.0 - t_leg)
            w_ul = (1.0 - hv) * t_leg
            W[g_rows] = 0.0
            W[g_rows, b_idx["Hips"]] = w_h
            W[g_rows, b_idx["Left_UpperLeg"]] = w_ul * w_l
            W[g_rows, b_idx["Right_UpperLeg"]] = w_ul * w_r
            W[g_rows, b_idx["hip_vol.L"]] = hv * w_l
            W[g_rows, b_idx["hip_vol.R"]] = hv * w_r
        else:
            z_mid = 0.5 * (ul_z + knee_z)
            u_hip = soft_ramp(z_mid, waist_cut_z, z)
            hip_vol_bell = 0.34 * (np.sin(np.pi * u_hip) ** 2)
            if force_side is not None:
                z_top = np.where(y > -0.02, waist_cut_z, waist_cut_z - 0.015 * H)
                t_leg = 1.0 - soft_ramp(z_mid, z_top, z)
                w_l = np.ones_like(x) if force_side > 0 else np.zeros_like(x)
                w_r = 1.0 - w_l
                center_damp = 1.0
            else:
                w_l = smoothstep(-0.045 * H, 0.045 * H, x)
                w_r = 1.0 - w_l
                center_m = 1.0 - smoothstep(0.005 * H, 0.045 * H, np.abs(x))
                center_damp = 1.0 - center_m
                z_bot = z_mid - 0.015 * H * center_m
                z_top = np.where(y > -0.02, waist_cut_z, waist_cut_z - 0.015 * H) - 0.040 * H * center_m
                t_leg = 1.0 - soft_ramp(z_bot, z_top, z)

            hv = hip_vol_bell * center_damp
            w_h = (1.0 - hv) * (1.0 - t_leg)
            w_ul = (1.0 - hv) * t_leg

            # Blend smoothly with existing lower-leg weights below z_mid so knee_vol doesn't snap
            keep_low = 1.0 - soft_ramp(z_mid - 0.030 * H, z_mid + 0.030 * H, z)
            pelvis_w = np.zeros_like(W[g_rows])
            pelvis_w[:, b_idx["Hips"]] = w_h
            pelvis_w[:, b_idx["Left_UpperLeg"]] = w_ul * w_l
            pelvis_w[:, b_idx["Right_UpperLeg"]] = w_ul * w_r
            pelvis_w[:, b_idx["hip_vol.L"]] = hv * w_l
            pelvis_w[:, b_idx["hip_vol.R"]] = hv * w_r
            W[g_rows] = W[g_rows] * keep_low[:, None] + pelvis_w * (1.0 - keep_low[:, None])

    def apply_arm_side(global_rows, pts, is_left, skip_blend_gate=False):
        """Apply Shoulder -> shoulder_vol -> UpperArm -> elbow_vol -> LowerArm -> Hand -> Fingers."""
        side = 1.0 if is_left else -1.0
        pfx = "Left_" if is_left else "Right_"
        vol_pfx = ".L" if is_left else ".R"
        ua_head = np.array(arm.matrix_world @ arm.data.bones[pfx + "UpperArm"].head_local, dtype=np.float64)
        la_head = np.array(arm.matrix_world @ arm.data.bones[pfx + "LowerArm"].head_local, dtype=np.float64)
        ha_head = np.array(arm.matrix_world @ arm.data.bones[pfx + "Hand"].head_local, dtype=np.float64)
        arm_ax = ha_head - ua_head
        arm_ax = arm_ax / max(np.linalg.norm(arm_ax), 1e-6)

        px = pts[:, 0] * side
        py = pts[:, 1]
        pz = pts[:, 2]

        if skip_blend_gate:
            mask = np.ones(len(pts), dtype=bool)
            arm_blend = np.ones(len(pts), dtype=np.float64)
        else:
            # Armpit inner Z stays safely above waist/skirt; outside torso extends cleanly to sleeve top & balloon cuff bottom
            arm_z_low_in = max(chest_z + 0.012 * H, ua_z - 0.070 * H)
            arm_z_low_out = max(spine_z, min(arm_z_low_in, info["sleeve_bot_z"] - 0.036 * H))
            arm_z_high_in = min(neck_z + 0.015 * H, ua_z + 0.050 * H)
            arm_z_high_out = max(ua_z + 0.055 * H, min(head_z - 0.005 * H, ua_z + 0.068 * H))
            x_gate = max(0.042 * H, ua_x - 0.038 * H)
            outer_x0 = max(ua_x - 0.005 * H, rib_x - 0.020 * H)
            outer_x1 = outer_x0 + 0.045 * H

            out_frac = smoothstep(outer_x0, outer_x1 + 0.015 * H, px)
            z_low_px = arm_z_low_in - (arm_z_low_in - arm_z_low_out) * out_frac
            z_high_px = arm_z_high_in + (arm_z_high_out - arm_z_high_in) * out_frac
            # 3D distance to UpperArm->Hand segment stops overhanging side-hair locks from getting arm weights,
            # while never cutting off fingers/thumbs past LowerArm X.
            t_seg = np.clip(((pts - ua_head) @ arm_ax) / max(np.linalg.norm(ha_head - ua_head), 1e-5), 0.0, 1.0)
            dist_arm_line = np.linalg.norm(pts - (ua_head + t_seg[:, None] * (ha_head - ua_head)), axis=1)
            mask = (px > x_gate) & (pz > z_low_px) & (pz < z_high_px) & ((px > la_x * 1.05) | (dist_arm_line < 0.095 * H))
            if not mask.any():
                return
            pts = pts[mask]
            global_rows = global_rows[mask]
            px = px[mask]
            py = py[mask]
            pz = pz[mask]
            z_low_px = z_low_px[mask]
            z_high_px = z_high_px[mask]
            dist_arm_line = dist_arm_line[mask]

            z_gate = smoothstep(arm_z_low_in + 0.005 * H, ua_z - 0.005 * H, pz) * (
                1.0 - smoothstep(ua_z + 0.020 * H, arm_z_high_in, pz)
            )
            ua_y = float(ua_head[1])
            y_gate = smoothstep(ua_y - 0.082 * H, ua_y - 0.042 * H, py) * (
                1.0 - smoothstep(ua_y + 0.028 * H, ua_y + 0.068 * H, py)
            )
            front_collar_guard = 1.0 - (
                smoothstep(-ua_y + 0.072 * H, -ua_y + 0.095 * H, -py)
                * smoothstep(ua_z + 0.008 * H, arm_z_high_in, pz)
                * (1.0 - smoothstep(outer_x0, outer_x1, px))
            )
            back_hair_guard = 1.0 - (
                smoothstep(ua_y + 0.042 * H, ua_y + 0.068 * H, py)
                * smoothstep(ua_z + 0.015 * H, arm_z_high_in, pz)
                * (1.0 - smoothstep(la_x * 0.85, la_x, px))
            )
            above_arm = smoothstep(ua_z + 0.012 * H, ua_z + 0.038 * H, pz)
            radial_hair_guard = 1.0 - above_arm * smoothstep(0.056 * H, 0.082 * H, dist_arm_line) * (
                1.0 - smoothstep(la_x * 0.92, abs(float(ha_head[0])), px)
            )
            tripo_hw = info["orig_head_w"][global_rows]
            tripo_hair_guard = 1.0 - smoothstep(0.18, 0.50, tripo_hw) * smoothstep(ua_z + 0.005 * H, ua_z + 0.030 * H, pz) * (
                1.0 - smoothstep(la_x * 0.92, abs(float(ha_head[0])), px)
            )
            top_cap = 1.0 - smoothstep(ua_z + 0.026 * H, arm_z_high_in, pz) * (1.0 - smoothstep(outer_x0, outer_x1 + 0.010 * H, px))
            outer = soft_ramp(outer_x0, outer_x1, px) * smoothstep(z_low_px, z_low_px + 0.028 * H, pz) * top_cap
            arm_blend = (
                np.maximum(outer, soft_ramp(x_gate, outer_x0 + 0.018 * H, px) * z_gate * y_gate)
                * back_hair_guard
                * front_collar_guard
                * radial_hair_guard
                * tripo_hair_guard
            )

        d_el = (pts - la_head) @ arm_ax
        d_wr = (pts - ha_head) @ arm_ax

        if skip_blend_gate:
            sh_x0 = ua_x - 0.015 * H
            sh_x1 = max(sh_x0 + 0.052 * H, la_x * 0.75)
        else:
            # Start Shoulder->UpperArm AFTER torso->Shoulder finishes so Chest never jumps directly to UpperArm
            sh_x0 = outer_x0 + 0.020 * H
            sh_x1 = min(la_x * 0.86, max(sh_x0 + 0.052 * H, outer_x1 + 0.032 * H))
            sh_x1 = max(sh_x1, sh_x0 + 0.042 * H)
        u_sh_ua = soft_ramp(sh_x0, sh_x1, px)
        w_svol = 0.30 * (np.sin(np.pi * u_sh_ua) ** 2)

        el_span_0 = -0.036 * H
        el_span_1 = 0.056 * H
        u_el = soft_ramp(el_span_0, el_span_1, d_el)
        w_evol = 0.42 * (np.sin(np.pi * soft_ramp(el_span_0, 0.048 * H, d_el)) ** 2)
        u_wr = smoothstep(-0.015 * H, 0.025 * H, d_wr)

        w_sh = (1.0 - w_svol) * (1.0 - u_sh_ua)
        w_ua = (1.0 - w_svol) * u_sh_ua * (1.0 - w_evol) * (1.0 - u_el)
        w_la = (1.0 - w_evol) * u_el * (1.0 - u_wr)
        w_ha = u_wr
        asum = np.maximum(w_sh + w_svol + w_ua + w_evol + w_la + w_ha, 1e-8)

        finger_mask = d_wr > 0.025 * H
        arm_only = ~finger_mask

        if arm_only.any():
            gr = global_rows[arm_only]
            ab = arm_blend[arm_only]
            if not skip_blend_gate:
                torso_uc = (
                    soft_ramp(max(0.050 * H, ua_x - 0.025 * H), ua_x + 0.012 * H, px[arm_only])
                    * soft_ramp(arm_z_low_in - 0.015 * H, ua_z - 0.022 * H, pz[arm_only])
                    * (1.0 - smoothstep(uc_z + 0.020 * H, neck_z, pz[arm_only]))
                )
                for tb in ("Hips", "Spine", "Chest"):
                    shift_v = W[gr, b_idx[tb]] * torso_uc
                    W[gr, b_idx[tb]] -= shift_v
                    W[gr, b_idx["UpperChest"]] += shift_v

            W[gr] *= 1.0 - ab[:, None]
            W[gr, b_idx[pfx + "Shoulder"]] += ab * (w_sh[arm_only] / asum[arm_only])
            W[gr, b_idx["shoulder_vol" + vol_pfx]] += ab * (w_svol[arm_only] / asum[arm_only])
            W[gr, b_idx[pfx + "UpperArm"]] += ab * (w_ua[arm_only] / asum[arm_only])
            W[gr, b_idx["elbow_vol" + vol_pfx]] += ab * (w_evol[arm_only] / asum[arm_only])
            W[gr, b_idx[pfx + "LowerArm"]] += ab * (w_la[arm_only] / asum[arm_only])
            W[gr, b_idx[pfx + "Hand"]] += ab * (w_ha[arm_only] / asum[arm_only])

        if finger_mask.any():
            gr = global_rows[finger_mask]
            f_pts = pts[finger_mask]
            f_px = px[finger_mask]
            f_y = f_pts[:, 1]
            f_dwr = d_wr[finger_mask]
            th_p = np.array(arm.matrix_world @ arm.data.bones[pfx + "ThumbProximal"].head_local, dtype=np.float64)
            th_d = np.array(arm.matrix_world @ arm.data.bones[pfx + "ThumbDistal"].head_local, dtype=np.float64)
            idx_p = np.array(arm.matrix_world @ arm.data.bones[pfx + "IndexProximal"].head_local, dtype=np.float64)
            mp_x = abs(float((arm.matrix_world @ arm.data.bones[pfx + "MiddleProximal"].head_local).x))
            mi_x = abs(float((arm.matrix_world @ arm.data.bones[pfx + "MiddleIntermediate"].head_local).x))
            md_x = abs(float((arm.matrix_world @ arm.data.bones[pfx + "MiddleDistal"].head_local).x))

            wr_enter = smoothstep(0.025 * H, 0.044 * H, f_dwr)
            th_y = float(th_p[1])
            idx_y = float(idx_p[1])
            cleft_mid_y = 0.52 * th_y + 0.48 * idx_y
            cleft_w = max(0.014 * H, 0.55 * abs(idx_y - th_y))
            thumb_cleft_y = cleft_mid_y - 0.45 * np.maximum(0.0, f_px - abs(float(th_p[0])) * 0.98)
            thumb_mask = (1.0 - smoothstep(thumb_cleft_y - cleft_w, thumb_cleft_y + cleft_w, f_y)) * (
                1.0 - smoothstep(abs(float(th_d[0])), abs(float(th_d[0])) + 0.022 * H, f_px)
            )
            th_ax = (th_d - th_p) / max(np.linalg.norm(th_d - th_p), 1e-6)
            d_th = (f_pts - th_p) @ th_ax
            u_tp = soft_ramp(-0.008 * H, 0.022 * H, d_th) * thumb_mask * wr_enter
            u_ti = soft_ramp(0.008 * H, 0.032 * H, d_th) * thumb_mask * wr_enter
            u_td = soft_ramp(0.018 * H, 0.044 * H, d_th) * thumb_mask * wr_enter

            u_fp = soft_ramp(mp_x - 0.026 * H, mp_x + 0.016 * H, f_px) * wr_enter
            u_fi = soft_ramp(mi_x - 0.020 * H, md_x + 0.014 * H, f_px) * wr_enter
            u_fd = soft_ramp(md_x - 0.018 * H, md_x + 0.020 * H, f_px) * wr_enter

            W[gr] = 0.0
            W[gr, b_idx[pfx + "Hand"]] = (1.0 - thumb_mask) * (1.0 - u_fp) + thumb_mask * (1.0 - u_tp)
            W[gr, b_idx[pfx + "MiddleProximal"]] = (1.0 - thumb_mask) * u_fp * (1.0 - u_fi)
            W[gr, b_idx[pfx + "MiddleIntermediate"]] = (1.0 - thumb_mask) * u_fi * (1.0 - u_fd)
            W[gr, b_idx[pfx + "MiddleDistal"]] = (1.0 - thumb_mask) * u_fd
            W[gr, b_idx[pfx + "ThumbProximal"]] = thumb_mask * u_tp * (1.0 - u_ti)
            W[gr, b_idx[pfx + "ThumbIntermediate"]] = thumb_mask * u_ti * (1.0 - u_td)
            W[gr, b_idx[pfx + "ThumbDistal"]] = thumb_mask * u_td

    def assign_torso_group(rows_idx, pts):
        w_hip, w_sp, w_ch, w_uc, w_nk, w_hd = torso_weights_at(pts)
        hair_blend = soft_ramp(nk0 + 0.005 * H, uh1, pts[:, 2]) * np.maximum(
            smoothstep(0.065 * H, 0.095 * H, np.abs(pts[:, 0])),
            smoothstep(0.015 * H, 0.048 * H, pts[:, 1]),
        )
        w_hip *= 1.0 - hair_blend
        w_sp *= 1.0 - hair_blend
        w_ch *= 1.0 - hair_blend
        w_uc *= 1.0 - hair_blend
        w_nk *= 1.0 - hair_blend
        w_hd = w_hd * (1.0 - hair_blend) + hair_blend

        tsum = np.maximum(w_hip + w_sp + w_ch + w_uc + w_nk + w_hd, 1e-8)
        W[rows_idx, b_idx["Hips"]] = w_hip / tsum
        W[rows_idx, b_idx["Spine"]] = w_sp / tsum
        W[rows_idx, b_idx["Chest"]] = w_ch / tsum
        W[rows_idx, b_idx["UpperChest"]] = w_uc / tsum
        W[rows_idx, b_idx["Neck"]] = w_nk / tsum
        W[rows_idx, b_idx["Head"]] = w_hd / tsum

    # 1) Secondary components classified by 3D joint geometry (never hardcoded hero heights)
    head_thresh_z = max(neck_z - 0.010 * H, head_z - 0.055 * H)
    comps = info["comps"]
    for ci in comps[1:]:
        idx = np.array(ci, dtype=np.int64)
        pts = co[idx]
        z_min_c = float(pts[:, 2].min())
        z_max_c = float(pts[:, 2].max())
        z_mean_c = float(pts[:, 2].mean())
        x_mean_c = float(pts[:, 0].mean())
        abs_x_max_c = float(np.abs(pts[:, 0]).max())

        if z_min_c >= head_thresh_z:
            # Hair, eyes, hats, glasses, earrings
            if z_min_c < head_z + 0.015 * H:
                assign_torso_group(idx, pts)
            else:
                W[idx, b_idx["Head"]] = 1.0
        elif abs_x_max_c > la_x * 0.85 and chest_z - 0.05 * H <= z_mean_c <= head_z:
            # Detached sleeves/forearms/hands (e.g., Granny's forearms, Ali's detached pinky tip)
            is_left = x_mean_c >= 0.0
            apply_arm_side(idx, pts, is_left=is_left, skip_blend_gate=True)
        elif z_max_c < ankle_z + 0.045 * H or (z_min_c < ankle_z and z_max_c <= ul_z):
            # Detached legs/shoes/shoe buckles
            is_left = x_mean_c >= 0.0
            side = 1.0 if is_left else -1.0
            write_leg_weights(idx, pts, side)
            if z_max_c > 0.5 * (ul_z + knee_z):
                m_top = pts[:, 2] > 0.5 * (ul_z + knee_z) - 0.03 * H
                if m_top.any():
                    apply_pelvis_or_skirt_blend(idx[m_top], pts[m_top], force_side=side, is_skirt=False)
        else:
            # Shirt collar/buttons, skirt flowers, back apron bow/sash
            extent = float((pts.max(axis=0) - pts.min(axis=0)).max())
            sample_pts = np.repeat(pts.mean(axis=0, keepdims=True), len(pts), axis=0) if extent < 0.08 * H else pts
            assign_torso_group(idx, sample_pts)
            m_below = sample_pts[:, 2] < waist_cut_z
            if m_below.any():
                skirt_bot = 0.14 * H if has_skirt else knee_z
                apply_pelvis_or_skirt_blend(
                    idx[m_below], sample_pts[m_below], force_side=None, is_skirt=has_skirt, skirt_bot_z=skirt_bot
                )

    # 2) Main component (Comp 0)
    idx0 = np.array(comps[0], dtype=np.int64)
    pts0 = co[idx0]
    assign_torso_group(idx0, pts0)

    # Below waist on Comp 0: separate inner legs vs outer skirt when single-mesh (Lumi), or full skirt / full pants
    z0 = pts0[:, 2]
    m_below0 = z0 < waist_cut_z
    if m_below0.any():
        sub_rows = idx0[m_below0]
        sub_pts = pts0[m_below0]
        sz = sub_pts[:, 2]

        if not has_skirt:
            # Pants all the way to shoes (Ali): apply lower leg then blend pelvis/hip_vol on upper leg
            l_side = sub_pts[:, 0] >= 0.0
            if l_side.any():
                write_leg_weights(sub_rows[l_side], sub_pts[l_side], 1.0)
            if (~l_side).any():
                write_leg_weights(sub_rows[~l_side], sub_pts[~l_side], -1.0)
            apply_pelvis_or_skirt_blend(sub_rows, sub_pts, force_side=None, is_skirt=False)
        else:
            # Skirted Comp 0: distinguish inner leg cylinders from flared skirt if legs are attached to Comp 0
            # Compute XY distance to actual L/R leg bone segments (UpperLeg -> LowerLeg -> Foot)
            def seg_xy_dist(pt_xy, pt_z, p_ul, p_ll, p_ft):
                ax = np.empty_like(pt_xy)
                hi = pt_z >= p_ll[2]
                t_hi = np.clip((pt_z[hi] - p_ll[2]) / max(p_ul[2] - p_ll[2], 1e-5), 0.0, 1.0)
                ax[hi] = p_ll[:2] + t_hi[:, None] * (p_ul[:2] - p_ll[:2])
                lo = ~hi
                t_lo = np.clip((pt_z[lo] - p_ft[2]) / max(p_ll[2] - p_ft[2], 1e-5), 0.0, 1.0)
                ax[lo] = p_ft[:2] + t_lo[:, None] * (p_ll[:2] - p_ft[:2])
                return np.linalg.norm(pt_xy - ax, axis=1)

            d_l = seg_xy_dist(sub_pts[:, :2], sz, *info["l_leg_pts"])
            d_r = seg_xy_dist(sub_pts[:, :2], sz, *info["r_leg_pts"])
            d_leg = np.minimum(d_l, d_r)

            skirt_bot = float(sz.min())
            # Comp 0 includes legs only when mesh reaches the ground (z < 0.05H, e.g. Lumi); Granny/Innkeeper legs are separate comps
            has_comp0_legs = float(sz.min()) < 0.05 * H
            if has_comp0_legs:
                # Only identify flared skirt vertices strictly above boots/cuffs and well outside leg axes
                r_center = np.hypot(sub_pts[:, 0], sub_pts[:, 1] - info["ul_y"])
                skirt_verts = sub_pts[(sz > ankle_z + 0.085 * H) & (d_leg > 0.072 * H) & (r_center > 0.140 * H)]
                if len(skirt_verts):
                    skirt_bot = float(np.percentile(skirt_verts[:, 2], 2))
                leg_rad = 0.067 * H + 0.024 * H * smoothstep(knee_z + 0.015 * H, ul_z - 0.030 * H, sz)
                is_inner_leg = (sz < skirt_bot - 0.008 * H) | ((d_leg < leg_rad) & (sz < ul_z - 0.015 * H))
            else:
                is_inner_leg = np.zeros(len(sub_rows), dtype=bool)

            leg_rows = sub_rows[is_inner_leg]
            leg_pts = sub_pts[is_inner_leg]
            if len(leg_rows):
                ll_m = leg_pts[:, 0] >= 0.0
                if ll_m.any():
                    write_leg_weights(leg_rows[ll_m], leg_pts[ll_m], 1.0)
                if (~ll_m).any():
                    write_leg_weights(leg_rows[~ll_m], leg_pts[~ll_m], -1.0)
                apply_pelvis_or_skirt_blend(leg_rows, leg_pts, force_side=None, is_skirt=False)

            sk_rows = sub_rows[~is_inner_leg]
            sk_pts = sub_pts[~is_inner_leg]
            if len(sk_rows):
                apply_pelvis_or_skirt_blend(sk_rows, sk_pts, force_side=None, is_skirt=True, skirt_bot_z=skirt_bot)

    # Arms & fingers on Comp 0
    for is_left in (True, False):
        apply_arm_side(idx0, pts0, is_left=is_left, skip_blend_gate=False)

    # Smooth narrow neck crease without disturbing rigid head/eyes
    adj = [[] for _ in range(n_verts)]
    for a, b in info["edges_arr"]:
        adj[int(a)].append(int(b))
        adj[int(b)].append(int(a))
    sm_neck = (
        (np.abs(co[:, 0]) < 0.068 * H)
        & (co[:, 2] > max(uc_z, neck_z - 0.03 * H))
        & (co[:, 2] < head_z + 0.025 * H)
        & ~(W[:, b_idx["Head"]] > 0.99)
    )
    sm_rows = np.flatnonzero(sm_neck)
    for _ in range(4):
        W_next = W.copy()
        for vi in sm_rows:
            nb = adj[vi]
            if nb:
                W_next[vi] = 0.65 * W[vi] + 0.35 * W[nb].mean(axis=0)
        W = W_next

    # 3) Enforce Unity <=4 bones/vertex and exact normalization = 1.0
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
    print(f"RESKINNED {m_obj.name}: {n_verts} verts, max_bones/vert={int((W > 1e-4).sum(1).max())}", flush=True)


def skirt_weights(weights, idx, info):
    """Separate the hem from the legs by following mesh edges up from the soles."""
    co, H = info["co"], info["H"]
    x, y, z = co.T
    ankle, knee, hip = info["ankle_z"], info["knee_z"], info["ul_z"]
    cut = knee + 0.58 * (hip - knee)
    below = z < cut
    adj = [[] for _ in z]
    for a, b in info["edges_arr"][below[info["edges_arr"]].all(axis=1)]:
        adj[a].append(b)
        adj[b].append(a)
    leg = z < min(ankle, info["zmin"] + 0.10 * H)
    stack = list(np.flatnonzero(leg))
    while stack:
        for n in adj[stack.pop()]:
            if not leg[n]:
                leg[n] = True
                stack.append(n)
    # A detached shoe or leg keeps its own joint chain all the way to its top.
    detached = np.zeros(len(z), dtype=bool)
    for comp in info["comps"][1:]:
        if z[comp].min() < ankle and z[comp].max() < hip:
            detached[comp] = True
    waist = min(hip + 0.028 * H, info["hips_z"] + 0.015 * H)
    cloth = (z < waist) & (~leg) & (~detached)
    if not cloth.any():
        return
    hem = np.percentile(z[cloth], 2)
    cos_angle = x / np.maximum(np.hypot(x, y - info["ul_y"]), 1e-8)
    follow = 0.64 * (1.0 - soft_ramp(hem, waist, z))
    left = follow * (0.5 + 0.28 * cos_angle)
    # Where the legs meet the underside of a single joined skirt, fade into its lining.
    mix = np.where(leg, smoothstep(cut - 0.065 * H, cut, z), 1.0)
    mix *= (z < waist) & (~detached)
    weights *= 1.0 - mix[:, None]
    weights[:, idx["Hips"]] += mix * (1.0 - follow)
    weights[:, idx["Left_UpperLeg"]] += mix * left
    weights[:, idx["Right_UpperLeg"]] += mix * (follow - left)


def reskin_resident(arm, m_obj, info, cfg):
    """Refine the v3 bind after its mesh-dependent hip translations have been keyed."""
    from mathutils.kdtree import KDTree
    from rig_v4_weights import read_weights, refine_weights, write_weights
    names = [b.name for b in arm.data.bones]
    idx = {name: i for i, name in enumerate(names)}
    weights = read_weights(m_obj, names)
    co, H = info["co"], info["H"]
    x, _, z = co.T
    if cfg["has_skirt"]:
        skirt_weights(weights, idx, info)
    for side, suffix in (("Left_", ".L"), ("Right_", ".R")):
        upper = idx[side + "UpperArm"]
        shoulder = idx[side + "Shoulder"]
        helper = idx["shoulder_vol" + suffix]
        blend = 1.0 - smoothstep(info["ua_x"] + 0.035 * H, info["la_x"] + 0.025 * H, abs(x))
        shared = 0.45 * weights[:, upper] * blend
        weights[:, upper] -= shared
        weights[:, helper] += 0.65 * shared
        weights[:, shoulder] += 0.35 * shared
        if cfg["has_cape"]:
            # The poncho ends at the elbow. Hair already belongs to Head; the cuffs
            # outside this band retain elbow, hand and finger motion.
            cape = (1.0 - smoothstep(info["la_x"] - 0.02 * H, info["la_x"] + 0.035 * H, abs(x)))
            cape *= 1.0 - smoothstep(info["ua_z"] + 0.012 * H, info["neck_z"] + 0.012 * H, z)
            sources = [upper, helper, idx["elbow_vol" + suffix], idx[side + "LowerArm"]]
            follow = weights[:, sources].sum(axis=1) * cape
            weights[:, sources] *= 1.0 - cape[:, None]
            weights[:, shoulder] += 0.50 * follow
            weights[:, idx["Chest"]] += 0.32 * follow
            weights[:, idx["Spine"]] += 0.18 * follow

    # Small decorations can sit on separately modelled shoes or hair. Use the
    # nearest substantial shell as their support, including detached body parts.
    big = [c for c in info["comps"] if len(c) > 0.005 * len(co)]
    body = np.concatenate(big)
    tree = KDTree(len(body))
    for i in body:
        tree.insert(co[i], int(i))
    tree.balance()
    main = KDTree(len(big[0]))
    for i in big[0]:
        main.insert(co[i], i)
    main.balance()
    for comp in info["comps"][1:]:
        if len(comp) <= 0.005 * len(co) and min(main.find(co[i])[2] for i in comp) > 0.04 * H:
            weights[comp] = weights[[tree.find(co[i])[1] for i in comp]]
    weights = refine_weights(arm, names, co, info["edges_arr"], weights, both=True)
    write_weights(m_obj, names, weights)


def measure_flatness_metrics(arm, m_obj, info, has_skirt):
    """Measure front-to-back depth / left-to-right width ratio across chest, waist, hip, and inner thigh."""
    co = info["co"]
    H = info["H"]
    results = {}
    bands = [
        ("chest", info["chest_z"] - 0.015 * H, info["uc_z"] + 0.015 * H, min(info["rib_x"] + 0.012 * H, info["ua_x"] + 0.025 * H), "center"),
        ("waist", info["spine_z"] - 0.015 * H, info["chest_z"] - 0.010 * H, 0.25 * H, "center"),
        ("hip", info["ul_z"] - 0.025 * H, info["hips_z"] + 0.020 * H, 0.28 * H, "center"),
    ]
    for label, z0, z1, xmax, _ in bands:
        pts = co[(co[:, 2] >= z0) & (co[:, 2] <= z1) & (np.abs(co[:, 0]) <= xmax)]
        if len(pts) < 12:
            results[label] = None
            continue
        w = float(np.percentile(pts[:, 0], 98) - np.percentile(pts[:, 0], 2))
        d = float(np.percentile(pts[:, 1], 98) - np.percentile(pts[:, 1], 2))
        results[label] = {
            "width": round(w, 4),
            "depth": round(d, 4),
            "ratio_D_over_W": round(d / max(w, 1e-6), 4),
            "z_band": [round(z0, 3), round(z1, 3)],
        }

    # Inner thigh D/W (separate left leg cylinder cleanly from skirt bell when skirted)
    z0_th = max(info["knee_z"] + 0.020 * H, 0.5 * (info["ul_z"] + info["knee_z"]) - 0.025 * H)
    z1_th = min(info["ul_z"] - 0.015 * H, z0_th + 0.055 * H)
    # Try inner left thigh vertices from detached legs or inner-leg mask
    comps = info["comps"]
    th_pts = None
    if has_skirt and len(comps) > 1:
        leg_cands = []
        for ci in comps[1:]:
            cp = co[np.array(ci, dtype=np.int64)]
            if cp[:, 2].min() < info["ankle_z"] + 0.03 * H and cp[:, 0].mean() > 0.02 * H:
                leg_cands.append(cp)
        if leg_cands:
            all_l = np.vstack(leg_cands)
            sub = all_l[(all_l[:, 2] >= z0_th) & (all_l[:, 2] <= z1_th)]
            if len(sub) >= 12:
                th_pts = sub
    if th_pts is None:
        # Left leg cluster from Comp 0 using distance to Left_UpperLeg->Left_LowerLeg axis
        p_ul, p_ll, _ = info["l_leg_pts"]
        cand = co[(co[:, 2] >= z0_th) & (co[:, 2] <= z1_th) & (co[:, 0] > 0.015 * H)]
        if len(cand):
            t_seg = np.clip((cand[:, 2] - p_ll[2]) / max(p_ul[2] - p_ll[2], 1e-5), 0.0, 1.0)
            ax_xy = p_ll[:2] + t_seg[:, None] * (p_ul[:2] - p_ll[:2])
            d_axis = np.linalg.norm(cand[:, :2] - ax_xy, axis=1)
            if has_skirt:
                # Try band right around ankle/calf if thigh upper part sits under long skirt
                if (d_axis < 0.068 * H).sum() < 12:
                    z0_th = info["ankle_z"] + 0.025 * H
                    z1_th = info["knee_z"] + 0.015 * H
                    cand = co[(co[:, 2] >= z0_th) & (co[:, 2] <= z1_th) & (co[:, 0] > 0.015 * H)]
                    t_seg = np.clip((cand[:, 2] - p_ll[2]) / max(p_ul[2] - p_ll[2], 1e-5), 0.0, 1.0)
                    ax_xy = p_ll[:2] + t_seg[:, None] * (p_ul[:2] - p_ll[:2])
                    d_axis = np.linalg.norm(cand[:, :2] - ax_xy, axis=1)
                cand = cand[d_axis < 0.068 * H]
            else:
                cand = cand[d_axis < 0.11 * H]
            if len(cand) >= 10:
                th_pts = cand

    if th_pts is not None and len(th_pts) >= 10:
        w = float(np.percentile(th_pts[:, 0], 98) - np.percentile(th_pts[:, 0], 2))
        d = float(np.percentile(th_pts[:, 1], 98) - np.percentile(th_pts[:, 1], 2))
        results["thigh_L"] = {
            "width": round(w, 4),
            "depth": round(d, 4),
            "ratio_D_over_W": round(d / max(w, 1e-6), 4),
            "z_band": [round(z0_th, 3), round(z1_th, 3)],
            "n_verts": int(len(th_pts)),
        }
    else:
        results["thigh_L"] = None

    if has_skirt:
        z0_sk = max(info["knee_z"] - 0.04 * H, float(co[:, 2].min()) + 0.14 * H)
        z1_sk = z0_sk + 0.06 * H
        sk_pts = co[(co[:, 2] >= z0_sk) & (co[:, 2] <= z1_sk)]
        if len(sk_pts) >= 12:
            w = float(np.percentile(sk_pts[:, 0], 98) - np.percentile(sk_pts[:, 0], 2))
            d = float(np.percentile(sk_pts[:, 1], 98) - np.percentile(sk_pts[:, 1], 2))
            results["skirt_hem"] = {
                "width": round(w, 4),
                "depth": round(d, 4),
                "ratio_D_over_W": round(d / max(w, 1e-6), 4),
                "z_band": [round(z0_sk, 3), round(z1_sk, 3)],
            }
    return results


def dump_test_npz(arm, m_obj, out_npz):
    """Export deform.py test poses (tpose, squat, bend, raise, elbow) with volume helpers active."""
    bones = list(arm.data.bones)
    names = [b.name for b in bones]
    parent = np.array([names.index(b.parent.name) if b.parent else -1 for b in bones])
    mesh = m_obj.data
    dg = bpy.context.evaluated_depsgraph_get()

    def points():
        bpy.context.view_layer.update()
        dg.update()
        ev = m_obj.evaluated_get(dg)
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
    uv = np.array([u.uv[:] for u in mesh.uv_layers.active.data], np.float32)[
        np.array([tuple(t.loops) for t in mesh.loop_triangles])
    ]
    w = np.zeros((len(v), len(bones)), np.float32)
    ids = {g.index: names.index(g.name) for g in m_obj.vertex_groups if g.name in names}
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

    np.savez(out_npz, **out)
    print("WROTE_TEST_NPZ:", out_npz, flush=True)


def extract_hero_clips():
    """Extract idle, greet_01 (happy), walk, and run from H01_hero.fbx."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=HERO_FBX, use_image_search=False, use_anim=True)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    sc = bpy.context.scene
    sc.render.fps = int(FPS)
    sc.render.fps_base = 1.0
    dg = bpy.context.evaluated_depsgraph_get()

    src_bones = {b.name: b for b in arm.data.bones if "_vol." not in b.name}
    src_rest_q = {n: (arm.matrix_world @ b.matrix_local).to_quaternion().normalized() for n, b in src_bones.items()}
    src_leg_len = float(
        (arm.matrix_world @ src_bones["Left_UpperLeg"].head_local).z
        - (arm.matrix_world @ src_bones["Left_Foot"].tail_local).z
    )
    src_hips_rest_pos = (arm.matrix_world @ src_bones["Hips"].head_local).copy()

    want = {
        "idle": "Armature|idle.001",
        "happy": "Armature|greet_01.001",
        "walk": "Armature|walk.001",
        "run": "Armature|run.001",
    }
    clips = {}
    arm.animation_data_create()
    for dst_name, src_name in want.items():
        act = bpy.data.actions[src_name]
        f0, f1 = int(round(act.frame_range[0])), int(round(act.frame_range[1]))
        arm.animation_data.action = act
        frames = {}
        for f in range(f0, f1 + 1):
            sc.frame_set(f)
            dg.update()
            world_rots = {}
            for pb in arm.pose.bones:
                if "_vol." not in pb.name:
                    world_rots[pb.name] = (arm.matrix_world @ pb.matrix).to_quaternion().normalized()
            hips_world_pos = (arm.matrix_world @ arm.pose.bones["Hips"].matrix).translation.copy()
            frames[f] = (world_rots, hips_world_pos - src_hips_rest_pos)
        clips[dst_name] = (f0, f1, frames)
        print(f"EXTRACTED_HERO {dst_name} <- {src_name}: {f0}..{f1}", flush=True)

    return src_rest_q, src_leg_len, clips


def write_bone_curves(act, frame_nums, rot_dict, loc_dict=None, scale_dict=None):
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


def transfer_clips(arm, m_obj, info, cfg, src_rest_q, src_leg_len, clips):
    """Transfer the four hero clips and bake their original ground correction."""
    sc = bpy.context.scene
    dg = bpy.context.evaluated_depsgraph_get()

    new_bones = {b.name: b for b in arm.data.bones}
    new_rest_q = {n: (arm.matrix_world @ b.matrix_local).to_quaternion().normalized() for n, b in new_bones.items()}
    new_leg_len = float(
        (arm.matrix_world @ new_bones["Left_UpperLeg"].head_local).z - info["btail_foot_l"]
    )
    leg_ratio = new_leg_len / max(src_leg_len, 1e-5)
    print(f"LEG_LENGTH: hero={src_leg_len:.5f}, res={new_leg_len:.5f}, ratio={leg_ratio:.4f}", flush=True)

    hips_inv_rest_rot = new_rest_q["Hips"].inverted()
    topo_bones = []

    def _walk(b):
        if b.name in src_rest_q:
            topo_bones.append(b.name)
        for ch in b.children:
            _walk(ch)

    for b in arm.data.bones:
        if b.parent is None:
            _walk(b)

    roll_diff = {}
    y_axis = Vector((0.0, 1.0, 0.0))
    for n in topo_bones:
        old_y = src_rest_q[n] @ y_axis
        new_y = new_rest_q[n] @ y_axis
        q_swing = old_y.rotation_difference(new_y)
        roll_diff[n] = ((q_swing @ src_rest_q[n]).inverted() @ new_rest_q[n]).normalized()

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
        ev = m_obj.evaluated_get(dg)
        me = ev.to_mesh()
        co_l = np.empty(len(me.vertices) * 3, np.float32)
        me.vertices.foreach_get("co", co_l)
        co_l = co_l.reshape(-1, 3)
        mw = np.array(m_obj.matrix_world, np.float32)
        z = (co_l @ mw[:3, :3].T + mw[:3, 3])[:, 2]
        ev.to_mesh_clear()
        return float(z.min()), float(z.max())

    def interpolate_clip(frames_dict, f0, f1, time_scale):
        n_src = f1 - f0 + 1
        n_dst = max(n_src, int(round((f1 - f0) * time_scale)) + 1)
        out = {}
        for i in range(n_dst):
            src_f = f0 + (i / max(n_dst - 1, 1)) * (f1 - f0)
            fa = min(f1, int(math.floor(src_f)))
            fb = min(f1, fa + 1)
            t = src_f - fa
            wa, ha = frames_dict[fa]
            wb, hb = frames_dict[fb]
            wrot = {k: wa[k].slerp(wb[k], t) for k in wa}
            hdel = ha.lerp(hb, t)
            out[1 + i] = (wrot, hdel)
        return 1, n_dst, out

    for a in list(bpy.data.actions):
        bpy.data.actions.remove(a)
    for p in arm.pose.bones:
        p.rotation_mode = "QUATERNION"

    # Measure idle reference local quats for amplitude damping (Granny happy)
    idle_w0, _ = clips["idle"][2][clips["idle"][0]]
    idle_ref_lq = solve_frame_local_quats(idle_w0)
    H_res = info["H"]

    speeds = {}
    for act_name in ("idle", "happy", "walk", "run"):
        f0, f1, frames = clips[act_name]
        amp_scale = 1.0
        if act_name == "happy":
            if cfg["gentle_happy"]:
                # Granny moves more slowly (1.30x duration) and waves gently (0.62x amplitude)
                f0, f1, frames = interpolate_clip(frames, f0, f1, 1.30)
                amp_scale = 0.62
            else:
                # Chibi large-headed NPCs keep wave clear of face/glasses (0.76x amplitude)
                amp_scale = 0.76

        act = bpy.data.actions.new(name=act_name)
        act.use_fake_user = True
        frame_nums = list(range(f0, f1 + 1))
        nf = len(frame_nums)
        rot_buf = {bn: np.empty((nf, 4), dtype=np.float32) for bn in topo_bones}
        loc_buf = {"Hips": np.empty((nf, 3), dtype=np.float32)}
        prev_lq = {}
        l_toe_y, r_toe_y, l_toe_z, r_toe_z = [], [], [], []

        for fi, f in enumerate(frame_nums):
            wrots, hdw = frames[f]
            lq = solve_frame_local_quats(wrots)
            if amp_scale < 0.99:
                for bn in topo_bones:
                    if bn == "Hips" or "UpperArm" in bn or "LowerArm" in bn or "Shoulder" in bn or "Spine" in bn or "Chest" in bn or "UpperChest" in bn or "Head" in bn or "Neck" in bn:
                        lq[bn] = idle_ref_lq[bn].slerp(lq[bn], amp_scale).normalized()
                hdw = hdw * amp_scale

            for bn in topo_bones:
                q = lq[bn]
                if bn in prev_lq and q.dot(prev_lq[bn]) < 0.0:
                    q = -q
                prev_lq[bn] = q
                rot_buf[bn][fi] = (q.w, q.x, q.y, q.z)
                arm.pose.bones[bn].rotation_quaternion = q

            hips_shift_w = hdw * leg_ratio
            arm.pose.bones["Hips"].location = hips_inv_rest_rot @ hips_shift_w
            zmin, _ = eval_min_z()

            dz_fix = 0.0
            if zmin < -0.008 * H_res:
                dz_fix = -zmin - 0.002 * H_res
            elif act_name in ("idle", "happy") and zmin > 0.012 * H_res:
                dz_fix = -zmin
            elif act_name in ("walk", "run") and zmin > 0.025 * H_res:
                dz_fix = -zmin + 0.015 * H_res
            if abs(dz_fix) > 1e-5:
                hips_shift_w = hips_shift_w + Vector((0.0, 0.0, dz_fix))
            loc_final = hips_inv_rest_rot @ hips_shift_w
            arm.pose.bones["Hips"].location = loc_final
            dg.update()
            loc_buf["Hips"][fi] = (loc_final.x, loc_final.y, loc_final.z)

            if act_name in ("walk", "run"):
                lp = (arm.matrix_world @ arm.pose.bones["Left_Foot"].matrix).translation
                rp = (arm.matrix_world @ arm.pose.bones["Right_Foot"].matrix).translation
                l_toe_y.append(float(lp.y))
                r_toe_y.append(float(rp.y))
                l_toe_z.append(float(lp.z))
                r_toe_z.append(float(rp.z))

        write_bone_curves(act, frame_nums, rot_buf, loc_buf)
        print(f"TRANSFERRED {act_name!r}: frames {f0}..{f1}", flush=True)

        if act_name in ("walk", "run") and len(frame_nums) > 3:
            # Ground speed from planted stance-foot +Y velocity per frame (Blender -Y is forward)
            lz_min = min(l_toe_z)
            rz_min = min(r_toe_z)
            dy_steps = []
            for i in range(len(frame_nums) - 2):  # exclude wrap jump at very last frame if uneven
                if l_toe_z[i] < lz_min + 0.018 * H_res and l_toe_z[i + 1] < lz_min + 0.018 * H_res:
                    d = l_toe_y[i + 1] - l_toe_y[i]
                    if d > 0.0:
                        dy_steps.append(d)
                if r_toe_z[i] < rz_min + 0.018 * H_res and r_toe_z[i + 1] < rz_min + 0.018 * H_res:
                    d = r_toe_y[i + 1] - r_toe_y[i]
                    if d > 0.0:
                        dy_steps.append(d)
            fbx_mps = float(np.median(dy_steps) * FPS) if dy_steps else 0.0
            speeds[act_name] = {
                "fbx_mps": round(fbx_mps, 4),
                "game_mps": round(fbx_mps * (cfg["game_height"] / H_res), 4),
                "stance_samples": len(dy_steps),
            }

    return speeds


def bake_volume_helpers(arm, helpers):
    sc = bpy.context.scene
    dg = bpy.context.evaluated_depsgraph_get()
    # Bake 8 volume helper bones into every frame of all 4 actions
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

    # Strip all constraints and drivers so exported FBX has pure baked keyframes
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


def export_resident_fbx(arm, m_obj, input_fbx, output_fbx, res_name):
    out_dir = os.path.dirname(output_fbx)
    tex_dir = os.path.join(out_dir, "Textures")
    os.makedirs(tex_dir, exist_ok=True)

    src_tex = find_input_texture(input_fbx)
    tex_dest = None
    if src_tex and os.path.isfile(src_tex):
        tex_dest = os.path.join(tex_dir, f"{res_name}_albedo" + os.path.splitext(src_tex)[1].lower())
        shutil.copyfile(src_tex, tex_dest)
        for img in bpy.data.images:
            if img.source == "FILE":
                img.filepath = tex_dest
                img.reload()

    # Keep Blender's default Armature|<action_name> format (Unity AnimStack: Armature|idle, etc.)
    arm.animation_data.action = bpy.data.actions["idle"]
    bpy.context.scene.frame_set(1)
    for o in bpy.data.objects:
        o.select_set(o in (arm, m_obj))
    bpy.context.view_layer.objects.active = arm

    bpy.ops.export_scene.fbx(
        filepath=output_fbx,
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
    print(f"EXPORTED_RESIDENT: {output_fbx} (tex={tex_dest})", flush=True)


def load_resident(path, animations):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), use_image_search=True, use_anim=animations)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    mesh = max((o for o in bpy.data.objects if o.type == "MESH"), key=lambda o: len(o.data.vertices))
    return arm, mesh


def reskin_recorded_export(source, target, name, cfg):
    """For the recorded Tripo inputs, keep every original animation curve verbatim."""
    from rig_v4_fbx import skinned_fbx, write_skin
    from rig_v4_weights import read_weights, write_weights
    old = Path("D:/ClaudeTools/review/residents_v3") / name / (name + ".fbx")
    record = old.with_name(name + "_rig_meta.json")
    if not (old.is_file() and record.is_file()):
        return False
    meta = json.loads(record.read_text(encoding="utf-8"))
    recorded_source = Path(meta["input_fbx"])
    if recorded_source.resolve() != Path(source).resolve() and not (
        recorded_source.is_file() and filecmp.cmp(source, recorded_source, shallow=False)
    ):
        return False

    def corners(mesh):
        return (np.array([p.loop_start for p in mesh.polygons]),
                np.array([c.vertex_index for c in mesh.loops]),
                np.array([c.uv[:] for c in mesh.uv_layers.active.data]))

    arm, mesh = load_resident(old, True)
    arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    bpy.context.scene.frame_set(1)
    info = measure_skeleton_and_body(arm, mesh)
    original_corners = corners(mesh.data)
    names = [b.name for b in arm.data.bones]
    old_weights = read_weights(mesh, names)
    reskin_resident(arm, mesh, info, cfg)
    new_weights = read_weights(mesh, names)
    output = Path(target).resolve()
    fbx = skinned_fbx(old, output, names, old_weights, new_weights)

    # The constructed bend tests need the live volume constraints on the original
    # Tripo bind. Check the control-point order before transferring the new weights.
    arm, mesh = load_resident(source, False)
    add_volume_helper_bones(arm)
    raw = measure_skeleton_and_body(arm, mesh)
    if (set(names) != set(arm.data.bones.keys()) or raw["co"].shape != info["co"].shape
        or not np.allclose(raw["co"], info["co"], rtol=0, atol=2e-6)
        or not all(np.array_equal(a, b) for a, b in zip(original_corners, corners(mesh.data)))):
        raise ValueError("The recorded FBX no longer matches the supplied Tripo bind")
    write_weights(mesh, names, new_weights)
    dump_test_npz(arm, mesh, str(output.with_name(name + "_deform_test.npz")))
    write_skin(old, output, *fbx)
    meta.update(input_fbx=source, output_fbx=target)
    with open(output.with_name(name + "_rig_meta.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)
    return True


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if len(argv) < 3:
        raise SystemExit("Usage: blender -b --factory-startup -P resident_v3_rig.py -- <input_fbx> <output_fbx> <name>")
    input_fbx, output_fbx, res_name = argv[0], argv[1], argv[2]
    cfg = RESIDENT_CFG.get(res_name, {"has_skirt": False, "has_cape": False, "gentle_happy": False, "game_height": 1.30})
    out_dir = os.path.dirname(output_fbx)
    os.makedirs(out_dir, exist_ok=True)
    if reskin_recorded_export(input_fbx, output_fbx, res_name, cfg):
        return

    src_rest_q, src_leg_len, clips = extract_hero_clips()

    arm, m_obj = load_resident(input_fbx, False)
    arm.name = "Armature"
    m_obj.name = res_name
    m_obj.data.name = res_name
    arm.animation_data_create()
    bpy.context.scene.render.fps = int(FPS)
    bpy.context.scene.render.fps_base = 1.0

    # Verify exact 67 Humanoid bone names before adding helper bones
    src_bnames = set(src_rest_q.keys())
    in_bnames = {b.name for b in arm.data.bones}
    missing = sorted(src_bnames - in_bnames)
    extra = sorted(in_bnames - src_bnames)
    if missing:
        print(f"WARN missing bones vs hero: {missing}", flush=True)

    helpers = add_volume_helper_bones(arm)
    info = measure_skeleton_and_body(arm, m_obj)
    # v3 computes root height from the posed mesh. Bake its original ground track
    # before changing weights, so this pass cannot silently change the hero clips.
    _bind_for_clip_transfer(arm, m_obj, info, cfg)
    speeds = transfer_clips(arm, m_obj, info, cfg, src_rest_q, src_leg_len, clips)
    reskin_resident(arm, m_obj, info, cfg)
    flatness = measure_flatness_metrics(arm, m_obj, info, cfg["has_skirt"])

    test_npz = os.path.join(out_dir, f"{res_name}_deform_test.npz")
    dump_test_npz(arm, m_obj, test_npz)

    bake_volume_helpers(arm, helpers)
    export_resident_fbx(arm, m_obj, input_fbx, output_fbx, res_name)

    meta = {
        "name": res_name,
        "input_fbx": input_fbx,
        "output_fbx": output_fbx,
        "verts": len(m_obj.data.vertices),
        "faces": len(m_obj.data.polygons),
        "bones_total": len(arm.data.bones),
        "missing_bones_vs_hero": missing,
        "extra_bones_vs_hero": extra,
        "H_fbx": round(info["H"], 5),
        "zmin_fbx": round(info["zmin"], 5),
        "game_height": cfg["game_height"],
        "flatness": flatness,
        "speeds": speeds,
        "helpers": helpers,
        "actions": {a.name: [int(a.frame_range[0]), int(a.frame_range[1])] for a in bpy.data.actions},
    }
    meta_path = os.path.join(out_dir, f"{res_name}_rig_meta.json")
    with open(meta_path, "w", encoding="utf-8") as fh:
        json.dump(meta, fh, ensure_ascii=False, indent=2)
    print("WROTE_META:", meta_path, flush=True)


if __name__ == "__main__":
    sys.dont_write_bytecode = True
    main()
