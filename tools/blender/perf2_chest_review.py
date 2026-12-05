"""Reopen both state FBXs and compare their real base-colour textures and pivots."""
import io
import json
from pathlib import Path
import shutil
import subprocess
import sys
import numpy as np

sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))


def prepare():
    import bpy
    from perf2_round2 import CHESTS,digest,source,staging,texture
    from perf2_sheets import read_mesh
    raw={}
    for i,asset in enumerate(CHESTS):
        folder=staging(asset)
        numbers=json.loads((folder/'numbers.json').read_text(encoding='utf8'))
        paths=(source(asset),folder/(asset+'.fbx'))
        for k,path in enumerate(paths):
            d=read_mesh(path,asset,False)
            raw.update({f'{i}{k}{key}':val for key,val in d.items() if key in ('poses','f','uv')})
            images=[n.image for m in bpy.data.materials if m.use_nodes for n in m.node_tree.nodes if n.type=='TEX_IMAGE']
            image,=images
            atlas=texture(asset) if not k else folder/numbers['bake']['texture']
            assert digest(atlas)==(numbers['bake']['sha256'] if k else numbers['source_texture_sha256'])
            if not k and not all(image.size):
                # The original exporter recorded a Tripo .fbm directory;
                # the installed Unity material resolves the copy in Textures.
                image=bpy.data.images.load(str(atlas),check_existing=False)
            assert tuple(image.size)==((2048,2048) if k else (4096,4096)),(path,image.filepath,image.size[:])
            assert digest(Path(bpy.path.abspath(image.filepath)).resolve())==digest(atlas)
            raw[f'{i}{k}image']=str(atlas)
        raw[f'folder{i}']=str(folder)
    buf=io.BytesIO()
    np.savez(buf,**raw)
    subprocess.run([shutil.which('python') or 'python','-B',str(Path(__file__).resolve()),'--draw'],
                   input=buf.getvalue(),check=True)


def draw():
    from PIL import Image,ImageDraw,ImageFont,PngImagePlugin
    from perf2_sheets import basis,draw_view,framing,tex_array
    d=np.load(io.BytesIO(sys.stdin.buffer.read()))
    size=228
    gap=12;margin=15;band=size+62
    sheet=Image.new('RGB',(margin*2+(2*size+gap)*4-gap,60+2*band+6),(247,247,241))
    pen=ImageDraw.Draw(sheet)
    def font(n):return ImageFont.truetype('C:/Windows/Fonts/msyh.ttc',n)
    ink='#273c3c'
    pen.text((margin,5),'宝箱闭合与开启',font=font(22),fill=ink)
    pen.text((margin,35),'每组左为原件，右为第二轮。两种状态共用取景比例与地面基准。',font=font(15),fill=ink)
    states=['C08_chest','C09_chest_open']
    views=[('正面',0,3),('侧面',90,3),('四分之三',32,19),('锁扣与金属包边',12,9)]
    positions=[d[f'{i}{k}poses'][0] for i in range(2) for k in range(2)]
    all_pos=np.concatenate(positions)
    rows={}
    for i,asset in enumerate(states):
        folder=Path(str(d[f'folder{i}']))
        nr=folder/'numbers.json';numbers=json.loads(nr.read_text(encoding='utf8'))
        y=62+i*band
        rows[asset]=[y,band]
        pen.text((margin,y),f"{asset}    {numbers['before']:,} → {numbers['after']:,} 三角面",font=font(17),fill=ink)
        tex=[tex_array(str(d[f'{i}{k}image'])) for k in range(2)]
        stats=[]
        for j,(label,angle,pitch) in enumerate(views):
            xx=margin+j*(size*2+gap);cam=basis([1,0,0],angle,pitch)
            frame=framing(all_pos,cam) if j!=3 else (np.array([.27,0.,.385])@cam,.52)
            pen.text((xx,y+27),label,font=font(15),fill=ink)
            pair=[]
            for k in range(2):
                im,mask=draw_view(positions[i*2+k],d[f'{i}{k}f'],d[f'{i}{k}uv'],tex[k],cam,frame,size)
                sheet.paste(im,(xx+k*size,y+51))
                pair.append((np.asarray(im,dtype=float),mask))
            (a,m),(b,n)=pair
            union=m|n
            small=union.reshape(size,2,size,2).any((1,3))
            stats.append(dict(view=label,iou=float((m&n).sum()/union.sum()),rgb_mae_255=float(abs(a-b)[small].mean())))
        numbers['review']=dict(views=stats,imported_before=len(d[f'{i}0f']),imported_after=len(d[f'{i}1f']),
                               original_texture=[4096,4096],candidate_texture=[2048,2048],unlit_atlas=True)
        nr.write_text(json.dumps(numbers,ensure_ascii=False,indent=2),encoding='utf8')
    info=PngImagePlugin.PngInfo();info.add_text('chest_state_rows',json.dumps(rows))
    for i in range(2):sheet.save(Path(str(d[f'folder{i}']))/'check.png',pnginfo=info)

if __name__=='__main__':
    if '--draw' in sys.argv:draw()
    else:prepare()
