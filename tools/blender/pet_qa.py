"""Pet QA: measures every clip of a rigged pet so motion and skinning faults show up as numbers, not impressions.

Written 11-28 after the owner said the pets' motions and fur were worse than the residents' had been: the review found
a sleep clip that stays standing, an eat clip that never lowers the head and loose bits floating off the shade cat,
none of which a few stills made obvious. Each helper delivery is gated on this report (Claude reviews the renders too).

Per clip (sampled frames, deformed mesh from the armature):
  sink     lowest vertex below the rest-pose ground, in pet heights (H). Anything under -0.02 H goes into the floor.
  float    highest per-frame lowest vertex: > 0.03 H means nothing touches the ground in some frame (fine mid-hop).
  stretch  worst edge length / rest length, the share of edges past 1.5x, and the bone that owns the worst edge —
           tearing, "flaps" and spikes from bad weights show up here first.
  squash   the share of edges under 0.5x (collapsed folds).
  top      90th-percentile height relative to rest: a sleep / faint must get low (sleep <= 0.70).
  nose     lowest height reached by the muzzle (front-most head vertices) in H: an eat must get <= 0.25.
  paws     how high each paw group lifts (front-left, front-right, back-left, back-right) in H: walk / run >= 0.04.
  ground   walk / run only: how fast a planted paw slides back (in place clips), i.e. the speed the body should move over
           the ground for the feet not to slip, in H per second. Walk >= 0.55; run >= 2.3 (two-legged 2.0). The game plays the
           clips up to 2.2x faster to match how fast the pet really moves (PetClips.Stride; pets follow the hero at ~3.5 m/s
           and are 0.59 m tall), so slower clips skate. Copy the measured values into PetClips.Ground.
Mesh, once: loose pieces (connected parts under 0.5 % of the vertices, away from the body) are listed as strays.
All clip numbers are measured against the first frame of idle (the bind pose of the two-legged pets is a T-pose).
With the extra argument `ref=both` (people and other T-pose-bound characters) an edge only counts as stretched or squashed
when it is past the limit against BOTH the bind T-pose and idle frame 1: with the arms down the armpit edges are short,
with the arms up (cheer, chop) they are long, and no single reference pose holds both (hero v3, 11-29).

usage: blender -b --factory-startup -P tools/blender/pet_qa.py -- <pet.fbx> [report.json] [every] [ref=both]
"""
import bpy, sys, os, json, math
import numpy as np
from mathutils import Vector

argv = sys.argv[sys.argv.index('--') + 1:]
SRC = argv[0]
OUT = argv[1] if len(argv) > 1 else None
EVERY = len(argv) > 2 and argv[2] == 'every'     # check every frame (slow) instead of ~30 per clip

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.data.objects if o.type == 'MESH' and any(m.type == 'ARMATURE' for m in o.modifiers)]
arm.animation_data_create()
dg = bpy.context.evaluated_depsgraph_get()


def world_verts(o):
    ev = o.evaluated_get(dg)
    me = ev.to_mesh()
    n = len(me.vertices)
    co = np.empty(n * 3, np.float32); me.vertices.foreach_get('co', co)
    co = co.reshape(-1, 3)
    mw = np.array(o.matrix_world, np.float32)
    co = co @ mw[:3, :3].T + mw[:3, 3]
    ev.to_mesh_clear()
    return co


def all_verts():
    dg.update()
    return np.concatenate([world_verts(o) for o in meshes])


# ---------- rest pose ----------
arm.animation_data.action = None
for pb in arm.pose.bones:
    pb.rotation_quaternion = (1, 0, 0, 0); pb.rotation_euler = (0, 0, 0); pb.location = (0, 0, 0); pb.scale = (1, 1, 1)
bpy.context.scene.frame_set(1)
bind = all_verts()
# reference pose = the first frame of idle: the two-legged pets are bound in a T-pose, and measuring their clips against
# it flagged every armpit as torn when the arms simply hang down; for the quadrupeds idle frame 1 is the bind pose anyway
idle_act = next((a for a in bpy.data.actions if a.name.split('|')[-1].split('.')[0] == 'idle'), None)
if idle_act:
    arm.animation_data.action = idle_act
    bpy.context.scene.frame_set(int(idle_act.frame_range[0]))
    rest = all_verts()
    arm.animation_data.action = None
else:
    rest = bind
ground = rest[:, 2].min()
H = rest[:, 2].max() - ground
rest_top = np.percentile(rest[:, 2] - ground, 90)

# edges, and the bone that weighs most on each vertex
edges, owner, offset = [], [], 0
for o in meshes:
    me = o.data
    e = np.empty(len(me.edges) * 2, np.int64); me.edges.foreach_get('vertices', e)
    edges.append(e.reshape(-1, 2) + offset)
    names = {g.index: g.name for g in o.vertex_groups}
    for v in me.vertices:
        best = max(v.groups, key=lambda g: g.weight, default=None)
        owner.append(names.get(best.group, '?') if best else '-')
    offset += len(me.vertices)
