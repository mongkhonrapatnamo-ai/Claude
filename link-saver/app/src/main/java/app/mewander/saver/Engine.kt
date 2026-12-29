package app.mewander.saver

import android.content.Context
import android.media.MediaCodecList
import android.os.Build
import android.os.Process as Os
import com.yausername.ffmpeg.FFmpeg
import com.yausername.youtubedl_android.YoutubeDL
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest

/** What the files are for: to keep them as good as they are, to open them in any app, or to have them behind the icons. */
enum class Wish { Best, AnyApp, Wallpaper }

/** Runs yt-dlp. The library unpacks Python and ffmpeg; the programs are started here, so that they can be watched and stopped. */
class Engine(private val app: Context) {
    private val prefs = app.getSharedPreferences("engine", Context.MODE_PRIVATE)
    private val bin = File(app.applicationInfo.nativeLibraryDir)
    private val base = File(app.noBackupFilesDir, YoutubeDL.baseName)
    private val packages = File(base, "packages")
    val program = File(base, "yt-dlp/yt-dlp")
    private val unpacked = File(base, "yt-dlp-unpacked")
    val version: String get() = prefs.getString("version", null) ?: BuildConfig.ENGINE

    @Volatile private var ready = false
    /** The unpacked program does not start on this phone. */
    @Volatile private var zipOnly = false

    /**
     * What to start. [program] is a zip file, and Python has to read and translate that anew every time. Unpacked, Python keeps what it did and starts
     * about four times as fast, which counts when many links come at once. If that does not work here, it is the zip file itself.
     */
    val quick: String @Synchronized get() {
        if (zipOnly) return program.path
        val here = File(unpacked, "${program.length()}-${program.lastModified()}")
        if (!here.isDirectory) try {
            unpacked.deleteRecursively()
            val fresh = File(unpacked, "new")
            Zip.unpack(program, fresh)
            check(fresh.renameTo(here)) { "could not put the unpacked engine in place" }
        } catch (e: Exception) { giveUpUnpacked(); return program.path }
        return here.path
    }

    private fun giveUpUnpacked() { zipOnly = true; unpacked.deleteRecursively() }

    /** The first time this takes a while: it unpacks about 150 MB. */
    @Synchronized fun prepare() {
        if (ready) return
        // The app came with a newer yt-dlp than the one that is there.
        if (program.exists() && version < BuildConfig.ENGINE) program.delete()
        if (!program.exists()) prefs.edit().remove("version").apply()
        YoutubeDL.init(app)
        FFmpeg.init(app)
        ready = true
    }

    /** Starts a program written in Python. */
    fun python(args: List<String>, more: Map<String, String> = emptyMap()): Process {
        prepare()
        return ProcessBuilder(listOf(File(bin, "libpython.so").path) + args).redirectErrorStream(true).apply {
            environment().apply {
                put("LD_LIBRARY_PATH", "$packages/python/usr/lib:$packages/ffmpeg/usr/lib")
                put("SSL_CERT_FILE", "$packages/python/usr/etc/tls/cert.pem")
                put("PATH", System.getenv("PATH") + ":" + bin)
                put("PYTHONHOME", "$packages/python/usr")
                put("HOME", "$packages/python/usr")
                put("TMPDIR", app.cacheDir.path)
                put("PYTHONIOENCODING", "utf-8")
                putAll(more)
            }
        }.start().also { it.outputStream.close() }
    }

    fun options(folder: File, wish: Wish): List<String> = buildList {
        addAll(listOf("--ignore-config", "--no-cache-dir", "--no-plugin-dirs", "-v"))
        addAll(listOf("--js-runtimes", "quickjs:$bin/libqjs.so", "--ffmpeg-location", "$bin/libffmpeg.so"))
        addAll(listOf("--no-playlist", "--playlist-items", "1:$MOST", "--no-mtime", "--socket-timeout", "20", "--retries", "5", "--fragment-retries", "5"))
        addAll(listOf("--concurrent-fragments", "3", "--no-quiet", "--newline", "--progress", "--progress-delta", "0.4"))
        addAll(listOf("--progress-template", "download:@P %(info.id)s/%(info.format_id)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s"))
        addAll(listOf("--print", "before_dl:@I %(.{title,format_id,width,height,fps,vcodec,acodec,tbr,filesize_approx,ext})j", "--print", "after_move:@F %(filepath)j"))
        addAll(listOf("--windows-filenames", "-P", folder.path, "-o", "%(title).80B [%(id).40s].%(ext)s"))
        // Nothing is encoded again: ffmpeg only puts the picture and the sound in one file.
        when (wish) {
            Wish.AnyApp -> addAll(listOf("-S", "vcodec:h264,lang,quality,res,fps,hdr:12,acodec:aac", "--merge-output-format", "mp4"))
            Wish.Best -> addAll(listOf("-f", "bv*+ba/b", "--merge-output-format", "mp4/mkv"))
            Wish.Wallpaper -> addAll(wallpaper(app.resources.displayMetrics.let { maxOf(it.widthPixels, it.heightPixels) }, ownAv1))
        }
    }

