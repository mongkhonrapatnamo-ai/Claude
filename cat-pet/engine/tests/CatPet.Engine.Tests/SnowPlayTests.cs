using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>What one can do with the snow: wipe it, roll balls, throw them, and build a snowman. And the ice at the edges of the screen.</summary>
public class SnowPlayTests
{
    const double Ground = 700;

    static CatWorld Snowy(int seed = 1, SnowStyle style = SnowStyle.Pixel)
    {
        var w = new CatWorld(seed, () => new DateTime(2026, 12, 24, 14, 0, 0));
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1200, 748), new RectD(0, 0, 1200, Ground))]);
        w.Snow.On = true; w.Snow.Style = style; w.Snow.Lay();
        w.Step(1 / 60.0);
        return w;
    }

    static void Run(CatWorld w, double seconds) { for (int i = 0; i < seconds * 60; i++) w.Step(1 / 60.0); }
    static SnowBank Snow(CatWorld w) => w.Snow.Banks.Single(b => b.IsGround);
    static double Area(CatWorld w) { double a = 0; for (int x = 1; x < 1200; x += 3) a += Snow(w).DepthAt(x) * 3; return a; }

    /// <summary>Moves the pointer in small steps, as a hand does; by the world's time, as tests run faster than a hand moves.</summary>
    static void Drag(CatWorld w, double x0, double y0, double x1, double y1, double speed)
    {
        double len = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
        int n = Math.Max(1, (int)(len / speed * 60));
        for (int i = 1; i <= n; i++) { w.Pointer(PointerAction.Move, x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n, true, w.Time); w.Step(1 / 60.0); }
    }

    /// <summary>Rolls a ball from x0 to x1 and leaves it in the hand.</summary>
    static Toy Roll(CatWorld w, double x0, double x1)
    {
        Assert.True(w.Pointer(PointerAction.Down, x0, Ground - 6, true, w.Time));
        Drag(w, x0, Ground - 6, x1, Ground - 6, 300);
        return w.Toys.Single(t => t.Kind == ToyKind.Snowball && t.IsHeld);
    }

    static void Let(CatWorld w, double x, double y) => w.Pointer(PointerAction.Up, x, y, true, w.Time);

    [Fact]
    public void Pushing_the_snow_rolls_a_ball_no_bigger_than_the_snow_it_took()
    {
        var w = Snowy();
        double before = Area(w);
        var s = Roll(w, 100, 420);
        double ball = Math.PI * s.R * s.R, taken = before - Area(w);
        Assert.InRange(s.R, 12, 26);
        Assert.True(ball < taken, $"{ball:0} of {taken:0}");
        Assert.True(Snow(w).DepthAt(250) < 3);
        Let(w, 420, Ground - 6);
        Run(w, 1);
        Assert.Contains(s, w.Toys);
        Assert.InRange(s.Y, Ground - s.R - 1, Ground - s.R + 1);
        // The bare strip has snow again after a while.
        Run(w, 40);
        Assert.True(Snow(w).DepthAt(250) > 10);
    }

    [Fact]
    public void A_quick_swipe_only_whirls_it_up()
    {
        var w = Snowy();
        w.Pointer(PointerAction.Down, 100, Ground - 6, true, w.Time);
        Drag(w, 100, Ground - 6, 900, Ground - 6, 2600);
        Assert.DoesNotContain(w.Toys, t => t.Kind == ToyKind.Snowball);
        Assert.Contains(w.Particles, p => p.Kind == ParticleKind.Snow);
        Assert.True(Snow(w).DepthAt(500) < 3);
    }

    [Theory]
    [InlineData(SnowStyle.Pixel)]
    [InlineData(SnowStyle.Soft)]
    public void Three_balls_make_a_snowman(SnowStyle style)
    {
        var w = Snowy(1, style);
        var a = Roll(w, 40, 520); Let(w, 520, Ground - 6); Run(w, .5);
        var b = Roll(w, 1100, 760);
        Drag(w, 760, Ground - 6, a.X, a.Y - a.R - b.R, 500); Let(w, a.X, a.Y - a.R - b.R); Run(w, .3);
        Assert.True(b.R < a.R && Math.Abs(b.X - a.X) < 1 && b.Y < a.Y - a.R);
        Assert.DoesNotContain(w.Furniture, d => d.Kind == DecorKind.Snowman);
        w.DrainEvents();
        Run(w, 30);                                             // for new snow
        w.DrainEvents();
        var c = Roll(w, 600, 700);
        Drag(w, 700, Ground - 6, b.X, b.Y - b.R - c.R, 500); Let(w, b.X, b.Y - b.R - c.R);
        w.Step(1 / 60.0);
        var man = Assert.Single(w.Furniture, d => d.Kind == DecorKind.Snowman);
        Assert.True(man.IsRolled);
        Assert.DoesNotContain(w.Toys, t => t.Kind == ToyKind.Snowball);
        Assert.Contains(w.DrainEvents(), e => e.Kind == CatEventKind.Snow && e.Pitch == 1);
        var pic = Sprites.DecorBack(man, 2);
        Assert.True(pic.Pixels.Count(p => p >> 24 > 200) > 2000);
        // It is no furniture: not saved, not counted.
        Assert.DoesNotContain(w.SaveDecor(), p => p.Id == man.Id);
        // It can be moved, set down, and knocked over with three taps.
        double x = man.X, y = man.Y - man.Height * .3;
        Assert.True(w.Pointer(PointerAction.Down, x, y, true, w.Time));
        Drag(w, x, y, 300, y - 20, 600); Let(w, 300, y - 20); Run(w, .6);
        Assert.InRange(man.X, 280, 320); Assert.Equal(Ground, man.Y, 3); Assert.Contains(man, w.Furniture);
        for (int i = 0; i < 3; i++) { w.Pointer(PointerAction.Down, man.X, man.Y - 30, true, w.Time); w.Step(1 / 60.0); Let(w, man.X, man.Y - 30); Run(w, .2); }
        Assert.DoesNotContain(man, w.Furniture);
    }

    [Fact]
    public void Dropped_from_high_up_a_snowman_breaks_and_without_snow_everything_melts()
    {
        var w = Snowy(2);
        for (int k = 0; k < 5; k++) Build(w, 200 + 200 * k);
        Assert.Equal(CatWorld.MaxSnowmen, w.Furniture.Count(d => d.IsRolled));
        var man = w.Furniture.Last(d => d.IsRolled);
        double y = man.Y - man.Height * .5;
        w.Pointer(PointerAction.Down, man.X, y, true, w.Time);
        Drag(w, man.X, y, man.X, 200, 700); Let(w, man.X, 200); Run(w, 1.5);
        Assert.DoesNotContain(man, w.Furniture);
        Roll(w, 40, 200); Let(w, 200, Ground - 6);
        w.Snow.On = false;
        Run(w, 30);
        Assert.DoesNotContain(w.Furniture, d => d.IsRolled);
        Assert.DoesNotContain(w.Toys, t => t.Kind == ToyKind.Snowball);
    }

    static void Build(CatWorld w, double x)
    {
        double top = Ground;
        for (int i = 0; i < 3; i++)
        {
            Run(w, 30);
            double from = x < 600 ? 1160 : 40, at = from + (i == 0 ? 300 : 160) * (x < 600 ? -1 : 1);
            var s = Roll(w, from, at);
            Drag(w, at, Ground - 6, at, Ground - 200, 900); Drag(w, at, Ground - 200, x, Ground - 200, 900);
            double y = i == 0 ? Ground - s.R - 30 : top - s.R;
            Drag(w, x, Ground - 200, x, y, 900); Let(w, x, y); Run(w, i == 0 ? .8 : .2);
            top = s.Y - s.R;
        }
    }

    [Fact]
    public void A_ball_thrown_hard_breaks_and_one_that_hits_a_cat_leaves_it_white()
    {
        var w = Snowy(3);
        var c = w.AddCat(new CatProfile(), x: 700);
        for (int i = 0; i < 120; i++) { w.Force(c, CatState.Sit); w.Step(1 / 60.0); }
        var s = Roll(w, 200, 420);
        Drag(w, 420, Ground - 6, 440, Ground - 120, 500);
        // A throw toward the cat.
        for (int i = 1; i <= 5; i++) { w.Force(c, CatState.Sit); w.Pointer(PointerAction.Move, 440 + i * 18, Ground - 120 - i * 2, true, w.Time); w.Step(1 / 60.0); }
        Let(w, 530, Ground - 130);
        bool hit = false;
        for (int i = 0; i < 60 && !hit; i++) { w.Step(1 / 60.0); hit = c.SnowOn > .9; }
        Assert.True(hit);
        w.Step(1 / 60.0);
        Assert.DoesNotContain(s, w.Toys);
        Assert.NotNull(c.Bubble);
        for (int i = 0; i < 30; i++) w.Step(1 / 60.0);
        Assert.True(c.SnowOn > .9);                             // it runs off with the snow on it
        for (int i = 0; i < 60; i++) w.Step(1 / 60.0);
        Assert.True(c.SnowOn < .1);                             // and shakes it off
    }

    [Fact]
    public void Cats_leave_a_ball_alone_while_the_user_builds()
    {
        var w = Snowy(4);
        var c = w.AddCat(new CatProfile { Play = 1 }, x: 600);
        var s = Roll(w, 100, 420); Let(w, 420, Ground - 6);
        for (int i = 0; i < 10 * 60; i++) { c.Needs.Fun = 5; c.Needs.Energy = 90; w.Step(1 / 60.0); }
        Assert.InRange(s.X, 380, 460);
    }

    [Fact]
    public void Long_play_keeps_everything_in_bounds()
    {
        var w = Snowy(5);
        var c = w.AddCat(new CatProfile(), x: 600); w.AddCat(new CatProfile { Play = 1 }, x: 900);
        var r = new Random(9);
        for (int i = 0; i < 160; i++)
        {
            double x = r.Next(0, 1200), y = Ground - r.Next(0, 160);
            w.Pointer(PointerAction.Down, x, y, r.Next(2) == 0, w.Time);
            double tx = r.Next(-50, 1250), ty = Ground - r.Next(-60, 500);
            Drag(w, x, y, tx, ty, r.Next(150, 3000));
            w.Pointer(r.Next(6) == 0 ? PointerAction.Cancel : PointerAction.Up, tx, ty, true, w.Time);
            Run(w, r.NextDouble() * .5);
            Assert.True(w.Furniture.Count(d => d.IsRolled) <= CatWorld.MaxSnowmen);
            Assert.All(w.Toys, t => Assert.True(double.IsFinite(t.X + t.Y) && t.X > -1 && t.X < 1201 && t.R is > 1 and < 40, $"{t.Kind} {t.X} {t.Y} {t.R}"));
        }
        Run(w, 3);
        Assert.True(w.Toys.Count(t => t.Kind == ToyKind.Snowball) <= CatWorld.MaxSnowballs + 3);
    }

    // ------------------------------------------------------------------ ice at the edges

    [Fact]
    public void Ice_creeps_in_from_the_edges_can_be_wiped_and_comes_back()
    {
        var f = new Frost();
        f.SetScreen(411, 840, 30);
        Assert.False(f.Any);
        f.On = true;
        for (int i = 0; i < 90 * 20; i++) f.Step(.05);
        int cols = f.Columns;
        bool Ice(double x, double y) => f.Pixels[(int)(y / Frost.Block) * cols + (int)(x / Frost.Block)] != 0;
        Assert.True(Ice(2, 36) && Ice(408, 36) && Ice(1, 600));
        Assert.False(Ice(205, 420)); Assert.False(Ice(205, 80));
        // Over a status bar it is thin enough to read the clock through it.
        Assert.All(Enumerable.Range(0, 7 * cols), k => Assert.True(f.Pixels[k] >> 24 < 90));
        // Most of the screen stays free.
        Assert.InRange(f.Pixels.Count(p => p != 0) / (double)f.Pixels.Length, .03, .22);
        int v = f.Version;
        Assert.True(f.Wipe(0, 36, 60, 36, 14));
        Assert.True(f.Version > v); Assert.False(Ice(2, 36));
        Assert.False(f.Wipe(200, 420, 210, 420, 10));
        for (int i = 0; i < 40 * 20; i++) f.Step(.05);
        Assert.True(Ice(2, 36));
        f.On = false;
        for (int i = 0; i < 12 * 20; i++) f.Step(.05);
        Assert.False(f.Any);
        f.Lay(); Assert.True(f.Any);
    }
}
