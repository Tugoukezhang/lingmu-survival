"""python -B tools/blender/pet_skin.py <Blender 4.2 io_scene_fbx folder> <in.fbx> <out.fbx>

2026-12-22 (Claude): keep a pet's leg bones off its belly. The shark's leg bones carried 72 % of the skin at hip height, so
the white belly was dragged to the floor with every step. The limit depends on the place of a vertex only: run it again and
nothing more changes. What the legs give up goes to the bone named in LIMITS. Only the skin clusters are written.
"""
from array import array
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from qvh_hold import Motion                                         # registers Blender's FBX codec from argv[1]
from anim_v4_fbx import AnimationFile, child, encode_element, label
from hero_gait import smooth
from softview import Skin
from io_scene_fbx import encode_bin

# legs: (bones, x and y of the leg's axis); full below / none above: heights; near / far: distance from the axis; to: who takes over
LIMITS = {
    'shark': dict(legs=[(('Left_UpperLeg', 'Left_LowerLeg', 'Left_Foot', 'Left_Toes', 'Left_ToesEnd'), (.131, -.025)),
                        (('Right_UpperLeg', 'Right_LowerLeg', 'Right_Foot', 'Right_Toes', 'Right_ToesEnd'), (-.127, -.025))],
                  low=.046, high=.108, near=.085, far=.125, to='Hips'),
}


def clusters(fb):
    return {label(o): o for o in fb.objects if o.id == b'Deformer' and o.props[2] == b'Cluster' and any(e.id == b'Indexes' for e in o.elems)}


def limit(fb, rest, rule):
    parts = clusters(fb); w = {}
    for b, c in parts.items():
        full = np.zeros(len(rest)); np.add.at(full, np.array(child(c, b'Indexes').props[0]), np.array(child(c, b'Weights').props[0])); w[b] = full
    total = np.maximum(sum(w.values()), 1e-9)
    for b in w: w[b] = w[b] / total
    moved = np.zeros(len(rest))
    for bones, (x, y) in rule['legs']:
        bones = [b for b in bones if b in w]
        z, r = rest[:, 2], np.hypot(rest[:, 0] - x, rest[:, 1] - y)
        # below the knee everything near the axis is leg; from there up it fades into the body
        allow = (1 - smooth((z - rule['low']) / (rule['high'] - rule['low']))) * np.where(z < rule['low'], 1, 1 - smooth((r - rule['near']) / (rule['far'] - rule['near'])))
        have = sum(w[b] for b in bones); k = np.where(have > allow, allow / np.maximum(have, 1e-9), 1)
        moved += have * (1 - k)
        for b in bones: w[b] = w[b] * k
    w[rule['to']] = w[rule['to']] + moved
    for b, c in parts.items():
        keep = np.flatnonzero(w[b] > .002)
        for key, data in ((b'Indexes', keep.tolist()), (b'Weights', w[b][keep].tolist())):
            p = child(c, key).props; p[0] = array(p[0].typecode, data)
    return moved


def main():
    source, target = Path(sys.argv[2]), Path(sys.argv[3]); kind = next((s for s in LIMITS if s in source.stem.lower()), None)
    if not kind: raise SystemExit('no limits for ' + source.stem)
    skin = Skin(source); fb = skin.fb
    moved = limit(fb, skin.pose(Motion(fb, 'Armature|idle'), [0])[0], LIMITS[kind])
    encode_bin.write(str(target), encode_element(fb.root), fb.version)
    print(f'{source.stem}: {np.count_nonzero(moved > .01)} vertices handed over, up to {moved.max():.2f} of their weight')


if __name__ == '__main__':
    main()
