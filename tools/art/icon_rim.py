"""Remove only edge-connected sticker stock. Run from anywhere with python -B."""
# // 12-13 (QW, owner feedback): Keep tools and the contact sheet under the project root. 建议
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage as nd

ROOT = Path(__file__).resolve().parents[2]
RES = ROOT / "unity/Assets/Resources"
CHECK = ROOT / "art/raw/qwu3_check"


# // 12-13 (QW, owner feedback): Scan the same icon families as UiKit, excluding all character art and surfaces. 建议
def icons():
    for folder in ("UI/Kit6", "UI/Kit", "UI/Kit5", "Icons/Items"):
        for p in sorted((RES / folder).glob("*.png")):
            if p.stem.startswith(("pet_", "npc_", "boss_", "btn_", "bar_", "pattern_", "deco_", "header_", "paper_")):
                continue
            if folder == "UI/Kit5" and not p.stem.startswith(("icon_", "badge_", "dot_")):
                continue
            yield p


# // 12-13 (QW, owner feedback): Only clear an exterior band with continuous ivory coverage. Keep internal highlights and existing dark linework. 建议
def clean(im, name):
    rgba = np.array(im)
    rgb = rgba[..., :3]
    alpha = rgba[..., 3]
    solid = alpha > 215
    edge = solid & ~nd.binary_erosion(solid, iterations=2)
    ivory = (rgb.min(2) >= 206) & (rgb[..., 0] >= 230)
    if (ivory & edge).sum() < max(1, edge.sum() * .42):
        return False
    size = max(im.size)
    depth = nd.distance_transform_edt(np.pad(solid, 1))[1:-1, 1:-1]
    stock = (rgb.min(2) >= 164) & (rgb.max(2).astype(int) - rgb.min(2) <= 65)
    # // 12-13 (QW, owner feedback): Stop at the original contour, including tiny breaks around the cloud and its pale interior. 建议
    limit = .095 if name.startswith("dot_") else .06 if name.startswith(("badge_", "map_pin_")) else .035
    rim = nd.binary_propagation(edge & ivory, mask=stock & (depth <= size * limit))
    core = solid & ~rim
    closed = nd.binary_closing(np.pad(core, 3), iterations=2)
    core |= solid & (depth > 2.5) & nd.binary_fill_holes(closed)[3:-3, 3:-3]
    # // 12-13 (QW, owner feedback): Discard loose bits of the old offset sticker shadow without losing detached HUD accents. 建议
    if name.startswith(("badge_", "map_pin_", "dot_")):
        labels, count = nd.label(core)
        if count:
            core = labels == np.bincount(labels.ravel())[1:].argmax() + 1
    if not core.any():
        return False
    distance = nd.distance_transform_edt(~core)
    # // 12-13 (QW, owner feedback): HUD already has an ink contour. Badges without one retain a narrow, antialiased cocoa border. 建议
    width = .65 if name.startswith("hud_") or name in ("heart", "clover", "badge_first_win_seal") else size * .022
    coverage = nd.gaussian_filter(np.clip(width + .55 - distance, 0, 1), .65)
    band = ~core & (alpha > 0)
    rgb[band] = (115, 76, 52)
    alpha[band] = np.rint(alpha[band] * coverage[band]).astype(np.uint8)
    im.paste(Image.fromarray(rgba))
    return True


# // 12-13 (QW, owner feedback): Mechanical contact sheet, same icon on paper and on a muted coloured surface. 建议
def main():
    files = list(icons())
    sheet = Image.new("RGB", (10 * 176, 88 * ((len(files) + 9) // 10)), "#F7F0DD")
    changed = 0
    for i, path in enumerate(files):
        with Image.open(path) as src:
            im = src.convert("RGBA")
        if clean(im, path.stem):
            im.save(path)
            changed += 1
            print(path.relative_to(RES))
        im.thumbnail((80, 80), Image.Resampling.LANCZOS)
        x, y = i % 10 * 176, i // 10 * 88
        sheet.paste("#94B6AC", (x + 88, y, x + 176, y + 88))
        for dx in (0, 88):
            sheet.paste(im, (x + dx + (88 - im.width) // 2, y + (88 - im.height) // 2), im)
    CHECK.mkdir(exist_ok=True, parents=True)
    sheet.save(CHECK / "icons.png")
    print(f"{len(files)} scanned, {changed} changed")


if __name__ == "__main__":
    main()
