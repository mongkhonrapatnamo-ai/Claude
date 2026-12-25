package app.mewander.saver

import android.content.Intent
import android.net.Uri
import android.os.Bundle
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.lifecycleScope
import androidx.lifecycle.repeatOnLifecycle
import kotlinx.coroutines.launch

/**
 * The page as the wallpaper app opens it: action app.mewander.saver.GET for a result, with or without links in EXTRA_TEXT. When everything that was
 * asked for here has come, the files go back to that app and the page closes. Whoever leaves earlier finds them in the gallery, or comes back here.
 */
class GetActivity : MainActivity() {
    private val wanted = LinkedHashSet<String>()
    private var handed = false
    override val forWalls get() = true

    override fun onCreate(saved: Bundle?) {
        saved?.getStringArrayList("wanted")?.let(wanted::addAll)
        super.onCreate(saved)
        // What comes here is handed to whoever opened the page, and that is only ever the wallpaper app.
        if (callingPackage != WALLS) { finish(); return }
        // Asked for earlier, when the page was left.
        if (saved == null) wanted += app.queue.jobs.value.filter { it.wallpaper && !it.over }.map { Links.same(it.link) }
        lifecycleScope.launch { repeatOnLifecycle(Lifecycle.State.RESUMED) { app.queue.jobs.collect { look(it) } } }
    }

    override fun onPause() {
        super.onPause()
        if (isFinishing && !handed && app.queue.jobs.value.any { !it.over && Links.same(it.link) in wanted }) say(w.goesOn)
    }

    override fun onSaveInstanceState(out: Bundle) { super.onSaveInstanceState(out); out.putStringArrayList("wanted", ArrayList(wanted)) }

    override fun take(i: Intent) {
        app.speakLike(i.getStringExtra("lang"))
        val text = i.getStringExtra(Intent.EXTRA_TEXT).orEmpty()
        if (text.isNotBlank() && callingPackage == WALLS) start(Links.find(text))
    }

    override fun asked(links: List<String>) { wanted += links.map(Links::same); look(app.queue.jobs.value) }

    private fun look(jobs: List<Job>) {
        val came = Came.of(wanted, jobs)
        some.value = came?.files.orEmpty()
        if (came?.all == true && came.files.isNotEmpty()) hand(came.files)
    }

    override fun hand(files: List<String>) {
        if (isFinishing) return
        handed = true
        val uris = files.map(Uri::parse)
        setResult(RESULT_OK, Intent().setData(uris[0]).with(uris))
        finish()
    }
}
