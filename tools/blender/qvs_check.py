# // 12-13 (QV, review round 11): Inspect the packed player data only, with no editor, build or game asset writes.
"""Run in background Blender from the worktree after qvs_stones.py --bake. Output is for review only."""
import sys
from pathlib import Path
from math import pi, radians, cos, sin, atan, tan, sqrt
import re

sys.dont_write_bytecode = True
sys.path.insert(0,str(Path(__file__).resolve().parent))
from qvs_stones import ROOT, KIT, OUT, unpack, skirt, rolls, check, FAMILY


# // 12-13 (QV, review round 11): Parse serialized vertex bytes, verify exact array lengths and reject collapsed triangles. 建议
def read():
    src = KIT.read_text(encoding="utf8")
    profiles = re.findall(r'=> new short\[\] \{ ([\d,\-]+) \}',src)
    meshes = re.findall(r'=> new byte\[\] \{([\s,\d]+)\}',src)
    assert len(profiles)==len(meshes)==12
    for i,(pr,body) in enumerate(zip(profiles,meshes)):
        data = bytes(int(x) for x in body.split(',') if x.strip())
        check(i,data)
        v,f,paint = unpack(data)
        prof = [int(x)/20000 for x in pr.split(',')]
        assert len(prof)==50
        bottom,peak = prof[:2]
        rim = list(zip(prof[2::2],prof[3::2]))
        rng = rolls(7919*(i+1))
        for _ in range(49):
            next(rng)
        phase = next(rng)
        leaves,tris,colours = skirt(rim,bottom,peak,rng.__next__)
        yield v, f, paint, phase, peak, leaves, tris, colours


# // 12-13 (QV, review round 11): Measure the interpolated edge in metres on the decoded mesh, weighted by contour length. 建议
def audit(i,shape):
    pos,faces,paint,*_ = shape
    v = [Vector(p) for p in pos]
    widths = []
    vol = 0
    top = area = 0
    for ia,ib,ic in faces:
        a,b,c = v[ia],v[ib],v[ic]
        n = (b-a).cross(c-a)
        assert n.length>1.e-10,(i,ia,ib,ic)
        vol += a.dot(b.cross(c))/6
        A,B,C = [paint[j][1]/211 for j in (ia,ib,ic)]
        if (A+B+C)/3 > .5:
            area += n.length
            if n.normalized().y>.32:
                top += n.length
        if min(A,B,C)<.5<max(A,B,C):
            slope = ((b-a)*(C-A)-(c-a)*(B-A)).length/n.length
            seg = []
            for p,q,u,w in [(a,b,A,B),(b,c,B,C),(c,a,C,A)]:
                if (u<.5)!=(w<.5):
                    seg.append(p.lerp(q,(.5-u)/(w-u)))
            widths.append((1/slope,(seg[0]-seg[1]).length))
    assert vol>0 and area>0
    total = sum(l for _,l in widths)
    mid = 0
    for width,length in sorted(widths):
        mid += length
        if mid>total/2:
            break
    print('audit',i,'volume %.4f up %.3f edge median %.2f cm in band %.1f%%'%(
        vol,top/area,100*width,100*sum(l for w,l in widths if .02<=w<=.06)/total),flush=True)


def rgb(s):
    return tuple(x/12.92 if x<=.04045 else ((x+.055)/1.055)**2.4 for x in (c/255. for c in s))


# // 12-13 (QV, review round 11): Project the existing atlas onto a Blender mesh exactly as on the stone hull. No painted image is synthesized. 建议
def model(i, xyz, yaw, scale, seed, water=None):
    v,tri,paint,phase,peak,leaves,faces,colours = shapes[i]
    pos = v+leaves
    polys = tri+[tuple(j+len(v) for j in f) for f in faces]
    mesh = bpy.data.meshes.new(FAMILY[i])
    # // 12-13 (QV, review round 11): Unity +Z is Blender +Y. Reverse only the preview winding for the handedness change.
    mesh.from_pydata([(x,z,y) for x,y,z in pos],[],[f[::-1] for f in polys])
    mesh.update()
    ob = bpy.data.objects.new(mesh.name,mesh)
    scene.collection.objects.link(ob)
    x,y,z = xyz
    ob.location=(x,z,y)
    ob.rotation_euler.z = -radians(yaw)
    sx,sy,sz = scale
    ob.scale=(sx,sz,sy)
    mesh.materials.append(shader)
    uv = mesh.uv_layers.new()
    pigment = mesh.color_attributes.new(name="Moss",type='FLOAT_COLOR',domain='POINT')
    variation = mesh.color_attributes.new(name="Tint",type='FLOAT_COLOR',domain='POINT')
    h = seed*2654435761 & 0xffffffff
    h ^= h>>16
    val = 1+((h&255)/127.5-1)*.04
    hue = (((h>>8)&255)/127.5-1)*.04
    tint = rgb((255*val,255*val*(1+hue*(6*28/115)),255*val))
    fern,lichen = rgb((91,114,79)),rgb((164,178,115))
    coords = []
    for k,(a,b,c) in enumerate(pos):
        if k<len(v):
            u = phase+.42*a-.31*c+.10*b
            t,alpha = paint[k]
            col = tuple(l+(r-l)*t/255 for l,r in zip(fern,lichen))
            if water is not None:
                line = water-y
                wash = max(.002,(sy*b-line)*.52/max(.04,max(p[1] for p in v)*sy-line))
                alpha = 0
            else:
                wash = max(.12,min(.54,.19+.26*b/peak+.135*c+.08*a))
        else:
            u,wash = a+.37*c,b
            alpha = 255
            col = rgb(colours[k-len(v)])
        coords.append((u,wash))
        pigment.data[k].color = (*col,alpha/255)
        variation.data[k].color = (*tint,1)
    for loop in mesh.loops:
        uv.data[loop.index].uv = coords[loop.vertex_index]
    for poly in mesh.polygons:
        poly.use_smooth=True
    return ob


