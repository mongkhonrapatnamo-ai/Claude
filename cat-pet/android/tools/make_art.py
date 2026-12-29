"""Makes the app's pictures from the design folder: the launcher icon's layers, the logo, and a small picture of each cat model.
Needs Pillow. From cat-pet/engine, first draw the cats, then run this from cat-pet/android (without the folder it leaves the models' pictures alone):
  dotnet run --project tools/CatPet.Snapshots -c Release -- --thumbs <folder> ../../design/cat/packs/{saimai-smooth,bualoy-smooth,kalamae-smooth,bualoy-3d,moji-ai,bualoy-pixel}.auracat
  python3 -I tools/make_art.py <folder>
The room of the Christmas theme comes from the Christmas clip's own scene:
  python3 -I ../engine/tools/reel/make_wallpaper.py Resources/drawable-nodpi/room_night.png 240 156 1 24"""
import io, json, math, os, sys, zipfile
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT, DESIGN = os.path.join(HERE, '..', 'Resources'), os.path.join(HERE, '..', '..', '..', 'design')
INK = (59, 38, 30)
def path(*p):
    f = os.path.join(OUT, *p); os.makedirs(os.path.dirname(f), exist_ok=True); return f

# The icon is drawn on 32x32 squares. An adaptive icon is a 108 dp square of which the middle 72 are seen, cut to any shape: the cat goes
# in without its background, and the window it leans on runs on to the bottom.
src = Image.open(os.path.join(DESIGN, 'brand', 'mewander-icon-1024.png')).convert('RGBA'); n = 32; k = src.width // n
cell = {(x, y): src.getpixel((x * k + k // 2, y * k + k // 2)) for x in range(n) for y in range(n)}
def teal(c): return c[3] < 128 or (c[1] > c[0] + 25 and c[2] > c[0] + 25)
Q, S = 8, 432; o = (S - n * Q) // 2
cat, line = Image.new('RGBA', (S, S)), Image.new('RGBA', (S, S))
for (x, y), c in cell.items():
    if teal(c): continue
    box = [o + x * Q, o + y * Q, o + (x + 1) * Q, o + (y + 1) * Q]
    if y == n - 1 or (y > 24 and 3 <= x <= 28): box[3] = S
    cat.paste(c[:3] + (255,), box)
    if sum(abs(a - b) for a, b in zip(c[:3], INK)) < 90: line.paste((0, 0, 0, 255), box)
cat.save(path('drawable-nodpi', 'ic_launcher_cat.png'), optimize=True); line.save(path('drawable-nodpi', 'ic_launcher_line.png'), optimize=True)
Image.open(os.path.join(DESIGN, 'brand', 'mewander-icon-256.png')).save(path('drawable-nodpi', 'logo.png'), optimize=True)

for pack, name in () if len(sys.argv) < 2 else (('saimai-smooth', 'saimai'), ('bualoy-smooth', 'bualoy'), ('kalamae-smooth', 'kalamae'), ('bualoy-3d', 'furry'), ('moji-ai', 'pixel'), ('bualoy-pixel', 'bualoy_pixel')):
    im = Image.open(os.path.join(sys.argv[1], pack + '.png')).convert('RGBA'); im = im.crop(im.getbbox()); w, h = 228, 192
    f = min(w / im.width, h / im.height)
    pixel = name.endswith('pixel')
    if pixel: f = max(1, int(f))
    im = im.resize((round(im.width * f), round(im.height * f)), Image.NEAREST if pixel else Image.LANCZOS)
    to = Image.new('RGBA', (w, h)); to.paste(im, ((w - im.width) // 2, h - im.height)); to.save(path('drawable-nodpi', f'model_{name}.png'), optimize=True)

# The cat at the battery: Saimai, turned round so that it looks into the screen and its tail comes out on the right. One row of pictures for each way
# it sits there, all cut from the pack's own cells in the same way (engine: BatteryArt has the same numbers, and a test compares them).
with zipfile.ZipFile(os.path.join(DESIGN, 'cat', '3d', 'with-climbing', 'saimai-smooth.auracat')) as z:
    pack = json.loads(z.read('pack.json')); w, h = pack['cell']['w'], pack['cell']['h']
    rows = {n: Image.open(io.BytesIO(z.read(pack['animations'][n]['sheet']))).convert('RGBA') for n in ('sit', 'pet', 'yawn', 'sleep', 'knead', 'climbbackhold', 'climbback')}
def cell(name, i): n = rows[name].width // w; return rows[name].crop((i % n * w, i // n * h, i % n * w + w, i // n * h + h))
def head(name, i): return pack['animations'][name]['points'][i]['head']
def with_eyes(name, i, of, k):
    """A picture with the eyes of another one, so that nothing but the eyes changes between the two. The pack tells where each head is and how it is turned."""
    (x0, y0, t0), (x1, y1, t1) = head(of, k), head(name, i); t = math.radians(t1 - t0); c, s = math.cos(t), math.sin(t)
    eyes = cell(of, k).transform((w, h), Image.Transform.AFFINE, (c, s, x0 - c * x1 - s * y1, -s, c, y0 + s * x1 - c * y1), Image.Resampling.BICUBIC)
    here = Image.new('L', (w, h)); ImageDraw.Draw(here).ellipse((x1 - 14, y1 + 20, x1 + 42, y1 + 52), fill=255)
    return Image.composite(eyes, cell(name, i), here.filter(ImageFilter.GaussianBlur(2.2)))
def row(name, box, pictures):
    x0, y0, x1, y1 = box; to = Image.new('RGBA', (len(pictures) * (x1 - x0), y1 - y0))
    for i, im in enumerate(pictures):
        im = im.transpose(Image.Transpose.FLIP_LEFT_RIGHT); b = im.getbbox()
        assert x0 < b[0] and y0 < b[1] and b[2] < x1 and b[3] < y1, (name, i, b)
        to.paste(im.crop(box), (i * (x1 - x0), 0))
    to.save(path('drawable-nodpi', f'battery_{name}.png'), optimize=True)
SITTING = (85, 29, 216, 192)
row('awake', SITTING, [cell('sit', i) for i in range(14)] + [with_eyes('sit', 0, 'sit', 9)])
row('happy', SITTING, [cell('pet', i) for i in range(10)] + [with_eyes('pet', 0, 'sit', 0)])
row('tired', SITTING, [cell('yawn', 1), with_eyes('yawn', 1, 'sit', 9)] + [cell('yawn', i) for i in (3, 4, 5, 8, 9)])
row('asleep', (55, 95, 212, 192), [cell('sleep', 0)])
row('kneading', (63, 54, 221, 189), [cell('knead', i) for i in range(12)])
row('hanging', (86, 30, 203, 229), [cell('climbbackhold', i) for i in range(4)] + [cell('climbback', i) for i in range(8)])
