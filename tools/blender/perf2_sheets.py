"""Evaluate actual FBX pairs in Blender; draw unlit, textured comparisons with the v4 rasterizer."""
import io
import json
from pathlib import Path
import shutil
import subprocess
import sys

import numpy as np

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))


def read_mesh(path, asset, animated):
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=animated, use_image_search=False)
    obj, = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    mesh = obj.data
    mesh.calc_loop_triangles()
    f = np.empty(len(mesh.loop_triangles)*3, np.int32)
    loops = np.empty_like(f)
    mesh.loop_triangles.foreach_get("vertices", f)
    mesh.loop_triangles.foreach_get("loops", loops)
    uv = np.empty(len(mesh.loops)*2, np.float32)
    mesh.uv_layers.active.data.foreach_get("uv", uv)
    def world():
        dg = bpy.context.evaluated_depsgraph_get()
        ob = obj.evaluated_get(dg)
        pts = np.empty(len(ob.data.vertices)*3,np.float32)
        ob.data.vertices.foreach_get("co",pts)
        mw = np.asarray(ob.matrix_world)
        return (pts.reshape(-1,3) @ mw[:3,:3].T + mw[:3,3]).astype(np.float32)
    labels, frames = ["rest"], [0]
    if animated:
        arm, = [o for o in bpy.context.scene.objects if o.type=="ARMATURE"]
        arm.data.pose_position = "REST"
    bpy.context.view_layer.update()
    poses = [world()]
    if animated:
        arm.data.pose_position = "POSE"
        arm.animation_data_create()
        for track in arm.animation_data.nla_tracks:
            track.mute = True
        actions = {a.name.split("|")[-1].split(".")[0]:a for a in bpy.data.actions}
        wanted = ("idle", "run" if asset.startswith(("P","H")) else "walk",
                  "chop" if asset.startswith("H") else "box_01" if asset=="P04_shark" else
                  "cast_a_spell" if asset=="P05_starbear" else "attack" if "attack" in actions else "happy")
        for clip in wanted:
            act = actions[clip]
            lo,hi = map(int, act.frame_range)
            arm.animation_data.action = act
            # Choose three different poses when possible. Sampling just the
            # start/middle/end of a looping take can show the same pose twice.
            samples = np.unique(np.rint(np.linspace(lo,hi,min(17,hi-lo+1))).astype(int))
            features = []
            for frame in samples:
                bpy.context.scene.frame_set(int(frame))
                features.append([tuple(b.head)+tuple(b.tail) for b in arm.pose.bones])
            joints = np.array(features).reshape(len(samples),-1)
            chosen = [0]
            distance = np.full(len(samples),np.inf)
            for _ in range(2):
                distance = np.minimum(distance,np.linalg.norm(joints-joints[chosen[-1]],axis=1))
                distance[chosen] = -1
                chosen.append(int(np.argmax(distance)))
            if len(set(chosen)) != 3:
                raise ValueError(f"Clip {clip} has fewer than three sample frames")
            for frame in samples[sorted(chosen)]:
                bpy.context.scene.frame_set(int(frame))
                poses.append(world())
                labels.append(clip)
                frames.append(int(frame))
    return dict(poses=np.array(poses), f=f.reshape(-1,3), uv=uv.reshape(-1,2)[loops.reshape(-1,3)],
                labels=np.array(labels), frames=np.array(frames))