edges = np.concatenate(edges)
owner = np.array(owner)
rest_len = np.linalg.norm(rest[edges[:, 0]] - rest[edges[:, 1]], axis=1)
ok_edge = rest_len > 1e-6
BOTH = 'ref=both' in argv
bind_len = np.linalg.norm(bind[edges[:, 0]] - bind[edges[:, 1]], axis=1) if BOTH else None

# facing: the model's front is the side its head (highest third) leans to, along whichever horizontal axis is longer
upper = rest[rest[:, 2] > ground + 0.6 * H]
centre = rest.mean(0)
lean = upper.mean(0) - centre
span = rest.max(0) - rest.min(0)
ax = 1 if span[1] >= span[0] else 0
if abs(lean[1 - ax]) > abs(lean[ax]) * 1.5: ax = 1 - ax
sign = 1.0 if lean[ax] >= 0 else -1.0
# two-legged rigs: the feet point forward (heel -> toes); the T-pose arms otherwise make the side axis look longest
feet = [b for b in arm.data.bones if b.name.lower().endswith('foot')]
if feet:
    toe = sum(np.array(arm.matrix_world @ b.tail_local) - np.array(arm.matrix_world @ b.head_local) for b in feet)
    ax = 0 if abs(toe[0]) > abs(toe[1]) else 1
    sign = 1.0 if toe[ax] >= 0 else -1.0
# the side the face looks to, checked by eye for the blink textures (tools/eyes/eyes.json: face_pos = +Y, face_neg = -Y)
# wins over both guesses: the Tripo quadruped rigs' "Head_0" bone is not always on the head, and the hedgehog's quills lean
# its upper half backwards (the 'muzzle' measured for eat was its back)
front_src = 'guessed'
try:
    eyes_cfg = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'eyes', 'eyes.json'), encoding='utf-8'))
    # // 12-13 (QX-C, pet motion): Evolved coats keep the same forward axis. Their crests can otherwise reverse the guessed gait sign.
    key = os.path.splitext(os.path.basename(SRC))[0]
    side = eyes_cfg.get(key, eyes_cfg.get(key.removesuffix('_evo'), {})).get('side')
    if side in ('pos', 'neg'): ax, sign, front_src = 1, (1.0 if side == 'pos' else -1.0), 'eyes.json'
except (OSError, ValueError): pass
fwd = rest[:, ax] * sign
side_ax = 1 - ax
# muzzle: front-most vertices among the upper half
up_idx = np.where(rest[:, 2] > ground + 0.45 * H)[0]
nose_idx = up_idx[np.argsort(-fwd[up_idx])[:40]]
# paws: lowest vertices, split into four groups by front/back and left/right of their centre
low_idx = np.where(rest[:, 2] < ground + 0.06 * H)[0]
paws = {}
if len(low_idx) > 8:
    fmid = np.median(fwd[low_idx]); smid = np.median(rest[low_idx, side_ax])
    for name, fsel, ssel in (('FL', 1, 0), ('FR', 1, 1), ('BL', 0, 0), ('BR', 0, 1)):
        m = ((fwd[low_idx] > fmid) == bool(fsel)) & ((rest[low_idx, side_ax] > smid) == bool(ssel))
        if m.sum() >= 3: paws[name] = low_idx[m]

# ---------- loose pieces (once, rest mesh) ----------
parent = np.arange(len(bind))
def find(i):
    while parent[i] != i:
        parent[i] = parent[parent[i]]; i = parent[i]
    return i
for a, b in edges:
    ra, rb = find(a), find(b)
    if ra != rb: parent[ra] = rb
