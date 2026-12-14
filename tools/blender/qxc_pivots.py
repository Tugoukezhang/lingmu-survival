"""Keep animated translations on limb joints in round-trip importers."""
# // 12-13 (QX-C, pet motion): Blender welds adjacent head/tail pivots and silently drops the child's authored translation.
from array import array
import gc
import sys
import numpy as np
from qwa_motion import Rig, channels, child, fbx, label, rot
from qxc_motion import hands
from qxc_check import OUT
from qxc_skin import write


# // 12-13 (QX-C, pet motion): Stagger limb origins by 0.01% of H. Post-translate the bind and animation equally, so skinning cancels the offset. 建议
def release(r):
    a=r.file
    delta={'Armature':np.zeros(3)}
    delta.update((b,np.zeros(3)) for b in r.parent)
    for chain,_,_ in r.paws+(hands(r) if r.reverse else []):
        for b in chain[1::2]:
            delta[b][0]=.0001*r.h
    assert any(d[0] for d in delta.values())
    ids={a.models[b].props[0]:b for b in r.parent}
    def pivot(b):
        mat=np.eye(4)
        mat[:3,3]=delta[b]
        return mat
    def change(value,b,inverse=False):
        m=np.array(value.props[0]).reshape(4,4).T
        m=np.linalg.inv(pivot(b))@m if inverse else m@pivot(b)
        value.props[0]=array('d',m.T.ravel())
    for obj in a.objects:
        if obj.id==b'Pose':
            for e in obj.elems:
                if e.id==b'PoseNode' and child(e,b'Node').props[0] in ids:
                    change(child(e,b'Matrix'),ids[child(e,b'Node').props[0]])
        if obj.id==b'Deformer' and obj.props[-1]==b'Cluster':
            b=label(obj)
            change(child(obj,b'Transform'),b,True)
            change(child(obj,b'TransformLink'),b)
    def compensation(b,trs):
        return (rot(trs[...,1,:])@(trs[...,2,:]*delta[b])[...,None])[...,0]-delta[r.parent[b]]
    for b in r.parent:
        if not (delta[b][0] or delta[r.parent[b]][0]):continue
        item=next(p for p in child(a.models[b],b'Properties70').elems if p.props[0]==b'Lcl Translation')
        item.props[4:]=(r.rest[b][0]+compensation(b,r.rest[b])).tolist()
    for take in r.takes.values():
        curves=a.channels(take)
        times=np.array(max((child(c,b'KeyTime').props[0] for (b,_,_),c in curves.items() if b in r.parent),key=len))
        times=times*r.fps/fbx.SECOND
        pose=channels(a,take,times)
        for b in r.parent:pose[b][:,0]+=compensation(b,pose[b])
        a.put(take,times,[dict(zip(pose,frame)) for frame in zip(*pose.values())])
    write(a,r.path)
    print('Released',r.path.stem,flush=True)


if __name__=='__main__':
    for path in sorted((OUT/'after').glob('P*.fbx')):
        if len(sys.argv)==1 or path.stem in sys.argv[1:] or path.stem[:3] in sys.argv[1:]:
            release(Rig(path))
            gc.collect()
