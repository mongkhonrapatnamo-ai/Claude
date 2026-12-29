package app.saltpaper.shell

import android.app.Activity
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.ImageDecoder
import android.net.Uri
import android.os.Bundle
import android.os.Environment
import android.provider.MediaStore
import android.provider.OpenableColumns
import android.view.WindowManager
import android.widget.Toast
import java.io.File
import java.nio.ByteBuffer
import kotlin.concurrent.thread
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.sqrt

/** New projects and their sizes. */
object Make {
    /** Size of a full wallpaper: this phone's own screen, upright. */
    fun screen(): Pair<Float, Float> {
        val b = Shell.app.getSystemService(WindowManager::class.java).maximumWindowMetrics.bounds
        return min(b.width(), b.height()).toFloat() to max(b.width(), b.height()).toFloat()
    }
    fun size(what: String): Pair<Float, Float> = when (what) { "wide" -> 1010f to 550f; "small" -> 500f to 550f; "icon" -> 250f to 275f; else -> screen() }
    fun kind(what: String) = when (what) { "wide", "small" -> "widget"; "icon" -> "icon"; else -> "paper" }

    fun blank(what: String): Doc {
        val (w, h) = size(what)
        val d = Doc(Words[when (what) { "wide" -> "n_wide"; "small" -> "n_small"; "icon" -> "n_icon"; "three" -> "n_three"; else -> "n_paper" }].replace("\u200b", ""), kind(what), w, h)
        d.bg = if (what == "three") listOf(-1, 0xFFDCEBF5.toInt()) else listOf(-1)
        return d
    }

    /** An empty page, or the paper shark for the 3D scene. */
    fun fresh(what: String): String {
        val d = blank(what)
        if (what != "three") return Store.create(d)
        d.layers += Layer(1, "model", "Shark", d.w / 2, d.h / 2, d.w, d.w).also { it.model = Model("shark.glb") }
        return Store.create(d).also { Store.model(Shell.app, "shark.glb", Store.dir(it)) }
    }
}

/** Brings pictures, GIFs, 3D models and project files into the library. */
object Bring {
    class Refused(val why: String) : Exception(why)

    /** Reads what the user picked or shared: into project [into], or as a new one. Gives the project's id. Not for the main thread. */
    fun take(c: Context, u: Uri, into: String = ""): String {
        val name = runCatching { c.contentResolver.query(u, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null } }.getOrNull() ?: u.lastPathSegment ?: ""
        val tmp = File(c.cacheDir, "in-${System.nanoTime()}")
        try {
            c.contentResolver.openInputStream(u)!!.use { s -> tmp.outputStream().use { o -> val b = ByteArray(65536); var left = 300L shl 20; while (true) { val n = s.read(b); if (n < 0) break; left -= n; if (left < 0) throw Refused("too big"); o.write(b, 0, n) } } }
            return file(tmp, name.substringAfterLast('/').substringBeforeLast('.').replace('_', ' ').trim().take(40), into)
        } finally { tmp.delete() }
    }

    fun file(f: File, name: String, into: String = ""): String {
        val head = ByteArray(32).also { b -> f.inputStream().use { it.read(b) } }
        val s = String(head, Charsets.ISO_8859_1)
        return when {
            s.startsWith("PK") -> f.inputStream().use { Store.unpack(it) }
            s.startsWith("glTF") -> add(into, name, "Model") { d, assets -> solid(d, f, assets, ".glb") }
            s.trimStart().startsWith("{") -> add(into, name, "Model") { d, assets -> solid(d, f, assets, ".gltf") }
            s.startsWith("GIF8") -> add(into, name, "GIF") { d, assets -> film(d, f, assets) }
            else -> add(into, name, "Picture") { d, assets -> still(d, f, assets) }
        }
    }

    private fun free(assets: File, start: String): String { val used = assets.list().orEmpty().map { it.substringBefore('.').substringBefore('_') }.toSet(); var i = 1; while ("$start$i" in used) i++; return "$start$i" }

