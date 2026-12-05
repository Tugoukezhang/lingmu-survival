"""Blender 4.2 headless: -b --factory-startup -P tools/blender/perf_decimate.py -- [FBX stems ...]

Read statics in Assets/Art and write review copies to art/raw/decimate. Blender
tessellates the original polygons. Replace only geometry arrays in the original
FBX document to preserve node/mesh IDs, pivots, units, materials and texture links.
"""
import sys
from functools import lru_cache
from pathlib import Path
import tempfile

import bpy
import numpy as np
from io_scene_fbx import encode_bin, parse_fbx

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from perf_collapse import component_extrema, edge_tables, face_vectors, Silhouettes, simplify
from perf_native import Atlas, SharedWedges, locks, orient, reduce_mesh

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / "unity/Assets/Art"
OUT = ROOT / "art/raw/decimate"
BUILDINGS = set("C01 C02 C03 C04".split())
MEDIUM = set("C05 C06 C07 C10 C11 C12 C13 C20 C22 C24 C30".split())
# Counts include the generated trees, expedition nodes and persisted House grid.
REPEATED = set("C15 C21 C22 C23 C24 C25 C26 C27 C28 C38-C40 C39 C40 C41".split())
NATIVE_TARGETS = {"C40_shrub_leafy":3200, "C42_thorn":2500, "C15_campfire_lit":4600,
                  "T01_tree_trunk":900, "C11_shipbox":6000, "C07_tent":6000, "C13_dock":6000}
TEXTURE_LIMITS = {"C01_bld_cottage":.006, "C02_bld_shop_granny":.0025, "C05_airship":.004,
                  "C06_fountain":.003, "C08_chest":.0025,
                  "C09_chest_open":.005, "C11_shipbox":.005, "C12_seedstand":.004,
                  "C23_furn_plant":.0020,
                  "C24_furn_shelf":.0015, "C27_furn_horse":.003, "C28_furn_petbed":.0015,
                  "T02_pickaxe":.0025, "T04_can":.0025}
BOUNDARY_TOLERANCE = {"C06_fountain":.004, "C08_chest":.003, "C29_fence_post":.004,
                      "C22_furn_table":.003, "C26_furn_chime":.003}
DETAIL_MODELS = {"C23_furn_plant", "C24_furn_shelf", "C27_furn_horse", "C28_furn_petbed"}
# Single source triangles identify the connected awning (171 positions) and
# the laboratory's orange door mirror with its full brass ring (270 positions).
DETAIL_COMPONENTS = {"C02_bld_shop_granny":8146,"C04_bld_lab":367}
# Normalized source bounds of the painted front flower and the chest keyhole.
DETAIL_BOXES = {
    "C08_chest": [((.58,0,.012),(.99,.182,.236)),((.807,.457,.115),(.957,.67,.545))],
    # Visible post foot, upper shoulder, painted knot and the thin upper end cap.
    "C29_fence_post": [((.34,.15,0),(.80,.49,.18)), ((.40,.45,.78),(.88,.99,1)),
                       ((.28,.13,.29),(.68,.26,.53)), ((0,0,.95),(1,1,1))],
}


def target(stem):
    code = stem.split("_")[0]
    base = 12000 if code in BUILDINGS else 6000 if code in MEDIUM else 2500
    dense = code in REPEATED or stem in {"C29_fence", "T01_tree_trunk", "T02_pine_trunk"}
    limit = base // 2 if dense else base
    if stem in {"T01_tree_trunk", "T02_pine_trunk"}:
        return min(limit, 900)
    if code in {"C22", "C24"}:
        return 2200
    return limit


def sources():
    return sorted(p for folder in ART.iterdir() if folder.is_dir() and folder.name != "Characters"
                  for p in folder.rglob("*.fbx"))


def child(elem, key):
    return next(k for k in elem.elems if k.id == key)


def array_at(elem, key):
    return np.asarray(child(elem, key).props[0])


