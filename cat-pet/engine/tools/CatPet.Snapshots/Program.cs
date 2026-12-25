// Renders contact sheets of the C# cat engine so they can be compared with the browser prototype.
// Usage: dotnet run --project tools/CatPet.Snapshots -- [outDir]
using CatPet.Engine;

// Text and names follow CATPET_LANG ("en" by default, "th" for Thai).
if (Environment.GetEnvironmentVariable("CATPET_LANG") is { Length: > 0 } lang) Lang.Code = lang;
if (args.Length > 0 && args[0] == "--bench") { Bench(); return; }
if (args.Length > 0 && args[0] == "--guides") { Guides.Write(args.Length > 1 ? args[1] : "guides"); return; }
if (args.Length > 0 && args[0] == "--import") { ImportTool.Run(args[1..]); return; }
if (args.Length > 0 && args[0] == "--recolor") { RecolorTool.Run(args[1..]); return; }
if (args.Length > 0 && args[0] == "--colors") { ColorSheet.Write(args[1], args[2], args.Length > 3 && args[3] == "all"); return; }
if (args.Length > 0 && args[0] == "--outfits") { OutfitTool.Write(args[1], args[2]); return; }
if (args.Length > 0 && args[0] == "--xmas-art") { XmasArt.Write(args[1], args[2]); return; }
if (args.Length > 0 && args[0] == "--home-scene") { HomeScene.Write(args[1], args[2], double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture), args[4], args.Length > 5 ? int.Parse(args[5]) : 5, args.Length > 6 ? args[6] : "both"); return; }
if (args.Length > 0 && args[0] == "--pages-scene") { PagesScene.Write(args[1], args[2], double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture), args[4], args[5], args.Length > 6 ? int.Parse(args[6]) : 5, args.Length > 7 ? int.Parse(args[7]) : 8); return; }
if (args.Length > 0 && args[0] == "--marks-scene") { MarksScene.Write(args[1], args[2], double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture), args[4]); return; }
if (args.Length > 0 && args[0] == "--snow-desk") { SnowDesk.Write(args[1], args[2], double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture), args[4], args.Length > 5 ? int.Parse(args[5]) : SnowField.Usual); return; }
if (args.Length > 0 && args[0] == "--xmas") { XmasScene.Write(args[1], args[2], args.Length > 3 ? args[3] : null); return; }
if (args.Length > 0 && args[0] == "--tour") { TourScene.Write(args[1], args[2], args.Length > 3 ? args[3] : null); return; }
if (args.Length > 0 && args[0] == "--mischief") { MischiefScene.Write(args[1], args[2], args[3], args.Length > 4 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 1.5); return; }
if (args.Length > 0 && args[0] == "--town") { TownScene.Write(args[1], args[2..]); return; }
if (args.Length > 0 && args[0] == "--caps") { CapsSheet.Write(args[1]); return; }
if (args.Length > 0 && args[0] == "--night") { NightScene.Write(args[1], args[2], args[3], args[4..]); return; }
if (args.Length > 0 && args[0] == "--friends") { FriendsScene.Write(args[1], args[2], double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture), int.Parse(args[4]), args[5..]); return; }
if (args.Length > 0 && args[0] == "--thumbs")
{
    // A sitting cat of each model in its own colours, for a list of models.
    Directory.CreateDirectory(args[1]);
    foreach (var file in args[2..])
    {
        var pack = ModelPack.LoadZip(file);
        var world = new CatWorld(1); world.Models.Add(pack);
        var cat = world.AddCat(Desk.Moji(pack), 500); world.Force(cat, CatState.Sit); cat.Facing = 1;
        for (int i = 0; i < 20; i++) world.Step(.02);
        var f = cat.Render(1.5);
        var sheet = new Sheet(f.Width, f.Height); sheet.Blit(f.Pixels, f.Width, f.Height, 0, 0); sheet.Save(Path.Combine(args[1], pack.Id + ".png"));
    }
    return;
}
if (args.Length > 0 && args[0] == "--reel") { ReelScene.Write(args[1], args[2]); return; }
if (args.Length > 0 && args[0] == "--eat") { ReelScene.WriteEat(args[1], args[2]); return; }
if (args.Length > 0 && args[0] == "--grass") { ReelScene.WriteGrass(args[1], args[2]); return; }
if (args.Length > 0 && args[0] == "--play") { PlayScene.Write(args.Length > 1 ? args[1] : "play", args.Length > 2 ? args[2] : null); return; }
if (args.Length > 0 && args[0] == "--packs")
{
    // Sample model packs: the built-in cats copied to sprite packs, as a starting point for editing (cat-pet/MODEL-PACK.md).
    var dir = args.Length > 1 ? args[1] : "packs";
    Directory.CreateDirectory(dir);
    var mali = CatProfile.DefaultMali();
    var maliPixel = CatProfile.DefaultMali(); maliPixel.Style = "pixel";
    foreach (var (id, name, nameTh, prof) in new[]
             {
                 ("moji-pixel", "Cha Yen (pixel)", "ชาเย็น (พิกเซล)", new CatProfile()),
                 ("mali-pixel", "Kati (pixel)", "กะทิ (พิกเซล)", maliPixel),
                 ("mali-anime", "Kati (anime)", "กะทิ (อนิเมะ)", mali),
             })
    {
        var pack = ModelTools.ExportBuiltin(prof, id, name, "Aura Desk");
        pack.NameTh = nameTh;
        pack.License = "Free to use and change";
        pack.SaveZip(Path.Combine(dir, id + ".auracat"));
        var back = ModelPack.LoadZip(Path.Combine(dir, id + ".auracat"));
        Console.WriteLine($"{id}.auracat: {back.Animations.Count} poses, {back.Animations.Values.Sum(a => a.Frames.Count)} frames, warnings {back.Warnings.Count}");
    }
    return;
}
var outDir = args.Length > 0 ? args[0] : "snapshots";
Directory.CreateDirectory(outDir);

