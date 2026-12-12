"""H2 • Blender 4.2 -b --factory-startup -P tools/blender/h2_review.py -- before|after P03 ...
Run from the checkout. Each plate reads left to right: front, three-quarter, side, back,
face, worst frame, side of the original worst frame for comparison, phone-sized three-quarter.
"""
# // 12-12 (QT, precision round): Keep evidence and temporary renders outside Assets.
import gc
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
ROOT = HERE.parents[1]
BASE = ROOT / 'unity/Assets/Art/Characters'
CHECK = ROOT / 'art/raw/h2_check'
CHECK.mkdir(parents=True, exist_ok=True)
ASSETS = {p.name[:3]: p.name for p in BASE.iterdir() if p.is_dir() and p.name.startswith(('P0', 'B01_fog'))}


def path(code):
    return BASE / ASSETS[code] / (ASSETS[code] + '.fbx')


# // 12-12 (QT, precision round): Measure the imported skinned mesh, including non-identity model axes.
def load(src):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(src), use_image_search=False)
    mesh, = [o for o in bpy.data.objects if o.type == 'MESH']
    arm, = [o for o in bpy.data.objects if o.type == 'ARMATURE']
    clips = {a.name.split('|')[-1].split('.')[0]: a for a in bpy.data.actions}
    assert len(clips) == len(bpy.data.actions) and 'idle' in clips
    arm.animation_data_create()
    return mesh, arm, clips


def vertices(obj, posed=True):
    ev = obj.evaluated_get(bpy.context.evaluated_depsgraph_get()) if posed else obj
    data = ev.data
    p = np.empty(3 * len(data.vertices), np.float32)
    data.vertices.foreach_get('co', p)
    m = np.asarray(ev.matrix_world)
    return p.reshape(-1, 3) @ m[:3, :3].T + m[:3, 3]


def length(v):
    return np.sqrt(np.einsum('...i,...i->...', v, v))


# // 12-12 (QT, precision round): The largest starbear island is the head. Test nearby surfaces too.
def parts(v, faces, edges):
    parent = list(range(len(v)))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for a, b in edges.tolist():
        parent[find(a)] = find(b)
    _, label, n = np.unique([find(i) for i in parent], return_inverse=True, return_counts=True)
    lab = label[faces[:, 0]]
    return [(np.flatnonzero(label == k), faces[lab == k]) for k in np.argsort(-n)]


def islands(v, groups):
    result = []
    bodies = [(i, BVHTree.FromPolygons(v.tolist(), f.tolist(), all_triangles=True))
              for i, (ids, f) in enumerate(groups) if len(ids) >= .005 * len(v)]
    for i, (ids, f) in enumerate(groups):
        xyz = v[ids]
        row = dict(vertices=len(ids), triangles=len(f), center=xyz.mean(0).round(5).tolist())
        if len(ids) < .005 * len(v):
            gaps = [min(tree.find_nearest(p)[3] for p in xyz) for j, tree in bodies]
            row.update(closest=bodies[int(np.argmin(gaps))][0], gap=min(gaps),
                       gap_to_largest=gaps[0], flagged=bool(min(length(v[groups[0][0]] - p).min()
                       for p in xyz) > .04 * np.ptp(v[:, 2])))
        result.append(row)
    return result


