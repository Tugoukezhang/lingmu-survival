"""python -B tools/blender/pet_build.py <Blender 4.2 io_scene_fbx folder> [P00_fox P00_fox_evo ...]

2026-12-22 (Claude): makes the pets' files in unity/Assets/Art/Characters: skin limits (pet_skin.py), walk / trot / run
(pet_gait.py) and the standing takes (pet_idle.py), then sets the clip ranges in each .fbx.meta and adds the trot there.
A grown form plays its young form's clips, so both files must count in the same unit. The grown ones counted in units 1.19 to
1.29 times as long: flesh of one size on bones spaced for another. How big it stands is PetClips.Body's business.
Unity samples every curve again at the file's own rate, and a galloping paw is down for a twelfth of a second: count in 120.
Run it again after changing a number in those tools; everything else in the files stays as it is. Afterwards, once:
  Unity.exe -batchmode -projectPath unity -executeMethod SceneKit.UpdatePetGait -quit
PetClips.Gaits must hold the numbers of pet_gait.GAITS.
"""
import hashlib
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
import pet_gait, pet_idle, pet_skin                                 # the first one registers Blender's FBX codec from argv[1]
from anim_v4_fbx import AnimationFile, SECOND, child, encode_element
from io_scene_fbx import encode_bin

HOME = Path(__file__).resolve().parents[2] / 'unity/Assets/Art/Characters'


def run(tool, *args):
    keep, sys.argv = sys.argv, [tool.__name__, sys.argv[1], *map(str, args)]
    try: tool.main()
    finally: sys.argv = keep


def measure(fbx, unit):
    """120 frames a second (FBX's time mode 1), and the same centimetres to a unit in the young and the grown file."""
    fb = AnimationFile(fbx); mine = {e.props[0]: e.props for e in child(child(fb.root, b'GlobalSettings'), b'Properties70').elems}
    mine[b'UnitScaleFactor'][-1] = mine[b'OriginalUnitScaleFactor'][-1] = unit
    mine[b'TimeMode'][-1] = 1
    encode_bin.write(str(fbx), encode_element(fb.root), fb.version)


def ranges(fbx):
    """Clip ranges in the .meta follow the takes."""
    fb = AnimationFile(fbx)
    meta = Path(str(fbx) + '.meta'); raw = meta.read_bytes(); crlf = b'\r\n' in raw; text = raw.decode('utf-8').replace('\r\n', '\n')
    head, body = text.split('    clipAnimations:\n', 1)
    end = re.search(r'^    [a-zA-Z]', body, re.M).start(); tail = body[end:]
    blocks = re.findall(r'    - serializedVersion.*?(?=    - serializedVersion|\Z)', body[:end], re.S); out = []
    def set_(block, key, value): return re.sub(rf'^(      {key}: ).*$', rf'\g<1>{value}', block, count=1, flags=re.M)
    names = [re.search(r'takeName: (.*)', b).group(1) for b in blocks]
    if 'Armature|trot' not in names:
        ident = int.from_bytes(hashlib.md5(b'trot').digest()[:8], 'little', signed=True)
        b = blocks[names.index('Armature|run')]
        for key, value in (('name', 'trot'), ('takeName', 'Armature|trot'), ('internalID', ident)): b = set_(b, key, value)
        blocks.append(b); names.append('Armature|trot')
    for b, take in zip(blocks, names):
        stop = next(q.props[-1] for q in child(fb.stacks[take], b'Properties70').elems if q.props[0] == b'LocalStop')
        out.append(set_(b, 'lastFrame', f'{stop / SECOND * 120:.4f}'.rstrip('0').rstrip('.')))
    text = head + '    clipAnimations:\n' + ''.join(out) + tail
    meta.write_bytes((text.replace('\n', '\r\n') if crlf else text).encode('utf-8'))
    return len(blocks)


if __name__ == '__main__':
    for name in sys.argv[2:] or [p + e for p in ('P00_fox', 'P02_pup', 'P03_acorn', 'P04_shark', 'P05_starbear', 'P06_shadecat') for e in ('', '_evo')]:
        fbx = HOME / name / (name + '.fbx')
        if pet_gait.species(name) in pet_skin.LIMITS: run(pet_skin, fbx, fbx)
        run(pet_gait, fbx, fbx); run(pet_idle, fbx, fbx)
        measure(fbx, 100. if 'acorn' in name else 1.)                   # the acorn's armature is in metres, the others' stand under a x100 node
        print(name, ranges(fbx), 'clips', fbx.stat().st_size // 1024, 'KB', flush=True)
