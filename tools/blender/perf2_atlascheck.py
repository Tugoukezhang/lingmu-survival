"""Read original chart ownership at every native-resolution texel and audit UV borders."""
from collections import defaultdict
import numpy as np
from numba import njit
from PIL import Image,ImageDraw,ImageFont
from perf_collapse import edge_tables


@njit
def raster(tris, groups, canvas, own, original, check):
    foreign=0
    size=canvas.shape[0]
    for i in range(len(tris)):
        a,b,c=tris[i]*size
        dx,dy=b-a
        ex,ey=c-a
        det=dx*ey-dy*ex
        if abs(det)<1e-15: continue
        for y in range(max(0,int(np.ceil(min(a[1],b[1],c[1])-.5))),min(size,int(np.floor(max(a[1],b[1],c[1])-.5))+1)):
            for x in range(max(0,int(np.ceil(min(a[0],b[0],c[0])-.5))),min(size,int(np.floor(max(a[0],b[0],c[0])-.5))+1)):
                xx,yy=x+.5-a[0],y+.5-a[1]
                s,t=(xx*ey-yy*ex)/det,(dx*yy-dy*xx)/det
                if min(s,t,1.-s-t)>=-1e-12:
                    if check and original[y,x]>=0 and own[y,x]!=groups[i]:
                        foreign+=1
                    canvas[y,x]=groups[i]
    return foreign


@njit
def free_sliver(a,b,c,group,owner):
    # Only this triangle can be added/removed by shortening a boundary chain.
    size=owner.shape[0]
    a,b,c=a*size,b*size,c*size
    dx,dy=b-a
    ex,ey=c-a
    det=dx*ey-dy*ex
    if abs(det)<1e-15:return True
    for y in range(max(0,int(np.ceil(min(a[1],b[1],c[1])-.5))),min(size,int(np.floor(max(a[1],b[1],c[1])-.5))+1)):
        for x in range(max(0,int(np.ceil(min(a[0],b[0],c[0])-.5))),min(size,int(np.floor(max(a[0],b[0],c[0])-.5))+1)):
            xx,yy=x+.5-a[0],y+.5-a[1]
            s,t=(xx*ey-yy*ex)/det,(dx*yy-dy*xx)/det
            if min(s,t,1.-s-t)>=-1e-12 and owner[y,x]>=0 and owner[y,x]!=group:
                return False
    return True


def native_owner(uv, groups, size):
    canvas=np.full((size,size),-1,np.int32)
    raster(uv,groups,canvas,canvas,canvas,False)
    return canvas


def boundary_rows(faces, ui, groups, stride):
    edges,_,seam,_=edge_tables(faces,ui)
    count=int(faces.max())+1
    left,right=faces.ravel(),np.roll(faces,-1,axis=1).ravel()
    keys=np.minimum(left,right)*count+np.maximum(left,right)
    keep=np.isin(keys,edges[seam,0]*count+edges[seam,1])
    a=left*stride+ui.ravel()
    b=right*stride+np.roll(ui,-1,axis=1).ravel()
    return set(zip(groups.repeat(3)[keep].tolist(),np.minimum(a,b)[keep].tolist(),np.maximum(a,b)[keep].tolist()))


def border_audit(f,ui,h,iu,g,gg,uv,size):
    stride=len(uv)
    old=boundary_rows(f,ui,g,stride)
    new=boundary_rows(h,iu,gg,stride)
    links=defaultdict(set)
    for c,a,b in old:
        links[c,a].add(b);links[c,b].add(a)
    anchors={(c,v) for c,a,b in new for v in (a,b)}
    visited=set()
    found=set()
    peak=0.
    for c,start in anchors:
        for following in links[c,start]:
            edge=(c,min(start,following),max(start,following))
            if edge in visited: continue
            path=[start,following]
            visited.add(edge)
            while (c,path[-1]) not in anchors:
                exits=links[c,path[-1]]-{path[-2]}
                if len(exits)!=1: raise ValueError(('lost chart junction',c,path[-1]))
                end=exits.pop()
                edge=(c,min(path[-1],end),max(path[-1],end))
                if edge in visited: raise ValueError('closed border without a retained anchor')
                visited.add(edge)
                path.append(end)
            end=path[-1]
            found.add((c,min(start,end),max(start,end)))
            if len(path)>2:
                pts=uv[np.asarray(path)%stride]
                ab=pts[-1]-pts[0]
                t=np.clip((pts-pts[0])@ab/max(1e-30,ab@ab),0,1)
                d=np.linalg.norm(pts-pts[0]-t[:,None]*ab,axis=1)
                peak=max(peak,float(d.max()*size))
    assert visited==old and found==new,('boundary correspondence',len(old-visited),len(found^new))
    assert peak<=3+1e-6, peak
    return dict(max_border_deviation_texels=peak,retained_border_vertex_slide_texels=0,
                original_chart_border_edges=len(old),reduced_chart_border_edges=len(new))


