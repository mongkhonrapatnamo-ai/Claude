package app.saltpaper.k

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.awaitHorizontalTouchSlopOrCancellation
import androidx.compose.foundation.gestures.horizontalDrag
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicText
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.graphics.vector.PathParser
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.PlatformTextStyle
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import app.saltpaper.shell.Shell
import app.saltpaper.shell.State
import app.saltpaper.shell.Words
import org.json.JSONObject
import kotlin.math.roundToInt

// The look: colours, letters, icons and the few controls the whole app is made of. Same numbers as rust/engine/src/kit.rs.

val INK = Color(0xFF10151C); val SOFT = Color(0xFF58626F); val LINE = Color(0xFFDFE4EA); val SEA = Color(0xFF0068B0); val CORAL = Color(0xFFFF7657); val FOAM = Color(0xFFEEF6FB); val BACK = Color(0xFFEEF1F4); val RED = Color(0xFFC23B1E)
val SIDE = 20.dp

/** The colours offered everywhere. */
private val PALETTE = intArrayOf(0xffffff, 0xeef6fb, 0x9bd3ee, 0x3fa9dc, 0x0068b0, 0x063e6d, 0x10151c, 0x58626f, 0xc9d2db, 0xff7657, 0xf9a8b8, 0xffd24a, 0xf6e7c8, 0x4cb08a, 0xa9d8a0, 0x8b7bd8)

private val FACE by lazy { FontFamily((400..700 step 100).map { Font("font/Anuphan-$it.ttf", Shell.app.assets, FontWeight(it)) }) }
@Composable fun style(size: Float, weight: Int, color: Color, align: TextAlign = TextAlign.Start): TextStyle { val d = LocalDensity.current; return remember(d, size, weight, color, align) { TextStyle(color = color, fontSize = with(d) { size.dp.toSp() }, fontWeight = FontWeight(weight), fontFamily = FACE, textAlign = align, platformStyle = PlatformTextStyle(includeFontPadding = false)) } }

/** The app's language; every word follows when it changes. */
var lang by mutableStateOf("en")
@Composable fun w(k: String): String { lang; return Words[k] }
fun word(k: String) = Words[k].replace("\u200b", "")

@Composable fun Say(text: String, size: Float, weight: Int, color: Color, m: Modifier = Modifier, align: TextAlign = TextAlign.Start) = BasicText(text, m, style(size, weight, color, align))
/** One line that is cut off when it doesn't fit. */
@Composable fun One(text: String, size: Float, weight: Int, color: Color, m: Modifier = Modifier, align: TextAlign = TextAlign.Start) = BasicText(text.replace("\u200b", ""), m, style(size, weight, color, align), maxLines = 1, softWrap = false, overflow = TextOverflow.Clip)
@Composable fun Gap(h: Float) = Spacer(Modifier.height(h.dp))
@Composable fun Title(k: String) { Gap(14f); Say(w(k), 30f, 700, INK); Gap(14f) }
@Composable fun Section(k: String) { Gap(26f); Say(w(k), 18f, 600, INK); Gap(10f) }

private class Drawn(val lines: Path, val dots: List<Offset>)
private val ICONS by lazy { val j = JSONObject(Shell.app.assets.open("icons.json").readBytes().decodeToString()); HashMap<String, Drawn>().also { m -> for (k in j.keys()) m[k] = icon(j.getString(k)) } }
/** A line of almost no length in an icon means a round dot. */
private fun icon(d: String): Drawn { val dot = Regex("M(-?[\\d.]+) (-?[\\d.]+)h\\.01(?![\\d])"); return Drawn(PathParser().parsePathString(dot.replace(d, "").ifBlank { "M0 0" }).toPath(), dot.findAll(d).map { Offset(it.groupValues[1].toFloat(), it.groupValues[2].toFloat()) }.toList()) }
fun DrawScope.icon(name: String, c: Offset, size: Float, color: Color) {
    val i = ICONS[name] ?: return; val k = size / 24f; val one = density
    withTransform({ translate(c.x - size / 2, c.y - size / 2); scale(k, k, Offset.Zero) }) { drawPath(i.lines, color, style = Stroke(1.7f * maxOf(k, 0.8f * one) / k, cap = StrokeCap.Round, join = StrokeJoin.Round)); for (o in i.dots) drawCircle(color, 1.6f, o) }
}
@Composable fun Icon(name: String, size: Float, color: Color, m: Modifier = Modifier) = Canvas(m.size(size.dp)) { icon(name, center, size.dp.toPx(), color) }

