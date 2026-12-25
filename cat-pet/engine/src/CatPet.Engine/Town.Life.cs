namespace CatPet.Engine;

// What lights the town and what moves in it: the sky, the sea with everything mirrored in it, boats, smoke, people, rain and blossoms.
public sealed partial class Town
{
    sealed class Boat(Layer look, double x, int h, double speed, double phase) { public Layer Look = look; public double X = x, Speed = speed, Phase = phase; public int H = h; }
    readonly List<Boat> _boats = [];
    int[] _shore => field ??= new int[Columns];
    uint[] _sky => field ??= new uint[Columns * (Ground - Horizon + 2)];
    byte[] _cloud = [];
    int _cloudWide;
    long _tick = long.MinValue;

    /// <summary>The age of the moon: 0 new, .5 full. <see cref="MoonAt"/> tells it for a day.</summary>
    public double Moon { get; set; } = .5;
    /// <summary>How old the real moon is on a day, 0..1.</summary>
    public static double MoonAt(DateTime utc) { double d = (utc - new DateTime(2000, 1, 6, 18, 14, 0)).TotalDays / 29.530588; return d - Math.Floor(d); }

    double Mild => Weather switch { TownWeather.Rain => 1.0, TownWeather.Snow => .9, _ => .74 };
    static uint Pack(double r, double g, double b) => 0xFF000000u | (uint)Math.Clamp((int)r, 0, 255) << 16 | (uint)Math.Clamp((int)g, 0, 255) << 8 | (uint)Math.Clamp((int)b, 0, 255);
    static Rgb Open(uint p) => new(p >> 16 & 255, p >> 8 & 255, p & 255);

    /// <summary>Whether a group of lights is on. The windows go out one after the other in the evening, and a few come on early.</summary>
    bool On(short group)
    {
        if (_day.Lamps < .3) return false;
        if (group == 0) return true;
        double h = Hour % 24, me = Hash(group, 11), late = Hash(group, 12);
        if (group < 0) return h > 5.6 + me && h < 21.5 + 1.8 * late;
        double from = 17.3 + me * 2.2, to = 21.4 + late * 5.4;          // to = 24 and more: after midnight
        return me < .86 && (h > from && h < to || h < to - 24 || h > 4.9 + me * 1.3 && h < 9);
    }

    // ------------------------------------------------------------------ light

    /// <summary>The light on what stands before the town (cats, snow on the icons), as a colour to multiply by: white by day, blue and dimmer by night.</summary>
    public Rgb Shade
    {
        get
        {
            var (a, key) = (_day.Round, _day.Key);
            static double On(double light) => 255 * Math.Clamp(1 - .36 * (1 - light / 98), 0, 1);
            return new(On(a.R + key.R * .8), On(a.G + key.G * .8), On(a.B + key.B * .8));
        }
    }

    void Shine(Layer l)
    {
        int n = l.Wide * l.High;
        var add = new float[n * 3];
        foreach (var s in l.Lights)
        {
            if (!On(s.Group)) continue;
            double much = s.Power * _day.Lamps;
            for (int y = Math.Max(0, (int)(s.Y - s.R)); y <= Math.Min(l.High - 1, (int)(s.Y + s.R)); y++)
                for (int x = Math.Max(0, (int)(s.X - s.R)); x <= Math.Min(l.Wide - 1, (int)(s.X + s.R)); x++)
                {
                    double d = Math.Sqrt((x + .5 - s.X) * (x + .5 - s.X) + (y + .5 - s.Y) * (y + .5 - s.Y)) / s.R;
                    if (d >= 1) continue;
                    // In steps with a mesh between them, not as a smooth blur.
                    double k = Math.Round(Math.Pow(1 - d, 1.7) * 7 + Mesh(x, y) * .9) / 7;
                    if (k <= 0) continue;
                    int i = (y * l.Wide + x) * 3; k *= much / 255;
                    add[i] += (float)(s.C.R * k); add[i + 1] += (float)(s.C.G * k); add[i + 2] += (float)(s.C.B * k);
                }
        }
        var (a, key, air) = (_day.Round, _day.Key, _day.Air); double mild = Mild / 255;
        for (int i = 0; i < n; i++)
        {
            var kind = l.Kinds[i];
            if (kind is Kind.Sky or Kind.Sea) { l.Lit[i] = 0; continue; }
            var c = l.Own[i]; double face = l.Face[i], r, g, b, far = l.Far[i] * mild;
            bool lit = kind != Kind.Solid && On(l.Group[i]);
            if (lit)
            {
                int id = l.Group[i];
                var glow = kind == Kind.Lamp ? c : id <= 0 ? c.Mix(C(0xFFB65C), id < 0 ? .35 : .1) : Hash(id, 5) switch { < .5 => C(0xFFCF7C), < .75 => C(0xFFB764), < .92 => C(0xFFE6B4), _ => C(0xA8CCFF) };
                double k = kind == Kind.Lamp ? 1 : .86 + .14 * Hash(i % l.Wide, i / l.Wide, 2);
                (r, g, b) = (glow.R * k, glow.G * k, glow.B * k); far *= .35;
            }
            else
            {
                // By day a pane shows the sky.
                if (kind == Kind.Glass) c = C(0x3E5264).Mix(_day.Mid, .35 + .3 * Hash(i % l.Wide + i / l.Wide, 3));
                if (kind == Kind.Lamp) c = C(0xD8D2C0);
                r = c.R * (a.R / 100 + key.R / 100 * face + add[i * 3]); g = c.G * (a.G / 100 + key.G / 100 * face + add[i * 3 + 1]); b = c.B * (a.B / 100 + key.B / 100 * face + add[i * 3 + 2]);
            }
            l.Lit[i] = Pack(r + (air.R - r) * far, g + (air.G - g) * far, b + (air.B - b) * far);
        }
    }

