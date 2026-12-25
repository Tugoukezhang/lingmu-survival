"""python -B tools/kit/tackle.py [name ...]: what he fishes with. rod_0: a bamboo rod, 1.22 m, held a hand's breadth above its foot (y = 0 is the grip,
the rod runs along +y, the reel hangs on the -z side); World/FishingRod.cs bends it. float_0: a red and white float, its water line at y = 0."""
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from harbour import hoop, lathe, limb
from kit import Mesh, bake, lin, tone, turn, write
from town import BRASS, CLAY, ball, lashing, rope

UP = np.array([0, 1., 0]); BAMBOO, NODE, GRIP, CLARET = (226, 178, 98), (168, 112, 62), (128, 82, 58), (206, 74, 62)


def rod(seed=411):
    """Seven joints of bamboo that get thinner and shorter, a corked and corded grip, a wooden reel with a brass crank, three brass eyes."""
    rng = np.random.default_rng(seed); m = Mesh(); foot, tip = -.17, 1.05; r = lambda y: .0195 - (y - foot) / (tip - foot) * .0125
    joints = np.array([foot, .02, .24, .45, .635, .80, .94, tip])
    for a, b in zip(joints[:-1], joints[1:]):                       # each joint swells a little at both ends and carries a dark ring
        y = np.array([a, a + .012, a + (b - a) * .35, a + (b - a) * .7, b - .012, b]); swell = np.array([1.10, 1.0, .93, .93, 1.0, 1.12]); limb(m, rng, np.stack((y * 0, y, y * 0), 1), r(y) * swell, np.array(BAMBOO) * rng.uniform(.94, 1.05), 8, close=False)
        if b < tip: limb(m, rng, [(0, b - .007, 0), (0, b, 0), (0, b + .007, 0)], np.array([1.10, 1.24, 1.10]) * r(b), NODE, 8, close=False)
    ball(m, (0, foot, 0), (.026, .020, .026), tone(CLAY, *CLARET), sides=10)
    limb(m, rng, [(0, -.135, 0), (0, -.10, 0), (0, .06, 0), (0, .095, 0)], [.024, .0285, .0285, .023], GRIP, 10, close=False)      # the grip, the hand closes round it
    for y in (-.118, .078): lashing(m, rng, (0, y, 0), (0, 1, 0), .0265, turns=3, thick=.0052, tint=np.array([1.12, .60, .52]))
    lashing(m, rng, (0, .335, 0), (0, 1, 0), r(.335) * .98, turns=4, thick=.0046, tint=np.array([1.12, .60, .52])); lashing(m, rng, (0, .72, 0), (0, 1, 0), r(.72) * .98, turns=3, thick=.0040, tint=np.array([1.12, .60, .52]))
    axle = turn((0, 1, 0), 0); at = np.array([0, .185, -.062]); limb(m, rng, [(0, .185, -.012), (0, .185, -.040)], [.010, .008], BRASS_RGB, 6)
    lathe(m, rng, [[(-.030, .010), (-.030, .044), (-.022, .046), (-.020, .030)], [(-.020, .030), (.020, .030)], [(.020, .030), (.022, .046), (.030, .044), (.030, .010)]], [NODE, (244, 232, 204), NODE], 16, axle, at)
    for x in (-.031, .031): ball(m, at + [x, 0, 0], (.006, .013, .013), tone(CLAY, *BRASS_RGB), sides=8, rings=3)
    limb(m, rng, [at + [.034, 0, 0], at + [.040, .006, 0], at + [.040, .034, .004]], [.0045, .0045, .0045], BRASS_RGB, 5); ball(m, at + [.050, .036, .004], (.013, .009, .009), tone(CLAY, *CLARET), sides=8, rings=4)
    for y in (.40, .70, .90): hoop(m, rng, (0, y, -(r(y) + .011)), (0, 1, 0), .0115, .0030, BRASS_RGB, n=10, sides=4)
    hoop(m, rng, (0, tip + .010, 0), (1, 0, 0), .0105, .0030, BRASS_RGB, n=10, sides=4)
    rope(m, [at + [0, .030, -.002], (0, .40, -(r(.40) + .011)), (0, .70, -(r(.70) + .011)), (0, .90, -(r(.90) + .011)), (0, tip + .004, -.002)], .0016, 3, 1.5)   # the line along the rod
    bake(m, .10, 32, shade=lin(150, 120, 128), low=.40, ground=False); return m


def bobber(seed=421):
    """Cream below, coral above, a white band between, a stick with a red tip."""
    rng = np.random.default_rng(seed); m = Mesh(); R = .072; a = np.radians(np.linspace(-88, 88, 13)); shape = lambda q: [(np.sin(x) * R * 1.12, np.cos(x) * R) for x in q]
    up = turn((0, 0, 1), 90)                                        # the lathe turns along x
    lathe(m, rng, [shape(np.r_[a[a < .14], .151]), [(.012, R * .995), (.012, R * 1.03), (.024, R * 1.02), (.024, R * .97)], shape(np.r_[.302, a[a > .32]])], [(250, 240, 216), (255, 252, 240), CORAL], 14, up, (0, .012, 0), top=.20)
    limb(m, rng, [(0, .080, 0), (0, .150, 0), (0, .205, 0)], [.0085, .0070, .0065], (250, 240, 216), 6); ball(m, (0, .214, 0), (.0135, .0150, .0135), tone(CLAY, *CLARET), sides=8, rings=4); ball(m, (0, .090, 0), (.018, .010, .018), tone(CLAY, *BRASS_RGB), sides=8, rings=3)
    limb(m, rng, [(0, -.066, 0), (0, -.100, 0)], [.0075, .0055], NODE, 5); bake(m, .10, 24, shade=lin(170, 150, 160), low=.50, ground=False); return m


BRASS_RGB = (222, 178, 92); CORAL = (232, 84, 62)
PIECES = dict(rod_0=rod, float_0=bobber)
if __name__ == '__main__':
    for name in sys.argv[1:] or PIECES: write(name, PIECES[name]())
