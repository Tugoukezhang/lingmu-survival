"""Far-view LOD1 meshes for the pets (P13c). Run with Blender 4.2:
    blender -b -P tools/blender/lod1_build.py -- <asset> [<asset> ...] [--scan] [--target 2400] [--size 512]
Imports unity/Assets/Art/Characters/<asset>/<asset>.fbx with its armature in the rest pose, decimates a copy of the
mesh (collapse) to the target triangle count, gives the copy a fresh UV unwrap and bakes its colour from the full mesh's
base texture (diffuse colour only, no lighting). Writes art/lod1/<asset>_lod1.obj (rest-pose world space) and
art/lod1/<asset>_lod1.png.
Why a new UV: most pet atlases are cut into tiny islands (the pup has more UVs than triangles), and collapsing edges
across island borders smears the UVs. Unity (SceneKit.Lod1) fits the OBJ to the LOD0 mesh, copies skin weights from
the nearest LOD0 vertex and binds it to the LOD0 bones, so the main FBX, its clips and the blink textures stay as they are."""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
scan = "--scan" in args
target = 2400   # 建议：远景宠物 2,400 面，约为近景的 1/4–1/6
size = 512      # 建议：远景贴图 512，宠物在屏幕上只有 50–60 像素高
if "--target" in args: target = int(args[args.index("--target") + 1])
if "--size" in args: size = int(args[args.index("--size") + 1])
assets = [a for i, a in enumerate(args) if not a.startswith("--") and (i == 0 or args[i - 1] not in ("--target", "--size"))]


def tris(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


def only(*objs, active=None):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = active or objs[0]


for asset in assets:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    folder = ROOT / f"unity/Assets/Art/Characters/{asset}"
    bpy.ops.import_scene.fbx(filepath=str(folder / f"{asset}.fbx"))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    arms = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
    print(f"[LOD1] {asset} meshes={[(m.name, tris(m), len(m.data.materials), len(m.data.uv_layers)) for m in meshes]}")
    if scan: continue
    for a in arms: a.data.pose_position = "REST"
    only(*meshes)
    if len(meshes) > 1: bpy.ops.object.join()
    high = bpy.context.view_layer.objects.active

    # The bake source: the base texture Unity uses (not the closed-eye copy), plain diffuse colour.
    base = next(p for p in sorted((folder / "Textures").iterdir())
                if p.suffix.lower() in (".jpg", ".jpeg", ".png") and "_eyes_closed" not in p.name)
    src = bpy.data.materials.new("bake source"); src.use_nodes = True
    tex = src.node_tree.nodes.new("ShaderNodeTexImage"); tex.image = bpy.data.images.load(str(base))
    src.node_tree.links.new(tex.outputs["Color"], src.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    high.data.materials.clear(); high.data.materials.append(src)

    low = high.copy(); low.data = high.data.copy(); low.name = f"{asset}_lod1"
    bpy.context.scene.collection.objects.link(low)
    for m in list(low.modifiers): low.modifiers.remove(m)   # no skinning here; Unity binds it to the LOD0 bones
    before = tris(low)
    dec = low.modifiers.new("lod1", "DECIMATE")
    dec.decimate_type = "COLLAPSE"; dec.use_collapse_triangulate = True; dec.ratio = min(1.0, target / max(before, 1))
    only(low); bpy.ops.object.modifier_apply(modifier="lod1")

    while low.data.uv_layers: low.data.uv_layers.remove(low.data.uv_layers[0])
    low.data.uv_layers.new(name="lod1")
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    # Wide angle limit = fewer, larger islands; the 16 px bake margin then fills the gaps with island colour, so the
    # low mips a far pet samples do not bleed black into its seams.
    bpy.ops.uv.smart_project(angle_limit=math.radians(80), island_margin=.006, correct_aspect=True)
    bpy.ops.object.mode_set(mode="OBJECT")

    image = bpy.data.images.new(f"{asset}_lod1", size, size, alpha=False)
    dst = bpy.data.materials.new("lod1"); dst.use_nodes = True
    node = dst.node_tree.nodes.new("ShaderNodeTexImage"); node.image = image
    dst.node_tree.nodes.active = node
    low.data.materials.clear(); low.data.materials.append(dst)

    corners = [high.matrix_world @ Vector(c) for c in high.bound_box]
    diag = max((a - b).length for a in corners for b in corners)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"; scene.cycles.device = "CPU"; scene.cycles.samples = 1
    # Rays start 2.5% of the size outside the low mesh: it cuts through fur tufts, and from inside them the rays found
    # the pale body underneath (the far fox came out washed pink).
    only(high, low, active=low)
    bpy.ops.object.bake(type="DIFFUSE", pass_filter={"COLOR"}, use_selected_to_active=True,
                        cage_extrusion=.025 * diag, max_ray_distance=.06 * diag, margin=16, margin_type="EXTEND")
    png = ROOT / f"art/lod1/{asset}_lod1.png"
    image.filepath_raw = str(png); image.file_format = "PNG"; image.save()

    out = ROOT / f"art/lod1/{asset}_lod1.obj"
    only(low)
    bpy.ops.wm.obj_export(filepath=str(out), export_selected_objects=True, apply_modifiers=True, export_uv=True,
                          export_normals=True, export_materials=False, export_triangulated_mesh=True,
                          export_vertex_groups=False, forward_axis="NEGATIVE_Z", up_axis="Y")
    after = sum(1 for line in open(out, encoding="utf-8") if line.startswith("f "))
    print(f"[LOD1] {asset} {before} -> {after} triangles, {size}px bake from {base.name} -> {out.name}, {png.name}")
