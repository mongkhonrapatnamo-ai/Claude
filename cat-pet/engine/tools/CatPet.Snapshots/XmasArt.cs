// Drawing a whole world the way a host does (furniture, toys, snow, cats, flakes), and pictures of the Christmas theme to check by eye.
// Usage: dotnet run --project tools/CatPet.Snapshots -- --xmas-art <outDir> <pack.auracat>
using CatPet.Engine;

static class Desk
{
    /// <summary>
    /// Draws everything in the world into a picture whose top left corner is at the world point (left, top): furniture, toys, bowl,
    /// snow, cats with what stands in front of them, effects, falling flakes.
    /// </summary>
    public static void Draw(Sheet to, CatWorld world, double s, double left = 0, double top = 0)
    {
        int ox = (int)Math.Round(left * s), oy = (int)Math.Round(top * s);
        void Put(Sprite? sp, double x, double y)
        {
            if (sp is null) return;
            var (px, py) = sp.DevicePosition(x, y, s);
            to.Blit(sp.Pixels, sp.Width, sp.Height, px - ox, py - oy);
        }
        foreach (var bank in world.Snow.Banks) if (!bank.IsGround) Put(Sprites.Snow(bank, s), bank.X, bank.Y);
        foreach (var d in world.Furniture) Put(Sprites.DecorBack(d, s, world.Time), d.X, d.Y);
        if (world.Bowl is { } bowl) Put(Sprites.Bowl(bowl.Food, s), bowl.X, bowl.Y);
        foreach (var toy in world.Toys) Put(Sprites.Toy(toy, s), toy.X, toy.Y);
        foreach (var bank in world.Snow.Banks) if (bank.IsGround) Put(Sprites.Snow(bank, s), bank.X, bank.Y);
        foreach (var c in world.Cats)
        {
            var f = c.Render(s);
            if (c.InBox is { } box && Sprites.DecorFront(box, s, world.Time) is { } front) f.Draw(front, box.X, box.Y);
            to.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft - ox, f.DeviceTop - oy);
        }
        if (world.Wand is { On: true, Visible: true } wand) Put(Sprites.Wand(wand, s), wand.AnchorX, wand.AnchorY);
        foreach (var p in world.Particles) Put(Sprites.Particle(p, s), p.X, p.Y);
        world.Snow.DrawFlakes(to.Px, to.W, to.H, left, top, s);
    }

    public static CatProfile Moji(ModelPack pack, Action<CatProfile>? look = null)
    {
        var p = new CatProfile { Name = CatProfile.Names[0], Model = pack.Id };
        pack.ApplyOwnColors(p);
        look?.Invoke(p);
        return p.Sanitized();
    }
}

static class XmasArt
{
    const double S = 2;
    const int W = 960, H = 330, Floor = 300;

