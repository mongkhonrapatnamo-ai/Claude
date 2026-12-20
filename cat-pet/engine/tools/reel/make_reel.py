"""Builds a 1080x1920 vertical preview clip (30 fps, for reels) of the AI cat: colours, poses, a room scene and a colour grid.
Needs Pillow (with raqm for Thai text), ffmpeg on PATH and the Loma font (fonts-tlwg-loma).
The words are English; set CATPET_LANG=th for the Thai clip, and make <colors-dir> with the same CATPET_LANG (the coat
names on screen come from it). Set FONTS=<fonts-dir> (holding Fredoka[wdth,wght].ttf) to draw English in the logo's font.
From cat-pet/engine:
  dotnet run --project tools/CatPet.Snapshots -- --colors <colors-dir> ../../design/cat/packs/moji-ai.auracat all
  dotnet run --project tools/CatPet.Snapshots -- --reel <reel-dir> ../../design/cat/packs/moji-ai.auracat
  dotnet run --project tools/CatPet.Snapshots -- --eat <reel-dir> ../../design/cat/packs/moji-ai.auracat
  python3 -I tools/reel/make_reel.py <colors-dir> <reel-dir> <out.mp4> <cover.png> [<brand-dir>]
With <brand-dir> (from tools/brand/make_logo.py) the end shows the Mewander logo (mewander-logo-th.png for Thai).
Set STILLS=<file.png> to save six still frames instead of the clip (to check the layout).
Set AUDIO_ONLY=1 to keep <out>.silent.mp4 from the last run and only redo the sound track.
The sound track comes from reel_audio.py (next to this file)."""
import json, math, os, subprocess, sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter

CD, RD, OUT, COVER = sys.argv[1:5]
BRAND = sys.argv[5] if len(sys.argv) > 5 else None
W, H, FPS = 1080, 1920, 30
FONT = '/usr/share/fonts/opentype/tlwg/Loma.otf'
BOLD = '/usr/share/fonts/opentype/tlwg/Loma-Bold.otf'
LANG = 'th' if os.environ.get('CATPET_LANG', 'en').lower().startswith('th') else 'en'
FREDOKA = os.path.join(os.environ['FONTS'], 'Fredoka[wdth,wght].ttf') if os.environ.get('FONTS') else None
_fonts = {}
def font(sz, bold=False):
    if (sz, bold) not in _fonts:
        if LANG == 'en' and FREDOKA:
            f = ImageFont.truetype(FREDOKA, sz); f.set_variation_by_axes([600 if bold else 500, 100])
        else:
            f = ImageFont.truetype(BOLD if bold else FONT, sz)
        _fonts[(sz, bold)] = f
    return _fonts[(sz, bold)]
INK, SOFT, ACC = (59, 42, 34), (138, 106, 85), (232, 120, 48)

# Words on screen: English first, Thai as an option. Each entry is (title, second line).
WORDS = {
    'en': dict(
        intro=('A cat for your desktop', 'Cha Yen · drawn by AI', 'Walks, sits, naps and plays on your screen'),
        colors=('Change the coat colour', 'The shading the AI drew stays'),
        poses=('18 poses', 'Every colour, every pose'),
        room=[('Furniture for your cats', 'Cat tree, bed, box, scratcher, cat grass'),
              ('Toys to play with', 'Batting a ball, chasing a toy mouse'),
              ('A feather wand on your mouse', 'Move it and the cat pounces on the feather')],
        eat=('Eats from a bowl', 'Head down, look up, chew, bite by bite'),
        outro=('Pick your cat\'s colours', '17 ready-made looks, or mix your own'), custom='Custom',
        tagline='A cat that wanders your screen',
        pose_names=dict(sit='Sit', loaf='Loaf', sleep='Nap', groom='Groom', stretch='Stretch', knead='Knead', bat='Swat',
                        eat='Eat', run='Run')),
    'th': dict(
        intro=('แมวเดินเล่นบนเดสก์ท็อป', 'ชาเย็น  วาดโดย AI', 'เดิน นั่ง นอน เล่นของเล่น อยู่บนจอคอม'),
        colors=('เปลี่ยนสีแมวได้', 'แสงเงาที่ AI วาดยังอยู่ครบ'),
        poses=('ทำท่าได้ 18 ท่า', 'ทุกสีทำได้ครบทุกท่า'),
        room=[('มีของตกแต่งให้แมว', 'คอนโด เบาะ กล่อง ที่ลับเล็บ หญ้าแมว'),
              ('เล่นของเล่นได้', 'เตะบอล ไล่จับหนูของเล่น'),
              ('ไม้ตกแมวตามเมาส์', 'ขยับเมาส์ แมวกระโดดตะปบขนนก')],
        eat=('กินข้าวจากชาม', 'ก้มกิน เงยเคี้ยว ค่อย ๆ กินจนอิ่ม'),
        outro=('เลือกสีแมวเองได้', '17 แบบสำเร็จรูป หรือผสมสีเอง'), custom='ผสมสีเอง',
        tagline='แมวเดินเล่นบนจอคอม',
        pose_names=dict(sit='นั่ง', loaf='หมอบ', sleep='นอนหลับ', groom='เลียขน', stretch='บิดขี้เกียจ', knead='นวดแป้ง', bat='ตะปบ',
                        eat='กินข้าว', run='วิ่ง')),
}[LANG]

