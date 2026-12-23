namespace CatPet.Engine;

/// <summary>
/// Pixel art for the Christmas furniture: the tree, a present a cat can hide in, and a snowman. Same units as
/// <see cref="DecorShapes"/> (decor pixels, x from the centre, y up from the floor).
/// </summary>
internal static class FestiveShapes
{
    static uint Hex(string hex)
    {
        var c = Rgb.Parse(hex);
        return 0xFF000000u | (uint)c.R << 16 | (uint)c.G << 8 | (uint)c.B;
    }

    static readonly uint[] Green = [Hex("#6fc27a"), Hex("#479f5f"), Hex("#2f7f4e"), Hex("#22633f"), Hex("#184a33")];
    static readonly uint
        SnowHi = Hex("#ffffff"), Snow = Hex("#eaf2fd"), SnowDk = Hex("#c6d7ee"),
        Trunk = Hex("#7a4f33"), TrunkDk = Hex("#5c3924"),
        Tub = Hex("#c23b3f"), TubHi = Hex("#dd5f59"), TubDk = Hex("#942a33"),
        Gold = Hex("#ffd34f"), GoldHi = Hex("#fff0b0"), GoldDk = Hex("#d99a2b"),
        Paper = Hex("#cf3f46"), PaperHi = Hex("#e4625f"), PaperDk = Hex("#a12c37"), Inside = Hex("#6d1f2c"), InsideHi = Hex("#8a2c38"),
        Ribbon = Hex("#ffe08a"), RibbonDk = Hex("#e0a63f"),
        Coal = Hex("#2c2630"), Carrot = Hex("#f2893a"), CarrotDk = Hex("#cc6322"), Stick = Hex("#6b4a34"),
        Scarf = Hex("#d8343b"), ScarfDk = Hex("#a5262f"), Hat = Hex("#3a3340"), HatHi = Hex("#57505f");

    /// <summary>The colours of the glass balls: (colour, its shade, its light).</summary>
    internal static readonly (string Main, string Dark, string Light)[] BaubleColors =
    [
        ("#e5484d", "#a82b38", "#ffa3a0"), ("#f7c948", "#c98f22", "#fff0b0"), ("#4f9dff", "#2c69c4", "#b5d8ff"),
        ("#ff7fae", "#cc4f80", "#ffd0e0"), ("#9a6bff", "#6a3fce", "#d8c6ff"),
    ];
    static readonly (uint Main, uint Dark, uint Light)[] BaubleInk = [.. BaubleColors.Select(c => (Hex(c.Main), Hex(c.Dark), Hex(c.Light)))];

    // ------------------------------------------------------------------ the tree

    /// <summary>The boughs, lowest first: bottom, top, half width at the bottom and at the top.</summary>
    static readonly (int Yb, int Yt, double Wb, double Wt)[] Tiers = [(13, 44, 31, 12), (30, 59, 25, 9), (46, 73, 19, 6), (61, 85, 13, 3), (74, 94, 7.5, .5)];

    /// <summary>
    /// The glass balls: place and colour. The first <see cref="LowBaubles"/> hang at the bottom, where a cat can reach them.
    /// </summary>
    internal static readonly (int X, int Y, int Look)[] Baubles =
    [
        (-25, 15, 0), (25, 15, 2), (-15, 13, 1), (15, 13, 3),
        (4, 22, 0), (-20, 31, 3), (19, 32, 1), (-7, 34, 2), (8, 40, 4), (-13, 48, 0), (13, 48, 2), (0, 54, 1), (-8, 63, 4), (7, 65, 0), (0, 77, 3),
    ];
    internal const int LowBaubles = 4;

    static readonly (int X, int Y)[] Bulbs =
    [
        (-28, 21), (-19, 17), (-9, 18), (0, 16), (10, 19), (20, 18), (28, 22), (-14, 25), (13, 27),
        (-21, 38), (-12, 35), (1, 33), (12, 35), (21, 39), (-4, 44), (-16, 54), (-6, 50), (6, 52), (16, 55), (-9, 68), (2, 69), (9, 71), (-3, 82), (4, 84),
    ];
    static readonly uint[] BulbInk = [Hex("#ffef9e"), Hex("#ff9b9b"), Hex("#a8d8ff"), Hex("#ffc2dd"), Hex("#c9ffb8")];

    /// <summary>Boughs up to this height are in front of a cat sitting in the tree; its face shows just above.</summary>
    internal const int BoughLine = 46;

