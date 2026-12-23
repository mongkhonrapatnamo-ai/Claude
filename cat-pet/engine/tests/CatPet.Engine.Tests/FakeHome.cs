using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>A made-up home screen of a phone: a wallpaper, icons in a grid with words below them, bars, and a dock.</summary>
public sealed class FakeHome
{
    public readonly int W, H;
    /// <summary>The wallpaper alone, and what the phone shows in front of it (premultiplied).</summary>
    public readonly uint[] Back, Front;
    public readonly List<(RectD Box, bool Framed)> Icons = [];
    public readonly List<RectD> Bars = [];
    /// <summary>Pixels for each dp.</summary>
    public readonly double S;
    readonly Random _r;

    public FakeHome(int seed, int cols = 4, int w = 540, int h = 1170, bool busy = true, uint[]? wallpaper = null)
    {
        _r = new Random(seed); W = w; H = h; S = w / 411.0;
        Back = wallpaper ?? new uint[w * h]; Front = new uint[w * h];
        if (wallpaper is null) Paper(busy);
        var p = new Painter(Front, w, h);
        p.SetTransform(0, 0, 0, S);
        double hd = h / S, size = cols == 5 ? 52 : 58, cell = (411 - 2 * R(8, 22)) / cols, first = R(150, 175), pitch = R(100, 112);
        uint ink = busy && _r.Next(2) == 0 ? 0x30343Cu : 0xFFFFFFu;
        // The status bar.
        Word(p, 40, 18, 5, ink); Word(p, 360, 18, 4, ink);
        double X(int c) => 411 / 2.0 + (c - (cols - 1) / 2.0) * cell;
        int rows = (int)((hd - 190 - first) / pitch);
        int search = _r.Next(rows - 1), wide = rows - 1;
        for (int r = 0; r < rows; r++)
        {
            double y = first + r * pitch;
            if (r == search || r == wide)
            {
                bool all = r == wide;
                double x0 = X(0) - size / 2 - 4, x1 = (all ? X(cols - 1) : X(cols - 2)) + size / 2 + 4, y0 = y + R(-3, 8), y1 = y0 + (all ? 52 : 70);
                p.FillPolygon(Round(x0, y0, x1, y1, all ? 26 : 22), Col(0xE6EDFBu), all ? .95 : .86);
                p.FillCircle(x0 + 26, (y0 + y1) / 2, 11, Col(0xE8504Au)); Word(p, x0 + 90, (y0 + y1) / 2, 8, 0x404858u);
                Bars.Add(Px(new RectD(x0, y0, x1, y1)));
                if (all) continue;
                Icon(p, X(cols - 1), y, size, true); Word(p, X(cols - 1), y + size + 16, 5, ink);
                continue;
            }
            for (int c = 0; c < cols; c++)
            {
                if (_r.NextDouble() < .16) continue;
                Icon(p, X(c), y, size, _r.NextDouble() < .8);
                Word(p, X(c), y + size + 16, _r.Next(4, 9), ink);
            }
        }
        int dock = _r.Next(4, 6);
        double dy = hd - 48 - 88, dc = Math.Min(411.0 / dock, 80);
        for (int c = 0; c < dock; c++) Icon(p, 411 / 2.0 + (c - (dock - 1) / 2.0) * dc, dy, size, c != 1);
        // The three buttons.
        p.LineWidth = 2;
        for (int i = -1; i <= 1; i++) p.StrokeLine(92 + i * 6, hd - 31, 92 + i * 6, hd - 17, Col(ink));
        p.StrokeArc(205, hd - 24, 8, 0, 6.28, Col(ink)); p.StrokePolyline([(324, hd - 32), (316, hd - 24), (324, hd - 16)], Col(ink));
    }

    double R(double a, double b) => a + (b - a) * _r.NextDouble();
    static Rgb Col(uint c) => new(c >> 16 & 255, c >> 8 & 255, c & 255);
    Rgb Any() => new(_r.Next(30, 250), _r.Next(30, 250), _r.Next(30, 250));
    RectD Px(RectD d) => new(d.X0 * S, d.Y0 * S, d.X1 * S, d.Y1 * S);

