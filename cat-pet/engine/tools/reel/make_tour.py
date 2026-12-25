"""Builds the clip that shows everything Mewander does: 1080x1920, 30 fps, 55 s, with sound, and its cover picture.
The cats, snow, toys and furniture are the real engine (tools/CatPet.Snapshots/TourScene.cs and MischiefScene.cs); this script draws the
phone, its made-up icons and apps, the desktop, the words and the sound. Needs Pillow, numpy, ffmpeg, design/brand and the free font
Fredoka (SIL Open Font License, google/fonts on GitHub). From cat-pet/engine:
  dotnet run --project tools/CatPet.Snapshots -c Release -- --tour <shots-dir> <folder of the cat packs>
  dotnet run --project tools/CatPet.Snapshots -c Release -- --mischief <desk-dir> <cat.auracat> <other cat.auracat> 2.25
  python3 -I tools/reel/make_tour.py <shots-dir> <desk-dir> ../../design/brand <fonts-dir> <out.mp4> <cover.jpg>
HANDLE=@name shows an account name at the end. STILLS=<file.png> AT=<frame,...> saves a sheet of stills, SOUND=<file.wav> only the sound.
The tune is our own, played by a synthesised music box."""
import json, math, os, subprocess, sys, wave
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

SD, MD, BD, FD, OUT, COVER = sys.argv[1:7]
W, H, FPS, BEAT = 1080, 1920, 30, 16          # one beat of the music is 16 frames; every cut falls on one
HANDLE = os.environ.get('HANDLE', '').strip()
LAY = json.load(open(os.path.join(SD, 'layout.json')))
S, TOP, FLOOR, HIGH = LAY['s'], LAY['top'], LAY['floor'], LAY['high']
PW, PH = round(LAY['w'] * S), round((HIGH - TOP) * S)   # the phone's screen in pixels; its upper end is above the picture
PX = (W - PW) // 2
WHITE, GOLD, INK, MIST, TEAL, RED = (255, 255, 255), (255, 209, 102), (24, 30, 52), (196, 212, 240), (72, 196, 186), (232, 72, 76)

# name, beats, where it plays, title (white line, golden line)
SHOTS = [('hook', 8, 'phone', ('What if cats lived', 'on your phone?')), ('swipe', 8, 'phone', ('Swipe to a new page', 'and they run along')),
         ('cats', 8, 'stage', ('Six cats, 18 poses', '')), ('dress', 8, 'stage', ('Any colour, any outfit', '')),
         ('pet', 6, 'phone', ('Pet them, or', 'pick them up')), ('climb', 6, 'phone', ('They climb', 'your apps too')), ('food', 6, 'phone', ('Feed them, or', 'grow them catnip')),
         ('play', 8, 'phone', ('Balls, yarn, feathers', 'and a cat tree')), ('snowman', 10, 'phone', ('Roll the snow,', 'build a snowman')),
         ('style', 6, 'phone', ('Soft, pixel or no snow', '')), ('draw', 6, 'phone', ('Draw where it snows', '')),
         ('lock', 6, 'phone', ('Even on the lock screen', '')), ('pc', 8, 'stage', ('On your PC they', 'steal the mouse')), ('outro', 10, 'stage', ('', ''))]
START, n = {}, 0
for s_ in SHOTS: START[s_[0]] = n; n += s_[1] * BEAT
TOTAL = n
KIND = {s_[0]: s_[2] for s_ in SHOTS}


# ------------------------------------------------------------------ words
_fonts, _texts = {}, {}
def font(px, weight=600):
    if (px, weight) not in _fonts:
        f = ImageFont.truetype(os.path.join(FD, 'Fredoka[wdth,wght].ttf'), px); f.set_variation_by_axes([weight, 100]); _fonts[(px, weight)] = f
    return _fonts[(px, weight)]

def txt(text, px, fill=WHITE, weight=600, shadow=True, wide=0):
    """The words as a picture, made smaller when they would be wider than <wide>."""
    if wide:
        while font(px, weight).getlength(text) > wide: px -= 2
    key = (text, px, fill, weight, shadow)
    if key not in _texts:
        f = font(px, weight); l, t, r, b = ImageDraw.Draw(Image.new('L', (1, 1))).textbbox((0, 0), text, font=f); m = 28 if shadow else 4
        im = Image.new('RGBA', (r - l + 2 * m, b - t + 2 * m), (0, 0, 0, 0))
        if shadow:
            sh = Image.new('RGBA', im.size, (6, 10, 26, 0)); ImageDraw.Draw(sh).text((m - l, m - t + 5), text, font=f, fill=(6, 10, 26, 235), stroke_width=6, stroke_fill=(6, 10, 26, 235))
            im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(9)))
        ImageDraw.Draw(im).text((m - l, m - t), text, font=f, fill=fill); _texts[key] = im
    return _texts[key]

def with_alpha(im, a):
    if a >= .999: return im
    im = im.copy(); im.putalpha(im.getchannel('A').point(lambda p: int(p * max(0., a)))); return im

def paste(img, im, x, y):
    """alpha_composite that may lie partly outside."""
    x, y = int(round(x)), int(round(y)); x0, y0, x1, y1 = max(0, -x), max(0, -y), min(im.width, img.width - x), min(im.height, img.height - y)
    if x1 > x0 and y1 > y0: img.alpha_composite(im, (x + x0, y + y0), (x0, y0, x1, y1))

def place(img, im, cx, cy, a=1.0, scale=1.0):
    if a <= 0 or scale <= .02: return
    if abs(scale - 1) > 1e-3: im = im.resize((max(1, int(im.width * scale)), max(1, int(im.height * scale))), Image.LANCZOS)
    paste(img, with_alpha(im, a), cx - im.width / 2, cy - im.height / 2)

def clamp(x): return min(1., max(0., x))
def ease_out(x): x = clamp(x); return 1 - (1 - x) ** 3
def ease_back(x): x = clamp(x); c = 1.9; return 1 + (c + 1) * (x - 1) ** 3 + c * (x - 1) ** 2
def smooth(x): x = clamp(x); return x * x * (3 - 2 * x)
def mix(a, b, k): return tuple(int(p + (q - p) * k) for p, q in zip(a, b))

