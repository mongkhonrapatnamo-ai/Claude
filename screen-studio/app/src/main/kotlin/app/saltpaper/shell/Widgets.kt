package app.saltpaper.shell

import android.app.PendingIntent
import android.app.job.JobInfo
import android.app.job.JobParameters
import android.app.job.JobScheduler
import android.app.job.JobService
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.BroadcastReceiver
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.AlarmClock
import android.provider.CalendarContract
import android.provider.MediaStore
import android.util.Log
import android.util.SizeF
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.widget.RemoteViews
import androidx.compose.remote.creation.CreationDisplayInfo
import androidx.compose.remote.creation.Rc
import androidx.compose.remote.creation.actions.HostAction
import androidx.compose.remote.creation.modifiers.RecordingModifier
import androidx.compose.remote.creation.profile.RcPlatformProfiles
import app.saltpaper.rust.MainActivity
import app.saltpaper.rust.Native
import org.json.JSONArray
import org.json.JSONObject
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

/** Widgets that show the battery and the like are looked at again now and then, also while the app sleeps. */
class WidgetJob : JobService() {
    override fun onStartJob(p: JobParameters): Boolean { Phone.later { try { Native.tell(Phone.facts(this)); Widgets.lives(this) } finally { jobFinished(p, false) } }; return true }
    override fun onStopJob(p: JobParameters) = false
}

object Widgets {
    private val KINDS = mapOf("wide" to ClockWidget::class.java, "small" to MoveWidget::class.java, "icon" to IconWidget::class.java, "bar" to BarWidget::class.java, "half" to HalfWidget::class.java, "big" to BigWidget::class.java, "tall" to TallWidget::class.java)

    fun kind(c: Context, id: Int): String = AppWidgetManager.getInstance(c).getAppWidgetInfo(id)?.provider?.className.let { n -> KINDS.entries.find { it.value.name == n }?.key ?: "wide" }

