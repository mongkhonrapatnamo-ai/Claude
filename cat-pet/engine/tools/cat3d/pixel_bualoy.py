"""Bualoy as pixel art: the frames Gemini drew from Bualoy's guide sheets, cleaned up and packed.
usage: python3 pixel_bualoy.py <out.auracat> 1-move=<picture> 2-rest=<picture> 4-play=<picture> own=<frames of pixel_body.py>
                               [climb=<climbing frames of pixel_body.py> with-climbing=<second pack, with those as well>]
Gemini drew 11 poses (sheets 1, 2 and 4). The other 7 are made here: meowing, yawning, looking up and being stroked on the sitting cat of
sheet 2 with other faces, stretching, kneading and being held from the 3D model.
The sheets were drawn one by one, so the face changed a little in every frame. Poses that look the same way all get one and the same head."""
import io, json, sys, zipfile
import numpy as np
from PIL import Image
import from_sheets as fs

RGB = lambda s: tuple(int(s[i:i + 2], 16) for i in (1, 3, 5))
# letter, colour, recolour slot
COLOURS = [('#', '#28233a', 'outline'), ('b', '#90a5c4', 'base'), (':', '#7488ad', 'base-1'), ('S', '#424f72', 'second'), ('w', '#f8f8fc', 'white'), ('v', '#c3cee2', 'white-1'), ('I', '#f6a3ad', 'earin'), ('i', '#cd7a88', 'earin'),
           ('N', '#c8707c', 'nose'), ('C', '#8c2838', 'collar'), ('G', '#f2a83c', None), ('g', '#c4803a', None), ('e', '#efb552', 'eye'), ('E', '#d2913a', 'eye'), ('p', '#1c1418', None), ('M', '#7a2136', None), ('T', '#e5808a', None)]
PAL = [(s or c, RGB(h)) for c, h, s in COLOURS]; DRAWN = PAL[:-2]; NUM = {c: i for i, (c, _, _) in enumerate(COLOURS)}

# the head of a standing cat, columns 44 to 79 and rows 16 to 50 of the cell; _ = whatever the frame has there
HEAD = """
........................##..........
.......................#b#..........
........###...........#bb#..........
.......#bbb#..........#bi#..........
.......#IIbb##.......#bII#..........
.......#IIIbbb########bII#..........
.......#IIIIbbbSbbSbSSbII#..........
.......#IIIIibbbSSbbSSbSS#..........
.......#IIIIiibbbSSbbSSbSb#.........
.......#IIIiibbbbbSSbbSbbSb#........
......#bIIiibbbbbbbSbbSbbSbb#.......
......#bbibbbbbbbbbbbbbbbbbbb#......
____..#bbbbbbbbbbbbbbbbbbwbbbb#.....
____.#bbbbbbbbbbb####bbbbwb####.....
____.#bbbbbbbbbb#Ewwp#bbbwb#wp#.....
____#:Sbbbbbbbbbeewwppbbbwwpwpe#....
____#:SSSSSbbbbbeeppppbbbwwpppe#....
____#:bbSSSSSSbbeepppEbbwwwppee#....
____#:bbbbbbbbbbeeepEEbwwwwbeeb#....
____#:bbbbbbbbbbbeeeevwwwNNNwwb#....
____#SSSbbbbbbbbbbbbvwwwwwNwwwb#....
____##SSSSSSbbbbbbbbwwwwww#wwwb#....
____#S:SSSSSSSbbbbbbwwww#w#w#wb#....
______#:::bbbbbbbbbwwwwww#w#wv#.....
______##:::bbbbbbbwwwwwwwwwwv#......
_______##b::bbbbbwwwwwwwwwvv#.......
________##b:::::vvvvwwwwvv##........
_________CC##:::vvvvvv####..........
__________CCCCCCCCCCC#______________
___________#CCCCCCCCC#______________
______________#CCCC#GG#_____________
_________________##GwG#_____________
__________________#G#g#_____________
__________________#gg#______________
___________________##_______________
""".split()
SLEEP = """
________.###............................
________.#bb##..................###.....
________.#IIbb##.............###bb#.....
________.#IIIbbb##########..#bbIII#.....
________#bIIIibbbbSSbbSSbS##bbIIII#.....
________#bIIIIibbbSSbbSSSbSSbiIIII#.....
________#bIIIIiibbbSSbbSSbSSbiiIII#.....
________#SIIIiibbbbbSSbSSbbSbbiiI#......
________#bIIiibbbbbbbSbbSSbSbbbbi#......
________#bbbbbbbbbbbbbbbSSbSbbbb#.......
________#bbbbbbbbbbbbbbbbbbbbbbb#.......
________#bbbbbbbbbbbbbbbbbbbbbbbb#......
________#bbbbbbbbbbbbbbbbbbbbbbbb#......
_______#SSbbbbbbbbbbbbbbbwwbbbbbb#......
_______#SSSSbbbbbbbbbbbbbwwbbbbbbb#.....
_______#:bSSSSSbbbbbbbbbbwwbbbbbbb#.....
_______#bbbbbbbb#bbbb#bbwwwb#bbb#b#.....
_______#Sbbbbbbbb####bbwwwwwb###bb#.....
_______#SSSbbbbbbbbbbbwwwwwwbbbbbb#.....
_______#SSSSSbbbbbbbbwwwNNNwwbbbbb#.....
_______#SSSSSSSbbbbbwwwwwNwwwwbbbb#.....
_______#bSSbbbbbbbbwwww#w#w#wwbbb#......
_________:#:bbbbbbwwwwww#w#wwwwb#.......
_________S###::bbbvwwwwwwwwwwvb#........
______________###bbvvwwwwwwvvb##........
""".split()

