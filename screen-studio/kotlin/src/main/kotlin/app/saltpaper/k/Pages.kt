package app.saltpaper.k

import android.graphics.ImageDecoder
import android.os.Handler
import android.os.Looper
import android.util.LruCache
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.systemBars
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameMillis
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.FilterQuality
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.drawIntoCanvas
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalWindowInfo
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import app.saltpaper.shell.Doc
import app.saltpaper.shell.Hand
import app.saltpaper.shell.Shell
import app.saltpaper.shell.State
import app.saltpaper.shell.Store
import kotlinx.coroutines.delay
import java.io.File
import java.util.Locale
import java.util.concurrent.Executors
import kotlin.math.ceil
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

/** Small pictures: read and drawn by two helpers in the background, the last ninety are kept. */
object Thumbs {
    private val pool = Executors.newFixedThreadPool(2) { Thread(it, "thumbs").apply { isDaemon = true } }; private val main = Handler(Looper.getMainLooper()); private val have = LruCache<String, ImageBitmap>(90)
    fun now(k: String): ImageBitmap? = have[k]
    fun ask(k: String, f: () -> File?, done: (ImageBitmap) -> Unit) = pool.execute { have[k]?.let { b -> main.post { done(b) }; return@execute }; val b = runCatching { f()?.let { ImageDecoder.decodeBitmap(ImageDecoder.createSource(it)) } }.getOrNull()?.asImageBitmap() ?: return@execute; have.put(k, b); main.post { done(b) } }
    fun rest() = have.evictAll()
}
@Composable fun small(k: String, f: () -> File?): ImageBitmap? {
    var b by remember(k) { mutableStateOf(Thumbs.now(k)) }
    if (b == null) DisposableEffect(k) { var on = true; Thumbs.ask(k, f) { if (on) b = it }; onDispose { on = false } }
    return b
}
/** The picture fills the box, or fits inside it. */
@Composable fun Small(k: String, m: Modifier, round: Float, fill: Boolean, f: () -> File?) { val b = small(k, f); Canvas(if (fill) m.clip(RoundedCornerShape(round.dp)) else m) { val i = b ?: return@Canvas
    val q = if (fill) max(size.width / i.width, size.height / i.height) else min(size.width / i.width, size.height / i.height); val w = (i.width * q).roundToInt(); val h = (i.height * q).roundToInt()
    drawImage(i, dstOffset = IntOffset(((size.width - w) / 2).roundToInt(), ((size.height - h) / 2).roundToInt()), dstSize = IntSize(w, h), filterQuality = FilterQuality.Low) } }
@Composable fun Thumb(i: Store.Item, m: Modifier, round: Float, fill: Boolean) = Small("${i.id}@${i.changed}", m, round, fill) { Store.thumb(i.id) }

sealed interface Sheet { data class Pick(val slot: String) : Sheet; data class Item(val id: String) : Sheet; data class Delete(val id: String) : Sheet }

/** Everything the pages show. The editor has its own class. */
class Salt(private val a: android.app.Activity) {
    var tab by mutableIntStateOf(0); var sheet by mutableStateOf<Sheet?>(null); var filter by mutableStateOf("all"); var step by mutableIntStateOf(0); var what by mutableStateOf("paper")
    var items by mutableStateOf(emptyList<Store.Item>()); var home by mutableStateOf(State.home); var lock by mutableStateOf(State.lock); var last by mutableStateOf(State.last)
    var editor by mutableStateOf<Editor?>(null); var toast by mutableStateOf<Pair<String, Int>?>(null); var typing by mutableStateOf<Typing?>(null); val design = mutableStateMapOf<String, String>()
    class Typing(var now: String, val one: Boolean, val all: Boolean, val f: (String, Boolean) -> Unit)
    val hand = Hand(a, ::open, ::say); private var said = 0; private var after: (() -> Unit)? = null

