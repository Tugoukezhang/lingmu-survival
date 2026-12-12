"""Blender -b --factory-startup -t 2 -P tools/blender/g5c_people.py -- dump|poses|portrait|blink [B01 ...]"""
# // 12-12 (QT, precision round): Use the H1 take aliases, G5 matte and a reduced JPEG decode in each proof folder.
import gc
from math import radians, sin, cos
from pathlib import Path
import runpy
import sys

import bpy
from mathutils import Vector
import numpy as np

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from g5_portraits import matte
from h1_people import MODELS, load, pose, source, prepare, host

OUT = HERE.parents[1] / 'art/raw/g5c_check'
# // 12-12 (QT, precision round): Angle each original pose to show both eyes and the open hand below the hair. 建议
CHOICES = {
    'B01': ('happy', 53, 17),
    'B02': ('idle', 110, 21),
    'B03': ('idle', 110, 23),
    'B11': ('happy', 42, 17),
}


# // 12-12 (QT, precision round): Keep the face camera and UV dump tied to the same resident FBX.
def dump(path, folder):
    saved = sys.argv
    try:
        for script, args in [('face_render.py', [folder, folder/'source.png']), ('dump_mesh.py', [folder/'mesh.npz'])]:
            sys.argv = [script, '--', str(path), *map(str, args)]
            runpy.run_path(str(HERE / script))
    finally:
        sys.argv = saved


# // 12-12 (QT, precision round): Keep a shared projected height and baseline across different greetings. 建议
def capture(mesh, xyz, tex, dst, height, yaw, tilt, phone=False):
    scene = bpy.context.scene
    ray = Vector((-sin(radians(yaw))*cos(radians(tilt)), -cos(radians(yaw))*cos(radians(tilt)), sin(radians(tilt))))
    right = Vector((0, 0, 1)).cross(ray).normalized()
    up = ray.cross(right)
    cam = scene.camera
    if not cam:
        cam = bpy.data.objects.new('Camera', bpy.data.cameras.new('Camera'))
        scene.collection.objects.link(cam)
        scene.camera = cam
    cam.rotation_euler = (-ray).to_track_quat('-Z', 'Y').to_euler()
    size = np.ptp(xyz[:, 2])
    if phone:
        # // 12-12 (QT, precision round): SceneKit.MakeCamera vertical FOV and town height at the requested distance.
        cam.data.type = 'PERSP'
        cam.data.sensor_fit = 'VERTICAL'
        cam.data.angle_y = radians(50)
        cam.location = Vector((xyz.max(0) + xyz.min(0)) / 2) + ray * (4 * size / 1.3)
    else:
        cam.data.type = 'ORTHO'
        x, y, z = (xyz @ np.array(v) for v in (right, up, ray))
        span = max(np.ptp(y)/.954, np.ptp(x)*1.58)
        cam.data.ortho_scale = span
        cam.location = right * ((max(x)+min(x))/2) + up * (min(y)+.48*span) + ray * (z.mean()+4*size)
    mesh.data.materials.clear()
    mesh.data.materials.append(matte(tex, ray, right, up))
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 2 if height < 500 else 8
    scene.cycles.max_bounces = 0
    scene.cycles.use_denoising = scene.cycles.use_adaptive_sampling = False
    scene.render.resolution_x = 450 if phone else height * 2 // 3
    scene.render.resolution_y = height
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.view_settings.view_transform = 'Standard'
    scene.render.filepath = str(dst)
    bpy.ops.render.render(write_still=True)


# // 12-12 (QT, precision round): Sample the available greeting and idle clips before choosing the dialogue pose. 建议
def render(name, mode):
    path = source(name)
    folder = OUT/name
    # // 12-12 (QT, precision round): Decode original JPEGs at phone size even when the source retains its full PC atlas.
    folder.mkdir(parents=True, exist_ok=True)
    tex = prepare(name, folder)
    if mode == 'dump':
        dump(path, folder)
        return
    arm, mesh, actions = load(name, path, tex)
    if mode == 'poses':
        for take, f in [('idle', 0), ('idle', 110), *[('happy', n) for n in (7, 16, 24, 34, 42, 49, 56, 68, 76)]]:
            capture(mesh, pose(arm, mesh, actions[take], f), tex, folder/f'{take}{f}.png', 252, 24, 3)
    elif mode == 'portrait':
        take, f, yaw = CHOICES[name[:3]]
        capture(mesh, pose(arm, mesh, actions[take], f), tex, OUT/f'{name}.png', 1536, yaw, 0)
    elif mode == 'blink':
        # // 12-12 (QT, precision round): Review at the raised part of idle so that the forelock does not obscure the eyes. 建议
        xyz = pose(arm, mesh, actions['idle'], 110)
        closed = tex
        if name != 'B01_npc_granny':
            file, = (path.parent/'Textures').glob('*_eyes_closed.jpg')
            dest = folder/'closed'
            dest.mkdir(exist_ok=True)
            host('resize', dest, file)
            closed = dest/'source.png'
        for state, image in [('open', tex), ('closed', closed)]:
            capture(mesh, xyz, image, folder/f'front_{state}.png', 1536, 0, 0)
            capture(mesh, xyz, image, folder/f'town_{state}.png', 900, 34, 30, True)


if __name__ == '__main__':
    job, *ids = sys.argv[sys.argv.index('--')+1:]
    for model in MODELS[1:]:
        if not ids or model[:3] in ids:
            render(model, job)
            bpy.ops.wm.read_factory_settings(use_empty=True)
            gc.collect()
