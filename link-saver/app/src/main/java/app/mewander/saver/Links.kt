package app.mewander.saver

/** Finds the links in whatever was pasted. */
object Links {
    // Only the characters a link may have, so that Thai words written right after it are not taken along.
    // No \b here: Android counts Thai letters as part of a word, and a link right after one would be missed.
    private val found = Regex("""(?i)(?:https?://|(?<![A-Za-z0-9.\-/@])(?:www\.|m\.)?(?:youtube\.com|youtu\.be|x\.com|twitter\.com|instagram\.com|tiktok\.com|facebook\.com|fb\.watch)/)(?:(?!https?://)[A-Za-z0-9\-._~:/?#\[\]@!${'$'}&'()*+,;=%])+""")

    // These say who shared the link and from where. No site needs them to show the post.
    private val trackers = setOf("igsh", "igshid", "si", "feature", "fbclid", "gclid", "mibextid", "ref_src", "ref_url", "pp", "img_index")

    fun find(text: String): List<String> =
        found.findAll(text).map { clean(it.value) }.filter { '.' in host(it) || host(it) == "localhost" }.distinctBy(::same).toList()

    fun host(link: String): String = link.substringAfter("://").substringBefore('/').substringBefore('?').substringBefore('#')
        .substringAfterLast('@').substringBefore(':').lowercase()

    /** The name of the site, to show. */
    fun site(link: String): String = when (val h = plain(host(link))) {
        "youtube.com", "youtu.be" -> "YouTube"
        "x.com", "twitter.com" -> "X"
        "instagram.com" -> "Instagram"
        "tiktok.com", "vt.tiktok.com", "vm.tiktok.com" -> "TikTok"
        "facebook.com", "fb.watch" -> "Facebook"
        else -> h
    }

    private fun plain(host: String) = host.removePrefix("www.").removePrefix("m.").removePrefix("mobile.").removePrefix("music.")

    private fun clean(raw: String): String {
        var s = raw
        while (s.isNotEmpty()) {
            val last = s.last()
            val extra = last in ".,;:!?'*" || last == ')' && s.count { it == ')' } > s.count { it == '(' } ||
                last == ']' && s.count { it == ']' } > s.count { it == '[' }
            if (!extra) break
            s = s.dropLast(1)
        }
        if (!s.startsWith("http", ignoreCase = true)) s = "https://$s"
        val x = plain(host(s)) in setOf("x.com", "twitter.com")
        val query = s.substringBefore('#').substringAfter('?', "")
        if (query.isEmpty()) return s
        val kept = query.split('&').filter {
            val name = it.substringBefore('=').lowercase()
            name !in trackers && !name.startsWith("utm_") && !(x && name in setOf("s", "t"))
        }
        val hash = s.substringAfter('#', "")
        return s.substringBefore('?') + (if (kept.isEmpty()) "" else "?" + kept.joinToString("&")) + (if (hash.isEmpty()) "" else "#$hash")
    }

    /** Two links with the same value here lead to the same clip. */
    fun same(link: String): String {
        val h = plain(host(link))
        val path = link.substringAfter("://").substringAfter('/', "").substringBefore('#')
        val way = path.substringBefore('?').trimEnd('/')
        if (h == "youtu.be") return "yt:$way"
        if (h == "youtube.com") {
            if (way == "watch") Regex("(?:^|[?&])v=([^&]+)").find(path)?.let { return "yt:" + it.groupValues[1] }
            for (kind in listOf("shorts/", "live/", "embed/")) if (way.startsWith(kind)) return "yt:" + way.removePrefix(kind)
        }
        if (h == "x.com" || h == "twitter.com") Regex("status/(\\d+)").find(way)?.let { return "x:" + it.groupValues[1] }
        return h + "/" + if ('?' in path) way + "?" + path.substringAfter('?') else way
    }
}
