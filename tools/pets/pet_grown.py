"""The grown pets' horns, tails, leaves, capes and hats, made again.

tools/blender/qwv_pet.py swept them from four to seven rings and coloured them from swatches of 14 to 56 texels: close by they are planks with mosaic paint. This
tool keeps the body, the bones and the outline and makes every sewn-on part anew, from the rings that stand in the FBX (all later fitting is in them):
smooth lofts, bundles of combed locks, leaf blades with a fold, cloth with folds, ice. Their paint gets a strip of its own: the atlases grow from 2048x2048 to
2048x2560, the old square keeps its texels (v' = .8 v + .2).

    python -B tools/blender/pet_grown.py P00_fox_evo [...]            pictures only (grown_<name>.jpg)
    python -B tools/blender/pet_grown.py --write P00_fox_evo [...]    writes FBX and textures; the originals are kept in KEEP and every run starts from them
The bounding box of the mesh stays as it is: the import (LingmuFurBake) and the eye paint measure from it.
"""
import sys, os, glob, shutil, time, pickle
sys.path[:0]=['D:/ClaudeTools/r33/evo','D:/ClaudeTools/r33/arms',os.path.dirname(os.path.abspath(__file__))]
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.interpolate import CubicSpline, PchipInterpolator
ART='D:/Codex/lingmu-survival/unity/Assets/Art/Characters/'; KEEP='D:/ClaudeTools/r33/bak/grown/'; CACHE='D:/ClaudeTools/r33/evo/cache/'
un=lambda a: a/np.maximum(np.linalg.norm(a,axis=-1,keepdims=True),1e-12)
ease=lambda t: t*t*(3-2*t)
ramp=lambda x,a,b: ease(np.clip((x-a)/(b-a),0,1))
X,Y,Z=np.eye(3)
def hexa(h): return np.array([int(h[i:i+2],16) for i in (0,2,4)],float)/255
def grad(stops,t):
    k=np.array([a for a,_ in stops]); c=np.array([hexa(h) for _,h in stops]); return np.stack([np.interp(t,k,c[:,i]) for i in range(3)],-1)

# ---------------------------------------------------------------- the paint strip
class Strip:
    """512 rows under the old atlas. t runs from the bottom of a tile (root, shoulder) to its top (tip, hem), u across."""
    def __init__(s): s.img=np.ones((512,2048,3),np.float32)*.5; s.pile=np.zeros((512,2048),np.float32); s.metal=np.zeros((512,2048),np.float32); s.glow=np.zeros((512,2048),np.float32); s.at={}; s.x=0; s.y=0; s.row=0
    old=None
    def tile(s,name,w,h,paint,pile=.37,metal=0,glow=None):
        if s.x+w>2048: s.x=0; s.y+=s.row; s.row=0
        assert s.y+h<=512,(name,'no room'); t=1-(np.arange(h)+.5)/h; u=(np.arange(w)+.5)/w; U,T=np.meshgrid(u,t); q=(slice(s.y,s.y+h),slice(s.x,s.x+w)); c=np.clip(paint(U,T,w,h),0,1).astype(np.float32) if Strip.old is None else Strip.old[q]; s.img[q]=c; s.pile[q]=pile(U,T) if callable(pile) else pile; s.metal[q]=metal; s.glow[q]=0 if glow is None else (glow(U,T) if callable(glow) else glow)
        s.at[name]=(s.x,s.y,w,h); s.row=max(s.row,h); s.x+=w; return name
    def uv(s,name,u,t,pad=7):
        x,y,w,h=s.at[name]; u=np.clip(u,0,1); t=np.clip(t,0,1); return np.stack(((x+pad+u*(w-2*pad))/2048, 1-(2048+y+h-pad-t*(h-2*pad))/2560),-1)
def strokes(w,h,length,width,layers,seed,stray=.10,sway=.5):
    """painted locks running up the tile; the left edge meets the right one"""
    from pet_groom import laid,flat
    a=w/h; rng=np.random.default_rng(seed); n=int(layers*a/(length*width*1.25)); S=np.stack((rng.random(n)*a,rng.random(n)*(1+length)-length*.8,np.zeros(n)),1); t=rng.normal(0,stray,n); F=np.stack((np.sin(t),np.cos(t),t*0),1); L=length*rng.uniform(.7,1.3,n); Wd=width*rng.uniform(.75,1.25,n); C=rng.normal(0,.28,n); B=rng.normal(0,sway,n); R=-S[:,1]+rng.normal(0,length*.3,n)
    three=lambda v,shift=False: np.concatenate([v+(np.array([k*a,0,0]) if shift else 0) for k in (-1,0,1)]); S=three(S,True); F,L,Wd,C,B,R=map(three,(F,L,Wd,C,B,R)); ok=(S[:,0]>-.2)&(S[:,0]<a+.2); S,F,L,Wd,C,B,R=[v[ok] for v in (S,F,L,Wd,C,B,R)]; SN=np.tile(Z,(len(S),1))
    y,x=np.mgrid[0:h,0:w]; P=np.stack(((x+.5)/h,1-(y+.5)/h,x*0.),-1).reshape(-1,3).astype(float); N=np.tile(Z,(len(P),1)); FF=np.tile(Y,(len(P),1))
    mid=S+F*L[:,None]*.5; cell=length*.7+width*1.4+.004; lo=np.minimum(mid.min(0),P.min(0))-1e-4; dims=(np.ceil((np.maximum(mid.max(0),P.max(0))-lo)/cell).astype(np.int64)+1); c=((mid-lo)/cell).astype(np.int64); o=(c[:,0]*dims[1]+c[:,1])*dims[2]+c[:,2]; by=np.argsort(o,kind='stable'); start=np.searchsorted(o[by],np.arange(dims.prod()+1))
    return flat(laid(P,N,FF,S[by],SN[by],F[by],L[by],Wd[by],C[by],B[by],R[by],start,dims,lo,cell,1.5/h),np.ones(len(P),bool)).reshape(h,w)
