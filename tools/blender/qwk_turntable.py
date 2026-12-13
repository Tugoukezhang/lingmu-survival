"""Headless Cycles comparison of existing P rigs, scored on a fixed camera and exposure.
blender -b --factory-startup -t 2 -P tools/blender/qwk_turntable.py -- P00 P02 P03 P04 P05 P06
Preserve the original P00 JPEG in art/raw/qwk_check/old before replacing it.
"""
# // 12-13 (QW, owner feedback): Offline approximation only. No writes to the FBX, Unity data or user preferences.
from pathlib import Path
import sys
import gc
import math
import numpy as np
import bpy
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'art/raw/qwk_check'
TMP = OUT / 'turns'
TMP.mkdir(exist_ok=True, parents=True)

# // 12-13 (QW, owner feedback): Rest measurements from Toon.Head, followed by old/new fractions of height, comb and inner opacity. 建议
LOOK = {
    'P00': (.095, .619, .205, .258, .016, .021, .22, .035),
    'P02': (.067, .656, .162, .263, .017, .022, .26, .040),
    'P03': (0, .519, .230, .282, .014, .017, .15, .025),
    'P04': (-.002, .679, -.050, .280, 0, 0, 0, 0),
    'P05': (.004, .631, -.015, .220, .016, .021, .20, .040),
    'P06': (.002, .574, .345, .215, .016, .021, .24, .030)
}


# // 12-13 (QW, owner feedback): Match the editor's welded Taubin filter, including fallback on reversed slivers. 建议
def unit(p):
    return p / np.maximum(np.linalg.norm(p, axis=-1, keepdims=True), 1e-10)


def volume(p, n, triangles):
    _, ids, weld = np.unique(np.rint(p / (np.ptp(p, axis=0).max() * 1e-4)).astype('i'),
                             axis=0, return_index=True, return_inverse=True)
    xyz = p[ids].copy()
    tri = weld[triangles]
    e = np.stack((tri, np.roll(tri, 1, axis=1)), axis=-1).reshape(-1, 2)
    i, j = np.unique(np.vstack((e, e[:, ::-1])), axis=0).T
    count = np.maximum(1, np.bincount(i, minlength=len(ids)))[:, None]
    for _ in range(28):
        for f in (.55, -.58):
            total = np.column_stack([np.bincount(i, xyz[j, d], minlength=len(ids)) for d in range(3)])
            xyz += (total/count - xyz)*f
    a, b, c = xyz[tri].transpose(1, 0, 2)
    acc = np.zeros_like(xyz)
    np.add.at(acc, tri.ravel(), np.repeat(np.cross(b-a, c-a), 3, axis=0))
    vol = unit(acc)[weld]
    bad = ((n*vol).sum(1) < -.2) | (np.linalg.norm(vol, axis=1) < .1)
    vol[bad] = n[bad]
    return vol


# // 12-13 (QW, owner feedback): Compare angular variation across mesh edges instead of inferring faceting from JPEGs. 建议
def slope(n, edges):
    dot = (n[edges[:, 0]]*n[edges[:, 1]]).sum(1)
    return np.round(np.percentile(np.degrees(np.arccos(dot.clip(-1, 1))), [50, 90, 95]), 2)


# // 12-13 (QW, owner feedback): Standard display transform, with game light colours supplied in sRGB. 建议
def linear(rgb):
    c = np.array(rgb, dtype=float)
    return np.where(c < .04045, c/12.92, ((c+.055)/1.055)**2.4)


def ramp(lo, hi, x):
    f = np.clip((x-lo)/(hi-lo), 0, 1)
    return f*f*(3-2*f)


def mix(a, b, f):
    return a + (b-a)*f