    static CatWorld NewWorld(ModelPack pack, int seed)
    {
        var w = new CatWorld(seed, () => new DateTime(2026, 12, 24, 14, 0, 0));
        w.Models.Add(pack);
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, W, H), new RectD(0, 0, W, Floor))]);
        return w;
    }

    public static void Write(string dir, string packFile)
    {
        Directory.CreateDirectory(dir);
        var pack = ModelPack.LoadZip(packFile);
        foreach (bool dark in new[] { false, true })
        {
            var sheet = new Sheet((int)(W * S), (int)(H * S));
            void Clear()
            {
                sheet.Fill(0, 0, sheet.W, sheet.H, dark ? 0xFF1C2742u : 0xFFDCE6F2u);
                sheet.Fill(0, (int)(Floor * S), sheet.W, sheet.H, dark ? 0xFF0E1526u : 0xFFB9C5D6u);
            }
            string tag = dark ? "dark" : "light";

            // 1. Everything in its place: a cat swatting, one in the tree, one in the open present, one shut in, one by the snowman.
            var w = NewWorld(pack, 5);
            w.Snow.On = true; w.Snow.Style = dark ? SnowStyle.Soft : SnowStyle.Pixel;
            w.SetSurfaces([new Surface("win", SurfaceKind.Window, 30, 250, 150)]);
            var tree = w.AddDecor(DecorKind.XmasTree, 130)!;
            var gift = w.AddDecor(DecorKind.Gift, 400)!;
            var shut = w.AddDecor(DecorKind.Gift, 560)!;
            w.AddDecor(DecorKind.Snowman, 700);
            var a = w.AddCat(Desk.Moji(pack, p => p.Wear("christmas")), 260);
            var b = w.AddCat(Desk.Moji(pack, p => p.Wear("reindeer")), 330);
            var c = w.AddCat(Desk.Moji(pack, p => { CatProfile.Presets[2].Apply(p); p.Wear("winter"); }), 500);
            var d = w.AddCat(Desk.Moji(pack, p => { CatProfile.Presets[5].Apply(p); p.Wear("christmas"); }), 900);
            for (int i = 0; i < 26 * 30; i++) { foreach (var k in w.Cats) if (!k.IsAirborne) w.Force(k, CatState.Sit); w.Step(1 / 30.0); }
            w.GoToSpot(a, tree, null, CatState.Sit); w.GoToSpot(b, gift, null, CatState.Sit); w.GoToSpot(c, shut, null, CatState.Hide);
            w.Force(d, CatState.Walk); d.Data.Tx = 780;
            for (int i = 0; i < 5 * 60; i++) { w.Step(1 / 60.0); foreach (var k in new[] { a, b }) if (k.InBox is not null && k.State != CatState.Sit) w.Force(k, CatState.Sit); }
            Clear(); Desk.Draw(sheet, w, S); sheet.Save(Path.Combine(dir, $"1-{tag}.png"));

            // 2. Cats wading: a trail behind each, a landing, a dive, a nap under the snow, on a window too.
            w = NewWorld(pack, 8);
            w.Snow.On = true; w.Snow.Style = dark ? SnowStyle.Soft : SnowStyle.Pixel;
            w.SetSurfaces([new Surface("win", SurfaceKind.Window, 560, 900, 150)]);
            var e = w.AddCat(Desk.Moji(pack, p => p.Wear("christmas")), 60);
            var f = w.AddCat(Desk.Moji(pack, p => { CatProfile.Presets[2].Apply(p); }), 930);
            var g = w.AddCat(Desk.Moji(pack, p => { CatProfile.Presets[5].Apply(p); }), 700);
            var h = w.AddCat(Desk.Moji(pack), 460);
            w.Place(g, 720, "win", CatState.Loaf);
            for (int i = 0; i < 40 * 30; i++) { w.Force(h, CatState.Loaf); w.Force(g, CatState.Loaf); if (i < 26 * 30) { w.Force(e, CatState.Idle); w.Force(f, CatState.Idle); } w.Step(1 / 30.0); if (i == 26 * 30) { w.Force(e, CatState.Walk); e.Data.Tx = 330; w.Force(f, CatState.Run); f.Data.Tx = 560; } }
            Clear(); Desk.Draw(sheet, w, S); sheet.Save(Path.Combine(dir, $"2-{tag}.png"));
        }
        // 3. The lid of the present and the tree, step by step.
        var film = new Sheet(2000, 700);
        film.Fill(0, 0, film.W, film.H, 0xFF243152u);
        void At(DecorShapes.Canvas c, double x, double y) { var sp = c.ToSprite(4); var (px, py) = sp.DevicePosition(x, y, 1); film.Blit(sp.Pixels, sp.Width, sp.Height, px, py); }
        double[] steps = [0, .15, .35, .55, .75, 1];
        for (int i = 0; i < steps.Length; i++) At(FestiveShapes.Gift(.3, 0, steps[i], false), 200 + i * 320, 330);
        At(FestiveShapes.Tree(.4, 0, 0, false), 200, 690 + 60);
        film.Save(Path.Combine(dir, "3-lid.png"));
        Console.WriteLine($"wrote {Path.GetFullPath(dir)}");
    }
}
