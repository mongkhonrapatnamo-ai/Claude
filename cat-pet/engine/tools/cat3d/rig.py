"""Moves the skeleton. A Pose says where the body, head, paws and tail are; solve() turns that into one matrix per bone.
Angles in degrees: pitch + = nose up, yaw + = to the cat's left, roll + = left side up. Places are in units, from the cat's own origin."""
import copy, math
import numpy as np
from shape import V, A

def rx(d): a = math.radians(d); c, s = math.cos(a), math.sin(a); return A([[1, 0, 0], [0, c, -s], [0, s, c]], float)
def ry(d): a = math.radians(d); c, s = math.cos(a), math.sin(a); return A([[c, 0, -s], [0, 1, 0], [s, 0, c]], float)
def rz(d): a = math.radians(d); c, s = math.cos(a), math.sin(a); return A([[c, -s, 0], [s, c, 0], [0, 0, 1]], float)
def rot(pitch=0, yaw=0, roll=0): return rz(yaw) @ ry(pitch) @ rx(roll)
unit = lambda v: v / max(1e-9, np.linalg.norm(v))

def frame(d, b):
    """Axes: along d, then towards b."""
    d = unit(d); b = b - d * (b @ d)
    if np.linalg.norm(b) < 1e-6: b = np.cross(d, V(0, 1, 0))
    b = unit(b); return np.stack([d, b, np.cross(d, b)], 1)


class Pose:
    def __init__(p, s):
        p.s = s; p.yaw = 0; p.at = V(0, 0, 0)
        p.hips, p.hips_r = V(0, 0, 0), (0, 0, 0)          # shift from the standing place, (pitch, yaw, roll)
        p.spine_r = p.chest_r = p.neck_r = (0, 0, 0)
        p.head, p.head_r = V(0, 0, 0), (0, 0, 0)          # shift, turn (from the root, not from the body)
        p.fat = 1.; p.fat_hips = 1.                       # breathing and spreading out
        p.ears = dict(L=(0, 0), R=(0, 0))                 # (laid back, opened out)
        n = len(s.tail) - 1; el = math.degrees(math.atan2(s.tail[1][2] - s.tail[0][2], s.tail[0][0] - s.tail[1][0]))
        p.tail = [(el, 0)] * n                            # (up, to the left) of every piece
        p.tail_len = 1.
        p.feet = {}
        for k, c in (('fL', s.fpaw), ('hL', s.hpaw)):
            p.feet[k] = dict(at=c.copy(), r=(0, 0, 0), size=1.); p.feet[k[0] + 'R'] = dict(at=c * V(1, -1, 1), r=(0, 0, 0), size=1.)
        p.eye = [1., 1.]; p.wide = 1.; p.lid = None       # None, 'sleep' (closed, curved down), 'happy' (curved up)
        p.mouth = 0.; p.lick = 0.; p.jaw = None
        p.pads = True                                     # the soft pads under the paws; hidden while they press on a wall
        p.face = None                                     # which way the face looks, whatever way the body is turned (None = with the body)
    def copy(p): s = p.s; p.s = None; q = copy.deepcopy(p); p.s = q.s = s; return q
    def foot(p, k, at=None, by=None, r=None, size=None):
        f = p.feet[k]
        if at is not None: f['at'] = A(at, float)
        if by is not None: f['at'] = f['at'] + A(by, float)
        if r is not None: f['r'] = r
        if size is not None: f['size'] = size
        return p
    def tail_curve(p, el, az):
        """Tail directions from a few key values spread evenly along it."""
        n = len(p.tail); x = np.linspace(0, 1, n)
        p.tail = list(zip(np.interp(x, np.linspace(0, 1, len(el)), el), np.interp(x, np.linspace(0, 1, len(az)), az))); return p


