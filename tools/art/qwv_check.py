"""FBX_IO=.../io_scene_fbx python -B tools/art/qwv_check.py"""
# // 12-13 (QW, owner feedback): Resample the original takes on the exported skin, without relying on the proposed new size in the Unity scene.
import csv
from hashlib import sha256
from pathlib import Path
import sys
import json
import numpy as np
from scipy.spatial.transform import Rotation
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'blender'))
from qwa_motion import ART, ROOT, Rig, channels, child, euler
# // 12-13 (QW, owner feedback): A2 shortens the plant and changes four sprint speeds. Match its bake and the PetClips table.
from qwa2_motion import SPRINT, sprint_phase
from qwa2_check import ground, slip

OUT = ROOT/'art/raw/qwv_check'


# // 12-13 (QW, owner feedback): Retain every failing contact interval, even when the missed distance is submillimetre. 建议
def intervals(when, ticks):
    where = np.flatnonzero(when)
    def stamp(i):
        return f'{ticks[i]:g}'
    return ','.join(stamp(a[0]) + ('–'+stamp(a[-1]) if len(a)>1 else '')
                    for a in np.split(where,np.where(np.diff(where)>1)[0]+1) if len(a))


# // 12-13 (QW, owner feedback): Verify object hierarchy, actions, UV prefix, rest matrices, original cluster weights and source integrity independently.
def verify(base, new, original=False):
    # // 12-13 (QW, owner feedback): Before the refit the embedded takes predate A2. Both passes must evaluate the new external controller.
    assert base.parent == new.parent and base.fps == new.fps
    for key in base.bind:
        assert np.array_equal(base.bind[key],new.bind[key])
    for key in base.weights:
        assert np.array_equal(base.weights[key],new.weights[key][:len(base.xyz)])
    for a in (base,new):
        g, = (o for o in a.file.objects if o.id==b'Geometry')
        layer = child(g,b'LayerElementUV')
        uv = np.array(child(layer,b'UV').props[0]).reshape(-1,2)
        ix = np.array(child(layer,b'UVIndex').props[0])
        if a is base:
            keep = uv[ix]
        else:
            assert np.array_equal(keep,uv[ix][:len(keep)])
    assert np.allclose(sum(new.weights.values()),1)
    if original:
        return
    assert base.frames == new.frames and base.takes == new.takes
    for name in base.takes.values():
        a,b = (rig.file.channels(name) for rig in (base,new))
        assert a.keys()==b.keys()
        for k in a:
            for field in (b'KeyTime',b'KeyValueFloat'):
                assert child(a[k],field).props[0]==child(b[k],field).props[0]


