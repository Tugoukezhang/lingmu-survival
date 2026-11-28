"""Split Tripo tree/bush FBX models into trunk-only FBX meshes + leaf-cluster JSONs.

Separation method (texture-color + connected-component hybrid):
  1. Load the sibling Textures/* image and sample each face's RGB/HSV at its UV
     centroid and corner-midpoint UVs.
  2. Classify faces as bark-colored when hue < 44 deg (red-orange-brown) and
     R > G + 0.03, excluding bright-red fruit (hue < 16 deg and R - G > 0.35).
  3. Build face-connected mesh components (islands):
     - Disconnected mesh (e.g. broadleaf `tree`, where trunk/branches are separate
       components from leaf cards): any component with >= 30 faces, bark fraction
       >= 0.70, and median hue >= 16 deg is kept 100% intact (preserving dark/mossy
       spots on the bark without punching holes); all other components are split
       out (canopy leaves, fruits, and ground grass below 0.12 * height).
     - Welded mesh (e.g. `pine`, where needle skirts are fused to the trunk):
       strip non-bark faces per-face and discard tiny stray islands (< 8 faces).
     - For `bush` (JSON only, no trunk FBX exported), exclude bark stems and the
       ground grass disc/tufts (components with max Z < 0.125 * height), and
       cluster all remaining upper foliage (leaves, blossoms, berries).

Clustering & radius:
  - Broadleaf `tree`: area-weighted k-means (k = 8, within 7-10).
  - Conifer `pine`: sliced into 6 height layers (within 5-7) across the canopy.
  - `bush`: area-weighted k-means (k = 4, within 3-5).
  - Cluster radius = 0.80 * bounding-sphere radius of the cluster's leaf vertices
    around its center (keeps TreeCanopy leaf-clump cards inside the original crown).

Coordinate convention (Blender -> Unity local space):
  - Input FBX models use Z-up in Blender; exported trunk/check FBXs use Blender's
    standard Unity FBX settings (`axis_forward='-Z'`, `axis_up='Y'`, no baked scale
    change), matching `Unity` ModelImporter (`bakeAxisConversion = true`).
  - Under this pipeline (verified against `tool_prep.py`, `rig_pet.py`, and Unity
    renders of `P00_fox`), Blender `(x, y, z)` maps to Unity local `(x, z, y)`:
      Unity +X = Blender +X, Unity +Y = Blender +Z (up), Unity +Z = Blender +Y.
  - `D:/ClaudeTools/trees/check_<key>.fbx` exports the trunk plus small cubes at each
    cluster center using the exact same FBX export settings for direct overlay
    verification inside Unity.

Usage:
  D:/ClaudeTools/blender/blender-4.2.23-windows-x64/blender.exe -b --factory-startup ^
      -P tools/blender/split_tree.py -- [tree|pine|bush ...]
"""

import colorsys
import json
import math
import os
import shutil
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector


SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
PROPS_DIR = os.path.join(REPO_ROOT, "unity", "Assets", "Art", "Props")
TRUNKS_DIR = os.path.join(PROPS_DIR, "Trunks")
TRUNKS_TEX_DIR = os.path.join(TRUNKS_DIR, "Textures")
TREES_JSON_DIR = os.path.join(REPO_ROOT, "unity", "Assets", "Resources", "Trees")
CHECK_DIR = "D:/ClaudeTools/trees"

MODELS = {
    "tree": {
        "fbx": os.path.join(PROPS_DIR, "C38-C40_tree_round", "C38-C40_tree_round.fbx"),
        "export_trunk": True,
        "mode": "kmeans",
        "k": 8,
    },
    "pine": {
        "fbx": os.path.join(PROPS_DIR, "C39_tree_b", "C39_tree_b.fbx"),
        "export_trunk": True,
        "mode": "layers",
        "k": 6,
    },
    "bush": {
        "fbx": os.path.join(PROPS_DIR, "C41_bush", "C41_bush.fbx"),
        "export_trunk": False,
        "mode": "kmeans",
        "k": 4,
    },
}


