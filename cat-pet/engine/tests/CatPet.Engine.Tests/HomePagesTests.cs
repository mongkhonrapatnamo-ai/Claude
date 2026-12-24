using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>The pages of a phone's home screen, followed from the fingers on it.</summary>
public class HomePagesTests
{
    const double W = 411;

    static HomePages Pages() { var p = new HomePages { Count = 3 }; p.Resize(W); return p; }
    static HomePages Three(int page = 1) { var p = Pages(); p.Set(page); return p; }

    /// <summary>A finger that goes from x0 to x1 in some time, 120 times a second, and up again.</summary>
    static double Stroke(HomePages p, double t, double x0, double x1, double time, double? speed = null, double y0 = 400, double y1 = 400)
    {
        p.Press(0, x0, y0, t);
        int n = Math.Max(2, (int)(time * 120));
        for (int i = 1; i <= n; i++) p.Move(x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n, t + time * i / n);
        p.Release(x1, y1, t + time, speed ?? (x1 - x0) / time);
        return t + time;
    }

    static void Rest(HomePages p, double t) { p.Step(t + 1); Assert.True(p.AtRest); Assert.Equal(p.Page * W, p.At, 3); }

    [Fact]
    public void Pages_go_with_the_finger()
    {
        var p = Three();
        p.Press(0, 300, 400, 10);
        p.Move(296, 400, 10.01);
        Assert.Equal(W, p.At);                                              // may still be a tap
        Assert.False(p.Dragged);
        p.Move(290, 401, 10.02);
        Assert.True(p.Dragged);
        Assert.Equal(W, p.At, 3);
        for (int i = 1; i <= 100; i++) { p.Move(290 - i, 401, 10.02 + i * .01); Assert.Equal(W + i, p.At, 3); }
        for (int i = 1; i <= 220; i++) { p.Move(190 + i, 401, 11.02 + i * .01); Assert.Equal(W + 100 - i, p.At, 3); }
        Assert.Equal(1, p.Page);
        Assert.False(p.AtRest);
    }

    [Fact]
    public void A_flick_turns_one_page_and_a_slow_move_only_from_two_fifths_on()
    {
        var p = Three();
        double t = Stroke(p, 1, 300, 200, .05);
        Assert.Equal(2, p.Page);
        Rest(p, t);
        t = Stroke(p, 3, 100, 160, .05);
        Assert.Equal(1, p.Page);
        Rest(p, t);
        t = Stroke(p, 5, 300, 300 - W * .39, 1, speed: 0);
        Assert.Equal(1, p.Page);
        Assert.False(p.AtRest);
        Rest(p, t);
        t = Stroke(p, 7, 300, 300 - W * .42, 1, speed: 0);
        Assert.Equal(2, p.Page);
        Rest(p, t);
        // Far to one side, then flicked to the other: nothing is turned.
        t = Stroke(p, 9, 50, 50 + W * .5, .5, speed: -900);
        Assert.Equal(2, p.Page);
        Rest(p, t);
        // Too short for a flick.
        t = Stroke(p, 11, 100, 112, .01, speed: 1200);
        Assert.Equal(2, p.Page);
    }

    // On the Galaxy A56 one page is 395.6 dp from the next, on a screen of 411.4; on Android's own home screen it is 11 more than the screen.
    [Theory]
    [InlineData(-15.8)]
    [InlineData(10.8)]
    public void Pages_need_not_be_as_far_apart_as_the_screen_is_wide(double gap)
    {
        var p = Three(0);
        p.Gap = gap;
        Assert.Equal(W + gap, p.Pitch, 6);
        p.Press(0, 300, 400, 1); p.Move(290, 400, 1.01); p.Move(190, 400, 1.02);
        Assert.Equal(100, p.At, 6);                                         // they go with the finger all the same
        Assert.Equal(100 / (W + gap), p.Place, 6);
        p.Release(190, 400, 1.03, -2000);
        p.Step(3);
        Assert.True(p.AtRest);
        Assert.Equal((1, 1.0), (p.Page, Math.Round(p.Place, 6)));
        Assert.Equal(W + gap, p.At, 6);
        // Another width, or another gap: the page stays.
        p.Resize(700); Assert.Equal((1, 1.0), (p.Page, Math.Round(p.Place, 6)));
        p.Gap = 0; Assert.Equal(700, p.At, 6);
        Assert.True(p.AtRest);
        p.Go(2, 5); p.Step(7);
        Assert.Equal(1400, p.At, 6);
    }

