package app.saltpaper.judge

import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.*
import org.junit.Test

/** Made-up numbers: only the rules are checked here, never a real speed. */
class VerdictTest {
    private fun run(scene: String, language: String, mA: Double, late: Int, ram: Double, plugged: Boolean = false) = JSONObject().put("scene", scene).put("language", language).put("pictures", 1000 - late).put("missed", late)
        .put("mA", mA).put("mV", 4000).put("discharging", !plugged).put("ram", ram).put("cpu", 20).put("gap99", 9).put("startMs", 300).put("openMs", if (scene == "solid") 200 else -1)
    /** [k] and [r]: battery, late pictures, memory for the pages, then the same three for drawing. */
    private fun all(k: List<Number>, r: List<Number>, plugged: Boolean = false) = Verdict(JSONArray().also { a -> for (s in Verdict.ALL) for ((n, v) in listOf("Kotlin" to k, "Rust" to r)) { val i = if (s == "scroll") 0 else 3; a.put(run(s, n, v[i].toDouble(), v[i + 1].toInt(), v[i + 2].toDouble(), plugged)) } })

    @Test fun closerThanFifteenPercentIsADraw() = assertEquals("draw", all(listOf(400, 10, 200, 400, 10, 200), listOf(360, 12, 180, 440, 8, 220)).answer)
    @Test fun rustMustWinPagesAndDrawing() = assertEquals("rust", all(listOf(500, 60, 200, 500, 60, 200), listOf(300, 10, 100, 300, 10, 100)).answer)
    @Test fun rustOnlyInDrawingMeansBoth() = assertEquals("mix", all(listOf(400, 10, 200, 500, 60, 200), listOf(400, 10, 200, 300, 10, 100)).answer)
    @Test fun kotlinWins() = assertEquals("kotlin", all(listOf(300, 10, 100, 300, 10, 100), listOf(500, 60, 200, 500, 60, 200)).answer)
    @Test fun rustOnlyInThePagesIsStillKotlin() = assertEquals("draw", all(listOf(500, 60, 200, 400, 10, 200), listOf(300, 10, 100, 400, 10, 200)).answer)
    /** While charging nothing can be said about the battery, but the rest still counts. */
    @Test fun chargingLeavesTheBatteryOut() { val v = all(listOf(500, 60, 200, 500, 60, 200), listOf(300, 10, 100, 300, 10, 100), true); assertFalse(v.power().known); assertEquals("rust", v.answer) }
    @Test fun oneOddRunChangesNothing() {
        val a = JSONArray(); for (s in Verdict.ALL) for (n in listOf("Kotlin", "Rust")) { repeat(4) { a.put(run(s, n, 400.0, 10, 200.0)) }; a.put(run(s, n, if (n == "Rust") 4000.0 else 400.0, if (n == "Rust") 900 else 10, 200.0)) }
        assertEquals("draw", Verdict(a).answer)
    }
    @Test fun nothingMeasured() = assertEquals("none", Verdict(JSONArray()).answer)
}
