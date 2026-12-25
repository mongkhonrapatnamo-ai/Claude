"""The home screen for the snowy-night clip: our own pixel icons, a clock and the status bar, painted block by block (4 px a block, like the town).
Usage: python3 -I night_home.py <outDir> <mewander-icon-32.png>
Writes page0/1/2@1.png and @2.png (icons with their names, the 2 is for close-ups), digits, dock and layout.json (where cats can stand, in dp)."""
import json, os, sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT, LOGO = sys.argv[1:3]
B, W, H, DP = 4, 1080, 1920, 2.625          # pixels per block, the picture, pixels per dp
N = 38                                      # blocks along an icon
F = '/usr/share/fonts/opentype/inter/Inter-%s.otf'
os.makedirs(OUT, exist_ok=True)

INK, CREAM, SNOW = '#1b2036', '#fff3dc', '#e9f1ff'


def rgb(h): return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))
def mix(a, b, t): a, b = rgb(a) if isinstance(a, str) else a, rgb(b) if isinstance(b, str) else b; return tuple(round(p + (q - p) * t) for p, q in zip(a, b))


BAYER = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5]


def tile(low, high):
    """A tile with round corners, three tones with a mesh between them, a light edge above and a dark one below."""
    m = Image.new('L', (N, N)); ImageDraw.Draw(m).rounded_rectangle((0, 0, N - 1, N - 1), 11, 255)
    im = Image.new('RGBA', (N, N)); px = im.load(); mk = m.load()
    for y in range(N):
        for x in range(N):
            if mk[x, y] < 128: continue
            t = 1 - (y + x * .25) / (N * 1.15); q = min(3, max(0, int(t * 3 + BAYER[(y & 3) * 4 + (x & 3)] / 16)))
            c = mix(low, high, q / 3)
            if y == 0 or mk[x, y - 1] < 128: c = mix(c, '#ffffff', .45)
            elif y == N - 1 or mk[x, y + 1] < 128: c = mix(c, INK, .55)
            elif x == 0 or mk[x - 1, y] < 128: c = mix(c, '#ffffff', .2)
            elif x == N - 1 or mk[x + 1, y] < 128: c = mix(c, INK, .3)
            px[x, y] = c + (255,)
    return im


def shade(im, art):
    """Puts a drawing on the tile with a dark outline and a shadow one block below."""
    a = art.getchannel('A').point(lambda v: 255 if v > 127 else 0)
    ring = Image.new('L', a.size)
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)): ring.paste(255, (dx, dy), a)
    low = Image.new('L', a.size); low.paste(255, (1, 2), a); low.paste(255, (0, 2), a)
    im.paste(Image.new('RGBA', a.size, (0, 0, 0, 255)), (0, 0), Image.composite(low.point(lambda v: 70 if v else 0), Image.new('L', a.size), im.getchannel('A')))
    im.paste(rgb(INK) + (255,), (0, 0), ring); im.paste(art, (0, 0), a)
    return im


def new(): a = Image.new('RGBA', (N, N)); return a, ImageDraw.Draw(a)
def rows(d, x, y, art, colours):
    for j, line in enumerate(art):
        for i, ch in enumerate(line):
            if ch in colours: d.point((x + i, y + j), colours[ch])


def camera():
    a, d = new(); d.rectangle((6, 13, 31, 29), CREAM); d.rectangle((13, 9, 23, 13), CREAM); d.rectangle((6, 26, 31, 29), '#e4c9a4'); d.rectangle((8, 11, 11, 12), '#e2555a')
    d.rectangle((6, 17, 31, 18), '#f3dcb8'); d.ellipse((11, 12, 26, 27), '#2b3350'); d.ellipse((13, 14, 24, 25), '#f2b23f'); d.ellipse((14, 15, 23, 22), '#ffd066'); d.rectangle((18, 14, 19, 25), INK); d.rectangle((17, 16, 20, 23), INK); d.rectangle((15, 16, 16, 17), '#fffbe8'); d.rectangle((27, 15, 29, 16), '#9fd8ff')
    return shade(tile('#8e3a52', '#e8776f'), a)