def pill(text, px=46, fill=RED, col=WHITE, pad=36):
    t = txt(text, px, col, 600, False); im = Image.new('RGBA', (t.width + 2 * pad, px + 46), (0, 0, 0, 0))
    ImageDraw.Draw(im).rounded_rectangle((0, 0, im.width - 1, im.height - 1), im.height / 2, fill=fill)
    im.alpha_composite(t, ((im.width - t.width) // 2, (im.height - t.height) // 2)); return im

def grad(w, h, stops):
    """Colours from top to bottom: [(0..1, colour), ...]."""
    y = np.linspace(0, 1, h); out = np.stack([np.interp(y, [s[0] for s in stops], [s[1][c] for s in stops]) for c in range(3)], 1)
    return Image.fromarray(np.repeat(out[:, None], w, 1).astype(np.uint8)).convert('RGBA')

def rounded(im, r):
    m = Image.new('L', (im.width * 2, im.height * 2), 0); ImageDraw.Draw(m).rounded_rectangle((0, 0, m.width - 1, m.height - 1), r * 2, fill=255)
    im = im.copy(); im.putalpha(m.resize(im.size, Image.LANCZOS)); return im


# ------------------------------------------------------------------ icons: our own simple signs, drawn on a 58 x 58 square
def g_phone(d, k):
    # A handset lying on its back, turned by 45 degrees: the grip and its two ends.
    c = math.sqrt(.5); turn = lambda x, y: (28 + (x * c - y * c), 30 + (x * c + y * c))
    for a, b, w in (((-12, 4), (12, 4), 7.6), ((-14.6, 3), (-14.6, -5.5), 9.4), ((14.6, 3), (14.6, -5.5), 9.4)):
        p, q = turn(*a), turn(*b); d.line(k(*p, *q), fill=WHITE, width=k(w))
        for x, y in (p, q): d.ellipse(k(x - w / 2, y - w / 2, x + w / 2, y + w / 2), fill=WHITE)
def g_chat(d, k):
    d.rounded_rectangle(k(12, 15, 46, 38), k(9), fill=WHITE); d.polygon(k(18, 34, 30, 34, 17, 46), fill=WHITE)
    for x in (21, 29, 37): d.ellipse(k(x - 2.4, 24.2, x + 2.4, 29), fill=(88, 190, 128))
def g_web(d, k):
    d.ellipse(k(13, 13, 45, 45), outline=WHITE, width=k(3)); d.ellipse(k(22, 13, 36, 45), outline=WHITE, width=k(3)); d.line(k(14, 29, 44, 29), fill=WHITE, width=k(3))
def g_camera(d, k):
    d.rounded_rectangle(k(21, 14, 37, 24), k(3), fill=WHITE); d.rounded_rectangle(k(11, 19, 47, 44), k(6), fill=WHITE); d.ellipse(k(21, 23, 37, 39), fill=(74, 84, 112)); d.ellipse(k(25, 27, 33, 35), fill=(150, 190, 240))
def g_calendar(d, k):
    d.rounded_rectangle(k(0, 0, 58, 20), k(14), fill=RED); d.rectangle(k(0, 12, 58, 20), fill=RED); d.text(k(29, 37), '24', font=font(k(25)), fill=INK, anchor='mm')
def g_photos(d, k):
    d.ellipse(k(35, 12, 46, 23), fill=(255, 226, 130)); d.polygon(k(4, 47, 21, 21, 38, 47), fill=(66, 122, 176)); d.polygon(k(22, 47, 37, 29, 54, 47), fill=(44, 92, 146)); d.polygon(k(16.5, 28, 21, 21, 25.5, 28), fill=WHITE)
def g_music(d, k):
    for x in (20, 37): d.ellipse(k(x - 7, 36, x + 3.5, 45), fill=WHITE)
    d.line(k(21.5, 41, 21.5, 17), fill=WHITE, width=k(3.4)); d.line(k(38.5, 38, 38.5, 14), fill=WHITE, width=k(3.4)); d.polygon(k(20, 16, 40, 12.5, 40, 20, 20, 23.5), fill=WHITE)
def g_cloud(d, k, x=0, y=0, col=WHITE):
    for a, b, r in ((21, 33, 8), (31, 28, 10), (40, 34, 7)): d.ellipse(k(a - r + x, b - r + y, a + r + x, b + r + y), fill=col)
    d.rounded_rectangle(k(13 + x, 32 + y, 47 + x, 41.5 + y), k(4.7), fill=col)
def g_weather(d, k): d.ellipse(k(29, 10, 48, 29), fill=(255, 214, 96)); g_cloud(d, k, 0, 2)
def g_maps(d, k):
    d.ellipse(k(17, 10, 41, 34), fill=WHITE); d.polygon(k(18.6, 28, 39.4, 28, 29, 48), fill=WHITE); d.ellipse(k(24.5, 17.5, 33.5, 26.5), fill=(238, 108, 92))
def g_games(d, k):
    d.rounded_rectangle(k(9, 18, 49, 42), k(12), fill=WHITE); c = (120, 96, 210)
    d.rectangle(k(16, 28, 26, 31.6), fill=c); d.rectangle(k(19.2, 24.8, 22.8, 34.8), fill=c); d.ellipse(k(34, 29, 39, 34), fill=c); d.ellipse(k(39, 24, 44, 29), fill=c)
def g_notes(d, k):
    d.rounded_rectangle(k(14, 10, 44, 48), k(4), fill=WHITE)
    for y, x in ((19, 38), (26, 38), (33, 32)): d.line(k(20, y, x, y), fill=(240, 176, 60), width=k(2.6))
def g_mail(d, k): d.rounded_rectangle(k(10, 16, 48, 42), k(5), fill=WHITE); d.line(k(13, 20, 29, 32, 45, 20), fill=(92, 142, 226), width=k(3), joint='curve')
def g_books(d, k):
    d.polygon(k(10, 17, 28, 21, 28, 45, 10, 41), fill=WHITE); d.polygon(k(48, 17, 30, 21, 30, 45, 48, 41), fill=(255, 238, 214))
def g_video(d, k): d.rounded_rectangle(k(10, 15, 48, 43), k(8), fill=WHITE); d.polygon(k(25, 22, 25, 36, 37, 29), fill=(214, 88, 120))
def g_shop(d, k): d.arc(k(21, 10, 37, 28), 180, 360, fill=WHITE, width=k(3)); d.rounded_rectangle(k(13, 20, 45, 46), k(5), fill=WHITE); d.ellipse(k(20, 25, 23.4, 28.4), fill=(66, 168, 158)); d.ellipse(k(34.6, 25, 38, 28.4), fill=(66, 168, 158))
def g_heart(d, k): d.ellipse(k(13, 15, 30, 32), fill=WHITE); d.ellipse(k(28, 15, 45, 32), fill=WHITE); d.polygon(k(14.4, 27.6, 43.6, 27.6, 29, 46), fill=WHITE)
def g_files(d, k): d.rounded_rectangle(k(10, 14, 28, 26), k(4), fill=(255, 236, 190)); d.rounded_rectangle(k(10, 19, 48, 44), k(5), fill=WHITE)
def g_recipes(d, k):
    d.pieslice(k(11, 12, 47, 48), 0, 180, fill=WHITE); d.rounded_rectangle(k(9, 28, 49, 32.5), k(2), fill=WHITE)
    for x in (22, 29, 36): d.line(k(x, 23, x + 2, 18, x, 13), fill=WHITE, width=k(2.4), joint='curve')
def g_radio(d, k):
    d.ellipse(k(25, 25, 33, 33), fill=WHITE)
    for r in (11, 18): d.arc(k(29 - r, 29 - r, 29 + r, 29 + r), 305, 55, fill=WHITE, width=k(3)); d.arc(k(29 - r, 29 - r, 29 + r, 29 + r), 125, 235, fill=WHITE, width=k(3))
def g_paint(d, k):
    d.ellipse(k(10, 13, 48, 45), fill=WHITE); d.ellipse(k(33, 31, 41, 39), fill=(250, 170, 120))
    for x, y, c in ((18, 24, (232, 90, 90)), (27, 18.5, (90, 150, 240)), (37, 21, (86, 196, 130)), (18.5, 33.5, (250, 196, 80))): d.ellipse(k(x - 3, y - 3, x + 3, y + 3), fill=c)
def g_gear(d, k):
    for a in range(0, 360, 45): x, y = math.cos(math.radians(a)), math.sin(math.radians(a)); d.line(k(29 + x * 9, 29 + y * 9, 29 + x * 18, 29 + y * 18), fill=WHITE, width=k(6.4))
    d.ellipse(k(16.5, 16.5, 41.5, 41.5), fill=WHITE); d.ellipse(k(23.5, 23.5, 34.5, 34.5), fill=(106, 118, 146))

ICONS = {'a0': ('Calendar', (252, 252, 255), (232, 236, 246), g_calendar), 'a1': ('Photos', (150, 206, 250), (104, 168, 236), g_photos), 'a2': ('Music', (250, 116, 140), (224, 72, 112), g_music),
         'a3': ('Weather', (110, 178, 250), (66, 132, 224), g_weather), 'a4': ('Maps', (250, 142, 116), (232, 98, 84), g_maps), 'a5': ('Games', (152, 126, 240), (112, 88, 208), g_games),
         'b1': ('Notes', (255, 208, 96), (246, 176, 58), g_notes), 'b2': ('Mail', (118, 168, 248), (78, 126, 220), g_mail), 'b3': ('Books', (242, 150, 92), (222, 114, 66), g_books), 'b4': ('Video', (236, 112, 142), (206, 78, 118), g_video),
         'b5': ('Shop', (84, 194, 182), (52, 156, 150), g_shop), 'b6': ('Health', (250, 128, 128), (230, 88, 100), g_heart), 'b7': ('Files', (246, 190, 92), (232, 160, 60), g_files),
         'c1': ('Recipes', (120, 198, 128), (80, 164, 102), g_recipes), 'c2': ('Radio', (244, 134, 98), (222, 96, 84), g_radio), 'c3': ('Paint', (250, 176, 128), (238, 134, 104), g_paint), 'c4': ('Settings', (138, 150, 178), (104, 116, 146), g_gear),
         'd0': ('', (102, 206, 140), (64, 172, 112), g_phone), 'd1': ('', (106, 204, 142), (72, 178, 118), g_chat), 'd2': ('', (112, 170, 250), (72, 122, 224), g_web), 'd3': ('', (128, 140, 170), (92, 102, 132), g_camera)}

def icon(which):
    label, a, b, sign = ICONS[which]; z = 3; px = round(58 * S); im = grad(px * z, px * z, [(0, a), (1, b)]); q = im.width / 58
    def k(*v): return max(1, round(v[0] * q)) if len(v) == 1 else [c * q for c in v]
    sign(ImageDraw.Draw(im), k)
    m = Image.new('L', im.size, 0); ImageDraw.Draw(m).rounded_rectangle((0, 0, im.width - 1, im.height - 1), 16 * q, fill=255); im.putalpha(m)
    return im.resize((px, px), Image.LANCZOS)

def label(img, text, cx, y, px=None):
    t = txt(text, px or round(12.5 * S), WHITE, 500, False); sh = Image.new('RGBA', (t.width + 24, t.height + 24), (0, 0, 0, 0)); sh.paste((8, 12, 30, 200), (12, 14), t.getchannel('A'))
    sh = sh.filter(ImageFilter.GaussianBlur(4)); paste(img, sh, cx - sh.width / 2, y - 12); paste(img, t, cx - t.width / 2, y)

def drop(img, x, y, w, h, r, a=90, blur=10):
    sh = Image.new('RGBA', (int(w + 60), int(h + 60)), (0, 0, 0, 0)); ImageDraw.Draw(sh).rounded_rectangle((30, 36, 30 + w, 36 + h), r, fill=(6, 10, 26, a)); paste(img, sh.filter(ImageFilter.GaussianBlur(blur)), x - 30, y - 30)

def flake(d, cx, cy, r, col, width):
    for a in (0, 60, 120):
        x, y = math.cos(math.radians(a + 30)) * r, math.sin(math.radians(a + 30)) * r; d.line((cx - x, cy - y, cx + x, cy + y), fill=col, width=width)
        for q in (1, -1):
            for t in (a + 30 - 45, a + 30 + 45): bx, by = cx + x * .6 * q, cy + y * .6 * q; d.line((bx, by, bx + math.cos(math.radians(t)) * r * .3 * q, by + math.sin(math.radians(t)) * r * .3 * q), fill=col, width=width)

def spots(which, names=True):
    """A page of icons (0..3) or the dock ('dock') on a clear picture the size of the screen."""
    im = Image.new('RGBA', (PW, PH), (0, 0, 0, 0))
    for b in LAY['dock'] if which == 'dock' else LAY['pages'][which]:
        x, y, w, h = b['X0'] * S, (b['Y0'] - TOP) * S, (b['X1'] - b['X0']) * S, (b['Y1'] - b['Y0']) * S; kind = b['Kind']; big = kind in ('weather', 'photo')
        r = 16 * S if kind == 'icon' else h / 2 if kind == 'bar' else 20 * S; drop(im, x, y, w, h, r)
        if kind == 'icon':
            paste(im, icon(b['Id']), x, y)
            if names and ICONS[b['Id']][0]: label(im, ICONS[b['Id']][0], x + w / 2, y + h + 5 * S)
        elif kind == 'bar':
            p = Image.new('RGBA', (int(w), int(h)), (0, 0, 0, 0)); d = ImageDraw.Draw(p); d.rounded_rectangle((0, 0, w - 1, h - 1), r, fill=(250, 251, 255, 244)); c = (112, 124, 150)
            d.ellipse((15 * S, 14 * S, 29 * S, 28 * S), outline=c, width=round(2.4 * S)); d.line((26.6 * S, 25.6 * S, 33 * S, 32 * S), fill=c, width=round(2.8 * S)); d.text((44 * S, h / 2), 'Search', font=font(round(16 * S), 500), fill=c, anchor='lm'); paste(im, p, x, y)
        elif kind == 'clock':
            p = Image.new('RGBA', (int(w), int(h)), (0, 0, 0, 0)); d = ImageDraw.Draw(p); d.rounded_rectangle((0, 0, w - 1, h - 1), 20 * S, fill=(24, 32, 62, 176)); tall = h / S
            d.text((w / 2, h * .40), '8:24', font=font(round(tall * .47 * S)), fill=WHITE, anchor='mm'); d.text((w / 2, h * .79), 'Thu, 24 December' if w / S > 170 else 'Thu, 24 Dec', font=font(round(tall * .2 * S), 500), fill=MIST, anchor='mm'); paste(im, p, x, y)
        elif kind == 'weather':
            p = rounded(grad(int(w), int(h), [(0, (92, 146, 226)), (1, (58, 98, 184))]), 22 * S); d = ImageDraw.Draw(p); k = lambda *v: max(1, round(v[0] * S * 1.5)) if len(v) == 1 else [c * S * 1.5 for c in v]
            g_cloud(d, k, 56, -8); d.text((18 * S, 46 * S), '-2°', font=font(round(46 * S)), fill=WHITE, anchor='lm'); d.text((19 * S, 86 * S), 'Snow', font=font(round(17 * S), 500), fill=WHITE, anchor='lm')
            for q, t in enumerate(('6', '9', '12', '15')): d.text(((28 + q * 42) * S, 144 * S), t, font=font(round(12 * S), 500), fill=(206, 222, 250), anchor='mm'); flake(d, (28 + q * 42) * S, 120 * S, 7.5 * S, WHITE, round(1.4 * S))
            paste(im, p, x, y)
        elif kind == 'photo':
            src = NIGHT_SRC; cut = src.crop((260, 2500, 1400, 2500 + int(1140 * h / w))).resize((int(w), int(h)), Image.LANCZOS); paste(im, rounded(cut, 22 * S), x, y)
    return im


# ------------------------------------------------------------------ pictures behind things
NIGHT_SRC = Image.open(os.path.join(BD, 'wallpaper-winter-phone.png')).convert('RGBA')
def night_phone():
    im = NIGHT_SRC.resize((PW, round(NIGHT_SRC.height * PW / NIGHT_SRC.width)), Image.LANCZOS); t = round(TOP * S)
    return shade(im.crop((0, t, PW, t + PH)), 120)

def shade(im, a, mid=290, wide=200.):
    """A little darker behind the titles."""
    s = np.zeros((im.height, im.width, 4), np.uint8); s[..., 3] = (a * np.exp(-((np.arange(im.height) - mid) / wide) ** 2)).astype(np.uint8)[:, None]; s[..., :3] = (8, 12, 30); im = im.convert('RGBA'); im.alpha_composite(Image.fromarray(s)); return im

def dusk_phone(stops, hills, moon=None):
    """A calm picture of hills in the evening."""
    im = grad(PW, PH, stops); y, x = np.mgrid[0:PH, 0:PW].astype(float); g = np.asarray(im.convert('RGB')).astype(float)
    if moon: cx, cy, r, c = moon; a = np.clip(r - np.hypot(x - cx, y - cy), 0, 1)[..., None]; g = g * (1 - a) + np.array(c) * a
    for base, amp, fr, ph, col in hills:
        h = base + amp * np.sin(x[0] * fr + ph) + amp * .4 * np.sin(x[0] * fr * 2.3 + ph * 2); a = np.clip(y - h[None, :], 0, 1)[..., None]; g = g * (1 - a) + np.array(col) * a
    return shade(Image.fromarray(g.astype(np.uint8)), 90)

def room():
    """Behind the phone: a dark room with a string of lights out of focus, and the table."""
    im = grad(W, H, [(0, (18, 20, 42)), (.7, (40, 32, 62)), (.88, (58, 42, 66)), (.881, (92, 60, 52)), (1, (62, 40, 40))]); rng = np.random.default_rng(4); d = Image.new('RGBA', (W, H), (0, 0, 0, 0)); dd = ImageDraw.Draw(d)
    for q in range(46):
        x, y, r = rng.uniform(-20, W + 20), rng.uniform(60, 1680), rng.uniform(16, 44); c = [(255, 196, 110), (255, 140, 120), (130, 190, 255), (150, 230, 190)][q % 4]; dd.ellipse((x - r, y - r, x + r, y + r), fill=c + (int(rng.uniform(50, 120)),))
    im.alpha_composite(d.filter(ImageFilter.GaussianBlur(7))); g = Image.new('RGBA', (W, H), (0, 0, 0, 0)); ImageDraw.Draw(g).ellipse((120, 1600, 960, 1900), fill=(130, 160, 240, 70)); im.alpha_composite(g.filter(ImageFilter.GaussianBlur(60)))
    # the phone's body; its screen comes on top
    d = ImageDraw.Draw(im); sh = Image.new('RGBA', (W, H), (0, 0, 0, 0)); ImageDraw.Draw(sh).rounded_rectangle((PX - 30, -300, PX + PW + 30, PH + 44), 84, fill=(4, 6, 16, 190)); im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(22)))
    d.rounded_rectangle((PX - 22, -300, PX + PW + 21, PH + 24), 76, fill=(88, 94, 122)); d.rounded_rectangle((PX - 18, -300, PX + PW + 17, PH + 20), 72, fill=(12, 13, 21))
    return im

