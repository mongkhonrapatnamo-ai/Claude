"""Draws the Mewander logo: a pixel-art cat peeking over a window, plus the word mark.
Usage (from cat-pet/engine):  python3 -I tools/brand/make_logo.py <fonts-dir> <out-dir>
<fonts-dir> holds two free fonts (SIL Open Font License) from the google/fonts repository on GitHub:
  Fredoka[wdth,wght].ttf  (ofl/fredoka)   for the word "Mewander" and the English line
  Mitr-Medium.ttf         (ofl/mitr)      for the Thai line
The fonts are only used to draw the pictures; they are not stored in this repo.
Writes mewander-icon-<size>.png (16-1024), mewander.ico, mewander-logo*.png and mewander-brand.png.
The lock-ups carry the English line; the same files ending in -th carry the Thai line."""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

FONTS, OUT = sys.argv[1:3]
os.makedirs(OUT, exist_ok=True)

# ------------------------------------------------------------------ colours
INK = (59, 38, 30)          # outline and dark text
ORANGE = (232, 120, 48)     # "Mew" and highlights
TEAL_TOP, TEAL_BOTTOM = (58, 176, 168), (30, 110, 118)
SOFT = (138, 106, 85)       # second line of text
CREAM = (255, 250, 242)
C = dict(out=INK, fur=(242, 146, 64), fur2=(214, 104, 40), cream=(255, 244, 226), pink=(244, 150, 160),
         blush=(250, 166, 150), eye=(40, 28, 24), hi=(255, 255, 255), win=(255, 250, 242), bar=(255, 196, 120))


# ------------------------------------------------------------------ the icon, drawn on a 32, 24 or 16 pixel grid
def _in_round_rect(x, y, n, r):
    cx, cy = min(max(x, r), n - r), min(max(y, r), n - r)
    return (x - cx) ** 2 + (y - cy) ** 2 <= r * r + 1e-9


def _in_tri(px, py, a, b, c):
    def s(p, q, r): return (p[0] - r[0]) * (q[1] - r[1]) - (q[0] - r[0]) * (p[1] - r[1])
    d1, d2, d3 = s((px, py), a, b), s((px, py), b, c), s((px, py), c, a)
    return not ((d1 < 0 or d2 < 0 or d3 < 0) and (d1 > 0 or d2 > 0 or d3 > 0))


def _in_ell(px, py, cx, cy, rx, ry):
    return ((px - cx) / rx) ** 2 + ((py - cy) / ry) ** 2 <= 1


# Face details per grid size, in that grid's pixels: tabby marks, eyes with a white glint, nose, mouth, cheeks.
FACE = {
    32: {'fur2': [(15, 8), (16, 8), (15, 9), (16, 9), (12, 9), (19, 9), (12, 10), (19, 10), (7, 15), (24, 15), (7, 17), (24, 17)],
         'eye': [(x, y) for ex in (11, 19) for x in (ex, ex + 1) for y in (13, 14, 15)],
         'hi': [(11, 13), (19, 13)], 'pink': [(15, 17), (16, 17)], 'out': [(14, 18), (17, 18), (15, 19), (16, 19)],
         'blush': [(9, 17), (10, 17), (21, 17), (22, 17)]},
    24: {'fur2': [(11, 6), (12, 6), (11, 7), (12, 7)],
         'eye': [(8, 10), (9, 10), (8, 11), (9, 11), (14, 10), (15, 10), (14, 11), (15, 11)],
         'hi': [(8, 10), (14, 10)], 'pink': [(11, 13), (12, 13)], 'out': [(11, 14), (12, 14)], 'blush': [(6, 13), (17, 13)]},
    16: {'eye': [(5, 8), (5, 9), (10, 8), (10, 9)], 'pink': [(7, 10), (8, 10)], 'fur2': [(7, 5), (8, 5)]},
}


