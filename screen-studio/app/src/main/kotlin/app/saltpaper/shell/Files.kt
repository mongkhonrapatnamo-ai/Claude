package app.saltpaper.shell

import android.app.Activity
import android.content.ClipData
import android.content.ContentProvider
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.database.Cursor
import android.database.MatrixCursor
import android.graphics.Bitmap
import android.graphics.ImageDecoder
import android.net.Uri
import android.os.Bundle
import android.os.Environment
import android.os.ParcelFileDescriptor
import android.provider.MediaStore
import android.provider.OpenableColumns
import android.view.WindowInsets
import android.widget.ScrollView
import android.widget.TextView
import app.saltpaper.rust.Native
import java.io.File
import java.io.InputStream
import kotlin.math.sqrt

/** Files that come in: copied into our own cache first, because the permission to read them ends soon. Rust looks at them there and takes them away again. Not for the main thread. */
object Fetch {
    /** [why] is the key of the words that tell the user. */
    class No(val why: String) : Exception(why)
    private const val SPARE = 300L shl 20
    private const val MOST = 4L shl 30

    fun name(c: Context, u: Uri): String = runCatching { c.contentResolver.query(u, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null } }.getOrNull() ?: u.lastPathSegment?.substringAfterLast('/') ?: ""

    fun take(c: Context, u: Uri): File {
        val size = runCatching { c.contentResolver.openAssetFileDescriptor(u, "r")?.use { it.length } }.getOrNull() ?: -1
        return copy(c, c.contentResolver.openInputStream(u) ?: throw No("bad_file"), size)
    }
    fun copy(c: Context, from: InputStream, size: Long): File {
        if (size > MOST) throw No("too_big")
        if (c.filesDir.usableSpace < maxOf(size, 0) + SPARE) throw No("no_room")
        val f = File(c.cacheDir, "in-${System.nanoTime()}")
        try {
            from.use { s -> f.outputStream().use { o -> val b = ByteArray(1 shl 16); var n = 0L; while (true) { val k = s.read(b); if (k < 0) break; o.write(b, 0, k); n += k; if (n > MOST) throw No("too_big"); if (size < 0 && n and 0xFFFFFF < k && c.filesDir.usableSpace < SPARE) throw No("no_room") } } }
            return help(c, f)
        } catch (e: Exception) { f.delete(); throw e }
    }

    /** Some pictures only the phone itself can read (HEIC, AVIF), others are too large to keep as they are: they become JPEG or PNG. */
    private fun help(c: Context, f: File): File {
        if (Native.ask("needs_help", "path" to f.path) != true) return f
        val b = try {
            ImageDecoder.decodeBitmap(ImageDecoder.createSource(f)) { d, i, _ ->
                d.allocator = ImageDecoder.ALLOCATOR_SOFTWARE; val k = sqrt(i.size.width.toDouble() * i.size.height / 16e6)
                if (k > 1) d.setTargetSize((i.size.width / k).toInt().coerceAtLeast(1), (i.size.height / k).toInt().coerceAtLeast(1))
            }
        } catch (e: Exception) { return f }                                             // not a picture at all: Rust knows better what to say about it
        val o = File(c.cacheDir, "in-${System.nanoTime()}")
        o.outputStream().use { b.compress(if (b.hasAlpha()) Bitmap.CompressFormat.PNG else Bitmap.CompressFormat.JPEG, 95, it) }; b.recycle(); f.delete(); return o
    }
    /** What was left behind when the app was closed in the middle. */
    fun tidy(c: Context) { val old = System.currentTimeMillis() - 3_600_000; for (d in listOf(c.cacheDir, File(c.cacheDir, "out"))) d.listFiles()?.forEach { if (it.isFile && it.lastModified() < old && (it.name.startsWith("in-") || d.name == "out")) it.delete() } }
}

