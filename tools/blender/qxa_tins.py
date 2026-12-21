# // 12-13 (QX, battle 2.0): Author the arena meshes in Blender. The two UV regions use painted bands and lid swatches.
# blender -b --factory-startup -t 2 -P tools/blender/qxa_tins.py -- [fox ...]
import bpy
# // 12-14 (QX-A r4): The preview shares the measured seats with the battle.
import json
import math
import sys
from math import sin, cos, pi, radians
from mathutils import Vector, Quaternion
from pathlib import Path

# // 12-13 (QX, battle 2.0): One normalized radius and one shared hinge datum for every species. 建议
ROOT = Path(__file__).resolve().parents[2]
DEST = ROOT / "unity/Assets/Resources/Tins"
CHECK = ROOT / "art/raw/qxa_check"
CHECK.mkdir(exist_ok=True, parents=True)
HINGE = (0, .843, .860)
SWATCH = {
    "lining": (.04, .03, .22, .15), "ivory": (.014, .015, .233, .234),
    "pink": (.514, .011, .611, .113), "brown": (.643, .011, .733, .114),
    "gold": (.512, .137, .737, .239), "bell": (.762, .012, .988, .238),
    "cloud": (.258, .008, .492, .242)
}
# // 12-13 (QX, battle 2.0): Use rear motifs for accessories so both upgrades sample the same pigments. 建议
ACCENT = dict(fox=(.091, .445), pup=(.021, .481), acorn=(.177, .394),
              shark=(.021, .48), starbear=(.282, .473), shadecat=(.017, .477))
def swatch(tag, u, v):
    a, b, c, d = SWATCH[tag]
    return (a + (c - a) * u, b + (d - b) * v)

# // 12-13 (QX, battle 2.0): Connect contour rings with explicit per-corner UVs so both rim rolls and lid keep a single slot. 建议
class Surface:
    def __init__(self):
        self.xyz, self.faces, self.uv = [], [], []

    def rings(self, n, count, point, texture):
        start = len(self.xyz)
        for j in range(count):
            for i in range(n):
                self.xyz.append(point(j, (i / n - .5) * 2 * pi))
        for j in range(count - 1):
            for i in range(n):
                a = start + j * n + i
                b = start + j * n + (i + 1) % n
                self.faces.append((a, b, b + n, a + n))
                # // 12-13 (QX, battle 2.0): Select UV islands by polygon, including both sides of the shared seam.
                self.uv.extend(texture(j, k, (i + q) / n, (i + .5) / n) for k, q in ((j, 0), (j, 1), (j + 1, 1), (j + 1, 0)))

    # // 12-13 (QX, battle 2.0): The back crosses zero azimuth halfway through a motif. Put both panel ends under the gold welts. 建议
    def lathe(self, profile, n=32, tag="gold", face=False, dome=False):
        def point(j, a):
            r, z = profile[j][:2]
            if face:
                mask = max(0, 1 - (a / .64) ** 4 - ((z - .46) / .34) ** 4)
                r += .022 * min(1, mask * 1.9)
            if dome and j >= 9:
                # // 12-13 (QX, battle 2.0): One continuous quilted surface avoids overlapping ellipsoids and pinched normals. 建议
                seam = (.5 - .5 * cos(6 * a + 1.9 * (1 - r))) ** 3
                relief = sin(pi * min(1, max(0, (z - .934) / .414)))
                r -= .046 * relief * seam
                z -= .074 * relief * seam
            return (r * sin(a), -r * cos(a), z)

        def texture(j, k, u, segment):
            if face and 3 <= j <= 10:
                front = abs(segment - .5) < .1875
                x = (u - .3125) / .375 if front else (u + (.3125 if segment < .5 else -.6875)) / .625
                return (.009 + .982 * x, (.51 + .48 * profile[k][2]) if front else (.259 + .231 * profile[k][2]))
            # // 12-13 (QX, battle 2.0): The cloud cushion fills the gap beside tucked hind legs. 建议
            if face and j >= 17:
                x, y, _ = point(k, (u - .5) * 2 * pi)
                return swatch("cloud", .5 + .54 * x, .5 + .54 * y)
            if dome and (j < 4 or j >= 9):
                # // 12-13 (QX, battle 2.0): The lining faces the camera when raised. Its emblem must read upright on that side. 建议
                x, y, _ = point(k, (u - .5) * 2 * pi)
                return swatch("cloud", .5 + .537 * x, .5 + (.537 if j >= 9 else -.537) * y)
            key = "lining" if face and j >= 15 else tag
            return swatch(key, .5 - .42 * cos(u * pi * 2), profile[k][2])
        self.rings(n, len(profile), point, texture)

    def puff(self, p, radii, tag, n=10, steps=5, tilt=0, taper=0, curl=0):
        def point(j, a):
            b = (j / steps - .5) * pi
            z = sin(b)
            x = radii[0] * (cos(b) * sin(a) * (1 - taper * z) + curl * z * z)
            h = radii[2] * z
            return (p[0] + x * cos(tilt) + h * sin(tilt), p[1] - radii[1] * cos(b) * cos(a), p[2] - x * sin(tilt) + h * cos(tilt))

        # // 12-13 (QX, battle 2.0): Face the bell's keyhole to the painted front.
        def texture(j, k, u, segment):
            v = k / steps
            if tag == "bell":
                u = .5 + .49 * sin((u - .5) * 2 * pi)
                v = .5 + .48 * sin((v - .5) * pi)
            return swatch(tag, u, v)
        self.rings(n, steps + 1, point, texture)

    def finish(self, name, mat, origin=(0, 0, 0)):
        import bmesh
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([Vector(p) - Vector(origin) for p in self.xyz], [], self.faces)
        uv = mesh.uv_layers.new()
        for loop, coord in zip(uv.data, self.uv):
            loop.uv = coord
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00001)
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        for poly in mesh.polygons:
            poly.use_smooth = True
        ob = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(ob)
        ob.location = origin
        mesh.materials.append(mat)
        return ob

