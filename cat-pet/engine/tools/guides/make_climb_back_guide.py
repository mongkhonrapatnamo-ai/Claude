"""Builds the straight-up climbing guide sheet (7-climb-back): the cat seen from behind, climbing up the face of a window.
usage: python3 -I make_climb_back_guide.py <guides-dir> <cat|blank> <out.png>
No other guide has a back view, so this one draws the cat from parts (each with its own outline); the AI redraws it.
Rows 1-2: climbing straight up, 8 frames (front-left with hind-right, then the other pair). Row 3: pulling up over a
top edge, 4 frames, ending sitting on the edge. Row 4: holding on, 4 frames, the tail swaying and an ear flicking."""
import sys, json, math, os
from PIL import Image, ImageDraw

gdir, cat, out = sys.argv[1:4]   # cat "blank": only the grid and the row-3 edge line, for an AI to draw the whole sheet on
lay = json.load(open(os.path.join(gdir, 'layout.json')))
Q, GAP, COLS = lay['guide']['scale'], lay['guide']['gap'], lay['guide']['columns']
AW, AH = lay['art']['w'], lay['art']['h']
KEY, GRID, LINE = (255, 0, 255, 255), (0x2A, 0x2A, 0x33, 255), (0xD0, 0x00, 0xD0, 255)
FUR, STRIPE = {'blank': ((0, 0, 0), (0, 0, 0)), 'moji': ((0xF2, 0x9A, 0x4A), (0xC2, 0x60, 0x2A)), 'mali': ((0xF6, 0xF1, 0xE8), (0xCF, 0xC5, 0xB4))}[cat]
INK, CREAM, EAR, COLLAR = (0x4A, 0x2A, 0x1C), (0xFF, 0xF7, 0xEC), (0xF6, 0xA6, 0xB2), (0xE5, 0x48, 0x4D)

CX, CY = 48, 46   # body centre while climbing (art pixels): the anchor of rows 1, 2 and 4
EDGE = 40         # art y of the top edge in row 3

