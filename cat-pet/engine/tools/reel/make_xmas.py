"""Builds the Christmas clip for Mewander: 1080x1920, 30 fps, about 19 s, with sound, and its cover picture.
The cats, tree, present and snow are the real engine (tools/CatPet.Snapshots/XmasScene.cs); this script adds the desktop, titles and sound.
Needs Pillow, numpy, ffmpeg, design/brand and the free font Fredoka (SIL Open Font License, google/fonts on GitHub).
From cat-pet/engine:
  dotnet run --project tools/CatPet.Snapshots -c Release -- --xmas <shots-dir> ../../design/cat/packs/moji-ai.auracat
  python3 -I tools/reel/make_xmas.py <shots-dir> ../../design/brand <fonts-dir> <out.mp4> <cover.jpg>
HANDLE=@name shows an account name at the end. STILLS=<file.png> saves a sheet of stills instead of the clip.
The tune is the chorus of "Jingle Bells" (J. Pierpont, 1857, public domain), played here by a synthesised music box."""
import json, math, os, subprocess, sys, wave
from concurrent.futures import ThreadPoolExecutor
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

SD, BD, FD, OUT, COVER = sys.argv[1:6]
W, H, FPS = 1080, 1920, 30
HANDLE = os.environ.get('HANDLE', '').strip()
LINE = 1440                                   # the top of the task bar; the shots were recorded for it
BAR_FRAMES = 137 / 4                          # frames per bar of music
BEAT = BAR_FRAMES / 4 / FPS
SHOTS = [('present', 137), ('snow', 137), ('tree', 137), ('family', 167)]
TOTAL = sum(n for _, n in SHOTS)
INK, GOLD, RED, WHITE, MIST = (24, 30, 52), (255, 209, 102), (232, 72, 76), (255, 255, 255), (196, 212, 240)


# ------------------------------------------------------------------ text
_fonts, _texts = {}, {}
def font(px, weight=600):
    if (px, weight) not in _fonts:
        f = ImageFont.truetype(os.path.join(FD, 'Fredoka[wdth,wght].ttf'), px)
        f.set_variation_by_axes([weight, 100])
        _fonts[(px, weight)] = f
    return _fonts[(px, weight)]

def txt(text, px, fill=WHITE, weight=600, shadow=True):
    key = (text, px, fill, weight, shadow)
    if key not in _texts:
        f = font(px, weight)
        l, t, r, b = ImageDraw.Draw(Image.new('L', (1, 1))).textbbox((0, 0), text, font=f)
        m = 26 if shadow else 4
        im = Image.new('RGBA', (r - l + 2 * m, b - t + 2 * m), (0, 0, 0, 0))
        if shadow:
            s = Image.new('RGBA', im.size, (6, 10, 26, 0))
            ImageDraw.Draw(s).text((m - l, m - t + 5), text, font=f, fill=(6, 10, 26, 230), stroke_width=5, stroke_fill=(6, 10, 26, 230))
            im.alpha_composite(s.filter(ImageFilter.GaussianBlur(9)))
        ImageDraw.Draw(im).text((m - l, m - t), text, font=f, fill=fill)
        _texts[key] = im
    return _texts[key]

def with_alpha(im, a):
    if a >= .999: return im
    im = im.copy(); im.putalpha(im.getchannel('A').point(lambda p: int(p * max(0., a)))); return im

def place(img, im, cx, cy, a=1.0, scale=1.0):
    if a <= 0 or scale <= .02: return
    if abs(scale - 1) > 1e-3: im = im.resize((max(1, int(im.width * scale)), max(1, int(im.height * scale))), Image.LANCZOS)
    img.alpha_composite(with_alpha(im, a), (max(0, int(round(cx - im.width / 2))), max(0, int(round(cy - im.height / 2)))))

def clamp(x): return min(1., max(0., x))
def ease_out(x): x = clamp(x); return 1 - (1 - x) ** 3
def ease_back(x): x = clamp(x); c = 1.9; return 1 + (c + 1) * (x - 1) ** 3 + c * (x - 1) ** 2
def smooth(x): x = clamp(x); return x * x * (3 - 2 * x)


