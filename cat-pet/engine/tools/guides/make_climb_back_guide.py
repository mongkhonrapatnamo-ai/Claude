"""Builds the straight-up climbing guide sheet (7-climb-back): the cat seen from behind, climbing up the face of a window.
usage: python3 -I make_climb_back_guide.py <guides-dir> <cat> <out.png>
There is no back view among the other guides, so this one draws a simple cat from shapes; the AI redraws it.
Rows 1-2: climbing straight up, 8 frames (diagonal leg pairs take turns). Row 3: pulling up over a top edge, 4 frames,
ending sitting on the edge. Row 4: holding on, 4 frames, the tail swaying. Cats: moji (orange tabby), mali (white)."""
import sys, json, math, os
from PIL import Image, ImageDraw

gdir, cat, out = sys.argv[1:4]
lay = json.load(open(os.path.join(gdir, 'layout.json')))
Q, GAP, COLS = lay['guide']['scale'], lay['guide']['gap'], lay['guide']['columns']
AW, AH = lay['art']['w'], lay['art']['h']
KEY, GRID, LINE = (255, 0, 255, 255), (0x2A, 0x2A, 0x33, 255), (0xD0, 0x00, 0xD0, 255)
COAT = {'moji': ((0xF2, 0x9A, 0x4A), (0xC2, 0x60, 0x2A)), 'mali': ((0xF6, 0xF1, 0xE8), (0xD8, 0xCF, 0xC0))}[cat]
INK, CREAM, EAR, COLLAR, BELL = (0x3B, 0x24, 0x18), (0xFF, 0xF7, 0xEC), (0xF6, 0xA6, 0xB2), (0xE5, 0x48, 0x4D), (0xF2, 0xC1, 0x4E)

CX, CY = 48, 44   # body centre while climbing (art pixels); the anchor of rows 1, 2 and 4
EDGE = 40         # art y of the top edge in row 3