    // ------------------------------------------------------------------ the sky

    /// <summary>Where the moon stands (in blocks), if it is not to be where the sky is open: icons may be in front of it there. Counts from the next <see cref="Set"/> on.</summary>
    public (double X, double Y)? MoonSpot;
    (double X, double Y, double R) _moonAt, _sunAt;
    readonly List<(int X, int Y, double Bright, double Phase)> _stars = [];

    void Heaven()
    {
        int end = Up(Horizon) + 1;
        double Bands(int x, int y) => Math.Clamp(Math.Round((y / (double)end + Mesh(x, y) * .032) * 26) / 26, 0, 1);
        double open = (72 + _coast) / 2.0, day = 1 - _day.Stars;
        // The sun comes up and goes down over the open sea.
        double high = Hour < 12 ? (Hour - 6.1) / 2.2 : (18.35 - Hour) / 2.2;
        _sunAt = (open, Up(Horizon) - 6 - high * 90, 11); _moonAt = MoonSpot is var (sx, sy) ? (sx, sy, 9.5) : (open + 2, Up((int)(Horizon + (Ground - Horizon) * .47)), 9.5);
        for (int y = 0; y < end; y++)
            for (int x = 0; x < Columns; x++)
            {
                double t = Bands(x, y);
                var c = t < .58 ? _day.Top.Mix(_day.Mid, t / .58) : _day.Mid.Mix(_day.Low, (t - .58) / .42);
                if (Weather is TownWeather.Clear or TownWeather.Blossom or TownWeather.Snow)
                {
                    if (high is > -.35 and < 1.6)                 // the glow round the sun
                    {
                        double d = Math.Sqrt((x - _sunAt.X) * (x - _sunAt.X) + (y - _sunAt.Y) * (y - _sunAt.Y) * 1.7) / 105, k = Math.Round(Math.Max(0, 1 - d) * 8 + Mesh(x, y) * .8) / 8 * .42;
                        if (k > 0) c = c.Mix(C(0xFFE2A8), k);
                    }
                    if (_day.Stars > .3)
                    {
                        double d = Math.Sqrt((x - _moonAt.X) * (x - _moonAt.X) + (y - _moonAt.Y) * (y - _moonAt.Y)), full = 1 - Math.Abs(Moon - .5) * 2;
                        double k = Math.Round(Math.Max(0, 1 - d / 46) * 6 + Mesh(x, y) * .8) / 6 * .3 * full * _day.Stars;
                        if (k > 0) c = c.Mix(C(0xBFD0F0), k);
                    }
                }
                _sky[y * Columns + x] = Pack(c.R, c.G, c.B);
            }
        Disc();
        _stars.Clear();
        if (_day.Stars > .1)
            for (int n = 0; n < Columns * end / 150; n++)
            {
                int x = (int)(Hash(n, 1, 50) * Columns), y = (int)(Hash(n, 2, 50) * (end - 26));
                // More of them along a band across the sky.
                double band = Math.Abs(y - (end * .62 - x * .55 * end / Columns)) / 46;
                if (Hash(n, 3, 50) > .28 + .72 * Math.Exp(-band * band)) continue;
                if (Math.Sqrt((x - _moonAt.X) * (x - _moonAt.X) + (y - _moonAt.Y) * (y - _moonAt.Y)) < 16) continue;
                double bright = Hash(n, 4, 50); bright = bright > .93 ? 1 : bright > .6 ? .55 : .26;
                _stars.Add((x, y, bright * _day.Stars * (1 - .5 * y / end), Hash(n, 5, 50) * 6.28));
            }
        Clouds(end);
    }

