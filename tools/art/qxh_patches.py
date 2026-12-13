"""Register ImageGen UV crops. Only crop, orientation, scale and alpha clean-up, no generated pixels.
Run against the original four JPEGs. The 4K JPEG is the output carrier, working patches are at most 1254 px.
"""
from pathlib import Path
import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt, binary_fill_holes, label

# // 12-13 (QX-H, characters): Use the actual open/closed pair from each UV layout and isolate the changed islands.
BASE = Path(__file__).resolve().parents[2]
OUT = BASE / 'art/raw/qxh_check'
SKIN = BASE / 'unity/Assets/Art/Characters/H01_hero/Textures'
RS = Image.Resampling.LANCZOS


def patch(im, xy, edited, mask=None, edge=8):
    # // 12-13 (QX-H, characters): Feather the registration border inside the crop. Mask never introduces color. 建议
    active = np.ones((edited.height,edited.width),bool) if mask is None else mask
    d = distance_transform_edt(np.pad(active,1))[1:-1,1:-1]
    alpha = Image.fromarray(np.uint8(255*np.minimum(d/edge,1)))
    im.paste(edited,xy,alpha)


def tile(sheet, index, size):
    w = sheet.width//2
    x,y = index%2*w,index//2*w
    return sheet.crop((x,y,x+w,y+w)).resize((size,size),RS)


def register_iris(im, src, x, y, angle, w, h):
    # // 12-13 (QX-H, characters): Register the painted oval to each independently rotated UV island. No back projection. 建议
    uv = src.resize((144,144),RS)
    inner = uv.crop((26,21,117,122))
    rgba = np.asarray(inner)
    connected,n = label(binary_fill_holes(rgba[:,:,1] < 186))
    mask = connected==connected[50,45]
    inner.putalpha(Image.fromarray(mask.astype('uint8')*255))
    inner = inner.resize((w,h),RS).rotate(angle,resample=Image.Resampling.BICUBIC,expand=True)
    dest = x-inner.width//2,y-inner.height//2
    patch(im,dest,inner.convert('RGB'),np.array(inner.getchannel('A'))>210,4)


def saturation(im):
    # // 12-13 (QX-H, characters): Read by strips, no float copy of the full atlas. 建议
    s=0
    for y in range(0,im.height,128):
        a=np.asarray(im.crop((0,y,im.width,y+128)).convert('HSV'))
        s+=int(a[:,:,1].sum())
    return 100*s/(im.width*im.height*255)


def apply(path):
    big = 'big' in path.name
    shut = 'closed' in path.name
    # // 12-13 (QX-H, characters): Match the skin at the feathered edges using the two registered ImageGen passes. 建议
    iris, face, detail, skin, warm = (Image.open(OUT/(s+'.png')).convert('RGB') for s in ('iris','face','detail','skin','warm'))
    face = Image.blend(skin, face, .44)
    detail = Image.blend(warm, detail, .65)
    with Image.open(path) as im:
        before=saturation(im)
        # // 12-13 (QX-H, characters): Actual crop origins on the original and the rebuilt UV, double catchlight stays inside the iris. 建议
        if not shut:
            for info in ([(991,2832,-90,94,107),(4019,2204,3,98,106)] if big else
                         [(1199,1383,-151,99,114),(1980,3140,-107,105,119)]):
                register_iris(im,iris,*info)
        if big:
            # // 12-13 (QX-H, characters): Leave the second lid and material padding on the border island alone. 建议
            if shut:
                lid=tile(skin,0,288).transpose(Image.Transpose.ROTATE_270)
                patch(im,(842+85,2641+12),lid.crop((85,12,200,281)),edge=13)
            smile=tile(skin,1,160).transpose(Image.Transpose.ROTATE_270)
            patch(im,(786+44,2833+42),smile.crop((44,42,113,136)),edge=9)
            wrist=tile(face,2,276)
            patch(im,(1530+38,2980+51),wrist.crop((38,51,234,179)),edge=46)
            cheek=tile(face,3,256)
            patch(im,(204+14,105+38),cheek.crop((14,38,239,249)),edge=39)
            hair=tile(detail,3,336)
            patch(im,(100+24,1264+58),hair.crop((24,58,314,310)),edge=63)
        else:
            # // 12-13 (QX-H, characters): Separate hand islands and hair at the nape, leave the neighboring ear untouched. 建议
            patch(im,(1030+23,2410+29),tile(detail,0,192).crop((23,29,179,134)),edge=21)
            patch(im,(9,457+14),tile(detail,1,192).crop((9,14,108,105)),edge=20)
            patch(im,(2870+195,445+135),tile(detail,2,352).crop((195,135,329,305)),edge=27)
        # // 12-13 (QX-H, characters): Prevent a second chroma subsample at the rim of the lashes and iris. 建议
        if big:
            im.save(OUT/path.name,quality=97,subsampling=0)
        else:
            im.save(OUT/path.name,quality='keep')
    with Image.open(OUT/path.name) as result:
        assert result.size==(4096,4096)
        print(path.name, 'S %.5f -> %.5f' % (before,saturation(result)))
        if big:
            result.crop((760,2450,1200,3030)).save(OUT/('shut_check.png' if shut else 'open_check.png'))
            result.crop((3736,1860,4096,2490)).save(OUT/('other_shut.png' if shut else 'other_open.png'))
        elif not shut:
            for i,(x,y) in enumerate(((1199,1383),(1980,3140))):
                result.crop((x-133,y-133,x+133,y+133)).save(OUT/('uv%d.png'%i))


if __name__=='__main__':
    for file in sorted(SKIN.glob('*.jpg')):
        apply(file)
