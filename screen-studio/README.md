# Screen studio (working name: Saltpaper)

A phone app for making your own wallpapers and widgets: draw, put things on layers, animate with keyframes, and bring in pictures, GIFs and 3D models.
The name is not final.

This folder holds **two prototypes of the same app** and a small app that compares them:

| Folder | What it is |
| --- | --- |
| `shell/` | Parts both prototypes share: project files, bringing files in, wallpaper, widgets, measuring |
| `kotlin/` | Prototype K: Kotlin, Compose, Android's own canvas, Filament for 3D |
| `rust/` | Prototype R: Rust (`engine/`), egui, wgpu and tiny-skia |
| `judge/` | The referee: shows both side by side and measures them |
| `scenes/` | Words, icons, models and check values that both prototypes use |

Both read and write the same project files. Neither uses the internet.

## Build

Needs JDK 21, Gradle 9.9.4, Android SDK 37.2, NDK r29 and Rust 1.97 with the `aarch64-linux-android` target.

    java tools/Words.java scenes shell/src/main/assets     # after changing words.tsv or icons.tsv
    python3 tools/notices.py                               # after changing a library: the page with all licences
    tools/build-rust.sh arm64-v8a release                  # the Rust engine for the phone
    SALT_KEY=my.keystore SALT_PASS=file-with-password gradle :kotlin:assembleRelease :rust:assembleRelease :judge:assembleRelease

Without `SALT_KEY` the debug key is used. All three apps must be signed with **the same key**: the referee may only talk to the two prototypes because of it.
`-Pabis=x86_64` packs the engines for an emulator instead of a phone.

## Tests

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

The font is Anuphan (SIL Open Font License, `shell/src/main/assets/font/OFL.txt`).
The models are made by `scenes/make_models.py`, the studio light by `scenes/make_light.py`.
