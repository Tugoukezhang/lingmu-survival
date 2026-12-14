"""CPU audit of live FBX channels. Set FBX_IO to Blender 4.2's io_scene_fbx directory."""
# // 12-13 (QX-C, pet motion): Keep one mesh in memory, compare to both bind and animated idle as pet_qa does.
import csv
import sys
from pathlib import Path
from tempfile import TemporaryDirectory
import numpy as np
from qwa_motion import ART, ROOT, Rig, channels, child
import qwa2_check as motion

OUT = ROOT / 'art/raw/qxc_check'
CODES = ('P00','P02','P03','P04','P05','P06')
NEW = ('tin_lounge','tin_tuck','tin_pop','tin_wobble','hit_light','hit_heavy','startle',
       'idle_tense','idle_soft','idle_happy','idle_bold','idle_shy')
motion.LOOPS.update((NEW[0], NEW[3], *NEW[7:]))


# // 12-13 (QX-C, pet motion): Include every polygon boundary, even across UV cuts and on the evolved costume.
def edges(r):
    geo, = [o for o in r.file.objects if o.id == b'Geometry' and o.props[-1] == b'Mesh']
    a = np.array(child(geo,b'PolygonVertexIndex').props[0])
    ends = np.flatnonzero(a < 0)
    a[ends] = ~a[ends]
    b = np.roll(a, -1)
    b[ends] = a[np.r_[0,ends[:-1]+1]]
    return np.unique(np.sort(np.c_[a,b],axis=1),axis=0).T


def edge_length(pts, pairs):
    return np.linalg.norm(pts[...,pairs[0],:] - pts[...,pairs[1],:],axis=-1)


# // 12-13 (QX-C, pet motion): Track torso scale, outline and actual local joint stress separately from joint angle. 建议
def stress(r, name, pose, pairs, ref, weights):
    max_ratio, pinch = 0, 0
    arc = []
    scale = np.concatenate([pose[b][:,2] for b in r.parent],axis=1)
    for j in range(0,len(scale),12):
        points = r.points({b:v[j:j+12] for b,v in pose.items()})
        ratio = edge_length(points,pairs) / ref
        i,e = np.unravel_index(ratio.argmax(),ratio.shape)
        if ratio[i,e] > max_ratio:
            max_ratio = ratio[i,e]
            worst = (int(j+i), *(int(x) for x in pairs[:,e]))
        pinch = max(pinch, float((ratio<.5).mean(1).max()))
        arc.extend(np.ptp(points,axis=1)/r.h)
    frame,u,v = worst
    spread = np.ptp(arc,axis=0)*100
    return [name,round(max_ratio,4),weights[u],weights[v],frame,u,v,round(pinch*100,3),
            round(scale.min(),4),round(scale.max(),4),*np.round(spread,2)]


# // 12-13 (QX-C, pet motion): Broad soles enter support later in the blend than on pure clips. Sample their actual weighted toes. 建议
def broad_pads(r,rows,width,clear):
    from scipy.spatial.transform import Rotation
    from qwa_motion import euler
    h=.71 if r.reverse else .59
    u=np.linspace(0,1,81)
    source={k:channels(r.file,r.takes[k],u*r.frames[k]) for k in ('idle','walk','run')}
    for row in rows:
        v=float(row['mps'])
        p=float(row['speed_param'])
        a,b,x=('idle','walk',p) if p<=1 else ('walk','run',p-1)
        if not 0<x<1:continue
        pose={}
        for bone in r.parent:
            l,q=source[a][bone],source[b][bone]
            mat=pose[bone]=(1-x)*l+x*q
            left,right=[Rotation.from_euler('xyz',f[:,1],degrees=True) for f in (l,q)]
            mat[:,1]=euler((left*Rotation.from_rotvec(x*(left.inv()*right).as_rotvec())).as_matrix())
        mid=.22 if r.code=='P04' else .255
        world=r.world(pose)
        for i,(limb,_,_) in enumerate(r.paws):
            distance=abs((u-mid-[0,.5,.57,.07][i]+.5)%1-.5)
            ramp=np.clip((distance-width[int(p>1)])/.085,0,1)
            rise=clear[int(p>1)]*r.h*4*x*(1-x)*ramp**2*(3-2*ramp)
            r.shift(pose,limb[0],np.stack((rise*0,rise*0,rise),axis=1),world)
        ticks=u*((1-x)*r.frames[a]+x*r.frames[b])
        phase=v/h/float(row['playback'])
        count,drift,_=motion.slip(r,'walk',r.points(pose),ticks,h*100,phase)
        row.update(contact_samples=count,slip_cm=round(drift,4) if count else '-')


