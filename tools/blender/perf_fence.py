"""Generate the C29 fence alternative with Blender 4.2 and audit static atlas colors at gameplay distance."""
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import perf_decimate as decimate
from perf_native import Atlas, locks, orient, reduce_mesh
from perf_collapse import Silhouettes, face_vectors
import perf_sheets as sheets


def reduce_fence():
    from perf_native import SharedWedges, cross
    from perf_uvcheck import Footprints
    from perf_uvfit import fit_shared

    path = decimate.ART / "Props/C29_fence/C29_fence.fbx"
    root, version, mesh = decimate.model(path)
    points, faces, uv, uv_indices, normals, normal_indices, polygons = decimate.geometry(mesh)
    positions, original_indices = np.unique(points, axis=0, return_inverse=True)
    original_faces = original_indices[faces]
    fixed = locks(points, faces, uv_indices)
    references = face_vectors(points, faces)
    atlas = Atlas(original_faces, uv, uv_indices)
    shared = SharedWedges(positions, original_faces, uv_indices, atlas.chart)
    fixed[shared.pins] = True
    target = 1250

    # Lock just the one-ring around surviving source triangles that rotated through 90 degrees.
    for attempt in range(4):
        xyz, triangles, tex, shading, source = reduce_mesh(
            points, faces, uv, uv_indices, normals, normal_indices, target, fixed)
        boundary = {tuple(vertex) for vertex in positions[fixed]}
        pinned = np.array([tuple(vertex) in boundary for vertex in xyz])
        xyz = np.clip(orient(xyz, triangles, references[source], pinned), points.min(0), points.max(0))
        dots = np.einsum("ij,ij->i", references[source], face_vectors(xyz, triangles))
        flipped = dots <= 0
        if not flipped.any():
            break
        near = np.zeros(len(positions), dtype=bool)
        near[original_faces[source[flipped]]] = True
        near[original_faces[np.any(near[original_faces], axis=1)]] = True
        fixed |= near
    else:
        raise ValueError("Fence still has flipped faces after local constraints")

    # A remeshed edge can join two surviving triangles from the same continuous
    # source island. Give both sides identical coordinates before fitting the patch.
    tex, _ = shared.join(xyz, triangles, tex, source)
    tex, invalid = atlas.fit(tex, triangles, source, xyz, points[faces])
    if invalid.any():
        raise ValueError("Fence texture coordinates leave their original UV chart")
    tex, _ = shared.join(xyz, triangles, tex, source)
    footprints = Footprints(path)
    tex, outside = fit_shared(footprints, xyz, triangles, tex, footprints.chart[source])
    _, seam = shared.join(xyz, triangles, tex, source)
    original_uv = uv[uv_indices[source]]
    old_area = cross(original_uv[:, 1] - original_uv[:, 0], original_uv[:, 2] - original_uv[:, 0])
    area = cross(tex[:, 1] - tex[:, 0], tex[:, 2] - tex[:, 0])
    if outside.any() or np.any(seam > 1e-12) or np.any((area*np.sign(old_area) <= 0) & (abs(old_area) > 1e-12)):
        raise ValueError("Fence UV coverage, winding or shared edges changed")
    score = Silhouettes(points, faces).score(triangles, xyz)
    if len(triangles) != target or score < .965:
        raise ValueError(f"Unexpected fence candidate: {len(triangles)} triangles, silhouette IoU {score:.4f}")
    if not np.isfinite(tex).all() or not np.allclose(np.linalg.norm(shading, axis=-1), 1):
        raise ValueError("Invalid fence texture coordinates or corner normals")
    tex_values, tex_ids = np.unique(tex.reshape(-1, 2), axis=0, return_inverse=True)
    normal_values, normal_ids = np.unique(shading.reshape(-1, 3), axis=0, return_inverse=True)
    decimate.save(path, root, version, mesh, points, faces, xyz, triangles,
                  tex_values, tex_ids, normal_values, normal_ids, source, polygons, target, score)


