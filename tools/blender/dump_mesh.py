# Writes a model's triangles in its rest pose (world positions + texture coordinates) to an .npz, framed the same way as
# face_render.py, so tools/eyes/make_blink.py can map texture pixels to the front view without Blender.
#   blender -b --factory-startup -P dump_mesh.py -- <model.fbx> <out.npz>
import bpy, sys
import numpy as np

argv = sys.argv[sys.argv.index('--') + 1:]
src, out = argv[0], argv[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
arm = next((o for o in bpy.data.objects if o.type == 'ARMATURE'), None)
if arm: arm.data.pose_position = 'REST'
bpy.context.view_layer.update()
P, UV = [], []
for o in bpy.data.objects:
    if o.type != 'MESH': continue
    me = o.data; me.calc_loop_triangles()
    uvl = me.uv_layers.active.data
    mw = o.matrix_world
    co = np.array([tuple(mw @ v.co) for v in me.vertices], dtype=np.float32)
    for t in me.loop_triangles:
        P.append(co[list(t.vertices)])
        UV.append([tuple(uvl[l].uv) for l in t.loops])
P = np.array(P, dtype=np.float32); UV = np.array(UV, dtype=np.float32)
np.savez_compressed(out, P=P, UV=UV)
print('MESH', out, len(P), 'triangles')
