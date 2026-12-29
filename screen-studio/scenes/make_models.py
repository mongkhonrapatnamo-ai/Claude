#!/usr/bin/env python3
"""Makes the 3D models that come with the prototypes. All shapes are our own.

shark.glb   a paper shark in named parts (about 700 triangles), with the pose "Swim"
ribbon.glb  a long sea ribbon of 100,000 triangles with 24 bones, for the speed test
"""
import json, struct, sys
import numpy as np


class Glb:
    """Just enough of glTF 2.0 to write named parts, bones and poses into one file."""

    def __init__(self):
        self.bin = bytearray(); self.views = []; self.acc = []
        self.j = dict(asset=dict(version="2.0", generator="screen-studio/scenes"), scene=0,
                      scenes=[dict(nodes=[])], nodes=[], meshes=[], materials=[], animations=[])

    def data(self, a, kind, target=None, bounds=False, norm=False):
        while len(self.bin) % 4: self.bin.append(0)
        v = dict(buffer=0, byteOffset=len(self.bin), byteLength=a.nbytes)
        if target: v["target"] = target
        self.bin += a.tobytes(); self.views.append(v)
        c = {"f": 5126, "H": 5123, "I": 5125, "B": 5121}[a.dtype.char if a.dtype.char != "L" else "I"]
        x = dict(bufferView=len(self.views) - 1, componentType=c, count=len(a), type=kind)
        if norm: x["normalized"] = True
        if bounds: x["min"] = [float(m) for m in np.atleast_1d(a.min(0))]; x["max"] = [float(m) for m in np.atleast_1d(a.max(0))]
        self.acc.append(x); return len(self.acc) - 1

    def material(self, name, rgb, rough=0.55, metal=0.0):
        lin = [((c / 255 + 0.055) / 1.055) ** 2.4 if c > 10 else c / 255 / 12.92 for c in rgb]
        self.j["materials"].append(dict(name=name, pbrMetallicRoughness=dict(
            baseColorFactor=lin + [1.0], metallicFactor=metal, roughnessFactor=rough)))
        return len(self.j["materials"]) - 1

    def mesh(self, name, prims):
        out = []
        for p in prims:
            at = dict(POSITION=self.data(p["p"].astype("f4"), "VEC3", 34962, True), NORMAL=self.data(p["n"].astype("f4"), "VEC3", 34962))
            if "j" in p:
                at["JOINTS_0"] = self.data(p["j"].astype("u1"), "VEC4", 34962)
                at["WEIGHTS_0"] = self.data(p["w"].astype("f4"), "VEC4", 34962)
            i = p["i"].astype("u2") if len(p["p"]) < 65535 else p["i"].astype("u4")
            out.append(dict(attributes=at, indices=self.data(i.ravel(), "SCALAR", 34963), material=p["m"]))
        self.j["meshes"].append(dict(name=name, primitives=out)); return len(self.j["meshes"]) - 1

    def node(self, name, **k):
        self.j["nodes"].append(dict(name=name, **k)); return len(self.j["nodes"]) - 1

    def pose(self, name, tracks):
        a = dict(name=name, samplers=[], channels=[])
        for node, path, times, values in tracks:
            a["samplers"].append(dict(input=self.data(np.asarray(times, "f4"), "SCALAR", bounds=True),
                                      output=self.data(np.asarray(values, "f4"), "VEC4" if path == "rotation" else "VEC3"), interpolation="LINEAR"))
            a["channels"].append(dict(sampler=len(a["samplers"]) - 1, target=dict(node=node, path=path)))
        self.j["animations"].append(a)

    def save(self, path):
        while len(self.bin) % 4: self.bin.append(0)
        self.j["bufferViews"] = self.views; self.j["accessors"] = self.acc; self.j["buffers"] = [dict(byteLength=len(self.bin))]
        for k in ("animations",):
            if not self.j[k]: del self.j[k]
        t = json.dumps(self.j, separators=(",", ":")).encode(); t += b" " * (-len(t) % 4)
        with open(path, "wb") as f:
            f.write(struct.pack("<4sII", b"glTF", 2, 12 + 8 + len(t) + 8 + len(self.bin)))
            f.write(struct.pack("<II", len(t), 0x4E4F534A) + t + struct.pack("<II", len(self.bin), 0x004E4942) + self.bin)
        n = sum(self.acc[p["indices"]]["count"] // 3 for m in self.j["meshes"] for p in m["primitives"])
        print(path, f"{n} triangles, {12 + 16 + len(t) + len(self.bin)} bytes")


def flat(tris, m):
    """Triangles (n,3,3) with one normal per face: the folded-paper look."""
    t = np.asarray(tris, float); n = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]); l = np.linalg.norm(n, axis=1)
    t, n = t[l > 1e-9], n[l > 1e-9]; n /= np.linalg.norm(n, axis=1, keepdims=True)
    return dict(p=t.reshape(-1, 3), n=np.repeat(n, 3, 0), i=np.arange(len(t) * 3), m=m)


