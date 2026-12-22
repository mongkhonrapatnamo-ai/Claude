"""Builds the 12-frame walk guide sheet (8-walk) from the AI-drawn cat itself, so only the legs are left to redraw.
usage: python3 -I make_walk_guide.py <pack.auracat> <out-sheet.png> [<out-preview.gif>] [<out-frames.png>]
The head, body and tail come from one standing frame and stay the same in every cell. The legs are drawn here in a real cat's
walk: near hind, near front, far hind, far front, a quarter of the loop apart; a paw on the floor slides back at an even speed
for 65% of the loop and swings forward low for the rest.
Sheet: 4 columns x 3 rows (frames 1-12), the same cells as the other guides (96x80 art pixels at 4x, gap 8)."""
import io, json, math, sys, zipfile
from PIL import Image

pack_path, out = sys.argv[1], sys.argv[2]
gif = sys.argv[3] if len(sys.argv) > 3 else None
strip = sys.argv[4] if len(sys.argv) > 4 else None
W, H, Q, GAP, COLS, N = 96, 80, 4, 8, 4, 12
GROUND = 62                    # art y of the lowest outline row (the anchor)
DUTY, REACH = .65, 5.0         # part of the loop a paw is on the floor, and how far it goes each way from its rest place
STRIDE = round(2 * REACH / DUTY, 1)

C = lambda s: tuple(int(s[i:i + 2], 16) for i in (0, 2, 4)) + (255,)
LINE, FUR, FURD, STRIPE = C('39090a'), C('fa9b3f'), C('db702c'), C('ca5a17')
WHITE, WHITED, FARFUR, FARSTRIPE, FARW, FARWD = C('fdf4db'), C('e6c5b2'), C('ba7f5d'), C('ad5e45'), C('caa993'), C('b4887d')

with zipfile.ZipFile(pack_path) as z:
    meta = json.loads(z.read('pack.json'))
    sheet = Image.open(io.BytesIO(z.read(meta['animations']['idle']['sheet']))).convert('RGBA')
stand = sheet.crop((2 * W, 0, 3 * W, H))

BELLY = 54                     # last body row between the legs
def body_only():
    """The standing cat without its legs, with the belly closed by an outline."""
    b = stand.copy(); px = b.load()
    for y in range(BELLY + 1, H):
        for x in range(W): px[x, y] = (0, 0, 0, 0)
    # the leg lines inside the body belong to the old legs: paint them over with fur or belly
    for y in range(47, BELLY + 1):
        for x in range(34, 56):
            if px[x, y][3] and px[x, y][:3] in (LINE[:3], C('903a2e')[:3], C('993611')[:3]):
                near = [px[x + d, y] for d in (-1, 1, -2, 2) if px[x + d, y][3] and px[x + d, y][:3] != LINE[:3]]
                inside = px[x - 1, y][3] and px[x + 1, y][3] and x not in (33, 34, 62, 63)
                if inside and near: px[x, y] = near[0]
    xs = [x for x in range(W) if px[x, BELLY][3]]
    for x in range(min(xs) + 1, max(xs)): px[x, BELLY + 1] = LINE
    return b

BODY = body_only()

def body_at(sway):
    """The body with the tail leaning by sway pixels at its tip."""
    d = Image.new('RGBA', (W, H)); s, t = BODY.load(), d.load()
    for y in range(H):
        k = round(sway * (44 - y) / 20) if y < 44 else 0
        for x in range(W):
            p = s[x, y]
            if not p[3]: continue
            if x < 33 and y < 44: t[x + k, y] = p
            else: t[x, y] = p
    return d

def paw_path(p):
    """(dx, lift, swinging 0..1 or None) of a paw at phase p of its own step."""
    if p < DUTY: return REACH - 2 * REACH * p / DUTY, 0.0, None
    u = (p - DUTY) / (1 - DUTY); e = u * u * (3 - 2 * u)
    return -REACH + 2 * REACH * e, 3.2 * math.sin(math.pi * u) ** .8, u

