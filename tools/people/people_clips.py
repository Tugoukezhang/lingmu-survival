"""What everybody does (people_motion.py says how it is moved). Seconds; their left is +.

Rules the idles keep, after watching ours next to the reference: the weight changes legs at least twice, a foot is really set down again, the head leads and the
trunk follows, no two parts start in the same frame, and somewhere in the loop the person does the thing only this person does."""
import re
from people_motion import *

def _acts():
    """The hand places of the gesture layer (ActingHolds.cs): they were solved on everybody's own skin."""
    for f in (HERE / 'ActingHolds.cs', Path('D:/Codex/lingmu-survival/unity/Assets/Scripts/World/ActingHolds.cs')):
        if f.exists(): break
    out, who = {}, None; num = lambda s: [float(x.strip().rstrip('f')) for x in s.split(',')]
    for line in f.read_text(encoding='utf-8-sig').splitlines():
        m = re.search(r'Gesture> (\w+)\(\) => new', line)
        if m: who = m[1].lower(); out[who] = {}
        m = re.search(r'\[HandAct\.(\w+)\] = new\((null|H\([^)]*\)), (null|H\([^)]*\)),', line)
        if m and who:
            def hold(s):
                if s == 'null': return None
                v = num(s[2:-1]); return Hold(v[0:3], v[3:6], v[6:9], v[9:12], sum(v[13:17]) / 4, v[17])
            out[who][m[1]] = (hold(m[2]), hold(m[3]))
    return out
ACT = _acts()
def L(who, act): a = ACT[who][act]; return a[0] or a[1]
def Rh(who, act): return ACT[who][act][1]
def blend(a, b, k): h = a.but(); h.v = a.v + (b.v - a.v) * k; return h

HANG = Hold((.30, -.93, .10), (.03, -1, .17), (-1, 0, -.25), (.55, -.2, -1), .26)
STYLE = {
 'hero': dict(seed=1, spread=.060, toes=9, settle=-.007, rest=dict(L=HANG.move(.02, .01, .02), R=HANG.move(-.01, 0, .05))),
 'ali': dict(seed=2, spread=.088, toes=13, settle=-.006, rest=dict(L=HANG.move(.02, .01, .04), R=HANG.move(.02, .01, .02))),
 'lumi': dict(seed=3, spread=.050, toes=5, settle=-.005, rest=dict(L=L('lumi', 'Rest'), R=Rh('lumi', 'Rest'))),
 'granny': dict(seed=4, spread=.076, toes=11, settle=-.005, rest=dict(L=L('granny', 'Rest'), R=Rh('granny', 'Rest'))),
}


class Play(Clip):
    """A clip of one person with the words an animator uses: stand, weight, step, look, hands."""
    def __init__(s, who, seconds, loop=True, **kw):
        super().__init__(seconds, loop, **kw); s.who, st = who, STYLE[who]; s.sp, s.toe = st['spread'], st['toes']; s.rest = st['rest']
        s.at = {'L': (s.sp, 0., 0., 0., s.toe), 'R': (-s.sp, 0., 0., 0., -s.toe)}; s.k(0, footL=s.at['L'], footR=s.at['R']); s.k(0, L=s.rest['L'], R=s.rest['R'])
        if not loop:
            for t in (0, seconds): s.k(t, hips=(0, 0, -.004), pelvis=(0, 0, 0), chest=(0, 0, 0), head=(0, 0, 0))
    def stand(s, l=None, r=None):
        """Where the feet are when the clip begins (outwards, ahead, toes out)."""
        for me, v, sg in (('L', l, 1), ('R', r, -1)):
            if v: s.at[me] = (sg * v[0], v[1], 0., 0., sg * v[2]); s.keys['foot' + me] = [(0, s.at[me])]
        return s
    def step(s, t, me, out, ahead, toes, dur=.40, lift=.026, roll=22):
        """Lift the foot, carry it, set it down heel or toe first."""
        a = s.at[me]; sg = 1 if me == 'L' else -1; b = (sg * out, ahead, 0., 0., sg * toes); f = 'foot' + me; mid = lambda k: tuple(p + (q - p) * k for p, q in zip(a, b)); back = b[1] < a[1]
        s.k(t, **{f: a}); m = mid(.22); s.k(t + .30 * dur, **{f: (m[0], m[1], lift * .55, roll, m[4])}); m = mid(.70); s.k(t + .62 * dur, **{f: (m[0], m[1], lift, roll * .35 if back else -3, m[4])})
        s.k(t + .92 * dur, **{f: (b[0], b[1], .002, 9 if back else -9, b[4])}); s.k(t + 1.12 * dur, **{f: b}); s.at[me] = b; return s
    def heels(s, t, l, r):
        """Up on the toes by so many degrees."""
        for me, d in (('L', l), ('R', r)): a = s.at[me]; s.k(t, **{'foot' + me: (a[0], a[1], 0., d, a[4])})
        return s
    def weight(s, t, k, down=0., ahead=0., much=1.):
        """k = 1 on the left leg, -1 on the right: hips across, pelvis tipped, chest and head against it."""
        s.k(t, hips=(k * .040 * much, ahead, -.012 - down), pelvis=(0, k * 6, -k * 6.6 * much), chest=(0, -k * 3, k * 4.4 * much)); return s


