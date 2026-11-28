"""Rebuild the welded C39 pine. Run with Blender 4.2 -b --factory-startup -P this_file.

The default run also writes D:/ClaudeTools/trees/pine_check2.png. Pass
-- --assets-only to skip rendering, or -- --memory-preview to render without saving.
"""

import json
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import split_tree as split


FBX = Path(split.PROPS_DIR) / "T02_pine_trunk" / "T02_pine_trunk.fbx"
JSON = Path(split.TREES_JSON_DIR) / "pine_canopy.json"
CHECK = Path(split.CHECK_DIR) / "pine_check2.png"
SIDES = 10
ROOT_LEVELS = (0.032, 0.055, 0.115)
COUNTS = (4, 4, 4, 3, 3, 1)
# Inside a single original trunk UV island, with a filtering margin on all sides.
# Coordinates are measured on a 512-wide, top-down thumbnail of the 4096 atlas.
U0, U1 = 318 / 512, 334 / 512
V0, V1 = 1 - 415 / 512, 1 - 375 / 512


def measure_root(points, bark_faces, floor, height):
    """Measure the exposed stem axis and sample the actual buttresses on radial rays."""
    bark = BVHTree.FromPolygons(points, bark_faces)
    shoulder = floor + 0.115 * height
    section = []
    for polygon in bark_faces:
        for a, b in zip(polygon, polygon[1:] + polygon[:1]):
            p, q = points[a], points[b]
            if min(p.z, q.z) <= shoulder < max(p.z, q.z):
                section.append(p.lerp(q, (shoulder - p.z) / (q.z - p.z)))
    xy = np.array(section)[:, :2]
    axis = (xy.min(axis=0) + xy.max(axis=0)) / 2
    directions = [Vector((math.cos(i * math.tau / SIDES),
                          math.sin(i * math.tau / SIDES), 0)) for i in range(SIDES)]
    profiles = []
    for level in ROOT_LEVELS:
        origin = (*axis, floor + level * height)
        rays = [bark.ray_cast(origin, direction, 0.23 * height)[3] for direction in directions]
        good = [r for r in rays if r is not None]
        if len(good) < SIDES // 2:
            raise ValueError(f"Too few bark hits at root level {level}: {rays}")
        profiles.append(np.array([r if r is not None else np.median(good) for r in rays]))
    return axis, directions, profiles


def canopy_clusters(source, indices, points, axis, floor, height):
    # Pair a broad skirt and an inner shoulder in each of the three original whorls.
    verts = {v for i in indices for v in source.data.polygons[i].vertices}
    leaves = np.array([points[v] for v in sorted(verts)])
    levels = (leaves[:, 2] - floor) / height
    bounds = (0.15, 0.37, 0.49, 0.625, 0.735, 0.875, 1.001)
    clusters = []
    for i, count in enumerate(COUNTS):
        layer = leaves[(levels >= bounds[i]) & (levels < bounds[i + 1])]
        offsets = layer[:, :2] - axis
        angle = np.arctan2(offsets[:, 1], offsets[:, 0])
        phase = math.radians(18 + i * 36)
        step = math.tau / count
        sectors = np.floor(((angle - phase + step / 2) % math.tau) / step).astype(int)
        width = np.percentile(np.linalg.norm(offsets, axis=1), 95)
        # The lowest needles hang off the skirt. Fit the ring to the foliage above
        # those tips so the spheres leave the original exposed root visible.
        z = float(np.percentile(layer[:, 2], 80 if i == 0 else 50))
        if count == 1:
            # Seat the apical sphere low in the last band, under the needle tip.
            z = layer[:, 2].min() + 0.12 * np.ptp(layer[:, 2])
        for j in range(count):
            theta = phase + j * step
            offset = 0.46 * width if count > 1 else 0.0
            center = np.array([axis[0] + offset * math.cos(theta),
                               axis[1] + offset * math.sin(theta), z])
            radius = 0.80 * np.linalg.norm(layer[sectors == j] - center, axis=1).max()
            clusters.append((center, radius))
    return clusters