def find_texture_file(fbx_path):
    tex_dir = os.path.join(os.path.dirname(fbx_path), "Textures")
    if not os.path.isdir(tex_dir):
        raise FileNotFoundError(f"Missing Textures dir next to {fbx_path}")
    imgs = sorted(
        f for f in os.listdir(tex_dir)
        if f.lower().endswith((".jpg", ".jpeg", ".png"))
    )
    if not imgs:
        raise FileNotFoundError(f"No texture images found in {tex_dir}")
    return os.path.join(tex_dir, imgs[0])


def load_pixels(tex_path):
    img = bpy.data.images.load(tex_path, check_existing=True)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)[..., :3]
    return img, px, w, h


def sample_face_rgb(face, uv_layer, px, w, h):
    uvs = [loop[uv_layer].uv for loop in face.loops]
    cu = sum(uv.x for uv in uvs) / len(uvs)
    cv = sum(uv.y for uv in uvs) / len(uvs)
    samples = [(cu, cv)]
    for uv in uvs:
        samples.append((0.5 * (cu + uv.x), 0.5 * (cv + uv.y)))
    acc = np.zeros(3, dtype=np.float32)
    for u, v in samples:
        ix = int((u % 1.0) * w) % w
        iy = int((v % 1.0) * h) % h
        acc += px[iy, ix]
    return acc / len(samples)


def is_bark_rgb(rgb):
    r, g, b = float(rgb[0]), float(rgb[1]), float(rgb[2])
    h, _s, v = colorsys.rgb_to_hsv(r, g, b)
    hue_deg = h * 360.0
    if v > 0.74:
        return False, hue_deg  # bright cream/yellow blossoms
    if hue_deg < 16.0 and (r - g) > 0.35:
        return False, hue_deg  # bright red fruit (e.g. apples on broadleaf tree)
    return (hue_deg < 44.0 and (r - g) > 0.03), hue_deg


def connected_components(bm):
    visited = set()
    comps = []
    for f in bm.faces:
        if f.index in visited:
            continue
        stack = [f]
        visited.add(f.index)
        comp = []
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.edges:
                for nf in e.link_faces:
                    if nf.index not in visited:
                        visited.add(nf.index)
                        stack.append(nf)
        comps.append(comp)
    comps.sort(key=len, reverse=True)
    return comps


def classify_faces(mesh_obj, px, w, h, model_height):
    """Return (trunk_face_indices, canopy_face_indices, method_tag)."""
    bm = bmesh.new()
    bm.from_mesh(mesh_obj.data)
    bm.faces.ensure_lookup_table()
    uv_layer = bm.loops.layers.uv.active
    mw = mesh_obj.matrix_world

    n_faces = len(bm.faces)
    is_bark = np.zeros(n_faces, dtype=bool)
    hues = np.zeros(n_faces, dtype=np.float32)
    is_fruit = np.zeros(n_faces, dtype=bool)
    face_zmax = np.zeros(n_faces, dtype=np.float32)

    for f in bm.faces:
        rgb = sample_face_rgb(f, uv_layer, px, w, h)
        bark, hue_deg = is_bark_rgb(rgb)
        is_bark[f.index] = bark
        hues[f.index] = hue_deg
        is_fruit[f.index] = (hue_deg < 16.0 and (float(rgb[0]) - float(rgb[1])) > 0.35)
        face_zmax[f.index] = max((mw @ v.co).z for v in f.verts)

    comps = connected_components(bm)
    biggest = comps[0]
    biggest_bark_frac = float(np.mean([is_bark[f.index] for f in biggest]))

    trunk_indices = set()
    canopy_indices = set()
    ground_cutoff = 0.125 * model_height

    if biggest_bark_frac >= 0.70:
        # Disconnected mesh: keep whole bark components intact so moss/AO spots stay solid
        method_tag = "component+color"
        for comp in comps:
            idx = [f.index for f in comp]
            bark_frac = float(np.mean(is_bark[idx]))
            med_hue = float(np.median(hues[idx]))
            comp_zmax = float(np.max(face_zmax[idx]))
            if len(comp) >= 30 and bark_frac >= 0.70 and med_hue >= 16.0:
                trunk_indices.update(idx)
            elif comp_zmax >= ground_cutoff and not (len(comp) >= 40 and float(np.mean(is_fruit[idx])) > 0.6):
                canopy_indices.update(idx)
    else:
        # Welded mesh (e.g. pine): separate per-face by bark color, prune stray <8-face islands
        method_tag = "per-face-color+island-prune"
        bark_set = {f.index for f in bm.faces if is_bark[f.index]}
        # Re-evaluate connectivity within bark faces only
        vis = set()
        for f in bm.faces:
            if f.index not in bark_set or f.index in vis:
                continue
            stack = [f]
            vis.add(f.index)
            comp = []
            while stack:
                cur = stack.pop()
                comp.append(cur.index)
                for e in cur.edges:
                    for nf in e.link_faces:
                        if nf.index in bark_set and nf.index not in vis:
                            vis.add(nf.index)
                            stack.append(nf)
            if len(comp) >= 8:
                trunk_indices.update(comp)

        for comp in comps:
            idx = [f.index for f in comp]
            comp_zmax = float(np.max(face_zmax[idx]))
            if comp_zmax < ground_cutoff:
                continue
            for fi in idx:
                if fi not in trunk_indices and face_zmax[fi] >= ground_cutoff:
                    canopy_indices.add(fi)

    bm.free()
    return trunk_indices, canopy_indices, method_tag, n_faces


