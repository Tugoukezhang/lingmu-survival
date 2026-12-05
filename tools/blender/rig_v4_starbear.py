"""Run with Blender 4.2 headless: blender -b --factory-startup -P THIS."""
from dataclasses import dataclass
from array import array
import hashlib
import io
from pathlib import Path
import shutil
import subprocess
import sys

import numpy as np

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
NAME = "P05_starbear"
ROOT = HERE.parents[1]
SOURCE = ROOT / "unity/Assets/Art/Characters" / NAME / (NAME + ".fbx")
OUT = ROOT / "art/raw/rig_v4" / NAME
SHOTS = (("run", 2), ("jump", 16))


def unit(vectors):
    return vectors / np.linalg.norm(vectors, axis=-1, keepdims=True)


def face_axes(triangles):
    along = unit(triangles[:, 1] - triangles[:, 0])
    normal = unit(np.cross(along, triangles[:, 2] - triangles[:, 0]))
    return np.stack((along, np.cross(normal, along), normal), axis=1)


def three_vertex_mix(weights, surface_weights):
    """Closest convex blend of the three donors to the actual weight field at the surface hit."""
    a, b, c = weights
    u, v = np.linalg.lstsq(np.column_stack((b - a, c - a)), surface_weights - a, rcond=1e-10)[0]
    mix = np.array([1 - u - v, u, v])
    if mix.min() >= 0:
        return mix
    # Outside the donors' triangle in weight space, the closest blend lies on one edge.
    edges = np.roll(weights, -1, axis=0) - weights
    lengths_sq = np.einsum("ij,ij->i", edges, edges)
    t = np.einsum("ij,ij->i", surface_weights - weights, edges) / np.maximum(lengths_sq, 1e-20)
    t = np.clip(t, 0.0, 1.0)
    i = np.linalg.norm(weights + t[:, None] * edges - surface_weights, axis=1).argmin()
    mix[:] = 0.0
    mix[i], mix[(i + 1) % 3] = 1 - t[i], t[i]
    return mix


@dataclass
class SoleBinding:
    pads: np.ndarray
    faces: np.ndarray
    bary: np.ndarray
    offset: np.ndarray
    donors: np.ndarray
    mix: np.ndarray

    def slide(self, xyz):
        """Track the original surface point and rotate the pad's bind offset with its face."""
        tris = xyz[self.faces].astype(np.float64)
        surface = np.einsum("ni,nij->nj", self.bary, tris)
        offset = np.einsum("ni,nij->nj", self.offset, face_axes(tris))
        return np.linalg.norm(xyz[self.pads] - (surface + offset), axis=1)


