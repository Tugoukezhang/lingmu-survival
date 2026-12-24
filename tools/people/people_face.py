"""The skin of the four faces, away from the features the shader paints.

What the generator left there: shades of old lashes and glasses at the temples, torn edges between projections, ears in two colours. The face is taken as a surface
(it grows from the cheeks over flat edges and stops at the crease where a lock of hair begins), so skin and hair never have to be told apart by colour. On that surface,
and on the ears, the colour is averaged through space without the strays, and every stray is brought to it.

    python -B tools/art/people_face.py [who]      look only (before and after)"""
import sys, os, time
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path[:0]=['D:/ClaudeTools/r33/arms',HERE]
import numpy as np
from PIL import Image
from collections import deque
from scipy.ndimage import gaussian_filter, map_coordinates, distance_transform_edt
from people_skin import ART, FILES, fade, lab, rgb, Rig, V, bake, draw, sheet
EYE={'H01_hero':727,'B01_npc_granny':748,'B02_npc_ali':770,'B03_npc_lumi':727}      # height of the eyes, thousandths of the body (LingmuFurBake.Portrait)
SIDE={'B02_npc_ali':86,'H01_hero':80,'B03_npc_lumi':74,'B01_npc_granny':92}
MASK={'H01_hero':(47,137,.0037,95,86,88),'B01_npc_granny':(55,144,.00246,111,88,109),'B02_npc_ali':(55,148,.0025,104,98,103),'B03_npc_lumi':(59,137,.0021,112,98,96)}
F=lambda x: (lambda t:t*t*(3-2*t))(np.clip(x,0,1))
def drawn(who,p,h):
    """how much of the skin the shader paints itself (the same sums as LingmuFurBake.Portrait)"""
    gap,forehead,slope,edge,top,chin=MASK[who]; x=np.abs(p[:,0]); d=p[:,2]; front=forehead-slope*x*x+17*F((6-h)/36)
    if 'lumi' in who: front=np.minimum(front,np.where((x<16)&(h<-8),146,np.where((x<30)&(h>-24)&(h<-8),125.5,130.6)))
    if 'granny' in who: front=np.where((x>26)&(x<95)&(h>-8)&(h<22),140,np.minimum(front,139))
    w=F((top-h)/20)*F((h+chin)/20)*F((edge-x)/16)*F((d-48)/19)*F((front+2-d)/4)
    if 'lumi' in who: w=w*(1-F((x-53)/16)*F((-h-43)/11))
    if 'ali' in who: w=w*(1-F((x-84)/10)*F((-h-20)/12))
    return w
def place(who,s):
    lo,hi=s.v.min(0),s.v.max(0); p=(s.v-(lo+hi)/2)/((hi[1]-lo[1])/1000); return p,500+p[:,1]-EYE[who]
def weld(v):
    k=np.round(v*2e4).astype(np.int64); _,inv=np.unique(k,axis=0,return_inverse=True); inv=inv.ravel(); return inv,inv.max()+1
def grow(who,s,most=32,xmax=118,low=-112,high=100):
    """triangles of the face; and small pieces standing on it (old lashes)"""
    p,h=place(who,s); inv,m=weld(s.v); T=inv[s.tri]; q=np.zeros((m,3)); q[inv]=s.v; N=np.cross(q[T[:,1]]-q[T[:,0]],q[T[:,2]]-q[T[:,0]]); A=np.linalg.norm(N,axis=1); N/=np.maximum(A,1e-15)[:,None]; c=p[s.tri].mean(1); ch=h[s.tri].mean(1); edges={}
    for t,(a,b,e) in enumerate(T):
        for u,v in ((a,b),(b,e),(e,a)): edges.setdefault((min(u,v),max(u,v)),[]).append(t)
    nb=[set() for _ in T]
    for ts in edges.values():
        for i in ts: nb[i].update(j for j in ts if j!=i)
    got=np.zeros(len(T),bool); dq=deque(); lim=np.where(np.abs(c[:,0])>SIDE.get(who,84),np.cos(np.radians(20)),np.cos(np.radians(most)))      # at the temples the locks lie flat on the skin
    for sx,sh in ((45,-45),(-45,-45),(0,-60),(60,-60),(-60,-60)):
        o=np.argmin((c[:,0]-sx)**2+(ch-sh)**2+1e6*((c[:,2]<60)|(N[:,2]<.2))); got[o]=True; dq.append(o)
    while dq:
        i=dq.popleft()
        for j in nb[i]:
            if got[j] or abs(c[j,0])>xmax or not low<ch[j]<high or c[j,2]<20: continue
            if A[j]>1e-13 and A[i]>1e-13 and (N[i]*N[j]).sum()<max(lim[i],lim[j]): continue
            got[j]=True; dq.append(j)
    # what is left inside the face, piece by piece
    left=(~got)&(np.abs(c[:,0])<xmax-4)&(ch>-60)&(ch<62)&(c[:,2]>60); seen=np.zeros(len(T),bool); bits=[]
    for o in np.where(left)[0]:
        if seen[o]: continue
        piece=[o]; seen[o]=True; k=0; big=False
        while k<len(piece):
            for j in nb[piece[k]]:
                if not got[j] and not seen[j]:
                    seen[j]=True; piece.append(j)
            k+=1
            if len(piece)>90: big=True
        if not big: bits.append(np.array(piece))
    return got,bits,c,ch,N
