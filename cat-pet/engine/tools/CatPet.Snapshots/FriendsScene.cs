// Cats with each other, played by the real engine on a small desktop with a window, a cat tree and a box: they chase each other, hunt the
// laser dot in turns, or simply live there.
// Usage: dotnet run --project tools/CatPet.Snapshots -c Release -- --friends <outDir> <tag|laser|free|phone> <seconds> <seed> <pack.auracat>... 
// Writes f<nnnn>.png (cats and furniture on a clear background, 30 fps) and log.jsonl (windows, dot, bubbles, what each cat does).
using System.Text.Json;
using CatPet.Engine;

static class FriendsScene
{
    const int Fps = 30, Sub = 2;

    public static void Write(string dir, string what, double seconds, int seed, string[] packs, bool pictures = true)
    {
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "f*.png")) File.Delete(f);
        // A desktop with two windows, or the home screen of a phone full of icons.
        bool phone = what == "phone";
        int W = phone ? 411 : 1280, H = phone ? 880 : 720, Floor = phone ? 832 : 672;
        var world = new CatWorld(seed, () => new DateTime(2026, 12, 25, 18, 0, 0)) { SameSize = true, Scale = phone ? .8 : .7, KeepInView = phone, Climbs = phone };
        world.SetScreens([new ScreenArea(0, new RectD(0, 0, W, H), new RectD(0, 0, W, Floor))]);
        List<double[]> things = phone ? [] : [[520, 440, 1010, 640], [850, 250, 1210, 420]];
        if (phone) for (int row = 0; row < 7; row++) for (int col = 0; col < 4; col++) if (row != 2 || col is 0 or 3) things.Add([24 + col * 100, 70 + row * 106, 24 + col * 100 + 62, 70 + row * 106 + 62]);
        world.SetSurfaces([.. things.Select((q, i) => new Surface("s" + i, phone ? SurfaceKind.Widget : SurfaceKind.Window, q[0], q[2], q[1]))]);
        if (!phone) { world.AddDecor(DecorKind.CatTree, 190); world.AddDecor(DecorKind.Box, 1130); }
        double x = phone ? 90 : 330;
        foreach (var file in packs)
        {
            var pack = ModelPack.LoadZip(file);
            world.Models.Add(pack);
            int n = world.Cats.Count;
            world.AddCat(Desk.Moji(pack, p => { p.Play = n == 0 ? .95 : n == 1 ? .7 : .45; p.Cuddle = .6; p.Lazy = n * .3; }), x);
            x += phone ? 120 : 260;
        }
        using var log = new StreamWriter(Path.Combine(dir, "log.jsonl"));
        var saving = new Queue<Task>();
        double mx = 700, my = 300;
        if (what == "laser") world.ToggleLaser();
        for (int frame = 0; frame < seconds * Fps; frame++)
        {
            double t = frame / (double)Fps;
            for (int k = 0; k < Sub; k++)
            {
                if (what == "laser") { (mx, my) = Dot(t); world.SetCursor(mx, my); }
                if (what is "tag" or "phone" && frame == 30 && k == 0) world.PlayTogether();
                world.Step(1.0 / Fps / Sub);
                world.DrainEvents();
            }
            if (pictures)
            {
                var sheet = new Sheet(W, H);
                Desk.Draw(sheet, world, 1);
                string file = Path.Combine(dir, $"f{frame:0000}.png");
                saving.Enqueue(Task.Run(() => sheet.Save(file, quiet: true)));
                if (saving.Count > 12) saving.Dequeue().Wait();
            }
            log.WriteLine(JsonSerializer.Serialize(new
            {
                t, dot = what == "laser" ? new[] { mx, my } : null, floor = Floor, size = new[] { W, H }, wins = things,
                say = world.Cats.Where(c => c.Bubble is not null && c.Box is not null).Select(c => new { text = c.Bubble!.Text, x = c.Box!.Value.CenterX, y = c.Box.Value.Y0 }),
                cats = world.Cats.Select(c => new { s = c.State.ToString(), x = Math.Round(c.X, 1), y = Math.Round(c.Y, 1), f = c.Facing, air = c.IsAirborne, v = Math.Round(c.Moving, 1), on = c.PlatformId }),
            }));
        }
        Task.WaitAll([.. saving]);
        Console.WriteLine($"{what} {seed}: {seconds:0} s");
    }

    /// <summary>The way of the dot: along the floor, back and forth, still for a while, up onto the window and down again.</summary>
    static (double X, double Y) Dot(double t)
    {
        (double T, double X, double Y)[] way =
        [
            (0, 300, 660), (2, 300, 660), (3.2, 700, 662), (5.5, 700, 662), (6.2, 420, 660), (8, 430, 660), (9, 980, 664), (12, 980, 664), (13, 760, 432), (17, 780, 432),
            (17.6, 600, 434), (20, 600, 434), (21, 300, 660), (24, 320, 662), (25, 900, 660), (29, 880, 662), (30, 400, 660), (60, 400, 660),
        ];
        for (int i = 1; i < way.Length; i++)
        {
            if (t > way[i].T) continue;
            double u = (t - way[i - 1].T) / (way[i].T - way[i - 1].T); u = u * u * (3 - 2 * u);
            return (way[i - 1].X + (way[i].X - way[i - 1].X) * u + Math.Sin(t * 9) * 3, way[i - 1].Y + (way[i].Y - way[i - 1].Y) * u);
        }
        return (way[^1].X, way[^1].Y);
    }
}
