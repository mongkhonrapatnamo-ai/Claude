package app.mewander.saver

import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import java.io.File

/** Puts a finished file in the gallery. From Android 10 on this needs no permission. */
object Gallery {
    private val types = mapOf(
        "mp4" to "video/mp4", "m4v" to "video/mp4", "mov" to "video/quicktime", "webm" to "video/webm", "mkv" to "video/x-matroska", "3gp" to "video/3gpp", "ts" to "video/mp2ts",
        "jpg" to "image/jpeg", "jpeg" to "image/jpeg", "jpe" to "image/jpeg", "jfif" to "image/jpeg", "png" to "image/png", "webp" to "image/webp", "gif" to "image/gif",
        "avif" to "image/avif", "heic" to "image/heic", "heif" to "image/heif", "bmp" to "image/bmp", "svg" to "image/svg+xml",
        "mp3" to "audio/mpeg", "m4a" to "audio/mp4", "opus" to "audio/ogg", "ogg" to "audio/ogg", "wav" to "audio/x-wav", "flac" to "audio/flac")

    fun type(name: String) = types[name.substringAfterLast('.').lowercase()] ?: "video/mp4"

    /** Under a name that fits what it is: a picture from a link that does not say so comes with any name. */
    fun named(f: File): File {
        val b = ByteArray(32)
        val kind = Web.kind(b, f.inputStream().use { it.read(b) }) ?: return f
        if (type(f.name) == type(".$kind")) return f
        return File(f.parentFile, (if (f.extension.length in 1..4 || f.extension == "unknown_video") f.nameWithoutExtension else f.name) + "." + kind).takeIf(f::renameTo) ?: f
    }

    /** Null when it was [stopped]. */
    fun save(c: Context, file: File, stopped: () -> Boolean): Uri? {
        val type = type(file.name)
        val new = Build.VERSION.SDK_INT >= 29
        val (table, folder) = when (type.substringBefore('/')) {
            "image" -> MediaStore.Images.Media.EXTERNAL_CONTENT_URI to Environment.DIRECTORY_PICTURES
            "audio" -> MediaStore.Audio.Media.EXTERNAL_CONTENT_URI to Environment.DIRECTORY_MUSIC
            else -> MediaStore.Video.Media.EXTERNAL_CONTENT_URI to Environment.DIRECTORY_MOVIES
        }
        val row = ContentValues().apply {
            put(MediaStore.MediaColumns.DISPLAY_NAME, file.name)
            put(MediaStore.MediaColumns.MIME_TYPE, type)
            if (new) {
                put(MediaStore.MediaColumns.RELATIVE_PATH, "$folder/Link Saver")
                put(MediaStore.MediaColumns.IS_PENDING, 1)
            } else {
                @Suppress("DEPRECATION") val dir = File(Environment.getExternalStoragePublicDirectory(folder), "Link Saver").apply { mkdirs() }
                @Suppress("DEPRECATION") put(MediaStore.MediaColumns.DATA, File(dir, file.name).path)
            }
        }
        val r = c.contentResolver
        val uri = r.insert(table, row) ?: error("the gallery did not take the file")
        var whole = false
        try {
            r.openOutputStream(uri)!!.use { out ->
                file.inputStream().use { i ->
                    val b = ByteArray(1 shl 18)
                    while (true) {
                        if (stopped()) return null
                        val n = i.read(b)
                        if (n < 0) break
                        out.write(b, 0, n)
                    }
                }
            }
            if (new) r.update(uri, ContentValues().apply { put(MediaStore.MediaColumns.IS_PENDING, 0) }, null, null)
            whole = true
            return uri
        } finally { if (!whole) r.delete(uri, null, null) }
    }
}
