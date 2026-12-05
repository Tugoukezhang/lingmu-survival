"""Blender's quadric decimator, with FBX triangle ancestry and UV island tracking."""
import bpy
import numpy as np
from perf_collapse import edge_tables, face_vectors


def charts(faces, ui):
    parent = list(range(len(faces)))
    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    edge_map = {}
    for fi, (vs, uv) in enumerate(zip(faces.tolist(), ui.tolist())):
        for i in range(3):
            j = (i + 1) % 3
            edge = tuple(sorted(((vs[i], uv[i]), (vs[j], uv[j]))))
            if edge in edge_map:
                parent[find(fi)] = find(edge_map[edge])
            else:
                edge_map[edge] = fi
    return np.unique([find(i) for i in range(len(faces))], return_inverse=True)[1]


class SharedWedges:
    """Use one UV at both ends of a continuous edge, including reconnected edges."""
    def __init__(self, positions, faces, uv_ids, chart):
        self.points = {tuple(p):i for i,p in enumerate(positions)}
        self.float_points = {tuple(p):i for i,p in enumerate(positions.astype('f'))}
        self.chart = chart
        # Some authored cuts have both sides on one connected UV island (e.g.
        # a cylinder's wrap). Lock and identify these actual source edges.
        seen,self.cuts,self.uv_at = {},set(),{}
        for c,vs,ids in zip(chart.tolist(),faces.tolist(),uv_ids.tolist()):
            for v,value in zip(vs,ids):
                k=(c,v)
                self.uv_at[k]=value if self.uv_at.get(k,value)==value else -1
            for j,k in ((0,1),(1,2),(2,0)):
                a,b = (j,k) if vs[j]<vs[k] else (k,j)
                key=(c,vs[a],vs[b]); pair=(ids[a],ids[b])
                if key in seen and seen[key]!=pair:
                    self.cuts.add(key)
                seen[key]=pair
        self.pins=sorted({i for c,a,b in self.cuts for i in (a,b)})

    def join(self, points, faces, tex, ancestry, original_uv=None):
        positions,ids=np.unique(points,axis=0,return_inverse=True)
        source_points=[self.points.get(tuple(p),self.float_points.get(tuple(p.astype('f')),-1)) for p in positions]
        vs=ids[faces]
        # Gather all equal geometric edges whose incident faces inherit the same
        # source chart. Connectivity through edges preserves separate vertex fans.
        ends=np.roll(vs,-1,axis=1).ravel()
        starts=vs.ravel()
        key=np.column_stack((self.chart[ancestry].repeat(3),np.minimum(starts,ends),np.maximum(starts,ends)))
        order=np.lexsort((key[:,2],key[:,1],key[:,0]))
        begins=np.r_[0,np.flatnonzero(np.any(np.diff(key[order],axis=0),axis=1))+1]
        pairs=begins[np.diff(np.r_[begins,len(order)])==2]
        parent=list(range(len(starts)))
        def find(i):
            while parent[i]!=i:
                parent[i]=parent[parent[i]]; i=parent[i]
            return i
        for k in pairs.tolist():
            left,right=int(order[k]),int(order[k+1])
            c,lo,hi=key[left]
            a,b=sorted((source_points[lo],source_points[hi]))
            if (c,a,b) in self.cuts:
                continue
            le=left//3*3+(left+1)%3; re=right//3*3+(right+1)%3
            if starts[left]!=starts[right]:
                right,re=re,right
            parent[find(left)]=find(right)
            parent[find(le)]=find(re)
        groups=np.array([find(i) for i in range(len(parent))])
        raw=tex.reshape(-1,2)
        sums=np.zeros_like(raw); np.add.at(sums,groups,raw)
        mean=sums[groups]/np.bincount(groups,minlength=len(raw))[groups,None]
        if original_uv is not None:
            values=[self.uv_at.get((c,source_points[v]),-1) for c,v in zip(self.chart[ancestry].repeat(3),starts)]
            exact=np.array(values)
            mean[exact>=0]=original_uv[exact[exact>=0]]
        delta=np.linalg.norm(raw-mean,axis=1).reshape(-1,3).max(1)
        return mean.reshape(tex.shape),delta


