"""Builds a 1080x1920 vertical promo clip (30 fps, about 32 s, with sound) for Mewander, the desktop cat.
Needs Pillow (with raqm for Thai text), numpy and ffmpeg, the logo files from tools/brand/make_logo.py, and two free
fonts (SIL Open Font License, from the google/fonts repo): Fredoka[wdth,wght].ttf and Mitr-Medium.ttf / Mitr-SemiBold.ttf.
From cat-pet/engine, after the --colors ... all, --reel and --eat steps listed in make_reel.py:
  python3 -I tools/reel/make_promo.py <colors-dir> <reel-dir> <brand-dir> <fonts-dir> <out.mp4> <cover.jpg>
The words are English; set CATPET_LANG=th for the Thai clip. Set HANDLE=@name to show an account name at the end. Make <colors-dir> with the same CATPET_LANG, because the
coat names on screen come from it.
Set STILLS=<file.png> to save one still per part instead of the clip (to check the layout).
Set POSTER=<dir> to save the last scene as still pictures instead: poster.png (1080x1920, for a story or reel cover)
and poster-4x5.png (1080x1350, for a feed post)."""
import json, math, os, subprocess, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

CD, RD, BD, FD, OUT, COVER = sys.argv[1:7]
W, H, FPS = 1080, 1920, 30
INK, SOFT, ORANGE, TEAL, TEAL_D, CREAM = (59, 38, 30), (138, 106, 85), (232, 120, 48), (58, 176, 168), (30, 110, 118), (255, 250, 242)

# ------------------------------------------------------------------ words on screen, English first, Thai as an option
LANG = 'th' if os.environ.get('CATPET_LANG', 'en').lower().startswith('th') else 'en'
HANDLE = os.environ.get('HANDLE', '').strip()   # e.g. @name, shown under "coming soon" at the end
WORDS = {
    'en': dict(
        hook=('Want a cat', 'wandering your screen?'), meow='Meow~', tagline='A cat that wanders your screen',
        poses=('18 poses', 'Walk, sit, nap, groom, stretch, knead'),
        pose_names=dict(sit='Sit', loaf='Loaf', sleep='Nap', groom='Groom', stretch='Stretch', knead='Knead'),
        wand=('Plays with your mouse', 'Move it and the cat pounces on the feather'),
        toys=('Chases balls and mice', 'Plus a cat tree, bed, box and scratcher'),
        eat=('Dinner time', 'Press Feed and the cats come to the bowl'), feed='Feed',
        colors=('Any coat you like', '17 ready-made looks, or mix your own'),
        names=('Up to 4 cats', 'Give each one a name'), named=('Cha Yen', 'Kati', 'Oliang', 'Nom Yen'),
        soon='Coming soon · for Windows', ai='Cats drawn with the help of AI'),
    'th': dict(
        hook=('อยากมีแมว', 'มาเดินเล่นบนจอคอมไหม?'), meow='เหมียว~', tagline='แมวเดินเล่นบนจอคอม',
        poses=('ทำท่าได้ 18 ท่า', 'เดิน นั่ง นอน เลียขน บิดขี้เกียจ นวดแป้ง'),
        pose_names=dict(sit='นั่ง', loaf='หมอบ', sleep='นอนหลับ', groom='เลียขน', stretch='บิดขี้เกียจ', knead='นวดแป้ง'),
        wand=('เล่นกับเมาส์คุณได้', 'ขยับเมาส์ แมวกระโดดตะปบขนนก'),
        toys=('เตะบอล ไล่จับหนู', 'มีคอนโด เบาะ กล่อง ที่ลับเล็บให้ด้วย'),
        eat=('ถึงเวลาข้าว', 'กดให้อาหาร แมวเดินมากินจากชาม'), feed='ให้อาหาร',
        colors=('เปลี่ยนสีได้ตามใจ', '17 แบบสำเร็จรูป หรือผสมสีเอง'),
        names=('เลี้ยงได้ถึง 4 ตัว', 'ตั้งชื่อให้แต่ละตัวได้เลย'), named=('ชาเย็น', 'กะทิ', 'โอเลี้ยง', 'นมเย็น'),
        soon='เร็ว ๆ นี้ · สำหรับ Windows', ai='วาดแมวโดยใช้ AI ช่วย'),
}[LANG]

