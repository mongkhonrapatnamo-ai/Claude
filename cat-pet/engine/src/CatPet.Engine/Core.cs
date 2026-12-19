namespace CatPet.Engine;

/// <summary>2D point/vector. In the cat's local skeleton space Y points up; in world (screen) space Y points down.</summary>
public readonly record struct V2(double X, double Y)
{
    public static V2 operator +(V2 a, V2 b) => new(a.X + b.X, a.Y + b.Y);
    public static V2 operator -(V2 a, V2 b) => new(a.X - b.X, a.Y - b.Y);
    public static V2 operator *(V2 a, double k) => new(a.X * k, a.Y * k);
}

/// <summary>Axis-aligned rectangle in world (screen DIP) space.</summary>
public readonly record struct RectD(double X0, double Y0, double X1, double Y1)
{
    public double Width => X1 - X0;
    public double Height => Y1 - Y0;
    public double CenterX => (X0 + X1) / 2;
    public bool Contains(double x, double y, double pad = 0) =>
        x >= X0 - pad && x <= X1 + pad && y >= Y0 - pad && y <= Y1 + pad;
}

/// <summary>Linear RGB colour with 0..255 channels (not clamped until packed).</summary>
public readonly record struct Rgb(double R, double G, double B)
{
    public static Rgb Parse(string? hex)
    {
        var h = (hex ?? "#000").Trim().TrimStart('#');
        if (h.Length == 3) h = string.Concat(h.Select(c => new string(c, 2)));
        if (h.Length != 6 || !int.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out var n)) n = 0;
        return new((n >> 16) & 255, (n >> 8) & 255, n & 255);
    }

    public Rgb Mix(Rgb b, double t) => new(R + (b.R - R) * t, G + (b.G - G) * t, B + (b.B - B) * t);
    public Rgb Dark(double f) => Mix(new Rgb(26, 16, 28), f);
    public Rgb Light(double f) => Mix(new Rgb(255, 251, 244), f);

    /// <summary>Opaque pixel, 0xAARRGGBB (matches WPF Bgra32/Pbgra32 byte order in memory).</summary>
    public uint Pack() => Px.Pack(R, G, B, 255);
}

/// <summary>Helpers for premultiplied 0xAARRGGBB pixels.</summary>
public static class Px
{
    static uint C(double v) => (uint)Math.Clamp((int)v, 0, 255);

    public static uint Pack(double r, double g, double b, double a) =>
        (C(a) << 24) | (C(r) << 16) | (C(g) << 8) | C(b);

    /// <summary>Source-over blend of a straight-alpha colour onto a premultiplied pixel.</summary>
    public static uint Over(uint dst, Rgb src, double alpha)
    {
        if (alpha <= 0) return dst;
        if (alpha > 1) alpha = 1;
        double da = (dst >> 24) & 255, dr = (dst >> 16) & 255, dg = (dst >> 8) & 255, db = dst & 255;
        double ia = 1 - alpha;
        return Pack(src.R * alpha + dr * ia, src.G * alpha + dg * ia, src.B * alpha + db * ia, 255 * alpha + da * ia);
    }

    public static uint Scale(uint c, double k)
    {
        uint a = (c >> 24) & 255;
        return (a << 24) | ((uint)(((c >> 16) & 255) * k) << 16) | ((uint)(((c >> 8) & 255) * k) << 8) | (uint)((c & 255) * k);
    }
}

internal static class M
{
    public const double PI = Math.PI, TAU = Math.PI * 2;
    public static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;
    public static double Frac(double x) => x - Math.Floor(x);
    /// <summary>JavaScript-style Math.round (halves round up).</summary>
    public static int Round(double x) => (int)Math.Floor(x + 0.5);

    public static double Hash(double x, double y, double s) =>
        Frac(Math.Sin(x * 127.1 + y * 311.7 + s * 74.7) * 43758.5453);

    public static double ValueNoise(double x, double y, double s)
    {
        double xi = Math.Floor(x), yi = Math.Floor(y), xf = x - xi, yf = y - yi;
        double u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf);
        return Lerp(Lerp(Hash(xi, yi, s), Hash(xi + 1, yi, s), u), Lerp(Hash(xi, yi + 1, s), Hash(xi + 1, yi + 1, s), u), v);
    }
}

/// <summary>Random helpers on top of <see cref="System.Random"/> (seedable for tests).</summary>
internal sealed class Rng(int seed)
{
    readonly Random r = new(seed);
    public double Next() => r.NextDouble();
    public double Range(double a, double b) => a + r.NextDouble() * (b - a);
    public T Pick<T>(IReadOnlyList<T> xs) => xs[r.Next(xs.Count)];
    public bool Chance(double p) => r.NextDouble() < p;
}
