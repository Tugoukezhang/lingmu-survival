"""Repair exported UV edges that cut across concavities of their original texture chart.

Run from the project with Blender 4.2, --factory-startup -b -t 1 -P tools/blender/perf_uvfit.py
and an optional -- [--dry-run] [FBX stems]. Only UV coordinates in review copies may change.
"""
import hashlib
import os
from pathlib import Path
import sys
import tempfile
from collections import Counter, defaultdict

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import numpy as np
import perf_decimate as fbx
from perf_native import charts, cross
from perf_uvcheck import Footprints, TOL


PIXELS = 2048.0
FAIL = {"outside", "degenerate_unresolved"}
MAX_MOVE = 16 / PIXELS


def area(triangles):
    return cross(triangles[..., 1, :] - triangles[..., 0, :], triangles[..., 2, :] - triangles[..., 0, :])


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def inside(points, originals, eps=TOL):
    """Cheap rejection: points outside the entire union preclude containment."""
    valid = np.zeros(len(points), dtype=bool)
    for triangle in originals:
        edges = np.roll(triangle, -1, axis=0) - triangle
        sign = np.sign(area(triangle))
        if sign == 0:
            continue
        rows = ~valid
        if not rows.any():
            break
        v = sign*cross(edges, points[rows, None, :] - triangle)
        valid[rows] |= np.all(v >= -eps*np.linalg.norm(edges, axis=1), axis=1)
    return valid


