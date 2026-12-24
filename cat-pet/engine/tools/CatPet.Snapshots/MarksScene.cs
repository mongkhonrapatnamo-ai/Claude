// A home screen with things of many forms on it: what is found of them, and snow and cats on them.
// Usage: dotnet run --project tools/CatPet.Snapshots -- --marks-scene <out.png> <wallpaper.png> <pixels per dp> <pack.auracat>
// Three screens side by side: the outlines that were found, soft snow, pixel snow. The home screen is made up.
using CatPet.Engine;

static class MarksScene
{
    const double W = 411, High = 891, Floor = High - 48;

    public static void Write(string file, string wallpaper, double s, string packFile)
    {
        int pw = (int)Math.Round(W * s), ph = (int)Math.Round(High * s);
        var front = Screen(pw, ph, s);
        var cut = new HomeCutout(On(front, new Rgb(20, 30, 60)), On(front, new Rgb(120, 160, 200)), pw, ph, s, 30, 48);
        var marks = cut.Found;
        var pic = PngReader.Decode(File.ReadAllBytes(wallpaper));
        double k = Math.Max(pw / (double)pic.Width, ph / (double)pic.Height), ox = (pic.Width - pw / k) / 2, oy = (pic.Height - ph / k) / 2;
        var pack = ModelPack.LoadZip(packFile);
        var all = new Sheet(pw * 3 + 40, ph);
        for (int part = 0; part < 3; part++)
        {
            var sheet = new Sheet(pw, ph);
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++) sheet.Px[y * pw + x] = 0xFF000000u | pic.Pixels[Math.Min(pic.Height - 1, (int)(oy + y / k)) * pic.Width + Math.Min(pic.Width - 1, (int)(ox + x / k))];
            void Put(Sprite? sp, double x, double y) { if (sp is null) return; var (px, py) = sp.DevicePosition(x, y, s); sheet.Blit(sp.Pixels, sp.Width, sp.Height, px, py); }
            CatWorld New(SnowCaps caps)
            {
                var w = new CatWorld(5, () => new DateTime(2026, 12, 24, 20, 0, 0)) { Scale = .8, KeepInView = true, Climbs = true, FollowCursor = false, SeasonFurniture = false };
                w.Models.Add(pack);
                w.SetScreens([new ScreenArea(0, new RectD(0, 0, W, High), new RectD(0, 0, W, Floor))]);
                w.Snow.Style = part == 2 ? SnowStyle.Pixel : SnowStyle.Soft; w.Snow.Caps = caps; w.Snow.Settled = true; w.Snow.On = true;
                w.SetSurfaces(marks.Select((m, i) => m.ToSurface("m" + i)));
                w.Snow.Lay();
                return w;
            }
            CatWorld behind = New(SnowCaps.Behind), over = New(SnowCaps.Front);
            behind.Step(1 / 60.0);
            if (part > 0)
            {
                int n = 0;
                foreach (int i in Enumerable.Range(0, marks.Count).Where(i => marks[i].Width > 90).Take(3))
                {
                    var c = over.AddCat(Desk.Moji(pack, p => { if (n > 0) CatProfile.Presets[n + 1].Apply(p); }), 100);
                    over.Place(c, (marks[i].X0 + marks[i].X1) / 2, "m" + i, n++ % 2 == 0 ? CatState.Sit : CatState.Loaf);
                    if (n == 3) break;
                }
                for (int i = 0; i < 30; i++) over.Step(1 / 30.0);
                foreach (var b in behind.Snow.Banks) Put(Sprites.Snow(b, s), b.X, b.Y);
            }
            sheet.Blit(front, pw, ph, 0, 0);
            if (part > 0)
            {
                foreach (var b in over.Snow.Banks) Put(Sprites.Snow(b, s), b.X, b.Y);
                foreach (var c in over.Cats) { var f = c.Render(s); sheet.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop); }
            }
            else
            {
                var p = new Painter(sheet.Px, pw, ph); p.SetTransform(0, 0, 0, s); p.LineWidth = 2.4;
                foreach (var m in marks)
                {
                    List<(double, double)> top = [], low = [];
                    for (int i = 0; i < m.Top.Count; i++) { top.Add((m.X0 + i * m.Step, m.Top[i])); if (m.Low is { } l) low.Add((m.X0 + i * m.Step, l[i])); }
                    if (low.Count > 0) { low.Insert(0, top[0]); low.Add(top[^1]); p.StrokePolyline(low, new Rgb(255, 170, 60)); }
                    p.StrokePolyline(top, new Rgb(90, 240, 150));
                }
            }
            all.Blit(sheet.Px, pw, ph, part * (pw + 20), 0);
        }
        File.WriteAllBytes(file, Png.Encode(all.Px, pw * 3 + 40, ph));
        Console.WriteLine($"{marks.Count} marks: " + string.Join("; ", marks.Select(m => $"{m.X0:0}-{m.X1:0} at {m.Y0:0}")));
    }

    static uint[] On(uint[] front, Rgb c)
    {
        uint r = (uint)c.R, g = (uint)c.G, b = (uint)c.B;
        return [.. front.Select(f =>
        {
            uint ia = 255 - (f >> 24);
            return 0xFF000000u | Math.Min(255, (f >> 16 & 255) + r * ia / 255) << 16 | Math.Min(255, (f >> 8 & 255) + g * ia / 255) << 8 | Math.Min(255, (f & 255) + b * ia / 255);
        })];
    }

    static List<(double X, double Y)> Box(double x0, double y0, double x1, double y1, double r) =>
        [.. Painter.ArcPoints(x1 - r, y0 + r, r, -Math.PI / 2, 0, 8), .. Painter.ArcPoints(x1 - r, y1 - r, r, 0, Math.PI / 2, 8),
         .. Painter.ArcPoints(x0 + r, y1 - r, r, Math.PI / 2, Math.PI, 8), .. Painter.ArcPoints(x0 + r, y0 + r, r, Math.PI, Math.PI * 1.5, 8)];

    static uint[] Screen(int pw, int ph, double s)
    {
        var px = new uint[pw * ph]; var p = new Painter(px, pw, ph); p.SetTransform(0, 0, 0, s);
        var white = new Rgb(255, 255, 255);
        void Word(double cx, double y, int n) { p.LineWidth = 1.4; for (int i = 0; i < n; i++) { double x = cx + (i - n / 2.0) * 6.6; p.StrokeLine(x, y, x, y + 8, white); if (i % 3 != 1) p.StrokeLine(x, y + i % 2 * 4, x + 4, y + i % 2 * 4, white); } }
        // A clock without a frame: 10:25.
        int[] shown = [1, 0, 2, 5]; string[] bars = ["1110111", "0010010", "1011101", "1011011", "0111010", "1101011"];
        for (int i = 0; i < 4; i++)
        {
            double x = 34 + i * 42 + (i > 1 ? 20 : 0), y = 74, w = 26, h = 26; var on = bars[shown[i]];
            (double, double, double, double)[] at = [(x, y, x + w, y), (x, y, x, y + h), (x + w, y, x + w, y + h), (x, y + h, x + w, y + h), (x, y + h, x, y + 2 * h), (x + w, y + h, x + w, y + 2 * h), (x, y + 2 * h, x + w, y + 2 * h)];
            p.LineWidth = 7;
            for (int j = 0; j < 7; j++) if (on[j] == '1') p.StrokeLine(at[j].Item1, at[j].Item2, at[j].Item3, at[j].Item4, white);
        }
        p.FillCircle(125, 92, 4, white); p.FillCircle(125, 112, 4, white);
        // A round widget, and a pane of glass with the weather.
        p.FillCircle(320, 108, 54, new Rgb(246, 236, 220)); p.FillCircle(320, 108, 18, new Rgb(226, 110, 90)); p.LineWidth = 2; for (int i = 0; i < 3; i++) p.StrokeArc(320, 108, 28 + i * 8, 0, 6.28, new Rgb(214, 196, 170));
        p.FillPolygon(Box(24, 196, 387, 276, 26), white, .24); p.FillCircle(66, 236, 17, new Rgb(255, 206, 84)); p.LineWidth = 4; for (int i = 0; i < 2; i++) p.StrokeArc(120 + i * 24, 234, 9, 0, 6.28, white); Word(300, 230, 14);
        // Icons, one with a small sign on it, and figures without a frame.
        double X(int c) => 411 / 2.0 + (c - 1.5) * 92;
        void Icon(double cx, double y, Rgb a, Rgb b, bool sign = false) { p.FillPolygon(Box(cx - 29, y, cx + 29, y + 58, 20), a); p.FillCircle(cx, y + 29, 14, b); if (sign) p.FillCircle(cx + 26, y + 4, 11, new Rgb(240, 84, 54)); Word(cx, y + 68, 7); }
        Icon(X(0), 312, new(74, 144, 226), white); Icon(X(1), 312, new(90, 200, 120), new(30, 90, 60), true); Icon(X(2), 312, new(250, 176, 60), new(160, 80, 20)); Icon(X(3), 312, new(160, 110, 220), white);
        // A heart, a cat's head, a star, a cloud.
        double hx = X(0), hy = 424;
        p.FillPolygon([.. Enumerable.Range(0, 41).Select(i => i * 6.2832 / 40).Select(t => (hx + 1.85 * 16 * Math.Pow(Math.Sin(t), 3), hy + 30 - 1.85 * (13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t))))], new Rgb(240, 96, 130)); Word(hx, hy + 70, 6);
        double cx0 = X(1); p.FillPolygon([(cx0 - 30, 420), (cx0 - 8, 438), (cx0 + 8, 438), (cx0 + 30, 420), (cx0 + 31, 460), (cx0, 484), (cx0 - 31, 460)], new Rgb(70, 74, 96)); p.FillCircle(cx0 - 12, 456, 5, new Rgb(250, 214, 90)); p.FillCircle(cx0 + 12, 456, 5, new Rgb(250, 214, 90)); Word(cx0, 494, 5);
        double sx = X(2); p.FillPolygon([.. Enumerable.Range(0, 10).Select(i => (sx + (i % 2 == 0 ? 33 : 15) * Math.Sin(i * Math.PI / 5), 454 - (i % 2 == 0 ? 33 : 15) * Math.Cos(i * Math.PI / 5)))], new Rgb(255, 214, 92)); Word(sx, 494, 6);
        double lx = X(3); p.FillCircle(lx - 14, 458, 16, white); p.FillCircle(lx + 8, 450, 22, white); p.FillCircle(lx + 24, 462, 12, white); p.FillPolygon(Box(lx - 28, 456, lx + 34, 475, 9), white); Word(lx, 494, 8);
        // A bar to search in, a leaning note, and a wide widget with a bow for an upper edge.
        p.FillPolygon(Box(24, 532, 387, 582, 25), new Rgb(238, 242, 250), .96); p.FillCircle(52, 557, 10, new Rgb(232, 90, 74)); p.LineWidth = 2; p.StrokeLine(80, 557, 160, 557, new Rgb(130, 140, 160));
        p.FillPolygon([(40, 640), (150, 614), (168, 690), (58, 716)], new Rgb(255, 236, 150)); p.LineWidth = 2; for (int i = 0; i < 3; i++) p.StrokeLine(66 + i * 4, 652 + i * 16, 136 + i * 4, 636 + i * 16, new Rgb(150, 130, 70));
        List<(double, double)> bow = [(210, 712), (210, 660)]; for (int i = 0; i <= 20; i++) bow.Add((210 + i * 8.8, 660 - 40 * Math.Sin(i * Math.PI / 20))); bow.Add((386, 712));
        p.FillPolygon(bow, new Rgb(66, 92, 160)); Word(300, 676, 12);
        for (int c = 0; c < 4; c++) Icon(X(c), High - 48 - 86, c switch { 0 => new(60, 190, 110), 1 => new(66, 133, 244), 2 => new(240, 240, 244), _ => new(230, 70, 80) }, c == 2 ? new(90, 100, 120) : white);
        return px;
    }
}
