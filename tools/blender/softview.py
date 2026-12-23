"""Quick look at a skinned FBX clip without Blender or a GPU: numpy skinning and point splats into a z-buffer.

python -B tools/blender/softview.py <io_scene_fbx folder> <model.fbx> <motion.fbx|-> <clip> <out.jpg> [frames] [views] [speed] [strides]
Views: side, front, back, three. Draws one stride; strides = how many the clip holds (2 for people, 1 for pets). For rigs
with boots it also prints heel / toe height, foot slip and how far each limb bends.
"""
from pathlib import Path
import sys

import numpy as np
from PIL import Image, ImageDraw

sys.path.insert(0, str(Path(__file__).resolve().parent))
from qvh_hold import Motion
from anim_v4_fbx import AnimationFile, FPS, child, label


def matrix(node): return np.array(node.props[0]).reshape(4, 4).T


class Skin:
    def __init__(self, fbx, texture=None):
        fb = self.fb = AnimationFile(fbx)
        mesh = max((o for o in fb.objects if o.id == b'Geometry' and o.props[2] == b'Mesh'),
                   key=lambda o: len(child(o, b'Vertices').props[0]))
        self.xyz = np.array(child(mesh, b'Vertices').props[0]).reshape(-1, 3)
        poly = np.array(child(mesh, b'PolygonVertexIndex').props[0])
        ends = np.flatnonzero(poly < 0); poly = np.where(poly < 0, ~poly, poly)
        tri, corner, start = [], [], 0
        for e in ends:
            for k in range(start + 1, e):
                tri.append((poly[start], poly[k], poly[k + 1])); corner.append((start, k, k + 1))
            start = e + 1
        self.tri, corner = np.array(tri), np.array(corner)
        uv = child(mesh, b'LayerElementUV')
        xy = np.array(child(uv, b'UV').props[0]).reshape(-1, 2)
        idx = np.array(child(uv, b'UVIndex').props[0]) if any(e.id == b'UVIndex' for e in uv.elems) else poly
        self.uv = xy[idx][corner]
        self.clusters = [o for o in fb.objects if o.id == b'Deformer' and o.props[2] == b'Cluster'
                         and any(e.id == b'Indexes' for e in o.elems)]
        self.names = [label(o) for o in self.clusters]
        self.w = np.zeros((len(self.xyz), len(self.clusters)))
        self.bind = []
        for i, c in enumerate(self.clusters):
            np.add.at(self.w[:, i], np.array(child(c, b'Indexes').props[0]), np.array(child(c, b'Weights').props[0]))
            self.bind.append(matrix(child(c, b'Transform')))
        self.w /= np.maximum(self.w.sum(1, keepdims=True), 1e-9)
        # sample points: more of them on bigger triangles
        p = self.xyz[self.tri]
        size = np.linalg.norm(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]), axis=1) ** .5
        density = max(2, 330)
        rows, bary = [], []
        for n in range(1, 41):
            hit = np.flatnonzero(np.clip(np.ceil(size * density), 1, 40).astype(int) == n)
            if not len(hit): continue
            g = [((i + .33) / n, (j + .33) / n) for i in range(n) for j in range(n - i)]
            for u, v in g:
                rows.append(hit); bary.append(np.tile([1 - u - v, u, v], (len(hit), 1)))
        self.row, self.bary = np.concatenate(rows), np.concatenate(bary)
        colour = np.full((len(self.row), 3), 190.)
        if texture and Path(texture).exists():
            im = np.array(Image.open(texture).convert('RGB').resize((1024, 1024))).astype(float)
            q = np.einsum('ij,ijk->ik', self.bary, self.uv[self.row]) % 1
            colour = im[np.clip(((1 - q[:, 1]) * 1024).astype(int), 0, 1023), np.clip((q[:, 0] * 1024).astype(int), 0, 1023)]
        self.colour = colour

    def pose(self, m, at=slice(None), only=None):
        """Chosen samples of a Motion: samples x vertices x 3, armature space. only: vertices that matter."""
        def pos(b):
            if b not in cache:
                if b not in m.parents: cache[b] = np.zeros((len(m.ticks), 3))
                else:
                    p = m.parents[b]; cache[b] = pos(p) + m.rotation(p).apply(m.track(b, 0))
            return cache[b]
        cache = {}
        self.pos = pos
        out = np.zeros((len(m.ticks[at]), len(self.xyz), 3))
        mask = np.ones(len(self.xyz), bool) if only is None else np.isin(np.arange(len(self.xyz)), only)
        for i, b in enumerate(self.names):
            hit = np.flatnonzero((self.w[:, i] > 0) & mask)
            if not len(hit): continue
            local = self.xyz[hit] @ self.bind[i][:3, :3].T + self.bind[i][:3, 3]
            rot = (m.rotation(b).as_matrix() * m.track(b, 2)[:, None, :])[at]
            out[:, hit] += self.w[hit, i][None, :, None] * (np.einsum('tij,vj->tvi', rot, local) + pos(b)[at][:, None])
        return out

    def draw(self, v, view, h=300, w=230, lift=0., zoom=.82, mid=(0, -.05, 0)):
        p = v[self.tri]
        n = np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
        a = {'side': (1, 0), 'front': (0, -1), 'back': (0, 1), 'three': (.72, -.69)}.get(view, view)       # where the camera stands
        a = np.array([*a, .12][:3], float); a /= np.linalg.norm(a)
        right = np.cross([0, 0, 1.], a); right /= np.linalg.norm(right)
        up = np.cross(a, right)
        q = np.einsum('ij,ijk->ik', self.bary, p[self.row])
        x = ((q @ right) - (np.array(mid) @ right)) * h * zoom + w / 2
        y = h * .93 - (q @ up + lift) * h * zoom
        z = q @ a
        light = np.clip(n @ np.array([.45, -.45, .77]), -1, 1) * .28 + .80
        c = np.clip(self.colour * light[self.row][:, None], 0, 255)
        ix, iy = x.astype(int), y.astype(int)
        ok = (ix >= 0) & (ix < w) & (iy >= 0) & (iy < h) & ((n @ a)[self.row] > -.05)
        order = np.argsort(z[ok], kind='stable')
        im = np.full((h, w, 3), (104, 122, 134), np.uint8)
        ground = int(h * .93)
        im[ground:ground + 1] = (70, 84, 94)
        im[iy[ok][order], ix[ok][order]] = c[ok][order].astype(np.uint8)
        return im