    void Disc()
    {
        void Over(int x, int y, Rgb c, double k) { if ((uint)x >= (uint)Columns || y < 0 || y > Up(Horizon)) return; int i = y * Columns + x; var o = Open(_sky[i]).Mix(c, k); _sky[i] = Pack(o.R, o.G, o.B); }
        if (Weather == TownWeather.Rain) return;
        var (sx, sy, sr) = _sunAt;
        for (int y = (int)(sy - sr); y <= sy + sr; y++) for (int x = (int)(sx - sr); x <= sx + sr; x++) if ((x - sx) * (x - sx) + (y - sy) * (y - sy) < sr * sr && _day.Stars < .5) Over(x, y, C(0xFFF3CC).Mix(C(0xFF9A5C), Math.Clamp((y - sy + sr) / (2 * sr) * (1.2 - (Up(Horizon) - sy) / 140), 0, .9)), .96);
        if (_day.Stars < .3) return;
        var (mx, my, mr) = _moonAt; double age = Moon, turn = Math.Cos(age * 2 * Math.PI);
        for (int y = (int)(my - mr); y <= my + mr; y++)
            for (int x = (int)(mx - mr); x <= mx + mr; x++)
            {
                double u = (x - mx) / mr, v = (y - my) / mr; if (u * u + v * v >= 1) continue;
                // The edge of its light is half an ellipse.
                double edge = Math.Sqrt(1 - v * v) * turn; bool light = age < .5 ? u > edge : u < -edge;
                double spot = Math.Exp(-((u + .3) * (u + .3) + (v + .2) * (v + .2)) * 9) + Math.Exp(-((u - .32) * (u - .32) + (v - .05) * (v - .05)) * 16) * .8 + Math.Exp(-((u + .1) * (u + .1) + (v - .5) * (v - .5)) * 20) * .7;
                Over(x, y, light ? C(0xFFF8E0).Mix(C(0xC9C4B8), Math.Round(Math.Min(1, spot) * 3 + Mesh(x, y) * .6) / 3 * .75) : _day.Top.Mix(C(0x8C9AC0), .16), (light ? .98 : .7) * Math.Min(1, _day.Stars * 1.4));
            }
    }

    /// <summary>Heaps with a flat foot, lit from above. They are painted once and then pass by.</summary>
    void Clouds(int end)
    {
        _cloudWide = Columns + 190;
        _cloud = new byte[_cloudWide * end];
        var dice = new Random(_seed + 100);
        int many = Weather switch { TownWeather.Rain => 17, TownWeather.Snow => 8, _ => 7 } * _cloudWide / 460;
        for (int n = 0; n < many; n++)
        {
            double at = dice.NextDouble(); int foot = (int)(end * (.2 + .68 * at)), cx = (int)((n + .2 + .6 * dice.NextDouble()) * _cloudWide / many);
            double size = (6 + 11 * dice.NextDouble()) * (1.25 - .7 * at) * (Weather == TownWeather.Rain ? 1.5 : 1); int half = (int)(size * (2.2 + 1.8 * dice.NextDouble()));
            var puffs = Enumerable.Range(0, 7 + half / 4).Select(i =>
            {
                double u = dice.NextDouble() * 2 - 1, hump = Math.Pow(1 - u * u, .8) * (.55 + .45 * Math.Sin(u * 2.6 + n * 1.9));
                return (X: u * half, Y: -size * .55 * Math.Max(0, hump) * dice.NextDouble(), R: 2 + size * (.18 + .5 * Math.Max(0, hump)) * (.55 + .45 * dice.NextDouble()));
            }).ToList();
            for (int dy = (int)(-size * 1.4); dy <= 0; dy++)
                for (int dx = -half - 8; dx <= half + 8; dx++)
                {
                    double top = Math.Abs(dx) < half ? 2.2 * Math.Sqrt(1 - dx * dx / (double)(half * half)) : 0; foreach (var p in puffs) { double q = p.R * p.R - (dx - p.X) * (dx - p.X); if (q > 0) top = Math.Max(top, Math.Sqrt(q) - p.Y); }
                    if (-dy > top || top < 1) continue;
                    int y = foot + dy, x = ((cx + dx) % _cloudWide + _cloudWide) % _cloudWide; if (y < 0 || y >= end) continue;
                    double depth = top + dy, m = Mesh(x, y);
                    ref byte b = ref _cloud[y * _cloudWide + x];
                    b = (byte)(depth < 1.6 + m * 1.5 ? 3 : dy > -2.4 + m * 2 ? 1 : depth < top * .45 + m * 3 ? 2 : b == 3 ? 2 : Math.Max((byte)1, b == 0 ? (byte)(depth > top * .75 + m * 3 ? 1 : 2) : b));
                }
        }
    }

    // ------------------------------------------------------------------ boats

    void Boats()
    {
        LongTail(); Trawler();
        _on = _town;
    }

