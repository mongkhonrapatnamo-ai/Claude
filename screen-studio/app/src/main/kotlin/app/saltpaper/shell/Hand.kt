package app.saltpaper.shell

import android.Manifest
import android.app.Activity
import android.content.ClipData
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.SystemClock
import android.provider.MediaStore
import android.provider.Settings
import android.util.Log
import app.saltpaper.rust.Native
import org.json.JSONArray
import org.json.JSONObject
import java.io.File

/** What Rust asks of Android. Answers go back as events through [tell]. */
class Hand(private val a: Activity, private val tell: (JSONObject) -> Unit) {
    /** what the files are for that the user is choosing now */
    private var into = "new"
    fun keep(b: Bundle) = b.putString("into", into)
    fun back(b: Bundle?) { b?.getString("into")?.let { into = it } }

    private fun event(k: String, v: Any) = JSONObject().put(k, v).let { j -> a.runOnUiThread { tell(j) } }
    private fun say(word: String) = event("toast", word)
    /** Something that takes a while; when it goes wrong the user is told. */
    private fun work(f: () -> Unit) = Phone.work.execute { try { f() } catch (e: Fetch.No) { say(e.why) } catch (e: Throwable) { Log.w(TAG, "asked", e); say("bad_file") } }

    /** True when it was for me. */
    fun act(j: JSONObject): Boolean {
        when (j.getString("do")) {
            "changed" -> Phone.nudge()
            "saved" -> { val id = j.optString("id"); work { Widgets.changed(a, id) }; Phone.nudge() }
            "paper" -> runCatching { PaperService.ask(a) }.onFailure { Log.w(TAG, "wallpaper page", it) }
            "pin" -> work { if (!Widgets.pin(a, j.getString("kind"), j.getString("project"), j.optString("app"), j.optString("label"))) say("no_pin") }
            "share" -> { val f = j.getJSONArray("files"); Give.share(a, List(f.length()) { Out.uri(a, File(f.getString(it))) }, j.getString("mime")) }
            "save" -> work { val u = Give.save(a, File(j.getString("path")), j.getString("mime")); j.optString("tell").let { if (it.isNotEmpty()) say(it) }; if (j.optBoolean("share")) a.runOnUiThread { Give.share(a, listOf(u), j.getString("mime")) } }
            "pick" -> pick(j.getString("for"), j.optString("what"), j.optBoolean("many"))
            "link" -> { into = "new"; runCatching { ask(Intent("app.mewander.saver.GET").setPackage(SAVER).putExtra("lang", if (Native.slip("words", "keys" to JSONArray().put("done"))["done"] == "Done") "en" else "th"), LINK) }.onFailure { say("link_none") } }
            "walls" -> work { event("walls", Walls.list(a)) }
            "wall" -> { val n = j.getJSONArray("ids"); for (i in 0 until n.length()) { val id = n.getString(i); Phone.work.execute { event("wall", JSONObject().put("id", id).apply { try { put("path", Walls.file(a, id).path) } catch (e: Exception) { Log.w(TAG, "from the older app", e); put("error", (e as? Fetch.No)?.why ?: "bad_file") } }) } } }
            "apps" -> work { apps() }
            "notices" -> a.startActivity(Intent(a, NoticesActivity::class.java))
            // a question of the phone's own, and only because the user has just asked for it here
            "allow" -> if (j.optString("what") == "calendar") { asked = SystemClock.elapsedRealtime(); a.requestPermissions(arrayOf(Manifest.permission.READ_CALENDAR), CALENDAR) }
            else -> return false
        }
        return true
    }

    // --------------------------------------------------------------------------------------------- files

    @Suppress("DEPRECATION") private fun ask(i: Intent, code: Int) = a.startActivityForResult(i, code)

    private fun pick(tag: String, what: String, many: Boolean) {
        into = tag
        val files = Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*").putExtra(Intent.EXTRA_ALLOW_MULTIPLE, many)
        val still = what == "image"
        val i = when {
            what != "media" && !still -> files
            Build.VERSION.SDK_INT >= 33 -> Intent(MediaStore.ACTION_PICK_IMAGES).apply { if (still) type = "image/*"; if (many) putExtra(MediaStore.EXTRA_PICK_IMAGES_MAX, minOf(50, MediaStore.getPickImagesMaxLimit())) }
            else -> files.putExtra(Intent.EXTRA_MIME_TYPES, if (still) arrayOf("image/*") else arrayOf("image/*", "video/*"))
        }
        runCatching { ask(i, PICK) }.recoverCatching { ask(files, PICK) }.onFailure { say("bad_file") }
    }

