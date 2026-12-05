"""Verify staged P13b round-two FBXs against the installed files, then publish reviewed assets."""
import io
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

import numpy as np

sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))


def audit_pixels():
    from perf2_atlascheck import border_audit,chain_floor,centre_motion,verify_render
    from perf2_character_reduce import protected_patch
    from perf2_chart_overlap import continuous_check
    d=np.load(io.BytesIO(sys.stdin.buffer.read()))
    f,ui,h,iu,c,anc,uv=[d[k] for k in ('f','ui','h','iu','c','anc','uv')]
    folder=Path(str(d['folder']))
    ph,face=protected_patch(str(d['asset']),d['pos'],f,uv[ui],str(d['open']),str(d['closed']))
    assert np.array_equal(np.flatnonzero(ph),d['protected'])
    selected=ph[anc]
    assert np.array_equal(anc[selected],np.flatnonzero(ph))
    assert np.array_equal(h[selected],f[anc[selected]]) and np.array_equal(iu[selected],ui[anc[selected]])
    border=border_audit(f,ui,h,iu,c,c[anc],uv,4096)
    foreign=continuous_check(uv[ui],c,uv[iu],anc)
    if foreign:raise ValueError((str(d['asset']),'continuous foreign UV area',foreign[:15],len(foreign)))
    stats=verify_render(str(d['asset']),uv,ui,iu,c,anc,4096,folder,border['max_border_deviation_texels'])
    poses=d['poses'].astype(float)
    matched,outside,motion=centre_motion(poses,f,uv[ui],h,uv[iu],c,anc,c.argsort(kind='stable'),
                                         np.r_[0,np.cumsum(np.bincount(c))])
    motion/=np.ptp(poses[0],axis=0).max()
    assert (matched>=0).all() and outside.max()<3.0001
    flagged=np.flatnonzero(motion>.02501)
    if len(flagged):
        raise ValueError((str(d['asset']),'UV motion outliers',flagged.tolist(),int(len(flagged))))
    stats2=dict(foreign_subtexel_overlaps=0,continuous_area_test_epsilon_texels_squared=1e-6,
                matched_face_centres_including_padding=len(h),centres_in_texture_padding=int((outside>1e-5).sum()),
                largest_centre_distance_to_own_chart_texels=float(outside.max()),
                all_centre_motion_change_max_fraction=float(motion.max()),all_centre_motion_change_p99_fraction=float(np.percentile(motion,99)))
    print(json.dumps(dict(uv=dict(**stats,**border,**face),floor=chain_floor(f,ui,c,uv,d['protected']),motion=stats2)))


