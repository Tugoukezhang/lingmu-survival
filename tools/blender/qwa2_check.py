"""QW-A2. Run with the same FBX_IO and Python packages as qwa_motion.py. One rig per measurement."""
# // 12-13 (QW, owner feedback): Read back the actual bone curves and weighted contacts before and after baking.
import csv
import sys
from itertools import groupby
import numpy as np
from scipy.spatial.transform import Rotation
from scipy.spatial.distance import pdist
from qwa_motion import ART, ROOT, Rig, channels, child
from qwa2_motion import SPRINT

OUT = ROOT / 'art/raw/qwa2_check'
LOOPS = {'idle', 'walk', 'run', 'look_around', 'swim', 'eat', 'sleep', 'dizzy_idle'}
GAITS = {'walk', 'run'}

# // 12-13 (QW, owner feedback): Model the two playback tables independently. Also report the measured median paw velocity, before compensation.
def ground(r, name):
    if name == 'run' and 'dizzy_idle' in r.takes and r.code in SPRINT:
        return SPRINT[r.code]
    return r.rate(name)

# // 12-13 (QW, owner feedback): Use peak-to-peak geodesic angle, including turns crossing the Euler seam. 建议
def angle(q):
    return np.degrees(2*np.arccos(np.clip(abs(q @ q.T).min(), 0, 1)))


def movement(q):
    return np.degrees(2*np.arccos(np.clip(abs((q[1:]*q[:-1]).sum(1)), 0, 1)))


