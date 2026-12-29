package app.saltpaper.shell

import org.json.JSONArray
import org.json.JSONObject
import java.util.TreeMap
import kotlin.math.max

/*
 * The project file: layers, keyframes and how a value is read at a moment in time.
 * The Rust twin is rust/engine/src/doc.rs; both are checked with scenes/check-time.json.
 */

const val LINEAR = 0
const val SMOOTH = 1
const val HOLD = 2

/** One keyframe: time in milliseconds, value, and how it moves on to the next one. */
class Key(@JvmField var t: Int, @JvmField var v: Float, @JvmField var e: Int = LINEAR)

fun at(keys: List<Key>, t: Int): Float {
    if (t <= keys[0].t) return keys[0].v
    var i = keys.size - 1
    while (keys[i].t > t) i--
    val a = keys[i]
    if (i + 1 >= keys.size) return a.v
    val b = keys[i + 1]
    val f = (t - a.t).toFloat() / max(1, b.t - a.t)
    return a.v + (b.v - a.v) * when (a.e) { HOLD -> 0f; SMOOTH -> f * f * (3f - 2f * f); else -> f }
}

object Ink {
    fun parse(s: String): Int {
        val v = s.removePrefix("#").toLong(16)
        return (if (s.length <= 7) v or 0xFF000000L else v).toInt()
    }
    fun hex(c: Int) = "#%08X".format(c)
}

/** Points are x, y, x, y … in page units. */
class Stroke(@JvmField val c: Int, @JvmField val w: Float, @JvmField val e: Boolean, @JvmField var p: FloatArray)

class Look(@JvmField var c: Int? = null, @JvmField var m: Float? = null, @JvmField var r: Float? = null)

/** The user's own changes to one part of a model: move (% of the model's size), turn (degrees) and size. */
class Part(@JvmField var on: Boolean = true) {
    @JvmField val v = floatArrayOf(0f, 0f, 0f, 0f, 0f, 0f, 1f)
    companion object { val FIELDS = arrayOf("tx", "ty", "tz", "rx", "ry", "rz", "s") }
}

class Model(@JvmField var src: String) {
    /** which pose plays; -1 = none */
    @JvmField var clip = 0
    @JvmField var speed = 1f
    @JvmField val v = floatArrayOf(-35f, 14f, 1f, 32f, -40f, 50f, 1f, 1f)
    @JvmField val mats = TreeMap<String, Look>()
    @JvmField val parts = TreeMap<String, Part>()
    companion object { val FIELDS = arrayOf("yaw", "pitch", "dist", "fov", "lyaw", "lpitch", "lpower", "amb") }
}

/** Where a layer is at one moment. */
class Place { @JvmField var x = 0f; @JvmField var y = 0f; @JvmField var sx = 1f; @JvmField var sy = 1f; @JvmField var r = 0f; @JvmField var o = 1f }

class Layer(@JvmField var id: Int, @JvmField var type: String, @JvmField var name: String, @JvmField var x: Float, @JvmField var y: Float, @JvmField var w: Float, @JvmField var h: Float) {
    @JvmField var on = true
    @JvmField var sx = 1f
    @JvmField var sy = 1f
    @JvmField var r = 0f
    @JvmField var o = 1f
    @JvmField var src = ""
    /** pictures of a moving image: file and how long it shows (ms) */
    @JvmField var frames: List<Pair<String, Int>> = emptyList()
    /** rect, oval, star or line */
    @JvmField var shape = ""
    @JvmField var fill = 0
    @JvmField var line = 0
    @JvmField var lw = 0f
    @JvmField var round = 0f
    @JvmField var text = ""
    @JvmField var size = 0f
    @JvmField var weight = 600
    /** text that follows the clock: a pattern such as HH:mm */
    @JvmField var live = ""
    @JvmField val strokes = ArrayList<Stroke>()
    @JvmField var model: Model? = null
    @JvmField val keys = TreeMap<String, ArrayList<Key>>()

