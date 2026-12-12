"""blender -b -t 2 --factory-startup -P tools/blender/g5_portraits.py [-- P00 ...]"""
# // 12-12 (QT, precision round): Work only in memory and save transparent proofs outside Assets.
import gc
from math import cos, radians, sin
from pathlib import Path
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
CHECK = ROOT / 'art/raw/g5_check'

# // 12-12 (QT, precision round): Approximate the Toon.Head eye plane in body heights. Frame width, yaw, tilt and eye offsets keep ears and fittings in view. 建议
VIEWS = {
    'P00_fox':          (.095, .619,  .445, .870, 23, 4, .110, .521),
    'P02_pup':          (.067, .656,  .395, .816, 22, 5, .095, .511),
    'P03_acorn':        (   0, .519,  .445, 1.04, 23, 3, .135, .522),
    'P04_shark':        (-.002,.679, -.205, .780, 22, 5, .080, .498),
    'P05_starbear':     (.004, .631, -.203, .811, 23, 1, .104, .519),
    'P06_shadecat':     (.002, .574,  .535, .796, 15, 1, .066, .519),
    'B01_fog_guardian': (   0, .697,  .190, .740, 23, 5, .106, .511),
}


# // 12-12 (QT, precision round): Evaluate LingmuToon's broad wrapped key against a cool fill, with no glossy lobe. 建议
def matte(texture, view, right, up):
    material = bpy.data.materials.new('Warm Cloud | gouache')
    material.use_nodes = True
    nodes, link = material.node_tree.nodes, material.node_tree.links.new
    paint = nodes.new('ShaderNodeTexImage')
    paint.image = bpy.data.images.load(str(texture), check_existing=True)
    paint.image.colorspace_settings.name = 'sRGB'
    normal = nodes.new('ShaderNodeNewGeometry').outputs['Normal']
    key = nodes.new('ShaderNodeVectorMath')
    key.operation = 'DOT_PRODUCT'
    link(normal, key.inputs[0])
    key.inputs[1].default_value = (view - .54 * right + .78 * up).normalized()
    wrap = nodes.new('ShaderNodeMapRange')
    wrap.inputs['From Min'].default_value = -.38
    link(key.outputs['Value'], wrap.inputs['Value'])
    tone = nodes.new('ShaderNodeMixRGB')
    tone.inputs[1].default_value = (.733, .765, .849, 1)
    tone.inputs[2].default_value = (1.055, 1.018, .986, 1)
    link(wrap.outputs['Result'], tone.inputs[0])
    diffuse = nodes.new('ShaderNodeMixRGB')
    diffuse.blend_type = 'MULTIPLY'
    diffuse.inputs[0].default_value = 1
    link(paint.outputs['Color'], diffuse.inputs[1])
    link(tone.outputs[0], diffuse.inputs[2])

    # // 12-12 (QT, precision round): Keep the soft fibre lift confined to lit, grazing surfaces. 建议
    facing = nodes.new('ShaderNodeLayerWeight').outputs['Facing']
    falloff = nodes.new('ShaderNodeMath')
    falloff.operation = 'POWER'
    link(facing, falloff.inputs[0])
    falloff.inputs[1].default_value = 2.2
    edge = nodes.new('ShaderNodeMath')
    edge.operation = 'MULTIPLY'
    link(falloff.outputs[0], edge.inputs[0])
    link(wrap.outputs[0], edge.inputs[1])
    fibre = nodes.new('ShaderNodeMixRGB')
    fibre.blend_type = 'ADD'
    link(edge.outputs[0], fibre.inputs[0])
    link(diffuse.outputs[0], fibre.inputs[1])
    fibre.inputs[2].default_value = (.060, .050, .042, 1)
    output = nodes.new('ShaderNodeEmission')
    link(fibre.outputs[0], output.inputs[0])
    link(output.outputs[0], nodes['Material Output'].inputs['Surface'])
    return material


# // 12-12 (QT, precision round): Evaluate the actual first idle frame, including the guardian's idle instead of its hover.
def portrait(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    folder = ROOT / 'unity/Assets/Art/Characters' / name
    bpy.ops.import_scene.fbx(filepath=str(folder / (name + '.fbx')), use_image_search=False)
    mesh, = [o for o in bpy.data.objects if o.type == 'MESH']
    arm, = [o for o in bpy.data.objects if o.type == 'ARMATURE']
    idle, = [a for a in bpy.data.actions if a.name.split('|')[-1].split('.')[0] == 'idle']
    arm.animation_data_create().action = idle
    scene = bpy.context.scene
    scene.frame_set(round(idle.frame_range[0]))
    tex, = [t for t in (folder / 'Textures').glob('*.jpg') if 'eyes_closed' not in t.name]
    print('G5', name, idle.name, scene.frame_current, tex.name, flush=True)

    # // 12-12 (QT, precision round): Frame by height, not wings or tails. Reverse local forward for the two biped rigs. 建议
    obj = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
    corners = [obj.matrix_world @ Vector(p) for p in obj.bound_box]
    center = sum(corners, Vector()) / len(corners)
    height = max(p.z for p in corners) - min(p.z for p in corners)
    x, z, depth, width, yaw, pitch, offset, row = VIEWS[name]
    sign = 1 if depth > 0 else -1
    turn, tilt = radians(yaw), radians(pitch)
    front, across = Vector((0, sign, 0)), Vector((-sign, 0, 0))
    view = (cos(turn) * front - sin(turn) * across) * cos(tilt) + Vector((0, 0, sin(tilt)))
    right = Vector((0, 0, 1)).cross(view).normalized()
    up = view.cross(right)
    eyes = center + (across * x + front * abs(depth) + Vector((0, 0, z - .5))) * height
    camera = bpy.data.objects.new('Bust', bpy.data.cameras.new('Bust'))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = width * height
    camera.location = eyes + (up * (row - .5) - right * offset) * width * height + view * 4 * height
    # // 12-12 (QT, precision round): End the shot behind the shoulders, before isolated slivers of tail enter the crop. 建议
    if name in ('P00_fox', 'P02_pup'):
        camera.data.clip_end = 4.36 * height
    # // 12-12 (QT, precision round): A portrait lens separates the cat's face from its unusually high, distant tail. 建议
    if name == 'P06_shadecat':
        camera.data.type = 'PERSP'
        camera.data.lens = camera.data.sensor_width * 2.50 / width
        camera.location -= view * 1.50 * height
    camera.rotation_euler = (-view).to_track_quat('-Z', 'Y').to_euler()
    mesh.data.materials.clear()
    mesh.data.materials.append(matte(tex, view, right, up))

    # // 12-12 (QT, precision round): Only primary camera samples are needed for matte wrap. Keep memory bounded between subjects. 建议
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 8
    scene.cycles.max_bounces = 0
    scene.cycles.use_denoising = False
    scene.cycles.use_adaptive_sampling = False
    scene.render.use_persistent_data = False
    scene.render.resolution_x = scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.view_settings.view_transform = 'Standard'
    scene.render.filepath = str(CHECK / (name + '.png'))
    bpy.ops.render.render(write_still=True)


# // 12-12 (QT, precision round): Run sequentially in one background process, optionally rechecking selected cameras.
# // 12-12 (QT, precision round): Let the resident proofs reuse matte without rendering an unrelated set.
if __name__ == '__main__':
    CHECK.mkdir(parents=True, exist_ok=True)
    selected = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    for subject in VIEWS:
        if not selected or subject[:3] in selected:
            portrait(subject)
            gc.collect()
