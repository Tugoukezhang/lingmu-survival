"""Check the serialized graph, fit a tin from actual idle/chest and hanging pads, then install reviewed FBX files."""
# // 12-13 (QX-C, pet motion): Compare protected graph objects by value and connection, including the evolved additions and material slots.
import gc
import json
import hashlib
from pathlib import Path
import shutil
import sys
from qxc_motion import *


def protected(a):
    ids=set()
    digest=hashlib.sha256()
    def add(o):
        digest.update(o.id)
        digest.update(bytes(o.props_type))
        for v in o.props:
            digest.update(v.tobytes() if isinstance(v,array) else repr(v).encode())
        for c in o.elems:add(c)
    for o in a.objects:
        if o.id in (b'Geometry',b'Material',b'Texture',b'Video') or (o.id==b'Model' and o.props[-1]==b'Mesh'):
            ids.add(o.props[0])
            add(o)
    for l in a.links:
        if l.props[1] in ids or l.props[2] in ids:add(l)
    return digest.hexdigest()


# // 12-13 (QX-C, pet motion): Check original ticks, not rounded frame numbers; new quarter-second takes use fractional end frames.
def spans(a):
    return {t.props[0].decode():list(child(t,b'LocalTime').props) for t in a.takes if t.id==b'Take'}


def verify(f):
    old=Rig(OUT/'before'/f.name)
    prot=protected(old.file)
    takes=spans(old.file)
    names=set(old.takes)
    count=len(old.parent)
    del old
    r=Rig(f)
    assert prot==protected(r.file)
    assert set(r.takes)==names.union(NEW)
    ticks=spans(r.file)
    assert all(ticks[k]==t for k,t in takes.items())
    assert len(r.parent)<=60
    assert all(l.props[1] in r.file.ids and (l.props[2]==0 or l.props[2] in r.file.ids) for l in r.file.links)
    # // 12-13 (QX-C, pet motion): Check timed hits in FBX ticks rather than rounding to the closest frame. 建议
    for name,seconds in dict(tin_tuck=.25,tin_pop=.45,hit_light=.35,hit_heavy=.6,startle=.30).items():
        start,stop=ticks[r.takes[name]]
        assert abs(stop-start-fbx.SECOND*seconds)<=1,(f,name)
    for name in (NEW[0],NEW[3],*NEW[7:]):
        start,stop=ticks[r.takes[name]]
        assert 2<=(stop-start)/fbx.SECOND<=(3 if name.startswith('tin') else 4),(f,name)
    for name in motion.LOOPS.intersection(r.takes):
        p=channels(r.file,r.takes[name],[0,r.frames[name]])
        ends=r.points(p)
        assert np.max(abs(ends[1]-ends[0]))<1.e-4,(f,name)
    print(f.stem,'protected',prot[:16],len(takes),'->',len(ticks),'bones',count,'->',len(r.parent),flush=True)
    # // 12-13 (QX-C, pet motion): The existing bowl profile uses .816 R lip height. Reserve room for lining. Match the local radials of both paws. 建议
    height=rim_height(r)
    radius=STYLE[r.code][6]
    scale=min(.902/(radius+.012),.736/height)
    base=np.array([r.xyz[:,0].min()+r.xyz[:,0].max(),r.xyz[:,1].min()+r.xyz[:,1].max(),0])*.5
    frame=r.points(channels(r.file,r.takes['tin_lounge'],[0]))[0]
    paws=np.stack([frame[pts].mean(0) for _,_,pts in hands(r)])
    side,forward=(paws.mean(0)-base)[:2]/r.h
    half=abs(paws[0,0]-paws[1,0])*.5*scale/r.h
    # // 12-13 (QX-C, pet motion): Let the claws clear the gold band in projection. The palm still overlaps the round lip. 建议
    radial={'P00':1.087,'P02':1.065,'P03':1.044,'P04':1.046,'P05':1.046,'P06':1.083}[r.code]
    shift=np.sqrt(radial**2-half**2)-forward*r.sign*scale
    x=-side*scale
    y=.816-scale*height
    rec=dict(pad_radius_R=radial,rim_height_H=height,seat_depth_H=height,forward_authored_H=STYLE[r.code][7],radius_H=radius,
             height_R=scale,seat_x_R=x*(-r.sign),seat_y_R=y,seat_forward_R=shift,rim_m=.816*.56,seat_depth_m=scale*height*.56,
             forward_offset_m=shift*.56,seat_y_m=y*.56,bind_H=r.h,centre_x=base[0],centre_y=base[1],
             hand_z_H=paws[:,2].mean()/r.h,seconds={k:round(ticks[r.takes[k]][1]/fbx.SECOND,6) for k in NEW})
    # // 12-13 (QX-C, pet motion): Measure actual floor clearance at full tuck. Leave the open pose untouched and centre the closed pet inside the bowl. 建议
    end=ticks[r.takes['tin_tuck']][1]/fbx.SECOND*r.fps
    tucked=r.points(channels(r.file,r.takes['tin_tuck'],[end]))[0]
    q=(tucked-base)*np.array([-r.sign,r.sign,1.])/r.h
    centre=(q.max(0)+q.min(0))*.5
    closed=min(.615/np.ptp(q[:,2]),.66/np.linalg.norm(q[:,:2]-centre[:2],axis=1).max())
    rec.update(closed_height_R=closed,closed_x_R=-closed*centre[0],closed_forward_R=-closed*centre[1],
               closed_y_R=.09-closed*q[:,2].min(),tuck_bottom_at_open_scale_R=y+scale*q[:,2].min())
    # // 12-13 (QX-C, pet motion): Conservative sagittal clearance for the actual hinge plane, independent of the lid mesh and fur. 建议
    for deg in (70,78):
        clearance=0.
        for name in ('tin_lounge','tin_wobble'):
            sample=np.arange(0,r.frames[name]+1)
            for i in range(0,len(sample),12):
                pts=r.points(channels(r.file,r.takes[name],sample[i:i+12]))
                up=pts[:,:,2]*scale/r.h+y-.816
                fore=(pts[:,:,1]-base[1])*r.sign*scale/r.h+shift+.902
                clearance=max(clearance,np.max(np.where(up>=0,up/np.tan(np.radians(deg))-fore,0.)))
        rec['open_back_clearance_'+str(deg)+'_R']=clearance
    return {k:round(float(v),6) if not isinstance(v,dict) else v for k,v in rec.items()}


