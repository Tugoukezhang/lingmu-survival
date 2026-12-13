# // 12-13 (QX, battle 2.0): Author the arena meshes in Blender. The two UV regions use painted bands and lid swatches.
# blender -b --factory-startup -t 2 -P tools/blender/qxa_tins.py -- [fox ...]
import bpy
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
HINGE = (0, .902, .816)
SWATCH = {
    "lining": (.05, .035, .21, .135), "ivory": (.02, .02, .23, .23), "pink": (.27, .02, .48, .23),
    "gold": (.52, .015, .73, .235), "brown": (.77, .02, .98, .23),
    "cloud": (.012, .26, .237, .49), "curl": (.266, .26, .484, .49),
    "foam": (.52, .26, .73, .49), "bell": (.76, .26, .99, .49)
}
ACCENT = {
    "fox": (.178, .74), "pup": (.205, .89), "acorn": (.061, .815),
    "shark": (.20, .875), "starbear": (.615, .70), "shadecat": (.307, .929)
}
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
                self.uv.extend(texture(j, k, (i + q) / n) for k, q in ((j, 0), (j, 1), (j + 1, 1), (j + 1, 0)))

    def lathe(self, profile, n=28, tag="gold", face=False):
        def point(j, a):
            r, z = profile[j][:2]
            if face:
                # // 12-13 (QX, battle 2.0): Sculpt the front appliqué into the wall with a rolled, shallow relief. 建议
                mask = max(0, 1 - (a / .69) ** 4 - ((z - .455) / .337) ** 4)
                r += .043 * min(1, mask * 2.3)
            return (r * sin(a), -r * cos(a), z)

        def texture(j, k, u):
            if face and 2 <= j <= 8:
                # // 12-13 (QX, battle 2.0): Wrap the cheek scrolls back around the seam, avoiding a second face. 建议
                d = abs(u - .5)
                side = min(1, d / .1875) if d <= .1875 else 1 - .47 * abs(sin((d - .1875) * pi * 4.8))
                return (.5 + (.491 if u >= .5 else -.491) * side, .509 + profile[k][2] * .482)
            key = "lining" if face and j >= 13 else tag
            return swatch(key, .5 - .42 * cos(u * pi * 2), profile[k][2])
        self.rings(n, len(profile), point, texture)

    def puff(self, p, radii, tag, n=10, steps=5, tilt=0, taper=0, curl=0):
        def point(j, a):
            b = (j / steps - .5) * pi
            z = sin(b)
            x = radii[0] * (cos(b) * sin(a) * (1 - taper * z) + curl * z * z)
            h = radii[2] * z
            return (p[0] + x * cos(tilt) + h * sin(tilt), p[1] - radii[1] * cos(b) * cos(a), p[2] - x * sin(tilt) + h * cos(tilt))

        def texture(j, k, u):
            v = k / steps
            if tag in ("foam", "cloud", "curl", "bell"):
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

