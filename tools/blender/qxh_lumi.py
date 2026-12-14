"""python -B tools/blender/qxh_lumi.py <io_scene_fbx> B03
Verify the idle on the real FBX, including all four weights. No Blender scene, Unity import or mesh rewrite.
"""
# // 12-13 (QX-H, characters): Check the silhouette at ceremony scale and intersect triangles, not just nearby vertices. 建议
from hashlib import sha256
import numpy as np
from scipy.spatial import cKDTree
from qxh_people import (AnimationFile, CHECK, FOLDER, Motion, SIDES, child, label, pos,
                        local, turn, R, encode_bin, encode_element, fit_clothes)


def cuts(a, b):
    # // 12-13 (QX-H, characters): Test each triangle edge against the opposing triangle, excluding coplanar touches. 建议
    e, f = b[:,1]-b[:,0], b[:,2]-b[:,0]
    def dot(p,q):
        return np.sum(p*q,axis=1)
    hit = np.zeros(len(a),bool)
    for i in range(3):
        d = a[:,i-1]-a[:,i]
        p = np.cross(d,f)
        det = dot(e,p)
        t = a[:,i]-b[:,0]
        q = np.cross(t,e)
        good = abs(det)>1e-13
        det[~good] = 1
        u,v,h = dot(t,p)/det, dot(d,q)/det, dot(f,q)/det
        hit |= good & (h>0) & (h<1) & (u>=0) & (v>=0) & (u+v<=1)
    return hit


def intersections(a,b):
    # // 12-13 (QX-H, characters): Cull disjoint boxes before testing the few candidate pairs at the cuff and waist.
    a0,a1 = a.min(1),a.max(1)
    b0,b1 = b.min(1),b.max(1)
    ok = (b0<=a1.max(0)).all(1)&(b1>=a0.min(0)).all(1)
    if not ok.any():
        return 0
    b0,b1,b = b0[ok],b1[ok],b[ok]
    ok = (a0<=b1.max(0)).all(1)&(a1>=b0.min(0)).all(1)
    a0,a1,a = a0[ok],a1[ok],a[ok]
    if not len(a):
        return 0
    bound = np.max(b1-b0,axis=1).max()
    neighbors = cKDTree((b0+b1)*.5).query_ball_point((a0+a1)*.5,(bound+(a1-a0).max(1))*.5,p=np.inf)
    i = np.repeat(np.arange(len(a)),[len(ns) for ns in neighbors])
    if not len(i):
        return 0
    j = np.concatenate(neighbors).astype(int)
    ok = (a0[i]<=b1[j]).all(1)&(a1[i]>=b0[j]).all(1)
    a,b = a[i[ok]],b[j[ok]]
    return np.count_nonzero(cuts(a,b)|cuts(b,a))


def check(fb, take='Armature|idle'):
    # // 12-13 (QX-H, characters): Use the authored hierarchy, cluster bind transforms and animated volume helpers at every key. 建议
    m = Motion(fb,take)
    mesh = next(o for o in fb.objects if o.id == b'Geometry')
    xyz = np.asarray(child(mesh,b'Vertices').props[0]).reshape(-1,3)
    tri = np.array(child(mesh,b'PolygonVertexIndex').props[0]).reshape(-1,3)
    tri[tri<0] = ~tri[tri<0]
    parts = []
    torso,cuff = np.zeros((2,len(xyz)))
    for cl in fb.objects:
        if cl.id!=b'Deformer' or cl.props[2]!=b'Cluster' or not any(e.id==b'Indexes' for e in cl.elems):
            continue
        k = label(cl)
        ii = np.asarray(child(cl,b'Indexes').props[0])
        w = np.asarray(child(cl,b'Weights').props[0])
        bind = np.array(child(cl,b'Transform').props[0]).reshape(4,4).T
        rot = m.rotation(k).as_matrix()*m.track(k,2)[:,None,:]
        parts.append((ii,w[:,None],xyz[ii]@bind[:3,:3].T+bind[:3,3],rot,pos(m,k)))
        if k in ('Hips','Spine','Chest','UpperChest','QXHem','QXStrap') or 'UpperLeg' in k or k.startswith('hip_vol'):
            torso[ii] += w
        if any(t in k for t in ('LowerArm','elbow_vol','Hand','Index','Middle','Pinky','Thumb','Ring')):
            cuff[ii] += w
    body = tri[(torso[tri]>.5).all(1)]
    sleeves = tri[(cuff[tri]>.5).all(1)]
    assert len(body) and len(sleeves)
    i,j = tri.ravel(),np.roll(tri,1,axis=1).ravel()
    rest = np.linalg.norm(xyz[i]-xyz[j],axis=1)
    high = 0
    gap = []
    hits = []
    for f in range(len(m.t)):
        pts = np.zeros_like(xyz)
        for ii,w,v,rot,loc in parts:
            pts[ii] += w*(v@rot[f].T+loc[f])
        high = max(high,(np.linalg.norm(pts[i]-pts[j],axis=1)/np.maximum(rest,1e-8)).max())
        hits.append(intersections(pts[sleeves],pts[body]))
        gap.append(cKDTree(pts[torso>.5]).query(pts[cuff>.5])[0].min()*1300)
    spread = []
    for side,_,_ in SIDES:
        d = pos(m,side+'Hand')-pos(m,side+'UpperArm')
        spread.append(np.degrees(np.arctan2(abs(d[:,0]),-d[:,2])))
    print(take,len(m.t),'keys',len(sleeves),'sleeve faces',len(body),'body faces',
          'crossed keys',np.count_nonzero(hits),'max pairs',max(hits),'min vertex mm',round(min(gap),3),
          'at',np.argmin(gap),'spread max',round(np.max(spread),2),'edge max',round(high,3),flush=True)
    return sum(hits),min(gap),np.max(spread),high