def leg(cell, joint, rest, p, hind, far, bob):
    """One leg: a tapered limb from the joint to the paw, white from the ankle down."""
    dx, lift, u = paw_path(p)
    jx, jy = joint[0], joint[1] + bob
    px_, py_ = rest + dx, GROUND - 2.2 - lift - (1 if far else 0)
    # the knee: hind legs bend back at the hock, front legs bend forward at the wrist while swinging
    bend = (-1.6 if hind else .5) + (0 if u is None else (-.8 if hind else 1.8) * math.sin(math.pi * u))
    kx, ky = (jx + px_) / 2 + bend, (jy + py_) / 2 + .6
    fill = {}
    def dot(x, y, r, part):
        for yy in range(int(y - r - 1), int(y + r + 2)):
            for xx in range(int(x - r - 1), int(x + r + 2)):
                if (xx + .5 - x) ** 2 + (yy + .5 - y) ** 2 <= r * r: fill[(xx, yy)] = part
    r0, r1 = (4.4, 2.4) if hind else (3.5, 2.4)
    for i in range(41):
        t = i / 40
        x = (1 - t) ** 2 * jx + 2 * t * (1 - t) * kx + t * t * px_
        y = (1 - t) ** 2 * jy + 2 * t * (1 - t) * ky + t * t * py_
        dot(x, y, r0 + (r1 - r0) * min(1, t * 1.25), 'white' if y > GROUND - 5 - lift else 'fur')
    # the paw: a flat rounded foot, toes forward; it tips while it swings
    tip = 0 if u is None else (.55 * (1 - 2 * u))
    for yy in range(-4, 4):
        for xx in range(-5, 7):
            a, b = xx * math.cos(tip) + yy * math.sin(tip), -xx * math.sin(tip) + yy * math.cos(tip)
            if ((a - .8) / 3.5) ** 2 + ((b + .1) / 2.3) ** 2 <= 1: fill[(round(px_ + xx), round(py_ + yy))] = 'white'
    fill = {k: v for k, v in fill.items() if k[1] < GROUND}
    c = cell.load()
    base, dark, w, wd, st = (FARFUR, FARSTRIPE, FARW, FARWD, FARSTRIPE) if far else (FUR, FURD, WHITE, WHITED, STRIPE)
    top = BELLY - 3 + bob      # above this the near leg melts into the body: no outline there
    for (x, y) in fill:
        for ax, ay in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            q = (x + ax, y + ay)
            if q not in fill and 0 <= q[0] < W and q[1] <= GROUND and (far or q[1] > top): c[q] = LINE
    for (x, y), part in fill.items():
        if not far and y <= top - 1 and c[x, y][3]: continue            # keep the body's own fur and stripes
        right = (x + 1, y) not in fill or (x + 2, y) not in fill
        if part == 'white': c[x, y] = wd if (not hind and right and y < GROUND - 4) or (x - 1, y) not in fill else w
        else: c[x, y] = dark if (x - 1, y) not in fill else st if (y - round(jy)) % 5 == 3 and x < jx + 1 else base

def frame(i):
    p = i / N
    bob = 0 if math.cos(4 * math.pi * (p + .06)) > -.2 else 1            # the back dips twice a loop, one pixel
    cell = Image.new('RGBA', (W, H))
    HIND, FRONT = (39.5, 49.5), (56.5, 50.5)
    ph = lambda off: (p - off) % 1
    leg(cell, (HIND[0] + 3, HIND[1]), HIND[0] + 2.5, ph(.5), True, True, bob)
    leg(cell, (FRONT[0] + 3, FRONT[1]), FRONT[0] + 3.5, ph(.75), False, True, bob)
    b = body_at(1.6 * math.sin(2 * math.pi * p))
    cell.alpha_composite(b, (0, bob))
    leg(cell, HIND, HIND[0] - .5, ph(0), True, False, bob)
    leg(cell, FRONT, FRONT[0] - .5, ph(.25), False, False, bob)
    return cell

frames = [frame(i) for i in range(N)]
rows = (N + COLS - 1) // COLS
SW, SH = GAP + COLS * (W * Q + GAP), GAP + rows * (H * Q + GAP)
sheet = Image.new('RGBA', (SW, SH), C('2a2a33'))
for i, f in enumerate(frames):
    x0, y0 = GAP + i % COLS * (W * Q + GAP), GAP + i // COLS * (H * Q + GAP)
    cell = Image.new('RGBA', (W * Q, H * Q), (255, 0, 255, 255))
    cell.paste((0xD0, 0, 0xD0, 255), (0, (GROUND + 1) * Q, W * Q, (GROUND + 1) * Q + 2))
    cell.alpha_composite(f.resize((W * Q, H * Q), Image.NEAREST))
    sheet.paste(cell, (x0, y0))
sheet.convert('RGB').save(out)
print('wrote', out, sheet.size, f'stride {STRIDE}')
if strip:
    s = Image.new('RGBA', (W * N, H))
    for i, f in enumerate(frames): s.paste(f, (i * W, 0))
    s.save(strip)
if gif:
    ims = []
    for f in frames:
        g = Image.new('RGBA', (W * 5, H * 5), (120, 150, 170, 255)); g.alpha_composite(f.resize((W * 5, H * 5), Image.NEAREST)); ims.append(g.convert('RGB'))
    ims[0].save(gif, save_all=True, append_images=ims[1:], duration=70, loop=0)
