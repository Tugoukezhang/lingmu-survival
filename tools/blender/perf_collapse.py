"""Endpoint quadric edge collapse for the static Tripo meshes in the P13 review.

Work on geometric positions, with independent original UV/normal indices per corner.
A UV wedge can follow the existing edge on its own chart or travel with its original
UV. It can never take the UV of a different wedge. Open geometric edges contract
only along the same boundary. Each accepted edge must satisfy the manifold link
condition and preserve the surviving faces' original winding.
"""
import numpy as np
from itertools import product


def edge_tables(faces, uv_ids):
    size = int(faces.max()) + 1
    tails = faces.ravel()
    heads = np.roll(faces, -1, axis=1).ravel()
    order = (np.minimum(tails, heads) * size + np.maximum(tails, heads)).argsort(kind="stable")
    edges = np.column_stack((np.minimum(tails, heads)[order], np.maximum(tails, heads)[order]))
    starts = np.r_[0, np.flatnonzero(np.any(edges[1:] != edges[:-1], axis=1)) + 1]
    counts = np.diff(np.r_[starts, len(edges)])
    a = uv_ids.ravel()
    b = np.roll(uv_ids, -1, axis=1).ravel()
    uv_edges = np.column_stack((np.where(tails < heads, a, b), np.where(tails < heads, b, a)))[order]
    seam = counts != 2
    pairs = starts[~seam]
    seam[~seam] = np.any(uv_edges[pairs] != uv_edges[pairs + 1], axis=1)
    return edges[starts], counts, seam, order[starts] // 3


def face_vectors(points, faces):
    a, b, c = points[faces].transpose(1, 0, 2)
    return np.cross(b - a, c - a)


def uv_area(coords):
    a, b, c = coords
    return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])


def quadrics(points, faces, edges, counts, owners):
    normals = face_vectors(points, faces)
    lengths = np.linalg.norm(normals, axis=1)
    unit = normals / np.maximum(lengths[:, None], 1e-30)
    planes = np.column_stack((unit, -np.einsum("ij,ij->i", unit, points[faces[:, 0]])))
    accum = np.zeros((len(points), 4, 4))
    outer = planes[:, :, None] * planes[:, None, :]
    for vertices in faces.T:
        np.add.at(accum, vertices, outer)
    # Point quadrics accumulate the displacement of all vertices represented by
    # an endpoint. A near-planar, closed leaf otherwise costs almost nothing to
    # shrink sideways even though its screen coverage changes dramatically.
    for axis in range(3):
        plane = np.zeros((len(points), 4))
        plane[:, axis], plane[:, 3] = 1, -points[:, axis]
        accum += 0.55 * plane[:, :, None] * plane[:, None, :]
    # Projected contours on a nearly flat double-sided leaf need an error
    # term as well as its two almost coplanar surface quadrics.
    left, right = faces.ravel(), np.roll(faces,-1,axis=1).ravel()
    key = np.minimum(left,right)*len(points) + np.maximum(left,right)
    order = key.argsort(kind="stable")
    starts = np.r_[0,np.flatnonzero(np.diff(key[order]))+1]
    pair = starts[counts==2]
    other = order[pair+1]//3
    selected = edges[counts==2]
    first = order[pair]//3
    for view in ((1,0,0),(0,1,0),(0,0,1),(1,1,1),(1,-1,1),(-1,1,1),(-1,-1,1)):
        dot = unit @ np.array(view)
        outline = dot[first]*dot[other] <= 0
        contour = selected[outline]
        n = np.cross(points[contour[:,1]]-points[contour[:,0]],view)
        n /= np.maximum(1e-30,np.linalg.norm(n,axis=1)[:,None])
        plane = np.column_stack((n,-np.einsum("ij,ij->i",n,points[contour[:,0]])))
        quadric = 5 * plane[:,:,None]*plane[:,None,:]
        for vertices in contour.T:
            np.add.at(accum,vertices,quadric)
    boundary = edges[counts == 1]
    if len(boundary):
        tangent = points[boundary[:, 1]] - points[boundary[:, 0]]
        n = np.cross(tangent, unit[owners[counts == 1]])
        n /= np.maximum(np.linalg.norm(n, axis=1)[:, None], 1e-30)
        plane = np.column_stack((n, -np.einsum("ij,ij->i", n, points[boundary[:, 0]])))
        penalty = 16 * plane[:, :, None] * plane[:, None, :]
        for vertices in boundary.T:
            np.add.at(accum, vertices, penalty)
    return accum, unit


