package app.saltpaper.k

import android.os.Handler
import android.os.Looper
import androidx.compose.foundation.gestures.calculateCentroid
import androidx.compose.foundation.gestures.calculatePan
import androidx.compose.foundation.gestures.calculateZoom
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.clipRect
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.input.pointer.PointerInputScope
import app.saltpaper.shell.Doc
import app.saltpaper.shell.Layer
import app.saltpaper.shell.Model
import app.saltpaper.shell.Place
import app.saltpaper.shell.Shell
import app.saltpaper.shell.Store
import app.saltpaper.shell.liveText
import java.io.File
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.atan2
import kotlin.math.cos
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sin
import app.saltpaper.shell.Stroke as Line

enum class Tool { Move, Brush, Rub, Shape, Solid }

fun textBox(l: Layer) { val t = if (l.live.isEmpty()) l.text else liveText(l.live, intArrayOf(2026, 12, 30, 3, 20, 48)); val (w, h) = Letters.size(t, l.size, l.weight); l.w = w; l.h = h }

private fun turned(v: Offset, deg: Float): Offset { val a = deg * PI.toFloat() / 180; val s = sin(a); val c = cos(a); return Offset(v.x * c - v.y * s, v.x * s + v.y * c) }
/** A point of the page as seen from a layer's own middle, and back. */
private fun into(p: Place, q: Offset): Offset { val d = turned(q - Offset(p.x, p.y), -p.r); return Offset(d.x / p.sx, d.y / p.sy) }
private fun out(p: Place, v: Offset): Offset = Offset(p.x, p.y) + turned(Offset(v.x * p.sx, v.y * p.sy), p.r)
private fun angle(v: Offset) = atan2(v.y, v.x) * 180 / PI.toFloat()

/**
 * The studio: one open project, what is chosen in it and what the fingers do. All lengths on the screen are in dp.
 * The project itself is a plain object; [version] tells the pages that something in it changed.
 */
class Editor(val id: String, private val s: Salt) {
    private sealed interface Grab { data object None : Grab; data object Rest : Grab; data object Brush : Grab; class Move(val at: Offset, val x: Float, val y: Float) : Grab; class Size(val d: Float, val sx: Float, val sy: Float) : Grab
        class Turn(val a: Float, val r: Float) : Grab; class Orbit(var at: Offset, val yaw: Float, val pitch: Float) : Grab; class Pan(val at: Offset, val pan: Offset) : Grab }

    private val dir = Store.dir(id); private val file = File(dir, "project.json"); private val main = Handler(Looper.getMainLooper())
    var doc = Doc.parse(file.readText()); private set
    val stage = Stage(dir, edit = true, later = { main.post(::touch) })
    var version by mutableIntStateOf(0); private set
    var sel by mutableStateOf<Int?>(null); var animate by mutableStateOf(false); var tool by mutableStateOf(Tool.Move); var tab by mutableStateOf("place"); var list by mutableStateOf(false)
    var t by mutableIntStateOf(0); var playing by mutableStateOf(false); private set; private var from = -1L; private var ms = 0L
    var ink by mutableIntStateOf(0xFF0068B0.toInt()); var width by mutableFloatStateOf(24f); var rub by mutableFloatStateOf(60f); var mat by mutableStateOf(""); var part by mutableStateOf(""); var second by mutableStateOf(false)
    private var saved = doc.text(); private val undo = ArrayDeque<String>(); private val redo = ArrayDeque<String>(); private var dirty = false
    private var zoom = 1f; private var pan = Offset.Zero; private var grab: Grab = Grab.None; private var snapX = false; private var snapY = false; private var turnAt: Offset? = null; private var sizeAt = Offset.Zero

    init { doc.layers.singleOrNull()?.takeIf { it.model != null }?.let { sel = it.id; tab = "camera" } }

    fun touch() { version++ }
    fun say(t: String) = s.say(t)
    val canUndo get() = undo.isNotEmpty(); val canRedo get() = redo.isNotEmpty()