# // 12-13 (QW, owner feedback): Use contact phases from the rig, interpolate rotations along the short quaternion arc and add the matching travel. 建议
def take(base, rig, name, height, parts):
    # // 12-13 (QW, owner feedback): Read new listen, stretch, dizzy and biped care clips from the base rig.
    count = base.frames[name]
    density = 4 if name=='run' else 1
    ticks = np.arange(count*density*2+1)/(density*2)
    pose = channels(base.file,base.takes[name],ticks)
    for bone in pose:
        rot = pose[bone][::2,1]
        q = Rotation.from_euler('xyz',rot,degrees=True).as_quat()
        sign = np.where((q[1:]*q[:-1]).sum(1,keepdims=True)<0,-1,1)
        pose[bone][1::2,1] = euler(Rotation.from_quat(q[1:]+sign*q[:-1]).as_matrix())
    scaled = height*100/rig.h
    points = rig.points(pose)
    floor = points[:,:,2].min(1)*scaled
    tip = points[:,len(base.xyz):,2].min(1)*scaled
    # // 12-13 (QW, owner feedback): Test both display heights and the planted paw that straddles the loop seam. 建议
    arena = 1.4*1.10*(1.10 if rig.reverse else 1)
    drift, issues, plants = 0,[],0
    # // 12-13 (QW, owner feedback): Check both authored support and the independent A2 low-paw test on the larger battle skin. 建议
    speed = ground(base,name)
    _, observed, _ = slip(rig,name,points,ticks,arena*100,speed)
    for i, (_,idx,pad) in enumerate(base.paws):
        low = points[:,idx,2].min(1)
        xy = points[:,pad,:2].mean(1)
        if name in ('walk','run'):
            phase = ticks/count
            if name=='run' and base.code in SPRINT and 'dizzy_idle' in base.takes:
                phase = sprint_phase(base,phase,i)
            _,_,active = base.gait(name,phase,count,i)
        elif name == 'swim':
            continue
        else:
            active = low <= .012*base.h
            if name in ('faint','defeat_02'):
                active &= ticks <= count*.23
        travel = base.sign*speed*ticks*rig.h/base.fps
        planted = np.flatnonzero(active)
        phases = np.split(planted,np.where(np.diff(planted)>1)[0]+1)
        if name in ('walk','run') and active[0] and active[-1] and len(phases)>1:
            travel[phases[0]] += travel[-1]
            phases = [np.r_[phases[-1],phases[0]],*phases[1:-1]]
        for run in phases:
            if len(run)<2: continue
            plants+=1
            segment = xy[run].copy()
            segment[:,1] += travel[run]
            raw = np.linalg.norm(segment[:,None]-segment[None],axis=2).max()*scaled
            drift = max(raw,drift)
            if max(raw,raw*arena/height)>1:
                issues.append(f'{i+1}@{ticks[run[0]]:g}–{ticks[run[-1]]:g} ({raw:.3f}/{raw*arena/height:.3f})')
    struck = ''
    if tip.min()<0:
        vid = np.argmin(points[tip.argmin(),:,2])
        struck = next((part for part,start,end in parts if start<=vid<end),'body')
    return [rig.path.stem, name, count+1, len(ticks), plants, round(float(drift),4) if plants else '',
            round(float(drift*arena/height),4) if plants else '',round(float(floor.min()),5), round(float(tip.min()),4),
            intervals(floor<0,ticks), ' / '.join(issues), struck, '' if observed=='-' else round(float(observed),4)]


# // 12-13 (QW, owner feedback): Retain per-take evidence and fingerprints so a later QW-A2 export can be detected and replayed. 建议
if __name__ == '__main__':
    # // 12-13 (QW, owner feedback): Keep both generations of evidence and reuse identical frame ranges.
    original = 'before' in sys.argv
    codes = [arg for arg in sys.argv[1:] if arg.startswith('P0')]
    report = OUT/'r2'/('before' if original else 'after')
    report.mkdir(exist_ok=True, parents=True)
    for path in sorted(ART.glob('P0*/*.fbx')):
        if path.stem.endswith('_evo') or (codes and path.stem[:3] not in codes): continue
        key = path.stem+'_evo'
        target = (report if original else ART/key)/(key+'.fbx')
        old, new = Rig(path), Rig(target)
        info = json.loads(((report if original else OUT)/(key+'.json')).read_text())
        verify(old,new,original)
        height = (.71 if new.reverse else .59)*info['height']
        rows = []
        for a in old.takes:
            row = take(old,new,a,height,info['parts'])
            rows.append(row)
            print(key,a, 'slip / Gale / floor / trim',row[5:9],row[-1],flush=True)
        with (report/(key+'_motion.csv')).open('w',newline='',encoding='utf-8-sig') as f:
            writer = csv.writer(f)
            writer.writerow(['模型','动作','帧数','采样数','支撑段','按总高滑移cm','按战斗高度滑移cm','最低点cm',
                             '新件最低cm','穿地帧','超限掌号@帧 (cm)','最低部件','A2低足战斗cm'])
            writer.writerows(rows)
        print(key,'verified',len(old.parent),sha256(path.read_bytes()).hexdigest(),flush=True)
        del old,new
