"""Comb the coat into a pet's paint: fine hairs, locks and overlapping tufts that run from the nose over the back, down the legs and out to the tips of ears and tail.

The generated atlases are smooth gradients with painted highlights, and a smooth gradient reads as clay or plastic however soft its light is. Hair has a
direction: here it is the way away from the nose, measured along the surface (a geodesic distance; its gradient flows as the coat of a real animal lies).
Strokes with a point follow it in three sizes (tufts, locks, hairs), dark at the root and light at the tip, and lie on one another like roof tiles. (Noise drawn out
along the hair was tried first: close by it reads as wood grain.) They only move lightness a little and the colour with it, so markings stay where they are.
Eyes, nose, metal and cloth are left alone by the pile mask (Resources/Plush). The closed-eye and expression atlases get the same strokes.

    python -B tools/art/pet_groom.py P00_fox [...]            sheet with before and after
    python -B tools/art/pet_groom.py --write P00_fox [...]    write the textures; the first time the originals are kept in KEEP
"""
import sys, os, glob, shutil, time
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path[:0]=['D:/ClaudeTools/r33/arms',HERE]
import numpy as np, numba as nb
from PIL import Image
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import dijkstra, connected_components
from scipy.spatial import cKDTree
from scipy.ndimage import distance_transform_edt, gaussian_filter
from rigread import read, UA
from skinmap import bake
ART=UA+'Assets/Art/Characters/'; KEEP='D:/ClaudeTools/r33/bak/pets/'
# strength of hairs / locks / tufts (Lab L), length of a tuft (body heights), how much of the hard painted gloss goes
LOOK={'P00_fox':(2.1,2.9,4.6,.070,.75),'P02_pup':(1.9,2.6,4.0,.070,.6),'P03_acorn':(1.9,2.6,3.6,.062,.6),'P04_shark':(0,0,0,.05,.6),'P05_starbear':(2.1,3.0,3.8,.052,.6),'P06_shadecat':(1.7,2.2,3.0,.070,.5)}
un=lambda a: a/np.maximum(np.linalg.norm(a,axis=-1,keepdims=True),1e-12)
fade=lambda x,a,b: (lambda t: t*t*(3-2*t))(np.clip((x-a)/(b-a),0,1))
M=np.array([[.4124564,.3575761,.1804375],[.2126729,.7151522,.0721750],[.0193339,.1191920,.9503041]],np.float32); W=np.array([.95047,1,1.08883],np.float32); IM=np.linalg.inv(M).astype(np.float32)
def lab(c):
    c=np.where(c>.04045,((c+.055)/1.055)**2.4,c/12.92).astype(np.float32)@M.T/W; f=np.where(c>.008856,np.cbrt(c),7.787*c+16/116); return np.stack((116*f[...,1]-16,500*(f[...,0]-f[...,1]),200*(f[...,1]-f[...,2])),-1)
def rgb(l):
    y=(l[...,0]+16)/116; f=np.stack((y+l[...,1]/500,y,y-l[...,2]/200),-1); c=np.where(f>.206893,f**3,(f-16/116)/7.787)*W@IM.T; c=np.clip(c,0,1); return np.where(c>.0031308,1.055*c**(1/2.4)-.055,12.92*c)

def flat(x,on): m=x[on].mean(); d=x[on].std(); return np.clip((x-m)/max(d,1e-6),-2.6,2.6)

