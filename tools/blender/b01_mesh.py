"""Source inspection and UV-locked mobile mesh for the B01 rig (Blender 4.2)."""
from collections import Counter, defaultdict
from pathlib import Path
import math
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from perf_collapse import edge_tables, simplify, Silhouettes
from perf_native import Atlas, charts, SharedWedges

ROOT = HERE.parents[1]
NAME = "B01_fog_guardian"
SOURCE = ROOT / "art/raw/tripo_ch1" / NAME / "tripo_convert_92b0d080-c5a8-49ec-870e-f9f4af9acd42.fbx"
OUT = ROOT / "art/raw/rig_v4" / NAME


def source():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(SOURCE), use_image_search=False)
    obj, = (o for o in bpy.context.scene.objects if o.type == "MESH")
    mat, = obj.data.materials
    image, = [n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE"]
    assert tuple(image.size) == (4096, 4096)
    # Tripo's muzzle and chest pendants project towards -Y. The pet FBX pipeline
    # expects +Y in Blender before its -Z/Y export conversion.
    obj.data.transform(obj.matrix_world)
    obj.matrix_world = Matrix.Identity(4)
    p = np.array([v.co[:] for v in obj.data.vertices])
    lo, hi = p.min(0), p.max(0)
    centre = ((lo[0]+hi[0])/2, (lo[1]+hi[1])/2, lo[2])
    turn = Matrix.Diagonal(Vector((-1., -1., 1., 1.)))
    obj.data.transform(turn @ Matrix.Scale(1/(hi[2]-lo[2]), 4) @ Matrix.Translation(-Vector(centre)))
    obj.data.update()
    return obj, mat, image


def arrays(mesh):
    mesh.calc_loop_triangles()
    points = np.array([v.co[:] for v in mesh.vertices], dtype=np.float64)
    faces = np.array([t.vertices[:] for t in mesh.loop_triangles], dtype=np.int32)
    loops = np.array([t.loops[:] for t in mesh.loop_triangles], dtype=np.int32)
    uv = np.array([v.uv[:] for v in mesh.uv_layers.active.data], dtype=np.float32)
    return points, faces, uv[loops]


def components(n, edges):
    parent = list(range(n))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for a, b in edges:
        a, b = find(a), find(b)
        if a != b:
            parent[b] = a
    groups = defaultdict(list)
    for i in range(n):
        groups[find(i)].append(i)
    return [np.asarray(c, int) for c in sorted(groups.values(), key=len, reverse=True)]


def slices(p, f, axis, at):
    """Exact plane/triangle intersections. Each returned contour stays on one shell."""
    tri = p[f]
    # Use a sub-pixel offset so a plane through a mesh vertex has a unique side.
    at += 0.0000037
    active = (tri[:, :, axis].min(1) < at) & (tri[:, :, axis].max(1) > at)
    a = tri[active]
    b = np.roll(a, -1, axis=1)
    hit = (a[:, :, axis] < at) != (b[:, :, axis] < at)
    a, b = a[hit], b[hit]
    v = a + ((at-a[:,axis]) / (b[:,axis]-a[:,axis]))[:,None] * (b-a)
    if not len(v):
        return []
    pts, ids = np.unique(v.round(6), axis=0, return_inverse=True)
    return [pts[c] for c in components(len(pts), ids.reshape(-1,2).tolist())]


def adjacency(f):
    links = defaultdict(list)
    for i, (a,b,c) in enumerate(f.tolist()):
        for u,v in ((a,b),(b,c),(c,a)):
            links[min(u,v), max(u,v)].append((i, u < v))
    return links


def inspect_geometry(p, f):
    links = adjacency(f)
    duplicates = len(f) - len(np.unique(np.sort(f, axis=1), axis=0))
    count = Counter(map(len, links.values()))
    components_list = components(len(p), links)
    bad = [edge for edge, nbr in links.items() if len(nbr) == 2 and nbr[0][1] == nbr[1][1]]
    print("TOPOLOGY", len(p), "vertices", len(f), "triangles", "edge valences", count,
          "isolated", len(set(range(len(p))) - set(f.ravel().tolist())),
          "duplicate triangles", duplicates, "winding conflicts", len(bad),
          "zero area", int((np.linalg.norm(np.cross(p[f[:,1]]-p[f[:,0]],p[f[:,2]]-p[f[:,0]]),axis=1)<1e-13).sum()),
          "components", len(components_list), flush=True)
    for key, nbr in links.items():
        if len(nbr)>2 or key in bad:
            print("SINGULAR",key,nbr, p[list(key)].round(5).tolist())
    return components_list


def surface_parts(f):
    links = adjacency(f)
    groups = components(len(f), [(v[0][0],v[1][0]) for v in links.values() if len(v)==2])
    part = np.empty(len(f), int)
    for i, rows in enumerate(groups):
        part[rows] = i
    return part


def repair_winding(f, uv, part):
    """Propagate winding across each actual sheet. UVs follow the same corners."""
    pairs = defaultdict(list)
    for edge, entries in adjacency(f).items():
        by_part = defaultdict(list)
        for i, d in entries:
            by_part[part[i]].append((i,d))
        for neighbours in by_part.values():
            if len(neighbours) == 2:
                (a, da), (b, db) = neighbours
                pairs[a].append((b,da==db))
                pairs[b].append((a,da==db))
    toggle = {}
    for i in range(len(f)):
        if i in toggle:
            continue
        toggle[i] = False
        stack, group = [i], []
        while stack:
            a = stack.pop()
            group.append(a)
            for b, flip in pairs[a]:
                val = toggle[a] ^ flip
                if b in toggle:
                    if toggle[b] != val:
                        raise ValueError("Non-orientable source sheet")
                else:
                    toggle[b] = val
                    stack.append(b)
        if sum(toggle[k] for k in group) > len(group)/2:
            for k in group:
                toggle[k] = not toggle[k]
    ids = np.array([i for i in toggle if toggle[i]], int)
    f[ids] = f[ids,::-1]
    uv[ids] = uv[ids,::-1]
    print("Reversed source triangles",ids.tolist(),flush=True)


def interior_candidates(p, f):
    """Screen for enclosed surfaces at rest. Occlusion alone never deletes fur/trim."""
    from mathutils.bvhtree import BVHTree
    from itertools import product
    tree = BVHTree.FromPolygons(p.tolist(), f.tolist(), all_triangles=True)
    dirs = [Vector(v).normalized() for v in product((-1,0,1),repeat=3) if any(v)]
    hidden = []
    for i, (a,b,c) in enumerate(p[f]):
        q = Vector((a+b+c)/3)
        n = (Vector(b)-Vector(a)).cross(Vector(c)-Vector(a)).normalized()
        for d in (n, -n, *dirs):
            if abs(n.dot(d)) > .04 and tree.ray_cast(q + .0000003*d, d)[2] is None:
                break
        else:
            hidden.append(i)
    return np.asarray(hidden,int)


def regions(p,f):
    part = surface_parts(f)
    labels = part.copy()
    # Two sheets make the cloud tail. The hanging tower has its own surface:
    # it meets the cloud trim at non-manifold contacts. Preserve every painted face.
    for i in np.unique(part):
        zone = p[f[part==i].ravel()]
        lo,hi = zone.min(0),zone.max(0)
        if hi[0]-lo[0] > 1:
            labels[part==i] = 0
        elif lo[0]<-.22 and hi[2]<.33:
            labels[part==i] = 1
        elif lo[1]>.16 and hi[2]<.505 and abs(zone[:,0]).max()<.055:
            labels[part==i] = 2
        else:
            labels[part==i] = 3
    return part,labels


def mobile_mesh(mode="mobile"):
    obj, mat, image = source()
    original = obj.data
    p, f, uv = arrays(original)
    part,labels=regions(p,f)
    repair_winding(f, uv, part)
    hidden=interior_candidates(p,f)
    print("No escape ray from face centre in 28 directions at bind",len(hidden),
          "of",len(f),"two single facets",[(int(i),i in hidden) for i in np.flatnonzero(np.bincount(part)[part]==1)],flush=True)
    # Each of the two single-face sheets terminates at a three-way junction
    # inside the pendant trim and has no line of sight from its centre.
    singles = np.flatnonzero(np.bincount(part)[part] == 1)
    assert len(singles)==2 and np.isin(singles,hidden).all()
    keep = ~np.isin(np.arange(len(f)),singles)
    f, uv, part, labels = f[keep], uv[keep], part[keep], labels[keep]
    points, idx = np.unique(p,axis=0,return_inverse=True)
    faces = idx[f]
    uv_values, ui = np.unique(uv.reshape(-1,2),axis=0,return_inverse=True)
    ui = ui.reshape(-1,3)
    atlas = Atlas(faces,uv_values.astype(float),ui)
    atlas.tolerance = 1e-9
    wedges = SharedWedges(points,faces,ui,atlas.chart)
    edges, count, seam, _ = edge_tables(faces,ui)
    x,y,z = points.T
    sw = np.abs(x)
    # Protect facial relief, the gold ear tips, hanging tower and the outer
    # primaries. The geometry-based silhouette cost also protects each feather edge.
    pins = set(np.flatnonzero(((z>.61)&(z<.79)&(y>.09)&(sw<.155)) |
                             (z>.94) | (sw>.596) | ((y>.16)&(sw<.083)&(z>.29)&(z<.53))))
    pins.update(wedges.pins)
    pins.update(edges[count!=2].ravel().tolist())
    if mode != "exact":
        # A UV junction may have a different painted sample on every incident
        # face. Never slide those samples onto an unrelated 3-D endpoint.
        pinned = np.zeros(len(points),bool)
        pinned[list(pins)] = True
        membership=np.unique(np.column_stack((faces.ravel(),atlas.chart.repeat(3))),axis=0)
        pinned[np.bincount(membership[:,0],minlength=len(points))>2]=True
        order = np.argsort(atlas.chart,kind="stable")
        islands = np.split(order,np.flatnonzero(np.diff(atlas.chart[order]))+1)
        areas = abs(np.cross(uv[:,1]-uv[:,0],uv[:,2]-uv[:,0]))
        for island in sorted(islands,key=len):
            vertices = np.unique(faces[island])
            if pinned[vertices].sum()>=3:
                continue
            sharing = pinned[faces[island]].sum(1)
            candidates = island[sharing == sharing.max()]
            chosen = candidates[np.argmax(areas[candidates])]
            pinned[faces[chosen]] = True
        pins.update(np.flatnonzero(pinned))
    guard_cache = {}

    def guard(ancestor,a,b,c):
        key=(ancestor,a,b,c)
        if key not in guard_cache:
            guard_cache[key] = not atlas.bad(uv_values[[[a,b,c]]].astype(float),np.array([ancestor]))[0]
        return guard_cache[key]

    # Endpoint collapse retains authored 3-D samples and exact UV values. All
    # surviving triangles must stay in their own original UV island.
    first_pins=pins.union(edges[seam].ravel().tolist())
    pp,ff,ui_out,_,ancestry = simplify(points,faces,uv_values,ui,ui,23997,
                        texture_error=.045, min_overlap=.985, uv_guard=guard,
                        preserve_vertices=sorted(first_pins), seam_info=(atlas.chart,wedges.cuts))
    assert not atlas.bad(uv_values[ui_out].astype(float),ancestry).any()
    print("Exact UV boundary stage",len(ff),flush=True)
    if mode!="exact":
        from b01_collapse import finish
        pp,ff,ui_out,ancestry=finish(pp,ff,uv_values.astype(float),ui_out,ancestry,points,faces,
                                     atlas.chart,ui,sorted(pins),23999)
        assert len(ff)<=24000
    tex = uv_values[ui_out]
    assert len(np.unique(atlas.chart[ancestry])) == len(atlas.islands)
    before = abs(np.cross(uv[:,1]-uv[:,0],uv[:,2]-uv[:,0])).astype(float)
    after = abs(np.cross(tex[:,1]-tex[:,0],tex[:,2]-tex[:,0])).astype(float)
    retained = np.bincount(atlas.chart[ancestry],weights=after)/np.maximum(1e-18,np.bincount(atlas.chart,weights=before))
    print("REDUCED",mode,len(ff),"chart count",len(atlas.islands),"represented",
          len(np.unique(atlas.chart[ancestry])),"silhouette min IoU",
          round(Silhouettes(points,faces).score(ff,pp),5),"atlas area ratio",after.sum()/before.sum(),
          "worst chart ratio",retained.min(),flush=True)
    # Preserve geometric continuity inside a sheet. Separate shared control
    # points across nonmanifold branches so the rigid pendant can move freely.
    sheet = part[ancestry]
    keys, corners = np.unique(np.column_stack((ff.ravel(),np.repeat(sheet,3))),
                              axis=0,return_inverse=True)
    pos = pp[keys[:,0]]
    faces_out = corners.reshape(-1,3)
    category = np.empty(len(keys),int)
    category[faces_out.ravel()] = np.repeat(labels[ancestry],3)
    mesh = bpy.data.meshes.new(NAME)
    mesh.from_pydata(pos.tolist(),[],faces_out.tolist())
    mesh.update()
    layer = mesh.uv_layers.new(name=original.uv_layers.active.name)
    layer.data.foreach_set("uv",np.ascontiguousarray(tex.flatten()))
    mesh.materials.append(mat)
    mesh.polygons.foreach_set("use_smooth",np.ones(len(ff),dtype=bool))
    obj.data = mesh
    obj.name = NAME
    print("OUTPUT",len(pos),len(faces_out),"skin regions",np.bincount(category).tolist(),flush=True)
    inspect_geometry(pos,faces_out)
    return obj, image, pos, faces_out, category, (p,f,labels)


def inspect():
    obj, _, image = source()
    m = obj.data
    p,f,uv = arrays(m)
    print("SOURCE", Counter(poly.loop_total for poly in m.polygons), "UV", m.uv_layers.active.name,
          "image", image.filepath, "range",p.min(0),p.max(0))
    inspect_geometry(p,f)
    exact, lookup = np.unique(p, axis=0, return_inverse=True)
    print("GEOMETRIC (exact coordinate weld)")
    cs=inspect_geometry(exact,lookup[f])
    for k,c in enumerate(cs):
        print("SHELL",k,len(c),exact[c].min(0).round(4),exact[c].max(0).round(4))
    for shell in range(2):
        sample = lookup[f][np.isin(lookup[f[:,0]], cs[shell])]
        for axis, planes in ((2,[.02,.07,.12,.17,.21,.26,.31,.36,.405,.45,.485,.52,.56,.61,.67,.74,.80,.86,.92,.975]),
                             (0,[-.54,-.44,-.35,-.27,-.225,-.19,-.165,-.14,-.10,0.,.17,.24,.35,.44,.55]),
                             (1,[-.22,-.17,-.13,-.09,-.04,.01,.06,.11,.15,.17,.19,.20,.21,.22,.23,.24,.25])):
            for v in planes:
                contours = [q for q in slices(exact,sample,axis,v) if len(q)>3]
                dims = [j for j in range(3) if j!=axis]
                boxes=[(q[:,dims].min(0).round(3).tolist(),q[:,dims].max(0).round(3).tolist()) for q in contours[:10]]
                print("CUT",shell,"xyz"[axis],v,boxes)


if __name__ == "__main__":
    inspect()
