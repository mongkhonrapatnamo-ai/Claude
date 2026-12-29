package app.mewander.saver

import java.io.File
import java.io.IOException
import java.io.InputStream
import java.net.HttpURLConnection
import java.net.URI
import java.net.URL
import java.net.URLDecoder

/** Pictures that need no engine: a link that is a picture itself, and the main picture of a page that no engine knows. */
class Web(private val open: (URL) -> HttpURLConnection = { it.openConnection() as HttpURLConnection }) {
    /** Loads the picture that [link] itself is, in the largest size that its site has, into [folder]. Null when it is a page or something else. */
    fun picture(link: String, folder: File, stopped: () -> Boolean, note: (String) -> Unit): File? {
        for (l in Links.largest(link)) {
            val f = try { load(l, folder, stopped) } catch (e: IOException) { if ("ENOSPC" in e.message.orEmpty()) throw e; note("$l: $e"); null }
            if (f != null || stopped()) return f
        }
        return null
    }

    private fun load(link: String, folder: File, stopped: () -> Boolean): File? = get(link) { at, i ->
        val b = ByteArray(1 shl 16)
        var n = 0
        while (n < 32) { val more = i.read(b, n, b.size - n); if (more < 0) break; n += more }
        val kind = kind(b, n) ?: return@get null
        val file = File(folder, name(at, kind))
        file.outputStream().use { out -> while (n >= 0) { if (stopped()) return@get null; out.write(b, 0, n); n = i.read(b) } }
        file
    }

    /** Where the main picture of a page is: the one that the page itself gives to be shown with a link to it. */
    fun main(page: String): String? = get(page) { at, i ->
        val b = ByteArray(1 shl 20)
        var n = 0
        while (n < b.size) { val more = i.read(b, n, b.size - n); if (more < 0) break; n += more }
        if (kind(b, n) != null) at else main(String(b, 0, n, Charsets.UTF_8), at)
    }

    private fun <T> get(link: String, use: (String, InputStream) -> T?): T? {
        var at = link
        repeat(6) {
            val c = open(URL(at)).apply { connectTimeout = 15000; readTimeout = 20000; instanceFollowRedirects = false; setRequestProperty("Accept", "image/*,text/html;q=0.9,*/*;q=0.8") }
            try {
                when (val code = c.responseCode) {
                    200 -> return c.inputStream.use { use(at, it) }
                    in 300..399 -> at = c.getHeaderField("Location")?.let { resolve(at, it) } ?: return null
                    else -> throw IOException("the site answered $code")
                }
            } finally { c.disconnect() }
        }
        return null
    }

    companion object {
        /** What kind of picture this is, told by its first bytes: names and headers are not always right. */
        fun kind(b: ByteArray, n: Int): String? {
            fun at(i: Int, s: String) = i + s.length <= n && s.indices.all { b[i + it].toInt() and 255 == s[it].code }
            return when {
                at(0, "\u00ff\u00d8\u00ff") -> "jpg"
                at(0, "\u0089PNG") -> "png"
                at(0, "GIF8") -> "gif"
                at(0, "RIFF") && at(8, "WEBP") -> "webp"
                at(4, "ftypavif") || at(4, "ftypavis") -> "avif"
                at(4, "ftyphei") || at(4, "ftyphev") || at(4, "ftypmif1") || at(4, "ftypmsf1") -> "heic"
                else -> null
            }
        }

        fun name(link: String, kind: String): String {
            val last = link.substringAfter("://").substringBefore('?').substringBefore('#').substringAfter('/', "").trimEnd('/').substringAfterLast('/')
            val plain = runCatching { URLDecoder.decode(last.replace("+", "%2B"), "UTF-8") }.getOrDefault(last).replace(Regex("""[\x00-\x1f"*/:<>?\\|]"""), "_")
            val bare = if (plain.substringAfterLast('.', "").length in 1..5) plain.substringBeforeLast('.') else plain
            return bare.trim().take(80).ifBlank { "picture" } + "." + kind
        }

        private val tag = Regex("""<(?:meta|link)\b(?:[^>"']|"[^"]*"|'[^']*')*>""", RegexOption.IGNORE_CASE)
        private val part = Regex("""([a-zA-Z:_-]+)\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s"'>]+))""")

        fun main(html: String, page: String): String? {
            val found = HashMap<String, String>()
            for (t in tag.findAll(html)) {
                val a = part.findAll(t.value).associate { m -> m.groupValues[1].lowercase() to plain(m.groupValues[2] + m.groupValues[3] + m.groupValues[4]).trim() }
                val key = (a["property"] ?: a["name"] ?: a["rel"] ?: continue).lowercase()
                val value = a["content"] ?: a["href"] ?: continue
                if (value.isNotEmpty()) found.putIfAbsent(key, value)
            }
            val best = listOf("og:image:secure_url", "og:image", "og:image:url", "twitter:image", "twitter:image:src", "image_src").firstNotNullOfOrNull { found[it] } ?: return null
            return resolve(page, best)
        }

        private fun resolve(page: String, to: String): String? = runCatching { URI(page).resolve(to.replace(" ", "%20")).toString() }.getOrNull()?.takeIf { it.startsWith("http", true) }

        private val signs = mapOf("amp" to "&", "lt" to "<", "gt" to ">", "quot" to "\"", "apos" to "'", "nbsp" to " ")

        /** Without the signs that a web page writes as words. */
        fun plain(s: String) = Regex("""&(?:#(\d{1,7})|#[xX]([0-9a-fA-F]{1,6})|(\w{2,5}));""").replace(s) { m ->
            val code = m.groupValues[1].toIntOrNull() ?: m.groupValues[2].toIntOrNull(16)
            if (code != null) runCatching { String(Character.toChars(code)) }.getOrDefault("") else signs[m.groupValues[3]] ?: m.value
        }
    }
}
