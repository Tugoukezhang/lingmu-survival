"""Reopen the delivered FBX, check joints and subframes, and render the two P7 plates."""
import csv
import hashlib
import io
import json
import math
import mmap
from pathlib import Path
import runpy
import shutil
import struct
import subprocess
import sys

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import bpy
import numpy as np
from mathutils import Matrix, Vector
from anim_v4_fbx import AnimationFile, FPS, SECOND, SOURCE, TARGET, OUT, aliases, child
from anim_v4_hero import END, VIEWS, times
from rig_v4_hero_plates import named_actions


def world_verts(obj, graph):
    obj = obj.evaluated_get(graph)
    v = np.empty(len(obj.data.vertices)*3, np.float32)
    obj.data.vertices.foreach_get("co", v)
    m = np.array(obj.matrix_world)
    return v.reshape(-1,3) @ m[:3,:3].T + m[:3,3]


def topology(obj):
    me = obj.data
    me.calc_loop_triangles()
    faces = np.array([f.vertices[:] for f in me.loop_triangles], np.int32)
    loops = np.array([f.loops[:] for f in me.loop_triangles], np.int32)
    uv = np.array([p.uv[:] for p in me.uv_layers.active.data], np.float32)[loops]
    return faces, uv


def unit(v):
    return v/np.linalg.norm(v)


def palm(joints, side):
    wrist = joints[side+"_Hand"]
    mid = joints[side+"_MiddleProximal"]-wrist
    f = unit(mid)
    ac = joints[side+"_IndexProximal"]-joints[side+"_PinkyProximal"]
    a = unit(ac-f*np.dot(ac,f))
    palm_dir = np.cross(f,a) * (-1 if side=="Right" else 1)
    return wrist+np.linalg.norm(mid)*(.55*f+.28*palm_dir), a, f


def axe_geometry(height):
    path = SOURCE.parents[2]/"Props/T01_axe/T01_axe.fbx"
    prior = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(path),use_anim=False,use_image_search=False)
    obj = next(o for o in set(bpy.data.objects)-prior if o.type=="MESH")
    xyz = world_verts(obj,bpy.context.evaluated_depsgraph_get())
    size = np.ptp(xyz,axis=0)
    centre = (xyz.max(0)+xyz.min(0))/2
    a,w = np.argsort(-size)[:2]
    along, work = np.eye(3)[[a,w]]
    if np.dot(centre,along)<0: along *= -1
    if np.dot(centre,work)<0: work *= -1
    src = np.stack((np.cross(work,along),along,work)).T
    scale = (.44/1.35)*height/size[a]
    tip = centre + along*size[a]*.5 + work*size[w]*.16
    face,uv = topology(obj)
    return dict(axe=xyz@src*scale,axe_tip=tip@src*scale,axe_faces=face,axe_uv=uv,
                axe_texture=np.frombuffer(next((path.parent/"Textures").glob("*.jpg")).read_bytes(),np.uint8))


def stamp(f):
    bpy.context.scene.frame_set(math.floor(f),subframe=f-math.floor(f))


def object_bytes(path):
    """Hash on-disk property records, including the original compressed array bytes."""
    def header(p):
        end,count,length,chars=struct.unpack_from("<IIIB",data,p)
        props=p+13+chars
        return end,props+length,props,bytes(data[p+13:props])

    def digest_node(p,digest):
        end,inside,_,_=header(p)
        digest.update(struct.pack("<I",end-p))
        digest.update(memoryview(data)[p+4:inside])
        while inside<end-13:
            inside=digest_node(inside,digest)
        digest.update(memoryview(data)[inside:end])
        return end

    hashed={}
    with path.open("rb") as stream, mmap.mmap(stream.fileno(),0,access=mmap.ACCESS_READ) as data:
        if struct.unpack_from("<I",data,23)[0]!=7400:
            raise ValueError("Expected a binary FBX 7.4")
        p=27
        while p<len(data):
            end,inside,_,kind=header(p)
            if kind==b"Objects": break
            if end<=p: raise ValueError("FBX Objects section missing")
            p=end
        while inside<end-13:
            stop,_,props,kind=header(inside)
            assert data[props:props+1]==b"L"
            key=struct.unpack_from("<q",data,props+1)[0]
            exact=hashlib.sha256(memoryview(data)[inside:stop]).digest()
            digest=hashlib.sha256()
            digest_node(inside,digest)
            hashed[key]=(exact,digest.digest(),kind)
            inside=stop
    return hashed