def verify(asset):
    from perf2_round2 import CHAR,CHESTS,digest,document,output,put_report,source,staging,texture
    from perf2_build import clamp_skin,layers_unchanged,skin
    from perf_decimate import geometry,topology
    from perf_native import charts
    from perf2_assets import named
    folder=staging(asset)
    nr=folder/'numbers.json';d=json.loads(nr.read_text(encoding='utf8'))
    target=folder/(asset+'.fbx'); src=source(asset)
    assert d['source_sha256']==digest(src) and d['candidate_sha256']==digest(target)
    old,v0,o,m=document(src);new,v1,no,nm=document(target)
    assert v0==v1 and layers_unchanged((old,new))==d['unchanged_fbx_contract_sha256']
    p,f,uv,ui,n,ni,_=geometry(m)
    q,h,uv1,iu,n1,ni1,_=geometry(nm)
    assert (len(f),len(h))==(d['before'],d['after'])==(d['review']['imported_before'],d['review']['imported_after'])
    assert (folder/'check.png').read_bytes()[:8]==b'\x89PNG\r\n\x1a\n'
    assert digest(texture(asset))==d['source_texture_sha256']
    absolute=output(asset)/d['bake']['texture'] if asset in CHESTS else texture(asset)
    for node in no:
        if node.id in (b'Video',b'Texture'):
            for element in node.elems:
                if element.id in (b'FileName',b'Filename'):assert Path(element.props[0].decode())==absolute
                if element.id==b'RelativeFilename':assert Path(element.props[0].decode())==Path('Textures')/absolute.name
    if asset in CHAR:
        pos,first,inv=np.unique(p,axis=0,return_index=True,return_inverse=True)
        fs=inv[f]
        posmap={tuple(v):i for i,v in enumerate(pos)}
        uvmap={tuple(v):i for i,v in enumerate(uv)}
        idx=np.array([posmap[tuple(v)] for v in q])
        hs=idx[h]
        us=np.array([uvmap[tuple(v)] for v in uv1])[iu]
        with np.load(folder/'witness.npz') as witness:
            anc,protected=witness['ancestor'],witness['patch']
        chart=charts(fs,ui)
        assert np.isin(hs*len(uv)+us,fs*len(uv)+ui).all()
        assert topology(p,f)==topology(q,h)
        raw=io.BytesIO()
        blink=texture(asset,True)
        from perf2_sheets import read_mesh
        poses=read_mesh(src,asset,True)['poses'][:,first]
        np.savez(raw,f=fs,ui=ui,h=hs,iu=us,c=chart,anc=anc,uv=uv,asset=asset,folder=str(folder),
                 pos=pos,open=str(texture(asset)),closed=str(blink) if blink else '',protected=protected,poses=poses)
        audit=subprocess.run([shutil.which('python') or 'python','-B',str(Path(__file__).resolve()),'--pixels'],
                             input=raw.getvalue(),stdout=subprocess.PIPE,check=True)
        checked_atlas=json.loads(audit.stdout)
        assert checked_atlas['uv']==d['uv_check']
        stable=np.isin(anc,protected)
        assert np.array_equal(n1[ni1[stable]],n[ni[anc[stable]]])
        co,w=skin(o,len(p));cn,w1=skin(no,len(q))
        assert [named(a) for a in co]==[named(a) for a in cn]
        assert np.allclose(w1,clamp_skin(w[first[idx]]),atol=1e-14,rtol=0)
        assert np.max(abs(w1.sum(1)-1.))<1e-12 and np.count_nonzero(w1,axis=1).max()<=4
        takes=[named(a) for a in no if a.id==b'AnimationStack']
        assert takes==d['takes']==[named(a) for a in o if a.id==b'AnimationStack']
        if blink:assert digest(blink)==d['blink_texture_sha256']
        meta=src.with_suffix('.fbx.meta').read_text(encoding='utf8')
        mapped={json.loads(v) if v.startswith('"') else v for v in re.findall(r'^      takeName: (.+)$',meta,re.M)}
        assert not mapped-set(takes)
        review=d['review']
        assert len(review['views'])==(15 if blink else 12)
        assert len(review['sampled_frames'])==3 and all(len(set(frs))==3 for frs in review['sampled_frames'].values())
        assert review['uv_motion_above_2p5pct_faces']==0
        assert review['max_retained_vertex_delta_fraction']<1e-5
        assert review['candidate_stretch']['max']<=review['source_stretch']['max']+.0015
        checked=int(stable.sum())
        if blink:
            assert min(v['iou'] for v in review['views'][-3:])>.96
        d['verification']=dict(independent_fbx_readback=True,exact_protected_triangles=checked,exact_normals_on_face=True,
                               bones_rest_bind_and_take_payload_exact=True,same_source_wedges=True,
                               native_texel_chart_check=True,source_weight_error_max=float(abs(w1-w[first[idx]]).max()),
                               sampled_motion_positions=9,check_sheet_sha256=digest(folder/'check.png'),
                               uv_sheet_sha256=digest(folder/'uv_check.png'))
        d['verification'].update(checked_atlas['floor'])
        d['verification'].update(checked_atlas['motion'])
    else:
        a=json.loads((staging(CHESTS[0])/'numbers.json').read_text(encoding='utf8'))
        foot=q[q[:,2]<=.27]
        assert np.allclose(np.ptp(foot[:,:2],axis=0),a['base_width_depth'],atol=2e-6)
        assert np.allclose(np.ptp(q[:,:2],axis=0),a['footprint_width_depth'],atol=2e-6)
        centre=(foot.min(0)+foot.max(0))*.5
        assert max(abs(centre[:2]))<2e-6 and abs(q[:,2].min())<1e-6
        assert d.get('source_height_retained') and abs(np.ptp(q[:,2])-np.ptp(p[:,2]))<2e-6
        assert len(h)<=3000 and d['bake']['overlapping_uv_texels']==0
        assert d['bake']['sha256']==digest(folder/d['bake']['texture'])
        assert len(d['review']['views'])==4
        assert b'chest_state_rows' in (folder/'check.png').read_bytes()
        assert not np.array_equal(uv1,uv)
        d['verification']=dict(independent_fbx_readback=True,pair_ground_footprint_and_pivot_match=True,
                               holds_original_material_connection=True,new_atlas_imported_2048=True,
                               check_sheet_sha256=digest(folder/'check.png'))
    d['decision']='保留'
    put_report(nr,d)
    print('VERIFIED',asset,len(f),len(h),flush=True)


