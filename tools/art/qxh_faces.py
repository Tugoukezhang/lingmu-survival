"""QX-H 2. Run with python -B tools/art/qxh_faces.py <io_scene_fbx> <code>.
Use the merged neutral atlases as input. All edited colors are from image_gen.
Requires jpeglib 1.0.2 under art/raw/tools. Do not run LingmuReUV.Bake.
"""
from hashlib import sha256
from pathlib import Path
import sys
import tempfile
import numpy as np
from PIL import Image
from scipy.fft import dctn, idctn
from scipy.ndimage import distance_transform_edt, map_coordinates
from qxh_patches import BASE, OUT, SKIN, RS, saturation, tile

# // 12-13 (QX-H, characters): Reuse the original triangle coordinates for UV crop registration, never generate artwork in Python.
sys.path[:0] = [str(BASE / x) for x in ('tools/blender','tools/eyes','art/raw/tools')]
tempfile.tempdir = str(OUT)
from make_blink import raster
from qxh_people import AnimationFile, child
import jpeglib

# // 12-13 (QX-H, characters): Keep four individual faces in fixed crop order. 建议
PEOPLE = ('B01', 'B02', 'B03', 'B11')
N = 416


def write_blocks(src, dst, x, y, rgb, alpha):
    # // 12-13 (QX-H, characters): Copy untouched JPEG coefficients exactly, re-encode only masked texels on the existing 4:4:4 grid. 建议
    # // 12-13 (QX-H, characters): Reject already painted inputs or a new atlas revision before changing any blocks. 建议
    source_hash = {
        'H01_hero_big.jpg': '744f1464dcfe3da3',
        'B01_npc_granny_albedo.jpg': '0c51adbee62bc6e2',
        'B02_npc_ali_albedo.jpg': '80268d34883e9bcf',
        'B02_npc_ali_albedo_eyes_closed.jpg': '866a8ca397c405eb',
        'B03_npc_lumi_albedo.jpg': 'f62358b7455a9e1e',
        'B03_npc_lumi_albedo_eyes_closed.jpg': '613ead2ffca45465',
        'B11_npc_innkeeper_albedo.jpg': '5185edcc9898d1a3',
        'B11_npc_innkeeper_albedo_eyes_closed.jpg': '76c29f56257dfc73',
    }
    assert sha256(src.read_bytes()).hexdigest().startswith(source_hash[src.name]), src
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


