package app.mewander.saver

/** Why a link did not work, told apart from what the engines wrote. */
enum class Problem { Login, Expired, Kept, NoPost, /** Neither a clip nor a picture. */ NoClip, Unsupported, Offline, Robot, Refused, Gone, Drm, Space, Other;
    /** The post may hold pictures although the clip engine got nowhere with it. */
    val worthALook get() = this !in setOf(Offline, Space, Drm, NoPost, Expired)

    companion object {
        /** The same for the picture engine, gallery-dl. */
        fun ofPictures(output: String): Problem {
            val s = output.lines().filter { "][error]" in it || "][warning]" in it }.joinToString("\n").lowercase()
            fun has(vararg parts: String) = parts.any { it in s }
            return when {
                has("no space left", "errno 28") -> Space
                has("unsupported url") -> Unsupported
                has("login page", "home page", "authrequired", "authentication", "authorization", "login required", "log in", "logged in", "access token", "cookies", "'401", "protected") -> Login
                has("challenge", "captcha") -> Robot
                has("timed out", "failed to resolve", "name resolution", "nameresolution", "newconnectionerror", "refused", "connection reset", "connection aborted", "unreachable", "max retries") -> Offline
                has("'403", "'429", "rate limit", "too many requests") -> Refused
                has("notfound", "'404", "'410", "not be found", "not found", "unavailable", "not available", "does not exist", "suspended") -> Gone
                else -> Other
            }
        }

        /** What to tell when both engines got nothing. [clips]: the word of the one for clips, null when it did find some. [signedIn]: the site was asked in the user's name. */
        fun ofBoth(clips: Problem?, pictures: Problem, signedIn: Boolean): Problem = when {
            clips != null && (clips != NoClip && clips != Unsupported || pictures == Unsupported) -> clips
            signedIn && pictures in setOf(Login, Refused, Robot, Gone, Other) -> Kept
            else -> pictures
        }

        fun of(output: String): Problem {
            val all = output.lines()
            val s = all.filter { it.startsWith("ERROR") }.ifEmpty { all.takeLast(5) }.joinToString("\n").lowercase()
            fun has(vararg parts: String) = parts.any { it in s }
            return when {
                has("no space left", "errno 28") -> Space
                has("drm protected", "drm-protected", "known to use drm") -> Drm
                has("not a bot") -> Robot
                all.any { "account cookies are no longer valid" in it } -> Expired
                has("no video could be found", "there is no video in this post", "no video formats found", "no media found") -> NoClip
                has("log in", "login required", "logged-in", "sign in", "empty media response", "--cookies", "private video", "rate-limit reached", "error 401") -> Login
                has("unsupported url", "is not a valid url") -> Unsupported
                has("unable to resolve", "name resolution", "no address associated", "network is unreachable", "timed out", "connection refused", "connection reset") -> Offline
                has("403", "429", "requested format is not available", "unable to extract") -> Refused
                has("404", "410", "unavailable", "removed", "does not exist", "not available") -> Gone
                else -> Other
            }
        }
    }
}

/** What the user can copy and send back. It must not hold anything that opens an account or names its owner. */
class Report(private val perJob: Int = 120) {
    private class Part(val head: String) { val first = ArrayList<String>(); val last = ArrayDeque<String>(); var skipped = 0 }
    private val parts = LinkedHashMap<String, Part>()

    @Synchronized fun begin(key: String, head: String) {
        parts[key] = Part(clean(head))
        while (parts.size > 12) parts.remove(parts.keys.first())
    }

    @Synchronized fun add(key: String, line: String) {
        val p = parts[key] ?: return
        val s = clean(line.trimEnd()).take(400)
        if (s.isBlank() || noise.any { s.startsWith(it) } || s.all { it in " ^~" }) return
        if (p.first.size < perJob / 2) { p.first += s; return }
        p.last += s
        if (p.last.size > perJob / 2) { p.last.removeFirst(); p.skipped++ }
    }

    @Synchronized fun text(top: String): String = buildString {
        appendLine(top)
        for (p in parts.values) {
            appendLine(); appendLine("== ${p.head}")
            p.first.forEach(::appendLine)
            if (p.skipped > 0) appendLine("... ${p.skipped} lines left out ...")
            p.last.forEach(::appendLine)
        }
    }

    companion object {
        /** Long and the same every time. The last one would show a cookie. */
        private val noise = listOf("[debug] Command-line config", "[debug] Encodings", "[debug] Formats sorted by", "[debug] Plugin directories", "[debug] Loaded", "WARNING: skipping cookie file entry",
            "[gallery-dl][debug] Configuration Files", "[urllib3.connectionpool][debug] Resetting dropped", "[cache][debug]")
        private val secret = Regex("""(?i)(set-cookie|cookies?|authorization|bearer|sessionid|csrftoken|auth_token|ct0|visitor_?data|po_?token|password)["']?\s*[:=]""")
        private val link = Regex("""(?i)\bhttps?://[^\s"'<>]+""")
        private val home = Regex("""/data/(?:user/\d+|data)/app\.mewander\.saver""")
        /** The picture engine names what it asked a site for, with the signature. */
        private val asked = Regex("""("(?:GET|POST|HEAD) [^\s?"]*)\?[^\s"]*""")
        private val address = Regex("""\b(?:\d{1,3}\.){3}\d{1,3}\b""")

        fun clean(line: String): String {
            if (secret.containsMatchIn(line)) return "[a line with private details was left out]"
            val s = link.replace(line) { m ->
                // Links to the files carry the phone's address and a signature after the "?".
                val url = m.value
                val v = Regex("[?&](v=[A-Za-z0-9_-]{11})").find(url)?.groupValues?.get(1)
                val base = url.substringBefore('?').substringBefore('#').replace(Regex("//[^/@]*@"), "//")
                (if (base.length > 90) base.take(90) + "..." else base) + (if (v != null) "?$v" else if ('?' in url) "?..." else "")
            }
            return address.replace(home.replace(asked.replace(s, "$1?..."), "~")) { if (it.value == "10.0.2.2") it.value else "[address]" }
        }
    }
}