def peak():
    from perf2_round2 import digest,put_report,output
    def report(asset):
        staged=output(asset)/'.round2/numbers.json'
        return staged if staged.is_file() else output(asset)/'numbers.json'
    probe=Path('D:/ClaudeTools/unity/perf_probe_expedition.md')
    text=probe.read_text(encoding='utf8')
    original=int(re.search(r'峰值 ([\d,]+)（种子 5',text).group(1).replace(',',''))
    names={'C08_chest':'tripo_node_15498e67','P00_fox':'tripo_node_368a9987','P03_acorn':'P03_acorn',
           'H01_hero':'tripo_node_d1041f09','P06_shadecat':'tripo_node_52e591cd','P04_shark':'tripo_node_5a2658cb'}
    fixed=original;one=two=0;counts={}
    for asset,mesh in names.items():
        v,n=re.search(r'\| '+mesh+r' ×([\d,]+) \| (\d+) \|',text).groups()
        v,n=int(v.replace(',','')),int(n)
        row=json.loads(report(asset).read_text(encoding='utf8'))
        assert row['round']==2
        assert row['before']==v
        fixed-=v*n;one+=row['round1']*n;two+=row['after']*n;counts[asset]=n
    hero=report('H01_hero');d=json.loads(hero.read_text(encoding='utf8'))
    d['same_probe_view']=dict(source=str(probe),source_sha256=digest(probe),cell=[34,16],seed=5,yaw=90,
                              instances=counts,original_peak=original,unchanged_triangles=fixed,round1=fixed+one,
                              round2=fixed+two,newly_measured_in_unity=False)
    put_report(hero,d);print('PEAK',d['same_probe_view'],flush=True)


def publish():
    from perf2_round2 import CHAR,CHESTS,digest,output
    work=[]
    for a in CHAR+CHESTS:
        dest=output(a);folder=dest/'.round2'
        manifest=folder/'numbers.json'
        if not manifest.is_file():manifest=dest/'numbers.json'
        d=json.loads(manifest.read_text(encoding='utf8'))
        assert d['round']==2 and d['verification']['independent_fbx_readback']
        if a=='H01_hero':assert d['same_probe_view']['round2']
        files=[(Path('check.png'),d['verification']['check_sheet_sha256']),(Path(a+'.fbx'),d['candidate_sha256'])]
        if a in CHAR:files.insert(0,(Path('uv_check.png'),d['verification']['uv_sheet_sha256']))
        if a in CHESTS:files.insert(0,(Path(d['bake']['texture']),d['bake']['sha256']))
        files.append((Path('numbers.json'),digest(manifest)))
        for f,expected in files:
            available=folder/f if (folder/f).is_file() else dest/f
            assert digest(available)==expected,available
        work.append((folder,dest,files))
    for folder,dest,files in work:
        if not folder.is_dir():continue
        for relative,expected in files:
            if not (folder/relative).is_file():continue
            (dest/relative).parent.mkdir(exist_ok=True)
            (folder/relative).replace(dest/relative)
        (folder/'witness.npz').unlink(missing_ok=True)
        if (folder/'Textures').exists():(folder/'Textures').rmdir()
        folder.rmdir()
    print('PUBLISHED',len(work),flush=True)

if __name__=='__main__':
    if '--pixels' in sys.argv:audit_pixels()
    else:
        from perf2_round2 import CHAR,CHESTS
        args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else CHAR+CHESTS
        if 'publish' in args:
            peak();publish()
        else:
            import traceback
            failed=[]
            for asset in args:
                try:verify(asset)
                except Exception:
                    failed.append(asset)
                    traceback.print_exc()
            if failed:raise RuntimeError(('failed package verification',failed))