def _world_and_mips(path, points, reduced_points):
    # Read the source node transform even if the submitted candidate is still in memory.
    collections = (bpy.data.objects, bpy.data.meshes, bpy.data.materials, bpy.data.images)
    previous = [set(items) for items in collections]
    try:
        _, meshes, _ = sheets.import_static(path)
        world = sheets.points(meshes)
        if len(world) != len(points):
            raise ValueError(f"Raw FBX and imported vertex counts differ for {path.name}")
        design = np.column_stack((points, np.ones(len(points))))
        transform = np.linalg.lstsq(design, world, rcond=None)[0]
        if not np.allclose(design @ transform, world, atol=max(1e-6, np.ptp(world, axis=0).max()*1e-5)):
            raise ValueError(f"Raw FBX and imported vertex correspondence differs for {path.name}")
        scale, _ = sheets.game_scale(path, np.ptp(world, axis=0), sheets.scene_scales())
        source = world * scale
        reduced = np.column_stack((reduced_points, np.ones(len(reduced_points)))) @ transform * scale
        center = (source.max(0) + source.min(0)) * .5
        material = sheets.atlas_material(path)
        image = next(node.image for node in material.node_tree.nodes if node.type == "TEX_IMAGE")
        width, height = image.size
        pixels = np.empty(width * height * 4, dtype=np.float32)
        image.pixels.foreach_get(pixels)
        level = pixels.reshape(height, width, 4)[:, :, :3].copy()
    finally:
        imported = [item for items, before in zip(collections, previous) for item in set(items) - before]
        bpy.data.batch_remove(ids=imported)

    mips = [level]
    while max(level.shape[:2]) > 1:
        h, w = level.shape[:2]
        if h % 2 or w % 2:
            level = np.pad(level, ((0, h % 2), (0, w % 2), (0, 0)), mode="edge")
        level = (level[::2, ::2] + level[1::2, ::2] + level[::2, 1::2] + level[1::2, 1::2]) * .25
        mips.append(level)
    return source - center, reduced - center, mips


def _sample_atlas(mips, uvs, dx, dy):
    h, w = mips[0].shape[:2]
    footprint = np.maximum(np.linalg.norm(dx * [w, h], axis=1), np.linalg.norm(dy * [w, h], axis=1))
    lod = np.clip(np.log2(np.maximum(footprint, 1e-10)), 0, len(mips) - 1)
    lower = lod.astype(int)
    frac = lod - lower
    rgb = np.zeros((len(uvs), 3))
    for step, fraction in ((0, 1-frac), (1, frac)):
        levels = np.minimum(lower + step, len(mips)-1)
        for k in np.unique(levels):
            rows = np.flatnonzero(levels == k)
            tex = mips[k]
            h, w = tex.shape[:2]
            xy = uvs[rows] * [w, h] - .5
            base = np.floor(xy).astype(int)
            x, y = (base % [w, h]).T
            ax, ay = (xy - base).T
            ax, ay = ax[:, None], ay[:, None]
            nx, ny = (x+1) % w, (y+1) % h
            bottom = (1-ax)*tex[y, x] + ax*tex[y, nx]
            top = (1-ax)*tex[ny, x] + ax*tex[ny, nx]
            rgb[rows] += ((1-ay)*bottom + ay*top) * fraction[rows, None]
    return rgb


def _paint_view(xyz, faces, uv, tree, eye, screen, directions, cull_backfaces, mips, face_pixels=None):
    pixels = np.zeros((len(directions), 4), dtype=np.float32)
    hits, indices, locations = [], [], []
    origin = Vector(eye)
    for pixel, direction in enumerate(directions):
        ray = Vector(direction).normalized()
        point, normal, face, _ = tree.ray_cast(origin, ray)
        if cull_backfaces:
            while point is not None and normal.dot(ray) > 0:
                point, normal, face, _ = tree.ray_cast(point + ray*.000005, ray)
        if point is not None:
            hits.append(pixel)
            indices.append(face)
            locations.append(tuple(point))
    if not hits:
        return pixels
    if face_pixels is not None:
        face_pixels[hits] = indices
    triangles = xyz[faces[indices]]
    a, b = triangles[:, 1]-triangles[:, 0], triangles[:, 2]-triangles[:, 0]
    offset = np.asarray(locations)-triangles[:, 0]
    def dot(x, y):
        return np.einsum("ij,ij->i", x, y)
    aa, ab, bb, ac, bc = dot(a, a), dot(a, b), dot(b, b), dot(a, offset), dot(b, offset)
    determinant = np.maximum(aa*bb - ab*ab, 1e-30)
    s, t = (bb*ac-ab*bc)/determinant, (aa*bc-ab*ac)/determinant
    coords = uv[indices]
    sample = coords[:, 0] + s[:, None]*(coords[:, 1]-coords[:, 0]) + t[:, None]*(coords[:, 2]-coords[:, 0])
    projected = screen[faces[indices]]
    x, y = projected[:, 1]-projected[:, 0], projected[:, 2]-projected[:, 0]
    determinant = x[:, 0]*y[:, 1] - x[:, 1]*y[:, 0]
    determinant = np.where(abs(determinant) < 1e-10, 1e-10, determinant)[:, None]
    a, b = coords[:, 1]-coords[:, 0], coords[:, 2]-coords[:, 0]
    dx = (a*y[:, 1, None] - b*x[:, 1, None])/determinant
    dy = (b*x[:, 0, None] - a*y[:, 0, None])/determinant
    pixels[hits, :3] = _sample_atlas(mips, sample, dx, dy)
    pixels[hits, 3] = 1
    return pixels


