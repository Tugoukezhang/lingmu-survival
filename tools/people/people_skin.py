"""One skin for every person: arms, hands, neck and ears take the tone that the shader paints on the face (_Cheek in Toon.cs).

The atlas of a Tripo figure bakes the light of its preview into the skin: the palm is cream, the back of the hand brown, the wrist red, and
each of its islands a little different. In the game the face is painted by the shader in one clean tone, so the hands looked borrowed.
Every texel of skin keeps a third of its own light and shade, takes the tone of the face, and a little warmth where blood shows: knuckles,
finger tips, elbows, the edge of the ear.

    python -B tools/art/people_skin.py            look only (sheet of the mask and of the new paint)
    python -B tools/art/people_skin.py --write    write the textures (the closed-eye copies as well)
"""
import sys, os
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path[:0]=['D:/ClaudeTools/r33/arms',HERE]
import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt, gaussian_filter
from stage import Rig, V, un, sheet, draw
from skinmap import bake
from hands_true import hand
ART='D:/Codex/lingmu-survival/unity/Assets/Art/Characters/'
CHEEK={'H01_hero':(245,202,172),'B01_npc_granny':(243,198,166),'B02_npc_ali':(246,197,161),'B03_npc_lumi':(245,202,172)}
FILES={'H01_hero':('H01_hero_big','H01_hero_big_eyes_closed'),'B01_npc_granny':('B01_npc_granny_albedo',),'B02_npc_ali':('B02_npc_ali_albedo','B02_npc_ali_albedo_eyes_closed'),'B03_npc_lumi':('B03_npc_lumi_albedo','B03_npc_lumi_albedo_eyes_closed')}
fade=lambda x,a,b: (lambda t: t*t*(3-2*t))(np.clip((x-a)/(b-a),0,1))
def lab(rgb):
    x=np.clip(rgb,0,1); x=np.where(x>.04045,((x+.055)/1.055)**2.4,x/12.92)@np.array([[.4124,.2126,.0193],[.3576,.7152,.1192],[.1805,.0722,.9505]],np.float32)/np.array([.9505,1,1.089],np.float32)
    f=np.where(x>.008856,np.cbrt(x),7.787*x+16/116); return np.stack((116*f[...,1]-16,500*(f[...,0]-f[...,1]),200*(f[...,1]-f[...,2])),-1)
def zones(s):
    """per vertex: weight on the arms (from the shoulder down), on the head and neck, on the legs"""
    pick=lambda ok: (np.isin(s.bi,[i for b,i in s.idx.items() if ok(b)])*s.bw).sum(1)
    arm=pick(lambda b: any(k in b for k in ('UpperArm','LowerArm','Hand','Thumb','Index','Middle','Ring','Pinky','elbow')))
    head=pick(lambda b: any(k in b for k in ('Head','Neck','Jaw','Eye'))); leg=pick(lambda b: any(k in b for k in ('UpperLeg','LowerLeg','knee')))
    return arm,head,leg
def blood(s):
    """per vertex: where warmth shows, 0..1 (rest pose, 1 = body height)"""
    v=s.v; k=np.zeros(len(v)); near=lambda p,r: np.exp(-((v-p)**2).sum(1)/(2*r*r))
    for sd in ('Left_','Right_'):
        for f in ('Index','Middle','Ring','Pinky','Thumb'):
            d=s.p[sd+f+'Distal']; m=s.p[sd+f+'Intermediate']; p=s.p[sd+f+'Proximal']; tip=d+(d-m)*1.15
            k=np.maximum(k,.95*near(tip,.0085)); k=np.maximum(k,.42*near(p+V(0,.012,0),.0095)); k=np.maximum(k,.25*near(m+V(0,.008,0),.006))
        e=s.p[sd+'LowerArm']; k=np.maximum(k,.60*near(e+V(0,0,-.030),.020))
    return k
