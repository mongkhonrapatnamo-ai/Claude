"""Writes the designs that come with the app: python3 scenes/make_samples.py shell/src/main/assets/samples"""
import json, math, os, random, sys

out = sys.argv[1]
INK, SOFT, SEA, DEEP, CORAL, FOAM, SKY = "#10151C", "#58626F", "#0068B0", "#063E6D", "#FF7657", "#EEF6FB", "#9BD3EE"
LIN, SMOOTH, HOLD = 0, 1, 2


class Page:
    def __init__(self, id, name, kind, w, h, bg, dur=8000, loop="loop"):
        self.id, self.n = id, 0
        self.d = dict(v=1, name=name, kind=kind, w=w, h=h, dur=dur, loop=loop, bg=bg, layers=[])

    def add(self, type, name, x, y, w, h, keys=None, **more):
        self.n += 1
        self.d["layers"].append(dict(id=self.n, name=name, type=type, x=x, y=y, w=w, h=h, **more, **({"keys": keys} if keys else {})))

    def shape(self, shape, name, x, y, w, h, fill, keys=None, **more): self.add("shape", name, x, y, w, h, keys, shape=shape, fill=fill, **more)

    def text(self, name, text, x, y, size, fill, weight=600, w=None, **more):
        self.add("text", name, x, y, w or size * 0.62 * len(text), size * 1.55, text=text, size=size, fill=fill, weight=weight, **more)

    def save(self):
        p = os.path.join(out, self.id); os.makedirs(p, exist_ok=True)
        json.dump(self.d, open(os.path.join(p, "project.json"), "w"), ensure_ascii=False, separators=(",", ":"))


def there_and_back(a, b, dur, shift=0.0):
    """A slow swing that joins up at the end of the loop."""
    return [[int(dur * i / 8), round(a + (b - a) * (0.5 - 0.5 * math.cos(2 * math.pi * (i / 8 + shift))), 2), LIN] for i in range(9)]


def wave(w, y, high, long, n=64, x0=10):
    p = []
    for i in range(n): x = w * i / (n - 1); p += [round(x0 + x, 1), round(y + math.sin(x / long * 2 * math.pi) * high, 1)]
    return p


rnd = random.Random(5)

# --- the sea: a paper shark swims, bubbles rise -------------------------------------------------
g = Page("sea", "Sea", "paper", 1080, 2340, ["#E9F7FD", "#3F9FCE"], 8000)
g.shape("oval", "Light", 540, 180, 1500, 900, "#66FFFFFF", {"o": there_and_back(0.6, 1, 8000)})
g.shape("oval", "Light 2", 820, 60, 900, 560, "#73FFFFFF")
for i in range(9):
    s = rnd.choice([26, 34, 46, 62]); x = 90 + i * 112 + rnd.randint(-30, 30); start = rnd.randint(1500, 6500); y = 2340 * (1 - start / 8000)
    g.shape("oval", f"Bubble {i + 1}", x, y, s, s, "#40FFFFFF", {"y": [[0, y, LIN], [8000 - start, 2420 - 2500, HOLD], [8001 - start, 2420, LIN], [8000, y, LIN]], "x": there_and_back(x - 14, x + 14, 8000, i / 9)}, line="#CCFFFFFF", lw=3)
g.add("model", "Shark", 540, 1230, 1080, 1080, {"y": there_and_back(1200, 1262, 8000), "yaw": there_and_back(-46, -22, 8000, 0.2)}, model=dict(src="shark.glb", clip=0, speed=1, yaw=-35, pitch=10, dist=0.95, fov=30, lyaw=-30, lpitch=58, lpower=1.05, amb=1.05))
g.shape("oval", "Sand", 300, 2420, 1500, 420, "#F6E7C8")
g.shape("oval", "Sand 2", 960, 2450, 1200, 380, "#EFDCB6")
g.save()

# --- calm: a coral sun over three slow hills of water ---------------------------------------------
g = Page("calm", "Calm", "paper", 1080, 2340, ["#FFFFFF", "#F0F8FC"], 12000)
g.shape("oval", "Sun", 770, 1240, 300, 300, CORAL, {"y": there_and_back(1262, 1216, 12000)})
g.shape("oval", "Far water", 260, 2060, 1900, 1100, "#CBE9F6", {"x": there_and_back(220, 300, 12000)})
g.shape("oval", "Middle water", 900, 2200, 1900, 1080, "#7FC6E6", {"x": there_and_back(950, 850, 12000, 0.15)})
g.shape("oval", "Near water", 380, 2420, 2100, 1080, SEA, {"x": there_and_back(330, 430, 12000, 0.3)})
g.save()