def sole(skin, side):
    """Heel and toe patches of the boot, from the rest mesh."""
    k = [skin.names.index(side + b) for b in ('Foot', 'Toes') if side + b in skin.names]
    boot = np.flatnonzero(skin.w[:, k].sum(1) > .6)
    low = boot[skin.rest[boot, 2] < skin.rest[boot, 2].min() + .012]
    y = skin.rest[low, 1]
    return low[y > np.quantile(y, .86)], low[(y < np.quantile(y, .40)) & (y > np.quantile(y, .16))], low[y < np.quantile(y, .10)]


def report(skin, m, v, speed, metres=1.183):
    """Per side: sole pitch and heel height at mid-stance, slip while the sole is down."""
    t = m.ticks / 46186158000
    lines = []
    for side in ('Left_', 'Right_'):
        heel, ball, toe = (v[:, k].mean(1) * metres * 100 for k in sole(skin, side))
        lows = v[:, np.concatenate(sole(skin, side))][:, :, 2].min(1) * metres * 100
        # over the ground: forward is -y, the body moves on at `speed`
        world = -ball[:, 1] + t * speed * 100
        down = ball[:, 2] < ball[:, 2].min() + 1.2
        run = np.flatnonzero(down)
        slip = 0
        for part in np.split(run, np.flatnonzero(np.diff(run) > 1) + 1):
            if len(part) > 3: slip = max(slip, np.ptp(world[part[1:-1]]))
        mid = run[len(run) // 2] if len(run) else 0
        pitch = np.degrees(np.arctan2(toe[:, 2] - heel[:, 2], heel[:, 1] - toe[:, 1]))
        flat = np.mean(heel[down, 2] < 1.6) if len(run) else 0
        lines.append(f"{side} on ground {down.mean():.2f}  heel down {flat:.0%} of it  lowest {lows.min():+.1f} cm  "
                     f"ball slip {slip:.1f} cm  pitch {pitch.min():.0f}..{pitch.max():.0f}  heel up to {heel[:, 2].max():.0f} cm")
    return lines


if __name__ == '__main__':
    from anim_v4_fbx import SOURCE
    model, motion, clip, out = sys.argv[2:6]
    frames = int(sys.argv[6]) if len(sys.argv) > 6 else 10
    views = (sys.argv[7] if len(sys.argv) > 7 else 'side,three').split(',')
    speed = float(sys.argv[8]) if len(sys.argv) > 8 else 0
    strides = float(sys.argv[9]) if len(sys.argv) > 9 else 2
    folder = Path(model).parent / 'Textures'
    tex = next(iter(sorted(folder.glob('tripo*0.jpg')) + sorted(folder.glob('*albedo.jpg')) + sorted(folder.glob('*.jpg'))), None)
    skin = Skin(model, tex)
    source = skin.fb if motion == '-' else AnimationFile(motion)
    take = next(t for t in source.stacks if t.split('|')[-1].split('.')[0] == clip)
    skin.rest = skin.xyz @ np.eye(3)
    first = next(o for o in skin.fb.objects if o.id == b'Deformer' and o.props[2] == b'Cluster')
    m = Motion(source, take)
    idle = next((t for t in skin.fb.stacks if t.split('|')[-1].split('.')[0] == 'idle'), None)
    skin.rest = skin.pose(Motion(skin.fb, idle) if idle else m, [0])[0]
    if 'Left_Foot' in skin.names and 'Left_Toes' in skin.names:
        patches = np.concatenate([p for s in ('Left_', 'Right_') for p in sole(skin, s)])
        for line in report(skin, m, skin.pose(m, only=patches), speed): print(clip, line)
    n = len(m.ticks) - 1
    pick = [round(n / strides * k / frames) for k in range(frames)]   # one stride
    v = dict(zip(pick, skin.pose(m, pick)))
    wide = 'Left_Foot' not in skin.names or 'CloudFin' in skin.names          # an animal, or the shark's tail
    look = dict(w=300, zoom=.74, mid=(skin.rest.min(0) + skin.rest.max(0)) / 2) if wide else {}
    sheet = np.concatenate([np.concatenate([skin.draw(v[k], view, **look) for k in pick], axis=1) for view in views], axis=0)
    im = Image.fromarray(sheet); d = ImageDraw.Draw(im)
    for i in range(frames): d.text((i * look.get('w', 230) + 6, 4), f'{clip} {i / frames:.2f}', fill=(255, 255, 255))
    if im.width > 3000: im = im.resize((3000, int(im.height * 3000 / im.width)))
    im.save(out, quality=90)
