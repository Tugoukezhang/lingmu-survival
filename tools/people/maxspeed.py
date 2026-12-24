"""python -B maxspeed.py <film path without extension> ...: the fastest turn of every arm joint against its parent, phase by phase"""
import sys, numpy as np
from scipy.spatial.transform import Rotation as R
W=['UpperArm','LowerArm','Hand']
for f in sys.argv[1:]:
    head=open(f+'.txt',encoding='utf-8').read().split('\n'); n=int(head[0].split('frames ')[1].split()[0]); m=int(head[0].split('bones ')[1]); fps=30
    par=[];name=[];notes=[]
    for l in head[1:]:
        q=l.split(' ',3)
        if q[0]=='bone': par.append(int(q[2])); name.append(q[3])
        elif q[0]=='note': notes.append((int(q[1]),' '.join(q[2:])))
    a=np.fromfile(f+'.f32',np.float32).reshape(n,m,7); print('==',f.split('/')[-1],n)
    for k,(t0,w) in enumerate(notes):
        t1=notes[k+1][0] if k+1<len(notes) else n; out=[]
        for s in ('Left_','Right_'):
            for b in W:
                i=name.index(s+b); p=par[i]; L=R.from_quat(a[t0:t1,p,3:]).inv()*R.from_quat(a[t0:t1,i,3:]); v=np.degrees((L[:-1].inv()*L[1:]).magnitude())*fps
                j=int(v.argmax()); out.append(f'{s[0]}{b[:5]} {v.max():4.0f}@{t0+j}')
        print(f'  {w:12s}','  '.join(out))
