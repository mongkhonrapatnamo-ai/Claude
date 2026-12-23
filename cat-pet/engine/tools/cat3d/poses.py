"""All 18 poses as moving pictures: name → frames, times and how the loop runs. Everything is worked out from the cat's own sizes,
so a cat with longer legs or a slimmer body stands, sits and walks by the same rules."""
import math
import numpy as np
from shape import V, A
from rig import Pose, mix

TAU = 2 * math.pi
sin, cos = (lambda t: math.sin(TAU * t)), (lambda t: math.cos(TAU * t))
def ease(t): t = min(1, max(0, t)); return t * t * (3 - 2 * t)
def keys(t, *kv):
    """A value that eases through (time, value) pairs."""
    for (a, x), (b, y) in zip(kv, kv[1:]):
        if t <= b: return x + (y - x) * ease((t - a) / max(1e-9, b - a)) if t > a else x
    return kv[-1][1]

FACE = -30                       # how far the head turns to the viewer, on top of the body


# ---------------------------------------------------------------- the main postures

def stand(s):
    p = Pose(s); p.yaw = -20; p.head_r = (0, FACE, 0); p.neck_r = (0, FACE * .4, 0)
    p.tail_curve(s.tail_up, (0, -8)); return p

def sit(s):
    p = Pose(s); k = s.sit; p.yaw = -30; p.hips_r = (k['hips'], 0, 0); p.spine_r = (k['spine'], 0, 0); p.chest_r = (k['chest'], 0, 0); p.neck_r = (k['neck'], FACE * .3, 0)
    p.hips = V(k['x'], 0, k['z'] - s.hips[2]); p.head = V(*k['head']); p.head_r = (0, FACE + 6, 0)
    for n, sy in (('L', 1), ('R', -1)):
        p.foot('f' + n, at=(k['fx'], sy * s.fpaw[1] * k['fw'], s.fpaw[2])); p.foot('h' + n, at=(k['hx'], sy * k['hw'], s.hpaw[2]), r=(0, sy * k['hyaw'], 0))
    p.tail_curve(k['tail_el'], k['tail_az']); return p

def loaf(s):
    p = Pose(s); k = s.loaf; p.yaw = -24; p.hips = V(k['x'], 0, k['z'] - s.hips[2]); p.hips_r = (k['hips'], 0, 0); p.spine_r = (k['spine'], 0, 0); p.chest_r = (k['chest'], 0, 0); p.neck_r = (k['neck'], FACE * .3, 0)
    p.head = V(*k['head']); p.head_r = (k['nod'], FACE + 2, 0); p.fat = p.fat_hips = k['fat']
    for n, sy in (('L', 1), ('R', -1)):
        p.foot('f' + n, at=(k['fx'], sy * k['fy'], s.fpaw[2] * .9), size=k['fsize']); p.feet['f' + n]['bend'] = (-.5, 0, 1); p.foot('h' + n, at=(k['hx'], sy * k['hy'], s.hpaw[2] * .9), size=k['hsize'])
    p.tail_curve(k['tail_el'], k['tail_az']); return p

def curl(s):
    """Asleep: a loaf with the head on the paws and the tail round to the nose."""
    p = loaf(s); k = s.curl; p.yaw = -22; p.head = V(*k['head']); p.head_r = (k['nod'], FACE + 2, k['tilt']); p.neck_r = (k['neck'], FACE * .3, 0); p.chest_r = (k['chest'], 0, 0); p.spine_r = (k['chest'] * .5, 0, 0)
    p.lid = 'sleep'; p.ears = dict(L=(10, 6), R=(10, 6)); p.tail_curve(k['tail_el'], k['tail_az'])
    for n, sy in (('L', 1), ('R', -1)): p.foot('f' + n, at=(k['fx'], sy * k['fy'], s.fpaw[2]), size=1.)
    return p

def low(s):
    """Ready to pounce: chest near the floor, hips a little higher, paws forward."""
    p = stand(s); k = s.low; p.hips = V(k['x'], 0, k['hips'] - s.hips[2]); p.hips_r = (k['tip'], 0, 0); p.spine_r = (k['tip'], 0, 0); p.chest_r = (k['tip'] * .6, 0, 0); p.neck_r = (k['neck'], FACE * .3, 0)
    p.head = V(*k['head']); p.head_r = (2, FACE, 0); p.ears = dict(L=(8, 0), R=(8, 0)); p.wide = 1.05
    for n, sy in (('L', 1), ('R', -1)): p.foot('f' + n, by=(k['fx'], 0, 0)); p.foot('h' + n, by=(k['hx'], sy * .05, 0))
    p.tail_curve((4, -6, 0, 10, 26), (0, -4, -8, -10, -10)); return p

