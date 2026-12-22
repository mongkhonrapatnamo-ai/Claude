"""Tells a sprite pack where the head and neck are in one animation, so hats and scarves sit right in poses the engine cannot read.
Usage (from cat-pet/engine):
  python3 -I tools/packfix/set_points.py <in.auracat> <out.auracat> <anim> <x,y,angle,neckx,necky> [<next frame> ...]
x,y = the spot between the ears, neckx,necky = the middle of the collar, in cell pixels; angle = the head's turn in degrees, clockwise.
One point for every frame, or a single one for all of them. Check with: CatPet.Snapshots -- --outfits <dir> <out.auracat>"""
import io, json, sys, zipfile

src, dst, anim = sys.argv[1:4]
pts = [[float(v) for v in a.split(',')] for a in sys.argv[4:]]
if not pts or any(len(p) != 5 for p in pts): sys.exit('each frame needs five numbers: x,y,angle,neckx,necky')
with zipfile.ZipFile(src) as z:
    entries = [(i.filename, z.read(i.filename)) for i in z.infolist()]
files = dict(entries)
pack = json.loads(files['pack.json'])
if anim not in pack['animations']: sys.exit(f'the pack has no {anim}')
a = pack['animations'][anim]
if len(pts) not in (1, a['frames']): sys.exit(f"{anim} has {a['frames']} frames, not {len(pts)}")
a['points'] = [{'head': p[:3], 'neck': p[3:]} for p in pts]
files['pack.json'] = json.dumps(pack, ensure_ascii=False, indent=2).encode('utf-8')
data = io.BytesIO()
with zipfile.ZipFile(data, 'w', zipfile.ZIP_DEFLATED) as z:
    for n, _ in entries: z.writestr(n, files[n])
open(dst, 'wb').write(data.getvalue())
print(f'{anim}: {len(pts)} points -> {dst}')