# // 12-13 (QW, owner feedback): Signed angular-speed correlation; ambiguous periodic motions may peak in either half-cycle. 建议
def offset(source, follower, loop):
    if min(source.std(), follower.std()) < .005:
        return '-'
    bound = min(5, (len(source)-1)//2)
    def corr(lag):
        l = np.roll(source, lag)
        s = slice(None) if loop else slice(max(lag, 0), min(lag, 0) or None)
        return np.corrcoef(l[s], follower[s])[0, 1]
    return max(sorted(range(-bound, bound+1), key=abs), key=corr)


# // 12-13 (QW, owner feedback): Count sustained contacts, joining support across the loop seam in continuous world space. 建议
def slip(r, name, points, times, cm, rate):
    errors, velocities = [], []
    frames = 0
    if name == 'swim':
        return 0, '-', '-'
    for _, idx, contact in r.paws:
        pos = points[:, contact, :2].mean(1) / r.h
        low = points[:, idx, 2].min(1) / r.h
        t = times / r.fps
        if name in GAITS:
            pos = np.vstack((pos[:-1], pos))
            low = np.r_[low[:-1], low]
            t = np.r_[t[:-1], t + t[-1]]
        down = low <= .012
        if name in ('faint', 'defeat_02'):
            down &= times <= times[-1]*.23
        for active, indices in groupby(range(len(t)), key=lambda j: down[j]):
            group = list(indices)
            if not active or len(group) < 3 or group[0] >= len(times)-1:
                continue
            if group[0] == 0 and name in GAITS and down[-1]:
                continue
            frames += len(group)
            p = pos[group].copy()
            velocities.extend(-r.sign*np.diff(p[:, 1])/np.diff(t[group]))
            p[:, 1] += r.sign*rate*t[group]
            errors.append(pdist(p).max()*cm)
    return frames, max(errors) if errors else '-', np.median(velocities) if velocities else '-'


# // 12-13 (QW, owner feedback): Project FBX distances to a standard unevolved companion, independently of animated Unity bounds. 建议
def audit(r, name):
    n, take = r.frames[name], r.takes[name]
    cm = 71 if r.reverse else 59
    times = np.arange(2*n+1)*.5
    pose = channels(r.file, take, times)
    assert all(np.isfinite(v).all() for v in pose.values())
    keys = [len(child(c, b'KeyTime').props[0]) for (b, _, _), c in r.file.channels(take).items() if b in r.parent]
    points = r.points(pose)
    quats = {b: Rotation.from_euler('xyz', pose[b][::2, 1], degrees=True).as_quat() for b in r.parent}
    ranges = {b: angle(q) for b, q in quats.items()}
    moving = [b for b in r.parent if ranges[b] > .1 or np.ptp(pose[b][:, 0], axis=0).max() > r.h*.0001
              or np.ptp(pose[b][:, 2], axis=0).max() > .0001]
    loop = name in LOOPS
    row = dict(pet=r.code, take=name, fps=r.fps, frames=n+1, seconds=n/r.fps, keys=sum(keys),
               keys_per_curve_second=sum(keys)/len(keys)*r.fps/n, densest=max(keys),
               bones=len(r.parent), moving=len(moving), weighted_moving=sum(b in r.weights for b in moving))
    for part, group in [('spine', [r.spine]), ('head', [r.head]), ('ear', r.ears), ('tail', r.tail),
                        ('hand', ['Left_Hand', 'Right_Hand'] if r.reverse else [])]:
        b = group[0] if group else None
        row[part+'_joint'] = b or '-'
        row[part+'_deg'] = ranges[b] if b else '-'
        if part != 'spine':
            row['spine_to_'+part+'_frames'] = offset(movement(quats[r.spine]), movement(quats[b]), loop) if b else '-'
    root = pose[r.root][:, 0]
    row['root_bob_cm'] = np.ptp(root[:, 2])*cm/r.h
    row['root_fore_aft_cm'] = np.ptp(root[:, 1])*cm/r.h
    row['root_sway_cm'] = np.ptp(root[:, 0])*cm/r.h
    row['plant_half_samples'], row['slip_cm'], row['back_speed_hps'] = slip(r, name, points, times, cm, ground(r,name))
    row['lowest_cm'] = points[:, :, 2].min()*cm/r.h
    row['loop'] = int(loop)
    row['end_gap_cm'] = np.linalg.norm(points[-1]-points[0], axis=1).max()*cm/r.h
    row['seam_dv_cm_frame'] = np.linalg.norm((points[2]-points[0])-(points[-1]-points[-3]), axis=1).max()*cm/r.h if loop else '-'
    delta = np.linalg.norm(np.diff(points[::2], axis=0), axis=2)*cm/r.h
    row['still_s'] = max((len(list(g)) for key, g in groupby(delta.max(1)<.05) if key), default=0)/r.fps
    row['peak_vertex_cm_frame'] = delta.max()
    return {k: round(v, 5) if isinstance(v, (float, np.floating)) else v for k, v in row.items()}


# // 12-13 (QW, owner feedback): Estimate steady-state Move blends on the same normalized phase with shortest-path local rotation interpolation. 建议
def stride_audit(r, version):
    from qwa_motion import euler
    h = .71 if r.reverse else .59
    walk, run = ground(r,'walk'), ground(r,'run')
    wi, ri = r.frames['idle']/r.frames['walk'], r.frames['run']/r.frames['walk']
    u = np.linspace(0, 1, 81)
    source = {k: channels(r.file, r.takes[k], u*r.frames[k]) for k in ('idle','walk','run')}
    with (OUT/version/(r.code+'_stride.csv')).open('w', encoding='utf-8-sig', newline='') as stream:
        log = csv.writer(stream)
        log.writerow(['pet','mps','height_m','speed_param','playback','cycle_s','model_speed_mps','slip_cm','contact_samples'])
        for v in (.06, .36, .72, .75, 1.12, 1.6, 2.4, 2.5, 4.4):
            s = v/h
            if version == 'before' and s <= walk*1.35:
                p = 1
            elif s < walk:
                p = wi*s / (wi*s + walk-s)
            elif s < run:
                p = 1+max(.65 if version=='before' else 0, (s-walk)/(s-walk+ri*(run-s)))
            else:
                p = 2
            a,b,x = ('idle','walk',p) if p<=1 else ('walk','run',p-1)
            length = ((1-x)*r.frames[a]+x*r.frames[b])/r.fps
            stride = ((1-x)*ground(r,a)*r.frames[a]+x*ground(r,b)*r.frames[b])/r.fps
            speed = stride/length
            rate = min(1.35, s/speed)
            pose = {}
            for bone in r.parent:
                l, q = source[a][bone], source[b][bone]
                mat = pose[bone] = (1-x)*l + x*q
                left, right = [Rotation.from_euler('xyz', f[:,1], degrees=True) for f in (l,q)]
                mat[:,1] = euler((left*Rotation.from_rotvec(x*(left.inv()*right).as_rotvec())).as_matrix())
            # // 12-13 (QW, owner feedback): Simulate the late swing clearance on actual leg roots, including biped stance order. 建议
            if version == 'after' and 0 < x < 1:
                mid = .22 if r.code == 'P04' else .255
                width = mid-.021 if p<1 else {'P00':.095,'P02':.091,'P04':.09}.get(r.code,.083)
                world = r.world(pose)
                for i,(limb,_,_) in enumerate(r.paws):
                    distance = abs((u-mid-[0,.5,.57,.07][i]+.5)%1-.5)
                    ramp = np.clip((distance-width)/.085,0,1)
                    delta = np.zeros((len(u),3))
                    delta[:,2] = (.048 if p<1 else .037)*r.h*4*x*(1-x)*ramp**2*(3-2*ramp)
                    r.shift(pose,limb[0],delta,world)
            pts = r.points(pose)
            count, drift, _ = slip(r, 'walk', pts, u*length*r.fps, h*100, s/rate)
            log.writerow([r.code,v,h,round(p,5),round(rate,5),round(length/rate,4),round(speed*h*rate,5),
                          round(drift,4) if count else '-',count])


# // 12-13 (QW, owner feedback): Keep a review copy of the initial animation and measure only files already written to disk.
def measure(version, code):
    from shutil import copyfile
    src, = ART.glob(code+'*/P0*.fbx')
    dst = OUT/version/src.name
    if version == 'before' and not dst.exists():
        copyfile(src, dst)
    r = Rig(dst)
    with (dst.parent/(code+'.csv')).open('w', encoding='utf-8-sig', newline='') as stream:
        for i, name in enumerate(r.takes):
            row = audit(r, name)
            if not i:
                writer = csv.DictWriter(stream, list(row))
                writer.writeheader()
            writer.writerow(row)
            print(code, name, *(row[k] for k in ('moving', 'spine_deg', 'head_deg', 'root_bob_cm', 'slip_cm',
                                                'lowest_cm','end_gap_cm','seam_dv_cm_frame')), flush=True)
    # // 12-13 (QW, owner feedback): Keep analytical blend estimates separate from the per-take measurements.
    stride_audit(r, version)


if __name__ == '__main__':
    measure(*sys.argv[1:])