def model(path):
    root, version = parse_fbx.parse(str(path))
    objects = child(root, b"Objects").elems
    if any(e.id == b"Deformer" for e in objects):
        raise ValueError(f"Skinned FBX outside the static review: {path}")
    meshes = [e for e in objects if e.id == b"Geometry" and e.props[2] == b"Mesh"]
    if len(meshes) != 1:
        raise ValueError(f"Expected one static geometry in {path}, found {len(meshes)}")
    return root, version, meshes[0]


def geometry(mesh):
    points = array_at(mesh, b"Vertices").reshape(-1, 3)
    corners = array_at(mesh, b"PolygonVertexIndex").astype(np.int32)
    ends = np.flatnonzero(corners < 0)
    corners[ends] ^= -1
    starts = np.r_[0, ends[:-1] + 1].astype(np.int32)
    if np.all(ends - starts == 2):
        tri = np.arange(len(corners)).reshape(-1, 3)
        polys = np.arange(len(tri))
    else:
        temp = bpy.data.meshes.new("P13 tessellation")
        temp.vertices.add(len(points))
        temp.vertices.foreach_set("co", points.astype(np.float32).ravel())
        temp.loops.add(len(corners))
        temp.loops.foreach_set("vertex_index", corners)
        temp.polygons.add(len(starts))
        temp.polygons.foreach_set("loop_start", starts)
        temp.update(calc_edges=True)
        temp.calc_loop_triangles()
        tri = np.empty(len(temp.loop_triangles) * 3, dtype=np.int32)
        polys = np.empty(len(temp.loop_triangles), dtype=np.int32)
        temp.loop_triangles.foreach_get("loops", tri)
        temp.loop_triangles.foreach_get("polygon_index", polys)
        tri = tri.reshape(-1, 3)
        bpy.data.meshes.remove(temp)
    uv_layer = child(mesh, b"LayerElementUV")
    norm_layer = child(mesh, b"LayerElementNormal")
    uv, uv_inv = np.unique(array_at(uv_layer, b"UV").reshape(-1, 2), axis=0, return_inverse=True)
    ui = uv_inv[array_at(uv_layer, b"UVIndex")[tri]]
    norm = array_at(norm_layer, b"Normals").reshape(-1, 3)
    normal_map = child(norm_layer, b"MappingInformationType").props[0]
    ni = array_at(norm_layer, b"NormalsIndex")[corners[tri] if normal_map == b"ByVertice" else tri]
    assert normal_map in {b"ByVertice", b"ByPolygonVertex"}
    assert child(child(mesh, b"LayerElementMaterial"), b"MappingInformationType").props == [b"AllSame"]
    return points, corners[tri], uv, ui, norm, ni, polys


def tri_count(mesh):
    corners = array_at(mesh, b"PolygonVertexIndex")
    return len(corners) - 2 * np.count_nonzero(corners < 0)


def topology(points, faces):
    _, unique = np.unique(points, axis=0, return_inverse=True)
    f = unique[faces]
    edges, degree, _, _ = edge_tables(f, f)
    # Euler characteristic, # of boundary components, singular and miswound edges.
    parent = list(range(int(f.max()) + 1))
    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    border = edges[degree == 1]
    for a, b in border.tolist():
        parent[find(a)] = find(b)
    border_components = len({find(i) for i in np.unique(border).tolist()})
    x, y = f.ravel(), np.roll(f, -1, axis=1).ravel()
    key = np.minimum(x, y) * (int(f.max()) + 1) + np.maximum(x, y)
    _, inv = np.unique(key, return_inverse=True)
    winding = np.bincount(inv, weights=np.sign(y - x))
    boundary_branches = np.count_nonzero(np.bincount(border.ravel()) > 2) if len(border) else 0
    return (len(np.unique(f))-len(edges)+len(f), border_components, int(boundary_branches),
            int(np.sum(degree > 2)), int(np.sum((degree == 2) & (abs(winding) == 2))))


