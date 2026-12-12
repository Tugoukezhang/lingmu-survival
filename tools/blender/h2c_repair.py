"""Blender 4.2 -b --factory-startup -t 2 --python-exit-code 1 -P tools/blender/h2c_repair.py -- P00
Run once per original H2b asset. Compare both imports before installing the candidate.
"""
# // 12-12 (QT, precision round): Reuse H2's binary mesh writer and evaluated poses without creating its output directory.
import hashlib
from pathlib import Path
import sys
from unittest.mock import patch

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
with patch.object(Path, 'mkdir'):
    import h2_review as h2
    from h2_precision import decoded, edge_table, normals, signature
from perf_decimate import encode, encode_bin, geometry, replace_geometry

CHECK = h2.ROOT / 'art/raw/h2c_check'
CHECK.mkdir(parents=True, exist_ok=True)
ORIGINAL = {
    'P00': 'de9e55a4035933022632ab1bb59939f0bfa11c57ceb026c776a9175717c0f7dd',
    'P03': '457877289df046ada231562bf0a470dc974d23f2596358ec57105eb283441cbe',
    'P04': 'b24983a469953f97b99074d6964b0f9c9b398f21c25df0abf377c3b0f0b0c318',
}


# // 12-12 (QT, precision round): Stitch each existing lid loop from the nose outwards. Keep both original Head weights.
def sockets(p, f, ui, n, ni):
    left = [2267,2300,2437,2644,2858,3085,3168,3039,3100,3130,
            3143,3052,2938,2808,2670,2561,2445,2359,2305,2261]
    right = [1437,1391,1238,1030,873,681,625,726,683,653,
             648,721,826,904,1013,1131,1231,1337,1402,1442]
    # // 12-12 (QT, precision round): Recess the inner wall just enough for the two Head bones to separate in eat and sleep. 建议
    p[left[19:10:-1],1] -= [.006,.007,.008,.015,.011,.006,.009,.005,.002]
    p[right[19:10:-1],1] -= [.006,.007,.011,.015,.011,.005,.009,.005,.002]
    p[2359,2] -= .001
    # // 12-12 (QT, precision round): Keep the short right-hand stitch tip overlapping the eyelid at the blink seam. 建议
    p[1406] += [-.0018,0,-.0012]
    strip = [[1,0,19],[1,19,18],[1,18,17],[1,17,2],[2,17,16],[2,16,15],
             [2,15,3],[3,15,14],[3,14,13],[3,13,4],[4,13,12],[4,12,5],
             [5,12,11],[5,11,10],[5,10,9],[5,9,6],[6,9,8],[6,8,7]]
    added = np.vstack([np.asarray(left)[strip], np.asarray(right)[strip][:,::-1]])
    # // 12-12 (QT, precision round): Mirror adjacent socket wedges into the seam. Avoid the actual dark blink thread.
    donors = [8795,8796,8941,8941,8943,1200,1200,8927,2468,2468,2461,2601,2597,2597,2548,2548,2597,2543,
              9131,9214,9214,9214,9231,9237,9237,9270,9274,9274,9309,9312,9316,9316,9306,9306,9316,9303]
    wedges = []
    for face, source in zip(added, donors):
        match = [list(f[source]).index(v) if v in f[source] else None for v in face]
        remaining = iter(k for k in range(3) if k not in match)
        wedges.append(ui[source, [k if k is not None else next(remaining) for k in match]])
    # // 12-12 (QT, precision round): Separate the turned-under normals from the visible eyeballs and preserve their highlights.
    ids, local = np.unique(added, return_inverse=True)
    local = local.reshape(added.shape)
    lining = normals(p[ids], local)
    return (np.vstack([f, added]), np.vstack([ui, wedges]), np.vstack([n, lining]),
            np.vstack([ni, local+len(n)]), np.r_[np.arange(len(f)), donors])


# // 12-12 (QT, precision round): Pivot each inner quill flap onto the open tip. Retain its complete UV wedge to avoid gold bleed.
def quills(f):
    f[2023] = [2433,2336,2366]
    f[1072] = [3894,3937,3796]
    return np.delete(np.arange(len(f)), [2025,1077])


