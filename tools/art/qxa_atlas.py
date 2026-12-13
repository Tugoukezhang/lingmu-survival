# // 12-13 (QX, battle 2.0): Crop and pack image_gen paintings only. Front, rear, lining and bells have separate UV islands.
from pathlib import Path
import sys
from PIL import Image

dest = Path(__file__).resolve().parents[2] / "unity/Assets/Resources/Tins"
dest.mkdir(parents=True, exist_ok=True)
cuts = dict(fox=((31, 559), (594, 1210)), pup=((40, 579), (649, 1213)),
            acorn=((52, 577), (678, 1203)), shark=((32, 596), (660, 1194)),
            starbear=((31, 605), (642, 1213)), shadecat=((34, 587), (657, 1219)))
# // 12-13 (QX, battle 2.0): Reserve a full back strip instead of folding half a cheek round the back seam. 建议
if len(sys.argv) != 10:
    raise SystemExit("qxa_atlas.py fox pup acorn shark starbear shadecat swatches linings backs")


def pack(canvas, source, rect, position, size):
    patch = source.crop(rect).convert("RGB").resize(size, Image.Resampling.LANCZOS)
    canvas.paste(patch, position)


# // 12-13 (QX, battle 2.0): Leave the shared mushroom's ivory and russet regions at their original coordinates. 建议
with Image.open(sys.argv[-3]) as old, Image.open(sys.argv[-2]) as lining, Image.open(sys.argv[-1]) as backs:
    for i, (species, filename) in enumerate(zip(cuts, sys.argv[1:7])):
        with Image.open(filename) as sheet:
            for tag, (a, b) in zip(("", "_evolved"), cuts[species]):
                atlas = sheet.crop((0, 0, 1024, 1024)).convert("RGB")
                pack(atlas, sheet, (0, a, sheet.width, b), (0, 0), (1024, 512))
                y = round(backs.height * i / 6)
                pack(atlas, backs, (0, y + 4, round(backs.width * .75), y + 204), (0, 512), (1024, 256))
                x, y = (i % 3) * 418, (i // 3) * 418
                pack(atlas, lining, (x + 6, y + 6, x + 412, y + 412), (256, 768), (256, 256))
                x = 0 if species == "pup" else 836 if species == "shadecat" else 418
                pack(atlas, lining, (x + 6, 843, x + 412, 1248), (768, 768), (256, 256))
                pack(atlas, old, (0, 445, 441, 887), (0, 768), (256, 256))
                pack(atlas, old, (898, 459, 1310, 872), (512, 768), (256, 128))
                pack(atlas, old, (450, 459, 880, 872), (512, 896), (128, 128))
                pack(atlas, old, (1341, 459, 1750, 872), (640, 896), (128, 128))
                atlas.save(dest / (species + tag + ".png"))
