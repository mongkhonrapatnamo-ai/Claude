"""Pixel frames straight from the 3D cat, for poses nobody has drawn: the body is rendered without its head, read as pixels in the cat's own
colours, and gets the hand-drawn head of pixel_bualoy.py. Seen from behind there is no face, so there the head comes from the model as well.
Writes one row of 96x80 frames per pose.
usage: python3 pixel_body.py <folder for the renders> <own.png> <climb.png>          then: python3 pixel_bualoy.py <pack> ... own=<own.png> climb=<climb.png>"""
import json, math, os, sys
import numpy as np
from PIL import Image, PngImagePlugin
import pixel_bualoy as pb

POSES = {'stretch': 14, 'knead': 12, 'held': 10}; CLIMBS = {'climb': 8, 'climbhold': 4, 'climbup': 4, 'climbback': 8, 'climbbackhold': 4, 'climbbackup': 4}; Q = 6          # frames of each, and picture pixels per art pixel
REACH = dict(off=1.75, fz=1.85)          # a little further from the wall than the 3D cat, so that all four paws show on it
N = pb.NUM

def stripes(body, head, spine=True):
    """The tabby stripes as they are drawn in pixel art: fewer, and thicker by these factors. Without the line along the spine, seen from behind."""
    import coat
    if not hasattr(coat, 'fine'): coat.fine = coat.tabby_body, coat.tabby_head
    wide = lambda L, k: np.column_stack([L[:, :3], L[:, 3] * k])
    coat.tabby_body = lambda s: [wide(L, body) for i, L in enumerate(coat.fine[0](s)) if i % 12 not in (5, 6, 7) and (spine or i != 24)]
    coat.tabby_head = lambda s: [wide(L, head) for L in coat.fine[1](s)]

def render(folder):
    """Draws what is not there yet. Returns for every frame, in art pixels: the middle of the head, where a hat goes and how it leans, and the neck."""
    import bpy, anim, cats, model, poses, studio
    os.makedirs(folder, exist_ok=True); poses.ANIMS.update(poses.CLIMBS); at = {}
    for back in (False, True):
        s = cats.bualoy_smooth(); stripes(1., 1.2, spine=False) if back else stripes(1.45, 1.); cat = model.build(s, tex=2048); rig = anim.rig_of(cat); usual = dict(s.climb)
        studio.setup(96 * Q, 80 * Q, 12, denoise=False, style=s.style); studio.game_camera(); sc = bpy.context.scene; bpy.context.view_layer.use_pass_z = True
        im = sc.render.image_settings; im.media_type = 'MULTI_LAYER_IMAGE'; im.file_format = 'OPEN_EXR_MULTILAYER'; im.color_depth = '32'; im.exr_codec = 'ZIP'
        for o in (cat['head'], *cat['parts']): o.hide_render = not (o.name.startswith('beans') or back and o.name in ('head', 'collar'))
        for a in ('idle', *POSES, *CLIMBS):
            if a.startswith('climbback') != back: continue
            s.climb = dict(usual, **REACH) if a in ('climb', 'climbhold') else usual
            for i in range({**POSES, **CLIMBS}.get(a, 1)):
                M = anim.apply(cat, rig, poses.pose(s, a, i)); at_ = lambda b, x: np.array(studio.project(rig.point(M, b, x))) / 3; h = s.head_at; mid, up, hat = at_('head', h), at_('head', h + np.array([0, 0, 1.])), at_('head', h + np.array([s.hat[0], 0, s.hat[1]])); neck = at_('neck', s.ring[0] * .72 + s.ring.mean(0) * .28)
                at[f'{a}-{i:02d}'] = dict(mid=mid.tolist(), spot=[round(float(v), 1) for v in (*hat, math.degrees(math.atan2(up[0] - mid[0], mid[1] - up[1])), *neck)]); out = f'{folder}/{a}-{i:02d}.exr'
                if not os.path.exists(out): sc.render.filepath = out; bpy.ops.render.render(write_still=True)
    return at

def lines(f):
    """No line thicker than a pixel: where one runs along the outline (a paw that shows behind another), the inner one gets the colour beside it."""
    from scipy import ndimage
    f = f.copy(); on = f >= 0; edge = on & ~ndimage.binary_erosion(on, ndimage.generate_binary_structure(2, 1)); f[edge] = N['#']
    for y, x in zip(*np.nonzero((f == N['#']) & ~edge)):
        if any(all(0 <= v < 80 and 0 <= u < 96 and f[v, u] == N['#'] for v, u in ((y, x + dx), (y + dy, x), (y + dy, x + dx))) for dy in (-1, 1) for dx in (-1, 1)):
            f[y, x] = N['v'] if np.isin(f[y - 1:y + 2, x - 1:x + 2], [N['w'], N['v']]).any() else N[':']
    return f

