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

Needs JDK 21, Android SDK 37.2, NDK r29 and Rust 1.97 with the `aarch64-linux-android` target.

    java tools/Words.java scenes shell/src/main/assets     # after changing words.tsv or icons.tsv
    cd rust/engine && cargo test                           # needs any Vulkan driver

The font is Anuphan (SIL Open Font License, `shell/src/main/assets/font/OFL.txt`).
The models are made by `scenes/make_models.py`, the studio light by `scenes/make_light.py`.
