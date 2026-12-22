"""Builds the climbing guide sheet (6-climb) from a cat's 1-move and 4-play guide sheets.
usage: python3 -I make_climb_guide.py <guides-dir> <cat> <out.png>
Rows 1-2: climbing up a wall, 8 frames (the walk frames turned 90 degrees, paws on the wall line).
Row 3: pulling up over the top edge, 4 frames. Row 4: holding on to the wall, 4 frames (the idle frames turned)."""
import sys, json, math, os
from PIL import Image

gdir, cat, out = sys.argv[1:4]
lay = json.load(open(os.path.join(gdir, 'layout.json')))
Q, GAP, COLS = lay['guide']['scale'], lay['guide']['gap'], lay['guide']['columns']
AW, AH, AX, AY = lay['art']['w'], lay['art']['h'], lay['art']['anchorX'], lay['art']['anchorY']
KEY, GRID, LINE = (255, 0, 255, 255), (0x2A, 0x2A, 0x33, 255), (0xD0, 0x00, 0xD0, 255)

def art_cell(sheet, r, c):
    """One cell at art size (1 art pixel per pixel), with magenta and the ground line made clear."""
    g = Image.open(os.path.join(gdir, f'{cat}-{sheet}.png')).convert('RGBA')
    x0, y0 = GAP + c * (AW * Q + GAP), GAP + r * (AH * Q + GAP)
    a = Image.new('RGBA', (AW, AH), (0, 0, 0, 0))
    for y in range(AH):
        for x in range(AW):
            p = g.getpixel((x0 + x * Q + Q // 2, y0 + y * Q + Q // 2))
            if p[3] and p[:3] not in ((255, 0, 255), (208, 0, 208)): a.putpixel((x, y), p)
    return a

def turned(src, deg, ax, ay):
    """src turned deg degrees anticlockwise about its anchor, drawn into a new art cell with the anchor at (ax, ay)."""
    t = math.radians(deg); c, s = math.cos(t), math.sin(t)
    dst = Image.new('RGBA', (AW, AH), (0, 0, 0, 0))
    for oy in range(AH):
        for ox in range(AW):
            nx, ny = ox + .5 - ax, oy + .5 - ay
            dx, dy = nx * c - ny * s, nx * s + ny * c
            sx, sy = math.floor(dx + AX), math.floor(dy + AY)
            if 0 <= sx < AW and 0 <= sy < AH:
                p = src.getpixel((sx, sy))
                if p[3]: dst.putpixel((ox, oy), p)
    return dst

WALL = 62        # art x of the wall in rows 1, 2 and 4 (the paws touch it)
EDGE = 37        # art x of the wall in row 3
LEDGE = 48       # art y of the top edge in row 3 (higher than the usual ground line, so the climbing cat fits below it)
walk = [art_cell('1-move', i // 4, i % 4) for i in range(8)]
idle = [art_cell('1-move', 3, i) for i in range(4)]
crouch = art_cell('4-play', 0, 0)

rows = [
    [(turned(walk[i], 90, WALL, 40), 'wall') for i in range(4)],
    [(turned(walk[i], 90, WALL, 40), 'wall') for i in range(4, 8)],
    [(turned(walk[0], 90, EDGE, LEDGE + 4), 'edge'), (turned(walk[2], 55, EDGE + 1, LEDGE + 3), 'edge'),
     (turned(walk[4], 28, EDGE + 4, LEDGE + 2), 'edge'), (turned(crouch, 0, EDGE + 18, LEDGE), 'edge')],
    [(turned(idle[i], 90, WALL, 40), 'wall') for i in range(4)],
]

W, H = GAP + COLS * (AW * Q + GAP), GAP + len(rows) * (AH * Q + GAP)
sheet = Image.new('RGBA', (W, H), GRID)
for r, row in enumerate(rows):
    for c, (art, kind) in enumerate(row):
        x0, y0 = GAP + c * (AW * Q + GAP), GAP + r * (AH * Q + GAP)
        cell = Image.new('RGBA', (AW * Q, AH * Q), KEY)
        if kind == 'wall':
            cell.paste(LINE, ((WALL + 1) * Q, 0, (WALL + 1) * Q + 2, AH * Q))
        else:
            cell.paste(LINE, ((EDGE + 1) * Q, LEDGE * Q, (EDGE + 1) * Q + 2, AH * Q))
            cell.paste(LINE, ((EDGE + 1) * Q, LEDGE * Q, AW * Q, LEDGE * Q + 2))
        big = art.resize((AW * Q, AH * Q), Image.NEAREST)
        cell.alpha_composite(big)
        sheet.paste(cell, (x0, y0))
sheet.save(out)
print('wrote', out, sheet.size)
