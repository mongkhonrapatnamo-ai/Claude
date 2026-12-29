package app.saltpaper

import android.graphics.Bitmap
import android.graphics.Canvas
import app.saltpaper.k.Eye
import app.saltpaper.k.Letters
import app.saltpaper.k.Stage
import app.saltpaper.shell.*
import org.junit.Assert.*
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.GraphicsMode
import java.io.File
import kotlin.math.min
import kotlin.math.sin

/** Draws the same things as rust/engine/tests/look.rs. With SALT_OUT set the pictures are kept there as k-….png next to the Rust ones. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
class LookTest {
    private val now = intArrayOf(2026, 12, 29, 2, 17, 36)
    private fun draw(dir: File, d: Doc, w: Int, h: Int, ms: Long): Bitmap = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888).also { Stage(dir, soft = true).draw(Canvas(it), d, ms, d.wrap(ms), Eye.cover(d, w.toFloat(), h.toFloat()), now) }
    private fun save(b: Bitmap, name: String) { System.getenv("SALT_OUT")?.let { File(it, "k-$name").outputStream().use { o -> b.compress(Bitmap.CompressFormat.PNG, 100, o) } } }

    @Test fun drawsFlatLayers() {
        val d = Doc("flat", "paper", 1080f, 1080f); d.bg = listOf(0xFF3FA9DC.toInt(), 0xFFCFEEFB.toInt())
        d.layers += Layer(1, "shape", "Sun", 800f, 260f, 260f, 260f).also { it.shape = "oval"; it.fill = 0xFFFF7657.toInt(); it.line = -1; it.lw = 14f }
        d.layers += Layer(2, "shape", "Card", 540f, 560f, 700f, 260f).also { it.shape = "rect"; it.round = 60f; it.fill = 0xE6FFFFFF.toInt(); it.r = -6f }
        d.layers += Layer(3, "text", "Thai", 540f, 560f, 0f, 0f).also { it.text = "ปิ่นน้ำที่นี่ ผู้ใหญ่กู้\nHello 17:36 ฟ้าใสๆ"; it.size = 84f; it.weight = 700; it.fill = 0xFF10151C.toInt(); it.r = -6f; val (w, h) = Letters.size(it.text, it.size, it.weight); it.w = w; it.h = h }
        d.layers += Layer(4, "shape", "Star", 200f, 240f, 240f, 240f).also { it.shape = "star"; it.fill = 0xFFFFD24A.toInt(); it.set("r", 1000, 180f, true) }
        d.layers += Layer(5, "draw", "Lines", 540f, 540f, 1080f, 1080f).also { it.strokes += Stroke(0xFF0068B0.toInt(), 40f, false, FloatArray(120) { i -> val x = 100f + i / 2 * 15; if (i % 2 == 0) x else 880 + sin(x / 60) * 60 }); it.strokes += Stroke(0xFF000000.toInt(), 30f, true, floatArrayOf(500f, 780f, 560f, 980f)) }
        val b = draw(File("."), d, 1080, 1080, 500); save(b, "flat.png")
        assertEquals(0xFFFF7657.toInt(), b.getPixel(800, 260)); assertEquals(0xFFFFD24A.toInt(), b.getPixel(200, 240)); assertTrue(b.getPixel(5, 1075) and 255 > 240)
    }

    /** All but the 3D ones: those need a real graphics card. */
    @Test fun drawsTheFlatSamples() {
        var n = 0
        for (f in File("../shell/src/main/assets/samples").listFiles()!!) {
            val d = Doc.parse(File(f, "project.json").readText()); d.layers.removeAll { it.model != null }; val k = min(720f / d.h, 500f / d.w)
            save(draw(f, d, (d.w * k).toInt(), (d.h * k).toInt(), 1600), "s-${f.name}.png"); n++
        }
        assertTrue(n >= 8)
    }
}
