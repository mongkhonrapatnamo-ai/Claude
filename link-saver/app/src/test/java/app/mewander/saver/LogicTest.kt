package app.mewander.saver

import org.json.JSONObject
import org.junit.Assert.*
import org.junit.Test
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.nio.file.Files
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicInteger
import java.util.zip.ZipEntry
import java.util.zip.ZipOutputStream

class LinksTest {
    @Test fun manyInOneText() = assertEquals(
        listOf("https://youtu.be/dQw4w9WgXcQ", "https://x.com/a/status/12", "https://www.instagram.com/reel/AbC/"),
        Links.find("ดูนี่ https://youtu.be/dQw4w9WgXcQ?si=abc\nแล้วก็https://x.com/a/status/12?s=20&t=zzนะ (https://www.instagram.com/reel/AbC/?igsh=me)."))

    @Test fun stuckTogether() = assertEquals(listOf("https://a.com/1", "https://b.com/2"), Links.find("https://a.com/1https://b.com/2"))

    @Test fun sameClipOnce() {
        assertEquals(1, Links.find("https://youtu.be/dQw4w9WgXcQ https://www.youtube.com/watch?v=dQw4w9WgXcQ&feature=share https://m.youtube.com/shorts/dQw4w9WgXcQ").size)
        assertEquals(1, Links.find("https://twitter.com/a/status/12 https://x.com/a/status/12/video/1").size)
        assertEquals(2, Links.find("https://a.com/v?id=1 https://a.com/v?id=2").size)
    }

    @Test fun withoutHttp() = assertEquals(listOf("https://youtu.be/abc", "https://www.x.com/a/status/1"), Links.find("youtu.be/abc, www.x.com/a/status/1"))
    @Test fun keepsBrackets() = assertEquals(listOf("https://a.com/x_(1)"), Links.find("(https://a.com/x_(1))"))
    @Test fun morePictureSites() = assertEquals(listOf("https://www.threads.com/@a/post/1", "https://pin.it/2ab", "https://bsky.app/profile/a/post/3", "https://redd.it/4c"),
        Links.find("www.threads.com/@a/post/1 pin.it/2ab bsky.app/profile/a/post/3 redd.it/4c"))

    @Test fun namesOfSites() = assertEquals(listOf("Pinterest", "Pinterest", "Pinterest", "Threads", "Reddit", "Bluesky", "notpinterest.com", "pinterest.evil.com"), listOf("https://www.pinterest.com/pin/1/", "https://pin.it/a",
        "https://www.pinterest.co.uk/pin/1/", "https://www.threads.net/@a/post/1", "https://www.reddit.com/r/a/comments/1/", "https://bsky.app/profile/a", "https://notpinterest.com/a", "https://pinterest.evil.com/a").map(Links::site))

    /** Pasted one after the other: each on a line of its own, none twice. */
    @Test fun comeTogetherInTheBox() {
        val one = Links.added("", "ดูนี่ https://youtu.be/dQw4w9WgXcQ?si=abc")!!
        assertEquals("https://youtu.be/dQw4w9WgXcQ", one)
        val three = Links.added(one, "https://x.com/a/status/12?s=20 https://www.youtube.com/watch?v=dQw4w9WgXcQ https://a.com/1.jpg")!!
        assertEquals("https://youtu.be/dQw4w9WgXcQ\nhttps://x.com/a/status/12\nhttps://a.com/1.jpg", three)
        assertEquals(3, Links.find(three).size)
        assertEquals("สองอันนี้ $one\nhttps://a.com/2", Links.added("สองอันนี้ $one \n", "https://a.com/2"))
        for (nothingNew in listOf("", "สวัสดี", "https://twitter.com/a/status/12")) assertNull(nothingNew, Links.added(three, nothingNew))
    }

    @Test fun nothing() { assertTrue(Links.find("สวัสดี http:// a.b netflix.com/ -v --exec").isEmpty()) }
}

class PictureLinksTest {
    @Test fun knowsAPictureByItsName() {
        for (l in listOf("https://a.com/x/cat.JPG", "https://a.com/cat.png?w=200", "https://a.com/cat.webp#top", "https://a.com/i?id=4&format=jpg", "https://pbs.twimg.com/media/Ab_1-c?format=jpg&name=small",
            "https://pbs.twimg.com/media/Abc.jpg:large", "https://lh3.googleusercontent.com/abc-d=w1080-h720", "https://scontent.example.net/v/t1/1_2_n.heic?stp=dst&oh=1")) assertTrue(l, Links.picture(l))
        for (l in listOf("https://a.com/cat", "https://a.com/?q=cat.jpg", "https://a.com/jpg/", "https://a.com/cat.jpg/more", "https://a.com/v.mp4", "https://x.com/a/status/12/photo/1", "https://a.com/?reformat=jpg"))
            assertFalse(l, Links.picture(l))
    }