    init { lang = State.lang; reload() }
    fun reload() { items = Store.all() }
    fun item(id: String) = items.find { it.id == id }
    fun say(t: String) { toast = t.replace("\u200b", "") to ++said }
    fun open(id: String) { sheet = null; reload(); val e = editor; if (e?.id == id) { e.again(); return }; e?.close(); editor = runCatching { Editor(id, this) }.getOrElse { say(word("bad_file")); null }; if (editor != null) { last = id; State.last = id; State.save() } }
    fun leave() { val e = editor ?: return; typed(); e.save(); e.close(); editor = null; typing = null; hand.saved(e.id); reload(); after?.invoke(); after = null }
    fun type(text: String, one: Boolean, all: Boolean, f: (String, Boolean) -> Unit) { typing = Typing(text, one, all, f) }
    fun typed() { val y = typing ?: return; typing = null; y.f(y.now, true) }
    fun use(d: Doc, id: String) { if (d.kind == "paper") { home(id); tab = 0 } else { val k = if (d.kind == "icon") "icon" else if (d.moves()) "move" else "clock"; after = { hand.pin(k, id) } }; leave() }
    fun home(id: String) { home = id; State.home = id; State.save() }
    fun lock(id: String) { lock = id; State.lock = id; State.save() }
    fun back() { if (typing != null) typed() else if (sheet != null) sheet = null else { val e = editor; if (e != null) { if (!e.back()) leave() } else if (tab != 0) tab = 0 else a.finish() } }
}

/** Which designs may go where. */
private fun fits(i: Store.Item, slot: String) = when (slot) { "home", "lock" -> i.kind == "paper"; "icon" -> i.kind == "icon"; else -> i.kind == "widget" }

@Composable fun App(s: Salt) {
    val bars = WindowInsets.systemBars.asPaddingValues(); val top = bars.calculateTopPadding().value; val bottom = bars.calculateBottomPadding().value
    Box(Modifier.fillMaxSize().background(Color.White)) {
        val e = s.editor
        if (e != null) key(e) { EditorPage(e, s, top, bottom) } else Column(Modifier.fillMaxSize().padding(top = top.dp)) {
            Box(Modifier.weight(1f).fillMaxWidth().clipToBounds()) { when (s.tab) { 0 -> Screen(s); 1 -> Library(s); 2 -> Studio(s); else -> Connect(s) } }
            Box(Modifier.fillMaxWidth().height(1.dp).background(LINE))
            Row(Modifier.fillMaxWidth().height((62 + bottom).dp).padding(bottom = bottom.dp)) { listOf("screen", "library", "studio", "connect").forEachIndexed { i, k -> val on = s.tab == i
                Column(Modifier.weight(1f).fillMaxHeight().hit(w(k)) { s.tab = i; if (i == 1) s.reload() }.padding(top = 9.dp), horizontalAlignment = Alignment.CenterHorizontally) { Box(Modifier.size(56.dp, 30.dp).then(if (on) Modifier.background(FOAM, RoundedCornerShape(15.dp)) else Modifier), Alignment.Center) { Icon(k, 24f, if (on) SEA else SOFT) }; Gap(2f); One(w(k), 12f, if (on) 600 else 500, if (on) INK else SOFT) } } }
        }
        s.sheet?.let { Over(s, it, bottom) }
        s.typing?.let { key(it) { TypeBar(it) { s.typed() } } }
        s.toast?.let { t -> LaunchedEffect(t.second) { delay(2600); if (s.toast?.second == t.second) s.toast = null }; Box(Modifier.align(Alignment.BottomCenter).padding(bottom = (bottom + 86).dp, start = 24.dp, end = 24.dp).background(INK, RoundedCornerShape(22.dp)).padding(18.dp, 11.dp)) { Say(t.first, 14f, 500, Color.White, align = TextAlign.Center) } }
    }
}

@Composable private fun Scrolled(f: @Composable ColumnScope.() -> Unit) = Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = SIDE)) { f(); Gap(28f) }

// ------------------------------------------------------------------------------------------------ screen

/** The time of day, new every minute. */
@Composable private fun clock(): IntArray = produceState(Shell.now()) { while (true) { delay(60_000 - System.currentTimeMillis() % 60_000 + 20); value = Shell.now() } }.value

/** A project that plays in a small window of its own. */
@Composable private fun Live(id: String, changed: Long, now: IntArray, m: Modifier) {
    var ms by remember { mutableLongStateOf(0L) }; var fresh by remember { mutableIntStateOf(0) }; val main = remember { Handler(Looper.getMainLooper()) }
    val doc = remember(id, changed) { runCatching { Store.load(id) }.getOrNull() } ?: return; val stage = remember(id, changed) { Stage(Store.dir(id), later = { main.post { fresh++ } }) }
    DisposableEffect(stage) { onDispose { stage.forget() } }
    if (doc.moves()) LaunchedEffect(stage) { val from = withFrameMillis { it }; while (true) withFrameMillis { ms = it - from } }
    Canvas(m) { fresh; val t = ms; drawIntoCanvas { stage.draw(it.nativeCanvas, doc, t, doc.wrap(t), Eye.cover(doc, size.width, size.height), now) } }
}

