package app.mewander.saver

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.update
import kotlin.concurrent.thread

enum class Stage { Waiting, Looking, Loading, Joining, /** [Job.got] of [Job.total] pictures are here. */ Pictures, Saving, Done, Failed, Cancelled }

data class Job(
    val id: Int,
    val link: String,
    val stage: Stage = Stage.Waiting,
    val title: String? = null,
    val got: Long = 0,
    val total: Long = 0,
    val speed: Long = 0,
    val detail: String = "",
    val problem: Problem? = null,
    val wallpaper: Boolean = false,
    /** The site turned a stranger away from this one before. */
    val shut: Boolean = false,
    /** Where the finished files are in the gallery. */
    val saved: List<String> = emptyList(),
) {
    val over get() = stage == Stage.Done || stage == Stage.Failed || stage == Stage.Cancelled
    /** Those that can be looked at: a wallpaper is seen, not heard. */
    val toSee get() = saved.filter { "/video/" in it || "/images/" in it }
}

/** What came of the links that were asked for. [all] = every one of them. */
data class Came(val files: List<String>, val all: Boolean) {
    companion object {
        /**
         * Null as long as one of the [wanted] links (as [Links.same] names them) is still on its way. A second try counts instead of the first, and
         * what was cleared from the list counts no more.
         */
        fun of(wanted: Collection<String>, jobs: List<Job>): Came? {
            val mine = wanted.mapNotNull { key -> jobs.lastOrNull { Links.same(it.link) == key } }
            if (mine.isEmpty() || mine.any { !it.over }) return null
            return Came(mine.flatMap { it.toSee }, mine.all { it.stage == Stage.Done })
        }
    }
}

class Trouble(val problem: Problem) : Exception(problem.name)

/** What to do when a link did not work. */
enum class Then { Stop, TryAgain, TrySignedIn, AskToSignIn, AskAgain, GiveUp;
    companion object {
        /** How sites turn strangers away. */
        private val shut = setOf(Problem.Login, Problem.Refused, Problem.Robot, Problem.Other)

        /** [account]: one can sign in to that site here. [known]: this try was made signed in. [round] counts the tries from 1. */
        fun after(p: Problem, account: Boolean, signedIn: Boolean, known: Boolean, round: Int): Then = when {
            known -> when (p) { Problem.Expired -> AskAgain; Problem.Gone, in shut -> GiveUp; else -> Stop }
            // A post for friends only looks to others as if it was gone.
            signedIn && (p in shut || p == Problem.Gone) -> TrySignedIn
            account && p in shut -> AskToSignIn
            // YouTube asks this now and then, and lets the next try through.
            p == Problem.Robot && round < 3 -> TryAgain
            else -> Stop
        }
    }
}

/** Runs a few jobs at a time, in the order they came. [work] does one job and returns when it is finished. */
class JobQueue(private val atOnce: Int, private val work: (Job) -> Unit) {
    private val lock = Any()
    private val list = MutableStateFlow<List<Job>>(emptyList())
    private val stops = HashMap<Int, () -> Unit>()
    private var running = 0
    private var next = 1
    private var held = false
    val jobs: StateFlow<List<Job>> = list

    /** Adds the links that are not on the way already; returns how many were added. */
    fun add(links: List<String>, wallpaper: Boolean = false): Int {
        val added = synchronized(lock) {
            val busy = list.value.filter { !it.over }.map { Links.same(it.link) }.toSet()
            links.filter { Links.same(it) !in busy }.map { Job(next++, it, wallpaper = wallpaper) }.also { new -> list.update { it + new } }
        }
        start()
        return added.size
    }

    fun change(id: Int, how: (Job) -> Job) = synchronized(lock) {
        list.update { all -> all.map { if (it.id == id && !it.over) how(it) else it } }
    }

    fun get(id: Int): Job? = list.value.find { it.id == id }
    fun cancelled(id: Int) = get(id)?.let { it.stage == Stage.Cancelled } ?: true

    /** What stops the job that is running. It is called at once if the job was cancelled before this. */
    fun onCancel(id: Int, stop: () -> Unit) {
        val late = synchronized(lock) { cancelled(id).also { if (!it) stops[id] = stop } }
        if (late) stop()
    }

    fun cancel(id: Int) {
        val stop = synchronized(lock) { change(id) { it.copy(stage = Stage.Cancelled) }; stops.remove(id) }
        stop?.invoke()
    }

    fun retry(id: Int) {
        synchronized(lock) {
            val old = get(id)?.takeIf { it.over } ?: return
            list.update { all -> all.map { if (it.id == id) Job(next++, old.link, title = old.title, wallpaper = old.wallpaper, shut = old.problem in setOf(Problem.Login, Problem.Expired, Problem.Kept)) else it } }
        }
        start()
    }

    fun clearFinished() = synchronized(lock) { list.update { all -> all.filter { !it.over } } }

    /** Keeps new jobs waiting, for as long as [during] takes; does nothing and returns null when one is running. */
    fun <T> pause(during: () -> T): T? {
        synchronized(lock) { if (running > 0 || held) return null; held = true }
        try { return during() } finally { synchronized(lock) { held = false }; start() }
    }

    private fun start() {
        while (true) {
            val job = synchronized(lock) {
                if (held || running >= atOnce) return
                val j = list.value.find { it.stage == Stage.Waiting } ?: return
                running++
                change(j.id) { it.copy(stage = Stage.Looking) }
                j
            }
            thread(name = "job-${job.id}") {
                try {
                    work(job)
                    change(job.id) { it.copy(stage = Stage.Done) }
                } catch (e: Trouble) {
                    change(job.id) { it.copy(stage = Stage.Failed, problem = e.problem) }
                } catch (e: Exception) {
                    change(job.id) { it.copy(stage = Stage.Failed, problem = Problem.Other, detail = e.toString()) }
                } finally {
                    synchronized(lock) { running--; stops.remove(job.id) }
                    start()
                }
            }
        }
    }
}
