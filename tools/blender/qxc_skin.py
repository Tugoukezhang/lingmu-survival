"""QX-C. Keep the imported FBX graph. Fit local weight gradients against actual deformed edges."""
# // 12-13 (QX-C, pet motion): All operations are offline. The phone still uses ordinary four-weight linear skinning.
from array import array
from collections import Counter
from copy import deepcopy
import numpy as np
from scipy.sparse import csr_matrix
from qxc_check import OUT, edges, edge_length
from qwa_motion import Rig, child, label, encode_bin, encode_element, channels


def write(a,path):
    defs=child(a.root,b'Definitions')
    counts=Counter(o.id for o in a.objects)
    for entry in defs.elems:
        if entry.id==b'ObjectType' and entry.props[0] in counts:
            child(entry,b'Count').props[0]=counts[entry.props[0]]
    child(defs,b'Count').props[0]=sum(child(n,b'Count').props[0] for n in defs.elems if n.id==b'ObjectType')
    encode_bin.write(str(path),encode_element(a.root),a.version)


# // 12-13 (QX-C, pet motion): Remove only weightless finger endpoint leaves, their empty clusters and associated curve nodes. 建议
def prune(r):
    a=r.file
    leaves={b for b in r.parent if b.endswith('DistalEnd')}
    assert len(leaves)==10 and not leaves.intersection(r.weights) and not leaves.intersection(r.parent.values())
    ids={a.models[b].props[0] for b in leaves}
    for mid in list(ids):
        for link in a.by_child[mid]:
            if a.ids[link.props[2]].id==b'Deformer':ids.add(link.props[2])
        for link in a.by_parent[mid]:
            n=link.props[1]
            assert a.ids[n].id in (b'NodeAttribute',b'AnimationCurveNode')
            ids.add(n)
            ids.update(k.props[1] for k in a.by_parent[n])
    for o in a.objects:
        if o.id==b'Pose':
            o.elems[:]=[e for e in o.elems if e.id!=b'PoseNode' or child(e,b'Node').props[0] not in ids]
            child(o,b'NbPoseNodes').props[0]=sum(e.id==b'PoseNode' for e in o.elems)
    a.objects[:]=[o for o in a.objects if o.props[0] not in ids]
    a.links[:]=[l for l in a.links if not ids.intersection(l.props[1:3])]


# // 12-13 (QX-C, pet motion): Split a rigid plume or neck using the parent's axes, including both skin and pose bind matrices.
def helper(r,parent,name,pivot,share):
    a=r.file
    source=a.models[parent].props[0]
    cluster,=[l.props[2] for l in a.by_child[source] if a.ids[l.props[2]].id==b'Deformer']
    clone=[source,cluster]
    for link in a.by_parent[source]:
        n=link.props[1]
        if a.ids[n].id in (b'NodeAttribute',b'AnimationCurveNode'):
            clone.append(n)
            clone.extend(l.props[1] for l in a.by_parent[n])
    ids={i:a.next_id+j for j,i in enumerate(clone)}
    a.next_id+=len(ids)
    local=np.eye(4)
    local[:3,3]=np.linalg.solve(r.bind[parent],np.r_[np.array(pivot)*r.h,1])[:3]
    def post(e,m):
        e.props[0]=array('d',m.T.ravel())
    for i in clone:
        o=deepcopy(a.ids[i])
        o.props[0]=ids[i]
        if o.id in (b'NodeAttribute',b'Model',b'Deformer'):
            o.props[1]=name.encode()+b'\0\1'+o.props[1].split(b'\0\1')[1]
        if i==source:
            for entry in child(o,b'Properties70').elems:
                for j,key in enumerate((b'Lcl Translation',b'Lcl Rotation',b'Lcl Scaling')):
                    if entry.props[0]==key:entry.props[4:]=local[:3,3].tolist() if j==0 else [float(j==2)]*3
        if i==cluster:
            post(child(o,b'Transform'),np.linalg.inv(r.bind[parent]@local))
            assoc=np.array(child(o,b'TransformAssociateModel').props[0]).reshape(4,4).T
            post(child(o,b'TransformLink'),assoc@r.bind[parent]@local)
            put_cluster(o,share)
        a.objects.append(o)
        for link in a.by_child[i]:
            c=deepcopy(link)
            c.props[1]=ids[i]
            c.props[2]=source if i==source and c.props[2]!=cluster else ids.get(c.props[2],c.props[2])
            a.links.append(c)
    for o in a.objects:
        if o.id!=b'Pose':continue
        copy=deepcopy(next(e for e in o.elems if e.id==b'PoseNode' and child(e,b'Node').props[0]==source))
        child(copy,b'Node').props[0]=ids[source]
        matrix=child(copy,b'Matrix')
        post(matrix,np.array(matrix.props[0]).reshape(4,4).T@local)
        o.elems.append(copy)
        child(o,b'NbPoseNodes').props[0]+=1
    r.weights[parent]-=share
    put_cluster(a.ids[cluster],r.weights[parent])


