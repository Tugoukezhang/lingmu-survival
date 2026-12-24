"""python -B seeall.py <who> [step] [yaw] [cell] [clip,clip…]: every clip of one person, a row each"""
import sys,time; _a=sys.argv[:]; sys.argv=['see.py']
import see as S; from see import *; from PIL import Image, ImageDraw
who=_a[1]; step=float(_a[2]) if len(_a)>2 else .3; yaw=float(_a[3]) if len(_a)>3 else 20; cell=int(_a[4]) if len(_a)>4 else 121; only=_a[5].split(',') if len(_a)>5 else None; t0=time.time()
N=NAMES[who]; g=Rig(N); rig=bones(N); rows=[]
for (w,clip),make in K.CLIPS.items():
    if w!=who or (only and clip not in only) or (not only and clip=='idle'): continue
    c=make(); D,root=c.solve(rig,K.STYLE[who]); n=len(root); ims=[]
    for i in range(0,n,max(1,int(round(step*24)))):
        Q,p=body(D,root,i); v,J=g.skin(Q,p); ims.append((draw(g,v,yaw,5,(-.42,.42,-.03,1.25),size=cell),f'{clip} {i/24:.1f}'))
    rows.append(ims)
W=max(len(r) for r in rows); W=min(W,16); lines=[r[i:i+W] for r in rows for i in range(0,len(r),W)]; im0=rows[0][0][0]; im0=im0 if isinstance(im0,Image.Image) else Image.fromarray(im0); w,h=im0.size
S_=Image.new('RGB',(W*w,len(lines)*h),(255,255,255)); d=ImageDraw.Draw(S_)
for y,r in enumerate(lines):
    for x,(im,t) in enumerate(r): S_.paste(im if isinstance(im,Image.Image) else Image.fromarray(im),(x*w,y*h)); d.text((x*w+3,y*h+2),t,fill=(0,0,0))
S_.save(f'D:/ClaudeTools/r33/acting_tools/all_{who}.jpg',quality=88); print(S_.size,round(time.time()-t0,1))
