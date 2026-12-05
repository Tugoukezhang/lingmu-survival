"""Refresh the inventory and camera tables in the P13 review after checking the FBXs.

Run with Blender 4.2 -b --factory-startup --python-exit-code 1 -P this_file.
Pass -- --verify to verify the candidates, sheets and scene budget without writing.
"""
import hashlib
import json
from pathlib import Path
import struct
import sys
import zlib

import bpy
import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import perf_decimate as dec
import perf_scenes as scenes


# The visible feature that set the acceptance limit for each over-budget item.
REVIEW_NOTES = {
    "C01_bld_cottage":"窗花、门板和屋檐的贴图位置",
    "C02_bld_shop_granny":"保住逐片红白圆弧篷边和篷下门顶",
    "C05_airship":"飞艇彩绘色带和缝线",
    "C06_fountain":"水花与苔石交界，低面数试版出现白缝",
    "C08_chest":"前角黄花、锁孔和金属包边",
    "C09_chest_open":"打开的箱盖、内衬和金属边的贴图位置",
    "C12_seedstand":"红白条纹和圆弧下摆",
    "C14_lamp":"灯窗、长杆、灯帽与底座的转折",
    "C15_campfire_lit":"石圈、木柴间隙与火焰外形",
    "C21_furn_chair":"细椅腿和横撑，七向轮廓最低要求 0.986",
    "C22_furn_table":"避免桌腿出现针孔，并保住杯沿的双圈纹理",
    "C23_furn_plant":"较低试版在顶叶和盆口开孔",
    "C24_furn_shelf":"较低试版在上沿、书角与下脚开孔",
    "C25_furn_lamp":"细杆和灯罩底边，源有 322 个开口边界分量",
    "C26_furn_chime":"保住木拱、细风铃和底座脚的表面",
    "C27_furn_horse":"较低试版损坏红鬃毛、毯面和摇杆",
    "C28_furn_petbed":"较低试版使完整紫垫出现灰斑",
    "C29_fence_post":"保住柱脚、柱帽与木结",
    "C30_bridge":"桥板间距与受力绳，较低试版扩大缝隙",
    "C38-C40_tree_round":"层叠树叶和树枝。游玩时另换树干及叶卡",
    "C39_tree_b":"松针分层与树梢。游玩时另换树干及叶卡",
    "C40_shrub_leafy":"保留花点与外层叶形，11 米多向比对",
    "C41_bush":"灌木叶片间的采光缝。游玩时另换叶卡",
    "T02_pickaxe":"较低试版中钢箍切入橙色端帽",
    "T03_hoe":"锄刃和接柄，保留源网格的 16 条非流形边",
    "T04_can":"较低试版将壶口圆边切成三角",
    "T05_net":"保留细网丝、原有网眼和 13 条非流形边",
}

def imported(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path), use_image_search=False, use_anim=False)
    layout, total = [], 0
    for o in bpy.context.scene.objects:
        if o.type != "MESH":
            raise ValueError(f"Unexpected non-static object in {path}")
        m = o.data
        m.calc_loop_triangles()
        total += len(m.loop_triangles)
        layout.append((o.name, m.name, o.parent.name if o.parent else None,
                       tuple(np.asarray(o.matrix_world).ravel()), tuple(s.name for s in o.material_slots),
                       tuple(layer.name for layer in m.uv_layers), m.has_custom_normals,
                       all(poly.use_smooth for poly in m.polygons)))
    return sorted(layout), total


def sheet_record(png, name):
    with png.open("rb") as file:
        if file.read(8) != b"\x89PNG\r\n\x1a\n":
            raise ValueError(f"Not a PNG: {png}")
        while True:
            length, kind = struct.unpack(">I4s", file.read(8))
            payload = file.read(length)
            file.read(4)
            if kind in {b"tEXt", b"iTXt", b"zTXt"}:
                key, value = payload.split(b"\0", 1)
                if key == b"P13 FBX pairs":
                    if kind == b"iTXt":
                        compression, value = value[0], value[2:].split(b"\0", 2)[-1]
                        if compression:
                            value = zlib.decompress(value)
                    elif kind == b"zTXt":
                        value = zlib.decompress(value[1:])
                    return next(row for row in json.loads(value.decode()) if row["name"] == name)
            if kind == b"IEND":
                raise ValueError(f"Missing FBX identity on {png}")


