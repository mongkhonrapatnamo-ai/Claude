namespace CatPet.Engine;

/// <summary>
/// A still cat behind the phone's own battery sign, inside the status bar: its head looks out over the sign, its paws and its tail under it.
/// The phone draws the sign in front of everything an app may show, but a part of the sign is see-through. So the cat has a hole there, and
/// the number stays as readable as it is without the cat. All in screen pixels.
/// </summary>
/// <param name="X">The picture's place on the screen; it is never outside the status bar.</param>
/// <param name="SignX">The sign it is made for. It is a pill: its ends are half circles.</param>
/// <param name="Gap">How far the fur stays away from the sign.</param>
public readonly record struct BatterySeat(int X, int Y, int Width, int Height, double SignX, double SignY, double SignWidth, double SignHeight, double Gap)
{
    // Measured on ten screenshots of a Samsung Galaxy A56 (One UI, 1080 x 2340), in dp. The sign grows to the left when a bolt (charging) or
    // a leaf (power saving) stands in front of the number. The phone itself moves the whole bar by up to 4 pixels to either side from time
    // to time; Right is the middle of that.
    const double High = 14, Narrow = 24, WithMark = 30, Right = 17.3, Middle = 21.9, HighBar = 34;
    // In heights of the sign: how tall the cat is, and how far it reaches over the middle of the sign and beyond its left end.
    const double Tall = 2.255, Above = 1.443, Beyond = .18;

    /// <summary>How far the user can move it, in dp, and how big it can be.</summary>
    public const double MostSide = 40, MostUp = 12, Smallest = .7, Biggest = 1.2;

    /// <param name="barHigh">The height of the status bar.</param>
    /// <param name="mark">There is a bolt or a leaf beside the number.</param>
    /// <param name="right">Moved from the usual place by the user, together with the hole, in dp.</param>
    /// <param name="size">1 is the usual size. The hole stays as big as the sign.</param>
    /// <param name="cat">The size of the cat's picture.</param>
    /// <returns>Null when there is no room for a cat.</returns>
    public static BatterySeat? Of(int screenWide, int barHigh, double density, bool mark, double right, double down, double size, (int Width, int Height) cat)
    {
        if (!(density > 0) || cat.Width < 1 || cat.Height < 1 || barHigh < 12 * density || screenWide < 100 * density) return null;
        double high = High * density, wide = (mark ? WithMark : Narrow) * density;
        double end = Math.Clamp(screenWide + (right - Right) * density, wide, screenWide);
        // Phones with the camera in the screen have a high bar, and their signs are not in the middle of it.
        double middle = Math.Clamp((barHigh >= HighBar * density ? Middle * density : barHigh / 2.0) + down * density, Math.Min(high, barHigh) / 2, barHigh - Math.Min(high, barHigh) / 2);
        double k = Math.Min(Math.Clamp(size, Smallest, Biggest), barHigh / (Tall * high));
        int h = Math.Min(barHigh, (int)Math.Round(Tall * high * k)), w = Math.Max(4, (int)Math.Round(h * (double)cat.Width / cat.Height));
        int x = Math.Clamp((int)Math.Round(end - wide - Beyond * high * k), 0, screenWide - w), y = Math.Clamp((int)Math.Round(middle - Above * high * k), 0, barHigh - h);
        return new(x, y, w, h, end - wide, middle - high / 2, wide, high, density);
    }

    /// <summary>
    /// The cat (premultiplied, and so is what comes back) in the size of this seat, with the hole. A thin soft line goes round it, so that
    /// its white paws can also be seen on a white bar; on a dark one that line does not show.
    /// </summary>
    public uint[] Picture(uint[] cat, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(cat);
        int w = Width - 2, h = Height - 2;
        var fur = new uint[Width * Height];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                fur[(y + 1) * Width + x + 1] = CatPortrait.Mean(cat, width, x * (double)width / w, y * (double)height / h, (x + 1) * (double)width / w, (y + 1) * (double)height / h);
        var to = new uint[fur.Length];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                double keep = Math.Clamp(FromSign(X + x + .5, Y + y + .5) - Gap + .5, 0, 1);
                if (keep <= 0) continue;
                uint c = fur[y * Width + x];
                double clear = 1 - (c >> 24) / 255.0, line = .5 * Beside(fur, x, y) * clear;
                uint Ch(int shift, double ink) => (uint)Math.Clamp((int)Math.Round(((c >> shift & 255) + ink * line) * keep), 0, 255);
                to[y * Width + x] = Ch(24, 255) << 24 | Ch(16, 110) << 16 | Ch(8, 62) << 8 | Ch(0, 38);
            }
        return to;
    }

    /// <summary>How far a point is outside the sign (inside it is negative).</summary>
    double FromSign(double x, double y)
    {
        double r = Math.Min(SignWidth, SignHeight) / 2, dx = x - Math.Clamp(x, SignX + r, SignX + SignWidth - r), dy = y - (SignY + SignHeight / 2);
        return Math.Sqrt(dx * dx + dy * dy) - r;
    }

    /// <summary>How much fur there is right beside a point.</summary>
    double Beside(uint[] fur, int x, int y)
    {
        double most = 0;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (x + dx >= 0 && x + dx < Width && y + dy >= 0 && y + dy < Height)
                    most = Math.Max(most, (fur[(y + dy) * Width + x + dx] >> 24) / 255.0 * (dx == 0 || dy == 0 ? 1 : .7));
        return most;
    }
}
