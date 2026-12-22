"""python -B tools/blender/pet_idle.py <Blender 4.2 io_scene_fbx folder> <in.fbx> <out.fbx> [idle,idle_tense,...]

2026-12-22 (Claude, owner: "宠物站着和动起来都很死板，尤其是战斗中罐子外"): the pets' standing takes, by the same means as
pet_gait.py. The old ones were one take tilted five ways: the body rocked as a block and took its four legs along, so the
paws slid and the front pair left the ground. Here the paws are fixed to the floor and the body shifts its weight over them;
a paw only moves by taking a step. Moods read from the posture: low and springy when tense, chest out and scraping the
ground when bold, one paw drawn up and looking away when shy, tapping when happy.

Tables are poses over the take (phase 0..1), eased from one to the next. hips and chest: x ahead, y to the right, z up, then
pitch (nose up), roll (right side down), yaw (to the left); head: pitch, roll, yaw; arms: forward, out, elbow for the left and
the right one. Lengths in the pet's height, angles in degrees. STYLE scales them for each pet.
idle starts exactly in the pose it started in before: every other take of these files is built on that frame.
"""
from pathlib import Path
import sys

import numpy as np
from scipy.interpolate import PchipInterpolator

sys.path.insert(0, str(Path(__file__).resolve().parent))
from pet_gait import RIGS, Block, Pet, bake, mix, place, plant, skull, species, tilt
from anim_v4_fbx import AnimationFile, encode_element
from hero_gait import smooth
from io_scene_fbx import encode_bin

