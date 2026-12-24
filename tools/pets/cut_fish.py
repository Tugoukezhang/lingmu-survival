# Cuts the painted fish out of their white paper: fill from the border, a soft edge measured from the brown outline, 512 px.
import numpy as np, sys, glob, os
from PIL import Image
from scipy import ndimage as nd
src='D:/ClaudeTools/r33/fish/'; out=sys.argv[1] if len(sys.argv)>1 else 'D:/ClaudeTools/r33/next/files/Fish/'
os.makedirs(out,exist_ok=True)
for p in sorted(glob.glob(src+'fish_*.png')):
    im=np.asarray(Image.open(p).convert('RGB')).astype(np.float32); h,w,_=im.shape
    white=im.min(2)>232
    lab,n=nd.label(white); border=np.unique(np.concatenate([lab[0],lab[-1],lab[:,0],lab[:,-1]])); paper=np.isin(lab,border[border>0])
    # nearest pixel that is surely ink: 5 px inside
    inside=nd.binary_erosion(~paper,iterations=4)
    d,(iy,ix)=nd.distance_transform_edt(~inside,return_indices=True)
    ink=im[iy,ix]
    dist=nd.distance_transform_edt(~paper)
    # share of ink in a pixel of the edge: how far its colour has gone from white to the ink behind it
    den=np.maximum(1,(255-ink)); a=((255-im)/den).mean(2).clip(0,1)
    alpha=np.where(paper,0,np.where(dist<5,np.maximum(a,(dist/5).clip(0,1)*0),1)); alpha=np.where(paper&(im.min(2)>250),0,alpha)
    # paper pixels right at the edge keep their small share too
    ring=paper&(nd.distance_transform_edt(paper)<2.5); alpha=np.where(ring,a*.9,alpha)
    col=np.where((dist<5)[...,None]|paper[...,None],ink,im)
    pm=np.dstack([col*alpha[...,None],alpha*255]).astype(np.float32)
    # trim to the drawing, square with a margin of 4 %
    ys,xs=np.where(alpha>.02); y0,y1,x0,x1=ys.min(),ys.max(),xs.min(),xs.max(); s=int(max(y1-y0,x1-x0)*1.08); cy,cx=(y0+y1)//2,(x0+x1)//2
    sq=np.zeros((s,s,4),np.float32); oy,ox=cy-s//2,cx-s//2
    ya,yb,xa,xb=max(0,oy),min(h,oy+s),max(0,ox),min(w,ox+s); sq[ya-oy:yb-oy,xa-ox:xb-ox]=pm[ya:yb,xa:xb]
    ch=[np.asarray(Image.fromarray(sq[...,k]).resize((512,512),Image.LANCZOS)) for k in range(4)]
    A=ch[3].clip(0,255); rgb=np.dstack([np.where(A>1,ch[k]/np.maximum(A,1)*255,0) for k in range(3)]).clip(0,255)
    # colour under the clear pixels: the outline's, so that filtering never pulls black in
    m=A>8; dd,(jy,jx)=nd.distance_transform_edt(~m,return_indices=True); rgb=np.where(m[...,None],rgb,rgb[jy,jx])
    res=Image.fromarray(np.dstack([rgb,A]).astype(np.uint8),'RGBA'); res.save(out+os.path.basename(p),optimize=True)
    print(os.path.basename(p),im.shape,'box',x1-x0,y1-y0,'kb',os.path.getsize(out+os.path.basename(p))//1024)
# a sheet on two papers to judge the edges
ims=[Image.open(q) for q in sorted(glob.glob(out+'fish_*.png'))]; S=Image.new('RGB',(6*300,4*300))
for half,c in enumerate([(255,248,231),(58,84,110)]):
    for i,q in enumerate(ims):
        t=Image.new('RGB',(300,300),c); r=q.resize((280,280),Image.LANCZOS); t.paste(r,(10,10),r); S.paste(t,((i%6)*300,(half*2+i//6)*300))
S.save(sys.argv[2] if len(sys.argv)>2 else 'D:/ClaudeTools/r33/fish/cut_sheet.jpg',quality=92)