def reduce_mesh(points, triangles, values, ui, normals, ni, goal, protected):
    positions, remap = np.unique(points, axis=0, return_inverse=True)
    f = remap[triangles]
    chart = charts(f, ui)
    # Three units of padding around each island let us audit the native UV
    # interpolation without confusing two adjacent islands in the original atlas.
    chart_offset = 4 * np.column_stack((chart % 64, chart // 64))
    mesh = bpy.data.meshes.new("P13 quadric")
    mesh.from_pydata(positions.tolist(), [], f.tolist())
    mesh.update()
    mesh.polygons.foreach_set("use_smooth", np.ones(len(f), dtype=bool))
    layer = mesh.uv_layers.new(name="UV0")
    layer.data.foreach_set("uv", np.asarray(values[ui] + chart_offset[:, None, :], dtype="f").ravel())
    idx = mesh.attributes.new("p13_source", "INT", "FACE")
    idx.data.foreach_set("value", np.arange(len(f), dtype="i"))
    # Carry the authored split normals as corner data through the same modifier.
    ns = mesh.attributes.new("p13_normal", "FLOAT_VECTOR", "CORNER")
    ns.data.foreach_set("vector", normals[ni].astype("f").ravel())
    obj = bpy.data.objects.new("P13 quadric", mesh)
    bpy.context.collection.objects.link(obj)
    group = obj.vertex_groups.new(name="interior")
    group.add(np.flatnonzero(~protected).tolist(), 1, "REPLACE")
    mod = obj.modifiers.new("UV wedges and locked boundaries", "DECIMATE")
    mod.ratio = min(1, (goal + .1) / len(f))
    mod.use_collapse_triangulate = True
    mod.vertex_group = group.name
    mod.vertex_group_factor = .01
    evaluated = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    result = evaluated.to_mesh()
    coords = np.empty(len(result.vertices)*3, dtype="f")
    result.vertices.foreach_get("co", coords)
    p = coords.reshape(-1,3).astype(float)
    p = np.clip(p, positions.min(0), positions.max(0))
    # Restore the exact original doubles for locked FBX boundary vertices.
    originals = {tuple(x): raw for x, raw in zip(positions[protected].astype("f"), positions[protected])}
    for i, coord in enumerate(coords.reshape(-1,3)):
        value = originals.get(tuple(coord))
        if value is not None:
            p[i] = value
    faces = np.empty(len(result.loops), dtype="i")
    result.loops.foreach_get("vertex_index", faces)
    faces = faces.reshape(-1, 3)
    index = np.empty(len(result.polygons), dtype="i")
    result.attributes["p13_source"].data.foreach_get("value", index)
    coords = np.empty(len(result.loops)*2, dtype="f")
    result.uv_layers[0].data.foreach_get("uv", coords)
    uv = coords.reshape(-1, 3, 2).astype(float) - chart_offset[index,None,:]
    n = np.empty(len(result.loops)*3, dtype="f")
    result.attributes["p13_normal"].data.foreach_get("vector", n)
    n = n.reshape(-1,3).astype(float)
    n /= np.maximum(1e-15,np.linalg.norm(n,axis=1)[:,None])
    evaluated.to_mesh_clear()
    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.meshes.remove(mesh)
    return p, faces, uv, n.reshape(-1,3,3), index


def locks(p, f, ui):
    pos, inverse = np.unique(p,axis=0,return_inverse=True)
    f = inverse[f]
    edges, degree, _, _ = edge_tables(f, ui)
    fixed = np.zeros(len(pos), dtype=bool)
    border = edges[degree == 1]
    fixed[border] = True
    fixed[edges[degree > 2]] = True
    fixed[f[np.linalg.norm(face_vectors(pos,f),axis=1) < 1e-17]] = True
    fixed[np.r_[pos.argmin(0),pos.argmax(0)]] = True
    return fixed


def cross(a,b):
    return a[...,0]*b[...,1] - a[...,1]*b[...,0]


def orient(points, faces, reference, pinned):
    """Project the small set of flipped survivors back to positive signed area.
    Move only free vertices; the original perimeter and authored pivots stay fixed.
    """
    xyz = points.copy()
    lengths = np.linalg.norm(reference,axis=1)
    unit = reference / np.maximum(lengths[:,None],1e-30)
    target = np.maximum(1e-20,lengths*.003)
    for _ in range(70):
        area = np.einsum("ij,ij->i",face_vectors(xyz,faces),unit)
        bad = np.flatnonzero((area<target*.9) & (lengths>1e-15))
        if not len(bad):
            break
        t=xyz[faces[bad]]
        grad=np.cross(np.roll(t,-1,axis=1)-np.roll(t,-2,axis=1),unit[bad,None,:])
        grad[pinned[faces[bad]]]=0
        denom=np.sum(grad*grad,axis=(1,2))
        movable=denom>1e-22
        if not np.any(movable):
            break
        ids=bad[movable]
        displacement=((target[ids]-area[ids])/denom[movable])[:,None,None]*grad[movable]
        accum=np.zeros_like(xyz)
        n=np.zeros(len(xyz))
        np.add.at(accum,faces[ids],displacement)
        np.add.at(n,faces[ids],1)
        xyz+=accum/np.maximum(1,n[:,None])
    return xyz


def clipped(polygon, a, b, side, margin):
    """Clip one convex polygon against an oriented UV half-plane."""
    if not polygon:
        return []
    x, y = a
    dx, dy = b[0]-x, b[1]-y
    def distance(v):
        return side*(dx*(v[1]-y)-dy*(v[0]-x)) + margin
    result = []
    last = polygon[-1]
    old = distance(last)
    for vertex in polygon:
        new = distance(vertex)
        if (new >= 0) != (old >= 0):
            t = old / (old - new)
            result.append((last[0]+t*(vertex[0]-last[0]), last[1]+t*(vertex[1]-last[1])))
        if new >= 0:
            result.append(vertex)
        last, old = vertex, new
    return result


def covered(triangle, originals, tolerance):
    # Exact union containment check, including overlapping UV triangles. Remove
    # each convex source triangle from the as-yet uncovered pieces in turn.
    lo, hi = triangle.min(0)-tolerance, triangle.max(0)+tolerance
    overlap = np.all((originals.max(1)>=lo) & (originals.min(1)<=hi),axis=1)
    parts = [triangle.tolist()]
    for t in originals[overlap].tolist():
        def area(poly):
            if len(poly)<3:
                return 0
            x,y = poly[0]
            return sum((a[0]-x)*(b[1]-y)-(b[0]-x)*(a[1]-y) for a,b in zip(poly[1:],poly[2:]))
        side = 1 if area(t)>0 else -1
        if abs(area(t))<1e-18:
            continue
        rest = []
        for part in parts:
            for a,b in zip(t,t[1:]+t[:1]):
                margin = tolerance*((a[0]-b[0])**2+(a[1]-b[1])**2)**.5
                outside = clipped(part,a,b,-side,-margin)
                if abs(area(outside))>1e-15:
                    rest.append(outside)
                part = clipped(part,a,b,side,margin)
                if len(part)<3:
                    break
        parts = rest
        if not parts:
            return True
    return False

class Atlas:
    """Test the whole projected UV triangle, including concavities and island holes."""
    tolerance = .08/2048

    def __init__(self, faces, uv, ids):
        self.chart = charts(faces, ids)
        self.source = uv[ids]
        self.islands = {}
        order = np.argsort(self.chart, kind="stable")
        for indices in np.split(order, np.flatnonzero(np.diff(self.chart[order]))+1):
            chart = self.chart[indices[0]]
            wedges = ids[indices]
            edges = np.sort(np.stack((wedges, np.roll(wedges,-1,axis=1)),axis=-1).reshape(-1,2),axis=1)
            unique, counts = np.unique(edges,axis=0,return_counts=True)
            boundary = uv[unique[counts != 2]]
            self.islands[chart] = (self.source[indices], boundary)

    def bad(self, candidate, source_ids):
        original = self.source[source_ids]
        delta = np.minimum.reduce([abs(candidate-np.roll(original,j,axis=1)).max(axis=(1,2)) for j in range(3)])
        area = cross(candidate[:,1]-candidate[:,0],candidate[:,2]-candidate[:,0])
        old_area = cross(original[:,1]-original[:,0],original[:,2]-original[:,0])
        bad = (area * np.sign(old_area) <= 0) & (abs(old_area)>1e-12) & (delta>self.tolerance)
        e=np.roll(original,-1,axis=1)-original
        d=cross(e[:,:,None,:],candidate[:,None,:,:]-original[:,:,None,:])*np.sign(old_area)[:,None,None]
        inside_source=np.all(d >= -self.tolerance*np.linalg.norm(e,axis=2)[:,:,None],axis=(1,2)) & (abs(old_area)>1e-16)
        for i in np.flatnonzero((delta>self.tolerance) & ~bad & ~inside_source):
            t = candidate[i]
            triangles, bounds = self.islands[self.chart[source_ids[i]]]
            center = t.mean(axis=0)
            # A connected polygon inside an island has an interior witness and
            # no chart-boundary segment anywhere in its own open interior.
            edge = np.roll(triangles,-1,axis=1) - triangles
            signed = cross(edge, center-triangles)
            eps = self.tolerance * np.linalg.norm(edge,axis=2)
            if not np.any(np.all(signed >= -eps, axis=1) | np.all(signed <= eps, axis=1)):
                bad[i] = True
                continue
            if not len(bounds) or abs(area[i]) < 1e-16:
                continue
            lines = bounds[np.all((bounds.max(1) > t.min(0)) & (bounds.min(1) < t.max(0)),axis=1)]
            if not len(lines):
                continue
            edges = np.roll(t,-1,axis=0)-t
            side = np.sign(area[i])
            offset = side*cross(edges, lines[:,0,None,:]-t) - self.tolerance*np.linalg.norm(edges,axis=1)
            rate = side*cross(edges, (lines[:,1]-lines[:,0])[:,None,:])
            valid = np.all((abs(rate)>1e-20) | (offset>0),axis=1)
            cut = -offset/np.where(abs(rate)>1e-20,rate,1)
            start = np.maximum(0,np.where(rate>1e-20,cut,-1).max(1))
            end = np.minimum(1,np.where(rate< -1e-20,cut,2).min(1))
            bad[i] = np.any(valid & (end-start>1e-7))
        for i in np.flatnonzero(bad & (area*np.sign(old_area)>0)):
            triangles, _ = self.islands[self.chart[source_ids[i]]]
            if covered(candidate[i],triangles,self.tolerance):
                bad[i] = False
        return bad

    def fit(self, candidate, faces, source, points=None, original_points=None):
        """Constrain each continuous output UV patch to its inherited chart.

        A common affine contraction keeps every shared UV edge joined. Contract
        about a point inside one of the *original* triangles. Thin concave charts
        can require a smaller patch; never borrow texels from a neighbouring chart.
        """
        ancestry = self.chart[source]
        # Occasional isolated inversions are repaired on the same UV wedge as
        # the neighbours, so interpolation remains continuous along shared edges.
        _,vertices,wedges=np.unique(np.column_stack((ancestry.repeat(3),faces.ravel(),candidate.reshape(-1,2))),
                                      axis=0,return_index=True,return_inverse=True)
        xy=candidate.reshape(-1,2)[vertices]
        t=self.source[source]
        area=cross(t[:,1]-t[:,0],t[:,2]-t[:,0])
        refs=np.column_stack((np.zeros(len(area)),np.zeros(len(area)),area))
        corrected=orient(np.column_stack((xy,np.zeros(len(xy)))),wedges.reshape(-1,3),refs,
                         np.zeros(len(xy),dtype=bool))
        candidate=corrected[wedges,:2].reshape(-1,3,2)
        tex = candidate.copy()
        ids = np.unique(np.column_stack((ancestry.repeat(3), tex.reshape(-1,2))),
                        axis=0,return_inverse=True)[1].reshape(-1,3)
        regions = charts(faces, ids)
        bad = self.bad(tex,source)
        if not bad.any():
            return tex, bad
        live = np.unique(regions[bad])
        centers, shifts = {}, {}
        for region in live:
            rows = np.flatnonzero(regions==region)
            if len(rows)==1:
                i=rows[0]
                old=self.source[source[i]]
                choices=[np.roll(old,k,axis=0) for k in range(3)]
                tex[i]=min(choices,key=lambda t:np.linalg.norm(t-candidate[i]))
                bad[i]=False
                continue
            # Prefer a source triangle near the current UV patch centre, weighted
            # by its inradius to avoid collapsing towards a needle-shaped triangle.
            t=self.source[source[rows]]
            centers_in=t.mean(1)
            area=abs(cross(t[:,1]-t[:,0],t[:,2]-t[:,0]))
            radius=area/np.maximum(1e-16,np.linalg.norm(np.roll(t,-1,axis=1)-t,axis=2).sum(1))
            original_center=candidate[rows].mean((0,1))
            i=np.argmin(np.linalg.norm(centers_in-original_center,axis=1)-.5*radius)
            centers[region]=centers_in[i]
            shifts[region]=rows
        # Geometry changes on a folded UV fan need a higher triangle budget.
        # Scaling the whole fan cannot fix the orientation of one of its faces.
        for factor in (.98,.90,.72,.5,.32,.16,.07,.025):
            remaining=np.unique(regions[bad])
            if not len(remaining):
                break
            changed=[]
            for region in remaining:
                rows=shifts[region]
                center=centers[region]
                tex[rows]=center + factor*(candidate[rows]-center)
                changed.extend(rows)
            changed=np.asarray(changed)
            bad[changed]=self.bad(tex[changed],source[changed])
        # A folded native fan can have no injective scaled copy. Try the
        # original chart's local affine map on the surviving world geometry;
        # applying a single map to the entire fan preserves its shared edges.
        if bad.any() and points is not None and original_points is not None:
            for region in np.unique(regions[bad]):
                rows=shifts[region]
                xyz=original_points[source[rows]].reshape(-1,3)
                design=np.column_stack((xyz,np.ones(len(xyz))))
                coeff=np.linalg.lstsq(design,self.source[source[rows]].reshape(-1,2),rcond=None)[0]
                proj=points[faces[rows]] @ coeff[:3]+coeff[3]
                center=centers[region]
                for scale in (1,.8,.5,.2,.05,.01):
                    trial=center+scale*(proj-center)
                    failures=self.bad(trial,source[rows])
                    if not failures.any():
                        tex[rows]=trial
                        bad[rows]=False
                        break
        return tex,bad