variants = json.load(open(os.path.join(CD, 'variants.json'), encoding='utf-8'))
if LANG == 'en' and any('\u0e00' <= ch <= '\u0e7f' for v in variants for ch in v['name']):
    sys.exit(f'{CD} has Thai coat names: make it with CATPET_LANG=en, or set CATPET_LANG=th for the Thai clip')
anims = json.load(open(os.path.join(CD, 'anims.json')))
AX, AY = 48, 62     # the pack's anchor (feet) in the cell

_cells = {}
def cell(v, anim, k):
    key = (v, anim, k)
    if key not in _cells:
        _cells[key] = Image.open(os.path.join(CD, f'v{v}-{anim}-{k}.png')).convert('RGBA')
    return _cells[key]

_scaled = {}
def scaled(v, anim, k, s):
    key = (v, anim, k, s)
    if key not in _scaled:
        im = cell(v, anim, k)
        _scaled[key] = im.resize((im.width * s, im.height * s), Image.NEAREST)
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

# Horizontal centre of the walking cat's body (so the big cat sits in the middle of the screen).
wb = None
for k in range(anims['walk']['frames']):
    b = cell(0, 'walk', k).getbbox()
    wb = b if wb is None else (min(wb[0], b[0]), min(wb[1], b[1]), max(wb[2], b[2]), max(wb[3], b[3]))
WALK_CX = (wb[0] + wb[2]) / 2

def bbox_cx(anim, v=0):
    u = None
    for k in range(anims[anim]['frames']):
        b = cell(v, anim, k).getbbox()
        u = b if u is None else (min(u[0], b[0]), min(u[1], b[1]), max(u[2], b[2]), max(u[3], b[3]))
    return (u[0] + u[2]) / 2, u

def put_cat(img, v, anim, k, s, cx, floor, body_cx=None, shadow=True):
    body_cx = WALK_CX if body_cx is None else body_cx
    if shadow:
        sh = Image.new('RGBA', img.size, (0, 0, 0, 0))
        d = ImageDraw.Draw(sh)
        rw, rh = 26 * s, 4 * s
        d.ellipse((cx - rw, floor - rh, cx + rw, floor + rh), fill=(90, 60, 40, 46))
        img.alpha_composite(sh)
    im = scaled(v, anim, k, s)
    img.alpha_composite(im, (int(round(cx - body_cx * s)), int(round(floor - AY * s))))

def gradient(top, bottom):
    g = Image.new('RGBA', (1, H))
    for y in range(H):
        k = y / (H - 1)
        g.putpixel((0, y), tuple(int(top[i] + (bottom[i] - top[i]) * k) for i in range(3)) + (255,))
    return g.resize((W, H))
BG = gradient((255, 248, 239), (244, 230, 214))

def text_layer(lines):
    """lines: (text, size, bold, color, y). Returns an RGBA layer with the text centred."""
    lay = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    for txt, sz, bold, col, y in lines:
        d.text((W / 2, y), txt, font=font(sz, bold), fill=col, anchor='mm')
    return lay