    /** The file changed on disk: something was brought in. */
    fun again() {
        val d = runCatching { Doc.parse(file.readText()) }.getOrNull() ?: return; val new = d.layers.find { l -> doc.layers.none { it.id == l.id } }
        undo += saved; redo.clear(); saved = d.text(); doc = d; stage.forget(); if (new != null) { choose(new); tool = Tool.Move }; touch()
    }
    fun save() { commit(); if (!dirty) return; dirty = false; val f = File(dir, "project.tmp"); f.writeText(saved); f.renameTo(file) }
    fun close() = stage.forget()

    fun commit() { val now = doc.text(); if (now == saved) return; undo += saved; saved = now; if (undo.size > 60) undo.removeFirst(); redo.clear(); dirty = true; touch() }
    fun step(back: Boolean) {
        commit(); val text = (if (back) undo else redo).removeLastOrNull() ?: return; (if (back) redo else undo) += saved; saved = text; doc = Doc.parse(text); dirty = true; if (doc.layers.none { it.id == sel }) sel = null; touch()
    }
    /** One step back inside the editor; false = nothing left to close. */
    fun back(): Boolean { if (list) list = false else if (playing) playing = false else if (tool != Tool.Move) tool = Tool.Move else return false; return true }

    fun layer(): Layer? = sel?.let { i -> doc.layers.find { it.id == i } }
    fun set(prop: String, v: Float) { playing = false; layer()?.set(prop, t, v, animate); touch() }
    fun change(f: (Layer) -> Unit) { layer()?.let(f); touch() }
    fun model(f: (Model) -> Unit) { layer()?.model?.let(f); touch() }
    fun choose(l: Layer?) { sel = l?.id; tab = if (l?.model != null) "camera" else "place" }
    fun add(l: Layer): Layer { l.id = doc.nextId(); sel = l.id; doc.layers += l; touch(); return l }

    // -------------------------------------------------------------------------------------------- time

    fun play() { if (playing) { playing = false; return }; if (doc.loop == "once" && t >= doc.dur) t = 0; from = -1; playing = true }
    /** Called for every picture while playing. */
    fun tick(now: Long) { if (from < 0) from = now - t; ms = now - from; t = doc.wrap(ms); if (doc.loop == "once" && ms > doc.dur) playing = false }

    // -------------------------------------------------------------------------------------------- words

    fun type(l: Layer, all: Boolean = false) { val i = l.id; s.type(l.text, one = false, all = all) { text, done ->
        doc.layers.find { it.id == i }?.let { it.text = text; it.live = ""; textBox(it) }; if (done) { doc.layers.removeAll { it.id == i && it.text.isBlank() }; if (doc.layers.none { it.id == sel }) sel = null; commit() }; touch() } }
    fun rename() = s.type(doc.name, one = true, all = false) { text, done -> if (text.isNotBlank()) doc.name = text.trim(); if (done) commit(); touch() }

    // -------------------------------------------------------------------------------------------- the page

    /** Where the page lies in a window of this size. */
    private inner class Fit(val w: Float, val h: Float) {
        val s = min((w - 32) / doc.w, (h - 28) / doc.h) * zoom; val o = Offset(w / 2, h / 2) + pan - Offset(doc.w, doc.h) * s / 2f
        fun see(p: Offset) = o + p * s; fun at(p: Offset) = (p - o) / s
    }

