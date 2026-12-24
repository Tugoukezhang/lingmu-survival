# 宠物工具（2026-12-25，Claude）

工作目录是 `D:/ClaudeTools/r33`（原图备份 `bak/pets`、`bak/grown`）。换机器时先改各文件开头的路径。

| 想做什么 | 用哪个 |
|---|---|
| 重画皮毛 | `pet_groom.py`：从鼻尖开始沿表面梳毛，三种粗细的笔触叠在一起 |
| 改进化形态的角、鬃毛、披风、翅膀 | 改 `pet_recipes.py`，再运行 `pet_grown.py --geo --write <P00_fox_evo …>`。部件形状在 `parts.py`，写回 FBX 的是 `pet_grown_write.py` |
| 把画好的鱼从白底上抠下来 | `cut_fish.py` |