@Composable private fun press() = remember { MutableInteractionSource() }
@Composable fun Modifier.hit(name: String, s: MutableInteractionSource? = null, f: () -> Unit): Modifier = clickable(s, null, role = Role.Button, onClick = f).semantics { contentDescription = name.replace("\u200b", "") }

/** The main button: black and round, or white with a thin line. */
@Composable fun Pill(text: String, icon: String, full: Boolean, m: Modifier = Modifier.fillMaxWidth(), f: () -> Unit) {
    val s = press(); val down by s.collectIsPressedAsState(); val round = RoundedCornerShape(24.dp)
    Row(m.height(48.dp).clip(round).background(if (full) (if (down) Color(0xFF3A4450) else INK) else if (down) BACK else Color.White).then(if (full) Modifier else Modifier.border(1.2.dp, LINE, round)).hit(text, s, f), Arrangement.Center, Alignment.CenterVertically) {
        if (icon.isNotEmpty()) { Icon(icon, 20f, if (full) Color.White else INK); Spacer(Modifier.width(8.dp)) }
        One(text, 15f, 600, if (full) Color.White else INK)
    }
}

@Composable fun Chip(text: String, on: Boolean, f: () -> Unit) { val s = press(); val down by s.collectIsPressedAsState(); Box(Modifier.height(36.dp).clip(RoundedCornerShape(18.dp)).background(if (on) INK else if (down) LINE else BACK).hit(text, s, f).padding(horizontal = 14.dp), Alignment.Center) { One(text, 14f, 500, if (on) Color.White else INK) } }
/** A row of choices that scrolls sideways when it doesn't fit. */
@Composable fun Chips(all: List<Pair<String, String>>, now: String, f: (String) -> Unit) = Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) { for ((k, t) in all) Chip(t, k == now) { f(k) } }

/** Two or three choices in one box. */
@Composable fun Segments(all: List<Pair<String, String>>, now: String, m: Modifier = Modifier.fillMaxWidth(), f: (String) -> Unit) = Row(m.height(38.dp).background(BACK, RoundedCornerShape(19.dp))) {
    for ((k, t) in all) Box(Modifier.weight(1f).fillMaxHeight().padding(3.dp).then(if (k == now) Modifier.background(Color.White, RoundedCornerShape(16.dp)).border(1.dp, LINE, RoundedCornerShape(16.dp)) else Modifier).hit(t) { f(k) }, Alignment.Center) { One(t, 14f, 600, if (k == now) INK else SOFT) }
}

/** Icon in a touch area of its own. */
@Composable fun Tap(icon: String, size: Float, color: Color, name: String, m: Modifier = Modifier, f: () -> Unit) { val s = press(); val down by s.collectIsPressedAsState(); Box(m.size(44.dp).then(if (down) Modifier.padding(1.dp).background(BACK, CircleShape) else Modifier.padding(1.dp)).hit(name, s, f), Alignment.Center) { Icon(icon, size, color) } }