roots = np.array([find(i) for i in range(len(bind))])
ids, counts = np.unique(roots, return_counts=True)
main = ids[np.argmax(counts)]
strays = []
main_pts = bind[roots == main]
for r, c in zip(ids, counts):
    if r == main or c > 0.005 * len(bind): continue
    pts = bind[roots == r]
    cpos = pts.mean(0)
    d = min(float(np.min(np.linalg.norm(main_pts - p, axis=1))) for p in pts[::max(1, len(pts) // 40)]) / H   # nearest gap to the body
    if d > 0.04:   # eyes and badges are often separate shells sitting on the surface: only report real gaps
        strays.append({'verts': int(c), 'at_H': [round(float(x), 2) for x in (cpos - [centre[0], centre[1], ground]) / H], 'gap_H': round(float(d), 3),
                       'bone': str(owner[roots == r][0])})

# ---------- clips ----------
report = {'file': SRC, 'H': round(float(H), 4), 'strays': strays, 'clips': {}}
print(f'QA {SRC}  H={H:.3f}  front={"+-"[sign < 0]}{"XY"[ax]} ({front_src})  verts={len(rest)}  paw groups={list(paws)}')
print(f'  strays: {strays if strays else "none"}')
four_legged = any(a.name.split('|')[-1].split('.')[0] == 'sleep' for a in bpy.data.actions)   # pet_motions.py rigs
for act in sorted(bpy.data.actions, key=lambda a: a.name):
    name = act.name.split('|')[-1].split('.')[0]          # Tripo's website takes end in .001
    arm.animation_data.action = act
    f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
    step = 1 if EVERY else max(1, (f1 - f0) // 30)
    sink, flt, smax, sshare, qshare, tops, nose = 0.0, 0.0, 0.0, 0.0, 0.0, [], []
    worst_bone, paw_z, slide, prev = '-', {k: [] for k in paws}, [], None
    for f in range(f0, f1 + 1, step):
        bpy.context.scene.frame_set(f)
        v = all_verts()
        z = v[:, 2] - ground
        sink = min(sink, z.min() / H)
        flt = max(flt, z.min() / H)
        ln = np.linalg.norm(v[edges[:, 0]] - v[edges[:, 1]], axis=1)
        ratio = np.where(ok_edge, ln / np.maximum(rest_len, 1e-9), 1.0)
        squash = ratio
        if BOTH:
            rb = np.where(bind_len > 1e-6, ln / np.maximum(bind_len, 1e-9), 1.0)
            ratio, squash = np.minimum(ratio, rb), np.maximum(ratio, rb)
        i = int(np.argmax(ratio))
        if ratio[i] > smax: smax = float(ratio[i]); worst_bone = str(owner[edges[i, 0]])
        sshare = max(sshare, float((ratio > 1.5).mean()))
        qshare = max(qshare, float((squash < 0.5).mean()))
        tops.append(np.percentile(z, 90) / rest_top)
        nose.append(z[nose_idx].mean() / H)
        for k, idx in paws.items(): paw_z[k].append(z[idx].mean() / H)
        if prev is not None:   # vertices touching the ground in both frames: how fast they slide back
            touch = (z < 0.012 * H) & (prev[1] < 0.012 * H)
            slide += list(-(v[touch, ax] - prev[0][touch, ax]) * sign / H)
        prev = (v, z)
    c = {'frames': [f0, f1], 'sink_H': round(sink, 3), 'float_H': round(flt, 3), 'stretch_max': round(smax, 2), 'stretch_bone': worst_bone,
         'edges_over_1.5x_pct': round(100 * sshare, 2), 'edges_under_0.5x_pct': round(100 * qshare, 2),
         'top_min': round(float(min(tops)), 2), 'nose_min_H': round(float(min(nose)), 3),
         'paw_lift_H': {k: round(float(max(zs) - min(zs)), 3) for k, zs in paw_z.items()}}
    if name in ('walk', 'run'):
        fps = bpy.context.scene.render.fps / bpy.context.scene.render.fps_base
        c['ground_Hps'] = round(float(np.median(slide)) * fps / step, 3) if len(slide) > 20 else None
    fails = []
    if sink < -0.02: fails.append('sinks into ground')
    if smax > 1.8 or sshare > 0.005: fails.append(f'stretch ({worst_bone})')
    if qshare > 0.01: fails.append('collapsed edges')
    if name == 'sleep' and c['top_min'] > 0.70: fails.append('sleep stays tall')
    if name == 'eat' and c['nose_min_H'] > 0.25: fails.append('eat never lowers the muzzle')
    if four_legged and name in ('walk', 'run') and paws and min(c['paw_lift_H'].values()) < 0.04: fails.append('paws barely lift')
    if name in ('idle', 'walk', 'eat', 'sleep') and flt > 0.03: fails.append('floats')
    if c.get('ground_Hps') is not None:
        need = {'walk': 0.9, 'run': 4.5 if four_legged else 3.6}[name]
        if c['ground_Hps'] < need: fails.append(f'{name} too slow for the ground ({c["ground_Hps"]} < {need} H/s, feet skate)')
    c['fails'] = fails
    report['clips'][name] = c
    print(f'  {name:16s} sink {sink:+.3f} float {flt:.3f} stretch {smax:.2f} ({worst_bone}) >1.5x {100*sshare:.2f}% <0.5x {100*qshare:.2f}% '
          f'top {min(tops):.2f} nose {min(nose):.3f} paws {c["paw_lift_H"]}' + (f' ground {c["ground_Hps"]} H/s' if c.get('ground_Hps') is not None else '') + f'  {"FAIL: " + "; ".join(fails) if fails else "ok"}')
if OUT:
    with open(OUT, 'w', encoding='utf-8') as fh: json.dump(report, fh, ensure_ascii=False, indent=1, default=float)
print('QA DONE')