# // 12-12 (QT, precision round): Dual reference only on arms-out rigs, retain single-reference numbers as well.
def measure(code, mesh, arm, clips):
    scene = bpy.context.scene
    edges = np.array([e.vertices[:] for e in mesh.data.edges])
    faces = np.array([f.vertices[:] for f in mesh.data.polygons])
    assert faces.shape[1] == 3
    a, b = edges.T
    bind = vertices(mesh, False)
    arm.animation_data.action = clips['idle']
    scene.frame_set(round(clips['idle'].frame_range[0]))
    rest = vertices(mesh)
    floor, height = rest[:, 2].min(), np.ptp(rest[:, 2])
    idle_len = length(rest[a] - rest[b])
    bind_len = length(bind[a] - bind[b])
    both = code in ('P04', 'P05')
    ref = np.maximum(bind_len, idle_len) if both else idle_len
    ref[ref <= 1e-6] = np.inf
    groups = parts(bind, faces, edges)
    report = dict(triangles=len(faces), vertices=len(bind), bones=len(arm.data.bones),
                  materials=[m.name for m in mesh.data.materials], reference='both' if both else 'idle',
                  islands=islands(bind, groups), clips={})
    report['flagged'] = sum(x.get('flagged', False) for x in report['islands'])
    # // 12-12 (QT, precision round): Track each flagged ornament against its actual support through the entire motion.
    anchors = {i:part['closest'] for i,part in enumerate(report['islands']) if part.get('flagged')}
    print('H2', code, len(faces), 'triangles', len(groups), 'parts', report['flagged'], 'flagged', flush=True)
    highest = np.zeros(len(a))
    for name, act in sorted(clips.items()):
        arm.animation_data.action = act
        lo, hi = [round(t) for t in act.frame_range]
        peak, minimum, maximum = 0., np.inf, -np.inf
        # // 12-12 (QT, precision round): Disconnected sewn layers can intersect at the attachment. Log those separately.
        maxima = np.zeros(len(a))
        contacts = []
        previous, speed = None, []
        gaps = dict.fromkeys(anchors,0.)
        face_ids = faces.tolist()
        component = np.zeros(len(bind), int)
        for k, (ids, _) in enumerate(groups):
            component[ids] = k
        shell = component[faces[:, 0]]
        for frame in range(lo, hi+1):
            scene.frame_set(frame)
            p = vertices(mesh)
            tree = BVHTree.FromPolygons(p.tolist(), face_ids, all_triangles=True)
            hit = np.asarray(tree.overlap(tree), int).reshape(-1, 2)
            if len(hit):
                left, right = hit[hit[:, 0] < hit[:, 1]].T
                separate = ~(faces[left,:,None] == faces[right,None,:]).any((1,2))
                same = shell[left] == shell[right]
                contacts.append([int(np.sum(separate & same)), int(np.sum(separate & ~same))])
            else:
                contacts.append([0, 0])
            del tree
            if anchors:
                surface = {j:BVHTree.FromPolygons(p.tolist(),groups[j][1].tolist(),all_triangles=True)
                           for j in set(anchors.values())}
                for k,j in anchors.items():
                    gap = min(surface[j].find_nearest(v)[3] for v in p[groups[k][0]])/height
                    gaps[k] = max(gaps[k], float(gap))
                del surface
            # // 12-12 (QT, precision round): Match the pet_qa.py planted-vertex speed so Stride can be compared without Unity.
            if name in ('walk','run'):
                if previous is not None:
                    planted = (p[:,2]<floor+.012*height) & (previous[:,2]<floor+.012*height)
                    speed.extend((previous[planted,1]-p[planted,1])*(-1 if both else 1)/height)
                previous = p
            ground = (p[:, 2].min()-floor) / height
            minimum, maximum = min(minimum, ground), max(maximum, ground)
            dist = length(p[a] - p[b])
            maxima = np.maximum(maxima, dist)
            ratio = dist/ref
            i = int(ratio.argmax())
            if ratio[i] > peak:
                peak, worst, index = ratio[i], frame, i
        highest = np.maximum(highest, maxima/ref)
        bad = np.where(maxima/ref > 1.8)[0]
        row = dict(start=lo, end=hi, peak=float(peak), frame=worst, edge=edges[index].tolist(),
                   idle_only=float(np.max(maxima/np.where(idle_len>1e-6, idle_len, np.inf))),
                   bind_only=float(np.max(maxima/np.where(bind_len>1e-6, bind_len, np.inf))),
                   over=len(bad), floor_min=float(minimum), floor_max=float(maximum))
        if gaps:
            row['max_attachment_gap_H'] = gaps
        if len(speed)>20:
            row['stride_Hps'] = float(np.median(speed)*scene.render.fps/scene.render.fps_base)
        row['contacts_max'] = np.max(contacts, axis=0).tolist()
        row['contacts_mean'] = np.mean(contacts, axis=0).round(2).tolist()
        report['clips'][name] = row
        print(' ', name, lo, hi, round(peak, 5), worst, 'over', len(bad), flush=True)
    report['worst'] = max(report['clips'], key=lambda k: report['clips'][k]['peak'])
    report['bad'] = [[int(a[i]), int(b[i]), float(highest[i])] for i in np.where(highest>1.8)[0]]
    return report, rest


