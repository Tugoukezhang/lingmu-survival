"""Eight B01 takes, authored in the +Y-facing pet frame, 30 samples per second."""
import math

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

FPS = 30
# Number of intervals, including an identical closing pose for each loop.
CLIPS = {"idle":120,"hover":48,"fog_cast":36,"hurt":15,"calm":45,
         "sit_tame":144,"happy":36,"perch":180}
LOOPS = {"idle","hover","sit_tame","perch"}
SHOTS = {"idle":(0,36,82),"hover":(5,17,29),"fog_cast":(10,19,30),"hurt":(0,4,12),
         "calm":(0,23,45),"sit_tame":(0,47,99),"happy":(6,17,27),"perch":(0,54,124)}
X,Y,Z = Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1))


def curve(t, keys):
    for (a,u),(b,v) in zip(keys,keys[1:]):
        if t<=b:
            x=max(0.,(t-a)/(b-a))
            return u+(v-u)*x*x*(3-2*x)
    return keys[-1][1]


def angles(x=0.,y=0.,z=0.):
    return (Quaternion(Z,math.radians(z)) @ Quaternion(Y,math.radians(y))
            @ Quaternion(X,math.radians(x)))


def channels(name,t):
    a=math.tau*t
    sn=math.sin
    breath=sn(a)
    sit=lift=tuck=look=tilt=lean=back=droop=0.
    pitch=roll=0.
    fold=4.
    elbow=tip=3.
    beat=2.5
    twist=ear=tail_yaw=tail_lift=tail_drop=lantern=0.
    if name=="idle":
        beat+=3.7*sn(a)
        elbow+=2.4*sn(a)
        look=2.8*sn(a)
        tilt=1.7*sn(2*a)
        ear=4.*sn(2*a)
        tail_yaw=8.*sn(a)
        tail_lift=3.*sn(a)**2
        lantern=4.*sn(a-.48)
    elif name=="hover":
        q=2*a
        lift=.096+.034*sn(q-.9)
        tuck=.065+.009*sn(q-.4)
        beat=28*sn(q)
        elbow=5+8*sn(q-.72)
        tip=4+10*sn(q-1.08)
        twist=7*sn(q-.48)
        fold=10+7*sn(q+.15)
        lean=-4.8+1.5*sn(q)
        ear=6*sn(q-.65)
        look=2.5*sn(a)
        tail_yaw=10*sn(a)
        tail_lift=9+4*sn(q-.75)
        lantern=7*sn(q-1.06)
    elif name=="fog_cast":
        # Gather behind the shoulders, push both primaries forward, let the
        # tips and the heavy light continue past the body, then recover.
        wind=curve(t,[(0,0),(.29,1),(.55,-.74),(.69,-.60),(1,0)])
        hit=curve(t,[(0,0),(.29,0),(.52,1),(.72,.65),(1,0)])
        fold+=35*wind
        elbow+=13*wind
        tip+=5*wind
        beat+=18*wind-6*hit
        twist=8*wind-12*hit
        lean=5*wind-5*hit
        back=-.014*wind+.014*hit
        tuck=.008*wind
        droop=5*hit
        ear=-7*hit
        tail_lift=7*hit
        tail_yaw=10*wind
        lantern=curve(t,[(0,0),(.30,-5),(.56,7),(.75,-5),(1,0)])
        breath=0
    elif name=="hurt":
        flinch=curve(t,[(0,0),(.2,1),(.43,.70),(.75,-.13),(1,0)])
        lean=9*flinch
        tilt=6*flinch
        droop=12*flinch
        fold+=21*flinch
        beat+=11*flinch
        ear=-16*flinch
        pitch=-6*flinch
        back=-.019*flinch
        tail_yaw=-12*flinch
        lantern=7*curve(t,[(0,0),(.31,1),(.70,-.44),(1,0)])
        breath=0
    elif name in ("calm","sit_tame","perch"):
        sit=curve(t,[(0,0),(.18,.07),(.73,.94),(1,1)]) if name=="calm" else 1
        fold+=49*sit
        elbow+=44*sit
        tip+=30*sit
        beat-=27*sit
        twist=-13*sit
        droop=22*sit
        lean=-7*sit
        ear=-7*sit
        tail_yaw=6*sit
        tail_lift=43*sit
        if name=="calm":
            breath=0
            lantern=5*math.sin(2*a)*(1-t)
        else:
            look=(8 if name=="perch" else 3.5)*sn(a)
            tilt=(3.2 if name=="perch" else 1.8)*sn(a)
            droop+=(1.7*sn(2*a) if name=="perch" else 1.1*sn(a))
            ear+=2.5*sn(2*a)
            tail_yaw+=4.5*sn(a)
            lantern=2.5*sn(a)
        if name=="perch":
            tail_drop=1
            droop-=9.
            tail_lift=0
    elif name=="happy":
        hop=curve(t,[(0,0),(.20,0),(.48,1),(.74,0),(1,0)])
        dip=curve(t,[(0,0),(.16,1),(.33,0),(.66,0),(.77,.7),(1,0)])
        nuzzle=curve(t,[(0,0),(.22,.38),(.46,1),(.70,.63),(1,0)])
        lift=.13*hop
        sit=.30*dip
        tuck=.031*hop
        back=.027*nuzzle
        lean=-7*nuzzle
        droop=13*nuzzle
        look=10*nuzzle
        tilt=-8*nuzzle
        beat+=18*hop
        fold+=10*dip
        ear=9*sn(a)*nuzzle
        tail_yaw=15*sn(2*a)*nuzzle
        tail_lift=10*hop+24*dip
        lantern=8*sn(2*a-.45)*nuzzle
        breath=0
    return locals()