def handoff(asset, orientation=False, motion_only=False):
    from perf2_assets import CHAR, CHESTS, PROPS, ROOT, digest, output, source, texture
    folder = output(asset)
    config = {"asset":asset, "animated":asset in CHAR, "folder":str(folder), "orientation":orientation, "motion_only":motion_only,
              "chest":asset in CHESTS, "prop":asset in PROPS}
    src = source(asset)
    target = folder / (asset+".fbx")
    data = read_mesh(src, asset, asset in CHAR and not orientation)
    raw = {k+"0":v for k,v in data.items()}
    eye = json.loads((ROOT/"tools/eyes/eyes.json").read_text(encoding="utf8")).get(asset)
    config["eyes"] = eye
    config["front"] = ([0,1 if eye["side"]=="pos" else -1,0] if eye else
                       [1,0,0] if asset in CHESTS else [0,1,0] if asset in PROPS or asset=="A01_player_rig" else [0,-1,0])
    config["texture"] = str(texture(asset))
    closed = texture(asset,True)
    config["closed"] = str(closed) if closed else None
    if not orientation:
        numbers = json.loads((folder/"numbers.json").read_text(encoding="utf8"))
        assert numbers["source_sha256"] == digest(src) and numbers["candidate_sha256"] == digest(target)
        candidate = read_mesh(target,asset,asset in CHAR)
        if asset in PROPS:
            transform = np.array(numbers["source_to_candidate_local"])
            raw["poses0"] = raw["poses0"] @ transform[:3,:3].T + transform[:3,3]
            if digest(folder/"Textures"/texture(asset).name) != digest(texture(asset)):
                raise ValueError("Packaged texture differs")
        raw.update({k+"1":v for k,v in candidate.items()})
        config.update(before=numbers["before"], after=numbers["after"])
        assert list(data["labels"])==list(candidate["labels"]) and list(data["frames"])==list(candidate["frames"])
        if len(candidate["f"])!=numbers["after"]:
            raise ValueError(f"FBX re-import has {len(candidate['f'])} triangles (expected {numbers['after']})")
    buf = io.BytesIO()
    np.savez(buf, config=json.dumps(config), **raw)
    sub = subprocess.run([shutil.which("python") or "python","-B",str(Path(__file__).resolve()),"--draw"],
                         input=buf.getvalue(),stdout=subprocess.PIPE,check=True)
    if orientation:
        # Diagnostic sheet stays in memory and goes to the caller's terminal.
        print("P13_IMAGE "+sub.stdout.decode("ascii"),flush=True)
    else:
        print("SHEET",asset,sub.stdout.decode("utf8"),flush=True)


def tex_array(path):
    from PIL import Image
    with Image.open(path) as im:
        im = im.convert("RGB")
        im.thumbnail((2048,2048),Image.Resampling.LANCZOS)
        return np.array(im)


def basis(front, angle, pitch):
    f = np.array(front,dtype=float)
    a,b = np.radians([angle,pitch])
    z = np.array([0.,0.,1.])
    v = (f*np.cos(a)+np.cross(z,f)*np.sin(a))*np.cos(b)+z*np.sin(b)
    right = np.cross(z,v)
    right /= np.linalg.norm(right)
    return np.stack((right,np.cross(v,right),v),axis=1)


def draw_view(p, faces, uv, tex, camera, frame, size):
    from PIL import Image
    from rig_v4_plates import draw_triangles
    centre,width = frame
    pos = (p @ camera) - centre
    pos[:,:2] = pos[:,:2]*[1.,-1.]*(size*2/width)+size
    # Pure atlas colour, no lamps or AO. Baked shadows remain visible.
    pixels = np.full((size*2,size*2,3),[247,0,251],np.uint8)
    draw_triangles(np.ascontiguousarray(pos), faces, uv, tex, np.ones(len(p)), pixels)
    mask = np.any(pixels != (247,0,251), axis=2)
    pixels[~mask] = (231,236,234)
    im = Image.fromarray(pixels).resize((size,size),Image.Resampling.LANCZOS)
    return im, mask


def framing(positions,camera):
    pp = positions @ camera
    lo,hi = pp.min(0),pp.max(0)
    return (lo+hi)*.5, max((hi-lo)[:2])*1.12


def stretch(poses,faces):
    edges = np.unique(np.sort(np.stack((faces,np.roll(faces,-1,axis=1)),axis=-1).reshape(-1,2),axis=1),axis=0)
    length = np.linalg.norm(poses[:,edges[:,1]]-poses[:,edges[:,0]],axis=2)
    span = np.ptp(poses[0],axis=0).max()
    valid = length[0] > .003*span
    # As in v4, count overstretch against both bind and idle to avoid flagging
    # a rig just for lowering its arms from a T-pose.
    base = np.maximum(length[0,valid],length[1,valid])
    ratio = length[1:,valid]/base
    return {"p99":round(float(np.percentile(ratio,99)),4),"max":round(float(ratio.max()),4),
            "fraction_over_1p5":round(float((ratio>1.5).mean()),6)}