def clean(who,s,tex,most=32,strong=1.):
    """returns the texture with even skin on face and ears"""
    size=tex.shape[0]; got,bits,c,ch,N=grow(who,s,most); p,h=place(who,s); out=np.zeros((size,size,5),np.float32); own=np.full((size,size),-1,np.int64)
    bake(s.uv.astype(np.float64),s.tri.astype(np.int64),np.c_[p,h,drawn(who,p,h)].astype(np.float64),size,out,own); L=lab(tex)
    face=got.copy()
    for b in bits:
        if abs(c[b,0]).min()>70: face[b]=True                          # the old lashes at the outer corners
    on=np.append(face,False)[own]; x=np.abs(out[...,0]); hh=out[...,3]; d=out[...,2]; hue=np.degrees(np.arctan2(L[...,2],L[...,1])); chroma=np.hypot(L[...,1],L[...,2])
    fleshy=(L[...,0]>58)&(hue>28)&(hue<82)&(chroma>9)&(chroma<56)
    ear=(~on)&(own>=0)&(x>92)&(hh>-88)&(hh<14)&(d>-34)&(d<52)&(L[...,0]>40)&(hue>22)&(hue<84)&(chroma>9)&(chroma<74)
    if who=='B02_npc_ali': ear&=~((L[...,0]<60)&(chroma<33))&(x<150)              # his hair is as brown as the shade in the ear, only duller
    res=L.copy()
    for zone,grid,wide,keep in ((on,1/7.,3.2,2.5),(ear,1/6.,2.6,3.0)):
        if zone.sum()<500: continue
        iy,ix=np.where(zone); P=out[iy,ix][:,:3]*grid; lo=P.min(0)-8; dims=np.ceil(P.max(0)-lo+9).astype(int); at=(P-lo); cell=np.ravel_multi_index(np.round(at).astype(int).T,dims); V3=L[iy,ix]; n=int(np.prod(dims)); w=fleshy[iy,ix].astype(np.float64)+1e-4
        if zone is on: w*=np.where((np.abs(x[iy,ix]-52)<44)&(np.abs(hh[iy,ix])<40),1e-3,1)                      # eyes tell nothing about skin
        blur=lambda a: gaussian_filter(np.bincount(cell,a,n).reshape(dims).astype(np.float32),wide,truncate=3); co=at.T.astype(np.float32)
        for _ in range(4):
            W=map_coordinates(blur(w),co,order=1); mean=np.stack([map_coordinates(blur(w*V3[:,k]),co,order=1) for k in range(3)],1)/np.maximum(W,1e-7)[:,None]; far=np.sqrt(((V3-mean)**2*[1,.7,.7]).sum(1)); w=(fleshy[iy,ix]+1e-4)/(1+(far/5)**4)
            if zone is on: w*=np.where((np.abs(x[iy,ix]-52)<44)&(np.abs(hh[iy,ix])<40),1e-3,1)
        if zone is ear: mean[:,1]*=.90; mean[:,2]*=.86; mean[:,0]=mean[:,0]*.75+82*.25                             # a hollow, not a wound
        t=fade(far,keep,keep*2.4)*strong
        if zone is on: t=t*(1-fade(out[iy,ix][:,4],.95,1.))*fade(hh[iy,ix],-104,-84)
        soft=V3-mean; soft[:,0]=np.clip(soft[:,0],-3,3); res[iy,ix]=np.where(True,V3*(1-t[:,None])+(mean+soft*.35)*t[:,None],V3)
        if zone is ear: res[iy,ix]=mean+(V3-mean)*.35
    img=rgb(res).astype(np.float32); touched=(on|ear); used=own>=0; dst,(iy,ix)=distance_transform_edt(~used,return_indices=True); near=(~used)&(dst<12*size/2048)&touched[iy,ix]; img[near]=img[iy[near],ix[near]]
    keepit=~(touched|near); img[keepit]=tex[keepit]; print('   ',who,'face triangles',int(got.sum()),'loose bits',[len(b) for b in bits],'ear texels',int(ear.sum())); return np.clip(img,0,1),got,bits
def view(who,s,tex,size=420):
    keep=s.tex; s.tex=tex.astype(np.float32); e=EYE[who]/1000; a=[draw(s,s.v,yaw=y,pitch=0,box=(-.14+o,.14+o,e-.14,e+.14),size=size) for y,o in ((0,0),(35,.03),(75,.02),(-35,-.03),(-75,-.02))]; s.tex=keep; return a
if __name__=='__main__':
    import people_hair as ph
    ims=[];labs=[]
    for who in ([a for a in sys.argv[1:] if not a.startswith('--')] or ['B02_npc_ali']):      # the others are clean; Granny's and Lumi's wire frames would go with the strays
        s=Rig(who); T=np.asarray(Image.open(ph.source(who,FILES[who][0])).convert('RGB').resize((2048,2048),Image.LANCZOS),np.float32)/255; new,got,bits=clean(who,s,T); ims+=view(who,s,T)+view(who,s,new); labs+=[who+' before']*5+[who+' after']*5
    print(sheet(ims,5,labs,'face_new.jpg'))
