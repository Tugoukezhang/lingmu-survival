# // 12-13 (QX, battle 2.0): Only crop and pack the two painted bands and the common lid swatches. 建议
from pathlib import Path
import sys
from PIL import Image

dest = Path(__file__).resolve().parents[2] / "unity/Assets/Resources/Tins"
dest.mkdir(parents=True, exist_ok=True)
cuts = dict(fox=((31, 559), (594, 1210)), pup=((40, 579), (649, 1213)),
            acorn=((52, 577), (678, 1203)), shark=((32, 596), (660, 1194)),
            starbear=((31, 605), (642, 1213)), shadecat=((34, 587), (657, 1219)))
if len(sys.argv) != 8:
    raise SystemExit("qxa_atlas.py fox pup acorn shark starbear shadecat lid")
with Image.open(sys.argv[-1]) as swatches:
    lid = swatches.convert("RGB").resize((1024, 512), Image.Resampling.LANCZOS)
for species, filename in zip(cuts, sys.argv[1:-1]):
    with Image.open(filename) as sheet:
        for tag, (a, b) in zip(("", "_evolved"), cuts[species]):
            rect = (0, round(a * sheet.height / 1254), sheet.width, round(b * sheet.height / 1254))
            band = sheet.crop(rect).convert("RGB").resize((1024, 512), Image.Resampling.LANCZOS)
            atlas = band.crop((0, 0, 1024, 1024))
            atlas.paste(lid, (0, 512))
            atlas.save(dest / (species + tag + ".png"))
