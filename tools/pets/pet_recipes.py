"""What each grown pet wears (pet_grown.py). Part numbers follow the order in which tools/blender/qwv_pet.py sewed them on."""
import numpy as np
from pet_grown import fur, leafy, cloth, checks, ice, metal, plain, paper, ramp, un, shade, strokes, grad, hexa, X, Y, Z
GOLD=metal('A8661F','DFA047','FBDD94'); SILVER=metal('8C86A8','C3BDD6','F4F0FA')
def tip(a=.5,at=.70): return lambda U,T: a*ramp(T,at,1)
def one(m,k,tile,fat=1.,t=(0.,1.),depth=.62,rows=9,sides=8,more=.06,crest=None,**kw):
    C,r,A,T,W,L=m.spine(k); q=np.linspace(0,.96,6); big=r(np.linspace(0,1,20)).max(); m.lock([*C(q),C(1.)+T(1.)*L*more],big*fat,tile,W,t[0],t[1],depth,np.cross(A(0.),T(0.)) if crest is None else crest,rows,sides,**kw); m.done.add(k)
def skip(m,*k): m.done.update(k)

def fox(m):
    S=m.strip; S.tile('flame',1024,512,fur([(0,'A5332A'),(.16,'C2452F'),(.40,'DE6A34'),(.64,'EC9440'),(.84,'F4BC5C'),(1,'FBE09A')],4.2,2.8,1.6,1,.20),pile=lambda U,T:.82-.30*ramp(T,.55,1),glow=tip(.5))
    S.tile('cloud',256,256,fur([(0,'DDB98C'),(.45,'F4E1C2'),(1,'FFFAEC')],2.0,1.4,.8,4,.34),pile=.9); S.tile('paper',256,256,paper,pile=0,glow=1); S.tile('gold',128,128,GOLD,pile=0,metal=.8); S.tile('cord',128,128,plain([(0,'8F2320'),(1,'C8402F')],7),pile=.37); S.tile('window',128,128,plain([(0,'D8502F'),(1,'F6A24A')],8),pile=0,glow=1); S.tile('petal',128,128,plain([(0,'F2A33C'),(1,'FFE9A6')],9),pile=0,glow=.9)
    for k in (0,1,2): one(m,k,'petal',1.15,rows=6,sides=6)
    for k,inner in ((3,4),(15,16)):                                                       # the forked crown: one flame each, two flickers at its foot
        m.bundle(k,'flame',2,.98,.52,(.46,.40),.70,(.0,.16,.80),.02,k,.10,.42,.45,rows=(13,8),sides=(10,8),arc=(0,np.pi)); one(m,inner,'flame',1.10,(.42,1.),rows=9)
    for k,g in ((5,6),(17,18)):                                                           # flames on the ears
        m.bundle(k,'flame',3,.92,.55,(.52,.42),.72,(.16,.40,1.),.03,k,.06,.56,.45,rows=(13,8),sides=(10,8),arc=(0,np.pi,.5)); one(m,g,'flame',1.05,(.50,1.),rows=9)
    for k in (7,8,9,19,20,21): one(m,k,'flame',1.05,(.10,.86) if k not in (8,20) else (.0,.5),.5,rows=7)
    for k in (10,11,12,22,23,24): m.smooth(k,'cloud',sides=10,rows=7,fat=1.10,puff=True,cut=True)
    for k,red in ((13,14),(25,26)):                                                       # the two side brushes
        m.bundle(k,'flame',9,.84,.66,(.66,.44),.62,(.0,.46,1.),.06,k,.02,.80,.50,rows=(15,9),sides=(12,8)); one(m,red,'flame',.98,(.0,.66),.5,rows=9)
    for k in (27,41): m.smooth(k,'paper',sides=14,rows=9)
    for k in (28,30,42,44): m.smooth(k,'gold',sides=14)
    for k in (29,31,43,45): m.smooth(k,'cord',sides=8,rows=5)
    for k in (*range(32,38),*range(46,52)): m.smooth(k,'gold',sides=5,rows=6,fat=1.25)
    for k in (38,52): m.keep(k,'window')
    for k in (39,53): m.smooth(k,'cord',sides=10,rows=7)
    m.smooth(40,'cord',sides=6,rows=7)

