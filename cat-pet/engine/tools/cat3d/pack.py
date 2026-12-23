"""Rendered frames → a .auracat pack: at most 64 coat colours in clean ramps (so any coat colour works), soft edges, 8-bit pictures,
and the place of the head and neck in every frame, taken from the skeleton. A furry cat keeps the colours of its picture; a smooth cat
is painted here, light by light (see Smooth).
usage: python3 pack.py <cat> <folder with .exr frames> <out.auracat> [pixelSize] [<out with climbing poses.auracat>]
The engine skips poses it does not know with a warning, so the climbing poses go into a second file until it knows them."""
import colorsys, io, json, os, sys, zipfile
import numpy as np, OpenEXR
from PIL import Image
import cats, poses

W, H = 288, 240
SHADES = dict(base=24, second=11, white=14, earin=4, eye=5, nose=2, collar=4)
KEYS = list(SHADES)
KNOWN = list(poses.ANIMS)          # without the climbing poses: every colour choice must hold for these alone and for all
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
    R = np.array(R); own = np.median(c[np.abs(l - np.median(l)) < w * 2], 0); ho, _, so = colorsys.rgb_to_hls(*own)
    if tidy:             # one hue, and shadows hardly more colourful than the coat: the engine multiplies that on bright coats
        for i, q in enumerate(R):
            h, li, s = colorsys.rgb_to_hls(*q); d = (h - ho + .5) % 1 - .5; R[i] = colorsys.hls_to_rgb((ho + np.clip(d, -.018, .018)) % 1, li, np.clip(s, so * .80, so * 1.10))
    return R

