using CatPet.Engine;
using Xunit;

namespace CatPet.Engine.Tests;

/// <summary>A home screen with several pages side by side, seen one at a time, and what happens when the user leaves it for an app.</summary>
public class PagesTests
{
    const double W = 411, Floor = 843;

    static void Screens(CatWorld w, double x0, double x1) => w.SetScreens([new ScreenArea(0, new RectD(x0, 0, x1, 891), new RectD(x0, 0, x1, Floor))]);

    static CatWorld Home(int seed, int pages = 4, int page = 0, int cats = 2)
    {
        var w = new CatWorld(seed) { KeepInView = true, Scale = .8, Climbs = true };
        Screens(w, 0, pages * W);
        w.View = (page * W, (page + 1) * W);
        for (int i = 0; i < cats; i++) w.AddCat(CatProfile.DefaultMali());
        return w;
    }

    static bool Sees(CatWorld w, double x) => x >= w.View!.Value.X0 && x <= w.View.Value.X1;

    [Fact]
    public void New_things_appear_on_the_page_in_view()
    {
        for (int seed = 0; seed < 12; seed++)
        {
            var w = Home(seed, page: 2);
            Assert.All(w.Cats, c => Assert.True(Sees(w, c.X)));
            Assert.True(Sees(w, w.AddToy(ToyKind.Yarn)!.X));
            w.Feed();
            Assert.True(Sees(w, w.Bowl!.X));
            Assert.True(Sees(w, w.AddDecor(DecorKind.Bed)!.X));
            w.KeepBall = true;
            w.Snow.On = true;
            for (int i = 0; i < 80; i++) w.Step(.05);
            Assert.True(w.Toys.Count == 2);
            Assert.All(w.Snow.Flakes, f => Assert.InRange(f.X, 2 * W - 13, 3 * W + 13));
            // As thick as on a screen of this size, not of all pages.
            Assert.InRange(w.Snow.Flakes.Count, 100, 160);
        }
    }

    [Fact]
    public void Cats_walk_from_page_to_page_and_come_after_the_user()
    {
        int crossed = 0, came = 0, most = 0;
        for (int seed = 0; seed < 8; seed++)
        {
            var w = Home(seed, cats: 1);
            var c = w.Cats[0];
            var on = new HashSet<int>();
            for (int i = 0; i < 20 * 300; i++) { w.Step(.05); on.Add((int)Math.Floor(c.X / W)); c.Needs.Energy = 80; }
            most = Math.Max(most, on.Count);
            if (on.Count > 1) crossed++;
            w.View = (3 * W, 4 * W);
            for (int i = 0; i < 20 * 120; i++) { w.Step(.05); c.Needs.Energy = Math.Max(60, c.Needs.Energy); if (Sees(w, c.X)) { came++; break; } }
        }
        Assert.True(crossed >= 6 && came >= 7, $"{crossed} crossed ({most} pages), {came} came");
    }

    [Fact]
    public void Furniture_stays_on_its_page_and_cats_use_what_is_near()
    {
        var w = Home(3, page: 0, cats: 1);
        var bed = w.AddDecor(DecorKind.Bed, .3 * W)!;
        var far = w.AddDecor(DecorKind.CatTree, 3.5 * W)!;
        w.View = (W, 2 * W);
        Assert.Equal(.3 * W, bed.X, 6);
        for (int i = 0; i < 20 * 400; i++)
        {
            w.Step(.05);
            if (w.Cats[0].State == CatState.GoTo) Assert.NotSame(far, w.Cats[0].Data.Dec);
        }
    }

    [Fact]
    public void A_ball_left_behind_drops_in_again_on_the_new_page()
    {
        var w = Home(5, cats: 0);
        w.KeepBall = true;
        for (int i = 0; i < 100; i++) w.Step(.05);
        var ball = w.Toys.Single();
        Assert.True(Sees(w, ball.X));
        w.View = (2 * W, 3 * W);
        for (int i = 0; i < 20 * 12; i++) w.Step(.05);
        Assert.Same(ball, w.Toys.Single());
        Assert.True(Sees(w, ball.X));
    }

