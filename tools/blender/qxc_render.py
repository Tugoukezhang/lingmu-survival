"""python -B tools/blender/qxc_render.py before|after [P00 ...]. Headless, one FBX at a time."""
# // 12-13 (QX-C, pet motion): Keep the review independent of Blender preferences, the project and the source FBX.
import os
import sys
import time
import subprocess
from pathlib import Path
from math import radians

BASE = Path(__file__).resolve().parents[2]
CHECK = BASE / 'art/raw/qxc_check'
NEW = ('tin_lounge','tin_tuck','tin_pop','tin_wobble','hit_light','hit_heavy','startle',
       'idle_tense','idle_soft','idle_happy','idle_bold','idle_shy')


# // 12-13 (QX-C, pet motion): Check tasklist plus the OS process table immediately before each headless launch. 建议
def launch(version,*codes):
    import psutil
    from PIL import Image
    root=CHECK/version
    paths=[f for f in sorted(root.glob('P*.fbx')) if not codes or f.stem[:3] in codes or f.stem in codes]
    assert paths
    for f in (() if os.environ.get('QXC_PROBE') or os.environ.get('QXC_QA') else paths):
        src=BASE/'unity/Assets/Art/Characters'/f.stem/'Textures'
        for suffix in ('','_squint','_happy','_startled'):
            if suffix and version=='before':continue
            base=next(p for p in src.glob('*.*') if p.suffix in ('.jpg','.png') and 'closed' not in p.name and 'mask' not in p.name)
            if suffix:base=src/'Resources'/'PetEyes'/(base.stem+suffix+'.jpg')
            if not base.exists():continue
            with Image.open(base) as img:
                img.draft('RGB',(1024,1024))
                img.thumbnail((1024,1024))
                # // 12-13 (QX-C, pet motion): Keep temporary review tiles small on the shared work volume. 建议
                img.save(root/(f.stem+suffix+'.jpg'),quality=96,subsampling=0)
    blender=Path(os.environ['FBX_IO']).parents[3]/'blender.exe'
    env=os.environ.copy()
    for key in ('TEMP','TMP','TMPDIR','BLENDER_USER_RESOURCES','BLENDER_USER_CONFIG','BLENDER_USER_CACHE','XDG_CACHE_HOME'):
        env[key]=str(CHECK)
    with (root/'blender.log').open('a',encoding='utf8') as out:
        while True:
            mem=psutil.virtual_memory().available//1048576
            if mem>1536:
                proc=subprocess.run(['tasklist','/fi','imagename eq blender.exe','/fo','csv','/nh'],capture_output=True)
                count=sum((p.info['name'] or '').lower()=='blender.exe' for p in psutil.process_iter(['name']))
                mem=psutil.virtual_memory().available//1048576
                print('tasklist rc',proc.returncode,'OS count',count,'MiB available',mem,file=out,flush=True)
                if max(count,proc.stdout.lower().count(b'blender.exe'))<2 and mem>1536:break
            time.sleep(3)
        subprocess.run([str(blender),'-b','--factory-startup','-t','2','--disable-autoexec','--python-exit-code','1',
                        '-P',str(Path(__file__).resolve()),'--',*[str(f) for f in paths]],env=env,cwd=root,stdout=out,stderr=subprocess.STDOUT,check=True)


