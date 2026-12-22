"""Pictures made from a finished pack: an overview of all poses, a moving picture (walk, sit, sleep), and the guide sheets for an
image AI that redraws the cat as pixel art (same cells as design/cat/guides, so ModelTools.ImportGuideSheets reads the result).
usage: python3 show.py <pack.auracat> <folder>"""
import io, json, os, sys, zipfile
import numpy as np
from PIL import Image, ImageDraw, ImageFont

THAI = dict(idle='ยืน', walk='เดิน', run='วิ่ง', sit='นั่ง', loaf='หมอบ', sleep='นอนหลับ', groom='เลียขน', stretch='บิดขี้เกียจ', yawn='หาว', meow='ร้องเหมียว', knead='นวดแป้ง', crouch='ซุ่ม', jump='กระโดด', bat='ตะปบ', eat='กินข้าว', lookup='เงยหน้า', pet='ถูกลูบ', held='ถูกอุ้ม')
BEST = dict(idle=0, walk=3, run=3, sit=0, loaf=0, sleep=0, groom=3, stretch=4, yawn=6, meow=2, knead=9, crouch=0, jump=1, bat=3, eat=6, lookup=0, pet=2, held=0)
SHEETS = {'1-move': ['walk:0', 'walk:4', 'run', 'idle'], '2-rest': ['sit', 'loaf', 'sleep', 'groom'], '3-gesture': ['stretch', 'yawn', 'meow', 'knead'], '4-play': ['crouch', 'jump', 'bat', 'eat'], '5-people': ['lookup', 'pet', 'held']}
PICK = dict(run=(0, 2, 5, 7), stretch=(1, 4, 9, 13), yawn=(2, 4, 6, 9), meow=(1, 2, 4, 6), bat=(0, 2, 4, 7), eat=(0, 1, 4, 6))

def read(pack):
    with zipfile.ZipFile(pack) as z:
        m = json.loads(z.read('pack.json')); w, h = m['cell']['w'], m['cell']['h']; F = {}
        for a, d in m['animations'].items():
            im = Image.open(io.BytesIO(z.read(d['sheet']))).convert('RGBA'); F[a] = [im.crop((i * w, 0, i * w + w, h)) for i in range(d['frames'])]
    return m, F

def font(n):
    for f in ('/usr/share/fonts/opentype/tlwg/Loma-Bold.otf', '/usr/share/fonts/truetype/freefont/FreeSerifBold.ttf'):
        if os.path.exists(f): return ImageFont.truetype(f, n)
    return ImageFont.load_default(n)

def overview(m, F, path):
    C, cw, ch = 6, 300, 296; W, H = C * cw + 40, 3 * ch + 40; im = Image.new('RGBA', (W, H), (244, 239, 230, 255)); d = ImageDraw.Draw(im); tone = [(223, 232, 243), (252, 231, 200), (227, 220, 242)]; f = font(23)
    for k, a in enumerate(THAI):
        x, y = 20 + k % C * cw, 20 + k // C * ch; d.rounded_rectangle((x + 6, y + 6, x + cw - 6, y + ch - 6), 22, fill=tone[(k + k // C) % 3]); im.alpha_composite(F[a][BEST[a]], (x + 6, y + 12)); t = THAI[a]; d.text((x + cw / 2 - d.textlength(t, font=f) / 2, y + ch - 50), t, font=f, fill=(47, 42, 51))
    im.convert('RGB').save(path)

def moving(m, F, path, n=48, ms=70):
    w, h = 288, 200; st = m['animations']['walk']['stride']; G = []; f = font(20)
    def at(a, t):
        d = m['animations'][a]; L = d.get('durations') or [1000 / d['fps']] * d['frames']; t = t * sum(L)
        for i, q in enumerate(L):
            t -= q
            if t < 0: return F[a][i]
        return F[a][-1]
    for i in range(n):
        im = Image.new('RGBA', (w * 3, h + 34), (223, 232, 243, 255)); d = ImageDraw.Draw(im)
        for k, c in ((1, (252, 231, 200)), (2, (227, 220, 242))): d.rectangle((k * w, 0, (k + 1) * w, h + 34), fill=c)
        for k, (a, q) in enumerate((('walk', F['walk'][i % 12]), ('sit', at('sit', i / n)), ('sleep', at('sleep', i / n)))):
            y = 176; d.line((k * w, y, k * w + w - 1, y), fill=(130, 130, 140), width=2)
            if k == 0:
                for j in range(-1, 9): x = j * st - i / 12 * st % st; d.line((x, y, x - 5, y + 7), fill=(130, 130, 140), width=2) if 0 < x < w else None
            im.alpha_composite(q.crop((0, 10, 288, 210)), (k * w, 0)); t = THAI[a]; d.text((k * w + w / 2 - d.textlength(t, font=f) / 2, h + 1), t, font=f, fill=(47, 42, 51))
        G.append(im.convert('RGB'))
    big = Image.new('RGB', (G[0].width, G[0].height * 4)); [big.paste(G[j * n // 4], (0, j * G[0].height)) for j in range(4)]; pal = big.quantize(255, method=Image.Quantize.MEDIANCUT, kmeans=2)
    G = [g.quantize(palette=pal, dither=Image.Dither.NONE) for g in G]; G[0].save(path, save_all=True, append_images=G[1:], duration=ms, loop=0, optimize=False, disposal=1)

def guides(m, F, folder, name):
    Q, gap = 4, 8; W, H = 96 * Q, 80 * Q
    for s, rows in SHEETS.items():
        im = Image.new('RGBA', (gap + 4 * (W + gap), gap + len(rows) * (H + gap)), (0x2a, 0x2a, 0x33, 255))
        for r, row in enumerate(rows):
            a, _, st = row.partition(':'); n = len(F[a])
            for c in range(4):
                i = round((int(st or 0) + c) * n / 8) % n if a == 'walk' else PICK.get(a, [round(j * n / 4) % n for j in range(4)])[c] if n > 4 else c
                x, y = gap + c * (W + gap), gap + r * (H + gap); cell = Image.new('RGBA', (W, H), (255, 0, 255, 255)); ImageDraw.Draw(cell).rectangle((0, 62 * Q, W, 62 * Q + 1), fill=(0xd0, 0, 0xd0, 255))
                q = F[a][i].resize((W, H), Image.LANCZOS); al = q.getchannel('A').point(lambda v: 255 if v > 127 else 0); q.putalpha(al); cell.alpha_composite(q); im.paste(cell, (x, y))
        im.convert('RGB').save(f'{folder}/{name}-{s}.png', optimize=True)

def main():
    pack, out = sys.argv[1:3]; os.makedirs(out, exist_ok=True); m, F = read(pack); n = m['id']
    overview(m, F, f'{out}/{n}-poses.png'); moving(m, F, f'{out}/{n}-moving.gif'); guides(m, F, out, n)
    for f in sorted(os.listdir(out)): print(f, os.path.getsize(f'{out}/{f}') // 1024, 'KB')

if __name__ == '__main__': main()
