"""P13 offline instance accounting. Paths are relative to the repository root.

inventory(root, stems) maps each static FBX stem to baked counts, active library
keys, runtime annotations, and a per-scene occurrence bound used for budgeting.
projection(root, before, after) takes triangle counts keyed by the same stems.
The source FBXs and PerfReport snapshot must describe the same baked scenes.
"""

import json
import math
import re
import struct
import zlib
from collections import Counter, deque
from functools import lru_cache
from itertools import product
from pathlib import Path


GAME = ("HomeIsland", "Town", "Expedition", "House", "Title")
SCENES = GAME + ("ModelPreview", "SampleScene")
FURN_CELLS = {
    "C21_furn_chair": 1, "C22_furn_table": 2, "C23_furn_plant": 1, "C24_furn_shelf": 2,
    "C25_furn_lamp": 1, "C26_furn_chime": 1, "C27_furn_horse": 1, "C28_furn_petbed": 2,
}
HEADER = re.compile(r"^--- !u!(\d+) &(-?\d+)(?: stripped)?\s*$", re.M)
SOURCE = re.compile(r"^  m_SourcePrefab: \{fileID: -?\d+, guid: (\w+)", re.M)
MESH = re.compile(r"^  m_Mesh: \{fileID: -?\d+, guid: (\w+)", re.M)
OVERRIDE = re.compile(
    r"^    - target: \{fileID: (-?\d+),[^\n]+\}\n"
    r"      propertyPath: (\S+)\n      value:([^\n]*)", re.M
)


def _text(path):
    return path.read_text(encoding="utf-8-sig")


def _models(root, stems):
    # All P13 static models are under Props. Never open character assets.
    props = root / "unity/Assets/Art/Props"
    files = {p.stem: p for p in props.glob("*/*.fbx")}
    missing = set(stems) - files.keys()
    if missing:
        raise ValueError(f"Missing static Art/Props FBX: {sorted(missing)}")
    return {k: files[k] for k in stems}


def _guids(files):
    return {re.search(r"^guid: (\w+)$", _text(Path(str(p) + ".meta")), re.M)[1]: k
            for k, p in files.items()}


def _library(root, guids):
    source = _text(root / "unity/Assets/Resources/ModelLibrary.asset")
    return {k: guids[g] for k, g in re.findall(
        r"^  - key: (\S+)\n    model: \{fileID: -?\d+, guid: (\w+)", source, re.M)
            if g in guids}


def _documents(root, name):
    source = _text(root / f"unity/Assets/Scenes/{name}.unity")
    parts = HEADER.split(source)
    return [(int(parts[i]), int(parts[i+1]), parts[i+2]) for i in range(1, len(parts), 3)]


def _ref(doc, prop):
    return int(re.search(rf"^ +{prop}: \{{fileID: (-?\d+)", doc, re.M)[1])


def _prefabs(docs, guids):
    for cls, _, doc in docs:
        if cls == 33:
            direct = MESH.search(doc)
            if direct and direct[1] in guids:
                raise ValueError(f"Direct FBX MeshFilter requires mesh-level accounting: {guids[direct[1]]}")
        if cls == 1001:
            m = SOURCE.search(doc)
            if m and m[1] in guids:
                yield guids[m[1]], doc


