"""python -B tools/blender/folk_idle.py <Blender 4.2 io_scene_fbx folder> <in.fbx> <out.fbx> B03_npc_lumi

2026-12-23 (Claude): what the residents do while they stand (take 'idle', 15.33 s, loops) and when they greet (take 'happy',
3.5 s). The old idles held both forearms stiffly ahead, like a sleepwalker. Everybody now has a stance of their own and two
small habits. Hands are placed by two-bone reach towards points given in the frame of the chest; feet stay planted.

Units and axes as in hero_gait.py: 1 = the resident's height, +x their left, -y ahead, +z up. Only the two takes change.
"""
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import hero_gait as G
from hero_gait import R, SIDES, Rig, frame, mix, rx, ry, rz, smooth, unit
from anim_v4_fbx import AnimationFile, encode_element
from io_scene_fbx import encode_bin

W = 2 * np.pi
at = lambda *v: np.array(v, float)


def window(t, a, b, ease=.05):
    """0 → 1 → 0 between a and b (shares of the take)."""
    return smooth((t - a) / ease) * smooth((b - t) / ease)


class Hold:
    """Where a hand is: wrist (sideways out from the middle, ahead, up from the upper chest), fingers and palm directions, elbow, fist."""
    def __init__(self, wrist, fingers, palm, elbow=(1, .5, -.6), fist=.25): self.v = [at(*wrist), at(*fingers), at(*palm), at(*elbow)]; self.fist = fist


# All x are 'outwards' (towards the hand's own side); -y is ahead.
WHO = {
    'B01_npc_granny': dict(
        rest=dict(L=Hold((.016, -.150, -.080), (-.95, -.15, -.12), (0, .95, -.3), (1, .1, -.7), .30), R=Hold((.030, -.168, -.066), (-.95, -.10, -.18), (0, .95, -.3), (1, .1, -.7), .28)),
        habits=[(.24, .46, 'R', Hold((.120, -.170, .070), (-.45, .10, .88), (-.5, .8, 0), (1, .1, -.8), .30), (3, 0, -7)), (.62, .84, None, None, (-3, 15, 5))],
        greet=Hold((.200, -.085, .135), (.10, -.10, 1), (0, -1, 0), (1, .3, -.7), .06), wave=.016, hop=0, lean=5, sway=.008, chest=5, spread=.074, toes=8, cheer=(4, 6)),
    'B02_npc_ali': dict(
        rest=dict(L=Hold((.150, -.030, -.128), (-.80, -.45, -.38), (-.45, .85, 0), (1, .55, .1), .55), R=Hold((.185, -.035, -.155), (.12, -.22, -1), (-1, 0, 0), (.6, 1, .1), .42)),
        habits=[(.20, .44, 'R', Hold((.150, -.205, .200), (-.93, -.25, .20), (0, .2, -1), (1, .1, -.45), .04), (6, 20, 0)), (.64, .88, 'R', Hold((.150, -.030, -.128), (-.80, -.45, -.38), (-.45, .85, 0), (1, .55, .1), .55), (-7, -12, 3))],
        greet=Hold((.225, -.050, .215), (.12, -.08, 1), (0, -1, 0), (1, .2, -.5), .04), wave=.034, hop=.016, lean=-2, sway=.011, chest=-2, spread=.088, toes=12, cheer=(-4, 7)),
    'B03_npc_lumi': dict(
        rest=dict(L=Hold((.026, -.150, -.085), (-.90, -.20, -.15), (0, .9, -.4), (1, .2, -.7), .25), R=Hold((.036, -.165, -.072), (-.90, -.15, -.2), (0, .9, -.4), (1, .2, -.7), .22)),
        habits=[(.18, .50, 'R', Hold((.062, -.175, .040), (-.35, .15, .92), (-.4, .9, 0), (.7, -.1, -1), .55), (5, -9, -9)), (.66, .88, None, None, (-13, 14, 5))],
        greet=Hold((.190, -.075, .125), (.10, -.12, 1), (0, -1, 0), (1, .3, -.7), .03), wave=.022, hop=.010, lean=1, sway=.007, chest=1, spread=.060, toes=3, cheer=(3, 11)),
}


