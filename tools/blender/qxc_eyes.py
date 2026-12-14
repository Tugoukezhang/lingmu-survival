"""Transfer the ImageGen eye atlas to the existing blink UVs. No procedural eye drawing."""
# // 12-13 (QX-C, pet motion): Reuse P8 camera calibration, triangle projection and original closed-eye fur. Evolved UVs share this prefix.
import json
from pathlib import Path
import sys
import numpy as np
from PIL import Image
from scipy.ndimage import map_coordinates, distance_transform_edt, binary_dilation

BASE=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(BASE/'tools/eyes'))
from make_blink import project,raster
CHECK=BASE/'art/raw/qxc_check'
ART=BASE/'unity/Assets/Art/Characters'
SPECS=json.loads((BASE/'tools/eyes/eyes.json').read_text(encoding='utf8'))


# // 12-13 (QX-C, pet motion): Crop the two eyelids and six individual irises. Clean up transparent gutters before resampling. 建议
def stamp(index):
    atlas=Image.open(CHECK/'eyes.png').convert('RGBA')
    size=atlas.width//3
    x=index%3*size
    y=index//3*size
    a=atlas.crop((x,y,x+size,y+size))
    a=a.crop(a.getchannel('A').point(lambda n:255 if n>72 else 0).getbbox())
    return np.asarray(a.convert('RGBa'),dtype=np.float32)


# // 12-13 (QX-C, pet motion): Project only visible socket triangles and their UV gutter. No painting on the far side of the head. 建议
def sockets(key):
    folder=Path('D:/ClaudeTools/eyes')/key
    spec=SPECS[key]
    view=json.loads((folder/'face.json').read_text())
    with np.load(folder/'mesh.npz') as m:
        x,y,z=project(m['P'],view,spec['side'])
        uv=m['UV'].copy()
    uv[:,:,1]=1-uv[:,:,1]
    res=view['views'][spec['side']]['res']
    w=2048
    for cx,cy,r in spec['eyes']:
        select=(x.max(1)>cx-1.65*r)&(x.min(1)<cx+1.65*r)&(y.max(1)>cy-1.5*r)&(y.min(1)<cy+1.5*r)
        depth=np.full((res,res),np.inf)
        for i in np.flatnonzero(select):
            a=raster(np.c_[x[i],y[i]],res,res)
            if a is not None:
                u,v,b=a
                np.minimum.at(depth,(v,u),b@z[i])
        rows=[]
        for i in np.flatnonzero(select):
            a=raster(uv[i]*w,w,w)
            if a is None:continue
            u,v,b=a
            px,py=b@x[i],b@y[i]
            visible=b@z[i]<=depth[py.astype(int),px.astype(int)]+.011
            rows.append(np.stack([v,u,(px-cx)/r,(py-cy)/r],1)[visible])
        v,u,s,t=np.concatenate(rows).T
        yield v.astype(int),u.astype(int),s,t


# // 12-13 (QX-C, pet motion): Mask out the pre-existing blink stroke with adjacent closed-fur texels, then alpha composite the cropped decal. 建议
def transfer(key,number):
    poses=list(sockets(key))
    for skin in (key,key+'_evo'):
        folder=ART/skin/'Textures'
        src=next(p for p in folder.glob('*_eyes_closed.*') if p.suffix!='.meta')
        tex=np.array(Image.open(src).convert('RGB'))
        target=folder/'Resources/PetEyes'
        target.mkdir(parents=True,exist_ok=True)
        for v,u,s,t in poses:
            dark=(np.abs(s)<1.42)&(np.abs(t)<.68)&(tex[v,u].mean(1)<(136 if number==5 else 157))
            mask=np.zeros(tex.shape[:2],bool)
            mask[v[dark],u[dark]]=True
            for y,x in zip(v[dark][::32],u[dark][::32]):
                ys=slice(max(0,y-48),y+49)
                xs=slice(max(0,x-48),x+49)
                roi=mask[ys,xs]
                sub=tex[ys,xs]
                if not roi.any():continue
                covered=binary_dilation(roi,iterations=2)
                iy,ix=distance_transform_edt(covered,return_distances=False,return_indices=True)
                sub[covered]=sub[iy[covered],ix[covered]]
                roi[:]=False
            if mask.any():
                m,n=np.where(mask)
                for y,x in zip(m,n):
                    if not mask[y,x]:continue
                    roi=mask[y-16:y+17,x-16:x+17]
                    sub=tex[y-16:y+17,x-16:x+17]
                    iy,ix=distance_transform_edt(roi,return_distances=False,return_indices=True)
                    sub[roi]=sub[iy[roi],ix[roi]]
                    roi[:]=False
        for kind,index,rx,ry in [('squint',0,.92,.76),('happy',1,1.04,.56),('startled',3+number,1.01,1.08)]:
            stamp_rgba=stamp(index)
            out=tex.copy()
            for eye,(v,u,s,t) in enumerate(poses):
                xx=s*(-1 if eye==1 and kind=='squint' else 1)
                coords=[(t/ry+1)*.5*(len(stamp_rgba)-1),(xx/rx+1)*.5*(stamp_rgba.shape[1]-1)]
                pix=np.stack([map_coordinates(c,coords,order=1) for c in stamp_rgba.transpose(2,0,1)],1)
                out[v,u]=np.clip(pix[:,:3]+out[v,u]*(1-pix[:,3:]/255)+.5,0,255)
                assert (pix[:,3]>128).sum()>100
            # // 12-13 (QX-C, pet motion): Opaque RGB maps keep full resolution and full chroma on the face UVs. 建议
            Image.fromarray(out).save(target/(src.stem.removesuffix('_eyes_closed')+'_'+kind+'.jpg'),quality=96,subsampling=0,optimize=True)
        print('UV',skin,flush=True)


if __name__=='__main__':
    for i,k in enumerate(sorted(n for n in SPECS if n.startswith('P0'))):
        if len(sys.argv)==1 or k[:3] in sys.argv[1:]:transfer(k,i)
