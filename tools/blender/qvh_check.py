"""Blender 4.2 -b -t 1 --factory-startup -P tools/blender/qvh_check.py -- before|after [sheets]."""
import sys
import math
from pathlib import Path

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import bpy
import numpy as np
from io_scene_fbx import fbx_utils_threading, parse_fbx
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from anim_v4_fbx import SOURCE, aliases, child, label
from anim_v4_review import world_verts, stamp, unit

# // 12-13 (QV, review round 11): Reproduce Hold, ActionClip and the screenshot times on the imported meshes. 建议
OUT = SOURCE.parents[5]/"art/raw/qvh_check"
TOOLS = {"axe_chop": ("T01_axe", .55, 24, 34.8), "pick_strike": ("T02_pickaxe", .57, 32, 38.4),
         "hoe_dig": ("T03_hoe", .9, 54, 61.2), "water": ("T04_can", .34, 6, 14.4),
         "net_throw": ("T05_net", .66, 16, 23)}
MOVE = {"idle": 0, "walk": 14, "run": 16}
FISH = ("fish_cast", "fish_wait", "fish_reel")
args = sys.argv[sys.argv.index("--")+1:]
after = args[0] == "after"
source = OUT/"candidate.fbx" if after and (OUT/"candidate.fbx").exists() else SOURCE
fbx_utils_threading._MULTITHREADING_ENABLED = False


# // 12-13 (QV, review round 11): Restrict the in-memory import to the tested takes on the shared machine.
def import_hero():
    parse = parse_fbx.parse
    names = aliases()
    keep = {names[c] for c in (*MOVE, *TOOLS, *FISH)}

    def select(path):
        tree, version = parse(path)
        objects = child(tree, b"Objects").elems
        links = child(tree, b"Connections").elems
        omit = {o.props[0] for o in objects if o.id == b"AnimationStack" and label(o) not in keep}
        for _ in range(3):
            omit |= {l.props[1] for l in links if l.props[2] in omit}
        objects[:] = [o for o in objects if o.props[0] not in omit]
        links[:] = [l for l in links if not omit.intersection(l.props[1:3])]
        return tree, version

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 24
    parse_fbx.parse = select
    try:
        bpy.ops.import_scene.fbx(filepath=str(source), anim_offset=0, use_image_search=False)
    finally:
        parse_fbx.parse = parse
    arm, = (o for o in bpy.data.objects if o.type == "ARMATURE")
    mesh, = (o for o in bpy.data.objects if o.type == "MESH")
    actions = {}
    for act in bpy.data.actions:
        short = act.name.split("|")[-1]
        alias, = (k for k, v in names.items() if v.startswith(short))
        actions[alias] = act
    assert set(actions) == set(MOVE) | set(TOOLS) | set(FISH)
    return arm, mesh, actions


# // 12-13 (QV, review round 11): Use the serialized HomeIsland orbit, the right profile and the close-up test camera.
class View:
    def __init__(self, yaw=0, pitch=.34, distance=330/48):
        s, c = math.sin(yaw), math.cos(yaw)
        back = np.array([-s*math.cos(pitch), c*math.cos(pitch), math.sin(pitch)])
        right = np.array([-c, -s, 0])
        self.axes = np.array([right, np.cross(back, right), back])
        self.eye = back*distance + [0, 0, 52/48]
        self.focus = 450/math.tan(math.radians(25))

    def screen(self, xyz):
        local = (xyz-self.eye) @ self.axes.T
        return -self.focus * local[:, :2]/local[:, 2:]


def triangles(mesh):
    mesh.data.calc_loop_triangles()
    return np.array([p.vertices[:] for p in mesh.data.loop_triangles], np.int32)