def chain_floor(f,ui,g,uv,protected):
    """Lower bound for the B01 chart-junction topology with a 3-texel sliding allowance."""
    edges,count,seams,_=edge_tables(f,ui)
    adj=defaultdict(set)
    for a,b in edges[seams].tolist():adj[a].add(b);adj[b].add(a)
    forced=set(f[protected].ravel().tolist())|{a for a,v in adj.items() if len(v)!=2}
    force_count=len(forced)
    stride=len(uv)
    sides=defaultdict(lambda:defaultdict(set))
    for c,a,b in boundary_rows(f,ui,g,stride):
        v,u=divmod(a,stride);w,t=divmod(b,stride)
        sides[min(v,w),max(v,w)][c].add((u,t) if v<=w else (t,u))
    visited=set();extra=0
    for start in forced:
        for v in adj.get(start,()):
            edge=(min(start,v),max(start,v))
            if edge in visited:continue
            visited.add(edge);path=[start,v]
            while path[-1] not in forced:
                n,=adj[path[-1]]-{path[-2]}
                visited.add((min(n,path[-1]),max(n,path[-1])));path.append(n)
            if len(path)<3 or path[0]==path[-1] or len(path)>100:continue
            common=None
            for a,b in zip(path,path[1:]):
                cur=sides[min(a,b),max(a,b)]
                labels={c for c,s in cur.items() if len(s)==1}
                common=labels if common is None else common&labels
            tracks=[]
            for c in common:
                trace=[]
                for a,b in zip(path,path[1:]):
                    u,v=next(iter(sides[min(a,b),max(a,b)][c]))
                    if a>b:u,v=v,u
                    if trace and trace[-1]!=u:break
                    if not trace:trace.append(u)
                    trace.append(v)
                if len(trace)==len(path):tracks.append(uv[trace]*4096)
            if not tracks:continue
            # Each new chord endpoint can move 3 texels. Its old endpoint
            # chord is therefore within 6 of every represented source sample.
            best=list(range(len(path)))
            for j in range(2,len(path)):
                for i in range(j-1):
                    if best[i]+1>=best[j]:continue
                    for t in tracks:
                        ab=t[j]-t[i];off=t[i:j+1]-t[i]
                        s=np.clip(off@ab/max(ab@ab,1e-30),0,1)
                        if np.max(np.linalg.norm(off-s[:,None]*ab,axis=1))>6.000001:break
                    else:best[j]=best[i]+1
            extra+=best[-1]-1
    min_vertices=force_count+extra
    floor=max(len(protected),len(f)-2*(len(np.unique(f))-min_vertices))
    return dict(b01_junctions_and_exact_face_vertex_count=force_count,additional_required_chain_bends=extra,
                lower_bound_triangles_with_b01_junctions_and_3texel_sliding=floor)


