"""Re-open the P13b package and verify the FBX, Unity links, UVs, weights, placement and probe arithmetic."""
import json
from pathlib import Path
import re
import struct
import sys

import bpy
import numpy as np

sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from perf2_assets import (ART,BUDGET,CHAR,CHESTS,PROPS,ROOT,child,digest,document,named,output,source,texture)
from perf2_build import border_signature,clamp_skin,face_patch,layers_unchanged,skin
from perf_collapse import edge_tables
from perf_decimate import geometry
from perf_collapse import face_vectors

TEXTURE_NOTES = {
    "A01_noticeboard":"纸片轮廓、钉头和云纹清楚；木板与瓦片下缘已有固定暗色，四视图未见明显投影断线。",
    "A02_inn":"窗框和招牌图案清楚；檐底、梁下和窗箱已有固定暗色。侧面二楼梁间露底，原件也可见。",
    "A03_lighthouse":"玻璃上有固定的方块高光，塔身红带可见斑驳边；四视图未见明确的投影错缝。",
    "A04_fishing_rod":"卷线器、绑带及浮漂边界清楚；细钓线在侧面重叠，未见明显涂抹或投影接缝。",
    "A05_drift_bottle":"瓶腹的纸卷大面积发糊，瓶底有浅色横带，背面有淡线。可优先增强纸卷，保留瓶身的磨砂效果。",
    "A06_mailbox":"投信槽与摇旗清楚；红漆边和木纹有固定明暗，四面未见明显投影断线。",
    "A07_camp_flag":"正面叶纹清楚；浅色背面有淡淡的不规则轮廓，疑似投影残痕，近景可复核。",
    "A08_food_plate":"鱼背远侧有较深、成片的褐色，局部纹理发糊；配菜轮廓和盘边完整，近景可增强鱼身。",
}


def world_static(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path),use_anim=False,use_image_search=False)
    mesh,=[o for o in bpy.context.scene.objects if o.type=="MESH"]
    mw=np.asarray(mesh.matrix_world)
    xyz=np.empty(len(mesh.data.vertices)*3,np.float32)
    mesh.data.vertices.foreach_get("co",xyz)
    xyz=xyz.reshape(-1,3) @ mw[:3,:3].T+mw[:3,3]
    return mw,xyz