# // 12-13 (QX-H, characters): Register the mouth and both independently rotated irises to the fixed 3e00a3f6950aef5d layout. 建议
def hero():
    base = SKIN/'H01_hero_big.jpg'
    assert (SKIN/'reuv.txt').read_text().strip() == '3e00a3f6950aef5d'
    warm, cool = (Image.open(OUT/('r2_'+key+'.png')).convert('RGB') for key in ('hero','matte'))
    for k, name in enumerate(('smile','surprise')):
        chunks = []
        def piece(im,mask,angle,x,y,fade):
            # // 12-13 (QX-H, characters): Soften only the registration edge of the existing UV island. 建议
            alpha = np.clip(distance_transform_edt(np.pad(mask,1))[1:-1,1:-1]/fade,0,1)
            im.putalpha(Image.fromarray(np.uint8(alpha*255)))
            im = im.rotate(angle, Image.Resampling.BICUBIC,expand=True)
            a = np.asarray(im)
            j,i = np.nonzero(a[:,:,3]>0)
            chunks.append((x+i-im.width//2, y+j-im.height//2, a[j,i,:3], a[j,i,3]/255.))
        mouth = Image.blend(tile(warm,k,120),tile(cool,k,120),.22)
        yy,xx = np.mgrid[:120,:120]
        mask = (abs(xx-60)<51)&(abs(yy-67)<34)&(xx<69+yy*.56)
        piece(mouth,mask,-120,869,2932,8)
        iris = tile(Image.blend(warm,cool,.58),k+2,162)
        for x,y,angle,w,h in ((991,2832,-90,94,107),(4019,2204,3,98,106)):
            yy,xx = np.mgrid[:h,:w]
            mask = ((xx+.5)/w-.5)**2+((yy+.5)/h-.5)**2 < .246
            piece(iris.crop((34,28,128,134)).resize((w,h),RS),mask,angle,x,y,5)
        dst = OUT/('H01_hero_big_'+name+'.jpg')
        write_blocks(base,dst,*(np.concatenate(parts) for parts in zip(*chunks)))


# // 12-13 (QX-H, characters): Register fragmented front and back UV islands separately. Keep only first-surface samples. 建议
def islands(code):
    folder = next(SKIN.parents[1].glob(code + '_npc_*'))
    fb = AnimationFile(folder/(folder.name+'.fbx'))
    mesh = next(o for o in fb.objects if o.id == b'Geometry')
    xyz = np.asarray(child(mesh,b'Vertices').props[0]).reshape(-1,3)
    tri = np.array(child(mesh,b'PolygonVertexIndex').props[0])
    tri[tri < 0] = ~tri[tri < 0]
    lay = child(mesh,b'LayerElementUV')
    uv = np.asarray(child(lay,b'UV').props[0]).reshape(-1,2)[np.asarray(child(lay,b'UVIndex').props[0]).reshape(-1,3)]
    uv[:,:,1] = 1-uv[:,:,1]
    return folder,xyz[tri.reshape(-1,3)],uv*4096


def register(code,pts,uv,back):
    # // 12-13 (QX-H, characters): Same crop origin, orientation and scale as the four original image_gen inputs. 建议
    z = .81 if back else {'B01':.736,'B02':.753,'B03':.71,'B11':.778}[code]
    coords = (pts[:,:,[0,2]]-[0,z])*[1800,-1800]+N/2
    depth = pts[:,:,1]*(-1 if back else 1)
    relevant = (coords.min(1)<N).all(axis=1)&(coords.max(1)>0).all(axis=1)&(depth.min(1)<-.056)
    zmin = np.full((N,N),np.inf)
    sample = np.zeros((N,N,2))
    for f in np.flatnonzero(relevant):
        r = raster(coords[f],N,N)
        if r is None: continue
        x,y,w = r
        d = w@depth[f]
        keep = d<zmin[y,x]
        zmin[y[keep],x[keep]] = d[keep]
        sample[y[keep],x[keep]] = w[keep]@uv[f]
    pieces = []
    for f in np.flatnonzero(relevant):
        r = raster(uv[f],4096,4096)
        if r is None: continue
        x,y,w = r
        u,v = (w@coords[f]).T
        i,j = np.clip(u.astype(int),0,N-1),np.clip(v.astype(int),0,N-1)
        visible = (u>1)&(u<N-1)&(v>1)&(v<N-1)&(abs(w@depth[f]-zmin[j,i])<.0025)
        if visible.any():
            pieces.append(np.stack((x[visible],y[visible],u[visible],v[visible])))
    x,y,u,v = np.hstack(pieces)
    return (x.astype(int),y.astype(int),u,v), np.clip(sample.astype(int),0,4095).transpose(2,0,1)


# // 12-13 (QX-H, characters): Feather inside the selected islands. Do not place lashes over glasses, headgear or the back. 建议
def select(k,registration,part):
    x,y,u,v = registration
    def feather(cx,cy,w,h):
        t = np.hypot((u-cx)/w,(v-cy)/h)
        return np.clip((1-t)*5,0,1)
    if part == 'hair':
        a = feather(*[(208,252,198,134),(209,351,180,54),(207,225,194,196),(295,337,101,64)][k])
        a *= (.54,.56,.58,.52)[k]
    elif part == 'mouth':
        a = feather(*[(208,282,80,32),(208,292,110,65),(208,272,52,24),(208,292,83,54)][k])
    else:
        cx,cy,w,h = [(110,183,56,30),(109,170,78,76),(101,174,74,74),(114,177,80,63)][k]
        if part == 'lids':
            w,h = [(56,27),(64,68),(70,66),(63,57)][k]
            cy += 8
        a = np.maximum(feather(cx,cy,w,h),feather(N-cx,cy,w,h))
    # // 12-13 (QX-H, characters): Alpha mix the aligned image_gen variants to keep each atlas at or below its original saturation. 建议
    tag = 'heads' if part=='mouth' else part
    sheet = Image.open(OUT/('r2_'+tag+'.png')).convert('RGB')
    if k != 2 and tag != 'lids':
        soft = Image.open(OUT/('r2_'+tag+'_soft.png')).convert('RGB')
        sheet = Image.blend(sheet,soft,.5 if tag=='hair' else .43)
    tile_rgb = np.asarray(tile(sheet,k,627))
    good = a>.004
    coord = np.stack((v[good],u[good]))*(627/N)-.5
    rgb = np.stack([map_coordinates(tile_rgb[:,:,channel],coord,order=1,mode='nearest') for channel in range(3)],axis=1)
    return x[good],y[good],rgb,a[good]


def resident(code):
    # // 12-13 (QX-H, characters): Both eye states share exactly the same mouth and hair data, including boundary padding.
    k = PEOPLE.index(code)
    folder,pts,uv = islands(code)
    face,fc = register(code,pts,uv,False)
    back,bc = register(code,pts,uv,True)
    common = [select(k,face,'mouth'),select(k,back,'hair')]
    samples = []
    for src in sorted((folder/'Textures').glob('*_albedo*.jpg')):
        shut = 'closed' in src.name
        pieces = common + [select(k,face,'lids' if shut else 'heads')]
        x,y,rgb,a = [np.concatenate(parts) for parts in zip(*pieces)]
        dst = OUT/src.name
        write_blocks(src,dst,x,y,rgb,a)
        # // 12-13 (QX-H, characters): These are UV crops from the compressed outputs, never synthesized render evidence.
        with Image.open(dst) as im:
            tex = np.asarray(im)
            samples.append(tex[fc[1],fc[0]])
            if not shut: hair = tex[bc[1],bc[0]]
            del tex
    Image.fromarray(np.hstack(samples+[hair])).save(OUT/('rr_out_'+code+'.png'))


if __name__ == '__main__':
    if sys.argv[2] == 'H01':
        hero()
    else:
        resident(sys.argv[2])
