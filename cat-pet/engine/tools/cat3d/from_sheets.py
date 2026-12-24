"""Turns guide sheets of a 3D cat, redrawn as pixel art by an image AI, into frames of 96×80 pixels.
ModelTools.ImportGuideSheets does this for any cat; this one is for a finely drawn sheet, where that importer shrinks the lines away.
Here every pixel gets one of the cat's own colours, thin dark lines (mouth, shut eyes) win over the coat, and the cat gets a clean outline."""
import numpy as np
from PIL import Image
from scipy import ndimage

KEY = (255, 0, 255)

def cells(a):
    """The pink cells of a sheet, row by row: (x0, y0, x1, y1)."""
    m = (a[..., 0] > 200) & (a[..., 2] > 200) & (a[..., 1] < 80)
    def runs(v):
        e = np.flatnonzero(np.diff(np.r_[0, v.astype(int), 0])); return [(int(x), int(y)) for x, y in zip(e[::2], e[1::2]) if y - x > len(v) / 12]
    return [[(x0, y0, x1, y1) for x0, x1 in runs(m.mean(0) > .25)] for y0, y1 in runs(m.mean(1) > .25)]

def inside(a):
    """Where the cat is. Its outline is mixed with the pink around it, so a pixel counts as background from half pink on; loose specks go."""
    a = a.astype(float); pink = np.minimum(a[..., 0], a[..., 2]) - a[..., 1]; light = a.max(-1)
    out = (pink > 105) & (light > 140); lab, n = ndimage.label(~out)
    if n == 0: return ~out
    size = ndimage.sum(~out, lab, range(1, n + 1)); return lab == 1 + int(np.argmax(size))

def kinds(a, pal, ins, near):
    """The palette entry of every pixel; near the pink border only colours that can be there are allowed."""
    top = int(np.argmax(ins.any(1)))
    a = a.astype(float); W = np.array([.9, 1.2, .8]); P = np.array([c for _, c in pal], float)
    d = (((a[..., None, :] - P) * W) ** 2).sum(-1)
    # pink from outside bleeds two pixels into the cat: a purple pixel there is the dark outline
    purple = near & (np.minimum(a[..., 0], a[..., 2]) - a[..., 1] > 34) & (a.max(-1) < 215); k = d.argmin(-1); k[purple] = 0
    # pink belongs to the ears (at the top of the cat) and to the nose and tongue (on white fur); elsewhere it is the washed-out rim of an eye or the bell
    name = [n for n, _ in pal]; pink = [i for i, n in enumerate(name) if n.startswith(('earin', 'nose', 'tongue'))]; white = [i for i, n in enumerate(name) if n.startswith('white')]
    lab, n = ndimage.label(np.isin(k, pink) & ~near, np.ones((3, 3))); rest = d.copy(); rest[..., pink] = 1e9; rest = rest.argmin(-1)
    for i, s in enumerate(ndimage.find_objects(lab), 1):
        s = tuple(slice(max(0, q.start - 2), q.stop + 2) for q in s); m = lab[s] == i; ring = ndimage.binary_dilation(m, iterations=2) & ~m
        if s[0].start > top + 34 and m.sum() < 400 and np.isin(k[s][ring], white).mean() < .45: k[s][m] = rest[s][m]
    return k

def shrink(k, ins, s, x0, y0, w=96, h=80, line=.36):
    """One palette number per art pixel (-1 = nothing). x0, y0: the picture position of the art cell's corner."""
    H, W = k.shape; n = k.max() + 1; Q = 6; o = np.full((h, w), -1); cov = np.zeros((h, w, n + 1))
    ys = np.clip(np.floor(y0 + (np.arange(h * Q) + .5) * s / Q).astype(int), -1, H); xs = np.clip(np.floor(x0 + (np.arange(w * Q) + .5) * s / Q).astype(int), -1, W)
    pad = np.full((H + 2, W + 2), n); pad[1:-1, 1:-1] = np.where(ins, k, n); q = pad[(ys + 1).clip(0, H + 1)][:, (xs + 1).clip(0, W + 1)]
    for c in range(n + 1): cov[..., c] = (q == c).reshape(h, Q, w, Q).mean((1, 3))
    body = cov[..., n] < .5; lab, m = ndimage.label(body); 
    if m > 1: body = lab == 1 + int(np.argmax(ndimage.sum(body, lab, range(1, m + 1))))
    body = ndimage.binary_fill_holes(body) & (cov[..., n] < .8); edge = body & ~ndimage.binary_erosion(body, ndimage.generate_binary_structure(2, 1)); rim = body & ndimage.binary_dilation(edge, np.ones((3, 3))) & ~edge
    c = cov[..., :n].copy(); dark = c[..., 0].copy(); c[..., 0] = 0; best = c.argmax(-1); take = np.where(rim, .66, line); best = np.where(dark >= take, 0, best); best[edge] = 0; o[body] = best[body]; return o

def frame(a, box, pal, ground=None, dx=0.):
    """One cell of a sheet as palette numbers. ground: the row the lowest pixel has to stand on (None keeps the height of the drawing)."""
    x0, y0, x1, y1 = box; c = a[y0:y1, x0:x1]; s = (x1 - x0) / 96; ins = inside(c); near = ins & ~ndimage.binary_erosion(ins, iterations=3); k = kinds(c, pal, ins, near); best = None
    # the drawing has no exact pixel grid: take the reading (shifts of a third of a pixel) with the least mixed pixels
    for px in (-.33, 0, .33):
        for py in (-.33, 0, .33):
            f = shrink(k, ins, s, (px - dx) * s, py * s + (y1 - y0 - 80 * s) / 2); low = int(np.nonzero((f >= 0).any(1))[0].max())
            e = np.abs(np.diff(f, axis=0)).astype(bool).sum() + np.abs(np.diff(f, axis=1)).astype(bool).sum() + 1000 * (ground is None and low > 62)
            if best is None or e < best[0]: best = (e, f)
    f = best[1]
    if ground is not None:
        low = int(np.nonzero((f >= 0).any(1))[0].max()); f = np.roll(f, ground - low, 0)
    return f
