package app.saltpaper.shell

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.BroadcastReceiver
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.os.Build
import android.os.Bundle
import android.provider.AlarmClock
import android.util.Log
import android.util.SizeF
import android.util.TypedValue
import android.view.View
import android.widget.RemoteViews
import androidx.compose.remote.creation.CreationDisplayInfo
import androidx.compose.remote.creation.Rc
import androidx.compose.remote.creation.actions.HostAction
import androidx.compose.remote.creation.modifiers.RecordingModifier
import androidx.compose.remote.creation.profile.RcPlatformProfiles
import java.io.File
import kotlin.concurrent.thread
import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.max
import kotlin.math.min
import kotlin.math.sqrt

class ClockWidget : Pictured()
class IconWidget : Pictured()
class MoveWidget : Pictured()

open class Pictured : AppWidgetProvider() {
    private fun later(f: () -> Unit) { val r = goAsync(); thread { try { f() } catch (e: Throwable) { Log.w("Saltpaper", "widget", e) } finally { r?.finish() } } }
    override fun onUpdate(c: Context, m: AppWidgetManager, ids: IntArray) = later { ids.forEach { Widgets.update(c, it) } }
    override fun onAppWidgetOptionsChanged(c: Context, m: AppWidgetManager, id: Int, o: Bundle) = later { Widgets.update(c, id) }
    override fun onDeleted(c: Context, ids: IntArray) { ids.forEach { State.widgets.remove(it) }; State.save() }
}

/** The launcher tells us here that a widget asked for in the app now has a place. */
class PinnedReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        val id = i.getIntExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, 0); if (id == 0) return
        State.widgets[id] = State.Widget(i.getStringExtra("project") ?: "", i.getStringExtra("app") ?: "", i.getStringExtra("label") ?: ""); State.save()
        val r = goAsync(); thread { try { Widgets.update(c, id) } catch (e: Throwable) { Log.w("Saltpaper", "pinned", e) } finally { r?.finish() } }
    }
}

object Widgets {
    private val CLASS = mapOf("clock" to ClockWidget::class.java, "icon" to IconWidget::class.java, "move" to MoveWidget::class.java)
    /** the design a widget starts with */
    val FIRST = mapOf("clock" to "clock", "icon" to "coral", "move" to "sway")

    fun kind(c: Context, id: Int): String = AppWidgetManager.getInstance(c).getAppWidgetInfo(id)?.provider?.className.let { n -> CLASS.entries.find { it.value.name == n }?.key ?: "clock" }