def models():
    before, after, evidence = {}, {}, {}
    src_paths = {p.relative_to(dec.ART): p for p in dec.sources()}
    candidates = {p.relative_to(dec.OUT): p for p in dec.OUT.rglob("*.fbx")}
    if set(candidates) - set(src_paths):
        raise ValueError("An FBX has no matching static source")
    for rel, path in src_paths.items():
        name = path.stem
        raw, _, mesh = dec.model(path)
        layout, original = imported(path)
        assert original == dec.tri_count(mesh)
        before[name] = original
        if original <= dec.target(name):
            assert rel not in candidates, f"Unnecessary output {rel}"
            continue
        out = candidates[rel]
        dest, _, new_mesh = dec.model(out)
        new_layout, count = imported(out)
        assert new_layout == layout, f"Hierarchy, transforms, slots, UV or shading changed: {rel}"
        assert count < original and count == dec.tri_count(new_mesh), f"Import triangle count mismatch: {rel}"
        for part in (b"GlobalSettings", b"Connections"):
            assert dec.child(raw,part)==dec.child(dest,part), (rel,part)
        authored = lambda tree: [o for o in dec.child(tree,b"Objects").elems if o.id!=b"Geometry"]
        assert authored(raw)==authored(dest) and mesh.props==new_mesh.props, f"FBX assets or identities changed: {rel}"
        points, faces, *_ = dec.geometry(mesh)
        new_points, new_faces, *_ = dec.geometry(new_mesh)
        old_signature = dec.topology(points, faces)
        new_signature = dec.topology(new_points, new_faces)
        assert old_signature[:4] == new_signature[:4] and new_signature[4] <= old_signature[4], rel
        overlap = dec.Silhouettes(points,faces).score(new_faces,new_points)
        sheet = dec.OUT / "sheets" / (rel.parent.as_posix().replace("/", "__") + ".png")
        image = sheet_record(sheet, path.name)
        assert (image["before"],image["after"]) == (original,count), f"Outdated counts on {sheet}"
        for key, file in (("source_sha256", path), ("candidate_sha256", out)):
            assert image[key] == hashlib.sha256(file.read_bytes()).hexdigest(), f"Outdated render: {sheet}"
        after[name] = count
        evidence[name] = overlap, old_signature
        print(f"CHECK {name} {original} -> {count} / {dec.target(name)}", flush=True)
    folders = {p.parent.as_posix().replace("/", "__") + ".png" for p in candidates}
    assert folders == {p.name for p in (dec.OUT/"sheets").glob("*.png")}
    return before, after, evidence


def model_tables(before, after, evidence):
    inventory = scenes.inventory(dec.ROOT,before)
    rows = ["## 静态 FBX 实测", "",
            f"共 {len(before)} 个源 FBX，均在 Props。候选 {len(after)} 个；其它 Art 静态目录没有 FBX。"
            f"每种模型各计一件，合计 {sum(before.values()):,} → {sum({**before,**after}.values()):,} 面。"
            "游戏镜头按实际实例数另算。", "",
            "小件建议 2,500 面，中件 6,000 面，建筑 12,000 面。某一场景可能同时摆超过 10 件时减半。"
            "圆树/松树按小件管。栅栏按 1,250 面；另试 900 面时有 3 个 UV 三角越岛，侧面轮廓交并比降到 0.919。"
            "树干额外瞄准 900 面，两格桌/书架瞄准 2,200 面。"
            "超过建议值处保留实际工作量和偏差，安装前可直接点开该行对照图。", "",
            "| 类别 | 模型数 | 原面数合计 | 候选面数合计 | 达到逐件建议数 |",
            "| --- | ---: | ---: | ---: | ---: |"]
    costs = {**before, **after}
    groups = {"小件与植被": [],"中件与家具": [],"建筑": []}
    for name in before:
        code = name.split("_")[0]
        kind = "建筑" if code in dec.BUILDINGS else "中件与家具" if code in dec.MEDIUM else "小件与植被"
        groups[kind].append(name)
    for kind, names in groups.items():
        rows.append(f"| {kind} | {len(names)} | {sum(before[k] for k in names):,} | {sum(costs[k] for k in names):,} | "
                    f"{sum(costs[k]<=dec.target(k) for k in names)} |")
    rows += ["", "| FBX（相对 Assets/Art） | 原面数 | 建议预算 | 候选面数 | 超额 | 七向轮廓最小交并比 | 原网格边界连通分量 | 超额件保留的细节 | 审阅 |",
             "| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- | --- |"]
    for p in dec.sources():
        name, rel = p.stem, p.relative_to(dec.ART)
        count, goal = after.get(name,before[name]),dec.target(name)
        quality,boundary,link = "—","—","沿用原件"
        if name in after:
            overlap,signature=evidence[name]
            quality,boundary = f"{overlap:.3f}",str(signature[1])
            link=f"[FBX]({rel.as_posix()}) · [前后图](sheets/{rel.parent.as_posix().replace('/','__')}.png)"
        note=REVIEW_NOTES.get(name,"—") if count>goal else "—"
        rows.append(f"| `{rel.as_posix()}` | {before[name]:,} | {goal:,} | {count:,} | "
                    f"{max(0,count-goal):,} | {quality} | {boundary} | {note} | {link} |")
    rows += ["","## 场景实例与运行时条件","",
             "数字是落盘场景中对源 FBX 的实例引用，含未进入原相机的对象。库键只登记可用模型。"
             "右侧列给出运行时替换、同时数量和共用容量的条件，不能把各类最大值简单相加。", "",
             "| FBX | 家园 | 小镇 | 远征空场 | 小屋空房 | 标题 | 模型预览 | 模型库键 | 运行时用量 |",
             "| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- | --- |"]
    for name in sorted(before):
        use=inventory[name]
        counts=" | ".join(str(use["baked"][s]) for s in ("HomeIsland","Town","Expedition","House","Title","ModelPreview"))
        description="；".join(f"{k} {v}" for k,v in use["runtime"].items()) or "按落盘数量"
        rows.append(f"| {name} | {counts} | {', '.join(use['keys']) or '—'} | {description} |")
    rows += ["","SampleScene 中这些 FBX 的实例数均为 0。ModelPreview 属于美术预览。固定场景和生成器之间如有差异，以各自列的阶段为准。"]
    return "\n".join(rows)


