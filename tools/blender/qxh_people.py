"""python -B tools/blender/qxh_people.py <Blender 4.2 io_scene_fbx folder> H01 (or B01/B02/B03/B11).
Stage one FBX at a time. No scene export, remeshing, Unity import or texture generation.
"""
from array import array
from collections import Counter
from copy import deepcopy
import sys
from pathlib import Path
import numpy as np
from PIL import Image
from scipy.spatial.transform import Rotation as R

# // 12-13 (QX-H, characters): Reuse the project's single-threaded Blender FBX codec and grip-space rotation helpers.
from qvh_hold import Motion, aim, direction, unit
from anim_v4_fbx import AnimationFile, FPS, SECOND, aliases, child, label, encode_element
from io_scene_fbx import encode_bin, data_types, parse_fbx

ROOT = Path(__file__).resolve().parents[2]
CHECK = ROOT / 'art/raw/qxh_check'
ID = sys.argv[2]
HERO = ID == 'H01'
FOLDER = next((ROOT / 'unity/Assets/Art/Characters').glob('H01_hero' if HERO else ID+'_npc_*'))
METRES = 1.35 if HERO else 1.30
SIDES = (('Left_', '.L', 1), ('Right_', '.R', -1))


# // 12-13 (QX-H, characters): Sparse constants must become actual keyed tracks for the fingers and follow-through.
def curve(node, ticks, values):
    values = np.asarray(values, dtype=np.float32)
    if np.ptp(values) < 1e-6:
        ticks, values = ticks[[0, -1]], values[[0, -1]]
    for key, data in ((b'KeyTime', ticks), (b'KeyValueFloat', values), (b'KeyAttrFlags', [24836]),
                      (b'KeyAttrRefCount', [len(values)])):
        a = child(node, key).props
        a[0] = array(a[0].typecode, data.tolist() if isinstance(data, np.ndarray) else data)
    attr = child(node, b'KeyAttrDataFloat').props
    attr[0] = attr[0][:4]
    child(node, b'Default').props[0] = float(values[0])


def keys(m, bone, kind, data):
    for i in range(3):
        curve(m.channels[bone, kind, i], m.ticks, data[:, i])


def turn(m, bone, rot):
    keys(m, bone, 1, np.degrees(np.unwrap(rot.as_euler('xyz'), axis=0)))


def local(m, bone):
    return R.from_euler('xyz', m.track(bone, 1), degrees=True)


def pos(m, bone):
    if bone == 'Armature':
        return 0
    p = m.parents[bone]
    return pos(m, p) + m.rotation(p).apply(m.track(bone, 0))


# // 12-13 (QX-H, characters): Report half range per arm, and the sole's flat interval, independent of avatar retargeting. 建议
def stats(m, clip):
    swings = []
    for side, _, _ in SIDES:
        d = pos(m, side+'LowerArm') - pos(m, side+'UpperArm')
        a = np.degrees(np.arctan2(-d[:, 1], -d[:, 2]))
        swings.append((round(float(a.min()), 2), round(float(a.max()), 2)))
    ankle = pos(m, 'Left_Foot') * METRES
    y = ankle[:, 2]
    flat = (y <= y.min()+.0007)
    on = flat[1:] & flat[:-1]
    ref = np.median((np.diff(ankle[:, 1]) * FPS / np.diff(m.t))[on])
    steps = np.cumsum(~on)
    d = ankle[:, 1] - m.t*ref/FPS
    drifts = [np.ptp(d[1:][(steps == k) & on]) for k in np.unique(steps[on])]
    print(clip, 'L/R deg', *swings, 'pelvis cm %.3f' % (np.ptp(pos(m, 'Hips')[:, 2])*METRES*100),
          'plant m/s %.4f' % ref, 'residual cm %.4f' % (100*max(drifts)),
          'finger deg %.2f' % np.ptp(m.track('Left_MiddleProximal', 1)[:, 0]))