SCREEN_MASK = Image.new('L', (PW, PH), 0); ImageDraw.Draw(SCREEN_MASK).rounded_rectangle((0, -200, PW - 1, PH - 1), 54, fill=255)

def buttons(col):
    im = Image.new('RGBA', (PW, PH), (0, 0, 0, 0)); d = ImageDraw.Draw(im); y = (HIGH - 24 - TOP) * S; u = S
    d.line([(PW * .25 + 5 * u, y - 8 * u), (PW * .25 - 6 * u, y), (PW * .25 + 5 * u, y + 8 * u)], fill=col, width=round(2.2 * u), joint='curve'); d.rounded_rectangle((PW * .5 - 7.5 * u, y - 7.5 * u, PW * .5 + 7.5 * u, y + 7.5 * u), 4 * u, outline=col, width=round(2.2 * u))
    for q in (-6, 0, 6): d.line((PW * .75 + q * u, y - 7 * u, PW * .75 + q * u, y + 7 * u), fill=col, width=round(2.2 * u))
    return im

def dots(img, count, at):
    d = ImageDraw.Draw(img); y = (737 - TOP) * S
    for q in range(count):
        near = clamp(1 - abs(q - at)); x = PW / 2 + (q - (count - 1) / 2) * 13 * S; r = (2.4 + 1.2 * near) * S; d.ellipse((x - r, y - r, x + r, y + r), fill=mix((150, 170, 214), WHITE, near) + (255,))


