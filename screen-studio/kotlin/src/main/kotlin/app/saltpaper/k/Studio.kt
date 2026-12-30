package app.saltpaper.k

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.ScrollState
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.drag
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.systemBars
import androidx.compose.foundation.layout.union
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameMillis
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.drawText
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import app.saltpaper.shell.Layer
import app.saltpaper.shell.Look
import app.saltpaper.shell.Part
import java.util.Locale
import kotlin.math.abs
import kotlin.math.log2
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.roundToInt

private fun exp2(v: Float) = 2f.pow(v)
private val number: (Float) -> String = { "${it.roundToInt()}" }
private val degrees: (Float) -> String = { "${it.roundToInt()}°" }

@Composable fun EditorPage(e: Editor, s: Salt, top: Float, bottom: Float) {
    if (e.playing) LaunchedEffect(e) { while (true) withFrameMillis { e.tick(it) } }
    Column(Modifier.fillMaxSize().padding(top = top.dp)) {
        TopBar(e, s)
        Box(Modifier.weight(1f).fillMaxWidth()) {
            Canvas(Modifier.fillMaxSize().clipToBounds().background(BACK).pointerInput(e) { e.fingers(this) }) { e.version; e.board(this) }
            e.version; e.layer()?.let { e.stage.solid(it.id)?.wrong }?.let { Say(it, 14f, 500, CORAL, Modifier.align(Alignment.Center).padding(horizontal = 40.dp), TextAlign.Center) }
        }
        Box(Modifier.fillMaxWidth().height(1.dp).background(LINE)); Panel(e, bottom)
    }
}

@Composable private fun TopBar(e: Editor, s: Salt) = Row(Modifier.fillMaxWidth().height(52.dp).padding(start = 2.dp, end = 4.dp), verticalAlignment = Alignment.CenterVertically) {
    e.version; val faint = Color(0xFFB9C2CC)
    Tap("back", 24f, INK, "Back") { s.leave() }; Box(Modifier.weight(1f).fillMaxHeight().hit(e.doc.name) { e.rename() }.padding(start = 4.dp), Alignment.CenterStart) { One(e.doc.name, 17f, 600, INK) }
    Tap("undo", 23f, if (e.canUndo) INK else faint, "Undo") { e.step(true) }; Tap("redo", 23f, if (e.canRedo) INK else faint, "Redo") { e.step(false) }; Box(Modifier.width(4.dp)); Tap("check", 25f, SEA, w("use")) { s.use(e.doc, e.id) }
}

@Composable private fun Panel(e: Editor, bottom: Float) = Column(Modifier.fillMaxWidth().height(((if (e.animate) 372f else 312f) + bottom).dp).background(Color.White).padding(bottom = bottom.dp)) {
    Gap(8f)
    Row(Modifier.fillMaxWidth().height(38.dp).padding(start = SIDE, end = 12.dp), verticalAlignment = Alignment.CenterVertically) {
        Segments(listOf("design" to w("design"), "animate" to w("animate")), if (e.animate) "animate" else "design", Modifier.weight(1f)) { e.commit(); e.animate = it == "animate"; if (e.animate) { e.tool = Tool.Move; if (e.tab !in listOf("place", "camera", "light", "parts")) e.tab = "place" } else if (e.playing) e.play() }
        Box(Modifier.width(22.dp)); Tap("library", 24f, if (e.list) SEA else INK, w("layers")) { e.list = !e.list }
    }
    Gap(8f); if (e.animate) { Timeline(e); Gap(4f) } else { Tools(e); Gap(6f) }
    Box(Modifier.weight(1f).fillMaxWidth().padding(horizontal = SIDE)) { if (e.list) Layers(e) else Options(e) }
}

