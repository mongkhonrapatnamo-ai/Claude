package app.saltpaper.shell

import android.app.Activity
import android.app.WallpaperManager
import android.appwidget.AppWidgetManager
import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.util.Log
import android.view.WindowInsets
import android.widget.ScrollView
import android.widget.TextView
import java.util.concurrent.Executors

/** What the pages ask of Android: both prototypes do these things the same way. [open] shows a project, [say] a short message. */
class Hand(private val a: Activity, private val open: (String) -> Unit, private val say: (String) -> Unit) {
    private val back = Executors.newSingleThreadExecutor()
    private var into = ""; private var swap = 0

    private fun <T> work(f: () -> T, then: (T) -> Unit) = back.execute {
        val r = runCatching(f)
        a.runOnUiThread { r.onSuccess(then).onFailure { Log.w("Saltpaper", "asked", it); say(Words["bad_file"]) } }
    }

    /** Opens the phone's own file page. The file goes into project [to], or makes a new one; [layer] gets its picture replaced. */
    fun pick(to: String, what: String = "", layer: Int = 0) {
        into = to; swap = layer
        val i = Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType(if (what == "picture") "image/*" else "*/*")
        runCatching { @Suppress("DEPRECATION") a.startActivityForResult(i, PICK) }.onFailure { say(Words["bad_file"]) }
    }

    fun result(code: Int, result: Int, data: Intent?) {
        val u = data?.data; if (code != PICK || result != Activity.RESULT_OK || u == null) return
        val to = into; val layer = swap
        work({ Bring.take(a, u, to).also { if (layer != 0) Bring.swap(it, layer) } }) { say(Words["added"]); open(it) }
    }

    fun fresh(what: String) = work({ Make.fresh(what) }) { open(it) }
    fun shark(id: String) = work({ Store.model(a, "shark.glb", Store.dir(id)) }) { open(id) }
    fun send(id: String) = work({ Give.project(a, id) }) { Give.share(a, it, "application/zip") }
    fun sheet(what: String) = work({ Give.picture(a, "Saltpaper $what", Sheet.draw(what)) }) { say(Words["saved_pic"]); Give.share(a, it, "image/png") }
    fun picture(id: String) = work({ val d = Store.load(id); Give.picture(a, d.name.replace(Regex("[^\\p{L}\\p{M}\\p{N} _-]"), ""), Shell.engine.picture(Store.dir(id), d.text(), d.w.toInt(), d.h.toInt(), d.dur / 5L)!!) }) { say(Words["saved_pic"]) }

    /** Saves the choice. The phone's own page is only needed while another wallpaper is still set. */
    fun paper(home: String, lock: String) {
        State.home = home; State.lock = lock; State.save()
        if (ours()) say(Words["set_done"]) else runCatching { PaperService.ask(a) }.onFailure { say(Words["nothing"]) }
    }
    private fun ours(): Boolean = runCatching {
        val m = WallpaperManager.getInstance(a)
        m.wallpaperInfo?.packageName == a.packageName && (m.getWallpaperId(WallpaperManager.FLAG_LOCK) < 0 || Build.VERSION.SDK_INT >= 34 && m.getWallpaperInfo(WallpaperManager.FLAG_LOCK)?.packageName == a.packageName)
    }.getOrDefault(false)

    /** An icon first asks which app it should open. */
    fun pin(kind: String, project: String) {
        if (!AppWidgetManager.getInstance(a).isRequestPinAppWidgetSupported) say(Words["no_pin"])
        else if (kind == "icon") a.startActivity(Intent(a, WidgetSetup::class.java).putExtra("kind", kind).putExtra("project", project))
        else if (!Widgets.pin(a, kind, project)) say(Words["no_pin"])
    }
    fun notices() = a.startActivity(Intent(a, NoticesActivity::class.java))

    /** A project was changed: widgets and wallpaper that show it follow. */
    fun saved(id: String) = work({ if (Store.has(id)) Widgets.changed(a, id) }) { if (id == State.home || id == State.lock) State.save() }

    companion object { const val PICK = 41 }
}

/** Licences of everything the app is built from. */
class NoticesActivity : Activity() {
    override fun onCreate(b: Bundle?) {
        super.onCreate(b); window.setDecorFitsSystemWindows(false); val d = resources.displayMetrics.density; val side = (20 * d).toInt()
        val t = TextView(this).apply { textSize = 11f; setTextColor(0xFF58626F.toInt()); typeface = android.graphics.Typeface.MONOSPACE; text = runCatching { assets.open("notices.txt").readBytes().decodeToString() }.getOrDefault("") }
        setContentView(ScrollView(this).apply { setBackgroundColor(-1); clipToPadding = false; addView(t); setOnApplyWindowInsetsListener { v, i -> val s = i.getInsets(WindowInsets.Type.systemBars()); v.setPadding(side, s.top + side, side, s.bottom + side); i } })
    }
}
