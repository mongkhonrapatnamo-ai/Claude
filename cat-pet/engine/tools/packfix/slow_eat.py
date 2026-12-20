"""Makes the AI cat eat slowly: head down to eat, lift a little to chew, now and then look up.
The four AI eating frames alternate head down and head up at 8 fps, which looks frantic, and frame 1 has a flat tail
while the others curl it. This keeps the drawings, gives frame 1 the curled tail of frame 3, and plays them in a slow
order with a time per frame. Everything else in the pack stays byte for byte the same.
Usage: python3 -I tools/packfix/slow_eat.py <pack.auracat>   (writes the pack in place; run it once on the original)"""
import io, json, sys, zipfile
from PIL import Image

path = sys.argv[1]
with zipfile.ZipFile(path) as z:
    entries = [(i, z.read(i.filename)) for i in z.infolist()]
files = {i.filename: data for i, data in entries}
pack = json.loads(files['pack.json'])
eat = pack['animations']['eat']
if 'durations' in eat:
    sys.exit('eat already has durations: this pack was fixed before')
cw, ch = pack['cell']['w'], pack['cell']['h']
sheet = Image.open(io.BytesIO(files[eat['sheet']])).convert('RGBA')
src = [sheet.crop((k * cw, 0, (k + 1) * cw, ch)) for k in range(eat['frames'])]

# Frame 1 (head down) with the curled tail of frame 3, cut where their backs meet.
down = src[1].copy()
down.paste((0, 0, 0, 0), (0, 0, 33, ch))
down.alpha_composite(src[3].crop((0, 0, 33, ch)), (0, 0))
chew, look = src[3], src[0]

# Bite, chew, bite, chew, a longer bite, chew, look up, back down: about 4.5 s a loop.
order = [(down, 650), (chew, 380), (down, 600), (chew, 380), (down, 750), (chew, 450), (look, 900), (chew, 400)]
out = Image.new('RGBA', (cw * len(order), ch))
for n, (im, _) in enumerate(order):
    out.paste(im, (n * cw, 0))
buf = io.BytesIO()
out.save(buf, 'PNG', optimize=True)
files[eat['sheet']] = buf.getvalue()
pack['animations']['eat'] = {'sheet': eat['sheet'], 'frames': len(order), 'loop': True, 'durations': [ms for _, ms in order]}
files['pack.json'] = json.dumps(pack, ensure_ascii=False, indent=2).encode('utf-8')

with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as z:
    for i, _ in entries:
        z.writestr(i.filename, files[i.filename])
print(f'eat: {len(order)} frames, {sum(ms for _, ms in order) / 1000:.2f} s a loop -> {path}')