# where bare skin begins along the arm (body heights from the middle, T-pose) and how thick the arm is there: the cuffs are thicker
SLEEVE={'H01_hero':(.166,.0335,.25),'B01_npc_granny':(.314,.046,.33),'B02_npc_ali':(.250,.0365,.32),'B03_npc_lumi':(.341,.050,.35)}
EYE={'H01_hero':.727,'B01_npc_granny':.748,'B02_npc_ali':.770,'B03_npc_lumi':.727}
def skin(name,size=2048):
    s=Rig(name); native=np.asarray(Image.open(ART+f'{name}/Textures/{FILES[name][0]}.jpg').convert('RGB').resize((size,size),Image.LANCZOS),np.float32)/255
    arm,head,leg=zones(s); at=np.stack((arm,head,leg,blood(s),s.v[:,0],s.v[:,1],s.v[:,2]),1).astype(np.float64); out=np.zeros((size,size,7),np.float32); own=np.full((size,size),-1,np.int64)
    bake(s.uv.astype(np.float64),s.tri.astype(np.int64),at,size,out,own); used=own>=0; tex=native; k=size/2048
    L=lab(tex); soft=np.stack([gaussian_filter(L[...,c],1.2*k) for c in range(3)],-1); chroma=np.hypot(soft[...,1],soft[...,2]); hue=np.degrees(np.arctan2(soft[...,2],soft[...,1]))
    # skin of these atlases: light, hue 46-74 deg, chroma 24-46. Cream cloth has less chroma, brown leather and hair less light
    tone=fade(soft[...,0],58,66)*fade(chroma,14,21)*(1-fade(chroma,56,66))*fade(hue,30,40)*(1-fade(hue,76,84))
    x=np.abs(out[...,4]); y=out[...,5]; z=out[...,6]; start,thick,free=SLEEVE[name]; e=s.p['Left_LowerArm']; r=np.hypot(y-e[1],z-e[2])
    bare=(out[...,0]>.4)*(x>start)*((r<thick)|(x>free))                       # the whole arm beyond the cuff, whatever its colour
    ear=(out[...,1]>.4)*fade(x,.066,.080)*(x<.18)*(y>EYE[name]-.095)*(y<EYE[name]+.035)*(np.abs(z)<.10)*tone
    neck=(out[...,1]>.4)*(x<.075)*(y<EYE[name]-.095)*tone
    m=np.maximum(bare.astype(np.float32),np.maximum(ear,neck))*used
    return s,tex,out,used,m.astype(np.float32),L,bare>0
def rgb(L):
    fy=(L[...,0]+16)/116; f=np.stack((fy+L[...,1]/500,fy,fy-L[...,2]/200),-1); x=np.where(f>.20689,f**3,(f-16/116)/7.787)*np.array([.9505,1,1.089])
    l=np.clip(x@np.array([[3.2406,-.9689,.0557],[-1.5372,1.8758,-.2040],[-.4986,.0415,1.0570]]),0,1); return np.where(l>.0031308,1.055*l**(1/2.4)-.055,12.92*l)
