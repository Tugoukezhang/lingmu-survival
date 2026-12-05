"""Audit exported P13 triangles against the original UV chart footprints.

Blender -b --factory-startup -t 1 --python-exit-code 1 -P this_file -- [stems]
Reads source and reviewed FBXs; all results go to stdout.
Use --edges after the separator for welded-edge chart counts; --native-edges
recovers native Blender wedge ancestry and checks the same physical edges.
--ancestry-edges replays the final generator without exporting. --all-static
also audits the two static models retained as source assets.
"""

import json
import sys
from collections import Counter, defaultdict
from hashlib import sha256
from pathlib import Path

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from perf_decimate import geometry, model
from perf_native import Atlas, charts, clipped, covered, cross


ROOT = Path(__file__).resolve().parents[2]
TOL = Atlas.tolerance


class Grid:
    """Static source triangle/boundary AABBs, including the tolerance band."""
    def __init__(self, points, origin, step):
        self.origin, self.step = origin, step
        self.data = defaultdict(list)
        for i, (lo,hi) in enumerate(zip(points.min(1)-TOL, points.max(1)+TOL)):
            for key in self.keys(lo,hi):
                self.data[key].append(i)

    def keys(self, lo, hi):
        a,b = np.floor((np.array([lo,hi]) - self.origin) / self.step).astype(int)
        return ((x,y) for x in range(a[0],b[0]+1) for y in range(a[1],b[1]+1))

    def query(self, lo, hi):
        return np.asarray(sorted({i for key in self.keys(lo,hi) for i in self.data.get(key,())}), dtype=int)


def boundary_segments(ids, chart, uv):
    # Include every possible boundary of the actual 2D union. An exact shared
    # UV segment is interior only if triangles in the same chart cover BOTH
    # sides. Two folded neighbours that cover the same side retain their edge.
    t = uv[ids]
    area = cross(t[:,1]-t[:,0], t[:,2]-t[:,0])
    signed = np.where(abs(area)>1e-18, np.sign(area), 0)
    sides = defaultdict(int)
    for row,c,sg in zip(ids.tolist(), chart.tolist(), signed.tolist()):
        if sg == 0:
            continue
        for a,b in zip(row, row[1:]+row[:1]):
            if a == b:
                continue
            key = (c,min(a,b),max(a,b))
            sides[key] |= 1 if sg*(b-a) > 0 else 2
    possible = [(c,a,b) for (c,a,b),s in sides.items() if s != 3]
    if not possible:
        return np.empty((0,2,2)), np.empty(0,dtype=int)
    c,a,b = np.asarray(possible, dtype=int).T
    return np.stack((uv[a],uv[b]),axis=1),c


def penetrates(t, lines):
    """True if a potential source boundary enters the open output triangle."""
    if not len(lines):
        return False
    lo,hi = t.min(0),t.max(0)
    lines = lines[np.all((lines.min(1) <= hi) & (lines.max(1) >= lo),axis=1)]
    if not len(lines):
        return False
    edges = np.roll(t,-1,axis=0)-t
    side = np.sign(cross(edges[0], t[2]-t[0]))
    offset = side*cross(edges,lines[:,0,None,:]-t)
    rate = side*cross(edges,(lines[:,1]-lines[:,0])[:,None,:])
    moving = abs(rate) > 1e-24
    valid = np.all(moving | (offset>0),axis=1)
    cut = -offset / np.where(moving,rate,1)
    start = np.maximum(0,np.where(rate>1e-24,cut,-np.inf).max(1))
    end = np.minimum(1,np.where(rate < -1e-24,cut,np.inf).min(1))
    return bool(np.any(valid & (end > start)))


def segments_covered(t, source, eps):
    """One closed source triangle clips each candidate segment to an interval.
    Collinear source facets also contribute their original line/point support.
    """
    for start,end in zip(t,np.roll(t,-1,axis=0)):
        d = end-start
        dd = float(d@d)
        intervals = []
        for tr in source:
            e = np.roll(tr,-1,axis=0)-tr
            area = cross(e[0],tr[2]-tr[0])
            if abs(area) <= 1e-18:
                # Convex hull of the source's three UVs is a line or point.
                j = int(np.argmax(np.sum(e*e,axis=1)))
                v,w = tr[j],tr[(j+1)%3]
                wv = w-v
                length = float(np.linalg.norm(wv))
                if not dd:
                    f = np.clip(((start-v)@wv)/max(length**2,1e-30),0,1)
                    if np.linalg.norm(start-(v+f*wv)) <= eps:
                        intervals.append((0.,1.))
                elif max(abs(cross(d,v-start)),abs(cross(d,w-start))) <= eps*np.sqrt(dd):
                    a,b = sorted(((v-start)@d/dd,(w-start)@d/dd))
                    margin = eps/np.sqrt(dd)
                    intervals.append((a-margin,b+margin))
                continue
            side = np.sign(area)
            h = side*cross(e,start-tr) + eps*np.linalg.norm(e,axis=1)
            slope = side*cross(e,d)
            if np.any((abs(slope)<=1e-25) & (h < 0)):
                continue
            f = -h/np.where(abs(slope)>1e-25,slope,1)
            lo = max(0.,float(np.where(slope>1e-25,f,-np.inf).max()))
            hi = min(1.,float(np.where(slope< -1e-25,f,np.inf).min()))
            if lo <= hi:
                intervals.append((lo,hi))
        upto = 0.
        for a,b in sorted(intervals):
            if a > upto + 1e-12:
                break
            upto = max(upto,b)
        if upto < 1-1e-12:
            return False
    return True


