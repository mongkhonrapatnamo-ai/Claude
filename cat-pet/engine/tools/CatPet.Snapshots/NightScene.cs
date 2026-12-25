// The clip of a snowy night in the harbour town: a home screen with our own pixel icons, snow on them, and cats that chase each other over
// them, played by the real engine. tools/reel/night_home.py paints the icons, tools/reel/night_sound.py makes the sound from log.jsonl.
// Usage: dotnet run --project tools/CatPet.Snapshots -c Release -- --night <outDir> <folder of the cat packs> <folder of the home screen> [shot,...] [still=<seconds>,...]
// Writes <shot>.mp4 (30 pictures a second, without sound) and <shot>.jsonl; with stills <shot>-<n>.png instead of the film.
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CatPet.Engine;

static class NightScene
{
    const int Fps = 30, Sub = 4, PW = 1080, PH = 1920, Block = 4;
    /// <summary>Pixels per dp on this phone; the picture and the ground line in dp.</summary>
    const double S = 2.625, W = PW / S, High = PH / S, Floor = 448 * Block / S, Size = .92;

    sealed class Shot
    {
        public required string Name;
        public required double Seconds;
        public int Zoom = 1;
        /// <summary>The corner of the picture, in dp of the home screen.</summary>
        public double Left, Top;
        /// <summary>Which page is in view (1.5 = half way from the second to the third).</summary>
        public double Page;
        public double Hour = 20.6, Clock = 20 + 47 / 60.0;
        public TownWeather Weather = TownWeather.Snow;
        /// <summary>How much of the snow is there (0..1).</summary>
        public double Snowed = 1;
        public (double X, double Y, bool Down)? Finger;
        public CatWorld World = null!, Behind = null!;
        public required Action<Shot> Setup;
        public required Action<double> Direct;
        public string Note = "";
    }

