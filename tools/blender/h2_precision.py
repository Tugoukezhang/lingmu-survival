"""Blender 4.2 -b --factory-startup -P tools/blender/h2_precision.py -- P03 [P06 ...]
Run h2_review.py before first. Only install a candidate after re-import and checking every frame.
"""
# // 12-12 (QT, precision round): Share the project's FBX writer, UV handling and skin solver.
import gc
import hashlib
import io
import json
from pathlib import Path
import runpy
import subprocess
import sys

import bpy
import numpy as np
from io_scene_fbx import parse_fbx, encode_bin
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from h2_review import ASSETS, CHECK, ROOT, length, load, path, review
from perf_decimate import child, geometry, replace_geometry, set_array, encode
from rig_v4_weights import sample_transforms, read_weights


# // 12-12 (QT, precision round): Sculpt the existing tufts in bind space, tapering to zero before eyes and accessories. 建议
def sculpt(code, p):
    x, y, z = p.T
    off = np.zeros_like(p)
    dx, dy, dz = off.T

    def bell(v, c, r):
        return np.maximum(1 - ((v-c)/r)**2, 0)**2

    # // 12-12 (QT, precision round): Offset cheek centres account for the original asymmetrical, side-curled tails. 建议
    center, side, depth, breadth, lobes = {
        'P00': (-.09, .26, .18, .152, [(.502,.046,.013),(.563,.047,.020),(.627,.052,.014)]),
        'P02': (-.041,.223,.185,.132, [(.527,.042,.017),(.585,.049,.022),(.637,.040,.011)]),
        'P03': (0,.29,.361,.077, [(.352,.054,.012),(.423,.055,.019),(.491,.051,.012)]),
        'P04': (0,.274,-.033,.188, [(.535,.060,.021),(.617,.068,.014)]),
        'P05': (0,.232,.014,.126, [(.56,.041,.012),(.61,.043,.016),(.665,.044,.010)]),
        'P06': (0,.196,.293,.120, [(.424,.046,.012),(.482,.044,.015),(.533,.044,.010)]),
        'B01': (0,.236,.028,.172, [(.617,.045,.012),(.673,.050,.016),(.727,.045,.009)])
    }[code]
    u = abs(x-center)
    cheeks = bell(u, side, .121) * bell(y, depth, breadth)
    dx += np.sign(x-center) * cheeks * sum(bell(z, h, r)*s for h, r, s in lobes)

    # // 12-12 (QT, precision round): Give the chest locks and tail curls separate, broad cushions. Keep the original tips. 建议
    if code in ('P00', 'P02'):
        a = .18 if code == 'P00' else .28
        tail = bell(y, -.36, .2) * bell(x, a, .31)
        folds = [( .44,.10),(.58,.11),(.735,.118)] if code=='P00' else [(.427,.095),(.553,.104),(.65,.078)]
        puff = tail * sum(bell(z, h, w) for h,w in folds)
        dx += .018*puff*np.tanh((x-a)/.095)
        dy -= .014*puff
        dz -= .012*bell(u,.142,.078)*bell(y,.227,.132)*bell(z,.296,.105)
    elif code == 'P03':
        dy -= .017*bell(y,-.444,.11)*bell(z,.226,.14)
        dz -= .016*bell(y,.34,.12)*bell(z,.21,.08)*(.6+.4*bell(abs(x),.083,.07))
    elif code == 'P04':
        dy -= .012*bell(x,0,.223)*bell(y,-.248,.122)*bell(z,.248,.121)
        dy += .011*bell(y,.29,.11)*bell(z,.324,.115)
    elif code == 'P05':
        dy -= .009*bell(abs(x),.071,.09)*bell(y,-.11,.076)*bell(z,.281,.076)
    elif code == 'P06':
        bulge = bell(y,-.335,.245)*(bell(z,.511,.098)+bell(z,.648,.113)+bell(z,.758,.085))
        dx += .015*bulge*np.tanh(x/.15)
        dy -= .013*bulge
        dz -= .009*bell(abs(x),.095,.066)*bell(y,.263,.08)*bell(z,.23,.081)
    else:
        dx -= .016*bell(x,-.407,.20)*bell(y,-.061,.30)*(bell(z,.095,.084)+bell(z,.197,.097))
        dz -= .012*bell(abs(x),.107,.08)*bell(y,.11,.13)*bell(z,.233,.085)
    return off


