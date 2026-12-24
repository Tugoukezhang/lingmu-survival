"""Offline puppet: reads a character's FBX (mesh, UV, weights, rest pose), poses it with the same two-bone maths the game uses and draws it.
Armature space: +x their left, -y ahead, +z up; 1 = the character's height."""
import sys, pickle, os
sys.path.insert(0,'D:/Codex/lingmu-survival/tools/blender')
IO='D:/ClaudeTools/blender/blender-4.2.23-windows-x64/4.2/scripts/addons_core/io_scene_fbx'
_a=sys.argv; sys.argv=['x',IO]
import numpy as np, numba as nb
from pathlib import Path
from PIL import Image, ImageDraw
from scipy.spatial.transform import Rotation as R
from hero_gait import Rig, unit, frame, mix, rx, ry, rz, smooth
from anim_v4_fbx import AnimationFile, child, label
sys.argv=_a
A='D:/Codex/lingmu-survival/unity/Assets/Art/Characters/'
TEX={'B01_npc_granny':'B01_npc_granny/Textures/B01_npc_granny_albedo.jpg','B02_npc_ali':'B02_npc_ali/Textures/B02_npc_ali_albedo.jpg','B03_npc_lumi':'B03_npc_lumi/Textures/B03_npc_lumi_albedo.jpg','H01_hero':'H01_hero/Textures/H01_hero_big.jpg'}
CACHE='D:/ClaudeTools/r33/arms/cache/'
def opt(e,key): return next((k for k in e.elems if k.id==key),None)

class Puppet:
    def __init__(self,name,path=None):
        self.name=name; path=path or A+name+'/'+name+'.fbx'
        fb=AnimationFile(Path(path)); self.rig=Rig(fb); rig=self.rig
        pose=next(o for o in fb.objects if o.id==b'Pose'); world={}
        for node in pose.elems:
            if node.id==b'PoseNode':
                owner=fb.ids.get(child(node,b'Node').props[0])
                if owner is not None and owner.id==b'Model': world[label(owner)]=np.array(child(node,b'Matrix').props[0]).reshape(4,4).T
        base=np.linalg.inv(world['Armature'])
        mesh=max((o for o in fb.objects if o.id==b'Geometry' and o.props[2]==b'Mesh'),key=lambda o:len(child(o,b'Vertices').props[0]))
        xyz=np.array(child(mesh,b'Vertices').props[0]).reshape(-1,3)
        idx=np.array(child(mesh,b'PolygonVertexIndex').props[0])
        tris=[];loops=[];start=0
        ends=np.flatnonzero(idx<0)
        for e in ends:
            poly=[*idx[start:e],~idx[e]]; L=list(range(start,e+1))
            for k in range(1,len(poly)-1): tris.append((poly[0],poly[k],poly[k+1])); loops.append((L[0],L[k],L[k+1]))
            start=e+1
        self.tri=np.array(tris,np.int32); loops=np.array(loops,np.int32)
        uvl=opt(mesh,b'LayerElementUV'); uv=np.array(child(uvl,b'UV').props[0]).reshape(-1,2); ui=opt(uvl,b'UVIndex')
        ui=np.array(ui.props[0]) if ui is not None else np.arange(len(uv))
        self.tuv=uv[ui[loops]]
        self.W={}; self.pts=None
        for c in fb.objects:
            if c.id==b'Deformer' and c.props[2]==b'Cluster':
                i=opt(c,b'Indexes')
                full=np.zeros(len(xyz))
                if i is not None: full[np.array(i.props[0])]=np.array(child(c,b'Weights').props[0])
                self.W[label(c)]=full
                if self.pts is None and i is not None:
                    bind=base@np.array(child(c,b'TransformLink').props[0]).reshape(4,4).T@np.array(child(c,b'Transform').props[0]).reshape(4,4).T
                    self.pts=xyz@bind[:3,:3].T+bind[:3,3]
        tex=None
        if TEX.get(name): tex=A+TEX[name]
        else:
            for root,_,fs in os.walk(A+name):
                for f in fs:
                    if f.lower().endswith(('.jpg','.png')) and 'closed' not in f and 'smile' not in f and 'surprise' not in f: tex=tex or os.path.join(root,f)
        self.tex=np.asarray(Image.open(tex).convert('RGB').resize((1024,1024),Image.LANCZOS),np.float32)/255 if tex else np.full((4,4,3),.7,np.float32)
        self.bones=rig.bones; self.order=[b for b in rig.bones]
    # D: rotation of a bone away from its rest, armature space (a bone without one follows its parent)
    def solve(self,D,hips=None):
        rig=self.rig; out={}
        for b in self.order:
            p=rig.parents[b]; par=out.get(p)
            r=D.get(b) or (par[0] if par else R.identity())
            if par is None: pos=rig.p[b] if hips is None else np.asarray(hips,float)
            else: pos=par[1]+par[0].apply(rig.p[b]-rig.p[p])
            out[b]=(r,pos)
        return out
    def skin(self,D,hips=None,W=None):
        W=W or self.W; J=self.solve(D,hips); v=np.zeros_like(self.pts); n=np.zeros(len(self.pts))
        for b,w in W.items():
            k=np.flatnonzero(w>1e-5)
            if len(k)==0: continue
            if b in J: r,pos=J[b]; q=r.apply(self.pts[k]-self.rig.p[b])+pos
            else: q=self.pts[k]
            v[k]+=q*w[k,None]; n[k]+=w[k]
        return v/np.maximum(n,1e-6)[:,None],J