@Composable private fun Tools(e: Editor) = Row(Modifier.fillMaxWidth().height(58.dp).padding(horizontal = 8.dp)) {
    val now = when (e.tool) { Tool.Move -> 0; Tool.Brush -> 1; Tool.Rub -> 2; Tool.Shape -> 3; Tool.Solid -> 6 }
    listOf("move" to "move", "brush" to "brush", "rub" to "rub", "shape" to "shape", "text" to "text", "picture" to "picture", "cube" to "three").forEachIndexed { i, (icon, k) ->
        val on = i == now; val p = remember { MutableInteractionSource() }; val down by p.collectIsPressedAsState()
        Column(Modifier.weight(1f).fillMaxHeight().padding(horizontal = 3.dp, vertical = 1.dp).background(if (on) FOAM else if (down) BACK else Color.White, RoundedCornerShape(16.dp)).hit(w(k), p) {
            e.commit(); e.list = false; if (e.playing) e.play(); when (i) { 0 -> e.tool = Tool.Move; 1 -> e.tool = Tool.Brush; 2 -> e.tool = Tool.Rub; 3 -> e.tool = Tool.Shape; 4 -> e.text(); 5 -> e.picture(); else -> e.tool = Tool.Solid }
        }.padding(top = 8.5.dp), horizontalAlignment = Alignment.CenterHorizontally) { Icon(icon, 23f, if (on) SEA else INK); Gap(4f); One(w(k), 11f, 500, if (on) SEA else SOFT) }
    }
}

@Composable private fun Roll(k: Any?, f: @Composable ColumnScope.() -> Unit) = key(k) { Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())) { f(); Gap(12f) } }
@Composable private fun Half(f: @Composable RowScope.() -> Unit) = Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(12.dp), content = f)

/** A line whose changes make keyframes while animating. */
@Composable private fun Dial(e: Editor, name: String, prop: String, lo: Float, hi: Float, show: (Float) -> String) {
    e.version; val l = e.layer() ?: return; val v = l.value(prop, e.t).let { if (hi == 180f) Editor.round360(it) else it }
    SliderRow(name, v, lo, hi, show) { n, done -> if (abs((e.layer()?.value(prop, e.t) ?: n) - n) > 1e-4f) e.set(prop, n); if (done) e.commit() }
}

@Composable private fun Options(e: Editor) {
    e.version
    when (e.tool) {
        Tool.Brush -> { Roll("brush") { SliderRow(w("size"), e.width, 2f, max(e.doc.w * 0.2f, 20f), number) { v, _ -> e.width = v }; Colours(e.ink, true) { c, _ -> e.ink = c } }; return }
        Tool.Rub -> { SliderRow(w("size"), e.rub, 4f, max(e.doc.w * 0.3f, 30f), number) { v, _ -> e.rub = v }; return }
        Tool.Shape -> { Row(Modifier.fillMaxWidth().height(92.dp)) { for (k in listOf("rect", "oval", "star", "line")) { val p = remember { MutableInteractionSource() }; val down by p.collectIsPressedAsState()
            Column(Modifier.weight(1f).fillMaxHeight().padding(5.dp).background(if (down) LINE else BACK, RoundedCornerShape(18.dp)).hit(w(k), p) { e.shape(k) }.padding(top = 17.dp), horizontalAlignment = Alignment.CenterHorizontally) { Icon(k, 30f, SEA); Gap(8f); One(w(k), 13f, 500, INK) } } }; return }
        Tool.Solid -> { Column { Say(w("blender_2"), 13.5f, 400, SOFT); Gap(12f); Half { Pill(w("bring_in"), "bring", true, Modifier.weight(1f)) { e.modelFile() }; Pill("Shark", "cube", false, Modifier.weight(1f)) { e.shark() } } }; return }
        Tool.Move -> {}
    }
    val l = e.layer() ?: return Background(e)
    val tabs = when (l.type) { "model" -> if (e.animate) listOf("place", "camera", "light", "parts") else listOf("camera", "colour", "light", "pose", "parts", "place"); else -> if (e.animate) listOf("place") else when (l.type) { "shape" -> listOf("place", "colour", "outline"); "text" -> listOf("text", "colour", "place"); "image" -> listOf("place", "replace"); else -> listOf("place") } }
    val tab = if (e.tab in tabs) e.tab else tabs[0]
    Column { if (tabs.size > 1) { Chips(tabs.map { it to w(it) }, tab) { e.tab = it }; Gap(8f) }; Box(Modifier.weight(1f)) { Roll(l.id to tab) { Page(e, l, tab) } } }
}