    /** The value without keyframes. */
    fun base(prop: String): Float = when (prop) {
        "x" -> x; "y" -> y; "sx" -> sx; "sy" -> sy; "r" -> r; "o" -> o
        else -> model?.let { m ->
            val i = Model.FIELDS.indexOf(prop)
            if (i >= 0) m.v[i] else part(prop)?.let { (n, f) -> m.parts[n]?.v?.get(f) ?: if (f == 6) 1f else 0f }
        } ?: 0f
    }

    private fun part(prop: String): Pair<String, Int>? {
        if (!prop.startsWith("p:")) return null
        val c = prop.lastIndexOf(':'); if (c < 2) return null
        val f = Part.FIELDS.indexOf(prop.substring(c + 1))
        return if (f < 0) null else prop.substring(2, c) to f
    }

    private fun setBase(prop: String, v: Float) {
        when (prop) {
            "x" -> x = v; "y" -> y = v; "sx" -> sx = v; "sy" -> sy = v; "r" -> r = v; "o" -> o = v
            else -> {
                val m = model ?: return
                val i = Model.FIELDS.indexOf(prop)
                if (i >= 0) m.v[i] = v else part(prop)?.let { (n, f) -> m.parts.getOrPut(n) { Part() }.v[f] = v }
            }
        }
    }

    fun value(prop: String, t: Int): Float = keys[prop]?.let { at(it, t) } ?: base(prop)

    fun place(t: Int, p: Place = Place()): Place {
        if (keys.isEmpty()) { p.x = x; p.y = y; p.sx = sx; p.sy = sy; p.r = r; p.o = o; return p }
        p.x = value("x", t); p.y = value("y", t); p.sx = value("sx", t); p.sy = value("sy", t); p.r = value("r", t); p.o = value("o", t)
        return p
    }

    /** Changes a value. While animating a keyframe is made at [t]; otherwise the whole movement shifts along. */
    fun set(prop: String, t: Int, v: Float, animate: Boolean) {
        val k = keys[prop]
        if (animate) {
            if (k == null && t > 0) keys[prop] = arrayListOf(Key(0, base(prop), SMOOTH))
            key(prop, t, v)
        } else if (k != null) { val d = v - at(k, t); for (q in k) q.v += d } else setBase(prop, v)
    }

    fun key(prop: String, t: Int, v: Float) {
        val k = keys.getOrPut(prop) { ArrayList() }
        val i = k.binarySearchBy(t) { it.t }
        if (i >= 0) k[i].v = v else k.add(-i - 1, Key(t, v, if (i < -1) k[-i - 2].e else SMOOTH))
    }

    /** Every moment that has a keyframe, in order. */
    fun moments(): List<Int> = keys.values.flatten().map { it.t }.distinct().sorted()

    fun dropMoment(t: Int) {
        val gone = keys.filter { it.value.size == 1 && it.value[0].t == t }.map { it.key to it.value[0].v }
        for ((p, v) in gone) { keys.remove(p); setBase(p, v) }
        for (k in keys.values) k.removeAll { it.t == t }
    }

    fun moveMoment(from: Int, to: Int) {
        if (from == to) return
        for (k in keys.values) {
            val i = k.binarySearchBy(from) { it.t }; if (i < 0) continue
            val q = k.removeAt(i); q.t = to
            val j = k.binarySearchBy(to) { it.t }
            if (j >= 0) k[j] = q else k.add(-j - 1, q)
        }
    }

    fun easeAt(t: Int): Int = keys.values.firstNotNullOfOrNull { k -> k.find { it.t == t } }?.e ?: SMOOTH
    fun setEase(t: Int, e: Int) { for (k in keys.values) for (q in k) if (q.t == t) q.e = e }

    fun moves() = on && (keys.values.any { it.size > 1 } || frames.size > 1 || model?.let { it.clip >= 0 && it.speed != 0f } == true)