def mix(a, b, t):
    """The pose between a (t=0) and b (t=1)."""
    m = lambda x, y: x + (y - x) * t
    q = a.copy()
    for k in ('yaw', 'fat', 'fat_hips', 'wide', 'mouth', 'lick', 'tail_len'): setattr(q, k, m(getattr(a, k), getattr(b, k)))
    for k in ('at', 'hips', 'head'): setattr(q, k, m(getattr(a, k), getattr(b, k)))
    for k in ('hips_r', 'spine_r', 'chest_r', 'neck_r', 'head_r'): setattr(q, k, tuple(m(A(getattr(a, k), float), A(getattr(b, k), float))))
    q.ears = {k: tuple(m(A(a.ears[k], float), A(b.ears[k], float))) for k in 'LR'}; q.tail = [tuple(m(A(x, float), A(y, float))) for x, y in zip(a.tail, b.tail)]
    q.eye = [m(x, y) for x, y in zip(a.eye, b.eye)]; q.lid = a.lid if t < .5 else b.lid
    for k in q.feet: q.feet[k] = dict(at=m(a.feet[k]['at'], b.feet[k]['at']), r=tuple(m(A(a.feet[k]['r'], float), A(b.feet[k]['r'], float))), size=m(a.feet[k]['size'], b.feet[k]['size']))
    return q