class Repair:
    def __init__(self, oracle, positions, faces, values, ids, source_charts=None):
        self.oracle, self.ids = oracle, ids
        self.uv, self.start = values.copy(), values
        self.area = area(values[ids])
        self.faces_by_uv = defaultdict(set)
        _, shared = np.unique(positions, axis=0, return_inverse=True)
        self.region = charts(shared[faces], ids)
        self.votes = defaultdict(Counter)
        self.chart = {} if source_charts is None else dict(enumerate(map(int, source_charts)))
        self.bad = set()
        source_ids = [oracle.uv_id.get(tuple(point)) for point in values.tolist()]
        for i, row in enumerate(ids):
            for key in row:
                self.faces_by_uv[key].add(i)
            keys = [source_ids[key] for key in row]
            if i not in self.chart and None not in keys:
                common = set.intersection(*(oracle.members[k] for k in keys))
                if len(common) == 1:
                    chart = next(iter(common))
                    self.chart[i] = chart
            if i in self.chart:
                self.votes[self.region[i]][self.chart[i]] += 1
            t = values[row]
            if oracle.test(t, source_chart=self.chart.get(i))[0] in FAIL:
                self.bad.add(i)
        for i in sorted(self.bad):
            self.face_chart(i, failing=True)

    def contained(self,t,chart):
        """Reject uncovered edge intervals before running the full 2-D union test."""
        if chart is None:
            return False
        o=self.oracle
        near=o.grid.query(t.min(0),t.max(0))
        local=near[(o.chart[near]==chart)&(o.sign[near]!=0)]
        if len(local) and abs(area(t))>1e-15:
            edges=o.edge[local]
            signs=o.sign[local,None]
            margin=TOL*np.linalg.norm(edges,axis=2)
            for start,end in zip(t,np.roll(t,-1,axis=0)):
                h=signs*cross(edges,start-o.source[local])+margin
                slope=signs*cross(edges,end-start)
                valid=np.all((abs(slope)>1e-25)|(h>=0),axis=1)
                cutting=-h/np.where(abs(slope)>1e-25,slope,1)
                lo=np.maximum(0,np.max(np.where(slope>1e-25,cutting,-np.inf),axis=1))
                hi=np.minimum(1,np.min(np.where(slope< -1e-25,cutting,np.inf),axis=1))
                valid&=lo<=hi
                through=0.
                for k in np.argsort(lo):
                    if valid[k] and lo[k]<=through+1e-12:
                        through=max(through,hi[k])
                if through<1-1e-12:
                    return False
        return o.test(t,source_chart=chart)[0] not in FAIL

    def face_chart(self, face, failing=False):
        if face in self.chart:
            return self.chart[face]
        oracle = self.oracle
        tri = self.start[self.ids[face]]
        ranked = self.votes[self.region[face]].most_common()
        # Preserve the known chart of an intact connected UV patch. A chart is
        # never substituted merely because its pixels overlap a candidate.
        choices = [c for c, count in ranked if count >= (ranked[0][1]*.25)]
        nearby = oracle.grid.query(tri.min(0), tri.max(0))
        local = np.unique(oracle.chart[nearby])
        if len(local) == 1:
            choices = [int(local[0])]
        if not failing:
            choices += [c for c in local if c not in choices]
            for c in choices:
                if oracle.test(tri, source_chart=c)[0] not in FAIL:
                    self.chart[face] = c
                    return c
        if len(choices) == 1:
            result = choices[0]
        else:
            result = oracle.detail(tri, face)["chart"]
        self.chart[face] = result
        return result

    def movement(self, face):
        tri = self.uv[self.ids[face]]
        chart = self.face_chart(face)
        oracle = self.oracle
        lo, hi = tri.min(0)-MAX_MOVE, tri.max(0)+MAX_MOVE
        near = oracle.grid.query(lo, hi)
        originals = oracle.source[near[oracle.chart[near] == chart]]
        if not len(originals):
            return []
        lines = oracle.line_grid.query(tri.min(0), tri.max(0))
        lines = oracle.lines[lines[oracle.line_charts[lines] == chart]]
        directions = []
        def add(target):
            delta = target-tri
            if np.isfinite(delta).all() and np.max(abs(delta)) > 1e-12:
                directions.append(delta)
        # Project only protruding corners onto local authored boundary lines.
        for a, b in lines:
            tangent = b-a
            length = np.linalg.norm(tangent)
            if length < 1e-12:
                continue
            normal = np.array([-tangent[1], tangent[0]])/length
            for sign in (1, -1):
                inward = sign*normal
                dist = (tri-a) @ inward
                add(tri + np.maximum(-dist + TOL*.12, 0)[:, None]*inward)
        # Move a candidate edge past a concave corner, damping motion of its
        # farther endpoint. This keeps the majority of the triangle's UVs.
        if len(lines):
            corners = np.unique(lines.reshape(-1, 2), axis=0)
            for j in range(3):
                k = (j+1) % 3
                edge = tri[k]-tri[j]
                length = np.linalg.norm(edge)
                if length < 1e-12:
                    continue
                tangent = edge/length
                normal = np.sign(self.area[face]) * np.array([-tangent[1], tangent[0]])
                projected = (corners-tri[j]) @ tangent/length
                depth = (corners-tri[j]) @ normal
                for t, d in zip(projected, depth):
                    if -.01 <= t <= 1.01 and 0 < d <= MAX_MOVE*1.5:
                        for left, right in ((1, 1), (1/max(1-t, .1), 0), (0, 1/max(t, .1))):
                            target = tri.copy()
                            target[j] += left*(d + .1*TOL)*normal
                            target[k] += right*(d + .1*TOL)*normal
                            add(target)
        centers = originals.mean(1)
        closest = np.argsort(np.linalg.norm(centers-tri.mean(0), axis=1))[:7]
        for center in np.vstack((tri.mean(0), tri, centers[closest])):
            add(np.broadcast_to(center, tri.shape))
            add(tri + (center-tri.mean(0)))
        for i in range(3):
            for target in (tri[(i+1)%3], tri[(i+2)%3], tri.mean(0), *centers[closest[:3]]):
                new = tri.copy()
                new[i] = target
                add(new)
        if not directions:
            return []
        factors = np.array([.02,.05,.10,.20,.35,.50,.67,.82,.94,1.])
        options = tri + (np.asarray(directions)[:, None]*factors[None, :, None, None]).reshape(-1, 3, 2)
        options = np.unique(np.round(options, 13), axis=0)
        cost = np.max(np.linalg.norm(options-self.start[self.ids[face]], axis=2), axis=1)
        valid = (cost <= MAX_MOVE) & (area(options)*np.sign(self.area[face]) > max(abs(self.area[face])*.015, 1e-17))
        if not valid.any():
            return []
        order = np.flatnonzero(valid)[np.argsort(cost[valid], kind="stable")]
        options = options[order]
        # Include interior and edge samples. Every survivor still receives the
        # independent, complete original-chart union test before acceptance.
        samples = np.array([(a/4,b/4,1-(a+b)/4) for a in range(5) for b in range(5-a)])
        witnesses = np.einsum("si,nij->nsj", samples, options)
        unique, lookup = np.unique(witnesses.reshape(-1,2), axis=0, return_inverse=True)
        keep = np.all(inside(unique,originals)[lookup].reshape(len(options),-1),axis=1)
        return options[keep]

    def accept(self, face, keys, target):
        oracle = self.oracle
        before = self.uv[keys].copy()
        changed = np.max(abs(before-target), axis=1) > 2e-12
        if not changed.any():
            return False
        keys, target, before = keys[changed], target[changed], before[changed]
        nearby = sorted(set.union(*(self.faces_by_uv[key] for key in keys)))
        self.uv[keys] = target
        new = self.uv[self.ids[nearby]]
        sign = self.area[nearby]
        active = abs(sign) > 1e-17
        ok = np.all(area(new)[active]*np.sign(sign[active]) > np.maximum(abs(sign[active])*.015,1e-17))
        ok &= np.all(abs(area(new)[~active]) <= 1e-15)
        repaired = set()
        if ok:
            for i in [face] + [k for k in nearby if k != face]:
                c = self.face_chart(i)
                valid = self.contained(self.uv[self.ids[i]], c)
                if valid:
                    repaired.add(i)
                elif i not in self.bad or i == face:
                    ok = False
                    break
        if not ok:
            self.uv[keys] = before
            return False
        self.bad.difference_update(repaired)
        return True

    def local(self, face):
        keys = self.ids[face]
        if len(set(keys)) < 3:
            return False
        for candidate in self.movement(face):
            if self.accept(face, keys, candidate):
                return True
        return False

    def relax(self, face):
        """Transport a small repair through adjacent UV edges, tapering to fixed neighbours."""
        chart = self.face_chart(face)
        region_faces = np.where(self.region == self.region[face])[0]
        all_keys = np.unique(self.ids[region_faces])
        anchor = self.ids[face]
        tri = self.uv[anchor]
        oracle = self.oracle
        centers = oracle.source[oracle.chart == chart].mean(1)
        if not len(centers) or len(np.unique(anchor)) != 3:
            return False
        candidate = self.movement(face)
        chosen, seen = [], set()
        for target in candidate:
            delta = target - tri
            direction = tuple(np.rint(delta.ravel()/max(np.linalg.norm(delta),1e-15)*5).astype(int))
            if direction in seen:
                continue
            if not self.contained(target,chart):
                continue
            seen.add(direction)
            chosen.append(target)
            if len(chosen)>=20:
                break
        # Use inverse-distance interpolation outside the fixed anchor triangle.
        # Boundary UVs that would leave the source island slide on its nearest edge.
        keys = set(anchor)
        for hops in range(1,4):
            adjacent = set.union(*(self.faces_by_uv[k] for k in keys))
            adjacent = [i for i in adjacent if self.region[i] == self.region[face]]
            keys = set(self.ids[adjacent].ravel().tolist())
            selected = np.array(sorted(keys),dtype=int)
            xy = self.uv[selected]
            lo, hi = xy.min(0)-MAX_MOVE, xy.max(0)+MAX_MOVE
            near = oracle.grid.query(lo, hi)
            original = oracle.source[near[oracle.chart[near]==chart]]
            if not len(original):
                continue
            edges = np.roll(original,-1,axis=1).reshape(-1,2)-original.reshape(-1,2)
            origin = original.reshape(-1,2)
            span = max(float(np.linalg.norm(tri.max(0)-tri.min(0))), 1/PIXELS)
            distance = np.linalg.norm(xy[:,None,:]-tri[None,:,:],axis=2)
            weights = 1/np.maximum(distance,1e-12)**2
            weights /= weights.sum(1)[:,None]
            fading = np.exp(-distance.min(1)/(span*hops))[:, None]
            for target in chosen:
                moved = xy + fading*(weights @ (target-tri))
                moved[np.searchsorted(selected,anchor)] = target
                for j in np.flatnonzero(~inside(moved,original,TOL*.05)):
                    rel = moved[j]-origin
                    t = np.clip(np.sum(rel*edges,axis=1)/np.maximum(np.sum(edges*edges,axis=1),1e-25),0,1)
                    projected = origin+t[:,None]*edges
                    moved[j] = projected[np.argmin(np.linalg.norm(projected-moved[j],axis=1))]
                if np.max(np.linalg.norm(moved-self.start[selected],axis=1))<=MAX_MOVE and self.accept(face,selected,moved):
                    return True
            if len(selected)==len(all_keys):
                break
        if len(region_faces)>160:
            return False
        xy=self.uv[all_keys]
        # Common contractions preserve connectivity and fold only mildly; large
        # corrections are left to geometry regeneration rather than squeezing the artwork.
        near = np.argsort(np.linalg.norm(centers-tri.mean(0),axis=1))[:5]
        anchors = np.vstack((tri.mean(0),xy.mean(0),centers[near]))
        for factor in (.995,.98,.95,.90,.82,.73,.62,.52):
            for center in anchors:
                moved = center+factor*(xy-center)
                if np.max(np.linalg.norm(moved-self.start[all_keys],axis=1))>min(MAX_MOVE,7/PIXELS):
                    continue
                if self.accept(face,all_keys,moved):
                    return True
        return False

    def project_samples(self, face):
        """Find a jointly feasible local deformation before committing any changed corner."""
        chart = self.face_chart(face)
        oracle = self.oracle
        region = self.region[face]
        rows = set(i for i in self.bad if self.region[i] == region)
        for _ in range(2):
            keys = np.unique(self.ids[list(rows)])
            touch = set.union(*(self.faces_by_uv[k] for k in keys))
            rows |= {i for i in touch if self.region[i] == region and self.face_chart(i)==chart}
        rows = np.array(sorted(rows), dtype=int)
        keys, wedges = np.unique(self.ids[rows],return_inverse=True)
        wedges = wedges.reshape(-1,3)
        initial = self.uv[keys].copy()
        lo,hi = initial.min(0)-MAX_MOVE,initial.max(0)+MAX_MOVE
        near = oracle.grid.query(lo,hi)
        original = oracle.source[near[oracle.chart[near]==chart]]
        if not len(original):
            return False
        line_ids = oracle.line_grid.query(lo,hi)
        lines = oracle.lines[line_ids[oracle.line_charts[line_ids]==chart]]
        bounds = lines[:,1]-lines[:,0]
        src_edges = np.roll(original,-1,axis=1).reshape(-1,2)-original.reshape(-1,2)
        src_pts = original.reshape(-1,2)
        src_centers = np.repeat(original.mean(1),3,axis=0)
        src_len = np.maximum(np.sum(src_edges**2,axis=1),1e-28)
        base = np.array([(a/4,b/4,1-(a+b)/4) for a in range(5) for b in range(5-a)])
        def weights(xy):
            weight = np.tile(base,(len(wedges),1)).tolist()
            ids = np.repeat(np.arange(len(wedges)),len(base)).tolist()
            # Include a witness in every edge interval between intersections;
            # coarse samples alone can miss a triangular notch in an atlas.
            for r,t in enumerate(xy[wedges]):
                for j in range(3):
                    k = (j+1)%3
                    v = t[k]-t[j]
                    rel = lines[:,0]-t[j]
                    denominator = cross(v,bounds)
                    use = abs(denominator)>1e-18
                    a = cross(rel[use],bounds[use])/denominator[use]
                    b = cross(rel[use],v)/denominator[use]
                    cuts = np.sort(np.r_[0.,a[(a>0)&(a<1)&(b>=0)&(b<=1)],1.])
                    for left,right in zip(cuts,cuts[1:]):
                        if right-left<.00001:
                            continue
                        u = (left+right)*.5
                        w = [0.,0.,0.]; w[j],w[k]=1-u,u
                        weight.append(w); ids.append(r)
            return np.asarray(ids),np.asarray(weight)
        xy = initial.copy()
        for iteration in range(90):
            if iteration%5==0:
                sample_face, bary = weights(xy)
            samples = np.einsum("ij,ijk->ik",bary,xy[wedges[sample_face]])
            outside = ~inside(samples,original,TOL*.35)
            shift, counts = np.zeros_like(xy),np.zeros(len(xy))
            for sample,w,r in zip(samples[outside],bary[outside],sample_face[outside]):
                rel = sample-src_pts
                t = np.clip(np.sum(rel*src_edges,axis=1)/src_len,0,1)
                boundary = src_pts+t[:,None]*src_edges
                j=np.argmin(np.sum((boundary-sample)**2,axis=1))
                inward=src_centers[j]-boundary[j]
                delta=boundary[j]-sample+TOL*.35*inward/max(1e-13,np.linalg.norm(inward))
                np.add.at(shift,wedges[r],w[:,None]*delta/np.dot(w,w))
                np.add.at(counts,wedges[r],w)
            direction = np.sign(self.area[rows])
            triangles = xy[wedges]
            minimum = np.maximum(abs(self.area[rows])*.04,1e-16)
            deficit = minimum-area(triangles)*direction
            for r in np.flatnonzero((deficit>0)&(direction!=0)):
                e = np.roll(triangles[r],-1,axis=0)-np.roll(triangles[r],-2,axis=0)
                grad = direction[r]*np.column_stack((e[:,1],-e[:,0]))
                correction = deficit[r]*grad/max(1e-24,np.sum(grad*grad))
                np.add.at(shift,wedges[r],3*correction)
                np.add.at(counts,wedges[r],3)
            if not np.any(counts):
                return self.accept(face,keys,xy)
            xy += .9*shift/np.maximum(counts[:,None],1)
            diff=xy-self.start[keys]
            xy=self.start[keys]+diff*np.minimum(1,MAX_MOVE/np.maximum(np.linalg.norm(diff,axis=1),1e-25))[:,None]
            if iteration%7==6 and self.accept(face,keys,xy):
                return True
        return self.accept(face,keys,xy)