    @Test fun fullSizeFirst() {
        fun first(l: String) = Links.largest(l).also { assertEquals(l, it.last()) }.first()
        assertEquals("https://pbs.twimg.com/media/Ab_1-c?format=png&name=orig", first("https://pbs.twimg.com/media/Ab_1-c?format=png&name=small"))
        assertEquals("https://pbs.twimg.com/media/Abc?format=jpg&name=orig", first("https://pbs.twimg.com/media/Abc.jpg:large"))
        assertEquals("https://i.pinimg.com/originals/ab/cd/ef/abcdef.jpg", first("https://i.pinimg.com/736x/ab/cd/ef/abcdef.jpg"))
        assertEquals("https://i.redd.it/abc123.jpeg", first("https://preview.redd.it/a-cat-on-a-roof-v0-abc123.jpeg?width=640&auto=webp&s=1"))
        assertEquals("https://lh3.googleusercontent.com/abc-d=s0", first("https://lh3.googleusercontent.com/abc-d=w1080-h720-k-no"))
        assertEquals(listOf("https://a.com/cat.jpg?w=200"), Links.largest("https://a.com/cat.jpg?w=200"))
        assertEquals(1, Links.largest("https://pbs.twimg.com/profile_images/1/a.jpg").size)
        assertEquals(1, Links.largest("https://pbs.twimg.com/media/Abc?format=jpg&name=orig").size)
    }

    @Test fun postsWithBoth() {
        for (l in listOf("https://www.instagram.com/p/Abc/", "https://x.com/a/status/12", "https://www.facebook.com/a/posts/12", "https://a.tumblr.com/post/12")) assertTrue(l, Links.mixed(l))
        for (l in listOf("https://www.instagram.com/reel/Abc/", "https://x.com/a/status/12/video/1", "https://www.facebook.com/reel/12", "https://youtu.be/abc", "https://notx.com/a/status/1")) assertFalse(l, Links.mixed(l))
    }

    @Test fun facebookShareLinks() {
        val share = "https://www.facebook.com/share/p/1AbCdEf/"
        val post = "https://www.facebook.com/someone/posts/pfbid0abc"
        assertEquals(post, Links.opened(share) { "$post/?rdid=xyz&share_url=https%3A%2F%2Fwww.facebook.com%2Fshare%2Fp%2F1AbCdEf%2F".replace("pfbid0abc/", "pfbid0abc") })
        assertEquals("https://www.facebook.com/photo/?fbid=1&set=a.2", Links.opened(share) { "/photo/?fbid=1&set=a.2" })
        assertEquals("https://www.facebook.com/reel/12/", Links.opened("https://www.facebook.com/share/r/1Ab/") { "https://www.facebook.com/reel/12/?rdid=1" })
        assertEquals(post, Links.opened(share) { "https://www.facebook.com/login/?next=https%3A%2F%2Fwww.facebook.com%2Fsomeone%2Fposts%2Fpfbid0abc" })
        assertEquals(share, Links.opened(share) { null }); assertEquals(share, Links.opened(share) { "https://evil.com/a/posts/1" })
        assertFalse(Links.noPost(share))
    }
}

class WebTest {
    private fun bytes(vararg b: Int) = ByteArray(40).also { for ((i, x) in b.withIndex()) it[i] = x.toByte() }
    private val jpg = bytes(255, 216, 255, 224)

    @Test fun tellsPicturesByTheirFirstBytes() {
        fun kind(s: String) = s.toByteArray(Charsets.ISO_8859_1).let { Web.kind(it, it.size) }
        assertEquals(listOf("jpg", "png", "gif", "webp", "avif", "heic"), listOf("\u00ff\u00d8\u00ff\u00e0", "\u0089PNG\r\n", "GIF89a", "RIFF\u0001\u0002\u0003\u0004WEBPVP8 ", "\u0000\u0000\u0000\u0020ftypavif", "\u0000\u0000\u0000\u0018ftypheic").map(::kind))
        for (s in listOf("", "<!DOCTYPE html><title>JPG</title>", "RIFF1234WAVE", "\u0000\u0000\u0000\u0020ftypisom", "\u00ff\u00d8")) assertNull(kind(s))
    }

    @Test fun namesForFiles() {
        assertEquals("cat.jpg", Web.name("https://a.com/x/cat.png?w=1", "jpg"))
        assertEquals("Ab_1.png", Web.name("https://pbs.twimg.com/media/Ab_1?format=png&name=orig", "png"))
        assertEquals("แมว 1.jpg", Web.name("https://a.com/%E0%B9%81%E0%B8%A1%E0%B8%A7%201.jpeg", "jpg"))
        assertEquals("a_b_c+d.webp", Web.name("https://a.com/a%2Fb%3Ac+d", "webp"))
        assertEquals("picture.gif", Web.name("https://a.com/?id=4", "gif"))
        assertTrue(Web.name("https://a.com/" + "x".repeat(500), "jpg").length < 90)
    }