    private fun add(into: String, name: String, word: String, make: (Doc?, File) -> Layer): String {
        if (into.isNotEmpty()) {
            val d = Store.load(into); val a = File(Store.dir(into), "assets").apply { mkdirs() }
            val l = make(d, a); l.id = d.nextId(); l.name = name.ifEmpty { word }; d.layers += l; Store.save(into, d.text()); return into
        }
        val id = Store.newId(); val a = File(Store.dir(id), "assets").apply { mkdirs() }
        try {
            val l = make(null, a); l.id = 1; l.name = name.ifEmpty { word }
            val d = if (l.type == "model") Make.blank("three") else fitting(l.w, l.h)
            if (l.type == "model") { l.x = d.w / 2; l.y = d.h / 2; l.w = d.w; l.h = d.w }
            else { l.x = d.w / 2; l.y = d.h / 2; val k = max(d.w / l.w, d.h / l.h); l.w *= k; l.h *= k }
            d.name = name.ifEmpty { d.name }; d.layers += l; Store.save(id, d.text()); return id
        } catch (e: Exception) { Store.dir(id).deleteRecursively(); throw e }
    }

    /** A picture drawn on one of our sheets goes back to the page it was made for. */
    private fun fitting(w: Float, h: Float): Doc {
        for (k in listOf("wide", "small", "icon")) { val (a, b) = Make.size(k); if (abs(w / h - a / b) < 0.004f && (w / a).let { abs(it - Math.round(it * 4) / 4f) < 0.01f }) { if (k == "small" && w <= 251f) continue; return Make.blank(k).also { it.bg = listOf(0) } } }
        return Make.blank("paper")
    }

    private fun place(l: Layer, d: Doc?, w: Float, h: Float) {
        l.w = w; l.h = h; if (d == null) return
        l.x = d.w / 2; l.y = d.h / 2
        val same = abs(w / h - d.w / d.h) < 0.004f
        val k = if (same) d.w / w else min(1f, min(d.w / w, d.h / h) * 0.9f)
        l.w = w * k; l.h = h * k
    }

    /** The file that just came in as the last layer takes the place of layer [old]: same spot, same width, same movement. */
    fun swap(id: String, old: Int) {
        val d = Store.load(id); val l = d.layers.find { it.id == old } ?: return; val n = d.layers.last(); if (n.id == old || n.type != l.type) return
        l.src = n.src; l.frames = n.frames; l.h = l.w * n.h / n.w; d.layers.remove(n); Store.save(id, d.text())
    }

    private fun solid(d: Doc?, f: File, a: File, end: String): Layer {
        val n = free(a, "m") + end; f.copyTo(File(a, n))
        return Layer(0, "model", "", 0f, 0f, 1f, 1f).also { l -> l.model = Model(n); if (d != null) { val s = min(d.w, d.h); l.x = d.w / 2; l.y = d.h / 2; l.w = s; l.h = s } }
    }

    private fun still(d: Doc?, f: File, a: File): Layer {
        val o = BitmapFactory.Options().apply { inJustDecodeBounds = true }; BitmapFactory.decodeFile(f.path, o)
        val turned = runCatching { android.media.ExifInterface(f.path).getAttributeInt(android.media.ExifInterface.TAG_ORIENTATION, 1) }.getOrDefault(1) > 1
        val end = when (o.outMimeType) { "image/png" -> ".png"; "image/jpeg" -> ".jpg"; "image/webp" -> ".webp"; else -> "" }
        val n = free(a, "p"); val l = Layer(0, "image", "", 0f, 0f, 1f, 1f)
        if (end.isNotEmpty() && !turned && o.outWidth in 1..4096 && o.outHeight in 1..4096) { f.copyTo(File(a, n + end)); l.src = n + end; place(l, d, o.outWidth.toFloat(), o.outHeight.toFloat()); return l }
        val b = try { ImageDecoder.decodeBitmap(ImageDecoder.createSource(f)) { x, i, _ -> x.allocator = ImageDecoder.ALLOCATOR_SOFTWARE; val k = max(i.size.width, i.size.height) / 4096f; if (k > 1) x.setTargetSize((i.size.width / k).toInt(), (i.size.height / k).toInt()) } } catch (e: Exception) { throw Refused("not a picture") }
        l.src = n + if (b.hasAlpha()) ".png" else ".jpg"
        File(a, l.src).outputStream().use { b.compress(if (b.hasAlpha()) Bitmap.CompressFormat.PNG else Bitmap.CompressFormat.JPEG, 95, it) }
        place(l, d, b.width.toFloat(), b.height.toFloat()); return l
    }

