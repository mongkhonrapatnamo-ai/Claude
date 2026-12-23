"""Builds one cat in Blender: skin, painted coat, eyes, nose, mouth, whiskers, collar, toe pads, skeleton and fur."""
import math, warnings
import bpy, numpy as np
from mathutils import Matrix
import shape, coat
from shape import V, A, hit, grad
warnings.filterwarnings('ignore', category=DeprecationWarning)

unit = lambda v: v / np.linalg.norm(v)
SIDES = (('L', 1), ('R', -1))
lin = lambda c: tuple(np.where(A(c) <= .04045, A(c) / 12.92, ((A(c) + .055) / 1.055) ** 2.4)) + (1.,)
# recolour groups as two colour channels each frame carries: g1 = second, white, earin; g2 = eye, nose, collar; g3 = anything else
GROUP = dict(base=((0, 0, 0), (0, 0, 0), (0, 0, 0)), second=((1, 0, 0), (0, 0, 0), (0, 0, 0)), white=((0, 1, 0), (0, 0, 0), (0, 0, 0)),
             earin=((0, 0, 1), (0, 0, 0), (0, 0, 0)), eye=((0, 0, 0), (1, 0, 0), (0, 0, 0)), nose=((0, 0, 0), (0, 1, 0), (0, 0, 0)),
             collar=((0, 0, 0), (0, 0, 1), (0, 0, 0)), other=((0, 0, 0), (0, 0, 0), (1, 0, 0)))


# ---------------------------------------------------------------- materials

def material(name, colour=None, group='other', rough=.6, spec=.3, image=None, ids=None, coat_=0, hair=False, sub=0, emit=0, metal=0):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; N, K = nt.nodes, nt.links
    b = N['Principled BSDF']; b.inputs['Roughness'].default_value = rough; b.inputs['Specular IOR Level'].default_value = spec
    b.inputs['Coat Weight'].default_value = coat_; b.inputs['Coat Roughness'].default_value = .08; b.inputs['Metallic'].default_value = metal
    src = None
    if image:
        t = N.new('ShaderNodeTexImage'); t.image = image; src = t.outputs['Color']
        if hair:
            # every hair a little different, lighter at the tip
            hi = N.new('ShaderNodeHairInfo'); mx = N.new('ShaderNodeHueSaturation'); r = N.new('ShaderNodeMapRange')
            mt = N.new('ShaderNodeMath'); mt.operation = 'MULTIPLY_ADD'; mt.inputs[1].default_value = .16; mt.inputs[2].default_value = 0
            K.new(hi.outputs['Random'], mt.inputs[0]); ad = N.new('ShaderNodeMath'); ad.operation = 'ADD'
            r.inputs['To Min'].default_value = .92; r.inputs['To Max'].default_value = 1.22; K.new(hi.outputs['Intercept'], r.inputs['Value'])
            K.new(mt.outputs[0], ad.inputs[0]); K.new(r.outputs[0], ad.inputs[1]); K.new(ad.outputs[0], mx.inputs['Value']); K.new(src, mx.inputs['Color']); src = mx.outputs[0]
        K.new(src, b.inputs['Base Color'])
    else: b.inputs['Base Color'].default_value = lin(colour)
    if emit: b.inputs['Emission Color'].default_value = lin(colour); b.inputs['Emission Strength'].default_value = emit
    if sub: b.inputs['Subsurface Weight'].default_value = sub; b.inputs['Subsurface Radius'].default_value = (.12, .06, .05)
    for i in range(3):
        o = N.new('ShaderNodeOutputAOV'); o.aov_name = f'g{i + 1}'
        if ids: 
            t = N.new('ShaderNodeTexImage'); t.image = ids[i]; t.interpolation = 'Closest'; K.new(t.outputs['Color'], o.inputs['Color'])
        else: o.inputs['Color'].default_value = (*GROUP[group][i], 1)
    return m

def image(name, px, data=False):
    h, w = px.shape[:2]
    im = bpy.data.images.new(name, w, h, alpha=False, float_buffer=False, is_data=data)
    if not data: im.colorspace_settings.name = 'sRGB'
    buf = np.ones((h, w, 4), np.float32); buf[..., :3] = px; im.pixels.foreach_set(buf.ravel()); im.update(); im.pack(); return im


# ---------------------------------------------------------------- meshes

def add(name, v, f, mats=(), smooth=True):
    m = bpy.data.meshes.new(name); m.from_pydata(A(v).tolist(), [], [list(map(int, q)) for q in f]); m.validate()
    if smooth: m.shade_smooth()
    o = bpy.data.objects.new(name, m); bpy.context.scene.collection.objects.link(o)
    for k in mats: m.materials.append(k)
    return o