    private var asked = 0L
    /** The user has answered whether the calendar may be read. An answer that comes without a question being shown means that only the settings can change it now. */
    fun allowed(code: Int, yes: Boolean) {
        if (code != CALENDAR) return
        if (yes) Watch.plans(a) else if (SystemClock.elapsedRealtime() - asked < 400) runCatching { a.startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", a.packageName, null))) }
        Phone.later { Phone.look(a.applicationContext); event("facts", Phone.facts(a)) }; phone()
    }

    fun result(code: Int, result: Int, data: Intent?) { if ((code == PICK || code == LINK) && result == Activity.RESULT_OK && data != null) take(uris(data.clipData, data.data), into) }
    private fun uris(c: ClipData?, one: Uri?): List<Uri> = (c?.let { List(it.itemCount) { n -> it.getItemAt(n).uri } }.orEmpty().filterNotNull().ifEmpty { listOfNotNull(one) }).distinct()

    /** Files from the share menu of another app, or opened with this one. */
    fun shared(i: Intent?): Boolean {
        if (i == null || i.action !in listOf(Intent.ACTION_SEND, Intent.ACTION_SEND_MULTIPLE, Intent.ACTION_VIEW) || i.flags and Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY != 0) return false
        @Suppress("DEPRECATION") val more: List<Uri> = if (i.action == Intent.ACTION_SEND_MULTIPLE) i.getParcelableArrayListExtra<Uri>(Intent.EXTRA_STREAM).orEmpty() else listOfNotNull(i.getParcelableExtra<Uri>(Intent.EXTRA_STREAM))
        // only what other apps hand over: a path into our own files is nobody's business
        val all = (more.ifEmpty { uris(i.clipData, i.data) }).filter { it.scheme == "content" && it.authority?.startsWith(a.packageName) != true }.take(50); if (all.isEmpty()) return false
        take(all, "new"); return true
    }

    private fun take(all: List<Uri>, tag: String) {
        if (all.isEmpty()) return
        for (u in all) Phone.work.execute {
            val p = JSONObject().put("for", tag).put("of", all.size).put("name", Fetch.name(a, u))
            try { p.put("path", Fetch.take(a, u).path) } catch (e: Exception) { Log.w(TAG, "file", e); p.put("error", (e as? Fetch.No)?.why ?: "bad_file") }
            event("picked", p)
        }
    }

    // --------------------------------------------------------------------------------------------- the other apps on this phone

    /** Names first, then the pictures, a few at a time: a hundred of them take a moment. */
    private fun apps() {
        val m = a.packageManager; val dir = File(a.cacheDir, "apps").apply { mkdirs() }
        val all = m.queryIntentActivities(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0).distinctBy { it.activityInfo.packageName }.filter { it.activityInfo.packageName != a.packageName }
            .map { Triple(it, it.loadLabel(m).toString(), runCatching { m.getPackageInfo(it.activityInfo.packageName, 0).lastUpdateTime }.getOrDefault(1L)) }.sortedBy { it.second.lowercase() }
        event("apps", JSONArray(all.map { JSONArray(listOf(it.first.activityInfo.packageName, it.second, it.third)) }))
        var here = JSONArray()
        for ((r, _, t) in all) {
            val n = r.activityInfo.packageName; val f = File(dir, "$n.png")
            if (!f.isFile || f.lastModified() < t) runCatching { val b = Bitmap.createBitmap(144, 144, Bitmap.Config.ARGB_8888); r.loadIcon(m).apply { setBounds(0, 0, 144, 144); draw(Canvas(b)) }; f.outputStream().use { b.compress(Bitmap.CompressFormat.PNG, 100, it) }; b.recycle() }.onFailure { Log.w(TAG, "icon of $n", it) }
            here.put(n); if (here.length() == 8) { event("icons", here); here = JSONArray() }
        }
        event("icons", here)
    }

    /** What the pages show about this phone. */
    fun phone() = Phone.work.execute {
        val p = JSONObject().put("set", Phone.ours(a)).put("link", Phone.has(a, SAVER)).put("calendar", Plans.may(a)).put("plays", Moving.works()).put("version", runCatching { a.packageManager.getPackageInfo(a.packageName, 0).versionName }.getOrNull() ?: "")
        if (Phone.has(a, Walls.APP)) p.put("walls", runCatching { JSONObject(Walls.list(a)).optJSONArray("shots")?.length() ?: 0 }.getOrDefault(0))
        event("phone", p)
    }

    companion object { private const val PICK = 41; private const val LINK = 42; private const val CALENDAR = 43; private const val SAVER = "app.mewander.saver" }
}

/** The library of Mewander Walls. It opens only to apps signed with the same key. Nothing is changed or deleted there. */
object Walls {
    const val APP = "app.mewander.walls"
    private const val DOOR = "app.mewander.walls.library"
    fun list(c: android.content.Context): String = c.contentResolver.acquireUnstableContentProviderClient(DOOR)?.use { it.call("library", null, null)?.getString("library") } ?: throw Fetch.No("bad_file")
    fun file(c: android.content.Context, id: String): File = c.contentResolver.acquireUnstableContentProviderClient(DOOR)?.use { p ->
        val f = p.openFile(Uri.parse("content://$DOOR/$id"), "r") ?: throw Fetch.No("bad_file")
        android.os.ParcelFileDescriptor.AutoCloseInputStream(f).let { Fetch.copy(c, it, f.statSize) }
    } ?: throw Fetch.No("bad_file")
}
