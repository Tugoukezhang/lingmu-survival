"""Bake a static high mesh's sRGB atlas onto the new chest UVs, without lights."""
import io
import json
import sys
from pathlib import Path

import numpy as np
from numba import njit
from PIL import Image
from scipy.ndimage import distance_transform_edt


def tree(tri):
    lo, hi, mid = tri.min(1), tri.max(1), tri.mean(1)
    bounds, nodes, order = [], [], []
    def split(ids):
        i = len(nodes)
        bounds.append(np.stack((lo[ids].min(0), hi[ids].max(0))))
        nodes.append(None)
        if len(ids) <= 8:
            nodes[i] = (-1, -1, len(order), len(ids))
            order.extend(ids)
        else:
            axis = np.ptp(mid[ids], axis=0).argmax()
            half = len(ids)//2
            ids = ids[np.argpartition(mid[ids,axis], half)]
            nodes[i] = (split(ids[:half]), split(ids[half:]), 0, 0)
        return i
    split(np.arange(len(tri)))
    return np.array(nodes), np.array(bounds), np.array(order)


@njit
def closest(x, a, b, c):
    ab, ac, ap = b-a, c-a, x-a
    d1,d2 = ab@ap, ac@ap
    if d1<=0 and d2<=0: return 0.,0.
    bp=x-b
    d3,d4=ab@bp, ac@bp
    if d3>=0 and d4<=d3: return 1.,0.
    vc=d1*d4-d3*d2
    if vc<=0 and d1>=0 and d3<=0: return d1/max(1e-30,d1-d3),0.
    cp=x-c
    d5,d6=ab@cp,ac@cp
    if d6>=0 and d5<=d6: return 0.,1.
    vb=d5*d2-d1*d6
    if vb<=0 and d2>=0 and d6<=0: return 0.,d2/max(1e-30,d2-d6)
    va=d3*d6-d5*d4
    if va<=0 and d4>=d3 and d5>=d6:
        w=(d4-d3)/max(1e-30,(d4-d3)+(d5-d6))
        return 1.-w,w
    den=max(1e-30,va+vb+vc)
    return vb/den,vc/den


@njit
def boxdist(x, box):
    d=0.
    for i in range(3):
        s=max(0.,box[0,i]-x[i],x[i]-box[1,i])
        d+=s*s
    return d


@njit
def project(x, normal, high, hn, nodes, bounds, order, stack, seed):
    best, found, fu, fv, sq = 1e10, -1, 0., 0., 0.
    top=1
    stack[0]=0
    if seed>=0:
        u,v=closest(x,high[seed,0],high[seed,1],high[seed,2])
        off=high[seed,0]+u*(high[seed,1]-high[seed,0])+v*(high[seed,2]-high[seed,0])-x
        sq=off@off
        best=sq+(0.007*max(0.,0.65-normal@hn[seed]))**2
        found,fu,fv=seed,u,v
    while top:
        top-=1
        i=stack[top]
        if boxdist(x,bounds[i])>best: continue
        a,b,start,size=nodes[i]
        if a>=0:
            if boxdist(x,bounds[a])<boxdist(x,bounds[b]): a,b=b,a
            stack[top],stack[top+1]=a,b
            top+=2
        else:
            for j in order[start:start+size]:
                u,v=closest(x,high[j,0],high[j,1],high[j,2])
                delta=high[j,0]+u*(high[j,1]-high[j,0])+v*(high[j,2]-high[j,0])-x
                d=delta@delta
                cost=d+(0.007*max(0.,0.65-normal@hn[j]))**2
                if cost<best:
                    best,found,fu,fv,sq=cost,j,u,v,d
    return found,fu,fv,sq


@njit
def paint(low, uv, high, olduv, hn, ln, nodes, bounds, order, rgb, size):
    out=np.zeros((size,size,3),np.uint8)
    distance=np.full((size,size),-1.,np.float32)
    overlaps=0
    stack=np.empty(128,np.int64)
    h,w=rgb.shape[:2]
    for i in range(len(low)):
        a,b,c=uv[i]*size
        dx,dy=b-a
        ex,ey=c-a
        det=dx*ey-dy*ex
        if abs(det)<1e-12: continue
        seed=-1
        for y in range(max(0,int(np.ceil(min(a[1],b[1],c[1])-.5))),min(size,int(np.floor(max(a[1],b[1],c[1])-.5))+1)):
            for x in range(max(0,int(np.ceil(min(a[0],b[0],c[0])-.5))),min(size,int(np.floor(max(a[0],b[0],c[0])-.5))+1)):
                xx,yy=x+.5-a[0],y+.5-a[1]
                u,v=(xx*ey-yy*ex)/det,(dx*yy-dy*xx)/det
                if min(u,v,1.-u-v)<-1e-10: continue
                py=size-1-y
                if distance[py,x]>=0 and min(u,v,1.-u-v)>1e-7: overlaps+=1
                pos=low[i,0]+u*(low[i,1]-low[i,0])+v*(low[i,2]-low[i,0])
                seed,s,t,d=project(pos,ln[i],high,hn,nodes,bounds,order,stack,seed)
                tc=olduv[seed,0]*(1-s-t)+s*olduv[seed,1]+t*olduv[seed,2]
                tx=max(0.,min(w-1.,tc[0]*w-.5))
                ty=max(0.,min(h-1.,(1.-tc[1])*h-.5))
                ix,iy=int(tx),int(ty)
                fx,fy=tx-ix,ty-iy
                for k in range(3):
                    v0=rgb[iy,ix,k]*(1-fx)+rgb[iy,min(ix+1,w-1),k]*fx
                    v1=rgb[min(iy+1,h-1),ix,k]*(1-fx)+rgb[min(iy+1,h-1),min(ix+1,w-1),k]*fx
                    out[py,x,k]=round(v0*(1-fy)+v1*fy)
                distance[py,x]=np.sqrt(d)
    return out,distance,overlaps


def main():
    data=np.load(io.BytesIO(sys.stdin.buffer.read()))
    high,low=data['high'],data['low']
    def normals(tri):
        n=np.cross(tri[:,1]-tri[:,0],tri[:,2]-tri[:,0])
        return n/np.maximum(1e-16,np.linalg.norm(n,axis=1,keepdims=True))
    with Image.open(str(data['texture'])) as img:
        rgb=np.array(img.convert('RGB'))
    out,dist,overlap=paint(low,data['uv'],high,data['olduv'],normals(high),normals(low),
                           *tree(high),rgb,2048)
    covered=dist>=0
    assert covered.any() and overlap==0, ('overlapping target UV',overlap)
    # Extend the nearest painted chart through unused atlas space for mipmaps.
    indices=distance_transform_edt(~covered,return_distances=False,return_indices=True)
    out=out[tuple(indices)]
    target=Path(str(data['out']))
    Image.fromarray(out).save(target,quality=98,subsampling=0)
    print(json.dumps(dict(method='nearest high surface, normal-aware, bilinear sRGB albedo only',
                          size=[2048,2048],covered_texels=int(covered.sum()),unbaked_surface_texels=0,
                          overlapping_uv_texels=overlap,source_distance_p99=float(np.percentile(dist[covered],99)),
                          source_distance_max=float(dist.max()),lights=0)))

if __name__=='__main__':
    main()
