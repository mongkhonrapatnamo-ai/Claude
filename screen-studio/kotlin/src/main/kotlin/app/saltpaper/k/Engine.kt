package app.saltpaper.k

import android.app.Application
import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.view.Surface
import android.view.View
import app.saltpaper.shell.Doc
import app.saltpaper.shell.Engine
import app.saltpaper.shell.Meter
import app.saltpaper.shell.Paper
import app.saltpaper.shell.Shell
import java.io.File

class SaltApp : Application() { override fun onCreate() { super.onCreate(); Shell.start(this, KotlinEngine) } }

object KotlinEngine : Engine {
    override val language = "Kotlin"
    override val way get() = "Canvas" + if (Solid.name.isEmpty()) "" else ", ${Solid.name}"
    override fun picture(dir: File, doc: String, w: Int, h: Int, ms: Long, now: IntArray): Bitmap? {
        if (w < 1 || h < 1) return null
        val d = Doc.parse(doc); val b = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888); val s = Stage(dir, soft = true)
        try { s.draw(Canvas(b), d, ms, d.wrap(ms), Eye.cover(d, w.toFloat(), h.toFloat()), now) } finally { s.forget() }
        return b.takeIf { s.whole }
    }
    override fun paper(): Paper = KotlinPaper()
    override fun scrollPage(c: Context, pictures: List<File>, meter: Meter): View = scrollView(c, pictures, meter)
}

/** One playing project on a surface, drawn with Android's own graphics-card canvas. */
class KotlinPaper : Paper {
    private class Play(val dir: File, val stamp: Long, val doc: Doc) { val stage = Stage(dir); val moves = doc.moves() }
    private var s: Surface? = null; private var w = 0; private var h = 0; private var now: Play? = null; private var before: Play? = null
    override val moves get() = now?.moves == true
    override fun surface(s: Surface?, w: Int, h: Int) { this.s = s; this.w = w; this.h = h }

    /** The last two designs stay ready, so home and lock screen can change over at once. */
    override fun load(dir: File) {
        val f = File(dir, "project.json"); val t = f.lastModified(); val n = now; val b = before
        if (n != null && n.dir == dir && n.stamp == t) return
        if (b != null && b.dir == dir && b.stamp == t) { now = b; before = n; return }
        val p = Play(dir, t, runCatching { Doc.parse(f.readText()) }.getOrNull() ?: return); now = p
        if (n != null && n.dir != dir) { b?.stage?.forget(); before = n } else n?.stage?.forget()
    }

    override fun frame(ms: Long): Boolean {
        val p = now ?: return false; val s = s ?: return false; if (!s.isValid) return false
        val c = runCatching { s.lockHardwareCanvas() }.getOrNull() ?: return false
        try { c.drawColor(-1); p.stage.draw(c, p.doc, ms, p.doc.wrap(ms), Eye.cover(p.doc, w.toFloat(), h.toFloat()), Shell.now()) } finally { s.unlockCanvasAndPost(c) }
        return p.stage.fresh && p.stage.whole
    }
    override fun close() { now?.stage?.forget(); before?.stage?.forget(); now = null; before = null }
}
