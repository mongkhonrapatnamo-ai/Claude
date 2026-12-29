package app.mewander.saver

import android.media.MediaExtractor
import android.media.MediaFormat
import android.net.Uri
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import org.junit.Assert.*
import org.junit.Before
import org.junit.FixMethodOrder
import org.junit.Test
import org.junit.runner.RunWith
import org.junit.runners.MethodSorters
import java.io.File

/** Needs tools/pretend_server.py on the computer, with the files that the README names. */
@RunWith(AndroidJUnit4::class)
@FixMethodOrder(MethodSorters.NAME_ASCENDING)
class PhoneTest {
    private val app get() = InstrumentationRegistry.getInstrumentation().targetContext.applicationContext as SaverApp
    /** For [Account] this is a site where one signs in. */
    private val site = "http://10.0.2.2:8000"
    /** The same without that (adb reverse tcp:8000 tcp:8000). */
    private val open = "http://localhost:8000"
    /** PyPI has the picture engine that is here already. */
    private val same = "$site/pypi/${BuildConfig.PICTURES}"

    // The emulator has no KVM, so everything takes very long.
    private fun wait(minutes: Int = 8, what: () -> Boolean) {
        val end = System.currentTimeMillis() + minutes * 60_000
        while (!what()) { check(System.currentTimeMillis() < end) { "took too long\n" + app.reportText() }; Thread.sleep(200) }
    }

    @Before fun engineIsReady() { Account.all.forEach(app::leave); wait { app.engineState.value != EngineState.Preparing }; assertEquals(app.reportText(), EngineState.Ready, app.engineState.value) }

    private fun tracks(uri: String): List<String> = MediaExtractor().run {
        setDataSource(app, Uri.parse(uri), null)
        (0 until trackCount).map { getTrackFormat(it).getString(MediaFormat.KEY_MIME)!! }.also { release() }
    }

    private fun children() = File("/proc").list()!!.mapNotNull { it.toIntOrNull() }
        .filter { runCatching { "libpython" in File("/proc/$it/cmdline").readText() }.getOrDefault(false) }

    /** Android's regular expressions are not the ones of the computer's Java. */
    @Test fun a_linksNextToThaiWords() = assertEquals(listOf("https://youtu.be/dQw4w9WgXcQ", "https://x.com/a/status/12", "https://a.com/1", "https://www.instagram.com/reel/AbC/"),
        Links.find("ดูนี่https://youtu.be/dQw4w9WgXcQ?si=abcนะ x.com/a/status/12 https://a.com/1https://www.instagram.com/reel/AbC/?igsh=me"))

    @Test fun a_newEngineAndQuickJs() {
        assertEquals(BuildConfig.ENGINE, app.engineVersion.value)
        // The script that solves what YouTube asks, run the way yt-dlp runs it, on a made-up player.
        val code = """
import sys, logging
sys.path.insert(0, sys.argv[1])
from yt_dlp import YoutubeDL
from yt_dlp.extractor.youtube.jsc._builtin.quickjs import QuickJSJCP
import yt_dlp_ejs.yt.solver as solver
y = YoutubeDL({'js_runtimes': {'quickjs': {'path': sys.argv[2]}}, 'quiet': True})
info = y._js_runtimes['quickjs'].info
print('FOUND', info.version, info.supported)
class L:
    def debug(self, *a, **k): pass
    warning = lambda self, m, *a, **k: print('WARN', m)
class P(QuickJSJCP):
    def __init__(self): self.logger = L()
    runtime_info = info
    _lib_script = type('S', (), {'code': solver.lib()})
    _core_script = type('S', (), {'code': solver.core()})
    def __del__(self): pass
print('SOLVER', P()._run_js_runtime(P()._construct_stdin('(function(){var a=1;}).call(this);', False, [])).strip()[:200])
"""
        val p = app.engine.python(listOf("-c", code, app.engine.quick, app.applicationInfo.nativeLibraryDir + "/libqjs.so"))
        val out = p.inputStream.bufferedReader().readText(); p.waitFor()
        println(out); android.util.Log.i("PhoneTest", out)
        assertTrue(out, "FOUND 2025" in out && "True" in out && "WARN" !in out)
        assertTrue(out, "SOLVER {\"type\":" in out)
    }

