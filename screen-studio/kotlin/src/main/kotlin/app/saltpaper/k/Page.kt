package app.saltpaper.k

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.ImageDecoder
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Path
import android.graphics.PorterDuff
import android.graphics.PorterDuffXfermode
import android.graphics.RectF
import android.graphics.Shader
import android.graphics.Typeface
import app.saltpaper.shell.Doc
import app.saltpaper.shell.Layer
import app.saltpaper.shell.Place
import app.saltpaper.shell.Shell
import app.saltpaper.shell.Stroke
import app.saltpaper.shell.liveText
import java.io.File
import java.util.concurrent.Callable
import java.util.concurrent.Executors
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.cos
import kotlin.math.log2
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.sin

/** Page units to target pixels. */
class Eye(@JvmField val scale: Float, @JvmField val x: Float, @JvmField val y: Float) {
    companion object {
        /** Fills the target; what does not fit is cut off evenly. */
        fun cover(d: Doc, w: Float, h: Float) = max(w / d.w, h / d.h).let { Eye(it, (w - d.w * it) / 2, (h - d.h * it) / 2) }
    }
}

object Letters {
    private val faces = arrayOfNulls<Typeface>(4)
    @Synchronized fun face(weight: Int): Typeface { val i = if (weight < 450) 0 else if (weight < 550) 1 else if (weight < 650) 2 else 3; return faces[i] ?: Typeface.createFromAsset(Shell.app.assets, "font/Anuphan-${400 + i * 100}.ttf").also { faces[i] = it } }
    fun paint(size: Float, weight: Int) = Paint(Paint.ANTI_ALIAS_FLAG or Paint.SUBPIXEL_TEXT_FLAG or Paint.LINEAR_TEXT_FLAG).apply { typeface = face(weight); textSize = size; textAlign = Paint.Align.CENTER }

    /** Natural size of a text layer, in page units. */
    fun size(text: String, size: Float, weight: Int): Pair<Float, Float> { val p = paint(size, weight); val rows = text.split('\n'); return max(rows.maxOf { p.measureText(it) }, size * 0.3f) to rows.size * (p.descent() - p.ascent()) }
}

fun star(w: Float, h: Float) = Path().apply {
    for (i in 0 until 10) { val a = (PI * (i / 5.0 - 0.5)).toFloat(); val r = if (i % 2 == 0) 0.5f else 0.225f; val x = w * (0.5f + cos(a) * r); val y = h * (0.5f + sin(a) * r); if (i == 0) moveTo(x, y) else lineTo(x, y) }
    close()
}

/** A brush line through all points, rounded between them. */
fun strokePath(p: FloatArray, n: Int = p.size) = Path().apply {
    if (n < 2) return@apply
    moveTo(p[0], p[1])
    if (n < 6) { lineTo(p[n - 2] + if (n == 2) 0.01f else 0f, p[n - 1]); return@apply }
    var i = 2; while (i < n - 3) { quadTo(p[i], p[i + 1], (p[i] + p[i + 2]) / 2, (p[i + 1] + p[i + 3]) / 2); i += 2 }
    lineTo(p[n - 2], p[n - 1])
}

private val RUB = PorterDuffXfermode(PorterDuff.Mode.DST_OUT)
fun linePaint(s: Stroke) = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeWidth = s.w; strokeCap = Paint.Cap.ROUND; strokeJoin = Paint.Join.ROUND; if (s.e) xfermode = RUB else color = s.c }

/** Largest size a layer reaches, so its picture stays sharp. */
private fun biggest(l: Layer): Float = max(max(most(l, "sx", l.sx), most(l, "sy", l.sy)), 0.01f)
private fun most(l: Layer, p: String, b: Float) = l.keys[p]?.maxOf { abs(it.v) } ?: abs(b)
private fun step(v: Float) = 2f.pow(ceil(log2(v) * 2) / 2)

/**
 * Draws a whole project at one moment: background, then every layer from the back to the front.
 * One stage belongs to one place on the screen and to one thread. [soft] draws without the graphics card, for small still pictures.
 * [later] is called when something that was still being read has arrived; without it reading happens at once.
 */
class Stage(private val dir: File, private val soft: Boolean = false, private val edit: Boolean = false, private val later: (() -> Unit)? = null) {
    private abstract class Kept { open fun free() {} }
    private class Drawn(val sig: Int, val scale: Float, val b: Bitmap) : Kept()
    private class Words(val text: String, val size: Float, val weight: Int, val p: Paint, val rows: List<String>) : Kept()
    private class Star(val w: Float, val h: Float, val path: Path) : Kept()
    private class Film(val sig: Int) : Kept() { @Volatile var all: List<Bitmap> = emptyList() }
    private class Body(val src: String, val shot: Shot) : Kept() { var shown: Bitmap? = null; override fun free() = shot.close() }

