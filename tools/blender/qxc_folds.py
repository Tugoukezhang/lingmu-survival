"""Relieve broad creases with bounded motion in the nullspace of planted contacts."""
# // 12-13 (QX-C, pet motion): Keep all skin weights fixed. Translate neighbouring joint pivots in world space, cancelling the difference on their children.
import gc
import sys
from scipy.optimize import minimize
from scipy.linalg import null_space
from qxc_motion import *
from qxc_skin import write


def soften(r,subframes=False):
    # // 12-13 (QX-C, pet motion): Protect crease width as well as the longest edge. Preserve exact timing, the lowest support vertex and the centre of each pad. 建议
    pairs=edges(r)
    idle=r.points(channels(r.file,r.takes['idle'],[0]))[0]
    ref=np.maximum(edge_length(idle,pairs),edge_length(r.xyz,pairs))
    names=list(r.weights)
    w=np.stack(list(r.weights.values()),1)
    diff=w[pairs[0]]-w[pairs[1]]
    idx=(ref>1.e-6)&(np.max(abs(diff),1)>1.e-7)
    total=len(ref)
    pairs,coeff=pairs[:,idx],diff[idx]/ref[idx,None]
    ref=ref[idx]
    groups=hands(r)
    for key in {'P03':['run','walk',*NEW[:4]],'P04':['run','box_01','swim','tin_pop'],'P05':['run','walk']}[r.code]:
        if subframes and key!='run':continue
        take=r.takes[key]
        ts=np.array(max((child(c,b'KeyTime').props[0] for (b,_,_),c in r.file.channels(take).items() if b in r.parent),key=len))*r.fps/fbx.SECOND
        pose=channels(r.file,take,ts)
        world=r.world(pose)
        points=r.points(pose)
        offsets=np.zeros((len(ts),len(names),3))
        before=0
        for i,p in enumerate(points):
            x=(p[pairs[0]]-p[pairs[1]])/ref[:,None]
            norm=np.linalg.norm(x,axis=1)
            before=max(before,np.sum(norm>1.5)/total)
            # // 12-13 (QX-C, pet motion): Some quarter-frame plants are wider than their surrounding half-frame samples. Keep the pad centre fixed. 建议
            if subframes and (abs(2*ts[i]-round(2*ts[i]))<.01 or np.sum(norm>1.5)/total<=.005):continue
            if np.sum(norm>1.40)/total<.002:continue
            fixed=[]
            for b in (r.root,r.head,r.spine):
                # // 12-13 (QX-C, pet motion): Let the bear settle onto both feet during double support without fixing its pelvis in mid-air.
                if b==r.root and (subframes or (r.code=='P05' and key=='walk')):continue
                if b in names:fixed.append(np.eye(len(names))[names.index(b)])
            for leg,idx,pad in r.paws:
                if key.startswith('tin') and not r.reverse and leg in r.legs[:2]:continue
                v=idx[np.argmin(p[idx,2])]
                if p[v,2]<=.012*r.h or key not in ('walk','run'):
                    fixed.append(w[pad].mean(0))
                    if not subframes and (r.code!='P05' or key!='walk'):fixed.append(w[v])
            if key.startswith('tin') and r.reverse:
                for leg,idx,pad in groups:fixed.append(w[pad].mean(0))
            N=null_space(np.stack(fixed))
            dx=coeff@N
            # // 12-13 (QX-C, pet motion): Include the neighbours of every fold. Add a high penalty for floor entry on a previously free swing. 建议
            near=(norm+np.linalg.norm(dx,axis=1)*.10*r.h)>1.38
            A=dx[near]
            base=x[near]
            low=(p[:,2]<.06*r.h)&(key in ('walk','run'))
            clearance=np.maximum(0,p[low,2]-.013*r.h)
            support=w[low]@N
            # // 12-13 (QX-C, pet motion): Precondition the small dense problem so that one short UV-seam edge cannot dominate a whole limb. 建议
            penalty=(110. if key.startswith('tin') and not r.reverse else 13.)/r.h
            gram=A.T@A+np.eye(A.shape[1])*penalty
            normed=np.linalg.inv(np.linalg.cholesky(gram)).T
            A=A@normed
            support=support@normed
            def loss(z):
                offset=z.reshape(-1,3)
                current=base+A@offset
                size=np.linalg.norm(current,axis=1)
                excess=np.maximum(0,size-1.41)
                severe=np.maximum(0,size-1.68)
                floor=np.minimum(0,clearance+support@offset[:,2])
                distance=normed@offset
                value=excess@excess+55*(severe@severe)+penalty*np.sum(distance**2)+2.e5*(floor@floor)
                grad=A.T@(current*((excess+55*severe)/np.maximum(size,1.e-9))[:,None])+penalty*normed.T@distance
                grad[:,2]+=2.e5*(support.T@floor)
                return value,2*grad.ravel()
            res=minimize(loss,np.zeros(N.shape[1]*3),method='L-BFGS-B',jac=True,options={'maxiter':72,'ftol':1.e-9})
            delta=N@normed@res.x.reshape(-1,3)
            factor=min(1,.094*r.h/(np.linalg.norm(delta,axis=1).max()+1.e-10))
            shift=coeff@delta
            for _ in range(8):
                if np.linalg.norm(x+factor*shift,axis=1).max()<1.791:break
                factor*=.7
            offsets[i]=factor*delta
        if before<=.0044:continue
        shift={b:offsets[:,i] for i,b in enumerate(names)}
        zero=np.zeros((len(ts),3))
        for b,parent in r.parent.items():
            change=shift.get(b,zero)-shift.get(parent,zero)
            if np.any(change):r.shift(pose,b,change,world)
            if key in motion.LOOPS:pose[b][-1]=pose[b][0]
        ratio=edge_length(r.points(pose),pairs)/ref
        print(r.path.stem,key,'share',round(before*100,3),'->',round(np.max(np.sum(ratio>1.5,1))/total*100,3),'max',round(float(ratio.max()),4),flush=True)
        assert ratio.max()<1.801
        r.file.put(take,ts,[dict(zip(pose,frame)) for frame in zip(*pose.values())])
        del points
    write(r.file,r.path)


if __name__=='__main__':
    for path in sorted((OUT/'after').glob('P*.fbx')):
        if path.stem in sys.argv[1:] or path.stem[:3] in sys.argv[1:]:
            soften(Rig(path),'--subframes' in sys.argv)
            gc.collect()