# time: length of a take; sway: sideways and turning; leg: heights, steps and lifts (short legs do less); tail; head
STYLE = {
    'fox': dict(time=1.0, sway=1.0, leg=1.0, tail=1.0, head=1.0),
    'pup': dict(time=.92, sway=1.25, leg=1.1, tail=1.6, head=1.2),
    'shadecat': dict(time=1.16, sway=.95, leg=.9, tail=1.2, head=.85),
    'acorn': dict(time=.95, sway=1.15, leg=.50, tail=1.5, head=1.1),
    'shark': dict(time=1.0, sway=1.15, leg=.55, tail=1.0, head=1.0),
    'starbear': dict(time=1.1, sway=1.0, leg=.9, tail=1.0, head=1.0),
}
O = (0,) * 6
# breath: (cycles, height); beat: (cycles, height) of a springy bob, down first; tail: (sideways, cycles, carried higher by)
# paws: (paw, from, to, x, y, lift[, 'hold']) a step to a place x ahead and y to the right of where it stands; lift 0 = it scrapes
# stand: where the paws are for the whole take; hop: (from, length, height); toes: heels up (phase, degrees)
FOUR = {
    'idle': dict(sec=3.4, breath=(2, .007), tail=(8, 2, 0),
        hips=[(0, *O), (.20, 0, -.014, -.003, 0, -2.0, 2.0), (.46, -.003, -.012, -.002, 0, -1.6, 1.4), (.66, 0, .014, -.004, 0, 2.0, -2.0), (.86, .002, .010, -.001, 0, 1.2, -1.0)],
        chest=[(0, *O), (.17, .004, -.011, .002, 1.0, -1.6, -2.0), (.45, .002, -.010, 0, .4, -1.4, -2.6), (.63, -.002, .012, .001, .6, 1.8, 2.4), (.86, 0, .008, 0, 0, 1.0, 1.4)],
        head=[(0, 0, 0, 0), (.14, 4, -2, -3), (.24, 1, 4, 9), (.44, 2, 5, 10), (.54, -3, 1, 1), (.66, 2, -5, -9), (.84, 1, -4, -8), (.94, -2, 0, 0)],
        paws=[('RF', .24, .34, .024, 0, .026), ('RF', .57, .66, 0, 0, .020), ('LH', .74, .83, -.020, 0, .022), ('LH', .92, 1.0, 0, 0, .016)]),
    'idle_tense': dict(sec=2.0, breath=(4, .003), beat=(4, .013), tail=(6, 4, 14),
        stand=dict(LF=(.030, -.012), RF=(.008, .012), LH=(-.008, -.012), RH=(-.030, .012)),
        hips=[(0, -.012, 0, -.030, 0, 0, 0), (.25, -.010, -.012, -.034, 0, -2, 2), (.5, -.012, 0, -.030, 0, 0, 0), (.75, -.010, .012, -.034, 0, 2, -2)],
        chest=[(0, -.004, 0, -.052, -4, 0, 0), (.25, 0, -.012, -.056, -5, -2.5, -3), (.5, -.004, 0, -.050, -4, 0, 0), (.75, 0, .012, -.056, -5, 2.5, 3)],
        head=[(0, -3, 0, 0), (.25, -5, 3, 5), (.5, -2, 0, 0), (.75, -5, -3, -5)]),
    'idle_bold': dict(sec=2.6, breath=(2, .008), tail=(10, 2, 10),
        hips=[(0, *O), (.28, 0, -.010, -.004, 2, -1.5, 2), (.58, 0, -.010, -.004, 2, -1.5, 2), (.80, 0, .006, 0, 1, 1, -1)],
        chest=[(0, .004, 0, .008, 4, 0, 0), (.24, .006, -.014, .012, 6, -2.5, -2), (.50, .010, -.014, .002, 3, -2.5, -2), (.66, 0, -.004, .010, 6, 0, 0), (.82, 0, .006, .014, 7, 1, 1)],
        head=[(0, 6, 0, 0), (.20, 9, -4, -6), (.36, -3, -2, -4), (.50, 0, -2, -4), (.66, 13, 4, 6), (.74, 2, 0, 0), (.84, 10, -3, 0)],
        paws=[('RF', .18, .33, .045, 0, .060), ('RF', .34, .49, -.045, 0, 0), ('RF', .53, .65, 0, 0, .034)]),
    'idle_shy': dict(sec=3.2, breath=(3, .005), tail=(4, 1, -16),
        hips=[(0, -.020, .008, -.034, 0, 1, -3), (.5, -.024, .010, -.038, 0, 1.4, -4), (.72, -.016, .006, -.030, 0, .6, -2)],
        chest=[(0, -.018, .010, -.036, -2, 1.5, -4), (.4, -.022, .012, -.040, -3, 2, -6), (.70, -.008, .006, -.022, 1, .6, 0), (.82, -.012, .008, -.028, 0, 1, -2)],
        head=[(0, -9, 4, -16), (.3, -12, 6, -20), (.56, -12, 6, -19), (.68, 3, -3, 8), (.80, 2, -3, 9), (.92, -7, 3, -12)],
        paws=[('LF', .10, .62, .018, .006, .045, 'hold')]),
    'idle_soft': dict(sec=4.0, breath=(2, .010), tail=(13, 1, 4),
        hips=[(0, -.006, 0, -.018, 0, 0, 0), (.25, -.006, -.018, -.022, 0, -2.6, 3), (.5, -.006, 0, -.018, 0, 0, 0), (.75, -.006, .018, -.022, 0, 2.6, -3)],
        chest=[(0, 0, 0, -.008, 0, 0, 0), (.27, 0, -.014, -.010, 0, -2.4, -2.5), (.5, 0, 0, -.008, 0, 0, 0), (.77, 0, .014, -.010, 0, 2.4, 2.5)],
        head=[(0, -2, 0, 0), (.25, 2, 9, 6), (.5, -4, 0, 0), (.75, 2, -9, -6)]),
    'idle_happy': dict(sec=1.7, breath=(2, .003), beat=(4, -.013), tail=(24, 4, 12),
        hips=[(0, *O), (.125, 0, .010, 0, 0, 1.5, 7), (.375, 0, -.010, 0, 0, -1.5, -7), (.625, 0, .010, 0, 0, 1.5, 7), (.875, 0, -.010, 0, 0, -1.5, -7)],
        chest=[(0, 0, 0, 0, 3, 0, 0), (.125, 0, .012, .004, 4, 2.5, -3), (.375, 0, -.012, .004, 4, -2.5, 3), (.625, 0, .012, .004, 4, 2.5, -3), (.875, 0, -.012, .004, 4, -2.5, 3)],
        head=[(0, 4, 0, 0), (.125, 7, 6, 0), (.375, 7, -6, 0), (.625, 7, 6, 0), (.875, 7, -6, 0)],
        paws=[('LF', .02, .22, 0, 0, .048), ('RF', .27, .47, 0, 0, .048), ('LF', .52, .72, 0, 0, .048), ('RF', .77, .97, 0, 0, .048)]),
    'listen': dict(sec=1.7, once=True, breath=(1, .005), tail=(5, 2, 6),
        hips=[(0, *O), (.2, 0, .008, 0, 0, 1, 0), (.7, 0, .008, 0, 0, 1, 0), (1, *O)],
        chest=[(0, *O), (.16, .004, .010, .010, 3, 1.4, 0), (.7, .004, .010, .008, 3, 1.4, 0), (1, *O)],
        head=[(0, 0, 0, 0), (.14, 8, 3, 6), (.30, 7, 13, 10), (.52, 7, 12, 10), (.66, 6, -10, -6), (.82, 5, -9, -6), (1, 0, 0, 0)],
        paws=[('LF', .14, .80, .012, 0, .042, 'hold')]),
    'stretch': dict(sec=2.4, once=True, breath=(1, .004), tail=(10, 3, 16),
        hips=[(0, *O), (.12, .004, 0, .002, 0, 0, 0), (.34, -.040, 0, .008, -6, 0, 0), (.56, -.045, 0, .012, -7, 0, 0), (.80, .004, 0, -.004, 1, 0, 0), (1, *O)],
        chest=[(0, *O), (.12, .004, 0, .010, 3, 0, 0), (.36, -.030, 0, -.090, -12, 0, 0), (.56, -.034, 0, -.100, -13, 0, 0), (.80, .006, 0, .012, 5, 0, 0), (1, *O)],
        head=[(0, 0, 0, 0), (.12, 6, 0, 0), (.34, 10, 0, 0), (.50, 16, 3, 0), (.60, 14, -3, 0), (.80, 8, 0, 0), (1, 0, 0, 0)],
        paws=[('LF', .12, .24, .055, 0, .030), ('RF', .20, .32, .062, 0, .030), ('LF', .66, .77, 0, 0, .024), ('RF', .74, .85, 0, 0, .024)]),
}
TWO = {
    'idle': dict(sec=3.4, breath=(2, .007), tail=(16, 2, 0),
        hips=[(0, *O), (.24, 0, -.018, -.003, 0, -2.4, 3), (.46, 0, -.015, -.002, 0, -2.0, 2), (.70, 0, .018, -.003, 0, 2.4, -3), (.90, 0, .008, 0, 0, 1, -1)],
        chest=[(0, *O), (.27, 0, 0, 0, 1.5, -1.0, -3), (.49, 0, 0, 0, .5, -.8, -2), (.73, 0, 0, 0, 1.5, 1.0, 3), (.92, 0, 0, 0, 0, .4, 1)],
        head=[(0, 0, 0, 0), (.20, 3, 3, 6), (.42, 2, 5, 7), (.54, -3, 0, 0), (.70, 2, -5, -7), (.86, 1, -3, -5)],
        arms=[(0, *O), (.26, 7, 3, 5, -5, 1, 2), (.50, 0, 0, 2, 0, 0, 2), (.75, -5, 1, 2, 7, 3, 5)],
        paws=[('RH', .28, .39, .016, .004, .020), ('RH', .55, .64, 0, 0, .016)]),
    'idle_tense': dict(sec=2.0, breath=(4, .003), beat=(4, .012), tail=(12, 4, 8), stand=dict(LH=(.022, -.010), RH=(-.018, .010)),
        hips=[(0, 0, 0, -.016, -3, 0, -6), (.25, 0, -.014, -.018, -3, -2, -4), (.5, 0, 0, -.016, -3, 0, -6), (.75, 0, .014, -.018, -3, 2, -8)],
        chest=[(0, 0, 0, 0, -8, 0, -4), (.25, 0, 0, 0, -9, -2, -1), (.5, 0, 0, 0, -8, 0, -4), (.75, 0, 0, 0, -9, 2, -7)],
        head=[(0, 2, 0, 0), (.25, 0, 3, 3), (.5, 2, 0, 0), (.75, 0, -3, -3)],
        arms=[(0, 52, 12, 52, 40, 14, 58), (.25, 58, 12, 48, 36, 16, 62), (.5, 52, 12, 52, 40, 14, 58), (.75, 46, 14, 58, 48, 12, 52)]),
    'idle_bold': dict(sec=2.6, breath=(2, .008), tail=(18, 2, 10),
        hips=[(0, 0, 0, 0, 2, 0, 0), (.26, 0, -.018, -.002, 3, -3, 4), (.56, 0, -.016, -.002, 3, -3, 3), (.80, 0, .010, 0, 2, 2, -2)],
        chest=[(0, 0, 0, 0, 6, 0, 0), (.26, 0, 0, 0, 8, -2, 3), (.38, 0, 0, 0, 1, -2, 3), (.60, 0, 0, 0, 8, -1, 2), (.82, 0, 0, 0, 9, 1, -2)],
        head=[(0, 5, 0, 0), (.22, 9, -4, 4), (.38, -5, -2, 2), (.52, 2, -2, 2), (.68, 9, 5, -4), (.84, 8, -3, 0)],
        arms=[(0, -12, 30, 58, -12, 30, 58), (.26, 20, 34, 64, -26, 30, 50), (.38, -20, 26, 40, 26, 28, 60), (.62, -14, 34, 62, -14, 34, 62), (.82, -10, 38, 70, -10, 38, 70)],
        paws=[('RH', .20, .36, .026, 0, .056), ('RH', .56, .68, 0, 0, .030)]),
    'idle_shy': dict(sec=3.2, breath=(3, .005), tail=(8, 1, -8), stand=dict(LH=(0, .006), RH=(.004, -.006)),
        hips=[(0, -.006, .008, -.010, 0, 1.5, -9), (.4, -.008, .012, -.012, 0, 2, -12), (.70, -.002, .004, -.006, 0, 0, -3), (.84, -.004, .006, -.008, 0, 1, -6)],
        chest=[(0, 0, 0, 0, -5, 2, -10), (.4, 0, 0, 0, -7, 3, -15), (.70, 0, 0, 0, -1, 0, -2), (.84, 0, 0, 0, -3, 1, -6)],
        head=[(0, -8, 5, -18), (.28, -11, 7, -24), (.56, -11, 7, -22), (.68, 3, -4, 7), (.80, 2, -4, 8), (.92, -6, 3, -13)],
        arms=[(0, 40, -10, 44, 36, -10, 50), (.18, 44, -12, 50, 34, -10, 44), (.36, 38, -10, 44, 40, -12, 52), (.56, 44, -12, 50, 34, -10, 46), (.74, 34, -4, 40, 32, -4, 42)],
        paws=[('RH', .16, .26, .014, -.010, .010), ('RH', .40, .50, .004, -.012, .010), ('RH', .86, .96, .0, .0, .010)]),
    'idle_soft': dict(sec=4.0, breath=(2, .010), tail=(20, 1, 0),
        hips=[(0, 0, 0, -.004, 0, 0, 0), (.25, 0, -.022, -.006, 0, -3.4, 4), (.5, 0, 0, -.004, 0, 0, 0), (.75, 0, .022, -.006, 0, 3.4, -4)],
        chest=[(0, 0, 0, 0, 0, 0, 0), (.28, 0, 0, 0, 1, -2.4, 0), (.5, 0, 0, 0, 0, 0, 0), (.78, 0, 0, 0, 1, 2.4, 0)],
        head=[(0, -2, 0, 0), (.27, 2, 9, 5), (.5, -4, 0, 0), (.77, 2, -9, -5)],
        arms=[(0, 0, 2, 6, 0, 2, 6), (.29, 10, 6, 12, -8, 3, 6), (.5, 0, 2, 6, 0, 2, 6), (.79, -8, 3, 6, 10, 6, 12)]),
    'idle_happy': dict(sec=1.5, breath=(2, .002), tail=(26, 2, 12), hop=[(.12, .28, .075), (.62, .28, .075)],
        hips=[(0, 0, 0, -.010, 0, 0, 0), (.07, 0, -.006, -.020, 0, -2, 3), (.24, 0, -.008, .004, 0, -5, 5), (.44, 0, 0, -.018, 0, 0, 0), (.57, 0, .006, -.020, 0, 2, -3), (.74, 0, .008, .004, 0, 5, -5), (.94, 0, 0, -.018, 0, 0, 0)],
        chest=[(0, 0, 0, 0, 2, 0, 0), (.07, 0, 0, 0, -5, -1, 0), (.24, 0, 0, 0, 6, -5, 4), (.44, 0, 0, 0, -4, 0, 0), (.57, 0, 0, 0, -5, 1, 0), (.74, 0, 0, 0, 6, 5, -4), (.94, 0, 0, 0, -4, 0, 0)],
        head=[(0, 3, 0, 0), (.24, 9, 6, 0), (.44, -4, 0, 0), (.74, 9, -6, 0), (.94, -4, 0, 0)],
        arms=[(0, 10, 20, 30, 10, 20, 30), (.07, -14, 12, 26, -14, 12, 26), (.24, 40, 84, 24, 34, 78, 26), (.44, -6, 26, 34, -6, 26, 34), (.57, -14, 12, 26, -14, 12, 26), (.74, 34, 78, 26, 40, 84, 24), (.94, -6, 26, 34, -6, 26, 34)]),
    'listen': dict(sec=1.8, once=True, breath=(1, .005), tail=(10, 2, 8),
        hips=[(0, *O), (.2, 0, -.012, 0, 0, -2, 4), (.74, 0, -.012, 0, 0, -2, 4), (1, *O)],
        chest=[(0, *O), (.18, 0, 0, 0, -3, -2, 8), (.74, 0, 0, 0, -3, -2, 8), (1, *O)],
        head=[(0, 0, 0, 0), (.16, 5, 4, 6), (.32, 4, 14, 14), (.56, 4, 13, 14), (.70, 5, 4, 4), (.84, 3, 0, 0), (1, 0, 0, 0)],
        arms=[(0, *O), (.24, 6, 4, 10, 66, 58, 52), (.44, 6, 4, 10, 72, 62, 58), (.58, 6, 4, 10, 66, 58, 50), (.80, 4, 2, 6, 20, 16, 22), (1, *O)]),
    'stretch': dict(sec=2.8, once=True, breath=(1, .004), tail=(12, 2, 14), toes=[(0, 0), (.20, 0), (.40, -22), (.60, -22), (.76, 0), (1, 0)],
        hips=[(0, *O), (.12, 0, 0, -.012, 0, 0, 0), (.42, .004, 0, .010, 5, 0, 0), (.60, .004, 0, .010, 5, 0, 0), (.80, 0, 0, -.014, 0, 0, 0), (1, *O)],
        chest=[(0, *O), (.12, 0, 0, 0, -8, 0, 0), (.42, 0, 0, 0, 12, -2, 0), (.60, 0, 0, 0, 13, 3, 0), (.80, 0, 0, 0, -6, 0, 0), (1, *O)],
        head=[(0, 0, 0, 0), (.12, -8, 0, 0), (.42, 14, 5, 0), (.60, 16, -5, 0), (.80, -6, 0, 0), (.90, 3, 0, 0), (1, 0, 0, 0)],
        arms=[(0, *O), (.12, 24, 4, 46, 24, 4, 46), (.42, 26, 96, 20, 20, 88, 26), (.60, 14, 104, 8, 14, 98, 8), (.80, 8, 24, 18, 8, 24, 18), (1, *O)]),
}


