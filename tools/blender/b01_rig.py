"""Build B01 from its original Tripo surface. Blender 4.2, headless, one process."""
from pathlib import Path
import io
import shutil
import subprocess
import sys

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))
import bpy
import numpy as np
from mathutils import Matrix, Vector
from b01_mesh import NAME, OUT, components, mobile_mesh, slices
from rig_v4_weights import read_weights, write_weights


def select(*objects, active=None):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = active or objects[0]


def landmarks(source):
    p, f, label = source
    torso, tail, lamp = [f[label==i] for i in range(3)]
    joints = {}

    def add(name, head, end, parent):
        joints[name] = (np.array(head),np.array(end),parent)

    def horizontal(z):
        contours = slices(p,torso,2,z)
        q = max(contours,key=len)
        # Left and right slices through the central body exclude both wings and
        # the tower. Extreme front/back points of the body supply its depth.
        central = q[(abs(q[:,0])<.064)&(q[:,1]<.192)]
        return np.array([(q[:,0].min()+q[:,0].max())/2,np.mean(np.quantile(central[:,1],[.035,.965])),z])

    paws = sorted(slices(p,torso,2,.024),key=len,reverse=True)[:2]
    assert len(paws)==2 and all(np.ptp(q[:,0])>.09 for q in paws)
    soles = [(q.min(0)+q.max(0))/2 for q in paws]
    origin = np.mean(soles,axis=0)
    origin[2] = 0
    spine = [horizontal(z) for z in (.198,.285,.369,.447,.536,.597,.775)]
    add("Root",origin,origin+[0,0,.095],None)
    chain = ("Hips","Spine1","Spine2","Chest","Neck","Head")
    for i,name in enumerate(chain):
        add(name,spine[i],spine[i+1],chain[i-1] if i else "Root")

    for side,sign in (("L",-1),("R",1)):
        # Ear tips and mid-joints come from the two isolated ear contours.
        ear = []
        for z in (.846,.915,.985):
            q = max((q for q in slices(p,torso,2,z) if sign*q[:,0].mean()>.09),key=len)
            ear.append((q.min(0)+q.max(0))/2)
        tip = p[np.unique(torso)]
        tip = tip[(sign*tip[:,0]>.13)&(tip[:,2]>.983)]
        ear[-1] = tip[tip[:,2].argmax()]
        add("Ear1."+side,*ear[:2],"Head")
        add("Ear2."+side,*ear[1:],"Ear1."+side)

        def wing_section(dist):
            candidates = [q for q in slices(p,torso,0,sign*dist)
                          if q[:,2].min()>.29 and q[:,2].max()<.61
                          and q[:,1].max()<.035 and np.ptp(q[:,2])>.13]
            return max(candidates,key=lambda q: np.ptp(q[:,2])) if candidates else None

        # Search inward to the first cross-section where the wing separates
        # from the flank. The pivot sits inside the attachment, not at the tip
        # of an overlapping feather.
        start = next(float(x) for x in np.arange(.122,.206,.0025) if wing_section(x) is not None)
        wing = []
        max_x = (sign*p[np.unique(torso),0]).max()
        for fraction in (0,.43,.72):
            q = wing_section(start+(max_x-start)*fraction)
            h = np.quantile(q[:,2],[.02,.98])
            z = h[0]+.69*(h[1]-h[0])
            band = q[np.argsort(abs(q[:,2]-z))[:max(8,len(q)//6)]]
            wing.append(np.array([q[0,0],(band[:,1].min()+band[:,1].max())/2,z]))
        wing[0][0] -= sign*.017
        outer = p[(sign*p[:,0]>max_x-.009)&(p[:,2]<.61)]
        wing.append(outer.mean(0))
        names = [s+"."+side for s in ("WingShoulder","WingForearm","WingTip")]
        for i,name in enumerate(names):
            add(name,wing[i],wing[i+1],names[i-1] if i else "Chest")

        sole = next(q for q in soles if sign*q[0]>0)
        # Track the correct, slightly asymmetrical paw at ankle, knee and toes.
        leg = []
        for z in (.221,.139,.056):
            slab = slices(p,torso,2,z)
            if z>.19:
                q = np.concatenate(slab)
                local = q[(abs(q[:,0]-sole[0])<.058)&(q[:,1]<.102)&(q[:,1]>-.115)]
            elif z>.1:
                eligible = [q for q in slab if np.sign(q[:,0].mean())==sign
                            and np.ptp(q[:,0])>.048 and q[:,1].max()>.015]
                local = min(eligible,key=lambda q: abs(q[:,0].mean()-sole[0]))
            else:
                local = max([q for q in slab if np.sign(q[:,0].mean())==sign],key=len)
            pos=(np.quantile(local,.08,axis=0)+np.quantile(local,.92,axis=0))/2
            if z>.19:
                pos[0] = sole[0]*.8
            leg.append(pos)
        toes = next(q for q in paws if sign*q[:,0].mean()>0)
        leg.append(toes[np.argsort(toes[:,1])[-max(3,len(toes)//12):]].mean(0))
        names = [s+"."+side for s in ("Thigh","Shin","Paw")]
        for i,name in enumerate(names):
            add(name,leg[i],leg[i+1],names[i-1] if i else "Hips")

    # Follow the cloud from the sacrum around its U-shaped curl. The outboard
    # return crosses the same X planes as the root, so sample it in Y instead.
    curl = []
    for axis,at,back in ((0,.003,False),(0,-.13,True),(0,-.266,True),
                         (1,-.089,False),(1,.009,False),(1,.115,False)):
        q = max(slices(p,tail,axis,at),key=len)
        if back:
            q = q[q[:,1]<-.095]
        if axis==1:
            q = q[q[:,0]<-.23]
        curl.append((np.quantile(q,.10,axis=0)+np.quantile(q,.90,axis=0))/2)
    for i in range(5):
        add("Tail"+str(i+1),curl[i],curl[i+1],"Tail"+str(i) if i else "Hips")
    tower = p[np.unique(lamp)]
    root = tower[tower[:,2]>=np.quantile(tower[:,2],.99)].mean(0)
    base = tower[tower[:,2]<=np.quantile(tower[:,2],.035)].mean(0)
    add("Lantern",root,base,"Chest")
    for n,(a,b,_) in joints.items():
        print("BONE",n,a.round(4),b.round(4))
    return joints


def armature(joints):
    data = bpy.data.armatures.new("Armature")
    arm = bpy.data.objects.new("Armature",data)
    bpy.context.scene.collection.objects.link(arm)
    select(arm)
    bpy.ops.object.mode_set(mode="EDIT")
    for name,(a,b,parent) in joints.items():
        bone = data.edit_bones.new(name)
        bone.head, bone.tail = a,b
        if parent:
            bone.parent = data.edit_bones[parent]
            bone.use_connect = (bone.parent.tail-bone.head).length < 1e-6
        bone.use_deform = name!="Root"
        axis = (bone.tail-bone.head).normalized()
        bone.align_roll(Vector((1,0,0)) if abs(axis.x)<.9 else Vector((0,1,0)))
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


def proxy_heat(body, arm, source, category, bone_names, zone):
    points,faces,labels = source
    selected = faces[labels==zone]
    used, ix = np.unique(selected.ravel(),return_inverse=True)
    me = bpy.data.meshes.new("Voxel heat surface")
    me.from_pydata(points[used].tolist(),[],ix.reshape(-1,3).tolist())
    me.update()
    proxy = bpy.data.objects.new("Voxel heat surface",me)
    bpy.context.scene.collection.objects.link(proxy)
    select(proxy)
    proxy.data.remesh_voxel_size = .011
    bpy.ops.object.voxel_remesh()
    select(proxy,arm,active=arm)
    for b in arm.data.bones:
        b.use_deform = b.name in bone_names
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    names = [b.name for b in arm.data.bones]
    w = read_weights(proxy,names)
    if np.mean(w.sum(1)>.9)<.95 or not all(w[:,names.index(n)].max()>.002 for n in bone_names):
        raise ValueError("Incomplete bone heat on the B01 voxel proxy")
    # Blender omits small heat influences and leaves a few isolated voxels
    # empty. Normalize the field before interpolating it onto the painted mesh.
    from mathutils.kdtree import KDTree
    mass=w.sum(1)
    valid=np.flatnonzero(mass>1e-8)
    tree=KDTree(len(valid))
    for i in valid:
        tree.insert(proxy.data.vertices[int(i)].co,int(i))
    tree.balance()
    for i in np.flatnonzero(mass<=1e-8):
        _,donor,_=tree.find(proxy.data.vertices[int(i)].co)
        w[i]=w[donor]
    w/=w.sum(1)[:,None]
    write_weights(proxy,names,w)
    transfer = body.modifiers.new("Proxy bone heat","DATA_TRANSFER")
    transfer.object = proxy
    transfer.use_vert_data = True
    transfer.data_types_verts = {"VGROUP_WEIGHTS"}
    transfer.vert_mapping = "POLYINTERP_NEAREST"
    transfer.layers_vgroup_select_src = "ALL"
    transfer.layers_vgroup_select_dst = "NAME"
    select(body)
    bpy.ops.object.datalayout_transfer(modifier=transfer.name)
    bpy.ops.object.modifier_apply(modifier=transfer.name)
    weights = read_weights(body,names)
    rows = category==zone
    print("PROXY",zone,"Blender bone heat",len(proxy.data.vertices),"transferred",np.mean(weights[rows].sum(1)>.98),flush=True)
    assert np.allclose(weights[rows].sum(1),1,atol=.0001,rtol=0)
    bpy.data.objects.remove(proxy,do_unlink=True)
    body.vertex_groups.clear()
    return weights


def ease(v,a,b):
    t = np.clip((v-a)/(b-a),0,1)
    return t*t*(3-2*t)


def skin(body,arm,p,f,category,source,joints):
    names=[b.name for b in arm.data.bones]
    tail_names=["Tail"+str(i) for i in range(1,6)]
    torso_names=[n for n in names if n not in ["Root","Lantern",*tail_names]]
    main=proxy_heat(body,arm,source,category,torso_names,0)
    tail=proxy_heat(body,arm,source,category,tail_names,1)
    for b in arm.data.bones:
        b.use_deform=b.name!="Root"
    edges=np.unique(np.sort(np.concatenate((f[:,[0,1]],f[:,[1,2]],f[:,[2,0]])),axis=1),axis=0)
    a,b=edges.T

    transferred = main.copy()
    x,y,z=p.T
    # Restrict heat donors to the measured anatomical chain. Flank and
    # feather surfaces are close in 3-D but separate in the outer sections.
    # Use broad overlapping joint bands so sub-millimetre fur edges agree.
    main=np.zeros_like(transferred)
    axial=["Hips","Spine1","Spine2","Chest","Neck","Head"]
    gates=np.column_stack([ease(z,joints[n][0][2]-width,joints[n][0][2]+width)
                           for n,width in zip(axial[1:],(.077,.082,.080,.061,.060))])
    axial_w=np.column_stack((1-gates[:,0],gates[:,:-1]-gates[:,1:],gates[:,-1]))
    axial_w=np.maximum(axial_w,0)
    def distribute(chain,field):
        col=[names.index(n) for n in chain]
        field=field*(1+.75*transferred[:,col])
        return col,field/np.maximum(field.sum(1)[:,None],1e-12)
    cols,axial_w=distribute(axial,axial_w)
    main[:,cols]=axial_w
    mid=joints["Root"][0][0]
    for side,sign in (("L",-1),("R",1)):
        leg=[n+"."+side for n in ("Thigh","Shin","Paw")]
        knee=joints[leg[1]][0][2];ankle=joints[leg[2]][0][2]
        low=1-ease(z,ankle-.038,ankle+.048)
        shin=1-ease(z,knee-.060,knee+.062)
        cols,field=distribute(leg,np.column_stack((1-shin,shin*(1-low),shin*low)))
        lateral=ease(sign*(x-mid),.000,.072)
        foot=1-ease(z,.054,.100)
        joint=(1-ease(z,.147,.297))*((1-foot)*lateral+foot*(sign*(x-mid)>0))
        main*=1-joint[:,None]
        main[:,cols]+=joint[:,None]*field
        ear=["Ear1."+side,"Ear2."+side]
        tip=ease(z,joints[ear[1]][0][2]-.050,joints[ear[1]][0][2]+.050)
        cols,field=distribute(ear,np.column_stack((1-tip,tip)))
        joint=ease(z,.790,.868)*ease(sign*x,.07,.148)
        main*=1-joint[:,None]
        main[:,cols]+=joint[:,None]*field
    for side,sign in (("L",-1),("R",1)):
        chain=[k+"."+side for k in ("WingShoulder","WingForearm","WingTip")]
        root,elbow,wrist=[abs(joints[k][0][0]) for k in chain]
        dist=sign*x
        # On a section just outside the joint the wing is an isolated contour.
        eligible=(dist>root+.025)&(category==0)&(z>.295)&(z<.605)&(y<.035)&(y>-.137)
        inclusion=components(len(p),edges[eligible[a]&eligible[b]].tolist())
        wing=next(g for g in inclusion if np.any(dist[g]>.60) and len(g)>20)
        isolated=np.zeros(len(p),bool); isolated[wing]=True
        lateral=ease(dist,root+.028,root+.076)
        socket=(ease(z,.277,.361)*(1-ease(z,.55,.605))*
                ease(y,-.163,-.093)*(1-ease(y,.013,.095)))
        mix=ease(dist,root-.064,root+.059)*((1-lateral)*socket+lateral*isolated)
        mix*=category==0
        trans1=ease(dist,elbow-.084,elbow+.08)
        trans2=ease(dist,wrist-.075,wrist+.072)
        target=np.column_stack((1-trans1,trans1*(1-trans2),trans2))
        cols=[names.index(n) for n in chain]
        heat=transferred[:,cols]
        total=heat.sum(1)[:,None]
        target=(target+.25*heat)/(1+.25*total)
        main *= (1-mix[:,None])
        main[:,cols] += mix[:,None]*target
    # On the voluminous tail, the heat field follows the separate cloud even
    # when it touches a paw. Keep its root attached to the hips.
    w=main.copy()
    ids=np.flatnonzero(category==1)
    tail=tail[ids]
    tail/=np.maximum(1e-14,tail.sum(1)[:,None])
    anchor=.82*ease(p[ids,0],-.115,.012)*ease(-p[ids,1],.082,.155)
    w[ids]=tail*(1-anchor[:,None])
    w[ids,names.index("Hips")]+=anchor
    for zone,bone in ((2,"Lantern"),(3,"Chest")):
        w[category==zone]=0
        w[category==zone,names.index(bone)]=1
    # Give coincident samples on the two decorative tail surfaces identical
    # values while keeping body/lantern contact vertices strictly separate.
    _,same=np.unique(np.column_stack((category,p)),axis=0,return_inverse=True)
    summed=np.zeros((same.max()+1,len(names))); np.add.at(summed,same,w)
    w=(summed/np.bincount(same)[:,None])[same]
    # Subtract the fifth influence before pruning. This preserves continuity at
    # support changes without the hard 2% cutoff on tiny feather and lamp edges.
    cut=np.partition(w,-5,axis=1)[:,-5,None]
    kept=np.maximum(0,w-cut)
    empty=kept.sum(1)<1e-10
    kept[empty,w[empty].argmax(1)]=1
    kept/=kept.sum(1)[:,None]
    assert np.max((kept>0).sum(1))<=4
    assert np.all(kept[category==2,names.index("Lantern")]==1)
    assert not kept[category!=2,names.index("Lantern")].any()
    write_weights(body,names,kept)
    body.parent=arm
    body.modifiers.new("Skeleton","ARMATURE").object=arm


def build(mode):
    from b01_clips import animate
    obj,img,p,f,category,src=mobile_mesh(mode)
    joints=landmarks(src)
    arm=armature(joints)
    skin(obj,arm,p,f,category,src,joints)
    animate(arm,obj,category)
    refine(arm,obj,p,f,category)
    arm.animation_data.action=None
    for pb in arm.pose.bones:
        pb.matrix_basis=Matrix.Identity(4)
    bpy.context.view_layer.update()
    folder=OUT/"Textures"
    folder.mkdir(parents=True,exist_ok=True)
    texture=folder/(NAME+".jpg")
    shutil.copyfile(bpy.path.abspath(img.filepath),texture)
    img.filepath=str(texture)
    img.name=texture.stem
    obj.active_material.name="B01_fog_guardian"
    select(obj,arm,active=arm)
    path=OUT/(NAME+".fbx")
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={"MESH","ARMATURE"},
            axis_forward="-Z",axis_up="Y",apply_scale_options="FBX_SCALE_ALL",add_leaf_bones=False,
            path_mode="RELATIVE",embed_textures=False,bake_anim=True,bake_anim_use_nla_strips=False,
            bake_anim_use_all_actions=True,bake_anim_force_startend_keying=True,bake_anim_step=1,
            bake_anim_simplify_factor=0,mesh_smooth_type="FACE",use_custom_props=True)
    portable_takes(path)
    return path


def refine(arm,body,p,f,region):
    from rig_v4_weights import sample_transforms, mobile_weights
    # Keep the lantern and its adjacent chest vertex distinct, even where the
    # source used one position for both sheets. Weld seams *within* each region.
    keys,inverse=np.unique(np.column_stack((region,p)),axis=0,return_inverse=True)
    names=[b.name for b in arm.data.bones]
    w=read_weights(body,names)
    sums=np.zeros((len(keys),len(names)));np.add.at(sums,inverse,w)
    w=sums/np.bincount(inverse)[:,None]
    tri=inverse[f]
    edges=np.unique(np.sort(np.concatenate((tri[:,[0,1]],tri[:,[1,2]],tri[:,[2,0]])),axis=1),axis=0)
    a,b=edges.T
    k=1/np.maximum(.001,np.linalg.norm(keys[a,1:]-keys[b,1:],axis=1))
    degree=np.bincount(a,k,len(keys))+np.bincount(b,k,len(keys))
    for _ in range(5):
        flux=k[:,None]*(w[b]-w[a])
        change=np.zeros_like(w);np.add.at(change,a,flux);np.add.at(change,b,-flux)
        w+=.40*change/degree[:,None]
    w=mobile_weights(w)
    sampled=sample_transforms(arm,names,42)
    identity=np.tile(np.eye(4,dtype=np.float32)[:3],(1,len(names),1,1))
    poses=np.concatenate((identity,sampled))
    buf=io.BytesIO()
    np.savez(buf,points=keys[:,1:],graph=edges,weights=w,poses=poses,both=True)
    run=subprocess.run(["python","-B",str(HERE/"b01_weights.py")],input=buf.getvalue(),
                       stdout=subprocess.PIPE,check=True)
    new=np.load(io.BytesIO(run.stdout),allow_pickle=False)[inverse]
    assert np.all(new[region==2,names.index("Lantern")]==1)
    assert not new[region!=2,names.index("Lantern")].any()
    write_weights(body,names,new)
    print("v4 pose-constrained skin",len(poses),"poses",flush=True)


def portable_takes(path):
    from anim_v4_fbx import AnimationFile, child
    from b01_clips import CLIPS
    from rig_v4_fbx import encode_element
    from io_scene_fbx import encode_bin
    fb=AnimationFile(path)
    clean=lambda n: n.split("|")[-1]
    assert {clean(n) for n in fb.stacks}==set(CLIPS)
    for o in fb.objects:
        if o.id in (b"AnimationStack",b"AnimationLayer"):
            name,kind=o.props[1].split(b"\x00\x01",1)
            o.props[1]=clean(name.decode()).encode()+b"\x00\x01"+kind
        if o.id in (b"Video",b"Texture"):
            rel=child(o,b"RelativeFilename").props[0].replace(b"\\",b"/")
            assert rel==("Textures/"+NAME+".jpg").encode()
            for c in o.elems:
                if c.id in (b"Filename",b"FileName",b"RelativeFilename"):
                    c.props[0]=rel
    for t in fb.takes:
        if t.id==b"Take":
            key=clean(t.props[0].decode()).encode()
            t.props[0]=key
            child(t,b"FileName").props[0]=key+b".tak"
        elif t.id==b"Current" and t.props[0]:
            t.props[0]=clean(t.props[0].decode()).encode()
    with encode_bin.FBXElem.enable_multithreading_cm():
        tree=encode_element(fb.root)
    encode_bin.write(str(path),tree,fb.version)


if __name__=="__main__":
    build("exact" if "--exact" in sys.argv else "mobile")