def draw_cat(body, head, paws, tail_end, sitting=False):
    """body/head: centres; paws: four (x, y) in the order front-left, front-right, hind-left, hind-right."""
    img = Image.new('RGBA', (AW, AH), (0, 0, 0, 0)); d = ImageDraw.Draw(img)
    bx, by = body; hx, hy = head
    # tail: from the bottom of the body, a soft S down to tail_end
    tx0, ty0 = bx, by + (8 if sitting else 12)
    pts = [(tx0 + (tail_end[0] - tx0) * t + 2 * math.sin(t * math.pi * 1.5), ty0 + (tail_end[1] - ty0) * t) for t in [i / 8 for i in range(9)]]
    d.line(pts, fill=COAT[0], width=3)
    for i, (x, y) in enumerate(pts[2::2]): d.point((round(x), round(y)), fill=COAT[1])
    # legs: shoulders and hips to the paws
    joints = [(bx - 5, by - 7), (bx + 5, by - 7), (bx - 5, by + 7), (bx + 5, by + 7)]
    for (jx, jy), (px, py) in zip(joints, paws):
        d.line([(jx, jy), (px, py)], fill=COAT[0], width=4)
        d.ellipse([px - 2, py - 2, px + 2, py + 1], fill=CREAM)
    # body and its stripes across the back
    rx, ry = (10, 10) if sitting else (8, 13)
    d.ellipse([bx - rx, by - ry, bx + rx, by + ry], fill=COAT[0])
    for k in (-6, -1, 4, 9) if not sitting else (-4, 1, 6):
        d.line([(bx - rx + 2, by + k), (bx - 2, by + k + 1)], fill=COAT[1], width=1)
        d.line([(bx + 2, by + k + 1), (bx + rx - 2, by + k)], fill=COAT[1], width=1)
    # collar, head (back of the head), ears
    d.line([(hx - 6, hy + 6), (hx + 6, hy + 6)], fill=COLLAR, width=2)
    d.ellipse([hx - 8, hy - 7, hx + 8, hy + 7], fill=COAT[0])
    for s in (-1, 1):
        d.polygon([(hx + s * 3, hy - 5), (hx + s * 8, hy - 12), (hx + s * 8, hy - 2)], fill=COAT[0])
        d.polygon([(hx + s * 5, hy - 5), (hx + s * 7, hy - 9), (hx + s * 7, hy - 4)], fill=EAR)
    d.line([(hx - 3, hy - 4), (hx + 3, hy - 4)], fill=COAT[1]); d.line([(hx - 2, hy - 1), (hx + 2, hy - 1)], fill=COAT[1])
    # a one-pixel outline around everything
    a = img.split()[3].point(lambda v: 255 if v else 0)
    outl = Image.new('RGBA', (AW, AH), (0, 0, 0, 0))
    for y in range(AH):
        for x in range(AW):
            if a.getpixel((x, y)): continue
            if any(0 <= x + dx < AW and 0 <= y + dy < AH and a.getpixel((x + dx, y + dy)) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                outl.putpixel((x, y), INK + (255,))
    outl.alpha_composite(img)
    return outl

def climb(i, n=8):
    s = math.sin(2 * math.pi * i / n) * 3
    paws = [(CX - 10, CY - 15 - s), (CX + 10, CY - 15 + s), (CX - 9, CY + 13 + s), (CX + 9, CY + 13 - s)]
    return draw_cat((CX, CY - round(abs(s) / 3)), (CX, CY - 20 - round(abs(s) / 3)), paws, (CX + 3, CY + 30))

def hold(i):
    sway = (-4, -1, 3, -1)[i]
    paws = [(CX - 10, CY - 15), (CX + 10, CY - 15), (CX - 9, CY + 13), (CX + 9, CY + 13)]
    return draw_cat((CX, CY), (CX, CY - 20 + (1 if i == 2 else 0)), paws, (CX + sway, CY + 30))

pull = [
    draw_cat((CX, EDGE + 18), (CX, EDGE - 1), [(CX - 11, EDGE), (CX + 11, EDGE), (CX - 9, EDGE + 31), (CX + 9, EDGE + 30)], (CX + 4, EDGE + 37)),
    draw_cat((CX, EDGE + 10), (CX, EDGE - 9), [(CX - 9, EDGE), (CX + 9, EDGE), (CX - 8, EDGE + 25), (CX + 8, EDGE + 22)], (CX + 2, EDGE + 37)),
    draw_cat((CX, EDGE + 1), (CX, EDGE - 17), [(CX - 7, EDGE), (CX + 7, EDGE), (CX - 7, EDGE + 13), (CX + 8, EDGE + 9)], (CX - 2, EDGE + 32)),
    draw_cat((CX, EDGE - 9), (CX, EDGE - 26), [(CX - 6, EDGE - 1), (CX + 6, EDGE - 1), (CX - 9, EDGE - 1), (CX + 9, EDGE - 1)], (CX + 3, EDGE + 16), sitting=True),
]
rows = [[(climb(i), None) for i in range(4)], [(climb(i), None) for i in range(4, 8)], [(p, 'edge') for p in pull], [(hold(i), None) for i in range(4)]]

W, H = GAP + COLS * (AW * Q + GAP), GAP + len(rows) * (AH * Q + GAP)
sheet = Image.new('RGBA', (W, H), GRID)
for r, row in enumerate(rows):
    for c, (art, kind) in enumerate(row):
        cell = Image.new('RGBA', (AW * Q, AH * Q), KEY)
        if kind == 'edge': cell.paste(LINE, (0, EDGE * Q, AW * Q, EDGE * Q + 2))
        cell.alpha_composite(art.resize((AW * Q, AH * Q), Image.NEAREST))
        sheet.paste(cell, (GAP + c * (AW * Q + GAP), GAP + r * (AH * Q + GAP)))
sheet.save(out)
print('wrote', out, sheet.size)