# // 12-12 (QT, precision round): Angle weighting keeps one normal across UV seams and avoids bias towards skinny triangles.
def normals(p, f):
    n = np.zeros_like(p)
    for i in range(3):
        a, b, c = np.roll(f, -i, axis=1).T
        u, v = p[b] - p[a], p[c] - p[a]
        cr = np.cross(u, v)
        size = length(cr)
        angle = np.arctan2(size, (u*v).sum(1))
        np.add.at(n, a, cr * (angle / np.maximum(size, 1e-20))[:,None])
    return n / np.maximum(length(n)[:,None], 1e-20)


# // 12-12 (QT, precision round): At acute folds keep the smoothed face average in its own hemisphere without splitting the UV seam. 建议
def correct_normals(points, faces, n):
    unique, idx = np.unique(points, axis=0, return_inverse=True)
    v = idx[faces]
    cr = np.cross(points[faces[:,1]]-points[faces[:,0]],points[faces[:,2]]-points[faces[:,0]])
    cr /= length(cr)[:,None]
    smooth = np.zeros_like(unique)
    np.add.at(smooth,idx,n)
    for _ in range(64):
        smooth /= np.maximum(length(smooth)[:,None],1e-15)
        cos = (smooth[v].mean(1)*cr).sum(1)
        bad = cos < .02
        if not bad.any():
            return smooth[idx]
        correction = (.041-cos[bad])[:,None]*cr[bad]
        for corner in v[bad].T:
            np.add.at(smooth,corner,correction)
    raise ValueError(('normal conflict',cos.min(),bad.sum()))


def edge_table(f):
    pairs = np.stack([f, np.roll(f, -1, axis=1)], axis=2).reshape(-1,2)
    edges, index, count = np.unique(np.sort(pairs,axis=1), axis=0, return_inverse=True, return_counts=True)
    return edges, index.reshape(-1,3), count


# // 12-12 (QT, precision round): Prioritise the curved silhouette with the greatest chord error at each pet's scale. 建议
def round_edges(code, p, f, w):
    edges, indices, degree = edge_table(f)
    a, b = edges.T
    n = normals(p, f)
    mid, e = (p[a]+p[b])*.5, p[b]-p[a]
    x, y, z = mid.T
    span = length(e)
    # // 12-12 (QT, precision round): Cubic point-normal midpoint, constrained by the shortest adjacent altitude. 建议
    bend = (n[b]*(n[b]*e).sum(1)[:,None] - n[a]*(n[a]*e).sum(1)[:,None]) / 8
    area = length(np.cross(p[f[:,1]]-p[f[:,0]], p[f[:,2]]-p[f[:,0]]))
    alt = np.full(len(a), np.inf)
    np.minimum.at(alt, indices.ravel(), np.repeat(area,3))
    cap = np.minimum(.114*span, .168*alt/np.maximum(span,1e-12))
    bend *= np.minimum(1, cap/np.maximum(length(bend),1e-15))[:,None]
    bend[:,2] = np.maximum(bend[:,2], p[:,2].min()-z)
    stability = abs(w[a]-w[b]).sum(1)
    importance = np.ones(len(a))
    ear = {'P00':.69,'P02':.66,'P03':.56,'P04':.78,'P05':.71,'P06':.561,'B01':.75}[code]
    importance[z>ear] *= 1.75
    importance[z<.115] *= 2.8
    importance[length(sculpt(code,mid))>.001] *= 2.55
    if code=='P03':
        importance[(y>.29)&(z>.47)] *= 1.75
    if code in ('P00','P02','B01'):
        importance[(y>.3)&(z>.2)&(z<.45)] *= 1.75
    if code=='P05':
        importance[(abs(x)>.277)&(z<.51)] *= 2.05
    if code=='P04':
        importance[(y>.22)|(abs(x)>.31)] *= 1.85
    if code=='B01':
        importance[(abs(x)>.43)|(z>.62)] *= 1.65
    # // 12-12 (QT, precision round): Avoid splitting skin folds or sewing edges. Keep room for extra shell passes on mobile. 建议
    score = length(bend)*importance/(1+4*stability)
    score[(degree!=2)|(stability>.58)|((n[a]*n[b]).sum(1)<-.18)|(z<.006)] = 0
    limit = {'P00':1810,'P02':742,'P03':997,'P04':1690,'P05':690,'P06':295,'B01':498}[code]
    selected = np.argsort(-score)[:limit]
    assert np.all(score[selected]>0)
    new = np.full(len(edges), -1, dtype=int)
    new[selected] = np.arange(len(p),len(p)+len(selected))
    pts = np.vstack([p, mid[selected]+bend[selected]])
    return pts, new[indices], edges[selected], length(bend[selected])