def inspect_motion(render):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(TARGET),anim_offset=0,use_image_search=False)
    arm, = (o for o in bpy.data.objects if o.type=="ARMATURE")
    mesh, = (o for o in bpy.data.objects if o.type=="MESH")
    acts = {a.name.split("|")[-1]:a for a in bpy.data.actions if a.name.split("|")[-1] in END}
    acts.update(named_actions([a for a in bpy.data.actions if a not in acts.values()]))
    graph = bpy.context.evaluated_depsgraph_get()
    arm.animation_data.action = None
    for b in arm.pose.bones:
        b.matrix_basis = Matrix.Identity(4)
    stamp(0)
    bind = world_verts(mesh,graph)
    arm.animation_data.action = acts["idle"]
    stamp(0)
    idle = world_verts(mesh,graph)
    mouth=(arm.matrix_world@arm.pose.bones["Head"].matrix).inverted() @ Vector((.009,-.166,.660))
    ground = float(idle[:,2].min())
    height = float(np.ptp(idle[:,2]))
    a,b = np.array([e.vertices[:] for e in mesh.data.edges]).T
    ref = np.maximum(np.linalg.norm(bind[a]-bind[b],axis=1), np.linalg.norm(idle[a]-idle[b],axis=1))
    valid = np.minimum(np.linalg.norm(bind[a]-bind[b],axis=1), np.linalg.norm(idle[a]-idle[b],axis=1))>1e-6
    ref[~valid]=np.inf
    prop = axe_geometry(height)
    records, joins = {}, {}
    display_poses, display_joints = [], []
    bones = [side+"_"+n for side in ("Left","Right") for n in (
        "Hand","MiddleProximal","IndexProximal","PinkyProximal","Foot","Toes","LowerLeg","UpperArm","Eye")]
    bones += ["Hips","Head"]
    for name, end in END.items():
        arm.animation_data.action=acts[name]
        frames = sorted(set(times(name)) | set(np.arange(0,end,.5)) | set(VIEWS[name]))
        best = 0
        sink, slide, offshaft = 0.,0.,0.
        peak, first, last = {}, None, None
        tip_track, gap_track, weight_shift, bites = [],[],{},{}
        for frame in frames:
            stamp(float(frame))
            xyz=world_verts(mesh,graph)
            joints={n:np.array(arm.matrix_world @ arm.pose.bones[n].head) for n in bones}
            grips={s:palm(joints,s) for s in ("Right","Left")}
            point, along, work=grips["Right"]
            tip=point+np.stack((np.cross(work,along),along,work)).T@prop["axe_tip"]
            if first is None:
                first=xyz.copy()
                anchors=np.array([joints[n] for n in bones if n.endswith(("_Foot","_Toes"))])
            now=np.array([joints[n] for n in bones if n.endswith(("_Foot","_Toes"))])
            slide=max(slide, float(np.linalg.norm(now-anchors,axis=1).max())/height)
            support=grips["Left"][0]-point
            gap=np.linalg.norm(np.cross(support,along))/height
            offshaft=max(offshaft,float(gap))
            if name=="axe_chop":
                tip_track.append([float(frame),*tip.tolist(),*joints["Hips"].tolist()])
                if frame in (25.2,34.8,46):
                    rear=joints["Right_Foot"][:2]
                    stance=joints["Left_Foot"][:2]-rear
                    weight_shift[str(frame)]=round(float(np.dot(joints["Hips"][:2]-rear,stance) /
                                                          np.dot(stance,stance)),4)
            if name.startswith("fish") or name=="axe_chop":
                gap_track.append((round(float(gap),4), float(frame)))
            if name=="eat" and frame in (12,15,18):
                lip=np.array(arm.matrix_world @ arm.pose.bones["Head"].matrix @ mouth)
                bites[str(frame)]=round(float(np.linalg.norm(point+.017*work-lip)/height),5)
            ratio=np.linalg.norm(xyz[a]-xyz[b],axis=1)/ref
            i=int(np.argmax(ratio))
            if ratio[i]>best:
                best=float(ratio[i])
                owners=[]
                for v in (a[i],b[i]):
                    groups=sorted(mesh.data.vertices[int(v)].groups,key=lambda g:-g.weight)
                    owners.append([(mesh.vertex_groups[g.group].name,round(g.weight,2)) for g in groups])
                peak=dict(frame=float(frame),edge=[int(a[i]),int(b[i])],owners=owners)
            sink=min(sink,float((xyz[:,2].min()-ground)/height))
            if frame in VIEWS[name]:
                display_poses.append((name,frame,xyz.astype(np.float32)))
                display_joints.append((name,frame,np.array([joints[n] for n in bones],np.float32)))
            if frame==end:
                last=xyz
        records[name]=dict(stretch_max=round(best,6),sink_H=round(sink,7),
                           foot_toe_drift_H=round(slide,7),samples=len(frames),worst=peak)
        if gap_track:
            records[name]["support_hand_to_shaft_max_H"]=round(offshaft,6)
        if name in ("sit_idle","fish_wait"):
            records[name]["loop_vertex_delta_H"]=round(float(np.linalg.norm(last-first,axis=1).max()/height),8)
        if name=="axe_chop":
            # Same 1 m reach and 1.35 m hero scale as the gameplay interaction.
            units=1.35/height
            centre=np.array([0.,-1./units])
            closest=min(tip_track,key=lambda row:np.linalg.norm(np.array(row[1:3])-centre))
            hit=next(row for row in tip_track if row[0]==34.8)
            records[name]["hit"]={
                "frame":hit[0],"seconds":hit[0]/FPS,"after_from_s":round(hit[0]/FPS-1.05,6),
                "closest_approach_sample_frame":closest[0],
                "tip_m_right_forward_above_ground":[round(-hit[1]*units,5),round(-hit[2]*units,5),
                                                       round((hit[3]-ground)*units,5)],
                "distance_to_trunk_axis_m":round(float(np.linalg.norm(np.array(hit[1:3])-centre)*units),6),
                "review_trunk_radius_m":.16}
            records[name]["hips_projection_rear_0_front_1"]=weight_shift
        if name.startswith("fish"):
            joins[name]=(first,last)
        if bites:
            records[name]["snack_centre_to_lips_H"]=bites
        print("POSE",name,round(best,4),"sink",round(sink,4),"drift",round(slide,6),
              "grip",max(gap_track,default=None),peak,flush=True)
    for src,dest in (("fish_cast","fish_wait"),("fish_wait","fish_reel")):
        records[src]["transition_to_"+dest+"_vertex_delta_H"]=round(
            float(np.linalg.norm(joins[src][1]-joins[dest][0],axis=1).max()/height),8)
    if render:
        face,uv=topology(mesh)
        key=lambda row:(list(END).index(row[0]),row[1])
        poses=np.stack([row[2] for row in sorted(display_poses,key=key)])
        joints=np.stack([row[2] for row in sorted(display_joints,key=key)])
        payload=io.BytesIO()
        np.savez(payload,poses=poses,joints=joints,bones=bones,faces=face,uv=uv,height=height,ground=ground,
                 frame_labels=[row[1] for row in sorted(display_poses,key=key)],
                 texture=np.frombuffer(next((SOURCE.parent/"Textures").glob("*.jpg")).read_bytes(),np.uint8),**prop)
        bpy.ops.wm.read_factory_settings(use_empty=True)
        subprocess.run([shutil.which("python"),"-B",str(HERE/"anim_v4_plates.py")],
                       input=payload.getvalue(),check=True)
    return records