def hero_idle():
    c = Play('hero', 368 / 24, breath=3.07); A, B = c.rest['L'], c.rest['R']; SL, SR = L('hero', 'Straps'), Rh('hero', 'Straps')
    c.stand(r=(.084, .040, 20)); c.weight(0, 1); c.k(0, head=(1, 3, 6), L=A, R=B.move(.05, .02, .06))
    # looks out to his right: eyes, head, then the shoulders
    c.k(1.0, head=(2, 5, 6), chest=(0, -3, 4.4)); c.k(1.55, head=(-4, -34, -2)); c.k(2.0, chest=(-2, -17, 3), pelvis=(0, -3, -6)); c.k(3.4, head=(-6, -40, -4), chest=(-2, -18, 3), pelvis=(0, -4, -6), hips=(.042, .002, -.012))
    c.k(4.1, head=(6, -8, 4)); c.k(4.4, chest=(2, -4, 3), pelvis=(1, 2, -5)); c.still(0, 4.3, 'R')
    # over to the right leg: down, across, up; the left boot is set anew
    c.k(4.85, hips=(.012, .002, -.036), chest=(7, 0, 0), head=(8, 0, 0), pelvis=(3, 0, 0)); c.weight(5.4, -1); c.k(5.45, head=(-1, -2, -7)); c.step(4.95, 'L', .086, .036, 19, lift=.032)
    c.k(5.5, L=A.move(.10, .05, .10), R=B.move(.02, 0, -.04)); c.k(6.4, L=A.move(.05, .02, .06), R=B.move(-.01, 0, -.02))
    # something in the sky
    c.k(6.7, head=(3, 2, -7)); c.k(7.25, head=(-16, 24, 5)); c.k(7.6, chest=(-6, 11, -4), pelvis=(-2, 2, 6)); c.k(8.9, head=(-19, 32, 8), chest=(-7, 13, -4.5), pelvis=(-2, 3, 6), hips=(-.041, .003, -.010)); c.still(6.4, 8.9, 'L', 'R')
    # feet together, thumbs behind the braces, up on the toes twice: too much spring in his legs to stand
    c.k(9.5, hips=(-.012, 0, -.030), pelvis=(3, 0, 0), chest=(6, 2, 0), head=(6, 8, -2)); c.step(9.55, 'L', c.sp, 0, 9, lift=.026); c.step(9.98, 'R', c.sp, 0, 9, lift=.026)
    c.k(9.6, L=blend(A, SL, .35), R=blend(B, SR, .35)); c.k(10.1, L=SL, R=SR); c.k(13.0, L=SL, R=SR)
    c.k(10.62, hips=(0, 0, -.034), pelvis=(4, 0, 0), chest=(8, 0, 0), head=(7, 0, 0)); c.heels(10.62, 0, 0); c.k(11.0, hips=(0, .014, .030), pelvis=(-3, 0, 0), chest=(-8, 0, 0), head=(-9, 0, 3)); c.heels(10.95, 26, 26)
    c.k(11.5, hips=(0, 0, -.034), pelvis=(4, 0, 0), chest=(7, 0, 0), head=(5, 0, 0)); c.heels(11.42, 0, 0); c.k(11.9, hips=(0, .012, .024), pelvis=(-3, 0, 0), chest=(-7, 4, 2), head=(-8, 8, 6)); c.heels(11.85, 20, 20)
    c.k(12.4, hips=(.006, 0, -.026), pelvis=(2, 0, 0), chest=(3, 0, 2), head=(3, 2, 5)); c.heels(12.32, 0, 0); c.k(12.9, hips=(.010, .002, -.012), chest=(-3, 0, 3), head=(-3, 4, 8))
    c.k(13.3, L=blend(SL, A, .6), R=blend(SR, B, .6)); c.k(13.75, L=A.move(.06, .02, .10), R=B.move(.10, .04, .12)); c.k(14.4, L=A, R=B.move(.05, .02, .06))
    c.k(13.45, hips=(0, 0, -.030), pelvis=(2, 0, 0), chest=(5, 0, 0), head=(6, 0, 2)); c.weight(14.1, 1); c.step(13.5, 'R', .084, .040, 20, lift=.030); c.k(14.3, head=(2, 0, 7))
    return c


def ali_idle():
    c = Play('ali', 368 / 24, breath=3.07); A, B = c.rest['L'], c.rest['R']; HL, HR = L('ali', 'Hips'), Rh('ali', 'Hips')
    # one fist on the hip, the weight on the other leg, he looks a thing over the way a builder does
    c.stand(l=(.112, .046, 26)); c.weight(0, -1); c.k(0, head=(2, -2, -7), L=A.move(.02, 0, .05), R=HR)
    c.k(1.2, head=(4, 2, -6), chest=(1, 3, -4.4)); c.k(1.8, head=(6, 28, -10)); c.k(2.2, chest=(4, 12, -5), pelvis=(1, 0, 6.6)); c.k(3.1, head=(9, 33, -13), chest=(5, 13, -5)); c.k(3.5, head=(-2, 30, -11)); c.k(3.9, head=(7, 32, -12)); c.k(4.3, chest=(4, 12, -4)); c.k(4.5, head=(2, 6, -3)); c.still(0, 4.6, 'L', 'R')
    # he gives himself a push off, stands broad and works his shoulders
    c.k(5.0, hips=(-.010, .004, -.034), pelvis=(3, 0, 0), chest=(8, 2, 0), head=(9, 2, 0), L=A.move(.05, .02, .10), R=blend(HR, B, .7)); c.step(5.1, 'L', .098, 0, 14, lift=.028)
    c.k(5.7, hips=(.004, 0, -.012), pelvis=(-1, 0, 0), chest=(-4, 0, 0), head=(-2, 0, 0), R=B.move(.06, .02, .02), L=A.move(.06, .02, .02))
    up = lambda h, s, x=0, y=0, z=0: h.move(x, y, z).but(shrug=s)
    c.k(6.2, L=up(A, 15, .04, .10, .10), R=up(B, 15, .04, .10, .10), chest=(5, 0, 0), head=(6, 0, 0), hips=(0, .004, -.018)); c.k(6.62, L=up(A, 13, .12, .10, -.22), R=up(B, 13, .12, .10, -.22), chest=(-9, 0, 0), head=(-9, 0, 0), hips=(0, -.002, -.008)); c.k(7.1, L=up(A, -4, .10, -.02, -.10), R=up(B, -4, .10, -.02, -.10), chest=(-6, 0, 0), head=(-4, 0, 0))
    c.k(7.55, L=A.move(.03, .02, .06), R=B.move(.03, .02, .06), chest=(3, 0, 0), head=(4, 0, 0), hips=(0, 0, -.020))
    # over to the left leg, a hand to the back of his head, a glance the other way
    c.k(8.0, hips=(-.010, 0, -.026), head=(6, -2, 0), chest=(5, 0, 0)); c.weight(8.6, 1); c.step(8.05, 'R', .112, .046, 26, lift=.030); SC = Rh('ali', 'Scratch')
    c.k(8.75, R=blend(B, SC, .45).move(.12, 0, .10)); c.k(9.25, R=SC); c.k(9.1, head=(9, -8, 9), chest=(3, -6, 6)); c.k(10.9, R=SC, head=(6, -22, 10), chest=(3, -10, 6)); c.beat('R', 9.3, 10.9, 5, (.02, .055, .03), (0, .10, 0)); c.k(8.6, L=A); c.k(11.0, L=A)
    c.k(11.45, R=blend(SC, B, .55).move(.14, 0, .12)); c.k(11.95, R=B.move(.06, .02, .08), head=(-6, -16, 2), chest=(-4, -6, 4)); c.k(12.5, R=B.move(.02, 0, .02), head=(-8, -10, 0), hips=(.041, .002, -.010))
    # and back to where he began
    c.k(13.2, hips=(.010, .002, -.034), pelvis=(3, 0, 0), chest=(7, 0, 0), head=(7, -2, 0)); c.step(13.2, 'R', c.sp, 0, 13, lift=.024); c.weight(13.9, -1); c.step(13.55, 'L', .112, .046, 26, lift=.030); c.k(13.5, R=blend(B, HR, .5).move(.10, 0, .04)); c.k(14.0, R=HR, L=A.move(.10, .03, .10)); c.k(14.6, head=(1, -4, -7), L=A.move(.02, 0, .05))
    return c


