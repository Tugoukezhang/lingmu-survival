# motion_report.py <film without extension> [...]: what the bones of a filmed person do, in numbers.
#   python -B motion_report.py D:/Codex/lingmu-survival/art/raw/shots/film/hero_course
# For every note of the film (stand, walk, run, ...): how far and how fast each part turns against its parent, how long it stands still, how late a child
# follows its parent (follow-through), whether left and right do the same (twinning), how far boots slide while they carry, and sudden jumps.
import sys, re, numpy as np

def load(path):
    head = open(path + '.txt', encoding='utf-8-sig').read().splitlines(); fps = float(head[0].split()[1])
    names, parent, notes = [], [], []
    for l in head[1:]:
        w = l.split(' ', 3)
        if w[0] == 'bone': parent.append(int(w[2])); names.append(w[3])
        elif w[0] == 'note': notes.append((int(w[1]), l.split(' ', 2)[2]))
    a = np.fromfile(path + '.f32', '<f4').reshape(-1, len(names), 7)
    return fps, names, parent, notes, a

def conj(q): return q * np.array([-1, -1, -1, 1], 'f4')
def mul(a, b):
    ax, ay, az, aw = np.moveaxis(a, -1, 0); bx, by, bz, bw = np.moveaxis(b, -1, 0)
    return np.stack([aw*bx+ax*bw+ay*bz-az*by, aw*by-ax*bz+ay*bw+az*bx, aw*bz+ax*by-ay*bx+az*bw, aw*bw-ax*bx-ay*by-az*bz], -1)
def angle(q): return np.degrees(2 * np.arctan2(np.linalg.norm(q[..., :3], axis=-1), np.abs(q[..., 3])))
def rotvec(q):
    q = np.where(q[..., 3:] < 0, -q, q); s = np.linalg.norm(q[..., :3], axis=-1, keepdims=True); a = 2 * np.arctan2(s, q[..., 3:]); return np.degrees(q[..., :3] / np.maximum(s, 1e-6) * a)
def turn(q, v):
    u = q[..., :3]; w = q[..., 3:]; t = 2 * np.cross(u, v); return v + w * t + np.cross(u, t)

PARTS = [('hips', r'^(hips|pelvis|hip)$'), ('spine', r'^(spine|spine_?0?1|waist)$'), ('chest', r'^(chest|upperchest|spine_?0?2|spine2)$'), ('neck', r'^neck'), ('head', r'^head$'),
         ('clavL', r'^(left_?shoulder|l_?clavicle|clavicle_?l)$'), ('armL', r'^(left_?upperarm|l_?upperarm|left_?arm|upperarm_?l)$'), ('foreL', r'^(left_?lowerarm|l_?forearm|left_?forearm|lowerarm_?l)$'), ('handL', r'^(left_?hand|l_?hand|hand_?l)$'),
         ('clavR', r'^(right_?shoulder|r_?clavicle|clavicle_?r)$'), ('armR', r'^(right_?upperarm|r_?upperarm|right_?arm|upperarm_?r)$'), ('foreR', r'^(right_?lowerarm|r_?forearm|right_?forearm|lowerarm_?r)$'), ('handR', r'^(right_?hand|r_?hand|hand_?r)$'),
         ('thighL', r'^(left_?upperleg|l_?thigh|left_?upleg|thigh_?l)$'), ('shinL', r'^(left_?lowerleg|l_?calf|left_?leg|calf_?l|shin_?l)$'), ('footL', r'^(left_?foot|l_?foot|foot_?l)$'), ('toeL', r'^(left_?toes?|left_?toebase|l_?toe0?|ball_?l)$'),
         ('thighR', r'^(right_?upperleg|r_?thigh|right_?upleg|thigh_?r)$'), ('shinR', r'^(right_?lowerleg|r_?calf|right_?leg|calf_?r|shin_?r)$'), ('footR', r'^(right_?foot|r_?foot|foot_?r)$'), ('toeR', r'^(right_?toes?|right_?toebase|r_?toe0?|ball_?r)$')]

def find(names):
    out = {}
    for key, rx in PARTS:
        for i, n in enumerate(names):
            if re.match(rx, n.split(':')[-1].lower()): out[key] = i; break
    return out