    // Measured in a recording of a Galaxy A56 (30 pictures a second): how far a page was from its place, in pages, after it was let go.
    [Theory]
    [InlineData(0, .22, new[] { .17, .15, .12, .10, .07, .05, .04, .03, .02, .01 })]
    [InlineData(3700, .76, new[] { .37, .18, .07, .03, .01, .00 })]
    [InlineData(4300, .72, new[] { .34, .10, .03, .00 })]
    public void A_page_glides_as_on_the_phone(double speed, double left, double[] then)
    {
        var p = Pages();
        p.Set(1);
        if (speed == 0) { Stroke(p, 0, 100, 108 + left * W, 1, speed: 0); }
        else Stroke(p, 0, 100, 108 + (1 - left) * W, .2, speed: speed);
        double from = speed == 0 ? .999999 : .2, off = Math.Abs(p.At / W - p.Page);
        Assert.InRange(off, left - .03, left + .03);
        // The picture before the first one was up to one picture old.
        double best = double.MaxValue;
        for (double late = -.02; late <= .034; late += .002)
        {
            double worst = 0;
            for (int i = 0; i < then.Length; i++)
            {
                var q = Pages();
                q.Set(1);
                if (speed == 0) Stroke(q, 0, 100, 108 + left * W, 1, speed: 0); else Stroke(q, 0, 100, 108 + (1 - left) * W, .2, speed: speed);
                q.Step((speed == 0 ? 1 : .2) + late + (i + 1) / 30.0);
                worst = Math.Max(worst, Math.Abs(Math.Abs(q.At / W - q.Page) - then[i]));
            }
            best = Math.Min(best, worst);
        }
        Assert.True(best < .055, $"{best:0.000} of a page off, from {from}");
    }

    [Fact]
    public void A_gliding_page_is_caught_where_it_is_and_goes_on_from_there()
    {
        var p = Three(0);
        double t = Stroke(p, 1, 300, 200, .1, speed: -1500);
        Assert.Equal(1, p.Page);
        p.Step(t + .05);
        double at = p.At;
        Assert.InRange(at, W * .3, W * .9);
        p.Press(0, 250, 400, t + .05);
        Assert.True(p.Dragged);                                            // at once, without waiting
        p.Move(247, 400, t + .06);
        Assert.Equal(at + 3, p.At, 3);
        // A second flick goes on to the page after.
        for (int i = 1; i <= 5; i++) p.Move(247 - 20 * i, 400, t + .06 + i * .008);
        p.Release(147, 400, t + .1, -2500);
        Assert.Equal(2, p.Page);
        Rest(p, t + .1);
    }

    [Fact]
    public void It_knows_how_fast_the_pages_go()
    {
        var p = Three();
        p.Press(0, 300, 400, 1);
        for (int i = 1; i <= 24; i++) p.Move(300 - i * 10, 400, 1 + i / 120.0);
        Assert.InRange(p.Speed, 1150, 1210);
        // Held still.
        p.Step(1.3);
        Assert.Equal(0, p.Speed);
        for (int i = 1; i <= 24; i++) p.Move(60 + i * 10, 400, 1.3 + i / 120.0);
        Assert.InRange(p.Speed, -1210, -1150);
        p.Release(300, 400, 1.51, -1200);
        p.Step(1.55); double a = p.At;
        p.Step(1.56); double b = p.At, v = p.Speed;
        p.Step(1.57);
        Assert.Equal((p.At - a) / .02, v, v * .02);
        Assert.True(b > a);
        p.Step(3);
        Assert.Equal(0, p.Speed);
    }