def polygon_area(poly):
    if len(poly) < 3:
        return 0.
    x,y = poly[0]
    return .5*sum((a[0]-x)*(b[1]-y)-(a[1]-y)*(b[0]-x) for a,b in zip(poly[1:],poly[2:]))


def uncovered_fraction(t, originals, eps):
    """Area of candidate minus the union of chart triangles, including folds.
    Keep pieces down to near machine precision relative to this specific face
    rather than discarding an absolute 1e-15 area per subtraction.
    """
    initial = abs(polygon_area(t.tolist()))
    if initial < 5e-16:
        return None
    lo,hi = t.min(0)-eps,t.max(0)+eps
    parts = [t.tolist()]
    for src in originals[np.all((originals.max(1)>=lo)&(originals.min(1)<=hi),axis=1)].tolist():
        signed = polygon_area(src)
        if abs(signed)<5e-19:
            continue
        side = 1 if signed>0 else -1
        remaining = []
        for part in parts:
            for a,b in zip(src,src[1:]+src[:1]):
                margin = eps*((a[0]-b[0])**2+(a[1]-b[1])**2)**.5
                outside = clipped(part,a,b,-side,-margin)
                if abs(polygon_area(outside)) > initial*1e-15:
                    remaining.append(outside)
                part = clipped(part,a,b,side,margin)
                if len(part)<3:
                    break
        parts = remaining
        if not parts:
            return 0.
    return min(1.,sum(abs(polygon_area(x)) for x in parts)/initial)


