package app.saltpaper.shell

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.BroadcastReceiver
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.os.Build
import android.os.Bundle
import android.util.Log
import android.util.SizeF
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.widget.RemoteViews
import androidx.compose.remote.core.RcPlatformServices
import androidx.compose.remote.creation.CreationDisplayInfo
import androidx.compose.remote.creation.Rc
import androidx.compose.remote.creation.actions.HostAction
import androidx.compose.remote.creation.modifiers.RecordingModifier
import androidx.compose.remote.creation.platform.AndroidxRcPlatformServices
import androidx.compose.remote.creation.profile.Profile
import androidx.compose.remote.creation.profile.WidgetsProfileWriterV6
import app.saltpaper.rust.Native
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.nio.ByteBuffer

// One kind for every size, so that a new widget gets the right room at once. The first three have the names of the first version: widgets that are already on a home screen stay.
class ClockWidget : Pictured()
class MoveWidget : Pictured()
class IconWidget : Pictured()
class BarWidget : Pictured()
class HalfWidget : Pictured()
class BigWidget : Pictured()
class TallWidget : Pictured()

open class Pictured : AppWidgetProvider() {
    private fun later(f: () -> Unit) { val r = goAsync(); Phone.work.execute { try { f() } catch (e: Throwable) { Log.w(TAG, "widget", e) } finally { r?.finish() } } }
    override fun onUpdate(c: Context, m: AppWidgetManager, ids: IntArray) = later { ids.forEach { Widgets.update(c, it) } }
    override fun onAppWidgetOptionsChanged(c: Context, m: AppWidgetManager, id: Int, o: Bundle) = later { Widgets.update(c, id) }
    override fun onDeleted(c: Context, ids: IntArray) = later { Native.ask("gone", "ids" to JSONArray(ids)); Widgets.forget(c, ids) }
}

/** The launcher tells us here that a widget asked for in the app now has a place. */
class PinnedReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        val id = i.getIntExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, 0); if (id == 0) return
        val r = goAsync()
        Phone.work.execute {
            try {
                Native.ask("place", "id" to id, "project" to i.getStringExtra("project"), "app" to i.getStringExtra("app"), "label" to i.getStringExtra("label"), "kind" to i.getStringExtra("kind")); Widgets.update(c, id)
            } catch (e: Throwable) { Log.w(TAG, "pinned", e) } finally { r?.finish() }
        }
    }
}

object Widgets {
    private val KINDS = mapOf("wide" to ClockWidget::class.java, "small" to MoveWidget::class.java, "icon" to IconWidget::class.java, "bar" to BarWidget::class.java, "half" to HalfWidget::class.java, "big" to BigWidget::class.java, "tall" to TallWidget::class.java)

    fun kind(c: Context, id: Int): String = AppWidgetManager.getInstance(c).getAppWidgetInfo(id)?.provider?.className.let { n -> KINDS.entries.find { it.value.name == n }?.key ?: "wide" }

