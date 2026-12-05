"""Endpoint reduction with chart-local UV chains and protected animated facial surfaces."""
import io
import json
from pathlib import Path
import sys

import numpy as np
from numba import njit
from perf2_faceguard import protected_patch
from perf2_chart_overlap import ChartIndex

from perf_collapse import edge_tables,quadrics
from perf2_atlascheck import border_audit,free_sliver,native_owner,verify_render
from perf2_sheets import stretch,surface_motion


@njit
def safe_face(points,uv,faces,ids,fi,j,b,bu,reference,poses,maxstretch):
    tri=faces[fi]
    k,l=tri[(j+1)%3],tri[(j+2)%3]
    x,y=points[k]-points[b],points[l]-points[b]
    n=np.cross(x,y)
    length=np.sqrt(n@n)
    if length<1e-14 or n@reference<.12*length: return False
    old,other,end=uv[ids[fi,j]],uv[ids[fi,(j+1)%3]],uv[ids[fi,(j+2)%3]]
    ab=other-old;ac=end-old
    area0=ab[0]*ac[1]-ab[1]*ac[0]
    ab=other-uv[bu];ac=end-uv[bu]
    area=ab[0]*ac[1]-ab[1]*ac[0]
    if area*area0<=0 or abs(area)<.035*abs(area0):return False
    for v in (k,l):
        a=poses[0,v]-poses[0,b];d0=a@a
        if d0<.003**2:continue
        a=poses[1,v]-poses[1,b]
        limit=max(d0,a@a)*(maxstretch+.001)**2
        for frame in range(1,len(poses)):
            a=poses[frame,v]-poses[frame,b]
            if a@a>limit:return False
    return True


def reduce(pos,original,uv,original_ui,g,locked,poses,owner,target,index):
    faces=original.copy()
    ids=original_ui.copy()
    size=len(owner)
    ancestry=np.arange(len(faces))
    edges,counts,_,owners=edge_tables(faces,ids)
    Q,ref=quadrics(pos,faces,edges,counts,owners)
    pinned=np.zeros(len(pos),bool)
    pinned[locked]=True
    pinned[edges[counts>2]]=True
    pinned[faces[np.linalg.norm(ref,axis=1)<.5]]=True
    pinned[np.r_[pos.argmin(0),pos.argmax(0)]]=True
    wedge={}
    for c,t,u in zip(g.tolist(),original.tolist(),original_ui.tolist()):
        for v,i in zip(t,u):
            key=(c,v);wedge[key]=i if wedge.get(key,i)==i else -1
    for (_,v),u in wedge.items():
        if u<0:pinned[v]=True
    h=np.column_stack((pos,np.ones(len(pos))))
    chart_count=np.bincount(g)
    paths={}
    span=np.ptp(poses[0],axis=0).max()
    poses=np.ascontiguousarray((poses/span).astype(np.float64))
    source_max=stretch(poses,original)['max']
    for limit in (1.,3.):
        while len(faces)>target:
            edges,counts,seams,_=edge_tables(faces,ids)
            stars=[set() for _ in pos]
            nbr=[set() for _ in pos]
            seam=[set() for _ in pos]
            for a,b in edges.tolist():nbr[a].add(b);nbr[b].add(a)
            for a,b in edges[seams].tolist():seam[a].add(b);seam[b].add(a)
            for i,t in enumerate(faces.tolist()):
                for v in t:stars[v].add(i)
            score=np.einsum('eai,eij,eaj->ea',h[edges[:,::-1]],Q[edges].sum(1),h[edges[:,::-1]])
            length=np.sum((pos[edges[:,1]]-pos[edges[:,0]])**2,axis=1)
            score+=.045*length[:,None]
            score[pinned[edges]|(counts[:,None]>2)|(length[:,None]>(.14*span)**2)]=np.inf
            valid=np.flatnonzero(np.isfinite(score.ravel()))
            order=valid[np.argsort(score.ravel()[valid],kind='stable')]
            alive=np.ones(len(faces),bool)
            busy=np.zeros(len(pos),bool)
            removed=0
            for code in order.tolist():
                ei,d=divmod(code,2)
                a,b=map(int,edges[ei])
                if d:a,b=b,a
                if busy[a] or busy[b] or a==b:continue
                shared=stars[a]&stars[b]
                if len(nbr[a]&nbr[b])!=len(shared) or not 1<=len(shared)<=2:continue
                if len(shared)==2 and len(nbr[a])==3 and len(nbr[b])==3:continue
                if len(shared)==1 and len(seam[a]&seam[b]):continue
                if seam[a] and (len(seam[a])!=2 or b not in seam[a]):continue
                groups=[int(g[ancestry[i]]) for i in shared]
                if any(chart_count[c]<=groups.count(c) for c in groups):continue
                updates={}
                if seam[a]:
                    other,=seam[a]-{b}
                    admissible=True
                    for c in set(groups):
                        ua,ub,uo=[wedge.get((c,v),-1) for v in (a,b,other)]
                        if min(ua,ub,uo)<0:admissible=False;break
                        ab=uv[ub]-uv[uo]
                        chain=[ua]
                        for v in (other,b):
                            chain.extend(paths.get((c,min(a,v),max(a,v)),()))
                        samples=uv[chain]-uv[uo]
                        t=np.clip(samples@ab/max(ab@ab,1e-30),0,1)
                        err=np.linalg.norm(samples-t[:,None]*ab,axis=1).max()*size
                        if (err>limit or not free_sliver(uv[ua],uv[ub],uv[uo],c,owner)
                                or not index.clear(uv[ua],uv[ub],uv[uo],c)):
                            admissible=False;break
                        updates[c,min(b,other),max(b,other)]=chain
                    if not admissible:continue
                changes=[]
                for i in stars[a]-shared:
                    j=int(np.argmax(faces[i]==a))
                    c=g[ancestry[i]]
                    value=wedge.get((c,b),-1)
                    if value<0 or not safe_face(pos,uv,faces,ids,i,j,b,value,ref[ancestry[i]],poses,source_max):break
                    changes.append((i,j,value))
                else:
                    if not changes:continue
                    # A tetrahedral pocket can meet the simple link count yet
                    # duplicate a remaining face. Reject this local topology change.
                    left={tuple(sorted(n for n in faces[i] if n!=a)) for i in stars[a]-shared}
                    if any(tuple(sorted(n for n in faces[i] if n!=b)) in left for i in stars[b]-shared):continue
                    for i,j,value in changes:faces[i,j]=b;ids[i,j]=value
                    for i,c in zip(shared,groups):
                        alive[i]=False
                        chart_count[c]-=1
                    Q[b]+=Q[a]
                    busy[list(nbr[a]|nbr[b]|{a,b})]=True
                    paths.update(updates)
                    removed+=len(shared)
                    if len(faces)-removed<=target:break
            if not removed:break
            faces,ids,ancestry=faces[alive],ids[alive],ancestry[alive]
        if len(faces)<=target:break
    return faces,ids,ancestry


