// A room scene for a vertical preview clip: four AI cats in different colours with furniture, toys and the feather wand.
// Usage: dotnet run --project tools/CatPet.Snapshots -- --reel <outDir> <pack.auracat>   (--eat <outDir> <pack> for the eating close-up)
// Writes w<nnn>.png (1080 × 1040 px, 30 fps) and cursor.txt (frame, x, y of the mouse in pixels; -1 when hidden).
using CatPet.Engine;

static class ReelScene
{
    const double S = 2;                         // device scale: 540 × 520 DIP → 1080 × 1040 px
    const int W = 540, H = 520, Floor = 490;

    public static void Write(string dir, string packFile)
    {
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "w*.png")) File.Delete(f);
        var pack = ModelPack.LoadZip(packFile);
        var world = new CatWorld(seed: 7, clock: () => new DateTime(2026, 12, 20, 14, 0, 0));
        world.Models.Add(pack);
        world.SetScreens([new ScreenArea(0, new RectD(0, 0, W, H), new RectD(0, 0, W, Floor))]);
        var tree = world.AddDecor(DecorKind.CatTree, 62)!;
        var bed = world.AddDecor(DecorKind.Bed, 178)!;
        var box = world.AddDecor(DecorKind.Box, 292)!;
        var post = world.AddDecor(DecorKind.Scratcher, 400)!;
        var grass = world.AddDecor(DecorKind.CatGrass, 505)!;

        CatProfile Cat(string name, Action<CatProfile>? look)
        {
            var p = new CatProfile { Name = name, Model = pack.Id };
            pack.ApplyOwnColors(p);
            look?.Invoke(p);
            return p.Sanitized();
        }
        var orange = world.AddCat(Cat(CatProfile.Names[0], null), x: 150);
        var white = world.AddCat(Cat(CatProfile.Names[1], p => { CatProfile.Presets[2].Apply(p); p.CollarOn = false; }), x: 240);
        var tux = world.AddCat(Cat(CatProfile.Names[2], p => CatProfile.Presets[5].Apply(p)), x: 350);
        var pink = world.AddCat(Cat(CatProfile.Names[3], p => { p.Base = "#f6b3cf"; p.Second = "#d77ea6"; p.Collar = "#5aa8f0"; }), x: 460);
        foreach (var c in world.Cats) { c.Needs.Energy = 90; c.Needs.Fun = 30; }

        world.GoToSpot(orange, tree, tree.Spans[2].Id, CatState.Loaf);
        world.GoToSpot(white, box, null, CatState.Sit);
        world.GoToSpot(tux, post, null, CatState.Scratch);
        world.GoToSpot(pink, grass, null, CatState.Nibble);

        int pw = (int)(W * S), ph = (int)(H * S), floorPx = (int)(Floor * S);
        var full = new Sheet(pw, ph);
        var cursor = new List<string>();
        using var log = new StreamWriter(Path.Combine(dir, "events.jsonl"));
        int saved = 0;
        const double fps = 60;
        for (int i = 0; i < 12 * fps; i++)
        {
            double t = i / fps;
            // 0-4.5 s furniture, 4.5-8 s ball and toy mouse, 8-12 s the feather wand.
            if (i == (int)(4.5 * fps)) { world.AddToy(ToyKind.Ball, 420); world.Force(pink, CatState.Idle); }
            if (i == (int)(5 * fps)) { world.AddToy(ToyKind.Mouse, 240); world.Force(tux, CatState.Play); }
            if (i == (int)(8 * fps)) { world.ClearToys(); world.ToggleWand(); }
            double cx = 330 + Math.Sin((t - 8) * 1.7) * 140, cy = Floor - 130 + Math.Sin((t - 8) * 3.3) * 50;
            world.SetCursor(cx, cy, t >= 8);
            foreach (var c in world.Cats) c.Needs.Energy = Math.Max(c.Needs.Energy, 80);
            if (t < 4.5 && tux.State is not (CatState.Scratch or CatState.GoTo) && !tux.IsAirborne) world.GoToSpot(tux, post, null, CatState.Scratch);
            if (t < 4.5 && pink.State is not (CatState.Nibble or CatState.GoTo) && !pink.IsAirborne) world.GoToSpot(pink, grass, null, CatState.Nibble);
            if (t < 8 && orange.State is not (CatState.GoTo or CatState.Loaf) && !orange.IsAirborne && orange.PlatformId != tree.Spans[2].Id)
                world.GoToSpot(orange, tree, tree.Spans[2].Id, CatState.Loaf);
            if (t < 8 && orange.PlatformId == tree.Spans[2].Id && orange.State != CatState.Loaf) world.Force(orange, CatState.Loaf);
            if (t < 8 && white.InBox == box && white.State is not (CatState.Sit or CatState.Loaf or CatState.Groom)) world.Force(white, CatState.Sit);
            if (t is > 4.5 and < 8 && pink.State is not CatState.Play && !pink.IsAirborne) world.Force(pink, CatState.Play);
            if (t is > 5 and < 8 && tux.State is not CatState.Play && !tux.IsAirborne) world.Force(tux, CatState.Play);
            world.Step(1 / fps);
            if (i % 2 != 0) continue;

            // Wall and wooden floor.
            for (int y = 0; y < floorPx; y++)
            {
                double k = (double)y / floorPx;
                uint r = (uint)(250 - 14 * k), g = (uint)(244 - 18 * k), b = (uint)(236 - 24 * k);
                full.Fill(0, y, pw, y + 1, 0xFF000000 | r << 16 | g << 8 | b);
            }
            full.Fill(0, floorPx, pw, ph, 0xFFC9A27Eu);
            full.Fill(0, floorPx, pw, floorPx + 4, 0xFFA97F5Bu);
            for (int x = 90; x < pw; x += 180) full.Fill(x, floorPx + 4, x + 2, ph, 0xFFB88F6Au);

            void Put(Sprite? sp, double x, double y) { if (sp is null) return; var (px, py) = sp.DevicePosition(x, y, S); full.Blit(sp.Pixels, sp.Width, sp.Height, px, py); }
            foreach (var d in world.Furniture) Put(Sprites.DecorBack(d, S, world.Time), d.X, d.Y);
            foreach (var toy in world.Toys) Put(Sprites.Toy(toy, S), toy.X, toy.Y);
            foreach (var c in world.Cats)
            {
                var f = c.Render(S);
                if (c.InBox is { } bx) f.Draw(Sprites.DecorFront(bx, S)!, bx.X, bx.Y);
                full.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop);
            }
            if (world.Wand is { On: true, Visible: true } wand) Put(Sprites.Wand(wand, S), wand.AnchorX, wand.AnchorY);
            foreach (var p in world.Particles) Put(Sprites.Particle(p, S), p.X, p.Y);
            File.WriteAllBytes(Path.Combine(dir, $"w{saved:000}.png"), Png.Encode(full.Px, pw, ph));
            cursor.Add(t >= 8 ? $"{saved} {cx * S:0} {cy * S:0}" : $"{saved} -1 -1");
            Log(world, log, saved);
            saved++;
            if (saved % 30 == 0)
                Console.WriteLine($"t={t:0.0}s  " + string.Join("  ", world.Cats.Select(c => $"{c.Profile.Name}:{c.State}({c.X:0},{c.Y:0})")) + $"  hits={world.WandHits}");
        }
        File.WriteAllLines(Path.Combine(dir, "cursor.txt"), cursor);
        Console.WriteLine($"{saved} frames {pw}x{ph} in {Path.GetFullPath(dir)}");
    }

    /// <summary>
    /// One line of JSON per saved frame, for the sound track: each cat's state, animation and frame, whether it is in the
    /// air, and each toy's place and speed. The sound script turns changes into sounds (a bite, a jump, a bounce).
    /// </summary>
    static void Log(CatWorld world, StreamWriter log, int frame)
    {
        var cats = world.Cats.Select(c =>
        {
            string anim = "-"; int i = -1;
            if (c.Skin is { } skin)
            {
                var (name, t, phase) = world.AnimOf(c);
                var a = skin.Pack.Resolve(name)!;
                anim = a.Name;
                i = phase is { } ph ? a.FrameAtPhase(ph)
                    : a.Stride is { } st && name is "walk" or "run" && a.Name is "walk" or "run" ? a.FrameAtPhase(c.Odo / (st * c.RenderK / skin.Pack.Scale))
                    : a.FrameAt(t);
            }
            return new { id = c.Id, st = c.State.ToString(), anim, i, air = c.IsAirborne, x = Math.Round(c.X), y = Math.Round(c.Y) };
        });
        var toys = world.Toys.Select(t => new { id = t.Id, kind = t.Kind.ToString(), x = Math.Round(t.X), y = Math.Round(t.Y), vx = Math.Round(t.Vx), vy = Math.Round(t.Vy) });
        log.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { f = frame, hits = world.WandHits, cats, toys }));
    }

    /// <summary>A small scene for checking the self-filling bowl and the cat grass: g000.png ... at 15 frames a second.</summary>
    public static void WriteGrass(string dir, string packFile, int seconds = 26)
    {
        const double s = 2;
        const int w = 520, h = 200, floor = 180;
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "g*.png")) File.Delete(f);
        var pack = ModelPack.LoadZip(packFile);
        var world = new CatWorld(seed: 11, clock: () => new DateTime(2026, 12, 20, 12, 0, 0));
        world.Models.Add(pack);
        world.SetScreens([new ScreenArea(0, new RectD(0, 0, w, h), new RectD(0, 0, w, floor))]);
        world.AutoFeed = true;
        var grass = world.AddDecor(DecorKind.CatGrass, 380)!;
        var orange = new CatProfile { Name = CatProfile.Names[0], Model = pack.Id };
        pack.ApplyOwnColors(orange);
        var grey = orange.Clone();
        CatProfile.Presets[2].Apply(grey);
        world.AddCat(orange, x: 250);
        var b = world.AddCat(grey.Sanitized(), x: 480);
        world.GoToSpot(b, grass, null, CatState.Nibble);
        int pw = (int)(w * s), ph = (int)(h * s), floorPx = (int)(floor * s), saved = 0;
        var full = new Sheet(pw, ph);
        for (int i = 0; i < seconds * 60; i++)
        {
            world.Step(1 / 60.0);
            if (i % 4 != 0) continue;
            full.Fill(0, 0, pw, floorPx, 0xFFF4EDE2u);
            full.Fill(0, floorPx, pw, ph, 0xFFC9A27Eu);
            foreach (var d in world.Furniture) { var sp = Sprites.DecorBack(d, s, world.Time); var (x, y) = sp.DevicePosition(d.X, d.Y, s); full.Blit(sp.Pixels, sp.Width, sp.Height, x, y); }
            foreach (var c in world.Cats) { var f = c.Render(s); full.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop); }
            if (world.Bowl is { } bowl) { var sp = Sprites.Bowl(bowl.Food, s); var (x, y) = sp.DevicePosition(bowl.X, bowl.Y, s); full.Blit(sp.Pixels, sp.Width, sp.Height, x, y); }
            foreach (var p in world.Particles) { var sp = Sprites.Particle(p, s); var (x, y) = sp.DevicePosition(p.X, p.Y, s); full.Blit(sp.Pixels, sp.Width, sp.Height, x, y); }
            File.WriteAllBytes(Path.Combine(dir, $"g{saved++:000}.png"), Png.Encode(full.Px, pw, ph));
            if (saved % 15 == 0) Console.WriteLine($"t={i / 60.0:0}s bowl={world.Bowl?.Food:0.00} " + string.Join("  ", world.Cats.Select(c => $"{c.State}({c.X:0})")));
        }
    }

    /// <summary>
    /// Two AI cats walk to the bowl and eat from both sides, drawn 3× (1080 × 600 px, 30 fps) as e<nnn>.png.
    /// Also writes bowl.png (the bowl at device scale 2) and bowl.txt (where its centre and floor are in that image).
    /// </summary>
    public static void WriteEat(string dir, string packFile)
    {
        const double s = 3;
        const int w = 360, h = 200, floor = 180;
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "e*.png")) File.Delete(f);
        var pack = ModelPack.LoadZip(packFile);
        var world = new CatWorld(seed: 5, clock: () => new DateTime(2026, 12, 20, 12, 0, 0));
        world.Models.Add(pack);
        world.SetScreens([new ScreenArea(0, new RectD(0, 0, w, h), new RectD(0, 0, w, floor))]);
        var orange = new CatProfile { Name = CatProfile.Names[0], Model = pack.Id };
        pack.ApplyOwnColors(orange);
        var white = orange.Clone();
        CatProfile.Presets[2].Apply(white);
        white.CollarOn = false;
        var a = world.AddCat(orange, x: 30);
        var b = world.AddCat(white.Sanitized(), x: 330);
        foreach (var c in world.Cats) { c.Needs.Food = 0; c.Needs.Energy = 90; }
        world.Feed(180);

        int pw = (int)(w * s), ph = (int)(h * s), floorPx = (int)(floor * s);
        var full = new Sheet(pw, ph);
        int saved = 0;
        using var log = new StreamWriter(Path.Combine(dir, "eat-events.jsonl"));
        for (int i = 0; i < 10 * 60; i++)
        {
            world.Step(1 / 60.0);
            if (i % 2 != 0) continue;
            for (int y = 0; y < floorPx; y++)
            {
                double k = (double)y / floorPx;
                full.Fill(0, y, pw, y + 1, 0xFF000000 | (uint)(250 - 10 * k) << 16 | (uint)(244 - 12 * k) << 8 | (uint)(236 - 16 * k));
            }
            full.Fill(0, floorPx, pw, ph, 0xFFC9A27Eu);
            full.Fill(0, floorPx, pw, floorPx + 4, 0xFFA97F5Bu);
            foreach (var c in world.Cats) { var f = c.Render(s); full.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop); }
            // The bowl goes in front of the cats, so a lowered head dips into it.
            if (world.Bowl is { } bowl) { var sp = Sprites.Bowl(bowl.Food, s); var (x, y) = sp.DevicePosition(bowl.X, bowl.Y, s); full.Blit(sp.Pixels, sp.Width, sp.Height, x, y); }
            foreach (var p in world.Particles) { var sp = Sprites.Particle(p, s); var (x, y) = sp.DevicePosition(p.X, p.Y, s); full.Blit(sp.Pixels, sp.Width, sp.Height, x, y); }
            Log(world, log, saved);
            File.WriteAllBytes(Path.Combine(dir, $"e{saved++:000}.png"), Png.Encode(full.Px, pw, ph));
            if (saved % 30 == 0) Console.WriteLine($"t={i / 60.0:0.0}s " + string.Join("  ", world.Cats.Select(c => $"{c.Profile.Name}:{c.State}({c.X:0}) food={c.Needs.Food:0}")) + $" bowl={world.Bowl?.Food:0.00}");
        }
        // Cat voices for the clip's sound track (the engine's own synthesised meow and purr).
        File.WriteAllBytes(Path.Combine(dir, "meow.wav"), SoundSynth.Meow(1));
        File.WriteAllBytes(Path.Combine(dir, "meow-small.wav"), SoundSynth.Meow(1.25));
        File.WriteAllBytes(Path.Combine(dir, "purr.wav"), SoundSynth.PurrLoop());
        var one = Sprites.Bowl(1, 2);
        File.WriteAllBytes(Path.Combine(dir, "bowl.png"), Png.Encode(one.Pixels, one.Width, one.Height));
        var (ox, oy) = one.DevicePosition(0, 0, 2);
        File.WriteAllText(Path.Combine(dir, "bowl.txt"), $"{-ox} {-oy} {pack.EatReach()}");
        Console.WriteLine($"{saved} frames {pw}x{ph}, eat reach {pack.EatReach()} cell px, in {Path.GetFullPath(dir)}");
    }
}