class Footprints:
    def __init__(self, path):
        p,f,uv,ui,_,_,self.polys = geometry(model(path)[2])
        _,v = np.unique(p,axis=0,return_inverse=True)
        atlas = Atlas(v[f],uv,ui)
        self.chart,self.source = atlas.chart,atlas.source
        self.edge = np.roll(self.source,-1,axis=1)-self.source
        area = cross(self.edge[:,0],self.source[:,2]-self.source[:,0])
        self.sign = np.where(abs(area)>1e-18, np.sign(area), 0)
        self.origin = uv.min(0)
        step = max(float(np.ptp(uv,axis=0).max()),1e-6)/64
        self.grid = Grid(self.source,self.origin,step)
        self.lines,self.line_charts = boundary_segments(ui,self.chart,uv)
        self.line_grid = Grid(self.lines,self.origin,step)
        self.uv_id = {tuple(pt):i for i,pt in enumerate(uv.tolist())}
        self.members = defaultdict(set)
        self.exact = defaultdict(set)
        for c,ids in zip(self.chart.tolist(),ui.tolist()):
            self.exact[tuple(sorted(ids))].add(c)
            for i in ids:
                self.members[i].add(c)

    def test(self, t, key=None, source_chart=None):
        old_ids = [self.uv_id.get(tuple(x)) for x in t.tolist()]
        exact = self.exact.get(tuple(sorted(old_ids)),()) if None not in old_ids else ()
        if exact and (source_chart is None or source_chart in exact):
            return "original", False
        area = abs(cross(t[1]-t[0],t[2]-t[0]))
        common = set.intersection(*(self.members[i] for i in old_ids)) if None not in old_ids else set()
        lo,hi = t.min(0), t.max(0)
        center = t.mean(0)
        at = self.grid.query(center,center)
        near = self.grid.query(lo,hi)
        limits = self.line_grid.query(lo,hi)
        # Try a chart associated with all authored vertices first. An unrelated
        # overlapping 2D footprint can still satisfy the geometric question;
        # retain a separate flag when the exact vertices suggest none in common.
        choices = ([source_chart] if source_chart is not None else
                   sorted(common) + sorted(set(self.chart[at].tolist()) - common))
        for eps in (0.,TOL):
            for c in choices:
                local = near[self.chart[near]==c]
                if not len(local):
                    continue
                if area < 1e-15:
                    # Never let a zero-area input pass the area-subtraction test vacuously.
                    valid = segments_covered(t,self.source[local],eps)
                else:
                    mid = at[(self.chart[at]==c) & (self.sign[at]!=0)]
                    if not len(mid):
                        continue
                    signed = cross(self.edge[mid],center-self.source[mid]) * self.sign[mid,None]
                    inside = np.all(signed >= -eps*np.linalg.norm(self.edge[mid],axis=2),axis=1)
                    if not inside.any():
                        continue
                    witness = mid[inside]
                    e = self.edge[witness]
                    corners = cross(e[:,:,None,:],t[None,None,:,:]-self.source[witness,:,None,:])
                    single = np.all(corners*self.sign[witness,None,None] >= -eps*np.linalg.norm(e,axis=2)[:,:,None],axis=(1,2))
                    if single.any():
                        valid = True
                    elif eps == 0 and not penetrates(t,self.lines[limits[self.line_charts[limits]==c]]):
                        valid = True   # Strict interior witness and no union boundary in the open output face.
                    else:
                        valid = covered(t,self.source[local],eps)
                if valid:
                    return ("tolerance" if eps else "inside"), (None not in old_ids and c not in common)
        # Exhaustive recheck of every overlapping chart, independent of the
        # centroid lookup, inferred UV membership, or boundary shortcut.
        for c in ([source_chart] if source_chart is not None else np.unique(self.chart[near])):
            origins = self.source[near[self.chart[near]==c]]
            if area < 1e-15:
                ok = segments_covered(t,origins,TOL)
            else:
                ok = covered(t,origins,TOL)
            if ok:
                return "index_recovered", (None not in old_ids and c not in common)
        return ("degenerate_unresolved" if area < 1e-15 else "outside"), False

    def detail(self, t, face, ancestry=None):
        """A chart hypothesis unless an authoritative source triangle is passed."""
        near = self.grid.query(t.min(0),t.max(0))
        ids = [self.uv_id.get(tuple(x)) for x in t.tolist()]
        common = set.intersection(*(self.members[i] for i in ids)) if None not in ids else set()
        charts = [int(self.chart[ancestry])] if ancestry is not None else sorted(set(self.chart[near].tolist()) | common)
        matches = []
        for c in charts:
            rows = near[self.chart[near]==c]
            if not len(rows):
                rows = np.flatnonzero(self.chart==c)
            orig = self.source[rows]
            missing = uncovered_fraction(t,orig,TOL)
            if missing is None:
                missing = 0. if segments_covered(t,orig,TOL) else 1.
            matches.append((missing,c not in common,c,rows))
        if not matches:
            return {"face":int(face),"chart":None,"source_triangle":None,"missing":1.}
        missing,_,c,rows = min(matches,key=lambda m:m[:3])
        orig = self.source[rows]
        if ancestry is None:
            # Maximum overlap with a single original face, UV-centroid distance
            # breaks ties. The decimator can supply exact ancestry for repair.
            centre = t.mean(0)
            def score(q):
                score = uncovered_fraction(t,self.source[q:q+1],0.)
                return (1. if score is None else score, float(np.linalg.norm(self.source[q].mean(0)-centre)), int(q))
            ancestor = int(min(rows.tolist(),key=score))
        else:
            ancestor = int(ancestry)
        union_missing = uncovered_fraction(t,self.source[near],TOL) if len(charts)>1 and len(near) else missing
        vertices_in = sum(segments_covered(np.repeat(x[None],3,axis=0),orig,TOL) for x in t)
        edges_in = vertices_in == 3 and segments_covered(t,orig,TOL)
        return {"face":int(face),"chart":int(c),"source_triangle":ancestor,
                "source_polygon":int(self.polys[ancestor]),"ancestry_known":ancestry is not None,
                "common_vertex_charts":sorted(common),"plausible_charts":len(charts),"corners_inside":vertices_in,
                "all_edges_inside":bool(edges_in),
                "missing_at_zero":uncovered_fraction(t,orig,0.),"missing":float(missing),
                "missing_area_texels2": float(missing*abs(polygon_area(t.tolist()))*2048**2),
                "missing_all_charts_together":union_missing}


def issues_for(source_path, candidate_path, ancestry=None):
    """Yield full records for failed exported triangles in exact FBX loop order.
    Pass source triangle indices aligned to exported faces if available.
    """
    atlas = Footprints(Path(source_path))
    _,_,uv,ui,*_ = geometry(model(Path(candidate_path))[2])
    if ancestry is not None and len(ancestry)!=len(ui):
        raise ValueError("Ancestry length must equal exported triangle count")
    for i,t in enumerate(uv[ui]):
        status,_ = atlas.test(t,source_chart=atlas.chart[ancestry[i]] if ancestry is not None else None)
        if status in ("outside","degenerate_unresolved"):
            info = atlas.detail(t,i,ancestry[i] if ancestry is not None else None)
            info["status"] = status
            yield info