    fun pin(c: Context, kind: String, project: String, app: String = "", label: String = ""): Boolean {
        val m = AppWidgetManager.getInstance(c); if (!m.isRequestPinAppWidgetSupported) return false
        val done = PendingIntent.getBroadcast(c, (System.nanoTime() and 0xFFFFFF).toInt(), Intent(c, PinnedReceiver::class.java).putExtra("project", project).putExtra("app", app).putExtra("label", label), PendingIntent.FLAG_MUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        return m.requestPinAppWidget(ComponentName(c, CLASS[kind]!!), null, done)
    }

    /** After a design changed: refresh every widget that shows it. */
    fun changed(c: Context, project: String) { for ((id, w) in State.widgets.toMap()) if (w.project == project) update(c, id) }

    fun update(c: Context, id: Int) {
        val m = AppWidgetManager.getInstance(c); val kind = kind(c, id)
        val w = State.widgets[id] ?: State.Widget("")
        val project = w.project.takeIf { Store.has(it) } ?: FIRST[kind]!!.takeIf { Store.has(it) } ?: Store.all().firstOrNull { it.kind != "paper" }?.id ?: return
        val doc = Store.load(project); val dir = Store.dir(project); val o = m.getAppWidgetOptions(id)
        @Suppress("DEPRECATION") val sizes = o.getParcelableArrayList<SizeF>(AppWidgetManager.OPTION_APPWIDGET_SIZES)?.takeIf { it.isNotEmpty() }?.distinct()
            ?: listOf(SizeF(o.getInt(AppWidgetManager.OPTION_APPWIDGET_MIN_WIDTH, 180).toFloat(), o.getInt(AppWidgetManager.OPTION_APPWIDGET_MAX_HEIGHT, 180).toFloat()))
        val open = PendingIntent.getActivity(c, id, c.packageManager.getLaunchIntentForPackage(c.packageName)!!.putExtra("open", project), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        val all = sizes.take(4); val most = room() / all.size
        val views = if (kind == "move") Moving.views(c, doc, dir, all, open) else all.associateWith { s -> if (kind == "icon") icon(c, id, w, doc, dir, s, most) else clock(c, id, doc, dir, s, most) }
        m.updateAppWidget(id, if (views.size == 1) views.values.first() else RemoteViews(views))
    }

    /** All pictures of one widget together may have this many dots. Android refuses a widget with more than one and a half screens of them. */
    fun room(): Float { val (w, h) = Make.screen(); return w * h * 1.2f }

    private fun shot(c: Context, doc: Doc, dir: File, k: Float, most: Float): Bitmap? {
        val d = c.resources.displayMetrics.density; val w = doc.w * k * d; val h = doc.h * k * d; val f = min(1f, sqrt(most / (w * h)))
        return Shell.engine.picture(dir, doc.text(), max(1, (w * f).toInt()), max(1, (h * f).toInt()))
    }

    /** Our picture behind, the phone's own clock text in front: it stays right without waking the app. */
    private fun clock(c: Context, id: Int, doc: Doc, dir: File, s: SizeF, most: Float): RemoteViews {
        val r = RemoteViews(c.packageName, R.layout.w_page); val k = min(s.width / doc.w, s.height / doc.h)
        val still = Doc.parse(doc.text()); val live = still.layers.filter { it.on && it.live.isNotEmpty() }.take(3); still.layers.removeAll(live.toSet())
        shot(c, still, dir, k, most)?.let { r.setImageViewBitmap(R.id.pic, it) }
        val ox = (s.width - doc.w * k) / 2; val oy = (s.height - doc.h * k) / 2; val dp = TypedValue.COMPLEX_UNIT_DIP
        listOf(R.id.t1, R.id.t2, R.id.t3).forEachIndexed { i, v ->
            val l = live.getOrNull(i); r.setViewVisibility(v, if (l == null) View.GONE else View.VISIBLE); if (l == null) return@forEachIndexed
            val p = l.place(0); val size = l.size * p.sy * k; val w = min(p.x, doc.w - p.x) * 2 * k; val h = size * 1.6f
            r.setViewLayoutWidth(v, w, dp); r.setViewLayoutHeight(v, h, dp)
            r.setViewLayoutMargin(v, RemoteViews.MARGIN_LEFT, ox + p.x * k - w / 2, dp); r.setViewLayoutMargin(v, RemoteViews.MARGIN_TOP, oy + p.y * k - h / 2, dp)
            r.setTextViewTextSize(v, dp, size); r.setTextColor(v, l.fill); r.setCharSequence(v, "setFormat24Hour", l.live); r.setCharSequence(v, "setFormat12Hour", l.live); r.setFloat(v, "setAlpha", p.o)
        }
        r.setOnClickPendingIntent(R.id.root, PendingIntent.getActivity(c, id, Intent(AlarmClock.ACTION_SHOW_ALARMS), PendingIntent.FLAG_IMMUTABLE)); return r
    }

    private fun icon(c: Context, id: Int, w: State.Widget, doc: Doc, dir: File, s: SizeF, most: Float): RemoteViews {
        val r = RemoteViews(c.packageName, R.layout.w_icon); val label = w.label.isNotEmpty()
        // in one cell it is as big as the icons beside it; a widget pulled larger shows a larger picture
        val side = if (s.width < 110f && s.height < 130f) 56f else 9999f; val room = s.height - if (label) 22f else 0f
        val k = min(min(s.width / doc.w, room / doc.h), side / max(doc.w, doc.h)); r.setViewLayoutHeight(R.id.pic, doc.h * k, TypedValue.COMPLEX_UNIT_DIP)
        shot(c, doc, dir, k, most)?.let { r.setImageViewBitmap(R.id.pic, it) }
        r.setTextViewText(R.id.label, w.label); r.setViewVisibility(R.id.label, if (label) View.VISIBLE else View.GONE); r.setContentDescription(R.id.pic, w.label)
        val go = c.packageManager.getLaunchIntentForPackage(w.app) ?: Intent(c, WidgetSetup::class.java).putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, id)
        r.setOnClickPendingIntent(R.id.root, PendingIntent.getActivity(c, id, go.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)); return r
    }
}

/** A widget that moves by itself: the design is handed to the phone as a small drawing program (Remote Compose), so the app can sleep. */
object Moving {
    fun works() = Build.VERSION.SDK_INT >= 35 && runCatching { RemoteViews.DrawInstructions.getSupportedVersion() >= 6 }.getOrDefault(false)

