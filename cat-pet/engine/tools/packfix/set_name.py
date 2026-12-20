"""Changes the name a pack shows in the model list. The pack's id stays the same, so cats that use it keep it.
Usage (from cat-pet/engine):  python3 -I tools/packfix/set_name.py <pack.auracat> "<new name>"
Everything else in the pack stays byte for byte the same."""
import json, sys, zipfile

path, name = sys.argv[1], sys.argv[2].strip()
if not name or len(name) > 80:
    sys.exit('the name must be 1-80 characters')
with zipfile.ZipFile(path) as z:
    entries = [(i, z.read(i.filename)) for i in z.infolist()]
files = {i.filename: data for i, data in entries}
pack = json.loads(files['pack.json'])
old = pack.get('name')
pack['name'] = name
files['pack.json'] = json.dumps(pack, ensure_ascii=False, indent=2).encode('utf-8')
with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as z:
    for i, _ in entries:
        z.writestr(i.filename, files[i.filename])
print(f'{pack["id"]}: "{old}" -> "{name}" in {path}')