LICK = """
..............##........................
.............#bb#.......................
.............#bbb#......................
.............#Ibbb#.....................
............#bIIbbb#............##......
............#bIIIibb#.........##b#......
............#bIIIibbS####....#bbII#.....
............#bIIIIibSSbbS####SbbII#.....
...........#bbIIIiibbSSbbSSbSSbII#......
...........#bbIIiiibbbSSbSSbSSSII#......
..........#bbbiibbbbbbbSbbSSbSSSi#......
..........#bbbbbbbbbbbbbSbSSbSSbb#......
.........#bbbbbbbbbbbbbbSbbSbSSbb#......
........#bbbbbbbbbbbbbbbbbbSbbSbb#......
........#:Sbbbbbbbbbbbbbbbbbbbbbb#......
........#bbSSSbbbbbbbbbbbbbbbbbbb#......
........#bbbSSSbbbbbbbbbbbbbwbbbbb#.....
.......#:bbbbSSSbbbbbbbbbbbbwbbbbb#.....
.......#SSbbbbbbbbbbbbbbbbbbwwbbbb#.....
........#SSbbbbbbb#bbbb#bbbwwbbbbb#.....
........#SSSSSbbbbb####bbwwww#bbbb#.....
_______##SSSSSSbbbbbbbbwwwwwww###b#.....
________##S:bbbbbbbbbbwwwwNNNwwwbb#.....
_________#S:bbbbbbbbbwwwwwwNwwwwbb#.....
_________###S:bbbbbbwwwwwww#wwwww:#.....
__________###S:bbbbbwwwww#w#w#www#......
___________###S::bvwwwwwww#T#_____......
____________#CCC::vvwwwwwvTTT____.......
_____________SCCCCCvvvwwvvTT____________
______________#CCCCC####vv______________
________________##CCCC##________________
____________________##GG#_______________
_____________________#Gwg#______________
_____________________#G#g#______________
______________________###_______________
""".split()