# ------------------------------------------------------------------ fonts and text
_fonts = {}
def font(kind, px):
    key = (kind, px)
    if key not in _fonts:
        if kind == 'latin' or LANG == 'en':
            # English uses Fredoka, like the logo: 600 for titles, 500 for the softer lines
            f = ImageFont.truetype(os.path.join(FD, 'Fredoka[wdth,wght].ttf'), px)
            f.set_variation_by_axes([500 if kind == 'medium' else 600, 100])
        else:
            f = ImageFont.truetype(os.path.join(FD, 'Mitr-SemiBold.ttf' if kind == 'bold' else 'Mitr-Medium.ttf'), px)
        _fonts[key] = f
    return _fonts[key]

_texts = {}
def txt(text, px, kind='bold', fill=INK):
    key = (text, px, kind, fill)
    if key not in _texts:
        f = font(kind, px)
        l, t, r, b = ImageDraw.Draw(Image.new('L', (1, 1))).textbbox((0, 0), text, font=f)
        im = Image.new('RGBA', (r - l + 12, b - t + 12), (0, 0, 0, 0))
        ImageDraw.Draw(im).text((6 - l, 6 - t), text, font=f, fill=fill)
        _texts[key] = im
    return _texts[key]

def with_alpha(im, a):
    if a >= .999: return im
    im = im.copy(); im.putalpha(im.getchannel('A').point(lambda p: int(p * max(0., a))))
    return im

def place(img, im, cx, cy, a=1.0, scale=1.0):
    if a <= 0: return
    if abs(scale - 1) > 1e-3:
        im = im.resize((max(1, int(im.width * scale)), max(1, int(im.height * scale))), Image.LANCZOS)
    img.alpha_composite(with_alpha(im, a), (int(round(cx - im.width / 2)), int(round(cy - im.height / 2))))

def ease_out(x): x = min(1, max(0, x)); return 1 - (1 - x) ** 3
def ease_back(x):
    x = min(1, max(0, x)); c = 1.9
    return 1 + (c + 1) * (x - 1) ** 3 + c * (x - 1) ** 2

def heading(img, t, title, sub, y=330):
    """Big title and a softer second line, sliding up into place."""
    a = ease_out(t / .4)
    place(img, txt(title, 82), W / 2, y + 30 * (1 - a), a)
    b = ease_out((t - .12) / .4)
    place(img, txt(sub, 44, 'medium', SOFT), W / 2, y + 100 + 30 * (1 - b), b)

# ------------------------------------------------------------------ brand pieces
ICON32 = Image.open(os.path.join(BD, 'mewander-icon-32.png')).convert('RGBA')
def icon(px):
    return ICON32.resize((px, px), Image.NEAREST)
WORD = Image.open(os.path.join(BD, 'mewander-wordmark.png')).convert('RGBA')
def word(height):
    return WORD.resize((int(WORD.width * height / WORD.height), height), Image.LANCZOS)
SMALL_MARK = None
def brand_mark(img, a=1.0):
    """Small icon and name at the top of each feature part."""
    global SMALL_MARK
    if SMALL_MARK is None:
        ic, wd = icon(64), word(46)
        SMALL_MARK = Image.new('RGBA', (ic.width + 18 + wd.width, 64), (0, 0, 0, 0))
        SMALL_MARK.alpha_composite(ic, (0, 0)); SMALL_MARK.alpha_composite(wd, (ic.width + 18, 9))
    place(img, SMALL_MARK, W / 2, 178, a)