def hang(s):
    """Held up by the scruff: everything dangles."""
    p = Pose(s); k = s.hang; p.yaw = -34; p.hips = V(k['x'], 0, k['z'] - s.hips[2]); p.hips_r = (82, 0, 0); p.spine_r = (82, 0, 0); p.chest_r = (72, 0, 0); p.neck_r = (30, FACE * .2, 0); p.head = V(*k['head']); p.head_r = (4, FACE + 10, 0)
    for n, sy in (('L', 1), ('R', -1)):
        p.foot('f' + n, at=(k['fx'], sy * s.fpaw[1] * .92, k['fz']), r=(-52, 0, 0)); p.foot('h' + n, at=(k['hx'], sy * s.hpaw[1] * .9, k['hz']), r=(-58, sy * 6, 0))
        p.feet['h' + n]['bend'] = (1, 0, .4); p.feet['f' + n]['bend'] = (-.3, 0, -1)
    p.ears = dict(L=(16, 14), R=(16, 14)); p.tail_curve((-62, -74, -40, 10, 52), (0, 0, 0, 0, 0)); return p


# ---------------------------------------------------------------- moving pictures

def sway(p, t, a, lag=.30, up=0., grow=1.3):
    """The tail follows itself: the tip is later and swings wider than the base."""
    n = len(p.tail); p.tail = [(e + up * sin(t - lag * u) * u, z + a * sin(t - lag * u) * u ** grow) for (e, z), u in zip(p.tail, np.linspace(1 / n, 1, n))]; return p

def breathe(p, t, k=1.):
    b = .5 - .5 * cos(t); p.fat += .012 * k * b; p.head = p.head + V(0, 0, .024 * k * b); return p

def blink(p, i, at):
    if i == at: p.lid = 'sleep'
    return p

def f_idle(s, i, n):
    t = i / n; p = breathe(stand(s), t); p.head_r = (1.2 * sin(t), FACE + 2.5 * sin(t + .1), 1.2 * sin(t + .3)); sway(p, t, 13, up=5)
    if i in (4, 5): p.ears['R'] = ((16, 6), (6, 2))[i - 4]
    return blink(p, i, 10)

DUTY = .65
def heel(a): return .26 * math.sin(math.radians(max(0, -a)))       # a paw that tips forward rolls over its toes instead of going into the floor
def step_path(u, reach, lift):
    """A paw through one loop: on the floor it goes back at an even speed, then swings forward low. → (x, z, toe pitch)."""
    if u < DUTY: k = u / DUTY; return reach - 2 * reach * k, 0., -26 * max(0, (k - .78) / .22) ** 1.5
    k = (u - DUTY) / (1 - DUTY); e = k * k * (3 - 2 * k); return -reach + 2 * reach * e, lift * math.sin(math.pi * k) ** .85, -26 * (1 - k) ** 1.5 * (1 - k * .3) + 13 * math.sin(math.pi * k) * k

def f_walk(s, i, n):
    t = i / n; k = s.walk; p = stand(s); p.yaw = -16; r = math.radians(-p.yaw); fw = V(math.cos(r), math.sin(r), 0)          # paws go straight across the picture
    for leg, off in (('hR', 0), ('fR', .25), ('hL', .5), ('fL', .75)):
        x, z, a = step_path((t - off) % 1, k['reach'], k['lift']); sy = -1 if leg[1] == 'R' else 1
        p.foot(leg, by=fw * x + V(k['shift'] if leg[0] == 'f' else -k['shift'] * .5, -sy * k['narrow'], z + heel(a) * .8), r=(a, 0, 0))
    b = cos(2 * (t + .06)); p.hips = V(0, 0, -.03 + .016 * b); p.hips_r = (0, 2.2 * sin(t + .1), 2.4 * sin(t + .15)); p.chest_r = (.6 * b, -2 * sin(t + .35), -1.8 * sin(t + .4)); p.spine_r = (0, 0, .5 * sin(t))
    p.head = V(.03, 0, -.02 - .016 * b); p.head_r = (0, FACE + 4, 0); p.neck_r = (0, FACE * .3, 0)
    p.tail_curve(s.tail_up, (0, -4)); return sway(p, t, 12, .25, 4)

