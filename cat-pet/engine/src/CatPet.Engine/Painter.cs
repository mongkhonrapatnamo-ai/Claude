namespace CatPet.Engine;

/// <summary>
/// Small anti-aliased vector painter for premultiplied 0xAARRGGBB buffers.
/// Shapes are given in local units; a similarity transform (translate, rotate, uniform scale) maps them to
/// buffer pixels, like a canvas 2D context with y pointing down. Coverage comes from an approximate signed
/// distance, filtered over one pixel.
/// </summary>
public sealed class Painter
{
    readonly uint[] _px;
    readonly int _w, _h;
    double _tx, _ty, _cos = 1, _sin, _scale = 1;

    /// <summary>Optional clip: only paint where local y is at least this value.</summary>
    public double? ClipMinY { get; set; }

    /// <summary>Line width for strokes, in local units.</summary>
    public double LineWidth { get; set; } = 1;

    public Painter(uint[] pixels, int width, int height)
    {
        _px = pixels; _w = width; _h = height;
    }

    /// <summary>Sets the transform: local (x, y) → (tx, ty) + scale · R(angle) · (x, y), angle as in canvas rotate().</summary>
    public void SetTransform(double tx, double ty, double angle, double scale)
    {
        _tx = tx; _ty = ty; _cos = Math.Cos(angle); _sin = Math.Sin(angle); _scale = scale;
    }

    (double X, double Y) ToDev(double x, double y) =>
        (_tx + _scale * (x * _cos - y * _sin), _ty + _scale * (x * _sin + y * _cos));

    (double X, double Y) ToLocal(double dx, double dy)
    {
        dx -= _tx; dy -= _ty;
        return ((dx * _cos + dy * _sin) / _scale, (-dx * _sin + dy * _cos) / _scale);
    }

    delegate double Sdf(double x, double y);

