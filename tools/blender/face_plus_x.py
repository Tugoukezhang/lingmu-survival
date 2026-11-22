# Turns a model to face +X (what tools/blender/rig_pet.py and tools/rig/*.json assume): Tripo exports since 11-22 face -Y.
#   blender -b -P tools/blender/face_plus_x.py -- <in.glb> <out.glb> [degrees about Z, default 90]
import bpy, sys, math
a = sys.argv[sys.argv.index('--') + 1:]
src, out = a[0], a[1]; deg = float(a[2]) if len(a) > 2 else 90.0
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
from mathutils import Matrix
R = Matrix.Rotation(math.radians(deg), 4, 'Z')
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
for o in meshes:                                   # bake world transform + turn into the vertices, then flatten the hierarchy
    o.data.transform(R @ o.matrix_world)
for o in meshes:
    o.parent = None; o.matrix_world = Matrix.Identity(4)
for o in [o for o in bpy.context.scene.objects if o.type != 'MESH']: bpy.data.objects.remove(o)
bpy.ops.export_scene.gltf(filepath=out, export_format='GLB')
print('TURNED', out, deg, len(meshes), 'meshes')
