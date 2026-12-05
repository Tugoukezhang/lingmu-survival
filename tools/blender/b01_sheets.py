"""Textured turnaround and clip contact sheets. Receives v4 mesh samples over stdin."""
import io
from pathlib import Path
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from rig_v4_plates import draw_triangles


def render(d):
    poses, faces, uv = d["poses"], d["faces"], d["uv"]
    tex = Image.open(str(d["texture"])).convert("RGB")
    tex.thumbnail((2048, 2048), Image.Resampling.LANCZOS)
    texture = np.ascontiguousarray(tex)
    output = Path(str(d["out"]))
    output.mkdir(parents=True, exist_ok=True)
    labels, clips = d["labels"], d["clips"]
    cameras = [(0, 1, 0), (1, 0, 0), (-.69, 1, .18)]
    views = ["正面", "侧面", "四分之三"]
    cell, margin, band = 350, 12, 28
    fonts = Path("C:/Windows/Fonts")
    title = ImageFont.truetype(str(fonts / "msyhbd.ttc"), 24)
    font = ImageFont.truetype(str(fonts / "msyh.ttc"), 16)
    ink, paper = (44, 56, 64), (245, 243, 238)
    for clip in dict.fromkeys(clips.tolist()):
        ids = np.flatnonzero(clips == clip)
        header=109 if "notes" in d else 82
        sheet = Image.new("RGB", (3*cell+4*margin, header+len(ids)*(cell+band)+margin), paper)
        pen = ImageDraw.Draw(sheet)
        pen.text((margin,8), "雾林之主   /   "+clip, fill=ink, font=title)
        if "notes" in d:
            pen.text((margin,47),str(d["notes"][ids[0]]),fill=ink,font=font)
        for j, view in enumerate(views):
            pen.text((margin+j*(cell+margin),header-28), view, fill=ink, font=font)
        # Keep a fixed orthographic scale and origin across frames and takes.
        centre = np.array([0., 0., .495])
        for row, index in enumerate(ids):
            xyz = poses[index]
            normals = np.zeros_like(xyz)
            tri = xyz[faces]
            n = np.cross(tri[:,1]-tri[:,0],tri[:,2]-tri[:,0])
            for col in faces.T:
                np.add.at(normals, col, n)
            normals /= np.maximum(1e-12,np.linalg.norm(normals,axis=1,keepdims=True))
            for j, v in enumerate(cameras):
                cam = np.array(v)/np.linalg.norm(v)
                right = np.cross([0,0,1],cam)
                right /= np.linalg.norm(right)
                up = np.cross(cam,right)
                centre=np.array([0.,0.,.495])
                span = 1.44
                if clip=="rest" and row==2:
                    span=.66
                    centre=np.array([0.,.061,.433])
                if clip=="perch":
                    centre[2]=.31
                    span=1.57
                rel = xyz-centre
                scale = 2*cell/span
                projected = np.column_stack((cell+scale*(rel@right),cell-scale*(rel@up),rel@cam))
                light = .84+.22*np.maximum(0,normals@(.64*cam+.60*up-.30*right))
                pixels = np.empty((2*cell,2*cell,3),np.uint8)
                pixels[:] = (219,228,229)
                ground = int(cell+scale*centre[2]*up[2])
                if clip=="perch":
                    ledge=Image.fromarray(pixels)
                    draw=ImageDraw.Draw(ledge)
                    pts=np.array([[-.158,-.074,0],[.244,-.074,0],[.244,.20,0],[-.158,.20,0]])
                    def project(vertices):
                        d=vertices-centre
                        return list(map(tuple,np.column_stack((cell+scale*(d@right),cell-scale*(d@up)))))
                    for k in range(4):
                        edge=pts[[k,(k+1)%4]]
                        draw.polygon(project(np.vstack((edge,edge[::-1]-[0,0,.045]))),fill=(191,203,203))
                    draw.polygon(project(pts),fill=(206,216,214))
                    pixels=np.array(ledge)
                else:
                    pixels[ground:] = (205,216,216)
                    pixels[ground:ground+2] = (167,184,184)
                draw_triangles(projected, faces, uv, texture, light, pixels)
                tile = Image.fromarray(pixels).resize((cell,cell),Image.Resampling.LANCZOS)
                if clip=="rest" and row==1 and "bones" in d:
                    overlay=ImageDraw.Draw(tile)
                    for bone,name in zip(d["bones"],d["bone_names"]):
                        rel=bone-centre
                        xy=np.column_stack(((cell+scale*(rel@right))/2,(cell-scale*(rel@up))/2))
                        color=(35,120,139) if name.endswith(".L") else (164,76,50)
                        if name=="Lantern":color=(196,126,3)
                        overlay.line(list(map(tuple,xy)),fill=color,width=2)
                        bx,by=xy[0]
                        overlay.ellipse((bx-2,by-2,bx+2,by+2),fill=color)
                x,y = margin+j*(cell+margin),header+row*(cell+band)
                sheet.paste(tile,(x,y))
                pen.text((x,y+cell+2),str(labels[index]),fill=ink,font=font)
        sheet.save(output / (clip+".png"), optimize=True)


if __name__ == "__main__":
    with np.load(io.BytesIO(sys.stdin.buffer.read()), allow_pickle=False) as data:
        render(data)
        if "original" in data:
            render(dict(poses=data["original"][None],faces=data["source_faces"],uv=data["source_uv"],
                        texture=data["texture"],out=data["out"],clips=np.array(["source"]),
                        labels=["Tripo 原始模型"],notes=["21,124 个多边面  ·  35,093 个三角面  ·  原始 4096 贴图"]))
