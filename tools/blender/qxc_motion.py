"""QX-C. Sample original take ranges, solve planted contacts, fit the actual skin and change only FBX skin/animation records."""
# // 12-13 (QX-C, pet motion): Use the FBX bind frame and each model's native sample rate. Units below are fractions of bind height. 建议
from array import array
from collections import Counter
import gc
import json
import sys
import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.sparse import csr_matrix
from qwa_motion import Rig, channels, child, label, encode_bin, encode_element, fbx
from qxc_check import OUT, ART, NEW, CODES, edges, edge_length, motion

# // 12-13 (QX-C, pet motion): Duration, accent, mass, trailing frames, nod direction, paw spacing, inner rim radius and torso advance. 建议
STYLE = {
    'P00': (2.88,.27,1.04,2, 1,.133,.426,.078),
    'P02': (2.46,.21,1.15,2,-1,.156,.432,.066),
    'P03': (2.22,.17,.82,2, 1,.184,.463,.054),
    'P04': (3.36,.36,.89,3,-1,.216,.329,.049),
    'P05': (3.78,.31,.93,3, 1,.153,.294,.044),
    'P06': (3.62,.41,.94,3,-1,.099,.442,.082),
}


def smooth(t):
    u=np.clip(t,0,1)
    return u*u*(3-2*u)


# // 12-13 (QX-C, pet motion): Preserve real frame spans including half-frame lips on 30 fps takes. Don't round a 250 ms close to a different duration. 建议
def span(r,name):
    if name in r.frames:return r.frames[name]
    duration=STYLE[r.code][0]
    if name in motion.LOOPS:
        if name.startswith('tin_'):duration=2+(duration-2)*.51
        return round(r.fps*(duration+{'idle_bold':-.11,'idle_tense':-.18,'idle_happy':-.09,'idle_soft':.15,
                                       'tin_wobble':.03}.get(name,0)))
    return r.fps*dict(tin_tuck=.25,tin_pop=.45,hit_light=.35,hit_heavy=.6,startle=.30)[name]


def chest(r):
    return 'UpperChest' if r.reverse else 'Chest' if r.code=='P03' else 'tripo::Spine_1' if r.code=='P00' else 'tripo::Spine_2'


def rim_height(r):
    return r.world(channels(r.file,r.takes['idle'],[0]))[chest(r)][0,2,3]/r.h


# // 12-13 (QX-C, pet motion): Only skin-bearing paws count for contact. The two sailors' mittens extend along opposite bind X axes. 建议
def hands(r):
    if not r.reverse:return [(leg,idx,pts) for leg,idx,pts in r.paws[:2]]
    result=[]
    for side in ('Left_','Right_'):
        bones=[side+m for m in ('UpperArm','LowerArm','Hand')]
        pts=np.flatnonzero(r.weights[bones[-1]]>.65)
        result.append((bones,pts,pts))
    return result


# // 12-13 (QX-C, pet motion): Place the weighted pad, not the end of the bone. Let the upper arm carry a smaller part of the extension. 建议
def plant(r,pose,groups,targets):
    world=r.world(pose)
    for bones,idx,pts in groups:
        gain=np.array([.25,.45,.22,.08][:len(bones)])
        mean=sum(v*r.weights[b][pts].mean() for b,v in zip(bones,gain.cumsum()) if b in r.weights)
        for _ in range(2):
            marker=np.zeros_like(targets[bones[0]])
            low=np.zeros((len(marker),len(idx)))
            for b in r.weights:
                if not np.any(r.weights[b][idx]):continue
                matrix=world[b][:,:3]@np.linalg.inv(r.bind[b])
                marker+=matrix@np.mean(np.c_[r.xyz[pts],np.ones(len(pts))]*r.weights[b][pts,None],axis=0)
                low+=(matrix[:,2]@np.c_[r.xyz[idx],np.ones(len(idx))].T)*r.weights[b][idx]
            if not bones[-1].endswith('_Hand'):marker[:,2]=low.min(1)
            delta=targets[bones[0]]-marker
            for b,v in zip(bones,gain):
                r.shift(pose,b,delta*v/mean,world)
            for b,v in zip(bones,gain.cumsum()):
                world[b][:,:3,3]+=delta*v/mean


