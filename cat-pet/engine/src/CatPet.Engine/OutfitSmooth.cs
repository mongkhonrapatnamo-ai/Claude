namespace CatPet.Engine;

/// <summary>
/// Hats and scarves for smoothly drawn packs (<see cref="ModelPack.Smooth"/>, the 3D cats): rounded shapes lit from above instead of
/// pixel art. They sit on the same spots, have the same sizes and take the same colours as the pixel ones.
/// </summary>
internal static partial class Outfit
{
    /// <summary>A point of a rope-like shape: where it is and how thick it is there.</summary>
    readonly record struct Knot(double X, double Y, double R);

    /// <summary>A shape: the distance to its outline (negative inside) and the box it fits in, in hat units: 15 from ear tip to ear tip.</summary>
    sealed record Shape(Func<double, double, double> Dist, double X0, double Y0, double X1, double Y1);

    /// <summary>
    /// One lit shape. Round = how far in from the edge it bulges, Paint = its colour at a place, Gloss = 0 for cloth to 1 for metal,
    /// Shadow = darkens what is under it.
    /// </summary>
    sealed record Part(Shape Shape, double Round, Func<double, double, Rgb> Paint, double Gloss = .15, bool Shadow = true);

    // ------------------------------------------------------------------ shapes

    static double Len(double x, double y) => Math.Sqrt(x * x + y * y);
    static Shape Circle(double cx, double cy, double r) => new((x, y) => Len(x - cx, y - cy) - r, cx - r, cy - r, cx + r, cy + r);

