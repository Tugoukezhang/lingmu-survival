"""Blender -b -t 2 -P THIS -- <H01 hero FBX> <PNG output folder>.

The Blender process evaluates the delivered file. Its host-Python child draws
the plates with the same textured triangle rasterizer as rig_v4_plates.py.
"""
import hashlib
import io
import json
from pathlib import Path
import re
import runpy
import shutil
import subprocess
import sys

import numpy as np


HERE = Path(__file__).resolve().parent
HERO = HERE.parents[1] / "unity/Assets/Art/Characters/H01_hero"
OVERVIEW = {
    "idle": "待机", "walk": "步行", "run": "奔跑", "chop": "劈砍",
    "axe_chop": "挥斧", "pick_strike": "挥镐", "hoe_dig": "锄地",
    "water": "浇水", "cheer": "欢呼", "fall": "跌倒",
}
FRONT = np.array([0., -1., 0.])
SIDE = np.array([-1., 0., 0.])
UP = np.array([0., 0., 1.])


def named_actions(actions):
    meta = (HERO / "H01_hero.fbx.meta").read_text(encoding="utf-8")
    takes = re.findall(r"^      name: (.+)\n      takeName: (.+)$", meta, re.M)
    takes = {json.loads(take) if take.startswith('"') else take: alias
             for alias, take in takes}
    result = {}
    for action in actions:
        # Blender shortens long UTF-8 names to its ID length limit.
        short = action.name.split("|")[-1]
        matches = [alias for take, alias in takes.items() if take.startswith(short)]
        if len(matches) != 1 or matches[0] in result:
            raise ValueError(f"Ambiguous imported FBX take {short!r}: {matches}")
        result[matches[0]] = action
    if len(result) != len(takes):
        raise ValueError("The FBX and its runtime clip table differ")
    return result


def choose_frames(features):
    """Keep the opening pose, then maximize the nearest joint-pose distance."""
    x = np.asarray(features, dtype=np.float64).reshape(len(features), -1)
    if len(x) < 4:
        raise ValueError("This clip does not contain four frames")
    chosen = [0]
    nearest = np.full(len(x), np.inf)
    timeline = np.arange(len(x)) / max(1, len(x) - 1)
    time_gap = np.ones(len(x))
    for _ in range(3):
        previous = chosen[-1]
        nearest = np.minimum(nearest, np.linalg.norm(x - x[previous], axis=1))
        time_gap = np.minimum(time_gap, np.abs(timeline - timeline[previous]))
        if nearest.max() < 1e-6:
            raise ValueError("Fewer than four distinct joint poses")
        chosen.append(int(np.argmax(nearest * (1 + 0.06 * time_gap))))
    return sorted(chosen)