# // 12-12 (QT, precision round): Bisect wedges within each original triangle. UV seam sides never share an interpolated UV.
def stitch(points, faces, corners, split):
    result, tex, parent = [], [], []
    for i, (f, m) in enumerate(zip(faces.tolist(), split.tolist())):
        count = sum(k>=0 for k in m)
        if not count:
            result.append(f)
            tex.append(corners[i])
            parent.append(i)
            continue
        j = next(j for j in range(3) if m[j]>=0 and (count==3 or m[j-1]<0))
        ids = (f[j:]+f[:j]) + (m[j:]+m[:j])
        u = np.roll(corners[i],-j,axis=0)
        uv = np.vstack((u, (u+np.roll(u,-1,axis=0))*.5))
        if count==1:
            chunks = [[0,3,2],[3,1,2]]
        elif count==2:
            d1 = points[ids[3]]-points[ids[2]]
            d2 = points[ids[0]]-points[ids[4]]
            chunks = [[3,1,4]]+([[0,3,2],[3,4,2]] if d1@d1 < d2@d2 else [[0,3,4],[0,4,2]])
        else:
            chunks = [[0,3,5],[3,1,4],[5,4,2],[3,4,5]]
        for tri in chunks:
            result.append([ids[k] for k in tri])
            tex.append(uv[tri])
            parent.append(i)
    uv, ui = np.unique(np.asarray(tex).reshape(-1,2), axis=0, return_inverse=True)
    return np.asarray(result), uv, ui.reshape(-1,3), np.asarray(parent)


# // 12-12 (QT, precision round): Use nearest original skin, with the source edge as fallback where other shells overlap. 建议
def transfer(p, f, w, new, parents):
    tree = BVHTree.FromPolygons(p.tolist(),f.tolist(),all_triangles=True)
    extra = (w[parents[:,0]] + w[parents[:,1]])*.5
    out = np.vstack([w,extra])
    donors = np.vstack([np.repeat(np.arange(len(p))[:,None],2,axis=1), parents])
    moved = np.r_[np.flatnonzero(length(new[:len(p)]-p) > 1e-6), np.arange(len(p),len(new))]
    for i in moved:
        pos = new[i]
        hit, _, t, _ = tree.find_nearest(pos)
        a,b,c = f[t]
        if not any(v in f[t] for v in donors[i]):
            continue
        u,v = np.linalg.lstsq(np.stack((p[b]-p[a],p[c]-p[a]),axis=1), np.asarray(hit)-p[a], rcond=None)[0]
        out[i] = (1-u-v)*w[a] + u*w[b] + v*w[c]
    extra = out[moved]
    extra[extra<.019999] = 0
    np.put_along_axis(extra, np.argsort(-extra,axis=1)[:,4:], 0, axis=1)
    out[moved] = extra/extra.sum(1)[:,None]
    return out


