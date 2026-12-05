"""P7 hero motion. Run in Blender 4.2 background mode with factory settings."""
import math
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import numpy as np
from mathutils import Euler, Matrix, Quaternion, Vector
from anim_v4_fbx import AnimationFile, FPS, SOURCE, aliases


X, Y, Z = (Vector(v) for v in ((1, 0, 0), (0, 1, 0), (0, 0, 1)))
IDENTITY = Quaternion()
END = {"axe_chop": 71, "fish_cast": 24, "fish_wait": 48, "fish_reel": 19.2,
       "eat": 28.8, "sit_idle": 72}
VIEWS = {"axe_chop": (25.2, 31, 34.8, 46), "fish_cast": (0, 8, 14, 24),
         "fish_wait": (0, 12, 24, 36), "fish_reel": (0, 5, 11, 16),
         "eat": (2, 12, 18, 23.5), "sit_idle": (0, 19, 36, 54)}


def rotation(axis, degrees):
    return Quaternion(axis, math.radians(degrees))


def ramp(frame, table):
    """Monotone cubic interpolation. Reversals and holds have zero velocity."""
    t = np.array([row[0] for row in table], float)
    y = np.array([row[1:] for row in table], float)
    h = np.diff(t)
    delta = np.diff(y, axis=0) / h[:, None]
    slopes = np.zeros_like(y)
    for i in range(1, len(t) - 1):
        same = delta[i-1] * delta[i] > 0
        a, b = 2*h[i] + h[i-1], h[i] + 2*h[i-1]
        slopes[i, same] = (a+b) / (a/delta[i-1, same] + b/delta[i, same])
    i = int(np.clip(np.searchsorted(t, frame, side="right") - 1, 0, len(h)-1))
    u = min(1., max(0., (frame-t[i]) / h[i]))
    return (1-3*u*u+2*u**3)*y[i] + (3*u*u-2*u**3)*y[i+1] + h[i]*(
        (u-2*u*u+u**3)*slopes[i] + (u**3-u*u)*slopes[i+1])


class Pose:
    def __init__(self, base, parents):
        self.parents = parents
        self.local = {n: [Vector(t), Euler(np.radians(r), "XYZ").to_quaternion(), Vector(s)]
                      for n, (t, r, s) in base.items()}
        self.world = {}

    def matrix(self, n):
        if n not in self.world:
            parent = self.parents.get(n)
            m = self.matrix(parent) if parent else Matrix.Rotation(math.pi/2, 4, "X")
            self.world[n] = m @ Matrix.LocRotScale(*self.local[n])
        return self.world[n]

    def pos(self, n):
        return self.matrix(n).translation

    def rot(self, n):
        return self.matrix(n).to_quaternion()

    def orient(self, name, q):
        self.local[name][1] = self.rot(self.parents[name]).inverted() @ q
        self.world.clear()

    def turn(self, name, q):
        self.orient(name, q @ self.rot(name))

    def shift(self, name, world_delta):
        self.local[name][0] += self.matrix(self.parents[name]).to_3x3().inverted() @ Vector(world_delta)
        self.world.clear()

    def aim(self, name, child, direction):
        old = (self.pos(child) - self.pos(name)).normalized()
        self.turn(name, old.rotation_difference(direction.normalized()))

    def limb(self, side, upper, lower, end, target, pole):
        a, b, c = (side + "_" + n for n in (upper, lower, end))
        start = self.pos(a)
        l1, l2 = (self.pos(b)-start).length, (self.pos(c)-self.pos(b)).length
        offset = target - start
        axis = offset.normalized()
        length = np.clip(offset.length, abs(l1-l2)+0.0001, l1+l2-0.0001)
        along = (l1*l1-l2*l2+length*length)/(2*length)
        normal = (pole-axis*pole.dot(axis)).normalized()
        elbow = axis*along + normal*math.sqrt(max(0, l1*l1-along*along))
        self.aim(a, b, elbow)
        self.aim(b, c, axis*length-elbow)

    def foot(self, side, target, orientation, pole):
        self.limb(side, "UpperLeg", "LowerLeg", "Foot", target, pole)
        self.orient(side+"_Foot", orientation)

    def hand(self, side, wrist, q, pole, twist_share):
        self.limb(side, "UpperArm", "LowerArm", "Hand", wrist, pole)
        hand, forearm = side+"_Hand", side+"_LowerArm"
        axis = (self.pos(hand)-self.pos(forearm)).normalized()
        dq = q @ self.rot(hand).inverted()
        if dq.w < 0:
            dq.negate()
        twist = 2*math.atan2(Vector((dq.x, dq.y, dq.z)).dot(axis), dq.w)
        self.turn(forearm, Quaternion(axis, twist*twist_share))
        self.orient(hand, q)

    def values(self, previous):
        out = {}
        for name, (t, q, s) in self.local.items():
            e = q.to_euler("XYZ", previous[name]) if name in previous else q.to_euler("XYZ")
            previous[name] = e
            out[name] = (tuple(t), np.degrees(e), tuple(s))
        return out


