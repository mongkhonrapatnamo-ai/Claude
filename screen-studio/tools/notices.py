#!/usr/bin/env python3
"""Writes the page with the licences of everything the two prototypes are built from.

    python3 tools/notices.py          (needs cargo and the downloaded crates, no network)

rust/src/main/assets/notices.txt   every crate that ends up in libsalt.so, with its own licence text
kotlin/src/main/assets/notices.txt the libraries of the Kotlin prototype
Texts that are the same word for word are written once.
"""
import json, os, re, subprocess
HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FONT = open(f"{HERE}/shell/src/main/assets/font/OFL.txt", encoding="utf8").read().strip()
WANT = ("license", "licence", "copying", "copyright", "notice", "unlicense")
# from Google's own source trees; the binaries carry no licence files of their own
KOTLIN = [("Jetpack Compose, AndroidX and Kotlin", "Apache-2.0", "The Android Open Source Project, JetBrains s.r.o. and Kotlin contributors"), ("Filament and gltfio 1.82", "Apache-2.0", "Copyright (C) Google LLC / The Android Open Source Project"),
          ("inside Filament: Draco, Abseil, Basis Universal", "Apache-2.0", "Google LLC, Binomial LLC"), ("inside Filament: cgltf", "MIT", "Copyright (c) 2018-2021 Johannes Kuhlmann"), ("inside Filament: meshoptimizer", "MIT", "Copyright (c) 2016-2025 Arseny Kapoulkine"),
          ("inside Filament: robin-map", "MIT", "Copyright (c) 2017 Thibaut Goetghebuer-Planchon"), ("inside Filament: stb", "MIT", "Copyright (c) 2017 Sean Barrett")]
BOTH = [("AndroidX Compose Remote 1.0.0-alpha26", "Apache-2.0", "The Android Open Source Project")]

def crates():
    m = json.loads(subprocess.run(["cargo", "metadata", "--format-version", "1", "--offline", "--filter-platform", "aarch64-linux-android"], cwd=f"{HERE}/rust/engine", capture_output=True, check=True, text=True).stdout)
    node = {n["id"]: n for n in m["resolve"]["nodes"]}; pack = {p["id"]: p for p in m["packages"]}; seen, todo = set(), [m["resolve"]["root"]]
    while todo:
        i = todo.pop()
        if i in seen: continue
        seen.add(i); todo += [d["pkg"] for d in node[i]["deps"] if any(k["kind"] is None for k in d["dep_kinds"])]
    return sorted((pack[i] for i in seen if pack[i]["name"] != "salt"), key=lambda p: (p["name"], p["version"]))

def files(p):
    d = os.path.dirname(p["manifest_path"]); all = sorted(f for f in os.listdir(d) if f.lower().startswith(WANT) and os.path.isfile(f"{d}/{f}"))
    # one of several is enough where the author leaves the choice; MIT and the like are the shortest
    lic = p["license"] or ""
    if " OR " in lic or "/" in lic:
        short = [f for f in all if re.search(r"mit|zlib|bsd|0bsd", f, re.I)]
        all = short[:1] or all
    return [open(f"{d}/{f}", encoding="utf8", errors="replace").read().strip() for f in all]

def tidy(t): return "\n".join(l.rstrip() for l in t.replace("\r", "").split("\n"))

def write(path, parts, texts):
    out = ["LICENCES", "", "Saltpaper is made with the parts below. Thank you to everyone who wrote them.", ""] + parts + [""]
    for names, t in texts: out += ["", "=" * 40, ", ".join(names), "=" * 40, "", tidy(t)]
    os.makedirs(os.path.dirname(path), exist_ok=True); open(path, "w", encoding="utf8").write("\n".join(out) + "\n"); print(path, os.path.getsize(path) // 1024, "KB", len(texts), "texts")

all = crates(); parts, texts, apache, mit = [], {}, None, None
for p in all:
    parts.append(f"{p['name']} {p['version']}  ({p['license'] or 'see below'})"); t = files(p)
    for x in t: texts.setdefault(re.sub(r"\s+", " ", x), ([], x))[0].append(p["name"])
    if not t: texts.setdefault("none", ([], ""))[0].append(f"{p['name']} ({p['license']}, {', '.join(a.split('<')[0].strip() for a in p['authors']) or p['repository']})")
for names, x in texts.values():
    if "Apache License" in x and "TERMS AND CONDITIONS" in x and "END OF TERMS" in x and (apache is None or len(x) < len(apache)) and "MIT" not in x: apache = x
MIT = """Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE."""
assert apache
none = texts.pop("none", ([], ""))
line = lambda q: f"{q[0]}  ({q[1]}) {q[2]}"
rust = [(n, x) for n, x in texts.values()]; more = [(["MIT licence, for: " + "; ".join(none[0])], MIT)] if none[0] else []
write(f"{HERE}/rust/src/main/assets/notices.txt", [line(q) for q in BOTH] + ["Anuphan typeface  (OFL-1.1)"] + parts, [(["Anuphan"], FONT)] + ([] if any(re.sub(r"\s+", " ", apache) == re.sub(r"\s+", " ", x) for _, x in rust) else [(["Apache License 2.0"], apache)]) + more + rust)
write(f"{HERE}/kotlin/src/main/assets/notices.txt", [line(q) for q in BOTH + KOTLIN] + ["Anuphan typeface  (OFL-1.1)"], [(["Anuphan"], FONT), (["Apache License 2.0"], apache), (["MIT licence"], MIT)])