def inventory(root, models):
    """Use instance declarations once. Library registration never implies a draw."""
    root = Path(root)
    requested = tuple(models)
    trees = ("C38-C40_tree_round", "C39_tree_b", "C41_bush")
    files = _models(root, set(requested).union(trees))
    guids = _guids(files)
    table = {stem: {"baked": {}, "keys": [], "runtime": {}} for stem in files}
    for key, stem in _library(root, guids).items():
        table[stem]["keys"].append(key)
    for scene in SCENES:
        counts = Counter(stem for stem, _ in _prefabs(_documents(root, scene), guids))
        for stem, row in table.items():
            row["baked"][scene] = counts[stem]
    for row in table.values():
        row["peak"] = max(row["baked"][s] for s in GAME)

    def note(stem, scene, bound, message):
        if stem in table:
            row = table[stem]
            row["peak"] = max(row["peak"], bound)
            row["runtime"][scene] = message

    for stem, trunk, key in (("C38-C40_tree_round", "T01_tree_trunk", "圆树"),
                             ("C39_tree_b", "T02_pine_trunk", "松树")):
        for scene in ("Title", "HomeIsland", "Town", "Expedition"):
            n = 120 if scene == "Expedition" else table.get(stem, {}).get("baked", {}).get(scene, 0)
            count = f"≤{n}" if scene == "Expedition" else str(n)
            note(stem, scene, n, f"{key} {count} 处，树冠替换成功后原网格退场")
            note(trunk, scene, n, f"替换同一批{key}，最多 {n} 份树干；另加程序叶卡")
    for scene in ("Title", "HomeIsland", "Town", "Expedition"):
        n = 80 if scene == "Expedition" else table.get("C41_bush", {}).get("baked", {}).get(scene, 0)
        note("C41_bush", scene, n, f"≤{n} 处，树冠替换成功后只绘制程序叶卡")
    note("C29_fence", "HomeIsland", 20, "扩建后隐藏 1 段门，20 → 19")
    note("C40_shrub_leafy", "HomeIsland", 5, "扩建后隐藏地块内 4 株，5 → 1")
    note("C40_shrub_leafy", "Expedition", 80, "草资源，0–80 株，与其余资源争用最多 20 簇")
    note("C42_thorn", "Expedition", 8, "奖励箱周围 0–8 株，清理后减少")
    note("C08_chest", "Expedition", 3, "正常生成 1–3 箱（含奖励箱）；当前不可读模型保留，另加活动盖")
    note("C09_chest_open", "Expedition", 0, "已注册，开箱由 C08 与 ChestProp 呈现，未实例化 C09")
    note("C13_dock", "Expedition", 1, "1 个；当前走场景绑定 dockPrefab，库内没有 dock")
    note("C05_airship", "Expedition", 1, "降落点 1 艘")
    note("C43_fog_spirit", "Expedition", 3, "夜间怪物上限 3")
    # One fire per occupied cell, persists after burning out. Only some cells
    # are walkable: 40 × 30 is a deliberately loose hard bound for a valid save.
    note("C15_campfire_lit", "Expedition", 40 * 30, "存档每堆 1 个；无固定件数上限，整张地图 1,200 格")
    note("C14_lamp", "Expedition", 0, "当前码头已绑定；仅库和 dockPrefab 均缺失时备用码头 +1")
    for stem, size in FURN_CELLS.items():
        note(stem, "House", 88 // size, f"存档摆件，每件占 {size} 格，单种 ≤{88 // size}，八类共用 88 格")
    for stem in ("T01_axe", "T02_pickaxe", "T03_hoe", "T04_can", "T05_net"):
        note(stem, "HomeIsland", 1, "对应工具动作最多同时持 1 件")
        if stem in ("T01_axe", "T02_pickaxe", "T05_net"):
            note(stem, "Expedition", 1, "对应工具动作最多同时持 1 件")
    note("C40_shrub_leafy", "Gale", 3, "战斗场边缘 0–3 株，取决于岛缘")
    for stem, n in (("C38-C40_tree_round", 1), ("T01_tree_trunk", 1), ("C41_bush", 2)):
        note(stem, "Gale", n, f"战斗远景岛 {n} 处，服从同一树冠替换")
    for row in table.values():
        row["halve"] = row["peak"] > 10
    return {stem: table[stem] for stem in requested}


def _fbx_vertices(path, referenced=False):
    """Unity mesh-local vertices of a P13 FBX. Its root has the import turn."""
    data = path.read_bytes()
    if not data.startswith(b"Kaydara FBX Binary  \0"):
        raise ValueError(f"Expected binary FBX: {path}")
    version, = struct.unpack_from("<I", data, 23)
    header = struct.Struct("<QQQB" if version >= 7500 else "<IIIB")
    arrays = {}
    tags = {b"Vertices", b"PolygonVertexIndex"} if referenced else {b"Vertices"}

    def visit(start, end):
        while start + header.size <= end:
            stop, _, prop_bytes, name_len = header.unpack_from(data, start)
            if not stop:
                break
            name_pos = start + header.size
            val = name_pos + name_len
            tag = data[name_pos:val]
            if tag in tags:
                kind = chr(data[val])
                n, encoded, size = struct.unpack_from("<III", data, val + 1)
                payload = data[val + 13:val + 13 + size]
                if encoded:
                    payload = zlib.decompress(payload)
                if not n or tag in arrays:
                    raise ValueError(f"Expected one nonempty static mesh: {path}")
                arrays[tag] = kind, payload
            visit(val + prop_bytes, stop - header.size)
            start = stop

    visit(27, len(data))
    kind, data = arrays[b"Vertices"]
    points = [(x,y,-z) for x,y,z in struct.iter_unpack("<"+kind*3, data)]
    if referenced:
        kind, data = arrays[b"PolygonVertexIndex"]
        indices = [i for (i,) in struct.iter_unpack("<"+kind, data)]
        used = {i if i >= 0 else -1-i for i in indices}
        triangles = len(indices) - 2*sum(i < 0 for i in indices)
        return [points[i] for i in sorted(used)], triangles
    return points


def _fbx_bounds(path):
    points = _fbx_vertices(path)
    return tuple(map(min,zip(*points))), tuple(map(max,zip(*points)))


def _vector(doc, name):
    body = re.search(rf"^  {re.escape(name)}: \{{([^}}]+)\}}", doc, re.M)[1]
    return tuple(float(n) for n in re.findall(r"[xyzw]: ([-+.\deE]+)", body))


def _orient(q, point):
    # Unit quaternion acting on a column vector, using two cross products.
    x, y, z, w = q
    a, b, c = point
    tx, ty, tz = 2*(y*c - z*b), 2*(z*a - x*c), 2*(x*b - y*a)
    return (a + w*tx + y*tz - z*ty, b + w*ty + z*tx - x*tz,
            c + w*tz + x*ty - y*tx)


def _point(trs, p):
    pos, rot, scale = trs
    rotated = _orient(rot, tuple(x*s for x, s in zip(p, scale)))
    return tuple(x+t for x, t in zip(rotated, pos))


def _corners(lo, hi):
    return product(*zip(lo, hi))


def _camera_counts(docs, guids, files, bounds, aspect, world_boxes=None, placements=None):
    transforms = {}
    by_object = {}
    objects = {}
    for cls, obj, doc in docs:
        if cls == 1:
            objects[obj] = doc
        if cls == 4 and "  m_LocalRotation:" in doc:
            go = _ref(doc, "m_GameObject")
            by_object[go] = obj
            transforms[obj] = (_ref(doc, "m_Father"), go, (
                _vector(doc, "m_LocalPosition"), _vector(doc, "m_LocalRotation"), _vector(doc, "m_LocalScale")))

    @lru_cache(maxsize=None)
    def ancestors(parent):
        if not parent:
            return ()
        grandparent, go, trs = transforms[parent]
        if "  m_IsActive: 1\n" not in objects[go]:
            raise ValueError("Inactive prop parent: separate the snapshot from potential occurrences")
        return (trs,) + ancestors(grandparent)

    selected = Counter()
    cameras = [doc for cls, _, doc in docs if cls == 20 and "  m_Enabled: 1\n" in doc]
    if len(cameras) != 1:
        raise ValueError(f"Expected one enabled camera, found {len(cameras)}")
    cam = cameras[0]
    cam_parent, _, (pos, q, camera_scale) = transforms[by_object[_ref(cam, "m_GameObject")]]
    if cam_parent or camera_scale != (1, 1, 1) or "  orthographic: 0\n" not in cam:
        raise ValueError("The P13 sample expects a root perspective camera at unit scale")
    mask = re.search(r"m_CullingMask:\n    serializedVersion: \d+\n    m_Bits: (\d+)", cam)
    if not mask or int(mask[1]) != 0xffffffff:
        raise ValueError("The P13 camera samples have all layers enabled")
    def camera_float(field):
        return float(re.search(rf"^  {field}: ([-.\dEe+]+)$", cam, re.M)[1])
    near, far = camera_float("near clip plane"), camera_float("far clip plane")
    ty = math.tan(math.radians(camera_float("field of view")) / 2)
    tx = ty * aspect
    inv = (-q[0], -q[1], -q[2], q[3])
    for stem, doc in _prefabs(docs, guids):
        attrs = {}
        transform_ids = set()
        for target, k, val in OVERRIDE.findall(doc):
            if k in ("m_IsActive", "m_Enabled", "m_Layer", "m_ForceRenderingOff", "m_Mesh"):
                raise ValueError(f"Check renderer overrides on {stem}: {k}")
            if k.startswith(("m_LocalPosition.", "m_LocalRotation.", "m_LocalScale.")):
                attrs[k] = float(val)
                transform_ids.add(target)
        if len(transform_ids) != 1:
            raise ValueError(f"Expected a single transformed FBX node: {stem}")
        trs = tuple(tuple(attrs[f"{name}.{axis}"] for axis in axes) for name, axes in (
            ("m_LocalPosition", "xyz"), ("m_LocalRotation", "xyzw"), ("m_LocalScale", "xyz")))
        chain = (trs,) + ancestors(_ref(doc, "m_TransformParent"))
        if placements is not None:
            placements.append(chain)
        if stem not in bounds:
            bounds[stem] = _fbx_bounds(files[stem])
        world = list(_corners(*bounds[stem]))
        for transform in chain:
            world = [_point(transform, p) for p in world]
        # Unity culls *world-axis-aligned* Renderer.bounds. Culling the
        # oriented FBX box here would discard some edge-of-frustum instances.
        lo, hi = (tuple(f(coords) for coords in zip(*world)) for f in (min, max))
        if world_boxes is not None:
            world_boxes.append((stem, tuple((a+b)/2 for a,b in zip(lo,hi)),
                                tuple((b-a)/2 for a,b in zip(lo,hi))))
        checks = []
        for w in _corners(lo, hi):
            x, y, z = _orient(inv, tuple(v-t for v, t in zip(w, pos)))
            checks.append((z-near, far-z, z*tx+x, z*tx-x, z*ty+y, z*ty-y))
        if all(max(axis) >= 0 for axis in zip(*checks)):
            selected[stem] += 1
    return selected


FOLIAGE = {
    "C38-C40_tree_round": ("tree", "T01_tree_trunk"),
    "C39_tree_b": ("pine", "T02_pine_trunk"),
    "C41_bush": ("bush", None),
}


def crown_limits(root):
    """Triangles per generated crown. Forking and path pruning can only lower
    the broadleaf count. Pine and bush counts are fixed for these JSON specs.
    TreeCanopy.cs 152–215, 225–272: each painted card is a quad.
    """
    out = {}
    for kind, _ in FOLIAGE.values():
        spec = json.loads(_text(Path(root) / f"unity/Assets/Resources/Trees/{kind}_canopy.json"))
        clumps = [(c["c"][1], c["r"]) for c in spec["clusters"]]
        low, high = min(y for y, _ in clumps), max(y for y, _ in clumps)
        cards = 15 if kind == "tree" else 0  # Three twig tips, five cards each.
        if kind == "pine":
            high = max(high + .08, spec["height"] * .86)
            clumps.append((high, .12))
        for y, radius in clumps:
            density = 54 if kind == "pine" else 30
            if kind == "pine":
                up = min(1, max(0, (y-low) / (high-low)))
                radius *= 1.15 - .4 * up
            cards += max(14, min(72, round(density * (radius/.17)**2)))
        out[kind] = 2 * cards
    return out


def _total(counts, costs):
    return sum(n * costs[stem] for stem, n in counts.items() if n)


def _live_costs(costs, crowns):
    return {**costs, **{stem: crowns[kind] + (costs[trunk] if trunk else 0)
                       for stem, (kind, trunk) in FOLIAGE.items()}}


def projection(root, before, after):
    """Return {scene: {'sample': metrics, 'all': metrics}}. One drawn-copy
    count per source mesh, one source mesh per checked FBX. 'new' estimates
    the saved report stage; foliage_new additionally models the runtime swaps.
    Both keep known character/other mesh costs fixed. Grass is separate.
    'all' is the complete baked eligible set, hence an angle-independent bound
    for that stage. Pass a full before ledger; after may omit unmodified FBXs.
    """
    root = Path(root)
    costs = {**before, **after}
    if set(after) - set(before):
        raise ValueError("A candidate is missing its source triangle count")
    files = _models(root, tuple(before))
    guids = _guids(files)
    crowns = crown_limits(root)
    live_before, live_after = _live_costs(before, crowns), _live_costs(costs, crowns)
    report = json.loads(_text(root / "art/raw/perf/perf_report.json"))
    bounds, result = {}, {}
    for s in report["scenes"]:
        if s["name"] not in GAME:
            continue
        docs = _documents(root, s["name"])
        snap = s["snapshots"][-1]  # Report stage with grass built and orbit snapped, where applicable.
        cam = next(c for c in snap["cameras"] if c["enabled"])
        world = Counter(k for k, _ in _prefabs(docs, guids))
        visible = _camera_counts(docs, guids, files, bounds, cam["aspect"])
        result[s["name"]] = {}
        for stage, count, geom in (("all", world, snap["eligible"]), ("sample", visible, cam["geometry"])):
            old_props = _total(count, before)
            rest = geom["meshTriangles"] - old_props
            skins, grass = geom["skinnedTriangles"], geom["grassTriangles"]
            if not 0 <= rest <= snap["eligible"]["meshTriangles"] - _total(world, before):
                raise ValueError(f"FBX and Unity geometry disagree in {s['name']} / {stage}")
            new_props = _total(count, costs)
            base = rest + skins
            result[s["name"]][stage] = {
                "counts": dict(sorted(count.items())), "old_fbx": old_props, "new_fbx": new_props,
                "other_regular": rest, "skins": skins, "grass": grass,
                "old": base + old_props, "new": base + new_props, "saving": old_props - new_props,
                "foliage_old": base + _total(count, live_before),
                "foliage_new": base + _total(count, live_after),
                "crowns": sum(count[stem] * crowns[k] for stem, (k, _) in FOLIAGE.items()),
            }
    return result


def expedition_samples(root, before, after):
    """Price each fresh-island parity fixture. These totals are the FBX and
    crown subset over the entire island, not a complete scene or a viewport.
    """
    root = Path(root)
    fixture = json.loads(_text(root / "unity/Assets/Tests/EditMode/Data/parity_ref.json"))
    crowns = crown_limits(root)
    old, new = _live_costs(before, crowns), _live_costs({**before, **after}, crowns)
    samples = []
    for case in fixture["islands"]:
        parts = case["line"].split("|")
        seed = int(parts[0])  # Effective seed, after generation retries.
        count = Counter({"C05_airship": 1, "C13_dock": 1, "C08_chest": parts[10].count("@"),
                         "C42_thorn": parts[13].count("@")})
        for ident, kind in re.findall(r"(r\d+):(\w+)@", parts[11]):
            if kind == "tree":
                h = seed * 31
                for c in ident:
                    h = h * 131 + ord(c)
                count["C39_tree_b" if (h & 0x7fffffff) % 3 == 0 else "C38-C40_tree_round"] += 1
            elif kind in ("bush", "grass"):
                count["C41_bush" if kind == "bush" else "C40_shrub_leafy"] += 1
        samples.append({"requested_seed": case["seed"], "seed": seed, "counts": dict(count),
                        "old": _total(count, old), "new": _total(count, new)})
    return samples


def _upright_bounds(path):
    lo, hi = _fbx_bounds(path)
    return (lo[0], -hi[2], lo[1]), (hi[0], -lo[2], hi[1])


def _crown_envelope(root, model):
    # Include all three silhouettes and all path-pruning directions, retaining
    # Unity's billboard padding. World AABBs can therefore admit edge objects
    # that the exact random crown / current form would discard.
    kind, _ = FOLIAGE[model]
    spec = json.loads(_text(root / f"unity/Assets/Resources/Trees/{kind}_canopy.json"))
    h = spec["height"]
    centres = [tuple(c["c"]) for c in spec["clusters"]]
    radius = max(c["r"] for c in spec["clusters"])
    expand = (0, 0, 0)
    if kind == "tree":
        # All three twigs and seven branch endpoints (TreeCanopy.cs 25–34).
        centres += [(-.28*h, .41*h, -.43*h), (.35*h, .74*h, .29*h)]
        expand = (.23*h*.8, .105*h, .23*h*.6)
    if kind == "pine":
        top = max(y for _, y, _ in centres)
        centres += [(0, max(top + .08, h * .86), 0)]
        centres = [(1.55*x, y, 1.55*z) for x, y, z in centres]
        radius *= 1.15
    # Maximum random displacement and half-diagonal of the largest painted
    # card. Twig radii are smaller than the largest primary broadleaf clump.
    card_factor = {"tree": 2.1, "pine": 1.7, "bush": 1.5}[kind]
    pad = radius * (1.03 + 1.25 * card_factor * math.sqrt(.5)) + .05
    return tuple(min(v) - m - pad for v, m in zip(zip(*centres), expand)), tuple(
        max(v) + m + pad for v, m in zip(zip(*centres), expand))


def _placed_bounds(source, live, tx, ty, up, size, fit_height, yaw, sink):
    # Place centres X/Z on the tile and puts the source bottom at up + sink.
    # If foliage replaces the mesh, the original fit/pivot still applies.
    c, s = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    def turned(box):
        lo, hi = box
        centre = tuple((a+b)/2 for a,b in zip(lo,hi))
        ex, ey, ez = ((b-a)/2 for a,b in zip(lo,hi))
        x,y,z = centre
        return ((c*x+s*z, y, -s*x+c*z),
                (abs(c)*ex+abs(s)*ez, ey, abs(s)*ex+abs(c)*ez))
    base, (rx, ry, rz) = turned(source)
    current, radii = turned(live)
    scale = size / (2 * (ry if fit_height else max(rx, rz)))
    return ((tx + .5 + scale*(current[0]-base[0]), up + sink + scale*(current[1]-base[1]+ry),
             -(ty + .5) + scale*(current[2]-base[2])), tuple(scale*v for v in radii))


def _relative_hash(seed, ident):
    h = seed * 31
    for c in ident:
        h = h * 131 + ord(c)
    return h & 0x7fffffff


def _reachable(usable, start):
    reachable = {start}
    queue = deque([start])
    while queue:
        x,y = queue.popleft()
        for pos in ((x-1,y),(x+1,y),(x,y-1),(x,y+1)):
            if pos in usable and pos not in reachable:
                reachable.add(pos)
                queue.append(pos)
    return reachable


def house_door_furniture(root, before, after):
    """Test all 88 permitted single-tile placements and both saved rotations
    in the House report's doorway camera. Return FBX-only contributions.
    """
    root = Path(root)
    costs = {**before, **after}
    # FurnitureKit.Models gives the fitted dimension, axis and authored facing.
    placement = {"C21_furn_chair": (.95, True, 90), "C23_furn_plant": (.9, True, 90),
                 "C25_furn_lamp": (1.6, True, 90), "C26_furn_chime": (1.45, True, 90),
                 "C27_furn_horse": (.92, False, 0)}
    files = _models(root, placement)
    boxes = {k: _upright_bounds(path) for k,path in files.items()}
    docs = _documents(root, "House")
    cam = next(d for cls,_,d in docs if cls == 20)
    target = _ref(cam, "m_GameObject")
    transform = next(d for cls,_,d in docs if cls == 4 and "  m_LocalPosition:" in d
                     and _ref(d, "m_GameObject") == target)
    eye,q = _vector(transform, "m_LocalPosition"),_vector(transform, "m_LocalRotation")
    right,up,front = (_orient(q,unit) for unit in ((1,0,0),(0,1,0),(0,0,1)))
    ty = math.tan(math.radians(float(re.search(r"field of view: (\S+)", cam)[1])) / 2)
    reserved = {(0,0),(1,0),(0,1),(1,1),(5,7),(6,7),(5,6),(6,6)}
    counts,mixed = Counter(),0
    for y in range(8):
        for x in range(12):
            if (x,y) in reserved:
                continue
            best_cell = 0
            for k,(size,fit,yaw) in placement.items():
                for turn in (0,90):
                    centre,extents = _placed_bounds(boxes[k], boxes[k], x+1, y+1, 0, size, fit, yaw+turn, 0)
                    delta = tuple(c-t for c,t in zip(centre,eye))
                    depth = sum(f*d for f,d in zip(front,delta))
                    reach = sum(abs(f)*e for f,e in zip(front,extents))
                    if depth + reach < .1 or depth - reach > 600:
                        continue
                    visible = True
                    for axis,t in ((right,ty*4/3),(up,ty)):
                        for sign in (-1,1):
                            plane = tuple(f*t + sign*a for f,a in zip(front,axis))
                            if sum(p*d + abs(p)*e for p,d,e in zip(plane,delta,extents)) < 0:
                                visible = False
                    if visible:
                        counts[k] += 1
                        best_cell = max(best_cell,costs[k])
                        break
            mixed += best_cell
    return dict(counts),mixed


def _island_view_inputs(fields, boxes, live_boxes):
    seed = int(fields[0])
    landing = tuple(map(int, fields[5][1:].split(",")))
    ship = tuple(map(int, fields[6][1:].split(",")))
    land, water = fields[7].split("/"), fields[8].split("/")
    usable = {(x,y) for y,row in enumerate(land) for x,v in enumerate(row)
              if v == "1" and water[y][x] == "0"}
    targets = {landing}
    objects = []

    def place(stem, x, y, size, height, yaw, up=0):
        sink = -.052 * size if stem == "C38-C40_tree_round" else 0
        centre, extents = _placed_bounds(boxes[stem], live_boxes.get(stem, boxes[stem]),
                                         x, y, up, size, height, yaw, sink)
        objects.append((stem, centre, extents))

    for ident, kind, x, y in re.findall(r"(r\d+):(\w+)@(\d+),(\d+)", fields[11]):
        x, y = int(x), int(y)
        if kind != "grass":
            usable.discard((x,y))
        h = _relative_hash(seed, ident)
        if kind == "tree":
            pine = h % 3 == 0
            size = (3.4 if pine else 2.8) * (.85 + h % 30 / 100)
            place("C39_tree_b" if pine else "C38-C40_tree_round", x, y, size, True, h % 360)
        elif kind in ("grass", "bush"):
            place("C40_shrub_leafy" if kind == "grass" else "C41_bush", x, y,
                  .55 if kind == "grass" else .95, True, h % 360)
    for x,y,bonus in re.findall(r"c\d+@(\d+),(\d+)(b?)", fields[10]):
        x,y = int(x),int(y)
        usable.discard((x,y))
        targets.update(((x-1,y),(x+1,y),(x,y-1),(x,y+1)))
        place("C08_chest", x, y, 1.05 if bonus else .85, False, 90)
    for ident,x,y in re.findall(r"(t\d+)@(\d+),(\d+)", fields[13]):
        x,y = int(x),int(y)
        usable.discard((x,y))
        place("C42_thorn", x, y, .95, True, _relative_hash(seed, ident) % 360)
    place("C13_dock", ship[0], ship[1]+.9, 3.1, False, 90, -.35)
    place("C05_airship", ship[0]+2.35, ship[1]+1.25, 3.2, False, 90, .35)
    targets.update((int(x),int(y)) for x,y in re.findall(r"k\d+@(\d+),(\d+)", fields[9]))
    targets.update((x,y) for x,y in usable if x % 4 == 0 and y % 4 == 0)
    return sorted(targets & _reachable(usable, landing)), objects, landing


def _foliage_boxes(root, upright):
    live = {}
    for stem, (_, trunk) in FOLIAGE.items():
        lo, hi = _crown_envelope(root, stem)
        if trunk:
            tlo, thi = upright[trunk]
            lo, hi = tuple(map(min,lo,tlo)), tuple(map(max,hi,thi))
        live[stem] = (lo,hi)
    return live


def expedition_views(root, before, after):
    """Orbit-camera sweep of fresh-island fixture coordinates (NumPy, bundled
    with Blender). Costs include runtime crowns and trunks, original-size fit.
    Distances outside the authored controls are reported separately.
    """
    root = Path(root)
    fixture = json.loads(_text(root / "unity/Assets/Tests/EditMode/Data/parity_ref.json"))
    stems = set(FOLIAGE) | {"C40_shrub_leafy", "C42_thorn", "C08_chest", "C05_airship", "C13_dock",
                            "T01_tree_trunk", "T02_pine_trunk"}
    boxes = {k: _upright_bounds(p) for k,p in _models(root, stems).items()}
    live_boxes = _foliage_boxes(root, boxes)
    crowns = crown_limits(root)
    previous, next_costs = _live_costs(before, crowns), _live_costs({**before, **after}, crowns)
    def cases():
        for item in fixture["islands"]:
            fields = item["line"].split("|")
            yield (item["seed"], int(fields[0]), *_island_view_inputs(fields, boxes, live_boxes))
    return _orbit_views(cases(), previous, next_costs)


def saved_island_views(root, before, after):
    """Home/Town oracle uses scene transforms and the serialized walk/block
    masks. Scan every centre reachable from the authored player spawn.
    """
    root = Path(root)
    files = _models(root, tuple(before))
    guids = _guids(files)
    trunks = {t: _upright_bounds(files[t]) for _,t in FOLIAGE.values() if t}
    # Return upright envelopes to the FBX mesh-local system used by baked TRS.
    bounds = {stem: ((lo[0],lo[2],-hi[1]), (hi[0],hi[2],-lo[1]))
              for stem,(lo,hi) in _foliage_boxes(root, trunks).items()}
    crowns = crown_limits(root)
    previous,nxt = _live_costs(before,crowns),_live_costs({**before, **after},crowns)
    results = {}
    for scene in ("HomeIsland","Town"):
        docs = _documents(root,scene)
        objects = []
        _camera_counts(docs, guids, files, bounds, 4/3, objects)
        walk = next(d for typ,_,d in docs if typ == 114 and "::Lingmu.World.IslandWalkMap" in d)
        cols = int(re.search(r"^  cols: (\d+)",walk,re.M)[1])
        rows = int(re.search(r"^  rows: (\d+)",walk,re.M)[1])
        def grid(prop):
            cells = bytes.fromhex(re.search(rf"^  {prop}: ([0-9a-f]+)",walk,re.M)[1])
            if len(cells) != cols*rows:
                raise ValueError(f"Incomplete {scene} {prop} mask")
            return cells
        land,blocked = grid("land"),grid("blocked")
        usable = {(i % cols,i//cols) for i,flag in enumerate(land) if flag and not blocked[i]}
        orb = next(d for typ,_,d in docs if typ == 114 and "::Lingmu.Player.OrbitCamera" in d)
        target = _ref(orb, "target")
        trs = next(d for typ,num,d in docs if typ == 4 and num == target)
        px,_,pz = _vector(trs,"m_LocalPosition")
        start = (math.floor(px), math.floor(-pz))
        if start not in usable:
            raise ValueError(f"Authored spawn is blocked in {scene}: {start}")
        stations = sorted(_reachable(usable,start))
        results[scene] = _orbit_views([(None,None,stations,objects,start)], previous, nxt)
    return results


def _orbit_views(cases, previous, next_costs):
    import numpy as np

    result = {k: {"n": 0, "old": 0, "new": 0} for k in ("landing", "play", "stress")}
    result["stations"] = 0
    corner_signs = np.array(list(product((-1,1), repeat=3)))
    for requested_seed, effective_seed, points, objects, landing in cases:
        result["stations"] += len(points)
        costs = np.array([[previous[k],next_costs[k]] for k,_,_ in objects], dtype=np.int64)
        centres = np.array([xyz for _,xyz,_ in objects])
        extents = np.array([e for _,_,e in objects])
        corners = centres[:,None,:] + extents[:,None,:] * corner_signs
        # Broadleaf counts vary with silhouette/pruning. Count only its trunk
        # in the fully contained subset. Pine and bush crowns have fixed counts.
        lower_costs = np.array([next_costs["T01_tree_trunk"] if k == "C38-C40_tree_round"
                                else next_costs[k] for k,_,_ in objects], dtype=np.int64)
        eyes = np.array([(x+.5,1.0833334,-(y+.5)) for x,y in points])
        delta = centres[None,:,:] - eyes[:,None,:]

        def record(key, sums, subset=None):
            rec = result[key]
            rec["n"] += len(sums)
            rec["old"] = max(rec["old"], int(sums[:,0].max()))
            idx = int(np.argmax(sums[:,1]))
            if int(sums[idx,1]) > rec["new"]:
                point_idx = idx if subset is None else subset
                rel = corners - (eyes[point_idx] - distance*front)
                z,cx,cy = rel @ front, rel @ right, rel @ up
                contained = np.all((z >= .1) & (z <= 600) & (abs(cx) <= ty*aspect*z) & (abs(cy) <= ty*z), axis=1)
                rec.update(new=int(sums[idx,1]), old_same_view=int(sums[idx,0]), seed=effective_seed,
                           requested_seed=requested_seed, tile=points[point_idx], yaw=yaw, pitch=pitch,
                           metres=distance, aspect=aspect, contained_lower=int(lower_costs[contained].sum()))

        # AABB support along each inward frustum plane. Relative to the look
        # point, changing orbit distance adds that distance only to depth.
        ty = math.tan(math.radians(25))
        for yaw in (i*22.5 for i in range(16)):
            a = math.radians(yaw)
            right = np.array([math.cos(a), 0, math.sin(a)])
            for pitch in (.2, .34, .95):
                cp,sp = math.cos(pitch),math.sin(pitch)
                front = np.array([-math.sin(a)*cp, -sp, math.cos(a)*cp])
                up = np.cross(front,right)
                depth = delta @ front
                # Test extrema against both side-planes per axis; solve each
                # inequality for the minimum orbit distance to admit the box.
                def required(axis, tangent):
                    plus,minus = front*tangent + axis,front*tangent - axis
                    return np.maximum((-(delta@plus) - extents@abs(plus)) / tangent,
                                      (-(delta@minus) - extents@abs(minus)) / tangent)
                first = np.maximum(.1-depth-extents@abs(front), required(up,ty))
                last = 600-depth+extents@abs(front)
                for aspect in (4/3, 20/9):
                    minimum = np.maximum(first, required(right, ty*aspect))
                    for distance in (3.6, 6.875, 8., 11., 14.):
                        visible = (minimum <= distance) & (distance <= last)
                        sums = visible @ costs
                        record("stress" if distance == 14 else "play", sums)
                        if yaw == 0 and pitch == .34 and distance == 6.875 and aspect == 4/3:
                            row = points.index(landing)
                            record("landing", sums[row:row+1], row)
    return result


def _home_ground(docs, in_view):
    """Rebuild the land mask and count guaranteed top cells and cliff strips."""
    import numpy as np

    walk = next(d for cls,_,d in docs if cls == 114 and "::Lingmu.World.IslandWalkMap" in d)
    cols,rows = (int(re.search(rf"^  {field}: (\d+)",walk,re.M)[1]) for field in ("cols","rows"))
    land = np.frombuffer(bytes.fromhex(re.search(r"^  land: ([0-9a-f]+)",walk,re.M)[1]),dtype=np.uint8).reshape(rows,cols)
    ground = next(d for cls,_,d in docs if cls == 114 and "::Lingmu.World.IslandTerrain" in d)
    go = _ref(ground,"m_GameObject")
    tr = next(d for cls,_,d in docs if cls == 4 and "  m_LocalPosition:" in d and _ref(d,"m_GameObject") == go)
    if (_ref(tr,"m_Father") or _vector(tr,"m_LocalPosition") != (0,0,0) or
            _vector(tr,"m_LocalRotation") != (0,0,0,1) or _vector(tr,"m_LocalScale") != (1,1,1) or
            "  preset: home\n" not in ground or "  m_Enabled: 1\n" not in ground):
        raise ValueError("Home ground transform or preset changed")
    # IslandTerrain.BuildMask, 8x8 samples/land tile and a nine-sample blur.
    y,x = np.nonzero(land)
    hard = np.zeros((rows*8,cols*8),dtype=np.uint8)
    for dy,dx in product(range(-6,6),repeat=2):
        if (dy+.5)**2 + (dx+.5)**2 <= (.74*8)**2:
            py,px = y*8+4+dy, x*8+4+dx
            keep = (py>=0)&(py<rows*8)&(px>=0)&(px<cols*8)
            hard[py[keep],px[keep]] = 1
    pad = np.pad(hard,1,mode="edge")
    mask = sum(pad[j:j+rows*8,i:i+cols*8] for i,j in product(range(3),repeat=2)) / 9
    top_cells = mask.reshape(rows*4,2,cols*4,2).mean((1,3)) >= .15
    # CutDockLip preserves every bilinear footprint supporting an authored
    # land tile. Ignore all other mesh cells even when they would add faces.
    interiors = np.repeat(np.repeat(land,4,axis=0),4,axis=1).astype(bool)
    if not top_cells[interiors].all() or not land[28,17]:
        raise ValueError("Authored ground does not cover all sampled land cells")
    top = int(interiors.sum())*2
    # A real Top vertex is at this land-tile centre. Home has no pond;
    # BakeHeights bounds its elevation to +/-0.08 m.
    if not in_view(np.array([[17.5,-.08,-28.5],[17.5,.08,-28.5]])).all():
        raise ValueError("Top renderer lacks its in-frustum witness")
    contour = np.pad(mask[::2,::2],1)
    v = contour > .5
    cases = 8*v[:-1,:-1] + 4*v[:-1,1:] + 2*v[1:,1:] + v[1:,:-1]
    segments = int(np.sum((cases!=0)&(cases!=15)) + np.sum((cases==5)|(cases==10)))
    # Each horizontal threshold crossing is an endpoint of a real strip.
    # Its top-ring offset and possible dock-notch shift sum to <0.60 m.
    j,i = np.nonzero(v[:,:-1] != v[:,1:])
    t = (.5-contour[j,i]) / (contour[j,i+1]-contour[j,i])
    cx,cz = ((i-1+t)*2+.5)/8, -((j-1)*2+.5)/8
    probes = np.stack([np.stack((cx+dx,np.full(len(i),-.006),cz+dz),axis=1)
                       for dx,dz in product((-.6,.6),repeat=2)],axis=1)
    if not in_view(probes).all(axis=1).any():
        raise ValueError("Cliff renderer lacks its in-frustum witness")
    return int(land.sum()),top,segments,segments*10


def home_fixed_view(root, stems):
    """Mesh-triangle lower bound for an authored Home orbit, using the FBXs on disk."""
    import numpy as np

    root = Path(root)
    docs = _documents(root,"HomeIsland")
    source = _models(root,stems)
    candidates = {f.stem:f for f in (root/"art/raw/decimate/Props").glob("*/*.fbx")}
    files = {k:candidates.get(k,p) for k,p in source.items()}
    costs = {}
    @lru_cache(maxsize=None)
    def mesh(key):
        points,costs[key] = _fbx_vertices(files[key], referenced=True)
        return np.array(points)
    crowns = crown_limits(root)
    trunks = {t:_upright_bounds(files[t]) for _,t in FOLIAGE.values() if t}
    for t in trunks:
        mesh(t)
    bounds = {stem: ((lo[0],lo[2],-hi[1]),(hi[0],hi[2],-lo[1]))
              for stem,(lo,hi) in _foliage_boxes(root,trunks).items()}
    boxes, transforms = [],[]
    _camera_counts(docs,_guids(source),files,bounds,4/3,boxes,transforms)
    # OrbitCamera.Place, centred on the unmoved tile (17, 28), neutral focus.
    front = np.array([0,-math.sin(.2),math.cos(.2)])
    right = np.array([1,0,0])
    up = np.cross(front,right)
    origin = np.array([17.5,1.0833334,-28.5])-11*front
    tangent = math.tan(math.radians(25))
    def in_view(points):
        relative = points-origin
        z = relative@front
        return ((z>=.1)&(z<=600)&(abs(relative@right)<=z*tangent*20/9)&(abs(relative@up)<=z*tangent))

    confirmed,partial = 0,[]
    for (stem,centre,extent),chain in zip(boxes,transforms):
        fully_inside = in_view(np.array(list(_corners(np.subtract(centre,extent),np.add(centre,extent))))).all()
        if stem in FOLIAGE:
            if fully_inside:
                kind,trunk = FOLIAGE[stem]
                confirmed += (costs[trunk] if trunk else 0) + (crowns[kind] if kind != "tree" else 0)
            continue
        vertices = mesh(stem)
        for trs in chain:
            pos = np.array(_point(trs,(0,0,0)))
            axes = np.array([_point(trs,axis) for axis in ((1,0,0),(0,1,0),(0,0,1))])-pos
            vertices = vertices@axes+pos
        inside = int(in_view(vertices).sum())
        if inside:
            if fully_inside:
                confirmed += costs[stem]
            else:
                partial.append((stem,inside,costs[stem]))
    land,top,segments,cliff = _home_ground(docs,in_view)
    total = confirmed + sum(n for _,_,n in partial) + top + cliff
    return {"contained":confirmed,"partial":partial,"land":land,"top":top,
            "segments":segments,"cliff":cliff,"total":total}


def markdown(root, before, after):
    """Chinese scene-budget section for the caller's report."""
    report = projection(root, before, after)
    crowns = crown_limits(root)
    rows = [
        "### 同一采样镜头与全场网格预算",
        "",
        "单位为三角面，包含报告中的蒙皮。普通网格按相机视锥计整件，草另列。候选列按新 FBX 重算，沿用旧相机与原包围盒，Unity 重导入后的边缘剔除可能变化。",
        "",
        "| 场景 | 原镜头 | 候选同镜头 | 减少 | 原镜头草（另计） | 原全场网格 | 候选全场网格 | 换树后的全场已知网格上界¹ |",
        "| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |",
    ]
    for scene in GAME:
        v, a = report[scene]["sample"], report[scene]["all"]
        rows.append(f"| {scene} | {v['old']:,} | {v['new']:,} | {v['saving']:,} | {v['grass']:,} | "
                    f"{a['old']:,} | {a['new']:,} | {a['foliage_new']:,} |")
    rows.extend([
        "",
        "¹ 全场把这一阶段所有可绘制网格一起算入，因此覆盖该阶段的任意镜头方向。末列进一步将 C38/C39 换为各自树干与叶卡、C41 换为叶卡，保留全场旧角色。"
        f"每棵圆树最多 {crowns['tree']:,} 面叶卡，松树 {crowns['pine']:,}，小灌木 {crowns['bush']:,}。"
        "实际游玩还受主角换模、伙伴、地块、存档和战斗画面影响。Title 的原相机在 Start 之前，Expedition 的原场景在生成整岛之前。",
        "",
        "| 旧相机 | 可见 FBX 数量 × 原/候选单件面数 | 其它普通网格 | 蒙皮 |",
        "| --- | --- | ---: | ---: |",
    ])
    for scene in ("HomeIsland", "Town", "House"):
        s = report[scene]["sample"]
        groups = "、".join(f"{k} ×{n}（{before[k]:,}/{after.get(k, before[k]):,}）" for k,n in s["counts"].items())
        rows.append(f"| {scene} | {groups} | {s['other_regular']:,} | {s['skins']:,} |")
    rows.extend([
        "",
        "按 .unity 的 m_SourcePrefab GUID 逐实例计数，ModelLibrary 库的 prefab 引用与场景内脚本字段另计。用源 FBX 局部边界、场景父子变换、落盘相机和报告宽高比重建世界轴对齐包围盒，再与六个视锥平面相交。"
        "候选同镜头 = 原镜头 − 可见原 FBX + 同批候选。家园的其它普通网格可拆成地形等生成网格 41,555 + 镜头内摆件 1,200。镇内对应 24,912 + 1,574。"
        "来源为 `Editor/PerfReport.cs:493–537`、`Editor/HomeIslandBuilder.cs:29–71`、`Editor/LingmuScenes.cs`（BuildTown、RopeBridge、Fence）、"
        "`Editor/SceneKit.cs:232–246,415–437`、`World/ModelLibrary.cs:16–40`、`World/Foliage.cs:36–55` 和 `World/TreeCanopy.cs:47–68,195–215,272`。",
    ])
    samples = expedition_samples(root, before, after)
    most = max(samples, key=lambda s: s["new"])
    vmin, vmax = min(s["new"] for s in samples), most["new"]
    omin, omax = min(s["old"] for s in samples), max(s["old"] for s in samples)
    example = "、".join(f"{k} ×{n}" for k, n in most["counts"].items() if n)
    costs = {**before, **after}
    # Per-item shadow quad, extra floor pool for a lamp, up to 22 rugs, three wall strips.
    # The full baked room still includes the rug that HouseArea hides at runtime.
    furnishing = max(88 // cells * (costs[stem] + 2 + (2 if stem == "C25_furn_lamp" else 0))
                     for stem, cells in FURN_CELLS.items())
    house = report["House"]["all"]["new"] + furnishing + 22*2 + 3*2
    town = report["Town"]["all"]["foliage_new"] + 3416 + 320
    # Max one resource type per cluster. Theoretical per-kind maxima cannot coexist.
    live = _live_costs(costs, crowns)
    cluster = max(6*live["C38-C40_tree_round"], 6*live["C39_tree_b"],
                  4*live["C40_shrub_leafy"], 4*live["C41_bush"])
    exp_limit = (20*cluster + 8*costs["C42_thorn"] + 3*costs["C08_chest"]
                 + costs["C13_dock"] + costs["C05_airship"])
    stations = expedition_views(root, before, after)
    saved_views = saved_island_views(root, before, after)
    door,door_tris = house_door_furniture(root, before, after)
    low,high = min(door.values()),max(door.values())
    door_count = f"每类均可见 {high}/88 件" if low == high else f"每类可见 {low}–{high}/88 件"
    rows.extend([
        "",
        "### 运行时场景",
        "",
        "家园和小镇从落盘玩家出生格出发，遍历可达、未阻挡的格子中心。每格扫描 16 个朝向、3 档俯角、4:3 和 20:9 两种画幅，正常缩放取 3.6、6.875、8、11 米。"
        "按未砍树、未扩建的摆设计入替换后的树干与程序叶卡。表末给出本次采样的保守合计，直接给其它普通网格与旧蒙皮预留整个场景的数量。"
        "树冠包围盒和整场预留都可能多算，超出目标需回到对应位置实测。",
        "",
        "| 场景 | 可达点 / 镜头数 | 峰值位置完整入镜道具下界 | 候选道具估算峰值 | 全场其它普通 / 旧蒙皮预留 | 采样保守合计 | 候选峰值位置 |",
        "| --- | ---: | ---: | ---: | ---: | ---: | --- |",
    ])
    for scene in ("HomeIsland", "Town"):
        group = saved_views[scene]
        v = group["play"]
        other, skins = report[scene]["all"]["other_regular"], report[scene]["all"]["skins"]
        rows.append(f"| {scene} | {group['stations']:,} / {v['n']:,} | {v['contained_lower']:,} | {v['new']:,} | "
                    f"{other:,} / {skins:,} | {v['new']+other+skins:,} | 格 {v['tile']}，朝向 {v['yaw']:g}°、"
                    f"俯角 {v['pitch']:g}、{v['metres']:g} m、{'4:3' if v['aspect'] < 2 else '20:9'} |")
    fixed = home_fixed_view(root, before)
    partial = "、".join(f"{k}（{v:,} 个已被面引用的顶点入镜，计 {t:,} 面）" for k,v,t in fixed["partial"])
    margin = fixed["total"] - 200000
    comparison = f"超过目标 {margin:,} 面" if margin > 0 else f"相距 {-margin:,} 面"
    rows.extend([
        "",
        f"**家园固定镜头的已知下界为 {fixed['total']:,} 面，{comparison}。** "
        "在未扩建、未砍树的格 (17, 28)，朝向 0°、俯角 0.20 弧度、11 米、20:9、垂直视场 50°。"
        f"落盘候选中，包围盒完整入镜的道具保守计 {fixed['contained']:,} 面，圆树仅计树干。"
        f"另外逐点核验世界坐标，找到部分入镜的 {partial}。每个有顶点入镜的道具只计一次。",
        "",
        f"岛顶与崖壁各用一个 Renderer。重建保存的 {fixed['land']} 个陆地格和地形掩码，"
        f"每格至少 4×4 个小格、每个小格 2 面，岛顶至少 {fixed['top']:,} 面。"
        f"崖壁轮廓 {fixed['segments']} 段，每段至少 5 条四边形，合计 {fixed['cliff']:,} 面。"
        "各自都有实际入镜的顶点，按 PerfReport 的视锥内整件计数。这个下界排除了角色、草、额外岸石和营地细节；"
        "相机避障、动态淡出及最终 GPU 提交仍需实机验证。"
        "来源为 `World/IslandTerrain.cs:203–212,252–275,885–893,922–933,1048–1107,1163–1174` "
        "与 `Player/OrbitCamera.cs:71–109`。",
    ])
    rows.extend([
        "",
        f"远征用 {len(samples)} 个种子的真实坐标重建初访岛。在可达干地每隔 4 格取点，再补登陆点、营地和可通行的宝箱相邻格，共 {stations['stations']:,} 个角色位置。"
        "每处测试 16 个朝向、俯角 0.20/0.34/0.95 弧度、4:3 与 20:9 横屏、50° 垂直视场。可操作距离取 3.6、6.875、8、11 米，14 米另作压力测试。"
        "圆树、松树、灌木按实际种子、尺寸、朝向与替换后树干/叶冠计。其它已知 FBX 使用缩放后的包围盒；叶冠按各形态可能占到的最大范围和叶卡边距放宽。"
        "镜头采用常规自由环绕，忽略碰撞拉近、遮挡、码头自动取景和角色高度微调。",
        "",
        "| 远征镜头 | 镜头数 | 原道具估算峰值 | 峰值位置完整入镜道具下界 | 候选道具估算峰值 | 距 200,000 面余量 | 候选峰值可复查位置（请求种子 → 实际种子） |",
        "| --- | ---: | ---: | ---: | ---: | ---: | --- |",
    ])
    for key,label in (("landing","登陆默认（可操作镜头的子集）"), ("play","可操作距离"), ("stress","14 米压力镜头")):
        v = stations[key]
        rows.append(f"| {label} | {v['n']:,} | {v['old']:,} | {v['contained_lower']:,} | {v['new']:,} | {200000-v['new']:,} | "
                    f"{v['requested_seed']} → {v['seed']}，格 {v['tile']}，朝向 {v['yaw']:g}°、俯角 {v['pitch']:g}、"
                    f"{v['metres']:g} m、{'4:3' if v['aspect'] < 2 else '20:9'} |")
    rows.extend([
        "",
        "原、候选分别取自己的包围盒估算峰值。完整入镜下界只收峰值镜头内八个包围盒角都可见的道具，圆树只计树干。"
        "这两张表估算视锥内几何，遮挡、跨帧淡出和 GPU 提交另测。正余量还需容纳地形、水、岩石、晶体、角色、存档营火与其它运行时网格；负数表示该保守估算已超线。"
        "相机模型与摆放依据 `Player/OrbitCamera.cs`（Place）、`World/HomeIslandLayout.cs`（TileToWorld）、"
        "`Game/ExpeditionArea.cs`（BuildProps、PlaceLandingDock）、`World/TreeCanopy.cs`（Build）。",
        "",
        f"- **Expedition**　项目自带 {len(samples)} 个初访种子对照样本。整岛可归属的 FBX 与替换后树冠按上界计，原 "
        f"{omin:,}–{omax:,} 面，候选 {vmin:,}–{vmax:,} 面。候选最高的请求种子 {most['requested_seed']}（实际 {most['seed']}）含 {example}。"
        "这些是整岛道具子集。地形、水体、程序岩石、晶体、阴影贴片、宝箱小件、主角、伙伴和野生宠物另计。"
        f"每堆存档营火的候选 FBX 加 {costs['C15_campfire_lit']:,} 面，每只夜间雾怪加 {costs['C43_fog_spirit']:,} 面，最多 3 只。"
        f"最多 20 个资源簇，树簇各 ≤6，灌木与草簇各 ≤4，共用簇数。荆棘 ≤8，宝箱 ≤3，船和码头各 1；按这些规则算，任意种子的上述候选道具子集最多 {exp_limit:,} 面。"
        "当前 C08 按不可读网格回退，沿用箱身并加活动盖；C09 仅注册。"
        "种子行来自 `Tests/EditMode/Data/parity_ref.json` 与 `RulesParityTests.cs:24–50`，映射见 `Rules/IslandGen.cs:192–250`、`Game/ExpeditionArea.cs:35–90,113–149,535–543`、`World/InteractiveProps.cs:267–306`。",
        "- **House**　12×8 格扣除床和门边 8 格，共 88 格可摆。椅、植物、灯、风铃与木马每件占 1 格，单种最多 88；桌、书架与宠物窝占 2 格，单种最多 44。"
        f"同一份 4:3 门口相机中，把 88 格摆满同一种单格家具，每格允许两种合法转向，{door_count}。"
        f"每格改选可见且面数最高的单格道具，最多加 {door_tris:,} 面 FBX。八类家具共用 88 格。保留旧玩家全场，加最贵的合法满屋摆设、每件接触阴影、灯的光池、最多 22 张地毯及 3 块墙边暗角，候选已知网格上界 {house:,} 面。"
        "替换主角、跟随伙伴、床边礼物与操作界面另计。"
        "来源为 `Rules/Town.cs:402–445`、`Game/HouseArea.cs:66–89,224–240,283–305`、`World/FurnitureKit.cs:81–125`。",
        "- **HomeIsland / Town / Gale**　扩建会隐藏家园 4 株 C40 和 1 段栅栏；镇上的 8 串风铃与灯塔是运行时图元。战斗小岛另放 0–3 株 C40、1 棵圆树、2 丛 C41，另有战斗角色和特效。"
        f"镇上 8 串风铃与 2 条挂臂共 3,416 面，灯塔 4 段圆柱共 320 面。加到镇内换树后的全场得到 {town:,} 面，仍沿用旧角色；接触阴影、伙伴及特效另计。"
        "当前 BuildTownStreet 生成代码晚于原报告，重建 Town 后需重新采样。来源为 `Game/HomeArea.cs:120–131`、"
        "`Game/TownArea.cs`（HangChimes、RefreshTower）、`World/GaleArena.cs`（Make）。",
    ])
    return "\n".join(rows)