def encode(elem):
    """Use Blender's FBX writer; parsed values already have the original FBX types."""
    methods = {"B":"bool", "C":"char", "Z":"int8", "Y":"int16", "I":"int32", "L":"int64",
               "F":"float32", "D":"float64", "R":"bytes", "S":"string", "i":"int32_array",
               "l":"int64_array", "f":"float32_array", "d":"float64_array", "b":"bool_array", "c":"byte_array"}
    out = encode_bin.FBXElem(elem.id)
    for kind, value in zip(elem.props_type, elem.props):
        getattr(out, "add_" + methods[chr(kind)])(value)
    out.elems.extend(encode(k) for k in elem.elems)
    return out


def set_array(elem, key, data):
    item = child(elem, key)
    item.props[0] = np.ascontiguousarray(data, dtype=np.asarray(item.props[0]).dtype).ravel()


def painted_limits(path, triangles, tight):
    # Keep the airship's painted seams/stripe edges registered on the geometry.
    # A solid-colour patch can tolerate more UV-to-surface movement at game scale.
    atlas = next(p for p in (path.parent/"Textures").iterdir() if p.suffix.lower() in {".jpg",".png"})
    image = bpy.data.images.load(str(atlas),check_existing=False)
    image.scale(512,512)
    pixels=np.empty(512*512*4,dtype=np.float32)
    image.pixels.foreach_get(pixels)
    bpy.data.images.remove(image)
    rgb=pixels.reshape(512,512,4)[:,:,:3].clip(0,1)
    rgb=np.where(rgb<.0031308,12.92*rgb,1.055*rgb**(1/2.4)-.055)
    samples=[]
    for i in range(5):
        for j in range(5-i):
            tex=(i*triangles[:,0]+j*triangles[:,1]+(4-i-j)*triangles[:,2])/4
            x,y=np.clip((tex*512).astype(int),0,511).T
            samples.append(rgb[y,x])
    contrast=np.ptp(samples,axis=0).max(axis=1)
    weight=np.clip((contrast-.055)/.11,0,1)
    return .055*(1-weight)+tight*weight


def chart_guard(path, uv):
    # Thin, concave painted islands can require rejecting an edge even when
    # all three UV corners individually lie inside the island. Check before
    # the geometry is changed so neighbouring triangles retain shared wedges.
    from perf_uvcheck import Footprints
    footprint = Footprints(path)

    @lru_cache(maxsize=100000)
    def inside(chart, ids):
        result, _ = footprint.test(uv[list(ids)], source_chart=chart)
        return result not in {"outside", "degenerate_unresolved"}

    def allowed(face,a,b,c):
        return inside(footprint.chart[face],tuple(sorted((a,b,c))))
    allowed.charts=footprint.chart
    return allowed


def replace_geometry(mesh, points, faces, uv, ui, normals, ni, polygons):
    # Blender removes index-identical polygons on FBX import. Source quads
    # sometimes tessellate into coincident triangles with different UV wedges.
    # Give such faces independent control points while retaining their positions.
    _, first = np.unique(np.sort(faces,axis=1),axis=0,return_index=True)
    duplicate = np.setdiff1d(np.arange(len(faces)),first)
    repeated = (faces[:,0]==faces[:,1]) | (faces[:,1]==faces[:,2]) | (faces[:,2]==faces[:,0])
    separate = np.union1d(duplicate,np.flatnonzero(repeated))
    if len(separate):
        faces=faces.copy()
        extra=points[faces[separate]].reshape(-1,3)
        faces[separate]=np.arange(len(points),len(points)+len(extra)).reshape(-1,3)
        points=np.concatenate((points,extra))
    set_array(mesh, b"Vertices", points)
    pvi = faces.copy()
    pvi[:, -1] ^= -1
    set_array(mesh, b"PolygonVertexIndex", pvi)
    edge = np.sort(np.stack((faces, np.roll(faces, -1, axis=1)), axis=-1).reshape(-1, 2), axis=1)
    _, indices = np.unique(edge, axis=0, return_index=True)
    set_array(mesh, b"Edges", np.sort(indices))
    for layer, attr, indices_key, values, ids in [
        (b"LayerElementUV", b"UV", b"UVIndex", uv, ui),
        (b"LayerElementNormal", b"Normals", b"NormalsIndex", normals, ni)
    ]:
        item = child(mesh, layer)
        kept, remap = np.unique(ids.ravel(), return_inverse=True)
        child(item, b"MappingInformationType").props[0] = b"ByPolygonVertex"
        set_array(item, attr, values[kept])
        set_array(item, indices_key, remap)
    for layer in mesh.elems:
        if layer.id == b"LayerElementSmoothing":
            set_array(layer, b"Smoothing", array_at(layer, b"Smoothing")[polygons])


