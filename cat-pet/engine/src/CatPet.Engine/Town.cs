namespace CatPet.Engine;

public enum TownWeather { Clear, Snow, Rain, Blossom }

/// <summary>
/// A harbour town on its hill, seen across the bay from the wooden pier the cats walk on. Everything is painted here, block by block: old
/// shophouses along the water, houses up the slope, a chedi on top, a lighthouse on its cape, limestone islands, boats. It is lit by the
/// hour, and it lives: windows go on and off, the sea moves, smoke rises, the light turns.
/// </summary>
public sealed partial class Town
{
    /// <summary>Rows below the ground line, the front of the pier.</summary>
    public const int Under = 32;
    /// <summary>How high above the ground line the sea ends at the sky.</summary>
    const int Horizon = 128;

    enum Kind : byte { Sky, Sea, Solid, Glass, Lamp }

    public int Columns { get; }
    public int Rows { get; }
    /// <summary>The row of the ground line.</summary>
    public int Ground { get; }
    /// <summary>What is to be seen now, 0xFFRRGGBB.</summary>
    public uint[] Pixels { get; }
    public double Hour { get; private set; } = double.NaN;
    public TownWeather Weather { get; private set; }

    readonly int _seed, _coast;

    /// <summary>
    /// Something painted, before any light falls on it: its colour, how much it faces the light, how much air is before it. Panes and lights
    /// belong to a group that is lit or dark: 0 whenever it is dark outside, above 0 a window, below 0 a shop.
    /// </summary>
    sealed class Layer(int wide, int high)
    {
        public readonly int Wide = wide, High = high;
        public readonly Rgb[] Own = new Rgb[wide * high];
        public readonly float[] Face = new float[wide * high];
        public readonly byte[] Far = new byte[wide * high];
        public readonly Kind[] Kinds = new Kind[wide * high];
        public readonly short[] Group = new short[wide * high];
        public readonly List<Light> Lights = [];
        public readonly uint[] Lit = new uint[wide * high];
    }
    readonly record struct Light(double X, double Y, double R, Rgb C, double Power, short Group);

    readonly Layer _town;
    /// <summary>What is painted on now.</summary>
    Layer _on;
    readonly List<(int X, int Y)> _chimneys = [], _bulbs = [];
    byte _air;
    short _group, _panes;
    Random _dice = new(0);
    DayLight _day;
    bool Snowy => Weather == TownWeather.Snow;

    public Town(int columns, int above, int seed = 7)
    {
        Columns = Math.Max(120, columns); Ground = Math.Max(300, above); Rows = Ground + Under; _seed = seed;
        _coast = Math.Max(Columns - 152, (int)(Columns * .42));
        Pixels = new uint[Columns * Rows];
        _on = _town = new Layer(Columns, Rows);
    }

    // ------------------------------------------------------------------ the light of the day

    readonly record struct DayLight(double Hour, Rgb Top, Rgb Mid, Rgb Low, Rgb Round, Rgb Key, Rgb Air, double Lamps, double Stars)
    {
        public DayLight To(DayLight b, double t) => new(Hour + (b.Hour - Hour) * t, Top.Mix(b.Top, t), Mid.Mix(b.Mid, t), Low.Mix(b.Low, t), Round.Mix(b.Round, t), Key.Mix(b.Key, t), Air.Mix(b.Air, t), Lamps + (b.Lamps - Lamps) * t, Stars + (b.Stars - Stars) * t);
    }

    // Round = the light from everywhere, Key = that of the sun or the moon, both in per cent of white.
    static readonly DayLight Night = new(0, new(9, 13, 34), new(20, 33, 74), new(58, 82, 128), new(25, 31, 50), new(15, 18, 25), new(48, 68, 112), 1, 1);
    static readonly DayLight[] Days =
    [
        Night, Night with { Hour = 4.6 },
        new(5.7, new(28, 40, 88), new(98, 96, 154), new(240, 172, 150), new(40, 40, 55), new(30, 21, 20), new(168, 140, 162), .85, .35),
        new(6.8, new(86, 132, 198), new(192, 194, 216), new(255, 216, 172), new(58, 57, 63), new(44, 34, 23), new(230, 202, 190), .12, 0),
        new(9, new(62, 134, 212), new(122, 187, 234), new(206, 234, 244), new(66, 70, 78), new(40, 38, 31), new(180, 213, 234), 0, 0),
        new(15.5, new(62, 128, 206), new(134, 188, 228), new(222, 232, 230), new(66, 68, 74), new(43, 38, 28), new(192, 212, 226), 0, 0),
        new(17.4, new(74, 108, 184), new(212, 168, 172), new(255, 198, 122), new(58, 50, 53), new(50, 33, 17), new(236, 188, 152), .25, 0),
        new(18.3, new(42, 43, 104), new(164, 86, 130), new(255, 148, 98), new(42, 36, 49), new(42, 22, 13), new(202, 120, 122), .9, .15),
        new(19.2, new(17, 24, 62), new(50, 58, 116), new(128, 106, 152), new(27, 31, 51), new(17, 17, 25), new(80, 82, 134), 1, .7),
        Night with { Hour = 20.3 }, Night with { Hour = 24 },
    ];

    static DayLight At(double hour, TownWeather weather)
    {
        hour = ((hour % 24) + 24) % 24;
        int i = 1; while (i < Days.Length - 1 && Days[i].Hour < hour) i++;
        var (a, b) = (Days[i - 1], Days[i]);
        var d = b.Hour <= a.Hour ? a : a.To(b, (hour - a.Hour) / (b.Hour - a.Hour));
        // Clouds take the colour out of the sky, more by day than by night.
        double grey = weather switch { TownWeather.Rain => .62, TownWeather.Snow => .34, _ => 0 };
        if (grey == 0) return d;
        static Rgb Dull(Rgb c, double k, double dark) { double l = (c.R * .3 + c.G * .59 + c.B * .11) * dark; return c.Mix(new Rgb(l * .96, l, l * 1.08), k); }
        double dim = weather == TownWeather.Rain ? .82 : .97;
        return d with { Top = Dull(d.Top, grey, dim), Mid = Dull(d.Mid, grey, dim), Low = Dull(d.Low, grey, dim), Air = Dull(d.Air, grey * .8, dim), Key = d.Key.Mix(new Rgb(0, 0, 0), grey * .7), Lamps = Math.Min(1, d.Lamps + (weather == TownWeather.Rain ? .3 : .1)), Stars = d.Stars * (weather == TownWeather.Rain ? 0 : .55) };
    }