# // 12-12 (QT, precision round): The old fan folded back at the painted border. Turn its diagonals within the same UV polygon.
def belly(p, f, uv, ui, n):
    rows = [8705,8708,8709,8710]

    def area():
        a,b,c = uv[ui[rows]].transpose(1,0,2)
        signed = (b[:,0]-a[:,0])*(c[:,1]-a[:,1]) - (b[:,1]-a[:,1])*(c[:,0]-a[:,0])
        assert (signed > 0).all()
        return signed.sum()

    original = area()
    chart = {}
    for v, t in zip(f[rows].ravel(),ui[rows].ravel()):
        assert chart.setdefault(v,t) == t
    f[rows] = [[5026,5203,5321],[5203,5267,5321],[5267,6314,5321],[6314,5319,5321]]
    ui[rows] = [[chart[v] for v in face] for face in f[rows]]
    assert abs(area()-original) < 1e-12
    # // 12-12 (QT, precision round): Round the transition into the lower belly in X without shifting the white UV boundary. 建议
    p[[5203,5267,4996],0] += [-.004,-.003,.002]
    changed = np.unique(f[rows+[8228]])
    n[changed] = normals(p, f)[changed]


# // 12-12 (QT, precision round): Preserve all skin arrays as well as H2's immutable records, including bind poses and animation.
def fingerprint(tree, objects):
    h = hashlib.sha256(signature(tree).encode())
    for node in objects:
        if node.id == b'Deformer':
            for item in node.elems:
                if item.id in (b'Indexes', b'Weights'):
                    h.update(item.props[0].tobytes())
    return h.hexdigest()


# // 12-12 (QT, precision round): Validate the serialized mesh before importing. No new positions or UV coordinates are required.
def repair(code, src, dst):
    tree, version, objects, mesh = decoded(src)
    digest = fingerprint(tree, objects)
    p, f, uv, ui, n, ni, parent = geometry(mesh)
    assert np.array_equal(f, ni)
    before = len(f)
    degree = edge_table(f)[2]
    if code == 'P00':
        f, ui, n, ni, parent = sockets(p, f, ui, n, ni)
    elif code == 'P03':
        parent = quills(f)
        f, ui = f[parent], ui[parent]
        ni = f
    else:
        belly(p, f, uv, ui, n)
    degree2 = edge_table(f)[2]
    print(code, 'triangles', before, len(f), 'boundary', sum(degree==1), sum(degree2==1),
          'degree > 2', sum(degree>2), sum(degree2>2), flush=True)
    assert len(f) <= before+300 and sum(degree2>2) <= sum(degree>2)
    a,b,c = p[f].transpose(1,0,2)
    cross = np.cross(b-a,c-a)
    dot = (cross*n[ni].mean(1)).sum(1)
    assert np.all(dot>0), np.flatnonzero(dot<=0)
    replace_geometry(mesh, p, f, uv, ui, n, ni, parent)
    encode_bin.write(str(dst), encode(tree), version)
    tree, _, objects, mesh = decoded(dst)
    assert fingerprint(tree, objects) == digest
    pos, faces, atlas, wedges, norm, index, _ = geometry(mesh)
    assert np.array_equal(pos,p) and np.array_equal(faces,f)
    assert np.array_equal(atlas,uv) and np.array_equal(wedges,ui)
    assert np.array_equal(norm[index],n[ni])
    print(code, 'unchanged FBX records + skin', digest, 'UVs', len(uv), flush=True)
    return f


# // 12-12 (QT, precision round): Match h2b_views cells 6/7, 3 and 0. Only crop the film gate, never reframe after repair.
def camera_basis(code, xyz):
    side = 1 if code == 'P00' else -1
    axes = np.array([[-side,0,0],[0,0,1],[0,side,0]])
    local = xyz @ axes.T
    lo, hi = local.min(0), local.max(0)
    mid = (lo+hi)*.5
    width = max((hi-lo)[:2])*1.105
    if code == 'P00':
        h = hi[1]-lo[1]
        upper = local[(xyz[:,2]>lo[1]+.46*h) & (xyz[:,1]>np.median(xyz[:,1]))]
        mid[0] = np.mean(np.percentile(upper[:,0],[2,98]))
        mid[1] = lo[1]+.64*h
        width = .72*h
    return axes, mid, width


