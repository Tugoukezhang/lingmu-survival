"""Run inside Blender: collapse the solid part of kit pieces. in.npz per piece: v (n,3) welded corners, f (m,3) faces, uv (m,3,2), col (m,3,4). For every ratio
one result with the same names is written next to it."""
import sys, glob, os
import bpy, numpy as np
from mathutils.bvhtree import BVHTree
folder = sys.argv[sys.argv.index('--') + 1]; ratios = [float(x) for x in sys.argv[sys.argv.index('--') + 2].split(',')]
for path in sorted(glob.glob(folder + '/*.in.npz')):
    d = np.load(path); v, f, uv, col = d['v'], d['f'], d['uv'], d['col']; name = os.path.basename(path)[:-7]
    me = bpy.data.meshes.new(name); me.from_pydata(v.tolist(), [], f.tolist()); me.update()
    if len(me.polygons) != len(f): print('LOST', name, len(f), len(me.polygons)); continue
    layer = me.uv_layers.new(name='uv'); layer.data.foreach_set('uv', uv.reshape(-1).astype(np.float32))
    c = me.color_attributes.new('c', 'FLOAT_COLOR', 'CORNER'); c.data.foreach_set('color', col.reshape(-1).astype(np.float32))
    rng = np.random.default_rng(5); T = v[f]; area = np.linalg.norm(np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]), axis=1); old = BVHTree.FromPolygons(v.tolist(), f.tolist())
    def spread(T, area, n):
        i = rng.choice(len(T), n, p=area / area.sum()); r = rng.random((n, 2)); r = np.where(r.sum(1, keepdims=True) > 1, 1 - r, r); return T[i, 0] + (T[i, 1] - T[i, 0]) * r[:, :1] + (T[i, 2] - T[i, 0]) * r[:, 1:]
    probe = np.concatenate((spread(T, area, 5000), v[rng.permutation(np.unique(f))[:5000]]))
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob); mod = ob.modifiers.new('d', 'DECIMATE'); mod.decimate_type = 'COLLAPSE'; mod.use_collapse_triangulate = True
    for r in ratios:
        mod.ratio = r; dg = bpy.context.evaluated_depsgraph_get(); dg.update(); e = ob.evaluated_get(dg).to_mesh(); e.calc_loop_triangles(); t = e.loop_triangles; m = len(t)
        loops = np.empty(m * 3, np.int64); t.foreach_get('loops', loops); verts = np.empty(m * 3, np.int64); t.foreach_get('vertices', verts)
        P = np.empty(len(e.vertices) * 3, np.float32); e.vertices.foreach_get('co', P); U = np.empty(len(e.loops) * 2, np.float32); e.uv_layers['uv'].data.foreach_get('uv', U); C = np.empty(len(e.loops) * 4, np.float32); e.color_attributes['c'].data.foreach_get('color', C)
        Q = P.reshape(-1, 3); new = BVHTree.FromPolygons(Q.tolist(), verts.reshape(-1, 3).tolist()); Tn = Q[verts].reshape(-1, 3, 3); an = np.linalg.norm(np.cross(Tn[:, 1] - Tn[:, 0], Tn[:, 2] - Tn[:, 0]), axis=1)
        there = np.array([new.find_nearest(q)[3] for q in probe.tolist()]); back = np.array([old.find_nearest(q)[3] for q in spread(Tn, an, 5000).tolist()]); err = [max(np.quantile(there, k), np.quantile(back, k)) for k in (.95, .99, 1)]
        np.savez(f'{folder}/{name}.{r:.3f}.npz', err=err, p=P.reshape(-1, 3)[verts].reshape(-1, 3, 3), uv=U.reshape(-1, 2)[loops].reshape(-1, 3, 2), c=C.reshape(-1, 4)[loops].reshape(-1, 3, 4)); print(f'{name:14s} {r:.2f} {len(f):6d} -> {m:6d}   95% {err[0] * 100:.2f}  99% {err[1] * 100:.2f}  worst {err[2] * 100:.1f} cm'); ob.evaluated_get(dg).to_mesh_clear()
    bpy.data.objects.remove(ob); bpy.data.meshes.remove(me)