PoseSheet(Path.Combine(outDir, "poses.png"));
BreedSheet(Path.Combine(outDir, "breeds.png"));
LookSheet(Path.Combine(outDir, "hats-patterns.png"));
WorldSheet(Path.Combine(outDir, "world.png"));
File.WriteAllBytes(Path.Combine(outDir, "meow.wav"), SoundSynth.Meow(1));
File.WriteAllBytes(Path.Combine(outDir, "meow-small.wav"), SoundSynth.Meow(1.25));
File.WriteAllBytes(Path.Combine(outDir, "purr.wav"), SoundSynth.PurrLoop());
Console.WriteLine($"wrote snapshots to {Path.GetFullPath(outDir)}");

static void Bench()
{
    foreach (var style in CatProfile.Styles)
    {
        var world = new CatWorld(seed: 1);
        var cats = Enumerable.Range(0, 4).Select(i => world.AddCat(new CatProfile { Style = style, Hat = "flower", Pattern = "calico" })).ToArray();
        foreach (var c in cats) world.Force(c, CatState.Walk);
        for (int i = 0; i < 60; i++) { world.Step(1 / 60.0); foreach (var c in cats) c.Render(1.25); }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        const int frames = 600;
        for (int i = 0; i < frames; i++) { world.Step(1 / 60.0); foreach (var c in cats) c.Render(1.25); }
        sw.Stop();
        Console.WriteLine($"{style}: 4 cats, {sw.Elapsed.TotalMilliseconds / frames:0.00} ms per frame (step + render at 125% scale)");
    }
}

static CatProfile Preset(int i, string style)
{
    var p = new CatProfile();
    CatProfile.Presets[i].Apply(p);
    p.Style = style;
    return p.Sanitized();
}

