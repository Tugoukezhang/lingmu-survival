"""Prototype: rounder hands. Weld, smooth the palm (positions), then shading normals relaxed over a finger's breadth."""
import sys; sys.path.insert(0,'D:/ClaudeTools/r33/arms')
from stage import *
from hands_look import handmask
import hands_look
from puppet import raster, normals
from scipy.spatial import cKDTree
def weld(v):
    k=np.round(v*2e5).astype(np.int64); u,inv=np.unique(k,axis=0,return_inverse=True); inv=inv.ravel(); w=np.zeros((len(u),3)); c=np.bincount(inv); 
    for a in range(3): w[:,a]=np.bincount(inv,v[:,a])/c
    return w,inv
def smooth_hand(s,iters=10,radius=.011):
    w,inv=weld(s.v); tri=inv[s.tri]; tri=tri[(tri[:,0]!=tri[:,1])&(tri[:,1]!=tri[:,2])&(tri[:,0]!=tri[:,2])]
    part=np.zeros(len(w)); np.maximum.at(part,inv,np.maximum(s.part['Left_'],s.part['Right_']))
    fing=[s.idx[b] for b in s.bones if any(b.startswith(sd+f) for sd in ('Left_','Right_') for f in ('Index','Middle','Ring','Pinky'))]
    fw=np.zeros(len(w)); np.maximum.at(fw,inv,(np.isin(s.bi,fing)*s.bw).sum(1))
    H=part>.55; 
    edges=np.concatenate((tri[:,[0,1]],tri[:,[1,2]],tri[:,[2,0]])); edges=np.unique(np.sort(edges,1),axis=0); e=edges[H[edges].any(1)]
    # how freely a vertex may move: not at the cuff, little on the fingers
    free=np.clip((part-.55)/.3,0,1)*(1-.92*np.clip((fw-.35)/.3,0,1))
    p=w.copy()
    for it in range(iters):
        for lam in (.52,-.545):
            d=p[e[:,1]]-p[e[:,0]]; l=np.linalg.norm(d,axis=1); wt=1/np.maximum(l,1e-4); acc=np.zeros_like(p); sw=np.zeros(len(p))
            np.add.at(acc,e[:,0],d*wt[:,None]); np.add.at(acc,e[:,1],-d*wt[:,None]); np.add.at(sw,e[:,0],wt); np.add.at(sw,e[:,1],wt)
            p+=lam*free[:,None]*acc/np.maximum(sw,1e-9)[:,None]
    fn=np.cross(p[tri[:,1]]-p[tri[:,0]],p[tri[:,2]]-p[tri[:,0]]); n=np.zeros_like(p)
    for k in range(3):
        a=p[tri[:,(k+1)%3]]-p[tri[:,k]]; b=p[tri[:,(k+2)%3]]-p[tri[:,k]]; ang=np.arccos(np.clip((a*b).sum(1)/np.maximum(np.linalg.norm(a,axis=1)*np.linalg.norm(b,axis=1),1e-12),-1,1))
        u=fn/np.maximum(np.linalg.norm(fn,axis=1),1e-12)[:,None]; np.add.at(n,tri[:,k],u*ang[:,None])
    n/=np.maximum(np.linalg.norm(n,axis=1),1e-12)[:,None]
    area=np.zeros(len(p)); 
    for k in range(3): np.add.at(area,tri[:,k],np.linalg.norm(fn,axis=1))
    idx=np.where(part>.3)[0]; T=cKDTree(p[idx]); soft=n.copy()
    for i in idx:
        near=idx[T.query_ball_point(p[i],radius*2.2)]; c=(n[near]@n[i]); g=np.exp(-((p[near]-p[i])**2).sum(1)/(2*radius*radius))*np.clip((c+.1)/1.1,0,1)*area[near]
        q=(n[near]*g[:,None]).sum(0); soft[i]=q/max(np.linalg.norm(q),1e-12)
    k=(1-.75*np.clip((fw-.4)/.3,0,1))[:,None]; soft=n*(1-k)+soft*k; soft/=np.maximum(np.linalg.norm(soft,axis=1),1e-12)[:,None]
    return p[inv],soft[inv],n[inv]
def show(s,v,nv,sd,view,size=420,span=.16):
    J=s.p; c=(J[sd+'Hand']+J[sd+'MiddleDistal'])/2; along=un(J[sd+'MiddleDistal']-J[sd+'Hand']); f=un(view); up=un(along-f*(along@f)); right=np.cross(up,-f)*-1
    T=lambda a: np.stack((-a[...,0],-a[...,2],a[...,1]),-1); A=T(v); q=A-T(c); r=T(right); u=T(up); k=size/span
    P=np.stack((size/2+(q@r)*k,size/2-(q@u)*k),1); L=un(T(f)*.55+u*.35+r*.75); keep=np.linalg.norm(v[s.tri].mean(1)-c,axis=1)<span*1.1
    img=raster(P.astype(np.float64),(q@T(f)).astype(np.float64),s.tri[keep][:,[0,2,1]].astype(np.int32),s.tuv[keep][:,[0,2,1]].astype(np.float64),T(nv).astype(np.float64),s.tex*0+np.array([.93,.74,.60],np.float32),L,size,size)
    return Image.fromarray((np.clip(img,0,1)*255).astype(np.uint8))
if __name__=='__main__':
    ims=[];lab=[]
    for n in ('B01_npc_granny','B02_npc_ali','B03_npc_lumi','H01_hero'):
        s=Rig(n); p,soft,hard=smooth_hand(s); print(n,'moved max',np.linalg.norm(p-s.v,axis=1).max())
        for name,view in (('top',(0,1,.15)),('palm',(0,-1,.15))):
            ims.append(show(s,s.v,s.n,'Left_',V(*view))); lab.append(n+' '+name+' now')
            ims.append(show(s,p,soft,'Left_',V(*view))); lab.append('smooth')
    print(sheet(ims,8,lab,'hand_round.jpg'))
