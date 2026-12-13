"""blender -b -t 2 --factory-startup -P tools/blender/qwv_review.py -- base|preview|final [P00 ...]"""
# // 12-13 (QW, owner feedback): Refer to the same painted lighting and idle camera as the shipping pet renders.
import sys
import csv
import json
from pathlib import Path
import gc
from math import cos, radians, sin
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0, str(Path(__file__).parent))
import g5_portraits as g5
from anim_v4_fbx import AnimationFile, child, SECOND

OUT = g5.ROOT / 'art/raw/qwv_check'
ART = g5.ROOT / 'unity/Assets/Art/Characters'


# // 12-13 (QW, owner feedback): Separate designed seams from new contacts. Compare all trim triangles with the body and with other trims at every whole frame. 建议
def contacts(mesh, key, sc, arm, actions, duration):
    # // 12-13 (QW, owner feedback): Compare the two meshes on the same A2 controller without overwriting the old proof.
    report = OUT/'r2'/('before' if mode=='before' else 'after')
    report.mkdir(exist_ok=True,parents=True)
    info = json.loads(((report if mode=='before' else OUT)/(key+'.json')).read_text())
    start = info['base']
    groups = {g.index: g.name.split(':')[-1] for g in mesh.vertex_groups}
    face = np.array([p.vertices[:] for p in mesh.data.polygons])
    body = face[:start].tolist()
    added = face[start:].tolist()
    tag = np.empty(len(mesh.data.vertices),object)
    for v in mesh.data.vertices:
        tag[v.index] = groups[max(v.groups,key=lambda g:g.weight).group]
    for group,a,b in info['parts']:
        tag[a:b] = group
    assert len(face)==info['total']
    names = tag[face[:,0]]
    pairs = {n:i for i,n in enumerate(sorted(set(names)))}
    index = np.array([pairs[n] for n in names])
    def collisions(data):
        xyz = np.empty(len(tag)*3,'f')
        data.vertices.foreach_get('co',xyz)
        vertices = xyz.reshape(-1,3).tolist()
        coat = BVHTree.FromPolygons(vertices,body,all_triangles=True)
        trim = BVHTree.FromPolygons(vertices,added,all_triangles=True)
        found = set()
        for a,b in trim.overlap(coat):
            found.add((int(index[start+a]),int(index[b])))
        for a,b in trim.overlap(trim):
            if index[start+a]<index[start+b]:
                found.add((int(index[start+a]),int(index[start+b])))
        return found
    def sample():
        return collisions(mesh.evaluated_get(bpy.context.evaluated_depsgraph_get()).data)
    known = collisions(mesh.data) | sample()
    labels = list(pairs)
    with (report/(key+'_contacts.csv')).open('w',newline='',encoding='utf-8-sig') as f:
        writer = csv.writer(f)
        writer.writerow(['动作','帧数','新增交叠组','帧号（从零起）'])
        for act,action in sorted(actions.items()):
            arm.animation_data.action = action
            begin = round(action.frame_range[0])
            end = begin + duration[act]
            hits = {}
            for frame in range(begin,end+1):
                sc.frame_set(frame)
                for a,b in sample()-known:
                    hits.setdefault(labels[a]+' / '+labels[b],[]).append(frame-begin)
            for name,frames in sorted(hits.items()):
                writer.writerow([act,end-begin+1,name,' '.join(map(str,frames))])
            if not hits:
                writer.writerow([act,end-begin+1,'',''])
            print('BVH',key,act,len(hits),flush=True)

