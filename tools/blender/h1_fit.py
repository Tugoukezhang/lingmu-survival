"""Host Python with SciPy. Run after h1_people.py -- sample, before Blender readback."""
# // 12-12 (QT, precision round): Solve only the local four-weight patches, in batches, against Blender samples. 建议
from pathlib import Path
import sys

import numpy as np
from scipy.ndimage import gaussian_filter1d
from scipy.sparse import csr_matrix
from scipy.sparse.csgraph import connected_components
from scipy.spatial import cKDTree
from scipy.spatial.transform import Rotation
from rig_v4_hero_weights import strains, polish_patch

OUT = Path(__file__).resolve().parents[2] / "art/raw/h1_check"


def ramp(a, b, v):
    t = np.clip((v-a)/(b-a), 0, 1)
    return t*t*(3-2*t)


def unit(a):
    return a / np.maximum(np.linalg.norm(a, axis=-1, keepdims=True), 1e-12)


def edges(f):
    return np.unique(np.sort(np.stack((f, np.roll(f, 1, axis=1)), -1).reshape(-1, 2), axis=1), axis=0)


def deform(points, weights, poses):
    # // 12-12 (QT, precision round): Keep the sampled shoe and hand sets sparse even on the longest takes. 建议
    rows, cols = np.nonzero(weights)
    terms = (np.c_[points, np.ones(len(points))][rows]*weights[rows, cols, None]).astype(np.float32)
    matrix = csr_matrix((terms.ravel(), (np.repeat(rows, 4), (4*cols[:, None]+np.arange(4)).ravel())),
                        shape=(len(points), 4*weights.shape[1]))
    return (matrix @ poses.transpose(1, 3, 0, 2).reshape(matrix.shape[1], -1)).reshape(len(points), -1, 3).transpose(1, 0, 2)


def articulation(code, names, parent, bones, transforms, order, counts):
    # // 12-12 (QT, precision round): Lock both feet in quiet poses. Keep breathing, gaze, upper spine and gesture keys. 建议
    names = names.tolist()
    index = names.index
    spans = {name:slice(int(end-n), int(end)) for name, end, n in zip(order, np.cumsum(counts), counts)}
    world = transforms.astype(float) @ bones
    patches = {}
    lower = [i for i, n in enumerate(names) if n == "Hips" or any(k in n for k in ("Leg", "Foot", "Toes", "hip_vol", "knee_vol"))]
    def local_rotations(mats, i):
        rot = mats[:, i, :, :3]
        return rot if parent[i] < 0 else mats[:, parent[i], :, :3].transpose(0, 2, 1) @ rot

    for name, span in spans.items():
        m = world[span]
        changes = set()
        if name in ("idle", "happy", "greet_01", "wave_goodbye_01"):
            original = m[:, 0].copy()
            turn = bones[0, :3, :3] @ original[:, :, :3].transpose(0, 2, 1)
            m[:, :, :, 3] -= original[:, None, :, 3]
            m[:] = turn[:, None] @ m
            m[:, :, :, 3] += bones[0, :3, 3]
            m[:, lower] = bones[None, lower, :3]
            changes.update(lower)

        # // 12-12 (QT, precision round): Limit the high backswing to fit long skirts. Uncurl Lumi's fingers beyond the cuff. 建议
        if code in ("B01", "B03", "B11"):
            old = m.copy()
            moved = set()
            for i, bone in enumerate(names):
                par = parent[i]
                if par < 0:
                    continue
                degree = 1.
                leg = any(k in bone for k in ("UpperLeg", "LowerLeg", "Foot", "Toes"))
                finger = "Middle" in bone or "Thumb" in bone
                if leg and name in ("run", "walk"):
                    degree = {"B01":.40, "B03":.65, "B11":.44}[code] if name=="run" else {"B01":.45, "B03":.72, "B11":.77}[code]
                if code == "B03" and (finger or bone.endswith("_Hand")):
                    degree = .18 if finger else .38
                if degree == 1. and par not in moved:
                    continue
                offset = old[:, i, :, 3] - old[:, par, :, 3]
                turn = m[:, par, :, :3] @ old[:, par, :, :3].transpose(0, 2, 1)
                m[:, i, :, 3] = m[:, par, :, 3]+(turn @ offset[:, :, None])[:, :, 0]
                if leg and degree != 1.:
                    delta = old[:, i, :, :3] @ bones[i, :3, :3].T
                    rot = Rotation.from_rotvec(Rotation.from_matrix(delta).as_rotvec()*degree)
                    m[:, i, :, :3] = rot.as_matrix() @ bones[i, :3, :3]
                elif degree != 1.:
                    base = bones[par, :3, :3].T @ bones[i, :3, :3]
                    delta = local_rotations(old, i) @ base.T
                    rot = Rotation.from_rotvec(Rotation.from_matrix(delta).as_rotvec()*degree)
                    m[:, i, :, :3] = m[:, par, :, :3] @ rot.as_matrix() @ base
                else:
                    m[:, i, :, :3] = turn @ old[:, i, :, :3]
                moved.add(i)
                changes.add(i)

        # // 12-12 (QT, precision round): Swing the complete arm about its shoulder to clear each garment's width. 建议
        if code != "H01" or name in ("idle", "walk", "run", "greet_01", "wave_goodbye_01", "look_around", "joy_dash"):
            for prefix, sign in (("Left_", 1), ("Right_", -1)):
                arm = index(prefix+"UpperArm")
                center = m[:, arm, :, 3]
                fingers = m[:, index(prefix+"MiddleDistal"), :, 3]
                d = unit(fingers-center)
                extent = {"H01":.155, "B01":.274, "B02":.190, "B03":.266, "B11":.284}[code]
                depth = np.abs(fingers[:, 1]-m[:, 0, 1, 3])
                target = extent - np.clip(depth-.07, 0, .18)*.42
                target = np.where(fingers[:, 2] > center[:, 2], extent*.84, target)
                axis = np.cross(d, np.array([sign, 0, 0]))
                angle = np.arcsin(np.clip((target-sign*(center[:, 0]-m[:, 0, 0, 3])) /
                                          np.maximum(np.linalg.norm(fingers-center, axis=1), .15), -.9, .9))
                angle = np.clip(angle-np.arcsin(np.clip(sign*d[:, 0], -1, 1)), 0, .76)
                turn = Rotation.from_rotvec(gaussian_filter1d(unit(axis)*angle[:, None], 1.6, axis=0)).as_matrix()
                chain = [arm]
                for b, par in enumerate(parent):
                    if par in chain:
                        chain.append(b)
                sub = m[:, chain].copy()
                sub[:, :, :, 3] -= center[:, None]
                sub = turn[:, None] @ sub
                sub[:, :, :, 3] += center[:, None]
                m[:, chain] = sub
                changes.add(arm)

        # // 12-12 (QT, precision round): Blend the run's last pose into the first in local space, keeping segment lengths. 建议
        if name in ("idle", "walk", "run"):
            tail = m[-6:]
            fade = ramp(0, 1, np.linspace(0, 1, len(tail)))
            original = tail.copy()
            for i, par in enumerate(parent):
                # // 12-12 (QT, precision round): Helpers have animated nonuniform scale. Close their scale and offset as well. 建议
                old = unit(local_rotations(original, i).transpose(0, 2, 1)).transpose(0, 2, 1)
                first = unit(local_rotations(m[:1], i)[0].T).T
                diff = Rotation.from_matrix(first @ old[-1].T).as_rotvec()
                corrected = Rotation.from_rotvec(fade[:, None]*diff).as_matrix() @ old
                if np.linalg.norm(diff) > 1e-5:
                    changes.add(i)
                if par < 0:
                    tail[:, i, :, :3] = corrected
                    tail[:, i, :, 3] += fade[:, None]*(m[0, i, :, 3] - original[-1, i, :, 3])
                else:
                    t = original[:, i, :, 3]-original[:, par, :, 3]
                    t = (original[:, par, :, :3].transpose(0, 2, 1) @ t[:, :, None])[:, :, 0]
                    offset = m[0, par, :, :3].T @ (m[0, i, :, 3]-m[0, par, :, 3])
                    t += fade[:, None]*(offset-t[-1])
                    tail[:, i, :, 3] = tail[:, par, :, 3] + (tail[:, par, :, :3] @ t[:, :, None])[:, :, 0]
                    scale = np.linalg.norm(original[:, i, :, :3], axis=1)
                    scale += fade[:, None]*(np.linalg.norm(m[0, i, :, :3], axis=0)-scale[-1])
                    tail[:, i, :, :3] = (tail[:, par, :, :3] @ corrected)*scale[:, None]
                if "_vol." in names[i]:
                    changes.add(i)
        for i in changes:
            local = local_rotations(m, i)
            if "_vol." in names[i]:
                patches[name+".scale."+names[i]] = np.linalg.norm(local, axis=1)
                if names[i].startswith("hip_vol"):
                    relative = (m[:, i, :, 3]-m[:, 0, :, 3])[:, :, None]
                    patches[name+".position."+names[i]] = (m[:, 0, :, :3].transpose(0, 2, 1) @ relative)[:, :, 0]
            rot = Rotation.from_matrix(unit(local.transpose(0, 2, 1)).transpose(0, 2, 1)).as_euler("xyz")
            patches[name+"."+names[i]] = np.degrees(np.unwrap(rot, axis=0))
    poses = (world @ np.linalg.inv(bones)).astype(np.float32)
    return poses, world[:, 0, :, 3].copy(), spans, patches


