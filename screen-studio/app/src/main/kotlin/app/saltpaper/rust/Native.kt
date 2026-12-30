package app.saltpaper.rust

import android.app.Application
import android.view.Surface
import app.saltpaper.shell.Phone
import app.saltpaper.shell.Trial
import org.json.JSONArray
import org.json.JSONObject
import java.nio.ByteBuffer
import java.util.concurrent.atomic.AtomicInteger

/** The app itself: libsalt.so, written in Rust. Pages and wallpapers are numbers that Rust gave us, everything else goes through [ask]. */
object Native {
    external fun start(gl: Boolean): Boolean
    external fun name(): String?
    external fun talk(json: String): String?
    external fun pixels(key: Int, n: Int, out: ByteBuffer): Boolean
    external fun app(): Long
    external fun appSurface(app: Long, s: Surface?, w: Int, h: Int, density: Float, top: Float, bottom: Float): Boolean
    external fun appTouch(app: Long, id: Int, phase: Int, held: Int, x: Float, y: Float)
    external fun appEvent(app: Long, json: String)
    external fun appFrame(app: Long, now: Double): Double
    external fun appSay(app: Long): String?
    external fun appEnd(app: Long)
    external fun paper(): Long
    external fun paperSurface(p: Long, s: Surface?, w: Int, h: Int): Boolean
    external fun paperFrame(p: Long, locked: Boolean, up: Long, saver: Boolean): Long
    external fun paperAhead(p: Long, locked: Boolean): Boolean
    external fun paperRest(p: Long)
    external fun paperEnd(p: Long)

    lateinit var app: Application private set
    private var trial: Trial? = null; private val left = AtomicInteger(3)

    /**
     * Loads the library once and tells it where the files are. If the phone's Vulkan driver took the app down last time, OpenGL is used from then on.
     * It takes a moment: not for the main thread.
     */
    private val open: Boolean by lazy {
        System.loadLibrary("salt"); val t = Trial(app, "gl"); trial = t; val ok = start(t.second)
        val (w, h) = Phone.screen(app)
        // what the first version kept in Android's own settings
        val old = app.getSharedPreferences("state", 0).getString("state", null)
        val b = raw(JSONObject().put("ask", "begin").put("files", app.filesDir.path).put("cache", app.cacheDir.path).put("w", w).put("h", h).put("old", old ?: JSONObject.NULL))
        (b as? JSONObject)?.optJSONArray("zones")?.let { z -> Phone.zones = List(z.length()) { z.getString(it) } }
        raw(Phone.facts(app).put("ask", "facts")); ok
    }
    fun ready() = open
    /** So many pictures have come out well. */
    fun drawn(n: Int = 1) { if (left.get() > 0 && left.addAndGet(-n) <= 0) trial?.works() }
    fun begin(a: Application) { app = a }

    class Refused(why: String) : Exception(why)
    private fun raw(q: JSONObject): Any? {
        val a = talk(q.toString()) ?: throw Refused("no answer")
        val v = org.json.JSONTokener(a).nextValue(); if (v is JSONObject && v.has("error")) throw Refused(v.getString("error")); return v
    }
    /** One question to the Rust side: [what] with its details. Not for the main thread. */
    fun ask(what: String, vararg more: Pair<String, Any?>): Any? { ready(); val q = JSONObject().put("ask", what); for ((k, v) in more) q.put(k, v ?: JSONObject.NULL); return raw(q) }
    fun slip(what: String, vararg more: Pair<String, Any?>) = ask(what, *more) as JSONObject
    fun list(what: String, vararg more: Pair<String, Any?>) = ask(what, *more) as JSONArray
    fun tell(facts: JSONObject) { ready(); raw(facts.put("ask", "facts")) }

    /** A word in the language of the app. */
    fun word(k: String): String = runCatching { slip("words", "keys" to JSONArray().put(k)).optString(k, k) }.getOrDefault(k)
}

class SaltApp : Application() { override fun onCreate() { super.onCreate(); Native.begin(this); Phone.watch(this) } }
