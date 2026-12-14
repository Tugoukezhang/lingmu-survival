"""python -B tools/art/qxh_r3.py <io_scene_fbx> H01|B01|B02|B03|B11
Stage a single character in art/raw/qxh_check. Use the batch-12 JPEGs as inputs.
Only image_gen supplies paint. All coordinates are for matching crops to the existing UVs.
"""
# // 12-13 (QX-H, characters): Reuse the read-only FBX decoder, existing UV rasterizer and 4:4:4 coefficient transfer. 建议
import sys
from hashlib import sha256
import numpy as np
from PIL import Image
from scipy.ndimage import map_coordinates, distance_transform_edt, maximum_filter, minimum_filter
from scipy.fft import dctn, idctn
from qxh_faces import PEOPLE, SKIN, OUT, islands, raster, jpeglib, saturation

# // 12-13 (QX-H, characters): Refuse a changed atlas or a second application of the patch. 建议
ORIGINAL = {
    'H01': ['744f1464dcfe3da3', '6ed5b116081a568f', '165e08a01f25c8ba', '69d26cbbb196752d'],
    'B01': ['4b45d2072ce7f79b'], 'B02': ['baf4ef445915f473', '32ced4b4f3b23a94'],
    'B03': ['3030bd8f51351f5e', '3faf8f69953e26f7'], 'B11': ['1db5e7e8e7c9c222', '26b9a626e61d07ca']
}


def sources(code):
    # // 12-13 (QX-H, characters): H01 uses only the cropped triangle registration sampled from the existing import, never the FBX UV0. 建议
    if code == 'H01':
        with np.load(OUT/'r3_uv.npz') as data:
            assert int(data['stamp']) == 0x3e00a3f6950aef5d
            p, uv = data['p'], data['uv']
        src = [SKIN/(s+'.jpg') for s in ('H01_hero_big', 'Resources/H01_hero_big_smile',
                                          'H01_hero_big_eyes_closed', 'Resources/H01_hero_big_surprise')]
        return src, p, uv, (p[:,:,[0,2]]-[0,-.746])*[-2000,2000]+288, 576
    folder, p, uv = islands(code)
    z = dict(B01=.736, B02=.753, B03=.710, B11=.778)[code]
    return sorted((folder/'Textures').glob('*albedo*.jpg')), p, uv, (p[:,:,[0,2]]-[0,z])*[1800,-1800]+208, 416


def register(p, uv, co, n):
    # // 12-13 (QX-H, characters): Keep the front-most surface at each subpixel, including both sides of an atlas seam. 建议
    use = (co.min(1)<n).all(1) & (co.max(1)>0).all(1) & (p[:,:,1].min(1)<-.055)
    depth = np.full((n*2,n*2), np.inf)
    for f in np.flatnonzero(use):
        r = raster(co[f]*2, 2*n, 2*n)
        if r is None:
            continue
        i,j,w = r
        depth[j,i] = np.minimum(depth[j,i], w@p[f,:,1])
    # // 12-13 (QX-H, characters): Include the filtered texel footprint on both sides of overlapping fringe and eyewear. 建议
    far = maximum_filter(np.where(np.isfinite(depth),depth,-np.inf),size=9)
    near = minimum_filter(depth,size=9)
    pairs = []
    for f in np.flatnonzero(use):
        r = raster(uv[f],4096,4096)
        if r is None:
            continue
        x,y,w = r
        u,v = (w@co[f]).T
        i,j = np.clip((2*u).astype(int),0,n*2-1),np.clip((2*v).astype(int),0,n*2-1)
        d = w@p[f,:,1]
        good = (u>1)&(u<n-1)&(v>1)&(v<n-1)&(d<far[j,i]+.003)&(d>near[j,i]-.003)
        if good.any():
            pairs.append(np.stack((x[good],y[good],u[good],v[good])))
    x,y,u,v = np.hstack(pairs)
    return x.astype(int),y.astype(int),u,v