def faded(layer, a):
    if a >= 1: return layer
    l = layer.copy()
    l.putalpha(l.getchannel('A').point(lambda p: int(p * max(0, a))))
    return l

def pill(img, text, cx, cy, sz=50, pad=(42, 22), fill=(255, 255, 255), col=INK):
    f = font(sz, True)
    d = ImageDraw.Draw(img)
    l, t, r, b = d.textbbox((0, 0), text, font=f, anchor='lt')
    w, h = r - l + pad[0] * 2, sz + pad[1] * 2
    sh = Image.new('RGBA', img.size, (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((cx - w / 2, cy - h / 2 + 6, cx + w / 2, cy + h / 2 + 6), h / 2, fill=(120, 80, 50, 40))
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(8)))
    d.rounded_rectangle((cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2), h / 2, fill=fill)
    d.text((cx, cy), text, font=f, fill=col, anchor='mm')

def hexrgb(h): h = h.lstrip('#'); return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))

def card(img, box, r=34, fill=(255, 252, 247), outline=(236, 224, 210)):
    sh = Image.new('RGBA', img.size, (0, 0, 0, 0))
    x0, y0, x1, y1 = box
    ImageDraw.Draw(sh).rounded_rectangle((x0, y0 + 8, x1, y1 + 8), r, fill=(120, 80, 50, 34))
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(10)))
    ImageDraw.Draw(img).rounded_rectangle(box, r, fill=fill, outline=outline, width=2)

# ------------------------------------------------------------------ segments
def seg_intro(t):
    img = BG.copy()
    a = min(1, t / .5)
    img.alpha_composite(faded(TXT_INTRO, a), (0, int(30 * (1 - a))))
    put_cat(img, 0, 'walk', frame_of('walk', t), 12, W / 2, 1300)
    return img

N = len(variants)
COLOR_LEN = 7.5
def seg_colors(t):
    img = BG.copy()
    img.alpha_composite(TXT_COLORS)
    i = min(N - 1, int(t / (COLOR_LEN / N)))
    v = variants[i]
    put_cat(img, i, 'walk', frame_of('walk', t), 12, W / 2, 1210)
    pill(img, v['name'], W / 2, 1310)
    d = ImageDraw.Draw(img)
    sw = [v['base'], v['second'] if v['pattern'] not in ('solid', 'siamese') else v['base'], v['white'], v['eye']]
    for n, c in enumerate(sw):
        x = W / 2 + (n - 1.5) * 92
        d.ellipse((x - 30, 1400, x + 30, 1460), fill=hexrgb(c), outline=(255, 255, 255), width=6)
    for n in range(N):
        x = W / 2 + (n - (N - 1) / 2) * 34
        r = 9 if n == i else 6
        d.ellipse((x - r, 1505 - r, x + r, 1505 + r), fill=ACC if n == i else (222, 205, 188))
    return img

POSES = [('sit', 0), ('loaf', 2), ('sleep', 3), ('groom', 14), ('stretch', 6), ('knead', 7), ('bat', 11), ('eat', 4), ('run', 16)]
POSE_CX = {a: bbox_cx(a, v)[0] for a, v in POSES}
def seg_poses(t):
    img = BG.copy()
    img.alpha_composite(TXT_POSES)
    cw, ch, gap, top = 330, 318, 18, 440
    x0 = (W - 3 * cw - 2 * gap) / 2
    for n, (anim, v) in enumerate(POSES):
        r, c = divmod(n, 3)
        bx, by = x0 + c * (cw + gap), top + r * (ch + gap)
        card(img, (bx, by, bx + cw, by + ch), 30)
        tt = max(0, t - n * .08)
        if anim == 'eat':
            # The program draws the bowl: in front of the cat, its mouth just inside the near rim.
            cx = bx + cw / 2 - 40
            put_cat(img, v, anim, frame_of(anim, tt), 4, cx, by + 232, POSE_CX[anim])
            ax = cx - (POSE_CX[anim] - AX) * 4
            img.alpha_composite(BOWL, (int(ax + (EAT_REACH + 3) * 4 - BOWL_O[0]), int(by + 232 - BOWL_O[1])))
        else:
            put_cat(img, v, anim, frame_of(anim, tt), 4, bx + cw / 2, by + 232, POSE_CX[anim])
        ImageDraw.Draw(img).text((bx + cw / 2, by + 280), WORDS['pose_names'][anim], font=font(38, True), fill=INK, anchor='mm')
    return img

