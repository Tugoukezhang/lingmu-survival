"""Draw textured P7 plates from Blender-evaluated meshes, one scanline at a time."""
import io
from pathlib import Path
import sys

sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw, ImageFont


OUT = Path(__file__).resolve().parents[2]/"art/raw/anim_v4/H01_hero"
NAMES = ("axe_chop","fish_cast","fish_wait","fish_reel","eat","sit_idle")
CHINESE = ("砍树","甩竿","持竿等待","收竿","进食","席地陪伴")
PAPER, FLOOR = (247,246,239),(230,231,218)
INK, TEAL, MUTE = (31,52,48),(30,100,83),(90,103,91)
SWATCH = [(114,73,40),(207,166,91),(53,74,61),(190,54,48),(118,66,36),(155,102,56),(186,136,76)]


def font(size,bold=False):
    return ImageFont.truetype("C:/Windows/Fonts/"+("msyhbd.ttc" if bold else "msyh.ttc"),size)


def text(draw,xy,s,size,color=INK,bold=False):
    draw.text(xy,s,font=font(size,bold),fill=color,anchor="lt")


def unit(x):
    return x/np.linalg.norm(x)


def grip(j):
    mid=j["Right_MiddleProximal"]-j["Right_Hand"]
    f=unit(mid)
    a=j["Right_IndexProximal"]-j["Right_PinkyProximal"]
    a=unit(a-f*(a@f))
    return j["Right_Hand"]+np.linalg.norm(mid)*(.55*f-.28*np.cross(f,a)),a,f


def draw_triangles(points,faces,uv,texture,light,pixels):
    """Orthographic UV/depth rasterization with bounded scratch space and no JIT."""
    h,w=pixels.shape[:2]
    tri=points[faces]
    x0,x1,x2=tri[:,:,0].T
    y0,y1,y2=tri[:,:,1].T
    det=(y1-y2)*(x0-x2)+(x2-x1)*(y0-y2)
    good=np.abs(det)>1e-8
    inv=np.divide(1.,det,out=np.zeros_like(det),where=good)
    da,db,dc,dd=(y1-y2)*inv,(x2-x1)*inv,(y2-y0)*inv,(x0-x2)*inv
    left=np.maximum(0,np.ceil(tri[:,:,0].min(1)-.5).astype(int))
    right=np.minimum(w-1,np.floor(tri[:,:,0].max(1)-.5).astype(int))
    top=np.maximum(0,np.ceil(tri[:,:,1].min(1)-.5).astype(int))
    bot=np.minimum(h-1,np.floor(tri[:,:,1].max(1)-.5).astype(int))
    good &= (right>=left) & (bot>=top)
    lighting=light[faces]
    # Bucket triangle IDs once. On the overview most triangles span only a few rows.
    ids=np.flatnonzero(good)
    heights=bot[ids]-top[ids]+1
    flat=np.repeat(ids,heights)
    ends=np.cumsum(heights)
    scan=top[flat]+np.arange(len(flat))-np.repeat(ends-heights,heights)
    flat=flat[np.argsort(scan,kind="stable")]
    offsets=np.r_[0,np.cumsum(np.bincount(scan,minlength=h))]
    for y in range(h):
        ids=flat[offsets[y]:offsets[y+1]]
        if not len(ids): continue
        widths=right[ids]-left[ids]+1
        face=np.repeat(ids,widths)
        ends=np.cumsum(widths)
        x=left[face]+np.arange(len(face))-np.repeat(ends-widths,widths)
        dx=x+.5-x2[face]
        dy=y+.5-y2[face]
        a=da[face]*dx+db[face]*dy
        b=dc[face]*dx+dd[face]*dy
        c=1-a-b
        hit=(a>=0)&(b>=0)&(c>=0)
        if not np.any(hit): continue
        x,face=x[hit],face[hit]
        weights=np.column_stack((a[hit],b[hit],c[hit]))
        z=np.einsum("ij,ij->i",weights,tri[face,:,2])
        depth=np.full(w,-np.inf)
        np.maximum.at(depth,x,z)
        visible=z==depth[x]
        x,face,weights=x[visible],face[visible],weights[visible]
        tex=np.einsum("ij,ijk->ik",weights,uv[face])%1
        shade=np.einsum("ij,ij->i",weights,lighting[face])
        tx=(tex[:,0]*(texture.shape[1]-1)).astype(int)
        ty=((1-tex[:,1])*(texture.shape[0]-1)).astype(int)
        pixels[y,x]=np.minimum(255,texture[ty,tx]*shade[:,None])


def textured(data, key):
    return Image.open(io.BytesIO(data[key].tobytes())).convert("RGB").resize((1024,1024),Image.Resampling.LANCZOS)


def atlas_uv(uv,slot):
    uv=np.clip(uv,0,1).copy()
    uv[:,:,0]=(1024*slot+.5+uv[:,:,0]*1023)/2304
    uv[:,:,1]=(.5+uv[:,:,1]*1023)/1024
    return uv


