"""Strands for everybody's hair.

A generated head of hair is a handful of smooth, glossy lumps: from behind, which is how the player sees the traveller all day, it reads as toffee. Here every
lump gets strands that run from the scalp to its tip. The way they run is the way away from the roots, measured along the surface (from under the cap, the
bandana, the crown or the band of the bun); noise is drawn out along it and then sorted: a few dark partings, a few light strands, quiet between them, as a
brush would put them. Roots are deeper, tips lighter. Lightness moves a little and colour with it (shade gets richer, not greyer).

    python -B tools/art/people_hair.py [who]            look only (before and after)
    python -B tools/art/people_hair.py --write [who]    write the textures (closed-eye copies as well)
"""
import sys, os, time
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path[:0]=['D:/ClaudeTools/r33/arms',HERE]
import numpy as np, numba as nb
from PIL import Image
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import dijkstra
from scipy.spatial import cKDTree
from scipy.ndimage import distance_transform_edt, gaussian_filter, binary_dilation
from people_skin import ART, FILES, fade, lab, rgb, Rig, V, bake, zones, draw, sheet
ORIG='D:/ClaudeTools/r33/bak/hair/'          # the textures before any strand was laid
def source(name,t): p=ORIG+t+'.jpg'; return p if os.path.exists(p) else ART+f'{name}/Textures/{t}.jpg'
un=lambda a: a/np.maximum(np.linalg.norm(a,axis=-1,keepdims=True),1e-12)
# hair colour: hue from, to, softness; chroma; lightness. Strength of partings / locks / threads, depth of the roots, shift of the shade in hue (Lab a, b per unit of darkness)
WHO={
 'H01_hero':      dict(win=((30,59,5),(12,46,5),(8,60,6)), cut=(4.0,3.3,2.0), root=7.0, tip=3.6, shade=(.10,-.16), roots='cloth'),
 'B02_npc_ali':   dict(win=((28,76,8),(6,42,4),(5,52,6)),  cut=(3.8,3.0,1.8), root=6.0, tip=3.6, shade=(.10,-.14), roots='cloth'),
 # Lumi's locks are painted already, and well: strands across them only confused the eye
 '-B03_npc_lumi': dict(win=((-62,-8,8),(14,70,5),(16,86,6)),cut=(3.8,2.9,1.7), root=5.5, tip=3.2, shade=(.02,-.20), roots='crown'),
 'B01_npc_granny':dict(win=((-40,100,10),(-5,20,4),(50,101,8)),cut=(2.6,1.9,1.2), root=4.2, tip=.8, shade=(-.05,-.22), roots='band'),
}
def window(x,w): a,b,s=w; return fade(x,a-s,a+s*.2)*(1-fade(x,b-s*.2,b+s))
def weld(v):
    k=np.round(v*2e4).astype(np.int64); _,inv=np.unique(k,axis=0,return_inverse=True); inv=inv.ravel(); return inv,inv.max()+1
def mean_on(inv,m,x): c=np.bincount(inv,minlength=m).astype(float); return np.stack([np.bincount(inv,x[:,i],m)/c for i in range(x.shape[1])],1)
@nb.njit(parallel=True,fastmath=True)
def value(P,cell,seed):
    """smooth noise in space, one number for each point, about -1..1"""
    n=len(P); out=np.empty(n,np.float32)
    for i in nb.prange(n):
        x=P[i,0]/cell+512.5; y=P[i,1]/cell+512.5; z=P[i,2]/cell+512.5; ix=int(np.floor(x)); iy=int(np.floor(y)); iz=int(np.floor(z)); fx=x-ix; fy=y-iy; fz=z-iz
        fx=fx*fx*(3-2*fx); fy=fy*fy*(3-2*fy); fz=fz*fz*(3-2*fz); s=0.0
        for a in range(2):
            for b in range(2):
                for c in range(2):
                    h=(ix+a)*374761393+(iy+b)*668265263+(iz+c)*1274126177+seed*974634777; h&=0x7fffffff; h=((h^(h>>13))*1103515245+12345)&0x7fffffff; h=((h^(h>>16))*69069+1)&0x7fffffff
                    s+=(h/1073741824.0-1.0)*(fx if a else 1-fx)*(fy if b else 1-fy)*(fz if c else 1-fz)
        out[i]=s
    return out