    void LongTail()
    {
        // A long-tail boat: the high bow with its cloths, a roof of canvas, the engine on its pole.
        var l = _on = new Layer(66, 34); _air = 10; int water = 30;
        for (int x = 4; x < 58; x++)
        {
            double u = (x - 4) / 54.0, top = water - 5 - 1.5 * Math.Pow(1 - u, 2) - 13 * Math.Pow(Math.Max(0, u - .52) / .48, 2.1);
            for (int y = (int)Math.Round(top); y <= water - (u > .9 ? (int)((u - .9) * 100) : 0) - (u < .05 ? 1 : 0); y++) { int d = y - (int)Math.Round(top); Put(x, y, d == 0 ? C(0xE8D2A0) : d == 2 ? C(0xC9473B) : (d == 3 ? C(0x3E8E86) : Wood).Mix(DarkWood, Hash(x / 4, y) < .2 ? .4 : 0), d == 0 ? 1 : .75 - .04 * d); }
        }
        for (int k = 0; k < 4; k++) for (int h = 0; h < 12; h++) Put(16 + k * 7, water - 6 - h, DarkWood, .6);
        for (int x = 13; x < 41; x++) { double u = (x - 27) / 14.0; int y = water - 19 + (int)(2.4 * u * u); Put(x, y, C(0x5E8C8A), 1); Put(x, y + 1, C(0x4A7270), .8); Put(x, y + 2, x % 3 == 0 ? White : C(0xC9473B), .8); if (Snowy) { Put(x, y - 1, SnowTop, 1); if (Math.Abs(u) < .8) Put(x, y - 2, SnowTop, 1); } }
        // Cloths for good luck, garlands on the bow.
        Rgb[] cloth = [C(0xE0453C), C(0xF2C23E), C(0xE87CA6), C(0x3FA564)];
        for (int k = 0; k < 4; k++) for (int h = 0; h < 7 - k; h++) { Put(53 + k / 2 - h / 4, water - 13 + h - k, cloth[k], .95); Put(54 + k / 2 - h / 4, water - 13 + h - k, cloth[k], .7); }
        Box(5, water - 11, 9, water - 7, C(0x59616E), .7); for (int s = 0; s < 9; s++) Put(4 - s / 2, water - 8 + s, DarkStone, .7);
        foreach (int x in new[] { 24, 34 }) Box(x, water - 8, x + 5, water - 6, C(0xD9A760), .9);
        Lamp(27, water - 15, C(0xFFD68A), 17, 1); Put(27, water - 16, DarkStone, .6);
        for (int x = 42; x < 52; x += 2) Cap(x, x + 2, water - 6 - (int)(13 * Math.Pow(Math.Max(0, (x - 4) / 54.0 - .52) / .48, 2.1)), 1);
        _boats.Add(new Boat(l, 118, 64, .35, 0));
    }

    void Trawler()
    {
        // A fishing boat of the gulf, in all its colours, bulbs over the deck.
        var l = _on = new Layer(66, 50); _air = 20; int water = 46;
        for (int x = 3; x < 62; x++)
        {
            double u = (x - 3) / 59.0, top = water - 8 - 5 * Math.Pow(Math.Max(0, .3 - u) / .3, 1.6) - 8 * Math.Pow(Math.Max(0, u - .55) / .45, 1.8);
            int cut = u > .86 ? (int)((u - .86) * 58) : u < .04 ? 2 : 0;
            for (int y = (int)Math.Round(top); y <= water - cut; y++) { int d = y - (int)Math.Round(top); Put(x, y, d == 0 ? White : d < 3 ? C(0xE2673C) : d == 3 ? C(0xF2C95A) : d < 7 ? C(0x2F8C94) : y > water - 2 ? C(0x7C2F2C) : C(0x25707A), d == 0 ? 1 : .8 - .03 * d); }
        }
        for (int x = 52; x < 57; x++) Put(x, water - 10, White, .9); Put(56, water - 12, C(0xF2C95A), 1);
        // The house, its roof, the mast and the bulbs along the stays.
        Box(10, water - 20, 28, water - 8, C(0xF2ECDC), .85); Box(25, water - 20, 28, water - 8, C(0xF2ECDC), .5); Box(9, water - 22, 30, water - 20, C(0x2F8C94), 1); Box(13, water - 27, 25, water - 22, C(0xF2ECDC), .8); Box(12, water - 29, 27, water - 27, C(0xE2673C), 1);
        foreach (int x in new[] { 12, 17, 22 }) Window(x, water - 18, 3, 4);
        Box(15, water - 26, 18, water - 23, Pane, .5, Kind.Glass); Box(20, water - 26, 23, water - 23, Pane, .5, Kind.Glass);
        Cap(12, 27, water - 29, 2); Cap(9, 13, water - 22, 1); Cap(26, 30, water - 22, 1); Cap(31, 52, water - 8, 1);
        for (int h = 0; h < 28; h++) { Put(35, water - 8 - h, C(0x7A5A42), .8); Put(36, water - 8 - h, C(0x5A4232), .5); }
        for (int s = 0; s <= 24; s++) { double t = s / 24.0; int xa = 35 + (int)(24 * t), ya = water - 35 + (int)(19 * t); Put(xa, ya, DarkStone, .6); if (s % 5 == 3) Lamp(xa, ya + 1, C(0xFFF0C0), 11, .55); int xb = 35 - (int)(24 * t); Put(xb, water - 35 + (int)(8 * t), DarkStone, .6); if (s % 7 == 4) Lamp(xb, water - 34 + (int)(8 * t), C(0xFFF0C0), 9, .45); }
        for (int x = 40; x < 50; x++) for (int h = 0; h < 4 - Math.Abs(x - 45) / 2; h++) Put(x, water - 9 - h, C(0x3F8E6A).Mix(C(0x9AD0A8), (x + h) % 3 == 0 ? .6 : 0), .8);
        for (int k = 0; k < 7; k++) { Put(37 + k, water - 36 + k % 2, C(0xD2373A), 1); Put(37 + k, water - 35 + k % 2, k % 7 is 2 or 3 or 4 ? C(0x34408C) : White, 1); Put(37 + k, water - 34 + k % 2, C(0xD2373A), .9); }
        _boats.Add(new Boat(l, _coast + 62, 86, 0, 2));
    }

