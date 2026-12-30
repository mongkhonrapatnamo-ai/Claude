# Screen studio (working name: Saltpaper)

A phone app for making your own wallpapers and widgets: draw, put things on layers, animate with keyframes, and bring in pictures, GIFs and 3D models.
The name is not final.

| Folder | What it is |
| --- | --- |
| `app/` | **The app**: a thin Kotlin shell (widgets, wallpaper service, keyboard, file picker). It knows nothing about designs |
| `engine/` | **Everything else, in Rust**: pages, studio, library, importing, live data, drawing with egui, wgpu and tiny-skia |
| `kotlin/`, `rust/`, `shell/`, `judge/`, `scenes/` | The two prototypes of round 1 and the referee that compared them. Kept as they were, no longer developed |

The app installs over prototype R and keeps its designs. It has no internet permission. It asks for the calendar only when the user switches that on.

### What it opens

| From | What arrives |
| --- | --- |
| Pictures, GIF, WebP, clips | One layer; clips play without sound |
| Photoshop (`.psd`, `.psb`), Krita (`.kra`), OpenRaster (`.ora`) | Every layer with its place, folder, mask, mixing and opacity |
| `.svg` | One layer that stays sharp at every size; "Take apart" makes a layer of each part. Words in it have to be turned into outlines first |
| Lottie (`.json`, `.lottie`) | One layer that plays; "Take apart" works too. Code (expressions) and effects in it are not played |
| Blender and others (`.glb`, `.gltf`) | A 3D layer with its materials, parts and animations. `.blend`, `.fbx` and `.procreate` get a message that says what to export instead |
| `.ttf`, `.otf` | A font for all designs |
| `.salt.zip` | A whole design of this app |

Files come from other people: size, number of points and pictures are limited, and a broken one says why it can't be opened.

### The studio

`engine/src/edit.rs` with `edit/`: `draw.rs` (eight brushes, rubber, bucket, dropper, pen, cutting out, merging), `tabs.rs` (everything that can be changed),
`time.rs` (keyframes, speed curves, ready motions, drawing frame by frame), `list.rs` (layers and folders).
Strokes stay vectors; a drawing is one layer with a box around what is in it.

A design that moves can be saved as a GIF or a clip (`film.rs`): the clip is written with the phone's own H.264 encoder, the GIF keeps only the dots that change.

## Build

Needs JDK 21, Gradle 9.9.4, Android SDK 37.2, NDK r29 and Rust 1.97 with the `aarch64-linux-android` target.

    java tools/Breaks.java engine/words/words.tsv engine/words/ready.tsv   # after changing words: marks where Thai lines may break
    python3 tools/notices-app.py                           # after changing a crate or a font: the page with all licences
    tools/build-engine.sh arm64-v8a release                # the engine for the phone
    SALT_KEY=my.keystore SALT_PASS=file-with-password gradle :app:assembleRelease

### How the two halves talk

`engine/src/ffi.rs` is the door: touches and surfaces as plain calls, everything else as JSON (`ask.rs`: questions of the shell, `app.rs`: events in, orders out).
A widget is a *plan* (`widget.rs`): pictures, clocks of the phone, or a small drawing program that goes on by itself (`moving.rs`, played by the home screen
from Android 15 on), and the places that can be tapped.

### The prototypes

    java tools/Words.java scenes shell/src/main/assets     # after changing words.tsv or icons.tsv
    python3 tools/notices.py                               # after changing a library: the page with all licences
    tools/build-rust.sh arm64-v8a release                  # the Rust engine for the phone
    SALT_KEY=my.keystore SALT_PASS=file-with-password gradle :kotlin:assembleRelease :rust:assembleRelease :judge:assembleRelease

Without `SALT_KEY` the debug key is used. All three apps must be signed with **the same key**: the referee may only talk to the two prototypes because of it.
`-Pabis=x86_64` packs the engines for an emulator instead of a phone.

## Tests

    cd engine && cargo test                                # drawing, live data, every page, wallpaper, widgets (needs any Vulkan driver)

`tests/home.rs` plays the programs of all widgets and compares them with the design. `tests/pages.rs` walks through the app with a finger.
Set `SALT_OUT` to a folder to get the pictures.

The prototypes:

    cd rust/engine && cargo test                           # drawing, keyframes, 3D and every page (needs any Vulkan driver)
    gradle :kotlin:testDebugUnitTest                    # project files, and the same drawings and answers as the Rust tests
    gradle :judge:testDebugUnitTest                     # the rules of the comparison

`scenes/` holds the values both languages must reach, so a design looks the same in both.

## How the comparison works

- **See both**: both prototypes draw the same scene into one page of the referee, at the same time. Only for the eyes, no numbers.
- **Measure**: one prototype at a time, in the order K R R K K R R K, so that a phone getting warmer is not unfair to one of them. Scenes: scrolling 500 pictures, 120 moving layers, a model of 100,000 triangles, and the wallpaper at 30 pictures a second.
- It only starts when the phone is unplugged, above 50 %, cool and not saving power. When the screen runs slower than it can, it stops with a hint; started again it measures anyway, and the result says so.
- Battery, smoothness and memory decide. A difference below 15 % counts as a draw, and a draw means Kotlin, because it is less work to keep going.
- Android makes Kotlin apps faster during the first nights after installing. Measure again a day later before deciding.

The letters of the app are Anuphan; the other typefaces in `engine/fonts/` are under the SIL Open Font License too (`OFL-*.txt` beside them).
The models are made by `scenes/make_models.py`, the studio light by `scenes/make_light.py`.
