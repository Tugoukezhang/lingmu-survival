# // 12-13 (QV, review round 11): Recover the shipped bounds including planted skirts before fitting the Blender sculpts. 建议
"""Blender background mode, --python tools/blender/qvs_stones.py -- --bake --check. Only the packed region and review files are written."""
from math import cos, sin, exp, pi, sqrt, hypot, tau
from pathlib import Path
import struct
import sys

ROOT = Path(__file__).resolve().parents[2]
KIT = ROOT / "unity/Assets/Scripts/World/StoneKit.cs"
OUT = ROOT / "art/raw/qvs_check"


# // 12-13 (QV, review round 11): Match System.Random(seed) in the old RockMesh and the untouched skirt. 建议
def rolls(seed):
    m = 2147483647
    a = [0] * 56
    a[55] = last = 161803398 - abs(seed)
    k = 1
    for i in range(1, 55):
        j = i * 21 % 55
        a[j], k, last = k, (last - k) % m, k
    for _ in range(4):
        for i in range(1, 56):
            a[i] = (a[i] - a[1 + (i + 30) % 55]) % m
    i, j = 0, 21
    while True:
        i, j = i % 55 + 1, j % 55 + 1
        a[i] = (a[i] - a[j]) % m
        yield a[i] / m


# // 12-13 (QV, review round 11): Reproduce the old rim extremes independently of the replacement mesh. Coordinates here are Unity XYZ. 建议
def envelope(index):
    r = rolls(7919 * (index + 1)).__next__
    bumps = []
    for _ in range(9):
        x, y, z = r()*2-1, r()*1.4-.4, r()*2-1
        l = sqrt(x*x+y*y+z*z)
        bumps.append((x/l, y/l, z/l, (r()-.35)*.32, (0.5+r()*.7)*.35))
    sx, sy, sz = .9+.3*r(), .55+.3*r(), .75+.3*r()
    peak = bottom = 0
    rim = []
    for i in range(24):
        a = tau*i/24
        radius = 0
        for j in range(15):
            t = pi*j/14
            x, y, z = sin(t)*cos(a), cos(t), sin(t)*sin(a)
            d = .5*(1 + sum(amp*exp((x*u+y*v+z*w-1)/width) for u,v,w,amp,width in bumps))
            h = sy*y*d
            if h < -.12:
                h = -.12-(h+.12)*.15
            peak, bottom = max(peak, h+.1), min(bottom, h+.1)
            radius = max(radius, sin(t)*d)
        rim.append((cos(a)*sx*radius, sin(a)*sz*radius))
    turn, phase = r()*tau, r()
    return rim, bottom, peak, r, turn, phase


def bounds(points):
    return tuple((min(axis), max(axis)) for axis in zip(*points))


def size(box):
    return tuple(b-a for a,b in box)


# // 12-13 (QV, review round 11): Include the actual protruding blade tips, midpoints and loose chips in the budget. 建议
def skirt(rim, bottom, peak, r):
    (xmin,xmax), (zmin,zmax) = bounds(rim)
    verts, faces, colours = [], [], []

    def bud(x, z, u, v, h, wide, narrow, sides, low, high):
        i = len(verts)
        verts.extend([(x,bottom,z), (u,h,v)])
        colours.extend([low, high])
        for j in range(sides):
            a = tau*j/sides
            xx = x+(u-x)*.46 + cos(a)*dx*narrow - sin(a)*dz*wide
            zz = z+(v-z)*.46 + cos(a)*dz*narrow + sin(a)*dx*wide
            verts.append((xx, bottom+(h-bottom)*.46, zz))
            colours.append(tuple(.42*l+.58*t for l,t in zip(low,high)))
            b, c = i+2+j, i+2+(j+1)%sides
            faces.extend([(i,b,c), (i+1,c,b)])

    for i in range(4):
        j = 6*i+3
        t = r()*.56
        x,z = (a+(b-a)*t for a,b in zip(rim[j],rim[j+1]))
        dx,dz = x/hypot(x,z),z/hypot(x,z)
        w = max(0, min(1, min(x-xmin,xmax-x,z-zmin,zmax-z)/.18))
        h = .2*(.86+.24*r())
        for blade in [-1,0,1]:
            bx,bz = x-dz*blade*.022*w, z+dx*blade*.022*w
            d = (.052+.044*r())*w
            u,v = bx+dx*d-dz*blade*.067*w,bz+dz*d+dx*blade*.067*w
            tip = min(peak,h*(.6+.23*r() if blade else 1))
            a = r()
            bud(bx,bz,u,v,tip,.036*w,.019*w,3,(62,115,58),(129+13*a,190+6*a,104-31*a))
        d = (.095 if i%2 == 0 else -.095)*w
        x,z = x+dx*.067*w-dz*d,z+dz*.067*w+dx*d
        bud(x,z,x,z,bottom+.097*(.84+.24*r()),.060*w,.042*w,4,(170,175,164),(234,215,184))
    return verts, faces, colours


