"""Constrain edge strain in the *written* file using a sparse fit on the four retained influences."""
# // 12-13 (QX-C, pet motion): Fit just the at-risk patches. Optimizing all actions together prevents a neck fix from breaking a different take.
import gc
import sys
from pathlib import Path
import numpy as np
from scipy.optimize import minimize
from scipy.sparse import csr_matrix
from qxc_check import OUT, edges, edge_length
from qxc_skin import write, put_cluster, update_skin, trim
from qwa_motion import Rig, channels, label, fbx, child


# // 12-13 (QX-C, pet motion): Use the FBX's exact take times, including sub-frame contacts on fast swings. 建议
def load(r):
    names=list(r.weights)
    blocks=[]
    tags=[]
    for name,take in r.takes.items():
        end=child(next(x for x in r.file.takes if x.props==[take.encode()]),b'LocalTime').props[1]*r.fps/fbx.SECOND
        times=np.unique(np.r_[np.arange(0,end,.25 if name=='run' else 1),end])
        world=r.world(channels(r.file,take,times))
        blocks.append(np.stack([world[b][:,:3]@np.linalg.inv(r.bind[b]) for b in names],axis=1))
        tags.extend((name,float(t)) for t in times)
    return np.concatenate(blocks).astype('f'),tags


def fit(r):
    mat,tags=load(r)
    # // 12-13 (QX-C, pet motion): Wide folds can fail the 0.5% share even with no individual tear. Tighten those takes only. 建议
    if '--crease' in sys.argv:
        from qxc_check import NEW
        risky={'P00':{'eat'},'P02':{'sleep',*NEW[:4]},'P06':{'tin_pop'}}[r.code]
        mat[[take in risky for take,_ in tags]]*=1.744/1.477
    pairs=edges(r)
    ref=edge_length(r.xyz,pairs)
    idle=r.points(channels(r.file,r.takes['idle'],[0]))[0]
    ref=np.maximum(ref,edge_length(idle,pairs))
    ok=ref>1.e-6
    pairs,ref=pairs[:,ok],ref[ok]
    xyz=np.c_[r.xyz,np.ones(len(r.xyz))]
    w=np.stack(list(r.weights.values()),1)
    seed=w.copy()
    # // 12-13 (QX-C, pet motion): Spare slots can only borrow neighbours from the same connected piece. 建议
    a,b=pairs
    adj=csr_matrix((1/ref,(a,b)),shape=(len(w),len(w)))
    adj+=adj.T
    support=np.argsort(-(w+1.e-9*(adj@w)),axis=1)[:,:4]
    keep=np.flatnonzero(np.any(abs(w[a]-w[b])>1.e-7,axis=1))
    active=set()
    touched=np.zeros(len(w),bool)
    def scan(idx):
        vert,remap=np.unique(pairs[:,idx],return_inverse=True)
        ab=remap.reshape(2,-1)
        skin=csr_matrix((w[vert,:,None]*xyz[vert,None,:]).reshape(len(vert),-1).astype('f'))
        worst=np.zeros(len(idx))
        frames=np.zeros(len(idx),int)
        for j in range(0,len(mat),48):
            block=mat[j:j+48]
            pts=(skin@block.transpose(1,3,0,2).reshape(w.shape[1]*4,-1)).reshape(len(vert),-1,3)
            d=pts[ab[0]]-pts[ab[1]]
            norms=np.einsum('ijk,ijk->ij',d,d)
            best=norms.argmax(1)
            values=norms[np.arange(len(norms)),best]
            change=values>worst
            frames[change]=j+best[change]
            worst[change]=values[change]
        return np.sqrt(worst)/ref[idx],frames
    # // 12-13 (QX-C, pet motion): Eliminate the largest coefficient. Each remaining variable moves the vertex by the difference of two skinned points. 建议
    for iteration in range(23 if '--crease' in sys.argv else 15):
        idx=keep if iteration==0 else np.flatnonzero(touched[a]|touched[b])
        scores,frames=scan(idx)
        peak=scores.argmax()
        bad=scores>1.744
        if iteration in (0,4,8,14) or not bad.any():
            print(r.path.stem,iteration,len(idx),int(bad.sum()),round(scores[peak],4),tags[frames[peak]],pairs[:,idx[peak]],flush=True)
        if not bad.any():break
        active.update(zip(idx[bad].tolist(),frames[bad].tolist()))
        edge,frame=np.array(sorted(active)).T
        ids=pairs[:,edge].T
        touched[ids]=True
        verts,rows=np.unique(ids,return_inverse=True)
        rows=rows.reshape(-1,2)
        pos=(mat[frame[:,None,None],support[ids]]@xyz[ids][:,:,None,:,None])[...,0]
        pos[:,1]*=-1
        pos/=ref[edge,None,None,None]
        base=pos[:,:,0].sum(1).ravel()
        data=(pos[:,:,1:]-pos[:,:,:1]).transpose(0,3,1,2).reshape(-1,6)
        cols=np.repeat((3*rows[:,:,None]+np.arange(3)).reshape(-1,6),3,axis=0)
        op=csr_matrix((data.ravel(),cols.ravel(),np.arange(0,data.size+1,6)),shape=(len(data),len(verts)*3))
        reverse=op.T.tocsr()
        initial=np.take_along_axis(w[verts],support[verts,1:],axis=1)
        original=np.take_along_axis(seed[verts],support[verts,1:],axis=1).ravel()
        def energy(x):
            # // 12-13 (QX-C, pet motion): Penalize only actual excess, never shorten valid edges to force a particular silhouette. 建议
            vec=(base+op@x).reshape(-1,3)
            length=np.linalg.norm(vec,axis=1)
            excess=np.maximum(0,length-1.67)
            diff=x-original
            over=np.maximum(0,x.reshape(-1,3).sum(1)-1)
            cost=excess@excess+.022*(diff@diff)+400*(over@over)
            grad=reverse@(vec*(excess/np.maximum(length,1.e-9))[:,None]).ravel()+.022*diff
            grad.reshape(-1,3)[:]+=400*over[:,None]
            return cost,2*grad
        result=minimize(energy,initial.ravel(),method='L-BFGS-B',jac=True,
                        bounds=[(0,1)]*len(original),options={'maxiter':185,'ftol':1.e-11})
        vals=result.x.reshape(-1,3)
        w[verts[:,None],support[verts]]=np.c_[np.maximum(0,1-vals.sum(1)),vals]
        w[verts]/=w[verts].sum(1)[:,None]
    assert np.isfinite(w).all() and (w>0).sum(1).max()<=4
    update_skin(r,w)
    for o in r.file.objects:
        if o.id==b'Deformer' and o.props[-1]==b'Cluster' and label(o) in r.weights:put_cluster(o,r.weights[label(o)])
    write(r.file,r.path)