def part(draw_fn):
    """One part on its own layer with a one-pixel outline, so parts in front read as separate shapes."""
    img = Image.new('RGBA', (AW, AH), (0, 0, 0, 0)); draw_fn(ImageDraw.Draw(img))
    a = img.split()[3]; ol = Image.new('RGBA', (AW, AH), (0, 0, 0, 0))
    for y in range(AH):
        for x in range(AW):
            if a.getpixel((x, y)) == 0 and any(0 <= x + dx < AW and 0 <= y + dy < AH and a.getpixel((x + dx, y + dy))
                                                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                ol.putpixel((x, y), INK + (255,))
    ol.alpha_composite(img); return ol

def limb(p0, p1, p2, paw, w=4):
    def f(d):
        d.line([p0, p1, p2], fill=FUR, width=w, joint='curve')
        d.ellipse([paw[0] - 2, paw[1] - 2, paw[0] + 2, paw[1] + 1], fill=CREAM)
    return part(f)

def tail(x0, y0, x1, y1, bend=2.0):
    pts = [(x0 + (x1 - x0) * t + bend * math.sin(t * math.pi), y0 + (y1 - y0) * t) for t in [i / 10 for i in range(11)]]
    def f(d):
        d.line(pts[:6], fill=FUR, width=4, joint='curve'); d.line(pts[5:], fill=FUR, width=3, joint='curve')
        for i in (3, 6, 9):
            x, y = pts[i]; d.line([(x - 1, y), (x + 1, y)], fill=STRIPE)
    return part(f)

def head(hx, hy, flick=False):
    def f(d):
        for s in (-1, 1):
            tip = (hx + s * 8, hy - 11) if not (flick and s == 1) else (hx + 10, hy - 8)
            d.polygon([(hx + s * 2, hy - 6), tip, (hx + s * 9, hy - 2)], fill=FUR)
            d.polygon([(hx + s * 4, hy - 5), (tip[0] - s, tip[1] + 3), (hx + s * 7, hy - 3)], fill=EAR)
        d.ellipse([hx - 9, hy - 7, hx + 9, hy + 7], fill=FUR)
        for dx in (-3, 0, 3): d.line([(hx + dx, hy - 6), (hx + dx, hy - 3 + (0 if dx else 1))], fill=STRIPE)
        d.line([(hx - 6, hy + 6), (hx + 6, hy + 6)], fill=COLLAR, width=2)
    return part(f)

def body(bx, by, sitting=False):
    def f(d):
        if sitting:
            d.ellipse([bx - 8, by - 9, bx + 8, by + 7], fill=FUR)
            for s in (-1, 1): d.ellipse([bx + s * 7 - 5, by + 1, bx + s * 7 + 5, by + 9], fill=FUR)
            for k in (-4, 0, 4): d.line([(bx - 1, by + k - 1), (bx - 6, by + k + 1)], fill=STRIPE); d.line([(bx + 1, by + k - 1), (bx + 6, by + k + 1)], fill=STRIPE)
        else:
            d.ellipse([bx - 7, by - 9, bx + 7, by + 3], fill=FUR)
            d.ellipse([bx - 8, by - 2, bx + 8, by + 12], fill=FUR)
            for k in (-6, -2, 2, 6): d.line([(bx - 1, by + k - 1), (bx - 6, by + k + 1)], fill=STRIPE); d.line([(bx + 1, by + k - 1), (bx + 6, by + k + 1)], fill=STRIPE)
    return part(f)

def haunch(x, y):
    return part(lambda d: d.ellipse([x - 3, y - 3, x + 3, y + 3], fill=FUR))

def stack(layers):
    img = Image.new('RGBA', (AW, AH), (0, 0, 0, 0))
    for l in layers: img.alpha_composite(l)
    return img

def climb_pose(s, tail_dx=3, flick=False):
    """s > 0: front-left and hind-right reach up; s < 0: the other pair."""
    bx, by = CX + round(s / 3), CY - round(abs(s) / 3)
    fl = limb((bx - 5, by - 6), (bx - 10, by - 9 - s / 2), (bx - 13, by - 19 - s), (bx - 13, by - 19 - s))
    fr = limb((bx + 5, by - 6), (bx + 10, by - 9 + s / 2), (bx + 13, by - 19 + s), (bx + 13, by - 19 + s))
    hl = limb((bx - 6, by + 8), (bx - 9, by + 12 + s / 2), (bx - 9, by + 17 + s), (bx - 9, by + 17 + s))
    hr = limb((bx + 6, by + 8), (bx + 9, by + 12 - s / 2), (bx + 9, by + 17 - s), (bx + 9, by + 17 - s))
    return stack([tail(bx, by + 12, bx + tail_dx, by + 30), hl, hr, body(bx, by), haunch(bx - 7, by + 9), haunch(bx + 7, by + 9),
                  head(bx, by - 16, flick), fl, fr])

def pull_pose(i):
    e = EDGE
    if i == 0:
        return stack([tail(CX, e + 26, CX + 4, e + 38), limb((CX - 6, e + 22), (CX - 8, e + 26), (CX - 8, e + 31), (CX - 8, e + 31)),
                      limb((CX + 6, e + 22), (CX + 8, e + 25), (CX + 9, e + 29), (CX + 9, e + 29)), body(CX, e + 14),
                      haunch(CX - 6, e + 22), haunch(CX + 6, e + 22),
                      limb((CX - 5, e + 8), (CX - 9, e + 3), (CX - 9, e - 1), (CX - 9, e - 1)),
                      limb((CX + 5, e + 8), (CX + 9, e + 3), (CX + 9, e - 1), (CX + 9, e - 1)), head(CX, e - 2)])
    if i == 1:
        return stack([tail(CX, e + 18, CX + 2, e + 34), limb((CX - 6, e + 14), (CX - 9, e + 18), (CX - 9, e + 23), (CX - 9, e + 23)),
                      limb((CX + 6, e + 14), (CX + 8, e + 16), (CX + 8, e + 19), (CX + 8, e + 19)), body(CX, e + 6),
                      haunch(CX - 6, e + 14), haunch(CX + 6, e + 14),
                      limb((CX - 5, e), (CX - 11, e - 4), (CX - 8, e - 1), (CX - 8, e - 1)),
                      limb((CX + 5, e), (CX + 11, e - 4), (CX + 8, e - 1), (CX + 8, e - 1)), head(CX, e - 10)])
    if i == 2:
        return stack([tail(CX, e + 6, CX - 2, e + 24), limb((CX - 6, e + 2), (CX - 8, e + 5), (CX - 8, e + 9), (CX - 8, e + 9)),
                      limb((CX + 6, e + 2), (CX + 8, e + 1), (CX + 9, e - 1), (CX + 9, e - 1)), body(CX, e - 6),
                      haunch(CX - 6, e + 2), haunch(CX + 6, e + 1),
                      limb((CX - 5, e - 12), (CX - 7, e - 6), (CX - 6, e - 1), (CX - 6, e - 1)),
                      limb((CX + 5, e - 12), (CX + 7, e - 6), (CX + 6, e - 1), (CX + 6, e - 1)), head(CX, e - 22)])
    return stack([tail(CX + 3, e - 3, CX + 5, e + 16, bend=3), body(CX, e - 10, sitting=True), head(CX, e - 25)])

rows = [[(climb_pose(3 * math.sin(2 * math.pi * i / 8)), None) for i in range(4)],
        [(climb_pose(3 * math.sin(2 * math.pi * i / 8)), None) for i in range(4, 8)],
        [(pull_pose(i), 'edge') for i in range(4)],
        [(climb_pose(0, tail_dx=d, flick=(i == 2)), None) for i, d in enumerate((-3, 0, 4, 1))]]

W, H = GAP + COLS * (AW * Q + GAP), GAP + len(rows) * (AH * Q + GAP)
sheet = Image.new('RGBA', (W, H), GRID)
for r, row in enumerate(rows):
    for c, (art, kind) in enumerate(row):
        cell = Image.new('RGBA', (AW * Q, AH * Q), KEY)
        if kind == 'edge': cell.paste(LINE, (0, EDGE * Q, AW * Q, EDGE * Q + 2))
        if cat != 'blank': cell.alpha_composite(art.resize((AW * Q, AH * Q), Image.NEAREST))
        sheet.paste(cell, (GAP + c * (AW * Q + GAP), GAP + r * (AH * Q + GAP)))
sheet.save(out)
print('wrote', out, sheet.size)
