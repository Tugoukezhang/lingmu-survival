"""The last coat of paint for the people, always from the untouched textures (r33/bak/hair): strands in the hair, even skin at Ali's temples and ears. (The brown blots on his shirt were not paint: Lingmu/Toon took cream folds for skin.)
    python -B tools/art/people_paint.py [who]            look only
    python -B tools/art/people_paint.py --write [who]    write the textures and the closed-eye copies"""
import sys, os, time
HERE=os.path.dirname(os.path.abspath(__file__)); sys.path[:0]=['D:/ClaudeTools/r33/arms',HERE]
import numpy as np
from PIL import Image
import people_hair as H, people_face as FA
from people_skin import ART, FILES, Rig, draw, sheet
WHO=['H01_hero','B02_npc_ali','B01_npc_granny']
def coat(who,s,tex,d,mask):
    size=tex.shape[0]; at=lambda a: np.asarray(Image.fromarray(a.astype(np.float32)).resize((size,size),Image.BICUBIC),np.float32) if a.shape[0]!=size else a.astype(np.float32)
    if who=='H01_hero' : tex=H.mend(tex)
    tex=H.lay(tex,at(d),who,np.clip(at(mask),0,1))
    if who=='B02_npc_ali': tex,_,_=FA.clean(who,s,tex)
    return tex
if __name__=='__main__':
    write='--write' in sys.argv; ims=[]; labs=[]; t0=time.time()
    for who in ([a for a in sys.argv[1:] if not a.startswith('--')] or WHO):
        s,tex,d,mask,_,_=H.comb(who,2048); s=Rig(who)
        if write:
            for t in FILES[who]:
                im=Image.open(H.source(who,t)).convert('RGB'); out=coat(who,s,np.asarray(im,np.float32)/255,d,mask); Image.fromarray((np.clip(out,0,1)*255+.5).astype(np.uint8)).save(ART+f'{who}/Textures/{t}.jpg',quality=95,subsampling=0); print('written',t,im.size,'%.0f s'%(time.time()-t0),flush=True)
            continue
        raw=np.asarray(Image.open(H.source(who,FILES[who][0])).convert('RGB').resize((2048,2048),Image.LANCZOS),np.float32)/255; new=coat(who,s,raw,d,mask)
        for tag,t in (('before',raw),('after',new)):
            s.tex=t.astype(np.float32); ims+=[draw(s,s.v,yaw=y,pitch=4,box=(-.40,.40,.28,1.08),size=620) for y in (25,205)]; labs+=[f'{who} {tag}']*2
        print(who,'%.0f s'%(time.time()-t0),flush=True)
    if ims: print(sheet(ims,4,labs,'paint_new.jpg'))