def fur_colours(s_, src):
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
    count = np.zeros(len(pal), int); bias = np.zeros(len(pal)); ratio = np.median(lum(C[S[:, 1] > .9])) / np.median(lum(C[S[:, 0] > .9])) if (S[:, 1] > .9).sum() > 99 else 1.
    def seam(col, S):
        """Where a stripe meets the coat, the pixel becomes one or the other in the same light, not a colour in between: a cat of one
        colour then shows no trace of the stripes. Returns the colour to look for and which pixels are coat (0) or stripe (1) only."""
        sb, ss = S[..., 0], S[..., 1]; m = (sb > .03) & (ss > .03) & (sb + ss > .6); only = np.full(sb.shape, -1)
        if not m.any(): return col, only
        col = col.copy(); w = (ss / np.maximum(sb + ss, 1e-6))[m]; lb = lum(col[m]) / (1 - w + w * ratio); only[m] = (w >= .5).astype(int); want = np.where(w >= .5, lb * ratio, lb); new = np.zeros((m.sum(), 3))
        for g in (0, 1): k = np.where(slot == g)[0]; k = k[np.argsort(lum(P[k]))]; q = only[m] == g; new[q] = np.stack([np.interp(want[q], lum(P[k]), P[k][:, j]) for j in range(3)], -1)
        col[m] = new; return col, only
    def index(f, tally=True):
        col, a, S = f; col, only = seam(col, S); ai = np.where(a * 255 < 22, 0, np.maximum(1, np.abs(a[..., None] * 255 - ALPHA).argmin(-1))); o = np.zeros(a.shape, np.uint8)
        for lim, usable in ((7, np.ones(len(pal), bool)), (None, edge)):
            m = (ai == 7) if lim else (ai > 0) & (ai < 7)
            if not m.any(): continue
            s = S[m]; ok = np.maximum(s, 0)[:, slot] >= np.minimum(.30, s.max(1, keepdims=True) * .999); ok &= usable; one = only[m]; ok[one >= 0] = usable & (slot[None] == one[one >= 0][:, None])
            none = ~ok.any(1); ok[none] = usable
            d = ((col[m][:, None] - P[None]) ** 2 * [.9, 1.2, .7]).sum(-1) - .004 * np.maximum(s, 0)[:, slot] - bias; k = np.where(ok, d, 9).argmin(1)
            if lim: o[m] = 1 + k; count[:] += np.bincount(k, minlength=len(pal)) if tally else 0
            else: o[m] = 1 + len(pal) + np.searchsorted(ei, k) * 6 + ai[m] - 1
        return o
    # The most used colour of a group is what a new coat colour is measured from. Make it a well lit one, or dark coats come out
    # with bright patches: that shade takes in a few more of the pixels around it.
    for g, want in ((0, .80), (1, .78), (2, .70), (6, .70)):
        k = np.where(slot == g)[0]; k = k[np.argsort(lum(P[k]))]; m = S[:, g] > .8; c = C[m]; c = c[:: max(1, len(c) // 40000)]
        if len(k) == 0 or len(c) < 30: continue
        kn = np.concatenate([np.full(int((f[1] > .97).sum()), a in KNOWN) for a, L in F.items() for f in L])[m]; kn = kn[:: max(1, len(kn) // 40000)]          # which of them are in poses the engine knows
        d = ((c[:, None] - P[k][None]) ** 2 * [.9, 1.2, .7]).sum(-1); n = np.bincount(d.argmin(1), minlength=len(k)); own = int(np.searchsorted(np.cumsum(n) / n.sum(), want)); b = np.zeros(len(k))
        while any((n := np.bincount((d[q] - b).argmin(1), minlength=len(k)))[own] < 1.12 * np.delete(n, own).max() for q in (kn, slice(None))): b[own] += 1e-5
        bias[k] = b
    count[:] = 0; I = {a: [index(f) for f in L] for a, L in F.items()}
    return pal, slot, table, full, count, I


# ---------------------------------------------------------------- the smooth cat

def shade(own, t):
    """The coat colour in light t (1 = its own colour): darker by scaling, lighter towards white. The engine moves a pack's shades to a
    new coat colour by the same rule, so stripes given the coat's colour melt into it without a seam."""
    h, l, s = colorsys.rgb_to_hls(*own); q = max(0., 1 - t)
    return np.array(colorsys.hls_to_rgb(h, l * t, s * (1 - .12 * q)) if t <= 1 else colorsys.hls_to_rgb(h, l + (1 - l) * min(1, (t - 1) * 1.15), s))

def lin(x): return np.where(x <= .04045, x / 12.92, ((np.maximum(x, 0) + .055) / 1.055) ** 2.4)

def blur(x, w):
    """Mean of x over the near pixels that have weight w."""
    def b(z):
        for ax in (0, 1): z = (np.roll(z, 1, ax) + 2 * z + np.roll(z, -1, ax)) / 4
        return z
    n, d = x * w, w.astype(float)
    for _ in range(4): n, d = b(n), b(d)
    return np.where(w > 0, x, n / np.maximum(d, 1e-6)), d

def smooth_colours(s, src):
    F = {}
    for a, d in poses.ANIMS.items():
        F[a] = []
        for i in range(d['frames']):
            C = {}
            for p in OpenEXR.File(f'{src}/{a}-{i:02d}.exr', separate_channels=True).parts:
                for k, c in p.channels.items(): C[k.split('.', 1)[1]] = np.asarray(c.pixels, np.float32)
            g = lambda n: np.stack([C[f'{n}.{q}'] for q in 'RGB'], -1); al = np.clip(C['Combined.A'], 0, 1); m = np.maximum(al, 1e-3)[..., None]; g1, g2 = g('g1') / m, g('g2') / m
            S = np.clip(np.stack([np.zeros_like(al), *np.moveaxis(g1, -1, 0), *np.moveaxis(g2, -1, 0), g('g3')[..., 0] / m[..., 0]], -1), 0, 1); S[..., 0] = np.clip(1 - S.sum(-1), 0, 1)
            c = g('Combined') / m; coat = S[..., :4].sum(-1); L, near = blur(lum(c), (coat > .97) & (al > .9)); F[a].append((c, al, S, coat, np.where(near > 1e-4, L, np.median(L[coat > .97])) ))
    allf = [f for L in F.values() for f in L]
    def usual(v, n):
        """The light most of the skin is in, looking only at the brighter half: the own colour goes there."""
        h, e = np.histogram(v, 300, tuple(np.percentile(v, [.5, 99.5]))); k = np.exp(-(np.arange(-30, 31) / (300 / n * .6)) ** 2); h = np.convolve(h, k, 'same'); c = (e[1:] + e[:-1]) / 2; lo, hi = np.percentile(v, [42, 88]); h[(c < lo) | (c > hi)] = 0; return c[h.argmax()]
    light = lambda *gs: np.concatenate([srgb(f[4])[(f[2][..., list(gs)].sum(-1) > .97) & (f[1] > .97)][::5] for f in allf])
    K = {k: getattr(s, 'shades', dict(base=20, second=12, white=18, earin=4)).get(k, 0) for k in KEYS[:4]}; pal, slot, own, T, ref = [], [], {}, {}, {}
    # How strongly the light shows on each group, and the light in which it has its own colour: the same for coat and stripes, softer on
    # white and in the ears.
    soft = {0: s.contrast, 1: s.contrast, 2: s.contrast * .78, 3: s.contrast * .5}; lit = lambda v, g: 1 + (v / ref[g] - 1) * soft[g]
    for g, k in enumerate(KEYS[:4]):
        n = K[k]; v = light(0, 1) if g < 2 else light(g)
        if not n or len(v) < 50: continue
        ref[g] = usual(v, n); t0, t1 = (lit(q, g) for q in np.percentile(v, [.4, 99.7])); dark = [.36, .54] if g == 2 else []; n -= len(dark)       # the extra dark whites only soften the edge of a line
        up = max(1, round((n - 1) * (t1 - 1) / (t1 - t0))); T[g] = np.concatenate([dark, np.linspace(t0, 1, n - up), np.linspace(1, t1, up + 1)[1:]]); own[g] = len(dark) + n - up - 1; c0 = np.array([int(s.coat[k][i:i + 2], 16) for i in (1, 3, 5)]) / 255
        for t in T[g]:
            q = np.round(shade(c0, t) * 255).astype(int)
            while tuple(q) in {tuple(z) for z in pal}: q = np.clip(q + ([0, 0, 1] if q[2] < 255 else [0, -1, 0]), 0, 255)
            pal.append(q); slot.append(g)
    # eyes, nose and collar: shades of their own colours
    black = lin(np.array([.12, .085, .10])); rest = lambda f: np.maximum(black, (f[0] - f[3][..., None] * f[4][..., None]) / np.maximum(1 - f[3], .05)[..., None])
    X = [np.concatenate([srgb(rest(f))[(f[2][..., g] > .7) & (f[1] > .97)] for f in allf[::2]]) for g in range(4, 8)]
    left = 64 - len(pal); share = dict(zip(KEYS[4:], (max(2, round(left * .45)), 2, left - 2 - max(2, round(left * .45)))))
    for g, k in enumerate(KEYS[4:], 4):
        for q in np.round(ramp(X[g - 4], share[k], k == 'collar') * 255).astype(int):
            while tuple(q) in {tuple(z) for z in pal}: q = np.clip(q + [0, 0, 1], 0, 255)
            pal.append(q); slot.append(g)
    table = len(pal); c = X[3][:: max(1, len(X[3]) // 60000)]; im = Image.fromarray(np.round(c * 255).astype(np.uint8)[None]).quantize(40, method=Image.Quantize.MEDIANCUT, kmeans=2); A_ = np.array(pal)
    for z in np.unique(np.array(im.getpalette()[:120]).reshape(-1, 3), axis=0):
        for _ in range(12):
            d = np.abs(A_ - z).max(1)
            if d.min() > 7: break
            z = np.clip(z + np.where(z >= A_[d.argmin()], 3, -3), 0, 255)
        pal.append(z); slot.append(7)
    pal, slot = np.array(pal), np.array(slot); P = pal / 255.; PL = lum(lin(P)); y, x = np.mgrid[0:H, 0:W]; ign = (52.9829189 * ((.06711056 * x + .00583715 * y) % 1)) % 1       # an even grain that hides the steps between shades
    dead = {g: 0. for g in own}
    def index(f):
        c, al, S, coat, L = f; ai = np.where(al * 255 < 22, 0, np.maximum(1, np.abs(al[..., None] * 255 - ALPHA).argmin(-1))); K_ = np.zeros(al.shape, int); t = srgb(L); other = np.maximum(0, c - coat[..., None] * L[..., None]); g4 = S[..., :4].argmax(-1)
        at = {g: np.interp(lit(t, g), T[g], PL[slot == g]) for g in own}                                  # brightness of each group in this light
        for g, o in own.items():
            m = (ai > 0) & (coat >= .5) & (g4 == g)
            if not m.any(): continue
            k = np.where(slot == g)[0]; kin = (0, 1) if g < 2 else (g,); j = np.interp(lit(t[m], g), T[g], np.arange(len(k))); part = sum(S[m][:, h] for h in kin) < .985
            # where white, an ear, a line or a whisker covers part of the pixel, it becomes a lighter or darker shade: a soft border.
            # Coat and stripe meet without one, or a cat of one colour would show it.
            if part.any(): goal = sum(S[m][part][:, h] * at[g if h in kin else h][m][part] for h in own) + lum(other[m][part]); j[part] = np.interp(goal, PL[k], np.arange(len(k)))
            z = np.clip(np.floor(j + ign[m]).astype(int), 0, len(k) - 1); z[(np.abs(j - o) < dead[g] * (.75 + .5 * ign[m])) & ~part] = o; K_[m] = k[z]
        m = (ai > 0) & (coat < .5)
        if m.any():
            q = srgb(np.maximum(black, other[m] / np.maximum(1 - coat[m], .05)[:, None])); ok = S[m][:, slot] >= np.minimum(.34, S[m][:, 4:].max(1, keepdims=True) * .999); ok &= slot >= 4; K_[m] = np.where(ok, ((q[:, None] - P[None]) ** 2 * [.9, 1.2, .7]).sum(-1), 9).argmin(1)
        return K_, ai
    # the own colour of every group must be its most used one: that is what the engine measures new colours from
    sets = [[f for a in KNOWN if a in F for f in F[a]][::5], allf[::5]]
    for g, o in own.items():
        k = np.where(slot == g)[0]
        for dead[g] in np.arange(0, 5, .25):
            if all(n[k[o]] > 1.08 * np.delete(n[k], o).max() for n in (sum(np.bincount(q[ai == 7], minlength=len(pal)) for q, ai in map(index, L)) for L in sets)): break
    print('own shade widened by', {KEYS[g]: float(d) for g, d in dead.items()}); count = np.zeros(len(pal), int); IX = {a: [index(f) for f in L] for a, L in F.items()}
    for L in IX.values():
        for q, ai in L: count += np.bincount(q[ai == 7], minlength=len(pal))
    # soft edge pixels use fewer colours, so everything fits 256
    room = (255 - len(pal)) // 6; edge = np.zeros(len(pal), bool); use = [g for g in own if g < 3]; per = max(3, (room - 3) // len(use))
    for g in use + [7]: k = np.where(slot == g)[0]; k = k[np.argsort(PL[k])]; edge[k[np.linspace(len(k) * .06, len(k) * .94 - 1, 3 if g == 7 else per).round().astype(int)]] = True
    ei = np.where(edge)[0]; full = [(0, 0, 0, 0)] + [(*q, 255) for q in pal] + [(*pal[k], a) for k in ei for a in ALPHA[1:-1]]; assert len(full) <= 256, len(full)
    to = np.array([ei[(np.where(slot[ei] == (g if g in use else 0 if g < 4 else 7), 0, 9) + ((P[ei] - P[k]) ** 2).sum(1)).argmin()] for k, g in enumerate(slot)]); pos = np.searchsorted(ei, to)
    I = {a: [np.where(ai == 7, 1 + q, np.where(ai > 0, 1 + len(pal) + pos[q] * 6 + ai - 1, 0)).astype(np.uint8) for q, ai in L] for a, L in IX.items()}
    return pal, slot, table, full, count, I

def main():
    cat, src, out = sys.argv[1:4]; px = float(sys.argv[4]) if len(sys.argv) > 4 else 2.; more = sys.argv[5] if len(sys.argv) > 5 else None; known = list(poses.ANIMS)
    if more: poses.ANIMS.update(poses.CLIMBS)
    pal, slot, table, full, count, I = (smooth_colours if getattr(cats, cat)().style == 'smooth' else fur_colours)(getattr(cats, cat)(), src)
    rec = {'#%02x%02x%02x' % tuple(pal[k]): KEYS[slot[k]] for k in range(table)}
    # the engine takes the most used colour of a group as its own: the same one with and without the climbing poses?
    def own(names): n = sum(np.bincount(q.ravel(), minlength=256) for a in names for q in I[a])[1:len(pal) + 1]; return {KEYS[g]: '#%02x%02x%02x' % tuple(pal[(k := np.where(slot[:table] == g)[0])[n[k].argmax()]]) for g in range(7) if (slot[:table] == g).any()}
    print('own colours', own(known)); assert own(known) == own(I), own(I)
    pts = json.load(open(f'{src}/points.json')); info = json.load(open(f'{src}/info.json')); PL = np.array(full, np.uint8)
    def png(ix):
        im = Image.fromarray(ix, 'P'); im.putpalette(PL[:, :3].tobytes()); b = io.BytesIO(); im.save(b, 'PNG', optimize=True, transparency=bytes(PL[:, 3].tolist())); return b.getvalue()
    sheets = {a: png(np.concatenate(L, 1)) for a, L in I.items()}
    def write(path, names):
        anims = {}
        for a in names:
            d = poses.ANIMS[a]; o = dict(sheet=f'{a}.png', frames=d['frames'], loop=d.get('loop', True)); o.update(dict(durations=d['ms']) if 'ms' in d else dict(fps=d['fps']))
            if a in info['stride']: o['stride'] = info['stride'][a]
            o.update(poses.SCENE.get(a, {})); o['points'] = pts[a]; anims[a] = o
        meta = dict(format=1, id=info['id'], name=info['name'], name_th=info['name_th'], author='Aura Desk', license='Free to use and change', kind='sprite', cell=dict(w=W, h=H), anchor=dict(x=144, y=186), smooth=True, faces='right', pixelSize=px, recolorMode='shade', recolor=rec, animations=anims)
        with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as z:
            z.writestr('pack.json', json.dumps(meta, ensure_ascii=False, indent=1)); [z.writestr(f'{a}.png', sheets[a]) for a in names]; z.writestr('preview.png', png(I['sit'][0]))
        print(f'{path}: {len(names)} poses, {sum(poses.ANIMS[a]["frames"] for a in names)} frames, {table} coat colours, {len(full)} in all, {os.path.getsize(path) / 1e6:.2f} MB')
    write(out, known)
    if more: write(more, list(I))

if __name__ == '__main__': main()
