package app.saltpaper.shell

import android.app.KeyguardManager
import android.app.WallpaperColors
import android.app.WallpaperManager
import android.content.BroadcastReceiver
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.graphics.BitmapFactory
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.os.SystemClock
import android.service.wallpaper.WallpaperService
import android.view.Choreographer
import android.view.Surface
import android.view.SurfaceHolder
import java.io.File
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import kotlin.math.max

/** The live wallpaper. It draws at most 30 pictures a second, one single picture when nothing moves, and nothing when it can't be seen. */
class PaperService : WallpaperService() {
    override fun onCreateEngine(): Engine = Live()

    inner class Live : Engine() {
        private val thread = HandlerThread("paper").apply { start() }
        private val hand = Handler(thread.looper)
        private var paper: Paper? = null
        private var shown = ""; private var stamp = 0L; private var start = 0L; private var last = 0L
        private var ready = false; private var visible = false; private var waiting = false
        /** Pictures in a row that did not come out, because the window or a model was not ready. */
        private var missed = 0
        private val change: () -> Unit = { hand.post { pick(); once() }; notifyColorsChanged() }
        private val lockWatch = object : BroadcastReceiver() { override fun onReceive(c: Context, i: Intent) { hand.post { pick(); once() } } }
        private val tick = Choreographer.FrameCallback { now -> waiting = false; step(now) }

        override fun onCreate(h: SurfaceHolder) {
            super.onCreate(h); State.watch(change)
            registerReceiver(lockWatch, IntentFilter().apply { addAction(Intent.ACTION_USER_PRESENT); addAction(Intent.ACTION_SCREEN_OFF); addAction(Intent.ACTION_SCREEN_ON) }, Context.RECEIVER_NOT_EXPORTED)
        }

        /** Which design belongs here: the lock screen's while the phone is locked, otherwise the home screen's. */
        private fun wanted(): String {
            val flags = if (isPreview) 0 else if (Build.VERSION.SDK_INT >= 34) wallpaperFlags else 0
            val locked = when {
                isPreview -> false
                flags == WallpaperManager.FLAG_LOCK -> true
                flags == WallpaperManager.FLAG_SYSTEM -> false
                else -> getSystemService(KeyguardManager::class.java).isKeyguardLocked
            }
            return (if (locked) State.lock else State.home).takeIf { Store.has(it) } ?: Store.all().firstOrNull { it.kind == "paper" }?.id ?: ""
        }

        private fun pick() {
            val id = wanted(); if (id.isEmpty()) return
            val t = File(Store.dir(id), "project.json").lastModified()
            if (id == shown && t == stamp) return
            shown = id; stamp = t; start = SystemClock.uptimeMillis(); paper?.load(Store.dir(id))
        }

        private fun once() { if (ready && visible) { last = 0; missed = 0; step(System.nanoTime()) } }

        private fun step(now: Long) {
            val p = paper ?: return
            if (!ready || !visible) return
            val t = System.nanoTime()
            if (now - last >= 1_000_000_000L / 30 - 3_000_000L) { last = now; draw(p) }
            // a heavy design gets fewer pictures a second, so that it never takes all of the phone's time
            val end = System.nanoTime()
            // when nothing moves, one picture is enough; it is only tried again, less and less often, until it came out
            val wait = if (p.moves) max(last + 1_000_000_000L / 30 - 6_000_000L - end, (end - t) / 2) / 1_000_000 else if (missed in 1..40) 100L * missed else return
            if (!waiting) { waiting = true; Choreographer.getInstance().postFrameCallbackDelayed(tick, wait) }
        }
        private fun draw(p: Paper) { missed = if (p.frame(SystemClock.uptimeMillis() - start)) 0 else missed + 1 }

        override fun onSurfaceChanged(h: SurfaceHolder, format: Int, w: Int, hh: Int) {
            val s = h.surface; val done = CountDownLatch(1)
            hand.post {
                if (paper == null) paper = Shell.engine.paper()
                runCatching { s.setFrameRate(30f, Surface.FRAME_RATE_COMPATIBILITY_FIXED_SOURCE) }
                paper!!.surface(s, w, hh); ready = true; pick(); missed = 0; draw(paper!!); last = System.nanoTime(); step(last); done.countDown()
            }
            done.await(3, TimeUnit.SECONDS)
        }

        override fun onSurfaceDestroyed(h: SurfaceHolder) { val done = CountDownLatch(1); hand.post { ready = false; paper?.surface(null, 0, 0); done.countDown() }; done.await(3, TimeUnit.SECONDS) }
        override fun onVisibilityChanged(v: Boolean) { hand.post { visible = v; if (v) { pick(); once() } } }
        override fun onDestroy() { super.onDestroy(); State.unwatch(change); unregisterReceiver(lockWatch); hand.post { paper?.close(); paper = null; thread.quitSafely() } }

        override fun onComputeColors(): WallpaperColors? = runCatching { BitmapFactory.decodeFile(File(Store.dir(wanted()), "thumb.png").path)?.let { WallpaperColors.fromBitmap(it) } }.getOrNull()
    }

    companion object {
        /** Opens the phone's own page where the user presses "Set". */
        fun ask(c: Context) = c.startActivity(Intent(WallpaperManager.ACTION_CHANGE_LIVE_WALLPAPER).putExtra(WallpaperManager.EXTRA_LIVE_WALLPAPER_COMPONENT, ComponentName(c, PaperService::class.java)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }
}
