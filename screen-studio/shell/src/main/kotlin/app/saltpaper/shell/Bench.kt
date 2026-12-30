package app.saltpaper.shell

import android.app.Activity
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Shader
import android.graphics.Typeface
import android.os.BatteryManager
import android.os.Bundle
import android.os.Debug
import android.os.Handler
import android.os.HandlerThread
import android.os.IBinder
import android.os.Looper
import android.os.Message
import android.os.Messenger
import android.os.PowerManager
import android.os.Process
import android.os.SystemClock
import android.util.Log
import android.view.Choreographer
import android.view.Gravity
import android.view.Surface
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import android.widget.TextView
import org.json.JSONObject
import java.io.File
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import kotlin.concurrent.thread
import kotlin.math.cos
import kotlin.math.roundToInt
import kotlin.math.sin

/** Counts pictures the same way for both prototypes. The first three seconds don't count. */
class Meter(private val seconds: Int, private val period: Double, private val each: Double = period, private val warm: Int = 3) {
    private val cost = LongArray(400 * 200); private val gap = LongArray(cost.size); private var n = 0
    private var first = 0L; private var last = 0L; private var missed = 0L; private var cpu0 = 0L; private var wall0 = 0L
    @Volatile var firstPicture = 0L; private set
    @Volatile var over = false; private set
    private val amps = ArrayList<Pair<Long, Int>>(); private var plugged = false

    /** A new picture: [at] is the time Android gave it, [took] what drawing it cost our own thread. */
    @Synchronized fun picture(at: Long, took: Long) {
        if (firstPicture == 0L) firstPicture = SystemClock.elapsedRealtime()
        if (over) return
        if (first == 0L) first = at
        if (at - first < warm * 1_000_000_000L) return
        if (wall0 == 0L) { wall0 = System.nanoTime(); cpu0 = Process.getElapsedCpuTime(); last = at; return }
        missed += (((at - last) / each).roundToInt() - 1).coerceAtLeast(0)
        if (n < cost.size) { gap[n] = at - last; cost[n++] = took }; last = at
        if (System.nanoTime() - wall0 > seconds * 1_000_000_000L) over = true
    }
    /** Some phones count what leaves the battery below zero and some above, so the plug says whether it is being charged. */
    @Synchronized fun battery(microAmps: Int, milliVolt: Int, plug: Boolean) { if (wall0 != 0L && !over && microAmps != Int.MIN_VALUE) { amps += microAmps.toLong() to milliVolt; plugged = plugged || plug } }

    @Synchronized fun result(): JSONObject {
        val wall = (System.nanoTime() - wall0) / 1e9; val c = cost.copyOf(n).also { it.sort() }; val g = gap.copyOf(n).also { it.sort() }
        fun p(q: Double, a: LongArray = c) = if (n == 0) 0.0 else a[((n - 1) * q).toInt()] / 1e6
        return JSONObject().put("pictures", n).put("missed", missed).put("perSecond", n / wall).put("p50", p(0.5)).put("p95", p(0.95)).put("p99", p(0.99)).put("gap50", p(0.5, g)).put("gap99", p(0.99, g)).put("period", period / 1e6)
            .put("cpu", (Process.getElapsedCpuTime() - cpu0) / 10.0 / wall)                    // % of one core
            .put("mA", if (amps.isEmpty()) JSONObject.NULL else amps.map { kotlin.math.abs(it.first) }.average() / (if (amps.any { kotlin.math.abs(it.first) > 20_000 }) 1000.0 else 1.0)).put("mV", if (amps.isEmpty()) 0 else amps.map { it.second }.average())
            .put("discharging", amps.isNotEmpty() && !plugged)
    }
}

/** Plays a project on a surface from its own thread: for measuring and for side by side. */
class Runner(private val meter: Meter? = null, private var perSecond: Int = 0) {
    private val t = HandlerThread("draw", Process.THREAD_PRIORITY_DISPLAY).apply { start() }
    val hand = Handler(t.looper)
    private var paper: Paper? = null; private var start = 0L; private var last = 0L; private var on = false
    @Volatile var openMs = -1L; private set

    private val tick = object : Choreographer.FrameCallback {
        override fun doFrame(now: Long) {
            if (!on) return
            Choreographer.getInstance().postFrameCallback(this)
            if (perSecond > 0 && now - last < 1_000_000_000L / perSecond - 3_000_000L) return
            last = now; val a = System.nanoTime(); if (paper?.frame(now / 1_000_000 - start) == true) meter?.picture(now, System.nanoTime() - a)
        }
    }