@Composable private fun Background(e: Editor) = Roll("back") {
    Say(w("move_hint"), 14f, 400, SOFT); Gap(10f); if (e.animate) return@Roll; Say(w("background"), 15f, 600, INK); Gap(8f)
    val bg = e.doc.bg; val n = if ((bg.firstOrNull() ?: 0) ushr 24 == 0) "clear" else if (bg.size > 1) "two_colours" else "one_colour"
    Segments(listOf("one_colour", "two_colours", "clear").map { it to w(it) }, n) { val a = bg.firstOrNull()?.takeIf { it ushr 24 > 0 } ?: -1; e.doc.bg = when (it) { "clear" -> listOf(0); "two_colours" -> listOf(a, 0xFF9BD3EE.toInt()); else -> listOf(a) }; e.commit(); e.touch() }; Gap(6f)
    if (n == "clear") return@Roll
    if (n == "two_colours") { Gap(4f); Segments(listOf("0" to w("colour_top"), "1" to w("colour_bottom")), if (e.second) "1" else "0") { e.second = it == "1" } }
    val i = if (n == "two_colours" && e.second) 1 else 0; Colours(bg[i], false) { c, done -> e.doc.bg = e.doc.bg.toMutableList().also { it[i] = c }; e.touch(); if (done) e.commit() }
}

private fun light(v: Float) = ((if (v <= 0.0031308f) v * 12.92f else 1.055f * v.pow(1 / 2.4f) - 0.055f) * 255).roundToInt().coerceIn(0, 255)

@Composable private fun ColumnScope.Page(e: Editor, l: Layer, tab: String) {
    val done = { d: Boolean -> if (d) e.commit() }
    when (tab) {
        "place" -> { SliderRow(w("size"), log2(max(abs(l.value("sx", e.t)), 0.02f)), -3.5f, 3.5f, { "${(exp2(it) * 100).roundToInt()}%" }) { v, d -> val q = e.layer() ?: return@SliderRow; val g = exp2(v) / max(abs(q.value("sx", e.t)), 0.02f); if (abs(g - 1) > 1e-4f) { val a = q.value("sx", e.t) * g; val b = q.value("sy", e.t) * g; e.set("sx", a); e.set("sy", b) }; done(d) }
            Dial(e, w("turn"), "r", -180f, 180f, degrees); Dial(e, w("fade"), "o", 0f, 1f, percent) }
        "camera" -> { Dial(e, w("side"), "yaw", -180f, 180f, degrees); Dial(e, w("tilt"), "pitch", -89f, 89f, degrees); Dial(e, w("near"), "dist", 0.3f, 3f, percent); Dial(e, w("lens"), "fov", 10f, 90f, degrees) }
        "light" -> { Dial(e, w("side"), "lyaw", -180f, 180f, degrees); Dial(e, w("height"), "lpitch", -30f, 89f, degrees); Dial(e, w("power"), "lpower", 0f, 3f, percent); Dial(e, w("soft"), "amb", 0f, 3f, percent) }
        "outline" -> { fun edge() = if (l.lw > 0 && l.line ushr 24 == 0) -1 else l.line
            SliderRow(w("outline"), l.lw, 0f, max(min(l.w, l.h) * 0.3f, 8f), number) { v, d -> e.change { it.lw = v.roundToInt().toFloat(); it.line = edge() }; done(d) }
            if (l.shape == "rect") SliderRow(w("corner"), l.round, 0f, min(l.w, l.h) / 2, number) { v, d -> e.change { it.round = v.roundToInt().toFloat() }; done(d) }
            Colours(edge(), true) { c, d -> e.change { it.line = c }; done(d) } }
        "text" -> { Pill(w("edit_text"), "text", true) { e.type(l) }; Gap(8f)
            SliderRow(w("size"), l.size, 8f, e.doc.w * 0.5f, number) { v, d -> e.change { it.size = v.roundToInt().toFloat(); textBox(it) }; done(d) }
            SliderRow(w("weight"), l.weight.toFloat(), 400f, 700f, { "${(it / 100).roundToInt() * 100}" }) { v, d -> e.change { it.weight = (v / 100).roundToInt() * 100; textBox(it) }; done(d) }
            Gap(6f); Say(w("live"), 14f, 600, INK); Gap(6f); Chips(LIVE, l.live) { k -> e.change { it.live = k; textBox(it) }; e.commit() } }
        "replace" -> Pill(w("replace"), "replace", true) { e.picture(l.id) }
        "colour" -> if (l.model == null) Colours(l.fill, true) { c, d -> e.change { it.fill = c }; done(d) } else {
            val all = e.stage.solid(l.id)?.info?.colours ?: return; val a = all.find { it.name == e.mat } ?: all.firstOrNull() ?: return; val own = l.model!!.mats[a.name]; fun put(f: (Look) -> Unit, d: Boolean) { e.model { f(it.mats.getOrPut(a.name) { Look() }) }; done(d) }
            Chips(all.map { it.name to it.name }, a.name) { e.mat = it }; Gap(6f)
            SliderRow(w("shine"), 1 - (own?.r ?: a.rough), 0f, 1f, percent) { v, d -> put({ it.r = 1 - v }, d) }; SliderRow(w("metal"), own?.m ?: a.metal, 0f, 1f, percent) { v, d -> put({ it.m = v }, d) }
            Colours(own?.c ?: (255 shl 24 or (light(a.base[0]) shl 16) or (light(a.base[1]) shl 8) or light(a.base[2])), false) { c, d -> put({ it.c = c }, d) } }
        "pose" -> { val all = e.stage.solid(l.id)?.info?.poses ?: return; val m = l.model!!; Chips(listOf("-1" to w("still")) + all.mapIndexed { i, n -> "$i" to n }, "${m.clip}") { k -> e.model { it.clip = k.toInt() }; e.commit() }; Gap(8f)
            SliderRow(w("speed"), m.speed, 0f, 3f, percent) { v, d -> e.model { it.speed = (v * 20).roundToInt() / 20f }; done(d) }; Gap(8f); Pill(w(if (e.playing) "pause" else "play"), if (e.playing) "pause" else "play", false) { e.play() } }
        "parts" -> { val all = e.stage.solid(l.id)?.info?.solid ?: return; val n = if (e.part in all) e.part else all.firstOrNull() ?: return; val on = l.model!!.parts[n]?.on ?: true; Chips(all.map { it to it }, n) { e.part = it }; Gap(8f)
            if (!e.animate) { Half { Pill(w(if (on) "hide" else "show"), if (on) "eyeoff" else "eye", false, Modifier.weight(1f)) { e.model { it.parts.getOrPut(n) { Part() }.on = !on }; e.commit() }
                Pill(w("reset"), "undo", false, Modifier.weight(1f)) { e.change { q -> q.model!!.parts.remove(n); q.keys.keys.removeAll { it.startsWith("p:$n:") } }; e.commit() } }; Gap(4f) }
            for (a in listOf("x", "y", "z")) Dial(e, "${word("move")} ${a.uppercase()}", "p:$n:t$a", -100f, 100f, number); for (a in listOf("x", "y", "z")) Dial(e, "${word("turn")} ${a.uppercase()}", "p:$n:r$a", -180f, 180f, degrees); Dial(e, w("size"), "p:$n:s", 0.05f, 3f, percent) }
    }
}
private val LIVE = listOf("" to "–", "HH:mm" to "17:36", "HH" to "17", "mm" to "36", "EEE d MMM" to "Tue 29 Dec", "EEEE" to "Tuesday", "d MMMM" to "29 December")

