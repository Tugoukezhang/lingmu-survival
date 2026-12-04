"""Batch the five review deliveries. blender -b --factory-startup -P THIS [-- name ...]"""
import io
import json
from pathlib import Path
import runpy
import shutil
import subprocess
import sys
from zipfile import ZipFile

import bpy
import numpy as np

HERE = Path(__file__).resolve().parent
REVIEW = Path("D:/ClaudeTools/review")


def qa(path, report, both):
    sys.argv = ["blender", "--", str(path), str(report), "every"] + (["ref=both"] if both else [])
    return runpy.run_path(str(HERE / "pet_qa.py"))


def plates(q, texture):
    """Four distinct phases in both views, plus the maximum across every run frame."""
    mesh, = q["meshes"]
    data = mesh.data
    data.calc_loop_triangles()
    faces = np.array([t.vertices[:] for t in data.loop_triangles], np.int32)
    loops = np.array([t.loops[:] for t in data.loop_triangles])
    uv = np.array([v.uv[:] for v in data.uv_layers.active.data], np.float32)[loops]
    actions = {a.name.split("|")[-1].split(".")[0]: a for a in bpy.data.actions}
    scenes, labels, frame_ids = [], [], []
    for name in q["report"]["clips"]:
        act = actions[name]
        q["arm"].animation_data.action = act
        lo, hi = map(int, act.frame_range)
        for f in np.linspace(lo, hi + 1, 4, endpoint=False).astype(int):
            bpy.context.scene.frame_set(int(f))
            scenes.append(q["all_verts"]())
            labels.append(name)
            frame_ids.append(f)
    run = actions["run"]
    q["arm"].animation_data.action = run
    a, b = q["edges"].T
    best = -1.0
    for f in range(int(run.frame_range[0]), int(run.frame_range[1]) + 1):
        bpy.context.scene.frame_set(f)
        xyz = q["all_verts"]()
        length = np.linalg.norm(xyz[a] - xyz[b], axis=1)
        ratio = np.where(q["ok_edge"], length / np.maximum(q["rest_len"], 1e-9), 1.0)
        if q["BOTH"]:
            bind = q["bind_len"]
            ratio = np.minimum(ratio, np.where(bind > 1e-6, length / np.maximum(bind, 1e-9), 1.0))
        worst = int(ratio.argmax())
        if ratio[worst] > best:
            best = float(ratio[worst])
            peak, peak_frame, peak_edge = xyz, f, q["edges"][worst]
            heat = np.ones(len(xyz), dtype=np.float32)
            np.maximum.at(heat, a, ratio)
            np.maximum.at(heat, b, ratio)
    if round(best, 2) != q["report"]["clips"]["run"]["stretch_max"]:
        raise ValueError("Heatmap peak differs from the every-frame QA report")
    payload = io.BytesIO()
    np.savez(payload, name=Path(q["SRC"]).stem, scenes=scenes, clips=labels, frames=frame_ids,
             faces=faces, uv=uv, texture=np.frombuffer(texture, dtype=np.uint8),
             axis=q["ax"], sign=q["sign"], ground=q["ground"], height=q["H"],
             peak=peak, peak_frame=peak_frame, peak_edge=peak_edge, heat=heat, maximum=best)
    result = subprocess.run([shutil.which("python") or "python", "-B", str(HERE / "rig_v4_plates.py")],
                            input=payload.getvalue(), stdout=subprocess.PIPE, check=True)
    with ZipFile(io.BytesIO(result.stdout)) as archive:
        return {n: archive.read(n) for n in ("clips_overview.png", "heatmap.png")}


def main():
    sys.dont_write_bytecode = True
    sys.path.insert(0, str(HERE))
    import resident_v3_rig as residents
    import rig_v4_acorn as acorn
    names = list(residents.RESIDENT_CFG) + ["P03_acorn"]
    requested = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else names
    for name in requested:
        if name not in names:
            raise ValueError(f"Unknown character {name}")
        both = name in residents.RESIDENT_CFG
        old = REVIEW / "residents_v3" / name if both else REVIEW / "acorn_v3"
        out = REVIEW / "rig_v4" / name
        out.mkdir(parents=True, exist_ok=True)
        old_fbx, new_fbx = old / (name + ".fbx"), out / (name + ".fbx")
        qa(old_fbx, out / (name + "_qa_before.json"), both)
        if both:
            meta = json.loads((old / (name + "_rig_meta.json")).read_text(encoding="utf-8"))
            sys.argv = ["blender", "--", meta["input_fbx"], str(new_fbx), name]
            residents.main()
        else:
            sys.argv = ["blender", "--", str(old_fbx), str(new_fbx)]
            acorn.main()
        after = qa(new_fbx, out / (name + "_qa_after.json"), both)
        image = next(im for im in bpy.data.images if im.source == "FILE" and im.filepath)
        for filename, png in plates(after, Path(bpy.path.abspath(image.filepath)).read_bytes()).items():
            (out / filename).write_bytes(png)


if __name__ == "__main__":
    main()
