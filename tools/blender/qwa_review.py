"""Headless Blender contact sheets. Run once per rig, comparing the original to its staged revision, on existing meshes only."""
# // 12-13 (QW, owner feedback): Render the real FBX using one source texture resized for this small CPU check. 建议
import bpy
from pathlib import Path
from mathutils import Vector
import subprocess
import sys
import csv

base = Path(__file__).resolve().parents[2]
check = base / "art/raw/qwa_check"
idx = sys.argv.index("--")
code, ffmpeg = sys.argv[idx+1], sys.argv[-1]
src, = (base / "unity/Assets/Art/Characters").glob(code + "*/*.fbx")

# // 12-13 (QW, owner feedback): Reset Blender between revisions. Only one imported rig is resident at a time.
def render(revision):
    path = src if revision == "before" else check / src.name
    # // 12-13 (QW, owner feedback): Keep the baseline available for a repeat review after the allowed assets have been installed.
    if revision == "before" and (check / "before" / src.name).exists():
        path = check / "before" / src.name
    stage = check / code
    stage.mkdir(exist_ok=True)
    texture = next(p for p in (src.parent / "Textures").glob("*.jpg") if "closed" not in p.stem)
    def ff(*args):
        subprocess.run([ffmpeg, "-loglevel", "error", "-nostdin", "-y", "-threads", "1", *args], check=True, cwd=stage)
    ff("-i", str(texture), "-vf", "scale=768:768", "-frames:v", "1", "surface.png")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.fps = 24 if code.startswith("A") or code == "P03" else 30
    bpy.ops.import_scene.fbx(filepath=str(path), use_image_search=False, anim_offset=0)
    arm = next(o for o in sc.objects if o.type == 'ARMATURE')
    skin = next(o for o in sc.objects if o.type == 'MESH')
    takes = {a.name.split('|')[-1]: a for a in bpy.data.actions}
    assert len(takes) >= 4, list(takes)
    # // 12-13 (QW, owner feedback): Ignore trailing static importer-object keys when sampling a shortened take. 建议
    if revision == "after":
        with (check / (code + ".csv")).open(encoding="utf-8-sig") as f:
            frames = {row["动作"]: int(row["新帧数含首尾"]) - 1 for row in csv.DictReader(f)}
    mat = bpy.data.materials.new("Review")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(stage / "surface.png"))
    bsdf = nodes.get("Principled BSDF")
    mat.node_tree.links.new(tex.outputs[0], bsdf.inputs[0])
    bsdf.inputs["Roughness"].default_value = .95
    # // 12-13 (QW, owner feedback): Use the source albedo as a noise-free fill for the check only. No game material is exported. 建议
    mat.node_tree.links.new(tex.outputs[0], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = .62
    bsdf.inputs["Specular IOR Level"].default_value = 0
    skin.data.materials.clear()
    skin.data.materials.append(mat)
    # // 12-13 (QW, owner feedback): Keep the same fixed lens, light and stage for both takes, no framing by animated bounds. 建议
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = 2
    sc.cycles.max_bounces = 0
    sc.cycles.use_denoising = False
    sc.render.use_persistent_data = True
    sc.render.resolution_x = 224
    sc.render.resolution_y = 160
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGB'
    sc.world = bpy.data.worlds.new('Studio')
    sc.world.color = (.61, .66, .68)
    sc.world.cycles.sampling_method = 'NONE'
    light = bpy.data.lights.new('Light', 'SUN')
    light.energy = 1.55
    light.angle = 0
    sun = bpy.data.objects.new('Sun', light)
    sc.collection.objects.link(sun)
    sun.rotation_euler = (.5, -.4, -.2)
    cam = bpy.data.objects.new('Camera', bpy.data.cameras.new('Camera'))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = 2.08
    side = -1 if code in ('P04', 'P05') else 1
    cam.location = Vector((-3.7, 2.7 * side, 1.64))
    cam.rotation_euler = (Vector((0, 0, .51)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    # // 12-13 (QW, owner feedback): Each row covers anticipation, contact and recovery or a full field cycle at equal phase. 建议
    field = ['idle', 'walk', 'run', 'eat', 'sleep', 'look_around', 'sit', 'swim', 'clap']
    battle = ['attack', 'box_01', 'cast_a_spell', 'hit', 'hit_to_body_01', 'faint', 'defeat_02', 'happy', 'cheer', 'jump', 'laugh_01']
    assert set(takes) == set(field + battle).intersection(takes)
    for kind, group in (('field', field), ('battle', battle)):
        order = [k for k in group if k in takes]
        files = []
        for name in order:
            act = arm.animation_data.action = takes[name]
            f0, f1 = act.frame_range
            if revision == "after":
                f1 = f0 + frames[name]
            phases = [0, .16, .29, .43, .62, .87] if kind == 'battle' else [i/6 for i in range(6)]
            for j, u in enumerate(phases):
                out = stage / f"{revision}_{name}_{j}.png"
                # // 12-13 (QW, owner feedback): Reuse unchanged samples for repeated reviews of this same rig.
                if out.exists() and out.stat().st_mtime_ns >= path.stat().st_mtime_ns:
                    continue
                sc.frame_set(round(f0 + (f1 - f0) * u))
                sc.render.filepath = str(out)
                bpy.ops.render.render(write_still=True)
            for version in ('before', 'after'):
                files.extend(f"file '{version}_{name}_{j}.png'" for j in range(len(phases)))
        if revision == "after":
            (stage / "list.txt").write_text("\n".join(files), encoding='ascii')
            # // 12-13 (QW, owner feedback): Keep even the longest sheet inside the phone review limit. 建议
            fit = "scale=196:140," if len(order) > 6 else ""
            ff("-f", "concat", "-safe", "0", "-i", "list.txt", "-vf", fit + f"tile=6x{len(order)*2}:padding=1:color=white",
               "-frames:v", "1", "-q:v", "2", str(check / f"{code}_{kind}.jpg"))
        print("QWA", code, revision, kind, order, flush=True)


render("before")
render("after")
