namespace CatPet.Engine;

/// <summary>
/// The built-in cat's animations as fixed frames, with the same names, counts and rhythm a sprite pack uses.
/// Shared by the pose-guide sheets (tools/CatPet.Snapshots --guides), the "copy built-in cat to a pack" export
/// and the AI-image importer (which lines each redrawn frame up with the matching built-in frame).
/// </summary>
internal static class BuiltinAnimations
{
    internal sealed record Anim(string Name, int Frames, double Fps, bool Loop, Func<Dims, int, Pose> Frame, double Stride = 0);

    static readonly double WalkT = 2 * Math.PI / 8.5, RunT = 2 * Math.PI / 15;

    // Frame times follow the engine's own loops (Pose.cs / Brain.StatePose). Stride = art pixels walked per loop
    // at the usual walking (≈14 K/s) and running (≈45 K/s) speeds, so sprite feet do not slide.
    public static readonly Anim[] All =
    [
        new("walk", 8, 12, true, (D, i) => Poses.Walk(D, i * WalkT / 8), 10),
        new("run", 4, 12, true, (D, i) => Poses.Run(D, i * RunT / 4), 19),
        new("idle", 4, 4, true, (D, i) => Blink(Poses.Stand(D, i * .7, tw: .16), i == 3)),
        new("sit", 4, 4, true, (D, i) => Blink(Poses.Sit(D, i * .95, tw: .06), i == 3)),
        new("loaf", 4, 3, true, (D, i) => Poses.Loaf(D, i * .75, br: .02)),
        new("sleep", 4, 2, true, (D, i) => Poses.Loaf(D, i * .75, br: .04, tw: .015, sleep: true)),
        new("groom", 4, 4, true, (D, i) => Poses.Groom(D, .4 + i * .6, .4 + i * .6)),
        new("stretch", 4, 3, false, (D, i) => Poses.Stretch(D, 0, .15 + i * .25)),
        new("yawn", 4, 4, false, (D, i) => Yawn(D, new[] { .2, .6, .9, 1.4 }[i])),
        new("meow", 4, 8, false, (D, i) => Meow(D, new[] { .08, .22, .36, .55 }[i])),
        new("knead", 4, 6, true, (D, i) => Poses.Knead(D, i * .16)),
        new("crouch", 4, 12, true, (D, i) => Poses.Crouch(D, i * .065, true)),
        new("jump", 4, 8, false, (D, i) => i == 0 ? Poses.Crouch(D, 0, false) : Poses.Air(D, 0, new[] { 0, 1, 0, -1.0 }[i])),
        new("bat", 4, 10, false, (D, i) => Poses.Bat(D, 0, new[] { .27, .2, .13, .06 }[i])),
        new("eat", 4, 8, true, (D, i) => Poses.Eat(D, i * .1)),
        new("lookup", 4, 3, true, (D, i) => Poses.SitUp(D, i * .8)),
        new("pet", 4, 4, true, (D, i) => Pet(D, i * .8)),
        new("held", 4, 6, true, (D, i) => Poses.Dangle(D, i * .52)),
    ];

    public static Anim Get(string name) => All.First(a => a.Name == name);

    /// <summary>The five pose-guide sheets: file id, Thai title, rows ("name" or "name:firstFrame"), four cells per row.</summary>
    public static readonly (string File, string Thai, string[] Rows)[] Sheets =
    [
        ("1-move", "เคลื่อนที่", ["walk:0", "walk:4", "run", "idle"]),
        ("2-rest", "พัก", ["sit", "loaf", "sleep", "groom"]),
        ("3-gesture", "ท่าทาง", ["stretch", "yawn", "meow", "knead"]),
        ("4-play", "เล่น", ["crouch", "jump", "bat", "eat"]),
        ("5-people", "กับคน", ["lookup", "pet", "held"]),
    ];

    static readonly Dictionary<string, string> SheetEnglish = new()
    {
        ["1-move"] = "Moving", ["2-rest"] = "Resting", ["3-gesture"] = "Gestures", ["4-play"] = "Playing", ["5-people"] = "With people",
    };

    /// <summary>The title of a pose-guide sheet ("1-move" …) in the current <see cref="Lang"/>.</summary>
    public static string SheetTitle(string file) =>
        Lang.IsThai ? Sheets.First(s => s.File == file).Thai : SheetEnglish[file];

    public const int GuideScale = 4, GuideGap = 8, GuideCols = 4;

    public static (Anim Anim, int Start) ParseRow(string row)
    {
        var parts = row.Split(':');
        return (Get(parts[0]), parts.Length > 1 ? int.Parse(parts[1]) : 0);
    }

    static Pose Blink(Pose p, bool closed) { if (closed) p.Eyes = Eyes.Closed; return p; }

    static Pose Yawn(Dims D, double t)
    {
        var p = Poses.Sit(D, t);
        double e = Math.Sin(Math.Min(1, t / 1.8) * Math.PI);
        p.Mouth = e; p.Tilt = e * .35; p.Eyes = e > .3 ? Eyes.Closed : Eyes.Open;
        return p;
    }

    static Pose Meow(Dims D, double t)
    {
        var p = Poses.Sit(D, t);
        p.Mouth = Math.Max(0, Math.Sin(Math.Min(1, t / .7) * Math.PI)); p.Tilt = .22;
        return p;
    }

    static Pose Pet(Dims D, double now)
    {
        var p = Poses.Sit(D, now, tw: .04);
        p.Eyes = Eyes.Happy; p.Tilt = .12 + Math.Sin(now * 2) * .12;
        return p;
    }

    /// <summary>One frame of the built-in cat on its own canvas (Raster.ArtW·m × ArtH·m, feet at ArtOx·m, ArtOy·m).</summary>
    public static uint[] Render(CatProfile p, Anim a, int i, int m)
    {
        var ras = new Raster(m);
        Renderer.Draw(ras, p, Dims.Of(p), new Palette(p), a.Frame(Dims.Of(p), i));
        return (uint[])ras.Px.Clone();
    }
}