def clear_hands(code, p, w, bones, names, parents, poses, spans, patches, finish=False):
    # // 12-12 (QT, precision round): Fit the moving hand against support planes of the actual head, chest and lap. 建议
    x, _, z = p.T
    names = names.tolist()
    planes = np.mgrid[-1:2, -1:2, -1:2].reshape(3, -1).T
    planes = unit(planes[np.any(planes, axis=1)]).astype(np.float32)
    # // 12-12 (QT, precision round): Smaller corrections at the few fast reversals where smoothing cuts the corner. 建议
    steps = (.045, .105, .18, .27, .39, .56, .79) if finish else (.10, .21, .34, .5, .70, .94, 1.22)
    vec = np.vstack((np.zeros(3), *(planes*t for t in steps)))
    rotations = Rotation.from_rotvec(vec).as_matrix().astype(np.float32)
    difference = ((vec[:, None]-vec[None])**2).sum(2)
    cost = (vec**2).sum(1)
    head = w[:, names.index("Head")] > .55
    body = (z < .60) & (z > .09) & ((abs(x) < .125) | (z < .465))
    obstacles = [head, body & (z > .37), body & (z <= .37)]
    for name, span in spans.items():
        if finish and name not in ("chop", "eat", "jump", "sit", "net_throw", "hoe_dig", "pick_strike"):
            continue
        if name == "idle" and code != "B03":
            continue
        motion = poses[span]
        limits = []
        for mask in obstacles:
            chunks = []
            for i in range(0, len(motion), 24):
                cloud = deform(p[mask], w[mask], motion[i:i+24])
                chunks.append(np.max(cloud@planes.T, axis=1))
            limits.append(np.concatenate(chunks))
        for prefix, sign in (("Left_", 1), ("Right_", -1)):
            arm = names.index(prefix+"UpperArm")
            chain = [arm]
            for i, par in enumerate(parents):
                if par in chain:
                    chain.append(i)
            pivot = (motion[:, arm] @ bones[arm, :, 3]).astype(np.float32)
            mask = sign*x > abs(x).max()-(.065 if code == "H01" else .084)
            hand = deform(p[mask], w[mask], motion)
            center = (hand.max(1)+hand.min(1))*.5
            radius = np.linalg.norm(hand-center[:, None], axis=2).max(1)
            candidates = (rotations[None] @ (center-pivot)[:, None, :, None])[:, :, :, 0]+pivot[:, None]
            support = candidates@planes.T
            gap = np.minimum.reduce([(support-limit[:, None]).max(2) for limit in limits])-radius[:, None]
            if gap[:, 0].min() > .002:
                continue
            # // 12-12 (QT, precision round): Shortest smooth rotation path. Preserve wrist orientation within the arm and both loop endpoints. 建议
            loss = cost[None] + 1700*np.minimum(gap-.003, 0)**2
            if finish:
                loss = cost[None] + 58000*np.minimum(gap-.008, 0)**2
            prev = loss[0]
            back = []
            for row in loss[1:]:
                score = prev[:, None]+difference*2.7
                back.append(score.argmin(0))
                prev = row+score.min(0)
            path = [int(prev.argmin())]
            for earlier in reversed(back):
                path.append(int(earlier[path[-1]]))
            loop = name in ("walk", "run", "idle", "fish_wait", "sit_idle")
            chosen = vec[path[::-1]]
            if loop:
                chosen[-1] = chosen[0] = .5*(chosen[0]+chosen[-1])
            chosen = gaussian_filter1d(chosen, .60 if finish else .85, axis=0, mode="wrap" if loop else "nearest")
            if loop:
                chosen[-1] = chosen[0]
            turn = Rotation.from_rotvec(chosen).as_matrix()
            sub = motion[:, chain].copy()
            sub[:, :, :, 3] -= pivot[:, None]
            sub = turn[:, None] @ sub
            sub[:, :, :, 3] += pivot[:, None]
            motion[:, chain] = sub
            par = parents[arm]
            local = (motion[:, par] @ bones[par])[:, :, :3].transpose(0, 2, 1) @ (motion[:, arm] @ bones[arm])[:, :, :3]
            patches[name+"."+names[arm]] = np.degrees(np.unwrap(Rotation.from_matrix(local).as_euler("xyz"), axis=0))