# // 12-13 (QX-C, pet motion): Native frame sampling, independent shoulder / head / tip paths and a constant-volume rib cage. 建议
def author(r,name):
    length=span(r,name)
    times=np.linspace(0,length,int(np.ceil(length*(4 if name=='run' else 1)))+1)
    t=times/length
    angle=2*np.pi*t
    sin,cos=np.sin,np.cos
    duration,beat,gain,lag,side,spacing,radius,advance=STYLE[r.code]
    loop=name in motion.LOOPS
    tin=name.startswith('tin_')
    idle=name=='idle' or name.startswith('idle_') or name=='dizzy_idle'
    walk=name in ('walk','run')
    strike=name in ('attack','box_01')
    win=name in ('happy','cheer')
    hit=name in ('hit','hit_to_body_01','hit_heavy','hit_light')
    fall=name in ('defeat_02','faint')
    new=idle or tin or hit or name=='startle'
    pose=channels(r.file,r.takes['idle' if new else name],np.zeros_like(t) if new else times)
    spine,ribs,head=r.spine,chest(r),r.head
    root=pose[r.root][:,0]
    if new:
        for b in (r.root,spine,ribs,head,*r.ears,*r.tail):
            pose[b][:]=r.rest[b]
    def turn(b,p=0,k=0,y=0):
        r.add(pose,b,p,k,y)
    def weight(z,x=0,y=0):
        root[:]+=r.h*np.stack(np.broadcast_arrays(x,r.sign*y,z),-1)
    def delay(v,frames):
        u=t-frames/length
        return np.interp(u%1 if loop else u,t,np.broadcast_to(v,t.shape))
    def pulse(at,width):
        u=t-at
        if loop:u=(u+.5)%1-.5
        return (1-np.clip(u/width,-1,1)**2)**3
    def path(keys,values):
        return PchipInterpolator(keys,values)(t)
    def squeeze(s):
        axis=int(np.argmax(abs(r.bind[spine][2,:3])))
        pose[spine][:,2]=(1+s[:,None])**-.5
        pose[spine][:,2,axis]=1+s
    def tip(a,wag,flick=0,back=0,low=0):
        for i,b in enumerate(r.ears):
            d=delay(a,min(lag+i%2,4))
            turn(b,back+gain*12*d+delay(flick,i%2),(-1)**i*(6*d+.54*delay(flick,i%2)),-3*d)
        for i,b in enumerate(r.tail):
            d=delay(a,min(lag+1+i,4))
            sway=delay(wag,min(lag+i,4))
            f=(.65**i if b!='bone_35' else .58)*(.42 if r.code=='P03' else 1)
            turn(b,(low-9*d)*f,f*(8*d+7*sway),f*(16*sway-3*d))
        if r.reverse:
            for i,s in enumerate(('Left_','Right_')):
                d=delay(a,lag+i)
                turn(s+'Hand',10*d,(-1)**i*6*d)
                if not tin:turn(s+'UpperArm',6*d,(-1)**i*(6*d+3*delay(wag,lag)))
    targets={}
    groups=r.paws
    h=r.h
    if new and not tin:
        for leg,idx,pts in groups:
            v=np.tile(r.xyz[pts].mean(0),(len(t),1))
            v[:,2]=.003*h
            targets[leg[0]]=v
    def step(i,forward,lift):
        v=targets[groups[i][0][0]]
        v[:,1]+=r.sign*h*forward
        v[:,2]+=h*lift

    # // 12-13 (QX-C, pet motion): Three separate listening beats (sniff, ear, side glance) with unequal rests; the attitude changes the silhouette. 建议
    if idle:
        second=.57+beat*.43
        a=pulse(beat,.12 if r.code=='P03' else .19)
        b=pulse(second,.23)
        c=pulse(.90,.075)
        breath=.68*sin(angle)-.24*sin(2*angle)+.08*sin(3*angle)
        twitch=sin(angle*(9 if r.code=='P03' else 7))*(a+.7*b)
        wag=sin(angle*(2 if r.code=='P02' else 1))+.53*b
        ear=17*(pulse(beat+.11,.065)-.35*pulse(beat+.18,.07))+9*c
        back=low=0
        side_wave=sin(angle-.38)
        drive=.66*breath+.65*a-.5*b+.21*c
        lean=.014*side_wave
        reach=.012*a-.006*b
        up=.016*drive
        nod=5*drive-6*a+5*b
        yaw=side*(12*a-15*b+4*c)
        bank=side*(-6*a+8*b)
        bend=3.5*drive
        compression=.027*drive
        if name=='idle_tense':
            up=-.043+.007*drive+.004*twitch
            reach=.026-.035*b
            lean=.014*side_wave+.004*twitch
            bend=-5+2*drive
            back=19
            low=12
            nod=2+8*a-5*b
            yaw=side*(17*a-20*b)
            bank+=2*twitch
            compression=-.062+.015*drive
        elif name=='idle_soft':
            up=.012+.022*drive
            back=-7
            nod=8*a-10*b
            bank=side*(-15*a+13*b)
            yaw*=1.22
            reach=.036*(a+b)
            step(0,.063*b,.041*(pulse(second-.09,.08)+pulse(second+.09,.08)))
        elif name=='idle_happy':
            d=pulse(beat+.18,.108)
            drive=a+.64*d+.90*b-.58*pulse(beat-.12,.10)-.43*pulse(second-.13,.11)
            up=.045*drive
            bend=6*drive
            nod=9*drive+4*b
            bank*=1.6
            wag=1.65*sin(angle*(4 if r.code=='P02' else 3))
            compression=.082*drive
            for i in range(len(groups)):step(i,0,.022*(a+b))
        elif name=='idle_bold':
            lean=.044*side_wave
            up=-.024+.013*drive
            reach=.032+.029*a-.025*b
            bend=-7+5*drive
            nod=-3+10*a-6*b
            yaw=side*(19*a-14*b)
            wag=1.6*sin(2*angle)+.64*a
            compression=-.045+.038*drive
        elif name=='idle_shy':
            lean=side*(.027*a-.018*b)+.005*twitch
            reach=-.024-.031*b
            up=-.032+.016*a+.004*twitch
            nod=-9+16*a-4*b
            yaw=side*(18*a-15*b+2*twitch)
            bank+=side*(7*a-6*b)
            back=14
            low=16
            compression=-.048+.019*drive
            for i in range(2):
                step(i,-.043*delay(b,i*2),.026*(pulse(second-.084+i*.034,.08)+pulse(second+.1+i*.034,.07)))
        elif name=='dizzy_idle':
            lean=.047*sin(angle)
            up=-.025+.018*cos(2*angle)
            drive=cos(2*angle)
            reach=.02*cos(angle)
            bank=17*sin(angle+.63)
            yaw=15*sin(angle-.37)
            nod=-10+7*drive-8*b
            compression=-.036+.037*drive
        weight(up*gain,lean,reach)
        squeeze(compression)
        turn(spine,bend,-125*lean,.22*yaw)
        turn(ribs,2*delay(drive,1),48*lean,-.10*yaw)
        turn(head,delay(nod,lag),delay(bank,lag),delay(yaw,lag))
        tip(drive,wag,ear,back,low)
    # // 12-13 (QX-C, pet motion): Contact leads with a shoulder; chin snaps back then falls through, ears and plume release later. 建议
    elif hit or name=='startle':
        heavy=name=='hit_heavy'
        jump=name=='startle'
        peak=(.125 if heavy else .168)+beat*.09
        impact=path([0,peak,peak+.07,.49,.69,.87,1],[0,1,.91,-.32,.12,-.03,0])
        force=(1.18 if heavy else .82 if name=='hit_light' else 1)*gain
        drive=impact*force
        if jump:
            rise=path([0,.14,.47,.56,.79,1],[0,-.17,1,.94,-.12,0])
            weight(.115*rise*gain,side*.021*rise,-.033*rise)
            squeeze(.09*rise)
            turn(spine,8*rise,0,side*6*rise)
            turn(head,12*delay(rise,1),-7*side*rise,side*14*delay(rise,1))
            for i in range(len(groups)):step(i,-.032*rise,np.maximum(0,rise)*.11)
        else:
            recoil=delay(drive,1)
            weight(-.049*drive,side*.029*drive,-.068*drive)
            squeeze(-.106*drive)
            turn(spine,7*drive,side*7*drive,-4*side*drive)
            turn(ribs,-4*recoil,-2*side*recoil)
            turn(head,14*recoil-9*delay(drive,3),side*8*recoil,side*11*recoil)
            if heavy:
                step(1,-.089*pulse(.38,.34),.05*(pulse(.25,.14)+pulse(.57,.16)))
                step(0,.028*pulse(.68,.22),.032*pulse(.68,.18))
        tip(drive,1.48*drive,7*delay(drive,2))
    # // 12-13 (QX-C, pet motion): Keep the object centred. The pads straddle the near lip while the hind end stays behind it. 建议
    elif tin:
        rim=rim_height(r)
        wobble=name=='tin_wobble'
        bounce=name=='tin_pop'
        close=name=='tin_tuck'
        tuck=smooth((t-.08)/.92) if close else 1-smooth(t/.32) if bounce else np.zeros_like(t)
        jump=path([0,.15,.39,.48,.71,.86,1],[0,-.07,1,.96,-.26,.08,0]) if bounce else 0*t
        wave=(sin(angle)-.3*sin(2*angle)) if loop else 0*t
        blink=pulse(.66,.14) if loop else 0*t
        sway=sin(angle) if wobble else .19*wave
        drive=.41*wave+jump-tuck
        squeeze(-.051+.026*wave+.127*jump-.12*tuck)
        weight(.015*wave+.128*jump-.205*tuck+.014,.036*sway,advance-.167*tuck+.014*jump)
        turn(spine, -4+3*wave+11*jump-9*tuck,-6*sway,4*sway)
        turn(ribs,3*delay(drive,1)+3,-3*sway)
        turn(head,-7-5*blink+14*delay(jump,2)-12*tuck+2*wave,
             (16 if wobble else 9)*delay(sway,lag)+side*3*wave,10*delay(sway,lag))
        tip(drive,.82*wave+.36*sway,16*pulse(beat,.084) if loop else 0,12*tuck,-16+22*tuck)
        groups=hands(r)
        centre={'P00':-.095,'P02':-.04,'P06':-.01}.get(r.code,0)
        for i,(leg,idx,pts) in enumerate(groups):
            sign=1 if r.xyz[pts,0].mean()/h>centre else -1
            if r.reverse:
                for bone in leg:pose[bone][:]=r.rest[bone]
                turn(leg[0],0,-sign*19,-sign*(62-14*tuck))
                turn(leg[1],12,-sign*6,-sign*19)
            else:
                turn(leg[0],51-17*tuck+6*jump)
                turn(leg[1],-18-13*tuck)
                turn(leg[2],-24+9*jump)
            over=np.sqrt(radius**2-spacing**2)+.044
            z=rim-(.012 if r.reverse else .083)+.007*wave-.219*tuck+.113*jump
            targets[leg[0]]=h*np.stack([centre+sign*spacing+.015*sway,
                    r.sign*(over-.206*tuck+.015*jump),z],1)
        if not r.reverse:
            for leg,_,_ in r.paws[2:]:
                turn(leg[0],24+14*tuck)
                turn(leg[1],-26-12*tuck)
    # // 12-13 (QX-C, pet motion): Preserve gait periods, move the elastic rebound into flight and restrict the airborne reach of short legs. 建议
    elif walk or strike or win or fall:
        points=r.points(pose)
        if walk:
            run=name=='run'
            mid=.22 if r.code=='P04' else .255 if r.reverse else .29
            drive=cos(2*(angle-2*np.pi*mid))*(-1 if run else 1)
            accent=sin(angle+beat*2)
            squeeze((.047 if run else .029)*gain*drive)
            turn(spine,1.8*drive,1.6*accent,1.3*accent)
            turn(ribs,-1.3*delay(drive,1),-2.6*accent,1.4*accent)
            turn(head,2.35*delay(drive,lag),-2.5*delay(accent,lag),3.6*delay(accent,lag))
            weight(.004*gain*drive,.004*accent)
        elif fall:
            drive=pulse(.14,.13)-pulse(.32,.17)
            turn(ribs,-4*drive)
            turn(head,7*delay(drive,lag),4*side*drive)
            squeeze(-.065*drive)
        else:
            prep=pulse(.123,.12)
            launch=pulse(.32+.15*beat,.16)
            land=pulse(.612,.119)
            drive=launch-.76*prep-.82*land+.23*pulse(.785,.105)
            squeeze((.115 if strike else .092)*gain*drive)
            turn(spine,(-5 if strike else 5)*drive,3*side*drive)
            turn(ribs,3*delay(drive,1),-2*side*drive)
            turn(head,9*delay(drive,lag),5*side*delay(drive,lag))
            weight(.027*drive,0,.032*drive if strike else .009*drive)
            tip(.38*drive,.36*drive)
        for i,(leg,idx,pts) in enumerate(groups):
            v=points[:,pts].mean(1)
            v[:,2]=points[:,idx,2].min(1)
            if fall:
                v[:]=v[0]+smooth((t[:,None]-.24)/.16)*(v-v[0])
            elif walk:
                a=smooth((v[:,2]/h-.013)/.052)
                v[:,1]+=(r.xyz[pts,1].mean()-v[:,1])*a*((.63 if r.reverse else .49) if run else .21)
            else:
                v[:,2]+=.024*h*launch
                if strike:v[:,1]+=r.sign*.035*h*launch
            targets[leg[0]]=v
        del points
    # // 12-13 (QX-C, pet motion): Let the tip counterbend after the plume and the short neck take part of the chin arc. 建议
    if 'CloudTip' in pose or 'CloudFin' in pose:
        b='CloudTip' if 'CloudTip' in pose else 'CloudFin'
        d=pose[r.tail[0] if r.tail else spine][:,1]-r.rest[r.tail[0] if r.tail else spine][1]
        action=delay(np.clip(d[:,0],-17,17),2)
        turn(b,-.44*action+(16 if tin else 0),.51*delay(np.clip(d[:,1],-20,20),2),-.57*action)
    if 'CloudNeck' in pose:
        d=pose[head][:,1]-r.rest[head][1]
        pose['CloudNeck'][:,1]+=.32*np.clip(d,-16,16)
    if 'CloudEar0' in pose:
        for i in range(2):
            d=delay(np.clip(pose[head][:,1,0]-r.rest[head][1,0],-12,12),2+i)
            turn('CloudEar'+str(i),d+(12*pulse(beat+.09*i,.081) if idle or tin else 0),(-1)**i*.5*d)
    if targets:plant(r,pose,groups,targets)
    if not tin:
        root[:,2]+=np.maximum(0,.002*h-r.points(pose)[:,:,2].min(1))
    for b in r.parent:
        if loop:pose[b][-1]=pose[b][0]
        pose[b][:,1]=np.degrees(np.unwrap(np.radians(pose[b][:,1]),axis=0))
    return times,pose


