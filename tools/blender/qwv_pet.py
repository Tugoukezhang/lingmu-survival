"""blender -b --factory-startup -t 2 -P tools/blender/qwv_pet.py -- [P00 ...]
Keep the incoming FBX transform graph and every bind matrix. Author new skinned geometry in Blender.
"""
# // 12-13 (QW, owner feedback): A standard FBX re-export changes Tripo's bone axes. Use Blender for mesh data and the project's binary writer for the intact bind graph.
from array import array
from pathlib import Path
from math import pi, sin, cos
import json
import sys
# // 12-13 (QW, owner feedback): CPython also evaluates the unexported garment fit against the new A2 poses.
if __name__ == '__main__':
    import bpy
import numpy as np
sys.path.insert(0, str(Path(__file__).parent))
from anim_v4_fbx import AnimationFile, label, child, encode_bin, encode_element

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / 'unity/Assets/Art/Characters'
OUT = ROOT / 'art/raw/qwv_check'
# // 12-13 (QW, owner feedback): Approved height, head, leg, trunk and face centre in the base mesh coordinates. 建议
FIT = {
    'fox':      (1.22, .90, .12, .10, -.096, .205, .46),
    'pup':      (1.25, .90, .15, .08, -.054, .162, .47),
    'acorn':    (1.20, .92, .15, .10, 0, .23, .30),
    'shark':    (1.30, .88, .15, .12, 0, .05, .485),
    'starbear': (1.28, .90, .12, .10, 0, .015, .515),
    'shadecat': (1.25, .90, .14, .12, 0, .345, .41),
}
CREAM, GOLD, LIGHT, SILVER, FLAME, RED, LEAF, WOOD, FROST, ICE, NAVY, SEA, NIGHT, CHECK, PLUM, ROSE = range(16)
# // 12-13 (QW, owner feedback): Duplicate only the luminous swatches so thread, cord and pale lining do not glow with the gems. 建议
LIT_GOLD, LIT_ROSE, LIT_CREAM, LIT_SILVER, FIRE_TIP, ICE_CORE, STARS, PLUME, WINDOW, SNOW_TIP = range(16,26)
X, Y, Z = np.eye(3)
S = (-1, 1)


# // 12-13 (QW, owner feedback): Smooth transitions at the collar and knees. Keep the weighted soles and toe roll unchanged. 建议
def ramp(value, lo, hi):
    t = np.clip((value-lo)/(hi-lo), 0, 1)
    return t*t*(3-2*t)


def fit(v, pet):
    _, head, leg, torso, cx, cy, jaw = FIT[pet]
    x, y, z = v.T.copy()
    upright = pet in ('shark', 'starbear')
    knee = dict(fox=.26, pup=.29, acorn=.165, shark=.135, starbear=.21, shadecat=.21)[pet]
    shoulder = ramp(z, .075, knee+.03)
    face = ramp(z, jaw-.07, jaw+.09)
    if not upright:
        face *= ramp(y, -.15, .075) if pet != 'acorn' else ramp(y, -.03, .17)
    lift = leg*knee*shoulder
    if upright:
        lift += torso*np.clip(z-knee, 0, jaw-knee)
        if pet == 'starbear':
            v[:, 0] += x*.1*shoulder*(1-face)
    else:
        v[:, 1] += np.clip(y,-.2,.20)*torso*shoulder
        if pet == 'acorn':
            lift += shoulder*.024
    v[:] -= (1-head)*face[:,None]*(np.stack((x,y,z),1)-[cx,cy,jaw])
    v[:, 2] += lift
    if pet == 'pup':
        # // 12-13 (QW, owner feedback): Turn up the folded ear tips without moving the original ear holes or their bones. 建议
        side = ramp(abs(x-cx),.161,.244)*ramp(z,.57,.69)*ramp(.37-y,.04,.15)*ramp(y,-.19,-.06)
        v[:, 2] += side*(.083+.25*(.82-z))
        v[:, 1] -= .04*side
        tail = ramp(-y,.23,.35)*ramp(z,.29,.44)*ramp(x,.02,.19)
        v[:, 0] += tail*(x-.13)*.23
        v[:, 2] -= tail*lift
    if pet == 'shark':
        # // 12-13 (QW, owner feedback): Tuck the old second anchor into the cap and flatten only the fabric under the compass. 建议
        brim = ramp(z,.818,.918)*ramp(.217-abs(x),.01,.083)
        v[:, 1] += brim*(.047-v[:,1])*.73
        v[:, 2] -= brim*.06
        v[:, 1] -= .029*ramp(y,.19,.26)*(1-ramp(abs(z-.26),.01,.094))
    if pet == 'starbear':
        # // 12-13 (QW, owner feedback): Tuck the scarf fringe under the checked lining at the back of the blanket. 建议
        v[:,1] += .035*ramp(-y,.13,.176)*ramp(z,.275,.346)*(1-ramp(z,.426,.50))
        # // 12-13 (QW, owner feedback): Raise only the outside nap of the forearm to seat the plaid on the outward side of the wrist. 建议
        v[:,2] += .031*ramp(abs(x),.182,.237)*ramp(z,.41,.465)*(1-ramp(z,.495,.558))
    if pet == 'shadecat':
        # // 12-13 (QW, owner feedback): Separate the existing brush from the new crescent by spreading its upper half. 建议
        brush = ramp(-y,.045,.22)*ramp(z,.39,.72)
        v[:, 0] += brush*(.177-.34*x)
        v[:, 2] -= .052*brush
    if pet == 'fox':
        tail = ramp(-y,.12,.28)*ramp(z,.31,.55)
        v[:, 2] -= tail*lift
        # // 12-13 (QW, owner feedback): Keep the original red cord and tassel while fitting the old bell inside the paper body. 建议
        bell = ramp(y,.35,.39)*(1-ramp(abs(z-.30),.07,.106))
        v[:,1] += bell*(.442-v[:,1])*.84
        v[:,0] += bell*(cx-x)*.33
    return v


# // 12-13 (QW, owner feedback): Rounded cross sections with longitudinal UVs. Attachment roots overlap the coat, tips taper to soft caps. 建议
def unit(a):
    return a / max(np.linalg.norm(a), 1e-10)