def tube(pts, r, sides=8, close=False, flat=1., up=None):
    """A round line through the points, radius per point; flat squeezes it along the second axis."""
    p = A(pts, float); n = len(p); r = np.broadcast_to(A(r, float), (n,)); v, f = [], []
    d = np.gradient(p, axis=0) if not close else np.roll(p, -1, 0) - np.roll(p, 1, 0)
    a = V(0, 0, 1) if up is None else up
    for i in range(n):
        t = unit(d[i]); x = np.cross(t, a if up is None else up[i] if np.ndim(up) == 2 else up)
        if np.linalg.norm(x) < 1e-3: x = np.cross(t, V(1, 0, 0))
        x = unit(x); y = np.cross(t, x)
        for k in range(sides):
            q = 2 * math.pi * k / sides; v.append(p[i] + r[i] * (x * math.cos(q) * flat + y * math.sin(q)))
    for i in range(n if close else n - 1):
        for k in range(sides):
            j, l = (i + 1) % n, (k + 1) % sides; f.append((i * sides + k, i * sides + l, j * sides + l, j * sides + k))
    if not close:
        f.append(tuple(range(sides))[::-1]); f.append(tuple((n - 1) * sides + k for k in range(sides)))
    return A(v), f

def ball(c, r, R=np.eye(3), seg=20, rings=12):
    v, f = [], []
    for i in range(rings + 1):
        a = math.pi * i / rings
        for k in range(seg):
            b = 2 * math.pi * k / seg; v.append(c + R @ (A(r) * V(math.sin(a) * math.cos(b), math.sin(a) * math.sin(b), math.cos(a))))
    for i in range(rings):
        for k in range(seg):
            l = (k + 1) % seg; f.append((i * seg + k, (i + 1) * seg + k, (i + 1) * seg + l, i * seg + l))
    return A(v), f

def join(parts):
    v, f, n = [], [], 0
    for a, b in parts: v.append(a); f += [tuple(i + n for i in q) for q in b]; n += len(a)
    return np.vstack(v), f

def unwrap(o):
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=.004); bpy.ops.object.mode_set(mode='OBJECT')