BACK = """
....##................##....
...#bb#..............#bb#...
...#bbb#............#bbb#...
...#bbbb#..........#bbbb#...
...#:bbbb#........#bbbb:#...
...#:bbbbb########bbbbb:#...
...#:bbbbbSbSSSSbSbbbbb:#...
..#::bbbbbSbSSSSbSbbbbb::#..
..#:bbbbbbSbbSSbbSbbbbbb:#..
.#bbbbbbbbSbbSSbbSbbbbbbbb#.
.#bbbbbbbbbbbSSbbbbbbbbbbb#.
#bbbbbbbbbbbbSSbbbbbbbbbbbb#
#SSbbbbbbbbbbbbbbbbbbbbbbSS#
#SSSSSbbbbbbbbbbbbbbbbSSSSS#
#:bSSSSSbbbbbbbbbbbbSSSSSb:#
#:bbbbSSbbbbbbbbbbbbSSbbbb:#
#:bbbbbbbbbbbbbbbbbbbbbbbb:#
#SSbbbbbbbbbbbbbbbbbbbbbbSS#
#SSSSSSbbbbbbbbbbbbbbSSSSSS#
.#:SSSSSSbbbbbbbbbbSSSSSS:#.
.#::bbbSSbbbbbbbbbbSSbbb::#.
..#::bbbbbbbbbbbbbbbbbb::#..
...#:::bbbbbbbbbbbbbb:::#...
....##::::bbbbbbbb::::##....
......##::::::::::::##......
.......C############C.......
.......CCCCCCCCCCCCCC.......
........CCCCCCCCCCCC........
""".split()

HAPPY = {29: ('bbbbbb', 'bbb#'), 30: ('bbbbbb', 'bbb#'), 31: ('b####b', 'b##b'), 32: ('#bbbb#', '#bb#'), 33: ('bbbbbb', 'bbbb'), 34: ('bbbbbb', 'bbbb'), 35: ('bbbbbb', None)}
SLEEPY = {29: ('bbbbbb', 'bbb#'), 30: ('bbbbbb', 'bbb#'), 31: ('bbbbbb', 'bbbb'), 32: ('b####b', 'b##b'), 33: ('#epppE', '#ppe'), 34: ('beeeEb', 'beeb'), 35: ('bbbbbb', None)}
MOUTH = dict(small={38: '.#w#w#', 39: '.w#M#w', 40: '.ww#ww'}, wide={37: '.###w.', 38: '#MMM#w', 39: '#TTT#w', 40: '.###w.'})          # columns 67 to 72; . keeps what is there
SHUT = {29: ('bbbbbb', 'bbb#'), 30: ('bbbbbb', 'bbb#'), 31: ('bbbbbb', 'bbbb'), 32: ('bbbbbb', 'bbbb'), 33: ('#bbbb#', '#bb#'), 34: ('b####b', 'b##b'), 35: ('bbbbbb', None)}
FLICK = ('...........', '...........', '.....###...', '...##bb:#..', '.##bbbb:#..')          # the right ear of the head seen from behind, laid down for a moment
PLACE = dict(up=(HEAD, 44, 16), sleep=(SLEEP, 40, 31), lick=(LICK, 40, 16), back=(BACK, 34, 11))          # back: seen from behind

def head(kind='up', shut=False, happy=False, sleepy=False, mouth=None, collar=True, tongue=True, flick=False):
    """The head as numbers (-1 nothing, -2 leave the frame alone) and its place in the cell."""
    art, x0, y0 = PLACE[kind]; L = [list(r) for r in art]
    if shut or happy or sleepy:
        for y, (near, far) in (HAPPY if happy else SLEEPY if sleepy else SHUT).items():
            L[y - y0][16:22] = near
            if far: L[y - y0][27:31] = far
    for y, m in (MOUTH[mouth] if mouth else {}).items():
        for i, c in enumerate(m):
            if c != '.': L[y - y0][23 + i] = c
    for y, ear in enumerate(FLICK if flick else ()): L[y][17:] = ear
    if kind == 'lick' and not tongue: L[26][27] = 'w'; L[27][26:29] = 'vvv'; L[28][26:28] = 'vv'
    return np.array([[-2 if c == '_' or (not collar and y >= 27) else -1 if c == '.' else NUM[c] for c in r] for y, r in enumerate(L)]), x0, y0

