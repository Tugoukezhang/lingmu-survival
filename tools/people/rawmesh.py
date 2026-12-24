# the vertices of a .rig in the space of the mesh itself (what LingmuFurBake sees): x sideways, forward = -y, up = -z
import struct, numpy as np
def raw(name):
    d=open('D:/ClaudeTools/r33/arms/rigs/'+name+'.rig','rb')
    n=0;k=0
    while True:
        b=d.read(1)[0]; n|=(b&127)<<k; k+=7
        if b<128: break
    d.read(n); n=struct.unpack('<i',d.read(4))[0]; return np.frombuffer(d.read(12*n),'<f4').reshape(-1,3).astype(float)
if __name__=='__main__':
    import sys
    for w in sys.argv[1:] or ['B02_npc_ali']:
        v=raw(w); lo,hi=v.min(0),v.max(0); s=hi-lo; print(w,len(v),'lo',lo.round(5),'hi',hi.round(5),'extents',(s/s.max()).round(5),'centre',((lo+hi)/2/s.max()).round(5))
