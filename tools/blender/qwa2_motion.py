"""QW-A2. Sample the immutable QW-A baseline, then apply only bone channels with Blender's headless FBX writer."""
# // 12-13 (QW, owner feedback): Preserve source take names, frame ranges, meshes, weights, UVs and every original graph link.
import os
from pathlib import Path
import sys
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'art/raw/qwa2_check'
EXTRA = {'listen': 'idle', 'stretch': 'idle', 'dizzy_idle': 'idle'}
UPRIGHT = {'sleep': 'sit', 'eat': 'sit'}
# // 12-13 (QW, owner feedback): Match the follower's 4.4 m/s catch-up at the existing 1.35 playback cap and ordinary companion heights. 建议
SPRINT = {'P02': 5.55, 'P03': 5.55, 'P05': 4.62, 'P06': 5.55}


# // 12-13 (QW, owner feedback): Shorten support symmetrically around the original plant. Redistribute time through the airborne arc without lengthening legs. 建议
def sprint_phase(r, t, i):
    centre = .255 + ([0, .5] if r.reverse else [0, .5, .57, .07])[i]
    ratio = SPRINT[r.code]/r.rate('run')
    half = (.105 if r.reverse else .095)/ratio
    delta = (t-centre+.5)%1-.5
    u = np.clip((abs(delta)-half)/(.5-half),0,1)
    return (centre + delta*ratio + .5*(1-ratio)*np.sign(delta)*u*u*(3-2*u))%1