    static CatWorld Full(int seed)
    {
        var w = Home(seed, cats: 3);
        w.Snow.On = true; w.Snow.Settled = true;
        w.KeepBall = true;
        w.AddDecor(DecorKind.Bed, .3 * W, "bed"); w.AddDecor(DecorKind.XmasTree, .75 * W, "tree"); w.AddDecor(DecorKind.Box, 2.5 * W, "box");
        w.AddToy(ToyKind.Yarn);
        w.Feed(.2 * W);
        for (int i = 0; i < 400; i++) w.Step(.05);
        return w;
    }

    [Fact]
    public void Leaving_the_home_screen_clears_the_floor_and_coming_back_brings_everything_back()
    {
        var w = Full(4);
        // One cat sleeps in the box two pages away.
        var sleeper = w.Cats[1];
        var box = w.Furniture.Single(d => d.Id == "box");
        w.Place(sleeper, 2.5 * W, null, CatState.Sit);
        sleeper.InBox = box; box.Occupant = sleeper;
        w.Force(sleeper, CatState.Sleep);
        sleeper.Dur = 999;
        w.Place(w.Cats[0], 150); w.Place(w.Cats[2], 250);
        w.Step(.05);
        w.Snow.Brush(100, Floor - 5, 200, Floor - 5);
        double trail = w.Snow.Banks.Single().DepthAt(150), there = w.Snow.Banks.Single().DepthAt(3 * W);
        var before = w.Furniture.Select(d => (d.Id, d.X)).ToList();
        var toys = w.Toys.ToList();

        w.PackAway(new Staying());
        Screens(w, 0, W);
        Assert.True(w.IsPacked);
        Assert.Empty(w.Furniture); Assert.Empty(w.Toys); Assert.Null(w.Bowl); Assert.Empty(w.Snow.Banks); Assert.Empty(w.Snow.Flakes);
        Assert.Equal(2, w.Cats.Count);
        for (int i = 0; i < 20 * 20; i++)
        {
            w.Step(.05);
            Assert.All(w.Cats, c => Assert.InRange(c.X, 0, W));
            Assert.Empty(w.Snow.Flakes); Assert.Empty(w.Toys);
        }
        Screens(w, 0, 4 * W);
        w.Unpack();
        Assert.Equal(before, w.Furniture.Select(d => (d.Id, d.X)));
        Assert.All(toys, t => Assert.Contains(t, w.Toys));
        Assert.NotNull(w.Bowl);
        Assert.Equal(3, w.Cats.Count);
        Assert.Equal([1, 2, 3], w.Cats.Select(c => c.Id));
        Assert.True(sleeper.InBox == box && box.Occupant == sleeper && sleeper.State == CatState.Sleep);
        w.Step(.05);
        Assert.Equal(CatState.Sleep, sleeper.State);
        Assert.InRange(w.Snow.Banks.Single().DepthAt(150), trail - .5, trail + .5);
        Assert.InRange(w.Snow.Banks.Single().DepthAt(3 * W), there - .5, there + .5);
        Assert.NotEmpty(w.Snow.Flakes);
    }

    [Fact]
    public void What_stays_stays_and_can_be_changed_meanwhile()
    {
        var w = Full(6);
        w.PackAway(new Staying(d => d.Id == "tree", Ball: true, Snow: true));
        Screens(w, 0, W);
        for (int i = 0; i < 40; i++) w.Step(.05);
        Assert.Equal("tree", Assert.Single(w.Furniture).Id);
        Assert.Equal(ToyKind.Ball, Assert.Single(w.Toys).Kind);
        Assert.Single(w.Snow.Banks);
        Assert.Empty(w.Snow.Flakes);
        w.PackAway(new Staying(d => d.Id == "bed", Bowl: true, Flakes: true));
        for (int i = 0; i < 40; i++) w.Step(.05);
        Assert.Equal("bed", Assert.Single(w.Furniture).Id);
        Assert.Empty(w.Toys); Assert.NotNull(w.Bowl); Assert.Empty(w.Snow.Banks); Assert.NotEmpty(w.Snow.Flakes);
        Screens(w, 0, 4 * W);
        w.Unpack();
        Assert.Equal(["bed", "tree", "box"], w.Furniture.Select(d => d.Id));
        Assert.Equal(2, w.Toys.Count);
    }