def shoes(code, p, w, poses, roots, spans, patches):
    # // 12-12 (QT, precision round): Remove contact drift at the reference playback speed. Leave airborne arcs alone. 建议
    mask = p[:, 2] < .085
    feet = deform(p[mask], w[mask], poses)
    for name, span in spans.items():
        if name not in ("idle", "happy", "walk", "run", "greet_01", "wave_goodbye_01", "look_around"):
            continue
        foot = feet[span]
        low = foot[:, :, 2].min(1)
        shift = np.zeros((len(foot), 3))
        shift[:, 2] = -low*(1-ramp(.006, .020, low))
        # // 12-12 (QT, precision round): The shortened skirt stride needs a new ground datum from the final shoe surface. 建议
        if code in ("B01", "B03", "B11") and name in ("walk", "run"):
            shift[:, 2] = -low
        if name in ("walk", "run"):
            speed = (.49 if name == "walk" else 1.33)/24
            central = foot[:-1]
            other = np.roll(central, -1, axis=0)
            contact = np.maximum(central[:, :, 2], other[:, :, 2])
            blend = 1-ramp(.002, .016, contact)
            vel = (blend[:, :, None]*(other-central)).sum(1)/np.maximum(blend.sum(1)[:, None], .001)
            delta = ([0, speed]-vel[:, :2])*np.minimum(1., blend.sum(1)[:, None]/3)
            weight = 1/(1+blend.sum(1))
            delta -= weight[:, None]/weight.sum()*delta.sum(0)
            raw = np.cumsum(delta, 0)
            raw = np.roll(raw-raw.mean(0), 1, axis=0)
            shift[:-1, :2] = np.clip(gaussian_filter1d(raw, .95, mode="wrap", axis=0), -.017, .017)
            shift[-1] = shift[0]
        patches[name+".translation"] = roots[span]+shift
        poses[span, :, :, 3] += shift[:, None, :]


def sculpt(code, p, f, n, w, names):
    # // 12-12 (QT, precision round): Smooth broad face normals separately from the hair, hat and metal trims. 建议
    x, y, z = p.T
    q = p.copy()
    a, b = edges(f).T
    graph = csr_matrix((np.ones(len(a)), (a, b)), shape=(len(p), len(p)))
    graph = graph + graph.T
    labels = connected_components(graph, directed=False)[1]
    mid, front, width = {"H01":(.727, -.142, .108), "B01":(.736, -.135, .124),
                         "B02":(.755, -.143, .115), "B03":(.728, -.125, .108),
                         "B11":(.772, -.121, .108)}[code]
    distance = np.hypot(x/width, (z-mid)/.092)
    face = (1-ramp(.68, 1.08, distance))*ramp(.035, .08, -y)*ramp(-.15, .55, -n[:, 1])
    face *= (np.bincount(labels)[labels] > 450)
    globe = unit(np.c_[x, y-front-.132, (z-mid)*1.12+.008])
    smooth = unit(graph@n)
    alignment = (n*smooth).sum(1)
    broad = ramp(.55, .96, alignment) * (.13 + .25*ramp(.61, .84, z))
    if code == "H01":
        broad += .20*ramp(.79, .86, z)*ramp(.7, .96, alignment)
    norm = unit(n + (smooth-n)*broad[:, None])
    norm = unit(norm + (globe-norm)*(.64*face[:, None]))
    if code == "H01":
        return q, norm
    # // 12-12 (QT, precision round): Local relief at cheeks, rolled hems, fingertips and the loose rear curl. 建议
    cheek = np.exp(-((abs(x)-.055)/.042)**2-((z-mid+.029)/.027)**2)
    q[:, 1] -= .0031*cheek*face
    tip = abs(x).max()
    profile = {"B01":(-.017, .009, .034), "B02":(-.034, -.013, .007),
               "B03":(-.022, -.006, .008), "B11":(-.030, -.012, .005)}[code]
    digits = ramp(tip-.050, tip-.014, abs(x))
    groove = sum(np.exp(-((y-y0)/.0046)**2) for y0 in profile)*digits
    q[:, 0] -= np.sign(x)*groove*(.0039 if code == "B03" else .007)
    q[:, 1] += (y+.016)*digits*.095
    q[:, 2] -= n[:, 2]*groove*.0014
    band = {"B01":.176, "B02":.120, "B03":.253, "B11":.147}[code]
    edge = np.exp(-((z-band)/.017)**2)
    if code != "B02":
        edge *= ramp(.128, .18, np.hypot(x, y))
    q += .0024*n*edge[:, None]
    if code == "B11":
        curl = labels == labels[7031]
        tree = cKDTree(p[~curl])
        dist, ids = tree.query(p[curl])
        delta = p[~curl][ids[dist.argmin()]] - p[curl][dist.argmin()]
        q[curl] += delta*1.43
        w[curl] = 0
        w[curl, names.index("Head")] = 1
    # // 12-12 (QT, precision round): Back off on tiny triangles near the nose or fingertips before they turn inside out. 建议
    def direction(v):
        return unit(np.cross(v[f[:, 1]]-v[f[:, 0]], v[f[:, 2]]-v[f[:, 0]]))
    old = direction(p)
    for _ in range(12):
        bad = ((old*direction(q)).sum(1) < .45) & (np.linalg.norm(old, axis=1) > .5)
        if not bad.any():
            break
        ids = np.unique(f[bad])
        q[ids] = (q[ids]+p[ids])*.5
    assert not bad.any()
    return q, norm


