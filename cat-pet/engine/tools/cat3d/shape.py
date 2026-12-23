"""The cat's body as a smooth solid: blended ellipsoids and tapered limbs, turned into a mesh. Everything is a number in Spec,
so one builder makes very different cats. Units: 1 = 10 art pixels of a 96x80 cell. The cat stands at the origin, facing +X,
its left side is +Y, up is +Z."""
import numpy as np
from scipy.interpolate import PchipInterpolator
from skimage import measure

A = np.asarray
def V(*a): return np.array(a, float)


# ---------------------------------------------------------------- solids

def ell(P, c, r):
    q = (P - c) / r
    k0 = np.sqrt((q * q).sum(-1)); k1 = np.sqrt(((q / r) ** 2).sum(-1))
    return k0 * (k0 - 1) / np.maximum(k1, 1e-9)

def limb(P, a, b, ra, rb):
    """A capsule whose radius goes from ra at a to rb at b."""
    ab = b - a; t = np.clip(((P - a) @ ab) / (ab @ ab), 0, 1)
    return np.sqrt((((P - a) - t[..., None] * ab) ** 2).sum(-1)) - (ra + (rb - ra) * t)

def smin(a, b, k):
    h = np.maximum(k - np.abs(a - b), 0) / k
    return np.minimum(a, b) - h * h * k * .25

def smax(a, b, k): return -smin(-a, -b, k)

def side(P):
    """Both halves of the cat are the same: work on the left one."""
    Q = P.copy(); Q[..., 1] = np.abs(Q[..., 1]); return Q


class Spec:
    """One cat. Joints and sizes; see cats.py for the values."""
    def __init__(self, **k): self.__dict__.update(k)


# ---------------------------------------------------------------- body (torso, legs, tail) and head

def body_sdf(P, s):
    Q = side(P)
    d = ell(P, s.hip_c, s.hip_r)
    d = smin(d, ell(P, s.mid_c, s.mid_r), .4)
    d = smin(d, ell(P, s.chest_c, s.chest_r), .4)
    d = smin(d, limb(P, s.neck0, s.neck1, *s.neck_r), .35)
    f = limb(Q, s.shoulder, s.elbow, s.fr[0], s.fr[1])
    f = smin(f, limb(Q, s.elbow, s.wrist, s.fr[1], s.fr[2]), .1)
    f = smin(f, paw(Q, s.fpaw, s.fpaw_r), .12)
    h = ell(Q, s.thigh_c, s.thigh_r)
    h = smin(h, limb(Q, s.knee, s.hock, s.hr[0], s.hr[1]), .2)
    h = smin(h, limb(Q, s.hock, s.hpaw + V(-.12, 0, .02), s.hr[1], s.hr[1] * .92), .1)
    h = smin(h, paw(Q, s.hpaw, s.hpaw_r), .12)
    d = smin(d, f, s.leg_k); d = smin(d, h, s.leg_k)
    for a, b, ra, rb in getattr(s, 'body_tufts', ()): d = smin(d, limb(Q, a, b, ra, rb), .12)
    return smin(d, tail_sdf(P, s), .22)

def tail_sdf(P, s):
    """The standing cat's tail is straight; its thickness runs smoothly through the values of tail_r."""
    a, b = s.tail[0], s.tail[-1]; ab = b - a; t = np.clip((P - a) @ ab / (ab @ ab), 0, 1); r = PchipInterpolator(np.linspace(0, 1, len(s.tail_r)), s.tail_r)(t)
    return np.sqrt(((P - a - t[..., None] * ab) ** 2).sum(-1)) - r

def paw(Q, c, r):
    """A rounded foot with four toes at its front."""
    d = ell(Q, c, r)
    for i in range(4):
        u = (i - 1.5) / 1.5
        t = c + V(r[0] * (.74 - .16 * u * u), r[1] * .66 * u, -r[2] * .12)
        d = smin(d, ell(Q, t, V(.36, .25, .72) * V(r[0], r[1] * 1.15, r[2])), .035)
    return smax(d, -Q[..., 2] + .0, .06)