def paint(o, v, part, s, size):
    """Works out the coat for every texel of the object's texture. Returns (colour picture, three group pictures)."""
    from scipy import ndimage
    me = o.data; T = len(me.polygons); uv = np.empty(len(me.loops) * 2); me.uv_layers.active.data.foreach_get('uv', uv); uv = uv.reshape(T, 3, 2) * size - .5
    vi = np.empty(len(me.loops), int); me.loops.foreach_get('vertex_index', vi); tri = v[vi.reshape(T, 3)]
    pos = np.zeros((size, size, 3), np.float32); have = np.zeros((size, size), bool)
    lo = np.floor(uv.min(1)).astype(int); span = (np.ceil(uv.max(1)).astype(int) - lo).max(1) + 1
    for K in (8, 16, 32, 64, 256):
        ks = np.where((span <= K) & (span > (0 if K == 8 else K // 2 if K < 256 else 64)))[0]
        for q in np.array_split(ks, max(1, len(ks) * K * K // 4000000 + 1)):
            if len(q) == 0: continue
            gx, gy = np.meshgrid(np.arange(K), np.arange(K)); X = lo[q, 0, None, None] + gx; Y = lo[q, 1, None, None] + gy
            a, b, c = uv[q, 0], uv[q, 1], uv[q, 2]; d = (b[:, 1] - c[:, 1]) * (a[:, 0] - c[:, 0]) + (c[:, 0] - b[:, 0]) * (a[:, 1] - c[:, 1]); d = np.where(np.abs(d) < 1e-12, 1e-12, d)
            E = lambda z: z[:, None, None]
            w0 = (E(b[:, 1] - c[:, 1]) * (X - E(c[:, 0])) + E(c[:, 0] - b[:, 0]) * (Y - E(c[:, 1]))) / E(d)
            w1 = (E(c[:, 1] - a[:, 1]) * (X - E(c[:, 0])) + E(a[:, 0] - c[:, 0]) * (Y - E(c[:, 1]))) / E(d)
            w2 = 1 - w0 - w1; m = (w0 > -.02) & (w1 > -.02) & (w2 > -.02) & (X >= 0) & (Y >= 0) & (X < size) & (Y < size)
            i, j, k = np.where(m); W = np.stack([w0[m], w1[m], w2[m]], -1)
            pos[Y[m], X[m]] = (tri[q[i]] * W[..., None]).sum(1); have[Y[m], X[m]] = True
    ys, xs = np.where(have); col, grp = np.zeros((size, size, 3), np.float32), np.zeros((size, size), int)
    P = pos[ys, xs].astype(float)
    for q in np.array_split(np.arange(len(P)), max(1, len(P) // 400000)):
        c, g = coat.paint(P[q], part, s); col[ys[q], xs[q]] = c; grp[ys[q], xs[q]] = g
    near = ndimage.distance_transform_edt(~have, return_distances=False, return_indices=True)
    col, grp = col[near[0], near[1]], grp[near[0], near[1]]
    table = A([GROUP[k] for k in ('base', 'second', 'white', 'earin')], np.float32)
    return image(f'{s.id}-{part}', col), [image(f'{s.id}-{part}-g{i}', table[grp][..., i, :], True) for i in range(3)], col


# ---------------------------------------------------------------- face

def eye_picture(s, size=256):
    """Dark rim, a warm iris that is lighter below, a big round pupil and two sparkles. Red channel of the mask = iris."""
    y, x = np.mgrid[0:size, 0:size]; u, v = (x + .5) / size * 2 - 1, (y + .5) / size * 2 - 1; r = np.hypot(u, v); st = coat.step
    dark = coat.hexc('#1d1518'); lo, hi = coat.hexc(s.coat['eye']), coat.hexc(s.coat['eye2'])
    k = np.clip(.5 - v * .62, 0, 1)[..., None]; iris = lo * (1 - k) + hi * k
    ang = np.arctan2(v, u); iris = iris * (1 + .05 * np.sin(ang * 23) * st(.3, .6, r))[..., None]
    iris = iris * (1 - .38 * st(.62, .88, r) * st(-.7, .8, v))[..., None]
    c = iris + (dark - iris) * st(.80, .87, r)[..., None]
    pr = s.pupil; p = np.hypot(u / pr[0], (v - .02) / pr[1]); c = c + (dark * .7 - c) * st(1.06, .96, p)[..., None]
    mask = st(.87, .80, r) * st(.96, 1.06, p)
    for hx, hy, hr, a in ((-.30, .36, .215, 1.), (.31, -.34, .10, .8)):
        h = st(hr + .025, hr - .025, np.hypot(u - hx, v - hy)) * a; c = c + (1 - c) * h[..., None]; mask = mask * (1 - h)
    return c, mask

def face_parts(s):
    """Everything on the head that is not skin: list of (name, vertices, faces, material key, bone), around the head's centre."""
    f = lambda P: shape.head_sdf(P, s, ears=False); out = []; marks = {}
    for n, sy in SIDES:
        c0 = s.eye_c * V(1, sy, 1); nn = unit(grad(f, hit(f, c0 + V(2, 0, 0), V(-1, 0, 0))[None])[0] * .5 + V(.5, 0, .02))
        p = hit(f, c0 + nn * 2, -nn); up = unit(V(0, sy * s.eye_tilt, 1)); up = unit(up - nn * (up @ nn)); ax = np.cross(up, nn)
        dp, ew, eh = s.eye_r; v, fc, uvs = [], [], []; R, S = 10, 36; c = p - nn * .035
        for i in range(R + 1):
            r = i / R
            for k in range(S):
                a = 2 * math.pi * k / S; v.append(c + ax * r * math.cos(a) * ew + up * r * math.sin(a) * eh + nn * dp * math.sqrt(max(0, 1 - r * r))); uvs.append((.5 + .499 * r * math.cos(a), .5 + .499 * r * math.sin(a)))
        for k in range(S):
            a = 2 * math.pi * k / S; v.append(c + ax * math.cos(a) * ew * .9 + up * math.sin(a) * eh * .9 - nn * .12); uvs.append((.5 + .499 * math.cos(a), .5 + .499 * math.sin(a)))
        for i in range(R + 1):
            for k in range(S): l = (k + 1) % S; fc.append((i * S + k, (i + 1) * S + k, (i + 1) * S + l, i * S + l) if i else (k, S + k, S + l))
        out.append((f'eye.{n}', A(v), fc, 'eye', f'eye.{n}', A(uvs))); marks[f'eye.{n}'] = (p, nn, up)
        pts = []
        for u in np.linspace(-1, 1, 15):
            q = p + ax * u * ew * s.lid_w + up * eh * (-.36 * (1 - u * u) + .06); pts.append(hit(f, q + nn, -nn) + nn * .045)
        w = .044 * np.sqrt(1.10 - np.linspace(-1, 1, 15) ** 2) + .008; out.append((f'lid.{n}', *tube(pts, w), 'line', f'lid.{n}', None))
        happy = [hit(f, p + ax * u * ew * s.lid_w + up * eh * (.36 * (1 - u * u) - .10) + nn, -nn) + nn * .045 for u in np.linspace(-1, 1, 15)]; out.append((f'glad.{n}', *tube(happy, w), 'line', f'glad.{n}', None))
    front = lambda y, z, o=0.: hit(f, V(3, y, z), V(-1, 0, 0)) + V(o, 0, 0)
    nz = s.nose_z; q = front(0, nz); nn = unit(grad(f, q[None])[0] * .5 + V(.5, 0, 0))
    v, fc = ball(V(0, 0, 0), V(.085, .135, .088)); v[:, 1] *= 1 + 3.2 * v[:, 2]; v = v * s.nose_size + q + V(-.01, 0, 0)
    out.append(('nose', v, fc, 'nose', 'head', None)); marks['nose'] = (q, nn, V(0, 0, 1))
    top = nz - .075; b = nz - .175; w = s.mouth_w
    L = [tube([front(0, z, .012) for z in np.linspace(top, b, 5)], .019)]
    for sy in (1, -1):
        P = coat.curve([(0, b, 0, 0), (.42 * w * sy, b - .085, 0, 0), (.86 * w * sy, b - .045, 0, 0), (w * sy, b + .03, 0, 0)], 14)
        L.append(tube([front(a, z, .012) for a, z, *_ in P], np.linspace(.020, .012, 14)))
    out.append(('mouthline', *join(L), 'line', 'head', None))
    m = front(0, b - .20); marks['maw'] = (m, unit(V(1, 0, -.12)), V(0, 0, 1))
    v, fc = ball(V(0, 0, 0), V(.10, .19, .215)); v[:, 1] *= 1 - 1.1 * v[:, 2]; out.append(('maw', v + m, fc, 'maw', 'maw', None))
    v, fc = ball(m + V(.055, 0, -.085), V(.085, .115, .10)); out.append(('tongue', v, fc, 'tongue', 'maw', None))
    T = [tube([m + V(.075, sy * .105, .15), m + V(.10, sy * .10, .06)], [.028, .004]) for sy in (1, -1)]; out.append(('fangs', *join(T), 'tooth', 'maw', None))
    # a tongue tip that comes out for licking
    lk = front(0, b - .06); out.append(('lick', *ball(lk + V(.05, 0, -.07), V(.05, .085, .12)), 'tongue', 'lick', None)); marks['lick'] = (lk, V(1, 0, 0), V(0, 0, 1))
    L = []
    for sy in (1, -1) if s.whisker else ():
        for k, (dz, lift) in enumerate(((.05, .16), (-.02, .0), (-.09, -.16))):
            o = s.pad_c * V(1, sy, 1) + V(.10, sy * .12, dz); o = hit(f, o + V(.6, sy * .8, 0), V(-.6, -sy * .8, 0)); d = unit(V(.18, sy, lift)); Ln = s.whisker * (1, 1.08, .92)[k]
            L.append(tube([o + d * Ln * t + V(-.22, 0, -.16) * t * t * Ln for t in np.linspace(0, 1, 9)], np.linspace(*getattr(s, 'whisker_r', (.012, .0035)), 9), 5))
    if L: out.append(('whiskers', *join(L), 'whisker', 'head', None))
    return out, marks

def collar_ring(s):
    """A band round the neck, fitted to the skin, and a little bell at the front."""
    f = lambda P: shape.body_sdf(P, s); ax = unit(s.neck1 - s.neck0); c = s.neck0 + (s.neck1 - s.neck0) * s.collar_at
    e1 = unit(np.cross(ax, V(0, 1, 0))); e2 = V(0, 1, 0)                # e1 points down and forward
    if e1[0] < 0: e1 = -e1
    P = []
    for a in np.linspace(0, 2 * math.pi, 56, endpoint=False):
        d = e1 * math.cos(a) + e2 * math.sin(a); P.append(hit(f, c + d * 2, -d) + d * (s.collar_out * (.75 + .25 * math.cos(a))))
    P = A(P); up = np.repeat(ax[None], len(P), 0); s.ring = P
    band = tube(P, .085, 10, True, .55, up)
    bell = P[0] + e1 * .11 + V(.02, 0, -.07)
    return band, bell, e1, ax


# ---------------------------------------------------------------- the whole cat

def bones(s):
    """name: (head, tail, parent)."""
    B = dict(root=(V(0, 0, 0), V(0, 0, .4), None), hips=(s.hips, s.spine, 'root'), spine=(s.spine, s.chest, 'hips'), chest=(s.chest, s.neck0 + (s.neck1 - s.neck0) * .45, 'spine'),
             neck=(s.neck0 + (s.neck1 - s.neck0) * .45, s.head_pivot, 'chest'), head=(s.head_pivot, s.head_pivot + V(0, 0, .9), 'neck'))
    H = s.head_at
    for n, sy in SIDES:
        m = V(1, sy, 1)
        B[f'uparm.{n}'] = (s.shoulder * m, s.elbow * m, 'chest'); B[f'forearm.{n}'] = (s.elbow * m, s.wrist * m, f'uparm.{n}'); B[f'ffoot.{n}'] = (s.wrist * m, s.fpaw * m + V(.15, 0, -.06), f'forearm.{n}')
        B[f'thigh.{n}'] = (s.hipj * m, s.knee * m, 'hips'); B[f'shin.{n}'] = (s.knee * m, s.hock * m, f'thigh.{n}'); B[f'hfoot.{n}'] = (s.hock * m, s.hpaw * m + V(.2, 0, -.05), f'shin.{n}')
        for ft in ('ffoot', 'hfoot'): a, b, _ = B[f'{ft}.{n}']; B[f'pad_{ft}.{n}'] = (a, b, f'{ft}.{n}')
        o = H + s.ear_c * m; B[f'ear.{n}'] = (o, o + unit(s.ear_up) * m * s.ear_h * .8, 'head')
        for k in ('eye', 'lid', 'glad'):
            p, nn, up = s.marks[f'eye.{n}']; B[f'{k}.{n}'] = (H + p, H + p + nn * .3, 'head')
    B['jaw'] = (H + V(.30, 0, -.42), H + V(.95, 0, -.62), 'head')
    for k in ('maw', 'lick'): p = s.marks[k][0]; B[k] = (H + p, H + p + V(.3, 0, 0), 'head')
    for i in range(len(s.tail) - 1): B[f'tail{i + 1}'] = (s.tail[i], s.tail[i + 1], 'hips' if i == 0 else f'tail{i}')
    return B

ONLY_FACE = ('eye', 'lid', 'glad', 'pad', 'jaw', 'maw', 'lick', 'ear', 'root', 'head')

def build(s, fur=True, tex=1024, h=(.055, .038), painted_fur=False):
    """Makes the cat in a new scene, standing. Returns a dict with the armature and the parts."""
    bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene; C = s.coat
    bv, bt = shape.mesh(lambda P: shape.body_sdf(P, s), *s.body_box, h[0]); hv, ht = shape.mesh(lambda P: shape.head_sdf(P, s), *s.head_box, h[1])
    body = add('body', bv, bt); head = add('head', hv + s.head_at, ht)
    for o in (body, head): unwrap(o)
    s.painted_fur = bool(painted_fur) and s.style == 'fur'; bi, bg, _ = paint(body, bv, 'body', s, tex); hi, hg, _ = paint(head, hv, 'head', s, tex)
    M = {}
    if s.style == 'fur' or painted_fur is None: M['skin'] = [material('skin-body', image=bi, ids=bg, rough=.9 if s.style == 'fur' else .42, spec=.1 if s.style == 'fur' else .5), material('skin-head', image=hi, ids=hg, rough=.9 if s.style == 'fur' else .42, spec=.1 if s.style == 'fur' else .5)]
    # a smooth cat is drawn in plain grey: only the light is taken from the picture, the coat colours are put on it by pack.py
    else: M['skin'] = [material(f'skin-{n}', colour=(.70, .70, .70), ids=g, rough=.46, spec=.5, coat_=.38) for n, g in (('body', bg), ('head', hg))]
    M['hair'] = [material('hair-body', image=bi, ids=bg, rough=.62, spec=.25, hair=True), material('hair-head', image=hi, ids=hg, rough=.62, spec=.25, hair=True)]
    M['line'] = material('line', coat.hexc(C.get('line', '#3a2a2e')), rough=.7); M['nose'] = material('nose', coat.hexc(C['nose']), 'nose', rough=.35, spec=.5, sub=.1)
    M['maw'] = material('maw', coat.hexc('#7a2433'), rough=.6); M['tongue'] = material('tongue', coat.hexc('#f08c93'), rough=.4, spec=.5); M['tooth'] = material('tooth', coat.hexc('#ffffff'), rough=.3)
    M['whisker'] = material('whisker', coat.hexc('#ffffff'), rough=.5, emit=.25); M['collar'] = material('collar', coat.hexc(C['collar']), 'collar', rough=.5, spec=.4)
    M['bell'] = material('bell', coat.hexc('#ffc53d'), rough=.28, metal=.35, spec=.6, coat_=.5); M['bean'] = material('bean', coat.hexc(C['nose']), 'nose', rough=.5, sub=.1)
    # pads show only on a lifted paw: what would stick out under a standing one takes the look of the paw
    if painted_fur is False:
        nt = M['bean'].node_tree; N, K = nt.nodes, nt.links; b = N['Principled BSDF']; pg = getattr(s, 'paw_group', 'white')
        pos = N.new('ShaderNodeNewGeometry'); sep = N.new('ShaderNodeSeparateXYZ'); gt = N.new('ShaderNodeMath'); gt.operation = 'GREATER_THAN'; gt.inputs[1].default_value = .03
        K.new(pos.outputs['Position'], sep.inputs[0]); K.new(sep.outputs['Z'], gt.inputs[0])
        def pick(low, high, to): x = N.new('ShaderNodeMix'); x.data_type = 'RGBA'; x.inputs[6].default_value, x.inputs[7].default_value = low, high; K.new(gt.outputs[0], x.inputs[0]); K.new(x.outputs[2], to)
        pick(lin((.70, .70, .70)) if s.style == 'smooth' else lin(coat.hexc(C[pg])), lin(coat.hexc(C['nose'])), b.inputs['Base Color'])
        for k, o in enumerate([n for n in N if n.type == 'OUTPUT_AOV']): pick((*GROUP[pg][k], 1), (*GROUP['nose'][k], 1), o.inputs['Color'])
    ep, em = eye_picture(s); z = np.zeros_like(em)
    ids = [image('eye-g0', np.stack([z, z, z], -1), True), image('eye-g1', np.stack([em, z, z], -1), True), image('eye-g2', np.stack([1 - em, z, z], -1), True)]
    M['eye'] = material('eye', image=image('eye', ep), ids=ids, rough=.25, spec=.5 if s.style == 'fur' else .2, coat_=.35 if s.style == 'fur' else 0)
    nt = M['eye'].node_tree; b = nt.nodes['Principled BSDF']; t = [n for n in nt.nodes if n.type == 'TEX_IMAGE' and n.image.name.startswith('eye') and '-g' not in n.image.name][0]
    nt.links.new(t.outputs['Color'], b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value = .35       # eyes stay bright under the brow
    body.data.materials.append(M['skin'][0]); body.data.materials.append(M['hair'][0]); head.data.materials.append(M['skin'][1]); head.data.materials.append(M['hair'][1])

    parts, s.marks = face_parts(s); rigid = []
    for name, v, f, mat, bone, uv in parts:
        o = add(name, v + s.head_at, f, [M[mat]])
        if uv is not None:
            l = o.data.uv_layers.new(name='UVMap'); vi = np.empty(len(o.data.loops), int); o.data.loops.foreach_get('vertex_index', vi); l.data.foreach_set('uv', uv[vi].ravel())
        rigid.append((o, bone))
    band, bell, e1, ax = collar_ring(s); rigid.append((add('collar', *band, [M['collar']]), 'neck'))
    rigid.append((add('bell', *ball(bell, V(1, 1, 1) * .145), [M['bell']]), 'neck'))
    R = np.stack([e1, V(0, 1, 0), np.cross(e1, V(0, 1, 0))], 1)
    slit = [tube([bell + V(math.cos(a) * .144, math.sin(a) * .144, -.035) for a in np.linspace(-1.5, 1.5, 13)], .010), ball(bell + V(.128, 0, -.066), V(1, 1, 1) * .026)]
    rigid.append((add('bellslit', *join(slit), [M['line']]), 'neck'))
    for n, sy in SIDES:
        for foot, c, r in (('ffoot', s.fpaw, s.fpaw_r), ('hfoot', s.hpaw, s.hpaw_r)):
            c = c * V(1, sy, 1); tuck = 1 if s.style == 'fur' else .80; P = [ball(c + V(-.06, 0, -r[2] + .030), V(r[0] * .32, r[1] * .40, .036))]
            for i in range(4): u = (i - 1.5) / 1.5; P.append(ball(c + V(r[0] * (.46 - .16 * u * u) * tuck, r[1] * .58 * u * tuck, -r[2] + .030), V(r[0] * .13, r[1] * .15, .036), seg=12, rings=8))
            rigid.append((add(f'beans-{foot}.{n}', *join(P), [M['bean']]), f'pad_{foot}.{n}'))

    # skeleton
    B = bones(s); ad = bpy.data.armatures.new('skeleton'); arm = bpy.data.objects.new(s.id, ad); sc.collection.objects.link(arm); bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    for n, (a, b_, p) in B.items():
        e = ad.edit_bones.new(n); e.head, e.tail = a, b_; e.use_deform = n != 'root'
        if p: e.parent = ad.edit_bones[p]
    bpy.ops.object.mode_set(mode='OBJECT')
    # the head is stiff but for its ears and chin
    H = s.head_at; q = hv.copy(); wj = np.exp(-(((q - V(.95, 0, -.70)) / V(.42, .40, .25)) ** 2).sum(1)); wj = np.clip(wj * 1.25, 0, 1) * (q[:, 2] < -.42); W = {'jaw': wj}
    for n, sy in SIDES:
        up = (q - s.ear_c * V(1, sy, 1)) @ unit(s.ear_up * V(1, sy, 1)); W[f'ear.{n}'] = coat.step(-.05, .35, up) * (q[:, 1] * sy > .15) * (q[:, 2] > .35)
    W['head'] = np.clip(1 - sum(W.values()), 0, 1); weights(head, W)
    for o, bone in rigid: weights(o, {bone: np.ones(len(o.data.vertices))})
    body_weights(body, bv, B, s)
    for o in [body, head] + [o for o, _ in rigid]:
        o.parent = arm; m = o.modifiers.new('skeleton', 'ARMATURE'); m.object = arm
    fur = fur and s.style == 'fur'
    cat = dict(arm=arm, body=body, head=head, parts=[o for o, _ in rigid], bones=B, spec=s, mats=M, bv=bv, hv=hv)
    if fur: grow(cat)
    return cat

def weights(o, W):
    for n, w in W.items():
        g = o.vertex_groups.new(name=n)
        for lvl in np.unique(np.round(w, 2)):
            if lvl > 0: g.add(np.where(np.round(w, 2) == lvl)[0].tolist(), float(lvl), 'REPLACE')

def seg_dist(P, a, b):
    ab = b - a; t = np.clip((P - a) @ ab / (ab @ ab), 0, 1); return np.sqrt(((P - a - t[:, None] * ab) ** 2).sum(1)), t

def body_weights(o, P, B, s):
    """Each point follows the bones nearest to it, blended softly. Legs and tail keep to their own side."""
    names = [n for n in B if not n.startswith(ONLY_FACE)]; D = {}
    size = dict(hips=.95, spine=.95, chest=.92, neck=.85); 
    for n in names:
        d, _ = seg_dist(P, B[n][0], B[n][1]); k = n.split('.')[0]
        r = size.get(k) or dict(uparm=.42, forearm=.34, ffoot=.32, thigh=.60, shin=.40, hfoot=.34).get(k) or s.tail_r[int(k[4:]) - 1] * 1.15
        r *= s.weight_size.get(k, 1); D[n] = d / r
        if n.endswith('.L'): D[n] = D[n] + np.clip(-P[:, 1], 0, None) * 20
        if n.endswith('.R'): D[n] = D[n] + np.clip(P[:, 1], 0, None) * 20
    E = np.stack([D[n] for n in names], 1); w = np.exp(-((E - E.min(1, keepdims=True)) * s.weight_sharp) ** 1.5)
    order = np.argsort(-w, 1); 
    for i in range(4, w.shape[1]): w[np.arange(len(w)), order[:, i]] = 0
    # even out the borders over the skin
    ed = np.empty(len(o.data.edges) * 2, int); o.data.edges.foreach_get('vertices', ed); ed = ed.reshape(-1, 2); n = len(P); cnt = np.bincount(ed.ravel(), minlength=n)[:, None]
    w /= w.sum(1, keepdims=True)
    for _ in range(s.weight_smooth):
        a = np.zeros_like(w); np.add.at(a, ed[:, 0], w[ed[:, 1]]); np.add.at(a, ed[:, 1], w[ed[:, 0]]); w = .4 * w + .6 * a / np.maximum(cnt, 1)
    order = np.argsort(-w, 1)
    for i in range(4, w.shape[1]): w[np.arange(n), order[:, i]] = 0
    w /= w.sum(1, keepdims=True)
    # a paw keeps its shape: all of it goes with the foot
    for ft, c, r, ank in (('ffoot', s.fpaw, s.fpaw_r, s.wrist), ('hfoot', s.hpaw, s.hpaw_r, s.hock)):
        for n_, sy in SIDES:
            d = np.sqrt((((P - c * V(1, sy, 1)) / (r * V(1.25, 1.3, 1.0))) ** 2).sum(1)); k = coat.step(1.35, .95, d) * coat.step(ank[2] + .10, ank[2] - .06, P[:, 2]); hot = np.zeros(w.shape[1]); hot[names.index(f'{ft}.{n_}')] = 1; w = w + (hot - w) * k[:, None]
    weights(o, {k: w[:, i] for i, k in enumerate(names)})


# ---------------------------------------------------------------- fur

def fur_length(P, part, s):
    """Hair length at each point, in units."""
    F = s.fur; st = coat.step
    if part == 'head':
        Q = P.copy(); Q[:, 1] = np.abs(Q[:, 1]); x, y, z = Q.T
        L = np.full(len(P), F['head'])
        ck = st(.55, 1.0, y) * st(.25, -.25, z) * st(.95, .35, x); L += (F['cheek'] - L) * ck
        fr = st(.50, .80, x) * st(.95, .60, y); L += (F['face'] - L) * fr
        d = np.sqrt((((Q - s.eye_c) / V(.5, .46, .48)) ** 2).sum(1)); L += (.03 - L) * st(1.05, .85, d)
        d = np.sqrt((((Q - s.pad_c) / V(.40, .42, .32)) ** 2).sum(1)); L += (.032 - L) * st(1.1, .8, d)
        o = s.ear_c; up = (Q - o) @ unit(s.ear_up); L += (F['ear'] - L) * st(.0, .18, up)
        L += (F['tuft'] - L) * coat.inner_ear(P, s) * st(.62, .30, up / s.ear_h)
        nose = np.sqrt((((P - s.marks['nose'][0]) / V(.2, .15, .11)) ** 2).sum(1)); L *= st(.75, 1.0, nose)
        mw = np.sqrt((((P - s.marks['maw'][0]) / V(.3, .22, .20)) ** 2).sum(1)); L *= st(.3, 1.1, mw) * .5 + .5
        return L
    Q = shape.side(P); x, y, z = Q.T; L = np.full(len(P), F['body'])
    L += (F['belly'] - L) * st(1.0 + s.lifted, .7 + s.lifted, z); L += (F['chest'] - L) * st(.85, 1.25, x) * st(.5, .8, z)
    foot = np.minimum(seg_dist(Q, s.elbow, s.fpaw)[0] - .30, seg_dist(Q, s.hock, s.hpaw)[0] - .30)
    L += (F['leg'] - L) * st(.12, .0, foot) * st(.85, .6, z); L += (F['paw'] - L) * st(.42, .28, z)
    # the fur is pressed flat under the collar
    d = np.sqrt(((P[:, None] - s.ring[None]) ** 2).sum(-1)).min(1); L += (.04 - L) * st(s.collar_out + .20, s.collar_out + .06, d)
    t, r = coat.tail_pos(P, s); tl = (t > .02) & (r < .6); L = np.where(tl, L + (F['tail'] - L) * st(.02, .22, t), L)
    return L

def grow(cat):
    """Hair on the skin: a few thousand guide hairs with many finer ones around each."""
    s = cat['spec']; tailmask = coat.tail_pos(cat['bv'], s); tl = ((tailmask[0] > .05) & (tailmask[1] < .6)).astype(float)
    leg = np.zeros(len(cat['bv']))
    for o, part, P, mask, n, comb in ((cat['body'], 'body', cat['bv'], 1 - tl, s.hairs[0], V(-.55, 0, -.55)), (cat['body'], 'body', cat['bv'], tl, s.hairs[1], unit(s.tail[-1] - s.tail[0]) * .8), (cat['head'], 'head', cat['hv'], None, s.hairs[2], V(-.62, 0, -.12))):
        L = fur_length(P, part, s); top = L.max(); k = len(o.particle_systems)
        md = o.modifiers.new(f'fur{k}', 'PARTICLE_SYSTEM'); ps = o.particle_systems[-1]; st = ps.settings; st.name = f'fur-{part}{k}'
        gl = o.vertex_groups.new(name=f'len{k}'); gd = o.vertex_groups.new(name=f'den{k}')
        for lv in np.unique(np.round(L / top, 2)):
            if lv > 0: gl.add(np.where(np.round(L / top, 2) == lv)[0].tolist(), float(lv), 'REPLACE')
        den = np.ones(len(P)) if mask is None else mask; den = den * (L > .012); gd.add(np.where(den > .5)[0].tolist(), 1., 'REPLACE')
        ps.vertex_group_length = gl.name; ps.vertex_group_density = gd.name; ps.seed = 7 + k
        st.type = 'HAIR'; st.count = n; st.hair_step = 4; st.use_advanced_hair = True; st.emit_from = 'FACE'; st.use_emit_random = True; st.use_even_distribution = True
        st.hair_length = 1.; st.normal_factor = .010; st.object_align_factor = comb * .012 * s.comb; st.factor_random = .0012; st.hair_length = top
        st.child_type = 'INTERPOLATED'; st.child_percent = 4; st.rendered_child_count = s.children; st.child_length = 1; st.child_length_threshold = .3
        st.clump_factor = s.clump; st.clump_shape = .2; st.roughness_1 = .008; st.roughness_1_size = .4; st.roughness_2 = .012; st.roughness_2_size = .6; st.roughness_endpoint = .012; st.child_radius = .09
        st.radius_scale = 1; st.root_radius = s.hair_r[0]; st.tip_radius = s.hair_r[1]; st.shape = 0; st.use_close_tip = True; st.material = 2; st.render_step = 3; st.display_step = 2