def refine(code, p, f, n, w):
    # // 12-12 (QT, precision round): Split only paired curved edges, once per face. The donor midpoint lies exactly on the source edge. 建议
    if code == "H01":
        return p, f, n, w, np.empty((0, 2), int)
    links = np.stack((f, np.roll(f, -1, axis=1)), -1).reshape(-1, 2)
    unique, inverse, count = np.unique(np.sort(links, axis=1), axis=0, return_inverse=True, return_counts=True)
    order = np.argsort(inverse, kind="stable")
    end = count.cumsum()
    a, b = unique.T
    chord = p[b]-p[a]
    mid = (p[a]+p[b])*.5
    side = unit(n[a]+n[b])
    bow = ((n[b]-n[a])*chord).sum(1)/8
    x, y, z = mid.T
    hand = (abs(x) > abs(x).max()-.108) & (z < .68)
    head = (z > .645)
    trim = ((abs(x) > .15) & (z > .48)) | ((z > .11) & (z < .31))
    eligible = (count == 2) & (hand | head | trim) & ((n[a]*n[b]).sum(1) > .25)
    eligible &= (np.linalg.norm(chord, axis=1) < .06) & (np.abs(bow) > .00014)
    eligible &= np.count_nonzero(w[a]+w[b], axis=1) <= 4
    score = abs(bow)*(head*1.4 + hand*4.5 + trim*.54)
    selected, split, busy = [], [], set()
    for k in np.argsort(-score):
        if not eligible[k]:
            continue
        h, j = order[end[k]-2:end[k]]
        if h//3 in busy or j//3 in busy:
            continue
        if not np.array_equal(links[h], links[j, ::-1]):
            continue
        selected.append(k)
        split.extend((h, j))
        busy.update((h//3, j//3))
        if len(f)+len(split)+2 > 19490:
            break
    ids = np.asarray(selected)
    split = np.array(split)
    faces = np.stack([np.roll(f[i//3], -(i%3)) for i in split])
    # // 12-12 (QT, precision round): Keep the narrowest triangles away from foldover and preserve the painted edges. 建议
    pos = mid[ids] + side[ids]*np.clip(bow[ids]*.78, -.00165, .002)[:, None]
    start = p[faces[:, 0]]
    tip = p[faces[:, 2]]-start
    plane = unit(np.cross(p[faces[:, 1]]-start, tip))
    for _ in range(9):
        u = np.repeat(pos, 2, axis=0)
        lnorm = unit(np.cross(u-start, tip))
        rnorm = unit(np.cross(p[faces[:, 1]]-u, p[faces[:, 2]]-u))
        bad = np.minimum((lnorm*plane).sum(1), (rnorm*plane).sum(1)).reshape(-1, 2).min(1) < .88
        if not bad.any():
            break
        pos[bad] = (pos[bad]+mid[ids[bad]])*.5
    new = len(p)+np.arange(len(split))//2
    out = f.copy()
    out[split//3] = np.c_[faces[:, 0], new, faces[:, 2]]
    out = np.vstack((out, np.c_[new, faces[:, 1], faces[:, 2]]))
    weights = (w[a[ids]]+w[b[ids]])*.5
    weights[weights < .02] = 0
    weights /= weights.sum(1)[:, None]
    return np.vstack((p, pos)), out, np.vstack((n, side[ids])), np.vstack((w, weights)), split.reshape(-1, 2)


def palette(code, p, w, names):
    # // 12-12 (QT, precision round): Restore the detached knee shells and keep Lumi's sleeve with the elbow under the cape. 建议
    x, y, z = p.T
    idx = names.index
    for side, suffix, sign in (("Left_", ".L", 1), ("Right_", ".R", -1)):
        if code == "B01":
            j = idx("knee_vol"+suffix)
            rows = (w[:, j] > 0) & (sign*x > 0)
            part = ramp(.212, .279, z[rows])*.43
            w[rows] *= 1-part[:, None]
            w[rows, j] += part
        if code == "B03":
            j = idx(side+"UpperArm")
            rows = (w[:, j] > 0) & (sign*x > .138) & (z < .611)
            part = .55*ramp(.141, .191, abs(x[rows]))*(1-ramp(.21, .251, abs(x[rows])))
            w[rows] *= 1-part[:, None]
            w[rows, j] += part
        if code == "H01":
            # // 12-12 (QT, precision round): Preserve the authored grip. Round the weight gradients at the fingertip. 建议
            j = idx(side+"MiddleDistal")
            rows = (w[:, j] > 0) & (w[:, idx(side+"MiddleIntermediate")] > 0)
            share = .19*w[rows, j]
            w[rows, j] -= share
            w[rows, idx(side+"MiddleIntermediate")] += share
    w[w < .02] = 0
    w /= w.sum(1)[:, None]


def solve(p, e, w, poses):
    # // 12-12 (QT, precision round): Include identity first so a tear already present in idle cannot inflate the reference. 建议
    poses = np.concatenate((np.broadcast_to(np.eye(4, dtype=np.float32)[:3], (1, *poses.shape[1:])), poses))
    a, b = e.T
    # // 12-12 (QT, precision round): Relax shared palettes along the surface around the remaining infeasible short edges. 建议
    length = np.linalg.norm(p[a]-p[b], axis=1)
    influence = 1/np.maximum(length, .001)
    adjacency = csr_matrix((np.r_[influence, influence], (np.r_[a, b], np.r_[b, a])), shape=(len(p), len(p)))
    degree = np.maximum(adjacency.sum(1).A1, 1)
    active = np.unique(np.r_[0, np.arange(1, len(poses), max(1, len(poses)//240)), len(poses)-1])
    for run in range(10):
        peak, _, _ = strains(p, e, w, poses)
        # // 12-12 (QT, precision round): Allow a small numerical margin beneath the 1.8 bind limit on readback. 建议
        hot = peak > 1.775
        print("stretch", float(peak.max()), int(hot.sum()), flush=True)
        if peak.max() <= 1.785:
            return
        # // 12-12 (QT, precision round): Give both ends of very short overstretched edges compatible bone palettes. 建议
        # // 12-12 (QT, precision round): Retain the actual worst frames, including the short contacts between sparse samples. 建议
        ids, sub = np.unique(e[hot], return_inverse=True)
        loc = deform(p[ids], w[ids], poses)
        i, j = sub.reshape(-1, 2).T
        faults = np.linalg.norm(loc[:, i] - loc[:, j], axis=2).argmax(0)
        active = np.union1d(active, faults)
        del loc
        far = (peak > (2.6 if run == 0 else 1.92)) | (length < 1e-6)
        if far.any():
            from rig_v4_weights import mobile_weights
            ids, links = np.unique(e[far], return_inverse=True)
            graph = csr_matrix((np.ones(far.sum()), links.reshape(-1, 2).T), shape=(len(ids), len(ids)))
            count, labels = connected_components(graph, directed=False)
            shared = np.zeros((count, w.shape[1]))
            np.add.at(shared, labels, w[ids])
            w[ids] = mobile_weights(shared/np.bincount(labels)[:, None])[labels]
        free = np.zeros(len(p), bool)
        free[e[hot]] = True
        for _ in range(2+min(run, 2)):
            free[e[free[a] | free[b]]] = True
        if run == 1:
            from rig_v4_weights import mobile_weights
            patch = adjacency[free]
            for _ in range(2+run):
                w[free] = .48*w[free]+.52*(patch@w)/degree[free, None]
            w[free] = mobile_weights(w[free])
        if run >= 2:
            # // 12-12 (QT, precision round): Project each fault's inner patch onto one feasible bone set before the constrained pass. 建议
            active_patch = np.zeros(len(p), bool)
            active_patch[e[hot]] = True
            for _ in range(min(3, run//2)):
                active_patch[e[active_patch[a] | active_patch[b]]] = True
            ids = np.flatnonzero(active_patch)
            count, labels = connected_components(adjacency[ids][:, ids], directed=False)
            for label in range(count):
                block = ids[labels == label]
                columns = np.argsort(-w[block].sum(0))[:4]
                keep = w[block][:, columns]
                keep += np.where(keep.sum(0) > 0, .036, 0)
                w[block] = 0
                w[np.ix_(block, columns)] = keep/keep.sum(1)[:, None]
        ids, graph = np.unique(e[free[a] | free[b]], return_inverse=True)
        graph = graph.reshape(-1, 2)
        subset = poses if len(ids)*len(poses) < 600000 else poses[active]
        result = polish_patch(p[ids], graph, w[ids], subset, ~free[ids], 1.665, 1.73)
        w[ids] = result
    print("Outstanding", e[hot][:8], p[e[hot][:8, 0]], flush=True)
    raise ValueError("Unresolved strain")


# // 12-12 (QT, precision round): Native shoe speeds in bind heights/sec. Shorter steps keep the long skirts clear. 建议
GAIT = {"H01":(.66/1.35, 1.8/1.35), "B01":(.226, .52), "B02":(.45, 1.18),
        "B03":(.326, .91), "B11":(.29, .70)}


def stride(code, p, w, bones, names, parent, poses, spans, patches):
    # // 12-12 (QT, precision round): Use two-bone IK, retaining the upper-body performance and both original step cycles. 建议
    names = names.tolist()
    bind = bones[:, :3, 3]
    # // 12-12 (QT, precision round): Narrow the stance and guide knee flexion inward just inside each flared hem. 建议
    dx, dy, lift, angle = {"B01":(.016, 0., .84, .1), "B03":(.019, -.011, .84, .15),
                           "B11":(.024, .005, .70, .22)}.get(code, (0., 0., 1., 0.))
    def aim(direction, target):
        u, v = unit(direction), unit(target)
        q = np.c_[np.cross(u, v), 1+(u*v).sum(1)]
        return Rotation.from_quat(q).as_matrix()

    # // 12-12 (QT, precision round): Anchor the stationary hero actions on their own stance, preserving crouches and wide stances. 建议
    fixed = ("look_around", "cheer", "chop", "hit_to_body_01", "net_throw", "water", "hoe_dig",
             "pick_strike", "pick_up", "dig") if code == "H01" else ()
    for name in ("walk", "run")+fixed:
        run = int(name == "run")
        span = spans[name]
        m = poses[span].astype(float) @ bones
        old = m.copy()
        period = (len(m)-1)/2
        duty = .265 if run else .50
        speed = GAIT[code][run]/24
        half = duty*period/2
        t = np.arange(len(m)) - (9.25 if run else 2.25)
        # // 12-12 (QT, precision round): Remove the source run's fixed forward offset across the locomotion blend. 建议
        shift = bind[0]-m[:, 0, :, 3]
        shift[:, 0] += (.004 if run else .008)*np.cos(t*2*np.pi/period)
        if name not in fixed:
            m[:, :, :, 3] += shift[:, None]
        floor = np.full(len(m), 0. if name in fixed else .07 if run else .025)
        targets = []
        for sign, prefix in ((1, "Left_"), (-1, "Right_")):
            upper, lower, foot, toes, tip = [names.index(prefix+k) for k in ("UpperLeg", "LowerLeg", "Foot", "Toes", "ToesEnd")]
            phase = (t + (period/2 if sign == 1 else 0)) % period - period/2
            swing = np.clip((np.where(phase < 0, phase+period, phase)-half)/(period-2*half), 0, 1)
            up = np.sin(np.pi*swing)**2
            up = up/(.22+.78*up)
            along = np.where(abs(phase) <= half, phase, half+(period-2*half)*swing-period*ramp(0, 1, swing))
            # // 12-12 (QT, precision round): Keep the sole rigid in stance. Add toe-down rotation only while swinging. 建议
            height = (.076 if run else .039)*min(1., GAIT[code][run]/(.90 if run else .34))
            tilt = up*(.38 if run else .16)*np.cos((swing-.18)*np.pi)
            # // 12-12 (QT, precision round): Short steps and long toe boxes need less pitch to avoid scuffing. 建议
            if code in ("B01", "B11"):
                tilt *= .26
            foot_rot = Rotation.from_rotvec(np.c_[tilt, tilt*0, tilt*0]).as_matrix()
            target = np.broadcast_to(bind[foot], (len(m), 3)).copy()
            target[:, 0] -= sign*dx
            target[:, 1] += dy
            target[:, 1] += along*speed-(.025 if run else .009)
            target[:, 2] += up*height*lift - p[(p[:, 0]*sign > 0), 2].min()
            if name in fixed:
                reference = np.median(old[:, foot, :, 3], axis=0)
                target[:, :2] = reference[:2]
                target[:, 2] = bind[foot, 2] - p[p[:, 0]*sign > 0, 2].min()
                foot_rot[:] = np.eye(3)
            upper_len, lower_len = (np.linalg.norm(bind[b]-bind[a]) for a,b in ((upper, lower), (lower, foot)))
            hip = m[:, upper, :, 3]
            reach = np.sqrt(np.maximum((upper_len+lower_len-.0012)**2 - ((target[:, :2]-hip[:, :2])**2).sum(1), 0))
            floor = np.minimum(floor, reach+target[:, 2]-hip[:, 2])
            targets.append((upper, lower, foot, toes, tip, upper_len, lower_len, target, foot_rot))
        # // 12-12 (QT, precision round): A smooth pelvis trajectory below the joint extension limit avoids knee snaps. 建议
        if name in fixed:
            smooth = gaussian_filter1d(floor, 1.35, mode="nearest")
            floor = smooth - np.max(smooth-floor)
        else:
            smooth = gaussian_filter1d(floor[:-1], 1.5, mode="wrap")
            floor = np.r_[smooth, smooth[0]] - np.max(smooth-floor[:-1]) - (.007 if run else .002)
        m[:, :, 2, 3] += floor[:, None]
        patches[name+".translation"] = m[:, 0, :, 3].copy()
        for upper, lower, foot, toes, tip, a, b, target, foot_rot in targets:
            hip = m[:, upper, :, 3]
            d = target-hip
            dist = np.linalg.norm(d, axis=1)
            along = (a*a-b*b+dist**2)/(2*dist)
            pole = np.array([0, -1, 0])+unit(d)*unit(d)[:, 1:2]
            if name in fixed:
                prior = old[:, lower, :, 3]-old[:, upper, :, 3]
                pole = pole*.053+prior-unit(d)*(prior*unit(d)).sum(1)[:, None]
            if angle:
                pole[:, 0] -= np.sign(bind[foot, 0])*angle
                pole -= unit(d)*(unit(d)*pole).sum(1)[:, None]
            knee = hip+unit(d)*along[:, None]+unit(pole)*np.sqrt(np.maximum(a*a-along**2, 0))[:, None]
            thigh = aim(bind[lower]-bind[upper], knee-hip)
            calf = aim(bind[foot]-bind[lower], target-knee)
            m[:, lower, :, 3] = knee
            m[:, foot, :, 3] = target
            for i, turn in ((upper, thigh), (lower, calf), (foot, foot_rot), (toes, foot_rot), (tip, foot_rot)):
                m[:, i, :, :3] = turn @ bones[i, :3, :3]
                if i in (tip, toes):
                    m[:, i, :, 3] = target + turn @ (bind[i]-bind[foot])
                local = m[:, parent[i], :, :3].transpose(0, 2, 1) @ m[:, i, :, :3]
                rot = Rotation.from_matrix(local).as_euler("xyz")
                patches[name+"."+names[i]] = np.degrees(np.unwrap(rot, axis=0))
            # // 12-12 (QT, precision round): Preserve the calf helper's authored local scale and offset under its parent.
            for i in np.flatnonzero(parent == upper):
                if i != lower:
                    turn = m[:, upper, :, :3] @ old[:, upper, :, :3].transpose(0, 2, 1)
                    m[:, i, :, 3] = hip + (turn @ (old[:, i, :, 3]-old[:, upper, :, 3])[:, :, None])[:, :, 0]
                    m[:, i, :, :3] = turn @ old[:, i, :, :3]
        new = m @ np.linalg.inv(bones)
        # // 12-12 (QT, precision round): Recheck stance against the weighted shoe, independent of the ankle pivot. 建议
        mask = p[:, 2] < .075
        off = deform(p[mask], w[mask], new)[:, :, 2].min(1)
        if run:
            off = np.minimum(off, 0)
        new[:, :, 2, 3] -= off[:, None]
        patches[name+".translation"][:, 2] -= off
        poses[span] = new


def settle(code, q, w, bones, names, parent, poses, spans, patches):
    # // 12-12 (QT, precision round): Clear the right cuff from the chest in two elbow-flexed poses. 建议
    if code != "H01":
        return
    names = names.tolist()
    for name in ("eat", "sit"):
        m = poses[spans[name]]
        elbow = names.index("Right_LowerArm")
        chain = [elbow]
        for i, par in enumerate(parent):
            if par in chain:
                chain.append(i)
        pivot = m[:, elbow] @ bones[elbow, :, 3]
        angle = np.full(len(m), -.42) if name == "sit" else -.44*np.exp(-((np.arange(len(m))-8)/3.2)**2)
        turn = Rotation.from_euler("z", angle[:, None]).as_matrix()
        sub = m[:, chain].copy()
        sub[:, :, :, 3] -= pivot[:, None]
        sub = turn[:, None] @ sub
        sub[:, :, :, 3] += pivot[:, None]
        m[:, chain] = sub
        par = parent[elbow]
        local = (m[:, par] @ bones[par])[:, :, :3].transpose(0, 2, 1) @ (m[:, elbow] @ bones[elbow])[:, :, :3]
        patches[name+"."+names[elbow]] = np.degrees(np.unwrap(Rotation.from_matrix(local).as_euler("xyz"), axis=0))
    # // 12-12 (QT, precision round): Match the additional loopTime flags in the existing Unity importer, interpolating locally. 建议
    for name in ("dig", "look_around", "shovel", "water", "hoe_dig", "fish_wait", "eat", "sit_idle"):
        m = poses[spans[name]].astype(float) @ bones
        old = m.copy()
        t = np.arange(len(m))
        window = min(16, max(5, len(m)//7))
        blend = .5*(1-ramp(0, window, t)-ramp(len(m)-1-window, len(m)-1, t))
        for i, par in enumerate(parent):
            local = old[:, i].copy()
            if par >= 0:
                local[:, :, 3] -= old[:, par, :, 3]
                local = old[:, par, :, :3].transpose(0, 2, 1) @ local
            rot = unit(local[:, :, :3].transpose(0, 2, 1)).transpose(0, 2, 1)
            delta = Rotation.from_matrix(rot[-1] @ rot[0].T).as_rotvec()
            if np.linalg.norm(delta) > 1e-6:
                rot = Rotation.from_rotvec(delta*blend[:, None]).as_matrix() @ rot
                patches[name+"."+names[i]] = np.degrees(np.unwrap(Rotation.from_matrix(rot).as_euler("xyz"), axis=0))
            scale = np.linalg.norm(local[:, :, :3], axis=1)
            if "_vol." in names[i]:
                scale += (scale[-1]-scale[0])*blend[:, None]
                patches[name+".scale."+names[i]] = scale
            local[:, :, :3] = rot * scale[:, None]
            if par < 0 or names[i].startswith("hip_vol"):
                local[:, :, 3] += (local[-1, :, 3]-local[0, :, 3])*blend[:, None]
                if par >= 0:
                    patches[name+".position."+names[i]] = local[:, :, 3]
            if par >= 0:
                local = m[:, par, :, :3] @ local
                local[:, :, 3] += m[:, par, :, 3]
            m[:, i] = local
        poses[spans[name]] = m @ np.linalg.inv(bones)
    # // 12-12 (QT, precision round): When falling the cap or hand can reach the floor before the boots. Retain actual air time. 建议
    for name, span in spans.items():
        if name in ("walk", "run"):
            continue
        m = poses[span]
        low = np.concatenate([deform(q, w, m[i:i+20])[:, :, 2].min(1) for i in range(0, len(m), 20)])
        m[:, :, 2, 3] -= (low*(1-ramp(.001, .009, low)))[:, None]
        patches[name+".translation"] = m[:, 0] @ bones[0, :, 3]


def swing(code, bones, names, parent, poses, spans, patches):
    # // 12-12 (QT, precision round): Keep Ali's cuffs off the forward knee and bring the hoe back on a single arc. 建议
    if code not in ("B02", "H01"):
        return
    names = names.tolist()
    name = "run" if code == "B02" else "hoe_dig"
    m = poses[spans[name]]
    for sign, prefix in ((1, "Left_"), (-1, "Right_")):
        arm = names.index(prefix+"UpperArm")
        chain = [arm]
        for i, par in enumerate(parent):
            if par in chain:
                chain.append(i)
        pivot = m[:, arm] @ bones[arm, :, 3]
        if code == "B02":
            turn = Rotation.from_rotvec([0., -.14*sign, 0.]).as_matrix()[None]
        else:
            start = len(m)-12
            rot = (m[:, arm] @ bones[arm])[:, :, :3]
            delta = Rotation.from_matrix(rot[-1] @ rot[start].T).as_rotvec()
            blend = ramp(start, len(m)-1, np.arange(len(m)))
            turn = Rotation.from_rotvec(blend[:, None]*delta).as_matrix() @ rot[start] @ rot.transpose(0, 2, 1)
            turn[:start] = np.eye(3)
        sub = m[:, chain].copy()
        sub[:, :, :, 3] -= pivot[:, None]
        sub = turn[:, None] @ sub
        sub[:, :, :, 3] += pivot[:, None]
        m[:, chain] = sub
        par = parent[arm]
        local = (m[:, par] @ bones[par])[:, :, :3].transpose(0, 2, 1) @ (m[:, arm] @ bones[arm])[:, :, :3]
        patches[name+"."+names[arm]] = np.degrees(np.unwrap(Rotation.from_matrix(local).as_euler("xyz"), axis=0))


def follow(bones, names, parent, poses, spans, patches):
    # // 12-12 (QT, precision round): Unfold the right elbow and move the free hand around the apron on recovery. 建议
    names = names.tolist()
    m = poses[spans["hoe_dig"]]
    start = len(m)-12
    t = ramp(start, len(m)-1, np.arange(len(m)))
    for part in ("Right_Hand", "Left_Hand", "Right_LowerArm", "Left_UpperArm", "Right_UpperArm"):
        i = names.index(part)
        pivot = m[:, i] @ bones[i, :, 3]
        par = parent[i]
        base = (m[:, par] @ bones[par])[:, :, :3]
        if not part.endswith("UpperArm"):
            old = base.transpose(0, 2, 1) @ (m[:, i] @ bones[i])[:, :, :3]
            delta = Rotation.from_matrix(old[-1] @ old[start].T).as_rotvec()
            local = Rotation.from_rotvec(t[:, None]*delta).as_matrix() @ old[start]
            turn = base @ local @ old.transpose(0, 2, 1) @ base.transpose(0, 2, 1)
            turn[:start] = np.eye(3)
        else:
            axis = [-.87, -.32, 0] if part.startswith("Left") else [0, .53, 0]
            turn = Rotation.from_rotvec(np.sin(t[:, None]*np.pi)*axis).as_matrix()
        chain = [i]
        for j, p in enumerate(parent):
            if p in chain:
                chain.append(j)
        sub = m[:, chain].copy()
        sub[:, :, :, 3] -= pivot[:, None]
        sub = turn[:, None] @ sub
        sub[:, :, :, 3] += pivot[:, None]
        m[:, chain] = sub
        local = base.transpose(0, 2, 1) @ (m[:, i] @ bones[i])[:, :, :3]
        patches["hoe_dig."+part] = np.degrees(np.unwrap(Rotation.from_matrix(local).as_euler("xyz"), axis=0))


def fingertips(code, q, f, norm):
    # // 12-12 (QT, precision round): Place each crease between Lumi's painted fingers and soften the pad normals. 建议
    if code != "B03":
        return
    x, y, z = q.T
    cut = np.zeros_like(q)
    influence = ramp(.395, .415, abs(x))
    for mid in (-.0198, -.0033, .0106):
        d = (y-mid)/.0033
        s = np.exp(-d*d)*influence
        cut[:, 0] -= np.sign(x)*s*.0086
        cut[:, 1] -= d*s*.0014
        cut[:, 2] -= (z-.565)*s*.23
    active = (influence[f] > 0).any(1)
    a, b, c = f[active].T
    def surface(v):
        return np.cross(v[b]-v[a], v[c]-v[a])
    old = unit(surface(q))
    for _ in range(12):
        current = unit(surface(q+cut))
        bad = (old*current).sum(1) < .24
        if not bad.any():
            break
        cut[np.unique(f[active][bad])] *= .62
    assert not bad.any()
    q += cut
    local = np.zeros_like(q)
    for i in (a, b, c):
        np.add.at(local, i, current)
    norm[:] = unit(norm+.68*influence[:, None]*(unit(local)-norm))


def smooth_reversals(code, names, bones, parent, poses, spans, patches, finish=False):
    # // 12-12 (QT, precision round): Dampen wrist acceleration across the run loop and isolated fast changes of direction. 建议
    names = names.tolist()
    settings = {"run":1.12 if code == "B01" else 1.45, "cheer":.89, "pick_strike":.94, "chop":.91,
                "eat":.84, "jump":.89, "hoe_dig":.82, "water":.80}
    # // 12-12 (QT, precision round): Soften the steep return stroke after correcting clearance on the cap. 建议
    if finish:
        settings = {"chop":1.35}
    for key, strength in settings.items():
        if key != "run" and code != "H01":
            continue
        m = poses[spans[key]].astype(float) @ bones
        old = m.copy()
        edited = set()
        for i, bone in enumerate(names):
            par = parent[i]
            picked = bone.endswith(("_UpperArm", "_LowerArm", "_Hand"))
            if not picked and par not in edited:
                continue
            offset = old[:, i].copy()
            offset[:, :, 3] -= old[:, par, :, 3]
            offset = old[:, par, :, :3].transpose(0, 2, 1) @ offset
            if picked:
                cyclic = key in ("run", "eat", "hoe_dig", "water")
                r = offset[:, :, :3]
                if cyclic:
                    average = gaussian_filter1d(r[:-1], strength, mode="wrap", axis=0)
                    average = np.concatenate((average,average[:1]))
                else:
                    average = gaussian_filter1d(r, strength, mode="nearest", axis=0)
                rot = Rotation.from_matrix(average)
                # // 12-12 (QT, precision round): Allow clearance for the forward knee and the support hand on the downswing. 建议
                if bone.endswith(("_UpperArm", "_LowerArm")) and code == "H01":
                    t = np.arange(len(m))
                    if key == "run" and bone.endswith("_UpperArm"):
                        world = Rotation.from_matrix(m[:, par, :, :3])
                        adj = Rotation.from_rotvec([0., -.11 if bone.startswith("Left") else .11, 0.])
                        rot = world.inv()*adj*world*rot
                    if key == "pick_strike" and bone.startswith("Left"):
                        pulse = np.exp(-((t-35.6)/3.4)**2)
                        pull = -.23*np.exp(-((t-58)/4.0)**2)
                        vector = [0., 0., .65] if bone.endswith("_UpperArm") else [.62, 0., 0.]
                        values = pulse[:, None]*vector
                        if bone.endswith("_UpperArm"):
                            values[:, 1] += pull
                        adjust = Rotation.from_rotvec(values)
                        world = Rotation.from_matrix(m[:, par, :, :3])
                        rot = world.inv()*adjust*world*rot
                r[:] = rot.as_matrix()
                patches[key+"."+bone] = np.degrees(np.unwrap(rot.as_euler("xyz"), axis=0))
            m[:, i] = m[:, par, :, :3] @ offset
            m[:, i, :, 3] += m[:, par, :, 3]
            edited.add(i)
        poses[spans[key]] = m @ np.linalg.inv(bones)


def fit(file):
    # // 12-12 (QT, precision round): Keep the editable solve separate from the FBX until readback passes. 建议
    code = file.stem[:3]
    print(code, flush=True)
    with np.load(file) as d:
        p, f, n, w, names = (d[k] for k in ("p", "f", "n", "w", "names"))
        bones, parent = d["bones"], d["parent"]
        poses, roots, spans, patches = articulation(code, names, parent, bones,
                                                   d["transforms"], d["order"], d["counts"])
    q, norm = sculpt(code, p, f, n, w, names.tolist())
    palette(code, q, w, names.tolist())
    q, f, norm, w, split = refine(code, q, f, norm, w)
    # // 12-12 (QT, precision round): First converge the full hero library, then refine shoulder edges using the corrected grip.
    if code == "H01":
        shoes(code, q, w, poses, roots, spans, patches)
        solve(q, edges(f), w, poses)
    clear_hands(code, q, w, bones, names, parent, poses, spans, patches)
    solve(q, edges(f), w, poses)
    # // 12-12 (QT, precision round): Guard short tool reversals after the final shoulder reweight.
    if code == "H01":
        clear_hands(code, q, w, bones, names, parent, poses, spans, patches, finish=True)
        solve(q, edges(f), w, poses)
    if code != "H01":
        shoes(code, q, w, poses, roots, spans, patches)
    stride(code, q, w, bones, names, parent, poses, spans, patches)
    solve(q, edges(f), w, poses)
    if code == "H01":
        settle(code, q, w, bones, names, parent, poses, spans, patches)
        solve(q, edges(f), w, poses)
    if code in ("B02", "H01"):
        swing(code, bones, names, parent, poses, spans, patches)
        if code == "H01":
            follow(bones, names, parent, poses, spans, patches)
        solve(q, edges(f), w, poses)
    if code == "B03":
        fingertips(code, q, f, norm)
        solve(q, edges(f), w, poses)
    smooth_reversals(code, names, bones, parent, poses, spans, patches)
    solve(q, edges(f), w, poses)
    if code == "H01":
        smooth_reversals(code, names, bones, parent, poses, spans, patches, finish=True)
        solve(q, edges(f), w, poses)
    np.savez(file.with_suffix(".fit.npz"), q=q, f=f, norm=norm, w=w, split=split, poses=poses, **patches)


if __name__ == "__main__":
    for path in sorted(OUT.glob("*.sample.npz")):
        if len(sys.argv) == 1 or path.stem[:3] in sys.argv:
            fit(path)
