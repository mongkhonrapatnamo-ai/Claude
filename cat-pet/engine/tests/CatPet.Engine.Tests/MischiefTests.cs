using CatPet.Engine;

namespace CatPet.Engine.Tests;

public class MischiefTests
{
    const double Floor = 1032;
    static readonly DateTime Day = new(2026, 12, 23, 14, 0, 0);

    static CatWorld NewWorld(int seed = 1, bool on = true)
    {
        var w = new CatWorld(seed, () => Day);
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, 1032))]);
        w.Mischief.On = on;
        w.Mischief.Often = 1;
        return w;
    }

    static Cat Kitten(CatWorld w, double x = 700)
    {
        var c = w.AddCat(new CatProfile { Play = 1, Curious = .5, Talk = .5 }, x: x);
        c.Needs.Energy = 95; c.Needs.Food = 90; c.Needs.Love = 80;
        return c;
    }

    /// <summary>What a host does every frame: reads the real mouse, steps the world, moves the mouse to where a cat kicked it.</summary>
    sealed class Host(CatWorld w, double mx, double my)
    {
        public double Scale = 1;
        public Func<double, double> Snap = Math.Round;
        public double MX = mx, MY = my;
        public int Moves, Taken;
        public double Lo = double.MaxValue, Hi = double.MinValue;
        public readonly List<CatEvent> Events = [];

        public void Frame(double dt = 1 / 60.0, double handX = 0, double handY = 0)
        {
            MX = Math.Clamp(MX + handX, 0, 1919 * Scale); MY = Math.Clamp(MY + handY, 0, 1079 * Scale);
            bool had = w.Mischief.Pointer is not null;
            w.SetCursor(MX / Scale, MY / Scale);
            if (had && w.Mischief.Pointer is null) Taken++;
            w.Step(dt);
            Events.AddRange(w.DrainEvents());
            if (w.Mischief.Pointer is not { } p) return;
            double x = Snap(p.X * Scale), y = Snap(p.Y * Scale);
            if (x != MX || y != MY) Moves++;
            MX = x; MY = y;
            Lo = Math.Min(Lo, MX / Scale); Hi = Math.Max(Hi, MX / Scale);
        }

        public void Run(double seconds, Action? each = null)
        {
            for (int i = 0; i < seconds * 60; i++) { Frame(); each?.Invoke(); }
        }

        public bool RunUntil(double seconds, Func<bool> done)
        {
            for (int i = 0; i < seconds * 60; i++) { Frame(); if (done()) return true; }
            return false;
        }
    }

    // ------------------------------------------------------------------ the mouse

    [Fact]
    public void Off_until_the_user_turns_it_on()
    {
        var plain = new CatWorld(1, () => Day);
        Assert.False(plain.Mischief.On);
        Assert.False(plain.Mischief.CloseApps);
        Assert.False(plain.KeepBall);

        var w = NewWorld(on: false);
        var c = Kitten(w);
        w.Mischief.CloseApps = true;
        w.Mischief.SetTargets([new("close:1", PrankKind.Close, new RectD(720, 960, 760, 990), "Notes"), new("min:1", PrankKind.Minimize, new RectD(620, 960, 660, 990))]);
        var h = new Host(w, 800, 1000);
        h.Run(300, () => Assert.True(c.State is not (CatState.Pointer or CatState.Press)));
        Assert.Equal(0, h.Moves);
        Assert.DoesNotContain(h.Events, e => e.Kind is CatEventKind.Prank or CatEventKind.PrankWarning);
        Assert.False(w.Mischief.TryPointer());
        Assert.False(w.Mischief.TryPress());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_mouse_lying_still_is_kicked_back_and_forth_and_then_handed_back(int seed)
    {
        var w = NewWorld(seed);
        var c = Kitten(w);
        var h = new Host(w, 900, 1005);
        Assert.True(h.RunUntil(240, () => w.Mischief.Pointer is not null), "no cat touched the mouse");
        int turns = 0; double last = 0;
        Assert.True(h.RunUntil(60, () =>
        {
            if (w.Mischief.Pointer is not null)
            {
                double vx = h.MX - last;
                if (last > 0 && Math.Abs(vx) > 1 && Math.Sign(vx) != turns) turns = Math.Sign(vx);
                last = h.MX;
                Assert.InRange(h.MX, 0, 1919);
                Assert.InRange(h.MY, 0, Floor);
                Assert.NotEqual(CatState.Pet, c.State);
                Assert.Equal(60, w.SuggestedFps);
            }
            return w.Mischief.Pointer is null;
        }), "never handed back");
        Assert.Equal(0, h.Taken);
        Assert.True(h.Moves > 40, $"moved {h.Moves} times");
        Assert.True(h.Hi - h.Lo > 80, $"only {h.Hi - h.Lo:0} wide");
        // It is at rest now and stays there for a good while.
        double x = h.MX, y = h.MY;
        h.Run(20);
        Assert.Equal((x, y), (h.MX, h.MY));
    }

    [Fact]
    public void It_goes_back_and_forth()
    {
        int both = 0;
        for (int seed = 1; seed <= 8; seed++)
        {
            var w = NewWorld(seed);
            Kitten(w);
            var h = new Host(w, 950, 1005);
            h.Run(6);
            Assert.True(w.Mischief.TryPointer());
            bool left = false, right = false; double last = h.MX;
            h.Run(40, () => { if (h.MX - last > 2) right = true; if (h.MX - last < -2) left = true; last = h.MX; });
            if (left && right) both++;
        }
        Assert.True(both >= 6, $"{both} of 8");
    }

    [Theory]
    [InlineData(6, 0)]
    [InlineData(0, -5)]
    [InlineData(-4, 3)]
    [InlineData(2, 0)]
    [InlineData(0, 1.6)]
    public void The_user_gets_the_mouse_back_at_once(double hx, double hy)
    {
        var w = NewWorld(2);
        w.FollowCursor = false;
        var c = Kitten(w);
        var h = new Host(w, 900, 1005);
        h.Run(6);
        Assert.True(w.Mischief.TryPointer());
        Assert.True(h.RunUntil(20, () => w.Mischief.Pointer is not null));
        h.Run(.3);
        int frames = 0;
        while (w.Mischief.Pointer is not null && frames < 60) { h.Frame(1 / 60.0, hx, hy); frames++; }
        // A quick move counts right away, a very slow one within a sixth of a second.
        Assert.True(frames <= (Math.Abs(hx) + Math.Abs(hy) > 3 ? 1 : 10), $"{frames} frames");
        Assert.Equal(1, h.Taken);
        // From here on the mouse goes where the hand moves it, and nothing touches it for a while.
        double x = h.MX;
        for (int i = 0; i < 30; i++) { h.Frame(1 / 60.0, 3); x += 3; Assert.Equal(x, h.MX, 6); Assert.Null(w.Mischief.Pointer); }
        int moves = h.Moves;
        h.Run(25, () => Assert.Null(w.Mischief.Pointer));
        Assert.Equal(moves, h.Moves);
        Assert.NotEqual(CatState.Pointer, c.State);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(1.25, true)]
    [InlineData(1.5, false)]
    [InlineData(2, true)]
    [InlineData(.8, true)]
    public void Whole_pixels_are_not_taken_for_a_hand(double scale, bool cut)
    {
        for (int seed = 1; seed <= 4; seed++)
        {
            var w = NewWorld(seed);
            Kitten(w);
            var h = new Host(w, Math.Round(900 * scale), Math.Round(1005 * scale)) { Scale = scale, Snap = cut ? Math.Floor : Math.Round };
            h.Run(6);
            Assert.True(w.Mischief.TryPointer());
            Assert.True(h.RunUntil(20, () => w.Mischief.Pointer is not null));
            Assert.True(h.RunUntil(60, () => w.Mischief.Pointer is null));
            Assert.Equal(0, h.Taken);
        }
    }

    [Fact]
    public void Mouse_messages_from_our_own_moves_are_fine_but_a_click_takes_it_back()
    {
        var w = NewWorld(3);
        Kitten(w);
        var h = new Host(w, 900, 1005);
        h.Run(6);
        Assert.True(w.Mischief.TryPointer());
        Assert.True(h.RunUntil(20, () => w.Mischief.Pointer is not null));
        for (int i = 0; i < 40 && w.Mischief.Pointer is not null; i++)
        {
            Assert.False(w.Pointer(PointerAction.Move, h.MX, h.MY));
            h.Frame();
        }
        Assert.NotNull(w.Mischief.Pointer);
        w.Pointer(PointerAction.Down, h.MX, h.MY);
        Assert.Null(w.Mischief.Pointer);
        w.Pointer(PointerAction.Up, h.MX, h.MY);
        h.Run(20, () => Assert.Null(w.Mischief.Pointer));
    }

    [Fact]
    public void Busy_lets_go_at_once_and_keeps_paws_off()
    {
        var w = NewWorld(3);
        var c = Kitten(w);
        var h = new Host(w, 900, 1005);
        h.Run(6);
        Assert.True(w.Mischief.TryPointer());
        Assert.True(h.RunUntil(20, () => w.Mischief.Pointer is not null));
        w.Mischief.Busy = true;
        Assert.Null(w.Mischief.Pointer);
        int moves = h.Moves;
        h.Run(200, () => Assert.Null(w.Mischief.Pointer));
        Assert.Equal(moves, h.Moves);
        Assert.False(w.Mischief.TryPointer());
        Assert.NotEqual(CatState.Pointer, c.State);
    }

    [Fact]
    public void The_laser_the_wand_and_reduced_motion_keep_the_mouse_alone()
    {
        foreach (int how in new[] { 0, 1, 2, 3 })
        {
            var w = NewWorld(how + 1);
            Kitten(w);
            var h = new Host(w, 900, 1005);
            h.Run(1);
            if (how == 0) w.ToggleLaser(); else if (how == 1) w.ToggleWand(); else if (how == 2) w.ReducedMotion = true; else w.Mischief.PlayWithPointer = false;
            h.Run(120, () => Assert.Null(w.Mischief.Pointer));
            Assert.Equal(0, h.Moves);
            Assert.False(w.Mischief.TryPointer());
        }
    }

    [Fact]
    public void A_mouse_in_use_is_left_alone()
    {
        var w = NewWorld(5);
        Kitten(w);
        var h = new Host(w, 900, 700);
        // A small move every three seconds, as while reading.
        for (int i = 0; i < 300; i++) { h.Frame(1 / 60.0, i % 2 == 0 ? 7 : -7); h.Run(3); Assert.Null(w.Mischief.Pointer); }
        Assert.Equal(0, h.Taken);
    }

    [Theory]
    [InlineData(880)]
    [InlineData(800)]
    [InlineData(740)]
    public void A_mouse_hanging_high_is_leapt_at_and_falls(double y)
    {
        int got = 0;
        for (int seed = 1; seed <= 4; seed++)
        {
            var w = NewWorld(seed);
            var c = Kitten(w);
            var h = new Host(w, 900, y);
            h.Run(6);
            Assert.True(w.Mischief.TryPointer());
            bool leapt = false;
            if (!h.RunUntil(30, () => { leapt |= c.IsAirborne && c.State == CatState.Pointer; return w.Mischief.Pointer is not null; })) continue;
            got++;
            Assert.True(leapt);
            h.Run(4);
            Assert.True(h.MY > Floor - 60, $"hangs at {h.MY}");
        }
        Assert.True(got >= 3, $"{got} of 4");
    }

    [Fact]
    public void Out_of_reach_is_out_of_reach()
    {
        var w = NewWorld(1);
        Kitten(w);
        var h = new Host(w, 900, 200);
        h.Run(6);
        Assert.False(w.Mischief.TryPointer());
        h.Run(200, () => Assert.Null(w.Mischief.Pointer));
        // Standing on a window it is easy.
        w.SetSurfaces([new Surface("w", SurfaceKind.Window, 600, 1300, 480)]);
        Assert.Contains(Enumerable.Range(1, 6), seed =>
        {
            var v = NewWorld(seed);
            v.SetSurfaces([new Surface("w", SurfaceKind.Window, 600, 1300, 480)]);
            var c = Kitten(v, 900);
            var k = new Host(v, 900, 460);
            k.Run(6);
            return v.Mischief.TryPointer() && k.RunUntil(40, () => v.Mischief.Pointer is not null);
        });
    }

    [Fact]
    public void Two_cats_play_with_it_together()
    {
        bool together = false;
        for (int seed = 1; seed <= 12 && !together; seed++)
        {
            var w = NewWorld(seed);
            var a = Kitten(w, 700); var b = Kitten(w, 1100);
            var h = new Host(w, 900, 1005);
            h.Run(6);
            if (!w.Mischief.TryPointer()) continue;
            h.Run(40, () => together |= a.State == CatState.Pointer && b.State == CatState.Pointer);
        }
        Assert.True(together);
    }

    // ------------------------------------------------------------------ buttons

    /// <summary>A window with its three buttons, 46 wide and 30 high, as Windows draws them.</summary>
    static (Surface Top, PrankTarget Min, PrankTarget Close) Window(string id, double x0, double x1, double y, string name = "Notes") => (
        new Surface(id, SurfaceKind.Window, x0, x1, y),
        new PrankTarget("min:" + id, PrankKind.Minimize, new RectD(x1 - 138, y, x1 - 92, y + 30), name),
        new PrankTarget("close:" + id, PrankKind.Close, new RectD(x1 - 46, y, x1, y + 30), name));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_cat_walks_over_a_window_and_presses_minimise(int seed)
    {
        var w = NewWorld(seed);
        var (top, min, close) = Window("a", 500, 1300, 700);
        w.SetSurfaces([top]);
        w.Mischief.SetTargets([min, close]);
        w.Mischief.PlayWithPointer = false;
        var c = Kitten(w, 800);
        var h = new Host(w, 100, 100);
        h.Run(1);
        Assert.True(w.Mischief.TryPress());
        Assert.True(h.RunUntil(40, () => h.Events.Any(e => e.Kind == CatEventKind.Prank)), $"{c.State} at {c.X:0},{c.Y:0}");
        var e = h.Events.Single(e => e.Kind == CatEventKind.Prank);
        // Never the close button: that has to be allowed by the user.
        Assert.Equal(min, e.Target);
        Assert.Equal("Notes", e.Text);
        Assert.Same(c, e.Cat);
        Assert.Equal(700, c.Y, 3);
        Assert.InRange(Math.Abs(c.X - (min.Box.X0 + min.Box.X1) / 2), 0, 70);
        Assert.Contains(h.Events, x => x.Kind == CatEventKind.PrankWarning && x.Target == min);
        // The window is gone: the cat drops to the floor, and nothing is pressed again for a while.
        w.SetSurfaces([]); w.Mischief.SetTargets([]);
        h.Run(3);
        Assert.Equal(Floor, c.Y, 3);
    }

    [Fact]
    public void Cats_get_up_to_it_by_themselves_now_and_then()
    {
        var w = NewWorld(4);
        var (top, min, _) = Window("a", 500, 1300, 700);
        w.SetSurfaces([top]);
        w.Mischief.SetTargets([min, new("play", PrankKind.Press, new RectD(300, 960, 330, 990), "Music")]);
        w.Mischief.PlayWithPointer = false;
        var c = Kitten(w, 800);
        var h = new Host(w, 100, 100);
        h.Run(1500, () => { c.Needs.Energy = Math.Max(c.Needs.Energy, 60); });
        var pranks = h.Events.Where(e => e.Kind == CatEventKind.Prank).ToList();
        Assert.InRange(pranks.Count, 3, 20);
        // Not always the same button.
        Assert.Equal(2, pranks.Select(e => e.Target!.Id).Distinct().Count());
        // Seldom means seldom.
        var q = NewWorld(4);
        q.SetSurfaces([top]); q.Mischief.SetTargets([min]); q.Mischief.PlayWithPointer = false; q.Mischief.Often = 0;
        var d = Kitten(q, 800);
        var k = new Host(q, 100, 100);
        k.Run(1500, () => { d.Needs.Energy = Math.Max(d.Needs.Energy, 60); });
        Assert.InRange(k.Events.Count(e => e.Kind == CatEventKind.Prank), 0, 3);
    }

    /// <summary>A cat about to close an app, with the countdown running.</summary>
    static (CatWorld W, Cat C, Host H) Counting(int seed = 2)
    {
        for (; ; seed++)
        {
            var w = NewWorld(seed);
            w.Mischief.CloseApps = true;
            w.Mischief.PlayWithPointer = false;
            var (top, min, close) = Window("a", 500, 1300, 700);
            w.SetSurfaces([top]);
            w.Mischief.SetTargets([min, close]);
            var c = Kitten(w, 900);
            var h = new Host(w, 100, 100);
            h.Run(1);
            Assert.True(w.Mischief.TryPress("close:a"));
            if (h.RunUntil(40, () => w.Mischief.Closing is not null)) return (w, c, h);
        }
    }

    [Fact]
    public void Before_closing_an_app_there_are_three_seconds_to_stop_it()
    {
        var (w, c, h) = Counting();
        var (cat, target, left) = w.Mischief.Closing!.Value;
        Assert.Same(c, cat);
        Assert.Equal("close:a", target.Id);
        Assert.InRange(left, 2.9, 3.0);
        double t = 0; var said = new List<string>();
        while (!h.Events.Any(e => e.Kind == CatEventKind.Prank) && t < 10)
        {
            h.Frame(); t += 1 / 60.0;
            if (c.Bubble is { } b && (said.Count == 0 || said[^1] != b.Text)) said.Add(b.Text);
        }
        Assert.InRange(t, 3.0, 4.5);
        Assert.Contains("Closing it in 3...", said); Assert.Contains("2...", said); Assert.Contains("1...", said);
        Assert.Equal(PrankKind.Close, h.Events.Single(e => e.Kind == CatEventKind.Prank).Target!.Kind);
        Assert.Null(w.Mischief.Closing);
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("stroke")]
    [InlineData("tap")]
    [InlineData("hold")]
    [InlineData("busy")]
    [InlineData("off")]
    [InlineData("gone")]
    [InlineData("notallowed")]
    public void Stopping_it_really_stops_it(string how)
    {
        var (w, c, h) = Counting();
        h.Run(1.2);
        Assert.NotNull(w.Mischief.Closing);
        c.Render();
        var box = c.Box!.Value;
        double x = box.CenterX, y = box.Y0 + box.Height * .6;
        switch (how)
        {
            case "stop": w.Mischief.Stop(); break;
            case "stroke":
                h.MX = x - 15; h.MY = y;
                for (int i = 0; i < 40; i++) h.Frame(1 / 60.0, i / 8 % 2 == 0 ? 5 : -5);
                Assert.Equal(CatState.Pet, c.State);
                break;
            case "tap": w.Pointer(PointerAction.Down, x, y); h.MX = x; h.MY = y; h.Frame(); w.Pointer(PointerAction.Up, x, y); break;
            case "hold": w.Pointer(PointerAction.Down, x, y); h.MX = x; h.MY = y; break;
            case "busy": w.Mischief.Busy = true; break;
            case "off": w.Mischief.On = false; break;
            case "gone": w.Mischief.SetTargets([]); break;
            case "notallowed": w.Mischief.CloseApps = false; break;
        }
        h.Frame();
        Assert.Null(w.Mischief.Closing);
        h.Run(8);
        Assert.DoesNotContain(h.Events, e => e.Kind == CatEventKind.Prank);
        Assert.NotEqual(CatState.Press, c.State);
    }

    [Fact]
    public void The_cat_goes_after_a_window_that_moves()
    {
        var w = NewWorld(6);
        w.Mischief.PlayWithPointer = false;
        double shift = 0;
        void Put()
        {
            var (top, min, _) = Window("a", 400 + shift, 1100 + shift, 720);
            w.SetSurfaces([top]); w.Mischief.SetTargets([min]);
        }
        Put();
        var c = Kitten(w, 700);
        var h = new Host(w, 100, 100);
        h.Run(1);
        Assert.True(w.Mischief.TryPress());
        Assert.True(h.RunUntil(40, () => h.Events.Any(e => e.Kind == CatEventKind.PrankWarning)));
        // Dragged 200 to the right just before the paw comes down.
        for (int i = 0; i < 20; i++) { shift += 10; Put(); h.Frame(); }
        Assert.True(h.RunUntil(20, () => h.Events.Any(e => e.Kind == CatEventKind.Prank)));
        var t = w.Mischief.Targets[0];
        Assert.InRange(Math.Abs(c.X - (t.Box.X0 + t.Box.X1) / 2), 0, 70);
    }

    [Fact]
    public void Buttons_above_the_floor_are_reached_or_leapt_at()
    {
        int low = 0, high = 0;
        for (int seed = 1; seed <= 4; seed++)
        {
            foreach (double y in new[] { 985.0, 850 })
            {
                var w = NewWorld(seed);
                w.Mischief.PlayWithPointer = false;
                w.Mischief.SetTargets([new("play", PrankKind.Press, new RectD(980, y, 1010, y + 30), "Music")]);
                var c = Kitten(w, 700);
                var h = new Host(w, 100, 100);
                h.Run(1);
                Assert.True(w.Mischief.TryPress());
                bool leapt = false;
                if (!h.RunUntil(30, () => { leapt |= c.IsAirborne; return h.Events.Any(e => e.Kind == CatEventKind.Prank); })) continue;
                if (y > 900) { low++; Assert.False(leapt); } else { high++; Assert.True(leapt); }
            }
        }
        Assert.True(low == 4 && high >= 3, $"{low} low, {high} high");
        // Too high for any cat.
        var far = NewWorld();
        far.Mischief.SetTargets([new("play", PrankKind.Press, new RectD(980, 100, 1010, 130), "Music")]);
        Kitten(far);
        Assert.False(far.Mischief.TryPress());
    }

    [Fact]
    public void Nonsense_targets_are_ignored()
    {
        var w = NewWorld();
        w.Mischief.SetTargets([new("", PrankKind.Press, new RectD(0, 0, 1, 1)), new("x", (PrankKind)9, new RectD(0, 0, 1, 1)), new("y", PrankKind.Press, new RectD(double.NaN, 0, 1, 1))]);
        Assert.Empty(w.Mischief.Targets);
        w.Mischief.Often = double.NaN; Assert.Equal(.5, w.Mischief.Often);
        w.Mischief.Often = 7; Assert.Equal(1, w.Mischief.Often);
        Assert.False(w.Mischief.TryPress("nothing"));
        w.Mischief.Stop();
    }

    // ------------------------------------------------------------------ the ball

    [Fact]
    public void One_ball_is_always_out()
    {
        var w = NewWorld(on: false);
        w.KeepBall = true;
        for (int i = 0; i < 60; i++) w.Step(1 / 30.0);
        var ball = Assert.Single(w.Toys);
        Assert.Equal(ToyKind.Ball, ball.Kind);
        for (int i = 0; i < 600; i++) w.Step(1 / 30.0);
        Assert.Equal(Floor - ball.R, ball.Y, 1);
        // A ball lying still does not keep the picture going at full speed.
        Assert.True(w.SuggestedFps < 60, $"{w.SuggestedFps} fps");

        // It takes up no place, and tidying up leaves it.
        for (int i = 0; i < CatWorld.MaxToys; i++) Assert.NotNull(w.AddToy(ToyKind.Ball));
        Assert.Null(w.AddToy(ToyKind.Mouse));
        w.ClearToys();
        Assert.Same(ball, Assert.Single(w.Toys));
        w.ToggleYarn(); w.ToggleYarn();
        Assert.Same(ball, Assert.Single(w.Toys));

        // Lost: a new one drops in. Turned off: put away.
        w.RemoveToy(ball);
        for (int i = 0; i < 90; i++) w.Step(1 / 30.0);
        Assert.NotSame(ball, Assert.Single(w.Toys));
        w.KeepBall = false;
        w.Step(1 / 30.0);
        Assert.Empty(w.Toys);
    }

    [Fact]
    public void Cats_play_with_the_ball_but_not_all_day()
    {
        var w = NewWorld(5, on: false);
        w.KeepBall = true;
        var c = Kitten(w);
        double play = 0, other = 0, lo = double.MaxValue, hi = double.MinValue;
        for (int i = 0; i < 1800 * 30; i++)
        {
            w.Step(1 / 30.0);
            if (c.State == CatState.Play) play++; else other++;
            if (w.Toys.Count > 0) { lo = Math.Min(lo, w.Toys[0].X); hi = Math.Max(hi, w.Toys[0].X); }
        }
        Assert.InRange(play / (play + other), .02, .5);
        Assert.True(hi - lo > 300);
    }

    [Fact]
    public void Balls_come_in_several_looks()
    {
        Assert.Equal(Sprites.BallLooks, Sprites.BallNames.Length);
        using (Lang.Use(Lang.Th)) Assert.Equal(Sprites.BallLooks, Sprites.BallNames.Distinct().Count());
        var seen = new HashSet<string>();
        for (int look = 0; look < Sprites.BallLooks; look++) seen.Add(string.Join(",", Sprites.Ball(11, 0, 1, look).Pixels));
        Assert.Equal(Sprites.BallLooks, seen.Count);

        var w = NewWorld(on: false);
        w.KeepBall = true; w.BallLook = 2;
        for (int i = 0; i < 60; i++) w.Step(1 / 30.0);
        Assert.Equal(2, w.Toys[0].Look);
        w.BallLook = 4;
        Assert.Equal(4, w.Toys[0].Look);
        Assert.Equal(4, w.AddToy(ToyKind.Ball)!.Look);
        w.BallLook = 99; Assert.Equal(Sprites.BallLooks - 1, w.BallLook);
        w.BallLook = -3; Assert.Equal(0, w.BallLook);
    }

    // ------------------------------------------------------------------ everything at once

    [Fact]
    public void A_long_mischievous_life_stays_sane()
    {
        var w = NewWorld(9);
        w.KeepBall = true;
        w.Mischief.CloseApps = true;
        w.Season = Season.Christmas;
        var cats = new[] { new CatProfile { Play = 1 }, CatProfile.DefaultMali(), CatProfile.Random(new Random(3)) }.Select(p => w.AddCat(p)).ToArray();
        foreach (var k in new[] { DecorKind.CatTree, DecorKind.Box }) w.AddDecor(k);
        var h = new Host(w, 960, 900);
        var rng = new Random(4);
        var open = new Dictionary<string, (double X0, double X1, double Y)> { ["a"] = (300, 900, 760), ["b"] = (1000, 1700, 620), ["c"] = (600, 1250, 450) };
        var back = new Dictionary<string, double>();
        var seen = new HashSet<CatState>();
        int pressed = 0;
        for (int i = 0; i < 1500 * 30; i++)
        {
            double t = i / 30.0;
            foreach (var id in back.Where(b => b.Value < t).Select(b => b.Key).ToArray()) back.Remove(id);
            var wins = open.Where(o => !back.ContainsKey(o.Key)).Select(o => Window(o.Key, o.Value.X0, o.Value.X1, o.Value.Y)).ToList();
            w.SetSurfaces([.. wins.Select(x => x.Top)]);
            w.Mischief.SetTargets(wins.SelectMany(x => new[] { x.Min, x.Close }));
            w.Mischief.Busy = i % 9000 > 8400;
            if (i % 700 == 0) h.Frame(1 / 30.0, rng.Next(-300, 300) + (h.MX > 1400 ? -300 : h.MX < 400 ? 300 : 0), rng.Next(-200, 200) + (h.MY < 300 ? 200 : 0));
            else h.Frame(1 / 30.0);
            if (i % 4000 == 0) w.Feed();
            foreach (var e in h.Events)
            {
                if (e.Kind != CatEventKind.Prank) continue;
                Assert.False(w.Mischief.Busy);
                back[e.Target!.Id[(e.Target.Id.IndexOf(':') + 1)..]] = t + 25;
                pressed++;
            }
            h.Events.Clear();
            Assert.InRange(h.MX, -1, 1921); Assert.InRange(h.MY, -1, 1081);
            foreach (var c in cats)
            {
                Assert.True(double.IsFinite(c.X) && double.IsFinite(c.Y), $"{c.State} NaN");
                Assert.InRange(c.X, 0, 1920);
                Assert.InRange(c.Y, -200, Floor + 1e-6);
                seen.Add(c.State);
            }
            if (i % 45 == 0) foreach (var c in cats) c.Render();
        }
        Assert.Contains(CatState.Pointer, seen);
        Assert.Contains(CatState.Press, seen);
        Assert.Contains(CatState.Play, seen);
        Assert.InRange(pressed, 2, 40);
        Assert.True(h.Moves > 100);
    }
}
