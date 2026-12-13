"""blender -b -t 2 --factory-startup -P tools/blender/g5_portraits.py [-- P00 ...]"""
# // 12-12 (QT, precision round): Work only in memory and save transparent proofs outside Assets.
import gc
from math import cos, radians, sin
from pathlib import Path
import sys

import bpy
from mathutils import Vector
# // 12-13 (QW, owner feedback): Smooth lighting across split UV vertices without moving the pet or its camera.
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
CHECK = ROOT / 'art/raw/g5_check'
# // 12-13 (QW, owner feedback): Keep pet proofs separate from the guardian and resident exports.
PETS = ROOT / 'art/raw/qwk_check/k2/renders'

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


# // 12-13 (QW, owner feedback): Weld lighting normals only. Keep sharp folds, limb positions and silhouette intact. 建议
def pet_normals(mesh):
    xyz = np.array([v.co[:] for v in mesh.vertices])
    old = np.array([v.normal[:] for v in mesh.vertices])
    _, weld = np.unique(np.rint(xyz / (np.ptp(xyz, axis=0).max() * 1e-5)), axis=0, return_inverse=True)
    weld = weld.ravel()
    normals = np.zeros((weld.max() + 1, 3))
    np.add.at(normals, weld, old)
    def unit(v):
        return v / np.maximum(np.linalg.norm(v, axis=1, keepdims=True), 1e-6)
    normals = unit(normals)
    a, b = weld[np.array([edge.vertices[:] for edge in mesh.edges])].T
    for _ in range(3):
        total = normals * 4
        np.add.at(total, a, normals[b])
        np.add.at(total, b, normals[a])
        normals = unit(total)
    smooth = normals[weld]
    mixed = unit(old * .10 + smooth * .90)
    mixed[(old * smooth).sum(1) < .15] = old[(old * smooth).sum(1) < .15]
    mesh.polygons.foreach_set('use_smooth', np.ones(len(mesh.polygons), dtype=bool))
    mesh.normals_split_custom_set_from_vertices(mixed.tolist())
    mesh.update()


# // 12-13 (QW, owner feedback): Match the pet wrap, lilac shade, peach terminator and matte grazing fibres in a light UI key. 建议
def pet_matte(texture, view, right, up):
    mat = bpy.data.materials.new('Warm Cloud | pet gouache')
    mat.use_nodes = True
    tree = mat.node_tree
    tree.nodes.clear()
    def node(kind, *inputs, **settings):
        n = tree.nodes.new('ShaderNode' + kind)
        for key, value in settings.items():
            setattr(n, key, value)
        for slot, value in enumerate(inputs):
            if isinstance(value, bpy.types.NodeSocket):
                tree.links.new(value, n.inputs[slot])
            else:
                n.inputs[slot].default_value = value
        return n.outputs
    def mul(a, b):
        return node('Math', a, b, operation='MULTIPLY')[0]
    def mix(mode, fac, a, b):
        return node('MixRGB', fac, a, b, blend_type=mode)[0]

    paint = node('TexImage', image=bpy.data.images.load(str(texture), check_existing=True))
    normal = node('NewGeometry')['Normal']
    side = node('VectorMath', normal, (view - .54 * right + .78 * up).normalized(), operation='DOT_PRODUCT')['Value']
    wrap = node('MapRange', side, -.58, 1, 0, 1)[0]
    shade = node('MapRange', side, -.76, .68, 0, 1, interpolation_type='SMOOTHSTEP')[0]
    light = node('Math', mul(.60, wrap), mul(.40, shade), operation='ADD')[0]
    tone = mix('MIX', light, (.768, .716, .835, 1), (1.02, 1, .98, 1))
    warm = mul(shade, node('Math', 1, shade, operation='SUBTRACT')[0])
    tone = mix('ADD', warm, tone, (.26, .14, .083, 1))
    dye = node('HueSaturation', .5, .93, 1, 1, paint[0])[0]
    body = mix('MULTIPLY', 1, dye, tone)

    # // 12-13 (QW, owner feedback): Keep catchlights, fittings and closed lids out of the velvet. Shark skin has no pile. 建议
    atlas = next((texture.parent / 'Resources/Plush').glob('*_mask.png'))
    image = bpy.data.images.load(str(atlas), check_existing=True)
    image.alpha_mode = 'CHANNEL_PACKED'
    image.colorspace_settings.name = 'Non-Color'
    pile = node('SeparateColor', node('TexImage', image=image)[0])[0]
    grazing = node('LayerWeight')['Facing']
    band = node('MapRange', grazing, .34, .98, 0, 1, interpolation_type='SMOOTHSTEP')[0]
    fibre = node('Math', .055, mul(.14, pile), operation='ADD')[0]
    edge = mul(mul(band, fibre), node('MapRange', side, -1, 1, .35, 1)[0])
    rgb = mix('SCREEN', edge, body, (.95, .84, .79, 1))
    node('OutputMaterial', node('Emission', rgb)[0])
    return mat, paint[0].node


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
    # // 12-13 (QW, owner feedback): Keep the original bust framing and the separate guardian material.
    pet = name.startswith('P')
    if pet:
        pet_normals(mesh.data)
        material, paint = pet_matte(tex, view, right, up)
        mesh.data.materials.append(material)
        PETS.mkdir(parents=True, exist_ok=True)
    else:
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
    # // 12-13 (QW, owner feedback): Use the same idle frame for the sticker, full-body art reference and paired atlas checks. 建议
    scene.render.filepath = str((PETS if pet else CHECK) / (name + '.png'))
    bpy.ops.render.render(write_still=True)
    if not pet:
        return
    camera.data.type = 'ORTHO'
    camera.data.clip_end = 8 * height
    obj = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
    points = [obj.matrix_world @ v.co for v in obj.data.vertices]
    bounds = np.array([[p.dot(axis) for axis in (right, up, view)] for p in points])
    cx, cy, cz = (bounds.min(0) + bounds.max(0)) / 2
    camera.location = right * cx + up * cy + view * (cz + 4 * height)
    camera.data.ortho_scale = np.ptp(bounds[:, :2], axis=0).max() * 1.12
    scene.render.resolution_x = scene.render.resolution_y = 640
    scene.render.filepath = str(PETS / (name + '_full.png'))
    bpy.ops.render.render(write_still=True)

    # // 12-13 (QW, owner feedback): Compare only the paint at phone scale, keeping camera, pose, lights and sampling fixed. 建议
    scene.render.resolution_x = scene.render.resolution_y = 128
    for path in sorted(tex.parent.glob('*.jpg')):
        old = PETS.parent / 'old' / path.name
        if not old.exists():
            continue
        for version, image_path in [('old', old), ('new', path)]:
            paint.image = bpy.data.images.load(str(image_path), check_existing=True)
            scene.render.filepath = str(PETS / (version + '_' + path.stem + '.png'))
            bpy.ops.render.render(write_still=True)


# // 12-12 (QT, precision round): Run sequentially in one background process, optionally rechecking selected cameras.
# // 12-12 (QT, precision round): Let the resident proofs reuse matte without rendering an unrelated set.
if __name__ == '__main__':
    selected = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    for subject in VIEWS:
        if not selected or subject[:3] in selected:
            # // 12-13 (QW, owner feedback): A pet-only run must not create unrelated proof directories.
            if not subject.startswith('P'):
                CHECK.mkdir(parents=True, exist_ok=True)
            portrait(subject)
            gc.collect()