def pup(m):
    S=m.strip; S.tile('down',512,512,fur([(0,'A9A6CF'),(.28,'D3CEE4'),(.62,'F6F0EC'),(1,'FFFEFA')],3.6,2.6,1.8,1,.17),pile=.85); S.tile('frost',512,512,fur([(0,'5D6FC4'),(.36,'8199E2'),(.70,'AFCBF4'),(1,'F0FAFF')],4.6,3.0,2.0,4,.17),pile=.85)
    S.tile('mantle',512,512,cloth([(0,'4FA9B4'),(.55,'74C8CB'),(1,'A6E3DC')],'FFF4DA',[(x/8+.06*(i%2),.24+.20*i,.030 if i%2 else .042,'flake','E9FBF8') for i in range(3) for x in (range(8) if i!=1 else np.arange(8)+.5)],'FFF8E8',(.80,.87),7),pile=.37)
    S.tile('ice',256,512,ice([(0,'3F97B4'),(.40,'74CBD8'),(.78,'BDEFEE'),(1,'F6FFFE')],3),pile=0,glow=tip(.55,.35)); S.tile('gold',128,128,GOLD,pile=0,metal=.8); S.tile('silver',128,128,SILVER,pile=0,metal=.8); S.row=512; S.x=1792; 
    a=S.y; S.y=a+128; S.tile('core',128,128,plain([(0,'F5D79A'),(1,'FFF9E2')],8),pile=0,glow=1); S.y=a
    for k,fr,cr,horn,ring,m1,m2 in ((0,1,2,3,4,5,6),(7,8,9,10,11,12,13)):
        m.bundle(k,'down',8,.56,.38,(.66,.42),.85,(.0,.35,1.),.03,k,.04,.74,.30,rows=(12,8),sides=(8,7),arc=(0,np.pi,.6,np.pi*1.25,np.pi*.6)); m.bundle(fr,'frost',5,.50,.32,(.86,.56),.7,(.05,.35,1.),.03,fr,.04,.62,.10,rows=(11,7),sides=(8,7),arc=(0,np.pi,.5,np.pi*.7)); one(m,cr,'down',1.1,(.05,1.),rows=10)
        m.smooth(horn,'ice',sides=12,rows=12); m.smooth(ring,'silver',sides=14); one(m,m1,'down',1.15); one(m,m2,'frost',1.10,(.1,1.))
    m.cape(14,'mantle','down',7,.016,52,9,roll=.0135); skip(m,*range(18,43))                 # a soft roll of down; single tufts stood there like teeth
    m.smooth(43,'gold'); m.keep(44,'gold')
    for k in range(45,51): m.smooth(k,'ice',sides=8,rows=5)
    m.smooth(51,'core',sides=10,rows=5)
    m.bundle(52,'down',3,.95,.55,(.60,.45),.9,(.0,.35,1.),.05,52,.12,.55,.4,rows=(13,9),sides=(10,8)); m.bundle(53,'frost',4,.95,.55,(.62,.45),.9,(.0,.35,1.),.02,53,.10,.62,.4,rows=(13,9),sides=(10,8)); m.bundle(54,'down',3,.90,.55,(.60,.45),.9,(.0,.35,1.),.0,54,.12,.55,.4,rows=(13,9),sides=(10,8))
    for k,ax in ((55,(.35,.1,1.)),(56,(.8,.1,.45))):                                       # two floating eggs become shards of ice
        g,w=m.rings(k); c=g.mean((0,1)); w=w.mean((0,1)); m.shard(c,ax,.046,.019,'ice',w); m.shard(c+np.array([.034,.006,-.030]),np.array(ax)+[.3,0,-.2],.024,.010,'ice',w); skip(m,k)