    @Test fun aPictureWithAWrongNameGetsARightOne() {
        val folder = Files.createTempDirectory("names").toFile()
        try {
            fun after(name: String, bytes: ByteArray) = Gallery.named(File(folder, name).apply { writeBytes(bytes) }).also { assertArrayEquals(bytes, it.readBytes()) }.name
            assertEquals("cat [a].jpg", after("cat [a].unknown_video", jpg)); assertEquals("cat.jpg", after("cat.mp4", jpg)); assertEquals("cat.jpeg", after("cat.jpeg", jpg))
            assertEquals("a.cat with a hat.jpg", after("a.cat with a hat", jpg)); assertEquals("clip.mp4", after("clip.mp4", "\u0000\u0000\u0000 ftypisom".toByteArray())); assertEquals("none.mp4", after("none.mp4", ByteArray(0)))
        } finally { folder.deleteRecursively() }
    }

    @Test fun mainPictureOfAPage() {
        fun main(html: String) = Web.main(html, "https://a.com/post/1")
        assertEquals("https://a.com/i/1.jpg?a=1&b=2", main("""<head><meta content='/i/1.jpg?a=1&amp;b=2' property=og:image><meta name="twitter:image" content="https://b.com/2.jpg">"""))
        assertEquals("https://b.com/2.jpg", main("""<META NAME="twitter:image" CONTENT="https://b.com/2.jpg"/>"""))
        assertEquals("https://a.com/post/3.jpg", main("""<link rel="image_src" href="3.jpg">"""))
        assertEquals("https://a.com/first.jpg", main("""<meta property="og:image" content="/first.jpg"><meta property="og:image" content="/second.jpg">"""))
        assertEquals("https://a.com/a%20b.jpg", main("""<meta property="og:image" content="/a b.jpg">"""))
        for (s in listOf("<title>x</title>", """<meta property="og:image" content="">""", """<meta property="og:image" content="data:image/png;base64,AA">""", """<p>og:image content="/x.jpg"</p>""")) assertNull(s, main(s))
    }

    @Test fun wordsWithoutTheMarksOfAPage() {
        assertEquals("a & b <c> \"d\" 'e' ก 😀 &unknown; &#0;x", Web.plain("a &amp; b &lt;c&gt; &quot;d&quot; &#39;e&#x27; &#3585; &#128512; &unknown; &#0;x").replace("\u0000", "&#0;"))
        assertEquals("แมวสามสี & ลูกบอล", PictureLines.first("<p>แมวสามสี &amp; ลูกบอล</p>\nบรรทัดสอง"))
        assertEquals("สอง", PictureLines.first("<p> </p><br/>สอง")); assertNull(PictureLines.first(" <p></p> "))
    }

    private class Page(val code: Int, val body: ByteArray, val to: String? = null)
    private class Asked(url: URL, private val page: Page) : HttpURLConnection(url) {
        override fun connect() {}
        override fun disconnect() {}
        override fun usingProxy() = false
        override fun getResponseCode() = page.code
        override fun getHeaderField(name: String?) = if (name == "Location") page.to else null
        override fun getInputStream() = page.body.inputStream()
    }

    /** A little site that is not there. */
    private fun site(test: (String, File, Web) -> Unit) {
        val pages = mapOf("/cat.png" to Page(200, jpg + ByteArray(200_000)), "/go" to Page(302, ByteArray(0), "/cat.png"), "/round" to Page(302, ByteArray(0), "/round"), "/none.jpg" to Page(404, ByteArray(0)),
            "/page.jpg" to Page(200, "<html><meta property='og:image' content='/go'>".toByteArray()))
        val folder = Files.createTempDirectory("web").toFile()
        try { test("https://a.com", folder, Web { Asked(it, pages.getValue(it.path)) }) } finally { folder.deleteRecursively() }
    }

    @Test fun loadsAPicture() = site { at, folder, web ->
        val notes = ArrayList<String>()
        val f = web.picture("$at/go", folder, { false }, notes::add)!!
        // The site calls it png, but it is a jpg.
        assertEquals("cat.jpg", f.name); assertEquals(200_040L, f.length()); assertTrue(notes.isEmpty())
        assertNull(web.picture("$at/page.jpg", folder, { false }, notes::add)); assertNull(web.picture("$at/round", folder, { false }, notes::add)); assertTrue(notes.isEmpty())
        assertNull(web.picture("$at/none.jpg", folder, { false }, notes::add)); assertTrue(notes.toString(), "404" in notes.single())
        assertNull(web.picture("$at/cat.png", folder, { true }, notes::add))
        assertEquals("$at/go", web.main("$at/page.jpg")); assertEquals("$at/cat.png", web.main("$at/go"))
        assertThrows(IOException::class.java) { web.main("$at/none.jpg") }
    }
}