    static int Noise(int x, int y) => (int)(((uint)(x * 374761393) + (uint)(y * 668265263) ^ 0x5bd1e995u) * 1274126177u >> 16 & 0x7fff);

    /// <summary>The lower edge of a tier: hanging tips of needles, a little higher at the sides.</summary>
    static int Low(int k, int x)
    {
        var t = Tiers[k];
        int saw = ((x + k * 3 + 60) % 6) switch { 0 => 0, 1 or 5 => 1, 2 or 4 => 2, _ => 3 };
        return t.Yb + saw + (int)Math.Round(3.5 * (x / t.Wb) * (x / t.Wb));
    }

    static double HalfWidth(int k, int y)
    {
        var t = Tiers[k];
        double q = Math.Clamp((t.Yt - y) / (double)(t.Yt - t.Yb - 5), 0, 1);
        return t.Wt + (t.Wb - t.Wt) * Math.Pow(q, 1.12);
    }

    /// <summary>
    /// The tree. <paramref name="fallen"/> = one bit for each ball that is not on it, <paramref name="front"/> = only the boughs in
    /// front of a cat sitting in it.
    /// </summary>
    public static DecorShapes.Canvas Tree(double time, double shake, int fallen, bool front)
    {
        var (w, h) = DecorShapes.Size(DecorKind.XmasTree);
        var c = new DecorShapes.Canvas(w, h);
        int Top(int x) => BoughLine + ((x % 5 + 5) % 5 is 0 or 3 ? 2 : (x % 5 + 5) % 5 == 1 ? -1 : 0) - x * x / 90;
        bool Shown(int x, int y) => !front || y < Top(x);
        void Set(int x, int y, uint col) { if (Shown(x, y)) c.Set(x, y, col); }
        void Rect(int x0, int y0, int x1, int y1, uint col) { for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) Set(x, y, col); }

        // A red tub with a gold band.
        Rect(-8, 0, 8, 2, TubDk); Rect(-9, 2, 9, 9, Tub); Rect(-9, 2, -6, 9, TubHi); Rect(6, 2, 9, 9, TubDk);
        Rect(-10, 8, 10, 11, TubHi); Rect(5, 8, 10, 11, Tub); Rect(-9, 4, 9, 6, Gold); Rect(5, 4, 9, 6, GoldDk);
        Rect(-3, 11, 3, 17, Trunk); Rect(1, 11, 3, 17, TrunkDk);

        for (int k = 0; k < Tiers.Length; k++)
        {
            var t = Tiers[k];
            for (int x = -(int)t.Wb; x <= (int)t.Wb; x++)
                for (int y = Low(k, x); y <= t.Yt; y++)
                {
                    double hw = HalfWidth(k, y);
                    if (Math.Abs(x + .3) > hw) continue;
                    double u = x / Math.Max(1, hw);
                    int edge = y - Low(k, x), tone = u < -.5 ? 1 : u > .42 ? 3 : 2;
                    if (edge <= 1) tone--;                                               // the tips catch the light
                    if (k + 1 < Tiers.Length && Math.Abs(x) <= Tiers[k + 1].Wb && y >= Low(k + 1, x) - 5) tone = Math.Max(tone + 1, 3);   // in the shade of the next tier
                    int n = Noise(x + k * 31, y);
                    if (n % 7 == 0) tone--; else if (n % 9 == 0) tone++;
                    Set(x, y, Green[Math.Clamp(tone, 0, 4)]);
                }
            // Snow lies on the ends of the boughs.
            for (int x = -(int)t.Wb; x <= (int)t.Wb; x++)
            {
                double side = Math.Abs(x) / t.Wb;
                if (side < .52) continue;
                int top = t.Yt;
                while (top > Low(k, x) && Math.Abs(x + .3) > HalfWidth(k, top)) top--;
                if (top - Low(k, x) < 1) continue;
                int thick = side > .9 ? 1 : 2 + (Noise(x, k) % 3 == 0 ? 1 : 0);
                for (int q = 0; q < thick; q++) Set(x, top - q, q == thick - 1 && thick > 1 ? SnowDk : q == 0 ? SnowHi : Snow);
            }
        }