def extract_canopy_samples(mesh_obj, canopy_indices):
    """Return (points Nx3, weights N) in Blender world/object space."""
    me = mesh_obj.data
    mw = mesh_obj.matrix_world
    pts = []
    weights = []
    for fi in canopy_indices:
        poly = me.polygons[fi]
        if poly.area <= 1e-10:
            continue
        c = mw @ poly.center
        pts.append((c.x, c.y, c.z))
        weights.append(poly.area)
        for vi in poly.vertices:
            vp = mw @ me.vertices[vi].co
            mid = 0.5 * (c + vp)
            pts.append((mid.x, mid.y, mid.z))
            weights.append(poly.area / len(poly.vertices))
    return np.array(pts, dtype=np.float64), np.array(weights, dtype=np.float64)


def kmeans_weighted(pts, weights, k, iters=50, seed=42):
    rng = np.random.default_rng(seed)
    # Deterministic farthest-point initialization (k-means++)
    centers = np.zeros((k, 3), dtype=np.float64)
    w_norm = weights / weights.sum()
    idx0 = int(np.argmax(pts[:, 2]))  # start at crown top for reproducibility
    centers[0] = pts[idx0]
    dist2 = np.sum((pts - centers[0]) ** 2, axis=1)
    for c_idx in range(1, k):
        probs = dist2 * w_norm
        s = probs.sum()
        if s <= 1e-12:
            centers[c_idx] = pts[rng.integers(len(pts))]
        else:
            # Deterministic weighted farthest pick via peak or seeded choice
            centers[c_idx] = pts[int(np.argmax(probs))]
        d2_new = np.sum((pts - centers[c_idx]) ** 2, axis=1)
        dist2 = np.minimum(dist2, d2_new)

    labels = np.zeros(len(pts), dtype=np.int32)
    for _ in range(iters):
        dmat = np.sum((pts[:, None, :] - centers[None, :, :]) ** 2, axis=2)
        new_labels = np.argmin(dmat, axis=1)
        if np.array_equal(new_labels, labels) and _ > 0:
            break
        labels = new_labels
        for j in range(k):
            mask = labels == j
            if np.any(mask):
                wj = weights[mask, None]
                centers[j] = np.sum(pts[mask] * wj, axis=0) / wj.sum()

    clusters = []
    for j in range(k):
        mask = labels == j
        if not np.any(mask):
            continue
        p_j = pts[mask]
        w_j = weights[mask, None]
        cen = np.sum(p_j * w_j, axis=0) / w_j.sum()
        dists = np.linalg.norm(p_j - cen, axis=1)
        # 96th percentile guards single stray vertex spikes; 0.80 fits cards inside contour
        r_bound = float(np.percentile(dists, 96))
        clusters.append((cen, max(0.03, 0.80 * r_bound)))
    clusters.sort(key=lambda item: item[0][2])
    return clusters


