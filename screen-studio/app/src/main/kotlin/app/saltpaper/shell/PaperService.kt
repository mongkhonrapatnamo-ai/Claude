package app.saltpaper.shell

import android.app.WallpaperColors
import android.app.WallpaperManager
import android.content.BroadcastReceiver
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.graphics.BitmapFactory
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.HandlerThread
import android.os.Looper
import android.os.PowerManager
import android.os.Process
import android.os.SystemClock
import android.service.wallpaper.WallpaperService
import android.util.Log
import android.view.Choreographer
import android.view.Surface
import android.view.SurfaceHolder
import app.saltpaper.rust.Native
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import kotlin.math.max

/**
 * The live wallpaper's window. Rust decides what is on it and when the next picture is due; this only says whether the phone is locked, whether anybody looks,
 * and how much of the phone's time a heavy design may take. Nothing is drawn while it can't be seen.
 */
class PaperService : WallpaperService() {
    override fun onCreateEngine(): Engine = Live()

    inner class Live : Engine() {
        private val thread = HandlerThread("paper", Process.THREAD_PRIORITY_DISPLAY).apply { start() }
        private val hand = Handler(thread.looper); private val main = Handler(Looper.getMainLooper())
        // from here on only touched on [thread]
        private var p = 0L; private var s: Surface? = null; private var w = 0; private var h = 0
        private var ready = false; private var visible = false; private var waiting = false; private var saves = false
        /** Pictures in a row that did not come out, because the window or a model was not ready. */
        private var missed = 0
        /** The user is unlocking: the home screen's design comes in together with the home screen. */
        private var going = false
        private var locked = false; private var asked = 0L
        private val tick = Choreographer.FrameCallback { waiting = false; step() }
        private val ahead = object : Runnable { override fun run() { if (!visible && p != 0L && ready && !Native.paperAhead(p, lock(true))) hand.postDelayed(this, 60) } }
        private val rest = Runnable { if (!visible && p != 0L) Native.paperRest(p) }

        private val change: () -> Unit = { hand.post { once() }; tone() }
        private val watch = object : BroadcastReceiver() {
            override fun onReceive(c: Context, i: Intent) {
                val a = i.action
                hand.post {
                    when (a) {
                        PowerManager.ACTION_POWER_SAVE_MODE_CHANGED -> saves = c.getSystemService(PowerManager::class.java).isPowerSaveMode
                        Intent.ACTION_SCREEN_OFF -> { going = false; asked = 0; hand.removeCallbacks(ahead); hand.postDelayed(ahead, 300) }
                        else -> asked = 0
                    }
                    once()
                }
                if (a != PowerManager.ACTION_POWER_SAVE_MODE_CHANGED) tone()
            }
        }

        override fun onCreate(holder: SurfaceHolder) {
            super.onCreate(holder); Phone.watchPaper(change); setOffsetNotificationsEnabled(false)
            registerReceiver(watch, IntentFilter().apply { for (n in listOf(Intent.ACTION_USER_PRESENT, Intent.ACTION_SCREEN_OFF, Intent.ACTION_SCREEN_ON, PowerManager.ACTION_POWER_SAVE_MODE_CHANGED)) addAction(n) }, Context.RECEIVER_NOT_EXPORTED)
            hand.post { saves = getSystemService(PowerManager::class.java).isPowerSaveMode; if (Native.ready()) p = Native.paper() }
        }

        /** Does this window belong to the lock screen now? Android 14 has a window of its own for it, when home and lock screen differ. */
        private fun lock(fresh: Boolean = false): Boolean {
            val flags = if (Build.VERSION.SDK_INT >= 34) wallpaperFlags else 0
            if (flags == WallpaperManager.FLAG_LOCK) return true
            if (flags == WallpaperManager.FLAG_SYSTEM || isPreview || going) return false
            // asking the phone takes a moment, so not for every picture
            val now = SystemClock.uptimeMillis(); if (fresh || now - asked > 300) { asked = now; locked = Phone.locked(this@PaperService) }
            return locked
        }

        private fun once() { if (ready && visible) { missed = 0; Choreographer.getInstance().removeFrameCallback(tick); waiting = false; step() } }

        private fun step() {
            if (!ready || !visible || p == 0L) return
            val t = SystemClock.uptimeMillis(); val n = Native.paperFrame(p, lock(), t, saves); val took = SystemClock.uptimeMillis() - t
            when {
                n == -1L -> { Native.paperSurface(p, s, w, h); again(if (missed++ < 40) 60 else return) }              // the graphics card was away: make everything again
                n == -2L -> again(if (missed++ < 40) 60L * missed else return)
                n == -3L -> { missed = 0; Native.drawn() }
                // a heavy design gets fewer pictures a second, so that it never takes all of the phone's time
                else -> { missed = 0; Native.drawn(); again(max(n - took - 6, took / 2)) }
            }
        }
        private fun again(ms: Long) { if (!waiting) { waiting = true; Choreographer.getInstance().postFrameCallbackDelayed(tick, max(0, ms)) } }

        /** Does it on [thread] and waits for it, because the window is only ours for as long as Android waits. */
        private fun now(f: () -> Unit) { val done = CountDownLatch(1); hand.post { try { f() } catch (e: Throwable) { Log.w(TAG, "wallpaper", e) } finally { done.countDown() } }; done.await(3, TimeUnit.SECONDS) }

        override fun onSurfaceChanged(holder: SurfaceHolder, format: Int, ww: Int, hh: Int) {
            val x = holder.surface
            now {
                runCatching { x.setFrameRate(30f, Surface.FRAME_RATE_COMPATIBILITY_FIXED_SOURCE) }
                s = x; w = ww; h = hh; if (p != 0L) { ready = Native.paperSurface(p, x, ww, hh); val v = visible; visible = true; waiting = false; step(); visible = v }
            }
            tone()
        }
        override fun onSurfaceRedrawNeeded(holder: SurfaceHolder) = now { val v = visible; visible = true; step(); visible = v }
        override fun onSurfaceDestroyed(holder: SurfaceHolder) = now { ready = false; s = null; if (p != 0L) Native.paperSurface(p, null, 0, 0) }
        override fun onVisibilityChanged(v: Boolean) {
            hand.post {
                visible = v; hand.removeCallbacks(ahead); hand.removeCallbacks(rest)
                if (v) { asked = 0; once() } else { going = false; hand.postDelayed(ahead, 300); hand.postDelayed(rest, 7000) }
            }
        }
        override fun onCommand(action: String?, x: Int, y: Int, z: Int, extras: Bundle?, wants: Boolean): Bundle? {
            if (action == "android.wallpaper.keyguardgoingaway") hand.post { going = true; once() }
            return super.onCommand(action, x, y, z, extras, wants)
        }
        override fun onDestroy() {
            super.onDestroy(); Phone.unwatchPaper(change); unregisterReceiver(watch); main.removeCallbacksAndMessages(null)
            hand.post { hand.removeCallbacksAndMessages(null); if (p != 0L) Native.paperEnd(p); p = 0; thread.quitSafely() }
        }

        // the phone colours its own buttons and clock after the wallpaper
        @Volatile private var tones: WallpaperColors? = null; private var toned = ""
        private val toneLater = Runnable { tone() }
        private fun tone(): Unit = Phone.later {
            val a = Native.slip("colours", "locked" to lockedNow()); val f = java.io.File(a.getString("path")); val key = "${f.path} ${f.lastModified()}"
            if (key != toned) BitmapFactory.decodeFile(f.path)?.let { b -> tones = WallpaperColors.fromBitmap(b); b.recycle(); toned = key; main.post { notifyColorsChanged() } }
            // a drawn scene gets other light in the course of the day
            val again = a.optLong("again"); main.removeCallbacks(toneLater); if (again > 0) main.postDelayed(toneLater, again)
        }
        private fun lockedNow(): Boolean { val flags = if (Build.VERSION.SDK_INT >= 34) wallpaperFlags else 0; return flags == WallpaperManager.FLAG_LOCK || flags != WallpaperManager.FLAG_SYSTEM && !isPreview && Phone.locked(this@PaperService) }
        override fun onComputeColors(): WallpaperColors? = tones
    }

    companion object {
        /** Opens the phone's own page where the user presses "Set". */
        fun ask(c: Context) = c.startActivity(Intent(WallpaperManager.ACTION_CHANGE_LIVE_WALLPAPER).putExtra(WallpaperManager.EXTRA_LIVE_WALLPAPER_COMPONENT, ComponentName(c, PaperService::class.java)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }
}
