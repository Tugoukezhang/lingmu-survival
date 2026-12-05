"""Build P13b candidates from the installed FBXs. Blender -b -P this -- <IDs>."""
import json
import io
import shutil
import subprocess
import sys
from pathlib import Path

import bpy
import numpy as np
from io_scene_fbx import encode_bin

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from perf2_assets import (BUDGET, CHAR, CHESTS, PROPS, ROOT, array_at, child, digest,
                          document, named, output, source, texture)
from perf_collapse import Silhouettes, edge_tables, simplify
from perf_decimate import geometry, replace_geometry, set_array, topology
from perf_native import charts
from rig_v4_fbx import encode_element


def skin(objects, count):
    clusters = [e for e in objects if e.id == b"Deformer" and e.props[2] == b"Cluster"]
    weights = np.zeros((count, len(clusters)), dtype=np.float64)
    for i, node in enumerate(clusters):
        if any(c.id == b"Indexes" for c in node.elems):
            weights[array_at(node, b"Indexes"), i] = array_at(node, b"Weights")
    return clusters, weights


def clamp_skin(weights):
    if np.any(weights < 0) or np.any(weights.sum(1) <= 0):
        raise ValueError("Invalid source skin weights")
    result = weights.copy()
    if np.any(np.count_nonzero(result, axis=1) > 4):
        keep = np.argsort(-result, axis=1, kind="stable")[:, :4]
        result.fill(0.)
        np.put_along_axis(result, keep, np.take_along_axis(weights, keep, axis=1), axis=1)
    return result / result.sum(1)[:, None]