    private var mine: Surface? = null
    /** A window that came from another app is [own]: two of them for the same place would shut each other out, so the old one goes first. */
    private fun let(own: Surface?) { val old = mine; mine = own; if (old != null && old !== own) { paper?.surface(null, 0, 0); old.release() } }

    fun show(s: Surface, w: Int, h: Int, dir: File, startAt: Long, own: Boolean = false, speed: Int = perSecond) = hand.post {
        perSecond = speed; let(if (own) s else null); val p = paper ?: Shell.engine.paper().also { paper = it }
        runCatching { s.setFrameRate(if (perSecond > 0) perSecond.toFloat() else 120f, Surface.FRAME_RATE_COMPATIBILITY_DEFAULT) }
        val a = SystemClock.elapsedRealtime(); p.surface(s, w, h); p.load(dir); p.frame(0); openMs = SystemClock.elapsedRealtime() - a
        start = startAt; if (!on) { on = true; Choreographer.getInstance().postFrameCallback(tick) }
    }
    fun hide() { val d = CountDownLatch(1); hand.post { on = false; paper?.surface(null, 0, 0); let(null); d.countDown() }; d.await(2, TimeUnit.SECONDS) }
    fun close() { hand.post { on = false; paper?.surface(null, 0, 0); let(null); paper?.close(); paper = null; t.quitSafely() } }
}

/** The scenes that are measured, made the same way in both prototypes. */
object Scenes {
    val dir get() = File(Shell.app.filesDir, "bench")
    fun pictures() = List(500) { File(dir, "pics/%03d.jpg".format(it)) }
    fun ready() = File(dir, "done1").exists()
    /** How far the measured page has scrolled, in dp: the same steady finger-flick speed for both. */
    fun scrolled(ms: Long) = 1.1f * ms

    /** Three projects, and with [all] the 500 pictures too. Takes a few seconds, once; when it was interrupted, it goes on where it stopped. */
    @Synchronized fun make(c: Context, all: Boolean = true) {
        val some = File(dir, "done0"); if (ready() || !all && some.exists()) return
        File(dir, "pics").mkdirs()
        val b = Bitmap.createBitmap(360, 640, Bitmap.Config.ARGB_8888); val cv = Canvas(b); val p = Paint(Paint.ANTI_ALIAS_FLAG)
        val list = pictures(); for (i in if (all) list.indices else 0 until 70 step 7) {
            val f = list[i]; if (f.exists()) continue; val r = java.util.Random(i * 31L + 7); val h = i * 47f % 360; p.shader = LinearGradient(0f, 0f, 0f, 640f, android.graphics.Color.HSVToColor(floatArrayOf(h, 0.45f, 0.95f)), android.graphics.Color.HSVToColor(floatArrayOf((h + 40) % 360, 0.25f, 1f)), Shader.TileMode.CLAMP)
            cv.drawPaint(p); p.shader = null
            repeat(14) { p.color = android.graphics.Color.HSVToColor(150, floatArrayOf((h + r.nextInt(90)) % 360, 0.5f, 0.9f)); cv.drawCircle(r.nextInt(360).toFloat(), r.nextInt(640).toFloat(), 20f + r.nextInt(90), p) }
            val half = File(dir, "half.jpg"); half.outputStream().use { b.compress(Bitmap.CompressFormat.JPEG, 88, it) }; half.renameTo(f)
        }
        if (!some.exists()) { flat(); solid(c); some.createNewFile() }
        if (all) File(dir, "done1").createNewFile()
    }

    fun project(name: String) = File(dir, name)