@nb.njit(cache=True)
def raster(P,Z,tri,uv,nrm,tex,light,W,H):
    img=np.zeros((H,W,3),np.float32); img[:]=.80; zb=np.full((H,W),1e9,np.float32); th,tw=tex.shape[0],tex.shape[1]
    for t in range(len(tri)):
        a,b,c=tri[t]; x0,y0=P[a]; x1,y1=P[b]; x2,y2=P[c]
        ar=(x1-x0)*(y2-y0)-(x2-x0)*(y1-y0)
        if abs(ar)<1e-9: continue
        xa=max(int(min(x0,x1,x2)),0); xb=min(int(max(x0,x1,x2))+1,W-1); ya=max(int(min(y0,y1,y2)),0); yb=min(int(max(y0,y1,y2))+1,H-1)
        for y in range(ya,yb+1):
            for x in range(xa,xb+1):
                px=x+.5; py=y+.5
                w1=((px-x0)*(y2-y0)-(x2-x0)*(py-y0))/ar; w2=((x1-x0)*(py-y0)-(px-x0)*(y1-y0))/ar; w0=1-w1-w2
                if w0<-1e-4 or w1<-1e-4 or w2<-1e-4: continue
                z=w0*Z[a]+w1*Z[b]+w2*Z[c]
                if z>=zb[y,x]: continue
                u=w0*uv[t,0,0]+w1*uv[t,1,0]+w2*uv[t,2,0]; v=w0*uv[t,0,1]+w1*uv[t,1,1]+w2*uv[t,2,1]
                nx=w0*nrm[a,0]+w1*nrm[b,0]+w2*nrm[c,0]; ny=w0*nrm[a,1]+w1*nrm[b,1]+w2*nrm[c,1]; nz=w0*nrm[a,2]+w1*nrm[b,2]+w2*nrm[c,2]
                l=np.sqrt(nx*nx+ny*ny+nz*nz)+1e-9; d=(nx*light[0]+ny*light[1]+nz*light[2])/l
                s=.62+.42*max(0.0,min(1.0,d*.5+.5))
                tx=int((u%1)*tw)%tw; ty=int((1-(v%1))*th)%th
                zb[y,x]=z
                for k in range(3): img[y,x,k]=min(1.0,tex[ty,tx,k]*s*1.12)
    return img

def normals(v,tri):
    f=np.cross(v[tri[:,1]]-v[tri[:,0]],v[tri[:,2]]-v[tri[:,0]]); n=np.zeros_like(v)
    for k in range(3): np.add.at(n,tri[:,k],f)
    return n
def draw(p,v,yaw=0,pitch=8,box=(-.42,.42,.0,1.04),size=360,joints=None):
    """yaw 0: from the front (they look at us), 90: from their left side."""
    a=np.radians(yaw); e=np.radians(pitch)
    fwd=np.array([np.sin(a)*np.cos(e),-np.cos(a)*np.cos(e),np.sin(e)])      # from the body towards the eye
    right=np.array([np.cos(a),np.sin(a),0.]); up=np.cross(fwd,right)*1.0
    right=-np.cross(up,fwd)*-1.0
    c=np.array([0,0,(box[2]+box[3])/2]); q=v-c
    sx=q@np.array([np.cos(a),np.sin(a),0.]); up=np.cross(np.array([np.cos(a),np.sin(a),0.]),-fwd); sy=q@up; z=-(q@fwd)
    W=size; s=W/(box[1]-box[0]); H=int(s*(box[3]-box[2])); P=np.stack((W/2+sx*s,H/2-sy*s),1)
    L=unit(np.array([[.45*np.cos(a)-.2*np.sin(a),.45*np.sin(a)-.75*np.cos(a),.62]]))[0]
    img=raster(P.astype(np.float64),z.astype(np.float64),p.tri,p.tuv.astype(np.float64),normals(v,p.tri),p.tex,L,W,H)
    im=Image.fromarray((np.clip(img,0,1)*255).astype(np.uint8))
    return im
def sheet(ims,cols,labels=None,out='D:/ClaudeTools/r33/arms/sheet.jpg'):
    w,h=ims[0].size; rows=(len(ims)+cols-1)//cols; S=Image.new('RGB',(cols*w,rows*h),(255,255,255)); d=ImageDraw.Draw(S)
    for i,im in enumerate(ims):
        S.paste(im,((i%cols)*w,(i//cols)*h))
        if labels: d.text(((i%cols)*w+4,(i//cols)*h+3),labels[i],fill=(20,20,20))
    S.save(out,quality=90); return S.size
if __name__=='__main__':
    import time
    ims=[];lab=[]
    for n in ('B01_npc_granny','B02_npc_ali','B03_npc_lumi','H01_hero'):
        t=time.time(); p=Puppet(n); v,J=p.skin({}); t1=time.time()
        for yaw in (0,45): ims.append(draw(p,v,yaw)); lab.append(f'{n} yaw{yaw}')
        print(n,len(p.pts),len(p.tri),'load',round(t1-t,1),'draw',round(time.time()-t1,1))
    print(sheet(ims,4,lab))
