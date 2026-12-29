package app.saltpaper.k

import android.content.Context
import android.content.Intent
import android.graphics.ImageDecoder
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.view.Choreographer
import android.view.View
import androidx.activity.ComponentActivity
import androidx.activity.addCallback
import androidx.activity.compose.setContent
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.grid.rememberLazyGridState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.ComposeView
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleOwner
import androidx.lifecycle.LifecycleRegistry
import androidx.lifecycle.setViewTreeLifecycleOwner
import androidx.savedstate.SavedStateRegistryController
import androidx.savedstate.SavedStateRegistryOwner
import androidx.savedstate.setViewTreeSavedStateRegistryOwner
import app.saltpaper.shell.Meter
import app.saltpaper.shell.Scenes
import app.saltpaper.shell.State
import java.io.File
import kotlin.math.min

/** The one window of prototype K. */
class MainActivity : ComponentActivity() {
    private lateinit var salt: Salt

    override fun onCreate(b: Bundle?) {
        super.onCreate(b); window.setDecorFitsSystemWindows(false); salt = Salt(this); setContent { App(salt) }
        intent.getStringExtra("open")?.let { salt.open(it) }; onBackPressedDispatcher.addCallback(this) { salt.back() }
    }
    override fun onNewIntent(i: Intent) { super.onNewIntent(i); i.getStringExtra("open")?.let { salt.open(it) } }
    override fun onResume() { super.onResume(); lang = State.lang; salt.home = State.home; salt.lock = State.lock; salt.reload() }
    override fun onStop() { super.onStop(); salt.editor?.save(); Thumbs.rest() }
    @Deprecated("fits a plain window") override fun onActivityResult(code: Int, result: Int, data: Intent?) { @Suppress("DEPRECATION") super.onActivityResult(code, result, data); salt.hand.result(code, result, data) }
}

// ------------------------------------------------------------------------------------------------ measuring

/** A plain window has no life cycle of its own that Compose could follow. */
private class Always : LifecycleOwner, SavedStateRegistryOwner {
    override val lifecycle = LifecycleRegistry(this); private val saved = SavedStateRegistryController.create(this); override val savedStateRegistry get() = saved.savedStateRegistry
    init { saved.performRestore(null); lifecycle.currentState = Lifecycle.State.RESUMED }
}

/** The page with 500 pictures that scrolls by itself. */
fun scrollView(c: Context, pictures: List<File>, meter: Meter): View = ComposeView(c).apply { val o = Always(); setViewTreeLifecycleOwner(o); setViewTreeSavedStateRegistryOwner(o); setContent { Scrolling(pictures, meter) } }

@Composable private fun Scrolling(pictures: List<File>, meter: Meter) {
    val state = rememberLazyGridState(); val k = LocalDensity.current.density
    LaunchedEffect(Unit) { val main = Handler(Looper.getMainLooper()); var from = 0L; var was = 0f; while (!meter.over) withFrameNanos { now ->
        // everything Android does for this picture on the main thread happens before the next message
        val a = System.nanoTime(); main.postAtFrontOfQueue { meter.picture(now, System.nanoTime() - a) }; if (from == 0L) from = now; val y = Scenes.scrolled((now - from) / 1_000_000) * k; val by = y - was; was = y
        // after a long stop it goes straight there, or everything in between would be built first
        val row = state.layoutInfo.visibleItemsInfo.firstOrNull()?.size?.height ?: 0
        if (row > 0 && by > state.layoutInfo.viewportSize.height) state.requestScrollToItem(min((y / row).toInt() * 3, pictures.size - 1), (y % row).toInt()) else state.dispatchRawDelta(by) } }
    LazyVerticalGrid(GridCells.Fixed(3), Modifier.fillMaxSize().background(Color.White).padding(horizontal = SIDE), state, horizontalArrangement = Arrangement.spacedBy(12.dp), userScrollEnabled = false) {
        items(pictures.size, key = { it }) { i -> val round = RoundedCornerShape(18.dp); Column { Box(Modifier.fillMaxWidth().aspectRatio(1 / 1.5f).background(BACK, round)) { Small("b$i", Modifier.fillMaxSize(), 18f, true) { pictures[i] }; Box(Modifier.fillMaxSize().border(1.dp, LINE, round)) }; Box(Modifier.fillMaxWidth().height(36.dp).padding(bottom = 4.dp), Alignment.Center) { One("Picture ${i + 1}", 13f, 500, INK) } } }
    }
}