    /** 120 layers of every flat kind, all of them moving. */
    private fun flat() {
        val d = Doc("120 layers", "paper", 1080f, 2340f); d.bg = listOf(0xFFEEF6FB.toInt(), 0xFFFFFFFF.toInt()); d.dur = 6000; val r = java.util.Random(3)
        val colours = intArrayOf(0xFF0068B0.toInt(), 0xFFFF7657.toInt(), 0xFF3FA9DC.toInt(), 0xFFFFD24A.toInt(), 0xFF063E6D.toInt(), 0xFF9BD3EE.toInt())
        val a = File(project("flat"), "assets").apply { mkdirs() }; for (i in 0 until 10) pictures()[i * 7].copyTo(File(a, "p$i.jpg"), true)
        for (i in 0 until 120) {
            val x = 90f + r.nextInt(900); val y = 120f + r.nextInt(2100); val s = 90f + r.nextInt(170); val c = colours[i % 6]
            val l = when (i % 6) {
                0, 3 -> Layer(i + 1, "shape", "s$i", x, y, s, s).also { it.shape = listOf("rect", "oval", "star")[i / 3 % 3]; it.fill = c; it.round = 24f }
                1 -> Layer(i + 1, "text", "t$i", x, y, 260f, 70f).also { it.text = if (i % 4 == 1) "Salt" else "ทะเล"; it.size = 56f; it.weight = 700; it.fill = c }
                2, 5 -> Layer(i + 1, "image", "p$i", x, y, 150f, 266f).also { it.src = "p${i % 10}.jpg" }
                else -> Layer(i + 1, "draw", "d$i", x, y, 300f, 300f).also { it.strokes += Stroke(c, 14f, false, FloatArray(60) { k -> val q = k / 2 / 29f * 6.283f; 150f + (if (k % 2 == 0) cos(q * 2) else sin(q * 3)) * 120f }) }
            }
            for ((prop, base, wide) in listOf(Triple("x", x, 160f), Triple("y", y, 200f), Triple("r", 0f, 180f), Triple("o", 0.75f, 0.25f))) {
                val v = (r.nextFloat() - 0.5f) * 2 * wide; l.keys[prop] = arrayListOf(Key(0, base, SMOOTH), Key(3000, base + v, SMOOTH), Key(6000, base, SMOOTH))
            }
            d.layers += l
        }
        File(project("flat"), "project.json").writeText(d.text())
    }

    private fun solid(c: Context) {
        val d = Doc("100,000 triangles", "paper", 1080f, 2340f); d.bg = listOf(-1, 0xFFDCEBF5.toInt()); d.dur = 8000
        d.layers += Layer(1, "model", "Ribbon", 540f, 1170f, 1080f, 1400f).also { l -> l.model = Model("ribbon.glb").apply { v[1] = 24f }; l.keys["yaw"] = arrayListOf(Key(0, -40f, LINEAR), Key(8000, 320f, LINEAR)) }
        Store.model(c, "ribbon.glb", project("solid")); File(project("solid"), "project.json").writeText(d.text())
        val s = project("paper"); File(s, "assets").mkdirs(); for (f in c.assets.list("samples/sea").orEmpty()) c.assets.open("samples/sea/$f").use { i -> File(if (f == "project.json") s else File(s, "assets"), f).outputStream().use { i.copyTo(it) } }
        Store.model(c, "shark.glb", s)
    }
}

