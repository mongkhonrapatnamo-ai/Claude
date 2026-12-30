package app.saltpaper.shell

import android.app.ActivityManager
import android.app.Application
import android.app.ApplicationExitInfo
import android.content.Context
import android.graphics.Bitmap
import android.provider.Settings
import android.view.Surface
import android.view.View
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.util.Calendar
import java.util.Locale

/** What a prototype has to bring: drawing. Everything else in this module is shared by both. */
interface Engine {
    /** "Kotlin" or "Rust", for the referee's page. */
    val language: String
    /** What draws on this phone, for the notes beside the numbers. */
    val way: String
    /** One still picture of a project ([doc] as text, its files in [dir]), or null when it can't be drawn. May be slow: never call it on the main thread. */
    fun picture(dir: File, doc: String, w: Int, h: Int, ms: Long = 0, now: IntArray = Shell.now()): Bitmap?
    /** A project playing on a surface: wallpaper, measuring, side by side. */
    fun paper(): Paper
    /** The library page with 500 pictures that scrolls by itself, for measuring. */
    fun scrollPage(c: Context, pictures: List<File>, meter: Meter): View
}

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

/** All calls come from one thread, in any order that makes sense: surface, load, then frames. */
interface Paper {
    fun surface(s: Surface?, w: Int, h: Int)
    fun load(dir: File)
    /** Draws the project [ms] after it started. False = nothing new to see: not drawn, or a model that is not ready in time (it is missing, or still shows its last picture). */
    fun frame(ms: Long): Boolean
    /** True when the picture changes with time. */
    val moves: Boolean
    fun close()
}

object Shell {
    lateinit var app: Application private set
    lateinit var engine: Engine private set

    fun start(a: Application, e: Engine) {
        app = a; engine = e
        State.load(); Store.start(a)
    }

    val thai get() = State.lang == "th"
    /** Local time as year, month, day, weekday (0 = Sunday), hour, minute. */
    fun now(): IntArray = Calendar.getInstance().let { intArrayOf(it[Calendar.YEAR], it[Calendar.MONTH] + 1, it[Calendar.DAY_OF_MONTH], it[Calendar.DAY_OF_WEEK] - 1, it[Calendar.HOUR_OF_DAY], it[Calendar.MINUTE]) }
}

/** Words in English and Thai, from scenes/words.tsv. */
object Words {
    private val all by lazy { val j = JSONObject(Shell.app.assets.open("words.json").readBytes().decodeToString()); j.keys().asSequence().associateWith { k -> j.getJSONArray(k).let { it.getString(0) to it.getString(1) } } }
    operator fun get(k: String): String = all[k]?.let { if (Shell.thai) it.second else it.first } ?: k
}

private val DAYS = arrayOf("Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday")
private val MONTHS = arrayOf("January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December")

/** The words of a live text layer for a given local time. */
fun liveText(pattern: String, n: IntArray): String = when (pattern) {
    "HH:mm" -> "%02d:%02d".format(Locale.ROOT, n[4], n[5]); "HH" -> "%02d".format(Locale.ROOT, n[4]); "mm" -> "%02d".format(Locale.ROOT, n[5])
    "EEEE" -> DAYS[n[3]]; "d MMMM" -> "${n[2]} ${MONTHS[n[1] - 1]}"; "EEE d MMM" -> "${DAYS[n[3]].take(3)} ${n[2]} ${MONTHS[n[1] - 1].take(3)}"
    else -> pattern
}

/** What is chosen: language, wallpapers, the last project, and which design each widget shows. */
object State {
    var lang = "en"
    var home = "sea"
    var lock = "calm"
    var last = ""
    class Widget(var project: String, var app: String = "", var label: String = "")
    val widgets = HashMap<Int, Widget>()
    private val watch = ArrayList<() -> Unit>()

    private val prefs get() = Shell.app.getSharedPreferences("state", Context.MODE_PRIVATE)

    @Synchronized fun load() {
        val j = runCatching { JSONObject(prefs.getString("state", "{}")!!) }.getOrDefault(JSONObject())
        lang = j.optString("lang", lang); home = j.optString("home", home); lock = j.optString("lock", lock); last = j.optString("last")
        widgets.clear()
        j.optJSONArray("widgets")?.let { a -> for (i in 0 until a.length()) a.getJSONObject(i).let { widgets[it.getInt("id")] = Widget(it.optString("project"), it.optString("app"), it.optString("label")) } }
    }

    @Synchronized fun json(): JSONObject = JSONObject().put("lang", lang).put("home", home).put("lock", lock).put("last", last)
        .put("widgets", JSONArray().also { a -> widgets.forEach { (id, w) -> a.put(JSONObject().put("id", id).put("project", w.project).put("app", w.app).put("label", w.label)) } })

    fun save() { prefs.edit().putString("state", json().toString()).apply(); synchronized(watch) { watch.toList() }.forEach { it() } }
    fun watch(f: () -> Unit) { synchronized(watch) { watch += f } }
    fun unwatch(f: () -> Unit) { synchronized(watch) { watch -= f } }
}
