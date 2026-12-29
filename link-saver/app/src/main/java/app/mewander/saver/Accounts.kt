package app.mewander.saver

import android.content.Context
import java.io.File

/** What the engine needs to be let in: the cookies, and the name of the browser they were given to. A site may take another name for a thief. */
class Pass(val cookies: String, val browser: String?)

/**
 * A site that shows some of its posts only to those who are signed in. Signing in happens on the site's own page ([SignIn]). The app does not see the
 * password; it keeps the cookies that the site gave, on this phone, and hands them to the engine only for a link of this site that did not work without.
 */
class Account(val name: String, private val host: String, val door: String, private val proof: List<String>, /** Pictures only for those who are signed in: strangers do not ask. */ val closed: Boolean) {
    fun covers(link: String) = Links.host(link).let { it == host || it.endsWith(".$host") }

    private fun file(c: Context) = File(File(c.noBackupFilesDir, "accounts").apply { mkdirs() }, "$host.txt")
    fun signedIn(c: Context) = file(c).length() > 0
    fun pass(c: Context): Pass? = file(c).takeIf { it.length() > 0 }?.readText()?.let { Pass(it, it.lineSequence().find { l -> l.startsWith(AS) }?.removePrefix(AS)) }
    fun leave(c: Context) { file(c).delete() }

    /** [given] is what a browser would send to the site, [browser] how it names itself. Returns false as long as the site has not let the user in. */
    fun keep(c: Context, given: String?, browser: String): Boolean {
        val all = pairs(given)
        if (!proof.all { p -> all.any { it.first == p && it.second.isNotEmpty() } }) return false
        val new = File(file(c).path + ".new")
        new.writeText(jar(host, door.startsWith("https"), all, browser))
        return new.renameTo(file(c))
    }

    companion object {
        private const val AS = "# as "

        val all = listOfNotNull(
            Account("Instagram", "instagram.com", "https://www.instagram.com/accounts/login/", listOf("sessionid", "ds_user_id"), closed = true),
            // tools/pretend_server.py
            if (BuildConfig.DEBUG) Account("Pretend", "10.0.2.2", "http://10.0.2.2:8000/login", listOf("sessionid"), closed = true) else null)

        fun of(link: String) = all.find { it.covers(link) }

        fun pairs(given: String?): List<Pair<String, String>> = given.orEmpty().split(';').map { it.trim() }.filter { '=' in it }
            .map { it.substringBefore('=') to it.substringAfter('=') }

        /** The kind of file that the engine reads cookies from. 0 = good until the site says otherwise. */
        fun jar(host: String, secure: Boolean, all: List<Pair<String, String>>, browser: String): String = buildString {
            append("# Netscape HTTP Cookie File\n").append(AS).append(browser.replace('\n', ' ')).append('\n')
            val own = host.all { it.isDigit() || it == '.' }
            for ((name, value) in all) append(listOf(if (own) host else ".$host", if (own) "FALSE" else "TRUE", "/", if (secure) "TRUE" else "FALSE", "0", name, value).joinToString("\t")).append('\n')
        }
    }
}