def _edge_geometry(path):
    p,f,uv,ui,normals,ni,_ = geometry(model(path)[2])
    p,remap = np.unique(p,axis=0,return_inverse=True)
    f = remap[f]
    chart = charts(f,ui)
    edges = defaultdict(list)
    for face,(vs,ids) in enumerate(zip(f.tolist(),ui.tolist())):
        for j in range(3):
            a,b = vs[j],vs[(j+1)%3]
            u,v = ids[j],ids[(j+1)%3]
            if a == b:
                continue
            if a > b:
                a,b,u,v = b,a,v,u
            edges[a,b].append((face,u,v))
    return p,f,uv,ui,chart,edges,normals,ni


def seam_check(source, candidate, ancestry=None, spatial=True):
    """Inspect actual manifold geometry edges; coordinates are aligned by 3D endpoint.

    A candidate edge reconnecting different original vertices has no automatic
    ancestry. The direct proof below compares unchanged source 3D edges only.
    Preserve authored same-chart cuts and recognise coincident double surfaces.
    """
    digest = sha256(candidate.read_bytes()).hexdigest()
    sp,sf,suv,sui,sc,se,snorm,sni = _edge_geometry(source)
    cp,cf,cuv,cui,cc,ce,cnorm,cni = _edge_geometry(candidate)
    ids = {tuple(x):i for i,x in enumerate(sp)}
    rounded = defaultdict(list)
    for i,x in enumerate(sp.astype("f")):
        rounded[tuple(x)].append(i)
    links = []
    for xyz in cp:
        k = ids.get(tuple(xyz))
        if k is None:
            nearby = rounded.get(tuple(xyz.astype("f")),())
            k = nearby[0] if len(nearby) == 1 else -1
        links.append(k)
    # A strict endpoint collapse reuses authored 3D positions and their
    # original UV wedges. Recover the source chart from all three paired
    # (position, UV) corners, even on an edge newly linked by simplification.
    coords = {tuple(x):i for i,x in enumerate(suv.tolist())}
    uv_links = [coords.get(tuple(x),-1) for x in cuv.tolist()]
    membership,uv_membership = defaultdict(set),defaultdict(set)
    for vs,us,c in zip(sf.tolist(),sui.tolist(),sc.tolist()):
        for vertex,uv_id in zip(vs,us):
            membership[vertex,uv_id].add(c)
            uv_membership[uv_id].add(c)
    face_chart,chart_method,chart_options = [],[],[]
    paired = replayed = located = ambiguous = 0
    oracle = normal_uv_charts = None
    for face,(vs,us) in enumerate(zip(cf.tolist(),cui.tolist())):
        if ancestry is not None and ancestry[face]>=0:
            face_chart.append(int(sc[ancestry[face]]))
            chart_method.append("generator_ancestry")
            chart_options.append({face_chart[-1]})
            replayed += 1
            continue
        method = "source_corners"
        sets = [membership.get((links[v],uv_links[u]),set()) for v,u in zip(vs,us)]
        common = sets[0] & sets[1] & sets[2]
        if len(common)==1:
            paired += 1
        else:
            by_uv = [uv_membership.get(uv_links[u],set()) for u in us]
            common = by_uv[0] & by_uv[1] & by_uv[2]
        if len(common)>1:
            if normal_uv_charts is None:
                normal_uv_charts = defaultdict(set)
                source_normals = list(map(tuple,snorm.tolist()))
                for ids,ns,chart in zip(sui.tolist(),sni.tolist(),sc.tolist()):
                    for u,n in zip(ids,ns):
                        normal_uv_charts[u,source_normals[n]].add(chart)
            by_normal = [normal_uv_charts.get((uv_links[u],tuple(cnorm[n])),set())
                         for u,n in zip(us,cni[face])]
            by_normal = by_normal[0] & by_normal[1] & by_normal[2] & common
            if len(by_normal)==1:
                method = "source_uv_and_normal"
                common = by_normal
        if len(common)!=1 and spatial:
            if oracle is None:
                oracle = Footprints(source)
            t = cuv[us]
            centre = t.mean(0)
            near = oracle.grid.query(centre,centre)
            possible = set(oracle.chart[near].tolist())
            common = {c for c in possible if oracle.test(t,source_chart=c)[0] not in ("outside","degenerate_unresolved")}
            located += len(common)==1
            ambiguous += len(common)>1
            method = "unique_footprint"
        face_chart.append(next(iter(common)) if len(common)==1 else None)
        chart_method.append(method)
        chart_options.append(common)
    cut_edges = set()
    layered_edges = set()
    for (a,b),row in se.items():
        wedges = defaultdict(set)
        for i,u,v in row:
            wedges[int(sc[i])].add((u,v))
        for c,values in wedges.items():
            if len(values)>1:
                cut_edges.add((c,a,b))
        if len(row)>2 or len(row)==2 and np.array_equal(np.sort(sf[row[0][0]]),np.sort(sf[row[1][0]])):
            layered_edges.update((c,a,b) for c in wedges)
    marks,wedge_marks,issues,uncertain = Counter(),Counter(),[],[]
    def edge_pairs():
        for edge,sides in ce.items():
            if len(sides)==2:
                yield edge,sides
            elif len(sides)>2:
                marks["geometric_edges_degree_above_two"] += 1
                groups = defaultdict(list)
                for face,u,v in sides:
                    groups[face_chart[face]].append((face,u,v))
                if None in groups:
                    marks["unresolved_multilayer_edge"] += 1
                    continue
                for layer in groups.values():
                    if len(layer)==2:
                        yield edge,layer
                    elif len(layer)>2:
                        marks["multiple_faces_in_one_layer"] += 1
    for (a,b),sides in edge_pairs():
        (i,ua,ub),(j,va,vb) = sides
        if ua==va and ub==vb:
            continue
        delta = 2048*np.linalg.norm(cuv[[ua,ub]]-cuv[[va,vb]],axis=1)
        largest = float(delta.max())
        if largest <= .08:
            marks["subpixel_at_most_0p08"] += 1
            continue
        if np.array_equal(np.sort(cf[i]),np.sort(cf[j])):
            marks["coincident"] += 1
            continue
        left,right = face_chart[i],face_chart[j]
        x,y = links[a],links[b]
        original_key = (left,min(x,y),max(x,y))
        if left is None or right is None:
            candidates = chart_options[i] & chart_options[j]
            if chart_options[i] and chart_options[j] and not candidates:
                wedge_marks["distinct_source_charts"] += 1
            elif candidates and all((c,min(x,y),max(x,y)) in cut_edges for c in candidates):
                wedge_marks["distinct_or_authored_cut"] += 1
            else:
                wedge_marks["unresolved_corner_ancestry"] += 1
                if len(uncertain)<8:
                    uncertain.append({"faces":[i,j],"possible_charts":[sorted(chart_options[i]),sorted(chart_options[j])]})
        elif left != right:
            wedge_marks["distinct_source_charts"] += 1
        elif original_key in layered_edges:
            wedge_marks["same_chart_with_overlaid_geometry"] += 1
        elif original_key in cut_edges:
            wedge_marks["same_chart_with_authored_cut"] += 1
        else:
            wedge_marks["new_seam_in_continuous_source_chart"] += 1
            methods = [chart_method[i],chart_method[j]]
            issues.append({"candidate_faces":[i,j],"candidate_edge":[a,b],"source_chart":int(left),
                           "delta_texels":delta.tolist(),"face_chart_basis":methods,
                           "cause":"exact_source_wedges_same_uncut_chart" if methods==["source_corners"]*2
                                   else "same_source_chart_no_authored_edge_cut"})
        old = se.get((min(x,y),max(x,y)),())
        if not old:
            marks["remeshed_edge"] += 1
            continue
        if len(old)!=2:
            marks["original_nonmanifold_or_border"] += 1
            continue
        (oi,pu,pv),(oj,qu,qv) = old
        if np.array_equal(np.sort(sf[oi]),np.sort(sf[oj])):
            marks["coincident"] += 1
        elif pu != qu or pv != qv:
            marks["authored_cut_same_chart" if sc[oi]==sc[oj] else "authored_cut_between_charts"] += 1
        elif left is None or right is None:
            marks["former_continuous_edge_unknown_face_charts"] += 1
        elif left != right:
            # The old geometric edge is still present, but different chart
            # patches are now adjacent after collapse. Do not call it an
            # internal split of either original chart.
            marks["between_chart_boundary_moved_to_original_edge"] += 1
        else:
            key = "new_original_edge_above_1px" if largest > 1 else "new_original_edge_0p08_to_1px"
            marks[key] += 1
            issues.append({"candidate_faces":[i,j],"candidate_edge":[a,b],"source_faces":[oi,oj],
                           "source_chart":int(left),"old_edge_chart":int(sc[oi]),
                           "cause":"source_continuous_geometric_edge","delta_texels":delta.tolist()})
    if sha256(candidate.read_bytes()).hexdigest()!=digest:
        raise RuntimeError(f"{candidate.stem} changed during edge audit")
    return {"model":candidate.stem,"sha256":digest,
            "source_charts":len(np.unique(sc)),"candidate_charts":len(np.unique(cc)),
            "unique_position_uv_ancestry":paired,"replayed_ancestry":replayed,"unique_spatial_chart":located,
            "ambiguous_spatial_chart":ambiguous,
            "unique_corner_ancestry":sum(c is not None for c in face_chart),"faces":len(cf),
            "corner_ancestry_flags":dict(wedge_marks),"unresolved_examples":uncertain,"flags":dict(marks),
            "issues":sorted(issues,key=lambda row:-max(row["delta_texels"]))}