# // 12-13 (QW, owner feedback): Use dry day and night from GameSession. Approximate SH by three bands and fire by one warm facing light. 建议
def light(n, camera, p, face, pile, belly, sky, night, new, shell):
    pitch, yaw = np.radians((37, 136) if night else (49, -62))
    right, up, view = camera
    front = unit(np.array([view[0], view[1], 0]))
    key = np.cos(pitch)*(np.cos(yaw)*front - np.sin(yaw)*right)
    key[2] = np.sin(pitch)
    sun = linear((.714, .796, .965))*.30 if night else linear((1, .953, .875))/.90
    sh = linear([[.298, .302, .376], [.416, .424, .525], [.522, .529, .659]]) if night else (
         linear([[.475, .463, .475], [.659, .694, .741], [.729, .812, .906]])*.82)
    y = n[:, 2:3]
    probe = mix(sh[1], sh[2], y.clip(0, 1)) + (sh[0]-sh[1])*(-y).clip(0, 1)
    side = n @ key[:, None]
    ndl = .5 + .5*side
    fres = 1-np.abs(n @ view[:, None]).clip(0, 1)
    soft = .36 if new else .245
    shade = ramp(.48-soft, .48+soft, ndl)
    if new:
        lit = mix(shade, ((side+.58)/1.58).clip(0, 1), .60*pile)
        shade_rgb = mix(linear([.86, .825, .94]), linear([.75, .695, .85]), (-side).clip(0, 1)*(1-face)*.55)
        tone = mix(shade_rgb, np.array([1.02, 1, .98]), lit) + linear([1, .72, .54])*shade*(1-shade)*.26*(1-.6*face)
        band = ramp(.34, .98, fres)
        edge = band*.38*(side+.22).clip(0, 1) + fres**2*pile*(.46+.08*shell)*(.60+.40*side)
        moon = night*.09*band*(y+.65).clip(0, 1)
    else:
        lit = mix(shade, ((side+.38)/1.38).clip(0, 1), .52*pile)
        deep = 1-ramp(.48*.48-soft, .48*.48+soft, ndl)
        shade_rgb = mix(linear([.81, .82, .97]), linear([.69, .66, .87]), .65*deep)
        tone = mix(shade_rgb, np.array([1.03, 1, .96]), lit)
        tone += linear([1, .72, .54])*np.maximum(0, 1-abs(ndl-.48)/(soft*1.35))**2*.13*(1-face)
        tone = mix(tone, np.maximum(tone, [.74, .69, .72]), face)
        band = ramp(.46, .90, fres)
        edge = band*.38*ramp(0, .52, side) + fres**2*pile*(.32+.08*shell)*(.56+.44*side)
        moon = night*.09*band*(y+.65).clip(0, 1)*ramp(0, .45, -side)
    gain = tone*sun*(1+.04*(not night)*(new or not shell)*ndl)
    gain += probe*(.46+.16*night) + .20*(y*.6+.4).clip(0, 1)*np.maximum(probe, [.26, .30, .44])
    gain += np.array([.50, .66, .42])*(-y*.6+.2).clip(0, 1)*.07
    rim = edge*sun*(np.array([.86, .93, 1]) if night else linear([1, .95, .85])) + moon*[.53, .69, .94]
    if night:
        d = .84*front-1.1*right+np.array([0., 0., .12])-p
        hot = ramp(0, .60, (n*unit(d)).sum(1, keepdims=True)+.48*fres)
        fall = 1-ramp(.56, 1.69, (d*d).sum(1, keepdims=True)/4.)
        gain *= 1+.90*hot*fall*np.array([1.43, .93, .51])
        gain *= 1+(.14 if shell else .23-.09*new*pile)*sky*(1-hot*fall)*[.95, .97, 1.445]
    gain *= (1+.06*new*pile*belly)*(.96+.075*shell if shell else 1)
    return gain, rim, fres

