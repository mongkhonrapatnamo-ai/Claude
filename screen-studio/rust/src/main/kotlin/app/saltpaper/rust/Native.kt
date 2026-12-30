package app.saltpaper.rust

import android.app.Application
import android.content.Context
import android.graphics.Bitmap
import android.view.Surface
import android.view.View
import app.saltpaper.shell.Engine
import app.saltpaper.shell.Meter
import app.saltpaper.shell.Paper
import app.saltpaper.shell.Shell
import app.saltpaper.shell.Trial
import java.io.File
import java.nio.ByteBuffer
import java.util.concurrent.atomic.AtomicInteger

/** The Rust side: libsalt.so. Pages and papers are numbers that Rust gave us. */
object Native {
    external fun start(gl: Boolean): Boolean
    external fun name(): String?
    external fun app(files: String, words: String, icons: String): Long
    external fun appSurface(app: Long, s: Surface?, w: Int, h: Int, density: Float, top: Float, bottom: Float): Boolean
    external fun appTouch(app: Long, id: Int, phase: Int, held: Int, x: Float, y: Float)
    external fun appEvent(app: Long, json: String)
    external fun appFrame(app: Long, now: Double): Double
    external fun appSay(app: Long): String?
    external fun appScroll(app: Long, pictures: String, y: Float)
    external fun appEnd(app: Long)
    external fun paper(): Long
    external fun paperSurface(p: Long, s: Surface?, w: Int, h: Int): Boolean
    external fun paperLoad(p: Long, dir: String): Boolean
    external fun paperFrame(p: Long, ms: Long, now: IntArray): Int
    external fun paperEnd(p: Long)
    external fun picture(dir: String, doc: String, w: Int, h: Int, ms: Long, now: IntArray, out: ByteBuffer): Boolean

    private var trial: Trial? = null; private val left = AtomicInteger(3)
    /** Loads the library once. If the phone's Vulkan driver took the app down last time, OpenGL is used from then on. */
    private val open: Boolean by lazy { System.loadLibrary("salt"); val t = Trial(Shell.app, "gl"); trial = t; start(t.second) }
    /** So many pictures have come out well. */
    fun drawn(n: Int = 1) { if (left.get() > 0 && left.addAndGet(-n) <= 0) trial?.works() }
    fun ready() = open
}

class SaltApp : Application() { override fun onCreate() { super.onCreate(); Shell.start(this, RustEngine) } }

object RustEngine : Engine {
    override val language = "Rust"
    override val way get() = if (Native.ready()) Native.name() ?: "" else ""
    override fun picture(dir: File, doc: String, w: Int, h: Int, ms: Long, now: IntArray): Bitmap? {
        if (!Native.ready() || w < 1 || h < 1) return null
        val b = ByteBuffer.allocateDirect(w * h * 4); if (!Native.picture(dir.path, doc, w, h, ms, now, b)) return null
        Native.drawn(3); return Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888).apply { copyPixelsFromBuffer(b) }
    }
    override fun paper(): Paper = RustPaper()
    override fun scrollPage(c: Context, pictures: List<File>, meter: Meter): View = SaltView(c, meter = meter, pictures = pictures)
}

class RustPaper : Paper {
    private val p = if (Native.ready()) Native.paper() else 0L
    private var s: Surface? = null; private var w = 0; private var h = 0; private var dir: File? = null
    override var moves = false; private set
    override fun surface(s: Surface?, w: Int, h: Int) { this.s = s; this.w = w; this.h = h; if (p != 0L) Native.paperSurface(p, s, w, h) }
    override fun load(dir: File) { this.dir = dir; if (p != 0L) moves = Native.paperLoad(p, dir.path) }
    override fun frame(ms: Long): Boolean {
        if (p == 0L) return false
        val r = Native.paperFrame(p, ms, Shell.now()); if (r >= 0) { Native.drawn(); return r > 0 }
        Native.paperSurface(p, s, w, h); dir?.let { load(it) }; return Native.paperFrame(p, ms, Shell.now()) > 0         // the graphics card was away: make everything again
    }
    override fun close() { if (p != 0L) Native.paperEnd(p) }
}
