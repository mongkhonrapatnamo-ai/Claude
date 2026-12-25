// The clip of a snowy night in the harbour town: a home screen with our own pixel icons, snow on them, and cats that chase each other over
// them, played by the real engine. tools/reel/night_home.py paints the icons, tools/reel/night_sound.py makes the sound from log.jsonl.
// Usage: dotnet run --project tools/CatPet.Snapshots -c Release -- --night <outDir> <folder of the cat packs> <folder of the home screen> [shot,...] [still=<seconds>,...]
// Writes <shot>.mp4 (30 pictures a second, without sound) and <shot>.jsonl; with stills <shot>-<n>.png instead of the film.
// line=<text> is written small below the name at the very end; say=<x>:<y>:<block>:<words> puts other words into the picture (for the cover).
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
        /// <summary>So many seconds are played before the first picture.</summary>
        public double Skip;
        /// <summary>How many times faster it goes than it is (a night in a few seconds), and what falls meanwhile.</summary>
        public double Fast = 1;
        public CatWorld? Air;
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
        /// <summary>Words that hang in the sky, behind the snow and the cats: from, to (seconds), their corner (pixels; less than 0 = from the right), size of a block.</summary>
        public (double From, double To, int X, int Y, int Block, string Text)[] Words = [];
        /// <summary>The second of the picture, and what time it is for the life of the town.</summary>
        public double T, Life = 40;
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
            if (page == 0) yield return new Surface("0:clock", SurfaceKind.Widget, at + ClockX * Block / S - wider, at + (ClockX + 26 * Q) * Block / S + wider, (ClockY - 1) * Block / S);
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

    static IEnumerable<Shot> Shots(Home h, Cats k, int seed, double skip, double seconds, int zoom, double left, double top, string line)
    {
        Spot On(string id, int page = 0) => h.Pages[page].Concat(h.Dock).First(p => p.Id == id);
        double Mid(string id, int page = 0) => page * W + (On(id, page).X0 + On(id, page).X1) / 2;

        // Dusk, a whole evening in a few seconds: the town lights its lamps, it begins to snow, and two cats sleep through it.
        Shot d = null!; Cat orange = null!, grey = null!;
        yield return d = new Shot
        {
            Name = "dusk", Seconds = 5.4, Hour = 17.3, Clock = 17 + 20 / 60.0, Snowed = 0,
            Words = [(.3, 4.7, 196, 900, 8, "it snowed on my\nhome screen")],
            Setup = s =>
            {
                Dress(s, h, k, 21, laid: false); var w = s.World;
                orange = w.AddCat(Look(k.Pixel), 60); grey = w.AddCat(Look(k.Moji), 300);
                w.Place(orange, Mid("calendar"), "0:calendar"); w.Place(grey, Mid("music"), "0:music");
                orange.Facing = 1; grey.Facing = -1;
                Settle(w, 6, _ => CatState.Sleep);
                s.Air = NewWorld(5, 1, []); s.Air.Snow.Caps = SnowCaps.Behind;
            },
            Direct = t =>
            {
                var w = d.World; Fed(w);
                double u = Ease((t - .25) / 3.3);
                d.Hour = 17.3 + 3.48 * u; d.Clock = 17 + 20 / 60.0 + u * (3 + 27 / 60.0);
                d.Snowed = Math.Clamp((t - 1.1) / 2, 0, 1);
                if (At(t, .9)) d.Air!.Snow.On = d.Behind.Snow.On = w.Snow.On = true;
                d.Fast = t > .9 && t < 3.5 ? 24 : 1;
                Hold(w, grey, CatState.Sleep);
                // The orange one has had enough of it.
                if (t < 3.75) Hold(w, orange, CatState.Sleep); else if (At(t, 3.75)) w.Force(orange, CatState.Stretch); else if (t > 4.6) Hold(w, orange, CatState.Sit);
            },
        };

        // The page is turned, and they come along; then a finger strokes one of them.
        Shot p2 = null!; Cat o2 = null!, g2 = null!;
        yield return p2 = new Shot
        {
            Name = "turn", Seconds = 6.8, Words = [(.9, 3.6, 196, 900, 8, "turn the page,\nthey come along"), (4.1, 6.8, 196, 900, 8, "yes, you can\npet them")],
            Setup = s =>
            {
                Dress(s, h, k, 8, pages: 2); var w = s.World;
                o2 = w.AddCat(Look(k.Pixel), 60); g2 = w.AddCat(Look(k.Moji), 300);
                w.Place(o2, Mid("mewander"), "0:mewander"); w.Place(g2, Mid("games"), "0:games");
                o2.Facing = -1; g2.Facing = 1;
                Settle(w, 40, c => c == o2 ? CatState.Sit : CatState.Loaf);
            },
            Direct = t =>
            {
                var w = p2.World; Fed(w);
                // The finger: down, along, off; the page goes on by itself.
                const double T0 = .45, T1 = .72;
                double way = W * .62;
                if (t < T0 - .15) p2.Finger = null;
                else if (t < T1) { double u = Math.Clamp((t - T0) / (T1 - T0), 0, 1); p2.Finger = (350 - way * u * u * (2 - u), 470 - 8 * u, true); }
                else if (t < T1 + .12) p2.Finger = (350 - way - 20, 462, false);
                else if (t < 3.7) p2.Finger = null;
                double pulled = t < T1 ? way * Math.Pow(Math.Clamp((t - T0) / (T1 - T0), 0, 1), 2) * (2 - Math.Clamp((t - T0) / (T1 - T0), 0, 1)) / W : 0;
                p2.Page = t < T1 ? pulled : way / W + (1 - way / W) * (1 - Math.Pow(1 - Math.Clamp((t - T1) / .42, 0, 1), 3));
                if (t < .6) Hold(w, o2, CatState.Sit);
                if (t < 1.25) Hold(w, g2, t < .9 ? CatState.Loaf : CatState.Sit);
                double wy = On("weather", 1).Y, my = On("maps", 1).Y, cy = On("clock", 1).Y;
                if (At(t, .62)) Leap(w, o2, Mid("weather", 1), wy, .47);
                if (At(t, 1.55)) Leap(w, o2, Mid("maps", 1), my, .42);
                if (At(t, 1.28)) Leap(w, g2, W + 6, Floor, .56);
                if (At(t, 2.05)) Leap(w, g2, Mid("clock", 1), cy, .8);
                if (t is > 2.4 and < 3.9) Hold(w, o2, CatState.Sit);
                if (t > 3.05) Hold(w, g2, CatState.Sit);
                // Stroking: to and fro over its back.
                if (t >= 3.7)
                {
                    double u = t - 3.7, x = Mid("maps", 1) + (t < 4 ? 40 * (1 - u / .3) : 17 * Math.Sin((t - 4) * 6.4)), y = my - 34 + (t < 4 ? 46 * (1 - u / .3) : 3 * Math.Cos((t - 4) * 12.8));
                    p2.Finger = (x - W + (p2.Page - 1) * 0, y, t is >= 4 and < 6.2);
                    if (t is > 4.1 and < 6.2) Hold(w, o2, CatState.Pet); else if (t >= 6.2) Hold(w, o2, CatState.Sit);
                    if (t >= 6.3) p2.Finger = null;
                }
            },
        };

        // Late: side by side on the pier, with snow on their backs, while the town puts out its lamps.
        Shot l = null!; Cat a1 = null!, b1 = null!;
        yield return l = new Shot
        {
            Name = "late", Seconds = 8, Hour = 23.1, Clock = 23 + 34 / 60.0, Life = 51.6, Words = [(.5, 3.3, 196, 900, 8, "goodnight"), (4, 99, 196, 892, 12, "Mewander"), (4.7, 99, 200, 1012, 7, line)],
            Setup = s =>
            {
                Dress(s, h, k, 12); var w = s.World;
                a1 = w.AddCat(Look(k.Pixel), 214); b1 = w.AddCat(Look(k.Moji), 262);
                w.Place(a1, 214); w.Place(b1, 262); a1.Facing = 1; b1.Facing = -1;
                Settle(w, 36, _ => CatState.Loaf);
            },
            Direct = t =>
            {
                var w = l.World; Fed(w);
                l.Hour = 23.1 + 1.1 * Ease(t / 4.6); l.Clock = 23 + (34 + Math.Floor(Math.Min(t, 5.2) * 5)) / 60.0;
                Hold(w, a1, t > 2.4 ? CatState.Sleep : CatState.Loaf); Hold(w, b1, t > 1.2 ? CatState.Sleep : CatState.Loaf);
            },
        };

        // A chase as the cats make it up themselves; the seed picks a good one.
        Shot a = null!; Cat one = null!, two = null!;
        yield return a = new Shot
        {
            Name = "chase", Seconds = seconds, Skip = skip, Zoom = zoom, Left = left, Top = top,
            Words = zoom > 1 ? [(.5, 3.9, -44, 262, 8, "...and they\nnoticed")] : [(1.2, 5.6, 196, 900, 8, "all these icons\nare theirs now")],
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
        double Num(string name, double usual) => Arg(name) is { } v ? double.Parse(v, CultureInfo.InvariantCulture) : usual;
        foreach (var shot in Shots(h, k, seed, Num("skip", 0), Num("seconds", 26), (int)Num("zoom", 1), Num("left", 0), Num("top", 0), Arg("line") ?? ""))
        {
            if (only is not null && !only.Split(',').Contains(shot.Name)) continue;
            if (Arg("say")?.Split(':', 4) is { Length: 4 } say) shot.Words = [(-99, 99, int.Parse(say[0]), int.Parse(say[1]), int.Parse(say[2]), say[3].Replace("\\n", "\n"))];
            Record(shot, h, dir, stills, Arg("log") is not null, Arg("as") ?? shot.Name);
        }
    }

    static void Record(Shot shot, Home h, string dir, double[]? stills, bool logOnly, string name)
    {
        shot.Setup(shot);
        var w = shot.World; w.DrainEvents();
        int z = shot.Zoom, frames = (int)Math.Round(shot.Seconds * Fps); double s = S * z;
        var town = new Town(270, 448) { Moon = .42, MoonSpot = (226, 182) }; var bare = new Town(270, 448) { Moon = .42, MoonSpot = (226, 182) };
        var to = new Sheet(PW, PH); var front = new Sheet(PW, PH); var flakes = new uint[PW * PH];
        Process? film = null;
        if (stills is null && !logOnly)
        {
            film = Process.Start(new ProcessStartInfo("ffmpeg", $"-v error -y -threads 2 -f rawvideo -pix_fmt bgra -s {PW}x{PH} -r {Fps} -i - -c:v libx264 -preset medium -crf 14 -pix_fmt yuv420p \"{Path.Combine(dir, name + ".mp4")}\"") { RedirectStandardInput = true })!;
        }
        using var log = new StreamWriter(Path.Combine(dir, name + ".jsonl"));
        double shone = double.NaN; int still = 0;
        for (int i = -(int)Math.Round(shot.Skip * Fps); i < frames; i++)
        {
            for (int q = 0; q < Sub; q++)
            {
                shot.Direct((i * Sub + q) / (double)(Fps * Sub));
                for (int n = 0; n < shot.Fast; n++) { w.Step(1.0 / (Fps * Sub)); shot.Behind.Step(1.0 / (Fps * Sub)); }
                for (int n = 0; n < (shot.Fast > 1 ? 3 : 1); n++) shot.Air?.Step(1.0 / (Fps * Sub));
            }
            if (i < 0) { w.DrainEvents(); continue; }
            Note(log, shot, i, s);
            bool wanted = film is not null || stills?.Contains(Math.Round(i / (double)Fps, 3)) == true || stills?.Any(v => (int)Math.Round(v * Fps) == i) == true;
            if (!wanted) continue;
            if (shone != shot.Hour || town.Weather != shot.Weather) { town.Set(shot.Hour, shot.Weather); shone = shot.Hour; }
            shot.T = i / (double)Fps;
            town.Step(shot.Life + shot.T);
            // As long as it is not all white, a part of the blocks still shows the town without snow.
            if (shot.Snowed < 1 && shot.Air is not null) { bare.Set(shot.Hour, TownWeather.Clear); bare.Step(shot.Life + shot.T); }
            Paint(shot, h, town, shot.Snowed < 1 && shot.Air is not null ? bare : null, to, front, flakes);
            if (film is not null) film.StandardInput.BaseStream.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(to.Px.AsSpan()));
            else File.WriteAllBytes(Path.Combine(dir, $"{name}-{still++}.png"), Png.Encode(to.Px, PW, PH));
        }
        if (film is not null) { film.StandardInput.Close(); film.WaitForExit(); }
        Console.WriteLine($"{name}: {frames} pictures");
    }

    static void Paint(Shot shot, Home h, Town town, Town? bare, Sheet to, Sheet front, uint[] flakes)
    {
        int z = shot.Zoom, cell = Block * z; double s = S * z;
        var (w, back) = (shot.World, shot.Behind);
        double left = shot.Page * W + shot.Left;
        int ox = (int)Math.Round(left * s), oy = (int)Math.Round(shot.Top * s), sx = (int)Math.Round(shot.Left * s);
        // The town stays where it is while the pages move.
        double white = shot.Snowed * 1.25;
        Parallel.For(0, PH, y =>
        {
            int row = Math.Min(town.Rows - 1, (y + oy) / cell), ty = row * town.Columns;
            for (int x = 0; x < PW; x++)
            {
                int col = Math.Clamp((x + sx) / cell, 0, town.Columns - 1);
                // It turns white block by block, what is high up first.
                bool old = bare is not null && (Bayer[(row & 3) * 4 + (col & 3)] + .5) / 16 + .25 * row / town.Rows > white;
                to.Px[y * PW + x] = (old ? bare! : town).Pixels[ty + col];
            }
        });
        foreach (var words in shot.Words) Write(to, words, shot.T);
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
        // Snow is lighter than anything else in the dark.
        var pale = tint.Mix(new Rgb(255, 255, 255), .45);
        void Lay(Rgb tint) { for (int i = 0; i < front.Px.Length; i++) { uint c = front.Px[i]; if (c >> 24 == 0) continue; front.Px[i] = c & 0xFF000000u | (c >> 16 & 255) * (uint)tint.R / 255 << 16 | (c >> 8 & 255) * (uint)tint.G / 255 << 8 | (c & 255) * (uint)tint.B / 255; } to.Blit(front.Px, PW, PH, 0, 0); }
        // Behind the icons: the snow on their far edge, and the flakes.
        front.Clear(0);
        double thick = shot.Snowed;
        if (thick > 0) foreach (var b in back.Snow.Banks) if (!b.IsGround && Along(b.Id, b.X) is { } x) Put(front, Sprites.Snow(b, s), x, b.Y + (shot.Air is null ? (1 - thick) * 16 : 0));
        if (thick > 0) foreach (var b in w.Snow.Banks) if (b.IsGround) Put(front, Sprites.Snow(b, s), b.X, b.Y + (shot.Air is null ? (1 - thick) * 16 : 0));
        Lay(pale);
        if (thick > 0 || shot.Air is not null) { Array.Clear(flakes); (shot.Air ?? back).Snow.DrawFlakes(flakes, PW, PH, left, shot.Top, s); to.Blit(flakes, PW, PH, 0, 0); }
        // The launcher: pages, dock, clock, status bar.
        for (int p = 0; p < h.Pages.Length; p++) { int x = (int)Math.Round((p - shot.Page) * PW) * z - sx; if (x > -PW * z && x < PW) { Art(to, h[$"page{p}@{z}"], x, -oy); if (p == 0) Clock(x); } }
        Art(to, h[$"dock@{z}"], -sx, -oy);
        void Clock(int x)
        {
            int m = (int)(shot.Clock * 60 + 1e-6); string text = $"{m / 60 % 24:00}:{m % 60:00}"; int at = x + h.ClockX * cell;
            foreach (char ch in text) { var b = h[ch == ':' ? "dc" : "d" + ch]; Art(to, b, at, h.ClockY * cell - oy, cell); at += (b.Width - 2 + (ch == ':' ? 0 : h.Q)) * cell - (ch == ':' ? 0 : 0); }
            Art(to, h[$"date{25 + m / 1440}@{z}"], x + h.ClockX * cell, (h.ClockY + 7 * h.Q + 3) * cell - oy);
        }
        // Before the icons: the snow on their near edge, the cats and what they throw about.
        front.Clear(0);
        if (thick > 0) foreach (var b in w.Snow.Banks) if (!b.IsGround && Along(b.Id, b.X) is { } x) Put(front, Sprites.Snow(b, s), x, b.Y + (shot.Air is null ? (1 - thick) * 16 : 0));
        Lay(pale); front.Clear(0);
        foreach (var toy in w.Toys) Put(front, Sprites.Toy(toy, s), toy.X, toy.Y);
        foreach (var c in w.Cats) { var f = c.Render(s); front.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft - ox, f.DeviceTop - oy); }
        Lay(tint); front.Clear(0);
        foreach (var p in w.Particles) if (shot.Fast <= 1 || p.Kind is not (ParticleKind.Breath or ParticleKind.Z)) Put(front, Sprites.Particle(p, s), p.X, p.Y);
        Lay(pale);
        // The phone's three buttons, on the dark below the pier.
        if (z == 1)
        {
            var pen = new Painter(to.Px, PW, PH); var ink = new Rgb(226, 232, 244); double by = PH - 62;
            pen.LineWidth = 5; foreach (int d in new[] { -14, 0, 14 }) pen.StrokeLine(PW * .25 + d, by - 17, PW * .25 + d, by + 17, ink, .8);
            var ring = Enumerable.Range(0, 49).Select(i => (PW * .5 + 19 * Math.Cos(i * Math.PI / 24), by + 19 * Math.Sin(i * Math.PI / 24))).ToList();
            for (int i = 0; i < 48; i++) pen.StrokeLine(ring[i].Item1, ring[i].Item2, ring[i + 1].Item1, ring[i + 1].Item2, ink, .8);
            pen.StrokeLine(PW * .75 + 9, by - 18, PW * .75 - 9, by, ink, .8); pen.StrokeLine(PW * .75 - 9, by, PW * .75 + 9, by + 18, ink, .8);
        }
        // The status bar; and the dot that Android shows where a finger is.
        int min = (int)(shot.Clock * 60 + 1e-6);
        Art(to, h[$"bar{91 - (int)((shot.Clock - 17.3) * 2)}@{z}"], -sx, -oy); Art(to, h[$"t{min / 60 % 24:00}{min % 60:00}@{z}"], 52 * z - sx, 24 * z - oy);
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

    // ------------------------------------------------------------------ words

    /// <summary>Our own letters: nine rows each, two above the small ones and two below the line.</summary>
    static readonly Dictionary<char, string[]> Letters = new Dictionary<char, string>
    {
        ['a'] = "0 0 0110 0001 0111 1001 0111", ['b'] = "1000 1000 1110 1001 1001 1001 1110", ['c'] = "0 0 0111 1000 1000 1000 0111", ['d'] = "0001 0001 0111 1001 1001 1001 0111",
        ['e'] = "0 0 0110 1001 1111 1000 0111", ['f'] = "011 010 111 010 010 010 010", ['g'] = "0 0 0111 1001 1001 1001 0111 0001 1110", ['h'] = "1000 1000 1110 1001 1001 1001 1001",
        ['i'] = "1 0 1 1 1 1 1", ['j'] = "01 00 01 01 01 01 01 01 10", ['k'] = "1000 1000 1001 1010 1100 1010 1001", ['l'] = "1 1 1 1 1 1 1", ['m'] = "0 0 11110 10101 10101 10101 10101",
        ['n'] = "0 0 1110 1001 1001 1001 1001", ['o'] = "0 0 0110 1001 1001 1001 0110", ['p'] = "0 0 1110 1001 1001 1001 1110 1000 1000", ['q'] = "0 0 0111 1001 1001 1001 0111 0001 0001",
        ['r'] = "0 0 101 110 100 100 100", ['s'] = "0 0 0111 1000 0110 0001 1110", ['t'] = "010 010 111 010 010 010 011", ['u'] = "0 0 1001 1001 1001 1001 0111", ['v'] = "0 0 10001 10001 01010 01010 00100",
        ['w'] = "0 0 10101 10101 10101 10101 01010", ['x'] = "0 0 1001 1001 0110 1001 1001", ['y'] = "0 0 1001 1001 1001 1001 0111 0001 1110", ['z'] = "0 0 1111 0001 0110 1000 1111",
        ['M'] = "10001 11011 10101 10101 10001 10001 10001", [','] = "0 0 00 00 00 00 01 01 10", ['.'] = "0 0 0 0 0 0 1", ['\''] = "1 1", ['_'] = "0 0 0 0 0 0 1111", ['@'] = "0 01110 10001 10111 10101 10111 10000 01111",
    }.ToDictionary(e => e.Key, e => e.Value.Split(' '));

    /// <summary>Each letter falls into its place like a flake, one after the other; at the end they all fade.</summary>
    static void Write(Sheet on, (double From, double To, int X, int Y, int Block, string Text) words, double t)
    {
        var (from, to, x0, y0, q, text) = words;
        if (t < from || t > to || text.Length == 0) return;
        double gone = Math.Clamp((to - t) / .3, 0, 1); int n = 0;
        foreach (var (line, row) in text.Split('\n').Select((l, r) => (l, r)))
        {
            int Wide(char c) => c == ' ' ? 3 : Letters[c].Max(r => r.Length) + 1;
            int x = x0 >= 0 ? x0 : PW + x0 - (line.Sum(Wide) - 1) * q;
            foreach (char c in line)
            {
                double u = (t - from - .035 * n++) / .22;
                if (c != ' ' && u > 0)
                {
                    u = Math.Min(1, u); int y = y0 + row * 13 * q - (int)Math.Round((1 - u) * (1 - u) * 5) * q; double a = gone * Math.Min(1, u * 1.6);
                    var art = Letters[c];
                    bool Is(int i, int j) => j >= 0 && j < art.Length && i >= 0 && i < art[j].Length && art[j][i] == '1';
                    // A dark rim keeps them readable on every sky.
                    for (int j = -1; j <= art.Length + 1; j++)
                        for (int i = -1; i <= 6; i++)
                        {
                            bool own = Is(i, j), rim = false;
                            for (int b = -1; b <= 2 && !own; b++) for (int d = -1; d <= 1; d++) rim |= Is(i + d, j - b);
                            if (own || rim) Fill(x + i * q, y + j * q, own ? (j >= 5 ? 0xE4E9F6u : 0xFFFFFFu) : 0x161B33u, own ? a : a * .62);
                        }
                }
                x += Wide(c) * q;
            }
        }
        void Fill(int x, int y, uint c, double a)
        {
            for (int j = Math.Max(0, y); j < Math.Min(PH, y + q); j++)
                for (int i = Math.Max(0, x); i < Math.Min(PW, x + q); i++)
                {
                    uint d = on.Px[j * PW + i]; uint Ch(int n) { double v = d >> n & 255; return (uint)(v + ((c >> n & 255) - v) * a) << n; }
                    on.Px[j * PW + i] = 0xFF000000u | Ch(16) | Ch(8) | Ch(0);
                }
        }
    }

    static readonly byte[] Bayer = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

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
