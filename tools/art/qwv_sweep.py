"""Independent A2 seam/visibility check. python -B tools/art/qwv_sweep.py before|fit|after [P00 ...]"""
# // 12-13 (QW, owner feedback): Use the exact original triangles and the same known seam pairs for both passes, including cases newly hidden at rest.
import csv
import json
from pathlib import Path
import sys
import numpy as np
from numba import njit
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'blender'))
from qwa_motion import ART, ROOT, Rig, channels, child
from qwv_pet import Plush

OUT = ROOT/'art/raw/qwv_check/r2'


# // 12-13 (QW, owner feedback): Split in the bind frame and refit an AABB tree at each integer frame. Keep a single rig resident. 建议
def order(xyz,faces):
    centres=xyz[faces].mean(1)
    n=1<<(len(faces)-1).bit_length()
    ids=np.full(n,-1,np.int32)
    ids[:len(faces)]=np.arange(len(faces))
    m=n
    while m>1:
        rows=ids.reshape((-1,m))
        pos=centres[rows]
        axis=np.ptp(pos,axis=1).argmax(1)
        k=np.take_along_axis(pos,axis[:,None,None],axis=2)[:,:,0]
        k[rows<0]=np.inf
        rows[:]=np.take_along_axis(rows,k.argsort(1),axis=1)
        m//=2
    return ids


@njit(cache=True)
def refit(verts,faces,ids):
    n=len(ids)
    boxes=np.empty((n*2,6))
    for k in range(n):
        f=ids[k]
        for j in range(3):
            a,b,c=verts[faces[f,0],j],verts[faces[f,1],j],verts[faces[f,2],j]
            boxes[n+k,j]=min(a,b,c) if f>=0 else 1e10
            boxes[n+k,j+3]=max(a,b,c) if f>=0 else -1e10
    for k in range(n-1,0,-1):
        for j in range(3):
            boxes[k,j]=min(boxes[2*k,j],boxes[2*k+1,j])
            boxes[k,j+3]=max(boxes[2*k,j+3],boxes[2*k+1,j+3])
    return boxes


# // 12-13 (QW, owner feedback): Two-sided Möller–Trumbore. A seam is exposed if a camera ray can leave its actual intersection with no intervening surface. 建议
@njit(cache=True)
def ray(x,y,z,dx,dy,dz,verts,faces,i):
    a,b,c=faces[i,0],faces[i,1],faces[i,2]
    x-=verts[a,0]
    y-=verts[a,1]
    z-=verts[a,2]
    u,v,w=verts[b,0]-verts[a,0],verts[b,1]-verts[a,1],verts[b,2]-verts[a,2]
    h,j,k=verts[c,0]-verts[a,0],verts[c,1]-verts[a,1],verts[c,2]-verts[a,2]
    p,q,r=dy*k-dz*j,dz*h-dx*k,dx*j-dy*h
    d=u*p+v*q+w*r
    if abs(d)<1.e-14:
        return -1.
    s=(x*p+y*q+z*r)/d
    if s<0 or s>1:
        return -1.
    p,q,r=y*w-z*v,z*u-x*w,x*v-y*u
    t=(dx*p+dy*q+dz*r)/d
    if t<0 or s+t>1:
        return -1.
    return (h*p+j*q+k*r)/d


@njit(cache=True)
def exposed(x,y,z,dirs,verts,faces,ids,boxes):
    n=len(ids)
    stack=np.empty(64,np.int32)
    for d in range(len(dirs)):
        dx,dy,dz=dirs[d]
        stack[0]=1
        size=1
        while size:
            size-=1
            i=stack[size]
            # // 12-13 (QW, owner feedback): Empty branches have reversed bounds. Reject before the direction-dependent slab test.
            if boxes[i,0]>boxes[i,3]: continue
            a,b=(boxes[i,0]-x)/dx,(boxes[i,3]-x)/dx
            c,e=(boxes[i,1]-y)/dy,(boxes[i,4]-y)/dy
            f,g=(boxes[i,2]-z)/dz,(boxes[i,5]-z)/dz
            if max(0.,min(a,b),min(c,e),min(f,g))>min(max(a,b),max(c,e),max(f,g)):
                continue
            if i<n:
                stack[size],stack[size+1]=2*i,2*i+1
                size+=2
            elif ids[i-n]>=0 and ray(x,y,z,dx,dy,dz,verts,faces,ids[i-n])>1.e-6:
                break
        else:
            return d+1
    return 0


