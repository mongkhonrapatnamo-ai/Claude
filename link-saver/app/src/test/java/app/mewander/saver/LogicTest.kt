package app.mewander.saver

import org.junit.Assert.*
import org.junit.Test
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicInteger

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
    @Test fun nothing() { assertTrue(Links.find("สวัสดี http:// a.b netflix.com/ -v --exec").isEmpty()) }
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
