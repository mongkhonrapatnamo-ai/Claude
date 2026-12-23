// Writes a model pack's frames in many coat colours, for a colour preview (labels and layout are added by a script).
// Usage: dotnet run --project tools/CatPet.Snapshots -- --colors <outDir> <pack.auracat> [all]
// Writes v<i>-sit.png and v<i>-walk<k>.png (one cell each) and names.txt (one variant name per line).
// With "all" it also writes every animation as v<i>-<anim>-<k>.png, anims.json (frames and fps of each) and variants.json (colours).
using CatPet.Engine;

static class ColorSheet
{
    public static void Write(string dir, string packFile, bool all = false)
    {
        Directory.CreateDirectory(dir);
        var pack = ModelPack.LoadZip(packFile);
        var variants = new List<(string Name, CatProfile P)>();
        var own = new CatProfile { Model = pack.Id };
        pack.ApplyOwnColors(own);
        variants.Add((Lang.T("Original (AI drawn)", "สีเดิม (AI วาด)"), own));
        foreach (var (name, b, s) in CatProfile.Coats)
        {
            var p = own.Clone();
            p.Base = b; p.Second = s;
            variants.Add((Lang.T(name, "ขน" + name), p));
        }
        foreach (var (name, apply) in CatProfile.Presets)
        {
            var p = own.Clone();
            apply(p);
            variants.Add((name, p.Sanitized()));
        }
        var names = new List<string>();
        for (int i = 0; i < variants.Count; i++)
        {
            var (name, p) = variants[i];
            names.Add(name);
            var skin = new SpriteSkin(pack, new Palette(p), p);
            void Save(string anim, int f, string file)
            {
                var a = pack.Animations[anim];
                File.WriteAllBytes(Path.Combine(dir, file), Png.Encode(skin.Frame(a, f % a.Frames.Count), pack.CellW, pack.CellH + skin.Room));
            }
            Save("sit", 0, $"v{i}-sit.png");
            var walk = pack.Animations["walk"];
            for (int k = 0; k < walk.Frames.Count; k++) Save("walk", k, $"v{i}-walk{k}.png");
            if (all)
                foreach (var (an, a) in pack.Animations)
                    for (int k = 0; k < a.Frames.Count; k++) Save(an, k, $"v{i}-{an}-{k}.png");
        }
        File.WriteAllLines(Path.Combine(dir, "names.txt"), names);
        if (all)
            File.WriteAllText(Path.Combine(dir, "variants.json"), System.Text.Json.JsonSerializer.Serialize(
                variants.Select(v => new { name = v.Name, @base = v.P.Base, second = v.P.Second, white = v.P.White, eye = v.P.Eye, pattern = v.P.Pattern })));
        if (all)
            File.WriteAllText(Path.Combine(dir, "anims.json"), System.Text.Json.JsonSerializer.Serialize(
                pack.Animations.ToDictionary(kv => kv.Key, kv => new { frames = kv.Value.Frames.Count, fps = kv.Value.Fps, loop = kv.Value.Loop, durations = kv.Value.Durations })));
        Console.WriteLine($"{variants.Count} colours, walk {pack.Animations["walk"].Frames.Count} frames, cell {pack.CellW}x{pack.CellH}, in {Path.GetFullPath(dir)}");
    }
}