    private const val TAP = 1

    fun views(c: Context, doc: Doc, dir: File, sizes: List<SizeF>, open: PendingIntent): Map<SizeF, RemoteViews> {
        // the programs travel to the home screen in one message, which has to stay small: photos get coarser until they fit
        if (works()) try {
            for (fine in floatArrayOf(1f, 0.7f, 0.5f, 0.35f, 0.25f)) {
                val all = sizes.associateWith { program(c, doc, dir, it, fine) }
                if (all.values.sumOf { it.size } < 400_000) return all.mapValues { (_, b) -> RemoteViews(RemoteViews.DrawInstructions.Builder(listOf(b)).build()).apply { setOnClickPendingIntent(TAP, open) } }
            }
        } catch (e: Exception) { Log.w("Saltpaper", "moving", e) }
        return sizes.associateWith { flip(c, doc, dir, it, open, Widgets.room() / sizes.size) }
    }

    /** For older phones: a few pictures that the launcher turns like pages. */
    private fun flip(c: Context, doc: Doc, dir: File, s: SizeF, open: PendingIntent, most: Float): RemoteViews {
        val r = RemoteViews(c.packageName, R.layout.w_film); r.removeAllViews(R.id.film)
        val d = c.resources.displayMetrics.density; val k = min(s.width / doc.w, s.height / doc.h) * d; val n = 16; val text = doc.text()
        val f = min(min(1f, 260f / (doc.w * k)), sqrt(most / n / (doc.w * k * doc.h * k)))
        for (i in 0 until n) { val v = RemoteViews(c.packageName, R.layout.w_one); Shell.engine.picture(dir, text, max(1, (doc.w * k * f).toInt()), max(1, (doc.h * k * f).toInt()), doc.dur.toLong() * i / n)?.let { v.setImageViewBitmap(R.id.pic, it) }; r.addView(R.id.film, v) }
        r.setInt(R.id.film, "setFlipInterval", max(60, doc.dur / n)); r.setOnClickPendingIntent(R.id.root, open); return r
    }

    private const val STEPS = 48