# // 12-13 (QV, review round 11): Material preview of OutdoorSurface's base, vertex paint and contact ramp. Use Cycles for indirect sky and key shadows. 建议
def paint_shader():
    mat = bpy.data.materials.new("Stone | inspection")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    node,link = nt.nodes.new,nt.links.new
    tex = node('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(str(ROOT/'unity/Assets/Art/Stone/stone.png'))
    tex.extension='REPEAT'
    accent = node('ShaderNodeVertexColor')
    accent.layer_name="Moss"
    tint = node('ShaderNodeVertexColor')
    tint.layer_name="Tint"
    def mix(a,b,fac=None):
        m = node('ShaderNodeMixRGB')
        m.blend_type = 'MIX' if fac else 'MULTIPLY'
        link(a,m.inputs[1])
        link(b,m.inputs[2])
        if fac:
            link(fac,m.inputs[0])
        else:
            m.inputs[0].default_value=1.
        return m.outputs[0]
    base = mix(tex.outputs[0],tint.outputs[0])
    wash = mix(base,accent.outputs[0],accent.outputs[1])
    geo = node('ShaderNodeNewGeometry')
    info = node('ShaderNodeObjectInfo')
    height = node('ShaderNodeVectorMath')
    height.operation='SUBTRACT'
    link(geo.outputs['Position'],height.inputs[0])
    link(info.outputs['Location'],height.inputs[1])
    split = node('ShaderNodeSeparateXYZ')
    link(height.outputs[0],split.inputs[0])
    ao = node('ShaderNodeValToRGB')
    ao.color_ramp.interpolation='EASE'
    ao.color_ramp.elements[0].color=(.63,.65,.72,1)
    ao.color_ramp.elements[1].position=.28
    link(split.outputs['Z'],ao.inputs[0])
    diffuse = node('ShaderNodeBsdfDiffuse')
    link(mix(wash,ao.outputs[0]),diffuse.inputs['Color'])
    # // 12-13 (QV, review round 11): Include the existing tangent wash on stone only. Gale uses its softer shared normal gain. 建议
    normal = node('ShaderNodeTexImage')
    normal.image = bpy.data.images.load(str(ROOT/'unity/Assets/Art/Stone/stone_n.png'))
    normal.image.colorspace_settings.name='Non-Color'
    frame = node('ShaderNodeNormalMap')
    gain = node('ShaderNodeMath')
    gain.name = 'normal strength'
    gain.operation='MULTIPLY_ADD'
    link(accent.outputs[1],gain.inputs[0])
    link(gain.outputs[0],frame.inputs['Strength'])
    link(normal.outputs[0],frame.inputs['Color'])
    link(frame.outputs[0],diffuse.inputs['Normal'])
    link(diffuse.outputs[0],node('ShaderNodeOutputMaterial').inputs[0])
    return mat


# // 12-13 (QV, review round 11): Reproduce the actual capture camera in metres, with a separate neutral ground for checking the silhouettes. 建议
def camera(look,pitch,yaw,distance,fov):
    x,y,z = look
    cp,sp = cos(pitch),sin(pitch)
    back = Vector((sin(yaw)*cp,-cos(yaw)*cp,sp))
    cam.location = Vector((x,z,y))+back*distance
    cam.rotation_euler = (-back).to_track_quat('-Z','Y').to_euler()
    cam.data.sensor_fit='VERTICAL'
    cam.data.lens = cam.data.sensor_height/(2*tan(radians(fov/2)))


def clear():
    for ob in list(scene.objects):
        if ob.type=='MESH' and ob!=ground:
            mesh=ob.data
            bpy.data.objects.remove(ob,do_unlink=True)
            bpy.data.meshes.remove(mesh)
    ground.location.z=0


# // 12-13 (QV, review round 11): GameSession.OutdoorKeys supplies the light bearings and sky colours. Approximate the half-Lambert fill in Cycles. 建议
def render(name,w=1280,h=720):
    power = .64 if name=='06' else 1.2
    gain = shader.node_tree.nodes['normal strength']
    gain.inputs[1].default_value = -power
    gain.inputs[2].default_value = power
    scene.render.resolution_x=w
    scene.render.resolution_y=h
    for night in [False,True]:
        pitch,angle = (37,136) if night else (49,-62)
        sun.rotation_euler=(radians(90-pitch),0,-radians(angle))
        sun.data.color=rgb((182,203,246) if night else (255,243,223))
        sun.data.energy=.86 if night else 2.05
        scene.world.color=(.147,.165,.207) if night else (.68,.71,.78)
        scene.render.filepath=str(OUT/(name+('_night' if night else '_day')+'.png'))
        bpy.ops.render.render(write_still=True)


def instance(seed,where,s,field=0):
    # // 12-13 (QV, review round 11): Use the existing signed yaw, scale roll and Gale's radial clamp. Leave the rules data read-only. 建议
    q=(seed*47+2**31)%2**32-2**31
    scale=s*(.9+.25*next(rolls(seed)))
    height=1
    if field:
        v,_,_,_,_,leaves,*_=shapes[seed%12]
        scale=min(scale,.96*field/max(sqrt(x*x+z*z) for x,y,z in v+leaves))
        height=.95-(field-.42)*.25/.30
    model(seed%12,where,q%360,(scale,scale*height,scale),seed)


def frames():
    # // 12-13 (QV, review round 11): One family per column, the three cuts in each column seen from different angles. 建议
    camera((0,.25,-.28),.62,0,9.15,37)
    for j,row in enumerate(((0,2,1,5),(3,10,4,6),(8,11,7,9))):
        for col,i in enumerate(row):
            model(i,((col-1.5)*1.78,0,(1-j)*2.28),[15,-38,138][j],(1.12,)*3,7919*(i+1))
    render('families',1440,960)
    clear()
    # // 12-13 (QV, review round 11): OrbitCamera.FrameDock stabilizes at the western pier. Coordinates relative to the landing in look_exp_0. 建议
    d=.48*1.6/sqrt(1.1**2+2.85**2)
    camera((1.1*d,52/48,-2.85*d),.47,radians(-53),6.875,50)
    for x,z,seed in [(8,-1,1440801458),(9,-1,1440801459),(7,0,1440801460),(7,-1,1440801582),
                     (-3,-1,1440801585),(-3,0,1440801586)]:
        instance(seed,(x,0,z),.85+(seed%25)/100)
    render('03')
    clear()
    # // 12-13 (QV, review round 11): GaleView.TakeCamera, wild-4-0. Use the projected centres from the supplied hit frame to choose the fitted distance. 建议
    tilt = radians(47-15*(16/9-1.1)/.7)
    near = (.6+.85*(16/9-1.1)/.7)*cos(tilt)
    angle = radians(-25)
    camera((-sin(angle)*near,.32,-cos(angle)*near),tilt,-angle,13.15,38)
    for j,(x,z,r) in enumerate(((2.85110,-1.32317,.71458),(-3.28282,-1.49272,.48133),(.00555,3.40992,.53513))):
        instance(88934393+j*31,(x,-.05,z),r*2.15,r)
    render('06')
    clear()
    # // 12-13 (QV, review round 11): These two are lens tests only. No new rock is placed in Town or in the pet shot. 建议
    camera((0,52/48,0),.34,.7330383,6.875,50)
    for j in range(3):
        x=(j-1)*1.64
        instance((5733,2504,3397)[j],(x*cos(.733),0,x*sin(.733)),1.05)
    render('01_proxy')
    clear()
    camera((0,.30,0),atan(.32/1.35),0,sqrt(1.35**2+.32**2),50)
    instance(6172,(0,0,.12),.8)
    render('08_proxy')
    clear()
    # // 12-13 (QV, review round 11): Put matched hulls on a neutral bed at left and through the pond plane at right. 建议
    camera((0,.10,0),.30,0,2.1,41)
    model(7,(-.49,0,0),-24,(.88,.77,.78),715)
    model(7,(.49,-.08,0),-24,(.88,.77,.78),715,0)
    render('bank',960,540)


if __name__=='__main__':
    import bpy
    from mathutils import Vector
    shapes=list(read())
    for i,shape in enumerate(shapes):
        audit(i,shape)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.world=bpy.data.worlds.new('ambient')
    # // 12-13 (QV, review round 11): One CPU thread and a single small render buffer for the shared workstation. 建议
    scene.render.engine='CYCLES'
    scene.cycles.device='CPU'
    scene.cycles.samples=4
    scene.cycles.use_denoising=False
    scene.cycles.max_bounces=1
    scene.cycles.use_adaptive_sampling=False
    scene.render.resolution_percentage=100
    scene.render.image_settings.file_format='PNG'
    scene.render.image_settings.color_mode='RGB'
    scene.view_settings.view_transform='Standard'
    scene.render.use_persistent_data=False
    bpy.ops.object.camera_add()
    cam=scene.camera=bpy.context.object
    bpy.ops.object.light_add(type='SUN')
    sun=bpy.context.object
    sun.data.angle=.17
    bpy.ops.mesh.primitive_plane_add(size=350)
    ground=bpy.context.object
    ground_mat=bpy.data.materials.new("Matte background")
    ground_mat.diffuse_color=(*rgb((161,178,121)),1)
    ground.data.materials.append(ground_mat)
    shader=paint_shader()
    frames()