    fun board(d: DrawScope) = with(d) {
        val k = density; val f = Fit(size.width / k, size.height / k); val page = Rect(f.o * k, Size(doc.w, doc.h) * (f.s * k)); val v = page.intersect(Rect(Offset.Zero, size)); val here = t; if (v.isEmpty) return@with
        if ((doc.bg.firstOrNull() ?: 0) ushr 24 < 255) { val q = 9 * k; clipRect(v.left, v.top, v.right, v.bottom) { var y = v.top; var row = 0; while (y < v.bottom) { var x = v.left + if (row % 2 == 0) 0f else q; while (x < v.right) { drawRect(CHECK, Offset(x, y), Size(q, q)); x += q * 2 }; y += q; row++ } } }
        val c = drawContext.canvas.nativeCanvas; c.save(); c.clipRect(v.left, v.top, v.right, v.bottom); stage.draw(c, doc, if (playing) ms else here.toLong(), here, Eye(f.s * k, page.left, page.top), Shell.now()); c.restore()
        drawRect(EDGE, page.topLeft - Offset(k / 2, k / 2), Size(page.width + k, page.height + k), style = Stroke(k))
        // what is chosen gets a thin frame with two handles
        val l = layer()?.takeIf { it.on }; turnAt = null
        if (l != null && tool == Tool.Move && !playing) {
            val p = l.place(here); val e = CORNERS.map { f.see(out(p, Offset(it.x * l.w, it.y * l.h))) }; drawPath(Path().apply { moveTo(e[0].x * k, e[0].y * k); for (i in 1..3) lineTo(e[i].x * k, e[i].y * k); close() }, SEA, style = Stroke(1.6f * k))
            val up = (e[0] + e[1]) / 2f; val mid = f.see(Offset(p.x, p.y)); val way = up - mid; val long = way.getDistance(); fun safe(q: Offset) = Offset(q.x.coerceIn(22f, f.w - 22), q.y.coerceIn(22f, f.h - 22))
            val a = safe(up + if (long > 0) way * (30f / long) else Offset(0f, -30f)); val b = safe(e[2]); turnAt = a; sizeAt = b
            for ((at, icon) in listOf(a to "loop", b to "size")) { drawCircle(Color.White, 14 * k, at * k); drawCircle(SEA, 14 * k, at * k, style = Stroke(1.6f * k)); icon(icon, at * k, 16 * k, SEA) }
        }
        if (snapX) drawLine(CORAL, Offset(page.center.x, v.top), Offset(page.center.x, v.bottom), 1.2f * k); if (snapY) drawLine(CORAL, Offset(v.left, page.center.y), Offset(v.right, page.center.y), 1.2f * k)
    }

    // -------------------------------------------------------------------------------------------- fingers

    suspend fun fingers(scope: PointerInputScope) = scope.awaitPointerEventScope {
        var id = -1L; var from = Offset.Zero; var since = 0L; val k = density
        while (true) {
            val e = awaitPointerEvent(); val f = Fit(size.width / k, size.height / k); val down = e.changes.filter { it.pressed }
            if (down.size >= 2) { two(f, e.calculateZoom(), e.calculatePan() / k, e.calculateCentroid(useCurrent = false) / k); e.changes.forEach { it.consume() }; continue }
            val c = e.changes.find { it.id.value == id } ?: e.changes.first(); val q = c.position / k
            if (c.pressed && !c.previousPressed && grab == Grab.None) { id = c.id.value; from = q; since = c.uptimeMillis; begin(f, q) }
            else if (c.pressed && c.id.value == id) { if (grab == Grab.Brush) for (h in c.historical) more(f, h.position / k); drag(f, q) }
            else if (!c.pressed && down.isEmpty()) { val mine = c.id.value == id; val tap = mine && (q - from).getDistance() < 9 && c.uptimeMillis - since < 500; if (mine && (!tap || grab == Grab.Brush)) drag(f, q); if (grab != Grab.None) end(f, q, tap); id = -1 }
            e.changes.forEach { it.consume() }
        }
    }

    private val spin get() = tab != "place" && layer()?.let { it.on && it.type == "model" } == true && tool == Tool.Move

    /** Two fingers zoom and shift the page, or bring the camera of a chosen model closer. What one finger had started is taken back. */
    private fun two(f: Fit, by: Float, move: Offset, middle: Offset) {
        if (grab != Grab.Rest) { stage.brush = null; doc = Doc.parse(saved); grab = Grab.Rest; snapX = false; snapY = false }
        if (spin) { val d = layer()?.value("dist", t) ?: 1f; if (by > 0) set("dist", (d / by).coerceIn(0.3f, 5f)) }
        else { val c = middle - Offset(f.w / 2, f.h / 2); val z = (zoom * by).coerceIn(0.5f, 12f); pan = c - (c - pan) * (z / zoom) + move; zoom = z; if (zoom <= 1) pan *= 0.8f }
        touch()
    }

