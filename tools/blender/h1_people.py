"""Blender 4.2 -b --factory-startup -t 2 -P tools/blender/h1_people.py -- before|after [H01 ...]"""
# // 12-12 (QT, precision round): Keep the audit in the worktree, one resident per scene. 建议
import gc
import json
import math
from pathlib import Path
import re
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
ROOT = HERE.parents[1]
OUT = ROOT / "art/raw/h1_check"
MODELS = ("H01_hero", "B01_npc_granny", "B02_npc_ali", "B03_npc_lumi", "B11_npc_innkeeper")


# // 12-12 (QT, precision round): JPEG reduced decoding and lossless tile assembly only. All pixels are Blender renders. 建议
def mechanical(op, folder, path):
    from PIL import Image
    if op == "resize":
        with Image.open(path) as im:
            im.draft("RGB", (2048, 2048))
            im.thumbnail((2048, 2048), Image.Resampling.LANCZOS)
            im.save(folder / "source.png")
    else:
        # // 12-12 (QT, precision round): Assemble the small motion and baked colour checks without resampling or drawing. 建议
        cols, rows = (6, len(MODELS)) if op == "motion" else (3, 3)
        for i in range(cols*rows):
            with Image.open(folder / f"{i}.png") as tile:
                w, h = tile.size
                if not i:
                    sheet = Image.new(tile.mode, (cols*w, rows*h))
                sheet.paste(tile, (i % cols * w, i // cols * h))
        sheet.save(path)


if __name__ == "__main__" and sys.argv[1] in ("resize", "join", "motion"):
    mechanical(sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3]))
    sys.exit(0)

import bpy
import numpy as np
from mathutils import Vector
from bpy_extras import image_utils
from perf2_assets import digest, source
from rig_v4_weights import read_weights


# // 12-12 (QT, precision round): Use the FBX UV0 atlas, never the editor-only repack or a blink texture.
def prepare(asset, folder):
    tex, = [p for p in (source(asset).parent / "Textures").glob("*.jpg")
            if "_big" not in p.stem and "_eyes_closed" not in p.stem]
    host("resize", folder, tex)
    return folder / "source.png"


def host(*args):
    subprocess.run([shutil.which("python"), "-B", str(Path(__file__).resolve()), *map(str, args)], check=True)


# // 12-12 (QT, precision round): Resolve the original Unity aliases even when Blender truncates an FBX take name. 建议
def load(asset, path, small):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    original = image_utils.load_image
    image_utils.load_image = lambda *args, **kw: bpy.data.images.load(str(small), check_existing=True)
    try:
        bpy.ops.import_scene.fbx(filepath=str(path), use_image_search=False, anim_offset=0)
    finally:
        image_utils.load_image = original
    arm, = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
    mesh, = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    meta = source(asset).with_suffix(".fbx.meta").read_text(encoding="utf8")
    aliases = {name: json.loads(take) if take.startswith('"') else take
               for name, take in re.findall(r"^      name: (.+)\n      takeName: (.+)$", meta, re.M)}
    actions = {}
    for act in bpy.data.actions:
        key = act.name.split("|")[-1]
        matches = [name for name, take in aliases.items() if take.split("|")[-1].startswith(key)]
        if len(matches) != 1:
            raise ValueError((act.name, aliases))
        actions[matches[0]] = act
    assert actions.keys() == aliases.keys() and len(actions) == len(bpy.data.actions)
    for track in arm.animation_data.nla_tracks:
        track.mute = True
    return arm, mesh, actions


# // 12-12 (QT, precision round): Measure the actual evaluated mesh, matching pet_qa.py every ref=both. 建议
def pose(arm, mesh, action=None, frame=0):
    arm.animation_data.action = action
    arm.data.pose_position = "REST" if action is None else "POSE"
    bpy.context.scene.frame_set(frame)
    obj = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
    xyz = np.empty(len(obj.data.vertices) * 3, np.float32)
    obj.data.vertices.foreach_get("co", xyz)
    mat = np.asarray(obj.matrix_world)
    return xyz.reshape(-1, 3) @ mat[:3, :3].T + mat[:3, 3]