if __name__=='__main__':
    result={'units':'H = bind height, R = Gale.PetR. Local X = viewer right in Blender front view, Y up, forward toward near lip. Distances in m at R=0.56. Use uniform open seat scale = height_R * R / actual model height; offset after centring. Mirror viewer X for Unity holder facing camera. closed_* is the full tuck pose only. open_back_clearance is the backward offset for an infinite flat lid plane at the given angle during lounge/wobble, excluding fur, thickness and transitions.',
            'pets':{}}
    files=sorted((OUT/'after').glob('P*.fbx'))
    assert len(files)==12
    for src in files:
        result['pets'][src.stem[4:]]=verify(src)
        gc.collect()
    (OUT/'tin_fit.json').write_text(json.dumps(result,indent=2),encoding='utf8')
    if '--install' in sys.argv:
        for src in files:
            dest=ART/src.stem/src.name
            assert dest.read_bytes() in (src.read_bytes(),(OUT/'before'/src.name).read_bytes()),dest
            # // 12-13 (QX-C, pet motion): A stale or truncated Blender review must never qualify an asset for installation.
            qa=src.with_name(src.stem+'_qa.json')
            clips=json.loads(qa.read_text(encoding='utf8'))['clips']
            assert qa.stat().st_mtime>=src.stat().st_mtime and set(NEW)<=clips.keys()
            assert not any(reason.startswith(('stretch','collapsed')) for c in clips.values() for reason in c['fails']),src
        # // 12-13 (QX-C, pet motion): Keep the correct file intact if this shared volume runs out of space during a copy.
        for src in files:
            tmp=OUT/'pending.fbx'
            shutil.copyfile(src,tmp)
            assert tmp.read_bytes()==src.read_bytes()
            tmp.replace(ART/src.stem/src.name)
            print('Installed',src.name,flush=True)