def color_review(path, points, faces, source_uv, reduced_points, reduced_faces, reduced_uv,
                 angles=((-34, 40), (34, 40), (146, 40), (-146, 40), (0, 20), (90, 40)), cull_backfaces=True):
    """Compare projected albedo at 11 m, not lighting or ASTC encoder error. UV inputs are (faces,3,2).

    Return yaw, pitch, shared opaque pixel count, silhouette IoU, mean RGB absolute
    difference on 0..255, its 90th percentile, and fraction of pixels over 24.
    """
    source, reduced, mips = _world_and_mips(Path(path), points, reduced_points)
    models = [(xyz, tris, uv, BVHTree.FromPolygons(xyz.tolist(), tris.tolist(), all_triangles=True))
              for xyz, tris, uv in ((source, faces, source_uv), (reduced, reduced_faces, reduced_uv))]
    largest = np.concatenate((source, reduced))
    width, height = sheets.WIDTH, sheets.HEIGHT
    focal = height/(2*np.tan(np.deg2rad(sheets.GAME_FOV/2)))
    results = []
    for yaw, pitch in angles:
        azimuth, elevation = np.deg2rad([yaw, pitch])
        toward = np.array([np.cos(azimuth)*np.cos(elevation), np.sin(azimuth)*np.cos(elevation), np.sin(elevation)])
        forward, eye = -toward, toward*sheets.DISTANCE
        right = np.cross(forward, [0, 0, 1])
        right /= np.linalg.norm(right)
        up = np.cross(right, forward)
        axes = np.column_stack((right, up))
        def project(xyz):
            delta = xyz - eye
            return focal*(delta @ axes)/np.maximum(.01, delta @ forward)[:, None]
        projected = project(largest)
        lo = np.maximum(np.floor(projected.min(0)).astype(int)-2, [-width//2, -height//2])
        hi = np.minimum(np.ceil(projected.max(0)).astype(int)+2, [width//2, height//2])
        if np.any(hi <= lo):
            raise ValueError(f"Model outside the viewport at {yaw}, {pitch}")
        xx, yy = np.meshgrid(np.arange(lo[0], hi[0], .5)+.25, np.arange(lo[1], hi[1], .5)+.25)
        directions = (forward + (xx[..., None]*right + yy[..., None]*up)/focal).reshape(-1, 3)
        images = []
        for xyz, tris, uv, tree in models:
            pixels = _paint_view(xyz, tris, uv, tree, eye, project(xyz), directions, cull_backfaces, mips)
            image = pixels.reshape(*xx.shape, 4)
            image = (image[::2, ::2] + image[1::2, ::2] + image[::2, 1::2] + image[1::2, 1::2])*.25
            rgb = np.clip(image[:, :, :3]/np.maximum(image[:, :, 3, None], .25), 0, 1)
            image[:, :, :3] = np.where(rgb <= .0031308, 12.92*rgb, 1.055*rgb**(1/2.4)-.055)
            images.append(image)
        original, candidate = images
        shared = (original[:, :, 3] >= .75) & (candidate[:, :, 3] >= .75)
        if not shared.any():
            raise ValueError(f"No overlapping opaque pixels at {yaw}, {pitch}")
        first, second = original[:, :, 3] > .5, candidate[:, :, 3] > .5
        iou = np.count_nonzero(first & second)/np.count_nonzero(first | second)
        error = abs(original[:, :, :3][shared]-candidate[:, :, :3][shared]).mean(axis=1)*255
        results.append((yaw, pitch, int(shared.sum()), iou, float(error.mean()),
                        float(np.percentile(error, 90)), float(np.mean(error > 24))))
    return results


if __name__ == "__main__":
    reduce_fence()