# // 12-13 (QX-H, characters): Align the run's left stance to the walk's. Keep both cycles and all original contact keys. 建议
def align(fb, take):
    m = Motion(fb, take)
    phase = round(m.ticks[-1]*.3)
    for c in m.channels.values():
        t = np.asarray(child(c, b'KeyTime').props[0])
        v = np.asarray(child(c, b'KeyValueFloat').props[0])
        if np.ptp(v) < 1e-6:
            continue
        if abs(float(v[-1]-v[0])) > 180:
            v = np.degrees(np.unwrap(np.radians(v)))
        curve(c, m.ticks, np.interp((m.ticks+phase) % m.ticks[-1], t, v))


# // 12-13 (QX-H, characters): Make both arms oppose the lead leg. Use idle twist and keep the elbow and shoulder volume helpers. 建议
def gait(m, idle, run):
    phase = 4*np.pi*m.t/m.t[-1]
    lead = phase - (1.13 if run else 1.49)
    # H01 only: keep pelvis, foot plants, and gaze. Rotate the shoulder line against the stride. 建议
    if HERO:
        line = pos(m, 'Left_UpperArm') - pos(m, 'Right_UpperArm')
        yaw = np.arctan2(line[:, 1], line[:, 0])
        target = -np.radians(7 if run else 3.5)*np.cos(lead)
        twist = R.from_euler('z', (target-yaw)[:, None])
        chest = twist*m.rotation('Chest')
        neck = m.rotation('Neck')
        turn(m, 'Chest', m.rotation(m.parents['Chest']).inv()*chest)
        turn(m, 'Neck', (twist*m.rotation(m.parents['Neck'])).inv()*neck)
        m.world.clear()
    amp = {'H01':19, 'B01':25.5, 'B02':31, 'B03':27.5, 'B11':28.5}[ID]
    spread = {'H01':37, 'B01':53, 'B02':33, 'B03':57, 'B11':45}[ID]
    for side, suffix, sign in SIDES:
        swing = sign*np.cos(lead)
        elbow = sign*np.cos(lead-.26)
        up = (39 if run else amp)*swing - (9 if run else 2)
        fore = (41 if run else amp+3)*elbow + (39 if run else 15)
        arm_out, wrist_out = spread, spread-9
        if HERO:
            # Short arms and a wide apron: let the elbow open out on the backswing.
            if run:
                up = 42*swing - 32
                fore = up + 95 - 3*swing + 4.5*sign*np.sin(lead)
                arm_out = 36 - 3*swing
                wrist_out = 9 - 10*swing
            else:
                fore = 19*elbow + 18
        upper, lower, hand = [side+s for s in ('UpperArm', 'LowerArm', 'Hand')]
        q = m.rotation(side+'Shoulder')
        for joint, end, helper, ang, out in ((upper, lower, 'shoulder_vol', up, arm_out),
                                             (lower, hand, 'elbow_vol', fore, wrist_out)):
            orig = idle.rotation(joint)[0]
            ref = unit(orig.apply(idle.track(end, 0)[0]))
            target = direction(ang, -sign*(out+2.8*swing**2))
            desired = aim(ref, target)*orig
            rel = q.inv()*desired
            delta = rel*local(idle, joint)[0].inv()
            turn(m, helper+suffix, R.from_rotvec(delta.as_rotvec()*.5)*local(idle, helper+suffix)[0])
            turn(m, joint, rel)
            q = desired
        # // 12-13 (QX-H, characters): A relaxed empty hand, no edit to any of the five tool actions. 建议
        wrist = R.from_euler('x', (sign*4*np.sin(lead-.34))[:, None], degrees=True)
        palm = local(idle, hand)[0]*wrist
        if HERO:
            # Align both palms to their forearms instead of keeping the right-hand tool grip.
            world = q*palm
            start = unit(world.apply(m.track(side+'MiddleProximal', 0)))
            follow = fore - 6 + 4*sign*np.sin(lead-.3)
            goal = direction(follow, -sign*(wrist_out-5+2.8*swing**2))
            palm = q.inv()*aim(start, goal)*world
        turn(m, hand, palm)
        for name, curl in [('MiddleProximal', 6), ('MiddleIntermediate', 4), ('ThumbProximal', 3)]:
            b = side+name
            turn(m, b, local(m, b)*R.from_euler('x', (curl*elbow)[:, None], degrees=True))
    # // 12-13 (QX-H, characters): Retain the measured pelvis track. A two-frame lag at 30 Hz softens the twice-per-stride nod. 建议
    if HERO:
        return
    lag = 2/30
    z = pos(m, 'Hips')[:, 2]
    delayed = np.interp((m.t-lag*FPS) % m.t[-1], m.t, z)
    nod = -(delayed-z.mean())/max(.001, np.ptp(z))*(5.4 if run else 4)
    q = R.from_euler('xy', np.column_stack((nod-2.8, -2*np.cos(lead-.48))), degrees=True)
    turn(m, 'Head', m.rotation('Neck').inv()*q*m.rotation('Head'))