def coat(name):
    """body coordinates (x across, y ahead, z up, 1 = the height), hair direction and distance from the nose, per vertex"""
    s=read(name,tex=False); mask=np.asarray(Image.open(glob.glob(ART+f'{name}/Textures/Resources/Plush/*_mask.png')[0]).convert('RGBA'),np.float32)/255
    S=mask.shape[0]; px=np.clip((np.stack(((1-s.uv[:,1])*S,(s.uv[:,0]%1)*S),1)).astype(int),0,S-1); g=mask[px[:,0],px[:,1]]; v=s.raw; lo,hi=v.min(0),v.max(0); eye=v[g[:,1]>.3].mean(0); ahead=1 if eye[1]>(lo[1]+hi[1])/2 else -1
    T=np.array([1,ahead,-1.]); tall=hi[2]-lo[2]; base=np.array([(lo[0]+hi[0])/2,(lo[1]+hi[1])/2,hi[2]]); p=(v-base)*T/tall; n=un(s.n*T); e=(eye-base)*T/tall
    k=np.round(p*2e4).astype(np.int64); _,inv=np.unique(k,axis=0,return_inverse=True); inv=inv.ravel(); m=inv.max()+1; cnt=np.bincount(inv); q=np.stack([np.bincount(inv,p[:,i])/cnt for i in range(3)],1); nq=un(np.stack([np.bincount(inv,n[:,i]) for i in range(3)],1)); tri=inv[s.tri]
    tri=tri[(tri[:,0]!=tri[:,1])&(tri[:,1]!=tri[:,2])&(tri[:,0]!=tri[:,2])]; E=np.unique(np.sort(np.concatenate((tri[:,[0,1]],tri[:,[1,2]],tri[:,[2,0]])),1),axis=0)
    _,part=connected_components(coo_matrix((np.ones(len(E)),(E[:,0],E[:,1])),shape=(m,m)),directed=False)
    near=cKDTree(q).query(q,k=min(24,m),distance_upper_bound=.05); a=np.repeat(np.arange(m),near[1].shape[1]); b=near[1].ravel(); d=near[0].ravel(); ok=np.isfinite(d)&(b<m); a,b,d=a[ok],b[ok],d[ok]; other=part[a]!=part[b]
    I=np.concatenate((E[:,0],a[other])); J=np.concatenate((E[:,1],b[other])); D=np.concatenate((np.linalg.norm(q[E[:,0]]-q[E[:,1]],axis=1),d[other]*1.4+.002)); G=coo_matrix((np.maximum(D,1e-6),(I,J)),shape=(m,m)).tocsr()
    front=np.where((np.abs(q[:,0]-e[0])<.05)&(q[:,2]<e[2]+.01)&(q[:,2]>e[2]-.16))[0]; nose=front[np.argmax(q[front,1])]; phi=dijkstra(G,directed=False,indices=nose); phi=np.where(np.isfinite(phi),phi,np.nanmax(phi[np.isfinite(phi)]))
    A=coo_matrix((np.ones(len(E)*2),(np.concatenate((E[:,0],E[:,1])),np.concatenate((E[:,1],E[:,0])))),shape=(m,m)).tocsr(); deg=np.maximum(np.asarray(A.sum(1)).ravel(),1)
    for _ in range(6): phi=.5*phi+.5*(A@phi)/deg
    x,y,z=q[tri[:,0]],q[tri[:,1]],q[tri[:,2]]; N=np.cross(y-x,z-x); ar=np.linalg.norm(N,axis=1); N/=np.maximum(ar,1e-12)[:,None]
    gr=(np.cross(N,z-y)*phi[tri[:,0],None]+np.cross(N,x-z)*phi[tri[:,1],None]+np.cross(N,y-x)*phi[tri[:,2],None])       # area weighted
    f=np.zeros((m,3)); [np.add.at(f,tri[:,c],gr) for c in range(3)]; f=un(f-nq*(f*nq).sum(1,keepdims=True))
    for _ in range(10): f=f+.9*(A@f)/deg[:,None]; f=un(f-nq*(f*nq).sum(1,keepdims=True))
    s.p=p; s.n1=n; return s,mask,f[inv],phi[inv],e,nose

