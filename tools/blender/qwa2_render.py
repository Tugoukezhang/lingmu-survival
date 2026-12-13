"""Render twelve phases on the imported FBX; the second pair of rows repeats them in three-quarter view."""
# // 12-13 (QW, owner feedback): Only snapshot evaluated, skinned geometry. Never re-export a review mesh or render to a project asset.
import csv
import os
from pathlib import Path
import subprocess
import sys
import time

BASE = Path(__file__).resolve().parents[2]
CHECK = BASE / 'art/raw/qwa2_check'


# // 12-13 (QW, owner feedback): Check both limits before launch. If Windows blocks tasklist, enumerate the same process list with psutil. 建议
def launch(codes):
    import psutil
    import imageio_ffmpeg
    blender = Path(os.environ['FBX_IO']).parents[3] / 'blender.exe'
    while True:
        if psutil.virtual_memory().available > 1536*2**20:
            tasks = subprocess.run(['tasklist', '/fi', 'imagename eq blender.exe', '/fo', 'csv', '/nh'], capture_output=True)
            active = (tasks.stdout.lower().count(b'blender.exe') if tasks.returncode == 0 else
                      sum((p.info['name'] or '').lower() == 'blender.exe' for p in psutil.process_iter(['name'])))
            free = psutil.virtual_memory().available/2**20
            if free > 1536 and active < 2:
                break
        time.sleep(.5)
    print('Blender processes:', active, 'available MiB:', round(free), flush=True)
    cmd = [str(blender), '-b', '--factory-startup', '-t', '2', '--disable-autoexec', '--python-exit-code', '2',
           '-P', str(Path(__file__).resolve()), '--', imageio_ffmpeg.get_ffmpeg_exe(), *codes]
    with (CHECK/'review.log').open('wb') as log:
        subprocess.run(cmd, cwd=CHECK, stdout=log, stderr=subprocess.STDOUT, check=True)