def replace_section(report, name, body):
    start, end = f"<!-- {name} -->", f"<!-- /{name} -->"
    head, marker, tail = report.partition(start)
    if not marker:
        raise ValueError(f"Missing {name} section")
    if end in tail:
        tail = tail.split(end,1)[1]
    return head + start + "\n" + body + "\n" + end + tail


def verdict(before, after):
    views = scenes.projection(dec.ROOT,before,after)
    home, town, house = [views[name]["sample"] for name in ("HomeIsland","Town","House")]
    island_lower = scenes.home_fixed_view(dec.ROOT,tuple(before))["total"]
    furniture = scenes.house_door_furniture(dec.ROOT,before,after)
    horse = "C27_furn_horse"
    visible = furniture[0][horse]
    costs = {**before, **after}
    within = sum(n <= dec.target(k) for k,n in costs.items())
    return (f"**家园原镜头从 {home['old']:,} 降至 {home['new']:,} 面，低于 200,000 面预算，草另计 {home['grass']:,} 面。** "
            f"但家园格 (17, 28) 的可操作镜头，单算已证实入镜的道具和地形就有 {island_lower:,} 面。"
            f"小镇原镜头为 {town['new']:,} 面，空屋为 {house['new']:,} 面。远征落盘空场处于生成前，需看后文的种子镜头。"
            f"House 有明确的超额案例。合法摆满木马后，门口相机可见 {visible} 件，单是木马就要 {visible*costs[horse]:,} 面。"
            "四场景的“任意游玩镜头 ≤ 200,000”目标仍未达成。\n\n"
            f"{len(after)} 件候选合计从 {sum(before[k] for k in after):,} 降至 {sum(after.values()):,} 面。"
            f"另 {len(before)-len(after)} 件原来已在预算内。全部 {len(before)} 件里有 {within} 件达到逐件建议值，"
            f"{len(before)-within} 件为保留轮廓、原开口或纹理细节而高于建议值。"
            f"家园原镜头降幅 {home['saving']/home['old']:.1%}，小镇为 {town['saving']/town['old']:.1%}。")


if __name__ == "__main__":
    before, after, evidence = models()
    file = dec.OUT / "budget.md"
    current = file.read_text(encoding="utf-8")
    doc = replace_section(current,"VERDICT",verdict(before,after))
    doc = replace_section(doc,"MODEL_TABLE",model_tables(before,after,evidence))
    doc = replace_section(doc,"SCENE_TABLE",scenes.markdown(dec.ROOT,before,after))
    if "--verify" in sys.argv:
        if doc != current:
            raise ValueError("The inventory or scene numbers in budget.md are out of date")
    else:
        file.write_text(doc,encoding="utf-8")
    print(f"Verified {len(before)} originals and {len(after)} reviewed FBXs",flush=True)
