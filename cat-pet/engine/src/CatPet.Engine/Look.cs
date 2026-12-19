namespace CatPet.Engine;

/// <summary>Body proportions in skeleton units (1 unit = 1 pixel of the pixel-art cat).</summary>
internal readonly record struct Dims(double Rb, double Bl, double Ll, double Lr, double Rh, double Tl, double Tr, double Eh)
{
    public static Dims Of(CatProfile p)
    {
        double c = p.Chub, l = p.Leg;
        return new(4.4 + c * 2.4, 6.6 + c * .6, 5.2 + l * 4, 1.45 + c * .45, 5.3 + c * .7, 8 + p.Tail * 10, 1.5 + c * .5, 2.4 + p.Ear * 2.6);
    }

    /// <summary>Paw-centre height above the ground.</summary>
    public double PawY => Lr * 1.12;

    public (double L1, double L2) LegSegments
    {
        get { var L = (Ll + Rb * .1) / 2; return (L * 1.04, L); }
    }
}

/// <summary>Packed colours for one cat. Each coat colour has 4 toon shades: light, base, shade, deep.</summary>
internal sealed class Palette
{
    public readonly uint[] B, S, W;
    public readonly uint Outline, EarIn, EarInFar;
    public readonly Rgb OutlineRgb, Nose, Eye, Eye2, Acc, Col, Gold = new(242, 196, 76);

    public Palette(CatProfile p)
    {
        static uint[] Set(Rgb c) => [c.Light(.24).Pack(), c.Pack(), c.Dark(.2).Pack(), c.Dark(.34).Pack()];
        Rgb b = Rgb.Parse(p.Base), s = Rgb.Parse(p.Second), w = Rgb.Parse(p.White);
        B = Set(b); S = Set(s); W = Set(w);
        OutlineRgb = b.Mix(s, .55).Dark(.8);
        Outline = OutlineRgb.Pack();
        Nose = Rgb.Parse(p.Nose);
        EarIn = Nose.Light(.3).Pack();
        EarInFar = Nose.Dark(.12).Pack();
        Eye = Rgb.Parse(p.Eye);
        Eye2 = Rgb.Parse(p.Hetero ? p.Eye2 : p.Eye);
        Acc = Rgb.Parse(p.Acc);
        Col = Rgb.Parse(p.Collar);
    }
}

/// <summary>Coat pattern functions. They return 0 = base colour, 1 = pattern colour, 2 = white.</summary>
internal static class Coat
{
    public static int Body(CatProfile p, double t, double d, double len)
    {
        double w = p.WhiteAmt, s = p.Seed, u = t * len;
        var pt = p.Pattern;
        if (pt == "siamese") return 0;
        if (pt == "tuxedo") return d < -.25 + w * .7 - (1 - t) * .45 ? 2 : 0;
        if (w > .02 && d < -1 + w * 1.3) return 2;
        switch (pt)
        {
            case "tabby": return d > -.45 && M.Frac(u * .42 + d * .5 + .25) < .36 ? 1 : 0;
            case "calico": { var n = M.ValueNoise(u * .3 + 3, d * 1.3 + 7, s); return n < .38 ? 1 : n > .6 ? 0 : 2; }
            case "tortie":
            {
                var n = M.ValueNoise(u * .55, d * 2.2, s) * .8 + M.Hash(Math.Floor(u * 1.4), Math.Floor(d * 3), s) * .3;
                return n < .6 ? 1 : 0;
            }
            case "spots":
            {
                double gx = u / 3.4, gy = (d + 1) * 1.4, cx = Math.Floor(gx), cy = Math.Floor(gy);
                double lx = M.Frac(gx) - .5 - (M.Hash(cx, cy, s) - .5) * .3, ly = M.Frac(gy) - .5;
                return M.Hash(cx, cy, s + 1) > .3 && lx * lx + ly * ly < .08 && d > -.6 ? 1 : 0;
            }
        }
        return 0;
    }

    public static int Head(CatProfile p, double x, double y)
    {
        double w = p.WhiteAmt, s = p.Seed;
        var pt = p.Pattern;
        if (pt == "siamese") { double mx = x - .3, my = y + .18; return mx * mx + my * my * 1.2 < .42 ? 1 : 0; }
        if ((w > .02 || pt == "tuxedo") && y < -.05 && Math.Abs(x - .3) < w * .7 + (pt == "tuxedo" ? .28 : 0)) return 2;
        switch (pt)
        {
            case "tabby":
                return (y > .28 && Math.Abs(x - .15) < .55 && M.Frac((x + 1) * 2.6) < .34) || (x < -.3 && M.Frac(y * 2.4 + .3) < .3) ? 1 : 0;
            case "calico": { var n = M.ValueNoise(x * 1.3 + 11, y * 1.3 + 5, s); return n < .42 ? 1 : n > .58 ? 0 : 2; }
            case "tortie": return M.ValueNoise(x * 2.2 + 4, y * 2.2, s) < .55 ? 1 : 0;
            case "spots": return M.Hash(Math.Floor(x * 2.5), Math.Floor(y * 2.5), s) > .82 ? 1 : 0;
        }
        return 0;
    }

    public static int Leg(CatProfile p, double t, double d)
    {
        double w = p.WhiteAmt, s = p.Seed;
        var pt = p.Pattern;
        if (pt == "siamese") return t > .35 ? 1 : 0;
        if (pt == "tuxedo") return t > .78 - w * .45 ? 2 : 0;
        if (w > .02 && t > 1 - w * .85) return 2;
        return pt switch
        {
            "tabby" => t < .85 && M.Frac(t * 3.2) < .3 ? 1 : 0,
            "calico" => t < .45 ? (M.ValueNoise(t * 3, d + 2, s + 3) < .45 ? 1 : 0) : 2,
            "tortie" => M.ValueNoise(t * 4, d * 2, s + 5) < .55 ? 1 : 0,
            _ => 0,
        };
    }

    public static int Tail(CatProfile p, double t, double d)
    {
        double w = p.WhiteAmt, s = p.Seed;
        var pt = p.Pattern;
        if (pt == "siamese") return t > .22 ? 1 : 0;
        if (pt == "tuxedo") return 0;
        if (w > .55 && t > .86) return 2;
        return pt switch
        {
            "tabby" => M.Frac(t * 5.5) < .42 || t > .9 ? 1 : 0,
            "calico" or "tortie" => M.ValueNoise(t * 6, d + 1, s + 9) < .5 ? 1 : 0,
            "spots" => M.Frac(t * 4.5) < .3 ? 1 : 0,
            _ => 0,
        };
    }

    public static int Ear(CatProfile p, bool far) =>
        p.Pattern == "siamese" ? 1 : p.Pattern is "calico" or "tortie" ? (far ? 1 : 0) : 0;
}
