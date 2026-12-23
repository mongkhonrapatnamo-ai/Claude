// The four shots of the Christmas clip, played by the real engine: a cat pops out of a present, cats wade through the snow, a cat
// steals a glass ball from the tree, and everybody dressed up. tools/reel/make_xmas.py puts them on a desktop with titles and sound.
// Usage: dotnet run --project tools/CatPet.Snapshots -c Release -- --xmas <outDir> <pack.auracat> [shot]
// Writes <shot>/f<nnn>.png (1080 px wide, clear background, 30 fps), <shot>/log.jsonl (what happened, for sound and bubbles), lights/ and wav files.
using System.Text.Json;
using CatPet.Engine;

static class XmasScene
{
    public const int W = 1080, Line = 1440, H = Line + 6;      // the taskbar's top edge is at pixel row 1440
    const int Fps = 30, Sub = 4;
    /// <summary>Four bars of the tune are 137 frames, so every cut falls on a bar line and the cats can move on the beat.</summary>
    public const double Bar = 137 / 120.0, Beat = Bar / 4;

    sealed class Shot
    {
        public required string Name;
        public required double Scale;                          // device pixels per world unit
        public required double Seconds;
        /// <summary>Builds the world and lets it run until the first frame.</summary>
        public required Func<ModelPack, CatWorld> Setup;
        /// <summary>Called before every simulation step with the time in the shot.</summary>
        public required Action<CatWorld, double> Direct;
        public (double X, double Y, bool Down)? Cursor;
    }

