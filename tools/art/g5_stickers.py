"""After tools/blender/g5_portraits.py, run python -B tools/art/g5_stickers.py.
Reads the pilot kit and original icon set as references. Only the audit sheet uses rejects.
"""
# // 12-12 (QT, precision round): Keep the seven Blender sources separate from imported UI sprites.
from functools import lru_cache
import json
from pathlib import Path
# // 12-13 (QW, owner feedback): Keep the paired pet export independent of the legacy icon and boss batch.
import shutil
import sys

import numpy as np
from PIL import Image, ImageChops, ImageEnhance, ImageFilter, ImageFont
from scipy.ndimage import distance_transform_edt, label as components

ROOT = Path(__file__).resolve().parents[2]
RES = ROOT / 'unity/Assets/Resources'
KIT = RES / 'UI/Kit6'
ICONS = RES / 'Icons/Pets'
CHECK = ROOT / 'art/raw/g5_check'
# // 12-13 (QW, owner feedback): Use the same pet render directory as the Blender pass.
PETS = ROOT / 'art/raw/qwk_check/k2'
REFERENCE = Path('C:/Users/1/Desktop/lingmu-survival/unity/Assets/Resources')
PILOT = REFERENCE / 'UI/Kit6'
OLD = REFERENCE / 'Icons/Pets'
REJECTED = Path('D:/ClaudeTools/ai/ui/g3_rejected')
SCREENS = Path('D:/ClaudeTools/unity')
DATA = {p['id']: p for p in json.loads((RES / 'Data/pets.json').read_text(encoding='utf-8-sig'))['PETS']}
MODELS = dict(fox='P00_fox', pup='P02_pup', acorn='P03_acorn', shark='P04_shark',
              starbear='P05_starbear', shadecat='P06_shadecat', guardian='B01_fog_guardian')

# // 12-12 (QT, precision round): Crop only the old evolution motifs, never any face or the rejected designs. 建议
DETAILS = {
    'fox':      (172, 37, 219, 84),
    'pup':      (188, 28, 221, 61),
    'acorn':    (166, 135, 208, 177),
    'shark':    (160, 154, 239, 233),
    'starbear': (152, 145, 233, 226),
    'shadecat': (184, 208, 207, 231),
}
COCOA = '#704D39'
MILK = '#FFFDF7'
DISC = Image.open(RES / 'UI/Kit5/circle_milk.png').getchannel('A')


# // 12-13 (QW, owner feedback): Fit the painted portrait and the new P-series idle render inside the original outline. 建议
def fit_pet(layer, original, inset):
    def trim(image):
        return image.getchannel('A').point(lambda v: 255 if v >= 128 else 0).getbbox()
    x, y, r, b = trim(original)
    size = (r - x - 2 * inset, b - y - 2 * inset)
    result = Image.new('RGBA', original.size)
    result.paste(layer.crop(trim(layer)).resize(size, Image.Resampling.LANCZOS), (x + inset, y + inset))
    return result


# // 12-13 (QW, owner feedback): Feather the render into matching paint only. Reject misaligned ink and stronger chroma. 建议
def inside_pet(original, source, strength, border):
    def saturation(rgb):
        return 1 - rgb.min(2) / np.maximum(1, rgb.max(2))
    a, b = (np.asarray(im.convert('RGB'), dtype=np.float32) for im in (original, source))
    delta = np.abs(a - b).max(2)
    agrees = np.clip((68 - delta) / 44, 0, 1)
    agrees *= np.clip((.085 + saturation(a) - saturation(b)) / .09, 0, 1)
    alpha = np.asarray(original.getchannel('A'))
    interior = distance_transform_edt(alpha >= 250)
    agrees *= np.clip((interior - border) / 2, 0, 1)
    mask = Image.fromarray(np.rint(255 * strength * agrees).astype('uint8'))
    feather = np.asarray(mask.filter(ImageFilter.GaussianBlur(1.1)))
    # // 12-13 (QW, owner feedback): Painted interiors can stop at 253. Use only their RGB and retain the exact imported alpha. 建议
    safe = (alpha == 255) & (np.asarray(source.getchannel('A')) >= 245) & (interior > border)
    # // 12-13 (QW, owner feedback): Fade before a warm channel clips or linework diverges from the supplied portrait. 建议
    limit = np.minimum(np.clip((68 - delta) / 26, 0, 1), np.clip((257 - b.max(2)) / 4, 0, 1))
    opacity = np.minimum(feather, np.rint(255 * strength * limit))
    result = Image.composite(source, original, Image.fromarray(np.where(safe, opacity, 0).astype('uint8')))
    result.putalpha(original.getchannel('A'))
    return result