static void PoseSheet(string file)
{
    (string Name, Func<Dims, Pose> Make)[] poses =
    [
        ("stand", D => Poses.Stand(D, 0, tw: .15)),
        ("walk1", D => Poses.Walk(D, .05)),
        ("walk2", D => Poses.Walk(D, .24)),
        ("run1", D => Poses.Run(D, .03)),
        ("run2", D => Poses.Run(D, .13)),
        ("sit", D => Poses.Sit(D, 0, tw: .06)),
        ("loaf", D => Poses.Loaf(D, 0, br: .02)),
        ("sleep", D => Poses.Loaf(D, 0, br: .04, tw: .015, sleep: true)),
        ("groom1", D => Poses.Groom(D, .1, 1)),
        ("groom2", D => Poses.Groom(D, .1, 3)),
        ("stretch1", D => Poses.Stretch(D, 0, .25)),
        ("stretch2", D => Poses.Stretch(D, 0, .75)),
        ("yawn", D => { var p = Poses.Sit(D, 0); p.Mouth = 1; p.Tilt = .35; p.Eyes = Eyes.Closed; return p; }),
        ("meow", D => { var p = Poses.Sit(D, 0); p.Mouth = .8; p.Tilt = .22; return p; }),
        ("knead", D => Poses.Knead(D, .2)),
        ("crouch", D => Poses.Crouch(D, 0, true)),
        ("jump-up", D => Poses.Air(D, 0, 1)),
        ("fall", D => Poses.Air(D, 0, -1)),
        ("held", D => Poses.Dangle(D, .3)),
        ("eat", D => Poses.Eat(D, .1)),
        ("bat", D => Poses.Bat(D, 0, .15)),
        ("sit-up", D => Poses.SitUp(D, 0)),
        ("pet", D => { var p = Poses.Sit(D, 0, tw: .04); p.Eyes = Eyes.Happy; p.Tilt = .2; return p; }),
        ("wide", D => { var p = Poses.Stand(D, 0); p.Eyes = Eyes.Wide; p.Look = new V2(1, -.5); return p; }),
    ];
    var profiles = new[]
    {
        new CatProfile(), new CatProfile { Style = "anime" },
        Preset(2, "pixel"), Preset(2, "anime"),
    };
    const int cw = 170, ch = 150, cols = 12;
    int rowsPer = (poses.Length + cols - 1) / cols;
    var sheet = new Sheet(cw * cols, ch * rowsPer * profiles.Length);
    for (int r = 0; r < profiles.Length; r++)
        for (int i = 0; i < poses.Length; i++)
        {
            int col = i % cols, row = r * rowsPer + i / cols;
            sheet.Cell(col * cw, row * ch, cw, ch, (row & 1) == 0);
            DrawPose(sheet, profiles[r], poses[i].Make, col * cw + cw / 2.0, row * ch + ch - 18, 1);
        }
    sheet.Save(file);
}

static void DrawPose(Sheet sheet, CatProfile p, Func<Dims, Pose> make, double x, double y, int face)
{
    var D = Dims.Of(p);
    var pal = new Palette(p);
    var ras = new Raster(p.IsAnime ? 4 : 1);
    double k = p.IsAnime ? 3 * p.Size : Math.Max(2, M.Round(3 * p.Size));
    Renderer.Draw(ras, p, D, pal, make(D));
    var f = new CatFrame();
    Renderer.Compose(ras, k, face, x, y, 1, p.IsAnime, f);
    sheet.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop);
}

static void BreedSheet(string file)
{
    int n = CatProfile.Presets.Length;
    const int cw = 170, ch = 150;
    var sheet = new Sheet(cw * n, ch * 4);
    for (int i = 0; i < n; i++)
    {
        int r = 0;
        foreach (var style in CatProfile.Styles)
        {
            var p = Preset(i, style);
            sheet.Cell(i * cw, r * ch, cw, ch, (r & 1) == 0);
            DrawPose(sheet, p, D => Poses.Sit(D, 0, tw: .06), i * cw + cw / 2.0, r * ch + ch - 18, 1);
            r++;
            sheet.Cell(i * cw, r * ch, cw, ch, (r & 1) == 0);
            DrawPose(sheet, p, D => Poses.Walk(D, .1), i * cw + cw / 2.0, r * ch + ch - 18, -1);
            r++;
        }
    }
    sheet.Save(file);
}