def table(rows, t, once):
    """Eased track through (phase, values...) rows; a loop closes on itself."""
    rows = sorted(rows); x = np.array([r[0] for r in rows], float); y = np.array([r[1:] for r in rows], float)
    if not once: x, y = np.r_[x - 1, x, x + 1], np.r_[y, y, y]
    return PchipInterpolator(x, y)(np.clip(t, x[0], x[-1]))


def steps(s, k, t, scale):
    """Where one paw is: ahead, to the right, height, pitch, on the ground?"""
    x0, y0 = s.get('stand', {}).get(k, (0, 0)); mine = [p for p in s.get('paws', []) if p[0] == k]
    x, y, z, a = np.full(len(t), float(x0)), np.full(len(t), float(y0)), np.zeros(len(t)), np.zeros(len(t)); on = np.ones(len(t), bool)
    px, py = x0, y0
    for _, start, end, dx, dy, lift, *hold in mine:
        u = (t - start) / (end - start); inside = (u > 0) & (u < 1)
        if hold:                                                    # drawn up, kept there trembling a little, set down again
            env = smooth(u / .16) * smooth((1 - u) / .16)
            x += np.where(inside, dx * env, 0); y += np.where(inside, dy * env, 0)
            z += np.where(inside, lift * (env + .05 * env * np.sin(u * 40)), 0); a += np.where(inside, -34 * env, 0)
        else:
            go = smooth(u); x += (x0 + dx - px) * go; y += (y0 + dy - py) * go; px, py = x0 + dx, y0 + dy
            arc = np.sin(np.pi * np.clip(u, 0, 1)) ** 1.2
            z += np.where(inside, lift * arc, 0); a += np.where(inside, -400 * lift * arc * (1 - u), 0)
        if lift > 0: on &= ~inside
    if 'toes' in s: a = a + table(s['toes'], t, True)[:, 0]
    return x * scale, y * scale, z * scale, a, on