def lumi_idle():
    c = Play('lumi', 368 / 24, breath=3.07); CL, CR = L('lumi', 'Clasp'), Rh('lumi', 'Clasp'); BL, BR = L('lumi', 'Behind'), Rh('lumi', 'Behind'); RL, RR = c.rest['L'], c.rest['R']
    # hands held behind her, one toe set back, she sways to a tune of her own
    c.stand(r=(.030, -.050, 14)); c.k(0, footR=(-.030, -.050, 0, 30, -14)); c.at['R'] = (-.030, -.050, 0., 30., -14.)
    c.weight(0, 1, much=.9); c.k(0, L=BL, R=BR, head=(0, 4, 9))
    c.k(1.25, hips=(.020, .006, -.006), pelvis=(-1, 0, -2), chest=(-3, 0, 1), head=(-4, -2, 0)); c.k(2.3, hips=(.040, .002, -.013), pelvis=(0, -6, -6.4), chest=(0, 7, 5), head=(1, 10, 11)); c.k(3.4, hips=(.022, .006, -.006), pelvis=(-1, 2, -2), chest=(-3, -2, 0), head=(-5, -8, -3)); c.k(4.2, hips=(.036, .004, -.012), pelvis=(0, 6, -6), chest=(-2, -6, 4), head=(-6, -14, 6)); c.still(0, 5.0, 'L', 'R')
    # down on both feet; she looks up to the stars that are not out yet
    c.k(5.1, footR=(-.030, -.050, 0, 30, -14)); c.k(5.25, footR=(-.036, -.034, .022, 24, -8)); c.k(5.5, footR=(-.050, -.002, .003, -6, -5)); c.k(5.62, footR=(-.050, 0, 0, 0, -5)); c.at['R'] = (-.050, 0., 0., 0., -5.)
    c.k(5.2, hips=(.012, .004, -.028), pelvis=(2, 0, 0), chest=(5, 0, 0), head=(6, -2, 2)); c.k(5.9, hips=(-.004, .008, .004), pelvis=(-2, 0, 1), chest=(-7, 2, -1), head=(-15, 6, -3)); c.k(7.4, hips=(-.010, .010, .006), pelvis=(-2, 2, 2), chest=(-9, 6, -2), head=(-21, 16, -7)); c.k(8.6, head=(-19, -8, 6), chest=(-8, -4, 1), hips=(.006, .009, .005))
    c.k(5.55, L=blend(BL, CL, .5).move(.34, 0, .1), R=blend(BR, CR, .5).move(.34, 0, .1)); c.k(6.2, L=CL, R=CR); c.k(8.7, L=CL, R=CR)
    # she remembers herself, sets her glasses right and smooths her skirt
    G = Rh('lumi', 'Cheek'); c.k(9.2, hips=(-.016, 0, -.026), pelvis=(2, 0, 2), chest=(5, 0, 0), head=(9, 0, -2)); c.weight(9.7, -1, much=.8); c.step(9.25, 'L', .058, .040, 12, lift=.024); c.k(9.3, R=blend(CR, G, .6).move(.10, 0, .06), L=blend(CL, RL, .5)); c.k(9.75, R=G, L=RL, head=(7, -3, -8)); c.k(10.5, R=G, head=(4, 0, -8)); c.beat('R', 9.8, 10.5, 1.5, (0, .03, 0), (0, .06, .05))
    c.k(11.0, R=RR.move(.10, .03, .06), head=(5, 8, -6)); c.k(11.5, R=RR); c.k(11.9, L=RL, R=RR, hips=(-.036, .002, -.012), chest=(-1, 4, -4), head=(-2, 14, -5))
    c.k(12.5, hips=(-.012, 0, -.028), pelvis=(2, 0, 0), chest=(5, 2, 0), head=(6, 6, 0)); c.step(12.55, 'L', .050, 0, 5, lift=.022); c.k(12.9, L=blend(RL, BL, .5).move(.30, .02, 0), R=blend(RR, BR, .5).move(.30, .02, 0)); c.k(13.5, L=BL, R=BR); c.weight(13.4, 1, much=.9); c.k(13.5, head=(1, 2, 9))
    c.k(13.1, footR=(-.050, 0, 0, 0, -5)); c.k(13.28, footR=(-.044, -.016, .024, 26, -8)); c.k(13.55, footR=(-.032, -.046, .004, 34, -13)); c.k(13.7, footR=(-.030, -.050, 0, 30, -14)); c.at['R'] = (-.030, -.050, 0., 30., -14.)
    return c


