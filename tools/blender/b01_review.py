"""Read back the shipped FBX, run the v4 every-frame checks and render its sheets."""
from pathlib import Path
import hashlib
import io
import runpy
import subprocess
import sys

import numpy as np

sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))


def atlas_pixels(data):
    from numba import njit
    from PIL import Image, ImageDraw, ImageFont
    @njit(cache=False)
    def draw(tris,chart):
        im=np.full((4096,4096),-1,np.int32)
        for i in range(len(tris)):
            t=tris[i]*4096
            xa,ya=t[0];xb,yb=t[1];xc,yc=t[2]
            det=(yb-yc)*(xa-xc)+(xc-xb)*(ya-yc)
            if abs(det)<1e-13:continue
            for y in range(max(0,int(np.ceil(min(ya,yb,yc)-.5))),min(4096,int(max(ya,yb,yc)+.5))):
                for x in range(max(0,int(np.ceil(min(xa,xb,xc)-.5))),min(4096,int(max(xa,xb,xc)+.5))):
                    s=((yb-yc)*(x+.5-xc)+(xc-xb)*(y+.5-yc))/det
                    u=((yc-ya)*(x+.5-xc)+(xa-xc)*(y+.5-yc))/det
                    if min(s,u,1-s-u)>=-1e-12:
                        im[y,x]=chart[i]
        return im
    original=draw(data["original"].astype(float),data["charts"])
    mobile=draw(data["mobile"].astype(float),data["inherited"])
    occupied=original>=0
    changed=(mobile!=original)&occupied
    lost=(mobile<0)&occupied
    added=(mobile>=0)&~occupied
    foreign=changed&(mobile>=0)
    print("ATLAS 4096, pixel centres: source covered",int(occupied.sum()),
          "mobile covered",int((mobile>=0).sum()),"lost",int(lost.sum()),
          "new in padding",int(added.sum()),"sampled another chart",int(foreign.sum()),flush=True)
    assert not foreign.any()
    # Show a full overview and the same high-change crop in both footprints.
    field=np.zeros(occupied.shape,np.uint8)
    field[occupied]=1;field[lost]=2;field[added]=3
    colors=np.array([(232,236,233),(86,132,139),(185,83,69),(225,165,66)],np.uint8)
    coarse=(lost|added).reshape(32,128,32,128).sum(axis=(1,3))
    by,bx=np.unravel_index(coarse.argmax(),coarse.shape)
    xx,yy=int(bx)*128,int(by)*128
    cell=334;gap=14
    sheet=Image.new("RGB",(3*cell+4*gap,cell+161),(245,243,238));pen=ImageDraw.Draw(sheet)
    fonts=Path("C:/Windows/Fonts")
    title=ImageFont.truetype(str(fonts/"msyhbd.ttc"),24)
    font=ImageFont.truetype(str(fonts/"msyh.ttc"),15)
    ink=(44,56,64)
    pen.text((gap,8),"雾林之主   /   UV 重绘校验",fill=ink,font=title)
    pen.text((gap,48),f"4096 × 4096   ·   {len(np.unique(data['charts'])):,} 个原 UV 岛   ·   "
             f"采入其他岛的像素中心 {int(foreign.sum()):,} 个",fill=ink,font=font)
    crop=field[yy:yy+128,xx:xx+128]
    images=[field[::-6,::6],(occupied[yy:yy+128,xx:xx+128][::-1]).astype(np.uint8),crop[::-1]]
    for i,(arr,label) in enumerate(zip(images,("全图与取样位置","原始 UV 局部","减面后覆盖差异"))):
        x=gap+i*(cell+gap)
        pen.text((x,77),label,fill=ink,font=font)
        tile=Image.fromarray(colors[arr]).resize((cell,cell),Image.Resampling.NEAREST)
        sheet.paste(tile,(x,104))
    pen.rectangle((gap+xx/4096*cell,104+(1-(yy+128)/4096)*cell,
                   gap+(xx+128)/4096*cell,104+(1-yy/4096)*cell),outline=(35,48,54),width=2)
    for i,(color,label) in enumerate(zip(colors[1:],("保留覆盖",f"退出覆盖  {lost.sum():,} 像素",f"进入原留白  {added.sum():,} 像素"))):
        x=gap+i*(cell+gap);y=cell+123
        pen.rectangle((x,y+3,x+15,y+18),fill=tuple(color))
        pen.text((x+22,y),label,fill=ink,font=font)
    sheet.save(Path(str(data["out"]))/"uv_check.png",optimize=True)