RUN_DUTY = .30
def f_run(s, i, n):
    t = i / n; k = s.run; p = stand(s); p.yaw = -14; r = math.radians(-p.yaw); fw = V(math.cos(r), math.sin(r), 0)
    def path(u, d, a, b, lift):
        if u < d: q = u / d; return a + (b - a) * q, 0, -30 * max(0, (q - .6) / .4)
        q = (u - d) / (1 - d); e = q * q * (3 - 2 * q); return b + (a - b) * e, lift * math.sin(math.pi * q) ** .8, -42 * (1 - q) ** 1.2 + 16 * q * math.sin(math.pi * q)
    for leg, off in (('hR', .00), ('hL', .07), ('fL', .44), ('fR', .52)):
        fr = leg[0] == 'f'; x, z, a = path((t - off) % 1, RUN_DUTY, *(k['front'] if fr else k['hind'])); p.foot(leg, by=fw * x + V(0, (.06 if leg[1] == 'R' else -.06), z + heel(a) * (1 if z == 0 else .4)), r=(a, 0, 0))
    g = cos(t + .02)                         # +1 gathered under the body, -1 stretched out
    p.hips = V(.10 * g, 0, .07 + .07 * cos(2 * (t - .39))); up = 8 * sin(t + .02)
    p.hips_r = (up - 13 * g, 0, 0); p.spine_r = (up, 0, 0); p.chest_r = (up + 11 * g, 0, 0); p.neck_r = (up * .5 - 8, FACE * .3, 0)
    p.head = V(.14 - .05 * g, 0, -.10 - .02 * sin(t)); p.head_r = (-3 + up * .25, FACE + 6, 0); p.ears = dict(L=(26 + 6 * g, 4), R=(26 + 6 * g, 4))
    p.tail_curve((22, 26, 20, 14, 10), (0, 0)); return sway(p, t + .3, 0, .22, 20)

def f_sit(s, i, n):
    t = i / n; p = breathe(sit(s), t); p.head_r = (1.5 * sin(t), FACE + 6 + 2 * sin(t + .2), 2.5 * sin(t + .15)); m = len(p.tail)
    p.tail = [(e + 16 * max(0, sin(t * 2 - .2 * u)) * u ** 3, z + 9 * sin(t - .2 * u) * u ** 2) for (e, z), u in zip(p.tail, np.linspace(1 / m, 1, m))]
    if i in (3, 4): p.ears['R'] = ((15, 5), (5, 2))[i - 3]
    return blink(p, i, 9)