def main():
    if "--probe" in sys.argv:
        inspect_motion(False)
        return
    # pet_qa keeps its own untouched flags and one-based Blender frame range.
    saved_argv=sys.argv
    try:
        sys.argv=["blender","--",str(TARGET),str(OUT/"qa.json"),"every","ref=both"]
        runpy.run_path(str(HERE/"pet_qa.py"))
    finally:
        sys.argv=saved_argv
    finish(json.loads((OUT/"qa.json").read_text(encoding="utf-8")))


def finish(report):
    extra=inspect_motion(True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    names=aliases() | {n:n for n in END if n!="axe_chop"}
    original=AnimationFile(SOURCE)
    old_axe=original.stacks[names["axe_chop"]]
    old_links,old_takes=original.links,original.takes
    changed_curves={curve.props[0] for curve in original.channels(names["axe_chop"]).values()}
    protected=set(original.ids)-changed_curves
    static_count=sum(not o.id.startswith(b"Animation") for o in original.objects)
    del original
    fb=AnimationFile(TARGET)
    assert set(names.values())==set(fb.stacks)
    # FBX properties include typed arrays for the geometry, UVs, weights, bind matrices
    # and curves. Protected nodes must retain every original typed payload and child.
    src_bytes,out_bytes=object_bytes(SOURCE),object_bytes(TARGET)
    if any(src_bytes[k][1]!=out_bytes[k][1] for k in protected):
        raise ValueError("A protected FBX object's on-disk payload changed")
    assert old_axe==fb.ids[old_axe.props[0]]
    assert old_links==fb.links[:len(old_links)]
    assert old_takes==fb.takes[:len(old_takes)]
    by_name={}
    with (OUT/"clips.csv").open("w",encoding="utf-8-sig",newline="") as handle:
        writer=csv.writer(handle)
        writer.writerow(("clip","FBX take","start_frame_24fps","end_frame_24fps","duration_s","change"))
        for name,take in names.items():
            entry=next(t for t in fb.takes if t.props==[take.encode()])
            start,end=child(entry,b"LocalTime").props
            lo,hi=start*FPS/SECOND,end*FPS/SECOND
            raw,= (k for k in report["clips"] if take.startswith(k) and
                   (take==k or take.startswith(k+".") or len(k.encode())>=48))
            c=report["clips"][raw].copy()
            c.update(pet_qa_name=raw,fbx_take=take,fbx_frames=[lo,hi])
            by_name[name]=c
            writer.writerow((name,take,f"{lo:g}",f"{hi:g}",f"{(end-start)/SECOND:.9f}",
                             "revised" if name=="axe_chop" else "new" if name in END else "original"))
    report["clips"]=by_name
    report["authored_subframe_checks"]=extra
    report["fps"]=FPS
    for key,path in (("source_sha256",SOURCE),("fbx_sha256",TARGET)):
        with path.open("rb") as handle:
            report[key]=hashlib.file_digest(handle,"sha256").hexdigest()
    report["preservation"]={"unaltered_original_takes":len(old_takes)-2,"unchanged_nonanimation_objects":static_count,
                             "byte_identical_protected_object_payloads":len(protected),
                             "byte_identical_complete_static_records":sum(
                                 not v[2].startswith(b"Animation") and v[0]==out_bytes[k][0] for k,v in src_bytes.items())}
    hit_ticks=round(1.45*SECOND)
    assert any(hit_ticks in child(c,b"KeyTime").props[0] for c in fb.channels(names["axe_chop"]).values())
    report["authored_gate_pass"]=all(c["stretch_max"]<=1.8 and c["sink_H"]>=-.02 for c in extra.values())
    report["requested_thresholds"]={"stretch_max":1.8,"sink_H_min":-.02}
    report["all_clips_pass_requested_thresholds"]=all(c["stretch_max"]<=1.8 and
        c["sink_H"]>=-.02 and all("stretch (" not in warning and "sinks into ground" not in warning
                                  for warning in c["fails"]) for c in by_name.values()) and report["authored_gate_pass"]
    (OUT/"qa.json").write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding="utf-8")
    if not report["all_clips_pass_requested_thresholds"]:
        raise ValueError("Inspect the recorded stretch and ground measurements in qa.json")


if __name__=="__main__":
    main()
