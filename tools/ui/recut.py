# recut.py: cuts the painted icon sheets along the shapes, never along the grid.
# The first cutter sliced every sheet into equal cells. Whatever reached over a cell line lost its rim: a cloud without
# its left edge, flags and flames with flat tips. Here every island of paint is given to the cell that holds most of it,
# and the finished picture keeps a clear margin all round, so scaling never meets an edge.
#   python tools/ui/recut.py <prompts.json> <folder of the sheets> <out folder> [name ...]     cuts, full size
#   python tools/ui/recut.py finish <folder of the cuts> <Resources/UI/Kit6>                    sizes and writes the pictures of the game
#   python tools/ui/recut.py fringe <Resources/UI/Kit5>                                      clean outlines for the older pieces in use, once
# finish also takes away the grey shadow the painter model lays under everything (the game casts its own) and the white
# sticker rim of the HUD icons and badges, with a soft edge instead of the ragged one of the first pass.
# 12-24 (Claude)
import json, os, sys
import numpy as np
import scipy.ndimage as nd
from PIL import Image, ImageDraw

MARGIN = .035            # clear border, share of the longer side


def islands(alpha):
    """label map in which paint and its own soft shadow stay together; touching neighbours are parted at the narrowest place"""
    solid = alpha > 96
    lab, n = nd.label(solid, np.ones((3, 3)))
    return lab, n


