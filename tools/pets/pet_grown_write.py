"""Puts what pet_grown.py made into the project: mesh, bones, paint, material masks. The originals are kept once in KEEP and every run starts from them."""
import sys, os, glob, shutil
from array import array
import numpy as np
from PIL import Image
ART=os.environ.get('GROWN_ART','D:/Codex/lingmu-survival/unity/Assets/Art/Characters/'); KEEP='D:/ClaudeTools/r33/bak/grown/'
def originals(name):
    """mesh and pictures as they were before the first run"""
    k=KEEP+name+'/'
    if not os.path.exists(k+name+'.fbx'):
        for f in [ART+f'{name}/{name}.fbx']+[p for p in glob.glob(ART+f'{name}/Textures/**/*.*',recursive=True) if p.lower().endswith(('.png','.jpg'))]:
            to=k+os.path.relpath(f,ART+name); os.makedirs(os.path.dirname(to),exist_ok=True); shutil.copy2(f,to)
    return k
def mesh(m):
    from parts import AnimationFile, child, label
    from io_scene_fbx import encode_bin
    from rig_v4_fbx import encode_element
    k=originals(m.name); f=AnimationFile(k+m.name+'.fbx'); g,=[o for o in f.objects if o.id==b'Geometry']; new=m.mesh; B,BT=m.base,m.baset
    get=lambda n,c: np.array(child(n,c).props[0])
    def put(n,c,v): p=child(n,c); p.props[0]=array(p.props[0].typecode,np.asarray(v).ravel().tolist())
    v=get(g,b'Vertices').reshape(-1,3); t=get(g,b'PolygonVertexIndex').reshape(-1,3).astype(np.int64); t[:,2]=~t[:,2]; assert len(v)==len(m.v) and t[:BT].max()<B,(m.name,'another file than the one the parts were read from')
    xyz=np.concatenate((v[:B],new['P'])); T=np.concatenate((t[:BT],new['T']+B)); assert np.isfinite(xyz).all()
    # normals: one a vertex; the parts take the sign the body has
    n=child(g,b'LayerElementNormal'); N=get(n,b'Normals').reshape(-1,3); ni=get(n,b'NormalsIndex').reshape(-1,3); a,b,c=v[t[:BT]].transpose(1,0,2); face=np.cross(b-a,c-a); body=np.sign((N[ni[:BT]].mean(1)*face).sum())
    a,b,c=new['P'][new['T']].transpose(1,0,2); mine=np.sign((new['N'][new['T']].mean(1)*np.cross(b-a,c-a)).sum()); N0=np.zeros((B,3)); np.add.at(N0,t[:BT].ravel(),N[ni[:BT].ravel()]); N0/=np.maximum(np.linalg.norm(N0,axis=1,keepdims=True),1e-9)
    put(n,b'Normals',np.concatenate((N0,new['N']*mine*body))); put(n,b'NormalsIndex',T)
    # uv: the old square is the upper four fifths of the new picture
    l=child(g,b'LayerElementUV'); U=get(l,b'UV').reshape(-1,2); ui=get(l,b'UVIndex').reshape(-1,3)[:BT].ravel(); u,inv=np.unique(ui,return_inverse=True); put(l,b'UV',np.concatenate((U[u]*[1,.8]+[0,.2],new['U']))); put(l,b'UVIndex',np.concatenate((inv.ravel(),(new['T']+len(u)).ravel())))
    # colours: ridge, crevice
    l=child(g,b'LayerElementColor'); C=get(l,b'Colors').reshape(-1,4); ci=get(l,b'ColorIndex').reshape(-1,3); old=C[ci[BT:]].reshape(-1,4); u,inv=np.unique(ci[:BT].ravel(),return_inverse=True); part=np.concatenate((new['R'],np.full((len(new['P']),1),np.median(old[:,2])),np.full((len(new['P']),1),np.median(old[:,3]))),1)
    put(l,b'Colors',np.concatenate((C[u],part))); put(l,b'ColorIndex',np.concatenate((inv.ravel(),(new['T']+len(u)).ravel()))); print('   colours of the old parts',np.percentile(old,[5,50,95],axis=0).round(2).tolist(),'of the body',np.percentile(C[u],[5,50,95],axis=0).round(2).tolist())
    for s in g.elems:
        if s.id==b'LayerElementSmoothing': put(s,b'Smoothing',np.r_[get(s,b'Smoothing')[:BT],np.ones(len(new['T']),int)])
    e=np.stack((T,np.roll(T,-1,1)),-1).reshape(-1,2); e.sort(1); _,first=np.unique(e,axis=0,return_index=True); put(g,b'Edges',np.sort(first)); q=T.copy(); q[:,2]=~q[:,2]; put(g,b'Vertices',xyz); put(g,b'PolygonVertexIndex',q)
    K=new['K']; left=set(m.names)
    for o in f.objects:
        if o.id==b'Deformer' and o.props[2]==b'Cluster' and label(o) in left:
            j=m.names.index(label(o)); i=get(o,b'Indexes'); w=get(o,b'Weights'); ok=i<B; add=np.where(K[:,j]>1e-4)[0]; put(o,b'Indexes',np.r_[i[ok],add+B]); put(o,b'Weights',np.r_[w[ok],K[add,j]]); left.discard(label(o))
    assert not left,left; encode_bin.write(ART+f'{m.name}/{m.name}.fbx',encode_element(f.root),f.version); print('  ',m.name,'vertices',len(v),'->',len(xyz),'triangles',len(t),'->',len(T))
def paint(m):
    k=originals(m.name); S=m.strip; strip=(np.clip(S.img,0,1)*255+.5).astype(np.uint8)
    for f in glob.glob(k+'Textures/**/*.*',recursive=True):
        r=os.path.relpath(f,k).replace('\\','/'); to=ART+m.name+'/'+r
        if 'Plush/' in r:
            old=Image.open(f); half=lambda a: np.asarray(Image.fromarray((np.clip(a,0,1)*255+.5).astype(np.uint8)).resize((1024,256),Image.BOX)); assert old.size==(1024,1024),(f,old.size)
            if 'Emission' in r: Image.fromarray(np.concatenate((np.asarray(old.convert('L')),half(S.glow)))).save(to); continue
            add=np.stack((half(S.pile),np.zeros((256,1024),np.uint8),np.where(half((S.metal>0)*1.)>127,0,85).astype(np.uint8),np.full((256,1024),128,np.uint8)),-1)   # blue: 85 = no metal, 0 = metal; alpha: 128 = the paint as it is
            Image.fromarray(np.concatenate((np.asarray(old.convert('RGBA')),add)),'RGBA').save(to); continue
        old=np.asarray(Image.open(f).convert('RGB')); assert old.shape==(2048,2048,3),(f,old.shape); im=Image.fromarray(np.concatenate((old,strip)))
        im.save(to,**({} if to.endswith('.png') else dict(quality=95,subsampling=0)))
    print('  ',m.name,'pictures written')