@nb.njit(parallel=True,fastmath=True)
def laid(P,N,F,S,SN,SF,SL,SW,SC,SB,rank,start,dims,lo,cell,soft):
    """Every texel asks the locks around it; they lie on one another like roof tiles, the ones nearer to the nose on top."""
    n=len(P); out=np.empty(n,np.float32)
    for i in nb.prange(n):
        val=np.empty(64,np.float64); al=np.empty(64,np.float64); rk=np.empty(64,np.float64); c=0
        ix=int((P[i,0]-lo[0])/cell); iy=int((P[i,1]-lo[1])/cell); iz=int((P[i,2]-lo[2])/cell)
        for x in range(max(0,ix-1),min(dims[0],ix+2)):
            for y in range(max(0,iy-1),min(dims[1],iy+2)):
                for z in range(max(0,iz-1),min(dims[2],iz+2)):
                    o=(x*dims[1]+y)*dims[2]+z
                    for k in range(start[o],start[o+1]):
                        if N[i,0]*SN[k,0]+N[i,1]*SN[k,1]+N[i,2]*SN[k,2]<.35: continue
                        dx=P[i,0]-S[k,0]; dy=P[i,1]-S[k,1]; dz=P[i,2]-S[k,2]; L=SL[k]
                        gx=SF[k,0]+F[i,0]; gy=SF[k,1]+F[i,1]; gz=SF[k,2]+F[i,2]; m=np.sqrt(gx*gx+gy*gy+gz*gz)+1e-9; gx/=m; gy/=m; gz/=m
                        if m<1.0: continue
                        u=dx*gx+dy*gy+dz*gz
                        if u<=0 or u>=L: continue
                        h=dx*SN[k,0]+dy*SN[k,1]+dz*SN[k,2]
                        if abs(h)>.012+.25*L: continue
                        t=u/L; sx=SN[k,1]*gz-SN[k,2]*gy; sy=SN[k,2]*gx-SN[k,0]*gz; sz=SN[k,0]*gy-SN[k,1]*gx; v=dx*sx+dy*sy+dz*sz-SB[k]*np.sin(3.14159*t)*SW[k]
                        if t<.3: w=np.sqrt(t/.3)
                        else: w=1-((t-.3)/.7)**1.7
                        w*=SW[k]; a=(w-abs(v))/soft+.5
                        if a<=0: continue
                        if a>1: a=1.0
                        r=t/.34
                        if r<1: a*=r*r*(3-2*r)
                        q=min(1.0,abs(v)/max(w,1e-6)); e=max(0.0,(q-.45)/.55); e=e*e
                        if c<64: val[c]=SC[k]-1+2*t**.85-.70*e*(1-.5*t)+.25*(1-q)*(1-t); al[c]=a; rk[c]=rank[k]; c+=1
        for a in range(1,c):                                                            # lowest first
            r=rk[a]; v0=val[a]; a0=al[a]; b=a-1
            while b>=0 and rk[b]>r: rk[b+1]=rk[b]; val[b+1]=val[b]; al[b+1]=al[b]; b-=1
            rk[b+1]=r; val[b+1]=v0; al[b+1]=a0
        g=-.7
        for a in range(c): g=g*(1-al[a])+al[a]*val[a]
        out[i]=g
    return out
def locks(s,mask,f,phi,e,length,width,layers,seed,sway,stray,P,N,F,soft):
    """Strokes of this size, thrown over the furry parts of the body"""
    rng=np.random.default_rng(seed); T=s.tri; A=np.linalg.norm(np.cross(s.p[T[:,1]]-s.p[T[:,0]],s.p[T[:,2]]-s.p[T[:,0]]),axis=1)/2; n=int(layers*A.sum()/(length*width*1.25)); t=rng.choice(len(T),n,p=A/A.sum()); r=rng.random((n,2)); flip=r.sum(1)>1; r[flip]=1-r[flip]; b=np.stack((1-r.sum(1),r[:,0],r[:,1]),1)
    mix=lambda x: (x[T[t]]*(b[...,None] if x.ndim>1 else b)).sum(1); uv=mix(s.uv); q=mask.shape[0]; m=mask[np.clip(((1-uv[:,1])*q).astype(int),0,q-1),np.clip(((uv[:,0]%1)*q).astype(int),0,q-1)]
    ok=(m[:,0]>.3)&(m[:,1]<.05); S=mix(s.p)[ok]; SN=un(mix(s.n1))[ok]; SF=mix(f)[ok]; ph=mix(phi)[ok]; SF=un(SF-SN*(SF*SN).sum(1,keepdims=True)); n=len(S); turn=rng.normal(0,stray,n)[:,None]; SF=un(SF*np.cos(turn)+np.cross(SN,SF)*np.sin(turn))
    face=1-fade(np.linalg.norm(S-np.array([e[0],e[1],e[2]-.03]),axis=1),.13,.30); short=(1-.52*face)*(1-.25*(1-fade(S[:,2],.10,.34))); SL=length*short*rng.uniform(.72,1.28,n); SW=width*(1-.35*face)*rng.uniform(.75,1.25,n); SC=rng.normal(0,.26,n); SB=rng.normal(0,sway,n); rank=-ph+rng.normal(0,length*.30,n)
    mid=S+SF*SL[:,None]*.5; cell=length*1.28*.5+width*1.3+.004; lo=np.minimum(mid.min(0),P.min(0))-1e-4; dims=(np.ceil((np.maximum(mid.max(0),P.max(0))-lo)/cell).astype(np.int64)+1); c=((mid-lo)/cell).astype(np.int64); o=(c[:,0]*dims[1]+c[:,1])*dims[2]+c[:,2]; by=np.argsort(o,kind='stable'); start=np.searchsorted(o[by],np.arange(dims.prod()+1))
    return laid(P,N,F,S[by],SN[by],SF[by],SL[by],SW[by],SC[by],SB[by],rank[by],start,dims,lo,cell,soft),n