def lag(a, b, fps, most=10):
    a = a - a.mean(); b = b - b.mean()
    if a.std() < 1 or b.std() < 1: return None
    best = max(range(-4, most + 1), key=lambda k: np.corrcoef(a[max(0, -k):len(a) - max(0, k)], b[max(0, k):len(b) - max(0, -k)])[0, 1] if len(a) > most + 8 else 0)
    return best * 1000 / fps

def report(path):
    fps, names, parent, notes, a = load(path); at = find(names); P = a[..., :3]; Q = a[..., 3:]
    print(f'== {path.split("/")[-1]}: {len(a)} frames, {len(names)} bones; missing: {[k for k, _ in PARTS if k not in at] or "none"}')
    order = ['hips', 'spine', 'chest', 'neck', 'head', 'clavL', 'armL', 'foreL', 'handL', 'clavR', 'armR', 'foreR', 'handR', 'thighL', 'shinL', 'footL', 'thighR', 'shinR', 'footR']
    root = Q[:, 0]; local = {}
    for k in order:
        if k in at: i = at[k]; base = root if k == 'hips' else Q[:, parent[i]]; local[k] = mul(conj(base), Q[:, i])
    for n, (start, what) in enumerate(notes):
        end = notes[n + 1][0] if n + 1 < len(notes) else len(a)
        if end - start < 12: continue
        cut = slice(start, end); line = []; speed = {}
        for k, q in local.items():
            q = q[cut]; mean = q[0] * 0 + (q * np.sign((q * q[0]).sum(-1, keepdims=True))).mean(0); mean /= np.linalg.norm(mean); far = angle(mul(conj(mean)[None], q)); v = angle(mul(conj(q[:-1]), q[1:])) * fps; speed[k] = v
            line.append(f'{k} {far.max():.0f}/{np.sqrt((v**2).mean()):.0f}/{(v < 3).mean()*100:.0f}')
        print(f'-- {what} [{start}-{end}] part: furthest from its mean deg / speed rms deg s / % of time still'); print('   ' + ', '.join(line))
        pairs = [('hips', 'chest'), ('chest', 'head'), ('chest', 'armL'), ('armL', 'foreL'), ('foreL', 'handL'), ('chest', 'armR'), ('armR', 'foreR'), ('foreR', 'handR')]
        w = {k: np.linalg.norm(rotvec(mul(conj(Q[cut][:-1, at[k]]), Q[cut][1:, at[k]])), axis=-1) * fps for k in {x for p in pairs for x in p} if k in at}
        print('   follows its parent after ms: ' + ', '.join(f'{p}>{c} {lag(w[p], w[c], fps) if p in w and c in w else None}' for p, c in pairs))
        if 'armL' in local and 'armR' in local:
            l, r = speed['armL'], speed['armR']; print(f'   arms the same speed at the same time (twinning): {np.corrcoef(l, r)[0, 1] if l.std() > .5 and r.std() > .5 else float("nan"):.2f}')
        for side in 'LR':
            f = at.get('foot' + side)
            if f is None: continue
            p = P[cut, f]; low = p[:, 1] < np.percentile(p[:, 1], 5) + .012; v = np.linalg.norm(np.diff(p[:, [0, 2]], axis=0), axis=-1) * fps; both = low[1:] & low[:-1]
            if both.sum() > 3: print(f'   foot {side}: down {low.mean()*100:.0f} % of the time, slides {np.median(v[both]):.2f} m/s (90 % {np.percentile(v[both], 90):.2f})')
        h = P[cut, at['hips'], 1]; print(f'   hips up and down {100*(h.max()-h.min()):.1f} cm; head {100*np.ptp(P[cut, at["head"], 1]):.1f} cm')
        jumps = []
        for k, v in speed.items():
            acc = np.abs(np.diff(v)) * fps
            for j in np.where(acc > 9000)[0]: jumps.append((start + int(j) + 1, k, int(acc[j])))
        if jumps: print('   jumps (frame, part, deg s2): ' + ', '.join(f'{f} {k} {x}' for f, k, x in sorted(jumps)[:14]) + (f' ... {len(jumps)}' if len(jumps) > 14 else ''))

if __name__ == '__main__':
    for p in sys.argv[1:]: report(p)