# // 12-12 (QT, precision round): Keep original face orientation and sole height. Back off a sculpt stroke on a sliver if needed. 建议
def protect(p, f, pts, faces, parent, delta):
    normals0 = np.cross(p[f[:,1]]-p[f[:,0]],p[f[:,2]]-p[f[:,0]])[parent]
    weights = 1/np.bincount(parent)[parent]
    for _ in range(14):
        xyz = pts+delta
        cross = np.cross(xyz[faces[:,1]]-xyz[faces[:,0]],xyz[faces[:,2]]-xyz[faces[:,0]])
        bad = ((cross*normals0).sum(1) < .16*weights*(normals0**2).sum(1))
        if not bad.any():
            return xyz
        delta[np.unique(faces[bad])] *= .5
    raise ValueError('Unresolved overturned triangles')


# // 12-12 (QT, precision round): Find every strained edge against BOTH single baselines. Work on its two-ring only. 建议
def relax(points, graph, weights, poses):
    palette = np.argsort(-weights, axis=1)[:,:4]
    compact = np.take_along_axis(weights, palette, axis=1)
    a, b = graph.T
    bind = length(points[a]-points[b])
    peak = np.zeros(len(a))
    src = np.column_stack((points,np.ones(len(points)))).astype('f')
    for j, matrix in enumerate(poses):
        p = np.einsum('vkij,vj,vk->vi',matrix[palette],src,compact)
        dist = length(p[a]-p[b])
        if not j:
            idle = dist
        peak = np.maximum(peak,dist)
    ratio = peak/np.maximum(1e-6, np.minimum(idle, bind))
    bad = (ratio>1.765) & (np.minimum(idle,bind)>1e-6)
    if not bad.any():
        return weights
    inner = np.unique(graph[bad])
    ring = np.unique(graph[np.isin(graph,inner).any(1)])
    local = graph[np.isin(graph,ring).any(1)]
    ids, inverse = np.unique(local,return_inverse=True)
    request = io.BytesIO()
    np.savez(request, points=points[ids], graph=inverse.reshape(-1,2), weights=weights[ids],
             poses=poses, fixed=~np.isin(ids,ring))
    print('H2 local strain',len(inner),'vertices, peak',float(ratio[bad].max()),flush=True)
    solved = subprocess.run(['python','-B','-c',"""
import sys, io, numpy as np
sys.path.insert(0,sys.argv[1])
from rig_v4_weights import solve_palette,mobile_weights
with np.load(io.BytesIO(sys.stdin.buffer.read())) as data:
    p,g,w,t,fixed = [data[k] for k in ('points','graph','weights','poses','fixed')]
# // 12-12 (QT, precision round): Keep feet mobile by changing as few original influences as possible. 建议
rest = np.broadcast_to(np.eye(4,dtype='f')[:3],t.shape[1:])
for base in [t,np.concatenate([rest[None],t]),t]:
    for _ in range(4):
        w,checked,r = solve_palette(p,g,w,base,False,fixed=fixed,goal=1.67,threshold=1.746)
        if r.max()<1.78: break
        pair = g[checked[r>1.75]]
        ends,idx = np.unique(pair,return_inverse=True)
        total = np.zeros_like(w)
        for v in pair.T: np.add.at(total,v,w[pair].mean(1))
        update = ends[~fixed[ends]]
        w[update] = mobile_weights(total[update]/total[update].sum(1)[:,None])
output=io.BytesIO()
np.save(output,w)
sys.stdout.buffer.write(output.getvalue())
""",str(HERE)],input=request.getvalue(),stdout=subprocess.PIPE,check=True)
    weights[ids] = np.load(io.BytesIO(solved.stdout))
    return weights