def put_cluster(o,v):
    idx=np.flatnonzero(v>0)
    for attr,items in [(b'Indexes',idx),(b'Weights',v[idx])]:
        x=child(o,attr)
        x.props[0]=array(x.props[0].typecode,items.tolist())


def ramp(v):
    v=np.clip(v,0,1)
    return v*v*(3-2*v)


# // 12-13 (QX-C, pet motion): Transfer only existing head or tail influence. Calibrate left/right ears from the mesh, not the misnamed Tripo tips. 建议
def prepare(src):
    r=Rig(src)
    x,y,z=(r.xyz/r.h).T
    w=r.weights
    if r.code in ('P00','P02','P06'):
        cx,base,rise,spread,width={'P00':(-.096,.77,.16,.115,.12),'P02':(-.04,.63,.17,.166,.12),
                                  'P06':(-.01,.712,.18,.081,.105)}[r.code]
        for i,b in enumerate(r.ears[:2]):
            ear=ramp((z-base)/rise)*ramp(((-1 if i==0 else 1)*(x-cx)-spread)/width)
            amount=w[r.head]*ear*.86
            w[b]+=amount
            w[r.head]-=amount
        if r.code!='P02':
            bone=r.tail[0]
            pivot=(.15,-.34,.56) if r.code=='P00' else (0,-.32,.68)
            helper(r,bone,'CloudTip',pivot,w[bone]*ramp((z-pivot[2]+.065)/.27)*.91)
    if r.code=='P03':
        helper(r,'Chest','CloudNeck',(0,.218,.426),w['Chest']*ramp((y-.12)/.22)*ramp((z-.29)/.21)*.74)
    if r.reverse:
        prune(r)
        if r.code=='P04':
            helper(r,'Spine','CloudFin',(0,.205,.21),w['Spine']*ramp((y-.14)/.24)*.91)
        else:
            for i,side in enumerate((-1,1)):
                m=ramp((side*x-.12)/.1)*ramp((z-.75)/.14)
                helper(r,'Head','CloudEar'+str(i),(.14*side,0,.79),w['Head']*m*.82)
    for o in r.file.objects:
        if o.id==b'Deformer' and o.props[-1]==b'Cluster' and label(o) in w:put_cluster(o,w[label(o)])
    dest=OUT/(src.stem+'_rig.fbx')
    write(r.file,dest)
    del r
    r=Rig(dest)
    assert len(r.parent)<=60
    for n in ('CloudTip','CloudFin','CloudEar0','CloudEar1','CloudNeck'):
        if n not in r.parent:continue
        for take in r.takes.values():
            for (bone,k,axis),c in r.file.channels(take).items():
                if bone!=n:continue
                p=child(c,b'KeyValueFloat').props
                p[0]=array('f',[r.rest[n][k,axis]]*len(p[0]))
    return r


# // 12-13 (QX-C, pet motion): Limit influences after every blend so Unity never silently drops an optimized fifth weight. 建议
def trim(w):
    rows=np.flatnonzero((w>0).sum(1)>4)
    if rows.size:
        drop=np.argpartition(-w[rows],4,axis=1)[:,4:]
        w[rows[:,None],drop]=0
    w[w<.00001]=0
    w/=w.sum(1)[:,None]
    return w


def update_skin(r,w):
    for i,bone in enumerate(r.weights):
        values=r.weights[bone]=w[:,i]
        idx=np.flatnonzero(values)
        r.skin[bone]=(idx,(np.c_[r.xyz[idx],np.ones(len(idx))]@np.linalg.inv(r.bind[bone]).T)*values[idx,None])