# // 12-13 (QW, owner feedback): Stage one pet and a downsampled copy of its own albedo under a fixed orthographic lens. 建议
def render(version, code, ffmpeg, take=None):
    import bpy
    from math import radians
    from mathutils import Matrix
    src, = (BASE/'unity/Assets/Art/Characters').glob(code+'*/P0*.fbx')
    path = CHECK/version/src.name
    texture = next(p for p in (src.parent/'Textures').glob('*.jpg') if 'closed' not in p.stem)
    surface = CHECK/(code+'_surface.png')
    if not surface.exists():
        subprocess.run([ffmpeg, '-loglevel', 'error', '-threads', '1', '-i', str(texture), '-vf', 'scale=768:768',
                        '-frames:v', '1', str(surface)], check=True)
    # // 12-13 (QW, owner feedback): Use take endpoints, never the trailing keys on the armature object's constant channels. 建议
    if version == 'before':
        with (path.parent/(code+'.csv')).open(encoding='utf-8-sig') as stream:
            rows = list(csv.DictReader(stream))
        if not take and all((path.parent/(code+'_'+row['take']+'.jpg')).exists() for row in rows):
            return
    else:
        import numpy as np
        with np.load(CHECK/(code+'.npz')) as data:
            rows = [dict(take=s, fps=int(data['fps']), frames=int(data[s+'_times'][-1])+1,
                         loop=s in ('idle','walk','run','eat','sleep','look_around','swim','dizzy_idle'))
                    for s in data['names'].tolist()]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.fps = int(rows[0]['fps'])
    bpy.ops.import_scene.fbx(filepath=str(path), use_image_search=False, anim_offset=0)
    arm, = [o for o in sc.objects if o.type == 'ARMATURE']
    skin, = [o for o in sc.objects if o.type == 'MESH']
    acts = {a.name.split('|')[-1]: a for a in bpy.data.actions}
    assert set(acts) == {r['take'] for r in rows}, list(acts)
    skin.hide_render = True
    mat = bpy.data.materials.new('Review')
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    tex = nodes.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(str(surface))
    bsdf = nodes.get('Principled BSDF')
    for slot in ('Base Color', 'Emission Color'):
        mat.node_tree.links.new(tex.outputs[0], bsdf.inputs[slot])
    bsdf.inputs['Roughness'].default_value = .95
    bsdf.inputs['Emission Strength'].default_value = .64
    bsdf.inputs['Specular IOR Level'].default_value = 0
    skin.data.materials.clear()
    skin.data.materials.append(mat)
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = 2
    sc.cycles.max_bounces = 0
    sc.cycles.use_denoising = False
    sc.render.resolution_x, sc.render.resolution_y = 1536, 800
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'JPEG'
    sc.render.image_settings.quality = 94
    sc.world = bpy.data.worlds.new('Studio')
    sc.world.color = (.52, .59, .61)
    sc.world.cycles.sampling_method = 'NONE'
    light = bpy.data.lights.new('Light', 'SUN')
    light.energy = 1.65
    light.angle = 0
    sun = bpy.data.objects.new('Sun', light)
    sc.collection.objects.link(sun)
    sun.rotation_euler = (.62, -.4, -.2)
    cam = bpy.data.objects.new('Camera', bpy.data.cameras.new('Camera'))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = 11.7
    cam.location = (0, -10, 0)
    cam.rotation_euler.x = radians(90)
    # // 12-13 (QW, owner feedback): Keep both views at the same scale for every phase; include the landing of non-looping takes. 建议
    up = code in ('P04', 'P05')
    for row in rows:
        name = row['take']
        # // 12-13 (QW, owner feedback): Recheck one contact sheet without touching the animation or re-rendering every other take.
        if take and name != take:
            continue
        sc.render.filepath = str(path.parent/(code+'_'+name+'.jpg'))
        arm.animation_data.action = acts[name]
        copies = []
        for i in range(12):
            t = (int(row['frames'])-1)*i/(12 if int(row['loop']) else 11)
            sc.frame_set(int(t), subframe=t-int(t))
            graph = bpy.context.evaluated_depsgraph_get()
            body = skin.evaluated_get(graph)
            mesh = bpy.data.meshes.new_from_object(body, depsgraph=graph)
            for view in (0, 1):
                shot = bpy.data.objects.new('pose', mesh)
                sc.collection.objects.link(shot)
                x = (i%6-2.5)*1.95
                # // 12-13 (QW, owner feedback): Leave room for the cap as the shark topples forward, with the same fixed shift for both versions. 建议
                if code == 'P04' and name == 'defeat_02':
                    x -= .16
                z = (1.5-i//6-view*2)*1.5234375 - .57
                angle = (90 if up else -90) + view*(-49)
                shot.matrix_world = (Matrix.Translation((x, 0, z)) @ Matrix.Rotation(radians(11*view), 4, 'X')
                                     @ Matrix.Rotation(radians(angle), 4, 'Z') @ body.matrix_world)
                copies.append(shot)
        bpy.ops.render.render(write_still=True)
        meshes = {obj.data for obj in copies}
        for obj in copies:
            bpy.data.objects.remove(obj, do_unlink=True)
        for mesh in meshes:
            bpy.data.meshes.remove(mesh)
        print('SHEET', version, code, name, flush=True)


# // 12-13 (QW, owner feedback): A single CPU process avoids six startup spikes. Unload every mesh before processing the next pet.
if __name__ == '__main__':
    if '--' in sys.argv:
        import bpy
        import gc
        sys.path.insert(0, str(Path(__file__).resolve().parent))
        from qwa2_motion import bake
        ff, *codes = sys.argv[sys.argv.index('--')+1:]
        for code in codes:
            render('before', code, ff)
            bpy.ops.wm.read_factory_settings(use_empty=True)
        for code in codes:
            bake(code)
            gc.collect()
        for code in codes:
            render('after', code, ff)
            bpy.ops.wm.read_factory_settings(use_empty=True)
    else:
        launch(sys.argv[1:])