# // 12-12 (QT, precision round): Close the exposed chest rim on the hedgehog. Let the rim follow the underside of its chin. 建议
def neckline(code, p, f, w):
    if code not in ('P03','P04'):
        return p, w
    x, y, z = p.T
    moved = p.copy()
    if code=='P03':
        edges, _, degree = edge_table(f)
        border = np.unique(edges[degree==1])
        tree = BVHTree.FromPolygons(p.tolist(),f.tolist(),all_triangles=True)
        w = w.copy()
        for k in border:
            if not (abs(x[k])<.134 and .32<y[k]<.4 and .29<z[k]<.318):
                continue
            hit, _, tri, dist = tree.ray_cast((x[k],y[k],z[k]+.0001),(0,0,1),.02)
            if hit is None:
                continue
            a,b,c = f[tri]
            u,v = np.linalg.lstsq(np.stack((p[b]-p[a],p[c]-p[a]),axis=1),np.array(hit)-p[a],rcond=None)[0]
            moved[k,2] = hit.z-.0001
            w[k] = np.maximum(0,(1-u-v)*w[a]+u*w[b]+v*w[c])
            w[k,np.argsort(-w[k])[4:]] = 0
            w[k] /= w[k].sum()
    else:
        # // 12-12 (QT, precision round): Blend the two shark cheek bulges into one continuous round jaw below the eyes. 建议
        def fade(a):
            s = np.clip(a,0.,1.)
            return s*s*(3-2*s)
        mask = fade((abs(x)-.21)/.055)*fade((.164-abs(y))/.09)*fade((z-.482)/.045)*fade((.695-z)/.063)
        width = .291-4*(z-.571)**2-2.1*(y-.006)**2-6*np.maximum(.55-z,0)**2
        moved[:,0] += np.sign(x)*mask*np.clip(width-abs(x),-.014,.014)
        w = transfer(p,f,w,moved,np.empty((0,2),int))
    return protect(p,f,p,f,np.arange(len(f)),moved-p), w


# // 12-12 (QT, precision round): Hash all immutable FBX records, including every curve, cluster transform and material.
def signature(root):
    h = hashlib.sha256()
    def visit(e):
        if e.id in (b'CreationTime',b'FileId'):
            return
        h.update(e.id)
        h.update(bytes(e.props_type))
        for value in e.props:
            h.update(value.tobytes() if hasattr(value,'tobytes') else repr(value).encode())
        for c in e.elems:
            if e.id==b'Geometry' and c.id in (b'Vertices', b'PolygonVertexIndex', b'Edges',
                    b'LayerElementUV', b'LayerElementNormal', b'LayerElementSmoothing'):
                continue
            if e.id==b'Deformer' and c.id in (b'Indexes',b'Weights'):
                continue
            visit(c)
    visit(root)
    return h.hexdigest()


def decoded(src):
    tree, ver = parse_fbx.parse(str(src))
    objects = child(tree, b'Objects').elems
    geo, = [e for e in objects if e.id==b'Geometry' and e.props[2]==b'Mesh']
    return tree, ver, objects, geo