static void LookSheet(string file)
{
    var pats = CatProfile.Patterns;
    var hats = CatProfile.Hats;
    const int cw = 150, ch = 140;
    var sheet = new Sheet(cw * pats.Length, ch * hats.Length * 2);
    for (int h = 0; h < hats.Length; h++)
        for (int s = 0; s < 2; s++)
            for (int i = 0; i < pats.Length; i++)
            {
                var p = new CatProfile
                {
                    Pattern = pats[i], Hat = hats[h], Style = CatProfile.Styles[s], WhiteAmt = .35, Scarf = h % 2 == 1,
                    Hetero = i == 3, Eye2 = "#5aa8f0", Seed = 3 + i,
                }.Sanitized();
                int row = h * 2 + s;
                sheet.Cell(i * cw, row * ch, cw, ch, (row & 1) == 0);
                DrawPose(sheet, p, D => Poses.Stand(D, 0, tw: .15), i * cw + cw / 2.0, row * ch + ch - 16, 1);
            }
    sheet.Save(file);
}

static void WorldSheet(string file)
{
    // A 1280×720 "desktop": taskbar at 672, two windows and a dock. Cats live for 40 s; six moments are captured.
    var world = new CatWorld(seed: 42, clock: () => new DateTime(2026, 12, 19, 14, 0, 0));
    world.SetScreens([new ScreenArea(0, new RectD(0, 0, 1280, 720), new RectD(0, 0, 1280, 672))]);
    var wins = new List<(string Id, SurfaceKind Kind, RectD R)>
    {
        ("w1", SurfaceKind.Window, new RectD(120, 200, 420, 380)),
        ("w2", SurfaceKind.Window, new RectD(640, 330, 900, 470)),
        ("dock", SurfaceKind.Dock, new RectD(480, 600, 800, 650)),
    };
    void Surfaces() => world.SetSurfaces(wins.Select(w => new Surface(w.Id, w.Kind, w.R.X0, w.R.X1, w.R.Y0)));
    Surfaces();
    var mochi = world.AddCat(new CatProfile());
    var mali = world.AddCat(CatProfile.DefaultMali());
    var c3 = world.AddCat(Preset(5, "pixel"));
    var c4 = world.AddCat(Preset(3, "anime"));
    world.Place(mali, 300, "w1", CatState.Loaf);
    world.Feed();
    const int W = 1280, H = 720, cols = 3, rows = 2;
    var sheet = new Sheet(W * cols / 2, H * rows / 2);
    double[] at = [1, 6, 12, 18, 26, 38];
    int shot = 0, frame = 0;
    double t = 0;
    var full = new Sheet(W, H);
    while (shot < at.Length)
    {
        world.SetCursor(700 + 300 * Math.Sin(t * .7), 500, true);
        if (frame == 8 * 60) world.ToggleYarn();
        if (frame == 20 * 60) wins[1] = (wins[1].Id, wins[1].Kind, new RectD(700, 300, 960, 440)); // window moved
        if (frame == 30 * 60) wins.RemoveAt(0); // window closed: cats on it fall
        Surfaces();
        world.Step(1 / 60.0);
        frame++;
        t = frame / 60.0;
        foreach (var c in world.Cats) c.Render();
        if (t + 1e-9 >= at[shot])
        {
            full.Clear(0xFFDDEBF7);
            full.Fill(0, 672, W, H, 0xFFF6F6FA);
            foreach (var w in wins)
            {
                full.Fill((int)w.R.X0, (int)w.R.Y0, (int)w.R.X1, (int)w.R.Y1, w.Kind == SurfaceKind.Dock ? 0xFF3C4150 : 0xFFFBFBFD);
                full.Fill((int)w.R.X0, (int)w.R.Y0, (int)w.R.X1, (int)w.R.Y0 + 26, w.Kind == SurfaceKind.Dock ? 0xFF3C4150 : 0xFFDCE9FF);
            }
            if (world.Bowl is { } b) { var s = Sprites.Bowl(b.Food); var (x, y) = s.DevicePosition(b.X, b.Y, 1); full.Blit(s.Pixels, s.Width, s.Height, x, y); }
            if (world.Yarn is { } yarn) { var s = Sprites.Yarn(yarn); var (x, y) = s.DevicePosition(yarn.X, yarn.Y, 1); full.Blit(s.Pixels, s.Width, s.Height, x, y); }
            foreach (var c in world.Cats)
            {
                var f = c.Render();
                full.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop);
            }
            foreach (var p in world.Particles) { var s = Sprites.Particle(p); var (x, y) = s.DevicePosition(p.X, p.Y, 1); full.Blit(s.Pixels, s.Width, s.Height, x, y); }
            sheet.Paste(full.Half(), (shot % cols) * W / 2, (shot / cols) * H / 2, W / 2, H / 2);
            Console.WriteLine($"t={t:0.0}s  " + string.Join("  ", world.Cats.Select(c => $"{c.Profile.Name}:{c.State}{(c.PlatformId is { } id ? "@" + id : "")}({c.X:0},{c.Y:0}{(c.IsAirborne ? " air" : "")})")) + (world.Yarn is { } yy ? $"  yarn({yy.X:0},{yy.Y:0})" : ""));
            shot++;
        }
    }
    sheet.Save(file);
}