def raw_file(path):
    from anim_v4_fbx import AnimationFile,child,SECOND
    from b01_clips import CLIPS,FPS
    from b01_mesh import SOURCE
    from io_scene_fbx import parse_fbx
    fb=AnimationFile(path)
    assert set(fb.stacks)==set(CLIPS)
    takes={t.props[0].decode():t for t in fb.takes if t.id==b"Take"}
    assert set(takes)==set(CLIPS)
    for n,t in takes.items():
        first,last=child(t,b"LocalTime").props
        assert abs((last-first)/SECOND-CLIPS[n]/FPS)<1e-7
    for o in fb.objects:
        if o.id in (b"Texture",b"Video"):
            rel=child(o,b"RelativeFilename").props[0].decode()
            assert rel=="Textures/B01_fog_guardian.jpg" and (path.parent/rel).is_file()
    def uv_set(root):
        obj,=[n for n in child(root,b"Objects").elems if n.id==b"Geometry" and n.props[2]==b"Mesh"]
        values=np.asarray(child(child(obj,b"LayerElementUV"),b"UV").props[0]).reshape(-1,2)
        return set(map(tuple,values.tolist()))
    src,version=parse_fbx.parse(str(SOURCE))
    original=uv_set(src)
    final=uv_set(fb.root)
    assert final<=original
    print("FBX raw UV doubles",len(final),"all exactly present in original",len(original),flush=True)