# // 12-13 (QV, review round 11): The old shoulder and bevel are inside the widest ring. The pole and base give the two vertical limits. 建议
def baseline(index):
    rim, bottom, peak, r, *_ = envelope(index)
    leaves, tris, _ = skirt(rim, bottom, peak, r)
    body = [(x,0,z) for x,z in rim] + [(0,peak,0),(0,bottom,0)]
    return bounds(body), bounds(body+leaves), 24*(10*2+2)+len(tris)


if __name__ == "__main__" and "--baseline" in sys.argv:
    for i in range(12):
        body, box, n = baseline(i)
        print(i, n, " ".join("%.4f" % x for x in size(box)), "ratio", round(size(box)[1]/max(size(box)),3),
              "range", [(round(a,4), round(b,4)) for a,b in body])


# // 12-13 (QV, review round 11): Fit the low slabs and the split forms to the natural aspect ratios of the original slots. 建议
FAMILY = ("slab", "river", "split", "slab", "river", "chunk", "chunk", "river", "slab", "chunk", "split", "split")
# Toe profiles, XY taper, crown shear, pitch and roll. Every base has a planted face.
PROFILES = {
    0: ([(-.51,-.17),(-.22,-.46),(.34,-.37),(.54,-.02),(.25,.36),(-.42,.28)], .93,.88,-.02,.04,.034,-.042),
    3: ([(-.49,-.31),(.21,-.39),(.54,-.11),(.38,.34),(-.13,.40),(-.56,.14)], .98,.79,.03,.02,-.08,.06),
    8: ([(-.54,-.08),(-.33,-.37),(.18,-.39),(.50,.02),(.39,.36),(-.28,.34)], .83,.97,.04,-.035,.01,.08),
    2: ([(-.48,-.26),(.12,-.48),(.49,-.21),(.40,.31),(-.07,.44),(-.42,.24)], .67,.48,-.07,.04,-.23,-.07),
    10: ([(-.41,-.34),(.34,-.40),(.5,.12),(.03,.38),(-.37,.25),(-.52,-.11)], .73,.56,.055,-.01,.29,.05),
    11: ([(-.50,-.17),(-.29,-.40),(.47,-.31),(.38,.30),(-.24,.42)], .65,.62,-.04,-.02,-.18,.12),
    5: ([(-.48,-.14),(-.05,-.48),(.46,-.13),(.34,.29),(-.30,.35)], .79,.82,.05,.06,.42,-.22),
    6: ([(-.5,-.29),(.23,-.36),(.49,.08),(.03,.41),(-.48,.21)], .66,.74,-.11,-.09,-.37,.18),
    9: ([(-.49,-.1),(-.23,-.33),(.48,-.28),(.36,.29),(-.13,.39)], .74,.80,.10,.035,.29,.21),
}


# // 12-13 (QV, review round 11): Convex blanks, a tapering chisel, and two scales of bevel leave broad planar highlights. 建议
def hull(points):
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in points]
    bmesh.ops.convex_hull(bm, input=vs)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bmesh.ops.dissolve_limit(bm, angle_limit=.001, verts=list(bm.verts), edges=list(bm.edges))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    data = bpy.data.meshes.new("rough")
    bm.to_mesh(data)
    bm.free()
    ob = bpy.data.objects.new("rough", data)
    bpy.context.scene.collection.objects.link(ob)
    return ob