def native_seams(source, candidate):
    """Replay just enough of Blender's native collapse to recover face ancestry.
    No output may be written. Accept ancestry only if every actual 3D corner
    agrees, in exported loop order, before atlas fitting or local UV edits.
    """
    from unittest.mock import patch
    from contextlib import ExitStack
    import perf_decimate, perf_fence

    sp,sf,suv,_,sc,se,_,_ = _edge_geometry(source)
    cp,cf,cuv,_,cc,ce,_,_ = _edge_geometry(candidate)
    prefix = sha256(candidate.read_bytes()).hexdigest()
    last = {}
    fitting = Atlas.fit
    point_keys = {tuple(x):i for i,x in enumerate(cp.tolist())}
    from mathutils.kdtree import KDTree
    tree = KDTree(len(cp))
    for i,x in enumerate(cp.tolist()):
        tree.insert(x,i)
    tree.balance()
    precision = max(1e-12,float(np.ptp(cp,axis=0).max())*1e-7)
    def face_key(vs):
        a,b,c = vs
        return min((a,b,c),(b,c,a),(c,a,b))
    actual = defaultdict(list)
    for i,vs in enumerate(cf.tolist()):
        actual[face_key(vs)].append(i)
    class Captured(Exception):
        pass
    def intercept(atlas, tex, faces, ancestry, points=None, original_points=None):
        xyz = last.get("points") if points is None else points
        if len(faces) == len(cf) and xyz is not None:
            ids = np.array([point_keys.get(tuple(x),-1) for x in xyz.tolist()])
            # A locked source double or an FBX scalar may be rounded to
            # Blender float precision. Admit only isolated, unambiguous matches.
            for k in np.flatnonzero(ids<0):
                near = tree.find_n(xyz[k],2)
                if len(near)==2 and near[0][2] <= precision < near[1][2]:
                    ids[k] = near[0][1]
            valid,count = np.unique(ids[ids>=0],return_counts=True)
            ids[np.isin(ids,valid[count>1])] = -1
            replay = defaultdict(list)
            for i,vs in enumerate(ids[faces].tolist()):
                replay[face_key(vs)].append(i)
            # Blender's native face order may differ across runs. Match the
            # oriented triangle at its three physical positions.
            aligned = np.zeros_like(tex)
            source_face = np.full(len(cf),-1,dtype=int)
            for key,rows in actual.items():
                other = replay.get(key,())
                if len(rows)!=1 or len(other)!=1 or len(set(key))!=3:
                    continue  # Overlaid identical oriented faces have ambiguous ancestry.
                i,j = rows[0],other[0]
                native_face = ids[faces[j]].tolist()
                order = [native_face.index(v) for v in cf[i]]
                aligned[i] = tex[j,order]
                source_face[i] = ancestry[j]
            count = int((source_face>=0).sum())
            if count > last.get("matched",0):
                last.update(matched=count,aligned=aligned,source_face=source_face)
            distinct = sum(len(rows)==1 and len(set(key))==3 for key,rows in actual.items())
            if count == distinct:
                raise Captured(aligned,source_face)
        return fitting(atlas,tex,faces,ancestry,points,original_points)
    orient_fence = perf_fence.orient
    def track(*args):
        out = orient_fence(*args)
        last["points"] = np.clip(out,sp.min(0),sp.max(0))
        return out
    def reject_save(*args,**kwargs):
        if last.get("matched",0):
            raise Captured(last["aligned"],last["source_face"])
        raise ValueError(f"Native ancestry replay could not reproduce {candidate.stem}")
    with ExitStack() as stack:
        stack.enter_context(patch.object(perf_decimate,"save",reject_save))
        stack.enter_context(patch.object(Atlas,"fit",intercept))
        stack.enter_context(patch.object(perf_fence,"orient",track))
        try:
            perf_decimate.process(source)
        except Captured as hit:
            pre,anc = hit.args
        else:
            raise ValueError(f"No matched native geometry in {candidate.stem}")
    borders = {}
    slits = set()
    layered = set()
    for row in se.values():
        if len(row)>2:
            layered.update(int(sc[i]) for i,u,v in row)
        if len(row)!=2:
            continue
        (a,u,v),(b,m,n) = row
        double = np.array_equal(np.sort(sf[a]),np.sort(sf[b]))
        if double:
            layered.update((int(sc[a]),int(sc[b])))
        cut = (u,v)!=(m,n)
        if cut and sc[a]==sc[b] and not double:
            slits.add(int(sc[a]))
        borders[(min(a,b),max(a,b))] = "layer" if double else "cut" if cut else "continuous"
    marks,issues = Counter(),[]
    for (a,b),row in ce.items():
        if len(row)!=2:
            continue
        (i,u,v),(j,m,n) = row
        if (u,v)==(m,n):
            continue
        displacement = 2048*np.linalg.norm(cuv[[u,v]]-cuv[[m,n]],axis=1)
        if displacement.max() <= .08:
            marks["within_0p08px"] += 1
            continue
        oi,oj = int(anc[i]),int(anc[j])
        if oi < 0 or oj < 0:
            marks["ancestry_unmatched_or_coincident"] += 1
            continue
        ch = int(sc[oi])
        if sc[oj] != ch:
            marks["source_distinct_charts"] += 1
            continue
        if np.array_equal(np.sort(cf[i]),np.sort(cf[j])):
            marks["coincident_output_faces"] += 1
            continue
        pi = [int(np.flatnonzero(cf[i]==vertex)[0]) for vertex in (a,b)]
        pj = [int(np.flatnonzero(cf[j]==vertex)[0]) for vertex in (a,b)]
        initial = 2048*np.linalg.norm(pre[i,pi]-pre[j,pj],axis=1)
        old = borders.get((min(oi,oj),max(oi,oj)))
        if initial.max() <= .08:
            status = "fitting_split_native_wedge"
        elif old == "continuous":
            status = "native_split_adjacent_source_wedge"
        elif old:
            status = "authored_cut_same_chart" if old == "cut" else "coincident_source_faces"
        elif ch in layered:
            status = "layered_ancestry_unresolved"
        elif ch in slits:
            status = "possible_authored_same_chart_cut"
        else:
            status = "same_chart_without_authored_cut"
        marks[status] += 1
        if status in ("fitting_split_native_wedge","native_split_adjacent_source_wedge","same_chart_without_authored_cut"):
            if np.any((initial<=.08)&(displacement>1)):
                marks["continuous_endpoint_opened_above_1px"] += 1
            issues.append({"cause":status,"candidate_faces":[i,j],"candidate_edge":[a,b],
                           "source_faces":[oi,oj],"source_chart":ch,"delta_texels":displacement.tolist(),
                           "before_fit_texels":initial.tolist()})
    if sha256(candidate.read_bytes()).hexdigest()!=prefix:
        raise RuntimeError(f"{candidate.stem} changed during native adjacency audit")
    matched = anc >= 0
    preids = np.unique(pre[matched].reshape(-1,2),axis=0,return_inverse=True)[1].reshape(-1,3)
    return {"model":candidate.stem,"sha256":prefix,"source_charts":len(np.unique(sc)),
            "matched_faces":int(matched.sum()),"faces":len(cf),
            "relative_3d_match_tolerance":1e-7,
            "surviving_source_charts":len(np.unique(sc[anc[matched]])),
            "before_fit_charts":len(np.unique(charts(cf[matched],preids))),
            "candidate_charts":len(np.unique(cc)),"flags":dict(marks),
            "issues":sorted(issues,key=lambda r:-max(r["delta_texels"]))}