# --- night: a thin moon and stars that blink in turn ----------------------------------------------
g = Page("night", "Night", "paper", 1080, 2340, ["#052C4F", "#0E5E96"], 9000)
g.shape("oval", "Moon", 760, 620, 330, 330, "#FFF3D6")
g.shape("oval", "Shade", 690, 585, 300, 300, "#073A64")
for i in range(16):
    x, y, s = rnd.randint(70, 1010), rnd.randint(260, 1500), rnd.choice([20, 26, 34, 48])
    if abs(x - 740) < 260 and abs(y - 610) < 260: y += 560
    g.shape("star", f"Star {i + 1}", x, y, s, s, "#FFFFFF", {"o": there_and_back(0.25, 1, 9000, i * 0.37 % 1), "r": there_and_back(-14, 14, 9000, i * 0.21 % 1)})
g.shape("oval", "Hill", 220, 2360, 1500, 760, "#04233F"); g.shape("oval", "Hill 2", 960, 2420, 1300, 700, "#031B31")
g.save()

# --- widgets --------------------------------------------------------------------------------------
g = Page("clock", "White clock", "widget", 1010, 550, ["#00000000"])
g.shape("rect", "Card", 505, 275, 990, 530, "#FFFFFF", round=90)
g.shape("oval", "Sun", 842, 168, 92, 92, CORAL)
g.add("text", "Time", 400, 232, 700, 310, text="17:36", live="HH:mm", size=226, weight=600, fill=INK)
g.add("text", "Day", 400, 392, 700, 90, text="Tue 29 Dec", live="EEE d MMM", size=54, weight=500, fill=SOFT)
g.add("draw", "Wave", 505, 487, 900, 60, strokes=[dict(c=SEA, w=11, p=wave(880, 30, 13, 146.7, 80))])
g.save()

g = Page("coral", "Coral", "icon", 250, 275, ["#00000000"])
g.shape("rect", "Tile", 125, 137.5, 196, 196, CORAL, round=58)
g.shape("oval", "Sun", 125, 112, 56, 56, "#FFFFFF")
g.add("draw", "Water", 125, 176, 150, 60, strokes=[dict(c="#FFFFFF", w=11, p=wave(130, 20, 7, 62, 40)), dict(c="#B3FFFFFF", w=11, p=[round(v + (0 if i % 2 == 0 else 24), 1) for i, v in enumerate(wave(130, 20, 7, 62, 40))])])
g.save()

g = Page("deep", "Deep", "icon", 250, 275, ["#00000000"])
g.shape("rect", "Tile", 125, 137.5, 196, 196, "#FFFFFF", round=58)
g.shape("star", "Star", 125, 134, 118, 118, SEA)
g.save()

g = Page("sway", "Little sea", "widget", 500, 550, ["#00000000"], 6000)
g.shape("rect", "Card", 250, 275, 490, 540, "#EAF6FC", round=90)
g.shape("oval", "Sun", 330, 180, 120, 120, CORAL, {"y": there_and_back(196, 160, 6000)})
g.add("draw", "Far wave", 250, 330, 560, 80, {"x": there_and_back(238, 262, 6000, 0.25)}, strokes=[dict(c=SKY, w=20, p=[round(v, 1) for v in wave(420, 40, 15, 140, 70, 70)])])
g.shape("star", "Star", 150, 260, 86, 86, "#FFD24A", {"r": there_and_back(-16, 16, 6000), "y": there_and_back(286, 262, 6000, 0.1)})
g.add("draw", "Near wave", 250, 420, 560, 80, {"x": there_and_back(262, 236, 6000)}, strokes=[dict(c=SEA, w=20, p=[round(v, 1) for v in wave(420, 40, 15, 140, 70, 70)])])
g.save()

g = Page("swim", "Paper shark", "widget", 500, 550, ["#00000000"], 4000)
g.shape("rect", "Card", 250, 275, 490, 540, "#FFFFFF", round=90)
g.shape("oval", "Water", 250, 285, 380, 380, "#E3F4FB")
g.add("model", "Shark", 250, 285, 470, 470, model=dict(src="shark.glb", clip=0, speed=1, yaw=-38, pitch=14, dist=0.92, fov=30, lyaw=-30, lpitch=55, lpower=1.05, amb=1.05))
g.save()
print(sorted(os.listdir(out)))
