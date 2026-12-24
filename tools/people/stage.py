"""Offline stage: the skins exactly as Unity has them (after all import steps), posed with the algebra the game will use.
Body space = Unity's: x to THEIR right, y up, z ahead; 1 = the character's height. Quaternion algebra is the same as in C#."""
import struct, io, os, sys
import numpy as np
from PIL import Image, ImageDraw
from scipy.spatial.transform import Rotation as R
sys.path.insert(0,'D:/ClaudeTools/r33/arms')
from puppet import raster, normals
RIGS='D:/ClaudeTools/r33/arms/rigs/'; UA='D:/Codex/lingmu-survival/unity/'
SIDES=(('Left_','.L',-1),('Right_','.R',1)); FING=('Thumb','Index','Middle','Ring','Pinky'); JO=('Proximal','Intermediate','Distal')
def V(*a): return np.array(a,float)
def un(v): v=np.asarray(v,float); return v/max(np.linalg.norm(v),1e-12)
def look(f,u):                      # Quaternion.LookRotation
    f=un(f); r=un(np.cross(u,f)); return R.from_matrix(np.stack((r,np.cross(f,r),f),1))
def axis(deg,a): return R.from_rotvec(np.radians(deg)*un(a))
def slerp(a,b,t): return a*R.from_rotvec((a.inv()*b).as_rotvec()*t)
class Rig:
    def __init__(s,name):
        d=open(RIGS+name+'.rig','rb'); s.name=name
        def text():
            n=0;k=0
            while True:
                b=d.read(1)[0]; n|=(b&127)<<k; k+=7
                if b<128: break
            return d.read(n).decode()
        def arr(n,t='<f4'): return np.frombuffer(d.read(n*4),t).copy()
        num=lambda: struct.unpack('<i',d.read(4))[0]
        s.texpath=text(); n=num(); v=arr(3*n).reshape(-1,3).astype(float); no=arr(3*n).reshape(-1,3).astype(float); t=num(); arr(4*t); uv=arr(2*n).reshape(-1,2)
        t=num(); s.tri=arr(t,'<i4').reshape(-1,3); w=num(); raw=np.frombuffer(d.read(w*32),np.dtype([('i','<i4',4),('w','<f4',4)])); s.bi=raw['i'].copy(); s.bw=raw['w'].astype(float).copy()
        k=num(); s.bones=[]; s.par={}; bind={}
        for _ in range(k): b=text(); p=text(); s.bones.append(b); s.par[b]=p; bind[b]=arr(16).reshape(4,4).T.astype(float)
        rest={b:np.linalg.inv(m) for b,m in bind.items()}
        P={b:m[:3,3] for b,m in rest.items()}
        left=un(P['Left_UpperArm']-P['Right_UpperArm']); up=P['Head']-P['Hips']; up=un(up-up@left*left); ahead=np.cross(up,left)
        B=np.stack((-left,up,ahead)); foot=(v@B.T)[:,1].min(); tall=(v@B.T)[:,1].max()-foot; s.tall=tall
        base=V(0,foot,0); mid=(P['Hips']@B.T); base=V(mid[0],foot,mid[2])
        s.v=((v@B.T)-base)/tall; s.n=no@B.T; s.p={b:((B@q)-base)/tall for b,q in P.items()}
        s.r={}
        for b,m in rest.items():
            M=m[:3,:3]/np.linalg.norm(m[:3,:3],axis=0); s.r[b]=R.from_matrix(B@M)
        s.uv=uv; s.tuv=uv[s.tri]
        im=Image.open(UA+s.texpath).convert('RGB'); s.tex=np.asarray(im.resize((2048,2048),Image.LANCZOS) if im.width>2048 else im,np.float32)/255
        s.idx={b:i for i,b in enumerate(s.bones)}
        # parents first
        done=[];left_=list(s.bones)
        while left_:
            for b in list(left_):
                if s.par[b] not in left_: done.append(b); left_.remove(b)
        s.order=done
        s.arm={sd:np.linalg.norm(s.p[sd+'LowerArm']-s.p[sd+'UpperArm'])+np.linalg.norm(s.p[sd+'Hand']-s.p[sd+'LowerArm']) for sd,_,_ in SIDES}
        # weight carried by each arm (from the elbow down), for clearance tests
        s.part={}
        for sd,_,_ in SIDES:
            own=[s.idx[b] for b in s.bones if b.startswith(sd) and (b[len(sd):] in ('Hand',) or b[len(sd):].startswith(FING))]
            s.part[sd]=(np.isin(s.bi,own)*s.bw).sum(1)
        allarm=[s.idx[b] for b in s.bones if b[b.find('_')+1:].startswith(('UpperArm','LowerArm','Hand')+FING) or b.startswith('elbow_vol')]
        s.armw=(np.isin(s.bi,allarm)*s.bw).sum(1)
    def solve(s,Q,root=None):
        """Q: rotation away from rest in body space, for the bones named; the others follow their parent."""
        out={}
        for b in s.order:
            par=out.get(s.par[b]); q=Q.get(b)
            if q is None: q=par[0] if par else R.identity()
            pos=(s.p[b] if root is None else root) if par is None else par[1]+par[0].apply(s.p[b]-s.p[s.par[b]])
            out[b]=(q,pos)
        return out
    def skin(s,Q,root=None):
        J=s.solve(Q,root); M=np.zeros((len(s.bones),3,4))
        for b,i in s.idx.items(): q,pos=J[b]; m=q.as_matrix(); M[i,:,:3]=m; M[i,:,3]=pos-m@s.p[b]
        h=np.concatenate((s.v,np.ones((len(s.v),1))),1); out=np.zeros_like(s.v)
        for k in range(4): out+=np.einsum('nij,nj->ni',M[s.bi[:,k]],h)*s.bw[:,k,None]
        return out,J
