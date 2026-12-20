// Pose-guide sheets for redrawing the cats with an image AI (Gemini or ChatGPT), and the matching layout.json
// that the model-pack importer reads. Usage: dotnet run --project tools/CatPet.Snapshots -- --guides [outDir]
using System.Text;
using System.Text.Json;
using CatPet.Engine;

static class Guides
{
    // One art pixel = Q sheet pixels. A cell is the engine's pixel-art canvas (Raster.ArtW × ArtH, feet at ArtOx, ArtOy).
    // The sheets themselves are drawn by ModelTools.GuideSheet, so Aura Desk can make the same guides for any cat.
    const int Q = BuiltinAnimations.GuideScale, Gap = BuiltinAnimations.GuideGap, Cols = BuiltinAnimations.GuideCols;

    // Animations and sheets come from the engine (BuiltinAnimations), so the guides, the "copy built-in cat" export
    // and the AI-image importer always agree on names, frame counts and cell positions.
    static readonly (string File, string Thai, string[] Rows)[] Sheets = BuiltinAnimations.Sheets;
    static readonly BuiltinAnimations.Anim[] All = BuiltinAnimations.All;

    public static void Write(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var moji = new CatProfile().Sanitized();
        var mali = CatProfile.DefaultMali();
        mali.Style = "pixel";
        mali = mali.Sanitized();
        foreach (var (id, p) in new[] { ("moji", moji), ("mali", mali) })
            foreach (var s in Sheets) File.WriteAllBytes(Path.Combine(outDir, $"{id}-{s.File}.png"), ModelTools.GuideSheet(p, s.File).ToPng());
        File.WriteAllText(Path.Combine(outDir, "layout.json"), Layout(), new UTF8Encoding(false));
        Console.WriteLine($"wrote guides to {Path.GetFullPath(outDir)}");
    }

    static (BuiltinAnimations.Anim Anim, int Start) Parse(string row) => BuiltinAnimations.ParseRow(row);

    static string Layout()
    {
        var sheets = Sheets.Select(s => new
        {
            file = s.File,
            name = s.Thai,
            rows = s.Rows.Select(r => { var (a, st) = Parse(r); return new { animation = a.Name, firstFrame = st, frames = Math.Min(Cols, a.Frames - st) }; }),
        });
        var anims = All.ToDictionary(a => a.Name, a => new { name = ModelPack.ThaiNames[a.Name], frames = a.Frames, fps = a.Fps, loop = a.Loop });
        return JsonSerializer.Serialize(new
        {
            format = 1,
            note = "ตำแหน่งช่องในภาพต้นแบบท่าทาง ใช้กับตัวนำเข้าโมเดลแมว (ดู cat-pet/MODEL-PACK.md)",
            art = new { w = Raster.ArtW, h = Raster.ArtH, anchorX = Raster.ArtOx, anchorY = Raster.ArtOy },
            guide = new { scale = Q, gap = Gap, columns = Cols, background = "#FF00FF", grid = "#2A2A33" },
            sheets,
            animations = anims,
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}
