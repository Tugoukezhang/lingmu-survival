"""Blender -b -t 2 --factory-startup -P tools/blender/h2b_views.py -- before|after|far P00 ..."""
# // 12-12 (QT, precision round): Keep camera records and intermediate bakes out of Assets.
import gc
from pathlib import Path
import shutil
import subprocess
import sys
from unittest.mock import patch

import bpy
from mathutils import Vector, Matrix
import numpy as np

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
CHECK = HERE.parents[1] / 'art/raw/h2b_check'
TMP = CHECK / 'tmp'
TMP.mkdir(exist_ok=True, parents=True)
with patch.object(Path, 'mkdir'):
    import h2_review as h2
h2.CHECK = TMP


# // 12-12 (QT, precision round): Keep H2's original bake and sparse correction pass, never run its mesh replacement.
def far(code):
    import h2_precision
    import h2_far
    obj = h2.ROOT / 'art/lod1' / (h2.ASSETS[code] + '_lod1.obj')
    original = obj.read_bytes()
    h2_precision.bake(code)
    (TMP / (code + '_after.json')).write_text('{}', encoding='utf-8')
    h2_far.bind(code)
    # // 12-12 (QT, precision round): Verify every emitted record and preserve the checkout's CRLF after H2 writes LF.
    emitted = obj.read_bytes()
    assert emitted.splitlines() == original.splitlines()
    if emitted != original:
        normalized = emitted.replace(b'\n',b'\r\n')
        assert normalized == original
        obj.write_bytes(normalized)


