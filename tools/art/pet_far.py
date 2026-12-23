"""After pet_repaint.py: give the far-view atlases (art/lod1, Generated/LOD) the same new colours. Seen from 15 m only the palette counts, so each
old colour is looked up in the near atlas and replaced by the mean of what it became.

python tools/art/pet_far.py <old characters folder> <new characters folder> P00_fox [...]
"""
import sys
from pathlib import Path
import numpy as np
from PIL import Image
from scipy.spatial import cKDTree
ROOT = Path(__file__).resolve().parents[2]
for name in sys.argv[3:]:
    a, b = (next(f for f in sorted((Path(r) / name / 'Textures').glob('*.*')) if f.suffix in ('.jpg', '.png') and 'eyes_closed' not in f.name) for r in sys.argv[1:3])
    A, B = (np.asarray(Image.open(f).convert('RGB').resize((1024, 1024), Image.BOX)).reshape(-1, 3).astype(float) for f in (a, b))
    k = (A // 8).astype(int) @ [1024, 32, 1]; n = np.bincount(k, minlength=32768); full = np.flatnonzero(n > 3)
    old, new = (np.stack([np.bincount(k, X[:, c], 32768)[full] / n[full] for c in range(3)], 1) for X in (A, B)); tree = cKDTree(old)
    for f in (ROOT / f'art/lod1/{name}_lod1.png', ROOT / f'unity/Assets/Generated/LOD/{name}_lod1.png'):
        im = Image.open(f); P = np.asarray(im.convert('RGB')).astype(float); d, j = tree.query(P.reshape(-1, 3), 6); w = 1 / (d + 4) ** 2; w /= w.sum(1, keepdims=True)
        out = np.einsum('ij,ijk->ik', w, new[j]).reshape(P.shape); Image.fromarray(np.clip(out + .5, 0, 255).astype(np.uint8)).save(f, optimize=True); print(f.name, 'mean change', round(np.abs(out - P).mean(), 1))
