package app.saltpaper.judge

import android.app.Activity
import android.content.BroadcastReceiver
import android.content.ClipData
import android.content.ClipboardManager
import android.content.ComponentName
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.ServiceConnection
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.os.BatteryManager
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.Message
import android.os.Messenger
import android.os.PowerManager
import android.os.SystemClock
import android.provider.MediaStore
import android.util.Log
import android.view.Gravity
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.View
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.view.WindowInsets
import android.view.WindowManager
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import android.window.OnBackInvokedDispatcher
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.text.DateFormat
import java.util.Date
import java.util.Locale

private const val K = "app.saltpaper.k"; private const val R = "app.saltpaper.r"
private fun name(app: String) = if (app == K) "Kotlin" else "Rust"

/** Compares the two prototypes: both on one page, or one after the other with numbers. */
class MainActivity : Activity() {
    private lateinit var look: Look; private lateinit var root: FrameLayout; private val main = Handler(Looper.getMainLooper()); private var page: () -> Unit = {}; private var home = true
    private val folder by lazy { File(filesDir, "results").apply { mkdirs() } }; private val prefs by lazy { getSharedPreferences("judge", Context.MODE_PRIVATE) }

    override fun onCreate(b: Bundle?) {
        super.onCreate(b); window.setDecorFitsSystemWindows(false); look = Look(this); Words.thai = prefs.getBoolean("thai", false)
        root = FrameLayout(this).apply { setBackgroundColor(-1); setOnApplyWindowInsetsListener { v, i -> val s = i.getInsets(WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout()); v.setPadding(0, s.top, 0, s.bottom); i } }; setContentView(root); home()
        b?.getString("runs")?.let { full = b.getBoolean("full"); work = Work(plan(full), full, b.getLong("from"), b.getInt("i"), JSONArray(it), JSONObject(b.getString("screen") ?: "{}")); again = true }
        if (Build.VERSION.SDK_INT >= 33) onBackInvokedDispatcher.registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT) { goBack() }
    }
    @Deprecated("needed below Android 13") override fun onBackPressed() = goBack()
    private fun goBack() { if (work != null) stop() else if (home) finish() else home() }
    override fun onResume() { super.onResume(); if (work == null && sides.isEmpty()) { if (!still) page() } else if (again) { again = false; next() } }
    /** Android may close this page while a prototype is in front: the numbers so far come back with it. */
    override fun onSaveInstanceState(b: Bundle) { super.onSaveInstanceState(b); work?.let { b.putString("runs", it.runs.toString()); b.putInt("i", it.i); b.putBoolean("full", it.full); b.putLong("from", it.from); b.putString("screen", it.screen.toString()) } }
    /** Came back in the middle of measuring, and no answer from the prototype yet. */
    private var again = false
    /** A result does not change: back from sharing it, the page stays where it was scrolled to. */
    private var still = false
    override fun onStop() { super.onStop(); main.removeCallbacksAndMessages(TICK); if (sides.isNotEmpty()) home() }

    // -------------------------------------------------------------------------------------------- pages

    /** A page with a title, scrolled when it is long. */
    private fun show(title: String, first: Boolean = false, tick: (() -> Unit)? = null, fill: LinearLayout.() -> Unit) {
        endSides(); main.removeCallbacksAndMessages(TICK); home = first; still = false; val all = look.column(); val body = look.column().apply { setPadding(look.dp(20), look.dp(14), look.dp(20), look.dp(28)) }
        val head = look.row().apply { if (!first) put(Arrow(this@MainActivity, look.d).apply { contentDescription = "Back"; setOnClickListener { goBack() } }, 0, look.dp(44), look.dp(40)); put(look.say(title, 30, 700, INK), 0, WRAP_CONTENT, 0, 1f) }
        body.put(head); body.fill(); all.put(ScrollView(this).apply { isVerticalScrollBarEnabled = false; isFillViewport = true; addView(body) }, 0, 0, MATCH_PARENT, 1f); root.removeAllViews(); root.addView(all, MATCH_PARENT, MATCH_PARENT)
        if (tick != null) { val r = object : Runnable { override fun run() { tick(); main.postAtTime(this, TICK, SystemClock.uptimeMillis() + 1000) } }; r.run() }
    }

    private fun version(app: String) = runCatching { packageManager.getPackageInfo(app, 0).versionName }.getOrNull()

    private fun home() { page = ::home; show(Words["title"], true) {
        put(look.say(Words["what"], 15, 400, SOFT), look.dp(10))
        for (a in listOf(K, R)) put(look.row().apply { background = look.box(-1, 20, LINE); setPadding(look.dp(14), look.dp(12), look.dp(14), look.dp(12)); val v = version(a)
            put(ImageView(this@MainActivity).apply { if (v != null) setImageDrawable(packageManager.getApplicationIcon(a)) else background = look.box(BACK, 12) }, 0, look.dp(44), look.dp(44))
            put(look.column().apply { put(look.say("${if (a == K) "K" else "R"}  ${name(a)}", 17, 600, INK)); put(look.say(if (v == null) Words["missing"] else "${Words["ready"]} · $v", 13.5, 400, if (v == null) RED else SOFT), look.dp(5)) }, 0, WRAP_CONTENT, 0, 1f, look.dp(14)) }, look.dp(if (a == K) 20 else 10))
        val ready = version(K) != null && version(R) != null
        put(look.pill(Words["both"], false) { if (ready) both() }.apply { alpha = if (ready) 1f else 0.4f }, look.dp(20), look.dp(48)); put(look.pill(Words["measure"], true) { if (ready) measure() }.apply { alpha = if (ready) 1f else 0.4f }, look.dp(10), look.dp(48))
        put(look.say(Words["results"], 18, 600, INK), look.dp(28)); val all = folder.listFiles().orEmpty().filter { it.name.endsWith(".json") }.sortedByDescending { it.name }
        if (all.isEmpty()) put(look.say(Words["none_yet"], 14, 400, SOFT), look.dp(10))
        for (f in all.take(20)) { val o = runCatching { JSONObject(f.readText()) }.getOrNull() ?: continue
            put(look.column().apply { background = look.box(FOAM, 16); setPadding(look.dp(16), look.dp(12), look.dp(16), look.dp(12)); setOnClickListener { result(o) }; put(look.say(Words["v_${Verdict(o.getJSONArray("runs")).answer}"], 15, 600, INK)); put(look.say("${date(o.optLong("at"))} · ${Words[if (o.optBoolean("full")) "k_full" else "k_quick"]}", 13, 400, SOFT), look.dp(5)) }, look.dp(10)) }
        put(look.row().apply { for ((t, w) in listOf(false to "English", true to "ไทย")) put(look.chip(w, Words.thai == t) { Words.thai = t; prefs.edit().putBoolean("thai", t).apply(); home() }, 0, look.dp(36), WRAP_CONTENT, 0f, if (t) look.dp(8) else 0) }, look.dp(28))
    } }
    private fun date(at: Long) = DateFormat.getDateTimeInstance(DateFormat.MEDIUM, DateFormat.SHORT, if (Words.thai) Locale.forLanguageTag("th-TH-u-ca-gregory") else Locale.UK).format(Date(at))

    // -------------------------------------------------------------------------------------------- both at the same time

    /** A window on this page that one of the prototypes draws into. */
    private inner class Side(val app: String, val state: TextView) : ServiceConnection, SurfaceHolder.Callback {
        val view = SurfaceView(this@MainActivity).also { it.holder.addCallback(this) }; var to: Messenger? = null; var w = 0; var h = 0; var up = false
        /** An empty window would be black: this lies in front until the first picture is there. */
        val front = View(this@MainActivity).apply { setBackgroundColor(BACK) }
        private val answer = Messenger(Handler(Looper.getMainLooper()) { m -> if (m.what == 1) { state.text = ""; front.visibility = View.GONE }; true })
        fun open() { if (!bindService(Intent().setClassName(app, "app.saltpaper.shell.SideService"), this, Context.BIND_AUTO_CREATE or Context.BIND_IMPORTANT)) state.text = Words["no_answer"] }
        override fun onServiceConnected(n: ComponentName, b: IBinder) { to = Messenger(b); together() }
        override fun onServiceDisconnected(n: ComponentName) { to = null; state.text = Words["no_answer"] }
        override fun surfaceCreated(x: SurfaceHolder) {}
        override fun surfaceChanged(x: SurfaceHolder, f: Int, ww: Int, hh: Int) { w = ww; h = hh; up = true; together() }
        override fun surfaceDestroyed(x: SurfaceHolder) { up = false; runCatching { to?.send(Message.obtain(null, 2)) } }
        fun play(scene: String, at: Long) = runCatching { state.text = Words["wait"]; to!!.send(Message.obtain(null, 1, w, h).apply { data = Bundle().apply { putParcelable("surface", view.holder.surface); putString("scene", scene); putLong("at", at) }; replyTo = answer }) }.onFailure { state.text = Words["no_answer"] }
        fun close() { runCatching { to?.send(Message.obtain(null, 2)) }; runCatching { unbindService(this) } }
    }
    private var sides = emptyList<Side>(); private var scene = "paper"
    private fun endSides() { sides.forEach { it.close() }; sides = emptyList(); window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON) }
    /** Both get the same scene and the same start time, as soon as both are there. */
    private fun together() { if (sides.size == 2 && sides.all { it.to != null && it.up }) { val at = SystemClock.uptimeMillis() + 400; sides.forEach { it.play(scene, at) } } }

    private fun both() { page = ::both; show(Words["both"]) {
        val chips = look.row(); val all = listOf("paper", "flat", "solid"); fun fill() { chips.removeAllViews(); all.forEachIndexed { i, s -> chips.put(look.chip(Words[s], scene == s) { scene = s; fill(); together() }, 0, look.dp(36), WRAP_CONTENT, 0f, if (i > 0) look.dp(8) else 0) } }; fill(); put(chips, look.dp(16))
        val two = ArrayList<Side>(); val m = resources.displayMetrics; val w = (m.widthPixels - look.dp(52)) / 2
        put(look.row().apply { gravity = Gravity.TOP; for (a in listOf(K, R)) { val s = Side(a, look.say(Words["wait"], 13, 400, SOFT)); two += s
            put(look.column().apply { put(look.say("${if (a == K) "K" else "R"}  ${name(a)}", 15, 600, if (a == K) SEA else CORAL)); put(FrameLayout(this@MainActivity).apply { background = look.box(BACK, 4); addView(s.view, MATCH_PARENT, MATCH_PARENT); addView(s.front, MATCH_PARENT, MATCH_PARENT) }, look.dp(8), w * m.heightPixels / m.widthPixels); put(s.state, look.dp(8)) }, 0, WRAP_CONTENT, 0, 1f, if (a == R) look.dp(12) else 0) } }, look.dp(16))
        put(look.pill(Words["again"], true) { together() }, look.dp(14), look.dp(48)); put(look.say(Words["both_note"], 13.5, 400, SOFT), look.dp(12)); sides = two
    }; window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); sides.forEach { it.open() } }

    // -------------------------------------------------------------------------------------------- before measuring

    private fun checks(): List<Pair<String, Boolean>> {
        val b = registerReceiver(null as BroadcastReceiver?, IntentFilter(Intent.ACTION_BATTERY_CHANGED)); val p = getSystemService(PowerManager::class.java); val warm = (b?.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) ?: 0) / 10
        return listOf(Words["c_apps"] to (version(K) != null && version(K) == version(R)), Words["c_plug"] to (b?.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) == 0), Words["c_level"] to ((b?.getIntExtra(BatteryManager.EXTRA_LEVEL, 0) ?: 0) > 50), Words["c_save"] to !p.isPowerSaveMode,
            Words["c_heat"].format(warm) to (p.currentThermalStatus == PowerManager.THERMAL_STATUS_NONE && warm < 38))
    }
    private var full = true

    private fun measure() { page = ::measure; val list = look.column(); val go = look.pill(Words["go"], true) {}; val why = look.say("", 13.5, 500, RED).apply { gravity = Gravity.CENTER }; var was: Any? = null
        show(Words["measure"], tick = { val all = checks(); val fine = all.all { it.second }; if (all != was) { was = all; list.removeAllViews()
            for ((k, ok) in all) list.put(look.row().apply { put(Mark(this@MainActivity, look.d, ok), 0, look.dp(22), look.dp(22)); put(look.say(k, 15, 500, if (ok) INK else RED), 0, WRAP_CONTENT, 0, 1f, look.dp(12)) }, look.dp(12))
            go.alpha = if (fine) 1f else 0.35f; go.setOnClickListener { if (fine) begin() }; why.text = if (fine) "" else Words["not_yet"] } }) {
            put(look.say(Words["before"], 18, 600, INK), look.dp(18)); put(list, look.dp(2)); put(look.say(Words["c_note"], 13.5, 400, SOFT), look.dp(16)); val pick = look.row(); put(pick, look.dp(22))
            fun fill() { pick.removeAllViews(); for (f in listOf(false, true)) pick.put(look.column().apply { background = look.box(if (full == f) FOAM else -1, 18, if (full == f) SEA else LINE); setPadding(look.dp(14), look.dp(14), look.dp(14), look.dp(14)); minimumHeight = look.dp(92); setOnClickListener { full = f; fill() }; put(look.say(Words[if (f) "full" else "short"], 16, 600, INK)); put(look.say(Words[if (f) "full_t" else "short_t"], 13, 400, SOFT), look.dp(6)) }, 0, WRAP_CONTENT, 0, 1f, if (f) look.dp(12) else 0) }; fill()
            if (note.isNotEmpty()) put(look.say(note, 14, 500, RED).apply { background = look.box(0xFFFFF1ED.toInt(), 14); setPadding(look.dp(14), look.dp(12), look.dp(14), look.dp(12)) }, look.dp(20)); put(go, look.dp(20), look.dp(48)); put(why, look.dp(10)) } }

    // -------------------------------------------------------------------------------------------- measuring

    private class Work(val plan: List<Pair<String, String>>, val full: Boolean, val from: Long, var i: Int, val runs: JSONArray, val screen: JSONObject)
    private var work: Work? = null
    private fun plan(full: Boolean) = (if (full) listOf(K, R, R, K, K, R, R, K) else listOf(K, R)).let { turn -> listOf(K to "prepare", R to "prepare") + Verdict.ALL.flatMap { s -> turn.map { it to s } } }

    private fun begin() {
        note = ""; work = Work(plan(full), full, System.currentTimeMillis(), 0, JSONArray(), JSONObject().put("anyway", slow)); window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); next()
    }
    /** Shows how far it is, lets the phone breathe for a moment and starts the next run. */
    private fun next() { val w = work ?: return; if (w.i >= w.plan.size) return done(); val (app, scene) = w.plan[w.i]; val n = w.plan.size - 2
        page = {}; show(Words["running"]) { put(look.say(if (scene == "prepare") Words["making"] else Words["of"].format(w.i - 1, n), 22, 600, INK), look.dp(30)); put(look.say(name(app) + if (scene == "prepare") "" else " · ${Words["${scene}_long"]}", 15, 500, if (app == K) SEA else CORAL), look.dp(8))
            put(look.row().apply { background = look.box(BACK, 5); val f = (w.i.toFloat() / w.plan.size).coerceIn(0.02f, 1f); put(View(this@MainActivity).apply { background = look.box(SEA, 5) }, 0, look.dp(10), 0, f); put(View(this@MainActivity), 0, look.dp(10), 0, 1 - f) }, look.dp(20)); put(look.say(Words["c_note"], 13.5, 400, SOFT), look.dp(18)); put(look.pill(Words["stop"], false) { stop() }, look.dp(24), look.dp(48)) }
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        main.postDelayed({ if (work === w) { val i = Intent().setClassName(app, "app.saltpaper.shell.BenchActivity").putExtra("scene", scene).putExtra("text", Words["making"]).putExtra("seconds", if (w.full) 27 else 12).putExtra("warm", if (w.full) 3 else 2)
            @Suppress("DEPRECATION") runCatching { startActivityForResult(i, 7) }.onFailure { broken(app, it.toString()) } } }, if (w.full) 3000 else 1200)
    }
    private fun end(why: String) { Log.w("Saltpaper", "referee: $why"); work = null; note = why; measure() }
    private fun stop() = end(Words["stopped"])
    private fun broken(app: String, why: String) = end(Words["failed"].format(name(app), why))
    /** Why the last try ended, shown above the button until the next one. */
    private var note = ""
    /** The last try stopped because the screen was slower than it could be: who starts again after reading that wants it anyway, and the result says so. */
    private var slow = false

    @Deprecated("fits a plain window") override fun onActivityResult(code: Int, result: Int, data: Intent?) {
        @Suppress("DEPRECATION") super.onActivityResult(code, result, data); again = false; val w = work ?: return; val (app, scene) = w.plan[w.i]; val j = data?.getStringExtra("json")?.let { JSONObject(it) }
        if (result != RESULT_OK || j == null) return if (data != null) stop() else broken(app, Words["fell"].format(Words["${scene}_long"]))
        if (scene == "prepare") { if (!j.optBoolean("ok")) return broken(app, j.optString("why"))
            val hz = j.optDouble("hz").toInt(); val best = j.optDouble("best").toInt()
            if (hz < best * 0.85) { if (!w.screen.optBoolean("anyway")) { slow = true; return end(Words["slow"].format(hz, best)) }; w.screen.put("hz", minOf(hz, w.screen.optInt("hz", hz))).put("best", best) }
        } else { w.runs.put(j); Log.i("Saltpaper", "referee: $j") }
        w.i++; next()
    }
    private fun megabytes(app: String) = File(packageManager.getApplicationInfo(app, 0).sourceDir).length() / 1048576.0
    private fun done() { val w = work ?: return; work = null
        val o = JSONObject().put("at", w.from).put("full", w.full).put("phone", "${Build.MODEL}, Android ${Build.VERSION.RELEASE}").put("version", version(K)).put("sizeK", megabytes(K)).put("sizeR", megabytes(R)).put("runs", w.runs); if (w.screen.has("hz")) o.put("hz", w.screen.getInt("hz")).put("best", w.screen.getInt("best"))
        File(folder, "${w.from}.json").writeText(o.toString()); result(o) }

    // -------------------------------------------------------------------------------------------- result

    private fun result(o: JSONObject) { page = { result(o) }; show(Words["result"]) { setPadding(0, paddingTop, 0, paddingBottom); getChildAt(0).setPadding(look.dp(20), 0, look.dp(20), 0); val v = ResultView(this@MainActivity, look, o); put(v, look.dp(10)); val side = look.dp(20)
        val low = look.column().apply { setPadding(side, 0, side, 0) }; low.put(look.pill(Words["share"], true) { share(v) }, look.dp(14), look.dp(48)); val copy = look.pill(Words["copy"], false) {}
        copy.setOnClickListener { getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("Saltpaper", o.toString())); copy.text = Words["copied"]; copy.postDelayed({ copy.text = Words["copy"] }, 2000) }
        low.put(copy, look.dp(10), look.dp(48)); put(low) }; still = true }

    private fun share(v: View) {
        val b = Bitmap.createBitmap(v.width, v.height + look.dp(28), Bitmap.Config.ARGB_8888); val c = Canvas(b); c.drawColor(-1); c.translate(0f, look.dp(14).toFloat()); v.draw(c); val r = contentResolver
        val u = r.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, ContentValues().apply { put(MediaStore.MediaColumns.DISPLAY_NAME, "Kotlin or Rust.png"); put(MediaStore.MediaColumns.MIME_TYPE, "image/png"); put(MediaStore.MediaColumns.RELATIVE_PATH, Environment.DIRECTORY_PICTURES + "/Saltpaper") })!!
        r.openOutputStream(u)!!.use { b.compress(Bitmap.CompressFormat.PNG, 100, it) }
        startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).setType("image/png").putExtra(Intent.EXTRA_STREAM, u).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION).apply { clipData = ClipData.newRawUri(null, u) }, null))
    }
    private companion object { val TICK = Any() }
}