def icon(n):
    """The icon on an n×n grid (n = 32, 24 or 16). At 16 only the head is drawn, so it still reads in a tray."""
    k = 32 / n                       # shapes are laid out in 32-grid units
    window = n > 16
    hy = 15.4 + (0 if window else 4.2)
    img = np.zeros((n, n, 4), np.uint8)

    def at(x, y): return (x + .5) * k, (y + .5) * k

    def put(x, y, name):
        if 0 <= x < n and 0 <= y < n and img[y, x, 3]:
            img[y, x] = (*C[name], 255)

    for y in range(n):
        t = y / (n - 1)
        col = tuple(int(TEAL_TOP[i] + (TEAL_BOTTOM[i] - TEAL_TOP[i]) * t) for i in range(3))
        for x in range(n):
            if _in_round_rect(x + .5, y + .5, n, 7.2 / k):
                img[y, x] = (*col, 255)
    cat = np.zeros((n, n), bool)
    paws = np.zeros((n, n), bool)
    for y in range(n):
        for x in range(n):
            X, Y = at(x, y)
            cat[y, x] = ((window and _in_ell(X, Y, 16, hy + 7.2, 4.6, 3.2)) or _in_ell(X, Y, 16, hy, 9.6, 7.6)
                         or _in_tri(X, Y, (6.6, hy - 3.2), (8.4, hy - 12), (14.2, hy - 6.4))
                         or _in_tri(X, Y, (25.4, hy - 3.2), (23.6, hy - 12), (17.8, hy - 6.4)))
            paws[y, x] = window and (_in_ell(X, Y, 11, 23.6, 2.7, 1.9) or _in_ell(X, Y, 21, 23.6, 2.7, 1.9))

    def outline(m):
        o = np.zeros_like(m)
        for y in range(n):
            for x in range(n):
                if not m[y, x] and any(0 <= x + dx < n and 0 <= y + dy < n and m[y + dy, x + dx]
                                       for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                    o[y, x] = True
        return o

    edge = outline(cat)
    for y in range(n):
        for x in range(n):
            if edge[y, x]: put(x, y, 'out')
            if cat[y, x]:
                X, Y = at(x, y)
                c = 'fur'
                if Y > hy + 2.2 and (_in_ell(X, Y, 16, hy + 5, 5.8, 3.6) or Y > hy + 6.5): c = 'cream'
                if (_in_tri(X, Y, (8.1, hy - 4.6), (8.9, hy - 9.8), (12.4, hy - 6.6))
                        or _in_tri(X, Y, (23.9, hy - 4.6), (23.1, hy - 9.8), (19.6, hy - 6.6))): c = 'pink'
                put(x, y, c)
    for name, pts in FACE[n].items():
        for x, y in pts: put(x, y, name)
    if window:
        wy, side = int(round(24 / k)), int(3 / k)
        for y in range(wy, n):
            for x in range(side, n - side):
                if y == wy or x in (side, n - side - 1): put(x, y, 'out')
                elif y <= wy + max(1, int(2 / k)): put(x, y, 'bar')
                else: put(x, y, 'win')
        pe = outline(paws)
        for y in range(n):
            for x in range(n):
                if pe[y, x] and y <= wy: put(x, y, 'out')
                if paws[y, x]: put(x, y, 'cream')
    return Image.fromarray(img, 'RGBA')


GRIDS = {n: icon(n) for n in (16, 24, 32)}


def icon_png(size):
    """Each size uses the grid that divides it, scaled with hard pixel edges."""
    for n in (32, 24, 16):
        if size % n == 0 and (size >= 32 or size == n):
            return GRIDS[n].resize((size, size), Image.NEAREST)
    return GRIDS[32].resize((size, size), Image.LANCZOS)


# ------------------------------------------------------------------ the word mark and lock-ups
def fredoka(px, weight=600):
    f = ImageFont.truetype(os.path.join(FONTS, 'Fredoka[wdth,wght].ttf'), px)
    f.set_variation_by_axes([weight, 100])   # weight, width
    return f


def thai(px):
    return ImageFont.truetype(os.path.join(FONTS, 'Mitr-Medium.ttf'), px)


def wordmark(px, dark=False):
    """'Mew' in orange, 'ander' in dark brown (or light colours for a dark background). Drawn 4× and scaled down."""
    c1, c2 = ((255, 170, 100), (255, 244, 230)) if dark else (ORANGE, INK)
    f = fredoka(px * 4)
    probe = ImageDraw.Draw(Image.new('L', (1, 1)))
    w = int(probe.textlength('Mewander', font=f)) + px * 8
    img = Image.new('RGBA', (w, px * 8), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.text((px * 2, px * 2), 'Mew', font=f, fill=c1)
    d.text((px * 2 + d.textlength('Mew', font=f), px * 2), 'ander', font=f, fill=c2)
    img = img.crop(img.getbbox())
    return img.resize((img.width // 4, img.height // 4), Image.LANCZOS)


TAGLINE = {'en': 'A cat that wanders your screen', 'th': 'แมวเดินเล่นบนจอคอม'}


def tagline_font(px, lang):
    """English in Fredoka; Thai in Mitr, drawn a little bigger so both lines look the same size."""
    return fredoka(int(px * .92), 500) if lang == 'en' else thai(px)


def text_img(text, font, fill):
    probe = ImageDraw.Draw(Image.new('L', (1, 1)))
    l, t, r, b = probe.textbbox((0, 0), text, font=font)
    img = Image.new('RGBA', (r - l + 8, b - t + 8), (0, 0, 0, 0))
    ImageDraw.Draw(img).text((4 - l, 4 - t), text, font=font, fill=fill)
    return img


def lockup_row(icon_px=256, dark=False, tagline=True, lang='en'):
    ic = icon_png(icon_px)
    wm = wordmark(int(icon_px * .62), dark)
    tl = text_img(TAGLINE[lang], tagline_font(int(icon_px * .2), lang), (220, 200, 185) if dark else SOFT) if tagline else None
    gap = int(icon_px * .2)
    text_h = wm.height + (int(icon_px * .08) + tl.height if tl else 0)
    w = ic.width + gap + max(wm.width, tl.width if tl else 0)
    h = max(ic.height, text_h)
    img = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    img.alpha_composite(ic, (0, (h - ic.height) // 2))
    y = (h - text_h) // 2
    img.alpha_composite(wm, (ic.width + gap, y))
    if tl: img.alpha_composite(tl, (ic.width + gap + int(icon_px * .02), y + wm.height + int(icon_px * .08)))
    return img


def lockup_stack(icon_px=384, dark=False, lang='en'):
    ic = icon_png(icon_px)
    wm = wordmark(int(icon_px * .42), dark)
    tl = text_img(TAGLINE[lang], tagline_font(int(icon_px * .13), lang), (220, 200, 185) if dark else SOFT)
    g1, g2 = int(icon_px * .12), int(icon_px * .06)
    w = max(ic.width, wm.width, tl.width)
    h = ic.height + g1 + wm.height + g2 + tl.height
    img = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    img.alpha_composite(ic, ((w - ic.width) // 2, 0))
    img.alpha_composite(wm, ((w - wm.width) // 2, ic.height + g1))
    img.alpha_composite(tl, ((w - tl.width) // 2, ic.height + g1 + wm.height + g2))
    return img


def pad(img, p):
    out = Image.new('RGBA', (img.width + 2 * p, img.height + 2 * p), (0, 0, 0, 0))
    out.alpha_composite(img, (p, p))
    return out


# ------------------------------------------------------------------ files
SIZES = [16, 24, 32, 48, 64, 128, 256, 512, 1024]
for s in SIZES:
    icon_png(s).save(os.path.join(OUT, f'mewander-icon-{s}.png'))
ico_sizes = [16, 24, 32, 48, 64, 128, 256]
icon_png(256).save(os.path.join(OUT, 'mewander.ico'), sizes=[(s, s) for s in ico_sizes],
                   append_images=[icon_png(s) for s in ico_sizes if s != 256])
for lang, end in (('en', ''), ('th', '-th')):
    pad(lockup_row(256, lang=lang), 24).save(os.path.join(OUT, f'mewander-logo{end}.png'))
    pad(lockup_row(256, dark=True, lang=lang), 24).save(os.path.join(OUT, f'mewander-logo-dark{end}.png'))
    pad(lockup_stack(384, lang=lang), 24).save(os.path.join(OUT, f'mewander-logo-stacked{end}.png'))
pad(wordmark(160), 16).save(os.path.join(OUT, 'mewander-wordmark.png'))

# A one-page look at everything, on light and dark backgrounds.
sheet = Image.new('RGBA', (1800, 1500), CREAM + (255,))
d = ImageDraw.Draw(sheet)
sheet.alpha_composite(lockup_row(224), (80, 70))
dark = Image.new('RGBA', (1640, 330), (36, 28, 24, 255))
dark.alpha_composite(lockup_row(224, dark=True), (60, 55))
sheet.alpha_composite(dark, (80, 370))
x = 80
for s in (16, 24, 32, 48, 64, 128, 256):
    sheet.alpha_composite(icon_png(s), (x, 980 - s))
    d.text((x + s / 2, 1000), f'{s}', font=fredoka(26, 500), fill=SOFT, anchor='mt')
    x += s + 60
bar = Image.new('RGBA', (560, 64), (32, 32, 36, 255))
for i, s in enumerate((16, 24, 32)):
    bar.alpha_composite(icon_png(s), (40 + i * 70, (64 - s) // 2))
sheet.alpha_composite(bar, (1160, 900))
d.text((1160, 980), 'on a dark taskbar', font=fredoka(26, 500), fill=SOFT)
d.text((1160, 712), 'Thai option (files ending in -th)', font=fredoka(26, 500), fill=SOFT)
sheet.alpha_composite(lockup_row(96, lang='th'), (1160, 752))
for i, (name, col) in enumerate((('Cha Yen orange', ORANGE), ('Teal', TEAL_TOP), ('Deep teal', TEAL_BOTTOM),
                                  ('Dark brown', INK), ('Cream', CREAM), ('Soft brown', SOFT))):
    cx = 80 + i * 270
    d.rounded_rectangle((cx, 1120, cx + 230, 1260), 24, fill=col, outline=(220, 205, 190), width=2)
    d.text((cx, 1280), name, font=fredoka(30, 500), fill=INK)
    d.text((cx, 1325), '#%02X%02X%02X' % col, font=fredoka(26, 500), fill=SOFT)
d.text((80, 1400), 'Fonts: Fredoka (the name and English) and Mitr (Thai), both free under the SIL Open Font License',
       font=fredoka(28, 500), fill=SOFT)
sheet.convert('RGB').save(os.path.join(OUT, 'mewander-brand.png'))
print('wrote', sorted(os.listdir(OUT)))