/** Files that go out. */
object Give {
    /** Into the phone's own folders, where every app finds it. */
    fun save(c: Context, f: File, mime: String): Uri {
        val pic = mime.startsWith("image/"); val film = mime.startsWith("video/")
        val v = ContentValues().apply {
            put(MediaStore.MediaColumns.DISPLAY_NAME, f.name); put(MediaStore.MediaColumns.MIME_TYPE, mime); put(MediaStore.MediaColumns.IS_PENDING, 1)
            put(MediaStore.MediaColumns.RELATIVE_PATH, (if (pic) Environment.DIRECTORY_PICTURES else if (film) Environment.DIRECTORY_MOVIES else Environment.DIRECTORY_DOWNLOADS) + "/Saltpaper")
        }
        val r = c.contentResolver; val u = r.insert(if (pic) MediaStore.Images.Media.EXTERNAL_CONTENT_URI else if (film) MediaStore.Video.Media.EXTERNAL_CONTENT_URI else MediaStore.Downloads.EXTERNAL_CONTENT_URI, v)!!
        try { r.openOutputStream(u)!!.use { o -> f.inputStream().use { it.copyTo(o) } } } catch (e: Exception) { r.delete(u, null, null); throw e }
        r.update(u, ContentValues().apply { put(MediaStore.MediaColumns.IS_PENDING, 0) }, null, null); return u
    }
    fun share(a: Activity, all: List<Uri>, mime: String) {
        if (all.isEmpty()) return
        val i = if (all.size == 1) Intent(Intent.ACTION_SEND).putExtra(Intent.EXTRA_STREAM, all[0]) else Intent(Intent.ACTION_SEND_MULTIPLE).putParcelableArrayListExtra(Intent.EXTRA_STREAM, ArrayList(all))
        i.setType(mime).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION).clipData = ClipData.newRawUri(null, all[0]).apply { all.drop(1).forEach { addItem(ClipData.Item(it)) } }
        a.startActivity(Intent.createChooser(i, null))
    }
}

/** Hands out what Rust has put into cache/out, and nothing else, to the app the user has chosen in the share menu. */
class Out : ContentProvider() {
    companion object { fun uri(c: Context, f: File): Uri = Uri.Builder().scheme("content").authority(c.packageName + ".out").appendPath(f.name).build() }
    private fun file(u: Uri): File? { val n = u.pathSegments.singleOrNull() ?: return null; val d = File(context!!.cacheDir, "out"); return File(d, n).takeIf { it.canonicalFile.parentFile == d.canonicalFile && it.isFile } }
    override fun onCreate() = true
    override fun getType(u: Uri) = when (u.lastPathSegment?.substringAfterLast('.')) { "png" -> "image/png"; "gif" -> "image/gif"; "webp" -> "image/webp"; "mp4" -> "video/mp4"; "glb" -> "model/gltf-binary"; "zip" -> "application/zip"; else -> "application/octet-stream" }
    override fun openFile(u: Uri, mode: String): ParcelFileDescriptor = ParcelFileDescriptor.open(file(u) ?: throw java.io.FileNotFoundException(), ParcelFileDescriptor.MODE_READ_ONLY)
    override fun query(u: Uri, p: Array<String>?, s: String?, a: Array<String>?, o: String?): Cursor {
        val f = file(u); val names = p ?: arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE)
        return MatrixCursor(names).apply { if (f != null) addRow(names.map { when (it) { OpenableColumns.DISPLAY_NAME -> f.name; OpenableColumns.SIZE -> f.length(); else -> null } }) }
    }
    override fun insert(u: Uri, v: ContentValues?) = null
    override fun update(u: Uri, v: ContentValues?, s: String?, a: Array<String>?) = 0
    override fun delete(u: Uri, s: String?, a: Array<String>?) = 0
}

/** Licences of everything the app is built from. */
class NoticesActivity : Activity() {
    override fun onCreate(b: Bundle?) {
        super.onCreate(b); window.setDecorFitsSystemWindows(false); val d = resources.displayMetrics.density; val side = (20 * d).toInt()
        val t = TextView(this).apply { textSize = 11f; setTextColor(0xFF58626F.toInt()); typeface = android.graphics.Typeface.MONOSPACE; text = runCatching { assets.open("notices.txt").readBytes().decodeToString() }.getOrDefault("") }
        setContentView(ScrollView(this).apply { setBackgroundColor(-1); clipToPadding = false; addView(t); setOnApplyWindowInsetsListener { v, i -> val s = i.getInsets(WindowInsets.Type.systemBars()); v.setPadding(side, s.top + side, side, s.bottom + side); i } })
    }
}
