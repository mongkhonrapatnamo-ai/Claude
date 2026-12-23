// A phone's home screen with the snow of the live wallpaper behind its icons and the cats of the app in front of them.
// Usage: dotnet run --project tools/CatPet.Snapshots -- --home-scene <out.png> <wallpaper.png or -> <pixels per dp> <pack.auracat> [seed] [behind|front|both|lock]
// The snow under the ground line, the ice and the tint of the flakes are drawn as the phone app does it (android/Scene.cs, SnowWallpaper.cs).
using CatPet.Engine;
using CatPet.Engine.Tests;

static class HomeScene
{
    public static void Write(string file, string wallpaper, double s, string packFile, int seed, string caps)
    {
        int pw = (int)Math.Round(411 * s), ph = (int)Math.Round(891 * s);
        uint[]? paper = null;
        if (wallpaper != "-")
        {
            var pic = PngReader.Decode(File.ReadAllBytes(wallpaper));
            double k = Math.Max(pw / (double)pic.Width, ph / (double)pic.Height), ox = (pic.Width - pw / k) / 2, oy = (pic.Height - ph / k) / 2;
            paper = new uint[pw * ph];
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++) paper[y * pw + x] = 0xFF000000u | pic.Pixels[Math.Min(pic.Height - 1, (int)(oy + y / k)) * pic.Width + Math.Min(pic.Width - 1, (int)(ox + x / k))];
        }
        var home = new FakeHome(seed, 4, pw, ph, true, paper);
        double H = ph / s, floor = H - 48;
        var pack = ModelPack.LoadZip(packFile);
        ScreenArea[] screen = [new ScreenArea(0, new RectD(0, 0, 411, H), new RectD(0, 0, 411, floor))];
        var boxes = home.Icons.Select(i => i.Box).Concat(home.Bars).ToList();
        CatWorld World(SnowCaps how, double wider)
        {
            var w = new CatWorld(9, () => new DateTime(2026, 12, 24, 20, 0, 0)) { Scale = .8, KeepInView = true, Climbs = true, FollowCursor = false };
            w.Models.Add(pack);
            w.SetScreens(screen);
            w.Snow.Style = SnowStyle.Soft; w.Snow.Caps = how; w.Snow.Settled = true;
            w.SetSurfaces([.. boxes.Select((b, i) => new Surface("spot:" + i, SurfaceKind.Widget, b.X0 / s - wider, b.X1 / s + wider, b.Y0 / s))]);
            w.Snow.On = true; w.Snow.Lay();
            return w;
        }
        var paperWorld = World(SnowCaps.Behind, 4);
        for (int i = 0; i < 20 * 30; i++) paperWorld.Step(1 / 30.0);
        var front = World(caps == "behind" ? SnowCaps.None : SnowCaps.Front, 3);
        front.Season = Season.Christmas; front.Snow.Style = SnowStyle.Soft;
        CatProfile Look(int preset) => Desk.Moji(pack, p => { if (preset > 0) CatProfile.Presets[preset].Apply(p); });
        var cats = new[] { front.AddCat(Look(0), 80), front.AddCat(Look(2), 200), front.AddCat(Look(7), 300), front.AddCat(Look(5), 350) };
        var bar = home.Bars[^1];
        if (caps == "lock") { front.Climbs = false; front.SetSurfaces([]); }
        else {
        front.Place(cats[0], (bar.X0 + 60) / s, "spot:" + (boxes.Count - 1), CatState.Sit);
        front.Place(cats[1], (home.Icons[1].Box.X0 + home.Icons[1].Box.X1) / 2 / s, "spot:1", CatState.Loaf);
        front.Place(cats[2], (home.Icons[5].Box.X0 + home.Icons[5].Box.X1) / 2 / s, "spot:5", CatState.Sit);
        }
        for (int i = 0; i < 12 * 30; i++)
        {
            foreach (var c in cats) { c.Needs.Energy = 90; c.Needs.Food = 90; }
            front.Force(cats[0], CatState.Sit); front.Force(cats[1], CatState.Loaf); front.Force(cats[2], CatState.Sit);
            if (i > 9 * 30 && cats[3].State != CatState.Snow) front.Force(cats[3], CatState.Snow);
            front.Step(1 / 30.0);
        }
        // Three balls of snow put together with a finger. The cats are held where they are meanwhile.
        double at = 215;
        var still = cats.Select(c => (c, c.State is CatState.Loaf or CatState.Sleep ? CatState.Loaf : CatState.Sit)).ToArray();
        void Steps(int n) { for (int i = 0; i < n; i++) { foreach (var (c, st) in still) { c.Needs.Energy = 90; c.Needs.Fun = 90; front.Force(c, st); } front.Step(1 / 60.0); } }
        foreach (var (a, b) in new[] { (390.0, 230.0), (20.0, 120.0), (300.0, 390.0) })
        {
            void To(double x0, double y0, double x1, double y1, int n) { for (int i = 1; i <= n; i++) { front.Pointer(PointerAction.Move, x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n, true, front.Time); Steps(1); } }
            front.Pointer(PointerAction.Down, a, floor - 6, true, front.Time);
            To(a, floor - 6, b, floor - 6, 72); To(b, floor - 6, b, floor - 90, 24); To(b, floor - 90, at, floor - 90, 24);
            var top = front.Toys.Where(t => t.Kind == ToyKind.Snowball && !t.IsHeld).OrderBy(t => t.Y).FirstOrDefault();
            double y = top is null ? floor - 20 : top.Y - top.R - 12, x = top?.X ?? at;
            To(at, floor - 90, x, y, 20); front.Pointer(PointerAction.Up, x, y, true, front.Time + .2);
            Console.WriteLine($"  after a roll: {string.Join(" ", front.Toys.Select(t => $"{t.Kind} {t.X:0},{t.Y:0} r{t.R:0}"))}, men {front.Furniture.Count(d => d.IsRolled)}");
            Steps(20 * 60);
        }