# // 12-13 (QW, owner feedback): Render one real skinned mesh per process step, including the two reversed bipeds. 建议
def subject(name, mode):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    evolved = mode != 'base'
    key = name + ('_evo' if evolved else '')
    target = OUT / key
    target.mkdir(exist_ok=True, parents=True)
    # // 12-13 (QW, owner feedback): Preserve a frozen pre-edit copy so baseline scans work while fitting the new pieces.
    folder = OUT/'r2/before' if mode=='before' else ART / key
    bpy.ops.import_scene.fbx(filepath=str(folder / (key + '.fbx')), use_image_search=False)
    mesh, = [o for o in bpy.data.objects if o.type == 'MESH']
    arm, = [o for o in bpy.data.objects if o.type == 'ARMATURE']
    actions = {a.name.split('|')[-1].split('.')[0]: a for a in bpy.data.actions}
    sc = bpy.context.scene
    # // 12-13 (QW, owner feedback): Ignore constant object keys outside FBX LocalTime when sampling the idle and locomotion ranges.
    source = AnimationFile(ART/name/(name+'.fbx'))
    duration = {take.props[0].decode().split('|')[-1].split('.')[0]:round(child(take,b'LocalTime').props[1]*sc.render.fps/SECOND)
                for take in source.takes if take.id==b'Take'}
    del source
    # // 12-13 (QW, owner feedback): Drive the grown skin directly with the original clips, including any final QW-A2 takes supplied at recheck.
    if evolved:
        before = set(bpy.data.objects)
        own = set(bpy.data.actions)
        bpy.ops.import_scene.fbx(filepath=str(ART/name/(name+'.fbx')), use_image_search=False)
        actions = {a.name.split('|')[-1].split('.')[0]:a for a in bpy.data.actions if a not in own}
        for obj in set(bpy.data.objects)-before:
            bpy.data.objects.remove(obj, do_unlink=True)
    arm.animation_data_create().action = actions['idle']
    sc.frame_set(round(actions['idle'].frame_range[0]))
    # // 12-13 (QW, owner feedback): Never lose a previously unseen take just because it is absent in the old evolution file.
    assert set(actions)==set(duration), (key,set(actions)^set(duration))
    if mode in ('before','contact'):
        contacts(mesh,key,sc,arm,actions,duration)
        return
    tex, = [t for t in (folder / 'Textures').glob('*.png' if evolved else '*.jpg') if 'eyes_closed' not in t.name]
    mesh.data.materials.clear()
    g5.pet_normals(mesh.data)
    camera = bpy.data.objects.new('QWV', bpy.data.cameras.new('QWV'))
    sc.collection.objects.link(camera)
    sc.camera = camera
    camera.data.type = 'ORTHO'
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.max_bounces = 0
    sc.cycles.use_denoising = sc.cycles.use_adaptive_sampling = False
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.view_settings.view_transform = 'Standard'
    x, z, depth, width, yaw, pitch, offset, row = g5.VIEWS[name]
    sign = 1 if depth > 0 else -1
    def coords():
        obj = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
        return np.array([tuple(obj.matrix_world @ v.co) for v in obj.data.vertices])
    idle = coords()
    if not evolved:
        np.save(target / 'bind.npy', idle)
    height = np.ptp(idle[:, 2])
    print('QWV', key, 'idle', idle.min(0), idle.max(0), flush=True)

    # // 12-13 (QW, owner feedback): Fit all tips in landscape proof cells, with a fixed scale between matching forms. 建议
    def lens(turn, tilt):
        a, b = radians(turn), radians(tilt)
        view = Vector((sign*sin(a)*cos(b), sign*cos(a)*cos(b), sin(b)))
        right = Vector((0, 0, 1)).cross(view).normalized()
        up = view.cross(right)
        camera.rotation_euler = (-view).to_track_quat('-Z', 'Y').to_euler()
        mesh.data.materials.clear()
        mat, _ = g5.pet_matte(tex, view, right, up)
        mesh.data.materials.append(mat)
        return np.array([right, up, view])
    def shoot(title, n, scale, centre, samples=3):
        camera.location = Vector(centre) + camera.rotation_euler.to_matrix() @ Vector((0, 0, 5))
        camera.data.ortho_scale = scale
        sc.render.resolution_x = sc.render.resolution_y = n
        sc.cycles.samples = samples
        sc.render.filepath = str(target / (title + '.png'))
        bpy.ops.render.render(write_still=True)
    for i, ang in enumerate((0, yaw, 90, 180)):
        axes = lens(ang, 4)
        box = idle @ axes.T
        mid = (box.min(0) + box.max(0)) / 2
        # // 12-13 (QW, owner feedback): A root scale key can cancel the FBX import unit. Compare both standing bodies at the explicit display size. 建议
        unit = 1
        if evolved:
            scale = json.loads((OUT/(key+'.json')).read_text())['height']
            base = np.load(OUT/name/'bind.npy')
            unit = height / (np.ptp(base[:,2])*scale)
        # // 12-13 (QW, owner feedback): Keep the base camera span used by the paired sheet as well as the extra clearance for new crests. 建议
        mid[1] = box[:, 1].min() + (.68 if evolved else .63)*unit
        shoot('view' + str(i), 384, (1.54 if evolved else 1.48)*unit, mid @ axes)
    if not evolved:
        return

    # // 12-13 (QW, owner feedback): Use the original yaw, tilt, framing and supersampling. Widen only to protect the new crests. 建议
    axes = lens(yaw, pitch)
    bounds = idle @ axes.T
    mid = (bounds.min(0) + bounds.max(0)) / 2
    shoot('full', 640, np.ptp(bounds[:, :2], axis=0).max()*1.12, mid @ axes, 8)
    base = np.load(OUT / name / 'bind.npy')
    face = (base.max(0) + base.min(0)) / 2 + np.array([-sign*x, depth, z-.5]) * np.ptp(base[:, 2])
    closest = np.argpartition(np.linalg.norm(base-face,axis=1),12)[:12]
    face = idle[closest].mean(0)
    eye = face @ axes.T
    skull = bounds[(idle[:, 2] > face[2] - .13) & (idle[:, 1]*sign > (-.22 if sign < 0 else -.06))]
    # // 12-13 (QW, owner feedback): The cropped portrait should end on the pendant, above the paws. Keep ear tips in frame. 建议
    span = max(width*height, (skull[:, 1].max()-eye[1])/.43, np.ptp(skull[:, 0])/.91)
    if name=='P00_fox':
        span = .865*height
    eye[0] = np.clip(eye[0]-span*offset, skull[:, 0].max()-.46*span, skull[:, 0].min()+.46*span)
    eye[1] = max(eye[1]+(row-.5)*span, skull[:, 1].max()-.445*span)
    if name=='P00_fox':
        eye[1] = skull[:, 1].max()-.445*span
    if name in ('P00_fox','P02_pup','P06_shadecat'):
        camera.data.clip_end = 5 + .38*height
    shoot('bust', 1024, span, eye @ axes, 8)
    camera.data.clip_end = 100

    # // 12-13 (QW, owner feedback): Track the original time range of every named action. Keep the same camera for all contact poses. 建议
    axes = lens(60, 5)
    # // 12-13 (QW, owner feedback): Reuse only this animal's Cycles buffers while sampling its takes.
    sc.render.use_persistent_data = True
    mid = (idle.min(0)+idle.max(0))/2
    for act, action in sorted(actions.items()):
        arm.animation_data.action = action
        start = action.frame_range[0]
        end = start+duration[act]
        for i, u in enumerate((0, .25, .5, .75, 1)):
            sc.frame_set(round(start + (end-start)*u))
            pos = coords() @ axes.T
            origin = mid @ axes.T
            span = max(1.55, 2.12*abs(pos[:, :2]-origin[:2]).max())
            shoot(f'{act}-{i}', 176, span, mid, 2)
    sc.render.use_persistent_data = False
    print('reviewed', key, len(actions), flush=True)
    # // 12-13 (QW, owner feedback): Reuse the same imported controllers for overlap tests on memory-limited hosts.
    if mode == 'preview':
        arm.animation_data.action = actions['idle']
        sc.frame_set(round(actions['idle'].frame_range[0]))
        contacts(mesh,key,sc,arm,actions,duration)


# // 12-13 (QW, owner feedback): Avoid unrelated G5 subjects and release imported datablocks between animals.
mode, *codes = sys.argv[sys.argv.index('--')+1:]
for name in g5.VIEWS:
    if name.startswith('P') and (not codes or name[:3] in codes):
        subject(name, mode)
        gc.collect()
