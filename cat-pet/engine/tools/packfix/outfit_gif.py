"""Preview clip of the ready-made outfits, from the cells that "CatPet.Snapshots -- --outfits <dir> <pack>" writes.
usage: python3 -I outfit_gif.py <dir>/cells <out.gif> <out.png>"""
import sys
from PIL import Image, ImageDraw, ImageFont
cells, gif, png = sys.argv[1:4]
OUT = [('christmas', 'Christmas'), ('reindeer', 'Reindeer'), ('winter', 'Winter'), ('newyear', 'New Year'),
       ('spring', 'Flower'), ('ribbon', 'Ribbon'), ('royal', 'Royal'), ('none', 'No outfit')]
BG = ['#f6d9d5', '#d9ecdf', '#d6e4f7', '#e6defa', '#fbe0ea', '#f9e3ee', '#efdde4', '#e8e6e1']
Q, CW, CH, G, COLS = 3, 78, 66, 10, 4
W, H = COLS * (CW * Q + G) + G, 2 * (CH * Q + 30 + G) + G
F = ImageFont.truetype('/usr/share/fonts/opentype/inter/Inter-SemiBold.otf', 17)
# the scene: a walk (two loops), sitting with a meow, a paw at a toy, asleep
SCENE = [('walk', i % 12) for i in range(24)] + [('sit', i // 4 % 4) for i in range(8)] + [('meow', i // 3 % 4) for i in range(12)] \
    + [('bat', i // 3 % 4) for i in range(12)] + [('loaf', i // 4 % 4) for i in range(8)] + [('sleep', i // 5 % 4) for i in range(20)]
cache = {}
def cell(k, a, i):
    if (k, a, i) not in cache:
        cache[k, a, i] = Image.open(f'{cells}/{k}-{a}-{i}.png').convert('RGBA').crop((9, 4, 9 + CW, 4 + CH)).resize((CW * Q, CH * Q), 0)
    return cache[k, a, i]
def draw(at):
    im = Image.new('RGBA', (W, H), '#fffaf3'); d = ImageDraw.Draw(im)
    for n, (k, name) in enumerate(OUT):
        x, y = G + n % COLS * (CW * Q + G), G + n // COLS * (CH * Q + 30 + G)
        d.rounded_rectangle((x, y, x + CW * Q, y + CH * Q + 30), 14, fill=BG[n])
        d.line((x + 14, y + 59 * Q, x + CW * Q - 14, y + 59 * Q), fill='#c9b8b0', width=3)
        im.alpha_composite(cell(k, *at(n)), (x, y))
        d.text((x + CW * Q / 2, y + CH * Q + 12), name, font=F, fill='#3b2b2b', anchor='mm')
    return im.convert('RGB')
ims = [draw(lambda n, t=t: SCENE[t]) for t in range(len(SCENE))]
pal = ims[0].quantize(128, dither=0)
ims = [i.quantize(palette=pal, dither=0) for i in ims]
ims[0].save(gif, save_all=True, append_images=ims[1:], duration=75, loop=0, optimize=True)
POSE = [('sit', 0), ('walk', 3), ('sleep', 1), ('bat', 1), ('meow', 2), ('loaf', 0), ('stretch', 1), ('walk', 8)]
im = draw(lambda n: POSE[n]); im.resize((W * 2, H * 2), 0).save(png); print(len(ims), im.size)