class PicturesTest {
    @Test fun versionsAreNumbers() {
        assertTrue(Pictures.newer("1.32.23", "1.32.9")); assertTrue(Pictures.newer("1.33", "1.32.23")); assertTrue(Pictures.newer("2.0.0", "1.99.9"))
        for ((a, b) in listOf("1.32.23" to "1.32.23", "1.32.9" to "1.32.23", "1.32" to "1.32.0", "1.32.23-dev" to "1.32.23")) assertFalse("$a $b", Pictures.newer(a, b))
    }

    private fun zip(vararg files: Pair<String, String>) = ByteArrayOutputStream().also { o -> ZipOutputStream(o).use { z -> for ((n, t) in files) { z.putNextEntry(ZipEntry(n)); z.write(t.toByteArray()); z.closeEntry() } } }.toByteArray().inputStream()

    @Test fun unpacksOnlyWhereItShould() {
        val to = Files.createTempDirectory("wheel").toFile()
        try {
            Zip.unpack(zip("a/__init__.py" to "1", "a/b/" to "", "a/b/c.py" to "2"), File(to, "x"))
            assertEquals("2", File(to, "x/a/b/c.py").readText())
            assertThrows(IllegalStateException::class.java) { Zip.unpack(zip("../evil.py" to "1"), File(to, "y")) }
            assertThrows(IllegalStateException::class.java) { Zip.unpack(zip("../yy/evil.py" to "1"), File(to, "y")) }
            assertFalse(File(to, "evil.py").exists() || File(to, "yy").exists())
            // As yt-dlp comes: a line for the shell, then the zip file.
            val program = File(to, "program").apply { writeBytes("#!/usr/bin/env python3\n".toByteArray() + zip("__main__.py" to "3", "yt_dlp/version.py" to "4").readBytes()) }
            Zip.unpack(program, File(to, "z"))
            assertEquals(listOf("3", "4"), listOf("__main__.py", "yt_dlp/version.py").map { File(to, "z/$it").readText() })
        } finally { to.deleteRecursively() }
    }

    @Test fun signedInOnlyWhenAsked() {
        fun how(p: Pass?) = JSONObject(Pictures.settings(File("/x/y"), p, File("/x/cookies.txt")).toString()).getJSONObject("extractor")
        val stranger = how(null)
        assertFalse(stranger.has("cookies") || stranger.has("user-agent")); assertEquals("/x/y", stranger.getString("base-directory")); assertEquals("1-60", stranger.getString("file-range"))
        assertEquals("/x/cookies.txt" to "Phone", how(Pass("c", "Phone")).let { it.getString("cookies") to it.getString("user-agent") })
        assertFalse(how(Pass("c", null)).has("user-agent"))
        // The one for plain links to files takes everything, so it has to come last.
        val sites = stranger.getJSONArray("modules"); assertEquals("directlink", sites.getString(sites.length() - 1))
    }

    @Test fun countsThePictures() {
        val r = PictureLines("/w/7/pictures")
        assertNull(r.read("[gallery-dl][debug] Version 1.32.23"))
        assertEquals(Step(Stage.Pictures, "แมวสามสี & ลูกบอล"), r.read("""@T "<p>แมวสามสี &amp; ลูกบอล</p>\nบรรทัดสอง""" + "\""))
        assertEquals(3L to 0L, r.read("@N 1/3")!!.let { it.total to it.got })
        assertEquals(1L, r.read("/w/7/pictures/mastodon_1_01.png")!!.got)
        assertEquals(60L, r.read("@N 2/200")!!.total); assertEquals(0L, r.read("@N 3/0")!!.total)
        assertEquals("แมวสามสี & ลูกบอล", r.read("@T \"another\"")!!.title)
        assertEquals(listOf("/w/7/pictures/mastodon_1_01.png"), r.files); assertTrue("Version" in r.said && "@" !in r.said)
        for (odd in listOf("@T ", "@T null", "@T {\"a\":1}", "@T \"\"")) assertNull(odd, PictureLines("/w").read(odd)!!.title)
    }
}

class InstagramTest {
    private val reel = "https://www.instagram.com/reel/Ab1Cd2Ef3Gh/"
    private fun way(vararg stops: Pair<String, String?>): (String) -> String? = { at -> check(stops.any { it.first == at }) { "asked for $at" }; stops.first { it.first == at }.second }

