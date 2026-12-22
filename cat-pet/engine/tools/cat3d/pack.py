"""Rendered frames → a .auracat pack: at most 64 coat colours in clean ramps (so any coat colour works), soft edges, 8-bit pictures,
and the place of the head and neck in every frame, taken from the skeleton.
usage: python3 pack.py <cat> <folder with .exr frames> <out.auracat> [pixelSize]"""
import colorsys, io, json, os, sys, zipfile
import numpy as np, OpenEXR
from PIL import Image
import poses

W, H = 288, 240
SHADES = dict(base=24, second=11, white=14, earin=4, eye=5, nose=2, collar=4)
KEYS = list(SHADES)
ALPHA = np.array([0, 44, 80, 116, 152, 188, 224, 255])

def srgb(x): x = np.clip(x, 0, 1); return np.where(x <= .0031308, x * 12.92, 1.055 * x ** (1 / 2.4) - .055)

def tone(c, S):
    """Rolls the brightest light off softly, white fur a little more, so white paws keep their shape on a white window."""
    m = c.max(-1, keepdims=True); w = S[..., 2:3]; knee, top = .55 - .07 * w, .97 - .06 * w
    t = np.where(m > knee, knee + (top - knee) * (1 - np.exp(-(m - knee) / (top - knee))), m); c = c * t / np.maximum(m, 1e-6); g = c @ np.array([.3, .59, .11]); return c + (g[..., None] - c) * w * .38

def load(path):
    """(colour 0..1 sRGB, alpha, share of each group) of one frame."""
    C = {}
    for p in OpenEXR.File(path, separate_channels=True).parts:
        for k, c in p.channels.items(): C[k.split('.', 1)[1]] = np.asarray(c.pixels, np.float32)
    g = lambda n: np.stack([C[f'{n}.{q}'] for q in 'RGB'], -1)
    a = np.clip(C['Combined.A'], 0, 1); g1, g2 = g('g1'), g('g2'); oth = g('g3')[..., 0]
    S = np.stack([np.zeros_like(a), g1[..., 0], g1[..., 1], g1[..., 2], g2[..., 0], g2[..., 1], g2[..., 2], oth], -1) / np.maximum(a, 1e-3)[..., None]
    S = np.clip(S, 0, 1); S[..., 0] = np.clip(1 - S.sum(-1), 0, 1); return srgb(tone(g('Combined') / np.maximum(a, 1e-3)[..., None], S)), a, S

def lum(c): return c @ np.array([.30, .59, .11])

def ramp(c, n, tidy):
    """n colours from the darkest to the lightest of a group, each the usual colour at that lightness, all of about one hue."""
    l = lum(c); lo, hi = np.percentile(l, [.4, 99.6]); at = np.linspace(lo, hi, n); w = (hi - lo) / n; R = []
    for x in at:
        k = np.exp(-((l - x) / (w * .9)) ** 2); R.append((c * k[:, None]).sum(0) / max(1e-9, k.sum()))
    R = np.array(R); own = np.median(c[np.abs(l - np.median(l)) < w * 2], 0); ho, so, _ = colorsys.rgb_to_hsv(*own)
    if tidy:
        for i, q in enumerate(R):
            h, s, v = colorsys.rgb_to_hsv(*q); d = (h - ho + .5) % 1 - .5; R[i] = colorsys.hsv_to_rgb((ho + np.clip(d, -.018, .018)) % 1, np.clip(s, so * .72, max(so * 1.5, .04)), v)
    return R