def verify(asset,lamp):
    folder=output(asset)
    src,target=source(asset),folder/(asset+".fbx")
    manifest=folder/"numbers.json"
    d=json.loads(manifest.read_text(encoding="utf8"))
    assert d["source_sha256"]==digest(src) and d["candidate_sha256"]==digest(target)
    old,v0,oo,m0=document(src)
    new,v1,no,m1=document(target)
    assert v0==v1 and layers_unchanged((old,new))==d["unchanged_fbx_contract_sha256"]
    p,f,uv,ui,_,_,_=geometry(m0)
    q,h,uv2,ui2,normals,ni,_=geometry(m1)
    assert (len(f),len(h),BUDGET[asset])==(d["before"],d["after"],d["target"])
    png=(folder/"check.png").read_bytes()
    assert png[:8]==b"\x89PNG\r\n\x1a\n" and min(struct.unpack(">II",png[16:24]))>380
    assert png[-8:-4]==b"IEND"
    numbers=d["review"]
    assert numbers["imported_after"]==len(h) and numbers["imported_before"]==len(f)
    report={"texture_sha256":digest(texture(asset))}
    media=[c for o in no if o.id in (b"Video",b"Texture") for c in o.elems]
    rel=Path("Textures")/texture(asset).name
    atlas=folder/rel if asset in PROPS else texture(asset)
    assert {Path(c.props[0].decode()) for c in media if c.id==b"RelativeFilename"}=={rel}
    assert {Path(c.props[0].decode()) for c in media if c.id in (b"FileName",b"Filename")}=={atlas}
    if asset in PROPS:
        transform=np.array(d["source_to_candidate_local"])
        aligned=q @ transform[:3,:3] - transform[:3,3] @ transform[:3,:3]
        from mathutils.kdtree import KDTree
        kd=KDTree(len(p))
        for i,v in enumerate(p):
            kd.insert(v,i)
        kd.balance()
        nearest=[kd.find(v) for v in aligned]
        assert max(x[2] for x in nearest)<2e-6
        src_rows=np.array([x[1] for x in nearest])
        img=folder/"Textures"/texture(asset).name
        assert digest(img)==report["texture_sha256"]
        mw,xyz=world_static(target)
        centre=(xyz.min(0)+xyz.max(0))*.5
        assert np.allclose(mw[:3,:3],lamp[:3,:3],atol=2e-6) and max(abs(centre[:2]))<2e-6 and abs(xyz[:,2].min())<2e-6
        mat,=[m for m in bpy.data.materials if m.use_nodes and any(n.type=="TEX_IMAGE" for n in m.node_tree.nodes)]
        actual,=[n.image for n in mat.node_tree.nodes if n.type=="TEX_IMAGE"]
        assert Path(bpy.path.abspath(actual.filepath)).resolve()==img.resolve() and tuple(actual.size)==(4096,4096)
        # Independently identified on the four source bearings: -Y faces for
        # the portal/leaf/note; the rod's reel handle identifies the +X side.
        front=[1.,0.,0.] if asset=="A04_fishing_rod" else [0.,-1.,0.]
        assert np.allclose(transform[:3,:3]@front,[0,1,0],atol=1e-7)
        report.update(texture_review=TEXTURE_NOTES[asset], unity_front="+Z",
                      base_centre_blender_world=[float(centre[0]),float(centre[1]),float(xyz[:,2].min())],
                      scale_against_C14=np.linalg.svd(mw[:3,:3],compute_uv=False).round(7).tolist())
        fn=face_vectors(q,h)
        fn/=np.maximum(1e-16,np.linalg.norm(fn,axis=1,keepdims=True))
        agreement=np.einsum("ij,ikj->ik",fn,normals[ni])
        report["all_three_split_normals_strongly_opposed_faces"]=np.flatnonzero(agreement.max(1)<-.55).tolist()
        if report["all_three_split_normals_strongly_opposed_faces"]:
            report["split_normals_note"]="客栈后墙下部有一片折回的三角形，其三个邻面均朝相反方向，绕序连续。保留原平滑法线，单独反转此面会打断相邻面的绕序。"
        cleanup,mesh=d["mesh_after_cleanup"],d["mesh_exported"]
        report["mesh_review"]=(f"成品有 {mesh['open_edges']} 条开边、{mesh['edges_with_3plus_faces']} 条三面以上共边、"
                               f"{mesh['inconsistent_winding_edges']} 条相邻面绕序冲突。清理后有 "
                               f"{len(cleanup['separated_shells_over_0p1pct'])} 个分离小件的间隙超过模型跨度的 0.1%，"
                               f"{len(cleanup['fully_occluded_shells'])} 个连通块的全部面心在 28 个方向均受遮挡。"
                               "连通块编号、中心与间隙见 mesh_after_cleanup。")
        assert len(numbers["views"])==4 and d["mesh_exported"]["inconsistent_winding_edges"]==0
    else:
        pos,first,inv=np.unique(p,axis=0,return_index=True,return_inverse=True)
        source_ids={tuple(v):i for i,v in enumerate(pos)}
        index=np.array([source_ids[tuple(v)] for v in q])
        src_rows=first[index]
    uv_index={tuple(v):i for i,v in enumerate(uv)}
    uv_out=np.array([uv_index[tuple(v)] for v in uv2])[ui2]
    if asset in PROPS:
        assert np.isin(src_rows[h]*len(uv)+uv_out,f*len(uv)+ui).all()
    else:
        fs,hs=inv[f],index[h]
        assert np.isin(hs*len(uv)+uv_out,fs*len(uv)+ui).all()
        assert np.array_equal(border_signature(fs,ui),border_signature(hs,uv_out))
        edges,_,seam,_=edge_tables(fs,ui)
        pins=len(np.unique(edges[seam]))
        floor=len(f)-2*(len(np.unique(fs))-pins)
        report.update(exact_uv_boundary_vertices=pins, triangle_floor_with_these_boundary_vertices=floor)
        if asset in CHAR:
            oldc,sw=skin(oo,len(p))
            newc,tw=skin(no,len(q))
            assert [named(x) for x in oldc]==[named(x) for x in newc]
            assert np.allclose(tw,clamp_skin(sw[src_rows]),atol=1e-14,rtol=0)
            assert (tw>0).sum(1).max()<=4 and np.max(abs(tw.sum(1)-1))<1e-12
            tiles=15 if texture(asset,True) else 12
            assert len(numbers["views"])==tiles and len(numbers["sampled_frames"])==3
            assert all(len(set(x))==3 for x in numbers["sampled_frames"].values())
            assert numbers["uv_face_centres_matched"]==numbers["uv_face_centres_total"]
            assert numbers["uv_motion_above_2p5pct_faces"]==0
            patch=face_patch(asset,p,f,uv[ui])
            source_tri=np.concatenate((fs,ui),axis=1)
            dst_tri={tuple(t) for t in np.concatenate((hs,uv_out),axis=1).tolist()}
            assert all(tuple(t) in dst_tri for t in source_tri[patch].tolist())
            assert len(d["takes"])==len([o for o in no if o.id==b"AnimationStack"])
            meta=src.with_suffix(".fbx.meta").read_text(encoding="utf8")
            meta_takes={json.loads(s) if s.startswith('"') else s for s in re.findall(r"^      takeName: (.+)$",meta,re.M)}
            report.update(blink_texture_sha256=digest(texture(asset,True)) if texture(asset,True) else None,
                          checked_face_mouth_triangles=int(patch.sum()),
                          meta_takes_missing_in_installed_fbx=sorted(meta_takes-set(d["takes"])))
            s0,s1=numbers["source_stretch"]["max"],numbers["candidate_stretch"]["max"]
            report["motion_review"]=f"九个采样姿势的最大边长倍率：原件 {s0:g}，候选 {s1:g}。"
            if asset=="A01_player_rig":
                report["motion_review"]+="旧玩家自带局部大幅拉伸。正式场景进场后换为 H01。"
            if texture(asset,True):
                report["blink_review"]="原闭眼图与候选使用同一贴图；双侧眼口保护区的三角形、位置、UV 和权重均已核对。"
        else:
            assert len(numbers["views"])==3 and b"chest_state_rows" in png
    d["verification"]=report
    d["decision"]="重做低模" if asset in CHESTS else "保留"
    manifest.write_text(json.dumps(d,ensure_ascii=False,indent=2),encoding="utf8")
    print("VERIFIED",asset,len(f),len(h),flush=True)
    return d