        var sheet = new Sheet(pw, ph);
        for (int i = 0; i < pw * ph; i++) sheet.Px[i] = 0xFF000000u | home.Back[i];
        void Put(Sprite? sp, double x, double y) { if (sp is null) return; var (px, py) = sp.DevicePosition(x, y, s); sheet.Blit(sp.Pixels, sp.Width, sp.Height, px, py); }
        // The wallpaper: flakes, what stands on the ground, the snow, and the ice at the edges.
        double light = 0; for (int i = 0; i < pw * ph; i += 97) light += (home.Back[i] >> 8 & 255) / 255.0; light /= pw * ph / 97;
        var flakes = new uint[pw * ph];
        paperWorld.Snow.DrawFlakes(flakes, pw, ph, 0, 0, s);
        if (light > .6) for (int i = 0; i < flakes.Length; i++) { uint c = flakes[i]; flakes[i] = c & 0xFF000000u | (c >> 16 & 255) * 158 / 255 << 16 | (c >> 8 & 255) * 194 / 255 << 8 | (c & 255) * 240 / 255; }
        sheet.Blit(flakes, pw, ph, 0, 0);
        foreach (var d in front.Furniture.Where(d => !d.IsRolled)) Put(Sprites.DecorBack(d, s, front.Time), d.X, d.Y);
        foreach (var b in front.Snow.Banks) if (b.IsGround) Put(Sprites.Snow(b, s), b.X, b.Y);
        (double At, Rgb C)[] shades = [(0, new Rgb(205, 220, 244)), (.4, new Rgb(158, 182, 222)), (1, new Rgb(126, 153, 204))];
        for (int y = (int)Math.Round(floor * s); y < ph; y++)
        {
            double u = (y - floor * s) / (ph - floor * s); int k = u < .4 ? 0 : 1; double f = (u - shades[k].At) / (shades[k + 1].At - shades[k].At);
            byte L(double a, double b) => (byte)(a + (b - a) * f);
            sheet.Fill(0, y, pw, y + 1, 0xFF000000u | (uint)L(shades[k].C.R, shades[k + 1].C.R) << 16 | (uint)L(shades[k].C.G, shades[k + 1].C.G) << 8 | L(shades[k].C.B, shades[k + 1].C.B));
        }
        bool locked = caps == "lock";
        if (caps != "front" && !locked) foreach (var b in paperWorld.Snow.Banks) if (!b.IsGround) Put(Sprites.Snow(b, s), b.X, b.Y);
        void Ice()
        {
            var ice = new Frost(); ice.SetScreen(411, floor, 28); ice.Lay();
            var px = new uint[pw * ph];
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++)
                {
                    double fx = (x + .5) / s / Frost.Block - .5, fy = (y + .5) / s / Frost.Block - .5; int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy); double a = fx - x0, b = fy - y0;
                    uint P(int i, int j) => ice.Pixels[Math.Clamp(j, 0, ice.Rows - 1) * ice.Columns + Math.Clamp(i, 0, ice.Columns - 1)];
                    if (y0 >= ice.Rows) continue;
                    uint o = 0;
                    for (int sh = 0; sh < 32; sh += 8)
                        o |= (uint)((((P(x0, y0) >> sh & 255) * (1 - a) + (P(x0 + 1, y0) >> sh & 255) * a) * (1 - b)) + ((P(x0, y0 + 1) >> sh & 255) * (1 - a) + (P(x0 + 1, y0 + 1) >> sh & 255) * a) * b) << sh;
                    px[y * pw + x] = o;
                }
            sheet.Blit(px, pw, ph, 0, 0);
        }
        if (!locked) { Ice(); sheet.Blit(home.Front, pw, ph, 0, 0); }
        // The window over the icons.
        if (!locked && caps != "behind") foreach (var b in front.Snow.Banks) if (!b.IsGround) Put(Sprites.Snow(b, s), b.X, b.Y);
        foreach (var d in front.Furniture.Where(d => d.IsRolled)) Put(Sprites.DecorBack(d, s, front.Time), d.X, d.Y);
        foreach (var t in front.Toys) Put(Sprites.Toy(t, s), t.X, t.Y);
        foreach (var c in front.Cats) { var f = c.Render(s); sheet.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop); }
        foreach (var p in front.Particles) Put(Sprites.Particle(p, s), p.X, p.Y);
        if (locked) Ice();
        sheet.Save(file);
        Console.WriteLine($"{file}: {pw} x {ph}, {boxes.Count} spots, {front.Furniture.Count()} pieces of furniture, toys {string.Join(" ", front.Toys.Select(t => $"{t.Kind} {t.X:0},{t.Y:0} r{t.R:0}"))}");
    }
}