@Composable private fun Screen(s: Salt) = Scrolled {
    Title("your_screen"); val win = LocalWindowInfo.current.containerSize; val n = clock()
    Row(horizontalArrangement = Arrangement.spacedBy(16.dp)) { for (k in listOf("home", "lock")) Column(Modifier.weight(1f), horizontalAlignment = Alignment.CenterHorizontally) {
        val id = if (k == "home") s.home else s.lock; val round = RoundedCornerShape(26.dp)
        BoxWithConstraints(Modifier.fillMaxWidth().aspectRatio(win.width / win.height.toFloat()).clip(round).background(BACK).border(1.dp, LINE, round).hit(w(k)) { s.sheet = Sheet.Pick(k) }) {
            val bw = maxWidth; val bh = maxHeight; s.item(id)?.let { Live(id, it.changed, n, Modifier.fillMaxSize()) }; Box(Modifier.fillMaxSize().border(1.dp, LINE, round))
            if (k == "lock") { Box(Modifier.fillMaxWidth().offset(y = bh * 0.155f - 30.dp).height(60.dp), Alignment.Center) { One("%02d:%02d".format(Locale.ROOT, n[4], n[5]), bw.value * 0.24f, 500, INK.copy(alpha = 200 / 255f)) } }
            else for (j in 0..3) { val q = bw * 0.155f; Box(Modifier.offset(bw * (0.16f + 0.227f * j) - q / 2, bh - bw * 0.2f - q / 2).size(q).background(Color.White.copy(alpha = 150 / 255f), RoundedCornerShape(q * 0.3f))) }
        }
        Gap(8f); Box(Modifier.height(22.dp), Alignment.Center) { One(w(k), 13.5f, 500, SOFT) } } }
    Gap(12f); Pill(w("set_paper"), "check", true) { s.hand.paper(s.home, s.lock) }; Gap(10f); Say(w("paper_note"), 13.5f, 400, SOFT); Section("widgets")
    for ((k, icon, first) in listOf(Triple("clock", "clock", "clock"), Triple("icon", "app", "coral"), Triple("move", "moving", "sway"))) {
        val i = s.item(s.design[k] ?: "") ?: s.item(first)
        Row(Modifier.fillMaxWidth().height(92.dp)) {
            Box(Modifier.width(128.dp).fillMaxHeight().background(BACK, RoundedCornerShape(18.dp)).hit(w("choose")) { s.sheet = Sheet.Pick(k) }.padding(9.dp)) { if (i != null) Thumb(i, Modifier.fillMaxSize(), 0f, false) }
            Column(Modifier.weight(1f).padding(start = 14.dp)) { Row(Modifier.height(44.dp).padding(start = 2.dp, top = 4.dp), verticalAlignment = Alignment.CenterVertically) { Icon(icon, 20f, SEA); Spacer(Modifier.width(6.dp)); One(w("w_$k"), 15.5f, 600, INK) }; Pill(w("put"), "plus", false) { if (i != null) s.hand.pin(k, i.id) } }
        }
        Gap(14f)
    }
    Gap(12f); Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) { Pill(w("draw_new"), "brush", true, Modifier.weight(1f)) { s.tab = 2 }; Pill(w("bring_in"), "bring", false, Modifier.weight(1f)) { s.hand.pick("") } }
}

// ------------------------------------------------------------------------------------------------ library

@Composable private fun Grid(s: Salt, list: List<Store.Item>, f: (String) -> Unit) = LazyVerticalGrid(GridCells.Fixed(3), Modifier.fillMaxSize(), contentPadding = PaddingValues(start = SIDE, end = SIDE, bottom = 28.dp), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
    items(list, key = { it.id }) { i -> val paper = i.kind == "paper"; val round = RoundedCornerShape(18.dp)
        Column(Modifier.hit(i.name) { f(i.id) }) {
            Box(Modifier.fillMaxWidth().aspectRatio(1 / 1.5f).background(if (paper) BACK else FOAM, round)) {
                Thumb(i, Modifier.fillMaxSize().padding(if (paper) 0.dp else 10.dp), 18f, paper); Box(Modifier.fillMaxSize().border(1.dp, LINE, round))
                if (i.moves) Box(Modifier.align(Alignment.TopEnd).padding(7.dp).size(22.dp).background(Color.White.copy(alpha = 225 / 255f), CircleShape), Alignment.Center) { Icon("play", 13f, INK) }
                if (i.id == s.home || i.id == s.lock) Box(Modifier.padding(7.dp).size(22.dp).background(SEA, CircleShape), Alignment.Center) { Icon("check", 14f, Color.White) }
            }
            Box(Modifier.fillMaxWidth().height(36.dp).padding(top = 7.dp), Alignment.TopCenter) { One(i.name, 13f, 500, INK) }
        } }
}

