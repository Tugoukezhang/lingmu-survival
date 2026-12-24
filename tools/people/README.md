# 人物工具（2026-12-24，Claude）

工作目录是 `D:/ClaudeTools/r33`（模型缓存 `arms/rigs`、原图备份 `bak/`）。换机器时先改各文件开头的路径。需要 Python 的 numpy、scipy、PIL、numba、scikit-image，以及 Blender 4.2 自带的 FBX 读写模块。

| 想做什么 | 用哪个 |
|---|---|
| 改站、走、说话、小习惯的全身动作 | 改 `people_clips.py`，`seeall.py <hero|ali|lumi|granny>` 看接触表，`bake_people.py` 写回 FBX，再在 Unity 里执行 `Lingmu/Update People` |
| 改主角走跑 | `tools/blender/hero_gait.py`，用 `gaitsee.py` 看 |
| 改手势（手贴脸、托腮、举手……） | 改 `table.py`，`emit.py` 写出 `Scripts/World/ActingHolds.cs` |
| 检查录像里的动作 | `motion_report.py`（静止占比、脚滑）、`maxspeed.py`（每个关节每秒最多转多少度）、`popsee.py`（跳动出现在哪一帧） |
| 重画头发、脸、皮肤 | `people_paint.py --write`，每次都从原图重画，可以反复运行 |
| 布料织纹 | `cloth_threads.py` |

`stage.py` 和 `puppet.py` 会在 Unity 之外把人物按姿势摆出来画成图，几秒一张。`stage.py` 会把身体扶正约 1 度，写着色器或导入规则时要用 `rawmesh.py` 里的原始坐标。