    @Test fun oneWayToWriteAPost() {
        for (l in listOf("https://instagram.com/reel/Ab1Cd2Ef3Gh", "https://www.instagram.com/someone/reel/Ab1Cd2Ef3Gh/?hl=en", "https://m.instagram.com/reels/Ab1Cd2Ef3Gh/")) assertEquals(reel, Links.post(l))
        assertEquals("https://www.instagram.com/p/Ab_c-1/", Links.post("http://www.instagram.com/p/Ab_c-1/embed/"))
        for (l in listOf("https://www.instagram.com/share/reel/BAx1/", "https://www.instagram.com/share/AbCd", "https://www.instagram.com/someone/", "https://www.instagram.com/reels/audio/12/",
            "https://notinstagram.com/p/abc/", "https://a.com/?u=https://www.instagram.com/p/abc/")) assertNull(l, Links.post(l))
        assertEquals(1, Links.find("$reel https://www.instagram.com/p/Ab1Cd2Ef3Gh/ https://www.instagram.com/someone/reel/Ab1Cd2Ef3Gh/").size)
    }

    /** Seen on 26 December 2026: share, reel, and from there to the profile for whoever is not signed in. */
    @Test fun shareLinksLeadToThePost() {
        val share = "https://www.instagram.com/share/AbCdEfGhI"
        assertEquals(reel, Links.opened(share, way(share to "https://www.instagram.com/reel/Ab1Cd2Ef3Gh/?x=1")))
        assertEquals(reel, Links.opened(share, way(share to "/share/reel/BAx1/", "https://www.instagram.com/share/reel/BAx1/" to "/someone/reel/Ab1Cd2Ef3Gh/")))
        assertEquals(reel, Links.opened(share, way(share to "https://www.instagram.com/accounts/login/?next=https%3A%2F%2Fwww.instagram.com%2Freel%2FAb1Cd2Ef3Gh%2F&is_from_rle")))
    }

    @Test fun otherLinksDoNot() {
        val share = "https://www.instagram.com/share/AbCdEfGhI"; val someone = "https://www.instagram.com/someone/"
        assertEquals(someone, Links.opened(share, way(share to someone, someone to null)))
        assertEquals(share, Links.opened("http://" + share.drop(8), way(share to null)))
        for (away in listOf(share, "https://evil.com/reel/abc/", "/accounts/login/?next=%2Fsomeone%2F")) assertEquals(share, Links.opened(share, way(share to away)))
        for (l in listOf("https://youtu.be/abc", someone, reel)) assertEquals(l, Links.opened(l, way()))
        assertTrue(Links.noPost(someone) && Links.noPost("https://www.instagram.com/") && Links.noPost("https://www.instagram.com/reels/audio/12/"))
        // The engine may still find out where a shared link leads to.
        for (l in listOf(reel, share, "https://www.instagram.com/stories/someone/123/", "https://x.com/someone")) assertFalse(l, Links.noPost(l))
    }

    @Test fun cookiesAsTheEngineReadsThem() {
        val all = Account.pairs("""csrftoken=ab; sessionid=1%3Aa%3D%3D; rur="NHA\0541=2"; empty=; odd""")
        assertEquals(listOf("csrftoken" to "ab", "sessionid" to "1%3Aa%3D%3D", "rur" to "\"NHA\\0541=2\"", "empty" to ""), all)
        assertEquals("# Netscape HTTP Cookie File\n# as Mozilla/5.0 (x)\n.instagram.com\tTRUE\t/\tTRUE\t0\tsessionid\tx\n", Account.jar("instagram.com", true, listOf("sessionid" to "x"), "Mozilla/5.0 (x)"))
        assertEquals("# Netscape HTTP Cookie File\n# as b\n10.0.2.2\tFALSE\t/\tFALSE\t0\ta\tb\n", Account.jar("10.0.2.2", false, listOf("a" to "b"), "b"))
        assertTrue(Account.pairs(null).isEmpty())
    }

    @Test fun accountsOnlyWhereTheyBelong() {
        assertEquals("Instagram", Account.of("https://www.instagram.com/share/a")?.name)
        assertEquals("Instagram", Account.of("https://instagram.com/p/a/")?.name)
        assertNull(Account.of("https://instagram.com.evil.com/p/a/")); assertNull(Account.of("https://notinstagram.com/p/a/")); assertNull(Account.of("https://youtu.be/a"))
    }
}