    // ------------------------------------------------------------------ time goes on

    /// <summary>Moves everything that moves, ten times a second at most. True = there is a new picture in <see cref="Pixels"/>.</summary>
    public bool Step(double time)
    {
        long tick = (long)Math.Floor(time * 10);
        if (tick == _tick || double.IsNaN(Hour)) return false;
        _tick = tick;
        double t = tick / 10.0;
        int end = Up(Horizon) + 1;
        Above(t, end);
        var lit = _town.Lit;
        for (int i = 0; i < Pixels.Length; i++) if (lit[i] != 0) Pixels[i] = lit[i];
        Beam(t);
        Smoke(t);
        People(t);
        Sea(t, end);
        foreach (var b in _boats.OrderByDescending(b => b.H)) Float(b, t);
        Fin(t);
        // What stands on the pier is before the water and the boats.
        for (int i = Up(60) * Columns; i < Pixels.Length; i++) if (lit[i] != 0) Pixels[i] = lit[i];
        if (_day.Stars < .4 && Weather != TownWeather.Rain) Gulls(t);
        if (Weather == TownWeather.Rain) Rain(t);
        if (Weather == TownWeather.Blossom) Petals(t);
        return true;
    }

    void Mark(int x, int y, Rgb c, double k)
    {
        if ((uint)x >= (uint)Columns || (uint)y >= (uint)Rows || k <= 0) return;
        ref uint p = ref Pixels[y * Columns + x];
        var o = Open(p).Mix(c, Math.Min(1, k)); p = Pack(o.R, o.G, o.B);
    }
    bool Clear(int x, int y) => (uint)x < (uint)Columns && (uint)y < (uint)Rows && _town.Kinds[y * Columns + x] == Kind.Sky;

    void Above(double t, int end)
    {
        Array.Copy(_sky, Pixels, Math.Min(_sky.Length, end * Columns));
        foreach (var s in _stars) Mark(s.X, s.Y, C(0xFFFBEA), s.Bright * (.72 + .28 * Math.Sin(t * (1.1 + s.Phase * .4) + s.Phase * 7)));
        double day = 1 - _day.Stars;
        var white = new Rgb(255, 255, 255);
        var lit = _day.Low.Mix(white, .62 * day + .05); var body = _day.Low.Mix(_day.Mid, .45 + .25 * _day.Stars).Mix(white, .34 * day); var under = _day.Mid.Mix(_day.Low, .3 - .1 * _day.Stars).Mix(white, .1 * day);
        int go = (int)(t * .45);
        for (int y = 0; y < end; y++)
            for (int x = 0; x < Columns; x++)
                if (_cloud[y * _cloudWide + (x + go) % _cloudWide] is var c and > 0) Mark(x, y, c == 3 ? lit : c == 2 ? body : under, c == 3 ? .85 : .72);
        // A shooting star now and then.
        double fall = t % 47 - 9;
        if (_day.Stars > .6 && fall is > 0 and < .9) { double u = fall / .9; int k = (int)(t / 47); double x0 = Columns * (.35 + .5 * Hash(k, 1, 70)), y0 = end * (.12 + .25 * Hash(k, 2, 70)); for (int s = 0; s < 16; s++) Mark((int)(x0 - 70 * u + s * 1.5), (int)(y0 + 34 * u - s * .75), white, (1 - s / 16.0) * Math.Sin(u * Math.PI)); }
        // The squid boats at the horizon, with their green lights.
        if (_day.Lamps > .6)
            foreach (double at in new[] { .18, .34, .43, .71, .86 })
            {
                int x = 74 + (int)(at * (_coast - 78)), y = Up(Horizon) - 1; double k = .8 + .2 * Hash((int)(t * 2), (int)(at * 100));
                for (int d = -5; d <= 5; d++) for (int e = -5; e <= 0; e++) if (Clear(x + d, y + e)) Mark(x + d, y + e, C(0x58E89A), Math.Max(0, .34 - .06 * Math.Sqrt(d * d + e * e)) * _day.Lamps);
                if (Clear(x, y)) Mark(x, y, C(0xC8FFDC), k); if (Clear(x + 1, y)) Mark(x + 1, y, C(0x8CF8BC), k * .8);
            }
    }

    void Beam(double t)
    {
        if (_day.Lamps < .6) return;
        double turn = t / 9 * Math.PI * 2, way = Math.Cos(turn), front = Math.Sin(turn);
        int reach = (int)(Math.Abs(way) * 150);
        for (int s = 4; s < reach; s++)
        {
            double half = .8 + s * .075, k = .34 * (1 - s / (double)reach) * _day.Lamps * (.6 + .4 * Math.Abs(way));
            int x = _beam.X + (way > 0 ? s : -s);
            for (int d = -(int)half - 1; d <= half + 1; d++)
            {
                int y = _beam.Y + d - s / 40; double a = k * (1 - Math.Abs(d) / (half + 1.2)) + Mesh(x, y) * .05;
                if ((uint)x < (uint)Columns && _town.Kinds[Math.Clamp(y, 0, Rows - 1) * Columns + x] == Kind.Sky) Mark(x, y, C(0xFFEDB4), Math.Round(a * 12) / 12);
            }
        }
        if (front > .82) for (int d = -9; d <= 9; d++) { double k = (front - .82) / .18 * (1 - Math.Abs(d) / 10.0); Mark(_beam.X + d, _beam.Y, C(0xFFF8DC), k); if (Math.Abs(d) < 6) Mark(_beam.X, _beam.Y + d, C(0xFFF8DC), k * .8); }
    }

