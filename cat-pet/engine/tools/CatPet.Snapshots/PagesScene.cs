// Two pages of a phone's home screen side by side, as the phone app sees them, and the cats over another app.
// Usage: dotnet run --project tools/CatPet.Snapshots -- --pages-scene <outDir> <wallpaper.png> <pixels per dp> <pack.auracat> <pixel-pack.auracat> [seed of page 1] [seed of page 2]
// Writes page1.png, page2.png and app.png. The home screens and the app are made up (FakeHome.cs).
using CatPet.Engine;
using CatPet.Engine.Tests;

static class PagesScene
{
    const double W = 411, High = 891, Floor = High - 48;

    public static void Write(string dir, string wallpaper, double s, string packFile, string pixelFile, int seed, int second)
    {
        Directory.CreateDirectory(dir);
        int pw = (int)Math.Round(W * s), ph = (int)Math.Round(High * s);
        var pic = PngReader.Decode(File.ReadAllBytes(wallpaper));
        double k = Math.Max(pw / (double)pic.Width, ph / (double)pic.Height), ox = (pic.Width - pw / k) / 2, oy = (pic.Height - ph / k) / 2;
        var paper = new uint[pw * ph];
        for (int y = 0; y < ph; y++)
            for (int x = 0; x < pw; x++) paper[y * pw + x] = 0xFF000000u | pic.Pixels[Math.Min(pic.Height - 1, (int)(oy + y / k)) * pic.Width + Math.Min(pic.Width - 1, (int)(ox + x / k))];
        FakeHome[] pages = [new(seed, 4, pw, ph, true, (uint[])paper.Clone()), new(second, 4, pw, ph, true, (uint[])paper.Clone())];
        // The lowest row is the same on every page.
        int dockFrom = (int)((High - 48 - 88 - 24) * s);
        Array.Copy(pages[0].Front, dockFrom * pw, pages[1].Front, dockFrom * pw, (ph - dockFrom) * pw);
        IEnumerable<RectD> Spots(int page) => pages[page].Icons.Select(i => i.Box).Where(b => b.Y0 < dockFrom).Concat(pages[0].Icons.Select(i => i.Box).Where(b => b.Y0 >= dockFrom)).Concat(pages[page].Bars);

        ModelPack smooth = ModelPack.LoadZip(packFile), pixel = ModelPack.LoadZip(pixelFile);
        CatWorld New(int of, double wide)
        {
            var w = new CatWorld(of, () => new DateTime(2026, 12, 24, 20, 0, 0)) { Scale = .8, KeepInView = true, Climbs = true, FollowCursor = false, SeasonFurniture = false };
            w.Models.Add(smooth); w.Models.Add(pixel);
            w.SetScreens([new ScreenArea(0, new RectD(0, 0, wide, High), new RectD(0, 0, wide, Floor))]);
            return w;
        }
        CatProfile Look(ModelPack pack, int preset) => Desk.Moji(pack, p => { if (preset > 0) CatProfile.Presets[preset].Apply(p); });
        List<Surface> Tops(double wider) => [.. Enumerable.Range(0, 2).SelectMany(p => Spots(p).Select((b, i) => new Surface($"p{p}:{i}", SurfaceKind.Widget, p * W + b.X0 / s - wider, p * W + b.X1 / s + wider, b.Y0 / s)))];

        // ------------------------------------------------------------------ the home screen
        var behind = New(3, 2 * W);
        behind.Snow.Style = SnowStyle.Soft; behind.Snow.Caps = SnowCaps.Behind; behind.Snow.Settled = true;
        behind.SetSurfaces(Tops(4)); behind.Snow.On = true; behind.Snow.Lay();
        for (int i = 0; i < 20 * 30; i++) behind.Step(1 / 30.0);

        CatWorld home; Cat climber, walker;
        for (int of = 1; ; of++)
        {
            home = New(of, 2 * W);
            home.Snow.Style = SnowStyle.Soft; home.Snow.Caps = SnowCaps.Front; home.Snow.Settled = true;
            home.SetSurfaces(Tops(3)); home.Season = Season.Christmas; home.Snow.Lay();
            home.AddDecor(DecorKind.XmasTree, .8 * W, "tree"); home.AddDecor(DecorKind.Gift, .46 * W, "gift");
            var bar = pages[0].Bars[^1]; int at = Spots(0).ToList().IndexOf(bar);
            var a = home.AddCat(Look(smooth, 0), 90); var b = home.AddCat(Look(smooth, 2), 190);
            walker = home.AddCat(Look(smooth, 5), W - 60); climber = home.AddCat(Look(pixel, 0), 1.62 * W);
            home.Place(a, (bar.X0 + 70) / s, "p0:" + at, CatState.Sit);
            var icon = pages[0].Icons[1].Box; home.Place(b, (icon.X0 + icon.X1) / 2 / s, "p0:1", CatState.Loaf);
            home.Place(climber, 1.62 * W, null, CatState.Sit); home.Place(walker, W - 60, null, CatState.Sit);
            home.ClimbsUp = true;
            home.Force(climber, CatState.Climb);
            bool good = false;
            for (int i = 0; i < 40 * 30 && !good; i++)
            {
                foreach (var c in home.Cats) { c.Needs.Energy = 90; c.Needs.Food = 90; }
                if (a.State != CatState.Sit) home.Force(a, CatState.Sit); if (b.State != CatState.Loaf) home.Force(b, CatState.Loaf);
                if (walker.State != CatState.Walk) home.Force(walker, CatState.Walk);
                home.Step(1 / 30.0);
                good = climber.IsOnWall && climber.Y is > 560 and < 640 && climber.X > W + 60 && Math.Abs(walker.X - W) < 6 && walker.Facing > 0;
            }
            if (good) break;
            if (of > 3000) throw new InvalidOperationException("no such moment");
        }
        for (int page = 0; page < 2; page++)
        {
            var sheet = new Sheet(pw, ph);
            double left = page * W;
            for (int i = 0; i < pw * ph; i++) sheet.Px[i] = 0xFF000000u | pages[page].Back[i];
            void Put(Sprite? sp, double x, double y) { if (sp is null) return; var (px, py) = sp.DevicePosition(x - left, y, s); sheet.Blit(sp.Pixels, sp.Width, sp.Height, px, py); }
            var flakes = new uint[pw * ph];
            behind.Snow.DrawFlakes(flakes, pw, ph, left, 0, s); sheet.Blit(flakes, pw, ph, 0, 0);
            foreach (var d in home.Furniture) Put(Sprites.DecorBack(d, s, home.Time), d.X, d.Y);
            foreach (var b in home.Snow.Banks) if (b.IsGround) Put(Sprites.Snow(b, s), b.X, b.Y);
            Under(sheet, s);
            foreach (var b in behind.Snow.Banks) if (!b.IsGround) Put(Sprites.Snow(b, s), b.X, b.Y);
            sheet.Blit(pages[page].Front, pw, ph, 0, 0);
            foreach (var b in home.Snow.Banks) if (!b.IsGround) Put(Sprites.Snow(b, s), b.X, b.Y);
            Cats(sheet, home, left, s);
            sheet.Save(Path.Combine(dir, $"page{page + 1}.png"));
        }

        // ------------------------------------------------------------------ another app
        CatWorld app;
        for (int of = 1; ; of++)
        {
            app = New(of, W);
            app.SeasonOutfits = true; app.Season = Season.Christmas; app.Snow.On = false;
            app.SetWalls([new ClimbWall("edge0", 0, 24, Floor, 1), new ClimbWall("edge1", W, 24, Floor, -1)]);
            var a = app.AddCat(Look(pixel, 0), W - 70); var b = app.AddCat(Look(smooth, 0), 150); var c = app.AddCat(Look(smooth, 5), 90);
            app.Place(a, W - 70, null, CatState.Sit); app.Place(b, 150, null, CatState.Sit); app.Place(c, 80, null, CatState.Sit);
            app.Force(a, CatState.Climb); app.ClimbsUp = true; app.Force(b, CatState.Climb);
            bool good = false;
            for (int i = 0; i < 30 * 30 && !good; i++)
            {
                foreach (var q in app.Cats) { q.Needs.Energy = 90; q.Needs.Food = 90; }
                if (c.State != CatState.Sit) app.Force(c, CatState.Sit);
                app.Step(1 / 30.0);
                good = a.Wall is { Wall: "edge1" } && a.Y is > 330 and < 470 && b.Wall is { Wall: null } && b.Y is > 520 and < 700 && b.X is > 150 and < 260;
            }
            if (good) break;
            if (of > 5000) throw new InvalidOperationException("no such moment");
        }
        var over = new Sheet(pw, ph);
        App(over, s);
        Cats(over, app, 0, s);
        over.Save(Path.Combine(dir, "app.png"));
    }