def put(f, at=None, reach=((-7, 8), (-4, 12)), bare=False, **kind):
    """The frame with the one head on it, and how far that moved (dx, dy); looks for the best place unless told. bare: the frame has no head
    of its own, so nothing around the new one has to go."""
    h, x0, y0 = head(**kind); h[bare & (h == -1)] = -2; H, W = h.shape; big = np.full((120, 136), -1); big[20:100, 20:116] = f; spot = lambda dx, dy: big[20 + y0 + dy:20 + y0 + dy + H, 20 + x0 + dx:20 + x0 + dx + W]
    if at is None:
        own = head(kind.get('kind', 'up'))[0]; use = own != -2; at = min(((int((spot(dx, dy)[use] != own[use]).sum()), abs(dx) + abs(dy), dx, dy) for dy in range(*reach[1]) for dx in range(*reach[0])))[2:]
    w = spot(*at); w[h != -2] = h[h != -2]
    if not bare: big[20 + y0 + at[1] - 4:20 + y0 + at[1], 20 + x0 + at[0] + 5:20 + x0 + at[0] + W] = -1
    mine = np.zeros(big.shape, bool); mine[20 + y0 + at[1]:20 + y0 + at[1] + H, 20 + x0 + at[0]:20 + x0 + at[0] + W] = h >= 0
    # what is left of the drawn collar and bell beside the new ones becomes fur
    if kind.get('collar', True) and kind.get('kind', 'up') != 'sleep':
        old = np.isin(big, [NUM[c] for c in 'CGgeEN']) & ~mine
        for y, x in zip(*np.nonzero(old)):
            n = [v for v in big[y - 2:y + 3, x - 2:x + 3].ravel() if v in (NUM['b'], NUM['w'], NUM[':'], NUM['v'])]; big[y, x] = max(set(n), key=n.count) if n else NUM['b']
    return big[20:100, 20:116].copy(), at

def lower(f, row):
    """Breathing out: the cat above this row comes down by one pixel."""
    g = f.copy(); g[1:row + 1] = f[:row]; g[0] = -1; return g

# (row, column, pixels) to draw over a frame: _ keeps a pixel
UP_FACE = [(29, 55, '####'), (29, 65, '###'), (30, 54, '#wwpp#___wwb#wp'), (31, 54, 'ewwppp____wwpwpe'), (32, 54, 'eepppp______pppe'), (33, 54, 'eeeppEbb____wppee'), (34, 54, 'eeeeEEbwwwNNNweeb'),
           (35, 55, 'eeeebbwwwwNwwbbbb'), (36, 61, 'wwww#wwww'), (37, 60, 'www#w#w#ww'), (38, 60, 'wwww#w#www')]
UP_SHUT = [(29, 54, 'bbbbbbb'), (29, 63, 'wbbbb'), (30, 54, 'bbbbbbbbbwwbbbb'), (31, 54, 'bbbbbbbbbbwwbbbb'), (32, 54, 'bbbbbbbbbwww#bb#'), (33, 54, '#bbbb#bbwwwwb##bb'), (34, 54, 'b####bbwwwNNNwbbb'), (35, 54, 'bbbbbbbwwwwNwwbbbb')] + UP_FACE[-3:]
UP_YAWN = UP_SHUT + [(36, 61, 'ww####www'), (37, 60, 'ww#MMMM#ww'), (38, 60, 'w#MMMMMM#w'), (39, 60, 'w#MMMMMM#w'), (40, 60, 'w#MTTTTM#w'), (41, 60, 'ww#TTTT#ww'), (42, 60, 'www####www')]
LOW_FACE = [(44, 58, '####'), (44, 69, '###'), (45, 57, '#eeee#____w#eee'), (46, 57, 'eewwppbbbwwwppe'), (47, 57, 'eewpppbbbwwpppe'), (48, 57, 'eeppppbbwwwppeb'), (49, 58, 'epppbbwwwwbbbb'), (50, 63, 'wwNNNwbb'), (51, 62, 'wwwwNwww'), (52, 61, 'www#w#ww'), (53, 60, 'wwwww#v')]
DOWN_NOSE = [(55, 74, 'wbb'), (56, 72, 'NNNbb'), (57, 72, 'wNw'), (58, 66, 'wwwwwwww'), (59, 66, 'wwwwvv')]
DOWN_FACE = DOWN_NOSE + [(51, 65, '####'), (51, 75, '###'), (52, 64, '#eewp#'), (52, 75, '#wpp'), (53, 64, 'eewppp'), (53, 75, 'epp'), (54, 64, 'eepppp'), (54, 75, 'eeb'), (55, 65, 'eepp')]
DOWN_SHUT = DOWN_NOSE + [(51, 64, 'bbbbbb'), (51, 75, 'bbb'), (52, 64, 'bbbbbb____wbbbb'), (53, 64, '#bbbb#'), (53, 75, '#b#'), (54, 64, 'b####b'), (54, 75, 'b#b'), (55, 64, 'bbbbbb')]
UP_LEFT = {40: 44, 41: 46, 42: 46, 43: 46, 44: 48, 45: 49}      # the head that looks up ends here, row by row