# // 12-13 (QX, battle 2.0): Round the underside into a wider belly, then pull the shoulder back in above it. 建议
def tin(species, material):
    u, v = ACCENT[species]
    SWATCH["accent"] = (u - .008, v - .009, u + .008, v + .009)
    bowl = Surface()
    profile = [(0, .011, .08), (.54, .011, .19), (.61, .006, .34), (.676, .056, 0),
               (.773, .103, 0), (.875, .184, 0), (.949, .288, 0), (.978, .411, 0),
               (.972, .524, 0), (.932, .638, 0), (.874, .726, 0), (.832, .779, 1),
               (.878, .798, .21), (.878, .837, .64), (.849, .861, .94), (.792, .85, .72),
               (.786, .796, .75), (.815, .641, .61), (.719, .701, .37), (.519, .699, .21), (0, .552, .18)]
    # // 12-13 (QX, battle 2.0): Integrate the painted meridian by arc length to keep the motifs round across the belly. 建议
    walked = [0]
    for j in range(4, 12):
        walked.append(walked[-1] + math.dist(profile[j - 1][:2], profile[j][:2]))
    for j, d in enumerate(walked, 3):
        profile[j] = (*profile[j][:2], d / walked[-1])
    bowl.lathe(profile, face=True)
    # // 12-13 (QX, battle 2.0): Fine rounded piping sits exactly over both cloth joins, including the return at the shoulder. 建议
    for side in (-1, 1):
        def piping(j, a):
            r, z, _ = profile[3 + j]
            angle = side * .375 * pi + .025 * sin(a)
            radius = r - .001 + .014 * cos(a)
            return radius * sin(angle), -radius * cos(angle), z
        bowl.rings(6, 9, piping, lambda j, k, u, m: swatch("gold", k / 8, .5 + .48 * sin(2 * pi * u)))

    # // 12-13 (QX, battle 2.0): Concave lining, a narrow rolled edge and a single high cloud crown on the true hinge. 建议
    lid = Surface()
    lid.lathe([(0, 1.02, .5), (.40, .997, .5), (.64, .944, .5), (.753, .893, .5),
               (.776, .866, .14), (.818, .853, .31), (.859, .865, .49), (.871, .898, .72),
               (.856, .923, .88), (.821, .935, .64), (.836, 1.022, .52),
               (.785, 1.132, .5), (.696, 1.224, .5), (.576, 1.284, .5), (.41, 1.321, .5),
               (.242, 1.336, .5), (0, 1.348, .5)], dome=True)
    # // 12-13 (QX, battle 2.0): Set ear roots within the dome and carry each species silhouette well above it. 建议
    if species == "shark":
        lid.puff((-.086, .376, 1.366), (.251, .132, .245), "accent", 14, 7, .35, .53, .16)
        lid.puff((0, -.661, 1.180), (.353, .184, .137), "ivory", 12, 6)
        lid.puff((0, -.755, 1.156), (.332, .137, .049), "accent", 12, 5)
    else:
        pointy = species in ("fox", "pup", "shadecat")
        for side in (-1, 1):
            tone = "accent" if pointy else "ivory"
            lid.puff((.50 * side, .061, 1.303), (.239, .18, .324 if pointy else .241),
                     tone, 14, 7, side * .23, .46 if pointy else 0)
            lid.puff((.509 * side, -.065, 1.320), (.146, .064, .198 if pointy else .149),
                     "pink", 10, 5, side * .23, .46 if pointy else 0)
    # // 12-13 (QX, battle 2.0): Bell, raised cushion and rounded hinge knuckle share the close-fit atlas. 建议
    lid.puff((0, .851, .89), (.214, .054, .053), "gold", 8, 4)
    lid.puff((0, 0, 1.349), (.241, .238, .067), "accent" if species == "fox" else "gold", 12, 4)
    lid.puff((0, -.034, 1.511), (.172, .172, .166), "bell", 14, 7)
    if species == "acorn":
        # // 12-13 (QX, battle 2.0): Lift the quilted acorn pigment from the painted cap on the rear band. 建议
        SWATCH["brown"] = (.137, .387, .205, .414)
        lid.puff((0, 0, 1.633), (.205, .194, .104), "brown", 10, 5)
        lid.puff((0, 0, 1.729), (.044, .052, .079), "brown", 7, 4, .48)
    if species == "starbear":
        def loop(j, a):
            b = j * 2 * pi / 10
            r = .073 + .023 * cos(a)
            return r * sin(b), -.026 - .022 * sin(a), 1.693 + r * cos(b)
        lid.rings(6, 11, loop, lambda j, k, u, m: swatch("gold", u, k / 10))
    if species == "shadecat":
        def moon(j, a):
            t = j / 10
            b = (t - .5) * 3.94
            r = .109 + .055 * sin(t * pi) * cos(a)
            return .021 - r * cos(b), -.032 - .045 * sin(t * pi) * sin(a), 1.758 + r * sin(b)
        lid.rings(7, 11, moon, lambda j, k, u, m: swatch("bell", .15 + .13 * u, k / 10))
    # // 12-13 (QX, battle 2.0): Tuck the real legs below the lip. Join each mitten back to the seated chest to keep the side and top views continuous. 建议
    paws = Surface()
    upright = species in ("shark", "starbear")
    # // 12-13 (QX, battle 2.0): Fallback mittens bend over the outer lip. Authored lounge clips use the real paws instead. 建议
    reach = .318 if upright else .276
    offset = .052 if species in ("fox", "pup") else 0
    sw = "accent" if species == "shark" else "ivory"
    profile = [(.11, .65, 0, 0), (.36, .823, .145, .157), (.614, .932, .14, .127),
               (.768, .981, .146, .12), (.899, .944, .156, .13),
               (.971, .872, .141, .108), (1.02, .831, .101, .082), (1.04, .80, 0, 0)]
    for side in (-1, 1):
        def paw_point(j, a):
            along, z, width, thickness = profile[j]
            x = offset + side * reach * (.64 + .36 * min(1, j / 3))
            return x + width * sin(a), -along, z - thickness * cos(a)
        # // 12-13 (QX, battle 2.0): Share the painted pile from wrist to rounded tips. 建议
        paws.rings(8, len(profile), paw_point, lambda j, k, s, m: swatch(sw, s, k / 7))
    return [bowl.finish("Bowl", material), lid.finish("Lid", material, HINGE), paws.finish("Paws", material)]