# // 12-13 (QV, review round 11): Spend detail on the lit faces. Preserve the original XZ footprint and planted minimum. 建议
def simplify(ob, i, budget):
    work = ob.copy()
    work.data = ob.data.copy()
    bpy.context.scene.collection.objects.link(work)
    apply(work, "DECIMATE", ratio=min(1.,budget/len(work.data.polygons)), use_collapse_triangulate=True)
    bm = bmesh.new()
    bm.from_mesh(work.data)
    discard(work)
    # // 12-13 (QV, review round 11): Keep nearby edges on opposite sides of a chip distinct after collapse. 建议
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00008)
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    box,_,_ = baseline(i)
    bx,by,bz = box
    scale = {"slab":.918,"split":1.085,"river":1.,"chunk":1.}[FAMILY[i]]
    target = (bx,(-bz[1],-bz[0]),(by[0],by[1]*scale))
    source = bounds([v.co for v in bm.verts])
    for v in bm.verts:
        v.co = [a+(q-u)*(b-a)/(w-u) for q,(u,w),(a,b) in zip(v.co,source,target)]
    bm.normal_update()
    # // 12-13 (QV, review round 11): Large planes need an interior sample for the wash, not a dense remesh of the hidden base. 建议
    edges = [e for e in bm.edges if e.calc_length()>.225 and any(f.normal.z>.46 for f in e.link_faces)]
    if edges:
        bmesh.ops.subdivide_edges(bm,edges=edges,cuts=1)
    bmesh.ops.triangulate(bm, faces=list(bm.faces),quad_method='BEAUTY')
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.normal_update()
    bm.verts.index_update()
    # // 12-13 (QV, review round 11): A grazing boolean can leave an empty wire or a boundary triangle. Close it before validating the hull. 建议
    loose = [e for e in bm.edges if e.is_wire]
    if loose:
        bmesh.ops.delete(bm,geom=loose,context='EDGES')
    gap = [e for e in bm.edges if e.is_boundary]
    if gap:
        bmesh.ops.holes_fill(bm,edges=gap,sides=0)
        bmesh.ops.triangulate(bm,faces=list(bm.faces))
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.normal_update()
        bm.verts.index_update()
    if not all(e.is_manifold for e in bm.edges):
        print('discard open hull',i,budget,flush=True)
        bm.free()
        return None
    vs = [v.co.copy() for v in bm.verts]
    fs = [tuple(v.index for v in f.verts) for f in bm.faces]
    top = target[2][1]
    # // 12-13 (QV, review round 11): The crease term sees adjacent higher rock only on concave lips. No sun or camera dependency. 建议
    distance = []
    for v in bm.verts:
        x,y,z = v.co
        sheltered = any(e.other_vert(v).co.z>z+.04 and v.normal.dot(e.other_vert(v).co-v.co)>.035
                        for e in v.link_edges)
        facing = min(v.normal.z, min(f.normal.z for f in v.link_faces)+.35)
        u = x*cos(i*2.1)+y*sin(i*2.1)
        t = y*cos(i*2.1)-x*sin(i*2.1)
        noise = .054*sin(18*u+8*t+i) + .046*cos(22*t-6*u) + .029*sin(38*t+23*u+i)
        patch = .39-hypot((u+.13)*.83,(t+.015)*1.13)+noise
        angle = .15*(facing-(.18 if sheltered else .54)) + .36*noise
        distance.append(min(patch, angle, z-.46*top))
    bm.free()
    return vs, fs, distance