def draw(f, L):
    f = f.copy()
    for y, x, s in L:
        for i, c in enumerate(s):
            if c != '_': f[y, x + i] = -1 if c == '.' else NUM[c]
    return f

def look_up(f, to, dx, dy, top=0):
    """The head of frame f (which looks up) on frame to, moved by dx, dy; what was above row top there goes."""
    g = to.copy(); g[:top] = -1
    for y in range(20, 46):
        for x in range(UP_LEFT.get(y, 43), 76):
            if f[y, x] >= 0: g[y + dy, x + dx] = f[y, x]
    return g

def neck(f):
    """A sitting frame without its head: a stump that every head covers."""
    g = put(f, (0, 0))[0]; h, x0, y0 = head(); own = np.zeros(g.shape, bool); own[y0:y0 + 27, x0:x0 + h.shape[1]] = h[:27] >= 0; g[own] = -1
    y, x = np.mgrid[:80, :96]; g[(g < 0) & (((x - 57) / 8) ** 2 + ((y - 39) / 10) ** 2 < 1)] = NUM['b']; return g

def tidy(f):
    """Takes off single pixels that stick out, closes the outline there, and tells the bell from the eyes (nearly the same yellow)."""
    from scipy import ndimage
    f = f.copy(); cross = ndimage.generate_binary_structure(2, 1)
    for _ in range(2):
        m = np.pad(f >= 0, 1); n = m[:-2, 1:-1].astype(int) + m[2:, 1:-1] + m[1:-1, :-2] + m[1:-1, 2:]; f[(f >= 0) & (n <= 1)] = -1
    lab, k = ndimage.label(f >= 0, np.ones((3, 3)))
    if k > 1: f[lab != 1 + int(np.argmax(ndimage.sum(f >= 0, lab, range(1, k + 1))))] = -1
    body = f >= 0; f[body & ~ndimage.binary_erosion(body, cross)] = NUM['#']
    lab, k = ndimage.label(np.isin(f, [NUM[c] for c in 'IiN']))
    for i in range(1, k + 1):
        m = lab == i
        if m.sum() >= 6: f[m & (f == NUM['N'])] = NUM['i']
    lab, k = ndimage.label(np.isin(f, [NUM[c] for c in 'eEGg']), np.ones((3, 3)))
    for i in range(1, k + 1):
        m = lab == i; bell = (f[ndimage.binary_dilation(m, iterations=2)] == NUM['C']).any()
        for a, b in (('eG', 'Eg') if bell else ('Ge', 'gE')): f[m & (f == NUM[a])] = NUM[b]
    return f

def crumbs(f):
    """Dark crumbs inside the coat belong to the stripes: they would stay black on a white cat. Only for a frame as it was drawn, before it gets
    its clean face (shut eyes look like crumbs too)."""
    from scipy import ndimage
    f = f.copy(); lab, k = ndimage.label(f == NUM['#'], np.ones((3, 3)))
    for i in range(1, k + 1):
        m = lab == i; ring = ndimage.binary_dilation(m, np.ones((3, 3))) & ~m
        if m.sum() <= 7 and np.isin(f[ring], [NUM[c] for c in 'b:S']).all(): f[m] = NUM['S']
    return f

def spots(*L):
    """Where the hat and the scarf go: a moved standing head (dx, dy), or (x, y, turn, neck x, neck y)."""
    return [dict(head=[61 + p[0], 21 + p[1], -7], neck=[58 + p[0], 44 + p[1]]) if len(p) == 2 else dict(head=list(p[:3]), neck=list(p[3:])) for p in L]