def f_loaf(s, i, n):
    t = i / n; p = breathe(loaf(s), t, 1.4); o = (.78, .74, .68, .55, .30, 0, 0, .35, .60, .74)[i * 10 // n]; p.eye = [o, o]; p.head = p.head + V(0, 0, -.02 * (1 - o)); p.head_r = (p.head_r[0] - 3 * (1 - o), FACE + 2, 1.5 * sin(t))
    if o <= 0: p.lid = 'sleep'
    m = len(p.tail); p.tail = [(e + 9 * max(0, sin(t - .1)) * u ** 4, z) for (e, z), u in zip(p.tail, np.linspace(1 / m, 1, m))]; return p

def f_sleep(s, i, n):
    t = i / n; p = curl(s); b = .5 - .5 * cos(t); p.fat += .030 * b; p.fat_hips += .022 * b; p.head = p.head + V(0, 0, .020 * b); p.head_r = (p.head_r[0] + .8 * b, p.head_r[1], p.head_r[2])
    if i in (6, 7): p.ears['R'] = ((22, 10), (14, 8))[i - 6]
    return p

def f_groom(s, i, n):
    t = i / n; u = 2 * t % 1; p = sit(s); k = s.groom; q = .5 - .5 * cos(u)
    p.chest_r = (p.chest_r[0] - 3, 0, 0); p.head = p.head + V(k['hx'], 0, k['hz'] - .05 + .07 * q); p.head_r = (k['nod'] + 13 * q, FACE + 4, -8 + 3 * q); p.neck_r = (p.neck_r[0] - 12, FACE * .3, 0)
    p.foot('fR', at=V(*k['paw']) + V(0, 0, .03 * sin(u)), r=(62 + 5 * sin(u), 14, 0)); p.feet['fR']['bend'] = (.3, -.6, -1)
    p.lick = (0, .55, 1, 1, .8, .3)[int(u * 6 + 1e-6) % 6]; p.lid = 'happy'; p.ears = dict(L=(6, 4), R=(6, 4)); return sway(p, t, 5)

def f_stretch(s, i, n):
    t = i / (n - 1); a = stand(s); k = s.bow; bow = stand(s); bow.hips = V(k['x'], 0, k['up']); bow.hips_r = (-k['tip'], 0, 0); bow.spine_r = (-k['tip'] - 4, 0, 0); bow.chest_r = (-k['tip'] + 4, 0, 0); bow.neck_r = (-8, FACE * .3, 0)
    bow.head = V(*k['head']); bow.head_r = (10, FACE + 2, 0); bow.ears = dict(L=(20, 6), R=(20, 6)); bow.lid = 'happy'; bow.tail_curve((52, 78, 96, 108, 122), (0, -6))
    pull = sin(t * 2.8 * 10 / TAU)                            # the front paws pull in turn: also used for scratching a post
    for n_, sy in (('L', 1), ('R', -1)): bow.foot('f' + n_, by=(k['fx'] + .13 * pull * sy, sy * .06, max(0, .07 * pull * -sy)), r=(4, 0, 0)); bow.foot('h' + n_, by=(-.04, sy * .05, 0))
    ln = stand(s); ln.hips = V(.36, 0, -.05); ln.hips_r = ln.spine_r = (7, 0, 0); ln.chest_r = (11, 0, 0); ln.head = V(.06, 0, .06); ln.head_r = (16, FACE + 2, 0); ln.lid = 'happy'; ln.ears = dict(L=(12, 4), R=(12, 4))
    ln.tail_curve((-6, 4, 16, 24, 30), (0, -4)); ln.foot('hR', by=(-.42, 0, heel(-34)), r=(-34, 0, 0)); ln.foot('hL', by=(-.20, 0, heel(-16)), r=(-16, 0, 0)); ln.foot('fR', by=(.10, 0, 0)); ln.foot('fL', by=(.22, 0, 0))
    if t < .16: return mix(a, bow, ease(t / .15))
    if t < .52: return bow
    if t < .70: return mix(bow, ln, ease((t - .52) / .18))
    if t < .82: return ln
    p = mix(ln, a, ease((t - .82) / .18)); p.lid = None if t > .88 else 'happy'; return p

def f_yawn(s, i, n):
    t = i / (n - 1); p = sit(s); m = keys(t, (0, 0), (.14, .06), (.42, 1), (.66, 1), (.88, 0), (1, 0)); p.mouth = 1.75 * m; p.jaw = 27 * min(1, m); p.head_r = (13 * m, FACE + 2, 4 * m); p.head = p.head + V(-.04 * m, 0, .05 * m); p.ears = dict(L=(30 * m, 10 * m), R=(30 * m, 10 * m))
    p.fat += .03 * m
    if m > .25: p.lid = 'sleep'
    elif m > .02: p.eye = [.45, .45]
    return p

def f_meow(s, i, n):
    t = i / (n - 1); p = sit(s); m = keys(t, (0, .0), (.28, .85), (.45, .60), (.62, .80), (.92, 0), (1, 0)); p.mouth = 1.15 * m; p.jaw = 19 * m; p.head_r = (9 * m, FACE + 2, -3 * m); p.head = p.head + V(.03 * m, 0, .04 * m); p.ears = dict(L=(-3 * m, 0), R=(-3 * m, 0)); return p

def f_knead(s, i, n):
    t = i / n; k = s.knead; p = low(s); p.hips = V(k['x'], 0, k['hips'] - s.hips[2]); p.hips_r = (k['tip'], 0, 0); p.spine_r = (k['tip'], 0, 0); p.chest_r = (k['tip'], 0, 5 * sin(t)); p.head = V(k['hx'], 0, k['hz'] + .015 * cos(2 * t)); p.wide = 1
    p.head_r = (0, FACE + 2, -5 * sin(t)); p.lid = 'happy'; p.ears = dict(L=(4, 5), R=(4, 5))
    for n_, sy, o in (('L', 1, 0), ('R', -1, .5)):
        u = sin(t + o); p.foot('f' + n_, by=(.10 + .11 * max(0, u), 0, .24 * max(0, u) ** 1.2), r=(16 * max(0, u) - 8 * max(0, -u), 0, 0))
    p.tail_curve((30, 58, 84, 98, 108), (0, -6)); return sway(p, t, 14, .3, 4)

def f_crouch(s, i, n):
    t = i / n; p = low(s); w = sin(t); p.hips = p.hips + V(0, .07 * w, 0); p.hips_r = (p.hips_r[0], 9 * w, -7 * w); p.spine_r = (p.spine_r[0], 4 * w, -3 * w); p.head = p.head + V(0, 0, .010 * cos(2 * t))
    return sway(p, t + .2, 26, .35, 5)

def f_jump(s, i, n):
    k = s.jump
    if i == 0:
        p = low(s); p.hips = p.hips + V(-.12, 0, -.16); p.hips_r = (10, 0, 0); p.spine_r = (14, 0, 0); p.chest_r = (16, 0, 0); p.head = p.head + V(-.10, 0, .10); p.head_r = (20, FACE, 0); p.ears = dict(L=(14, 0), R=(14, 0)); p.tail_curve((-14, -8, 0, 8, 16), (0, -6)); return p
    p = stand(s); p.yaw = -16; p.wide = 1.04
    pitch, lift, f, h, fa, ha, tail = ((36, .52, (.62, .98), (-.52, -.16), 24, -58, (-34, -26, -14, -4, 6)), (4, .55, (.62, .60), (-.55, .42), 8, -52, (22, 30, 34, 34, 30)), (-26, .62, (.50, .02), (-.20, .62), -24, -30, (52, 66, 74, 78, 76)))[i - 1]
    dz = k.get('dz', 0) if i == 1 else 0; p.hips = V(0, 0, lift + dz - .25 * math.sin(math.radians(pitch))); p.hips_r = (pitch, 0, 0); p.spine_r = (pitch, 0, 0); p.chest_r = (pitch * .85, 0, 0); p.neck_r = (pitch * .3, FACE * .3, 0); p.head = V(.10, 0, -.04); p.head_r = (pitch * .42, FACE + 2, 0)
    for n_, sy in (('L', 1), ('R', -1)): p.foot('f' + n_, by=(f[0] + .10 * sy, 0, f[1] + dz + .06 * sy), r=(fa, 0, 0)); p.foot('h' + n_, by=(h[0] - .08 * sy, 0, h[1] + dz * .6 + .05 * sy), r=(ha, 0, 0))
    p.ears = dict(L=(20, 0), R=(20, 0)) if i == 1 else dict(L=(8, 0), R=(8, 0)); p.tail_curve(tail, (0, -4)); return p

def f_bat(s, i, n):
    t = i / (n - 1); k = s.bat; p = low(s); up = keys(t, (0, .25), (.30, 1), (.55, .8), (1, .1)); p.hips = p.hips + V(-.06, 0, -.10); p.hips_r = (8 + 10 * up, 0, 0); p.spine_r = (12 + 12 * up, 0, 0); p.chest_r = (10 + 12 * up, -6 * up, 0)
    p.head = V(.10, 0, -.12); p.head_r = (-2, FACE + 4, 4 * up); p.ears = dict(L=(2, 0), R=(2, 0)); p.wide = 1.08
    A0, A1, A2, A3 = (V(*q) for q in k['path']); x = [keys(t, (0, A0[j]), (.30, A1[j]), (.58, A2[j]), (1, A3[j])) for j in range(3)]; p.foot('fR', at=x, r=(keys(t, (0, 10), (.30, 62), (.58, 18), (1, 0)), 8, 0)); p.feet['fR']['bend'] = (.1, -.5, -1)
    p.tail_curve((10, 14, 24, 40, 56), (0, -4, -8, -10, -10)); return sway(p, t * .5, 16)

def f_eat(s, i, n):
    """0 sniffs at the food with the head drawn back (the engine measures from this frame how far to stand from the bowl), 1-4 eats
    with the mouth in the bowl, 5-6 chews with the head a little up, 7 looks up happily, 8-9 goes back down."""
    k = s.eat; dn = stand(s); dn.hips = V(-.05, 0, -.03); dn.hips_r = (-k['tip'] * .6, 0, 0); dn.spine_r = (-k['tip'], 0, 0); dn.chest_r = (-k['tip'] * 1.4, 0, 0); dn.neck_r = (k['neck'], FACE * .2, 0); dn.head = V(*k['head']); dn.head_r = (k['nod'], FACE + 8, 0)
    dn.ears = dict(L=(14, 4), R=(14, 4)); dn.tail_curve((6, 16, 34, 52, 66), (0, -8)); up = stand(s); up.head = V(.10, 0, -.16); up.head_r = (-4, FACE + 2, 0); up.tail_curve((6, 16, 34, 52, 66), (0, -8))
    h = (.30, 0, 0, 0, 0, .55, .60, 1, .7, .35)[i]; p = mix(dn, up, h); bob = (0, 0, .07, .01, .06, 0, .02, 0, 0, 0)[i]; p.head = p.head + V(-k['back'] if i == 0 else -k['back'] * .4 if i == 9 else 0, 0, bob); p.mouth = (0, .30, .05, .34, .05, .22, 0, 0, 0, 0)[i]
    p.lid = 'happy' if i in (5, 6, 7) else None; p.eye = [.62, .62] if i in (1, 2, 3, 4) else [.85, .85] if i in (0, 9) else [1., 1.]; return sway(p, i / n, 9)

def f_lookup(s, i, n):
    t = i / n; p = breathe(sit(s), t); p.head_r = (27 + 2 * sin(t), FACE + 4 + 5 * sin(t), 2 * sin(t + .2)); p.neck_r = (p.neck_r[0] + 10, FACE * .3, 0); p.head = p.head + V(-.05, 0, .02); p.wide = 1.05; p.ears = dict(L=(-4, 0), R=(-4, 0)); m = len(p.tail)
    p.tail = [(e + 18 * max(0, sin(t * 2 - .15 * u)) * u ** 3, z + 8 * sin(t) * u ** 2) for (e, z), u in zip(p.tail, np.linspace(1 / m, 1, m))]; return blink(p, i, 6)

def f_pet(s, i, n):
    t = i / n; p = sit(s); p.lid = 'happy'; p.head_r = (7 + 5 * sin(t), FACE + 4, 11 * sin(t)); p.head = p.head + V(.02, -.05 * sin(t), .03 + .03 * cos(2 * t)); p.ears = dict(L=(20, 12), R=(20, 12)); p.chest_r = (p.chest_r[0] + 1.5 * sin(t), 0, 2.5 * sin(t)); return sway(p, t, 10, .25, 8)

def f_held(s, i, n):
    t = i / n; p = hang(s); w = sin(t); p.hips = p.hips + V(.07 * w, 0, 0); p.hips_r = (82 + 5 * w, 0, 3 * sin(t + .1)); p.spine_r = (82 + 3 * w, 0, 0); p.head_r = (4, FACE + 10, 3 * sin(t + .25))
    for a, k in (('L', .0), ('R', .22)): p.foot('h' + a, by=(.09 * sin(t - .12 + k), 0, .03 * sin(t + k))); p.foot('f' + a, by=(.03 * sin(t - .1 + k), 0, .03 * sin(t + k)))
    p.tail = [(e + 13 * sin(t - .3 * u) * u, z + 10 * sin(t - .3 * u) * u) for (e, z), u in zip(p.tail, np.linspace(0, 1, len(p.tail)))]; return blink(p, i, 7)


# ---------------------------------------------------------------- climbing: extra poses the engine does not know yet
# The wall and the ledge stand where the climbing guides have them (tools/guides): side view, wall at x 1.4, pulling up at x -1.1 onto
# a ledge 1.4 high; back view, the cat in front of the wall, the same ledge.

def on_wall(s, z, X, yaw=-14):
    """Upright against a wall on the right, belly to it. z: height of the middle of the body, X: the wall."""
    p = Pose(s); k = s.climb; p.yaw = yaw; a = math.radians(yaw); p.hips_r = (86, 0, 0); p.spine_r = (84, 0, 0); p.chest_r = (76, 0, 0); p.neck_r = (38, 0, 0); p.wall = X; p.pads = False
    p.hips = V(X - k['off'], 0, z - k['mid']) - V(s.hips[0], 0, s.hips[2]); p.head = V(*k['head']); p.face = 0; p.head_r = (16, -44, 0); p.ears = dict(L=(8, 2), R=(8, 2))
    p.tail_curve((-66, -84, -86, -46, 0), (0, 0, 0, 0, 0))
    for leg in p.feet: grip(p, leg, 0, 0)
    return p

def grip(p, leg, up, off, a=0):
    """A paw flat on the wall, up units above its rest place and off units away from it."""
    s, k = p.s, p.s.climb; fr = leg[0] == 'f'; sy = 1 if leg[1] == 'L' else -1; y = sy * (s.fpaw if fr else s.hpaw)[1] * .92; t = math.radians(p.yaw)
    x = (p.wall - (s.fpaw if fr else s.hpaw)[2] - off + y * math.sin(t)) / math.cos(t); z = s.hips[2] + p.hips[2] + (k['fz'] if fr else k['hz']) + up; p.foot(leg, at=(x, y, z), r=(84 + a, 0, 0)); p.feet[leg]['bend'] = (-.2, sy * .35, -1) if fr else (-.2, sy * .5, 1)

GAIT = (('hR', 0), ('fL', .04), ('hL', .5), ('fR', .54))
def f_climb(s, i, n):
    t = i / n; k = s.climb; p = on_wall(s, 2.2, 1.4)
    for leg, o in GAIT: x, z, a = step_path((t - o) % 1, k['reach'], .26); grip(p, leg, x, z, a * .5)
    w = sin(t + .02); p.hips_r = (86, 0, 3 * w); p.chest_r = (76, 0, -4 * w); p.head = p.head + V(0, 0, .02 * cos(2 * t)); p.head_r = (18, -44, 2 * w); return sway(p, t, 10, .3, 10)

def f_climbhold(s, i, n):
    t = i / n; p = breathe(on_wall(s, 2.2, 1.4), t, .8)
    for leg, u in (('fR', .16), ('fL', -.10), ('hR', -.10), ('hL', .12)): grip(p, leg, u, 0)
    sway(p, t, 14, .3, 12); return blink(p, i, n - 1)

def f_climbup(s, i, n):
    """Paws over the edge, chest up, a scramble with the hind legs, and a crouch on top with the tail over the edge."""
    k = s.climb; E, L = -1.1, 1.4; top = L + s.fpaw[2]; e = s.hpaw[2]
    if i == 3:
        p = low(s); p.at = V(E + 1.32 + (.25 if s.hips[2] > 1.9 else 0), 0, L); p.yaw = -20; p.tail_curve((-30, -66, -84, -80, -62), (0, 0, 0, 0, 0)); return p
    pitch, hx, hz, fx, hz_l, hz_r = ((84, E - k['off'], L - 1.62 * k['tall'], E + .30, -1.86, -1.62), (56, E - k['off'] * .82, L - .55 * k['tall'], E + .62, -.92, -.46), (30, E - .55, L + .55 * k['tall'], E + 1.35, -.30, .02))[i]
    p = Pose(s); p.pads = False; p.yaw = -14; p.wall = E; p.hips_r = (pitch, 0, 0); p.spine_r = (pitch, 0, 0); p.chest_r = (pitch * .9, 0, 0); p.neck_r = (pitch * .45, 0, 0); p.hips = V(hx, 0, hz) - V(s.hips[0], 0, s.hips[2]); p.head = V(*k['head']) * (pitch / 84); p.face = 0; p.head_r = (14, -40, 0); p.ears = dict(L=(14, 2), R=(14, 2))
    for sy, a, z in ((1, 'L', hz_l), (-1, 'R', hz_r)):
        p.foot('f' + a, at=(fx + .10 * sy, sy * s.fpaw[1], top), r=(0, 0, 0)); p.foot('h' + a, at=(E - e if z < -.2 else E + .10, sy * s.hpaw[1], L + (z if z < -.2 else .22)), r=(80 if z < -.2 else 20, 0, 0)); p.feet['h' + a]['bend'] = (-.2, sy * .5, 1)
    if i == 0: p.tail_len = min(1, (2.6 if s.style == 'smooth' else 2.2) / np.linalg.norm(s.tail[-1] - s.tail[0]))          # a very long tail would leave the picture
    p.tail_curve(((-34, -6, 22, 50, 74), (-62, -68, -60, -30, 6), (-30, -44, -46, -30, -4))[i], (0, 0, 0, 0, 0)); return p

def on_front(s, z):
    """Seen from behind, climbing the face of a window."""
    p = Pose(s); k = s.climb; p.yaw = 90; p.hips_r = (86, 0, 0); p.spine_r = (86, 0, 0); p.chest_r = (84, 0, 0); p.neck_r = (66, 0, 0); p.hips = V(-k['off'], 0, z - k['mid']) - V(s.hips[0], 0, s.hips[2]); p.head = V(*k['headb']); p.face = 90; p.head_r = (34, 0, 0); p.wall = 0; p.pads = False
    p.tail_curve((-60, -56, -18, 18, 48), (0, 22, 64, 88, 96)); [cling(p, leg, 0, 0) for leg in p.feet]; return p

def cling(p, leg, up, off, out=0., a=0):
    s, k = p.s, p.s.climb; fr = leg[0] == 'f'; sy = 1 if leg[1] == 'L' else -1; c = s.fpaw if fr else s.hpaw
    p.foot(leg, at=(p.wall - c[2] - off, sy * ((k['fyb'] if fr else c[1] * 1.55) + out), s.hips[2] + p.hips[2] + (k['fzb'] if fr else k['hz']) + up), r=(84 + a, 0, 0)); p.feet[leg]['bend'] = (-.2, sy * 1., -.6) if fr else (-.1, sy * 1., .5)

def f_climbback(s, i, n):
    t = i / n; k = s.climb; p = on_front(s, 1.6)
    for leg, o in GAIT: x, z, a = step_path((t - o) % 1, k['reach'], .26); cling(p, leg, x, z, 0, a * .5)
    w = sin(t + .02); p.hips_r = (86, 0, 5 * w); p.spine_r = (86, 0, 1 * w); p.chest_r = (84, 0, -5 * w); p.head = p.head + V(0, 0, .02 * cos(2 * t)); p.head_r = (34, 0, 3 * w); m = len(p.tail)
    p.tail = [(e, z + 16 * sin(t - .3 * u) * u) for (e, z), u in zip(p.tail, np.linspace(0, 1, m))]; return p

def f_climbbackhold(s, i, n):
    t = i / n; p = breathe(on_front(s, 1.6), t, .8); m = len(p.tail); p.tail = [(e + 10 * sin(t - .3 * u) * u, z + 20 * sin(t - .3 * u) * u) for (e, z), u in zip(p.tail, np.linspace(0, 1, m))]
    if i == 2: p.ears['R'] = (22, 12)
    return p

def f_climbbackup(s, i, n):
    """The same onto the top edge of the window, ending as a loaf up there with the back to us and the tail hanging down."""
    k = s.climb; L = 1.4
    if i == 3:
        p = loaf(s); p.yaw = 90; p.face = 90; p.head_r = (6, 16, 0); p.neck_r = (p.neck_r[0], 0, 0); p.at = V(0, 1.15, L); p.tail_curve((-50, -80, -92, -86, -60), (0, 0, 8, 18, 26)); return p
    z, lean = ((L - 1.02 * k['tall'], 0), (L - .42 * k['tall'], 10), (L + .22 * k['tall'], 34))[i]; p = on_front(s, z); p.hips_r = (86 - lean, 0, (0, 6, -8)[i]); p.spine_r = (86 - lean * 1.3, 0, 0); p.chest_r = (84 - lean * 1.6, 0, 0); p.neck_r = (60 - lean, 0, 0); p.head_r = (22, 0, (0, -4, 6)[i])
    if i < 2: p.tail_curve(((-8, 12, 26, 44, 64), (-44, -24, 6, 34, 60))[i], ((36, 68, 88, 94, 98), (0, 40, 80, 92, 98))[i])
    for a, sy in (('L', 1), ('R', -1)):
        p.foot('f' + a, at=(.10 + (0, .12, .45)[i], sy * k['fyb'] * (.98, .88, .66)[i], L + s.fpaw[2] * .8), r=(10, 0, 0)); low_z = (L - 1.9 * k['tall'], L - 1.18 * k['tall'], L - .62 * k['tall'])[i] + (.0, .34 * sy, .5 * sy)[i]; cling(p, 'h' + a, 0, 0); p.feet['h' + a]['at'][2] = min(low_z, L - .1)
    return p


# name: frames, frames a second or milliseconds per frame, loops?
ANIMS = dict(
    idle=dict(frames=14, ms=[210] * 10 + [130] + [210] * 3), walk=dict(frames=12, fps=14), run=dict(frames=10, fps=20), sit=dict(frames=14, ms=[210] * 9 + [130] + [210] * 4),
    loaf=dict(frames=10, ms=[420, 420, 420, 260, 140, 900, 420, 160, 260, 420]), sleep=dict(frames=10, fps=3), groom=dict(frames=12, fps=9), stretch=dict(frames=14, fps=5, loop=False),
    yawn=dict(frames=12, fps=6.7, loop=False), meow=dict(frames=8, fps=11.4, loop=False), knead=dict(frames=12, fps=9), crouch=dict(frames=8, fps=9), jump=dict(frames=4, fps=8, loop=False),
    bat=dict(frames=8, fps=26, loop=False), eat=dict(frames=10, ms=[360, 480, 330, 480, 330, 420, 420, 1200, 220, 180]), lookup=dict(frames=8, fps=4), pet=dict(frames=10, fps=7), held=dict(frames=10, fps=8))
# wall and ledge: where they are in the picture (column, row of a 288x240 frame), for the engine to line the cat up with a window
SCENE = dict(climb=dict(wall=186), climbhold=dict(wall=186), climbup=dict(wall=111, ledge=144), climbback=dict(), climbbackhold=dict(), climbbackup=dict(ledge=142))
CLIMBS = dict(climb=dict(frames=8, fps=10), climbup=dict(frames=4, fps=5, loop=False), climbhold=dict(frames=4, ms=[600, 600, 600, 160]), climbback=dict(frames=8, fps=10), climbbackup=dict(frames=4, fps=5, loop=False), climbbackhold=dict(frames=4, ms=[500, 500, 180, 500]))

def pose(s, name, i): return globals()['f_' + name](s, i, (ANIMS.get(name) or CLIMBS[name])['frames'])
