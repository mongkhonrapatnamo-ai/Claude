package app.saltpaper.shell

import android.Manifest
import android.app.AlarmManager
import android.app.Application
import android.app.PendingIntent
import android.app.job.JobInfo
import android.app.job.JobParameters
import android.app.job.JobScheduler
import android.app.job.JobService
import android.content.BroadcastReceiver
import android.content.ComponentName
import android.content.ContentUris
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.media.AudioAttributes
import android.media.AudioManager
import android.media.AudioPlaybackConfiguration
import android.os.Handler
import android.os.Looper
import android.provider.CalendarContract
import android.util.Log
import org.json.JSONArray
import org.json.JSONObject
import java.util.Calendar
import java.util.TimeZone

/**
 * What widgets need while the app sleeps: a look every quarter of an hour, one just after midnight, and one when the clock, the next alarm or the calendar changes.
 * None of it runs when no widget on the home screen needs it.
 */
object Watch {
    private const val EVERY = 7; private const val PLANS = 8
    private fun jobs(c: Context) = c.getSystemService(JobScheduler::class.java)
    private fun dawn(c: Context) = PendingIntent.getBroadcast(c, 9, Intent(c, WakeReceiver::class.java).setAction("midnight"), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)

    fun widgets(c: Context, on: Boolean) {
        c.packageManager.setComponentEnabledSetting(ComponentName(c, WakeReceiver::class.java), if (on) PackageManager.COMPONENT_ENABLED_STATE_ENABLED else PackageManager.COMPONENT_ENABLED_STATE_DEFAULT, PackageManager.DONT_KILL_APP)
        if (!on) { jobs(c).cancel(EVERY); jobs(c).cancel(PLANS); c.getSystemService(AlarmManager::class.java).cancel(dawn(c)); return }
        jobs(c).schedule(JobInfo.Builder(EVERY, ComponentName(c, WidgetJob::class.java)).setPeriodic(15 * 60_000L).build()); midnight(c); plans(c)
    }
    /** After the phone was switched on again nothing of this is left. */
    fun sure(c: Context) { if (jobs(c).getPendingJob(EVERY) == null) widgets(c, true) }

    /** Not a moment earlier than the new day, and not later than ten minutes into it if somebody is looking; a sleeping phone is not woken. */
    fun midnight(c: Context) {
        val t = Calendar.getInstance().apply { add(Calendar.DATE, 1); set(Calendar.HOUR_OF_DAY, 0); set(Calendar.MINUTE, 0); set(Calendar.SECOND, 2) }.timeInMillis
        c.getSystemService(AlarmManager::class.java).setWindow(AlarmManager.RTC, t, 600_000, dawn(c))
    }
    /** Something in the calendar changes: once it is quiet again, the widgets are looked at. Works once, so it is asked for anew each time. */
    fun plans(c: Context) {
        if (!Plans.may(c)) return
        val i = JobInfo.Builder(PLANS, ComponentName(c, WidgetJob::class.java)).addTriggerContentUri(JobInfo.TriggerContentUri(CalendarContract.CONTENT_URI, JobInfo.TriggerContentUri.FLAG_NOTIFY_FOR_DESCENDANTS)).setTriggerContentUpdateDelay(1500).setTriggerContentMaxDelay(20_000).build()
        runCatching { jobs(c).schedule(i) }.onFailure { Log.w(TAG, "calendar", it) }
    }
    fun again(c: Context, job: Int) { if (job == PLANS) plans(c) }
}

/** Widgets that show the battery and the like are looked at again now and then, also while the app sleeps. */
class WidgetJob : JobService() {
    override fun onStartJob(p: JobParameters): Boolean { Phone.later { try { Phone.look(this); Widgets.lives(this) } finally { Watch.again(this, p.jobId); jobFinished(p, false) } }; return true }
    override fun onStopJob(p: JobParameters) = false
}

/** The clock was set, the next alarm is another one, or a new day has begun. */
class WakeReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        TimeZone.setDefault(null); Watch.midnight(c); val r = goAsync()
        Phone.later { try { Phone.look(c.applicationContext); Widgets.lives(c.applicationContext) } finally { r?.finish() } }
    }
}