    void Smoke(double t)
    {
        var c = _day.Air.Mix(new Rgb(236, 238, 244), .5 - .22 * _day.Stars);
        for (int n = 0; n < _chimneys.Count; n++)
        {
            if (Hash(n, 91) > (Snowy ? .95 : .55)) continue;
            for (int k = 0; k < 7; k++)
            {
                double u = (t / 7 + k / 7.0 + Hash(n, 92)) % 1, x = _chimneys[n].X + 13 * u * u + Math.Sin(u * 7 + n) * 1.4, y = _chimneys[n].Y - 24 * u, r = .8 + 2.6 * u;
                for (int dy = -(int)r - 1; dy <= r + 1; dy++) for (int dx = -(int)r - 1; dx <= r + 1; dx++) if (dx * dx + dy * dy < r * r) Mark((int)Math.Round(x) + dx, (int)Math.Round(y) + dy, c, Math.Round((.55 * (1 - u) + Mesh(dx + 8, dy + 8) * .2) * 8) / 8);
            }
        }
    }

    /// <summary>People and a tuk-tuk on the quay.</summary>
    void People(double t)
    {
        int foot = Up(92) - 6; double wide = Columns - _coast + 40, busy = On(-3) || _day.Lamps < .3 ? 1 : .3;
        Rgb Seen(Rgb c) { double k = .3 * _day.Lamps; return new Rgb(c.R * (_day.Round.R + _day.Key.R * .6) / 100 + c.R * k, c.G * (_day.Round.G + _day.Key.G * .6) / 100 + c.G * k * .85, c.B * (_day.Round.B + _day.Key.B * .6) / 100 + c.B * k * .6).Mix(_day.Air, .12); }
        void Dab(int x, int y, Rgb c) { if (x > _coast - 4) Mark(x, y, c, 1); }
        Rgb[] coats = [C(0xD8574A), C(0x4F86B8), C(0xE0B04A), C(0x6FA36A), C(0xB87AA8)];
        for (int n = 0; n < 6 * wide / 190; n++)
        {
            if (Hash(n, 80) > busy) continue;
            double speed = (1.6 + 1.2 * Hash(n, 81)) * (n % 2 == 0 ? 1 : -1), at = ((Hash(n, 82) * wide + t * speed) % wide + wide) % wide; int x = _coast - 6 + (int)at, step = (int)(t * 4 + n) % 2;
            Rgb coat = Seen(coats[n % 5]), skin = Seen(C(0xE0B08C)), leg = Seen(C(0x3A3E50));
            Dab(x, foot - 6, Seen(C(0x3A2A28))); Dab(x + 1, foot - 6, Seen(C(0x3A2A28))); Dab(x, foot - 5, skin); Dab(x + 1, foot - 5, skin);
            for (int h = 2; h < 5; h++) { Dab(x, foot - h, coat); Dab(x + 1, foot - h, coat); }
            Dab(x - step + 0, foot, leg); Dab(x, foot - 1, leg); Dab(x + 1, foot - 1, leg); Dab(x + 1 + step, foot, leg);
            if (Snowy) Dab(x + (n % 2 == 0 ? -1 : 2), foot - 4, Seen(coats[(n + 2) % 5]));                     // the end of a scarf
            if (Weather == TownWeather.Rain) for (int d = -3; d <= 4; d++) Dab(x + d, foot - 9 + Math.Abs(d * 2 - 1) / 4, Seen(coats[(n + 1) % 5]));
        }
        double drive = (t + 12) % 41 / 15;
        if (drive < 1)
        {
            int x = Columns + 12 - (int)(drive * (wide + 24)); string[] art = ["..rrrrrrrrr..", ".rggr.rr.rr..", ".rggr.rr.rr..", "yrrrrrrrrrrr.", "yrwwrrwwwrrr.", "..kk.....kk.."];
            for (int r = 0; r < art.Length; r++) for (int q = 0; q < art[r].Length; q++) if (art[r][q] is var a and not '.') Dab(x + q, foot - 5 + r, a switch { 'r' => Seen(C(0x2F6FB4)), 'g' => Seen(C(0x9CC4D8)), 'w' => Seen(White), 'y' => _day.Lamps > .3 ? C(0xFFF2B0) : Seen(White), _ => C(0x17181C) });
            if (_day.Lamps > .3) for (int d = 1; d < 13; d++) for (int e = -1; e <= 2; e++) if (x - d > _coast - 4) Mark(x - d, foot - 1 + e, C(0xFFE9A0), .34 * (1 - d / 13.0));
        }
    }