# // 12-13 (QX, battle 2.0): Echo the island's spotted russet caps. Source the colours from the fox atlas. 建议
def cap(mat):
    m = Surface()
    m.puff((0, 0, .39), (.486, .485, .494), "ivory", 12, 6, .04, .26)
    SWATCH["russet"] = (.177, .765, .213, .795)
    m.lathe([(0, .55, 0), (.71, .53, .1), (.967, .604, .2), (1, .695, .3), (.966, .816, .38),
             (.877, .96, .56), (.68, 1.106, .76), (.41, 1.2, .91), (0, 1.241, 1)], 20, "russet")
    m.puff((0, 0, 1.23), (.221, .222, .039), "ivory", 10, 4)
    for i in range(6):
        a = i * pi / 3
        r = .143 if i % 2 else .102
        m.puff((.614 * sin(a), .614 * cos(a), 1.119), (r, r, .073), "ivory", 8, 4)
    return [m.finish("Bumper", mat)]

# // 12-13 (QX, battle 2.0): Check the open pose against the read-only ModelLibrary pets, never export a pet inside its tin. 建议
def seat_pet(species, evolved, fit, paint):
    # // 12-13 (QX, battle 2.0): Use the actual evolution mesh and coat rather than an enlarged base animal.
    suffix = "_evo" if evolved else ""
    folder = next((ROOT / "unity/Assets/Art/Characters").glob("P0?_" + species + suffix))
    path = folder / (folder.name + ".fbx")
    texture = next(p for p in (folder / "Textures").iterdir() if p.suffix in (".jpg", ".png") and "closed" not in p.name)
    before = set(bpy.context.scene.objects)
    # // 12-14 (QX-A r4): Sample the real lounge at the same time as the PlayMode open shot. 建议
    source = folder.with_name(folder.name.removesuffix("_evo"))
    bpy.ops.import_scene.fbx(filepath=str(source / (source.name + ".fbx")), use_anim=True, use_image_search=False)
    objects = set(bpy.context.scene.objects) - before
    arm = next(o for o in objects if o.type == "ARMATURE")
    take = next(a for a in bpy.data.actions if a.name.split('|')[-1] == "tin_lounge")
    arm.animation_data_create().action = take
    scene = bpy.context.scene
    frame = take.frame_range[0] + 14 / 30 * scene.render.fps / scene.render.fps_base
    scene.frame_set(int(frame), subframe=frame - int(frame))
    # // 12-14 (QX-A r4): SceneKit shares the base controller. Carry the joint positions in metres across differing FBX unit scales.
    if evolved:
        pose = {b.name: arm.matrix_world @ b.matrix for b in arm.pose.bones}
        for ob in objects:
            bpy.data.objects.remove(ob, do_unlink=True)
        bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False, use_image_search=False)
        objects = set(scene.objects) - before
        arm = next(o for o in objects if o.type == "ARMATURE")
        inv = arm.matrix_world.inverted()
        target = {name: (inv @ matrix).normalized() for name, matrix in pose.items()}
        for b in arm.pose.bones:
            parent = b.parent
            args = dict(parent_matrix=target[parent.name], parent_matrix_local=parent.bone.matrix_local) if parent else {}
            b.matrix_basis = b.bone.convert_local_to_pose(target[b.name], b.bone.matrix_local, invert=True, **args)
        bpy.context.view_layer.update()
    body = max((o for o in objects if o.type == "MESH"), key=lambda o: len(o.data.vertices))
    graph = bpy.context.evaluated_depsgraph_get()
    skin = body.evaluated_get(graph)
    # // 12-14 (QX-A r4): Copy the transform before adding the preview object invalidates the evaluated skin.
    basis = skin.matrix_world.copy()
    mesh = bpy.data.meshes.new_from_object(skin, depsgraph=graph)
    mesh.transform(basis)
    for ob in objects:
        ob.hide_render = True
    pet = bpy.data.objects.new("Preview pet", mesh)
    bpy.context.collection.objects.link(pet)
    coat = paint.copy()
    node = next(n for n in coat.node_tree.nodes if n.type == 'TEX_IMAGE')
    node.image = bpy.data.images.load(str(texture), check_existing=True)
    # // 12-13 (QX, battle 2.0): Keep inspection textures small on the shared render host. 建议
    if max(node.image.size) > 2048:
        node.image.scale(2048, 2048)
    mesh.materials.clear()
    mesh.materials.append(coat)
    # // 12-14 (QX-A r4): Measure the bind mesh, not the height of a curled pose. One uniform scale keeps the paws and chin together. 建议
    pts = [basis @ v.co for v in body.data.vertices]
    a, b = (Vector([op(p[j] for p in pts) for j in range(3)]) for op in (min, max))
    centre = Vector(((a.x + b.x) / 2, (a.y + b.y) / 2, a.z))
    yaw = Quaternion((0, 0, 1), 0 if species in ("shark", "starbear") else pi)
    tilt = Quaternion((1, 0, 0), radians(fit.get("pitch_deg", 0))) @ yaw
    scale = fit["height_R"] / (b.z - a.z)
    for v in mesh.vertices:
        v.co = (tilt @ (v.co - centre)) * scale
    pet.location = (fit["seat_x_R"], -fit["seat_forward_R"], fit["seat_y_R"])
    return pet