def solid_uv(colors):
    u=(2048+16+32*np.asarray(colors))/2304
    return np.tile(np.column_stack((u,np.full(len(u),.5)))[:,None,:],(1,3,1))


def cylinder(start,end,r0,r1,sidecolor,endcolor,count=12):
    a=unit(end-start)
    p=unit(np.cross(a,[1,0,0] if abs(a[0])<.85 else [0,1,0]))
    q=np.cross(a,p)
    dirs=np.array([p*np.cos(t)+q*np.sin(t) for t in 2*np.pi*np.arange(count)/count])
    points=np.vstack((start+r0*dirs,end+r1*dirs,start,end))
    faces=[]; colors=[]
    for i in range(count):
        k=(i+1)%count
        faces.extend(((i,k,k+count),(i,k+count,i+count),(2*count,k,i),(2*count+1,i+count,k+count)))
        col=sidecolor[i%len(sidecolor)] if isinstance(sidecolor,tuple) else sidecolor
        colors.extend((col,col,endcolor,endcolor))
    return points,np.array(faces,np.int32),solid_uv(colors)


def combine(parts):
    points,faces,uv=[],[],[]
    offset=0
    for v,f,t in parts:
        points.append(v); faces.append(f+offset); uv.append(t)
        offset+=len(v)
    return np.vstack(points),np.vstack(faces),np.vstack(uv)