def poses(F):
    """{pose: ([frames], how it plays)} from the frames of the sheets, as far as they are there."""
    P = {}; T = lambda L: [tidy(f) for f in L]
    if 'walk' in F: P['walk'] = T([put(f, (0, 0))[0] for f in F['walk']]), dict(fps=12, stride=15.4)
    if 'run' in F: P['run'] = T([put(f)[0] for f in F['run']]), dict(fps=12, stride=34)
    if 'idle' in F:
        a, b = (put(F['idle'][i], (-1, 0))[0] for i in (2, 1)); z = put(F['idle'][2], (-1, 0), shut=True)[0]
        P['idle'] = T([a, lower(a, 50), b, lower(b, 50), a, z]), dict(durations=[800, 700, 800, 700, 900, 140])
    if 'sit' in F:
        a, b = (put(F['sit'][i], (0, 0))[0] for i in (0, 1)); z = put(F['sit'][0], (0, 0), shut=True)[0]
        P['sit'] = T([a, lower(a, 52), a, lower(a, 52), b, z]), dict(durations=[900, 800, 900, 800, 420, 140])
    if 'loaf' in F:
        a, at = put(F['loaf'][2], collar=False); z = put(F['loaf'][2], at, collar=False, shut=True)[0]
        P['loaf'] = T([a, lower(a, 55), a, lower(a, 55), z]), dict(durations=[1100, 1000, 1100, 1000, 150])
    if 'sleep' in F:
        a = put(F['sleep'][1], (0, 0), kind='sleep')[0]; P['sleep'] = T([a, lower(a, 55)]), dict(durations=[1300, 1300])
    if 'groom' in F:
        a, b = (put(F['groom'][2], (0, 0), kind='lick', tongue=q)[0] for q in (True, False)); P['groom'] = T([lower(a, 55), a, b, a]), dict(durations=[260, 160, 240, 160])
    if 'crouch' in F:
        L = [put(f, collar=False) for f in F['crouch']]; at = sorted(a for _, a in L)[1]; P['crouch'] = T([put(f, at, collar=False)[0] for f in F['crouch']]), dict(fps=4.5)
    if 'jump' in F:
        a, b, c, d = F['jump']; a = draw(a, UP_FACE); (c, p), (d, q) = put(c, collar=False), put(d, collar=False); P['jump'] = T([a, look_up(a, b, -3, -17, 29), c, d]), dict(fps=8, loop=False, points=spots((54, 24, -14, 55, 46), (51, 7, -14, 52, 29), p, q))
    if 'bat' in F: P['bat'] = T([put(f, collar=i in (0, 3))[0] for i, f in enumerate(F['bat'])]), dict(fps=13, loop=False)
    if 'eat' in F:
        a = draw(F['eat'][0], LOW_FACE); b, c = draw(F['eat'][1], DOWN_FACE), lower(draw(F['eat'][1], DOWN_SHUT), 58); d, (x, y) = put(F['eat'][3], happy=True); e = lower(d, 52); A, B, C, D, E = (61, 33, 12, 49, 46), (69, 38, 24, 54, 44), (69, 39, 24, 54, 45), (x, y), (x, y + 1)
        P['eat'] = T([a, b, c, b, c, a, d, e, d, e, d]), dict(durations=[360, 480, 330, 480, 330, 260, 340, 300, 340, 300, 700], points=spots(A, B, C, B, C, A, D, E, D, E, D))
    if 'sit' in F and 'jump' in F:          # drawn on the sitting cat of sheet 2, with the heads above
        a, b = neck(F['sit'][0]), neck(F['sit'][1]); H = lambda f=a, at=(0, 0), **k: put(f, at, **k)[0]; up, shut, wide = (draw(F['jump'][0], L) for L in (UP_FACE, UP_SHUT, UP_YAWN)); U = lambda h, f=a: look_up(h, f, 4, -2)
        S = lambda *L: spots(*L); high = (58, 22, -14, 58, 44)
        P['meow'] = T([H(), H(mouth='small'), H(at=(0, -1), mouth='wide'), H(at=(0, -1), mouth='wide'), H(mouth='wide'), H(mouth='small'), H()]), dict(durations=[90, 80, 110, 120, 110, 80, 110], loop=False)
        P['yawn'] = T([H(sleepy=True), H(shut=True, mouth='small'), U(wide), lower(U(wide), 52), U(wide), H(shut=True, mouth='small'), H(sleepy=True), H(shut=True), H()]), dict(durations=[260, 140, 260, 520, 240, 130, 240, 120, 200], loop=False, points=S((0, 0), (0, 0), high, (58, 23, -14, 58, 45), high, (0, 0), (0, 0), (0, 0), (0, 0)))
        P['lookup'] = T([U(up), lower(U(up), 52), U(up), U(up, b), U(shut)]), dict(durations=[900, 800, 900, 420, 140], points=S(high, (58, 23, -14, 58, 45), high, high, high))
        P['pet'] = T([H(happy=True), H(at=(0, 1), happy=True), lower(H(at=(1, 0), happy=True), 52), H(at=(1, 0), happy=True), H(at=(1, -1), happy=True), H(at=(0, -1), happy=True)]), dict(fps=5)
    if 'own' in F:                          # made from the 3D model by pixel_body.py
        P['stretch'] = F['own'][0], dict(fps=5, loop=False); P['knead'] = F['own'][1], dict(fps=9); P['held'] = F['own'][2], dict(fps=8)
    return P

