"""Re-times one animation of a sprite pack: plays its frames in a new order, with a time per frame and an optional
sideways shift per frame (to line a head up across frames). Everything else in the pack stays byte for byte the same.
Usage (from cat-pet/engine):
  python3 -I tools/packfix/retime.py <pack.auracat> <anim> <order> <ms> [dx]
  order: frame numbers of the current animation, e.g. 0,1,2,1   ms: one time per entry, e.g. 240,240,240,240
  dx: optional sideways shift per entry in cell pixels (positive = towards the right of the drawing), e.g. 0,1,1,1
The animation must not have been re-timed before (it refuses one that already has durations)."""
import io, json, sys, zipfile
from PIL import Image

path, anim = sys.argv[1], sys.argv[2]
order = [int(v) for v in sys.argv[3].split(',')]
ms = [int(v) for v in sys.argv[4].split(',')]
dx = [int(v) for v in sys.argv[5].split(',')] if len(sys.argv) > 5 else None
if len(ms) != len(order) or (dx is not None and len(dx) != len(order)):
    sys.exit('order, ms and dx need the same number of entries')
if any(m < 20 or m > 10000 for m in ms):
    sys.exit('each time must be 20-10000 ms')

with zipfile.ZipFile(path) as z:
    entries = [(i, z.read(i.filename)) for i in z.infolist()]
files = {i.filename: data for i, data in entries}
pack = json.loads(files['pack.json'])
a = pack['animations'][anim]
if 'durations' in a:
    sys.exit(f'{anim} already has durations: this pack was re-timed before')
if 'x' in a or 'y' in a or 'offsets' in a:
    sys.exit(f'{anim}: sheets with a start position or offsets are not handled')
cw, ch = pack['cell']['w'], pack['cell']['h']
sheet = Image.open(io.BytesIO(files[a['sheet']])).convert('RGBA')
src = [sheet.crop((k * cw, 0, (k + 1) * cw, ch)) for k in range(a['frames'])]
if any(k < 0 or k >= len(src) for k in order):
    sys.exit(f'{anim} has frames 0-{len(src) - 1}')

out = Image.new('RGBA', (cw * len(order), ch))
for n, k in enumerate(order):
    out.paste(src[k], (n * cw, 0))
buf = io.BytesIO()
out.save(buf, 'PNG', optimize=True)
files[a['sheet']] = buf.getvalue()
new = {'sheet': a['sheet'], 'frames': len(order), 'loop': a.get('loop', True), 'durations': ms}
if 'stride' in a:
    new['stride'] = a['stride']   # per-frame head points no longer match the new order, so they are left out
if dx is not None and any(dx):
    new['offsets'] = [[d, 0] for d in dx]
pack['animations'][anim] = new
files['pack.json'] = json.dumps(pack, ensure_ascii=False, indent=2).encode('utf-8')

with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as z:
    for i, _ in entries:
        z.writestr(i.filename, files[i.filename])
print(f'{anim}: {len(order)} frames, {sum(ms) / 1000:.2f} s a loop -> {path}')
