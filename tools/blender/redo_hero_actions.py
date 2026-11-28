"""Redo the 6 hero labor animations in H01_hero.fbx using smooth procedural FK/IK from idle base pose,
preserving all other 15+ clips and exact 63-byte FBX Take names for Unity.

Usage:
  blender -b --factory-startup -P redo_hero_actions.py -- <backup.fbx> <out.fbx>
"""
import bpy, sys, os, math
import numpy as np
from mathutils import Vector, Quaternion, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
SRC, OUT = argv[0], argv[1]

HERO_H_UNITY = 1.35
FPS = 24.0

# Map Blender-truncated action short names back to exact 63-byte FBX Take names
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

def smoothstep(t):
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
                w = smoothstep(u)
            return lerp(v0, v1, w)
    return kfs[-1][1]

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
for name in ("Camera", "Cube", "Light"):
    o = bpy.data.objects.get(name)
    if o:
        bpy.data.objects.remove(o, do_unlink=True)

arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
hero = next(o for o in bpy.data.objects if o.type == "MESH")
arm.animation_data_create()
sc = bpy.context.scene
sc.render.fps = int(FPS)
sc.render.fps_base = 1.0
dg = bpy.context.evaluated_depsgraph_get()

for act in list(bpy.data.actions):
    short = act.name.split("|")[-1]
    short = RESTORE_TAKE_NAMES.get(short, short)
    act.name = short
    act.use_fake_user = True

idle_act = bpy.data.actions["idle.001"]
arm.animation_data.action = idle_act
sc.frame_set(1)
dg.update()

ev = hero.evaluated_get(dg); me = ev.to_mesh()
co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
mw = np.array(hero.matrix_world, np.float32); co = co @ mw[:3, :3].T + mw[:3, 3]
ev.to_mesh_clear()
ground_b = float(co[:, 2].min())
H_b = float(co[:, 2].max() - ground_b)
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

# Measure tool specs matching PlayerMover.Hold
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

H_IDLE = IDLE_WORLD_POS["Right_Hand"]
F_HAND_LEN = (IDLE_WORLD_POS["Right_MiddleProximal"] - H_IDLE).length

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
    if d > max_d:
        d = max_d
    elif d < min_d:
        d = min_d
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
    for finger in ("Index", "Middle", "Ring", "Pinky"):
        rotate_bone_world_delta(f"Right_{finger}Proximal", Quaternion(axis_finger, curl * 1.15))
        rotate_bone_world_delta(f"Right_{finger}Intermediate", Quaternion(axis_finger, curl * 1.35))
        rotate_bone_world_delta(f"Right_{finger}Distal", Quaternion(axis_finger, curl * 1.10))
    rotate_bone_world_delta("Right_ThumbProximal", Quaternion(ac, curl * 0.55) @ Quaternion(palm, curl * 0.35))
    rotate_bone_world_delta("Right_ThumbIntermediate", Quaternion(ac, curl * 0.55))
    rotate_bone_world_delta("Right_ThumbDistal", Quaternion(ac, curl * 0.45))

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
    """Move Hips in exact Blender world space and solve both leg IKs keeping feet flat on ground."""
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

def write_clip(action_name, frame_start, frame_end, eval_fn, f_range_end=None, check_frame=None, check_tool=None):
    act = bpy.data.actions[action_name]
    act.fcurves.clear()
    arm.animation_data.action = act
    key_bones = [pb.name for pb in arm.pose.bones]
    max_f = f_range_end if f_range_end is not None else frame_end
    for f in range(1, max_f + 1):
        t_s = (f - 1) / FPS
        sc.frame_set(f)
        reset_to_idle()
        if frame_start <= f <= frame_end:
            eval_fn(t_s)
        for bn in key_bones:
            pb = arm.pose.bones[bn]
            pb.keyframe_insert("rotation_quaternion", frame=f)
            if bn == "Hips":
                pb.keyframe_insert("location", frame=f)
        if check_frame == f:
            if check_tool:
                tp = blender_to_m(measure_actual_tip(check_tool))
                hp = blender_to_m(pb_world_pos("Right_Hand"))
                print(f"CHECK {action_name[:12]} f={f}: tip={tuple(round(x,3) for x in tp)}m, hand={tuple(round(x,3) for x in hp)}m")
            else:
                mp = blender_to_m(pb_world_pos("Right_MiddleProximal"))
                hp = blender_to_m(pb_world_pos("Right_Hand"))
                print(f"CHECK {action_name[:12]} f={f}: mid={tuple(round(x,3) for x in mp)}m, hand={tuple(round(x,3) for x in hp)}m")
    for fc in act.fcurves:
        for kp in fc.keyframe_points:
            kp.interpolation = "LINEAR"
    print(f"BAKED {action_name}: frames 1..{max_f} (active {frame_start}..{frame_end})")


LF0 = IDLE_WORLD_POS["Left_Foot"].copy()
RF0 = IDLE_WORLD_POS["Right_Foot"].copy()