    [Fact]
    public void Cats_from_other_pages_come_into_the_app_from_the_side()
    {
        int came = 0;
        for (int seed = 0; seed < 6; seed++)
        {
            var w = Home(seed, page: 1, cats: 2);
            w.Place(w.Cats[0], .5 * W); w.Place(w.Cats[1], 3.5 * W);
            w.PackAway(new Staying());
            Screens(w, W, 2 * W);
            Assert.Empty(w.Cats);
            var last = new Dictionary<int, double>();
            for (int i = 0; i < 20 * 60 && w.Cats.Count < 2; i++) Watch();
            for (int i = 0; i < 20 * 15; i++) Watch();
            came += w.Cats.Count(c => c.X > W && c.X < 2 * W);
            void Watch()
            {
                w.Step(.05);
                foreach (var c in w.Cats)
                {
                    // It walks in; it never just appears.
                    if (last.TryGetValue(c.Id, out double x)) Assert.True(Math.Abs(c.X - x) < 16, $"from {x:0} to {c.X:0}");
                    else Assert.True(c.X < W - c.Side * .7 || c.X > 2 * W + c.Side * .7, $"{c.X:0}");
                    last[c.Id] = c.X;
                }
            }
        }
        Assert.Equal(12, came);
    }

    [Fact]
    public void On_a_narrow_screen_cats_do_not_rest_in_front_of_each_other()
    {
        double both = 0, hidden = 0;
        for (int seed = 0; seed < 10; seed++)
        {
            var w = new CatWorld(seed) { KeepInView = true, Scale = .8 };
            Screens(w, 0, W);
            w.View = (0, W);
            for (int i = 0; i < 3; i++) w.AddCat(CatProfile.DefaultMali(), 200);
            for (int i = 0; i < 20 * 200; i++)
            {
                w.Step(.05);
                if (i < 400) continue;
                var rest = w.Cats.Where(c => c.Moving <= 0 && !c.IsAirborne && c.State is CatState.Sit or CatState.Loaf or CatState.Sleep or CatState.Groom).ToArray();
                for (int a = 0; a < rest.Length; a++)
                    for (int b = a + 1; b < rest.Length; b++) { both++; if (Math.Abs(rest[a].X - rest[b].X) < 24) hidden++; }
            }
        }
        Assert.True(both > 4000 && hidden / both < .03, $"{hidden / both:P1} of {both}");
    }

    [Fact]
    public void A_call_brings_everyone_even_from_other_pages()
    {
        var w = Home(9, page: 0, cats: 3);
        for (int i = 0; i < 3; i++) w.Place(w.Cats[i], (i + .5) * W, null, i == 2 ? CatState.Sleep : CatState.Sit);
        w.PackAway(new Staying());
        Screens(w, 0, W);
        Assert.Single(w.Cats);
        w.Call();
        Assert.Equal(3, w.Cats.Count);
        for (int i = 0; i < 20 * 12; i++) w.Step(.05);
        Assert.All(w.Cats, c => Assert.InRange(c.X, 0, W));
    }

    [Fact]
    public void Turning_the_phone_keeps_everything_on_its_page()
    {
        var w = Full(8);
        w.Place(w.Cats[0], 1.5 * W);
        w.ScaleX(891 / W);
        Screens(w, 0, 4 * 891);
        Assert.Equal(1.5 * 891, w.Cats[0].X, 3);
        Assert.Equal(.75 * 891, w.Furniture.Single(d => d.Id == "tree").X, 3);
        Assert.Equal((0, 891), (Math.Round(w.View!.Value.X0), Math.Round(w.View.Value.X1)));
        w.Step(.05);
        Assert.True(w.Snow.Banks.Single().DepthAt(3.9 * 891) > 3);      // it has snowed on the new part too
    }

