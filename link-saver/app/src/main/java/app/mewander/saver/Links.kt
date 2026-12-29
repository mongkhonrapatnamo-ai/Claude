package app.mewander.saver

/** Finds the links in whatever was pasted. */
object Links {
    // Only the characters a link may have, so that Thai words written right after it are not taken along.
    // No \b here: Android counts Thai letters as part of a word, and a link right after one would be missed.
    private val found = Regex("""(?i)(?:https?://|(?<![A-Za-z0-9.\-/@])(?:www\.|m\.)?(?:youtube\.com|youtu\.be|x\.com|twitter\.com|instagram\.com|tiktok\.com|facebook\.com|fb\.watch|threads\.(?:net|com)|pinterest\.com|pin\.it|reddit\.com|redd\.it|bsky\.app|tumblr\.com)/)(?:(?!https?://)[A-Za-z0-9\-._~:/?#\[\]@!${'$'}&'()*+,;=%])+""")

    // These say who shared the link and from where. No site needs them to show the post.
    private val trackers = setOf("igsh", "igshid", "si", "feature", "fbclid", "gclid", "mibextid", "rdid", "share_url", "ref_src", "ref_url", "pp", "img_index")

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
        "threads.net", "threads.com" -> "Threads"
        "pin.it" -> "Pinterest"
        "reddit.com", "redd.it" -> "Reddit"
        "bsky.app" -> "Bluesky"
        else -> if (Regex("(?:^|\\.)pinterest\\.(?:com?\\.)?[a-z]{2,3}$").containsMatchIn(h)) "Pinterest" else h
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

    private val post = Regex("""^https?://(?:www\.|m\.)?instagram\.com/(?:(?!share/)[^/?#]+/)?(p|reels?(?!/audio/)|tv)/([A-Za-z0-9_-]+)""", RegexOption.IGNORE_CASE)

    /** The post of Instagram that a link shows, written in one way. */
    fun post(link: String): String? = post.find(link)?.let { "https://www.instagram.com/${if (it.groupValues[1].startsWith("r", true)) "reel" else it.groupValues[1].lowercase()}/${it.groupValues[2]}/" }

    private val shared = Regex("^https?://(?:www\\.|m\\.)?(?:instagram|facebook)\\.com/share/", RegexOption.IGNORE_CASE)
    private val facebook = Regex("^https?://(?:www\\.|m\\.|web\\.)?facebook\\.com/(?:[^/?#]+/(?:posts|videos|photos)/|groups/[^?#]+/(?:posts|permalink)/|reel/|media/set|(?:photo|watch|permalink|story)(?:\\.php)?/?\\?)", RegexOption.IGNORE_CASE)

    /** The same for a stop on the way from a Share link: null when it is no post. */
    private fun arrived(stop: String) = post(stop) ?: stop.takeIf { facebook.containsMatchIn(it) }?.let { clean(it) }

    /** Pages of Instagram that are no post: a profile, a tag, the start page. */
    fun noPost(link: String): Boolean = plain(host(link)) == "instagram.com" && post(link) == null && !shared.containsMatchIn(link) &&
        !link.substringAfter("://").substringAfter('/', "").startsWith("stories/")

    /**
     * What the Share button of Instagram and Facebook gives (instagram.com/share/...) does not name the post, but leads to it. Whoever is not signed in
     * is sent on from the post to the profile, so every stop on the way is looked at. [next] says where a page leads to. Gives the post, or the last
     * stop if there was none on the way; other links come back as they are.
     */
    fun opened(link: String, next: (String) -> String?): String {
        post(link)?.let { return it }
        if (!shared.containsMatchIn(link)) return link
        val site = plain(host(link))
        var at = "https://" + link.substringAfter("://")
        repeat(6) {
            val to = next(at) ?: return at
            val stop = if (to.startsWith("/")) "https://www.$site$to" else to
            if (plain(host(stop)) != site) return link
            arrived(stop)?.let { return it }
            // The page for signing in says where it would have led.
            val then = Regex("[?&]next=([^&#]+)").find(stop)?.let { java.net.URLDecoder.decode(it.groupValues[1], "UTF-8") }
            if (then != null) return arrived(if (then.startsWith("/")) "https://www.$site$then" else then) ?: link
            at = stop
        }
        return link
    }