def validate_write(path, root, version, mesh, source, source_hash, old_hash, start, values):
    layer = fbx.child(mesh, b"LayerElementUV")
    raw = fbx.array_at(layer,b"UV").reshape(-1,2)
    initial, lookup = np.unique(raw, axis=0, return_inverse=True)
    if not np.array_equal(initial, start):
        raise ValueError("Stored coordinate table changed before writing")
    if len(np.unique(values,axis=0)) != len(initial):
        raise ValueError("Originally distinct UV coordinates became identical")
    fbx.set_array(layer, b"UV", values[lookup])
    # Keep UV indices, FBX geometry, normal indices and the rest of the envelope.
    with fbx.encode_bin.FBXElem.enable_multithreading_cm():
        encoded = fbx.encode(root)
    fd, temp = tempfile.mkstemp(suffix=".tmp",prefix="p13-uv-",dir=path.parent)
    os.close(fd)
    staged = Path(temp)
    try:
        fbx.encode_bin.write(str(staged), encoded, version)
        _,_,check = fbx.model(staged)
        if not np.array_equal(fbx.array_at(fbx.child(check,b"LayerElementUV"), b"UV"), values[lookup].ravel()):
            raise ValueError("FBX UV round-trip changed")
        for group, attr in ((None,b"Vertices"),(None,b"PolygonVertexIndex"),(None,b"Edges"),
                            (b"LayerElementNormal",b"Normals"),(b"LayerElementNormal",b"NormalsIndex"),
                            (b"LayerElementUV",b"UVIndex")):
            a,b = ((fbx.child(mesh,group),fbx.child(check,group)) if group else (mesh,check))
            if not np.array_equal(fbx.array_at(a,attr),fbx.array_at(b,attr)):
                raise ValueError(f"Unexpected change to {attr}")
        if sha(path) != old_hash or sha(source) != source_hash:
            raise RuntimeError(f"Candidate changed during UV audit: {path}")
        os.replace(staged,path)
    finally:
        staged.unlink(missing_ok=True)


