namespace CatPet.Engine;

/// <summary>Still pictures of a cat as its user has set it up, for lists and buttons.</summary>
public static class CatPortrait
{
    /// <summary>
    /// The cat of a profile in its model's sitting pose, in its own colours and clothes, as big as it fits into
    /// <paramref name="width"/> × <paramref name="height"/> pixels. Pixel art is only enlarged by whole numbers, so it stays sharp.
    /// The anchor is its middle. Can be called on another thread. Null when the model has no pictures of its own.
    /// </summary>
    public static Sprite? Of(ModelPack pack, CatProfile look, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(look);
        if (width < 1 || height < 1 || !pack.IsSprite || pack.Resolve("sit") is not { } a || a.Frames.Count == 0) return null;
        var skin = new SpriteSkin(pack, new Palette(look), look);
        var px = skin.Frame(a, 0, out var b);
        int w = b.X1 - b.X0 + 1, h = b.Y1 - b.Y0 + 1;
        if (w < 1 || h < 1) return null;
        double fit = Math.Min(width / (double)w, height / (double)h);
        if (!pack.Smooth && fit >= 1) fit = Math.Floor(fit);
        int tw = Math.Clamp((int)Math.Round(w * fit), 1, width), th = Math.Clamp((int)Math.Round(h * fit), 1, height);
        var to = new uint[tw * th];
        for (int y = 0; y < th; y++)
            for (int x = 0; x < tw; x++)
                to[y * tw + x] = Mean(px, pack.CellW, b.X0 + x * (double)w / tw, b.Y0 + y * (double)h / th, b.X0 + (x + 1) * (double)w / tw, b.Y0 + (y + 1) * (double)h / th);
        return new Sprite { Pixels = to, Width = tw, Height = th, AnchorX = tw / 2.0, AnchorY = th / 2.0 };
    }

    /// <summary>The mean colour of a part of a premultiplied picture.</summary>
    internal static uint Mean(uint[] px, int stride, double x0, double y0, double x1, double y1)
    {
        double a = 0, r = 0, g = 0, b = 0, all = 0;
        for (int y = (int)y0; y < y1 - 1e-9 && y * stride < px.Length; y++)
            for (int x = (int)x0; x < x1 - 1e-9 && x < stride; x++)
            {
                double part = (Math.Min(x + 1, x1) - Math.Max(x, x0)) * (Math.Min(y + 1, y1) - Math.Max(y, y0));
                if (part <= 1e-9) continue;
                uint c = px[y * stride + x];
                all += part; a += part * (c >> 24); r += part * (c >> 16 & 255); g += part * (c >> 8 & 255); b += part * (c & 255);
            }
        if (all <= 0) return 0;
        static uint Ch(double v) => (uint)Math.Clamp((int)Math.Round(v), 0, 255);
        return Ch(a / all) << 24 | Ch(r / all) << 16 | Ch(g / all) << 8 | Ch(b / all);
    }
}