    static CatWorld NewWorld(ModelPack pack, double scale, int seed, params Surface[] windows)
    {
        var w = new CatWorld(seed, () => new DateTime(2026, 12, 24, 20, 0, 0));
        w.Models.Add(pack);
        double vw = W / scale, floor = Line / scale;
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, vw, 1920 / scale), new RectD(0, 0, vw, floor))]);
        w.SetSurfaces(windows);
        w.Snow.On = true; w.Snow.Amount = 230; w.Snow.Style = SnowStyle.Pixel;
        w.FollowCursor = false;
        return w;
    }

    /// <summary>Lets it snow while every cat keeps still.</summary>
    static void Settle(CatWorld w, double seconds, Action? each = null)
    {
        for (int i = 0; i < seconds * 30; i++)
        {
            foreach (var c in w.Cats)
            {
                c.Needs.Energy = 85; c.Needs.Food = 90; c.Needs.Fun = 40;
                if (!c.IsAirborne && c.State is not (CatState.Loaf or CatState.Hide or CatState.GoTo) && c.InBox is null) w.Force(c, CatState.Sit);
                if (c.State is CatState.Loaf or CatState.Hide) c.Dur = 999;
            }
            each?.Invoke();
            w.Step(1 / 30.0);
        }
    }

    static Action<CatProfile> Look(int preset, string outfit) => p => { if (preset > 0) CatProfile.Presets[preset].Apply(p); p.Wear(outfit); };

    static bool At(double t, double when) => t >= when && t < when + 1.0 / (Fps * Sub) - 1e-9;

    // ------------------------------------------------------------------ the shots

    static Shot Present()
    {
        Cat c = null!; Decor gift = null!;
        Shot shot = null!;
        return shot = new Shot
        {
            Name = "present", Scale = 4, Seconds = 4 * Bar,
            Setup = pack =>
            {
                var w = NewWorld(pack, 4, 12, new Surface("win", SurfaceKind.Window, 90 / 4.0, 990 / 4.0, 560 / 4.0));
                gift = w.AddDecor(DecorKind.Gift, 116)!;
                c = w.AddCat(Desk.Moji(pack, Look(0, "christmas")), 200);
                w.GoToSpot(c, gift, null, CatState.Hide);
                Settle(w, 30);
                c.Data.Wait = 99; gift.Shake = 0;
                return w;
            },
            Direct = (w, t) =>
            {
                // It rattles along with "Jingle bells, jingle bells", and opens on "jingle all the way".
                foreach (int k in new[] { 0, 1, 2, 4, 5, 6 }) if (At(t, k * Beat)) gift.Shake = 1;
                double pop = 8 * Beat, u = Math.Clamp((t - .75) / 1.1, 0, 1), e = 1 - Math.Pow(1 - u, 3);
                double mx = M.Lerp(262, gift.X + 14, e), my = M.Lerp(330, gift.Y - 34, e) - 26 * Math.Sin(Math.PI * e);
                double away = Math.Clamp((t - pop - .7) / .8, 0, 1); away = away * away * (3 - 2 * away);
                mx += 150 * away; my -= 120 * away;
                shot.Cursor = t > .72 && away < 1 ? (mx, my, t > pop - .1 && t < pop + .06) : null;
                if (At(t, pop - .1)) w.Pointer(PointerAction.Down, mx, my, time: t);
                if (At(t, pop)) { w.Pointer(PointerAction.Up, mx, my, time: t); c.Dur = 1; }
                if (t > pop + .9 && t < 12 * Beat && c.InBox == gift && c.State != CatState.Sit) w.Force(c, CatState.Sit);
                if (At(t, 12 * Beat)) { w.LeaveBox(c, gift, hop: false); Leap(w, c, 214, gift.Y, .5); }
                if (t > 12.4 * Beat && !c.IsAirborne && c.State != CatState.Sit && c.LandT <= 0) w.Force(c, CatState.Sit);
                if (t > pop) gift.Ajar = 9;
            },
        };
    }

    static Shot SnowWalk()
    {
        Cat moji = null!, white = null!, grey = null!;
        return new Shot
        {
            Name = "snow", Scale = 3, Seconds = 4 * Bar,
            Setup = pack =>
            {
                var w = NewWorld(pack, 3, 4, new Surface("win", SurfaceKind.Window, 100 / 3.0, 820 / 3.0, 700 / 3.0));
                moji = w.AddCat(Desk.Moji(pack, Look(0, "christmas")), 26);
                white = w.AddCat(Desk.Moji(pack, Look(2, "winter")), 304);
                grey = w.AddCat(Desk.Moji(pack, Look(7, "reindeer")), 200);
                w.Place(grey, 196, "win", CatState.Loaf);
                Settle(w, 32, () => { white.Facing = -1; moji.Facing = 1; });
                return w;
            },
            Direct = (w, t) =>
            {
                grey.Dur = 99;
                if (t == 0) { w.Force(moji, CatState.Walk); moji.Data.Tx = 122; w.Force(white, CatState.Snow); (white.Data.N, white.Data.Wait, white.Data.Max, white.Data.Side) = (1, 9, 9, 1); }
                if (moji.State != CatState.Walk && !moji.IsAirborne && moji.State != CatState.Sit) w.Force(moji, CatState.Sit);
                if (moji.State == CatState.Sit) moji.Dur = 99;
                if (white.State != CatState.Snow && !white.IsAirborne) w.Force(white, CatState.Sit);
                // It crouches, dives into the deep snow on the second bar, digs, then reaches for the flakes.
                if (white.State == CatState.Snow && !white.Data.Jumped && white.Data.N == 1 && t < Bar)
                {
                    white.Data.Cr = Math.Min(white.Data.Cr, .7);
                    if (At(t, 2 * Beat)) { white.Data.Cr = 0; white.Data.Jumped = true; white.T = 0; w.JumpTo(white, 236, white.Y, .56); }
                }
                if (At(t, 2 * Bar - .1)) { white.Data.N = 2; white.Data.Wait = 1.2; white.Data.Bat = white.Data.Cool = 0; white.Data.LookUp = false; white.Data.Side = 0; white.Facing = -1; }
                if (At(t, 3 * Bar - .1)) { white.Data.N = 0; white.Data.Wait = 9; white.Data.LookUp = true; white.T = .5; }
                if (white.State == CatState.Snow) white.Facing = -1;
            },
        };
    }

    static Shot TreeThief()
    {
        Cat top = null!, thief = null!; Decor tree = null!;
        return new Shot
        {
            Name = "tree", Scale = 3, Seconds = 4 * Bar,
            Setup = pack =>
            {
                var w = NewWorld(pack, 3, 9);
                tree = w.AddDecor(DecorKind.XmasTree, 204)!;
                top = w.AddCat(Desk.Moji(pack, Look(0, "christmas")), 60);
                w.GoToSpot(top, tree, null, CatState.Sit);
                Settle(w, 8);
                thief = w.AddCat(Desk.Moji(pack, Look(5, "reindeer")), 40);
                Settle(w, 28, () => { if (top.InBox == tree && top.State != CatState.Sit) w.Force(top, CatState.Sit); thief.Facing = 1; });
                foreach (var toy in w.Toys.ToArray()) w.RemoveToy(toy);
                w.Step(.02);
                top.Facing = -1;
                w.GoToSpot(thief, tree, null, CatState.Tree);
                for (int i = 0; i < 600 && thief.State != CatState.Tree; i++) w.Step(1 / 60.0);
                thief.Data.Wait = 9; thief.Data.Max = 3;
                return w;
            },
            Direct = (w, t) =>
            {
                // One swat every half bar; the third one gets the ball.
                if (thief.State == CatState.Tree && thief.Data.N < 3)
                    thief.Data.Wait = At(t, 2 * Beat - .06) || At(t, 4 * Beat - .06) || At(t, 6 * Beat - .06) ? 0 : 9;
                if (thief.State == CatState.Play) thief.Data.Max = 99;
                else if (thief.State != CatState.Tree && !thief.IsAirborne && w.Toys.Count > 0) w.Force(thief, CatState.Play);
                foreach (var y in w.Toys) y.Left = 60;
                // The cat up there complains, then goes after it.
                if (top.InBox == tree)
                {
                    if (At(t, 8 * Beat)) w.Force(top, CatState.Meow);
                    else if (top.State is not (CatState.Sit or CatState.Meow)) w.Force(top, CatState.Sit);
                    top.Dur = 99;
                    if (At(t, 8 * Beat + 1.0)) w.Force(top, CatState.Sit);
                    if (At(t, 12 * Beat)) { w.LeaveBox(top, tree, hop: false); Leap(w, top, 96, tree.Y, .56); }
                }
                else if (!top.IsAirborne && top.LandT <= 0 && top.State != CatState.Sit) { w.Force(top, CatState.Sit); top.Facing = 1; }
            },
        };
    }

    static Shot Family()
    {
        var cats = new List<Cat>();
        return new Shot
        {
            Name = "family", Scale = 3, Seconds = 4 * Bar + 1,
            Setup = pack =>
            {
                var w = NewWorld(pack, 3, 31);
                (int Preset, string Wear, double X)[] who = [(0, "christmas", 48), (2, "winter", 124), (5, "reindeer", 200), (7, "christmas", 277)];
                foreach (var (p, o, x) in who)
                {
                    var c = w.AddCat(Desk.Moji(pack, q => { Look(p, o)(q); if (p == 7) q.Acc = "#2fa36b"; }), x);
                    cats.Add(c);
                }
                Settle(w, 30, Face);
                foreach (var c in cats) c.SnowOn = .35;
                return w;
            },
            Direct = (w, t) =>
            {
                // One after another, and all together on the last note.
                (double T, int I)[] cue = [(2, 0), (4, 2), (6, 1), (8, 3), (12, 0), (12, 1), (12, 2), (12, 3)];
                foreach (var (at, i) in cue) if (At(t, at * Beat)) { w.Force(cats[i], CatState.Meow); cats[i].Dur = at < 12 ? 1 : 1.3; }
                foreach (var c in cats)
                {
                    if (c.State is not (CatState.Sit or CatState.Meow) || c.State == CatState.Meow && c.T > c.Dur - .04) w.Force(c, CatState.Sit);
                    if (c.State == CatState.Sit) c.Dur = 99;
                }
                Face();
            },
        };
        void Face() { foreach (var c in cats) c.Facing = c.X < 160 ? 1 : -1; }
    }

    static void Leap(CatWorld w, Cat c, double x, double y, double seconds)
    {
        c.KeepState = false;
        w.Force(c, CatState.Hunt);
        c.Data.Jumped = true;
        w.JumpTo(c, x, y, seconds);
    }

    // ------------------------------------------------------------------ recording

    public static void Write(string dir, string packFile, string? only)
    {
        Shot[] shots = [Present(), SnowWalk(), TreeThief(), Family()];
        Directory.CreateDirectory(dir);
        Parallel.ForEach(shots.Where(s => only is null || s.Name == only), s => Record(s, dir, packFile));
        // Fairy lights for the top of the screen: one round of blinking, 5 pictures a second.
        Directory.CreateDirectory(Path.Combine(dir, "lights"));
        for (int i = 0; i < 15; i++)
        {
            var l = Sprites.Lights(W / 3.0, 3, i * (2 * Math.PI / 2.1) / 15);
            File.WriteAllBytes(Path.Combine(dir, "lights", $"{i:00}.png"), Png.Encode(l.Pixels, l.Width, l.Height));
        }
        File.WriteAllBytes(Path.Combine(dir, "meow.wav"), SoundSynth.Meow(1));
        File.WriteAllBytes(Path.Combine(dir, "meow-small.wav"), SoundSynth.Meow(1.25));
        File.WriteAllBytes(Path.Combine(dir, "purr.wav"), SoundSynth.PurrLoop());
    }

    static void Record(Shot shot, string root, string packFile)
    {
        string dir = Path.Combine(root, shot.Name);
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "f*.png")) File.Delete(f);
        var pack = ModelPack.LoadZip(packFile);
        var w = shot.Setup(pack);
        w.DrainEvents();
        double s = shot.Scale;
        var sheet = new Sheet(W, H);
        using var log = new StreamWriter(Path.Combine(dir, "log.jsonl"));
        int frames = (int)Math.Round(shot.Seconds * Fps);
        for (int i = 0; i < frames; i++)
        {
            for (int k = 0; k < Sub; k++)
            {
                double t = i == 0 && k == 0 ? 0 : (i * Sub + k) / (double)(Fps * Sub);
                shot.Direct(w, t);
                w.Step(1.0 / (Fps * Sub));
            }
            sheet.Clear(0);
            Desk.Draw(sheet, w, s);
            File.WriteAllBytes(Path.Combine(dir, $"f{i:000}.png"), Png.Encode(sheet.Px, W, H));
            log.WriteLine(JsonSerializer.Serialize(new
            {
                f = i,
                cursor = shot.Cursor is { } q ? new[] { Math.Round(q.X * s), Math.Round(q.Y * s), q.Down ? 1 : 0 } : null,
                cats = w.Cats.Select(c =>
                {
                    var (name, at, phase) = w.AnimOf(c);
                    var a = c.Skin!.Pack.Resolve(name)!;
                    int n = phase is { } ph ? a.FrameAtPhase(ph)
                        : a.Stride is { } st && name is "walk" or "run" ? a.FrameAtPhase(c.Odo / (st * c.RenderK / c.Skin.Pack.Scale)) : a.FrameAt(at);
                    var b = c.BoxOrGuess;
                    return new
                    {
                        id = c.Id, st = c.State.ToString(), anim = a.Name, i = n, air = c.IsAirborne, hid = c.IsHidden, sunk = Math.Round(c.Sunk, 1),
                        box = new[] { b.X0 * s, b.Y0 * s, b.X1 * s, b.Y1 * s }.Select(v => Math.Round(v)),
                        say = c.Bubble is { } bu ? new { text = bu.Text, age = Math.Round(bu.Age, 3), a = Math.Round(bu.Alpha, 2) } : null,
                    };
                }),
                toys = w.Toys.Select(y => new { id = y.Id, kind = y.Kind.ToString(), x = Math.Round(y.X * s), y = Math.Round(y.Y * s), vx = Math.Round(y.Vx), vy = Math.Round(y.Vy) }),
                shake = w.Furniture.Select(d => Math.Round(d.Shake, 2)),
                open = w.Furniture.Select(d => Math.Round(d.Open, 2)),
                sounds = w.DrainEvents().Where(e => e.Kind == CatEventKind.Meow).Select(e => new { cat = e.Cat!.Id, pitch = Math.Round(e.Pitch, 3) }),
            }));
        }
        Console.WriteLine($"{shot.Name}: {frames} frames");
    }
}