def height_layer_clusters(pts, weights, k, model_height):
    z_min = float(pts[:, 2].min())
    z_max = float(pts[:, 2].max())
    edges = np.linspace(z_min, z_max + 1e-6, k + 1)
    clusters = []
    for i in range(k):
        mask = (pts[:, 2] >= edges[i]) & (pts[:, 2] < edges[i + 1])
        if not np.any(mask):
            continue
        p_i = pts[mask]
        w_i = weights[mask, None]
        cen = np.sum(p_i * w_i, axis=0) / w_i.sum()
        dists = np.linalg.norm(p_i - cen, axis=1)
        r_bound = float(np.percentile(dists, 96))
        # Keep the lowest pine layer spheres above the exposed trunk base
        rad = min(0.80 * r_bound, max(0.08, float(cen[2]) - 0.05 * model_height))
        clusters.append((cen, max(0.03, rad)))
    return clusters


def blender_to_unity_local(pt):
    """Blender (x, y, z) -> Unity local (x, z, y) under axis_forward='-Z', axis_up='Y' + bakeAxisConversion."""
    return [round(float(pt[0]), 4), round(float(pt[2]), 4), round(float(pt[1]), 4)]


def strip_non_trunk_faces(mesh_obj, trunk_indices):
    bm = bmesh.new()
    bm.from_mesh(mesh_obj.data)
    bm.faces.ensure_lookup_table()
    del_faces = [f for f in bm.faces if f.index not in trunk_indices]
    bmesh.ops.delete(bm, geom=del_faces, context="FACES")
    # Remove any orphan vertices/edges left behind
    orphan_verts = [v for v in bm.verts if not v.link_faces]
    if orphan_verts:
        bmesh.ops.delete(bm, geom=orphan_verts, context="VERTS")
    bm.to_mesh(mesh_obj.data)
    bm.free()
    mesh_obj.data.update()


