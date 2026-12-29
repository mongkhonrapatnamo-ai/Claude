package app.mewander.saver

import android.Manifest
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.text.format.Formatter
import android.util.Size
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlin.concurrent.thread

@Composable private fun Say(text: String, modifier: Modifier = Modifier, color: Color, fontSize: TextUnit, lineHeight: TextUnit = 1.4.em,
    fontWeight: FontWeight? = null, maxLines: Int = Int.MAX_VALUE, overflow: TextOverflow = TextOverflow.Clip) =
    Text(text, modifier, color, fontSize = fontSize, lineHeight = lineHeight, fontWeight = fontWeight, maxLines = maxLines, overflow = overflow)

/** The colours of Mewander, light and dark. */
internal class Tones(dark: Boolean) {
    val back = if (dark) Color(23, 17, 14) else Color(255, 250, 242)
    val card = if (dark) Color(38, 29, 24) else Color.White
    val soft = if (dark) Color(56, 43, 36) else Color(247, 237, 224)
    val ink = if (dark) Color(252, 242, 230) else Color(59, 38, 30)
    val faint = if (dark) Color(203, 178, 158) else Color(122, 92, 72)
    val teal = if (dark) Color(74, 190, 182) else Color(30, 110, 118)
    val warn = if (dark) Color(255, 170, 110) else Color(178, 72, 16)
    val onTeal = if (dark) Color(12, 34, 36) else Color.White
}

const val WALLS = "app.mewander.walls"

private val LocalTones = staticCompositionLocalOf { Tones(false) }

open class MainActivity : ComponentActivity() {
    protected val app get() = application as SaverApp
    protected val w get() = words(app.thai.value)
    private var held = emptyList<String>()

    override fun onCreate(saved: Bundle?) {
        super.onCreate(saved)
        enableEdgeToEdge()
        setContent {
            val dark = isSystemInDarkTheme()
            val t = remember(dark) { Tones(dark) }
            CompositionLocalProvider(LocalTones provides t) {
                MaterialTheme(if (dark) darkColorScheme(primary = t.teal) else lightColorScheme(primary = t.teal)) { Page() }
            }
        }
        if (saved == null) take(intent)
    }

    override fun onNewIntent(intent: Intent) { super.onNewIntent(intent); take(intent) }

    /** The wallpaper app opened the page and waits for what comes. */
    protected open val forWalls get() = false
    /** Files that can go to it although not every link gave one. */
    protected val some = mutableStateOf(emptyList<String>())
    private val hasWalls = mutableStateOf(false)

    override fun onResume() {
        super.onResume()
        hasWalls.value = packageManager.getLaunchIntentForPackage(WALLS) != null
    }

    private val signIn = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { r ->
        val a = Account.all.find { it.name == r.data?.getStringExtra("account") }
        if (r.resultCode == RESULT_OK && a != null) {
            // Those that failed for want of it.
            val again = app.queue.jobs.value.filter { waitsFor(it) == a }
            again.forEach { app.queue.retry(it.id) }
            say(w.signedInNow(a.name, again.isNotEmpty()))
        }
    }

    /** The site where the user has to sign in before this one can work. */
    private fun waitsFor(job: Job): Account? = if (job.stage == Stage.Failed && (job.problem == Problem.Login || job.problem == Problem.Expired)) Account.of(job.link) else null

    /** These links are on their way now. */
    protected open fun asked(links: List<String>) {}
    protected open fun hand(files: List<String>) {
        val uris = ArrayList(files.map(Uri::parse))
        val i = Intent(if (uris.size == 1) Intent.ACTION_SEND else Intent.ACTION_SEND_MULTIPLE).setPackage(WALLS).setType(if (uris.size == 1) contentResolver.getType(uris[0]) else "*/*")
        if (uris.size == 1) i.putExtra(Intent.EXTRA_STREAM, uris[0]) else i.putParcelableArrayListExtra(Intent.EXTRA_STREAM, uris)
        runCatching { startActivity(i.with(uris)) }
    }

    protected fun Intent.with(uris: List<Uri>): Intent {
        clipData = ClipData.newUri(contentResolver, "Link Saver", uris[0]).apply { uris.drop(1).forEach { addItem(ClipData.Item(it)) } }
        return addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
    }

    /** A link shared from another app starts right away. */
    protected open fun take(i: Intent) {
        if (i.action != Intent.ACTION_SEND || i.flags and Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY != 0) return
        start(Links.find(i.getStringExtra(Intent.EXTRA_TEXT).orEmpty()))
    }