/** One measured run, started by the referee app. The answer goes back as JSON and the app closes itself, so the next start is a cold one. */
class BenchActivity : Activity() {
    private var runner: Runner? = null; private val main = Handler(Looper.getMainLooper()); private lateinit var meter: Meter

    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        val scene = intent.getStringExtra("scene") ?: return finish(); val seconds = intent.getIntExtra("seconds", 27)
        setResult(RESULT_CANCELED, Intent())                                // going back by hand answers with this, an app that fell over answers with nothing
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); window.setDecorFitsSystemWindows(false)
        val best = display!!.supportedModes.filter { it.physicalWidth == display!!.mode.physicalWidth }.maxBy { it.refreshRate }
        window.attributes = window.attributes.apply { preferredDisplayModeId = best.modeId; screenBrightness = 0.5f }
        val period = 1e9 / best.refreshRate
        if (scene == "prepare") {
            // it can take a few seconds the first time: the referee sends along, in its own language, what is going on
            val v = TextView(this).apply { text = intent.getStringExtra("text"); textSize = 16f; setTextColor(0xFF58626F.toInt()); gravity = Gravity.CENTER; typeface = Typeface.createFromAsset(assets, "font/Anuphan-500.ttf"); val p = (32 * resources.displayMetrics.density).toInt(); setPadding(p, p, p, p) }; setContentView(v)
            // when the scenes are there: how many pictures a second does the screen really show now?
            thread { val r = runCatching { Scenes.make(this) }; main.post { var n = -20; var from = 0L
                Choreographer.getInstance().postFrameCallback(object : Choreographer.FrameCallback { override fun doFrame(t: Long) {
                    if (n == 0) from = t; if (n < 60) { n++; v.invalidate(); Choreographer.getInstance().postFrameCallback(this) } else back(JSONObject().put("ok", r.isSuccess).put("why", r.exceptionOrNull()?.toString() ?: "").put("hz", 60 * 1e9 / (t - from)).put("best", best.refreshRate)) } }) } }
            return
        }
        val slow = scene == "paper"; meter = Meter(seconds, period, if (slow) 1e9 / 30 else period, intent.getIntExtra("warm", 3))
        val page = if (scene == "scroll") Shell.engine.scrollPage(this, Scenes.pictures(), meter) else SurfaceView(this).also { v ->
            val r = Runner(meter, if (slow) 30 else 0); runner = r
            v.holder.addCallback(object : SurfaceHolder.Callback {
                override fun surfaceCreated(h: SurfaceHolder) {}
                override fun surfaceChanged(h: SurfaceHolder, f: Int, w: Int, hh: Int) { r.show(h.surface, w, hh, Scenes.project(scene), SystemClock.uptimeMillis()) }
                override fun surfaceDestroyed(h: SurfaceHolder) = r.hide()
            })
        }
        setContentView(page)
        // an empty window would be black: white lies in front until the first picture is there
        if (runner != null) { page.setBackgroundColor(-1); main.postDelayed(object : Runnable { override fun run() { if (meter.firstPicture != 0L) page.background = null else main.postDelayed(this, 60) } }, 60) }
        window.insetsController?.run { hide(WindowInsets.Type.systemBars()); systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE }
        val bat = getSystemService(BatteryManager::class.java); val power = getSystemService(PowerManager::class.java); val heat0 = power.getThermalHeadroom(0); val from = SystemClock.elapsedRealtime()
        main.postDelayed(object : Runnable { override fun run() {
            val i = registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED)); meter.battery(bat.getIntProperty(BatteryManager.BATTERY_PROPERTY_CURRENT_NOW), i?.getIntExtra(BatteryManager.EXTRA_VOLTAGE, 0) ?: 0, (i?.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) ?: 0) != 0)
            if (!meter.over && SystemClock.elapsedRealtime() - from < (seconds + 25) * 1000L) { main.postDelayed(this, 500); return }
            val m = Debug.MemoryInfo(); Debug.getMemoryInfo(m)
            back(meter.result().put("scene", scene).put("language", Shell.engine.language).put("way", Shell.engine.way).put("hz", display?.refreshRate ?: 0f).put("ram", m.totalPss / 1024.0).put("graphics", (m.getMemoryStat("summary.graphics")?.toDoubleOrNull() ?: 0.0) / 1024)
                .put("openMs", runner?.openMs ?: -1).put("startMs", meter.firstPicture - Process.getStartElapsedRealtime()).put("heat0", heat0.takeIf { it.isFinite() } ?: JSONObject.NULL).put("heat1", power.getThermalHeadroom(0).takeIf { it.isFinite() } ?: JSONObject.NULL))
        } }, 500)
    }

    private fun back(j: JSONObject) { Log.i("Saltpaper", "measured $j"); setResult(RESULT_OK, Intent().putExtra("json", j.toString())); finish() }
    override fun onDestroy() { super.onDestroy(); runner?.close(); if (isFinishing) main.postDelayed({ Process.killProcess(Process.myPid()) }, 250) }
}

/** Draws into a window of the referee app, so both prototypes can be seen on one page at the same time. */
class SideService : Service() {
    private var runner: Runner? = null
    private val box = Messenger(object : Handler(Looper.getMainLooper()) {
        override fun handleMessage(m: Message) {
            m.data.classLoader = Surface::class.java.classLoader
            @Suppress("DEPRECATION") val s: Surface? = m.data.getParcelable("surface")
            when (m.what) {
                1 -> { val scene = m.data.getString("scene")!!; val w = m.arg1; val h = m.arg2; val at = m.data.getLong("at"); val to = m.replyTo
                    val r = runner ?: Runner().also { runner = it }
                    thread { runCatching { Scenes.make(this@SideService, false) }; if (s?.isValid == true) { r.show(s, w, h, Scenes.project(scene), at, true, if (scene == "paper") 30 else 0); r.hand.post { runCatching { to?.send(Message.obtain(null, 1)) } } } } }
                2 -> { runner?.hide(); runner?.close(); runner = null; runCatching { m.replyTo?.send(Message.obtain(null, 2)) } }
            }
        }
    })
    override fun onBind(i: Intent): IBinder = box.binder
    override fun onUnbind(i: Intent): Boolean { runner?.close(); runner = null; return false }
}
