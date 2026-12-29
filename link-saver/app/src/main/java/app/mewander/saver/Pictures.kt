package app.mewander.saver

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import org.json.JSONTokener
import java.io.File
import java.io.InputStream
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest
import java.util.zip.ZipEntry
import java.util.zip.ZipFile
import java.util.zip.ZipInputStream

/**
 * Runs gallery-dl, for posts with pictures. It is a program of its own, written in Python; it is started with the Python that the clip engine brings.
 * It lies unpacked in the app's folder, each package in a folder of its own, because Python starts it three times as fast from there as from a zip file.
 */
class Pictures(private val app: Context, private val engine: Engine) {
    private val prefs = app.getSharedPreferences("engine", Context.MODE_PRIVATE)
    private val home = File(app.noBackupFilesDir, "pictures")
    val version: String get() = prefs.getString("pictures", null) ?: BuildConfig.PICTURES

    /** Unpacks what the app brought, if that is newer than what is there, and lets it run once: Python then keeps what it read, for the next start. */
    @Synchronized fun prepare() {
        if (home.isDirectory && !newer(BuildConfig.PICTURES, version)) return
        val fresh = File(home.path + ".new")
        fresh.deleteRecursively()
        for (name in app.assets.list("pictures").orEmpty()) app.assets.open("pictures/$name").use { Zip.unpack(it, File(fresh, name.substringBefore('-'))) }
        check(tryOut(fresh) == BuildConfig.PICTURES) { "the picture engine does not start" }
        home.deleteRecursively()
        check(fresh.renameTo(home)) { "could not put the picture engine in place" }
        prefs.edit().putString("pictures", BuildConfig.PICTURES).apply()
    }

    private fun run(from: File, args: List<String>): Process =
        engine.python(listOf("-m", "gallery_dl", "--config-ignore", "--no-input", "--no-colors") + args, mapOf(
            "PYTHONPATH" to from.listFiles().orEmpty().joinToString(":") { it.path }, "PYTHONUNBUFFERED" to "1"))

    /** Goes through every site on the list, so that one that is missing is noticed here and not later. Returns the version. */
    private fun tryOut(from: File): String {
        val settings = File(app.cacheDir, "pictures.json").apply { writeText(settings(app.cacheDir, null).toString()) }
        val p = run(from, listOf("-v", "--config-json", settings.path, "http://127.0.0.1/nothing"))
        val out = p.inputStream.bufferedReader().readText()
        p.waitFor(); settings.delete()
        check("Unsupported URL" in out && "Traceback" !in out) { "the picture engine does not start: ${out.takeLast(400)}" }
        return Regex("""\[debug\] Version ([\d.]+)""").find(out)?.groupValues?.get(1) ?: error("no version: ${out.take(200)}")
    }

    /** Downloads the pictures of one link into [folder]. */
    fun download(link: String, folder: File, pass: Pass?, started: (Process) -> Unit, tell: (Step) -> Unit, note: (String) -> Unit): List<File> {
        val jar = File(folder, "cookies.txt")
        val settings = File(folder, "settings.json")
        val to = File(folder, "pictures").apply { mkdirs() }
        if (pass != null) jar.writeText(pass.cookies)
        settings.writeText(settings(to, pass, jar).toString())
        val p = run(home, listOf("-v", "--config-json", settings.path, "--Print", TITLE, "--Print", COUNT, "--", link))
        started(p)
        val read = PictureLines(to.path)
        p.inputStream.bufferedReader().forEachLine { line -> read.read(line)?.let(tell); if (!line.startsWith("@")) note(line) }
        val code = p.waitFor()
        jar.delete(); settings.delete()
        // Whatever else it reports: these are here and whole.
        val files = read.files.map(::File).filter { it.length() > 0 }
        note("exit $code, ${files.size} picture(s)")
        if (files.isEmpty()) throw Trouble(if (code == 0) Problem.NoClip else Problem.ofPictures(read.said.toString()))
        return files
    }

    /** Fetches the newest gallery-dl from PyPI. It takes the old one's place only if it is whole and starts. Returns false when nothing was newer. */
    @Synchronized fun update(from: String = RELEASE): Boolean {
        prepare()
        val info = JSONObject(open(from).bufferedReader().use { it.readText() })
        val new = info.getJSONObject("info").getString("version")
        if (!newer(new, version)) return false
        val files = info.getJSONArray("urls")
        val wheel = (0 until files.length()).map(files::getJSONObject).first { it.getString("filename").endsWith("-none-any.whl") }
        val fresh = File(home.path + ".new")
        val file = File(app.cacheDir, "gallery.whl")
        try {
            open(wheel.getString("url")).use { i -> file.outputStream().use { i.copyTo(it) } }
            check(sha(file) == wheel.getJSONObject("digests").getString("sha256")) { "the new picture engine did not arrive whole" }
            fresh.deleteRecursively()
            for (part in home.listFiles().orEmpty()) if (part.name != ENGINE) part.copyRecursively(File(fresh, part.name))
            file.inputStream().use { Zip.unpack(it, File(fresh, ENGINE)) }
            check(tryOut(fresh) == new) { "the new picture engine is not what it says" }
            home.deleteRecursively()
            check(fresh.renameTo(home)) { "could not put the new picture engine in place" }
            prefs.edit().putString("pictures", new).apply()
            return true
        } finally { file.delete(); fresh.deleteRecursively() }
    }

    private fun open(url: String) = (URL(url).openConnection() as HttpURLConnection).run {
        connectTimeout = 15000; readTimeout = 30000
        check(responseCode == 200) { "PyPI answered $responseCode" }
        inputStream
    }

