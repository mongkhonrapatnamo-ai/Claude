// The shots of the clip that shows everything, played by the real engine on a made-up phone: snow and cats on the pages of a home screen,
// over another app and on the lock screen, all six cats, their coats and outfits, food, toys, a snowman, drawing round the icons.
// tools/reel/make_tour.py draws the phone, its icons, the words and the sound around them.
// Usage: dotnet run --project tools/CatPet.Snapshots -c Release -- --tour <outDir> <folder of the cat packs> [shot,shot,...]
// Writes <shot>/b<nnnn>.png (what the wallpaper draws, behind the icons) and f<nnnn>.png (in front of them), 30 a second, with log.jsonl
// (cats, finger, sounds), and layout.json (where the icons are).
using System.Text.Json;
using CatPet.Engine;

static class TourScene
{
    const int Fps = 30, Sub = 4;
    /// <summary>One beat of the music is 16 pictures; every cut falls on one.</summary>
    const double Beat = 16.0 / Fps;
    /// <summary>The phone in dp. Its upper part is behind the title, so pictures begin at Top.</summary>
    const double W = 411, High = 891, Floor = High - 48, Top = 176, S = 2.25;

    sealed class Shot
    {
        public required string Name;
        public required int Beats;
        public double Scale = S, Wide = W, Upper = Top, Lower = High;
        public required Action<Shot> Setup;
        /// <summary>Called before every step with the time in the shot.</summary>
        public required Action<double> Direct;
        public CatWorld World = null!;
        /// <summary>The half of the snow that is behind the icons, and the flakes.</summary>
        public CatWorld? Behind;
        public bool Phone = true, Ice, Flakes = true, InFront;
        public double Left;
        public (double X, double Y, bool Down)? Finger;
        /// <summary>What the clip is to say or light up now.</summary>
        public string Note = "";
    }

    sealed class Cats6(string dir)
    {
        ModelPack Get(string name) => ModelPack.LoadZip(Path.Combine(dir, name + ".auracat"));
        public ModelPack Pixel => field ??= Get("bualoy-pixel");
        public ModelPack Moji => field ??= Get("moji-ai");
        public ModelPack Smooth => field ??= Get("bualoy-smooth");
        public ModelPack Saimai => field ??= Get("saimai-smooth");
        public ModelPack Kalamae => field ??= Get("kalamae-smooth");
        public ModelPack Furry => field ??= Get("bualoy-3d");
        public ModelPack[] All => [Pixel, Moji, Smooth, Saimai, Kalamae, Furry];
    }

    // ------------------------------------------------------------------ the pages

    sealed record Spot(string Id, string Kind, double X0, double Y0, double X1, double Y1);
    static double Column(int c) => W / 2 + (c - 1.5) * 92;
    static Spot Icon(string id, int c, double y) => new(id, "icon", Column(c) - 29, y, Column(c) + 29, y + 58);
    static readonly Spot[][] Pages =
    [
        [Icon("a0", 0, 455), Icon("a1", 1, 455), Icon("a2", 2, 455), Icon("a3", 3, 455), Icon("a4", 0, 557), Icon("a5", 3, 557), new("a6", "clock", Column(1) - 29, 557, Column(2) + 29, 615), new("bar", "bar", 38, 666, 373, 714)],
        [new("b0", "weather", 38, 455, 219, 615), Icon("b1", 2, 455), Icon("b2", 3, 455), Icon("b3", 2, 557), Icon("b4", 3, 557), Icon("b5", 0, 660), Icon("b6", 1, 660), Icon("b7", 3, 660)],
        [new("c0", "photo", 38, 455, 373, 575), Icon("c1", 0, 620), Icon("c2", 1, 620), Icon("c3", 2, 620), Icon("c4", 3, 620)],
        [new("e0", "clock", 176, 470, 373, 540)],
    ];
    static readonly Spot[] Dock = [Icon("d0", 0, 757), Icon("d1", 1, 757), Icon("d2", 2, 757), Icon("d3", 3, 757)];

    static List<Surface> Tops(double wider, params int[] pages) =>
        [.. pages.SelectMany((p, i) => Pages[p].Concat(Dock).Select(b => new Surface($"{i}:{b.Id}", SurfaceKind.Widget, i * W + b.X0 - wider, i * W + b.X1 + wider, b.Y0)))];

    // ------------------------------------------------------------------ worlds

