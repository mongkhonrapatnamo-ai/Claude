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
}