# // 12-13 (QV, review round 11): Split crossing edges once on either side of the moss boundary. Reuse vertices so there is no extra layer or seam. 建议
def feather(vs, fs, d, i):
    lines = []
    for face in fs:
        hits = []
        for a,b in zip(face,face[1:]+face[:1]):
            if (d[a]<0) != (d[b]<0):
                hits.append(vs[a].lerp(vs[b], d[a]/(d[a]-d[b])))
        if hits:
            lines.append(hits)
    assert lines
    from mathutils.geometry import intersect_point_line
    def distance(p,a,b):
        if (a-b).length_squared<1e-10:
            return (a-p).length
        q,t = intersect_point_line(p,a,b)
        return (p-(a if t<0 else b if t>1 else q)).length
    d = [min(distance(p,a,b) for a,b in lines) * (1 if s>=0 else -1) for p,s in zip(vs,d)]
    # // 12-13 (QV, review round 11): Clip each original triangle directly into three regions. Do not triangulate the first cut before inserting the second one. 建议
    half = .020
    cuts = {}
    def cross(a,b,level):
        key = min(a,b),max(a,b),level
        if key not in cuts:
            t = (level-d[a])/(d[b]-d[a])
            p = vs[a].lerp(vs[b], t)
            if (p-vs[a]).length < .001:
                cuts[key] = a
            elif (p-vs[b]).length < .001:
                cuts[key] = b
            else:
                cuts[key] = len(vs)
                vs.append(p)
                d.append(level)
        return cuts[key]
    new = []
    for face in fs:
        for lo,hi in ((-10,-half),(-half,half),(half,10)):
            poly = []
            for a,b in zip(face,face[1:]+face[:1]):
                if lo<=d[a]<=hi:
                    poly.append(a)
                for z in ((lo,hi) if d[a]<d[b] else (hi,lo)):
                    if (d[a]-z)*(d[b]-z)<0:
                        poly.append(cross(a,b,z))
            poly = list(dict.fromkeys(poly))
            if len(poly)<3:
                continue
            if len(poly)>3:
                # // 12-13 (QV, review round 11): Prefer short interior diagonals on the narrow feather strip. 建议
                rings = [poly[k:]+poly[:k] for k in range(len(poly))]
                poly = min(rings,key=lambda p:sum((vs[p[0]]-vs[j]).length_squared for j in p[2:-1]))
            new.extend((poly[0],poly[j-1],poly[j]) for j in range(2,len(poly)))
    fs = new

    # // 12-13 (QV, review round 11): Lichen tips and fern hollows use two pigments from the old wash. Leave stone brush marks visible. 建议
    attrs = []
    for (x,y,z),s in zip(vs,d):
        tone = max(0,min(1,.53+.32*sin(14*x+7*y+i)+.26*cos(18*y-5*z)+.16*sin(22*x-17*y)))
        attrs.append((round(tone*255),round(211*max(0,min(1,.5+s/(2*half))))))
    return vs,fs,attrs