class Rig:
    def __init__(g, bones, rest, spec):
        """bones: name → (head, tail, parent); rest: name → 4x4 standing matrix (Blender's bone.matrix_local)."""
        g.B, g.rest, g.s = bones, {k: A(v, float) for k, v in rest.items()}, spec

    def solve(g, p):
        s = p.s; B = g.B; M = {}
        def put(n, at, Q, scale=(1, 1, 1)):
            m = np.eye(4); m[:3, :3] = Q @ g.rest[n][:3, :3] * A(scale, float)[None]; m[:3, 3] = at; M[n] = m
        def of(parent, x): return (M[parent] @ np.linalg.inv(g.rest[parent]) @ np.append(x, 1))[:3]
        root = rz(p.yaw); W = lambda x: root @ A(x, float) + p.at          # cat's own space → armature space
        put('root', W((0, 0, 0)), root)
        Qh = root @ rot(*p.hips_r); put('hips', W(s.hips + p.hips), Qh, [p.fat_hips] * 3)
        Qs = root @ rot(*p.spine_r); put('spine', of('hips', B['spine'][0]), Qs, [(p.fat + p.fat_hips) / 2] * 3)
        Qc = root @ rot(*p.chest_r); put('chest', of('spine', B['chest'][0]), Qc, [p.fat] * 3)
        Qn = root @ rot(*p.neck_r); put('neck', of('chest', B['neck'][0]), Qn)
        Qe = (root if p.face is None else rz(p.face)) @ rot(*p.head_r); put('head', of('neck', B['head'][0]) + root @ p.head, Qe)
        for i, (n, sy) in enumerate((('L', 1), ('R', -1))):
            back, out = p.ears[n]; put(f'ear.{n}', of('head', B[f'ear.{n}'][0]), Qe @ rx(-out * sy) @ ry(back))
            o = p.eye[i] if p.lid is None else 0
            q = B[f'eye.{n}']; nn = unit(q[1] - q[0])
            # bones point out of the face: local x and z are across and up, whichever way Blender turned them
            R = g.rest[f'eye.{n}'][:3, :3]; upz = abs(R[2, 2]) > abs(R[2, 0]); hgt, wid = max(o, .001) * p.wide, p.wide * (1 if o > .02 else .001) * (1 + .10 * (1 - min(1, o)))
            put(f'eye.{n}', of('head', q[0]), Qe, (wid, 1 if o > .02 else .001, hgt) if upz else (hgt, 1 if o > .02 else .001, wid))
            put(f'lid.{n}', of('head', q[0]), Qe, [1 if p.lid == 'sleep' or (not p.lid and p.eye[i] <= .02) else .001] * 3); put(f'glad.{n}', of('head', q[0]), Qe, [1 if p.lid == 'happy' else .001] * 3)
        jaw = p.jaw if p.jaw is not None else p.mouth * 20
        put('jaw', of('head', B['jaw'][0]), Qe @ ry(-jaw))
        k = max(.001, p.mouth ** .7); put('maw', of('head', B['maw'][0]) + Qe @ V(0, 0, .10 * (1 - k)), Qe, [k] * 3 if p.mouth > .02 else [.001] * 3)
        put('lick', of('head', B['lick'][0]), Qe, [max(.001, p.lick)] * 3)
        # tail
        prev = 'hips'
        for i, (el, az) in enumerate(p.tail):
            n = f'tail{i + 1}'; a, b, _ = B[n]; e, z = math.radians(el), math.radians(az)
            d = root @ V(-math.cos(e) * math.cos(z), math.sin(z) * math.cos(e), math.sin(e)); r0 = b - a
            side = root @ V(math.sin(z), math.cos(z), 0)
            put(n, of(prev, a), frame(d, side) @ frame(r0, V(0, 1, 0)).T, [p.tail_len] * 3); prev = n
        # legs
        for k, f in p.feet.items():
            fr, n = k[0] == 'f', k[1]; up, lo, ft = (f'uparm.{n}', f'forearm.{n}', f'ffoot.{n}') if fr else (f'thigh.{n}', f'shin.{n}', f'hfoot.{n}'); par = 'chest' if fr else 'hips'
            a0, m0, w0 = B[up][0], B[lo][0], B[ft][0]; paw = (s.fpaw if fr else s.hpaw) * V(1, 1 if n == 'L' else -1, 1)
            Qf = root @ rot(*f['r']); z = f['size']; wr = W(f['at']) + Qf @ (w0 - paw) * z; put(ft, wr, Qf, [z] * 3); put('pad_' + ft, wr, Qf, [z if p.pads else .001] * 3)
            a = of(par, a0); l1, l2 = np.linalg.norm(m0 - a0) * z ** .5, np.linalg.norm(w0 - m0) * z ** .5; d = wr - a; L = np.linalg.norm(d); st = max(1., L / (l1 + l2) * 1.002); l1 *= st; l2 *= st
            L = max(L, abs(l1 - l2) * 1.05 + 1e-4); u = unit(d); ca = np.clip((l1 * l1 + L * L - l2 * l2) / (2 * l1 * L), -1, 1)
            Qp = Qc if fr else Qh; bend0 = m0 - (a0 + w0) / 2; bend0 = bend0 - unit(w0 - a0) * (bend0 @ unit(w0 - a0)); hint = f.get('bend'); hint = root @ A(hint, float) if hint is not None else (Qp + root) @ bend0
            b = hint - u * (hint @ u); b = unit(b) if np.linalg.norm(b) > 1e-5 else unit(np.cross(u, root @ V(0, 1, 0)))
            m = a + u * l1 * ca + b * l1 * math.sqrt(max(0, 1 - ca * ca))
            thick = z ** .5
            for n_, x, y, x0, y0 in ((up, a, m, a0, m0), (lo, m, wr, m0, w0)):
                Q = frame(y - x, b) @ frame(y0 - x0, bend0).T; ln = np.linalg.norm(y - x) / np.linalg.norm(y0 - x0); put(n_, x, Q, (thick, ln, thick))
        return M

    def basis(g, M):
        """Bone matrices as Blender's pose values (each from its parent)."""
        out = {}
        for n, (_, _, par) in g.B.items():
            if par is None: out[n] = np.linalg.inv(g.rest[n]) @ M[n]
            else: out[n] = np.linalg.inv(np.linalg.inv(g.rest[par]) @ g.rest[n]) @ np.linalg.inv(M[par]) @ M[n]
        return out

    def point(g, M, bone, x):
        """Where a point of the standing cat, stuck to a bone, is now."""
        return (M[bone] @ np.linalg.inv(g.rest[bone]) @ np.append(x, 1))[:3]