def collect(source):
    import bpy

    digest = hashlib.sha256(source.read_bytes()).hexdigest()
    sys.argv = ["blender", "--", str(source), "", "every", "ref=both"]
    q = runpy.run_path(str(HERE / "pet_qa.py"))
    mesh, = q["meshes"]
    arm, scene = q["arm"], bpy.context.scene
    actions = named_actions(bpy.data.actions)
    all_clips = q["report"]["clips"]
    reported_peak = max(c["stretch_max"] for c in all_clips.values())
    total_frames = sum(hi - lo + 1 for lo, hi in (c["frames"] for c in all_clips.values()))
    a, b = q["edges"].T
    best = -1.0
    peak = {}
    poses, frames, ranges = {}, {}, {}
    landmarks = [arm.pose.bones[name] for name in (
        "Hips", "Head", "Left_LowerArm", "Right_LowerArm", "Left_Hand", "Right_Hand",
        "Left_LowerLeg", "Right_LowerLeg", "Left_Foot", "Right_Foot", "Left_Toes", "Right_Toes")]

    for alias, action in actions.items():
        arm.animation_data.action = action
        lo, hi = map(int, action.frame_range)
        raw = action.name.split("|")[-1].split(".")[0]
        # pet_qa just checked every frame. Reinspect every clip tied at its
        # maximum rounded value to find the exact winning edge and frame.
        candidate = all_clips[raw]["stretch_max"] == reported_peak
        if not candidate and alias not in OVERVIEW:
            continue
        features = []
        for frame in range(lo, hi + 1):
            scene.frame_set(frame)
            if alias in OVERVIEW:
                features.append([tuple(arm.matrix_world @ bone.tail) for bone in landmarks])
            if candidate:
                xyz = q["all_verts"]()
                length = np.linalg.norm(xyz[a] - xyz[b], axis=1)
                idle = np.where(q["ok_edge"], length / np.maximum(q["rest_len"], 1e-9), 1.)
                bind = np.where(q["bind_len"] > 1e-6, length / np.maximum(q["bind_len"], 1e-9), 1.)
                ratios = np.minimum(idle, bind)
                edge = int(ratios.argmax())
                if ratios[edge] > best:
                    best = float(ratios[edge])
                    heat = np.ones(len(xyz), np.float32)
                    np.maximum.at(heat, a, ratios)
                    np.maximum.at(heat, b, ratios)
                    peak = dict(peak=xyz, heat=heat, edge=q["edges"][edge], peak_name=alias,
                                peak_frame=frame, maximum=best, idle_ratio=idle[edge],
                                bind_ratio=bind[edge], bone=q["owner"][q["edges"][edge]])
        if features:
            picks = [lo + i for i in choose_frames(features)]
            clip_poses = []
            for frame in picks:
                scene.frame_set(frame)
                clip_poses.append(q["all_verts"]())
            poses[alias] = clip_poses
            frames[alias] = picks
            ranges[alias] = (lo, hi)
    if round(best, 2) != reported_peak:
        raise ValueError(f"Peak edge {best} differs from every-frame QA {reported_peak}")
    if (q["ax"], q["sign"]) != (1, -1.0):
        raise ValueError("The hero's verified front is -Y")

    data = mesh.data
    data.calc_loop_triangles()
    faces = np.array([t.vertices[:] for t in data.loop_triangles], np.int32)
    loops = np.array([t.loops[:] for t in data.loop_triangles], np.int32)
    uv = np.array([p.uv[:] for p in data.uv_layers.active.data], np.float32)[loops]
    material, = data.materials
    tex, = (n.image for n in material.node_tree.nodes if n.type == "TEX_IMAGE" and n.image)
    texture = Path(bpy.path.abspath(tex.filepath))
    if not texture.is_file():
        texture = HERO / "Textures" / texture.name
    if not texture.is_file():
        raise FileNotFoundError(f"Hero material image {tex.filepath}")
    names = list(OVERVIEW)
    required = set(names) - poses.keys()
    if required:
        raise ValueError(f"Missing overview clips: {required}")
    if hashlib.sha256(source.read_bytes()).hexdigest() != digest:
        raise RuntimeError("The FBX changed while Blender was evaluating the poses")
    return dict(**peak, poses=[poses[n] for n in names],
                frames=[frames[n] for n in names], ranges=[ranges[n] for n in names],
                names=names, faces=faces, uv=uv, texture=np.frombuffer(texture.read_bytes(), np.uint8),
                ground=q["ground"], nclips=len(actions), nframes=total_frames,
                digest=digest)