CLIMBS = {'climb': dict(fps=10, stride=11.1, wall=62), 'climbhold': dict(durations=[600, 600, 600, 160], wall=62), 'climbup': dict(fps=5, loop=False, wall=37, ledge=48),
          'climbback': dict(fps=10, stride=11.1), 'climbbackhold': dict(durations=[500, 500, 180, 500]), 'climbbackup': dict(fps=5, loop=False, ledge=47)}

ROWS = {'1-move': ['walk', 'walk', 'run', 'idle'], '2-rest': ['sit', 'loaf', 'sleep', 'groom'], '4-play': ['crouch', 'jump', 'bat', 'eat']}

def strips(path):
    """The frames of pixel_body.py, one list per row, as numbers."""
    a = np.asarray(Image.open(path).convert('RGBA')).astype(int); lut = {c: i for i, (_, c) in enumerate(PAL)}; a = np.array([[lut[tuple(p[:3])] if p[3] else -1 for p in r] for r in a.tolist()])
    return [[f for f in np.split(r, a.shape[1] // 96, 1) if (f >= 0).any()] for r in np.split(a, a.shape[0] // 80)]

def pack(P, out):
    lut = np.array([(*c, 255) for _, c in PAL] + [(0, 0, 0, 0)], np.uint8)
    J = dict(format=1, id='bualoy-pixel', name='Bualoy (pixel)', name_th='บัวลอย (พิกเซล)', author='Gemini + Aura Desk', license='Free to use and change', kind='sprite', cell=dict(w=96, h=80), anchor=dict(x=48, y=62), smooth=False, faces='right', pixelSize=2, recolorMode='shade',
             recolor={h: s for _, h, s in COLOURS if s}, animations={a: {**dict(sheet=a + '.png', frames=len(L), loop=True), **d} for a, (L, d) in P.items()})
    with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as z:
        z.writestr('pack.json', json.dumps(J, ensure_ascii=False, indent=1))
        for a, (L, _) in P.items(): b = io.BytesIO(); Image.fromarray(lut[np.concatenate(L, 1)]).save(b, 'PNG', optimize=True); z.writestr(a + '.png', b.getvalue())
    print(out, {a: len(L) for a, (L, _) in P.items()})

def main():
    out, *S = sys.argv[1:]; S = dict(a.split('=', 1) for a in S); F = {}; climb, second = S.pop('climb', None), S.pop('with-climbing', None)
    for name, path in S.items():
        if name == 'own': F[name] = strips(path); continue
        a = np.asarray(Image.open(path).convert('RGB')); C = fs.cells(a); assert [len(r) for r in C] == [4] * len(ROWS[name]), f'{name}: cells {[len(r) for r in C]}'
        for r, row in zip(ROWS[name], C): F.setdefault(r, []).extend(crumbs(fs.frame(a, b, DRAWN, None if name == '1-move' or r == 'jump' else 62)) for b in row)
    P = poses(F); pack(P, out)
    if climb:
        at = json.loads(Image.open(climb).info['spots']); pack({**P, **{a: (L, {**d, 'points': spots(*at[a])}) for (a, d), L in zip(CLIMBS.items(), strips(climb))}}, second)

if __name__ == '__main__': main()
