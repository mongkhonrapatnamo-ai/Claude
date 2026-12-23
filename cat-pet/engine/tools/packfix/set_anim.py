"""Replaces one animation of a sprite pack with a strip of new frames, or adds it (add=true, e.g. a climbing pose). Everything else in
the pack stays byte for byte the same.
Usage (from cat-pet/engine):
  python3 -I tools/packfix/set_anim.py <in.auracat> <out.auracat> <anim> <strip.png> [fps=12] [stride=15.4] [loop=true]
      [durations=600,600,160] [wall=62] [ledge=48] [add=true]
wall and ledge: where the wall and the edge are in a climbing pose, in cell pixels.
strip.png: the frames side by side, each one cell of the pack (96x80 for pixel art). Works on any pack, with climbing poses too.
Head points and per-frame offsets or times of the old frames are dropped: they belong to the old drawing."""
import io, json, sys, zipfile
from PIL import Image

src, dst, anim, strip = sys.argv[1:5]
opt = dict(a.split('=', 1) for a in sys.argv[5:])
bad = set(opt) - {'fps', 'stride', 'loop', 'durations', 'wall', 'ledge', 'add'}
if bad: sys.exit(f'unknown option: {", ".join(sorted(bad))}')

with zipfile.ZipFile(src) as z:
    entries = [(i.filename, z.read(i.filename)) for i in z.infolist()]
files = dict(entries)
pack = json.loads(files['pack.json'])
if anim not in pack['animations'] and opt.get('add') != 'true': sys.exit(f'the pack has no {anim} (add=true adds it)')
cw, ch = pack['cell']['w'], pack['cell']['h']
im = Image.open(strip).convert('RGBA')
if im.height != ch or im.width % cw: sys.exit(f'{strip} is {im.width}x{im.height}: it must be {ch} high and a multiple of {cw} wide')
old = pack['animations'].get(anim) or {'sheet': f'{anim}.png', 'frames': 0}
others = [a for n, a in pack['animations'].items() if n != anim and a['sheet'] == old['sheet']]
name = old['sheet'] if not others else f'{anim}-new.png'

buf = io.BytesIO(); im.save(buf, 'PNG', optimize=True)
new = {'sheet': name, 'frames': im.width // cw, 'loop': opt.get('loop', str(old.get('loop', True))).lower() == 'true',
       'fps': float(opt['fps']) if 'fps' in opt else old.get('fps', 12)}
if 'durations' in opt:
    new['durations'] = [int(d) for d in opt['durations'].split(',')]; del new['fps']
    if len(new['durations']) != new['frames']: sys.exit(f"{new['frames']} frames, but {len(new['durations'])} durations")
for k in ('wall', 'ledge'):
    if k in opt or k in old: new[k] = float(opt.get(k, old.get(k)))
if 'stride' in opt or 'stride' in old: new['stride'] = float(opt.get('stride', old.get('stride')))
pack['animations'][anim] = new
files[name] = buf.getvalue()
files['pack.json'] = json.dumps(pack, ensure_ascii=False, indent=2).encode('utf-8')
order = [n for n, _ in entries] + ([name] if name not in dict(entries) else [])
data = io.BytesIO()
with zipfile.ZipFile(data, 'w', zipfile.ZIP_DEFLATED) as z:
    for n in order: z.writestr(n, files[n])
open(dst, 'wb').write(data.getvalue())
print(f"{anim}: {old['frames']} -> {new['frames']} frames, stride {new.get('stride')} -> {dst}")
