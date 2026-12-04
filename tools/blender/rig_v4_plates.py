"""CPU rendering worker used by rig_v4_review.py. NPZ on stdin, PNGs in a ZIP on stdout."""
import io
import sys
from zipfile import ZipFile

import numpy as np
from numba import njit
from PIL import Image, ImageDraw, ImageFont


@njit(cache=False)
def draw_triangles(points, faces, uv, texture, light, pixels):
    h, w = pixels.shape[:2]
    depth = np.full((h, w), -np.inf)
    th, tw = texture.shape[:2]
    for i, (a, b, c) in enumerate(faces):
        xa, ya, za = points[a]
        xb, yb, zb = points[b]
        xc, yc, zc = points[c]
        det = (yb - yc) * (xa - xc) + (xc - xb) * (ya - yc)
        if abs(det) < 1e-8:
            continue
        for y in range(max(0, int(np.floor(min(ya, yb, yc)))), min(h, int(max(ya, yb, yc)) + 1)):
            for x in range(max(0, int(np.floor(min(xa, xb, xc)))), min(w, int(max(xa, xb, xc)) + 1)):
                s = ((yb - yc) * (x + 0.5 - xc) + (xc - xb) * (y + 0.5 - yc)) / det
                t = ((yc - ya) * (x + 0.5 - xc) + (xa - xc) * (y + 0.5 - yc)) / det
                r = 1.0 - s - t
                z = s * za + t * zb + r * zc
                if min(s, t, r) < 0 or z <= depth[y, x]:
                    continue
                depth[y, x] = z
                u = (s * uv[i, 0, 0] + t * uv[i, 1, 0] + r * uv[i, 2, 0]) % 1
                v = (s * uv[i, 0, 1] + t * uv[i, 1, 1] + r * uv[i, 2, 1]) % 1
                color = texture[int((1 - v) * (th - 1)), int(u * (tw - 1))]
                shade = s * light[a] + t * light[b] + r * light[c]
                for channel in range(3):
                    pixels[y, x, channel] = min(255, color[channel] * shade)


def render(d):
    name = str(d["name"])
    faces, uv = d["faces"], d["uv"]
    poses, peak = d["scenes"], d["peak"]
    tex = Image.open(io.BytesIO(d["texture"].tobytes())).convert("RGB")
    tex.thumbnail((1536, 1536), Image.Resampling.LANCZOS)
    texture = np.asarray(tex)
    front = np.zeros(3)
    front[int(d["axis"])] = float(d["sign"])
    cameras = (front, np.roll(front[:2], 1).tolist() + [0.0])
    low = np.minimum(poses.min(axis=(0, 1)), peak.min(0))
    high = np.maximum(poses.max(axis=(0, 1)), peak.max(0))
    centre = 0.5 * (low + high)
    span = max(high - low) * 1.10
    colors = np.array([[127, 148, 155], [51, 157, 155], [247, 208, 82],
                       [238, 103, 52], [160, 36, 74]])
    ticks = [1, 1.25, 1.5, 1.8, 2.0]
    gradient = np.stack([np.interp(np.linspace(1, 2, 256), ticks, c) for c in colors.T], axis=1)
    gradient = gradient.astype(np.uint8)[None, :, :]
    heat_uv = np.zeros_like(uv)
    heat_uv[:, :, 0] = np.clip(d["heat"][faces] - 1, 0, 0.99999)
    font = ImageFont.load_default(size=16)
    heading = ImageFont.load_default(size=22)
    ink = (30, 49, 56)
    white = (248, 249, 247)

    def view(positions, cam, size, heat=False):
        camera = np.asarray(cam)
        right = np.cross([0., 0., 1.], camera)
        relative = positions - centre
        scale = 2 * size / span
        projection = np.stack((size + (relative @ right) * scale, size - relative[:, 2] * scale,
                               positions @ camera), axis=1)
        bg = np.full((2 * size, 2 * size, 3), white, np.uint8)
        floor = int(size - (float(d["ground"]) - centre[2]) * scale)
        if 0 <= floor < 2 * size:
            bg[floor:] = (230, 234, 232)
            bg[floor:floor + 1] = (152, 162, 161)
        normals = np.zeros_like(positions)
        fn = np.cross(positions[faces[:, 1]] - positions[faces[:, 0]],
                      positions[faces[:, 2]] - positions[faces[:, 0]])
        for col in faces.T:
            np.add.at(normals, col, fn)
        normals /= np.maximum(1e-12, np.linalg.norm(normals, axis=1, keepdims=True))
        light_dir = 0.6 * camera - 0.3 * right + np.array([0, 0, 0.7])
        light = np.ones(len(positions)) if heat else 0.81 + 0.24 * np.maximum(0, normals @ light_dir)
        draw_triangles(projection, faces, heat_uv if heat else uv, gradient if heat else texture, light, bg)
        im = Image.fromarray(bg).resize((size, size), Image.Resampling.LANCZOS)
        if heat:
            draw = ImageDraw.Draw(im)
            pts = projection[d["peak_edge"], :2] * 0.5
            x, y = pts.mean(axis=0)
            draw.ellipse((x - 10, y - 10, x + 10, y + 10), outline=(32, 35, 40), width=2)
            draw.line([tuple(k) for k in pts], fill=(167, 19, 63), width=2)
        return im

    cell = 222
    row = 26 + cell
    band = 34 + 2 * row
    sheet = Image.new("RGB", (4 * cell, 42 + band * (len(poses) // 4)), white)
    draw = ImageDraw.Draw(sheet)
    draw.text((12, 8), name, ink, heading)
    for i, pose in enumerate(poses):
        x = (i % 4) * cell
        y = 42 + (i // 4) * band
        if i % 4 == 0:
            draw.rectangle((0, y, sheet.width, y + 33), fill=(221, 230, 229))
            draw.text((12, y + 5), str(d["clips"][i]), ink, heading)
        for j, camera in enumerate(cameras):
            top = y + 34 + j * row
            label = ("Front", "Side")[j]
            draw.text((x + 9, top + 4), f"{label}    frame {d['frames'][i]}", ink, font)
            sheet.paste(view(pose, camera, cell), (x, top + 26))
    heatmap = Image.new("RGB", (880, 560), white)
    draw = ImageDraw.Draw(heatmap)
    draw.text((12, 10), f"{name}   run   frame {int(d['peak_frame'])}   peak {float(d['maximum']):.3f}x", ink, heading)
    for j, camera in enumerate(cameras):
        heatmap.paste(view(peak, camera, 440, True), (440 * j, 60))
        draw.text((12 + 440 * j, 40), ("Front", "Side")[j], ink, font)
    draw.text((12, 516), "Ring marks the projected peak edge", ink, font)
    for i, (tick, color) in enumerate(zip(ticks, colors)):
        x = 412 + 94 * i
        draw.rectangle((x, 516, x + 14, 532), fill=tuple(color))
        draw.text((x + 18, 515), f"{tick:g}x" + ("+" if i == 4 else ""), ink, font)
    return {"clips_overview.png": sheet, "heatmap.png": heatmap}


if __name__ == "__main__":
    with np.load(io.BytesIO(sys.stdin.buffer.read()), allow_pickle=False) as data:
        images = render(dict(data))
    output = io.BytesIO()
    with ZipFile(output, "w") as archive:
        for filename, image in images.items():
            buffer = io.BytesIO()
            image.save(buffer, format="PNG")
            archive.writestr(filename, buffer.getvalue())
    sys.stdout.buffer.write(output.getvalue())
