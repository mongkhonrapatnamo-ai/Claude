package app.saltpaper

import app.saltpaper.shell.*
import org.json.JSONObject
import org.junit.Assert.*
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import java.io.File

@RunWith(RobolectricTestRunner::class)
class DocTest {
    @Test fun sameAnswersAsRust() {
        val v = JSONObject(File("../scenes/check-time.json").readText())
        val d = Doc.parse(v.getJSONObject("doc").toString())
        v.getJSONArray("wrap").let { a -> for (i in 0 until a.length()) a.getJSONArray(i).let { d.loop = it.getString(0); assertEquals("$it", it.getInt(2), d.wrap(it.getLong(1))) } }
        d.loop = "loop"
        v.getJSONArray("values").let { a -> for (i in 0 until a.length()) a.getJSONArray(i).let { assertEquals("$it", it.getDouble(3).toFloat(), d.layers[it.getInt(0)].value(it.getString(1), it.getInt(2)), 1e-3f) } }
        v.getJSONArray("frames").let { a -> for (i in 0 until a.length()) a.getJSONArray(i).let { assertEquals("$it", it.getInt(2), d.layers[it.getInt(0)].frame(it.getLong(1))) } }
        assertEquals(d.text(), Doc.parse(d.text()).text())
    }

    @Test fun keysFollowTheHand() {
        val l = Layer(1, "shape", "a", 100f, 50f, 10f, 10f)
        l.set("x", 0, 110f, false); assertEquals(110f, l.x)
        l.set("x", 1000, 210f, true)
        assertEquals(listOf(110f, 210f, 160f), listOf(l.value("x", 0), l.value("x", 1000), l.value("x", 500)))
        l.set("x", 1000, 220f, false)
        assertEquals(listOf(120f, 220f), listOf(l.value("x", 0), l.value("x", 1000)))
        l.moveMoment(1000, 500); assertEquals(listOf(0, 500), l.moments())
        l.dropMoment(0); l.dropMoment(500); assertTrue(l.keys.isEmpty()); assertEquals(220f, l.x)
    }
}
