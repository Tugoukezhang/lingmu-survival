# Turns a model to face +X (what tools/blender/rig_pet.py and tools/rig/*.json assume): Tripo exports since 11-22 face -Y.
#   blender -b -P tools/blender/face_plus_x.py -- <in.glb> <out.glb> [degrees about Z, default 90] [target triangles]
# The optional triangle target decimates (collapse, UVs kept) - small furniture does not need Tripo's 25k+ triangles.
import bpy, sys, math
a = sys.argv[sys.argv.index('--') + 1:]
src, out = a[0], a[1]; deg = float(a[2]) if len(a) > 2 else 90.0; target = int(a[3]) if len(a) > 3 else 0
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
if target:
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes)
    if tris > target:
        for o in meshes:
            mod = o.modifiers.new('decimate', 'DECIMATE'); mod.ratio = target / tris; mod.use_collapse_triangulate = True
            bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier=mod.name)
        print('DECIMATED', tris, '->', sum(len(o.data.polygons) for o in meshes))
bpy.ops.export_scene.gltf(filepath=out, export_format='GLB')
print('TURNED', out, deg, len(meshes), 'meshes')