def granny_idle():
    c = Play('granny', 368 / 24, breath=3.6, life=.9); RL, RR = c.rest['L'], c.rest['R']; HR = Rh('granny', 'Hips'); CH = Rh('granny', 'Cheek')
    # hands folded over the apron, rocking from foot to foot as if a grandchild were on her arm
    c.weight(0, 1, much=.72); c.k(0, head=(4, 4, 7)); c.weight(1.7, -1, much=.72); c.k(1.75, head=(4, -4, -7)); c.weight(3.4, 1, much=.72); c.k(3.45, head=(3, 6, 7)); c.weight(5.0, -1, much=.66); c.k(5.0, head=(2, -8, -5)); c.still(0, 5.6, 'L', 'R')
    c.heels(0, 0, 9); c.heels(.85, 0, 0); c.heels(1.7, 9, 0); c.heels(2.55, 0, 0); c.heels(3.4, 0, 9); c.heels(4.2, 0, 0); c.heels(5.0, 8, 0); c.heels(5.7, 0, 0)
    # the back: a fist to it, she straightens up, two pats, a long breath out
    c.k(5.9, hips=(-.010, -.004, -.024), pelvis=(4, 0, 0), chest=(9, -2, 0), head=(9, -4, 0), R=blend(RR, HR, .5).move(.22, -.04, 0)); c.k(6.5, R=HR, chest=(3, -4, -3), head=(2, -8, -4)); c.k(7.1, hips=(-.004, .016, -.008), pelvis=(-6, 0, 1), chest=(-9, -5, -3), head=(-12, -8, -5), L=RL.move(.02, -.10, .04)); c.k(8.3, hips=(-.004, .018, -.008), pelvis=(-7, 0, 1), chest=(-10, -4, -2), head=(-14, -4, -2)); c.beat('R', 7.0, 8.4, 3, (.07, 0, -.06))
    c.k(9.0, hips=(0, 0, -.018), pelvis=(1, 0, 0), chest=(3, 0, 0), head=(5, 0, 0), L=RL); c.k(8.6, R=HR); c.k(9.15, R=blend(HR, RR, .5).move(.20, 0, .10)); c.k(9.75, R=RR); c.k(12.2, L=RL, R=RR)
    # she looks round for whoever is coming, and nods to them
    c.k(9.9, head=(0, 6, 0)); c.k(10.5, head=(-4, 30, 5), chest=(0, 6, 0)); c.k(10.9, chest=(-1, 13, -2), pelvis=(0, 4, 0), hips=(-.012, .004, -.010)); c.k(11.5, head=(-3, 32, 7)); c.k(11.85, head=(11, 30, 7), chest=(3, 12, -2)); c.k(12.25, head=(-1, 28, 7)); c.k(12.6, head=(9, 24, 6)); c.k(13.2, head=(2, 6, 3), chest=(1, 2, 0), pelvis=(0, 0, 0), hips=(0, 0, -.016))
    c.step(13.2, 'R', c.sp, .004, 11, dur=.44, lift=.016, roll=10); c.at['R'] = (-c.sp, 0., 0., 0., -c.toe); c.k(14.0, footR=c.at['R']); c.k(14.0, hips=(.020, 0, -.013), pelvis=(0, 3, -4), chest=(0, -2, 2.4), head=(4, 0, 4))
    return c


# ---- small habits: one-shot, they begin and end near the standing pose --------------------------------------------------------------------------
UP = Hold((.66, .74, -.06), (.42, 1, -.10), (.55, .1, .9), (.7, -.7, -.5), .62, 17)            # both arms up and out: his arms are short and the cap is wide, straight up they would hide behind it


def hero_stretch():
    c = Play('hero', 4.4, loop=False); A, B = c.rest['L'], c.rest['R']
    c.k(.35, hips=(0, .004, -.040), pelvis=(6, 0, 0), chest=(12, 0, 0), head=(12, 0, 0), L=A.move(.10, .06, .22), R=B.move(.10, .06, .22)); c.heels(.55, 0, 0)
    c.k(1.15, hips=(0, .016, .036), pelvis=(-4, 0, 2), chest=(-10, 0, 5), head=(-16, 0, 6), L=UP, R=UP); c.heels(1.05, 27, 27)
    c.k(1.75, hips=(.008, .018, .040), pelvis=(-5, 0, -3), chest=(-12, 0, -8), head=(-18, 0, -8), L=UP.move(-.10, .12, 0), R=UP.move(.08, -.12, 0)); c.k(2.2, hips=(-.006, .018, .040), chest=(-12, 0, 7), head=(-18, 0, 7), pelvis=(-5, 0, 3), L=UP.move(.08, -.12, 0), R=UP.move(-.10, .12, 0)); c.heels(2.25, 28, 28)
    c.k(2.7, hips=(0, 0, -.046), pelvis=(6, 0, 0), chest=(14, 0, 0), head=(14, 0, 0), L=A.move(.22, .10, -.10), R=B.move(.22, .10, -.10)); c.heels(2.62, 0, 0)
    c.k(3.05, L=A.move(.04, .02, -.26), R=B.move(.04, .02, -.26), hips=(0, 0, -.020), chest=(3, 4, 0), head=(2, 6, 0), pelvis=(1, 0, 0)); c.k(3.45, L=A.move(.05, .02, .16), R=B.move(.05, .02, .16), chest=(-3, -3, 0), head=(-4, -2, 3), hips=(0, 0, -.004)); c.k(4.1, L=A, R=B, chest=(0, 0, 0), head=(0, 0, 0), pelvis=(0, 0, 0), hips=(0, 0, -.004))
    return c