def render(d, output):
    from PIL import Image, ImageDraw, ImageFont, PngImagePlugin
    from rig_v4_plates import draw_triangles

    paper = (250, 250, 247)
    floor = (236, 239, 234)
    rule = (206, 215, 210)
    ink = (27, 46, 51)
    secondary = (69, 92, 96)
    accent = (35, 109, 109)
    header = (26, 51, 56)
    cream = (250, 249, 240)
    fontdir = Path("C:/Windows/Fonts")
    fonts = {}

    def font(size, bold=False):
        key = (size, bold)
        if key not in fonts:
            fonts[key] = ImageFont.truetype(str(fontdir / ("msyhbd.ttc" if bold else "msyh.ttc")), size)
        return fonts[key]

    def label(draw, xy, text, size, color=ink, bold=False, anchor="lt"):
        draw.text(xy, text, font=font(size, bold), fill=color, anchor=anchor)

    faces, uv = d["faces"], d["uv"]
    texture = Image.open(io.BytesIO(d["texture"].tobytes())).convert("RGB")
    texture.thumbnail((2048, 2048), Image.Resampling.LANCZOS)
    texture = np.asarray(texture)
    maximum = float(d["maximum"])
    ticks = [1.0, 1.15, 1.3, 1.5, 1.8]
    colors = [(151, 176, 187), (84, 166, 162), (169, 204, 143), (248, 208, 105), (223, 110, 67)]
    if maximum > ticks[-1]:
        ticks.append(maximum)
        colors.append((157, 42, 70))
    stops = np.linspace(0, 1, len(ticks))
    gradient = np.uint8(np.stack([np.interp(np.linspace(0., 1., 512), stops, c)
                                  for c in np.array(colors).T], axis=1))[None, :, :]
    heat_uv = np.zeros_like(uv)
    heat_uv[:, :, 0] = np.minimum(0.999999, np.interp(d["heat"][faces], ticks, stops))
    ground = float(d["ground"])

    def view(xyz, camera, right, up, centre, scale, size, heat=False, patch=None, mark=False):
        w, h = size
        rel = xyz - centre
        points = np.column_stack((w / 2 + (rel @ right) * scale, h / 2 - (rel @ up) * scale, rel @ camera))
        buf = np.empty((h * 2, w * 2, 3), np.uint8)
        buf[:] = paper
        if patch is None:
            y = round((h / 2 - (ground - centre[2]) * scale) * 2)
            if 0 <= y < 2 * h:
                buf[y:] = floor
                buf[y:y + 2] = rule
        triangles = faces if patch is None else faces[patch]
        texcoords = heat_uv if heat else uv
        if patch is not None:
            texcoords = texcoords[patch]
        normals = np.zeros_like(xyz)
        fn = np.cross(xyz[triangles[:, 1]] - xyz[triangles[:, 0]], xyz[triangles[:, 2]] - xyz[triangles[:, 0]])
        for vertices in triangles.T:
            np.add.at(normals, vertices, fn)
        normals /= np.maximum(1e-12, np.linalg.norm(normals, axis=1, keepdims=True))
        light = 0.68 * camera - 0.28 * right + 0.62 * up
        diffuse = np.maximum(0, normals @ light)
        if heat:
            # Limit relief shading so the color scale remains readable.
            shade = .93 + .07 * diffuse
        else:
            shade = .83 + .24 * diffuse
        supersampled = points.copy()
        supersampled[:, :2] *= 2
        draw_triangles(supersampled, triangles, texcoords, gradient if heat else texture, shade, buf)
        im = Image.fromarray(buf).resize(size, Image.Resampling.LANCZOS)
        draw = ImageDraw.Draw(im)
        if patch is not None:
            # The inset contains only the connected triangles around the edge.
            for tri in triangles[fn @ camera > 0]:
                corners = list(map(tuple, points[tri, :2]))
                draw.line(corners + corners[:1], fill=(94, 105, 102), width=1)
        if mark:
            endpoints = points[d["edge"], :2]
            xy = list(map(tuple, endpoints))
            x, y = endpoints.mean(0)
            if patch is None:
                box = (x - 12, y - 12, x + 12, y + 12)
                draw.ellipse(box, outline=cream, width=5)
                draw.ellipse(box, outline=ink, width=2)
                draw.line(xy, fill=ink, width=2)
            else:
                draw.line(xy, fill=ink, width=7)
                draw.line(xy, fill=cream, width=3)
                for x, y in endpoints:
                    draw.ellipse((x - 4, y - 4, x + 4, y + 4), fill=cream, outline=ink, width=2)
        return im

    def fit(poses, size):
        flat = poses.reshape(-1, 3)
        low, high = flat.min(0), flat.max(0)
        low[2] = min(low[2], ground)
        high[2] = max(high[2], ground)
        ext = np.maximum(high - low, 1e-7)
        return (low + high) / 2, min((size[0] - 24) / max(ext[:2]), (size[1] - 20) / ext[2])

    cameras = [(FRONT, np.cross(UP, FRONT)), (SIDE, np.cross(UP, SIDE))]
    names = list(map(str, d["names"]))
    cell = (249, 230)
    band, section, title = 267, 506, 106
    width = 28 + 180 + 4 * section + 28
    overview = Image.new("RGB", (width, title + len(names) * band + 10), paper)
    draw = ImageDraw.Draw(overview)
    draw.rectangle((0, 0, width, title - 1), fill=header)
    label(draw, (28, 16), "H01_hero  动作检查", 37, cream, True)
    label(draw, (28, 70), "每组并列显示同一帧的正面和右侧。每段动作保留起始姿态和另外三个不同姿态，按时间排列。", 18, (207, 223, 217))
    label(draw, (width - 28, 24), f"{len(names)} 段动作  /  {len(names) * 8} 个视图", 21, cream, anchor="rt")
    label(draw, (width - 28, 70), "Blender 帧号，从 1 开始", 17, (207, 223, 217), anchor="rt")
    for row, name in enumerate(names):
        top = title + row * band
        xyzs = d["poses"][row]
        centre, scale = fit(xyzs, cell)
        label(draw, (28, top + 47), name, 24, ink, True)
        label(draw, (28, top + 87), OVERVIEW[name], 21, accent)
        lo, hi = d["ranges"][row]
        label(draw, (28, top + 132), f"全段 {lo}–{hi} 帧", 16, secondary)
        for column, (xyz, frame) in enumerate(zip(xyzs, d["frames"][row])):
            x = 208 + column * section
            draw.line((x, top + 9, x, top + band - 11), fill=rule)
            label(draw, (x + 13, top + 10), f"帧 {frame}", 18, ink, True)
            label(draw, (x + cell[0] - 10, top + 11), "正面", 15, secondary, anchor="rt")
            label(draw, (x + 2 * cell[0] - 8, top + 11), "右侧", 15, secondary, anchor="rt")
            for j, (camera, right) in enumerate(cameras):
                overview.paste(view(xyz, camera, right, UP, centre, scale, cell),
                               (x + 3 + j * cell[0], top + 33))
        draw.line((26, top + band - 1, width - 28, top + band - 1), fill=rule)

    heatmap = Image.new("RGB", (1512, 834), paper)
    draw = ImageDraw.Draw(heatmap)
    draw.rectangle((0, 0, heatmap.width, 104), fill=header)
    label(draw, (32, 15), "H01_hero  最大边长拉伸", 37, cream, True)
    label(draw, (32, 69), f"已检查 {int(d['nclips'])} 段动作、{int(d['nframes']):,} 帧的全部网格边。", 19, (207, 223, 217))
    label(draw, (1480, 15), f"{maximum:.4f}×", 39, cream, True, "rt")
    label(draw, (1480, 69), f"{d['peak_name']}  /  Blender 第 {int(d['peak_frame'])} 帧", 20, (207, 223, 217), anchor="rt")
    size = (472, 400)
    xyz = d["peak"]
    centre, scale = fit(xyz[None], size)
    for i, (camera, right) in enumerate(cameras):
        x = 26 + i * 494
        label(draw, (x + 6, 130), ("正面  −Y", "右侧  −X")[i], 23, ink, True)
        heatmap.paste(view(xyz, camera, right, UP, centre, scale, size, True, mark=True), (x, 171))
    a, b = map(int, d["edge"])
    adjacent = np.isin(faces, [a, b])
    incident = faces[adjacent.sum(axis=1) == 2]
    face_norm = np.cross(xyz[incident[:, 1]] - xyz[incident[:, 0]], xyz[incident[:, 2]] - xyz[incident[:, 0]])
    edge_length = np.linalg.norm(xyz[b] - xyz[a])
    right = (xyz[b] - xyz[a]) / edge_length
    centre = (xyz[a] + xyz[b]) / 2
    patch = adjacent.any(axis=1)
    for _ in range(3):
        patch = np.isin(faces, np.unique(faces[patch])).any(axis=1)
    rel = xyz[np.unique(faces[patch])] - centre
    # Frame the neighborhood broadside while keeping the measured edge horizontal.
    across = rel - np.outer(rel @ right, right)
    _, _, axes = np.linalg.svd(across, full_matrices=False)
    up = axes[0]
    camera = np.cross(right, up)
    if np.dot(camera, face_norm[np.linalg.norm(face_norm, axis=1).argmax()]) < 0:
        up, camera = -up, -camera
    extent = np.minimum([np.abs(rel @ right).max(), np.abs(rel @ up).max()], 7.0 * edge_length)
    zoom = min((size[0] - 35) / (2 * extent[0]), (size[1] - 35) / (2 * extent[1]))
    x = 1014
    label(draw, (x + 6, 130), "最差边的局部网格", 23, ink, True)
    heatmap.paste(view(xyz, camera, right, up, centre, zoom, size, True, patch, True), (x, 171))
    for x in (506, 1000):
        draw.line((x, 124, x, 578), fill=rule, width=2)
    label(draw, (32, 591), "圆圈标出同一条边在两个视图中的位置。", 17, secondary)
    label(draw, (1020, 591), f"网格顶点 {a}、{b}，白线连接两端。", 17, secondary)
    draw.line((32, 633, 1480, 633), fill=rule, width=2)
    label(draw, (32, 655), "相对基准的边长", 23, ink, True)
    legend = Image.fromarray(gradient).resize((740, 17))
    heatmap.paste(legend, (32, 706))
    for i, tick in enumerate(ticks):
        anchor = "lt" if i == 0 else "rt" if i == len(ticks) - 1 else "mt"
        label(draw, (32 + i * 740 / (len(ticks) - 1), 731), f"{tick:.2f}×", 16, secondary, anchor=anchor)
    label(draw, (32, 782), "每个顶点取相连边的最大值。色标从 1× 开始，较小值沿用起始色。", 16, secondary)
    label(draw, (828, 655), "同一条边的两次比较", 23, ink, True)
    label(draw, (828, 705), f"相对 idle 首帧  {float(d['idle_ratio']):.4f}×", 20, accent, True)
    label(draw, (1143, 705), f"相对绑定姿态  {float(d['bind_ratio']):.4f}×", 20, accent, True)
    bones = " / ".join(dict.fromkeys(map(str, d["bone"])))
    label(draw, (828, 752), f"两者取较小值。端点主要骨骼  {bones}", 17, secondary)
    label(draw, (828, 790), f"FBX SHA-256  {str(d['digest'])[:16]}", 15, secondary)

    output.mkdir(parents=True, exist_ok=True)
    meta = PngImagePlugin.PngInfo()
    meta.add_text("FBX SHA256", str(d["digest"]))
    meta.add_text("Peak", f"{d['peak_name']} frame {d['peak_frame']}; edge {a} {b}; min(idle,bind)={maximum:.8f}")
    meta.add_text("Overview frames", json.dumps(dict(zip(names, d["frames"].tolist()))))
    for image, filename in ((overview, "clips_overview.png"), (heatmap, "heatmap.png")):
        image.save(output / filename, pnginfo=meta)
    print(f"{d['peak_name']} frame {d['peak_frame']} edge {a} {b} peak {maximum:.8f}", flush=True)
    print(dict(zip(names, d["frames"].tolist())), flush=True)


if __name__ == "__main__":
    sys.dont_write_bytecode = True
    if "--draw" in sys.argv:
        with np.load(io.BytesIO(sys.stdin.buffer.read()), allow_pickle=False) as data:
            render(dict(data), Path(sys.argv[-1]))
    else:
        source, destination = (Path(p).resolve() for p in sys.argv[sys.argv.index("--") + 1:])
        data = collect(source)
        buffer = io.BytesIO()
        np.savez(buffer, **data)
        subprocess.run([shutil.which("python") or "python", "-B", str(Path(__file__).resolve()),
                        "--draw", str(destination)], input=buffer.getvalue(), check=True)
