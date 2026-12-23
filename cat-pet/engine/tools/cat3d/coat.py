"""Colours of the coat, worked out at every point of the standing cat's skin: stripes, white patches, ears, tail rings.
Each point also gets its recolour group (base, second, white, earin), so a cat can take any coat colour later."""
import numpy as np
from shape import V, A, hit, body_sdf, head_sdf, ear_frame

BASE, SECOND, WHITE, EARIN = 0, 1, 2, 3

def hexc(s): return np.array([int(s[i:i + 2], 16) for i in (1, 3, 5)]) / 255.
def step(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

def noise(P, f, seed=0):
    """Smooth random values -1..1."""
    P = P * f + seed * 17.13; i = np.floor(P).astype(np.int64); u = P - i; u = u * u * (3 - 2 * u); r = 0
    for c in range(8):
        d = A([c & 1, c >> 1 & 1, c >> 2 & 1]); k = i + d
        h = (k[..., 0] * 374761393 + k[..., 1] * 668265263 + k[..., 2] * 1440662683 + seed * 974711) & 0xFFFFFFFF
        h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF; h = (h ^ (h >> 16)) / 0xFFFFFFFF
        r = r + h * np.prod(np.where(d == 1, u, 1 - u), -1)
    return r * 2 - 1

def curve(pts, n=18):
    """A smooth line through the points; the last column is the half width."""
    p = A(pts, float); p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]]); out = []
    for t in np.linspace(0, len(p) - 3 - 1e-6, n):
        i = int(t); u = t - i; a, b, c, d = p[i:i + 4]
        out.append(.5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u ** 3))
    return A(out)

def strokes(P, lines, soft=.02):
    """1 inside any of the brush strokes, 0 outside."""
    m = np.zeros(len(P))
    for L in lines:
        lo, hi = L[:, :3].min(0) - L[:, 3].max() - soft, L[:, :3].max(0) + L[:, 3].max() + soft
        k = np.where(((P > lo) & (P < hi)).all(1))[0]
        if len(k) == 0: continue
        best = np.full(len(k), -9.)
        for a, b in zip(L, L[1:]):
            ab = b[:3] - a[:3]; t = np.clip((P[k] - a[:3]) @ ab / max(1e-12, ab @ ab), 0, 1); best = np.maximum(best, a[3] + (b[3] - a[3]) * t - np.sqrt(((P[k] - a[:3] - t[:, None] * ab) ** 2).sum(1)))
        m[k] = np.maximum(m[k], step(-soft, soft, best))
    return m

def on(f, pts):
    """Strokes drawn on the skin: each point is (origin, direction, half width)."""
    return curve([[*hit(f, A(o, float), A(d, float)), w] for o, d, w in pts])


# ---------------------------------------------------------------- tabby

def tabby_body(s):
    f = lambda P: body_sdf(P, s)
    L = []
    zc = s.mid_c[2]
    for sy in (1, -1):
        def roll(x, deg, w):
            a = np.radians(deg); d = V(0, sy * np.sin(a), np.cos(a)); return (V(x, 0, zc) + d * 3, -d, w)
        def flat(x, z, w): return (V(x, sy * 3, z + s.lifted * z), V(0, -sy, 0), w)
        # ribs: from the back down the side, thinning out
        for x, end, w in ((-1.22, 62, .085), (-.80, 74, .10), (-.36, 82, .10), (.08, 86, .10), (.50, 80, .09)):
            L.append(on(f, [roll(x, 4, w * .9), roll(x - .03, 28, w), roll(x - .02, 54, w * .82), roll(x + .05, end, .012)]))
        for x, a, b, w in ((-.58, 40, 78, .055), (-.14, 46, 84, .055), (.30, 44, 82, .05)):
            L.append(on(f, [roll(x, a, .012), roll(x, (a + b) / 2, w), roll(x + .05, b, .01)]))
        # thigh and shoulder
        L.append(on(f, [flat(-1.36, 1.16, .012), flat(-1.02, 1.12, .07), flat(-.62, .96, .06), flat(-.40, .74, .01)]))
        L.append(on(f, [flat(-1.38, .86, .012), flat(-1.05, .82, .065), flat(-.70, .66, .055), flat(-.50, .50, .01)]))
        L.append(on(f, [flat(.44, 1.10, .01), flat(.70, 1.02, .06), flat(1.02, .98, .05), flat(1.22, .98, .01)]))
        L.append(on(f, [flat(.44, .78, .01), flat(.72, .70, .055), flat(1.04, .68, .01)]))
    # the line along the back
    L.append(on(f, [(V(x, 0, 5), V(0, 0, -1), w) for x, w in ((.72, .02), (.2, .09), (-.5, .105), (-1.1, .10), (-1.45, .07))]))
    return L