def toes(s,mask,P,N,name):
    """Paws were smooth like socks. Three toes: two soft creases down the front of every paw, a little light on each toe. Paws are found where the body stands on the ground."""
    v=s.p; q=mask.shape[0]; m=mask[np.clip(((1-s.uv[:,1])*q).astype(int),0,q-1),np.clip(((s.uv[:,0]%1)*q).astype(int),0,q-1)]; low=(v[:,2]<.045)&(m[:,0]>.3)&(m[:,1]<.05); d=np.zeros(len(P),np.float32); found=[]
    k=np.unique(np.round(v[low],4),axis=0)
    if len(k)>8:
        pair=cKDTree(k[:,:2]).query_pairs(.030,output_type='ndarray'); _,part=connected_components(coo_matrix((np.ones(len(pair)),(pair[:,0],pair[:,1])),shape=(len(k),len(k))),directed=False)      # what stands together is one paw
        found=[k[part==i] for i in range(part.max()+1)]
    out=[]
    for k in found:
        if len(k)<6: continue
        x0,x1=np.percentile(k[:,0],[2,98]); y0,y1=np.percentile(k[:,1],[2,99]); w=x1-x0; depth=y1-y0
        if w<.03 or w>.32 or depth<.03: continue
        cx=(x0+x1)/2; top=min(.115,.62*w+.018); here=(np.abs(P[:,0]-cx)<w*.62)&(P[:,1]>y0)&(P[:,1]<y1+.03)&(P[:,2]<top*1.3); x=(P[here,0]-cx)/w; y=(P[here,1]-y0)/depth; z=P[here,2]/top; front=fade(y,.50,.74)*fade(N[here,1]+.55*np.maximum(N[here,2],0),.05,.45)
        fall=(1-fade(z,.52,.98))*front; g=np.zeros(here.sum(),np.float32)
        for c in (-.185,.185):
            u=np.abs(x-c*(1+.10*(1-z))); wide=.030*(1-.45*np.clip(z,0,1)); g-=15*np.exp(-(u/wide)**2)*fall+4.5*np.exp(-(u/(3.2*wide))**2)*fall
        for c in (-.37,0,.37): g+=3.2*np.exp(-((x-c)/.10)**2-((z-.52)/.28)**2)*front
        d[here]+=g; out.append((round(float(cx),3),round(float(w),3),round(float(top),3)))
    print('  paws',out); return d

def groom(name,size=2048,strong=1.0):
    t0=time.time(); s,mask,f,phi,e,_=coat(name); hair,lock,tuft,step,gloss=LOOK[name.replace('_evo','')]
    at=np.concatenate((s.p,f,s.n1),1).astype(np.float64); out=np.zeros((size,size,9),np.float32); own=np.full((size,size),-1,np.int64); bake(np.stack((s.uv[:,0]%1,s.uv[:,1]),1).astype(np.float64),s.tri.astype(np.int64),at,size,out,own); on=own>=0
    big=lambda c: np.asarray(Image.fromarray((mask[...,c]*255).astype(np.uint8)).resize((size,size),Image.BILINEAR),np.float32)/255
    pile,iris=big(0),big(1); P=out[on][:,:3].astype(np.float64); F=un(out[on][:,3:6]).astype(np.float64); N=un(out[on][:,6:9]).astype(np.float64); w=fade(pile[on],.12,.45)*(1-fade(iris[on],.02,.08)); fur=w>.4
    d=np.linalg.norm(P-np.array([e[0],e[1],e[2]-.03]),axis=1); face=1-fade(d,.13,.30); T=s.tri; area=np.linalg.norm(np.cross(s.p[T[:,1]]-s.p[T[:,0]],s.p[T[:,2]]-s.p[T[:,0]]),axis=1).sum()/2; px=np.sqrt(area/on.sum())      # one texel, in body heights
    big_,n1=locks(s,mask,f,phi,e,step*1.25,step*.21,3.2,11,.30,.16,P,N,F,px*1.6); mid,n2=locks(s,mask,f,phi,e,step*.85,step*.085,2.8,12,.45,.13,P,N,F,px*1.4); fine,n3=locks(s,mask,f,phi,e,step*.62,max(step*.030,px*1.15),2.2,13,.6,.10,P,N,F,px*1.2)
    big_,mid,fine=flat(big_,fur),flat(mid,fur),flat(fine,fur)
    dL=strong*w*((tuft*(1-.62*face))*big_*.62+(lock*(1-.45*face))*mid*.58+(hair*(1-.40*face))*fine*.55)
    if 'shark' not in name: dL=dL+toes(s,mask,P,N,name)*w
    print(name,'texels',on.sum(),'texel %.4f'%px,'strokes',n1,n2,n3,'dL std',dL[fur].std().round(2),'%.0f s'%(time.time()-t0)); full=np.zeros((size,size),np.float32); full[on]=dL
    if (~on).any(): dist,(iy,ix)=distance_transform_edt(~on,return_indices=True); far=(~on)&(dist<10); full[far]=full[iy[far],ix[far]]
    return s,full,pile