def gallery():
    a, d = new(); d.rectangle((6, 8, 31, 30), CREAM); d.rectangle((8, 10, 29, 28), '#22305f'); d.rectangle((8, 16, 29, 28), '#33508c'); d.rectangle((8, 21, 29, 28), '#1c4a78'); d.ellipse((20, 11, 25, 16), '#fff0b8'); d.rectangle((22, 11, 25, 13), '#22305f')
    d.polygon([(8, 22), (14, 14), (19, 21), (22, 18), (29, 22)], '#51659c'); d.polygon([(12, 17), (14, 14), (16, 17)], SNOW); d.line((10, 25, 14, 25), '#8fc3e8'); d.line((18, 24, 24, 24), '#ffe9a8'); d.line((20, 26, 23, 26), '#ffe9a8'); [d.point(p, '#ffffff') for p in ((10, 12), (16, 11), (27, 18), (12, 14))]
    return shade(tile('#2f6f6a', '#69b79b'), a)


def music():
    a, d = new(); d.rectangle((14, 8, 28, 12), CREAM); d.rectangle((14, 8, 16, 26), CREAM); d.rectangle((26, 8, 28, 23), CREAM); d.rectangle((14, 12, 28, 13), '#e4c9a4'); d.ellipse((8, 23, 16, 30), CREAM); d.ellipse((20, 20, 28, 27), CREAM); d.rectangle((10, 25, 12, 26), '#ffffff'); d.rectangle((22, 22, 24, 23), '#ffffff')
    return shade(tile('#5a3a86', '#b276c9'), a)


def weather():
    a, d = new(); d.ellipse((18, 6, 29, 17), '#ffd066'); d.ellipse((20, 8, 25, 13), '#ffe9a8')
    for box in ((6, 14, 17, 24), (12, 10, 25, 23), (20, 14, 31, 24)): d.ellipse(box, SNOW)
    d.rectangle((9, 20, 28, 24), '#c4d6f2'); [d.rectangle((x, y, x + 1, y + 1), '#ffffff') for x, y in ((10, 27), (16, 30), (21, 27), (27, 30), (13, 32))]
    return shade(tile('#2b5b9e', '#73b5e6'), a)


def calendar():
    a, d = new(); d.rectangle((7, 8, 30, 31), CREAM); d.rectangle((7, 8, 30, 14), '#e2555a'); d.rectangle((7, 13, 30, 14), '#b53a4a'); d.rectangle((7, 30, 30, 31), '#e4c9a4'); [d.rectangle((x, 6, x + 2, 11), '#c9d3e8') for x in (12, 23)]
    rows(d, 11, 17, ['xxxxxx.xxxxxxx', 'xxxxxx.xxxxxxx', '....xx.xx.....', '....xx.xx.....', 'xxxxxx.xxxxxx.', 'xxxxxx.xxxxxxx', 'xx..........xx', 'xx......xx..xx', 'xxxxxx.xxxxxxx', 'xxxxxx..xxxxx.'], {'x': '#3a3558'})
    return shade(tile('#3d4a7c', '#8a9bd6'), a)


def notes():
    a, d = new(); d.rectangle((8, 7, 27, 31), CREAM); d.rectangle((8, 7, 10, 31), '#f0a35c'); [d.line((13, y, 24, y), '#c8b592') for y in (12, 16, 20)]
    [d.rectangle(b, '#8c6a78') for b in ((14, 25, 17, 27), (13, 23, 13, 24), (15, 22, 16, 23), (18, 23, 18, 24))]                    # a paw
    d.polygon([(30, 9), (33, 12), (22, 25), (19, 26), (20, 22)], '#ffd066'); d.polygon([(30, 9), (33, 12), (31, 14), (28, 11)], '#e2555a'); d.point((19, 26), INK); d.point((20, 25), INK)
    return shade(tile('#9a5a2f', '#f0b25c'), a)


def maps():
    a, d = new()
    for i, (x0, x1, y) in enumerate(((5, 13, 10), (14, 22, 13), (23, 32, 10))): d.rectangle((x0, y, x1, y + 19), ('#bfe3a5', '#a3d08e')[i % 2])
    d.line((5, 22, 13, 18), '#6db4e8', 3); d.line((13, 20, 23, 27), '#6db4e8', 3); d.line((23, 25, 32, 21), '#6db4e8', 3); d.line((8, 28, 19, 16), CREAM, 1); d.line((19, 16, 31, 14), CREAM, 1)
    d.ellipse((18, 6, 27, 15), '#e2555a'); d.polygon([(19, 13), (26, 13), (22, 20), (23, 20)], '#e2555a'); d.rectangle((21, 9, 24, 12), '#ffffff')
    return shade(tile('#2f6a4c', '#7cc57c'), a)