# // 12-13 (QW, owner feedback): Cycles samples the original UVs at render time. Vertex attributes carry only lighting and mean strand coverage. 建议
def material(mask):
    mat = bpy.data.materials.new('QA only')
    mat.use_nodes = True
    # // 12-13 (QW, owner feedback): Surface radiance is already lit. Do not turn every transparent triangle into a light source.
    mat.cycles.emission_sampling = 'NONE'
    nt = mat.node_tree
    nodes = nt.nodes
    nodes.clear()
    def node(kind, *inputs):
        obj = nodes.new('ShaderNode'+kind)
        for index, value in enumerate(inputs):
            if isinstance(value, bpy.types.NodeSocket):
                nt.links.new(value, obj.inputs[index])
            else:
                obj.inputs[index].default_value = value
        return obj

    def blend(mode, a, b, fac=1.):
        obj = node('MixRGB', fac, a, b)
        obj.blend_type = mode
        return obj.outputs[0]

    def attr(name):
        data = node('Attribute')
        data.attribute_name = name
        return data.outputs

    tex = node('TexImage')
    masks = node('TexImage')
    masks.image = mask
    dye = blend('MULTIPLY', tex.outputs[0], attr('gain')[0])
    level = blend('MIX', (.6,.6,.6,1), (1.4,1.4,1.4,1), masks.outputs[1])
    dye = blend('MULTIPLY', dye, level)
    dye = blend('SCREEN', dye, attr('rim')[0])
    dye = blend('ADD', dye, attr('floor')[0])
    opacity = attr('gain')[3]
    sh = node('MixShader', opacity, node('BsdfTransparent').outputs[0], node('Emission', dye).outputs[0])
    node('OutputMaterial', sh.outputs[0])
    return mat, tex