        // Strings of gold beads, sagging from side to side.
        for (int k = 0; k < Tiers.Length - 1; k++)
        {
            double half = Tiers[k].Wb - 4;
            for (int x = -(int)half; x <= half; x++)
            {
                double u = x / half;
                int y = Tiers[k].Yb + 13 - k + (int)Math.Round(u * 3 - 5 * (1 - u * u));
                if ((x + 40) % 2 == 0) Set(x, y, (x + 40) % 6 == 0 ? GoldHi : u > .5 ? GoldDk : Gold);
            }
        }

        // Fairy lights: each blinks at its own moment, never all together.
        for (int i = 0; i < Bulbs.Length; i++)
        {
            var (x, y) = Bulbs[i];
            double on = Math.Sin(time * 1.7 + i * 2.4);
            uint col = BulbInk[i % BulbInk.Length];
            if (on > -.35) { Set(x, y, col); Set(x + 1, y, col); Set(x, y + 1, col); Set(x + 1, y + 1, SnowHi); }
            if (on > .55) { Set(x - 1, y, Mix(col, Green[2], .45)); Set(x + 2, y + 1, Mix(col, Green[2], .45)); Set(x, y + 2, Mix(col, Green[2], .45)); Set(x + 1, y - 1, Mix(col, Green[2], .45)); }
        }

        for (int i = 0; i < Baubles.Length; i++)
        {
            if ((fallen >> i & 1) != 0) continue;
            var (x, y, look) = Baubles[i];
            int sw = (int)Math.Round(shake * Math.Sin(time * 15 + i * 1.9) * 1.6);
            Ball(Set, x + sw, y, BaubleInk[look]);
        }

        if (front)
        {
            // Bough tips and a little snow along the edge a cat looks over.
            for (int x = -13; x <= 13; x++)
            {
                int t = Top(x) - 1, n = Noise(x, 7) % 6;
                c.Set(x, t, n == 0 ? SnowHi : n == 1 ? Snow : Green[0]); c.Set(x, t - 1, Green[n > 3 ? 0 : 1]);
                if (n == 2) c.Set(x, t + 1, Green[1]);
            }
        }
        else
        {
            // The star, with rays that come and go.
            string[] star =
            [
                ".....G.....", ".....G.....", "....GLG....", "GGGGGLGGGGG", ".GGLLLLLGg.", "..GGLLLGg..", "..GGLLGGg..", ".GGGGgGGGg.", ".GGg...ggg.",
            ];
            for (int r = 0; r < star.Length; r++)
                for (int q = 0; q < 11; q++)
                    if (star[r][q] != '.') Set(q - 5, 99 - r, star[r][q] switch { 'L' => GoldHi, 'g' => GoldDk, _ => Gold });
        }