def surface_motion(p0,f0,u0,p1,f1,u1):
    """Match UV samples to the original painted surface, resolving stacked islands in bind space."""
    from collections import defaultdict
    from scipy.spatial import cKDTree
    span = np.ptp(p0[0],axis=0).max()
    dist, indices = cKDTree(p0[0]).query(p1[0])
    if dist.max() > span*1e-4:
        raise ValueError(f"Unmatched bind point {dist.max()/span}")
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    # A texture can be reused on the body and on a moving sleeve. Match the
    # actual source chart, including original triangles with zero UV area.
    _,cp = np.unique(p0[0],axis=0,return_inverse=True)
    tex,ids = np.unique(np.concatenate((u0.reshape(-1,2),u1.reshape(-1,2))),axis=0,return_inverse=True)
    v0,v1 = np.split(ids,[f0.size])
    raw0 = cp[f0]*len(tex)+v0.reshape(f0.shape)
    raw1 = cp[indices[f1]]*len(tex)+v1.reshape(f1.shape)
    _, wedges = np.unique(np.r_[raw0.ravel(),raw1.ravel()],return_inverse=True)
    wa,wb = np.split(wedges,[f0.size])
    wa,wb = wa.reshape(f0.shape),wb.reshape(f1.shape)
    a0,b0 = wa.ravel(),np.roll(wa,-1,axis=1).ravel()
    edge = np.minimum(a0,b0)*(wedges.max()+1)+np.maximum(a0,b0)
    order = edge.argsort(kind="stable")
    linked = np.flatnonzero(np.diff(edge[order])==0)
    rows,cols = order[linked]//3,order[linked+1]//3
    graph=coo_matrix((np.ones(len(rows),np.int8),(rows,cols)),shape=(len(f0),len(f0)))
    _,chart=connected_components(graph,directed=False)
    memberships=defaultdict(set)
    for w,c in zip(wa.ravel().tolist(),np.repeat(chart,3).tolist()):
        memberships[w].add(c)
    exact={tuple(sorted(t)):i for i,t in enumerate(wa.tolist())}
    candidates=np.array([exact.get(tuple(sorted(t)),-1) for t in wb.tolist()])
    owners=[]
    for i,(a,b,c) in enumerate(wb):
        common=memberships[a]&memberships[b]&memberships[c]
        if candidates[i]>=0:
            owners.append(chart[candidates[i]])
        elif len(common)==1:
            owners.append(next(iter(common)))
        else:
            raise ValueError("Ambiguous moving UV chart")
    owners=np.array(owners)
    # Old triangles indexed in a uniform 2-D atlas grid.
    grid = defaultdict(list)
    low = np.floor(u0.min(1)*96).astype(int)
    high = np.floor(u0.max(1)*96).astype(int)
    for i,((x0,y0),(x1,y1)) in enumerate(zip(low,high)):
        for y in range(y0,y1+1):
            for x in range(x0,x1+1):
                grid[(int(chart[i]),x,y)].append(i)
    uv = u1.mean(1).astype(float)
    cells = np.column_stack((owners,np.floor(uv*96).astype(int)))
    order = np.lexsort(cells.T)
    groups = np.split(order,np.flatnonzero(np.any(np.diff(cells[order],axis=0),axis=1))+1)
    a,b,c = u0.transpose(1,0,2).astype(float)
    ab,ac = b-a,c-a
    def cross(x,y):
        return x[...,0]*y[...,1]-x[...,1]*y[...,0]
    det = cross(ab,ac)
    samples = np.full(len(f1),-1,int)
    weights = np.zeros((len(f1),3))
    unchanged = candidates>=0
    samples[unchanged]=candidates[unchanged]
    weights[unchanged]=1./3
    centres = p1[0,f1].mean(1)
    for g in groups:
        g=g[~unchanged[g]]
        if not len(g):
            continue
        cand = np.array(grid.get(tuple(cells[g[0]]),[]),dtype=int)
        cand = cand[abs(det[cand])>1e-14]
        if not len(cand):
            continue
        delta = uv[g,None,:]-a[cand]
        v = cross(delta,ac[cand])/det[cand]
        w = cross(ab[cand],delta)/det[cand]
        bary = np.stack((1-v-w,v,w),axis=-1)
        inside = np.all(bary>=-1e-5,axis=-1)
        xyz = np.einsum("gni,nij->gnj",bary,p0[0,f0[cand]])
        distance = np.linalg.norm(xyz-centres[g,None,:],axis=-1)
        distance[~inside] = np.inf
        i = distance.argmin(1)
        good = np.isfinite(distance[np.arange(len(i)),i])
        samples[g[good]] = cand[i[good]]
        weights[g[good]] = bary[np.arange(len(i))[good],i[good]]
    hit = samples >= 0
    source_pos = np.einsum("ni,fnij->fnj",weights[hit],p0[:,f0[samples[hit]]])
    delta = p1[:,f1[hit]].mean(2)-source_pos
    error = np.linalg.norm(delta,axis=2)/span
    motion = np.linalg.norm(delta-delta[:1],axis=2)/span
    peak_frame,peak_col=np.unravel_index(motion.argmax(),motion.shape)
    peak_row=int(np.flatnonzero(hit)[peak_col])
    flagged=np.flatnonzero(hit)[motion.max(0)>.025]
    pin_ids=np.unique(np.r_[indices[f1[flagged]].ravel(),f0[samples[flagged]].ravel()])
    endpoint = np.linalg.norm(p1-p0[:,indices],axis=2)/span
    return {"uv_face_centres_matched":int(hit.sum()),"uv_face_centres_total":len(hit),
            "max_retained_vertex_delta_fraction":float(endpoint.max()),
            "uv_surface_offset_p99_fraction":float(np.percentile(error,99)),
            "uv_surface_offset_max_fraction":float(error.max()),
            "uv_motion_change_p99_fraction":float(np.percentile(motion,99)),
            "uv_motion_change_max_fraction":float(motion.max()),
            "uv_motion_peak":{"sample":int(peak_frame),"triangle":peak_row,"bind_xyz":centres[peak_row].tolist()},
            "uv_motion_above_2p5pct_faces":len(flagged),"motion_pin_source_vertices":pin_ids.tolist()}