# // 12-13 (QW, owner feedback): Test all six edges. Record bind-space triangle indices as well as unoccluded samples for fitting. 建议
@njit(cache=True)
def scan(v,faces,ids,labels,start,ignore,dirs):
    boxes=refit(v,faces,ids)
    n=len(ids)
    stack=np.empty(64,np.int32)
    hits=[]
    for leaf in range(n):
        a=ids[leaf]
        if a<start: continue
        r=n+leaf
        stack[0]=1
        size=1
        while size:
            size-=1
            k=stack[size]
            if (boxes[k,0]>boxes[r,3] or boxes[k,3]<boxes[r,0] or boxes[k,1]>boxes[r,4] or
                boxes[k,4]<boxes[r,1] or boxes[k,2]>boxes[r,5] or boxes[k,5]<boxes[r,2]): continue
            if k<n:
                stack[size],stack[size+1]=2*k,2*k+1
                size+=2
                continue
            b=ids[k-n]
            if b<0 or (b>=start and labels[a]>=labels[b]) or ignore[labels[a],labels[b]]: continue
            found=False
            visible=0
            for s in range(6):
                f=a if s<3 else b
                p,q=faces[f,s%3],faces[f,(s+1)%3]
                x,y,z=v[p,0],v[p,1],v[p,2]
                u,w,h=v[q,0]-x,v[q,1]-y,v[q,2]-z
                t=ray(x,y,z,u,w,h,v,faces,b if s<3 else a)
                if t<0 or t>1: continue
                found=True
                visible=exposed(x+t*u,y+t*w,z+t*h,dirs,v,faces,ids,boxes)
                if visible or not len(dirs): break
            if found: hits.append((a,b,visible))
    return hits


# // 12-13 (QW, owner feedback): Fit in memory before rebuilding any FBX. The final audit always reloads the exported file.
def geometry(base,mode):
    key=base.path.stem+'_evo'
    if mode=='fit':
        obj=Plush(base.path)
        getattr(obj,obj.pet)()
        v=obj.clearance()*obj.axis
        faces=np.array(child(obj.geo,b'PolygonVertexIndex').props[0]).reshape(-1,3)
        faces[:,2]=~faces[:,2]
        parts=obj.parts
        weights={}
        for bone,entries in obj.weights.items():
            indices,values=zip(*entries)
            weights[bone]=np.zeros(len(v))
            weights[bone][list(indices)]=values
        for bone,w in base.weights.items():
            weights.setdefault(bone,np.zeros(len(v)))[:len(w)]=w
        faces=np.vstack([faces,obj.tri])
    else:
        path=(OUT/'before' if mode=='before' else ART/key)/(key+'.fbx')
        obj=Rig(path)
        v,weights=obj.xyz,obj.weights
        geo=next(t for t in obj.file.objects if t.id==b'Geometry')
        faces=np.array(child(geo,b'PolygonVertexIndex').props[0]).reshape(-1,3)
        faces[:,2]=~faces[:,2]
        parts=json.loads(((OUT/'before' if mode=='before' else OUT.parent)/(key+'.json')).read_text())['parts']
    skin={}
    for bone,w in weights.items():
        idx=np.flatnonzero(w)
        skin[bone]=idx,(np.c_[v[idx],np.ones(len(idx))]@np.linalg.inv(base.bind[bone]).T)*w[idx,None]
    base.skin=skin
    base.xyz=v
    tags=np.array([k.split(':')[-1] for k in weights],object)[np.array(list(weights.values())).argmax(0)]
    for g,i,j in parts: tags[i:j]=g
    names,labels=np.unique(tags[faces[:,0]],return_inverse=True)
    return np.ascontiguousarray(faces,dtype=np.int32),names,labels,parts