/// <summary>A canvas for contact sheets and clip frames (premultiplied; it stays clear where nothing is drawn).</summary>
sealed class Sheet(int w, int h)
{
    public readonly int W = w, H = h;
    public readonly uint[] Px = new uint[w * h];

    public void Clear(uint c) => Array.Fill(Px, c);

    public void Fill(int x0, int y0, int x1, int y1, uint c)
    {
        for (int y = Math.Max(0, y0); y < Math.Min(H, y1); y++)
            for (int x = Math.Max(0, x0); x < Math.Min(W, x1); x++) Px[y * W + x] = c;
    }

    public void Cell(int x, int y, int cw, int ch, bool alt)
    {
        Fill(x, y, x + cw, y + ch, alt ? 0xFFEEF2F8u : 0xFFE6ECF4u);
        Fill(x + 8, y + ch - 18, x + cw - 8, y + ch - 17, 0xFFB8C2D0u);
    }

    public void Blit(uint[] src, int sw, int sh, int dx, int dy)
    {
        for (int y = 0; y < sh; y++)
        {
            int ty = dy + y;
            if (ty < 0 || ty >= H) continue;
            for (int x = 0; x < sw; x++)
            {
                int tx = dx + x;
                if (tx < 0 || tx >= W) continue;
                uint s = src[y * sw + x];
                uint a = s >> 24;
                if (a == 0) continue;
                uint d = Px[ty * W + tx];
                uint ia = 255 - a;
                uint r = ((s >> 16) & 255) + (((d >> 16) & 255) * ia + 127) / 255;
                uint g = ((s >> 8) & 255) + (((d >> 8) & 255) * ia + 127) / 255;
                uint b = (s & 255) + ((d & 255) * ia + 127) / 255;
                uint o = Math.Min(255u, a + ((d >> 24) * ia + 127) / 255);
                Px[ty * W + tx] = o << 24 | (Math.Min(255u, r) << 16) | (Math.Min(255u, g) << 8) | Math.Min(255u, b);
            }
        }
    }

    public uint[] Half()
    {
        var o = new uint[(W / 2) * (H / 2)];
        for (int y = 0; y < H / 2; y++)
            for (int x = 0; x < W / 2; x++)
            {
                uint r = 0, g = 0, b = 0;
                foreach (var (ox, oy) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
                {
                    uint c = Px[(y * 2 + oy) * W + x * 2 + ox];
                    r += (c >> 16) & 255; g += (c >> 8) & 255; b += c & 255;
                }
                o[y * (W / 2) + x] = 0xFF000000u | (r / 4 << 16) | (g / 4 << 8) | b / 4;
            }
        return o;
    }

    public void Paste(uint[] src, int dx, int dy, int sw, int sh)
    {
        for (int y = 0; y < sh; y++) Array.Copy(src, y * sw, Px, (dy + y) * W + dx, sw);
    }

    public void Save(string file, bool quiet = false)
    {
        File.WriteAllBytes(file, Png.Encode(Px, W, H));
        if (!quiet) Console.WriteLine($"{file}: {W}x{H}");
    }
}