    static CatWorld NewWorld(int seed, double wide, double high, double floor, IEnumerable<ModelPack> packs, double size = 1)
    {
        var w = new CatWorld(seed, () => new DateTime(2026, 12, 24, 20, 0, 0)) { Scale = size, Climbs = true, FollowCursor = false, SeasonFurniture = false, SeasonOutfits = false };
        foreach (var p in packs) w.Models.Add(p);
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, wide, high), new RectD(0, 0, wide, floor))]);
        w.Snow.Style = SnowStyle.Soft; w.Snow.Settled = true;
        return w;
    }

    /// <summary>The phone with these pages side by side, snow on everything.</summary>
    static void Home(Shot s, Cats6 k, int seed, SnowStyle style, params int[] pages)
    {
        double wide = Math.Max(1, pages.Length) * W;
        s.Behind = NewWorld(seed + 50, wide, High, Floor, [], 1);
        s.Behind.Snow.Style = style; s.Behind.Snow.Caps = SnowCaps.Behind; s.Behind.SetSurfaces(Tops(4, pages)); s.Behind.Snow.On = true; s.Behind.Snow.Lay();
        for (int i = 0; i < 14 * 30; i++) s.Behind.Step(1 / 30.0);
        s.World = NewWorld(seed, wide, High, Floor, k.All);
        s.World.KeepInView = true;
        s.World.Snow.Style = style; s.World.Snow.Caps = SnowCaps.Front; s.World.SetSurfaces(Tops(3, pages)); s.World.Snow.On = true; s.World.Snow.Lay();
    }

    static CatProfile Look(ModelPack pack, int preset = 0, string? wear = null) => Desk.Moji(pack, p => { if (preset > 0) CatProfile.Presets[preset].Apply(p); if (wear is not null) p.Wear(wear); });

    static void Fed(CatWorld w, double food = 95) { foreach (var c in w.Cats) (c.Needs.Energy, c.Needs.Food, c.Needs.Fun) = (90, food, 60); }

    /// <summary>Lets time pass before the shot begins, everybody in the pose given.</summary>
    static void Settle(CatWorld w, double seconds, Func<Cat, CatState>? pose = null)
    {
        for (int i = 0; i < seconds * 30; i++)
        {
            Fed(w);
            foreach (var c in w.Cats) Hold(w, c, pose?.Invoke(c) ?? CatState.Sit);
            w.Step(1 / 30.0);
        }
    }

    static void Hold(CatWorld w, Cat c, CatState state)
    {
        if (c.IsAirborne || c.LandT > 0 || c.Wall is not null) return;
        if (c.State != state) w.Force(c, state);
        c.Dur = 99;
    }

    static void Leap(CatWorld w, Cat c, double x, double y, double seconds)
    {
        c.KeepState = false; w.Force(c, CatState.Hunt); c.Data.Jumped = true;
        c.Facing = x > c.X ? 1 : -1;
        w.JumpTo(c, x, y, seconds);
    }

    static void Stroll(CatWorld w, Cat c, double to, bool run = false) { w.Force(c, run ? CatState.Run : CatState.Walk); c.Data.Tx = to; c.Dur = 99; c.Facing = to > c.X ? 1 : -1; }

    static bool At(double t, double beat) => t >= beat * Beat - 1e-9 && t < beat * Beat + 1.0 / (Fps * Sub) - 1e-9;
    static double Ease(double u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }

    // ------------------------------------------------------------------ the shots

    static Shot Hook(Cats6 k)
    {
        Cat walker = null!, sitter = null!, jumper = null!, sleeper = null!; Shot s = null!;
        return s = new Shot
        {
            Name = "hook", Beats = 8,
            Setup = q =>
            {
                Home(q, k, 5, SnowStyle.Soft, 0); var w = q.World;
                walker = w.AddCat(Look(k.Pixel, wear: "christmas"), 90); sitter = w.AddCat(Look(k.Smooth), 200); jumper = w.AddCat(Look(k.Kalamae), 330); sleeper = w.AddCat(Look(k.Saimai), 60);
                w.Place(walker, 96, "0:bar"); w.Place(sitter, Column(2), "0:a2"); w.Place(sleeper, Column(0), "0:a4", CatState.Loaf); w.Place(jumper, 352);
                sitter.Facing = -1; jumper.Facing = -1; walker.Facing = 1;
                Settle(w, 6, c => c == sleeper ? CatState.Loaf : CatState.Sit);
                sitter.Facing = -1; jumper.Facing = -1;
                Stroll(w, walker, 320); for (int i = 0; i < 12; i++) w.Step(1 / 60.0);
            },
            Direct = t =>
            {
                var w = s.World;
                Hold(w, sleeper, CatState.Loaf);
                if (walker.State != CatState.Walk) Hold(w, walker, CatState.Sit);
                if (At(t, 3)) { w.Force(sitter, CatState.Meow); sitter.Dur = 1.1; } else if (sitter.State != CatState.Meow) Hold(w, sitter, CatState.Sit);
                if (At(t, 1.6)) Leap(w, jumper, Column(3), 757, .5);
                else if (At(t, 4.4)) Leap(w, jumper, Column(3), 557, .62);
                else Hold(w, jumper, CatState.Sit);
            },
        };
    }

    static Shot Swipe(Cats6 k)
    {
        Cat runner = null!, sitter = null!, far = null!, third = null!; Shot s = null!;
        // From, to, and when the finger comes down (beats).
        (int A, int B, double T)[] turns = [(0, 1, 1), (1, 2, 4.2), (2, 1, 6.2)];
        return s = new Shot
        {
            Name = "swipe", Beats = 8,
            Setup = q =>
            {
                Home(q, k, 8, SnowStyle.Soft, 0, 1, 2); var w = q.World;
                runner = w.AddCat(Look(k.Smooth, wear: "winter"), 250); sitter = w.AddCat(Look(k.Pixel), 100); far = w.AddCat(Look(k.Saimai), W + 100); third = w.AddCat(Look(k.Furry), 2 * W + 200);
                w.Place(runner, 300); w.Place(sitter, Column(1), "0:a1"); w.Place(far, W + 128, "1:b0", CatState.Loaf); w.Place(third, 2 * W + 205, "2:c0");
                runner.Facing = 1; sitter.Facing = 1; third.Facing = -1;
                Settle(w, 6, c => c == far ? CatState.Loaf : CatState.Sit);
                runner.Facing = 1; third.Facing = -1; sitter.Facing = 1;
                Stroll(w, runner, 2 * W - 60, run: true); for (int i = 0; i < 8; i++) w.Step(1 / 60.0);
            },
            Direct = t =>
            {
                var w = s.World;
                if (runner.State != CatState.Run) Hold(w, runner, CatState.Sit);
                Hold(w, sitter, CatState.Sit); Hold(w, far, CatState.Loaf);
                if (At(t, 5)) { w.Force(third, CatState.Meow); third.Dur = 1; } else if (third.State != CatState.Meow) Hold(w, third, CatState.Sit);
                s.Finger = null;
                foreach (var (a, b, at) in turns)
                {
                    // The finger draws the page more than half of the way, then it glides on like those of a phone.
                    double u = t - at * Beat, way = Math.Sign(b - a) * 230;
                    if (u < -.12) continue;
                    double hand = Math.Clamp(u / .2, 0, 1); hand = hand * hand * (2 - hand);
                    double x = W / 2 + way / 2 - way * hand;
                    if (u < .32) s.Finger = (x, 600, u is > 0 and < .2);
                    double page = u < .2 ? a + way * hand / W : b + (a + way / W - b) * Math.Pow(1 - Math.Clamp((u - .2) / .5, 0, 1), 5);
                    if (u > 0) s.Left = page * W;
                }
            },
        };
    }

    static Shot Everyone(Cats6 k)
    {
        var cats = new List<Cat>(); Shot s = null!;
        (ModelPack Pack, CatState Pose, CatState Then)[] who =
        [
            (k.Pixel, CatState.Sit, CatState.Meow), (k.Smooth, CatState.Groom, CatState.Groom), (k.Moji, CatState.Knead, CatState.Stretch),
            (k.Saimai, CatState.Stretch, CatState.Loaf), (k.Kalamae, CatState.Sit, CatState.Yawn), (k.Furry, CatState.Loaf, CatState.Sleep),
        ];
        const double wide = 330, high = 1920 / (1080 / wide);
        double Y(int i) => new[] { 232.0, 342, 452 }[i / 2];
        return s = new Shot
        {
            Name = "cats", Beats = 8, Scale = 1080 / wide, Wide = wide, Upper = 0, Lower = high, Phone = false,
            Setup = q =>
            {
                var w = q.World = NewWorld(3, wide, high, high - 4, k.All, .94);
                w.Snow.Caps = SnowCaps.Front;
                w.SetSurfaces(Enumerable.Range(0, 6).Select(i => new Surface("s" + i, SurfaceKind.Widget, i % 2 == 0 ? 22 : 176, i % 2 == 0 ? 154 : 308, Y(i))));
                w.Snow.On = true; w.Snow.Lay();
                for (int i = 0; i < 10 * 30; i++) w.Step(1 / 30.0);
            },
            Direct = t =>
            {
                var w = s.World;
                for (int i = 0; i < 6; i++)
                {
                    if (At(t, i * .75))
                    {
                        // In from the side.
                        var c = w.AddCat(Look(who[i].Pack), i % 2 == 0 ? -46 : wide + 46);
                        c.X = i % 2 == 0 ? -46 : wide + 46; c.Y = Y(i) + 6;
                        Leap(w, c, i % 2 == 0 ? 136 : 194, Y(i), .5);
                        cats.Add(c);
                    }
                    if (i >= cats.Count) continue;
                    var q = cats[i]; var pose = t > (5.5 + i * .12) * Beat ? who[i].Then : who[i].Pose;
                    if (!q.IsAirborne && q.Y > high - 20) w.Place(q, i % 2 == 0 ? 88 : 242, "s" + i);
                    Fed(w); Hold(w, q, pose);
                    q.Facing = i % 2 == 0 ? 1 : -1;
                }
                s.Note = cats.Count.ToString();
            },
        };
    }

    static Shot Dress(Cats6 k)
    {
        Cat a = null!, b = null!; Shot s = null!; int now = -1;
        const double wide = 186, high = 1920 / (1080 / wide), floor = 1400 / (1080 / wide);
        return s = new Shot
        {
            Name = "dress", Beats = 8, Scale = 1080 / wide, Wide = wide, Upper = 0, Lower = high, Phone = false, Flakes = false,
            Setup = q =>
            {
                var w = q.World = NewWorld(6, wide, high, floor, k.All, 1);
                a = w.AddCat(Look(k.Moji), 50); b = w.AddCat(Look(k.Smooth), 136);
                a.Facing = 1; b.Facing = -1;
                Settle(w, 2); a.Facing = 1; b.Facing = -1;
            },
            Direct = t =>
            {
                var w = s.World;
                // A coat on every half beat, then an outfit on each beat.
                int step = (int)(t / Beat / .5 + 1e-6);
                if (step != now)
                {
                    now = step;
                    if (step < 8) { a.Profile = Look(k.Moji, step); b.Profile = Look(k.Smooth, (step + 4) % 8); s.Note = CatProfile.Presets[step].Name; }
                    else
                    {
                        var o = CatProfile.Outfits[1 + (step - 8) % 7];
                        a.Profile = Look(k.Moji, 0, o.Key); b.Profile = Look(k.Smooth, 2, o.Key); s.Note = o.Name;
                    }
                }
                foreach (var c in w.Cats) { Hold(w, c, CatState.Sit); }
                a.Facing = 1; b.Facing = -1;
                if (At(t, 7.4)) { w.Force(a, CatState.Meow); a.Dur = 1; }
            },
        };
    }

    static Shot Pet(Cats6 k)
    {
        Cat loved = null!, lifted = null!, third = null!; Shot s = null!; bool down = false; double x = 0, y = 0;
        // A finger held on one cat, moving a little: it is stroked. Then one drags another cat up from the ground and lets go over an icon.
        const double from = 1.0, to = 3.1, grab = 3.75, off = 5.0;
        var icon = Pages[2][3]; double put = (icon.X0 + icon.X1) / 2;
        return s = new Shot
        {
            Name = "pet", Beats = 6,
            Setup = q =>
            {
                Home(q, k, 12, SnowStyle.Soft, 2); var w = q.World;
                loved = w.AddCat(Look(k.Furry), 200); lifted = w.AddCat(Look(k.Moji), 110); third = w.AddCat(Look(k.Kalamae), 350);
                w.Place(loved, 196, "0:c0"); w.Place(lifted, 112); w.Place(third, Column(3), "0:d3", CatState.Loaf);
                Settle(w, 6, c => c == third ? CatState.Loaf : CatState.Sit); loved.Facing = 1; lifted.Facing = 1; third.Facing = -1;
            },
            Direct = t =>
            {
                var w = s.World; double b = t / Beat; Fed(w);
                Hold(w, third, CatState.Loaf);
                if (b < from + .4 || b > to + .6) { if (loved.State != CatState.Pet) Hold(w, loved, CatState.Sit); }
                if (b < grab) Hold(w, lifted, CatState.Sit);
                else if (b > off && !lifted.IsAirborne && lifted.LandT <= 0 && lifted.State != CatState.Meow) { if (b < 5.5) { w.Force(lifted, CatState.Meow); lifted.Dur = 1; } else Hold(w, lifted, CatState.Sit); }
                bool press = false; s.Finger = null;
                if (b > from - .5 && b < to + .2)
                {
                    double e = Ease((b - from + .5) / .5), u = Math.Max(0, t - from * Beat);
                    (x, y) = (loved.X + 4 + 60 * (1 - e) + 6 * Math.Sin(u * 9), loved.Y - 70 + 60 * (1 - e)); press = b >= from && b < to;
                }
                else if (b > grab - .5 && b < off + .25)
                {
                    double e = Ease((b - grab + .5) / .5), u = Ease((b - grab - .15) / 1.0), hop = 26 * Math.Sin(Math.PI * u);
                    (x, y) = (112 + 8 + (put - 120) * u + 70 * (1 - e), Floor - 40 + 50 * (1 - e) - (Floor - 40 - 530) * u - hop); press = b >= grab && b < off;
                }
                else { down = false; return; }
                if (press && !down) w.Pointer(PointerAction.Down, x, y, true, w.Time);
                else if (press) w.Pointer(PointerAction.Move, x, y, true, w.Time);
                else if (down) w.Pointer(PointerAction.Up, x, y, true, w.Time + .2);
                down = press; s.Finger = (x, y, press);
            },
        };
    }

    static Shot Climb(Cats6 k)
    {
        Cat side = null!, up = null!, down = null!; Shot s = null!;
        return s = new Shot
        {
            Name = "climb", Beats = 6,
            Setup = q =>
            {
                for (int of = 1; ; of++)
                {
                    var w = q.World = NewWorld(of, W, High, Floor, k.All);
                    w.KeepInView = true;
                    w.SetWalls([new ClimbWall("edge0", 0, 24, Floor, 1), new ClimbWall("edge1", W, 24, Floor, -1)]);
                    side = w.AddCat(Look(k.Pixel, wear: "christmas"), W - 70); up = w.AddCat(Look(k.Smooth, wear: "reindeer"), 150); down = w.AddCat(Look(k.Kalamae, wear: "winter"), 90);
                    w.Place(side, W - 70); w.Place(up, 170); w.Place(down, 78); down.Facing = 1;
                    w.Force(side, CatState.Climb); w.ClimbsUp = true; w.Force(up, CatState.Climb);
                    bool good = false;
                    for (int i = 0; i < 20 * 30 && !good; i++)
                    {
                        Fed(w); Hold(w, down, CatState.Sit);
                        w.Step(1 / 30.0);
                        good = side.Wall is { Wall: "edge1" } && side.Y is > 640 and < 700 && up.Wall is { Wall: null } && up.Y is > 660 and < 760 && up.X is > 140 and < 230;
                    }
                    if (!good) continue;
                    // They have to be climbing still at the end.
                    break;
                }
                q.Flakes = false;
            },
            Direct = t => { Fed(s.World); if (At(t, 2)) { s.World.Force(down, CatState.Meow); down.Dur = 1; } else if (down.State != CatState.Meow) Hold(s.World, down, CatState.Sit); },
        };
    }

    static Shot Food(Cats6 k)
    {
        Cat left = null!, right = null!, wild = null!; Shot s = null!; Decor grass = null!;
        return s = new Shot
        {
            Name = "food", Beats = 6, InFront = true,
            Setup = q =>
            {
                Home(q, k, 4, SnowStyle.Soft, 1); var w = q.World;
                grass = w.AddDecor(DecorKind.CatGrass, 338)!;
                left = w.AddCat(Look(k.Smooth), 30); right = w.AddCat(Look(k.Moji), 232); wild = w.AddCat(Look(k.Pixel), 300);
                w.Place(left, 38); w.Place(right, 222); left.Facing = 1; right.Facing = -1;
                w.GoToSpot(wild, grass, null, CatState.Nibble);
                for (int i = 0; i < 5 * 60; i++) { Fed(w); Hold(w, left, CatState.Sit); Hold(w, right, CatState.Sit); if (wild.State is not (CatState.Nibble or CatState.GoTo) && !wild.IsAirborne) w.GoToSpot(wild, grass, null, CatState.Nibble); w.Step(1 / 60.0); }
                left.Facing = 1; right.Facing = -1;
            },
            Direct = t =>
            {
                var w = s.World;
                s.Finger = t < 1.1 * Beat ? (128, 815 - 60 * (1 - Ease(t / Beat * 2)), t > .45 * Beat && t < .8 * Beat) : null;
                if (At(t, .5)) { left.Needs.Food = right.Needs.Food = 20; w.Feed(128); }
                if (t > .5 * Beat) { foreach (var c in new[] { left, right }) { c.Needs.Food = 30; if (c.State != CatState.Eat && !c.IsAirborne) w.Force(c, CatState.Eat); } w.Bowl!.Food = Math.Max(w.Bowl.Food, .55); }
                else { Hold(w, left, CatState.Sit); Hold(w, right, CatState.Sit); }
                if (wild.State is not (CatState.Nibble or CatState.GoTo) && !wild.IsAirborne) w.GoToSpot(wild, grass, null, CatState.Nibble);
            },
        };
    }

    static Shot Play(Cats6 k)
    {
        Cat hunter = null!, other = null!, high = null!, sleeper = null!; Shot s = null!; Decor tree = null!, bed = null!;
        return s = new Shot
        {
            Name = "play", Beats = 8, InFront = true,
            Setup = q =>
            {
                Home(q, k, 14, SnowStyle.Soft, 3); var w = q.World;
                tree = w.AddDecor(DecorKind.CatTree, 74)!; bed = w.AddDecor(DecorKind.Bed, 352)!;
                high = w.AddCat(Look(k.Saimai), 74); sleeper = w.AddCat(Look(k.Kalamae), 340); hunter = w.AddCat(Look(k.Moji), 170); other = w.AddCat(Look(k.Smooth), 262);
                w.GoToSpot(high, tree, tree.Spans[2].Id, CatState.Loaf); w.GoToSpot(sleeper, bed, null, CatState.Sleep);
                for (int i = 0; i < 12 * 60; i++) { Fed(w); Rest(); Hold(w, hunter, CatState.Sit); Hold(w, other, CatState.Sit); w.Step(1 / 60.0); }
                hunter.Facing = -1; other.Facing = -1;
            },
            Direct = t =>
            {
                var w = s.World; Rest(); Fed(w);
                void Throw(ToyKind kind, double x, double vx, double vy) { var y = w.AddToy(kind, x)!; (y.X, y.Y, y.Vx, y.Vy) = (x, 640, vx, vy); }
                if (At(t, 0)) { Throw(ToyKind.Ball, 330, -150, -60); w.Force(hunter, CatState.Play); w.Force(other, CatState.Play); }
                if (At(t, 1.5)) Throw(ToyKind.Yarn, 120, 120, -40);
                if (At(t, 2.5)) Throw(ToyKind.Mouse, 300, -60, 0);
                if (t < 4 * Beat) { foreach (var c in new[] { hunter, other }) if (c.State != CatState.Play && !c.IsAirborne) w.Force(c, CatState.Play); s.Finger = null; return; }
                double u = t - 4 * Beat, x = 215 + 92 * Math.Sin(u * 3.3), y = 640 + 26 * Math.Sin(u * 6.6 + 1);
                w.SetCursor(x, y); if (At(t, 4)) { w.ClearToys(); w.ToggleWand(); }
                s.Finger = (x, y, true);
                foreach (var c in new[] { hunter, other }) if (c.State != CatState.Wand && !c.IsAirborne && c.LandT <= 0) w.Force(c, CatState.Wand);
            },
        };
        void Rest()
        {
            var w = s.World;
            if (high.PlatformId == tree.Spans[2].Id) Hold(w, high, CatState.Loaf); else if (high.State != CatState.GoTo && !high.IsAirborne) w.GoToSpot(high, tree, tree.Spans[2].Id, CatState.Loaf);
            if (sleeper.State is not (CatState.Sleep or CatState.GoTo) && !sleeper.IsAirborne) w.GoToSpot(sleeper, bed, null, CatState.Sleep); else if (sleeper.State == CatState.Sleep) sleeper.Dur = 999;
        }
    }

    static Shot Snowman(Cats6 k)
    {
        Cat a = null!, b = null!; Shot s = null!;
        // The finger's way for each of the three balls: pushed along the ground, lifted, and put on top of the others.
        const double at = 206;
        (double A, double B, double T, double Long)[] rolls = [(392, 214, .25, 2.4), (24, 190, 2.9, 2.3), (388, 226, 5.4, 2.2)];
        bool down = false; double lift = 0, tx = at, ty = 0;
        return s = new Shot
        {
            Name = "snowman", Beats = 10,
            Setup = q =>
            {
                Home(q, k, 9, SnowStyle.Soft, 0); var w = q.World;
                a = w.AddCat(Look(k.Moji, wear: "winter"), 60); b = w.AddCat(Look(k.Furry), 350);
                w.Place(a, Column(0), "0:d0"); w.Place(b, Column(3), "0:d3"); a.Facing = 1; b.Facing = -1;
                Settle(w, 6); a.Facing = 1; b.Facing = -1;
            },
            Direct = t =>
            {
                var w = s.World; Fed(w);
                foreach (var c in new[] { a, b }) { if (t > 8.2 * Beat && c.State != CatState.Meow && t < 8.3 * Beat) { w.Force(c, CatState.Meow); c.Dur = 1.1; } else if (c.State != CatState.Meow) Hold(w, c, CatState.Sit); }
                a.Facing = 1; b.Facing = -1;
                s.Finger = null;
                foreach (var (from, to, start, length) in rolls)
                {
                    double u = (t - start * Beat) / (length * Beat);
                    if (u < -.12 || u > 1.08) continue;
                    double x, y;
                    if (u < .62) { double e = Ease(u / .62); (x, y) = (from + (to - from) * e, Floor - 6); lift = 0; }
                    else
                    {
                        if (lift == 0) { lift = 1; var top = w.Toys.Where(o => o.Kind == ToyKind.Snowball && !o.IsHeld).OrderBy(o => o.Y).FirstOrDefault(); (tx, ty) = top is null ? (at, Floor - 20) : (top.X, top.Y - top.R - 12); }
                        double e = Ease((u - .62) / .38), hop = 74 * Math.Sin(Math.PI * Math.Min(1, e));
                        (x, y) = (to + (tx - to) * e, Floor - 6 + (ty - Floor + 6) * e - hop);
                    }
                    bool now = u is >= 0 and < 1;
                    if (now && !down) w.Pointer(PointerAction.Down, x, y, true, w.Time);
                    else if (now) w.Pointer(PointerAction.Move, x, y, true, w.Time);
                    else if (down) w.Pointer(PointerAction.Up, x, y, true, w.Time + .2);
                    down = now; s.Finger = (x, y, now);
                }
            },
        };
    }

    static Shot Style(Cats6 k, string name, SnowStyle? style)
    {
        Cat a = null!, b = null!; Shot s = null!;
        return s = new Shot
        {
            Name = name, Beats = 6,
            Setup = q =>
            {
                Home(q, k, 21, style ?? SnowStyle.Soft, 1); var w = q.World;
                a = w.AddCat(Look(k.Pixel), 128); b = w.AddCat(Look(k.Saimai), 300);
                w.Place(a, 128, "0:b0"); w.Place(b, 250); a.Facing = 1; b.Facing = -1;
                Settle(w, 8); a.Facing = 1; b.Facing = -1;
                if (style is null) { q.Behind!.Snow.On = false; w.Snow.On = false; for (int i = 0; i < 6 * 30; i++) { q.Behind.Step(1 / 30.0); Hold(w, a, CatState.Sit); Hold(w, b, CatState.Sit); w.Step(1 / 30.0); } a.Facing = 1; b.Facing = -1; q.Flakes = false; }
            },
            Direct = t => { Fed(s.World); Hold(s.World, a, CatState.Sit); Hold(s.World, b, CatState.Sit); a.Facing = 1; b.Facing = -1; },
        };
    }

    static Shot Draw(Cats6 k)
    {
        Cat c = null!; Shot s = null!; var lit = new List<string>(); int had = -1;
        // Over the dock in one stroke, round one icon, along the search bar.
        Spot icon = Pages[0][2]; double cx = (icon.X0 + icon.X1) / 2, cy = (icon.Y0 + icon.Y1) / 2;
        return s = new Shot
        {
            Name = "draw", Beats = 6,
            Setup = q =>
            {
                Home(q, k, 31, SnowStyle.Soft, 0); var w = q.World;
                c = w.AddCat(Look(k.Pixel), 200); w.Place(c, 330); c.Facing = -1;
                w.SetSurfaces([]); q.Behind!.SetSurfaces([]);
                Settle(w, 3); c.Facing = -1; q.Behind.Step(1); w.Step(.02);
            },
            Direct = t =>
            {
                var w = s.World; double b = t / Beat; Fed(w);
                s.Finger = null;
                if (b is > .3 and < 2.1) { double e = Ease((b - .5) / 1.35); double x = 44 + 322 * e; s.Finger = (x, 787, b is > .5 and < 1.85); if (b > .5) foreach (var d in Dock) if (x > (d.X0 + d.X1) / 2 && !lit.Contains(d.Id)) lit.Add(d.Id); }
                else if (b is > 2.2 and < 3.8) { double e = Ease((b - 2.35) / 1.2), g = -1.9 + e * 6.5; s.Finger = (cx + 43 * Math.Cos(g), cy + 43 * Math.Sin(g), b is > 2.35 and < 3.55); if (e >= .99 && !lit.Contains(icon.Id)) lit.Add(icon.Id); }
                else if (b is > 3.9 and < 4.9) { double e = Ease((b - 4) / .7); s.Finger = (70 + 270 * e, 690, b is > 4 and < 4.7); if (e > .5 && !lit.Contains("bar")) lit.Add("bar"); }
                if (lit.Count != had)
                {
                    had = lit.Count;
                    w.SetSurfaces(Tops(3, 0).Where(f => lit.Contains(f.Id[2..]))); s.Behind!.SetSurfaces(Tops(4, 0).Where(f => lit.Contains(f.Id[2..])));
                }
                s.Note = string.Join(",", lit);
                if (At(t, 5)) Leap(w, c, 300, 666, .55); else Hold(w, c, CatState.Sit);
            },
        };
    }

    static Shot Locked(Cats6 k)
    {
        Cat[] c = []; Shot s = null!;
        return s = new Shot
        {
            Name = "lock", Beats = 6, Ice = true,
            Setup = q =>
            {
                Home(q, k, 41, SnowStyle.Soft); var w = q.World; w.SetSurfaces([]);
                w.AddDecor(DecorKind.XmasTree, 74);
                c = [w.AddCat(Look(k.Saimai), 168), w.AddCat(Look(k.Moji, wear: "winter"), 352), w.AddCat(Look(k.Pixel, wear: "christmas"), 262)];
                w.Place(c[0], 168); w.Place(c[1], 354); w.Place(c[2], 254); c[0].Facing = 1; c[1].Facing = -1; c[2].Facing = 1;
                Settle(w, 12, x => x == c[0] ? CatState.Loaf : CatState.Sit);
                c[1].Facing = -1; w.Force(c[2], CatState.Snow);
            },
            Direct = t =>
            {
                var w = s.World; Fed(w); Hold(w, c[0], CatState.Loaf);
                if (At(t, 3)) { w.Force(c[1], CatState.Meow); c[1].Dur = 1.1; } else if (c[1].State != CatState.Meow) Hold(w, c[1], CatState.Sit);
                if (c[2].State != CatState.Snow && !c[2].IsAirborne && c[2].LandT <= 0) w.Force(c[2], CatState.Snow);
            },
        };
    }

    static Shot Outro(Cats6 k)
    {
        var up = new List<Cat>(); var low = new List<Cat>(); Shot s = null!;
        const double wide = 360, high = 1920 / 3.0, floor = 1476 / 3.0, plate = 560 / 3.0;
        return s = new Shot
        {
            Name = "outro", Beats = 10, Scale = 3, Wide = wide, Upper = 0, Lower = high, Phone = false,
            Setup = q =>
            {
                var w = q.World = NewWorld(17, wide, high, floor, k.All, .92);
                w.Snow.Caps = SnowCaps.Front;
                w.SetSurfaces([new Surface("plate", SurfaceKind.Widget, 38, wide - 38, plate)]);
                w.Snow.On = true; w.Snow.Lay();
                w.AddDecor(DecorKind.Gift, 40); w.AddDecor(DecorKind.Snowman, 318);
                foreach (var (p, o, x) in new[] { (k.Moji, "christmas", 88.0), (k.Smooth, "winter", 180.0), (k.Kalamae, "reindeer", 272.0) }) { var c = w.AddCat(Look(p, 0, o), x); w.Place(c, x, "plate"); up.Add(c); }
                foreach (var (p, o, x) in new[] { (k.Pixel, "christmas", 106.0), (k.Saimai, "ribbon", 178.0), (k.Furry, "royal", 246.0) }) { var c = w.AddCat(Look(p, 0, o), x); w.Place(c, x); low.Add(c); }
                Settle(w, 14); Face();
            },
            Direct = t =>
            {
                var w = s.World; Fed(w);
                (double T, Cat C)[] cue = [(1, up[0]), (2, low[1]), (3, up[2]), (4, low[0]), (5, up[1]), (6, low[2]), .. up.Concat(low).Select(c => (8.0, c))];
                foreach (var (at, c) in cue) if (At(t, at)) { w.Force(c, CatState.Meow); c.Dur = 1; }
                foreach (var c in w.Cats) if (c.State != CatState.Meow || c.T > c.Dur - .04) Hold(w, c, CatState.Sit);
                Face();
            },
        };
        void Face() { foreach (var c in s.World.Cats) c.Facing = c.X < wide / 2 - 1 ? 1 : -1; }
    }

    // ------------------------------------------------------------------ recording

    public static void Write(string dir, string packs, string? only)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "layout.json"), JsonSerializer.Serialize(new { pages = Pages, dock = Dock, w = W, high = High, floor = Floor, top = Top, s = S }));
        Func<Cats6, Shot>[] shots = [Hook, Swipe, Everyone, Dress, Pet, Climb, Food, Play, Snowman, k => Style(k, "soft", SnowStyle.Soft), k => Style(k, "pixel", SnowStyle.Pixel), k => Style(k, "none", null), Draw, Locked, Outro];
        var names = only?.Split(',');
        // Every shot has packs of its own: a pack keeps pictures it has drawn.
        Parallel.ForEach(shots, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, make =>
        {
            var s = make(new Cats6(packs));
            if (names is null || names.Contains(s.Name)) Record(s, dir);
        });
        File.WriteAllBytes(Path.Combine(dir, "meow.wav"), SoundSynth.Meow(1));
        File.WriteAllBytes(Path.Combine(dir, "purr.wav"), SoundSynth.PurrLoop());
    }

    static void Record(Shot shot, string root)
    {
        string dir = Path.Combine(root, shot.Name);
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
        shot.Setup(shot);
        var w = shot.World; w.DrainEvents();
        double s = shot.Scale;
        int pw = (int)Math.Round(shot.Wide * s), ph = (int)Math.Round((shot.Lower - shot.Upper) * s), frames = shot.Beats * 16;
        var back = new Sheet(pw, ph); var front = new Sheet(pw, ph); var flakes = new uint[pw * ph];
        uint[]? ice = shot.Ice ? Ice(pw, ph, s, shot.Upper) : null;
        using var log = new StreamWriter(Path.Combine(dir, "log.jsonl"));
        for (int i = 0; i < frames; i++)
        {
            for (int k = 0; k < Sub; k++)
            {
                double t = (i * Sub + k) / (double)(Fps * Sub);
                shot.Direct(t);
                w.Step(1.0 / (Fps * Sub)); shot.Behind?.Step(1.0 / (Fps * Sub));
            }
            back.Clear(0); front.Clear(0); Array.Clear(flakes);
            double left = shot.Left, top = shot.Upper;
            int ox = (int)Math.Round(left * s), oy = (int)Math.Round(top * s);
            void Put(Sheet to, Sprite? sp, double x, double y) { if (sp is null) return; var (px, py) = sp.DevicePosition(x, y, s); to.Blit(sp.Pixels, sp.Width, sp.Height, px - ox, py - oy); }
            var air = shot.Behind ?? w;
            if (shot.Flakes) { air.Snow.DrawFlakes(flakes, pw, ph, left, top, s); back.Blit(flakes, pw, ph, 0, 0); }
            if (!shot.InFront) foreach (var d in w.Furniture) if (!d.IsRolled) Put(back, Sprites.DecorBack(d, s, w.Time), d.X, d.Y);
            foreach (var b in w.Snow.Banks) if (b.IsGround) Put(back, Sprites.Snow(b, s), b.X, b.Y);
            if (shot.Phone && w.Snow.On) Under(back, s, (Floor - top) * s);
            if (shot.Behind is { } far) foreach (var b in far.Snow.Banks) if (!b.IsGround && Along(b) is { } x) Put(back, Sprites.Snow(b, s), x, b.Y);
            foreach (var b in w.Snow.Banks) if (!b.IsGround && Along(b) is { } x) Put(front, Sprites.Snow(b, s), x, b.Y);
            // The dock stays where it is while the pages move, and its snow with it.
            double? Along(SnowBank b)
            {
                if (!shot.Phone || !b.Id.Contains(":d")) return b.X;
                int page = b.Id[0] - '0';
                return page == (int)Math.Round(left / W) ? b.X - page * W + left : null;
            }
            if (shot.InFront)
            {
                foreach (var d in w.Furniture) if (!d.IsRolled && d.Kind != DecorKind.CatGrass) Put(front, Sprites.DecorBack(d, s, w.Time), d.X, d.Y);
                foreach (var b in w.Snow.Banks) if (b.IsGround) Put(front, Sprites.Snow(b, s), b.X, b.Y);
            }
            foreach (var d in w.Furniture) if (d.IsRolled) Put(front, Sprites.DecorBack(d, s, w.Time), d.X, d.Y);
            foreach (var toy in w.Toys) Put(front, Sprites.Toy(toy, s), toy.X, toy.Y);
            foreach (var c in w.Cats)
            {
                var f = c.Render(s);
                if (c.InBox is { } box && Sprites.DecorFront(box, s, w.Time) is { } rim) f.Draw(rim, box.X, box.Y);
                front.Blit(f.Pixels, f.Width, f.Height, f.DeviceLeft - ox, f.DeviceTop - oy);
            }
            // The pot of grass would be hidden by the cat that eats from it: here it stands in front of it, a little further on.
            if (shot.InFront) foreach (var d in w.Furniture) if (d.Kind == DecorKind.CatGrass) Put(front, Sprites.DecorBack(d, s, w.Time), d.X + 20, d.Y);
            if (w.Bowl is { } bowl) Put(front, Sprites.Bowl(bowl.Food, s), bowl.X, bowl.Y);
            if (w.Wand is { On: true, Visible: true } wand) Put(front, Sprites.Wand(wand, s), wand.AnchorX, wand.AnchorY);
            foreach (var p in w.Particles) Put(front, Sprites.Particle(p, s), p.X, p.Y);
            if (ice is not null) front.Blit(ice, pw, ph, 0, 0);
            File.WriteAllBytes(Path.Combine(dir, $"b{i:0000}.png"), Png.Encode(back.Px, pw, ph));
            File.WriteAllBytes(Path.Combine(dir, $"f{i:0000}.png"), Png.Encode(front.Px, pw, ph));
            log.WriteLine(JsonSerializer.Serialize(new
            {
                f = i, left = Math.Round(left, 2), note = shot.Note,
                finger = shot.Finger is { } q ? new[] { Math.Round((q.X) * s, 1), Math.Round((q.Y - top) * s, 1), q.Down ? 1 : 0 } : null,
                cats = w.Cats.Select(c =>
                {
                    var (name, at, phase) = w.AnimOf(c);
                    var a = c.Skin!.Pack.Resolve(name)!;
                    int n = phase is { } ph2 ? a.FrameAtPhase(ph2) : a.Stride is { } st && name is "walk" or "run" ? a.FrameAtPhase(c.Odo / (st * c.RenderK / c.Skin.Pack.Scale)) : a.FrameAt(at);
                    var b = c.BoxOrGuess;
                    return new
                    {
                        id = c.Id, st = c.State.ToString(), anim = a.Name, i = n, air = c.IsAirborne, x = Math.Round((c.X - left) * s), y = Math.Round((c.Y - top) * s),
                        box = new[] { (b.X0 - left) * s, (b.Y0 - top) * s, (b.X1 - left) * s, (b.Y1 - top) * s }.Select(v => Math.Round(v)),
                        say = c.Bubble is { } bu ? new { text = bu.Text, age = Math.Round(bu.Age, 3), a = Math.Round(bu.Alpha, 2) } : null,
                    };
                }),
                toys = w.Toys.Select(y => new { id = y.Id, kind = y.Kind.ToString(), x = Math.Round((y.X - left) * s), y = Math.Round((y.Y - top) * s), vy = Math.Round(y.Vy) }),
                men = w.Furniture.Count(d => d.IsRolled),
                sounds = w.DrainEvents().Where(e => e.Kind == CatEventKind.Meow).Select(e => new { cat = e.Cat!.Id, pitch = Math.Round(e.Pitch, 3) }),
            }));
        }
        Console.WriteLine($"{shot.Name}: {frames} frames {pw}x{ph}");
    }

    /// <summary>The ground below the line the cats walk on, as the phone app paints it behind the buttons.</summary>
    static void Under(Sheet to, double s, double from)
    {
        (double At, Rgb C)[] shades = [(0, new Rgb(205, 220, 244)), (.4, new Rgb(158, 182, 222)), (1, new Rgb(126, 153, 204))];
        for (int y = (int)Math.Round(from); y < to.H; y++)
        {
            double u = (y - from) / (to.H - from); int k = u < .4 ? 0 : 1; double f = (u - shades[k].At) / (shades[k + 1].At - shades[k].At);
            uint L(double a, double b) => (uint)(a + (b - a) * f);
            to.Fill(0, y, to.W, y + 1, 0xFF000000u | L(shades[k].C.R, shades[k + 1].C.R) << 16 | L(shades[k].C.G, shades[k + 1].C.G) << 8 | L(shades[k].C.B, shades[k + 1].C.B));
        }
    }

    static uint[] Ice(int pw, int ph, double s, double top)
    {
        var ice = new Frost(); ice.SetScreen(W, Floor, 28); ice.Lay();
        var px = new uint[pw * ph];
        for (int y = 0; y < ph; y++)
            for (int x = 0; x < pw; x++)
            {
                double fx = (x + .5) / s / Frost.Block - .5, fy = ((y + .5) / s + top) / Frost.Block - .5; int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy); double a = fx - x0, b = fy - y0;
                if (y0 >= ice.Rows) continue;
                uint P(int i, int j) => ice.Pixels[Math.Clamp(j, 0, ice.Rows - 1) * ice.Columns + Math.Clamp(i, 0, ice.Columns - 1)];
                uint o = 0;
                for (int sh = 0; sh < 32; sh += 8)
                    o |= (uint)((((P(x0, y0) >> sh & 255) * (1 - a) + (P(x0 + 1, y0) >> sh & 255) * a) * (1 - b)) + ((P(x0, y0 + 1) >> sh & 255) * (1 - a) + (P(x0 + 1, y0 + 1) >> sh & 255) * a) * b) << sh;
                px[y * pw + x] = o;
            }
        return px;
    }
}