    static void Cats(Sheet to, CatWorld w, double left, double s)
    {
        foreach (var c in w.Cats) { var f = c.Render(s); to.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft - (int)Math.Round(left * s), f.DeviceTop); }
    }

    static void Under(Sheet to, double s)
    {
        (double At, Rgb C)[] shades = [(0, new Rgb(205, 220, 244)), (.4, new Rgb(158, 182, 222)), (1, new Rgb(126, 153, 204))];
        for (int y = (int)Math.Round(Floor * s); y < to.H; y++)
        {
            double u = (y - Floor * s) / (to.H - Floor * s); int k = u < .4 ? 0 : 1; double f = (u - shades[k].At) / (shades[k + 1].At - shades[k].At);
            uint L(double a, double b) => (uint)(a + (b - a) * f);
            to.Fill(0, y, to.W, y + 1, 0xFF000000u | L(shades[k].C.R, shades[k + 1].C.R) << 16 | L(shades[k].C.G, shades[k + 1].C.G) << 8 | L(shades[k].C.B, shades[k + 1].C.B));
        }
    }

    /// <summary>A made-up app: a picture with words below it, and remarks of others.</summary>
    static void App(Sheet to, double s)
    {
        var px = new uint[to.W * to.H];
        Array.Fill(px, 0xFFF7F8FBu);
        var p = new Painter(px, to.W, to.H); p.SetTransform(0, 0, 0, s);
        Rgb C(uint c) => new(c >> 16 & 255, c >> 8 & 255, c & 255);
        void Box(double x0, double y0, double x1, double y1, double r, uint c)
        {
            var pts = new List<(double, double)>();
            pts.AddRange(Painter.ArcPoints(x1 - r, y0 + r, r, -Math.PI / 2, 0, 8)); pts.AddRange(Painter.ArcPoints(x1 - r, y1 - r, r, 0, Math.PI / 2, 8));
            pts.AddRange(Painter.ArcPoints(x0 + r, y1 - r, r, Math.PI / 2, Math.PI, 8)); pts.AddRange(Painter.ArcPoints(x0 + r, y0 + r, r, Math.PI, Math.PI * 1.5, 8));
            p.FillPolygon(pts, C(c));
        }
        Box(-9, -9, W + 9, 80, 4, 0xFFFFFF); Box(16, 40, 150, 58, 9, 0x2B3A67); Box(W - 52, 36, W - 26, 62, 13, 0xD9DFEC);
        // The picture.
        Box(0, 80, W, 330, .1, 0xBFE0F6); p.FillCircle(320, 135, 26, C(0xFFE7A3));
        p.FillEllipse(90, 345, 190, 96, C(0x8CC49A)); p.FillEllipse(330, 350, 200, 78, C(0x6FB083));
        Box(0, 330, W, 460, .1, 0xF7F8FB);
        Box(16, 350, 300, 364, 7, 0x3A4256); Box(16, 374, 210, 385, 5, 0xAEB6C6);
        for (int i = 0; i < 4; i++) Box(16 + i * 92, 402, 94 + i * 92, 432, 15, 0xE6EAF3);
        for (int i = 0; i < 5; i++)
        {
            double y = 462 + i * 66;
            p.FillCircle(36, y + 18, 18, C(new[] { 0xF2B8B5u, 0xB9D7F5u, 0xCDE7C2u, 0xF6DDA6u, 0xD9C7F2u }[i]));
            Box(66, y + 4, 150, y + 13, 4, 0x5B647A); Box(66, y + 20, 330 - i % 3 * 46, y + 29, 4, 0xC3CAD8); Box(66, y + 35, 250 - i % 2 * 60, y + 44, 4, 0xC3CAD8);
        }
        Box(16, 794, W - 16, 830, 18, 0xE6EAF3); Box(34, 807, 170, 817, 5, 0xB4BCCB);
        Box(0, Floor, W, High, .1, 0xFFFFFF);
        p.LineWidth = 2; var ink = C(0x5B647A);
        for (int i = -1; i <= 1; i++) p.StrokeLine(92 + i * 6, High - 31, 92 + i * 6, High - 17, ink);
        p.StrokeArc(205, High - 24, 8, 0, 6.28, ink); p.StrokePolyline([(324, High - 32), (316, High - 24), (324, High - 16)], ink);
        for (int i = 0; i < px.Length; i++) to.Px[i] = 0xFF000000u | px[i];
    }
}