    /** The phone's own chip plays AV1. Without that it would be work for the processor. */
    private val ownAv1 by lazy {
        Build.VERSION.SDK_INT >= 29 && runCatching {
            MediaCodecList(MediaCodecList.REGULAR_CODECS).codecInfos.any { !it.isEncoder && it.isHardwareAccelerated && "video/av01" in it.supportedTypes }
        }.getOrDefault(false)
    }

    /** Where a page leads to, without going there. Null = nowhere else. */
    fun next(link: String): String? = (URL(link).openConnection() as HttpURLConnection).run {
        connectTimeout = 15000; readTimeout = 15000; instanceFollowRedirects = false
        try {
            when (responseCode) { in 300..399 -> getHeaderField("Location"); 404, 410 -> throw Trouble(Problem.Gone); else -> null }
        } finally { disconnect() }
    }

    /** Downloads one link into [folder] and returns the files. [pass] = for a site that wants the user to be signed in. */
    fun download(link: String, folder: File, wish: Wish, pass: Pass?, started: (Process) -> Unit, tell: (Step) -> Unit, note: (String) -> Unit): List<File> {
        val jar = File(folder, "cookies.txt")
        val signedIn = buildList {
            if (pass != null) { jar.writeText(pass.cookies); addAll(listOf("--cookies", jar.path)) }
            pass?.browser?.let { addAll(listOf("--add-headers", "User-Agent:$it")) }
        }
        val p = python(listOf(quick) + options(folder, wish) + signedIn + listOf("--", link))
        started(p)
        val files = ArrayList<File>()
        val said = StringBuilder()
        val steps = Steps()
        p.inputStream.bufferedReader().forEachLine { line ->
            steps.read(line)?.let(tell)
            if (line.startsWith("@F ")) files += File(JSONObject("{\"f\":${line.drop(3)}}").getString("f"))
            if (!line.startsWith("@P ")) { note(line); said.appendLine(line) }
        }
        val code = p.waitFor()
        jar.delete()
        note("exit $code, ${files.size} file(s)")
        // One picture among many clips makes the engine report an error, but the clips are there.
        if (files.isEmpty()) throw Trouble(if (code == 0) Problem.NoClip else Problem.of(said.toString()))
        return files
    }

    /** Stops the program and the ones it started (ffmpeg, QuickJS). */
    fun stop(p: Process) {
        val pid = Regex("""(?:pid|id)=(\d+)""").find(p.toString())?.groupValues?.get(1)?.toInt()
        if (pid != null) File("/proc").list().orEmpty().mapNotNull { it.toIntOrNull() }.filter { child ->
            runCatching { File("/proc/$child/stat").readText().substringAfterLast(") ").split(' ')[1].toInt() == pid }.getOrDefault(false)
        }.forEach { Os.killProcess(it) }
        p.destroyForcibly()
    }

    fun askVersion(): String {
        val start = quick
        val v = try { versionOf(start) } catch (e: IllegalStateException) { if (start == program.path) throw e; giveUpUnpacked(); versionOf(program.path) }
        prefs.edit().putString("version", v).apply()
        return v
    }

    private fun versionOf(program: String): String {
        val p = python(listOf(program, "--ignore-config", "--version"))
        val out = p.inputStream.bufferedReader().readText().trim()
        check(p.waitFor() == 0 && Regex("""\d{4}\.\d\d\.\d\d.*""").matches(out)) { "the engine does not start: ${out.takeLast(300)}" }
        return out
    }