# // 12-12 (QT, precision round): Patch just geometry and skin arrays in the original file. Avoid re-baking takes.
def refine(code, source, dest, before):
    obj, arm, acts = load(source)
    tree, version, objects, mesh = decoded(source)
    digest = signature(tree)
    p, f, uv, ui, normal, ni, _ = geometry(mesh)
    assert len(f)==before['triangles'] and len(p)==len(obj.data.vertices)
    assert np.allclose(p, np.array([v.co[:] for v in obj.data.vertices]),atol=1e-6)
    names = [bone.name for bone in arm.data.bones]
    old = read_weights(obj,names)
    pts, split, parents, rises = round_edges(code,p,f,old)
    faces, atlas, wedges, ancestry = stitch(pts,f,uv[ui],split)
    base = np.vstack([p,p[parents].mean(1)])
    result = protect(p,f,base,faces,ancestry,pts-base+sculpt(code,pts))
    weights = transfer(p,f,old,result,parents)
    result, weights = neckline(code,result,faces,weights)
    edges,_,_ = edge_table(faces)
    mat = np.asarray(obj.matrix_world)
    world = result @ mat[:3,:3].T + mat[:3,3]
    poses = sample_transforms(arm,names,1+int(max(act.frame_range[1] for act in acts.values())))
    weights = relax(world,edges,weights,poses)
    assert np.allclose(weights.sum(1),1,atol=1e-6) and weights.min()>=0 and (weights>0).sum(1).max()<=4
    cols = set()
    for node in objects:
        if node.id!=b'Deformer' or node.props[2]!=b'Cluster':
            continue
        name = node.props[1].split(b'\0')[0].decode()
        col = names.index(name)
        rows = np.flatnonzero(weights[:,col])
        if not any(e.id==b'Indexes' for e in node.elems):
            assert not len(rows)
            continue
        cols.add(col)
        source_weights = np.zeros(len(p))
        source_weights[child(node,b'Indexes').props[0]] = child(node,b'Weights').props[0]
        assert np.allclose(source_weights,old[:,col],atol=1e-6)
        set_array(node,b'Indexes',rows)
        set_array(node,b'Weights',weights[rows,col])
    assert set(np.flatnonzero(weights.any(0))) <= cols
    # // 12-12 (QT, precision round): Preserve coincident seam directions and custom normals outside sculpted areas. 建议
    n = normals(result,faces)
    oldnorm = np.zeros_like(p)
    np.add.at(oldnorm,f.ravel(),normal[ni.ravel()])
    oldnorm /= np.maximum(length(oldnorm)[:,None],1e-15)
    n[:len(p)] = .66*n[:len(p)]+.34*oldnorm
    _, copies = np.unique(p,axis=0,return_inverse=True)
    merged = np.zeros_like(p)
    np.add.at(merged,copies,n[:len(p)])
    n[:len(p)] = merged[copies]
    n /= np.maximum(length(n)[:,None],1e-15)
    n = correct_normals(result,faces,n)
    assert np.min(length(n))>.999
    replace_geometry(mesh,result,faces,atlas,wedges,n,faces,ancestry)
    assert len(faces)<=(25000 if code=='B01' else 14500)
    assert len(child(mesh,b'Vertices').props[0])==len(result)*3
    encode_bin.write(str(dest),encode(tree),version)
    del tree, objects, mesh
    tree, _, objects, mesh = decoded(dest)
    assert signature(tree)==digest
    saved, sf, suv, sui, _, _, _ = geometry(mesh)
    assert np.array_equal(saved,result) and np.array_equal(sf,faces) and np.array_equal(suv[sui],atlas[wedges])
    # // 12-12 (QT, precision round): Verify signed UV coverage per original face, even on mirrored islands.
    def areas(t):
        a,b,c = t.transpose(1,0,2)
        return (b[:,0]-a[:,0])*(c[:,1]-a[:,1])-(b[:,1]-a[:,1])*(c[:,0]-a[:,0])
    err = np.max(abs(np.bincount(ancestry,areas(atlas[wedges]))-areas(uv[ui])))
    assert err<1e-12
    return dict(immutable_sha256=digest, uv_max_error=float(err), new_points=len(parents),
                shaped_points=int(np.sum(length(result[:len(p)]-p)>1e-6)),
                max_sculpt=float(length(result[:len(p)]-p).max()),
                weight_changes=int((abs(weights[:len(p)]-old).max(1)>1e-6).sum()),
                median_chord_correction=float(np.median(rises)), max_influences=int((weights>0).sum(1).max()))