# // 12-13 (QX-H, characters): Three gestures inside the existing long idle, so Generic residents need no new controller states. 建议
def gestures(m):
    u = m.t/m.t[-1]
    def pulse(t, width):
        return np.cos(np.pi*.5*np.clip((u-t)/width, -1, 1))**2
    k = ('B01','B02','B03','B11').index(ID)
    a, b, c = [pulse(t+.012*k, w) for t,w in ((.17,.076),(.48,.093),(.78,.102))]
    sign = 1 if k%2 else -1
    nod = -8*a + 4*pulse(.221+.012*k,.032) + 4*b
    q = R.from_euler('xyz', np.column_stack((nod, sign*(4*b-5*c), sign*(13*b-7*c))), degrees=True)
    turn(m,'Head',m.rotation('Neck').inv()*q*m.rotation('Head'))
    for side, suffix, s in SIDES:
        # // 12-13 (QX-H, characters): Nod, glance aside, then a small open palm on the character's preferred side. 建议
        lift = c if sign == s else a*.24
        for joint, helpname, angle in [('UpperArm','shoulder_vol',-14), ('LowerArm','elbow_vol',-32)]:
            bone = side+joint
            parent = m.rotation(m.parents[bone])
            offset = parent.inv()*R.from_euler('x',(angle*lift)[:,None],degrees=True)*parent
            turn(m,bone,offset*local(m,bone))
            turn(m,helpname+suffix,R.from_rotvec(.5*offset.as_rotvec())*local(m,helpname+suffix))


# // 12-13 (QX-H, characters): Read albedo only to classify mesh vertices. The material UVs and rest geometry stay byte-identical.
def colours(mesh, n):
    uv = child(mesh, b'LayerElementUV')
    xy = np.array(child(uv,b'UV').props[0]).reshape(-1,2)[np.array(child(uv,b'UVIndex').props[0])]
    vi = np.array(child(mesh,b'PolygonVertexIndex').props[0])
    vi[vi < 0] = ~vi[vi < 0]
    path = next((FOLDER/'Textures').glob('tripo*0.jpg' if HERO else '*albedo.jpg'))
    with Image.open(path) as im:
        im.draft('RGB',(1024,1024))
        i,j = np.clip((xy*im.width).astype(int),0,im.width-1).T
        rgb = np.array(im)[-1-j,i].astype(float)
    return np.array([np.bincount(vi,weights=c,minlength=n)/np.maximum(1,np.bincount(vi,minlength=n)) for c in rgb.T])


def smooth(x):
    k = np.clip(x,0,1)
    return k*k*(3-2*k)