    /** Such a post can hold pictures beside its clips. */
    fun mixed(link: String): Boolean = when (val h = plain(host(link))) {
        "instagram.com" -> "/p/" in link
        "x.com", "twitter.com" -> "/status/" in link && "/video/" !in link
        "facebook.com" -> Regex("/(?:posts|permalink|groups)[/.]").containsMatchIn(link)
        else -> h.endsWith("tumblr.com")
    }

    private val picture = Regex("^https?://[^/?#]+/[^?#]*\\.(?:jpe?g|jfif|png|webp|gif|avif|heic)(?::\\w+)?(?:[?#].*)?$|^https?://[^?#]+\\?(?:[^#]*&)?format=(?:jpe?g|png|webp)(?:&|#|$)", RegexOption.IGNORE_CASE)

    /** By its name this is a picture and no page. */
    fun picture(link: String): Boolean = picture.containsMatchIn(link) || largest(link).size > 1

    /** The places to look for a picture: first where the site keeps it in full size, last the link as it is. */
    fun largest(link: String): List<String> {
        val h = host(link); val path = link.substringAfter("://").substringAfter('/', "")
        val full = when {
            h == "pbs.twimg.com" -> Regex("^(media/[\\w-]+)(?:\\.(\\w+))?(?::\\w+)?(?:\\?(.*))?$").find(path)?.let { m ->
                val kind = m.groupValues[2].ifEmpty { Regex("(?:^|&)format=(\\w+)").find(m.groupValues[3])?.groupValues?.get(1) ?: "jpg" }
                "https://$h/${m.groupValues[1]}?format=$kind&name=orig"
            }
            h == "i.pinimg.com" -> Regex("^(?:\\d+x\\d*(?:_RS)?|originals)/((?:[0-9a-f]{2}/){3}.+)$").find(path)?.let { "https://$h/originals/${it.groupValues[1]}" }
            h == "preview.redd.it" -> Regex("^(?:[^/?]*-)?(\\w+\\.\\w+)(?:\\?|$)").find(path)?.let { "https://i.redd.it/${it.groupValues[1]}" }
            h.endsWith(".googleusercontent.com") -> Regex("^([^?#]+)=[swh]\\d[\\w-]*$").find(path)?.let { "https://$h/${it.groupValues[1]}=s0" }
            else -> null
        }
        return listOfNotNull(full, link).distinct()
    }

    /** The links that [more] adds to what is in the box already, each on a line of its own. Null when there is nothing new in it. */
    fun added(box: String, more: String): String? {
        val here = find(box).map(::same).toSet()
        val new = find(more).filter { same(it) !in here }
        return if (new.isEmpty()) null else (listOf(box.trimEnd()).filter { it.isNotEmpty() } + new).joinToString("\n")
    }

    /** Two links with the same value here lead to the same post. */
    fun same(link: String): String {
        val h = plain(host(link))
        val path = link.substringAfter("://").substringAfter('/', "").substringBefore('#')
        val way = path.substringBefore('?').trimEnd('/')
        if (h == "youtu.be") return "yt:$way"
        if (h == "youtube.com") {
            if (way == "watch") Regex("(?:^|[?&])v=([^&]+)").find(path)?.let { return "yt:" + it.groupValues[1] }
            for (kind in listOf("shorts/", "live/", "embed/")) if (way.startsWith(kind)) return "yt:" + way.removePrefix(kind)
        }
        post(link)?.let { return "ig:" + it.trimEnd('/').substringAfterLast('/') }
        if (h == "x.com" || h == "twitter.com") Regex("status/(\\d+)").find(way)?.let { return "x:" + it.groupValues[1] }
        return h + "/" + if ('?' in path) way + "?" + path.substringAfter('?') else way
    }
}
