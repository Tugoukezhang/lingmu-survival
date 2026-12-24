"""The gestures of the four people, built on the points of their own bodies."""
import sys; sys.path.insert(0,'D:/ClaudeTools/r33/arms')
from holds import *
VS=(.75,.0,.0,.95,1.)
def build(who):
    b=Body(who); g=b.g
    sy=g.p['Right_UpperArm'][1]; sx=abs(g.p['Right_UpperArm'][0]); wy=g.p['Spine'][1]; R_,L_='Right_','Left_'
    F={'granny':dict(chin=.632,mouth=.672,cheek=.690),'ali':dict(chin=.678,mouth=.712,cheek=.728),'lumi':dict(chin=.634,mouth=.655,cheek=.675),'hero':dict(chin=.650,mouth=.662,cheek=.685)}[who]
    face=lambda x,y: b.hit((x,y,1),(0,0,-1))
    T={}
    # ---- standing
    hang=dict(granny=(.34,-.90,.14),ali=(.34,-.92,.10),lumi=(.52,-.80,.18),hero=(.32,-.92,.12))[who]
    down=Hold(hang,(.03,-1,.17),(-1,0,-.25),(.55,-.2,-1),SOFT)
    T['Hang']=(down,down)
    bf=b.hit((0,wy+.045,1),(0,0,-1)); z=bf[2]
    fl=(-.88,-.36,.10); lp=(-.05,-.15,-1)
    l=b.wrist(L_,(-.004,wy+.036,z),fl,lp,'mid',.004); r=b.wrist(R_,(.006,wy+.050,z),fl,lp,'mid',.030)
    T['Fold']=(Hold(l,fl,lp,(1,-.35,-.35),(.3,.25,.3,.35,.4)),Hold(r,fl,lp,(1,-.35,-.35),(.3,.30,.35,.4,.45)))
    # ---- one hand speaks
    T['Offer']=(None,Hold((.42,-.46,.70),(.30,.18,1),(-.22,1,.02),(.75,-1,-.35),OPEN,(3,4)))
    T['Give']=(Hold((.26,-.40,.80),(-.08,.14,1),(.04,1,-.06),(.7,-1,-.3),OPEN,(2,5)),)*2
    T['Show']=(None,Hold((.62,-.08,.62),(.62,.18,.72),(-.22,1,0),(.7,-1,-.3),OPEN,(5,3)))
    T['Welcome']=(Hold((.52,-.52,.52),(.42,.16,.95),(-.10,1,.10),(.55,-1,-.45),OPEN,(3,2)),)*2      # 12-25: the elbows hang; out to the sides he stood there like a scarecrow
    h=b.hit((-.012,sy-.035,1),(0,0,-1)); f=(-.93,.36,-.02); p=(.0,-.05,-1)
    T['Heart']=(None,Hold(b.wrist(R_,h,f,p,'mid',.004),f,p,(.75,-1,-.05),(.2,.10,.12,.16,.2)))
    # both hands together before the chest
    h=b.hit((0,sy-.030,1),(0,0,-1)); f=(-.70,.78,.30); p=(-.62,-.46,-.42); c=h+V(0,.012,.040)
    T['Clasp']=(Hold(b.wrist(L_,c+V(-.004,-.004,-.004),f,p,'mid',.0),f,p,(.75,-1,-.15),(.35,.34,.38,.42,.48),(4,3)),Hold(b.wrist(R_,c+V(.004,.006,.014),f,p,'mid',.0),f,p,(.75,-1,-.15),(.35,.40,.44,.48,.52),(4,3)))
    h=face(.104,F['cheek']-.006); f=(.02,1,-.24); p=(-.62,.05,-.78)
    T['Cheek']=(None,Hold(b.wrist(R_,h,f,p,'mid',.004),f,p,(.55,-1,.15),(.2,.10,.12,.18,.25),(4,3),0,1))
    h=face(.020,F['chin']+.004); f=(-.62,.78,-.05); p=(-.25,-.10,-1)
    T['Think']=(None,Hold(b.wrist(R_,h+V(0,-.012,.004),f,p,'mid',.004),f,p,(.45,-1,.1),(.15,.30,.75,.85,.9),(2,2),0,1))
    h=b.hit((1,F['cheek']+.055,-.62),(-1,.05,.62)); f=(-.52,.70,-.48); p=(-.72,-.12,.68)
    T['Scratch']=(None,Hold(b.wrist(R_,h,f,p,'mid',.004),f,p,(1,.25,.10),(.2,.30,.34,.38,.42),(13,0),0,1))
    m=face(0,F['mouth']); f=(-.16,1,-.06); p=(-.93,-.12,-.34)
    T['Hush']=(None,Hold(b.wrist(R_,m+V(.010,.034,.030),f,p,'tips',0),f,p,(.6,-1,.1),PT,(3,3),0,1))
    T['Finger']=(None,Hold((.62,.02,.72),(-.04,1,.10),(-.30,.05,1),(.6,-1,.05),PT,(4,2)))
    T['Point']=(None,Hold((.45,.18,.86),(.30,.16,1),(-.75,-.65,0),(.9,-.7,0),PT,(6,4)))
    T['Wave']=(None,Hold((.86,.40,.34),(.10,1,.06),(-.10,0,1),(.8,-1,-.15),FLAT,(9,2),5))
    T['Fist']=(None,Hold((.52,.02,.62),(-.12,1,.02),(-.55,0,-.85),(.7,-1,-.05),FIST,(4,2)))
    T['Big']=(Hold((.84,.52,.22),(.28,1,.10),(-.55,.05,.80),(.8,-1,-.2),OPEN,(12,0),5),)*2
    T['Shrug']=(Hold((.66,-.40,.40),(.86,.24,.46),(-.05,1,.20),(.15,-1,-.7),OPEN,(13,0),3),)*2
    f=(-.80,.56,-.05); p=(-.10,-.05,-1)
    T['Giggle']=(None,Hold(b.wrist(R_,m+V(-.004,-.004,.0),f,p,'mid',.010),f,p,(.65,-1,.05),(.2,.16,.18,.22,.28),(6,4),0,1))
    w=b.hit((1,wy-.004,.015),(-1,0,0)); f=(-.52,-.62,.52); p=(-.62,.35,-.55)
    a=Hold(b.wrist(R_,w+V(0,0,.02),f,p,'knuckle',.0),f,p,(1,.02,-.42),(.75,.80,.85,.9,.9),(3,-4))
    T['Hips']=(a,a)
    T['Peace']=(None,Hold((.66,.20,.56),(.10,1,.02),(-.05,0,1),(.7,-1,-.05),VS,(6,2),9))
    T['Cheer']=(Hold((.52,.80,.16),(.10,1,.02),(-.25,0,1),(1,-.2,-.2),OPEN,(16,0),5),)*2
    bk=b.hit((0,wy+.02,-1),(0,0,1)); f=(-.92,-.22,-.10); p=(-.05,0,-1)
    T['Behind']=(Hold(((V(*b.wrist(L_,bk+V(0,0,-.004),f,(0,0,1),'mid',.006)))),f,(0,0,1),(1,-.1,-.5),SOFT),Hold(b.wrist(R_,bk+V(0,.012,-.03),f,(0,0,1),'mid',.006),f,(0,0,1),(1,-.1,-.5),SOFT))
    T['Startle']=(Hold((.66,-.08,.62),(.18,1,.16),(-.20,-.10,1),(.7,-1,-.1),(.15,.12,.12,.15,.2),(11,0),7),)*2
    st=b.hit((sx*.72,sy-.075,1),(0,0,-1)); f=(-.80,.50,-.12); p=(-.05,-.15,-1)
    a=Hold(b.wrist(R_,st,f,p,'knuckle',.002),f,p,(.95,-.9,-.25),(.15,.80,.85,.9,.95),(2,2)); T['Straps']=(a,a)
    rest={'granny':'Fold','ali':'Hang','lumi':'Hang','hero':'Hang'}[who]
    for k,(x) in list(T.items()): T[k]=(x[0] or T[rest][0],x[1] or T[rest][1])
    return b,T
