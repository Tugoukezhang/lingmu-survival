"""Refine the baked output of acorn_v3_rig.py. Usage: blender -b -P THIS -- old.fbx new.fbx"""
from pathlib import Path
import sys

import bpy
import numpy as np
from mathutils import Matrix

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from rig_v4_weights import read_weights, refine_weights
from rig_v4_fbx import skinned_fbx, write_skin


def prepare(source, target):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(source))
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    mesh = next(o for o in bpy.data.objects if o.type == "MESH")
    arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    bpy.context.scene.frame_set(1)
    names = [b.name for b in arm.data.bones]
    co = np.asarray([mesh.matrix_world @ v.co for v in mesh.data.vertices])
    edges = np.asarray([edge.vertices[:] for edge in mesh.data.edges])
    old = read_weights(mesh, names)
    # At the paw roots three torso bones used three of the four mobile slots.
    # Give that part of the belly one trunk influence and leave room for the leg chain.
    height = (co[:, 2] - co[:, 2].min()) / np.ptp(co[:, 2])
    u = np.clip((height - 0.15) / 0.17, 0, 1)
    trunk = 1 - u*u*(3 - 2*u)
    seed = old.copy()
    for name in ("Hips", "Chest"):
        share = seed[:, names.index(name)] * trunk
        seed[:, names.index(name)] -= share
        seed[:, names.index("Spine")] += share
    new = refine_weights(arm, names, co, edges, seed, both=False)
    return skinned_fbx(source, target, names, old, new)


def main():
    source, target = [Path(p).resolve() for p in sys.argv[sys.argv.index("--") + 1:]]
    if source == target:
        raise ValueError("Choose a separate output FBX")
    write_skin(source, target, *prepare(source, target))


if __name__ == "__main__":
    main()
