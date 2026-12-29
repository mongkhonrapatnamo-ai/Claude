"""Makes the app's pictures from the design folder: the launcher icon's layers, the logo, and a small picture of each cat model.
Needs Pillow. From cat-pet/engine, first draw the cats, then run this from cat-pet/android (without the folder it leaves the models' pictures alone):
  dotnet run --project tools/CatPet.Snapshots -c Release -- --thumbs <folder> ../../design/cat/packs/{saimai-smooth,bualoy-smooth,kalamae-smooth,bualoy-3d,moji-ai,bualoy-pixel}.auracat
  python3 -I tools/make_art.py <folder>
The room of the Christmas theme comes from the Christmas clip's own scene:
  python3 -I ../engine/tools/reel/make_wallpaper.py Resources/drawable-nodpi/room_night.png 240 156 1 24"""
import io, json, os, sys, zipfile
from PIL import Image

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

# The cat at the battery: Saimai's first sitting picture, turned round so that it looks into the screen and its tail comes out on the right.
with zipfile.ZipFile(os.path.join(DESIGN, 'cat', '3d', 'with-climbing', 'saimai-smooth.auracat')) as z:
    c = json.loads(z.read('pack.json'))['cell']; im = Image.open(io.BytesIO(z.read('sit.png'))).convert('RGBA').crop((0, 0, c['w'], c['h']))
im.crop(im.getbbox()).transpose(Image.Transpose.FLIP_LEFT_RIGHT).save(path('drawable-nodpi', 'battery_cat.png'), optimize=True)