def replay_seams(source, candidate):
    """Read-only final generator replay. Match ancestors to the saved FBX by
    oriented 3D triangle and use its actual UV values for the adjacency test.
    Coincident unmatched facets use the independent source footprint inference.
    """
    from unittest.mock import patch
    import perf_decimate

    if source.resolve()==candidate.resolve():
        return seam_check(source,candidate,spatial=False)
    digest = sha256(candidate.read_bytes()).hexdigest()
    p,f,actual_uv,actual_ui,*_ = geometry(model(candidate)[2])
    actual = p[f]
    found = {}
    def capture(path,root,version,old_mesh,op,of,points,faces,uv,ui,normals,ni,ancestors,polygons,budget,score):
        xyz = points[faces]
        order = np.full(len(f),-1,dtype=int)
        if xyz.shape==actual.shape and np.allclose(xyz,actual,rtol=0,atol=1e-11):
            order[:] = ancestors
        else:
            lookup = defaultdict(list)
            for i,tri in enumerate(xyz.tolist()):
                v = list(map(tuple,tri))
                for n in range(3):
                    lookup[tuple(v[n:]+v[:n])].append((i,n))
            tex = uv[np.asarray(ui).reshape(-1,3)]
            for i,(tri,reference) in enumerate(zip(actual.tolist(),actual_uv[actual_ui])):
                options = lookup.get(tuple(map(tuple,tri)),())
                if len(options)>1:
                    options = [(j,n) for j,n in options if np.max(abs(np.roll(tex[j],-n,axis=0)-reference))<1e-9]
                if len(options)==1:
                    order[i] = ancestors[options[0][0]]
        found["ancestry"] = order
    # Every supported generator ultimately calls this function to export.
    # Replacing it also stops its temporary-file creation and atomic replace.
    with patch.object(perf_decimate,"save",capture):
        perf_decimate.process(source)
    if "ancestry" not in found:
        raise ValueError(f"Final geometry replay never reached the export stage for {candidate.stem}")
    if sha256(candidate.read_bytes()).hexdigest()!=digest:
        raise RuntimeError(f"{candidate.stem} changed during adjacency replay")
    result = seam_check(source,candidate,ancestry=found["ancestry"])
    result["unmatched_replay_faces"] = int(np.sum(found["ancestry"]<0))
    return result