def audit(asset, arm, mesh, actions):
    # // 12-12 (QT, precision round): Record both references and foot height so a shortened bind edge cannot mask a fault. 建议
    bind = pose(arm, mesh)
    idle = pose(arm, mesh, actions["idle"], round(actions["idle"].frame_range[0]))
    bones = [b.name for b in arm.data.bones]
    weights = read_weights(mesh, bones)
    assert abs(weights.sum(1)-1).max() < 1e-5 and (weights > 0).sum(1).max() <= 4
    e = np.array([edge.vertices[:] for edge in mesh.data.edges])
    a, b = e.T
    def lengths(x):
        d = x[a]-x[b]
        return np.sqrt(np.einsum("ij,ij->i", d, d))
    raw, standing = lengths(bind), lengths(idle)
    ref = np.where(np.minimum(raw, standing) > 1e-6, np.maximum(raw, standing), np.inf)
    floor = idle[:, 2].min()
    h = np.ptp(idle[:, 2])
    clips = {}
    for name, act in actions.items():
        start, end = map(round, act.frame_range)
        # // 12-12 (QT, precision round): Keep a strict bind-only maximum and verify cyclic joins, even if the legacy metric passes. 建议
        peak, low, high, tiny, bind_peak = 0., np.inf, -np.inf, 0, 0.
        sole = bind[:, 2] < .04
        drift = 0.
        # // 12-12 (QT, precision round): Measure both grounded soles independently in the imported FBX. Values in bind heights/s. 建议
        slide = []
        speed = {"H01":(.66/1.35, 1.8/1.35), "B01":(.226, .52), "B02":(.45, 1.18),
                 "B03":(.326, .91), "B11":(.29, .70)}[asset[:3]][int(name=="run")]
        shoes = [sole & (sign*bind[:, 0] > 0) for sign in (-1, 1)]
        for f in range(start, end+1):
            x = pose(arm, mesh, act, f)
            if f == start:
                first = x
            if name in ("walk", "run"):
                if f > start:
                    for shoe in shoes:
                        contact = shoe & (np.maximum(previous[:, 2], x[:, 2]) < .002)
                        if contact.any():
                            v = (x[contact, :2]-previous[contact, :2]).mean(0)*24
                            slide.append(np.linalg.norm(v-[0, speed]))
                previous = x
            drift = max(drift, float(np.linalg.norm(x[sole]-first[sole], axis=1).max()/h))
            z = (x[:, 2].min()-floor) / h
            low, high = min(low, z), max(high, z)
            size = lengths(x)
            ratio = size / ref
            strict = size / np.where(raw > 1e-6, raw, np.inf)
            if strict.max() > bind_peak:
                bind_peak, strict_frame, strict_id = float(strict.max()), f, int(strict.argmax())
            tiny = max(tiny, int(np.sum(size < .5*np.minimum(raw, standing))))
            i = int(np.argmax(ratio))
            if ratio[i] > peak:
                peak, worst, idx = float(ratio[i]), f, i
        ids = e[idx]
        clips[name] = dict(range=[start, end], frame=worst, edge=ids.tolist(),
                           owner=[bones[weights[j].argmax()] for j in ids],
                           stretch=round(peak, 6), bind_only=round(float(bind_peak), 6),
                           bind_frame=strict_frame, bind_edge=e[strict_id].tolist(),
                           compressed_edges=tiny, ground_H=[round(float(low), 6), round(float(high), 6)])
        if slide:
            clips[name]["stance"] = dict(speed=speed, intervals=len(slide),
                                           p50_p90_max=np.percentile(slide, [50, 90, 100]).round(6).tolist())
        if name in ("idle", "run", "walk", "dig", "look_around", "shovel", "water", "hoe_dig", "fish_wait", "eat", "sit_idle"):
            clips[name]["join_H"] = round(float(np.linalg.norm(first-x, axis=1).max()/h), 7)
        if name == "idle":
            clips[name]["sole_drift_H"] = round(drift, 7)
    key = max(clips, key=lambda k: clips[k]["stretch"])
    count = len(mesh.data.loop_triangles)
    strict_key = max(clips, key=lambda k: clips[k]["bind_only"])
    print("H1", asset, count, "worst", key, clips[key], "strict", strict_key, clips[strict_key]["bind_only"], flush=True)
    return dict(tris=count, bones=len(bones), slots=[m.name for m in mesh.data.materials],
                clips=clips, worst=key, strict_worst=strict_key, frames=sum(c["range"][1]-c["range"][0]+1 for c in clips.values()))