def acorn(m):
    S=m.strip; S.tile('leaf',512,512,leafy([(0,'455F1E'),(.30,'6C8A2A'),(.72,'98B43A'),(1,'D6D264')],'E3DE92',.13,1),pile=.12); S.tile('gild',512,512,leafy([(0,'5E6E22'),(.34,'98982F'),(.74,'D9AE3F'),(1,'F6CF68')],'FBEFB4',.13,2),pile=.12); S.tile('rust',256,512,leafy([(0,'6B2F14'),(.35,'A84A1C'),(.75,'DD7A2B'),(1,'F7B04C')],'FBD79A',.14,3),pile=.12)
    def cap(U,T,w,h):
        c=grad([(0,'6E3E1C'),(1,'A9672F')],T); r=(T*7)%1; q=((U*14+.5*(np.floor(T*7)%2))%1)*2-1; return shade(c,5*(1-ramp(np.hypot(q,(r-.55)*1.7),.35,1.0))-2.5)
    def nut(U,T,w,h): return shade(grad([(0,'9A551C'),(.35,'C9822D'),(.8,'EDB455'),(1,'F9D98E')],T),1.6*np.sin(2*np.pi*U*9)*ramp(1-T,.1,.9)+.8*strokes(w,h,.3,.012,2.2,5))
    S.tile('nut',256,256,nut,pile=0); S.tile('cap',256,256,cap,pile=0); S.x=1280; S.y=256; S.tile('dew',128,128,plain([(0,'F3E08A'),(1,'FFFCE6')],6),pile=0,glow=1); S.tile('twig',128,128,plain([(0,'4E5F1E'),(1,'87A034')],7),pile=.1); S.tile('cream',128,128,plain([(0,'EBC991'),(1,'FFF4DB')],7),pile=0); S.tile('lit',128,128,metal('C98A2B','F3BE55','FFF0B4'),pile=0,metal=.4,glow=.55)
    fan=(0,1,3,5,7,9,11,13,15,17,19,21,23,25,27); skip(m,2,6,10,14,18,22,26,39,41,48,50,57,59,61)
    for i,k in enumerate(fan): m.blade(k,'gild' if i%5==2 else 'leaf',1.06,.20,.12,8,2,.07,.14,i*1.7)
    for i,k in enumerate(range(28,38)): m.blade(k,'gild' if i in (3,8) else 'rust' if i in (0,9) else 'leaf',1.02,.20,.12,8,2,.07,.14,i*2.3)
    for i,k in enumerate((38,40,47,49)): m.blade(k,'leaf' if i%2==0 else 'gild',1.15,.22,.14,9,2,.08,.12,i*1.1)
    for i,k in enumerate((42,51)): m.blade(k,'leaf',1.2,.22,.14,9,3,.06,.12,i)
    for i,k in enumerate((56,58,60)): m.blade(k,('leaf','gild','leaf')[i],1.10,.22,.14,9,2,.07,.12,i)
    for k in (4,8,12,16,20,24): m.smooth(k,'dew',sides=8,rows=5)
    for b,c,st,g in ((43,44,45,46),(52,53,54,55),(73,74,75,76)): m.smooth(b,'nut',sides=12,rows=8); m.smooth(c,'cap',sides=12,rows=6,fat=1.06); m.smooth(st,'twig',sides=6,rows=4); m.smooth(g,'cream',sides=8,rows=4)
    m.smooth(63,'nut',sides=16,rows=10); m.smooth(64,'cap',sides=16,rows=7,fat=1.06); m.smooth(65,'twig',sides=6,rows=5); m.smooth(66,'dew',sides=10,rows=5); m.smooth(62,'twig',sides=14,rows=7); m.smooth(67,'twig',sides=10,rows=5)
    for i,k in enumerate(range(68,73)): m.smooth(k,'twig',sides=9,rows=5)