def main():
    d=np.load(io.BytesIO(sys.stdin.buffer.read()))
    name=str(d['asset']);folder=Path(str(d['folder']))
    p,f,uv,ui,chart=(d[k] for k in ('p','f','uv','ui','chart'))
    poses=d['poses']
    size=int(d['size'])
    owner=native_owner(uv[ui],chart,size)
    index=ChartIndex(uv[ui],chart)
    patch,metrics=protected_patch(name,p,f,uv[ui],str(d['opened']),str(d['closed']))
    locked=set(np.unique(f[patch]).tolist())|set(d['fixed'].tolist())
    for attempt in range(7):
        h,iu,ancestry=reduce(p,f,uv,ui,chart,list(locked),poses,owner,int(d['target']),index)
        q,inv=np.unique(h,return_inverse=True)
        review=surface_motion(poses,f,uv[ui].astype('f'),poses[:,q],inv.reshape(-1,3),uv[iu].astype('f'))
        pins=review['motion_pin_source_vertices']
        print(name,'pass',attempt+1,'faces',len(h),'motion pins',len(pins),file=sys.stderr,flush=True)
        if not pins:break
        near=np.any(np.isin(f,pins),axis=1)
        extra=set(f[near].ravel().tolist())-locked
        if not extra:raise ValueError((name,'unresolved animated paint drift',review))
        locked.update(extra)
    else:raise ValueError((name,'motion retry limit'))
    assert np.array_equal(ancestry[np.isin(ancestry,np.flatnonzero(patch))],np.flatnonzero(patch))
    keep=patch[ancestry]
    assert np.array_equal(h[keep],f[ancestry[keep]]) and np.array_equal(iu[keep],ui[ancestry[keep]])
    border=border_audit(f,ui,h,iu,chart,chart[ancestry],uv,size)
    metrics.update(border)
    metrics.update(verify_render(name,uv,ui,iu,chart,ancestry,size,folder,border['max_border_deviation_texels']))
    np.savez(folder/'reduction.npz',h=h,iu=iu,ancestry=ancestry,protected=np.flatnonzero(patch),report=json.dumps(metrics))

if __name__=='__main__':
    main()