# // 12-13 (QW, owner feedback): Author in the weighted bind axes, including the reversed cat neck and the two upright rigs. 建议
def perform(r, name, original):
    from qwa_motion import channels, TAU
    from qwa2_check import LOOPS
    from scipy.interpolate import PchipInterpolator
    loop = name in LOOPS
    walk, run = name == 'walk', name == 'run'
    gait = walk or run
    leap = name in ('attack', 'box_01')
    win = name in ('happy', 'cheer', 'jump')
    hit = name in ('hit', 'hit_to_body_01')
    fall = name in ('faint', 'defeat_02')
    n = r.frames[original]
    if name in EXTRA:
        n = round(r.fps * {'listen': 1.62, 'stretch': 1.94, 'dizzy_idle': 2.15}[name])
    t = np.linspace(0, 1, n*(4 if run else 1)+1)
    input_time = t * r.frames[original]
    if name in EXTRA:
        input_time *= n / r.frames[original] if name != 'dizzy_idle' else 1
    pose = channels(r.file, r.takes[original], input_time)
    # // 12-13 (QW, owner feedback): Move each knee and ankle through the same contact warp as its sole, including the offset hind pair.
    sprint = run and r.code in SPRINT
    if sprint:
        for i, (leg, _, _) in enumerate(r.paws):
            samples = channels(r.file, r.takes[original], sprint_phase(r, t, i)*n)
            for bone in leg:
                pose[bone] = samples[bone]
    before = r.points(pose)
    # // 12-13 (QW, owner feedback): Give the pup spring, the hedgehog a low waddle, the cat a trailing brush and the bear more mass. 建议
    size, delay, side = {'P00': (1., 2, 1), 'P02': (1.12, 2, -1), 'P03': (.78, 2, 1),
                         'P04': (.91, 2, -1), 'P05': (.87, 3, 1), 'P06': (.95, 3, -1)}[r.code]
    chest = ('UpperChest' if r.reverse else 'Chest' if r.code == 'P03'
             else 'tripo::Spine_1' if r.code == 'P00' else 'tripo::Spine_2')
    neck = 'Neck' if r.reverse else 'bone_6' if r.code == 'P06' else 'tripo::Head_0'
    phase = TAU*t
    sin, cos = np.sin, np.cos

    def beat(at, half):
        x = np.clip((t-at)/half, -1, 1)
        return (1-x*x)**3

    def delay_by(x, frames):
        return np.interp((t-frames/n) % 1 if loop else t-frames/n, t, x)

    def trail(x, frames):
        return 1.27*delay_by(x, frames) - .27*delay_by(x, frames+2)

    def curve(xs, values):
        return PchipInterpolator(xs, values)(t)

    def turn(joint, pitch=0, roll=0, yaw=0):
        r.add(pose, joint, pitch, roll, yaw)

    root = pose[r.root][:, 0]
    def weight(up, sway=0, forward=0):
        root[:] += r.h * np.stack(np.broadcast_arrays(sway, r.sign*forward, up), -1)

    # // 12-13 (QW, owner feedback): Lead each breath with the chest. Keep idle looking different from a repeating head sweep. 建议
    if name in ('idle', *EXTRA):
        for joint in (r.spine, chest, r.head, *r.ears, *r.tail):
            pose[joint][:, 1] = r.rest[joint][1]
        wave = (.84*sin(phase) - .21*sin(phase*2) + .055*sin(phase*3))
        root[:] = r.rest[r.root][0]
        pose[chest][:, 0] = r.rest[chest][0]
        inhale = .014*wave*size
        accent = wave
        # // 12-13 (QW, owner feedback): The skull follows the ribs on both axes; an unrelated roll masked the slow exhale. 建议
        look = side*(2.8*sin(phase-.14) + .62*sin(2*phase-.9))
        bank = -3.4*delay_by(sin(phase-.45), delay)
        nod = 4.5*trail(wave, delay+.5)
        sway = .014*sin(phase-.45)
        reach = .004*wave
        if name == 'listen':
            # // 12-13 (QW, owner feedback): Listen in two beats, overshoot, then cock the head to the other side. 建议
            peek = curve([0, .10, .26, .38, .53, .70, .85, 1], [0, -.12, 1, .83, .87, -.48, -.39, 0])
            accent = peek + .25*beat(.42, .11)
            look = side*24*peek
            nod = 8*beat(.29,.24) - 6*beat(.72,.22)
            bank = side*(-11*delay_by(peek, 2)+3*beat(.5,.12))
            inhale = .022*accent
            sway = -side*.022*delay_by(peek, 3)
            reach = .022*beat(.72,.2)
        elif name == 'stretch':
            # // 12-13 (QW, owner feedback): A play bow eases into an upward stretch, then releases its weight over the front paws. 建议
            stretch = curve([0,.12,.36,.51,.69,.81,.93,1], [0,.21,-1,-.86,.56,-.22,.06,0])
            inhale = size*.032*stretch
            reach = -.031*stretch
            sway = .012*side*beat(.42,.3)
            accent = stretch
            nod = 11*delay_by(stretch, 2)
            bank = 5*side*beat(.64,.25)
            look = -4*side*beat(.36,.32)
        elif name == 'dizzy_idle':
            # // 12-13 (QW, owner feedback): Offset the chin and hips on a closed ellipse, with a low second nod over fixed soles. 建议
            accent = sin(phase*2-.4)
            inhale = -.019 + .012*accent
            sway = .032*sin(phase)
            reach = .014*cos(phase)
            look = 12*sin(phase-.73)
            bank = 12*sin(phase+.91)
            nod = -11 + 5*cos(phase) + 3*sin(2*phase)
        weight(inhale, sway, reach)
        turn(r.spine, (6.5 if name=='stretch' else 3.9)*accent*size, -175*sway, .21*look)
        turn(chest, 2.3*delay_by(accent, 1), 44*sway, -.09*look)
        pose[chest][:, 0, 1] += .009*r.h*accent
        if neck in pose:
            turn(neck, .21*nod, .2*bank, .16*look)
        # // 12-13 (QW, owner feedback): Listen with the nose first, but carry the weight of a relaxed head behind the chest on a breath.
        turn(r.head, nod*size, bank, delay_by(look, delay) if name == 'idle' else look)
    elif gait:
        # // 12-13 (QW, owner feedback): Run compression was in flight. Put it between the front and rear support centres, opposite the walk vault. 建议
        mid = .22 if r.code == 'P04' else .255 if r.reverse else .29
        wave = cos(2*(phase-TAU*mid))
        accent = -wave if run else wave
        stride = sin(phase-.35)
        sway = (.015 if run else .023)*stride
        up = size*((.036 if run else .018)*accent + .003*sin(phase+.2))
        root[:] = r.rest[r.root][0]
        weight(up + (.014 if run else .002), sway)
        for joint in (r.spine, chest, r.head, *r.ears, *r.tail):
            pose[joint][:, 1] = r.rest[joint][1]
        pose[chest][:, 0] = r.rest[chest][0]
        pose[chest][:, 0, 1] += r.h*(.013 if run else .008)*accent
        bank = (3 if run else 4.6)*stride
        turn(r.spine, (-6 if run else 0)+(4.4 if run else 3.5)*accent*size, -bank, 3.3*stride)
        turn(chest, 1.7*delay_by(accent, 1), .41*bank, -1.5*stride)
        nod = (4.5 if run else 3.7)*size*delay_by(accent, 1.65)
        turn(r.head, (6 if run else 0)+nod, 2*delay_by(stride, 2), 3.5*delay_by(stride, 1))
        if neck in pose:
            turn(neck, .33*nod, -1.5*stride, -2.4*stride)
        # // 12-13 (QW, owner feedback): Flex on the upstroke, spread the toes on reach, and preserve the original contact velocity. 建议
        for i, (leg, _, _) in enumerate(r.paws):
            # // 12-13 (QW, owner feedback): Keep flexion synchronized with the new swing interval.
            _, lift, _ = r.gait(name, sprint_phase(r, t, i) if sprint else t, n, i)
            flex = (1 if i < 2 and not r.reverse else -1) * lift * (80 if run else 130)
            turn(leg[1], flex)
            turn(leg[2], -.8*delay_by(flex, .65))
    elif leap or win:
        # // 12-13 (QW, owner feedback): Push back before the dash, reach for the strike, then sink into a shorter second rebound. 建议
        jump = beat(.379, .177) if win else beat(.372, .164)
        dip = beat(.132,.131) + .87*beat(.635 if win else .598,.111)
        bounce = beat(.78,.095) - .31*beat(.89,.079)
        accent = jump - dip + .36*bounce
        weight(size*((.035 if win else .008)*jump - .018*dip + .014*bounce),
               side*.015*accent, (.07 if leap else .014)*jump - .019*beat(.127,.12))
        turn(r.spine, (-8 if leap else 5)*jump - 5*dip + 2*bounce, side*4*jump, side*(9 if leap else 4)*accent)
        turn(chest, -2*dip + (1 if leap else 3)*jump, -2*side*jump)
        turn(r.head, 6*trail(accent, 2)-4*beat(.47,.084), side*(4 if leap else 10)*jump, -5*side*jump)
        for i, (leg, _, _) in enumerate(r.paws):
            tuck = (1 if i < 2 else -1)*beat(.34+i*.018,.128)
            turn(leg[0], (9 if i%2 else 15)*tuck)
            turn(leg[1], -12*tuck)
    elif hit:
        # // 12-13 (QW, owner feedback): A diagonal flinch with a distinct lead shoulder. Keep the first peak inside the short Gale reaction. 建议
        accent = curve([0,.145,.269,.47,.69,.86,1], [0,1,.81,-.29,.12,-.04,0])
        weight(-.018*accent, -.034*side*accent, -.044*accent)
        turn(r.spine, 3*accent, 9*side*accent, -6*side*accent)
        turn(chest, -4*delay_by(accent,1), 3*side*accent)
        turn(r.head, -4*delay_by(accent,2), 6*side*delay_by(accent,1), 9*side*accent)
    elif name in ('eat','sleep','sit'):
        # // 12-13 (QW, owner feedback): Give both seated creatures separate feeding and sleeping silhouettes. Keep a quiet full exhale in the curled pose. 建议
        if name == 'eat':
            accent = -beat(.21,.157) - .68*beat(.4,.094) - .81*beat(.72,.128) + .38*beat(.565,.13)
            nod = (10 if r.reverse else 6)*accent
            if r.reverse:
                nod -= 8
        else:
            accent = sin(phase) - .17*sin(phase*2)
            nod = (2 if name=='sleep' else 4)*delay_by(accent,3)
            if name == 'sleep' and r.reverse:
                nod -= 13
        turn(r.spine, (2.7 if name == 'eat' else 1.32)*accent)
        turn(chest, 1.6*delay_by(accent, 1), 1.4*sin(phase))
        turn(r.head, nod, (7 if name=='sleep' and r.reverse else 0)+1.9*sin(phase-.5), 2.1*accent)
        pose[chest][:, 0, 1] += r.h*.009*accent
        if r.reverse:
            for i, s in enumerate(('Left_', 'Right_')):
                turn(s+'UpperArm', (-16 if name=='eat' else 0)+6*delay_by(accent,2+i), (-1)**i*4*accent)
    else:
        # // 12-13 (QW, owner feedback): Respect existing folds, fin strokes and actor-specific emotes; lag the head after the main accent. 建议
        rate = 2 if name in ('clap', 'swim', 'laugh_01') else 1
        accent = sin(rate*phase)*(.5 if fall else 1)
        if fall:
            accent = beat(.23,.2) - beat(.64,.19)
        if not loop:
            accent *= sin(np.pi*t)
        turn(r.spine, 2*accent, side*2.5*accent)
        turn(r.head, 4*trail(accent,2), -4*side*delay_by(accent,2))

    # // 12-13 (QW, owner feedback): The cat's ears carry little weight. Let its plume and cheeks sell the delay; the two upright pets use hands. 建议
    quiet = name in ('sleep','sit')
    gain = .32 if quiet else 1 if gait or name in EXTRA or name == 'idle' else .61
    for i, ear in enumerate(r.ears):
        j = min(4, delay+i%2)
        flick = 0
        if name in ('listen', 'idle'):
            at = (.34 if i%2 else .58) if name == 'listen' else (.48 if i%2 else .78)
            flick = 15*(beat(at,.061)-.38*beat(at+.08,.078))
        turn(ear, (13*gain*trail(accent,j) + (11 if run else 0))*size + flick,
             (-1)**i*(5.7*gain*delay_by(accent,j)+.78*flick), -3.5*gain*delay_by(accent,j))
    for i, bone in enumerate(r.tail):
        j = min(4, delay+i)
        a = trail(accent,j)
        wag = sin((2 if r.code == 'P02' and not gait else 1)*phase-i*.65-.55)
        if not loop:
            wag *= sin(np.pi*t)
        k = gain*size*(.77 if bone == 'bone_35' else .66**i)
        if r.code == 'P03' and name in ('stretch', 'dizzy_idle'):
            k *= .46
        turn(bone, (10 if run else 0)*k - 8*k*a, (10*wag+5*a)*k, (12*wag-3*a)*k)
    if r.code == 'P00':
        turn('bone_22', gain*(11*trail(accent,3)-7*accent), 6*gain*delay_by(accent,4))
    if r.code == 'P06':
        turn('bone_42', -7*gain*trail(accent,3))
    if r.reverse:
        for i, s in enumerate(('Left_', 'Right_')):
            a = gain*trail(accent,2+i)
            turn(s+'UpperArm', (8 if gait else 6)*a, (-1)**i * 5*a)
            turn(s+'Hand', 8*gain*trail(accent,3+i), 6*(-1)**i*a)

    # // 12-13 (QW, owner feedback): Re-solve to weighted sole markers. Do not constrain a tumbling body or the free-swimming fin kick. 建议
    if name != 'swim' and not fall:
        targets = []
        for i, (_, idx, pts) in enumerate(r.paws):
            target = before[:,pts].mean(1)
            target[:,2] = before[:,idx,2].min(1)
            # // 12-13 (QW, owner feedback): Reconstruct the original paw arc on the compressed stance. Keep the QW-A floor margin. 建议
            if sprint:
                travel, lift, _ = r.gait('run', sprint_phase(r,t,i), n, i)
                target[:] = r.xyz[pts].mean(0)
                target[:,0] += (-1)**i * r.h * .105 * lift
                target[:,1] += r.sign * r.h * travel
                target[:,2] = r.h * (.0068 + lift)
            if name in EXTRA:
                target[:] = target[0]
            if leap or win:
                target[:, 2] += (.018+.018*(i%2))*jump*r.h
                target[:, 1] += r.sign*r.h*jump*(.065 if leap else .008)
            targets.append(target)
        r.plant(pose, targets)
    z = r.points(pose)[:, :, 2].min(1)
    root[:,2] += np.maximum(0, r.h*.002-z)
    for v in pose.values():
        if loop:
            v[-1] = v[0]
        v[:, 1] = np.degrees(np.unwrap(np.radians(v[:, 1]), axis=0))
    return t*n, pose


