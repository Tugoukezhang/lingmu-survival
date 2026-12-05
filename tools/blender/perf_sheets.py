"""P13 comparison sheets. Run with Blender 4.2 in background mode:

  & "D:/ClaudeTools/blender/blender-4.2.23-windows-x64/blender.exe" -b --factory-startup -t 4 --python-exit-code 1 -P tools/blender/perf_sheets.py
  Append e.g. "-- Props/C40_shrub_leafy" to rebuild just that asset folder.

Reads the original Unity Art folder and the matching candidate FBXs in art/raw/decimate.
CPU Cycles renders both versions. System Python with Pillow assembles the PNG sheet.
"""
import collections
import hashlib
import json
import math
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile


ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / 'unity/Assets/Art'
OUT = ROOT / 'art/raw/decimate'
SHEETS = OUT / 'sheets'
DISTANCE, PITCH, GAME_FOV = 11.0, 40.0, 50.0
WIDTH, HEIGHT = 768, 576  # same 4:3 aspect ratio as P13's Unity camera snapshots


def digest(path):
    with path.open('rb') as data:
        return hashlib.file_digest(data, 'sha256').hexdigest()


def scene_scales():
    """Representative placed instance, preferring the HomeIsland budget's scene."""
    result = {}
    for name in ('HomeIsland', 'Town', 'House', 'Title'):
        found = collections.defaultdict(list)
        scene = (ART.parent / 'Scenes' / (name + '.unity')).read_text(encoding='utf-8-sig')
        for block in re.split(r'(?m)^--- !u!1001 ', scene)[1:]:
            block = block.split('--- !u!', 1)[0]
            guid = re.search(r'm_SourcePrefab: \{fileID: 100100000, guid: (\w+)', block)
            scale = dict(re.findall(r'propertyPath: m_LocalScale\.(\w)\s+value: ([\d.eE+-]+)', block))
            if guid and scale.keys() >= {'x', 'y', 'z'}:
                # Unity Y is up. The imported Blender mesh is Z-up.
                found[guid[1]].append(tuple(float(scale[k]) for k in 'xzy'))
        for guid, values in found.items():
            values.sort(key=math.prod)
            result.setdefault(guid, (values[(len(values) - 1) // 2], name + ' 场景实例'))
    return result


def game_scale(source, dims, placed):
    def guid(path):
        meta = Path(str(path) + '.meta').read_text(encoding='utf-8-sig')
        return re.search(r'(?m)^guid: (\w+)', meta)[1]

    key = guid(source)
    if key in placed:
        return placed[key]
    # TreeCanopy swaps the original tree mesh for its trunk on the same transform.
    hosts = {'T01_tree_trunk': 'C38-C40_tree_round', 'T02_pine_trunk': 'C39_tree_b'}
    if source.stem in hosts:
        host = hosts[source.stem]
        scale, label = placed[guid(source.parent.parent / host / (host + '.fbx'))]
        return scale, label + '（树干宿主）'
    # Runtime fits from FurnitureKit.Models, PlayerMover.Length, ExpeditionArea and Placeholder.
    height = {'C21_furn_chair': .95, 'C23_furn_plant': .9, 'C24_furn_shelf': 1.65,
              'C25_furn_lamp': 1.6, 'C26_furn_chime': 1.45, 'C42_thorn': .95, 'C43_fog_spirit': 1.15}
    width = {'C22_furn_table': 1.6, 'C27_furn_horse': .92, 'C28_furn_petbed': 1.05, 'C08_chest': .85}
    longest = {'T01_axe': .55, 'T02_pickaxe': .57, 'T03_hoe': .9, 'T04_can': .34, 'T05_net': .66}
    for sizes, extent in ((height, dims[2]), (width, max(dims[:2])), (longest, max(dims))):
        if source.stem in sizes:
            return (sizes[source.stem] / extent,) * 3, '运行时设定'
    return (1.0, 1.0, 1.0), 'FBX 原始尺寸'


def import_static(path):
    import bpy
    previous = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(path), use_image_search=False, use_anim=False)
    objects = set(bpy.data.objects) - previous
    meshes = [o for o in objects if o.type == 'MESH']
    if not meshes or any(o.type == 'ARMATURE' for o in objects):
        raise ValueError(f'Expected a static mesh: {path}')
    for obj in meshes:
        if not obj.data.uv_layers:
            raise ValueError(f'Missing UV layer: {path}, {obj.name}')
        obj.data.calc_loop_triangles()
    return objects, meshes, sum(len(o.data.loop_triangles) for o in meshes)


def points(meshes):
    import numpy as np
    result = []
    for o in meshes:
        coords = np.empty(len(o.data.vertices) * 3, np.float32)
        o.data.vertices.foreach_get('co', coords)
        transform = np.asarray(o.matrix_world)
        result.append(coords.reshape(-1, 3) @ transform[:3, :3].T + transform[:3, 3])
    return np.concatenate(result)


def atlas_material(source):
    """These static asset folders each ship one RGB atlas, including FBXs with stale .fbm links."""
    import bpy
    textures = [p for p in (source.parent / 'Textures').iterdir() if p.suffix.lower() in ('.png', '.jpg', '.jpeg')]
    if len(textures) != 1 or not Path(str(textures[0]) + '.meta').is_file():
        raise ValueError(f'Expected one Unity color atlas in {source.parent}')
    atlas = textures[0]
    texture = bpy.data.images.load(str(atlas), check_existing=False)
    meta = Path(str(atlas) + '.meta').read_text(encoding='utf-8-sig')
    platforms = dict(re.findall(r'(?m)^    buildTarget: (\w+)\n((?:    [^\n]*\n)+)', meta))
    android = platforms.get('Android', '')
    settings = android if 'overridden: 1' in android else platforms['DefaultTexturePlatform']
    limit = int(re.search(r'maxTextureSize: (\d+)', settings)[1])
    w, h = texture.size
    if max(w, h) > limit:
        ratio = limit / max(w, h)
        texture.scale(round(w * ratio), round(h * ratio))
    material = bpy.data.materials.new('P13 studio diffuse')
    material.use_nodes = True
    nodes, link = material.node_tree.nodes, material.node_tree.links.new
    nodes.clear()
    image = nodes.new('ShaderNodeTexImage')
    image.image = texture
    # A fixed diffuse key and ambient fill expose shape and UV changes without shadow-sampling noise.
    normal = nodes.new('ShaderNodeNewGeometry')
    dot = nodes.new('ShaderNodeVectorMath')
    dot.operation = 'DOT_PRODUCT'
    dot.inputs[1].default_value = (.31, -.46, .832)
    link(normal.outputs['Normal'], dot.inputs[0])
    lighting = nodes.new('ShaderNodeMapRange')
    lighting.inputs['From Min'].default_value = -1
    lighting.inputs['To Min'].default_value = .49
    lighting.inputs['To Max'].default_value = 1.09
    link(dot.outputs['Value'], lighting.inputs['Value'])
    emission = nodes.new('ShaderNodeEmission')
    link(image.outputs['Color'], emission.inputs['Color'])
    link(lighting.outputs['Result'], emission.inputs['Strength'])
    link(emission.outputs['Emission'], nodes.new('ShaderNodeOutputMaterial').inputs['Surface'])
    return material


def render_pair(source, candidate, placed, scratch, idx):
    import bpy
    import numpy as np
    from mathutils import Matrix, Vector
    source_hash, candidate_hash = digest(source), digest(candidate)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    original = import_static(source)
    reduced = import_static(candidate)
    if candidate != source and reduced[2] == original[2]:
        print(f'Unchanged triangle count: {candidate.name} ({original[2]})', flush=True)
        return None
    if reduced[2] > original[2]:
        raise ValueError(f'Candidate has more triangles than its source: {candidate}')
    coords = points(original[1])
    scale, basis = game_scale(source, np.ptp(coords, axis=0), placed)
    coords *= scale
    material = atlas_material(source)
    scale_matrix = Matrix.Diagonal((*scale, 1.0))
    for objects, meshes, _ in (original, reduced):
        for obj in objects:
            if obj.parent not in objects:
                obj.matrix_world = scale_matrix @ obj.matrix_world
        for obj in meshes:
            for slot in obj.material_slots:
                slot.material = material
            if not obj.material_slots:
                obj.data.materials.append(material)
    sc = bpy.context.scene
    cam = bpy.data.objects.new('P13 camera', bpy.data.cameras.new('P13 camera'))
    sc.collection.objects.link(cam)
    sc.camera = cam
    target = Vector((coords.max(0) + coords.min(0)) * .5)
    pitch, yaw = math.radians(PITCH), math.radians(-34)
    direction = Vector((math.cos(yaw)*math.cos(pitch), math.sin(yaw)*math.cos(pitch), math.sin(pitch)))
    cam.location = target + direction * DISTANCE
    cam.rotation_euler = (-direction).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.view_layer.update()
    view = np.asarray(cam.matrix_world.inverted())
    visual = coords @ view[:3, :3].T + view[:3, 3]
    uv = visual[:, :2] / -visual[:, 2, None]
    aspect = WIDTH / HEIGHT
    tan_half = max(np.abs(uv[:, 0]).max() / aspect, np.abs(uv[:, 1]).max()) / .85
    cam.data.sensor_fit = 'VERTICAL'
    cam.data.lens = cam.data.sensor_height / (2 * tan_half)
    zoom = math.tan(math.radians(GAME_FOV) / 2) / tan_half
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = 8
    sc.cycles.use_denoising = False
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.render.resolution_x, sc.render.resolution_y = WIDTH, HEIGHT
    sc.render.resolution_percentage = 100
    sc.view_settings.view_transform = 'Standard'
    for j in (0, 1):
        for k, (_, meshes, _) in enumerate((original, reduced)):
            for obj in meshes:
                obj.hide_render = j != k
        sc.render.filepath = str(scratch / f'{idx}_{j}.png')
        bpy.ops.render.render(write_still=True)
    if digest(candidate) != candidate_hash or digest(source) != source_hash:
        raise RuntimeError(f'FBX changed during render: {source.name}. Run the comparison again.')
    return dict(name=source.name, before=original[2], after=reduced[2], zoom=zoom, basis=basis,
                height=round(float(np.ptp(coords[:, 2])), 2), source_sha256=source_hash, candidate_sha256=candidate_hash)


def compose(folder, records, scratch):
    import numpy as np
    from PIL import Image, ImageDraw, ImageFont, PngImagePlugin
    regular = str(Path(os.environ['WINDIR']) / 'Fonts/msyh.ttc')
    bold = str(Path(os.environ['WINDIR']) / 'Fonts/msyhbd.ttc')
    fonts = {size: ImageFont.truetype(bold if size >= 21 else regular, size) for size in (15, 18, 22, 28)}
    pad, gap, pw, ph = 28, 16, 556, 417
    row_height = 2 * ph + 174
    ink, muted, accent = '#233832', '#52675e', '#12664d'
    bg, plate = '#f7f8f5', '#e0e6df'
    sheet = Image.new('RGB', (2 * pad + gap + 2 * pw, 65 + len(records) * row_height), bg)
    draw = ImageDraw.Draw(sheet)
    draw.text((pad, 13), 'Assets/Art/' + folder, font=fonts[22], fill=ink)
    draw.text((sheet.width-pad, 18), 'Blender  ·  Android 色图尺寸  ·  统一漫射光', font=fonts[15], fill=muted, anchor='rt')
    for i, row in enumerate(records):
        y = 60 + i * row_height
        draw.line((pad, y, sheet.width-pad, y), fill='#c7d1c7', width=1)
        draw.text((pad, y+5), row['name'], font=fonts[28], fill=ink)
        saved = 100 * (1 - row['after'] / row['before'])
        draw.text((sheet.width-pad, y+15), f'减少 {saved:.1f}% 三角面', font=fonts[18], fill=accent, anchor='rt')
        first_y, second_y = y+106, y+141+ph
        draw.text((pad, y+75), f'观察视距 {DISTANCE:g} m   ·   俯视 {PITCH:g}°   ·   垂直视场 {GAME_FOV:g}°', font=fonts[15], fill=muted)
        draw.text((sheet.width-pad, y+76), f"模型高 {row['height']:.2f} m   ·   {row['basis']}", font=fonts[15], fill=muted, anchor='rt')
        draw.text((pad, second_y-27), f"同机位细节图   ·   视场中心等比缩放 {row['zoom']:.2f}×", font=fonts[15], fill=muted)
        masks = []
        colors = []
        for j, (title, count) in enumerate((('原始模型', row['before']), ('减面候选', row['after']))):
            x = pad + j * (pw+gap)
            draw.text((x, y+43), f'{title}   {count:,} 三角面', font=fonts[22], fill=accent if j else ink)
            with Image.open(scratch / f'{i}_{j}.png') as im:
                image = im.convert('RGBA')
            mask = np.asarray(image)[:, :, 3] >= 128
            if not mask.any() or mask[0].any() or mask[-1].any() or mask[:, 0].any() or mask[:, -1].any():
                raise ValueError(f"Empty or clipped geometry in {row['name']} image {j}")
            masks.append(mask)
            ground = Image.new('RGB', image.size, plate)
            ground.paste(image, mask=image.getchannel('A'))
            colors.append(np.asarray(ground, dtype=np.int16))
            # A focal-length change at a fixed camera position scales all screen coordinates
            # about the optical centre. Reconstruct the full 50° field from the supersampled crop.
            for offset, factor in ((first_y, 1 / row['zoom']), (second_y, 1.0)):
                size = (max(1, round(pw*factor)), max(1, round(ph*factor)))
                view = Image.new('RGB', (pw, ph), plate)
                view.paste(ground.resize(size, Image.Resampling.LANCZOS), ((pw-size[0])//2, (ph-size[1])//2))
                sheet.paste(view, (x, offset))
        union = masks[0] | masks[1]
        iou = (masks[0] & masks[1]).sum() / union.sum()
        mae = np.abs(colors[0] - colors[1])[union].mean()
        row['silhouette_iou'] = round(float(iou), 5)
        row['rgb_mae_255'] = round(float(mae), 3)
        print(f"{row['name']} {row['before']} -> {row['after']} | silhouette IoU {iou:.4f} | RGB MAE {mae:.2f}/255", flush=True)
    output = SHEETS / (folder.replace('/', '__') + '.png')
    staging = scratch / 'sheet.png'
    metadata = PngImagePlugin.PngInfo()
    metadata.add_text('P13 FBX pairs', json.dumps(records))
    sheet.save(staging, pnginfo=metadata)
    staging.replace(output)
    print('SHEET', output.name, flush=True)


def main():
    args = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    groups = collections.defaultdict(list)
    for path in sorted(OUT.rglob('*.fbx')):
        rel = path.relative_to(OUT)
        if rel.parts[0].casefold() == 'characters':
            continue
        if not args or rel.parent.as_posix() in args:
            groups[rel.parent.as_posix()].append(rel)
    if not groups or set(args) - set(groups):
        raise ValueError('No candidate FBXs found for the requested folder(s)')
    python = shutil.which('python')
    if not python:
        raise RuntimeError('System Python with Pillow and NumPy is required for sheet layout')
    placed = scene_scales()
    SHEETS.mkdir(parents=True, exist_ok=True)
    for folder, paths in groups.items():
        with tempfile.TemporaryDirectory(prefix='.p13-', dir=SHEETS) as temp:
            scratch = Path(temp)
            records = []
            for rel in paths:
                row = render_pair(ART / rel, OUT / rel, placed, scratch, len(records))
                if row is not None:
                    records.append(row)
            if records:
                subprocess.run([python, '-B', str(Path(__file__).resolve()), '--compose', str(scratch)],
                               input=json.dumps([folder, records]), text=True, check=True)
            else:
                (SHEETS / (folder.replace('/', '__') + '.png')).unlink(missing_ok=True)


if __name__ == '__main__':
    if '--compose' in sys.argv:
        group, data = json.load(sys.stdin)
        compose(group, data, Path(sys.argv[-1]))
    else:
        main()