def margins(x,y,uv):
    # // 12-13 (QX-H, characters): Extend edges into empty gutters only. Work in overlapping 512px tiles, never overwrite another UV island. 建议
    key = (y//512)*8+x//512
    low,high = uv.min(1),uv.max(1)
    ids = np.arange(len(x))
    out = [np.stack((x,y,ids))]
    for t in np.unique(key):
        ox,oy = t%8*512-5,t//8*512-5
        near = (x>=ox)&(x<ox+522)&(y>=oy)&(y<oy+522)
        patch = np.full((522,522),-1,int)
        patch[y[near]-oy,x[near]-ox] = ids[near]
        dist,nn = distance_transform_edt(patch<0,return_indices=True)
        fill = (dist<=4)&(dist>0)
        boxes = (low<[ox+522,oy+522]).all(1)&(high>[ox,oy]).all(1)
        for f in np.flatnonzero(boxes):
            r = raster(uv[f]-[ox,oy],522,522)
            if r is not None:
                fill[r[1],r[0]] = False
        j,i = np.nonzero(fill[5:-5,5:-5])
        i += 5
        j += 5
        out.append(np.stack((i+ox,j+oy,patch[tuple(nn[:,j,i])])))
    return np.hstack(out)


def sample(sheet,k,u,v,n,soft):
    # // 12-13 (QX-H, characters): Integrate the crop across a texel at the measured UV scale, without filtering the original iris. 建议
    def read(suffix):
        with Image.open(OUT/('r3_'+sheet+suffix+'.png')) as im:
            size = im.width//2
            x,y = k%2*size,k//2*size
            return np.asarray(im.convert('RGB').crop((x,y,x+size,y+size)))
    tile = read('')
    rgb = np.zeros((len(u),3),np.float32)
    for amount,src in [(1-soft,tile)] + ([(soft,read('_soft'))] if soft else []):
        for du in [-.33,.33]:
            for dv in [-.33,.33]:
                coords = np.stack((v+dv,u+du))*len(src)/n-.5
                for c in range(3):
                    rgb[:,c] += (amount/4)*map_coordinates(src[:,:,c],coords,order=1,mode='nearest')
    return rgb


def patch(code,idx,u,v,n):
    # // 12-13 (QX-H, characters): Feather registration boundaries only. Blink inherits the same fringe, brows and mouth as neutral. 建议
    def area(cx,cy,w,h,edge=12):
        return np.minimum(np.clip((w-abs(u-cx))/edge,0,1),np.clip((h-abs(v-cy))/edge,0,1))
    def pair(cx,cy,w,h,edge=12):
        return np.maximum(area(cx,cy,w,h,edge),area(n-cx,cy,w,h,edge))
    # // 12-13 (QX-H, characters): A wide elliptical feather hides the colour boundary in the cheeks. 建议
    def lips(cx,cy,w,h):
        r = np.hypot((u-cx)/w,(v-cy)/h)
        t = np.clip((1-r)*2.7,0,1)
        return t*t*(3-2*t)
    if code=='H01':
        a = np.maximum(area(288,275,191,123,21),lips(288,427,88,58))
        # // 12-13 (QX-H, characters): Use the complete blink instead of carrying over the split left lid. 建议
        if idx==2:
            a = np.maximum(a,pair(188,326,102,64))
        # // 12-13 (QX-H, characters): Lift the inner brow crop above the old frown under the projecting curls. 建议
        brow = pair(181,218,62,38,18)*np.clip((159-abs(u-288))/73,0,1)
        source_y = v + brow*(10 if idx==1 else 7)
        rgb = sample('hero',idx,u,source_y,n,0)
        if idx==2:
            base = sample('hero',0,u,source_y,n,0)
            m = pair(190,320,104,77,10)[:,None]
            rgb = base + (rgb-base)*m
        if idx!=2:
            iris = np.hypot((np.abs(u-288)-95)/36,(v-326)/45)
            a *= np.clip((iris-.66)*4,0,1)
        return rgb,a
    k = PEOPLE.index(code)
    # // 12-13 (QX-H, characters): One aligned master per face. Replace the lids only inside the matching crop, preserve the iris centres. 建议
    fringe = [area(208,83,176,52),area(208,100,187,88),area(208,80,171,81),area(208,103,181,75)][k]
    mouth = lips(*[(208,282,91,40),(208,290,129,72),(208,272,61,34),(208,292,104,64)][k])
    eyes = pair(*[(108,187,88,51),(111,171,87,67),(101,174,94,78),(114,176,86,66)][k])
    # // 12-13 (QX-H, characters): Include the full glasses rim in the open master. A blink may not shift the frame or the centre forelock. 建议
    frames = [area(208,211,221,83),0,area(208,170,219,106),0][k]
    a = np.maximum(np.maximum.reduce([fringe,eyes,mouth]),frames)
    rgb = sample('heads',k,u,v,n,[.22,.42,.50,.25][k])
    if idx:
        lids = sample('lids',k,u,v,n,0)
        if k==1:
            eyes *= 1-area(208,80,38,81,6)
        elif k==2:
            eyes *= np.clip((v-101)/16,0,1)*np.clip((240-v)/14,0,1)
        rgb += (lids-rgb)*eyes[:,None]
    elif k:
        dx,y,w,h = [(0,0,1,1),(98,179,33,40),(107,179,40,47),(89,182,31,36)][k]
        iris = np.hypot((abs(u-208)-dx)/w,(v-y)/h)
        a *= np.clip((iris-.66)*4,0,1)
    return rgb,a


def write_blocks(src,dst,x,y,rgb,alpha):
    # // 12-13 (QX-H, characters): Preserve every unrelated DCT block. Verify by decoding the output coefficients as in qxh_faces. 建议
    jpeg = jpeglib.read_dct(str(src))
    assert jpeg.Y.shape == jpeg.Cb.shape == jpeg.Cr.shape == (512, 512, 8, 8)
    blocks, row = np.unique((y//8)*512 + x//8, return_inverse=True)
    by, bx = blocks//512, blocks%512
    loc = row.ravel(), y%8, x%8
    planes = np.asarray(Image.fromarray(rgb.reshape(-1,1,3)).convert('YCbCr'))
    for c, band in enumerate((jpeg.Y, jpeg.Cb, jpeg.Cr)):
        q = jpeg.qt[jpeg.quant_tbl_no[c]].astype(np.float32)
        data = idctn(band[by,bx]*q, axes=(-2,-1), norm='ortho')
        data[loc] += (planes[:,0,c].astype(np.float32)-128-data[loc])*alpha
        band[by,bx] = np.rint(dctn(data,axes=(-2,-1),norm='ortho')/q)
    jpeg.write_dct(str(dst))
    check = jpeglib.read_dct(str(dst))
    outside = np.ones((512,512),bool)
    outside[by,bx] = False
    for a,b in ((jpeg.Y,check.Y),(jpeg.Cb,check.Cb),(jpeg.Cr,check.Cr)):
        assert np.array_equal(a[outside],b[outside])
    del jpeg,check
    with Image.open(src) as im:
        before = saturation(im)
    with Image.open(dst) as im:
        assert im.size == (4096,4096)
        after = saturation(im)
    assert after <= before, (dst.name, before, after)
    print(dst.name, 'blocks', len(blocks), 'mean S %.6f -> %.6f' % (before,after), flush=True)


def stage(code):
    # // 12-13 (QX-H, characters): One asset at a time. No mesh export or automated installation of art. 建议
    src,p,uv,co,n = sources(code)
    assert [sha256(f.read_bytes()).hexdigest()[:16] for f in src] == ORIGINAL[code]
    x,y,u,v = register(p,uv,co,n)
    xx,yy,parent = margins(x,y,uv)
    for idx,f in enumerate(src):
        rgb,a = patch(code,idx,u,v,n)
        use = a[parent]>.001
        ids = parent[use]
        write_blocks(f,OUT/f.name,xx[use],yy[use],np.rint(rgb[ids]).astype('uint8'),a[ids])


if __name__=='__main__':
    stage(sys.argv[2])