def verify(draw=True):
    import bpy
    from mathutils import Vector
    from mathutils.kdtree import KDTree
    from b01_mesh import NAME,OUT,source,arrays,inspect_geometry,regions
    from b01_clips import CLIPS,FPS,LOOPS,SHOTS
    from perf_native import charts
    from rig_v4_weights import read_weights
    path=OUT/(NAME+".fbx")
    raw_file(path)
    original,_,im=source()
    texture=OUT/"Textures"/(NAME+".jpg")
    assert hashlib.sha256(texture.read_bytes()).digest()==hashlib.sha256(Path(bpy.path.abspath(im.filepath)).read_bytes()).digest()
    sp,sf,suv=arrays(original.data)
    values,ids=np.unique(suv.reshape(-1,2),axis=0,return_inverse=True)
    schart=charts(sf,ids.reshape(-1,3))
    donor={}
    for vs,face_uv,c in zip(sf.tolist(),suv.tolist(),schart.tolist()):
        for v,u in zip(vs,face_uv): donor.setdefault((v,*u),set()).add(c)
    # Use the real v4 QA with reports kept in memory; only the FBX, texture and
    # the textured PNG checks belong in the package.
    old=sys.argv
    sys.argv=["blender","--",str(path),"","every","ref=both"]
    try:
        q=runpy.run_path(str(HERE/"pet_qa.py"))
    finally:
        sys.argv=old
    arm=q["arm"]; mesh,=q["meshes"]; bind=q["bind"]; scene=bpy.context.scene
    names=[b.name for b in arm.data.bones]
    w=read_weights(mesh,names)
    _,f,uv=arrays(mesh.data)
    assert len(f)<=24000 or "--exact" in old
    assert np.max(abs(w.sum(1)-1))<2e-6 and (w>0).sum(1).max()<=4
    assert abs(np.ptp(bind[:,2])-1)<2e-5 and abs(bind[:,2].min())<2e-5
    tower=w[:,names.index("Lantern")]>0
    assert tower.sum()>100 and np.all(w[tower,names.index("Lantern")]==1)
    assert bind[tower,1].mean()>.18
    inspect_geometry(bind,f)
    print("BIND height",np.ptp(bind[:,2]),"floor",bind[:,2].min(),"bones",len(names),
          "vertices",len(bind),"tris",len(f),"rigid tower",tower.sum(),"lamp isolated",np.all(tower[f].all(1)==tower[f].any(1)),
          "max influences",(w>0).sum(1).max(),"fps",scene.render.fps/scene.render.fps_base,flush=True)
    assert np.all(tower[f].all(1)==tower[f].any(1))
    assert len(names)==29 and set(q["report"]["clips"])==set(CLIPS)
    toes=sum((arm.matrix_world@arm.data.bones[n].tail_local-arm.matrix_world@arm.data.bones[n].head_local
              for n in ("Paw.L","Paw.R")),start=Vector((0,0,0)))
    assert toes.y>0 and toes.y>5*abs(toes.x)
    print("Facing from the two paw axes and the chest light: Blender +Y (pet Unity +Z convention)",flush=True)
    _,face_region=regions(bind,f)
    vertex_region=np.empty(len(bind),int);vertex_region[f.ravel()]=np.repeat(face_region,3)
    assert np.array_equal(tower,vertex_region==2)
    tree=KDTree(len(sp))
    for i,pos in enumerate(sp):tree.insert(pos.tolist(),i)
    tree.balance()
    near=[tree.find(pos.tolist()) for pos in bind]
    assert max(v[2] for v in near)<2e-6
    remap=np.array([v[1] for v in near])
    inherited=[]
    for face,t in zip(remap[f].tolist(),uv.tolist()):
        choices=set.intersection(*(donor[(v,*u)] for v,u in zip(face,t)))
        assert len(choices)==1
        inherited.append(choices.pop())
    assert len(set(inherited))==len(set(schart))
    print("3D point + UV verified for",f.size,"corners,",len(set(inherited)),"original charts",flush=True)
    if draw:
        b=io.BytesIO();np.savez(b,original=suv,charts=schart,mobile=uv,inherited=np.array(inherited),out=str(OUT))
        subprocess.run(["python","-B",__file__,"--atlas"],input=b.getvalue(),check=True)
    actions={a.name.split("|")[-1].split(".")[0]:a for a in bpy.data.actions}
    poses=[bind]*3;clips=["rest"]*3
    labels=["绑定姿势","骨架位置","胸灯与翼根局部"]
    notes=[f"{len(f):,} 个三角面  ·  {len(names)} 根骨  ·  绑定高度 1.000  ·  灯体刚性绑定"]*3
    e=q["edges"]; a,b=e.T
    lengths=np.linalg.norm(bind[a]-bind[b],axis=1)
    te=tower[a]&tower[b]
    feet=(w[:,[names.index("Paw.L"),names.index("Paw.R")]].sum(1)>.3)&(bind[:,2]<.05)
    tail=w[:,[names.index("Tail"+str(i)) for i in range(1,6)]].sum(1)>.65
    wing=w[:,[i for i,n in enumerate(names) if n.startswith("Wing")]].sum(1)>.75
    wing_edges=wing[a]|wing[b]
    head=w[:,names.index("Head")]>.6
    muzzle=head&(bind[:,1]>np.quantile(bind[head,1],.92))
    haunch=(vertex_region==0)&(bind[:,1]<-.052)&(abs(bind[:,0]-.026)<.095)&(bind[:,2]>.11)&(bind[:,2]<.225)
    endpoints={}
    for name,end in CLIPS.items():
        act=actions[name];arm.animation_data.action=act
        lo,hi=map(lambda v:int(round(v)),act.frame_range)
        assert hi-lo==end and scene.render.fps/scene.render.fps_base==FPS
        peak=(0.,0,0);peakshare=0.;lamp_strain=0.;wing_peak=0.;first=None
        low_paw=[];low_tail=[];seat=[];span=[];nose=[];max_delta=0.
        for frame in range(end+1):
            scene.frame_set(lo+frame)
            xyz=q["all_verts"]()
            if first is None:first=xyz
            max_delta=max(max_delta,np.max(np.linalg.norm(xyz-first,axis=1)))
            low_paw.append(xyz[feet,2].min());low_tail.append(xyz[tail,2].min())
            seat.append(xyz[haunch,2].min())
            span.append(np.ptp(xyz[wing,0]));nose.append(xyz[muzzle,2].mean())
            L=np.linalg.norm(xyz[a]-xyz[b],axis=1)
            ratio=L/np.maximum(lengths,1e-9)
            wing_peak=max(wing_peak,float(ratio[wing_edges].max()))
            if name=="perch":
                assert np.all(vertex_region[xyz[:,2]<-.02]==1)
            ix=int(ratio.argmax())
            if ratio[ix]>peak[0]:peak=(float(ratio[ix]),frame,ix)
            peakshare=max(peakshare,float(np.mean(ratio>1.5)))
            lamp_strain=max(lamp_strain,float(np.max(abs(L[te]-lengths[te]))))
            if frame in SHOTS[name]:
                poses.append(xyz);clips.append(name);labels.append(f"第 {frame} 帧   ·   {frame/FPS:.2f} 秒")
        seam=float(np.max(np.linalg.norm(xyz-first,axis=1)))
        if name in LOOPS:assert seam<2e-5,(name,seam)
        assert lamp_strain<2e-6 and max_delta>.006,(name,max_delta)
        flags=set(q["report"]["clips"][name]["fails"])
        if name=="perch":
            assert min(low_tail)<-.10 and max(map(abs,low_paw))<.004
            flags.discard("sinks into ground")
        if name in {"idle","calm","sit_tame"}:
            assert max(map(abs,low_paw))<.004
        assert not flags,(name,flags)
        endpoints[name]=(first,xyz)
        region=", ".join(sorted({names[j] for j in w[e[peak[2]]].argmax(1)}))
        print("MEASURE",name,"peak",peak[:2],"at",bind[e[peak[2]]].round(3).tolist(),region,
              "share",peakshare,"lamp error",lamp_strain,"seam",seam,"paw",min(low_paw),max(low_paw),
              "tail",min(low_tail),"wing span",min(span),max(span),"nose",min(nose),max(nose),
              "wing strain",wing_peak,"haunch",min(seat),max(seat),"motion",max_delta,flush=True)
        flag="逐帧最大边长比" if peak[0]<1.5 else "局部拉伸"
        caption=f"{end/FPS:g} 秒  ·  {'循环' if name in LOOPS else '单次'}  ·  {flag} {peak[0]:.2f}×  ·  {region}  ·  第 {peak[1]} 帧"
        compressed=q["report"]["clips"][name]["edges_under_0.5x_pct"]
        if compressed>=.05:caption+=f"  ·  压短至一半以下的边最多 {compressed:.2f}%"
        notes.extend([caption]*3)
    settle_diff=np.linalg.norm(endpoints["calm"][1]-endpoints["sit_tame"][0],axis=1).max()
    assert settle_diff<1e-4,settle_diff
    if draw:
        coords=[[arm.matrix_world @ b.head_local,arm.matrix_world @ b.tail_local] for b in arm.data.bones]
        buf=io.BytesIO();np.savez(buf,poses=poses,faces=f,uv=uv,texture=str(texture),out=str(OUT),
                        labels=labels,notes=notes,clips=clips,bones=np.asarray(coords),bone_names=names,
                        original=sp,source_faces=sf,source_uv=suv)
        subprocess.run(["python","-B",str(HERE/"b01_sheets.py")],input=buf.getvalue(),check=True)
    print("Calm end to tame sit start",settle_diff,flush=True)


if __name__=="__main__":
    if "--atlas" in sys.argv:
        with np.load(io.BytesIO(sys.stdin.buffer.read()),allow_pickle=False) as data:
            atlas_pixels(data)
    else:
        verify("--measure-only" not in sys.argv)