# // 12-13 (QV, review round 11): Preserve the origin, transformed bounding axes, can inversion and net opening in Hold.
class Tool:
    def __init__(self, clip, graph):
        self.clip = clip
        stem, length, _, _ = TOOLS[clip]
        path = SOURCE.parents[2]/"Props"/stem/(stem+".fbx")
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False, use_image_search=False)
        obj, = (o for o in set(bpy.data.objects)-before if o.type == "MESH")
        xyz = world_verts(obj, graph)
        self.tri = triangles(obj)
        size = np.ptp(xyz, axis=0)
        centre = (xyz.max(0)+xyz.min(0))*.5
        order = np.argsort(-size)
        ai, wi = order[0], order[2 if clip == "net_throw" else 1]
        along, work = np.eye(3)[[ai, wi]]
        if centre[ai] < 0:
            along *= -1
        if centre[wi] < 0:
            work *= -1
        self.sign = -1 if clip == "water" else 1
        work *= self.sign
        src = np.stack((np.cross(work, along), along, work)).T * (length/size[ai])
        self.xyz = xyz @ src
        self.tip = (centre + along*size[ai]*.5 + work*size[wi]*.16) @ src
        # // 12-13 (QV, review round 11): Include the entire can, and the distal half including rim and blade. 建议
        self.end = self.xyz[:, 1] >= (0 if self.sign < 0 else self.xyz[:, 1].max() - length*.5)
        if self.sign < 0:
            self.end[:] = True
        self.obj = obj
        self.source = src
        obj.hide_render = True

    def place(self, joints):
        hand, mid, index, pinky = joints[:4]
        f = unit(mid-hand)
        a = index-pinky if after else -np.cross(f, [0, 0, 1])
        a = unit(a - f*a.dot(f))
        grip = hand + np.linalg.norm(mid-hand)*(.55*f-.28*np.cross(f, a))
        # // 12-13 (QV, review round 11): The palm's little-to-index direction now follows the finger roots. 建议
        angle = math.radians(7 if after else 0)
        diagonal = math.radians(39 if after else 0)
        a = a*math.cos(diagonal) + np.cross(f, a)*math.sin(diagonal)
        c, s = math.cos(angle), math.sin(angle)
        along, work = a*c+f*s, self.sign*(f*c-a*s)
        # // 12-13 (QV, review round 11): Can-specific roll in the mirrored Unity coordinate system. 建议
        if after and self.sign < 0:
            roll = math.radians(46)
            work = work*math.cos(roll)+np.cross(work, along)*math.sin(roll)
        axes = np.stack((np.cross(work, along), along, work))
        self.matrix = Matrix.Translation(Vector(grip)) @ Matrix((self.source @ axes).T).to_4x4()
        return self.xyz@axes+grip, self.tip@axes+grip, math.degrees(math.asin(along[2]))


# // 12-13 (QV, review round 11): Count projected triangle intersections, not just isolated vertices or overlapping boxes.
def covers(xy, faces, lo, hi):
    if np.any(xy.max(0) < lo) or np.any(xy.min(0) > hi):
        return False
    tri = xy[faces] - (hi+lo)*.5
    radius = (hi-lo)*.5
    tri = tri[np.all((tri.min(1) <= radius) & (tri.max(1) >= -radius), axis=1)]
    if not len(tri):
        return False
    edges = np.roll(tri, 1, axis=1)-tri
    axes = edges[:, :, ::-1]*[1, -1]
    extent = np.abs(axes)@radius
    dots = tri @ axes.transpose(0, 2, 1)
    return np.any(np.all((dots.min(1) <= extent) & (dots.max(1) >= -extent), axis=1))


def clearance(head, end):
    # // 12-13 (QV, review round 11): Bound the actual silhouette gap from below with separating axes. 建议
    d = np.maximum(head.min(0)-end.max(0), end.min(0)-head.max(0))
    bound = np.linalg.norm(np.maximum(0, d))
    if bound > 17:
        return bound
    a = np.arange(0, np.pi, np.pi/48)
    dirs = np.stack((np.cos(a), np.sin(a)))
    h, p = head@dirs, end@dirs
    return max(bound, (h.min(0)-p.max(0)).max(), (p.min(0)-h.max(0)).max())


def intersects(a, af, b, bf):
    # // 12-13 (QV, review round 11): Broad phase first, then real deformed triangles for the cap and the off hand.
    aa, bb = a[verts[id(af)]], b[verts[id(bf)]]
    lo = np.maximum(aa.min(0), bb.min(0))
    hi = np.minimum(aa.max(0), bb.max(0))
    if np.any(hi < lo):
        return False
    def tree(xyz, faces):
        tri = xyz[faces]
        ok = np.all((tri.min(1) <= hi) & (tri.max(1) >= lo), axis=1)
        return BVHTree.FromPolygons(xyz[faces[ok]].reshape(-1,3).tolist(),
                                    np.arange(ok.sum()*3).reshape(-1, 3).tolist(), all_triangles=True)
    return bool(tree(a, af).overlap(tree(b, bf)))


# // 12-13 (QV, review round 11): Scan actual mesh crossings from the torso to the right elbow, ignoring tiny holes. 建议
def opening(points, triangles, joints):
    elbow, spine = joints[4:6]
    left, right = sorted([elbow[0], spine[0]])
    if right-left < 1:
        return 0.
    tri_y = points[:,1][triangles]
    lo = np.minimum(np.minimum(tri_y[:,0], tri_y[:,1]), tri_y[:,2])
    hi = np.maximum(np.maximum(tri_y[:,0], tri_y[:,1]), tri_y[:,2])
    widths = []
    for y in elbow[1]+np.arange(-2, 3):
        # // 12-13 (QV, review round 11): Merge every solid triangle span before measuring the open interval.
        a = points[triangles[(lo <= y) & (hi > y)]]
        b = np.roll(a, 1, axis=1)
        hit = (a[:, :, 1] > y) != (b[:, :, 1] > y)
        a, b = a[hit], b[hit]
        x = (a[:,0]+(b[:,0]-a[:,0])*((y-a[:,1])/(b[:,1]-a[:,1]))).reshape(-1,2)
        start = np.minimum(x[:,0], x[:,1])
        end = np.maximum(x[:,0], x[:,1])
        order = np.argsort(start)
        gaps = np.minimum(start[order][1:], right)-np.maximum(np.maximum.accumulate(end[order])[:-1], left)
        widths.append(np.max(gaps, initial=0))
    return np.median(widths)