def build_trunk(source, axis, directions, profiles, floor, height):
    verts, faces, uvs = [], [], []
    inverse = source.matrix_world.inverted()
    base = Vector((*axis, floor))
    up = Vector((0, 0, 1))

    def vertex(world):
        verts.append(inverse @ world)
        return len(verts) - 1

    def face(ids, coords):
        faces.append(ids)
        uvs.append([(U0 + u * (U1 - U0), V0 + v * (V1 - V0)) for u, v in coords])

    def quad(low, high, i, u, du, v, end_v):
        j = (i + 1) % len(low)
        face((low[i], low[j], high[j], high[i]),
             ((u, v), (u + du, v), (u + du, end_v), (u, end_v)))

    def stem_ring(z, radii):
        return [vertex(base + up * (z * height) + d * r) for d, r in zip(directions, radii)]

    def bark_course(lower, upper, z0, z1, openings=()):
        # Span the bark patch across two adjacent panels before repeating it.
        for i in range(SIDES):
            if i not in openings:
                quad(lower, upper, i, (i % 2) / 2, 0.5, z0 / 0.88, z1 / 0.88)

    base_radius = float(np.median(profiles[-1]))

    def radii(z):
        return [base_radius * ((0.88 - z) / (0.88 - 0.115)) ** 0.72] * SIDES

    def branch(socket, side, z, radius, length, whorl):
        angle = (side + 0.5) * math.tau / SIDES
        out = Vector((math.cos(angle), math.sin(angle), 0))
        tangent = up.cross(out)
        drift = math.sin(1.8 * side + whorl) * 0.12
        start = base + up * (height * z) + out * radius * math.cos(math.pi / SIDES)
        thick = 0.29 * radius
        previous, last_t = socket, 0
        for t, taper, rise in ((0.29, 0.94, 0.08), (0.70, 0.60, 0.24), (0.92, 0.27, 0.37)):
            center = start + length * (out * t + up * rise + tangent * drift * t * t)
            ring = [vertex(center + (tangent * x + up * y) * thick * taper)
                    for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            for i in range(4):
                quad(previous, ring, i, i / 4, 0.25, last_t, t)
            previous, last_t = ring, t
        tip = vertex(start + length * (out + up * 0.45 + tangent * drift))
        for i in range(4):
            face((previous[i], previous[(i + 1) % 4], tip),
                 ((i / 4, last_t), ((i + 1) / 4, last_t), ((i + 0.5) / 4, 1)))

    ring = stem_ring(0, profiles[0] + 0.35 * np.maximum(0, profiles[0] - profiles[1]))
    face(tuple(reversed(ring)), [(0.5 + d.x * 0.45, 0.5 + d.y * 0.45)
                                 for d in reversed(directions)])
    z = 0
    for end_z, profile in zip(ROOT_LEVELS, profiles):
        next_ring = stem_ring(end_z, profile)
        bark_course(ring, next_ring, z, end_z)
        ring, z = next_ring, end_z

    for whorl, (center_z, count, reach) in enumerate((
        (0.185, 4, 0.196), (0.302, 3, 0.167), (0.431, 4, 0.150),
        (0.550, 3, 0.122), (0.667, 3, 0.099), (0.796, 3, 0.065),
    )):
        radius = radii(center_z)[0]
        half = 0.36 * radius / height
        low_z, high_z = center_z - half, center_z + half
        low, high = stem_ring(low_z, radii(low_z)), stem_ring(high_z, radii(high_z))
        bark_course(ring, low, z, low_z)
        slots = [(round(j * SIDES / count) + whorl * 3) % SIDES for j in range(count)]
        bark_course(low, high, low_z, high_z, slots)
        for side in slots:
            j = (side + 1) % SIDES
            length = height * reach * (1 + 0.06 * math.sin(side * 2.3))
            branch([low[side], low[j], high[j], high[side]], side, center_z, radius, length, whorl)
        ring, z = high, high_z
    tip = vertex(base + up * (0.88 * height))
    for i in range(SIDES):
        u = (i % 2) / 2
        face((ring[i], ring[(i + 1) % SIDES], tip),
             ((u, z / 0.88), (u + 0.5, z / 0.88), (u + 0.25, 1)))

    mesh = bpy.data.meshes.new("rebuilt_pine")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    uv = mesh.uv_layers.new(name=source.data.uv_layers.active.name)
    for poly, coords in zip(mesh.polygons, uvs):
        poly.use_smooth = poly.index != 0
        for loop, coord in zip(poly.loop_indices, coords):
            uv.data[loop].uv = coord
    return mesh


def validate(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    try:
        if len(split.connected_components(bm)) != 1 or any(
            not e.is_manifold or not e.is_contiguous for e in bm.edges
        ) or any(not v.is_manifold for v in bm.verts):
            raise ValueError("Trunk and branches must be a single closed, consistently wound surface")
        if bm.calc_volume(signed=True) <= 0 or min(f.calc_area() for f in bm.faces) <= 1e-12:
            raise ValueError("Inverted or degenerate geometry")
    finally:
        bm.free()
    obj.data.calc_loop_triangles()
    return len(obj.data.polygons), len(obj.data.loop_triangles)


def preview(original, trunk, clusters, center, span, save=True):
    sc, cam = split.setup_render_scene(center, span * 3)
    sc.render.resolution_x, sc.render.resolution_y = 1440, 960
    sc.render.resolution_percentage = 100
    sc.cycles.samples = 24
    sc.cycles.use_denoising = True
    cam.location = (0, -4 * span, 0)
    cam.rotation_euler = (math.pi / 2, 0, 0)
    mat = split.make_translucent_sphere_mat()
    spheres = []
    for c, r in clusters:
        bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=16, radius=r, location=c)
        ball = bpy.context.object
        ball.data.materials.append(mat)
        for p in ball.data.polygons:
            p.use_smooth = True
        spheres.append(ball)
    for col, objects in enumerate(([original], [trunk], [trunk, *spheres])):
        for row, yaw in enumerate((0, -math.pi / 2)):
            move = Matrix.Translation(((col - 1) * span, 0, (0.5 - row) * span))
            view = move @ Matrix.Rotation(yaw, 4, "Z") @ Matrix.Translation(-center)
            for obj in objects:
                copy = obj.copy()
                sc.collection.objects.link(copy)
                copy.matrix_world = view @ obj.matrix_world
    for obj in [original, trunk, *spheres]:
        obj.hide_render = True
    sc.render.filepath = str(CHECK)
    bpy.ops.render.render(write_still=save)


def main():
    fbx_path = split.MODELS["pine"]["fbx"]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    if len(meshes) != 1:
        raise ValueError("Expected one original pine mesh")
    mesh_obj = meshes[0]
    mw = mesh_obj.matrix_world.copy()
    points = [mw @ v.co for v in mesh_obj.data.vertices]
    lo, hi = (Vector(fn(np.asarray(points), axis=0)) for fn in (np.min, np.max))
    height = hi.z - lo.z

    # foreach_get avoids turning 67 million RGBA values into Python float objects.
    img = bpy.data.images.load(split.find_texture_file(fbx_path), check_existing=True)
    w, h = img.size
    pixels = np.empty((h, w, 4), dtype=np.float32)
    img.pixels.foreach_get(pixels.ravel())
    patch = pixels[int(V0*h):int(V1*h)+1, int(U0*w):int(U1*w)+1]
    if not np.all((patch[..., 0] > patch[..., 1]) & (patch[..., 1] > patch[..., 2])):
        raise ValueError("Atlas UV rectangle includes non-bark texels")
    bark, foliage, _, _ = split.classify_faces(mesh_obj, pixels[..., :3], w, h, height)
    del patch, pixels
    bark_faces = [list(mesh_obj.data.polygons[i].vertices) for i in sorted(bark)]
    axis, directions, profiles = measure_root(points, bark_faces, lo.z, height)
    clusters = canopy_clusters(mesh_obj, foliage, points, axis, lo.z, height)
    spec = {"key": "pine", "height": round(height, 4), "clusters": [
        {"c": split.blender_to_unity_local(c), "r": round(float(r), 4)} for c, r in clusters
    ]}
    original = mesh_obj.copy()
    bpy.context.collection.objects.link(original)
    old_name = original.data.name
    original.data.name = old_name + "_reference"
    mesh = build_trunk(mesh_obj, axis, directions, profiles, lo.z, height)
    mesh.name = old_name
    for material in mesh_obj.data.materials:
        mesh.materials.append(material)
    mesh_obj.data = mesh
    texture = split.find_texture_file(str(FBX))
    split.rebind_texture_for_render(mesh_obj, bpy.data.images.load(texture, check_existing=False))
    faces, triangles = validate(mesh_obj)

    bpy.ops.object.select_all(action="DESELECT")
    mesh_obj.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=str(FBX),
        use_selection=True,
        path_mode="RELATIVE",
        embed_textures=False,
        axis_forward="-Z",
        axis_up="Y",
        apply_scale_options="FBX_SCALE_ALL",
        bake_anim=False,
    )
    with JSON.open("w", encoding="utf-8") as f:
        json.dump(spec, f, indent=2)
        f.write("\n")
    # Check the delivered mesh in the same local frame used by Unity's mesh swap.
    bpy.ops.import_scene.fbx(filepath=str(FBX))
    imported, = [o for o in bpy.context.selected_objects if o.type == "MESH"]
    if validate(imported) != (faces, triangles) or not np.allclose(
        mw, imported.matrix_world, atol=1e-5
    ):
        raise ValueError("FBX round trip changed topology or the original transform")
    expected_xyz = [v.co[:] for v in mesh_obj.data.vertices]
    actual_xyz = [v.co[:] for v in imported.data.vertices]
    if not np.allclose(actual_xyz, expected_xyz, atol=1e-5):
        raise ValueError("FBX round trip changed mesh-local coordinates")
    delivered = json.loads(JSON.read_text(encoding="utf-8"))
    if delivered != spec:
        raise ValueError("Canopy JSON round trip failed")
    # Use the rounded data read by the game, plus the reimported FBX, for the sheet.
    display_clusters = []
    for cluster in delivered["clusters"]:
        x, y, z = cluster["c"]
        display_clusters.append(((x, z, y), cluster["r"]))
    mesh_obj.hide_render = True
    print(f"Pine: {faces} faces, {triangles} triangles, axis={axis}, H={height:.6f}, rings={COUNTS}")
    if "--assets-only" not in sys.argv:
        preview(original, imported, display_clusters, (lo + hi) * 0.5, height * 1.18,
                save="--memory-preview" not in sys.argv)


if __name__ == "__main__":
    main()