def body(path, far=.30, line=.30):
    """96x80 numbers of the body alone: stripes and white from the colour groups, far legs in shade, a line where one part stands in front of another."""
    import OpenEXR
    C = {}
    for p in OpenEXR.File(path, separate_channels=True).parts:
        for k, c in p.channels.items(): C[k.replace('ViewLayer.', '')] = np.asarray(c.pixels, float)
    A = C['Combined.A']; m = A > .5; g = lambda n, k: C[f'{n}.{k}'] / np.maximum(A, 1e-3); mean = lambda x: x.reshape(80, Q, 96, Q).mean((1, 3))
    second, white, pad, band, ear = (mean((x > .5) & m) for x in (g('g1', 'R'), g('g1', 'G'), g('g2', 'G'), g('g2', 'B'), g('g1', 'B'))); cov = mean(m * 1.); on = cov >= .5; f = np.full((80, 96), -1)
    f[on] = N['b']; f[on & (white > .5 * cov)] = N['w']; f[on & (second > .42 * cov)] = N['S']; f[on & (pad > .5 * cov)] = N['v']; f[on & (ear > .5 * cov)] = N['I']; red = on & (band > .34 * cov); f[red] = N['C']
    z = np.where(on, mean(np.where(m, C['Depth.Z'], 0)) / np.maximum(cov, 1e-3), 1e3); back = on & (z - np.median(z[on]) > far)
    light = mean(np.where(m, C['Combined.G'], 0)) / np.maximum(cov, 1e-3); fur = on & (f == N['b']); dim = fur & (light < np.percentile(light[fur], 9))
    f[(back | dim) & (f == N['b'])] = N[':']; f[back & (f == N['w'])] = N['v']; step = np.zeros_like(on)
    for dy, dx in ((0, 1), (1, 0), (0, -1), (-1, 0)): q = np.roll(z, (dy, dx), (0, 1)); step |= on & (q < 1e2) & (z - q > line)
    f[step & ~red] = N['#']; return f

def sheet(P, L, out, spots):
    """One picture, a pose per row; where hats and scarves go is written into it."""
    info = PngImagePlugin.PngInfo(); info.add_text('spots', json.dumps({a: spots[a] for a in P}))
    n = max(P.values()); lut = np.array([(*c, 255) for _, c in pb.PAL] + [(0, 0, 0, 0)], np.uint8)
    Image.fromarray(lut[np.concatenate([np.concatenate(L[a] + [np.full((80, 96), -1)] * (n - k), 1) for a, k in P.items()])]).save(out, optimize=True, pnginfo=info); print(out, P)

def main():
    folder, own, climb = sys.argv[1:4]; at = render(folder); x0, y0 = at['idle-00']['mid']; L, spots = {}, {}
    for a, n in {**POSES, **CLIMBS}.items():
        L[a], spots[a] = [], []
        for i in range(n):
            f = body(f'{folder}/{a}-{i:02d}.exr', line=.8 if a.startswith('climbback') else .30); f = lines(f) if a in CLIMBS else f; x, y = at[f'{a}-{i:02d}']['mid']; d = round(x - x0) - 1, round(y - y0); spot = at[f'{a}-{i:02d}']['spot'] if a.startswith('climbback') else [61 + d[0], 21 + d[1], -7, 58 + d[0], 44 + d[1]]
            eyes = dict(happy=True) if a == 'knead' or a == 'stretch' and 1 <= i <= 11 else dict(shut=True) if (a, i) in (('held', 7), ('climbhold', 3)) else {}
            if (a, i) == ('climbbackup', 3): f = np.roll(f, 2, 0); spot[1] += 2          # sits right on the edge
            if a.startswith('climbback'): spot = [*spot[:3], *np.argwhere(f == N['C']).mean(0)[::-1].round(1).tolist()]          # a scarf goes where the collar is
            spots[a].append(spot)
            L[a].append(pb.tidy(f if a.startswith('climbback') else pb.put(f, d, bare=a in CLIMBS, **eyes)[0]))
    sheet(POSES, L, own, spots); sheet(CLIMBS, L, climb, spots)

if __name__ == '__main__': main()