        // Shaken, the whole tree sways: the higher up, the further.
        if (shake > .02)
        {
            double a = shake * Math.Sin(time * 15) * 3.2;
            var src = (uint[])c.Pixels.Clone();
            for (int row = 0; row < c.H; row++)
            {
                int up = c.H - 2 - row, dx = (int)Math.Round(a * Math.Clamp((up - 10) / 85.0, 0, 1.1));
                if (dx == 0) continue;
                for (int x = 0; x < c.W; x++) c.Pixels[row * c.W + x] = x - dx >= 0 && x - dx < c.W ? src[row * c.W + x - dx] : 0;
            }
        }
        // The front has no outline: outside the cat it is the same picture as the back, and must not show.
        if (!front) c.AddOutline();
        return c;
    }

    static uint Mix(uint a, uint b, double t)
    {
        uint Ch(int sh) => (uint)Math.Round((a >> sh & 255) * (1 - t) + (b >> sh & 255) * t) << sh;
        return 0xFF000000u | Ch(16) | Ch(8) | Ch(0);
    }

    /// <summary>A glass ball 5 pixels wide on a gold cap; (x, y) is its middle.</summary>
    static void Ball(Action<int, int, uint> set, int x, int y, (uint Main, uint Dark, uint Light) c)
    {
        string[] art = [".ggg.", "MMMMM", "MLLMD", "MLMMD", "MMMDD", ".DDD."];
        for (int r = 0; r < art.Length; r++)
            for (int q = 0; q < 5; q++)
                if (art[r][q] != '.') set(x - 2 + q, y + 3 - r, art[r][q] switch { 'g' => Gold, 'L' => c.Light, 'D' => c.Dark, _ => c.Main });
    }

    // ------------------------------------------------------------------ the present

    /// <summary>
    /// A wrapped present. <paramref name="open"/> 0 = shut, 1 = the lid leans against its left side; in between the lid flies there.
    /// </summary>
    public static DecorShapes.Canvas Gift(double time, double shake, double open, bool front)
    {
        bool shut = open < .03;
        var c = new DecorShapes.Canvas(shut || front ? 46 : 92, shut || front ? 40 : 66);
        int hop = shut && !front ? (int)Math.Round(shake * Math.Abs(Math.Sin(time * 17)) * 3) : 0;
        if (!shut && !front)
        {
            double e = open * open * (3 - 2 * open), turn = 75 * Math.PI / 180 * e;
            Lid(c, M.Lerp(0, -17.5, e), M.Lerp(14, 18.4, e) + 24 * Math.Sin(Math.PI * Math.Min(1, open)), turn);
        }
        // The box, with a ribbon round it.
        c.Rect(-17, 0, 17, 15, Paper); c.Rect(-17, 0, -14, 15, PaperHi); c.Rect(13, 0, 17, 15, PaperDk); c.Rect(-17, 0, 17, 1, PaperDk);
        foreach (var (x, y) in new[] { (-10, 4), (-10, 11), (8, 4), (8, 11), (-7, 7) }) { c.Set(x, y, PaperHi); c.Set(x + 1, y, PaperHi); c.Set(x, y + 1, PaperHi); c.Set(x + 1, y + 1, GoldHi); }
        c.Rect(-3, 0, 3, 15, Ribbon); c.Rect(2, 0, 3, 15, RibbonDk); c.Rect(-3, 0, 3, 1, RibbonDk);
        if (shut) Lid(c, 0, 14 + hop, 0);
        else c.Rect(-16, 14, 16, 15, front ? PaperHi : Inside);
        // It wriggles while a cat hides in it.
        if (shut && shake > .02)
        {
            int dx = (int)Math.Round(Math.Sin(time * 23) * shake * 1.7);
            if (dx != 0)
            {
                var src = (uint[])c.Pixels.Clone();
                Array.Clear(c.Pixels);
                for (int y = 0; y < c.H; y++)
                    for (int x = 0; x < c.W; x++)
                        if (x - dx >= 0 && x - dx < c.W) c.Pixels[y * c.W + x] = src[y * c.W + x - dx];
            }
        }
        c.AddOutline();
        return c;
    }

    static DecorShapes.Canvas? _lid;

    /// <summary>The lid and its bow, turned by <paramref name="turn"/> radians (left = +) around the middle of its rim at (x, y).</summary>
    static void Lid(DecorShapes.Canvas c, double x, double y, double turn)
    {
        if (_lid is null)
        {
            var l = new DecorShapes.Canvas(38, 11);
            l.Rect(-19, 0, 19, 6, PaperHi); l.Rect(-19, 0, 19, 1, PaperDk); l.Rect(14, 0, 19, 6, Paper);
            l.Rect(-3, 0, 3, 6, Ribbon); l.Rect(2, 0, 3, 6, RibbonDk);
            Bow(l, 0, 6);
            _lid = l;
        }
        double cs = Math.Cos(turn), sn = Math.Sin(turn);
        for (int py = 0; py < c.H - 2; py++)
            for (int px = -(c.W - 2) / 2; px < (c.W - 2) / 2; px++)
            {
                double dx = px + .5 - x, dy = py + .5 - y;
                uint v = _lid.Get((int)Math.Floor(dx * cs + dy * sn), (int)Math.Floor(dy * cs - dx * sn));
                if (v != 0) c.Set(px, py, v);
            }
    }

    static void Bow(DecorShapes.Canvas c, int x, int y)
    {
        string[] art = [".RRR...RRR.", "RLLRR.RRLLr", "RL.RRLRR.Lr", "RRRRrLrRRRr", ".rRR.r.RRr."];
        for (int r = 0; r < art.Length; r++)
            for (int q = 0; q < 11; q++)
                if (art[r][q] != '.') c.Set(x - 5 + q, y + 4 - r, art[r][q] switch { 'L' => GoldHi, 'r' => RibbonDk, _ => Ribbon });
    }

    // ------------------------------------------------------------------ the snowman

    public static DecorShapes.Canvas Snowman(double time, double shake)
    {
        var (w, h) = DecorShapes.Size(DecorKind.Snowman);
        var c = new DecorShapes.Canvas(w, h);
        void Lump(double cx, double cy, double rx, double ry)
        {
            for (int y = (int)(cy - ry) - 1; y <= cy + ry + 1; y++)
                for (int x = (int)(cx - rx) - 1; x <= cx + rx + 1; x++)
                {
                    double u = (x + .5 - cx) / rx, v = (y + .5 - cy) / ry, d = u * u + v * v;
                    if (d > 1 || y < 0) continue;
                    double light = -u * .55 + v * .75;
                    c.Set(x, y, light > .15 || d < .2 ? SnowHi : light > -.42 ? Snow : SnowDk);
                }
        }
        int lean = (int)Math.Round(shake * Math.Sin(time * 13) * 1.6);
        Lump(0, 11, 15, 12); Lump(0, 28, 11, 9.5); Lump(lean, 42.5, 8.5, 8);
        // Twig arms.
        foreach (int s in new[] { -1, 1 })
        {
            for (int i = 0; i < 8; i++) c.Set(s * (10 + i), 29 + i * 2 / 3, Stick);
            c.Set(s * 16, 35, Stick); c.Set(s * 15, 36, Stick); c.Set(s * 18, 33, Stick);
        }
        // Face, buttons, scarf and hat.
        c.Rect(lean - 4, 44, lean - 2, 46, Coal); c.Rect(lean + 3, 44, lean + 5, 46, Coal);
        c.Rect(lean, 42, lean + 4, 44, Carrot); c.Rect(lean + 4, 42, lean + 6, 43, Carrot); c.Rect(lean, 42, lean + 4, 43, CarrotDk);
        c.Set(lean - 3, 40, Coal); c.Set(lean - 1, 39, Coal); c.Set(lean + 1, 39, Coal); c.Set(lean + 3, 40, Coal);
        c.Rect(-1, 28, 1, 30, Coal); c.Rect(-1, 23, 1, 25, Coal);
        c.Rect(-8, 34, 8, 37, Scarf); c.Rect(-8, 34, 8, 35, ScarfDk); c.Rect(3, 26, 7, 34, Scarf); c.Rect(6, 26, 7, 34, ScarfDk); c.Rect(3, 28, 7, 29, SnowHi); c.Rect(3, 26, 4, 27, ScarfDk);
        c.Rect(lean - 9, 49, lean + 9, 51, Hat); c.Rect(lean - 6, 51, lean + 6, 59, Hat); c.Rect(lean - 5, 52, lean - 3, 58, HatHi); c.Rect(lean - 6, 51, lean + 6, 53, Scarf);
        c.AddOutline();
        return c;
    }

    /// <summary>One ball of snow with light from the top left. The specks turn with it when it rolls.</summary>
    static void Ball(DecorShapes.Canvas c, double cx, double cy, double r, double angle)
    {
        for (int y = (int)Math.Floor(cy - r); y <= cy + r; y++)
            for (int x = (int)Math.Floor(cx - r); x <= cx + r; x++)
            {
                double u = (x + .5 - cx) / r, v = (y + .5 - cy) / r, d = u * u + v * v;
                if (d > 1) continue;
                double light = -u * .55 + v * .75;
                c.Set(x, y, light > .2 || d < .12 ? SnowHi : light > -.45 ? Snow : SnowDk);
            }
        for (int i = 0; i < 4; i++)
        {
            double a = -angle + i * 1.7, q = r * (.3 + .14 * i);
            c.Set((int)Math.Floor(cx + Math.Cos(a) * q), (int)Math.Floor(cy + Math.Sin(a) * q), i % 2 == 0 ? SnowDk : Snow);
        }
    }

    /// <summary>A snowball of <paramref name="r"/> decor pixels.</summary>
    public static DecorShapes.Canvas Snowball(double r, double angle)
    {
        int n = 2 * (int)Math.Ceiling(r) + 2;
        var c = new DecorShapes.Canvas(n, n);
        Ball(c, 0, n / 2, r, angle);
        c.AddOutline();
        return c;
    }

    static readonly (uint Main, uint Dark)[] Woolly = [(Scarf, ScarfDk), (Hex("#2fa36b"), Hex("#1f7a4f")), (Hex("#4f8fe0"), Hex("#2f66b0"))];

    /// <summary>A snowman of three balls the user has rolled, with a hat and scarf in one of three colours.</summary>
    public static DecorShapes.Canvas Rolled(double[] r, int tint, double time, double shake)
    {
        var (a, b, h) = DecorShapes.RolledAt(r);
        var (wool, woolDk) = Woolly[Math.Abs(tint) % Woolly.Length];
        var c = new DecorShapes.Canvas(2 * (int)Math.Ceiling(Math.Max(r[0], r[1] + 6)) + 4, (int)Math.Ceiling(DecorShapes.RolledHeight(r)) + 3);
        int lean = (int)Math.Round(shake * Math.Sin(time * 13) * 1.4), mid = (int)Math.Round(b), top = (int)Math.Round(h), w = Math.Max(2, (int)Math.Round(r[2]));
        // Twigs for arms, behind the middle ball.
        foreach (int s in new[] { -1, 1 })
        {
            int from = (int)Math.Round(r[1] * .8);
            for (int i = 0; i < 6; i++) c.Set(s > 0 ? from + i : -from - 1 - i, mid + 1 + i * 2 / 3, Stick);
            c.Set(s > 0 ? from + 4 : -from - 5, mid + 5, Stick);
        }
        Ball(c, 0, a, r[0], 0); Ball(c, 0, b, r[1], 1); Ball(c, lean, h, r[2], 2);
        c.Set(0, mid + 1, Coal); c.Set(0, mid - 2, Coal);
        // The scarf between body and head, one end hanging down.
        int neck = (int)Math.Round((b + r[1] * .82 + h - r[2] * .82) / 2);
        c.Rect(-w, neck - 1, w + 1, neck + 1, wool); c.Rect(-w, neck - 1, w + 1, neck, woolDk);
        c.Rect(1, neck - 5, 3, neck - 1, wool); c.Set(2, neck - 5, woolDk);
        c.Set(lean - 2, top + 1, Coal); c.Set(lean + 1, top + 1, Coal);
        c.Rect(lean, top - 1, lean + 3, top, Carrot); c.Set(lean, top - 1, CarrotDk);
        // A knitted hat with a pompom, or a top hat.
        int brim = (int)Math.Round(h + r[2] * .55);
        if (tint % 3 == 1)
        {
            c.Rect(lean - w, brim, lean + w + 1, brim + 1, Hat); c.Rect(lean - w + 2, brim + 1, lean + w - 1, brim + 5, Hat);
            c.Rect(lean - w + 2, brim + 1, lean + w - 1, brim + 2, wool); c.Rect(lean - w + 3, brim + 2, lean - w + 4, brim + 5, HatHi);
        }
        else
        {
            c.Rect(lean - w + 1, brim, lean + w, brim + 1, SnowHi); c.Rect(lean - w + 1, brim + 1, lean + w, brim + 3, wool);
            c.Rect(lean - w + 2, brim + 3, lean + w - 1, brim + 4, wool); c.Rect(lean + w - 2, brim + 1, lean + w, brim + 2, woolDk);
            c.Rect(lean - 1, brim + 4, lean + 1, brim + 6, SnowHi);
        }
        c.AddOutline();
        return c;
    }

    // ------------------------------------------------------------------ fairy lights on a cable

    /// <summary>One drop of the light cable is this wide, in light pixels.</summary>
    const int Swag = 26;

    /// <summary>A cable with coloured bulbs, hanging in swags. Row 0 is the top edge; 2 world units to a pixel suits a desktop.</summary>
    public static (uint[] Px, int W, int H) Lights(int width, double time)
    {
        const int H = 17;
        int n = Math.Max(1, (int)Math.Round(width / (double)Swag));
        double span = width / (double)n;
        var px = new uint[width * H];
        void Set(int x, int y, uint c) { if (x >= 0 && y >= 0 && x < width && y < H) px[y * width + x] = c; }
        int Cable(double x) { double u = x / span % 1 * 2 - 1; return (int)Math.Round(5.5 * (1 - u * u)); }
        uint wire = Hex("#2f5d43"), cap = Hex("#3d3a44");
        for (int x = 0; x < width; x++) { int y = Cable(x); Set(x, y, wire); if (x > 0 && Math.Abs(Cable(x - 1) - y) > 1) Set(x, (y + Cable(x - 1)) / 2, wire); }
        int bulbs = n * 3;
        for (int i = 0; i < bulbs; i++)
        {
            int x = (int)Math.Round((i + .5) * width / bulbs), y = Cable(x) + 1;
            var (main, dark, light) = BaubleInk[i % BaubleInk.Length];
            bool on = Math.Sin(time * 2.1 + i * 2.3) > -.3;
            if (on)
            {
                // A soft glow round a lit bulb.
                for (int dy = -4; dy <= 5; dy++)
                    for (int dx = -5; dx <= 5; dx++)
                    {
                        double d = Math.Sqrt(dx * dx + dy * dy);
                        if (d > 5 || x + dx < 0 || x + dx >= width || y + 3 + dy < 0 || y + 3 + dy >= H || px[(y + 3 + dy) * width + x + dx] != 0) continue;
                        uint a = (uint)(70 * (1 - d / 5.5));
                        uint Ch(int sh) => (main >> sh & 255) * a / 255 << sh;
                        Set(x + dx, y + 3 + dy, a << 24 | Ch(16) | Ch(8) | Ch(0));
                    }
            }
            string[] art = [".cc.", ".cc.", "LLMM", "LMMM", "LMMD", ".MD."];
            for (int r = 0; r < art.Length; r++)
                for (int q = 0; q < 4; q++)
                    if (art[r][q] != '.') Set(x - 2 + q, y + r, art[r][q] switch { 'c' => cap, 'L' => on ? light : main, 'D' => dark, _ => on ? main : dark });
        }
        return (px, width, H);
    }
}

