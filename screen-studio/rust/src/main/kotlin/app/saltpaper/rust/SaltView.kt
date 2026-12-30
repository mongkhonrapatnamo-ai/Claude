package app.saltpaper.rust

import android.annotation.SuppressLint
import android.content.Context
import android.os.Handler
import android.os.HandlerThread
import android.os.Process
import android.view.Choreographer
import android.view.MotionEvent
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.WindowInsets
import app.saltpaper.shell.Meter
import app.saltpaper.shell.Scenes
import app.saltpaper.shell.Shell
import org.json.JSONObject
import java.io.File
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

/**
 * The whole app in one window. Rust draws every picture on its own thread; Android passes on fingers and says when the next picture is due.
 * Nothing is drawn while nothing changes. [said] gets what Rust asks of Android.
 */
@SuppressLint("ViewConstructor")
class SaltView(c: Context, private val said: ((JSONObject) -> Unit)? = null, private val meter: Meter? = null, pictures: List<File>? = null) : SurfaceView(c), SurfaceHolder.Callback {
    private val thread = HandlerThread("salt", Process.THREAD_PRIORITY_DISPLAY).apply { start() }
    private val hand = Handler(thread.looper)
    private var app = 0L                                                     // only touched on [thread]
    private var on = false; private var due = false; private var busy = false; private var again = false   // only touched on the main thread
    private var top = 0; private var bottom = 0; private var w = 0; private var h = 0; private var start = 0L
    private val wake = Runnable { ask() }
    private val tick = Choreographer.FrameCallback { now -> due = false; if (on) { if (busy) again = true else { busy = true; hand.post { draw(now) } } } }

    init {
        setBackgroundColor(-1)                                               // an empty window would be black: white lies in front until the first picture is there
        holder.addCallback(this)
        hand.post {
            if (!Native.ready()) return@post
            fun read(n: String) = c.assets.open(n).readBytes().decodeToString()
            app = Native.app(c.filesDir.path, read("words.json"), read("icons.json")); if (pictures != null) Native.appScroll(app, pictures.joinToString("\n") { it.path }, 0f)
        }
        setOnApplyWindowInsetsListener { _, i -> val s = i.getInsets(WindowInsets.Type.systemBars() or WindowInsets.Type.displayCutout()); if (top != s.top || bottom != s.bottom) { top = s.top; bottom = s.bottom; if (on) fit() }; i }
    }

    /** Asks for one more picture. The main thread's clock is used, so fingers of this moment are already in it. */
    private fun ask() { if (on && !due) { due = true; removeCallbacks(wake); Choreographer.getInstance().postFrameCallback(tick) } }

    private fun draw(now: Long) {
        val a = System.nanoTime(); if (start == 0L) start = now
        if (meter != null) Native.appScroll(app, "", Scenes.scrolled((now - start) / 1_000_000))
        val next = if (app == 0L) 1.0 else Native.appFrame(app, now / 1e9); if (next >= 0) Native.drawn(); meter?.picture(now, System.nanoTime() - a)
        val told = ArrayList<JSONObject>(); if (app != 0L) while (true) told += JSONObject(Native.appSay(app) ?: break)
        post {
            if (next >= 0 && background != null) postDelayed({ background = null }, 60)
            busy = false; for (j in told) said?.invoke(j)
            when { next < 0 -> { fit(); said?.invoke(JSONObject().put("do", "again")) } again || next < 0.004 -> { again = false; ask() } next.isFinite() -> { removeCallbacks(wake); postDelayed(wake, (next * 1000).toLong()) } }
        }
    }

    fun event(json: JSONObject) { val s = json.toString(); hand.post { if (app != 0L) Native.appEvent(app, s) }; ask() }

    private fun fit() { val s = holder.surface; val d = resources.displayMetrics.density; val (ww, hh) = w to h; val (t, b) = top / d to bottom / d; hand.post { if (app != 0L && s.isValid) Native.appSurface(app, s, ww, hh, d, t, b) }; ask() }

    override fun surfaceCreated(x: SurfaceHolder) {}
    override fun surfaceChanged(x: SurfaceHolder, f: Int, ww: Int, hh: Int) { w = ww; h = hh; on = true; fit() }
    override fun surfaceDestroyed(x: SurfaceHolder) { on = false; val d = CountDownLatch(1); hand.post { if (app != 0L) { Native.appEvent(app, "{\"pause\":true}"); Native.appSurface(app, null, 0, 0, 0f, 0f, 0f) }; d.countDown() }; d.await(3, TimeUnit.SECONDS) }
    fun close() { hand.post { if (app != 0L) Native.appEnd(app); app = 0L; thread.quitSafely() } }

    @SuppressLint("ClickableViewAccessibility")
    override fun onTouchEvent(e: MotionEvent): Boolean {
        val all = ArrayList<FloatArray>(); fun put(i: Int, phase: Int, x: Float, y: Float) { all += floatArrayOf(e.getPointerId(i).toFloat(), phase.toFloat(), x, y) }
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN, MotionEvent.ACTION_POINTER_DOWN -> put(e.actionIndex, 0, e.getX(e.actionIndex), e.getY(e.actionIndex))
            MotionEvent.ACTION_MOVE -> { for (k in 0 until e.historySize) for (i in 0 until e.pointerCount) put(i, 1, e.getHistoricalX(i, k), e.getHistoricalY(i, k)); for (i in 0 until e.pointerCount) put(i, 1, e.getX(i), e.getY(i)) }
            MotionEvent.ACTION_UP, MotionEvent.ACTION_POINTER_UP -> put(e.actionIndex, 2, e.getX(e.actionIndex), e.getY(e.actionIndex))
            MotionEvent.ACTION_CANCEL -> for (i in 0 until e.pointerCount) put(i, 3, e.getX(i), e.getY(i))
        }
        val held = (e.eventTime - e.downTime).toInt(); hand.post { if (app != 0L) for (t in all) Native.appTouch(app, t[0].toInt(), t[1].toInt(), held, t[2], t[3]) }; ask(); return true
    }
}