# // 12-13 (QW, owner feedback): Hand numeric TRS samples to Blender without importing a second Python runtime or exporting any bind data. 建议
def sample(code):
    from qwa_motion import Rig
    path, = (OUT/'before').glob(code+'*.fbx')
    r = Rig(path)
    takes = {k:k for k in r.takes}
    takes.update(EXTRA)
    if r.reverse:
        takes.update(UPRIGHT)
    samples = dict(bones=list(r.parent), fps=r.fps, names=list(takes))
    for name, original in takes.items():
        frames, pose = perform(r, name, original)
        values = np.stack([pose[b] for b in r.parent], axis=1)
        assert np.isfinite(values).all()
        samples[name] = values
        samples[name+'_times'] = frames
    np.savez(OUT/(code+'.npz'), **samples)


# // 12-13 (QW, owner feedback): Append takes only via new animation IDs linked to original bones. Keep all existing object tracks verbatim.
def bake(code):
    from collections import Counter
    from copy import deepcopy
    import bpy
    sys.path.insert(0, str(Path(__file__).parent))
    sys.path.insert(0, str(Path(os.environ['FBX_IO']).parent))
    import anim_v4_fbx as fbx
    from anim_v4_fbx import child, encode_bin, encode_element
    path, = (OUT/'before').glob(code+'*.fbx')
    result = OUT/'after'/path.name
    a = fbx.AnimationFile(path)
    takes = {k.split('|')[-1]:k for k in a.stacks}
    with np.load(OUT/(code+'.npz')) as data:
        fbx.FPS = int(data['fps'])
        bones = data['bones'].tolist()
        assert bones == list(a.parent_names())
        for name in data['names'].tolist():
            if name not in takes:
                source = takes[(EXTRA if name in EXTRA else UPRIGHT)[name]]
                takes[name] = source.rsplit('|', 1)[0]+'|'+name
                a.duplicate(source, takes[name])
            key = takes[name]
            others = {k[0] for k in a.channels(key) if k[0] not in bones}
            keep = [(c, deepcopy(c.elems)) for (b, _, _), c in a.channels(key).items() if b in others]
            samples = [dict.fromkeys(others, np.eye(3)) | dict(zip(bones, frame)) for frame in data[name]]
            a.put(key, data[name+'_times'], samples)
            for curve, saved in keep:
                curve.elems[:] = saved
    counts = Counter(obj.id for obj in a.objects)
    defs = child(a.root,b'Definitions')
    for node in defs.elems:
        if node.id == b'ObjectType' and node.props[0] in counts:
            child(node, b'Count').props[0] = counts[node.props[0]]
    child(defs,b'Count').props[0] = sum(child(n,b'Count').props[0] for n in defs.elems if n.id == b'ObjectType')
    encode_bin.write(str(result), encode_element(a.root), a.version)
    print('BAKED', bpy.app.version_string, code, list(takes), flush=True)


