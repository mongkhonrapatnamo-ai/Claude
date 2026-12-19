namespace CatPet.Engine;

/// <summary>
/// A small premultiplied image for a prop or effect. Draw it so that pixel (<see cref="AnchorX"/>, <see cref="AnchorY"/>)
/// lands on the item's world point (times the device scale).
/// </summary>
public sealed class Sprite
{
    public required uint[] Pixels { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public double AnchorX { get; init; }
    public double AnchorY { get; init; }

    /// <summary>Top-left in device pixels for an item at world (x, y).</summary>
    public (int X, int Y) DevicePosition(double x, double y, double deviceScale) =>
        (M.Round(x * deviceScale - AnchorX), M.Round(y * deviceScale - AnchorY));
}

/// <summary>Draws the bowl, yarn, laser dot and particles like the prototype, for hosts that want ready-made images.</summary>
public static class Sprites
{
    static Sprite Make(double x0, double y0, double x1, double y1, double ds, Action<Painter> draw)
    {
        if (!(ds > 0)) ds = 1;
        int w = Math.Max(1, (int)Math.Ceiling((x1 - x0) * ds)), h = Math.Max(1, (int)Math.Ceiling((y1 - y0) * ds));
        var px = new uint[w * h];
        var p = new Painter(px, w, h);
        p.SetTransform(-x0 * ds, -y0 * ds, 0, ds);
        draw(p);
        return new Sprite { Pixels = px, Width = w, Height = h, AnchorX = -x0 * ds, AnchorY = -y0 * ds };
    }

    static readonly Rgb Kibble = Rgb.Parse("#9a5b2e"), BowlC = Rgb.Parse("#ff7a2f"), Rim = Rgb.Parse("#ffa266"),
        YarnC = Rgb.Parse("#e8505b"), YarnLine = Rgb.Parse("#ffb3b9"), YarnTail = Rgb.Parse("#d23f4a"),
        HeartC = Rgb.Parse("#ff5f7e"), NoteC = Rgb.Parse("#ff7a2f"), ZC = Rgb.Parse("#5b6cff"), DustC = new(160, 150, 140);

    /// <summary>The bowl. Anchor = bowl X on the ground line.</summary>
    public static Sprite Bowl(double food, double deviceScale = 1) => Make(-26, -22, 26, 6, deviceScale, p =>
    {
        p.FillEllipse(0, -1, 24, 4, new Rgb(0, 0, 0), .16);
        if (food > 0)
        {
            int n = (int)Math.Ceiling(10 * Math.Min(1, food));
            for (int i = 0; i < n; i++)
            {
                double a = i * 2.4;
                p.FillCircle(Math.Cos(a) * (3 + i % 4 * 3.4), -15 + Math.Sin(a) * 2, 3, Kibble);
            }
        }
        p.FillPolygon([(-22, -14), (22, -14), (16, -1), (-16, -1)], BowlC);
        p.FillPolygon([(-22, -15), (22, -15), (22, -12), (-22, -12)], Rim);
    });

    /// <summary>The yarn ball with its loose thread. Anchor = ball centre.</summary>
    public static Sprite Yarn(Yarn y, double deviceScale = 1) => Yarn(y.R, y.Angle, y.Vx, deviceScale);

    public static Sprite Yarn(double r, double angle, double vx, double deviceScale = 1) => Make(-64, -r - 3, r + 3, r + 6, deviceScale, p =>
    {
        p.LineWidth = 1.5;
        p.StrokePolyline(Painter.Quad(0, r * .6, -10 - vx * .05, r + 3, -26 - vx * .08, r - 1), YarnTail);
        p.FillCircle(0, 0, r, YarnC);
        p.LineWidth = 1.3;
        for (int i = -1; i <= 1; i++)
        {
            double rot = angle + i * .8, ex = r * .85, ey = r * (.3 + .25 * Math.Abs(i));
            var pts = new List<(double, double)>(33);
            for (int k = 0; k <= 32; k++)
            {
                double a = k * Math.PI * 2 / 32, lx = Math.Cos(a) * ex, ly = Math.Sin(a) * ey;
                pts.Add((lx * Math.Cos(rot) - ly * Math.Sin(rot), lx * Math.Sin(rot) + ly * Math.Cos(rot)));
            }
            p.StrokePolyline(pts, YarnLine);
        }
    });

    /// <summary>The laser dot. Anchor = centre.</summary>
    public static Sprite LaserDot(double deviceScale = 1) => Make(-12, -12, 12, 12, deviceScale, p =>
        p.FillRadial(0, 0, 11, d => d < .35
            ? (new Rgb(255, M.Lerp(50, 40, d / .35), M.Lerp(50, 40, d / .35)), M.Lerp(1, .85, d / .35))
            : (new Rgb(255, 40, 40), M.Lerp(.85, 0, (d - .35) / .65))));

    /// <summary>A particle at its current age and alpha. Anchor = the particle's world point.</summary>
    public static Sprite Particle(Particle q, double deviceScale = 1)
    {
        double a = q.Alpha;
        switch (q.Kind)
        {
            case ParticleKind.Heart:
            {
                double s = 6 * q.Size;
                return Make(-s * 1.2, -s * 1.2, s * 1.2, s * .5, deviceScale, p =>
                {
                    var pts = Painter.Cubic(0, s * .35, -s * 1.1, -s * .4, -s * .45, -s * 1.15, 0, -s * .5);
                    pts.AddRange(Painter.Cubic(0, -s * .5, s * .45, -s * 1.15, s * 1.1, -s * .4, 0, s * .35).Skip(1));
                    p.FillPolygon(pts, HeartC, a);
                });
            }
            case ParticleKind.Note:
                return Make(-1, -15, 12, 2, deviceScale, p =>
                {
                    p.FillPolygon(Ellipse(3, -2.4, 3.2, 2.3, -.35), NoteC, a);
                    p.LineWidth = 1.6;
                    p.StrokeLine(5.9, -3.2, 5.9, -13.5, NoteC, a);
                    p.StrokePolyline(Painter.Quad(5.9, -13.5, 7, -10, 10, -8.5), NoteC, a);
                });
            case ParticleKind.Z:
            {
                double h = (12 + (int)(q.Life * 6)) * .72, w = h * .66;
                return Make(-2, -h - 2, w + 2, 2, deviceScale, p =>
                {
                    p.LineWidth = h * .16;
                    p.StrokePolyline([(0, -h), (w, -h), (0, 0), (w, 0)], ZC, a);
                });
            }
            default:
            {
                double r = 3 * q.Size * (1 + q.Life * 2);
                return Make(-r - 1, -r - 1, r + 1, r + 1, deviceScale, p => p.FillCircle(0, 0, r, DustC, .7 * a));
            }
        }
    }

    static List<(double X, double Y)> Ellipse(double cx, double cy, double rx, double ry, double rot, int n = 24)
    {
        var pts = new List<(double, double)>(n);
        for (int k = 0; k < n; k++)
        {
            double t = k * Math.PI * 2 / n, lx = Math.Cos(t) * rx, ly = Math.Sin(t) * ry;
            pts.Add((cx + lx * Math.Cos(rot) - ly * Math.Sin(rot), cy + lx * Math.Sin(rot) + ly * Math.Cos(rot)));
        }
        return pts;
    }
}
