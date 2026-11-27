# Finds a building's blank signboard and writes its UV islands + board-plane -> UV maps to JSON; tools/art/paint_sign.py
# then paints an emblem into the texture there (no extra geometry or decal).
#   blender -b -P tools/blender/sign_uv.py -- <model.fbx> <out.json> <fy> <fz> [max angle 22] [plane tolerance .012]
# fy, fz: where the signboard is in tools/blender/ortho_views.py's "side" render (the facade seen from +X), as fractions
# of the image (0..1 from the left / from the top). A ray from +X at that spot finds the board; the board's faces are
# collected by flood fill (same facing, same plane); for each UV island of the board an affine map board-plane -> UV is
# fitted, and the emblem (transparent PNG) is painted, centred on the board and filling `fill` of its smaller side.
import bpy, bmesh, sys, os, math
import numpy as np
from mathutils import Vector
import json

a = sys.argv[sys.argv.index('--') + 1:]
src, out_json, fy, fz = a[0], a[1], float(a[2]), float(a[3])
ang = float(a[4]) if len(a) > 4 else 22; tol = float(a[5]) if len(a) > 5 else .012   # loosen for boards made of planks
box = (float(a[6]), float(a[7])) if len(a) > 7 else None   # half width / height of the board in normalised render units: pick faces geometrically (loose planks)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
lo = Vector([min(p[i] for p in pts) for i in range(3)]); hi = Vector([max(p[i] for p in pts) for i in range(3)])
s = 1.0 / (hi.z - lo.z)
# ortho_views: side camera at +X, ortho_scale 1.3, model normalised to 1 unit tall, centred in x/y, feet on z = 0
yn, zn = (fy - .5) * 1.3, .5 - (fz - .5) * 1.3
target = Vector((hi.x + 1.0, yn / s + (lo.y + hi.y) / 2, zn / s + lo.z))
dg = bpy.context.evaluated_depsgraph_get()
ok, loc, nrm, idx, obj, mat = bpy.context.scene.ray_cast(dg, target, Vector((-1, 0, 0)))
if not ok: sys.exit('no hit')
print('HIT', obj.name, 'face', idx, 'normal', tuple(round(c, 3) for c in nrm))

bm = bmesh.new(); bm.from_mesh(obj.data); bm.faces.ensure_lookup_table()
mw = obj.matrix_world; nw = mw.to_3x3().inverted().transposed()
uvl = bm.loops.layers.uv.active
size = (hi - lo).length
def wn(f): return (nw @ f.normal).normalized()
n0 = wn(bm.faces[idx]); p0 = loc
seen = {idx}; todo = [bm.faces[idx]]; region = []
while todo:
    f = todo.pop(); region.append(f)
    for e in f.edges:
        for g in e.link_faces:
            if g.index in seen: continue
            seen.add(g.index)
            c = mw @ g.calc_center_median()
            if wn(g).dot(n0) > math.cos(math.radians(ang)) and abs((c - p0).dot(n0)) < tol * size:
                todo.append(g)
up = Vector((0, 0, 1)); right = up.cross(n0).normalized(); up = n0.cross(right).normalized()
if box:
    region = []
    for g in bm.faces:
        c = mw @ g.calc_center_median(); q = c - p0
        if wn(g).dot(n0) > math.cos(math.radians(ang)) and abs(q.dot(n0)) < tol * size and abs(q.dot(right)) < box[0] / s and abs(q.dot(up)) < box[1] / s:
            region.append(g)
print('board faces', len(region))

# UV islands inside the board region (faces sharing a UV-identical edge)
def key(l): return (round(l[uvl].uv.x, 5), round(l[uvl].uv.y, 5))
fset = {f.index for f in region}; island = {}; nid = 0
for f in region:
    if f.index in island: continue
    stack = [f]; island[f.index] = nid
    while stack:
        g = stack.pop()
        for l in g.loops:
            e = l.edge
            for h in e.link_faces:
                if h.index in fset and h.index not in island:
                    shared = {key(x) for x in g.loops if x.edge == e} | {key(x.link_loop_next) for x in g.loops if x.edge == e}
                    other = {key(x) for x in h.loops if x.edge == e} | {key(x.link_loop_next) for x in h.loops if x.edge == e}
                    if shared == other: island[h.index] = nid; stack.append(h)
    nid += 1

# image used by the board's material
img = None
m = obj.material_slots[bm.faces[idx].material_index].material if obj.material_slots else None
for nd in (m.node_tree.nodes if m and m.node_tree else []):
    if nd.type == 'TEX_IMAGE' and nd.image: img = nd.image; break
path = bpy.path.abspath(img.filepath) if img else ''
if not path or not os.path.exists(path):
    folder = os.path.join(os.path.dirname(os.path.abspath(src)), 'Textures')
    path = os.path.join(folder, sorted(f for f in os.listdir(folder) if f.endswith(('.png', '.jpg')) and 'eyes' not in f)[0])
allab = np.array([[(mw @ v.co - p0).dot(right), (mw @ v.co - p0).dot(up)] for f in region for v in f.verts])
out = {'texture': os.path.abspath(path), 'board': [float(x) for x in (*allab.min(0), *allab.max(0))], 'islands': []}
for iid in range(nid):
    faces = [f for f in region if island[f.index] == iid]
    A, U = [], []
    for f in faces:
        for l in f.loops:
            q = mw @ l.vert.co - p0
            A.append([q.dot(right), q.dot(up), 1.0]); U.append([l[uvl].uv.x, l[uvl].uv.y])
    A = np.array(A); U = np.array(U)
    M = np.linalg.lstsq(A, U, rcond=None)[0]
    err = float(np.abs(A @ M - U).max())
    out['islands'].append({'M': M.tolist(), 'err_uv': err, 'polys': [[[l[uvl].uv.x, l[uvl].uv.y] for l in f.loops] for f in faces]})
json.dump(out, open(out_json, 'w'))
print('WROTE', out_json, 'islands', nid, 'texture', path)