def games():
    a, d = new(); d.rounded_rectangle((5, 12, 32, 26), 6, '#dfe6f7'); d.ellipse((4, 17, 14, 30), '#dfe6f7'); d.ellipse((23, 17, 33, 30), '#dfe6f7'); d.rectangle((14, 25, 23, 30), (0, 0, 0, 0)); d.rectangle((9, 24, 28, 24), '#b8c4e2')
    d.rectangle((9, 17, 15, 19), '#3a4468'); d.rectangle((11, 15, 13, 21), '#3a4468'); [d.rectangle((x, y, x + 1, y + 1), c) for x, y, c in ((24, 14, '#ffd066'), (27, 17, '#e2555a'), (21, 17, '#69b79b'), (24, 20, '#6db4e8'))]; d.rectangle((17, 15, 19, 15), '#8a9bd6')
    return shade(tile('#a03c4e', '#f08b78'), a)


def phone():
    a, d = new()
    for k in range(25): u = k / 24; x, y = 10 + 4 * u + 12 * u * u, 13 + 12 * u + 3 * u * (1 - u) * 4; d.ellipse((x - 2.5, y - 2.5, x + 2.5, y + 2.5), CREAM)
    d.polygon([(6, 11), (12, 7), (16, 13), (10, 17)], CREAM); d.polygon([(21, 25), (25, 20), (32, 24), (27, 30)], CREAM); d.line((8, 11, 11, 9), '#ffffff'); d.line((22, 28, 26, 29), '#e4c9a4')
    [d.arc((17 - r, 15 - r, 23 + r, 21 + r), 280, 350, '#ffd066', 2) for r in (1, 5)]
    return shade(tile('#2a7a5c', '#6bd09a'), a)


def chat():
    a, d = new(); d.rounded_rectangle((6, 8, 31, 25), 5, CREAM); d.polygon([(10, 24), (17, 24), (10, 31)], CREAM); d.rectangle((9, 24, 28, 25), '#e4c9a4')
    [d.rectangle(b, '#4a78c8') for b in ((16, 17, 21, 21), (13, 14, 14, 16), (16, 12, 17, 14), (20, 12, 21, 14), (23, 14, 24, 16))]
    return shade(tile('#2f58a8', '#6fa6ee'), a)


def web():
    a, d = new(); d.ellipse((6, 7, 28, 29), '#f28ba0'); d.ellipse((8, 9, 24, 23), '#ffa9b6'); [d.arc(b, s, e, '#c45a78') for b, s, e in (((-2, 7, 20, 31), 300, 60), ((3, 5, 27, 30), 295, 65), ((6, 0, 30, 18), 20, 150), ((4, 4, 32, 24), 25, 150), ((8, 10, 34, 34), 150, 250))]
    d.line((22, 28, 27, 31), '#f28ba0', 2); d.line((27, 31, 33, 29), '#f28ba0', 2); d.point((33, 27), '#f28ba0')
    return shade(tile('#5a4030', '#c59a6e'), a)


def tuna():
    a, d = new(); d.rectangle((6, 15, 31, 28), '#d6dfef'); d.ellipse((6, 23, 31, 33), '#d6dfef'); d.rectangle((6, 18, 31, 27), '#3f86c8'); d.ellipse((6, 22, 31, 31), '#3f86c8'); d.ellipse((6, 9, 31, 20), '#f3f6fc'); d.ellipse((9, 11, 28, 18), '#aab7d0'); d.ellipse((11, 12, 26, 17), '#f0a77e')
    d.ellipse((12, 21, 22, 27), CREAM); d.polygon([(21, 24), (26, 21), (26, 27)], CREAM); d.point((15, 23), INK)
    return shade(tile('#30406e', '#7e93c8'), a)


def clock():
    a, d = new(); d.polygon([(8, 14), (9, 5), (16, 9)], '#ffd066'); d.polygon([(29, 14), (28, 5), (21, 9)], '#ffd066'); d.ellipse((7, 8, 30, 31), '#ffd066'); d.ellipse((10, 11, 27, 28), CREAM); d.line((18, 19, 18, 13), '#3a3558', 2); d.line((18, 19, 23, 21), '#e2555a', 2); [d.point(p, '#8c6a78') for p in ((18, 12), (19, 27), (11, 19), (26, 19))]; d.rectangle((10, 30, 12, 32), '#c98f2f'); d.rectangle((25, 30, 27, 32), '#c98f2f')
    return shade(tile('#3a3a6e', '#7d78c4'), a)


