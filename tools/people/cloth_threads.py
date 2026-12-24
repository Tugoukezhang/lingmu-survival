"""Threads for everybody's clothes: one tile, three weaves (R linen, G twill, B brushed wool), grey .5 = no change.

Drawn, not photographed: warp and weft are laid one by one, each with its own thickness, slubs and shade, so nothing repeats inside the tile.
The shader multiplies the dye by it (LingmuToon, _Cloth). At playing distance the mips have averaged it away; close up it is what tells cloth from plastic.

    python -B tools/art/cloth_threads.py unity/Assets/Resources/Textures/Cloth.png
"""
import sys, numpy as np
from PIL import Image
S=512; rng=np.random.default_rng(1224); yy,xx=np.mgrid[0:S,0:S].astype(np.float32)/S
def wave(n,seed,amp):                       # periodic noise along one line
    r=np.random.default_rng(seed); t=np.arange(S)/S; o=np.zeros(S,np.float32)
    for k in range(1,n+1): o+=r.normal()/k**.7*np.cos(2*np.pi*(k*t+r.random()))
    return amp*o/max(1e-6,o.std())
def soft(img,s):                            # periodic blur
    f=np.fft.rfft2(img); ky=np.fft.fftfreq(S)[:,None]; kx=np.fft.rfftfreq(S)[None]; return np.fft.irfft2(f*np.exp(-2*(np.pi*s)**2*(kx*kx+ky*ky)),(S,S)).astype(np.float32)
def norm(a,sd): a=a-a.mean(); a=a/a.std()*sd; return np.clip(.5+a,0,1)
def threads(N,seed,wob=.10,slub=.20,shade=.55):
    """height and shade of N parallel threads running down the tile"""
    h=np.zeros((S,S),np.float32); c=np.zeros((S,S),np.float32); x=xx*N; col=np.floor(x).astype(int)
    for i in range(N):
        w=wave(5,seed*1000+i,wob); fat=1+wave(9,seed*2000+i,slub); tone=np.random.default_rng(seed*3000+i).normal()*shade+wave(7,seed*4000+i,.5)
        d=np.abs(((xx*N-i-.5-w[:,None])+N/2)%N-N/2)/(.52*np.clip(fat[:,None],.6,1.5))
        p=np.sqrt(np.clip(1-d*d,0,1)); on=p>h; h=np.where(on,p,h); c=np.where(on,tone[:,None],c)
    return h,c
def linen(N=26):
    a,ca=threads(N,1); b,cb=threads(N,2); b,cb=b.T,cb.T
    over=np.cos(np.pi*(xx*N))*np.cos(np.pi*(yy*N))         # plain weave: over one, under one
    k=1/(1+np.exp(-7*over)); top=np.maximum(a*(.55+.45*k),b*(1-.45*k)); warp=a*(.55+.45*k)>b*(1-.45*k)
    return norm(soft(1.25*top+.24*np.where(warp,ca,cb),.55),.125)
def twill(N=34):
    a,ca=threads(N,3,.06,.10,.6); s=(xx+yy)*N; dia=.5+.5*np.cos(2*np.pi*s/1.0/2)                    # two up, one across
    fleck=np.zeros((S,S),np.float32); r=np.random.default_rng(5)
    return norm(soft(.9*dia*(.75+.25*a)+.35*a+.22*ca,.6),.125)
def wool():
    n=np.random.default_rng(7).normal(size=(S,S)).astype(np.float32); f=np.fft.rfft2(n); ky=np.fft.fftfreq(S)[:,None]*S; kx=np.fft.rfftfreq(S)[None]*S
    t=np.radians(62); u=kx*np.cos(t)+ky*np.sin(t); v=-kx*np.sin(t)+ky*np.cos(t); g=np.exp(-(u/42)**2-(v/7)**2)*(1-np.exp(-(np.hypot(kx,ky)/4)**2))
    return norm(np.fft.irfft2(f*g,(S,S)).astype(np.float32),.13)
if __name__=='__main__':
    im=np.stack([linen(),twill(),wool()],-1); out=sys.argv[1]; Image.fromarray(np.uint8(np.round(im*255))).save(out,optimize=True)
    print(out,im.reshape(-1,3).mean(0).round(3),im.reshape(-1,3).std(0).round(3))