# // 12-13 (QW, owner feedback): Keep both alpha planes, original badge pixels and margins identical. Stage all pairs before installing. 建议
def export_pets():
    stage = PETS / 'new'
    stage.mkdir(parents=True, exist_ok=True)
    files = []
    for key in DETAILS:
        model = MODELS[key]
        for folder, prefix, size in [(RES / 'UI/Portraits', 'portrait_', 640), (KIT, 'pet_', 256)]:
            names = [f'{prefix}{key}{suffix}.png' for suffix in ('', '_evo')]
            pair = [Image.open(PETS / 'old' / name).convert('RGBA') for name in names]
            assert all(im.size == (size, size) for im in pair)
            base, evolved = pair
            if folder == KIT:
                bust = Image.open(PETS / 'renders' / (model + '.png')).convert('RGBA')
                assert bust.size == (1024, 1024)
                # // 12-13 (QW, owner feedback): Use area-weighted linear downsampling to avoid ringing on the tiny muzzle and lashes. 建议
                art = inside_pet(base, bust.resize(base.size, Image.Resampling.BILINEAR), .93, 3)
            else:
                body = Image.open(PETS / 'renders' / (model + '_full.png')).convert('RGBA')
                paint = Image.open(PETS / 'input' / (model + '_paint.png')).convert('RGBA')
                under = inside_pet(base, fit_pet(body, base, 6), .24, 6)
                art = inside_pet(under, fit_pet(paint, base, 0), .79, 6)
            badge = np.any(np.asarray(base) != np.asarray(evolved), axis=2)
            marked_art = Image.composite(evolved, art, Image.fromarray(badge))
            for name, source, result in zip(names, pair, (art, marked_art)):
                assert source.getchannel('A').tobytes() == result.getchannel('A').tobytes()
                result.save(stage / name)
                files.append(folder / name)
    for target in files:
        shutil.copyfile(stage / target.name, target)


# // 12-12 (QT, precision round): Keep the kit disc as a crop mask. The UI owns the painted medallion and turf. 建议
def disc(size):
    return DISC.resize((size, size), Image.Resampling.LANCZOS).filter(ImageFilter.GaussianBlur(size / 460))


# // 12-12 (QT, precision round): Grow the real silhouette by a constant Euclidean distance, including tight gaps between tufts. 建议
def outline(art, thickness, color):
    distance = distance_transform_edt(np.asarray(art.getchannel('A')) < 128)
    a = np.clip(thickness + .5 - distance, 0, 1)
    back = Image.new('RGBA', art.size, color)
    back.putalpha(Image.fromarray(np.rint(255 * a).astype('uint8')))
    return Image.alpha_composite(back, art)


# // 12-12 (QT, precision round): Diffuse only inside the render, using premultiplied colour and the existing Kit6 paper tooth. 建议
def bust(key):
    # // 12-13 (QW, owner feedback): Pet renders now share the updated material, and only legacy icons need external paper.
    folder = PETS / 'renders' if key in DETAILS else CHECK
    render = Image.open(folder / (MODELS[key] + '.png')).convert('RGBA')
    assert render.size == (1024, 1024)
    alpha = render.getchannel('A')
    soft = render.convert('RGBa').filter(ImageFilter.GaussianBlur(2.4)).convert('RGBA')
    paint = Image.blend(render.convert('RGB'), soft.convert('RGB'), .40)
    paint = ImageEnhance.Color(paint).enhance(.96)
    # // 12-13 (QW, owner feedback): Defer the legacy grain read until a legacy export requests it. 建议
    paper = Image.open(PILOT / 'paper_grain.png').getchannel('A').resize((512, 512), Image.Resampling.BICUBIC)
    grain = np.tile(np.asarray(paper, dtype=np.float32), (2, 2))
    rgb = np.asarray(paint, dtype=np.float32) + ((grain.mean() - grain) * .060)[:, :, None]
    paint = Image.fromarray(np.rint(np.clip(rgb, 0, 255)).astype('uint8'))
    crop = Image.new('L', render.size)
    # // 12-12 (QT, precision round): Round the chest to the pedestal while keeping the entire upper-ear silhouette. 建议
    crop.paste(disc(944), (40, 40))
    crop.paste(255, (0, 0, 1024, 512))
    paint.putalpha(ImageChops.multiply(alpha, crop))
    return outline(paint, 14, COCOA)