    /** The phone asks the user where it should go. False = this launcher can't do that. */
    fun pin(c: Context, kind: String, project: String, app: String, label: String): Boolean {
        val m = AppWidgetManager.getInstance(c); if (!m.isRequestPinAppWidgetSupported) return false
        val i = Intent(c, PinnedReceiver::class.java).putExtra("project", project).putExtra("app", app).putExtra("label", label).putExtra("kind", kind)
        val done = PendingIntent.getBroadcast(c, (System.nanoTime() and 0xFFFFFF).toInt(), i, PendingIntent.FLAG_MUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        return m.requestPinAppWidget(ComponentName(c, KINDS[kind] ?: ClockWidget::class.java), look(c, project), done)
    }
    /** What the phone's question shows: the design itself and not the picture that stands for its size. */
    private fun look(c: Context, project: String): Bundle? {
        val p = runCatching { BitmapFactory.decodeFile(Native.slip("thumb", "id" to project)["path"] as String) }.getOrNull() ?: return null
        val k = minOf(1f, 480f / maxOf(p.width, p.height))
        val b = if (k < 1f) Bitmap.createScaledBitmap(p, (p.width * k).toInt().coerceAtLeast(1), (p.height * k).toInt().coerceAtLeast(1), true) else p
        val v = RemoteViews(c.packageName, R.layout.w_one); v.setImageViewBitmap(R.id.pic, b)
        return Bundle().apply { putParcelable(AppWidgetManager.EXTRA_APPWIDGET_PREVIEW, v) }
    }

    fun sizes(c: Context, id: Int): List<SizeF> {
        val o = AppWidgetManager.getInstance(c).getAppWidgetOptions(id)
        @Suppress("DEPRECATION") return o.getParcelableArrayList<SizeF>(AppWidgetManager.OPTION_APPWIDGET_SIZES)?.takeIf { it.isNotEmpty() }?.distinct()?.take(4)
            ?: listOf(SizeF(o.getInt(AppWidgetManager.OPTION_APPWIDGET_MIN_WIDTH, 180).toFloat(), o.getInt(AppWidgetManager.OPTION_APPWIDGET_MAX_HEIGHT, 180).toFloat()))
    }

    /** After a design changed: every widget that shows it ("" = all of them). */
    fun changed(c: Context, project: String) { val a = Native.list("showing", "project" to project); for (i in 0 until a.length()) one(c, a.getInt(i)) }
    private fun one(c: Context, id: Int) = try { update(c, id) } catch (e: Exception) { Log.w(TAG, "widget $id", e) }

    // which widgets show something that changes by itself, and the mark of what they show now
    private fun kept(c: Context) = c.getSharedPreferences("widgets", Context.MODE_PRIVATE)
    private fun living(c: Context): Set<String> = kept(c).getStringSet("live", emptySet())!!
    private fun live(c: Context, all: Set<String>) {
        if (all == living(c)) return
        kept(c).edit().putStringSet("live", all).apply(); Watch.widgets(c, all.isNotEmpty())
    }
    fun forget(c: Context, ids: IntArray) { kept(c).edit().apply { ids.forEach { remove("mark$it") } }.apply(); live(c, living(c) - ids.map { it.toString() }.toSet()) }
    /** Something may have changed: only widgets that would look different are made anew. */
    fun lives(c: Context) {
        val all = living(c); if (all.isEmpty()) return
        val here = KINDS.values.flatMap { AppWidgetManager.getInstance(c).getAppWidgetIds(ComponentName(c, it)).toList() }.toSet(); val plays = Moving.works()
        for (i in all) {
            val id = i.toInt(); if (id !in here) { forget(c, intArrayOf(id)); continue }
            val mark = runCatching { (Native.ask("mark", "id" to id, "kind" to kind(c, id), "plays" to plays) as Number).toLong() }.getOrDefault(-1L)
            if (mark != kept(c).getLong("mark$id", 0)) one(c, id)
        }
    }

    /** All pictures of one widget together may have this many dots. Android refuses a widget with more than one and a half screens of them. */
    private fun room(c: Context): Float { val (w, h) = Phone.screen(c); return w * h * 1.2f }

    /** Rust says what is on the widget, here it is put together. Not for the main thread. */
    fun update(c: Context, id: Int) {
        val plays = Moving.works(); val m = AppWidgetManager.getInstance(c); if (m.getAppWidgetInfo(id) == null) return
        val sizes = JSONArray(sizes(c, id).map { JSONArray(listOf(it.width.toDouble(), it.height.toDouble())) })
        // drawing programs travel to the home screen in one message, which has to stay small: they get coarser until they fit
        for (fine in if (plays) doubleArrayOf(1.0, 0.7, 0.5, 0.35, 0.25) else doubleArrayOf(1.0)) {
            val plan = Native.slip("widget", "id" to id, "kind" to kind(c, id), "sizes" to sizes, "density" to c.resources.displayMetrics.density.toDouble(), "most" to room(c).toDouble(), "plays" to plays, "fine" to fine)
            try {
                val v = Put(c, id, plan).all() ?: continue
                m.updateAppWidget(id, v); kept(c).edit().putLong("mark$id", plan.optLong("mark")).apply(); live(c, if (plan.optBoolean("lives")) living(c) + "$id" else living(c) - "$id"); if (plan.optBoolean("lives")) Watch.sure(c); return
            } finally { Native.ask("done", "key" to plan.getInt("key")) }
        }
        Log.w(TAG, "widget $id is too large")
    }
}

/** Puts one widget together after the plan from Rust. */
private class Put(val c: Context, val id: Int, val plan: JSONObject) {
    private val dp = TypedValue.COMPLEX_UNIT_DIP; private val pics = HashMap<Int, Bitmap>()
    fun pic(n: Int): Bitmap = pics.getOrPut(n) {
        val s = plan.getJSONArray("pics").getJSONArray(n); val w = s.getInt(0); val h = s.getInt(1); val b = ByteBuffer.allocateDirect(w * h * 4)
        check(Native.pixels(plan.getInt("key"), n, b)) { "picture $n" }; Native.drawn(3); Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888).apply { copyPixelsFromBuffer(b) }
    }
    private fun views(layout: Int) = RemoteViews(c.packageName, layout)