def loft(rings, close_front=None, close_back=None):
    """Quads between rings of equal length, as triangles facing outwards. Also says which strip each belongs to."""
    out = []; k0 = len(rings[0])
    strip = [s for _ in rings[1:] for s in range(k0) for _ in (0, 1)] + [s for c in (close_front, close_back) if c is not None for s in range(k0)]
    for a, b in zip(rings[:-1], rings[1:]):
        k = len(a)
        for s in range(k):
            e = (s + 1) % k
            out += [(a[s], b[s], b[e]), (a[s], b[e], a[e])]
    if close_front is not None:
        a = rings[0]; out += [(close_front, a[s], a[(s + 1) % len(a)]) for s in range(len(a))]
    if close_back is not None:
        a = rings[-1]; out += [(close_back, a[(s + 1) % len(a)], a[s]) for s in range(len(a))]
    return np.array(out, float), np.array(strip)


def fin(points, thick):
    """A flat fin given as a polygon in its own plane (x, y) with a ridge in the middle."""
    p = np.asarray(points, float); c = p.mean(0); out = []
    front = np.array([c[0], c[1], thick]); back = np.array([c[0], c[1], -thick]); q = np.c_[p, np.zeros(len(p))]
    area = sum(p[i][0] * p[(i + 1) % len(p)][1] - p[(i + 1) % len(p)][0] * p[i][1] for i in range(len(p)))
    for i in range(len(q)):
        a, b = q[i], q[(i + 1) % len(q)]
        if area < 0: a, b = b, a
        out += [(front, a, b), (back, b, a)]
    return np.array(out)


def turn(axis, deg):
    a = np.radians(deg) / 2; s = np.sin(a); v = np.zeros(4); v[axis] = s; v[3] = np.cos(a); return v