class ThenTest {
    @Test fun strangersFirst() {
        assertEquals(Then.AskToSignIn, Then.after(Problem.Login, account = true, signedIn = false, known = false, round = 1))
        assertEquals(Then.AskToSignIn, Then.after(Problem.Refused, account = true, signedIn = false, known = false, round = 1))
        assertEquals(Then.TrySignedIn, Then.after(Problem.Login, account = true, signedIn = true, known = false, round = 1))
        assertEquals(Then.TrySignedIn, Then.after(Problem.Gone, account = true, signedIn = true, known = false, round = 1))
        assertEquals(Then.Stop, Then.after(Problem.Gone, account = true, signedIn = false, known = false, round = 1))
        for (p in Problem.entries) assertEquals(p.name, when (p) {
            Problem.Expired -> Then.AskAgain
            Problem.Login, Problem.Refused, Problem.Robot, Problem.Other, Problem.Gone -> Then.GiveUp
            else -> Then.Stop
        }, Then.after(p, account = true, signedIn = true, known = true, round = 2))
        for (p in listOf(Problem.Offline, Problem.Space, Problem.Drm, Problem.NoClip, Problem.NoPost, Problem.Unsupported)) assertEquals(Then.Stop, Then.after(p, account = true, signedIn = true, known = false, round = 1))
    }

    @Test fun robotsTryAgain() {
        assertEquals(listOf(Then.TryAgain, Then.TryAgain, Then.Stop), (1..3).map { Then.after(Problem.Robot, account = false, signedIn = false, known = false, round = it) })
        assertEquals(Then.Stop, Then.after(Problem.Login, account = false, signedIn = false, known = false, round = 1))
    }
}

class QueueTest {
    private fun wait(what: () -> Boolean) { val end = System.nanoTime() + 5_000_000_000; while (!what()) { check(System.nanoTime() < end) { "took too long" }; Thread.sleep(5) } }

    @Test fun threeAtATimeAndAllFinish() {
        val now = AtomicInteger(); val most = AtomicInteger()
        val q = JobQueue(3) { most.accumulateAndGet(now.incrementAndGet(), ::maxOf); Thread.sleep(30); now.decrementAndGet() }
        assertEquals(8, q.add((1..8).map { "https://a.com/$it" }))
        wait { q.jobs.value.all { it.stage == Stage.Done } }
        assertEquals(3, most.get())
    }

    @Test fun cancelWaitingRunningAndEarly() {
        val go = CountDownLatch(1); val stopped = CountDownLatch(1); val ran = AtomicInteger()
        lateinit var q: JobQueue
        q = JobQueue(1) { ran.incrementAndGet(); q.onCancel(it.id) { stopped.countDown() }; if (it.id == 1) { stopped.await(); go.await() } }
        q.add(listOf("https://a.com/1", "https://a.com/2", "https://a.com/3"))
        wait { ran.get() == 1 }
        q.cancel(2); q.cancel(1)
        assertTrue(stopped.await(2, TimeUnit.SECONDS))
        go.countDown()
        wait { q.jobs.value.all { it.over } }
        assertEquals(listOf(Stage.Cancelled, Stage.Cancelled, Stage.Done), q.jobs.value.map { it.stage })
        assertEquals(2, ran.get())
        val late = AtomicInteger(); q.onCancel(1) { late.incrementAndGet() }
        assertEquals(1, late.get())
    }

    @Test fun oneFailureLeavesTheRest() {
        val tries = AtomicInteger()
        val q = JobQueue(2) { if (it.link.endsWith("bad") && tries.incrementAndGet() == 1) throw Trouble(Problem.Login) }
        q.add(listOf("https://a.com/bad", "https://a.com/ok"))
        wait { q.jobs.value.all { it.over } }
        assertEquals(Problem.Login, q.jobs.value[0].problem); assertEquals(Stage.Done, q.jobs.value[1].stage)
        q.retry(q.jobs.value[0].id)
        wait { q.jobs.value.all { it.stage == Stage.Done } }
        // The next try need not knock as a stranger again.
        assertEquals(listOf(true, false), q.jobs.value.map { it.shut })
    }

    @Test fun pauseHoldsNewJobs() {
        val block = CountDownLatch(1)
        val q = JobQueue(3) { block.await() }
        q.pause { q.add(listOf("https://a.com/1")); Thread.sleep(50); assertEquals(Stage.Waiting, q.jobs.value[0].stage) }
        wait { q.jobs.value[0].stage == Stage.Looking }
        assertNull(q.pause { 1 })
        assertEquals(0, q.add(listOf("https://a.com/1")))
        block.countDown()
        wait { q.jobs.value[0].over }
        wait { q.pause { 1 } == 1 }
    }
}

