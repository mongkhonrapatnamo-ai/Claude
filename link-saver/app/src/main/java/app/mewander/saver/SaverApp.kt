package app.mewander.saver

import android.app.Application
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.Handler
import android.os.Looper
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job as Watch
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import java.io.File
import java.io.IOException
import kotlin.concurrent.thread

enum class EngineState { Preparing, Ready, Updating, Broken }
enum class UpdateResult { Updated, Newest, Busy, Failed }

class SaverApp : Application() {
    val engine by lazy { Engine(this) }
    val pictures by lazy { Pictures(this, engine) }
    private val web = Web()
    val report = Report()
    val queue = JobQueue(3, ::work)
    val engineState = MutableStateFlow(EngineState.Preparing)
    val engineVersion = MutableStateFlow("")
    val picturesVersion = MutableStateFlow("")
    val thai = MutableStateFlow(false)
    val anyApp = MutableStateFlow(false)
    /** The names of the sites where the user is signed in. */
    val signedIn = MutableStateFlow(emptySet<String>())
    private val prefs by lazy { getSharedPreferences("saver", MODE_PRIVATE) }
    private val workDir by lazy { File(noBackupFilesDir, "work") }

    override fun onCreate() {
        super.onCreate()
        thai.value = prefs.getBoolean("thai", false)
        anyApp.value = prefs.getBoolean("anyApp", false)
        engineVersion.value = engine.version
        picturesVersion.value = pictures.version
        lookAtAccounts()
        // The queue waits until the engine is unpacked.
        thread(name = "prepare") {
            workDir.deleteRecursively()
            report.begin("engine", "engine")
            queue.pause {
                try {
                    engine.prepare()
                    engineVersion.value = engine.askVersion()
                    engineState.value = EngineState.Ready
                } catch (e: Exception) {
                    report.add("engine", e.stackTraceToString().take(1500))
                    engineState.value = EngineState.Broken
                }
            }
            // Clips can come in the meantime. A link with pictures waits for this by itself.
            try { pictures.prepare() } catch (e: Exception) { report.add("engine", e.stackTraceToString().take(1500)) }
            picturesVersion.value = pictures.version
        }
        CoroutineScope(SupervisorJob() + Dispatchers.Main).launch {
            queue.jobs.map { all -> all.any { !it.over } }.distinctUntilChanged().collect { busy ->
                // Android may refuse this when the app is not on the screen; the downloads still run then, for as long as it lets them.
                if (busy) runCatching { startForegroundService(Intent(this@SaverApp, KeepGoing::class.java)) }
            }
        }
    }

    /** The language of the app that opened this one, until one is chosen here. */
    fun speakLike(code: String?) { if (code != null && !prefs.contains("thai")) thai.value = code == "th" }
    fun setThai(on: Boolean) { thai.value = on; prefs.edit().putBoolean("thai", on).apply() }
    fun setAnyApp(on: Boolean) { anyApp.value = on; prefs.edit().putBoolean("anyApp", on).apply() }

    fun lookAtAccounts() { signedIn.value = Account.all.filter { it.signedIn(this) }.map { it.name }.toSet() }
    fun leave(a: Account) { a.leave(this); lookAtAccounts() }

    /** One link on its way: where it leads to, and in whose name the sites are asked. */
    private class Way(val job: Job, val link: String, val folder: File, val note: (String) -> Unit, val account: Account?, var pass: Pass?)

    /** First the clips, then the pictures. */
    private fun fetch(job: Job, key: String, folder: File, wish: Wish): List<File> {
        val note = { s: String -> report.add(key, s) }
        val link = try { Links.opened(job.link, engine::next) } catch (e: IOException) { note(e.toString()); throw Trouble(Problem.Offline) }
        if (link != job.link) note("leads to $link")
        if (Links.noPost(link)) throw Trouble(Problem.NoPost)
        if (Links.picture(link)) {
            queue.change(job.id) { it.copy(stage = Stage.Pictures) }
            web.picture(link, folder, { queue.cancelled(job.id) }, note)?.let { return listOf(it) }
            queue.change(job.id) { it.copy(stage = Stage.Looking) }
        }
        val account = Account.of(link)
        val way = Way(job, link, folder, note, account, if (job.shut) account?.pass(this) else null)
        val clips = try { clips(way, wish) } catch (e: Trouble) {
            if (queue.cancelled(job.id) || !e.problem.worthALook) throw e
            note("no clip (${e.problem}), looking for pictures")
            return pictures(way, e.problem)
        }
        if (Links.mixed(link)) try { return clips + pictures(way, null) } catch (e: Exception) { note("no pictures beside it ($e)") }
        return clips
    }