def flat(x): x=x-x.mean(); return x/max(x.std(),1e-6)
@nb.njit(inline='always')
def grain(x0,y0,z0,cell,seed):
    x=x0/cell+512.5; y=y0/cell+512.5; z=z0/cell+512.5; ix=int(np.floor(x)); iy=int(np.floor(y)); iz=int(np.floor(z)); fx=x-ix; fy=y-iy; fz=z-iz
    fx=fx*fx*(3-2*fx); fy=fy*fy*(3-2*fy); fz=fz*fz*(3-2*fz); s=0.0
    for a in range(2):
        for b in range(2):
            for c in range(2):
                h=(ix+a)*374761393+(iy+b)*668265263+(iz+c)*1274126177+seed*974634777; h&=0x7fffffff; h=((h^(h>>13))*1103515245+12345)&0x7fffffff; h=((h^(h>>16))*69069+1)&0x7fffffff
                s+=(h/1073741824.0-1.0)*(fx if a else 1-fx)*(fy if b else 1-fy)*(fz if c else 1-fz)
    return s
@nb.njit(parallel=True,fastmath=True)
def trace(P,lo,H,box,F,N,Q,cell,length,seed,steps):
    """noise drawn out along the flow. 12-24: the steps must be shorter than the grain, or every strand gets rungs like a rope"""
    n=len(P); out=np.empty(n,np.float32); h=length/steps; half=steps//2
    for i in nb.prange(n):
        acc=grain(P[i,0],P[i,1],P[i,2],cell,seed); wt=1.0
        for sgn in (1.0,-1.0):
            x=P[i,0]; y=P[i,1]; z=P[i,2]
            for j in range(half):
                a=int((x-lo[0])/H); b=int((y-lo[1])/H); c=int((z-lo[2])/H)
                if a<0 or b<0 or c<0 or a>=box.shape[0] or b>=box.shape[1] or c>=box.shape[2]: break
                v=box[a,b,c]
                if v<0: break
                x+=sgn*h*F[v,0]; y+=sgn*h*F[v,1]; z+=sgn*h*F[v,2]; off=(x-Q[v,0])*N[v,0]+(y-Q[v,1])*N[v,1]+(z-Q[v,2])*N[v,2]; x-=off*N[v,0]; y-=off*N[v,1]; z-=off*N[v,2]
                w=1-((j+1)/(half+1))**2; acc+=w*grain(x,y,z,cell,seed); wt+=w
        out[i]=acc/wt
    return out