BOWL = Image.open(os.path.join(RD, 'bowl.png')).convert('RGBA')
_b = open(os.path.join(RD, 'bowl.txt')).read().split()
BOWL_O, EAT_REACH = (int(_b[0]), int(_b[1])), int(_b[2])

EAT_CROP, EAT_Y = 250, 700
def seg_eat(t):
    img = BG.copy()
    f = min(299, int(t * FPS))
    sc = Image.open(os.path.join(RD, f'e{f:03d}.png')).convert('RGBA').crop((0, EAT_CROP, W, 600))
    img.alpha_composite(sc, (0, EAT_Y))
    d = ImageDraw.Draw(img)
    fy = EAT_Y + 600 - EAT_CROP
    d.rectangle((0, fy, W, H), fill=(201, 162, 126))
    img.alpha_composite(EDGE, (0, EAT_Y))
    img.alpha_composite(TXT_EAT)
    return img

CROP = 250
SCENE_Y = 510
SCENE_H = 1040
cursor = {}
for line in open(os.path.join(RD, 'cursor.txt')):
    f, x, y = map(int, line.split()); cursor[f] = (x, y)
nscene = len(cursor)
ARROW = [(0, 0), (0, 44), (11, 34), (19, 52), (27, 48), (19, 31), (33, 31)]
def seg_room(t):
    img = BG.copy()
    f = min(nscene - 1, int(t * FPS))
    sc = Image.open(os.path.join(RD, f'w{f:03d}.png')).convert('RGBA').crop((0, CROP, W, SCENE_H))
    img.alpha_composite(sc, (0, SCENE_Y))
    # Wooden floor down to the bottom of the screen.
    fy = SCENE_Y + SCENE_H - CROP
    d = ImageDraw.Draw(img)
    d.rectangle((0, fy, W, H), fill=(201, 162, 126))
    for x in range(90, W, 180): d.rectangle((x, fy, x + 1, H), fill=(184, 143, 106))
    # Soft edge between the screen background and the scene's wall.
    img.alpha_composite(EDGE, (0, SCENE_Y))
    x, y = cursor[f]
    if x >= 0:
        y += SCENE_Y - CROP
        pts = [(x + px, y + py) for px, py in ARROW]
        d.polygon(pts, fill=(255, 255, 255), outline=(40, 30, 26), width=4)
    k = 0 if t < 4.5 else 1 if t < 8 else 2
    since = t - (0, 4.5, 8)[k]
    img.alpha_composite(faded(TXT_ROOM[k], min(1, since / .3)))
    return img

GRID_CX = bbox_cx('sit')[0]
def seg_outro(t):
    img = BG.copy()
    img.alpha_composite(TXT_OUTRO)
    cols, cw, ch, gap, top = 6, 168, 200, 12, 470
    x0 = (W - cols * cw - (cols - 1) * gap) / 2
    for n in range(N + 1):
        r, c = divmod(n, cols)
        bx, by = x0 + c * (cw + gap), top + r * (ch + gap)
        a = min(1, max(0, (t - n * .03) / .25))
        if a <= 0: continue
        card(img, (bx, by, bx + cw, by + ch), 24)
        if n < N:
            put_cat(img, n, 'sit', frame_of('sit', t + n * .2), 3, bx + cw / 2, by + 178, GRID_CX, shadow=False)
        else:
            d = ImageDraw.Draw(img)
            d.text((bx + cw / 2, by + 78), '+', font=font(84, True), fill=ACC, anchor='mm')
            d.text((bx + cw / 2, by + 150), WORDS['custom'], font=font(30, True), fill=INK, anchor='mm')
    return img

