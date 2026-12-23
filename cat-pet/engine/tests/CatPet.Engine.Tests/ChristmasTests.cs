using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>The Christmas theme: snow, the tree, the present, the clothes, and one switch for all of it.</summary>
public class ChristmasTests
{
    const double Ground = 1032;

    static CatWorld NewWorld(int seed = 1)
    {
        var w = new CatWorld(seed, () => new DateTime(2026, 12, 24, 14, 0, 0));
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, Ground))]);
        return w;
    }

    static void Run(CatWorld w, double seconds, double fps = 60, Action<double>? each = null)
    {
        for (int i = 0; i < (int)(seconds * fps); i++) { each?.Invoke(i / fps); w.Step(1 / fps); }
    }

    /// <summary>A world where it has snowed for a while, with a cat that sits still.</summary>
    static (CatWorld W, Cat C) Snowy(int seed = 1, double x = 300)
    {
        var w = NewWorld(seed);
        var c = w.AddCat(new CatProfile(), x: x);
        w.Snow.On = true;
        Run(w, 28, 30, _ => w.Force(c, CatState.Sit));
        return (w, c);
    }

    static SnowBank GroundSnow(CatWorld w) => w.Snow.Banks.Single(b => b.IsGround);
    static int Opaque(CatFrame f) => f.Pixels.Count(p => p >> 24 > 0);

    [Theory]
    [InlineData(DecorKind.Box, true)]
    [InlineData(DecorKind.Box, false)]
    [InlineData(DecorKind.Gift, true)]
    [InlineData(DecorKind.Gift, false)]
    public void Nothing_of_a_cat_in_a_box_sticks_out_through_its_walls(DecorKind kind, bool pack)
    {
        int cut = 0;
        foreach (var state in new[] { CatState.Idle, CatState.Sit, CatState.Loaf, CatState.Sleep, CatState.Groom, CatState.Yawn, CatState.Stretch, CatState.Knead })
        {
            var w = NewWorld(4);
            var box = w.AddDecor(kind, 900)!;
            // A big cat is wider than the box: chubby with the longest tail, or Moji, whose tail lies far to the side.
            if (pack) w.Models.Add(OutfitTests.Pack);
            var c = w.AddCat(pack ? new CatProfile { Model = OutfitTests.Pack.Id, Size = 1.4 } : new CatProfile { Chub = 1, Tail = 1, Size = 1.4 }, x: 700);
            w.GoToSpot(c, box, null, CatState.Sit);
            Run(w, 9, 60, _ => { if (c.InBox == box && c.State != CatState.Sit) w.Force(c, CatState.Sit); });
            Assert.Same(box, c.InBox);
            double half = (kind == DecorKind.Box ? 20 : 17) * box.Pixel, rim = box.Y - (kind == DecorKind.Box ? 16 : 15) * box.Pixel;
            // Both ways round.
            foreach (int facing in new[] { 1, -1 })
            {
                w.Force(c, state);
                for (int i = 0; i < 15; i++)
                {
                    c.Facing = facing;
                    w.Step(1 / 12.0);
                    if (c.InBox != box || c.State != state) break;
                    var f = c.Render();
                    for (int y = 0; y < f.Height; y++)
                        for (int x = 0; x < f.Width; x++)
                        {
                            if (f.AlphaAt(x, y) == 0) continue;
                            double wx = f.DeviceLeft + x + .5, wy = f.DeviceTop + y + .5;
                            Assert.False(wy > rim + 1 && (wx < box.X - half - 1 || wx > box.X + half + 1), $"{state} at {wx - box.X:0},{box.Y - wy:0}");
                        }
                    cut++;
                    Assert.True(c.Box!.Value.Height > 10);
                }
            }
        }
        Assert.True(cut > 100, $"{cut} frames");
    }

    // ------------------------------------------------------------------ snow

    [Fact]
    public void Snow_is_off_until_asked_for()
    {
        var w = NewWorld();
        w.AddCat(new CatProfile());
        Run(w, 5);
        Assert.False(w.Snow.On);
        Assert.Empty(w.Snow.Flakes);
        Assert.Empty(w.Snow.Banks);
        Assert.False(w.Snow.IsMoving);
    }

    [Fact]
    public void Snow_settles_on_the_ground_and_on_window_tops()
    {
        var w = NewWorld();
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 400, 900, 500)]);
        w.Snow.On = true;
        Run(w, 28, 30);
        var ground = GroundSnow(w);
        var win = w.Snow.Banks.Single(b => b.Id == "win");
        Assert.InRange(ground.DepthAt(960), 10, 26);
        Assert.InRange(win.DepthAt(650), 5, 15);
        Assert.True(win.DepthAt(402) < win.DepthAt(650), "thinner at the end of the window");
        Assert.Equal(0, win.DepthAt(300));
        Assert.InRange(w.Snow.Flakes.Count, 780, 800);                    // as thick as in the clip
        Assert.InRange(w.Snow.Flakes.Count(f => f.Crystal), 30, 100);
        foreach (var f in w.Snow.Flakes) Assert.True(double.IsFinite(f.X + f.Y) && f.Alpha is >= 0 and <= 1 && f.Y <= Ground);
        w.Snow.OnWindows = false;
        Run(w, .2);
        Assert.Single(w.Snow.Banks);
    }

    [Theory]
    [InlineData(SnowStyle.Pixel, 1)]
    [InlineData(SnowStyle.Soft, .8)]
    public void The_food_bowl_and_a_bed_are_not_lost_in_the_snow(SnowStyle style, double scale)
    {
        var w = new CatWorld(4, () => new DateTime(2026, 12, 24, 14, 0, 0)) { Scale = scale, SeasonFurniture = false };
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, 1032))]);
        w.Season = Season.Christmas; w.Snow.Style = style; w.Snow.Lay();
        w.AddDecor(DecorKind.Bed, 500, "bed");
        w.Feed(1200);
        for (int i = 0; i < 90 * 30; i++)
        {
            w.Step(1 / 30.0);
            if (i < 30) continue;
            // Snow keeps falling, but not there.
            var ground = w.Snow.Banks.First(b => b.IsGround);
            foreach (double x in new[] { 470.0, 500, 530, w.Bowl!.X - 18, w.Bowl.X, w.Bowl.X + 18 }) Assert.InRange(ground.DepthAt(x), 0, 7);
            Assert.True(ground.DepthAt(850) > 9 * scale, "deep elsewhere");
        }
    }

    [Fact]
    public void A_cat_leaves_a_trail_that_fills_again()
    {
        var (w, c) = Snowy();
        var snow = GroundSnow(w);
        double before = snow.DepthAt(480);
        w.Force(c, CatState.Walk);
        c.Data.Tx = 700;
        double slowest = 1;
        Run(w, 16, 60, _ => { if (c.State != CatState.Walk) w.Force(c, CatState.Sit); else if (c.Moving > 0) slowest = Math.Min(slowest, c.Moving / (c.K * 12)); });
        Assert.InRange(c.X, 690, 710);
        Assert.InRange(slowest, .65, .95);                                // deep snow slows it down
        double after = snow.DepthAt(480);
        Assert.True(after < before * .85, $"{before} -> {after}");
        Run(w, 50, 30, _ => w.Force(c, CatState.Sit));
        Assert.True(snow.DepthAt(480) > before * .9, "new snow fills the trail");
    }

    [Fact]
    public void Paws_are_hidden_in_the_snow()
    {
        foreach (var style in Enum.GetValues<SnowStyle>())
        {
            var (w, c) = Snowy(2);
            w.Snow.Style = style;
            var f = c.Render(1);
            var bare = NewWorld(2);
            var b = bare.AddCat(new CatProfile(), x: 300);
            bare.Force(b, CatState.Sit);
            bare.Step(.05);
            int row = (int)Ground - 2 - f.DeviceTop;                       // two pixels above the floor
            uint At(CatFrame fr, int y) => Enumerable.Range(0, fr.Width).Select(x => fr.Pixels[y * fr.Width + x]).Where(p => p >> 24 == 255).DefaultIfEmpty(0u).Aggregate((p, q) => p | q);
            var paws = Enumerable.Range(0, f.Width).Select(x => f.Pixels[row * f.Width + x]).Where(p => p >> 24 > 0).ToList();
            Assert.All(paws, p => Assert.True((p >> 16 & 255) > 150 && (p & 255) > 200, $"{style}: {p:x}"));   // snow colours only
            Assert.NotEqual(0u, At(b.Render(1), (int)Ground - 2 - f.DeviceTop));
            // Nothing of the cat shows under the snow.
            for (int y = (int)Ground - f.DeviceTop; y < f.Height; y++) Assert.Equal(0u, At(f, y));
        }
    }

    [Fact]
    public void Furniture_stands_in_the_snow()
    {
        var (w, c) = Snowy(3);
        var box = w.AddDecor(DecorKind.Box, 800)!;
        var snow = GroundSnow(w);
        Run(w, .1);
        var front = Sprites.DecorFront(box, 1)!;
        var (_, top) = front.DevicePosition(box.X, box.Y, 1);
        int line = (int)Ground - top, mid = front.Width / 2;
        Assert.True(snow.DepthAt(box.X) > 8);
        Assert.Equal(0u, front.Pixels[(line - 2) * front.Width + mid]);    // cut out, so the snow drawn before it shows
        Assert.NotEqual(0u, front.Pixels[(line - 30) * front.Width + mid]);
        var back = Sprites.DecorBack(box, 1);
        Assert.Equal(0u, back.Pixels[(line + 1) * back.Width + mid]);      // no dark line under the snow
    }

    [Fact]
    public void Snow_moves_and_falls_with_its_window()
    {
        var w = NewWorld();
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 400, 900, 500)]);
        w.Snow.On = true;
        Run(w, 28, 30);
        var b = w.Snow.Banks.Single(x => x.Id == "win");
        double deep = b.MaxDepth;
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 404, 904, 502)]);
        w.Step(.016);
        Assert.Equal(404, b.X);
        Assert.InRange(b.MaxDepth, deep - 1, deep + 1);
        int parts = w.Particles.Count;
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 700, 1200, 300)]);
        w.Step(.016);
        Assert.True(b.MaxDepth < deep * .8, "a jerk shakes some off");
        Assert.True(w.Particles.Count(p => p.Kind == ParticleKind.Snow) > parts);
        w.SetSurfaces([]);
        w.Step(.016);
        Assert.DoesNotContain(w.Snow.Banks, x => x.Id == "win");
    }

    [Fact]
    public void Turned_off_the_flakes_fade_and_the_snow_melts()
    {
        var (w, _) = Snowy();
        w.Snow.On = false;
        Run(w, 1.1);
        Assert.Empty(w.Snow.Flakes);
        Assert.Equal(0, w.Snow.Level);
        Assert.NotEmpty(w.Snow.Banks);
        Run(w, 16);
        Assert.Empty(w.Snow.Banks);
        Assert.False(w.Snow.IsMoving);
        Assert.Equal(0, w.Cats[0].SnowOn);
    }

    [Fact]
    public void Reduced_motion_shows_still_snow_only()
    {
        var w = NewWorld();
        w.ReducedMotion = true;
        var c = w.AddCat(new CatProfile(), x: 300);
        w.Snow.On = true;
        w.Step(.05);
        Assert.InRange(GroundSnow(w).DepthAt(960), 10, 26);
        Run(w, 30, 30);
        Assert.Empty(w.Snow.Flakes);
        Assert.DoesNotContain(w.Particles, p => p.Kind == ParticleKind.Snow);
        Assert.NotEqual(CatState.Snow, c.State);
    }

    [Fact]
    public void Snow_gathers_on_a_resting_cat_and_is_shaken_off()
    {
        var (w, c) = Snowy();
        Assert.True(c.SnowOn > .5);
        int white = c.Render(1).Pixels.Count(p => p == 0xFFFFFFFFu);
        w.Force(c, CatState.Walk);
        c.Data.Tx = 500;
        w.Step(.05); w.Step(.05);
        Assert.Equal(0, c.SnowOn);
        Assert.True(white > 40, $"{white} white pixels");
        Assert.Contains(w.Particles, p => p.Kind == ParticleKind.Snow);
    }

    [Fact]
    public void Cats_play_in_the_snow()
    {
        var (w, c) = Snowy(4, 900);
        c.Needs.Energy = 90;
        w.Force(c, CatState.Snow);
        bool swat = false, leap = false, sunk = false, dug = false;
        for (int round = 0; round < 6; round++)
        {
            if (c.State != CatState.Snow && !c.IsAirborne) w.Force(c, CatState.Snow);
            Run(w, 9, 60, _ =>
            {
                if (c.State != CatState.Snow) return;
                swat |= c.Data.N == 0 && c.Data.Bat > 0; leap |= c.IsAirborne; sunk |= c.Sunk > 5; dug |= c.Data.N == 2 && c.Data.Bat > 0;
                c.Render(1);
            });
        }
        Assert.True(swat && leap && sunk && dug, $"swat {swat} leap {leap} sunk {sunk} dug {dug}");
        Assert.Equal("Playing in the snow", Cat.Labels[(int)CatState.Snow]);
        // A cat that is still leaping when the snow is gone comes to its senses.
        w.Snow.On = false;
        Run(w, 40);
        Assert.NotEqual(CatState.Snow, c.State);
    }

    [Fact]
    public void Bank_pictures_are_reused_until_the_snow_changes()
    {
        var (w, c) = Snowy();
        Run(w, 40, 30, _ => w.Force(c, CatState.Sit));
        var b = GroundSnow(w);
        int v = b.Version;
        var one = Sprites.Snow(b, 1.25);
        Assert.Same(one, Sprites.Snow(b, 1.25));
        Assert.Equal(1.25 * b.Width, one.Width, 3.0);
        w.Force(c, CatState.Run);
        Run(w, 1);
        Assert.True(b.Version > v);
    }

    [Fact]
    public void Flakes_can_be_drawn_into_one_picture()
    {
        var (w, _) = Snowy();
        foreach (var style in Enum.GetValues<SnowStyle>())
        {
            w.Snow.Style = style;
            var px = new uint[640 * 400];
            w.Snow.DrawFlakes(px, 640, 400, 200, 100, 1);
            Assert.True(px.Count(p => p >> 24 > 0) > 20);
            Assert.All(px, p => Assert.True((p >> 16 & 255) <= p >> 24 && (p & 255) <= p >> 24, "premultiplied"));
        }
        w.Snow.Amount = 9999; Assert.Equal(400, w.Snow.Amount);
        w.Snow.Amount = 1; Assert.Equal(50, w.Snow.Amount);
        w.Snow.Depth = double.NaN; Assert.Equal(1, w.Snow.Depth);
    }

    [Theory]
    [InlineData(360, 480, 69)]       // the part of the screen the clip shows
    [InlineData(360, 780, 112)]      // a phone
    [InlineData(2560, 1392, 1423)]
    [InlineData(7680, 2160, 2000)]   // never more than this
    public void The_snow_is_as_thick_on_every_screen(double width, double floor, int flakes)
    {
        var w = new CatWorld(1, () => new DateTime(2026, 12, 24, 14, 0, 0));
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, width, floor + 48), new RectD(0, 0, width, floor))]);
        Assert.Equal(SnowField.Usual, w.Snow.Amount);
        w.Snow.On = true;
        Run(w, 2);
        Assert.InRange(w.Snow.Flakes.Count, flakes - 1, flakes + 1);
    }

    [Fact]
    public void A_screen_that_becomes_wider_is_snowed_under_too()
    {
        var w = new CatWorld(1, () => new DateTime(2026, 12, 24, 14, 0, 0));
        void Screen(double width, double height) => w.SetScreens([new ScreenArea(0, new RectD(0, 0, width, height), new RectD(0, 0, width, height - 48))]);
        Screen(360, 780);
        w.Snow.On = true;
        w.Snow.Lay();
        w.Step(.05);
        Screen(780, 360);
        w.Step(.05);
        var b = GroundSnow(w);
        Assert.Equal(780, b.Width);
        foreach (double x in new[] { 100.0, 400, 600, 770 }) Assert.InRange(b.DepthAt(x), 9, 26);
    }

    [Fact]
    public void Snow_is_there_soon_or_at_once()
    {
        CatWorld New()
        {
            var w = NewWorld();
            w.SetSurfaces([new Surface("win", SurfaceKind.Window, 400, 900, 500)]);
            return w;
        }
        // Switched on by the user: one sees it grow.
        var w = New();
        w.Snow.Lay();
        w.Step(.05);
        Assert.Empty(w.Snow.Banks);                                       // it is not snowing
        w.Snow.On = true;
        Run(w, 1);
        double deep = GroundSnow(w).DepthAt(960);
        Assert.InRange(deep, .1, 4);
        Run(w, 12);
        Assert.InRange(GroundSnow(w).DepthAt(960), 12, 26);
        // The program starts with it: it lies there.
        w = New();
        w.Season = Season.Christmas;
        w.Snow.Lay();
        w.Step(.05);
        Assert.InRange(GroundSnow(w).DepthAt(960), 12, 26);
        Assert.InRange(w.Snow.Banks.Single(b => b.Id == "win").DepthAt(650), 5, 15);
        Assert.InRange(w.Snow.Flakes.Count, 780, 800);
        // A window that opens later gets its snow little by little.
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 400, 900, 500), new Surface("new", SurfaceKind.Window, 1000, 1500, 400)]);
        w.Step(.05);
        Assert.InRange(w.Snow.Banks.Single(b => b.Id == "new").MaxDepth, 0, 1);
    }

    // ------------------------------------------------------------------ the tree

    [Fact]
    public void A_cat_swats_a_glass_ball_off_the_tree_and_it_finds_its_way_back()
    {
        var w = NewWorld(3);
        var tree = w.AddDecor(DecorKind.XmasTree, 900)!;
        var c = w.AddCat(new CatProfile(), x: 500);
        c.Needs.Energy = 90;
        w.GoToSpot(c, tree, null, CatState.Tree);
        bool swatted = false, shook = false;
        Toy? ball = null;
        Run(w, 40, 60, _ => { swatted |= c.State == CatState.Tree && c.Data.Bat > 0; shook |= tree.Shake > .5; ball ??= w.Toys.FirstOrDefault(t => t.Kind == ToyKind.Bauble); });
        Assert.True(swatted && shook);
        Assert.NotNull(ball);
        Assert.Same(tree, ball!.Home);
        Assert.True(Opaque(Sprites.Toy(ball, 1)) > 50);
        w.ClearToys();
        Run(w, .1);
        Assert.Equal(0, tree.Fallen);                                     // put away: it hangs on the tree again
        // Left alone, a fallen ball goes back by itself.
        var again = w.DropBall(tree, 0, 1)!;
        Assert.Equal(1, tree.Fallen);
        Run(w, 80, 30, _ => { foreach (var k in w.Cats) if (!k.IsAirborne) w.Force(k, CatState.Sit); });
        Assert.DoesNotContain(again, w.Toys);
        Assert.Equal(0, tree.Fallen);
    }

    static int Opaque(Sprite s) => s.Pixels.Count(p => p >> 24 > 0);

    [Fact]
    public void Glass_balls_do_not_use_up_the_places_for_toys()
    {
        var w = NewWorld();
        var tree = w.AddDecor(DecorKind.XmasTree, 900)!;
        for (int i = 0; i < FestiveShapes.LowBaubles; i++) Assert.NotNull(w.DropBall(tree, i, 1));
        Assert.Null(w.DropBall(tree, 0, 1));
        for (int i = 0; i < CatWorld.MaxToys; i++) Assert.NotNull(w.AddToy(ToyKind.Ball));
        Assert.Null(w.AddToy(ToyKind.Ball));
        w.RemoveDecor(tree);
        Run(w, .1);
        Assert.DoesNotContain(w.Toys, t => t.Home is not null);
    }

    [Fact]
    public void A_cat_in_the_tree_shows_its_face_above_the_boughs()
    {
        var w = NewWorld(5);
        var tree = w.AddDecor(DecorKind.XmasTree, 900)!;
        var c = w.AddCat(new CatProfile(), x: 700);
        w.GoToSpot(c, tree, null, CatState.Sit);
        Run(w, 12, 60, _ => { if (c.InBox == tree && c.State != CatState.Sit) w.Force(c, CatState.Sit); });
        Assert.Same(tree, c.InBox);
        Assert.Same(c, tree.Occupant);
        double boughs = tree.Y - FestiveShapes.BoughLine * tree.Pixel;
        var box = c.Render(1).Box;
        Assert.True(box.Y0 < boughs - 8 * c.K, "the head is above the boughs");
        Assert.True(box.Y1 > boughs, "the paws are behind them");
        Assert.NotNull(Sprites.DecorFront(tree, 1));
        w.Force(c, CatState.Walk);
        Run(w, 2);
        Assert.Null(c.InBox);
        Assert.Equal(Ground, c.Y, 6);
    }

    // ------------------------------------------------------------------ the present

    [Fact]
    public void A_cat_hides_in_the_present_and_pops_out()
    {
        var w = NewWorld(6);
        var gift = w.AddDecor(DecorKind.Gift, 900)!;
        var c = w.AddCat(new CatProfile(), x: 700);
        w.GoToSpot(c, gift, null, CatState.Hide);
        double widest = 0;
        Run(w, 8, 60, _ => { if (c.State != CatState.Hide) widest = Math.Max(widest, gift.Open); if (c.State == CatState.Hide && c.T > 1.5) return; });
        // The lid was off for the jump, and is on over the cat.
        Assert.Equal(1, widest);
        w.Force(c, CatState.Hide);
        Run(w, 1.2);
        Assert.True(c.IsHidden);
        Assert.Equal(0, gift.Open);
        var f = c.Render(1);
        Assert.Equal(0, Opaque(f));
        Assert.True(f.Box.Contains(gift.X, gift.Y - 20));                 // the present stands in for the cat
        w.DrainEvents();
        Assert.Same(c, w.HitTest(gift.X, gift.Y - 20));
        w.Pointer(PointerAction.Down, gift.X, gift.Y - 20, time: 1);
        w.Pointer(PointerAction.Up, gift.X, gift.Y - 20, time: 1.1);
        Assert.False(c.IsHidden);
        Assert.Contains(w.DrainEvents(), e => e.Kind == CatEventKind.Meow);
        Assert.Contains(w.Particles, p => p.Kind == ParticleKind.Spark);
        Run(w, .4);
        Assert.Equal(1, gift.Open);
        Assert.True(Opaque(c.Render(1)) > 300);
    }

    [Fact]
    public void Hiding_ends_by_itself()
    {
        var w = NewWorld(7);
        var gift = w.AddDecor(DecorKind.Gift, 900)!;
        var c = w.AddCat(new CatProfile(), x: 800);
        w.GoToSpot(c, gift, null, CatState.Hide);
        bool hid = false, wriggled = false;
        Run(w, 25, 60, _ => { hid |= c.IsHidden; wriggled |= c.IsHidden && gift.Shake > .5; });
        Assert.True(hid && wriggled);
        Assert.False(c.IsHidden);
    }

    // ------------------------------------------------------------------ the theme

    [Fact]
    public void One_switch_sets_up_christmas_and_puts_it_away_again()
    {
        var w = NewWorld();
        var own = w.AddDecor(DecorKind.Bed, 1500)!;
        var a = w.AddCat(new CatProfile { Hat = "bow" }, x: 300);
        var b = w.AddCat(new CatProfile { Hat = "beanie" }, x: 500);
        string before = a.Profile.ToJson();
        w.Season = Season.Christmas;
        Assert.True(w.Snow.On);
        var tree = w.Furniture.Single(d => d.Kind == DecorKind.XmasTree);
        var gift = w.Furniture.Single(d => d.Kind == DecorKind.Gift);
        Assert.True(CatWorld.IsSeasonal(tree.Id) && CatWorld.IsSeasonal(gift.Id));
        // Nothing stands on top of anything else.
        foreach (var d in w.Furniture)
            foreach (var e in w.Furniture)
                if (d != e) Assert.True(Math.Abs(d.X - e.X) >= (d.Width + e.Width) / 2, $"{d.Kind} on {e.Kind}");
        // The cats look different, but their profiles are untouched, and a cat dressed for winter keeps its own hat.
        Assert.Equal(before, a.Profile.ToJson());
        Assert.Equal("santa", w.Dressed(a, a.Profile).Hat);
        Assert.Equal("beanie", w.Dressed(b, b.Profile).Hat);
        w.SeasonOutfits = false;
        Assert.Equal("bow", w.Dressed(a, a.Profile).Hat);
        w.SeasonOutfits = true;
        Run(w, 4);
        Assert.Contains(w.DrainEvents(), e => e.Kind == CatEventKind.Said && e.Text == "Merry Christmas~");

        w.MoveDecor(tree, 700);
        w.Season = Season.None;
        Assert.False(w.Snow.On);
        Assert.Equal([own], w.Furniture);
        Assert.Equal("bow", w.Dressed(a, a.Profile).Hat);
        w.Season = Season.Christmas;
        Assert.Equal(700, w.Furniture.Single(d => d.Kind == DecorKind.XmasTree).X, 1);     // where the user left it
    }

    [Fact]
    public void A_host_can_keep_the_furniture_of_the_theme_to_itself()
    {
        var w = NewWorld();
        w.SeasonFurniture = false;
        var tree = w.AddDecor(DecorKind.XmasTree, 400)!;
        var c = w.AddCat(new CatProfile(), x: 300);
        w.Season = Season.Christmas;
        Assert.True(w.Snow.On);
        Assert.Equal([tree], w.Furniture);
        Assert.Equal("santa", w.Dressed(c, c.Profile).Hat);
        w.Season = Season.None;
        Assert.False(w.Snow.On);
        Assert.Equal([tree], w.Furniture);
    }

    [Fact]
    public void The_theme_fits_with_a_full_house_and_a_saved_layout()
    {
        var w = NewWorld();
        for (int i = 0; i < CatWorld.MaxDecor; i++) Assert.NotNull(w.AddDecor(DecorKind.CatGrass));
        w.Season = Season.Christmas;
        Assert.Equal(CatWorld.MaxDecor + 2, w.Furniture.Count);
        Assert.Null(w.AddDecor(DecorKind.CatGrass));
        var saved = w.SaveDecor();
        // Loaded with the theme off, its pieces wait until it is on again, at their old places.
        var w2 = NewWorld();
        w2.LoadDecor(saved);
        Assert.Equal(CatWorld.MaxDecor, w2.Furniture.Count);
        w2.Season = Season.Christmas;
        Assert.Equal(w.Furniture.Single(d => d.Id == CatWorld.SeasonTree).X, w2.Furniture.Single(d => d.Id == CatWorld.SeasonTree).X, 1);
        // Loaded with the theme on, nothing is doubled.
        w2.LoadDecor(saved);
        Assert.Equal(CatWorld.MaxDecor + 2, w2.Furniture.Count);
    }

    [Theory]
    [InlineData(12, 9, Season.None)]
    [InlineData(12, 10, Season.Christmas)]
    [InlineData(12, 31, Season.Christmas)]
    [InlineData(1, 6, Season.Christmas)]
    [InlineData(1, 7, Season.None)]
    [InlineData(7, 25, Season.None)]
    public void The_theme_is_suggested_around_christmas(int month, int day, Season expected) =>
        Assert.Equal(expected, CatWorld.SeasonAt(new DateTime(2026, month, day)));

    [Fact]
    public void A_long_christmas_stays_sane()
    {
        var w = NewWorld(21);
        w.AutoFeed = true;
        var cats = new[] { new CatProfile(), CatProfile.DefaultMali(), CatProfile.Random(new Random(3)), CatProfile.Random(new Random(4)) }
            .Select(p => w.AddCat(p)).ToArray();
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 300, 900, 640), new Surface("dock", SurfaceKind.Dock, 700, 1200, 980)]);
        w.AddDecor(DecorKind.Snowman); w.AddDecor(DecorKind.Box);
        w.Season = Season.Christmas;
        var seen = new HashSet<CatState>();
        int sec = -1, busiest = 0;
        Run(w, 1500, 20, s =>
        {
            if ((int)s != sec)
            {
                sec = (int)s;
                if (sec % 127 == 0) w.AddToy(ToyKind.Ball);
                if (sec % 401 == 0) w.ClearToys();
                if (sec % 90 == 0) w.SetSurfaces([new Surface("win", SurfaceKind.Window, 300 + sec % 400, 900 + sec % 400, 640 - sec % 120)]);
                foreach (var c in cats) { var f = c.Render(1); Assert.True(double.IsFinite(c.X + c.Y)); Assert.InRange(c.Y, -200, Ground); Assert.InRange(c.X, 0, 1920); }
                foreach (var d in w.Furniture) { Sprites.DecorBack(d, 1, w.Time); Sprites.DecorFront(d, 1, w.Time); }
                foreach (var b in w.Snow.Banks) Sprites.Snow(b, 1);
            }
            foreach (var c in cats) seen.Add(c.State);
            busiest = Math.Max(busiest, w.Particles.Count);
        });
        Assert.InRange(busiest, 1, 160);
        foreach (var s in new[] { CatState.Tree, CatState.Hide, CatState.Snow, CatState.Sleep, CatState.Walk, CatState.Eat })
            Assert.True(seen.Contains(s), $"never {s}");
    }
}
