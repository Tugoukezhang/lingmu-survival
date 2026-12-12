"""H2 | Re-evaluate the editor's nearest LOD binding at Bone2 quality with Blender 4.2.
Blender -b -P tools/blender/h2_far.py -- P03 ...    (after the OBJ bake)
Weights on exceptional points are OBJ comments. SceneKit.Lod1 must consume them at import.
"""
# // 12-12 (QT, precision round): Keep the existing OBJ compatible. Only a few nearest-vertex weights need replacement.
import gc
import io
import json
from pathlib import Path
import subprocess
import sys

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from rig_v4_weights import solve_palette, sample_transforms, read_weights


def top_two(weights):
    result = weights.copy()
    np.put_along_axis(result, np.argsort(-result,axis=1)[:,2:], 0, axis=1)
    return result / result.sum(1)[:,None]


# // 12-12 (QT, precision round): Test every frame against the shorter reference so neither pose hides a stretched edge.
def stretch(pts, edges, w, poses):
    a, b = edges.T
    reference = np.linalg.norm(pts[a]-pts[b],axis=1)
    src = np.c_[pts,np.ones(len(pts))]
    bones = np.argsort(-w,axis=1)[:,:2]
    active = np.take_along_axis(w,bones,axis=1)
    worst = np.zeros(len(edges))
    for k, pose in enumerate(poses):
        p = np.einsum('vkij,vj,vk->vi',pose[bones],src,active)
        dist = np.linalg.norm(p[a]-p[b],axis=1)
        if not k:
            reference = np.minimum(reference,dist)
        worst = np.maximum(worst,dist)
    return worst/np.maximum(reference,1e-6)


# // 12-12 (QT, precision round): Keep two influences and a frozen outer ring. Share palettes only where a scalar fit fails. 建议
def solve(pts, edges, poses, seed):
    w = seed.copy()
    rest = np.broadcast_to(np.eye(4,dtype='f')[:3],poses.shape[1:])
    for step in range(10):
        bad = stretch(pts,edges,w,poses)>1.754
        if not bad.any():
            break
        inner = np.unique(edges[bad])
        ring = np.unique(edges[np.isin(edges,inner).any(1)])
        ids, graph = np.unique(edges[np.isin(edges,ring).any(1)],return_inverse=True)
        if step:
            total = np.zeros_like(w)
            for v in edges[bad].T:
                np.add.at(total,v,w[edges[bad]].mean(1))
            w[inner] = top_two(total[inner])
        for block in (poses,np.concatenate([rest[None],poses])):
            w[ids],_,_ = solve_palette(pts[ids],graph.reshape(-1,2),w[ids],block,False,
                                       fixed=~np.isin(ids,ring),goal=1.65,threshold=1.735)
        if stretch(pts,edges,w,poses).max()<1.78:
            break
    return w


# // 12-12 (QT, precision round): Fit the exported Y-up OBJ in Blender world space, the same uniform scale and offset as SceneKit.
def bind(code):
    import bpy
    from mathutils.kdtree import KDTree
    from h2_review import ASSETS, CHECK, ROOT, load, path, vertices

    obj,arm,clips = load(path(code))
    pos = vertices(obj,False)
    names = [b.name for b in arm.data.bones]
    high = read_weights(obj,names)
    poses = sample_transforms(arm,names,max(round(a.frame_range[1]) for a in clips.values()))
    src = ROOT/'art/lod1'/(ASSETS[code]+'_lod1.obj')
    content = src.read_bytes().split(b'# // 12-12 (QT, precision round):')[0]
    lines = content.decode('utf-8').splitlines()
    p = np.array([[float(x) for x in l.split()[1:]] for l in lines if l.startswith('v ')])[:,[0,2,1]]*[1,-1,1]
    faces = np.array([[int(x.split('/')[0])-1 for x in l.split()[1:]] for l in lines if l.startswith('f ')])
    edges = np.stack([faces,np.roll(faces,-1,axis=1)],axis=2).reshape(-1,2)
    edges = np.unique(np.sort(edges,axis=1),axis=0)
    center = lambda v: (v.max(0)+v.min(0))*.5
    pts = (p-center(p))*np.linalg.norm(np.ptp(pos,axis=0))/np.linalg.norm(np.ptp(p,axis=0))+center(pos)
    kd = KDTree(len(pos))
    for i,x in enumerate(pos):
        kd.insert(x,i)
    kd.balance()
    seed = top_two(high[[kd.find(x)[1] for x in pts]])
    before = stretch(pts,edges,seed,poses)
    request = io.BytesIO()
    np.savez(request,pts=pts,edges=edges,seed=seed,poses=poses)
    answer = subprocess.run(['python','-B',str(Path(__file__).resolve())],input=request.getvalue(),
                            stdout=subprocess.PIPE,check=True)
    target = np.load(io.BytesIO(answer.stdout))
    assert (target>0).sum(1).max()<=2
    # // 12-12 (QT, precision round): A sparse, one-based vertex override leaves the UVs, positions, normals and face indices untouched. 建议
    rows = ['# // 12-12 (QT, precision round): Bone2 corrections for nearest skin transfer. OBJ vertex, bone A, bone B, share A.']
    for v in np.flatnonzero(abs(seed-target).max(1)>1e-6):
        a,b = np.argsort(-target[v])[:2]
        if target[v,b]==0:
            b = a
        rows.append(f'# bone2 {v+1} {names[a]} {names[b]} {target[v,a]:.9g}')
    actual = seed.copy()
    for line in rows[1:]:
        _,_,id_,a,b,share = line.split()
        row = actual[int(id_)-1]
        row[:] = 0
        row[names.index(a)] = np.float32(share)
        row[names.index(b)] += 1-np.float32(share)
    final = stretch(pts,edges,actual,poses)
    assert final.max()<=1.8 and np.allclose(actual.sum(1),1)
    src.write_bytes(content.rstrip()+b'\n'+('\n'.join(rows)+'\n').encode('utf-8'))
    report = CHECK/f'{code}_after.json'
    data = json.loads(report.read_text(encoding='utf-8'))
    data['lod1_Bone2_simulation'] = dict(frames=len(poses),triangles=len(faces),nearest_peak=float(before.max()),
        nearest_over=int((before>1.8).sum()),override_points=len(rows)-1,with_overrides_peak=float(final.max()))
    report.write_text(json.dumps(data,indent=2),encoding='utf-8')
    print('H2',code,data['lod1_Bone2_simulation'],flush=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)


if __name__=='__main__':
    if '--' in sys.argv:
        for code in sys.argv[sys.argv.index('--')+1:]:
            bind(code)
            gc.collect()
    else:
        with np.load(io.BytesIO(sys.stdin.buffer.read())) as d:
            result = solve(**dict(d))
        out = io.BytesIO()
        np.save(out,result)
        sys.stdout.buffer.write(out.getvalue())
