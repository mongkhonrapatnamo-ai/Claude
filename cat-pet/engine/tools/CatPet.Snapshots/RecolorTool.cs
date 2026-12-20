// Gives a model pack a colour table, so cats can wear it in any coat colour.
// Usage: dotnet run --project tools/CatPet.Snapshots -- --recolor <pack.auracat> <map.json> [out.auracat]
// map.json: { "recolorMode": "shade", "recolor": { "#rrggbb": "base", ... } } (slots as in MODEL-PACK.md).
// Replaces the pack's table, checks that every frame colour is listed, then saves (over the pack unless out is given).
using System.Text.Json;
using CatPet.Engine;

static class RecolorTool
{
    public static void Run(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("usage: --recolor <pack.auracat> <map.json> [out.auracat]"); return; }
        var pack = ModelPack.LoadZip(args[0]);
        foreach (var w in pack.Warnings) Console.WriteLine($"  warn: {w}");
        using var doc = JsonDocument.Parse(File.ReadAllText(args[1]));
        var root = doc.RootElement;
        pack.Recolor.Clear();
        foreach (var e in root.GetProperty("recolor").EnumerateObject())
        {
            if (!ModelPack.TryHex(e.Name, out var rgb)) throw new InvalidDataException($"bad colour {e.Name}");
            var slot = e.Value.GetString()!;
            if (!ModelPack.Slots.Contains(slot)) throw new InvalidDataException($"unknown slot {slot}");
            pack.Recolor[rgb] = slot;
        }
        pack.RecolorMode = root.TryGetProperty("recolorMode", out var m) ? m.GetString()! : "slot";
        var unlisted = new SortedSet<string>();
        foreach (var a in pack.Animations.Values)
            foreach (var f in a.Frames)
                foreach (var c in f)
                    if (c >> 24 != 0 && !pack.Recolor.ContainsKey(c & 0xFFFFFF)) unlisted.Add($"#{c & 0xFFFFFF:x6}");
        foreach (var u in unlisted) Console.WriteLine($"  not in table (keeps its colour): {u}");
        var outPath = args.Length > 2 ? args[2] : args[0];
        pack.SaveZip(outPath);
        Console.WriteLine($"wrote {outPath}: {pack.Recolor.Count} colours, mode {pack.RecolorMode}");
        foreach (var (g, c) in pack.OwnColors()) Console.WriteLine($"  own {g}: #{c & 0xFFFFFF:x6}");
    }
}