# // 12-12 (QT, precision round): Collapse can leave opposite triangles on small ornaments. Keep the outward face and reuse its bake.
def finish_lod(data):
    high, low = data['high'], data['low']
    m = low.data
    pts = np.asarray([v.co[:] for v in m.vertices])
    f = np.asarray([t.vertices[:] for t in m.polygons])
    uv = np.asarray([t.uv[:] for t in m.uv_layers.active.data]).reshape(-1,3,2)
    src = [v.co[:] for v in high.data.vertices]
    tree = BVHTree.FromPolygons(src,[p.vertices[:] for p in high.data.polygons],all_triangles=True)
    _, index, counts = np.unique(np.sort(f,axis=1),axis=0,return_inverse=True,return_counts=True)
    keep = np.ones(len(f),bool)
    for k in np.flatnonzero(counts>1):
        ids = np.flatnonzero(index==k)
        a,b,c = pts[f[ids]].transpose(1,0,2)
        normal = np.asarray(tree.find_nearest((a[0]+b[0]+c[0])/3)[1])
        keep[ids] = False
        keep[ids[(np.cross(b-a,c-a)@normal).argmax()]] = True
    f, uv = f[keep],uv[keep]
    # // 12-12 (QT, precision round): Hit the exact budget on open shells by refining long boundary edges within the baked UV triangle. 建议
    extra = 2400-len(f)
    assert extra>=0
    edges, labels, degree = edge_table(f)
    metrics = length(pts[edges[:,0]]-pts[edges[:,1]])
    metrics[degree!=1] = 0
    cut = np.full(len(edges),-1,int)
    selected = []
    touched = set()
    for i in np.argsort(-metrics):
        if len(selected)==extra:
            break
        if not metrics[i] or touched.intersection(edges[i]):
            continue
        cut[i] = len(pts)+len(selected)
        selected.append(i)
        touched.update(edges[i])
    assert len(selected)==extra
    if extra:
        midpoints = pts[edges[selected]].mean(1)
        for i, center in enumerate(midpoints):
            closest = np.asarray(tree.find_nearest(center)[0])
            delta = closest-center
            midpoints[i] += delta*min(1,.001/max(np.linalg.norm(delta),1e-12))
        pts = np.vstack((pts,midpoints))
        f,tex,wedges,_ = stitch(pts,f,uv,cut[labels])
        uv = tex[wedges]
    used, remap = np.unique(f,return_inverse=True)
    pts, f = pts[used],remap.reshape(-1,3)
    n = correct_normals(pts,f,normals(pts,f))
    assert len(f)==2400 and np.min(length(n))>.999
    ready = bpy.data.meshes.new('lod1')
    ready.from_pydata(pts.tolist(),[],f.tolist())
    ready.update()
    ready.uv_layers.new(name='lod1').data.foreach_set('uv',uv.astype('f').ravel())
    ready.polygons.foreach_set('use_smooth',np.ones(len(f),bool))
    ready.normals_split_custom_set_from_vertices(n.tolist())
    low.data = ready
    data['only'](low)
    bpy.ops.wm.obj_export(filepath=str(data['out']),export_selected_objects=True,apply_modifiers=True,
                         export_uv=True,export_normals=True,export_materials=False,export_triangulated_mesh=True,
                         export_vertex_groups=False,forward_axis='NEGATIVE_Z',up_axis='Y')
    print('H2 LOD1',data['asset'],'faces',len(f),'paired faces cleaned',int(sum(~keep)),flush=True)


# // 12-12 (QT, precision round): Use the project's rest-pose collapse, unwrap and 512 colour bake for every changed FBX.
def bake(code):
    saved = sys.argv
    try:
        sys.argv = ['blender','--',ASSETS[code]]
        finish_lod(runpy.run_path(str(HERE/'lod1_build.py'),run_name='__main__'))
    finally:
        sys.argv = saved


def process(code):
    source = path(code)
    before = json.loads((CHECK/f'{code}_before.json').read_text(encoding='utf-8'))
    candidate = CHECK/'tmp'/(ASSETS[code]+'.fbx')
    candidate.parent.mkdir(exist_ok=True)
    extra = refine(code,source,candidate,before)
    gc.collect()
    print('H2 result',code,extra,flush=True)
    after = review(code,'after',candidate)
    after['verification'] = extra
    (CHECK/f'{code}_after.json').write_text(json.dumps(after,indent=2), encoding='utf-8')
    assert after['bones']==before['bones'] and after['materials']==before['materials']
    assert after['clips'].keys()==before['clips'].keys() and len(after['islands'])==len(before['islands'])
    for name, row in after['clips'].items():
        assert all(before['clips'][name][k]==row[k] for k in ('start','end'))
        assert max(row['peak'],row['idle_only'],row['bind_only'])<=1.8, (name,row)
    candidate.replace(source)
    bake(code)
    # // 12-12 (QT, precision round): Retain explicit exceptions where nearest Bone2 skinning overstretches the far mesh.
    from h2_far import bind
    bind(code)


if __name__=='__main__':
    import traceback
    failures = []
    for code in sys.argv[sys.argv.index('--')+1:]:
        try:
            process(code)
        except Exception:
            traceback.print_exc()
            failures.append(code)
        bpy.ops.wm.read_factory_settings(use_empty=True)
        gc.collect()
    if failures:
        raise RuntimeError(f'Failed checks on {failures}')