def shark(m):
    def fin(U,T,w,h):
        c=grad([(0,'1E4F93'),(.35,'2B74AE'),(.72,'47A6C0'),(1,'9BE0D8')],np.clip(T+.05*np.cos(2*np.pi*U*7),0,1)); return shade(c,3.2*np.cos(2*np.pi*U*7)*ramp(T,.10,.5)+1.2*strokes(w,h,.2,.012,2.2,3))
    S=m.strip; S.tile('fin',512,512,fin,pile=0); S.tile('felt',512,512,cloth([(0,'DCC79C'),(.4,'F2E4C4'),(1,'FFF8E6')],None,(),'C9A766',(.92,.96),0,2),pile=.30); S.tile('cape',512,512,cloth([(0,'1B2A5C'),(.6,'25397A'),(1,'2E4890')],'F0B94E',[(x/7+.07*(i%2),.26+.25*i,.085,'wave','7DB4E6') for i in range(2) for x in range(7)]+[(x/7+.0715+.07*(i%2),.26+.25*i,.020,'dot','F7DFA2') for i in range(2) for x in range(7)],'F7DFA2',(.84,.92),7,aspect=m.ratio(52)),pile=.30)
    S.tile('navy',256,256,plain([(0,'1B2A5C'),(1,'33509C')],5),pile=.30); S.tile('gold',128,128,GOLD,pile=0,metal=.8); S.tile('leather',128,128,plain([(0,'6E3E22'),(1,'A9683A')],6),pile=.1); S.x=1536; S.y=256; S.tile('foam',128,128,plain([(0,'DCC79C'),(1,'FFFAEC')],6),pile=.30); S.tile('glass',128,128,plain([(0,'4E9FC4'),(1,'BFEFF0')],6),pile=0); S.tile('light',128,128,plain([(0,'F7DE98'),(1,'FFFBE2')],6),pile=0,glow=1); S.tile('lit',128,128,metal('C98A2B','F3BE55','FFF0B4'),pile=0,metal=.5,glow=.5); S.x=1792; S.y=0; S.row=512
    m.smooth(0,'felt',sides=20,rows=7)
    for k in (1,23): m.smooth(k,'felt',sides=14,rows=9)
    for k in (2,24): m.smooth(k,'gold',sides=6,rows=12)
    for k in (3,25): m.smooth(k,'navy',sides=8,rows=10)
    for k in (4,26): m.smooth(k,'gold',sides=5,rows=10)
    for k in (5,27,56,64,66): m.blade(k,'fin',1.12,.10,.34,9,3,.05,.16,k,shape=.60)
    for k in (15,37): m.blade(k,'fin',1.2,.10,.34,7,2,.04,.14,k)
    for k in (6,28): m.smooth(k,'lit',sides=5,rows=7)
    for k in (7,29): m.smooth(k,'gold',sides=18,rows=5)
    m.through(range(8,15),.0145,'gold',7,18); m.through(range(30,37),.0145,'gold',7,18)      # seven lumps in a row looked like the fingers of a fist
    for k in (16,38,65,67): skip(m,k)
    for k in (17,39): m.blade(k,'navy',1.1,.12,.30,7,2,.04,.12,k)
    for k in (18,40): m.smooth(k,'gold',sides=5,rows=6)
    m.through(range(19,23),.026,'foam',9,14,.45,.10); m.through(range(41,45),.026,'foam',9,14,.45,.10)
    m.smooth(45,'gold',sides=16,rows=4); m.smooth(46,'navy',sides=16,rows=4); m.smooth(47,'glass',sides=14,rows=4)
    for k in (48,49): m.smooth(k,'gold',sides=6,rows=3)
    m.smooth(50,'gold',sides=5,rows=7); m.smooth(51,'gold',sides=5,rows=10)
    m.cape(52,'cape','gold',6,.018,40,6,.004,.0085); m.belt(57,'leather',.046,.013)
    for k in (58,59): m.smooth(k,'gold',sides=8,rows=4)
    m.smooth(60,'gold',sides=16,rows=4); m.smooth(61,'glass',sides=14,rows=4); m.keep(62,'light'); m.smooth(63,'fin',sides=14,rows=11,t0=.05,t1=.60)

def starbear(m):
    S=m.strip; rng=np.random.default_rng(3); sky=[(float(x),float(t),float(r),'star' if r>.012 else 'dot','FFE08A') for x,t,r in zip((np.arange(26)*.618)%1,(np.arange(26)+.5)/26*.86+.05,rng.choice([.006,.008,.020,.026],26))]
    S.tile('night',512,512,cloth([(0,'3A3078'),(.5,'5445A0'),(1,'7562BE')],None,sky,None,(2,2),0,1),pile=.34); S.tile('plaid',512,512,checks('B9A2DC','FFEFD4',(10,5),None,2),pile=.40); S.tile('starry',512,256,cloth([(0,'332A6E'),(1,'4D3F98')],None,[(x,t,r*2.2,k,c) for x,t,r,k,c in sky],None,(2,2),6,3,m.ratio(21)),pile=.34)
    S.tile('gold',128,128,GOLD,pile=0,metal=.8); S.tile('light',128,128,plain([(0,'F7DE98'),(1,'FFFBE2')],6),pile=0,glow=1); S.tile('lit',128,128,metal('C98A2B','F3BE55','FFF0B4'),pile=0,metal=.5,glow=.6); S.x=1536; S.y=256; S.tile('fluff',256,256,fur([(0,'DDC29C'),(.5,'F8ECD6'),(1,'FFFDF6')],3.0,2.2,1.5,5,.26),pile=.95); S.tile('bow',256,256,cloth([(0,'443889'),(1,'6A57B4')],None,(),None,(2,2),3,4),pile=.34)
    m.smooth(0,'night',sides=20,rows=18); m.smooth(1,'plaid',sides=24,rows=8,fat=1.04)
    for k in (*range(2,11),36,44,47): m.keep(k,'gold')
    m.smooth(11,'gold',sides=10,rows=5); m.keep(12,'lit')
    for k in (13,*range(15,21),48,49,50,51): m.keep(k,'light')
    m.smooth(14,'lit',sides=6,rows=48)
    m.cape(21,'starry','fluff',6,.014,44,7,.0035,.011,seed=2); m.cape(25,'plaid','fluff',6,.014,44,7,.0035,.011,seed=2)
    for k in (29,30,31,37,38,39): m.smooth(k,'fluff',sides=10,rows=6,fat=1.10)
    for k in (32,40): m.smooth(k,'bow',sides=14,rows=9,fat=1.05)
    for k in (33,41): m.smooth(k,'bow',sides=10,rows=9)
    for k in (34,42): m.smooth(k,'gold',sides=5,rows=7)
    skip(m,35,43)                                                                         # two flat pads on the back of the cape
    for k in (45,46): m.smooth(k,'bow',sides=12,rows=6)

