"""Rebake only the colour map of an existing far-view LOD1 after the near texture changed (12-13, QU-H hero shirt/boots).
    blender -b -P tools/blender/lod1_rebake.py -- H01_hero
Keeps art/lod1/<asset>_lod1.obj as it is (mesh, UVs and the h2_far.py bone2 weight comments) and rewrites
art/lod1/<asset>_lod1.png with the same settings as h1_people.lod(): rest pose, diffuse colour only, selected-to-active,
cage .025 and ray .06 of the model diagonal, 16 px extend margin. The source is the FBX UV0 atlas, never _big or blink."""
import sys
from pathlib import Path

import bpy
from bpy_extras import image_utils
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
asset = sys.argv[sys.argv.index("--") + 1]
folder = ROOT / "unity/Assets/Art/Characters" / asset
fbx = folder / (asset + ".fbx")
tex, = [p for p in (folder / "Textures").glob("*.jpg") if "_big" not in p.stem and "_eyes_closed" not in p.stem]
obj = ROOT / "art/lod1" / (asset + "_lod1.obj")
png = obj.with_suffix(".png")

bpy.ops.wm.read_factory_settings(use_empty=True)
source = bpy.data.images.load(str(tex))
original = image_utils.load_image
image_utils.load_image = lambda *args, **kw: source
try:
    bpy.ops.import_scene.fbx(filepath=str(fbx), use_image_search=False, anim_offset=0)
finally:
    image_utils.load_image = original
arm, = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
high, = [o for o in bpy.context.scene.objects if o.type == "MESH"]
if arm.animation_data:
    arm.animation_data.action = None
    for track in arm.animation_data.nla_tracks:
        track.mute = True
arm.data.pose_position = "REST"
bpy.context.scene.frame_set(0)

bpy.ops.wm.obj_import(filepath=str(obj), forward_axis="NEGATIVE_Z", up_axis="Y")
low, = [o for o in bpy.context.selected_objects if o.type == "MESH"]
old = bpy.data.images.load(str(png))
size = old.size[:]
image = bpy.data.images.new(asset + "_lod1", size[0], size[1], alpha=False)


def texture(o, img, link):
    mat = bpy.data.materials.new(o.name)
    mat.use_nodes = True
    tree = mat.node_tree
    node = tree.nodes.new("ShaderNodeTexImage")
    node.image = img
    tree.nodes.active = node
    if link:
        tree.links.new(node.outputs["Color"], tree.nodes["Principled BSDF"].inputs["Base Color"])
    o.data.materials.clear()
    o.data.materials.append(mat)


texture(high, source, True)
texture(low, image, False)
# The imported OBJ must sit on the rest-pose mesh, or the bake rays miss.
hb = [high.matrix_world @ Vector(c) for c in high.bound_box]
lb = [low.matrix_world @ Vector(c) for c in low.bound_box]
centre = lambda b: sum(b, Vector()) / 8
diag = max((a - b).length for a in hb for b in hb)
print("rebake offset", (centre(hb) - centre(lb)).length, "diag", diag, flush=True)
assert (centre(hb) - centre(lb)).length < .05 * diag

scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = 1
bpy.ops.object.select_all(action="DESELECT")
high.select_set(True)
low.select_set(True)
bpy.context.view_layer.objects.active = low
bpy.ops.object.bake(type="DIFFUSE", pass_filter={"COLOR"}, use_selected_to_active=True,
                    cage_extrusion=.025 * diag, max_ray_distance=.06 * diag, margin=16, margin_type="EXTEND")
image.filepath_raw = str(png)
image.file_format = "PNG"
image.save()
print("rebake done", png, png.stat().st_size, flush=True)