def check(path):
    source = ROOT / "unity/Assets/Art/Props" / path.parent.name / path.name
    digest = sha256(path.read_bytes()).hexdigest()
    atlas = Footprints(source)
    _,_,uv,ui,*_ = geometry(model(path)[2])
    stats,flags,issues = Counter(),Counter(),[]
    for i,(t,key) in enumerate(zip(uv[ui],ui)):
        status,ambiguous = atlas.test(t,key)
        stats[status] += 1
        if ambiguous:
            flags["overlap_or_ambiguous_vertex_membership"] += 1
        if abs(cross(t[1]-t[0],t[2]-t[0])) < 1e-15:
            flags["degenerate_" + status] += 1
        if status in ("outside","degenerate_unresolved"):
            issues.append(atlas.detail(t,i))
    for detail in issues:
        if detail.get("all_edges_inside"):
            flags["interior_uncovered_all_edges_inside"] += 1
        elif detail.get("corners_inside")==3:
            flags["edge_exits_chart_all_vertices_inside"] += 1
        if detail.get("missing_all_charts_together") == 0 and detail.get("missing",0)>0:
            flags["covered_only_by_combining_distinct_charts"] += 1
    if sha256(path.read_bytes()).hexdigest() != digest:
        raise RuntimeError(f"Candidate changed during the audit; repeat {path.stem}")
    return {"model":path.stem,"faces":len(ui),"checks":dict(stats),"flags":dict(flags),
            "failed_indices":[v["face"] for v in issues],"issues":issues,
            "sha256":digest}