class ReportTest {
    /** Lines of gallery-dl 1.32. */
    @Test fun tellsPictureProblemsApart() {
        fun p(vararg s: String) = Problem.ofPictures("[gallery-dl][debug] Version 1.32.23\n[urllib3.connectionpool][debug] https://a.com:443 \"GET /login HTTP/1.1\" 404 None\n" + s.joinToString("\n"))
        assertEquals(Problem.Unsupported, p("[gallery-dl][error] Unsupported URL 'https://a.com/login'"))
        assertEquals(Problem.Login, p("[instagram][error] HTTP redirect to login page (https://www.instagram.com/accounts/login/)"))
        assertEquals(Problem.Login, p("[mastodon][error] Invalid or missing access token."))
        assertEquals(Problem.Login, p("[twitter][error] AuthRequired: authenticated cookies needed to access this timeline"))
        assertEquals(Problem.Robot, p("[instagram][error] HTTP redirect to challenge page (https://www.instagram.com/challenge/)"))
        assertEquals(Problem.Gone, p("[mastodon][error] NotFoundError: Requested post could not be found"))
        assertEquals(Problem.Gone, p("[tumblr][error] HttpError: '404 Not Found' for 'https://a.tumblr.com/post/1'"))
        assertEquals(Problem.Refused, p("[pinterest][error] HttpError: '403 Forbidden' for 'https://www.pinterest.com/resource/'"))
        assertEquals(Problem.Offline, p("[flickr][warning] HTTPSConnectionPool(host='www.flickr.com', port=443): Max retries exceeded (Caused by NameResolutionError(\"Failed to resolve 'www.flickr.com'\"))"))
        assertEquals(Problem.Space, p("[download][error] Failed to download a.jpg", "[mastodon][error] OSError: [Errno 28] No space left on device"))
        assertEquals(Problem.Other, p("[x][error] KeyError: 'media'")); assertEquals(Problem.Other, p())
    }

    @Test fun theWordOfBothEngines() {
        // The picture engine does not know the site: what the other said counts.
        assertEquals(Problem.Gone, Problem.ofBoth(Problem.Gone, Problem.Unsupported, false)); assertEquals(Problem.NoClip, Problem.ofBoth(Problem.NoClip, Problem.Unsupported, false))
        // Only words in that post.
        for (p in listOf(Problem.NoClip, Problem.Unsupported)) assertEquals(Problem.NoClip, Problem.ofBoth(p, Problem.NoClip, false))
        assertEquals(Problem.Robot, Problem.ofBoth(Problem.Robot, Problem.Offline, false))
        // A post without a clip that is not for strangers.
        assertEquals(Problem.Login, Problem.ofBoth(Problem.NoClip, Problem.Login, false)); assertEquals(Problem.Refused, Problem.ofBoth(Problem.Unsupported, Problem.Refused, false))
        assertEquals(Problem.Kept, Problem.ofBoth(Problem.NoClip, Problem.Login, true)); assertEquals(Problem.Offline, Problem.ofBoth(Problem.NoClip, Problem.Offline, true))
        assertEquals(setOf(Problem.Offline, Problem.Space, Problem.Drm, Problem.NoPost, Problem.Expired), Problem.entries.filter { !it.worthALook }.toSet())
    }

    @Test fun hidesWhatThePictureEngineAsksFor() = assertEquals("[urllib3.connectionpool][debug] https://i.example.net:443 \"GET /v/1_n.jpg?... HTTP/1.1\" 200 5121",
        Report.clean("[urllib3.connectionpool][debug] https://i.example.net:443 \"GET /v/1_n.jpg?stp=dst&oh=SECRET&oe=1 HTTP/1.1\" 200 5121"))

    @Test fun hidesPrivateThings() {
        assertFalse("SECRET" in Report.clean("Cookie: sessionid=SECRET"))
        assertFalse("SECRET" in Report.clean("{'auth_token': 'SECRET'}"))
        assertEquals("GET https://r1.googlevideo.com/videoplayback?...", Report.clean("GET https://r1.googlevideo.com/videoplayback?ip=1.2.3.4&sig=SECRET"))
        assertEquals("https://www.youtube.com/watch?v=dQw4w9WgXcQ", Report.clean("https://www.youtube.com/watch?v=dQw4w9WgXcQ&t=1"))
        assertEquals("at ~/no_backup from [address]", Report.clean("at /data/user/0/app.mewander.saver/no_backup from 27.55.1.2"))
        assertTrue("--cookies" in Report.clean("ERROR: Use --cookies-from-browser or --cookies for the authentication"))
    }

    @Test fun staysShort() {
        val r = Report(10); r.begin("a", "job"); repeat(100) { r.add("a", "line $it") }
        val s = r.text("top")
        assertTrue("line 0\n" in s && "line 99" in s && "90 lines left out" in s)
    }