def sole_binding(q, names, weights):
    from mathutils.bvhtree import BVHTree

    mesh, = q["meshes"]
    mesh.data.calc_loop_triangles()
    triangles = np.array([tri.vertices[:] for tri in mesh.data.loop_triangles], dtype=np.int32)
    bind = q["bind"].astype(np.float64)
    roots = q["roots"]
    ground = bind[:, 2].min()
    z = (bind[:, 2] - ground) / q["H"]
    parts = [np.flatnonzero(roots == root) for root in np.unique(roots)]
    pads = [ids for ids in parts if z[ids].max() < 0.11]
    body = roots == roots[weights[:, names.index("Left_LowerLeg")].argmax()]
    records = []
    for side, sign in (("Left_", 1), ("Right_", -1)):
        side_pads = [ids for ids in pads if sign * bind[ids, 0].mean() > 0]
        if sorted(map(len, side_pads)) != [42, 42, 53]:
            raise ValueError(f"Unexpected toe-pad components on {side}")
        expected = np.zeros(len(names))
        expected[[names.index(side + "Foot"), names.index(side + "Toes")]] = (0.85, 0.15)
        ids = np.concatenate(side_pads)
        np.testing.assert_allclose(weights[ids], np.broadcast_to(expected, weights[ids].shape),
                                   atol=1e-6, rtol=0)

        # The sole is part of the torso/legs shell. Exclude the pads and the other foot.
        sole = body & (sign * bind[:, 0] > 0) & (z < 0.13)
        faces = triangles[sole[triangles].all(axis=1)]
        a, b, c = bind[faces].transpose(1, 0, 2)
        faces = faces[np.linalg.norm(np.cross(b - a, c - a), axis=1) > 1e-12]
        tree = BVHTree.FromPolygons(bind.tolist(), faces.tolist(), all_triangles=True)
        vertices = np.unique(faces)
        for i in ids:
            hit, _, face, _ = tree.find_nearest(bind[i])
            hit = np.array(hit)
            corners = faces[face]
            a, b, c = bind[corners]
            u, v = np.linalg.lstsq(np.column_stack((b - a, c - a)), hit - a, rcond=None)[0]
            bary = np.clip([1 - u - v, u, v], 0, 1)
            bary /= bary.sum()
            distance = np.linalg.norm(bind[vertices] - bind[i], axis=1)
            near = vertices[np.argsort(distance, kind="stable")[:3]]
            mix = three_vertex_mix(weights[near], bary @ weights[corners])
            records.append((i, corners, bary, near, mix))
    ids, faces, bary, donors, mix = map(np.array, zip(*sorted(records, key=lambda row: row[0])))
    tris = bind[faces]
    delta = bind[ids] - np.einsum("ni,nij->nj", bary, tris)
    offset = np.einsum("nij,nj->ni", face_axes(tris), delta)
    return SoleBinding(ids, faces, bary, offset, donors, mix)


def transfer(weights, binding):
    blend = np.einsum("ni,nij->nj", binding.mix, weights[binding.donors])
    keep = np.argsort(-blend, axis=1, kind="stable")[:, :4]
    result = np.zeros_like(blend)
    np.put_along_axis(result, keep, np.take_along_axis(blend, keep, axis=1), axis=1)
    return result / result.sum(axis=1, keepdims=True)


def write_pads(target, names, old, pads, new, texture):
    """Patch sparse FBX cluster arrays in place in the parsed tree, retaining all other values."""
    from io_scene_fbx import parse_fbx
    from rig_v4_fbx import encode_element, write_skin

    tree, version = parse_fbx.parse(str(SOURCE))
    objects = next(node.elems for node in tree.elems if node.id == b"Objects")
    changed = {names[i]: i for i in np.flatnonzero((old[pads] != new).any(axis=0))}
    for node in objects:
        if node.id != b"Deformer" or node.props[2] != b"Cluster":
            continue
        name = node.props[1].split(b"\x00\x01")[0].decode()
        if name not in changed:
            continue
        col = changed.pop(name)
        indices, = next(c.props for c in node.elems if c.id == b"Indexes")
        values, = next(c.props for c in node.elems if c.id == b"Weights")
        source_weights = np.zeros(len(old))
        source_weights[indices] = values
        np.testing.assert_allclose(source_weights, old[:, col], rtol=0, atol=1e-6)
        entries = dict(zip(indices, values))
        if len(entries) != len(indices):
            raise ValueError(f"Duplicate control points in {name}")
        for i, weight in zip(pads, new[:, col]):
            if weight:
                entries[int(i)] = weight
            else:
                entries.pop(int(i), None)
        indices[:] = array(indices.typecode, entries.keys())
        values[:] = array(values.typecode, entries.values())
    if changed:
        raise ValueError(f"Missing FBX clusters: {list(changed)}")
    # Both texture fields in this FBX name a retired absolute path. Preserve them;
    # Blender resolves the shipped JPEG by filename in the sibling Textures directory.
    write_skin(SOURCE, target, encode_element(tree), version, [texture])
    if (tree, version) != parse_fbx.parse(str(target)):
        raise ValueError("Stored FBX differs from the original tree with only pad entries replaced")