def hand_axes(pose, side):
    start = pose.pos(side+"_Hand")
    middle = pose.pos(side+"_MiddleProximal") - start
    f = middle.normalized()
    across = pose.pos(side+"_IndexProximal") - pose.pos(side+"_PinkyProximal")
    a = (across - f*across.dot(f)).normalized()
    return f, a, middle.length


def basis(f, a):
    return Matrix((f, a, f.cross(a))).transposed().to_quaternion()


def grip(p, side, point, forward, across, pole, twist_share=.58):
    """Use the same finger landmarks and palm offset as PlayerMover.PositionTool."""
    f, a, length = hand_axes(p, side)
    new_a = across.normalized()
    new_f = (forward-new_a*forward.dot(new_a)).normalized()
    q = basis(new_f, new_a) @ basis(f, a).inverted() @ p.rot(side+"_Hand")
    palm = new_f.cross(new_a) * (-1 if side == "Right" else 1)
    wrist = point - (new_f*.55+palm*.28)*length
    p.hand(side, wrist, q, pole, twist_share)


# Hips offset (x/y/z), torso pitch/yaw, then right grip (x/y/z),
# shaft elevation and lateral bearing. All positions use the source rig units.
AXE = [
    (0,    0,0,-.034,    5,-9,    -.073,-.155,.49,    48,-12),
    (14,  -.013,.010,-.040, 0,-26, -.104,-.112,.555,  76,-16),
    (25.2,-.034,-.012,-.030, -8,-48,-.132,-.032,.580, 147, 24),
    (28,  -.036,-.011,-.030, -9,-49,-.135,-.029,.583, 151, 25),
    (31,  -.004,-.025,-.053, 5,-23,-.145,-.210,.600,  86,-12),
    (34.8, .035,-.090,-.070, 34,18,-.067,-.370,.484,   4, -5),
    (36.4, .036,-.086,-.068, 32,20,-.065,-.356,.473,   7, -6),
    (41,   .012,-.060,-.045, 17, 7,-.066,-.258,.547,  41,-15),
    (49,   .003,-.022,-.035,  6,-6,-.067,-.195,.506,  54,-13),
    (71,   0,0,-.034,          5,-9,-.073,-.155,.49,   48,-12),
]
HOLD = (0, -.009, -.018, 6, -10, -.062, -.226, .548, 20, -7)
CAST = [
    (0,  0,0,-.023, 4,-12, -.077,-.170,.510, 48,-15),
    (4, -.005,.004,-.027,2,-18, -.087,-.157,.542, 67,-13),
    (9, -.018,.011,-.031,-5,-37, -.109,-.068,.607,128, 7),
    (12,-.010,.006,-.028,-2,-28, -.104,-.096,.619,113, 1),
    (15, .010,-.028,-.030,15,2,  -.058,-.255,.565, 12,-5),
    (18, .009,-.030,-.029,15,2,  -.054,-.271,.530,  5,-5),
    (24,*HOLD),
]
REEL = [
    (0,*HOLD),
    (2,  .005,-.016,-.028, 9,-8, -.062,-.240,.534,14,-7),
    (6, -.017,.017,-.038,-9,-27, -.091,-.121,.618,78,-9),
    (9, -.012,.007,-.029,-5,-21, -.082,-.150,.591,64,-8),
    (12,-.005,.006,-.003,-9,-14, -.067,-.156,.644,88,-7),
    (15,-.004,.004,-.007,-8,-13, -.068,-.168,.631,78,-7),
    (19.2,*HOLD),
]


