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

    static readonly Rgb BallRed = Rgb.Parse("#ff5a5f"), Tennis = Rgb.Parse("#cfe94b"), XmasGreen = Rgb.Parse("#2f9e5b");
    static readonly Rgb BallC = Rgb.Parse("#4f9dff"), BallStripe = Rgb.Parse("#ffd34f"), White = new(255, 255, 255),
        MouseC = Rgb.Parse("#9aa0aa"), MouseLight = Rgb.Parse("#c8ccd2"), Pink = Rgb.Parse("#ff8fa3"), Ink = Rgb.Parse("#2a2230"),
        StringC = Rgb.Parse("#6b5a4e"), Plume1 = Rgb.Parse("#ff6f91"), Plume2 = Rgb.Parse("#ffd34f"), Plume3 = Rgb.Parse("#5fc3ff");

    /// <summary>Any toy (yarn, ball, toy mouse). Anchor = the toy's centre (<see cref="Toy.X"/>, <see cref="Toy.Y"/>).</summary>
    public static Sprite Toy(Toy t, double deviceScale = 1) => t.Kind switch
    {
        ToyKind.Snowball => Snowball(t, deviceScale),
        ToyKind.Ball => Ball(t.R, t.Angle, deviceScale, t.Look),
        ToyKind.Mouse => ToyMouse(t.R, t.Facing, Math.Abs(t.Vx) > 30 ? t.X : 0, deviceScale),
        ToyKind.Bauble => Bauble(t.R, t.Look, t.Angle, deviceScale),
        _ => Yarn(t.R, t.Angle, t.Vx, deviceScale),
    };

    /// <summary>How many looks the bouncy ball has (<see cref="CatWorld.BallLook"/>, <see cref="BallNames"/>).</summary>
    public const int BallLooks = 6;

    /// <summary>The names of the ball's looks in the current <see cref="Lang"/>.</summary>
    public static string[] BallNames => Lang.IsThai
        ? ["ฟ้าแถบเหลือง", "บอลชายหาด", "ฟุตบอล", "ลายอุ้งเท้า", "ลูกเทนนิส", "คริสต์มาส"]
        : ["Blue stripe", "Beach ball", "Football", "Paw print", "Tennis ball", "Christmas"];

    /// <summary>The bouncy ball; its pattern turns as it rolls. Anchor = centre.</summary>
    public static Sprite Ball(double r, double angle, double deviceScale = 1, int look = 0) => Make(-r - 2, -r - 2, r + 2, r + 2, deviceScale, p =>
    {
        double c = Math.Cos(angle), s = Math.Sin(angle);
        (double, double) At(double x, double y) => ((x * c - y * s) * r, (x * s + y * c) * r);
        void Dot(double x, double y, double size, Rgb col) { var (dx, dy) = At(x, y); p.FillCircle(dx, dy, size * r, col); }
        // A slice of the ball from the middle to its edge.
        void Slice(double a0, double a1, Rgb col) =>
            p.FillPolygon([(0, 0), .. Enumerable.Range(0, 9).Select(i => a0 + (a1 - a0) * i / 8).Select(a => At(Math.Cos(a), Math.Sin(a)))], col);
        switch (look)
        {
            case 1:
                p.FillCircle(0, 0, r, White);
                for (int i = 0; i < 3; i++) Slice(i * Math.PI * 2 / 3, i * Math.PI * 2 / 3 + Math.PI / 3, i == 0 ? BallRed : i == 1 ? BallStripe : BallC);
                Dot(0, 0, .2, White);
                break;
            case 2:
                p.FillCircle(0, 0, r, Ink);
                p.FillCircle(0, 0, r * .92, White);
                Dot(0, 0, .34, Ink);
                for (int i = 0; i < 5; i++)
                {
                    double a = i * Math.PI * 2 / 5;
                    p.LineWidth = r * .1;
                    var (x0, y0) = At(Math.Cos(a) * .3, Math.Sin(a) * .3); var (x1, y1) = At(Math.Cos(a) * .72, Math.Sin(a) * .72);
                    p.StrokeLine(x0, y0, x1, y1, Ink);
                    Dot(Math.Cos(a) * .8, Math.Sin(a) * .8, .17, Ink);
                }
                break;
            case 3:
                p.FillCircle(0, 0, r, Pink);
                Dot(0, .22, .34, White);
                foreach (var (x, y) in new[] { (-.46, -.1), (-.17, -.4), (.17, -.4), (.46, -.1) }) Dot(x, y, .155, White);
                break;
            case 4:
                p.FillCircle(0, 0, r, Tennis);
                p.LineWidth = r * .16;
                p.StrokePolyline([.. Enumerable.Range(0, 9).Select(i => -.75 + i * .1875).Select(t => At(-.72 + .42 * (1 - t * t), t))], White);
                p.StrokePolyline([.. Enumerable.Range(0, 9).Select(i => -.75 + i * .1875).Select(t => At(.72 - .42 * (1 - t * t), t))], White);
                break;
            case 5:
                p.FillCircle(0, 0, r, BallRed);
                p.FillPolygon([.. Enumerable.Range(0, 5).Select(i => -.38 + i * .19).Select(a => At(Math.Cos(a), Math.Sin(a))), .. Enumerable.Range(0, 5).Select(i => Math.PI - .38 + i * .19).Select(a => At(Math.Cos(a), Math.Sin(a)))], XmasGreen);
                p.LineWidth = r * .12;
                foreach (double y in new[] { -.37, .37 }) { var (x0, y0) = At(-.9, y); var (x1, y1) = At(.9, y); p.StrokeLine(x0, y0, x1, y1, White); }
                foreach (double x in new[] { -.55, 0, .55 }) Dot(x, 0, .12, White);
                break;
            default:
                p.FillCircle(0, 0, r, BallC);
                p.LineWidth = r * .55;
                p.StrokeLine(-c * r * .82, -s * r * .82, c * r * .82, s * r * .82, BallStripe);
                break;
        }
        p.FillCircle(-r * .35, -r * .4, r * .22, White, .65);
    });

    /// <summary>A glass ball off the Christmas tree; its gold cap turns as it rolls. Anchor = centre.</summary>
    public static Sprite Bauble(double r, int look, double angle, double deviceScale = 1) => Make(-r - 5, -r - 5, r + 5, r + 5, deviceScale, p =>
    {
        var (main, dark, light) = BaubleC[((look % BaubleC.Length) + BaubleC.Length) % BaubleC.Length];
        double c = Math.Cos(angle), s = Math.Sin(angle);
        (double, double) At(double x, double y) => (x * c - y * s, x * s + y * c);
        p.FillPolygon([At(-r * .3, -r * 1.35), At(r * .3, -r * 1.35), At(r * .3, -r * .8), At(-r * .3, -r * .8)], CapC);
        p.FillCircle(0, 0, r, dark);
        p.FillCircle(-r * .08, -r * .1, r * .86, main);
        var (hx, hy) = (-r * .34, -r * .38);
        p.FillCircle(hx, hy, r * .3, light);
        p.FillCircle(hx - r * .05, hy - r * .05, r * .14, White);
    });

    static readonly Rgb CapC = Rgb.Parse("#ffd34f");
    static readonly (Rgb Main, Rgb Dark, Rgb Light)[] BaubleC =
        [.. FestiveShapes.BaubleColors.Select(c => (Rgb.Parse(c.Main), Rgb.Parse(c.Dark), Rgb.Parse(c.Light)))];
    static readonly Rgb SnowC = Rgb.Parse("#ffffff"), SnowEdge = Rgb.Parse("#b3c8e8"), SoftSnow = Rgb.Parse("#e4eefb");

    /// <summary>A snowman of three rolled balls in the soft look: scarf, carrot, coal and twigs. Anchor = the middle of its foot.</summary>
    static Sprite SoftSnowman(Decor d, double ds, double time)
    {
        double[] r = [d.Balls![0] * d.Pixel, d.Balls[1] * d.Pixel, d.Balls[2] * d.Pixel];
        var (a, b, h) = DecorShapes.RolledAt(r);
        double lean = d.Shake * Math.Sin(time * 13) * r[2] * .22, w = Math.Max(r[0], r[1] * 2) + 4, neck = (b + h) / 2 + (r[1] - r[2]) * .42;
        var (wool, woolDk) = WoolSoft[Math.Abs(d.Tint) % WoolSoft.Length];
        bool hat = d.Tint % 3 == 1;
        return Make(-w, -(h + r[2] * (hat ? 2.2 : 1.15) + 3), w, 3, ds, p =>
        {
            void Ball(double x, double y, double q)
            {
                p.FillCircle(x, y, q + .7, SnowEdge);
                p.FillEllipse(x, y, q, q, (u, v) =>
                {
                    double shade = M.Clamp(((u - x) * .5 + (v - y) * .8) / q * .75 + .1, 0, 1);
                    return new Rgb((int)M.Lerp(255, 206, shade), (int)M.Lerp(255, 219, shade), (int)M.Lerp(255, 243, shade));
                });
            }
            p.LineWidth = Math.Max(1.4, r[1] * .13);
            foreach (int s in new[] { -1, 1 })
            {
                double x0 = s * r[1] * .8, x1 = s * r[1] * 1.6, y0 = -b - r[1] * .1, y1 = -b - r[1] * .62;
                p.StrokeLine(x0, y0, x1, y1, Twig);
                p.StrokeLine(M.Lerp(x0, x1, .68), M.Lerp(y0, y1, .68), M.Lerp(x0, x1, .86), M.Lerp(y0, y1, .68) - r[1] * .42, Twig);
                p.StrokeLine(M.Lerp(x0, x1, .68), M.Lerp(y0, y1, .68), x1, M.Lerp(y0, y1, .68) + r[1] * .06, Twig);
            }
            Ball(0, -a, r[0]); Ball(0, -b, r[1]);
            foreach (double v in new[] { -.12, .38 }) p.FillCircle(0, -b + v * r[1], Math.Max(1, r[1] * .1), Button);
            Ball(lean, -h, r[2]);
            p.LineWidth = r[2] * .46;
            p.StrokePolyline([(r[2] * .42, -neck + r[2] * .1), (r[2] * .56, -neck + r[2] * .95)], woolDk);
            p.FillEllipse(lean * .4, -neck, r[2] * .98, r[2] * .32, wool);
            p.FillEllipse(lean * .4, -neck + r[2] * .12, r[2] * .8, r[2] * .13, woolDk, .5);
            double e = Math.Max(1, r[2] * .115), fy = -h - r[2] * .14;
            p.FillCircle(lean - r[2] * .34, fy, e, Button); p.FillCircle(lean + r[2] * .34, fy, e, Button);
            p.FillPolygon([(lean - r[2] * .05, fy + r[2] * .12), (lean + r[2] * .52, fy + r[2] * .3), (lean - r[2] * .05, fy + r[2] * .42)], CarrotSoft);
            p.LineWidth = Math.Max(.8, r[2] * .09);
            p.StrokeArc(lean, fy + r[2] * .4, r[2] * .3, .5, 2.4, Button);
            foreach (int s in new[] { -1, 1 }) p.FillEllipse(lean + s * r[2] * .58, fy + r[2] * .3, r[2] * .14, r[2] * .09, Blush, .7);
            if (!hat) return;
            double hy = -h - r[2] * .58;
            p.FillPolygon([(lean - r[2] * .72, hy), (lean - r[2] * .5, hy - r[2] * .85), (lean, hy - r[2] * 1.15), (lean + r[2] * .5, hy - r[2] * .85), (lean + r[2] * .72, hy)], wool);
            p.LineWidth = r[2] * .34; p.StrokeLine(lean - r[2] * .68, hy, lean + r[2] * .68, hy, SnowC);
            p.FillCircle(lean, hy - r[2] * 1.2, r[2] * .24, SnowC);
        });
    }

    static readonly (Rgb Main, Rgb Dark)[] WoolSoft = [(Rgb.Parse("#e8747c"), Rgb.Parse("#c9545f")), (Rgb.Parse("#58b487"), Rgb.Parse("#3f9069")), (Rgb.Parse("#6c9fe6"), Rgb.Parse("#4c7dc4"))];
    static readonly Rgb Twig = Rgb.Parse("#6b4a3a"), Button = Rgb.Parse("#4a4f63"), CarrotSoft = Rgb.Parse("#f28b3c"), Blush = Rgb.Parse("#f5a9b4");

    /// <summary>A snowball in the look of the snow it was rolled from. Anchor = centre.</summary>
    static Sprite Snowball(Toy t, double deviceScale)
    {
        if (!(deviceScale > 0)) deviceScale = 1;
        if (t.Look == (int)SnowStyle.Soft)
            return Make(-t.R - 2, -t.R - 2, t.R + 2, t.R + 2, deviceScale, p =>
            {
                p.FillCircle(0, 0, t.R + .8, SnowEdge); p.FillCircle(0, 0, t.R, SoftSnow); p.FillCircle(-t.R * .12, -t.R * .16, t.R * .8, SnowC);
                for (int i = 0; i < 3; i++) p.FillCircle(Math.Cos(t.Angle + i * 2.1) * t.R * .5, Math.Sin(t.Angle + i * 2.1) * t.R * .5, t.R * .09, SoftSnow);
            });
        var c = FestiveShapes.Snowball(t.R / t.Px, t.Angle);
        var s = c.ToSprite(t.Px * deviceScale);
        // The canvas counts from the foot; the ball from its middle.
        return new Sprite { Pixels = s.Pixels, Width = s.Width, Height = s.Height, AnchorX = s.AnchorX, AnchorY = s.AnchorY - (c.H - 2) / 2 * t.Px * deviceScale };
    }

    /// <summary>The grey toy mouse with a pink tail, facing ±1. <paramref name="wiggle"/> (any changing number) swings the tail. Anchor = centre.</summary>
    public static Sprite ToyMouse(double r, int facing, double wiggle = 0, double deviceScale = 1) => Make(-r * 2.8, -r * 1.1, r * 2.8, r + 2, deviceScale, p =>
    {
        int f = facing < 0 ? -1 : 1;
        double sw = Math.Sin(wiggle * .15) * r * .35;
        p.LineWidth = Math.Max(1.2, r * .2);
        p.StrokePolyline(Painter.Quad(-f * r * 1.1, r * .45, -f * r * 1.9, r * .9 + sw, -f * r * 2.6, r * .1 - sw), Pink);
        p.FillEllipse(0, r * .2, r * 1.25, r * .72, MouseC);
        p.FillEllipse(f * r * .95, r * .32, r * .62, r * .45, MouseC);
        p.FillCircle(f * r * .4, -r * .42, r * .4, MouseLight);
        p.FillCircle(f * r * .4, -r * .42, r * .2, Pink);
        p.FillCircle(f * r * 1.55, r * .35, r * .17, Pink);
        p.FillCircle(f * r * .98, r * .1, r * .13, Ink);
    });

    /// <summary>
    /// The feather wand: the string from the cursor to a bunch of feathers. Anchor = the cursor (<see cref="WandToy.AnchorX"/>,
    /// <see cref="WandToy.AnchorY"/>).
    /// </summary>
    public static Sprite Wand(WandToy w, double deviceScale = 1)
    {
        double fx = w.X - w.AnchorX, fy = w.Y - w.AnchorY;
        double dist = Math.Sqrt(fx * fx + fy * fy), slack = Math.Max(0, w.Length - dist);
        double ang = dist > 1 ? Math.Atan2(fy, fx) : Math.PI / 2;
        double x0 = Math.Min(0, fx) - 28, x1 = Math.Max(0, fx) + 28, y0 = Math.Min(0, fy) - 28, y1 = Math.Max(0, fy) + 28 + slack * .5;
        return Make(x0, y0, x1, y1, deviceScale, p =>
        {
            p.LineWidth = 1.5;
            p.StrokePolyline(Painter.Quad(0, 0, fx / 2, fy / 2 + slack * .5, fx, fy), StringC);
            p.FillCircle(0, 0, 2.2, StringC);
            double c = Math.Cos(ang), s = Math.Sin(ang);
            (double, double) R(double lx, double ly) => (fx + lx * c - ly * s, fy + lx * s + ly * c);
            Rgb[] cols = [Plume2, Plume1, Plume3];
            for (int i = -1; i <= 1; i++)
            {
                double spread = i * .45;
                var pts = new List<(double, double)>(16);
                for (int k = 0; k < 16; k++)
                {
                    double t = k * Math.PI * 2 / 16, lx = 12 + Math.Cos(t) * 12, ly = Math.Sin(t) * 4;
                    double rx = lx * Math.Cos(spread) - ly * Math.Sin(spread), ry = lx * Math.Sin(spread) + ly * Math.Cos(spread);
                    pts.Add(R(rx, ry));
                }
                p.FillPolygon(pts, cols[i + 1]);
            }
            var (bx, by) = R(0, 0);
            p.FillCircle(bx, by, 3, Plume1);
        });
    }

    /// <summary>A piece of furniture by itself, e.g. for a button to choose it with.</summary>
    public static Sprite Decor(DecorKind kind, double scale = 1) => DecorBack(new Decor("sample", kind, new CatWorld()), scale);

    /// <summary>How wide a piece of furniture is, at size 1.</summary>
    public static double DecorWidth(DecorKind kind) => DecorShapes.Size(kind).W * 3;

    /// <summary>
    /// Furniture behind the cats, as pixel art. Anchor = the item's foot (<see cref="Decor.X"/>, <see cref="Decor.Y"/>).
    /// <paramref name="time"/> (e.g. <see cref="CatWorld.Time"/>) swings the hanging pom-poms and the grass.
    /// </summary>
    public static Sprite DecorBack(Decor d, double deviceScale = 1, double time = 0)
    {
        var s = d is { Balls: not null, Soft: true } ? SoftSnowman(d, deviceScale > 0 ? deviceScale : 1, time) : DecorShapes.Back(d, time).ToSprite(d.Pixel * deviceScale);
        d.World?.Snow.Fit(d, s, deviceScale, front: false);
        return s;
    }

    /// <summary>
    /// The part of the furniture in front of the cat inside (the front of the box or present, the lower boughs of the Christmas
    /// tree), or null. Draw it over <see cref="Decor.Occupant"/> only, e.g. into that cat's frame with <see cref="CatFrame.Draw"/>.
    /// Same anchor and <paramref name="time"/> as <see cref="DecorBack"/>.
    /// </summary>
    public static Sprite? DecorFront(Decor d, double deviceScale = 1, double time = 0)
    {
        if (DecorShapes.Front(d, time)?.ToSprite(d.Pixel * deviceScale) is not { } s) return null;
        d.World?.Snow.Fit(d, s, deviceScale, front: true);
        return s;
    }

    /// <summary>
    /// A cable with coloured fairy lights, <paramref name="width"/> world units long and 34 high, to hang along the top of the screen,
    /// a dock or a widget. Anchor = its top left corner. Each bulb blinks by <paramref name="time"/>; redrawing it 5 times a second is enough.
    /// </summary>
    public static Sprite Lights(double width, double deviceScale = 1, double time = 0)
    {
        if (!(deviceScale > 0)) deviceScale = 1;
        double f = 2 * deviceScale;
        var (src, w, h) = FestiveShapes.Lights(Math.Max(8, (int)Math.Round(width / 2)), time);
        int dw = Math.Max(1, (int)Math.Round(w * f)), dh = Math.Max(1, (int)Math.Round(h * f));
        var px = new uint[dw * dh];
        for (int y = 0; y < dh; y++)
        {
            int sy = Math.Min(h - 1, (int)(y / f));
            for (int x = 0; x < dw; x++) px[y * dw + x] = src[sy * w + Math.Min(w - 1, (int)(x / f))];
        }
        return new Sprite { Pixels = px, Width = dw, Height = dh };
    }

    /// <summary>
    /// The snow lying on a surface. Anchor = the left end of its line (<see cref="SnowBank.X"/>, <see cref="SnowBank.Y"/>). Draw snow on
    /// windows and widgets first, then the furniture, bowl and toys, then snow on the ground, then the cats (their paws are covered in
    /// <see cref="Cat.Render"/>). The same picture comes back until <see cref="SnowBank.Version"/> changes, and its pixels are reused then.
    /// </summary>
    public static Sprite Snow(SnowBank bank, double deviceScale = 1) => bank.Sprite(deviceScale > 0 ? deviceScale : 1);

    /// <summary>Only the part of it between two places of the world, for a bank much longer than the screen. It is drawn at the same point.</summary>
    public static Sprite Snow(SnowBank bank, double deviceScale, double x0, double x1) => bank.Sprite(deviceScale > 0 ? deviceScale : 1, x0, x1);

    static readonly Dictionary<(int, int, int, int), Sprite> _flakes = [];
    static readonly string[] Star = ["..#..", "#.#.#", ".###.", "#####", ".###.", "#.#.#", "..#.."];

    /// <summary>A falling flake at full strength (fade it by <see cref="SnowFlake.Alpha"/>). Anchor = its middle. Reused between flakes.</summary>
    public static Sprite Flake(SnowFlake f, SnowStyle style = SnowStyle.Pixel, double deviceScale = 1)
    {
        if (!(deviceScale > 0)) deviceScale = 1;
        int size = (int)Math.Round(f.Size * (style == SnowStyle.Pixel ? 1 : 2));
        var key = ((int)style, size, f.Crystal ? 1 : 0, (int)Math.Round(deviceScale * 100));
        lock (_flakes)
        {
            if (_flakes.TryGetValue(key, out var old)) return old;
            if (_flakes.Count > 200) _flakes.Clear();
            Sprite s;
            if (f.Crystal && style == SnowStyle.Pixel)
            {
                double u = 1.6;
                s = Make(-u * 3, -u * 4, u * 3, u * 4, deviceScale, p =>
                {
                    for (int y = 0; y < 7; y++)
                        for (int x = 0; x < 5; x++)
                            if (Star[y][x] == '#')
                            {
                                double x0 = (x - 2.5) * u, y0 = (y - 3.5) * u;
                                p.FillPolygon([(x0, y0), (x0 + u, y0), (x0 + u, y0 + u), (x0, y0 + u)], (x + y) % 2 == 0 ? SnowC : FlakeBlue);
                            }
                });
            }
            else if (f.Crystal)
            {
                double r = size * .75;
                s = Make(-r - 1, -r - 1, r + 1, r + 1, deviceScale, p =>
                {
                    p.LineWidth = Math.Max(.7, r * .2);
                    for (int i = 0; i < 6; i++)
                    {
                        double a = i * Math.PI / 3, c = Math.Cos(a), n = Math.Sin(a);
                        p.StrokeLine(0, 0, c * r, n * r, SnowC);
                        foreach (int q in new[] { -1, 1 })
                        {
                            double b = a + q * .75;
                            p.StrokeLine(c * r * .55, n * r * .55, c * r * .55 + Math.Cos(b) * r * .34, n * r * .55 + Math.Sin(b) * r * .34, SnowC);
                        }
                    }
                });
            }
            else if (style == SnowStyle.Pixel)
            {
                double r = Math.Max(1, size) / 2.0;
                s = Make(-r - 1, -r - 1, r + 1, r + 1, deviceScale, p =>
                {
                    p.FillPolygon([(-r, -r), (r, -r), (r, r + .8), (-r, r + .8)], SnowEdge, .75);
                    p.FillPolygon([(-r, -r), (r, -r), (r, r), (-r, r)], SnowC);
                });
            }
            else
            {
                double r = size / 4.0;
                s = Make(-r * 1.7 - 1, -r * 1.7 - 1, r * 1.7 + 1, r * 1.7 + 1, deviceScale, p =>
                    p.FillRadial(0, 0, r * 1.7, d => (SnowC, d < .45 ? 1 : 1 - (d - .45) / .55)));
            }
            _flakes[key] = s;
            return s;
        }
    }

    static readonly Rgb FlakeBlue = Rgb.Parse("#dbe8fb");

    /// <summary>A preview of a kind of furniture for a menu (one decor pixel = <paramref name="pixel"/> device pixels).</summary>
    public static Sprite DecorIcon(DecorKind kind, double pixel = 1) => DecorShapes.Back(kind, 0).ToSprite(pixel);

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
            case ParticleKind.Snow:
            {
                double r = 3 * q.Size;
                return Make(-r, -r, r, r, deviceScale, p =>
                {
                    p.FillPolygon([(-r * .75, -r * .75), (r * .75, -r * .75), (r * .75, r * .75), (-r * .75, r * .75)], SnowEdge, Math.Min(1, a * 1.6));
                    p.FillPolygon([(-r * .75, -r * .75), (r * .75, -r * .75), (r * .75, r * .3), (-r * .75, r * .3)], SnowC, Math.Min(1, a * 1.6));
                });
            }
            case ParticleKind.Breath:
            {
                // Three small clouds that grow apart and get thin.
                double r = (2.2 + 4.6 * q.Life) * q.Size, far = r * .8, face = q.Vx < 0 ? -1 : 1;
                return Make(-far * 2 - r - 1, -r * 2 - 1, far * 2 + r + 1, r + 1, deviceScale, p =>
                {
                    p.FillCircle(0, 0, r, SnowC, .42 * a); p.FillCircle(face * far, -r * .5, r * .72, SnowC, .36 * a); p.FillCircle(face * far * 1.7, -r * .15, r * .45, SnowC, .3 * a);
                });
            }
            case ParticleKind.Spark:
            {
                double r = 5.5 * q.Size, k = r * .26;
                var col = q.Tint >= BaubleC.Length ? CapC : BaubleC[Math.Max(0, q.Tint)].Main;
                return Make(-r, -r, r, r, deviceScale, p =>
                {
                    p.FillPolygon([(0, -r), (k, -k), (r, 0), (k, k), (0, r), (-k, k), (-r, 0), (-k, -k)], col, Math.Min(1, a * 1.8));
                    p.FillCircle(0, 0, k * .9, White, Math.Min(1, a * 1.8));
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