# ------------------------------------------------------------------ the wallpaper: a winter night, drawn on a 180 x 320 pixel grid
def wallpaper():
    g = np.zeros((320, 180, 3), float)
    rng = np.random.default_rng(12)
    top, mid, low = np.array([13, 19, 44.]), np.array([28, 44, 86.]), np.array([64, 92, 140.])
    bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16 - .5
    for y in range(320):
        for x in range(180):
            k = clamp((y + bayer[y % 4][x % 4] * 9) / 215)
            k = round(k * 12) / 12                      # flat bands with a dithered edge, like old pixel art
            g[y, x] = top + (mid - top) * (k / .6) if k < .6 else mid + (low - mid) * ((k - .6) / .4)
    # northern lights
    for band, (cy, amp, col, st) in enumerate([(70, 15, (52, 200, 158), .36), (96, 20, (88, 120, 214), .26), (56, 10, (164, 96, 204), .2)]):
        for x in range(180):
            c = cy + amp * math.sin(x / 27 + band * 1.7) + 5 * math.sin(x / 9 + band)
            for y in range(int(c) - 44, int(c) + 7):
                if 0 <= y < 320:
                    d = (c - y) / 44 if y < c else (y - c) / 7
                    a = st * max(0, 1 - d) ** 1.6 * (.75 + .25 * math.sin(x / 3.1 + band * 2))
                    a = round((a + bayer[y % 4][x % 4] * .05) * 16) / 16
                    if a > 0: g[y, x] = g[y, x] * (1 - a) + np.array(col) * a
    for _ in range(90):
        x, y = rng.integers(0, 180), rng.integers(2, 150)
        g[y, x] = np.minimum(255, g[y, x] + rng.choice([60, 100, 170]))
    # the moon
    for y in range(320):
        for x in range(180):
            if math.hypot(x - 156, y - 34) < 9.5 and math.hypot(x - 160, y - 31) > 7.8: g[y, x] = (250, 244, 214)
    def hill(base, amp, f, ph, col, rim):
        for x in range(180):
            h = int(base - amp * math.sin(x / f + ph) - amp * .4 * math.sin(x / (f * .37) + ph * 2))
            g[h:, x] = col
            g[h:h + 2, x] = rim
    def pine(cx, base, h, col, snow):
        for r in range(h):
            w = (r % max(4, h // 4)) * .42 + r * .24
            for x in range(int(round(cx - w)), int(round(cx + w)) + 1):
                if 0 <= x < 180 and 0 <= base - h + r < 320: g[base - h + r, x] = col
            if r % max(4, h // 4) == 0 and r:
                for x in range(int(cx - w), int(cx - w * .1) + 1):
                    if 0 <= x < 180: g[base - h + r, x] = snow
        for y in range(base, base + 4):
            if y < 320: g[y, int(cx)] = (40, 34, 44)
    hill(196, 11, 31, .6, (66, 92, 142), (108, 138, 190))
    for x in range(4, 180, 9): pine(x + rng.integers(-3, 4), 204 + int(rng.integers(-3, 5)), int(rng.integers(15, 27)), (34, 54, 92), (92, 122, 172))
    hill(214, 7, 24, 2.4, (92, 120, 172), (146, 176, 222))
    for x in (6, 20, 33, 150, 163, 176): pine(x, 225 + int(rng.integers(-2, 5)), int(rng.integers(28, 46)), (22, 38, 66), (112, 144, 194))
    hill(229, 4, 40, 1.2, (122, 150, 200), (180, 204, 240))
    # a cabin with a lit window
    g[212:224, 108:128] = (52, 42, 58); g[214:222, 113:118] = (255, 206, 108); g[214:222, 121:125] = (255, 190, 92); g[214:222, 115] = (52, 42, 58)
    for r in range(8): g[212 - 8 + r, 118 - 3 - r * 1 - 3:118 + 4 + r + 3] = (214, 228, 250)
    g[200:207, 123:126] = (52, 42, 58)
    return Image.fromarray(np.clip(g, 0, 255).astype(np.uint8)).resize((W, H), Image.NEAREST).convert('RGBA')


def stage():
    """Wallpaper, task bar, the lower rim of the monitor and the desk it stands on."""
    im = wallpaper()
    shade = np.zeros((H, W, 4), np.uint8)                    # a little darker behind the titles
    ys = np.arange(H)
    shade[..., 3] = (110 * np.exp(-((ys - 330) / 210.) ** 2)).astype(np.uint8)[:, None]; shade[..., 0:3] = (8, 12, 30)
    im.alpha_composite(Image.fromarray(shade))
    d = ImageDraw.Draw(im)
    d.rectangle((0, LINE, W, LINE + 76), fill=(20, 26, 46)); d.rectangle((0, LINE, W, LINE + 2), fill=(60, 74, 112))
    ic = Image.open(os.path.join(BD, 'mewander-icon-32.png')).convert('RGBA')
    x0 = W // 2 - 4 * 68 // 2 - 34
    cols = [(110, 158, 230), None, (236, 188, 84), (124, 200, 150), (214, 120, 158)]
    for i, c in enumerate(cols):
        x = x0 + i * 68 + 10
        if c is None:
            im.alpha_composite(ic.resize((48, 48), Image.LANCZOS), (x, LINE + 13)); d.rounded_rectangle((x + 14, LINE + 66, x + 34, LINE + 70), 2, fill=GOLD)
        else: d.rounded_rectangle((x + 2, LINE + 15, x + 46, LINE + 59), 12, fill=c)
    clock = txt('8:00 PM', 25, MIST, 500, False); im.alpha_composite(clock, (W - clock.width - 34, LINE + 12))
    date = txt('Dec 24', 25, MIST, 500, False); im.alpha_composite(date, (W - date.width - 34, LINE + 40))
    # monitor rim, stand, wall and desk
    d.rectangle((0, LINE + 76, W, H), fill=(33, 27, 38))
    wall = np.zeros((H - LINE - 76, W, 4), np.uint8); wall[...] = (40, 32, 46, 255)
    im.paste(Image.fromarray(wall), (0, LINE + 76))
    d.rectangle((0, LINE + 76, W, LINE + 116), fill=(15, 16, 24)); d.rectangle((0, LINE + 114, W, LINE + 118), fill=(46, 48, 64))
    d.rectangle((W // 2 - 70, LINE + 118, W // 2 + 70, 1790), fill=(24, 25, 35)); d.rectangle((W // 2 - 70, LINE + 118, W // 2 - 58, 1790), fill=(44, 46, 62))
    d.rectangle((0, 1770, W, H), fill=(98, 62, 46)); d.rectangle((0, 1770, W, 1778), fill=(148, 98, 66))
    for y, a, b in ((1812, 0, 380), (1840, 560, 1080), (1872, 90, 700), (1900, 420, 1000)): d.rectangle((a, y, b, y + 4), fill=(84, 52, 40))
    d.rounded_rectangle((W // 2 - 190, 1762, W // 2 + 190, 1792), 10, fill=(30, 31, 43)); d.rectangle((W // 2 - 180, 1762, W // 2 + 180, 1766), fill=(58, 60, 80))
    glow = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse((140, 1500, 940, 1960), fill=(120, 150, 230, 46))
    im.alpha_composite(glow.filter(ImageFilter.GaussianBlur(70)))
    im.alpha_composite(mug(), (168, 1646))
    return im


def pixels(rows, colors, s):
    im = Image.new('RGBA', (len(rows[0]), len(rows)), (0, 0, 0, 0))
    for y, r in enumerate(rows):
        for x, ch in enumerate(r):
            if ch in colors: im.putpixel((x, y), colors[ch] + (255,))
    return im.resize((im.width * s, im.height * s), Image.NEAREST)

def mug():
    return pixels(['..oooooooooo....', '.oWWcMMcWWcco...', '.occccccccccoooo', '.orrrrrrrrrRo..o', '.orrrwrrrrrRo..o', '.orrwwwrrrrRo..o', '.orrrwrrrwrRo..o',
                   '.orrrrrrwwwRo.oo', '.orrrrrrrwrRooo.', '.orrrrrrrrrRo...', '.orrrrrrrrrRo...', '..orrrrrrrRo....', '...oooooooo.....'],
                  dict(o=(40, 24, 30), r=(206, 60, 66), R=(158, 40, 52), w=(255, 240, 224), c=(116, 66, 44), W=(255, 250, 240), M=(255, 214, 224)), 10)


# ------------------------------------------------------------------ windows (dark glass, like the rest of the app)
GLYPH = [(-88, 'min'), (-54, 'max'), (-20, 'close')]
def window(img, x0, y0, x1, y1, title):
    body = Image.new('RGBA', (x1 - x0, y1 - y0), (0, 0, 0, 0))
    d = ImageDraw.Draw(body)
    d.rounded_rectangle((0, 0, body.width - 1, body.height - 1), 20, fill=(24, 32, 58, 238), outline=(120, 142, 196, 150), width=2)
    d.rounded_rectangle((2, 2, body.width - 3, 60), 18, fill=(38, 50, 86, 255)); d.rectangle((2, 42, body.width - 3, 60), fill=(38, 50, 86, 255))
    t = txt(title, 30, MIST, 500, False); body.alpha_composite(t, (24, 14))
    for dx, k in GLYPH:
        x, y = body.width + dx - 12, 31
        if k == 'min': d.line((x - 8, y + 5, x + 8, y + 5), fill=MIST, width=3)
        if k == 'max': d.rectangle((x - 8, y - 7, x + 7, y + 8), outline=MIST, width=3)
        if k == 'close': d.line((x - 8, y - 8, x + 8, y + 8), fill=MIST, width=3); d.line((x - 8, y + 8, x + 8, y - 8), fill=MIST, width=3)
    sh = Image.new('RGBA', (body.width + 80, body.height + 80), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((40, 52, 40 + body.width, 52 + body.height), 24, fill=(4, 8, 22, 150))
    sh = sh.filter(ImageFilter.GaussianBlur(16))
    img.alpha_composite(sh, (max(0, x0 - 40), y0 - 40), (max(0, 40 - x0), 0)); img.alpha_composite(body, (x0, y0))

def tick_box(d, x, y, on, k=1.0):
    d.rounded_rectangle((x, y, x + 52, y + 52), 14, fill=(82, 196, 134) if on else (30, 40, 70), outline=(82, 196, 134) if on else (128, 148, 198), width=4)
    if on:
        pts = [(x + 13, y + 27), (x + 23, y + 38), (x + 41, y + 16)]
        d.line(pts[:2], fill=WHITE, width=7)
        if k > .4: e = clamp((k - .4) / .6); d.line((pts[1], (pts[1][0] + (pts[2][0] - pts[1][0]) * e, pts[1][1] + (pts[2][1] - pts[1][1]) * e)), fill=WHITE, width=7)

POP = 8 * BEAT
def win_present(img, t):
    window(img, 90, 560, 990, 985, 'My Christmas list')
    d = ImageDraw.Draw(img)
    for i, item in enumerate(('A tree', 'Snow', 'A cat')):
        y = 648 + i * 86
        done = i < 2 or t > POP + .35
        k = 1 if i < 2 else clamp((t - POP - .35) / .25)
        last = i == 2
        if last and not done: d.rounded_rectangle((128, y - 14, 560, y + 66), 20, fill=(48, 62, 104, 255))
        tick_box(d, 146, y, done, k)
        lab = txt(item, 50, GOLD if last else WHITE, 600 if last else 500, False)
        img.alpha_composite(lab, (232, y - 6 + (52 - lab.height) // 2 + 6))
        if last and not done:
            q = txt('?', 50, GOLD, 600, False); img.alpha_composite(q, (232 + lab.width - 5, y - 6 + (52 - q.height) // 2 + 6))
    ic = pixels(['....yy....', '...yyyy...', '....yy....', '....gg....', '...gggg...', '..ggrggg..', '...gggg...', '..gggggg..', '.gbggggyg.', '..ggggGg..', '.ggggrggg.', 'gggggggggg', '....tt....', '....tt....'],
                dict(y=GOLD, g=(64, 168, 104), G=(42, 122, 82), r=RED, b=(110, 158, 230), t=(128, 84, 60)), 17)
    img.alpha_composite(ic, (730, 670))

def win_snow(img, t):
    window(img, 100, 700, 820, 1010, 'Music')
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((132, 790, 292, 950), 22, fill=RED); d.ellipse((172, 830, 252, 910), fill=GOLD); d.ellipse((200, 858, 224, 882), fill=RED)
    img.alpha_composite(txt('Jingle Bells', 48, WHITE, 600, False), (322, 786))
    img.alpha_composite(txt('Music box', 32, MIST, 500, False), (322, 846))
    beat = (t / BEAT) % 1
    for i in range(16):
        h = 10 + 40 * abs(math.sin(i * 1.9 + int(t / BEAT) * 2.4)) * (1 - .62 * beat)
        d.rounded_rectangle((326 + i * 28, 944 - h, 326 + i * 28 + 16, 944), 6, fill=(110, 158, 230) if i / 16 > .25 + t / 9 else GOLD)


# ------------------------------------------------------------------ one frame
STAGE = stage()
LIGHTS = [Image.open(os.path.join(SD, 'lights', f'{i:02d}.png')).convert('RGBA') for i in range(15)]
LOGS = {n: [json.loads(x) for x in open(os.path.join(SD, n, 'log.jsonl'))] for n, _ in SHOTS}
ARROW = [(0, 0), (0, 46), (11, 36), (20, 55), (29, 51), (20, 33), (35, 33)]

def bubble(img, cat, t_age, a, text, s=1.0, dx=10):
    k = ease_back(t_age / .22) * s
    lab = txt(text, 46, INK, 600, False)
    w, h = lab.width + 44, 84
    b = Image.new('RGBA', (w + 20, h + 44), (0, 0, 0, 0)); d = ImageDraw.Draw(b)
    d.rounded_rectangle((10, 6, 10 + w, 6 + h), 32, fill=WHITE)
    d.polygon([(w // 2 - 8, h + 4), (w // 2 + 26, h + 4), (w // 2 - 2, h + 32)], fill=WHITE)
    b.alpha_composite(lab, (10 + (w - lab.width) // 2, 6 + (h - lab.height) // 2))
    x0, y0, x1, _ = cat['box']
    cx = min(W - w / 2 - 24, max(w / 2 + 24, (x0 + x1) / 2 + dx))
    place(img, b, cx, y0 - 58, a, k)

def title(img, t, a, b, y=296, delay=0.0, bcol=GOLD):
    k = ease_out((t - delay) / .3); place(img, txt(a, 92), W / 2, y + 34 * (1 - k), k)
    k = ease_out((t - delay - .1) / .3); place(img, txt(b, 92, bcol), W / 2, y + 104 + 34 * (1 - k), k)

SAY = {'present': {1: 'Meow~'}, 'tree': {1: 'Hey!'}, 'family': {}}
def layer(name, i):
    """Everything that belongs to one shot: its windows, the recorded cats, bubbles, the mouse."""
    t = i / FPS
    im = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    if name == 'present': win_present(im, t)
    if name == 'snow': win_snow(im, t)
    fr = Image.open(os.path.join(SD, name, f'f{i:03d}.png')).convert('RGBA')
    im.alpha_composite(fr)
    if name == 'family': logo(im, t)
    e = LOGS[name][i]
    for c in e['cats']:
        if c['say']: bubble(im, c, c['say']['age'], c['say']['a'], SAY[name].get(c['id'], 'Meow~') if name in SAY else c['say']['text'], .9 if name == 'family' else 1, 90 if name == 'present' and not c['air'] else 10)
    if e['cursor']:
        x, y, down = e['cursor']; s = 1.35 if down else 1.55
        ImageDraw.Draw(im).polygon([(x + px * s, y + py * s) for px, py in ARROW], fill=WHITE, outline=INK, width=5)
        if down: ImageDraw.Draw(im).ellipse((x - 34, y - 34, x + 34, y + 34), outline=(255, 255, 255, 220), width=6)
    return im

def words(img, name, t, a=1.0):
    im = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    if name == 'present': title(im, t + .4, 'Unwrap your', 'Christmas cat')
    if name == 'snow': title(im, t, 'Let it snow!', 'They wade right in')
    if name == 'tree':
        k = ease_out(t / .3); place(im, txt('Guard your tree', 92), W / 2, 296 + 34 * (1 - k), k)
        u = t - (6 * BEAT + .12)
        if u > 0: place(im, txt('Too late!', 92, GOLD), W / 2, 400, min(1, u / .1), .7 + .3 * ease_back(u / .3))
    img.alpha_composite(with_alpha(im, a))

ICON32 = Image.open(os.path.join(BD, 'mewander-icon-32.png')).convert('RGBA')
DARK = Image.open(os.path.join(BD, 'mewander-logo-dark.png')).convert('RGBA')
WORD = DARK.crop((322, 40, 1080, 186)); WORD = WORD.crop(WORD.getbbox())
def pill(text, px=46, fill=RED, col=WHITE):
    t = txt(text, px, col, 600, False)
    im = Image.new('RGBA', (t.width + 72, px + 46), (0, 0, 0, 0))
    ImageDraw.Draw(im).rounded_rectangle((0, 0, im.width - 1, im.height - 1), im.height / 2, fill=fill)
    im.alpha_composite(t, ((im.width - t.width) // 2, (im.height - t.height) // 2)); return im

def logo(img, t):
    k = ease_back(t / .4)
    px = max(32, int(256 * max(.1, k)) // 32 * 32); place(img, ICON32.resize((px, px), Image.NEAREST), W / 2, 384)
    a = ease_out((t - .12) / .3); w = WORD.resize((640, int(WORD.height * 640 / WORD.width)), Image.LANCZOS)
    place(img, w, W / 2, 592 + 26 * (1 - a), a)
    a = ease_out((t - 4 * BEAT) / .3); place(img, txt('Merry Christmas', 88, GOLD), W / 2, 732 + 26 * (1 - a), a)
    a = clamp((t - 8 * BEAT) / .18); place(img, pill('Coming soon · for Windows'), W / 2, 860, a, .8 + .2 * ease_back((t - 8 * BEAT) / .3))
    y = 956
    if HANDLE: place(img, txt(HANDLE, 48, WHITE, 600), W / 2, y, clamp((t - 9 * BEAT) / .2)); y += 62
    place(img, txt('Cats drawn with the help of AI', 34, MIST, 500), W / 2, y, clamp((t - 10 * BEAT) / .2))

START = {}; n = 0
for name, length in SHOTS: START[name] = n; n += length
SLIDE = 7                                     # frames of the slide from one shot to the next
def frame(f):
    img = STAGE.copy()
    name = [s for s, _ in SHOTS if START[s] <= f][-1]; i = f - START[name]; k = [s for s, _ in SHOTS].index(name)
    if k and i < SLIDE:
        # The old desktop slides out to the left while the new one comes in, like switching between two screens.
        prev, length = SHOTS[k - 1]; u = smooth((i + 1) / (SLIDE + 1)); off = int(W * (1 - u))
        a, b = layer(prev, length - 1), layer(name, i)
        img.alpha_composite(a.crop((W - off, 0, W, H)), (0, 0)); img.alpha_composite(b.crop((0, 0, W - off, H)), (off, 0))
    else: img.alpha_composite(layer(name, i))
    img.alpha_composite(LIGHTS[int(f / FPS * 5) % 15], (0, 0))
    words(img, name, i / FPS)
    # steam from the mug
    d = ImageDraw.Draw(img)
    for j in range(3):
        u = (f / FPS * .45 + j / 3) % 1
        x, y = 214 + j * 24 + 8 * math.sin(u * 7 + j), 1636 - u * 90
        d.rectangle((x, y, x + 9, y + 9), fill=(255, 255, 255, int(70 * math.sin(math.pi * u))))
    return img.convert('RGB')


# ------------------------------------------------------------------ sound
def soundtrack(path):
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import reel_audio as ra
    SR = ra.SR; secs = TOTAL / FPS
    L = np.zeros(int(secs * SR) + 2 * SR); R = np.zeros_like(L)
    def sfx(s, at, g=1.0, pan=0.0):
        ra.put(L, s, at, g * math.cos((pan + 1) * math.pi / 4) * 1.41); ra.put(R, s, at, g * math.sin((pan + 1) * math.pi / 4) * 1.41)
    hz = lambda m: 440 * 2 ** ((m - 69) / 12)
    def box(m, sec=1.3, vol=.2, decay=.42):
        t = ra.t_axis(sec); f = hz(m)
        w = np.sin(2 * np.pi * f * t) + .42 * np.sin(2 * np.pi * 2.0 * f * t) * np.exp(-t / .18) + .22 * np.sin(2 * np.pi * 5.4 * f * t) * np.exp(-t / .03)
        return w * ra.env(len(t), .002, decay) * vol
    def bass(m, sec=.5, vol=.2):
        t = ra.t_axis(sec); f = hz(m); return (np.sin(2 * np.pi * f * t) + .25 * np.sin(4 * np.pi * f * t)) * ra.env(len(t), .006, .2) * vol
    def bells(vol):
        t = ra.t_axis(.16); x = ra.highpass(ra.noise(.16), 2) * .5
        for f, a in ((5200, .5), (6730, .4), (8110, .35), (9620, .25)): x += a * np.sin(2 * np.pi * f * t + f)
        return x * ra.env(len(t), .002, .035) * vol
    # The chorus: (note, length in beats); C major, 4 beats to a bar.
    E, F, G, D, C = 76, 77, 79, 74, 72
    a_ = [(E, 1), (E, 1), (E, 2), (E, 1), (E, 1), (E, 2), (E, 1), (G, 1), (C, 1.5), (D, .5), (E, 4)]
    tune = a_ + [(F, 1), (F, 1), (F, 1.5), (F, .5), (F, 1), (E, 1), (E, 1), (E, .5), (E, .5), (E, 1), (D, 1), (D, 1), (E, 1), (D, 2), (G, 2)]
    tune += a_ + [(F, 1), (F, 1), (F, 1.5), (F, .5), (F, 1), (E, 1), (E, 1), (E, .5), (E, .5), (G, 1), (G, 1), (F, 1), (D, 1), (C, 4)]
    under = {E: C, G: E, C: 67, D: 71, F: 69}          # a softer second voice
    at = 0.0
    for m, n in tune:
        t = at * BEAT; last = at >= 60
        sfx(box(m + 12, 1.5, .2, .9 if last else .42), t, 1, .12); sfx(box(m, 1.3, .13, .8 if last else .4), t, 1, -.1)
        if at >= 32 or n >= 2: sfx(box(under[m] + 12, 1.2, .075), t, 1, .3)
        at += n
    CH = dict(C=(48, 52, 55), F=(41, 57, 60), G=(43, 55, 59), D=(50, 54, 57))
    for b, c in enumerate('CCCC' 'FCDG' 'CCCC' 'FCGC'):
        root, x, y = CH[c]; t = b * 4 * BEAT
        if b == 15:                                   # the last note: a big soft chord
            for j, m in enumerate((36, 48, 60, 64, 67, 72, 76, 84)): sfx(box(m, 2.4, .13, 1.1), t + j * .022, 1, (j - 3.5) / 7)
            sfx(bass(36, 1.6, .26), t); sfx(ra.chime(1046.5), t + .1, .6); break
        for q in range(4):
            if q % 2 == 0: sfx(bass(root if q == 0 else root - 5 if root > 45 else root + 7), t + q * BEAT)
            else:
                for m in (x, y): sfx(box(m + 12, .5, .055, .14), t + q * BEAT, 1, -.25)
    for q in range(60): sfx(bells(.11 if q % 2 == 0 else .07), q * BEAT, 1, .2); sfx(bells(.035), (q + .5) * BEAT, 1, .2)
    for q in range(12): sfx(bells(.09), 60 * BEAT + q * .07, 1 - q / 13, .2)
    L *= .78; R *= .78                                # leaves room for the cats

    def snow_step(g=1.0):
        x = ra.lowpass(ra.highpass(ra.noise(.075), 8), 3); return x * ra.env(len(x), .004, .024) * .5 * g
    def plop():
        x = ra.lowpass(ra.noise(.34), 7); y = x * ra.env(len(x), .004, .09) * 1.2; th = ra.thump() * .8; y[:len(th)] += th; return y
    def rattle():
        out = np.zeros(int(.2 * SR))
        for j, f in enumerate((300, 240, 330)):
            k = ra.bonk(f)[:int(.09 * SR)] * .7; a0 = int(j * .055 * SR); out[a0:a0 + len(k)] += k
        return out
    def ting(f=2350):
        t = ra.t_axis(.5); return (np.sin(2 * np.pi * f * t) + .5 * np.sin(2 * np.pi * f * 2.76 * t) * np.exp(-t / .05)) * ra.env(len(t), .001, .12) * .3
    def twinkle(n=7, base=1568):
        out = np.zeros(int(.9 * SR))
        for j in range(n):
            w = ting(base * 2 ** ([0, 4, 7, 12, 16, 19, 24][j % 7] / 12)) * .5; a0 = int(j * .05 * SR); e = min(len(out), a0 + len(w)); out[a0:e] += w[:e - a0]
        return out
    meow = ra.read_wav(os.path.join(SD, 'meow.wav'))
    def mew(p):
        idx = np.arange(0, len(meow) - 1, p); return np.interp(idx, np.arange(len(meow)), meow)

    for (name, length) in SHOTS:
        s = START[name] / FPS; prev = None; shook = -1; toy = None
        if START[name]: sfx(ra.whoosh(.36), s - .1, .7)
        for e in LOGS[name]:
            t = s + e['f'] / FPS
            for m in e['sounds'][:1] if name != 'family' or e['f'] < 100 else e['sounds']:
                pan = 0 if name != 'family' else (m['cat'] - 2.5) * .3
                sfx(mew(m['pitch'] * (1 if name != 'family' else [1, 1.22, .9, 1.08][m['cat'] - 1])), t + .06, .62 if name != 'family' else .5, pan)
            for c in e['cats']:
                p = prev and next((q for q in prev['cats'] if q['id'] == c['id']), None)
                if not p: continue
                pan = clamp((c['box'][0] + c['box'][2]) / 2 / W) * 1.2 - .6
                if c['air'] and not p['air']: sfx(ra.boing(), t, .45, pan)
                if p['air'] and not c['air']: sfx(plop(), t, .95, pan)
                if c['anim'] != p['anim'] or c['i'] != p['i']:
                    if c['anim'] in ('walk', 'run') and c['i'] in (0, 6): sfx(snow_step(), t, .8, pan)
                    if c['anim'] == 'bat' and c['i'] in (0, 1) and p['anim'] != 'bat': sfx(ra.swipe(), t, .8, pan); name == 'tree' and sfx(ting(2100 + 160 * (e['f'] % 5)), t + .05, .8, pan)
                if c['st'] == 'Snow' and c['anim'] == 'bat' and c['i'] == 1 and p['i'] != 1: sfx(snow_step(1.3), t, .7, pan)
            for y in e['toys']:
                pan = clamp(y['x'] / W) * 1.2 - .6
                if toy is None: sfx(ting(2900), t, .9, pan)
                elif toy['vy'] > 40 and y['vy'] <= 0: sfx(ting(2600), t, .7, pan)
                toy = y
            prev = e
    for k in (0, 1, 2, 4, 5, 6): sfx(rattle(), k * BEAT, .75)
    sfx(ra.tick(), POP - .08, 1.6); sfx(ra.pop(420, .14), POP, 1.1); sfx(ra.whoosh(.5), POP, .8, -.3); sfx(twinkle(), POP + .05, .8)
    sfx(ra.blip(1318.5, .3), POP + .4, .5); sfx(ra.blip(1760, .3), POP + .5, .5)            # the box on the list gets its tick
    s = START['tree'] / FPS; sfx(ra.pop(300, .16), s + 6 * BEAT + .12, .7)
    s = START['family'] / FPS; sfx(twinkle(7, 1046.5), s + .05, .7); sfx(ra.pop(620), s + 4 * BEAT, .5); sfx(ra.pop(760), s + 8 * BEAT, .6)

    mix = np.stack([L, R], axis=1)[:int(secs * SR)]
    fade = np.ones(len(mix)); k = int(.5 * SR); fade[-k:] = np.linspace(1, 0, k) ** 1.4
    mix = np.tanh(mix * fade[:, None] * 1.15); mix *= .77 / max(1e-6, np.abs(mix).max())
    with wave.open(path, 'wb') as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((mix * 32767).astype(np.int16).tobytes())


if __name__ == '__main__':
    if os.environ.get('STILLS'):
        at = [int(x) for x in os.environ.get('AT', '0,30,66,78,108,139,166,215,270,276,312,330,370,400,415,450,480,520,560,576').split(',')]
        k = 3; cols = 5; sheet = Image.new('RGB', (cols * W // k, -(-len(at) // cols) * H // k))
        for n, f in enumerate(at): sheet.paste(frame(f).resize((W // k, H // k), Image.LANCZOS), ((n % cols) * W // k, (n // cols) * H // k))
        sheet.save(os.environ['STILLS']); sys.exit()
    if os.environ.get('SOUND'): soundtrack(os.environ['SOUND']); sys.exit()
    frame(78).save(COVER, quality=94)
    silent, wav = OUT[:-4] + '.silent.mp4', OUT[:-4] + '.wav'
    parts = int(os.environ.get('PARTS', str(os.cpu_count() or 2)))
    if 'RANGE' in os.environ:
        a, b = map(int, os.environ['RANGE'].split('-'))
        ff = subprocess.Popen(['ffmpeg', '-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', f'{W}x{H}', '-r', str(FPS), '-i', '-', '-c:v', 'libx264',
                               '-preset', 'medium', '-crf', '17', '-threads', '1', '-pix_fmt', 'yuv420p', OUT], stdin=subprocess.PIPE)
        for f in range(a, b): ff.stdin.write(frame(f).tobytes())
        ff.stdin.close(); sys.exit(ff.wait())
    # Draw the clip in several processes, one piece of the film each, then join the pieces.
    cut = [round(TOTAL * i / parts) for i in range(parts + 1)]; jobs = []
    for i in range(parts):
        env = dict(os.environ, RANGE=f'{cut[i]}-{cut[i + 1]}'); piece = OUT[:-4] + f'.part{i}.mp4'
        jobs.append((piece, subprocess.Popen([sys.executable, '-I', os.path.abspath(__file__), SD, BD, FD, piece, COVER + '.part.jpg'], env=env)))
    soundtrack(wav)
    if any(j.wait() for _, j in jobs): sys.exit('a part failed')
    lst = OUT[:-4] + '.txt'
    with open(lst, 'w') as f: f.write(''.join(f"file '{os.path.abspath(p)}'\n" for p, _ in jobs))
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'concat', '-safe', '0', '-i', lst, '-i', wav, '-c:v', 'copy', '-c:a', 'aac', '-b:a', '192k', '-shortest', '-movflags', '+faststart', OUT], check=True)
    for p in [q for q, _ in jobs] + [lst, COVER + '.part.jpg']: os.path.exists(p) and os.remove(p)
    print(f'{TOTAL} frames, {TOTAL / FPS:.1f} s -> {OUT}')