@Composable private fun Library(s: Salt) = Column(Modifier.fillMaxSize()) {
    Column(Modifier.padding(horizontal = SIDE)) { Box(Modifier.fillMaxWidth()) { Column { Title("library") }; Tap("bring", 24f, INK, w("bring_in"), Modifier.align(Alignment.TopEnd).offset(x = 6.dp, y = 12.dp)) { s.hand.pick("") } }
        Chips(listOf("all" to w("all"), "paper" to w("papers"), "widget" to w("widgets"), "solid" to w("three")), s.filter) { s.filter = it }; Gap(14f) }
    val list = s.items.filter { when (s.filter) { "all" -> true; "solid" -> it.solid; "widget" -> it.kind != "paper"; else -> it.kind == s.filter } }
    if (list.isEmpty()) Column(Modifier.padding(horizontal = SIDE)) { Gap(40f); Say(w("empty"), 15f, 500, SOFT) } else Grid(s, list) { s.sheet = Sheet.Item(it) }
}

// ------------------------------------------------------------------------------------------------ studio

@Composable private fun Studio(s: Salt) = Scrolled {
    Title("studio")
    s.item(s.last)?.let { i -> val paper = i.kind == "paper"; Row(Modifier.fillMaxWidth().height(132.dp).background(FOAM, RoundedCornerShape(20.dp)).hit(w("go_on")) { s.open(i.id) }.padding(14.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(74.dp, 104.dp).background(Color.White, RoundedCornerShape(12.dp)).padding(if (paper) 0.dp else 6.dp)) { Thumb(i, Modifier.fillMaxSize(), 12f, paper) }
        Column(Modifier.weight(1f).padding(start = 16.dp)) { One(w("go_on"), 13.5f, 500, SOFT); Gap(4f); One(i.name, 19f, 600, INK) }; Icon("next", 24f, SOFT) } }
    Section("start_new"); val win = LocalWindowInfo.current.containerSize; val full = "${win.width} × ${win.height}"
    for ((k, icon, size) in listOf(Triple("paper", "screen", full), Triple("wide", "rect", "4 × 2"), Triple("small", "moving", "2 × 2"), Triple("icon", "app", "1 × 1"), Triple("three", "cube", full))) {
        val p = remember { MutableInteractionSource() }; val down by p.collectIsPressedAsState()
        Row(Modifier.fillMaxWidth().height(68.dp).then(if (down) Modifier.background(BACK, RoundedCornerShape(16.dp)) else Modifier).hit(w("n_$k"), p) { s.hand.fresh(k) }.padding(start = 3.dp, end = 9.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(46.dp).background(FOAM, RoundedCornerShape(14.dp)), Alignment.Center) { Icon(icon, 24f, SEA) }; Column(Modifier.weight(1f).padding(start = 15.dp)) { One(w("n_$k"), 16f, 600, INK); One(size, 13f, 400, SOFT) }; Icon("plus", 22f, SOFT) }
    }
}

// ------------------------------------------------------------------------------------------------ connect

@Composable private fun Connect(s: Salt) = Scrolled {
    Title("connect")
    Card { Say(w("sheet_title"), 18f, 600, INK); Gap(6f); Say(w("sheet_note"), 14f, 400, SOFT); Gap(12f); Chips(listOf("paper", "wide", "small", "icon").map { it to w("n_$it") }, s.what) { s.what = it }; Gap(14f); Pill(w("sheet"), "share", true) { s.hand.sheet(s.what) } }
    Gap(14f); Pill(w("bring_in"), "bring", false) { s.hand.pick("") }; Gap(14f)
    listOf("ibis", "blender", "block").forEachIndexed { n, k -> val open = s.step == n + 1
        Card { Row(Modifier.fillMaxWidth().height(26.dp).hit(w(k)) { s.step = if (open) 0 else n + 1 }, verticalAlignment = Alignment.CenterVertically) { One(w(k), 16.5f, 600, INK, Modifier.weight(1f)); Icon(if (open) "up" else "down", 22f, SOFT) }
            if (open) for (i in 1..3) { val q = "${k}_$i"; if (w(q) == q) continue; Gap(10f); Row { Box(Modifier.size(22.dp).background(FOAM, CircleShape), Alignment.Center) { One("$i", 12.5f, 600, SEA) }; Spacer(Modifier.width(12.dp)); Say(w(q), 14f, 400, SOFT, Modifier.weight(1f).padding(top = 1.dp)) } } }
        Gap(12f) }
    Section("language"); Segments(listOf("en" to "English", "th" to "ไทย"), lang) { language(it) }
    Section("about"); for (k in listOf("about_k", "about_all")) { Say(w(k), 14f, 400, SOFT); Gap(8f) }
    Say("Saltpaper K 0.1  ${Solid.name}", 13f, 400, SOFT); Gap(12f); Pill(w("notices"), "info", false) { s.hand.notices() }
}

