"""Review one arena rig. Run with Python, a rig code, the Blender executable and optionally the B01 directory."""
# // 12-13 (QW, owner feedback): Use the shipped skin and albedo, never change an FBX. These are pose studies, not Unity captures. 建议
from math import pi, radians, sin, sqrt
from pathlib import Path
import os
import subprocess
import sys
import tempfile

root = Path(__file__).resolve().parents[2]
check = root / "art/raw/qwb2_check"
width, height = 200, 180
rows = (("Pull", (1, 2, 3, 4, 5, 7, 10, 18)),
        ("1x", (-1, 0, 1, 2, 3, 4, 6, 8)),
        ("2x", (-1, 0, 1, 2, 3, 4, 5, 6)),
        ("Idle", (0, 7, 14, 21, 27, 34, 41, 48)),
        ("Ally", (0, 1, 2, 3, 4, 5, 7, 9)))


# // 12-13 (QW, owner feedback): Use the same waiting conditions on every launch, including a re-render of a single rig. 建议
def ready():
    import ctypes as ct
    result = subprocess.run(["tasklist.exe", "/FO", "CSV", "/NH", "/FI", "IMAGENAME eq blender.exe"],
                            stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if result.returncode == 0:
        count = result.stdout.lower().count(b'"blender.exe"')
    else:
        # // 12-13 (QW, owner feedback): tasklist may be denied in a restricted session. Check the OS process list directly.
        count = int(subprocess.check_output(["powershell.exe", "-NoProfile", "-Command",
                    "@(Get-Process -ErrorAction Stop | Where-Object ProcessName -eq 'blender').Count"]))
    status = (ct.c_ulonglong * 8)()
    status[0] = ct.sizeof(status)
    if not ct.windll.kernel32.GlobalMemoryStatusEx(ct.byref(status)):
        raise ct.WinError()
    free = status[2] / 2**20
    print("tasklist", result.returncode, "blender", count, "free MiB", int(free), flush=True)
    return count < 2 and free > 1536


# // 12-13 (QW, owner feedback): Limit texture decoding, caches and disposable frames to this review directory. Only tile actual renders. 建议
def review(code, blender, *external):
    import time
    from PIL import Image
    directory = Path(external[0]) if external else next((root / "unity/Assets/Art/Characters").glob(code + "_*"))
    src, = directory.glob(code + "_*.fbx")
    photo = next(f for f in (directory / "Textures").glob("*.jpg") if "closed" not in f.stem)
    check.mkdir(parents=True, exist_ok=True)
    assert check.resolve().is_relative_to(root)
    with tempfile.TemporaryDirectory(dir=check) as temp:
        stage = Path(temp)
        with Image.open(photo) as source:
            source.draft("RGB", (1024, 1024))
            source.thumbnail((1024, 1024))
            source.save(stage / "surface.png")
        env = os.environ.copy()
        for name in ("TMP", "TEMP", "TMPDIR", "BLENDER_USER_RESOURCES", "BLENDER_USER_CONFIG",
                     "BLENDER_USER_CACHE", "LOCALAPPDATA", "APPDATA", "XDG_CACHE_HOME"):
            env[name] = temp
        env["PYTHONDONTWRITEBYTECODE"] = "1"
        while not ready():
            time.sleep(12)
        with (stage / "blender.log").open("wb") as log:
            result = subprocess.run([blender, "-b", "--factory-startup", "--disable-autoexec", "-t", "1",
                                     "--python-exit-code", "1", "-P", __file__, "--", code, str(src), temp],
                                    cwd=temp, env=env, stdout=log, stderr=subprocess.STDOUT)
        output = (stage / "blender.log").read_text(errors="replace")
        if result.returncode:
            raise RuntimeError(output[-2000:])
        print(*(s for s in output.splitlines() if s.startswith("QWB2")), sep="\n")
        sheet = Image.new("RGB", (width * 8, height * len(rows)))
        for i in range(len(rows) * 8):
            with Image.open(stage / f"{i}.png") as frame:
                assert frame.size == (width, height)
                sheet.paste(frame, (width * (i % 8), height * (i // 8)))
        sheet.save(check / (src.stem + ".png"))


# // 12-13 (QW, owner feedback): Mirror the arena pose envelope at 30 Hz. The two views share one contact, not two clip speeds. 建议
def smooth(t):
    t = min(1, max(0, t))
    return t * t * (3 - 2 * t)


def kick(t):
    if t < 0 or t >= 8:
        return 0
    return 1 - 1.16 * smooth((t - 1) / 5) if t < 6 else -.16 * (1 - smooth((t - 6) / 2))


# // 12-13 (QW, owner feedback): Reuse QW-A's weighted limb mapping and the live rig's actual heads. The winged guardian never launches. 建议
def render(code, src, temp):
    import bpy
    from mathutils import Matrix, Quaternion, Vector
    stage = Path(temp)
    boss = code == "B01"
    side = -1 if code in ("P04", "P05") else 1
    head, ears, tail, arms, legs = {
        "P00": ("Head_1", ("bone_19", "bone_20"), "bone_1", ("0_Right_Limb_0", "Spine_2"),
                ("0_Right_Limb_1", "bone_24", "0_Left_Limb_1", "1_Right_Limb_0")),
        "P02": ("Head_1", ("bone_18", "bone_21"), "bone_29", ("0_Left_Limb_0", "0_Right_Limb_0"),
                ("0_Left_Limb_1", "0_Right_Limb_1", "1_Left_Limb_1", "1_Right_Limb_1")),
        "P03": ("Head", ("Ear1.L", "Ear1.R"), "Tail1", ("UpperArm.L", "UpperArm.R"),
                ("LowerArm.L", "LowerArm.R", "Shin.L", "Shin.R")),
        "P04": ("Head", (), None, ("Left_UpperArm", "Right_UpperArm"), ("Left_LowerLeg", "Right_LowerLeg")),
        "P05": ("Head", (), None, ("Left_UpperArm", "Right_UpperArm"), ("Left_LowerLeg", "Right_LowerLeg")),
        "P06": ("bone_7", ("bone_12", "bone_17"), "bone_34", ("1_Right_Limb_0", "1_Left_Limb_0"),
                ("1_Right_Limb_1", "1_Left_Limb_1", "0_Right_Limb_0", "0_Left_Limb_1")),
        "B01": ("Head", ("Ear1.L", "Ear1.R"), "Tail1", (), ())
    }[code]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = 30
    bpy.ops.import_scene.fbx(filepath=src, use_image_search=False, anim_offset=0)
    arm = next(o for o in scene.objects if o.type == "ARMATURE")
    skin = next(o for o in scene.objects if o.type == "MESH")
    # // 12-13 (QW, owner feedback): Blender connects touching joints on import. Allow the same local translations as Unity on the disposable copy.
    if legs:
        bpy.context.view_layer.objects.active = arm
        bpy.ops.object.mode_set(mode="EDIT")
        for bone in arm.data.edit_bones:
            if bone.name.split(":")[-1] in legs:
                bone.use_connect = False
        bpy.ops.object.mode_set(mode="OBJECT")
    joints = {b.name.split(":")[-1]: b for b in arm.pose.bones}
    assert set((head, *ears, *arms, *legs)) <= joints.keys() and (not tail or tail in joints), list(joints)
    takes = {a.name.split("|")[-1]: a for a in bpy.data.actions}
    rest = "hover" if boss else "idle"
    arm.animation_data.action = takes[rest]
    scene.frame_set(0)
    parent = bpy.data.objects.new("Pose", None)
    scene.collection.objects.link(parent)
    for obj in (arm, skin):
        if obj.parent is None:
            obj.parent = parent
    bpy.context.view_layer.update()
    bounds = [skin.matrix_world @ Vector(corner) for corner in skin.bound_box]
    lo, hi = [Vector(op(axis) for axis in zip(*bounds)) for op in (min, max)]
    h = hi.z - lo.z
    base = Matrix.Scale(1 / h, 4) @ Matrix.Translation((-(hi.x + lo.x) / 2, -(hi.y + lo.y) / 2, -lo.z))
    print("QWB2", code, h, "rig", len(joints), "braces", len(legs), "clips", list(takes))

    # // 12-13 (QW, owner feedback): Fixed phone crop, CPU lighting and Blender's own frame stamp. No game materials or cameras are changed. 建议
    mat = bpy.data.materials.new("Preview")
    mat.use_nodes = True
    tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(stage / "surface.png"))
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    for socket in ("Base Color", "Emission Color"):
        mat.node_tree.links.new(tex.outputs[0], bsdf.inputs[socket])
    bsdf.inputs["Emission Strength"].default_value = .62
    bsdf.inputs["Specular IOR Level"].default_value = 0
    skin.data.materials.clear()
    skin.data.materials.append(mat)
    r = scene.render
    r.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 3
    scene.cycles.max_bounces = 0
    scene.cycles.use_denoising = False
    r.use_persistent_data = True
    r.resolution_x, r.resolution_y, r.resolution_percentage = width, height, 100
    r.image_settings.file_format = "PNG"
    r.image_settings.color_mode = "RGB"
    for k in dir(r):
        if k.startswith("use_stamp_"):
            setattr(r, k, False)
    r.use_stamp = r.use_stamp_note = True
    r.stamp_font_size = 12
    r.stamp_foreground = (1, 1, 1, 1)
    r.stamp_background = (.06, .06, .05, .9)
    scene.world = bpy.data.worlds.new("Studio")
    scene.world.color = (.17, .20, .26) if boss else (.55, .60, .55)
    scene.world.cycles.sampling_method = "NONE"
    sun = bpy.data.objects.new("Key", bpy.data.lights.new("Key", "SUN"))
    scene.collection.objects.link(sun)
    sun.data.energy, sun.data.angle = 1.55, 0
    sun.rotation_euler = (.5 * side, -.4, -.2)
    cam = bpy.data.objects.new("View", bpy.data.cameras.new("View"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.type = "ORTHO"
    # // 12-13 (QW, owner feedback): Keep the extended forepaw and the guardian's wing tips inside every crop, with no per-frame refit. 建议
    cam.data.ortho_scale = 1.62 if boss else 1.72
    centre = .46 if boss else .405 if code in ("P00", "P02", "P03") else .55
    cam.location = Vector((-1.85 * side, 4.35 * side, centre + 2.5))
    cam.rotation_euler = (Vector((0, 0, centre)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    up, right = Vector((0, 0, 1)), Vector((-side, 0, 0))
    away = Vector((-.38 * side, -.925 * side, 0)).normalized()
    axis = up.cross(away)

    # // 12-13 (QW, owner feedback): Sample the idle take under the procedural offsets. Use isolated travel and brake poses for comparison. 建议
    for row, (label, samples) in enumerate(rows):
        for col, frame in enumerate(samples):
            clip, sample = rest, frame
            age = -1
            bow = flinch = lean = brake = dash = stretch = idle = look = 0
            phase = frame * pi / 27
            note = f"{label}  {frame}"
            if row == 0:
                if boss:
                    clip, sample = "fog_cast", col * 5
                    note = f"Cast  {sample}"
                elif frame <= 4:
                    bow = smooth(frame / 4)
                elif frame < 10:
                    clip, sample = "run", frame - 5
                    bow, lean, stretch, dash = (.5, 4.5, .1, 0) if frame == 5 else (0, 13.5, .16, 1)
                    note = f"Flight  {frame-4}"
                else:
                    brake = 1 if frame == 10 else 0
                    note = "Brake" if brake else "Rest"
            elif row in (1, 2):
                age = frame if frame <= 1 else 1 + row * (frame - 1)
                sample = max(0, frame - 2)
                note = f"{label}  C{frame:+d}"
            # // 12-13 (QW, owner feedback): A lone guardian has no teammate. Inspect its existing shielded hurt take in the last row. 建议
            elif boss and row == 4:
                clip, sample = "hurt", col * 2
                note = f"Shield  {sample}"
            else:
                idle = 1
                if row == 4:
                    phase += 4.8
                    flinch = sin(pi * sqrt(frame / 9))
                look = 19 * max(flinch, sin(phase) if phase < pi else 0)
            arm.animation_data.action = takes[clip]
            scene.frame_set(int(takes[clip].frame_range[0]) + sample)
            # // 12-13 (QW, owner feedback): Keep Blender's evaluation from replacing late offsets with the original FBX keys during rendering.
            sampled = [(b, b.matrix_basis.copy()) for b in arm.pose.bones]
            arm.animation_data.action = None
            for b, basis in sampled:
                b.matrix_basis = basis
            body, first, second = (kick(age - i) for i in range(3))
            sink = .10 * bow + .055 * flinch - .02 * sin(phase) * idle
            wide = (1 + .45 * sink) * (1 + .04 * brake)
            y = (1 - .3 * stretch) * (1 - sink) * (1 - .08 * brake)
            y *= 1 - .35 * (.083 if boss else .165) * 1.04 * body
            scale = Matrix.Diagonal(((1 - .45 * stretch) * wide, (1 + stretch) * wide, y, 1))
            angle = (8 if boss else 11) * body
            tilt = Quaternion(axis, radians(angle)) @ Quaternion(right, radians(lean - 6 * bow - 8 * brake - 3 * flinch))
            push = away * ((.014 if boss else .032) * body)
            parent.matrix_world = Matrix.Translation(push) @ tilt.to_matrix().to_4x4() @ scale @ base
            bpy.context.view_layer.update()
            world = arm.matrix_world.copy()
            inv = world.inverted()

            # // 12-13 (QW, owner feedback): Apply additive rotations to the posed bones and cancel the root transform at the lower legs. 建议
            def turn(name, direction, degrees):
                b = joints[name]
                rot = Quaternion(world.to_quaternion().inverted() @ direction, radians(degrees))
                anchor = Matrix.Translation(b.head)
                b.matrix = anchor @ rot.to_matrix().to_4x4() @ anchor.inverted() @ b.matrix
            turn(head, -up, look)
            turn(head, right, 2.5 * idle * sin(phase) - 6 * dash + 4 * bow + 5 * brake - 5 * flinch)
            bpy.context.view_layer.update()
            ear = idle * sin(phase - 4 * pi / 27) - flinch
            wag = idle * sin(phase - 6 * pi / 27)
            for name in ears:
                turn(name, right, 8 * ear - 12 * dash - 6 * bow + 8 * brake)
                turn(name, axis, 12 * first)
            if tail:
                turn(tail, right, -11 * dash + 12 * brake)
                turn(tail, -up, 9 * wag)
                turn(tail, axis, -11 * second)
            for i, name in enumerate(arms):
                drift = (7 * ear + 10 * first, -6 * wag + 8 * second)[i] if not ears else 0
                turn(name, right, (12, 8)[i] * dash - (9, 12)[i] * brake + 5 * bow + drift)
            if body and legs:
                bpy.context.view_layer.update()
                correction = inv @ tilt.inverted().to_matrix().to_4x4() @ Matrix.Translation(-push) @ world
                for name in legs:
                    b = joints[name]
                    b.matrix = correction @ b.matrix
            bpy.context.view_layer.update()
            # // 12-13 (QW, owner feedback): Track actual sole vertices through the pose hold in phone pixels, independent of the root pivot. 建议
            if row in (1, 2) and frame <= 2 and not boss:
                posed = skin.evaluated_get(bpy.context.evaluated_depsgraph_get())
                if frame == -1:
                    points = [posed.matrix_world @ v.co for v in posed.data.vertices]
                    ground = min(v.z for v in points)
                    soles = [i for i, v in enumerate(points) if v.z < ground + .012]
                    prior = [points[i] for i in soles]
                else:
                    now = [posed.matrix_world @ posed.data.vertices[i].co for i in soles]
                    slip = max((a - b).xy.length for a, b in zip(now, prior)) * width / cam.data.ortho_scale
                    print("QWB2", label, frame, "max XY slip px", round(slip, 3), "sole", len(soles))
                    prior = now
            r.stamp_note_text = code + "   " + note
            r.filepath = str(stage / f"{row * 8 + col}.png")
            bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    if "--" in sys.argv:
        render(*sys.argv[sys.argv.index("--") + 1:])
    else:
        review(*sys.argv[1:])