def pill(img, text, cx, cy, px=46, fill=(255, 255, 255), col=INK, a=1.0, scale=1.0):
    t = txt(text, px, 'bold', col)
    w, h = t.width + 64, px + 44
    im = Image.new('RGBA', (w + 40, h + 40), (0, 0, 0, 0))
    sh = Image.new('RGBA', im.size, (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((20, 26, 20 + w, 26 + h), h / 2, fill=(110, 70, 40, 50))
    im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(7)))
    ImageDraw.Draw(im).rounded_rectangle((20, 20, 20 + w, 20 + h), h / 2, fill=fill)
    im.alpha_composite(t, (20 + (w - t.width) // 2, 20 + (h - t.height) // 2))
    place(img, im, cx, cy, a, scale)

def card(img, box, r=34, fill=(255, 252, 247), outline=(236, 224, 210)):
    x0, y0, x1, y1 = [int(v) for v in box]
    sh = Image.new('RGBA', (x1 - x0 + 60, y1 - y0 + 60), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((30, 38, 30 + x1 - x0, 38 + y1 - y0), r, fill=(120, 80, 50, 34))
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(10)), (x0 - 30, y0 - 30))
    ImageDraw.Draw(img).rounded_rectangle((x0, y0, x1, y1), r, fill=fill, outline=outline, width=2)

def sparkle(img, cx, cy, size, col, a):
    """A small pixel-art twinkle: a plus sign with a bright centre."""
    if a <= 0: return
    d = ImageDraw.Draw(img); s = size
    c = tuple(col) + (int(255 * a),)
    d.rectangle((cx - s / 2, cy - 2.5 * s, cx + s / 2, cy + 2.5 * s), fill=c)
    d.rectangle((cx - 2.5 * s, cy - s / 2, cx + 2.5 * s, cy + s / 2), fill=c)
    d.rectangle((cx - s / 2, cy - s / 2, cx + s / 2, cy + s / 2), fill=(255, 255, 255, int(255 * a)))

# ------------------------------------------------------------------ the cat sprites (from ColorSheet "all")
variants = json.load(open(os.path.join(CD, 'variants.json'), encoding='utf-8'))
if LANG == 'en' and any('\u0e00' <= ch <= '\u0e7f' for v in variants for ch in v['name']):
    sys.exit(f'{CD} has Thai coat names: make it with CATPET_LANG=en, or set CATPET_LANG=th for the Thai clip')
anims = json.load(open(os.path.join(CD, 'anims.json')))
AX, AY = 48, 62
_cells, _scaled = {}, {}
def cell(v, anim, k):
    key = (v, anim, k)
    if key not in _cells: _cells[key] = Image.open(os.path.join(CD, f'v{v}-{anim}-{k}.png')).convert('RGBA')
    return _cells[key]
def scaled(v, anim, k, s):
    key = (v, anim, k, s)
    if key not in _scaled:
        im = cell(v, anim, k); _scaled[key] = im.resize((im.width * s, im.height * s), Image.NEAREST)
    return _scaled[key]

def frame_of(anim, t, hold=.6):
    a = anims[anim]; n, fps = a['frames'], a['fps']
    if a.get('durations'):
        ms, total = a['durations'], sum(a['durations'])
        r = (t * 1000) % total if a['loop'] else min(t * 1000, total - 1)
        for i, d in enumerate(ms):
            if r < d: return i
            r -= d
        return n - 1
    if a['loop']: return int(t * fps) % n
    cyc = n / fps + hold
    return min(n - 1, int((t % cyc) * fps))

def body_cx(anim, v):
    u = None
    for k in range(anims[anim]['frames']):
        b = cell(v, anim, k).getbbox()
        u = b if u is None else (min(u[0], b[0]), min(u[1], b[1]), max(u[2], b[2]), max(u[3], b[3]))
    return (u[0] + u[2]) / 2

def put_cat(img, v, anim, k, s, x, floor, ref_x=AX, shadow=True, a=1.0):
    """Draws a cat with its feet on <floor>; <ref_x> (cell px) of the drawing goes to screen x."""
    if shadow:
        sh = Image.new('RGBA', (60 * s, 10 * s), (0, 0, 0, 0))
        ImageDraw.Draw(sh).ellipse((4 * s, 1 * s, 56 * s, 9 * s), fill=(90, 60, 40, int(46 * a)))
        img.alpha_composite(sh, (int(x - 30 * s), int(floor - 5 * s)))
    img.alpha_composite(with_alpha(scaled(v, anim, k, s), a), (int(round(x - ref_x * s)), int(round(floor - AY * s))))

# ------------------------------------------------------------------ backgrounds
def gradient(w, h, top, bottom):
    g = Image.new('RGBA', (1, h))
    for y in range(h):
        k = y / max(1, h - 1)
        g.putpixel((0, y), tuple(int(top[i] + (bottom[i] - top[i]) * k) for i in range(3)) + (255,))
    return g.resize((w, h))
BG = gradient(W, H, (255, 248, 239), (244, 230, 214))
blobs = Image.new('RGBA', (W, H), (0, 0, 0, 0))
d = ImageDraw.Draw(blobs)
d.ellipse((760, -160, 1260, 340), fill=TEAL + (34,))
d.ellipse((-260, 1500, 300, 2060), fill=ORANGE + (30,))
BG.alpha_composite(blobs.filter(ImageFilter.GaussianBlur(40)))

# A simple desktop: monitor, wallpaper, one window and a task bar with the Mewander icon on it.
MON = (70, 560, 1010, 1170)
SCR = (90, 580, 990, 1150)
BAR_Y = 1092
def desktop():
    im = BG.copy()
    d = ImageDraw.Draw(im)
    sh = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((MON[0], MON[1] + 16, MON[2], MON[3] + 16), 40, fill=(90, 60, 40, 60))
    im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(16)))
    d.rounded_rectangle((500, MON[3] - 10, 580, MON[3] + 52), 8, fill=(70, 56, 50))
    d.rounded_rectangle((400, MON[3] + 46, 680, MON[3] + 70), 12, fill=(84, 68, 60))
    d.rounded_rectangle(MON, 40, fill=(43, 37, 35))
    wall = gradient(SCR[2] - SCR[0], SCR[3] - SCR[1], (186, 226, 220), (252, 222, 192))
    deco = Image.new('RGBA', wall.size, (0, 0, 0, 0))
    dd = ImageDraw.Draw(deco)
    dd.ellipse((560, -120, 1000, 320), fill=(255, 255, 255, 70)); dd.ellipse((-140, 300, 260, 700), fill=(255, 190, 140, 70))
    wall.alpha_composite(deco.filter(ImageFilter.GaussianBlur(30)))
    mask = Image.new('L', wall.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, wall.width - 1, wall.height - 1), 24, fill=255)
    im.paste(wall, SCR[:2], mask)
    # one window with a title bar and lines of "text"
    wx0, wy0, wx1, wy1 = 170, 650, 640, 940
    sh = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((wx0, wy0 + 10, wx1, wy1 + 10), 18, fill=(60, 40, 30, 50))
    im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(10)))
    d.rounded_rectangle((wx0, wy0, wx1, wy1), 18, fill=(255, 252, 246))
    d.rounded_rectangle((wx0, wy0, wx1, wy0 + 48), 18, fill=(255, 214, 160))
    d.rectangle((wx0, wy0 + 30, wx1, wy0 + 48), fill=(255, 214, 160))
    for i, w in enumerate((380, 330, 400, 260, 350)):
        d.rounded_rectangle((wx0 + 34, wy0 + 84 + i * 36, wx0 + 34 + w, wy0 + 100 + i * 36), 8, fill=(232, 222, 210))
    # a small second window
    d.rounded_rectangle((700, 700, 930, 900), 18, fill=(255, 252, 246))
    d.rounded_rectangle((700, 700, 930, 744), 18, fill=(178, 222, 216)); d.rectangle((700, 726, 930, 744), fill=(178, 222, 216))
    d.ellipse((760, 770, 870, 880), outline=(232, 160, 110), width=14)
    # task bar
    bar = Image.new('RGBA', (SCR[2] - SCR[0], SCR[3] - BAR_Y), (38, 34, 40, 225))
    bm = Image.new('L', bar.size, 0)
    ImageDraw.Draw(bm).rounded_rectangle((0, -30, bar.width - 1, bar.height - 1), 24, fill=255)
    im.paste(bar, (SCR[0], BAR_Y), bm)
    xs = [380, 440, 500, 560, 620, 680]
    cols = [(120, 170, 230), (240, 200, 90), (150, 210, 140), None, (230, 130, 150), (180, 160, 230)]
    for x, c in zip(xs, cols):
        if c is None: im.alpha_composite(icon(48), (x - 24, BAR_Y + 4))
        else: d.rounded_rectangle((x - 20, BAR_Y + 8, x + 20, BAR_Y + 48), 10, fill=c)
    return im