    @Test fun tellsProblemsApart() {
        fun p(s: String) = Problem.of("[debug] x\nWARNING: 403\nERROR: $s")
        assertEquals(Problem.Login, p("[Instagram] a: Instagram sent an empty media response. Check if this post is accessible in your browser without being logged-in. Use --cookies"))
        assertEquals(Problem.Login, p("[generic] Unable to download webpage: HTTP Error 401: Unauthorized"))
        assertEquals(Problem.Expired, Problem.of("WARNING: [Instagram] The provided Instagram account cookies are no longer valid\nERROR: [Instagram] a: The webpage request was redirected to the login page. Use --cookies"))
        assertEquals(Problem.Robot, p("[youtube] a: Sign in to confirm you’re not a bot. Use --cookies"))
        assertEquals(Problem.NoClip, p("[twitter] 1: No video could be found in this tweet"))
        assertEquals(Problem.Refused, p("unable to download video data: HTTP Error 403: Forbidden"))
        assertEquals(Problem.Unsupported, p("Unsupported URL: https://a.com"))
        assertEquals(Problem.Offline, p("Unable to download webpage: [Errno 7] No address associated with hostname"))
        assertEquals(Problem.Drm, p("[DRM] The requested site is known to use DRM protection."))
    }
}

class CameTest {
    private val a = "https://youtu.be/abc"; private val b = "https://x.com/a/status/1"
    private val wanted = listOf(a, b).map(Links::same)
    private fun job(id: Int, link: String, stage: Stage, vararg saved: String) = Job(id, link, stage, saved = saved.toList())

    @Test fun waitsForAll() {
        assertNull(Came.of(emptyList(), listOf(job(1, a, Stage.Done))))
        assertNull(Came.of(wanted, emptyList()))
        assertNull(Came.of(wanted, listOf(job(1, a, Stage.Done), job(2, b, Stage.Loading))))
    }

    /** Or the page would wait for them for ever. */
    @Test fun clearedOnesCountNoMore() = assertEquals(Came(listOf("content://media/external/video/media/4"), true),
        Came.of(wanted, listOf(job(4, b, Stage.Done, "content://media/external/video/media/4"))))

    @Test fun givesWhatCanBeSeen() = assertEquals(Came(listOf("content://media/external/video/media/1", "content://media/external/images/media/3"), true), Came.of(wanted, listOf(
        job(1, "https://www.youtube.com/watch?v=abc", Stage.Done, "content://media/external/video/media/1", "content://media/external/audio/media/2"), job(2, b, Stage.Done, "content://media/external/images/media/3"))))

    @Test fun aSecondTryCounts() {
        val first = listOf(job(1, a, Stage.Done, "content://media/external/video/media/1"), job(2, b, Stage.Failed))
        assertEquals(Came(listOf("content://media/external/video/media/1"), false), Came.of(wanted, first))
        assertNull(Came.of(wanted, first + job(3, b, Stage.Waiting)))
        assertEquals(true, Came.of(wanted, first + job(3, b, Stage.Done, "content://media/external/video/media/4"))?.all)
    }
}

class WallpaperTest {
    private fun sort(screen: Int, av1: Boolean) = Engine.wallpaper(screen, av1).let { it[it.indexOf("-S") + 1] }

    @Test fun asSharpAsTheScreen() {
        assertEquals("lang,hdr:sdr,res:2160,fps:30,vcodec:vp9", sort(2340, false))
        assertEquals("lang,hdr:sdr,res:2160,fps:30,vcodec:av01", sort(3120, true))
        assertEquals("lang,hdr:sdr,res:1440,fps:30,vcodec:vp9", sort(1600, false))
        assertEquals("lang,hdr:sdr,res:1080,fps:30,vcodec:vp9", sort(1280, false))
    }

    @Test fun aSecondTryIsForTheSame() {
        val q = JobQueue(1) { throw Trouble(Problem.Offline) }
        q.add(listOf("https://a.com/1"), wallpaper = true)
        val end = System.nanoTime() + 5_000_000_000
        while (q.jobs.value.any { !it.over }) { check(System.nanoTime() < end); Thread.sleep(5) }
        q.retry(q.jobs.value[0].id)
        assertTrue(q.jobs.value.single().wallpaper)
    }
}

class StepsTest {
    @Test fun addsPictureAndSound() {
        val s = Steps()
        val i = s.read("""@I {"title":"แมว","width":1920,"height":1080,"vcodec":"avc1.64","filesize_approx":1100}""")!!
        assertEquals("แมว", i.title); assertEquals("1080p H.264", i.detail); assertEquals(1100, i.total)
        assertEquals(500, s.read("@P a/137|500|1000|NA|50.5")!!.got)
        s.read("@P a/137|1000|1000|NA|NA")
        val last = s.read("@P a/140|100|100|NA|NA")!!
        assertEquals(1100, last.got); assertEquals(1100, last.total)
        assertEquals(Stage.Joining, s.read("[Merger] Merging formats")!!.stage)
        assertNull(s.read("[debug] hello"))
    }
}
