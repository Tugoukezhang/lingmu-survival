"""Build, unwrap and bake the two matched mobile chest states from installed FBX."""
import io
import json
import shutil
import subprocess
import sys
from pathlib import Path

import bpy
import numpy as np

sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from perf2_round2 import CHESTS, digest, document, output, source, staging, texture, write_fbx
from perf_decimate import geometry, replace_geometry


def align(p, reference):
    # Register the entire chest to its grounded box with one affine map.
    # Only the rear overhang of the raised lid needs a local depth adjustment.
    p=p.copy()
    p[:,2]-=p[:,2].min()
    foot=p[p[:,2]<=.27,:2]
    lo,hi=foot.min(0),foot.max(0)
    p[:,:2]=(p[:,:2]-(lo+hi)*.5)*reference/(hi-lo)
    lid=np.clip((p[:,2]-.27)/.14,0,1)
    for axis in range(2):
        for sign in (-1,1):
            c=sign*p[:,axis]
            edge=reference[axis]/2
            excess=c.max()-edge
            if excess<=1e-9:continue
            weight=np.clip((c-edge+.10)/(.10+excess),0,1)
            p[:,axis]-=sign*excess*lid*weight
    p[:,:2]=np.clip(p[:,:2],-.5*reference,.5*reference)
    return p


def restore_height(q,goal,closed):
    q=q.copy()
    old=q[:,2].max()
    if closed:
        t=np.clip(q[:,2]/.07,0,1)
        q[:,2]+=(goal-old)*t*t*(3-2*t)
        derivative=1+(goal-old)*6*t*(1-t)/.07
    else:
        derivative=np.full(len(q),goal/old)
        q[:,2]*=goal/old
    return q,derivative


def corrected_normals(n,derivative):
    result=n.copy()
    result[...,2]/=derivative
    result/=np.maximum(1e-14,np.linalg.norm(result,axis=-1,keepdims=True))
    return result