def body(rig, who, frames, greet):
    """Rotation of every bone over the take and the pelvis track."""
    n = frames * G.OVER + 1; t = np.linspace(0, 1, n); o = np.ones(n); beats = 1 if greet else 4
    breath = np.sin(W * beats * t); late = np.sin(W * beats * t - .7); side = np.zeros(n) if greet else np.sin(W * t) + .28 * np.sin(W * 2 * t + 1); nod, yaw, tip = np.zeros(n), np.zeros(n), np.zeros(n)
    if greet:
        up = window(t, .02, .92, .11); nod, tip = who['cheer'][0] * up, who['cheer'][1] * up; hop = np.maximum(0, np.sin(W * 2.0 * np.clip((t - .10) / .5, 0, 1))) * who['hop'] * window(t, .08, .62, .04); side = .5 * up
    else:
        hop = np.zeros(n)
        for a, b, _, _, (x, y, z) in who['habits']: k = window(t, a, b, .055); nod, yaw, tip = nod + x * k, yaw + y * k, tip + z * k
        yaw = yaw + 3.0 * np.sin(W * t + .6); tip = tip + 1.4 * np.sin(W * 2 * t)
    hips = np.stack((rig.p['Hips'][0] + who['sway'] * side, o * rig.p['Hips'][1], rig.p['Hips'][2] - .007 - .0035 * np.abs(side) + .0016 * breath + hop), 1)
    hip_rot = rz(1.5 * side) * ry(-2.2 * side) * rx(who['lean'] * .25 * o)
    chest = rz(.20 * yaw) * ry(1.6 * side + .22 * tip) * rx(who['chest'] - 1.1 * breath + .15 * nod)
    head = rz(yaw) * ry(-.6 * side + tip) * rx(who['chest'] * .2 + nod + .7 * late)
    D = {'Hips': hip_rot, 'Spine': mix(hip_rot, chest, .30), 'Chest': mix(hip_rot, chest, .66), 'UpperChest': chest, 'Neck': mix(chest, head, .5), 'Head': head}
    where = {'Hips': hips}
    def place(b):
        if b not in where: q = rig.parents[b]; where[b] = place(q) + D[q].apply(np.tile(rig.p[b] - rig.p[q], (n, 1)))
        return where[b]
    # ---- legs: planted, the knees give a little; in a hop the toes stay down longest
    for s, suffix, sign in SIDES:
        rest = rig.p[s + 'Foot']; lift = np.maximum(0, hop - .008); a = np.degrees(np.arcsin(np.clip(hop / max(.03, rest[1] - rig.p[s + 'Toes'][1]), 0, .5))); ankle = np.stack((o * rig.p['Hips'][0] + sign * who['spread'], o * rest[1], rest[2] + hop * .85 + lift * .15), 1)
        hip = hips + hip_rot.apply(np.tile(rig.p[s + 'UpperLeg'] - rig.p['Hips'], (n, 1))); D[s + 'UpperLeg'], D[s + 'LowerLeg'] = limb(rig, s + 'UpperLeg', s + 'LowerLeg', s + 'Foot', hip, ankle, np.tile([sign * .18, -1., .1], (n, 1)), -1)
        out = rz(o * sign * who['toes']); D[s + 'Foot'] = out * rx(a); D[s + 'Toes'] = out
        D['knee_vol' + suffix] = D[s + 'UpperLeg'] * half(D[s + 'UpperLeg'], D[s + 'LowerLeg']); D['hip_vol' + suffix] = hip_rot * half(hip_rot, D[s + 'UpperLeg'])
    # ---- arms
    for s, suffix, sign in SIDES:
        me = 'L' if sign > 0 else 'R'; hold = who['rest'][me]; keys = [np.tile(v, (n, 1)) for v in hold.v]; fist = o * hold.fist; shrug = .8 * breath
        def towards(other, k):
            nonlocal fist
            for i in range(4): keys[i] = keys[i] * (1 - k)[:, None] + np.broadcast_to(other.v[i], (n, 3)) * k[:, None]
            # a hand on its way swings outwards, clear of the belly and the sleeves
            bow = np.sin(np.pi * k)[:, None]; keys[0] = keys[0] + bow * at(.030, -.022, 0); fist = fist * (1 - k) + other.fist * k
        if greet and me == 'R':
            towards(who['greet'], up); swing = np.sin(W * 4.5 * t) * window(t, .14, .86, .08); keys[0] = keys[0] + np.stack((who['wave'] * swing, 0 * t, -.25 * who['wave'] * np.abs(swing)), 1); keys[1] = keys[1] + np.stack((.62 * swing, 0 * t, 0 * t), 1); shrug = shrug + 9 * up
        if not greet:
            for a, b, which, other, _ in who['habits']:
                if which == me: k = window(t, a, b, .06); towards(other, k); shrug = shrug + 3 * k
        clav = chest * ry(-sign * shrug * -1.0); D[s + 'Shoulder'] = clav; mirror = at(sign, 1, 1); centre = place('UpperChest')
        wrist = centre + chest.apply(keys[0] * mirror) + np.stack((0 * t, 0 * t, .0015 * breath), 1); shoulder = place(s + 'UpperArm')
        upper, fore = limb(rig, s + 'UpperArm', s + 'LowerArm', s + 'Hand', shoulder, wrist, chest.apply(keys[3] * mirror), 1)
        hand = frame(chest.apply(keys[1] * mirror), chest.apply(keys[2] * mirror)) * frame([sign, 0, 0], [0, 0, -1.]).inv()
        # half of the hand's roll is taken by the forearm, or the cuff wrings
        q = (fore.inv() * hand).as_quat(); roll = np.unwrap(2 * np.arctan2(q[:, 0], q[:, 3]), period=2 * np.pi); roll = np.degrees((roll + np.pi) % (2 * np.pi) - np.pi); fore = fore * rx(np.clip(roll, -110, 110) * .55)
        D[s + 'UpperArm'], D[s + 'LowerArm'], D[s + 'Hand'] = upper, fore, hand; D['elbow_vol' + suffix] = upper * half(upper, fore); D['shoulder_vol' + suffix] = mix(clav, upper, .5)
        for finger, k in (('Index', .88), ('Middle', 1.), ('Ring', 1.06), ('Pinky', 1.12)):
            total = np.zeros(n)
            for joint, deg in (('Proximal', 58), ('Intermediate', 78), ('Distal', 46)): total = total + deg * k * fist * (1 + .05 * late); D[s + finger + joint] = hand * ry(sign * total)
        thumb = np.zeros(n)
        for joint, deg in (('Proximal', 14), ('Intermediate', 26), ('Distal', 30)): thumb = thumb + deg * fist; D[s + 'Thumb' + joint] = hand * rz(sign * thumb * .55) * ry(sign * thumb * .8)
    return D, hips, None