    void Sea(double t, int end)
    {
        Rgb a = _day.Round, key = _day.Key, own = C(0x1E6478), deep = new(own.R * (a.R + key.R * .5) / 100, own.G * (a.G + key.G * .5) / 100, own.B * (a.B + key.B * .5) / 100), shine = _day.Low.Mix(new Rgb(255, 255, 255), .25), disc = _day.Stars > .3 ? C(0xFFF4D0) : C(0xFFE3A6);
        double bright = _day.Stars > .3 ? _day.Stars * (1 - Math.Abs(Moon - .5) * 2) : _sunAt.Y > Up(Horizon) - 200 && _sunAt.Y < Up(Horizon) + 8 ? 1 : 0; if (Weather == TownWeather.Rain) bright = 0;
        int last = Up(8); double nearest = last - end;
        for (int x = 0; x < Columns; x++)
        {
            int shore = -1; Rgb glow = new(0, 0, 0);
            for (int y = end - 1; y < last; y++)
            {
                if (_town.Kinds[y * Columns + x] != Kind.Sea) { shore = -1; continue; }
                if (shore < 0) { shore = y; glow = Lamps(x, y); }
                int d = y - shore; double near = Math.Clamp((y - end) / nearest, 0, 1);
                double sway = Math.Sin(y * .9 + t * 1.5 + Math.Sin(x * .06 + t * .4) * 2) * (.35 + 1.9 * near);
                int mx = Math.Clamp(x + (int)Math.Round(sway), 0, Columns - 1), my = Math.Clamp(shore - 1 - (int)(d * (1.02 + .5 * near)), 0, Rows - 1);
                // Beside a cape there may be water again, which is not painted yet.
                if (_town.Kinds[my * Columns + mx] == Kind.Sea) mx = x;
                var c = deep.Mix(Open(Pixels[my * Columns + mx]), .74 - .42 * near);
                int len = 3 + (int)(near * 9); double dash = Hash((int)Math.Floor((x + t * (1.2 + 4 * near) * (y % 2 == 0 ? 1 : -.6)) / len), y, 60);
                if (dash > .93) c = c.Mix(shine, .16 + .14 * near); else if (dash < .1) c = c.Mix(deep, .55);
                if (glow.R > 0 && Hash((x + (int)Math.Round(sway)) / 2, y, 61 + (int)(t * 2.5 + y * .37)) < .62) { double k = Math.Exp(-d / 34.0) * (d % 3 == 2 ? .35 : .8); c = new(c.R + glow.R * k * .55, c.G + glow.G * k * .5, c.B + glow.B * k * .42); }
                if (bright > 0)
                {
                    double u = (x - _moonAt.X) / (5 + 26 * near + 3 * Math.Sin(y * .7)), p = Math.Exp(-u * u) * (.62 - .25 * near) * bright;
                    if (Hash((x + (int)(sway * 2)) / (1 + (int)(near * 3)), y, 63 + (int)(t * 3 + y * .7)) < p * .8) c = c.Mix(disc, .3 + .36 * Hash(x / 2, y, 64));
                }
                Pixels[y * Columns + x] = Pack(c.R, c.G, c.B);
            }
        }
        // Foam that comes and goes at the wall and the rocks.
        for (int x = 0; x < Columns; x++) if (_shore[x] > end + 4 && Hash(x / 2, (int)(t * 1.4 + Hash(x / 9, 3) * 3), 66) < .5) Mark(x, _shore[x], C(0xE6F0F4).Mix(_day.Air, .3 + .4 * _day.Stars), .55);
    }

    /// <summary>The light above a place at the water: lamps and windows make long streaks on it.</summary>
    Rgb Lamps(int x, int shore)
    {
        double r = 0, g = 0, b = 0;
        for (int y = Math.Max(0, shore - 46); y < shore; y++)
            if (_town.Kinds[y * Columns + x] is Kind.Lamp or Kind.Glass && On(_town.Group[y * Columns + x])) { var c = Open(Pixels[y * Columns + x]); double k = _town.Kinds[y * Columns + x] == Kind.Lamp ? .5 : .055; r += c.R * k; g += c.G * k; b += c.B * k; }
        return new(r, g, b);
    }

    void Float(Boat b, double t)
    {
        double span = Columns + 90, x0 = b.Speed == 0 ? b.X : ((b.X + t * b.Speed) % span + span) % span - 70; var l = b.Look;
        int x = (int)Math.Round(x0), lift = (int)Math.Round(Math.Sin(t * .9 + b.Phase) * .9), water = Up(b.H) + lift, top = water - l.High + 4;
        // Mirrored first, dark and broken by the waves.
        for (int r = 0; r < l.High - 4; r++)
        {
            int from = l.High - 5 - (int)(r * 1.25); if (from < 0) break;
            int sway = (int)Math.Round(Math.Sin(r * .8 + t * 1.6) * (.6 + r * .05));
            for (int q = 0; q < l.Wide; q++) if (l.Lit[from * l.Wide + q] is var p and not 0 && Hash((x + q) / 3, r, (int)(t * 2)) < .8 - r * .012 && water + r < Up(9)) Mark(x + q + sway, water + r, Open(p), .5 - r * .009);
        }
        for (int y = 0; y < l.High; y++) for (int q = 0; q < l.Wide; q++) if (l.Lit[y * l.Wide + q] is var p and not 0) Mark(x + q, top + y, Open(p), 1);
        for (int q = 3; q < l.Wide - 5; q++) if (Hash(q / 2, (int)(t * 2), 68) < .55) Mark(x + q, water + 1, C(0xE6F0F4).Mix(_day.Air, .3 + .4 * _day.Stars), .5);
    }