    private fun hit(l: Layer, q: Offset, slop: Float, scaled: Boolean): Boolean { val p = l.place(t); if (!l.on || p.sx == 0f || p.sy == 0f) return false; val d = into(p, q); val a = if (scaled) slop / abs(p.sx) else slop; val b = if (scaled) slop / abs(p.sy) else slop; return abs(d.x) <= l.w / 2 + a && abs(d.y) <= l.h / 2 + b }

    private fun begin(f: Fit, at: Offset) {
        val q = f.at(at); if (tool == Tool.Brush || tool == Tool.Rub) { grab = Grab.Brush; brush(q); return }
        playing = false; val l = layer(); val turn = turnAt; val p = l?.place(t); val mid = p?.let { f.see(Offset(it.x, it.y)) } ?: Offset.Zero; val mine = l != null && hit(l, q, 10 / f.s, true)
        grab = if (turn != null && p != null && (at - turn).getDistance() < 26) Grab.Turn(angle(at - mid), p.r) else if (turn != null && p != null && (at - sizeAt).getDistance() < 26) Grab.Size(max((at - mid).getDistance(), 4f), p.sx, p.sy)
            else if (mine && spin) Grab.Orbit(at, l!!.value("yaw", t), l.value("pitch", t)) else if (mine) Grab.Move(at, p!!.x, p.y) else Grab.Pan(at, pan)
    }

    private fun drag(f: Fit, at: Offset) {
        when (val g = grab) {
            Grab.Brush -> more(f, at)
            is Grab.Move -> { if ((at - g.at).getDistance() <= 5) return; val d = (at - g.at) / f.s; var x = g.x + d.x; var y = g.y + d.y; val near = 6 / f.s; snapX = abs(x - doc.w / 2) < near; snapY = abs(y - doc.h / 2) < near; if (snapX) x = doc.w / 2; if (snapY) y = doc.h / 2; set("x", x); set("y", y) }
            is Grab.Size -> { val p = layer()?.place(t) ?: return; val q = max((at - f.see(Offset(p.x, p.y))).getDistance() / g.d, 0.02f); set("sx", (g.sx * q).coerceIn(-20f, 20f)); set("sy", (g.sy * q).coerceIn(-20f, 20f)) }
            is Grab.Turn -> { val p = layer()?.place(t) ?: return; var d = angle(at - f.see(Offset(p.x, p.y))) - g.a; while (g.r + d - p.r > 180) d -= 360; while (g.r + d - p.r < -180) d += 360; var n = g.r + d; val q = (n / 45).roundToInt() * 45f; if (abs(n - q) < 3) n = q; set("r", n) }
            is Grab.Orbit -> { val d = at - g.at; val l = layer() ?: return
                if (tab == "light") { val y = l.value("lyaw", t); val p = l.value("lpitch", t); set("lyaw", round360(y + d.x * 0.5f)); set("lpitch", (p - d.y * 0.4f).coerceIn(-30f, 89f)); g.at = at } else if (d.getDistance() > 3) { set("yaw", g.yaw - d.x * 0.45f); set("pitch", (g.pitch + d.y * 0.4f).coerceIn(-89f, 89f)) } }
            is Grab.Pan -> if ((at - g.at).getDistance() > 5 && zoom > 1) { pan = g.pan + (at - g.at); touch() }
            else -> {}
        }
    }

    private fun end(f: Fit, at: Offset, tap: Boolean) {
        val g = grab; grab = Grab.None; snapX = false; snapY = false
        if (g == Grab.Brush) finish() else if (tap && g !is Grab.Size && g !is Grab.Turn && g != Grab.Rest) {
            // tapping the same spot again reaches the next layer below
            val all = doc.layers.asReversed().filter { hit(it, f.at(at), 8 / f.s, false) }; val i = all.indexOfFirst { it.id == sel }; val next = if (i >= 0) all[(i + 1) % all.size] else all.firstOrNull(); if (next?.id != sel) choose(next)
        }
        commit(); touch()
    }