    /// <summary>Everything together, as a screenshot shows it.</summary>
    public uint[] Shot()
    {
        var px = new uint[W * H];
        for (int i = 0; i < px.Length; i++)
        {
            uint b = Back[i], f = Front[i], ia = 255 - (f >> 24), c = 0xFF000000;
            for (int sh = 0; sh < 24; sh += 8) c |= Math.Min(255, (f >> sh & 255) + ((b >> sh & 255) * ia + 127) / 255) << sh;
            px[i] = c;
        }
        return px;
    }

    void Paper(bool busy)
    {
        Rgb a = Any(), b = Any();
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                double t = (y + .3 * x) / (H + .3 * W), n = busy ? _r.Next(-5, 6) : 0;
                uint V(double p, double q) => (uint)Math.Clamp(p + (q - p) * t + n, 0, 255);
                Back[y * W + x] = 0xFF000000 | V(a.R, b.R) << 16 | V(a.G, b.G) << 8 | V(a.B, b.B);
            }
        if (!busy) return;
        // A drawing: patches of colour, and lines like hair and clothes.
        var p = new Painter(Back, W, H);
        for (int i = 0; i < 14; i++) p.FillEllipse(R(0, W), R(0, H), R(.05, .4) * W, R(.03, .2) * H, Any(), R(.3, 1));
        for (int i = 0; i < 26; i++)
        {
            double x = R(0, W), y = R(0, H), a0 = R(0, 6.3);
            var pts = new List<(double, double)>();
            for (int k = 0; k < 12; k++) { pts.Add((x, y)); a0 += R(-.5, .5); x += Math.Cos(a0) * W * .05; y += Math.Sin(a0) * W * .05; }
            p.LineWidth = R(1, 4); p.StrokePolyline(pts, Any());
        }
    }

    static List<(double X, double Y)> Round(double x0, double y0, double x1, double y1, double r)
    {
        var pts = new List<(double, double)>();
        pts.AddRange(Painter.ArcPoints(x1 - r, y0 + r, r, -Math.PI / 2, 0, 8)); pts.AddRange(Painter.ArcPoints(x1 - r, y1 - r, r, 0, Math.PI / 2, 8));
        pts.AddRange(Painter.ArcPoints(x0 + r, y1 - r, r, Math.PI / 2, Math.PI, 8)); pts.AddRange(Painter.ArcPoints(x0 + r, y0 + r, r, Math.PI, Math.PI * 1.5, 8));
        return pts;
    }

    void Icon(Painter p, double cx, double y, double s, bool framed)
    {
        double x0 = cx - s / 2;
        Icons.Add((Px(new RectD(x0, y, x0 + s, y + s)), framed));
        if (framed)
        {
            p.FillPolygon(Round(x0, y, x0 + s, y + s, s * R(.24, .36)), Any());
            var g = Any();
            switch (_r.Next(3))
            {
                case 0: p.FillCircle(cx, y + s / 2, s * R(.18, .3), g); break;
                case 1: p.FillPolygon([(cx - s * .16, y + s * .28), (cx + s * .22, y + s * .5), (cx - s * .16, y + s * .72)], g); break;
                default: p.FillPolygon(Round(cx - s * .24, y + s * .28, cx + s * .24, y + s * .7, 5), g); break;
            }
            return;
        }
        // A drawing without a frame, like the stickers of some themes.
        var c = Any(); var d = Any();
        p.FillEllipse(cx - s * .05, y + s * .5, s * .34, s * .4, c); p.FillCircle(cx + s * .22, y + s * .68, s * .22, d);
        p.LineWidth = 2; p.StrokeArc(cx - s * .05, y + s * .5, s * .36, 0, 6.28, new Rgb(60, 70, 120)); p.StrokeLine(cx - s * .2, y + s * .4, cx + s * .1, y + s * .4, d);
    }

    void Word(Painter p, double cx, double cy, int letters, uint ink)
    {
        p.LineWidth = 1.25;
        double x = cx - letters * 3.3;
        for (int i = 0; i < letters; i++, x += 6.6)
        {
            p.StrokeLine(x, cy - 4, x, cy + 4, Col(ink));
            if (i % 3 != 1) p.StrokeLine(x + 3.6, cy - (i % 2 == 0 ? 4 : 1), x + 3.6, cy + 4, Col(ink));
            p.StrokeLine(x, cy + (i % 2 == 0 ? -4 : 0), x + 3.6, cy + (i % 2 == 0 ? -4 : 0), Col(ink));
        }
    }
}
