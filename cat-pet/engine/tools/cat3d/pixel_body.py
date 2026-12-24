"""Pixel frames straight from the 3D cat, for poses nobody has drawn: the body is rendered without its head, read as pixels in the cat's own
colours, and gets the hand-drawn head of pixel_bualoy.py. Writes one row of 96x80 frames per pose.
usage: python3 pixel_body.py <folder for the renders> <out.png>          then: python3 pixel_bualoy.py <pack> ... own=<out.png>"""
import inspect, os, sys
import numpy as np
from PIL import Image
import pixel_bualoy as pb

POSES = {'stretch': 14, 'knead': 12, 'held': 10}; Q = 6          # frames of each, and picture pixels per art pixel
N = pb.NUM

def bold(s):
    """The tabby stripes as they are drawn in pixel art: fewer and thicker."""
    import coat
    return [np.column_stack([L[:, :3], L[:, 3] * 1.45]) for i, L in enumerate(coat.thin(s)) if not (i < 24 and i % 12 in (5, 6, 7))]

def render(folder):
    import bpy, anim, cats, coat, model, poses, studio
    s = cats.bualoy_smooth(); coat.thin = coat.tabby_body; coat.tabby_body = bold; cat = model.build(s, tex=2048); rig = anim.rig_of(cat)
    studio.setup(96 * Q, 80 * Q, 12, denoise=False, style=s.style); studio.game_camera(); sc = bpy.context.scene; bpy.context.view_layer.use_pass_z = True; os.makedirs(folder, exist_ok=True)
    for o in (cat['head'], *cat['parts']):
        if not o.name.startswith('beans'): o.hide_render = True
    im = sc.render.image_settings; im.media_type = 'MULTI_LAYER_IMAGE'; im.file_format = 'OPEN_EXR_MULTILAYER'; im.color_depth = '32'; im.exr_codec = 'ZIP'; at = {}
    for a in ('idle', *POSES):
        for i in range(POSES.get(a, 1)):
            M = anim.apply(cat, rig, poses.pose(s, a, i)); p = np.array(studio.project(rig.point(M, 'head', s.head_at))) / 3; at[f'{a}-{i:02d}'] = p.round(2).tolist(); out = f'{folder}/{a}-{i:02d}.exr'
            if not os.path.exists(out): sc.render.filepath = out; bpy.ops.render.render(write_still=True)
    return at

def body(path, far=.30, line=.30):
    """96x80 numbers of the body alone: stripes and white from the colour groups, far legs in shade, a line where one part stands in front of another."""
    import OpenEXR
    C = {}
    for p in OpenEXR.File(path, separate_channels=True).parts:
        for k, c in p.channels.items(): C[k.replace('ViewLayer.', '')] = np.asarray(c.pixels, float)
    A = C['Combined.A']; m = A > .5; g = lambda n, k: C[f'{n}.{k}'] / np.maximum(A, 1e-3); mean = lambda x: x.reshape(80, Q, 96, Q).mean((1, 3))
    second, white, pad = (mean((x > .5) & m) for x in (g('g1', 'R'), g('g1', 'G'), g('g2', 'G'))); cov = mean(m * 1.); on = cov >= .5; f = np.full((80, 96), -1)
    f[on] = N['b']; f[on & (white > .5 * cov)] = N['w']; f[on & (second > .42 * cov)] = N['S']; f[on & (pad > .5 * cov)] = N['v']
    z = np.where(on, mean(np.where(m, C['Depth.Z'], 0)) / np.maximum(cov, 1e-3), 1e3); back = on & (z - np.median(z[on]) > far)
    light = mean(np.where(m, C['Combined.G'], 0)) / np.maximum(cov, 1e-3); fur = on & (f == N['b']); dim = fur & (light < np.percentile(light[fur], 9))
    f[(back | dim) & (f == N['b'])] = N[':']; f[back & (f == N['w'])] = N['v']; step = np.zeros_like(on)
    for dy, dx in ((0, 1), (1, 0), (0, -1), (-1, 0)): q = np.roll(z, (dy, dx), (0, 1)); step |= on & (q < 1e2) & (z - q > line)
    f[step] = N['#']; return f

def main():
    folder, out = sys.argv[1:3]; at = render(folder); x0, y0 = at['idle-00']; rows = []
    for a, n in POSES.items():
        L = []
        for i in range(n):
            x, y = at[f'{a}-{i:02d}']; d = round(x - x0) - 1, round(y - y0)
            eyes = dict(happy=True) if a == 'knead' or a == 'stretch' and 1 <= i <= 11 else dict(shut=True) if (a, i) == ('held', 7) else {}
            L.append(pb.tidy(pb.put(body(f'{folder}/{a}-{i:02d}.exr'), d, **eyes)[0]))
        rows.append(np.concatenate(L + [np.full((80, 96), -1)] * (max(POSES.values()) - n), 1))
    lut = np.array([(*c, 255) for _, c in pb.PAL] + [(0, 0, 0, 0)], np.uint8); Image.fromarray(lut[np.concatenate(rows)]).save(out, optimize=True); print(out, POSES)

if __name__ == '__main__': main()