def hero_far():
    """A hand over the eyes: what is that over there?"""
    c = Play('hero', 4.6, loop=False); A, B = c.rest['L'], c.rest['R']; W = Hold((.34, .52, .60), (-1, .10, .12), (-.10, -1, -.05), (1, -.30, -.10), .12, 11)
    c.k(.35, hips=(-.012, 0, -.024), chest=(5, 4, 0), head=(4, 10, 0)); c.step(.35, 'L', .078, .070, 12, lift=.030); c.k(.55, R=B.move(.16, .30, .30)); c.k(.95, R=W, hips=(.020, .036, -.022), pelvis=(5, -6, -3), chest=(8, -10, 2), head=(-6, 24, -2))
    c.k(1.5, head=(-5, 34, -3), chest=(8, -4, 2)); c.k(2.7, head=(-7, -28, 4), chest=(8, -26, 4), pelvis=(5, -12, -3), hips=(.024, .038, -.020)); c.k(1.2, L=A.move(.10, .06, -.16)); c.k(3.1, L=A.move(.10, .06, -.16), R=W, head=(-9, -32, 6))
    c.heels(1.2, 0, 0); c.heels(1.6, 0, 16); c.heels(3.0, 0, 18); c.k(3.4, head=(4, -14, 2), chest=(3, -10, 0), hips=(.004, .012, -.026), pelvis=(2, -4, 0), R=B.move(.20, .20, .24)); c.heels(3.4, 0, 0); c.step(3.42, 'L', c.sp, 0, 9, lift=.024); c.k(3.95, R=B, L=A, hips=(0, 0, -.006), chest=(-2, 0, 0), head=(-3, 2, 2), pelvis=(0, 0, 0)); c.k(4.35, chest=(0, 0, 0), head=(0, 0, 0))
    return c

def hero_toe():
    """Hands behind his back, he draws in the sand with the tip of his boot."""
    c = Play('hero', 5.0, loop=False); A, B = c.rest['L'], c.rest['R']; BL, BR = L('hero', 'Behind'), Rh('hero', 'Behind')
    c.k(.3, hips=(.010, 0, -.022), chest=(4, 0, 0), head=(6, 0, 0), L=blend(A, BL, .4).move(.26, .02, 0), R=blend(B, BR, .4).move(.26, .02, 0)); c.k(.85, L=BL, R=BR); c.weight(.8, 1, much=1.05); c.k(.9, head=(12, -10, 8), chest=(4, -4, 5)); c.k(3.9, L=BL, R=BR)
    s, o = c.sp, 9; toe = lambda t, x, y, p=34: c.k(t, footR=(x, y, .016, p, -14))      # off the ground, or the game would pin it
    c.k(.6, footR=(-s, 0, 0, 0, -o)); c.k(.78, footR=(-.066, .010, .024, 26, -12)); toe(1.05, -.074, .060); toe(1.45, -.118, .044); toe(1.8, -.122, -.004); toe(2.15, -.080, -.018); toe(2.5, -.060, .034); toe(2.9, -.098, .066); toe(3.3, -.108, .030); c.k(3.55, footR=(-.080, .012, .022, 22, -12)); c.k(3.82, footR=(-s, 0, 0, 0, -o))
    c.k(1.6, head=(14, -16, 10), hips=(.044, .002, -.014)); c.k(2.4, head=(13, -8, 6), chest=(5, -2, 4), hips=(.040, .004, -.018)); c.k(3.0, head=(14, -14, 9), chest=(4, -4, 5), hips=(.043, .002, -.014)); c.k(3.6, head=(-6, 6, 4), chest=(-3, 2, 2), hips=(.018, .002, -.018), pelvis=(0, 0, -3)); c.k(4.2, L=blend(BL, A, .6).move(.20, 0, 0), R=blend(BR, B, .6).move(.20, 0, 0), hips=(0, 0, -.006), pelvis=(0, 0, 0), chest=(-2, 0, 0), head=(-4, 4, 4)); c.k(4.7, L=A, R=B, chest=(0, 0, 0), head=(0, 0, 0))
    return c

def ali_brow():
    """The back of his hand over the brow, a look at the sky, and he blows the heat away."""
    c = Play('ali', 4.4, loop=False); A, B = c.rest['L'], c.rest['R']; W = Hold((-.02, .50, .46), (-.92, .30, -.30), (.05, .35, .9), (1, -.10, .15), .35, 12)
    c.k(.35, hips=(.010, 0, -.024), chest=(6, 0, 0), head=(8, 0, 0), R=B.move(.10, .20, .24)); c.weight(.9, 1); c.k(.95, R=W.move(-.12, 0, .02), head=(4, 14, -8), chest=(2, 6, 3)); c.k(1.75, R=W.move(.26, .02, .04), head=(0, -14, 6), chest=(0, -6, 5)); c.k(2.2, R=B.move(.30, .16, .20), head=(-4, -8, 4))
    c.k(2.35, R=B.move(.36, .06, .10)); c.k(2.55, R=B.move(.14, -.02, .20)); c.k(2.9, R=B.move(.05, .01, .04), L=A.move(.03, .02, .05)); c.k(2.75, head=(-17, 8, 0), chest=(-8, 2, 3), hips=(.036, .004, -.008)); c.k(3.3, head=(-15, 6, 0), chest=(-7, 0, 2)); c.k(3.75, hips=(.004, 0, -.022), chest=(6, 0, 0), head=(7, 0, 0), pelvis=(0, 0, 0)); c.k(4.15, hips=(0, 0, -.006), chest=(0, 0, 0), head=(0, 0, 0), L=A, R=B)
    return c