# // 12-12 (QT, precision round): Fixed matte studio, no specular, exposure change, post effects or drawn overlays. 建议
def studio(mesh, small):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    # // 12-12 (QT, precision round): Suppress world-light sampling noise on cheeks and light-coloured hair. 建议
    scene.cycles.samples = 8
    scene.cycles.device = "CPU"
    scene.cycles.max_bounces = 0
    scene.cycles.use_denoising = False
    scene.render.resolution_x = scene.render.resolution_y = 560
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.view_settings.view_transform = "Standard"
    scene.world = bpy.data.worlds.new("Backdrop")
    scene.world.color = (.74, .77, .78)
    scene.world.cycles.sampling_method = 'NONE'
    mat = bpy.data.materials.new("Diffuse check")
    mat.use_nodes = True
    nodes, link = mat.node_tree.nodes, mat.node_tree.links.new
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(small), check_existing=True)
    diff, fill, mix = [nodes.new("ShaderNode" + s) for s in ("BsdfDiffuse", "Emission", "AddShader")]
    link(tex.outputs[0], diff.inputs[0])
    link(tex.outputs[0], fill.inputs[0])
    fill.inputs["Strength"].default_value = .48
    link(diff.outputs[0], mix.inputs[0])
    link(fill.outputs[0], mix.inputs[1])
    link(mix.outputs[0], nodes["Material Output"].inputs[0])
    mesh.data.materials[0] = mat
    light = bpy.data.objects.new("Key", bpy.data.lights.new("Key", "SUN"))
    scene.collection.objects.link(light)
    light.rotation_euler = Vector((.52, .8, -.87)).to_track_quat("-Z", "Y").to_euler()
    light.data.energy = 1.64
    light.data.angle = .055
    cam = bpy.data.objects.new("Ortho", bpy.data.cameras.new("Ortho"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.type = "ORTHO"
    return scene, cam


def sheet(asset, stage, folder, small, report, arm, mesh, actions):
    # // 12-12 (QT, precision round): Same cameras for turnarounds, dialogue, hands and a phone-size frame. 建议
    scene, cam = studio(mesh, small)
    bind = pose(arm, mesh)
    idle = pose(arm, mesh, actions["idle"], report["clips"]["idle"]["range"][0])
    h = np.ptp(idle[:, 2])
    center = (idle.min(0)+idle.max(0))/2
    def shoot(n, yaw, pitch, focus, scale):
        y, p = math.radians(yaw), math.radians(pitch)
        ray = Vector((math.sin(y)*math.cos(p), -math.cos(y)*math.cos(p), math.sin(p)))
        cam.rotation_euler = (-ray).to_track_quat("-Z", "Y").to_euler()
        cam.location = Vector(focus) + ray*3
        cam.data.ortho_scale = scale
        scene.render.filepath = str(folder/f"{n}.png")
        bpy.ops.render.render(write_still=True)
    for n, yaw in enumerate((0, 40, 90, 180)):
        shoot(n, yaw, 4, center, h*1.11)
    top = idle[idle[:, 2] > idle[:, 2].max()-.39*h]
    focus = (top.max(0)+top.min(0))/2
    focus[2] -= .022*h
    shoot(4, 32, 3, focus, max(.49*h, np.ptp(top[:, 0])*1.06))
    key = report["worst"]
    action = report["clips"][key]
    worst = pose(arm, mesh, actions[key], action["frame"])
    shoot(5, 34, 8, (worst.max(0)+worst.min(0))/2, max(h, np.ptp(worst, axis=0).max())*1.16)
    pose(arm, mesh)
    for n, sign in ((6, 1), (7, -1)):
        hand = bind[bind[:, 0]*sign > (bind[:, 0]*sign).max()-.105]
        shoot(n, 15*sign, 65, (hand.max(0)+hand.min(0))/2, .148)
    pose(arm, mesh, actions["idle"], report["clips"]["idle"]["range"][0])
    shoot(8, -31, 16, center, h*3.3)
    host("join", folder, OUT/f"{asset}_{stage}.png")


# // 12-12 (QT, precision round): Stream the actual Blender bone transforms to the small-patch weight solver. 建议
def sample(asset, arm, mesh, actions):
    from rig_v4_weights import sample_transforms
    from perf2_assets import document, named
    from perf_decimate import geometry
    from perf2_build import skin
    bind = pose(arm, mesh)
    tree, version, objects, geom = document(source(asset))
    xyz, faces, uv, ui, normals, ni, _ = geometry(geom)
    clusters, w = skin(objects, len(xyz))
    names = [named(n) for n in clusters]
    assert np.allclose(bind, xyz, atol=1e-6) and np.allclose(w, read_weights(mesh, names), atol=1e-6)
    bones = np.array([arm.matrix_world @ arm.data.bones[n].matrix_local for n in names])
    vertex_n = np.zeros_like(xyz)
    vertex_n[faces.ravel()] = normals[ni.ravel()]
    del tree, objects, clusters
    pose(arm, mesh, actions["idle"])
    ordered = sorted(bpy.data.actions, key=lambda a: a.name.split("|")[-1].split(".")[0] != "idle")
    order = [next(n for n, act in actions.items() if act == a) for a in ordered]
    counts = [round(a.frame_range[1])-round(a.frame_range[0])+1 for a in ordered]
    poses = sample_transforms(arm, names, max(counts))
    assert order[0] == "idle" and len(poses) == sum(counts)
    parent = [names.index(b.parent.name) if b.parent else -1 for b in (arm.data.bones[k] for k in names)]
    np.savez(OUT/(asset+".sample.npz"), p=xyz, f=faces, n=vertex_n, w=w, bones=bones, names=names, parent=parent,
             transforms=poses, order=order, counts=counts)
    print("H1 sample", asset, len(poses), flush=True)


# // 12-12 (QT, precision round): Change only selected XYZ channels in the original takes, preserving key time spans and IDs. 建议
def write_curves(asset, fb, fit):
    from array import array
    from anim_v4_fbx import SECOND, FPS, child
    meta = source(asset).with_suffix(".fbx.meta").read_text(encoding="utf8")
    aliases = {name: json.loads(take) if take.startswith('"') else take
               for name, take in re.findall(r"^      name: (.+)\n      takeName: (.+)$", meta, re.M)}
    edited = 0
    for alias, take in aliases.items():
        keys = [k for k in fit.files if k.startswith(alias+".")]
        if not keys:
            continue
        channels = fb.channels(take)
        for key in keys:
            field = key[len(alias)+1:]
            bone, kind = field, 1
            if field == "translation":
                bone, kind = "Hips", 0
            elif field.startswith(("scale.", "position.")):
                which, bone = field.split(".", 1)
                kind = 2 if which == "scale" else 0
            series = fit[key]
            for axis in range(3):
                curve = channels[bone, kind, axis]
                vals = series[:, axis].astype(np.float32)
                times = [round(i*SECOND/FPS) for i in range(len(vals))]
                if np.ptp(vals) < 1e-6:
                    times, vals = [0, times[-1]], [vals[0]]*2
                for prop, data in ((b"KeyTime", times), (b"KeyValueFloat", vals),
                                   (b"KeyAttrRefCount", [len(vals)]), (b"KeyAttrFlags", [24836])):
                    val = child(curve, prop).props
                    val[0] = array(val[0].typecode, data)
                attrs = child(curve, b"KeyAttrDataFloat").props
                attrs[0] = attrs[0][:4]
                child(curve, b"Default").props[0] = float(vals[0])
                edited += 1
    return edited


def rebuild(asset, dest):
    # // 12-12 (QT, precision round): Each cut inherits its own side of the UV chart. Hero indices and bind positions stay byte-identical. 建议
    from anim_v4_fbx import AnimationFile
    from perf_decimate import geometry, child, set_array, replace_geometry
    from perf2_build import skin
    from rig_v4_fbx import encode_element
    from io_scene_fbx import encode_bin
    fb = AnimationFile(source(asset))
    geom, = [o for o in fb.objects if o.id == b"Geometry" and o.props[-1] == b"Mesh"]
    p, old, uv, ui, normal, ni, poly = geometry(geom)
    clusters, old_w = skin(fb.objects, len(p))
    with np.load(OUT/(asset+".sample.fit.npz")) as fit:
        q, faces, normals, weights, pairs = [fit[k] for k in ("q", "f", "norm", "w", "split")]
        edits = write_curves(asset, fb, fit)
    if asset.startswith("H01"):
        assert np.array_equal(q, p) and np.array_equal(faces, old)
        combined = np.zeros_like(normal)
        np.add.at(combined, ni.ravel(), normals[old.ravel()])
        length = np.linalg.norm(combined, axis=1)
        valid = length > 1e-6
        normal[valid] = combined[valid]/length[valid, None]
        set_array(child(geom, b"LayerElementNormal"), b"Normals", normal)
    else:
        split = pairs.ravel()
        local = np.stack([np.roll(ui[i//3], -(i%3)) for i in split])
        uv_new = (uv[local[:, 0]]+uv[local[:, 1]])*.5
        uv, inverse = np.unique(np.vstack((uv, uv_new)), axis=0, return_inverse=True)
        ui = inverse[ui]
        aa, bb, cc = inverse[local].T
        mid = inverse[-len(split):]
        ui[split//3] = np.c_[aa, mid, cc]
        ui = np.vstack((ui, np.c_[mid, bb, cc]))
        replace_geometry(geom, q, faces, uv, ui, normals, faces, np.r_[poly, split//3])
    for i, cluster in enumerate(clusters):
        rows = np.flatnonzero(weights[:, i])
        if not any(c.id == b"Indexes" for c in cluster.elems):
            assert not len(rows)
            continue
        set_array(cluster, b"Indexes", rows)
        set_array(cluster, b"Weights", weights[rows, i])
    encode_bin.write(str(dest), encode_element(fb.root), fb.version)
    changed = np.max(abs(old_w - weights[:len(p)]), axis=1) > 1e-6
    stats = dict(changed_weights=int(changed.sum()), added=len(q)-len(p), curves=edits,
                 max_influences=int((weights > 0).sum(1).max()), uv_split_corners=len(pairs)*2)
    del fb, clusters, geom
    gc.collect()
    # // 12-12 (QT, precision round): Read back binary coordinates, weights and each triangle's UV wedges before rendering. 建议
    from perf2_assets import document
    _, _, objects, geom = document(dest)
    check, tri, tex, texids, _, _, _ = geometry(geom)
    assert np.array_equal(q, check) and np.array_equal(faces, tri)
    assert np.array_equal(tex[texids], uv[ui])
    assert np.array_equal(skin(objects, len(q))[1], weights)
    print("H1 export", asset, stats, flush=True)
    return stats


# // 12-12 (QT, precision round): Match lod1_build.py with the correct original hero atlas, and keep UV bakes at phone size. 建议
def lod(asset, small, arm, high, actions):
    import bmesh
    pose(arm, high)
    scene = bpy.context.scene
    def select(*objs):
        bpy.ops.object.select_all(action="DESELECT")
        for o in objs:
            o.select_set(True)
        bpy.context.view_layer.objects.active = objs[-1]
    def texture(obj, image):
        mat = bpy.data.materials.new(obj.name)
        mat.use_nodes = True
        tree = mat.node_tree
        tex = tree.nodes.new("ShaderNodeTexImage")
        tex.image = image
        tree.nodes.active = tex
        if obj == high:
            tree.links.new(tex.outputs["Color"], tree.nodes["Principled BSDF"].inputs["Base Color"])
        obj.data.materials.clear()
        obj.data.materials.append(mat)
    low = high.copy()
    low.data = high.data.copy()
    low.name = asset+"_lod1"
    scene.collection.objects.link(low)
    low.modifiers.clear()
    select(low)
    collapse = low.modifiers.new("LOD", "DECIMATE")
    collapse.use_collapse_triangulate = True
    collapse.ratio = 2400/len(low.data.loop_triangles)
    bpy.ops.object.modifier_apply(modifier=collapse.name)
    # // 12-12 (QT, precision round): A collapse can finish below budget by one boundary face. Refine a long edge if necessary. 建议
    mesh = low.data
    if len(mesh.polygons) < 2400:
        bm = bmesh.new()
        bm.from_mesh(mesh)
        while len(bm.faces) < 2400:
            need = min(2, 2400-len(bm.faces))
            choices = [e for e in bm.edges if len(e.link_faces) == need]
            if not choices:
                break
            edge = max(choices, key=lambda e:e.calc_length())
            bmesh.ops.subdivide_edges(bm, edges=[edge], cuts=1)
            bmesh.ops.triangulate(bm, faces=[p for p in bm.faces if len(p.verts)>3])
        bm.to_mesh(mesh)
        bm.free()
    while mesh.uv_layers:
        mesh.uv_layers.remove(mesh.uv_layers[0])
    mesh.uv_layers.new(name="lod1")
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(80), island_margin=.006, correct_aspect=True)
    bpy.ops.object.mode_set(mode="OBJECT")
    image = bpy.data.images.new(low.name, 512, 512, alpha=False)
    texture(high, bpy.data.images.load(str(small), check_existing=True))
    texture(low, image)
    corners = [high.matrix_world @ Vector(c) for c in high.bound_box]
    diag = max((a-b).length for a in corners for b in corners)
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 1
    select(high, low)
    bpy.ops.object.bake(type="DIFFUSE", pass_filter={"COLOR"}, use_selected_to_active=True,
                        cage_extrusion=.025*diag, max_ray_distance=.06*diag, margin=16, margin_type="EXTEND")
    png = OUT/(asset+"_lod1.png")
    image.filepath_raw = str(png)
    image.file_format = "PNG"
    image.save()
    obj = png.with_suffix(".obj")
    select(low)
    bpy.ops.wm.obj_export(filepath=str(obj), export_selected_objects=True, export_uv=True,
                          export_normals=True, export_materials=False, export_triangulated_mesh=True,
                          export_vertex_groups=False, forward_axis="NEGATIVE_Z", up_axis="Y")
    count = sum(line.startswith("f ") for line in obj.read_text(encoding="utf8").splitlines())
    print("H1 LOD", asset, count, png.stat().st_size, flush=True)
    assert 2398 <= count <= 2400 and png.stat().st_size > 10000
    return dict(tris=count, size=list(image.size), obj=digest(obj), png=digest(png))


# // 12-12 (QT, precision round): Compare the real imported blink, greeting, run and far mesh in a single sheet. 建议
def motion(asset, folder, small, arm, mesh, actions):
    scene, cam = studio(mesh, small)
    scene.render.resolution_x = scene.render.resolution_y = 320
    def frame(i, x, yaw, size=1.16, face=False):
        angle = math.radians(yaw)
        view = Vector((math.sin(angle), -math.cos(angle), .06)).normalized()
        if face:
            x = x[x[:, 2] > x[:, 2].max()-.40]
        cam.rotation_euler = (-view).to_track_quat("-Z", "Y").to_euler()
        cam.location = Vector((x.max(0)+x.min(0))/2)+view*3
        cam.data.ortho_scale = size
        scene.render.filepath = str(OUT/"motion"/f"{MODELS.index(asset)*6+i}.png")
        bpy.ops.render.render(write_still=True)
    tex = next(n for n in mesh.data.materials[0].node_tree.nodes if n.type == "TEX_IMAGE")
    opened = tex.image
    if asset.startswith("H01"):
        blink, = [p for p in (source(asset).parent/"Textures").glob("*eyes_closed.jpg") if "_big" not in p.name]
        closed = folder/"closed"
        closed.mkdir()
        host("resize", closed, blink)
        tex.image = bpy.data.images.load(str(closed/"source.png"))
    frame(0, pose(arm, mesh, actions["idle"]), 0, .55, True)
    tex.image = opened
    frame(1, pose(arm, mesh, actions["greet_01" if asset.startswith("H01") else "happy"], 48), 0)
    for i, (t, ang) in enumerate(((4, -40), (11, 14), (19, 134))):
        frame(i+2, pose(arm, mesh, actions["run"], t), ang)
    mesh.hide_render = True
    bpy.ops.wm.obj_import(filepath=str(OUT/(asset+"_lod1.obj")), forward_axis="NEGATIVE_Z", up_axis="Y")
    low = bpy.context.object
    low.data.materials.clear()
    low.data.materials.append(mesh.data.materials[0])
    tex.image = bpy.data.images.load(str(OUT/(asset+"_lod1.png")))
    frame(5, np.array([low.matrix_world@v.co for v in low.data.vertices]), 10)
    if all((OUT/"motion"/f"{i}.png").is_file() for i in range(len(MODELS)*6)):
        host("motion", OUT/"motion", OUT/"motion.png")


# // 12-12 (QT, precision round): Count nonadjacent hand/head, hand/clothing and shoe/skirt triangle hits in the actual FBX. 建议
def contacts(asset, arm, mesh, actions):
    from mathutils.bvhtree import BVHTree
    rest = pose(arm, mesh)
    tris = np.array([tri.vertices[:] for tri in mesh.data.loop_triangles], np.int32)
    names = [bone.name for bone in arm.data.bones]
    weights = read_weights(mesh, names)
    x, y, z = rest.T
    fingers = abs(x) > abs(x).max()-(.065 if asset.startswith("H01") else .084)
    head = weights[:, names.index("Head")] > .55
    trunk = (z < .60) & (z > .09) & ((abs(x) < .125) | (z < .465))
    tests = {"head":(fingers, head), "body":(fingers, trunk)}
    if asset[:3] in ("B01", "B03", "B11"):
        legs = weights[:, [i for i,n in enumerate(names) if n.endswith(("LowerLeg", "Foot", "Toes"))]].sum(1) > .40
        garment = (z < .44) & (z > .105) & (np.hypot(x,y) > .145) & ~legs
        tests["skirt"] = (legs & (z < .205), garment)
    def surface(mask):
        faces = tris[mask[tris].all(1)]
        ids, f = np.unique(faces, return_inverse=True)
        return ids, f.reshape(-1, 3).tolist()
    parts = {tag:(surface(a), surface(b)) for tag,(a,b) in tests.items()}
    def crossing(points, first, second):
        one, other = points[first[0]], points[second[0]]
        if np.any(one.min(0) > other.max(0)) or np.any(one.max(0) < other.min(0)):
            return 0
        outside = ((other < one.min(0)) | (other > one.max(0)))
        if np.all(outside.any(1)) and np.min(np.linalg.norm(other-one.mean(0), axis=1)) > .47:
            return 0
        left = BVHTree.FromPolygons(one.tolist(), first[1], all_triangles=True)
        right = BVHTree.FromPolygons(other.tolist(), second[1], all_triangles=True)
        return len(left.overlap(right))
    hits = {}
    for name, act in actions.items():
        begin, end = map(round, act.frame_range)
        for frame in range(begin, end+1):
            v = pose(arm, mesh, act, frame)
            for tag, pair in parts.items():
                count = crossing(v, *pair)
                if count:
                    info = hits.setdefault(name, {}).setdefault(tag, dict(frames=0, peak=0))
                    info["frames"] += 1
                    if count > info["peak"]:
                        info.update(peak=count, worst=frame)
    print("H1 contacts", asset, hits, flush=True)
    return hits


# // 12-12 (QT, precision round): Never overwrite a source during the initial audit or write into the Unity import cache.
def process(asset, stage):
    OUT.mkdir(parents=True, exist_ok=True)
    record = OUT/"audit.json"
    reports = json.loads(record.read_text(encoding="utf8")) if record.exists() else {}
    with TemporaryDirectory(dir=OUT) as tmp:
        folder = Path(tmp)
        small = prepare(asset, folder)
        path = source(asset)
        if stage == "contacts":
            reports[asset]["after"]["contacts"] = contacts(asset, *load(asset, OUT/path.name, small))
        elif stage == "motion":
            (OUT/"motion").mkdir(exist_ok=True)
            motion(asset, folder, small, *load(asset, OUT/path.name, small))
        elif stage == "lod":
            stats = reports[asset]["after"]
            assert stats["sha256"] == digest(OUT/path.name)
            assert all(max(c["stretch"], c["bind_only"]) <= 1.8 for c in stats["clips"].values())
            stats["lod"] = lod(asset, small, *load(asset, OUT/path.name, small))
        elif stage == "sample":
            assert digest(path) == reports[asset]["before"]["sha256"]
            sample(asset, *load(asset, path, small))
        elif stage == "before":
            assert asset not in reports or reports[asset]["before"]["sha256"] == digest(path)
            scene = load(asset, path, small)
            result = audit(asset, *scene)
            result["sha256"] = digest(path)
            sheet(asset, stage, folder, small, result, *scene)
            reports.setdefault(asset, {})[stage] = result
        elif stage == "after":
            # // 12-12 (QT, precision round): Stage for visual review and do not install a failing FBX.
            baseline = reports[asset]["before"]
            assert digest(path) == baseline["sha256"]
            dest = OUT/path.name
            stats = rebuild(asset, dest)
            scene = load(asset, dest, small)
            # // 12-12 (QT, precision round): Compare the whole imported skeleton to the donor hierarchy before accepting any take.
            with np.load(OUT/(asset+".sample.npz")) as donor:
                names = donor["names"].tolist()
                actual = {b.name:(b.parent.name if b.parent else None) for b in scene[0].data.bones}
                assert actual == {n:(names[i] if i >= 0 else None) for n, i in zip(names, donor["parent"])}
                stats["hierarchy_verified"] = True
            result = audit(asset, *scene)
            result.update(stats, sha256=digest(dest))
            assert result["slots"] == baseline["slots"] and result["bones"] == baseline["bones"]
            assert {k:c["range"] for k,c in result["clips"].items()} == {k:c["range"] for k,c in baseline["clips"].items()}
            sheet(asset, stage, folder, small, result, *scene)
            result["contacts"] = contacts(asset, *scene)
            reports[asset][stage] = result
        else:
            raise ValueError(stage)
        record.write_text(json.dumps(reports, ensure_ascii=False, indent=2), encoding="utf8")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    gc.collect()
    print("H1 finished", asset, stage, flush=True)


if __name__ == "__main__":
    mode, *ids = sys.argv[sys.argv.index("--")+1:]
    for model in MODELS:
        if not ids or model[:3] in ids:
            # // 12-12 (QT, precision round): Allow a complete single-asset pass in one headless session.
            for step in (("after", "lod", "motion") if mode == "final" else (mode,)):
                process(model, step)