def apply(tex,dL):
    L=lab(tex); l=L[...,0]; room=np.clip((99-l)/9,.25,1); pale=fade(l,74,90)*(1-fade(np.hypot(L[...,1],L[...,2]),24,40)); d=np.where(dL>0,dL*room,dL*(1-.66*pale)); k=d/22*(1-.85*pale)      # white fur keeps clean: its shade is a breath, not a brown line
    L[...,0]=l+d; L[...,1]*=1-.55*k; L[...,2]*=1-.42*k
    return np.clip(rgb(L),0,1).astype(np.float32)
def views(s,tex,yaws=(205,110),size=820,near=None):
    from puppet import raster
    ims=[]
    for yaw in yaws:
        a=np.radians(yaw); e=np.radians(8); fwd=np.array([np.sin(a)*np.cos(e),np.cos(a)*np.cos(e),np.sin(e)]); right=np.array([np.cos(a),-np.sin(a),0]); up=np.cross(right,fwd); up*=np.sign(up[2]); q=s.p-np.array([0,0,.5]); span=max(1.06,1.12*np.ptp(q@right)); k=size/span; m=((q@right).max()+(q@right).min())/2
        if near: k*=near[2]; m=near[0]; q=q-up*near[1]
        X=np.stack((size/2+((q@right)-m)*k,size/2-(q@up)*k),1); L=un(fwd*.55+np.array([0,0,.75])+right*-.45); T=s.tri; ar=(X[T[:,1],0]-X[T[:,0],0])*(X[T[:,2],1]-X[T[:,0],1])-(X[T[:,2],0]-X[T[:,0],0])*(X[T[:,1],1]-X[T[:,0],1])
        for tri in (T,T[:,[0,2,1]]):
            img=raster(X.astype(np.float64),(q@fwd).astype(np.float64),tri.astype(np.int32),np.stack((s.uv[tri][...,0]%1,s.uv[tri][...,1]),-1).astype(np.float64),s.n1.astype(np.float64),tex.astype(np.float32),L,size,size)
            if np.abs(np.asarray(img)-np.asarray(img)[0,0]).max(-1).mean()>.02: break
        ims.append(Image.fromarray((np.clip(img,0,1)*255).astype(np.uint8)))
    return ims
def files(name):
    t=ART+name+'/Textures/'; return [f.replace('\\','/') for f in sorted(glob.glob(t+'*.jpg')+glob.glob(t+'*.png')+glob.glob(t+'Resources/PetEyes/*.jpg'))]
if __name__=='__main__':
    from stage import sheet
    to=sys.argv.pop(sys.argv.index('--to')+1) if '--to' in sys.argv else None; names=[a for a in sys.argv[1:] if not a.startswith('--')]; ims=[]; tags=[]
    for n in names:
        s,dL,pile=groom(n)
        for f in files(n) if '--write' in sys.argv else [x for x in files(n) if 'closed' not in x and 'PetEyes' not in x][:1]:
            keep=KEEP+f[len(ART):]; src=keep if os.path.exists(keep) else f; im=Image.open(src).convert('RGB'); tex=np.asarray(im,np.float32)/255; g=dL if im.width==dL.shape[0] else np.asarray(Image.fromarray(dL).resize(im.size,Image.BILINEAR))
            new=apply(tex,g)
            if '--write' in sys.argv:
                if not os.path.exists(keep): os.makedirs(os.path.dirname(keep),exist_ok=True); shutil.copy2(f,keep)
                if to: f=to+f[len(ART):]; os.makedirs(os.path.dirname(f),exist_ok=True)
                Image.fromarray((new*255+.5).astype(np.uint8)).save(f,**({'quality':95,'subsampling':0} if f.endswith('.jpg') else {})); print('  written',f[len(to or ART):])
            elif '--near' in sys.argv: ims+=views(s,tex,(205,),1000,(0,-.12,2.2))+views(s,new,(205,),1000,(0,-.12,2.2)); tags+=[f'{n} now',f'{n} combed']
            else: ims+=views(s,tex)+views(s,new); tags+=[f'{n} now']*2+[f'{n} combed']*2
    if ims: print(sheet(ims,2 if '--near' in sys.argv else 4,tags,'groom_'+names[0]+'.jpg'))