# // 12-13 (QV, review round 11): Right-handed axis rotation, signed 0.05 mm positions and byte indices keep both normals and footprint. 建议
def bake_one(i):
    ob = sculpt(i)
    lo,hi = 90,465
    best = None
    while hi>=lo:
        n = (hi+lo)//2
        base = simplify(ob,i,n)
        if not base:
            hi = n-1
            continue
        v,f,c = feather(*base,i)
        if len(f)>490:
            hi = n-1
        else:
            if not best or len(f)>len(best[1]):
                best = v,f,c
            lo = n+1
    discard(ob)
    assert best, (i,'no closed candidate')
    v,f,c = best
    # // 12-13 (QV, review round 11): If the next decimation step crosses the budget, subdivide long planar edges without moving the outline. 建议
    while len(f)<450:
        a,b = max(((a,b) for face in f for a,b in zip(face,face[1:]+face[:1])),
                  key=lambda edge:(v[edge[0]]-v[edge[1]]).length_squared)
        k = len(v)
        v.append((v[a]+v[b])*.5)
        c.append(tuple((x+y)//2 for x,y in zip(c[a],c[b])))
        new = []
        for face in f:
            if a not in face or b not in face:
                new.append(face)
                continue
            j = next(j for j in face if j!=a and j!=b)
            x,y = face[(face.index(j)+1)%3],face[(face.index(j)+2)%3]
            new.extend([(j,x,k),(j,k,y)])
        f = new
    data = bytearray([len(v)])
    for (x,y,z),(tone,weight) in zip(v,c):
        data.extend(struct.pack("<hhhBB",round(x*20000),round(z*20000),round(-y*20000),tone,weight))
    for tri in f:
        data.extend(tri)
    return data


# // 12-13 (QV, review round 11): Decode the exact bytes shipped to the player, including quantization, before measuring. 建议
def unpack(data):
    pts = []
    attrs = []
    n = data[0]
    for j in range(n):
        x,y,z,t,a = struct.unpack_from("<hhhBB",data,1+8*j)
        pts.append((x/20000,y/20000,z/20000))
        attrs.append((t,a))
    return pts, list(struct.iter_unpack("BBB", data[1+8*n:])), attrs


def check(i,data):
    v,f,c = unpack(data)
    edges = [(a,b) for face in f for a,b in zip(face,face[1:]+face[:1])]
    assert len(set(edges))==len(edges) and set(edges)=={(b,a) for a,b in edges}
    assert len(v)-len(edges)//2+len(f)==2
    rim,bottom,peak,r,*_ = envelope(i)
    # // 12-13 (QV, review round 11): Include the runtime quantized profile when validating the full assembly. 建议
    rim = [(round(x*20000)/20000,round(z*20000)/20000) for x,z in rim]
    bottom,peak = round(bottom*20000)/20000,round(peak*20000)/20000
    leaves,tris,_ = skirt(rim,bottom,peak,r)
    body,old,old_n = baseline(i)
    new = bounds(v+leaves)
    count = len(f)+len(tris)
    for before,after in [(body,bounds(v)),(old,new)]:
        assert all(.9<=x/y<=1.1 for x,y in zip(size(after),size(before)))
    assert .85<=count/old_n<=1.15 and .85<=len(f)/528<=1.15
    old_size, new_size = [','.join('%.5f'%x for x in size(box)) for box in (old,new)]
    print(i,FAMILY[i],len(v),count,old_size,'->',new_size,'moss',sum(a>105 for _,a in c),flush=True)
    return [i,FAMILY[i],old_n,count,*size(old),*size(new),*sum(old,()),*sum(new,())]


# // 12-13 (QV, review round 11): A single bounded region lets a later bake replace only data, never handwritten logic. 建议
START = '        #region QV stone bake'
END = '        #endregion'


def bake():
    import csv
    OUT.mkdir(parents=True,exist_ok=True)
    # // 12-13 (QV, review round 11): Constant primitive arrays compile to blobs without permanent managed base64 strings. 建议
    lines = [START, '        // 12-13 (QV, review round 11): tools/blender/qvs_stones.py stores the old foot, peak and XZ rim for skirts and cobbles. 建议',
             '        static short[] Profile(int index) => index switch', '        {']
    end = ['            _ => throw new System.ArgumentOutOfRangeException(nameof(index))','        };']
    for i in range(12):
        rim, bottom, peak, *_ = envelope(i)
        vals = [round(x*20000) for x in [bottom,peak,*sum(rim,())]]
        lines.append('            %d => new short[] { %s },'%(i,','.join(map(str,vals))))
    lines.extend(end+['', '        // 12-13 (QV, review round 11): Vertex count, little-endian XYZ shorts, tone and coverage bytes, then triangle indices. 建议',
                      '        static byte[] Sculpt(int index) => index switch', '        {'])
    rows = []
    for i in range(12):
        data = bake_one(i)
        rows.append(check(i,data))
        lines.append('            // 12-13 (QV, review round 11): '+FAMILY[i]+' fitted to its original footprint. 建议')
        lines.append('            %d => new byte[] {'%i)
        lines.extend('                '+','.join(map(str,data[k:k+32]))+',' for k in range(0,len(data),32))
        lines.append('            },')
    lines.extend(end+[END])
    if '--bake' in sys.argv:
        src = KIT.read_bytes().decode('utf8')
        a,b = src.index(START),src.index(END,src.index(START))+len(END)
        eol = '\r\n' if '\r\n' in src else '\n'
        KIT.write_bytes((src[:a]+eol.join(lines)+src[b:]).encode('utf8'))
        with (OUT/'bounds.csv').open('w',newline='',encoding='utf8') as out:
            w = csv.writer(out)
            w.writerow(['index','family','old_tri','new_tri']+[p+'_'+a for p in ['old','new'] for a in 'xyz']+
                       [p+'_'+a+'_'+k for p in ['old','new'] for a in 'xyz' for k in ('min','max')])
            w.writerows([[round(x,6) if isinstance(x,float) else x for x in row] for row in rows])


def apply(ob, name, **params):
    mod = ob.modifiers.new(name,name)
    for k,v in params.items():
        setattr(mod,k,v)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=mod.name)


def discard(ob):
    data = ob.data
    bpy.data.objects.remove(ob, do_unlink=True)
    bpy.data.meshes.remove(data)


def cut(ob, points):
    tool = hull(points)
    apply(ob, "BOOLEAN", operation='DIFFERENCE', object=tool, solver='EXACT')
    discard(tool)


def bevel(ob, width, segments, angle):
    apply(ob, "BEVEL", width=width, segments=segments, angle_limit=angle,
          limit_method='ANGLE', use_clamp_overlap=True, harden_normals=False)


# // 12-13 (QV, review round 11): Chisel along a shoulder rather than perturbing every vertex. Rivers get a worn, asymmetric cross section. 建议
def sculpt(i):
    family = FAMILY[i]
    if family == "river":
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=3, radius=.5)
        pts = []
        for v in bm.verts:
            x,y,z = v.co
            tilt = {1:.19,4:-.25,7:.06}[i]
            pts.append((x*(1-.33*y)+z*tilt, y+.18*x*x, max(-.012,.19+.69*z+tilt*y)))
        bm.free()
        ob = hull(pts)
    else:
        poly,sx,sy,dx,dy,a,b = PROFILES[i]
        h = {"slab":.37, "split":.64, "chunk":.5}[family]
        pts = [(x,y,-.015) for x,y in poly]
        pts += [(x*sx+dx,y*sy+dy,h+a*x+b*y) for x,y in poly]
        ob = hull(pts)
        if family == "split":
            pos, skew, lean, root, width = {2:(.05,.14,-.17,.22,.086),10:(-.12,-.19,.18,.18,.112),
                                              11:(.09,.36,.09,.135,.073)}[i]
            cut(ob,[(pos+skew*y+lean*(z-root)+s*w,y,z)
                    for y in (-1.,1.) for z,w in ((root,.009),(1.1,width*2)) for s in (-1,1)])
        if family != "chunk":
            bevel(ob, {"slab":.065, "split":.05}[family], 5, .22)
    # // 12-13 (QV, review round 11): Small offset blows expose a short ledge, while the broken family loses a full corner. 建议
    x,y,z = {0:(.14,-.38,.29), 1:(-.32,-.28,.33), 2:(-.29,-.25,.53), 3:(-.27,-.32,.30),
             4:(.36,-.18,.39),5:(-.29,-.24,.25),6:(.21,-.24,.21),7:(.22,-.34,.34),
             8:(-.07,-.38,.25),9:(.35,-.23,.30),10:(.28,-.28,.43),11:(-.24,-.29,.435)}[i]
    w = .33 if family == "chunk" else .145
    cut(ob,[(x+u*w,y+v*w,z+z0*w) for u,v,z0 in
             [(-1,-1,-.5),(.9,-1,-.35),(-.10,.42,.05),(-1.6,-1,1.7),(1.4,-1,1.7),(.21,1.2,1.8)]])
    # // 12-13 (QV, review round 11): Cut the chunk's large fracture into the blank before rounding its edges. Avoid crossing an existing fillet. 建议
    if family == "chunk":
        bevel(ob,.045,5,.23)
    else:
        bevel(ob,.011 if family != "river" else .024,2,.63)
    apply(ob, "TRIANGULATE")
    return ob


if __name__ == '__main__' and '--baseline' not in sys.argv:
    import bpy
    import bmesh
    bake()
    # // 12-13 (QV, review round 11): Validate and photograph the serialized result in the same background session.
    if '--check' in sys.argv:
        import runpy
        runpy.run_path(str(Path(__file__).with_name("qvs_check.py")),run_name="__main__")