    // -------------------------------------------------------------------------------------------- drawing

    private var fine = 1f
    private fun brush(q: Offset) {
        val rubbing = tool == Tool.Rub; var l = layer()?.takeIf { it.type == "draw" }
        if (l == null) { l = doc.layers.lastOrNull { it.type == "draw" && it.on }.takeIf { rubbing }; if (l == null) { if (rubbing) return; val n = doc.layers.count { it.type == "draw" } + 1; l = add(Layer(0, "draw", "${word("brush")} $n", doc.w / 2, doc.h / 2, doc.w, doc.h)) } else sel = l.id }
        val p = l.place(t); if (p.sx == 0f || p.sy == 0f) return; val u = into(p, q) + Offset(l.w, l.h) / 2f; fine = abs(p.sx)
        stage.brush = Line(ink, (if (rubbing) rub else width) / abs(p.sx), rubbing, FloatArray(256).also { it[0] = u.x; it[1] = u.y }); stage.brushOn = l.id; stage.brushSize = 2; touch()
    }
    private fun more(f: Fit, at: Offset) {
        val b = stage.brush ?: return; val l = doc.layers.find { it.id == stage.brushOn } ?: return; val u = into(l.place(t), f.at(at)) + Offset(l.w, l.h) / 2f; val n = stage.brushSize
        if ((u - Offset(b.p[n - 2], b.p[n - 1])).getDistance() * f.s * fine < 0.7f) return; if (n + 2 > b.p.size) b.p = b.p.copyOf(n * 2); b.p[n] = (u.x * 10).roundToInt() / 10f; b.p[n + 1] = (u.y * 10).roundToInt() / 10f; stage.brushSize = n + 2; touch()
    }
    private fun finish() { val b = stage.brush ?: return; b.p = b.p.copyOf(stage.brushSize); val l = doc.layers.find { it.id == stage.brushOn }; if (l == null) { stage.brush = null; return }; l.strokes += b; stage.settle(l.id, l.strokes.size - 1) }

    // -------------------------------------------------------------------------------------------- new things

    fun shape(kind: String) { val u = min(doc.w, doc.h) * 0.36f; add(Layer(0, "shape", word(kind), doc.w / 2, doc.h / 2, u, if (kind == "line") max((u * 0.07f).roundToInt().toFloat(), 4f) else u).also { it.shape = kind; it.fill = ink; if (kind == "rect") it.round = (u * 0.12f).roundToInt().toFloat() }); tool = Tool.Move; tab = "colour"; commit() }
    fun text() { tool = Tool.Move; val l = add(Layer(0, "text", word("text"), doc.w / 2, doc.h / 2, 1f, 1f).also { it.text = word("write_here"); it.size = (doc.w * 0.11f).roundToInt().toFloat(); it.fill = 0xFF10151C.toInt(); textBox(it) }); tab = "text"; commit(); type(l, all = true) }
    fun picture(swap: Int = 0) { save(); s.hand.pick(id, "picture", swap) }
    fun modelFile() { save(); s.hand.pick(id, "model") }
    fun shark() { val u = min(doc.w, doc.h); add(Layer(0, "model", "Shark", doc.w / 2, doc.h / 2, u, u).also { it.model = Model("shark.glb") }); tool = Tool.Move; tab = "camera"; save(); s.hand.shark(id) }

    companion object {
        private val CHECK = Color(0xFFE2E7EC); private val EDGE = Color(0xFFCFD7DF); private val CORNERS = listOf(Offset(-0.5f, -0.5f), Offset(0.5f, -0.5f), Offset(0.5f, 0.5f), Offset(-0.5f, 0.5f))
        /** Degrees brought back into −180 … 180. */
        fun round360(v: Float): Float { val a = (v + 180).mod(360f) - 180; return if (a == -180f) 180f else a }
    }
}