def shadecat(m):
    S=m.strip; S.tile('plume',768,512,fur([(0,'41283F'),(.30,'643A60'),(.58,'8C3F74'),(.82,'C4537F'),(1,'F49AA6')],4.6,3.0,1.9,1,.15),pile=lambda U,T:.80-.28*ramp(T,.6,1),glow=tip(.30,.82))
    moon=[(x/9+.055*(i%2),.24+.20*i,.056 if (x+i)%3 else .028,'star','D9D2EA') for i in range(3) for x in range(9)]
    S.tile('mantle',512,512,cloth([(0,'35204A'),(.65,'512E69'),(1,'6A3B7C')],'C24F6E',moon,'D9D2EA',(.87,.94),8,aspect=m.ratio(30)),pile=.34); S.tile('under',512,256,cloth([(0,'7A2747'),(1,'B5405E')],'E4DDF2',(),None,(.80,.92),8),pile=.34)
    S.tile('silver',128,128,SILVER,pile=0,metal=.8); S.tile('moon',128,128,metal('A79FC6','DAD4EA','FFFDFF'),pile=0,metal=.4,glow=.9); S.x=1280; S.y=256; S.tile('gem',128,128,plain([(0,'9E2348'),(1,'F2708C')],6),pile=0,glow=1); S.tile('night',128,128,plain([(0,'2E2758'),(1,'5A4F9C')],6),pile=0); S.tile('light',128,128,plain([(0,'F7DE98'),(1,'FFFBE2')],6),pile=0,glow=1); S.tile('gold',128,128,GOLD,pile=0,metal=.8)
    for a,b,c,lf in ((0,1,2,3),(11,12,13,14)):
        m.bundle(a,'plume',3,.86,.52,(.52,.42),.9,(.0,.25,.80),.02,a,.14,.60,.4,rows=(11,7),sides=(8,6),arc=(0,np.pi,.5)); one(m,b,'plume',1.0,(.42,1.),rows=10,sides=8); one(m,c,'plume',1.0,(.0,.72),rows=10,sides=8); one(m,lf,'plume',1.05,(.62,1.),rows=8)
    for k in (4,15): m.smooth(k,'moon',sides=8,rows=11)
    for k in (5,16): m.smooth(k,'silver',sides=7,rows=6)
    for k in (6,17): m.blade(k,'mantle',1.05,.14,.24,7,2,.05,.1,k)
    skip(m,7,18)
    for k in (8,19): m.smooth(k,'silver',sides=6,rows=3)
    for k in (9,20,23,36): m.keep(k,'silver')
    for k in (10,21,24,37): m.keep(k,'gem')
    m.keep(22,'night'); m.keep(25,'light'); m.smooth(34,'gold'); m.keep(35,'gold')
    m.cape(26,'under','silver',8,.018,44,4,.0035,.0075,seed=4); m.cape(30,'mantle','plume',8,.018,48,6,.0035,.0085,seed=4)
    for k,r,p in ((38,39,40),(41,42,43)):
        m.bundle(k,'plume',12,.62,.46,(.52,.34),.92,(.0,.42,1.),.06,k,.04,.84,.6,rows=(14,8),sides=(9,6)); one(m,r,'plume',.95,(.35,1.),.5,rows=9); m.bundle(p,'plume',3,.92,.55,(.60,.45),.9,(.45,.7,1.),.0,p,.12,.6,.5,rows=(10,7),sides=(8,6))
RECIPES=dict(P00_fox_evo=fox,P02_pup_evo=pup,P03_acorn_evo=acorn,P04_shark_evo=shark,P05_starbear_evo=starbear,P06_shadecat_evo=shadecat)