def tabby_head(s):
    f = lambda P: head_sdf(P, s, ears=False)
    L = []
    def ray(yaw, pit, w):
        a, b = np.radians(yaw), np.radians(pit); d = V(np.cos(b) * np.cos(a), np.cos(b) * np.sin(a), np.sin(b)); return (d * 3, -d, w)
    L.append(on(f, [ray(0, 34, .015), ray(0, 52, .07), ray(0, 74, .075), ray(180, 74, .06), ray(180, 46, .015)]))
    for sy in (1, -1):
        L.append(on(f, [ray(8 * sy, 27, .012), ray(15 * sy, 42, .062), ray(22 * sy, 62, .065), ray(80 * sy, 82, .05), ray(150 * sy, 66, .012)]))
        L.append(on(f, [ray(24 * sy, 29, .012), ray(33 * sy, 39, .05), ray(46 * sy, 50, .045), ray(62 * sy, 58, .01)]))
        # from the corner of the eye across the cheek
        L.append(on(f, [ray(53 * sy, 0, .012), ray(66 * sy, 1, .06), ray(84 * sy, 3, .055), ray(106 * sy, 6, .012)]))
        L.append(on(f, [ray(50 * sy, -17, .010), ray(64 * sy, -19, .055), ray(84 * sy, -17, .055), ray(108 * sy, -12, .012)]))
        L.append(on(f, [ray(118 * sy, 34, .012), ray(136 * sy, 29, .07), ray(158 * sy, 29, .07), ray(180 * sy, 31, .05)]))
        L.append(on(f, [ray(116 * sy, 4, .012), ray(138 * sy, 3, .06), ray(160 * sy, 5, .06), ray(180 * sy, 7, .045)]))
    return L

def tail_pos(P, s):
    """How far along the tail a point is, 0 at the base and 1 at the tip, and its distance from the tail's middle line."""
    a, b = s.tail[0], s.tail[-1]; ab = b - a
    t = ((P - a) @ ab) / (ab @ ab)
    return t, np.sqrt(((P - a - t[:, None] * ab) ** 2).sum(1))


def on_tail(t, r, s):
    """Points on the tail, not on the rump behind it."""
    return (t > .02) & (r < np.interp(t, np.linspace(0, 1, len(s.tail_r)), s.tail_r) * 1.18 + .06)

def paint(P, part, s):
    """(colour 0..1 sRGB, group) at the points P of a part's skin ('body' or 'head', head points around the head's centre)."""
    c = s.coat; n = len(P)
    warp = np.stack([noise(P, 3.2, 1), noise(P, 3.2, 2), noise(P, 3.2, 3)], -1) * .03 + np.stack([noise(P, 11, 4), noise(P, 11, 5), noise(P, 11, 6)], -1) * .012 * (s.style == 'fur')
    W = P + warp
    fine = noise(P * V(1, 1, 1), 26, 7) * (s.style == 'fur')                     # breaks up the edges like fur does
    base, second, white = hexc(c['base']), hexc(c['second']), hexc(c['white'])
    col = np.repeat(base[None], n, 0); grp = np.zeros(n, int)
    def put(m, colour, g):
        nonlocal col
        col = col + (np.asarray(colour) - col) * m[:, None]; grp[m > .5] = g
    stripes, whites, ear_in = s.pattern(P, W, part, s, fine)
    col = col * (1 + .05 * noise(P, 1.3, 9) * (s.style == 'fur'))[:, None]
    put(stripes, second, SECOND)
    put(whites, white, WHITE)
    if ear_in is not None: put(ear_in, hexc(c['earin']), EARIN)
    if getattr(s, 'painted_fur', False): col = col * fur_grain(P, part, s)[:, None]
    return np.clip(col, 0, 1), grp

def fur_grain(P, part, s):
    """Light and dark streaks along the way the hair lies, for the model without real hair."""
    k = V(9, 46, 46) if part == 'body' else V(26, 40, 26)
    g = noise(P * k, 1, 11) * .6 + noise(P * k * 1.9, 1, 12) * .4; soft = .5 + .5 * noise(P, 5, 13)
    return 1 + g * (.10 + .06 * soft)

def inner_ear(P, s):
    Q = P.copy(); Q[:, 1] = np.abs(Q[:, 1])
    o, ax, nn, up = ear_frame(s); q = Q - o; u, v, w = q @ ax, q @ nn, q @ up
    edge = s.ear_w * .70 * (1 - w / (s.ear_h * .90)) + .02
    m = step(.02, .07, edge - np.abs(u)) * step(-.02, .05, v - .02) * step(-.12, .02, w) * (w < s.ear_h)
    if getattr(s, 'ear_trim', 0): m = m * step(s.ear_trim, s.ear_trim + .05, head_sdf(P, s, ears=False))      # only where the ear stands clear of the head
    return m