# // 12-13 (QX-H, characters): Reuse unweighted leaf slots, never a grip landmark or a joint helper. Bind in mesh space. 建议
def rig(fb, mesh, xyz):
    clusters = {label(o):o for o in fb.objects if o.id==b'Deformer' and o.props[2]==b'Cluster'}
    assert len(clusters)==75
    weights = {name:np.zeros(len(xyz)) for name in clusters}
    for name,o in clusters.items():
        if any(e.id==b'Indexes' for e in o.elems):
            weights[name][child(o,b'Indexes').props[0]]=child(o,b'Weights').props[0]
    x,y,z = xyz.T
    r,g,b = colours(mesh,len(x))
    # // 12-13 (QX-H, characters): Separate the brim, nape curls, straps and cloth at the belt. No facial or limb weights. 建议
    head = weights['Head']
    side = smooth((np.maximum(y+.008,abs(x)-.077))/.048)
    hair = smooth((.861-z)/.093)*smooth((z-.584)/.045)*side*head
    if HERO:
        hair *= smooth((r-b)/37)*smooth((209-r)/34)
    veil = smooth((-y-.12)/.058)*smooth((z-.762)/.066)*head*smooth((b-r)/21) if HERO else (
        smooth((z-.86)/.104)*smooth((y+.05)/.123)*head)
    trunk = weights['Spine']+weights['Chest']+weights['UpperChest']
    front = smooth((abs(y)-.035)/.032)*smooth((.105-abs(x))/.03)
    belt = smooth((z-.34)/.06)*smooth((.49-z)/.048)*front
    strap = front*smooth((z-.455)/.055)*smooth((.59-z)/.047)*trunk
    if HERO:
        strap *= smooth((g-b-4)/28)
    roots = [
        ('Left_RingDistalEnd', 'QXHair', 'Head', (0,.045,.83), hair*.43),
        ('Right_RingDistalEnd','QXTuft','QXHair',(0,.08,.747),hair*.48*smooth((.795-z)/.115)),
        ('Left_PinkyDistalEnd','QXBrim','Head',(0,-.118,.842) if HERO else (0,.037,.86),veil*.9),
        ('Right_PinkyDistalEnd','QXHem','Hips',(0,0,.462),belt*.5),
        ('Left_IndexDistalEnd','QXStrap','Spine',(0,0,.558),strap*.52)]
    pose = next(o for o in fb.objects if o.id==b'Pose')
    binds = {child(o,b'Node').props[0]:child(o,b'Matrix') for o in pose.elems if o.id==b'PoseNode'}
    def matrix(node):
        return np.array(node.props[0]).reshape(4,4).T
    arm = matrix(child(clusters['Head'],b'TransformAssociateModel'))
    pivots = {}
    for src,dst,parent,pivot,mask in roots:
        assert not weights[src].any() and mask.max()>.03, dst
        joint=fb.models.pop(src)
        fb.models[dst]=joint
        oid=joint.props[0]
        pid=fb.models[parent].props[0]
        link, = [c for c in fb.by_child[oid] if c.props[2] in binds and c.props[0]==b'OO']
        link.props[2]=pid
        cl=clusters[src]
        for o in (joint,cl):
            o.props[1]=dst.encode()+b'\x00\x01'+o.props[1].split(b'\x00\x01')[1]
        world=arm.copy()
        world[:3,3]=(arm@np.array([*pivot,1]))[:3]
        rest=np.linalg.inv(matrix(binds[pid]))@world
        euler=R.from_matrix(rest[:3,:3]).as_euler('xyz', degrees=True)
        pivots[dst]=(rest[:3,3],euler)
        for prop in child(joint,b'Properties70').elems:
            if prop.props[0] in (b'Lcl Translation',b'Lcl Rotation',b'Lcl Scaling'):
                prop.props[-3:]=list(map(float,{b'Lcl Translation':rest[:3,3],b'Lcl Rotation':euler,b'Lcl Scaling':[1,1,1]}[prop.props[0]]))
        for node,mat in ((binds[oid],world),(child(cl,b'TransformLink'),world),(child(cl,b'Transform'),np.linalg.inv(world)@arm)):
            node.props[0]=array('d',mat.T.ravel())
        for field in (b'Indexes',b'Weights'):
            cl.elems.insert(2 if field==b'Indexes' else 3,deepcopy(child(clusters['Head'],field)))
    # // 12-13 (QX-H, characters): Split only a parent's own weight. Keep all helpers and taper at dense seams or full slots. 建议
    table=np.stack(list(weights.values()),axis=1)
    faces=np.asarray(child(mesh,b'PolygonVertexIndex').props[0]).copy()
    faces[faces<0]=~faces[faces<0]
    i=faces
    j=np.roll(i.reshape(-1,3),1,axis=1).ravel()
    limit=12*np.linalg.norm(xyz[i]-xyz[j],axis=1)
    for src,dst,parent,_,w in roots:
        k=list(weights).index('Head' if parent=='QXHair' else parent)
        gain=np.minimum(weights[list(weights)[k]]*w,table[:,k]*.93)
        gain[np.count_nonzero(table,axis=1)>=4]=0
        for _ in range(9):
            np.minimum.at(gain,i,gain[j]+limit)
            np.minimum.at(gain,j,gain[i]+limit)
        gain[gain<.004]=0
        table[:,k]-=gain
        table[:,list(weights).index(src)]=gain
        assert gain.any(),dst
    assert np.allclose(table.sum(axis=1),1,atol=.0001)
    for (name,o),col in zip(clusters.items(),table.T):
        if np.array_equal(col,weights[name]):
            continue
        ii=np.flatnonzero(col)
        child(o,b'Indexes').props[0]=array(data_types.ARRAY_INT32,ii.tolist())
        child(o,b'Weights').props[0]=array('d',col[ii])
    print('influences',np.count_nonzero(table,axis=1).max(), {dst:int(np.count_nonzero(table[:,list(weights).index(src)])) for src,dst,*_ in roots})
    return pivots