def animate(arm,body,region):
    scene=bpy.context.scene
    scene.render.fps=FPS
    scene.render.fps_base=1
    bones=arm.pose.bones
    rest={b.name:b.matrix_local.to_quaternion() for b in arm.data.bones}
    bind=np.array([v.co[:] for v in body.data.vertices])
    feet=(region==0)&(bind[:,2]<.049)
    dg=bpy.context.evaluated_depsgraph_get()
    arm.animation_data_create()
    for b in bones:
        b.rotation_mode="QUATERNION"

    def turn(n,q):
        bones[n].rotation_quaternion=rest[n].inverted() @ q @ rest[n]

    def aim(n,vector):
        b=bones[n]
        existing=b.tail-b.head
        q=existing.rotation_difference(vector)
        orient=b.matrix.to_quaternion()
        b.rotation_quaternion=b.rotation_quaternion @ orient.inverted() @ q @ orient
        bpy.context.view_layer.update()

    def leg(side,delta,foot_pitch):
        thigh,shin,paw=[bones[n+"."+side] for n in ("Thigh","Shin","Paw")]
        hip=thigh.head.copy()
        target=paw.bone.head_local+delta
        line=target-hip
        dist=max(.00001,min(line.length,thigh.length+shin.length-1e-8))
        axis=line.normalized()
        start=thigh.bone.head_local
        old_axis=(paw.bone.head_local-start).normalized()
        pole=shin.bone.head_local-start
        pole-=old_axis*old_axis.dot(pole)
        if pole.length<.001:
            pole=Y.copy()
        pole-=axis*pole.dot(axis)
        pole.normalize()
        along=(thigh.length**2-shin.length**2+dist**2)/(2*dist)
        knee=hip+axis*along+pole*math.sqrt(max(0,thigh.length**2-along**2))
        aim(thigh.name,knee-hip)
        aim(shin.name,target-shin.head)
        # Cancel inherited knee rotation so a planted paw stays flat.
        basis=shin.matrix.to_quaternion() @ shin.bone.matrix_local.to_quaternion().inverted()
        turn(paw.name,basis.inverted() @ angles(foot_pitch))

    for name,end in CLIPS.items():
        action=bpy.data.actions.new(name)
        action.use_fake_user=True
        action.use_cyclic=name in LOOPS
        arm.animation_data.action=action
        previous={}
        for frame in range(end+1):
            scene.frame_set(frame)
            c=channels(name,frame/end)
            for pb in bones:
                pb.matrix_basis=Matrix.Identity(4)
            s=c["sit"]; breath=c["breath"]
            rise=c["lift"]
            hip_offset=Vector((0,c["back"]-.040*s,rise-.120*s))
            bones["Hips"].location=rest["Hips"].inverted() @ hip_offset
            turn("Hips",angles(5*s+c["pitch"]*.28))
            turn("Spine1",angles(c["lean"]*.29+.65*breath))
            turn("Spine2",angles(c["lean"]*.34+.68*breath))
            turn("Chest",angles(c["lean"]*.37+.45*breath,c["tilt"]*.16,c["look"]*.12))
            turn("Neck",angles(-.45*c["droop"],.34*c["tilt"],.37*c["look"]))
            turn("Head",angles(-.55*c["droop"]+.6*breath,.50*c["tilt"],.51*c["look"]))
            for side,sign in (("L",-1),("R",1)):
                ear=c["ear"]
                turn("Ear1."+side,angles(-ear*.37,sign*(ear*.59+c["tilt"]*.18)))
                turn("Ear2."+side,angles(-ear*.20,sign*ear*.26))
                turn("WingShoulder."+side,angles(c["twist"],-sign*c["beat"],-sign*c["fold"]))
                turn("WingForearm."+side,angles(c["twist"]*.25,-sign*(c["beat"]*.22),
                                                -sign*c["elbow"]))
                turn("WingTip."+side,angles(c["twist"]*.17,-sign*(c["beat"]*.12),-sign*c["tip"]))
            for i in range(5):
                drop=(41,14,8,7,3)[i]*c["tail_drop"]
                lift=(.49,.31,.15,.08,.04)[i]*c["tail_lift"]
                if name in {"calm","sit_tame"}:
                    # Roll the underside of the thick tail clear of the floor;
                    # counter-rotate the return of the curl to keep it relaxed.
                    lift+=(18,-6,-8,-3,-1)[i]*s
                yaw=(.37,.29,.24,.16,.11)[i]*c["tail_yaw"]
                turn("Tail"+str(i+1),angles(-c["tail_drop"]*i*1.8,lift-drop,yaw))
            turn("Lantern",angles(c["lantern"]*.68,c["lantern"],0))
            bpy.context.view_layer.update()
            foot_delta=Vector((0,.034*s-c["tuck"]*.83,rise+c["tuck"]))
            for side in ("L","R"):
                leg(side,foot_delta,-18*min(1,max(0,c["tuck"]/.065)))
            bpy.context.view_layer.update()
            ev=body.evaluated_get(dg)
            pos=np.empty(len(bind)*3,np.float32)
            ev.data.vertices.foreach_get("co",pos)
            sole=float(pos.reshape(-1,3)[feet,2].min())
            clearance=rise+max(0,c["tuck"])*.62
            bones["Root"].location=rest["Root"].inverted() @ (Z*(clearance-sole))
            for pb in bones:
                q=pb.rotation_quaternion.copy()
                if pb.name in previous:
                    q.make_compatible(previous[pb.name])
                pb.rotation_quaternion=q
                previous[pb.name]=q
                pb.keyframe_insert("rotation_quaternion",frame=frame,group=pb.name)
                if pb.name in {"Root","Hips"}:
                    pb.keyframe_insert("location",frame=frame,group=pb.name)
        for fc in action.fcurves:
            for key in fc.keyframe_points:
                key.interpolation="LINEAR"
        print("TAKE",name,end/FPS,"s",flush=True)
    arm.animation_data.action=None
    for pb in bones:
        pb.matrix_basis=Matrix.Identity(4)
    scene.frame_set(0)