def cells(P,tv,flow,normal,H=.0026):
    """boxes round the hair, each with the way the hair runs there and the skin of the lock it belongs to"""
    lo=P.min(0)-6*H; dims=np.ceil((P.max(0)-lo)/H).astype(int)+7; at=((P-lo)/H).astype(int); on=np.zeros(dims,bool); on[at[:,0],at[:,1],at[:,2]]=True; on=binary_dilation(on,iterations=2)
    box=np.full(dims,-1,np.int32); box[on]=np.arange(on.sum()); mid=(np.argwhere(on)+.5)*H+lo; step=max(1,len(P)//400000); near=cKDTree(P[::step]); _,k=near.query(mid,workers=2); Q=P[::step][k]
    d,j=tv.query(Q,k=4,workers=2); w=1/(d+.0012)**2; w/=w.sum(1,keepdims=True); return lo,H,box,un((flow[j]*w[...,None]).sum(1)),un((normal[j]*w[...,None]).sum(1)),Q
def mend(tex):
    """The horn that grew out of the cap is gone from the mesh (LingmuHeroRound.Shave); its orange paint goes from the cloth."""
    s=Rig('H01_hero'); size=tex.shape[0]; inv,m=weld(s.v); p=mean_on(inv,m,s.v); T=inv[s.tri]; E=np.unique(np.sort(np.concatenate((T[:,[0,1]],T[:,[1,2]],T[:,[2,0]])),1),axis=0); E=E[E[:,0]!=E[:,1]]
    G=coo_matrix((np.linalg.norm(p[E[:,0]]-p[E[:,1]],axis=1)+1e-9,(E[:,0],E[:,1])),shape=(m,m)).tocsr(); d=dijkstra(G,directed=False,indices=int(np.argmin(np.linalg.norm(p-V(-.1897,.8149,-.1029),axis=1))),limit=.09)
    out=np.zeros((size,size,3),np.float32); own=np.full((size,size),-1,np.int64); bake(s.uv.astype(np.float64),s.tri.astype(np.int64),s.v.astype(np.float64),size,out,own)
    zone=np.append((d[T]<.085).all(1),False)[own]; core=np.append((d[T]<.066).all(1),False)[own]; blue=gaussian_filter(tex[...,2]-tex[...,0],1.0*size/2048); how=(1-fade(blue,.10,.19))*core; bad=how>.02; good=zone&(blue>.17)
    g=np.where(good); step=max(1,len(g[0])//5000); g=(g[0][::step],g[1][::step]); q=np.where(bad); dist,i=cKDTree(out[g]).query(out[q],k=40); w=1/(dist+.004)**2; w/=w.sum(1,keepdims=True); res=tex.copy(); h=how[q][:,None]
    res[q]=res[q]*(1-h)+(tex[g][i]*w[...,None]).sum(1)*h; used=own>=0; dst,(iy,ix)=distance_transform_edt(~used,return_indices=True); near=(~used)&(dst<12*size/2048)&bad[iy,ix]; res[near]=res[iy[near],ix[near]]
    print('   mended',int(bad.sum()),'texels of the cap'); return res
def comb(name,size=2048):
    t0=time.time(); s=Rig(name); w=WHO[name]; say=lambda x: print('  ',name,x,'%.0f s'%(time.time()-t0),flush=True)
    native=np.asarray(Image.open(source(name,FILES[name][0])).convert('RGB').resize((size,size),Image.LANCZOS),np.float32)/255
    if name=='H01_hero': native=mend(native)
    arm,head,leg=zones(s); at=np.concatenate((s.v,un(s.n),head[:,None]),1).astype(np.float64); out=np.zeros((size,size,7),np.float32); own=np.full((size,size),-1,np.int64)
    bake(s.uv.astype(np.float64),s.tri.astype(np.int64),at,size,out,own); used=own>=0; k=size/2048
    L=lab(native); soft=np.stack([gaussian_filter(L[...,c],2.2*k) for c in range(3)],-1); chroma=np.hypot(soft[...,1],soft[...,2]); hue=np.degrees(np.arctan2(soft[...,2],soft[...,1]))
    mask=window(hue,w['win'][0])*window(chroma,w['win'][1])*window(soft[...,0],w['win'][2])*(out[...,6]>.45)*used
    if name=='B02_npc_ali': mask*=(np.abs(out[...,0])>.0)                       # nothing else on the head is brown
    say('mask %.1f%%'%(100*mask.mean()))
    # per vertex: hair or not
    q=np.clip(np.stack(((1-s.uv[:,1])*size,(s.uv[:,0]%1)*size),1).astype(int),0,size-1); hv=mask[q[:,0],q[:,1]]
    inv,m=weld(s.v); p=mean_on(inv,m,s.v); nn=un(mean_on(inv,m,un(s.n))); hair=np.maximum.reduceat(hv[np.argsort(inv,kind='stable')],np.r_[0,np.cumsum(np.bincount(inv))[:-1]])>.35; hd=mean_on(inv,m,head[:,None])[:,0]
    T=inv[s.tri]; T=T[(T[:,0]!=T[:,1])&(T[:,1]!=T[:,2])&(T[:,0]!=T[:,2])]; E=np.unique(np.sort(np.concatenate((T[:,[0,1]],T[:,[1,2]],T[:,[2,0]])),1),axis=0)
    both=hair[E[:,0]]&hair[E[:,1]]; I,J=E[both].T; H=np.where(hair)[0]; tree=cKDTree(p[H]); d,j=tree.query(p[H],k=14,distance_upper_bound=.030); a=np.repeat(H,14); ok=np.isfinite(d.ravel()); b=H[np.minimum(j.ravel(),len(H)-1)]; a,b,dd=a[ok],b[ok],d.ravel()[ok]
    G=coo_matrix((np.r_[np.linalg.norm(p[I]-p[J],axis=1),dd*1.6+.004]+1e-6,(np.r_[I,a],np.r_[J,b])),shape=(m,m)).tocsr(); G=G.minimum(G.T) if False else G
    # roots
    if w['roots']=='cloth':
        cloth=np.where((~hair)&(hd>.6)&(p[:,1]>.80))[0]; col=L[q[:,0],q[:,1]]; cv=mean_on(inv,m,col); hu=np.degrees(np.arctan2(cv[:,2],cv[:,1])); ch=np.hypot(cv[:,1],cv[:,2])
        want=(hu<-60)&(ch>8) if name=='H01_hero' else (hu>30)&(ch>48)
        cap=np.where(want&(hd>.6))[0]; dcap,_=cKDTree(p[cap]).query(p[H]); src=H[dcap<.018]
    elif w['roots']=='crown': top=H[np.argsort(-p[H,1])]; c=np.array([0,p[H,1].max()-.05,p[H,2].mean()]); src=H[np.linalg.norm(p[H]-c,axis=1)<np.partition(np.linalg.norm(p[H]-c,axis=1),12)[12]+.012]
    else:
        col=mean_on(inv,m,L[q[:,0],q[:,1]]); band=np.where((hd>.6)&(col[:,0]<50)&(np.hypot(col[:,1],col[:,2])>14)&(p[:,1]>.82)&(p[:,2]<.06)&(np.abs(p[:,0])<.10))[0]; say(f'band {len(band)} {p[band].mean(0).round(3) if len(band) else None}'); db,_=cKDTree(p[band]).query(p[H]); src=H[db<.016]
    phi=dijkstra(G,directed=False,indices=src,min_only=True); far=~np.isfinite(phi); phi[far]=np.nanmax(phi[np.isfinite(phi)])
    say(f'roots {len(src)} of {len(H)}')
    # which way it runs, smooth along the lump
    A=coo_matrix((np.ones(2*len(I)),(np.r_[I,J],np.r_[J,I])),shape=(m,m)).tocsr(); deg=np.maximum(np.asarray(A.sum(1)).ravel(),1)
    ph=phi.copy()
    for _ in range(4): ph=.5*ph+.5*np.where(hair,(A@ph)/deg,ph)
    HT=T[hair[T].all(1)]; x,y,z=p[HT[:,0]],p[HT[:,1]],p[HT[:,2]]; N=np.cross(y-x,z-x); N/=np.maximum(np.linalg.norm(N,axis=1),1e-12)[:,None]
    g=np.cross(N,z-y)*ph[HT[:,0],None]+np.cross(N,x-z)*ph[HT[:,1],None]+np.cross(N,y-x)*ph[HT[:,2],None]; f=np.zeros((m,3)); [np.add.at(f,HT[:,c],g) for c in range(3)]
    f=un(f-nn*(f*nn).sum(1,keepdims=True))
    for _ in range(14): f=f+.85*(A@f)/deg[:,None]; f=un(f-nn*(f*nn).sum(1,keepdims=True))
    # texels
    on=mask>.03; P=out[on][:,:3].astype(np.float64); tv=cKDTree(p[H]); fh,nh,ph_=f[H],nn[H],phi[H]
    field=cells(P,tv,fh,nh); say('texels %d, boxes %d'%(on.sum(),len(field[3]))); line=lambda cell,length,seed: flat(trace(P,*field,cell,length,seed,2*int(np.ceil(length/(cell*.42)/2))))
    big=line(.0125,.16,3); mid=line(.0054,.13,5); fine=line(.0025,.090,7); say('strands')
    # sorted: a few dark partings, a few light strands, quiet between
    sort=lambda x,lo,hi: -np.maximum(0,-x-lo)*1.55+np.maximum(0,x-hi)*1.0+.22*x
    dist,jj=tv.query(P,k=3); ww=1/(dist+.0012); ww/=ww.sum(1,keepdims=True); away=(ph_[jj]*ww).sum(1); reach=np.percentile(away,92)
    c=w['cut']; shape=c[0]*sort(big,.55,.75)*.72+c[1]*sort(mid,.45,.80)+c[2]*sort(fine,.35,.80)
    root=(1-fade(away,.004,.055)); tip=fade(away/reach,.45,1.0); d=np.clip(shape,-15,9)-w['root']*root+w['tip']*tip
    full=np.zeros((size,size),np.float32); full[on]=d*mask[on]
    dst,(iy,ix)=distance_transform_edt(~used,return_indices=True); near=(~used)&(dst<12*k); full[near]=full[iy[near],ix[near]]
    print(name,'hair vertices',len(H),'roots',len(src),'reach %.3f'%reach,'texels',int(on.sum()),'lightness moves by %.1f'%full[on].std(),'%.0f s'%(time.time()-t0)); return s,native,full,mask,f[inv],phi[inv]
def dull(L,on):
    """the painted shine that runs straight across the locks like light on toffee: most of it goes, the strands carry the light now"""
    k=L.shape[0]/2048; w=gaussian_filter(on,15*k)+1e-3; low=gaussian_filter(L[...,0]*on,15*k)/w; over=np.maximum(0,L[...,0]-low-2.5)*on; L[...,0]-=.68*over
    for c in (1,2): m=gaussian_filter(L[...,c]*on,15*k)/w; L[...,c]+=(m-L[...,c])*np.clip(over/12,0,.6)
    return L
def lay(tex,d,name,on=None):
    L=lab(tex)
    if on is not None and name!='B01_npc_granny': L=dull(L,on)
    w=WHO[name]; room=np.clip((99-L[...,0])/10,.2,1); d=np.where(d>0,d*room,d); C=np.hypot(L[...,1],L[...,2]); L[...,0]+=d
    k=np.where(d<0,1-.012*d,1+.006*d); L[...,1]=L[...,1]*k-w['shade'][0]*np.minimum(d,0); L[...,2]=L[...,2]*k-w['shade'][1]*np.minimum(d,0)      # shade is richer, light keeps its gold
    return np.clip(rgb(L),0,1).astype(np.float32)
def view(s,tex,size=560):
    keep=s.tex; s.tex=tex.astype(np.float32); a=[draw(s,s.v,yaw=y,pitch=8,box=(-.27,.27,.60,1.10),size=size) for y in (205,120,20)]; s.tex=keep; return a
if __name__=='__main__':
    write='--write' in sys.argv; who=[a for a in sys.argv[1:] if not a.startswith('--')] or [k for k in WHO if k[0]!='-']; ims=[]; names=[]
    size=2048 if write else int(os.environ.get('SIZE','1024'))
    for n in who:
        s,tex,d,mask,f,phi=comb(n,size)
        if write:
            for t in FILES[n]:
                p=ART+f'{n}/Textures/{t}.jpg'; im=Image.open(source(n,t)).convert('RGB'); src=np.asarray(im,np.float32)/255; big=np.asarray(Image.fromarray(d).resize(im.size,Image.BICUBIC),np.float32)
                if n=='H01_hero': src=mend(src)
                Image.fromarray((np.clip(lay(src,big,n,np.clip(np.asarray(Image.fromarray(mask.astype(np.float32)).resize(im.size,Image.BICUBIC),np.float32),0,1)),0,1)*255+.5).astype(np.uint8)).save(p,quality=95,subsampling=0); print('written',p,im.size)
            continue
        for tag,t in (('before',tex),('after',lay(tex,d,n,mask.astype(np.float32)))):
            for k,im in enumerate(view(s,t)): ims.append(im); names.append(f'{n} {tag}')
    if ims: print(sheet(ims,6,names,'hair_new.jpg'))
