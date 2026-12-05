"""Mesh inspection and base-centred transforms for the eight chapter-one props."""
from collections import defaultdict
from functools import lru_cache
from itertools import product

from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np

from b01_mesh import adjacency, components
from perf_collapse import Silhouettes, edge_tables, face_vectors
from perf_native import Atlas

# Source-facing yaw in Blender XY. +Y maps to the project's Unity +Z.
# Keys are visually identified landmarks, including an explicit choice on round props.
FRONT = {
    "A01_noticeboard": (180, "张贴纸张的一面"),
    "A02_inn": (180, "客栈前门"),
    "A03_lighthouse": (180, "塔脚入口"),
    "A04_fishing_rod": (90, "线轮手柄一侧，浮漂在右"),
    "A05_drift_bottle": (180, "能看见瓶内纸卷与瓶颈绳结的一面"),
    "A06_mailbox": (180, "投信口"),
    "A07_camp_flag": (180, "旗面图案"),
    "A08_food_plate": (180, "鱼头在左、配菜在前的摆盘展示面"),
}


def normalize(asset,p,n):
    angle = np.radians(FRONT[asset][0])
    c, s = np.cos(angle), np.sin(angle)
    rot = np.array([[c,-s,0.],[s,c,0.],[0.,0.,1.]])
    q = p @ rot.T
    lo,hi = q.min(0),q.max(0)
    centre = np.array([(hi[0]+lo[0])/2, (hi[1]+lo[1])/2, lo[2]])
    transform = np.eye(4)
    transform[:3,:3],transform[:3,3] = rot,-centre
    return q-centre, n @ rot.T, transform


def footprint_guard(p,f,uv,ui,chart):
    _,inverse = np.unique(p,axis=0,return_inverse=True)
    atlas = Atlas(inverse[f],uv,ui)
    atlas.tolerance = 1e-9
    assert np.array_equal(chart,atlas.chart)
    @lru_cache(maxsize=40000)
    def guard(source,a,b,c):
        return not atlas.bad(uv[np.array([[a,b,c]])],np.array([source]))[0]
    return guard


