"""Identify the actual blink texels, visible mouth/eye landmarks and their 1 cm collar."""
import io
import numpy as np
from numba import njit
from PIL import Image
from scipy.spatial import cKDTree
from perf2_bake import closest


# Normalized coordinates in the front rest tile used by the first-round sheets.
MOUTHS={
    'P00_fox':(.546,.405,.618,.479),'P02_pup':(.519,.386,.610,.467),
    'P03_acorn':(.439,.465,.557,.611),'P04_shark':(.424,.359,.562,.452),
    'P05_starbear':(.458,.389,.551,.457),'P06_shadecat':(.461,.429,.545,.504),
    'H01_hero':(.473,.324,.525,.377),'A01_player_rig':(.468,.350,.552,.421),
    'B01_npc_granny':(.461,.298,.536,.363),'B02_npc_ali':(.459,.290,.548,.356),
    'B03_npc_lumi':(.462,.321,.541,.386),'B11_npc_innkeeper':(.450,.263,.550,.352)}
EYES={
    'A01_player_rig':(.403,.289,.616,.376),'B01_npc_granny':(.389,.246,.605,.310),
    'B02_npc_ali':(.388,.221,.609,.291),'B03_npc_lumi':(.382,.252,.615,.329),
    'B11_npc_innkeeper':(.389,.192,.608,.279)}


@njit
def painted_faces(uv,changed):
    high,wide=changed.shape
    hit=np.zeros(len(uv),np.bool_)
    for i in range(len(uv)):
        tri=uv[i]*wide
        a,b,c=tri
        dx,dy=b-a;ex,ey=c-a;det=dx*ey-dy*ex
        if abs(det)<1e-12:continue
        for y in range(max(0,int(np.ceil(min(a[1],b[1],c[1])-.5))),min(high,int(np.floor(max(a[1],b[1],c[1])-.5))+1)):
            for x in range(max(0,int(np.ceil(min(a[0],b[0],c[0])-.5))),min(wide,int(np.floor(max(a[0],b[0],c[0])-.5))+1)):
                if not changed[high-1-y,x]:continue
                xx,yy=x+.5-a[0],y+.5-a[1]
                s,t=(xx*ey-yy*ex)/det,(dx*yy-dy*xx)/det
                if min(s,t,1.-s-t)>=-1e-9:
                    hit[i]=True;break
            if hit[i]:break
    return hit


@njit
def visible(f,screen,rect):
    size=1024
    label=np.full((size,size),-1,np.int32)
    depth=np.full((size,size),-1e30)
    xl,yl,xh,yh=rect*size
    for i in range(len(f)):
        tri=screen[f[i]]
        a,b,c=tri[:,:2]*size
        dx,dy=b-a;ex,ey=c-a;det=dx*ey-dy*ex
        if abs(det)<1e-12:continue
        for y in range(int(np.ceil(max(yl,min(a[1],b[1],c[1]))-.5)),int(np.floor(min(yh,max(a[1],b[1],c[1]))-.5))+1):
            for x in range(int(np.ceil(max(xl,min(a[0],b[0],c[0]))-.5)),int(np.floor(min(xh,max(a[0],b[0],c[0]))-.5))+1):
                xx,yy=x+.5-a[0],y+.5-a[1]
                s,t=(xx*ey-yy*ex)/det,(dx*yy-dy*xx)/det
                z=(1-s-t)*tri[0,2]+s*tri[1,2]+t*tri[2,2]
                if min(s,t,1.-s-t)>=-1e-9 and z>depth[y,x]:
                    depth[y,x]=z;label[y,x]=i
    return label


@njit
def close_edges(p,q,r,s,tol):
    u,v,w=q-p,s-r,p-r
    a,b,c,d,e=u@u,u@v,v@v,u@w,v@w
    det=a*c-b*b
    t=min(1.,max(0.,(b*e-c*d)/det)) if det>1e-24 else 0.
    h=min(1.,max(0.,(b*t+e)/max(c,1e-30)))
    t=min(1.,max(0.,(b*h-d)/max(a,1e-30)))
    delta=w+t*u-h*v
    return delta@delta<=tol