# // 12-13 (QX-H, characters): Carry the elbow out in front of the bodice, let the forearm drop towards the skirt, rotate the volume helpers with the joints. 建议
def adjust(fb, take, sx,sy,fx=0,fz=0,clav=0):
    m = Motion(fb,take)
    for side,suffix,sign in SIDES:
        parent = m.rotation(side+'Shoulder')
        if clav:
            # // 12-13 (QX-H, characters): Share forward reach with the clavicle to clear the dress without reopening the A pose. 建议
            offset=R.from_euler('z',-sign*clav,degrees=True)
            parent=offset*parent
            turn(m,side+'Shoulder',m.rotation('UpperChest').inv()*parent)
        for bone,helper,angles in [('UpperArm','shoulder_vol',[sx,-sy*sign,0]), ('LowerArm','elbow_vol',[fx,0,-fz*sign])]:
            if not any(angles):
                continue
            name = side+bone
            desired = R.from_euler('xyz',angles,degrees=True)*m.rotation(name)
            new = parent.inv()*desired
            correction = new*local(m,name).inv()
            turn(m,helper+suffix,R.from_rotvec(correction.as_rotvec()*.5)*local(m,helper+suffix))
            turn(m,name,new)
            parent = desired


# // 12-13 (QX-H, characters): Preserve the accepted mesh, rig, take names and root. Keep the collision-free running clip as imported. 建议
def main():
    path = FOLDER/'B03_npc_lumi.fbx'
    assert sha256(path.read_bytes()).hexdigest() == 'c9a1647a1ff959cb223a9d621075b3dd0cdfbdf54bce7b4e25468a721849b1b3'
    fb = AnimationFile(path)
    changes = {'idle':(-3,-2,-1,1,12), 'walk':(0,4), 'happy':(0,11)}
    for clip,angles in changes.items():
        adjust(fb,'Armature|'+clip,*angles)
    # // 12-13 (QX-H, characters): Enforce H1's 1.8 bind-length ceiling on the stressed cuff edges with the existing four-weight fitter. 建议
    mesh = next(o for o in fb.objects if o.id==b'Geometry')
    xyz = np.asarray(child(mesh,b'Vertices').props[0]).reshape(-1,3)
    fit_clothes(fb,mesh,xyz,{t.split('|')[-1]:t for t in fb.stacks})
    dst = CHECK/path.name
    encode_bin.write(str(dst),encode_element(fb.root),fb.version)
    out = AnimationFile(dst)
    assert list(out.stacks)==list(fb.stacks) and out.parent_names()==fb.parent_names()
    assert sum(o.props[2]==b'LimbNode' for o in out.models.values())<=75
    for clip in ('happy','walk','idle','run'):
        hits,gap,spread,stretch = check(out,'Armature|'+clip)
        assert hits==0 and stretch<1.8 and (clip!='idle' or spread<42),clip


if __name__=='__main__':
    main()