def main():
    cat, src, out = sys.argv[1:4]; px = float(sys.argv[4]) if len(sys.argv) > 4 else 2.
    F = {a: [load(f'{src}/{a}-{i:02d}.exr') for i in range(d['frames'])] for a, d in poses.ANIMS.items()}
    # the colours of every group, from pixels that belong to it almost alone
    pal, slot = [], []
    allf = [f for L in F.values() for f in L]; C = np.concatenate([f[0][f[1] > .97] for f in allf]); S = np.concatenate([f[2][f[1] > .97] for f in allf])
    for g, k in enumerate(KEYS):
        m = S[:, g] > (.9 if g < 3 else .75); c = C[m]; c = c[:: max(1, len(c) // 300000)]
        if len(c) < 30: continue
        R = np.round(ramp(c, SHADES[k], k in ('base', 'second', 'white', 'collar', 'earin')) * 255).astype(int)
        for q in R:
            while tuple(q) in {tuple(z) for z in pal}: q = np.clip(q + [0, 0, 1], 0, 255)
            pal.append(q); slot.append(g)
    table = len(pal)
    # everything else (pupils, bell, mouth, whiskers) keeps its colour: a few dozen shades, none of them near a coat colour
    c = C[S[:, 7] > .6]; c = c[:: max(1, len(c) // 60000)]; im = Image.fromarray(np.round(c * 255).astype(np.uint8)[None]).quantize(44, method=Image.Quantize.MEDIANCUT, kmeans=2); q = np.array(im.getpalette()[:44 * 3]).reshape(-1, 3)
    T = np.array(pal)
    for z in np.unique(q, axis=0):
        for _ in range(12):
            d = np.abs(T - z).max(1)
            if d.min() > 7: break
            z = np.clip(z + np.where(z >= T[d.argmin()], 3, -3), 0, 255)
        pal.append(z); slot.append(7)
    pal, slot = np.array(pal), np.array(slot); P = pal / 255.
    # soft edge pixels use fewer colours, so everything fits 256
    edge = np.zeros(len(pal), bool)
    for g, n in ((0, 8), (1, 4), (2, 5), (7, 2)):
        k = np.where(slot == g)[0]; k = k[np.argsort(lum(P[k]))]; edge[k[np.linspace(len(k) * .1, len(k) * .9 - 1, n).round().astype(int)]] = True
    full = [(0, 0, 0, 0)] + [(*q, 255) for q in pal]; ei = np.where(edge)[0]; full += [(*pal[k], a) for k in ei for a in ALPHA[1:-1]]
    assert len(full) <= 256, len(full)
    count = np.zeros(len(pal), int); shown = {}
    bias = np.zeros(len(pal))
    def index(f, tally=True):
        col, a, S = f; ai = np.where(a * 255 < 22, 0, np.maximum(1, np.abs(a[..., None] * 255 - ALPHA).argmin(-1))); o = np.zeros(a.shape, np.uint8)
        for lim, usable in ((7, np.ones(len(pal), bool)), (None, edge)):
            m = (ai == 7) if lim else (ai > 0) & (ai < 7)
            if not m.any(): continue
            s = S[m]; ok = np.maximum(s, 0)[:, slot] >= np.minimum(.30, s.max(1, keepdims=True) * .999); ok &= usable
            none = ~ok.any(1); ok[none] = usable
            d = ((col[m][:, None] - P[None]) ** 2 * [.9, 1.2, .7]).sum(-1) - .004 * np.maximum(s, 0)[:, slot] - bias; k = np.where(ok, d, 9).argmin(1)
            if lim: o[m] = 1 + k; count[:] += np.bincount(k, minlength=len(pal)) if tally else 0
            else: o[m] = 1 + len(pal) + np.searchsorted(ei, k) * 6 + ai[m] - 1
        return o
    # the most used colour of a group is what a new coat colour is measured from: make it a well lit one
    for L in list(F.values()): [index(f) for f in L[::3]]
    for g, lo, hi in ((0, .42, .78), (1, .40, .80), (2, .40, .88), (6, .35, .85)):
        k = np.where(slot == g)[0]; k = k[np.argsort(lum(P[k]))]
        if len(k) == 0: continue
        cum = np.cumsum(count[k]) / max(1, count[k].sum()); ok = k[(cum > lo) & (cum - count[k] / max(1, count[k].sum()) < hi)]; own = ok[count[ok].argmax()]
        for _ in range(40):
            if count[own] >= count[k].max() * 1.04 or count[own] == count[k].max() and (count[k] == count[own]).sum() == 1: break
            bias[own] += 6e-6; count[:] = 0; [index(f) for L in list(F.values()) for f in L[::5]]
    count[:] = 0; I = {a: [index(f) for f in L] for a, L in F.items()}
    names = ['base', 'second', 'white', 'earin', 'eye', 'nose', 'collar']; rec = {'#%02x%02x%02x' % tuple(pal[k]): names[slot[k]] for k in range(table)}
    for g in range(7):
        k = np.where(slot == g)[0]
        if len(k): b = k[count[k].argmax()]; print(f'{names[g]:7} own #{"%02x%02x%02x" % tuple(pal[b])}  {count[k].sum()} px')
    pts = json.load(open(f'{src}/points.json')); info = json.load(open(f'{src}/info.json')); files, anims = {}, {}
    PL = np.array(full, np.uint8)
    def png(ix):
        im = Image.fromarray(ix, 'P'); im.putpalette(PL[:, :3].tobytes()); b = io.BytesIO(); im.save(b, 'PNG', optimize=True, transparency=bytes(PL[:, 3].tolist())); return b.getvalue()
    for a, d in poses.ANIMS.items():
        files[f'{a}.png'] = png(np.concatenate(I[a], 1)); o = dict(sheet=f'{a}.png', frames=d['frames'], loop=d.get('loop', True))
        if 'ms' in d: o['durations'] = d['ms']
        else: o['fps'] = d['fps']
        if a in info['stride']: o['stride'] = info['stride'][a]
        o['points'] = pts[a]; anims[a] = o
    files['preview.png'] = png(I['sit'][0])
    meta = dict(format=1, id=info['id'], name=info['name'], name_th=info['name_th'], author='Aura Desk', license='Free to use and change', kind='sprite', cell=dict(w=W, h=H), anchor=dict(x=144, y=186), smooth=True, faces='right', pixelSize=px, recolorMode='shade', recolor=rec, animations=anims)
    with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as z:
        z.writestr('pack.json', json.dumps(meta, ensure_ascii=False, indent=1)); [z.writestr(k, v) for k, v in files.items()]
    print(f'{out}: {len(anims)} poses, {sum(d["frames"] for d in poses.ANIMS.values())} frames, {table} coat colours, {len(full)} in all, {os.path.getsize(out) / 1e6:.2f} MB')

if __name__ == '__main__': main()