def measure(q, binding, height):
    import bpy

    unaffected = np.ones(len(q["bind"]), dtype=bool)
    unaffected[binding.pads] = False
    pose_hash = hashlib.sha256()
    peak = (-1., "", 0, 0)
    shots = {}
    for action in sorted(bpy.data.actions, key=lambda a: a.name):
        clip = action.name.split("|")[-1].split(".")[0]
        q["arm"].animation_data.action = action
        lo, hi = q["report"]["clips"][clip]["frames"]
        for frame in range(lo, hi + 1):
            bpy.context.scene.frame_set(frame)
            xyz = q["all_verts"]()
            pose_hash.update(xyz[unaffected].tobytes())
            slide = binding.slide(xyz) / height
            i = int(slide.argmax())
            if not np.isfinite(slide[i]):
                raise ValueError(f"Invalid surface frame at {clip} {frame}")
            if slide[i] > peak[0]:
                peak = (slide[i], clip, frame, int(binding.pads[i]))
            if (clip, frame) in SHOTS:
                shots[clip, frame] = xyz, slide
    return peak, shots, pose_hash.digest()


def draw_check(data):
    """Same textured CPU triangle rasterizer as the v4 review plates."""
    from PIL import Image, ImageDraw, ImageFont
    from rig_v4_plates import draw_triangles

    texture = np.asarray(Image.open(str(data["texture"])).convert("RGB"))
    faces, uv = data["faces"], data["uv"]
    w, h, margin = 328, 208, 12
    paper, ink = (246, 246, 241), (33, 52, 55)
    sheet = Image.new("RGB", (2 * w + 3 * margin, 2 * h + 139), paper)
    pen = ImageDraw.Draw(sheet)
    fonts = Path("C:/Windows/Fonts")
    heading = ImageFont.truetype(str(fonts / "msyhbd.ttc"), 22)
    label = ImageFont.truetype(str(fonts / "msyh.ttc"), 15)
    pen.text((margin, 5), "星熊 · 右脚趾垫", font=heading, fill=ink)
    for row, (clip, frame) in enumerate(SHOTS):
        top = 41 + row * (h + 48)
        caption = ("跑步" if clip == "run" else "跳跃") + f"  /  第 {frame} 帧"
        pen.text((margin, top), caption, font=label, fill=ink)
        center, camera, right, up = data["cameras"][row]
        for col in range(2):
            x = margin + col * (w + margin)
            xyz = data["poses"][col, row]
            rel = xyz - center
            scale = w / (0.164 * float(data["height"]))
            projected = np.column_stack((w + 2 * scale * (rel @ right),
                                         h - 2 * scale * (rel @ up), rel @ camera))
            normals = np.zeros_like(xyz)
            a, b, c = xyz[faces].transpose(1, 0, 2)
            fn = np.cross(b - a, c - a)
            for vertices in faces.T:
                np.add.at(normals, vertices, fn)
            normals /= np.maximum(1e-12, np.linalg.norm(normals, axis=1, keepdims=True))
            light = 0.80 + 0.24 * np.maximum(0, normals @ (0.78 * camera + 0.45 * up - 0.28 * right))
            pixels = np.empty((2 * h, 2 * w, 3), dtype=np.uint8)
            pixels[:] = (225, 232, 230)
            draw_triangles(projected, faces, uv, texture, light, pixels)
            tile = Image.fromarray(pixels).resize((w, h), Image.Resampling.LANCZOS)
            sheet.paste(tile, (x, top + 23))
            state = ("修复前", "修复后")[col]
            slip = data["right_slide"][col, row]
            pen.text((x, top + 23 + h), f"{state}    {slip:.5f} H", font=label, fill=ink)
    sheet.save(OUT / "pads_check.png")