DESK = desktop()

# ------------------------------------------------------------------ parts of the clip
HOOK_LEN = 3.6
WALK_FPS = 12 * 1.4                   # a little quicker than in the app, to fit the opening
STRIDE = 15.3                         # cell px per walk cycle (from the pack)
CAT_S = 4
WALK_END = 2.0
def hook_state(t):
    """Where the cat is and what it does in the opening: walk along the task bar, sit, meow."""
    speed = STRIDE * CAT_S / (8 / WALK_FPS)
    x0 = 190
    if t < WALK_END: return 'walk', int(t * WALK_FPS) % 8, x0 + speed * t
    x = x0 + speed * WALK_END
    u = t - WALK_END
    if .35 <= u < .35 + 4 / 8: return 'meow', min(3, int((u - .35) * 8)), x
    return 'sit', frame_of('sit', u), x

def seg_hook(t):
    img = DESK.copy()
    a = ease_out(t / .4)
    place(img, txt(WORDS['hook'][0], 82), W / 2, 300 + 30 * (1 - a), a)
    b = ease_out((t - .15) / .4)
    place(img, txt(WORDS['hook'][1], 70, 'bold', ORANGE), W / 2, 400 + 30 * (1 - b), b)
    anim, k, x = hook_state(t)
    put_cat(img, 0, anim, k, CAT_S, x, BAR_Y, shadow=False)
    u = t - WALK_END - .35
    if u > 0:
        sc = ease_back(u / .3)
        b = Image.new('RGBA', (250, 130), (0, 0, 0, 0))
        bd = ImageDraw.Draw(b)
        bd.rounded_rectangle((4, 4, 246, 96), 30, fill=(255, 255, 255), outline=(230, 215, 200), width=3)
        bd.polygon([(60, 94), (96, 94), (54, 126)], fill=(255, 255, 255))
        bd.line([(60, 96), (54, 124), (96, 96)], fill=(230, 215, 200), width=3)
        t2 = txt(WORDS['meow'], 46)
        b.alpha_composite(t2, ((250 - t2.width) // 2, (100 - t2.height) // 2))
        place(img, b, x + 120, BAR_Y - 250, min(1, u / .15), sc)
    return img

LOGO_LEN = 3.2
def seg_logo(t):
    img = BG.copy()
    s = ease_back(t / .55)
    px = max(32, int(320 * max(.1, s)) // 32 * 32) if s > .1 else 0
    if px: place(img, icon(px), W / 2, 760)
    a = ease_out((t - .35) / .45)
    place(img, word(170), W / 2, 1035 + 40 * (1 - a), a)
    b = ease_out((t - .6) / .45)
    place(img, txt(WORDS['tagline'], 58, 'medium', SOFT), W / 2, 1160 + 30 * (1 - b), b)
    for i, (dx, dy, sz, col, ph) in enumerate(((-230, -150, 9, ORANGE, .5), (220, -120, 7, TEAL, .7), (250, 90, 10, ORANGE, .9),
                                               (-250, 110, 7, TEAL, 1.1), (-130, -220, 6, (255, 196, 120), 1.3), (150, 200, 6, TEAL, 1.0))):
        u = t - ph
        if u > 0: sparkle(img, W / 2 + dx, 760 + dy, sz, col, max(0, math.sin(min(math.pi, u * 3.2))))
    return img

POSES = [(a, v, WORDS['pose_names'][a]) for a, v in (('sit', 0), ('loaf', 3), ('sleep', 2), ('groom', 7), ('stretch', 9), ('knead', 12))]
POSE_CX = {(a, v): body_cx(a, v) for a, v, _ in POSES}
PART_LEN = 3.6
def seg_poses(t):
    img = BG.copy(); brand_mark(img)
    heading(img, t, *WORDS['poses'])
    cw, ch, gap, top = 316, 360, 22, 600
    x0 = (W - 3 * cw - 2 * gap) / 2
    for n, (anim, v, name) in enumerate(POSES):
        r, c = divmod(n, 3)
        u = ease_back((t - .15 - n * .09) / .4)
        if u <= 0: continue
        bx, by = x0 + c * (cw + gap), top + r * (ch + gap)
        tile = Image.new('RGBA', (cw + 60, ch + 60), (0, 0, 0, 0))
        card(tile, (30, 30, 30 + cw, 30 + ch), 30)
        put_cat(tile, v, anim, frame_of(anim, max(0, t - n * .09)), 4, 30 + cw / 2, 30 + 262, POSE_CX[(anim, v)])
        tile.alpha_composite(txt(name, 40), (30 + (cw - txt(name, 40).width) // 2, 30 + 290))
        place(img, tile, bx + cw / 2, by + ch / 2, min(1, u * 1.5), .85 + .15 * u)
    return img

# The room scene (ReelScene.Write): 1080 x 1040 px, 12 s; the cursor is in cursor.txt.
cursor = {}
for line in open(os.path.join(RD, 'cursor.txt')):
    f, x, y = map(int, line.split()); cursor[f] = (x, y)
NROOM = len(cursor)
ARROW = [(0, 0), (0, 44), (11, 34), (19, 52), (27, 48), (19, 31), (33, 31)]
SCREEN_BOX = (40, 620, 1040, 1351)
def screen(img, frame, box, a=1.0):
    """Shows a scene inside a screen with a dark rim and round corners."""
    x0, y0, x1, y1 = box
    fr = frame.resize((x1 - x0, y1 - y0), Image.LANCZOS)
    m = Image.new('L', fr.size, 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, fr.width - 1, fr.height - 1), 26, fill=255)
    sh = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((x0 - 14, y0 - 14 + 14, x1 + 14, y1 + 14 + 14), 40, fill=(90, 60, 40, 60))
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(14)))
    ImageDraw.Draw(img).rounded_rectangle((x0 - 14, y0 - 14, x1 + 14, y1 + 14), 40, fill=(43, 37, 35))
    img.paste(fr, (x0, y0), m)

def room_part(t, start_frame, title, sub, crop=250):
    img = BG.copy(); brand_mark(img)
    heading(img, t, title, sub)
    f = min(NROOM - 1, start_frame + int(t * FPS))
    fr = Image.open(os.path.join(RD, f'w{f:03d}.png')).convert('RGB').crop((0, crop, W, 1040))
    k = (SCREEN_BOX[2] - SCREEN_BOX[0]) / W
    d = ImageDraw.Draw(fr)
    x, y = cursor[f]
    if x >= 0:
        y -= crop
        d.polygon([(x + px, y + py) for px, py in ARROW], fill=(255, 255, 255), outline=(40, 30, 26), width=4)
    screen(img, fr, SCREEN_BOX)
    return img

def seg_wand(t): return room_part(t, 250, *WORDS['wand'])
def seg_toys(t): return room_part(t, 130, *WORDS['toys'])

EAT_START, EAT_CROP, EAT_BOX = 40, (130, 170, 950, 600), (40, 640, 1040, 1164)
BOWL = Image.open(os.path.join(RD, 'bowl.png')).convert('RGBA')
def seg_eat(t):
    img = BG.copy(); brand_mark(img)
    heading(img, t, *WORDS['eat'])
    f = min(299, EAT_START + int(t * FPS))
    fr = Image.open(os.path.join(RD, f'e{f:03d}.png')).convert('RGB').crop(EAT_CROP)
    screen(img, fr, EAT_BOX)
    # the "feed" button being clicked
    press = max(0, 1 - abs(t - .45) / .15)
    bw = BOWL.crop(BOWL.getbbox())
    lab = txt(WORDS['feed'], 46)
    bwid = 50 + bw.width + 24 + lab.width + 50
    btn = Image.new('RGBA', (bwid + 20, 130), (0, 0, 0, 0))
    bd = ImageDraw.Draw(btn)
    bd.rounded_rectangle((10, 14, 10 + bwid, 120), 53, fill=(110, 70, 40, 40))
    bd.rounded_rectangle((10, 6, 10 + bwid, 112), 53, fill=(255, 255, 255), outline=(236, 224, 210), width=3)
    btn.alpha_composite(bw, (60, 59 - bw.height // 2))
    btn.alpha_composite(lab, (60 + bw.width + 24, 59 - lab.height // 2))
    place(img, btn, W / 2, 1300, 1, 1 - .06 * press)
    if t < 1.2:
        ax, ay = W / 2 + 120 + 200 * max(0, (.35 - t)) * 2, 1310 + 120 * max(0, (.35 - t)) * 2
        ImageDraw.Draw(img).polygon([(ax + px * 1.2, ay + py * 1.2) for px, py in ARROW], fill=(255, 255, 255), outline=(40, 30, 26), width=4)
    return img

SIT_CX = {v: body_cx('sit', v) for v in range(len(variants))}
def hexrgb(h): h = h.lstrip('#'); return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))
def seg_colors(t):
    img = BG.copy(); brand_mark(img)
    heading(img, t, *WORDS['colors'])
    n = len(variants)
    i = min(n - 1, int(max(0, t - .2) / ((PART_LEN - .5) / n)))
    v = variants[i]
    put_cat(img, i, 'sit', frame_of('sit', t), 9, W / 2, 1180, SIT_CX[i])
    pill(img, v['name'], W / 2, 1290)
    d = ImageDraw.Draw(img)
    sw = [v['base'], v['second'] if v['pattern'] not in ('solid', 'siamese') else v['base'], v['white'], v['eye']]
    for k, c in enumerate(sw):
        x = W / 2 + (k - 1.5) * 96
        d.ellipse((x - 32, 1380, x + 32, 1444), fill=hexrgb(c), outline=(255, 255, 255), width=6)
    for k in range(n):
        x = W / 2 + (k - (n - 1) / 2) * 34
        r = 9 if k == i else 6
        d.ellipse((x - r, 1495 - r, x + r, 1495 + r), fill=ORANGE if k == i else (222, 205, 188))
    return img

NAMED = list(zip(WORDS['named'], (0, 3, 2, 7), ('sit', 'groom', 'loaf', 'knead')))
NAMED_CX = {(v, a): body_cx(a, v) for _, v, a in NAMED}
def seg_names(t):
    img = BG.copy(); brand_mark(img)
    heading(img, t, *WORDS['names'])
    cw, ch, gap = 470, 400, 30
    x0, top = (W - 2 * cw - gap) / 2, 590
    for n, (name, v, anim) in enumerate(NAMED):
        r, c = divmod(n, 2)
        u = ease_back((t - .2 - n * .28) / .4)
        if u <= 0: continue
        tile = Image.new('RGBA', (cw + 60, ch + 60), (0, 0, 0, 0))
        card(tile, (30, 30, 30 + cw, 30 + ch), 34)
        put_cat(tile, v, anim, frame_of(anim, t + n * .4), 5, 30 + cw / 2, 30 + 290, NAMED_CX[(v, anim)])
        place(img, tile, x0 + c * (cw + gap) + cw / 2, top + r * (ch + gap) + ch / 2, min(1, u * 1.5), .85 + .15 * u)
        pill(img, name, x0 + c * (cw + gap) + cw / 2, top + r * (ch + gap) + ch - 30, 42,
             fill=(TEAL_D if n % 2 else ORANGE), col=(255, 255, 255), a=min(1, max(0, (t - .45 - n * .28) / .2)))
    return img

OUTRO_LEN = 4.4
def seg_outro(t, still=False):
    img = BG.copy()
    s = ease_back(t / .5)
    if s > .1: place(img, icon(max(32, int(288 * s) // 32 * 32)), W / 2, 640)
    a = ease_out((t - .25) / .45)
    place(img, word(150), W / 2, 900 + 30 * (1 - a), a)
    b = ease_out((t - .45) / .45)
    place(img, txt(WORDS['tagline'], 54, 'medium', SOFT), W / 2, 1010 + 30 * (1 - b), b)
    # the four cats sit in a row under the name
    for n, (name, v, _) in enumerate(NAMED):
        u = ease_back((t - .7 - n * .12) / .35)
        if u > 0:
            x = W / 2 + (n - 1.5) * 190
            put_cat(img, v, 'sit', frame_of('sit', t if still else t + n * .5), 3, x, 1290 - 40 * (1 - u), SIT_CX[v], a=min(1, u))
    pill(img, WORDS['soon'], W / 2, 1420, 44, fill=TEAL_D, col=(255, 255, 255),
         a=min(1, max(0, (t - 1.4) / .3)), scale=.9 + .1 * ease_back((t - 1.4) / .35))
    if HANDLE:
        place(img, txt(HANDLE, 44, 'latin', ORANGE), W / 2, 1508, min(1, max(0, (t - 1.6) / .3)))
    place(img, txt(WORDS['ai'], 36, 'medium', SOFT), W / 2, 1566 if HANDLE else 1530, min(1, max(0, (t - 1.7) / .3)))
    for i, (dx, dy, sz, col, ph) in enumerate(((-200, -110, 8, ORANGE, .4), (200, -90, 7, TEAL, .6), (220, 120, 8, ORANGE, .8), (-210, 130, 6, TEAL, 1.0))):
        u = t - ph
        if u > 0: sparkle(img, W / 2 + dx, 640 + dy, sz, col, 1 if still else max(0, math.sin(min(math.pi, u * 3))))
    return img

SEGS = [('hook', seg_hook, HOOK_LEN), ('logo', seg_logo, LOGO_LEN), ('poses', seg_poses, PART_LEN), ('wand', seg_wand, PART_LEN),
        ('toys', seg_toys, PART_LEN), ('eat', seg_eat, PART_LEN), ('colors', seg_colors, PART_LEN), ('names', seg_names, PART_LEN),
        ('outro', seg_outro, OUTRO_LEN)]

if os.environ.get('POSTER'):
    # the end scene with everything in place, as pictures
    os.makedirs(os.environ['POSTER'], exist_ok=True)
    poster = seg_outro(OUTRO_LEN, still=True).convert('RGB')
    poster.save(os.path.join(os.environ['POSTER'], 'poster.png'))
    poster.crop((0, 368, W, 368 + 1350)).save(os.path.join(os.environ['POSTER'], 'poster-4x5.png'))
    sys.exit()

if os.environ.get('STILLS'):
    shots = [seg_hook(3.2), seg_logo(2.0), seg_poses(2.0), seg_wand(3.0), seg_toys(2.0), seg_eat(2.0), seg_colors(2.0), seg_names(3.0), seg_outro(3.0)]
    sheet = Image.new('RGB', (W * 5 // 4, H * 2 // 4), (255, 255, 255))
    for n, im in enumerate(shots[:10]):
        sheet.paste(im.convert('RGB').resize((W // 4, H // 4)), ((n % 5) * W // 4, (n // 5) * H // 4))
    sheet.save(os.environ['STILLS']); sys.exit()

# ------------------------------------------------------------------ picture
SILENT = OUT[:-4] + '.silent.mp4'
ff = subprocess.Popen(['ffmpeg', '-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', f'{W}x{H}', '-r', str(FPS), '-i', '-',
                       '-c:v', 'libx264', '-preset', 'slow', '-crf', '18', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', SILENT],
                      stdin=subprocess.PIPE)
timeline, at, prev, n = [], 0.0, None, 0
for name, fn, dur in SEGS:
    nf = int(round(dur * FPS))
    timeline.append((name, at, nf / FPS)); at += nf / FPS
    for i in range(nf):
        t = i / FPS
        img = fn(t).convert('RGB')
        if prev is not None and t < .25:
            img = Image.blend(prev, img, t / .25)
        if name == 'logo' and i == int(2.2 * FPS):
            img.save(COVER, quality=92)
        ff.stdin.write(img.tobytes())
        n += 1
    prev = img
ff.stdin.close(); ff.wait()
print(f'{n} frames, {n / FPS:.1f} s -> {SILENT}')

# ------------------------------------------------------------------ sound
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import reel_audio as ra
total = at
SR = ra.SR
L = np.zeros(int(total * SR) + SR); R = np.zeros_like(L)
def sfx(snd, when, gain=1.0, pan=0.0):
    ra.put(L, snd, when, gain * math.cos((pan + 1) * math.pi / 4) * 1.41)
    ra.put(R, snd, when, gain * math.sin((pan + 1) * math.pi / 4) * 1.41)
meow = ra.read_wav(os.path.join(RD, 'meow.wav')); meow_s = ra.read_wav(os.path.join(RD, 'meow-small.wav'))
purr = ra.read_wav(os.path.join(RD, 'purr.wav'))
seg = {name: (s, l) for name, s, l in timeline}
for name, s, _ in timeline[1:]:
    sfx(ra.whoosh(), s - .12, .8)

s, l = seg['hook']                    # steps on the task bar, then a meow with the speech bubble
last = None
for k in range(int(l * FPS)):
    anim, i, x = hook_state(k / FPS)
    if anim == 'walk' and i != last and i in (0, 4): sfx(ra.step(), s + k / FPS, .55, (x / W - .5) * .6)
    last = i if anim == 'walk' else None
sfx(meow, s + WALK_END + .35, .7, .1)

s, l = seg['logo']
sfx(ra.pop(520), s + .05, .6); sfx(ra.chime(), s + .3, .85); sfx(meow_s, s + 1.3, .45)

s, l = seg['poses']
for k in range(len(POSES)): sfx(ra.pop(560 + 70 * k), s + .15 + k * .09, .5)

s, l = seg['wand']
ra.events_sfx(sfx, os.path.join(RD, 'events.jsonl'), s, l, 540, offset=250 / FPS)
s, l = seg['toys']
ra.events_sfx(sfx, os.path.join(RD, 'events.jsonl'), s, l, 540, offset=130 / FPS)
s, l = seg['eat']
ra.events_sfx(sfx, os.path.join(RD, 'eat-events.jsonl'), s, l, 360, offset=EAT_START / FPS)
p = np.tile(purr, int(l / (len(purr) / SR)) + 1)[:int((l - .4) * SR)]
fade = np.ones(len(p)); kk = int(.4 * SR); fade[:kk] = np.linspace(0, 1, kk); fade[-kk:] = np.linspace(1, 0, kk)
sfx(p * fade, s + .2, .2)

s, l = seg['colors']
pent = [523.3, 587.3, 659.3, 784.0, 880.0, 1046.5, 1174.7, 1318.5]
nv = len(variants)
for i in range(nv):
    sfx(ra.blip(pent[i % len(pent)] * (1 if i < 8 else 1.122)), s + .2 + i * (PART_LEN - .5) / nv + .02, .35)

s, l = seg['names']
for n_ in range(4):
    sfx(ra.pop(600 + 80 * n_), s + .2 + n_ * .28, .5)
    sfx(meow if n_ % 2 == 0 else meow_s, s + .35 + n_ * .28, .22, -.4 if n_ % 2 == 0 else .4)

s, l = seg['outro']
for k in range(0, 18, 2): sfx(ra.tick(), s + .1 + k * .03, .7)
sfx(ra.chime(), s + .35, .85); sfx(ra.pop(700), s + 1.4, .5); sfx(meow_s, s + 2.2, .5)

m = ra.music(total, bpm=112)
L[:len(m)] += m * .55; R[:len(m)] += m * .55
mix = np.stack([L, R], axis=1)[:int(total * SR)]
mix = np.tanh(mix * 1.1)
mix *= .89 / max(1e-6, np.abs(mix).max())
WAV = OUT[:-4] + '.wav'
import wave
with wave.open(WAV, 'wb') as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((mix * 32767).astype(np.int16).tobytes())
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', SILENT, '-i', WAV, '-c:v', 'copy', '-c:a', 'aac', '-b:a', '192k',
                '-shortest', '-movflags', '+faststart', OUT], check=True)
print(f'{OUT} with sound')