    /// <summary>Core loop: for every pixel near the local box, blend colour(x, y) with coverage from sdf.</summary>
    void Fill(double x0, double y0, double x1, double y1, Sdf sdf, Func<double, double, Rgb> color, double alpha)
    {
        if (alpha <= 0 || !double.IsFinite(x0 + y0 + x1 + y1)) return;
        double pad = 1.5 / _scale;
        x0 -= pad; y0 -= pad; x1 += pad; y1 += pad;
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var (cx, cy) in new[] { (x0, y0), (x1, y0), (x0, y1), (x1, y1) })
        {
            var (dx, dy) = ToDev(cx, cy);
            minX = Math.Min(minX, dx); maxX = Math.Max(maxX, dx); minY = Math.Min(minY, dy); maxY = Math.Max(maxY, dy);
        }
        int i0 = Math.Max(0, (int)Math.Floor(minX)), i1 = Math.Min(_w - 1, (int)Math.Ceiling(maxX));
        int j0 = Math.Max(0, (int)Math.Floor(minY)), j1 = Math.Min(_h - 1, (int)Math.Ceiling(maxY));
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                var (lx, ly) = ToLocal(i + .5, j + .5);
                double cov = M.Clamp(.5 - sdf(lx, ly) * _scale, 0, 1);
                if (ClipMinY is double cy) cov *= M.Clamp(.5 + (ly - cy) * _scale, 0, 1);
                if (cov <= 0) continue;
                int k = j * _w + i;
                _px[k] = Px.Over(_px[k], color(lx, ly), alpha * cov);
            }
    }

    static Func<double, double, Rgb> Solid(Rgb c) => (_, _) => c;

    public void FillEllipse(double cx, double cy, double rx, double ry, Rgb color, double alpha = 1) =>
        FillEllipse(cx, cy, rx, ry, Solid(color), alpha);

    public void FillEllipse(double cx, double cy, double rx, double ry, Func<double, double, Rgb> color, double alpha = 1)
    {
        if (rx <= 0 || ry <= 0) return;
        Fill(cx - rx, cy - ry, cx + rx, cy + ry, (x, y) =>
        {
            double u = (x - cx) / rx, v = (y - cy) / ry, f = u * u + v * v - 1;
            double gx = 2 * u / rx, gy = 2 * v / ry, g = Math.Sqrt(gx * gx + gy * gy);
            return g < 1e-9 ? -Math.Min(rx, ry) : f / g;
        }, color, alpha);
    }

    public void FillCircle(double cx, double cy, double r, Rgb color, double alpha = 1) =>
        Fill(cx - r, cy - r, cx + r, cy + r, (x, y) => Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r, Solid(color), alpha);

    /// <summary>Radial fill: colour/alpha from a function of the distance ratio (0 centre .. 1 edge).</summary>
    public void FillRadial(double cx, double cy, double r, Func<double, (Rgb C, double A)> stop)
    {
        var (a, b) = ToDev(cx, cy);
        double rd = r * _scale;
        int i0 = Math.Max(0, (int)Math.Floor(a - rd - 1)), i1 = Math.Min(_w - 1, (int)Math.Ceiling(a + rd + 1));
        int j0 = Math.Max(0, (int)Math.Floor(b - rd - 1)), j1 = Math.Min(_h - 1, (int)Math.Ceiling(b + rd + 1));
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                double d = Math.Sqrt((i + .5 - a) * (i + .5 - a) + (j + .5 - b) * (j + .5 - b)) / rd;
                if (d >= 1) continue;
                var (c, al) = stop(d);
                int k = j * _w + i;
                _px[k] = Px.Over(_px[k], c, al);
            }
    }

    public void FillPolygon(IReadOnlyList<(double X, double Y)> pts, Rgb color, double alpha = 1) =>
        FillPolygon(pts, Solid(color), alpha);

    /// <summary>Fill a simple polygon (even-odd), with distance to the edges for anti-aliasing.</summary>
    public void FillPolygon(IReadOnlyList<(double X, double Y)> pts, Func<double, double, Rgb> color, double alpha = 1)
    {
        if (pts.Count < 3) return;
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var (x, y) in pts) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        Fill(x0, y0, x1, y1, (x, y) =>
        {
            double best = double.MaxValue;
            bool inside = false;
            for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
            {
                var (ax, ay) = pts[j];
                var (bx, by) = pts[i];
                best = Math.Min(best, SegDist(x, y, ax, ay, bx, by));
                if ((by > y) != (ay > y) && x < (ax - bx) * (y - by) / (ay - by) + bx) inside = !inside;
            }
            return inside ? -best : best;
        }, color, alpha);
    }

    public void FillTriangle(double ax, double ay, double bx, double by, double cx, double cy, Rgb color, double alpha = 1) =>
        FillPolygon([(ax, ay), (bx, by), (cx, cy)], color, alpha);

    /// <summary>Stroke an open polyline with round caps and joins.</summary>
    public void StrokePolyline(IReadOnlyList<(double X, double Y)> pts, Rgb color, double alpha = 1)
    {
        if (pts.Count < 2) return;
        double hw = LineWidth / 2;
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var (x, y) in pts) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        Fill(x0 - hw, y0 - hw, x1 + hw, y1 + hw, (x, y) =>
        {
            double best = double.MaxValue;
            for (int i = 1; i < pts.Count; i++)
                best = Math.Min(best, SegDist(x, y, pts[i - 1].X, pts[i - 1].Y, pts[i].X, pts[i].Y));
            return best - hw;
        }, Solid(color), alpha);
    }

    public void StrokeLine(double ax, double ay, double bx, double by, Rgb color, double alpha = 1) =>
        StrokePolyline([(ax, ay), (bx, by)], color, alpha);

    /// <summary>Arc from angle a0 to a1 (radians, increasing = clockwise on screen), like canvas arc().</summary>
    public void StrokeArc(double cx, double cy, double r, double a0, double a1, Rgb color, double alpha = 1) =>
        StrokePolyline(ArcPoints(cx, cy, r, a0, a1), color, alpha);

    public static List<(double X, double Y)> ArcPoints(double cx, double cy, double r, double a0, double a1, int n = 16)
    {
        var pts = new List<(double, double)>(n + 1);
        for (int i = 0; i <= n; i++)
        {
            double a = a0 + (a1 - a0) * i / n;
            pts.Add((cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
        }
        return pts;
    }

    public static List<(double X, double Y)> Quad(double x0, double y0, double cx, double cy, double x1, double y1, int n = 10)
    {
        var pts = new List<(double, double)>(n + 1);
        for (int i = 0; i <= n; i++)
        {
            double t = (double)i / n, u = 1 - t;
            pts.Add((u * u * x0 + 2 * u * t * cx + t * t * x1, u * u * y0 + 2 * u * t * cy + t * t * y1));
        }
        return pts;
    }

    public static List<(double X, double Y)> Cubic(double x0, double y0, double c1x, double c1y, double c2x, double c2y, double x1, double y1, int n = 14)
    {
        var pts = new List<(double, double)>(n + 1);
        for (int i = 0; i <= n; i++)
        {
            double t = (double)i / n, u = 1 - t;
            pts.Add((u * u * u * x0 + 3 * u * u * t * c1x + 3 * u * t * t * c2x + t * t * t * x1,
                     u * u * u * y0 + 3 * u * u * t * c1y + 3 * u * t * t * c2y + t * t * t * y1));
        }
        return pts;
    }

    static double SegDist(double px, double py, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
        double t = l2 > 0 ? M.Clamp(((px - ax) * dx + (py - ay) * dy) / l2, 0, 1) : 0;
        double qx = ax + t * dx - px, qy = ay + t * dy - py;
        return Math.Sqrt(qx * qx + qy * qy);
    }
}