def half(a, b): return R.from_rotvec((a.inv() * b).as_rotvec() * .5)


def limb(rig, one, two, end, start, goal, pole, bend):
    """Two bones from start to goal, the joint towards pole. bend: 1 an elbow (folds away from the pole), -1 a knee (folds towards its back)."""
    la, lb = np.linalg.norm(rig.p[two] - rig.p[one]), np.linalg.norm(rig.p[end] - rig.p[two]); d = goal - start; long = np.linalg.norm(d, axis=1); reach = np.clip(long, abs(la - lb) * 1.05 + .002, (la + lb) * .992); way = unit(d)
    pole = unit(pole - np.sum(pole * way, axis=1, keepdims=True) * way); c = np.clip((la ** 2 + reach ** 2 - lb ** 2) / (2 * la * reach), -1, 1); joint = start + way * (la * c)[:, None] + pole * (la * np.sqrt(1 - c ** 2))[:, None]
    a, b = unit(joint - start), unit(start + way * reach[:, None] - joint); front = pole * -bend; axis = np.cross(way, front); fore = at(0, -1, 0)
    return frame(a, np.cross(axis, a)) * frame(rig.p[two] - rig.p[one], fore).inv(), frame(b, np.cross(axis, b)) * frame(rig.p[end] - rig.p[two], fore).inv()


if __name__ == '__main__':
    source, out, name = Path(sys.argv[2]), Path(sys.argv[3]), sys.argv[4]; fb = AnimationFile(source); rig = Rig(fb); who = WHO[name]
    for take, frames, greet in (('idle', 368, False), ('happy', 84, True)):
        G.OVER = 1 if take == 'idle' else 2; g = dict(frames=frames, n=frames * G.OVER + 1); G.author = lambda rig_, g_, greet=greet, frames=frames: body(rig_, who, frames, greet); G.bake(fb, 'Armature|' + take, rig, g)
    encode_bin.write(str(out), encode_element(fb.root), fb.version); print('wrote', out)
