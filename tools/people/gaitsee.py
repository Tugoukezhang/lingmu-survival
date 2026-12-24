"""python -B gaitsee.py <old|new> <who> <clip> [frames] [yaws] [cell]: one stride of a gait, drawn from the generator itself"""
import sys,time; _a=sys.argv[:]; sys.argv=['x','D:/ClaudeTools/blender/blender-4.2.23-windows-x64/4.2/scripts/addons_core/io_scene_fbx']
sys.path.insert(0,'D:/ClaudeTools/r33/arms'); sys.path.insert(0,'D:/Codex/lingmu-survival/tools/blender'); sys.path.insert(0,'D:/ClaudeTools/r33/acting_tools')
import importlib.util
def gaits(which):
    f={'old':'D:/ClaudeTools/r33/bak/people_motion/hero_gait.before.py','new':'D:/ClaudeTools/r33/acting_tools/hero_gait.py'}[which]; s=importlib.util.spec_from_file_location('gaits_'+which,f); m=importlib.util.module_from_spec(s); s.loader.exec_module(m); return m
from holds import *; import puppet as PP; from see import bones,body
def setup(m,who,clip,rig):
    if who=='hero': return m.prepare(dict(m.GAITS[clip]))
    w=m.FOLK[NAMES[who]]; hero=bones('H01_hero'); leg=lambda r: sum(np.linalg.norm(r.p[b]-r.p[a]) for a,b in (('Left_UpperLeg','Left_LowerLeg'),('Left_LowerLeg','Left_Foot')))
    k,tall,was=leg(rig)/leg(hero),rig.p['Left_Foot'][2],hero.p['Left_Foot'][2]; g=dict(w[clip],metres=w['metres'],heel=.8*min(rig.soles[s][0][:,0].min() for s,_,_ in m.SIDES))
    g['swing']=[(s,x*k,tall+(z-was)*k*g['lift'],a*g['turn']) for s,x,z,a in m.GAITS[g['like']]['swing']]; return m.prepare(g)
if __name__=='__main__':
    t0=time.time(); which,who,clip=_a[1:4]; N=int(_a[4]) if len(_a)>4 else 10; yaws=[float(x) for x in (_a[5] if len(_a)>5 else '90,20').split(',')]; cell=int(_a[6]) if len(_a)>6 else 190
    name=NAMES[who]; rig=bones(name); sk=Rig(name); ims=[];lab=[]
    for w in which.split(','):
        m=gaits(w); g=setup(m,who,clip,rig); D,hips,_=m.author(rig,g)
        for y in yaws:
            for i in range(N):
                j=int(g['per']*i/N); Q,p=body(D,hips,j); v,J=sk.skin(Q,p); ims.append(draw(sk,v,y,6,(-.42,.42,-.03,1.08),size=cell)); lab.append(f'{w} {clip} {i/N:.2f}')
    print(sheet(ims,N,lab,f'../acting_tools/gait_{who}_{clip}.jpg'),round(time.time()-t0,1))