# // 12-13 (QW, owner feedback): Check upper, follow and side angles at twelve azimuths and three elevations. Leave the first generation seam list frozen. 建议
def check(path,mode):
    base=Rig(path)
    key=path.stem+'_evo'
    start=len(child(next(x for x in base.file.objects if x.id==b'Geometry'),b'PolygonVertexIndex').props[0])//3
    faces,names,l,parts=geometry(base,mode)
    target=OUT/mode
    target.mkdir(exist_ok=True)
    ids=order(base.xyz,faces)
    ignore=np.zeros((len(names),len(names)),bool)
    skip=OUT/'before'/(key+'_seams.json')
    dirs=np.array([[np.sin(a)*np.cos(b)+1e-12,base.sign*np.cos(a)*np.cos(b)+1e-12,np.sin(b)]
                  for b in np.radians([6,23,48]) for a in np.radians(np.arange(0,360,30))])
    def tag(a,b): return names[l[a]]+' / '+names[l[b]]
    def rest(verts):
        return {tag(a,b) for a,b,_ in scan(verts,faces,ids,l,start,ignore,dirs[:0])}
    ref=rest(base.xyz)|rest(base.points(channels(base.file,base.takes['idle'],[0]))[0])
    if mode=='before' or not skip.exists():
        assert mode=='before'
        skip.write_text(json.dumps(sorted(ref)))
    # // 12-13 (QW, owner feedback): New intermittent contacts at a formerly sewn join still need inspection. Only permanent seams in both rest fits are eligible.
    known=set(json.loads(skip.read_text())) & ref
    for i,a in enumerate(names):
        for j,b in enumerate(names):
            ignore[i,j]=a+' / '+b in known
    count={}
    first=set()
    brief={}
    with (target/(key+'_rays.csv')).open('w',newline='',encoding='utf-8-sig') as out:
        log=csv.writer(out)
        log.writerow(['动作','帧','部件','相交三角对','外露三角对','首个可见角度编号','新静态接缝'])
        for act,take in base.takes.items():
            # // 12-13 (QW, owner feedback): Thin only trial poses during tailoring. The two export audits always visit every integer frame. 建议
            ticks=np.arange(base.frames[act]+1)
            if mode=='fit' and 'quick' in sys.argv and act not in ('run','attack','clap','box_01'):
                ticks=np.unique(np.r_[ticks[::7],ticks[-1]])
            frames=base.points(channels(base.file,take,ticks))
            for t,verts in zip(ticks,frames):
                seen={}
                for a,b,d in scan(verts,faces,ids,l,start,ignore,dirs if mode!='fit' or 'rays' in sys.argv else dirs[:0]):
                    s=tag(a,b)
                    row=seen.setdefault(s,[0,0,0])
                    row[0]+=1
                    if d: row[1]+=1
                    if d and not row[2]: row[2]=d
                    if s not in brief: brief[s]=set()
                    brief[s].add(a)
                for s,row in seen.items():
                    log.writerow([act,t,s,*row,int(s in ref)])
                    val=count.setdefault(s,[0,0])
                    val[0]+=1
                    if row[1]: val[1]+=1
                    first.add((act,t))
            del frames
    print(key,len(first),'overlap frames',flush=True)
    for s,idx in sorted(brief.items()):
        pts=base.xyz[faces[list(idx)]].reshape(-1,3)/base.h*[1,base.sign,1]
        print(s,*count[s],np.round(pts.min(0),3),np.round(pts.max(0),3), 'rest' if s in ref else '',flush=True)


if __name__=='__main__':
    mode,*codes=sys.argv[1:]
    for path in sorted(ART.glob('P0*/*.fbx')):
        if not path.stem.endswith('_evo') and (not codes or path.stem[:3] in codes):
            check(path,mode)