# // 12-12 (QT, precision round): The model only scales up. Reframe the old detail as a separate enamel tab, never changing the animal. 建议
def marked(base, key):
    if key == 'human':
        detail = Image.open(RES / 'Icons/Items/item_fox_bell.png').convert('RGBA')
    else:
        detail = Image.open(OLD / f'pet_{key}_evo.png').convert('RGBA').crop(DETAILS[key])
    tab = Image.open(RES / 'UI/Kit5/circle_milk.png').convert('RGBA').resize((226, 226))
    fill = {'fox': '#FFEFBB', 'pup': '#6497C1', 'human': '#FFF0CB'}.get(key, '#FAE3AC')
    inner = Image.new('RGBA', (206, 206), fill)
    inner.alpha_composite(detail.resize(inner.size, Image.Resampling.LANCZOS))
    inner.putalpha(disc(inner.width))
    tab.alpha_composite(inner, (10, 10))
    result = base.copy()
    border = Image.new('RGBA', (262, 262))
    border.alpha_composite(tab, (18, 18))
    # // 12-12 (QT, precision round): Sit on the trailing shoulder, clear of all six collar accessories. 建议
    result.alpha_composite(outline(border, 12, MILK), (107, 652))
    return result


# // 12-12 (QT, precision round): Remove isolated Lanczos ringing, then bleed the nearest visible RGB four pixels without growing the alpha. 建议
def reduce_art(art, size):
    out = np.array(art.resize((size, size), Image.Resampling.LANCZOS))
    a = out[:, :, 3]
    a[a < 4] = 0
    a[a > 251] = 255
    islands, _ = components(a > 0, structure=np.ones((3, 3)))
    a[islands != islands[size // 2, size // 2]] = 0
    dist, (y, x) = distance_transform_edt(a == 0, return_indices=True)
    band = (dist > 0) & (dist <= 4)
    out[a == 0, :3] = 0
    out[band, :3] = out[y[band], x[band], :3]
    return Image.fromarray(out)


# // 12-12 (QT, precision round): Deliver only the requested new keys. Guard every in-place replacement against a size change. 建议
def export():
    KIT.mkdir(parents=True, exist_ok=True)
    for key in MODELS:
        base = bust(key)
        if key == 'guardian':
            reduce_art(base, 256).save(KIT / 'boss_guardian.png')
            continue
        for suffix in (['', '_evo', '_human'] if key == 'fox' else ['', '_evo']):
            file = f'pet_{key}{suffix}.png'
            with Image.open(ICONS / file) as old:
                w, h = old.size
            assert w == h == (256 if suffix == '_evo' else 512)
            art = marked(base, 'human' if suffix == '_human' else key) if suffix else base
            reduce_art(art, w).save(ICONS / file)
            if suffix != '_human':
                reduce_art(art, 256).save(KIT / file)


# // 12-12 (QT, precision round): Typeset proof captions with the game's rounded font. All pictures below are crops of supplied UI or actual sprites. 建议
@lru_cache(maxsize=12)
def font(size):
    return ImageFont.truetype(str(RES.parent / 'Fonts/ResourceHanRoundedCN-Bold.ttf'), size)


# // 12-12 (QT, precision round): Use the same ink colour on both review pages. 建议
def label(page, text, x, y, size, color='#4A372B', center=False):
    glyph = font(size).getmask(text, mode='L')
    mask = Image.frombytes('L', glyph.size, bytes(glyph))
    x -= mask.width // 2 if center else 0
    y -= mask.height // 2
    page.paste(color, (x, y, x + mask.width, y + mask.height), mask)


# // 12-12 (QT, precision round): Keep the sprite's transparent margins at each inspection size.
def place(page, source, x, y, size):
    art = Image.open(source).convert('RGBA') if isinstance(source, Path) else source
    scaled = art.resize((size, size), Image.Resampling.LANCZOS)
    page.paste(scaled, (x - size // 2, y - size // 2), scaled)


# // 12-12 (QT, precision round): Show both forms at equal size. The guardian and fox form have no pilot equivalent. 建议
def comparison():
    sheet = Image.new('RGB', (1920, 1856), '#FBF5E6')
    label(sheet, '暖云   /   伙伴头像', 52, 56, 38)
    label(sheet, '基础形态', 802, 55, 30, '#95633B', True)
    label(sheet, '进化形态', 1510, 55, 30, '#95633B', True)
    columns = [330 + 236 * i for i in range(7)]
    headers = ['模型渲染', '退回稿', '原图标', '新头像', '退回稿', '原图标', '新头像']
    for i, title in enumerate(headers):
        label(sheet, title, columns[i], 123, 25, '#416C55' if i in (3, 6) else '#806D5B', True)
    for row, (key, model) in enumerate(MODELS.items()):
        top = 158 + row * 235
        tint = '#F4EAD7' if row % 2 == 0 else '#FBF5E6'
        sheet.paste(tint, (0, top, sheet.width, top + 235))
        cy = top + 117
        label(sheet, model[:3], 53, cy - 24, 22, '#93765A')
        # // 12-13 (QW, owner feedback): Keep old proof sheets pointing at the correct raw renders. 建议
        folder = PETS / 'renders' if key in DETAILS else CHECK
        place(sheet, folder / (model + '.png'), columns[0], cy, 209)
        if key == 'guardian':
            label(sheet, '雾林之主', 53, cy + 17, 27)
            place(sheet, KIT / 'boss_guardian.png', columns[3], cy, 209)
            label(sheet, '焰尾狐 · 化形', columns[4], cy - 19, 24, center=True)
            label(sheet, '沿用狐狸模型', columns[4], cy + 23, 20, '#93765A', True)
            place(sheet, OLD / 'pet_fox_human.png', columns[5], cy, 209)
            place(sheet, ICONS / 'pet_fox_human.png', columns[6], cy, 209)
            continue
        label(sheet, DATA[key]['name'], 53, cy + 17, 27)
        for form, suffix in enumerate(('', '_evo')):
            filename = f'pet_{key}{suffix}.png'
            for slot, folder in enumerate((REJECTED, OLD, KIT)):
                place(sheet, folder / filename, columns[1 + 3 * form + slot], cy, 209)
    sheet.save(CHECK / 'portraits.png')


# // 12-12 (QT, precision round): Match the 118-unit battle medallion and retain the existing turf below the 108-unit bust. 建议
def medal(size, tint):
    outer = Image.new('RGBA', (size, size), MILK)
    outer.putalpha(disc(size))
    inner = Image.new('RGBA', (size - 4, size - 4), tint)
    inner.putalpha(disc(size - 4))
    outer.alpha_composite(inner, (2, 2))
    return outer


# // 12-12 (QT, precision round): Use unscaled screenshot rows, replacing only variable text and icon cells with clean paper crops. 建议
def phone():
    result = Image.open(SCREENS / 'ui_battle_result.png').convert('RGB')
    party = Image.open(SCREENS / 'ui_party.png').convert('RGB')
    assert result.size == party.size == (1600, 900)
    board = Image.new('RGB', result.size, '#FBF5E6')
    label(board, '战斗结算', 72, 56, 32)
    label(board, '基础形态  /  90 px', 235, 59, 22, '#886F58')
    label(board, '伙伴列表', 1068, 56, 32)
    label(board, '进化形态  /  92 px', 1235, 59, 22, '#886F58')
    turf = Image.open(RES / 'UI/Frame/pet_turf_pad.png').convert('RGBA').resize((88, 40))
    elements = {'火': 'fire', '水': 'water', '森': 'forest', '光': 'light', '暗': 'dark'}
    for row, key in enumerate(DETAILS):
        info = DATA[key]
        cy = 157 + 125 * row
        battle = result.crop((371, 368, 1229, 493))
        clean = result.crop((745, 381, 976, 435))
        battle.paste(clean.resize((114, 110)), (23, 6))
        battle.paste(clean, (145, 13))
        place(battle, medal(98, '#E2F0D4'), 81, 61, 98)
        battle.paste(turf, (37, 67), turf)
        place(battle, KIT / f'pet_{key}.png', 81, 55, 90)
        label(battle, info['name'], 155, 40, 27)
        # // 12-12 (QT, precision round): Bring the XP caption across with its exact screenshot progress bar. 建议
        battle.paste(result.crop((616, 390, 728, 427)), (166 + round(font(27).getlength(info['name'])), 22))
        board.paste(battle, (62, cy - 62))

        # // 12-12 (QT, precision round): Keep the party row's original role, level, stars and outer card at phone scale. 建议
        party_row = party.crop((134, 203, 592, 328))
        blank = party.crop((463, 268, 575, 311))
        party_row.paste(blank.resize((98, 106)), (10, 10))
        party_row.paste(blank.resize((214, 43)), (108, 15))
        party_row.paste(blank.resize((45, 44)), (404, 15))
        place(party_row, medal(100, '#DCEEF4'), 62, 63, 100)
        place(party_row, KIT / f'pet_{key}_evo.png', 62, 63, 92)
        label(party_row, info['evolution']['name'], 118, 40, 27)
        place(party_row, PILOT / ('el_' + elements[info['element']] + '.png'), 425, 37, 36)
        board.paste(party_row, (1058, cy - 62))
    label(board, '暖云   /   1600 × 900  手机尺寸校样', 72, 871, 19, '#8F775D')
    label(board, '各行独立对照，数值沿用截图', 1260, 871, 18, '#8F775D')
    board.save(CHECK / 'phone.png')


# // 12-12 (QT, precision round): Require all the raw renders before replacing any icons. 建议
if __name__ == '__main__':
    # // 12-13 (QW, owner feedback): The pet-only batch leaves the boss, human form and item icons alone.
    if '--pets' in sys.argv:
        export_pets()
        sys.exit(0)
    for key, subject in MODELS.items():
        folder = PETS / 'renders' if key in DETAILS else CHECK
        with Image.open(folder / (subject + '.png')) as raw:
            assert raw.size == (1024, 1024) and raw.mode == 'RGBA'
    export()
    comparison()
    phone()