def shade(c,d):
    from pet_groom import lab,rgb
    L=lab(c.astype(np.float32)); k=d/22; L[...,0]=np.clip(L[...,0]+d,0,99); L[...,1]*=1-.5*k; L[...,2]*=1-.4*k; return np.clip(rgb(L),0,1)
def fur(stops,tuft=5.2,lock=3.4,hair=2.2,seed=1,size=.16):
    def paint(U,T,w,h):
        big=strokes(w,h,size,size*.17,3.2,seed); mid=strokes(w,h,size*.62,size*.075,2.8,seed+1); fine=strokes(w,h,size*.45,size*.030,2.2,seed+2)
        return shade(grad(stops,np.clip(T+.030*big+.015*mid,0,1)),tuft*.62*big+lock*.58*mid+hair*.5*fine)
    return paint
def leafy(stops,rib,vein=.13,seed=1):
    def paint(U,T,w,h):
        s=2*U-1; a=np.abs(s); c=grad(stops,np.clip(T-.10*a,0,1)); d=np.where(s>0,2.2,-1.6)*ramp(a,.02,.2); k=(T-.62*a)/vein; f=np.abs(k-np.round(k))*vein; d+=4.8*np.exp(-(f/.006)**2)*ramp(a,.03,.12)*(1-ramp(a,.72,.95)); d-=2.6*np.exp(-((k-np.floor(k)-.80)/.16)**2)*ramp(a,.05,.25); d+=1.8*strokes(w,h,.10,.012,2.4,seed); c=shade(c,d); m=np.exp(-(a/(.030*(1.15-T)+.006))**2)[...,None]; c=c*(1-.8*m)+hexa(rib)*.8*m; return shade(c,5*ramp(a,.86,1.0))
    return paint
def cloth(stops,trim=None,motif=(),stitch=None,band=(.885,.945),ribs=0,seed=1,aspect=1.):
    """t = 0 at the shoulder, 1 at the hem; aspect = width / height of the cloth it lies on, so that a star stays a star (Make.ratio)"""
    def paint(U,T,w,h):
        c=grad(stops,T); d=1.6*np.sin(2*np.pi*(U*ribs+.12*np.sin(5*T)))*T if ribs else 0*T; d=d+.9*strokes(w,h,.09,.014,2.2,seed); c=shade(c,d); k=4; im=Image.fromarray((np.clip(c,0,1)*255).astype(np.uint8)).resize((w*k,h*k),Image.BICUBIC); rgb8=lambda s: 255; full=im
        for x,t,r,kind,col in motif:
            gx,gy,r=x*w*k,(1-t)*h*k,r*h*k; box=int(r*1.25)+3; card=Image.new("L",(2*box,2*box)); q=ImageDraw.Draw(card); X0=Y0=box
            for dx in (0,):
                if kind=='star': q.polygon([(X0+dx+r*(1 if i%2==0 else .46)*np.sin(i*np.pi/5),Y0-r*(1 if i%2==0 else .46)*np.cos(i*np.pi/5)) for i in range(10)],fill=rgb8(col))
                elif kind=='dot': q.ellipse([X0+dx-r,Y0-r,X0+dx+r,Y0+r],fill=rgb8(col))
                elif kind=='flake':
                    for i in range(6):
                        a=i*np.pi/3; e=(X0+dx+r*np.sin(a),Y0-r*np.cos(a)); q.line([(X0+dx,Y0),e],fill=rgb8(col),width=max(2,int(r*.16)))
                        for g in (-.5,.5): m=(X0+dx+.58*r*np.sin(a),Y0-.58*r*np.cos(a)); q.line([m,(m[0]+.34*r*np.sin(a+g*1.6),m[1]-.34*r*np.cos(a+g*1.6))],fill=rgb8(col),width=max(2,int(r*.12)))
                elif kind=='leaf':
                    for g in (-1,1): q.ellipse([X0+dx+(g*.62-.42)*r,Y0-r*.30,X0+dx+(g*.62+.42)*r,Y0+r*.30],fill=rgb8(col))
                    q.ellipse([X0+dx-r*.28,Y0-r*1.0,X0+dx+r*.28,Y0-r*.1],fill=rgb8(col))
                elif kind=='wave': q.line([(X0+dx+r*(i/8-1),Y0-r*.32*np.sin(i*np.pi/4)) for i in range(17)],fill=rgb8(col),width=max(3,int(r*.24)),joint='curve')
            wide=max(2,int(round(2*box/aspect*h/w))) if aspect!=1 else 2*box; card=card.resize((wide,2*box),Image.LANCZOS)
            for dx in (-w*k,0,w*k): full.paste(Image.new('RGB',card.size,tuple(int(v*255) for v in hexa(col))),(int(gx+dx-wide/2),int(gy-box)),card)
        c=np.asarray(im.resize((w,h),Image.LANCZOS),float)/255
        if trim: m=(ramp(T,band[0]-.008,band[0]+.004)*(1-ramp(T,band[1]-.004,band[1]+.008)))[...,None]; c=c*(1-m)+shade(np.broadcast_to(hexa(trim),c.shape).copy(),2.2*np.sin(2*np.pi*U*46))*m
        if stitch: g=np.exp(-((T-band[0]+.055)/.0055)**2)*ramp(np.sin(2*np.pi*U*34),-.1,.25); c=c*(1-.75*g[...,None])+hexa(stitch)*.75*g[...,None]
        return c
    return paint