def cut(sheet, rows, cols, names):
    im = np.asarray(sheet.convert("RGBA")).astype(np.float32)
    a = im[..., 3]
    H, W = a.shape
    lab, n = islands(a)
    yy, xx = np.mgrid[0:H, 0:W]
    cell = np.minimum((yy * rows // H), rows - 1) * cols + np.minimum((xx * cols // W), cols - 1)
    owner = np.full(n + 1, -1)
    shared = []
    for i in range(1, n + 1):
        m = lab == i
        count = np.bincount(cell[m], minlength=rows * cols)
        owner[i] = int(count.argmax())
        rest = np.sort(count)[-2] if rows * cols > 1 else 0
        if rest > .22 * count.sum(): shared.append((i, count.nonzero()[0].tolist(), count.sum()))
    # soft paint follows the nearest solid island
    where = nd.distance_transform_edt(lab == 0, return_distances=False, return_indices=True)
    near = lab[where[0], where[1]]
    home = owner[near]
    out = {}
    for k, name in enumerate(names[:rows * cols]):
        if not name: continue
        keep = home == k
        # an island that hangs together with a neighbour is parted along the cell line
        for i, cells, _ in shared:
            if k in cells: keep = np.where(near == i, cell == k, keep)
        pic = im.copy()
        pic[..., 3] = np.where(keep, a, 0)
        ys, xs = np.nonzero(pic[..., 3] > 10)
        if not len(ys): continue
        y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
        m = max(3, int(round(MARGIN * max(y1 - y0, x1 - x0))))
        box = np.zeros((y1 - y0 + 2 * m, x1 - x0 + 2 * m, 4), np.float32)
        box[m:-m, m:-m] = pic[y0:y1, x0:x1]
        out[name] = (clean(box), (x0 == 0, y0 == 0, x1 == W, y1 == H), any(k in c for _, c, _ in shared))
    return out


def clean(p):
    """no dirty fringe: transparent texels take the colour of the nearest paint, so filtering cannot pull in grey"""
    a = p[..., 3]
    near = nd.distance_transform_edt(a < 200, return_distances=False, return_indices=True)
    rgb = p[..., :3][near[0], near[1]]
    p = p.copy()
    soft = (a < 200)[..., None]
    p[..., :3] = np.where(soft & (a < 24)[..., None], rgb, p[..., :3])
    p[..., 3] = np.where(a < 6, 0, a)
    return p


STICKERS = ("badge_check_yellow badge_exclaim_circle badge_first_win_seal badge_leader_crown badge_lock_circle badge_star_gold clover "
            "dot_red_sticker heart hud_craft hud_daily hud_dex hud_more hud_pets hud_quest hud_settings hud_shop").split()
PLAIN = ("act_airship act_axe act_build act_chest act_door act_fire act_hoe act_net act_pick act_pickaxe act_seed act_ship act_sickle "
         "act_sleep act_talk act_thorn act_water deco_rule_wave_dots deco_sprout_twin el_dark el_fire el_forest el_light el_normal el_water "
         "icon_currency_clover_pile icon_trophy icon_wind_gale moon orn_cloud orn_sprout sparkle sun").split()
ITEMS = ("item_berry item_book_bubble item_book_ember item_book_heal item_book_leafy item_book_puff item_book_shadow item_book_shell "
         "item_book_twinkle item_cloth item_fish_roast item_furn_chair item_furn_lamp item_furn_plant item_furn_shelf item_net_vine "
         "item_seed_carrot item_seed_pumpkin item_seed_starwheat item_seed_strawberry item_seed_sunflower item_torch").split()


def unshadow(p):
    a = p[..., 3]
    paint = nd.binary_dilation(a > 120, np.ones((3, 3)))
    p = p.copy(); p[..., 3] = np.where(paint, a, 0)
    return p


def unrim(p, name=""):
    """peels the white sticker border: flood in from outside through white, then give the seam its true share of paint"""
    rgb, a = p[..., :3], p[..., 3]
    H, W = a.shape
    low, high = rgb.min(-1), rgb.max(-1)
    pale = (low > 216) & (high - low < 34)
    if name == "hud_more":
        y, x = np.mgrid[0:H, 0:W].astype(np.float32)
        # the wisp under the clouds is thinner than its own rim; and the sparkle leaves a gap in the cloud's outline
        hole = Image.new("L", (W, H)); ImageDraw.Draw(hole).polygon([(87, 188), (108, 187), (113, 177), (128, 171), (141, 173), (150, 187), (154, 197), (154, 222), (87, 222)], fill=255)
        a = np.where(np.asarray(hole) > 0, 0, a)
        x0, y0, x1, y1 = 216.5, 98, 211, 114
        t = np.clip(((x - x0) * (x1 - x0) + (y - y0) * (y1 - y0)) / ((x1 - x0) ** 2 + (y1 - y0) ** 2), 0, 1)
        line = np.clip(2.9 - np.hypot(x - x0 - t * (x1 - x0), y - y0 - t * (y1 - y0)), 0, 1)[..., None]
        rgb = rgb * (1 - line) + np.array([104., 64, 45]) * line
        low, high = rgb.min(-1), rgb.max(-1); pale = (low > 216) & (high - low < 34)
    if name == "hud_shop":                       # the grey fog under the awning
        y, x = np.mgrid[0:H, 0:W]
        a = np.where((y > .42 * H) & (y < .74 * H) & (x > .16 * W) & (x < .84 * W) & (low > 150) & (high - low < 40), 0, a)
    white = (a < 128) | pale
    # outside = every white field with a clear patch in it: round the picture, in the hub of a wheel, in the loops of a bow
    lab, n = nd.label(np.pad(white, 1, constant_values=True), np.ones((3, 3)))
    clear = nd.sum(np.pad(a < 60, 1, constant_values=True), lab, range(n + 1))
    outside = ((clear > 12) & (np.arange(n + 1) > 0))[lab][1:-1, 1:-1]
    inner = ~outside
    lab, n = nd.label(inner)
    thick = nd.maximum(nd.distance_transform_edt(inner), lab, range(1, n + 1))
    size = nd.sum(inner, lab, range(1, n + 1))
    for i in range(n):
        if thick[i] < 2.3 or size[i] < (150 if name == "hud_shop" else 60 if name == "hud_more" else 30): inner[lab == i + 1] = False      # hairlines and dots are remains of the cast shadow
    depth = nd.distance_transform_edt(inner)
    # the paint a seam pixel belongs to = the most coloured one near it
    best, ref = np.full(a.shape, 999.), rgb.copy()
    for dy in range(-3, 4):
        for dx in range(-3, 4):
            l = np.where(np.roll(inner, (dy, dx), (0, 1)), np.roll(low, (dy, dx), (0, 1)), 999)
            hit = l < best
            best = np.where(hit, l, best); ref = np.where(hit[..., None], np.roll(rgb, (dy, dx), (0, 1)), ref)
    share = np.clip((250. - low) / np.maximum(250. - best, 30), 0, 1)
    seam = (depth < 2.2) & (nd.distance_transform_edt(~inner) <= 1.6)
    out = p.copy()
    out[..., 3] = np.where(depth >= 2.2, 255, np.where(seam, 255 * np.clip((share - .15) / .6, 0, 1), 0))
    mix = np.where(seam & (share < .9), 1, 0)[..., None]
    out[..., :3] = rgb * (1 - mix) + ref * mix
    return out


def sized(p, longest, margin=.022):
    """premultiplied reduction to a longest side, clear border included"""
    ys, xs = np.nonzero(p[..., 3] > 10)
    p = p[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    m = max(3, int(round(longest * margin)))
    k = (longest - 2 * m) / max(p.shape[:2])
    w, h = max(1, round(p.shape[1] * k)), max(1, round(p.shape[0] * k))
    a = p[..., 3:] / 255
    flat = np.concatenate([p[..., :3] * a, p[..., 3:]], -1)
    layers = [np.asarray(Image.fromarray(flat[..., c].astype(np.float32), "F").resize((w, h), Image.LANCZOS)) for c in range(4)]
    q = np.stack(layers, -1)
    a = np.clip(q[..., 3:], 0, 255)
    rgb = np.where(a > 1, q[..., :3] / np.maximum(a / 255, 1 / 255), 0).clip(0, 255)
    box = np.zeros((h + 2 * m, w + 2 * m, 4), np.float32)
    box[m:-m, m:-m] = np.concatenate([rgb, a], -1)
    near = nd.distance_transform_edt(box[..., 3] < 60, return_distances=False, return_indices=True)
    fill = box[..., :3][near[0], near[1]]
    box[..., :3] = np.where(box[..., 3:] < 60, fill, box[..., :3])
    box[..., 3] = np.where(box[..., 3] < 5, 0, box[..., 3])
    return Image.fromarray(np.round(box).astype(np.uint8), "RGBA")


def defringe(p, pad):
    """older pieces of the kit: the light specks along the outline are remains of a white sheet"""
    a = p[..., 3]
    inner = nd.binary_opening(np.pad(a > 140, 4), np.ones((2, 2)))[4:-4, 4:-4] | (a > 250)
    q = np.pad(p, ((pad, pad), (pad, pad), (0, 0)), mode="constant"); inner = np.pad(inner, pad)
    edge = inner if pad else np.pad(inner, 1, mode="edge")      # flush pieces keep their straight sides
    depth = nd.distance_transform_edt(edge)
    if not pad: depth = depth[1:-1, 1:-1]
    solid = depth > 2.6
    if not solid.any(): return p
    near = nd.distance_transform_edt(~solid, return_distances=False, return_indices=True)
    far = np.hypot(near[0] - np.arange(q.shape[0])[:, None], near[1] - np.arange(q.shape[1])[None]) < 4.5
    lum, ref = q[..., :3].mean(-1), q[..., :3][near[0], near[1]]
    speck = far & (depth <= 2.6) & (lum > ref.mean(-1) + 18)
    q[..., :3] = np.where((speck | ((depth <= 0) & far))[..., None], ref, q[..., :3])
    soft = nd.gaussian_filter(inner.astype(np.float32), .75, mode="nearest" if not pad else "constant")
    q[..., 3] = np.where(depth > 1.6, q[..., 3], 255 * np.clip((soft - .22) / .56, 0, 1))
    return q


def old_kit(folder):
    for name, pad in dict(btn_back=5, icon_book_open=0, icon_compass=0, icon_gift=0, icon_music=0, icon_music_off=0, badge_12plus_frame=0,
                          deco_rule_dots=0, deco_rule_wave=0, deco_corner_fold=0, panel_card_dashed=0).items():
        f = os.path.join(folder, name + ".png")
        p = np.asarray(Image.open(f).convert("RGBA")).astype(np.float32).copy()
        Image.fromarray(np.round(defringe(p, pad)).clip(0, 255).astype(np.uint8), "RGBA").save(f, optimize=True)
        print(name)


def finish(src, dst):
    for name in STICKERS + PLAIN + ITEMS:
        f = os.path.join(src, {"badge_leader_crown": "badge_crown_leader"}.get(name, name) + ".png")
        p = np.asarray(Image.open(f).convert("RGBA")).astype(np.float32)
        p = unrim(p, name) if name in STICKERS else unshadow(p)
        pic = sized(p, 236 if name in ITEMS else 112 if name == "dot_red_sticker" else 288 if name == "deco_rule_wave_dots" else 200)
        pic.save(os.path.join(dst, name + ".png"), optimize=True)
        print(name, pic.size)


if __name__ == "__main__" and sys.argv[1] == "finish":
    finish(sys.argv[2], sys.argv[3])
elif __name__ == "__main__" and sys.argv[1] == "fringe":
    old_kit(sys.argv[2])
elif __name__ == "__main__":
    items = json.load(open(sys.argv[1], encoding="utf-8"))
    src, dst, only = sys.argv[2], sys.argv[3], set(sys.argv[4:])
    os.makedirs(dst, exist_ok=True)
    for it in items:
        g, f = it.get("grid"), os.path.join(src, it["id"] + ".png")
        if not g or not os.path.exists(f): continue
        if only and not only & set(g["names"]): continue
        for name, (pic, rim, shared) in cut(Image.open(f), g["rows"], g["cols"], g["names"]).items():
            if only and name not in only: continue
            Image.fromarray(pic.clip(0, 255).astype(np.uint8), "RGBA").save(os.path.join(dst, name + ".png"))
            note = [s for s, on in zip(("left", "top", "right", "bottom"), rim) if on]
            print(it["id"][:8], name, pic.shape[1], "x", pic.shape[0], ("AT THE SHEET'S RIM " + ",".join(note)) if note else "", "touches a neighbour" if shared else "")
