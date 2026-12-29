# Link Saver (working name)

A trial Android app that downloads clips and pictures from links and puts them in the gallery. English first, with a switch to Thai.
It is for your own clips and pictures, or ones the owner lets you save. It does not open copy-protected clips.
Links go to their own site only; the app has no server.

The app is GPL-3.0 (see `LICENSE`), because [youtubedl-android](https://github.com/yausername/youtubedl-android) is.

## Several links at once

- "Paste" puts the links of the clipboard into the box, one on each line. With links in the box the button says "Paste one more" and adds to them, so links that were
  copied one after the other are loaded in one go. A link that is there already is left out (`Links.added`), also when it is written in another way.
- Three are loaded at a time and the rest wait. One that fails leaves the others alone and can be tried again by itself.
- Sharing from another app adds to the list right away.

## Clips and pictures

For each link the app goes through these, until something comes (`SaverApp.fetch`):

1. A link that is a picture itself is loaded as it is, without an engine (`Web`). Where the site keeps a larger one at a known place, that one is taken: X, Pinterest, Reddit's
   previews, Google's pictures.
2. [yt-dlp](https://github.com/yt-dlp/yt-dlp) looks for clips.
3. When there was no clip, or in posts that can hold both, [gallery-dl](https://github.com/mikf/gallery-dl) looks for pictures (`Pictures`). It takes all pictures of a post in full size;
   a board or a profile stops at 60 pictures. It knows the sites named in `Pictures.sites`.
4. When neither knows the site, the app takes the main picture that the page itself names for link previews (`og:image`). For Threads that is all there is.

Both engines are programs of their own and are started from the command line. "Update" fetches the newest of both, checks them against the published checksums, and keeps the old one if
the new one does not start. Unpacked they start three to four times as fast as from a zip file, because Python then keeps what it has translated. So the app unpacks both, and lets
them run once after that; where the unpacked yt-dlp does not start, its zip file is used (`Engine.quick`).

## Instagram

- Pictures are looked for only when the user is signed in here. Without that the app asks for it and sends Instagram no request for them.
- What Instagram's Share button gives (`instagram.com/share/...`) does not name the post. The app follows it step by step to the post (`Links.opened`), because
  Instagram sends whoever is not signed in on from the post to the owner's profile, where there is no clip (seen on a phone on 26 December 2026). Facebook's share links are followed the same way.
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
- Pictures go back in the same way. Clips are fetched in the size that suits the screen (`Engine.wallpaper`), without HDR and of a kind that the phone's own chip plays.
- Only `app.mewander.walls` gets an answer.

On this app's own page a finished clip or picture has a button "Use as wallpaper" when that app is on the phone.

## Build

Needs JDK 17 or later, Gradle 8.13 or later and the Android SDK (platform 36, build tools 36.0.0), named in `local.properties`.

    gradle :app:testDebugUnitTest      # links, queue, log
    gradle :app:assembleRelease        # arm64, for a phone
    gradle :app:assembleDebug          # x86_64, for the emulator

The signing key is not in the repository. Put its place in `~/.gradle/gradle.properties` as `saver.key.file` and `saver.key.password` (alias `saver`).

The build fetches yt-dlp from its GitHub page, and gallery-dl with the packages it needs from PyPI, and checks them against the checksums in `app/build.gradle.kts`.
yt-dlp takes the place of the older one in the library.

What the app carries, and under which licence: youtubedl-android (GPL-3.0), yt-dlp (Unlicense), gallery-dl (GPL-2.0-only), requests (Apache-2.0), urllib3 (MIT), certifi (MPL-2.0),
idna (BSD-3-Clause), charset-normalizer (MIT), Python (PSF), ffmpeg (LGPL/GPL), QuickJS (MIT). GPL-2.0-only does not go together with GPL-3.0 in one program. Here gallery-dl is a separate
one that the app only starts. Have that looked at before the app is given to others.

## Tests on the emulator

`PhoneTest` needs `python3 tools/pretend_server.py <folder>` on the computer, and `adb reverse tcp:8000 tcp:8000`. The folder holds `one.mp4` (H.264 and AAC in one file), `two.mpd` (picture and sound apart),
`slow.mp4` (about 40 MB of anything), and `rel`, `new`, `broken`, each with a `yt-dlp` and its `SHA2-256SUMS`: the library's old one, the one the app carries, and one cut short (with the checksum of `rel`).
The same server has posts with pictures (`/@cat/1` to `/@cat/6`, see the file), for which debug builds know it as a Mastodon site.
It also has a page for signing in (`/login`, any name, password `cat`) and gives `/private/<file>` only to those who did. Debug builds list it as the account "Pretend".
Without KVM, start Android with `setprop ro.hw_timeout_multiplier 20` as root and restart the framework, or its watchdog keeps killing it.
