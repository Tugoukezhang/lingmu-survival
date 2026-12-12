"""Reproject the three image_gen swatches onto the H2b audit. Run from a fresh before capture.
The scratch folder holds untouched JPGs, P00 mask and {lid,pile,cap}_source.png (see handoff).
"""
# // 12-12 (QT, precision round): Never resample an atlas to change its layout or overwrite the input to a later pass.
import gc
import sys
import json
import numpy as np
from PIL import Image
from scipy import ndimage as nd
from scipy.spatial import cKDTree
from scipy.sparse import csr_matrix
import psutil

sys.dont_write_bytecode = True
from h2b_uv import BASE, TMP, SIZE, camera, pixels, load, lookup, margin


def read(path):
    return np.array(Image.open(path))


def fade(x, a, b):
    t = np.clip((x-a)/(b-a), 0, 1)
    return t*t*(3-2*t)


def sat(rgb):
    value = rgb.max(-1).astype('f')
    return float(np.mean((value-rgb.min(-1))/np.maximum(value,1), dtype='d'))


# // 12-12 (QT, precision round): Fit the two halves of a UV cut to each other using the same edge parameter. 建议
def seam_pairs(code, hit):
    _, _, f, uv, _ = load(code)
    edges = np.stack([f, np.roll(f,-1,axis=1)],2).reshape(-1,2)
    t = pixels(uv)
    sides = np.stack([t, np.roll(t,-1,axis=1)],2).reshape(-1,2,2)
    reverse = edges[:,0]>edges[:,1]
    edges[reverse] = edges[reverse,::-1]
    sides[reverse] = sides[reverse,::-1]
    _, ids, n = np.unique(edges,axis=0,return_inverse=True,return_counts=True)
    order = np.argsort(ids)
    first = (np.cumsum(n)-n)[n==2]
    i, j = order[first], order[first+1]
    cut = np.linalg.norm(sides[i]-sides[j],axis=(1,2))>.01
    i,j = i[cut],j[cut]
    lengths = np.linalg.norm(sides[:,1]-sides[:,0],axis=1)
    count = np.ceil(np.maximum(lengths[i],lengths[j])*1.4).astype(int)
    k = np.repeat(np.arange(len(count)),count)
    u = ((np.arange(len(k))-(np.cumsum(count)-count)[k]+.5)/count[k])[:,None]
    def inward(idx):
        a,b = sides[idx[k]].transpose(1,0,2)
        e = b-a
        normal = np.stack([-e[:,1],e[:,0]],1)
        offset = t[idx[k]//3].mean(1)-a
        normal *= np.sign((offset*normal).sum(1))[:,None] / np.maximum(lengths[idx[k],None],1e-5)
        x,y = np.clip(a+u*e+normal*.58,0,SIZE-1).astype(int).T
        return y*SIZE+x
    a,b = inward(i),inward(j)
    sel = hit.flat[a] & hit.flat[b]
    return np.unique(np.stack([a[sel],b[sel]],1),axis=0).T


# // 12-12 (QT, precision round): Keep material boundaries, dark lashes and painted lines out of the seam blend. 建议
def seams(rgb, pairs, eyes, value_only):
    a,b = pairs
    flat = rgb.reshape(-1,3)
    delta = flat[b]-flat[a]
    strength = 1-fade(abs(delta).max(1),26,78)
    strength[eyes.flat[a] | eyes.flat[b]] = 0
    if value_only:
        delta = (flat[b].max(1)-flat[a].max(1))[:,None]
    mass = np.zeros((SIZE,SIZE),'f')
    for idx in (a,b):
        np.add.at(mass.ravel(),idx,1)
    scale = np.maximum(1,mass)
    mass = nd.gaussian_filter(mass,1.05)
    for c in range(delta.shape[1]):
        field = np.zeros_like(mass)
        shift = .45*delta[:,c]*strength
        np.add.at(field.ravel(),a,shift)
        np.add.at(field.ravel(),b,-shift)
        correction = field/scale*.52 + nd.gaussian_filter(field,1.05)/np.maximum(.24,mass)*.48
        if value_only:
            rgb *= (1+correction/np.maximum(rgb.max(2),1))[:,:,None]
        else:
            rgb[:,:,c] += correction


# // 12-12 (QT, precision round): Sample a painted value swatch in bind space. Smooth mesh curvature separates overlapping tufts. 建议
def pile(bind, faces, interp, p, scale):
    a,b,c = bind[faces].transpose(1,0,2)
    normals = np.zeros_like(bind)
    for index in faces.T:
        np.add.at(normals,index,np.cross(b-a,c-a))
    normals /= np.maximum(np.linalg.norm(normals,axis=1,keepdims=True),1e-8)
    i,j = faces.ravel(),np.roll(faces,-1,axis=1).ravel()
    graph = csr_matrix((1/np.maximum(np.linalg.norm(bind[i]-bind[j],axis=1),.0001),(i,j)),shape=(len(bind),len(bind)))
    graph = graph + graph.T
    graph = graph.multiply(1/np.maximum(graph.sum(1).A,1)).tocsr()
    smooth = bind.copy()
    for _ in range(6):
        smooth = .5*(smooth+graph@smooth)
    relief = ((bind-smooth)*normals).sum(1)
    relief = .52*relief+.48*(graph@relief)
    relief = np.tanh((relief-np.median(relief))/.008)
    curve = interp(np.repeat(relief[:,None],3,axis=1))[:,0].copy()
    n = interp(normals)**2
    n /= np.maximum(n.sum(1,keepdims=True),1e-8)
    swatch = np.array(Image.open(TMP/'pile_source.png').convert('L'),dtype='f')
    swatch = nd.gaussian_filter(swatch,2)
    swatch = (swatch-swatch.mean())/swatch.std()
    brush = np.zeros(len(p),'f')
    for k, (row,col) in enumerate(((2,1),(2,0),(1,0))):
        brush += n[:,k]*nd.map_coordinates(swatch,[(.63-p[:,row]*scale)*len(swatch),
            (.77+p[:,col]*scale)*len(swatch)],order=1,mode='reflect')
    return curve, np.clip(brush,-2.1,2.1)


# // 12-12 (QT, precision round): Unsharp only the soft intermediate frequencies, never the sharp ink or a raw island edge. 建议
def soft_detail(rgb, hit):
    lum = rgb @ np.array([.3,.59,.11],'f')
    band = nd.gaussian_filter(lum,1.25)-nd.gaussian_filter(lum,4.25)
    sharp = nd.maximum_filter(abs(lum-nd.gaussian_filter(lum,.95)),size=5)
    factor = fade(abs(band),.45,2.6)*(1-fade(abs(band),9,21))*(1-fade(sharp,3,11))
    return (band*factor)[hit]


# // 12-12 (QT, precision round): The shark has no red pile mask. Derive it under the cap and keep the cyan scarf intact. 建议
def blue_coat(p, rgb):
    r,g,b = rgb.T
    return fade(b-r,37,80)*fade(b-g,23,61)*(1-fade(g,115,158))*(1-fade(p[:,2],.818,.865))


# // 12-12 (QT, precision round): Orthographic back patch fitted to the hat band. Exclude the ears and retain the real centre badge. 建议
def cap(rgb, posed, view):
    panel = camera(posed,view)
    x,y = panel[:,:2].T
    keep = (abs(x-240)<75)&(y>25)&(y<97)&(posed[:,1]>.066)
    x,y = x[keep],y[keep]
    sample = read(TMP/'cap_source.png')[:,:,:3].astype('f')
    h,w = sample.shape[:2]
    coords = [y*h/150-.5,(x-95)*w/290-.5]
    cloth = np.stack([nd.map_coordinates(nd.gaussian_filter(c,1.15),coords,order=1) for c in sample.transpose(2,0,1)],1)
    mix = fade(abs(x-240),74,63)*fade(y,27,39)*fade(y,94,86)
    cloth *= (1.03-.025*fade(y,28,80))[:,None]
    rgb[keep] += (cloth-rgb[keep])*mix[:,None]


# // 12-12 (QT, precision round): Match the registered arc to the original stitch. Stop inside the open mesh rim, never paint the skull. 建议
def fox_lids(closed, hit, eye, posed, view, mask):
    panel = camera(posed,view)
    x,y = panel[:,:2].T
    active = eye[hit] & (posed[:,1]>.30) & (y>234)&(y<274) & (abs(x-246)>18) & (abs(x-246)<116)
    sx,sy = x[active],y[active]
    iy,ix = np.nonzero(hit)
    tex = iy[active],ix[active]
    face = closed[tex].astype('f')
    # // 12-12 (QT, precision round): Local cheek colours replace only the old thread, including its filtered edge. 建议
    donor = face[:,0]>214
    points = np.stack([sx,sy],1)
    tree = cKDTree(points[donor])
    dist, ids = tree.query(points,k=32)
    weights = 1/(dist+.4)
    fur = np.einsum('ij,ijk->ik',weights,face[donor][ids])/weights.sum(1,keepdims=True)
    clean = face+(fur-face)*fade(face[:,0],229,196)[:,None]
    stamp = np.array(Image.open(TMP/'lid_source.png').convert('L'),dtype='f')
    stroke = np.clip((249-stamp)/209,0,1)
    filled = stroke>.55
    a,b = np.flatnonzero(filled.any(0))[[0,-1]]
    middle = (filled.argmax(0)+len(filled)-1-filled[::-1].argmax(0))*.5
    stroke = nd.gaussian_filter(stroke,(5.5,7.5))
    # // 12-12 (QT, precision round): Align to the measured original arc in the face close-up. The patch supplies both silhouette and thread. 建议
    left = sx<246
    t = np.where(left,(sx-138)/72,(sx-277)/80)
    u = a+t*(b-a)
    row = np.interp(u,np.arange(len(middle)),middle)
    anchor = np.where(left,np.interp(sx,[138,148,158,168,176,185,194,202,210],[252,258,262,264,264,263,260.7,257,251]),
                      np.interp(sx,[277,286,295,304,313,322,331,340,349,357],[251,257,261,264,264.6,264,262,258,252,246]))
    opacity = nd.map_coordinates(stroke,[row+(sy-anchor)*10.4,u],order=1)
    dye = np.median(face[face[:,0]<95],axis=0)
    closed[tex] = clean+(dye-clean)*opacity[:,None]
    # // 12-12 (QT, precision round): Re-register only the lid portion of packed B. R, G, A and all ear/metal pixels remain original. 建议
    old = read(TMP/mask.name)
    new = old.copy()
    amount = np.zeros_like(hit,dtype='f')
    amount[tex] = opacity
    alpha = amount.reshape(1024,2,1024,2).mean((1,3))
    area = np.zeros_like(hit)
    area[tex] = True
    update = area.reshape(1024,2,1024,2).any((1,3)) & (old[:,:,1]>8) & (old[:,:,2]>=85)
    new[:,:,2][update] = np.rint(85+123*alpha[update]).astype('u1')
    Image.fromarray(new).save(mask)
    print('fox mask pixels',int(np.any(old!=new,axis=2).sum()),flush=True)


# // 12-12 (QT, precision round): Heal projection flecks from neighbouring dyed fabric on the same surface. 建议
def heal(code, rgb, p, iy, ix):
    x,y,z = p.T
    r,g,b = rgb.T
    if code=='P02':
        area = (((ix>17)&(ix<87)&(iy>673)&(iy<794)) |
                ((ix>1350)&(ix<1396)&(iy>1720)&(iy<1765)) |
                ((ix>1243)&(ix<1300)&(iy>1162)&(iy<1218))) & (z>.8)
        amount = fade(b-r,37,21)
    elif code=='P03':
        tail = (x>-.084)&(x<.022)&(y>-.326)&(y<-.261)&(z<.12)&(z>.06)
        heel = (ix>676)&(ix<740)&(iy>784)&(iy<846)&(z<.15)&(y<0)
        area = tail | heel
        amount = np.where(heel,fade(g,177,152),fade(g,201,183))
    elif code=='P04':
        area = z<.007
        amount = fade(r,30,43)
    elif code=='P05':
        area = z<.008
        amount = fade(b,70,130)
    else:
        return
    bad = area & (amount>0)
    good = area & (amount==0)
    distance, ids = cKDTree(p[good]).query(p[bad],k=16)
    weights = 1/(distance+.0006)
    donor = np.einsum('ij,ijk->ik', weights, rgb[good][ids])/weights.sum(1,keepdims=True)
    rgb[bad] += (donor-rgb[bad])*(amount[bad]*fade(distance[:,0],.012,.005))[:,None]
    print('heal',code,int(bad.sum()),int((distance[:,0]<.012).sum()),flush=True)


# // 12-12 (QT, precision round): Choose the nearest 8-bit value on the same RGB ray. Prefer rounding away from extra chroma. 建议
def round_value(colour):
    value = np.maximum(1,colour.max(1))
    unit = colour/value[:,None]
    nearest = np.rint(value)
    result = np.rint(colour)
    score = np.full(len(value),np.inf,'f')
    for delta in (0,-1,1):
        trial = np.clip(nearest+delta,1,255)
        rgb = np.rint(unit*trial[:,None])
        error = unit.min(1)*trial-rgb.min(1)
        cost = abs(error)*(1+2.5*(error>0))+.13*abs(delta)
        apply = cost<score
        result[apply] = rgb[apply]
        score[apply] = cost[apply]
    return result


# // 12-12 (QT, precision round): Work in HSV value at constant component ratios. Damp existing blue dye slightly, never shift yellow or white. 建议
def colour(code, rgb, hit, interp, views, xyz, bind, faces, eyes, mask):
    p = interp(bind)
    x,y,z = p.T
    val = rgb[hit]
    iy,ix = np.nonzero(hit)
    heal(code,val,p,iy,ix)
    high = val.max(1)
    coat, iris, finish, _ = read(TMP/mask.name if code=='P00' else mask)[iy//2,ix//2].T.astype('f')
    del iy,ix
    pigment = fade(finish,29,77)*(1-fade(iris,3,36))*(~eyes[hit])
    fibre = fade(coat,24,155)*pigment
    soft = soft_detail(rgb,hit)
    height, strokes = pile(bind,faces,interp,p, 1.52 if code=='P04' else 2.08)
    screen = interp(xyz) if code=='P04' else None
    # // 12-12 (QT, precision round): Use the audited locations to favour low-definition fur and accessories over already sharp features. 建议
    if code == 'P00':
        zone = np.maximum.reduce([fade(y,.21,.02),fade(z,.70,.86),fade(z,.5,.28)])
        lift = fibre*zone*(6.5*height+4.2*strokes)
        detail = (.22+.52*zone)*pigment
    elif code == 'P02':
        zone = np.maximum.reduce([fade(y,.22,.07),fade(z,.66,.82),fade(z,.52,.32)])
        lift = fibre*zone*(8.4*height+5.1*strokes)
        detail = (.23+.63*zone)*pigment
        # // 12-12 (QT, precision round): Restoring blue where stray white paint was removed must not raise overall saturation. 建议
        val += (high[:,None]-val)*(.0055*fibre*zone)[:,None]
    elif code == 'P03':
        zone = np.maximum(fade(y,.38,.21),fade(z,.37,.2))
        lift = fibre*zone*(9.2*height+4.6*strokes)
        detail = (.22+.57*np.maximum(zone,fade(z,.60,.68)))*pigment
    elif code == 'P04':
        blue = blue_coat(p,val)*pigment
        lift = blue*(6.5*height+6.3*strokes)
        detail = .49*pigment
        val += (high[:,None]-val)*(.088*blue[:,None])
        cap(val,screen,views[3])
    elif code == 'P05':
        zone = np.maximum.reduce([fade(y,-.13,.014),fade(z,.54,.32),fade(abs(x),.165,.24)])
        lift = fibre*zone*(8.6*height+5.1*strokes)
        detail = (.26+.54*np.maximum(zone,fade(z,.59,.5)))*pigment
        # // 12-12 (QT, precision round): Offset the measured LOD saturation cost of removing the pale sole rim. 建议
        val += (high[:,None]-val)*(.0035*fibre*zone)[:,None]
    elif code == 'P06':
        tail = fade(-y,.079,.176)*fade(z,.29,.416)*fade(high,38,73)*fade(high,208,160)
        zone = np.maximum(tail,fade(y,.29,.09)*.47)
        # // 12-12 (QT, precision round): Fit the value range to the actual tail relief without adding magenta or tinting trim. 建议
        lift = fibre*(zone*(4.6*strokes+6*height)+tail*(9.5+16.8*height))
        detail = (.16+.72*zone)*pigment
    else:
        assert code=='B01'
        zone = np.maximum.reduce([fade(abs(x),.09,.23),fade(y,.145,.05),fade(z,.58,.36)])
        lift = fibre*zone*(10.7*height+4.1*strokes)
        detail = (.26+.66*zone)*pigment
    # // 12-12 (QT, precision round): Protect pale tips and preserve the hue of every value adjustment. 建议
    change = (lift+soft*detail)*fade(high,24,78)
    val *= (np.clip(high+change,0,255)/np.maximum(high,1))[:,None]
    if code=='P06':
        adjust = abs(change)>.1
        val[adjust] = round_value(val[adjust])
        visible = (tail>.8)&(fibre>.65)
        print('tail V',np.percentile(high[visible],[10,50,90]),np.percentile(val[visible].max(1),[10,50,90]))
    rgb[hit] = val
    if code=='P04':
        print('blue S after',sat(val[blue>.9]))


# // 12-12 (QT, precision round): Full chroma JPEG. Recheck saturation on the decoded result, including gutters. 建议
def encode(paths, images, ceiling, active, hit, pairs):
    trim = 0
    for _ in range(4):
        values = []
        for path, raw in zip(paths,images):
            dest = np.empty(raw.shape,'u1')
            for start in range(0,SIZE,128):
                block = raw[start:start+128]
                high = block.max(2,keepdims=True)
                dest[start:start+128] = np.clip(np.rint(block+trim*(high-block)),0,255)
            # // 12-12 (QT, precision round): Optimize only entropy coding to keep a full-resolution, full-chroma JPEG. 建议
            Image.fromarray(dest).save(path,quality=100,subsampling=0,optimize=True)
            values.append(sat(read(path)))
        if max(n-c for n,c in zip(values,ceiling))<=0:
            break
        trim += max(1-c/n for n,c in zip(values,ceiling))+.00055
    assert all(n<=c for n,c in zip(values,ceiling))
    new = read(paths[0])
    if len(paths)>1:
        diff = np.any(new!=read(paths[1]),axis=2)
        assert not np.any(diff & ~active)
        print('blink',int(diff.sum()),'outside',int((diff & ~active).sum()))
    def gap(a):
        left,right = pairs
        flat = a.reshape(-1,3)
        d = abs(flat[left].astype('i2')-flat[right]).max(1)
        return [float(d.mean()),int((d>30).sum())]
    original = read(TMP/paths[0].name)
    return dict(s=values, trim=trim, coverage=int(hit.sum()), seam_pairs=len(pairs[0]),
                old_gap=gap(original),new_gap=gap(new), s_used=[sat(original[hit]),sat(new[hit])])


# // 12-12 (QT, precision round): Limit the blink to its original JPEG blocks so that every other decoded pixel stays identical. 建议
def process(code):
    folder = next(p for p in BASE.glob('B01_fog*' if code=='B01' else code+'*') if p.is_dir())
    paths = sorted(folder.glob('Textures/*.jpg'))
    mask = next(folder.glob('Textures/Resources/Plush/*_mask.png'))
    original = read(TMP/paths[0].name)
    assert original.shape==(SIZE,SIZE,3)
    limits = [sat(original)]
    eye = active = np.zeros((SIZE,SIZE),bool)
    if len(paths)==2:
        old_closed = read(TMP/paths[1].name)
        limits.append(sat(old_closed))
        d = abs(original.astype('i2')-old_closed).max(2)
        block = d.reshape(256,8,256,8).max((1,3))>6
        active = np.repeat(np.repeat(block,8,0),8,1)
        eye = (nd.maximum_filter(d,size=5)>6)&active
    hit,interp,views,xyz,bind,faces = lookup(code)
    pairs = seam_pairs(code,hit)
    edge,src = margin(hit,12)
    rgb = original.astype('f')
    seams(rgb,pairs,eye,code=='P06')
    rgb[edge] = rgb[src]
    colour(code,rgb,hit,interp,views,xyz,bind,faces,eye,mask)
    rgb[edge] = rgb[src]
    images = [rgb]
    if len(paths)==2:
        closed = rgb.copy()
        closed[eye] = old_closed[eye]
        if code=='P00':
            fox_lids(closed,hit,eye,interp(xyz),views[7],mask)
        if code=='P04':
            # // 12-12 (QT, precision round): Match blue under the blink, preserving the dark thread and cream snout. 建议
            p = interp(bind)
            inside = eye[hit]
            select = eye & hit
            val = closed[select]
            blue = blue_coat(p[inside],val)
            val += (val.max(1,keepdims=True)-val)*(.088*blue[:,None])
            closed[select] = val
        closed[edge] = closed[src]
        closed[~active] = rgb[~active]
        images.append(closed)
    result = encode(paths,images,limits,active,hit,pairs)
    result['bleed'] = int(edge.sum())
    result['peakMB'] = round(psutil.Process().memory_info().peak_wset/1048576)
    print(code,result,flush=True)
    (TMP/(code+'_colour.json')).write_text(json.dumps(result,indent=2))


if __name__=='__main__':
    for code in sys.argv[1:]:
        process(code)
        gc.collect()