def gear():
    a, d = new(); c = '#cfd8ea'; [d.rectangle(b, c) for b in ((16, 5, 21, 32), (5, 16, 32, 21))]; d.polygon([(9, 7), (30, 28), (28, 30), (7, 9)], c); d.polygon([(28, 7), (30, 9), (9, 30), (7, 28)], c); d.ellipse((9, 9, 28, 28), c); d.ellipse((11, 11, 24, 22), '#e9f0fc'); d.ellipse((14, 14, 23, 23), '#4b5678')
    return shade(tile('#3f4964', '#8794b4'), a)


def mail():
    a, d = new(); d.rectangle((5, 10, 32, 28), CREAM); d.polygon([(5, 10), (32, 10), (19, 21), (18, 21)], '#f7dfb6'); d.line((5, 10, 18, 21), '#c8a878'); d.line((32, 10, 19, 21), '#c8a878'); d.ellipse((14, 16, 23, 25), '#e2555a'); rows(d, 16, 18, ['.x..x.', 'xxxxxx', 'xxxxxx', '.xxxx.', '..xx..'], {'x': CREAM})
    return shade(tile('#2d6a8a', '#74c0d8'), a)


def logo():
    im = tile('#2f8f8c', '#57b8ac'); art = Image.open(LOGO).convert('RGBA').crop((2, 2, 30, 31)); big = Image.new('RGBA', (N, N)); big.paste(art, (5, 6)); px = big.load()
    for y in range(N):
        for x in range(N):
            r, g, b, q = px[x, y]
            if q < 128 or (g > r + 25 and b > r + 25): px[x, y] = (0, 0, 0, 0)           # its own sea-green ground
    im.paste(big, (0, 0), big); return im


ICONS = dict(camera=(camera, 'Camera'), gallery=(gallery, 'Gallery'), music=(music, 'Music'), mewander=(logo, 'Mewander'), calendar=(calendar, 'Calendar'), notes=(notes, 'Notes'), games=(games, 'Games'), weather=(weather, 'Weather'),
             phone=(phone, ''), chat=(chat, ''), web=(web, ''), tuna=(tuna, ''), maps=(maps, 'Maps'), clock=(clock, 'Clock'), gear=(gear, 'Settings'), mail=(mail, 'Mail'))
ART = {k: f() for k, (f, _) in ICONS.items()}

# Where things are, in blocks from the top left. The page is 270 x 480 blocks, the ground line at 448.
COL = [21, 84, 148, 211]
PAGES = [
    [('camera', COL[0], 104), ('gallery', COL[1], 104), ('music', COL[2], 104), ('mewander', COL[3], 104), ('calendar', COL[0], 166), ('notes', COL[1], 166), ('games', COL[2], 166)],
    [('weather', COL[0], 104), ('maps', COL[1], 104), ('mail', COL[3], 104), ('clock', COL[0], 166), ('gear', COL[2], 166), ('gallery', COL[3], 166)],
]
DOCK = [('phone', COL[0], 392), ('chat', COL[1], 392), ('web', COL[2], 392), ('tuna', COL[3], 392)]


def words(size, z, text, x, y, font='Medium', anchor='mm', shadow=True, fill=(255, 255, 255, 255)):
    im = Image.new('RGBA', size); f = ImageFont.truetype(F % font, round(x[2] * z)); p = (x[0] * z, y * z)
    if shadow: s = Image.new('RGBA', size); ImageDraw.Draw(s).text((p[0], p[1] + 2 * z), text, (6, 10, 28, 190), f, anchor); im = s.filter(ImageFilter.GaussianBlur(3 * z))
    ImageDraw.Draw(im).text(p, text, fill, f, anchor); return im


def layer(items, z, named=True):
    im = Image.new('RGBA', (W * z, H * z))
    for name, x, y in items:
        art = ART[name].resize((N * B * z, N * B * z), Image.NEAREST); im.alpha_composite(art, (x * B * z, y * B * z))
        label = ICONS[name][1]
        if named and label: im.alpha_composite(words(im.size, z, label, ((x + N / 2) * B, 0, 32), (y + N) * B + 32))
    return im


for z in (1, 2):
    for i, page in enumerate(PAGES): layer(page, z).save(f'{OUT}/page{i}@{z}.png', compress_level=1)
    layer(DOCK, z).save(f'{OUT}/dock@{z}.png', compress_level=1)