# // 12-13 (QX-H, characters): Reuse H1's four-weight solver around strained edges, including helper scales. 建议
def fit_clothes(fb,mesh,xyz,takes):
    from h1_fit import edges,solve
    f=np.array(child(mesh,b'PolygonVertexIndex').props[0])
    f[f<0]=~f[f<0]
    clusters=[o for o in fb.objects if o.id==b'Deformer' and o.props[2]==b'Cluster'
              and any(e.id==b'Indexes' for e in o.elems)]
    w=np.zeros((len(xyz),len(clusters)))
    for i,cl in enumerate(clusters):
        w[child(cl,b'Indexes').props[0],i]=child(cl,b'Weights').props[0]
    poses=[]
    for clip,take in takes.items():
        if HERO and clip not in ('idle','walk','run','cheer','greet_01'):
            continue
        m=Motion(fb,take)
        mat=np.empty((len(m.t),len(clusters),3,4),np.float32)
        for i,cl in enumerate(clusters):
            name=label(cl)
            bind=np.array(child(cl,b'Transform').props[0]).reshape(4,4).T
            rot=m.rotation(name).as_matrix()*m.track(name,2)[:,None,:]
            mat[:,i]=np.concatenate((rot,pos(m,name)[:,:,None]),axis=2)@bind
        poses.append(mat)
    solve(xyz,edges(f.reshape(-1,3)),w,np.concatenate(poses))
    assert np.count_nonzero(w,axis=1).max()<=4 and np.allclose(w.sum(axis=1),1,atol=.0001)
    for cl,col in zip(clusters,w.T):
        ii=np.flatnonzero(col)
        child(cl,b'Indexes').props[0]=array(data_types.ARRAY_INT32,ii.tolist())
        child(cl,b'Weights').props[0]=array('d',col[ii])