    [Fact]
    public void A_caught_page_can_be_pulled_by_more_than_one_page()
    {
        // As in the recording: flicked to the third page, caught, and pulled back past the second one.
        var p = Three(1);
        double t = Stroke(p, 1, 300, 250, .05, speed: -1500);
        Assert.Equal(2, p.Page);
        p.Step(t + .02);
        double at = p.At;
        p.Press(0, 60, 400, t + .02);
        for (int i = 1; i <= 100; i++) p.Move(60 + 3 * i, 400, t + .02 + i * .01);
        Assert.Equal(at - 300, p.At, 3);
        Assert.True(p.At < W);
        p.Release(360, 400, t + 1.03, 0);
        Assert.Equal(1, p.Page);
    }

    [Fact]
    public void A_second_finger_does_not_stop_the_pages()
    {
        var p = Three();
        p.Press(3, 300, 400, 1);
        for (int i = 1; i <= 10; i++) p.Move(300 - i * 10, 400, 1 + i * .01);
        double at = p.At;
        Assert.InRange(at, W + 80, W + 100);
        // The first finger goes, the other one, somewhere else, leads now: no jump.
        p.Change(4, 120, 500);
        Assert.Equal(at, p.At);
        p.Move(110, 500, 1.2);
        Assert.Equal(at + 10, p.At, 3);
        p.Release(20, 500, 1.3, -1200);
        Assert.Equal(2, p.Page);
        Rest(p, 1.3);
    }

    [Fact]
    public void Up_and_down_is_not_for_the_pages()
    {
        var p = Three();
        double t = Stroke(p, 1, 200, 260, .2, y0: 700, y1: 300);
        Assert.Equal((1, W), (p.Page, p.At));
        // Slanted, but more to the side than up: it is.
        t = Stroke(p, 3, 300, 100, .2, y0: 500, y1: 400);
        Assert.Equal(2, p.Page);
        Rest(p, t);
        // Up first and then to the side: still the list of apps.
        p.Press(0, 300, 700, 5);
        p.Move(300, 680, 5.01); p.Move(200, 600, 5.05); p.Move(80, 600, 5.1);
        Assert.True(p.Stayed);
        Assert.Equal(0, p.Release(80, 600, 5.1, -1500));
        Assert.Equal(2, p.Page);
    }

    [Fact]
    public void There_is_nothing_beyond_the_ends()
    {
        var p = Three(0);
        p.Press(0, 50, 400, 1);
        for (int i = 1; i <= 20; i++) p.Move(50 + i * 10, 400, 1 + i * .01);
        Assert.Equal(0, p.At);
        Assert.InRange(p.Pull, -200, -180);
        // Back by the same way.
        for (int i = 1; i <= 30; i++) p.Move(250 - i * 10, 400, 1.2 + i * .01);
        Assert.InRange(p.At, 90, 110);
        Assert.Equal(0, p.Pull);
        p.Release(-50, 400, 1.5, 1200);
        Assert.Equal(0, p.Page);
        var q = Three(2);
        double t = Stroke(q, 1, 300, 100, .1);
        Assert.Equal(2, q.Page);
        q.Step(t + 1);
        Assert.Equal((2 * W, 0.0), (q.At, q.Pull));
    }

    [Fact]
    public void The_page_is_known_again_from_elsewhere_and_after_turning_the_phone()
    {
        var p = Three(2);
        p.Go(0, 1);
        Assert.Equal(0, p.Page);
        p.Step(1.1);
        Assert.InRange(p.At, 10, 2 * W - 10);
        p.Step(2);
        Assert.Equal(0, p.At);
        p.Set(1);
        p.Resize(800);
        Assert.Equal((1, 800.0), (p.Page, p.At));
        // The phone has lost a page.
        p.Set(2);
        p.Count = 2;
        Assert.Equal((1, 800.0, true), (p.Page, p.At, p.AtRest));
        p.Count = 3;
        // A touch the system takes away leaves the pages at the nearest one.
        p.Press(0, 700, 300, 3);
        for (int i = 1; i <= 10; i++) p.Move(700 - i * 50, 300, 3 + i * .01);
        p.Cancel(3.2);
        Assert.Equal(2, p.Page);
    }