# // 12-13 (QX-C, pet motion): Local diffusion responds to a measured overlong edge. The worst frame is re-evaluated after each pass. 建议
def relax(r,clips,steps=48):
    names=list(r.weights)
    w=trim(np.stack(list(r.weights.values()),1))
    mats=[]
    for name,(times,pose) in clips.items():
        world=r.world(pose)
        mats.append(np.stack([world[b][:,:3]@np.linalg.inv(r.bind[b]) for b in names],axis=1))
    mat=np.concatenate(mats).astype('f')
    del mats
    # // 12-13 (QX-C, pet motion): Restrict iterative inspections to silhouette extrema, then sweep the full take list for missed contact frames. 建议
    keep=np.unique(np.r_[np.arange(0,len(mat),7),mat.reshape(len(mat),-1).argmax(0),mat.reshape(len(mat),-1).argmin(0)])
    pairs=edges(r)
    ref=edge_length(r.xyz,pairs)
    ok=ref>1.e-6
    pairs,ref=pairs[:,ok],ref[ok]
    xyz=np.c_[r.xyz,np.ones(len(r.xyz))].astype('f')
    def score(edges,lengths,sample):
        verts,edges=np.unique(edges,return_inverse=True)
        edges=edges.reshape(2,-1)
        skin=csr_matrix((w[verts,:,None]*xyz[verts,None,:]).reshape(len(verts),-1).astype('f'))
        result=np.zeros(len(lengths))
        worst=np.zeros(len(lengths),int)
        for j in range(0,len(sample),40):
            block=mat[sample[j:j+40]]
            pts=(skin@block.transpose(1,3,0,2).reshape(len(names)*4,-1)).reshape(len(verts),-1,3)
            d=pts[edges[0]]-pts[edges[1]]
            dist=np.einsum('ijk,ijk->ij',d,d)
            peak=dist.argmax(1)
            values=dist[np.arange(len(d)),peak]
            better=values>result
            worst[better]=sample[j+peak[better]]
            result[better]=values[better]
        return np.sqrt(result)/lengths,worst
    # // 12-13 (QX-C, pet motion): A short geodesic transition softens capsule boundaries without blending neighbouring but disconnected shells. 建议
    a,b=pairs
    graph=csr_matrix((1/ref,(a,b)),shape=(len(w),len(w)))
    graph+=graph.T
    neighbourhood=graph@w/np.maximum(graph.sum(1).A,1.e-9)
    blend=np.minimum(.28,np.abs(neighbourhood-w).max(1))[:,None]
    w=trim(w*(1-blend)+neighbourhood*blend)
    # // 12-13 (QX-C, pet motion): Once four slots are full a neighbour average can lose the same small influence on every pass.
    # Project the excessive length back along the actual bone displacements, keeping weight sums constant. 建议
    def correct(left,right,which,lengths):
        verts=np.stack([left,right],1)
        supports=np.argpartition(-w[verts],4,axis=-1)[:,:,:4]
        pos=mat[which[:,None,None],supports]@xyz[verts][:,:,None,:,None]
        weights=np.take_along_axis(w[verts],supports,axis=-1)
        points=(pos[...,0]*weights[...,None]).sum(2)
        vec=points[:,0]-points[:,1]
        mag=np.linalg.norm(vec,axis=-1)
        derivative=(pos[...,0]*(vec/mag[:,None])[:,None,None]).sum(-1)
        derivative[:,1]*=-1
        usable=weights>0
        for _ in range(3):
            grad=derivative-(derivative*usable).sum(2,keepdims=True)/np.maximum(1,usable.sum(2,keepdims=True))
            usable&=(weights>1.e-5)|(grad<0)
        grad*=usable
        correction=(mag-1.66*lengths)/np.maximum((grad*grad).sum((1,2)),1.e-9)
        correction=np.maximum(0,correction)
        diff=np.clip(-grad*correction[:,None,None],-.06,.06)
        out=np.zeros_like(w)
        np.add.at(out,(verts[:,:,None],supports),diff)
        count=np.bincount(verts.ravel(),minlength=len(w))
        return trim(np.maximum(0,w+out/np.maximum(1,count)[:,None]))
    mask=np.ones(len(ref),bool)
    sample=keep
    for it in range(steps):
        if it==steps-9:
            mask[:]=True
            sample=np.arange(len(mat))
        idx=np.flatnonzero(mask)
        ratios,worst=score(pairs[:,idx],ref[idx],sample)
        bad=ratios>1.69
        if it in (0,steps//2,steps-1):
            print('relax',r.path.stem,it,len(idx),bad.sum(),round(ratios.max(initial=0),3),flush=True)
        if not bad.any():
            if it>=steps-9:break
            continue
        left,right=pairs[:,idx[bad]]
        scale=np.minimum(.47,.64*(ratios[bad]-1.62)/(ratios[bad]-1))
        diff=(w[right]-w[left])*scale[:,None]
        corr=np.zeros_like(w)
        np.add.at(corr,left,diff)
        np.add.at(corr,right,-diff)
        count=np.bincount(np.r_[left,right],minlength=len(w))
        if it>=6 and it%9!=0:
            w=correct(left,right,worst[bad],ref[idx[bad]])
        else:
            w=trim(w+corr/np.maximum(count,1)[:,None])
        mask=(count[a]+count[b])>0
    update_skin(r,w)
    for o in r.file.objects:
        if o.id==b'Deformer' and o.props[-1]==b'Cluster' and label(o) in r.weights:put_cluster(o,r.weights[label(o)])
