import sys; sys.path[:0]=['D:/ClaudeTools/r33/arms','D:/ClaudeTools/r33/next/tools']
from stage import *; from hand_round import smooth_hand
def hand(s,v,nv,tex,sd,view,size=420,span=.16,flat=False):
    J=s.p; c=(J[sd+'Hand']+J[sd+'MiddleDistal'])/2; along=un(J[sd+'MiddleDistal']-J[sd+'Hand']); f=un(view); up=un(along-f*(along@f)); right=np.cross(up,-f)*-1
    T=lambda a: np.stack((-a[...,0],-a[...,2],a[...,1]),-1); q=T(v)-T(c); r=T(right); u=T(up); k=size/span
    P=np.stack((size/2+(q@r)*k,size/2-(q@u)*k),1); L=un(T(f)*.55+u*.35+r*.75); keep=np.linalg.norm(v[s.tri].mean(1)-c,axis=1)<span*1.1; N=T(nv)*0+L if flat else T(nv)
    img=raster(P.astype(np.float64),(q@T(f)).astype(np.float64),s.tri[keep][:,[0,2,1]].astype(np.int32),s.tuv[keep][:,[0,2,1]].astype(np.float64),N.astype(np.float64),tex,L,size,size); return Image.fromarray((np.clip(img,0,1)*255).astype(np.uint8))
if __name__=='__main__':
    ims=[];lab=[]
    for n in ('B01_npc_granny','B02_npc_ali','B03_npc_lumi','H01_hero'):
        s=Rig(n); p,soft,_=smooth_hand(s)
        for name,view in (('top',(0,1,.15)),('palm',(0,-1,.15))):
            for v,nv,fl,l in ((s.v,s.n,True,'paint'),(s.v,s.n,False,'now'),(p,soft,False,'smooth')): ims.append(hand(s,v,nv,s.tex,'Left_',V(*view),flat=fl)); lab.append(f'{n} {name} {l}')
    print(sheet(ims,6,lab,'hands_true.jpg'))