    /** Tries as a stranger first, so that an account is used only for what needs it. */
    private fun clips(way: Way, wish: Wish): List<File> {
        val (job, account) = way.job to way.account
        var round = 1
        while (true) {
            try {
                return engine.download(way.link, way.folder, wish, way.pass,
                    started = { p -> queue.onCancel(job.id) { engine.stop(p) } },
                    tell = { s -> queue.change(job.id) { it.copy(stage = s.stage, title = s.title ?: it.title, detail = s.detail ?: it.detail, got = s.got, total = s.total, speed = s.speed) } },
                    note = way.note)
            } catch (e: Trouble) {
                if (queue.cancelled(job.id)) throw e
                when (Then.after(e.problem, account != null, account?.signedIn(this) == true, way.pass != null, round++)) {
                    Then.Stop -> throw e
                    Then.AskToSignIn -> throw Trouble(Problem.Login)
                    // Unless the user signed in anew in the meantime.
                    Then.AskAgain -> { if (account?.pass(this)?.cookies == way.pass?.cookies) account?.let(::leave); throw Trouble(Problem.Expired) }
                    Then.GiveUp -> {
                        // Some sites do not take a phone's browser for this, so once more under the engine's own name.
                        way.pass = Pass(way.pass?.takeIf { it.browser != null }?.cookies ?: throw Trouble(Problem.Kept), null)
                        way.note("once more, signed in, under the engine's own name")
                    }
                    Then.TrySignedIn -> { way.pass = account?.pass(this) ?: throw Trouble(Problem.Login); way.note("once more, signed in to ${account.name}") }
                    Then.TryAgain -> { way.note("once more in a moment"); Thread.sleep(2500) }
                }
                if (queue.cancelled(job.id)) throw e
                way.folder.listFiles()?.forEach { it.delete() }
                queue.change(job.id) { it.copy(stage = Stage.Looking, detail = "", got = 0, total = 0, speed = 0) }
            }
        }
    }

    /** [clips]: what the clip engine said when it found none; null when there are some already. */
    private fun pictures(way: Way, clips: Problem?): List<File> {
        val job = way.job
        val pass = way.pass ?: way.account?.pass(this)?.takeIf { way.account.closed }
        if (way.account?.closed == true && pass == null) throw Trouble(if (clips == null || clips == Problem.NoClip || clips == Problem.Unsupported) Problem.Login else clips)
        queue.change(job.id) { it.copy(stage = Stage.Looking, got = 0, total = 0, speed = 0) }
        try {
            pictures.prepare()
            return pictures.download(way.link, way.folder, pass,
                started = { p -> queue.onCancel(job.id) { engine.stop(p) } },
                tell = { s -> queue.change(job.id) { it.copy(stage = s.stage, title = it.title ?: s.title, got = s.got, total = s.total) } },
                note = way.note)
        } catch (e: Trouble) {
            if (queue.cancelled(job.id)) throw e
            // Neither engine knows the site: the page itself says which picture stands for it.
            if (e.problem == Problem.Unsupported && clips == Problem.Unsupported) page(way)?.let { return listOf(it) }
            throw Trouble(Problem.ofBoth(clips, e.problem, pass != null))
        }
    }

    private fun page(way: Way): File? {
        val stopped = { queue.cancelled(way.job.id) }
        val at = try { web.main(way.link) } catch (e: IOException) { way.note("the page: $e"); null } ?: return null
        way.note("the page's main picture: $at")
        queue.change(way.job.id) { it.copy(stage = Stage.Pictures) }
        return web.picture(at, way.folder, stopped, way.note)
    }

