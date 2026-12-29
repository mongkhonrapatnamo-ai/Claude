#!/usr/bin/env python3
"""Makes light.bin: the soft studio light both prototypes use, so a model looks the same in each.

Layout (little endian): 'SPL1', u32 face size, u32 levels, 27 floats of diffuse light
(3 bands of spherical harmonics, already scaled for the shader), then for every level the six
cube faces (+x -x +y -y +z -z) as packed R11F_G11F_B10F texels.
"""
import struct, sys
import numpy as np

SIZE, LEVELS = 64, 5


def sky(d):
    """Radiance of the studio for unit directions d (..., 3). y is up."""
    x, y, z = d[..., 0], d[..., 1], d[..., 2]
    up = np.clip(y * 0.5 + 0.5, 0, 1)[..., None]
    base = (1 - up) * np.array([0.30, 0.34, 0.40]) + up * np.array([0.92, 0.95, 1.0])

    def box(direction, spread, power, colour):
        v = np.array(direction, float); v /= np.linalg.norm(v)
        c = np.clip((d @ v - np.cos(spread)) / (1 - np.cos(spread)), 0, 1)
        c = c * c * (3 - 2 * c)
        return c[..., None] * power * np.array(colour)

    base = base + box((-0.7, 0.75, 0.6), 0.62, 5.5, (1.0, 0.98, 0.95))
    base = base + box((0.95, 0.25, 0.35), 0.45, 2.2, (0.86, 0.94, 1.0))
    base = base + box((0.1, 0.35, -1.0), 0.50, 2.6, (1.0, 1.0, 1.0))
    base = base + box((0.0, -1.0, 0.1), 0.80, 0.35, (0.75, 0.88, 1.0))
    return base


def face_dirs(n):
    t = (np.arange(n) + 0.5) / n * 2 - 1
    s, r = np.meshgrid(t, t)          # s to the right, r down
    o = np.ones_like(s)
    faces = [(o, -r, -s), (-o, -r, s), (s, o, r), (s, -o, -r), (s, -r, o), (-s, -r, -o)]
    out = np.stack([np.stack(f, -1) for f in faces])
    return out / np.linalg.norm(out, axis=-1, keepdims=True)


def rough_of(level):
    lod = level / (LEVELS - 1)
    return 0.0 if lod == 0 else min(1.0, max(0.0, (np.sqrt(4 - 4 * lod) - 2) / -2))


def hammersley(n):
    i = np.arange(n, dtype=np.uint32)
    b = i.copy()
    b = (b << 16) | (b >> 16)
    b = ((b & 0x55555555) << 1) | ((b & 0xAAAAAAAA) >> 1)
    b = ((b & 0x33333333) << 2) | ((b & 0xCCCCCCCC) >> 2)
    b = ((b & 0x0F0F0F0F) << 4) | ((b & 0xF0F0F0F0) >> 4)
    b = ((b & 0x00FF00FF) << 8) | ((b & 0xFF00FF00) >> 8)
    return (i + 0.5) / n, b / 2 ** 32


def blur(dirs, rough, samples=512):
    a = max(rough * rough, 1e-3)
    u, v = hammersley(samples)
    phi = 2 * np.pi * u
    cos = np.sqrt((1 - v) / (1 + (a * a - 1) * v)); sin = np.sqrt(1 - cos * cos)
    h = np.stack([sin * np.cos(phi), sin * np.sin(phi), cos], -1)
    l = 2 * h[:, 2:3] * h - np.array([0, 0, 1.0])
    l = l[l[:, 2] > 0]
    n = dirs.reshape(-1, 3)
    ref = np.where(np.abs(n[:, 1:2]) < 0.99, np.array([[0, 1.0, 0]]), np.array([[1.0, 0, 0]]))
    t = np.cross(ref, n); t /= np.linalg.norm(t, axis=1, keepdims=True)
    b = np.cross(n, t)
    total, weight = np.zeros_like(n), 0.0
    for lx, ly, lz in l:
        total += lz * sky(t * lx + b * ly + n * lz); weight += lz
    return (total / weight).reshape(dirs.shape)


def pack(rgb):
    def f(v, mant):
        v = np.clip(v, 0, 60000.0)
        m, e = np.frexp(v)                                  # v = m * 2^e, m in [0.5, 1)
        e = e + 14
        normal = np.floor((m * 2 - 1) * (1 << mant) + 0.5).astype(np.int64)
        code = (e.astype(np.int64) << mant) + normal
        small = np.floor(v * (1 << (14 + mant)) + 0.5).astype(np.int64)
        return np.where(e <= 0, small, code).astype(np.uint32)
    return f(rgb[..., 0], 6) | (f(rgb[..., 1], 6) << 11) | (f(rgb[..., 2], 5) << 22)


def harmonics():
    n = 128
    d = face_dirs(n)
    t = (np.arange(n) + 0.5) / n * 2 - 1
    s, r = np.meshgrid(t, t)
    area = 4 / n / n / (1 + s * s + r * r) ** 1.5
    w = np.broadcast_to(area, d.shape[:3])[..., None]
    x, y, z = d[..., 0], d[..., 1], d[..., 2]
    k = [0.282095, 0.488603, 0.488603, 0.488603, 1.092548, 1.092548, 0.315392, 1.092548, 0.546274]
    b = [np.ones_like(x), y, z, x, x * y, y * z, 3 * z * z - 1, z * x, x * x - y * y]
    cosine = [1.0, 2 / 3, 2 / 3, 2 / 3, 0.25, 0.25, 0.25, 0.25, 0.25]   # A_l / pi
    L = sky(d) * w
    return np.array([[(L[..., c] * b[i]).sum() * k[i] * k[i] * cosine[i] for c in range(3)] for i in range(9)])


def main(path):
    sh = harmonics()
    out = [b"SPL1", struct.pack("<II", SIZE, LEVELS), sh.astype("<f4").tobytes()]
    for level in range(LEVELS):
        d = face_dirs(SIZE >> level)
        rgb = sky(d) if level == 0 else blur(d, rough_of(level))
        out.append(pack(rgb).astype("<u4").tobytes())
    data = b"".join(out)
    open(path, "wb").write(data)
    print(path, len(data), "bytes; light from above", (sh[0] + sh[1]).round(2), "from below", (sh[0] - sh[1]).round(2))


main(sys.argv[1])
