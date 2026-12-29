package app.saltpaper.judge

import org.json.JSONArray
import org.json.JSONObject
import kotlin.math.abs
import kotlin.math.max

/** Kotlin is always the first of a pair, Rust the second. */
class Two(val k: Double, val r: Double) {
    val known get() = k.isFinite() && r.isFinite()
    /** Smaller is better in everything that is measured. Less than [near] apart, or closer than 15 %, is a draw. 0 = draw, 1 = Kotlin, 2 = Rust. */
    fun better(near: Double): Int = if (!known || abs(k - r) < near || abs(k - r) < 0.15 * max(abs(k), abs(r))) 0 else if (k < r) 1 else 2
    val apart get() = if (!known || max(k, r) <= 0) 0.0 else abs(k - r) / max(k, r)
}

/** What all runs together say. [runs] are the answers of the two prototypes, as they came. */
class Verdict(val runs: JSONArray) {
    companion object { val DRAWN = listOf("flat", "solid", "paper"); val ALL = listOf("scroll") + DRAWN }
    private val all = List(runs.length()) { runs.getJSONObject(it) }.filter { it.optInt("pictures") > 0 }

    /** Middle value of all runs of one kind: one odd run changes nothing. */
    private fun middle(scenes: List<String>, language: String, f: (JSONObject) -> Double): Double {
        val each = scenes.mapNotNull { s -> all.filter { it.optString("scene") == s && it.optString("language") == language }.map(f).filter { it.isFinite() && it >= 0 }.sorted().takeIf { it.isNotEmpty() }?.let { v -> if (v.size % 2 == 1) v[v.size / 2] else (v[v.size / 2 - 1] + v[v.size / 2]) / 2 } }
        return if (each.size < scenes.size) Double.NaN else each.average()
    }
    private fun two(scenes: List<String>, f: (JSONObject) -> Double) = Two(middle(scenes, "Kotlin", f), middle(scenes, "Rust", f))

    /** Milliwatts of the whole phone; unknown while it is being charged, or when the phone doesn't tell. */
    fun power(s: List<String> = ALL) = two(s) { if (it.optBoolean("discharging") && it.optDouble("mA") > 1) it.getDouble("mA") * it.optDouble("mV") / 1000 else Double.NaN }
    /** Pictures that came too late, in %. */
    fun late(s: List<String> = ALL) = two(s) { val m = it.optDouble("missed"); 100 * m / (m + it.optDouble("pictures")) }
    fun ram(s: List<String> = ALL) = two(s) { it.optDouble("ram") }
    fun cpu(s: List<String> = ALL) = two(s) { it.optDouble("cpu") }
    /** The longest waits for a new picture: only one in a hundred takes longer. */
    fun worst(s: List<String>) = two(s) { it.optDouble("gap99") }
    fun start() = two(listOf("scroll")) { it.optDouble("startMs") }
    fun open() = two(listOf("solid")) { it.optDouble("openMs") }

    /** Battery, smoothness and memory decide; positive = Rust is ahead. */
    private fun score(s: List<String>): Int = listOf(power(s).better(20.0), late(s).better(1.0), ram(s).better(5.0)).sumOf { if (it == 2) 1 else if (it == 1) -1 else 0 as Int }

    /** "kotlin", "draw" (so Kotlin), "rust", "mix" (Kotlin pages, Rust engine) or "none" when something is missing. */
    val answer: String = if (!late().known || !ram().known) "none" else { val pages = score(listOf("scroll")); val drawn = score(DRAWN); if (pages > 0 && drawn > 0) "rust" else if (drawn > 0) "mix" else if (drawn < 0 || pages < 0) "kotlin" else "draw" }
}