/// <summary>What cats do with the Christmas furniture: swat glass balls off the tree, climb into it, hide in a present.</summary>
public sealed partial class CatWorld
{
    /// <summary>The nearest piece of a kind the cat stands at.</summary>
    Decor? DecorAt(Cat c, DecorKind kind) => _decor.Where(d => d.Kind == kind && Math.Abs(d.X - c.X) < d.Width / 2 + c.Half * 1.8)
        .MinBy(d => Math.Abs(d.X - c.X));

    /// <summary>The low glass ball on one side of the tree that still hangs there, the outer one first; -1 = none.</summary>
    static int LowBall(Decor tree, int side)
    {
        int best = -1;
        for (int i = 0; i < FestiveShapes.LowBaubles; i++)
        {
            int x = FestiveShapes.Baubles[i].X;
            if (Math.Sign(x) != side || (tree.Fallen >> i & 1) != 0) continue;
            if (best < 0 || Math.Abs(x) > Math.Abs(FestiveShapes.Baubles[best].X)) best = i;
        }
        return best;
    }

    /// <summary>A glass ball comes off the tree and becomes a toy.</summary>
    internal Toy? DropBall(Decor tree, int i, int dir)
    {
        if (i < 0 || (tree.Fallen >> i & 1) != 0) return null;
        var (x, y, look) = FestiveShapes.Baubles[i];
        var t = new Toy(ToyKind.Bauble, _nextToy++)
        {
            R = 2.5 * tree.Pixel, X = tree.X + x * tree.Pixel, Y = tree.Y - y * tree.Pixel, Vx = dir * Range(60, 150), Vy = -Range(40, 120),
            Look = look, Home = tree, HomeIndex = i, Left = Range(28, 45),
        };
        tree.Fallen |= 1 << i;
        _toys.Add(t);
        return t;
    }