# // 12-13 (QX-H, characters): Bake a light repeated offset on the moving clips, keep all other takes at the attachment bind pose. 建议
def secondary(m, pivots, clip):
    u=m.t/m.t[-1]
    moving=clip in ('walk','run')
    p=u*4*np.pi if moving else u*2*np.pi*(4 if clip=='idle' else 1)
    strength={'walk':1., 'run':1.32,'idle':.22,'happy':.73,'greet_01':.62,'cheer':.92}.get(clip,0)
    for (name,(trans,euler)),(a,lag) in zip(pivots.items(),[(3,.4),(5,.96),(-3,.48),(-4,.7),(2.7,.58)]):
        angles=np.column_stack((np.sin(p*2-lag),.56*np.sin(p-lag),.4*np.cos(p-lag)))*a*strength
        keys(m,name,0,np.tile(trans,(len(u),1)))
        turn(m,name,R.from_euler('xyz',euler,degrees=True)*R.from_euler('xyz',angles,degrees=True))
        keys(m,name,2,np.ones((len(u),3)))


# // 12-13 (QX-H, characters): Strip every mesh, material and non-locomotion stack. Never serialize the hero skin or alter its UV stamp. 建议
def motion_only(fb):
    from hashlib import sha256
    hero = FOLDER / 'H01_hero.fbx'
    digest = sha256(hero.read_bytes()).hexdigest()
    assert digest == '3afea147e8afb3489a8a9c791aff0bed312e0f57a110d5624ea3d8153ed5ac88'
    takes = aliases()
    idle = Motion(fb, takes['idle'])
    align(fb, takes['run'])
    keep = {o.props[0] for o in fb.objects if o.id == b'NodeAttribute' or
            (o.id == b'Model' and o.props[2] != b'Mesh')}
    selected = {takes[k] for k in ('walk', 'run')}
    for clip in ('walk', 'run'):
        gait(Motion(fb, takes[clip]), idle, clip == 'run')
        nodes = [fb.stacks[takes[clip]].props[0]]
        for node in nodes:
            nodes.extend(edge.props[1] for edge in fb.by_parent[node])
        keep.update(nodes)
    fb.objects[:] = [o for o in fb.objects if o.props[0] in keep]
    fb.links[:] = [e for e in fb.links if e.props[1] in keep and (not e.props[2] or e.props[2] in keep)]
    fb.takes[:] = [t for t in fb.takes if t.id == b'Current' or t.props[0].decode() in selected]
    counts = Counter(o.id for o in fb.objects)
    counts[b'GlobalSettings'] = 1
    defs = child(fb.root, b'Definitions')
    defs.elems[:] = [o for o in defs.elems if o.id != b'ObjectType' or o.props[0] in counts]
    for entry in defs.elems:
        if entry.id == b'ObjectType':
            child(entry, b'Count').props[0] = counts[entry.props[0]]
    child(defs, b'Count').props[0] = sum(counts.values())
    path = CHECK / 'H01_hero_motion.fbx'
    encode_bin.write(str(path), encode_element(fb.root), fb.version)
    after = AnimationFile(path)
    assert set(after.stacks) == selected
    assert not any(o.id in (b'Geometry', b'Deformer', b'Pose', b'Texture', b'Material', b'Video') for o in after.objects)
    assert sum(o.props[2] == b'LimbNode' for o in after.models.values()) == 75
    assert after.parent_names() == fb.parent_names()
    assert all(e.props[1] in after.ids and (e.props[2] == 0 or e.props[2] in after.ids) for e in after.links)
    for clip in ('walk', 'run'):
        m = Motion(after, takes[clip])
        stats(m, clip)
        for bone in ('Left_Foot', 'Right_Foot', 'Left_Hand', 'Right_Hand', 'Head'):
            pts = pos(m, bone)
            assert np.linalg.norm(pts[0] - pts[-1]) < .0008
    assert sha256(hero.read_bytes()).hexdigest() == digest
    print(path.name, counts, digest)