    /** Which picture of a moving image shows at [t] (it keeps its own rhythm). */
    fun frame(t: Long): Int {
        var all = 0L
        for (f in frames) all += max(10, f.second)
        if (all == 0L) return 0
        var left = Math.floorMod(t, all)
        for (i in frames.indices) { left -= max(10, frames[i].second); if (left < 0) return i }
        return 0
    }

    fun json(): JSONObject = JSONObject().apply {
        put("id", id); put("name", name); put("type", type); if (!on) put("on", false)
        num("x", x); num("y", y); num("sx", sx); num("sy", sy); num("r", r); num("o", o); num("w", w); num("h", h)
        if (src.isNotEmpty()) put("src", src)
        if (frames.isNotEmpty()) put("frames", JSONArray().also { a -> frames.forEach { a.put(JSONArray().put(it.first).put(it.second)) } })
        if (shape.isNotEmpty()) put("shape", shape)
        if (fill ushr 24 > 0) put("fill", Ink.hex(fill)); if (line ushr 24 > 0) put("line", Ink.hex(line))
        if (lw != 0f) num("lw", lw); if (round != 0f) num("round", round)
        if (text.isNotEmpty()) put("text", text); if (size != 0f) num("size", size)
        put("weight", weight); if (live.isNotEmpty()) put("live", live)
        if (strokes.isNotEmpty()) put("strokes", JSONArray().also { a -> strokes.forEach { s ->
            a.put(JSONObject().put("c", Ink.hex(s.c)).num("w", s.w).also { if (s.e) it.put("e", true) }.put("p", JSONArray().also { p -> s.p.forEach { v -> p.put(v.toDouble()) } })) } })
        model?.let { m -> put("model", JSONObject().apply {
            put("src", m.src); put("clip", m.clip); num("speed", m.speed)
            Model.FIELDS.forEachIndexed { i, f -> num(f, m.v[i]) }
            if (m.mats.isNotEmpty()) put("mats", JSONObject().also { o -> m.mats.forEach { (n, l) -> o.put(n, JSONObject().apply { l.c?.let { put("c", Ink.hex(it)) }; l.m?.let { num("m", it) }; l.r?.let { num("r", it) } }) } })
            if (m.parts.isNotEmpty()) put("parts", JSONObject().also { o -> m.parts.forEach { (n, p) -> o.put(n, JSONObject().apply { put("on", p.on); Part.FIELDS.forEachIndexed { i, f -> num(f, p.v[i]) } }) } })
        }) }
        if (keys.isNotEmpty()) put("keys", JSONObject().also { o -> keys.forEach { (n, k) -> o.put(n, JSONArray().also { a -> k.forEach { a.put(JSONArray().put(it.t).put(it.v.toDouble()).put(it.e)) } }) } })
    }