    sealed record Spot(string Id, double X0, double Y, double X1);
    sealed class Home
    {
        public Spot[][] Pages = []; public Spot[] Dock = [];
        public int ClockX, ClockY, Q;
        readonly Dictionary<string, Bitmap32> _art = [];
        readonly string _dir;
        public Home(string dir)
        {
            _dir = dir;
            var j = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "layout.json"))).RootElement;
            static Spot One(JsonElement e) => new(e.GetProperty("id").GetString()!, e.GetProperty("x0").GetDouble(), e.GetProperty("y").GetDouble(), e.GetProperty("x1").GetDouble());
            Pages = [.. j.GetProperty("pages").EnumerateArray().Select(p => p.EnumerateArray().Select(One).ToArray())]; Dock = [.. j.GetProperty("dock").EnumerateArray().Select(One)];
            var c = j.GetProperty("clock"); (ClockX, ClockY, Q) = (c.GetProperty("x").GetInt32(), c.GetProperty("y").GetInt32(), c.GetProperty("q").GetInt32());
        }
        public Bitmap32 this[string name] => _art.TryGetValue(name, out var b) ? b : _art[name] = PngReader.Decode(File.ReadAllBytes(Path.Combine(_dir, name + ".png")));
        /// <summary>The tops of the clock's digits, icons and dock on a page, for the cats and the snow.</summary>
        public IEnumerable<Surface> Tops(int page, double wider, bool dock = true)
        {
            double at = page * W;
            if (page == 0) yield return new Surface("0:clock", SurfaceKind.Widget, at + ClockX * Block / S - wider, at + (ClockX + 23 * Q + 3) * Block / S + wider, ClockY * Block / S);
            foreach (var p in Pages[page]) yield return new Surface($"{page}:{p.Id}", SurfaceKind.Widget, at + p.X0 - wider, at + p.X1 + wider, p.Y);
            if (dock) foreach (var p in Dock) yield return new Surface($"{page}:dock-{p.Id}", SurfaceKind.Widget, at + p.X0 - wider, at + p.X1 + wider, p.Y);
        }
    }

    sealed class Cats(string dir)
    {
        ModelPack Get(string name) => ModelPack.LoadZip(Path.Combine(dir, name + ".auracat"));
        public ModelPack Pixel => field ??= Get("bualoy-pixel");
        public ModelPack Moji => field ??= Get("moji-ai");
    }

    static CatWorld NewWorld(int seed, int pages, IEnumerable<ModelPack> packs)
    {
        var w = new CatWorld(seed, () => new DateTime(2026, 12, 25, 20, 47, 0)) { Scale = Size, SameSize = true, Climbs = true, FollowCursor = false, SeasonFurniture = false, SeasonOutfits = false, KeepInView = true };
        foreach (var p in packs) w.Models.Add(p);
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, pages * W, High), new RectD(0, 0, pages * W, Floor))]);
        w.Snow.Style = SnowStyle.Pixel; w.Snow.Settled = true;
        return w;
    }

    static void Dress(Shot s, Home h, Cats k, int seed, int pages = 1, bool laid = true)
    {
        s.Behind = NewWorld(seed + 50, pages, []); s.Behind.Snow.Caps = SnowCaps.Behind;
        s.World = NewWorld(seed, pages, [k.Pixel, k.Moji]); s.World.Snow.Caps = SnowCaps.Front;
        s.Behind.SetSurfaces([.. Enumerable.Range(0, pages).SelectMany(p => h.Tops(p, 3))]); s.World.SetSurfaces([.. Enumerable.Range(0, pages).SelectMany(p => h.Tops(p, 2))]);
        if (laid) Lay(s);
    }

    static void Lay(Shot s)
    {
        s.Behind.Snow.On = true; s.Behind.Snow.Lay(); s.World.Snow.On = true; s.World.Snow.Lay();
        for (int i = 0; i < 12 * 30; i++) s.Behind.Step(1 / 30.0);
    }

    static CatProfile Look(ModelPack pack, Action<CatProfile>? more = null) => Desk.Moji(pack, more);

    static void Fed(CatWorld w) { foreach (var c in w.Cats) (c.Needs.Energy, c.Needs.Food, c.Needs.Fun) = (90, 95, 60); }
    static void Hold(CatWorld w, Cat c, CatState state) { if (c.IsAirborne || c.LandT > 0 || c.Wall is not null) return; if (c.State != state) w.Force(c, state); c.Dur = 99; }
    static void Settle(CatWorld w, double seconds, Func<Cat, CatState> pose) { for (int i = 0; i < seconds * 30; i++) { Fed(w); foreach (var c in w.Cats) Hold(w, c, pose(c)); w.Step(1 / 30.0); } }
    static void Leap(CatWorld w, Cat c, double x, double y, double seconds) { c.KeepState = false; w.Force(c, CatState.Hunt); c.Data.Jumped = true; c.Facing = x > c.X ? 1 : -1; w.JumpTo(c, x, y, seconds); }
    static void Stroll(CatWorld w, Cat c, double to, bool run = false) { w.Force(c, run ? CatState.Run : CatState.Walk); c.Data.Tx = to; c.Dur = 99; c.Facing = to > c.X ? 1 : -1; }
    static bool At(double t, double when) => t >= when - 1e-9 && t < when + 1.0 / (Fps * Sub) - 1e-9;
    static double Ease(double u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }

    // ------------------------------------------------------------------ the shots

    static IEnumerable<Shot> Shots(Home h, Cats k, int seed)
    {
        // A chase as the cats make it up themselves; the seed picks a good one.
        Shot a = null!; Cat one = null!, two = null!;
        yield return a = new Shot
        {
            Name = "chase", Seconds = 40,
            Setup = s =>
            {
                Dress(s, h, k, seed); var w = s.World;
                one = w.AddCat(Look(k.Pixel, p => { p.Play = .95; p.Lazy = 0; }), 60); two = w.AddCat(Look(k.Moji, p => { p.Play = .8; p.Lazy = 0; }), 300);
                w.Place(one, h.Pages[0][4].X0 + 30, "0:calendar"); w.Place(two, h.Pages[0][2].X0 + 28, "0:music");
                Settle(w, 5, _ => CatState.Sit);
                w.PlayTogether();
            },
            Direct = t => Fed(a.World),
        };
    }

    // ------------------------------------------------------------------ the pictures

    public static void Write(string dir, string packs, string home, string[] more)
    {
        Directory.CreateDirectory(dir);
        var h = new Home(home); var k = new Cats(packs);
        string? only = more.FirstOrDefault(m => !m.Contains('=')); string? Arg(string name) => more.FirstOrDefault(m => m.StartsWith(name + "="))?[(name.Length + 1)..];
        double[]? stills = Arg("still")?.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        int seed = int.Parse(Arg("seed") ?? "3");
        foreach (var shot in Shots(h, k, seed)) if (only is null || only.Split(',').Contains(shot.Name)) Record(shot, h, dir, stills, Arg("log") is not null);
    }

    static void Record(Shot shot, Home h, string dir, double[]? stills, bool logOnly)
    {
        shot.Setup(shot);
        var w = shot.World; w.DrainEvents();
        int z = shot.Zoom, frames = (int)Math.Round(shot.Seconds * Fps); double s = S * z;
        var town = new Town(270, 448) { Moon = .42 };
        var to = new Sheet(PW, PH); var front = new Sheet(PW, PH); var flakes = new uint[PW * PH];
        Process? film = null;
        if (stills is null && !logOnly)
        {
            film = Process.Start(new ProcessStartInfo("ffmpeg", $"-v error -y -f rawvideo -pix_fmt bgra -s {PW}x{PH} -r {Fps} -i - -c:v libx264 -preset medium -crf 14 -pix_fmt yuv420p \"{Path.Combine(dir, shot.Name + ".mp4")}\"") { RedirectStandardInput = true })!;
        }
        using var log = new StreamWriter(Path.Combine(dir, shot.Name + ".jsonl"));
        double shone = double.NaN; int still = 0;
        for (int i = 0; i < frames; i++)
        {
            for (int q = 0; q < Sub; q++) { shot.Direct((i * Sub + q) / (double)(Fps * Sub)); w.Step(1.0 / (Fps * Sub)); shot.Behind.Step(1.0 / (Fps * Sub)); }
            Note(log, shot, i, s);
            bool wanted = film is not null || stills?.Contains(Math.Round(i / (double)Fps, 3)) == true || stills?.Any(v => (int)Math.Round(v * Fps) == i) == true;
            if (!wanted) continue;
            if (shone != shot.Hour || town.Weather != shot.Weather) { town.Set(shot.Hour, shot.Weather); shone = shot.Hour; }
            town.Step(40 + i / (double)Fps);
            Paint(shot, h, town, to, front, flakes);
            if (film is not null) film.StandardInput.BaseStream.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(to.Px.AsSpan()));
            else File.WriteAllBytes(Path.Combine(dir, $"{shot.Name}-{still++}.png"), Png.Encode(to.Px, PW, PH));
        }
        if (film is not null) { film.StandardInput.Close(); film.WaitForExit(); }
        Console.WriteLine($"{shot.Name}: {frames} pictures");
    }

    static void Paint(Shot shot, Home h, Town town, Sheet to, Sheet front, uint[] flakes)
    {
        int z = shot.Zoom, cell = Block * z; double s = S * z;
        var (w, back) = (shot.World, shot.Behind);
        double left = shot.Page * W + shot.Left;
        int ox = (int)Math.Round(left * s), oy = (int)Math.Round(shot.Top * s), sx = (int)Math.Round(shot.Left * s);
        // The town stays where it is while the pages move.
        Parallel.For(0, PH, y => { int ty = Math.Min(town.Rows - 1, (y + oy) / cell) * town.Columns; for (int x = 0; x < PW; x++) to.Px[y * PW + x] = town.Pixels[ty + Math.Clamp((x + sx) / cell, 0, town.Columns - 1)]; });
        void Put(Sheet on, Sprite? sp, double x, double y) { if (sp is null) return; var (px, py) = sp.DevicePosition(x, y, s); on.Blit(sp.Pixels, sp.Width, sp.Height, px - ox, py - oy); }
        void Art(Sheet on, Bitmap32 b, int x, int y, int scale = 1)
        {
            for (int j = Math.Max(0, -y); j < b.Height * scale && y + j < PH; j++)
                for (int i = Math.Max(0, -x); i < b.Width * scale && x + i < PW; i++)
                {
                    uint c = b.Pixels[j / scale * b.Width + i / scale], a = c >> 24; if (a == 0) continue;
                    int at = (y + j) * PW + x + i; uint d = on.Px[at], ia = 255 - a;
                    uint Ch(int n) => ((c >> n & 255) * a + (d >> n & 255) * ia + 127) / 255 << n;
                    on.Px[at] = 0xFF000000u | Ch(16) | Ch(8) | Ch(0);
                }
        }
        var tint = town.Shade;
        void Lay() { for (int i = 0; i < front.Px.Length; i++) { uint c = front.Px[i]; if (c >> 24 == 0) continue; front.Px[i] = c & 0xFF000000u | (c >> 16 & 255) * (uint)tint.R / 255 << 16 | (c >> 8 & 255) * (uint)tint.G / 255 << 8 | (c & 255) * (uint)tint.B / 255; } to.Blit(front.Px, PW, PH, 0, 0); }
        // Behind the icons: the snow on their far edge, and the flakes.
        front.Clear(0);
        double thick = shot.Snowed;
        if (thick > 0) foreach (var b in back.Snow.Banks) if (!b.IsGround && Along(b.Id, b.X) is { } x) Put(front, Sprites.Snow(b, s), x, b.Y + (1 - thick) * 16);
        if (thick > 0) foreach (var b in w.Snow.Banks) if (b.IsGround) Put(front, Sprites.Snow(b, s), b.X, b.Y + (1 - thick) * 16);
        Lay();
        if (thick > 0) { Array.Clear(flakes); back.Snow.DrawFlakes(flakes, PW, PH, left, shot.Top, s); to.Blit(flakes, PW, PH, 0, 0); }
        // The launcher: pages, dock, clock, status bar.
        for (int p = 0; p < h.Pages.Length; p++) { int x = (int)Math.Round((p - shot.Page) * PW) * z - sx; if (x > -PW * z && x < PW) { Art(to, h[$"page{p}@{z}"], x, -oy); if (p == 0) Clock(x); } }
        Art(to, h[$"dock@{z}"], -sx, -oy);
        void Clock(int x)
        {
            int m = (int)(shot.Clock * 60 + 1e-6); string text = $"{m / 60}:{m % 60:00}"; int at = x + h.ClockX * cell;
            foreach (char ch in text) { var b = h[ch == ':' ? "dc" : "d" + ch]; Art(to, b, at, h.ClockY * cell - oy, cell); at += (b.Width - 2 + (ch == ':' ? 0 : h.Q)) * cell - (ch == ':' ? 0 : 0); }
            Art(to, h[$"date@{z}"], x + h.ClockX * cell, (h.ClockY + 7 * h.Q + 3) * cell - oy);
        }
        // Before the icons: the snow on their near edge, the cats and what they throw about.
        front.Clear(0);
        if (thick > 0) foreach (var b in w.Snow.Banks) if (!b.IsGround && Along(b.Id, b.X) is { } x) Put(front, Sprites.Snow(b, s), x, b.Y + (1 - thick) * 16);
        foreach (var toy in w.Toys) Put(front, Sprites.Toy(toy, s), toy.X, toy.Y);
        foreach (var c in w.Cats) { var f = c.Render(s); front.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft - ox, f.DeviceTop - oy); }
        foreach (var p in w.Particles) Put(front, Sprites.Particle(p, s), p.X, p.Y);
        Lay();
        // The status bar; and the dot that Android shows where a finger is.
        int min = (int)(shot.Clock * 60 + 1e-6);
        Art(to, h[$"bar@{z}"], -sx, -oy); Art(to, h[$"t{min / 60:00}{min % 60:00}@{z}"], 52 * z - sx, 24 * z - oy);
        if (shot.Finger is { } fi)
        {
            double fx = (fi.X - shot.Left) * s, fy = (fi.Y - shot.Top) * s, r = 34 * z;
            for (int y = Math.Max(0, (int)(fy - r - 2)); y < Math.Min(PH, fy + r + 2); y++)
                for (int x = Math.Max(0, (int)(fx - r - 2)); x < Math.Min(PW, fx + r + 2); x++)
                {
                    double d = Math.Sqrt((x + .5 - fx) * (x + .5 - fx) + (y + .5 - fy) * (y + .5 - fy)), a = Math.Clamp(r - d, 0, 1) * (fi.Down ? .5 : .22) + Math.Clamp(2.2 * z - Math.Abs(d - r + 2 * z), 0, 1) * .35;
                    if (a <= 0) continue;
                    uint px = to.Px[y * PW + x]; uint Up(int n) { double v = px >> n & 255; return (uint)(v + (255 - v) * Math.Min(1, a)) << n; }
                    to.Px[y * PW + x] = 0xFF000000u | Up(16) | Up(8) | Up(0);
                }
        }
        // The dock stays where it is while the pages move, and its snow with it.
        double? Along(string id, double x)
        {
            if (!id.Contains(":dock-")) return x;
            int page = id[0] - '0';
            return page == (int)Math.Round(shot.Page) ? x - page * W + shot.Page * W : null;
        }
    }

    static void Note(StreamWriter log, Shot shot, int i, double s)
    {
        var w = shot.World; double left = shot.Page * W + shot.Left;
        log.WriteLine(JsonSerializer.Serialize(new
        {
            f = i, note = shot.Note, finger = shot.Finger is { } q ? new[] { Math.Round((q.X - shot.Left) * s), Math.Round((q.Y - shot.Top) * s), q.Down ? 1 : 0 } : null,
            cats = w.Cats.Select(c =>
            {
                var (name, at, phase) = w.AnimOf(c); var a = c.Skin!.Pack.Resolve(name)!;
                int n = phase is { } ph ? a.FrameAtPhase(ph) : a.Stride is { } st && name is "walk" or "run" ? a.FrameAtPhase(c.Odo / (st * c.RenderK / c.Skin.Pack.Scale)) : a.FrameAt(at);
                return new { id = c.Id, st = c.State.ToString(), anim = a.Name, i = n, air = c.IsAirborne, x = Math.Round((c.X - left) * s), y = Math.Round((c.Y - shot.Top) * s), on = c.PlatformId, face = c.Facing };
            }),
            snow = w.Particles.Count(p => p.Kind == ParticleKind.Snow), toys = w.Toys.Select(y => new { id = y.Id, kind = y.Kind.ToString(), x = Math.Round((y.X - left) * s), y = Math.Round((y.Y - shot.Top) * s) }),
            sounds = w.DrainEvents().Where(e => e.Kind == CatEventKind.Meow).Select(e => new { cat = e.Cat!.Id, pitch = Math.Round(e.Pitch, 3) }),
        }));
    }
}