if __name__ == "__main__":
    selected = set(sys.argv[sys.argv.index("--")+1:]) if "--" in sys.argv else set()
    all_static = "--all-static" in selected
    selected.discard("--all-static")
    edges_only = "--edges" in selected
    selected.discard("--edges")
    native_edges = "--native-edges" in selected
    selected.discard("--native-edges")
    replay = "--ancestry-edges" in selected
    selected.discard("--ancestry-edges")
    if native_edges:
        from perf_decimate import NATIVE_TARGETS
        native_models = set(NATIVE_TARGETS) | {"C29_fence"}
        if selected - native_models:
            raise ValueError(f"Models outside the native path: {sorted(selected-native_models)}")
        selected = selected or native_models
    files = sorted((ROOT/"art/raw/decimate/Props").glob("*/*.fbx"))
    if all_static:
        review = {p.stem:p for p in files}
        files = [review.get(p.stem,p) for p in sorted((ROOT/"unity/Assets/Art/Props").glob("*/*.fbx"))]
    missing = selected - {p.stem for p in files}
    if missing:
        raise ValueError(f"Missing reviewed FBXs: {sorted(missing)}")
    if selected:
        files = [p for p in files if p.stem in selected]
    if not files:
        raise ValueError("No reviewed FBXs to audit")
    total,flags = Counter(),Counter()
    seam_failures = 0
    for path in files:
        if edges_only or native_edges or replay:
            source = ROOT / "unity/Assets/Art/Props" / path.parent.name / path.name
            row = replay_seams(source,path) if replay else native_seams(source,path) if native_edges else seam_check(source,path)
            issues = row.pop("issues")
            per_edge = {tuple(v["candidate_edge"]):max(v["delta_texels"]) for v in issues}
            row["new_edges"] = len(per_edge)
            row["new_edges_above_1px"] = sum(d>1 for d in per_edge.values())
            row["max_delta_texels"] = max(per_edge.values(),default=0.)
            row["examples"] = issues[:3]
            seam_failures += len(per_edge)
            print("UV_EDGES",json.dumps(row),flush=True)
            continue
        r=check(path)
        detail = r.pop("issues")
        print("UV_CHECK",json.dumps(r,ensure_ascii=True),flush=True)
        if detail:
            print("UV_ISSUE",json.dumps(detail[0],ensure_ascii=True),flush=True)
        total.update(r["checks"])
        flags.update(r["flags"])
    if edges_only or native_edges or replay:
        print("UV_EDGE_TOTAL",json.dumps({"models":len(files),"new_edges":seam_failures}),flush=True)
        if seam_failures:
            raise RuntimeError(f"{seam_failures} internal UV edges exceed the original chart tolerance")
        sys.exit(0)
    print("UV_TOTAL",json.dumps({"models":len(files),"checks":dict(total),"flags":dict(flags),
                                "faces":sum(total.values()),"tolerance_uv":TOL}),flush=True)
    failed = total["outside"] + total["degenerate_unresolved"]
    if failed:
        raise RuntimeError(f"{failed} exported UV triangles exceed the original chart tolerance")