# // 12-13 (QX-C, pet motion): A weight change can move the sole centroid. Pin the measured final contact to the original stride, not to the old weights. 建议
def contacts(r):
    from qxc_motion import plant,smooth,motion
    from qwa2_motion import sprint_phase,SPRINT
    for name in ('walk','run'):
        n=r.frames[name]
        ts=np.linspace(0,n,n*(4 if name=='run' else 2)+1)
        pose=channels(r.file,r.takes[name],ts)
        pts=r.points(pose)
        targets={}
        for i,(leg,idx,sole) in enumerate(r.paws):
            u=sprint_phase(r,ts/n,i) if name=='run' and r.code in SPRINT else ts/n
            travel,lift,_=r.gait(name,u,n,i)
            weight=1-smooth((lift-.010)/.044)
            target=pts[:,sole].mean(1)
            target[:,2]=pts[:,idx,2].min(1)
            desired=np.tile(r.xyz[sole].mean(0),(len(ts),1))
            desired[:,1]+=travel*r.h*r.sign
            target[:,:2]+=weight[:,None]*(desired[:,:2]-target[:,:2])
            target[:,2]=r.h*(lift+.0068)
            targets[leg[0]]=target
        del pts
        plant(r,pose,r.paws,targets)
        for v in pose.values():v[-1]=v[0]
        r.file.put(r.takes[name],ts,[dict(zip(pose,frame)) for frame in zip(*pose.values())])
    fit(r)
    for name in ('walk','run'):
        print(r.path.stem,name,motion.audit(r,name)['slip_cm'],flush=True)