    /** The phone asks the user where it should go. False = this launcher can't do that. */
    fun pin(c: Context, kind: String, project: String, app: String, label: String): Boolean {
        val m = AppWidgetManager.getInstance(c); if (!m.isRequestPinAppWidgetSupported) return false
        val i = Intent(c, PinnedReceiver::class.java).putExtra("project", project).putExtra("app", app).putExtra("label", label).putExtra("kind", kind)
        val done = PendingIntent.getBroadcast(c, (System.nanoTime() and 0xFFFFFF).toInt(), i, PendingIntent.FLAG_MUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        return m.requestPinAppWidget(ComponentName(c, KINDS[kind] ?: ClockWidget::class.java), null, done)
    }

    fun sizes(c: Context, id: Int): List<SizeF> {
        val o = AppWidgetManager.getInstance(c).getAppWidgetOptions(id)
        @Suppress("DEPRECATION") return o.getParcelableArrayList<SizeF>(AppWidgetManager.OPTION_APPWIDGET_SIZES)?.takeIf { it.isNotEmpty() }?.distinct()?.take(4)
            ?: listOf(SizeF(o.getInt(AppWidgetManager.OPTION_APPWIDGET_MIN_WIDTH, 180).toFloat(), o.getInt(AppWidgetManager.OPTION_APPWIDGET_MAX_HEIGHT, 180).toFloat()))
    }

    /** After a design changed: every widget that shows it ("" = all of them). */
    fun changed(c: Context, project: String) { val a = Native.list("showing", "project" to project); for (i in 0 until a.length()) one(c, a.getInt(i)) }
    private fun one(c: Context, id: Int) = try { update(c, id) } catch (e: Exception) { Log.w(TAG, "widget $id", e) }

    // which widgets show something that changes by itself
    private fun kept(c: Context) = c.getSharedPreferences("widgets", Context.MODE_PRIVATE)
    private fun living(c: Context): Set<String> = kept(c).getStringSet("live", emptySet())!!
    private fun live(c: Context, all: Set<String>) {
        if (all == living(c)) return
        kept(c).edit().putStringSet("live", all).apply(); val j = c.getSystemService(JobScheduler::class.java)
        if (all.isEmpty()) j.cancel(JOB) else if (j.getPendingJob(JOB) == null) j.schedule(JobInfo.Builder(JOB, ComponentName(c, WidgetJob::class.java)).setPeriodic(15 * 60_000L).build())
    }
    fun forget(c: Context, ids: IntArray) = live(c, living(c) - ids.map { it.toString() }.toSet())
    fun lives(c: Context) { val here = KINDS.values.flatMap { AppWidgetManager.getInstance(c).getAppWidgetIds(ComponentName(c, it)).toList() }.toSet(); for (i in living(c)) { val id = i.toInt(); if (id in here) one(c, id) else forget(c, intArrayOf(id)) } }
    private const val JOB = 7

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
                m.updateAppWidget(id, v); live(c, if (plan.optBoolean("lives")) living(c) + "$id" else living(c) - "$id"); return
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

    /** null = too large as it is */
    fun all(): RemoteViews? {
        val a = plan.getJSONArray("views"); val out = LinkedHashMap<SizeF, RemoteViews>(); var bytes = 0; val tap = go(plan.getJSONObject("tap"))
        for (i in 0 until a.length()) {
            val v = a.getJSONObject(i); val s = SizeF(v.getDouble("w").toFloat(), v.getDouble("h").toFloat())
            out[s] = when {
                v.has("play") -> { val b = Moving(c, ::pic).program(plan.optString("name"), v.getJSONArray("play"), s); bytes += b.size; Moving.show(b, tap) }
                v.has("icon") -> icon(v.getJSONArray("icon"))
                v.has("film") -> film(v)
                else -> page(v.getJSONArray("parts"))
            }.also { if (!v.has("play")) it.setOnClickPendingIntent(R.id.root, tap) }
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
    private fun page(parts: JSONArray): RemoteViews {
        val r = views(R.layout.w_root); r.removeAllViews(R.id.root); r.setContentDescription(R.id.root, plan.optString("name"))
        for (i in 0 until parts.length()) {
            val p = parts.getJSONObject(i)
            fun n(k: String, d: Double = 0.0) = p.optDouble(k, d).toFloat()
            val time = p.has("time"); val at = if (time) R.id.time else R.id.pic
            val v = views(if (!time) R.layout.w_pic else when { n("weight") >= 650 -> R.layout.w_time7; n("weight") >= 550 -> R.layout.w_time6; n("weight") >= 450 -> R.layout.w_time5; else -> R.layout.w_time4 })
            if (time) {
                val f = p.getString("time"); v.setCharSequence(at, "setFormat24Hour", f); v.setCharSequence(at, "setFormat12Hour", f)
                v.setTextViewTextSize(at, dp, n("size")); v.setTextColor(at, p.getInt("c")); v.setFloat(at, "setAlpha", n("o", 1.0)); if (n("r") != 0f) v.setFloat(at, "setRotation", n("r"))
                v.setInt(at, "setGravity", Gravity.CENTER_VERTICAL or when (p.optString("align")) { "left" -> Gravity.LEFT; "right" -> Gravity.RIGHT; else -> Gravity.CENTER_HORIZONTAL })
            } else v.setImageViewBitmap(at, pic(p.getInt("pic")))
            v.setViewLayoutWidth(at, n("w"), dp); v.setViewLayoutHeight(at, n("h"), dp); v.setViewLayoutMargin(at, RemoteViews.MARGIN_LEFT, n("x"), dp); v.setViewLayoutMargin(at, RemoteViews.MARGIN_TOP, n("y"), dp)
            r.addView(R.id.root, v)
        }
        return r
    }

    /** What happens when it is tapped. */
    private fun go(t: JSONObject): PendingIntent {
        val ours = Intent(c, MainActivity::class.java); val said = t.optString("tap")
        val i = when {
            t.has("app") -> c.packageManager.getLaunchIntentForPackage(t.getString("app")) ?: setup()
            t.has("setup") -> setup()
            t.has("alarms") || said == "alarms" -> Intent(AlarmClock.ACTION_SHOW_ALARMS)
            said == "timer" -> Intent(AlarmClock.ACTION_SHOW_TIMERS)
            said == "calendar" -> Intent(Intent.ACTION_VIEW, CalendarContract.CONTENT_URI.buildUpon().appendPath("time").appendPath("${System.currentTimeMillis()}").build())
            said == "camera" -> Intent(MediaStore.INTENT_ACTION_STILL_IMAGE_CAMERA)
            said.startsWith("app:") -> c.packageManager.getLaunchIntentForPackage(said.drop(4)) ?: ours
            said.startsWith("url:") -> Intent(Intent.ACTION_VIEW, Uri.parse(said.drop(4)))
            t.has("open") -> ours.putExtra("open", t.getString("open"))
            else -> ours
        }
        return PendingIntent.getActivity(c, id, i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
    }
    private fun setup() = Intent(c, WidgetSetup::class.java).putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, id)
}

/** A widget that moves by itself: the phone gets a small drawing program (Remote Compose), so the app can sleep. The program's lines come from Rust, here they are written in the phone's own language. */
private class Moving(private val c: Context, private val pic: (Int) -> Bitmap) {
    private val names = HashMap<String, Float>(); private val ids = HashMap<Int, Int>()

    fun program(name: String, ops: JSONArray, s: SizeF): ByteArray {
        val m = c.resources.displayMetrics
        val w = RcPlatformProfiles.WIDGETS_V6.create(CreationDisplayInfo(maxOf(1, (s.width * m.density).toInt()), maxOf(1, (s.height * m.density).toInt()), m.densityDpi), name)
        // a number, the name of one, or a small sum: values first, then what is done with them
        fun word(x: Any): Float = if (x is Number) x.toFloat() else (x as String).let { if (it[0] == '@') names.getValue(it.drop(1)) else WORDS.getValue(it) }
        fun v(x: Any): Float = if (x is JSONArray) w.floatExpression(*FloatArray(x.length()) { word(x.get(it)) }) else word(x)
        fun id(n: Int) = ids.getOrPut(n) { w.addBitmap(pic(n)) }
        w.root { w.canvas(RecordingModifier().fillMaxSize().onClick(HostAction(TAP))) {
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
                }
            }
        } }
        return w.encodeToByteArray()
    }

    companion object {
        private const val TAP = 1
        private val WORDS = mapOf(
            "SEC" to Rc.Time.CONTINUOUS_SEC, "MOD" to Rc.FloatExpression.MOD, "SUB" to Rc.FloatExpression.SUB, "ABS" to Rc.FloatExpression.ABS, "DIV" to Rc.FloatExpression.DIV,
            "MUL" to Rc.FloatExpression.MUL, "ADD" to Rc.FloatExpression.ADD, "FLOOR" to Rc.FloatExpression.FLOOR, "MIN" to Rc.FloatExpression.MIN, "SPLINE" to Rc.FloatExpression.A_SPLINE,
        )
        fun works() = Build.VERSION.SDK_INT >= 35 && runCatching { RemoteViews.DrawInstructions.getSupportedVersion() >= 6 }.getOrDefault(false)
        fun show(b: ByteArray, tap: PendingIntent) = RemoteViews(RemoteViews.DrawInstructions.Builder(listOf(b)).build()).apply { setOnClickPendingIntent(TAP, tap) }
    }
}