    /// <summary>
    /// The weather when nobody has chosen one: snow while it is switched on, blossoms in March and April, showers of a few hours from May to
    /// October, and else a clear sky. The same for the same hour, however often it is asked.
    /// </summary>
    public static TownWeather WeatherAt(DateTime when, bool snow) => snow ? TownWeather.Snow : when.Month switch
    {
        3 or 4 => TownWeather.Blossom,
        >= 5 and <= 10 when Hash(when.DayOfYear, when.Hour / 3, 120 + when.Year % 100) < .3 => TownWeather.Rain,
        _ => TownWeather.Clear,
    };

    /// <summary>Paints the town for an hour of the day (0..24) and a weather. The next <see cref="Step"/> shows it.</summary>
    public void Set(double hour, TownWeather weather)
    {
        bool rebuild = double.IsNaN(Hour) || weather != Weather;
        Hour = hour; Weather = weather; _day = At(hour, weather);
        if (rebuild) Build();
        Shine(_town);
        foreach (var b in _boats) Shine(b.Look);
        Heaven();
        _tick = long.MinValue;
    }

    // ------------------------------------------------------------------ painting

    static readonly int[] Bayer = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];
    /// <summary>-.5 .. .5, in the pattern old screens used to mix two colours.</summary>
    static double Mesh(int x, int y) => Bayer[(y & 3) * 4 + (x & 3)] / 16.0 - .47;
    static double Hash(int x, int y, int k = 0) { uint h = (uint)(x * 374761393 + y * 668265263 + k * 1274126177); h = (h ^ h >> 13) * 1274126177; return ((h ^ h >> 16) & 0xFFFF) / 65536.0; }
    static double Soft(double u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }
    static double Wave(double x, int k) { int i = (int)Math.Floor(x); return Hash(i, k) + (Hash(i + 1, k) - Hash(i, k)) * Soft(x - i); }

    static Rgb C(int rgb) => new(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
    static readonly Rgb SnowTop = C(0xF1F5FC), SnowLow = C(0xBCCBE6), Wood = C(0x8A6146), DarkWood = C(0x5C4032), Stone = C(0xB4AFA4), DarkStone = C(0x7E7C80), White = C(0xF2EFE6), Gold = C(0xE8B84A);

    void Put(int x, int y, Rgb c, double face = .8, Kind kind = Kind.Solid)
    {
        if ((uint)x >= (uint)_on.Wide || (uint)y >= (uint)_on.High) return;
        int i = y * _on.Wide + x;
        (_on.Own[i], _on.Face[i], _on.Far[i], _on.Kinds[i], _on.Group[i]) = (c, (float)face, _air, kind, _group);
    }

    /// <summary>A box from (x, y) down and to the right; the last column and row are not in it.</summary>
    void Box(int x0, int y0, int x1, int y1, Rgb c, double face = .8, Kind kind = Kind.Solid) { for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) Put(x, y, c, face, kind); }
    void Lamp(int x, int y, Rgb c, double r, double power) { _group = 0; Put(x, y, c, 1, Kind.Lamp); Glow(x + .5, y + .5, r, c, power); }
    void Glow(double x, double y, double r, Rgb c, double power) => _on.Lights.Add(new(x, y, r, c, power, _group));
    /// <summary>Snow that lies on an edge.</summary>
    void Cap(int x0, int x1, int y, int thick = 2)
    {
        if (!Snowy) return;
        for (int x = x0; x < x1; x++)
        {
            int up = thick - (x == x0 || x == x1 - 1 ? 1 : 0) - (Hash(x, y, 5) < .22 ? 1 : 0);
            for (int k = 0; k < up; k++) Put(x, y - 1 - k, k == 0 && up > 1 ? SnowLow : SnowTop, 1);
        }
    }

    int Up(int h) => Ground - h;

    void Build()
    {
        _dice = new Random(_seed);
        _on = _town;
        Array.Clear(_town.Kinds); _town.Lights.Clear(); _chimneys.Clear(); _bulbs.Clear(); _boats.Clear();
        _panes = 0; _group = 0;
        for (int y = Up(Horizon); y < Rows; y++) for (int x = 0; x < Columns; x++) { _air = 0; Put(x, y, C(0x2E5C78), 1, Kind.Sea); }
        _air = 196; Island(_coast - 34, 34, 46, 1); Island(_coast - 8, 26, 30, 2);
        _air = 160; Island(78, 22, 58, 3); Island(100, 15, 30, 4); Island(66, 13, 24, 5);
        _air = 104; Cape();
        Hill();
        _air = 0; Pier();
        Array.Clear(_shore);
        for (int x = 0; x < Columns; x++) { int y = Up(56); while (y > 1 && _town.Kinds[(y - 1) * Columns + x] == Kind.Sea) y--; _shore[x] = y; }
        Boats();
        _on = _town;
    }

    /// <summary>One of the steep limestone islands of these waters: bare cliffs with streaks, green on top, eaten away at the water.</summary>
    void Island(int cx, int half, int high, int k)
    {
        int foot = Up(Horizon) + 1;
        for (int x = cx - half; x <= cx + half; x++)
        {
            double u = (x - cx) / (double)half, top = high * Math.Pow(Math.Max(0, 1 - Math.Pow(Math.Abs(u), 3.2)), .55) * (.72 + .28 * Wave(x / 7.0, k)) + 5 * Wave(x / 2.6, k + 9) - 2;
            for (int h = 0; h < top; h++)
            {
                double t = h / Math.Max(1, top), streak = Hash(x, k, 3) * .5 + Wave(h / 9.0 + x * .7, k + 20) * .5;
                bool green = t > .62 + .3 * streak || Hash(x, h, k) < .1 + .16 * t;
                Put(x, foot - h, green ? C(0x4E7A5C).Mix(C(0x7BA06A), Hash(x / 2, h / 2, k)) : C(0x9C978E).Mix(C(0xD8D0C0), streak), green ? .7 : .45 + .5 * (u < 0 ? .8 : .35) + .2 * streak);
            }
            if (Snowy) for (int d = 0; d < 3 + 3 * Wave(x / 3.0, k + 40); d++) if (top > 6) Put(x, foot - (int)top + d, SnowTop, .9);
            if (Math.Abs(u) < .9) Put(x, foot, C(0x55606A), .2);
        }
    }

    // ------------------------------------------------------------------ the cape and its lighthouse

    void Cape()
    {
        int foot = Up(100), wide = 74;
        double Top(int x) => 30 * Math.Pow(Math.Max(0, 1 - Math.Pow(x / (double)wide, 2.6)), .7) + 4 * Wave(x / 5.0, 61);
        for (int x = 0; x < wide; x++)
            for (int h = 0; h < Top(x); h++)
            {
                double top = Top(x); bool grass = h > top - 5 - 3 * Hash(x / 2, 7);
                double slab = Wave(x / 4.0 + h * .35, 70 + h / 5);
                Put(x, foot - h, grass ? C(0x6E9A5E).Mix(C(0x94B46C), Hash(x, h, 8)) : C(0x7A726C).Mix(C(0xB6AA9A), slab), grass ? .8 : .35 + .5 * slab);
                if (Snowy && h > top - 3 - 2 * Hash(x / 3, 9)) Put(x, foot - h, h > top - 2 ? SnowTop : SnowLow, 1);
            }
        // Rocks in the surf.
        foreach (var (x, r) in new[] { (70, 5), (79, 3), (60, 4), (87, 2) })
            for (int dy = 0; dy < r; dy++) for (int dx = -r; dx <= r; dx++) if (dx * dx / 1.6 + dy * dy < r * r) Put(x + dx, foot - dy + 1, Snowy && dy > r - 2.4 ? SnowTop : C(0x6A6466).Mix(C(0x9A928C), Hash(x + dx, dy)), .4 + .1 * dy);
        for (int x = 0; x < wide + 16; x++) if (Hash(x, 77) < .62) Put(x, foot + 1 + (Hash(x, 78) < .4 ? 1 : 0), C(0xD8E8EE), .8);
        Pine(6, foot - 28, 26); Pine(14, foot - 29, 19); Pine(56, foot - 25, 17); Pine(62, foot - 21, 12);
        Lighthouse(34, foot - (int)Top(34) + 1);
        // The keeper's house.
        House(41, foot - (int)Top(46) + 1, 13, 1, C(0xEFE6D2), C(0xB4583F), 3, lit: true);
    }

    void Lighthouse(int cx, int foot)
    {
        const int High = 68;
        for (int h = 0; h < High; h++)
        {
            double half = 6.4 - 2.6 * h / High; bool red = h is > 14 and < 27 or > 42 and < 54;
            for (int x = (int)Math.Round(cx - half); x <= (int)Math.Round(cx + half); x++)
            {
                double u = (x - cx) / half;
                Put(x, foot - h, (red ? C(0xC9473B) : White).Mix(DarkStone, Hash(x, h, 13) < .05 ? .3 : 0), .95 - .62 * Soft((u + .35) / 1.3));
            }
        }
        foreach (int h in new[] { 10, 33, 58 }) { Put(cx - 1, foot - h, C(0x3E4A58), .5, Kind.Glass); Put(cx - 1, foot - h - 1, C(0x3E4A58), .5, Kind.Glass); }
        Box(cx - 1, foot - 6, cx + 2, foot + 1, C(0x6A4A3A), .6);
        // The gallery, the room with the light, its roof.
        int top = foot - High;
        Box(cx - 6, top - 1, cx + 7, top + 1, DarkStone, .7);
        for (int x = cx - 6; x <= cx + 6; x += 2) Put(x, top - 2, DarkStone, .7);
        Box(cx - 6, top - 3, cx + 7, top - 2, DarkStone, .9);
        Box(cx - 3, top - 9, cx + 4, top - 1, C(0xF6E7A8), 1, Kind.Glass);
        for (int y = top - 9; y < top - 1; y++) { Put(cx - 4, y, C(0x40444C), .6); Put(cx + 4, y, C(0x40444C), .5); }
        for (int k = 0; k < 4; k++) Box(cx - 4 + k, top - 10 - k, cx + 5 - k, top - 9 - k, C(0xB23E34), 1 - k * .05);
        Put(cx, top - 14, C(0x40444C)); Put(cx, top - 15, C(0x40444C));
        Cap(cx - 3, cx + 4, top - 11, 3); Cap(cx - 6, cx - 3, top - 3, 1); Cap(cx + 4, cx + 7, top - 3, 1);
        _beam = (cx, top - 5);
        _group = 0; Glow(cx + .5, top - 5, 30, C(0xFFE9A8), .9);
    }
    (int X, int Y) _beam;

    // ------------------------------------------------------------------ the hill

    /// <summary>How high the ground is behind the water front.</summary>
    double Slope(int x)
    {
        double u = (x - _coast) / (double)(Columns - _coast);
        return 104 + 106 * Soft(u * 1.55) - 22 * Soft((u - .72) / .5) + 5 * Wave(x / 11.0, 90);
    }

    void Hill()
    {
        int quay = Up(92);
        _air = 96;
        for (int x = _coast - 3; x < Columns; x++)
            for (int y = Up((int)Slope(x)); y < quay; y++)
                Put(x, y, C(0x527E54).Mix(C(0x86A862), Wave(x / 3.0 + y * .31, y / 3)), .45 + .4 * Hash(x / 2, y / 2, 4));
        // Trees along the ridge, then the temple, then the houses row by row down to the water, nearer ones over those behind.
        int peak = Enumerable.Range(_coast, Columns - _coast).MaxBy(x => Slope(x) - Math.Abs(x - Columns + 52) * .25);
        for (int x = _coast + 6; x < Columns + 6; x += 5 + _dice.Next(5)) if (Math.Abs(x - peak) > 22) Tree(x, Up((int)Slope(Math.Min(x, Columns - 1))) + 3, 5 + _dice.Next(4), _dice.Next(5) == 0);
        _air = 84;
        Temple(peak - 25, Up((int)Slope(peak - 14)) + 4);
        Chedi(peak, Up((int)Slope(peak)) + 5);
        Tree(peak + 19, Up((int)Slope(Math.Min(Columns - 1, peak + 19))) + 6, 9, true);
        int[] walls = [0xEFE0C2, 0xDDA08E, 0x9CC0CC, 0xA9CDB2, 0xEBCB7C, 0xEDEAE0, 0xCD8160, 0xB9A8CC], roofs = [0xB8573D, 0x9C4B39, 0x5E6C86, 0x3E7A7A, 0x7A5442, 0xA44A3C];
        double[] terraces = [.8, .56, .33, .12];
        for (int row = 0; row < terraces.Length; row++)
        {
            _air = (byte)(78 - row * 9);
            int x = _coast + 10 + (3 - row) * 9 + _dice.Next(6);
            while (x < Columns - 2)
            {
                int w = 12 + _dice.Next(9), floors = _dice.Next(5) < 2 ? 2 : 1;
                int Foot(int at) => Up((int)(98 + (Slope(Math.Clamp(at, _coast, Columns - 1)) - 98) * terraces[row]));
                int foot = Foot(x + w / 2) + 3;
                // The wall that holds the terrace, with moss and a few loose stones.
                for (int q = x - 3; q < x + w + 4; q++) for (int y = foot; y < foot + 5; y++) if (q >= _coast + 2) Put(q, y, (Hash(q / 3, y / 2, 31) < .5 ? Stone : C(0x9A948A)).Mix(C(0x6F8A5C), Hash(q / 2, y, 6) < .16 ? .6 : 0), (y - foot) % 2 == 1 && Hash(q, y, 2) < .5 ? .42 : .66);
                Cap(x - 3, x + w + 4, foot, 1);
                if (_dice.Next(6) == 0) { Tree(x + 5, foot + 1, 5 + _dice.Next(3), _dice.Next(3) == 0); x += 12; continue; }
                House(x, foot, w, floors, C(walls[_dice.Next(walls.Length)]), C(roofs[_dice.Next(roofs.Length)]), _dice.Next(1000));
                if (_dice.Next(3) == 0) Tree(x + w + 3, foot + 1, 3 + _dice.Next(3), _dice.Next(4) == 0);
                else if (_dice.Next(2) == 0) StreetLamp(x + w + 2, foot + 1);
                x += w + 3 + _dice.Next(6);
            }
        }
        _air = 60; Steps(peak - 6, quay - 34, Up((int)Slope(peak)) + 8);
        Front(quay);
    }

    /// <summary>The stairs that wind up to the temple, with a white rail.</summary>
    void Steps(int x, int from, int to)
    {
        int y = from, dir = -1, at = x + 5, turn = 0;
        while (y > to)
        {
            Box(at - 2, y - 1, at + 3, y, y % 2 == 0 ? White : Stone, y % 2 == 0 ? .95 : .55);
            Put(dir < 0 ? at + 3 : at - 3, y - 2, White, .9);
            if (Snowy && y % 2 == 0) Box(at - 2, y - 1, at + 2, y, SnowTop, 1);
            if (++turn % 2 == 0) at += dir;
            if (turn % 26 == 0) { dir = -dir; StreetLamp(at + 4 * dir, y); }
            y--;
        }
    }

    void Tree(int x, int foot, int r, bool pink)
    {
        bool bloom = pink && Weather == TownWeather.Blossom || Weather == TownWeather.Blossom && Hash(x, foot) < .5;
        var (dark, mid, pale) = bloom ? (C(0xC46A92), C(0xEE9EBE), C(0xFFD2E0)) : pink ? (C(0x5E7C44), C(0x8AA658), C(0xB4C774)) : (C(0x34604C), C(0x528458), C(0x86AE68));
        Box(x, foot - r, x + 2, foot, DarkWood, .5);
        (double X, double Y, double R)[] puffs = [(-r * .55, -r * 1.1, r * .62), (r * .6, -r * 1.15, r * .6), (0, -r * 1.75, r * .7), (-r * .15, -r * 1.05, r * .72)];
        for (int dy = -(int)(r * 2.6); dy <= 0; dy++)
            for (int dx = -r - 2; dx <= r + 2; dx++)
            {
                double best = -9, up = 0, side = 0;
                foreach (var p in puffs)
                {
                    double ax = (dx - p.X) / p.R, ay = (dy - p.Y) / p.R, d = ax * ax + ay * ay;
                    if (d < 1 && 1 - d > best) (best, up, side) = (1 - d, -ay, -ax);
                }
                if (best < 0 || best < .16 && Hash(x + dx, foot + dy, 3) < .45) continue;
                double light = .5 * up + .35 * side + (Hash(x + dx, foot + dy, 7) - .5) * .7;
                Put(x + dx, foot + dy, Snowy && up + (Hash(x + dx, foot + dy, 8) - .5) * .5 > .34 ? light > .3 ? SnowTop : SnowLow : light > .34 ? pale : light > -.12 ? mid : dark, .75 + .25 * light);
            }
    }

    void Pine(int x, int foot, int high)
    {
        Box(x, foot - 3, x + 1, foot + 1, DarkWood, .5);
        for (int r = 0; r < high - 2; r++)
        {
            int step = Math.Max(4, high / 5); double half = (r % step) * .5 + r * .2;
            for (int q = (int)Math.Round(x - half); q <= (int)Math.Round(x + half); q++)
                Put(q, foot - high + r, r % step >= step - 1 && Hash(q, r) < .5 ? C(0x24483E) : C(0x2F5C4C).Mix(C(0x4E8060), Hash(q, r, 2)), q < x ? .85 : .5);
            if (Snowy && r % step <= 1) for (int q = (int)Math.Round(x - half - .4); q <= x + half * .5; q++) Put(q, foot - high + r, SnowTop, 1);
        }
    }

    void StreetLamp(int x, int foot)
    {
        for (int h = 0; h < 9; h++) Put(x, foot - h, C(0x3C4048), .6);
        Put(x - 1, foot - 9, C(0x3C4048), .7); Put(x + 1, foot - 9, C(0x3C4048), .7);
        Lamp(x, foot - 9, C(0xFFD88C), 13, .85);
        Cap(x - 1, x + 2, foot - 9, 1);
    }

    void Chedi(int cx, int foot)
    {
        // Three white steps, the bell, its rings, the long point.
        (int Half, int High, Rgb C)[] parts = [(17, 3, White), (14, 3, White), (12, 2, C(0xD9D2C0)), (11, 3, White)];
        int y = foot;
        foreach (var (half, high, c) in parts) { Box(cx - half, y - high, cx + half + 1, y, c, .85); for (int x = cx + half / 3; x <= cx + half; x++) for (int k = 0; k < high; k++) Put(x, y - 1 - k, c, .55); Box(cx - half, y - high, cx + half + 1, y - high + 1, White, 1); Cap(cx - half, cx + half + 1, y - high, 2); y -= high; }
        for (int h = 0; h < 20; h++)
        {
            double t = h / 20.0, half = 9.6 * Math.Pow(1 - t, .55) * (1 + .18 * Math.Max(0, .18 - t) / .18);
            for (int x = (int)Math.Round(cx - half); x <= (int)Math.Round(cx + half); x++)
            {
                double u = (x - cx) / Math.Max(1, half);
                Put(x, y - 1 - h, (h is 3 or 4 ? C(0xC08A2E) : Gold).Mix(C(0xFFF0B8), u is > -.55 and < -.25 ? .7 : 0), 1 - .6 * Soft((u + .2) / 1.2));
            }
        }
        y -= 20;
        Box(cx - 3, y - 2, cx + 4, y, C(0xC89438), .9); Box(cx - 2, y - 3, cx + 3, y - 2, Gold, 1); y -= 3;
        for (int h = 0; h < 19; h++) { int half = h < 5 ? 2 : h < 11 ? 1 : 0; for (int x = cx - half; x <= cx + half; x++) Put(x, y - 1 - h, h % 2 == 0 ? Gold : C(0xB98430), x < cx ? 1 : .7); }
        Put(cx, y - 20, C(0xFFF6D0), 1); Put(cx - 1, y - 20, Gold, 1); Put(cx + 1, y - 20, Gold, 1); Put(cx, y - 21, Gold, 1);
        if (Snowy) { for (int x = cx - 3; x <= cx + 3; x++) if (x != cx + 3) Put(x, foot - 34, SnowTop, 1); for (int x = cx - 6; x < cx; x++) if (Hash(x, 1, 4) < .7) Put(x, foot - 11 - 12 - (x - cx + 6) / 2, SnowTop, 1); }
        // Lit from below at night.
        _group = 0; Glow(cx - 15, foot - 8, 34, C(0xFFC870), .62); Glow(cx + 13, foot - 12, 26, C(0xFFB85A), .4); Glow(cx - 3, foot - 36, 24, C(0xFFDC92), .5);
    }

    /// <summary>The hall beside it, with its roof in tiers and the points at their ends.</summary>
    void Temple(int x, int foot)
    {
        Box(x + 3, foot - 11, x + 23, foot, White, .8);
        for (int q = x + 4; q < x + 22; q += 4) { Box(q, foot - 9, q + 2, foot, C(0x8C2F2A), .7); Put(q, foot - 9, Gold, 1); }
        Box(x + 11, foot - 9, x + 15, foot, C(0x7A2A26), .6); Box(x + 12, foot - 8, x + 14, foot, C(0xFFC870), 1, Kind.Glass);
        for (int tier = 0; tier < 3; tier++)
        {
            int y = foot - 11 - tier * 4, left = x + tier * 4, right = x + 26 - tier * 4;
            for (int k = 0; k < 5; k++) for (int q = left + k; q < right - k; q++) Put(q, y - k, k == 0 ? Gold : (q + k) % 5 < 1 ? C(0x3F7A52) : k == 1 ? C(0x3F7A52) : C(0xB4452F), 1 - .1 * k);
            Put(left - 1, y - 1, Gold, 1); Put(left - 1, y - 2, Gold, 1); Put(right, y - 1, Gold, 1); Put(right, y - 2, Gold, 1);
            if (Snowy) for (int k = 2; k < 5; k++) for (int q = left + k; q < right - k; q++) if (k > 2 || Hash(q, y) < .6) Put(q, y - k, k == 2 ? SnowLow : SnowTop, 1);
        }
        Glow(x + 13, foot - 2, 17, C(0xFFC870), .8);
    }

    // ------------------------------------------------------------------ houses

    static readonly Rgb Pane = C(0x5A7488), Frame = C(0xEDE6D6);

    void Window(int x, int y, int w, int h, Rgb? shutters = null, Rgb? flowers = null, bool dark = false)
    {
        Box(x - 1, y - 1, x + w + 1, y + h + 1, Frame, .9);
        if (!dark) { _group = ++_panes; Glow(x + w / 2.0, y + h / 2.0, 6, C(0xFFC878), .3); }
        Box(x, y, x + w, y + h, Pane, .5, dark ? Kind.Solid : Kind.Glass);
        _group = 0;
        if (w > 2) for (int k = 0; k < h; k++) Put(x + w / 2, y + k, Frame, .7);
        if (shutters is { } s) for (int k = 0; k < h; k++) { Put(x - 2, y + k, s, k % 2 == 0 ? .9 : .6); Put(x + w + 1, y + k, s, k % 2 == 0 ? .8 : .5); }
        if (flowers is { } f) for (int k = -1; k <= w; k++) { Put(x + k, y + h, C(0x4F7E4E), .8); if (Hash(x + k, y, 21) < .6) Put(x + k, y + h - 1, f, 1); }
        else Cap(x - 1, x + w + 1, y + h + 1, 1);
    }

    /// <summary>One house of the slope: plaster or planks, a roof of tiles, windows, and what people put on and around it.</summary>
    void House(int x, int foot, int w, int floors, Rgb wall, Rgb roof, int k, bool lit = false)
    {
        var dice = new Random(k * 31 + 5);
        bool planks = dice.Next(3) == 0, gable = w < 17 && dice.Next(2) == 0;
        if (planks) wall = Wood.Mix(wall, .25);
        int high = floors * 10 + 1, top = foot - high;
        for (int y = top; y < foot; y++)
            for (int q = x; q < x + w; q++)
            {
                double stain = Hash(q, y / 2, k) < .06 ? .22 : y > foot - 3 ? .14 : 0;
                Put(q, y, wall.Mix(C(0x6E665E), stain), (planks && (y - top) % 3 == 2 ? .5 : .82) - (q > x + w - 3 ? .28 : 0) - (y < top + 2 ? .34 : 0));
            }
        // Windows and the door.
        Rgb[] paints = [C(0x3F7F84), C(0x4D74A8), C(0xA8483C), C(0x5C8A56), C(0xC98A34)]; var paint = paints[dice.Next(paints.Length)];
        int door = x + 2 + dice.Next(Math.Max(1, w - 8));
        for (int f = 0; f < floors; f++)
            for (int q = x + 3; q + 3 < x + w - 1; q += 6)
            {
                if (f == 0 && q + 3 > door - 2 && q < door + 6) continue;
                Window(q, foot - f * 10 - 8, 3, 4, dice.Next(3) == 0 ? paint : null, dice.Next(4) == 0 ? C(dice.Next(2) == 0 ? 0xE2566A : 0xF0A8C0) : null);
            }
        Box(door, foot - 7, door + 4, foot, paint.Mix(DarkWood, .3), .7); Put(door + 3, foot - 4, Gold, 1); Box(door - 1, foot - 8, door + 5, foot - 7, Frame, .9);
        if (dice.Next(3) == 0) { Lamp(door + 5, foot - 7, C(0xFFCF80), 9, .7); }
        // The roof, two shades of tile a row, over the walls on both sides.
        if (gable)
        {
            int half = w / 2 + 2, cx = x + w / 2, rise = half * 3 / 4 + 1;
            for (int r = 0; r <= rise; r++)
            {
                int reach = (int)Math.Round(half * r / (double)rise);
                for (int q = cx - reach; q <= cx + reach; q++) if (r > 1 && q > cx - reach + 1 && q < cx + reach - 1) Put(q, top - rise + r, wall, .7);
                foreach (int side in new[] { -1, 1 }) for (int e = 0; e < 2; e++) { Put(cx + side * (reach - e), top - rise + r, roof, side < 0 ? 1 : .6); if (Snowy) Put(cx + side * (reach - e), top - rise + r - 1 - (e == 0 ? 0 : 1), SnowTop, side < 0 ? 1 : .8); }
            }
            if (w > 12) { _group = ++_panes; Put(cx, top - rise / 2, Pane, .5, Kind.Glass); Put(cx, top - rise / 2 + 1, Pane, .5, Kind.Glass); _group = 0; }
        }
        else
        {
            int rise = 6 + dice.Next(3), lean = 2 + dice.Next(3);
            for (int r = 0; r < rise; r++)
            {
                int a = x - 2 + (rise - 1 - r) * lean / rise, b = x + w + 2 - (rise - 1 - r) * lean / rise;
                for (int q = a; q < b; q++)
                {
                    bool snow = Snowy && (r < rise - 2 || r == rise - 2 && Hash(q, top, 6) < .55);
                    Put(q, top - rise + r, snow ? r == 0 || Hash(q / 2, r, k) > .16 ? SnowTop : SnowLow : r % 2 == 1 ? roof.Mix(DarkWood, .28) : roof, snow ? 1 : (q + r / 2 * 2) % 4 == 0 ? .74 : .98);
                }
            }
            for (int q = x - 1; q < x + w + 1; q++) Put(q, top, C(0x4A3A34), .3);
            Cap(x - 2 + lean, x + w + 2 - lean, top - rise, 1);
        }
        int over = top - (gable ? 4 : 7);
        switch (dice.Next(6))
        {
            case 0 or 1:
                int cq = x + w - 5; Box(cq, over - 5, cq + 3, over + 2, C(0x9A5A48), .7); Box(cq - 1, over - 6, cq + 4, over - 5, C(0xB8745C), .9); Cap(cq - 1, cq + 4, over - 6, 2);
                _chimneys.Add((cq + 1, over - 8)); break;
            case 2:                                             // an aerial
                for (int h = 0; h < 8; h++) Put(x + 4, over - h, C(0x54585E), .6);
                for (int q = 1; q < 8; q++) Put(x + q, over - 7, C(0x54585E), .7); for (int q = 2; q < 7; q++) Put(x + q, over - 5, C(0x54585E), .7);
                break;
            case 3:                                             // the water tank
                Box(x + 2, over - 4, x + 7, over + 1, C(0xC8D2D6), .8); Box(x + 5, over - 4, x + 7, over + 1, C(0xC8D2D6), .5); Cap(x + 2, x + 7, over - 4, 2); break;
            case 4 when floors > 1:                             // washing on the balcony
                int ly = foot - 10; Box(x - 1, ly, x + w + 1, ly + 1, DarkWood, .7);
                for (int q = x; q < x + w; q += 2) Put(q, ly - 1, DarkWood, .7);
                Rgb[] wash = [C(0xE8E4DA), C(0xD8605A), C(0x6C9CC8), C(0xF0C660)];
                for (int q = x + 1; q + 2 < x + w; q += 4) Box(q, ly + 1, q + 3, ly + 4 + dice.Next(2), wash[dice.Next(4)], .9);
                break;
        }
        if (dice.Next(3) == 0) for (int n = 0; n < 26; n++) { int q = x + (int)(Hash(n, k, 1) * 4), y = foot - 1 - (int)(Hash(n, k, 2) * Math.Min(high - 2, 15)); Put(q, y, C(0x4C7C4A).Mix(C(0x86AC5E), Hash(n, k, 3)), .8); }
    }

    /// <summary>One of the old shophouses at the water: an arcade below, tall shutters above, white stucco, the tiles behind it.</summary>
    void Shophouse(int x, int foot, int w, Rgb wall, int k)
    {
        var dice = new Random(k * 77 + 3);
        int top = foot - 29;
        for (int y = top; y < foot; y++) for (int q = x; q < x + w; q++) Put(q, y, wall.Mix(C(0x7A7068), Hash(q, y / 3, k) < .07 ? .2 : 0), q > x + w - 2 ? .56 : .84);
        // The tiles, seen over the front.
        for (int r = 0; r < 5; r++) for (int q = x + 1; q < x + w - 1; q++) Put(q, top - 1 - r, Snowy && r > 0 ? SnowTop : r % 2 == 0 ? C(0xB45A40) : C(0x8E4636), q % 3 == 0 ? .7 : .95);
        // Cornices, and a curved gable on some.
        Box(x, top, x + w, top + 2, White, 1); Box(x, top + 2, x + w, top + 3, White, .45);
        Box(x, foot - 14, x + w, foot - 12, White, .95); Box(x, foot - 12, x + w, foot - 11, White, .4);
        for (int q = x; q < x + w; q += 2) Put(q, top - 1, White, .8);
        if (dice.Next(2) == 0) { int c = x + w / 2; Box(c - 5, top - 2, c + 6, top, wall, .9); Box(c - 3, top - 4, c + 4, top - 2, wall, .9); Box(c - 5, top - 3, c - 3, top - 2, White, 1); Box(c + 4, top - 3, c + 6, top - 2, White, 1); Box(c - 3, top - 5, c + 4, top - 4, White, 1); Put(c, top - 2, White, 1); Cap(c - 3, c + 4, top - 5, 2); }
        else Cap(x, x + w, top - 1, 2);
        // Pillars between the houses.
        for (int y = top; y < foot; y++) { Put(x, y, White, .95); Put(x + w - 1, y, White, .6); }
        Rgb[] paints = [C(0x2F7F86), C(0x3F6CA6), C(0x8E3E3A), C(0x5B8B57), C(0xE8E2D2)]; var paint = paints[dice.Next(paints.Length)];
        int n = w >= 18 ? 3 : 2, gap = (w - 2 - n * 4) / (n + 1);
        for (int i = 0; i < n; i++)
        {
            int q = x + 1 + gap + i * (4 + gap); bool open = dice.Next(3) > 0;
            _group = ++_panes;
            Box(q - 1, top + 5, q + 5, top + 14, White, .9); Put(q - 1, top + 5, wall, .8); Put(q + 4, top + 5, wall, .8);
            for (int y = top + 6; y < top + 14; y++) for (int e = 0; e < 4; e++) if (open && e is 1 or 2) Put(q + e, y, Pane, .5, Kind.Glass); else Put(q + e, y, paint, y % 2 == 0 ? .92 : .6);
            _group = 0;
            if (dice.Next(3) == 0) { Box(q - 1, top + 13, q + 5, top + 14, C(0x4F7E4E), .8); Put(q, top + 12, C(0xE2566A), 1); Put(q + 2, top + 12, C(0xF6C0CC), 1); Put(q + 4, top + 12, C(0xE2566A), 1); }
        }
        // Below: the arcade with a shop inside, or its folding doors.
        bool shop = dice.Next(4) > 0;
        _group = (short)-(1 + k % 50);
        for (int y = foot - 11; y < foot; y++)
            for (int q = x + 2; q < x + w - 2; q++)
            {
                double u = (q - (x + w / 2.0 - .5)) / (w / 2.0 - 2);
                if (y < foot - 11 + 3.2 * u * u * u * u * 1.2) continue;
                Put(q, y, shop ? C(0xFFC46E) : C(0x6A4A38), .6, shop ? Kind.Glass : Kind.Solid);
            }
        if (shop)
        {
            // What it sells stands before the light.
            for (int q = x + 3; q < x + w - 3; q++) { if (Hash(q, k, 3) < .7) Put(q, foot - 1 - (Hash(q, k, 4) < .5 ? 1 : 0), DarkWood, .4); Put(q, foot - 1, DarkWood, .5); if (Hash(q, k, 5) < .4) Put(q, foot - 3, C(dice.Next(2) == 0 ? 0xD8604A : 0x5E9A5A), .8); }
            int who = x + 4 + dice.Next(w - 9); Box(who, foot - 6, who + 2, foot - 2, C(0x3A3038), .3); Put(who, foot - 7, C(0x3A3038), .3); Put(who + 1, foot - 7, C(0x3A3038), .3);
            Rgb a = C(dice.Next(2) == 0 ? 0xD6534A : 0x3E8E86);
            for (int r = 0; r < 3; r++) for (int q = x + 1 - r / 2; q < x + w - 1 + r / 2; q++) Put(q, foot - 13 + r, (q - x + 40) / 2 % 2 == 0 ? a : White, 1 - r * .12);
            Cap(x + 1, x + w - 1, foot - 13, 2);
            Glow(x + w / 2.0, foot - 2, 15, C(0xFFBE66), .75);
            _group = 0;
        }
        else { _group = 0; for (int q = x + 3; q < x + w - 3; q += 2) for (int y = foot - 8; y < foot; y++) Put(q, y, C(0x8A6248), .7); }
    }

    /// <summary>The front at the water: the shophouses, palms, lamps with a string of bulbs, and the quay.</summary>
    void Front(int quay)
    {
        _air = 44;
        int[] walls = [0xF0C978, 0x8FC0C4, 0xE7A595, 0xF1E6CC, 0xA7C79A, 0xC9A6C4, 0xE58F6A, 0x9DB7DA];
        int x = _coast + 9, n = 0;
        while (x < Columns)
        {
            int w = 15 + _dice.Next(5);
            if (n % 4 == 3) { Palm(x + 5, quay - 5, 25 + _dice.Next(6), _dice.Next(2) == 0 ? 1 : -1); Bench(x + 1, quay - 5); x += 12; n++; continue; }
            Shophouse(x, quay - 5, w, C(walls[(n * 3 + _seed) % walls.Length]), n + _seed); x += w; n++;
        }
        Palm(_coast + 3, quay - 5, 30, -1);
        // The wall of the quay, wet at its foot, with steps down to the boats and tyres for them to lie against.
        for (int q = _coast - 5; q < Columns; q++)
            for (int y = quay - 5; y < quay; y++) Put(q, y, y == quay - 5 ? C(0xD4CCBC) : (Hash((q + (y - quay) / 2 % 2 * 3) / 6, (y - quay) / 2, 41) < .5 ? Stone : C(0xA29A90)).Mix(C(0x4E6658), y == quay - 1 ? .6 : 0), y == quay - 5 ? 1 : .55);
        for (int q = _coast + 14; q < Columns; q += 23) { Box(q, quay - 4, q + 3, quay - 1, C(0x2E2E34), .6); Put(q + 1, quay - 3, C(0x7A7670), .6); }
        Cap(_coast - 5, Columns, quay - 5, 2);
        // The lamps, with bulbs on the wire between them.
        int last = -1;
        for (int q = _coast; q < Columns + 40; q += 37)
        {
            for (int h = 0; h < 17; h++) Put(q, quay - 6 - h, C(0x343A44), .7);
            Box(q - 1, quay - 24, q + 2, quay - 22, C(0x343A44), .8); Lamp(q, quay - 22, C(0xFFDD9A), 20, 1); Put(q - 1, quay - 22, C(0xFFDD9A), 1, Kind.Lamp); Put(q + 1, quay - 22, C(0xFFDD9A), 1, Kind.Lamp);
            Cap(q - 1, q + 2, quay - 24, 2);
            if (last >= 0) for (int e = last + 1; e < q; e++) { double u = (e - last) / (double)(q - last); int y = quay - 22 + (int)Math.Round(6 * 4 * u * (1 - u)); if ((e - last) % 4 == 2) { _bulbs.Add((e, y + 1)); Put(e, y + 1, C(0xFFE2A0), 1, Kind.Lamp); } else Put(e, y, C(0x3A3E48), .4); }
            last = q;
        }
    }

    void Bench(int x, int foot) { Box(x, foot - 3, x + 8, foot - 2, Wood, 1); Box(x, foot - 6, x + 8, foot - 4, Wood, .8); Put(x + 1, foot - 1, DarkStone); Put(x + 6, foot - 1, DarkStone); Put(x + 1, foot - 2, DarkStone); Put(x + 6, foot - 2, DarkStone); Cap(x, x + 8, foot - 6, 1); }

    void Palm(int x, int foot, int high, int lean)
    {
        double Bend(double t) => x + lean * 6 * t * t;
        for (int h = 0; h < high; h++) { int q = (int)Math.Round(Bend(h / (double)high)); Put(q, foot - h, C(0x9A7A58), h % 3 == 0 ? .5 : .85); Put(q + 1, foot - h, C(0x7A5E46), h % 3 == 0 ? .35 : .55); }
        int cx = (int)Math.Round(Bend(1)), cy = foot - high;
        foreach (var (dx, dy, drop) in new[] { (-1.0, -.3, 1.0), (1, -.3, 1), (-.8, -.9, .8), (.8, -.95, .8), (-1, .25, .9), (1, .3, .9), (.1, -1.2, .5) })
            for (int s = 0; s < 11; s++)
            {
                double t = s / 10.0; int q = (int)Math.Round(cx + dx * 11 * t), y = (int)Math.Round(cy + dy * 7 * t + drop * 8 * t * t);
                Put(q, y, C(0x3F7A50).Mix(C(0x86AC5C), 1 - t), .95);
                if (s > 2) { Put(q, y + 1, C(0x2F6044), .7); if (s % 2 == 0) Put(q, y + 2, C(0x2F6044), .6); }
                if (Snowy && s is > 0 and < 9 && dy <= .3) Put(q, y - 1, SnowTop, 1);
            }
        Put(cx, cy + 1, C(0x6A4A30), .7); Put(cx + 1, cy + 2, C(0x7A5636), .7); Put(cx - 1, cy + 2, C(0x7A5636), .7);
    }

    // ------------------------------------------------------------------ the pier, near and as big as the cats

    void Pier()
    {
        // The boards, seen from above, and the beams under them.
        for (int y = Up(9); y < Ground; y++)
            for (int x = 0; x < Columns; x++)
            {
                double depth = (y - Up(9)) / 9.0, gap = (x - Columns / 2.0) / (1 + depth * .55) / 11;
                int board = (int)Math.Floor(gap); double at = gap - board;
                var c = C(0x9A7352).Mix(C(0x7A583F), Hash(board, 3)).Mix(C(0xB99470), Hash(x / 5, y, board) < .16 ? .4 : 0);
                Put(x, y, at < .09 ? C(0x3C2A22) : c, at < .09 ? .3 : .55 + .45 * depth);
            }
        for (int x = 0; x < Columns; x++)
            for (int y = Ground; y < Rows; y++)
            {
                int d = y - Ground; bool post = (x + 14) % 58 < 11;
                var c = d < 9 ? C(0x7C5A42).Mix(C(0x5E4333), Hash(x / 9, d / 3, 5)) : post ? C(0x5E4334) : C(0x1C2C3C);
                Put(x, y, c, d == 0 ? .95 : d < 9 ? .62 - .03 * d + (Hash(x / 6, d, 9) < .2 ? .1 : 0) : post ? .4 - .008 * d : .2);
            }
        for (int x = 6; x < Columns; x += 29) { Put(x, Ground + 3, C(0x2A2422), .4); Put(x + 1, Ground + 3, C(0xA8A29A), .8); }
        Cap(0, Columns, Up(9), 1);
        // A bollard with the rope round it, on the left.
        int bx = 15, by = Ground - 1;
        for (int h = 0; h < 21; h++)
        {
            double half = h > 16 ? 6.4 : 4.6;
            for (int x = (int)(bx - half); x <= bx + half; x++) Put(x, by - h, C(0x46505C).Mix(C(0x8A4A34), Hash(x, h, 17) < .1 ? .6 : 0), 1 - .75 * Soft((x - bx + half * .5) / (half * 1.6)));
        }
        for (int k = 0; k < 4; k++) for (int x = bx - 6; x <= bx + 6; x++) Put(x, by - 5 - k * 2 + (x > bx ? 1 : 0), C(0xD9C08E).Mix(C(0xA88A5C), (x + k) % 3 == 0 ? .7 : 0), x < bx ? .95 : .6);
        for (int s = 0; s < 34; s++) { double t = s / 33.0; int x = bx - 6 - (int)(t * 16), y = by - 6 + (int)(6 * Math.Sin(t * Math.PI * .9)); Put(x, y, C(0xD9C08E), .9); Put(x, y + 1, C(0xA88A5C), .6); }
        Cap(bx - 6, bx + 7, by - 20, 4);
        // Crates with the catch, and a storm lamp on them, on the right.
        int cx2 = Columns - 50;
        for (int i = 0; i < 5; i++) Fish(cx2 + 1 + i * 5, by - 14 - (i % 3 == 1 ? 2 : 0), i % 2 == 0);
        Crate(cx2, by, 28, 13);
        Crate(cx2 + 27, by, 19, 22);
        Storm(cx2 + 36, by - 22);
        // A net with its floats, hung over the crate.
        for (int s = 0; s < 21; s++) for (int d = 0; d < 9 - Math.Abs(s - 10) / 2; d++) if ((s + d) % 3 == 0 || (s - d + 30) % 3 == 0) Put(cx2 + 3 + s, by - 11 + d, C(0x3F8E7A), .75);
        for (int s = 0; s < 21; s += 5) Box(cx2 + 2 + s, by - 13, cx2 + 5 + s, by - 11, s % 10 == 0 ? C(0xE2673C) : C(0xF2C95A), .95);
        // A bucket with a tail looking out.
        int ux = cx2 - 15;
        for (int h = 0; h < 11; h++) for (int x = ux - 1 - h / 5; x <= ux + 8 + h / 5; x++) Put(x, by - h, C(0x4F86A8), (h == 10 ? 1 : .9) - .55 * Soft((x - ux) / 9.0));
        foreach (var (x, y) in new[] { (3, 11), (3, 12), (4, 12), (4, 13), (5, 14), (3, 14), (2, 15), (6, 15), (2, 16), (6, 16), (1, 17), (7, 17) }) { Put(ux + x, by - y, C(0x9FB4C4), .95); Put(ux + x + 1, by - y, C(0x7C93A8), .8); }
    }

    void Crate(int x, int foot, int w, int h)
    {
        for (int y = foot - h + 1; y <= foot; y++)
            for (int q = x; q < x + w; q++)
            {
                int r = (foot - y) % 5; bool post = q < x + 3 || q >= x + w - 3;
                Put(q, y, r == 4 && !post ? C(0x3A2A20) : (post ? C(0xA87E58) : C(0xC0966A)).Mix(C(0x8A6446), Hash(q / 4, y, x) < .2 ? .5 : 0), r == 4 && !post ? .3 : post ? .95 : .8);
            }
        foreach (int q in new[] { x + 1, x + w - 2 }) for (int y = foot - h + 3; y < foot; y += 5) Put(q, y, C(0x4A4A50), .5);
        Cap(x, x + 5, foot - h + 1, 2); Cap(x + w - 4, x + w, foot - h + 1, 2);
    }

    void Fish(int x, int y, bool left)
    {
        string[] art = [".##....", "####..#", "#o#####", "####..#", ".##...."];
        for (int r = 0; r < 5; r++) for (int q = 0; q < 7; q++) if (art[r][left ? q : 6 - q] is var c and not '.') Put(x + q, y + r - 3, c == 'o' ? C(0x20242C) : r < 2 ? C(0x7F9EB4) : C(0xD4DEE4), 1 - r * .1);
    }

    void Storm(int x, int foot)
    {
        Box(x - 3, foot - 1, x + 4, foot + 1, C(0x3E444E), .8); Box(x - 2, foot - 3, x + 3, foot - 1, C(0x59616E), .9);
        Box(x - 2, foot - 9, x + 3, foot - 3, C(0xFFD27E), 1, Kind.Glass); Glow(x + .5, foot - 5, 26, C(0xFFD890), .8); Lamp(x, foot - 5, C(0xFFE2A4), 58, .8); Put(x, foot - 6, C(0xFFF2C0), 1, Kind.Lamp); Put(x, foot - 4, C(0xFFB850), 1, Kind.Lamp);
        for (int y = foot - 9; y < foot - 3; y++) { Put(x - 3, y, C(0x3E444E), .7); Put(x + 3, y, C(0x3E444E), .7); }
        Box(x - 2, foot - 11, x + 3, foot - 9, C(0x59616E), .9); Box(x - 1, foot - 12, x + 2, foot - 11, C(0x3E444E), .9);
        foreach (var (dx, dy) in new[] { (-3, 12), (-3, 13), (-2, 14), (-1, 15), (0, 15), (1, 15), (2, 14), (3, 13), (3, 12) }) Put(x + dx, foot - dy, C(0x3E444E), .8);
        Cap(x - 2, x + 3, foot - 11, 1);
    }
}