def component_extrema(points, edges, sparse=False):
    parent = list(range(len(points)))
    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    for a, b in edges.tolist():
        parent[find(a)] = find(b)
    groups = {}
    for i in range(len(parent)):
        groups.setdefault(find(i), []).append(i)
    directions = np.array([v for v in product((-1, 0, 1), repeat=3) if any(v)], dtype=float)
    anchors = set()
    for group in groups.values():
        if sparse:
            vertices=points[group]
            a=np.argmax(np.linalg.norm(vertices-vertices.mean(0),axis=1))
            b=np.argmax(np.linalg.norm(vertices-vertices[a],axis=1))
            axis=vertices[b]-vertices[a]
            perpendicular=np.cross(vertices-vertices[a],axis)
            c=np.argmax(np.linalg.norm(perpendicular,axis=1))
            normal=perpendicular[c]
            depth=(vertices-vertices[a]) @ normal
            side=perpendicular @ normal
            anchors.update(group[i] for i in (a,b,c,side.argmin(),depth.argmin(),depth.argmax()))
            continue
        projected = points[group] @ directions.T
        anchors.update(group[i] for i in projected.argmax(axis=0))
    return list(anchors)


class Silhouettes:
    """Fixed orthographic samples in FBX local space, normalized to the original.
    Rasterize triangle spans with a row difference array; interior holes count.
    """
    def __init__(self, points, faces):
        self.samples = []
        for direction in [(1,0,0), (0,1,0), (0,0,1), (1,1,1), (1,-1,1), (-1,1,1), (-1,-1,1)]:
            view = np.asarray(direction, dtype=float)
            view /= np.linalg.norm(view)
            right = np.cross(view, (0,0,1) if view[2] < .9 else (0,1,0))
            right /= np.linalg.norm(right)
            basis = np.column_stack((right, np.cross(view, right)))
            projected = points @ basis
            scale = 124 / max(np.ptp(projected, axis=0))
            origin = 2.25 - projected.min(axis=0) * scale
            xy = projected * scale + origin
            self.samples.append((xy, self.mask(xy, faces), basis*scale, origin))

    @staticmethod
    def mask(xy, faces):
        triangles = xy[faces]
        y = triangles[:, :, 1]
        low, high = np.ceil(y.min(1)).astype(int), np.ceil(y.max(1)).astype(int)
        count = high - low
        ids = np.repeat(np.arange(len(faces)), count)
        rows = np.arange(len(ids)) - np.repeat(np.cumsum(count) - count - low, count)
        tri = triangles[ids]
        a, b = tri[:, :, 1], np.roll(tri[:, :, 1], -1, axis=1)
        x = tri[:, :, 0]
        inside = (np.minimum(a, b) <= rows[:, None]) & (rows[:, None] < np.maximum(a, b))
        intersections = x + ((rows[:, None] - a) / np.where(a == b, 1, b-a)) * (np.roll(x, -1, axis=1)-x)
        left = np.ceil(np.where(inside, intersections, 999).min(1)).astype(int)
        right = np.ceil(np.where(inside, intersections, -999).max(1)).astype(int)
        valid = right > left
        delta = np.zeros((128, 129), dtype=int)
        np.add.at(delta, (rows[valid], left[valid]), 1)
        np.add.at(delta, (rows[valid], right[valid]), -1)
        return np.cumsum(delta[:, :128], axis=1) > 0

    def score(self, faces, points=None):
        scores = []
        for xy, source, basis, origin in self.samples:
            if points is not None:
                xy = np.clip(points @ basis + origin, 0, 127)
            after = self.mask(xy, faces)
            scores.append(np.count_nonzero(source & after) / max(1, np.count_nonzero(source | after)))
        return min(scores)

    def protect_difference(self, current, previous, locked):
        """Pin sparse surface samples in the parts that vanish in a trial view."""
        available=np.unique(previous)
        available=available[~locked[available]]
        pins=set()
        for xy, source, _, _ in self.samples:
            trial=self.mask(xy,current)
            union=np.count_nonzero(source|trial)
            if np.count_nonzero(source&trial) >= .967 * max(1,union):
                continue
            changed=(source!=trial)
            padded=np.pad(changed,2)
            near=np.logical_or.reduce([padded[i:i+128,j:j+128] for i in range(5) for j in range(5)])
            sx,sy=np.clip(np.rint(xy[available]).astype(int),0,127).T
            picked=available[near[sy,sx]]
            if len(picked):
                cells=(xy[picked]//5).astype(int)
                _,first=np.unique(cells,axis=0,return_index=True)
                pins.update(picked[first])
        return list(pins)


def simplify(points, triangles, uv_values, uv_indices, normal_indices, goal, refine=False,
             texture_error=None, min_overlap=.950, boundary_tolerance=None, uv_guard=None, preserve_vertices=(),
             seam_info=None):
    # Identical 3-D positions split by FBX export must contract together on both
    # sides of a seam. Keep all the UV and split normal wedges independent.
    points, remap = np.unique(points, axis=0, return_inverse=True)
    faces = remap[triangles].copy()
    uv = uv_indices.copy()
    normals = normal_indices.copy()
    original = np.arange(len(faces))
    span = np.max(np.ptp(points, axis=0))
    p = (points - points.mean(axis=0)) / max(span, 1e-15)
    if texture_error is not None:
        limit_squared=np.broadcast_to(texture_error,(len(faces),)).astype(float)**2
        limit_squared=limit_squared.tolist()
        corner_uv=uv_values[uv_indices]
        uv_basis=corner_uv[:,1:]-corner_uv[:,:1]
        valid=abs(np.linalg.det(uv_basis))>1e-12
        matrix=np.zeros((len(faces),2,3))
        matrix[valid]=np.linalg.solve(uv_basis[valid],(p[faces[:,1:]]-p[faces[:,:1]])[valid])
        offset=p[faces[:,0]]-np.einsum("fi,fij->fj",corner_uv[:,0],matrix)
        # Predict a texture sample's world position from the source face's local
        # UV parameterization. This catches dark wood/bright stripe stretching
        # even if every UV stays inside the right texture island.
        param=np.concatenate((matrix,offset[:,None,:]),axis=1).reshape(-1,9).tolist()
    h = np.column_stack((p, np.ones(len(p))))
    edges, counts, seams, owners = edge_tables(faces, uv)
    q, reference = quadrics(p, faces, edges, counts, owners)
    locked = np.zeros(len(points), dtype=bool)
    locked[component_extrema(p, edges)] = True
    if len(preserve_vertices):
        locked[np.asarray(preserve_vertices,dtype=int)] = True
    # Retain pre-existing singularities and any zero-area source faces verbatim.
    singular = np.zeros(len(points), dtype=bool)
    singular[edges[counts > 2]] = True
    bd = np.bincount(edges[counts == 1].ravel(), minlength=len(points))
    singular[(bd != 2) & (bd != 0)] = True
    singular[faces[np.linalg.norm(reference, axis=1) < 0.5]] = True
    locked |= singular
    silhouettes = Silhouettes(p, faces)
    last_good = (faces, uv, normals, original)
    previous_q=q.copy() if refine else None
    retries=0
    next_check = .90 * len(faces)
    keep = np.ones(len(faces), dtype=bool)
    while len(faces) > goal:
        edges, counts, seams, owners = edge_tables(faces, uv)
        border = np.zeros(len(p), dtype=bool)
        border[edges[counts == 1]] = True
        on_seam = np.zeros(len(p), dtype=bool)
        on_seam[edges[seams]] = True
        # Never leave a seam through an interior edge, or leave an open boundary.
        blocked = locked[edges] | (border[edges] & (counts[:, None] != 1))
        blocked |= on_seam[edges] & ~seams[:, None]
        blocked[singular[edges].any(axis=1)] = True
        total = q[edges[:, 0]] + q[edges[:, 1]]
        target_h = h[edges[:, ::-1]]
        cost = np.einsum("eai,eij,eaj->ea", target_h, total, target_h)
        cost += 0.10 * np.sum((p[edges[:, 0]] - p[edges[:, 1]]) ** 2, axis=1)[:, None]
        cost[blocked] = np.inf
        candidates = np.flatnonzero(np.isfinite(cost.ravel()))
        candidates = candidates[np.argsort(cost.ravel()[candidates], kind="stable")]
        desired = max(1, len(faces) // 16)
        stars = [set() for _ in range(len(p))]
        boundary_neighbors = {}
        for a, b in edges[counts == 1].tolist():
            boundary_neighbors.setdefault(a, set()).add(b)
            boundary_neighbors.setdefault(b, set()).add(a)
        for fi, (a, b, c) in enumerate(faces.tolist()):
            stars[a].add(fi)
            stars[b].add(fi)
            stars[c].add(fi)
        busy = np.zeros(len(p), dtype=bool)
        keep = np.ones(len(faces), dtype=bool)
        # Lists of scalars are considerably cheaper than tiny numpy temporaries in
        # the local topological and orientation checks.
        fs, us, ns = faces.tolist(), uv.tolist(), normals.tolist()
        xyz, uvxy = p.tolist(), uv_values.tolist()
        ref = reference[original].tolist()
        if seam_info is not None:
            face_chart = seam_info[0][original].tolist()
            cuts = seam_info[1]
        removed = 0
        for candidate in candidates.tolist():
            ei, direction = divmod(candidate, 2)
            a, b = edges[ei]
            if direction:
                a, b = b, a
            if busy[a] or busy[b]:
                continue
            left, right = stars[a], stars[b]
            incident = left & right
            if not 1 <= len(incident) <= 2:
                continue
            if len(incident) == 1 and boundary_neighbors[a] & boundary_neighbors[b]:
                continue  # Closing the last three border edges would fill a hole.
            if boundary_tolerance is not None and len(incident)==1:
                adjacent=boundary_neighbors[a]-{b}
                if len(adjacent)!=1:
                    continue
                endpoint=p[next(iter(adjacent))]
                chord=p[b]-endpoint
                t=np.clip(np.dot(p[a]-endpoint,chord)/max(np.dot(chord,chord),1e-30),0,1)
                if np.linalg.norm(p[a]-endpoint-t*chord)>boundary_tolerance:
                    continue
            around_a = {i for fi in left for i in fs[fi]}
            around_b = {i for fi in right for i in fs[fi]}
            opposite = {i for fi in incident for i in fs[fi]}
            if around_a & around_b != opposite or len(left | right) == len(incident):
                continue
            if len(incident) == 2 and any(set(fs[i]) <= opposite for i in left - incident) and any(
                set(fs[i]) <= opposite for i in right - incident
            ):
                continue  # The last four faces of a tetrahedron.
            links, normal_links = {}, {}
            for fi in incident:
                ia, ib = fs[fi].index(a), fs[fi].index(b)
                ua, ub = us[fi][ia], us[fi][ib]
                if ua in links and links[ua] != ub:
                    break
                links[ua] = ub
                normal_links[(ua, ns[fi][ia])] = ns[fi][ib]
            else:
                if seam_info is not None:
                    # Removing (a,b,o) creates a NEW adjacency between the old
                    # (a,o) and (b,o) faces. Checking each saved wedge alone
                    # does not detect two different UVs at that shared edge.
                    compatible=True
                    for mid in incident:
                        other=next(v for v in fs[mid] if v!=a and v!=b)
                        near=stars[other]-incident
                        for lface in left & near:
                            luv=us[lface]; lvs=fs[lface]
                            old=luv[lvs.index(a)]
                            pair=(links.get(old,old),luv[lvs.index(other)])
                            for rface in right & near:
                                c=face_chart[lface]
                                if c!=face_chart[rface] or (c,min(b,other),max(b,other)) in cuts:
                                    continue
                                ruv=us[rface]; rvs=fs[rface]
                                if pair!=(ruv[rvs.index(b)],ruv[rvs.index(other)]):
                                    compatible=False
                                    break
                            if not compatible: break
                        if not compatible: break
                    if not compatible:
                        continue
                changes = []
                # A seam may shorten on its own chart. Reject concave cuts that
                # would expand the local UV fan across the outside of its island.
                area_delta = {}
                if on_seam[a]:
                    for fi in incident:
                        key = us[fi][fs[fi].index(a)]
                        area_delta[key] = area_delta.get(key, 0) - abs(uv_area([uvxy[j] for j in us[fi]]))
                for fi in left - incident:
                    face, ids = fs[fi], us[fi]
                    i = face.index(a)
                    x, y, z = xyz[b]
                    u, v, w = xyz[face[(i + 1) % 3]]
                    j, k, l = xyz[face[(i + 2) % 3]]
                    u, v, w, j, k, l = u-x, v-y, w-z, j-x, k-y, l-z
                    nx, ny, nz = v*l-w*k, w*j-u*l, u*k-v*j
                    ox, oy, oz = ref[fi]
                    if nx*ox + ny*oy + nz*oz <= 1e-17:
                        break
                    old = ids[i]
                    new = links.get(old, old)
                    if texture_error is not None:
                        ux,uy=uvxy[new]
                        ax,ay,az,bx,by,bz,px,py,pz=param[original[fi]]
                        dx,dy,dz=ux*ax+uy*bx+px-x,ux*ay+uy*by+py-y,ux*az+uy*bz+pz-z
                        if dx*dx+dy*dy+dz*dz > limit_squared[original[fi]]:
                            break
                    if new != old:
                        c1, c2 = uvxy[ids[(i + 1) % 3]], uvxy[ids[(i + 2) % 3]]
                        before = uv_area((uvxy[old], c1, c2))
                        after = uv_area((uvxy[new], c1, c2))
                        if abs(before) > 1e-15 and before * after <= 0:
                            break
                        if uv_guard is not None and not uv_guard(original[fi],new,ids[(i+1)%3],ids[(i+2)%3]):
                            break
                        if on_seam[a]:
                            area_delta[old] = area_delta.get(old, 0) + abs(after) - abs(before)
                    changes.append((fi, i, new, normal_links.get((old, ns[fi][i]), ns[fi][i])))
                else:
                    if any(delta > 1e-13 for delta in area_delta.values()):
                        continue
                    for fi, i, new, normal in changes:
                        fs[fi][i], us[fi][i], ns[fi][i] = int(b), new, normal
                    for fi in incident:
                        keep[fi] = False
                    q[b] += q[a]
                    busy[list(around_a | around_b)] = True
                    removed += len(incident)
                    if len(faces) - removed <= goal or removed >= desired:
                        break
        if not removed:
            break
        faces = np.asarray(fs)[keep]
        uv = np.asarray(us)[keep]
        normals = np.asarray(ns)[keep]
        original = original[keep]
        if len(faces) <= max(goal, next_check):
            if silhouettes.score(faces) < min_overlap:
                if refine and retries<18:
                    pins=silhouettes.protect_difference(faces,last_good[0],locked)
                    if pins:
                        locked[pins]=True
                        faces,uv,normals,original=last_good
                        q=previous_q.copy()
                        next_check=.90*len(faces)
                        retries+=1
                        continue
                faces, uv, normals, original = last_good
                break
            last_good = faces, uv, normals, original
            if refine:
                previous_q=q.copy()
            next_check = .86 * len(faces)
    if last_good[0] is not faces and silhouettes.score(faces) < min_overlap:
        faces, uv, normals, original = last_good
    used, indices = np.unique(faces.ravel(), return_inverse=True)
    return points[used], indices.reshape((-1, 3)), uv, normals, original