    private fun sha(f: File) = MessageDigest.getInstance("SHA-256").digest(f.readBytes()).joinToString("") { "%02x".format(it) }

    companion object {
        const val RELEASE = "https://pypi.org/pypi/gallery-dl/json"
        private const val ENGINE = "gallery_dl"
        /** An album gives all its pictures; a whole board or profile stops here. */
        const val MOST = 60

        private const val TITLE = "post:@T {title|content|description|caption|text|''!j}"
        private const val COUNT = "prepare:@N {num|'0'}/{count|'0'}"

        /** Where people post pictures of their own. The engine knows many more sites; for the rest the app takes a page's main picture. */
        private val sites = listOf("instagram", "twitter", "facebook", "tiktok", "pinterest", "reddit", "tumblr", "bluesky", "flickr", "imgur", "deviantart", "artstation", "behance",
            "pixiv", "weibo", "vk", "snapchat", "vsco", "500px", "unsplash", "pexels", "wallhaven", "wallpapercave", "wikimedia", "telegraph", "blogger", "livedoor", "hatenablog",
            "naverblog", "tistory", "myportfolio", "smugmug", "plurk", "imgbb", "imagechest", "tenor", "steamcommunity", "mastodon", "misskey", "urlshortener", "directlink")

        /** Clips come from the other engine. */
        private val clips = listOf("mp4", "m4v", "mov", "webm", "mkv", "m3u8", "mpd", "ts", "mp3", "m4a", "aac", "ogg", "opus", "wav", "zip", "pdf", "txt", "html", "htm", "json")

        internal fun settings(to: File, pass: Pass?, jar: File? = null): JSONObject {
            fun of(vararg all: Pair<String, Any?>) = JSONObject().apply { for ((k, v) in all) put(k, v ?: JSONObject.NULL) }
            val how = of("base-directory" to to.path, "directory" to JSONArray(), "modules" to JSONArray(sites),
                "filename" to "{category}_{post_shortcode|tweet_id|id|filename!s:[b:80]}_{num|'1':>02}.{extension}", "path-restrict" to "windows", "skip" to "enumerate",
                "file-range" to "1-$MOST", "child-range" to "1-3", "file-filter" to "extension not in (${clips.joinToString { "'$it'" }})",
                "videos" to false, "audio" to false, "previews" to false, "timeout" to 20, "retries" to 2, "sleep-429" to 10, "ratelimit" to "abort", "cookies-update" to false)
            if (pass != null && jar != null) { how.put("cookies", jar.path); pass.browser?.let { how.put("user-agent", it) } }
            // tools/pretend_server.py: at one address with an account (Accounts.kt), at the other open to everyone.
            if (BuildConfig.DEBUG) how.put("mastodon", of("pretend" to of("root" to "http://10.0.2.2:8000", "pattern" to "10\\.0\\.2\\.2:8000", "access-token" to null),
                "open" to of("root" to "http://localhost:8000", "pattern" to "localhost:8000", "access-token" to null)))
            return of("extractor" to how, "downloader" to of("mtime" to false, "part" to false, "ytdl" to of("enabled" to false)),
                "cache" to of("file" to null), "output" to of("mode" to "pipe", "progress" to false))
        }

        /** Whether version [a] came after version [b]. */
        fun newer(a: String, b: String): Boolean {
            val (x, y) = listOf(a, b).map { v -> v.split('.').map { it.takeWhile(Char::isDigit).toIntOrNull() ?: 0 } }
            for (i in 0 until maxOf(x.size, y.size)) { val d = (x.getOrNull(i) ?: 0) - (y.getOrNull(i) ?: 0); if (d != 0) return d > 0 }
            return false
        }
    }
}

/** Unpacks zip files. Nothing may come to lie outside the folder that it is given. */
internal object Zip {
    fun unpack(from: InputStream, to: File) = ZipInputStream(from).use { z -> while (true) place(z.nextEntry ?: break, z, to) }

    /** Also takes a file with a line for a computer's shell in front, as yt-dlp has. */
    fun unpack(from: File, to: File) = ZipFile(from).use { z -> for (e in z.entries()) z.getInputStream(e).use { place(e, it, to) } }

    private fun place(e: ZipEntry, from: InputStream, to: File) {
        val f = File(to, e.name)
        check(f.canonicalPath.startsWith(to.canonicalPath + File.separator)) { "a file that belongs elsewhere: ${e.name}" }
        if (e.isDirectory) f.mkdirs() else { f.parentFile!!.mkdirs(); f.outputStream().use { from.copyTo(it) } }
    }
}

/** Reads the picture engine's lines. It prints the place of each picture when that is there. */
class PictureLines(private val folder: String) {
    val files = ArrayList<String>()
    /** What it says about troubles. */
    val said = StringBuilder()
    private var title: String? = null
    private var of = 0

    fun read(line: String): Step? {
        when {
            line.startsWith("@T ") -> title = title ?: (runCatching { JSONTokener(line.drop(3)).nextValue() as? String }.getOrNull())?.let(::first)
            // Some sites do not say how many there are.
            line.startsWith("@N ") -> of = line.substringAfterLast('/').toIntOrNull()?.coerceAtMost(Pictures.MOST) ?: 0
            line.startsWith(folder) -> files += line
            else -> { said.appendLine(line); return null }
        }
        return Step(Stage.Pictures, title, got = files.size.toLong(), total = of.toLong())
    }

    companion object {
        /** The first words of a post, without the marks of a web page. */
        fun first(text: String): String? = text.replace(Regex("<br[^>]*>|</p>"), "\n").replace(Regex("<[^>]+>"), "").let(Web::plain).lines().map { it.trim() }.firstOrNull { it.isNotEmpty() }?.take(120)
    }
}