    private val kept = HashMap<Int, Kept>()
    private val place = Place(); private val box = RectF(); private val fill = Paint(Paint.ANTI_ALIAS_FLAG); private val line = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeJoin = Paint.Join.ROUND }
    private val round = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeCap = Paint.Cap.ROUND }; private val pic = Paint(Paint.FILTER_BITMAP_FLAG or Paint.ANTI_ALIAS_FLAG); private val veil = Paint()
    private var back: Triple<Int, Int, Float>? = null; private val backPaint = Paint()

    /** The line under the finger right now, on top of layer [brushOn]. */
    var brush: Stroke? = null; var brushOn = 0; var brushSize = 0

    fun solid(id: Int): Shot? = (kept[id] as? Body)?.shot
    fun forget() { kept.values.forEach { it.free() }; kept.clear() }

    private fun file(name: String): File { require(!name.contains("..") && !name.startsWith("/")) { "bad name" }; return File(dir, "assets/$name") }

    private fun film(l: Layer, scale: Float): Film {
        val sig = (listOf(l.src) + l.frames.map { it.first }).hashCode(); (kept[l.id] as? Film)?.let { if (it.sig == sig) return it }
        val f = Film(sig); kept[l.id] = f; val k = biggest(l) * scale; val mw = (l.w * k).toInt().coerceIn(8, 4096); val mh = (l.h * k).toInt().coerceIn(8, 4096)
        val jobs = (if (l.frames.isEmpty()) listOf(l.src) else l.frames.map { it.first }).map { n -> Callable { runCatching { ImageDecoder.decodeBitmap(ImageDecoder.createSource(file(n))) { d, i, _ ->
            d.allocator = if (soft) ImageDecoder.ALLOCATOR_SOFTWARE else ImageDecoder.ALLOCATOR_DEFAULT; val w = i.size.width; val h = i.size.height; if (w > mw && h > mh) { val q = max(mw / w.toFloat(), mh / h.toFloat()); d.setTargetSize((w * q).toInt().coerceAtLeast(1), (h * q).toInt().coerceAtLeast(1)) } } }.getOrNull() } }
        if (later == null) f.all = POOL.invokeAll(jobs).mapNotNull { it.get() } else Thread { f.all = POOL.invokeAll(jobs).mapNotNull { it.get() }; later.invoke() }.start()
        return f
    }

    /** All finished lines of a drawing layer as one picture, so a page with thousands of lines stays quick. */
    private fun drawing(l: Layer, scale: Float): Drawn {
        val k = min(step(biggest(l) * scale), 4000f / max(l.w, l.h)); val last = l.strokes.lastOrNull(); val sig = listOf<Any?>(l.w, l.h, l.strokes.size, last?.c, last?.w, last?.e, last?.p?.contentHashCode()).hashCode(); val old = kept[l.id] as? Drawn
        if (old != null && old.sig == sig && (old.scale == k || (old.scale > k && old.scale < k * 3))) return old
        val w = ceil(l.w * k).toInt().coerceAtLeast(1); val h = ceil(l.h * k).toInt().coerceAtLeast(1)
        // one more line than before: only that one is added to the picture we have
        val grow = edit && old != null && old.scale == k && old.b.isMutable && grown?.let { it.first == l.id && it.second == l.strokes.size - 1 } == true
        val b = if (grow) old!!.b else Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888); val c = Canvas(b); c.scale(k, k)
        for (s in if (grow) listOf(last!!) else l.strokes) c.drawPath(strokePath(s.p), linePaint(s))
        grown = null
        return Drawn(sig, k, if (soft || edit) b else b.copy(Bitmap.Config.HARDWARE, false)).also { kept[l.id] = it }
    }
    private var grown: Pair<Int, Int>? = null
    /** The line under the finger became the last one of layer [id], which had [before] lines. */
    fun settle(id: Int, before: Int) { grown = id to before; brush = null }

    private fun ink(c: Int, o: Float) = c and 0xFFFFFF or (((c ushr 24) * o + 0.5f).toInt() shl 24)

    /** The last picture had everything in it. A model that is still being read is left out. */
    var whole = true; private set
    /** False when a moving model was not ready in time, so the last picture shows its old one again. */
    var fresh = true; private set

    fun draw(c: Canvas, d: Doc, ms: Long, at: Int, eye: Eye, now: IntArray) {
        whole = true; fresh = true; val s = eye.scale; c.save(); c.translate(eye.x, eye.y); c.scale(s, s)
        val a = d.bg.firstOrNull() ?: 0
        if (a ushr 24 > 0) {
            val b = d.bg.getOrElse(1) { a }; val key = Triple(a, b, d.h)
            if (back != key) { back = key; backPaint.shader = if (a == b) null else LinearGradient(0f, 0f, 0f, d.h, a, b, Shader.TileMode.CLAMP); backPaint.color = if (a == b) a else -1 }
            c.drawRect(0f, 0f, d.w, d.h, backPaint)
        }
        for (l in d.layers) {
            if (!l.on) continue
            val p = l.place(at, place); if (p.o <= 0.003f || p.sx == 0f || p.sy == 0f) continue
            c.save(); c.translate(p.x, p.y); if (p.r != 0f) c.rotate(p.r); c.scale(p.sx, p.sy); c.translate(-l.w / 2, -l.h / 2); one(c, l, p.o.coerceIn(0f, 1f), s, at, ms, now); c.restore()
        }
        c.restore(); if (kept.size > d.layers.size) kept.entries.removeAll { (id, k) -> d.layers.none { it.id == id }.also { if (it) k.free() } }
    }

    private fun one(c: Canvas, l: Layer, o: Float, s: Float, at: Int, ms: Long, now: IntArray) {
        when (l.type) {
            "shape" -> {
                if (l.shape == "line") { val r = l.h / 2; round.color = ink(l.fill, o); round.strokeWidth = l.h; c.drawLine(r, r, max(l.w - r, r + 0.01f), r, round); return }
                val inside = l.fill ushr 24 > 0; val edge = l.lw > 0 && l.line ushr 24 > 0; box.set(0f, 0f, l.w, l.h)
                val whole = inside && edge && o < 1; if (whole) { veil.alpha = (o * 255 + 0.5f).toInt(); c.saveLayer(-l.lw, -l.lw, l.w + l.lw, l.h + l.lw, veil) }; val q = if (whole) 1f else o
                val path = if (l.shape == "star") ((kept[l.id] as? Star)?.takeIf { it.w == l.w && it.h == l.h } ?: Star(l.w, l.h, star(l.w, l.h)).also { kept[l.id] = it }).path else null; val r = min(l.round, min(l.w, l.h) / 2).coerceAtLeast(0f)
                fun put(p: Paint) = when { path != null -> c.drawPath(path, p); l.shape == "oval" -> c.drawOval(box, p); else -> c.drawRoundRect(box, r, r, p) }
                if (inside) { fill.color = ink(l.fill, q); put(fill) }; if (edge) { line.color = ink(l.line, q); line.strokeWidth = l.lw; put(line) }; if (whole) c.restore()
            }
            "text" -> {
                val t = if (l.live.isEmpty()) l.text else liveText(l.live, now)
                val w = (kept[l.id] as? Words)?.takeIf { it.text == t && it.size == l.size && it.weight == l.weight } ?: Words(t, l.size, l.weight, Letters.paint(l.size, l.weight), t.split('\n')).also { kept[l.id] = it }
                val up = -w.p.ascent(); val row = up + w.p.descent(); var y = (l.h - row * w.rows.size) / 2 + up; w.p.color = ink(l.fill, o); for (r in w.rows) { c.drawText(r, l.w / 2, y, w.p); y += row }
            }
            "draw" -> {
                val b = drawing(l, s); val live = brush.takeIf { brushOn == l.id }; box.set(0f, 0f, b.b.width / b.scale, b.b.height / b.scale); val sheet = live != null && (o < 1 || live.e)
                if (sheet) { veil.alpha = (o * 255 + 0.5f).toInt(); c.saveLayer(box, veil) }; pic.alpha = if (sheet) 255 else (o * 255 + 0.5f).toInt(); c.drawBitmap(b.b, null, box, pic)
                if (live != null) { c.save(); c.clipRect(0f, 0f, l.w, l.h); c.drawPath(strokePath(live.p, brushSize), linePaint(live)); c.restore() }; if (sheet) c.restore()
            }
            "image" -> { val f = film(l, s).all; if (f.isEmpty()) return; box.set(0f, 0f, l.w, l.h); pic.alpha = (o * 255 + 0.5f).toInt(); c.drawBitmap(f[min(l.frame(ms), f.size - 1)], null, box, pic) }
            "model" -> {
                val m = l.model ?: return; val k = min(step(biggest(l) * s), 2048f / max(l.w, l.h)); val w = (l.w * k + 0.5f).toInt().coerceAtLeast(1); val h = (l.h * k + 0.5f).toInt().coerceAtLeast(1); val old = kept[l.id] as? Body
                val body = if (old != null && old.src == m.src && old.shot.w == w && old.shot.h == h) old else { old?.free(); Body(m.src, Shot(file(m.src), w, h, later)).also { kept[l.id] = it } }; val shot = body.shot
                val b = shot.picture(l, at, ms, soft); if (b == null) { if (shot.wrong == null) whole = false; return }; if (b === body.shown && l.moves()) fresh = false; body.shown = b; box.set(0f, 0f, l.w, l.h); pic.alpha = (o * 255 + 0.5f).toInt(); c.drawBitmap(b, null, box, pic)
            }
        }
    }

    companion object { private val POOL = Executors.newFixedThreadPool(4) { Thread(it, "pictures").apply { isDaemon = true } } }
}