def finish_static(p,f,uv,ui,ni,normals,chart,locked,budget,stage):
    """Try the existing endpoint finisher on an over-budget prop, preserving chart ancestry."""
    from b01_collapse import finish
    from perf_decimate import topology
    pp,ff,ui_first,_,ancestry = stage
    pos,inv=np.unique(p,axis=0,return_inverse=True)
    fs=inv[f]
    lookup={tuple(v):i for i,v in enumerate(pos)}
    source_ids=np.array([lookup[tuple(v)] for v in pp])
    fixed=set(locked)
    e,count,_,_=edge_tables(fs,ui)
    fixed.update(e[count>2].ravel().tolist())
    fixed.update(np.r_[pos.argmin(0),pos.argmax(0)].tolist())
    atlas=Atlas(fs,uv,ui)
    atlas.tolerance=1e-9
    signature=topology(p,f)
    silhouette=Silhouettes(p,f)
    src_n=defaultdict(set)
    for g,tri,us,ns in zip(chart.tolist(),fs.tolist(),ui.tolist(),ni.tolist()):
        for v,u,n in zip(tri,us,ns):
            src_n[g,v,u].add(n)
    current, cu, ca = ff, ui_first, ancestry
    for _ in range(55):
        if len(current)<=budget:
            break
        step = max(budget, len(current)-max(35,len(current)//25))
        _,out,us,orig=finish(pp,current.copy(),uv,cu.copy(),ca.copy(),pos,fs,chart,ui,sorted(fixed),step)
        if len(out)>=len(current):
            break
        if topology(pp,out)!=signature:
            print("Hold previous topology",len(current),flush=True)
            break
        bad=atlas.bad(uv[us],orig)
        missing=np.setdiff1d(chart,chart[orig])
        if bad.any() or len(missing):
            # Pin just the endpoint removed from an invalid triangle. Pinning
            # both complete vertex fans would also block neighbouring valid collapses.
            previous=np.searchsorted(ca,orig[bad])
            donors=current[previous]
            work=set(source_ids[donors[donors!=out[bad]]].tolist())
            work.update(fs[np.isin(chart,missing)].ravel().tolist())
            if not work-fixed:
                break
            fixed.update(work)
            continue
        if silhouette.score(out,pp)<.975:
            changed=set()
            remaining=np.unique(current)
            for _, original_mask, basis, origin in silhouette.samples:
                xy=np.clip(pp @ basis+origin,0,127)
                trial=silhouette.mask(xy,out)
                if (original_mask&trial).sum() >= .975*(original_mask|trial).sum():
                    continue
                pad=np.pad(original_mask!=trial,1)
                near=np.logical_or.reduce([pad[i:i+128,j:j+128] for i in range(3) for j in range(3)])
                x,y=np.clip(np.rint(xy[remaining]).astype(int),0,127).T
                changed.update(source_ids[remaining[near[y,x]]].tolist())
            if not changed-fixed:
                break
            fixed.update(changed)
            continue
        current,cu,ca = out,us,orig
    if len(current)==len(ff):
        return stage
    nout=ni[ca].copy()
    for row,tri in enumerate(source_ids[current]):
        for k,v in enumerate(tri):
            options=src_n[chart[ca[row]],v,cu[row,k]]
            if not options:
                raise ValueError("No original split normal for a retained UV wedge")
            old=nout[row,k]
            if old not in options:
                nout[row,k]=max(sorted(options),key=lambda j:normals[j] @ normals[old])
    return pp,current,cu,nout,ca


def fix_winding(p,f,ui,ni,normals):
    """Orient only solvable two-sided adjacencies. Preserve the authored outward side."""
    edge_map = adjacency(f)
    neighbours = defaultdict(list)
    for members in edge_map.values():
        if len(members)==2:
            (a,ad),(b,bd) = members
            neighbours[a].append((b,ad==bd))
            neighbours[b].append((a,ad==bd))
    assigned = np.full(len(f),-1,dtype=np.int8)
    flip = np.zeros(len(f),bool)
    unresolved = 0
    fn = face_vectors(p,f)
    authored = normals[ni].mean(1)
    for start in range(len(f)):
        if assigned[start]!=-1:
            continue
        assigned[start] = 0
        stack,group,conflict = [start],[],False
        while stack:
            a=stack.pop()
            group.append(a)
            for b,parity in neighbours[a]:
                sign=assigned[a]^int(parity)
                if assigned[b]<0:
                    assigned[b]=sign
                    stack.append(b)
                elif assigned[b]!=sign:
                    conflict=True
        if conflict:
            unresolved+=1
            continue
        g=np.array(group)
        rev=assigned[g].astype(bool)
        voted = np.einsum("ij,ij->i",fn[g],authored[g]) * np.where(rev,-1,1)
        # Authored split normals also disambiguate an entirely inward-facing sheet.
        if voted.sum()<0:
            rev=~rev
        flip[g]=rev
    f,ui,ni = f.copy(),ui.copy(),ni.copy()
    for a in (f,ui,ni):
        a[flip] = a[flip,::-1]
    corrected_n=face_vectors(p,f)
    wrong_normals=flip & (np.einsum("ij,ij->i",corrected_n,normals[ni].mean(1))<0)
    ni[wrong_normals]+=len(normals)
    return f,ui,ni,np.vstack((normals,-normals)),int(flip.sum()),unresolved


def inspect(p,f,deep):
    used,ids=np.unique(p[f].reshape(-1,3),axis=0,return_inverse=True)
    faces=ids.reshape(-1,3)
    links=adjacency(faces)
    groups=components(len(used),links)
    group_id=np.empty(len(used),int)
    for i,g in enumerate(groups):
        group_id[g]=i
    groups_faces=group_id[faces[:,0]]
    deg=np.array([len(x) for x in links.values()])
    bad=[e for e,m in links.items() if len(m)==2 and m[0][1]==m[1][1]]
    doubled=len(faces)-len(np.unique(np.sort(faces,axis=1),axis=0))
    area=np.linalg.norm(face_vectors(used,faces),axis=1)
    result=dict(open_edges=int((deg==1).sum()),edges_with_3plus_faces=int((deg>2).sum()),
                inconsistent_winding_edges=len(bad), loose_vertices=len(p)-len(np.unique(f)),
                zero_area_triangles=int((area<1e-15).sum()),coincident_triangle_pairs=int(doubled),
                connected_shells=len(groups))
    if not deep:
        return result
    span=np.ptp(used,axis=0).max()
    vertices=used.tolist()
    all_tree=BVHTree.FromPolygons(vertices,faces.tolist(),all_triangles=True)
    rays=[Vector(v).normalized() for v in product((-1,0,1),repeat=3) if any(v)]
    hidden=np.ones(len(faces),bool)
    fn=face_vectors(used,faces)
    for i,(xyz,norm) in enumerate(zip(used[faces].mean(1),fn)):
        n=Vector(norm).normalized()
        pos=Vector(xyz)
        for direction in (n,-n,*rays):
            if abs(n.dot(direction))>.04 and all_tree.ray_cast(pos+direction*(span*1e-6),direction)[2] is None:
                hidden[i]=False
                break
    result["occluded_face_centres_28_rays"]=int(hidden.sum())
    result["occlusion_note"]="28 个方向的射线均受阻；凹槽内壁也可能入选。"
    rows_hidden = np.flatnonzero(hidden)
    groups_hidden = np.split(rows_hidden, np.flatnonzero(np.diff(rows_hidden)>1)+1)
    result["occluded_triangle_ranges_after_cleanup"] = [[int(v[0]), int(v[-1])] for v in groups_hidden if len(v)]
    boundary_group = {group_id[e[0]] for e,m in links.items() if len(m)!=2}
    conflict_group = {group_id[e[0]] for e in bad}
    summaries=[]
    for i,g in enumerate(groups):
        rows=np.flatnonzero(groups_faces==i)
        summary=dict(shell=i,triangles=len(rows),occluded_triangles=int(hidden[rows].sum()),
                     centre=((used[g].max(0)+used[g].min(0))*.5).round(4).tolist())
        if i not in boundary_group and i not in conflict_group:
            a,b,c = used[faces[rows]].transpose(1,0,2)
            summary["closed_signed_volume"] = float(np.einsum("ij,ij->",a,np.cross(b,c))/6)
        if i:
            part=BVHTree.FromPolygons(vertices,faces[rows].tolist(),all_triangles=True)
            other_rows=np.flatnonzero(groups_faces!=i)
            other=BVHTree.FromPolygons(vertices,faces[other_rows].tolist(),all_triangles=True)
            if part.overlap(other):
                gap=0.
            else:
                # Both directions catch a plank endpoint near the middle of a large face.
                gap=min(other.find_nearest(Vector(used[v]))[3] for v in g)
                lo,hi=used[g].min(0)-gap,used[g].max(0)+gap
                near=np.flatnonzero((group_id!=i) & np.all((used>=lo)&(used<=hi),axis=1))
                if len(near):
                    gap=min(gap,min(part.find_nearest(Vector(used[v]))[3] for v in near))
            summary["gap_fraction_of_span"]=round(float(gap/span),6)
        summaries.append(summary)
    result["shells"]=summaries
    result["separated_shells_over_0p1pct"]=[s["shell"] for s in summaries if s.get("gap_fraction_of_span",0)>.001]
    result["fully_occluded_shells"]=[s["shell"] for s in summaries if s["occluded_triangles"]==s["triangles"]]
    result["inward_closed_shells"]=[s["shell"] for s in summaries if s.get("closed_signed_volume",0)<-1e-14]
    return result


def prepare(asset,p,f,ui,ni,polys,normals):
    before=inspect(p,f,False)
    # Delete exact zero-area faces and same-side duplicates only when all
    # authored UV and split-normal corners also match, allowing cyclic order.
    area=np.linalg.norm(face_vectors(p,f),axis=1)
    kept=area>=1e-15
    seen=set()
    duplicates=0
    for i in np.flatnonzero(kept):
        row=list(zip(f[i],ui[i],ni[i]))
        key=min(tuple(row[j:]+row[:j]) for j in range(3))
        if key in seen:
            kept[i]=False
            duplicates+=1
        seen.add(key)
    f,ui,ni,polys=f[kept],ui[kept],ni[kept],polys[kept]
    f,ui,ni,normals,flipped,unresolved=fix_winding(p,f,ui,ni,normals)
    after=inspect(p,f,True)
    return f,ui,ni,polys,normals,dict(mesh_source=before,mesh_after_cleanup=after,
             repair=dict(zero_area_removed=int((area<1e-15).sum()),identical_duplicates_removed=duplicates,
                         winding_flipped_triangles=flipped,unorientable_patches_left=unresolved),
             front_landmark=FRONT[asset][1],yaw_baked_degrees=FRONT[asset][0])
