// Pictures of the outfits on a model pack, to check by eye.
// Usage: dotnet run --project tools/CatPet.Snapshots -- --outfits <outDir> <pack.auracat>
// Writes hat-<name>.png for every hat (all frames of all animations at 3×) and scarf.png,
// and cells/<outfit>-<anim>-<frame>.png: every ready-made outfit on its own coat colour, one cell each, for a preview clip.
using CatPet.Engine;

static class OutfitTool
{
    public static void Write(string dir, string packFile)
    {
        Directory.CreateDirectory(dir);
        var pack = ModelPack.LoadZip(packFile);
        Parallel.ForEach(CatProfile.Hats[1..].Append("scarf"), hat =>
        {
            var p = new CatProfile { Model = pack.Id };
            pack.ApplyOwnColors(p);
            if (hat == "scarf") p.Scarf = true; else p.Hat = hat;
            p.Acc = hat is "santa" or "antlers" ? "#d8343b" : hat == "flower" ? "#ff5fa2" : "#3d7bff";
            Save(pack, p, Path.Combine(dir, hat == "scarf" ? "scarf.png" : $"hat-{hat}.png"));
        });
        var cells = Path.Combine(dir, "cells");
        Directory.CreateDirectory(cells);
        var coats = CatProfile.Coats;
        Parallel.For(0, CatProfile.Outfits.Length, k =>
        {
            var o = CatProfile.Outfits[k];
            var p = new CatProfile { Model = pack.Id };
            pack.ApplyOwnColors(p);
            if (k > 1) { var c = coats[(k * 3 - 5) % coats.Length]; p.Base = c.Base; p.Second = c.Second; }
            p.Wear(o.Key);
            var skin = new SpriteSkin(pack, new Palette(p), p);
            foreach (var a in pack.Animations.Values)
                for (int i = 0; i < a.Frames.Count; i++)
                    File.WriteAllBytes(Path.Combine(cells, $"{o.Key}-{a.Name}-{i}.png"), Png.Encode(skin.Frame(a, i), pack.CellW, pack.CellH));
        });
        // Where the head was found in each frame (x, y, turn), to spot poses that need "points" in pack.json.
        foreach (var a in pack.Animations.Values)
            Console.WriteLine($"  {a.Name,-8} {(a.Points is null ? "found " : "points")} " + string.Join("  ", a.Frames.Select((_, i) => Outfit.SpotOf(pack, a, i) is { } s ? $"{s.X:0},{s.Y:0},{s.Angle:0}" : "none")));
        Console.WriteLine($"wrote outfits to {Path.GetFullPath(dir)}, hat scale {pack.HatScale:0.00}");
    }

    /// <summary>Every frame of every animation, eight to a row, 3×.</summary>
    public static void Save(ModelPack pack, CatProfile p, string file)
    {
        const int Q = 3, Cols = 12;
        var skin = new SpriteSkin(pack, new Palette(p), p);
        var frames = pack.Animations.Values.OrderBy(a => Array.IndexOf(ModelPack.AnimationNames, a.Name)).SelectMany(a => a.Frames.Select((_, i) => skin.Frame(a, i))).ToList();
        // Crop each cell to the part a cat uses.
        int s = pack.Scale, cx0 = 6 * s, cw = 66 * s, cy0 = 6 * s, ch = 60 * s, rows = (frames.Count + Cols - 1) / Cols;
        var img = new Bitmap32(Cols * cw * Q, rows * ch * Q);
        for (int k = 0; k < frames.Count; k++)
            for (int y = 0; y < ch * Q; y++)
                for (int x = 0; x < cw * Q; x++)
                {
                    uint c = frames[k][(cy0 + y / Q) * pack.CellW + cx0 + x / Q];
                    img[k % Cols * cw * Q + x, k / Cols * ch * Q + y] = c >> 24 != 0 ? c : (k % Cols + k / Cols) % 2 == 0 ? 0xFF7896AAu : 0xFF6F8CA0u;
                }
        File.WriteAllBytes(file, img.ToPng());
    }
}
