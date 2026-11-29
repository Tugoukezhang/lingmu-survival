"""P03_acorn v3 (Acorn Hedgehog) — 4-legged + brush-tail rigging, quill/leg/goggle reskinning, and 9 procedural clips.

Usage:
  blender -b --factory-startup --python-exit-code 1 -P tools/blender/acorn_v3_rig.py -- <input_fbx> <output_fbx>
"""
import glob
import json
import math
import os
import shutil
import sys
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

FPS = 24.0
TAU = 2.0 * math.pi


def smoothstep(edge0, edge1, x):
    if np.ndim(edge0) == 0 and np.ndim(edge1) == 0 and edge1 < edge0:
        t = np.clip((edge0 - x) / max(edge0 - edge1, 1e-8), 0.0, 1.0)
    else:
        t = np.clip((x - edge0) / np.maximum(edge1 - edge0, 1e-8), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def seg_dist_pts(pts, a, b):
    ab = b - a
    l2 = float(np.dot(ab, ab))
    if l2 < 1e-10:
        return np.linalg.norm(pts - a[None, :], axis=1)
    t = np.clip(((pts - a[None, :]) @ ab) / l2, 0.0, 1.0)
    proj = a[None, :] + t[:, None] * ab[None, :]
    return np.linalg.norm(pts - proj, axis=1)


def find_input_texture(input_fbx):
    base_dir = os.path.dirname(input_fbx)
    stem = os.path.splitext(os.path.basename(input_fbx))[0]
    for d in (os.path.join(base_dir, stem + ".fbm"), base_dir):
        if os.path.isdir(d):
            for pat in ("*basecolor*.jpg", "*basecolor*.png", "*.jpg", "*.png"):
                hits = sorted(glob.glob(os.path.join(d, pat)))
                for h in hits:
                    low = os.path.basename(h).lower()
                    if "normal" not in low and "rough" not in low and "metal" not in low and "closed" not in low:
                        return h
    return None


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    in_fbx = argv[0] if len(argv) > 0 else r"D:/ClaudeTools/review/v3refs/acorn/tripo/hedgehog_character_3d_model.fbx"
    out_fbx = argv[1] if len(argv) > 1 else r"D:/ClaudeTools/review/acorn_v3/P03_acorn.fbx"
    out_dir = os.path.dirname(os.path.abspath(out_fbx))
    os.makedirs(out_dir, exist_ok=True)
    tex_dir = os.path.join(out_dir, "Textures")
    os.makedirs(tex_dir, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.fps = int(FPS)
    sc.render.fps_base = 1.0

    bpy.ops.import_scene.fbx(filepath=in_fbx, use_image_search=True, use_anim=False)
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    for o in bpy.data.objects:
        o.select_set(o in meshes)
    bpy.context.view_layer.objects.active = max(meshes, key=lambda o: len(o.data.vertices))
    if len(meshes) > 1:
        bpy.ops.object.join()
    body = bpy.context.view_layer.objects.active
    body.name = "P03_acorn"
    body.data.name = "P03_acorn"
    for o in list(bpy.data.objects):
        if o is not body:
            bpy.data.objects.remove(o, do_unlink=True)
    body.parent = None
    body.data.transform(body.matrix_world)
    body.matrix_world = Matrix.Identity(4)
    body.vertex_groups.clear()
    body.modifiers.clear()

    # Rotate 180 deg around Z (-Y face -> +Y face) and normalize to H=1.000, ground z=0.000, centered X/Y
    body.data.transform(Matrix.Rotation(math.pi, 4, "Z"))
    co0 = np.array([v.co[:] for v in body.data.vertices], dtype=np.float64)
    lo, hi = co0.min(0), co0.max(0)
    s_norm = 1.0 / max(float(hi[2] - lo[2]), 1e-5)
    body.data.transform(
        Matrix.Scale(s_norm, 4) @ Matrix.Translation(Vector((-(lo[0] + hi[0]) * 0.5, -(lo[1] + hi[1]) * 0.5, -lo[2])))
    )
    body.data.update()

    # ---------- 1. Build clean 4-legged + brush-tail quadruped armature (+Y forward, L=-X, U=+Z) ----------
    # Naming aligns with tools/rig/skeleton.py + anatomy.py (UpperArm/LowerArm for FL/FR, Thigh/Shin/Foot for BL/BR)
    F = Vector((0.0, 1.0, 0.0))
    L = Vector((-1.0, 0.0, 0.0))
    U = Vector((0.0, 0.0, 1.0))

    bones_spec = [
        ("Root", (0.0, 0.02, 0.0), (0.0, 0.02, 0.08), None, False, False),
        ("Hips", (0.0, -0.02, 0.20), (0.0, 0.06, 0.26), "Root", False, True),
        ("Spine", (0.0, 0.06, 0.26), (0.0, 0.16, 0.36), "Hips", True, True),
        ("Chest", (0.0, 0.16, 0.36), (0.0, 0.23, 0.46), "Spine", True, True),
        ("Head", (0.0, 0.23, 0.46), (0.0, 0.23, 0.88), "Chest", True, True),
        # Ears
        ("Ear1.L", (-0.24, 0.24, 0.56), (-0.34, 0.23, 0.65), "Head", False, True),
        ("Ear2.L", (-0.34, 0.23, 0.65), (-0.41, 0.21, 0.74), "Ear1.L", True, True),
        ("Ear1.R", (0.24, 0.24, 0.56), (0.34, 0.23, 0.65), "Head", False, True),
        ("Ear2.R", (0.34, 0.23, 0.65), (0.41, 0.21, 0.74), "Ear1.R", True, True),
        # Front legs (L=-X, R=+X): UpperArm head inside shoulder mass (0.220), elbow at z=0.125
        ("UpperArm.L", (-0.165, 0.235, 0.220), (-0.165, 0.300, 0.125), "Chest", False, True),
        ("LowerArm.L", (-0.165, 0.300, 0.125), (-0.165, 0.330, 0.038), "UpperArm.L", True, True),
        ("Hand.L", (-0.165, 0.330, 0.038), (-0.165, 0.415, 0.018), "LowerArm.L", True, True),
        ("UpperArm.R", (0.165, 0.235, 0.220), (0.165, 0.300, 0.125), "Chest", False, True),
        ("LowerArm.R", (0.165, 0.300, 0.125), (0.165, 0.330, 0.038), "UpperArm.R", True, True),
        ("Hand.R", (0.165, 0.330, 0.038), (0.165, 0.415, 0.018), "LowerArm.R", True, True),
        # Hind legs (L=-X, R=+X): Thigh head inside hip mass (0.205), knee at z=0.072
        ("Thigh.L", (-0.195, -0.010, 0.175), (-0.210, -0.005, 0.072), "Hips", False, True),
        ("Shin.L", (-0.210, -0.005, 0.072), (-0.210, 0.015, 0.030), "Thigh.L", True, True),
        ("Foot.L", (-0.210, 0.015, 0.030), (-0.210, 0.095, 0.018), "Shin.L", True, True),
        ("Thigh.R", (0.195, -0.010, 0.175), (0.210, -0.005, 0.072), "Hips", False, True),
        ("Shin.R", (0.210, -0.005, 0.072), (0.210, 0.015, 0.030), "Thigh.R", True, True),
        ("Foot.R", (0.210, 0.015, 0.030), (0.210, 0.095, 0.018), "Shin.R", True, True),
        # Brush tail (matches measured natural J-curve)
        ("Tail1", (-0.018, -0.22, 0.18), (-0.008, -0.33, 0.145), "Hips", False, True),
        ("Tail2", (-0.008, -0.33, 0.145), (0.030, -0.44, 0.185), "Tail1", True, True),
        ("Tail3", (0.030, -0.44, 0.185), (0.040, -0.47, 0.320), "Tail2", True, True),
    ]

    arm_data = bpy.data.armatures.new("Armature")
    arm = bpy.data.objects.new("Armature", arm_data)
    sc.collection.objects.link(arm)
    for o in bpy.data.objects:
        o.select_set(o == arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    for bname, h, t, par, conn, dfm in bones_spec:
        eb = arm_data.edit_bones.new(bname)
        eb.head = Vector(h)
        eb.tail = Vector(t)
        eb.use_deform = dfm
        if par:
            eb.parent = arm_data.edit_bones[par]
            eb.use_connect = conn
        d = (eb.tail - eb.head).normalized()
        eb.align_roll(L if abs(d.dot(L)) < 0.9 else F)
    bpy.ops.object.mode_set(mode="OBJECT")

    body.parent = arm
    body.modifiers.new("rig", "ARMATURE").object = arm

    # ---------- 2. Smooth Reskinning ----------
    me = body.data
    co = np.array([v.co[:] for v in me.vertices], dtype=np.float64)
    n_verts = len(co)
    H = float(co[:, 2].max() - co[:, 2].min())
    ground = float(co[:, 2].min())

    deform_bones = [b for b in arm_data.bones if b.use_deform]
    b_names = [b.name for b in deform_bones]
    b_idx = {n: i for i, n in enumerate(b_names)}
    n_bones = len(b_names)
    for bn in b_names:
        body.vertex_groups.new(name=bn)

    segs = {b.name: (np.array(b.head_local, dtype=np.float64), np.array(b.tail_local, dtype=np.float64)) for b in deform_bones}

    adj = [[] for _ in range(n_verts)]
    edges_arr = np.empty(len(me.edges) * 2, dtype=np.int64)
    me.edges.foreach_get("vertices", edges_arr)
    edges_arr = edges_arr.reshape(-1, 2)
    for a, b in edges_arr:
        a, b = int(a), int(b)
        ew = 1.0 / max(float(np.linalg.norm(co[a] - co[b])), 0.005)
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

    # All secondary components (goggles, buckles, lenses, eyes, fangs) stay 100% rigid on Head
    for ci in comps[1:]:
        W[np.array(ci, dtype=np.int64), b_idx["Head"]] = 1.0

    idx0 = np.array(comps[0], dtype=np.int64)
    pts0 = co[idx0]
    x, y, z = pts0[:, 0], pts0[:, 1], pts0[:, 2]

    # Trunk & Quill Shell: wide gentle spine->chest ramp above + keep lower mid-belly (z<0.16, y in [-0.06,0.16]) pure Spine (<=4 bones in groin!)
    belly_s = 1.0 - smoothstep(0.10, 0.24, z)
    w_hips = np.clip((0.02 - y) / 0.36, 0.0, 1.0) * np.clip((0.55 - z) / 0.32, 0.0, 1.0) * (1.0 - 0.65 * belly_s * smoothstep(-0.14, -0.03, y))
    w_head = np.clip((y + 0.08) / 0.46, 0.0, 1.0) * np.clip((z - 0.16) / 0.42, 0.0, 1.0)
    rem = np.maximum(0.0, 1.0 - w_hips - w_head)
    u_sc_crown = np.clip((y + 0.32 + 0.35 * (z - 0.26)) / 0.68, 0.0, 1.0)
    u_sc_belly = smoothstep(0.14, 0.28, y)
    u_sc = u_sc_crown * (1.0 - belly_s) + u_sc_belly * belly_s
    w_spine = rem * (1.0 - u_sc)
    w_chest = rem * u_sc

    W[idx0, b_idx["Hips"]] = w_hips
    W[idx0, b_idx["Spine"]] = w_spine
    W[idx0, b_idx["Chest"]] = w_chest
    W[idx0, b_idx["Head"]] = w_head

    # Soft ear flap weights (transfer cleanly from Head/Chest; only mild amplitude so crown/ear never over-strains)
    for S, sgn in (("L", -1.0), ("R", 1.0)):
        px = x * sgn
        em = smoothstep(0.24, 0.32, px) * smoothstep(0.14, 0.22, y) * (1.0 - smoothstep(0.33, 0.42, y)) * smoothstep(0.50, 0.58, z) * (1.0 - smoothstep(0.72, 0.80, z))
        if em.any():
            u_e2 = smoothstep(0.62, 0.72, z) * smoothstep(0.32, 0.39, px)
            ear_frac = em * 0.55
            W[idx0] *= 1.0 - ear_frac[:, None]
            W[idx0, b_idx[f"Ear1.{S}"]] += ear_frac * (1.0 - u_e2)
            W[idx0, b_idx[f"Ear2.{S}"]] += ear_frac * u_e2

    # Brush Tail (y < -0.18, |x| < 0.16, z < 0.38): fade strictly along Y near tail base, never clip high curled tail tip!
    tail_mask = (y < -0.18) & (z < 0.38) & (np.abs(x) < 0.16)
    if tail_mask.any():
        t_rows = np.where(tail_mask)[0]
        t_pts = pts0[t_rows]
        t_names = ["Tail1", "Tail2", "Tail3"]
        t_dists = np.stack([seg_dist_pts(t_pts, *segs[tn]) for tn in t_names], axis=1)
        t_raw = np.exp(-((t_dists / 0.075) ** 2))
        t_raw /= np.maximum(t_raw.sum(axis=1, keepdims=True), 1e-8)
        t_blend = smoothstep(-0.18, -0.28, t_pts[:, 1]) * (1.0 - smoothstep(0.10, 0.16, np.abs(t_pts[:, 0])))
        gr = idx0[t_rows]
        W[gr] *= 1.0 - t_blend[:, None]
        for k, tn in enumerate(t_names):
            W[gr, b_idx[tn]] += t_blend * t_raw[:, k]

    # 4 Legs: full knee/ankle & elbow tube ownership inside outer tube (|x| > 0.13); rear BL/BR upper skirt stays clear behind y=-0.135!
    # 4 Legs: wide analytic transitions (>= 0.085 H) so only 3 global smoothing passes are needed below z=0.22
    # (prevents Foot climbing into groin z=0.08 and prevents Thigh/Arm ever crossing the flank gap!)
    limb_defs = [
        (["UpperArm.L", "LowerArm.L", "Hand.L"],
         (x < -0.045) & (y > 0.185) & (z < 0.255),
         smoothstep(-0.045, -0.115, x) * smoothstep(0.185, 0.275, y),
         smoothstep(-0.045, -0.085, x) * smoothstep(0.185, 0.225, y)),
        (["UpperArm.R", "LowerArm.R", "Hand.R"],
         (x > 0.045) & (y > 0.185) & (z < 0.255),
         smoothstep(0.045, 0.115, x) * smoothstep(0.185, 0.275, y),
         smoothstep(0.045, 0.085, x) * smoothstep(0.185, 0.225, y)),
        (["Thigh.L", "Shin.L", "Foot.L"],
         (x < -0.045) & (y > -0.155) & (y < 0.130) & (z < 0.240),
         smoothstep(-0.045, -0.125, x) * smoothstep(0.130, 0.045, y) * smoothstep(-0.145, -0.055, y),
         smoothstep(-0.045, -0.085, x) * smoothstep(0.130, 0.070, y) * smoothstep(-0.160, -0.110, y)),
        (["Thigh.R", "Shin.R", "Foot.R"],
         (x > 0.045) & (y > -0.155) & (y < 0.130) & (z < 0.240),
         smoothstep(0.045, 0.125, x) * smoothstep(0.130, 0.045, y) * smoothstep(-0.145, -0.055, y),
         smoothstep(0.045, 0.085, x) * smoothstep(0.130, 0.070, y) * smoothstep(-0.160, -0.110, y)),
    ]
    for ch_names, lmask, in_soft, in_free in limb_defs:
        l_rows = np.where(lmask)[0]
        if not len(l_rows):
            continue
        l_pts = pts0[l_rows]
        lz = l_pts[:, 2]
        bf = in_soft[l_rows]
        ff = in_free[l_rows]
        j1_z = float(segs[ch_names[1]][0][2])  # elbow=0.125, knee=0.072
        j2_z = float(segs[ch_names[2]][0][2])  # wrist=0.038, ankle=0.030
        u_j1 = smoothstep(j1_z - 0.052, j1_z + 0.058, lz)
        u_j2 = smoothstep(max(0.008, j2_z - 0.020), j2_z + 0.042, lz)
        l_raw = np.zeros((len(l_rows), 3), dtype=np.float64)
        l_raw[:, 0] = u_j1
        l_raw[:, 1] = (1.0 - u_j1) * u_j2
        l_raw[:, 2] = 1.0 - u_j2
        l_raw /= np.maximum(l_raw.sum(axis=1, keepdims=True), 1e-8)

        # Smooth groin-only root_shift strictly ABOVE paw sole (lz > 0.052) inside |x| < 0.125
        inner_shift = smoothstep(0.135, 0.085, np.abs(l_pts[:, 0])) * smoothstep(0.052, 0.078, lz)
        upper_shift = smoothstep(0.085, 0.145, lz) * (1.0 - smoothstep(0.35, 0.85, bf))
        root_shift = np.maximum(inner_shift, upper_shift)
        l_raw[:, 0] = l_raw[:, 0] * (1.0 - root_shift) + root_shift
        l_raw[:, 1] *= (1.0 - root_shift)
        l_raw[:, 2] *= (1.0 - root_shift)

        s_free = smoothstep(0.145, 0.075, lz)
        z_fade = smoothstep(0.245, 0.145, lz)
        leg_blend = np.clip(s_free * ff + (1.0 - s_free) * (z_fade * bf), 0.0, 1.0)
        gr = idx0[l_rows]
        W[gr] *= 1.0 - leg_blend[:, None]
        for k, bn in enumerate(ch_names):
            W[gr, b_idx[bn]] += leg_blend * l_raw[:, k]

    W /= np.maximum(W.sum(axis=1, keepdims=True), 1e-8)

    # Smooth ALL columns together per row: 9 passes below z=0.22 + 48 passes on upper crown z > 0.22
    is_comp0 = np.zeros(n_verts, dtype=bool)
    is_comp0[idx0] = True
    _, u_inv, u_cnt = np.unique(np.rint(co * 20000.0).astype(np.int64), axis=0, return_inverse=True, return_counts=True)
    n_uniq = len(u_cnt)
    W_u = np.zeros((n_uniq, n_bones), dtype=np.float64)
    np.add.at(W_u, u_inv, W)
    W_u /= np.maximum(W_u.sum(axis=1, keepdims=True), 1e-8)
    co_u = np.zeros((n_uniq, 3), dtype=np.float64)
    np.add.at(co_u, u_inv, co)
    co_u /= u_cnt[:, None]
    u_c0 = np.zeros(n_uniq, dtype=bool)
    u_c0[u_inv[idx0]] = True

    ue_a = u_inv[edges_arr[:, 0]]
    ue_b = u_inv[edges_arr[:, 1]]
    keep_ue = u_c0[ue_a] & u_c0[ue_b] & (ue_a != ue_b)
    ue_a, ue_b = ue_a[keep_ue], ue_b[keep_ue]
    ue_len = np.linalg.norm(co_u[ue_a] - co_u[ue_b], axis=1)
    ue_w = 1.0 / np.maximum(ue_len, 0.001)

    u_sole = co_u[:, 2] < 0.025
    u_tube = (np.abs(co_u[:, 0]) > 0.145) & (co_u[:, 2] < 0.135) & (co_u[:, 1] > -0.11)
    u_up = co_u[:, 2] > 0.215
    u_deg = np.zeros(n_uniq, dtype=np.float64)
    np.add.at(u_deg, ue_a, ue_w)
    np.add.at(u_deg, ue_b, ue_w)
    inv_udeg = np.where(u_deg > 0.0, 1.0 / np.maximum(u_deg, 1e-8), 0.0)
    for p_idx in range(52):
        acc = np.zeros_like(W_u)
        np.add.at(acc, ue_a, ue_w[:, None] * W_u[ue_b])
        np.add.at(acc, ue_b, ue_w[:, None] * W_u[ue_a])
        active = u_c0 & (~u_sole) & ((p_idx < 9) | ((~u_tube) & u_up))
        W_u = np.where(active[:, None], 0.50 * W_u + 0.50 * (acc * inv_udeg[:, None]), W_u)
        W_u /= np.maximum(W_u.sum(axis=1, keepdims=True), 1e-8)
    W[idx0] = W_u[u_inv[idx0]]

    def trim_top4_parent(W_in):
        Wm = W_in.copy()
        Wm[Wm < 0.004] = 0.0
        par_map = {b.name: (b.parent.name if b.parent and b.parent.name in b_idx else "Spine") for b in deform_bones}
        # Strict DAG toward Spine (never cycles!): Chest->Spine, Hips->Spine, Spine->Spine (zeros Spine if smallest)
        par_map["Hips"] = "Spine"
        par_map["Spine"] = "Spine"
        for i in range(len(Wm)):
            nz = np.flatnonzero(Wm[i] > 0.0)
            for _ in range(len(b_names)):
                if len(nz) <= 4:
                    break
                j_min = int(nz[np.argmin(Wm[i, nz])])
                p_i = b_idx[par_map[b_names[j_min]]]
                if p_i != j_min:
                    Wm[i, p_i] += Wm[i, j_min]
                Wm[i, j_min] = 0.0
                nz = np.flatnonzero(Wm[i] > 0.0)
        Wm /= np.maximum(Wm.sum(axis=1, keepdims=True), 1e-8)
        return Wm

    W = trim_top4_parent(W)

    def apply_weights(Wm):
        body.vertex_groups.clear()
        for bn in b_names:
            body.vertex_groups.new(name=bn)
        vgs_loc = [body.vertex_groups[bn] for bn in b_names]
        for i in range(n_verts):
            for bi in np.flatnonzero(Wm[i] > 1e-4):
                vgs_loc[bi].add([i], float(Wm[i, bi]), "REPLACE")

    apply_weights(W)
    print(f"RESKINNED P03_acorn: {n_verts} verts, {len(comps)} comps, {len(arm_data.bones)} bones", flush=True)

    # ---------- 3. Author All 9 Clips Matching Old P03_acorn.fbx Ranges ----------
    # Old P03_acorn.fbx take names & frame ranges at 24fps:
    # attack(1..30), eat(1..54), faint(1..32), happy(1..30), hit(1..15), idle(1..97), run(1..16), sleep(1..87), walk(1..25)
    arm.animation_data_create()
    dg = bpy.context.evaluated_depsgraph_get()
    bone_m_inv = {b.name: b.matrix_local.to_3x3().normalized().inverted() for b in arm_data.bones}
    bone_m = {b.name: b.matrix_local.to_3x3().normalized() for b in arm_data.bones}

    S = math.sin
    C = math.cos
    WORLD_SIDE = Vector((1.0, 0.0, 0.0))   # +X = Right, +deg rotates +Y toward +Z? Wait: +X axis RHR: +deg rotates +Y -> +Z (head pitches up/back, leg pointing -Z pitches toward -Y backward? Wait: check!)
    # Let's double-check RHR around +X=(1,0,0):
    # Cross product X x Y = Z, X x Z = -Y, X x (-Z) = +Y!
    # Therefore for a leg pointing -Z (down): +deg around +X rotates -Z toward +Y (FORWARD)!
    # For Spine/Chest/Head pointing +Z (up): +deg around +X rotates +Z toward -Y (BACKWARD)! -deg pitches +Z toward +Y (FORWARD/DOWN)!
    # For Tail pointing -Y (back): +deg around +X rotates -Y toward -Z (DOWN); -deg pitches tail UP toward +Z!
    WORLD_FWD = Vector((0.0, 1.0, 0.0))
    WORLD_UP = Vector((0.0, 0.0, 1.0))

    class Pose:
        def __init__(self):
            self.rot = {}
            self.scale = {}
            self.loc = Vector((0.0, 0.0, 0.0))

        def add(self, bn, world_axis, deg):
            if bn not in bone_m_inv or abs(deg) < 1e-5:
                return self
            ax_loc = (bone_m_inv[bn] @ world_axis).normalized()
            q = Quaternion(ax_loc, math.radians(deg))
            prev = self.rot.get(bn)
            self.rot[bn] = q @ prev if prev is not None else q
            return self

        def set_world_scale(self, bn, sx, sy, sz):
            R = bone_m[bn]
            D = R.inverted() @ Matrix.Diagonal((sx, sy, sz)) @ R
            self.scale[bn] = Vector((abs(D[0][0]), abs(D[1][1]), abs(D[2][2])))
            return self

    def bend_leg(p, ch, d0, d1, d2=0.0):
        p.add(ch[0], WORLD_SIDE, d0)
        p.add(ch[1], WORLD_SIDE, d1)
        p.add(ch[2], WORLD_SIDE, d2)

    FL = ("UpperArm.L", "LowerArm.L", "Hand.L")
    FR = ("UpperArm.R", "LowerArm.R", "Hand.R")
    BL = ("Thigh.L", "Shin.L", "Foot.L")
    BR = ("Thigh.R", "Shin.R", "Foot.R")

    def set_all_legs(p, f0, f1, f2, b0, b1, b2):
        bend_leg(p, FL, f0, f1, f2)
        bend_leg(p, FR, f0, f1, f2)
        bend_leg(p, BL, b0, b1, b2)
        bend_leg(p, BR, b0, b1, b2)

    def write_action(name, f_start, f_end, eval_fn, loop=True, clamp_ground=False, clamp_margin=0.002):
        act = bpy.data.actions.new(name=name)
        act.use_fake_user = True
        arm.animation_data.action = act
        fnums = list(range(f_start, f_end + 1))
        nf = len(fnums)
        rot_buf = {b.name: np.empty((nf, 4), dtype=np.float32) for b in arm_data.bones}
        loc_root = np.empty((nf, 3), dtype=np.float32)
        sca_root = np.ones((nf, 3), dtype=np.float32)
        has_scale = False
        prev_q = {}

        for fi, f in enumerate(fnums):
            t = (fi / max(nf - 1, 1)) if loop else (fi / max(nf - 1, 1))
            if loop:
                t = (fi % max(nf - 1, 1)) / max(nf - 1, 1)
            pose = eval_fn(t, fi)
            if pose.scale:
                has_scale = True
            for b in arm_data.bones:
                bn = b.name
                q = pose.rot.get(bn, Quaternion((1.0, 0.0, 0.0, 0.0)))
                if bn in prev_q and q.dot(prev_q[bn]) < 0.0:
                    q = -q
                prev_q[bn] = q
                rot_buf[bn][fi] = (q.w, q.x, q.y, q.z)
                arm.pose.bones[bn].rotation_mode = "QUATERNION"
                arm.pose.bones[bn].rotation_quaternion = q
                arm.pose.bones[bn].scale = pose.scale.get(bn, Vector((1.0, 1.0, 1.0)))
            loc_r = bone_m_inv["Root"] @ pose.loc
            arm.pose.bones["Root"].location = loc_r
            sca_root[fi] = tuple(pose.scale.get("Root", Vector((1.0, 1.0, 1.0))))
            if clamp_ground:
                bpy.context.view_layer.update()
                dg.update()
                ev = body.evaluated_get(dg)
                me_e = ev.to_mesh()
                zs = np.empty(len(me_e.vertices) * 3, dtype=np.float32)
                me_e.vertices.foreach_get("co", zs)
                min_z = float(zs[2::3].min())
                ev.to_mesh_clear()
                if clamp_ground == "always" or min_z < ground + clamp_margin * H:
                    dz = (ground + clamp_margin * H) - min_z
                    loc_r = loc_r + (bone_m_inv["Root"] @ Vector((0.0, 0.0, dz)))
            loc_root[fi] = (loc_r.x, loc_r.y, loc_r.z)

        f_arr = np.asarray(fnums, dtype=np.float32)

        def add_fc(dp, idx, vals):
            fc = act.fcurves.new(data_path=dp, index=idx)
            fc.keyframe_points.add(nf)
            c_arr = np.empty(nf * 2, dtype=np.float32)
            c_arr[0::2] = f_arr
            c_arr[1::2] = np.asarray(vals, dtype=np.float32)
            fc.keyframe_points.foreach_set("co", c_arr)
            for kp in fc.keyframe_points:
                kp.interpolation = "LINEAR"
            fc.update()

        for bn, arr in rot_buf.items():
            dp = f'pose.bones["{bn}"].rotation_quaternion'
            for idx in range(4):
                add_fc(dp, idx, arr[:, idx])
        for idx in range(3):
            add_fc('pose.bones["Root"].location', idx, loc_root[:, idx])
        if has_scale:
            for idx in range(3):
                add_fc('pose.bones["Root"].scale', idx, sca_root[:, idx])
        return act

    def pulse(t, center, width):
        d = (t - center + 0.5) % 1.0 - 0.5
        return math.exp(-(d / width) ** 2)

    # 1) idle (1..97 = 4.0s loop)
    def eval_idle(t, _):
        br = S(TAU * t * 2.0)
        look = pulse(t, 0.30, 0.11) - 0.7 * pulse(t, 0.74, 0.10)
        p = Pose()
        p.add("Spine", WORLD_SIDE, -1.2 * br).add("Chest", WORLD_SIDE, -1.5 * br)
        p.add("Head", WORLD_SIDE, -2.5 * br).add("Head", WORLD_UP, 6.5 * look).add("Head", WORLD_FWD, 4.0 * look)
        p.add("Tail1", WORLD_UP, 4.0 * S(TAU * t * 2.0)).add("Tail2", WORLD_UP, 8.0 * S(TAU * t * 2.0 - 0.5)).add("Tail3", WORLD_UP, 10.0 * S(TAU * t * 2.0 - 1.0))
        fl_t = pulse(t, 0.22, 0.035)
        fr_t = pulse(t, 0.68, 0.035)
        p.add("Ear1.L", WORLD_FWD, -6.0 * fl_t).add("Ear2.L", WORLD_FWD, -8.0 * fl_t)
        p.add("Ear1.R", WORLD_FWD, +6.0 * fr_t).add("Ear2.R", WORLD_FWD, +8.0 * fr_t)
        return p

    # 2) walk (1..25 = 1.0s loop at 24fps): counter-flex paw upward during swing so toes never drag, ground >= 0.95 H/s
    def eval_walk(t, _):
        p = Pose()
        p.loc = Vector((0.006 * S(TAU * t) * H, 0.0, 0.004 * H))
        p.add("Spine", WORLD_UP, 3.0 * S(TAU * t)).add("Chest", WORLD_UP, 2.5 * C(TAU * t))
        p.add("Head", WORLD_SIDE, -2.0 * C(TAU * t * 2.0)).add("Head", WORLD_UP, -2.0 * S(TAU * t))
        p.add("Tail1", WORLD_UP, 5.0 * S(TAU * t)).add("Tail2", WORLD_UP, 8.0 * S(TAU * t - 0.5)).add("Tail3", WORLD_UP, 10.0 * S(TAU * t - 1.0))
        for is_f, is_l, ch in ((True, True, FL), (True, False, FR), (False, True, BL), (False, False, BR)):
            ph_off = (0.00 if is_l else 0.50) if is_f else (0.75 if is_l else 0.25)
            ph = (t - ph_off) % 1.0
            if ph < 0.67:
                u = ph / 0.67
                sw = -50.0 + 100.0 * (u * u * (3.0 - 2.0 * u))
                lift = math.sin(math.pi * u) ** 0.50
                if is_f:
                    bend_leg(p, ch, +sw + 42.0 * lift, -88.0 * lift, +46.0 * lift)
                else:
                    bend_leg(p, ch, +sw + 44.0 * lift, -92.0 * lift, +44.0 * lift)
            else:
                u = (ph - 0.67) / 0.33
                sw = +50.0 - 100.0 * u
                mid_bell = math.sin(math.pi * u)
                d_knee = -14.0 * mid_bell
                d_paw = -16.0 + 22.0 * mid_bell
                bend_leg(p, ch, sw, d_knee, d_paw)
        return p

    # 3) run (1..16 = 0.625s loop at 24fps): bouncy bounding gallop, all 4 paws lift >= 0.08H, ground >= 5.2 H/s
    def eval_run(t, _):
        p = Pose()
        air1 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.14) / 0.32))) if 0.14 <= t <= 0.46 else 0.0
        air2 = math.sin(math.pi * max(0.0, min(1.0, (t - 0.60) / 0.40))) if t >= 0.60 else 0.0
        air = max(0.85 * air1, air2)
        compress = math.exp(-((t - 0.05) / 0.07) ** 2) + 0.8 * math.exp(-((t - 0.51) / 0.07) ** 2)
        if 0.00 <= t <= 0.14:
            surge = 0.084 * (1.0 - 2.0 * (t / 0.14))
        elif 0.14 < t < 0.46:
            surge = -0.084 + 0.168 * ((t - 0.14) / 0.32)
        elif 0.46 <= t <= 0.60:
            surge = 0.084 * (1.0 - 2.0 * ((t - 0.46) / 0.14))
        else:
            surge = -0.084 + 0.168 * ((t - 0.60) / 0.40)
        p.loc = Vector((0.0, surge * H, (0.004 + 0.125 * air - 0.004 * compress) * H))
        sp_ext = 3.5 * air2 - 2.5 * compress
        p.add("Spine", WORLD_SIDE, sp_ext * 0.5).add("Chest", WORLD_SIDE, sp_ext * 0.6)
        p.add("Head", WORLD_SIDE, -3.5 * C(TAU * (t - 0.18)))
        p.add("Tail1", WORLD_SIDE, -8.0 * air).add("Tail2", WORLD_UP, 8.0 * S(TAU * t)).add("Tail3", WORLD_UP, 10.0 * S(TAU * t - 0.5))
        p.add("Ear1.L", WORLD_SIDE, 5.0 * S(TAU * (t - 0.15))).add("Ear1.R", WORLD_SIDE, 5.0 * S(TAU * (t - 0.15)))

        def pair_sw(tu, sa, sb):
            span = sb - sa
            d = (tu - sa) % 1.0
            if d <= span:
                u = d / span
                return +42.0 - 84.0 * u, 0.0
            u = (d - span) / (1.0 - span)
            return -42.0 + 84.0 * (u * u * (3.0 - 2.0 * u)), math.sin(math.pi * u) ** 0.5

        sw_f, lift_f = pair_sw(t, 0.00, 0.14)
        sw_b, lift_b = pair_sw(t, 0.46, 0.60)
        for ch in (FL, FR):
            bend_leg(p, ch, +sw_f + 36.0 * lift_f, -0.10 * sw_f - 78.0 * lift_f, -12.0 * (1.0 - lift_f) + 40.0 * lift_f)
        for ch in (BL, BR):
            bend_leg(p, ch, +sw_b + 36.0 * lift_b, -0.10 * sw_b - 74.0 * lift_b, -10.0 * (1.0 - lift_b) + 38.0 * lift_b)
        return p

    # 4) happy (1..30): two cheerful hops + tail wag
    def eval_happy(t, _):
        u = math.sin(math.pi * (t / 0.44)) if t < 0.44 else (0.85 * math.sin(math.pi * ((t - 0.44) / 0.44)) if t < 0.88 else 0.0)
        crouch = max(0.0, -math.sin(TAU * t * 2.0)) * 0.005 * (1.0 - u)
        ct = crouch / 0.005 if crouch > 0 else 0.0
        p = Pose()
        p.loc = Vector((0.0, 0.0, (0.155 * u - crouch) * H))
        set_all_legs(p, +12.0 * u + 16.0 * ct, -20.0 * u - 30.0 * ct, +10.0 * ct,
                     +12.0 * u + 16.0 * ct, -20.0 * u - 30.0 * ct, +10.0 * ct)
        p.add("Head", WORLD_SIDE, +5.0 * u - 3.0 * ct).add("Head", WORLD_UP, 8.0 * S(TAU * t * 2.0))
        p.add("Tail1", WORLD_UP, 12.0 * S(TAU * t * 4.0)).add("Tail2", WORLD_UP, 14.0 * S(TAU * t * 4.0 - 0.4)).add("Tail3", WORLD_UP, 16.0 * S(TAU * t * 4.0 - 0.8))
        p.add("Ear1.L", WORLD_FWD, -8.0 * u).add("Ear1.R", WORLD_FWD, +8.0 * u)
        return p

    # 5) attack (1..30): coil -> forward headbutt lunge -> recover
    def eval_attack(t, _):
        p = Pose()
        if t < 0.30:
            u = math.sin(math.pi * 0.5 * (t / 0.30))
            p.loc = Vector((0.0, -0.025 * u * H, -0.004 * u * H))
            set_all_legs(p, +20.0 * u, -36.0 * u, +16.0 * u, +18.0 * u, -32.0 * u, +14.0 * u)
            p.add("Chest", WORLD_SIDE, +5.0 * u).add("Head", WORLD_SIDE, +10.0 * u)
        elif t < 0.60:
            u = math.sin(math.pi * ((t - 0.30) / 0.30))
            p.loc = Vector((0.0, 0.14 * u * H, 0.11 * u * H))
            set_all_legs(p, +14.0 * u, -16.0 * u, 0.0, -16.0 * u, -14.0 * u, 0.0)
            p.add("Spine", WORLD_SIDE, -4.0 * u).add("Chest", WORLD_SIDE, -7.0 * u).add("Head", WORLD_SIDE, -14.0 * u)
        else:
            u = 1.0 - (t - 0.60) / 0.40
            p.loc = Vector((0.0, 0.0, -0.002 * u * H))
            set_all_legs(p, +10.0 * u, -18.0 * u, +8.0 * u, +8.0 * u, -16.0 * u, +8.0 * u)
            p.add("Head", WORLD_SIDE, -5.0 * u)
        return p

    # 6) hit (1..15): knockback recoil
    def eval_hit(t, _):
        env = math.sin(math.pi * min(1.0, t / 0.35)) if t < 0.35 else math.sin(math.pi * 0.5 * (1.0 - (t - 0.35) / 0.65))
        shudder = math.sin(TAU * t * 3.0) * max(0.0, 1.0 - t)
        p = Pose()
        p.loc = Vector((0.0, -0.025 * env * H, 0.004 * env * H))
        set_all_legs(p, +12.0 * env, -20.0 * env, +8.0 * env, +10.0 * env, -18.0 * env, +8.0 * env)
        p.add("Chest", WORLD_SIDE, +5.0 * env).add("Head", WORLD_SIDE, +14.0 * env + 4.0 * shudder).add("Head", WORLD_UP, 7.0 * shudder)
        p.add("Ear1.L", WORLD_SIDE, 8.0 * env).add("Ear1.R", WORLD_SIDE, 8.0 * env)
        return p

    # 7) faint (1..32): crouch -> roll onto side, flush on floor
    def eval_faint(t, _):
        p = Pose()
        if t < 0.30:
            u = math.sin(math.pi * 0.5 * (t / 0.30))
            p.loc = Vector((0.0, 0.0, -0.003 * u * H))
            set_all_legs(p, +20.0 * u, -34.0 * u, +14.0 * u, +18.0 * u, -30.0 * u, +12.0 * u)
            p.add("Head", WORLD_SIDE, +6.0 * u)
        else:
            u = min(1.0, (t - 0.30) / 0.58)
            e = u * u * (3.0 - 2.0 * u)
            bounce = 0.010 * math.sin(math.pi * max(0.0, min(1.0, (t - 0.78) / 0.16))) if 0.78 <= t <= 0.94 else 0.0
            p.add("Root", WORLD_FWD, 84.0 * e)
            p.loc = Vector((0.0, 0.0, (0.40 * e + bounce) * H))
            set_all_legs(p, +20.0 + 16.0 * e, -34.0 - 14.0 * e, +14.0, +18.0 + 12.0 * e, -30.0 - 12.0 * e, +12.0)
            p.add("Head", WORLD_SIDE, 6.0 * (1.0 - e) - 10.0 * e)
        return p

    # 8) eat (1..54 loop): balanced front crouch + shared Spine/Chest/Head pitch -> nose <= 0.22H, 颈 loss <= 14%
    def eval_eat(t, _):
        nibble = max(0.0, S(TAU * t * 4.0))
        p = Pose()
        p.loc = Vector((0.0, 0.0, -0.075 * H))
        set_all_legs(p, +46.0, -76.0, +30.0, +20.0, -34.0, +14.0)
        p.add("Spine", WORLD_SIDE, -14.0)
        p.add("Chest", WORLD_SIDE, -20.0 - 1.5 * nibble)
        p.add("Head", WORLD_SIDE, -28.0 - 3.5 * nibble).add("Head", WORLD_FWD, 2.5 * S(TAU * t * 2.0))
        p.add("Tail1", WORLD_UP, 6.0 * S(TAU * t * 2.0)).add("Tail2", WORLD_UP, 8.0 * S(TAU * t * 2.0))
        return p

    # 9) sleep (1..87 loop): curled low acorn ball (top <= 0.68H, zero collapsed edges!)
    def eval_sleep(t, _):
        br = S(TAU * t)
        p = Pose()
        p.set_world_scale("Root", 1.07 + 0.010 * br, 1.07 + 0.010 * br, 0.75 + 0.012 * br)
        p.loc = Vector((0.0, 0.0, -0.105 * H))
        set_all_legs(p, +44.0, -64.0, +20.0, +38.0, -56.0, +18.0)
        p.add("Spine", WORLD_SIDE, -14.0 + 1.0 * br)
        p.add("Chest", WORLD_SIDE, -14.0 + 1.5 * br)
        p.add("Head", WORLD_SIDE, -18.0 + 1.5 * br)
        p.add("Tail1", WORLD_SIDE, -8.0).add("Tail2", WORLD_SIDE, -10.0)
        p.add("Ear1.L", WORLD_SIDE, 6.0).add("Ear1.R", WORLD_SIDE, 6.0)
        return p

    write_action("idle", 1, 97, eval_idle, loop=True, clamp_ground="if_below")
    write_action("walk", 1, 25, eval_walk, loop=True, clamp_ground="if_below", clamp_margin=0.001)
    write_action("run", 1, 16, eval_run, loop=True, clamp_ground="if_below", clamp_margin=0.002)
    write_action("happy", 1, 30, eval_happy, loop=False, clamp_ground="if_below", clamp_margin=0.002)
    write_action("attack", 1, 30, eval_attack, loop=False, clamp_ground="if_below", clamp_margin=0.002)
    write_action("hit", 1, 15, eval_hit, loop=False, clamp_ground="if_below", clamp_margin=0.002)
    write_action("faint", 1, 32, eval_faint, loop=False, clamp_ground="if_below", clamp_margin=0.002)
    write_action("eat", 1, 54, eval_eat, loop=True, clamp_ground="always", clamp_margin=0.002)
    write_action("sleep", 1, 87, eval_sleep, loop=True, clamp_ground="always", clamp_margin=0.002)

    # ---------- 3b. Strain-Targeted Edge Relaxation across Sampled Peak Keyframes (~25 frames, fast <2s) ----------
    rest_invs = [b.matrix_local.inverted() for b in deform_bones]
    sample_mats = []
    for cname in ("walk", "run", "eat", "sleep", "faint", "attack"):
        act = bpy.data.actions[cname]
        arm.animation_data.action = act
        f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
        step_s = max(1, (f1 - f0) // 4)
        for fr in range(f0, f1 + 1, step_s):
            sc.frame_set(fr)
            bpy.context.view_layer.update()
            M_f = np.array([list(arm.pose.bones[bn].matrix @ rest_invs[bi]) for bi, bn in enumerate(b_names)], dtype=np.float32)
            sample_mats.append(M_f[:, :3, :])  # (nb, 3, 4)
    sample_mats = np.asarray(sample_mats, dtype=np.float32)

    co_hT = np.concatenate([co_u.astype(np.float32), np.ones((n_uniq, 1), dtype=np.float32)], axis=1).T  # (4, n_uniq)
    l0_ue = np.linalg.norm(co_u[ue_a] - co_u[ue_b], axis=1)
    ok_ue = l0_ue > 1e-4

    # Pass 0 identifies strained edges once; subsequent passes evaluate ONLY active edges (<5% of mesh -> <1s total!)
    W_rel = W_u.copy()
    sub_edges = np.arange(len(ue_a))
    for _pass in range(18):
        W_32 = W_rel.astype(np.float32)
        if _pass == 0:
            sub_verts = np.arange(n_uniq)
            ea_s, eb_s, l0_s, ok_s = ue_a, ue_b, l0_ue, ok_ue
        else:
            strained = np.flatnonzero(worst_r > 1.32)
            if not len(strained):
                break
            sub_verts = np.unique(np.concatenate([ue_a[strained], ue_b[strained]]))
            # Include 1-ring around strained verts so smoothing doesn't push gradient one hop over
            ring_mask = np.isin(ue_a, sub_verts) | np.isin(ue_b, sub_verts)
            sub_edges = np.flatnonzero(ring_mask)
            sub_verts = np.unique(np.concatenate([ue_a[sub_edges], ue_b[sub_edges]]))
            inv_sv = np.empty(n_uniq, dtype=np.int64)
            inv_sv[sub_verts] = np.arange(len(sub_verts))
            ea_s, eb_s = inv_sv[ue_a[sub_edges]], inv_sv[ue_b[sub_edges]]
            l0_s, ok_s = l0_ue[sub_edges], ok_ue[sub_edges]

        co_subT = co_hT[:, sub_verts]
        W_sub32 = W_32[sub_verts]
        worst_sub = np.ones(len(sub_edges), dtype=np.float64)
        for M_f in sample_mats:
            bpos = (M_f @ co_subT).transpose(2, 0, 1)  # (sv, nb, 3)
            pts_f = np.sum(W_sub32[:, :, None] * bpos, axis=1)
            ln = np.linalg.norm(pts_f[ea_s] - pts_f[eb_s], axis=1)
            r = np.where(ok_s, ln / np.maximum(l0_s, 1e-8), 1.0)
            worst_sub = np.maximum(worst_sub, r)
        if _pass == 0:
            worst_r = worst_sub
        else:
            worst_r[:] = 1.0
            worst_r[sub_edges] = worst_sub

        excess = np.maximum(0.0, worst_r - 1.44)
        if float(excess.max()) < 0.02:
            break
        ew_s = np.clip(excess * 1.4, 0.0, 0.5)
        d_w = np.zeros_like(W_rel)
        w_sum = np.zeros(n_uniq, dtype=np.float64)
        np.add.at(d_w, ue_a, ew_s[:, None] * (W_rel[ue_b] - W_rel[ue_a]))
        np.add.at(d_w, ue_b, ew_s[:, None] * (W_rel[ue_a] - W_rel[ue_b]))
        np.add.at(w_sum, ue_a, ew_s)
        np.add.at(w_sum, ue_b, ew_s)
        step_a = np.where(u_c0 & (~u_sole) & (w_sum > 0.0), 0.48 / np.maximum(w_sum, 1.0), 0.0)
        W_rel = np.clip(W_rel + step_a[:, None] * d_w, 0.0, None)
        W_rel /= np.maximum(W_rel.sum(axis=1, keepdims=True), 1e-8)

    W[idx0] = W_rel[u_inv[idx0]]
    W = trim_top4_parent(W)
    apply_weights(W)
    print(f"RELAXED P03_acorn weights: max_sampled_stretch={worst_r.max():.2f}", flush=True)

    # ---------- 4. Export deform_test.npz for section loss & flatness checks ----------
    arm.animation_data.action = None
    for p_b in arm.pose.bones:
        p_b.matrix_basis = Matrix.Identity(4)
    bpy.context.view_layer.update()

    def eval_pts():
        bpy.context.view_layer.update()
        dg.update()
        ev = body.evaluated_get(dg)
        me_e = ev.to_mesh()
        arr = np.empty(len(me_e.vertices) * 3, dtype=np.float32)
        me_e.vertices.foreach_get("co", arr)
        ev.to_mesh_clear()
        return arr.reshape(-1, 3).astype(np.float32)

    v_rest = eval_pts()
    me.calc_loop_triangles()
    faces_tri = np.array([tuple(t.vertices) for t in me.loop_triangles], dtype=np.int32)
    uv_tri = np.array([u.uv[:] for u in me.uv_layers.active.data], dtype=np.float32)[
        np.array([tuple(t.loops) for t in me.loop_triangles])
    ]
    all_names = [b.name for b in arm_data.bones]
    parent_arr = np.array([all_names.index(b.parent.name) if b.parent else -1 for b in arm_data.bones], dtype=np.int32)
    head_arr = np.array([b.head_local[:] for b in arm_data.bones], dtype=np.float32)
    tail_arr = np.array([b.tail_local[:] for b in arm_data.bones], dtype=np.float32)
    w_all = np.zeros((len(v_rest), len(all_names)), dtype=np.float32)
    lut_all = {n: i for i, n in enumerate(all_names)}
    for bi, bn in enumerate(b_names):
        w_all[:, lut_all[bn]] = W[:, bi]

    # Sample eat (min nose), sleep (min top), plus constructed leg-bend/sit pose (60..90 deg knee/hip/elbow bends)
    def sample_clip_best(aname, mode):
        act = bpy.data.actions[aname]
        arm.animation_data.action = act
        f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
        best_s, best_p, best_f = 1e9, None, f0
        nose_idx = np.where(v_rest[:, 2] > 0.45 * H)[0]
        nose_idx = nose_idx[np.argsort(-v_rest[nose_idx, 1])[:40]]
        for fr in range(f0, f1 + 1):
            sc.frame_set(fr)
            p_f = eval_pts()
            val = float(p_f[nose_idx, 2].mean()) if mode == "nose" else float(np.percentile(p_f[:, 2], 90))
            if val < best_s:
                best_s, best_p, best_f = val, p_f, fr
        return best_p, best_f

    p_eat, f_eat = sample_clip_best("eat", "nose")
    p_sleep, f_sleep = sample_clip_best("sleep", "top")

    # Constructed deep leg-bend ("sit") pose to test all 4 limb joint cross-sections rigorously
    arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    p_sit_pose = Pose()
    p_sit_pose.add("Spine", WORLD_SIDE, -8.0).add("Chest", WORLD_SIDE, -6.0)
    set_all_legs(p_sit_pose, +26.0, -42.0, +16.0, +30.0, -45.0, +15.0)
    for bn, q in p_sit_pose.rot.items():
        arm.pose.bones[bn].rotation_quaternion = q
    p_sit = eval_pts()

    for pb in arm.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)

    # Measure side depth/width ratios for report
    flatness = {
        "overall_body": {
            "width_X": round(float(v_rest[:, 0].max() - v_rest[:, 0].min()), 4),
            "depth_Y": round(float(v_rest[:, 1].max() - v_rest[:, 1].min()), 4),
            "height_Z": round(float(v_rest[:, 2].max() - v_rest[:, 2].min()), 4),
            "ratio_D_over_W": round(float((v_rest[:, 1].max() - v_rest[:, 1].min()) / max(v_rest[:, 0].max() - v_rest[:, 0].min(), 1e-6)), 4),
            "side_D_over_H": round(float((v_rest[:, 1].max() - v_rest[:, 1].min()) / max(v_rest[:, 2].max() - v_rest[:, 2].min(), 1e-6)), 4),
        }
    }
    for label, z0, z1 in [("lower_body_legs", 0.08, 0.24), ("mid_shell", 0.25, 0.55), ("head_crown", 0.45, 0.78)]:
        sub = v_rest[(v_rest[:, 2] >= z0) & (v_rest[:, 2] <= z1)]
        w_s = float(np.percentile(sub[:, 0], 98) - np.percentile(sub[:, 0], 2))
        d_s = float(np.percentile(sub[:, 1], 98) - np.percentile(sub[:, 1], 2))
        flatness[label] = {"width_X": round(w_s, 4), "depth_Y": round(d_s, 4), "ratio_D_over_W": round(d_s / max(w_s, 1e-6), 4)}

    npz_path = os.path.join(out_dir, "P03_acorn_deform_test.npz")
    np.savez(
        npz_path,
        v=v_rest, edges=edges_arr.astype(np.int32), faces=faces_tri, uv=uv_tri,
        names=all_names, w=w_all, head=head_arr, tail=tail_arr, parent=parent_arr,
        sit=p_sit, eat=p_eat, prone=p_sleep,
        front=1,
    )

    # ---------- 5. Export Texture + FBX ----------
    src_tex = find_input_texture(in_fbx)
    tex_dest = os.path.join(tex_dir, "P03_acorn_0.jpg")
    if src_tex and os.path.isfile(src_tex):
        shutil.copyfile(src_tex, tex_dest)
        for img in bpy.data.images:
            if img.source == "FILE":
                img.filepath = tex_dest
                img.reload()

    arm.animation_data.action = bpy.data.actions["idle"]
    sc.frame_set(1)
    for o in bpy.data.objects:
        o.select_set(o in (arm, body))
    bpy.context.view_layer.objects.active = arm

    bpy.ops.export_scene.fbx(
        filepath=out_fbx,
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

    meta = {
        "name": "P03_acorn",
        "H": round(H, 5),
        "zmin": round(ground, 5),
        "verts": n_verts,
        "faces": len(me.polygons),
        "bones": len(arm_data.bones),
        "flatness": flatness,
        "eat_best_f": f_eat,
        "sleep_best_f": f_sleep,
        "actions": {a.name: [int(a.frame_range[0]), int(a.frame_range[1])] for a in bpy.data.actions},
        "texture": tex_dest,
    }
    with open(os.path.join(out_dir, "P03_acorn_rig_meta.json"), "w", encoding="utf-8") as fh:
        json.dump(meta, fh, ensure_ascii=False, indent=2)
    print("EXPORTED P03_acorn:", out_fbx, flush=True)


if __name__ == "__main__":
    main()
