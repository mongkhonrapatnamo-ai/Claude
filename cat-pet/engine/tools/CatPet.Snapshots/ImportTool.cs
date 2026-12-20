// Turns redrawn pose-guide sheets from an image AI into a model pack, plus a preview to check by eye.
// Usage: dotnet run --project tools/CatPet.Snapshots -- --import <out.auracat> <moji|mali> <id> <name> 1-move=<png> [2-rest=<png> ...] [author=<text>] [skip=<anim>,<anim>]
// skip leaves out animations that came out unusable (the cat then uses its fallback pose).
// PNG only: convert a JPEG first (the app itself converts JPEG and WebP with Windows' own decoder).
using CatPet.Engine;

static class ImportTool
{
    public static void Run(string[] args)
    {
        if (args.Length < 5) { Console.WriteLine("usage: --import <out.auracat> <moji|mali> <id> <name> <sheet>=<png> ..."); return; }
        string outPath = args[0], who = args[1], id = args[2], name = args[3];
        var prof = who == "mali" ? CatProfile.DefaultMali() : new CatProfile();
        prof.Style = "pixel";
        var sheets = new Dictionary<string, byte[]>();
        string author = "ChatGPT + Aura Desk";
        string[] skip = [];
        foreach (var a in args.Skip(4))
        {
            var kv = a.Split('=', 2);
            if (kv[0] == "author") { author = kv[1]; continue; }
            if (kv[0] == "skip") { skip = kv[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); continue; }
            sheets[kv[0]] = File.ReadAllBytes(kv[1]);
        }
        var (pack, rep) = ModelTools.ImportGuideSheets(sheets, prof, id, name);
        foreach (var anim in skip)
            if (anim != "idle" && pack.Animations.Remove(anim))
            {
                rep.Frames.Remove(anim);
                rep.Notes.Add(Lang.T($"{ModelPack.PoseNames[anim]} is not used (skip), so the cat uses {ModelPack.PoseNames[pack.Resolve(anim)!.Name]} instead",
                                     $"ไม่ใช้ท่า{ModelPack.PoseNames[anim]} (สั่ง skip) แมวจะใช้ท่า{ModelPack.PoseNames[pack.Resolve(anim)!.Name]}แทน"));
            }
        pack.Preview = ModelTools.Preview(pack);
        pack.Author = author;
        pack.License = "Free to use and change";
        pack.SaveZip(outPath);
        Console.WriteLine($"wrote {outPath}");
        foreach (var (k, v) in rep.Frames) Console.WriteLine($"  {k}: {v} frames");
        Console.WriteLine($"  palette: {rep.Palette.Count} colours");
        foreach (var n in rep.Notes) Console.WriteLine($"  note: {n}");

        // Preview: each animation on a row at 4×, the built-in frame under it for comparison.
        const int Q = 4, W = Raster.ArtW, H = Raster.ArtH;
        var anims = pack.Animations.Values.OrderBy(a => Array.IndexOf(ModelPack.AnimationNames, a.Name)).ToList();
        int cols = anims.Max(a => a.Frames.Count);
        var img = new Bitmap32(cols * W * Q, anims.Count * 2 * H * Q);
        for (int r = 0; r < anims.Count; r++)
        {
            var a = anims[r];
            var refA = BuiltinAnimations.Get(a.Name);
            for (int i = 0; i < cols; i++)
            {
                Draw(img, i * W * Q, (2 * r) * H * Q, i < a.Frames.Count ? a.Frames[i] : null, 0xFF1E2230u, Q);
                Draw(img, i * W * Q, (2 * r + 1) * H * Q, i < refA.Frames ? BuiltinAnimations.Render(prof.Sanitized(), refA, i, 1) : null, 0xFF2C3246u, Q);
            }
        }
        var prev = Path.ChangeExtension(outPath, ".preview.png");
        File.WriteAllBytes(prev, img.ToPng());
        Console.WriteLine($"wrote {prev}");
    }

    static void Draw(Bitmap32 img, int x0, int y0, uint[]? f, uint bg, int q)
    {
        int W = Raster.ArtW, H = Raster.ArtH;
        for (int y = 0; y < H * q; y++)
            for (int x = 0; x < W * q; x++)
            {
                uint c = bg;
                if (y / q == Raster.ArtOy) c = 0xFF4A5372u;
                if (f is not null && f[y / q * W + x / q] is var p && p >> 24 != 0) c = p;
                if (x == 0 || y == 0) c = 0xFF000000u;
                img[x0 + x, y0 + y] = c;
            }
    }
}