def verify_render(asset,uv,ui,iu,chart,ancestry,size,folder,border):
    orig=uv[ui]
    candidate=uv[iu]
    old=native_owner(orig,chart,size)
    new=np.full_like(old,-1)
    stamp=np.full_like(old,-1)
    gc=chart[ancestry]
    assert np.array_equal(np.unique(chart),np.unique(gc))
    oldsort=chart.argsort(kind='stable');newsort=gc.argsort(kind='stable')
    oldgroups=np.split(oldsort,np.flatnonzero(np.diff(chart[oldsort]))+1)
    newgroups=np.split(newsort,np.flatnonzero(np.diff(gc[newsort]))+1)
    foreign=0
    for a,b in zip(oldgroups,newgroups):
        raster(orig[a],chart[a],stamp,stamp,old,False)
        foreign+=raster(candidate[b],gc[b],new,stamp,old,True)
    assert foreign==0, (asset,'foreign chart samples',foreign)
    lost=(old>=0)&(new<0)
    added=(new>=0)&(old<0)
    field=np.zeros(old.shape,np.uint8)
    field[old>=0]=1;field[lost]=2;field[added]=3
    cell=314
    gap=14
    tile=128
    by,bx=np.unravel_index((lost|added).reshape(size//tile,tile,size//tile,tile).sum((1,3)).argmax(),(size//tile,size//tile))
    x,y=bx*tile,by*tile
    sample=field[y:y+tile,x:x+tile]
    colors=np.array([(239,240,233),(78,130,132),(200,90,69),(236,173,66)],np.uint8)
    sheet=Image.new('RGB',(3*cell+4*gap,cell+143),(247,246,240));pen=ImageDraw.Draw(sheet)
    def font(n):return ImageFont.truetype('C:/Windows/Fonts/msyh.ttc',n)
    pen.text((gap,6),asset+'   UV 边界检查',fill='#283d41',font=font(22))
    pen.text((gap,40),f'{size} × {size}    原 UV 岛 {len(oldgroups):,}    跨岛取样 {foreign}    边界最大偏差 {border:.3f} 纹素',fill='#283d41',font=font(15))
    for i,(a,title) in enumerate(((field[::-5,::5],'全图'),((old[y:y+tile,x:x+tile][::-1]>=0).astype(np.uint8),'原件局部'),(sample[::-1],'候选局部'))):
        xx=gap+i*(cell+gap)
        pen.text((xx,66),title,fill='#283d41',font=font(15))
        sheet.paste(Image.fromarray(colors[a]).resize((cell,cell),Image.Resampling.NEAREST),(xx,92))
    pen.rectangle((gap+x/size*cell,92+(1-(y+tile)/size)*cell,gap+(x+tile)/size*cell,92+(1-y/size)*cell),outline='#222222',width=2)
    for i,label in enumerate(('保留',f'退出覆盖 {lost.sum():,}',f'进入原留白 {added.sum():,}')):
        xx=gap+i*(cell+gap)
        pen.rectangle((xx,cell+110,xx+14,cell+124),fill=tuple(colors[i+1]))
        pen.text((xx+20,cell+106),label,fill='#283d41',font=font(15))
    sheet.save(folder/'uv_check.png')
    return dict(atlas_size=[size,size],original_islands=len(oldgroups),retained_islands=len(newgroups),
                original_covered_texels=int((old>=0).sum()),candidate_covered_texels=int((new>=0).sum()),
                lost_coverage_texels=int(lost.sum()),new_padding_texels=int(added.sum()),foreign_island_texels=foreign)


@njit
def centre_motion(poses,f,original,h,new,chart,anc,sort,offsets):
    """Evaluate every centre on its own source chart, including newly used gutter texels."""
    low,high=np.empty((len(f),2)),np.empty((len(f),2))
    for i in range(len(f)):
        for k in range(2):
            low[i,k]=min(original[i,0,k],original[i,1,k],original[i,2,k])
            high[i,k]=max(original[i,0,k],original[i,1,k],original[i,2,k])
    drift=np.zeros(len(h));outside=np.zeros(len(h));matches=np.full(len(h),-1,np.int64)
    for i in range(len(h)):
        ref=anc[i]
        if np.all(f[ref]==h[i]) and np.all(original[ref]==new[i]):
            matches[i]=ref
            continue
        p=(new[i,0]+new[i,1]+new[i,2])/3
        centre=(poses[0,h[i,0]]+poses[0,h[i,1]]+poses[0,h[i,2]])/3
        c=chart[ref]
        best=1e10;world=1e10;ww0=0.;ww1=0.
        for j in sort[offsets[c]:offsets[c+1]]:
            if p[0]<low[j,0]-.000735 or p[1]<low[j,1]-.000735 or p[0]>high[j,0]+.000735 or p[1]>high[j,1]+.000735:continue
            u=original[j,1]-original[j,0];v=original[j,2]-original[j,0];off=p-original[j,0]
            det=u[0]*v[1]-u[1]*v[0]
            if abs(det)<1e-20:continue
            s=(off[0]*v[1]-off[1]*v[0])/det;t=(u[0]*off[1]-u[1]*off[0])/det
            d=0.
            if min(s,t,1-s-t)<-1e-9:
                d=1e10
                for e in range(3):
                    k=(e+1)%3;ab=original[j,k]-original[j,e];vec=p-original[j,e]
                    along=min(1.,max(0.,(vec@ab)/max(1e-30,ab@ab)))
                    ed=vec-along*ab;sq=ed@ed
                    if sq<d:
                        d=sq
                        s=(1-along if e==1 else 0.)+(along if k==1 else 0.)
                        t=(1-along if e==2 else 0.)+(along if k==2 else 0.)
            if d>best+1e-20:continue
            w0=1-s-t
            xyz=poses[0,f[j,0]]*w0+poses[0,f[j,1]]*s+poses[0,f[j,2]]*t-centre
            wd=xyz@xyz
            if d<best-1e-20 or wd<world:
                best,world,ww0,ww1,matches[i]=d,wd,w0,s,j
        j=matches[i]
        if j<0:continue
        outside[i]=np.sqrt(best)*4096
        w2=1-ww0-ww1
        base=centre-poses[0,f[j,0]]*ww0-poses[0,f[j,1]]*ww1-poses[0,f[j,2]]*w2
        for frame in range(1,len(poses)):
            lowpos=(poses[frame,h[i,0]]+poses[frame,h[i,1]]+poses[frame,h[i,2]])/3
            delta=lowpos-poses[frame,f[j,0]]*ww0-poses[frame,f[j,1]]*ww1-poses[frame,f[j,2]]*w2-base
            drift[i]=max(drift[i],np.sqrt(delta@delta))
    return matches,outside,drift