def hops(s, t):
    z, up = np.zeros(len(t)), np.zeros(len(t), bool)
    for start, length, height in s.get('hop', []):
        u = (t - start) / length; k = (u > 0) & (u < 1); z += np.where(k, height * 4 * u * (1 - u), 0); up |= k
    return z, up


def stand(pet, s, style, t, exact):
    n = len(t); w = 2 * np.pi; up = np.array([0, 0, 1.]); spec = pet.spec; once = s.get('once', False); ends = ('H',) if pet.two else ('H', 'F')
    sway, lift, turn = style['sway'], style['leg'], style['head']
    scale = np.array([lift, sway, lift, 1, sway, sway])
    H, C, D = (table(s[key], t, once) * k for key, k in (('hips', scale), ('chest', scale), ('head', np.array([turn, turn, turn]))))
    cycles, deep = s['breath']; air = deep * np.sin(w * cycles * t)
    beats, high = s.get('beat', (0, 0)); bob = -high * lift * np.sin(np.pi * beats * t) ** 2
    jump, flying = hops(s, t); jump = jump * lift
    fore = tilt(pet, C[:, 3] + 60 * air, C[:, 4], C[:, 5])
    if pet.two:
        root = pet.p['Hips']
        hips = Block(tilt(pet, H[:, 3], H[:, 4], H[:, 5]), root, np.outer(H[:, 0], pet.f) + np.outer(H[:, 1], pet.s) + np.outer(H[:, 2] + .5 * air + bob + jump, up))
        blocks = ((hips, ('LH', 'RH')),)
    else:
        hips = Block(tilt(pet, H[:, 3], H[:, 4], H[:, 5]), pet.centre['H'], np.outer(H[:, 0], pet.f) + np.outer(H[:, 1], pet.s) + np.outer(H[:, 2] + .5 * air + bob + jump, up))
        chest = Block(fore, pet.centre['F'], np.outer(C[:, 0], pet.f) + np.outer(C[:, 1], pet.s) + np.outer(C[:, 2] + air + .85 * bob + jump, up))
        blocks = ((hips, ('LH', 'RH')), (chest, ('LF', 'RF')))
    paws = {}
    for k in spec['legs']:
        x, y, z, a, on = steps(s, k, t, lift)
        if flying.any(): z, a, on = z + jump, a - 300 * jump, on & ~flying
        paws[k] = place(pet, {}, k, x, z, a) + [z, on]; paws[k][0] += np.outer(y, pet.s)
    out = {}
    def body():
        if pet.two:
            out['Hips'] = (hips.rot, hips(root)); prev = 'Hips'
            for b, k in list(spec['mid']) + [(spec['chest'][0], 1)]:
                out[b] = (mix(hips.rot, fore, k), out[prev][1] + out[prev][0].apply(np.tile(pet.p[b] - pet.p[prev], (n, 1)))); prev = b
            return
        for b in spec['pelvis']: out[b] = (hips.rot, hips(pet.p[b]))
        for b, k in spec['mid']: out[b] = (mix(hips.rot, chest.rot, k), (1 - k) * hips(pet.p[b]) + k * chest(pet.p[b]))
        for b in spec['chest']: out[b] = (chest.rot, chest(pet.p[b]))
    body(); g = {}
    plant(pet, g, paws, blocks, out, loop=not once)
    body()
    head = tilt(pet, D[:, 0] + .35 * C[:, 3], D[:, 1] + .3 * C[:, 4], D[:, 2] + .3 * C[:, 5])
    skull(pet, out, mix(fore, head, .5), head)
    side, waves, carry = s['tail']; prev = None
    for i, b in enumerate(spec['tail']):
        late = .09 * i; fade = 1 if not once else smooth(t / .15) * smooth((1 - t) / .15)
        sweep = np.sin(w * (waves * t - late)) + (np.sin(w * late) if exact else 0)
        curl = tilt(pet, -carry * fade / len(spec['tail']), 0, side * style['tail'] * fade * sweep * (.6 + .4 * i))
        if prev is None: out[b] = (hips.rot * curl, hips(pet.p[b]) if not pet.two else out['Hips'][1] + hips.rot.apply(np.tile(pet.p[b] - root, (n, 1))))
        else: out[b] = (out[prev][0] * curl, out[prev][1] + out[prev][0].apply(np.tile(pet.p[b] - pet.p[prev], (n, 1))))
        prev = b
    if pet.two:
        A = table(s['arms'], t, once)
        for key, sign, i in (('L', 1, 0), ('R', -1, 3)):
            prev, (clav, upper, lower, hand) = spec['chest'][-1], spec['arms'][key]
            reach, away, elbow = A[:, i], A[:, i + 1], A[:, i + 2]
            shrug = np.clip(reach, 0, 160) * .16 + np.clip(away, 0, 90) * .14
            top = fore * tilt(pet, reach, sign * away, 0); fold = top * tilt(pet, elbow, 0, 0)
            for b, rot in ((clav, fore * tilt(pet, 0, sign * shrug * .5, 0)), (upper, top), (lower, fold), (hand, fold)):
                out[b] = (rot, out[prev][1] + out[prev][0].apply(np.tile(pet.p[b] - pet.p[prev], (n, 1)))); prev = b
    return out, g


def main():
    source, target = Path(sys.argv[2]), Path(sys.argv[3]); kind = species(source)
    fb = AnimationFile(source); pet = Pet(fb, RIGS[kind]); poses = TWO if pet.two else FOUR; style = STYLE[kind]
    for clip in (sys.argv[4].split(',') if len(sys.argv) > 4 else poses):
        s = poses[clip]; frames = round(s['sec'] * style['time'] * 30); t = np.arange(frames + 1) / frames
        out, g = stand(pet, s, style, t, clip == 'idle')
        bake(fb, 'Armature|' + clip, pet, pet.complete(out, len(t)), over=1)
        print(f"{kind:8s} {clip:10s} {frames:3d} frames  sunk {g['sunk']:.3f}  paw off the ground {max(max(abs(a) for a in v) for v in g['gap'].values()) * 100:.1f}  "
              f"slip {max(g['slip'].values()) * 100:.1f} (hundredths)  leg use {max(g['far'].values()):.2f}", flush=True)
    encode_bin.write(str(target), encode_element(fb.root), fb.version)


if __name__ == '__main__':
    main()
