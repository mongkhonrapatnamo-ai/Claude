"""Builds the walk strip from the 8-walk sheet an image AI drew: the legs come from the picture, the head, back and tail from the
guide (the same cat as in every other pose), so the face stays the same and nothing shakes. A bell or whiskers the AI added go.
usage: python3 -I walk_from_sheet.py <ai-sheet> <guide-strip.png> <pack.auracat> <out-strip.png>
guide-strip.png is the third file make_walk_guide.py writes. Put the result in a pack with set_anim.py."""
import json, sys, zipfile
import numpy as np
from PIL import Image

sheet, guide, pack, out = sys.argv[1:5]
W, H, N = 96, 80, 12
im = Image.open(sheet).convert('RGB'); A = np.asarray(im).astype(int)
G = np.asarray(Image.open(guide).convert('RGBA')).astype(int)
kx, ky = im.width / 1576, im.height / 992                        # the guide sheet is 1576x992
C = lambda s: tuple(int(s[i:i + 2], 16) for i in (0, 2, 4))
LINE = C('39090a')
with zipfile.ZipFile(pack) as z: known = {k.lstrip('#') for k in json.loads(z.read('pack.json'))['recolor']}
# the colours of legs and belly: no eye, nose or collar colours down here
PAL = [C(c) for c in ('39090a', 'fa9b3f', 'db702c', 'ca5a17', 'fdf4db', 'fcdfc8', 'e6c5b2', 'caa993', 'b4887d', 'ba7f5d') if c in known]
near = lambda p: min(PAL, key=lambda c: 2 * (c[0] - p[0]) ** 2 + 4 * (c[1] - p[1]) ** 2 + 3 * (c[2] - p[2]) ** 2)

def cut(i, dy):
    """One cell at art size: None = background, else a colour of the pack."""
    x0, y0 = (8 + i % 4 * 392) * kx, (8 + i // 4 * 328) * ky + dy
    o = {}
    for y in range(H):
        for x in range(W):
            cx, cy = x0 + (x * 4 + 2) * kx, y0 + (y * 4 + 2) * ky
            r, g, b = np.median(A[max(0, int(cy - .6)):int(cy + 1.4), max(0, int(cx - .6)):int(cx + 1.4)].reshape(-1, 3), axis=0)
            pink = min(r, b) - g                                 # how much of the magenta ground is in it
            if pink > 110: continue
            o[x, y] = LINE if pink > 22 and b > .45 * r and g < 90 else near((r, g, b))
    return o

def match(dy):
    e = 0
    for i in (0, 4, 9):
        c = cut(i, dy)
        e += sum((G[y, i * W + x, 3] > 0) != ((x, y) in c) for y in range(20, 64) for x in range(10, 80))
    return e
dy = min((-1.5, 0, 1, 2), key=match)

strip = np.zeros((H, W * N, 4), int)
bobs = []
for i in range(N):
    g = G[:, i * W:(i + 1) * W]
    top = int(np.argmax(g[:, 53:60, 3].any(axis=1)))             # the ear tip row tells how far the back dips in this frame
    bob = top - min(int(np.argmax(G[:, k * W + 53:k * W + 60, 3].any(axis=1))) for k in range(N))
    c = cut(i, dy)
    f = np.zeros((H, W, 4), int)
    for y in range(H):
        for x in range(W):
            # guide: head, back, tail, and the chest behind the bell; picture: hips, belly and legs
            seam = (47 if x < 52 else 48 if x < 57 else 49 if x < 59 else 53) + bob
            if y < seam: f[y, x] = g[y, x]
            elif (x, y) in c and 28 <= x <= 72 and y <= 62: f[y, x] = c[x, y] + (255,)
    # single pixels that match none of their neighbours are JPEG noise
    for _ in range(2):
        h = f.copy()
        for y in range(45 + bob, 63):
            for x in range(28, 73):
                nb = [tuple(h[y + b, x + a]) for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1))]
                if tuple(h[y, x]) in nb: continue
                best = max(set(nb), key=nb.count)
                if nb.count(best) >= 3: f[y, x] = best
    # an outline wherever fur would touch the ground colour
    h = f.copy()
    for y in range(45 + bob, 63):
        for x in range(27, 74):
            if h[y, x, 3]: continue
            if any(h[y + b, x + a, 3] and tuple(h[y + b, x + a, :3]) != LINE for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1))): f[y, x] = LINE + (255,)
    # paws are white to the toes, and what shows under the belly is a far leg in shadow
    for y in range(55 + bob, 63):
        for x in range(28, 73):
            if f[y, x, 3] and tuple(f[y, x, :3]) in (C('fa9b3f'), C('db702c'), C('ca5a17')):
                if y >= 59: f[y, x] = C('fcdfc8') + (255,)
                elif 43 <= x <= 53 and y >= 56 + bob: f[y, x] = C('ba7f5d') + (255,)
    strip[:, i * W:(i + 1) * W] = f
    bobs.append(bob)
# the chest above the front legs is the same in every frame (taken from the fifth, where nothing is in front of it)
cx, cy = slice(57, 67), (47, 53)
chest = strip[cy[0] + bobs[4]:cy[1] + bobs[4], 4 * W + cx.start:4 * W + cx.stop].copy()
for i in range(N): strip[cy[0] + bobs[i]:cy[1] + bobs[i], i * W + cx.start:i * W + cx.stop] = chest
Image.fromarray(strip.astype('uint8'), 'RGBA').save(out)
print(f'wrote {out}, sheet offset {dy}')
