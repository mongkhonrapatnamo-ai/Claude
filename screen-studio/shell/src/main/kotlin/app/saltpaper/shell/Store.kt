package app.saltpaper.shell

import android.content.Context
import org.json.JSONObject
import java.io.File
import java.io.InputStream
import java.util.zip.ZipEntry
import java.util.zip.ZipInputStream
import java.util.zip.ZipOutputStream

/** The library: one folder per project with project.json, assets/ and thumb.png. */
object Store {
    class Item(val id: String, val name: String, val kind: String, val w: Float, val h: Float, val moves: Boolean, val solid: Boolean, val changed: Long) {
        val dir get() = Store.dir(id)
        val thumb get() = File(dir, "thumb.png")
    }

    lateinit var root: File private set
    fun dir(id: String) = File(root, id)
    fun has(id: String) = id.isNotEmpty() && File(dir(id), "project.json").isFile

    fun start(c: Context) {
        root = File(c.filesDir, "library")
        if (root.isDirectory) return
        root.mkdirs()
        val list = c.assets.list("samples").orEmpty().map { it.substringBefore('/') }.distinct().sorted()
        list.forEachIndexed { i, id ->                            // the first launch brings a few designs to play with
            val d = dir(id); File(d, "assets").mkdirs()
            for (f in c.assets.list("samples/$id").orEmpty()) c.assets.open("samples/$id/$f").use { s -> File(if (f == "project.json") d else File(d, "assets"), f).outputStream().use { s.copyTo(it) } }
            for (m in listOf("shark.glb")) if (File(d, "project.json").readText().contains(m)) model(c, m, d)
            File(d, "project.json").setLastModified(System.currentTimeMillis() - (i + 1) * 1000L)
        }
    }

    fun model(c: Context, name: String, d: File) { File(d, "assets").mkdirs(); c.assets.open("models/$name").use { s -> File(d, "assets/$name").outputStream().use { s.copyTo(it) } } }

    fun all(): List<Item> = root.listFiles().orEmpty().mapNotNull { item(it) }.sortedByDescending { it.changed }

    fun item(d: File): Item? = runCatching {
        val f = File(d, "project.json"); val doc = Doc.parse(f.readText())
        Item(d.name, doc.name, doc.kind, doc.w, doc.h, doc.moves(), doc.layers.any { it.model != null }, f.lastModified())
    }.getOrNull()

    fun load(id: String): Doc = Doc.parse(File(dir(id), "project.json").readText())

    /** Written next to the old one first, so a crash can't leave half a file. */
    fun save(id: String, text: String) {
        val d = dir(id); File(d, "assets").mkdirs()
        val t = File(d, "project.tmp"); t.writeText(text); t.renameTo(File(d, "project.json"))
    }

    fun newId() = java.lang.Long.toString(System.currentTimeMillis(), 36) + (100..999).random()

    fun create(doc: Doc): String = newId().also { save(it, doc.text()) }

    fun copy(id: String): String {
        val n = newId(); dir(id).copyRecursively(dir(n)); val d = load(n); d.name += " 2"; save(n, d.text()); return n
    }

    fun delete(id: String) {
        dir(id).deleteRecursively()
        if (State.last == id) { State.last = ""; State.save() }
    }

    /** The whole project as one file, to send to somebody or to the other prototype. */
    fun pack(id: String): File {
        val d = dir(id); val name = load(id).name.replace(Regex("[^\\p{L}\\p{M}\\p{N} _-]"), "").trim().ifEmpty { "project" }
        val out = File(Shell.app.cacheDir, "out/$name.salt.zip"); out.parentFile!!.mkdirs()
        ZipOutputStream(out.outputStream().buffered()).use { z ->
            for (f in listOf(File(d, "project.json")) + File(d, "assets").listFiles().orEmpty()) { z.putNextEntry(ZipEntry(if (f.name == "project.json") f.name else "assets/${f.name}")); f.inputStream().use { it.copyTo(z) }; z.closeEntry() }
        }
        return out
    }

    /** Opens a project file. Names that point outside are refused, and so is anything unreasonably big. */
    fun unpack(s: InputStream): String {
        val id = newId(); val d = dir(id); File(d, "assets").mkdirs()
        try {
            ZipInputStream(s.buffered()).use { z ->
                var left = 300L shl 20
                while (true) {
                    val e = z.nextEntry ?: break
                    val n = e.name; if (e.isDirectory) continue
                    if (n != "project.json" && !Regex("assets/[\\p{L}\\p{M}\\p{N} ._-]+").matches(n) || n.contains("..")) continue
                    File(d, n).outputStream().use { o -> val b = ByteArray(65536); while (true) { val c = z.read(b); if (c < 0) break; left -= c; require(left > 0) { "too big" }; o.write(b, 0, c) } }
                }
            }
            load(id); return id
        } catch (e: Exception) { d.deleteRecursively(); throw e }
    }

    /** A clock on a small picture always shows 17:36. */
    private val THUMB = intArrayOf(2026, 12, 29, 2, 17, 36)
    /** Small pictures for the library. Draw them away from the main thread. */
    fun thumb(id: String): File? {
        val f = File(dir(id), "thumb.png"); val src = File(dir(id), "project.json")
        if (f.lastModified() >= src.lastModified() && f.length() > 0) return f
        val doc = runCatching { load(id) }.getOrNull() ?: return null
        val k = minOf(360f / doc.w, 780f / doc.h)
        val b = Shell.engine.picture(dir(id), doc.text(), (doc.w * k).toInt().coerceAtLeast(1), (doc.h * k).toInt().coerceAtLeast(1), doc.dur / 5L, THUMB) ?: return null
        val t = File(dir(id), "thumb.tmp"); t.outputStream().use { b.compress(android.graphics.Bitmap.CompressFormat.PNG, 100, it) }; t.renameTo(f)
        f.setLastModified(maxOf(System.currentTimeMillis(), src.lastModified())); return f
    }

    fun listJson(): String = org.json.JSONArray().also { a -> all().forEach { a.put(JSONObject().put("id", it.id).put("name", it.name).put("kind", it.kind).put("w", it.w.toDouble()).put("h", it.h.toDouble()).put("moves", it.moves).put("solid", it.solid).put("changed", it.changed)) } }.toString()
}
