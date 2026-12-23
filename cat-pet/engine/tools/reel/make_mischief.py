"""Draws the desktop round the recorded mischief scene (tools/CatPet.Snapshots/MischiefScene.cs): a 1280x720 clip, 30 fps, with sound.
Needs Pillow, numpy, ffmpeg and the free font Fredoka (SIL Open Font License). From cat-pet/engine:
  dotnet run --project tools/CatPet.Snapshots -c Release -- --mischief <scene-dir> <cat.auracat> <other cat.auracat>
  python3 -I tools/reel/make_mischief.py <scene-dir> <fonts-dir> <out.mp4>
STILLS=<file.png> AT=<frame,frame,...> saves a sheet of stills instead."""
import json, math, os, subprocess, sys, wave
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

SD, FD, OUT = sys.argv[1:4]
W, H, FPS, LINE = 1280, 720, 30, 672
LOG = [json.loads(x) for x in open(os.path.join(SD, 'log.jsonl'))]
INK, PANEL, SOFT, BLUE, RED = (34, 40, 58), (250, 251, 254), (226, 231, 241), (84, 132, 255), (232, 72, 76)
CAPTIONS = [((0, 1), 'Leave your mouse alone for a moment...'), ((1, 2), '...and it becomes a toy'), ((2, 4), 'Buttons are fun too'), ((4, 8), 'It asks before it closes an app')]
_f, _t = {}, {}

def font(px, weight=600):
    if (px, weight) not in _f:
        f = ImageFont.truetype(os.path.join(FD, 'Fredoka[wdth,wght].ttf'), px); f.set_variation_by_axes([weight, 100]); _f[(px, weight)] = f
    return _f[(px, weight)]

def text(im, x, y, s, px, fill, weight=500, anchor='lm'): ImageDraw.Draw(im).text((x, y), s, font=font(px, weight), fill=fill, anchor=anchor)
def clamp(x): return min(1., max(0., x))
def smooth(x): x = clamp(x); return x * x * (3 - 2 * x)

def wall():
    y, x = np.mgrid[0:H, 0:W].astype(float)
    c = np.zeros((H, W, 3)); t = (y / H)[..., None]
    c[:] = np.array([255, 214, 190]) * (1 - t) + np.array([176, 196, 255]) * t
    for base, amp, fr, ph, col in ((430, 60, .0042, .4, (196, 176, 236)), (520, 46, .0068, 2.1, (150, 146, 226)), (600, 34, .0095, .9, (112, 122, 208))):
        h = base + amp * np.sin(x[0] * fr + ph) + amp * .4 * np.sin(x[0] * fr * 2.3 + ph * 2)
        a = np.clip(y - h[None, :], 0, 1)[..., None]; c = c * (1 - a) + np.array(col) * a
    d = np.hypot(x - 1010, y - 190); a = np.clip(74 - d, 0, 1)[..., None]; c = c * (1 - a) + np.array([255, 244, 214]) * a
    im = Image.fromarray(c.astype(np.uint8)).convert('RGBA'); d = ImageDraw.Draw(im)
    d.rectangle((0, LINE, W, H), fill=(28, 34, 54)); d.line((0, LINE, W, LINE), fill=(70, 80, 116), width=1)
    for i, col in enumerate(((84, 132, 255), (255, 184, 77), (86, 199, 138), (190, 120, 240))):
        d.rounded_rectangle((W / 2 - 86 + i * 46, LINE + 10, W / 2 - 58 + i * 46, LINE + 38), 8, fill=col)
    text(im, W - 18, LINE + 24, '17:00', 17, (220, 226, 242), anchor='rm')
    return im