def shark(path):
    g = Glb()
    skin, belly, dark = g.material("Skin", (74, 144, 196), 0.5), g.material("Belly", (244, 248, 251), 0.6), g.material("Eye", (16, 21, 28), 0.25)
    # x points to the nose. (x, height up, height down, half width)
    prof = [(1.62, 0.10, 0.07, 0.10), (1.38, 0.22, 0.16, 0.23), (1.02, 0.36, 0.27, 0.36), (0.55, 0.48, 0.36, 0.46),
            (0.05, 0.50, 0.38, 0.47), (-0.42, 0.42, 0.32, 0.40)]
    back = [(0.16, 0.40, 0.30, 0.38), (-0.10, 0.395, 0.30, 0.37), (-0.42, 0.31, 0.23, 0.28), (-0.82, 0.20, 0.14, 0.17), (-1.16, 0.11, 0.08, 0.09)]
    K = 14

    def ring(x, up, down, wide, bend=0.0):
        a = np.arange(K) / K * 2 * np.pi; s, c = np.sin(a), np.cos(a)
        return np.c_[np.full(K, x), np.where(s > 0, s * up, s * down) + bend, c * wide]

    def split(made):
        tris, strip = made; mid = (strip + 0.5) / K * 360           # the belly is the lower strips
        low = (mid > 205) & (mid < 335)
        return [flat(tris[~low], skin), flat(tris[low], belly)]

    rf = [ring(*p) for p in prof][::-1]; rb = [ring(*p) for p in back][::-1]
    body = loft(rf, None, np.array([1.80, 0.02, 0.0])); rear = loft(rb, np.array([-1.24, 0.01, 0.0]), None)
    eye = []
    for y, z in ((0.10, 0.335), (0.10, -0.335)):
        e = []; o = np.array([1.05, y, z]); r = 0.052
        v = [np.array(q, float) * r + o for q in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]
        for a, b, c in ((0, 2, 4), (2, 1, 4), (1, 3, 4), (3, 0, 4), (2, 0, 5), (1, 2, 5), (3, 1, 5), (0, 3, 5)): e.append((v[a], v[b], v[c]))
        eye.append(np.array(e) - o)
    top = fin([(0.36, 0.0), (0.12, 0.30), (-0.20, 0.62), (-0.24, 0.30), (-0.20, 0.0)], 0.045)
    side = fin([(0.26, 0.0), (0.02, 0.34), (-0.40, 0.78), (-0.34, 0.36), (-0.20, 0.0)], 0.035)
    tail = fin([(0.10, 0.02), (-0.22, 0.34), (-0.60, 0.78), (-0.44, 0.26), (-0.30, 0.02), (-0.36, -0.20), (-0.46, -0.48), (-0.18, -0.22)], 0.04)
    mb, mr = g.mesh("Body", split(body)), g.mesh("Rear", split(rear))
    mt, ms, ml = g.mesh("Top fin", [flat(top, skin)]), g.mesh("Side fin", [flat(side, skin)]), g.mesh("Tail fin", [flat(tail, skin)])
    me = [g.mesh("Eye", [flat(e, dark)]) for e in eye]
    n = {}
    n["tf"] = g.node("Tail fin", mesh=ml, translation=[-1.10, 0.02, 0.0])
    n["re"] = g.node("Tail", mesh=mr, translation=[-0.42, 0.0, 0.0], children=[n["tf"]])
    n["top"] = g.node("Top fin", mesh=mt, translation=[0.02, 0.44, 0.0])
    ql = [float(v) for v in turn(0, 118)]; qr = [float(v) for v in turn(0, -118)]
    n["lf"] = g.node("Left fin", mesh=ms, translation=[0.42, -0.12, 0.36], rotation=ql)
    n["rf"] = g.node("Right fin", mesh=ms, translation=[0.42, -0.12, -0.36], rotation=qr)
    n["le"] = g.node("Left eye", mesh=me[0], translation=[1.05, 0.10, 0.335])
    n["ri"] = g.node("Right eye", mesh=me[1], translation=[1.05, 0.10, -0.335])
    n["b"] = g.node("Body", mesh=mb, children=[n[k] for k in ("re", "top", "lf", "rf", "le", "ri")])
    root = g.node("Shark", children=[n["b"]]); g.j["scenes"][0]["nodes"] = [root]
    T = np.linspace(0, 1.6, 17); w = T / 1.6 * 2 * np.pi

    def mul(a, b):
        x1, y1, z1, w1 = a; x2, y2, z2, w2 = b
        return [w1 * x2 + x1 * w2 + y1 * z2 - z1 * y2, w1 * y2 - x1 * z2 + y1 * w2 + z1 * x2, w1 * z2 + x1 * y2 - y1 * x2 + z1 * w2, w1 * w2 - x1 * x2 - y1 * y2 - z1 * z2]
    g.pose("Swim", [
        (n["b"], "rotation", T, [turn(1, 5 * np.sin(q)) for q in w]),
        (n["b"], "translation", T, [[0, 0.03 * np.sin(q * 2), 0] for q in w]),
        (n["re"], "rotation", T, [turn(1, 17 * np.sin(q - 0.7)) for q in w]),
        (n["tf"], "rotation", T, [turn(1, 24 * np.sin(q - 1.5)) for q in w]),
        (n["lf"], "rotation", T, [mul(turn(0, 7 * np.sin(q)), ql) for q in w]),
        (n["rf"], "rotation", T, [mul(turn(0, -7 * np.sin(q)), qr) for q in w])])
    g.save(path)


