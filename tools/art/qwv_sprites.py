"""python -B tools/art/qwv_sprites.py [fox ...] after qwv_review.py -- final"""
# // 12-13 (QW, owner feedback): Only crop, resample and outline real Blender renders. Reuse the original G5 paper, mask and alpha cleanup.
import sys
import json
from pathlib import Path
from PIL import Image
import g5_stickers as g5

CHECK = g5.ROOT/'art/raw/qwv_check'
g5.PILOT = g5.KIT


# // 12-13 (QW, owner feedback): Keep the original foot baseline and aspect, with room for the two wide-tailed silhouettes. 建议
def export(pet, name):
    folder = CHECK / (name+'_evo')
    g5.MODELS[pet] = str(folder/'bust')
    # // 12-13 (QW, owner feedback): Keep the enlarged crowns and ears while ending the bust at the clasp. The G5 crop mask is applied last. 建议
    crop = dict(pup=(56,49,822),acorn=(76,48,865),starbear=(162,40,801),shadecat=(21,45,917))
    if pet in crop:
        x,y,side=crop[pet]
        with Image.open(folder/'bust.png') as im:
            im.crop((x,y,x+side,y+side)).resize(im.size,Image.Resampling.LANCZOS).save(folder/'framed.png')
        g5.MODELS[pet] = str(folder/'framed')
    bust = g5.reduce_art(g5.bust(pet),256)
    full = Image.open(folder/'full.png').convert('RGBA')
    assert full.size==(640,640)
    full = full.crop(full.getchannel('A').point(lambda a: 255 if a>=128 else 0).getbbox())
    k = min(548/full.height,582/full.width)
    full = full.resize((round(full.width*k),round(full.height*k)),Image.Resampling.LANCZOS)
    # // 12-13 (QW, owner feedback): Apply the G5 colour reduction before outlining. Compensate for the larger navy, gold and violet areas in the body cards. 建议
    strength = dict(pup=.83,shark=.69,starbear=.75,shadecat=.88).get(pet,.96)
    full = g5.ImageEnhance.Color(full).enhance(strength)
    card = Image.new('RGBA',(640,640))
    card.paste(full,((card.width-full.width)//2,612-full.height))
    card = g5.outline(card,4,g5.COCOA)
    files = [(g5.RES / 'UI/Portraits' / f'portrait_{pet}_evo.png',card),
             (g5.KIT / f'pet_{pet}_evo.png',bust),(g5.ICONS / f'pet_{pet}_evo.png',bust)]
    for path,art in files:
        with Image.open(path) as old:
            assert art.size==old.size and old.mode==art.mode=='RGBA'
        assert art.getchannel('A').getextrema()==(0,255)
        x,y,u,v=art.getbbox()
        assert 0 < min(x,y) and max(u,v) < art.width, (path,art.getbbox())
    for path,art in files:
        art.save(path)
    print(pet,card.getbbox(),bust.getbbox(),flush=True)


# // 12-13 (QW, owner feedback): A contact sheet is just a grid of original frames, with all labels provided by the G5 proof font. 建议
def paste(sheet,path,x,y,side):
    with Image.open(path) as im:
        img = im.convert('RGBA').resize((side,side),Image.Resampling.LANCZOS)
        sheet.paste(img,(x,y),img)


def sheets(pet, name):
    key = name+'_evo'
    folder = CHECK/key
    info = json.loads((CHECK/(key+'.json')).read_text())
    turn = Image.new('RGB',(1536,868),'#F8F3E9')
    for i,title in enumerate((g5.DATA[pet]['name'],g5.DATA[pet]['evolution']['name'])):
        g5.label(turn,title,32,i*434+33,26)
        if i:
            # // 12-13 (QW, owner feedback): The growth factor is the approved height, not the triangle ratio. 建议
            g5.label(turn,f"{info['base']} → {info['total']} tris     设计身高 ×{info['height']:.2f}",310,i*434+33,21)
        # // 12-13 (QW, owner feedback): Match the base pass's shorter camera span and floor offset to the taller proof camera. 建议
        for j in range(4):
            path=(folder if i else CHECK/name)/f'view{j}.png'
            if i:
                paste(turn,path,j*384,49+i*434,384)
            else:
                side = round(384*1.48/1.54)
                bottom = round(384*((.74-.63)-(.77-.68))/1.54)
                paste(turn,path,j*384+(384-side)//2,49+384-side+bottom,side)
    turn.save(CHECK/f'turn_{pet}.png')
    actions = sorted(p.stem[:-2] for p in folder.glob('*-0.png'))
    assert len(actions)>=9
    # // 12-13 (QW, owner feedback): Fit all new A2 poses on a single sheet within the review memory limit. 建议
    step=min(150,(2048-66)//len(actions))
    page = Image.new('RGB',(1000,66+len(actions)*step),'#F8F3E9')
    g5.label(page,g5.DATA[pet]['evolution']['name'],20,33,24)
    for j in range(5):
        g5.label(page,str(j*25)+'%',320+j*150,34,18,center=True)
    for i,action in enumerate(actions):
        g5.label(page,action,18,65+step*i+step//2,19)
        for j in range(5):
            paste(page,folder/f'{action}-{j}.png',320-step//2+j*150,65+i*step,step)
    page.save(CHECK/f'takes_{pet}.png')


# // 12-13 (QW, owner feedback): Compare actual shipped busts at phone size, without medallions that could conceal a white box. 建议
def overview():
    sheet=Image.new('RGB',(1536,768),'#F8F3E9')
    for j,pet in enumerate(g5.DETAILS):
        x=j*256
        for i,suffix in enumerate(('', '_evo')):
            paste(sheet,g5.RES/'UI/Portraits'/f'portrait_{pet}{suffix}.png',x,248*i,248)
            paste(sheet,g5.KIT/f'pet_{pet}{suffix}.png',x+48+86*i,695,64)
        paste(sheet,g5.KIT/f'pet_{pet}_evo.png',x+32,499,192)
    sheet.save(CHECK/'evolution.png')


if __name__=='__main__':
    for pet in g5.DETAILS:
        if len(sys.argv)==1 or pet in sys.argv:
            name=g5.MODELS[pet]
            export(pet,name)
            sheets(pet,name)
    if all((CHECK/f'turn_{pet}.png').exists() for pet in g5.DETAILS):
        overview()