def worker():
    import base64
    from PIL import Image,ImageDraw,ImageFont
    d = np.load(io.BytesIO(sys.stdin.buffer.read()))
    cfg = json.loads(str(d["config"]))
    asset = cfg["asset"]
    if cfg["motion_only"]:
        report = Path(cfg["folder"])/"numbers.json"
        numbers=json.loads(report.read_text(encoding="utf8"))
        stats=surface_motion(d["poses0"],d["f0"],d["uv0"],d["poses1"],d["f1"],d["uv1"])
        numbers["review"].update(stats)
        report.write_text(json.dumps(numbers,ensure_ascii=False,indent=2),encoding="utf8")
        print(stats["uv_motion_above_2p5pct_faces"],round(stats["uv_motion_change_max_fraction"],4))
        return
    tex = tex_array(cfg["texture"])
    p0,f0,u0 = d["poses0"],d["f0"],d["uv0"]
    front = cfg["front"]
    if cfg["orientation"]:
        img = Image.new("RGB",(800,232),"white")
        pen = ImageDraw.Draw(img)
        for j,(label,vec) in enumerate((("+Y",(0,1,0)),("+X",(1,0,0)),("-Y",(0,-1,0)),("-X",(-1,0,0)))):
            cam = basis(vec,0,12)
            tile,_ = draw_view(p0[0],f0,u0,tex,cam,framing(p0[0],cam),198)
            img.paste(tile,(j*200,28))
            pen.text((j*200+5,5),asset+"  "+label,fill="black")
        buf=io.BytesIO()
        img.save(buf,format="JPEG",quality=78)
        sys.stdout.buffer.write(base64.b64encode(buf.getvalue()))
        return
    p1,f1,u1 = d["poses1"],d["f1"],d["uv1"]
    labels, frames = d["labels0"],d["frames0"]
    folder = Path(cfg["folder"])
    animated = cfg["animated"]
    rows = [[("正面",0,0,0),("侧面",0,90,0),("四分之三",0,36,16)]]
    if cfg["prop"]:
        rows = [[("正面",0,0,4),("侧面",0,90,4)],[("四分之三",0,36,32 if asset=="A08_food_plate" else 17),("背面",0,180,4)]]
    if animated:
        for start in (1,4,7):
            rows.append([(f"{labels[n]}   F{frames[n]}",n,32,8) for n in range(start,start+3)])
        if cfg["closed"]:
            rows.append([("睁眼 · 正面",0,0,0),("闭眼 · 正面",0,0,0),("闭眼 · 斜侧",0,30,5)])
    size = 228 if animated else 296
    margin,gap = 14,10
    pair = size*2+3
    ink = (35,56,57)
    font = lambda s:ImageFont.truetype("C:/Windows/Fonts/msyh.ttc",s)
    sheet = Image.new("RGB",(margin*2+len(rows[0])*(pair+gap)-gap,70+len(rows)*(size+46)+10),(248,249,246))
    pen = ImageDraw.Draw(sheet)
    pen.text((margin,8),asset,font=font(23),fill=ink)
    pen.text((margin,42),f"每组左为原件 {cfg['before']:,} 面，右为候选 {cfg['after']:,} 面    ·    原贴图，无光照",font=font(15),fill=ink)
    blink_tex = tex_array(cfg["closed"]) if cfg["closed"] else None
    scores = []
    for ri,row in enumerate(rows):
        for j,(label,n,angle,pitch) in enumerate(row):
            cam = basis(front,angle,pitch)
            frame = framing(np.concatenate([p0[n],p1[n]]),cam)
            atlas = tex
            if ri==4:
                eyes = np.asarray(cfg["eyes"]["eyes"])
                face_width = 1.05*max(np.ptp(p0[0,:,0]),np.ptp(p0[0,:,2]))
                eye_z = (p0[0,:,2].min()+p0[0,:,2].max())*.5 + (.5-eyes[:,1].mean()/768)*face_width
                sign = front[1]
                cx = (p0[0,:,0].min()+p0[0,:,0].max())*.5 - sign*(eyes[:,0].mean()/768-.5)*face_width
                pts = p0[0]
                near = (abs(pts[:,2]-eye_z)<.08*face_width)&(abs(pts[:,0]-cx)<.17*face_width)
                cy = sign*np.percentile(sign*pts[near,1],88) if near.any() else np.median(pts[:,1])
                frame = (np.array([cx,cy,eye_z])@cam, max(.32,(np.ptp(eyes[:,0])+3.4*eyes[:,2].max())/768)*face_width)
                atlas = tex if j==0 else blink_tex
            left,m0 = draw_view(p0[n],f0,u0,atlas,cam,frame,size)
            right,m1 = draw_view(p1[n],f1,u1,atlas,cam,frame,size)
            x,y = margin+j*(pair+gap),70+ri*(size+46)
            pen.text((x,y),label,font=font(17),fill=ink)
            pen.text((x+size+4,y+3),"候选",font=font(13),fill=(71,105,100))
            sheet.paste(left,(x,y+28))
            sheet.paste(right,(x+size+3,y+28))
            union = m0|m1
            if not union.any():
                raise ValueError(f"Empty rendered pair {label}")
            small = union.reshape(size,2,size,2).any(axis=(1,3))
            diff = abs(np.asarray(left).astype(float)-np.asarray(right))
            scores.append(dict(view=label,frame=int(frames[n]),iou=round(float((m0&m1).sum()/union.sum()),5),
                               rgb_mae_255=round(float(diff[small].mean()),3)))
    sheet.save(folder/"check.png",optimize=True)
    numbers = json.loads((folder/"numbers.json").read_text(encoding="utf8"))
    stats = dict(views=scores, imported_before=len(f0),imported_after=len(f1), unlit_atlas=True,
                 source_texture=Path(cfg["texture"]).name, texture_px=list(Image.open(cfg["texture"]).size))
    if animated:
        stats.update(surface_motion(p0,f0,u0,p1,f1,u1))
        stats.update(source_stretch=stretch(p0,f0), candidate_stretch=stretch(p1,f1),
                     sampled_frames={str(labels[i]):frames[i:i+3].tolist() for i in (1,4,7)})
    numbers["review"] = stats
    (folder/"numbers.json").write_text(json.dumps(numbers,ensure_ascii=False,indent=2), encoding="utf8")
    print(min(s["iou"] for s in scores),max(s["rgb_mae_255"] for s in scores))