_W = WORDS
TXT_INTRO = text_layer([(_W['intro'][0], 80, True, INK, 300), (_W['intro'][1], 56, True, ACC, 410), (_W['intro'][2], 42, False, SOFT, 490)])
TXT_COLORS = text_layer([(_W['colors'][0], 84, True, INK, 290), (_W['colors'][1], 46, False, SOFT, 395)])
TXT_POSES = text_layer([(_W['poses'][0], 84, True, INK, 260), (_W['poses'][1], 46, False, SOFT, 360)])
TXT_ROOM = [text_layer([(a, 78, True, INK, 300), (b, 44, False, SOFT, 400)]) for a, b in _W['room']]
TXT_EAT = text_layer([(_W['eat'][0], 84, True, INK, 290), (_W['eat'][1], 46, False, SOFT, 395)])
TXT_OUTRO = text_layer([(_W['outro'][0], 84, True, INK, 270), (_W['outro'][1], 46, False, SOFT, 370)]
                       + ([] if BRAND else [('Mewander', 58, True, ACC, 1330), (_W['tagline'], 40, False, SOFT, 1400)]))
if BRAND:
    _logo = Image.open(os.path.join(BRAND, 'mewander-logo-th.png' if LANG == 'th' else 'mewander-logo.png')).convert('RGBA')
    _logo = _logo.resize((600, int(_logo.height * 600 / _logo.width)), Image.LANCZOS)
    TXT_OUTRO.alpha_composite(_logo, ((W - _logo.width) // 2, 1370 - _logo.height // 2))
EDGE = Image.new('RGBA', (W, 90))
for y in range(90):
    a = int(255 * (1 - y / 90) ** 1.6)
    c = BG.getpixel((0, SCENE_Y + y))
    EDGE.paste(c[:3] + (a,), (0, y, W, y + 1))

if os.environ.get('STILLS'):
    shots = [seg_eat(1.0), seg_eat(4.0), seg_poses(2.0), seg_room(6.0), seg_eat(6.5), seg_outro(3.0)]
    sheet = Image.new('RGB', (W * 3 // 3, H * 2 // 3))
    for n, im in enumerate(shots):
        sheet.paste(im.convert('RGB').resize((W // 3, H // 3)), ((n % 3) * W // 3, (n // 3) * H // 3))
    sheet.save(os.environ['STILLS']); sys.exit()

SEGS = [('intro', seg_intro, 2.5), ('colors', seg_colors, COLOR_LEN), ('poses', seg_poses, 4.5), ('eat', seg_eat, 7.5),
        ('room', seg_room, nscene / FPS), ('outro', seg_outro, 3.5)]
SILENT = OUT[:-4] + '.silent.mp4'
if not (os.environ.get('AUDIO_ONLY') and os.path.exists(SILENT)):
    ff = subprocess.Popen(['ffmpeg', '-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', f'{W}x{H}', '-r', str(FPS), '-i', '-',
                           '-c:v', 'libx264', '-preset', 'slow', '-crf', '18', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', SILENT],
                          stdin=subprocess.PIPE)
    n = 0
    for _, fn, dur in SEGS:
        nf = int(round(dur * FPS))
        for i in range(nf):
            t = i / FPS
            img = fn(t)
            if t < .25 and n > 0:
                img = Image.blend(BG, img, t / .25)
            if fn is seg_colors and abs(t - 2.0) < 1e-6:
                img.convert('RGB').save(COVER)
            ff.stdin.write(img.convert('RGB').tobytes())
            n += 1
    ff.stdin.close()
    ff.wait()
    print(f'{n} frames, {n / FPS:.1f} s -> {SILENT}')

# Sound track: music and effects timed to the same segments, then put together with the picture.
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import reel_audio
timeline, at = [], 0.0
for name, _, dur in SEGS:
    nf = int(round(dur * FPS))
    timeline.append((name, at, nf / FPS)); at += nf / FPS
WAV = OUT[:-4] + '.wav'
reel_audio.build(timeline, RD, WAV, frame_of)
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', SILENT, '-i', WAV, '-c:v', 'copy', '-c:a', 'aac', '-b:a', '192k',
                '-shortest', '-movflags', '+faststart', OUT], check=True)
print(f'{OUT} with sound')