def ali_arm():
    """He takes hold of his shoulder and swings the working arm in a circle."""
    c = Play('ali', 4.8, loop=False); A, B = c.rest['L'], c.rest['R']; onto = Hold((-.42, .02, .44), (-.86, .30, -.18), (.10, -.35, -1), (.60, -.8, .3), .35, 5)
    c.k(.35, hips=(0, 0, -.026), chest=(6, 0, 0), head=(6, 0, 0)); c.k(.75, L=onto, chest=(0, 10, -3), pelvis=(0, 4, 2), hips=(-.018, 0, -.012), head=(2, -14, -6))
    for i, t in enumerate((1.0, 2.15)):
        c.k(t, R=Hold((.50, -.60, .55), (.1, -.7, .7), (-1, 0, 0), (.6, -.5, -.6), .7, 2)); c.k(t + .30, R=Hold((.50, .30, .78), (.1, .6, .8), (-1, 0, 0), (.9, -.5, 0), .7, 10), chest=(-3, 14, -4), hips=(-.016, .002, -.006)); c.k(t + .58, R=Hold((.42, .92, .02), (.1, 1, 0), (-1, 0, .2), (1, 0, -.3), .7, 17), chest=(-8, 2, -5), head=(-6, -12, -6), hips=(-.016, .008, .002)); c.k(t + .88, R=Hold((.62, .02, -.66), (.3, 0, -.9), (-.6, -.6, .3), (.7, -.2, -.8), .7, 5), chest=(1, -14, 0), head=(3, -16, -4), hips=(-.020, 0, -.018))
    c.k(3.4, R=B.move(.10, .03, .18), chest=(4, 4, 0), hips=(-.006, 0, -.022), head=(4, -4, 0), pelvis=(0, 0, 0)); c.k(3.2, L=onto); c.k(3.75, L=blend(onto, A, .6).move(.20, 0, .06)); c.k(4.1, L=A, R=B, chest=(-3, 0, 0), head=(-4, 4, 0), hips=(0, 0, -.004)); c.k(4.5, chest=(0, 0, 0), head=(0, 0, 0))
    return c

def ali_happy():
    """Down, up with a fist in the air, and he lands broad."""
    c = Play('ali', 2.9, loop=False); A, B = c.rest['L'], c.rest['R']; F = Hold((.30, .94, .20), (.02, 1, .05), (-1, 0, .2), (1, -.1, -.3), .95, 16); s, o = c.sp, 13
    c.k(.34, hips=(0, .004, -.085), pelvis=(9, 0, 0), chest=(16, -8, 0), head=(6, 0, 0), L=A.move(.12, .16, -.36), R=B.move(.12, .20, -.36)); c.heels(.42, 0, 0)
    c.k(.72, hips=(0, .012, .105), pelvis=(-4, 0, 0), chest=(-8, 14, -4), head=(-12, 0, 4), R=F, L=Hold((.62, -.30, .30), (.3, .1, .9), (-.4, 1, 0), (.6, -.8, -.4), .9, 6))
    for me, sg in (('L', 1), ('R', -1)): c.k(.54, **{'foot' + me: (sg * s, 0, .004, 34, sg * o)}); c.k(.74, **{'foot' + me: (sg * (s + .012), -.03, .090, 44, sg * o)}); c.k(.96, **{'foot' + me: (sg * (s + .016), 0, .003, 8, sg * o)}); c.k(1.04, **{'foot' + me: (sg * (s + .016), 0, 0, 0, sg * o)}); c.k(2.0, **{'foot' + me: (sg * (s + .016), 0, 0, 0, sg * o)})
    c.k(1.12, hips=(0, .004, -.070), pelvis=(7, 0, 0), chest=(12, 6, 0), head=(4, 0, 0), R=F.move(.06, -.28, .20)); c.k(1.5, hips=(0, .004, -.008), pelvis=(0, 0, 0), chest=(-4, 4, 0), head=(-6, 0, 4), R=Hold((.50, .10, .60), (-.12, 1, .02), (-.55, 0, -.85), (.7, -1, -.05), .95, 6), L=A.move(.10, .04, .12)); c.k(1.75, R=Hold((.50, .02, .50), (-.12, 1, .02), (-.55, 0, -.85), (.7, -1, -.05), .95, 3), chest=(2, 2, 0)); c.k(2.45, R=B, L=A, chest=(0, 0, 0), head=(0, 0, 0), hips=(0, 0, -.006)); return c

def lumi_sea():
    """Up on her toes, a hand over the glasses: far out, was that a light?"""
    c = Play('lumi', 4.8, loop=False); RL, RR = c.rest['L'], c.rest['R']; W = Hold((.30, .42, .66), (-1, .14, .10), (-.05, -1, -.05), (1, -.35, -.05), .10, 9)
    c.k(.35, hips=(0, 0, -.022), chest=(5, 0, 0), head=(5, 0, 0)); c.k(.55, R=RR.move(.14, .24, .24)); c.k(1.0, R=W, L=RL.move(.12, .04, -.10), hips=(.006, .022, .022), pelvis=(-1, 0, 0), chest=(2, -8, 0), head=(-5, 12, 2)); c.heels(.95, 24, 24)
    c.k(1.7, head=(-6, 26, 3), chest=(2, 6, 0)); c.k(2.8, head=(-7, -26, 6), chest=(2, -18, 2), hips=(-.004, .024, .024)); c.heels(3.0, 26, 26); c.k(3.05, R=W, L=RL.move(.12, .04, -.10)); c.k(3.5, hips=(0, 0, -.026), chest=(6, 0, 0), head=(8, -4, 0), R=RR.move(.18, .16, .16), L=RL); c.heels(3.35, 0, 0); c.k(4.0, R=RR, L=RL, hips=(0, 0, -.004), chest=(-2, 0, 0), head=(-3, 4, 5)); c.k(4.5, chest=(0, 0, 0), head=(0, 0, 0)); return c

