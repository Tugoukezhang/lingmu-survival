"""Reads the skins that the editor wrote out (mesh after every import step, UVs, weights) without needing a human skeleton."""
import struct, numpy as np
from PIL import Image
RIGS='D:/ClaudeTools/r33/arms/rigs/'; UA='D:/Codex/lingmu-survival/unity/'
class Skin: pass
def read(name,size=2048,tex=True):
    d=open(RIGS+name+'.rig','rb'); s=Skin(); s.name=name
    def text():
        n=0;k=0
        while True:
            b=d.read(1)[0]; n|=(b&127)<<k; k+=7
            if b<128: break
        return d.read(n).decode()
    arr=lambda n,t='<f4': np.frombuffer(d.read(n*4),t).copy(); num=lambda: struct.unpack('<i',d.read(4))[0]
    s.texpath=UA+text(); n=num(); s.v=arr(3*n).reshape(-1,3).astype(float); s.n=arr(3*n).reshape(-1,3).astype(float); t=num(); s.tan=arr(4*t).reshape(-1,4); s.uv=arr(2*n).reshape(-1,2).astype(float)
    t=num(); s.tri=arr(t,'<i4').reshape(-1,3); w=num(); raw=np.frombuffer(d.read(w*32),np.dtype([('i','<i4',4),('w','<f4',4)])); s.bi=raw['i'].copy(); s.bw=raw['w'].astype(float).copy()
    k=num(); s.bones=[]; s.par={}; s.rest={}
    for _ in range(k): b=text(); p=text(); s.bones.append(b); s.par[b]=p; s.rest[b]=np.linalg.inv(arr(16).reshape(4,4).T.astype(float))
    ext=s.v.max(0)-s.v.min(0); s.raw=s.v; s.size=ext.max(); s.v=(s.v-(s.v.max(0)+s.v.min(0))/2)/s.size
    if tex:
        im=Image.open(s.texpath).convert('RGB'); s.native=im.size; im=im.resize((size,size),Image.LANCZOS) if size and im.width!=size else im; s.tex=np.asarray(im,np.float32)/255
    return s