def process(path, native=None):
    if path.stem=="C29_fence" and native is None:
        from perf_fence import reduce_fence
        reduce_fence()
        return
    root, version, mesh = model(path)
    budget = target(path.stem)
    before = tri_count(mesh)
    if before <= budget:
        print(f"KEEP {path.stem} {before} <= {budget}", flush=True)
        return
    p, f, uv, ui, normals, ni, polygons = geometry(mesh)
    assert len(f) == before
    signature = topology(p, f)
    if native is None:
        native=path.stem in NATIVE_TARGETS
    if not native:
        limit=TEXTURE_LIMITS.get(path.stem)
        if path.stem in {"C02_bld_shop_granny","C05_airship","C06_fountain","C08_chest","C12_seedstand","T02_pickaxe","T04_can"}:
            limit=painted_limits(path,uv[ui],limit)
        guard=chart_guard(path,uv)
        ordered,original_ids=np.unique(p,axis=0,return_inverse=True)
        shared=SharedWedges(ordered,original_ids[f],ui,guard.charts)
        fixed=set(shared.pins)
        detail_region=None
        if path.stem in DETAIL_COMPONENTS:
            verts,ids=np.unique(p,axis=0,return_inverse=True)
            source_faces=ids[f]
            component=np.zeros(len(verts),dtype=bool)
            component[source_faces[DETAIL_COMPONENTS[path.stem]]]=True
            while True:
                members=source_faces[np.any(component[source_faces],axis=1)]
                count=component.sum()
                component[members]=True
                if component.sum()==count:
                    break
            fixed.update(np.flatnonzero(component))
        if path.stem in DETAIL_BOXES:
            positions,point_ids=np.unique(p,axis=0,return_inverse=True)
            local=(positions-positions.min(0))/np.maximum(np.ptp(positions,axis=0),1e-12)
            chosen=np.zeros(len(positions),dtype=bool)
            for low,high in DETAIL_BOXES[path.stem]:
                chosen |= np.all((local>=low)&(local<=high),axis=1)
            if path.stem in {"C02_bld_shop_granny","C08_chest"}:
                # Keep only faces that visibly change in these painted details.
                # Pinning the whole 3-D box would also retain unseen backing.
                detail_region=np.any(chosen[point_ids[f]],axis=1)
            else:
                fixed.update(np.flatnonzero(chosen))
        def collapse(locked=()):
            return simplify(p,f,uv,ui,ni,budget,path.stem=="C38-C40_tree_round",limit,
                            .986 if path.stem=="C21_furn_chair" else .950,
                            boundary_tolerance=BOUNDARY_TOLERANCE.get(path.stem),uv_guard=guard,
                            preserve_vertices=sorted(fixed.union(locked)),seam_info=(guard.charts,shared.cuts))
        if path.stem in DETAIL_MODELS or detail_region is not None:
            from perf_surface import preserve_details
            out_p,out_f,out_uv,out_n,source=preserve_details(path,p,f,uv,ui,collapse,detail_region)
        else:
            out_p,out_f,out_uv,out_n,source=collapse()
        uv_actual = uv[out_uv]
        _,seam_delta=shared.join(out_p,out_f,uv_actual,source)
        if seam_delta.max()>1e-10:
            row=int(seam_delta.argmax())
            raise ValueError(f"Unjoined internal UV edge in {path.stem}, output face {row}, "
                             f"source {source[row]}, chart {guard.charts[source[row]]}: {seam_delta[row]*2048:.2f} texels")
        baseline_uv = uv[ui[source]]
        if np.any(np.sign(np.cross(uv_actual[:,1]-uv_actual[:,0],uv_actual[:,2]-uv_actual[:,0])) *
                  np.cross(baseline_uv[:,1]-baseline_uv[:,0],baseline_uv[:,2]-baseline_uv[:,0]) < -1e-13):
            raise ValueError(f"Atlas winding changed in {path.stem}")
        score = Silhouettes(p,f).score(out_f,out_p)
        save(path,root,version,mesh,p,f,out_p,out_f,uv,out_uv,normals,out_n,source,polygons,budget,score)
        return
    sorted_pos, inverse = np.unique(p,axis=0,return_inverse=True)
    atlas = Atlas(inverse[f], uv, ui)
    from perf_uvcheck import Footprints
    from perf_uvfit import fit_shared
    footprint=Footprints(path)
    shared=SharedWedges(sorted_pos,inverse[f],ui,atlas.chart)
    silhouettes = Silhouettes(p, f)
    fixed = locks(p, f, ui)
    fixed[shared.pins] = True
    if path.stem=="C08_chest":
        edges=edge_tables(inverse[f],ui)[0]
        fixed[component_extrema(sorted_pos,edges,sparse=True)]=True
    target_size = max(budget,NATIVE_TARGETS.get(path.stem,budget))
    original_normals = face_vectors(p, f)
    for attempt in range(32):
        out_p, out_f, tex, shading, source = reduce_mesh(p, f, uv, ui, normals, ni, target_size, fixed)
        if len(out_f) >= before:
            raise ValueError(f"No reduction under the quality constraints on {path.stem}")
        locked_points={tuple(x) for x in sorted_pos[fixed]}
        pinned=np.array([tuple(x) in locked_points for x in out_p])
        out_p=np.clip(orient(out_p,out_f,original_normals[source],pinned),p.min(0),p.max(0))
        dot = np.einsum("ij,ij->i", original_normals[source], face_vectors(out_p, out_f))
        wrong = (dot <= 0) & (np.linalg.norm(original_normals[source],axis=1)>1e-17)
        # Do not flatten a thin closed fragment into two coincident triangles.
        # Source duplicates (often opposite sides with their own UVs) are kept.
        ix=np.unique(out_p,axis=0,return_inverse=True)[1][out_f]
        _,group,occ=np.unique(np.sort(ix,axis=1),axis=0,return_inverse=True,return_counts=True)
        old_ids=np.sort(inverse[f[source]],axis=1)
        for key in np.flatnonzero(occ>1):
            rows=np.flatnonzero(group==key)
            if not np.all(old_ids[rows]==old_ids[rows[0]]):
                wrong[rows]=True
        if wrong.any():
            print("Repair winding",path.stem,attempt,len(out_f),int(wrong.sum()),flush=True)
            affected=np.unique(inverse[f[source[wrong]]])
            neighbors=np.any(np.isin(inverse[f],affected),axis=1)
            fixed[np.unique(inverse[f[neighbors]])] = True
            continue
        after = topology(out_p, out_f)
        if signature[:4] != after[:4] or after[4] > signature[4]:
            edges, degree, _, _ = edge_tables(inverse[f], ui)
            pins = np.zeros(len(sorted_pos),dtype=bool)
            pins[edges[degree != 2]] = True
            grown = np.unique(inverse[f][np.any((fixed | pins)[inverse[f]],axis=1)])
            fixed[grown] = True
            continue
        score = silhouettes.score(out_f, out_p)
        # C40 occupies about twenty pixels in the requested 11 m view.
        # Test its actual game-scale colour and footprint as the final criterion.
        if score < (.925 if path.stem=="C40_shrub_leafy" else .950):
            target_size = max(target_size+5,int(1.25*len(out_f)))
            continue
        tex,_ = shared.join(out_p,out_f,tex,source,uv)
        tex, _ = atlas.fit(tex, out_f, source, out_p, p[f])
        tex,_ = shared.join(out_p,out_f,tex,source)
        tex,wrong = fit_shared(footprint,out_p,out_f,tex,atlas.chart[source])
        old=uv[ui[source]]
        sign=np.cross(old[:,1]-old[:,0],old[:,2]-old[:,0])
        area=np.cross(tex[:,1]-tex[:,0],tex[:,2]-tex[:,0])
        wrong |= (abs(sign)>1e-12) & (area*np.sign(sign)<=0)
        _,deltas=shared.join(out_p,out_f,tex,source)
        wrong |= deltas>1e-10
        if not wrong.any() and path.stem=="C40_shrub_leafy":
            from perf_fence import color_review
            results=color_review(path,p,f,uv[ui],out_p,out_f,tex,
                                 angles=((-34,40),(56,35),(146,45),(-124,50)),cull_backfaces=False)
            print("C40 game camera (yaw, pitch, pixels, IoU, mean RGB, p90, tail)",results,flush=True)
            if min(r[3] for r in results)<.925 or max(r[4] for r in results)>9:
                target_size=int(1.18*len(out_f))
                continue
        if not wrong.any():
            break
        print("Repair UV",path.stem,attempt,len(out_f),int(wrong.sum()),flush=True)
        protected = np.unique(inverse[f[source[wrong]]])
        if attempt>=3 or np.all(fixed[protected]):
            # Preserve the original chart around an immutable geometric face.
            selected=np.unique(atlas.chart[source[wrong]])
            protected=np.unique(inverse[f[np.isin(atlas.chart,selected)]])
        fixed[protected] = True
    else:
        raise ValueError(f"No validated candidate after 32 passes: {path.stem}")
    uv, out_uv = np.unique(tex.reshape(-1,2),axis=0,return_inverse=True)
    normals, out_n = np.unique(shading.reshape(-1,3),axis=0,return_inverse=True)
    save(path,root,version,mesh,p,f,out_p,out_f,uv,out_uv,normals,out_n,source,polygons,budget,score)