    private fun work(job: Job) {
        val key = "job ${job.id}"
        val wish = if (job.wallpaper) Wish.Wallpaper else if (anyApp.value) Wish.AnyApp else Wish.Best
        report.begin(key, "$key  ${job.link}  $wish")
        val folder = File(workDir, job.id.toString()).apply { mkdirs() }
        val from = System.currentTimeMillis()
        try {
            for (f in fetch(job, key, folder, wish).map(Gallery::named)) {
                queue.change(job.id) { it.copy(stage = Stage.Saving) }
                val uri = Gallery.save(this, f) { queue.cancelled(job.id) } ?: break
                queue.change(job.id) { it.copy(saved = it.saved + uri.toString()) }
                report.add(key, "saved ${f.extension} ${f.length()} bytes")
                f.delete()
            }
        } catch (e: Exception) {
            if (e !is Trouble) report.add(key, e.toString())
            if (e.message.orEmpty().contains("ENOSPC")) throw Trouble(Problem.Space)
            throw e
        } finally {
            folder.deleteRecursively()
            val how = if (queue.cancelled(job.id)) "cancelled" else "ended"
            report.add(key, "$how after ${(System.currentTimeMillis() - from) / 1000} s")
        }
    }

    /** Call it from a thread of its own. */
    fun update(from: String = Engine.RELEASE, picturesFrom: String = Pictures.RELEASE): UpdateResult {
        report.begin("update", "update of the engines")
        return queue.pause {
            engineState.value = EngineState.Updating
            fun one(name: String, version: () -> String, update: () -> Boolean) = try {
                val old = version(); val new = update()
                report.add("update", "$name " + if (new) "$old -> ${version()}" else "$old is the newest")
                if (new) UpdateResult.Updated else UpdateResult.Newest
            } catch (e: Exception) {
                report.add("update", "$name $e")
                UpdateResult.Failed
            }
            try {
                val both = listOf(one("yt-dlp", engine::version) { engine.update(from) }, one("gallery-dl", pictures::version) { pictures.update(picturesFrom) })
                both.find { it == UpdateResult.Updated } ?: both.find { it == UpdateResult.Failed } ?: UpdateResult.Newest
            } finally {
                engineVersion.value = engine.version
                picturesVersion.value = pictures.version
                engineState.value = if (engine.program.exists()) EngineState.Ready else EngineState.Broken
            }
        } ?: UpdateResult.Busy
    }

    fun reportText() = report.text("Link Saver ${BuildConfig.VERSION_NAME}, yt-dlp ${engineVersion.value} (${engineState.value}), gallery-dl ${picturesVersion.value}, " +
        "${Build.MANUFACTURER} ${Build.MODEL}, Android ${Build.VERSION.RELEASE}, ${Build.SUPPORTED_ABIS.firstOrNull()}")
}

/** Android stops an app that is off the screen after a while. This keeps the downloads going until the last one is over. */
class KeepGoing : Service() {
    private var watch: Watch? = null
    private var latest = 0

    override fun onBind(i: Intent?) = null

    override fun onStartCommand(i: Intent?, flags: Int, startId: Int): Int {
        latest = startId
        val app = application as SaverApp
        val manager = getSystemService(NotificationManager::class.java)
        manager.createNotificationChannel(NotificationChannel("work", "Downloads", NotificationManager.IMPORTANCE_LOW))
        val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        fun note(left: Int): Notification = Notification.Builder(this, "work").setSmallIcon(R.drawable.arrow)
            .setContentTitle(words(app.thai.value).working(left)).setContentIntent(open).setOngoing(true).build()
        val left = { app.queue.jobs.value.count { !it.over } }
        if (Build.VERSION.SDK_INT >= 29) startForeground(1, note(left()), ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC) else startForeground(1, note(left()))
        watch?.cancel()
        watch = CoroutineScope(Dispatchers.Main).launch {
            app.queue.jobs.map { all -> all.count { !it.over } }.distinctUntilChanged().collect { n ->
                if (n == 0) stopSelf(latest) else manager.notify(1, note(n))
            }
        }
        return START_NOT_STICKY
    }

    /** Android gives this kind of work six hours a day. */
    override fun onTimeout(startId: Int, type: Int) { Handler(Looper.getMainLooper()).post { stopSelf() } }

    override fun onDestroy() { watch?.cancel(); super.onDestroy() }
}