def ribbon(path):
    g = Glb(); bones, segs, around = 24, 625, 80            # 625 * 80 * 2 = 100,000
    a, b = g.material("Skin", (0, 120, 178), 0.38), None
    length = 9.0; u = np.linspace(0, 1, segs + 1); v = np.arange(around) / around * 2 * np.pi
    U, V = np.meshgrid(u, v, indexing="ij")
    r = 0.42 * np.sin(np.pi * np.clip(U * 0.96 + 0.03, 0, 1)) ** 0.55 * (1 + 0.10 * np.sin(U * 95) ** 2) * (1 + 0.05 * np.cos(V * 8))
    frill = 1 + 0.9 * np.exp(-((V - np.pi / 2) / 0.16) ** 2) * (0.55 + 0.45 * np.sin(U * 70))
    x = (U - 0.5) * length; y = np.sin(V) * r * frill; z = np.cos(V) * r * 0.72
    p = np.stack([x, y, z], -1)
    du = np.gradient(p, axis=0); dv = np.roll(p, -1, 1) - np.roll(p, 1, 1)
    n = np.cross(du, dv); l = np.linalg.norm(n, axis=-1, keepdims=True); n = n / np.maximum(l, 1e-9)
    if (n[segs // 2, :, 1] * np.sin(v)).sum() < 0: n = -n
    i0 = np.arange(segs)[:, None] * around + np.arange(around)[None]; i1 = np.arange(segs)[:, None] * around + (np.arange(around) + 1) % around
    q = np.stack([i0, i1, i0 + around, i1, i1 + around, i0 + around], -1).reshape(-1, 3)
    f = p.reshape(-1, 3); t0 = f[q[segs * around]]; nn = np.cross(t0[1] - t0[0], t0[2] - t0[0])
    if nn @ n.reshape(-1, 3)[q[segs * around][0]] < 0: q = q[:, ::-1]
    s = U.reshape(-1) * (bones - 1); lo = np.clip(np.floor(s), 0, bones - 2).astype(int); k = s - lo; k = k * k * (3 - 2 * k)
    j = np.zeros((len(f), 4), int); w = np.zeros((len(f), 4)); j[:, 0], j[:, 1] = lo, lo + 1; w[:, 0], w[:, 1] = 1 - k, k
    m = g.mesh("Ribbon", [dict(p=f, n=n.reshape(-1, 3), i=q, m=a, j=j, w=w)])
    step = length / (bones - 1); ids = []
    for b in range(bones): ids.append(g.node(f"Bone {b + 1}", translation=[-length / 2 if b == 0 else step, 0.0, 0.0]))
    for b in range(bones - 1): g.j["nodes"][ids[b]]["children"] = [ids[b + 1]]
    inv = np.tile(np.eye(4), (bones, 1, 1)); inv[:, 3, 0] = [length / 2 - step * b for b in range(bones)]
    g.j["skins"] = [dict(joints=ids, inverseBindMatrices=g.data(inv.astype("f4").reshape(-1, 16), "MAT4"), skeleton=ids[0])]
    body = g.node("Ribbon", mesh=m, skin=0); g.j["scenes"][0]["nodes"] = [ids[0], body]
    T = np.linspace(0, 4, 33); ph = T / 4 * 2 * np.pi
    bend = np.array([[11 * np.sin(q * 2 - b * 0.55) for b in range(bones)] for q in ph])
    head = np.radians(np.cumsum(bend, 1)); bend[:, 0] -= np.degrees(head.mean(1)); head = np.radians(np.cumsum(bend, 1))
    px = np.c_[np.zeros(len(T)), np.cumsum(np.cos(head[:, :-1]), 1) * step]; pz = np.c_[np.zeros(len(T)), -np.cumsum(np.sin(head[:, :-1]), 1) * step]
    g.pose("Swim", [(ids[0], "translation", T, np.c_[-px.mean(1), 0.12 * np.sin(ph), -pz.mean(1)])]        # stays in the middle
           + [(ids[b], "rotation", T, [turn(1, v) for v in bend[:, b]]) for b in range(bones)])
    g.save(path)


shark(sys.argv[1] + "/shark.glb"); ribbon(sys.argv[1] + "/ribbon.glb")
