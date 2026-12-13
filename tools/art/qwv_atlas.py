"""python -B tools/art/qwv_atlas.py. FBX_IO points to Blender's io_scene_fbx."""
# // 12-13 (QW, owner feedback): Preserve both original face layers. Only pack cropped ImageGen fabric into unreferenced UV space.
from pathlib import Path
import sys
import json
import numpy as np
from PIL import Image, ImageFilter
from scipy.ndimage import distance_transform_cdt, binary_erosion, binary_fill_holes, label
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
# // 12-13 (QW, owner feedback): Material IDs are separate from paint colours. Reuse the original ImageGen swatches in the extra UV slots. 建议
from qwv_pet import LIT_GOLD, LIT_ROSE, LIT_CREAM, LIT_SILVER, FIRE_TIP, ICE_CORE, STARS, PLUME, WINDOW, SNOW_TIP
COPY = {LIT_GOLD:1,LIT_ROSE:15,LIT_CREAM:0,LIT_SILVER:3,FIRE_TIP:4,ICE_CORE:9,STARS:12,PLUME:15,WINDOW:4,SNOW_TIP:0}
EXTRA = dict(fox=(FIRE_TIP,WINDOW), pup=(LIT_CREAM,ICE_CORE,SNOW_TIP), acorn=(LIT_GOLD,),
             shark=(LIT_GOLD,LIT_CREAM), starbear=(STARS,LIT_GOLD), shadecat=(LIT_SILVER,LIT_ROSE,PLUME))
LIGHT = dict(fox=(2,),pup=(),acorn=(2,),shark=(9,2),starbear=(2,),shadecat=(2,))