def lumi_skirt():
    """She takes the skirt with both hands and lets it swing left and right."""
    c = Play('lumi', 4.6, loop=False); RL, RR = c.rest['L'], c.rest['R']; K = Hold((.52, -.72, .16), (.10, -1, .22), (-.86, .10, -.45), (.7, -.2, -.8), .72, 2)
    c.k(.35, hips=(0, 0, -.018), chest=(5, 0, 0), head=(9, 0, 0)); c.k(.7, L=K, R=K)
    for t, d in ((1.15, 1), (1.75, -1), (2.35, 1), (2.95, -1)): c.k(t, pelvis=(0, 17 * d, -3 * d), chest=(-1, 24 * d, -3 * d), head=(2, 8 * d, 6 * d), hips=(.012 * d, 0, -.006), L=K.move(.05, .05, .06 * d), R=K.move(.05, .05, -.06 * d)); c.k(t - .30, hips=(0, 0, -.020))
    c.heels(1.15, 0, 14); c.heels(1.45, 0, 0); c.heels(1.75, 14, 0); c.heels(2.05, 0, 0); c.heels(2.35, 0, 14); c.heels(2.65, 0, 0); c.heels(2.95, 14, 0); c.heels(3.3, 0, 0)
    c.k(3.5, pelvis=(0, 0, 0), chest=(6, 0, 0), head=(8, 0, 3), hips=(0, 0, -.022), L=K, R=K); c.k(4.05, L=RL, R=RR, chest=(-1, 0, 0), head=(-2, 0, 4), hips=(0, 0, -.004)); c.k(4.4, chest=(0, 0, 0), head=(0, 0, 0)); return c

def lumi_happy():
    """Two small hops with her hands together under the chin."""
    c = Play('lumi', 3.0, loop=False); RL, RR = c.rest['L'], c.rest['R']; CL, CR = L('lumi', 'Clasp').move(0, .10, .04), Rh('lumi', 'Clasp').move(0, .10, .04); s, o = c.sp, 5
    c.k(.30, hips=(0, 0, -.050), pelvis=(6, 0, 0), chest=(12, 0, 0), head=(8, 0, 0), L=blend(RL, CL, .6).move(.12, 0, .05), R=blend(RR, CR, .6).move(.12, 0, .05)); c.k(.6, L=CL, R=CR); c.k(2.1, L=CL, R=CR)
    for t, h, d in ((.62, .070, 1), (1.12, .056, -1)):
        c.k(t, hips=(0, .008, h), pelvis=(-2, 0, 0), chest=(-6, 0, 5 * d), head=(-9, 0, 8 * d)); c.k(t + .26, hips=(0, 0, -.040), pelvis=(5, 0, 0), chest=(8, 0, 0), head=(4, 0, 0))
        for me, sg in (('L', 1), ('R', -1)): c.k(t - .16, **{'foot' + me: (sg * s, 0, .003, 34, sg * o)}); c.k(t, **{'foot' + me: (sg * s, -.03, h * .85, 46, sg * o)}); c.k(t + .17, **{'foot' + me: (sg * s, 0, .003, 10, sg * o)}); c.k(t + .24, **{'foot' + me: (sg * s, 0, 0, 0, sg * o)})
    c.k(1.7, hips=(.022, 0, -.008), pelvis=(0, 0, -4), chest=(-2, 0, 5), head=(-2, 0, 11)); c.k(2.6, L=RL, R=RR, hips=(0, 0, -.004), pelvis=(0, 0, 0), chest=(0, 0, 0), head=(0, 0, 3)); return c

def granny_apron():
    """Two claps, the flour flies, and the apron is smoothed down."""
    c = Play('granny', 4.8, loop=False); RL, RR = c.rest['L'], c.rest['R']; P = Hold((-.02, -.10, .80), (-.10, .55, .85), (-1, 0, .05), (.8, -.7, -.2), .06, 3); O = P.move(.26, .05, -.02)
    c.k(.35, hips=(0, 0, -.018), chest=(4, 0, 0), head=(6, 0, 0)); c.k(.6, L=O, R=O, chest=(-3, 0, 0), head=(4, 4, 0)); c.k(.82, L=P, R=P, chest=(3, 0, 0)); c.k(1.08, L=O, R=O, chest=(-2, 0, 0)); c.k(1.30, L=P, R=P, chest=(4, 0, 0), head=(8, 0, 0)); c.k(1.6, L=O.move(.06, 0, 0), R=O.move(.06, 0, 0), chest=(-3, 0, 0), head=(-4, 0, 5))
    S = Hold((.20, -.42, .62), (-.05, -1, .22), (-.10, -.12, -1), (.9, -.4, -.5), .08, 0); E = Hold((.26, -.82, .46), (-.02, -1, .16), (-.12, -.06, -1), (.8, -.3, -.7), .08, -2)
    c.k(2.0, L=S, R=S, chest=(4, 0, 0), head=(10, 0, 0)); c.k(2.55, L=E, R=E, chest=(11, 0, 0), pelvis=(4, 0, 0), hips=(0, -.006, -.026), head=(13, 0, 0)); c.k(2.95, L=S, R=S, chest=(5, 0, 0), hips=(0, 0, -.014), pelvis=(1, 0, 0)); c.k(3.4, L=E.move(.06, 0, 0), R=E.move(.06, 0, 0), chest=(11, 0, 0), pelvis=(4, 0, 0), hips=(0, -.006, -.026), head=(12, 0, 0))
    c.k(4.1, L=RL, R=RR, chest=(-3, 0, 0), pelvis=(0, 0, 0), hips=(0, 0, -.004), head=(-3, 6, 6)); c.k(4.6, chest=(0, 0, 0), head=(0, 0, 0)); return c

def granny_sun():
    """A hand over the eyes, she leans out to see who comes up the path, and is glad."""
    c = Play('granny', 4.6, loop=False, life=.9); RL, RR = c.rest['L'], c.rest['R']; W = Hold((.30, .40, .74), (-1, .10, .10), (-.05, -1, -.05), (1, -.4, -.05), .12, 9)
    c.k(.4, hips=(0, 0, -.018), chest=(5, 0, 0), head=(4, 0, 0)); c.k(.6, R=RR.move(.16, .18, .06)); c.k(1.1, R=W, hips=(.018, .014, -.010), pelvis=(3, -4, -3), chest=(8, -8, 3), head=(-4, 16, 0)); c.k(1.8, head=(-4, 26, -2), chest=(8, 2, 2)); c.k(2.6, head=(-5, -14, 5), chest=(8, -12, 3), hips=(.022, .016, -.010)); c.k(2.75, R=W); c.k(3.0, head=(8, -12, 6), chest=(8, -10, 3)); c.k(3.3, head=(-2, -10, 7)); c.k(3.35, R=RR.move(.18, .14, .06)); c.k(3.9, R=RR, L=RL, hips=(0, 0, -.005), pelvis=(0, 0, 0), chest=(0, 0, 0), head=(2, 0, 6)); c.k(4.4, head=(0, 0, 0)); return c