def pair_chests():
    from PIL import Image, ImageDraw, ImageFont, PngImagePlugin
    root = HERE.parents[1]/"art/raw/perf2"
    states = ("C08_chest","C09_chest_open")
    images = []
    for asset in states:
        path = root/asset/"check.png"
        with Image.open(path) as im:
            if "chest_state_rows" in im.info:
                top,height = json.loads(im.info["chest_state_rows"])[asset]
                images.append(im.crop((0,top,im.width,top+height)))
            else:
                images.append(im.copy())
    width = max(im.width for im in images)
    sheet = Image.new("RGB",(width,48+sum(im.height for im in images)),(248,249,246))
    pen = ImageDraw.Draw(sheet)
    pen.text((14,7),"宝箱闭合与开启    ·    C08 / C09",fill=(35,56,57),
             font=ImageFont.truetype("C:/Windows/Fonts/msyh.ttc",23))
    rows,top = {},48
    for asset,im in zip(states,images):
        sheet.paste(im,(0,top))
        rows[asset] = (top,im.height)
        top += im.height
    meta = PngImagePlugin.PngInfo()
    meta.add_text("chest_state_rows",json.dumps(rows))
    for asset in states:
        sheet.save(root/asset/"check.png",pnginfo=meta,optimize=True)


if __name__=="__main__":
    if "--motion-pins" in sys.argv:
        data=np.load(io.BytesIO(sys.stdin.buffer.read()))
        print(json.dumps(surface_motion(*(data[k] for k in ("p0","f0","u0","p1","f1","u1")))["motion_pin_source_vertices"]))
    elif "--draw" in sys.argv:
        worker()
    elif "--chest-pair" in sys.argv:
        pair_chests()
    else:
        args = sys.argv[sys.argv.index("--")+1:]
        for asset in (args[1:] if args[0] in {"orient","motion"} else args):
            handoff(asset,args[0]=="orient",args[0]=="motion")