# The digits of the clock: five by nine squares of three blocks, cut like ice.
GLYPH = {'0': '01110 11011 11011 11011 11011 11011 01110', '1': '00110 01110 00110 00110 00110 00110 01111', '2': '01110 11011 00011 00110 01100 11000 11111', '3': '11110 00011 00011 01110 00011 00011 11110', '4': '00011 00111 01111 11011 11111 00011 00011',
         '5': '11111 11000 11110 00011 00011 11011 01110', '6': '01110 11000 11110 11011 11011 11011 01110', '7': '11111 00011 00011 00110 00110 01100 01100', '8': '01110 11011 11011 01110 11011 11011 01110', '9': '01110 11011 11011 11011 01111 00011 01110', ':': '000 010 010 000 010 010 000'}
Q = 5                                       # blocks along a square
for ch, art in GLYPH.items():
    lines = art.split(); w = len(lines[0]) * Q; im = Image.new('RGBA', (w + 2, 7 * Q + 3)); px = im.load(); on = lambda x, y: 0 <= y < 7 * Q and 0 <= x < w and lines[y // Q][x // Q] == '1'
    for y in range(7 * Q):
        for x in range(w):
            if not on(x, y): continue
            c = mix('#ffffff', '#cfe0fb', min(1, max(0, round((y / (7 * Q) + (BAYER[(y & 3) * 4 + (x & 3)] / 16 - .5) * .35) * 3) / 3)))
            if not on(x, y + 1): c = mix(c, '#6f86bf', .6)
            elif not on(x + 1, y): c = mix(c, '#8ba2d6', .5)
            px[x, y] = c + (255,)
    for y in range(7 * Q + 3):
        for x in range(w + 2):
            if px[x, y][3] == 0 and (on(x - 1, y - 2) or on(x, y - 2)): px[x, y] = (10, 16, 40, 120)
    im.save(f"{OUT}/d{'c' if ch == ':' else ch}.png")

# The words that change with the clock: the status bar's time, how full the battery still is, and the date under the big digits.
for z in (1, 2):
    bar = Image.new('RGBA', (W * z, 84 * z)); d = ImageDraw.Draw(bar); white = (255, 255, 255, 235); X = lambda *v: tuple(round(q * z) for q in v)
    for i, h in enumerate((9, 15, 21, 27)): d.rounded_rectangle(X(856 + i * 10, 58 - h, 862 + i * 10, 58), 2 * z, white)
    for r in (30, 20, 9): d.arc(X(925 - r, 59 - r, 925 + r, 59 + r), 226, 314, white, 5 * z)
    for full in range(70, 96):
        b = bar.copy(); d = ImageDraw.Draw(b)
        d.rounded_rectangle(X(972, 33, 1028, 59), 8 * z, (255, 255, 255, 90)); d.rounded_rectangle(X(972, 33, 972 + 56 * full / 100, 59), 8 * z, white); d.rounded_rectangle(X(1031, 41, 1035, 51), 2 * z, white)
        d.text(X(994, 46), str(full), (30, 36, 60, 255), ImageFont.truetype(F % 'Bold', 22 * z), 'mm'); b.save(f'{OUT}/bar{full}@{z}.png')
    for m in range(24 * 60):
        if m < 17 * 60 + 20 and m > 30: continue
        t = f'{m // 60:02d}:{m % 60:02d}'; im = Image.new('RGBA', (120 * z, 44 * z)); ImageDraw.Draw(im).text((0, 22 * z), t, white, ImageFont.truetype(F % 'SemiBold', 33 * z), 'lm'); im.save(f'{OUT}/t{m // 60:02d}{m % 60:02d}@{z}.png', compress_level=1)
    for day, name in ((25, 'Friday'), (26, 'Saturday')): words((700 * z, 60 * z), z, f'{name}, December {day}', (4, 0, 38), 26, 'SemiBold', 'lm').save(f'{OUT}/date{day}@{z}.png')

dp = B / DP
spot = lambda n, x, y: dict(id=n, x0=round(x * dp, 2), y=round(y * dp, 2), x1=round((x + N) * dp, 2))
json.dump(dict(pages=[[spot(*q) for q in p] for p in PAGES], dock=[spot(*q) for q in DOCK], clock=dict(x=21, y=32, q=Q)), open(f'{OUT}/layout.json', 'w'))
if len(sys.argv) > 3:
    sheet = Image.new('RGBA', (N * 8 * B + 200, N * 2 * B + 80), (34, 46, 88, 255))
    for i, im in enumerate(ART.values()): sheet.alpha_composite(im.resize((N * B, N * B), Image.NEAREST), (20 + i % 8 * (N * B + 20), 20 + i // 8 * (N * B + 20)))
    sheet.save(sys.argv[3])