def solve(repair, relax):
    for _ in range(3):
        bad = set(repair.bad)
        for face in sorted(bad):
            if face in repair.bad:
                repair.local(face)
        if bad == repair.bad or not repair.bad:
            break
    if not relax:
        return
    for _ in range(2):
        before_relax=set(repair.bad)
        for face in sorted(before_relax):
            if face in repair.bad:
                if not repair.project_samples(face):
                    repair.relax(face)
        if before_relax==repair.bad or not repair.bad:
            break


def fit_shared(oracle, positions, faces, tex, source_charts, *, relax=False):
    """Refine joined UV corners within their known source charts and return a per-face failure mask."""
    values, ids = np.unique(tex.reshape(-1, 2), axis=0, return_inverse=True)
    ids = ids.reshape(-1, 3)
    repair = Repair(oracle, positions, faces, values, ids, source_charts)
    solve(repair, relax)
    if len(np.unique(repair.uv, axis=0)) != len(values):
        raise ValueError("Originally distinct UV coordinates became identical")
    failed = np.zeros(len(faces), dtype=bool)
    failed[list(repair.bad)] = True
    return repair.uv[ids], failed


def process(path, write=False):
    source = fbx.ART/path.relative_to(fbx.OUT)
    source_hash, old_hash = sha(source), sha(path)
    root, version, mesh = fbx.model(path)
    p,f,uv,ui,*_ = fbx.geometry(mesh)
    repair = Repair(Footprints(source),p,f,uv,ui)
    before = len(repair.bad)
    print("UV_BEGIN",path.stem,before,flush=True)
    solve(repair, relax=True)
    delta = np.linalg.norm(repair.uv-uv, axis=1)*PIXELS
    changed = np.count_nonzero(delta > 1e-8)
    published = bool(not repair.bad and changed and write)
    if published:
        validate_write(path,root,version,mesh,source,source_hash,old_hash,uv,repair.uv)
    print("UV_RESULT",path.stem,before,"remaining",sorted(repair.bad),"points",changed,
          "maxPx",round(float(delta.max()),3),"fileUpdated",published,"sha",sha(path),flush=True)
    return repair


if __name__ == "__main__":
    args = set(sys.argv[sys.argv.index("--")+1:]) if "--" in sys.argv else set()
    write = "--dry-run" not in args
    args.discard("--dry-run")
    unresolved = []
    for path in sorted((fbx.OUT/"Props").glob("*/*.fbx")):
        if not args or path.stem in args:
            result = process(path,write)
            if result.bad:
                unresolved.append(path.stem)
    if unresolved:
        print("UV_UNRESOLVED", ", ".join(unresolved), flush=True)
        raise SystemExit(1)