# // 12-13 (QV, review round 11): Use the real deformed head, hair and cap together as a stricter face rectangle.
arm, mesh, actions = import_hero()
graph = bpy.context.evaluated_depsgraph_get()
faces = triangles(mesh)
bones = np.array([mesh.vertex_groups[max(v.groups, key=lambda g:g.weight).group].name for v in mesh.data.vertices])
head = np.isin(bones, ["Head", "Left_Eye", "Right_Eye"])
head_faces = faces[head[faces].any(1)]
body_faces = faces[np.isin(bones, ["Spine", "Chest", "UpperChest", "Neck", "Hips"])[faces].all(1)]
# // 12-13 (QV, review round 11): Also check the wide bucket and handle heels against the overalls.
overalls = faces[np.isin(bones, ["Spine", "Hips", "Right_UpperLeg", "Right_LowerLeg", "hip_vol.R", "knee_vol.R"])[faces].all(1)]
free = np.array([n.startswith("Left_") and any(k in n for k in ("Hand", "Thumb", "Middle", "Index", "Ring", "Pinky")) for n in bones])
hand_faces = faces[free[faces].all(1)]
arm.animation_data.action = None
for b in arm.pose.bones:
    b.matrix_basis = Matrix.Identity(4)
stamp(0)
bind = world_verts(mesh, graph)
scale = 1.35/np.ptp(bind[:, 2])
origin = np.array([0, 0, bind[:, 2].min()])
tools = {k: Tool(k, graph) for k in TOOLS}
verts = {id(f): np.unique(f) for f in (hand_faces, body_faces, head_faces, overalls, *(tool.tri for tool in tools.values()))}
views = [View(), View(math.pi/2, 0), View(math.pi/2+.45, .1, 2.7), View(.7330383)]
joint_names = ("Right_Hand", "Right_MiddleProximal", "Right_IndexProximal", "Right_PinkyProximal",
               "Right_LowerArm", "Spine", "Right_UpperArm", "Head")
print("Bind", bind.min(0), bind.max(0), "head", head.sum(), "tri", len(faces), flush=True)


def sample(t, clip):
    stamp(float(t))
    xyz = world_verts(mesh, graph)
    joints = np.array([arm.matrix_world @ arm.pose.bones[n].head for n in joint_names])
    # // 12-13 (QV, review round 11): PlayerMover adds four degrees at full speed on level ground.
    transform = np.array(Matrix.Rotation(math.radians(4 if clip == "run" else 0), 3, "X")).T*scale
    return (xyz-origin)@transform, (joints-origin)@transform


def measure(clip):
    arm.animation_data.action = act = actions[clip]
    count = int(act.frame_range[1])+1
    assert act.frame_range[0] == 0
    chosen = list(tools) if clip in MOVE else ["net_throw" if clip in FISH else clip]
    records = {k: [] for k in chosen}
    gaps, off, outward = [], 0, []
    for t in range(count):
        xyz, joints = sample(t, clip)
        images = [v.screen(xyz) for v in views[:2]]
        projected = [pts[head] for pts in images]+[v.screen(xyz[head]) for v in views[2:]]
        height = [np.ptp(p[:, 1]) for p in images]
        px = 120/height[0]
        gap = opening(images[0]*px, faces, views[0].screen(joints)*px)
        gaps.append(gap)
        outward.append(math.degrees(math.asin(unit(joints[6]-joints[4])[0])))
        off += intersects(xyz, hand_faces, xyz, body_faces)
        for k in chosen:
            prop = tools[k]
            tool, tip, inclination = prop.place(joints)
            images = [v.screen(tool) for v in views]
            obscured = [covers(q, prop.tri, h.min(0), h.max(0)) for h, q in zip(projected, images)]
            bounds = [clearance(h, q[prop.end])*120/s for h, q, s in zip(projected, images, height)] if clip in MOVE else [0, 0]
            hit = intersects(xyz, head_faces, tool, prop.tri)
            cloth = after and intersects(xyz, overalls, tool, prop.tri)
            records[k].append([*obscured, *bounds, inclination, hit, tool[:, 2].min(), cloth])
    print(clip, count, "elbow(min,median,max)", np.round(np.percentile(gaps, [0,50,100]), 2),
          "spread", round(np.mean(outward), 1), "off", off, flush=True)
    for k, rows in records.items():
        r = np.array(rows)
        print(k, "overlap(game,side,09,town)", r[:, :4].sum(0).astype(int),
              "clear", np.round(r[:, 4:6].min(0), 2), "tilt", np.round([r[:,6].min(), r[:,6].max()], 2),
              "head", int(r[:,7].sum()), "low", round(r[:,8].min(), 3), "frames", np.where(r[:,0])[0][:12],
              "cloth", int(r[:,9].sum()), np.where(r[:,9])[0][:8], flush=True)
    if clip in TOOLS:
        for t in TOOLS[clip][2:]:
            xyz, joints = sample(t, clip)
            tool, tip, angle = tools[clip].place(joints)
            print("pose", t, "tip", np.round(tip, 3), "head", np.round(joints[-1], 3),
                  "angle", round(angle, 1), "floor", round(tool[:,2].min(), 3), flush=True)