class Plates:
    def __init__(self,d):
        self.d=d
        self.ground=float(d["ground"])
        atlas=Image.new("RGB",(2304,1024))
        atlas.paste(textured(d,"texture"),(0,0)); atlas.paste(textured(d,"axe_texture"),(1024,0))
        box=ImageDraw.Draw(atlas)
        for i,rgb in enumerate(SWATCH):
            box.rectangle((2048+i*32,0,2079+i*32,1023),fill=rgb)
        self.atlas=np.asarray(atlas)
        self.bones=list(d["bones"])
        self.hero_uv=atlas_uv(d["uv"],0)
        self.axe_uv=atlas_uv(d["axe_uv"],1)
        self.times=d["frame_labels"]
        self.models=[]
        self.tips=[]
        for i,xyz in enumerate(d["poses"]):
            j=dict(zip(self.bones,d["joints"][i]))
            point,a,f=grip(j)
            basis=np.stack((np.cross(f,a),a,f))
            self.tips.append(point+d["axe_tip"]@basis)
            parts=[(xyz,d["faces"],self.hero_uv)]
            clip=NAMES[i//4]
            if clip=="axe_chop":
                parts.append((point+d["axe"]@basis,d["axe_faces"],self.axe_uv))
            if clip.startswith("fish"):
                # A grip-sized proxy lets reviewers see both palms and the casting direction.
                shaft=lambda distance: point+a*distance
                parts.extend((cylinder(shaft(-.085),shaft(.065),.012,.011,0,1),
                              cylinder(shaft(.065),shaft(.37),.009,.0055,1,1),
                              cylinder(shaft(.37),shaft(.60),.0055,.002,2,2)))
                for band in (-.063,.035,.065,.37):
                    r=.0125 if band<.07 else .006
                    parts.append(cylinder(shaft(band),shaft(band+.008),r,r,2,2))
            if clip=="eat":
                pouch=j["Hips"]+np.array([-.111,.021,-.030])
                bottom=pouch-[0,0,.015]
                opening=pouch+[0,0,.031]
                parts.extend((cylinder(bottom,opening,.025,.032,0,0,10),
                              cylinder(opening,opening+[0,0,.009],.033,.030,1,0,10)))
                # Both preview props follow the sampled hip and finger landmarks.
                top=point+f*.017
                if self.times[i]>3 and self.times[i]<=18:
                    parts.extend((cylinder(top-[0,0,.015],top,.010,.022,3,3,10),
                                  cylinder(top,top+[0,0,.018],.022,.008,3,3,10)))
            self.models.append(combine(parts))

    def draw_model(self,m,camera,size,centre,scale,marker=None):
        xyz,faces,uv=m; camera=unit(np.asarray(camera,float)); right=unit(np.cross((0,0,1),camera))
        up=np.cross(camera,right); w,h=size; rel=xyz-centre
        def screen(v):
            return np.stack((w*.5+v@right*scale,h*.5-v@up*scale),axis=-1)
        xy=screen(rel); points=np.column_stack((xy*2,rel@camera))
        pixels=np.empty((2*h,2*w,3),np.uint8); pixels[:]=PAPER
        # A single common ground plane and projection for all four samples.
        base=np.array([centre[0],centre[1],self.ground])
        floor=int(2*screen(base-centre)[1]); pixels[max(0,floor):]=FLOOR
        if 0<=floor<2*h: pixels[floor:floor+2]=(189,195,179)
        normals=np.zeros_like(xyz)
        normal=np.cross(xyz[faces[:,1]]-xyz[faces[:,0]],xyz[faces[:,2]]-xyz[faces[:,0]])
        for column in faces.T: np.add.at(normals,column,normal)
        normals/=np.maximum(1e-12,np.linalg.norm(normals,axis=1,keepdims=True))
        diffuse=normals@(.62*camera-.32*right+.66*up)
        shade=.83+.23*np.maximum(0,diffuse)
        draw_triangles(points,faces,uv,self.atlas,shade,pixels)
        im=Image.fromarray(pixels).resize(size,Image.Resampling.LANCZOS)
        if marker is not None:
            x,y=screen(marker-centre)
            dr=ImageDraw.Draw(im)
            dr.ellipse((x-9,y-9,x+9,y+9),outline=(255,249,226),width=4)
            dr.ellipse((x-9,y-9,x+9,y+9),outline=(164,74,38),width=2)
        return im

    def fit(self,models,cameras,size,margin):
        xyz=np.vstack([model[0] for model in models])
        lo,hi=xyz.min(0),xyz.max(0); lo[2]=min(lo[2],self.ground)
        centre=(lo+hi)*.5
        span=[]
        for c in cameras:
            cam=unit(np.asarray(c)); right=unit(np.cross((0,0,1),cam)); up=np.cross(cam,right)
            v=xyz-centre
            span.extend((max(abs(v@right))*2/(size[0]-2*margin),max(abs(v@up))*2/(size[1]-2*margin)))
        return centre,1/max(span)

    def overview(self):
        width,margin,cell,h=1328,24,320,207
        band=48+2*h+22
        im=Image.new("RGB",(width,90+band*len(NAMES)+46),PAPER)
        d=ImageDraw.Draw(im);d.rectangle((0,0,width,78),fill=INK)
        text(d,(25,15),"主角动作总览",33,PAPER,True)
        text(d,(width-315,33),"H01  /  RIG V4      ·      24 FPS",18,(204,222,204))
        cams=((0,-1,0),(-1,0,0))
        for i,name in enumerate(NAMES):
            top=90+band*i
            d.rectangle((margin,top,width-margin,top+39),fill=(221,230,215))
            text(d,(margin+10,top+9),f"{CHINESE[i]}   /   {name}",20,TEAL,True)
            models=self.models[4*i:4*i+4]
            centre,scale=self.fit(models,cams,(cell,h),6)
            for k,model in enumerate(models):
                x=margin+k*cell
                for row,cam in enumerate(cams):
                    y=top+44+row*h
                    img=self.draw_model(model,cam,(cell,h),centre,scale)
                    im.paste(img,(x,y))
                    text(d,(x+7,y+5),("正面","右侧")[row],13,MUTE)
                frame=self.times[4*i+k]
                text(d,(x+9,top+2*h+48),f"F {frame:g}     /     {frame/24:.3f} s",14,MUTE)
        text(d,(margin,im.height-30),"帧从 0 计。斧子使用游戏模型，鱼竿、腰包和食物为动作示意道具。",16,MUTE)
        im.save(OUT/"clips_overview.png")

    def keyposes(self):
        ids=(0,2,3); width,cell=1452,464
        im=Image.new("RGB",(width,632),PAPER);d=ImageDraw.Draw(im)
        d.rectangle((0,0,width,89),fill=INK)
        text(d,(28,16),"砍树  /  三张关键姿势",35,PAPER,True)
        text(d,(28,62),"axe_chop     ·     24 fps",16,(205,220,204))
        text(d,(width-398,46),"游戏从 1.05 s 切入，0.40 s 后命中",18,(218,228,205))
        tip=self.tips[2]
        # Fixed game reach of 1 m, expressed in source model units.
        centre_xy=np.array((0.,-float(self.d["height"])/1.35))
        base=np.r_[centre_xy,self.ground]
        radius=.16*float(self.d["height"])/1.35
        trunk=cylinder(base,base+[0,0,.62],radius,radius,(4,4,5,4,5,5),6,32)
        models=[combine((self.models[i],trunk)) for i in ids]
        cam=(-.94,-.29,.11)
        centre,scale=self.fit(models,(cam,),(cell,367),15)
        titles=("肩后起斧","前脚承重 · 命中","回弹收势")
        desc=("骨盆移向后脚，斧刃越过右肩。","斧刃接触树干靠镜头的一侧。","斧柄回升，重心从前脚收回。")
        for k,(idx,m) in enumerate(zip(ids,models)):
            x=24+cell*k
            text(d,(x+8,111),titles[k],24,TEAL,True)
            fr=self.times[idx]
            text(d,(x+8,149),f"F {fr:g}    /    {fr/24:.3f} s",17,MUTE)
            im.paste(self.draw_model(m,cam,(cell,367),centre,scale,tip if k==1 else None),(x,181))
            text(d,(x+8,561),desc[k],17,INK)
        d.line((26,601,width-26,601),fill=(181,191,176))
        text(d,(28,610),"镜头在主角右前方。树干中心距角色 1 米，半径 0.16 米。圆圈标出游戏斧尖。",14,MUTE)
        im.save(OUT/"axe_chop_keyposes.png")


if __name__=="__main__":
    with np.load(io.BytesIO(sys.stdin.buffer.read()),allow_pickle=False) as file:
        plates=Plates(dict(file))
    plates.overview()
    plates.keyposes()