@Composable private fun Layers(e: Editor) = Roll("layers") {
    e.version; if (e.doc.layers.isEmpty()) Say(w("empty"), 14f, 400, SOFT)
    for (l in e.doc.layers.asReversed()) key(l.id) { val at = { e.doc.layers.indexOfFirst { it.id == l.id } }; fun swap(by: Int) { val i = at(); val all = e.doc.layers; if (i + by in all.indices) { all[i] = all[i + by].also { all[i + by] = all[i] }; e.commit() } }
        Row(Modifier.fillMaxWidth().height(46.dp).background(if (e.sel == l.id) FOAM else Color.White, RoundedCornerShape(14.dp)).hit(l.name) { e.choose(l); e.tool = Tool.Move }.padding(start = 1.5.dp), verticalAlignment = Alignment.CenterVertically) {
            Icon(when (l.type) { "shape" -> l.shape; "text" -> "text"; "image" -> if (l.frames.size > 1) "moving" else "picture"; "model" -> "cube"; else -> "brush" }, 21f, if (l.on) SEA else SOFT); One(l.name, 15f, 500, if (l.on) INK else SOFT, Modifier.weight(1f).padding(start = 11.5.dp, end = 6.dp))
            Tap(if (l.on) "eye" else "eyeoff", 20f, INK, w("show"), Modifier.width(42.dp)) { l.on = !l.on; e.commit() }; Tap("up", 20f, INK, w("up"), Modifier.width(42.dp)) { swap(1) }; Tap("down", 20f, INK, w("down"), Modifier.width(42.dp)) { swap(-1) }
            Tap("trash", 20f, INK, w("delete"), Modifier.width(42.dp)) { e.doc.layers.removeAt(at()); if (e.sel == l.id) e.sel = null; e.commit() }
        } }
}