    /// <summary>At the tree: watches a glass ball, swats it a few times until it drops, then chases it.</summary>
    bool UpdTree(Cat c, double dt)
    {
        var d = c.Data;
        if (d.Dec is not { } tree || !_decor.Contains(tree)) return true;
        c.Needs.Fun = Math.Min(100, c.Needs.Fun + dt * 3.5);
        d.Bat = Math.Max(0, d.Bat - dt); d.Wait -= dt;
        if (d.Bat > 0 || d.Wait > 0) return false;
        if (d.N >= d.Max) return true;
        d.Bat = .3; d.N++; d.LookUp = Rng.NextDouble() < .5;
        d.Wait = Range(.7, 1.4);
        tree.Shake = Math.Max(tree.Shake, .75);
        Shed(tree, 3);
        if (d.N < d.Max) return false;
        d.Wait = .35;
        if (DropBall(tree, LowBall(tree, c.X < tree.X ? -1 : 1), c.Facing) is not null) c.After = CatState.Play;
        else if (Rng.NextDouble() < .5) Meow(c, 1.15);
        return false;
    }

    /// <summary>In a present: quiet, then a wriggle or a muffled mew, until it pops out.</summary>
    bool UpdHide(Cat c, double dt)
    {
        var d = c.Data;
        if (c.InBox is not { Kind: DecorKind.Gift } gift) return true;
        d.Wait -= dt;
        if (c.T > .8 && d.Wait <= 0)
        {
            d.Wait = Range(1, 2);
            gift.Shake = 1;
            if (Rng.NextDouble() < .4) Say(c, Lang.IsThai ? Pick("...?", "ฮิฮิ") : Pick("...?", "Hehe"));
        }
        return false;
    }