    /// <summary>
    /// The home screen itself, as Android makes it: the finger's moves are handed to it once for each picture, all up to 5 ms before it, and the
    /// place at that very time is worked out from the moves around it.
    /// </summary>
    sealed class HomeScreen(double x0)
    {
        readonly List<(double T, double X)> _heard = [(0, x0)];
        int _done = 1;
        double _x = x0;
        bool _drag;
        public double At = W;

        public void Heard(double t, double x) => _heard.Add((t, x));

        /// <summary>The finger goes up: it is told of all moves at once, as they were.</summary>
        public void Up()
        {
            double x = _heard[^1].X;
            if (_drag) At = Math.Clamp(At - (x - _x), 0, 2 * W);
        }

        public void Picture(double frame)
        {
            double look = frame - .005;
            int n = _heard.FindLastIndex(h => h.T <= look) + 1;
            if (n <= _done) return;
            _done = n;
            var (t, x) = _heard[n - 1]; var before = _heard[n - 2];
            if (n < _heard.Count && _heard[n] is var next && next.T - t >= .002) x += (next.X - x) * (look - t) / (next.T - t);
            else if (n == _heard.Count && t - before.T is >= .002 and <= .02) x += (x - before.X) * Math.Min(look - t, Math.Min((t - before.T) / 2, .008)) / (t - before.T);
            if (_drag) At = Math.Clamp(At - (x - _x), 0, 2 * W); else if (Math.Abs(x - x0) > HomePages.Slop) _drag = true; else return;
            _x = x;
        }
    }

    /// <summary>How far the finger is on its way (0 to 1): it starts softly and may be faster at the end.</summary>
    static double Way(double u) => u < .15 ? u * u / .3 : u - .075;

    [Theory]
    [InlineData(240, 120)]
    [InlineData(120, 120)]
    [InlineData(125, 60)]
    [InlineData(360, 120)]
    public void In_every_picture_the_snow_is_where_the_icons_are(int moves, int pictures)
    {
        var rnd = new Random(5);
        double worst = 0, before = 0; int seen = 0;
        for (int go = 0; go < 60; go++)
        {
            double x0 = 330, far = 60 + rnd.NextDouble() * 260, time = .08 + rnd.NextDouble() * rnd.NextDouble() * 1.4, wait = rnd.NextDouble() * .12, begin = 1 + rnd.NextDouble();
            double every = 1.0 / pictures, frame = begin - rnd.NextDouble() * every - 6 * every;
            var p = Three(); var home = new HomeScreen(x0);
            var old = Three();                                             // without knowing when the home screen looks
            // What happens, in its order: moves are heard of 1.5 ms after they are made.
            var all = new List<(double At, double T, double X, bool Move)>();
            for (double t = begin + 1.0 / moves; t < begin + wait + time; t += 1.0 / moves)
                if (t > begin + wait) all.Add((t + .0015, t, x0 - far * Way((t - begin - wait) / time), true));
            for (double f = frame; f < begin + wait + time; f += every) all.Add((f + .003, f, 0, false));
            bool down = false;
            foreach (var e in all.OrderBy(e => e.At))
            {
                if (!down && e.At > begin) { p.Press(0, x0, 400, begin); old.Press(0, x0, 400, begin); down = true; }
                if (e.Move) { p.Move(e.X, 400, e.T); old.Move(e.X, 400, e.T); home.Heard(e.T, e.X); continue; }
                p.Beat(e.T, every); home.Picture(e.T);
                worst = Math.Max(worst, Math.Abs(p.In(e.T) - home.At)); before = Math.Max(before, Math.Abs(old.At - home.At));
                seen++;
            }
            // Let go: from there the pages glide.
            var (_, end, x, _) = all.Where(e => e.Move).MaxBy(e => e.T);
            home.Up();
            p.Release(x, 400, end + .001, -300, end + .003);
            worst = Math.Max(worst, Math.Abs(p.At - home.At));
        }
        Assert.True(seen > 1000);
        Assert.True(worst < 2.5, $"{worst:0.0} dp off, at most; {before:0.0} without looking when it does");
        Assert.True(before > 4 * worst, $"{worst:0.0} and {before:0.0}");
    }