    @Test fun b_threeAtOnceIntoTheGallery() {
        app.queue.clearFinished()
        assertEquals(4, app.queue.add(listOf("$site/one.mp4", "$site/two.mpd", "$site/missing.mp4", "$site/one.mp4?again")))
        var most = 0
        wait { most = maxOf(most, children().size); app.queue.jobs.value.all { it.over } }
        android.util.Log.i("PhoneTest", app.reportText())
        val (one, two, missing, again) = app.queue.jobs.value
        assertEquals(app.reportText(), listOf(Stage.Done, Stage.Done, Stage.Failed, Stage.Done), listOf(one, two, missing, again).map { it.stage })
        assertTrue("$most", most >= 3)
        assertEquals(Problem.Gone, missing.problem)
        // The picture and the sound were two files on the server.
        for (j in listOf(one, two)) assertEquals(setOf("video/avc", "audio/mp4a-latm"), tracks(j.saved.single()).toSet())
        assertTrue("[Merger]" in app.reportText())
        assertTrue(app.reportText().contains("quickjs-2025"))
        assertTrue(File(app.noBackupFilesDir, "work").list()!!.isEmpty())
    }

    @Test fun c_cancelStopsTheProgram() {
        app.queue.clearFinished()
        app.queue.add(listOf("$site/slow.mp4"))
        wait { app.queue.jobs.value.single().let { it.got > 0 && it.total > 0 || it.over } }
        assertEquals(app.reportText(), Stage.Loading, app.queue.jobs.value.single().stage)
        assertEquals(UpdateResult.Busy, app.update("$site/rel", same))
        app.queue.cancel(app.queue.jobs.value.single().id)
        wait(1) { children().isEmpty() }
        assertEquals(Stage.Cancelled, app.queue.jobs.value.single().stage)
    }

    @Test fun d_updateTakesOnlyAWholeEngine() {
        wait(1) { app.queue.pause { 1 } == 1 }
        assertEquals(UpdateResult.Failed, app.update("$site/broken", same))
        assertEquals(BuildConfig.ENGINE, app.engine.askVersion())
        // The server's "newest" is the old one from the library, only to see it change.
        assertEquals(app.reportText(), UpdateResult.Updated, app.update("$site/rel", same))
        assertEquals("2025.11.12", app.engineVersion.value)
        assertEquals(UpdateResult.Newest, app.update("$site/rel", same))
        assertEquals(UpdateResult.Updated, app.update("$site/new", same))
        assertEquals(BuildConfig.ENGINE, app.engineVersion.value)
    }

    /** The bytes of a saved file, and what the gallery says it is. */
    private fun kind(uri: String) = app.contentResolver.getType(Uri.parse(uri)) to app.contentResolver.openInputStream(Uri.parse(uri))!!.use { it.readBytes() }

    /** Loads all these links in one go; each must end as it says beside it. */
    private fun load(vararg links: Pair<String, String>, look: () -> Unit = {}) {
        app.queue.clearFinished()
        assertEquals(links.size, app.queue.add(links.map { it.first }))
        wait(15) { look(); app.queue.jobs.value.all { it.over } }
        android.util.Log.i("PhoneTest", app.reportText())
        assertEquals(app.reportText(), links.map { it.second }, app.queue.jobs.value.map { if (it.stage == Stage.Done) "Done ${it.saved.size}" else "${it.problem}" })
        assertTrue(File(app.noBackupFilesDir, "work").list()!!.isEmpty())
    }