# // 12-13 (QX, battle 2.0): Fold the gold return inside a hollow bowl. The tallest point of the closed rim is .816 R. 建议
def tin(species, material):
    u, v = ACCENT[species]
    SWATCH["accent"] = (u - .013, v - .015, u + .013, v + .015)
    bowl = Surface()
    bowl.lathe([(0, .003, .03), (.724, .003, .17), (.785, .085, 0),
                (.862, .147, .10), (.922, .229, .23), (.951, .334, .38),
                (.957, .457, .56), (.949, .576, .72), (.932, .671, .88), (.902, .743, 1),
                (.944, .761, .18), (.95, .802, .71), (.922, .819, .89), (.857, .812, .57),
                (.86, .705, .82), (.886, .418, .62), (.747, .119, .31), (0, .103, .21)], face=True)
    bowl.lathe([(.704, .012, .03), (.766, .009, .22), (.80, .04, .45),
                (.797, .082, .83), (.756, .108, .95)], 20)
    lid = Surface()
    # // 12-13 (QX, battle 2.0): Limit the underside to a smooth warm lining above the bowl rim. 建议
    lid.lathe([(0, .823, .02), (.884, .817, .18), (.949, .83, .33), (.954, .866, .76),
               (.922, .887, .96), (.846, .894, .66), (0, .905, .47)], 28)
    lid.puff((0, 0, .914), (.865, .865, .341), "ivory", 16, 5)
    for i in range(8):
        a = i * pi / 4
        lid.puff((.58 * sin(a), -.58 * cos(a), .952 + .018 * cos(3 * a)),
                 (.38, .35, .237 + .026 * (i % 2)), ("curl", "cloud", "foam")[i % 3], 9, 5)
    # // 12-13 (QX, battle 2.0): Keep ears and the central knob visible even from directly above. 建议
    if species == "shark":
        lid.puff((-.24, .18, 1.259), (.235, .103, .255), "accent", 12, 6, -.26, .57, -.13)
        lid.puff((0, -.735, 1.173), (.33, .175, .137), "ivory")
        lid.puff((0, -.805, 1.144), (.295, .149, .041), "accent")
    else:
        pointy = species in ("fox", "pup", "shadecat")
        for side in (-1, 1):
            tone = "accent" if pointy else "ivory"
            lid.puff((.515 * side, .074, 1.232), (.225, .167, .30 if pointy else .226),
                     tone, 12, 6, side * .22, .49 if pointy else 0)
            lid.puff((.522 * side, -.05, 1.231), (.135, .061, .186 if pointy else .14),
                     "pink", 10, 5, side * .22, .46 if pointy else 0)
    # // 12-13 (QX, battle 2.0): Short hinge barrel visible between the two gold lips. 建议
    lid.puff((0, .915, .851), (.237, .063, .056), "gold", 8, 4)
    lid.puff((0, 0, 1.251), (.215, .207, .058), "gold" if species == "pup" else "accent", 12, 4)
    lid.puff((0, -.045, 1.412), (.178, .178, .171), "bell", 14, 7)
    if species == "acorn":
        lid.puff((0, 0, 1.536), (.198, .189, .091), "brown")
        lid.puff((0, 0, 1.626), (.041, .051, .075), "brown", 8, 4, .4)
    if species == "starbear":
        for i in range(5):
            a = i * 2 * pi / 5
            lid.puff((.05 * sin(a), -.028, 1.584 + .05 * cos(a)), (.037, .044, .05), "gold", 6, 3, a)
    if species == "shadecat":
        for i in range(6):
            a = (i - 2.5) * .64
            r = .077 - abs(i - 2.5) * .019
            lid.puff((-.106 * cos(a) + .074, -.055, 1.65 + .108 * sin(a)), (r, r, .065), "gold", 6, 3, a)
    # // 12-13 (QX, battle 2.0): Flatten the concealed lower halves so no tuft can pierce the open lid. 建议
    lid.xyz = [(x, y, max(z, .851) if i >= 28 * 7 else z) for i, (x, y, z) in enumerate(lid.xyz)]
    # // 12-13 (QX, battle 2.0): Tuck the real legs below the lip. Join each mitten back to the seated chest to keep the side and top views continuous. 建议
    paws = Surface()
    upright = species in ("shark", "starbear")
    reach = .39 if species == "shark" else .32 if upright else .27
    offset = .075 if species in ("fox", "pup") else 0
    sw = "ivory"
    if species == "shark":
        sw = "flipper"
        SWATCH[sw] = (.196, .87, .204, .88)
    profile = [
        (.16, .52, 0, 0), (.33, .637, .119, .14), (.60, .812, .115, .116),
        (.769, .923, .166, .102), (.914, .923, .138, .101), (.978, .902, 0, 0)]
    for side in (-1, 1):
        def paw_point(j, a):
            along, z, width, thickness = profile[j]
            x = offset + side * (reach if upright else reach * (.64 + .36 * min(1, j / 3)))
            return x + width * sin(a), -along, z - thickness * cos(a)
        paws.rings(7, len(profile), paw_point, lambda j, k, s: swatch(sw, s, k / 5))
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
def seat_pet(species, paint):
    folder = next((ROOT / "unity/Assets/Art/Characters").glob("P0?_" + species))
    path = folder / (folder.name + ".fbx")
    texture = next(p for p in (folder / "Textures").glob("*.jpg") if "closed" not in p.name)
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False, use_image_search=False)
    objects = set(bpy.context.scene.objects) - before
    body = max((o for o in objects if o.type == "MESH"), key=lambda o: len(o.data.vertices))
    bpy.context.view_layer.update()
    mesh = bpy.data.meshes.new_from_object(body.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    mesh.transform(body.matrix_world)
    for ob in objects:
        ob.hide_render = True
    pet = bpy.data.objects.new("Preview pet", mesh)
    bpy.context.collection.objects.link(pet)
    coat = paint.copy()
    node = next(n for n in coat.node_tree.nodes if n.type == 'TEX_IMAGE')
    node.image = bpy.data.images.load(str(texture), check_existing=True)
    mesh.materials.clear()
    mesh.materials.append(coat)
    pts = [v.co.copy() for v in mesh.vertices]
    a, b = (Vector([op(p[j] for p in pts) for j in range(3)]) for op in (min, max))
    centre = Vector(((a.x + b.x) / 2, (a.y + b.y) / 2, a.z))
    height = 1.4 * 1.10 * (1.10 if species in ("shark", "starbear") else 1)
    world_scale = height / (b.z - a.z)
    # // 12-13 (QX, battle 2.0): Match Unity forward in the studio, which looks from negative Y, and compress only the tucked depth. 建议
    widest = max(math.hypot(p.x - centre.x, .79 * (p.y - centre.y)) for p in pts) * world_scale
    fit = min(.56, .56 * .755 / widest)
    yaw = Quaternion((0, 0, 1), 0 if species in ("shark", "starbear") else pi)
    for v, p in zip(mesh.vertices, pts):
        v.co = (yaw @ (p - centre)) * (world_scale * fit / .56)
        v.co.y *= .79
    # // 12-13 (QX, battle 2.0): Preserve the short faces of the hedgehog and cat. Upright pets sit lower, with their original arms below the rolled lip. 建议
    pet.location.z = (.212 if species in ("acorn", "shadecat") else .167 if species in ("pup", "fox") else .114) / .56
    pet.location.y = -min(.165, .56 * .82 - fit * widest) / .56
    print("QXA pet", species, "coat", round(widest, 3), "seat scale", round(fit, 3), "bounds", tuple(round(n, 3) for n in b - a))
    return pet

# // 12-13 (QX, battle 2.0): Render the exported mesh itself, including its imported hinge and UVs, in a single small studio scene. 建议
def studio(species, parts, mat):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    # // 12-13 (QX, battle 2.0): Direct diffuse studio lighting avoids a large CPU denoiser on the shared host. 建议
    scene.cycles.samples = 10
    scene.cycles.max_bounces = 1
    scene.cycles.diffuse_bounces = 0
    scene.cycles.use_denoising = False
    scene.render.resolution_x, scene.render.resolution_y = 1200, 846
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Khronos PBR Neutral"
    scene.world.color = (.59, .57, .55)
    bpy.ops.object.camera_add(location=(0, -14, 0))
    camera = bpy.context.object
    camera.rotation_euler = (pi / 2, 0, 0)
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = 8.75
    scene.camera = camera
    for x, y, z, energy, size in [(-4, -5, 6, 490, 5), (4, -2, 3, 200, 4), (1, 3, 5, 320, 4)]:
        bpy.ops.object.light_add(type="AREA", location=(x, y, z))
        light = bpy.context.object
        light.rotation_euler = Vector((-x, -y, -z)).to_track_quat('-Z', 'Y').to_euler()
        light.data.energy = energy * .39
        light.data.shape = 'DISK'
        light.data.size = size
    # // 12-13 (QX, battle 2.0): Pose the own-game pet only in the open row, with the identical seat clearance.
    parts.append(seat_pet(species, mat))
    for ob in parts:
        ob.hide_render = True
    for row in range(2):
        for col, (tilt, yaw) in enumerate(((8, 0), (27, -38), (90, 0))):
            group = []
            q = Quaternion((1, 0, 0), radians(tilt)) @ Quaternion((0, 0, 1), radians(yaw))
            for ob in parts:
                if not row and ob.name.startswith(("Paws", "Preview pet")):
                    continue
                obj = ob.copy()
                obj.hide_render = False
                bpy.context.collection.objects.link(obj)
                obj.location = q @ ob.location
                lid = Quaternion((1, 0, 0), radians(-70 if row and ob.name.startswith("Lid") else 0))
                obj.rotation_mode = "QUATERNION"
                obj.rotation_quaternion = q @ lid @ ob.rotation_euler.to_quaternion()
                group.append(obj)
            bpy.context.view_layer.update()
            pts = [ob.matrix_world @ v.co for ob in group for v in ob.data.vertices]
            x = (min(p.x for p in pts) + max(p.x for p in pts)) / 2
            z = (min(p.z for p in pts) + max(p.z for p in pts)) / 2
            for obj in group:
                obj.location += Vector(((col - 1) * 2.86 - x, 0, (1.54 if not row else -1.49) - z))
    scene.render.filepath = str(CHECK / ("tin_" + species + "_check.png"))
    bpy.ops.render.render(write_still=True)

# // 12-13 (QX, battle 2.0): No embedded image or secondary material. Unity loads the selected painted variant at spawn. 建议
def run(species):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.world = bpy.data.worlds.new("Studio")
    material = bpy.data.materials.new("Paint")
    material.use_nodes = True
    mushroom = species == "bumper"
    parts = cap(material) if mushroom else tin(species, material)
    file = str(DEST / ("tin_" + species + ".fbx"))
    bpy.ops.export_scene.fbx(filepath=file, object_types={'MESH'}, bake_anim=False, use_triangles=True,
                             apply_scale_options='FBX_SCALE_ALL', path_mode='STRIP', use_mesh_modifiers=False)
    for ob in parts:
        bpy.data.objects.remove(ob, do_unlink=True)
    bpy.ops.import_scene.fbx(filepath=file, use_anim=False)
    parts = list(bpy.context.scene.objects)
    count = sum(len(o.data.polygons) for o in parts)
    print("QXA", species, count, [(o.name, tuple(round(v, 3) for v in o.location)) for o in parts])
    assert count <= (1200 if mushroom else 3000)
    for o in parts:
        assert len(o.data.materials) == 1 and o.data.uv_layers.active
        o.data.materials[0] = material
    if mushroom:
        return
    assert (next(o for o in parts if o.name == "Lid").location - Vector(HINGE)).length < .001
    nodes = material.node_tree.nodes
    bsdf = nodes.get('Principled BSDF')
    image = nodes.new('ShaderNodeTexImage')
    image.image = bpy.data.images.load(str(DEST / (species + ".png")))
    material.node_tree.links.new(image.outputs['Color'], bsdf.inputs['Base Color'])
    material.node_tree.links.new(image.outputs['Color'], bsdf.inputs['Emission Color'])
    bsdf.inputs["Emission Strength"].default_value = .29
    bsdf.inputs['Roughness'].default_value = .85
    bsdf.inputs['Specular IOR Level'].default_value = .19
    studio(species, parts, material)

for key in (sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [*ACCENT, "bumper"]):
    run(key)
