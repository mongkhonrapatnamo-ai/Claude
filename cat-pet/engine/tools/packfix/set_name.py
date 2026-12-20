"""Changes the name a pack shows in the model list, and optionally its Thai name and licence text.
The pack's id stays the same, so cats that use it keep it.
Usage (from cat-pet/engine):
  python3 -I tools/packfix/set_name.py <pack.auracat> "<name>" [--th "<Thai name>"] [--license "<text>"]
The name is shown in English and when no Thai name is set; the Thai name ("name_th") is shown when the app is in Thai.
Everything else in the pack stays byte for byte the same."""
import argparse, json, zipfile

ap = argparse.ArgumentParser()
ap.add_argument('pack')
ap.add_argument('name')
ap.add_argument('--th', help='Thai name, shown when the app language is Thai')
ap.add_argument('--license', help='licence text')
a = ap.parse_args()


def text(value, what, most):
    value = value.strip()
    if not value or len(value) > most:
        raise SystemExit(f'the {what} must be 1-{most} characters')
    return value


name = text(a.name, 'name', 40)  # the engine keeps at most 40 characters
th = text(a.th, 'Thai name', 40) if a.th is not None else None
lic = text(a.license, 'licence', 120) if a.license is not None else None

with zipfile.ZipFile(a.pack) as z:
    entries = [(i, z.read(i.filename)) for i in z.infolist()]
files = {i.filename: data for i, data in entries}
old = json.loads(files['pack.json'])
pack = {}
for k, v in old.items():  # keep the key order, with name_th right after name
    if k == 'name_th':
        continue
    pack[k] = v
    if k == 'name':
        pack['name'] = name
        if th is not None:
            pack['name_th'] = th
        elif 'name_th' in old:
            pack['name_th'] = old['name_th']
if lic is not None:
    pack['license'] = lic
files['pack.json'] = json.dumps(pack, ensure_ascii=False, indent=2).encode('utf-8')
with zipfile.ZipFile(a.pack, 'w', zipfile.ZIP_DEFLATED) as z:
    for i, _ in entries:
        z.writestr(i.filename, files[i.filename])
changes = [f'name "{old.get("name")}" -> "{name}"']
if th is not None:
    changes.append(f'name_th "{old.get("name_th", "")}" -> "{th}"')
if lic is not None:
    changes.append(f'license "{old.get("license", "")}" -> "{lic}"')
print(f'{pack["id"]}: ' + ', '.join(changes) + f' in {a.pack}')