# // 12-13 (QW, owner feedback): Inspect the three principal views plus a rear turn, without animation or camera changes between pairs. 建议
def capture(code):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    src = next((ROOT/'unity/Assets/Art/Characters').glob(code+'_*/*.fbx'))
    base = next(p for p in (src.parent/'Textures').glob('*.jpg') if 'eyes_closed' not in p.name)
    prev = OUT/'old'/base.name if code == 'P00' else base
    bpy.ops.import_scene.fbx(filepath=str(src), use_anim=False, use_image_search=False)
    scene = bpy.context.scene
    obj = max((o for o in scene.objects if o.type=='MESH'), key=lambda o:len(o.data.vertices))
    mesh = obj.data
    world = obj.matrix_world.copy()
    obj.modifiers.clear()
    obj.parent = None
    obj.matrix_world = Matrix.Identity(4)
    mesh.transform(world)
    mesh.update()
    p = np.array([v.co[:] for v in mesh.vertices])
    p = (p - (p.max(0)+p.min(0))*.5)/np.ptp(p[:,2])
    normal = np.array([v.normal[:] for v in mesh.vertices])
    tri = np.array([f.vertices[:] for f in mesh.polygons])
    vol = volume(p, normal, tri)
    x, z, depth, radius, old_len, new_len, comb, inner = LOOK[code]
    sign = np.sign(depth)
    # // 12-13 (QW, owner feedback): Face right is -X for front-facing quadrupeds. Verified against both iris islands. 建议
    q = (p-np.array([-sign*x, depth, z-.5]))/radius
    face = ramp(.22, .54, q[:,1]*sign)*(1-ramp(1, 1.65, (q*q).sum(1)))
    face = (face*ramp(-.44,-.10,-q[:,2])*(1-ramp(.47,.83,-q[:,2])))[:,None]
    belly = (-q[:,2:3]*.72).clip(0,1)
    grow = unit(mix(normal, vol, .78))
    radial = unit(q)
    crown = (1-ramp(1,2.15,(q*q).sum(1,keepdims=True)))*ramp(-.6,.15,(vol*radial).sum(1,keepdims=True))
    mask = bpy.data.images.load(str(next(base.parent.glob('Resources/Plush/*.png'))))
    mask.alpha_mode = 'CHANNEL_PACKED'
    mask.colorspace_settings.name = 'Non-Color'
    pixels = np.empty(mask.size[0]*mask.size[1]*4, dtype='f')
    mask.pixels.foreach_get(pixels)
    uv = np.array([v.uv[:] for v in mesh.uv_layers.active.data])
    u, v = np.floor(uv*np.array(mask.size)).astype(int).clip(0,mask.size[0]-1).T
    m = np.zeros((len(p),4))
    ids = np.array([l.vertex_index for l in mesh.loops])
    np.add.at(m,ids,pixels.reshape(-1,4)[v*mask.size[0]+u])
    m /= np.maximum(1,np.bincount(ids,minlength=len(p)))[:,None]
    del pixels
    pile = ramp(.05,.55,m[:,:1])*(1-ramp(.04,.19,m[:,1:2]))*ramp(.04,.30,m[:,2:3])
    if code=='P04':
        pile = .6*(1-ramp(.04,.19,m[:,1:2]))*(q[:,2:3]<.63)
    mat, tex = material(mask)
    mesh.materials.clear()
    mesh.materials.append(mat)
    meshes = [mesh]
    for _ in range(4 if old_len else 0):
        layer = mesh.copy()
        scene.collection.objects.link(bpy.data.objects.new('pile',layer))
        meshes.append(layer)
    for part in meshes:
        for name in ('gain','rim','floor'):
            part.color_attributes.new(name,'FLOAT_COLOR','POINT')
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    # // 12-13 (QW, owner feedback): Avoid stochastic cutouts between shells. Lock exposure for both rigs and colour sets. 建议
    scene.cycles.samples = 4
    scene.cycles.use_denoising = False
    scene.cycles.max_bounces = 0
    scene.cycles.transparent_max_bounces = 12
    scene.cycles.min_transparent_bounces = 12
    scene.render.use_persistent_data = True
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.film_transparent = True
    scene.view_settings.view_transform = 'Standard'
    scene.view_settings.exposure = -.36
    scene.render.dither_intensity = 0
    scene.world = bpy.data.worlds.new('QA')
    cam = bpy.data.objects.new('QA',bpy.data.cameras.new('QA'))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.type = 'ORTHO'
    edges = np.array([e.vertices[:] for e in mesh.edges])
    # // 12-13 (QW, owner feedback): Fixed yaw, dry probe and lamp. Use the mean of the unresolved phone noise instead of random new hairs. 建议
    for new in (0,1):
        tex.image = bpy.data.images.load(str(base if new else prev),check_existing=True)
        shape = mix(vol,radial,np.maximum(.88*face,.32*new*crown))
        n = unit(mix(normal,unit(shape),.90+.10*face))
        print('QWK',code,new,'angle p50/90/95',slope(n,edges),flush=True)
        sky = ramp(.30,.85, (shape if new else normal)[:,2:3])
        for i, part in enumerate(meshes):
            k = i/4
            xyz = p+(grow*k-np.array([0,0,comb*k*k]))*(new_len if new else old_len)
            part.vertices.foreach_set('co',xyz.astype('f').ravel())
        for j, (angle,height,res) in enumerate(((0,.07,352),(42,.17,352),(98,.18,352),(188,.22,352),(32,.55,128))):
            v = unit(np.array([-sign*math.sin(math.radians(angle)),sign*math.cos(math.radians(angle)),height]))
            right = unit(np.cross([0,0,1],v))
            axes = np.array([right,np.cross(v,right),v])
            local = p @ axes.T
            cam.location = Vector((.5*(local.min(0)+local.max(0))) @ axes + 4*v)
            cam.rotation_euler = Matrix(axes.T.tolist()).to_euler()
            cam.data.ortho_scale = np.ptp(local,axis=0)[:2].max()*1.13
            scene.render.resolution_x = scene.render.resolution_y = res
            for night in (0,1):
                for i, part in enumerate(meshes):
                    k = i/4
                    gain, rim, fres = light(n, axes, p, face, pile, belly, sky, night, new, k)
                    alpha = np.ones_like(pile)
                    if i:
                        cov = ramp(.02,.45+.15*new,.70-(.55-.08*new)*k)
                        alpha = cov*mix(inner,.94-.06*new,fres*fres)*(1-.68*k*k)*pile
                        alpha *= m[:,:1]*ramp(0,.48,m[:,:1]-.44*k)
                    floor = np.ones_like(gain)*night*.016*(1-ramp(.08,.32,m[:,1:2]))
                    for key, rgb in [('gain',gain),('rim',rim*(.52+.10*new)),('floor',floor)]:
                        attr = part.color_attributes[key]
                        attr.data.foreach_set('color',np.column_stack((rgb,alpha)).astype('f').ravel())
                    part.update()
                scene.render.filepath = str(TMP/f'{code}_{night}_{new}_{j}.png')
                bpy.ops.render.render(write_still=True)


# // 12-13 (QW, owner feedback): Free the current pet before loading its neighbour.
for key in sys.argv[sys.argv.index('--')+1:]:
    capture(key)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    gc.collect()