def head_sdf(P, s, ears=True):
    """The head around its own centre (0,0,0)."""
    Q = side(P)
    d = ell(P, V(0, 0, 0), s.head_r)
    d = smin(d, ell(Q, s.cheek_c, s.cheek_r), .35)
    d = smin(d, ell(P, s.bridge_c, s.bridge_r), .3)
    d = smin(d, ell(Q, s.pad_c, s.pad_r), .12)
    d = smin(d, ell(P, s.chin_c, s.chin_r), .1)
    # the eyes sit in a shallow dish
    e = ell(Q, s.eye_c + V(s.dish, .02, 0), V(.34, .42, .44))
    d = smax(d, -e, .22)
    if ears: d = smin(d, ear_sdf(Q, s), .16)
    for a, b, ra, rb in getattr(s, 'head_tufts', ()): d = smin(d, limb(Q, a, b, ra, rb), .12)          # locks of a long coat, for a cat without hair
    return d

def ear_frame(s):
    """Origin at the middle of the ear's base; axes: across, out of the ear's opening, up to the tip."""
    up = s.ear_up / np.linalg.norm(s.ear_up)
    n = s.ear_open - up * (s.ear_open @ up); n /= np.linalg.norm(n)
    return s.ear_c, np.cross(n, up), n, up

def ear_sdf(Q, s):
    o, ax, n, up = ear_frame(s)
    p = Q - o; u, v, w = p @ ax, p @ n, p @ up
    h, b, th = s.ear_h, s.ear_w, s.ear_t
    # a rounded triangle: width shrinks to the tip, a little bulge on the sides
    t = np.clip(w / h, -.6, 1)
    def leaf(b, h, th, v0):
        L = np.stack([u, (v - v0 - .10 * np.clip(u / b, -1, 1) ** 2 * b) * b / th, w], -1)
        a, c = V(0, 0, -.45 * h), V(0, 0, h - s.ear_tip)
        return limb(L, a, c, b * 1.32, s.ear_tip) * min(1, th / b)
    out = leaf(b, h, th, 0)
    cut = leaf(b * .70, h * .80, th * .95, th * .98)
    return smax(out, -cut, .04)


# ---------------------------------------------------------------- meshes

def mesh(f, lo, hi, h):
    lo, hi = A(lo, float), A(hi, float)
    n = np.ceil((hi - lo) / h).astype(int) + 1
    ax = [lo[i] + np.arange(n[i]) * h for i in range(3)]
    G = np.stack(np.meshgrid(*ax, indexing='ij'), -1).reshape(-1, 3)
    vol = np.concatenate([f(g) for g in np.array_split(G, max(1, len(G) // 200000))]).reshape(n)
    v, t, _, _ = measure.marching_cubes(vol, 0, spacing=(h, h, h))
    v = v + lo
    # even triangles: slide the points along the skin to the middle of their neighbours, and back onto it
    e = np.unique(np.sort(np.concatenate([t[:, :2], t[:, 1:], t[:, ::2]]), 1), axis=0); n = np.bincount(e.ravel(), minlength=len(v))[:, None]
    for i in range(9):
        a = np.zeros_like(v); np.add.at(a, e[:, 0], v[e[:, 1]]); np.add.at(a, e[:, 1], v[e[:, 0]]); g = grad(f, v); d = a / n - v
        v = v + (d - g * (d * g).sum(1, keepdims=True)) * .6; v = v - grad(f, v) * f(v)[:, None] * .9
    t = t[:, ::-1]
    # outward faces
    c = v[t].mean(1); nn = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
    if (nn * grad(f, c)).sum() < 0: t = t[:, ::-1]
    return v, t

def grad(f, p, e=2e-3):
    g = np.stack([f(p + V(*(e * (i == j) for j in range(3)))) - f(p - V(*(e * (i == j) for j in range(3)))) for i in range(3)], -1)
    return g / np.maximum(np.linalg.norm(g, axis=-1, keepdims=True), 1e-9)

def hit(f, o, d, far=4.):
    """Where a ray from o along d meets the solid (from outside)."""
    d = d / np.linalg.norm(d); t = 0.
    for _ in range(200):
        r = float(f((o + d * t)[None])[0])
        if abs(r) < 1e-4 or t > far: break
        t += r * .8
    return o + d * t
