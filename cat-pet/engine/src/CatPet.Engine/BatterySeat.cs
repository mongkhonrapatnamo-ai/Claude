namespace CatPet.Engine;

/// <summary>What the cat at the battery does. How full the battery is can be seen by its face; <see cref="BatteryLife.Mood"/> says which goes with what.</summary>
public enum BatteryPose { Happy, Awake, Drowsy, Yawning, Asleep, Kneading, Hanging }

/// <summary>The rows of pictures there are of it. android/tools/make_art.py cuts them from Saimai's pack, turned round so that it looks into the screen.</summary>
public enum BatteryRow { Awake, Happy, Tired, Asleep, Kneading, Hanging }

/// <summary>A row of pictures of the cat at the battery, and how it is held against the sign.</summary>
/// <param name="Count">So many pictures stand side by side, each <paramref name="Width"/> × <paramref name="Height"/> pixels.</param>
/// <param name="HoldX">The point of a picture that stays where it is at the sign when the cat gets bigger or smaller.</param>
/// <param name="Scale">How many dp one pixel of a picture is.</param>
/// <param name="AtX">Where that point is at the sign: 0 = its left end, 1 = its right one.</param>
/// <param name="AtY">0 = its upper edge, 1 = its lower one.</param>
public sealed record BatteryArt(BatteryRow Row, int Count, int Width, int Height, double HoldX, double HoldY, double Scale, double AtX, double AtY)
{
    static BatteryArt Sitting(BatteryRow row, int count) => new(row, count, 131, 163, 14.65, 106.06, .1975, 0, .5);

    static readonly BatteryArt[] All =
    [
        Sitting(BatteryRow.Awake, 15),
        Sitting(BatteryRow.Happy, 11),
        Sitting(BatteryRow.Tired, 7),
        // It lies on the sign, a little behind it, so that it follows the round ends of the sign.
        new(BatteryRow.Asleep, 1, 157, 97, 78.5, 87.7, .165, .5, 0),
        new(BatteryRow.Kneading, 12, 158, 135, 79.5, 76.8, .19, .5, 0),
        // Seen from behind, its paws at the lower corners of the sign.
        new(BatteryRow.Hanging, 12, 117, 199, 58.5, 53.8, .2445, .5, 1),
    ];

    public static BatteryArt Of(BatteryPose pose) => All[(int)(pose switch
    {
        BatteryPose.Happy => BatteryRow.Happy,
        BatteryPose.Awake => BatteryRow.Awake,
        BatteryPose.Drowsy or BatteryPose.Yawning => BatteryRow.Tired,
        BatteryPose.Asleep => BatteryRow.Asleep,
        BatteryPose.Kneading => BatteryRow.Kneading,
        _ => BatteryRow.Hanging,
    })];
}