BODY={'Give':((5,0,0),(4,0,0)),'Show':((1,-6,0),(0,6,3)),'Behind':((-1,2,3),(-1,4,7)),'Straps':((-3,0,2),(-3,0,4)),'Offer':((2,-5,2),(3,-6,5)),'Welcome':((-2,0,0),(-3,0,4)),'Heart':((4,3,0),(6,3,4)),'Clasp':((3,0,2),(3,0,6)),'Cheek':((2,-3,-3),(4,0,9)),'Think':((3,2,0),(6,4,5)),'Scratch':((4,-3,-3),(10,-8,-7)),'Hush':((8,0,0),(5,0,-3)),
 'Finger':((3,-4,0),(0,-2,-4)),'Point':((2,-10,0),(0,14,0)),'Wave':((-1,-3,-3),(-2,0,5)),'Fist':((-2,-6,0),(-4,0,3)),'Big':((-4,0,0),(-8,0,0)),'Shrug':((0,0,0),(2,0,8)),'Giggle':((6,0,0),(8,0,-5)),'Hips':((-3,0,0),(-3,0,3)),'Peace':((0,-4,4),(-2,0,8)),'Cheer':((-4,0,0),(-8,0,0)),'Startle':((-5,0,0),(-6,0,0))}
if __name__=='__main__':
    import time; from concurrent.futures import ProcessPoolExecutor
    who=sys.argv[1]; acts=sys.argv[2].split(',') if len(sys.argv)>2 and sys.argv[2]!='all' else None; t=time.time(); b,T=build(who); g=b.g; sol=Solid(b); ims=[];lab=[]
    for k,(l,r) in T.items():
        if acts and k not in acts: continue
        body,head=BODY.get(k,((0,0,0),(0,0,0))); Q,info=pose(g,l,r,body,head); v,J=g.skin(Q); inv=Q['UpperChest'].inv()
        # depth of the hands inside the body, both carried back to where the body rests (chest frame)
        back=inv.apply(v-J['UpperChest'][1])+g.p['UpperChest']; deep=[round(1000*sol.sink(back[g.part[s]>.5])) for s in ('Left_','Right_')]
        for y in (0,38): ims.append(draw(g,v,y,6,(-.34,.34,.34,1.02),size=300)); lab.append(f"{k} L{info['Left_']['wrist']}/{info['Left_']['short']} R{info['Right_']['wrist']}/{info['Right_']['short']} deep{deep}" if y==0 else '')
    print(who,sheet(ims,10,lab,f'acts_{who}.jpg'),round(time.time()-t,1))