# ------------------------------------------------------------------ bubbles, the finger, titles
def bubble(img, box, say, px, dx=0):
    k = ease_back(say['age'] / .2); lab = txt(say['text'], px, INK, 600, False); w, h = lab.width + px, int(px * 1.8)
    b = Image.new('RGBA', (w + 20, h + 40), (0, 0, 0, 0)); d = ImageDraw.Draw(b); d.rounded_rectangle((10, 6, 10 + w, 6 + h), h * .4, fill=WHITE); d.polygon([(w // 2 - 6, h + 4), (w // 2 + 24, h + 4), (w // 2, h + 28)], fill=WHITE)
    b.alpha_composite(lab, (10 + (w - lab.width) // 2, 6 + (h - lab.height) // 2)); cx = min(img.width - w / 2 - 20, max(w / 2 + 20, (box[0] + box[2]) / 2 + dx)); place(img, b, cx, box[1] - h / 2 - 14, say['a'], k)

def touch(img, x, y, down):
    r = 34 if down else 44; im = Image.new('RGBA', (r * 4 + 8, r * 4 + 8), (0, 0, 0, 0)); d = ImageDraw.Draw(im); c = im.width / 2; z = r * 2
    d.ellipse((c - z, c - z, c + z, c + z), fill=(255, 255, 255, 120 if down else 60), outline=(255, 255, 255, 240 if down else 150), width=8); im = im.resize((im.width // 2, im.height // 2), Image.LANCZOS)
    sh = Image.new('RGBA', (r * 2 + 40, r * 2 + 40), (0, 0, 0, 0)); ImageDraw.Draw(sh).ellipse((20, 24, 20 + 2 * r, 24 + 2 * r), fill=(6, 10, 26, 70)); place(img, sh.filter(ImageFilter.GaussianBlur(6)), x, y); place(img, im, x, y)

def title(img, lines, t, y=None, wide=960):
    a, b = lines; k = ease_out(t / .26); y = y or (226 if b else 258); place(img, txt(a, 88, WHITE, 600, True, wide), W / 2, y + 30 * (1 - k), k)
    if b: k = ease_out((t - .09) / .26); place(img, txt(b, 88, GOLD, 600, True, wide), W / 2, y + 100 + 30 * (1 - k), k)


# ------------------------------------------------------------------ the phone's screen in each shot
LOGS = {q: [json.loads(x) for x in open(os.path.join(SD, q, 'log.jsonl'))] for q in ('hook', 'swipe', 'cats', 'dress', 'pet', 'climb', 'food', 'play', 'snowman', 'soft', 'pixel', 'none', 'draw', 'lock', 'outro')}
def layers(name, i): return tuple(Image.open(os.path.join(SD, name, f'{p}{i:04d}.png')).convert('RGBA') for p in 'bf')

NIGHT = night_phone()
ROSE = dusk_phone([(0, (44, 34, 84)), (.35, (112, 74, 140)), (.62, (214, 126, 150)), (1, (250, 196, 160))], [(900, 70, .0046, .5, (122, 84, 150)), (1050, 50, .0074, 2.2, (92, 66, 134)), (1230, 40, .0100, 1.0, (64, 52, 112))], (690, 560, 64, (255, 232, 196)))
AQUA = dusk_phone([(0, (14, 40, 66)), (.45, (28, 92, 118)), (.75, (92, 160, 158)), (1, (190, 214, 180))], [(860, 80, .0042, 2.0, (32, 88, 108)), (1020, 60, .0066, .4, (22, 68, 92)), (1210, 36, .0110, 1.8, (16, 50, 74))], (230, 610, 50, (250, 246, 220)))
WALLS = {'hook': NIGHT, 'swipe': NIGHT, 'pet': ROSE, 'food': AQUA, 'play': ROSE, 'snowman': NIGHT, 'style': ROSE, 'draw': AQUA, 'lock': NIGHT}
PAGES = [spots(q) for q in range(len(LAY['pages']))]; DOCK = spots('dock'); KEYS = buttons((255, 255, 255, 235)); KEYS_DARK = buttons((70, 78, 104, 255))
PAGE = {'hook': 0, 'pet': 2, 'food': 1, 'play': 3, 'snowman': 0, 'style': 1, 'draw': 0}

def home(img, name, left=0.0):
    pages = (0, 1, 2) if name == 'swipe' else (PAGE[name],)
    for q, p in enumerate(pages):
        x = (q * LAY['w'] - left) * S
        if abs(x) < PW: paste(img, PAGES[p], x, 0)
    img.alpha_composite(DOCK); dots(img, 4, left / LAY['w'] if name == 'swipe' else PAGE[name])

def app_page():
    """A made-up app for the cats to climb: a feed of pictures."""
    im = Image.new('RGBA', (PW, PH), (246, 244, 250, 255)); d = ImageDraw.Draw(im); u = S; y0 = lambda dp: (dp - TOP) * S; top = grad(PW, int(y0(420)), [(0, (74, 92, 176)), (1, (112, 128, 220))]); im.alpha_composite(top)
    def card(a, b, x0=16, x1=395): drop(im, x0 * u, y0(a), (x1 - x0) * u, (b - a) * u, 18 * u, 46, 12); d.rounded_rectangle((x0 * u, y0(a), x1 * u, y0(b)), 18 * u, fill=WHITE)
    card(340, 640); pic = NIGHT_SRC.crop((40, 2090, 1400, 2917)).resize((int(355 * u), int(216 * u)), Image.LANCZOS); paste(im, rounded(pic, 13 * u), 28 * u, y0(352))
    d.ellipse((30 * u, y0(580), 66 * u, y0(616)), fill=(250, 170, 130)); d.text((78 * u, y0(590)), 'Winter in the hills', font=font(round(17 * u)), fill=INK, anchor='lm'); d.text((78 * u, y0(610)), '128 likes', font=font(round(13 * u), 500), fill=(130, 138, 160), anchor='lm')
    x, y = 368 * u, y0(596); r = 7 * u; d.ellipse((x - 1.9 * r, y - r, x + .1 * r, y + r), fill=RED); d.ellipse((x - .1 * r, y - r, x + 1.9 * r, y + r), fill=RED); d.polygon([(x - 1.75 * r, y + .45 * r), (x + 1.75 * r, y + .45 * r), (x, y + 2.1 * r)], fill=RED)
    card(658, 832); d.ellipse((30 * u, y0(674), 66 * u, y0(710)), fill=(120, 196, 180)); d.rounded_rectangle((78 * u, y0(682), 230 * u, y0(692)), 5 * u, fill=(206, 212, 226)); d.rounded_rectangle((78 * u, y0(698), 180 * u, y0(706)), 4 * u, fill=(224, 228, 238))
    for q, w in enumerate((340, 320, 350, 250)): d.rounded_rectangle((30 * u, y0(728 + q * 22), (30 + w) * u, y0(738 + q * 22)), 5 * u, fill=(226, 230, 240))
    d.rectangle((0, y0(FLOOR), PW, PH), fill=(236, 236, 246)); d.line((0, y0(FLOOR), PW, y0(FLOOR)), fill=(204, 208, 224), width=2); im.alpha_composite(KEYS_DARK); return shade(im, 110)
APP = app_page()

BOXES = {b['Id']: b for b in LAY['pages'][0] + LAY['dock']}
def board(img, i):
    """The drawing board's look: a darker screen, the strokes of the finger, light round what was chosen, and the tools."""
    log = LOGS['draw']; e = log[i]; lit = [q for q in e['note'].split(',') if q]; new = Image.new('RGBA', img.size, (0, 0, 0, 0)); d = ImageDraw.Draw(new)
    for q in lit:
        b = BOXES[q]; since = next(j for j in range(i + 1) if q in log[j]['note'].split(',')); k = ease_out((i - since + 1) / 7); g = 3.5 * S; r = (19 if b['Kind'] == 'icon' else 27) * S
        box = (b['X0'] * S - g, (b['Y0'] - TOP) * S - g, b['X1'] * S + g, (b['Y1'] - TOP) * S + g); d.rounded_rectangle(box, r, outline=TEAL + (int(255 * k),), width=round(2.2 * S))
        if i - since < 10: d.rounded_rectangle(box, r, fill=(160, 255, 244, int(120 * (1 - (i - since) / 10))))
    img.alpha_composite(new)
    a = i
    while a > 0 and log[a - 1]['finger'] and log[a - 1]['finger'][2] and log[a]['finger'] and log[a]['finger'][2]: a -= 1
    pts = [tuple(log[j]['finger'][:2]) for j in range(a, i + 1) if log[j]['finger'] and log[j]['finger'][2]]
    if len(pts) > 1:
        # a soft curve through where the finger was
        q = [pts[0]] + pts + [pts[-1]]; at = lambda a, b, c, d, u: .5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u ** 3)
        pts = [tuple(at(q[j - 1][v], q[j][v], q[j + 1][v], q[j + 2][v], u / 6) for v in (0, 1)) for j in range(1, len(q) - 2) for u in range(6)] + [pts[-1]]
        im = Image.new('RGBA', img.size, (0, 0, 0, 0)); d = ImageDraw.Draw(im); d.line(pts, fill=GOLD + (255,), width=round(4.6 * S), joint='curve')
        for x, y in (pts[0], pts[-1]): r = 2.3 * S; d.ellipse((x - r, y - r, x + r, y + r), fill=GOLD + (255,))
        img.alpha_composite(im)

def tools(img, y=366):
    names = ('Draw', 'Rub', 'Zoom'); w = 186; x0 = PW / 2 - w * 1.5; d = Image.new('RGBA', (PW, 130), (0, 0, 0, 0)); q = ImageDraw.Draw(d); q.rounded_rectangle((x0 - 12, 10, x0 + 3 * w + 12, 108), 34, fill=(30, 24, 24, 236)); q.rounded_rectangle((x0, 22, x0 + w, 96), 26, fill=TEAL + (255,))
    for j, s in enumerate(names): q.text((x0 + w * (j + .5), 59), s, font=font(38), fill=(12, 40, 44) if j == 0 else (240, 232, 226), anchor='mm')
    paste(img, d, 0, y - 59)

def choice(img, at, y=360):
    names = ('Soft', 'Pixel', 'Off'); w = 196; x0 = PW / 2 - w * 1.5; d = Image.new('RGBA', (PW, 130), (0, 0, 0, 0)); q = ImageDraw.Draw(d); q.rounded_rectangle((x0 - 10, 12, x0 + 3 * w + 10, 106), 47, fill=(255, 250, 242, 244)); q.rounded_rectangle((x0 + at * w, 22, x0 + (at + 1) * w, 96), 37, fill=(32, 112, 118))
    for j, s in enumerate(names): near = clamp(1 - abs(j - at)); q.text((x0 + w * (j + .5), 59), s, font=font(40), fill=mix((74, 60, 58), WHITE, near), anchor='mm')
    paste(img, d, 0, y - 59)

WIPE, CUTS = 7, (32, 64)
def screen(name, i):
    if name == 'style':
        k = sum(i >= c for c in CUTS); now = variant(('soft', 'pixel', 'none')[k], i); at = float(k)
        if k and i < CUTS[k - 1] + WIPE:
            u = smooth((i - CUTS[k - 1] + 1) / (WIPE + 1)); x = int(PW * u); old = variant(('soft', 'pixel', 'none')[k - 1], i); old.paste(now.crop((0, 0, x, PH)), (0, 0)); ImageDraw.Draw(old).rectangle((x - 5, 0, x + 5, PH), fill=(255, 255, 255, 255)); now = old; at = k - 1 + u
        choice(now, at); return now
    e = LOGS[name][i]; b, f = layers(name, i)
    if name == 'climb': img = APP.copy()
    else:
        img = WALLS[name].copy(); img.alpha_composite(b)
        if name == 'draw': img.alpha_composite(Image.new('RGBA', img.size, (14, 10, 22, 84)))
        if name == 'lock': clock(img)
        else: home(img, name, e['left'])
        if name != 'lock': img.alpha_composite(KEYS)
        if name == 'draw': board(img, i)
    img.alpha_composite(f)
    if name == 'draw': tools(img)
    for c in e['cats']:
        if c['say'] and -80 < c['x'] < PW + 80 and c['box'][1] > 460: bubble(img, c['box'], c['say'], 40)
    if e['finger'] and name != 'play': touch(img, *e['finger'])
    return img

def variant(name, i):
    img = WALLS['style'].copy(); b, f = layers(name, i); img.alpha_composite(b); home(img, 'style'); img.alpha_composite(KEYS); img.alpha_composite(f); return img

def clock(img):
    d = ImageDraw.Draw(img); d.text((PW / 2, (HIGH - 22 - TOP) * S), 'Swipe to open', font=font(36, 500), fill=(58, 82, 132), anchor='mm'); d.text((PW / 2, 470), '8:24', font=font(210, 500), fill=WHITE, anchor='mm'); d.text((PW / 2, 610), 'Thursday, 24 December', font=font(42, 500), fill=(222, 232, 250), anchor='mm')


# ------------------------------------------------------------------ the shots without a phone
def big_night(line, dark=0):
    im = NIGHT_SRC.resize((W, round(NIGHT_SRC.height * W / NIGHT_SRC.width)), Image.LANCZOS); g = round(im.height * .938); out = grad(W, H, [(0, (13, 19, 44)), (1, (126, 153, 204))]); out.paste(im, (0, line - g))
    out.paste(grad(W, H - line, [(0, (205, 220, 244)), (.4, (158, 182, 222)), (1, (126, 153, 204))]), (0, line)); dark and out.alpha_composite(Image.new('RGBA', out.size, (8, 12, 34, dark))); return shade(out, 80)

NAMES = ('Bualoy, pixel art', 'Bualoy, smooth 3D', 'Moji', 'Saimai', 'Kalamae', 'Bualoy, furry 3D')
CATS_BG = big_night(1860, 70)
def cats(i):
    img = CATS_BG.copy(); e = LOGS['cats'][i]; b, f = layers('cats', i); img.alpha_composite(b); d = ImageDraw.Draw(img); z = W / 330
    for q, y in enumerate((232, 232, 342, 342, 452, 452)):
        x0 = (22 if q % 2 == 0 else 176) * z; x1, y = x0 + 132 * z, y * z
        d.rounded_rectangle((x0, y - 6, x1, y + 20), 8, fill=(142, 96, 70)); d.rectangle((x0 + 6, y + 14, x1 - 6, y + 20), fill=(106, 68, 52))
        since = next((j for j in range(len(LOGS['cats'])) if int(LOGS['cats'][j]['note'] or 0) > q), 999) + 12
        if i >= since: t = txt(NAMES[q], 33, WHITE, 600, False); w = t.width + 34; p = Image.new('RGBA', (w, 50), (0, 0, 0, 0)); ImageDraw.Draw(p).rounded_rectangle((0, 0, w - 1, 49), 16, fill=(32, 112, 118, 240)); p.alpha_composite(t, (17, (50 - t.height) // 2)); place(img, p, (x0 + x1) / 2, y + 40, 1, ease_back((i - since + 1) / 7))
    img.alpha_composite(f)
    for c in e['cats']:
        if c['say']: bubble(img, c['box'], c['say'], 40)
    return img

COATS = [((255, 206, 160), (238, 150, 104)), ((206, 224, 236), (134, 164, 192)), ((214, 226, 214), (134, 170, 150)), ((222, 214, 240), (150, 136, 196)), ((240, 206, 196), (196, 132, 120)), ((204, 230, 232), (112, 168, 178)), ((252, 224, 176), (230, 170, 100)), ((216, 220, 240), (134, 146, 196)),
         ((226, 92, 92), (150, 38, 58)), ((156, 196, 140), (72, 124, 88)), ((150, 196, 240), (72, 118, 190)), ((92, 92, 170), (40, 42, 104)), ((250, 196, 214), (224, 124, 160)), ((246, 176, 196), (204, 96, 136)), ((186, 140, 214), (104, 64, 150)), ((226, 92, 92), (150, 38, 58))]
def dress(i):
    e = LOGS['dress'][i]; k = i // 8; a, c = COATS[k]; img = grad(W, H, [(0, mix(c, (0, 0, 0), .18)), (.5, c), (.729, a), (.73, mix(a, (255, 255, 255), .35)), (1, mix(a, c, .5))]); d = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(d).ellipse((W / 2 - 470, 500, W / 2 + 470, 1440), fill=(255, 255, 255, 56)); ImageDraw.Draw(d).ellipse((110, 1368, 970, 1436), fill=(20, 16, 40, 46)); img.alpha_composite(d.filter(ImageFilter.GaussianBlur(3)))
    b, f = layers('dress', i); img.alpha_composite(b); img.alpha_composite(f); place(img, pill(e['note'], 54, (24, 30, 52, 235)), W / 2, 1520, 1, .86 + .14 * ease_back((i % 8 + 1) / 5))
    for q in e['cats']:
        if q['say']: bubble(img, q['box'], q['say'], 50)
    return img

ICON32 = Image.open(os.path.join(BD, 'mewander-icon-32.png')).convert('RGBA'); DARK = Image.open(os.path.join(BD, 'mewander-logo-dark.png')).convert('RGBA'); WORD = DARK.crop((322, 40, 1080, 186)); WORD = WORD.crop(WORD.getbbox())
def paws(img):
    d = ImageDraw.Draw(img)
    for j in range(15):
        x = 40 + j * 74; y = 1690 - 130 * math.sin(j / 14 * math.pi * .8) + (22 if j % 2 else -22); q = 1 - j * .02; col = (172, 193, 230)
        d.ellipse((x - 17 * q, y - 13 * q, x + 17 * q, y + 15 * q), fill=col)
        for a, b in ((-20, -20), (-7, -30), (9, -30), (22, -19)): d.ellipse((x + a * q - 7 * q, y + b * q - 8 * q, x + a * q + 7 * q, y + b * q + 8 * q), fill=col)
    return img
OUTRO_BG = paws(big_night(1476))
def outro(i):
    t = i / FPS; beat = BEAT / FPS; img = OUTRO_BG.copy(); b, f = layers('outro', i); drop(img, 114, 560, 852, 520, 40, 130, 14); d = ImageDraw.Draw(img); d.rounded_rectangle((114, 556, 966, 1080), 40, fill=(22, 30, 58), outline=(110, 134, 196), width=4)
    k = ease_back((t - .1) / .4); px = 32 * max(1, round(5 * max(.2, k))); place(img, ICON32.resize((px, px), Image.NEAREST), 262, 704); a = ease_out((t - .2) / .3); w = WORD.resize((560, round(WORD.height * 560 / WORD.width)), Image.LANCZOS); place(img, w, 646, 704 + 22 * (1 - a), a)
    a = clamp((t - 2 * beat) / .16); place(img, pill('Coming soon: Android + Windows', 42), W / 2, 862, a, .8 + .2 * ease_back((t - 2 * beat) / .3)); y = 962
    if HANDLE: place(img, txt(HANDLE, 50, GOLD, 600, False), W / 2, y, clamp((t - 3 * beat) / .2)); y += 62
    place(img, txt('Cats drawn with the help of AI', 34, MIST, 500, False), W / 2, y, clamp((t - 4 * beat) / .2)); img.alpha_composite(b); img.alpha_composite(f)
    for c in LOGS['outro'][i]['cats']:
        if c['say'] and i < 126: bubble(img, c['box'], c['say'], 44)
    return img


# ------------------------------------------------------------------ the desktop, from the mischief scene
DESK = [json.loads(x) for x in open(os.path.join(MD, 'log.jsonl'))]; Z = Image.open(os.path.join(MD, 'f0000.png')).width * .75 / 640      # pixels per unit
DW, DH, VW, VH = round(1280 / 1.5 * Z), round(720 / 1.5 * Z), 1000, round(400 * Z)
def pick():
    """Which picture of the scene is shown in each frame of the shot, and the middle of the view."""
    n = 8 * BEAT; half = 4 * BEAT; three = next(j for j, e in enumerate(DESK) if any('3...' in s['text'] for s in e['say'])); gone = next(j for j, e in enumerate(DESK) if 'close' in e['events'])
    play = [j for j, e in enumerate(DESK) if not e['mine']]; both = [j for j in play if sum('Pointer' in c for c in DESK[j]['cats']) == 2]; a = both[0] - 20
    frames = [a + j for j in range(half)] + [round(three - 4 + (gone + 16 - three) * j / (half - 1)) for j in range(n - half)]; mid = []
    for j, q in enumerate(frames):
        if j < half: mid.append(np.mean([DESK[min(len(DESK) - 1, max(0, v))]['mouse'][0] for v in range(q - 14, q + 15)]))
        else: mid.append(DESK[q]['wins'][1]['box'][2] - 330)
    return frames, [min(DW - VW / 2, max(VW / 2, m)) for m in mid]
PICK = pick()

def desk_wall():
    im = Image.new('RGBA', (DW, DH)); y, x = np.mgrid[0:DH, 0:DW].astype(float); u = Z / 1.5; c = np.zeros((DH, DW, 3)); t = (y / DH)[..., None]; c[:] = np.array([255, 214, 190]) * (1 - t) + np.array([176, 196, 255]) * t
    for base, amp, fr, ph, col in ((430, 60, .0042, .4, (196, 176, 236)), (520, 46, .0068, 2.1, (150, 146, 226)), (600, 34, .0095, .9, (112, 122, 208))):
        h = (base + amp * np.sin(x[0] / u * fr + ph) + amp * .4 * np.sin(x[0] / u * fr * 2.3 + ph * 2)) * u; a = np.clip(y - h[None, :], 0, 1)[..., None]; c = c * (1 - a) + np.array(col) * a
    a = np.clip(74 * u - np.hypot(x - 1010 * u, y - 190 * u), 0, 1)[..., None]; c = c * (1 - a) + np.array([255, 244, 214]) * a; im = Image.fromarray(c.astype(np.uint8)).convert('RGBA'); d = ImageDraw.Draw(im); line = 448 * Z
    d.rectangle((0, line, DW, DH), fill=(28, 34, 54))
    for q in range(12): col = ((84, 132, 255), (255, 184, 77), (86, 199, 138), (190, 120, 240))[q % 4]; d.rounded_rectangle(((40 + q * 68) * Z, line + 7 * Z, (58 + q * 68) * Z, line + 25 * Z), 5 * Z, fill=col)
    return im
DESK_WALL = desk_wall()

def window(w, k):
    x0, y0, x1, y1 = w['box']; bw, bh = int(x1 - x0), int(y1 - y0); u = Z; im = Image.new('RGBA', (bw, bh), (0, 0, 0, 0)); d = ImageDraw.Draw(im); soft = (226, 231, 241); d.rounded_rectangle((0, 0, bw - 1, bh - 1), 8 * u, fill=(250, 251, 254)); d.rounded_rectangle((0, 0, bw - 1, 20 * u), 8 * u, fill=soft); d.rectangle((0, 11 * u, bw - 1, 20 * u), fill=soft)
    d.text((10 * u, 10 * u), w['Title'], font=font(round(11.5 * u), 500), fill=INK, anchor='lm')
    for i, q in enumerate(('close', 'max', 'min')):
        cx, cy, r = bw - (31 * i + 15.5) * u, 10 * u, 3.6 * u; hot = w['Gone'] == q; col = WHITE if hot and q == 'close' else INK; l = max(2, round(1.3 * u))
        if hot: d.rectangle((bw - 31 * (i + 1) * u, 0, bw - 31 * i * u, 20 * u), fill=RED if q == 'close' else (200, 208, 224))
        if q == 'min': d.line((cx - r, cy, cx + r, cy), fill=col, width=l)
        if q == 'max': d.rectangle((cx - r, cy - r, cx + r, cy + r), outline=col, width=l)
        if q == 'close': d.line((cx - r, cy - r, cx + r, cy + r), fill=col, width=l); d.line((cx - r, cy + r, cx + r, cy - r), fill=col, width=l)
    if w['Title'] == 'Notes':
        d.text((18 * u, 42 * u), 'To do', font=font(round(18 * u)), fill=INK, anchor='lm')
        for i, q in enumerate(('Water the plants', 'Buy cat food', 'Reply to emails', 'Finish the report')): y = (68 + i * 24) * u; d.rounded_rectangle((19 * u, y - 7 * u, 33 * u, y + 7 * u), 4 * u, outline=(84, 132, 255), width=max(2, round(1.4 * u))); d.text((42 * u, y), q, font=font(round(14 * u), 500), fill=INK, anchor='lm')
    else:
        d.text((bw / 2, 45 * u), 'My summer holiday', font=font(round(18 * u)), fill=INK, anchor='mm')
        for i in range(8): d.rounded_rectangle((40 * u, (69 + i * 16) * u, bw - (40 + (i * 64 % 107 if i % 3 == 2 else 0)) * u, (74.5 + i * 16) * u), 3 * u, fill=(206, 212, 226))
    if k < 1: im = im.resize((max(1, int(bw * (.55 + .45 * k))), max(1, int(bh * (.55 + .45 * k)))), Image.LANCZOS); im.putalpha(im.getchannel('A').point(lambda p: int(p * k)))
    return im, x0 + (bw - im.width) / 2, y0 + (bh - im.height) / 2 + ((1 - k) * 260 if w['Gone'] == 'min' else 0)

def pc_room():
    im = grad(W, H, [(0, (30, 26, 58)), (.6, (72, 56, 100)), (.79, (96, 70, 108)), (.791, (128, 88, 72)), (1, (84, 56, 54))]); d = ImageDraw.Draw(im); g = Image.new('RGBA', (W, H), (0, 0, 0, 0)); ImageDraw.Draw(g).ellipse((40, 420, 1040, 1500), fill=(255, 206, 190, 60)); im.alpha_composite(g.filter(ImageFilter.GaussianBlur(90)))
    y0, y1 = 452, 452 + VH; d.rectangle((W / 2 - 66, y1 + 40, W / 2 + 66, 1560), fill=(44, 46, 62)); d.rounded_rectangle((W / 2 - 190, 1536, W / 2 + 190, 1566), 12, fill=(58, 60, 80)); d.rounded_rectangle((W / 2 - VW / 2 - 18, y0 - 18, W / 2 + VW / 2 + 18, y1 + 48), 30, fill=(18, 19, 28)); d.rounded_rectangle((W / 2 - VW / 2 - 18, y1 + 44, W / 2 + VW / 2 + 18, y1 + 50), 3, fill=(60, 62, 82))
    return shade(im, 60)
PC_ROOM = pc_room()

def pc(i):
    n, cx = PICK[0][i], PICK[1][i]; e = DESK[n]; im = DESK_WALL.copy()
    for w in e['wins']:
        k = smooth(w['open'])
        if k > 0: p, x, y = window(w, k); drop(im, x, y, p.width, p.height, 10 * Z, int(100 * k), 14); paste(im, p, x, y)
    im.alpha_composite(Image.open(os.path.join(MD, f'f{n:04d}.png')).convert('RGBA')); d = ImageDraw.Draw(im)
    for s in e['say']:
        f = font(44); bw = f.getlength(s['text']) + 50; x, y = s['x'], s['y'] - 46; d.rounded_rectangle((x - bw / 2, y - 36, x + bw / 2, y + 36), 30, fill=WHITE); d.polygon([(x - 14, y + 34), (x + 14, y + 34), (x, y + 54)], fill=WHITE); d.text((x, y), s['text'], font=f, fill=INK, anchor='mm')
    mx, my = e['mouse']; g = 1.9; d.polygon([(mx + a * g, my + b * g) for a, b in ((0, 0), (0, 25), (6, 19.5), (10.5, 30), (15, 28), (10.8, 18), (19, 18))], fill=WHITE, outline=(20, 22, 34), width=4)
    img = PC_ROOM.copy(); x0 = int(cx - VW / 2); img.paste(im.crop((x0, DH - VH, x0 + VW, DH)).convert('RGB'), (W // 2 - VW // 2, 452)); return img


# ------------------------------------------------------------------ one frame of the film
ROOM = room()
STAGES = {'cats': cats, 'dress': dress, 'pc': pc, 'outro': outro}
def in_room(scr, dy=0):
    img = ROOM.copy() if not dy else ROOM_LOW.copy(); img.paste(scr.convert('RGB'), (PX, dy), SCREEN_MASK if not dy else None); return img
def whole(name, i): return STAGES[name](i) if KIND[name] == 'stage' else in_room(screen(name, i))

SLIDE = 6
def frame(f):
    k = [q for q, s in enumerate(SHOTS) if START[s[0]] <= f][-1]; name, beats, kind, lines = SHOTS[k]; i = f - START[name]
    if k and i < SLIDE:
        # One phone screen slides out while the next comes in; between a phone and something else the whole picture moves.
        prev = SHOTS[k - 1]; u = smooth((i + 1) / (SLIDE + 1)); last = prev[1] * BEAT - 1
        if kind == prev[2] == 'phone': off = int(PW * (1 - u)); a, b = screen(prev[0], last), screen(name, i); j = Image.new('RGBA', (PW, PH)); j.paste(a.crop((PW - off, 0, PW, PH)), (0, 0)); j.paste(b.crop((0, 0, PW - off, PH)), (off, 0)); img = in_room(j)
        else: off = int(W * (1 - u)); a, b = whole(prev[0], last), whole(name, i); img = Image.new('RGBA', (W, H)); img.paste(a.crop((W - off, 0, W, H)), (0, 0)); img.paste(b.crop((0, 0, W - off, H)), (off, 0))
    else: img = whole(name, i)
    t = i / FPS
    if name == 'pc' and i >= 4 * BEAT: title(img, ('and ask before', 'they close an app'), t - 4 * BEAT / FPS)
    elif lines[0]: title(img, lines, t + (.6 if name == 'hook' else 0), None, 850 if kind == 'phone' else 960)
    return img.convert('RGB')

def cover():
    """The first shot moved down, so that nothing is lost when the grid shows only the middle 3:4 of it."""
    global ROOM_LOW
    dy = 120; ROOM_LOW = Image.new('RGBA', (W, H), (18, 20, 42, 255)); ROOM_LOW.paste(ROOM.crop((0, 0, W, H - dy)), (0, dy)); ROOM_LOW.paste(ROOM.crop((0, 0, W, dy)), (0, 0)); scr = screen('hook', 58)
    img = ROOM_LOW.copy(); m = NIGHT_SRC.resize((PW, round(NIGHT_SRC.height * PW / NIGHT_SRC.width)), Image.LANCZOS); t = round(TOP * S); img.paste(shade(m.crop((0, t - dy, PW, t)), 0).convert('RGB'), (PX, 0)); j = scr.convert('RGB'); img.paste(j, (PX, dy), SCREEN_MASK); title(img, SHOTS[0][3], 9, 226 + dy); return img.convert('RGB')


# ------------------------------------------------------------------ sound
def soundtrack(path):
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import reel_audio as ra
    SR = ra.SR; secs = TOTAL / FPS; beat = BEAT / FPS; M = [np.zeros(int(secs * SR) + 2 * SR) for _ in range(2)]; X = [np.zeros_like(M[0]) for _ in range(2)]     # the music and the effects
    def add(to, s, at, g=1.0, pan=0.0):
        for b, side in zip(to, (math.cos, math.sin)): ra.put(b, s, at, g * side((pan + 1) * math.pi / 4) * 1.41)
    def tune(s, at, g=1.0, pan=0.0): add(M, s, at, g, pan)
    def sfx(s, at, g=1.0, pan=0.0): add(X, s, at, g, pan)
    hz = lambda m: 440 * 2 ** ((m - 69) / 12)
    def box(m, sec=1.1, vol=.2, decay=.34):
        t = ra.t_axis(sec); f = hz(m); return (np.sin(2 * np.pi * f * t) + .4 * np.sin(4 * np.pi * f * t) * np.exp(-t / .16) + .2 * np.sin(2 * np.pi * 5.4 * f * t) * np.exp(-t / .03)) * ra.env(len(t), .002, decay) * vol
    def pluck(m, sec=.42, vol=.1, decay=.12):
        t = ra.t_axis(sec); f = hz(m); return (np.sin(2 * np.pi * f * t) + .45 * np.sin(4 * np.pi * f * t) * np.exp(-t / .05) + .22 * np.sin(6 * np.pi * f * t) * np.exp(-t / .03)) * ra.env(len(t), .002, decay) * vol
    def bass(m, sec=.42, vol=.24):
        t = ra.t_axis(sec); f = hz(m); return (np.sin(2 * np.pi * f * t) + .3 * np.sin(4 * np.pi * f * t)) * ra.env(len(t), .005, .17) * vol
    def kick():
        t = ra.t_axis(.2); return np.sin(2 * np.pi * np.cumsum(48 + 96 * np.exp(-t / .024)) / SR) * ra.env(len(t), .001, .07) * .55
    def clap(): x = ra.highpass(ra.lowpass(ra.noise(.13), 2), 9); return x * ra.env(len(x), .002, .035) * .2
    def hat(g=1.0): x = ra.highpass(ra.noise(.05), 2); return x * ra.env(len(x), .001, .013) * .075 * g
    # Our own tune, two bars a line, eight steps a bar (0 = rest), over C G Am F.
    A = [76, 0, 79, 81, 79, 0, 76, 0, 74, 0, 79, 83, 81, 79, 0, 0, 84, 0, 83, 81, 0, 79, 76, 0, 81, 0, 79, 77, 76, 0, 74, 0]
    B = [79, 79, 0, 76, 79, 0, 84, 0, 83, 0, 81, 79, 0, 74, 79, 0, 81, 0, 84, 0, 88, 0, 86, 84, 81, 0, 84, 81, 79, 0, 0, 0]
    CH = [(48, 60, 64, 67), (43, 59, 62, 67), (45, 57, 60, 64), (41, 57, 60, 65)]; bars = TOTAL // (4 * BEAT); half = beat / 2
    for b in range(bars):
        root, x, y, z = CH[b % 4]; t = b * 4 * beat; end = b == bars - 1; part = (b // 4) % 6; notes = (A, B, A, B, A, B)[part]; calm = 4 <= b < 6 or START['draw'] + 2 * BEAT <= b * 4 * BEAT < START['pc']
        if end:
            for j, m in enumerate((36, 48, 60, 64, 67, 72, 76, 84)): tune(box(m, 2.4, .13, 1.0), t + j * .024, 1, (j - 3.5) / 7)
            tune(bass(36, 1.4, .3), t); tune(kick(), t, 1); break
        for q in range(8):
            if notes[b % 4 * 8 + q]: tune(box(notes[b % 4 * 8 + q], 1.1, .17), t + q * half, 1, .1); part % 2 and tune(box(notes[b % 4 * 8 + q] - 12, .8, .06), t + q * half, 1, -.2)
            tune(pluck((x, z, y, z, x, z, y, z)[q] + 12), t + q * half, .8, -.35)
            if q % 2: tune(hat(), t + q * half, 1, .25)
        for q in range(4):
            tune(bass(root if q % 2 == 0 else root + 7 if root < 46 else root - 5), t + q * beat, 1 if q % 2 == 0 else .7)
            if not calm and (q % 2 == 0 or b % 4 == 3): tune(kick(), t + q * beat, 1 if q % 2 == 0 else .6)
            if q % 2 and not calm: tune(clap(), t + q * beat, 1, .1)
            tune(hat(.5), t + (q + .25) * beat, 1, .3)

    # ---- the effects
    pent = [523.3, 587.3, 659.3, 784.0, 880.0, 1046.5, 1174.7, 1318.5, 1568.0, 1760.0]
    def snow(g=1.0): x = ra.lowpass(ra.highpass(ra.noise(.075), 8), 3); return x * ra.env(len(x), .004, .024) * .5 * g
    def plop(): x = ra.lowpass(ra.noise(.3), 7); y = x * ra.env(len(x), .004, .08) * 1.1; th = ra.thump() * .7; y[:len(th)] += th; return y
    def roll(sec): x = ra.lowpass(ra.highpass(ra.noise(sec), 14), 5); t = ra.t_axis(sec)[:len(x)]; return x * np.sin(np.pi * np.clip(t / sec, 0, 1)) ** .6 * (.7 + .3 * np.sin(2 * np.pi * 9 * t)) * .5
    def ting(f=2350): t = ra.t_axis(.5); return (np.sin(2 * np.pi * f * t) + .5 * np.sin(2 * np.pi * f * 2.76 * t) * np.exp(-t / .05)) * ra.env(len(t), .001, .12) * .3
    def twinkle(n=7, base=1568):
        out = np.zeros(int(.9 * SR))
        for j in range(n): w = ting(base * 2 ** ([0, 4, 7, 12, 16, 19, 24][j % 7] / 12)) * .5; a0 = int(j * .05 * SR); e = min(len(out), a0 + len(w)); out[a0:e] += w[:e - a0]
        return out
    meow = ra.read_wav(os.path.join(SD, 'meow.wav')); purr = ra.read_wav(os.path.join(SD, 'purr.wav'))
    def mew(p): return np.interp(np.arange(0, len(meow) - 1, p), np.arange(len(meow)), meow)
    voice = {1: 1.0, 2: 1.2, 3: .9, 4: 1.1, 5: .96, 6: .84}
    for name, beats, kind, _ in SHOTS:
        s = START[name] / FPS; name != 'hook' and sfx(ra.whoosh(.34), s - .08, .75)
        if name == 'pc': continue
        prev = None; toys = {}; said = -9; busy = {}
        for e in LOGS['soft' if name == 'style' else name]:
            t = s + e['f'] / FPS
            for m in e['sounds']:
                if (t - said > .5 or name == 'outro' and e['f'] >= 126) and name not in ('dress',) or name == 'dress' and e['f'] > 100: sfx(mew(m['pitch'] * voice.get(m['cat'], 1)), t + .05, .5 if name != 'outro' else .34, (m['cat'] % 3 - 1) * .4); said = t
            for c in e['cats']:
                p = prev and next((q for q in prev['cats'] if q['id'] == c['id']), None); pan = clamp(c['x'] / (PW if kind == 'phone' else W)) * 1.2 - .6
                if not p or not -60 < c['x'] < (PW if kind == 'phone' else W) + 60: continue
                if c['air'] and not p['air']: sfx(ra.boing(), t, .34, pan)
                if p['air'] and not c['air']: sfx(plop(), t, .62, pan)
                if (c['anim'], c['i']) != (p['anim'], p['i']):
                    if c['anim'] in ('walk', 'run') and c['i'] % 4 == 0 and name != 'play': sfx(snow(), t, .7, pan)
                    if c['anim'] == 'eat' and c['i'] in (0, 2, 4): sfx(ra.crunch(c['id'] % 2 == 1), t, .55, pan)
                    if c['anim'] in ('bat', 'pounce') and t - busy.get(c['id'], -9) > .22: sfx(ra.swipe(), t, .55, pan); busy[c['id']] = t
                    if c['anim'].startswith('climb') and t - busy.get(c['id'], -9) > .36: sfx(ra.scratch(), t, .42, pan); busy[c['id']] = t
            for y in e['toys']:
                q = toys.get(y['id']); pan = clamp(y['x'] / PW) * 1.2 - .6
                if y['kind'] == 'Snowball': pass
                elif q is None: sfx(ra.pop(780), t, .5, pan); y['kind'] == 'Mouse' and sfx(ra.squeak(), t + .12, .8, pan)
                elif q['vy'] > 40 and y['vy'] <= 0: sfx(ra.bonk(560 if y['kind'] == 'Ball' else 340), t, .6, pan)
                toys[y['id']] = y
            if prev and e['men'] != prev['men'] and name == 'snowman': sfx(twinkle(), t, .9); sfx(ra.chime(1046.5), t + .1, .5)
            if name == 'cats' and prev and e['note'] != prev['note']: sfx(ra.pop(420 + 60 * int(e['note'])), t + .4, .5)
            if name == 'dress' and prev and e['note'] != prev['note']: k = e['f'] // 8; sfx(ra.blip(pent[k % 8]) if k < 8 else ra.pop(500 + 50 * (k - 8), .12), t, .42)
            if name == 'draw' and prev and e['note'] != prev['note']: sfx(ra.blip(pent[2 + e['note'].count(',')], .2), t, .5); sfx(snow(), t + .02, .8)
            down, was = e['finger'] and e['finger'][2], prev and prev['finger'] and prev['finger'][2]
            if name == 'swipe' and down and not was: sfx(ra.whoosh(.4), t, .8)
            if name == 'snowman' and down and not was: sfx(roll(.8), t, .9)
            if name == 'snowman' and was and not down: sfx(plop(), t, 1.0)
            if name == 'pet':
                loved, held = [any(c['st'] == q for c in e['cats']) for q in ('Pet', 'Held')]; loved0, held0 = [prev and any(c['st'] == q for c in prev['cats']) for q in ('Pet', 'Held')]
                if loved and not loved0:
                    k = sum(any(c['st'] == 'Pet' for c in q['cats']) for q in LOGS['pet']) / FPS + .3; x = np.tile(purr, 1 + int(k * SR / len(purr)))[:int(k * SR)]; g = np.clip(np.arange(len(x)) / SR / .15, 0, 1) * np.clip((len(x) - np.arange(len(x))) / SR / .35, 0, 1); sfx(x * g, t, 1.5)
                    for j in range(3): sfx(ra.blip(pent[4 + 2 * j], .2), t + .12 + j * .3, .3, .2)
                if held and not held0: sfx(ra.pop(620), t, .6); sfx(ra.whoosh(.35), t + .05, .5)
            if name == 'food' and down and not was: sfx(ra.tick(), t, 1.2); sfx(ra.crunch(), t + .05, .7)
            prev = e
    s = START['play'] / FPS; sfx(ra.flutter(), s + 4 * beat, .8); sfx(ra.flutter(), s + 6 * beat, .6)
    s = START['style'] / FPS
    for c, f in zip(CUTS, (900, 520)): sfx(ra.whoosh(.3), s + c / FPS - .02, .7); sfx(ra.pop(f), s + c / FPS + .1, .5)
    s = START['lock'] / FPS; sfx(twinkle(5, 1046.5), s + .1, .4)
    s = START['outro'] / FPS; sfx(twinkle(7, 1046.5), s + .1, .7); sfx(ra.pop(620), s + 2 * beat, .6); HANDLE and sfx(ra.pop(760), s + 3 * beat, .45)
    s = START['pc'] / FPS; prev = None; kicked = -9
    for j, q in enumerate(PICK[0]):
        e = DESK[q]; t = s + j / FPS; new = DESK[(PICK[0][j - 1] if j else q) + 1:q + 1] if j != 4 * BEAT else []
        for w in new:
            if 'kick' in w['events'] and t - kicked > .25: sfx(ra.swipe(), t - .02, .7); sfx(ra.bonk(330), t, .3); kicked = t
            if 'close' in w['events']: sfx(ra.tick(), t, 1.5); sfx(ra.pop(420, .14), t + .03, .9)
            if 'meow' in w['events'] and t - said > .7: sfx(mew(1.05), t, .4); said = t
        if prev and j != 4 * BEAT:
            a, b = [x['text'] for x in e['say']], [x['text'] for x in prev['say']]
            if a and a != b: sfx(ra.blip(784 if '3' in a[-1] else 880 if a[-1][0] in '21' else 1046, .16), t, .5)
        prev = e
    sfx(ra.whoosh(.3), s + 4 * beat - .05, .5)

    music, fx = np.stack(M, 1)[:int(secs * SR)], np.stack(X, 1)[:int(secs * SR)]
    # The music steps back a little while something is heard over it.
    level = np.convolve(np.abs(fx).max(1), np.ones(4410) / 4410, 'same'); music *= (1 - .35 * np.clip(level / .12, 0, 1))[:, None]
    out = music * .62 + fx * .8; k = int(.6 * SR); out[-k:] *= (np.linspace(1, 0, k) ** 1.3)[:, None]; out = np.tanh(out * 1.15); out *= .84 / max(1e-6, np.abs(out).max())
    with wave.open(path, 'wb') as w: w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((out * 32767).astype(np.int16).tobytes())


if __name__ == '__main__':
    if os.environ.get('STILLS'):
        at = [int(x) for x in os.environ['AT'].split(',')]; k = int(os.environ.get('SHRINK', '3')); cols = int(os.environ.get('COLS', '6')); sheet = Image.new('RGB', (min(cols, len(at)) * W // k, -(-len(at) // cols) * H // k))
        for j, f in enumerate(at): sheet.paste((frame(f) if f >= 0 else cover()).resize((W // k, H // k), Image.LANCZOS), ((j % cols) * W // k, (j // cols) * H // k))
        sheet.save(os.environ['STILLS']); sys.exit()
    if os.environ.get('SOUND'): soundtrack(os.environ['SOUND']); sys.exit()
    if 'RANGE' in os.environ:
        a, b = map(int, os.environ['RANGE'].split('-'))
        ff = subprocess.Popen(['ffmpeg', '-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', f'{W}x{H}', '-r', str(FPS), '-i', '-', '-c:v', 'libx264', '-preset', 'medium', '-crf', '18', '-threads', '1', '-pix_fmt', 'yuv420p', OUT], stdin=subprocess.PIPE)
        for f in range(a, b): ff.stdin.write(frame(f).tobytes())
        ff.stdin.close(); sys.exit(ff.wait())
    # Several processes draw a piece of the film each; the pieces are joined and get the sound.
    parts = int(os.environ.get('PARTS', str(os.cpu_count() or 2))); cut = [round(TOTAL * j / parts) for j in range(parts + 1)]; jobs = []; wav = OUT[:-4] + '.wav'
    for j in range(parts):
        piece = OUT[:-4] + f'.part{j}.mp4'; jobs.append((piece, subprocess.Popen([sys.executable, '-I', os.path.abspath(__file__), SD, MD, BD, FD, piece, COVER], env=dict(os.environ, RANGE=f'{cut[j]}-{cut[j + 1]}'))))
    cover().save(COVER, quality=94); soundtrack(wav)
    if any(j.wait() for _, j in jobs): sys.exit('a part failed')
    lst = OUT[:-4] + '.txt'
    with open(lst, 'w') as f: f.write(''.join(f"file '{os.path.abspath(p)}'\n" for p, _ in jobs))
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'concat', '-safe', '0', '-i', lst, '-i', wav, '-c:v', 'copy', '-af', 'volume=2.8dB,aresample=176400,alimiter=limit=0.7:attack=3:release=50:level=disabled,aresample=44100', '-ar', '44100', '-c:a', 'aac', '-b:a', '256k', '-shortest', '-movflags', '+faststart', OUT], check=True)
    for p in [q for q, _ in jobs] + [lst]: os.path.exists(p) and os.remove(p)
    print(f'{TOTAL} frames, {TOTAL / FPS:.1f} s -> {OUT}')
