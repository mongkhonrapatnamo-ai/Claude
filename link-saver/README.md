# Link Saver (working name)

A trial Android app that downloads clips from links with yt-dlp and puts them in the gallery. English first, with a switch to Thai.
It is for your own clips, or ones the owner lets you save. It does not open copy-protected clips.
Links go to their own site only; the app has no server.

The app is GPL-3.0 (see `LICENSE`), because [youtubedl-android](https://github.com/yausername/youtubedl-android) is.

## Instagram

- What Instagram's Share button gives (`instagram.com/share/...`) does not name the post. The app follows it step by step to the post (`Links.opened`), because
  Instagram sends whoever is not signed in on from the post to the owner's profile, where there is no clip (seen on a phone on 26 December 2026).
- Every link is tried without an account first. If Instagram does not show the clip to strangers, the app says so and offers "Sign in to Instagram": Instagram's own page
  inside the app (`SignIn`). What failed for want of it is then tried again by itself.
- The app does not read or keep the password. The cookies stay in its private folder on the phone, out of backups and out of the log, until the user presses "Sign out".
  The engine gets them only for a link of that site that did not work without, together with the name of the browser they were given to.
- A site may warn or limit an account that downloads a lot. The page says so and advises a spare one.

Other sites can get the same by one line in `Accounts.kt`.

## For the wallpaper app

[Mewander Walls](../cat-pet/walls) never uses the internet. Its button "From a link" opens this app with the action `app.mewander.saver.GET`, for a result:

- `EXTRA_TEXT`: text with links, which start at once. Without it the user pastes them. `lang`: `en` or `th`, until a language is chosen here.
- When every link asked for on that page is done, the page closes by itself and gives back the files as `content://` links in `clipData`, with the right to read them.
  When some did not work it says why and offers those that came. Whoever leaves earlier finds the files in the gallery.
- Clips are fetched in the size that suits the screen (`Engine.wallpaper`), without HDR and of a kind that the phone's own chip plays.
- Only `app.mewander.walls` gets an answer.

On this app's own page a finished clip has a button "Use as wallpaper" when that app is on the phone.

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
The same server has a page for signing in (`/login`, any name, password `cat`) and gives `/private/<file>` only to those who did. Debug builds list it as the account "Pretend".
Without KVM, start Android with `setprop ro.hw_timeout_multiplier 20` as root and restart the framework, or its watchdog keeps killing it.