def main():
    lamp,_=world_static(ART/"Props/C14_lamp/C14_lamp.fbx")
    rows={asset:verify(asset,lamp) for asset in CHAR+CHESTS+PROPS}
    probe=Path("D:/ClaudeTools/unity/perf_probe_expedition.md")
    text=probe.read_text(encoding="utf8")
    peak=int(re.search(r"峰值 ([\d,]+)（种子 5",text).group(1).replace(",",""))
    names={"C08_chest":"tripo_node_15498e67","P00_fox":"tripo_node_368a9987","P03_acorn":"P03_acorn",
           "H01_hero":"tripo_node_d1041f09","P06_shadecat":"tripo_node_52e591cd","P04_shark":"tripo_node_5a2658cb"}
    old=new=kept=0
    instances={}
    for asset,mesh in names.items():
        amt,n=re.search(r"\| "+mesh+r" ×([\d,]+) \| (\d+) \|",text).groups()
        amt,n=int(amt.replace(",","")),int(n)
        d=rows[asset]
        assert amt==d["before"]
        instances[asset]=n
        old+=n*amt
        new+=n*d["after"]
        kept+=n*(amt if asset in CHESTS else d["after"])
    result=dict(source=probe.as_posix(),source_sha256=digest(probe),seed=5,cell=[34,16],yaw=90,
                original_peak=peak,unchanged_triangles=peak-old,instances=instances,all_candidates=peak-old+new,
                keep_only=peak-old+kept,measured_in_unity=False)
    rows["H01_hero"]["same_probe_view"]=result
    (output("H01_hero")/"numbers.json").write_text(json.dumps(rows["H01_hero"],ensure_ascii=False,indent=2),encoding="utf8")
    print("PROBE",result,flush=True)


if __name__=="__main__":
    main()