    protected fun start(links: List<String>): Boolean {
        if (links.isEmpty()) { say(w.noLink); return false }
        if (Build.VERSION.SDK_INT < 29 && checkSelfPermission(Manifest.permission.WRITE_EXTERNAL_STORAGE) != PackageManager.PERMISSION_GRANTED) {
            held = links
            requestPermissions(arrayOf(Manifest.permission.WRITE_EXTERNAL_STORAGE), 1)
            return true
        }
        if (app.queue.add(links, forWalls) == 0) say(w.already)
        asked(links)
        return true
    }

    @Deprecated("Deprecated in Java")
    override fun onRequestPermissionsResult(code: Int, names: Array<String>, results: IntArray) {
        super.onRequestPermissionsResult(code, names, results)
        if (results.firstOrNull() == PackageManager.PERMISSION_GRANTED && held.isNotEmpty()) start(held)
        held = emptyList()
    }

    protected fun say(s: String) = Toast.makeText(this, s, Toast.LENGTH_SHORT).show()
    private val clipboard get() = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager

    private fun update() = thread { val r = app.update(); runOnUiThread { say(w.updated(r)) } }

    private fun copyLog() {
        clipboard.setPrimaryClip(ClipData.newPlainText("Link Saver log", app.reportText()))
        // Android 13 and later show their own message.
        if (Build.VERSION.SDK_INT < 33) say(w.copied)
    }

