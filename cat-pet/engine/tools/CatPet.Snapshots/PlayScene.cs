// A scripted scene with cat furniture, toys and the feather wand, saved as numbered PNG frames (for a preview GIF).
// Usage: dotnet run --project tools/CatPet.Snapshots -- --play <outDir> [model.auracat]
using CatPet.Engine;

static class PlayScene
{
    const int W = 1280, H = 720, Floor = 672;

    public static void Write(string dir, string? modelFile)
    {
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "f*.png")) File.Delete(f);
        var world = new CatWorld(seed: 4, clock: () => new DateTime(2026, 12, 20, 14, 0, 0));
        world.SetScreens([new ScreenArea(0, new RectD(0, 0, W, H), new RectD(0, 0, W, Floor))]);
        var tree = world.AddDecor(DecorKind.CatTree, 170)!;
        var bed = world.AddDecor(DecorKind.Bed, 420)!;
        var box = world.AddDecor(DecorKind.Box, 640)!;
        var post = world.AddDecor(DecorKind.Scratcher, 840)!;
        var grass = world.AddDecor(DecorKind.CatGrass, 1180)!;

        var moji = world.AddCat(new CatProfile(), x: 330);
        var mali = world.AddCat(CatProfile.DefaultMali(), x: 560);
        var third = new CatProfile { Name = CatProfile.Names[2], Base = "#f0a04b", Second = "#b86a2a" };
        if (modelFile is not null && File.Exists(modelFile))
        {
            var pack = ModelPack.LoadZip(modelFile);
            world.Models.Add(pack);
            third = new CatProfile { Name = CatProfile.Names[0], Model = pack.Id };
        }
        var c3 = world.AddCat(third, x: 980);
        var c4 = world.AddCat(new CatProfile { Name = CatProfile.Names[3], Base = "#3a3440", Second = "#26212b", Pattern = "solid", Play = 1 }, x: 1100);
        foreach (var c in world.Cats) { c.Needs.Energy = 90; c.Needs.Fun = 30; }

        world.GoToSpot(moji, tree, tree.Spans[2].Id, CatState.Loaf);
        world.GoToSpot(mali, box, null, CatState.Sit);
        world.GoToSpot(c3, post, null, CatState.Scratch);
        world.GoToSpot(c4, grass, null, CatState.Nibble);

        var full = new Sheet(W, H);
        int frame = 0, saved = 0;
        const double fps = 60;
        for (int i = 0; i < 19 * fps; i++)
        {
            double t = i / fps;
            // 0-7 s furniture, 7-12 s ball and toy mouse, 12-19 s the feather wand.
            if (i == (int)(7 * fps)) { world.AddToy(ToyKind.Ball, 1000); world.Force(c4, CatState.Idle); }
            if (i == (int)(8 * fps)) { world.AddToy(ToyKind.Mouse, 760); world.Force(c3, CatState.Play); }
            if (i == (int)(12 * fps)) { world.ClearToys(); world.ToggleWand(); }
            double cx = 1000 + Math.Sin(t * 1.6) * 170, cy = Floor - 170 + Math.Sin(t * 3.1) * 70;
            world.SetCursor(cx, cy, t >= 12);
            foreach (var c in world.Cats) c.Needs.Energy = Math.Max(c.Needs.Energy, 80);
            if (t < 7 && c3.State != CatState.Scratch && c3.State != CatState.GoTo && !c3.IsAirborne) world.GoToSpot(c3, post, null, CatState.Scratch);
            if (t < 7 && c4.State != CatState.Nibble && c4.State != CatState.GoTo && !c4.IsAirborne) world.GoToSpot(c4, grass, null, CatState.Nibble);
            if (t < 12 && moji.State is not (CatState.GoTo or CatState.Loaf) && !moji.IsAirborne && moji.PlatformId != tree.Spans[2].Id)
                world.GoToSpot(moji, tree, tree.Spans[2].Id, CatState.Loaf);
            if (t < 12 && moji.PlatformId == tree.Spans[2].Id && moji.State != CatState.Loaf) world.Force(moji, CatState.Loaf);
            if (t < 12 && mali.InBox == box && mali.State is not (CatState.Sit or CatState.Loaf or CatState.Groom)) world.Force(mali, CatState.Sit);
            if (t is > 7 and < 12 && c3.State is not CatState.Play && !c3.IsAirborne) world.Force(c3, CatState.Play);
            if (t is > 7 and < 12 && c4.State is not CatState.Play && !c4.IsAirborne) world.Force(c4, CatState.Play);
            world.Step(1 / fps);
            frame++;
            if (i % 5 != 0) continue;
            full.Clear(0xFFDDEBF7);
            full.Fill(0, Floor, W, H, 0xFF3C4150);
            full.Fill(0, Floor, W, Floor + 2, 0xFF5A6070);
            void Put(Sprite? s, double x, double y) { if (s is null) return; var (px, py) = s.DevicePosition(x, y, 1); full.Blit(s.Pixels, s.Width, s.Height, px, py); }
            foreach (var d in world.Furniture) Put(Sprites.DecorBack(d, 1, world.Time), d.X, d.Y);
            foreach (var toy in world.Toys) Put(Sprites.Toy(toy), toy.X, toy.Y);
            foreach (var c in world.Cats)
            {
                var f = c.Render();
                if (c.InBox is { } b) f.Draw(Sprites.DecorFront(b)!, b.X, b.Y);
                full.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop);
            }
            if (world.Wand is { On: true, Visible: true } wand) Put(Sprites.Wand(wand), wand.AnchorX, wand.AnchorY);
            foreach (var p in world.Particles) Put(Sprites.Particle(p), p.X, p.Y);
            full.Save(Path.Combine(dir, $"f{saved++:000}.png"));
            if (saved % 12 == 0)
                Console.WriteLine($"t={t:0.0}s  " + string.Join("  ", world.Cats.Select(c => $"{c.Profile.Name}:{c.State}{(c.PlatformId is { } id ? "@" + id : "")}{(c.InBox is not null ? "@box" : "")}({c.X:0},{c.Y:0})")) + $"  hits={world.WandHits}");
        }
        Console.WriteLine($"{saved} frames in {Path.GetFullPath(dir)}");
    }
}
