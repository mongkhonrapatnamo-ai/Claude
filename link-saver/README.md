# Link Saver (working name)

A trial Android app that downloads clips from links with yt-dlp and puts them in the gallery. English first, with a switch to Thai.
It is for your own clips, or ones the owner lets you save. It does not open copy-protected clips and never asks for a password.
Links go to their own site only; the app has no server.

The app is GPL-3.0 (see `LICENSE`), because [youtubedl-android](https://github.com/yausername/youtubedl-android) is.

## Build

Needs JDK 17 or later, Gradle 8.13 or later and the Android SDK (platform 36, build tools 36.0.0), named in `local.properties`.

    gradle :app:testDebugUnitTest      # links, queue, log
    gradle :app:assembleRelease        # arm64, for a phone
    gradle :app:assembleDebug          # x86_64, for the emulator

The signing key is not in the repository. Put its place in `~/.gradle/gradle.properties` as `saver.key.file` and `saver.key.password` (alias `saver`).

The build fetches yt-dlp from its GitHub page and checks it against the checksum in `app/build.gradle.kts`. It takes the place of the older one in the library.

## Tests on the emulator

`PhoneTest` needs `python3 tools/pretend_server.py <folder>` on the computer. The folder holds `one.mp4` (H.264 and AAC in one file), `two.mpd` (picture and sound apart),
`slow.mp4` (about 40 MB of anything), and `rel`, `new`, `broken`, each with a `yt-dlp` and its `SHA2-256SUMS`: the library's old one, the one the app carries, and one cut short (with the checksum of `rel`).
Without KVM, start Android with `setprop ro.hw_timeout_multiplier 20` as root and restart the framework, or its watchdog keeps killing it.