class Plush:
    def __init__(self, path):
        self.path = path
        self.pet = path.stem[4:]
        self.key = path.stem+'_evo'
        self.uv = json.loads((OUT/(self.key+'_uv.json')).read_text())
        self.file = AnimationFile(path)
        self.geo, = [o for o in self.file.objects if o.id == b'Geometry']
        v = np.array(child(self.geo,b'Vertices').props[0]).reshape(-1,3)
        self.h = np.ptp(v[:,2])
        self.sign = -1 if self.pet in ('shark','starbear') else 1
        self.axis = np.array([1,self.sign,1])*self.h
        self.original = len(v)
        self.verts = fit(v/self.axis,self.pet).tolist()
        self.tri, self.tex, self.weights, self.parts = [], [], {}, []
        self.bone = None
        self.group = ''

    def attach(self, group, bone):
        self.group, self.bone = group, bone

    def surface(self, color, rings, sides, star=0, rotate=0):
        first = len(self.verts)
        u, v, U, V = self.uv[str(color)]
        for i,(c,a,b) in enumerate(rings):
            for j in range(sides):
                phi = j*2*pi/sides+rotate
                w = 1-star if j%2 else 1
                self.verts.append(c+w*(cos(phi)*a+sin(phi)*b))
                if i == 0: continue
                p = first+(i-1)*sides+j
                q = first+(i-1)*sides+(j+1)%sides
                s0, s1 = [u+(U-u)*k/sides for k in (j,j+1)]
                t0, t1 = [v+(V-v)*k/(len(rings)-1) for k in (i-1,i)]
                self.tri.extend(((p,q,q+sides),(p,q+sides,p+sides)))
                self.tex.extend(((s0,t0),(s1,t0),(s1,t1),(s0,t0),(s1,t1),(s0,t1)))
        end = len(self.verts)-sides
        for j in range(1,sides-1):
            self.tri.extend(((first,first+j+1,first+j),(end,end+j,end+j+1)))
            self.tex.extend([((u+U)/2,v)]*3+[((u+U)/2,V)]*3)
        last = len(self.verts)
        self.parts.append((self.group,first,last))
        for bone, weight in (self.bone.items() if isinstance(self.bone,dict) else [(self.bone,1.)]):
            self.weights.setdefault(bone,[]).extend((i,weight) for i in range(first,last))

    # // 12-13 (QW, owner feedback): Parallel transport the major axis to avoid a twist in curved tufts, cords and cap tails. 建议
    def tuft(self, color, path, widths, depth=.62, n=9, normal=Y):
        path = np.array(path,float)
        rings = []
        old = None
        for i, (p,w) in enumerate(zip(path,widths)):
            tangent = unit(path[min(i+1,len(path)-1)]-path[max(0,i-1)])
            if old is None:
                a = np.cross(normal,tangent)
                if np.linalg.norm(a)<.01: a = np.cross(Z,tangent)
            else:
                a = old-tangent*np.dot(old,tangent)
            old = unit(a)
            rings.append((p,old*w,np.cross(tangent,old)*w*depth))
        self.surface(color,rings,n)

    def puff(self, color, c, size, n=9, rim=False):
        w,d,h = size
        profile = [(-1,.8),(-.73,1),(.73,1),(1,.8)] if rim else [(-.98,.23),(-.62,.8),(0,1),(.62,.8),(.98,.23)]
        self.surface(color,[(c+Z*h*t,X*w*r,Y*d*r) for t,r in profile],n)

    def gem(self, color, c, size, points=4, depth=.45):
        profile = [(-.65,.43),(-.27,.94),(.24,1),(.79,.64),(1,.18)]
        self.surface(color,[(c+Y*size*depth*t,X*size*r,-Z*size*r) for t,r in profile],
                     points if points==4 else 2*points,0 if points==4 else .43, -pi/2)

    def cord(self,color,pts,r=.009,n=6,normal=Y):
        self.tuft(color,pts,[r]*len(pts),1,n,normal)

    def leaf(self, color, start, end, width, curve, vein=None, normal=Y, n=8):
        a,b = np.array(start),np.array(end)
        path = [a+(b-a)*t+np.array(curve)*sin(t*pi) for t in (0,.2,.43,.61,.82,1)]
        self.tuft(color,path,np.array([.25,.83,1,.85,.56,.095])*width,.43,n,normal)
        if vein is not None:
            self.cord(vein, [p+normal*(r*width) for p,r in zip(path,[.13,.37,.44,.39,.27])],.006,5,normal)

    # // 12-13 (QW, owner feedback): Draped double-sided mantle with a rolled, scalloped edge, open in front of the paws. 建议
    # // 12-13 (QW, owner feedback): Light the captain's lower piping separately from the gold side stitching. 建议
    def cape(self, dye, trim, centre, shoulders, hem, gap, scallop=.021, waves=5, hem_dye=None):
        c = np.array(centre)
        w, d, drop = hem
        a, b = shoulders
        count = 24
        paths = []
        for i in range(count+1):
            t = gap+(2*pi-2*gap)*i/count
            wave = (1-cos(waves*2*pi*i/count))*.5
            start = c + [a*sin(t),b*cos(t),0]
            end = c + [(w+.016*wave)*sin(t),(d+.014*wave)*cos(t), -drop-.04*max(0,-cos(t))-scallop*wave]
            bulge = np.array([sin(t)*.025,cos(t)*.017,.008])
            mid = .54*start+.46*end+bulge
            normal = unit(np.cross(np.array([cos(t),-sin(t),0]),end-start))
            paths.append((start,mid,end,normal))
        # // 12-13 (QW, owner feedback): Sew both faces along the sides so a turning pet never exposes a paper-thin back. 建议
        first = len(self.verts)
        u,v,U,V = self.uv[str(dye)]
        for i,(a,m,b,n) in enumerate(paths):
            self.verts.extend([a+.012*n,m+.014*n,b+.006*n,b-.006*n,m-.014*n,a-.012*n])
            if not i: continue
            s0,s1 = [u+(U-u)*k/count for k in (i-1,i)]
            for j in range(6):
                p, q = first+(i-1)*6+j, first+(i-1)*6+(j+1)%6
                t0,t1 = [v+(V-v)*t for t in ((1,.52,0,0,.52,1)[j], (1,.52,0,0,.52,1)[(j+1)%6])]
                self.tri.extend(((p,p+6,q+6),(p,q+6,q)))
                self.tex.extend(((s0,t0),(s1,t0),(s1,t1),(s0,t0),(s1,t1),(s0,t1)))
        for k,rev in [(first,False),(first+count*6,True)]:
            for t in ((0,1,4),(0,4,5),(1,2,3),(1,3,4)):
                self.tri.append(tuple(k+j for j in (t[::-1] if rev else t)))
                self.tex.extend([((u+U)/2,v)]*3)
        self.parts.append((self.group,first,len(self.verts)))
        self.weights.setdefault(self.bone,[]).extend((i,1.) for i in range(first,len(self.verts)))
        self.cord(hem_dye if hem_dye is not None else trim,[r[2] for r in paths],.012,6,Z)
        for i in (0,-1):
            self.cord(trim,paths[i][:3],.012,6,Y)
        return paths

    # // 12-13 (QW, owner feedback): Broad chamfered paper faces with gold hoops. Bind the whole pendant to the existing tassel. 建议
    def lantern(self, x, y, z, s):
        c = np.array([x,y,z])
        self.surface(LIGHT,[(c+Z*t*s,X*w*s,Y*w*s) for t,w in
                           [(-.83,.58),(-.47,1),(.47,1),(.83,.58)]],6,rotate=pi/6)
        for side in S:
            self.puff(GOLD,c+Z*.83*side*s,(.68*s,.68*s,.106*s),8,True)
            self.puff(RED,c+Z*side*s,(s*.22,s*.22,s*.17),7)
        for j in range(6):
            d = X*cos(j*pi/3+pi/6)+Y*sin(j*pi/3+pi/6)
            self.cord(GOLD,[c+s*(d*w+t*Z) for t,w in [(-.84,.58),(-.47,1),(.47,1),(.84,.58)]],.061*s,5)
        # // 12-13 (QW, owner feedback): The window admits the core light, the frame stays opaque. 建议
        self.gem(WINDOW,c+Y*.894*s,s*.32)
        self.tuft(RED,[c-Z*s*k for k in (1,1.26,1.66,1.71)],np.array([.1,.24,.29,.16])*s,.86,8)

    # // 12-13 (QW, owner feedback): Keep the chest rope, lift a forked flame crown above the ears and spread the two side brushes clear of the hind feet. 建议
    def fox(self):
        x = -.096
        # // 12-13 (QW, owner feedback): Share three tiny raised flame petals with the lantern's warm emission texels. 建议
        self.attach('forehead','tripo::Head_1')
        for j in (-1,0,1):
            self.leaf(LIGHT,[x-.074,.405,.742],[x-.074+.039*j,.411,.799-.027*abs(j)],.014,[0,.012,0],n=6)
        for s in S:
            self.attach('fork','tripo::Head_1')
            self.tuft(RED,[(x+s*a,y,z) for a,y,z in [(.025,.33,.838),(.047,.354,.887),(.085,.34,.939),(.11,.305,.987),(.112,.262,1.037),(.092,.215,1.084)]],
                      [.027,.057,.056,.042,.025,.006],.77,11)
            self.tuft(FLAME,[(x+s*a,y,z) for a,y,z in [(.045,.385,.87),(.073,.392,.91),(.10,.373,.96),(.11,.324,.994)]],[.008,.024,.019,.004])
            self.attach('ear','bone_19' if s<0 else 'bone_20')
            self.tuft(FLAME,[(x+s*a,y,z) for a,y,z in [(.212,.14,.842),(.242,.14,.919),(.27,.119,.987),(.268,.086,1.054),(.228,.066,1.099),(.199,.084,1.086)]],
                      [.056,.066,.052,.036,.022,.005],.73,10)
            self.leaf(GOLD,[x+s*.242,.107,.87],[x+s*.317,.062,1.013],.033,[.024*s,0,-.01])
            self.attach('cloud','tripo::Spine_1')
            # // 12-13 (QW, owner feedback): Keep a channel clear of the bell when folding the neck and a shorter back edge for the sleeping brush. 建议
            for j in range(3):
                self.leaf(RED if j==1 else FLAME,[x+s*.131,.246-j*.021,.417],
                          [x+s*(.265+.012*j),.27-j*.051,.313+.021*j],.051,[s*.015,0,-.022])
            for j in range(3):
                self.puff(CREAM,[x+s*(.159+j*.04),.291-.052*j,.415+.01*sin(j)],(.055,.057,.05),8)
            self.attach('brush',{'bone_1':.70,'tripo::Root':.30})
            root = [.134,-.351,.452]
            # // 12-13 (QW, owner feedback): Reserve a partial slot for just the curled flame tips. 建议
            self.tuft(FIRE_TIP,[root,[.154+s*.103,-.399,.492],[.158+s*.188,-.425,.562],
                         [.173+s*.242,-.408,.648],[.181+s*.242,-.39,.736],[.173+s*.207,-.36,.786]],
                      [.065,.132,.124,.097,.052,.009],.9,11)
            self.leaf(RED,[.14+s*.07,-.342,.452],[.17+s*.291,-.352,.608],.069,[.046*s,.013,-.028])
        self.attach('chest lantern','bone_22')
        # // 12-13 (QW, owner feedback): Leave the forward paw a channel under the paper lamp during the A2 gallop. 建议
        self.lantern(x,.448,.326,.069)
        self.attach('tail lantern',{'bone_1':.70,'tripo::Root':.30})
        self.cord(RED,[(.386,-.41,.67),(.487,-.447,.646),(.506,-.449,.555)],.011)
        self.lantern(.506,-.449,.508,.055)

    # // 12-13 (QW, owner feedback): Turned-up felt ears frame two ice horns. A short mantle attaches above the walking shoulder. 建议
    def pup(self):
        x = -.054
        for s in S:
            self.attach('ear','bone_18' if s<0 else 'bone_21')
            self.tuft(CREAM,[(x+s*a,y,z) for a,y,z in [(.195,.063,.749),(.247,.066,.843),(.269,.044,.947),(.294,.015,1.024),(.284,-.033,1.077)]],
                      [.069,.089,.06,.034,.008],.8,10)
            self.leaf(FROST,[x+s*.186,.152,.816],[x+s*.289,.061,1.045],.054,[s*.024,.028,0])
            self.leaf(CREAM,[x+s*.211,.113,.78],[x+s*.349,-.022,.933],.048,[s*.025,0,-.025])
            self.attach('horn','tripo::Head_1')
            # // 12-13 (QW, owner feedback): Keep the horn roots dull, unlike the ice spheres. 建议
            self.tuft(ICE_CORE,[(x+s*a,y,z) for a,y,z in [(.099,.315,.825),(.105,.33,.87),(.144,.317,.932),(.15,.284,.998),(.13,.262,1.029)]],
                      [.039,.047,.035,.018,.007],.86,7)
            self.puff(SILVER,[x+.104*s,.312,.852],(.056,.046,.022),9,True)
            self.attach('mane','tripo::Head_0')
            # // 12-13 (QW, owner feedback): Move the trailing mane off the swinging knees and shape the clasp around a bowed chin. 建议
            for i in range(2):
                self.leaf(CREAM,[x+.122*s,.15,.558-i*.035],[x+(.31-.024*i)*s,.041,.585-i*.041],.044,[.015*s,.028,-.021])
        self.attach('mantle','tripo::Spine_2')
        path = self.cape(FROST,CREAM,(x,.106,.531),(.18,.189),(.29,.302,.08),.79)
        for a,m,b,n in path:
            self.puff(CREAM,b,(.046,.045,.035),7)
        self.attach('brooch',{'tripo::Spine_2':.61,'tripo::Head_1':.39})
        # // 12-13 (QW, owner feedback): The snow pin needs a padded back between the flower and the gold setting in side view. 建议
        C = np.array([x,.404,.377])
        # // 12-13 (QW, owner feedback): Angle the small back stud down into the tassel instead of the loose section of the scarf. 建议
        self.tuft(GOLD,[C-Y*h-Z*(h*.51) for h in (.074,.042,.016,.004)],[.016,.024,.036,.035],1,8,Z)
        self.gem(GOLD,C,.075,6)
        for i in range(6):
            a=i*pi/3
            d = X*sin(a)+Z*cos(a)
            self.tuft(ICE,[C+Y*.021+d*t for t in (.006,.047,.071)], [.015,.021,.004],.82,6)
        # // 12-13 (QW, owner feedback): Light only the pin centre and snow tips, not the white mane. 建议
        self.puff(LIT_CREAM,C+.039*Y,(.024,.014,.024),8)
        self.attach('frost tail',{'tripo::Tail_0':.42,'bone_29':.21,'tripo::Spine_0':.37})
        for j in range(3):
            self.leaf(SNOW_TIP if j!=1 else FROST,[.298,-.388,.528],[.475+.044*j,-.354,.744-.092*j],.078,[.045,-.015,-.032])
        for x,z in ((.33,.772),(.56,.518)):
            self.puff(ICE_CORE,[x,-.324,z],(.034,.034,.034),8)

    # // 12-13 (QW, owner feedback): Layer leaf fans behind the untouched orange quills and goggles. Keep the crown on the skull. 建议
    def acorn(self):
        def nut(c,w):
            c=np.array(c)
            self.puff(GOLD,c,(w,w*.74,w*1.14),10)
            # // 12-13 (QW, owner feedback): Gold cap and kernel light belong to the centre nut only. 建议
            crown=self.group=='crown'
            self.puff(LIT_GOLD if crown else WOOD,c+Z*w*.69,(w*1.03,w*.81,w*.44),9)
            self.cord(LEAF,[c+Z*w,c+Z*w*1.4+X*w*.18],w*.13)
            self.puff(LIGHT if crown else CREAM,c+Y*w*.719,(w*.33,w*.12,w*.39),7)
        self.attach('canopy','Chest')
        for i in range(15):
            a = (i-7)*.276
            d = X*sin(a)+Z*cos(a)
            c = [0,-.033 if abs(a)<.55 else .026,.498]
            self.leaf(LEAF,c+d*.321,c+d*.575-Y*.089,.114,d*.028+Y*.035,GOLD if i%2==1 else None,n=7)
            # // 12-13 (QW, owner feedback): Sew dew beads into the outer leaf tips, leaving the inner quills in shadow. 建议
            if i in (2,4,6,8,10,12):
                self.puff(LIGHT,c+d*.553-Y*.048,(.015,.015,.017),6)
        for i in range(10):
            a=(i-4.5)*.518
            d = X*sin(a)+Z*cos(a)
            # // 12-13 (QW, owner feedback): Sweep the back leaves from inside the quills to avoid a detached ring in profile. 建议
            c = np.array([0,-.072,.516])
            self.leaf(LEAF,c+d*.138,c+d*.465-Y*.137,.116,d*.047-Y*.051,normal=-Y,n=7)
        for s in S:
            # // 12-13 (QW, owner feedback): A shorter shoulder leaf follows the outside of the upper paw when it tucks in. 建议
            self.attach('shoulder',{'Chest':.82,('UpperArm.L' if s<0 else 'UpperArm.R'):.18})
            for i in range(2):
                self.leaf(LEAF,[s*.171,.335-i*.043,.368],[s*(.348+.062*i),.349-.102*i,.244+i*.027],
                          .072,[s*.046,.059,.012],GOLD)
            self.attach('ear','Ear1.L' if s<0 else 'Ear1.R')
            self.leaf(LEAF,[s*.299,.275,.573],[s*.393,.329,.692],.041,[s*.018,.017,0])
            self.attach('canopy','Chest')
            nut([.39*s,.077,.828],.042)
        self.attach('crown','Head')
        for s in (-1,0,1):
            self.leaf(LEAF,[0,.26,.826],[.207*s,.198,1.139-.073*abs(s)],.085,[0,.04,.016],GOLD)
        self.puff(LEAF,[0,.244,.909],(.121,.103,.083),10)
        nut([0,.342,.96],.061)
        self.attach('collar',{'Chest':.67,'Head':.33})
        # // 12-13 (QW, owner feedback): Seat the forward string of beads on a central felt loop clear of both upper arms. 建议
        self.puff(LEAF,[0,.385,.267],(.036,.056,.025),8)
        # // 12-13 (QW, owner feedback): Keep the two outer collar beads inside the arc of the front paws. 建议
        for i in range(1,6):
            self.puff(LEAF,[.05*(i-3),.433-.006*(i-3)**2,.272+abs(3-i)*.018],(.038,.029,.035),7)
        nut([0,.46,.254],.042)

    # // 12-13 (QW, owner feedback): Carry the cocked brim and anchor on Head. Keep the cloth short behind both shoulder hinges. 建议
    def shark(self):
        self.attach('captain hat','Head')
        self.puff(CREAM,[0,.018,.974],(.211,.2,.132),16)
        for s in S:
            # // 12-13 (QW, owner feedback): Re-select the skull after the opposite shoulder so the brim cannot split as the head turns.
            self.attach('captain hat','Head')
            path = [[0,.103,.965],[.11*s,.103,.971],[.209*s,.082,.958],[.31*s,.044,.967],[.369*s,.014,.999]]
            self.tuft(CREAM,path,[.12,.12,.092,.061,.018],.98,12,Z)
            rim = [[x*s,y,z] for x,y,z in [(0,.143,1.101),(.071,.143,1.096),(.14,.149,1.074),
                   (.19,.154,1.04),(.23,.149,1.026),(.305,.104,1.021),(.362,.046,1.007)]]
            self.cord(GOLD,rim,.014,8)
            brim = [[x*s,y,z] for x,y,z in [(0,.218,.943),(.083,.213,.939),(.149,.199,.92),
                      (.216,.155,.898),(.287,.115,.918),(.356,.044,.99)]]
            self.tuft(NAVY,brim,[.032,.034,.034,.034,.025,.007],.97,9)
            self.cord(GOLD,np.array(brim)-Z*.026+Y*.015,.009)
            self.leaf(SEA,[s*.184,.041,.83],[s*.41,.015,.926],.073,[s*.035,.016,-.029])
            # // 12-13 (QW, owner feedback): Only the two wave emblems, the hem and the tail piping get the sailor's reflected light. 建议
            self.cord(LIT_GOLD,[[s*.238,.097,.828],[s*.29,.099,.851],[s*.334,.089,.859],[s*.369,.068,.887]],.012)
            # // 12-13 (QW, owner feedback): Keep the shoulder tassels above the high punching arm and the wrist fin outside the elbow. 建议
            self.attach('epaulette',{'UpperChest':.66,('Left_Shoulder' if s>0 else 'Right_Shoulder'):.34})
            c = np.array([s*.254,.081,.481])
            self.puff(GOLD,c,(.088,.087,.031),12,True)
            for i in range(7):
                a = pi*(i-1)/7
                p = c+[s*.081*sin(a),.09*cos(a),-.02]
                self.tuft(GOLD,[p,p+[s*.013,0,-.029],p+[s*.018,0,-.043]],[.012,.018,.009],.9,6)
            # // 12-13 (QW, owner feedback): Keep the foam stripe on the front of the flipper, clear of the hem behind the elbow. 建议
            self.attach('wave cuff','Left_LowerArm' if s>0 else 'Right_LowerArm')
            # // 12-13 (QW, owner feedback): Move the foam to the outside face of each fin, leaving both elbows open during swimming. 建议
            # // 12-13 (QW, owner feedback): Arch only the embroidered centre above the fin. Keep both sewn ends beneath the surface. 建议
            self.leaf(SEA,[.277*s,.069,.467],[s*.388,.032,.465],.029,[.012*s,.043,.036],CREAM)
            self.attach('collar','UpperChest')
            self.leaf(NAVY,[.128*s,.177,.472],[.296*s,.137,.584],.062,[0,.007,.015],GOLD)
            for j in range(4):
                self.puff(CREAM,[(.115+.029*j)*s,.22-.016*j,.476+.007*j],(.039,.04,.035),7)
        self.attach('insignia','Head')
        c = np.array([0,.206,.994])
        for dye,dy,w in ((GOLD,0,.078),(NAVY,.018,.065),(ICE,.026,.056)):
            self.puff(dye,c+Y*dy,(w,.018,w),12)
        self.cord(GOLD,[c+Y*.046-Z*.042,c+Y*.046+Z*.028],.007)
        self.cord(GOLD,[c+Y*.046-X*.024,c+Y*.046+X*.024],.006)
        self.cord(GOLD,[c+Y*.046+[x,0,z] for x,z in [(-.039,-.012),(-.027,-.036),(0,-.043),(.027,-.036),(.039,-.012)]],.007)
        self.cord(GOLD,[c+Y*.046+Z*.035+(X*sin(a)+Z*cos(a))*.012 for a in np.linspace(0,2*pi,9)],.005)
        self.attach('naval cape','UpperChest')
        # // 12-13 (QW, owner feedback): Recut the cape behind both outstretched hands. 建议
        self.cape(NAVY,GOLD,(0,-.067,.506),(.208,.19),(.328,.316,.222),1.94,hem_dye=LIT_GOLD)
        self.leaf(SEA,[0,-.229,.427],[0,-.461,.593],.069,[0,-.025,.079],normal=X)
        self.attach('belt','Chest')
        # // 12-13 (QW, owner feedback): Fit the belt arc to the abdomen below the scarf instead of clipping a flat disc through it. 建议
        # // 12-13 (QW, owner feedback): Turn the two ends into the belly under the seam before the swinging forearms pass. 建议
        arc = [(-.151,.198),(-.177,.206),(-.153,.234),(-.109,.252),(-.063,.269),
               (0,.278),(.063,.269),(.109,.252),(.153,.234),(.177,.206),(.151,.198)]
        self.tuft(WOOD,[(x,y,.291) for x,y in arc],[.025]*len(arc),.61,12,Y)
        for s in S:
            self.puff(GOLD,[s*.108,.262,.291],(.012,.02,.03),8,True)
        # // 12-13 (QW, owner feedback): Recess the compass into its rim so the low point of the star clears defeat_02. 建议
        c = np.array([0,.284,.295])
        self.puff(GOLD,c,(.066,.017,.067),12)
        self.puff(ICE,c+Y*.017,(.048,.009,.05),10)
        self.gem(LIGHT,c+Y*.026,.047,8,.29)
        self.attach('fluke','Spine')
        self.tuft(SEA,[[0,-.218,.205],[.055,-.344,.175],[.135,-.401,.185],[.233,-.429,.233],[.324,-.423,.281]],
                  [.049,.087,.098,.084,.064],.75,11)
        # // 12-13 (QW, owner feedback): Keep the navy fluke surface out of the luminous crest mask. 建议
        self.leaf(SEA,[.233,-.424,.217],[.489,-.408,.411],.09,[.017,0,.077],LIT_CREAM)
        self.leaf(SEA,[.234,-.425,.25],[.397,-.414,.126],.066,[.042,0,-.016],LIT_CREAM)

    # // 12-13 (QW, owner feedback): Hang a bell outside the round ears. Tilt the embroidered orbit and wrap the arms in plaid cuffs. 建议
    def starbear(self):
        self.attach('night cap','Head')
        # // 12-13 (QW, owner feedback): Pull the star bell above the raised paw in cheer and sweep the cap tip outward. 建议
        self.tuft(NIGHT,[(0,-.025,.888),(.017,-.022,.952),(.072,-.019,1.003),(.157,-.014,1.006),
                         (.251,-.011,.967),(.327,.01,.912),(.373,.024,.863)],
                  [.127,.124,.097,.076,.056,.035,.009],.99,12)
        self.puff(CHECK,[0,.004,.883],(.167,.164,.041),16,True)
        # // 12-13 (QW, owner feedback): Small sewn stars follow the folded cap down to its bell. 建议
        for x,y,z,w in ((-.049,.093,.956,.022),(.026,.107,.985,.018),(.107,.077,1.009,.022),
                        (.195,.063,.989,.016),(.26,.049,.951,.015),(.309,.052,.912,.012)):
            self.gem(GOLD,[x,y,z],w,5)
        for a in (-1,0,1):
            self.gem(GOLD,[.077*a,.167-abs(a)*.017,.886],.024,5)
        self.attach('star bell','Head')
        self.puff(GOLD,[.374,.024,.851],(.021,.021,.025),7)
        # // 12-13 (QW, owner feedback): Light the bell, wire and lining stars independently of the hat embroidery. 建议
        self.gem(LIT_GOLD,[.376,.024,.792],.061,5,.64)
        self.gem(LIGHT,[.376,.043,.792],.046,5,.65)
        self.attach('orbit','Head')
        def orbit(a):
            return np.array([.263*cos(a),.172*sin(a),1.101+.034*cos(a)+.03*sin(a)])
        self.cord(LIT_GOLD,[orbit(t) for t in np.linspace(0,2*pi,41)],.007,6,Z)
        for j in range(6):
            p=orbit(pi/2+j*pi/3)
            self.gem(LIGHT,p,.036 if not j else .023,5)
        self.attach('blanket','UpperChest')
        # // 12-13 (QW, owner feedback): Leave the upper arm's front swing open. Reduce the bow loops where the paws meet in clap. 建议
        # // 12-13 (QW, owner feedback): Slope the plaid away from the jaw and free both hands at the back of clap and stretch. 建议
        self.cape(STARS,CREAM,(0,-.018,.49),(.15,.156),(.253,.213,.117),2.29)
        self.cape(CHECK,CREAM,(0,-.017,.501),(.156,.171),(.244,.219,.076),2.27)
        for s in S:
            self.attach('collar','UpperChest')
            # // 12-13 (QW, owner feedback): A narrow folded ruffle sits just above the bow, off the inner arc of each clapping paw. 建议
            for j in range(3):
                self.puff(CREAM,[s*(.048+.022*j),.209-.009*j,.485-.004*j],(.024,.024,.023),7)
            self.attach('bow','UpperChest')
            self.tuft(NIGHT,[[.022*s,.219,.46],[.069*s,.211,.47],[.109*s,.201,.483],[.12*s,.183,.485]],
                      [.021,.042,.052,.026],.59,10)
            self.leaf(NIGHT,[0,.23,.464],[s*.063,.221,.354],.027,[s*.006,.014,0],GOLD)
            self.attach('cuff','Left_LowerArm' if s>0 else 'Right_LowerArm')
            # // 12-13 (QW, owner feedback): Centre the cuffs on the fitted wrist after the torso lift, away from the upper arm. 建议
            # // 12-13 (QW, owner feedback): Narrow the lining along the inside of the wrist without hiding the gold stud. 建议
            # // 12-13 (QW, owner feedback): Lift the outer piping above the chest on the penultimate sprint sample while keeping the sewn edge seated. 建议
            self.tuft(CHECK,[[s*a,-.029,.574] for a in (.289,.296,.32,.325)],[.012,.015,.015,.012],1.45,12,Y)
            self.gem(GOLD,[s*.311,-.009,.578],.013,5)
        self.attach('star clasp','UpperChest')
        # // 12-13 (QW, owner feedback): Bridge the gap between the shallow pad and the chest with a narrow fabric stud. 建议
        self.puff(NIGHT,[0,.19,.462],(.015,.022,.018),8)
        # // 12-13 (QW, owner feedback): Sew the star to its bow with a solid, velvet-covered clasp. 建议
        # // 12-13 (QW, owner feedback): Replace the deep button back with a flat pad sewn to the bow above the belly. 建议
        self.puff(NIGHT,[0,.223,.455],(.049,.022,.041),9)
        self.gem(GOLD,[0,.236,.47],.073,5,.61)
        self.gem(LIGHT,[0,.261,.47],.055,5,.6)
        self.attach('starlight','Chest')
        # // 12-13 (QW, owner feedback): Keep the left hanging star outside the recoil arc of the newly fitted plaid. 建议
        for x,z,w in ((-.409,.714,.033),(-.442,.488,.027),(.418,.52,.035)):
            self.gem(LIGHT,[x,-.114,z],w,5,.78)

    # // 12-13 (QW, owner feedback): Two swept ears and a silver crescent frame the original fringe. End the train above the hocks. 建议
    def shadecat(self):
        for s in S:
            # // 12-13 (QW, owner feedback): Attach just the outer rim to the sprung ear. The root now clears the shoulder when eating. 建议
            self.attach('ear',{'bone_7':.76,('bone_12' if s<0 else 'bone_17'):.24})
            for j,dye in enumerate([PLUM,ROSE,PLUM]):
                self.tuft(dye,[(x*s,y-.007*j,z-.043*j) for x,y,z in [(.155,.337,.731),(.202,.325,.767),
                          (.241+.025*j,.286,.819),(.254+.034*j,.259,.898),(.237+.05*j,.225,.972)]],
                          [.063,.074,.059,.034,.006],.57,9)
            self.leaf(ROSE,[s*.155,.375,.717],[s*.241,.287,.947],.029,[s*.034,0,0])
            self.attach('moon','bone_7')
            # // 12-13 (QW, owner feedback): Split the glowing crescent and crystals from the plain silver wings and cords. 建议
            self.tuft(LIT_SILVER,[[s*x,.413,z] for x,z in [(0,.842),(.072,.864),(.121,.905),(.122,.962),(.09,1.002)]],
                      [.016,.024,.023,.012,.004],.87,9)
            self.leaf(SILVER,[s*.043,.398,.846],[s*.163,.327,.837],.027,[.016*s,0,-.015])
            self.attach('collar','bone_6')
            self.leaf(PLUM,[s*.098,.361,.357],[s*.326,.245,.46],.081,[s*.036,.03,.016],ROSE)
            self.attach('pair','bone_6')
            c = np.array([s*.234,.368,.263])
            self.cord(SILVER,[c+Z*.113,c+Z*.054],.007)
            self.gem(SILVER,c,.051)
            self.gem(LIT_ROSE,c+Y*.012,.041)
        self.attach('moon','bone_7')
        self.gem(NIGHT,[0,.424,.925],.077)
        self.gem(SILVER,[0,.443,.925],.065)
        self.gem(LIT_ROSE,[0,.454,.925],.052)
        self.gem(LIGHT,[0,.477,.932],.022)
        self.attach('mantle','tripo::Spine_1')
        self.cape(ROSE,SILVER,(0,.161,.463),(.188,.235),(.318,.396,.158),.65)
        self.cape(PLUM,ROSE,(0,.159,.501),(.198,.219),(.349,.403,.155),.59)
        # // 12-13 (QW, owner feedback): Move the clasp under the chin and support the new tails from the same base as the curled brush. 建议
        self.attach('garnet',{'bone_6':.78,'bone_7':.22})
        # // 12-13 (QW, owner feedback): Plant the back of the setting in the old pendant below the neck fold. 建议
        self.puff(GOLD,[0,.418,.321],(.016,.036,.015),8)
        self.gem(GOLD,[0,.451,.341],.059)
        self.gem(SILVER,[0,.459,.341],.051)
        self.gem(LIT_ROSE,[0,.467,.341],.041)
        # // 12-13 (QW, owner feedback): The distal joint clears the floor when asleep. Blending the root into this crescent sinks its tip.
        self.attach('brush','bone_34')
        for s in S:
            self.tuft(PLUM,[[s*x,y,z] for x,y,z in [(.04,-.33,.421),(.188,-.378,.549),(.322,-.395,.64),
                     (.423,-.373,.74),(.45,-.338,.848),(.398,-.307,.931),(.319,-.307,.953)]],
                     [.067,.13,.139,.134,.097,.056,.009],.85,12)
            self.leaf(ROSE,[.271*s,-.303,.64],[.467*s,-.266,.87],.079,[s*.067,.032,-.021])
            # // 12-13 (QW, owner feedback): Give the two feather ends an isolated pink swatch. 建议
            self.tuft(PLUME,[[s*x,-.293,z] for x,z in [(.442,.868),(.417,.92),(.36,.959),(.31,.959),(.277,.925)]],
                      [.033,.055,.039,.026,.005],.8,9)

    # // 12-13 (QW, owner feedback): Calibrate silhouette height against the same travel rates as the original controllers. Preserve soles and taper at the shoulder. 建议
    def clearance(self):
        v = np.array(self.verts)
        scale = min(1.,(1.006-.15)/(v[:,2].max()-.15))
        v += (v-[0,0,.15])*(scale-1)*ramp(v[:,2],.095,.242)[:,None]
        # // 12-13 (QW, owner feedback): Paint a continuous gradient across a garment and its trim. Never rewrite a body cluster. 建议
        changed = np.zeros(len(v),bool)
        skin = {}
        def blend(a,b,t):
            changed[start:end] = True
            for bone,w in ((a,1-t),(b,t)):
                skin.setdefault(bone,[]).extend((start+i,float(q)) for i,q in enumerate(w) if q>0)
        for group,start,end in self.parts:
            p = v[start:end]
            # // 12-13 (QW, owner feedback): Trim lateral hems for the side collapse and the cat's curled sleep. Keep both sides symmetric. 建议
            if self.pet=='fox' and group=='cloud':
                # // 12-13 (QW, owner feedback): Flare the tips clear of the running shoulder. The puff stays on the yoke. 建议
                hem = 1-ramp(p[:,2],.29,.399)
                p[:,0] = -.08+(p[:,0]+.08)*(.933+.12*hem)
                # // 12-13 (QW, owner feedback): Curl the outermost two flame tips inward as the fox rolls onto its shoulder. 建议
                p[:,0] -= np.sign(p[:,0]+.08)*.012*ramp(abs(p[:,0]+.08),.218,.263)
                p[:,2] += .04*hem
                p[:,1] += .019*hem
                arm = 'tripo::0_Right_Limb_0' if p[:,0].mean()<-.08 else 'tripo::Spine_2'
                blend('tripo::Spine_1',arm,.32*hem)
            # // 12-13 (QW, owner feedback): Roll the two brush roots back over the hip during sleep without moving the lantern loop. 建议
            if self.pet=='fox' and group=='brush':
                back=1-ramp(p[:,2],.391,.596)
                p[:,1] -= .07*back
                p[:,2] += .044*back
                blend('bone_1','tripo::Root',.30+.29*back)
            # // 12-13 (QW, owner feedback): Rake only the lower rim forward so the lamp cannot hit the sleeping chin. 建议
            if self.pet=='fox' and group=='chest lantern':
                p[:,1] += .039*(1-ramp(p[:,2],.255,.302))*ramp(p[:,2],.178,.239)
            if self.pet=='pup' and group in ('mantle','mane'):
                p[:,0] = -.023+(p[:,0]+.032)*(.743 if group=='mantle' else .795)
                if group=='mantle':
                    # // 12-13 (QW, owner feedback): Keep the rear scallop in front of the rising tail and close the front against the neck. 建议
                    p[:,2] += .032+.037*(1-ramp(p[:,2],.357,.442))
                    p[:,1] = .154+(p[:,1]-.074)*.47
                    blend('tripo::Spine_2','tripo::Spine_1',.66*(1-ramp(p[:,1],-.113,.082)))
                else:
                    p[:,2] += .028
                    p[:,1] += .028
                    blend('tripo::Head_0','tripo::Spine_2',.45*(1-ramp(p[:,1],.062,.14)))
            # // 12-13 (QW, owner feedback): Pin the brooch below the chin, allowing the top settings to follow the bowed head. 建议
            if self.pet=='pup' and group=='brooch':
                p[:] = (p-[-.05,.375,.36])*.83+[-.05,.383,.326]
                blend('tripo::Spine_2','tripo::Head_1',.36+.44*ramp(p[:,2],.272,.385))
            if self.pet=='acorn' and group=='canopy':
                p[:,0] *= .97
                # // 12-13 (QW, owner feedback): Set back the inner border behind the turned cheeks. Lift only the low leaves over the back knees. 建议
                p[:,1] -= .05*ramp(p[:,2],.45,.59)*(1-ramp(p[:,2],.68,.814))
                # // 12-13 (QW, owner feedback): Roll the bottom of the leaf fan up and back over the full A2 hind-leg arc. 建议
                bottom=1-ramp(p[:,2],.222,.366)
                p[:,2] += .08*bottom
                p[:,1] -= .045*bottom
            # // 12-13 (QW, owner feedback): The shoulder roots sit on the chest. Curve each tip around the corresponding arm, clear of the goggles. 建议
            if self.pet=='acorn' and group=='shoulder':
                side=np.sign(p[:,0].mean())
                p[:,0] += side*.074
                p[:,1] += .064
                p[:,2] = .284+(p[:,2]-.306)*.664
                # // 12-13 (QW, owner feedback): Return just the stems to the chest. The swept leaf blades must stay clear of the lifting paw. 建议
                stem=1-ramp(abs(p[:,0]),.219,.274)
                p[:,0] -= side*.068*stem
                p[:,1] += (.318-p[:,1])*.86*stem
                p[:,2] += .005*stem
                # // 12-13 (QW, owner feedback): Bend only the short leaf stems back into the fabric below the chin. 建议
                tip=1-ramp(abs(p[:,0]),.165,.202)
                p[:,0] -= side*.015*tip
                p[:,1] -= .032*tip
                p[:,2] += .010*tip
                # // 12-13 (QW, owner feedback): Narrow the first ring only, including its gold seam, between the turning chin and shoulder. 建议
                stem_ring=p[:8 if len(p)==48 else 5]
                stem_ring[:] += .70*(stem_ring.mean(0)-stem_ring)
                blend('Chest','UpperArm.L' if side<0 else 'UpperArm.R',.39*ramp(abs(p[:,0]),.167,.35))
            if self.pet=='acorn' and group=='collar':
                p[:,0] *= .605
                p[:,1] += .053
                blend('Chest','Head',.12+.18*ramp(p[:,2],.221,.292))
            # // 12-13 (QW, owner feedback): Hold the high collar close to the scarf while following the shoulder and forearm at the outside edges. 建议
            if self.pet=='shark' and group=='collar':
                p[:,0] *= .9
                p[:,1] += .04
                blend('UpperChest','Left_Shoulder' if p[:,0].mean()>0 else 'Right_Shoulder',.32*ramp(abs(p[:,0]),.094,.25))
            if self.pet=='shark' and group=='wave cuff':
                side='Left_' if p[:,0].mean()>0 else 'Right_'
                blend(side+'LowerArm',side+'Hand',.92*ramp(abs(p[:,0]),.295,.352))
                # // 12-13 (QW, owner feedback): Slide the stitched root along the fin to clear the chest on cast_a_spell frame 22. 建议
                p[:,0] += .006*np.sign(p[:,0])*(1-ramp(abs(p[:,0]),.241,.287))
            if self.pet=='starbear' and group=='blanket':
                # // 12-13 (QW, owner feedback): The lower hem follows the back instead of cutting across the rump in a bow. 建议
                p[:,1] += .029*ramp(-p[:,1],.111,.209)
                p[:,2] += .024*(1-ramp(p[:,2],.288,.41))
                blend('UpperChest','Chest',.68*(1-ramp(p[:,2],.297,.442)))
            if self.pet=='starbear' and group=='bow':
                p[:,0] *= .73
                p[:,1] += .017
                p[:,2] = .4+(p[:,2]-.412)*.8
                blend('UpperChest','Chest',.36*(1-ramp(p[:,2],.31,.414)))
            if self.pet=='starbear' and group=='star clasp':
                p[:,2] -= .018
                blend('UpperChest','Chest',.19*(1-ramp(p[:,2],.338,.451)))
            if self.pet=='starbear' and group=='cuff':
                side='Left_' if p[:,0].mean()>0 else 'Right_'
                blend(side+'LowerArm',side+'Hand',.48*ramp(abs(p[:,0]),.25,.29))
            if self.pet=='shadecat':
                # // 12-13 (QW, owner feedback): Fold the train away from the hind legs. Shorten the outside of the two fans where the pet lies on its side. 建议
                p[:,0] *= dict(brush=.658,mantle=.716,collar=.792,pair=.81,ear=.912).get(group,1)
                if group=='mantle':
                    p[:,1] = .146+(p[:,1]-.146)*.844
                    p[:,2] += .026*(1-ramp(p[:,2],.28,.439))
                    blend('tripo::Spine_1','tripo::Spine_0',.52*(1-ramp(p[:,1],-.102,.096)))
                if group=='brush':
                    base=1-ramp(p[:,2],.399,.578)
                    p[:,1] -= .036*base
                    p[:,2] += .052*base
                if group=='ear':
                    p[:,2] += .04*(1-ramp(p[:,2],.61,.817))
                if group=='garnet':
                    p[:] = (p-[0,.46,.341])*.84+[0,.481,.32]
                    blend('bone_6','bone_7',.25+.33*ramp(p[:,2],.273,.367))
                # // 12-13 (QW, owner feedback): Angle each hanging chain slightly toward the chest clasp when curled up. 建议
                if group=='pair':
                    p[:,1] += .031*ramp(p[:,2],.251,.345)
        # // 12-13 (QW, owner feedback): Emit only positive influences with a unit sum on each replacement vertex. 建议
        for bone in list(self.weights):
            self.weights[bone] = [(i,w) for i,w in self.weights[bone] if not changed[i]]
            if not self.weights[bone]:
                del self.weights[bone]
        for bone,entries in skin.items():
            if entries:
                self.weights.setdefault(bone,[]).extend(entries)
        return v

    # // 12-13 (QW, owner feedback): Keep mesh, node and skeleton names stable for QW-A2. Write per-corner normals and the untouched UV prefix. 建议
    def export(self):
        key, g, f = self.key, self.geo, self.file
        target = ART/key
        tex = 'Textures\\'+key+'.png'
        assert (target/tex).exists()
        def data(node, name):
            return child(node,name).props[0]
        def replace(node,name,vals):
            field = child(node,name)
            field.props[0] = array(field.props[0].typecode,np.asarray(vals).ravel().tolist())
        src = np.array(data(g,b'PolygonVertexIndex')).reshape(-1,3)
        src[:,2] = ~src[:,2]
        add = np.array(self.tri)
        uv = np.array(self.tex).reshape(-1,3,2)
        if self.sign<0:
            add = add[:,::-1]
            uv = uv[:,::-1]
        faces = np.vstack((src,add))
        xyz = self.clearance()*self.axis
        size = np.ptp(xyz[:,2])/self.h
        assert np.isfinite(xyz).all() and len(faces)<=len(src)*1.6, (key,len(src),len(faces))
        mesh = bpy.data.meshes.new(key)
        mesh.from_pydata(xyz.tolist(),[],faces.tolist())
        mesh.update()
        assert not mesh.validate(verbose=True)
        normals = np.empty(len(xyz)*3,dtype='f')
        mesh.vertices.foreach_get('normal',normals)
        norm = child(g,b'LayerElementNormal')
        replace(norm,b'Normals',normals)
        replace(norm,b'NormalsIndex',faces)
        replace(g,b'Vertices',xyz)
        layer = child(g,b'LayerElementUV')
        u, invert = np.unique(uv.reshape(-1,2),axis=0,return_inverse=True)
        start = len(data(layer,b'UV'))//2
        data(layer,b'UV').extend(u.ravel().tolist())
        data(layer,b'UVIndex').extend((start+invert.ravel()).tolist())
        edges = set()
        ids = []
        for i,tri in enumerate(faces):
            for j,p in enumerate(tri):
                q = tri[(j+1)%3]
                pair = (min(p,q),max(p,q))
                if pair not in edges:
                    edges.add(pair)
                    ids.append(i*3+j)
        replace(g,b'Edges',ids)
        for sm in g.elems:
            if sm.id==b'LayerElementSmoothing':
                data(sm,b'Smoothing').extend([1]*len(add))
        faces[:,2] = ~faces[:,2]
        replace(g,b'PolygonVertexIndex',faces)
        # // 12-13 (QW, owner feedback): Unit conversion scales the whole asset about its foot pivot, leaving every local joint and action intact.
        for p in child(child(f.root,b'GlobalSettings'),b'Properties70').elems:
            if p.props[0] in (b'UnitScaleFactor',b'OriginalUnitScaleFactor'):
                p.props[-1] *= FIT[self.pet][0]/size
        missing = set(self.weights)
        for o in f.objects:
            if o.id in (b'Video',b'Texture'):
                for c in o.elems:
                    if c.id in (b'FileName',b'Filename',b'RelativeFilename'):
                        c.props[0] = tex.encode()
                    if c.id==b'Properties70':
                        for item in c.elems:
                            if item.props[0]==b'Path':
                                item.props[-1] = tex.encode()
            if o.id==b'Deformer' and o.props[2]==b'Cluster' and label(o) in self.weights:
                bone = label(o)
                inds,ws = zip(*self.weights[bone])
                data(o,b'Indexes').extend(inds)
                data(o,b'Weights').extend(ws)
                missing.remove(bone)
        assert not missing,missing
        encode_bin.write(str(target/(key+'.fbx')),encode_element(f.root),f.version)
        # // 12-13 (QW, owner feedback): Persist attachment ranges for independent contact and budget checks, outside the Unity asset tree.
        info = dict(base=len(src),total=len(faces),material=sum(o.id==b'Material' for o in f.objects),
                    height=FIT[self.pet][0],meshHeight=size,parts=self.parts)
        (OUT/(key+'.json')).write_text(json.dumps(info),encoding='utf8')
        print('QWV',key,len(src),len(faces),size,flush=True)
        bpy.data.meshes.remove(mesh)


# // 12-13 (QW, owner feedback): Each pass starts from the untouched base skin. Never rebuild a base animation or change a rule.
if __name__=='__main__':
    bpy.ops.wm.read_factory_settings(use_empty=True)
    codes = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    for path in sorted(ART.glob('P0*/*.fbx')):
        if path.stem[4:] not in FIT or (codes and path.stem[:3] not in codes):
            continue
        pet = Plush(path)
        getattr(pet,pet.pet)()
        pet.export()
        del pet