def checks(a,b,n=(8,5),stitch=None,seed=1):
    ca,cb=hexa(a),hexa(b)
    def paint(U,T,w,h):
        sq=lambda x: ramp(np.sin(2*np.pi*x),-.12,.12); m=.5*(sq(U*n[0])+sq(T*n[1]))[...,None]; c=ca*(1-m)+cb*m; line=(np.exp(-((((U*n[0])%1)-.25)/.035)**2)+np.exp(-((((T*n[1])%1)-.25)/.035)**2))[...,None]*.30; c=c*(1-line)+hexa('FFF4DC')*line; return shade(c,1.2*strokes(w,h,.08,.012,2.2,seed))
    return paint
def ice(stops,seed=1,cells=11):
    def paint(U,T,w,h):
        rng=np.random.default_rng(seed); p=rng.random((cells,2)); g=rng.normal(0,1,cells); a=w/h; q=np.stack([np.stack((U*a+dx,T),-1) for dx in (0,)],0)[0]; P=np.concatenate([p*[a,1]+[k*a,0] for k in (-1,0,1)]); G=np.tile(g,3); d=np.linalg.norm(q[...,None,:]-P,axis=-1)*np.array([1.]); o=np.argsort(d,-1)[...,:2]; d1=np.take_along_axis(d,o[...,:1],-1)[...,0]; d2=np.take_along_axis(d,o[...,1:2],-1)[...,0]; c=grad(stops,T); return shade(c,3.0*np.tanh(G[o[...,0]])+6*np.exp(-((d2-d1)/.012)**2)+3*ramp(T,.7,1))
    return paint
def metal(dark,mid,light,seed=1):
    def paint(U,T,w,h): v=.5+.5*np.sin(2*np.pi*(U-.05)); c=grad([(0,dark),(.45,mid),(.85,light),(1,light)],np.clip(.18+.62*v+.20*T,0,1)); return shade(c,.7*strokes(w,h,.2,.02,2,seed))
    return paint
def plain(stops,seed=1,amount=1.2):
    def paint(U,T,w,h): return shade(grad(stops,T),amount*strokes(w,h,.12,.018,2.4,seed))
    return paint
def paper(U,T,w,h):
    c=grad([(0,'F1D08A'),(.22,'FFEFC4'),(.55,'FFF9E4'),(.82,'FFE9B4'),(1,'EFC87C')],T); return shade(c,-3.2*np.abs(np.sin(np.pi*U*6))**8+.8*strokes(w,h,.2,.012,2,5))