# // 12-13 (QX, battle 2.0): Render the exported mesh itself, including its imported hinge and UVs, in a single small studio scene. 建议
def studio(species, evolved, parts, mat):
    # // 12-14 (QX-A r4): Read the per-variant fit directly, including the sleeve and open hinge. 建议
    table = json.loads((ROOT / "art/raw/qxc_check/tin_fit.json").read_text(encoding="utf-8"))
    fit = table["pets"][species + ("_evo" if evolved else "")]
    angle = table["open_angle_deg"]
    sleeve = fit["rim_m"] / table["radius_m"] / HINGE[2]
    for part in parts:
        part.location.z *= sleeve
        for v in part.data.vertices:
            v.co.z *= sleeve
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    # // 12-13 (QX, battle 2.0): Direct diffuse studio lighting avoids a large CPU denoiser on the shared host. 建议
    scene.cycles.samples = 6
    scene.cycles.max_bounces = 1
    scene.cycles.diffuse_bounces = 0
    scene.cycles.use_denoising = False
    scene.render.resolution_x, scene.render.resolution_y = 1360, 800
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Khronos PBR Neutral"
    scene.world.color = (.59, .57, .55)
    bpy.ops.object.camera_add(location=(0, -14, 0))
    camera = bpy.context.object
    camera.rotation_euler = (pi / 2, 0, 0)
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = 11.0
    scene.camera = camera
    for x, y, z, energy, size in [(-4, -5, 6, 490, 5), (4, -2, 3, 200, 4), (1, 3, 5, 320, 4)]:
        bpy.ops.object.light_add(type="AREA", location=(x, y, z))
        light = bpy.context.object
        light.rotation_euler = Vector((-x, -y, -z)).to_track_quat('-Z', 'Y').to_euler()
        light.data.energy = energy * .39
        light.data.shape = 'DISK'
        light.data.size = size
    # // 12-13 (QX, battle 2.0): Pose the own-game pet only in the open row, with the identical seat clearance.
    parts.append(seat_pet(species, evolved, fit, mat))
    for ob in parts:
        ob.hide_render = True
    for row in range(2):
        # // 12-13 (QX, battle 2.0): Include the rear, the side join and the actual phone pitch alongside front and plan. 建议
        for col, (tilt, yaw) in enumerate(((6, 0), (31, -40), (24, 144 if not row else 71), (90, 0))):
            group = []
            q = Quaternion((1, 0, 0), radians(tilt)) @ Quaternion((0, 0, 1), radians(yaw))
            for ob in parts:
                # // 12-14 (QX-A r4): The real front limbs are part of the lounge. Never render the old proxy paws.
                if ob.name.startswith("Paws") or (not row and ob.name.startswith("Preview pet")):
                    continue
                obj = ob.copy()
                obj.hide_render = False
                bpy.context.collection.objects.link(obj)
                # // 12-14 (QX-A r4): Translate the open hinge along the bowl's back before applying the studio view.
                position = ob.location.copy()
                if row and ob.name.startswith("Lid"):
                    position.y += fit["open_back_clearance_78_R"]
                obj.location = q @ position
                lid = Quaternion((1, 0, 0), radians(-angle if row and ob.name.startswith("Lid") else 0))
                obj.rotation_mode = "QUATERNION"
                obj.rotation_quaternion = q @ lid @ ob.rotation_euler.to_quaternion()
                group.append(obj)
            bpy.context.view_layer.update()
            pts = [ob.matrix_world @ v.co for ob in group for v in ob.data.vertices]
            x = (min(p.x for p in pts) + max(p.x for p in pts)) / 2
            z = (min(p.z for p in pts) + max(p.z for p in pts)) / 2
            for obj in group:
                obj.location += Vector(((col - 1.5) * 2.72 - x, 0, (1.69 if not row else -1.31) - z))
    scene.render.filepath = str(CHECK / ("tin_" + species + ("_evo" if evolved else "") + "_check.png"))
    bpy.ops.render.render(write_still=True)