# // 12-13 (QX-C, pet motion): Solve the residual speed error along the floor with the final skin held fixed. Bound every affected edge in the same solve. 建议
def support(r):
    from qxc_motion import smooth,motion
    from qwa2_motion import sprint_phase,SPRINT
    from scipy.optimize import linprog
    pairs=edges(r)
    idle=r.points(channels(r.file,r.takes['idle'],[0]))[0]
    ref=np.maximum(edge_length(idle,pairs),edge_length(r.xyz,pairs))
    joints=[n for leg,_,_ in r.paws for n in leg]
    target=np.zeros((len(r.xyz),len(joints)))
    for leg,_,_ in r.paws:
        for i,b in enumerate(leg):target[:,joints.index(b)]=sum(r.weights[n] for n in leg[i:] if n in r.weights)
    model=np.stack([target[sole].mean(0) for _,_,sole in r.paws])
    boundary=target[pairs[0]]-target[pairs[1]]
    use=np.logical_and(np.any(boundary!=0,axis=1),ref>1.e-6)
    boundary,pairs,ref=boundary[use],pairs[:,use],ref[use]
    for name in ('walk','run'):
        n=r.frames[name]
        ts=np.linspace(0,n,n*(4 if name=='run' else 2)+1)
        pose=channels(r.file,r.takes[name],ts)
        pts=r.points(pose)
        goals=[]
        for i,(leg,idx,sole) in enumerate(r.paws):
            u=sprint_phase(r,ts/n,i) if name=='run' and r.code in SPRINT else ts/n
            travel,lift,_=r.gait(name,u,n,i)
            gap=r.xyz[sole,1].mean()+travel*r.sign*r.h-pts[:,sole,1].mean(1)
            goals.append((gap-np.mean(gap[lift<.002]))*(1-smooth((lift-.004)/.025))*.84)
        nd=len(joints)
        corrections=[]
        for points,goal in zip(pts,np.stack(goals,axis=1)):
            edge=points[pairs[0]]-points[pairs[1]]
            max_y=np.sqrt(np.maximum(0,(1.778*ref)**2-edge[:,0]**2-edge[:,2]**2))
            limit=.016*r.h
            near=(max_y-abs(edge[:,1]))<limit*np.abs(boundary).sum(1)
            B=boundary[near]
            y=edge[near,1]
            # // 12-13 (QX-C, pet motion): Prefer distributed small shifts over stretching a single ankle. The slack penalizes residual skating. 建议
            m=len(goal)
            A=np.vstack((np.c_[model,-np.eye(m)],np.c_[-model,-np.eye(m)],
                         np.c_[B,np.zeros((len(B),m))],np.c_[-B,np.zeros((len(B),m))]))
            ub=np.r_[goal,-goal,max_y[near]-y,max_y[near]+y]
            aug=np.vstack((np.c_[A,np.zeros((len(A),1))],np.c_[np.eye(nd),np.zeros((nd,m)),-np.ones(nd)],
                           np.c_[-np.eye(nd),np.zeros((nd,m)),-np.ones(nd)]))
            res=linprog(np.r_[np.zeros(nd),np.ones(m),.035],A_ub=aug,b_ub=np.r_[ub,np.zeros(2*nd)],
                        bounds=[(-limit,limit)]*nd+[(0,None)]*(m+1),method='highs',options={'threads':1})
            corrections.append(res.x[:nd] if res.success else np.zeros(nd))
        world=r.world(pose)
        for b,v in zip(joints,np.stack(corrections).T):
            r.shift(pose,b,np.stack((v*0,v,v*0),1),world)
        for v in pose.values():v[-1]=v[0]
        diff=edge_length(r.points(pose),pairs)/ref
        assert diff.max()<1.801,diff.max()
        r.file.put(r.takes[name],ts,[dict(zip(pose,frame)) for frame in zip(*pose.values())])
        print(r.path.stem,name,motion.audit(r,name)['slip_cm'],diff.max(),flush=True)
    write(r.file,r.path)


if __name__=='__main__':
    for path in sorted((OUT/'after').glob('P*.fbx')):
        if len(sys.argv)==1 or path.stem in sys.argv[1:]:
            (support if '--support' in sys.argv else contacts if '--contact' in sys.argv else fit)(Rig(path))
            gc.collect()