    /// <summary>Somebody else who lives here passes by now and then.</summary>
    void Fin(double t)
    {
        double u = (t + 21) % 61 / 17; if (u > 1) return;
        int x = Columns + 10 - (int)(u * (Columns + 30)), y = Up(38) + (int)Math.Round(Math.Sin(t * 1.3)), down = (int)(6 * Math.Max(0, Math.Abs(u - .5) * 2 - .86) / .14);
        var c = new Rgb(90, 108, 128); c = new(c.R * (_day.Round.R + _day.Key.R) / 100, c.G * (_day.Round.G + _day.Key.G) / 100, c.B * (_day.Round.B + _day.Key.B) / 100);
        for (int r = down; r < 9; r++) { double k = r / 9.0; for (int q = (int)(5 - 5 * Math.Sqrt(k)); q <= 6 + (int)(4 * k * k); q++) Mark(x + q, y - 8 + r, q > 5 ? c.Mix(new Rgb(0, 0, 0), .25) : c, 1); }
        for (int s = 0; s < 22; s++) if (Hash(s, (int)(t * 4), 69) < .7 - s * .02) { Mark(x + 2 + s, y + 1 + s / 6, _day.Low, .6 - s * .02); Mark(x + 2 + s, y + 1 - s / 9, _day.Low, .4 - s * .015); }
    }

    void Gulls(double t)
    {
        for (int n = 0; n < 5; n++)
        {
            double a = t * (.22 + .05 * n) + n * 1.7, x = _coast - 30 + Math.Cos(a) * (46 + n * 9), y = Up(250 + n * 14) + Math.Sin(a * 1.3) * 16; int up = (int)(t * 3 + n) % 4 < 2 ? 1 : 0; var c = C(0xF6F8FA).Mix(_day.Air, .25);
            foreach (var (dx, dy) in new[] { (-3, -up), (-2, -1), (-1, 0), (0, 0), (1, 0), (2, -1), (3, -up) }) if (Clear((int)x + dx, (int)y + dy)) Mark((int)x + dx, (int)y + dy, Math.Abs(dx) == 3 ? C(0x5C646E) : c, .95);
        }
    }

    void Rain(double t)
    {
        var c = _day.Air.Mix(new Rgb(226, 236, 248), .55);
        for (int n = 0; n < Columns * Rows / 520; n++)
        {
            double speed = 260 + 90 * Hash(n, 71), y = (Hash(n, 72) * (Rows + 30) + t * speed) % (Rows + 30) - 15, x = (Hash(n, 73) * (Columns + 60) + y * .16) % (Columns + 60) - 30;
            for (int s = 0; s < 6 + n % 4; s++) Mark((int)(x - s * .16), (int)y - s, c, .34 - s * .03);
        }
        for (int n = 0; n < Columns / 5; n++) { int x = (int)(Hash(n, (int)(t * 5 + n % 5), 75) * Columns), y = Up(10) - (int)(Hash(n, (int)(t * 5 + n % 5), 76) * 78); if (y >= _shore[x] + 2) { Mark(x - 1, y, c, .5); Mark(x + 1, y, c, .5); Mark(x, y - 1, c, .35); } }
        for (int n = 0; n < Columns / 9; n++) { int x = (int)(Hash(n, (int)(t * 8), 77) * Columns), y = Up(8) + (int)(Hash(n, (int)(t * 8), 78) * 8); Mark(x, y - 1, c, .7); Mark(x - 1, y - 2, c, .4); Mark(x + 1, y - 2, c, .4); }
    }

    void Petals(double t)
    {
        for (int n = 0; n < Columns / 4; n++)
        {
            double speed = 9 + 8 * Hash(n, 85), y = (Hash(n, 86) * (Rows + 20) + t * speed) % (Rows + 20) - 10, x = (Hash(n, 87) * (Columns + 40) + t * (5 + 4 * Hash(n, 88)) + 6 * Math.Sin(t * .9 + n)) % (Columns + 40) - 20; bool flat = (int)(t * 3 + n) % 3 == 0;
            var c = Hash(n, 89) < .5 ? C(0xFFC4D8) : C(0xF79CBC); double dim = 1 - .45 * _day.Stars; c = new(c.R * dim, c.G * dim, c.B * dim);
            Mark((int)x, (int)y, c, .95); if (flat || n % 3 == 0) Mark((int)x + 1, (int)y, c, .9); if (!flat && n % 3 == 0) Mark((int)x, (int)y + 1, c, .8);
        }
    }
}
