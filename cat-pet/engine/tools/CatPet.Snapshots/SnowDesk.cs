// A whole desktop with the Christmas theme on, on a wallpaper: how the snow looks at the size people see it.
// Usage: dotnet run --project tools/CatPet.Snapshots -- --snow-desk <out.png> <wallpaper.png> <scale> <pack.auracat> [amount]
using CatPet.Engine;

static class SnowDesk
{
    public static void Write(string file, string wallpaper, double s, string packFile, int amount)
    {
        var pic = PngReader.Decode(File.ReadAllBytes(wallpaper)); int bw = pic.Width, bh = pic.Height; var bg = pic.Pixels;
        var pack = ModelPack.LoadZip(packFile);
        double W = bw / s, H = bh / s, floor = H - 48;
        var w = new CatWorld(11, () => new DateTime(2026, 12, 24, 20, 0, 0));
        w.Models.Add(pack);
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, W, H), new RectD(0, 0, W, floor))]);
        Surface[] windows = [new("a", SurfaceKind.Window, W * .08, W * .47, H * .3), new("b", SurfaceKind.Window, W * .55, W * .9, H * .47)];
        w.SetSurfaces(windows);
        CatProfile Look(int preset) => Desk.Moji(pack, p => { if (preset > 0) CatProfile.Presets[preset].Apply(p); });
        var cats = new[] { w.AddCat(Look(0), W * .3), w.AddCat(Look(2), W * .62), w.AddCat(Look(7), W * .25), w.AddCat(Look(5), W * .8) };
        w.Snow.Amount = amount;
        w.Season = Season.Christmas;
        w.Snow.Lay();
        w.Place(cats[2], W * .3, "a", CatState.Loaf);
        w.Place(cats[3], W * .74, "b", CatState.Sit);
        for (int i = 0; i < 20 * 30; i++)
        {
            foreach (var c in cats) { c.Needs.Energy = 90; c.Needs.Food = 90; }
            if (i < 16 * 30) { w.Force(cats[0], CatState.Sit); w.Force(cats[1], CatState.Sit); }
            else if (i == 16 * 30) { w.Force(cats[0], CatState.Walk); cats[0].Data.Tx = W * .42; w.Force(cats[1], CatState.Snow); }
            w.Force(cats[2], CatState.Loaf); w.Force(cats[3], CatState.Sit);
            w.Step(1 / 30.0);
        }
        var sheet = new Sheet(bw, bh);
        for (int y = 0; y < bh; y++) for (int x = 0; x < bw; x++) sheet.Px[y * bw + x] = 0xFF000000u | bg[y * bw + x] & 0xFFFFFF;
        void Fill(double x0, double y0, double x1, double y1, uint c) => sheet.Fill((int)Math.Round(x0 * s), (int)Math.Round(y0 * s), (int)Math.Round(x1 * s), (int)Math.Round(y1 * s), c);
        foreach (var win in windows)
        {
            double y1 = Math.Min(floor - 90, win.Y + H * .34);
            Fill(win.X0, win.Y, win.X1, y1, 0xFF4A5C8Cu); Fill(win.X0 + 1, win.Y + 1, win.X1 - 1, y1 - 1, 0xFF18203Au); Fill(win.X0 + 1, win.Y + 1, win.X1 - 1, win.Y + 32, 0xFF26325Au);
            for (int i = 0; i < 5; i++) Fill(win.X0 + 24, win.Y + 56 + i * 30, win.X0 + 24 + (win.X1 - win.X0) * (.8 - .13 * (i * 7 % 4)), win.Y + 66 + i * 30, 0xFF34426Eu);
        }
        Fill(0, floor, W, H, 0xFF141A2Eu); Fill(0, floor, W, floor + 1, 0xFF3C4A70u);
        for (int i = 0; i < 5; i++) Fill(W / 2 - 110 + i * 46, floor + 10, W / 2 - 82 + i * 46, floor + 38, new[] { 0xFF6E9EE6u, 0xFF1E8C82u, 0xFFECBC54u, 0xFF7CC896u, 0xFFD6789Eu }[i]);
        Desk.Draw(sheet, w, s);
        sheet.Save(file);
        Console.WriteLine($"{file}: {bw} x {bh}, {w.Snow.Flakes.Count} flakes");
    }
}