    private fun film(d: Doc?, f: File, a: File): Layer {
        val n = free(a, "g"); val list = ArrayList<Pair<String, Int>>(); var w = 0; var h = 0; var last: IntArray? = null
        try {
            Gif.read(f.readBytes()) { gw, gh, px, ms ->
                w = gw; h = gh
                if (last?.contentEquals(px) == true) list[list.size - 1] = list.last().let { it.first to it.second + ms }
                else { val m = "${n}_%03d.png".format(list.size); val b = Bitmap.createBitmap(px, gw, gh, Bitmap.Config.ARGB_8888); File(a, m).outputStream().use { b.compress(Bitmap.CompressFormat.PNG, 100, it) }; b.recycle(); list += m to ms; last = px }
                list.size < 300
            }
        } catch (e: Exception) { if (list.isEmpty()) throw Refused("broken GIF") }
        if (list.isEmpty()) throw Refused("empty GIF")
        // hundreds of big pictures would fill the phone's memory: 160 MB at most, both prototypes alike
        val k = sqrt(160e6 / (w.toDouble() * h * 4 * list.size)).toFloat()
        if (k < 1f) for ((m, _) in list) { val g = File(a, m); val b = BitmapFactory.decodeFile(g.path); val s = Bitmap.createScaledBitmap(b, max(1, (w * k).toInt()), max(1, (h * k).toInt()), true); g.outputStream().use { s.compress(Bitmap.CompressFormat.PNG, 100, it) }; b.recycle(); s.recycle() }
        return Layer(0, "image", "", 0f, 0f, 1f, 1f).also { it.src = list[0].first; it.frames = list; place(it, d, w.toFloat(), h.toFloat()) }
    }
}

/** Saving to the phone's Pictures and Download folders, and sharing from there. */
object Give {
    private fun write(c: Context, name: String, mime: String, f: (java.io.OutputStream) -> Unit): Uri {
        val pic = mime.startsWith("image/")
        val v = ContentValues().apply { put(MediaStore.MediaColumns.DISPLAY_NAME, name); put(MediaStore.MediaColumns.MIME_TYPE, mime)
            put(MediaStore.MediaColumns.RELATIVE_PATH, (if (pic) Environment.DIRECTORY_PICTURES else Environment.DIRECTORY_DOWNLOADS) + "/Saltpaper"); put(MediaStore.MediaColumns.IS_PENDING, 1) }
        val r = c.contentResolver; val u = r.insert(if (pic) MediaStore.Images.Media.EXTERNAL_CONTENT_URI else MediaStore.Downloads.EXTERNAL_CONTENT_URI, v)!!
        r.openOutputStream(u)!!.use(f); r.update(u, ContentValues().apply { put(MediaStore.MediaColumns.IS_PENDING, 0) }, null, null); return u
    }
    fun picture(c: Context, name: String, b: Bitmap) = write(c, "$name.png", "image/png") { b.compress(Bitmap.CompressFormat.PNG, 100, it) }
    fun project(c: Context, id: String): Uri { val f = Store.pack(id); return write(c, f.name, "application/zip") { o -> f.inputStream().use { it.copyTo(o) } }.also { f.delete() } }
    fun share(c: Context, u: Uri, mime: String) = c.startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).setType(mime).putExtra(Intent.EXTRA_STREAM, u).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION).apply { clipData = android.content.ClipData.newRawUri(null, u) }, null).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
}

/** Receives files from other apps' share menus and "open with". */
class ShareActivity : Activity() {
    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        @Suppress("DEPRECATION") val u: Uri? = if (intent.action == Intent.ACTION_SEND) intent.getParcelableExtra(Intent.EXTRA_STREAM) else intent.data
        if (u == null) return finish()
        thread {
            val r = runCatching { Bring.take(this, u) }
            runOnUiThread {
                r.onSuccess { id -> Toast.makeText(this, Words["added"], Toast.LENGTH_SHORT).show(); startActivity(packageManager.getLaunchIntentForPackage(packageName)!!.putExtra("open", id).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP)) }
                r.onFailure { android.util.Log.w("Saltpaper", "bring", it); Toast.makeText(this, Words["bad_file"], Toast.LENGTH_LONG).show() }
                finish()
            }
        }
    }
}