def white_patches(P, W, part, s, fine):
    """A white muzzle and blaze, chest, belly and socks."""
    x, y, z = W[:, 0], np.abs(W[:, 1]), W[:, 2]; e = fine * .02
    if part == 'head':
        k = np.interp(z, [-1.2, -.80, -.45, -.22, .05, .30, .52, .62], [.62, .74, .60, .30, .115, .075, .035, -.05])
        return step(-.02, .02, k - y + e) * step(.28, .42, x + .18 * (z < -.5))
    chest = 1 - np.sqrt(((x - 1.28) / .62) ** 2 + (y / .56) ** 2 + ((z - 1.02 - s.lifted) / .98) ** 2)
    belly = np.minimum(.62 - y, .80 + s.lifted - z) * 1.2
    sock = np.where(x > 0, .43, .36) - z
    t, r = tail_pos(P, s)
    m = np.maximum(np.maximum(chest, belly), sock) + e
    return step(-.02, .02, m) * ~((t > .06) & (r < .5))

def pattern_tabby(P, W, part, s, fine):
    if part == 'head':
        return strokes(W, tabby_head(s), .022 if s.style == 'fur' else .008), white_patches(P, W, part, s, fine), inner_ear(P, s)
    m = strokes(W, tabby_body(s), .022 if s.style == 'fur' else .008)
    t, r = tail_pos(W, s)
    on_tail = (t > .0) & (r < .55)
    ring = np.zeros(len(P))
    for a in (.17, .36, .55, .74): ring = np.maximum(ring, step(-.012, .012, .052 - np.abs(t - a) + fine * .008))
    ring = np.maximum(ring, step(-.012, .012, t - .90 + fine * .008))
    return np.where(on_tail & (t > .08), ring, m), white_patches(P, W, part, s, fine), None

def pattern_cream(P, W, part, s, fine):
    """Cream all over with peach on the back, ears and tail, a white face, ruff and paws."""
    x, y, z = W[:, 0], np.abs(W[:, 1]), W[:, 2]
    if part == 'head':
        cap = step(-.10, .30, z - .30 - .55 * np.clip(x, 0, 1) + .25 * np.clip(y - .25, 0, 1) + fine * .06)
        up = (P * V(1, 1, 1))[:, 2]; ear = step(.55, .85, up - .1 * np.abs(P[:, 1]))
        return np.maximum(cap * .8, ear), step(-.05, .12, .10 - z + .30 * np.clip(x, 0, 1) - y * .25 + fine * .04) * step(-.2, .3, x), inner_ear(P, s)
    t, r = tail_pos(P, s); tail = on_tail(t, r, s)
    top = step(1.62, 2.10, z + fine * .10) * step(1.0, .3, x)
    return np.where(tail, step(.0, .25, t + fine * .05) if s.style == 'fur' else np.ones(len(P)), top * .75), np.maximum(step(.35, .75, x + .25 * (1.6 - z) + fine * .05), step(.50, .36, z + fine * .03)) * ~tail, None

def pattern_siamese(P, W, part, s, fine):
    """Dark mask, ears, legs and tail that fade into a cream body."""
    x, y, z = W[:, 0], np.abs(W[:, 1]), W[:, 2]
    if part == 'head':
        if s.style == 'fur': d = np.sqrt((((np.stack([x, y, z], -1) - V(1.02, 0, -.16)) / V(.72, .66, .66)) ** 2).sum(-1)); mask = step(1.12, .72, d + fine * .06)
        else:       # a round muzzle that runs up to a point between the eyes: closed eyes then lie on the light coat, where they show
            muzzle = .50 * np.sqrt(np.clip(1 - ((z + .40) / .33) ** 2, 0, 1)); bridge = .27 * np.sqrt(np.clip(1 - (z + .30) / .50, 0, 1)) * (z > -.4)
            wide = (muzzle ** 4 + bridge ** 4) ** .25; mask = step(-.02, .02, wide - y) * (wide > .02) * (x > 0)
        q = P.copy(); q[:, 1] = np.abs(q[:, 1]); up = (q - s.ear_c) @ (s.ear_up / np.linalg.norm(s.ear_up))
        return np.maximum(mask, step(.10, .42, up + fine * .05) * (q[:, 1] > .25)), np.zeros(len(P)), inner_ear(P, s)
    t, r = tail_pos(P, s); tail = on_tail(t, r, s)
    return np.where(tail, step(-.02, .22, t + fine * .03), step(1.22, .62, z + fine * .05)), np.zeros(len(P)), None