# // 12-13 (QX-C, pet motion): Show actual imported takes at the same scale. Front / side / top precede five phases in three-quarter view. 建议
def review(f):
    import bpy
    from mathutils import Matrix
    import json
    import runpy
    import gc
    root=f.parent
    code=f.stem[:3]
    qa=root/(f.stem+'_qa.json')
    if os.environ.get('QXC_PROBE'):
        # // 12-13 (QX-C, pet motion): Refit against imported bone matrices as well as source channels, including fractional clip ends.
        import numpy as np
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(f),use_image_search=False)
        arm=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE')
        skin=next(o for o in bpy.context.scene.objects if o.type=='MESH')
        bones=list(arm.pose.bones)
        basis=arm.matrix_world.inverted() @ skin.matrix_world
        inverse=[b.bone.matrix_local.inverted() @ basis for b in bones]
        target=basis.inverted()
        data={'names':np.array([b.name for b in bones])}
        for act in bpy.data.actions:
            key=act.name.split('|')[-1]
            if key not in ('tin_lounge','tin_pop','tin_tuck','tin_wobble','run','walk','idle'):continue
            arm.animation_data.action=act
            start,end=act.frame_range
            block=[]
            for t in np.unique(np.r_[np.arange(start,end),end]):
                bpy.context.scene.frame_set(int(t),subframe=float(t-int(t)))
                block.append(np.array([target @ b.matrix @ i for b,i in zip(bones,inverse)],dtype='f')[:,:3])
            data[key]=np.stack(block)
        np.savez_compressed(root/(f.stem+'.npz'),**data)
        print('SKIN',f.stem,flush=True)
        return
    saved=sys.argv
    sys.argv=['blender','--',str(f),str(qa),'every','ref=both']
    runpy.run_path(str(BASE/'tools/blender/pet_qa.py'),run_name='__main__')
    sys.argv=saved
    # // 12-13 (QX-C, pet motion): Recheck imported geometry without rebuilding the review images when only the measured facing changes.
    if os.environ.get('QXC_QA'):return
    sc=bpy.context.scene
    arm=next(o for o in sc.objects if o.type=='ARMATURE')
    skin=next(o for o in sc.objects if o.type=='MESH')
    acts={a.name.split('|')[-1]:a for a in bpy.data.actions}
    skin.hide_render=True
    sc.render.engine='CYCLES'
    sc.cycles.device='CPU'
    sc.cycles.samples=2
    sc.cycles.max_bounces=0
    sc.cycles.use_denoising=False
    sc.world=bpy.data.worlds.new('Studio')
    sc.world.color=(.48,.55,.57)
    sc.world.cycles.sampling_method='NONE'
    light=bpy.data.lights.new('Key','SUN')
    light.energy=1.4
    light.angle=0
    sun=bpy.data.objects.new('Key',light)
    sc.collection.objects.link(sun)
    sun.rotation_euler=(.55,-.33,-.2)
    cam=bpy.data.objects.new('Review',bpy.data.cameras.new('Review'))
    sc.collection.objects.link(cam)
    sc.camera=cam
    cam.data.type='ORTHO'
    cam.location=(0,-15,0)
    cam.rotation_euler.x=radians(90)
    sc.render.resolution_percentage=100
    sc.render.image_settings.file_format='JPEG'
    sc.render.image_settings.quality=93
    mats={}
    for suffix in ('','_squint','_happy','_startled'):
        texfile=root/(f.stem+suffix+'.jpg')
        if not texfile.exists():continue
        mat=mats[suffix]=bpy.data.materials.new('Review'+suffix)
        mat.use_nodes=True
        tex=mat.node_tree.nodes.new('ShaderNodeTexImage')
        tex.image=bpy.data.images.load(str(texfile))
        bsdf=mat.node_tree.nodes.get('Principled BSDF')
        for slot in ('Base Color','Emission Color'):mat.node_tree.links.new(tex.outputs[0],bsdf.inputs[slot])
        bsdf.inputs['Roughness'].default_value=1
        bsdf.inputs['Emission Strength'].default_value=.73
        bsdf.inputs['Specular IOR Level'].default_value=0
    skin.data.materials.clear()
    skin.data.materials.append(mats[''])
    # // 12-13 (QX-C, pet motion): Re-use the exported bowl and hinge for the five action frames only. Never show its false paws. 建议
    if 'tin_lounge' in acts:
        spec=json.loads((CHECK/'tin_fit.json').read_text())['pets'][f.stem[4:]]
        R=spec['bind_H']/spec['height_R']
        base=Matrix.Translation((-spec['centre_x'],-spec['centre_y'],0))
        offset=Matrix.Translation((spec['seat_x_R']*R,-spec['seat_forward_R']*R,spec['seat_y_R']*R))
        assets=BASE/'unity/Assets/Resources/Tins'
        species=f.stem.split('_')[1]
        bpy.ops.import_scene.fbx(filepath=str(assets/('tin_'+species+'.fbx')),use_anim=False,use_image_search=False)
        tin=mats[''].copy()
        next(n for n in tin.node_tree.nodes if n.type=='TEX_IMAGE').image=bpy.data.images.load(
            str(assets/(species+('_evolved' if 'evo' in f.stem else '')+'.png')))
        for obj in bpy.context.selected_objects:
            obj.hide_render=True
            if obj.type=='MESH':
                obj.data.materials.clear()
                obj.data.materials.append(tin)
        bowl,lid=bpy.data.objects['Bowl'],bpy.data.objects['Lid']
    upright=code in ('P04','P05')
    rows=['bind','idle','walk','run','attack','hit','happy','faint','dizzy_idle','listen','stretch','eat','sleep']
    if upright:
        rows[4:8]=['box_01','hit_to_body_01','cheer','defeat_02']
        rows.extend(['cast_a_spell','jump','laugh_01','look_around','sit','swim' if code=='P04' else 'clap'])
    if 'tin_lounge' in acts:rows.extend(NEW)
    assert set(rows)-{'bind'}==set(acts)
    if 'evo' in f.stem:rows=['bind','idle','tin_lounge','hit_light','startle','idle_happy'] if 'tin_lounge' in acts else []
    for part in range(0,len(rows),6):
        group=rows[part:part+6]
        copies=[]
        cam.data.ortho_scale=8*1.68
        sc.render.resolution_x=1536
        sc.render.resolution_y=len(group)*192
        sc.render.filepath=str(root/(f.stem+'_'+str(part//6)+'.jpg'))
        for row,name in enumerate(group):
            bind=name=='bind'
            arm.data.pose_position='REST' if bind else 'POSE'
            arm.animation_data.action=acts['idle' if bind else name]
            act=arm.animation_data.action
            first,last=act.frame_range
            peak=.2 if name.startswith('hit') else .36 if name in ('box_01','attack','happy','cheer') else .64
            suffix='_squint' if name.startswith('hit') else '_happy' if name in ('idle_happy','happy','cheer','tin_pop') else '_startled' if name=='startle' else ''
            skin.data.materials[0]=mats.get(suffix,mats[''])
            for j,u in enumerate((peak,.02,.25,.43,.67,.94)):
                frame=first+(last-first)*u
                sc.frame_set(int(frame),subframe=frame-int(frame))
                dg=bpy.context.evaluated_depsgraph_get()
                sk=skin.evaluated_get(dg)
                mesh=bpy.data.meshes.new_from_object(sk,depsgraph=dg)
                for col in ([0,1,2] if j==0 else [j+2]):
                    shot=bpy.data.objects.new('Pose',mesh)
                    sc.collection.objects.link(shot)
                    yaw=(0 if upright else 180)+(0 if col in (0,2) else -90 if col==1 else -43)
                    pitch=90 if col==2 else 12 if col>2 else 0
                    x,z=(col-3.5)*1.68,((len(group)-1)/2-row)*1.68
                    shot.matrix_world=(Matrix.Translation((x,0,z)) @ Matrix.Rotation(radians(pitch),4,'X')
                                       @ Matrix.Rotation(radians(yaw),4,'Z') @ Matrix.Translation((0,0,-.51)) @ sk.matrix_world)
                    # // 12-13 (QX-C, pet motion): The first three views expose the actual limbs. Open-seat fit uses no depth squash or shrinking. 建议
                    if name.startswith('tin_') and col>=3:
                        stage=(Matrix.Translation((x,0,z)) @ Matrix.Rotation(radians(24),4,'X')
                               @ Matrix.Rotation(radians((0,-40,0,-70,-27)[col-3]),4,'Z') @ Matrix.Translation((0,0,-.52)))
                        shot.matrix_world=stage @ offset @ Matrix.Rotation(radians(0 if upright else 180),4,'Z') @ base @ sk.matrix_world
                        for obj in (bowl,lid):
                            prop=bpy.data.objects.new('Rim check',obj.data.copy())
                            sc.collection.objects.link(prop)
                            prop.matrix_world=stage @ Matrix.Scale(R,4) @ obj.matrix_world
                            if obj==lid:prop.matrix_world=prop.matrix_world @ Matrix.Rotation(radians(-78),4,'X')
                            copies.append(prop)
                    copies.append(shot)
        bpy.ops.render.render(write_still=True)
        print('SHEET',f.stem,part,group,flush=True)
        meshes={o.data for o in copies}
        for o in copies:bpy.data.objects.remove(o,do_unlink=True)
        for m in meshes:bpy.data.meshes.remove(m)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    gc.collect()


if __name__=='__main__':
    if '--' in sys.argv:
        for path in sys.argv[sys.argv.index('--')+1:]:review(Path(path))
    else:launch(*sys.argv[1:])