// ------------------------------------------------------------------------------------------------ time

@Composable private fun BoxScope.Spot(icon: String, size: Float, c: Color, name: String, x: Float, right: Boolean = false, f: () -> Unit) = Tap(icon, size, c, name, Modifier.align(if (right) Alignment.TopEnd else Alignment.TopStart).offset(x = (if (right) x + 22 else x - 22).dp, y = (-4).dp), f)

@Composable private fun Timeline(e: Editor) = Box(Modifier.fillMaxWidth().height(156.dp).padding(horizontal = SIDE)) {
    e.version; val d = e.doc; val l = e.layer(); val here = e.t; val near = l?.moments()?.find { abs(it - here) < 40 }
    Box(Modifier.offset(x = 2.dp).width(36.dp).height(36.dp).background(INK, CircleShape).hit(w(if (e.playing) "pause" else "play")) { e.play() }, Alignment.Center) { Icon(if (e.playing) "pause" else "play", 18f, Color.White) }
    Box(Modifier.offset(x = 48.dp).height(36.dp), Alignment.CenterStart) { One("%.1f / %.1f s".format(Locale.ROOT, here / 1000f, d.dur / 1000f), 14f, 500, INK) }
    Spot("minus", 18f, SOFT, "Shorter", 148f) { d.dur = max(d.dur - 500, 500); e.t = min(e.t, d.dur); e.commit() }; Spot("plus", 18f, SOFT, "Longer", 182f) { d.dur = min(d.dur + 500, 60_000); e.commit() }
    Spot(when (d.loop) { "swing" -> "redo"; "once" -> "next"; else -> "loop" }, 20f, SEA, w(d.loop), 222f) { d.loop = when (d.loop) { "loop" -> "swing"; "swing" -> "once"; else -> "loop" }; e.commit(); e.say(word(d.loop)) }
    if (near != null && l != null) { val k = l.easeAt(near); Spot(listOf("line", "smooth", "jump")[k], 20f, SEA, "Ease", -66f, true) { val n = (k + 1) % 3; e.change { it.setEase(near, n) }; e.commit(); e.say(word(listOf("even", "smooth", "jump")[n])) }; Spot("keydel", 22f, CORAL, w("key_del"), -20f, true) { e.change { it.dropMoment(near) }; e.commit() } }
    else if (l != null) Spot("keyadd", 22f, CORAL, w("key_add"), -20f, true) { e.change { q -> val p = q.keys.keys.toList().ifEmpty { if (q.type == "model" && e.tab != "place") listOf("yaw", "pitch", "dist") else listOf("x", "y", "sx", "sy", "r", "o") }; for (n in p) q.key(n, e.t, q.value(n, e.t)) }; e.commit() }
    val roll = rememberScrollState()
    Column(Modifier.padding(top = 57.dp).fillMaxSize().verticalScroll(roll)) { for (q in d.layers.asReversed()) key(q.id) { Box(Modifier.fillMaxWidth().height(30.dp).background(if (e.sel == q.id) FOAM else Color.White, RoundedCornerShape(10.dp))) { Box(Modifier.width(82.dp).fillMaxHeight().hit(q.name) { e.sel = q.id }.padding(start = 6.dp, end = 2.dp), Alignment.CenterStart) { One(q.name, 12.5f, 500, if (q.on) INK else SOFT) } } } }
    Track(e, roll)
}