    /** What happens at each place; the first is the widget as a whole and may do nothing. */
    private val taps: List<PendingIntent?> = plan.getJSONArray("taps").let { a -> List(a.length()) { n -> a.optJSONObject(n)?.let { Tap(c, id).at(n, it) } } }

    /** null = too large as it is */
    fun all(): RemoteViews? {
        val a = plan.getJSONArray("views"); val out = LinkedHashMap<SizeF, RemoteViews>(); var bytes = 0
        for (i in 0 until a.length()) {
            val v = a.getJSONObject(i); val s = SizeF(v.getDouble("w").toFloat(), v.getDouble("h").toFloat())
            out[s] = when {
                v.has("play") -> { val b = Moving(c, ::pic).program(plan.optString("name"), v.getJSONArray("play"), v.getJSONArray("taps"), s); bytes += b.size; Moving.show(b, taps) }
                v.has("icon") -> icon(v.getJSONArray("icon"))
                v.has("film") -> film(v)
                else -> page(v)
            }.also { r -> if (!v.has("play")) taps[0]?.let { r.setOnClickPendingIntent(R.id.root, it) } }
        }
        if (bytes > 400_000) return null
        return if (out.size == 1) out.values.first() else RemoteViews(out)
    }

    private fun icon(i: JSONArray): RemoteViews {
        val r = views(R.layout.w_icon); val label = plan.optString("label")
        r.setViewLayoutHeight(R.id.pic, i.getDouble(2).toFloat(), dp); r.setImageViewBitmap(R.id.pic, pic(i.getInt(0)))
        r.setTextViewText(R.id.label, label); r.setViewVisibility(R.id.label, if (label.isEmpty()) View.GONE else View.VISIBLE); r.setContentDescription(R.id.pic, label); return r
    }
    /** For older phones: a few pictures that the launcher turns like pages. */
    private fun film(v: JSONObject): RemoteViews {
        val r = views(R.layout.w_film); val f = v.getJSONArray("film"); r.removeAllViews(R.id.film)
        for (i in 0 until f.length()) r.addView(R.id.film, views(R.layout.w_one).apply { setImageViewBitmap(R.id.pic, pic(f.getInt(i))) })
        r.setInt(R.id.film, "setFlipInterval", v.getInt("every")); return r
    }
    /** Pictures and the phone's own clock texts from the back to the front. Such a clock stays right without waking the app. */
    private fun page(all: JSONObject): RemoteViews {
        val parts = all.getJSONArray("parts"); val r = views(R.layout.w_root); r.removeAllViews(R.id.root); r.setContentDescription(R.id.root, plan.optString("name"))
        fun put(v: RemoteViews, at: Int, x: Float, y: Float, w: Float, h: Float) {
            v.setViewLayoutWidth(at, w, dp); v.setViewLayoutHeight(at, h, dp); v.setViewLayoutMargin(at, RemoteViews.MARGIN_LEFT, x, dp); v.setViewLayoutMargin(at, RemoteViews.MARGIN_TOP, y, dp); r.addView(R.id.root, v)
        }
        for (i in 0 until parts.length()) {
            val p = parts.getJSONObject(i)
            fun n(k: String, d: Double = 0.0) = p.optDouble(k, d).toFloat()
            val time = p.has("time"); val at = if (time) R.id.time else R.id.pic
            val v = views(if (!time) R.layout.w_pic else when { n("weight") >= 650 -> R.layout.w_time7; n("weight") >= 550 -> R.layout.w_time6; n("weight") >= 450 -> R.layout.w_time5; else -> R.layout.w_time4 })
            if (time) {
                val f = p.getString("time"); v.setCharSequence(at, "setFormat24Hour", f); v.setCharSequence(at, "setFormat12Hour", f); p.optString("zone").let { if (it.isNotEmpty()) v.setString(at, "setTimeZone", it) }
                v.setTextViewTextSize(at, dp, n("size")); v.setTextColor(at, p.getInt("c")); v.setFloat(at, "setAlpha", n("o", 1.0)); if (n("r") != 0f) v.setFloat(at, "setRotation", n("r"))
                v.setInt(at, "setGravity", Gravity.CENTER_VERTICAL or when (p.optString("align")) { "left" -> Gravity.LEFT; "right" -> Gravity.RIGHT; else -> Gravity.CENTER_HORIZONTAL })
            } else v.setImageViewBitmap(at, pic(p.getInt("pic")))
            put(v, at, n("x"), n("y"), n("w"), n("h"))
        }
        val t = all.optJSONArray("taps") ?: JSONArray()
        for (i in 0 until t.length()) {
            val a = t.getJSONArray(i); val (x, y, w, h) = List(4) { a.getDouble(it + 1).toFloat() }
            put(views(R.layout.w_tap).apply { setOnClickPendingIntent(R.id.tap, taps[a.getInt(0)]) }, R.id.tap, x, y, w, h)
        }
        return r
    }
}