def make_check(q, binding, before, after, texture, height):
    mesh, = q["meshes"]
    mesh.data.calc_loop_triangles()
    faces = np.array([t.vertices[:] for t in mesh.data.loop_triangles], dtype=np.int32)
    loops = np.array([t.loops[:] for t in mesh.data.loop_triangles], dtype=np.int32)
    uv = np.array([v.uv[:] for v in mesh.data.uv_layers.active.data], dtype=np.float32)[loops]
    right_foot = q["bind"][binding.pads, 0] < 0
    cameras = []
    for shot in SHOTS:
        xyz = before[shot][0]
        tris = xyz[binding.faces[right_foot]]
        center = np.einsum("ni,nij->nj", binding.bary[right_foot], tris).mean(axis=0)
        camera = unit(face_axes(tris)[:, 2].mean(axis=0))
        right = unit(np.array([1, 0, 0]) - camera[0] * camera)
        cameras.append([center, camera, right, np.cross(camera, right)])
    payload = io.BytesIO()
    np.savez(payload, faces=faces, uv=uv, texture=str(texture), height=height, cameras=cameras,
             poses=[[s[shot][0] for shot in SHOTS] for s in (before, after)],
             right_slide=[[s[shot][1][right_foot].max() for shot in SHOTS] for s in (before, after)])
    subprocess.run([shutil.which("python") or "python", "-B", __file__, "--draw"],
                   input=payload.getvalue(), check=True)


def main():
    import bpy
    from rig_v4_review import qa
    from rig_v4_weights import read_weights

    OUT.mkdir(parents=True, exist_ok=True)
    q = qa(SOURCE, OUT / "qa_before.json", True)
    baseline_clips = q["report"]["clips"]
    mesh, = q["meshes"]
    names = [b.name for b in q["arm"].data.bones]
    old = read_weights(mesh, names)
    binding = sole_binding(q, names, old)
    new = transfer(old, binding)
    height = float(q["H"])
    before_peak, before, before_hash = measure(q, binding, height)
    image, = (im for im in bpy.data.images if im.source == "FILE" and im.filepath)
    texture = Path(bpy.path.abspath(image.filepath)).resolve().relative_to(SOURCE.parent)
    target = OUT / SOURCE.name
    write_pads(target, names, old, binding.pads, new, texture)

    q = qa(target, OUT / "qa_after.json", True)
    for clip, result in q["report"]["clips"].items():
        new_flags = set(result["fails"]) - set(baseline_clips[clip]["fails"])
        if new_flags:
            raise ValueError(f"New QA failures in {clip}: {new_flags}")
    mesh, = q["meshes"]
    actual = read_weights(mesh, names)
    mask = np.ones(len(old), dtype=bool)
    mask[binding.pads] = False
    np.testing.assert_array_equal(actual[mask], old[mask])
    np.testing.assert_allclose(actual[binding.pads], new, atol=1e-6, rtol=0)
    np.testing.assert_allclose(actual[binding.pads].sum(axis=1), 1., atol=1e-6, rtol=0)
    if (np.count_nonzero(actual[~mask], axis=1) > 4).any():
        raise ValueError("More than four influences on a toe pad")
    after_peak, after, after_hash = measure(q, binding, height)
    if after_hash != before_hash:
        raise ValueError("Non-pad evaluated positions changed")
    if after_peak[0] >= before_peak[0]:
        raise ValueError("Peak pad displacement did not improve")
    for shot in SHOTS:
        print(f"{shot}: {before[shot][1].max():.8f} -> {after[shot][1].max():.8f} H")
    print(f"All clips, peak (H, clip, frame, vertex): {before_peak} -> {after_peak}")
    print(f"Verified {len(binding.pads)} pad vertices and {mask.sum()} unaffected vertices")
    make_check(q, binding, before, after, OUT / texture, height)


if __name__ == "__main__":
    if sys.argv[1:] == ["--draw"]:
        with np.load(io.BytesIO(sys.stdin.buffer.read()), allow_pickle=False) as payload:
            draw_check(payload)
    else:
        main()
