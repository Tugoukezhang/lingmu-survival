"""python -B tools/art/qwv_atlas.py. FBX_IO points to Blender's io_scene_fbx."""
# // 12-13 (QW, owner feedback): Preserve both original face layers. Only pack cropped ImageGen fabric into unreferenced UV space.
from pathlib import Path
import sys
import json
import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_cdt
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'blender'))
from qwa_motion import ART, ROOT, AnimationFile, child

CHECK = ROOT / 'art/raw/qwv_check'
# // 12-13 (QW, owner feedback): Allocate the largest islands to broad patterned surfaces, with dedicated luminous fittings. 建议
CLOTH = {
    'fox': (4, 5, 0, 1, 2),
    'pup': (8, 0, 9, 11, 1, 3),
    'acorn': (6, 1, 7, 2, 0),
    'shark': (11, 10, 0, 1, 9, 7, 2),
    'starbear': (12, 13, 0, 1, 2),
    'shadecat': (14, 15, 3, 12, 2, 1)
}
LIGHT = {'fox': (2,), 'pup': (9,), 'acorn': (2,), 'shark': (9, 2), 'starbear': (2,), 'shadecat': (2, 3)}


# // 12-13 (QW, owner feedback): Round every triangle outwards to 4-pixel blocks. Protect even long diagonal edges. 建议
def spaces(path, count):
    a = AnimationFile(path)
    layer = child(next(o for o in a.objects if o.id == b'Geometry'), b'LayerElementUV')
    uv = np.array(child(layer, b'UV').props[0]).reshape(-1, 2)
    tris = uv[child(layer, b'UVIndex').props[0]].reshape(-1, 3, 2)
    tris = (tris * [1, -1] + [0, 1]) * 512
    free = np.ones((512, 512), bool)
    free[[0, -1], :] = free[:, [0, -1]] = False
    for tri in tris:
        y0, y1 = int(tri[:, 1].min()), int(tri[:, 1].max())
        edges = []
        for (x, y), (u, v) in zip(tri, tri[[1, 2, 0]]):
            if v < y:
                x, y, u, v = u, v, x, y
            edges.append((x, y, (u-x)/max(v-y, 1e-12), v))
        for j in range(y0, y1+1):
            at = [x + (max(y, min(v, t))-y)*s for x, y, s, v in edges
                  if j <= v and j+1 >= y for t in (j, j+1)]
            if at:
                free[j, int(min(at)):int(max(at))+1] = False
    for _ in range(count):
        d = distance_transform_cdt(free, metric='chessboard')
        y, x = np.unravel_index(d.argmax(), d.shape)
        r = int(d[y, x])-1
        assert r >= 3
        free[y-r:y+r+1, x-r:x+r+1] = False
        yield tuple(int(n)*4 for n in (x-r, y-r, x+r+1, y+r+1))


# // 12-13 (QW, owner feedback): Store both masks in linear Plush import space. Blink must swap matching patches on the same material. 建议
def pack(path):
    key = path.stem + '_evo'
    pet = path.stem[4:]
    src = path.parent / 'Textures'
    dest = ART / key / 'Textures'
    masks = dest / 'Resources/Plush'
    masks.mkdir(parents=True, exist_ok=True)
    cloth = Image.open(CHECK / 'felt.png').convert('RGB')
    assert cloth.width == cloth.height
    plush = Image.open(next(src.glob('Resources/Plush/*_mask.png'))).convert('RGBA')
    emission = Image.new('L', plush.size)
    slots = {}
    patches = []
    for tile, rect in zip(CLOTH[pet], spaces(path, len(CLOTH[pet]))):
        x, y, x1, y1 = rect
        # // 12-13 (QW, owner feedback): Reserve a full compression block on each side and leave untouched gutters against the original coat. 建议
        c, r = tile % 4, tile // 4
        crop = tuple(round((v+pad)*cloth.width/4) for v, pad in zip((c,r,c+1,r+1), (.025,.025,-.025,-.025)))
        piece = cloth.crop(crop).resize((x1-x-8, y1-y-8), Image.Resampling.LANCZOS)
        patches.append((piece, (x+4, y+4)))
        area = (x//2+2, y//2+2, x1//2-2, y1//2-2)
        glow = tile in LIGHT[pet]
        pile = 0 if pet == 'shark' or glow or tile in (1,7) else 94
        metal = 205 if tile == 1 else 0
        value = piece.convert('L').resize((area[2]-area[0], area[3]-area[1]), Image.Resampling.BOX)
        plush.paste((pile,0,metal,255), area)
        alpha = plush.getchannel('A')
        alpha.paste(value, area)
        plush.putalpha(alpha)
        if glow:
            emission.paste(255, area)
        border = min(14, (x1-x)//4)
        slots[tile] = [(x+border)/2048, 1-(y1-border)/2048, (x1-border)/2048, 1-(y+border)/2048]
    for eyes in ('', '_eyes_closed'):
        base, = (t for t in src.glob('*.jpg') if ('eyes_closed' in t.name) == bool(eyes))
        paint = Image.open(base).convert('RGB')
        assert paint.size == (2048, 2048)
        for piece, pos in patches:
            paint.paste(piece, pos)
        paint.save(dest / (key + eyes + '.png'), compress_level=2)
        paint.close()
    plush.save(masks / (key + '_mask.png'))
    (masks / 'Emission').mkdir(exist_ok=True)
    emission.save(masks / 'Emission' / (key + '_mask.png'))
    (CHECK / (key + '_uv.json')).write_text(json.dumps(slots), encoding='utf8')
    print(key, [piece.width for piece, _ in patches], flush=True)


# // 12-13 (QW, owner feedback): Do not operate on A rigs, human forms or a previous evolution export.
if __name__ == '__main__':
    for p in sorted(ART.glob('P0*/*.fbx')):
        if not p.stem.endswith('_evo') and (len(sys.argv) == 1 or p.stem[:3] in sys.argv):
            pack(p)
