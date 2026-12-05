"""P13b inputs and read-only FBX inventory. Run with Blender 4.2 -b -P this file."""
import hashlib
import sys
from pathlib import Path

import numpy as np
from io_scene_fbx import parse_fbx

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from perf_decimate import array_at, child, tri_count

ROOT = HERE.parents[1]
ART = ROOT / "unity/Assets/Art"
OUT = ROOT / "art/raw/perf2"
CHAR = ("P00_fox", "P02_pup", "P03_acorn", "P04_shark", "P05_starbear", "P06_shadecat",
        "H01_hero", "B01_npc_granny", "B02_npc_ali", "B03_npc_lumi", "B11_npc_innkeeper", "A01_player_rig")
CHESTS = ("C08_chest", "C09_chest_open")
PROPS = ("A01_noticeboard", "A02_inn", "A03_lighthouse", "A04_fishing_rod", "A05_drift_bottle",
         "A06_mailbox", "A07_camp_flag", "A08_food_plate")
BUDGET = dict(zip(CHAR + CHESTS + PROPS, [9000]*6 + [16000] + [14000]*4 + [16000, 3000, 3000,
                  4000, 12000, 12000, 2500, 2500, 4000, 4000, 2500]))


def source(asset):
    if asset in PROPS:
        path, = (ROOT / "art/raw/tripo_ch1" / asset).glob("tripo_convert_*.fbx")
        return path
    kind = "Characters" if asset in CHAR else "Props"
    return ART / kind / asset / (asset + ".fbx")


def output(asset):
    return (OUT / "props" if asset in PROPS else OUT) / asset


def texture(asset, closed=False):
    path = source(asset)
    folder = path.with_suffix(".fbm") if asset in PROPS else path.parent / "Textures"
    files = [p for p in folder.iterdir() if p.suffix.lower() in {".jpg", ".png", ".jpeg"}
             and ("eyes_closed" in p.stem) == closed]
    if closed and not files:
        return None
    tex, = files
    return tex


def document(path):
    tree, version = parse_fbx.parse(str(path))
    objects = child(tree, b"Objects").elems
    mesh, = [e for e in objects if e.id == b"Geometry" and e.props[-1] == b"Mesh"]
    return tree, version, objects, mesh


def named(node):
    return node.props[1].split(b"\x00\x01")[0].decode()


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def inventory(asset):
    path = source(asset)
    tree, version, objects, mesh = document(path)
    p = array_at(mesh, b"Vertices").reshape(-1, 3)
    layers = []
    for layer in mesh.elems:
        if layer.id.startswith(b"LayerElement"):
            layers.append((layer.id.decode()[12:], *(child(layer, k).props[0].decode() for k in
                           (b"MappingInformationType", b"ReferenceInformationType")),
                           [c.id.decode() for c in layer.elems[4:]]))
    clips = [named(e) for e in objects if e.id == b"AnimationStack"]
    clusters = [e for e in objects if e.id == b"Deformer" and e.props[2] == b"Cluster"]
    media = [c.props[0] for e in objects if e.id == b"Texture" for c in e.elems if c.id == b"RelativeFilename"]
    print(f"{asset}  {tri_count(mesh)} tris / {len(p)} pts / {len(np.unique(p,axis=0))} unique / "
          f"{len(clusters)} skin clusters / {len(clips)} takes {clips}\n  {layers} {media}", flush=True)


if __name__ == "__main__":
    for name in CHAR + CHESTS + PROPS + ("C14_lamp",):
        inventory(name)
