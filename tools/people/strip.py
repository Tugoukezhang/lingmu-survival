"""python -B strip.py <film> <from> <to> <step> [cols] [x0,y0,x1,y1] [cell width]: pictures of a film side by side -> scratch film.jpg"""
import sys; from PIL import Image, ImageDraw; from pathlib import Path
film,a,b,step=sys.argv[1],int(sys.argv[2]),int(sys.argv[3]),int(sys.argv[4]); cols=int(sys.argv[5]) if len(sys.argv)>5 else 14; box=[int(x) for x in (sys.argv[6] if len(sys.argv)>6 else '130,10,350,265').split(',')]; W=int(sys.argv[7]) if len(sys.argv)>7 else 139
F=Path('D:/Codex/lingmu-survival/art/raw/shots/film')/film; fs=sorted(F.glob('*.jpg'))[a:b:step]; H=int(W*(box[3]-box[1])/(box[2]-box[0])); rows=-(-len(fs)//cols); S=Image.new('RGB',(cols*W,rows*H)); d=ImageDraw.Draw(S)
for i,f in enumerate(fs): S.paste(Image.open(f).crop(box).resize((W,H),Image.LANCZOS),((i%cols)*W,(i//cols)*H)); d.text(((i%cols)*W+3,(i//cols)*H+2),f.stem,fill=(0,0,0))
S.save('C:/Users/1/AppData/Local/Temp/claude/s/338995556926/scratchpad/'+(sys.argv[8] if len(sys.argv)>8 else 'film')+'.jpg',quality=88); print(S.size,len(fs))