# // 12-13 (QX-H, characters): Relax Lumi's outstretched sleeves and bring her hands forward of the skirt, preserving all idle gestures. 建议
def relax_lumi(fb):
    from hashlib import sha256
    assert sha256((FOLDER/'B03_npc_lumi.fbx').read_bytes()).hexdigest() == 'ccaa63b7ea5e31b87cbd8fc9596d9cd10616cace3667312aad217511469e0373'
    take = 'Armature|idle'
    m = Motion(fb, take)
    for side, suffix, sign in SIDES:
        parent = m.rotation(side + 'Shoulder')
        for joint, end, helper, swing, spread in (
                ('UpperArm', 'LowerArm', 'shoulder_vol', 44, 32),
                ('LowerArm', 'Hand', 'elbow_vol', 85, -17)):
            name = side + joint
            old = m.rotation(name)
            axis = unit(old[0].apply(m.track(side + end, 0)[0]))
            target = direction(np.array([swing]), np.array([-sign * spread]))[0]
            desired = aim(axis, target) * old
            joint_local = parent.inv() * desired
            delta = joint_local * local(m, name).inv()
            turn(m, helper + suffix, R.from_rotvec(delta.as_rotvec() * .5) * local(m, helper + suffix))
            turn(m, name, joint_local)
            parent = desired
    # // 12-13 (QX-H, characters): Check the sleeves against all takes with the same four-weight limit. 建议
    mesh = next(o for o in fb.objects if o.id == b'Geometry')
    xyz = np.asarray(child(mesh,b'Vertices').props[0]).reshape(-1,3)
    fit_clothes(fb,mesh,xyz,{t.split('|')[-1]:t for t in fb.stacks})
    path = CHECK / 'B03_npc_lumi.fbx'
    encode_bin.write(str(path), encode_element(fb.root), fb.version)
    check = AnimationFile(path)
    assert list(check.stacks) == list(fb.stacks)
    new = Motion(check, take)
    for side, _, _ in SIDES:
        v = pos(new, side + 'Hand') - pos(new, side + 'UpperArm')
        print(side, 'shoulder to hand', np.degrees(np.arctan2(abs(v[:, 0]), -v[:, 2])).mean())


# // 12-13 (QX-H, characters): Stage one asset. Verify before copying, never allow double application.
def main():
    fb=AnimationFile(FOLDER/(FOLDER.name+'.fbx'))
    # // 12-13 (QX-H, characters): H01 is strictly input-only. The merged Lumi already has the five spring joints.
    CHECK.mkdir(exist_ok=True, parents=True)
    if HERO:
        return motion_only(fb)
    if ID == 'B03' and 'QXHair' in fb.models:
        return relax_lumi(fb)
    assert 'QXHair' not in fb.models
    takes={t.split('|')[-1]:t for t in fb.stacks}
    for clip in ('walk','run'):
        stats(Motion(fb,takes[clip]),'before '+clip)
    mesh=next(o for o in fb.objects if o.id==b'Geometry')
    xyz=np.array(child(mesh,b'Vertices').props[0]).reshape(-1,3)
    pivots=rig(fb,mesh,xyz)
    align(fb,takes['run'])
    idle=Motion(fb,takes['idle'])
    for clip,take in takes.items():
        m=Motion(fb,take)
        if clip in ('walk','run'):
            gait(m,idle,clip=='run')
        elif clip=='idle' and not HERO:
            gestures(m)
        secondary(m,pivots,clip)
    fit_clothes(fb,mesh,xyz,takes)
    path=CHECK/(FOLDER.name+'.fbx')
    CHECK.mkdir(exist_ok=True,parents=True)
    encode_bin.write(str(path),encode_element(fb.root),fb.version)
    after=AnimationFile(path)
    assert len(after.models)==77 and list(after.stacks)==list(fb.stacks)
    for clip in ('walk','run'):
        m=Motion(after,takes[clip])
        stats(m,'after '+clip)
        for bone in ('Left_Foot','Right_Foot','Left_Hand','Right_Hand','Head','QXTuft','QXBrim'):
            pts=pos(m,bone)
            assert np.linalg.norm(pts[0]-pts[-1]) < .0008,(bone,pts[[0,-1]])
    print('verified',ID,len(after.stacks),'takes')


if __name__=='__main__':
    main()
