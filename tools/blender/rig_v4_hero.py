"""Re-skin the shipped hero. Run with blender -b --factory-startup -P THIS."""
import io
import os
from pathlib import Path
import shutil
import subprocess
import sys

import bpy
from mathutils import Matrix
import numpy as np

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from rig_v4_fbx import skinned_fbx, write_skin
from rig_v4_weights import read_weights, refine_weights, sample_transforms


def shoulder_weights(points, names, heads, old):
    """Fade the resident shoulder-volume blend to zero before the forearm."""
    height = np.ptp(points[:, 2])
    weights = old.copy()
    for side, suffix in (("Left_", ".L"), ("Right_", ".R")):
        upper = names.index(side + "UpperArm")
        lower = names.index(side + "LowerArm")
        start = abs(heads[upper, 0]) + 0.035 * height
        end = abs(heads[lower, 0]) + 0.025 * height
        t = np.clip((abs(points[:, 0]) - start) / (end - start), 0, 1)
        share = 0.45 * weights[:, upper] * (1 - t*t*(3 - 2*t))
        weights[:, upper] -= share
        weights[:, names.index("shoulder_vol" + suffix)] += 0.65 * share
        weights[:, names.index(side + "Shoulder")] += 0.35 * share
    return weights


def main():
    root = HERE.parent.parent
    source = root / "unity/Assets/Art/Characters/H01_hero/H01_hero.fbx"
    target = root / "art/raw/rig_v4/H01_hero/H01_hero.fbx"
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(source))
    arm, = (o for o in bpy.data.objects if o.type == "ARMATURE")
    mesh, = (o for o in bpy.data.objects if o.type == "MESH")
    arm.animation_data.action = None
    for bone in arm.pose.bones:
        bone.matrix_basis = Matrix.Identity(4)
    bpy.context.scene.frame_set(1)
    names = [b.name for b in arm.data.bones]
    heads = np.array([arm.matrix_world @ b.head_local for b in arm.data.bones])
    points = np.array([mesh.matrix_world @ v.co for v in mesh.data.vertices])
    edges = np.array([e.vertices[:] for e in mesh.data.edges])
    old = read_weights(mesh, names)
    seed = shoulder_weights(points, names, heads, old)
    seed = refine_weights(arm, names, points, edges, seed, both=True, seed_only=True)
    actions = sorted(bpy.data.actions, key=lambda a: a.name.split("|")[-1].split(".")[0] != "idle")
    counts = np.array([int(round(a.frame_range[1])) - int(round(a.frame_range[0])) + 1
                       for a in actions])
    poses = sample_transforms(arm, names, int(counts.max()))
    thumb = [names.index("Right_Thumb" + joint) for joint in ("Proximal", "Intermediate", "Distal")]
    payload = io.BytesIO()
    np.savez(payload, points=points, edges=edges, seed=seed, poses=poses, counts=counts,
             original=old, thumb=thumb)
    job = subprocess.run([shutil.which("python") or "python", "-B", str(HERE / "rig_v4_hero_weights.py")],
                         input=payload.getvalue(), stdout=subprocess.PIPE, check=True,
                         env={**os.environ, "OPENBLAS_NUM_THREADS": "1", "OMP_NUM_THREADS": "1"})
    weights = np.load(io.BytesIO(job.stdout), allow_pickle=False)
    if (not np.allclose(weights.sum(axis=1), 1, atol=1e-7, rtol=0)
            or np.count_nonzero(weights, axis=1).max() > 4 or weights[weights != 0].min() < 0.02):
        raise ValueError("Invalid four-influence skin")
    write_skin(source, target, *skinned_fbx(source, target, names, old, weights))


if __name__ == "__main__":
    main()