    /// <summary>A rope through the knots, thicker and thinner along the way.</summary>
    static Shape Rope(params Knot[] k) => new((x, y) =>
    {
        double best = double.MaxValue;
        for (int i = 0; i + 1 < k.Length; i++)
        {
            var (a, b) = (k[i], k[i + 1]);
            double dx = b.X - a.X, dy = b.Y - a.Y, l = dx * dx + dy * dy, t = l < 1e-9 ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / l, 0, 1);
            best = Math.Min(best, Len(x - a.X - dx * t, y - a.Y - dy * t) - (a.R + (b.R - a.R) * t));
        }
        return best;
    }, k.Min(q => q.X - q.R), k.Min(q => q.Y - q.R), k.Max(q => q.X + q.R), k.Max(q => q.Y + q.R));

    /// <summary>A rope with a smooth bend through the knots instead of corners.</summary>
    static Shape Bend(params Knot[] k)
    {
        var all = new List<Knot>();
        for (int i = 0; i + 1 < k.Length; i++)
        {
            var (a, b, c, d) = (k[Math.Max(0, i - 1)], k[i], k[i + 1], k[Math.Min(k.Length - 1, i + 2)]);
            for (int q = 0; q < 5; q++)
            {
                double t = q / 5.0;
                double On(double p0, double p1, double p2, double p3) => .5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t * t * t);
                all.Add(new(On(a.X, b.X, c.X, d.X), On(a.Y, b.Y, c.Y, d.Y), On(a.R, b.R, c.R, d.R)));
            }
        }
        all.Add(k[^1]);
        return Rope([.. all]);
    }

    /// <summary>A polygon with rounded corners.</summary>
    static Shape Poly(double round, params (double X, double Y)[] p) => new((x, y) =>
    {
        double d = double.MaxValue;
        bool inside = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
        {
            double ex = p[j].X - p[i].X, ey = p[j].Y - p[i].Y, wx = x - p[i].X, wy = y - p[i].Y, t = Math.Clamp((wx * ex + wy * ey) / (ex * ex + ey * ey), 0, 1);
            d = Math.Min(d, Len(wx - ex * t, wy - ey * t));
            if (p[i].Y > y != p[j].Y > y && x < ex * (y - p[i].Y) / ey + p[i].X) inside = !inside;
        }
        return (inside ? -d : d) - round;
    }, p.Min(q => q.X) - round, p.Min(q => q.Y) - round, p.Max(q => q.X) + round, p.Max(q => q.Y) + round);

    static Shape Either(params Shape[] all) => new((x, y) =>
    {
        double d = double.MaxValue;
        foreach (var f in all) d = Math.Min(d, f.Dist(x, y));
        return d;
    }, all.Min(q => q.X0), all.Min(q => q.Y0), all.Max(q => q.X1), all.Max(q => q.Y1));

    /// <summary>A shape without what is below a line.</summary>
    static Shape Above(double y1, Shape s) => s with { Dist = (x, y) => Math.Max(s.Dist(x, y), y - y1), Y1 = Math.Min(s.Y1, y1) };

    /// <summary>A ball with a wavy edge: a pom-pom.</summary>
    static Shape Fluff(double cx, double cy, double r) => new((x, y) =>
    {
        double d = Len(x - cx, y - cy), out3 = Math.Pow(Math.Min(1, d / r), 3);
        return d - r - .15 * out3 * Math.Sin(Math.Atan2(y - cy, x - cx) * 9);
    }, cx - r - .2, cy - r - .2, cx + r + .2, cy + r + .2);

    static Shape Star(double cx, double cy, double r, double points) =>
        new((x, y) => Len(x - cx, y - cy) - r - points * Math.Cos(Math.Atan2(y - cy, x - cx) * 5 + Math.PI / 2), cx - r - points, cy - r - points, cx + r + points, cy + r + points);

    /// <summary>The parts of a hat, back to front. x = to the front of the cat, y = down, (0, 0) = between the ears.</summary>
    static Part[] SmoothHat(string hat, Rgb acc)
    {
        Func<double, double, Rgb> Plain(Rgb c) => (_, _) => c;
        // Ribs of knitted wool.
        Func<double, double, Rgb> Ribs(Rgb c, double step) => (x, _) => c.Dark(.16 * (1 - Math.Abs(Math.Sin(x * Math.PI / step))));
        switch (hat)
        {
            case "santa":
                return
                [
                    new(Above(.6, Bend(new(.2, -1.2, 5), new(.9, -3.8, 4.1), new(.3, -6.2, 3), new(-2.4, -7.5, 2.2), new(-5, -6.6, 1.6), new(-6.7, -4.9, 1.1))), 3.4, Plain(acc)),
                    new(Fluff(-7.3, -3.6, 1.9), 1.9, Plain(Cream), 0, false),
                    new(Bend(new(-5.7, .9, 1.7), new(-2.9, .1, 1.8), new(0, -.2, 1.8), new(2.9, .1, 1.8), new(5.7, .9, 1.7)), 1.7, Plain(Cream), 0),
                ];
            case "beanie":
                return
                [
                    new(Fluff(0, -9, 2.3), 2.3, Plain(Cream), 0, false),
                    new(Above(.6, Rope(new(-1.3, -2.2, 5.4), new(0, -2.8, 5.5), new(1.3, -2.2, 5.4))), 4.6, Ribs(acc, 2.2), .05),
                    new(Bend(new(-5.4, .7, 1.9), new(-2.7, 0, 2), new(0, -.2, 2), new(2.7, 0, 2), new(5.4, .7, 1.9)), 1.9, Ribs(acc.Light(.3), 1.5), .05),
                ];
            case "antlers":
            {
                Part Horn(int s) => new(Either(
                    Rope(new(1.7 * s, -.6, .85), new(2.9 * s, -3.9, .85), new(5.3 * s, -6.1, .8), new(6.6 * s, -9.4, .55)),
                    Rope(new(2.8 * s, -3.6, .75), new(1.7 * s, -7.2, .5)),
                    Rope(new(5 * s, -5.8, .7), new(8.3 * s, -7.1, .5))), .9, Plain(Brown), .1, false);
                return
                [
                    Horn(-1), Horn(1),
                    new(Rope(new(-5.3, .8, 1.1), new(-2.6, 0, 1.15), new(0, -.3, 1.2), new(2.6, 0, 1.15), new(5.3, .8, 1.1)), 1.1, Plain(acc), .25),
                ];
            }
            case "party":
                return
                [
                    new(Poly(.5, (-4.7, .8), (4.7, .8), (0, -10.6)), 3.4, (x, y) => (int)Math.Floor((x * .55 + y + 60) / 1.9) % 2 == 0 ? Cream : acc, .3),
                    new(Rope(new(-5, 1, .95), new(-2.5, 1.5, .95), new(0, 1.7, .95), new(2.5, 1.5, .95), new(5, 1, .95)), .9, Plain(Gold), .5),
                    new(Star(0, -11.6, 1.5, .65), 1, Plain(Gold), .6, false),
                ];
            case "crown":
                return
                [
                    new(Poly(.45, (-5.6, 1.4), (-6.3, -4), (-3.2, -1.7), (0, -5), (3.2, -1.7), (6.3, -4), (5.6, 1.4)), 1.1, Plain(Gold), 1),
                    new(Either(Circle(-6.4, -4.7, 1), Circle(0, -5.8, 1.1), Circle(6.4, -4.7, 1)), 1, Plain(Gold), 1, false),
                    new(Circle(0, -.7, 1.15), 1.1, Plain(acc), 1, false),
                    new(Either(Circle(-3.7, -.1, .75), Circle(3.7, -.1, .75)), .7, Plain(acc.Light(.55)), 1, false),
                ];
            case "bow":
                return
                [
                    new(Either(Rope(new(-4.6, .8, 1), new(-6.6, 4, .8)), Rope(new(-3.4, .8, 1), new(-1.6, 4.1, .8))), .9, Plain(acc.Dark(.12)), .25),
                    new(Poly(1, (-4.6, -.5), (-8.2, -3), (-8.7, 0), (-8.2, 2.4)), 1.8, Plain(acc), .3),
                    new(Poly(1, (-3.4, -.5), (.2, -3), (.7, 0), (.2, 2.4)), 1.8, Plain(acc), .3),
                    new(Circle(-4, -.4, 1.6), 1.5, Plain(acc.Light(.1)), .35),
                ];
            case "flower":
            {
                var petals = Enumerable.Range(0, 5).Select(i => (i * 72 - 90) * Math.PI / 180).Select(a => Circle(-3 + Math.Cos(a) * 3, -.4 + Math.Sin(a) * 3, 2.3)).ToArray();
                return [.. petals.Select((q, i) => new Part(q, 1.9, Plain(acc.Light(i % 2 * .08)), .15)), new(Circle(-3, -.4, 1.9), 1.7, Plain(Gold), .2)];
            }
            default: return [];
        }
    }

    // ------------------------------------------------------------------ light

    /// <summary>
    /// Paints the parts onto a frame. (cx, cy) = where their (0, 0) goes in cell pixels, k = cell pixels per unit, turned by angle.
    /// Seen = how much of a cell pixel is not hidden behind something (0..1), null = all of it.
    /// </summary>
    static void Light(ModelPack pack, uint[] px, IReadOnlyList<Part> parts, double cx, double cy, double k, double angle, Func<double, double, double>? seen = null)
    {
        int w = pack.CellW, h = px.Length / w;
        double cs = Math.Cos(angle), sn = Math.Sin(angle);
        // Light from above and a little from behind the cat, as on the cat itself.
        const double Lx = -.33, Ly = -.76, Lz = .56, Hx = -.187, Hy = -.430, Hz = .883;
        (double X, double Y) Local(int x, int y)
        {
            double dx = (x + .5 - cx) / k, dy = (y + .5 - cy) / k;
            return ((dx * cs + dy * sn) * pack.Faces, -dx * sn + dy * cs);
        }
        foreach (var p in parts)
        {
            // The cell pixels it can touch, its shadow included.
            var (b, dist) = (p.Shape, p.Shape.Dist);
            double x0 = w, y0 = h, x1 = 0, y1 = 0;
            foreach (var (u, v) in new[] { (b.X0 - 1, b.Y0 - 1), (b.X1 + 1, b.Y0 - 1), (b.X0 - 1, b.Y1 + 2.2), (b.X1 + 1, b.Y1 + 2.2) })
            {
                double x = cx + (u * pack.Faces * cs - v * sn) * k, y = cy + (u * pack.Faces * sn + v * cs) * k;
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
            }
            int xa = Math.Max(0, (int)x0), xb = Math.Min(w - 1, (int)x1), ya = Math.Max(0, (int)y0), yb = Math.Min(h - 1, (int)y1);
            double Height(double u, double v)
            {
                double e = -dist(u, v), r = p.Round;
                return e <= 0 ? 0 : e >= r ? r : Math.Sqrt(r * r - (r - e) * (r - e));
            }
            for (int pass = p.Shadow ? 0 : 1; pass < 2; pass++)
                for (int y = ya; y <= yb; y++)
                    for (int x = xa; x <= xb; x++)
                    {
                        int q = y * w + x;
                        var (u, v) = Local(x, y);
                        if (pass == 0)
                        {
                            // A soft shadow on what is under it.
                            if (px[q] >> 24 == 0) continue;
                            double far = dist(u, v - .9) - 1.1;
                            if (far >= 0) { x += (int)(far * k * .7); continue; }  // nothing of it before that
                            double t = Math.Min(1, -far / 1.8);
                            if (seen is not null) t *= seen(x + .5, y + .5);
                            if (t > 0) px[q] = Px.Scale(px[q], 1 - .3 * t * t * (3 - 2 * t));
                            continue;
                        }
                        double d = dist(u, v), cover = Math.Clamp(.5 - d * k, 0, 1);
                        if (cover <= 0) { x += (int)Math.Max(0, (d * k - 1) * .7); continue; }
                        if (seen is not null) cover *= seen(x + .5, y + .5);
                        if (cover <= 0) continue;
                        const double E = .22;
                        double gu = 0, gv = 0;
                        if (d > -p.Round - E)
                        {
                            gu = (Height(u - E, v) - Height(u + E, v)) / (2 * E);
                            gv = (Height(u, v - E) - Height(u, v + E)) / (2 * E);
                        }
                        double nx = gu * pack.Faces * cs - gv * sn, ny = gu * pack.Faces * sn + gv * cs, l = 1 / Math.Sqrt(nx * nx + ny * ny + 1);
                        double lit = Math.Clamp(((nx * Lx + ny * Ly + Lz) * l + .3) / 1.3, 0, 1), shine = Math.Pow(Math.Max(0, (nx * Hx + ny * Hy + Hz) * l), 40) * p.Gloss;
                        var c = p.Paint(u, v);
                        c = lit < .7 ? c.Dark(.5 * (.7 - lit) / .7) : c.Light(.3 * (lit - .7) / .3);
                        if (shine > .01) c = c.Mix(new Rgb(255, 255, 255), Math.Min(.8, shine));
                        px[q] = Px.Over(px[q], c, cover);
                    }
        }
    }

    static void DrawSmoothHat(ModelPack pack, uint[] px, string hat, Spot s, Rgb acc) =>
        Light(pack, px, SmoothHat(hat, acc), s.X, s.Y, pack.HatScale, s.Angle * Math.PI / 180);

    // ------------------------------------------------------------------ scarf

    /// <summary>
    /// How a smooth pack's cat is built, in hat units, measured from its frames once: Reach = from the chest round to the back of the
    /// neck (the length of its collar), Head = from between the ears down to the neck.
    /// </summary>
    internal static (double Reach, double Head) Build(ModelPack pack)
    {
        double k = pack.HatScale;
        var collar = Collar(pack);
        var head = new List<double>();
        var reach = new List<double>();
        foreach (var a in pack.Animations.Values.Where(a => !ModelPack.ClimbNames.Contains(a.Name)))
            for (int i = 0; i < a.Frames.Count; i++)
            {
                if (SpotOf(pack, a, i) is not { Neck: { } n } s) continue;
                if (a.Name is "idle" or "sit") head.Add(Len(n.X - s.X, n.Y - s.Y) / k);
                if (Back(pack, CollarSpots(pack, collar, a.Frames[i], n), n) is { } b && b.X < -2 && b.Y < -.8) reach.Add(Len(b.X, b.Y));
            }
        double h = head.Count > 0 ? Math.Clamp(head.Order().ElementAt(head.Count / 2), 12, 26) : 21;
        return (reach.Count > 5 ? Math.Clamp(reach.Order().ElementAt(reach.Count * 9 / 10), h * .35, h * .75) : h * .6, h);
    }

    static HashSet<uint> Collar(ModelPack pack) => pack.Recolor.Where(kv => ModelPack.Group(kv.Value) == "collar").Select(kv => kv.Key).ToHashSet();

    /// <summary>The pixels of the collar the artist drew that show in a frame.</summary>
    static List<(double X, double Y)> CollarSpots(ModelPack pack, HashSet<uint> collar, uint[] frame, (double X, double Y) neck)
    {
        var spots = new List<(double, double)>();
        int w = pack.CellW, r = (int)(17 * pack.HatScale);
        for (int y = Math.Max(0, (int)neck.Y - r); y < Math.Min(pack.CellH, neck.Y + r); y++)
            for (int x = Math.Max(0, (int)neck.X - r); x < Math.Min(w, neck.X + r); x++)
                if (frame[y * w + x] is var c && c >> 24 > 127 && collar.Contains(c & 0xFFFFFF)) spots.Add((x + .5, y + .5));
        return spots;
    }

    /// <summary>Where the collar ends at the back of the neck, in units from the neck point (x to the front). Null when too little of it shows.</summary>
    static (double X, double Y)? Back(ModelPack pack, List<(double X, double Y)> spots, (double X, double Y) neck)
    {
        if (spots.Count < 5) return null;
        var back = spots.OrderBy(p => p.X * pack.Faces + p.Y * .6).Take(6).ToList();
        return ((back.Average(p => p.X) - neck.X) * pack.Faces / pack.HatScale, (back.Average(p => p.Y) - neck.Y) / pack.HatScale);
    }

    /// <summary>
    /// The scarf lies on the collar: from its end at the back of the neck round to the chest. What is behind the head stays hidden.
    /// </summary>
    static void DrawSmoothScarf(ModelPack pack, SpriteAnimation a, int i, uint[] original, uint[] px, Spot s, Rgb acc)
    {
        int w = pack.CellW, f = pack.Faces;
        double k = pack.HatScale, an = s.Angle * Math.PI / 180, cs = Math.Cos(an), sn = Math.Sin(an);
        var (reach, tall) = pack.Build;
        double big = tall / 21, neck = reach / 12.6, thick = Math.Sqrt(Math.Min(1.1, neck));   // compared with the cat it was designed on
        var (nx, ny) = s.Neck ?? (s.X - sn * tall * k, s.Y + cs * tall * k);
        // The back end of the collar tells how the neck leans. Where fur or the head hides it, it leans as much as the head.
        var spots = CollarSpots(pack, Collar(pack), original, (nx, ny));
        double lie = 28 * Math.PI / 180 + (s.NeckAngle ?? s.Angle) * Math.PI / 180 * f, bx = -Math.Cos(lie) * reach, by = -Math.Sin(lie) * reach;
        if (Back(pack, spots, (nx, ny)) is { } end && end is { X: < -1.5, Y: < -.8 } && Len(end.X, end.Y) is var l && l > reach * .6)
        {
            double g = Math.Clamp(l, reach * .85, reach * 1.08) / l;
            (bx, by) = (end.X * g, end.Y * g);
        }
        // A curve from there, sagging, to the front of the chest.
        double fx = 3 * neck, fy = -.3 + by * .06, sx = 0, sy = 0;
        (double X, double Y) C(double t)
        {
            double m = 1 - t, p1x = bx + 1.2 * neck - by * .036, p1y = by + 4.6 * neck, p2x = -1.8 * neck, p2y = bx * -.18 + 1.6 * neck;
            return (sx + m * m * m * bx + 3 * m * m * t * p1x + 3 * m * t * t * p2x + t * t * t * fx, sy + m * m * m * by + 3 * m * m * t * p1y + 3 * m * t * t * p2y + t * t * t * fy);
        }
        // The head: a scarf goes under the chin, not over the face.
        double ox = s.X - sn * .486 * tall * k, oy = s.Y + cs * .486 * tall * k;
        double Seen(double x, double y)
        {
            double dx = x - ox, dy = y - oy, u = (dx * cs + dy * sn) / (.538 * tall * k), v = (-dx * sn + dy * cs) / (.42 * tall * k);
            return Math.Clamp((Len(u, v) - 1) * .21 * tall * k + .5, 0, 1);
        }
        // A head right in front of the neck (going down to the bowl) hides the collar, but a thick scarf still looks out behind it.
        double Out() => Enumerable.Range(0, 7).Select(q => C(.05 + q * .06)).Average(p => Seen(nx + p.X * f * k, ny + p.Y * k));
        for (int step = 0; step < 12 && Out() < .45; step++)
        {
            var (mx, my) = C(.2);
            double ax = mx - (ox - nx) * f / k, ay = my - (oy - ny) / k, al = Math.Max(1, Len(ax, ay));
            sx += ax / al * .4; sy += ay / al * .4;
        }
        var ring = Enumerable.Range(0, 13).Select(q => C(q / 12.0)).Select((p, q) => new Knot(p.X, p.Y + .35, thick * (1.75 + .25 * Math.Sin(q * Math.PI / 12)))).ToArray();
        Rgb Knit(double x, double y)
        {
            int best = 0; double bd = double.MaxValue;
            for (int q = 0; q < ring.Length; q++) { double d = Len(x - ring[q].X, y - ring[q].Y); if (d < bd) { bd = d; best = q; } }
            return acc.Dark(.12 * (1 - Math.Abs(Math.Sin((x * .8 + y * .6) * 1.7 + best * .1))));
        }
        var parts = new List<Part>();
        // The knot with its hanging end sits where the scarf shows, as near the chest as it can.
        double at = .66;
        bool Shows(double t) { var (x, y) = C(t); return Seen(nx + x * f * k, ny + (y + thick) * k) > .5; }
        while (at > .1 && !Shows(at)) at -= .04;
        if (at > .1)
        {
            var (hx, hy) = C(at);
            double lean = a.Name is "run" or "jump" ? -.75 : a.Name == "walk" ? -.22 + Math.Sin(i * 2 * Math.PI / Math.Max(1, a.Frames.Count)) * .12 : -.08;
            double top = hy + .6, low = Math.Min(top + .4 + 7.2 * big, (pack.AnchorY - 2 - ny) / k - .8), len = low - top;
            double Ex(double t) => hx + lean * t;
            if (len > 1.9 * big)
            {
                for (int c = 0; c < 4; c++) parts.Add(new(Rope(new(Ex(len) + (-1.65 + c * 1.1) * big, low - .3, .42 * big), new(Ex(len) + (-1.7 + c * 1.13) * big + lean * .8, low + .9 * big, .32 * big)), .4, (_, _) => acc.Dark(.1), 0, false));
                parts.Add(new(Poly(.35, (Ex(0) - 1.3 * big, top), (Ex(0) + 1.3 * big, top), (Ex(len) + 1.75 * big, low), (Ex(len) - 1.75 * big, low)), 1,
                    (_, y) => (low - y) / big is > .9 and < 1.9 or > 2.6 and < 3.2 ? Cream : acc, .05));
            }
            parts.Add(new(Rope(ring), 1.75 * thick, Knit, .05));
            parts.Add(new(Circle(hx, hy + .5, 1.7 * thick), 1.6 * thick, (_, _) => acc.Light(.06), .05));
        }
        else parts.Add(new(Rope(ring), 1.75 * thick, Knit, .05));
        // Collar that still looks out turns into scarf.
        foreach (var (x, y) in spots) { int q = (int)y * w + (int)x; px[q] = acc.Dark(.18).Pack(); }
        Light(pack, px, parts, nx, ny, k, 0, Seen);
    }
}
