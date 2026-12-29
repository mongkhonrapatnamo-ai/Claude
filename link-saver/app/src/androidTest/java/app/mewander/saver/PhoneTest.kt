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
    private val site = "http://10.0.2.2:8000"
    /** PyPI has the picture engine that is here already. */
    private val same = "$site/pypi/${BuildConfig.PICTURES}"

    // The emulator has no KVM, so everything takes very long.
    private fun wait(minutes: Int = 8, what: () -> Boolean) {
        val end = System.currentTimeMillis() + minutes * 60_000
        while (!what()) { check(System.currentTimeMillis() < end) { "took too long\n" + app.reportText() }; Thread.sleep(200) }
    }

    @Before fun engineIsReady() { wait { app.engineState.value != EngineState.Preparing }; assertEquals(app.reportText(), EngineState.Ready, app.engineState.value) }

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
        val p = app.engine.python(listOf("-c", code, app.engine.program.path, app.applicationInfo.nativeLibraryDir + "/libqjs.so"))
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

    @Test fun e_picturesFromLinks() {
        app.queue.clearFinished()
        val links = listOf("@cat/1", "m/5.png", "page", "@cat/2", "@cat/4", "@cat/5", "empty", "private/m/7.png", "m?9").map { "$site/$it" }
        assertEquals(links.size, app.queue.add(links))
        val seen = HashSet<Pair<Long, Long>>()
        wait(15) { app.queue.jobs.value.first().let { if (it.stage == Stage.Pictures) seen += it.got to it.total }; app.queue.jobs.value.all { it.over } }
        android.util.Log.i("PhoneTest", app.reportText())
        val jobs = app.queue.jobs.value
        assertEquals(app.reportText(), listOf("Done 3", "Done 1", "Done 1", "NoClip", "Login", "Gone", "Unsupported", "Login", "Done 1"),
            jobs.map { if (it.stage == Stage.Done) "Done ${it.saved.size}" else "${it.problem}" })
        assertEquals("แมวสามสี & ลูกบอล", jobs[0].title)
        // The post says four, one of them is a clip.
        assertTrue("$seen", seen.any { it.second == 4L })
        // Each is the site's own file, byte for byte.
        fun there(path: String) = java.net.URL("$site/$path").readBytes()
        for ((uri, path) in jobs[0].saved.zip(listOf("m/11.png", "m/12.png", "m/14.png")) + (jobs[1].saved[0] to "m/5.png") + (jobs[2].saved[0] to "m/5.png") + (jobs[8].saved[0] to "m?9")) kind(uri).let { (type, bytes) ->
            assertEquals("image/png", type); assertArrayEquals(path, there(path), bytes)
        }
        assertTrue(File(app.noBackupFilesDir, "work").list()!!.isEmpty())
    }

    @Test fun f_manyPicturesStopSomewhere() {
        app.queue.clearFinished()
        app.queue.add(listOf("$site/@cat/3"))
        wait(15) { app.queue.jobs.value.single().over }
        assertEquals(app.reportText(), Pictures.MOST, app.queue.jobs.value.single().saved.size)
    }

    @Test fun g_cancelStopsThePictures() {
        app.queue.clearFinished()
        app.queue.add(listOf("$site/@cat/6"))
        wait { app.queue.jobs.value.single().let { it.stage == Stage.Pictures && it.got > 0 || it.over } }
        assertEquals(app.reportText(), Stage.Pictures, app.queue.jobs.value.single().stage)
        app.queue.cancel(app.queue.jobs.value.single().id)
        wait(1) { children().isEmpty() }
        wait(1) { File(app.noBackupFilesDir, "work").list()!!.isEmpty() }
        assertEquals(Stage.Cancelled to 0, app.queue.jobs.value.single().let { it.stage to it.saved.size })
    }

    @Test fun h_thePictureEngineIsUpdatedToo() {
        wait(1) { app.queue.pause { 1 } == 1 }
        assertEquals(BuildConfig.PICTURES, app.picturesVersion.value)
        assertEquals(UpdateResult.Failed, app.update("$site/new", "$site/pypi/9.9.9"))
        assertEquals(BuildConfig.PICTURES, app.picturesVersion.value)
        app.getSharedPreferences("engine", 0).edit().putString("pictures", "1.0.0").commit()
        assertEquals(app.reportText(), UpdateResult.Updated, app.update("$site/new", same))
        assertEquals(BuildConfig.PICTURES, app.picturesVersion.value)
    }
}
