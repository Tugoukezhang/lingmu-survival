"""Keep both real paws ahead of the muzzle in the phone camera. Run on the final fitted skin."""
# // 12-13 (QX-C, pet motion): A single distributed reach for the four linked actions keeps their shared end poses identical. 建议
from qxc_motion import *
from qxc_skin import write
from scipy.optimize import linprog


def reach(r):
    groups=hands(r)
    reach,raise_by={'P00':(.098,-.017),'P02':(.063,.018),'P03':(.029,.016),'P04':(.024,.010),
                    'P05':(.018,.012),'P06':(.116,.024)}[r.code]
    direction=r.h*np.array([0,r.sign*reach,raise_by])
    pairs=edges(r)
    idle=r.points(channels(r.file,r.takes['idle'],[0]))[0]
    ref=np.maximum(edge_length(idle,pairs),edge_length(r.xyz,pairs))
    joints=[b for leg,_,_ in groups for b in leg]
    influence=np.zeros((len(r.xyz),len(joints)))
    for leg,_,_ in groups:
        for i,b in enumerate(leg):influence[:,joints.index(b)]=sum(r.weights[n] for n in leg[i:] if n in r.weights)
    effect=np.stack([influence[pts].mean(0) for _,_,pts in groups])
    difference=influence[pairs[0]]-influence[pairs[1]]
    keep=np.any(difference!=0,axis=1)&(ref>1.e-6)
    difference,pairs,ref=difference[keep],pairs[:,keep],ref[keep]
    lo=np.full(len(ref),-np.inf)
    hi=np.full(len(ref),np.inf)
    tracks={}
    for name in NEW[:4]:
        take=r.takes[name]
        ts=np.array(max((child(c,b'KeyTime').props[0] for (b,_,_),c in r.file.channels(take).items() if b in r.parent),key=len))*r.fps/fbx.SECOND
        t=ts/ts[-1]
        pose=channels(r.file,take,ts)
        fade=1-smooth((t-.08)/.92) if name=='tin_tuck' else smooth(t/.32) if name=='tin_pop' else np.ones_like(t)
        tracks[take]=ts,pose,fade
        for i,p in enumerate(r.points(pose)):
            if fade[i]<=0:continue
            edge=p[pairs[0]]-p[pairs[1]]
            d=direction*fade[i]
            a=d@d
            b=edge@d
            c=np.sum(edge*edge,1)-(1.777*ref)**2
            root=np.sqrt(np.maximum(0,b*b-a*c))
            lo=np.maximum(lo,np.minimum(0,(-b-root)/a))
            hi=np.minimum(hi,np.maximum(0,(-b+root)/a))
    # // 12-13 (QX-C, pet motion): Share motion across the shoulder, elbow and wrist while protecting the same edge limits as the ground solve. 建议
    n=len(joints)
    A=np.vstack((np.c_[difference,np.zeros(len(lo))],np.c_[-difference,np.zeros(len(lo))],
                 np.c_[effect,-np.ones(2)],np.c_[-effect,np.ones(2)]))
    result=linprog(np.r_[np.zeros(n),-1],A_ub=A,b_ub=np.r_[hi,-lo,np.zeros(4)],
                   bounds=[(0,.52)]*n+[(0,1)],method='highs',options={'threads':1})
    assert result.success
    for take,(ts,pose,fade) in tracks.items():
        world=r.world(pose)
        for b,v in zip(joints,result.x):r.shift(pose,b,fade[:,None]*direction*v,world)
        r.file.put(take,ts,[dict(zip(pose,frame)) for frame in zip(*pose.values())])
    print(r.path.stem,'pad shift / H',np.round(direction*result.x[-1]/r.h,4),flush=True)
    write(r.file,r.path)


if __name__=='__main__':
    for path in sorted((OUT/'after').glob('P*.fbx')):
        if len(sys.argv)==1 or path.stem in sys.argv[1:] or path.stem[:3] in sys.argv[1:]:
            reach(Rig(path))
            gc.collect()