def face_patch(asset, points, faces, texcoords):
    """Pin entire triangles enclosing the eyes/lids and mouth at bind pose."""
    eyes = json.loads((ROOT / "tools/eyes/eyes.json").read_text(encoding="utf8")).get(asset)
    lo, hi = points.min(0), points.max(0)
    centre = (lo + hi) / 2
    size = 1.05 * max(hi[0] - lo[0], hi[2] - lo[2])
    sign = (1 if eyes["side"] == "pos" else -1) if eyes else (-1 if asset != "A01_player_rig" else 1)
    sx = .5 - sign * (points[:, 0] - centre[0]) / size
    sy = .5 - (points[:, 2] - centre[2]) / size
    front = sign * (points[:, 1] - centre[1]) / (hi[1] - lo[1])
    low = np.stack((sx[faces].min(1), sy[faces].min(1)), axis=1)
    high = np.stack((sx[faces].max(1), sy[faces].max(1)), axis=1)
    if eyes:
        eye = np.array(eyes["eyes"]) / 768.
        xmin, xmax = (eye[:, 0] - eye[:, 2]*1.65).min(), (eye[:, 0] + eye[:, 2]*1.65).max()
        ymin, ymax = (eye[:, 1] - eye[:, 2]*1.65).min(), (eye[:, 1] + eye[:, 2]*3.5).max()
    else:
        xmin, xmax, ymin, ymax = .32, .68, .17, .49
    patch = ((high[:, 0] >= xmin) & (low[:, 0] <= xmax) & (high[:, 1] >= ymin) &
             (low[:, 1] <= ymax) & (front[faces].max(1) >= -.035))
    if not eyes:
        return patch
    # Also pin triangles actually painted by the installed blink swap. JPEG
    # encoding noise is filtered by the mean change in each 8x8 block.
    import OpenImageIO as oiio
    def pixels(path):
        image = oiio.ImageInput.open(str(path))
        try:
            return image.read_image(oiio.UINT8)[:, :, :3]
        finally:
            image.close()
    opened = pixels(texture(asset))
    closed = pixels(texture(asset, closed=True))
    if opened.shape != closed.shape:
        raise ValueError("Open and closed atlases have different sizes")
    delta = np.max(np.abs(opened.astype(np.int16) - closed.astype(np.int16)), axis=2)
    h, w = delta.shape
    mask = delta.reshape(h//8, 8, w//8, 8).mean(axis=(1,3)) > 12.
    # Integral image query deliberately includes the entire face bounding box.
    H, W = mask.shape
    table = np.pad(mask[::-1].astype(np.int32), ((1,0),(1,0))).cumsum(0).cumsum(1)
    lower = np.clip(np.floor(texcoords.min(1) * [W,H]).astype(int)-1, (0,0), (W-1,H-1))
    upper = np.clip(np.ceil(texcoords.max(1) * [W,H]).astype(int)+2, (1,1), (W,H))
    x0,y0 = lower.T
    x1,y1 = upper.T
    return patch | ((table[y1,x1] - table[y0,x1] - table[y1,x0] + table[y0,x0]) > 0)


def detail_pins(points, clusters, weights):
    ids = [i for i, node in enumerate(clusters) if any(word in named(node).lower()
           for word in ("finger", "hand", "thumb", "pinky", "ear", "tail"))]
    if not ids:
        return []
    selected = np.flatnonzero(weights[:, ids].sum(1) > .4)
    if not len(selected):
        return []
    cell = np.ptp(points, axis=0).max() * .024
    _, first = np.unique(np.floor(points[selected] / cell), axis=0, return_index=True)
    return selected[first]


def border_signature(faces, ui):
    """All chart boundary half-edges, including both UV wedges and singular fans."""
    edges, degree, seams, _ = edge_tables(faces, ui)
    size = int(faces.max()) + 1
    a, b = faces.ravel(), np.roll(faces, -1, axis=1).ravel()
    u, v = ui.ravel(), np.roll(ui, -1, axis=1).ravel()
    lo, hi = np.minimum(a,b), np.maximum(a,b)
    mask = np.isin(lo*size+hi, edges[seams,0]*size+edges[seams,1])
    rows = np.stack((lo, hi, np.where(a<=b,u,v), np.where(a<=b,v,u)), axis=1)[mask]
    return rows[np.lexsort(rows.T[::-1])]


def stretched_endpoints(poses, original, candidate):
    def lengths(faces):
        edges = np.unique(np.sort(np.stack((faces,np.roll(faces,-1,axis=1)),axis=-1).reshape(-1,2),axis=1),axis=0)
        length = np.linalg.norm(poses[:,edges[:,1]]-poses[:,edges[:,0]],axis=2)
        use = length[0] > .003*np.ptp(poses[0],axis=0).max()
        ratio = length[1:,use]/np.maximum(length[0,use],length[1,use])
        return edges[use],ratio.max(axis=0)
    _, base = lengths(original)
    edges, new = lengths(candidate)
    return np.unique(edges[new > base.max()+.001])


def layers_unchanged(trees):
    """Byte-compare all FBX payloads except the arrays we intentionally replace."""
    import hashlib
    def fingerprint(tree):
        h = hashlib.sha256()
        def visit(e, parent=b""):
            if e.id in (b"FileId", b"CreationTime"):
                return
            if parent == b"Geometry" and e.id in (b"Vertices", b"Edges", b"PolygonVertexIndex"):
                return
            if parent.startswith(b"LayerElement") and e.id in (b"Normals", b"NormalsIndex", b"UV", b"UVIndex", b"Smoothing"):
                return
            if parent == b"Deformer" and e.id in (b"Indexes",b"Weights"):
                return
            if parent in (b"Video",b"Texture") and e.id in (b"FileName",b"Filename",b"RelativeFilename"):
                return
            h.update(e.id + bytes(e.props_type))
            for v in e.props:
                data = v if isinstance(v, bytes) else v.tobytes() if hasattr(v,"tobytes") else repr(v).encode()
                h.update(len(data).to_bytes(8,"little"))
                h.update(data)
            for c in e.elems:
                visit(c,e.id)
            h.update(b"\xff")
        visit(tree)
        return h.hexdigest()
    a, b = map(fingerprint, trees)
    if a != b:
        raise ValueError("Unexpected FBX metadata, rig, bind, material or take change")
    return a


def media(asset, objects, folder):
    img = texture(asset)
    rel = Path("Textures") / img.name
    atlas = folder / rel if asset in PROPS else img
    for node in objects:
        if node.id not in (b"Video", b"Texture"):
            continue
        for field in node.elems:
            if field.id in (b"FileName", b"Filename", b"RelativeFilename"):
                # v4 pairs a portable relative link with an absolute fallback.
                # Installed characters/chests already own their texture files.
                field.props[0] = str(rel if field.id==b"RelativeFilename" else atlas).encode()
    if asset in PROPS:
        (folder / "Textures").mkdir(exist_ok=True)
        shutil.copyfile(img, folder / rel)
        assert digest(img) == digest(folder / rel)


def build(asset):
    src, folder = source(asset), output(asset)
    tree, version, objects, mesh = document(src)
    p, f, uv, ui, normals, ni, polygons = geometry(mesh)
    original_total = len(f)
    pos, first, inverse = np.unique(p, axis=0, return_index=True, return_inverse=True)
    fs = inverse[f]
    clusters, w = skin(objects, len(p))
    extra = {}
    if asset in PROPS:
        from perf2_props import prepare
        f, ui, ni, polygons, normals, extra = prepare(asset, p, f, ui, ni, polygons, normals)
        fs = inverse[f]
    edges, degree, seams, _ = edge_tables(fs, ui)
    locked = set(np.unique(edges[seams]).tolist())
    protected_faces = np.zeros(len(f), dtype=bool)
    if clusters:
        if not np.allclose(w, w[first[inverse]], atol=1e-7, rtol=0):
            raise ValueError("Coincident source points have different skin weights")
        protected_faces = face_patch(asset, p, f, uv[ui])
        locked.update(fs[protected_faces].ravel().tolist())
        locked.update(inverse[detail_pins(p, clusters, w)].tolist())
    budget = BUDGET[asset]
    # Chapter props share P13's chart-aware collapse. Characters and both
    # chests additionally keep the complete installed seam graph exactly.
    guard = None
    strict = asset not in PROPS
    if not strict:
        from perf_native import SharedWedges
        chart = charts(fs,ui)
        shared = SharedWedges(pos,fs,ui,chart)
        locked = set(shared.pins)
        seam_degree = np.bincount(edges[seams].ravel(),minlength=len(pos))
        locked.update(np.flatnonzero((seam_degree!=0)&(seam_degree!=2)).tolist())
        if len(f) > budget:
            from perf2_props import footprint_guard
            guard = footprint_guard(p, f, uv, ui, chart)
    print(f"START {asset} {len(f)} -> {budget}, {len(locked)} pinned vertices, "
          f"{int(protected_faces.sum())} face/lid triangles", flush=True)
    def collapse():
        return simplify(
            p, f, uv, ui, ni, budget, texture_error=.017 if clusters else .009,
            min_overlap=.975, preserve_vertices=sorted(locked), uv_guard=guard,
            seam_info=None if strict else (chart, shared.cuts))
    point_number = {tuple(v):i for i,v in enumerate(pos)}
    if len(f) > budget:
        p2, f2, ui2, ni2, origin = collapse()
        if asset in PROPS:
            source_wedges = fs*len(uv)+ui
            for attempt in range(8):
                ids = np.array([point_number[tuple(v)] for v in p2])
                bad = ~np.isin(ids[f2]*len(uv)+ui2,source_wedges).all(axis=1)
                # Each chart keeps at least one source triangle, including
                # little single-face decals on the board and the inn.
                lost = np.setdiff1d(np.unique(chart),chart[origin])
                if not bad.any() and not len(lost):
                    break
                locked.update(fs[origin[bad]].ravel().tolist())
                locked.update(fs[np.isin(chart,lost)].ravel().tolist())
                p2, f2, ui2, ni2, origin = collapse()
            else:
                raise ValueError("Unresolved original UV wedges")
            if len(f2) > budget:
                from perf2_props import finish_static
                p2,f2,ui2,ni2,origin = finish_static(p,f,uv,ui,ni,normals,chart,locked,budget,
                                                     (p2,f2,ui2,ni2,origin))
        if clusters:
            # Recheck animated skin interpolation at the same painted samples.
            # Protect the original fans near a moving cloth/limb outlier or
            # a new diagonal that stretches more than the installed rig.
            from perf2_sheets import read_mesh
            sampled = read_mesh(src,asset,True)
            poses = sampled["poses"]
            assert np.allclose(poses[0],p,atol=1e-5,rtol=0)
            for attempt in range(7):
                mapping = np.array([first[point_number[tuple(v)]] for v in p2])
                bad = stretched_endpoints(poses, f, mapping[f2])
                buf = io.BytesIO()
                np.savez(buf,p0=poses,f0=sampled["f"],u0=sampled["uv"],p1=poses[:,mapping],
                         f1=f2,u1=uv[ui2].astype(np.float32))
                proc = subprocess.run([shutil.which("python") or "python","-B",
                                      str(Path(__file__).with_name("perf2_sheets.py")),"--motion-pins"],
                                      input=buf.getvalue(),stdout=subprocess.PIPE,check=True)
                motion_pins = np.asarray(json.loads(proc.stdout),dtype=int)
                bad = np.union1d(bad,motion_pins)
                if not len(bad):
                    break
                print("Retain joint/surface neighbours",asset,len(bad),flush=True)
                near = np.any(np.isin(f,bad),axis=1)
                locked.update(fs[near].ravel().tolist())
                p2, f2, ui2, ni2, origin = collapse()
            else:
                raise ValueError("Unresolved sampled motion drift")
    else:
        p2, f2, ui2, ni2, origin = p, f, ui, ni, np.arange(len(f))
    if asset in PROPS:
        used, remap = np.unique(f2,return_inverse=True)
        p2, f2 = p2[used], remap.reshape(-1,3)
    src_ids = np.array([point_number[tuple(v)] for v in p2])
    fs2 = src_ids[f2]
    if strict and not np.array_equal(border_signature(fs,ui), border_signature(fs2,ui2)):
        raise ValueError(f"UV seam graph changed: {asset}")
    protected_origins = origin[protected_faces[origin]]
    if not np.array_equal(protected_origins, np.flatnonzero(protected_faces)):
        raise ValueError("Eye/mouth faces disappeared")
    use = protected_faces[origin]
    if not (np.array_equal(fs[origin[use]],fs2[use]) and np.array_equal(ui[origin[use]],ui2[use])):
        raise ValueError("Eye/mouth triangles or UVs changed")
    # Every surviving position/UV corner must be an original pair.
    stride = len(uv)
    if not np.isin(fs2*stride+ui2, fs*stride+ui).all():
        raise ValueError("New position/UV pair")
    sig = topology(p, f)
    if sig != topology(p2, f2):
        raise ValueError(f"Topology changed: {sig} -> {topology(p2,f2)}")
    sil = Silhouettes(p,f).score(f2,p2)
    if asset in PROPS:
        from perf2_props import normalize
        p2, normals, transform = normalize(asset, p2, normals)
        extra["source_to_candidate_local"] = transform.tolist()
    replace_geometry(mesh, p2, f2, uv, ui2, normals, ni2, polygons[origin])
    if clusters:
        final_points = array_at(mesh,b"Vertices").reshape(-1,3)
        rows = np.array([first[point_number[tuple(v)]] for v in final_points])
        reduced = clamp_skin(w[rows])
        for column, cluster in enumerate(clusters):
            used = np.flatnonzero(reduced[:,column])
            if any(c.id == b"Indexes" for c in cluster.elems):
                set_array(cluster,b"Indexes",used)
                set_array(cluster,b"Weights",reduced[used,column])
            elif len(used):
                raise ValueError("Missing original cluster")
    folder.mkdir(parents=True, exist_ok=True)
    target = folder / (asset + ".fbx")
    media(asset, objects, folder)
    with encode_bin.FBXElem.enable_multithreading_cm():
        encoded = encode_element(tree)
    stage = folder / (asset + ".stage")
    try:
        encode_bin.write(str(stage), encoded, version)
        copy, copy_version, new_objs, new_mesh = document(stage)
        original_tree = document(src)[0]
        contract = layers_unchanged((original_tree, copy))
        assert version == copy_version
        pp, ff, uu, ii, _, _, _ = geometry(new_mesh)
        assert len(ff) == len(f2) and np.array_equal(uu[ii],uv[ui2])
        if clusters:
            new_clusters, actual = skin(new_objs,len(pp))
            assert np.array_equal(actual,reduced) and np.allclose(actual.sum(1),1.,atol=1e-12,rtol=0)
            extra.update(max_influences=int((actual>0).sum(1).max()),
                         max_weight_sum_error=float(abs(actual.sum(1)-1).max()))
        if asset in PROPS:
            from perf2_props import inspect
            extra["mesh_exported"] = inspect(pp,ff,False)
            mid = (pp.min(0)+pp.max(0))*.5
            assert max(abs(mid[:2])) < 1e-6 and abs(pp[:,2].min()) < 1e-6
            extra["base_centre_local"] = [float(mid[0]),float(mid[1]),float(pp[:,2].min())]
        stage.replace(target)
    finally:
        stage.unlink(missing_ok=True)
    data = dict(asset=asset, source=src.relative_to(ROOT).as_posix(), source_sha256=digest(src),
                candidate_sha256=digest(target), before=original_total, after=len(ff), target=budget,
                over=max(0,len(ff)-budget), takes=[named(o) for o in objects if o.id==b"AnimationStack"],
                clusters=len(clusters), fbx_version=version, unchanged_fbx_contract_sha256=contract,
                all_surviving_xyz_uv_pairs_from_source=True, exact_installed_seam_graph=strict,
                protected_eye_mouth_triangles=int(use.sum()), seam_vertices=int(len(np.unique(edges[seams]))),
                min_rest_silhouette_iou_7_views=round(sil,5), **extra)
    (folder / "numbers.json").write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding="utf8")
    print(f"DONE {asset} {original_total} -> {len(ff)}, silhouette {sil:.4f}", flush=True)


if __name__ == "__main__":
    for name in sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else CHAR+CHESTS:
        if name not in CHAR + CHESTS + PROPS:
            raise ValueError(name)
        build(name)