// ------------------------------------------------------------------------------------------------ things on top

@Composable private fun Over(s: Salt, sheet: Sheet, bottom: Float) = BoxWithConstraints(Modifier.fillMaxSize()) {
    val f = remember { Animatable(0f) }; LaunchedEffect(Unit) { f.animateTo(1f, tween(180)) }
    val h = when (sheet) { is Sheet.Pick -> { val n = ceil(max(1, s.items.count { fits(it, sheet.slot) }) / 3f); min(26 + 46 + n * ((maxWidth.value - 64) / 3 * 1.5f + 36) + 28, maxHeight.value * 0.74f) }; is Sheet.Item -> 424f; else -> 212f } + bottom
    Box(Modifier.fillMaxSize().graphicsLayer { alpha = f.value }.background(Color.Black.copy(alpha = 90 / 255f)).pointerInput(Unit) { detectTapGestures { s.sheet = null } })
    Box(Modifier.align(Alignment.BottomCenter).fillMaxWidth().height(h.dp).graphicsLayer { translationY = size.height * (1 - f.value) }.background(Color.White, RoundedCornerShape(topStart = 28.dp, topEnd = 28.dp)).pointerInput(Unit) { detectTapGestures { } }.padding(bottom = bottom.dp)) {
        Box(Modifier.align(Alignment.TopCenter).padding(top = 9.dp).size(38.dp, 4.dp).background(LINE, RoundedCornerShape(2.dp)))
        Column(Modifier.fillMaxSize().padding(top = 26.dp)) { when (sheet) { is Sheet.Pick -> Pick(s, sheet.slot); is Sheet.Item -> Actions(s, sheet.id); is Sheet.Delete -> Sure(s, sheet.id) } }
    }
}

@Composable private fun Pick(s: Salt, slot: String) {
    Say(w("choose"), 20f, 600, INK, Modifier.padding(horizontal = SIDE)); Gap(14f)
    Grid(s, s.items.filter { fits(it, slot) }) { when (slot) { "home" -> s.home(it); "lock" -> s.lock(it); else -> s.design[slot] = it }; s.sheet = null }
}

@Composable private fun Actions(s: Salt, id: String) = Column(Modifier.padding(horizontal = SIDE)) {
    val i = s.item(id) ?: return@Column; Say(i.name, 20f, 600, INK); Gap(8f)
    for ((k, icon) in listOf("edit" to "brush", "use" to "check", "copy" to "copy", "send" to "send", "save_pic" to "picture", "delete" to "trash")) {
        val p = remember { MutableInteractionSource() }; val down by p.collectIsPressedAsState(); val c = if (k == "delete") RED else INK
        Row(Modifier.fillMaxWidth().height(58.dp).then(if (down) Modifier.background(BACK, RoundedCornerShape(14.dp)) else Modifier).hit(w(k), p) { s.sheet = null; when (k) { "edit" -> s.open(id); "copy" -> { Store.copy(id); s.reload() }; "send" -> s.hand.send(id); "save_pic" -> s.hand.picture(id); "delete" -> s.sheet = Sheet.Delete(id)
            else -> if (i.kind == "paper") { s.home(id); s.tab = 0 } else s.hand.pin(if (i.kind == "icon") "icon" else if (i.moves) "move" else "clock", id) } }.padding(start = 4.dp), verticalAlignment = Alignment.CenterVertically) { Icon(icon, 23f, c); Spacer(Modifier.width(19.dp)); One(w(k), 16f, 500, c) }
    }
}

@Composable private fun Sure(s: Salt, id: String) = Column(Modifier.padding(horizontal = SIDE)) {
    Say(w("del_ask"), 20f, 600, INK); Gap(6f); Say(s.item(id)?.name ?: "", 15f, 400, SOFT); Gap(18f)
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) { Pill(w("cancel"), "", false, Modifier.weight(1f)) { s.sheet = null }; Pill(w("delete"), "trash", true, Modifier.weight(1f)) { Store.delete(id); if (s.last == id) s.last = ""; s.sheet = null; s.reload() } }
}