/** One row: name, line with a round handle, number. [f] gets the new value and whether the finger is gone. */
@Composable fun SliderRow(name: String, v: Float, lo: Float, hi: Float, show: (Float) -> String, f: (Float, Boolean) -> Unit) {
    val go by rememberUpdatedState(f); var held by remember { mutableStateOf<Float?>(null) }; val now = held ?: v
    Box(Modifier.fillMaxWidth().height(40.dp).semantics { contentDescription = name.replace("\u200b", "") }) {
        One(name, 13.5f, 500, SOFT, Modifier.align(Alignment.CenterStart)); One(show(now), 13.5f, 500, INK, Modifier.align(Alignment.CenterEnd))
        Canvas(Modifier.fillMaxWidth().fillMaxHeight().padding(start = 82.dp, end = 42.dp).pointerInput(lo, hi) { val edge = 20.dp.toPx(); awaitEachGesture {
            fun at(x: Float) = lo + ((x - edge) / (size.width - edge * 2)).coerceIn(0f, 1f) * (hi - lo)
            val d = awaitFirstDown(); val s = awaitHorizontalTouchSlopOrCancellation(d.id) { c, _ -> c.consume() }
            if (s == null) { val up = currentEvent.changes.find { it.id == d.id }; if (up != null && !up.pressed && !up.isConsumed && (up.position - d.position).getDistance() < viewConfiguration.touchSlop) { up.consume(); go(at(up.position.x), true) }; return@awaitEachGesture }
            var last = at(s.position.x); held = last; go(last, false); horizontalDrag(s.id) { c -> c.consume(); last = at(c.position.x); held = last; go(last, false) }; go(last, true); held = null
        } }) {
            val x0 = 20.dp.toPx(); val x1 = size.width - x0; val y = size.height / 2; val x = x0 + (x1 - x0) * ((now - lo) / (hi - lo)).coerceIn(0f, 1f); val from = if (lo < 0 && hi > 0) x0 + (x1 - x0) * (-lo / (hi - lo)) else x0; val t = 4.dp.toPx()
            drawLine(LINE, Offset(x0, y), Offset(x1, y), t, StrokeCap.Round); drawLine(SEA, Offset(from, y), Offset(x, y), t); drawCircle(Color.White, 11.dp.toPx(), Offset(x, y)); drawCircle(SEA, 10.dp.toPx(), Offset(x, y), style = Stroke((if (held != null) 3.dp else 2.dp).toPx()))
        }
    }
}
val percent: (Float) -> String = { "${(it * 100).roundToInt()}%" }

/** Ready colours in two rows, then any colour with three lines. */
@Composable fun Colours(c: Int, clear: Boolean, f: (Int, Boolean) -> Unit) {
    val alpha = c ushr 24; val full = if (alpha == 0) 255 else alpha; val now by rememberUpdatedState(c)
    for (row in 0..1) Row(Modifier.fillMaxWidth().height(42.dp)) { for (i in 0..7) { val q = PALETTE[row * 8 + i]; val on = c and 0xFFFFFF == q && alpha > 0
        Canvas(Modifier.weight(1f).fillMaxHeight().hit("#%06X".format(q)) { f(q or (full shl 24), true) }) { drawCircle(Color(q or (255 shl 24)), 15.dp.toPx()); drawCircle(LINE, 15.dp.toPx(), style = Stroke(1.dp.toPx())); if (on) drawCircle(SEA, 18.dp.toPx(), style = Stroke(2.dp.toPx())) } } }
    val hsv = FloatArray(3).also { android.graphics.Color.colorToHSV(c, it) }; var keep by remember { mutableFloatStateOf(hsv[0]) }; if (hsv[1] < 0.02f || hsv[2] < 0.02f) hsv[0] = keep
    fun put(h: Float, s: Float, v: Float, done: Boolean) { keep = h; f(android.graphics.Color.HSVToColor((now ushr 24).let { if (it == 0) 255 else it }, floatArrayOf(h, s, v)), done) }
    SliderRow(if (Shell.thai) "เฉดสี" else "Hue", hsv[0], 0f, 359f, { "${it.roundToInt()}°" }) { v, d -> put(v, hsv[1], hsv[2], d) }
    SliderRow(if (Shell.thai) "ความสด" else "Strength", hsv[1], 0f, 1f, percent) { v, d -> put(hsv[0], v, hsv[2], d) }
    SliderRow(if (Shell.thai) "ความสว่าง" else "Brightness", hsv[2], 0f, 1f, percent) { v, d -> put(hsv[0], hsv[1], v, d) }
    if (clear) SliderRow(w("fade"), alpha / 255f, 0f, 1f, percent) { v, d -> f(now and 0xFFFFFF or ((v * 255).roundToInt() shl 24), d) }
}

/** A white box with round corners. */
@Composable fun Card(f: @Composable ColumnScope.() -> Unit) = Column(Modifier.fillMaxWidth().border(1.dp, LINE, RoundedCornerShape(20.dp)).padding(18.dp), content = f)

fun Dp.half() = this / 2
fun language(l: String) { State.lang = l; State.save(); lang = l }
