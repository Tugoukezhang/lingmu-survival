"""Finish a UV-junction-locked endpoint reduction without moving a surviving UV."""
import numpy as np
from perf_collapse import edge_tables, face_vectors, quadrics


def finish(points, faces, uv, ui, ancestry, original_points, original_faces, chart,
           original_uv, fixed, target):
    # Each endpoint must inherit the original painted corner at that precise
    # XYZ on that precise chart. No reprojection, welding of UVs or new samples.
    lookup={tuple(v):i for i,v in enumerate(original_points)}
    source_id=np.array([lookup[tuple(v)] for v in points])
    pinned=np.isin(source_id,fixed)
    wedge={}
    for c,t,ids in zip(chart.tolist(),original_faces.tolist(),original_uv.tolist()):
        for v,i in zip(t,ids):
            k=(c,v)
            wedge[k]=i if wedge.get(k,i)==i else -1
    src_normal=face_vectors(original_points,original_faces)
    src_normal/=np.maximum(1e-20,np.linalg.norm(src_normal,axis=1)[:,None])
    h=np.column_stack((points,np.ones(len(points))))
    edges,counts,_,owners=edge_tables(faces,ui)
    Q,_=quadrics(points,faces,edges,counts,owners)
    # Track *all* original seam samples represented by an edge. The final
    # deviation is measured against the whole polyline, not just the last step.
    paths={}
    upper=0.
    for limit in (.25,.5,1.,2.,3.,5.,8.):
        while len(faces)>target:
            edges,counts,seams,owners=edge_tables(faces,ui)
            nbr=[set() for _ in points]
            stars=[set() for _ in points]
            seam_neighbors=[set() for _ in points]
            for u,v in edges:
                nbr[u].add(v);nbr[v].add(u)
            for u,v in edges[seams]:
                seam_neighbors[u].add(v);seam_neighbors[v].add(u)
            for i,tri in enumerate(faces.tolist()):
                for v in tri:
                    stars[v].add(i)
            score=np.einsum("eai,eij,eaj->ea",h[edges[:,::-1]],Q[edges].sum(1),h[edges[:,::-1]])
            score+=.05*np.linalg.norm(points[edges[:,0]]-points[edges[:,1]],axis=1)[:,None]**2
            blocked=pinned[edges] | (counts[:,None]!=2)
            score[blocked]=np.inf
            valid=np.flatnonzero(np.isfinite(score.ravel()))
            order=valid[np.argsort(score.ravel()[valid],kind="stable")]
            alive=np.ones(len(faces),bool)
            busy=np.zeros(len(points),bool)
            removed=0
            for code in order:
                ei,d=divmod(code,2)
                a,b=edges[ei,::(1 if d==0 else -1)]
                if busy[a] or busy[b]:
                    continue
                if seam_neighbors[a] and (b not in seam_neighbors[a] or len(seam_neighbors[a])!=2):
                    continue
                shared=stars[a]&stars[b]
                if len(nbr[a]&nbr[b])!=2 or len(shared)!=2:
                    continue
                if np.linalg.norm(points[a]-points[b])>.044:
                    continue
                changes=[]
                updates={}
                diff=0.
                if seam_neighbors[a]:
                    other,=seam_neighbors[a]-{b}
                    for si in shared:
                        c=int(chart[ancestry[si]])
                        av,bv,ov=[wedge.get((c,source_id[v]),-1) for v in (a,b,other)]
                        if min(av,bv,ov)<0:
                            diff=np.inf;break
                        chain=[uv[av]]
                        for v in (other,b):
                            edge=(c,min(a,v),max(a,v))
                            if edge in paths:
                                chain.extend(paths[edge])
                        track=np.array(chain)
                        start,end=uv[ov],uv[bv]
                        delta=end-start
                        t=np.clip((track-start)@delta/max(delta@delta,1e-20),0,1)
                        diff=max(diff,float(np.linalg.norm(track-start-t[:,None]*delta,axis=1).max())*4096)
                        updates[c,min(other,b),max(other,b)]=track
                    if diff>limit:
                        continue
                for i in stars[a]-shared:
                    j=int(np.flatnonzero(faces[i]==a)[0]);c=int(chart[ancestry[i]])
                    new_uv=wedge.get((c,source_id[b]),-1)
                    if new_uv<0: break
                    tri=faces[i].copy();tri[j]=b
                    n=np.cross(points[tri[1]]-points[tri[0]],points[tri[2]]-points[tri[0]])
                    if n @ src_normal[ancestry[i]]<=.08*np.linalg.norm(n)+1e-15: break
                    uu=uv[ui[i]].copy()
                    old=np.cross(uu[1]-uu[0],uu[2]-uu[0])
                    uu[j]=uv[new_uv]
                    area=np.cross(uu[1]-uu[0],uu[2]-uu[0])
                    if old*area<=0 or abs(area)<.045*abs(old):break
                    changes.append((i,j,new_uv))
                else:
                    if not changes: continue
                    for i,j,k in changes:
                        faces[i,j]=b;ui[i,j]=k
                    alive[list(shared)]=False
                    Q[b]+=Q[a]
                    busy[list(nbr[a]|nbr[b]|{a,b})]=True
                    paths.update(updates)
                    upper=max(upper,diff)
                    removed+=2
                    if len(faces)-removed<=target:break
            if not removed:break
            faces,ui,ancestry=faces[alive],ui[alive],ancestry[alive]
        print("UV chord pass",limit,"pixels",len(faces),"triangles",flush=True)
        if len(faces)<=target:break
    print("Largest additional UV boundary chord deviation (px)",upper,flush=True)
    return points,faces,ui,ancestry