def draw(s,v,yaw=0,pitch=6,box=(-.42,.42,0,1.04),size=360):
    """yaw 0 = they look at us, 90 = we stand at their left side"""
    A=np.stack((-v[:,0],-v[:,2],v[:,1]),1)     # to the space of puppet.py
    a=np.radians(yaw); e=np.radians(pitch); fwd=V(np.sin(a)*np.cos(e),-np.cos(a)*np.cos(e),np.sin(e)); right=V(np.cos(a),np.sin(a),0)
    q=A-V(0,0,(box[2]+box[3])/2); up=np.cross(right,-fwd); W=size; k=W/(box[1]-box[0]); H=int(k*(box[3]-box[2]))
    P=np.stack((W/2+(q@right-(box[0]+box[1])/2)*k,H/2-(q@up)*k),1); L=un(V(.45*np.cos(a)-.2*np.sin(a),.45*np.sin(a)-.75*np.cos(a),.62)); L=-L*V(-1,-1,-1)
    tri=s.tri[:,[0,2,1]]; uv=s.tuv[:,[0,2,1]]
    img=raster(P.astype(np.float64),(-(q@fwd)).astype(np.float64),tri.astype(np.int32),uv.astype(np.float64),normals(A,tri),s.tex,L,W,H)
    return Image.fromarray((np.clip(img,0,1)*255).astype(np.uint8))
def sheet(ims,cols,labels=None,out='stage.jpg'):
    w,h=ims[0].size; rows=(len(ims)+cols-1)//cols; S=Image.new('RGB',(cols*w,rows*h),(255,255,255)); d=ImageDraw.Draw(S)
    for i,im in enumerate(ims):
        S.paste(im,((i%cols)*w,(i//cols)*h))
        if labels: d.text(((i%cols)*w+4,(i//cols)*h+3),labels[i],fill=(20,20,20))
    S.save('D:/ClaudeTools/r33/arms/'+out,quality=90); return S.size
if __name__=='__main__':
    ims=[];lab=[]
    for n in ('B01_npc_granny','B02_npc_ali','B03_npc_lumi','H01_hero'):
        s=Rig(n); v,J=s.skin({}); print(n,s.tall,len(s.v),{b:s.p[b].round(3).tolist() for b in ('Hips','Spine','Chest','UpperChest','Neck','Head','Left_Shoulder','Left_UpperArm','Left_LowerArm','Left_Hand','Left_MiddleProximal','Left_MiddleDistal','Left_ThumbProximal') if b in s.p},'arm',s.arm,'err',abs(v-s.v).max())
        for y in (0,45,180): ims.append(draw(s,v,y)); lab.append(f'{n} {y}')
    print(sheet(ims,6,lab)); print(s.bones)