/** A widget that goes by itself: the phone gets a small drawing program (Remote Compose), so the app can sleep. The program's lines come from Rust, here they are written in the phone's own language. */
class Moving(private val c: Context, private val pic: (Int) -> Bitmap) {
    private val names = HashMap<String, Float>(); private val ids = HashMap<Int, Int>()

    fun program(name: String, ops: JSONArray, taps: JSONArray, s: SizeF): ByteArray {
        val m = c.resources.displayMetrics
        val w = SMALL.create(CreationDisplayInfo(maxOf(1, (s.width * m.density).toInt()), maxOf(1, (s.height * m.density).toInt()), m.densityDpi), name)
        // a number, the name of one, or a small sum: values first, then what is done with them
        fun word(x: Any): Float = if (x is Number) x.toFloat() else (x as String).let { if (it[0] == '@') names.getValue(it.drop(1)) else WORDS.getValue(it) }
        fun v(x: Any): Float = if (x is JSONArray) w.floatExpression(*FloatArray(x.length()) { word(x.get(it)) }) else word(x)
        fun id(n: Int) = ids.getOrPut(n) { w.addBitmap(pic(n)) }
        fun draw() {
            // The player counts its minutes from when the phone was started, so alone it would show a new minute almost a minute late. Looking every second puts that right.
            if ("\"MINS\"" in ops.toString()) w.floatExpression(Rc.Time.TIME_IN_SEC, 0f, Rc.FloatExpression.MUL)
            for (i in 0 until ops.length()) {
                val o = ops.getJSONArray(i); fun f(n: Int) = v(o.get(n))
                when (o.getString(0)) {
                    "let" -> names[o.getString(1)] = f(2)
                    "arr" -> names[o.getString(1)] = o.getJSONArray(2).let { a -> w.addFloatArray(FloatArray(a.length()) { a.getDouble(it).toFloat() }) }
                    "pic" -> w.drawBitmap(id(o.getInt(1)), f(2), f(3), f(4), f(5), "")
                    "part" -> w.drawScaledBitmap(id(o.getInt(1)), f(2), f(3), f(4), f(5), f(6), f(7), f(8), f(9), Rc.ImageScale.FILL_BOUNDS, 1f, "")
                    "save" -> w.save()
                    "restore" -> w.restore()
                    "move" -> w.translate(f(1), f(2))
                    "turn" -> w.rotate(f(1))
                    "size" -> w.scale(f(1), f(2))
                    "see" -> w.rcPaint.setAlpha(f(1)).commit()
                    // the colour of the next outline, how much of it one sees, and how wide its line is (0 = filled); alone: as before
                    "ink" -> if (o.length() == 1) w.rcPaint.setStyle(FILL).setColor(BLACK).commit() else {
                        val line = o.getDouble(3).toFloat(); w.rcPaint.setAntiAlias(true).setColor(o.getInt(1)).setAlpha(f(2)).setStyle(if (line > 0) LINE else FILL).apply { if (line > 0) setStrokeWidth(line).setStrokeCap(ROUND) }.commit()
                    }
                    "rect" -> w.drawRoundRect(f(1), f(2), f(3), f(4), f(5), f(5))
                    "oval" -> w.drawOval(f(1), f(2), f(3), f(4))
                    "arc" -> w.drawArc(f(1), f(2), f(3), f(4), f(5), f(6))
                    // the name under an icon, in the phone's own letters, with a soft shadow like the names beside it
                    "say" -> { val size = f(4); for ((d, col) in listOf(0.09f to 0x59000000, 0f to WHITE)) { w.rcPaint.setTextSize(size).setColor(col).commit(); w.drawTextAnchored(o.getString(1), f(2), f(3) + size * d, 0f, 0f, 0) }; w.rcPaint.setColor(BLACK).commit() }
                }
            }
        }
        w.root { w.box(RecordingModifier().fillMaxSize(), START, TOP) {
            w.canvas(RecordingModifier().fillMaxSize()) { draw() }
            for (i in 0 until taps.length()) {
                val t = taps.getJSONArray(i); val (x, y, tw, th) = List(4) { t.getDouble(it + 1).toFloat() }
                w.box(RecordingModifier().offset(x, y).size(tw.toInt(), th.toInt()).onClick(HostAction(TAP + t.getInt(0))))
            }
        } }
        return w.encodeToByteArray()
    }

