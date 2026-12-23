using CatPet.Engine;

namespace CatPet.Engine.Tests;

public class WorldTests
{
    static readonly DateTime Day = new(2026, 12, 19, 14, 0, 0);
    static readonly DateTime Night = new(2026, 12, 19, 23, 0, 0);

    static CatWorld NewWorld(int seed = 1, DateTime? at = null)
    {
        var t = at ?? Day;
        var w = new CatWorld(seed, () => t);
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, 1032))]);
        return w;
    }

    static void Run(CatWorld w, double seconds, double fps = 60, Action<double>? each = null)
    {
        int n = (int)(seconds * fps);
        for (int i = 0; i < n; i++)
        {
            each?.Invoke(i / fps);
            w.Step(1 / fps);
        }
    }

    [Fact]
    public void Long_simulation_stays_sane()
    {
        var w = NewWorld(7);
        var cats = new[] { new CatProfile(), CatProfile.DefaultMali(), CatProfile.Random(new Random(1)), CatProfile.Random(new Random(2)) }
            .Select(p => w.AddCat(p)).ToArray();
        var seen = new HashSet<CatState>();
        var rects = new List<Surface>
        {
            new("a", SurfaceKind.Window, 200, 700, 400),
            new("b", SurfaceKind.Window, 900, 1400, 650),
            new("dock", SurfaceKind.Dock, 700, 1200, 980),
            new("island", SurfaceKind.Island, 800, 1100, 8),
        };
        w.SetSurfaces(rects);
        Run(w, 20 * 60, 30, t =>
        {
            int sec = (int)t;
            if (t - sec < 1e-9)
            {
                if (sec % 97 == 0) w.Feed();
                if (sec % 131 == 0) w.ToggleYarn();
                if (sec % 173 == 0) w.ToggleLaser();
                if (sec % 211 == 0) w.Call();
                if (sec % 45 == 0)
                {
                    // Windows move, resize, vanish and come back.
                    double dx = Math.Sin(sec) * 150;
                    rects[0] = rects[0] with { X0 = 200 + dx, X1 = 700 + dx, Y = 400 + Math.Cos(sec) * 120 };
                    var list = sec % 90 == 0 ? rects.Where(r => r.Id != "b").ToList() : rects;
                    w.SetSurfaces(list);
                }
            }
            w.SetCursor(960 + Math.Sin(t * .3) * 800, 500 + Math.Cos(t * .2) * 400);
            foreach (var c in cats)
            {
                Assert.True(double.IsFinite(c.X) && double.IsFinite(c.Y), $"{c.State} NaN");
                Assert.InRange(c.X, 0, 1920);
                Assert.InRange(c.Y, -200, 1032 + 1e-6);
                foreach (var v in new[] { c.Needs.Energy, c.Needs.Food, c.Needs.Fun, c.Needs.Love }) Assert.InRange(v, 0, 100);
                if (!c.IsAirborne && c.State != CatState.Held)
                {
                    var onY = c.PlatformId is null ? 1032 : rects.First(r => r.Id == c.PlatformId).Y;
                    Assert.Equal(onY, c.Y, 6);
                }
                seen.Add(c.State);
            }
            if ((int)(t * 30) % 10 == 0) foreach (var c in cats) c.Render();
        });
        // A long life shows most of the repertoire.
        foreach (var s in new[] { CatState.Walk, CatState.Sit, CatState.Sleep, CatState.Groom, CatState.Eat, CatState.Play, CatState.Laser, CatState.Come, CatState.JumpUp, CatState.JumpDown })
            Assert.Contains(s, seen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_a_narrow_screen_cats_can_be_kept_wholly_in_view(bool keep)
    {
        var w = new CatWorld(3, () => Day) { KeepInView = keep, Scale = .8, KeepBall = true };
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 360, 780), new RectD(0, 0, 360, 732))]);
        if (Cat3dTests.Folder is { } packs) w.Models.Add(ModelPack.LoadZip(Path.Combine(packs, "saimai-smooth.auracat")));
        var cats = new[] { w.AddCat(new CatProfile { Model = "saimai-smooth" }), w.AddCat(CatProfile.DefaultMali()) };
        double most = 0;
        Run(w, 600, 30, t =>
        {
            foreach (var c in cats)
                if ((int)(t * 30) % 10 == 0 && c.State is CatState.Walk or CatState.Sit or CatState.Idle && c.Render(1).Box is var b) most = Math.Max(most, Math.Max(-b.X0, b.X1 - 360));
        });
        // By itself a cat walks half out of the screen's side now and then.
        if (keep) Assert.True(most < 3, $"{most:0.0} units of a cat were off the screen"); else Assert.True(most > 15);
    }

    [Fact]
    public void Same_seed_same_story()
    {
        string Story(int seed)
        {
            var w = NewWorld(seed);
            w.AddCat(new CatProfile()); w.AddCat(CatProfile.DefaultMali());
            w.SetSurfaces([new Surface("a", SurfaceKind.Window, 300, 800, 500)]);
            var log = new List<string>();
            Run(w, 120, 30, t => { if ((int)(t * 30) % 30 == 0) log.Add(string.Join(",", w.Cats.Select(c => $"{c.State}:{c.X:0.0}:{c.Y:0.0}"))); });
            return string.Join("|", log);
        }
        Assert.Equal(Story(11), Story(11));
        Assert.NotEqual(Story(11), Story(12));
    }

    [Fact]
    public void Cat_rides_a_moving_window_and_falls_when_it_closes()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile());
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 400, 900, 500)]);
        w.Place(c, 600, "win", CatState.Sleep);
        w.Step(.1);
        Assert.Equal("win", c.PlatformId);
        Assert.Equal(500, c.Y, 6);

        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 520, 1020, 450)]); // dragged right and up
        w.Step(.02);
        Assert.Equal(720, c.X, 6);
        Assert.Equal(450, c.Y, 6);

        w.SetSurfaces([]); // closed
        w.Step(.02);
        Assert.True(c.IsAirborne);
        Run(w, 2);
        Assert.False(c.IsAirborne);
        Assert.Null(c.PlatformId);
        Assert.Equal(1032, c.Y, 6);
    }

    [Fact]
    public void Resized_window_does_not_drag_the_cat_along()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile());
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 400, 900, 500)]);
        w.Place(c, 600, "win", CatState.Sleep);
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 300, 900, 500)]); // left edge pulled out
        Assert.Equal(600, c.X, 6);
    }

    [Fact]
    public void Walking_off_a_shrinking_window_makes_the_cat_fall()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile());
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 400, 900, 500)]);
        w.Place(c, 850, "win", CatState.Sleep);
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 400, 700, 500)]);
        w.Step(.02);
        Assert.True(c.IsAirborne);
        Assert.Equal(CatState.Fall, c.State);
    }

    [Fact]
    public void Tap_meows_and_drag_throws()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile(), x: 800);
        w.Force(c, CatState.Sit);
        w.Step(.05);
        var box = c.Render().Box;
        double cx = (box.X0 + box.X1) / 2, cy = (box.Y0 + box.Y1) / 2;

        Assert.True(w.Pointer(PointerAction.Down, cx, cy, time: 0));
        w.Step(.1);
        Assert.True(w.Pointer(PointerAction.Up, cx, cy, time: .1));
        Assert.Equal(CatState.Meow, c.State);
        Assert.Contains(w.DrainEvents(), e => e.Kind == CatEventKind.Meow && e.Cat == c);

        box = c.Render().Box;
        cx = (box.X0 + box.X1) / 2; cy = (box.Y0 + box.Y1) / 2;
        w.Pointer(PointerAction.Down, cx, cy, time: 1);
        w.Pointer(PointerAction.Move, cx + 20, cy - 200, time: 1.05);
        Assert.Equal(CatState.Held, c.State);
        Assert.True(c.Y < 1032 - 100);
        w.Pointer(PointerAction.Move, cx + 60, cy - 220, time: 1.10);
        w.Pointer(PointerAction.Up, cx + 60, cy - 220, time: 1.10);
        Assert.True(c.IsAirborne);
        Assert.True(c.Vx > 0);
        Run(w, 3);
        Assert.False(c.IsAirborne);
        Assert.Equal(1032, c.Y, 6);
    }

    [Fact]
    public void Stroking_pets_and_purrs_until_the_mouse_stops()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile(), x: 800);
        w.Force(c, CatState.Sit);
        w.Step(.05);
        var box = c.Render().Box;
        double cx = (box.X0 + box.X1) / 2, cy = (box.Y0 + box.Y1) / 2;
        Run(w, 1, 60, t => { w.SetCursor(cx + 14 * Math.Sin(t * 7), cy); c.Render(); });
        Assert.Equal(CatState.Pet, c.State);
        Assert.True(w.IsPurring);
        Assert.Contains(w.DrainEvents(), e => e.Kind == CatEventKind.PurrStart);
        // The hand stops but stays on the cat: that is not petting any more, and the cat goes on with its day.
        Run(w, 2.2, 60, _ => { w.SetCursor(cx, cy); c.Render(); });
        Assert.NotEqual(CatState.Pet, c.State);
        Assert.Equal(c.State == CatState.Knead, w.IsPurring);     // after petting a cat may knead, which also purrs
        Run(w, 20, 60, _ => { w.SetCursor(cx, cy); c.Render(); Assert.NotEqual(CatState.Pet, c.State); });
    }

    [Fact]
    public void A_cat_that_walks_into_a_still_mouse_walks_on()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile(), x: 700);
        double my = 1032 - c.Hang * .5;
        w.SetCursor(780, my);
        w.Force(c, CatState.Walk);
        c.Data.Tx = 900;
        // The mouse trembles a little, and its place is rounded: that is not stroking either.
        Run(w, 6, 60, t => { w.SetCursor(780 + (int)(t * 30) % 2, my); c.Render(); if (Math.Abs(c.X - 780) < 40) Assert.Equal(CatState.Walk, c.State); });
        Assert.True(c.X > 860, $"stopped at {c.X}");
    }

    [Fact]
    public void A_mouse_that_only_crosses_a_cat_does_not_stop_it()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile(), x: 700);
        w.Force(c, CatState.Walk);
        c.Data.Tx = 1000;
        c.Render();
        Run(w, 3, 60, t => { double u = t % .5 / .5; w.SetCursor(300 + 900 * u, 1032 - c.Hang * .5); c.Render(); });
        Assert.Equal(CatState.Walk, c.State);
    }

    [Fact]
    public void Feeding_brings_hungry_cats_to_the_bowl()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile(), x: 1500);
        c.Needs.Food = 10;
        w.Feed(400);
        Assert.Equal(CatState.Eat, c.State);
        Run(w, 12);
        Assert.Equal(CatState.Eat, c.State);
        Assert.InRange(Math.Abs(c.X - 400), 10, 80);
        Assert.True(c.Needs.Food > 10);
    }

    [Fact]
    public void Cat_on_a_window_jumps_down_for_food()
    {
        var w = NewWorld(3);
        var c = w.AddCat(new CatProfile());
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 800, 1200, 600)]);
        w.Place(c, 1000, "win", CatState.Sit);
        c.Needs.Food = 5;
        w.Feed(300);
        Run(w, 10);
        Assert.Null(c.PlatformId);
        Assert.Equal(CatState.Eat, c.State);
    }

    [Fact]
    public void Monitors_at_the_same_height_merge_into_one_floor()
    {
        var w = NewWorld();
        w.SetScreens([
            new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, 1032)),
            new ScreenArea(1, new RectD(1920, 0, 3840, 1080), new RectD(1920, 0, 3840, 1032)),
        ]);
        var c = w.AddCat(new CatProfile(), x: 1800);
        w.Force(c, CatState.Walk);
        // A walk target past the monitor edge is reachable without falling.
        Run(w, 1);
        Assert.Equal(1032, c.Y, 6);
        Assert.Single(w.Surfs, s => s.IsGround);
    }

    [Fact]
    public void Cat_can_hop_between_monitors_of_different_heights()
    {
        var w = NewWorld(5);
        w.SetScreens([
            new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, 1032)),
            new ScreenArea(1, new RectD(1920, 200, 3200, 1224), new RectD(1920, 200, 3200, 1184)),
        ]);
        Assert.Equal(2, w.Surfs.Count(s => s.IsGround));
        var c = w.AddCat(new CatProfile(), x: 1700);
        w.Force(c, CatState.JumpDown);
        Run(w, 6);
        Assert.Equal(1184, c.Y, 6);
        Assert.True(c.X > 1920);
        w.Force(c, CatState.JumpUp);
        Run(w, 8);
        Assert.Equal(1032, c.Y, 6);
        Assert.True(c.X < 1920);
    }

    [Fact]
    public void Night_makes_cats_sleepier()
    {
        int Sleeps(DateTime at)
        {
            int n = 0;
            for (int seed = 0; seed < 30; seed++)
            {
                var w = NewWorld(seed, at);
                var c = w.AddCat(new CatProfile());
                c.Needs.Energy = 30;
                Run(w, 60, 20, _ => { });
                if (c.State == CatState.Sleep) n++;
            }
            return n;
        }
        Assert.True(Sleeps(Night) > Sleeps(Day));
    }

    [Fact]
    public void Laser_and_yarn_toggle()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile { Play = 1 });
        w.ToggleLaser();
        w.SetCursor(300, 1000);
        w.Step(.05);
        Assert.Equal(CatState.Laser, c.State);
        Assert.True(w.Laser.Visible);
        w.ToggleLaser();
        Run(w, .5);
        Assert.NotEqual(CatState.Laser, c.State);

        w.ToggleYarn();
        Assert.NotNull(w.Yarn);
        Run(w, 3);
        Assert.Equal(1032 - w.Yarn!.R, w.Yarn.Y, 1);
        w.ToggleYarn();
        Assert.Null(w.Yarn);
    }

    [Fact]
    public void Reduced_motion_skips_effects_but_keeps_sleep_z()
    {
        var w = NewWorld();
        w.ReducedMotion = true;
        var c = w.AddCat(new CatProfile());
        w.Force(c, CatState.Pet);
        c.Render();
        Run(w, .6, 60, _ => w.SetCursor(c.X, c.Y - 20));
        Assert.DoesNotContain(w.Particles, p => p.Kind == ParticleKind.Heart);
        w.Force(c, CatState.Sleep);
        Run(w, 10);
        Assert.Contains(w.Particles, p => p.Kind == ParticleKind.Z);
    }

    [Fact]
    public void Suggested_fps_drops_when_everyone_rests()
    {
        var w = NewWorld();
        var c = w.AddCat(new CatProfile());
        w.Force(c, CatState.Walk);
        Assert.Equal(60, w.SuggestedFps);
        w.Force(c, CatState.Sleep);
        w.Step(.01);
        // Sleeping cats puff Zs now and then; without particles the rate is low.
        if (w.Particles.Count == 0) Assert.Equal(20, w.SuggestedFps);
    }
}