# // 12-12 (QT, precision round): Measure the actual painted border within the original H2b UV chart. 建议
def profile(mesh, f):
    uv = np.array([t.uv[:] for t in mesh.data.uv_layers.active.data]).reshape(-1,3,2)
    p = np.array([v.co[:] for v in mesh.data.vertices])
    samples = []
    for y in range(1800,1826):
        for i in [8228,8705,8708,8709,8710]:
            bary = np.linalg.solve(np.c_[uv[i],np.ones(3)].T, [881/2048,1-y/2048,1])
            if bary.min() >= 0:
                samples.append(bary @ p[f[i]])
                break
    x,_,z = np.array(samples).T
    assert len(x)==26 and (np.diff(z)<0).all()
    low,high = np.interp([.22,.23],z[::-1],x[::-1])
    print('P04 u=881 X at Z=.22/.23', low, high, 'delta', abs(low-high),
          'peak |dX/dZ|', abs(np.diff(x)/np.diff(z)).max(), flush=True)
    return abs(low-high)


# // 12-12 (QT, precision round): Count through-rays at quarter-pixel spacing in both eye or quill windows, including H2b's picks. 建议
def probes(code, xyz, f, basis):
    axes, mid, width = basis
    screen = (xyz @ axes.T-mid)*[480,-480,480]/width + [240,240,0]
    tree = BVHTree.FromPolygons(screen.tolist(), f.tolist(), all_triangles=True)
    if code == 'P00':
        boxes = [(135,206,227,278),(267,206,357,278)]
        depth, picked = 200, (212,247)
    else:
        boxes = [(180,140,230,190),(250,140,300,190)]
        depth, picked = 10, (204,171)
    def hit(x,y):
        return tree.ray_cast((x,y,1000),(0,0,-1))
    leaks = []
    for x0,y0,x1,y1 in boxes:
        count = 0
        for y in range(4*y0,4*y1):
            for x in range(4*x0,4*x1):
                point = hit(x/4,y/4)[0]
                count += point is None or point.z<depth
        leaks.append(count)
    print(code, 'leaks left/right', leaks, 'sample', picked, 'face', hit(*picked)[2], flush=True)
    return sum(leaks)


# // 12-12 (QT, precision round): Check H2's exact peak and both stricter single-pose references on every imported frame.
def stretches(code, obj, arm, clips):
    scene = bpy.context.scene
    a,b = np.array([edge.vertices[:] for edge in obj.data.edges]).T
    bind, idle = h2.vertices(obj,False), h2.vertices(obj)
    lb,li = h2.length(bind[a]-bind[b]), h2.length(idle[a]-idle[b])
    ref = np.maximum(lb,li) if code=='P04' else li
    strict = np.minimum(li,lb)
    ref[ref<=1e-6] = strict[strict<=1e-6] = np.inf
    high = strict_high = frames = 0
    for name, act in sorted(clips.items()):
        arm.animation_data.action = act
        lo,hi = [round(t) for t in act.frame_range]
        peak = 0
        for frame in range(lo,hi+1):
            scene.frame_set(frame)
            p = h2.vertices(obj)
            dist = h2.length(p[a]-p[b])
            strict_high = max(strict_high, (dist/strict).max())
            ratio = dist/ref
            i = ratio.argmax()
            if ratio[i] > peak:
                peak,worst = ratio[i],(name,frame,int(a[i]),int(b[i]))
            frames += 1
        print(code, name, float(peak), worst[1:], flush=True)
        if peak > high:
            high, record = peak, worst
    print(code, len(clips), 'clips', frames, 'frames', high, record, 'strict', strict_high, flush=True)
    assert strict_high < 1.8


# // 12-12 (QT, precision round): Check whether any nearest-point LOD1 transfer changes when control points move.
def nearest(code, obj):
    from mathutils.kdtree import KDTree
    src = h2.ROOT/'art/lod1'/(h2.ASSETS[code]+'_lod1.obj')
    pos = h2.vertices(obj,False)
    xyz = np.array([[float(x) for x in line.split()[1:]] for line in src.read_text().splitlines()
                    if line.startswith('v ')])[:,[0,2,1]]*[1,-1,1]
    center = lambda v: (v.max(0)+v.min(0))*.5
    pts = (xyz-center(xyz))*np.linalg.norm(np.ptp(pos,axis=0))/np.linalg.norm(np.ptp(xyz,axis=0))+center(pos)
    kd = KDTree(len(pos))
    for i,x in enumerate(pos):
        kd.insert(x,i)
    kd.balance()
    return [kd.find(x)[1] for x in pts]