class Arrow(c: Context, private val d: Float) : View(c) { private val p = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = INK; strokeWidth = 2 * d; strokeCap = Paint.Cap.ROUND; style = Paint.Style.STROKE }
    override fun onDraw(c: Canvas) { val y = height / 2f; val x = 4 * d; c.drawLine(x, y, x + 8 * d, y - 8 * d, p); c.drawLine(x, y, x + 8 * d, y + 8 * d, p); c.drawLine(x, y, x + 20 * d, y, p) } }
/** Done, or still missing. */
class Mark(c: Context, private val d: Float, private val ok: Boolean) : View(c) { private val p = Paint(Paint.ANTI_ALIAS_FLAG).apply { strokeWidth = 2 * d; strokeCap = Paint.Cap.ROUND }
    override fun onDraw(c: Canvas) { val m = width / 2f; p.color = if (ok) GREEN else RED; p.style = Paint.Style.FILL; c.drawCircle(m, m, m, p); p.color = -1; p.style = Paint.Style.STROKE; if (ok) { c.drawLine(m - 5 * d, m, m - 1.5f * d, m + 4 * d, p); c.drawLine(m - 1.5f * d, m + 4 * d, m + 5 * d, m - 4 * d, p) } else { c.drawLine(m - 4 * d, m - 4 * d, m + 4 * d, m + 4 * d, p); c.drawLine(m + 4 * d, m - 4 * d, m - 4 * d, m + 4 * d, p) } } }