# // 12-13 (QW, owner feedback): Extract existing coat markings from the approved UVs. Keep unrelated fur, faces, corneas and specular dots out. 建议
def markings(path,base,pet):
    with Image.open(base) as tex:
        rgb=np.array(tex.convert('RGB').resize((1024,1024), Image.Resampling.BOX),dtype=np.int16)
    r,g,b=rgb.transpose(2,0,1)
    mask=np.zeros(r.shape,bool)
    if pet=='shadecat':
        # // 12-13 (QW, owner feedback): Select the painted crescent's connected island, not the adjacent white eyelid. 建议
        ids,_=label((r>184)&(g>141)&(b>144))
        moon=ids[853,353]
        assert moon and 65<(ids==moon).sum()<430
        mask=ids==moon
    elif pet=='acorn':
        # // 12-13 (QW, owner feedback): The only cyan paint on this atlas is the pair of lens islands. Preserve a dark centre. 建议
        cyan=(g>100)&(b>129)&(b-r>57)&(g-r>39)
        ids,_=label(cyan)
        cyan &= np.bincount(ids.ravel())[ids]>20
        # // 12-13 (QW, owner feedback): Fill the internal painted highlight before identifying the outside of a lens. 建议
        mask=cyan & ~binary_erosion(binary_fill_holes(cyan),iterations=5)
    elif pet in ('pup','fox'):
        # // 12-13 (QW, owner feedback): Select the distal tail by its original 3D position, then retain only gold or snow-coloured painted texels. 建议
        f=AnimationFile(path)
        geo=next(o for o in f.objects if o.id==b'Geometry')
        v=np.array(child(geo,b'Vertices').props[0]).reshape(-1,3)
        v/=np.ptp(v[:,2])
        face=np.array(child(geo,b'PolygonVertexIndex').props[0]).reshape(-1,3)
        face[:,2]=~face[:,2]
        uv=child(geo,b'LayerElementUV')
        points=np.array(child(uv,b'UV').props[0]).reshape(-1,2)
        corners=points[child(uv,b'UVIndex').props[0]].reshape(-1,3,2)
        cutoff=.765 if pet=='fox' else .619
        near=(v[face,1].max(1)<-.15)&(v[face,2].max(1)>cutoff)
        for tri,h in zip(corners[near],v[face[near],2]-cutoff):
            pix=tri*[1024,-1024]+[0,1024]
            a,e,d=pix[0],pix[1]-pix[0],pix[2]-pix[0]
            det=e[0]*d[1]-e[1]*d[0]
            if abs(det)<1.e-9: continue
            l,t=pix.min(0).astype(int)
            u,k=pix.max(0).astype(int)
            y,x=np.ogrid[t:min(k+1,1024),l:min(u+1,1024)]
            x=x+.5-a[0]
            y=y+.5-a[1]
            s=(x*d[1]-y*d[0])/det
            q=(e[0]*y-e[1]*x)/det
            mask[t:k+1,l:u+1] |= (s>=0)&(q>=0)&(s+q<=1)&(h[0]*(1-s-q)+s*h[1]+q*h[2]>0)
        mask &= ((r>182)&(g>111)&(g-b>48)) if pet=='fox' else ((r>162)&(g>164)&(b>161))
        # // 12-13 (QW, owner feedback): Keep the original visible gold forehead seal luminous as well as the three relief petals. 建议
        if pet=='fox':
            ids,_=label((r>215)&(g>84)&(b<126)&(r-b>118))
            stamp=ids[518,492]
            assert stamp and 240<(ids==stamp).sum()<650
            mask |= ids==stamp
    print(pet,'painted pixels',mask.sum(),flush=True)
    if pet in ('fox','pup','acorn','shadecat'): assert mask.any()
    return Image.fromarray(mask.astype('uint8')*255)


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
    # // 12-13 (QW, owner feedback): Derive soft linear masks using existing texture art and material IDs only. 建议
    emission = markings(path,next(t for t in src.glob('*.jpg') if 'eyes_closed' not in t.name),pet)
    slots = {}
    patches = []
    order=CLOTH[pet]+EXTRA[pet]
    for slot, rect in zip(order, spaces(path, len(order))):
        tile=COPY.get(slot,slot)
        x, y, x1, y1 = rect
        # // 12-13 (QW, owner feedback): Reserve a full compression block on each side and leave untouched gutters against the original coat. 建议
        c, r = tile % 4, tile // 4
        crop = tuple(round((v+pad)*cloth.width/4) for v, pad in zip((c,r,c+1,r+1), (.025,.025,-.025,-.025)))
        piece = cloth.crop(crop).resize((x1-x-8, y1-y-8), Image.Resampling.LANCZOS)
        patches.append((piece, (x+4, y+4)))
        area = (x//2+2, y//2+2, x1//2-2, y1//2-2)
        glow = slot in LIGHT[pet] or slot in EXTRA[pet]
        pile = 0 if pet == 'shark' or glow or tile in (1,7) else 94
        metal = 205 if tile == 1 else 0
        value = piece.convert('L').resize((area[2]-area[0], area[3]-area[1]), Image.Resampling.BOX)
        plush.paste((pile,0,metal,255), area)
        alpha = plush.getchannel('A')
        alpha.paste(value, area)
        plush.putalpha(alpha)
        # // 12-13 (QW, owner feedback): Use the longitudinal UV on tuft tips. Select the stars from the original felt instead of lighting the whole lining. 建议
        if slot==STARS:
            star=cloth.crop(crop).convert('L').point(lambda v:255 if v>=158 else 0)
            bright=star.resize(value.size,Image.Resampling.BOX)
            # // 12-13 (QW, owner feedback): Leave black cloth between stars even on the very small lining island. 建议
            emission.paste(bright.point(lambda v:255 if v>=21 else 0).filter(ImageFilter.MaxFilter(3)),area)
        elif slot in (FIRE_TIP,SNOW_TIP):
            emission.paste(255,(*area[:2],area[2],area[1]+round(value.height*.37)))
        elif glow:
            emission.paste(255,area)
        border = min(14, (x1-x)//4)
        slots[slot] = [(x+border)/2048, 1-(y1-border)/2048, (x1-border)/2048, 1-(y+border)/2048]
    # // 12-13 (QW, owner feedback): Verify the assigned slots before a mask-only recheck. Never repack the paint underneath an exported mesh.
    if 'masks' in sys.argv:
        assert json.loads((CHECK/(key+'_uv.json')).read_text())=={str(k):v for k,v in slots.items()}
    for eyes in (() if 'masks' in sys.argv else ('', '_eyes_closed')):
        base, = (t for t in src.glob('*.jpg') if ('eyes_closed' in t.name) == bool(eyes))
        paint = Image.open(base).convert('RGB')
        assert paint.size == (2048, 2048)
        for piece, pos in patches:
            paint.paste(piece, pos)
        paint.save(dest / (key + eyes + '.png'), compress_level=2)
        paint.close()
    if 'masks' not in sys.argv:
        plush.save(masks / (key + '_mask.png'))
        (CHECK / (key + '_uv.json')).write_text(json.dumps(slots), encoding='utf8')
    (masks / 'Emission').mkdir(exist_ok=True)
    # // 12-13 (QW, owner feedback): Soften the edges inside the spare compression gutter, with white centres and a zero background. 建议
    emission=emission.filter(ImageFilter.GaussianBlur(.76)).point(lambda v:round(255*max(0,min(1,(v-6)/211))))
    assert emission.getextrema()==(0,255)
    emission.save(masks / 'Emission' / (key + '_mask.png'))
    print(key, [piece.width for piece, _ in patches], flush=True)


# // 12-13 (QW, owner feedback): Follow the actual FBX texture links through the Toon resource path. Check both texture states and every used swatch. 建议
def verify_mask(path):
    key=path.stem+'_evo'
    pet=path.stem[4:]
    model=ART/key
    file=AnimationFile(model/(key+'.fbx'))
    tex=model/'Textures'
    names={Path(c.props[0].decode()).stem for o in file.objects if o.id in (b'Video',b'Texture')
           for c in o.elems if c.id in (b'FileName',b'Filename',b'RelativeFilename')}
    assert names=={key},names
    resource='Plush/Emission/'+next(iter(names))+'_mask'
    target=tex/'Resources'/(resource+'.png')
    assert list(ART.glob('P0*/Textures/Resources/'+resource+'.png'))==[target]
    for suffix in ('','_eyes_closed'):
        with Image.open(tex/(key+suffix+'.png')) as image:
            assert image.size==(2048,2048)
    with Image.open(target) as image:
        assert image.mode=='L' and image.size==(1024,1024)
        pixels=np.array(image)
    info=json.loads((CHECK/(key+'.json')).read_text())
    geo=next(o for o in file.objects if o.id==b'Geometry')
    uv=child(geo,b'LayerElementUV')
    points=np.array(child(uv,b'UV').props[0]).reshape(-1,2)
    idx=np.array(child(uv,b'UVIndex').props[0])[3*info['base']:]
    centres=points[idx].reshape(-1,3,2).mean(1)
    matched=np.zeros(len(centres),int)
    stats={}
    for tile,bounds in json.loads((CHECK/(key+'_uv.json')).read_text()).items():
        u,v,U,V=bounds
        hits=((centres>=[u-1.e-6,v-1.e-6])&(centres<=[U+1.e-6,V+1.e-6])).all(1)
        matched+=hits
        x,y,X,Y=np.round(np.array([u,1-V,U,1-v])*1024).astype(int)
        alpha=pixels[y:Y,x:X]
        on=int(tile) in LIGHT[pet]+EXTRA[pet]
        stats[tile]=[int(hits.sum()),int(alpha.min()),int(alpha.max())]
        assert alpha.max()==(255 if on else 0),(key,tile,stats[tile])
        if int(tile) in (STARS,FIRE_TIP,SNOW_TIP):
            assert alpha.min()==0
    assert np.all(matched==1)
    result=dict(resource=resource,white=int((pixels==255).sum()),black=int((pixels==0).sum()),
                soft=int(((pixels>0)&(pixels<255)).sum()),triangle_count_min_max=stats)
    assert min(result[k] for k in ('white','black','soft'))>0
    (CHECK/'r2/after'/(key+'_mask.json')).write_text(json.dumps(result,indent=2))
    print(key,resource,result['white'],result['soft'],flush=True)


# // 12-13 (QW, owner feedback): Do not operate on A rigs, human forms or a previous evolution export.
if __name__ == '__main__':
    codes=[a for a in sys.argv[1:] if a.startswith('P0')]
    for p in sorted(ART.glob('P0*/*.fbx')):
        if not p.stem.endswith('_evo') and (not codes or p.stem[:3] in codes):
            if 'verify' not in sys.argv:
                pack(p)
            if 'verify' in sys.argv or 'masks' in sys.argv:
                verify_mask(p)
