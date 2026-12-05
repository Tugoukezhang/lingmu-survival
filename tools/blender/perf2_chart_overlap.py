"""Continuous UV overlap check in addition to the native atlas texel-centre check."""
from collections import defaultdict
import numpy as np
from numba import njit


@njit
def intersects(a,b):
    for side in (a,b):
        for k in range(3):
            dx,dy=side[(k+1)%3]-side[k]
            if abs(dx)+abs(dy)<1e-12:return False
            amin=bmin=1.e30;amax=bmax=-1.e30
            for j in range(3):
                x=a[j,0]*dy-a[j,1]*dx;y=b[j,0]*dy-b[j,1]*dx
                amin=min(amin,x);amax=max(amax,x);bmin=min(bmin,y);bmax=max(bmax,y)
            if min(amax,bmax)-max(amin,bmin)<=1e-8*(abs(dx)+abs(dy)):return False
    return True


@njit
def matches(tri,group,original,groups,ids):
    for j in ids:
        if group!=groups[j] and intersects(tri,original[j]):return True
    return False


def grid_keys(tri):
    lo,hi=np.floor(tri.min(0)/40).astype(int),np.floor(tri.max(0)/40).astype(int)
    return [(x,y) for x in range(lo[0],hi[0]+1) for y in range(lo[1],hi[1]+1)]


class ChartIndex:
    def __init__(self,original,groups):
        self.tri=original*4096.
        self.groups=groups
        cells=defaultdict(list)
        for i,t in enumerate(self.tri):
            for key in grid_keys(t):cells[key].append(i)
        self.cells={k:np.array(v,dtype=np.int64) for k,v in cells.items()}

    def clear(self,a,b,c,group):
        tri=np.array([a,b,c])*4096.
        return not any(key in self.cells and matches(tri,group,self.tri,self.groups,self.cells[key])
                       for key in grid_keys(tri))


def area(poly):
    if len(poly)<3:return 0.
    x,y=poly[0]
    return sum((a-x)*(d-y)-(b-y)*(c-x) for (a,b),(c,d) in zip(poly[1:-1],poly[2:]))/2


def cut(poly,a,b,sign):
    if not poly:return []
    out=[];dx,dy=b[0]-a[0],b[1]-a[1]
    def side(p):return sign*(dx*(p[1]-a[1])-dy*(p[0]-a[0]))
    v=poly[-1];s=side(v)
    for w in poly:
        t=side(w)
        if (s>=0)!=(t>=0):
            alpha=s/(s-t)
            out.append((v[0]+alpha*(w[0]-v[0]),v[1]+alpha*(w[1]-v[1])))
        if t>=0:out.append(w)
        v,s=w,t
    return out


def overlap(poly,tri):
    sign=1 if area(tri)>0 else -1
    for a,b in zip(tri,tri[1:]+tri[:1]):
        poly=cut(poly,a,b,sign)
    return poly


def subtract(poly,tri):
    pieces=[]
    sign=1 if area(tri)>0 else -1
    for a,b in zip(tri,tri[1:]+tri[:1]):
        outside=cut(poly,a,b,-sign)
        if abs(area(outside))>1e-8:pieces.append(outside)
        poly=cut(poly,a,b,sign)
        if not poly:break
    return pieces


def continuous_check(original,groups,new,anc):
    ix=ChartIndex(original,groups)
    out=new*4096.
    src=ix.tri.tolist()
    foreign=[]
    for i in np.flatnonzero(np.any(new!=original[anc],axis=(1,2))):
        tri=out[i]
        g=groups[anc[i]]
        ids=set()
        for key in grid_keys(tri):
            if key in ix.cells:ids.update(ix.cells[key].tolist())
        nearby=[j for j in ids if intersects(tri,ix.tri[j])]
        rivals=[j for j in nearby if groups[j]!=g]
        if not rivals:continue
        owned=[j for j in nearby if groups[j]==g]
        for j in rivals:
            cross=overlap(tri.tolist(),src[j])
            if abs(area(cross))<1e-7:continue
            remaining=[cross]
            for k in owned:
                remaining=[q for piece in remaining for q in subtract(piece,src[k])]
                if not remaining:break
            excess=sum(abs(area(q)) for q in remaining)
            if excess>1e-6:foreign.append((int(i),j,excess))
    return foreign