    /// <summary>The lid flies off and the cat looks out.</summary>
    void PopOut(Cat c)
    {
        if (!c.IsHidden || c.InBox is not { } gift) return;
        c.LandT = .16;
        Sparks(gift.X, gift.Y - 16 * gift.Pixel, 14, 150, c);
        Say(c, Lang.IsThai ? Pick("จ๊ะเอ๋!", "เมี้ยว~!") : Pick("Surprise!", "Meow~!"));
        Meow(c, 1.15);
        c.Needs.Fun = Math.Min(100, c.Needs.Fun + 15);
    }

    /// <summary>Coloured twinkles flying up from a point.</summary>
    internal void Sparks(double x, double y, int n, double speed, Cat? owner = null)
    {
        if (ReducedMotion) return;
        for (int i = 0; i < n && _parts.Count < MaxParticles; i++)
        {
            double a = Range(-Math.PI * .92, -Math.PI * .08), v = speed * Range(.5, 1.2);
            _parts.Add(new Particle
            {
                Kind = ParticleKind.Spark, Owner = owner, X = x + Range(-14, 14), Y = y + Range(-4, 4), Vx = Math.Cos(a) * v, Vy = Math.Sin(a) * v * 1.3,
                G = 260, MaxLife = Range(.8, 1.4), Size = Range(.7, 1.3), Tint = Rng.Next(6),
            });
        }
    }

