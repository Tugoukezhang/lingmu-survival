import sys,time; t0=time.time(); sys.argv=['x']
from gaitsee import *
from hemfix import hem,settle
name='H01_hero'; rig=bones(name); a,b=Rig(name),Rig(name); settle(b); hem(b); m=gaits('new'); ims=[];lab=[]
row=[('run',75,1),('run',75,5),('run',165,2),('run',15,6)]
for tag,sk in (('old',a),('new',b)):
    for clip,yaw,j8 in row:
        g=setup(m,'hero',clip,rig); D,hips,_=m.author(rig,g)
        j=int(g['per']*j8/8); Q,p=body(D,hips,j); v,J=sk.skin(Q,p); c=float(p[0])*np.cos(np.radians(yaw)); ims.append(draw(sk,v,yaw,4,(c-.17,c+.17,.44,.70),size=460)); lab.append(f'{tag} {clip} {yaw} {j8}')
print(sheet(ims,4,lab,'../acting_tools/settle.jpg'),round(time.time()-t0,1))
