namespace CatPet.Engine;

/// <summary>Draws a single cat outside any world, e.g. for a settings preview or an app icon.</summary>
public static class CatPreview
{
    public static readonly string[] PoseNames = ["sit", "walk", "stand", "loaf", "sleep", "run", "groom", "knead", "stretch"];

    /// <summary>
    /// Renders <paramref name="profile"/> in a named pose at animation time <paramref name="time"/> (seconds).
    /// The cat stands at world (0, 0); the frame's DeviceLeft/DeviceTop are relative to that point.
    /// </summary>
    public static CatFrame Render(CatProfile profile, string pose = "sit", double time = 0, double deviceScale = 1, int facing = 1, CatFrame? reuse = null)
    {
        var p = profile.Sanitized();
        var D = Dims.Of(p);
        var po = pose switch
        {
            "walk" => Poses.Walk(D, time),
            "run" => Poses.Run(D, time),
            "stand" => Poses.Stand(D, time, tw: .15),
            "loaf" => Poses.Loaf(D, time, br: .02),
            "sleep" => Poses.Loaf(D, time, br: .04, tw: .015, sleep: true),
            "groom" => Poses.Groom(D, time, time),
            "knead" => Poses.Knead(D, time),
            "stretch" => Poses.Stretch(D, time, time / 2.8 % 1),
            _ => Poses.Sit(D, time, tw: .06),
        };
        if (pose is "sit" or "stand" && time % 4 < .14) po.Eyes = Eyes.Closed; // blink
        var ras = new Raster(p.IsAnime ? 4 : 1);
        Renderer.Draw(ras, p, D, new Palette(p), po);
        var f = reuse ?? new CatFrame();
        double k = p.IsAnime ? 3 * p.Size : Math.Max(2, M.Round(3 * p.Size));
        Renderer.Compose(ras, k, facing, 0, 0, deviceScale, p.IsAnime, f);
        return f;
    }

    /// <summary>A square icon of the cat's head and shoulders (for a tray icon), premultiplied.</summary>
    public static uint[] Icon(CatProfile profile, int size)
    {
        var f = Render(profile, "sit", 0.5, 1);
        var (x0, y0, x1, y1) = f.Content;
        var out_ = new uint[size * size];
        if (x1 < x0) return out_;
        // Take the top part (head) as a square and scale it to the icon size.
        int w = x1 - x0 + 1, side = Math.Min(w, y1 - y0 + 1);
        int sx0 = x0 + Math.Max(0, (w - side) / 2 + side / 6), sy0 = y0;
        side = Math.Min(side, Math.Min(f.Width - sx0, f.Height - sy0));
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double a = 0, r = 0, g = 0, b = 0; int n = 0;
                for (int yy = y * side / size; yy < Math.Max(y * side / size + 1, (y + 1) * side / size); yy++)
                    for (int xx = x * side / size; xx < Math.Max(x * side / size + 1, (x + 1) * side / size); xx++)
                    {
                        uint c = f.Pixels[(sy0 + yy) * f.Width + sx0 + xx];
                        a += c >> 24; r += (c >> 16) & 255; g += (c >> 8) & 255; b += c & 255; n++;
                    }
                out_[y * size + x] = n == 0 ? 0 : Px.Pack(r / n, g / n, b / n, a / n);
            }
        return out_;
    }
}