# // 12-13 (QX, battle 2.0): No embedded image or secondary material. Unity loads the selected painted variant at spawn. 建议
def run(species):
    # // 12-13 (QX, battle 2.0): Evolved skins reimport the identical mesh. Each studio scene is released before the next.
    evolved = species.endswith("_evo")
    species = species.removesuffix("_evo")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.world = bpy.data.worlds.new("Studio")
    material = bpy.data.materials.new("Paint")
    material.use_nodes = True
    mushroom = species == "bumper"
    file = str(DEST / ("tin_" + species + ".fbx"))
    if not evolved:
        parts = cap(material) if mushroom else tin(species, material)
        bpy.ops.export_scene.fbx(filepath=file, object_types={'MESH'}, bake_anim=False, use_triangles=True,
                                 apply_scale_options='FBX_SCALE_ALL', path_mode='STRIP', use_mesh_modifiers=False)
        for ob in parts:
            bpy.data.objects.remove(ob, do_unlink=True)
    bpy.ops.import_scene.fbx(filepath=file, use_anim=False)
    parts = list(bpy.context.scene.objects)
    count = sum(len(o.data.polygons) for o in parts)
    print("QXA", species, count, [(o.name, tuple(round(v, 3) for v in o.location)) for o in parts])
    # // 12-13 (QX, battle 2.0): Validate the real triangulated interchange mesh, not Blender's control cage. 建议
    assert count <= (1200 if mushroom else 3500)
    for o in parts:
        assert len(o.data.materials) == 1 and o.data.uv_layers.active
        o.data.materials[0] = material
    if mushroom:
        return
    assert (next(o for o in parts if o.name == "Lid").location - Vector(HINGE)).length < .001
    nodes = material.node_tree.nodes
    bsdf = nodes.get('Principled BSDF')
    image = nodes.new('ShaderNodeTexImage')
    image.image = bpy.data.images.load(str(DEST / (species + ("_evolved" if evolved else "") + ".png")))
    material.node_tree.links.new(image.outputs['Color'], bsdf.inputs['Base Color'])
    material.node_tree.links.new(image.outputs['Color'], bsdf.inputs['Emission Color'])
    bsdf.inputs["Emission Strength"].default_value = .29
    bsdf.inputs['Roughness'].default_value = .85
    bsdf.inputs['Specular IOR Level'].default_value = .19
    studio(species, evolved, parts, material)


# // 12-13 (QX, battle 2.0): The mushroom is unchanged. Only revisit that prop on an explicit bumper pass.
for key in (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [s + t for s in ACCENT for t in ("", "_evo")]):
    run(key)