def granny_happy():
    """She opens her arms, claps her hands together and rocks with laughter."""
    c = Play('granny', 3.2, loop=False, life=.9); RL, RR = c.rest['L'], c.rest['R']; WL, WR = L('granny', 'Welcome'), Rh('granny', 'Welcome'); CL, CR = L('granny', 'Clasp').move(0, .06, .02), Rh('granny', 'Clasp').move(0, .06, .02)
    c.k(.28, hips=(0, 0, -.024), chest=(7, 0, 0), head=(6, 0, 0)); c.k(.62, L=WL.move(.05, .12, 0), R=WR.move(.05, .12, 0), chest=(-8, 0, 0), pelvis=(-3, 0, 0), head=(-10, 0, 4), hips=(0, .010, .004)); c.heels(.60, 10, 10); c.heels(.95, 0, 0); c.k(1.05, L=CL, R=CR, chest=(6, 0, 0), pelvis=(2, 0, 0), head=(6, 0, -4), hips=(0, 0, -.022))
    for t, d in ((1.35, 1), (1.65, -1), (1.95, 1), (2.25, -1)): c.k(t, hips=(.016 * d, 0, -.012), pelvis=(0, 0, -3 * d), chest=(-1 + 3 * (d > 0), 0, 4 * d), head=(2, 0, 7 * d)); c.k(t - .15, hips=(.0, 0, -.020))
    c.k(2.3, L=CL, R=CR); c.k(2.85, L=RL, R=RR, hips=(0, 0, -.005), pelvis=(0, 0, 0), chest=(0, 0, 0), head=(0, 0, 4)); return c


# ---- how somebody stands while words go to and fro: turned to the other one, never quite still. The gesture layer adds the hands. ---------------
def talking(who, eager=1., bow=0.):
    def make():
        c = Play(who, 9.6, breath=3.2); e = eager; w = c.weight; sp, o = c.sp, c.toe
        c.stand(r=(sp + .014, .030, o + 6)); w(0, 1, much=.8 * e); c.k(0, head=(2 + bow, 0, 5 * e)); c.k(0, L=c.rest['L'], R=c.rest['R'])
        c.k(.9, hips=(.030 * e, .010, -.012), chest=(5 + bow, -4, 4 * e), head=(3, 2, 6 * e)); c.k(1.5, head=(10, 2, 5 * e)); c.k(1.9, head=(1, 0, 4 * e), chest=(1 + bow, -2, 4 * e)); c.k(2.7, hips=(.028 * e, -.004, -.010), chest=(-3 + bow, 2, 3 * e), head=(-3, 3, 7 * e))
        c.k(3.5, hips=(.004, 0, -.024), pelvis=(2, 0, 0), chest=(4 + bow, 0, 0), head=(4, 0, 0)); w(4.1, -1, much=.8 * e); c.step(3.62, 'R', sp, 0, o, lift=.018); c.step(4.05, 'L', sp + .012, .026, o + 5, lift=.020); c.k(4.3, head=(1, 0, -6 * e))
        c.k(5.2, hips=(-.030 * e, .012, -.014), chest=(6 + bow, 5, -4 * e), head=(4, -2, -8 * e)); c.k(5.8, head=(11, -2, -6 * e)); c.k(6.15, head=(3, -2, -6 * e)); c.k(6.5, head=(9, -2, -5 * e)); c.k(6.9, head=(0, 0, -5 * e), chest=(0 + bow, 2, -4 * e)); c.k(7.6, hips=(-.028 * e, -.002, -.010), chest=(-3 + bow, -2, -3 * e), head=(-3, -3, -7 * e))
        c.k(8.35, hips=(-.004, 0, -.024), pelvis=(2, 0, 0), chest=(4 + bow, 0, 0), head=(4, 0, 0)); c.step(8.4, 'L', sp, 0, o, lift=.018); c.step(8.85, 'R', sp + .014, .030, o + 6, lift=.020); w(9.0, 1, much=.8 * e); return c
    return make


def calm(who, k=.34):
    """What the blend tree falls back to when somebody stops: neutral, only the weight wanders and the chest breathes. After a second `alive` takes over."""
    def make():
        c = Play(who, 368 / 24, breath=3.07); c.weight(0, k); c.k(0, head=(0, 0, 3 * k)); c.weight(5.1, -k); c.k(5.2, head=(1, 0, -3 * k)); c.weight(10.2, k * .8); c.k(10.3, head=(-1, 0, 3 * k)); return c
    return make


CLIPS = {('hero', 'idle'): calm('hero'), ('ali', 'idle'): calm('ali'), ('lumi', 'idle'): calm('lumi', .30), ('granny', 'idle'): calm('granny', .30),
         ('hero', 'alive'): hero_idle, ('hero', 'habit_stretch'): hero_stretch, ('hero', 'habit_far'): hero_far, ('hero', 'habit_toe'): hero_toe, ('hero', 'talk'): talking('hero'),
         ('ali', 'alive'): ali_idle, ('ali', 'habit_brow'): ali_brow, ('ali', 'habit_arm'): ali_arm, ('ali', 'happy'): ali_happy, ('ali', 'talk'): talking('ali', 1.15),
         ('lumi', 'alive'): lumi_idle, ('lumi', 'habit_sea'): lumi_sea, ('lumi', 'habit_skirt'): lumi_skirt, ('lumi', 'happy'): lumi_happy, ('lumi', 'talk'): talking('lumi', .8, 1),
         ('granny', 'alive'): granny_idle, ('granny', 'habit_apron'): granny_apron, ('granny', 'habit_sun'): granny_sun, ('granny', 'happy'): granny_happy, ('granny', 'talk'): talking('granny', .75, 2)}
LOOPS = ('idle', 'alive', 'talk')
