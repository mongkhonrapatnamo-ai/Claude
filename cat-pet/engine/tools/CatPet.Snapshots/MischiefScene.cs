// Mischief mode played by the real engine, with this program as the host: a cat kicks the mouse about until the "user" takes it back,
// another presses the minimise button of a window, and an app is closed after the countdown. tools/reel/make_mischief.py draws the desktop.
// Usage: dotnet run --project tools/CatPet.Snapshots -c Release -- --mischief <outDir> <pack.auracat> <pack.auracat> [pixels per unit = 1.5]
// Writes f<nnnn>.png (cats and ball on a clear background, 30 fps) and log.jsonl (mouse, windows, bubbles, events).
using System.Text.Json;
using CatPet.Engine;

static class MischiefScene
{
    static double S = 1.5;
    static int W => (int)Math.Round(1280 / 1.5 * S);
    static int H => (int)Math.Round(720 / 1.5 * S);
    const int Floor = 448, Fps = 30, Sub = 4;

    sealed class Win(string id, string title, double x0, double y0, double x1, double y1)
    {
        public readonly string Id = id, Title = title;
        public readonly double X0 = x0, Y0 = y0, X1 = x1, Y1 = y1;
        /// <summary>1 = open; falls to 0 while it is minimised or closed.</summary>
        public double Open; public bool Shown; public string Gone = "";
        public RectD Button(int fromRight) => new(X1 - 31 * (fromRight + 1), Y0, X1 - 31 * fromRight, Y0 + 20);
    }

    public static void Write(string dir, string packA, string packB, double scale = 1.5)
    {
        S = scale;
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "f*.png")) File.Delete(f);
        var world = new CatWorld(11, () => new DateTime(2026, 12, 23, 17, 0, 0));
        world.SetScreens([new ScreenArea(0, new RectD(0, 0, W / S, H / S), new RectD(0, 0, W / S, Floor))]);
        var a = ModelPack.LoadZip(packA); var b = ModelPack.LoadZip(packB);
        world.Models.Add(a); world.Models.Add(b);
        world.KeepBall = true; world.BallLook = 1; world.FollowCursor = false;
        var one = world.AddCat(Desk.Moji(a, p => { p.Play = 1; p.Talk = 1; }), 250);
        var two = world.AddCat(Desk.Moji(b, p => { p.Play = 1; p.Talk = 1; }), 700);
        world.Mischief.On = true; world.Mischief.CloseApps = true; world.Mischief.Often = 0;
        var notes = new Win("a", "Notes", 330, 200, 780, 400) { Shown = true, Open = 1 };
        var game = new Win("b", "Homework.docx", 130, 215, 620, 405);
        Win[] wins = [notes, game];

        double mx = 420, my = 424;                       // the real mouse
        using var log = new StreamWriter(Path.Combine(dir, "log.jsonl"));
        int phase = 0, frame = 0; double since = 0, t = 0; (double X, double Y) from = (0, 0);
        var saving = new Queue<Task>();
        void Go(int p) { phase = p; since = t; from = (mx, my); }
        while (t < 60 && phase < 9)
        {
            var said = new List<string>();
            for (int k = 0; k < Sub; k++)
            {
                double dt = 1.0 / Fps / Sub, u = t - since;
                foreach (var c in world.Cats) { c.Needs.Energy = 90; c.Needs.Food = 90; c.Needs.Fun = 60; }
                // Whoever is not up to something sits and watches.
                foreach (var c in world.Cats)
                    if (c.State is not (CatState.Sit or CatState.Meow or CatState.Pointer or CatState.Press or CatState.Fall) && !c.IsAirborne && (phase < 7 || c != one)) world.Force(c, CatState.Sit);
                switch (phase)
                {
                    case 0: if (u > 1.2 && world.Mischief.TryPointer()) Go(1); break;
                    case 1: if (world.Mischief.Pointer is null && u > 4 && one.State != CatState.Pointer && !one.IsAirborne) Go(2); break;
                    case 2:                                                     // the user takes the mouse and opens nothing yet
                    {
                        double e = Math.Clamp((u - .7) / .9, 0, 1); e = e * e * (3 - 2 * e);
                        mx = M.Lerp(from.X, 800, e); my = M.Lerp(from.Y, 120, e);
                        if (u > 2 && world.Mischief.TryPress("min:a")) Go(3);
                        break;
                    }
                    case 3: if (notes.Gone != "" && u > 1 && notes.Open <= 0) Go(4); break;
                    case 4: if (u > 2.2) { game.Shown = true; Go(5); } break;
                    case 5: if (u > 1 && !one.IsAirborne && world.Mischief.TryPress("close:b")) Go(6); break;
                    case 6: if (game.Gone != "" && game.Open <= 0) Go(7); break;
                    case 7: if (u > 3.2) Go(9); break;
                }
                foreach (var w in wins) w.Open = Math.Clamp(w.Open + (w.Shown ? dt / .22 : -dt / .28), 0, 1);
                var up = wins.Where(w => w.Shown).ToArray();
                world.SetSurfaces([.. up.Select(w => new Surface(w.Id, SurfaceKind.Window, w.X0, w.X1, w.Y0))]);
                world.Mischief.SetTargets(up.SelectMany(w => new PrankTarget[] { new("min:" + w.Id, PrankKind.Minimize, w.Button(2), w.Title), new("close:" + w.Id, PrankKind.Close, w.Button(0), w.Title) }));
                // What every host does: tell the engine where the mouse is, step, and put it where a cat kicked it.
                world.SetCursor(mx, my);
                world.Step(dt);
                foreach (var e in world.DrainEvents())
                {
                    if (e.Kind != CatEventKind.Prank) { if (e.Kind == CatEventKind.Meow) said.Add("meow"); continue; }
                    var w = wins.First(w => w.Id == e.Target!.Id.Split(':')[1]);
                    w.Shown = false; w.Gone = e.Target!.Kind == PrankKind.Close ? "close" : "min";
                    said.Add(w.Gone);
                }
                if (world.Mischief.Pointer is { } p)
                {
                    double nx = Math.Round(p.X * S) / S, ny = Math.Round(p.Y * S) / S;
                    if (k == 0 && Math.Abs(nx - mx) > 6) said.Add("kick");
                    mx = nx; my = ny;
                }
                t += dt;
            }
            var sheet = new Sheet(W, H);
            Desk.Draw(sheet, world, S);
            string file = Path.Combine(dir, $"f{frame:0000}.png");
            saving.Enqueue(Task.Run(() => sheet.Save(file, quiet: true)));
            if (saving.Count > 12) saving.Dequeue().Wait();
            log.WriteLine(JsonSerializer.Serialize(new
            {
                t, phase, mouse = new[] { mx * S, my * S }, mine = world.Mischief.Pointer is null,
                closing = world.Mischief.Closing?.Seconds,
                wins = wins.Select(w => new { w.Title, box = new[] { w.X0 * S, w.Y0 * S, w.X1 * S, w.Y1 * S }, open = w.Open, w.Shown, w.Gone }),
                say = world.Cats.Where(c => c.Bubble is not null && c.Box is not null).Select(c => new { text = c.Bubble!.Text, x = c.Box!.Value.CenterX * S, y = c.Box.Value.Y0 * S }),
                cats = world.Cats.Select(c => $"{c.State} {c.X:0},{c.Y:0}"), events = said,
            }));
            frame++;
        }
        Task.WaitAll([.. saving]);
        Console.WriteLine($"{frame} frames, {t:0.0} s, ended in phase {phase}");
    }
}
