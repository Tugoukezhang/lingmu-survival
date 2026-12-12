"""Locate Blender plate samples in the unchanged H2 FBX atlas. Coordinates are pixel centres."""
# // 12-12 (QT, precision round): Use the project's blink rasterizer and the evaluated idle pose, including split UVs.
from pathlib import Path
import sys

import numpy as np
from scipy import ndimage as nd

ROOT = Path(__file__).resolve().parents[2]
TMP = ROOT / 'art/raw/h2b_check/tmp'
BASE = ROOT / 'unity/Assets/Art/Characters'
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT/'tools/eyes'))
from make_blink import raster

SIZE = 2048


# // 12-12 (QT, precision round): Reuse the orthographic bases from the audit instead of assuming the same forward axis. 建议
def camera(points, view):
    local = points @ view[:,:3].T + view[:,3]
    return local * np.array([480,-480,480], 'f') / view[0,4] + np.array([240,240,0], 'f')


def load(code):
    with np.load(TMP / (code+'.npz')) as mesh:
        return tuple(mesh[k].astype('i4' if k == 'faces' else 'f') for k in ('xyz','bind','faces','uv','cameras'))


def pixels(uv):
    return (uv * [1,-1] + [0,1]) * SIZE


# // 12-12 (QT, precision round): Frontmost triangle under a picked point, with atlas origin at top left.
def pick(code, samples):
    xyz, bind, faces, uv, views = load(code)
    for v, x, y in samples:
        tri = camera(xyz, views[v])[faces].astype('d')
        a, b, c = tri[:,:,:2].transpose(1,0,2)
        cross = lambda r, s: r[:,0]*s[:,1] - r[:,1]*s[:,0]
        p = [x,y]
        with np.errstate(divide='ignore', invalid='ignore'):
            u = cross(b-p,c-p)/cross(b-a,c-a)
            w = cross(c-p,a-p)/cross(b-a,c-a)
            bary = np.stack([u,w,1-u-w],1)
            depth = (tri[:,:,2]*bary).sum(1)
        candidates = np.flatnonzero(bary.min(1)>=0)
        if len(candidates):
            i = candidates[np.argmax(depth[candidates])]
            print(code, v, x, y, '->', *(bary[i] @ pixels(uv[i])).astype(int), 'bind', (bary[i] @ bind[faces[i]]).round(4))
        else:
            print(code, v, x, y, 'outside')


# // 12-12 (QT, precision round): Store only covered texels. Interpolating on the mesh avoids a discontinuity between UV islands.
def lookup(code):
    xyz, bind, faces, uv, views = load(code)
    tri = np.full((SIZE,SIZE), -1, 'i4')
    bary = np.empty((SIZE,SIZE,3),'f')
    for i, q in enumerate(pixels(uv)):
        sample = raster(q, SIZE, SIZE)
        if sample is not None:
            x,y,w = sample
            tri[y,x] = i
            bary[y,x] = w
    hit = tri>=0
    fi = tri[hit]
    weights = bary[hit]
    del bary, tri
    # // 12-12 (QT, precision round): Reduce the peak memory for densely packed atlases. 建议
    def interp(p):
        result = np.empty((len(fi),3),'f')
        for start in range(0,len(fi),100000):
            sl = slice(start,start+100000)
            result[sl] = np.einsum('ij,ijk->ik',weights[sl],p[faces[fi[sl]]])
        return result
    return hit, interp, views, xyz, bind, faces


# // 12-12 (QT, precision round): Preserve all occupied texels. Each atlas gutter belongs to its nearest island.
def margin(hit, radius):
    dist, indices = nd.distance_transform_edt(~hit, return_indices=True)
    edge = (dist>0) & (dist<=radius)
    return edge, tuple(a[edge] for a in indices)


# // 12-12 (QT, precision round): Crop matched frames at phone scale. Show the entire animal at exploration size below each close-up. 建议
def phone():
    from PIL import Image
    views = {'P00':(7,246,238),'P02':(4,245,302),'P03':(4,240,157),'P04':(3,240,134),
             'P05':(2,242,175),'P06':(1,336,159),'B01':(0,214,209)}
    for column,(code,(detail,cx,cy)) in enumerate(views.items()):
        xyz,_,_,_,cameras = load(code)
        for row,phase in enumerate(('before','after')):
            with Image.open(next(TMP.parent.glob(f'{code}_*_{phase}.png'))) as plate:
                if not column and not row:
                    sheet = Image.new('RGB',(1600,900),plate.getpixel((0,0)))
                for slot,view,height in [(0,detail,360),(1,1,162)]:
                    x,y = view%4*480,view//4*480
                    tile = plate.crop((x,y,x+480,y+480))
                    scale = height/np.ptp(camera(xyz,cameras[view])[:,1])
                    w = round(480*scale)
                    tile = tile.resize((w,w),Image.Resampling.LANCZOS)
                    if not slot:
                        a,b = np.clip(np.rint(np.array([cx,cy])*scale-107).astype(int),0,w-214)
                        tile = tile.crop((a,b,a+214,b+214))
                    mid = round((column+.5)*1600/len(views)),112+(2*slot+row)*225
                    sheet.paste(tile,tuple(c-tile.width//2 for c in mid))
    sheet.save(TMP.parent/'phone_before_after.png')


if __name__ == '__main__':
    if sys.argv[1]=='phone':
        phone()
    else:
        pick(sys.argv[1], [tuple(map(int,s.split(','))) for s in sys.argv[2:]])