# ==============================================================================
# 1. axe_chop: from=0.35, hold=1.75, impact=1.10 (active t=0.35..2.10, impact=1.45s = f36)
# ==============================================================================
def eval_axe_chop(t):
    blend = smoothstep((t - 0.12) / 0.23) if t < 0.35 else (1.0 - smoothstep((t - 1.92) / 0.18) if t > 1.92 else 1.0)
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
    head_yaw = -yaw * 0.85
    head_pitch = -pitch * 0.55 + 0.05 * blend

    place_feet(Vector((-hips_right * M2B, -hips_fwd * M2B, -hips_down * M2B)), l_foot, r_foot,
               l_yaw=0.18 * blend, r_yaw=-0.25 * blend, hips_yaw=yaw * 0.35, hips_pitch=pitch * 0.25)
    set_torso(pitch_fwd=pitch * 0.75, roll_right=roll, yaw_left=yaw * 0.65, head_pitch=head_pitch, head_yaw=head_yaw)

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


# ==============================================================================
# 2. hoe_dig: from=1.35, hold=1.55, impact=1.20 (active t=1.35..2.90, impact=2.55s = f62)
# ==============================================================================
def eval_hoe_dig(t):
    blend = smoothstep((t - 1.05) / 0.30) if t < 1.35 else (1.0 - smoothstep((t - 2.82) / 0.14) if t > 2.82 else 1.0)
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


