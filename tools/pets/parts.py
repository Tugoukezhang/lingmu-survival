import sys; sys.path[:0]=['D:/Codex/lingmu-survival/tools/blender']
import numpy as np, types
B='D:/ClaudeTools/blender/blender-4.2.23-windows-x64/4.2/scripts/addons_core/io_scene_fbx/'
m=types.ModuleType('io_scene_fbx'); m.__path__=[B]; sys.modules.setdefault('io_scene_fbx',m)
from anim_v4_fbx import AnimationFile, child, label
A='D:/Codex/lingmu-survival/unity/Assets/Art/Characters/'
class Grown:
    """The grown pet's mesh: the young body first, then the sewn-on parts, each a grid of rings and sides."""
    def __init__(s,name):
        s.name=name; s.f=AnimationFile(A+f'{name}/{name}.fbx'); s.g,=[o for o in s.f.objects if o.id==b'Geometry']
        d=lambda n,k: np.array(child(n,k).props[0]); g=s.g; s.v=d(g,b'Vertices').reshape(-1,3); t=d(g,b'PolygonVertexIndex').reshape(-1,3); t[:,2]=~t[:,2]; s.t=t
        L=child(g,b'LayerElementUV'); s.uv=d(L,b'UV').reshape(-1,2)[d(L,b'UVIndex')].reshape(-1,3,2); C=child(g,b'LayerElementColor'); s.col=d(C,b'Colors').reshape(-1,4); s.colix=d(C,b'ColorIndex').reshape(-1,3)
        s.w={}
        for o in s.f.objects:
            if o.id==b'Deformer' and o.props[2]==b'Cluster':
                try: s.w[label(o)]=(d(o,b'Indexes'),d(o,b'Weights'))
                except StopIteration: pass
        y=AnimationFile(A+f'{name[:-4]}/{name[:-4]}.fbx'); h,=[o for o in y.objects if o.id==b'Geometry']; s.base=len(d(h,b'Vertices'))//3; s.baset=len(d(h,b'PolygonVertexIndex'))//3
        s.tall=np.ptp(s.v[:s.base,2]); s.parts=[]; i=s.baset
        while i<len(t):                                                    # one part after the other
            q=sorted(t[i]); a=q[0]; S=q[2]-q[1] if q[1]==a+1 else 6; kind='tube' if q[1]==a+1 else 'cape'; j=i; hi=q[2]
            while j<len(t) and t[j].min()<=hi and t[j].min()>=a: hi=max(hi,t[j].max()); j+=1
            s.parts.append((kind,a,hi+1,S,(hi+1-a)//S,i,j)); i=j
if __name__=='__main__':
    for n in sys.argv[1:]:
        s=Grown(n); print(n,'base',s.base,s.baset,'tall',s.tall,'rest of rings',[(p[2]-p[1])%p[3] for p in s.parts if (p[2]-p[1])%p[3]])
        for k,(kind,a,b,S,R,i,j) in enumerate(s.parts):
            p=s.v[a:b]/s.tall; bones=[x for x,(ix,_) in s.w.items() if ((ix>=a)&(ix<b)).any()]; r=p.reshape(R,S,3); c=r.mean(1); print(k,kind,'S',S,'R',R,'tris',j-i,'at',p.mean(0).round(2),'long',np.linalg.norm(np.diff(c,axis=0),axis=1).sum().round(3),'wide',np.linalg.norm(r-c[:,None],axis=2).max().round(3),bones)