# // 12-12 (QT, precision round): Render the untouched albedo in Cycles under the same soft light for both passes. 建议
def render(code, mesh, arm, clips, report, rest, phase):
    scene = bpy.context.scene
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
    tex = next(x for x in (path(code).parent / 'Textures').glob('*.jpg') if 'eyes_closed' not in x.name)
    mat = bpy.data.materials.new('Review only')
    mat.use_nodes = True
    nodes, link = mat.node_tree.nodes, mat.node_tree.links.new
    t = nodes.new('ShaderNodeTexImage')
    t.image = bpy.data.images.load(str(tex), check_existing=True)
    bs = nodes['Principled BSDF']
    link(t.outputs['Color'], bs.inputs['Base Color'])
    link(t.outputs['Color'], bs.inputs['Emission Color'])
    bs.inputs['Emission Strength'].default_value = .64
    bs.inputs['Specular IOR Level'].default_value = 0
    bs.inputs['Roughness'].default_value = 1
    mesh.data.materials[0] = mat
    sun = bpy.data.objects.new('Light', bpy.data.lights.new('Light', 'SUN'))
    scene.collection.objects.link(sun)
    sun.data.energy = 1.23
    sun.data.angle = .15
    sun.data.use_shadow = False
    sign = -1 if code in ('P04', 'P05') else 1
    h = np.ptp(rest[:, 2])
    first = json.loads((CHECK / (code + '_before.json')).read_text(encoding='utf-8'))
    views = [(0, sign, 0), (-.76*sign, sign, .18), (-sign, 0, 0), (0, -sign, 0),
             (-.18*sign, sign, .04), (-.92*sign, sign, .15), (-sign, .07*sign, .02)]
    with tempfile.TemporaryDirectory(dir=CHECK) as tmp:
        for i, direction in enumerate(views):
            selected = first if i == 6 else report
            name = 'idle' if i < 5 else selected['worst']
            arm.animation_data.action = clips[name]
            scene.frame_set(round(clips[name].frame_range[0]) if i < 5 else selected['clips'][name]['frame'])
            xyz = vertices(mesh)
            cam = Vector(direction).normalized()
            right = Vector((0,0,1)).cross(cam).normalized()
            up = cam.cross(right)
            axes = np.array([right, up, cam])
            local = xyz @ axes.T
            lo, hi = local.min(0), local.max(0)
            mid = (hi + lo) * .5
            width = max((hi - lo)[:2]) * 1.105
            if i == 4:
                z, ratio = {'P03':(.49,.70),'P05':(.655,.61),'B01':(.68,.55),
                            'P04':(.66,.82),'P06':(.595,.66)}.get(code,(.64,.77))
                upper = local[(xyz[:,2] > rest[:,2].min()+.46*h) & (xyz[:,1]*sign > np.median(xyz[:,1]*sign))]
                mid[0] = np.mean(np.percentile(upper[:,0],[2,98]))
                mid[1] = lo[1]+z*h
                width = ratio*h
            camera.data.ortho_scale = width
            camera.location = Vector(mid @ axes) + 4*cam
            camera.rotation_euler = (-cam).to_track_quat('-Z','Y').to_euler()
            sun.rotation_euler = (-cam + right*.58 - up*.82).to_track_quat('-Z','Y').to_euler()
            scene.render.filepath = str(Path(tmp)/f'{i}.png')
            bpy.ops.render.render(write_still=True)
        # // 12-12 (QT, precision round): Only resize and tile real Blender renders, with no paint or markup. 建议
        dst = CHECK / (ASSETS[code]+'_'+phase+'.png')
        subprocess.run(['python', '-B', '-c', """
from PIL import Image
from pathlib import Path
import sys
src=Path(sys.argv[1])
with Image.open(src/'0.png') as tile:
    w=tile.width
    sheet=Image.new('RGB',(4*w,2*w),tile.getpixel((0,0)))
for i in range(7):
    with Image.open(src/f'{i}.png') as tile:
        sheet.paste(tile,(i%4*w,i//4*w))
        if i==1:
            sheet.paste(tile.resize((160,160),Image.Resampling.LANCZOS),(3*w+160,w+160))
sheet.save(sys.argv[2])
""", tmp, str(dst)], check=True)
    print('H2 plate', dst.name, flush=True)


# // 12-12 (QT, precision round): Re-import the actual deliverable before signing off.
def review(code, phase, src=None):
    mesh, arm, clips = load(src or path(code))
    report, rest = measure(code, mesh, arm, clips)
    (CHECK / f'{code}_{phase}.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
    render(code, mesh, arm, clips, report, rest, phase)
    return report


if __name__ == '__main__':
    phase, *codes = sys.argv[sys.argv.index('--')+1:]
    for code in codes:
        review(code, phase)
        bpy.ops.wm.read_factory_settings(use_empty=True)
        gc.collect()
