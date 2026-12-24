"""Which texels of a person's atlas are bare skin outside the face, by bone and colour; and what is free in the atlas."""
import sys; sys.path.insert(0,'D:/ClaudeTools/r33/arms')
from stage import *
import numba as nb
@nb.njit(cache=True)
def bake(uv,tri,at,N,out,own):
    # interpolates per-vertex data over the triangles in texture space
    for t in range(len(tri)):
        a,b,c=tri[t]; x0,y0=uv[a,0]*N,(1-uv[a,1])*N; x1,y1=uv[b,0]*N,(1-uv[b,1])*N; x2,y2=uv[c,0]*N,(1-uv[c,1])*N
        d=(x1-x0)*(y2-y0)-(x2-x0)*(y1-y0)
        if abs(d)<1e-9: continue
        lx=max(0,int(min(x0,x1,x2)-1)); hx=min(N-1,int(max(x0,x1,x2)+1)); ly=max(0,int(min(y0,y1,y2)-1)); hy=min(N-1,int(max(y0,y1,y2)+1))
        for y in range(ly,hy+1):
            for x in range(lx,hx+1):
                px=x+.5; py=y+.5
                w1=((px-x0)*(y2-y0)-(x2-x0)*(py-y0))/d; w2=((x1-x0)*(py-y0)-(px-x0)*(y1-y0))/d; w0=1-w1-w2
                e=-.6/max(abs(d)**.5,1)            # a hair beyond the edge
                if w0<e or w1<e or w2<e: continue
                if own[y,x]>=0 and (w0<0 or w1<0 or w2<0): continue
                own[y,x]=t
                for k in range(at.shape[1]): out[y,x,k]=w0*at[a,k]+w1*at[b,k]+w2*at[c,k]
if __name__=='__main__':
    for n in ('B01_npc_granny','B02_npc_ali','B03_npc_lumi','H01_hero'):
        s=Rig(n); N=2048; names={i:b for b,i in s.idx.items()}
        main=np.array([names[i] for i in s.bi[np.arange(len(s.bi)),s.bw.argmax(1)]])
        grp={'hand':('Hand','Thumb','Index','Middle','Ring','Pinky'),'arm':('LowerArm','UpperArm','elbow'),'leg':('UpperLeg','LowerLeg','Foot','Toes','knee'),'neck':('Neck',),'head':('Head',)}
        col=np.stack([s.tex[np.clip(((1-s.uv[:,1])*N).astype(int),0,N-1),np.clip((s.uv[:,0]*N).astype(int),0,N-1)]],0)[0]
        print(n,'tris',len(s.tri),'uv range',s.uv.min(0),s.uv.max(0))
        for g,keys in grp.items():
            m=np.array([any(k in b for k in keys) for b in main]); 
            if m.sum(): print('  ',g,m.sum(),'median colour',(np.median(col[m],0)*255).astype(int),'10/90%',(np.percentile(col[m],10,0)*255).astype(int),(np.percentile(col[m],90,0)*255).astype(int))
        at=np.concatenate((s.v,s.n),1).astype(np.float64); out=np.zeros((N,N,6)); own=np.full((N,N),-1,np.int64)
        bake(s.uv.astype(np.float64),s.tri.astype(np.int64),at,N,out,own); print('   used',(own>=0).mean())
        Image.fromarray(((own>=0)*255).astype(np.uint8)).resize((512,512)).save(f'D:/ClaudeTools/r33/arms/used_{n}.png')