def reduce_unwrap(p,f):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    pts,remap=np.unique(p,axis=0,return_inverse=True)
    mesh=bpy.data.meshes.new('Chest source')
    mesh.from_pydata(pts.tolist(),[],remap[f].tolist())
    mesh.update()
    obj=bpy.data.objects.new('Chest low',mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active=obj
    obj.select_set(True)
    dec=obj.modifiers.new('Shorten flat panels','DECIMATE')
    dec.use_collapse_triangulate=True
    group=obj.vertex_groups.new(name='Panels')
    detail=(pts[:,0]>.22)&(abs(pts[:,1])<.115)&(pts[:,2]>.19)&(pts[:,2]<.51)
    candidates=np.flatnonzero(detail)
    if len(candidates):
        _,sample=np.unique(np.round(pts[candidates]/.012),axis=0,return_index=True)
        detail[:]=False
        detail[candidates[sample]]=True
    group.add(np.flatnonzero(~detail).tolist(),1.,'REPLACE')
    dec.vertex_group=group.name
    dec.vertex_group_factor=.015
    dec.ratio=2998/len(f)
    for _ in range(6):
        bpy.context.view_layer.update()
        actual=len(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data.polygons)
        if 2930<=actual<=3000: break
        dec.ratio*=2994/max(1,actual)
    bpy.ops.object.modifier_apply(modifier=dec.name)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.10,island_margin=.004,margin_method='FRACTION',correct_aspect=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    me=obj.data
    me.calc_loop_triangles()
    q=np.array([v.co[:] for v in me.vertices])
    h=np.array([list(t.vertices) for t in me.loop_triangles])
    loops=np.array([list(t.loops) for t in me.loop_triangles])
    # A projection chart can overlap itself where a band curls underneath
    # the lid. Split the later face at each positive-area intersection, then
    # repack those new islands with the same texel gutter as the rest.
    layer=me.uv_layers.active.data
    for attempt in range(4):
        u=np.array([s.uv[:] for s in layer])[loops]
        overlap=overlapping_faces(u)
        if not overlap:break
        for i in sorted(overlap):
            base=q[h[i,0]];v=q[h[i,1]]-base;w=q[h[i,2]]-base
            length=np.linalg.norm(v)
            axis=v/max(length,1e-15)
            vertical=np.linalg.norm(w-(w@axis)*axis)
            patch=np.array([[0.,0.],[length,0.],[w@axis,vertical]])*.45
            offset=(2+i%64*2,2+i//64*2)
            for loop,value in zip(loops[i],patch+offset): layer[int(loop)].uv=value.tolist()
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.select_all(action='SELECT')
        bpy.ops.uv.pack_islands(rotate=True,margin_method='FRACTION',margin=.003,shape_method='AABB')
        bpy.ops.object.mode_set(mode='OBJECT')
        layer=me.uv_layers.active.data
    else:raise ValueError('UV islands still overlap after splitting')
    assert len(h)<=3000
    return q,h,u


def overlapping_faces(u):
    from collections import defaultdict
    grid=defaultdict(list)
    lo,hi=u.min(1),u.max(1)
    for i,(a,b) in enumerate(zip(np.floor(lo*40).astype(int),np.floor(hi*40).astype(int))):
        for x in range(a[0],b[0]+1):
            for y in range(a[1],b[1]+1): grid[x,y].append(i)
    pairs=set()
    for rows in grid.values():
        pairs.update((a,b) for i,a in enumerate(rows) for b in rows[i+1:])
    pair=np.array(sorted(pairs),dtype=int)
    if not len(pair):return set()
    a,b=pair.T
    touch=np.all(np.minimum(hi[a],hi[b])-np.maximum(lo[a],lo[b])>1e-11,axis=1)
    a,b=a[touch],b[touch]
    hit=np.ones(len(a),bool)
    for side in (u[a],u[b]):
        ab=np.roll(side,-1,axis=1)-side
        for ax in ab.transpose(1,0,2):
            perpendicular=np.column_stack((-ax[:,1],ax[:,0]))
            da=np.einsum('nkj,nj->nk',u[a],perpendicular)
            db=np.einsum('nkj,nj->nk',u[b],perpendicular)
            hit&=np.minimum(da.max(1),db.max(1))-np.maximum(da.min(1),db.min(1))>1e-13
    return set(b[hit].tolist())


def build(asset):
    tree,version,obj,mesh=document(source(asset))
    p,f,uv,ui,n,ni,pol=geometry(mesh)
    closed=geometry(document(source(CHESTS[0]))[3])[0]
    reference=np.ptp(closed[closed[:,2]<=.27,:2],axis=0)
    high=p
    raw,h,u=reduce_unwrap(high,f)
    q,derivative=restore_height(align(raw,reference),np.ptp(p[:,2]),asset==CHESTS[0])
    folder=staging(asset)
    td=folder/'Textures'
    td.mkdir(exist_ok=True)
    atlas=td/texture(asset).name
    buf=io.BytesIO()
    np.savez(buf,high=high[f],low=raw[h],uv=u,olduv=uv[ui],texture=str(texture(asset)),out=str(atlas))
    print('BAKE',asset,len(f),len(h),flush=True)
    worker=subprocess.run([shutil.which('python') or 'python','-B',str(Path(__file__).with_name('perf2_bake.py'))],
                          input=buf.getvalue(),stdout=subprocess.PIPE,check=True)
    bake=json.loads(worker.stdout)
    # Transfer smooth/split normals at the new vertices from the matching
    # high surface, retaining the original material and FBX identity.
    from mathutils.bvhtree import BVHTree
    from mathutils.geometry import barycentric_transform
    from mathutils import Vector
    bvh=BVHTree.FromPolygons(high.tolist(),f.tolist(),all_triangles=True)
    near=[bvh.find_nearest(v) for v in raw]
    def normal(point,tri):
        t=f[tri];d=n[ni[tri]]
        value=barycentric_transform(point,*[Vector(v) for v in high[t]],*[Vector(v) for v in d])
        return value.normalized()[:]
    normal_values=corrected_normals(np.array([normal(v[0],v[2]) for v in near]),derivative)
    vals,ids=np.unique(u.reshape(-1,2),axis=0,return_inverse=True)
    ancestors=np.array([bvh.find_nearest(v)[2] for v in raw[h].mean(1)])
    replace_geometry(mesh,q,h,vals,ids.reshape(-1,3),normal_values,h,pol[ancestors])
    base=q[q[:,2]<=.27]
    bake.update(texture='Textures/'+atlas.name,sha256=digest(atlas))
    write_fbx(asset,tree,version,obj,output(asset)/'Textures'/atlas.name,len(f),len(h),bake=bake,
              footprint_width_depth=np.ptp(q[:,:2],axis=0).tolist(),base_width_depth=np.ptp(base[:,:2],axis=0).tolist(),
              base_centre=[*(((base[:,:2].min(0)+base[:,:2].max(0))/2).tolist()),float(q[:,2].min())],
              lid_height=float(q[:,2].max()),source_height_retained=True,new_uv_charts=True)
    print('CHEST',asset,bake,flush=True)


def register_baked(asset):
    """Retain an already verified source-colour bake when registering its ground and lid."""
    folder=staging(asset)
    data=json.loads((folder/'numbers.json').read_text(encoding='utf8'))
    if data.get('source_height_retained'):return
    tree,version,obj,m=document(folder/(asset+'.fbx'))
    p,h,uv,ui,n,ni,pol=geometry(m)
    src=geometry(document(source(asset))[3])[0]
    q,derivative=restore_height(p,np.ptp(src[:,2]),asset==CHESTS[0])
    ns=corrected_normals(n[ni],derivative[h])
    replace_geometry(m,q,h,uv,ui,ns.reshape(-1,3),np.arange(h.size).reshape(h.shape),pol)
    base=q[q[:,2]<=.27]
    bake=data['bake']
    assert digest(folder/bake['texture'])==bake['sha256']
    write_fbx(asset,tree,version,obj,output(asset)/bake['texture'],data['before'],len(h),bake=bake,
              footprint_width_depth=np.ptp(q[:,:2],axis=0).tolist(),base_width_depth=np.ptp(base[:,:2],axis=0).tolist(),
              base_centre=[*(((base[:,:2].min(0)+base[:,:2].max(0))/2).tolist()),float(q[:,2].min())],
              lid_height=float(q[:,2].max()),source_height_retained=True,new_uv_charts=True)


if __name__=='__main__':
    args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else CHESTS
    for asset in CHESTS if 'register' in args else args:
        (register_baked if 'register' in args else build)(asset)
