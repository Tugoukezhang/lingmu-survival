# // 12-13 (QX, battle 2.0): Archive only fresh, full-size PlayMode captures. Never resample or synthesize the comparison. 建议
from hashlib import sha256
from pathlib import Path
from struct import unpack


root = Path(__file__).resolve().parents[2]
out = root / "art/raw/qxb_check"
frames = root / "art/raw/qxa_check"
if not frames.is_dir():
    frames = Path("C:/Users/1/Desktop/lingmu-survival/art/raw/qxa_check")
sources = {
    "one": frames / "gale_aim_v2.png",
    "two": Path("D:/ClaudeTools/unity/ui_gale_aim.png"),
    "boss": frames / "boss_v2.png",
}

# // 12-13 (QX, battle 2.0): Validate all three before touching a previous comparison, even after a partial test run. 建议
ready = {}
for case, source in sources.items():
    before = out / f"ui_gale_frame_before_{case}.png"
    if not source.is_file() or not before.is_file():
        raise SystemExit(f"缺少样张或基线，请检查 {source} 和 {before}")
    image = source.read_bytes()
    if (len(image) < 45 or image[:8] != b"\x89PNG\r\n\x1a\n" or image[12:16] != b"IHDR"
            or image[-8:-4] != b"IEND" or unpack(">II", image[16:24]) != (1600, 900)):
        raise SystemExit(f"需要 1600×900 的原始 PNG 样张，当前文件为 {source}")
    if sha256(image).digest() == sha256(before.read_bytes()).digest() or source.stat().st_mtime <= before.stat().st_mtime:
        raise SystemExit(f"样张尚未更新，保留原有对比图。{source}")
    ready[out / f"ui_gale_frame_after_{case}.png"] = image

# // 12-13 (QX, battle 2.0): Keep the original PNG bytes and the old comparison directory local to this worktree.
for target, image in ready.items():
    target.write_bytes(image)
    print(target)