    fun program(c: Context, doc: Doc, dir: File, s: SizeF, fine: Float = 1f): ByteArray {
        val m = c.resources.displayMetrics; val pw = max(1, (s.width * m.density).toInt()); val ph = max(1, (s.height * m.density).toInt())
        val k = min(pw / doc.w, ph / doc.h); val ox = (pw - doc.w * k) / 2; val oy = (ph - doc.h * k) / 2
        val w = RcPlatformProfiles.WIDGETS_V6.create(CreationDisplayInfo(pw, ph, m.densityDpi), doc.name)
        val shots = ArrayList<Triple<Any, Layer?, Int>>()                                   // picture, moving layer, pictures in the strip
        val pile = ArrayList<Layer>(); var first = true
        fun one(layers: List<Layer>, bg: List<Int>, pageW: Float, pageH: Float, scale: Float, ms: Long = 0): Bitmap? {
            val d = Doc(doc.name, doc.kind, pageW, pageH); d.bg = bg; d.dur = doc.dur; d.loop = doc.loop; d.layers += layers
            return Shell.engine.picture(dir, d.text(), max(1, ceil(pageW * scale).toInt()), max(1, ceil(pageH * scale).toInt()), ms)
        }
        fun flush() { if (pile.isNotEmpty() || first && doc.bg.any { it ushr 24 > 0 }) one(pile, if (first) doc.bg else listOf(0), doc.w, doc.h, k * fine)?.let { shots += Triple(it, null, 1) }; pile.clear(); first = false }
        for (l in doc.layers) {
            if (!l.on) continue
            if (!l.moves()) { pile += l; continue }
            flush()
            val look = l.type == "model" || l.frames.size > 1
            val big = max(abs(l.sx), abs(l.sy)).let { b -> max(b, listOf("sx", "sy").maxOf { p -> l.keys[p]?.maxOf { abs(it.v) } ?: 0f }) }
            val own = Layer.read(l.json()).apply { x = w0() / 2; y = h0() / 2; sx = 1f; sy = 1f; r = 0f; o = 1f; for (p in listOf("x", "y", "sx", "sy", "r", "o")) keys.remove(p) }
            if (!look) { one(listOf(own), listOf(0), l.w, l.h, k * big * fine)?.let { shots += Triple(it, l, 1) }; continue }
            val n = 24; val cell = min(k * big, 220f / max(l.w, l.h)) * fine; val cw = ceil(l.w * cell).toInt(); val ch = ceil(l.h * cell).toInt()
            val strip = Bitmap.createBitmap(cw * 6, ch * 4, Bitmap.Config.ARGB_8888); val cv = android.graphics.Canvas(strip)
            for (i in 0 until n) one(listOf(own), listOf(0), l.w, l.h, cell, doc.dur.toLong() * i / n)?.let { cv.drawBitmap(it.copy(Bitmap.Config.ARGB_8888, false), (i % 6) * cw.toFloat(), (i / 6) * ch.toFloat(), null) }
            shots += Triple(strip, l, n)
        }
        flush()
        w.root { w.canvas(RecordingModifier().fillMaxSize().onClick(HostAction(TAP))) {
            val e = Rc.FloatExpression.MOD
            val sec = doc.dur / 1000f
            // 0..1 through the loop; there and back runs twice as long
            val turn = if (doc.loop == "swing") w.floatExpression(Rc.Time.CONTINUOUS_SEC, sec * 2, e, sec, Rc.FloatExpression.SUB, Rc.FloatExpression.ABS, sec, Rc.FloatExpression.DIV, -1f, Rc.FloatExpression.MUL, 1f, Rc.FloatExpression.ADD)
                else w.floatExpression(Rc.Time.CONTINUOUS_SEC, sec, e, sec, Rc.FloatExpression.DIV)
            for ((pic, l, n) in shots) {
                val b = pic as Bitmap; val id = w.addBitmap(b)
                if (l == null) { w.drawBitmap(id, ox, oy, ox + doc.w * k, oy + doc.h * k, ""); continue }
                fun v(p: String, f: (Float) -> Float): Float {
                    val key = l.keys[p]; if (key == null || key.size < 2) return f(l.value(p, 0))
                    val a = w.addFloatArray(FloatArray(STEPS + 1) { f(l.value(p, doc.dur * it / STEPS)) })
                    return w.floatExpression(a, turn, Rc.FloatExpression.A_SPLINE)
                }
                w.save()
                w.translate(v("x") { ox + it * k }, v("y") { oy + it * k }); w.rotate(v("r") { it }); w.scale(v("sx") { it }, v("sy") { it })
                val hw = l.w * k / 2; val hh = l.h * k / 2
                if (l.keys["o"].let { it != null && it.size > 1 } || l.o < 1f) w.rcPaint.setAlpha(v("o") { it.coerceIn(0f, 1f) }).commit()
                if (n == 1) w.drawBitmap(id, -hw, -hh, hw, hh, "")
                else {
                    val at = w.floatExpression(turn, n.toFloat(), Rc.FloatExpression.MUL, Rc.FloatExpression.FLOOR, n - 1f, Rc.FloatExpression.MIN); val cw = b.width / 6f; val ch = b.height / 4f
                    val x0 = w.floatExpression(at, 6f, e, cw, Rc.FloatExpression.MUL); val y0 = w.floatExpression(at, 6f, Rc.FloatExpression.DIV, Rc.FloatExpression.FLOOR, ch, Rc.FloatExpression.MUL)
                    w.drawScaledBitmap(id, x0, y0, w.floatExpression(x0, cw, Rc.FloatExpression.ADD), w.floatExpression(y0, ch, Rc.FloatExpression.ADD), -hw, -hh, hw, hh, Rc.ImageScale.FILL_BOUNDS, 1f, "")
                }
                if (l.keys["o"].let { it != null && it.size > 1 } || l.o < 1f) w.rcPaint.setAlpha(1f).commit()
                w.restore()
            }
        } }
        return w.encodeToByteArray()
    }
    private fun Layer.w0() = w
    private fun Layer.h0() = h
}