# // 12-13 (QX-C, pet motion): Keep unmodified QW-A2 results and test the actual short speed plateau on both skins. 建议
def travel(r,folder):
    with TemporaryDirectory(dir=folder) as temp:
        motion.OUT=Path(temp)
        (motion.OUT/'after').mkdir()
        motion.stride_audit(r,'after')
        measured=motion.OUT/'after'/(r.code+'_stride.csv')
        with measured.open(encoding='utf-8-sig') as src:
            rows=list(csv.DictReader(src))
        if 'evo' not in r.path.stem:
            (folder/measured.name).write_bytes(measured.read_bytes())
        motion.OUT=OUT
    if r.code=='P04':
        h=.71
        walk=motion.ground(r,'walk')
        times=np.linspace(0,r.frames['walk'],81)
        pts=r.points(channels(r.file,r.takes['walk'],times))
        for row in rows:
            v=float(row['mps'])
            if walk<=v/h<=walk*1.15:
                rate=v/h/walk
                count,drift,_=motion.slip(r,'walk',pts,times,h*100,walk)
                row.update(speed_param=1,playback=round(rate,6),cycle_s=round(times[-1]/r.fps/rate,6),
                           model_speed_mps=v,slip_cm=round(drift,4),contact_samples=count)
    if r.reverse or r.code=='P03':broad_pads(r,rows,(.17,.064),(.056,.049))
    with (folder/(r.path.stem+'_travel.csv')).open('w',newline='') as log:
        wr=csv.DictWriter(log,list(rows[0]))
        wr.writeheader()
        wr.writerows(rows)


def report(path, full):
    r = Rig(path)
    folder, key = path.parent, path.stem
    pairs = edges(r)
    idle = r.points(channels(r.file,r.takes['idle'],[0]))[0]
    ref = np.maximum(edge_length(r.xyz,pairs),edge_length(idle,pairs))
    pairs = pairs[:,ref>1.e-6]
    ref = ref[ref>1.e-6]
    w = np.stack(list(r.weights.values()),axis=1)
    labels = np.array(list(r.weights))[w.argmax(1)]
    hard = np.mean(w.max(1)>.98)
    print(key,'joints',len(r.parent),'weighted',len(r.weights),'hard%',round(100*hard,2),
          'ears/tail',[(b,round(r.weights[b].sum(),1)) for b in r.ears+r.tail if b in r.weights],
          'influences', (w>0).sum(1).max(),flush=True)
    with (folder/(key+'_stress.csv')).open('w',newline='') as log:
        wr=csv.writer(log)
        wr.writerow('take,max_edge,joint_a,joint_b,frame,u,v,pinch_pct,min_scale,max_scale,width_delta_pct,depth_delta_pct,height_delta_pct'.split(','))
        for name,take in r.takes.items():
            pose=channels(r.file,take,np.arange(r.frames[name]+1))
            row=stress(r,name,pose,pairs,ref,labels)
            wr.writerow(row)
            if row[1]>1.8:print('STRETCH',row[:7],flush=True)
    if full:
        with (folder/(key+'.csv')).open('w',newline='') as log:
            for i,name in enumerate(r.takes):
                row=motion.audit(r,name)
                if not i:
                    wr=csv.DictWriter(log,list(row))
                    wr.writeheader()
                wr.writerow(row)
        travel(r,folder)


if __name__=='__main__':
    version,*codes=sys.argv[1:]
    for code in codes or CODES:
        for path in sorted((OUT/version).glob(code+'*.fbx')):
            report(path,version=='after')
