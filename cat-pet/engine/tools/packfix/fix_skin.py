"""Makes the AI cat (moji-ai) look like one cat in every pose.
The poses were drawn on different sheets, so the coat turned from yellow-orange (walking) to pink-orange (yawning, meowing,
kneading, stretching), the tip of the tail turned white in some poses, a dark speck blinked in front of the nose while walking,
and in the third meow frame the cat hopped 5 pixels aside and grew a second tail. This repairs the pictures only:
  1. specks of 1 or 2 pixels away from the cat are removed;
  2. the pink-orange shades become the walking cat's shades;
  3. the white tail tip becomes orange in stretch, knead, yawn and meow;
  4. odd pixels inside the coat with the colour of the nose, collar, eyes or white fur take the coat's colour (they do not
     show on the orange cat, but turn into brown and red spots on a white or grey one);
  5. the third meow frame keeps its open mouth but uses the body, place and tail of the second frame.
Frame counts, timing, places and every other file stay the same. It is safe to run twice, and works on a pack with extra
poses (climbing). Usage: python3 -I tools/packfix/fix_skin.py <in.auracat> <out.auracat>"""
import io, json, sys, zipfile
from collections import deque
from PIL import Image

SAME = {'f99760': 'fa9b3f', 'f9a262': 'fa9b3f', 'c96439': 'db702c', 'bf6042': 'db702c',
        'c95c27': 'ca5a17', 'c4591f': 'ca5a17', 'bf5922': 'ca5a17', '5c1310': '39090a'}
SAME = {tuple(bytes.fromhex(a)): tuple(bytes.fromhex(b)) for a, b in SAME.items()}
WHITE = {tuple(bytes.fromhex(a)) for a in ('fdf4db', 'fcdfc8')}
WHITE_DARK = {tuple(bytes.fromhex(a)) for a in ('dfb495', 'e6c5b2', 'caa993', 'b4887d', 'baa48a')}
COAT, COAT_DARK = tuple(bytes.fromhex('fa9b3f')), tuple(bytes.fromhex('db702c'))

def parts(im, keep):
    """Groups of touching pixels (corners count) for which keep(pixel) holds."""
    w, h = im.size
    px = im.load()
    left = {(x, y) for y in range(h) for x in range(w) if keep(px[x, y])}
    while left:
        q = deque([left.pop()]); part = [q[0]]
        while q:
            x, y = q.popleft()
            for p in ((x + dx, y + dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1)):
                if p in left:
                    left.remove(p); q.append(p); part.append(p)
        yield part

def fix_frame(name, im):
    px = im.load()
    groups = sorted(parts(im, lambda p: p[3] > 0), key=len)
    for part in groups[:-1]:
        if len(part) <= 2:
            for p in part: px[p] = (0, 0, 0, 0)
    for y in range(im.height):
        for x in range(im.width):
            r, g, b, a = px[x, y]
            if a and (r, g, b) in SAME: px[x, y] = SAME[r, g, b] + (a,)
    if name in ('stretch', 'knead', 'yawn', 'meow'):
        for part in parts(im, lambda p: p[3] > 0 and p[:3] in WHITE | WHITE_DARK):
            cx = sum(x for x, _ in part) / len(part); cy = sum(y for _, y in part) / len(part)
            raised = cx < 40 and cy < 48                                      # a tail held up
            for p in part:
                curled = name in ('yawn', 'meow') and p[0] <= 48 and p[1] > 50   # a tail around the feet, next to the paws
                if raised or curled: px[p] = (COAT if px[p][:3] in WHITE else COAT_DARK) + (px[p][3],)

def fix_spots(im, slots):
    """Small groups of non-coat colours with (nearly) only coat around them become the coat colour next to them."""
    px = im.load()
    coat = {c for c, slot in slots.items() if slot.split('+')[0].split('-')[0] in ('base', 'second')}
    line = {c for c, slot in slots.items() if slot.startswith('outline')}
    n = 0
    for part in list(parts(im, lambda p: p[3] > 0 and p[:3] not in coat and p[:3] not in line)):
        if len(part) > 4: continue
        inside = set(part)
        rim = [px[q] for q in {(x + dx, y + dy) for x, y in part for dx in (-1, 0, 1) for dy in (-1, 0, 1)} - inside
               if 0 <= q[0] < im.width and 0 <= q[1] < im.height]
        near = [p for p in rim if p[3] and p[:3] in coat]
        if len(near) < .6 * len(rim): continue
        to = max(sorted(set(near)), key=near.count)
        for p in part: px[p] = to[:3] + (px[p][3],); n += 1
    # Lone shaded pixels in the plain coat (scanning noise, not a shadow or a stripe): they show on a white cat.
    plain = {COAT, tuple(bytes.fromhex('f9943e'))}
    for part in list(parts(im, lambda p: p[3] > 0 and p[:3] in coat - plain)):
        if len(part) > 3: continue
        inside = set(part)
        rim = [px[q] for q in {(x + dx, y + dy) for x, y in part for dx in (-1, 0, 1) for dy in (-1, 0, 1)} - inside
               if 0 <= q[0] < im.width and 0 <= q[1] < im.height]
        if sum(p[3] > 0 and p[:3] in plain for p in rim) < .6 * len(rim): continue
        for p in part: px[p] = COAT + (px[p][3],); n += 1
    return n

def fix_meow(frames):
    """Frame 3 = frame 2 with the open mouth of frame 3, moved back to where the cat sits."""
    if len(frames) != 4: return
    base, wide = frames[1], frames[2]
    box = wide.getbbox()
    if box[2] - box[0] <= base.getbbox()[2] - base.getbbox()[0] + 4: return   # done before
    head = Image.new('RGBA', wide.size)
    head.paste(wide.crop((0, 0, wide.width, NECK)), (-5, 0))
    out = base.copy()
    out.paste((0, 0, 0, 0), (0, 0, out.width, NECK))
    out.alpha_composite(head)
    frames[2] = out

NECK = 41

def main(src, dst):
    with zipfile.ZipFile(src) as z:
        entries = [(i, z.read(i.filename)) for i in z.infolist()]
    files = {i.filename: data for i, data in entries}
    pack = json.loads(files['pack.json'])
    if pack.get('id') != 'moji-ai': sys.exit('this fix is for the moji-ai pack')
    cw, ch = pack['cell']['w'], pack['cell']['h']
    slots = {tuple(bytes.fromhex(c.lstrip('#'))): slot for c, slot in pack['recolor'].items()}
    for name, a in pack['animations'].items():
        sheet = Image.open(io.BytesIO(files[a['sheet']])).convert('RGBA')
        old = sheet.copy()
        row = a.get('row', 0) * ch
        frames = [sheet.crop((k * cw, row, (k + 1) * cw, row + ch)) for k in range(a['frames'])]
        if name == 'meow': fix_meow(frames)
        for f in frames:
            fix_frame(name, f)
            fix_spots(f, slots)
        for k, f in enumerate(frames): sheet.paste(f, (k * cw, row))
        o, n = old.tobytes(), sheet.tobytes()
        changed = sum(o[i:i + 4] != n[i:i + 4] for i in range(0, len(o), 4))
        print(f'{name:12} {a["frames"]} frames, {changed} pixels changed')
        if changed:
            buf = io.BytesIO(); sheet.save(buf, 'PNG', optimize=True); files[a['sheet']] = buf.getvalue()
    with zipfile.ZipFile(dst, 'w', zipfile.ZIP_DEFLATED) as z:
        for i, _ in entries: z.writestr(i.filename, files[i.filename])
    print('->', dst)

if __name__ == '__main__': main(*sys.argv[1:3])