def window(w, k):
    x0, y0, x1, y1 = w['box']; bw, bh = int(x1 - x0), int(y1 - y0)
    im = Image.new('RGBA', (bw, bh), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    d.rounded_rectangle((0, 0, bw - 1, bh - 1), 12, fill=PANEL); d.rounded_rectangle((0, 0, bw - 1, 30), 12, fill=SOFT); d.rectangle((0, 16, bw - 1, 30), fill=SOFT)
    text(im, 14, 15, w['Title'], 17, INK)
    for i, n in enumerate(('close', 'max', 'min')):
        cx, cy = bw - 46.5 * i - 23, 15; hot = w['Gone'] == n
        if hot: d.rectangle((bw - 46.5 * (i + 1), 0, bw - 46.5 * i, 30), fill=RED if n == 'close' else (200, 208, 224))
        col = (255, 255, 255) if hot and n == 'close' else INK
        if n == 'min': d.line((cx - 6, cy + 1, cx + 6, cy + 1), fill=col, width=2)
        if n == 'max': d.rectangle((cx - 5, cy - 5, cx + 5, cy + 5), outline=col, width=2)
        if n == 'close': d.line((cx - 5, cy - 5, cx + 5, cy + 5), fill=col, width=2); d.line((cx - 5, cy + 5, cx + 5, cy - 5), fill=col, width=2)
    if w['Title'] == 'Notes':
        text(im, 26, 62, 'To do', 26, INK, 600)
        for i, s in enumerate(('Water the plants', 'Buy cat food', 'Reply to emails', 'Finish the report')):
            y = 100 + i * 36; d.rounded_rectangle((28, y - 10, 48, y + 10), 5, outline=BLUE, width=2); text(im, 62, y, s, 20, INK)
    else:
        text(im, bw / 2, 68, 'My summer holiday', 26, INK, 600, 'mm')
        for i in range(8): d.rounded_rectangle((60, 104 + i * 24, bw - 60 - (i * 97 % 160 if i % 3 == 2 else 0), 112 + i * 24), 4, fill=(206, 212, 226))
    if k < 1: im = im.resize((max(1, int(bw * (.55 + .45 * k))), max(1, int(bh * (.55 + .45 * k)))), Image.LANCZOS); im.putalpha(im.getchannel('A').point(lambda p: int(p * k)))
    down = (1 - k) * 260 if w['Gone'] == 'min' else 0
    return im, int(x0 + (bw - im.width) / 2), int(y0 + (bh - im.height) / 2 + down)

SHADOW = {}
def draw(n):
    e = LOG[n]; im = WALL.copy()
    for w in e['wins']:
        k = smooth(w['open'])
        if k <= 0: continue
        p, x, y = window(w, k)
        sh = Image.new('RGBA', (p.width + 60, p.height + 60), (0, 0, 0, 0)); ImageDraw.Draw(sh).rounded_rectangle((30, 38, 30 + p.width, 38 + p.height), 14, fill=(40, 40, 90, int(90 * k)))
        im.alpha_composite(sh.filter(ImageFilter.GaussianBlur(12)), (max(0, x - 30), max(0, y - 30))); im.alpha_composite(p, (max(0, x), max(0, y)))
    im.alpha_composite(Image.open(os.path.join(SD, f'f{n:04d}.png')).convert('RGBA'))
    d = ImageDraw.Draw(im)
    for s in e['say']:
        f = font(21, 600); bw = f.getlength(s['text']) + 28; cx = min(W - bw / 2 - 8, max(bw / 2 + 8, s['x'])); y = max(26, s['y'] - 30)
        d.rounded_rectangle((cx - bw / 2, y - 18, cx + bw / 2, y + 18), 16, fill=(255, 255, 255), outline=INK, width=2)
        d.polygon([(cx - 8, y + 17), (cx + 8, y + 17), (cx, y + 27)], fill=(255, 255, 255)); d.line((cx - 8, y + 18, cx, y + 27, cx + 8, y + 18), fill=INK, width=2)
        text(im, cx, y, s['text'], 21, INK, 600, 'mm')
    mx, my = e['mouse']
    d.polygon([(mx + a, my + b) for a, b in ((0, 0), (0, 25), (6, 19.5), (10.5, 30), (15, 28), (10.8, 18), (19, 18))], fill=(255, 255, 255), outline=(20, 22, 34), width=2)
    for (a, b), s in CAPTIONS:
        if a <= e['phase'] < b:
            first = next(i for i, x in enumerate(LOG) if x['phase'] >= a); k = smooth((n - first) / 9)
            cap = Image.new('RGBA', (W, 80), (0, 0, 0, 0)); f = font(34, 600); bw = f.getlength(s) + 56
            ImageDraw.Draw(cap).rounded_rectangle((W / 2 - bw / 2, 10, W / 2 + bw / 2, 66), 28, fill=(28, 34, 54, int(225 * k))); text(cap, W / 2, 38, s, 34, (255, 255, 255, int(255 * k)), 600, 'mm')
            im.alpha_composite(cap, (0, 14))
    return im.convert('RGB')

def sound(path):
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import reel_audio as ra
    SR = ra.SR; mix = np.zeros(int(len(LOG) / FPS * SR) + SR)
    meow = ra.read_wav(os.path.join(os.path.dirname(SD.rstrip('/')), 'xmas', 'shots', 'meow.wav')) if os.path.exists(os.path.join(os.path.dirname(SD.rstrip('/')), 'xmas', 'shots', 'meow.wav')) else None
    prev = None
    for n, e in enumerate(LOG):
        t = n / FPS
        for s in e['events']:
            if s == 'min': ra.put(mix, ra.tick(), t, 1.4); ra.put(mix, ra.whoosh(.3), t + .03, .7)
            if s == 'close': ra.put(mix, ra.tick(), t, 1.4); ra.put(mix, ra.pop(420, .14), t + .03, .9)
            if s == 'meow' and meow is not None: ra.put(mix, meow, t, .5)
        if prev:
            va = e['mouse'][0] - prev['mouse'][0]
            if not e['mine'] and abs(va) > 4 and abs(va - prev.get('v', 0)) > 4: ra.put(mix, ra.swipe(), t - .03, .7); ra.put(mix, ra.bonk(330), t, .35)
            e['v'] = va
            for c, p in zip(e['say'], prev['say'] + [None] * 9):
                if p is None or c['text'] != p['text']: ra.put(mix, ra.blip(784 if 'in 3' in c['text'] else 880 if c['text'][0] in '21' else 1046, .16), t, .4)
        prev = e
    mix = np.tanh(mix * 1.1); mix *= .7 / max(1e-6, np.abs(mix).max())
    with wave.open(path, 'wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((mix[:int(len(LOG) / FPS * SR)] * 32767).astype(np.int16).tobytes())

WALL = wall()
if __name__ == '__main__':
    if os.environ.get('STILLS'):
        at = [int(x) for x in os.environ['AT'].split(',')]; sheet = Image.new('RGB', (3 * W // 2, -(-len(at) // 3) * H // 2))
        for i, n in enumerate(at): sheet.paste(draw(n).resize((W // 2, H // 2), Image.LANCZOS), (i % 3 * W // 2, i // 3 * H // 2))
        sheet.save(os.environ['STILLS']); sys.exit()
    if 'RANGE' in os.environ:
        a, b = map(int, os.environ['RANGE'].split('-'))
        ff = subprocess.Popen(['ffmpeg', '-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', f'{W}x{H}', '-r', str(FPS), '-i', '-', '-c:v', 'libx264', '-preset', 'medium', '-crf', '20', '-threads', '1', '-pix_fmt', 'yuv420p', OUT], stdin=subprocess.PIPE)
        for n in range(a, b): ff.stdin.write(draw(n).tobytes())
        ff.stdin.close(); sys.exit(ff.wait())
    parts = os.cpu_count() or 2; cut = [round(len(LOG) * i / parts) for i in range(parts + 1)]; jobs = []
    for i in range(parts):
        piece = OUT[:-4] + f'.part{i}.mp4'; jobs.append((piece, subprocess.Popen([sys.executable, '-I', os.path.abspath(__file__), SD, FD, piece], env=dict(os.environ, RANGE=f'{cut[i]}-{cut[i + 1]}'))))
    wav = OUT[:-4] + '.wav'; sound(wav)
    if any(j.wait() for _, j in jobs): sys.exit('a part failed')
    lst = OUT[:-4] + '.txt'
    with open(lst, 'w') as f: f.write(''.join(f"file '{os.path.abspath(p)}'\n" for p, _ in jobs))
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'concat', '-safe', '0', '-i', lst, '-i', wav, '-c:v', 'copy', '-c:a', 'aac', '-b:a', '160k', '-shortest', '-movflags', '+faststart', OUT], check=True)
    for p in [q for q, _ in jobs] + [lst, wav]: os.path.exists(p) and os.remove(p)
    print(f'{len(LOG)} frames, {len(LOG) / FPS:.1f} s -> {OUT}')