/** The next plans from the calendars on this phone. They are only read when the user has allowed it, and they never leave the phone. */
object Plans {
    fun may(c: Context) = c.checkSelfPermission(Manifest.permission.READ_CALENDAR) == PackageManager.PERMISSION_GRANTED
    /** Times are those on the clock of the wall. null = we may not look. */
    fun next(c: Context): JSONArray? {
        if (!may(c)) return null
        val now = System.currentTimeMillis(); val day = 86_400_000L; val out = JSONArray(); val zone = TimeZone.getDefault()
        fun wall(t: Long) = t + zone.getOffset(t)
        val u = CalendarContract.Instances.CONTENT_URI.buildUpon().also { ContentUris.appendId(it, now - day); ContentUris.appendId(it, now + 30 * day) }.build()
        val what = arrayOf(CalendarContract.Instances.TITLE, CalendarContract.Instances.EVENT_LOCATION, CalendarContract.Instances.BEGIN, CalendarContract.Instances.END, CalendarContract.Instances.ALL_DAY, CalendarContract.Instances.DISPLAY_COLOR, CalendarContract.Instances.SELF_ATTENDEE_STATUS)
        runCatching {
            c.contentResolver.query(u, what, "${CalendarContract.Instances.VISIBLE} = 1", null, "${CalendarContract.Instances.BEGIN} ASC, ${CalendarContract.Instances.END} ASC")?.use { q ->
                while (q.moveToNext() && out.length() < 24) {
                    if (q.getInt(6) == CalendarContract.Attendees.ATTENDEE_STATUS_DECLINED) continue
                    // whole days are kept as midnight in Greenwich, wherever one is
                    val all = q.getInt(4) == 1; val from = q.getLong(2).let { if (all) it else wall(it) }; val to = q.getLong(3).let { if (all) it else wall(it) }; if (to <= wall(now)) continue
                    out.put(JSONObject().put("title", q.getString(0)?.trim()?.take(120).orEmpty()).put("place", q.getString(1)?.trim()?.take(120).orEmpty()).put("from", from).put("to", to).put("all", all).put("c", "#%06x".format(q.getInt(5) and 0xFFFFFF)))
                }
            }
        }.onFailure { Log.w(TAG, "calendar", it) }
        return out
    }
}

/**
 * Whether music is on, and what is playing as far as players tell everybody about it. Reading it out of every player would need access to all notifications; this app does without.
 * Works while the app is alive, for example as the wallpaper.
 */
object Music {
    private var title = ""; private var artist = ""; private var on = false; private var len = 0L; private var at = 0L; private var since = 0L; private var told = 0L; private var quiet = 0L
    /** the player that said something last */
    var app = "" ; private set

    fun begin(a: Application, changed: () -> Unit) {
        val m = a.getSystemService(AudioManager::class.java); val main = Handler(Looper.getMainLooper()); on = m.isMusicActive
        m.registerAudioPlaybackCallback(object : AudioManager.AudioPlaybackCallback() {
            override fun onPlaybackConfigChanged(all: List<AudioPlaybackConfiguration>) {
                val now = all.any { it.audioAttributes.usage == AudioAttributes.USAGE_MEDIA || it.audioAttributes.usage == AudioAttributes.USAGE_UNKNOWN } && m.isMusicActive; if (now == on) return
                val t = System.currentTimeMillis(); if (on) { at = place(t); quiet = t }; on = now; since = t
                // another player that doesn't tell its songs: the old name would be wrong
                if (now) main.postDelayed({ if (on && told < quiet) { title = ""; artist = ""; len = 0; at = 0; changed() } }, 2500)
                changed()
            }
        }, main)
        a.registerReceiver(object : BroadcastReceiver() {
            override fun onReceive(c: Context, i: Intent) {
                val t = System.currentTimeMillis(); val x = i.extras ?: return; told = t
                @Suppress("DEPRECATION") fun word(k: String) = (x.get(k) as? CharSequence)?.toString()?.trim()?.take(120)
                @Suppress("DEPRECATION") fun number(vararg k: String) = k.firstNotNullOfOrNull { x.get(it) as? Number }?.toLong()
                word("track")?.let { if (it != title) { at = 0; since = t }; title = it }; word("artist")?.let { artist = it }
                number("length", "duration")?.let { len = if (it in 1..7200) it * 1000 else it }; number("playbackPosition", "position")?.let { at = it.coerceAtLeast(0); since = t }
                if (x.containsKey("playing")) x.getBoolean("playing").let { if (it != on) { if (!it) at = place(t); on = it; since = t } }
                app = OF.entries.find { i.action.orEmpty().startsWith(it.key) }?.value ?: app; changed()
            }
        }, IntentFilter().apply { for (n in SAY) addAction(n) }, Context.RECEIVER_EXPORTED)
    }
    private fun place(now: Long) = if (on) at + (now - since) else at
    fun facts(): Any = if (title.isEmpty() && !on) JSONObject.NULL else JSONObject().put("title", title).put("artist", artist).put("app", app).put("on", on).put("len", len).put("at", at).put("when", if (on) since else 0)

    private val OF = mapOf("com.spotify.music" to "com.spotify.music", "com.sec" to "com.sec.android.app.music", "com.samsung" to "com.sec.android.app.music", "com.maxmpz" to "com.maxmpz.audioplayer")
    private val SAY = listOf("com.android.music", "com.sec.android.app.music", "com.samsung.sec.android.MusicPlayer", "com.samsung.MusicPlayer", "com.miui.player", "com.amazon.mp3", "com.jrtstudio.music", "com.tbig.playerpro", "com.musixmatch.android.lyrify")
        .flatMap { listOf("$it.metachanged", "$it.playstatechanged") } + listOf("com.spotify.music.metadatachanged", "com.spotify.music.playbackstatechanged", "com.maxmpz.audioplayer.TRACK_CHANGED")
}