    private fun open(uri: String) {
        val u = Uri.parse(uri)
        runCatching { startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(u, contentResolver.getType(u)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)) }
    }

    @Composable private fun Page() {
        val t = LocalTones.current
        val thai by app.thai.collectAsState()
        val w = words(thai)
        val jobs by app.queue.jobs.collectAsState()
        var text by rememberSaveable { mutableStateOf("") }
        val links = remember(text) { Links.find(text) }
        val keyboard = LocalFocusManager.current

        LazyColumn(
            Modifier.fillMaxSize().background(t.back).imePadding(),
            contentPadding = WindowInsets.safeDrawing.only(WindowInsetsSides.Vertical + WindowInsetsSides.Horizontal).add(WindowInsets(18.dp, 10.dp, 18.dp, 24.dp)).asPaddingValues(),
        ) {
            item("top") {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Say("Link Saver", Modifier.weight(1f).semantics { heading() }, t.ink, 26.sp, fontWeight = FontWeight.Bold)
                    Quiet(w.otherLanguage) { app.setThai(!thai) }
                }
                Say(if (forWalls) w.forWalls else w.fair, color = t.faint, fontSize = 14.sp)
                Spacer(Modifier.height(16.dp))
            }
            item("box") {
                Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(20.dp)).background(t.card).padding(16.dp)) {
                    BasicTextField(
                        text, { text = it }, Modifier.fillMaxWidth().heightIn(min = 92.dp, max = 220.dp),
                        textStyle = TextStyle(t.ink, 16.sp, lineHeight = 23.sp), cursorBrush = SolidColor(t.teal),
                        decorationBox = { inner -> Box { if (text.isEmpty()) Say(w.hint, color = t.faint, fontSize = 16.sp); inner() } })
                    Spacer(Modifier.height(12.dp))
                    val load = @Composable { m: Modifier -> Pill(w.download(links.size), true, m) { if (start(links)) { text = ""; keyboard.clearFocus() } } }
                    // The links that were copied one after the other come together here, and are loaded in one go.
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        val go = forWalls && text.isEmpty()
                        Pill(if (go) w.pasteAndGo else if (text.isEmpty()) w.paste else w.pasteMore, go, if (go || text.isNotEmpty()) Modifier.weight(1f) else Modifier) {
                            val got = clipboard.primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(this@MainActivity)?.toString().orEmpty().take(20000)
                            val both = Links.added(text, got)
                            when {
                                got.isBlank() -> say(w.emptyClipboard)
                                both == null -> say(if (Links.find(got).isEmpty()) w.noLink else w.already)
                                !go || !start(Links.find(got)) -> text = both
                            }
                        }
                        if (text.isNotEmpty()) Pill(w.clear, false) { text = "" } else if (!forWalls) load(Modifier.weight(1f))
                    }
                    if (text.isNotEmpty()) { Spacer(Modifier.height(10.dp)); load(Modifier.fillMaxWidth()) }
                }
                if (some.value.isNotEmpty()) {
                    Spacer(Modifier.height(12.dp))
                    Pill(w.useThese(some.value.size), true, Modifier.fillMaxWidth()) { hand(some.value) }
                }
                Spacer(Modifier.height(20.dp))
            }
            // For a wallpaper the app knows what is best.
            if (!forWalls) item("quality") {
                val any by app.anyApp.collectAsState()
                Heading(w.quality)
                Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(24.dp)).background(t.soft).padding(4.dp)) {
                    for ((label, value) in listOf(w.best to false, w.anyApp to true))
                        Box(Modifier.weight(1f).heightIn(min = 44.dp).clip(RoundedCornerShape(20.dp)).background(if (any == value) t.card else Color.Transparent)
                            .selectable(any == value, role = Role.RadioButton) { app.setAnyApp(value) }, Alignment.Center) {
                            Say(label, color = if (any == value) t.teal else t.faint, fontSize = 15.sp, fontWeight = FontWeight.Medium)
                        }
                }
                Say((if (any) w.anyAppAbout else w.bestAbout) + " " + w.pictureSize, Modifier.padding(6.dp, 6.dp, 6.dp, 0.dp), t.faint, 13.sp)
                Spacer(Modifier.height(20.dp))
            }
            item("list") {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Heading(w.downloads, Modifier.weight(1f))
                    if (jobs.any { it.over }) Quiet(w.clearFinished) { app.queue.clearFinished() }
                }
                if (jobs.isEmpty()) Say(w.none, Modifier.padding(horizontal = 6.dp), t.faint, 15.sp, lineHeight = 21.sp)
            }
            val shown = jobs.asReversed()
            items(shown, { it.id }) { job ->
                val first = job === shown.first(); val last = job === shown.last()
                Column(Modifier.fillMaxWidth()
                    .clip(RoundedCornerShape(if (first) 20.dp else 0.dp, if (first) 20.dp else 0.dp, if (last) 20.dp else 0.dp, if (last) 20.dp else 0.dp)).background(t.card)) {
                    JobRow(job, w)
                    if (!last) HorizontalDivider(Modifier.padding(horizontal = 16.dp), color = t.soft)
                }
            }
            item("accounts") {
                val signedIn by app.signedIn.collectAsState()
                Spacer(Modifier.height(24.dp))
                Heading(w.accounts)
                for (a in Account.all) Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(start = 6.dp, bottom = 6.dp)) {
                    val on = a.name in signedIn
                    Say(w.account(a.name, on), Modifier.weight(1f), t.ink, 15.sp)
                    Pill(if (on) w.signOut else w.signIn, false) { if (on) { app.leave(a); say(w.signedOut(a.name)) } else signIn.launch(SignIn.page(this@MainActivity, a)) }
                }
                Say(w.accountsAbout, Modifier.padding(start = 6.dp, top = 2.dp), t.faint, 13.sp)
            }
            item("engine") {
                val state by app.engineState.collectAsState()
                val clips by app.engineVersion.collectAsState()
                val pictures by app.picturesVersion.collectAsState()
                Spacer(Modifier.height(24.dp))
                Heading(w.engine)
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(start = 6.dp)) {
                    Say(w.engineIs(state, "yt-dlp $clips  ·  gallery-dl $pictures"), Modifier.weight(1f), if (state == EngineState.Broken) t.warn else t.ink, 15.sp)
                    if (state == EngineState.Ready) Pill(w.update, false) { update() }
                }
                Spacer(Modifier.height(10.dp))
                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.padding(start = 6.dp)) {
                    Say(w.logAbout, Modifier.weight(1f).padding(end = 12.dp), t.faint, 13.sp, lineHeight = 18.sp)
                    Pill(w.copyLog, false) { copyLog() }
                }
            }
        }
    }

    @Composable private fun JobRow(job: Job, w: Words) {
        val t = LocalTones.current
        val file = job.saved.firstOrNull()?.takeIf { job.over }
        val row = if (file != null) Modifier.clickable(onClickLabel = w.open) { open(file) } else Modifier
        Row(row.fillMaxWidth().padding(16.dp, 12.dp, 8.dp, 12.dp), verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Say(job.title ?: job.link.substringAfter("://"), color = t.ink, fontSize = 16.sp, lineHeight = 21.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
                val size = { n: Long -> Formatter.formatShortFileSize(this@MainActivity, n) }
                val status = when (job.stage) {
                    Stage.Waiting -> w.waiting
                    Stage.Looking -> w.looking
                    Stage.Loading -> listOf(if (job.total > 0) "${size(job.got)} / ${size(job.total)}" else size(job.got), if (job.speed > 0) size(job.speed) + "/s" else "").filter { it.isNotEmpty() }.joinToString("  ")
                    Stage.Joining -> w.joining
                    Stage.Pictures -> w.pictures(job.got, job.total)
                    Stage.Saving -> w.saving
                    Stage.Done -> w.done(job.saved.size) + if (job.saved.size >= Pictures.MOST) "  ·  " + w.noMore(Pictures.MOST) else ""
                    Stage.Cancelled -> w.cancelled
                    Stage.Failed -> Account.of(job.link)?.let { w.withAccount(job.problem, it.name) } ?: w.problem(job.problem ?: Problem.Other)
                }
                val about = if (job.stage == Stage.Failed) status else listOf(Links.site(job.link), job.detail, status).filter { it.isNotEmpty() }.joinToString("  ·  ")
                Say(about, Modifier.padding(top = 2.dp), if (job.stage == Stage.Failed) t.warn else t.faint, 13.sp, lineHeight = 18.sp)
                if (file != null && hasWalls.value && job.toSee.isNotEmpty()) Row(Modifier.offset(x = (-12).dp)) { Quiet(w.wallpaper) { hand(job.toSee) } }
                waitsFor(job)?.let { a -> Row(Modifier.offset(x = (-12).dp)) { Quiet(w.signInTo(a.name)) { signIn.launch(SignIn.page(this@MainActivity, a)) } } }
                if (!job.over && job.stage != Stage.Waiting) {
                    val bar = Modifier.fillMaxWidth().padding(top = 8.dp, end = 8.dp).height(4.dp)
                    if ((job.stage == Stage.Loading || job.stage == Stage.Pictures) && job.total > 0) LinearProgressIndicator({ (job.got.toFloat() / job.total).coerceIn(0f, 1f) }, bar, t.teal, t.soft, gapSize = 0.dp, drawStopIndicator = {})
                    else LinearProgressIndicator(bar, t.teal, t.soft, gapSize = 0.dp)
                }
            }
            if (file != null) Thumb(file)
            else if (!job.over) Quiet(w.cancel) { app.queue.cancel(job.id) }
            else if (job.stage != Stage.Done) Quiet(w.retry) { app.queue.retry(job.id) }
        }
    }

    @Composable private fun Thumb(uri: String) {
        val picture by produceState<ImageBitmap?>(null, uri) {
            if (Build.VERSION.SDK_INT >= 29) value = withContext(Dispatchers.IO) { runCatching { contentResolver.loadThumbnail(Uri.parse(uri), Size(192, 192), null).asImageBitmap() }.getOrNull() }
        }
        Box(Modifier.padding(start = 12.dp, end = 8.dp).size(56.dp).clip(RoundedCornerShape(10.dp)).background(LocalTones.current.soft)) {
            picture?.let { Image(it, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop) }
        }
    }

    @Composable private fun Heading(s: String, m: Modifier = Modifier) =
        Say(s, m.padding(start = 6.dp, bottom = 8.dp).semantics { heading() }, LocalTones.current.ink, 17.sp, fontWeight = FontWeight.Bold)

    @Composable private fun Pill(label: String, strong: Boolean, m: Modifier = Modifier, click: () -> Unit) {
        val t = LocalTones.current
        Box(m.heightIn(min = 48.dp).clip(RoundedCornerShape(26.dp)).background(if (strong) t.teal else t.soft).clickable(role = Role.Button, onClick = click).padding(horizontal = 20.dp), Alignment.Center) {
            Say(label, color = if (strong) t.onTeal else t.teal, fontSize = if (strong) 17.sp else 15.sp, fontWeight = FontWeight.Bold)
        }
    }

    @Composable private fun Quiet(label: String, click: () -> Unit) =
        Box(Modifier.heightIn(min = 48.dp).clip(RoundedCornerShape(24.dp)).clickable(role = Role.Button, onClick = click).padding(horizontal = 12.dp), Alignment.Center) {
            Say(label, color = LocalTones.current.teal, fontSize = 15.sp, fontWeight = FontWeight.Medium)
        }
}