# ==============================================================================
# 3. pick_strike: from=0.40, hold=2.10, impact=1.20 (active t=0.40..2.50, impact=1.60s = f39)
# ==============================================================================
def eval_pick_strike(t):
    blend = smoothstep((t - 0.15) / 0.25) if t < 0.40 else (1.0 - smoothstep((t - 2.30) / 0.20) if t > 2.30 else 1.0)
    step_f = interp_keyframes(t, [(0.15, 0.0), (0.65, 0.08), (1.15, 0.06), (1.60, 0.18), (1.85, 0.13), (2.50, 0.0)])
    l_foot = LF0 + Vector((0.03 * M2B, -step_f * M2B, 0.0))
    r_foot = RF0 + Vector((-0.04 * M2B, 0.03 * M2B * blend, 0.0))

    hips_fwd = interp_keyframes(t, [(0.15, 0.0), (0.65, 0.02), (1.15, -0.02), (1.60, 0.19), (1.85, 0.12), (2.50, 0.0)],
                                ease=["smooth", "smooth", "fast_in", "out", "smooth"])
    hips_down = interp_keyframes(t, [(0.15, 0.0), (0.65, 0.02), (1.15, 0.01), (1.60, 0.14), (1.85, 0.10), (2.50, 0.0)])
    pitch = interp_keyframes(t, [(0.15, 0.0), (0.65, 0.05), (1.15, -0.12), (1.60, 0.60), (1.85, 0.36), (2.50, 0.0)],
                             ease=["smooth", "smooth", "fast_in", "out", "smooth"])
    yaw = interp_keyframes(t, [(0.15, 0.0), (1.15, -0.30), (1.60, 0.14), (1.85, 0.06), (2.50, 0.0)])
    head_pitch = interp_keyframes(t, [(0.15, 0.0), (1.15, 0.20), (1.60, -0.15), (2.50, 0.0)])

    place_feet(Vector((0.0, -hips_fwd * M2B, -hips_down * M2B)), l_foot, r_foot,
               l_yaw=0.12 * blend, r_yaw=-0.18 * blend, hips_yaw=yaw * 0.30, hips_pitch=pitch * 0.28)
    set_torso(pitch_fwd=pitch * 0.72, yaw_left=yaw * 0.70, head_pitch=head_pitch, head_yaw=-yaw * 0.6)

    tip_fwd = interp_keyframes(t, [(0.15, 0.24), (0.65, 0.05), (1.15, -0.14), (1.40, 0.45), (1.60, 0.82), (1.82, 0.62), (2.50, 0.24)],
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


# ==============================================================================
# 4. pick_up: from=0.20, hold=1.80, impact=0.80 (active t=0.20..2.00, impact=1.00s = f25)
# ==============================================================================
def eval_pick_up(t):
    blend = smoothstep((t - 0.05) / 0.20) if t < 0.25 else (1.0 - smoothstep((t - 1.80) / 0.20) if t > 1.80 else 1.0)
    step_f = interp_keyframes(t, [(0.05, 0.0), (0.40, 0.04), (1.00, 0.07), (1.40, 0.05), (2.00, 0.0)])
    l_foot = LF0 + Vector((0.03 * M2B, -step_f * M2B, 0.0))
    r_foot = RF0 + Vector((-0.03 * M2B, -0.02 * M2B * blend, 0.0))

    hips_fwd = interp_keyframes(t, [(0.05, 0.0), (0.35, 0.02), (1.00, 0.19), (1.40, 0.09), (2.00, 0.0)])
    hips_down = interp_keyframes(t, [(0.05, 0.0), (0.35, 0.03), (1.00, 0.22), (1.40, 0.11), (2.00, 0.0)])
    pitch = interp_keyframes(t, [(0.05, 0.0), (0.35, 0.10), (1.00, 1.38), (1.40, 0.50), (2.00, 0.0)])
    yaw = interp_keyframes(t, [(0.05, 0.0), (1.00, 0.22), (2.00, 0.0)])

    place_feet(Vector((0.0, -hips_fwd * M2B, -hips_down * M2B)), l_foot, r_foot,
               l_yaw=0.10 * blend, r_yaw=-0.12 * blend, hips_yaw=yaw * 0.20, hips_pitch=pitch * 0.38)
    set_torso(pitch_fwd=pitch * 0.62, yaw_left=yaw * 0.80, head_pitch=-0.52 * blend, head_yaw=-yaw * 0.6)

    h_fwd = interp_keyframes(t, [(0.05, 0.15), (0.35, 0.18), (1.00, 0.58), (1.40, 0.34), (2.00, 0.15)])
    h_right = interp_keyframes(t, [(0.05, 0.16), (0.35, 0.18), (1.00, 0.02), (1.40, 0.08), (2.00, 0.16)])
    h_z = interp_keyframes(t, [(0.05, 0.45), (0.35, 0.44), (1.00, 0.04), (1.40, 0.36), (2.00, 0.45)])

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


# ==============================================================================
# 5. dig (播种): from=1.40, hold=1.60, impact=0.50 (active t=1.40..3.00, impact=1.90s = f47)
# ==============================================================================
def eval_dig(t):
    blend = smoothstep((t - 1.15) / 0.25) if t < 1.40 else (1.0 - smoothstep((t - 2.82) / 0.18) if t > 2.82 else 1.0)
    step_f = interp_keyframes(t, [(1.15, 0.0), (1.55, 0.04), (1.90, 0.06), (2.40, 0.06), (3.00, 0.0)])
    l_foot = LF0 + Vector((0.03 * M2B, -step_f * M2B, 0.0))
    r_foot = RF0 + Vector((-0.03 * M2B, -0.02 * M2B * blend, 0.0))

    hips_fwd = interp_keyframes(t, [(1.15, 0.0), (1.55, 0.04), (1.90, 0.18), (2.40, 0.17), (3.00, 0.0)])
    hips_down = interp_keyframes(t, [(1.15, 0.0), (1.55, 0.06), (1.90, 0.22), (2.40, 0.20), (3.00, 0.0)])
    pitch = interp_keyframes(t, [(1.15, 0.0), (1.55, 0.20), (1.90, 1.35), (2.40, 1.25), (3.00, 0.0)])
    yaw = interp_keyframes(t, [(1.15, 0.0), (1.90, 0.20), (2.18, -0.05), (2.42, 0.12), (3.00, 0.0)])

    place_feet(Vector((0.0, -hips_fwd * M2B, -hips_down * M2B)), l_foot, r_foot,
               l_yaw=0.10 * blend, r_yaw=-0.12 * blend, hips_yaw=yaw * 0.20, hips_pitch=pitch * 0.38)
    set_torso(pitch_fwd=pitch * 0.62, yaw_left=yaw * 0.80, head_pitch=-0.50 * blend, head_yaw=-yaw * 0.6)

    h_fwd = interp_keyframes(t, [(1.15, 0.15), (1.55, 0.24), (1.90, 0.54), (2.15, 0.48), (2.40, 0.52), (3.00, 0.15)])
    h_right = interp_keyframes(t, [(1.15, 0.16), (1.55, 0.10), (1.90, 0.02), (2.15, -0.07), (2.40, 0.06), (3.00, 0.16)])
    h_z = interp_keyframes(t, [(1.15, 0.45), (1.55, 0.36), (1.90, 0.04), (2.15, 0.09), (2.40, 0.05), (3.00, 0.45)])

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


# ==============================================================================
# 6. water: from=0.00, hold=1.60, impact=0.60 (active t=0.00..1.60, impact=0.60s = f15)
# ==============================================================================
def eval_water(t):
    blend = smoothstep(t / 0.20) if t < 0.20 else (1.0 - smoothstep((t - 1.38) / 0.22) if t > 1.38 else 1.0)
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

from io_scene_fbx import fbx_utils, export_fbx_bin
_orig_get_id_name = fbx_utils.get_blenderID_name
def _clean_action_take_name(bid):
    if isinstance(bid, tuple) and len(bid) == 2 and isinstance(bid[1], bpy.types.Action):
        return bid[1].name
    return _orig_get_id_name(bid)
fbx_utils.get_blenderID_name = _clean_action_take_name
export_fbx_bin.get_blenderID_name = _clean_action_take_name

arm.animation_data.action = idle_act
sc.frame_set(1)
for o in bpy.data.objects:
    o.select_set(o in (arm, hero))
bpy.context.view_layer.objects.active = arm

bpy.ops.export_scene.fbx(
    filepath=OUT,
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
print("EXPORTED_HERO:", OUT)