    companion object {
        fun read(j: JSONObject): Layer {
            val l = Layer(j.getInt("id"), j.getString("type"), j.optString("name"), j.f("x", 0f), j.f("y", 0f), j.f("w", 1f), j.f("h", 1f))
            l.on = j.optBoolean("on", true); l.sx = j.f("sx", 1f); l.sy = j.f("sy", 1f); l.r = j.f("r", 0f); l.o = j.f("o", 1f)
            l.src = j.optString("src")
            j.optJSONArray("frames")?.let { a -> l.frames = List(a.length()) { i -> a.getJSONArray(i).let { it.getString(0) to it.getInt(1) } } }
            l.shape = j.optString("shape"); l.fill = j.ink("fill") ?: 0; l.line = j.ink("line") ?: 0; l.lw = j.f("lw", 0f); l.round = j.f("round", 0f)
            l.text = j.optString("text"); l.size = j.f("size", 0f); l.weight = j.optInt("weight", 600); l.live = j.optString("live")
            j.optJSONArray("strokes")?.let { a -> for (i in 0 until a.length()) a.getJSONObject(i).let { s ->
                val p = s.getJSONArray("p"); l.strokes += Stroke(s.ink("c") ?: 0, s.f("w", 1f), s.optBoolean("e"), FloatArray(p.length()) { p.getDouble(it).toFloat() }) } }
            j.optJSONObject("model")?.let { o -> l.model = Model(o.getString("src")).apply {
                clip = o.optInt("clip", 0); speed = o.f("speed", 1f)
                Model.FIELDS.forEachIndexed { i, f -> v[i] = o.f(f, v[i]) }
                o.optJSONObject("mats")?.let { m -> for (n in m.keys()) m.getJSONObject(n).let { q -> mats[n] = Look(q.ink("c"), if (q.has("m")) q.f("m", 0f) else null, if (q.has("r")) q.f("r", 0f) else null) } }
                o.optJSONObject("parts")?.let { m -> for (n in m.keys()) m.getJSONObject(n).let { q -> parts[n] = Part(q.optBoolean("on", true)).also { p -> Part.FIELDS.forEachIndexed { i, f -> p.v[i] = q.f(f, p.v[i]) } } } }
            } }
            j.optJSONObject("keys")?.let { o -> for (n in o.keys()) { val a = o.getJSONArray(n)
                val k = ArrayList<Key>(a.length()); for (i in 0 until a.length()) a.getJSONArray(i).let { k += Key(it.getInt(0), it.getDouble(1).toFloat(), it.optInt(2, 0)) }
                k.sortBy { it.t }; if (k.isNotEmpty()) l.keys[n] = k } }
            return l
        }
    }
}

class Doc(@JvmField var name: String, @JvmField var kind: String, @JvmField var w: Float, @JvmField var h: Float) {
    @JvmField var dur = 4000
    /** loop, swing (there and back) or once */
    @JvmField var loop = "loop"
    /** one or two colours; clear = see-through */
    @JvmField var bg = listOf(-1)
    @JvmField val layers = ArrayList<Layer>()

    fun nextId() = (layers.maxOfOrNull { it.id } ?: 0) + 1
    fun moves() = layers.any { it.moves() }

    /** The moment on the timeline after [ms] of playing. */
    fun wrap(ms: Long): Int {
        val d = max(1, dur).toLong()
        return when (loop) { "once" -> ms.coerceIn(0, d); "swing" -> Math.floorMod(ms, d * 2).let { if (it > d) d * 2 - it else it }; else -> Math.floorMod(ms, d) }.toInt()
    }

    fun text(): String = JSONObject().apply {
        put("v", 1); put("name", name); put("kind", kind); num("w", w); num("h", h); put("dur", dur); put("loop", loop)
        put("bg", JSONArray().also { a -> bg.forEach { a.put(Ink.hex(it)) } }); put("layers", JSONArray().also { a -> layers.forEach { a.put(it.json()) } })
    }.toString()

    companion object {
        fun parse(s: String): Doc {
            val j = JSONObject(s)
            require(j.optInt("v", 1) <= 1) { "made by a newer version" }
            val d = Doc(j.optString("name"), j.optString("kind", "paper"), j.f("w", 1080f), j.f("h", 2340f))
            d.dur = j.optInt("dur", 4000).coerceIn(200, 600_000); d.loop = j.optString("loop").ifEmpty { "loop" }
            j.optJSONArray("bg")?.let { a -> d.bg = List(a.length()) { Ink.parse(a.getString(it)) } }
            j.optJSONArray("layers")?.let { a -> for (i in 0 until a.length()) d.layers += Layer.read(a.getJSONObject(i)) }
            return d
        }
    }
}

private fun JSONObject.f(k: String, d: Float) = optDouble(k, d.toDouble()).toFloat()
private fun JSONObject.ink(k: String): Int? = optString(k).takeIf { it.isNotEmpty() }?.let { Ink.parse(it) }
private fun JSONObject.num(k: String, v: Float): JSONObject = put(k, if (v.isFinite()) v.toDouble() else 0.0)