class Hero:
    def __init__(self, file, names):
        self.parents = file.parent_names()
        self.idle = file.pose(file.channels(names["idle"]), 0)
        self.strike = file.pose(file.channels(names["axe_chop"]), 35)
        self.seat = file.pose(file.channels(names["sit"]), 0)
        self.stance = Pose(self.idle, self.parents)
        self.seated = Pose(self.seat, self.parents)
        self.planted = Pose(file.pose(file.channels(names["chop"]),0),self.parents)

    def posture(self, p, offsets, pitch, yaw, glance=0, nod=0):
        p.shift("Hips", offsets)
        for stem, share in (("Hips", .22), ("Spine", .25), ("Chest", .28), ("UpperChest", .25)):
            p.turn(stem, rotation(Z, yaw*share) @ rotation(X, pitch*share))
        for stem, share in (("Neck", .38), ("Head", .62)):
            p.turn(stem, rotation(Z, (glance-yaw*.64)*share) @ rotation(X, (nod-pitch*.46)*share))

    def feet(self, p, wide):
        for side, sign in (("Left", 1), ("Right", -1)):
            n = side+"_Foot"
            ofs = Vector((.027*sign, -.081 if sign==1 else .034, 0))*wide
            target = self.stance.pos(n) + ofs
            source=self.planted if wide==1 and side=="Right" else self.stance
            target.z=source.pos(n).z
            p.foot(side, target, source.rot(n), Vector((sign*.20,-1,.12)))

    def helpers(self, p, base):
        # Transport the original rig's half-rotation volume helpers with the joint.
        for side, suffix in (("Left", ".L"), ("Right", ".R")):
            for helper, driver in (("hip_vol","UpperLeg"), ("knee_vol","LowerLeg"),
                                   ("shoulder_vol","UpperArm"), ("elbow_vol","LowerArm")):
                d, h = side+"_"+driver, helper+suffix
                change = p.local[d][1] @ base.local[d][1].inverted()
                p.local[h][1] = IDENTITY.slerp(change, .5) @ base.local[h][1]
        p.world.clear()

    def tool(self, name, frame):
        if name == "fish_wait":
            angle = 2*math.pi*frame/48
            breath, bob = 1-math.cos(angle), math.sin(angle)**3
            data = np.array(HOLD, float)
            data += (0,0,0, .85*breath,0, 0,-.002*bob,.004*breath,1.5*bob,0)
        else:
            data = ramp(frame, {"axe_chop": AXE, "fish_cast": CAST, "fish_reel": REEL}[name])
        dx,dy,dz,pitch,yaw,x,y,z,angle,bearing = data
        base = self.idle.copy()
        for bone in self.strike:
            if any(f in bone for f in ("Thumb","Index","Middle","Ring","Pinky")):
                base[bone] = self.strike[bone]
        p = Pose(base, self.parents)
        nod = -6*math.sin(math.pi*max(0,min(1,(frame-8)/10))) if name=="fish_reel" else 0
        self.posture(p, (dx,dy,dz), pitch, yaw, nod=nod)
        self.feet(p, 1. if name=="axe_chop" else .38)
        alpha, phi = map(math.radians, (angle,bearing))
        shaft = Vector((math.sin(phi)*math.cos(alpha), -math.cos(phi)*math.cos(alpha), math.sin(alpha)))
        across_body = Vector((math.cos(phi), math.sin(phi), 0))
        # Cant the overhead arc away from the broad cap. At the strike the blade
        # turns down into the wood; the support palm keeps its own grip orientation.
        cant=rotation(Y,-26*min(1,max(0,(angle-25)/60)))
        shaft=cant@shaft
        across_body=cant@across_body
        blade=rotation(shaft,-70)@across_body if name=="axe_chop" else across_body
        point = Vector((x,y,z))
        # Slight protraction lets the support arm reach across the chest.
        p.turn("Left_Shoulder", rotation(Z, -22))
        grip(p,"Right",point,blade,shaft,Vector((-.85,.42,-.58)),twist_share=.52 if name=="axe_chop" else .58)
        span = .052 if name=="axe_chop" else .048
        # A two-handed grip, right hand nearer the blade / rod tip.
        grip(p,"Left",point-shaft*span,-across_body,shaft,Vector((.90,.15,-.68)))
        self.helpers(p,self.stance)
        return p

    def eat(self, frame):
        p = Pose(self.idle,self.parents)
        # The two maxima at 12 and 18 are separate bites, followed by a nod.
        x,y,z,nod,lean = ramp(frame, [
            (0,-.113,-.037,.411, 8, 3), (3,-.118,-.025,.413,13, 7),
            (7,-.093,-.127,.525, 9, 7), (12,-.030,-.166,.672,11,9),
            (15,-.047,-.186,.644, 2, 7), (18,-.027,-.167,.670,12,9),
            (21,-.062,-.177,.601,-3,5), (23.5,-.078,-.148,.544,10,4),
            (26,-.093,-.099,.475, 2,3), (28.8,-.101,-.082,.438,0,2)])
        self.posture(p,(0,-.002,-.012),lean,-6,glance=-4,nod=nod)
        self.feet(p, .12)
        # Keep the snack just above the thumb and index, slightly in front of the lips.
        raised = min(1,max(0,(z-.415)/.255))
        f = Vector((.34,-.65,-.65)).lerp(Vector((.48,.54,.69)),raised).normalized()
        a = Vector((.55,-.75,.35)).lerp(Vector((.18,-.79,.55)),raised).normalized()
        # The mouth is painted on the head. Track its sampled surface position as the head nods.
        lip_frame=p.matrix("Head") @ self.stance.matrix("Head").inverted()
        snack_at_lips=lip_frame @ Vector((.006,-.184,.659))
        finger=(f-a*f.dot(a)).normalized()
        contact,=ramp(frame,[(0,0),(6,0),(12,1),(15,.40),(18,1),(22,0),(28.8,0)])
        point=Vector((x,y,z)).lerp(snack_at_lips-finger*.017,contact)
        grip(p,"Right",point,f,a,Vector((-.85,.20,-.32)),twist_share=.30)
        self.helpers(p,self.stance)
        return p

    def sit(self, frame):
        p = Pose(self.seat,self.parents)
        phase = 2*math.pi*frame/72
        breath = (1-math.cos(phase))/2
        turn = (1-math.cos(phase))**1.5 / 2**1.5
        self.posture(p, (0,.018,-.204), -7+2*breath, -6*turn, glance=-30*turn, nod=3+2*breath)
        # Roll back onto the sitting bones while keeping the rib cage upright.
        p.turn("Hips",rotation(X,-33))
        p.turn("Spine",rotation(X,29.7))
        for side, s in (("Left",1),("Right",-1)):
            target = Vector((.054*s,-.240+.010*s,.080 if s==1 else .096))
            p.foot(side,target,self.stance.rot(side+"_Foot"),Vector((.11*s,-.05,1)))
            knee = p.pos(side+"_LowerLeg")
            wrist = knee+Vector((-.010*s,-.001,.038))
            # Lay the palms on the knees, allowing a little shoulder movement on each breath.
            p.limb(side,"UpperArm","LowerArm","Hand",wrist,Vector((.62*s,.36,-.5)))
            p.orient(side+"_Hand",self.seated.rot(side+"_Hand"))
        self.helpers(p,self.seated)
        return p

    def sample(self, name, frame):
        if name=="sit_idle":
            return self.sit(frame)
        if name=="eat":
            return self.eat(frame)
        return self.tool(name,frame)


def times(name):
    stop = END[name]
    special = {"axe_chop": (25.2,34.8,36.4), "eat": (23.5,)}.get(name, ())
    return sorted({*range(math.floor(stop)+1), float(stop), *special})


def main():
    fb = AnimationFile(SOURCE)
    names = aliases()
    hero = Hero(fb,names)
    axe = names["axe_chop"]
    for name in END:
        if name != "axe_chop":
            fb.duplicate(axe,name)
        frames = times(name)
        previous = {}
        poses = [hero.sample(name,f).values(previous) for f in frames]
        fb.put(axe if name=="axe_chop" else name, frames, poses)
    fb.save()


if __name__ == "__main__":
    main()