@njit
def side(a,b,tol):
    normal=np.cross(b[1]-b[0],b[2]-b[0])
    for j in range(3):
        start=a[j];end=a[(j+1)%3]
        u,v=closest(start,b[0],b[1],b[2])
        delta=start-b[0]-u*(b[1]-b[0])-v*(b[2]-b[0])
        if delta@delta<=tol:return True
        x=(start-b[0])@normal;y=(end-b[0])@normal
        if x*y<0:
            point=start+(end-start)*x/(x-y)
            u,v=closest(point,b[0],b[1],b[2])
            delta=point-b[0]-u*(b[1]-b[0])-v*(b[2]-b[0])
            if delta@delta<=tol:return True
    return False


@njit
def near_triangles(tris,lo,hi,pins,rows,indptr,indices):
    tol=(.01+1e-8)**2
    for iidx in range(len(rows)):
        i=rows[iidx]
        for j in indices[indptr[iidx]:indptr[iidx+1]]:
            gap=np.maximum(np.maximum(lo[i]-hi[j],lo[j]-hi[i]),0.)
            if gap@gap>tol:continue
            a,b=tris[i],tris[j]
            yes=side(a,b,tol) or side(b,a,tol)
            if not yes:
                for ia in range(3):
                    for ib in range(3):
                        if close_edges(a[ia],a[(ia+1)%3],b[ib],b[(ib+1)%3],tol):
                            yes=True;break
                    if yes:break
            if yes:
                pins[i]=True;break


def protected_patch(asset,pos,f,uv,opened,closed):
    seed=np.zeros(len(f),bool)
    changed_texels=changed_blocks=0
    if closed:
        with Image.open(opened) as img:
            ref=io.BytesIO();img.save(ref,'JPEG',quality=92)
        ref.seek(0)
        with Image.open(ref) as plain,Image.open(closed) as blink:
            changed=np.any(np.asarray(plain)!=np.asarray(blink),axis=2)
        H,W=changed.shape
        changed_texels=int(changed.sum())
        changed_blocks=int(changed.reshape(H//8,8,W//8,8).any((1,3)).sum())
        seed|=painted_faces(uv,changed)
    # Resolve front direction from the installed blink authoring landmarks.
    import json
    from pathlib import Path
    eye=json.loads((Path(__file__).resolve().parents[2]/'tools/eyes/eyes.json').read_text(encoding='utf8')).get(asset)
    sign=(1 if eye['side']=='pos' else -1) if eye else (1 if asset=='A01_player_rig' else -1)
    centre=(pos.min(0)+pos.max(0))*.5
    span=1.12*max(np.ptp(pos[:,0]),np.ptp(pos[:,2]))
    screen=np.column_stack((.5-sign*(pos[:,0]-centre[0])/span,.5-(pos[:,2]-centre[2])/span,sign*pos[:,1]))
    for rect in [MOUTHS[asset]]+([EYES[asset]] if asset in EYES else []):
        labels=visible(f,screen,np.array(rect))
        seed[np.unique(labels[labels>=0])]=True
    tri=pos[f]
    lo,hi=tri.min(1),tri.max(1)
    centre=(lo+hi)/2
    radius=np.max((hi-lo)/2,axis=1)
    pins=seed.copy()
    for group in np.array_split(np.flatnonzero(seed)[np.argsort(radius[seed])],min(16,int(seed.sum()))):
        rows=np.flatnonzero(~pins)
        candidates=cKDTree(centre[group]).query_ball_point(centre[rows],radius[rows]+radius[group].max()+.0100001,p=np.inf)
        lengths=np.fromiter(map(len,candidates),dtype=int,count=len(rows))
        if not lengths.sum():continue
        keep=lengths>0
        links=group[np.concatenate(candidates[keep]).astype(int)]
        ptr=np.r_[0,np.cumsum(lengths[keep])]
        near_triangles(tri,lo,hi,pins,rows[keep],ptr,links)
    return pins,dict(guard_version=2,face_mask_triangles=int(seed.sum()),exact_face_and_1cm_triangles=int(pins.sum()),
                     face_guard_metres=.01,blink_changed_jpeg_blocks=changed_blocks,blink_changed_texels=changed_texels,
                     mouth_front_rect=list(MOUTHS[asset]))