/** Ruler, diamonds and the line of the present moment. Fingers here move a diamond or the moment. */
@Composable private fun Track(e: Editor, roll: ScrollState) {
    val m = rememberTextMeasurer(); val st = style(10.5f, 500, SOFT); val k = LocalDensity.current.density
    Canvas(Modifier.fillMaxSize().padding(start = 82.dp).offset(x = 2.dp)) {
        e.version; val d = e.doc; val x0 = 8 * k; val x1 = size.width - 10 * k; val dur = max(d.dur, 1).toFloat(); fun x(t: Int) = x0 + (x1 - x0) * t / dur
        for (t in 0..d.dur step (if (d.dur > 20_000) 5000 else if (d.dur > 8000) 2000 else 1000)) { val q = m.measure("${t / 1000}", st); drawText(q, topLeft = Offset(x(t) - q.size.width / 2f, 48 * k - q.size.height / 2f)) }
        drawContext.canvas.save(); drawContext.canvas.clipRect(-10 * k, 57 * k, size.width + 10 * k, size.height)
        d.layers.asReversed().forEachIndexed { i, l -> val y = (57 + 30 * i + 15) * k - roll.value; if (y < 40 * k || y > size.height + 15 * k) return@forEachIndexed; val on = e.sel == l.id; drawLine(LINE, Offset(x0, y), Offset(x1, y), k)
            for (t in l.moments()) { val c = x(t); val s = (if (on && abs(t - e.t) < 40) 7.5f else 6f) * k; val p = Path().apply { moveTo(c, y - s); lineTo(c + s, y); lineTo(c, y + s); lineTo(c - s, y); close() }; drawPath(p, if (on) SEA else Color(0xFF9BB8CC)); drawPath(p, Color.White, style = Stroke(k)) } }
        drawContext.canvas.restore(); val h = x(e.t); drawLine(CORAL, Offset(h, 42 * k), Offset(h, size.height), 1.8f * k); drawCircle(CORAL, 6 * k, Offset(h, 43 * k))
    }
    Box(Modifier.padding(start = 82.dp, top = 38.dp).fillMaxSize().pointerInput(e) { awaitEachGesture {
        val x0 = 10 * k; val x1 = size.width - 8 * k; fun time(x: Float) = (((x - x0) / (x1 - x0) * e.doc.dur / 50).roundToInt() * 50).coerceIn(0, e.doc.dur)
        val f = awaitFirstDown(); f.consume(); if (e.playing) e.play(); val rows = e.doc.layers.asReversed(); val row = ((f.position.y + roll.value) / k - 19).let { if (it < 0) -1 else (it / 30).toInt() }; val l = rows.getOrNull(row)
        var held = l?.moments()?.filter { abs(x0 + (x1 - x0) * it / e.doc.dur - f.position.x) < 15 * k }?.minByOrNull { abs(x0 + (x1 - x0) * it / e.doc.dur - f.position.x) }
        if (l != null && held != null) { e.sel = l.id; e.t = held } else e.t = time(f.position.x)
        val from = held ?: 0      // a keyframe only starts to move after a real pull, and then without a jump
        drag(f.id) { c -> c.consume(); val h = held; val dx = c.position.x - f.position.x; if (h == null || l == null) e.t = time(c.position.x) else if (h != from || abs(dx) > 5 * k) { val t = time(x0 + (x1 - x0) * from / e.doc.dur + dx); if (t != h && t !in l.moments()) { l.moveMoment(h, t); held = t; e.t = t; e.touch() } } }
        e.commit()
    } })
}

// ------------------------------------------------------------------------------------------------ typing

/** A line to type in, right above the keyboard. The page follows while typing. */
@Composable fun TypeBar(t: Salt.Typing, end: () -> Unit) {
    var v by remember { mutableStateOf(TextFieldValue(t.now, if (t.all) TextRange(0, t.now.length) else TextRange(t.now.length))) }; val focus = remember { FocusRequester() }; LaunchedEffect(Unit) { focus.requestFocus() }
    Box(Modifier.fillMaxSize().windowInsetsPadding(WindowInsets.ime.union(WindowInsets.systemBars)), Alignment.BottomCenter) {
        Row(Modifier.fillMaxWidth().background(Color.White).pointerInput(Unit) { detectTapGestures { } }.padding(12.dp, 10.dp), verticalAlignment = Alignment.Bottom) {
            BasicTextField(v, { if (it.text != v.text) { t.now = it.text; t.f(it.text, false) }; v = it }, Modifier.weight(1f).focusRequester(focus).heightIn(min = 44.dp).background(BACK, RoundedCornerShape(22.dp)).padding(18.dp, 10.dp), textStyle = style(16f, 500, INK), cursorBrush = SolidColor(SEA), singleLine = t.one, maxLines = if (t.one) 1 else 4,
                keyboardOptions = KeyboardOptions(KeyboardCapitalization.Sentences, imeAction = if (t.one) ImeAction.Done else ImeAction.Default), keyboardActions = KeyboardActions { end() })
            Box(Modifier.width(8.dp)); Pill(w("done"), "", true, Modifier.width(92.dp)) { end() }
        }
    }
}