def rebind_texture_for_render(mesh_obj, img):
    for slot in mesh_obj.material_slots:
        mat = slot.material
        if not mat or not mat.use_nodes:
            continue
        nt = mat.node_tree
        outn = next((n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"), None)
        tex = next((n for n in nt.nodes if n.type == "TEX_IMAGE"), None)
        if not tex:
            tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if not bsdf:
            bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        if "Roughness" in bsdf.inputs:
            bsdf.inputs["Roughness"].default_value = 0.85
        if outn:
            nt.links.new(bsdf.outputs["BSDF"], outn.inputs["Surface"])


def make_translucent_sphere_mat():
    mat = bpy.data.materials.new("canopy_sphere_preview")
    mat.use_nodes = True
    nt = mat.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    mix = nt.nodes.new("ShaderNodeMixShader")
    trans = nt.nodes.new("ShaderNodeBsdfTransparent")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (0.30, 0.78, 0.36, 1.0)
    if "Roughness" in bsdf.inputs:
        bsdf.inputs["Roughness"].default_value = 0.65
    mix.inputs["Fac"].default_value = 0.55
    nt.links.new(trans.outputs["BSDF"], mix.inputs[1])
    nt.links.new(bsdf.outputs["BSDF"], mix.inputs[2])
    nt.links.new(mix.outputs["Shader"], out.inputs["Surface"])
    return mat


def setup_render_scene(center, ortho_scale):
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 12
    sc.cycles.use_denoising = False
    sc.cycles.transparent_max_bounces = 8
    sc.render.resolution_x = 480
    sc.render.resolution_y = 480
    sc.view_settings.view_transform = "Standard"
    wld = bpy.data.worlds.new("w")
    sc.world = wld
    wld.use_nodes = True
    wld.node_tree.nodes["Background"].inputs[0].default_value = (0.86, 0.89, 0.92, 1.0)
    wld.node_tree.nodes["Background"].inputs[1].default_value = 0.75
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 2.4
    sun.rotation_euler = (0.6, 0.2, -0.6)
    sc.collection.objects.link(sun)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = ortho_scale
    return sc, cam


def render_front_side(sc, cam, center, tmp_dir, tag):
    paths = {}
    views = [
        ("front", (center.x, center.y - 3.0, center.z), (math.pi / 2.0, 0.0, 0.0)),
        ("side", (center.x + 3.0, center.y, center.z), (math.pi / 2.0, 0.0, math.pi / 2.0)),
    ]
    for vname, loc, rot in views:
        cam.location = loc
        cam.rotation_euler = rot
        fp = os.path.join(tmp_dir, f"{tag}_{vname}.png")
        sc.render.filepath = fp
        bpy.ops.render.render(write_still=True)
        paths[vname] = fp
    return paths


def read_image_rgba(path):
    img = bpy.data.images.load(path)
    w, h = img.size
    arr = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    bpy.data.images.remove(img)
    return arr


def save_composite_sheet(panel_paths, out_path):
    """Assemble 3x2 grid: top row = front (orig | trunk | trunk+spheres), bottom row = side."""
    rows = []
    for view in ("front", "side"):
        row_imgs = [read_image_rgba(panel_paths[col][view]) for col in ("orig", "trunk", "spheres")]
        rows.append(np.concatenate(row_imgs, axis=1))
    # Row 0 in numpy image space is bottom, so place side at bottom and front on top
    sheet = np.concatenate([rows[1], rows[0]], axis=0)
    h, w, _ = sheet.shape
    out_img = bpy.data.images.new("sheet_tmp", width=w, height=h, alpha=False)
    out_img.pixels.foreach_set(sheet.ravel())
    out_img.filepath_raw = out_path
    out_img.file_format = "PNG"
    out_img.save()
    bpy.data.images.remove(out_img)


def process_model(key, cfg):
    fbx_path = cfg["fbx"]
    tex_src = find_texture_file(fbx_path)
    tmp_dir = os.path.join(CHECK_DIR, "_tmp_" + key)
    os.makedirs(tmp_dir, exist_ok=True)
    os.makedirs(CHECK_DIR, exist_ok=True)
    os.makedirs(TRUNKS_DIR, exist_ok=True)
    os.makedirs(TRUNKS_TEX_DIR, exist_ok=True)
    os.makedirs(TREES_JSON_DIR, exist_ok=True)

    # 1. Import original model & measure bounds
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    if len(meshes) != 1:
        raise RuntimeError(f"{key}: expected 1 mesh object, found {len(meshes)}")
    mesh_obj = meshes[0]
    mw = mesh_obj.matrix_world
    pts_all = [mw @ v.co for v in mesh_obj.data.vertices]
    lo = Vector([min(p[i] for p in pts_all) for i in range(3)])
    hi = Vector([max(p[i] for p in pts_all) for i in range(3)])
    model_height = float(hi.z - lo.z)
    center = (lo + hi) * 0.5
    ortho_scale = max(hi.x - lo.x, hi.y - lo.y, hi.z - lo.z) * 1.18

    img, px, w, h = load_pixels(tex_src)
    rebind_texture_for_render(mesh_obj, img)

    # Render panel 1: Original model
    sc, cam = setup_render_scene(center, ortho_scale)
    panel_paths = {"orig": render_front_side(sc, cam, center, tmp_dir, "orig")}

    # 2. Separate trunk vs canopy leaves
    trunk_indices, canopy_indices, method_tag, total_faces = classify_faces(
        mesh_obj, px, w, h, model_height
    )
    canopy_pts, canopy_weights = extract_canopy_samples(mesh_obj, canopy_indices)
    if cfg["mode"] == "layers":
        clusters = height_layer_clusters(canopy_pts, canopy_weights, cfg["k"], model_height)
    else:
        clusters = kmeans_weighted(canopy_pts, canopy_weights, cfg["k"])

    # Export JSON in Unity local space
    json_data = {
        "key": key,
        "height": round(model_height, 4),
        "clusters": [
            {"c": blender_to_unity_local(cen), "r": round(float(rad), 4)}
            for cen, rad in clusters
        ],
    }
    json_path = os.path.join(TREES_JSON_DIR, f"{key}_canopy.json")
    with open(json_path, "w", encoding="utf-8") as f:
        json.dump(json_data, f, indent=2)
        f.write("\n")

    # 3. Strip non-trunk faces & export trunk FBX (if requested)
    strip_non_trunk_faces(mesh_obj, trunk_indices)
    kept_faces = len(mesh_obj.data.polygons)
    deleted_faces = total_faces - kept_faces

    if cfg["export_trunk"]:
        tex_dst = os.path.join(TRUNKS_TEX_DIR, os.path.basename(tex_src))
        shutil.copy2(tex_src, tex_dst)
        trunk_img = bpy.data.images.load(tex_dst, check_existing=False)
        rebind_texture_for_render(mesh_obj, trunk_img)
        trunk_fbx = os.path.join(TRUNKS_DIR, f"{key}_trunk.fbx")
        bpy.ops.object.select_all(action="DESELECT")
        mesh_obj.select_set(True)
        bpy.ops.export_scene.fbx(
            filepath=trunk_fbx,
            use_selection=True,
            path_mode="RELATIVE",
            embed_textures=False,
            axis_forward="-Z",
            axis_up="Y",
            apply_scale_options="FBX_SCALE_ALL",
            bake_anim=False,
        )

    # Render panel 2: Trunk only
    panel_paths["trunk"] = render_front_side(sc, cam, center, tmp_dir, "trunk")

    # 4. Add translucent spheres for panel 3 render
    sphere_mat = make_translucent_sphere_mat()
    sphere_objs = []
    for i, (cen, rad) in enumerate(clusters):
        bpy.ops.mesh.primitive_uv_sphere_add(
            segments=20, ring_count=12, radius=rad, location=tuple(cen)
        )
        sp = bpy.context.active_object
        sp.name = f"cluster_sphere_{i}"
        sp.data.materials.append(sphere_mat)
        sphere_objs.append(sp)
    panel_paths["spheres"] = render_front_side(sc, cam, center, tmp_dir, "spheres")

    # Composite 3x2 check image
    sheet_path = os.path.join(CHECK_DIR, f"{key}_check.png")
    save_composite_sheet(panel_paths, sheet_path)

    # 5. Export check_<key>.fbx with small cubes at cluster centers + trunk
    for sp in sphere_objs:
        bpy.data.objects.remove(sp, do_unlink=True)
    cube_mat = bpy.data.materials.new("cluster_center_mat")
    cube_mat.use_nodes = True
    bsdf = cube_mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (1.0, 0.2, 0.15, 1.0)
    for i, (cen, _rad) in enumerate(clusters):
        bpy.ops.mesh.primitive_cube_add(size=0.04, location=tuple(cen))
        cb = bpy.context.active_object
        cb.name = f"cluster_center_{i}"
        cb.data.materials.append(cube_mat)

    check_fbx = os.path.join(CHECK_DIR, f"check_{key}.fbx")
    bpy.ops.object.select_all(action="DESELECT")
    for o in bpy.data.objects:
        if o.type == "MESH":
            o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=check_fbx,
        use_selection=True,
        path_mode="COPY",
        embed_textures=True,
        axis_forward="-Z",
        axis_up="Y",
        apply_scale_options="FBX_SCALE_ALL",
        bake_anim=False,
    )

    shutil.rmtree(tmp_dir, ignore_errors=True)
    print(
        f"[split_tree] {key}: method={method_tag}, total={total_faces}, "
        f"deleted={deleted_faces}, kept={kept_faces}, height={model_height:.4f}, "
        f"clusters={len(clusters)}"
    )


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    targets = [a for a in argv if a in MODELS] if argv else ["tree", "pine", "bush"]
    for key in targets:
        process_model(key, MODELS[key])


if __name__ == "__main__":
    main()
