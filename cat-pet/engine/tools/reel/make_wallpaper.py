"""The winter night of the Christmas clip as a picture of any size: wallpapers, and the room of the phone app.

Usage: python3 -I make_wallpaper.py <out.png> <columns> <rows> <pixels per block> [rows below the ground line = 24]
The scene is drawn in blocks, like the cats. The ground line is where a task bar or the bottom of the screen hides the rest.
"""
import math, sys
import numpy as np
from PIL import Image

BAYER = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16 - .5
def clamp(x): return min(1., max(0., x))


def scene(w, h, below=24, seed=12):
    line = h - below                                         # the clip has its ground line at row 240; what is on the ground keeps that size
    rng = np.random.default_rng(seed)
    g = np.zeros((h, w, 3), float)
    dith = BAYER[np.arange(h)[:, None] % 4, np.arange(w)[None] % 4]
    ys, xs = np.mgrid[0:h, 0:w].astype(float)
    up = line / 240
    # the sky: flat bands with a dithered edge, like old pixel art
    top, mid, low = np.array([13, 19, 44.]), np.array([28, 44, 86.]), np.array([64, 92, 140.])
    k = np.round(np.clip((ys + dith * 9 * up) / (215 * up), 0, 1) * 12) / 12
    k = k[..., None]
    g[:] = np.where(k < .6, top + (mid - top) * (k / .6), mid + (low - mid) * ((k - .6) / .4))
    # northern lights
    for band, (cy, amp, col, st) in enumerate([(70, 15, (52, 200, 158), .36), (96, 20, (88, 120, 214), .26), (56, 10, (164, 96, 204), .2)]):
        wide = 27 * max(1, (w / 180) ** .55)
        c = (cy + amp * np.sin(xs / wide + band * 1.7) + 5 * np.sin(xs / wide * 3 + band)) * up
        d = np.where(ys < c, (c - ys) / (44 * up), (ys - c) / (7 * up))
        a = st * np.clip(1 - d, 0, None) ** 1.6 * (.75 + .25 * np.sin(xs / 3.1 + band * 2))
        a = np.clip(np.round((a + dith * .05) * 16) / 16, 0, 1)[..., None] * (np.abs(ys - c) < 60 * up)[..., None]
        g[:] = g * (1 - a) + np.array(col, float) * a
    for _ in range(int(90 * w * line / 43200)):
        x, y = rng.integers(0, w), rng.integers(2, int(150 * up))
        g[y, x] = np.minimum(255, g[y, x] + rng.choice([60, 100, 170]))
    mx, my, r = w - 24 * max(1, w / 260), 34 * up, 9.5 * max(1, up ** .5)
    g[(np.hypot(xs - mx, ys - my) < r) & (np.hypot(xs - mx - r * .42, ys - my + r * .32) > r * .82)] = (250, 244, 214)

    def hill(base, amp, f, ph, col, rim):
        for x in range(w):
            y = line - 240 + int(base - amp * math.sin(x / f + ph) - amp * .4 * math.sin(x / (f * .37) + ph * 2))
            g[max(0, y):, x] = col
            g[max(0, y):max(0, y + 2), x] = rim
    def pine(cx, base, tall, col, snow):
        base += line - 240
        for r in range(tall):
            half = (r % max(4, tall // 4)) * .42 + r * .24
            y = base - tall + r
            if not 0 <= y < h: continue
            for x in range(max(0, int(round(cx - half))), min(w - 1, int(round(cx + half))) + 1): g[y, x] = col
            if r and r % max(4, tall // 4) == 0:
                for x in range(max(0, int(cx - half)), min(w - 1, int(cx - half * .1)) + 1): g[y, x] = snow
        if 0 <= int(cx) < w: g[base:min(h, base + 4), int(cx)] = (40, 34, 44)
    def cabin(x, y):
        y += line - 240
        g[y:y + 12, x:x + 20] = (52, 42, 58)
        g[y + 2:y + 10, x + 5:x + 10] = (255, 206, 108); g[y + 2:y + 10, x + 13:x + 17] = (255, 190, 92); g[y + 2:y + 10, x + 7] = (52, 42, 58)
        for r in range(8): g[y - 8 + r, x + 4 - r:x + 17 + r] = (214, 228, 250)
        g[y - 12:y - 5, x + 15:x + 18] = (52, 42, 58)

    if w > 260: hill(176, 17, 58, 2.2, (50, 72, 118), (82, 108, 158))                       # far mountains, on wide screens
    hill(196, 11, 31, .6, (66, 92, 142), (108, 138, 190))
    for x in range(4, w, 9): pine(x + rng.integers(-3, 4), 204 + int(rng.integers(-3, 5)), int(rng.integers(15, 27)), (34, 54, 92), (92, 122, 172))
    hill(214, 7, 24, 2.4, (92, 120, 172), (146, 176, 222))
    # near pines in groups at the sides, with open ground between them for the cats
    house = int(w * .6)
    spots, x = [6, 20, 33], 33
    while x < w - 60:
        x += int(rng.integers(60, 120))
        for _ in range(int(rng.integers(2, 5))):
            if x < w - 50: spots.append(x)
            x += int(rng.integers(12, 16))
    for x in spots + [w - 30, w - 17, w - 4]:
        if not house - 14 < x < house + 34: pine(x, 225 + int(rng.integers(-2, 5)), int(rng.integers(28, 46)), (22, 38, 66), (112, 144, 194))
    hill(229, 4, 40, 1.2, (122, 150, 200), (180, 204, 240))
    cabin(house, 212)
    return Image.fromarray(np.clip(g, 0, 255).astype(np.uint8))


if __name__ == '__main__':
    out, w, h, s = sys.argv[1], *map(int, sys.argv[2:5])
    im = scene(w, h, int(sys.argv[5]) if len(sys.argv) > 5 else 24)
    im.resize((w * s, h * s), Image.NEAREST).save(out, optimize=True)
    print(out, w * s, 'x', h * s)
