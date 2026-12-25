using Xunit;

namespace CatPet.Engine.Tests;

/// <summary>Cats that move like cats, take turns with the laser dot, and play with each other.</summary>
public class FriendsTests
{
    const double Floor = 1032;

    static CatWorld NewWorld(int seed = 1)
    {
        var w = new CatWorld(seed, () => new DateTime(2026, 12, 25, 18, 0, 0));
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, Floor))]);
        return w;
    }

    static void Run(CatWorld w, double seconds, Action? each = null, double fps = 60)
    {
        for (int i = 0; i < seconds * fps; i++) { w.Step(1 / fps); each?.Invoke(); }
    }

    static (Cat A, Cat B) Two(CatWorld w, double xa = 600, double xb = 900) =>
        (w.AddCat(new CatProfile { Play = .8, Cuddle = .5 }, xa), w.AddCat(new CatProfile { Play = .8, Cuddle = .5 }, xb));

    static void Fresh(CatWorld w) { foreach (var c in w.Cats) { c.Needs.Energy = 85; c.Needs.Food = 90; } }

    // ------------------------------------------------------------------ moving

    [Fact]
    public void A_cat_gathers_speed_and_brakes()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile(), 300);
        w.Force(c, CatState.Run); c.Data.Tx = 900; c.Data.N = 0;
        var v = new List<double>();
        double t = 0;
        while (c.State == CatState.Run && t < 10) { w.Step(1 / 60.0); t += 1 / 60.0; if (c.State == CatState.Run) v.Add(c.Moving); }
        double top = v.Max();
        Assert.InRange(top, c.K * 40, c.K * 58);
        Assert.True(v[2] < top * .4, $"it does not start at full speed: {v[2]:0} of {top:0}");
        Assert.True(v[^1] < top * .5, $"it slows down before it stops: {v[^1]:0} of {top:0}");
        Assert.InRange(c.X, 897, 903);
        for (int i = 1; i < v.Count; i++) Assert.True(Math.Abs(v[i] - v[i - 1]) <= c.K * 300 / 60 + c.K * 6, "no jerks");
    }

    [Fact]
    public void Out_of_a_run_the_other_way_it_skids_first()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile(), 600);
        w.Force(c, CatState.Run); c.Data.Tx = 1400; c.Data.N = 0;
        Run(w, 1.5);
        double at = c.X;
        c.Data.Tx = 300;
        bool skids = false; double farthest = at;
        Run(w, 1, () => { skids |= c.Skid > 0 && c.Facing == 1; farthest = Math.Max(farthest, c.X); });
        Assert.True(skids);
        Assert.InRange(farthest, at + 8, at + 90);
        Assert.Equal(-1, c.Facing);
    }

    [Fact]
    public void Leaps_are_those_of_a_cat()
    {
        // Windows at all heights, toys, the dot all over the screen: whatever they are after, nobody flies.
        for (int seed = 1; seed <= 3; seed++)
        {
            var w = NewWorld(seed);
            w.SetSurfaces([new Surface("a", SurfaceKind.Window, 150, 800, 760), new Surface("b", SurfaceKind.Window, 700, 1500, 520), new Surface("c", SurfaceKind.Window, 1200, 1850, 260)]);
            w.AddDecor(DecorKind.CatTree, 1650);
            var (a, b) = Two(w);
            var from = new Dictionary<Cat, (double X, double Y)>();
            var was = new Dictionary<Cat, bool> { [a] = false, [b] = false };
            var rnd = new Random(seed);
            double x = 900, y = 900; int leaps = 0;
            for (int i = 0; i < 6 * 60 * 60; i++)
            {
                if (i % 5400 == 0) w.ToggleLaser();
                if (i % 7000 == 3000) w.AddToy(ToyKind.Mouse);
                if (i % 90 == 0) (x, y) = (rnd.Next(1920), rnd.Next(80, 1030));
                Fresh(w);
                w.SetCursor(x, y);
                w.Step(1 / 60.0);
                foreach (var c in w.Cats)
                {
                    if (c.IsAirborne && !was[c]) { leaps++; from[c] = (c.X, c.Y); }
                    if (c.IsAirborne)
                    {
                        Assert.True(from[c].Y - c.Y <= c.K * 130, $"seed {seed}: {c.State} rises {from[c].Y - c.Y:0}");
                        Assert.True(Math.Abs(c.Vx) <= c.K * 130, $"seed {seed}: {c.State} flies at {c.Vx:0} from {from[c]} to {c.X:0},{c.Y:0}");
                    }
                    else Assert.True(c.Moving <= c.K * 65, $"runs at {c.Moving:0}");
                    was[c] = c.IsAirborne;
                }
            }
            Assert.True(leaps > 20, $"{leaps} leaps");
        }
    }

    [Theory]
    [InlineData(20)]
    [InlineData(60)]
    public void A_leap_comes_down_where_it_should_at_any_frame_rate(double fps)
    {
        var w = NewWorld();
        w.SetSurfaces([new Surface("s", SurfaceKind.Window, 500, 900, 800)]);
        var c = w.AddCat(new CatProfile(), 480);
        Run(w, .1, null, fps);
        w.Force(c, CatState.JumpUp); c.Data.Target = "s"; c.Data.No = false;
        Run(w, 4, null, fps);
        Assert.Equal("s", c.PlatformId);
    }

    [Fact]
    public void What_is_too_high_is_reached_by_way_of_something_in_between()
    {
        var w = NewWorld();
        w.SetSurfaces([new Surface("low", SurfaceKind.Window, 300, 900, 800), new Surface("high", SurfaceKind.Window, 800, 1500, 560)]);
        var c = w.AddCat(new CatProfile(), 1200);
        Run(w, .1);
        Assert.True(Floor - 560 > w.LeapUp(c), "too high for one leap");
        var high = w.FindSpan("high")!;
        Assert.True(w.Reaches(c, high));
        var over = new List<string>();
        bool there = false;
        for (int i = 0; i < 60 * 20 && !there; i++)
        {
            if (c.IsAirborne) { c.KeepState = true; w.Step(1 / 60.0); }
            else there = w.Travel(c, high, 1100, c.K * 40, 1 / 60.0) == CatWorld.Trip.There;
            if (c.PlatformId is { } id && (over.Count == 0 || over[^1] != id)) over.Add(id);
        }
        Assert.True(there);
        Assert.Equal(["low", "high"], over);
        // Without the one in between there is no way.
        w.SetSurfaces([new Surface("high", SurfaceKind.Window, 800, 1500, 560)]);
        var other = w.AddCat(new CatProfile(), 1200);
        Assert.False(w.Reaches(other, w.FindSpan("high")!));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(60)]
    public void A_ball_comes_to_rest_and_a_cat_comes_down_to_it(double fps)
    {
        var w = NewWorld(3);
        w.SetSurfaces([new Surface("icon", SurfaceKind.Widget, 600, 662, 800)]);
        w.KeepBall = true;
        Run(w, 12, null, fps);
        var ball = Assert.Single(w.Toys);
        double y = ball.Y;
        Run(w, 2, () => { Assert.Equal(0, ball.Vy); Assert.Equal(y, ball.Y, 6); Assert.NotNull(ball.On); }, fps);
        var c = w.AddCat(new CatProfile { Play = 1 }, 630);
        w.Place(c, 630, "icon", CatState.Sit);
        Assert.Equal("icon", c.PlatformId);
        w.Force(c, CatState.Play); c.Data.Lag = 0;
        double t = 0, down = -1, end = -1; int kicks = 0; bool bat = false;
        Run(w, 40, () =>
        {
            t += 1 / fps;
            if (down < 0 && c.PlatformId is null && !c.IsAirborne) down = t;
            if (c.State != CatState.Play) { if (end < 0) end = t; return; }
            if (end >= 0) return;
            if (c.Data.Bat > 0 && !bat) kicks++;
            bat = c.Data.Bat > 0;
        }, fps);
        Assert.InRange(down, .1, 3);
        Assert.InRange(kicks, 1, 8);
        Assert.InRange(end, down, 26);
    }

    // ------------------------------------------------------------------ not in step

    [Fact]
    public void Cats_take_turns_with_the_laser_dot()
    {
        for (int seed = 1; seed <= 4; seed++)
        {
            var w = NewWorld(seed);
            var (a, b) = Two(w);
            w.ToggleLaser();
            double t = 0, both = 0, any = 0; var hunts = new Dictionary<Cat, double> { [a] = 0, [b] = 0 };
            Run(w, 90, () =>
            {
                t += 1 / 60.0;
                Fresh(w);
                w.SetCursor(960 + 700 * Math.Sin(t * .7) + 60 * Math.Sin(t * 5), 1020);
                bool ma = a.IsAirborne || a.Moving > a.K * 30, mb = b.IsAirborne || b.Moving > b.K * 30;
                if (ma || mb) any += 1 / 60.0;
                if (ma && mb) both += 1 / 60.0;
                foreach (var c in new[] { a, b }) if (c.State == CatState.Laser && (c == a ? ma : mb)) hunts[c] += 1 / 60.0;
            });
            Assert.True(any > 15, $"seed {seed}: they hunt it ({any:0} s)");
            Assert.True(both < any * .2, $"seed {seed}: both at once for {both:0.0} of {any:0.0} s");
            Assert.All(hunts.Values, v => Assert.True(v > 2, $"seed {seed}: each has a turn ({hunts[a]:0.0} / {hunts[b]:0.0})"));
        }
    }

    [Fact]
    public void The_dot_grows_boring()
    {
        var w = NewWorld(2);
        var c = w.AddCat(new CatProfile { Play = .8 }, 600);
        w.ToggleLaser();
        double t = 0, on = 0, off = 0;
        Run(w, 120, () => { t += 1 / 60.0; Fresh(w); w.SetCursor(700 + 300 * Math.Sin(t), 1020); if (c.State == CatState.Laser) on++; else off++; });
        Assert.True(on > 60 * 25 && off > 60 * 15, $"{on / 60:0} s after it, {off / 60:0} s not");
        // Left lying where it is, it is nothing to run after any more.
        Run(w, 60, () => Fresh(w));
        double after = 0;
        Run(w, 40, () => { Fresh(w); if (c.State == CatState.Laser) after++; });
        Assert.Equal(0, after);
    }

    [Fact]
    public void The_mouse_strokes_no_cat_while_the_dot_is_at_it()
    {
        var w = NewWorld(3);
        var c = w.AddCat(new CatProfile { Play = 1 }, 600);
        w.ToggleLaser();
        double t = 0;
        Run(w, 30, () => { t += 1 / 60.0; Fresh(w); w.SetCursor(c.X + 30 * Math.Sin(t * 8), c.Y - 25); Assert.NotEqual(CatState.Pet, c.State); });
    }

    [Fact]
    public void Called_together_they_do_not_set_off_at_the_same_moment()
    {
        int apart = 0;
        for (int seed = 1; seed <= 10; seed++)
        {
            var w = NewWorld(seed);
            var a = w.AddCat(new CatProfile(), 300); var b = w.AddCat(new CatProfile(), 420);
            w.Force(a, CatState.Sit); w.Force(b, CatState.Sit);
            w.SetCursor(1500, 900);
            w.Call();
            double ta = -1, tb = -1, t = 0;
            Run(w, 4, () => { t += 1 / 60.0; if (ta < 0 && a.Moving > 0) ta = t; if (tb < 0 && b.Moving > 0) tb = t; });
            Assert.True(ta >= 0 && tb >= 0);
            if (Math.Abs(ta - tb) > .1) apart++;
        }
        Assert.True(apart >= 7, $"{apart} of 10");
    }

    [Fact]
    public void No_two_cats_have_the_same_pace_and_clock()
    {
        var w = NewWorld();
        for (int i = 0; i < 5; i++) w.AddCat(new CatProfile(), 300 + i * 200);
        Assert.Equal(5, w.Cats.Select(c => Math.Round(c.Pace, 3)).Distinct().Count());
        Assert.All(w.Cats, c => Assert.InRange(c.Pace, .84, 1.14));
        Run(w, 10);
        Assert.Equal(5, w.Cats.Select(c => Math.Round(c.Tick, 2)).Distinct().Count());
    }

    [Fact]
    public void Only_one_cat_at_a_time_follows_the_pointer()
    {
        var w = NewWorld(4);
        for (int i = 0; i < 4; i++) w.AddCat(new CatProfile { Cuddle = 1, Play = .3 }, 300 + i * 300);
        double t = 0; int most = 0, any = 0;
        Run(w, 240, () =>
        {
            t += 1 / 30.0; Fresh(w);
            foreach (var c in w.Cats) c.Needs.Love = 20;
            w.SetCursor(960 + 700 * Math.Sin(t * .4), 700);
            int n = w.Cats.Count(c => c.State == CatState.Follow);
            most = Math.Max(most, n); if (n > 0) any++;
        }, 30);
        Assert.Equal(1, most);
        Assert.True(any > 100);
    }

    // ------------------------------------------------------------------ with each other

    [Fact]
    public void Two_cats_chase_each_other_in_turns_and_then_rest()
    {
        int swaps = 0, spars = 0, up = 0, over = 0;
        for (int seed = 1; seed <= 12; seed++)
        {
            var w = NewWorld(seed);
            w.SetSurfaces([new Surface("w", SurfaceKind.Window, 500, 1200, 800)]);
            var (a, b) = Two(w);
            Run(w, .5);
            Assert.True(w.PlayTogether());
            Assert.Equal(1, w.Cats.Count(c => c.State == CatState.Tag));
            Cat? hunter = null; double t = 0, end = -1; bool run = false;
            Run(w, 60, () =>
            {
                t += 1 / 60.0;
                foreach (var c in w.Cats)
                {
                    Assert.InRange(c.X, 0, 1920); Assert.InRange(c.Y, -200, Floor + .001);
                    Assert.Equal(c.State is CatState.Tag or CatState.Spar or CatState.Friend, c.With is not null && (c.With.IsChase ? c == c.With.One || c.With.Now >= Game.Act.Chase : true));
                }
                if (a.With is { IsChase: true } g)
                {
                    if (g.Now == Game.Act.Chase) { run = true; if (hunter is not null && hunter != g.One) swaps++; hunter = g.One; }
                    if (a.State == CatState.Spar && b.State == CatState.Spar) spars++;
                    if (a.PlatformId == "w" || b.PlatformId == "w") up++;
                    if (a.IsAirborne && !b.IsAirborne && Math.Abs(a.X - b.X) < 15 && a.Y < b.Y - 40) over++;
                }
                else if (run && end < 0) end = t;
            });
            Assert.True(run, $"seed {seed}: they ran");
            Assert.InRange(end, 2, 45);
        }
        Assert.True(swaps > 12, $"{swaps} swaps"); Assert.True(spars > 60, $"{spars} frames of tapping");
        Assert.True(up > 60, "up onto the window as well"); Assert.True(over > 0, "over each other");
    }

    [Fact]
    public void They_find_each_other_by_themselves()
    {
        int games = 0, visits = 0, watching = 0;
        for (int seed = 1; seed <= 4; seed++)
        {
            var w = NewWorld(seed);
            for (int i = 0; i < 3; i++) w.AddCat(new CatProfile { Play = .3 + i * .3, Cuddle = .8 - i * .3 }, 400 + i * 400);
            Game? last = null;
            Run(w, 8 * 60, () =>
            {
                Fresh(w);
                var g = w.Cats[0].With ?? w.Cats[1].With ?? w.Cats[2].With;
                if (g is not null && g != last) { if (g.IsChase) games++; else visits++; }
                last = g;
                if (w.Cats.Any(c => c.State == CatState.Watch)) watching++;
            }, 30);
        }
        Assert.InRange(games, 12, 80); Assert.InRange(visits, 4, 60); Assert.True(watching > 300, $"{watching} frames of watching");
    }

    [Fact]
    public void The_user_can_turn_it_off()
    {
        var w = NewWorld(2);
        w.Sociable = false;
        Two(w);
        Run(w, 5 * 60, () => { Fresh(w); Assert.DoesNotContain(w.Cats, c => c.With is not null); }, 30);
        // With less motion they visit each other but do not chase.
        var v = NewWorld(2);
        v.ReducedMotion = true;
        Two(v);
        bool visit = false;
        Run(v, 10 * 60, () => { Fresh(v); visit |= v.Cats[0].With is not null; Assert.DoesNotContain(v.Cats, c => c.State is CatState.Tag or CatState.Spar); }, 30);
        Assert.True(visit);
        // In the middle of a chase: over at once.
        var u = NewWorld(3);
        var (a, b) = Two(u);
        Run(u, .3); u.PlayTogether(); Run(u, 6);
        u.Sociable = false;
        Assert.Null(a.With); Assert.Null(b.With);
        Run(u, 1.5);
        Assert.DoesNotContain(u.Cats, c => c.State is CatState.Tag or CatState.Spar);
    }

    [Theory]
    [InlineData("pet")]
    [InlineData("hold")]
    [InlineData("remove")]
    [InlineData("call")]
    [InlineData("feed")]
    [InlineData("surface")]
    [InlineData("window")]
    public void A_chase_ends_cleanly_when_something_comes_between(string what)
    {
        for (int seed = 1; seed <= 6; seed++)
        {
            var w = NewWorld(seed);
            w.SetSurfaces([new Surface("w", SurfaceKind.Window, 500, 1200, 800)]);
            var (a, b) = Two(w);
            Run(w, .5); w.PlayTogether();
            Run(w, 3 + seed);
            foreach (var c in w.Cats) c.Needs.Food = 20;
            // While it is only being stalked it knows of nothing, and the other one may go on later.
            bool knows = a.With is not null;
            switch (what)
            {
                case "pet": w.Force(a, CatState.Pet); break;
                case "hold": w.Force(a, CatState.Held); break;
                case "remove": w.RemoveCat(a); break;
                case "call": w.SetCursor(200, 700); w.Call(); break;
                case "feed": w.Feed(1700); break;
                case "surface": w.SetSurfaces([]); break;
                case "window": w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1000, 700), new RectD(0, 0, 1000, 660))]); break;
            }
            w.Step(1 / 60.0);
            if (what is "pet" or "hold" or "remove") { Assert.Null(a.With); if (knows || what == "remove") Assert.Null(b.With); }
            Run(w, 50, () =>
            {
                foreach (var c in w.Cats)
                {
                    if (c.With is { } g) { Assert.Contains(g.One, w.Cats); Assert.Contains(g.Two, w.Cats); }
                    else Assert.False(c.State is CatState.Tag or CatState.Spar && !c.IsAirborne);
                }
            });
        }
    }

    [Fact]
    public void One_visits_the_other_and_they_wash_or_nap_side_by_side()
    {
        var seen = new HashSet<string>(); int beside = 0;
        for (int seed = 1; seed <= 40; seed++)
        {
            var w = NewWorld(seed);
            var a = w.AddCat(new CatProfile { Cuddle = 1, Play = .1 }, 600); var b = w.AddCat(new CatProfile { Cuddle = 1, Play = .1 }, 900);
            w.Force(b, seed % 4 == 0 ? CatState.Sleep : CatState.Loaf); w.Force(a, CatState.Sit);
            b.Dur = 30;
            w.StartVisit(a, b);
            Assert.Same(a.With, w.Cats[0].With);
            Run(w, 25, () =>
            {
                if (a.With is { } g) seen.Add(g.Now.ToString());
                if (a.State == CatState.Sleep && b.State is CatState.Sleep or CatState.Loaf && Math.Abs(a.X - b.X) < 110) beside++;
                if (a.With is { Now: > Game.Act.Visit }) Assert.InRange(Math.Abs(a.X - b.X), 40, 190);
            }, 30);
        }
        Assert.Superset(new HashSet<string> { "Visit", "Noses", "Rub", "Wash", "Nap" }, seen);
        Assert.True(beside > 100, $"{beside}");
    }

    [Fact]
    public void Cats_do_not_rest_on_top_of_each_other_on_a_small_place()
    {
        var w = NewWorld(5);
        w.Climbs = true; w.Scale = .8;
        w.SetSurfaces(Enumerable.Range(0, 24).Select(i => new Surface("i" + i, SurfaceKind.Widget, 700 + i % 6 * 100, 762 + i % 6 * 100, 560 + i / 6 * 110)));
        for (int i = 0; i < 3; i++) w.AddCat(new CatProfile { Curious = .8 }, 800 + i * 150);
        int over = 0, all = 0;
        Run(w, 10 * 60, () =>
        {
            Fresh(w);
            foreach (var a in w.Cats)
                foreach (var b in w.Cats)
                {
                    if (a.Id >= b.Id || a.IsAirborne || b.IsAirborne || a.PlatformId is null || a.PlatformId != b.PlatformId || a.With is not null || b.With is not null) continue;
                    if (a.T < 3 || b.T < 3) continue;
                    if (Math.Abs(a.X - b.X) < (a.Side + b.Side) * .45) over++;       // at either end of it there is room for two
                }
            all++;
        }, 30);
        Assert.True(over < all * .01, $"{over} of {all}");
    }

    [Fact]
    public void The_games_use_poses_every_model_has()
    {
        var w = NewWorld(1);
        var (a, b) = Two(w);
        var seen = new HashSet<string>();
        Run(w, .5); w.PlayTogether();
        Run(w, 40, () => { foreach (var c in w.Cats) if (c.With is not null) { seen.Add(w.AnimOf(c).Name); Assert.NotNull(w.PoseOf(c)); } });
        Assert.Superset(new HashSet<string> { "run", "jump", "crouch", "bat" }, seen);
        Assert.All(seen, n => Assert.Contains(n, new[] { "idle", "walk", "run", "sit", "loaf", "groom", "crouch", "jump", "bat", "lookup", "pet" }));
    }
}