# // 12-12 (QT, precision round): A broad diffuse key and fill let us read the original colours without specular glare. 建议
def render(code, phase):
    mesh, arm, clips = h2.load(h2.path(code))
    scene = bpy.context.scene
    arm.animation_data.action = clips['idle']
    scene.frame_set(round(clips['idle'].frame_range[0]))
    xyz = h2.vertices(mesh)
    faces = np.array([p.vertices[:] for p in mesh.data.polygons])
    uv = np.asarray([l.uv[:] for l in mesh.data.uv_layers.active.data]).reshape(-1, 3, 2)
    bind = np.asarray([v.co[:] for v in mesh.data.vertices])
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 8
    scene.cycles.max_bounces = 0
    scene.cycles.use_denoising = False
    scene.render.resolution_x = scene.render.resolution_y = 480
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGB'
    scene.view_settings.view_transform = 'Standard'
    scene.world = bpy.data.worlds.new('Cloud')
    scene.world.use_nodes = True
    world = scene.world.node_tree
    world.nodes['Background'].inputs['Color'].default_value = (.48, .58, .61, 1)
    world.links.new(world.nodes.new('ShaderNodeLightPath').outputs['Is Camera Ray'],
                    world.nodes['Background'].inputs['Strength'])
    camera = bpy.data.objects.new('QA', bpy.data.cameras.new('QA'))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type = 'ORTHO'
    files = sorted((h2.path(code).parent / 'Textures').glob('*.jpg'))
    tex = next(p for p in files if 'eyes_closed' not in p.name)
    closed = next((p for p in files if 'eyes_closed' in p.name), None)
    # // 12-12 (QT, precision round): Reprojection must always start from the original colour and stitch mask.
    if phase == 'before':
        if code == 'P00':
            files.append(next(tex.parent.glob('Resources/Plush/*_mask.png')))
        for f in files:
            if not (TMP / f.name).exists():
                shutil.copyfile(f, TMP / f.name)
    mat = bpy.data.materials.new('Matte review')
    mat.use_nodes = True
    nodes, link = mat.node_tree.nodes, mat.node_tree.links.new
    t = nodes.new('ShaderNodeTexImage')
    t.image = base = bpy.data.images.load(str(tex))
    bs = nodes['Principled BSDF']
    link(t.outputs['Color'], bs.inputs['Base Color'])
    link(t.outputs['Color'], bs.inputs['Emission Color'])
    bs.inputs['Emission Strength'].default_value = .66
    bs.inputs['Specular IOR Level'].default_value = 0
    bs.inputs['Roughness'].default_value = 1
    mesh.data.materials[0] = mat
    sun = bpy.data.objects.new('Light', bpy.data.lights.new('Light', 'SUN'))
    scene.collection.objects.link(sun)
    sun.data.energy = 1.28
    sun.data.angle = .02
    sun.data.use_shadow = False

    # // 12-12 (QT, precision round): The two upright rigs face -Y. Explicit bases keep the belly and crown views upright. 建议
    s = -1 if code in ('P04', 'P05') else 1
    h = np.ptp(xyz[:, 2])
    views = [(0,s,0),(-.76*s,s,.18),(-s,0,0),(0,-s,0),
             (0,.001*s,1),(0,.001*s,-1),(0,s,0),(0,s,0) if closed else (s,.9*s,.08),
             (.84*s,-s,.19),(s,.72*s,-.32),(.66*s,s,.39)]
    records = []
    for i, direction in enumerate(views):
        cam = Vector(direction).normalized()
        right = Vector((0,0,1)).cross(cam).normalized()
        up = cam.cross(right)
        axes = np.array([right, up, cam])
        local = xyz @ axes.T
        lo, hi = local.min(0), local.max(0)
        mid = (hi + lo) * .5
        width = max((hi - lo)[:2]) * 1.105
        if i in (6,7):
            z, ratio = {'P03':(.45,.80),'P05':(.62,.62),'B01':(.68,.64),
                        'P04':(.66,.75),'P06':(.50,.53)}.get(code,(.64,.72))
            upper = local[(xyz[:,2] > xyz[:,2].min()+.46*h) & (xyz[:,1]*s > np.median(xyz[:,1]*s))]
            mid[0] = np.mean(np.percentile(upper[:,0],[2,98]))
            mid[1] = lo[1]+z*h
            width = ratio*h
        t.image = bpy.data.images.load(str(closed)) if i == 7 and closed else base
        camera.data.ortho_scale = width
        camera.location = Vector(mid @ axes) + 4*cam
        camera.rotation_euler = Matrix(axes.T.tolist()).to_euler()
        sun.rotation_euler = (-cam + right*.58 - up*.82).to_track_quat('-Z','Y').to_euler()
        scene.render.filepath = str(TMP / f'{code}_{i}.png')
        bpy.ops.render.render(write_still=True)
        records.append(np.c_[axes, -mid, np.full(3, width)])
    if phase == 'before':
        np.savez(TMP / f'{code}.npz', xyz=xyz, faces=faces, bind=bind, uv=uv, cameras=records)
    else:
        with np.load(TMP / f'{code}.npz') as prev:
            for key, val in dict(xyz=xyz, faces=faces, bind=bind, uv=uv, cameras=records).items():
                assert np.allclose(prev[key], val, atol=1e-6), key
    # // 12-12 (QT, precision round): Tile only real renders. Last cell shows the pet at exploration distance. 建议
    dst = CHECK / (h2.ASSETS[code]+'_'+phase+'.png')
    subprocess.run(['python','-B','-c', """
from PIL import Image
from pathlib import Path
import sys
src, code, target = sys.argv[1:]
for i in range(11):
    with Image.open(Path(src)/f'{code}_{i}.png') as tile:
        w = tile.width
        if not i:
            sheet = Image.new('RGB',(4*w,3*w),tile.getpixel((0,0)))
        sheet.paste(tile,(i%4*w,i//4*w))
        if i == 10:
            sheet.paste(tile.resize((160,160),Image.Resampling.LANCZOS),(3*w+160,2*w+160))
sheet.save(target)
""", str(TMP), code, str(dst)], check=True)
    print('H2B plate', dst.name, flush=True)


# // 12-12 (QT, precision round): Release each FBX before touching the next animal.
if __name__ == '__main__':
    phase, *codes = sys.argv[sys.argv.index('--')+1:]
    assert phase in ('before','after','far')
    for code in codes:
        if phase == 'far':
            far(code)
        else:
            render(code, phase)
        bpy.ops.wm.read_factory_settings(use_empty=True)
        gc.collect()