    companion object {
        private const val TAP = 1; private const val FILL = 0; private const val LINE = 1; private const val ROUND = 1; private const val START = 1; private const val TOP = 4
        private const val BLACK = 0xFF000000.toInt(); private const val WHITE = -1
        private val WORDS = mapOf(
            "SEC" to Rc.Time.CONTINUOUS_SEC, "SECS" to Rc.Time.TIME_IN_SEC, "MINS" to Rc.Time.TIME_IN_MIN, "WDAY" to Rc.Time.WEEK_DAY, "DAY" to Rc.Time.DAY_OF_MONTH, "MONTH" to Rc.Time.CALENDAR_MONTH,
            "MOD" to Rc.FloatExpression.MOD, "SUB" to Rc.FloatExpression.SUB, "ABS" to Rc.FloatExpression.ABS, "DIV" to Rc.FloatExpression.DIV,
            "MUL" to Rc.FloatExpression.MUL, "ADD" to Rc.FloatExpression.ADD, "FLOOR" to Rc.FloatExpression.FLOOR, "MIN" to Rc.FloatExpression.MIN, "SPLINE" to Rc.FloatExpression.A_SPLINE,
        )
        /** Pictures travel as WebP: drawn ones without any loss, photos nearly so. That is a fraction of what PNG needs, and the phone reads both the same way. */
        private val SMALL = AndroidxRcPlatformServices().let { all ->
            Profile(6, 0, object : RcPlatformServices by all { override fun imageToByteArray(i: Any): ByteArray? = (i as? Bitmap)?.let(::packed) ?: all.imageToByteArray(i) }) { info, p, _ -> WidgetsProfileWriterV6(info, null, p) }
        }
        private fun packed(b: Bitmap): ByteArray {
            fun to(f: Bitmap.CompressFormat, q: Int) = ByteArrayOutputStream().also { check(b.compress(f, q, it)) }.toByteArray()
            val whole = to(Bitmap.CompressFormat.WEBP_LOSSLESS, 40); return if (whole.size < 30_000 || whole.size < b.width * b.height / 3) whole else to(Bitmap.CompressFormat.WEBP_LOSSY, 88)
        }
        fun works() = Build.VERSION.SDK_INT >= 35 && runCatching { RemoteViews.DrawInstructions.getSupportedVersion() >= 6 }.getOrDefault(false)
        fun show(b: ByteArray, taps: List<PendingIntent?>) = RemoteViews(RemoteViews.DrawInstructions.Builder(listOf(b)).build()).apply { taps.forEachIndexed { n, t -> if (t != null) setOnClickPendingIntent(TAP + n, t) } }
    }
}