    /** Each saved picture is the site's own file, byte for byte. */
    private fun untouched(job: Int, vararg paths: String) = app.queue.jobs.value[job].saved.zip(paths).forEach { (uri, path) ->
        kind(uri).let { (type, bytes) -> assertEquals("image/png", type); assertArrayEquals(path, java.net.URL("$open/$path").readBytes(), bytes) }
    }

    @Test fun e_picturesFromLinks() {
        val seen = HashSet<Pair<Long, Long>>()
        load("$open/@cat/1" to "Done 3", "$open/m/5.png" to "Done 1", "$open/page" to "Done 1") { app.queue.jobs.value.first().let { if (it.stage == Stage.Pictures) seen += it.got to it.total } }
        assertEquals("แมวสามสี & ลูกบอล", app.queue.jobs.value[0].title)
        // The post says four, one of them is a clip.
        assertTrue("$seen", seen.any { it.second == 4L })
        untouched(0, "m/11.png", "m/12.png", "m/14.png"); untouched(1, "m/5.png"); untouched(2, "m/5.png?a=1&b=2")
    }

    @Test fun e_postsWithoutPictures() = load("$open/@cat/2" to "NoClip", "$open/@cat/4" to "Login", "$open/@cat/5" to "Gone")

    @Test fun e_picturesElsewhere() {
        load("$open/empty" to "Unsupported", "$open/private/m/7.png" to "Login", "$open/m?9" to "Done 1")
        untouched(2, "m?9")
    }

    @Test fun f_manyPicturesStopSomewhere() {
        app.queue.clearFinished()
        app.queue.add(listOf("$open/@cat/3"))
        wait(15) { app.queue.jobs.value.single().over }
        assertEquals(app.reportText(), Pictures.MOST, app.queue.jobs.value.single().saved.size)
    }

    @Test fun g_cancelStopsThePictures() {
        app.queue.clearFinished()
        app.queue.add(listOf("$open/@cat/6"))
        wait { app.queue.jobs.value.single().let { it.stage == Stage.Pictures && it.got > 0 || it.over } }
        assertEquals(app.reportText(), Stage.Pictures, app.queue.jobs.value.single().stage)
        app.queue.cancel(app.queue.jobs.value.single().id)
        wait(1) { children().isEmpty() }
        wait(1) { File(app.noBackupFilesDir, "work").list()!!.isEmpty() }
        assertEquals(Stage.Cancelled to 0, app.queue.jobs.value.single().let { it.stage to it.saved.size })
    }

    /** Where pictures are only for those who are signed in, a stranger does not even ask for them. */
    @Test fun h_picturesOnlySignedIn() {
        load("$site/@cat/1" to "Login", "$site/private/m/7.png" to "Login")
        assertTrue(Account.of(site)!!.keep(app, "sessionid=yes", "A phone's browser"))
        load("$site/@cat/1" to "Done 3", "$site/private/m/7.png" to "Done 1", "$site/@cat/5" to "Kept")
        untouched(1, "m/7.png")
    }

    @Test fun h_thePictureEngineIsUpdatedToo() {
        wait(1) { app.queue.pause { 1 } == 1 }
        fun update(from: String, result: UpdateResult, version: String) {
            assertEquals(app.reportText(), result, app.update("$site/new", from))
            assertEquals(version, app.picturesVersion.value)
        }
        // An older one gives way to the one that the app brought.
        fun old() = app.getSharedPreferences("engine", 0).edit().putString("pictures", "1.0.0").commit()
        old(); update(same, UpdateResult.Newest, BuildConfig.PICTURES)
        update("$site/pypi/9.9.9", UpdateResult.Failed, BuildConfig.PICTURES)
        update("$site/pypi/99.0", UpdateResult.Updated, "99.0")
        load("$open/@cat/1" to "Done 3")
        old(); update(same, UpdateResult.Newest, BuildConfig.PICTURES)
    }
}