    [Fact]
    public void A_phone_too_busy_to_tell_of_the_first_moves_does_not_lose_the_way()
    {
        // The finger goes to the left at 1200 dp a second; for 60 ms nothing of it is heard.
        const double every = 1 / 120.0;
        var p = Three(); var home = new HomeScreen(330);
        for (int i = 0; i < 4; i++) p.Beat(1 + i * every, every);
        double begin = 1 + 3.4 * every;
        p.Press(0, 330, 400, begin);
        for (int i = 4; i < 30; i++)
        {
            double frame = 1 + i * every;
            for (double t = frame - every; t < frame; t += every / 2) if (t > begin) home.Heard(t, 330 - (t - begin) * 1200);
            home.Picture(frame);
            if (i is > 4 and < 12) continue;
            p.Beat(frame, every);
            double last = frame - every / 2;
            if (last > begin) p.Move(330 - (last - begin) * 1200, 400, last);
            if (i >= 12) Assert.InRange(p.In(frame) - home.At, -4, 4);
        }
    }

    [Fact]
    public void Pictures_that_are_seen_earlier_or_later_have_their_own_place()
    {
        const double every = 1 / 120.0;
        var p = Three(); var home = new HomeScreen(330);
        var at = new List<double>();
        p.Press(0, 330, 400, 1);
        double At(double t) => 330 - (t - 1) * 900;
        for (int i = 1; i < 30; i++)
        {
            // Two moves for each picture; the second is heard of only after it has begun.
            double frame = 1 + i * every, early = frame - every * .6, late = frame - every * .1;
            home.Heard(early, At(early)); home.Heard(late, At(late)); home.Picture(frame);
            p.Move(At(early), 400, early);
            p.Beat(frame, every);
            at.Add(home.At);
            if (i > 12)
            {
                Assert.Equal(home.At, p.In(frame, guess: true), 1.2);
                Assert.Equal(home.At + 900 * every, p.In(frame + every), 1.5);
            }
            p.Move(At(late), 400, late);
            Assert.Equal(home.At, p.In(frame), 1e-6);
            for (int back = 1; back < 4 && i > back + 3; back++) Assert.Equal(at[^(1 + back)], p.In(frame - back * every), .01);
        }
        // Let go: the pictures drawn before that go on showing the pages with the finger.
        double end = 1 + 29.5 * every, was = p.In(1 + 29 * every);
        p.Release(At(end), 400, end, -900);
        p.Beat(1 + 30 * every, every); p.Step(1 + 30 * every);
        Assert.Equal(was, p.In(1 + 29 * every), 1e-6);
        Assert.Equal(p.At, p.In(1 + 30 * every), 1e-6);
        double next = p.In(1 + 31 * every);
        p.Beat(1 + 31 * every, every); p.Step(1 + 31 * every);
        Assert.Equal(p.At, next, 1e-6);
        // Nothing is guessed of a finger that rests.
        p.Step(3); p.Press(0, 330, 400, 3.1); p.Move(300, 400, 3.11);
        for (int i = 1; i < 12; i++) p.Beat(3.11 + i * every, every);
        double rest = p.At;
        Assert.True(p.Dragged);
        Assert.Equal(rest, p.In(3.11 + 13 * every), 1e-6);
    }
}
