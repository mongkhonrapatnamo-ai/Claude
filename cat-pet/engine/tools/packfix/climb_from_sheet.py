"""Cuts the climbing poses of the pixel cat out of the two sheets an image AI drew over our guides (guides/make_climb_guide.py and
guides/make_climb_back_guide.py), in the colours the pack can recolour.
usage: python3 -I climb_from_sheet.py <side-sheet> <back-sheet> <pack.auracat> <out-folder>
writes climb, climbup, climbhold, climbback, climbbackup and climbbackhold .png there. Put them in a pack with set_anim.py add=true."""
import io, json, os, sys, zipfile
import numpy as np
from PIL import Image

side, back, pack, out = sys.argv[1:5]
W, H = 96, 80
C = lambda s: tuple(int(s[i:i + 2], 16) for i in (0, 2, 4))
LINE = C('39090a')
with zipfile.ZipFile(pack) as z:
    # The colours the cat has when it walks and sits. The pack knows a few more, for other poses; mixed in they would look like spots.
    p = json.loads(z.read('pack.json')); known = set()
    for n in ('walk', 'idle', 'sit'):
        a = np.asarray(Image.open(io.BytesIO(z.read(p['animations'][n]['sheet']))).convert('RGBA'))
        known |= {tuple(int(v) for v in c) for c in np.unique(a[a[..., 3] > 0][:, :3], axis=0)}
    known = [c for c in (C(k.lstrip('#')) for k in p['recolor']) if c in known]
# The pink of the nose and the dull orange are close to fur that the AI painted a little too red, so they must fit well to be taken.
rare = {C('c98068'): 9000, C('e2966d'): 5000, C('ad5e45'): 1500, C('903a2e'): 1000, C('88672c'): 1500, C('87875b'): 1500}
near = lambda p: min(known, key=lambda c: 2 * (c[0] - p[0]) ** 2 + 4 * (c[1] - p[1]) ** 2 + 3 * (c[2] - p[2]) ** 2 + rare.get(c, 0))


def cut(A, kx, ky, row, col, dx, dy, gone):
    """One cell at art size. gone(x, y): a place where one of the guide's lines runs."""
    x0, y0 = (8 + col * 392) * kx + dx, (8 + row * 328) * ky + dy
    f = np.zeros((H, W, 4), int)
    for y in range(H):
        for x in range(W):
            cx, cy = x0 + (x * 4 + 2) * kx, y0 + (y * 4 + 2) * ky
            r, g, b = np.median(A[max(0, int(cy - .6)):int(cy + 1.4), max(0, int(cx - .6)):int(cx + 1.4)].reshape(-1, 3), axis=0)
            pink = min(r, b) - g                                 # how much of the magenta ground is in it
            if pink > 100 or (gone(x, y) and pink > 40): continue
            f[y, x] = (LINE if pink > 26 and b > .45 * r and g < 90 else near((r, g, b))) + (255,)
    return f


def clean(f):
    around = ((1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1))
    at = lambda h, x, y: tuple(h[y, x]) if 0 <= x < W and 0 <= y < H else (0, 0, 0, 0)
    # What does not hang together with the cat is a shadow or a piece of the frame round the cell.
    left = {(x, y) for y in range(H) for x in range(W) if f[y, x, 3]}
    parts = []
    while left:
        todo, part = [left.pop()], set()
        while todo:
            x, y = todo.pop(); part.add((x, y))
            for a, b in around:
                if (x + a, y + b) in left: left.discard((x + a, y + b)); todo.append((x + a, y + b))
        parts.append(part)
    for part in sorted(parts, key=len)[:-1]:
        for x, y in part: f[y, x] = 0
    # Single pixels that match none of their neighbours are noise; eyes and nose are left alone.
    keep = {c + (255,) for c in known if c[1] > c[0] + 12 or (c[0] > 180 and 60 < c[1] < 140 and c[2] > 90)}
    for _ in range(2):
        h = f.copy()
        for y in range(H):
            for x in range(W):
                nb = [at(h, x + a, y + b) for a, b in around]
                me = at(h, x, y)
                if me in nb or me in keep: continue
                best = max(set(nb), key=nb.count)
                if nb.count(best) >= 4: f[y, x] = best
    # An outline wherever the fur would touch what is behind it.
    h = f.copy()
    for y in range(1, H - 1):
        for x in range(1, W - 1):
            if not h[y, x, 3] and any(h[y + b, x + a, 3] and tuple(h[y + b, x + a, :3]) != LINE for a, b in around[:4]): f[y, x] = LINE + (255,)
    return f


def sheet(path, rows):
    im = Image.open(path).convert('RGB'); A = np.asarray(im).astype(int)
    kx, ky = im.width / 1576, im.height / 1320
    for names, cells, gone in rows:
        # The picture may be shifted by a pixel or two: where the dark outline is sharpest, the grid fits best.
        def score(d):
            e = 0
            for row, col in cells[:4]:
                x0, y0 = (8 + col * 392) * kx + d[0], (8 + row * 328) * ky + d[1]
                gx = (x0 + (np.arange(W) * 4 + 2) * kx).astype(int); gy = (y0 + (np.arange(H) * 4 + 2) * ky).astype(int)
                e += sum(np.abs(A[np.ix_(np.clip(gy + a, 0, im.height - 1), np.clip(gx + b, 0, im.width - 1))] - A[np.ix_(np.clip(gy, 0, im.height - 1), np.clip(gx, 0, im.width - 1))]).sum()
                         for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1)))
            return e
        d = min(((x / 2, y / 2) for x in range(-3, 4) for y in range(-3, 4)), key=score)
        strip = np.concatenate([clean(cut(A, kx, ky, r, c, *d, gone)) for r, c in cells], axis=1)
        Image.fromarray(strip.astype('uint8'), 'RGBA').save(os.path.join(out, names + '.png'))
        print(names, strip.shape[1] // W, 'frames, grid moved by', d)


os.makedirs(out, exist_ok=True)
row = lambda *rs: [(r, c) for r in rs for c in range(4)]
sheet(side, [('climb', row(0, 1), lambda x, y: x >= 62), ('climbup', row(2), lambda x, y: x in (37, 38, 39) or y in (47, 48, 49)), ('climbhold', row(3), lambda x, y: x >= 62)])
sheet(back, [('climbback', row(0, 1), lambda x, y: y > 74), ('climbbackup', row(2), lambda x, y: y in (39, 40, 41, 42) or y > 68), ('climbbackhold', row(3), lambda x, y: y > 68)])
