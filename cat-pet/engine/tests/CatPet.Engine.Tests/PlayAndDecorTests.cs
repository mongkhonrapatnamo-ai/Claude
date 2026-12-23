using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>Toys (yarn, ball, toy mouse), the feather wand, and cat furniture.</summary>
public class PlayAndDecorTests
{
    static readonly DateTime Day = new(2026, 12, 20, 14, 0, 0);
    const double Floor = 1032;

    static CatWorld NewWorld(int seed = 1)
    {
        var w = new CatWorld(seed, () => Day);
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

    static int Opaque(Sprite s) => s.Pixels.Count(p => (p >> 24) > 0);

    // ------------------------------------------------------------------ toys

    [Fact]
    public void Toys_fall_bounce_and_come_to_rest()
    {
        var w = NewWorld();
        var ball = w.AddToy(ToyKind.Ball, 500)!;
        var mouse = w.AddToy(ToyKind.Mouse, 900)!;
        w.ToggleYarn();
        Assert.Equal(3, w.Toys.Count);
        Assert.NotNull(w.Yarn);
        bool bounced = false;
        Run(w, 9, 60, _ => { if (ball.Vy < -100) bounced = true; });
        Assert.True(bounced);
        foreach (var t in w.Toys) Assert.Equal(Floor - t.R, t.Y, 1);
        Assert.True(ball.R < w.Yarn!.R && mouse.R < ball.R);
        Assert.Equal(60, w.SuggestedFps);

        for (int i = 0; i < 10; i++) w.AddToy(ToyKind.Ball);
        Assert.Equal(CatWorld.MaxToys, w.Toys.Count);
        Assert.Null(w.AddToy(ToyKind.Ball));
        w.ToggleYarn();
        Assert.Null(w.Yarn);
        w.Command(CatCommand.ClearToys);
        Assert.Empty(w.Toys);
        w.Command(CatCommand.AddBall);
        w.Command(CatCommand.AddMouse);
        Assert.Equal([ToyKind.Ball, ToyKind.Mouse], w.Toys.Select(t => t.Kind));
    }

    [Fact]
    public void Cats_bat_the_ball_and_the_toy_mouse_runs_off()
    {
        var w = NewWorld(3);
        var c = w.AddCat(new CatProfile { Play = 1 }, x: 900);
        c.Needs.Energy = 90; c.Needs.Fun = 10;
        var ball = w.AddToy(ToyKind.Ball, 960)!;
        Assert.Equal(CatState.Play, c.State);
        double far = 0;
        Run(w, 12, 60, _ => far = Math.Max(far, Math.Abs(ball.X - 960)));
        Assert.True(far > 120, $"ball moved {far:0}");
        Assert.True(c.Needs.Fun > 30);

        w.ClearToys();
        var mouse = w.AddToy(ToyKind.Mouse, 960)!;
        w.Force(c, CatState.Play);
        bool scurried = false; double moved = 0, last = mouse.X;
        Run(w, 40, 60, _ =>
        {
            if (mouse.Scurry > 0 && mouse.Vy == 0 && Math.Abs(mouse.Vx) > 100) scurried = true;
            moved += Math.Abs(mouse.X - last); last = mouse.X;
            if (c.State != CatState.Play && !c.IsAirborne) w.Force(c, CatState.Play);
        });
        Assert.True(scurried);
        Assert.True(moved > 400, $"mouse moved {moved:0}");
    }

    [Fact]
    public void The_user_can_pick_up_and_throw_a_toy()
    {
        var w = NewWorld();
        var cat = w.AddCat(new CatProfile { Play = 1 }, x: 300);
        var ball = w.AddToy(ToyKind.Ball, 1000)!;
        Run(w, 3);
        w.Force(cat, CatState.Sit);
        Assert.Same(ball, w.HitTestToy(ball.X + 3, ball.Y));
        Assert.Null(w.HitTestToy(ball.X + 40, ball.Y));

        double t = 100, x0 = ball.X, y0 = ball.Y;
        Assert.True(w.Pointer(PointerAction.Down, x0, y0, time: t));
        Assert.True(ball.IsHeld);
        for (int i = 1; i <= 6; i++)
        {
            t += .016;
            Assert.True(w.Pointer(PointerAction.Move, x0 + i * 12, y0 - i * 20, time: t));
            w.Step(.016);
        }
        Assert.Equal(x0 + 72, ball.X, 1);
        Assert.Equal(0, ball.Vx);
        // While it is held, a playing cat looks up at it.
        w.Force(cat, CatState.Play);
        w.Step(.016);
        Assert.True(w.Pointer(PointerAction.Up, x0 + 80, ball.Y - 6, time: t + .016));
        Assert.False(ball.IsHeld);
        Assert.True(ball.Vx > 300 && ball.Vy < -300, $"v=({ball.Vx:0},{ball.Vy:0})");
        Run(w, 7);
        Assert.Equal(Floor - ball.R, ball.Y, 1);

        // A tap without moving flicks it up a little.
        Assert.True(w.Pointer(PointerAction.Down, ball.X, ball.Y, time: 200));
        Assert.True(w.Pointer(PointerAction.Up, ball.X, ball.Y, time: 200.1));
        Assert.True(ball.Vy < -200);
        // A press that never got its release does not leave a cat stuck in the air.
        cat.Render();
        var cb = cat.Box!.Value;
        Assert.True(w.Pointer(PointerAction.Down, (cb.X0 + cb.X1) / 2, cb.Y0 + 6, time: 250));
        Assert.True(w.Pointer(PointerAction.Move, (cb.X0 + cb.X1) / 2 + 40, cb.Y0 - 60, time: 250.05));
        Assert.Equal(CatState.Held, cat.State);
        w.Pointer(PointerAction.Down, 50, 50, time: 251);
        w.Pointer(PointerAction.Up, 50, 50, time: 251.1);
        Run(w, 2);
        Assert.NotEqual(CatState.Held, cat.State);
        Assert.False(cat.IsAirborne);
        // Far from any toy or cat the pointer is not used.
        Assert.False(w.Pointer(PointerAction.Down, 50, 50, time: 300));
        Assert.False(w.Pointer(PointerAction.Up, 50, 50, time: 300.1));
    }

    // ------------------------------------------------------------------ wand

    [Fact]
    public void Cats_chase_swat_and_leap_at_the_feather_wand()
    {
        var w = NewWorld(5);
        var c = w.AddCat(new CatProfile { Play = 1 }, x: 800);
        c.Needs.Energy = 95;
        w.SetCursor(900, Floor - 260);
        w.Command(CatCommand.ToggleWand);
        Assert.True(w.Wand.On && w.Wand.Visible);
        Run(w, 2);
        Assert.Equal(CatState.Wand, c.State);
        bool leapt = false, swatted = false;
        double maxSlack = 0;
        Run(w, 25, 60, s =>
        {
            // Sway the wand slowly; every few seconds dip the feather to the floor.
            double x = 900 + Math.Sin(s * .9) * 260;
            double y = (int)s % 5 == 4 ? Floor - 90 : Floor - 250;
            w.SetCursor(x, y);
            if (c.IsAirborne && c.State == CatState.Wand) leapt = true;
            if (c.State == CatState.Wand && c.Data.Bat > 0) swatted = true;
            var wd = w.Wand;
            maxSlack = Math.Max(maxSlack, Math.Sqrt(Math.Pow(wd.X - wd.AnchorX, 2) + Math.Pow(wd.Y - wd.AnchorY, 2)));
            c.Needs.Energy = 95;
        });
        Assert.True(leapt);
        Assert.True(swatted);
        Assert.True(w.WandHits > 0);
        Assert.True(maxSlack <= w.Wand.Length + .5);

        // The laser and the wand take turns.
        w.ToggleLaser();
        Assert.True(w.Laser.On);
        Assert.False(w.Wand.On);
        w.ToggleWand();
        Assert.False(w.Laser.On);
        w.ToggleWand();
        Run(w, 3);
        Assert.NotEqual(CatState.Wand, c.State);
    }

    [Fact]
    public void The_feather_swings_after_the_cursor_stops()
    {
        var w = NewWorld();
        w.SetCursor(500, 500);
        w.ToggleWand();
        Run(w, 2);
        Assert.Equal(500, w.Wand.X, 1);
        Assert.Equal(570, w.Wand.Y, 1);
        Run(w, .3, 60, s => w.SetCursor(500 + s * 1500, 500));
        double ax = w.Wand.AnchorX;
        int crossings = 0; double prev = w.Wand.X - ax;
        Run(w, 2, 60, _ =>
        {
            double now = w.Wand.X - ax;
            if (Math.Sign(now) != Math.Sign(prev) && Math.Abs(now - prev) > .01) crossings++;
            prev = now;
        });
        Assert.True(crossings >= 2, $"crossings {crossings}");
        w.SetCursor(0, 0, present: false);
        w.Step(.02);
        Assert.False(w.Wand.Visible);
    }

    // ------------------------------------------------------------------ furniture

    [Fact]
    public void A_cat_climbs_the_cat_tree_shelf_by_shelf()
    {
        var w = NewWorld(2);
        var tree = w.AddDecor(DecorKind.CatTree, 960)!;
        Assert.Equal(3, tree.Spans.Count);
        Assert.Equal(Floor - 270, tree.Spans[2].Y, 6);
        var c = w.AddCat(new CatProfile(), x: 700);
        w.GoToSpot(c, tree, tree.Spans[2].Id, CatState.Loaf);
        var stood = new List<string>();
        Run(w, 20, 60, _ =>
        {
            if (!c.IsAirborne && c.PlatformId is { } id && (stood.Count == 0 || stood[^1] != id)) stood.Add(id);
            if (c.State == CatState.Loaf) c.Needs.Energy = 100;
        });
        Assert.Equal([tree.Spans[0].Id, tree.Spans[1].Id, tree.Spans[2].Id], stood.Take(3));
        Assert.Equal(tree.Spans[2].Id, c.PlatformId);
        Assert.Equal(Floor - 270, c.Y, 6);
    }

    [Fact]
    public void Moving_furniture_carries_the_cat_and_taking_it_away_drops_it()
    {
        var w = NewWorld();
        var tree = w.AddDecor(DecorKind.CatTree, 600)!;
        var c = w.AddCat(new CatProfile(), x: 100);
        w.Place(c, 600, tree.Spans[2].Id, CatState.Sleep);
        w.Step(.02);
        Assert.Equal(tree.Spans[2].Id, c.PlatformId);
        double x0 = c.X;
        w.MoveDecor(tree, 900);
        w.Step(.02);
        Assert.Equal(900, tree.X, 6);
        Assert.Equal(x0 + 300, c.X, 6);
        Assert.Equal(tree.Spans[2].Id, c.PlatformId);
        Assert.True(w.RemoveDecor(tree));
        Assert.Empty(w.Furniture);
        Run(w, 2);
        Assert.Null(c.PlatformId);
        Assert.False(c.IsAirborne);
        Assert.Equal(Floor, c.Y, 6);
    }

    [Fact]
    public void Cats_nap_in_the_bed_and_sit_in_the_box()
    {
        var w = NewWorld(4);
        var bed = w.AddDecor(DecorKind.Bed, 400)!;
        var box = w.AddDecor(DecorKind.Box, 1300)!;
        var a = w.AddCat(new CatProfile(), x: 700);
        var b = w.AddCat(new CatProfile(), x: 1000);
        a.Needs.Energy = 20;
        w.GoToSpot(a, bed, bed.Spans[0].Id, CatState.Sleep);
        w.GoToSpot(b, box, null, CatState.Loaf);
        Run(w, 10);
        Assert.Equal(CatState.Sleep, a.State);
        Assert.Equal(bed.Spans[0].Id, a.PlatformId);
        Assert.Same(a, bed.Occupant);
        Assert.Same(box, b.InBox);
        Assert.Same(b, box.Occupant);
        Assert.Equal(box.X, b.X, 6);
        Assert.Equal(Floor - 12, b.Y, 6);

        // Anything but resting makes the cat hop out first, and it then does what it was told.
        w.Force(b, CatState.Walk);
        Assert.Null(b.InBox);
        Assert.Null(box.Occupant);
        Assert.True(b.IsAirborne);
        Run(w, .8);
        Assert.False(b.IsAirborne);
        Assert.Equal(Floor, b.Y, 6);
        Assert.True(b.State is CatState.Walk or CatState.Sit or CatState.Groom or CatState.Idle or CatState.Loaf, b.State.ToString());
        Assert.True(Math.Abs(b.X - box.X) > box.Width / 2);
    }

    [Fact]
    public void Picking_a_cat_out_of_the_box_frees_the_box()
    {
        var w = NewWorld();
        var box = w.AddDecor(DecorKind.Box, 960)!;
        var c = w.AddCat(new CatProfile(), x: 800);
        w.GoToSpot(c, box, null, CatState.Sit);
        Run(w, 6);
        Assert.Same(c, box.Occupant);
        c.Render();
        var hit = c.Box!.Value;
        double px = (hit.X0 + hit.X1) / 2, py = hit.Y0 + 4;
        Assert.True(w.Pointer(PointerAction.Down, px, py, time: 10));
        Assert.True(w.Pointer(PointerAction.Move, px + 30, py - 40, time: 10.05));
        Assert.Equal(CatState.Held, c.State);
        Assert.Null(c.InBox);
        Assert.Null(box.Occupant);
        w.Pointer(PointerAction.Up, px + 30, py - 40, time: 10.1);
        Run(w, 2);
        Assert.False(c.IsAirborne);
        Assert.Equal(Floor, c.Y, 6);
    }

    [Fact]
    public void Cats_scratch_the_post_and_nibble_the_grass()
    {
        var w = NewWorld(6);
        var post = w.AddDecor(DecorKind.Scratcher, 500)!;
        var grass = w.AddDecor(DecorKind.CatGrass, 1400)!;
        var a = w.AddCat(new CatProfile(), x: 900);
        var b = w.AddCat(new CatProfile(), x: 1000);
        a.Needs.Fun = 10; b.Needs.Food = 40;
        w.GoToSpot(a, post, null, CatState.Scratch);
        w.GoToSpot(b, grass, null, CatState.Nibble);
        bool scratched = false, nibbled = false;
        Run(w, 12, 60, _ =>
        {
            if (a.State == CatState.Scratch)
            {
                scratched = true;
                Assert.Equal(Math.Sign(post.X - a.X), a.Facing);
                Assert.True(Math.Abs(a.X - post.X) < 120);
            }
            if (b.State == CatState.Nibble) { nibbled = true; Assert.Equal(Math.Sign(grass.X - b.X), b.Facing); }
        });
        Assert.True(scratched);
        Assert.True(nibbled);
        Assert.Equal("Scratching", Cat.Labels[(int)CatState.Scratch]);
        using (Lang.Use(Lang.Th)) Assert.Equal("ลับเล็บ", Cat.Labels[(int)CatState.Scratch]);
        Assert.Equal(Enum.GetValues<CatState>().Length, Cat.Labels.Length);
    }

    [Fact]
    public void Cats_use_the_furniture_by_themselves()
    {
        var seen = new HashSet<CatState>();
        bool onTree = false, inBox = false, inBed = false;
        foreach (int seed in new[] { 1, 2 })
        {
            var w = NewWorld(seed);
            var tree = w.AddDecor(DecorKind.CatTree, 300)!;
            var bed = w.AddDecor(DecorKind.Bed, 700)!;
            var box = w.AddDecor(DecorKind.Box, 1100)!;
            w.AddDecor(DecorKind.Scratcher, 1450);
            w.AddDecor(DecorKind.CatGrass, 1750);
            var cats = new[] { w.AddCat(new CatProfile { Curious = 1, Play = 1 }), w.AddCat(CatProfile.DefaultMali()) };
            Run(w, 900, 20, _ =>
            {
                foreach (var c in cats)
                {
                    seen.Add(c.State);
                    if (c.PlatformId == tree.Spans[2].Id) onTree = true;
                    if (c.InBox == box) inBox = true;
                    if (bed.Occupant == c) inBed = true;
                }
            });
        }
        Assert.Contains(CatState.GoTo, seen);
        Assert.Contains(CatState.Scratch, seen);
        Assert.Contains(CatState.Nibble, seen);
        Assert.True(onTree, "no cat reached the top of the tree");
        Assert.True(inBox, "no cat sat in the box");
        Assert.True(inBed, "no cat used the bed");
    }

    [Fact]
    public void Furniture_layout_saves_and_loads()
    {
        var w = NewWorld();
        var tree = w.AddDecor(DecorKind.CatTree, 300, "my-tree")!;
        w.AddDecor(DecorKind.Box, 1200);
        Assert.Equal("my-tree", tree.Id);
        // A duplicate or bad id gets a fresh one.
        Assert.NotEqual("my-tree", w.AddDecor(DecorKind.Bed, 800, "my-tree")!.Id);
        Assert.Matches("^d[0-9]+$", w.AddDecor(DecorKind.Bed, 900, "Bad Id!")!.Id);
        var json = CatWorld.DecorToJson(w.SaveDecor());
        Assert.Contains("\"CatTree\"", json);

        var w2 = NewWorld();
        w2.LoadDecor(CatWorld.DecorFromJson(json));
        Assert.Equal(w.SaveDecor(), w2.SaveDecor());

        var odd = CatWorld.DecorFromJson("""
            [{"Id":"a","Kind":"Sofa","X":1},{"Id":"b","Kind":"Bed","X":"x"},{"Id":"c","Kind":"7","X":5},{"Kind":"CatTree, Bed","X":3},{"Kind":"bed","X":3},
             {"Id":"d","Kind":"Box","X":640.5},{"Kind":"Scratcher","X":10},5,null]
            """);
        Assert.Equal([new DecorPlacement("d", DecorKind.Box, 640.5), new DecorPlacement("", DecorKind.Scratcher, 10)], odd);
        Assert.Empty(CatWorld.DecorFromJson("not json"));
        Assert.Empty(CatWorld.DecorFromJson("{\"Kind\":\"Bed\"}"));
        Assert.Empty(CatWorld.DecorFromJson(null));
        var many = CatWorld.DecorToJson(Enumerable.Range(0, 30).Select(i => new DecorPlacement("x" + i, DecorKind.Bed, i * 50)));
        Assert.Equal(CatWorld.MaxDecor, CatWorld.DecorFromJson(many).Count);

        w2.LoadDecor(Enumerable.Range(0, 30).Select(i => new DecorPlacement("z" + i, DecorKind.CatGrass, i * 60)));
        Assert.Equal(CatWorld.MaxDecor, w2.Furniture.Count);
        Assert.Null(w2.AddDecor(DecorKind.Bed));
        w2.ClearDecor();
        Assert.Empty(w2.Furniture);
    }

    [Fact]
    public void Furniture_stays_on_the_floor_and_follows_the_size_setting()
    {
        var w = NewWorld();
        var tree = w.AddDecor(DecorKind.CatTree, -500)!;
        Assert.Equal(tree.Width / 2, tree.X, 6);
        Assert.Equal(Floor, tree.Y, 6);
        var free = w.AddDecor(DecorKind.Bed)!;
        Assert.InRange(free.X, 0, 1920);
        w.Scale = 2;
        Assert.Equal(6, tree.Pixel, 6);
        Assert.Equal(Floor - 540, tree.Spans[2].Y, 6);
        Assert.Equal(tree.Width / 2, tree.X, 6);
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1280, 720), new RectD(0, 0, 1280, 680))]);
        Assert.Equal(680, tree.Y, 6);
        Assert.Equal(680 - 540, tree.Spans[2].Y, 6);
    }

    // ------------------------------------------------------------------ drawing

    [Fact]
    public void Toys_wand_and_furniture_have_pictures()
    {
        var w = NewWorld();
        // Snowballs are rolled, not given: SnowPlayTests.
        Assert.Null(w.AddToy(ToyKind.Snowball));
        foreach (var k in Enum.GetValues<ToyKind>().Where(k => k != ToyKind.Snowball)) Assert.True(Opaque(Sprites.Toy(w.AddToy(k)!, 1.5)) > 50, k.ToString());
        Assert.True(Opaque(Sprites.ToyMouse(7, -1)) > 50);
        w.SetCursor(400, 300);
        w.ToggleWand();
        Run(w, .5);
        var wand = Sprites.Wand(w.Wand, 1);
        Assert.True(Opaque(wand) > 80);
        Assert.InRange(wand.AnchorX, 0, wand.Width);
        foreach (var k in Enum.GetValues<DecorKind>())
        {
            var d = w.AddDecor(k)!;
            var back = Sprites.DecorBack(d, 2, 1.3);
            var size = (W: d.Width / d.Pixel, H: d.Height / d.Pixel);
            // A present's bow and its flying lid need room beyond the present itself.
            if (k == DecorKind.Gift) Assert.True(back.Height > (size.H + 2) * d.Pixel * 2);
            else Assert.Equal((size.H + 2) * d.Pixel * 2, back.Height, 1);
            Assert.True(Opaque(back) > back.Width * back.Height / 6, k.ToString());
            Assert.Equal(back.Height - d.Pixel * 2, back.AnchorY, 6);
            Assert.Equal(back.Width / 2.0, back.AnchorX, 6.1);
            Assert.Equal(k is DecorKind.Box or DecorKind.Gift or DecorKind.XmasTree, Sprites.DecorFront(d) is not null);
            Assert.True(Opaque(Sprites.DecorIcon(k, 2)) > 0);
        }
        var box = w.Furniture.First(d => d.Kind == DecorKind.Box);
        var front = Sprites.DecorFront(box, 1)!;
        // The front hides the lower part of the cat inside but not its head.
        int topRow = Enumerable.Range(0, front.Height).First(y => Enumerable.Range(0, front.Width).Any(x => (front.Pixels[y * front.Width + x] >> 24) > 0));
        Assert.True(front.AnchorY - topRow < 20 * box.Pixel);
    }

    // ------------------------------------------------------------------ everything together

    [Fact]
    public void Long_simulation_with_toys_wand_and_furniture_stays_sane()
    {
        var w = NewWorld(11);
        var cats = new[] { new CatProfile(), CatProfile.DefaultMali(), CatProfile.Random(new Random(3)), CatProfile.Random(new Random(4)) }
            .Select(p => w.AddCat(p)).ToArray();
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 200, 800, 500), new Surface("dock", SurfaceKind.Dock, 700, 1200, 980)]);
        foreach (var k in Enum.GetValues<DecorKind>()) w.AddDecor(k);
        w.AddDecor(DecorKind.CatTree, 1700);
        w.AddToy(ToyKind.Ball); w.AddToy(ToyKind.Mouse); w.ToggleYarn();
        var seen = new HashSet<CatState>();
        int sec = -1;
        Run(w, 1200, 20, s =>
        {
            int now = (int)s;
            if (now != sec)
            {
                sec = now;
                if (sec % 97 == 0) w.ToggleWand();
                if (sec % 211 == 0) w.Feed();
                if (sec % 301 == 0) w.MoveDecor(w.Furniture[0], 200 + sec % 1500);
                if (sec == 600) w.RemoveDecor(w.Furniture[^1]);
            }
            w.SetCursor(960 + Math.Sin(s * .7) * 700, 700 + Math.Cos(s * .5) * 250);
            foreach (var c in cats)
            {
                seen.Add(c.State);
                Assert.True(double.IsFinite(c.X) && double.IsFinite(c.Y));
                Assert.InRange(c.X, -1, 1921);
                Assert.InRange(c.Y, -200, Floor + .5);
                if (c.InBox is { } b) Assert.Same(c, b.Occupant);
            }
            foreach (var t in w.Toys) Assert.InRange(t.X, 0, 1920);
            Assert.InRange(w.Wand.X, 0, 1920);
        });
        Run(w, 5);
        foreach (var c in cats) Assert.False(c.IsAirborne && c.State != CatState.Fall && c.Vy == 0 && c.Vx == 0);
        Assert.Contains(CatState.Wand, seen);
        Assert.Contains(CatState.Play, seen);
        Assert.Contains(CatState.GoTo, seen);
    }
}
