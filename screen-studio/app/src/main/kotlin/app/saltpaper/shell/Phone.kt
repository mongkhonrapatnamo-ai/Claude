package app.saltpaper.shell

import android.app.ActivityManager
import android.app.Application
import android.app.ApplicationExitInfo
import android.app.KeyguardManager
import android.app.WallpaperManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.BatteryManager
import android.os.Build
import android.os.SystemClock
import android.provider.Settings
import android.util.Log
import android.view.WindowManager
import app.saltpaper.rust.Native
import org.json.JSONObject
import java.util.TimeZone
import java.util.concurrent.CopyOnWriteArraySet
import java.util.concurrent.Executors
import kotlin.math.max
import kotlin.math.min

const val TAG = "Saltpaper"

/**
 * Which of two ways of drawing this phone gets along with. When the graphics driver takes the app down while a way is still new, the [other] way is used from then on.
 * Being closed by the user or by Android doesn't count.
 */
class Trial(c: Context, other: String) {
    private val p = c.getSharedPreferences("graphics", Context.MODE_PRIVATE)
    val second: Boolean
    init {
        val since = p.getLong("since", 0); val boot = Settings.Global.getInt(c.contentResolver, Settings.Global.BOOT_COUNT, 0); var fell = false
        if (since != 0L) {
            val last = runCatching { c.getSystemService(ActivityManager::class.java).getHistoricalProcessExitReasons(c.packageName, 0, 1).firstOrNull() }.getOrNull()
            // nothing written down about the end: either that part of the app is still running, or the whole phone went down
            fell = if (last != null && last.timestamp >= since) last.reason in BAD else p.getInt("boot", boot) != boot
        }
        second = p.getBoolean(other, false) != fell; p.edit().putBoolean(other, second).putLong("since", System.currentTimeMillis()).putInt("boot", boot).commit()
    }
    /** The first pictures have come out well. */
    fun works() = p.edit().putLong("since", 0).apply()
    private companion object { val BAD = setOf(ApplicationExitInfo.REASON_CRASH, ApplicationExitInfo.REASON_CRASH_NATIVE, ApplicationExitInfo.REASON_ANR, ApplicationExitInfo.REASON_INITIALIZATION_FAILURE) }
}

/** What the phone knows and Rust does not: its screen, time zone, battery, which wallpaper is set. And whom to wake when something changed. */
object Phone {
    /** Everything that takes a while and has to go in order. */
    val work = Executors.newSingleThreadExecutor { Thread(it, "work") }
    fun later(f: () -> Unit) = work.execute { try { f() } catch (e: Throwable) { Log.w(TAG, "later", e) } }

    /** Size of the screen in dots, upright. */
    fun screen(c: Context): Pair<Int, Int> { val b = c.getSystemService(WindowManager::class.java).maximumWindowMetrics.bounds; return min(b.width(), b.height()) to max(b.width(), b.height()) }

    private var level = -1; private var plugged = false
    private fun power(i: Intent?) {
        val n = i?.getIntExtra(BatteryManager.EXTRA_LEVEL, -1) ?: -1; if (n >= 0) level = n * 100 / max(1, i!!.getIntExtra(BatteryManager.EXTRA_SCALE, 100))
        if (i != null) plugged = i.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) != 0
    }
    fun facts(c: Context): JSONObject {
        if (level < 0) power(c.registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED)))
        val j = JSONObject().put("tz", TimeZone.getDefault().getOffset(System.currentTimeMillis()) / 1000).put("charging", plugged)
        if (level >= 0) j.put("battery", level)
        return j
    }

    // --------------------------------------------------------------------------------------------- whom to wake

    private val papers = CopyOnWriteArraySet<() -> Unit>()
    /** Called when the wallpaper may have to look different: another one was chosen, a design was changed, its turn has come. */
    fun watchPaper(f: () -> Unit) { papers += f }
    fun unwatchPaper(f: () -> Unit) { papers -= f }
    fun nudge() = papers.forEach { it() }

    private var off = 0L
    /** For as long as this process lives. Nothing here wakes a sleeping app. */
    fun watch(a: Application) {
        a.registerReceiver(object : BroadcastReceiver() {
            override fun onReceive(c: Context, i: Intent) {
                when (i.action) {
                    Intent.ACTION_SCREEN_OFF -> { val now = SystemClock.elapsedRealtime(); if (now - off > 2000) { off = now; later { if (Native.ask("wake") == true) nudge() } } }
                    Intent.ACTION_BATTERY_CHANGED -> { val was = level to plugged; power(i); if (was != level to plugged) told(c) }
                    else -> { TimeZone.setDefault(null); told(c); nudge() }
                }
            }
        }, IntentFilter().apply { for (n in listOf(Intent.ACTION_SCREEN_OFF, Intent.ACTION_BATTERY_CHANGED, Intent.ACTION_TIMEZONE_CHANGED, Intent.ACTION_TIME_CHANGED, Intent.ACTION_DATE_CHANGED)) addAction(n) })
    }
    private fun told(c: Context) = later { val f = facts(c); val s = f.toString(); if (s != last) { last = s; Native.tell(f); nudge(); Widgets.lives(c) } }
    @Volatile private var last = ""

    /** Is our wallpaper the one this phone shows on its home screen, and on its lock screen as well? */
    fun ours(c: Context): Boolean = runCatching {
        val m = WallpaperManager.getInstance(c)
        m.wallpaperInfo?.packageName == c.packageName && (m.getWallpaperId(WallpaperManager.FLAG_LOCK) < 0 || Build.VERSION.SDK_INT >= 34 && m.getWallpaperInfo(WallpaperManager.FLAG_LOCK)?.packageName == c.packageName)
    }.getOrDefault(false)
    fun locked(c: Context) = c.getSystemService(KeyguardManager::class.java).isKeyguardLocked
    fun has(c: Context, app: String) = runCatching { c.packageManager.getPackageInfo(app, 0) }.isSuccess
}