    /** Fetches the newest yt-dlp from its own page on GitHub. It takes the old one's place only if it is whole and starts. Returns false when nothing was newer. */
    fun update(from: String = RELEASE): Boolean {
        prepare()
        val sum = open("$from/SHA2-256SUMS").bufferedReader().use { r -> r.readLines() }
            .firstOrNull { it.endsWith(" yt-dlp") }?.substringBefore(' ') ?: error("no checksum for yt-dlp")
        if (sum == sha(program)) return false
        val fresh = File(program.parentFile, "yt-dlp.new")
        try {
            open("$from/yt-dlp").use { i -> fresh.outputStream().use { i.copyTo(it) } }
            check(sha(fresh) == sum) { "the new engine did not arrive whole" }
            versionOf(fresh.path)
            check(fresh.renameTo(program)) { "could not put the new engine in place" }
            askVersion()
            return true
        } finally { fresh.delete() }
    }

    private fun open(url: String) = (URL(url).openConnection() as HttpURLConnection).run {
        connectTimeout = 15000; readTimeout = 30000
        check(responseCode == 200) { "GitHub answered $responseCode" }
        inputStream
    }

    private fun sha(f: File) = MessageDigest.getInstance("SHA-256").let { d ->
        f.inputStream().use { i -> val b = ByteArray(65536); while (true) { val n = i.read(b); if (n < 0) break; d.update(b, 0, n) } }
        d.digest().joinToString("") { "%02x".format(it) }
    }

    companion object {
        const val RELEASE = "https://github.com/yt-dlp/yt-dlp/releases/latest/download"
        /** A post with many clips gives them all; a long list of clips stops here. */
        const val MOST = 20

        /**
         * A clip that plays behind the icons all day: as sharp as a screen of this length (in pixels) can show and no sharper, without HDR, rather with
         * 30 pictures a second than 60, and of a kind that the phone's own chip plays. That is smooth and saves the battery. An upright clip fills
         * the screen with its width, so 1440 is plenty.
         */
        fun wallpaper(screen: Int, av1: Boolean): List<String> {
            val most = listOf(1080, 1440).find { it * 5 / 4 >= screen } ?: 2160
            return listOf("-f", "bv*[aspect_ratio<1][width<=1440]+ba/b[aspect_ratio<1][width<=1440]/bv*+ba/b",
                "-S", "lang,hdr:sdr,res:$most,fps:30,vcodec:${if (av1) "av01" else "vp9"}", "--merge-output-format", "mp4/mkv")
        }
    }
}

/** How far one link is. */
data class Step(val stage: Stage, val title: String? = null, val detail: String? = null, val got: Long = 0, val total: Long = 0, val speed: Long = 0)

/** Reads the engine's lines. The picture and the sound come as two downloads, which are counted together here. */
class Steps {
    private val got = LinkedHashMap<String, Long>()
    private val sizes = HashMap<String, Long>()
    private var expected = 0L

    fun read(line: String): Step? {
        if (line.startsWith("@I ")) {
            val o = runCatching { JSONObject(line.drop(3)) }.getOrNull() ?: return null
            expected += o.optDouble("filesize_approx", 0.0).let { if (it.isNaN()) 0 else it.toLong() }
            val h = minOf(o.optInt("height"), o.optInt("width")).let { if (it > 0) "${it}p" else "" }
            val codec = when (val c = o.optString("vcodec").substringBefore('.')) { "avc1", "h264" -> "H.264"; "hev1", "hvc1", "h265" -> "HEVC"; "vp9", "vp09" -> "VP9"; "av01" -> "AV1"; "none", "null", "" -> ""; else -> c }
            return Step(Stage.Loading, o.optString("title").ifBlank { null }, listOf(h, codec).filter { it.isNotEmpty() }.joinToString(" "), got.values.sum(), expected)
        }
        if (line.startsWith("@P ")) {
            val f = line.drop(3).split('|').map { it.trim() }
            if (f.size < 5) return null
            fun n(i: Int) = f[i].toDoubleOrNull()?.toLong() ?: 0
            got[f[0]] = n(1)
            sizes[f[0]] = maxOf(n(2), if (n(2) == 0L) n(3) else 0)
            return Step(Stage.Loading, got = got.values.sum(), total = maxOf(expected, sizes.values.sum()), speed = n(4))
        }
        if (line.startsWith("[Merger]")) return Step(Stage.Joining, got = got.values.sum(), total = expected)
        return null
    }
}