# // 12-13 (QX-C, pet motion): Re-solve the marked soles after changing skin gradients. Never change non-bone object tracks on existing takes. 建议
def bake(src):
    from qxc_skin import prepare,relax,write
    import psutil
    r=prepare(src)
    a=r.file
    clips={name:author(r,name) for name in (*r.takes,*NEW)}
    print('posed',src.stem,psutil.Process().memory_info().peak_wset//1048576,flush=True)
    relax(r,clips)
    for name in ('idle','walk','run','faint','defeat_02',*NEW):
        if name in clips:clips[name]=author(r,name)
    for name,(times,pose) in clips.items():
        take=r.takes.get(name)
        if not take:
            source=r.takes['idle']
            take=source.rsplit('|',1)[0]+'|'+name
            a.duplicate(source,take)
        # // 12-13 (QX-C, pet motion): Array views are shared while writing a single take, then released.
        samples=[dict(zip(pose,frame)) for frame in zip(*pose.values())]
        assert all(np.isfinite(v).all() for v in pose.values())
        a.put(take,times,samples)
    write(a,OUT/'after'/src.name)
    print('wrote',src.stem,psutil.Process().memory_info().peak_wset//1048576,flush=True)


if __name__=='__main__':
    for source in sorted((OUT/'before').glob('P*.fbx')):
        if len(sys.argv)==1 or source.stem in sys.argv[1:] or source.stem[:3] in sys.argv[1:]:
            bake(source)
            gc.collect()
