"""Climbing poses for pixel Bualoy, read from the frames of the 3D cat: 3x3 pixels there are one here, in the pixel cat's own colours, and
where the face is seen it is the hand-drawn head of pixel_bualoy.py.
usage: python3 pixel_climb.py <bualoy-smooth with climbing poses.auracat> <bualoy-pixel.auracat> <out.auracat> [<look.png>]"""
import io, json, sys, zipfile
import numpy as np
from PIL import Image
import pixel_bualoy as pb

N = pb.NUM; W, H = 96, 80
SIDE, BACK = ('climb', 'climbhold', 'climbup'), ('climbback', 'climbbackhold', 'climbbackup')

def frames(z, pack, name):
    """Every frame as (colours 0..255, alpha, group of each pixel)."""
    a = np.asarray(Image.open(io.BytesIO(z.read(pack['animations'][name]['sheet']))).convert('RGBA')).astype(int)
    group = {int(k[1:], 16): v for k, v in pack['recolor'].items()}; code = (a[..., 0] << 16) + (a[..., 1] << 8) + a[..., 2]; g = np.full(code.shape, '', object)
    for c in np.unique(code): g[code == c] = group.get(int(c), '')
    return [(a[:, i:i + W * 3, :3], a[:, i:i + W * 3, 3] > 128, g[:, i:i + W * 3]) for i in range(0, a.shape[1], W * 3)]

def small(col, on, group, back):
    """96x80 numbers of one frame: what covers most of each 3x3, stripes and the collar a little sooner, since they are thin."""
    mean = lambda x: x.reshape(H, 3, W, 3).mean((1, 3)); cov = mean(on * 1.); k = cov >= .5; f = np.full((H, W), -1); share = {g: mean((group == g) & on) / np.maximum(cov, 1e-3) for g in ('base', 'second', 'white', 'earin', 'eye', 'nose', 'collar')}
    light = mean(np.where(on, col @ [.3, .59, .11], 0)) / np.maximum(cov, 1e-3); f[k] = N['b']; fur = k & (share['second'] <= .40) & (share['white'] <= .5); f[fur & (light < np.percentile(light[fur], 14))] = N[':']
    f[k & (share['white'] > .5)] = N['w']; f[k & (share['second'] > .40)] = N['S']; f[k & (share['earin'] > .5)] = N['I']; f[k & (share['collar'] > .30)] = N['C']
    if back: f[k & (share['earin'] > 0) & (f == N['I'])] = N['b']
    return f

def ears(f, x, y):
    """From behind the ears of the 3D cat are hardly to be seen at this size: two pointed ones on the corners of the head at (x, y)."""
    f = f.copy(); x, y = round(x), round(y)
    for s in (-1, 1):
        C = [(min(np.nonzero(f[:, c] >= 0)[0], default=H), abs(c - x)) for c in range(int(x) + s * 9, int(x) + s * 16, s)]; ty, far = min(((t, -d) for t, d in C if t < y + 6), default=(int(y), -11)); ty, tx = int(ty), int(x) - s * far
        for r in range(8):
            for c in range(r + 2): f[ty - 5 + r, tx + s * (r // 3) - s * c] = N['b']
    return f

# the leg that reaches over the edge is too thin at this size, so it is drawn: (row, column, pixels)
REACH = [(41, 43, '###'), (42, 42, '#www#'), (43, 42, '#wwww#'), (44, 35, '########wwww#'), (45, 35, 'bbwwwwwwwwww#'), (46, 35, 'wwwwwwwwwww#.'), (47, 39, '########')]

def main():
    src, own, out = sys.argv[1:4]; z = zipfile.ZipFile(src); big = json.loads(z.read('pack.json')); y = zipfile.ZipFile(own); pack = json.loads(y.read('pack.json')); files = {i.filename: y.read(i.filename) for i in y.infolist()}
    lut = np.array([(*c, 255) for _, c in pb.PAL] + [(0, 0, 0, 0)], np.uint8); rows = []
    for a in SIDE + BACK:
        d = big['animations'][a]; L, P = [], []
        for i, (col, on, g) in enumerate(frames(z, big, a)):
            f = small(col, on, g, a in BACK); p = d['points'][i]; at = p['head'][0] / 3, p['head'][1] / 3
            if a in SIDE:
                shut = a == 'climbhold' and i == 3; x0, y0 = round(at[0] - 61), round(at[1] - 21)
                f, (dx, dy) = pb.put(f, None, ((x0 - 5, x0 + 6), (y0 - 5, y0 + 6)), collar=False, shut=shut); P += pb.spots((dx, dy))
                if shut: f, _ = pb.put(small(col, on, g, False), (dx, dy) if not L else prev, collar=False, shut=True); P[-1:] = pb.spots(prev)
                prev = dx, dy
            else: f = ears(f, *at); P.append(dict(head=[round(at[0], 1), round(at[1], 1), p['head'][2]], neck=[round(p['neck'][0] / 3, 1), round(float(np.nonzero(f == N['C'])[0].mean()) - 1, 1)]))          # a scarf lies over the collar
            f = pb.tidy(f); L.append(pb.draw(f, REACH) if (a, i) == ('climbup', 0) else f)
        im = Image.fromarray(lut[np.concatenate(L, 1)]); b = io.BytesIO(); im.save(b, 'PNG', optimize=True); files[a + '.png'] = b.getvalue(); rows.append(im)
        new = {**d, 'sheet': a + '.png', 'points': P}
        for k in ('wall', 'ledge'):
            if k in d: new[k] = round(d[k] / 3)
        if 'stride' in d: new['stride'] = round(d['stride'] / 3, 1)
        pack['animations'][a] = new
    files['pack.json'] = json.dumps(pack, ensure_ascii=False, indent=1).encode()
    with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as o:
        for n, b in files.items(): o.writestr(n, b)
    if len(sys.argv) > 4:
        im = Image.new('RGBA', (W * 8, H * len(rows)), (200, 220, 230, 255))
        for i, r in enumerate(rows): im.alpha_composite(r, (0, i * H))
        im.resize((im.width * 2, im.height * 2), Image.NEAREST).convert('RGB').save(sys.argv[4])
    print(out, {a: big['animations'][a]['frames'] for a in SIDE + BACK})

if __name__ == '__main__': main()