/// <summary>
/// A cat at the phone's own battery sign, behind it: sitting, its head looks out over the sign, its paws and its tail under it. The phone draws
/// the sign in front of everything an app may show, but a part of the sign is see-through. So the cat has a hole there, and the number stays as
/// readable as it is without the cat. All of it is inside the status bar, but for the cat that hangs down from the sign. All in screen pixels.
/// </summary>
/// <param name="X">The place of its pictures on the screen.</param>
/// <param name="SignX">The sign it is made for. It is a pill: its ends are half circles.</param>
/// <param name="Gap">How far the fur stays away from the sign.</param>
/// <param name="Left">Where the left upper corner of a picture of the row comes, and how big one of its pixels is.</param>
public readonly record struct BatterySeat(BatteryPose Pose, int X, int Y, int Width, int Height, double SignX, double SignY, double SignWidth, double SignHeight, double Gap, double Left, double Top, double Scale)
{
    // Measured on ten screenshots of a Samsung Galaxy A56 (One UI, 1080 x 2340), in dp. The sign grows to the left when a bolt (charging) or
    // a leaf (power saving) stands in front of the number. The phone itself moves the whole bar by up to 4 pixels to either side from time
    // to time; Right is the middle of that.
    const double High = 14, Narrow = 24, WithMark = 30, Right = 17.3, Middle = 21.9, HighBar = 34;
    /// <summary>How far the user can move it, in dp, and how big it can be.</summary>
    public const double MostSide = 40, MostUp = 12, Smallest = .7, Biggest = 1.2;

    /// <param name="barHigh">The height of the status bar.</param>
    /// <param name="mark">There is a bolt or a leaf beside the number.</param>
    /// <param name="right">Moved from the usual place by the user, together with the hole, in dp.</param>
    /// <param name="size">1 is the usual size. The hole stays as big as the sign.</param>
    /// <returns>Null when there is no room for a cat.</returns>
    public static BatterySeat? Of(int screenWide, int barHigh, double density, bool mark, double right, double down, double size, BatteryPose pose)
    {
        if (!(density > 0) || barHigh < 12 * density || screenWide < 100 * density) return null;
        var art = BatteryArt.Of(pose);
        double high = High * density, wide = (mark ? WithMark : Narrow) * density;
        double end = Math.Clamp(screenWide + (right - Right) * density, wide, screenWide);
        // Phones with the camera in the screen have a high bar, and their signs are not in the middle of it.
        double middle = Math.Clamp((barHigh >= HighBar * density ? Middle * density : barHigh / 2.0) + down * density, Math.Min(high, barHigh) / 2, barHigh - Math.Min(high, barHigh) / 2);
        // The sitting cat is the tallest that has to stay inside the bar; the others are as much bigger or smaller as it is.
        var tallest = BatteryArt.Of(BatteryPose.Awake);
        double k = Math.Min(Math.Clamp(size, Smallest, Biggest), (barHigh - 2.01) / (tallest.Height * tallest.Scale * density)) * art.Scale * density, w = art.Width * k, h = art.Height * k;
        double left = Math.Clamp(end - wide + art.AtX * wide - art.HoldX * k, 1, screenWide - w - 1), top = middle + (art.AtY - .5) * high - art.HoldY * k;
        bool hangs = pose == BatteryPose.Hanging;
        if (!hangs) top = Math.Clamp(top, 1, Math.Max(1, barHigh - h - 1));
        // A pixel all round for its outline. What hangs is seen from the middle of the sign down, and swings a little when it lets itself down.
        int x = (int)Math.Floor(left) - 1, y = (int)Math.Floor(hangs ? middle : top - 1), x1 = (int)Math.Ceiling(left + w) + 1, y1 = (int)Math.Ceiling(top + h + (hangs ? 2 * density : 0)) + 1;
        return new(pose, x, y, x1 - x, y1 - y, end - wide, middle - high / 2, wide, high, density, left, top, k);
    }

    /// <summary>
    /// A picture of the row (premultiplied, and so is what comes back) at this seat, with the hole. A thin soft line goes round the cat, so that
    /// its white paws can also be seen on a white bar; on a dark one that line does not show.
    /// </summary>
    /// <param name="lowered">How far the hanging cat has come out from behind the sign: 0 = not at all, 1 = all the way.</param>
    public uint[] Picture(uint[] row, int picture, double lowered = 1)
    {
        ArgumentNullException.ThrowIfNull(row);
        var art = BatteryArt.Of(Pose);
        int stride = art.Width * art.Count;
        if (row.Length != stride * art.Height) throw new ArgumentException("not the pictures of this pose", nameof(row));
        ArgumentOutOfRangeException.ThrowIfNegative(picture);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(picture, art.Count);
        double under = SignY + SignHeight, top = Pose == BatteryPose.Hanging ? Top - (1 - lowered) * (Top + art.Height * Scale - under) : Top;
        // While it comes out nothing of it is seen beside the sign; its paws reach up there at last.
        double cut = Pose == BatteryPose.Hanging ? under - SignHeight / 2 * Math.Clamp((lowered - .7) / .3, 0, 1) : double.MinValue;
        var fur = new uint[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            double v0 = Math.Max(0, (Y + y - top) / Scale), v1 = Math.Min(art.Height, (Y + y + 1 - top) / Scale);
            if (v1 <= v0) continue;
            for (int x = 0; x < Width; x++)
            {
                double u0 = Math.Max(0, (X + x - Left) / Scale), u1 = Math.Min(art.Width, (X + x + 1 - Left) / Scale);
                if (u1 > u0) fur[y * Width + x] = CatPortrait.Mean(row, stride, picture * art.Width + u0, v0, picture * art.Width + u1, v1);
            }
        }
        var to = new uint[fur.Length];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                double keep = Math.Clamp(FromSign(X + x + .5, Y + y + .5) - Gap + .5, 0, 1) * Math.Clamp(Y + y + 1 - cut, 0, 1);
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
