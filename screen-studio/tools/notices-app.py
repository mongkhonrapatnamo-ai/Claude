#!/usr/bin/env python3
"""Writes the notices of everything that is packed into the app (`app/` with `engine/`): the Rust crates as `cargo metadata` knows them for the phone, the
letters and the Android parts. Run it after a crate or a font was added:  python3 tools/notices-app.py
(`tools/notices.py` does the same for the two prototypes.)"""
import collections, json, pathlib, re, subprocess

HERE = pathlib.Path(__file__).resolve().parent.parent
ENGINE = HERE / "engine"
OUT = HERE / "app/src/main/assets/notices.txt"
ANDROID = [("AndroidX Compose Remote 1.0.0-alpha26", "Apache-2.0", "The Android Open Source Project"), ("Kotlin standard library 2.5.0", "Apache-2.0", "JetBrains")]
LINE = "=" * 40
MIT = """Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE."""

meta = json.loads(subprocess.run(["cargo", "metadata", "--format-version", "1", "--filter-platform", "aarch64-linux-android", "--offline"], cwd=ENGINE, check=True, capture_output=True, text=True).stdout)
packs = {p["id"]: p for p in meta["packages"]}
nodes = {n["id"]: n for n in meta["resolve"]["nodes"]}
# only what ends up in the app: no parts for tests or for building
seen, todo = set(), [meta["resolve"]["root"]]
while todo:
    i = todo.pop()
    if i in seen:
        continue
    seen.add(i)
    # what writes code while building is named too, but not what it is made of itself
    if not any("proc-macro" in t["kind"] for t in packs[i]["targets"]):
        todo += [d["pkg"] for d in nodes[i]["deps"] if any(k["kind"] is None for k in d["dep_kinds"])]
crates = sorted((packs[i] for i in seen if i != meta["resolve"]["root"]), key=lambda p: (p["name"], p["version"]))

head, texts = [], collections.OrderedDict()
def add(name, text):
    text = "\n".join(l.rstrip() for l in text.replace("\r", "").strip().split("\n"))
    texts.setdefault(re.sub(r"\s+", " ", text), (text, []))[1].append(name)

for name, lic, who in ANDROID:
    head.append(f"{name}  ({lic}) {who}")
apache, bare = None, []
for p in crates:
    name = f"{p['name']} {p['version']}"
    head.append(f"{name}  ({p['license'] or 'see below'})")
    home = pathlib.Path(p["manifest_path"]).parent
    found = sorted(f for f in home.iterdir() if f.is_file() and re.match(r"(?i)(licen[cs]e|copying|notice|copyright|unlicense)", f.name))
    if not found:
        # some authors only name the licence; then their names stand above its text
        bare.append(f"{name} ({p['license']}, {', '.join(a.split('<')[0].strip() for a in p['authors']) or p['repository']})")
    for f in found:
        t = f.read_text(errors="replace")
        if "Apache License" in t[:400] and len(t) > 9000:
            apache = apache or t
            continue
        # one licence is enough where there is a choice
        if len(found) > 1 and re.search(r"(?i)unlicen|zlib|0bsd", f.name):
            continue
        add(name, t)
fonts = []
for f in sorted((ENGINE / "fonts").glob("OFL-*.txt")):
    t = f.read_text(errors="replace")
    fonts.append((f.stem[4:], t.strip()))
    head.append(f"{f.stem[4:]} typeface  (OFL-1.1)")

out = ["LICENCES", "", "Saltpaper is made with the parts below. Thank you to everyone who wrote them.", "", *sorted(head, key=str.lower), ""]
def part(names, text):
    out.extend([LINE, *names, LINE, "", text, ""])
if apache:
    part(["Apache License 2.0, for the parts marked Apache-2.0"], apache.strip())
if bare:
    part(["MIT licence, for: " + "; ".join(bare)], MIT)
for text, names in texts.values():
    part([", ".join(names)], text)
# the licence of the letters once, with the line of each font above it
if fonts:
    who = [f"{n}: {t.split(chr(10))[0].strip()}" for n, t in fonts]
    body = fonts[0][1].split("\n", 1)[1].strip()
    part(["Typefaces, SIL Open Font License 1.1", *who], body)
OUT.write_text("\n".join(out) + "\n")
print(len(crates), "crates,", len(fonts), "fonts,", len(texts), "texts,", OUT.stat().st_size, "bytes")
