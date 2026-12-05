"""Build round-two characters from current installed FBXs and render actual reimports."""
from collections import defaultdict
import io
import json
from pathlib import Path
import shutil
import subprocess
import sys

import numpy as np

sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from perf2_round2 import BUDGET,CHAR,child,digest,document,source,staging,texture,write_fbx
from perf2_build import clamp_skin,detail_pins,skin
from perf2_sheets import read_mesh
from perf_collapse import Silhouettes
from perf_decimate import array_at,geometry,replace_geometry,set_array,topology
from perf_native import charts


def build(asset):
    src=source(asset)
    tree,version,obj,m=document(src)
    p,f,uv,ui,n,ni,pol=geometry(m)
    pos,first,inv=np.unique(p,axis=0,return_index=True,return_inverse=True)
    fs=inv[f]
    chart=charts(fs,ui)
    clusters,weights=skin(obj,len(p))
    assert np.allclose(weights,weights[first[inv]],atol=1e-8,rtol=0)
    opened,closed=texture(asset),texture(asset,True)
    fixed=inv[detail_pins(p,clusters,weights)].astype(int)
    sample=read_mesh(src,asset,True)
    assert np.allclose(sample['poses'][0],p,atol=1e-5,rtol=0)
    folder=staging(asset)
    print('REDUCE',asset,len(f),flush=True)
    buf=io.BytesIO()
    np.savez(buf,asset=asset,folder=str(folder),p=pos,f=fs,uv=uv,ui=ui,chart=chart,
             poses=sample['poses'][:,first],fixed=fixed,size=4096,
             opened=str(opened),closed=str(closed) if closed else '',target=BUDGET[asset])
    subprocess.run([shutil.which('python') or 'python','-B',str(Path(__file__).with_name('perf2_character_reduce.py'))],
                   input=buf.getvalue(),check=True)
    out=np.load(folder/'reduction.npz')
    h,iu,ancestry=out['h'],out['iu'],out['ancestry']
    meta=json.loads(str(out['report']))
    patch=out['protected']
    out.close()
    (folder/'reduction.npz').unlink()
    assert topology(p,f)==topology(pos,h)
    src_norm=defaultdict(set)
    for c,t,u,ns in zip(chart.tolist(),fs.tolist(),ui.tolist(),ni.tolist()):
        for v,i,j in zip(t,u,ns):src_norm[c,v,i].add(j)
    inn=ni[ancestry].copy()
    for row,(c,t,u) in enumerate(zip(chart[ancestry].tolist(),h.tolist(),iu.tolist())):
        for k,(v,i) in enumerate(zip(t,u)):
            options=src_norm[c,v,i]
            orig=inn[row,k]
            if orig not in options:inn[row,k]=max(sorted(options),key=lambda j:n[j]@n[orig])
    q,ids=np.unique(h,return_inverse=True)
    silhouette=Silhouettes(p,f).score(ids.reshape(-1,3),pos[q])
    replace_geometry(m,pos[q],ids.reshape(-1,3),uv,iu,n,inn,pol[ancestry])
    newp=array_at(m,b'Vertices').reshape(-1,3)
    lookup={tuple(v):i for i,v in enumerate(pos)}
    reduced=clamp_skin(weights[first[[lookup[tuple(v)] for v in newp]]])
    for i,node in enumerate(clusters):
        use=np.flatnonzero(reduced[:,i])
        if any(c.id==b'Indexes' for c in node.elems):
            set_array(node,b'Indexes',use);set_array(node,b'Weights',reduced[use,i])
        else:assert not len(use)
    write_fbx(asset,tree,version,obj,opened,len(f),len(h),uv_check=meta,
              max_influences=int(np.count_nonzero(reduced,axis=1).max()),
              max_weight_sum_error=float(np.max(abs(reduced.sum(1)-1))),
              min_rest_silhouette_iou_7_views=float(silhouette),
              blink_texture_sha256=digest(closed) if closed else None)
    # Temporary verification witness only. The final audit reconstructs FBX
    # corner IDs and independently repeats the native-resolution chart checks.
    np.savez_compressed(folder/'witness.npz',ancestor=ancestry,patch=patch)
    print('CHARACTER',asset,len(f),len(h),meta['max_border_deviation_texels'],silhouette,flush=True)


def sheets(asset):
    import perf2_assets
    perf2_assets.output=lambda unused:staging(asset)
    from perf2_sheets import handoff
    handoff(asset)

if __name__=='__main__':
    args=sys.argv[sys.argv.index('--')+1:]
    for asset in args:
        if asset not in CHAR:raise ValueError(asset)
        build(asset)
        sheets(asset)
