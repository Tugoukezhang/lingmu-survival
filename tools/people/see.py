"""python -B see.py <who> <clip> [step seconds] [yaw] [from] [to] [cell]: a clip as a strip of pictures"""
import sys, time; _a=sys.argv[:]; sys.argv=['x','D:/ClaudeTools/blender/blender-4.2.23-windows-x64/4.2/scripts/addons_core/io_scene_fbx']
sys.path.insert(0,'D:/ClaudeTools/r33/arms'); sys.path.insert(0,'D:/ClaudeTools/r33/acting_tools')
from holds import *; import puppet as PP, pickle, os; from pathlib import Path
import people_motion as M, people_clips as K
def bones(name):
    """The rest pose of somebody, kept in a small file: reading the model takes ten seconds."""
    f=Path(f'D:/ClaudeTools/r33/acting_tools/cache_{name}.pkl'); src=Path(PP.A+name+'/'+name+'.fbx')
    if f.exists() and f.stat().st_mtime>src.stat().st_mtime: return pickle.loads(f.read_bytes())
    r=PP.Rig(PP.AnimationFile(src)); r.parents={k:v for k,v in r.parents.items()}; f.write_bytes(pickle.dumps(r)); return r
def body(D,root,i):
    Q={}
    for b,r in D.items():
        d=r[i].as_rotvec(); Q[b]=R.from_rotvec(-V(-d[0],d[2],-d[1]))
    p=root[i]; return Q,V(-p[0],p[2],-p[1])
if __name__=='__main__':
    who,clip=_a[1:3]; step=float(_a[3]) if len(_a)>3 else .5; yaw=float(_a[4]) if len(_a)>4 else 0; a=float(_a[5]) if len(_a)>5 else 0; b=float(_a[6]) if len(_a)>6 else 99; cell=int(_a[7]) if len(_a)>7 else 150; t0=time.time()
    N=NAMES[who]; g=Rig(N); rig=bones(N); c=K.CLIPS[(who,clip)](); D,root=c.solve(rig,K.STYLE[who]); n=len(root); print('solved',round(time.time()-t0,1),n)
    ims=[];lab=[]
    for i in range(int(a*24),min(n-1,int(b*24)+1),max(1,int(round(step*24)))):
        Q,p=body(D,root,i); v,J=g.skin(Q,p); ims.append(draw(g,v,yaw,5,(-.38,.38,-.03,1.07),size=cell)); lab.append(f'{i/24:.2f}')
    cols=min(len(ims),max(4,int(1950/cell))); print(sheet(ims,cols,lab,f'../acting_tools/see_{who}_{clip}.jpg'),len(ims),round(time.time()-t0,1))