# // 12-13 (QW, owner feedback): Read back original links and all protected objects before replacing a staged take in the worktree.
def verify(code):
    from qwa_motion import Rig, protected
    from qwa2_check import measure
    path, = (OUT/'before').glob(code+'*.fbx')
    src = Rig(path)
    dst = Rig(OUT/'after'/path.name)
    assert src.parent == dst.parent
    assert all(dst.takes[k] == v and dst.frames[k]==src.frames[k] for k,v in src.takes.items())
    assert set(dst.takes)-set(src.takes) == set(EXTRA) | (set(UPRIGHT) if src.reverse else set())
    a, b = src.file, dst.file
    assert all(o.id.startswith(b'Animation') for o in b.objects[len(a.objects):])
    assert all(b.ids[link.props[1]].id.startswith(b'Animation') for link in b.links[len(a.links):])
    del b.links[len(a.links):]
    assert protected(a) == protected(b)
    print('PROTECTED', code, protected(b), flush=True)
    del src, dst, a, b
    measure('after', code)


if __name__ == '__main__':
    if '--' in sys.argv:
        for pet in sys.argv[sys.argv.index('--')+1:]:
            bake(pet)
    else:
        for pet in sys.argv[2:]:
            {'sample': sample, 'verify': verify}[sys.argv[1]](pet)