SPOT_G=[((.179,.697,-.050),.014),((.179,.697,-.0185),.014),((.138,.688,.017),.016),((.114,.672,.107),.013),((.1977,.767,-.0005),.011),((.1933,.768,.014),.011),((.084,.918,.038),.026),((.099,.9125,.029),.016),((.0413,.887,-.159),.016),((.009,.889,-.151),.011),((.107,.778,.150),.014),((-.102,.658,.105),.012)]
SPOT_A=[((-.137,.7153,-.001),.013),((.1351,.7092,.0037),.013)]
# Strokes of a neighbouring part that the generator left on hair and cheek: (what counts as a stain, what is clean), where (their right, up, ahead), how far
PINK=(lambda L:fade(L[...,1],6.5,13)*(1-fade(L[...,2],17,24)*fade(L[...,0],58,66)),lambda L:(L[...,1]<6)&(L[...,0]>58)&(L[...,2]<13)); DARK=(lambda L:fade(80-L[...,0],3,12),lambda L:(L[...,0]>78)&(L[...,1]<18))
SPOTS={'B01_npc_granny':[(PINK,p,r) for p,r in SPOT_G],'B02_npc_ali':[(DARK,p,r) for p,r in SPOT_A]}
def heal(name,out,used,res):
    from scipy.spatial import cKDTree
    L=lab(res); soft=np.stack([gaussian_filter(L[...,c],1.0*res.shape[0]/2048) for c in range(3)],-1); count=0
    for (bad,good),p,r in SPOTS.get(name,[]):
        d=np.sqrt(((out[...,4:7]-np.array(p))**2).sum(-1)); ball=used&(d<r*4); how=bad(soft)*(1-fade(d,r*.75,r)); q=ball&(how>.02); g=ball&good(soft)&~q
        if g.sum()<30 or q.sum()<1: print('   nothing to heal at',p,q.sum(),g.sum()); continue
        G=np.where(g); step=max(1,len(G[0])//6000); G=(G[0][::step],G[1][::step]); T=cKDTree(out[G][:,4:7]); Q=np.where(q); dist,i=T.query(out[Q][:,4:7],k=24); w=1/(dist+.0015)**2; w/=w.sum(1,keepdims=True)
        h=how[Q][:,None]; res[Q]=res[Q]*(1-h)+(res[G][i]*w[...,None]).sum(1)*h; count+=q.sum()
    if count: print('   healed',count,'texels')
    return res
def paint(name,size=2048,tex=None):
    s,own_tex,out,used,m,L,bare=skin(name,size); tex=own_tex if tex is None else tex; L=lab(tex); k=size/2048
    t=lab(np.array(CHEEK[name],np.float32)[None,None]/255)[0,0]; new=L.copy()
    for zone in (bare,(m>0)&~bare):
        q=zone&(m>.5)
        if q.sum()<50: continue
        mid=np.median(L[q],0); d=L[zone]-mid; keep=np.where(np.abs(d)<9,d,np.sign(d)*(9+(np.abs(d)-9)*.25)); new[zone]=t+keep*np.array([.22,.20,.20])
    # the fingers that LingmuHandBake builds read a patch of the atlas away from their own place: no cuff shade, no blush there
    fing=(np.isin(s.bi,[i for b_,i in s.idx.items() if any(f in b_ for f in ('Index','Middle','Ring','Pinky'))])*s.bw).sum(1); hands=np.where(fing>.8)[0]
    px=np.clip((np.stack(((1-s.uv[hands,1])*size,s.uv[hands,0]*size),1)).astype(int),0,size-1); seed=np.ones((size,size),bool); seed[px[:,0],px[:,1]]=False; away=distance_transform_edt(seed)
    far=np.abs(out[...,4])<np.abs(s.v[hands,0]).min()-.03; borrowed=1-(1-fade(away,8*k,26*k))*far
    b=out[...,3]*bare*borrowed; start=SLEEVE[name][0]; cuff=bare*(1-fade(np.abs(out[...,4]),start,start+.022))*borrowed
    new[...,0]-=2.6*b+5.0*cuff; new[...,1]+=7.0*b+3.2*cuff; new[...,2]+=1.2*b+1.5*cuff
    res=tex*(1-m[...,None])+rgb(new)*m[...,None]
    # where the old fingers were, nobody owns the paint now, and the new ones still read it
    x=np.abs(out[...,4]); rim=np.abs(s.v[hands,0]).min(); root=bare&(x>rim-.03)&(x<rim+.004)&(b<.2); flat=np.median(new[root],0) if root.sum()>50 else t
    patch=(away<14*k)&~used; res[patch]=rgb(flat[None])[0]
    res=heal(name,out,used,res); m=m.copy()
    # and the gutter around the islands follows them, or the far mips bring the old tone back
    done=used|patch; dist,(iy,ix)=distance_transform_edt(~done,return_indices=True); changed=np.abs(res-tex).max(-1)>.004; near=(~done)&(dist<14*k)&changed[iy,ix]; res[near]=res[iy[near],ix[near]]
    return s,tex,res,m
def view(s,tex,box=(-.30,.30,.55,1.02)):
    keep=s.tex; s.tex=tex.astype(np.float32); a=[draw(s,s.v,yaw=y,box=b,size=330) for y,b in ((25,box),(-60,box))]; h=[hand(s,s.v,s.n,s.tex,'Left_',V(*d),size=330,flat=f) for d,f in (((0,1,.15),True),((0,-1,.15),True),((0,1,.15),False))]; s.tex=keep; return a+h
if __name__=='__main__':
    write='--write' in sys.argv; ims=[]; names=[]
    for n in ('B01_npc_granny','B02_npc_ali','B03_npc_lumi','H01_hero'):
        if write:
            for f in FILES[n]:
                p=ART+f'{n}/Textures/{f}.jpg'; im=Image.open(p).convert('RGB'); size=im.width; src=np.asarray(im,np.float32)/255
                _,_,res,m=paint(n,size,src); Image.fromarray((np.clip(res,0,1)*255+.5).astype(np.uint8)).save(p,quality=95,subsampling=0); print('written',p,size,'%.1f%% of the sheet'%(m.mean()*100))
            continue
        s,tex,res,m=paint(n); print(n,'%.1f%% of the sheet'%(m.mean()*100))
        for k,im in enumerate(view(s,tex)+view(s,res)): ims.append(im); names.append(f'{n} {k}')
    if ims: print(sheet(ims,10,names,'skin_new.jpg'))