# ---------------------------------------------------------------- the parts
class Make:
    def __init__(s,name):
        from parts import Grown
        s.name=name; f=CACHE+name+'.pkl'
        if not os.path.exists(f): g=Grown(name); pickle.dump((g.v,g.t,g.uv,g.col[g.colix],g.w,g.base,g.baset,g.parts),open(f,'wb'))
        s.v,s.t,s.uv,s.col,w,s.base,s.baset,s.parts=pickle.load(open(f,'rb')); s.names=list(w); s.W=np.zeros((len(s.v),len(s.names)))
        for i,n in enumerate(s.names): s.W[w[n][0],i]=w[n][1]
        s.tall=np.ptp(s.v[:,2]); a,b,c=s.v[s.t[:s.baset]].transpose(1,0,2); s.turn=np.sign((a*np.cross(b,c)).sum()); s.P=[]; s.U=[]; s.K=[]; s.R=[]; s.T=[]; s.n=0; s.strip=Strip(); s.done=set(); s.tag=-1; s.who=[]; s.ahead=1 if s.v[:s.base,1].max()>-s.v[:s.base,1].min() or 'shadecat' in name or 'fox' in name or 'pup' in name or 'acorn' in name else -1
    def rings(s,k): s.tag=k; kind,a,b,S,R,i,j=s.parts[k]; return s.v[a:b].reshape(R,S,3),s.W[a:b].reshape(R,S,-1)
    def put(s,grid,uv,wt,relief=None):
        """a closed skin: grid (R, S, 3) with the seam still open, uv (R, S+1, 2), wt (R, bones) or (R, S+1, bones)"""
        R,S=grid.shape[:2]; g=np.concatenate((grid,grid[:,:1]),1); o=s.n+np.arange(R*(S+1)).reshape(R,S+1); a,b,c,d=o[:-1,:-1],o[:-1,1:],o[1:,1:],o[1:,:-1]; T=np.concatenate((np.stack((a,b,c),-1).reshape(-1,3),np.stack((a,c,d),-1).reshape(-1,3))); P=g.reshape(-1,3); p=P[T-s.n]; keep=np.linalg.norm(np.cross(p[:,1]-p[:,0],p[:,2]-p[:,0]),axis=1)>1e-10; T,p=T[keep],p[keep]; q=p-P.mean(0)
        if (q[:,0]*np.cross(q[:,1],q[:,2])).sum()*s.turn<0: T=T[:,::-1]
        wt=np.repeat(wt[:,None],S+1,1) if wt.ndim==2 else wt; s.P.append(P); s.U.append(uv.reshape(-1,2)); s.K.append(wt.reshape(-1,wt.shape[-1])); r=np.zeros((R,S+1,2)) if relief is None else np.concatenate((relief,relief[:,:1]),1); s.R.append(r.reshape(-1,2)); s.T.append(T); s.n+=len(P); s.who.append((s.tag,len(T)))
    def keep(s,k,tile=None,**kw):
        """as it was (small gems and stars), in new paint"""
        kind,a,b,S,R,i,j=s.parts[k]; t=s.t[i:j]; uv=s.uv[i:j]; lo,hi=uv.reshape(-1,2).min(0),uv.reshape(-1,2).max(0); q=(uv-lo)/np.maximum(hi-lo,1e-9); U=s.strip.uv(tile,q[...,0],q[...,1]) if tile else uv*[1,.8]+[0,.2]
        s.P.append(s.v[t].reshape(-1,3)); s.U.append(U.reshape(-1,2)); s.K.append(s.W[t].reshape(-1,s.W.shape[1])); s.R.append(np.zeros((len(t)*3,2))); s.T.append(s.n+np.arange(len(t)*3).reshape(-1,3)); s.n+=len(t)*3; s.done.add(k); s.who.append((k,len(t)))
    def smooth(s,k,tile,fine=1.0,sides=None,rows=None,t0=0,t1=1,fat=1.0,flip=False,puff=False,cut=False):
        """the same part, lofted through its rings"""
        g,w=s.rings(k); w=w.mean(1); R,S=g.shape[:2]; c=g.mean(1); off=(g-c[:,None])*fat; r=np.linalg.norm(off,axis=2).max(1); big=r.max(); step=np.linalg.norm(np.diff(c,axis=0),axis=1); L=max(step.sum(),1e-6); q=np.r_[0,np.cumsum(np.maximum(step,L*.02))]; q/=q[-1]; h=s.tall
        sides=sides or int(np.clip(np.ceil(2*np.pi*big/(.020*h)*fine),max(6,min(S,8)),18)); rows=rows or int(np.clip(np.ceil((L+big*.6)/(.026*h)*fine),4 if R>2 else 3,22)); x=np.linspace(0,1,rows); C=CubicSpline(q,c)(x) if R>3 else np.stack([np.interp(x,q,c[:,i]) for i in range(3)],1)
        O=(PchipInterpolator(q,off,axis=0)(x) if R>2 else (off[0]*(1-x)[:,None,None]+off[-1]*x[:,None,None])); th=np.linspace(0,1,S+1); O=CubicSpline(th,np.concatenate((O,O[:,:1]),1),axis=1,bc_type='periodic')(np.linspace(0,1,sides,endpoint=False)); wt=np.stack([np.interp(x,q,w[:,i]) for i in range(w.shape[1])],1); T=un(np.gradient(C,axis=0) if rows>2 else np.repeat((c[-1]-c[0])[None],rows,0)); re=np.linalg.norm(O,axis=2).max(1); G=[]; V=[]; K=[]; v=x*.92+.04
        def end(i,sign):
            tip=re[i]<.40*big; e=[(0,.10)] if puff else [(.62,.55),(0,.95)] if tip else [(.86,.16),(.56,.34),(0,.42)]; return [(C[i]+sign*T[i]*re[i]*d+O[i]*m,wt[i],v[i]+sign*.04*(j+1)/len(e)) for j,(m,d) in enumerate(e)]
        seq=end(0,-1)[::-1]+[(C[i]+O[i],wt[i],v[i]) for i in range(rows)]+end(rows-1,1); grid=np.stack([a for a,_,_ in seq]); K=np.stack([b for _,b,_ in seq]); vv=np.array([d for *_,d in seq]); u=np.linspace(0,1,sides+1); u=s.window(tile,1-np.abs(2*u-1),np.pi*big,L+big*.6,t1-t0) if cut else u; t=t0+(t1-t0)*((1-vv) if flip else vv); s.put(grid,s.strip.uv(tile,np.broadcast_to(u,(len(vv),sides+1)),np.repeat(t[:,None],sides+1,1)),K); s.done.add(k)
    def spine(s,k,n=33):
        """a part as a path: centre, half width, the wide and the thin direction, weights (functions of 0..1 along it)"""
        g,w=s.rings(k); w=w.mean(1); c=g.mean(1); off=g-c[:,None]; q=np.r_[0,np.cumsum(np.linalg.norm(np.diff(c,axis=0),axis=1))]; L=q[-1]; q/=L; C=CubicSpline(q,c); r=PchipInterpolator(q,np.linalg.norm(off,axis=2).max(1)); a=[]; old=None
        for o in off[:-1]:
            e=np.linalg.svd(o-o.mean(0),full_matrices=False)[2][0]; old=e if old is None or e@old>=0 else -e; a.append(old)
        a.append(a[-1]); A=PchipInterpolator(q,np.array(a)); W=lambda t: np.stack([np.interp(t,q,w[:,i]) for i in range(w.shape[1])],-1); T=C.derivative(); return C,r,(lambda t: un(A(t)-un(T(t))*(A(t)*un(T(t))).sum(-1,keepdims=True))),(lambda t: un(T(t))),W,L
    def window(s,tile,u,wide,long,part):
        """a cut from the tile as wide as the skin is, so that painted hairs keep their shape; every lock takes another one"""
        x,y,w,h=s.strip.at[tile]; span=min(1.,wide/long*max(part,.2)*h/w); s.cut=(getattr(s,'cut',0)+.618)%1; return s.cut*(1-span)+u*span
    def lock(s,path,width,tile,wt,t0=0.,t1=1.,depth=.62,crest=None,rows=11,sides=9,belly=.30,root=.55,sharp=.9,part=0):
        """one combed lock: full a third of the way up, a ridge on its outer side, a point at the end. wt(t) = weights"""
        path=np.array(path,float); q=np.r_[0,np.cumsum(np.linalg.norm(np.diff(path,axis=0),axis=1))]; q/=q[-1]; f=CubicSpline(q,path,bc_type='natural'); x=1-(1-np.linspace(0,1,rows))**1.25; C=f(x); T=un(f(x,1)); n=un((crest if crest is not None else Z)-T[0]*((crest if crest is not None else Z)@T[0])); N=[n]
        for i in range(1,rows): n=un(n-T[i]*(n@T[i])); N.append(n)
        N=np.array(N); A=np.cross(T,N); w=np.where(x<belly,root+(1-root)*np.sin(np.pi/2*x/belly),np.maximum(0,1-(np.maximum(x-belly,0)/(1-belly))**1.75)**sharp)*width; sides+=sides%2; th=np.arange(sides)/sides*2*np.pi+np.pi/2; ca,sa=np.cos(th),np.sin(th); up=np.where(sa>0,sa+.26*np.maximum(sa,0)**5,sa*.62); G=C[:,None]+A[:,None]*(ca[None,:,None]*w[:,None,None])+N[:,None]*(up[None,:,None]*w[:,None,None]*depth); uu=s.window(tile,1-np.abs(2*np.linspace(0,1,sides+1)-1),2.4*width*(1+depth)*.62,np.linalg.norm(np.diff(path,axis=0),axis=1).sum(),t1-t0); G=np.concatenate(((C[0]-T[0]*w[0]*.35)[None,None].repeat(sides,1),G)); v=np.r_[0,x]; K=np.asarray(wt(v)); rel=np.zeros((rows+1,sides,2)); rel[...,1]=(.50*(1-ramp(v,.0,.40)))[:,None]; rel[...,0]=(.10*ramp(v,.45,.95))[:,None]*np.maximum(sa,0)[None]
        s.put(G,s.strip.uv(tile,np.broadcast_to(uu,(rows+1,sides+1)),np.repeat((t0+(t1-t0)*v)[:,None],sides+1,1)),K,rel)
    def bundle(s,k,tile,n=8,width=.62,side=.46,reach=(.62,.40),out=1.0,t=(0.,.55,1.),lift=.10,seed=0,first=.06,last=.74,curl=.55,tipward=None,rows=(15,10),sides=(10,8),turn=2.399,arc=None):
        """a lock along the old path and smaller ones leaving it all the way up, like the flames of the young fox's tail"""
        C,r,A,T,W,L=s.spine(k); rng=np.random.default_rng(seed); q=np.linspace(0,1,7); d=T(1.)*L*.05; s.lock([*C(q[:-1]),C(1.)+d],width*r(.35),tile,W,t[0],t[2],.72,A(.0)*0+np.cross(A(0.),T(0.)),rows[0],sides[0],.34,.62); s.done.add(k)
        for i in range(n):
            a=first+(last-first)*i/max(n-1,1); phi=i*turn+rng.normal(0,.12) if arc is None else arc[i%len(arc)]+rng.normal(0,.10); ax=A(a); bx=np.cross(ax,T(a)); R=np.cos(phi)*ax+np.sin(phi)*bx; l=L*(reach[0]+(reach[1]-reach[0])*(i/max(n-1,1)))*rng.uniform(.88,1.12); w=float(r(a)); tn=T(a); up=(tipward if tipward is not None else Z)*lift*l; hook=curl*rng.uniform(.6,1.2)
            p0=C(a)-tn*.10*l+R*w*.20; p1=C(a)+tn*.26*l+R*w*.72*out; p2=C(a)+tn*.62*l+R*w*1.05*out+up*.6; p3=C(a)+tn*.90*l+R*w*(1.05-hook*.35)*out+up*1.2; p4=C(a)+tn*1.06*l+R*w*(1.02-hook)*out+up*1.7
            c0=t[0]+(t[1]-t[0])*a; s.lock([p0,p1,p2,p3,p4],side*w*rng.uniform(.9,1.12)+.004*s.tall,tile,(lambda v,a=a,l=l: W(np.clip(a+v*l/L*.8,0,1))),c0,min(1.,t[2]-.10*(1-a)*rng.random()),.60,R,rows[1],sides[1])
    def blade(s,k,tile,fat=1.0,fold=.16,thick=.10,rows=10,cols=4,wave=.05,tip=.12,seed=0,t=(0,1),shape=.62):
        """a leaf: pointed, folded along its rib, with a soft wave in the edge"""
        C,r,A,T,W,L=s.spine(k); x=1-(1-np.linspace(0,1,rows))**1.15; big=r(np.linspace(0,1,30)).max()*fat; ext=np.r_[x[:-1],1.]; c=C(ext); c[-1]+=T(1.)*L*tip*.5; tn=T(ext); a=A(ext); n=un(np.cross(a,tn)); mid=s.v[:s.base].mean(0); n=n*np.sign(((c-mid)*n).sum()) if abs(((c-mid)*n).sum())>1e-9 else n; w=big*np.maximum(np.sin(np.pi*np.clip(x,0,1)**shape),0)**.80*(1-.15*x); w[0]=big*.16; w[-1]=0; e=np.linspace(-1,1,2*cols+1); wv=wave*big*np.sin(2*np.pi*(1.7*x)+seed)[:,None]
        def face(sg): return c[:,None]+a[:,None]*(w[:,None]*e)[...,None]+n[:,None]*((fold*w[:,None]*np.abs(e)*1.0+wv*np.abs(e)**2+sg*thick*w[:,None]*(1-e**2)*.5+sg*.0016*s.tall)[...,None])
        f,b=face(1),face(-1)[:,::-1]; G=np.concatenate((f,b),1); m=2*cols+1; u=np.r_[(e+1)/2,((e+1)/2)[::-1],(e[0]+1)/2]; rel=np.zeros(G.shape[:2]+(2,)); rel[...,1]=(.45*(1-ramp(x,0,.45)))[:,None]; s.put(G,s.strip.uv(tile,np.broadcast_to(u,(rows,2*m+1)),np.repeat((t[0]+(t[1]-t[0])*x)[:,None],2*m+1,1)),W(np.clip(x,0,1)),rel); s.done.add(k)
    def cape(s,k,tile,hem=None,folds=7,deep=.020,cols=48,rows=8,thick=.0035,roll=.0085,longer=0.,flare=.0,seed=0,edge=True):
        """k = the cloth, k+1 its hem cord, k+2 and k+3 the cords of the two sides"""
        s.tag=k; kind,a0,b0,S,R,i,j=s.parts[k]; g=s.v[a0:b0].reshape(R,6,3); w=s.W[a0:b0].reshape(R,6,-1); top,mid,bot=(g[:,0]+g[:,5])/2,(g[:,1]+g[:,4])/2,(g[:,2]+g[:,3])/2; q=np.linspace(0,1,R); x=np.linspace(0,1,cols+1); f=[CubicSpline(q,p)(x) for p in (top,mid,bot)]; h=np.linspace(0,1,rows+1); d1=np.linalg.norm(f[1]-f[0],axis=1).mean(); d2=np.linalg.norm(f[2]-f[1],axis=1).mean(); m=d1/(d1+d2); G=CubicSpline([0,m,1],np.stack(f),axis=0)(h)                                  # rows, cols+1
        wt=[np.stack([np.interp(x,q,w[:,c,b]) for b in range(w.shape[2])],1) for c in (0,1,2)]; Wt=PchipInterpolator([0,m,1],np.stack(wt),axis=0)(h); Wt=np.maximum(Wt,0); Wt/=Wt.sum(-1,keepdims=True)
        n=un(np.cross(np.gradient(G,axis=1),np.gradient(G,axis=0))); mid=s.v[:s.base].mean(0); n*=np.sign(((G-mid)*n).sum()); rng=np.random.default_rng(seed); ph=rng.uniform(0,2*np.pi,3); wave=np.sin(2*np.pi*folds*x+ph[0]+.7*np.sin(2*np.pi*1.6*x+ph[1])); amp=deep*s.tall*h**1.35; D=(amp[:,None]*(wave[None]*.8+.35)+flare*s.tall*h[:,None]**2); G=G+n*D[...,None]; G=G+(G[-1]-G[-2])[None]*(longer*h[:,None,None]**2)
        n=un(np.cross(np.gradient(G,axis=1),np.gradient(G,axis=0))); n*=np.sign(((G-mid)*n).sum()); o=G+n*thick*s.tall; ib=G-n*thick*s.tall; loop=np.concatenate((o,ib[::-1]),0).transpose(1,0,2); v=np.r_[h,h[::-1],h[0]]; uv=s.strip.uv(tile,np.broadcast_to(x[:,None],(cols+1,2*rows+3)),np.broadcast_to(v[None],(cols+1,2*rows+3))); ww=np.concatenate((Wt,Wt[::-1],Wt[:1]),0).transpose(1,0,2); rel=np.zeros(loop.shape[:2]+(2,)); valley=np.maximum(-wave,0)[:,None]*np.r_[h,h[::-1]][None]; rel[...,1]=.55*valley; rel[...,0]=.12*np.maximum(wave,0)[:,None]*np.r_[h,h[::-1]][None]
        s.put(loop,uv,ww,rel); s.done.update((k,k+1,k+2,k+3))
        if hem:
            path=np.concatenate((G[::-1,0][::2],G[-1,1:-1],G[:,-1][::2])) if edge else G[-1]; pw=np.concatenate((Wt[::-1,0][::2],Wt[-1,1:-1],Wt[:,-1][::2])) if edge else Wt[-1]; s.rope(path,roll*s.tall,hem,pw,6)
        return G,n,Wt,x
    def rope(s,path,rad,tile,wt,sides=6):
        T=un(np.gradient(path,axis=0)); n=un(np.cross(T[0],[.3,.5,.8])); N=[n]
        for i in range(1,len(path)): n=un(n-T[i]*(n@T[i])); N.append(n)
        N=np.array(N); B=np.cross(T,N); th=np.arange(sides)/sides*2*np.pi; G=path[:,None]+np.broadcast_to(np.asarray(rad),(len(path),))[:,None,None]*(N[:,None]*np.cos(th)[None,:,None]+B[:,None]*np.sin(th)[None,:,None]); G=np.concatenate((path[:1,None].repeat(sides,1),G,path[-1:,None].repeat(sides,1))); L=np.r_[0,np.cumsum(np.linalg.norm(np.diff(path,axis=0),axis=1))]; v=np.r_[0,L/L[-1],1]; s.put(G,s.strip.uv(tile,np.broadcast_to(np.linspace(0,1,sides+1),(len(v),sides+1)),np.repeat(v[:,None],sides+1,1)),np.concatenate((wt[:1],wt,wt[-1:])))
    def ratio(s,k):
        """width / height of a cape"""
        kind,a0,b0,S,R,i,j=s.parts[k]; g=s.v[a0:b0].reshape(R,6,3); long=lambda p: np.linalg.norm(np.diff(p,axis=0),axis=1).sum(); return float((long(g[:,1])+long(g[:,2]))/2/(np.linalg.norm(g[:,1]-g[:,0],axis=1)+np.linalg.norm(g[:,2]-g[:,1],axis=1)).mean())
    def through(s,ks,rad,tile,sides=8,rows=22,over=.35,lumps=0.,close=False):
        """one soft cord in place of a row of small parts; `lumps`: how much of the row still shows in it"""
        c=[];w=[]
        for k in ks: g,q=s.rings(k); c.append(g.mean((0,1))); w.append(q.mean((0,1))); s.done.add(k)
        c=np.array(c); w=np.array(w); d=c[0]-c[1]; e=c[-1]-c[-2]; p=np.r_[[c[0]+d*over],c,[c[-1]+e*over]]; q=np.r_[w[:1],w,w[-1:]]; t=np.r_[0,np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))]; t/=t[-1]; x=np.linspace(0,1,rows); path=CubicSpline(t,p)(x); W=np.stack([np.interp(x,t,q[:,i]) for i in range(q.shape[1])],1); near=np.abs(x[:,None]-t[None,1:-1]).min(1)*len(ks); s.rope(path,rad*(1+lumps*(np.cos(np.clip(near,0,.5)*2*np.pi)-.5))*(1-.45*np.abs(2*x-1)**8),tile,W,sides)
    def belt(s,k,tile,wide,thick,rows=40,out=.004,dip=0.):
        """a strap round the whole body at the height of part k, laid on the skin, with the bones of the skin below it"""
        g,_=s.rings(k); z0=g[...,2].mean(); B=s.v[:s.base]; near=np.abs(B[:,2]-z0)<.045*s.tall; q=B[near]; W0=s.W[:s.base][near]; mid=np.array([(q[:,0].min()+q[:,0].max())/2,(q[:,1].min()+q[:,1].max())/2]); th=np.arange(rows)/rows*2*np.pi; a=np.arctan2(q[:,1]-mid[1],q[:,0]-mid[0]); r=np.hypot(q[:,0]-mid[0],q[:,1]-mid[1]); rad=np.zeros(rows); W=np.zeros((rows,W0.shape[1]))
        for i,x in enumerate(th): d=np.abs((a-x+np.pi)%(2*np.pi)-np.pi); w=np.exp(-(d/.16)**2-((q[:,2]-z0)/(.02*s.tall))**2)+1e-9; rad[i]=(r*w).sum()/w.sum(); W[i]=(W0*w[:,None]).sum(0)/w.sum()
        f=np.fft.rfft(rad); f[9:]=0; rad=np.fft.irfft(f,rows)+out*s.tall; ring=np.arange(rows+1)%rows; D=np.stack((np.cos(th),np.sin(th),th*0),1); c=np.stack((mid[0]+rad*D[:,0],mid[1]+rad*D[:,1],np.full(rows,z0)-dip*s.tall*np.sin(th)),1)[ring]; D=D[ring]; W=W[ring]; W/=W.sum(1,keepdims=True)
        sec=np.array([(-.5,-.10),(-.40,.80),(-.18,1.),(.18,1.),(.40,.80),(.5,-.10),(0,-.5)]); G=c[:,None]+Z*(sec[:,0]*wide*s.tall)[None,:,None]+D[:,None]*(sec[:,1]*thick*s.tall)[None,:,None]; t=.5+.32*np.cos(th[ring]-np.pi/2); u=np.linspace(0,1,len(sec)+1); s.put(G,s.strip.uv(tile,np.broadcast_to(u,(rows+1,len(u))),np.repeat(t[:,None],len(u),1)),W); s.done.add(k)
    def shard(s,at,axis,h,r,tile,wt,sides=6,twist=0.):
        """an ice crystal: flat sides, so every side gets its own corners"""
        axis=un(np.array(axis,float)); a=un(np.cross(axis,[.2,.9,.3])); b=np.cross(axis,a); lv=[(-1.,0.),(-.38,1.),(.30,.86),(1.,0.)]; th=np.arange(sides+1)/sides*2*np.pi+twist; ring=lambda i: at+axis*h*lv[i][0]+r*lv[i][1]*(np.cos(th)[:,None]*a+np.sin(th)[:,None]*b); P=[];U=[]; rs=[ring(i) for i in range(4)]
        for j in range(sides):
            u0,u1=j/sides,(j+1)/sides
            for i in range(3):
                q=[rs[i][j],rs[i][j+1],rs[i+1][j+1],rs[i+1][j]]; w=[(u0,i/3),(u1,i/3),(u1,(i+1)/3),(u0,(i+1)/3)]
                for tri in ((0,1,2),(0,2,3)):
                    p=np.array([q[c] for c in tri])
                    if np.linalg.norm(np.cross(p[1]-p[0],p[2]-p[0]))<1e-10: continue
                    if (np.cross(p[1]-p[0],p[2]-p[0])@(p.mean(0)-at))*s.turn<0: p=p[::-1]; tri=tri[::-1]
                    P.append(p); U.append(s.strip.uv(tile,np.array([w[c][0] for c in tri]),np.array([w[c][1] for c in tri])))
        P=np.concatenate(P); s.P.append(P); s.U.append(np.concatenate(U)); s.K.append(np.repeat(np.asarray(wt)[None],len(P),0)); s.R.append(np.zeros((len(P),2))); s.T.append(s.n+np.arange(len(P)).reshape(-1,3)); s.n+=len(P); s.who.append((s.tag,len(P)//3))
    def finish(s):
        """body + parts; the box of the old mesh, normals, four bones a corner"""
        left=[k for k in range(len(s.parts)) if k not in s.done]; assert not left,(s.name,'not made',left); P=np.concatenate(s.P); lo,hi=s.v.min(0),s.v.max(0); print(s.name,'box new',P.min(0).round(3),P.max(0).round(3),'old',lo.round(3),hi.round(3))
        for ax in range(3):                                                                # what sticks out of the old box is pressed back softly, tips and all
            for sg,lim in ((-1,lo[ax]),(1,hi[ax])):
                x=P[:,ax]*sg; L=lim*sg; E=x.max()
                if E>L: g=(E-L)*1.0; k=L-2.2*g; P[:,ax]=sg*(x-g*np.square(np.maximum(x-k,0)/(E-k)))
        P=np.clip(P,lo,hi)
        for ax in range(3):
            for side,f in ((lo,np.argmin),(hi,np.argmax)):
                body=s.v[:s.base,ax]; reach=min(P[:,ax].min(),body.min()) if side is lo else max(P[:,ax].max(),body.max())
                if abs(reach-side[ax])>1e-6:
                    i=f(P[:,ax]); near=np.linalg.norm(P-P[i],axis=1)<1e-7; gap=side[ax]-P[i,ax]; w=np.exp(-(np.linalg.norm(P-P[i],axis=1)/(.05*s.tall))**2); P[:,ax]+=gap*w; print('   reached',ax,'by',round(float(gap),4),near.sum()); P=np.clip(P,lo,hi)
        T=np.concatenate(s.T); K=np.concatenate(s.K); o=np.argsort(-K,1)[:,4:]; np.put_along_axis(K,o,0,1); K/=K.sum(1,keepdims=True); key=np.round(P/s.tall*2e4).astype(np.int64)
        # normals: corners of one part that lie together share one
        part=np.concatenate([np.full(len(p),i) for i,p in enumerate(s.P)]); _,inv=np.unique(np.c_[key,part],axis=0,return_inverse=True); inv=inv.ravel(); a,b,c=P[T].transpose(1,0,2); fn=np.cross(b-a,c-a); N=np.zeros((inv.max()+1,3))
        for q,(e,f,g) in enumerate(((a,b,c),(b,c,a),(c,a,b))): ang=np.arccos(np.clip((un(f-e)*un(g-e)).sum(1),-1,1)); np.add.at(N,inv[T[:,q]],un(fn)*ang[:,None])
        N=un(N)[inv]*s.turn; flat=getattr(s,'facets',[]); s.mesh=dict(P=P,N=N,T=T,U=np.concatenate(s.U),K=K,R=np.concatenate(s.R)); n={}; [n.__setitem__(k,n.get(k,0)+c) for k,c in s.who]; print('   parts',len(T),'triangles (old',len(s.t)-s.baset,'); most:',' '.join(f'{k}:{c}' for k,c in sorted(n.items(),key=lambda e:-e[1])[:14])); return s.mesh

def atlas(name):
    f=KEEP+name+'/Textures/'+name+'.png'; g='D:/ClaudeTools/r33/out/pets/'+name+'/Textures/'+name+'.png'; f=f if os.path.exists(f) else g if os.path.exists(g) else ART+f'{name}/Textures/{name}.png'; return np.asarray(Image.open(f).convert('RGB'),np.float32)/255
def picture(m,yaws=(205,110,25,300),size=760,near=None):
    """body and parts with the new atlas"""
    from pet_groom import views
    from types import SimpleNamespace as NS
    c=m.t[:m.baset].reshape(-1); u=m.uv[:m.baset].reshape(-1,2)*[1,.8]+[0,.2]; key=np.unique(np.c_[c,np.round(u*1e5)],axis=0,return_index=True,return_inverse=True); i=key[1]; inv=key[2].ravel(); P=np.concatenate((m.v[c[i]],m.mesh['P'])); U=np.concatenate((u[i],m.mesh['U'])); T=np.concatenate((inv.reshape(-1,3),m.mesh['T']+len(i)))
    a,b,d=m.v[m.t[:m.baset]].transpose(1,0,2); N=np.zeros_like(m.v); [np.add.at(N,m.t[:m.baset][:,q],np.cross(b-a,d-a)*m.turn) for q in range(3)]; n=np.concatenate((un(N)[c[i]],m.mesh['N']*1.)); s=NS(uv=U,tri=T); lo,hi=m.v.min(0),m.v.max(0); f=np.array([1,m.ahead,1.]); s.p=(P-[(lo[0]+hi[0])/2,(lo[1]+hi[1])/2,lo[2]])*f/(hi[2]-lo[2]); s.n1=n*f*m.turn*(1 if m.turn>0 else -1); tex=np.concatenate((atlas(m.name),m.strip.img)); return views(s,tex,yaws,size,near)
if __name__=='__main__':
    from pet_recipes import RECIPES
    from stage import sheet
    for n in [a for a in sys.argv[1:] if not a.startswith('--')]:
        t0=time.time(); f='D:/ClaudeTools/r33/evo/strip_'+n+'.png'; Strip.old=np.asarray(Image.open(f),np.float32)/255 if '--geo' in sys.argv and os.path.exists(f) else None; m=Make(n); RECIPES[n](m); m.finish()
        if '--write' in sys.argv: import pet_grown_write as w; w.mesh(m); w.paint(m)
        ims=picture(m); ims=ims+picture(m,(205,110),760,(0,.22,2.0))+picture(m,(110,60),760,(-.25 if 'bear' not in n else 0,.10,1.8)); print(sheet(ims,4,[n]*len(ims),'../evo/grown_'+n+'.jpg'),'%.0f s'%(time.time()-t0)); Image.fromarray((m.strip.img*255).astype(np.uint8)).save(f)