# // 12-13 (QV, review round 11): Native Cycles check renders only. Crop the same lens for every column in the pair. 建议
def render():
    scene = bpy.context.scene
    camera = bpy.data.objects.new("OrbitCamera", bpy.data.cameras.new("OrbitCamera"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.sensor_fit = "VERTICAL"
    camera.data.lens = camera.data.sensor_height/(2*math.tan(math.radians(25)))
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 4
    scene.cycles.max_bounces = 0
    scene.cycles.use_denoising = False
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "BW"
    scene.view_settings.view_transform = "Standard"
    scene.world = bpy.data.worlds.new("White")
    scene.world.color = (1, 1, 1)
    black = bpy.data.materials.new("Black")
    black.diffuse_color = (0, 0, 0, 1)
    scene.view_layers[0].material_override = black
    scene.render.use_border = scene.render.use_crop_to_border = True
    # // 12-13 (QV, review round 11): Match hero_axe and the other screenshot times. Wet soil is filmed from behind. 建议
    close = dict(zip(TOOLS, (24, 21.6, 46.8, 19.2, 16.8)))
    for k, prop in tools.items():
        prop.obj.hide_render = False
        mat = prop.obj.matrix_world.copy()
        # // 12-13 (QV, review round 11): Include a true side-on carry and the same contact with the hero facing diagonally. 建议
        cells = [*MOVE.items(), (k, TOOLS[k][2]), (k, TOOLS[k][3]), (k, close[k]), ("idle",0), (k, TOOLS[k][3])]
        for col, (clip, frame) in enumerate(cells):
            arm.animation_data.action = actions[clip]
            _, joints = sample(frame, clip)
            prop.place(joints)
            near = col == 5 and k != "water"
            v = views[2 if near else 0]
            if col == 6:
                v = views[1]
            elif col == 7:
                v = View(math.pi/4)
            world = Matrix.Rotation(math.radians(4 if clip == "run" else 0), 4, "X")
            world = world @ Matrix.Scale(scale, 4) @ Matrix.Translation(Vector(-origin))
            prop.obj.matrix_world = world.inverted() @ prop.matrix @ mat
            camera.matrix_world = (world.inverted() @ Matrix.Translation(Vector(v.eye))
                                   @ Matrix(v.axes.T).to_4x4())
            width, height = (640, 360) if near else (1600, 900)
            scene.render.resolution_x, scene.render.resolution_y = width, height
            scene.render.border_min_x, scene.render.border_max_x = .5-160/width, .5+160/width
            scene.render.border_min_y, scene.render.border_max_y = .5-179/height, .5+101/height
            scene.render.filepath = str(OUT/f"{k}_{args[0]}_{col}.png")
            bpy.ops.render.render(write_still=True)
        prop.obj.hide_render = True


# // 12-13 (QV, review round 11): Also inspect half-frames, the three sub-frame strike keys and the screenshot instants. 建议
def subframes(clip):
    arm.animation_data.action = actions[clip]
    prop = tools[clip]
    hits = []
    samples = sorted({*np.arange(.5, 71, 1.), *TOOLS[clip][2:], 25.2, 36.4, 19.2, 16.8})
    for t in samples:
        xyz, joints = sample(t, clip)
        tool, _, _ = prop.place(joints)
        if intersects(xyz, head_faces, tool, prop.tri):
            hits.append(t)
    print("Subframes", clip, len(samples), hits, flush=True)


if "sheets" in args:
    render()
if "only" not in args:
    for clip in (*TOOLS, *FISH, *MOVE):
        measure(clip)
    if after:
        for clip in TOOLS:
            subframes(clip)