    /// <summary>A little snow falls off the tree when it is knocked (only while it snows).</summary>
    void Shed(Decor tree, int n)
    {
        if (Snow.Level < .3 || ReducedMotion) return;
        for (int i = 0; i < n && _parts.Count < MaxParticles; i++)
        {
            double u = Range(-1, 1), up = Range(.2, .75);
            _parts.Add(new Particle
            {
                Kind = ParticleKind.Snow, X = tree.X + u * tree.Width * .45 * (1.1 - up), Y = tree.Y - up * tree.Height,
                Vx = Range(-12, 12), Vy = Range(0, 20), G = 240, MaxLife = Range(.7, 1.1), Size = Range(.7, 1.2),
            });
        }
    }

    /// <summary>Lids that open and shut, and glass balls that find their way back to the tree.</summary>
    void UpdateFestive(double dt)
    {
        foreach (var d in _decor)
        {
            if (d.Kind == DecorKind.Gift)
            {
                bool open = d.Occupant is { } o ? !(o.State == CatState.Hide)
                    : _cats.Any(c => c.State == CatState.GoTo && c.Data.Dec == d && (c.Data.At || c.IsAirborne));
                double was = d.Open;
                if (open) d.Ajar = .7; else if (d.Occupant is not null) d.Ajar = 0; else d.Ajar -= dt;
                d.Open = open || d.Ajar > 0 ? Math.Min(1, d.Open + dt / .32) : Math.Max(0, d.Open - dt / .4);
                if (was > 0 && d.Open == 0) d.Shake = Math.Max(d.Shake, .4);   // the lid drops into place
            }
            else if (d.Kind == DecorKind.XmasTree)
            {
                int off = 0;
                foreach (var t in _toys) if (t.Home == d) off |= 1 << t.HomeIndex;
                d.Fallen = off;
            }
        }
        for (int i = _toys.Count - 1; i >= 0; i--)
        {
            var t = _toys[i];
            if (t.Home is not { } tree) continue;
            t.Left -= dt;
            bool wanted = t.IsHeld || _cats.Any(c => c.State == CatState.Play && c.Data.Toy == t);
            if (_decor.Contains(tree) && (t.Left > 0 || (wanted && t.Left > -30))) continue;
            Sparks(t.X, t.Y, 5, 60);
            RemoveToy(t);
            if (!_decor.Contains(tree)) continue;
            var (x, y, _) = FestiveShapes.Baubles[t.HomeIndex];
            Sparks(tree.X + x * tree.Pixel, tree.Y - y * tree.Pixel, 5, 60);
            tree.Shake = Math.Max(tree.Shake, .25);
        }
    }
}
