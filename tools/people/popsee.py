"""python -B popsee.py <film> <from> <to> <part,part>: how fast some joints turn against their parents, frame by frame (degrees a second)"""
import sys; import numpy as np; import motion_report as mr
film,a,b,parts=sys.argv[1],int(sys.argv[2]),int(sys.argv[3]),sys.argv[4].split(',')
fps,names,parent,notes,X=mr.load('D:/Codex/lingmu-survival/art/raw/shots/film/'+film); at=mr.find(names); Q=X[...,3:]
print('frame  '+' '.join(f'{p:>7}' for p in parts)); V={}
for p in parts:
    i=at[p]; q=mr.mul(mr.conj(Q[:,parent[i]]),Q[:,i]); V[p]=np.r_[0,mr.angle(mr.mul(mr.conj(q[:-1]),q[1:]))*fps]
for f in range(a,b): print(f'{f:5}  '+' '.join(f'{V[p][f]:7.0f}' for p in parts), [w for s,w in notes if s==f] or '')