def save(path,root,version,mesh,p,f,out_p,out_f,uv,out_uv,normals,out_n,source,polygons,budget,score):
    signature=topology(p,f)
    after = topology(out_p, out_f)
    if signature[:4] != after[:4] or after[4] > signature[4]:
        raise ValueError(f"Topology changed in {path.stem}: {signature} -> {after}")
    before_normals = face_vectors(p, f)[source]
    after_normals = face_vectors(out_p, out_f)
    dot = np.einsum("ij,ij->i", before_normals, after_normals)
    was_degenerate = np.linalg.norm(before_normals, axis=1) == 0
    assert np.all((dot > 0) | was_degenerate), f"Winding changed in {path.stem}"
    assert np.array_equal(p.min(axis=0), out_p.min(axis=0)) and np.array_equal(p.max(axis=0), out_p.max(axis=0))
    if len(out_f) >= len(f):
        raise ValueError(f"No safe reduction for {path.stem}")
    replace_geometry(mesh, out_p, out_f, uv, out_uv, normals, out_n, polygons[source])
    destination = OUT / path.relative_to(ART)
    destination.parent.mkdir(parents=True, exist_ok=True)
    with encode_bin.FBXElem.enable_multithreading_cm():
        output = encode(root)
    with tempfile.NamedTemporaryFile(dir=destination.parent,prefix=".p13-",suffix=".tmp",delete=False) as temp:
        staged=Path(temp.name)
    try:
        encode_bin.write(str(staged), output, version)
        assert tri_count(model(staged)[2]) == len(out_f)
        staged.replace(destination)
    finally:
        staged.unlink(missing_ok=True)
    print(f"MODEL {path.stem} {len(f)} -> {len(out_f)} / {budget}; silhouette {score:.4f}; topology {signature} -> {after}", flush=True)


if __name__ == "__main__":
    args = set(sys.argv[sys.argv.index("--") + 1:]) if "--" in sys.argv else set()
    for path in sources():
        if not args or path.stem in args:
            process(path)