    /// <summary>The lowest row of icons stays on the screen, so in the world it runs along with the view, as fast as a page is turned.</summary>
    [Fact]
    public void Snow_stays_on_icons_that_move_with_the_view()
    {
        var w = Home(2, cats: 0);
        void Row(double view) => w.SetSurfaces([new("dock:0", SurfaceKind.Widget, view + 40, view + 100, 700)]);
        Row(0);
        w.Snow.On = true; w.Snow.Settled = true; w.Snow.Caps = SnowCaps.Front; w.Snow.Lay();
        for (int i = 0; i < 40; i++) w.Step(.05);
        var row = w.Snow.Banks.Single(b => b.Id == "dock:0");
        double deep = row.MaxDepth;
        Assert.True(deep > 3);
        for (int i = 1; i <= 8; i++)
        {
            Row(i * 45);
            Assert.Equal(i * 45 + 40, row.X, 3);                            // at once, before the next step
            if (i % 2 == 0) w.Step(.03);
        }
        Assert.Equal(deep, row.MaxDepth, 2);
        Assert.Empty(w.Particles);
    }

    /// <summary>The look of the snow is changed in the app, while the home screen with its snow is put away.</summary>
    [Fact]
    public void Snow_that_is_put_away_changes_its_look_and_melts_like_the_rest()
    {
        var w = Home(2, cats: 0);
        w.SetSurfaces([new("icon", SurfaceKind.Widget, 100, 160, 300)]);
        w.Snow.On = true; w.Snow.Settled = true; w.Snow.Caps = SnowCaps.Front; w.Snow.Style = SnowStyle.Soft; w.Snow.Lay();
        for (int i = 0; i < 20; i++) w.Step(.05);
        var cap = w.Snow.Banks.Single(b => b.Id == "icon");
        int seen = cap.Version;
        w.PackAway(new Staying());
        Assert.Empty(w.Snow.Banks);
        w.Snow.Style = SnowStyle.Pixel;
        w.Unpack();
        Assert.Same(cap, w.Snow.Banks.Single(b => b.Id == "icon"));
        Assert.NotEqual(seen, cap.Version);
        // Blocks, not a soft picture: every colour comes in squares.
        var s = Sprites.Snow(cap, 1 / 1.5);
        var blocks = Sprites.Snow(cap, 4 / 3.0);
        Assert.InRange(blocks.Pixels.Distinct().Count(), 3, 9);
        Assert.True(s.Width < blocks.Width);
        // Switched off meanwhile, it is not there any more when the user comes back; before one's eyes it is gone in two seconds.
        w.PackAway(new Staying());
        w.Snow.On = false;
        w.Unpack();
        w.Step(.05);
        Assert.Empty(w.Snow.Banks);
        w.Snow.On = true; for (int i = 0; i < 40; i++) w.Step(.05);
        Assert.Equal(2, w.Snow.Banks.Count);
        w.Snow.On = false; for (int i = 0; i < 66; i++) w.Step(.05);
        Assert.Empty(w.Snow.Banks);
    }

    [Fact]
    public void Only_the_part_of_a_long_bank_in_view_is_painted_and_looks_the_same()
    {
        var w = Home(2, cats: 0);
        w.Snow.On = true; w.Snow.Lay();
        for (int i = 0; i < 20; i++) w.Step(.05);
        var bank = w.Snow.Banks.Single();
        foreach (var style in new[] { SnowStyle.Soft, SnowStyle.Pixel })
        {
            w.Snow.Style = style;
            var all = Sprites.Snow(bank, 2);
            var (wide, left, top) = (all.Pixels.ToArray(), all.DevicePosition(bank.X, bank.Y, 2).X, all.DevicePosition(bank.X, bank.Y, 2).Y);
            int width = all.Width, height = all.Height;
            var part = Sprites.Snow(bank, 2, W + 30, 2 * W + 30);
            Assert.InRange(part.Width, W * 2, (W + 192) * 2 + 4);
            var (px, py) = part.DevicePosition(bank.X, bank.Y, 2);
            Assert.True(px <= (W + 30) * 2 && px + part.Width >= (2 * W + 30) * 2 - 2);
            for (int y = 0; y < height; y++)
                for (int x = 2; x < part.Width - 2; x++)
                    Assert.Equal(wide[y * width + x + px - left], part.Pixels[(y + top - py) * part.Width + x]);
        }
    }
}