# // 12-12 (QT, precision round): Use H2b's matte Cycles setup. Sample a fourfold crop to resolve the subpixel seams. 建议
def render(code, obj, basis, phase):
    axes, mid, width = basis
    right, up, cam = map(Vector,axes)
    scene = bpy.context.scene
    r = scene.render
    r.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 8
    scene.cycles.max_bounces = 0
    scene.cycles.use_denoising = False
    r.resolution_x = r.resolution_y = 1920
    r.resolution_percentage = 100
    r.use_border = r.use_crop_to_border = True
    x,y,x1,y1 = {'P00':(116,186,376,302),'P03':(152,112,328,228),'P04':(264,278,408,416)}[code]
    r.border_min_x, r.border_max_x = x/480,x1/480
    r.border_min_y, r.border_max_y = 1-y1/480,1-y/480
    r.image_settings.file_format = 'PNG'
    r.image_settings.color_mode = 'RGB'
    scene.view_settings.view_transform = 'Standard'
    scene.world = bpy.data.worlds.new('Cloud')
    scene.world.use_nodes = True
    world = scene.world.node_tree
    world.nodes['Background'].inputs['Color'].default_value = (.48,.58,.61,1)
    world.links.new(world.nodes.new('ShaderNodeLightPath').outputs['Is Camera Ray'],
                    world.nodes['Background'].inputs['Strength'])
    camera = bpy.data.objects.new('QA', bpy.data.cameras.new('QA'))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = width
    camera.location = Vector(mid @ axes) + 4*cam
    camera.rotation_euler = Matrix(axes.T.tolist()).to_euler()
    sun = bpy.data.objects.new('Light', bpy.data.lights.new('Light','SUN'))
    scene.collection.objects.link(sun)
    sun.data.energy = 1.28
    sun.data.angle = .02
    sun.data.use_shadow = False
    sun.rotation_euler = (-cam + right*.58 - up*.82).to_track_quat('-Z','Y').to_euler()
    mat = bpy.data.materials.new('Matte review')
    mat.use_nodes = True
    nodes, link = mat.node_tree.nodes, mat.node_tree.links.new
    t = nodes.new('ShaderNodeTexImage')
    bs = nodes['Principled BSDF']
    link(t.outputs['Color'], bs.inputs['Base Color'])
    link(t.outputs['Color'], bs.inputs['Emission Color'])
    bs.inputs['Emission Strength'].default_value = .66
    bs.inputs['Specular IOR Level'].default_value = 0
    bs.inputs['Roughness'].default_value = 1
    obj.data.materials[0] = mat
    for tex in sorted((h2.path(code).parent/'Textures').glob('*.jpg')):
        blink = 'eyes_closed' in tex.name
        if blink and code!='P00':
            continue
        tag = ('_closed' if blink else '_open') if code=='P00' else ''
        t.image = bpy.data.images.load(str(tex))
        r.filepath = str(CHECK/f'{h2.ASSETS[code]}{tag}_{phase}.png')
        bpy.ops.render.render(write_still=True)
        bpy.data.images.remove(t.image)


# // 12-12 (QT, precision round): Never patch a different export by index. Install only the re-read, tested FBX.
def main(code):
    src = h2.path(code)
    candidate = CHECK/src.name
    assert hashlib.sha256(src.read_bytes()).hexdigest() == ORIGINAL[code]
    for phase, path in [('before',src),('after',candidate)]:
        if phase == 'after':
            expected = repair(code,src,candidate)
        obj,arm,clips = h2.load(path)
        arm.animation_data.action = clips['idle']
        bpy.context.scene.frame_set(round(clips['idle'].frame_range[0]))
        xyz = h2.vertices(obj)
        f = np.array([poly.vertices[:] for poly in obj.data.polygons])
        print(code, phase, len(xyz), len(f), len(arm.data.bones), 'bones', len(obj.data.materials), 'materials', flush=True)
        if phase == 'before':
            basis = camera_basis(code,xyz)
            old = nearest(code,obj)
        else:
            assert np.array_equal(f,expected)
            assert old == nearest(code,obj)
            print('LOD1 unchanged source indices', len(old), flush=True)
        score = profile(obj,f) if code=='P04' else probes(code,xyz,f,basis)
        if phase == 'before':
            baseline = score
        else:
            assert score < baseline and (code=='P04' or score==0)
        render(code,obj,basis,phase)
        stretches(code,obj,arm,clips)
        bpy.ops.wm.read_factory_settings(use_empty=True)
    assert hashlib.sha256(src.read_bytes()).hexdigest() == ORIGINAL[code]
    candidate.replace(src)
    print('H2c saved', src, flush=True)


if __name__ == '__main__':
    main(sys.argv[sys.argv.index('--')+1])
