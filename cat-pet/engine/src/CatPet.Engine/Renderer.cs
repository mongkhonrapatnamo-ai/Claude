namespace CatPet.Engine;

/// <summary>
/// One rendered cat, ready to show. <see cref="Pixels"/> is premultiplied 0xAARRGGBB, row-major, <see cref="Width"/> wide
/// (the same memory layout as WPF <c>Pbgra32</c> or a 32-bit top-down DIB). The size only changes with the cat's size,
/// style or the device scale, so a host can keep one fixed-size layered window per cat and just move it.
/// The array is reused: it stays valid until the next <see cref="Cat.Render"/> of the same cat.
/// </summary>
public sealed class CatFrame
{
    public uint[] Pixels { get; internal set; } = [];
    public int Width { get; internal set; }
    public int Height { get; internal set; }
    /// <summary>Where the top-left pixel goes, in device pixels (world × device scale, rounded).</summary>
    public int DeviceLeft { get; internal set; }
    public int DeviceTop { get; internal set; }
    /// <summary>The same corner in world units.</summary>
    public double Left => DeviceLeft / DeviceScale;
    public double Top => DeviceTop / DeviceScale;
    public double DeviceScale { get; internal set; } = 1;
    /// <summary>True for the anime look (resampled smoothly), false for pixel art (hard pixel blocks).</summary>
    public bool Smooth { get; internal set; }
    /// <summary>Tight bounds of the drawn cat in world units, for hit-testing and placing bubbles.</summary>
    public RectD Box { get; internal set; }
    /// <summary>Tight bounds of the non-transparent pixels inside <see cref="Pixels"/> (inclusive); empty when X1 &lt; X0.</summary>
    public (int X0, int Y0, int X1, int Y1) Content { get; internal set; }

    /// <summary>Where the cat stands (between its paws, on the ground): the corner between pixels in the frame, and that point in world units.</summary>
    public int AnchorX { get; internal set; }
    public int AnchorY { get; internal set; }
    public double WorldX { get; internal set; }
    public double WorldY { get; internal set; }

    /// <summary>
    /// Changes whenever <see cref="Pixels"/> did. A cat that only moved, or stands still between two frames of its animation, keeps the
    /// same picture: a host that remembers this number need not copy it again.
    /// </summary>
    public int Version { get; private set; }

    /// <summary>What <see cref="Pixels"/> was made from, while nothing else has been drawn on it.</summary>
    object? _of;
    ((int, int, int, int) Bounds, double Scale, int Face) _how;

    /// <summary>Call this after writing into <see cref="Pixels"/> yourself (<see cref="Draw"/> does), so that the cat is drawn afresh next time.</summary>
    public void Touch() { _of = null; Version++; }

    /// <summary>True when the frame still holds this picture; otherwise it is remembered as the one about to be drawn.</summary>
    internal bool Holds(object? of, (int, int, int, int) bounds, double scale, int face, bool fits)
    {
        if (fits && of is not null && of == _of && _how == (bounds, scale, face)) return true;
        Version++;
        (_of, _how) = (of, (bounds, scale, face));
        return false;
    }

    /// <summary>
    /// Blends a sprite (e.g. a particle from <see cref="Sprites.Particle"/>) whose anchor is at world (x, y) into this frame.
    /// Parts outside the frame are dropped. Returns false when nothing overlapped.
    /// </summary>
    public bool Draw(Sprite s, double x, double y)
    {
        var (sx, sy) = s.DevicePosition(x, y, DeviceScale);
        sx -= DeviceLeft; sy -= DeviceTop;
        bool any = false;
        for (int j = Math.Max(0, -sy); j < s.Height && sy + j < Height; j++)
            for (int i = Math.Max(0, -sx); i < s.Width && sx + i < Width; i++)
            {
                uint c = s.Pixels[j * s.Width + i];
                uint a = c >> 24;
                if (a == 0) continue;
                int k = (sy + j) * Width + sx + i;
                uint d = Pixels[k], ia = 255 - a;
                uint Ch(int sh) => Math.Min(255u, ((c >> sh) & 255) + (((d >> sh) & 255) * ia + 127) / 255);
                Pixels[k] = (Ch(24) << 24) | (Ch(16) << 16) | (Ch(8) << 8) | Ch(0);
                any = true;
            }
        if (any) Touch();
        return any;
    }

    /// <summary>Clears what would stick out through the walls of a box: everything lower than its rim and left or right of it (world units).</summary>
    internal void CutWalls(double left, double right, double rim)
    {
        Touch();
        int y0 = Math.Max(0, (int)Math.Round(rim * DeviceScale) - DeviceTop);
        int x0 = Math.Clamp((int)Math.Round(left * DeviceScale) - DeviceLeft, 0, Width), x1 = Math.Clamp((int)Math.Round(right * DeviceScale) - DeviceLeft, 0, Width);
        for (int y = y0; y < Height; y++)
        {
            Pixels.AsSpan(y * Width, x0).Clear();
            Pixels.AsSpan(y * Width + x1, Width - x1).Clear();
        }
        if (y0 >= Height || Content.X1 < Content.X0) return;
        // The tight bounds again, for hit-testing.
        int bx0 = Width, by0 = Height, bx1 = -1, by1 = -1;
        for (int y = Content.Y0; y <= Content.Y1; y++)
            for (int x = Content.X0; x <= Content.X1; x++)
                if (Pixels[y * Width + x] >> 24 != 0) { bx0 = Math.Min(bx0, x); bx1 = Math.Max(bx1, x); by0 = Math.Min(by0, y); by1 = Math.Max(by1, y); }
        if (bx1 < bx0) return;
        Content = (bx0, by0, bx1, by1);
        Box = new RectD((DeviceLeft + bx0) / DeviceScale, (DeviceTop + by0) / DeviceScale, (DeviceLeft + bx1 + 1) / DeviceScale, (DeviceTop + by1 + 1) / DeviceScale);
    }

    /// <summary>Alpha (0..255) at a device pixel of this frame, for hosts that hit-test themselves.</summary>
    public byte AlphaAt(int x, int y) =>
        x < 0 || y < 0 || x >= Width || y >= Height ? (byte)0 : (byte)(Pixels[y * Width + x] >> 24);
}

internal static class Renderer
{
    const double PI = Math.PI, TAU = Math.PI * 2;

    public static void Draw(Raster R, CatProfile P, in Dims D, Palette pal, Pose po)
    {
        bool anime = P.IsAnime;
        R.Clear();
        uint C(int cls, double d, bool far = false)
        {
            var S = cls == 1 ? pal.S : cls == 2 ? pal.W : pal.B;
            return S[Math.Min(3, (d < -.42 ? 2 : (anime && d > .6 ? 0 : 1)) + (far ? 1 : 0))];
        }
        var dims = D;
        void Tail(byte g)
        {
            var q = po.TailPts;
            int n = q.Length - 1;
            for (int i = 0; i < n; i++)
            {
                double r = M.Lerp(dims.Tr * 1.08, dims.Tr * .78, (double)i / n);
                int ii = i;
                R.Cap(q[i], q[i + 1], r, (t, d, _) => C(Coat.Tail(P, (ii + t) / n, d), d), g);
            }
        }
        void LegOf(Leg l, byte g)
        {
            bool f = l.Far;
            R.Cap(l.J, l.K, dims.Lr * (l.Back ? 1.32 : 1.12), (t, d, _) => C(Coat.Leg(P, t * .5, d), d, f), g);
            R.Cap(l.K, l.P, dims.Lr, (t, d, _) => C(Coat.Leg(P, .5 + t * .5, d), d, f), g);
            R.Circ(l.P, dims.Lr * 1.12, (u, v) => C(Coat.Leg(P, 1, v), v, f), g);
        }

        if (!po.TailFront) Tail(Gr.Tail);
        foreach (var l in po.Legs) if (l.Far) LegOf(l, Gr.LegF);
        R.Cap(po.Hip, po.Sh, po.Rb, (t, d, len) => C(Coat.Body(P, t, d, len), d), Gr.Body);
        if (po.Haunch is { } hn) R.Circ(hn.C, hn.R,(u, v) => C(Coat.Body(P, .12, v, 10), v * .9), Gr.LegN);
        foreach (var e in po.Extra) R.Cap(e.A, e.B, e.R, (t, d, _) => C(Coat.Leg(P, .92 + t * .08, d), d), Gr.LegN);
        foreach (var l in po.Legs) if (!l.Far && !l.Top) LegOf(l, Gr.LegN);
        Ears(R, po, D, P, pal, C);
        double ct = Math.Cos(-po.Tilt), st = Math.Sin(-po.Tilt);
        R.Circ(po.Head, D.Rh, (u, v) =>
        {
            double x = u * ct - v * st, y = u * st + v * ct;
            return C(Coat.Head(P, x, y), y - (x < -.62 ? .7 : 0));
        }, Gr.Head);
        Accessories(R, po, D, P, pal);
        foreach (var l in po.Legs) if (l.Top) LegOf(l, Gr.Top);
        if (po.TailFront) Tail(Gr.TailF);
        R.Finish(pal.Outline, anime ? 3 : 1, anime ? 2 : 1);
        if (anime) AnimeFace(R, po, D, pal);
        else PixelFace(R, po, D, pal);
    }

    static void Ears(Raster R, Pose po, in Dims D, CatProfile P, Palette pal, Func<int, double, bool, uint> C)
    {
        var h = po.Head;
        double rh = D.Rh, tl = po.Tilt, tw = po.EarTw, eh = D.Eh;
        void One(double ang, bool far)
        {
            double a = ang + tl, w = .36, rr = rh * .9;
            V2 b1 = new(h.X + Math.Cos(a - w) * rr, h.Y + Math.Sin(a - w) * rr);
            V2 b2 = new(h.X + Math.Cos(a + w) * rr, h.Y + Math.Sin(a + w) * rr);
            V2 ap = new(h.X + Math.Cos(a) * (rh + eh), h.Y + Math.Sin(a) * (rh + eh));
            uint col = C(Coat.Ear(P, far), .2, far);
            R.Tri(b1, b2, ap, (_, _, _) => col, Gr.Head);
            double cx = (b1.X + b2.X + ap.X) / 3, cy = (b1.Y + b2.Y + ap.Y) / 3;
            V2 Q(V2 v) => new(cx + (v.X - cx) * .5, cy + (v.Y - cy) * .5);
            uint ic = far ? pal.EarInFar : pal.EarIn;
            R.Tri(Q(b1), Q(b2), Q(ap), (_, _, _) => ic, Gr.Head);
        }
        One(PI / 2 + .55 + tw * .45, true);
        One(PI / 2 - .42 - tw * .5, false);
    }

    static void Accessories(Raster R, Pose po, in Dims D, CatProfile P, Palette pal)
    {
        var h = po.Head; var sh = po.Sh;
        double rh = D.Rh;
        const byte g = Gr.Acc;
        double dx = h.X - sh.X, dy = h.Y - sh.Y, dl = Math.Sqrt(dx * dx + dy * dy);
        if (dl == 0) dl = 1;
        double nx = -dy / dl, ny = dx / dl, hl = D.Rb * .82;
        V2 nc = new(sh.X + dx * .42, sh.Y + dy * .42);
        V2 a = new(nc.X + nx * hl, nc.Y + ny * hl), b = new(nc.X - nx * hl, nc.Y - ny * hl);
        if (a.Y < b.Y) (a, b) = (b, a);
        if (P.Scarf)
        {
            uint sc = pal.Acc.Pack(), sd = pal.Acc.Dark(.25).Pack();
            R.Cap(a, b, 1.25, (_, d, _) => d < -.3 ? sd : sc, g);
            R.Cap(b, new V2(b.X - 2.2, b.Y - 2.6), 1, (t, _, _) => t > .8 ? sd : sc, g);
        }
        else if (P.CollarOn)
        {
            uint cc = pal.Col.Pack(), cd = pal.Col.Dark(.25).Pack();
            R.Cap(a, b, .75, (_, d, _) => d < 0 ? cd : cc, g);
            if (P.Bell)
            {
                uint hi = pal.Gold.Light(.4).Pack(), lo = pal.Gold.Dark(.5).Pack(), mid = pal.Gold.Pack();
                R.Circ(new V2(b.X + .3, b.Y - .8), 1.05, (u, v) => v > .35 ? hi : (v < -.2 && Math.Abs(u) < .3 ? lo : mid), g);
            }
        }
        double cs = Math.Cos(po.Tilt), sn = Math.Sin(po.Tilt);
        V2 At(double x, double y) => new(h.X + x * cs - y * sn, h.Y + x * sn + y * cs);
        uint A = pal.Acc.Pack(), Ad = pal.Acc.Dark(.25).Pack(), Al = pal.Acc.Light(.35).Pack(), cream = new Rgb(255, 250, 240).Pack();
        switch (P.Hat)
        {
            case "party":
            {
                var ap = At(-rh * .3, rh * 2.15);
                R.Tri(At(-rh * .55, rh * .72), At(rh * .45, rh * .86), ap, (_, _, w2) => M.Frac(w2 * 3.2) < .5 ? A : cream, g);
                R.Circ(ap, 1, (_, _) => cream, g);
                break;
            }
            case "bow":
            {
                var c0 = At(-rh * .5, rh * .78);
                R.Tri(c0, At(-rh * 1.05, rh * 1.15), At(-rh, rh * .45), (_, _, _) => A, g);
                R.Tri(c0, At(rh * .05, rh * 1.2), At(rh * .02, rh * .5), (_, _, _) => A, g);
                R.Circ(c0, .85, (_, _) => Ad, g);
                break;
            }
            case "flower":
            {
                var c0 = At(-rh * .55, rh * .82);
                for (int i = 0; i < 5; i++)
                {
                    double an = i * TAU / 5;
                    R.Circ(new V2(c0.X + Math.Cos(an) * 1.05, c0.Y + Math.Sin(an) * 1.05), .85, (_, _) => Al, g);
                }
                uint gold = pal.Gold.Pack();
                R.Circ(c0, .7, (_, _) => gold, g);
                break;
            }
            case "crown":
            {
                double y0 = rh * .78;
                uint gc = pal.Gold.Pack(), gd = pal.Gold.Dark(.3).Pack();
                R.Cap(At(-rh * .6, y0), At(rh * .5, y0), .7, (_, d, _) => d < 0 ? gd : gc, g);
                foreach (var f in new[] { -.6, -.05, .5 })
                {
                    double x = rh * f;
                    R.Tri(At(x - rh * .22, y0 + .3), At(x + rh * .22, y0 + .3), At(x, y0 + rh * .75), (_, _, _) => gc, g);
                }
                R.Circ(At(-rh * .05, y0 + .1), .55, (_, _) => A, g);
                break;
            }
            case "santa":
            {
                var tip = At(-rh * 1.15, rh * 1.05);
                R.Tri(At(-rh * .6, rh * .75), At(rh * .5, rh * .85), At(-rh * .1, rh * 1.75), (_, _, _) => A, g);
                R.Tri(At(-rh * .45, rh * 1.2), At(rh * .05, rh * 1.75), tip, (_, _, _) => Ad, g);
                R.Cap(At(-rh * .62, rh * .78), At(rh * .55, rh * .86), .8, (_, _, _) => cream, g);
                R.Circ(tip, .95, (_, _) => cream, g);
                break;
            }
            case "beanie":
            {
                R.Circ(At(-rh * .05, rh * .95), rh * .55, (_, v) => v > .3 ? Al : A, g);
                R.Cap(At(-rh * .58, rh * .8), At(rh * .5, rh * .86), .75, (_, d, _) => d < 0 ? Ad : Al, g);
                R.Circ(At(-rh * .05, rh * 1.62), .95, (_, _) => cream, g);
                break;
            }
            case "antlers":
            {
                uint br = new Rgb(154, 98, 56).Pack();
                foreach (int sd in new[] { -1, 1 })
                {
                    V2 a0 = At(rh * (sd * .22 - .05), rh * .85), a1 = At(rh * (sd * .62 - .05), rh * 1.45), a2 = At(rh * (sd * .8 - .05), rh * 2);
                    R.Cap(a0, a1, .55, (_, _, _) => br, g);
                    R.Cap(a1, a2, .5, (_, _, _) => br, g);
                    R.Cap(a1, At(rh * (sd * .3 - .05), rh * 1.85), .5, (_, _, _) => br, g);
                }
                R.Cap(At(-rh * .55, rh * .8), At(rh * .48, rh * .86), .6, (_, _, _) => A, g);
                break;
            }
        }
    }

    static readonly uint Dk = new Rgb(30, 20, 30).Pack(), Wh = new Rgb(255, 255, 255).Pack(),
        MouthC = new Rgb(90, 36, 48).Pack(), TongueC = new Rgb(255, 143, 163).Pack();

    static void PixelFace(Raster R, Pose po, in Dims D, Palette pal)
    {
        var h = po.Head;
        double rh = D.Rh, cs = Math.Cos(po.Tilt), sn = Math.Sin(po.Tilt);
        (int I, int J) At(double dx, double dy) =>
            (M.Round(R.Ox + h.X + dx * cs - dy * sn - .5), M.Round(R.Oy - (h.Y + dx * sn + dy * cs) - .5));
        int lx = po.Look.X > 0 ? 1 : 0;
        uint o = pal.Outline;
        double[] xs = [rh * .28 - rh * .36, rh * .28 + rh * .36];
        for (int e = 0; e < 2; e++)
        {
            var (i, j) = At(xs[e], rh * .06);
            uint ir = (e == 1 ? pal.Eye : pal.Eye2).Pack();
            switch (po.Eyes)
            {
                case Eyes.Closed: R.Set(i - 1, j + 1, o); R.Set(i, j + 1, o); break;
                case Eyes.Happy: R.Set(i - 1, j, o); R.Set(i, j, o); break;
                case Eyes.Half: R.Set(i - 1, j + 1, ir); R.Set(i, j + 1, ir); R.Set(i - 1 + lx, j + 1, Dk); break;
                case Eyes.Wide: R.Set(i - 1, j, Wh); R.Set(i, j, Dk); R.Set(i - 1, j + 1, Dk); R.Set(i, j + 1, Dk); break;
                default:
                    R.Set(i - 1, j, ir); R.Set(i, j, ir); R.Set(i - 1, j + 1, ir); R.Set(i, j + 1, ir);
                    R.Set(i - 1 + lx, j, Dk); R.Set(i - 1 + lx, j + 1, Dk);
                    break;
            }
        }
        var (ni, nj) = At(rh * .3, -rh * .3);
        R.Set(ni, nj, pal.Nose.Pack());
        if (po.Mouth > .3)
        {
            R.Set(ni, nj + 1, MouthC);
            if (po.Mouth > .6) { R.Set(ni - 1, nj + 1, MouthC); R.Set(ni, nj + 2, TongueC); }
        }
        else if (po.Tongue) R.Set(ni, nj + 1, TongueC);
    }

    static readonly Rgb Pupil = Rgb.Parse("#1d1420"), White = new(255, 255, 255), Cheek = new(255, 120, 140),
        MouthIn = Rgb.Parse("#5a2430"), Tongue = Rgb.Parse("#ff8fa3"), Whisker = new(40, 30, 40);

    static void AnimeFace(Raster R, Pose po, in Dims D, Palette pal)
    {
        var p = new Painter(R.Px, R.W, R.H);
        int m = R.M;
        var h = po.Head;
        p.SetTransform(R.Ox + h.X * m, R.Oy - h.Y * m, -po.Tilt, m);
        double rh = D.Rh, ey = -rh * .04, rx = rh * .17, ry = rh * .23;
        double[] xs = [rh * .28 - rh * .36, rh * .28 + rh * .36];
        var oc = pal.OutlineRgb;
        var mode = po.Eyes;
        for (int e = 0; e < 2; e++)
        {
            double x = xs[e];
            var ec = e == 1 ? pal.Eye : pal.Eye2;
            p.LineWidth = .55;
            if (mode == Eyes.Closed) { p.StrokeArc(x, ey - ry * .3, rx * .95, .18 * PI, .82 * PI, oc); continue; }
            if (mode == Eyes.Happy) { p.StrokeArc(x, ey + ry * .45, rx * .95, 1.18 * PI, 1.82 * PI, oc); continue; }
            if (mode == Eyes.Half) p.ClipMinY = ey - ry * .05;
            p.FillEllipse(x, ey, rx * 1.14, ry * 1.1, oc);
            Rgb top = ec.Dark(.4), bot = ec.Light(.5);
            p.FillEllipse(x, ey, rx, ry, (_, ly) =>
            {
                double t = M.Clamp((ly - (ey - ry)) / (2 * ry), 0, 1);
                return t < .55 ? top.Mix(ec, t / .55) : ec.Mix(bot, (t - .55) / .45);
            });
            double pw = mode == Eyes.Wide ? rx * .78 : rx * .44, ph = mode == Eyes.Wide ? ry * .82 : ry * .72;
            p.FillEllipse(x + po.Look.X * rx * .3, ey + po.Look.Y * ry * .2, pw, ph, Pupil);
            p.FillCircle(x - rx * .35, ey - ry * .4, rx * .36, White);
            p.FillCircle(x + rx * .4, ey + ry * .38, rx * .16, White);
            p.ClipMinY = null;
            if (mode == Eyes.Half) p.StrokeLine(x - rx * 1.15, ey - ry * .05, x + rx * 1.15, ey - ry * .05, oc);
        }
        foreach (var x in xs) p.FillEllipse(x + rh * .02, ey + ry * 1.4, rx * .9, ry * .36, Cheek, .33);
        double nx = rh * .3, ny = rh * .25;
        p.FillTriangle(nx - .55, ny - .25, nx + .55, ny - .25, nx, ny + .3, pal.Nose);
        p.LineWidth = .3;
        if (po.Mouth > .15)
        {
            p.FillEllipse(nx, ny + .75 + po.Mouth * .5, .6 + po.Mouth * .35, .25 + po.Mouth * .9, MouthIn);
            p.FillEllipse(nx, ny + .8 + po.Mouth * 1, .45, .12 + po.Mouth * .3, Tongue);
        }
        else
        {
            p.StrokePolyline(Painter.Quad(nx, ny + .3, nx - .3, ny + .85, nx - .8, ny + .5), oc);
            p.StrokePolyline(Painter.Quad(nx, ny + .3, nx + .3, ny + .85, nx + .8, ny + .5), oc);
            if (po.Tongue) p.FillEllipse(nx + .15, ny + .95, .36, .48, Tongue);
        }
        p.LineWidth = .16;
        foreach (var s in new[] { -1, 1 })
            for (int w = 0; w < 2; w++)
                p.StrokeLine(nx + s * 1, ny + .25 + w * .35, nx + s * 3, ny - .1 + w * .75, Whisker, .42);
    }

    /// <summary>Scale, mirror and place the raster into the host-facing frame.</summary>
    public static void Compose(Raster R, double k, int face, double x, double y, double ds, bool smooth, CatFrame f)
    {
        if (!(ds > 0)) ds = 1;
        f.DeviceScale = ds;
        f.Smooth = smooth;
        double s, pad = 0;  // device pixels per buffer pixel; the part of a pixel that brings the ground line to a whole row
        int outW, outH;
        if (!smooth)
        {
            int q = Math.Max(1, M.Round(k * ds));
            s = q; outW = R.W * q; outH = R.H * q;
        }
        else
        {
            s = k / R.M * ds;
            pad = Math.Ceiling(R.Oy * s - 1e-6) - R.Oy * s;
            outW = Math.Max(1, (int)Math.Ceiling(R.W * s)); outH = Math.Max(1, (int)Math.Ceiling(R.H * s + pad - 1e-6));
            if ((outW & 1) == 1) outW++;
        }
        bool fits = f.Pixels.Length == outW * outH && f.Width == outW;
        bool same = f.Holds(R.ShowsFrame && !R.Empty ? R.Px : null, (R.X0, R.Y0, R.X1, R.Y1), s, face, fits);
        if (!fits) f.Pixels = new uint[outW * outH];
        else if (!same) Array.Clear(f.Pixels);
        f.Width = outW; f.Height = outH;
        double ox = outW / 2.0, oy = R.Oy * s + pad;   // the skeleton origin inside the frame (Ox is the buffer centre)
        f.DeviceLeft = M.Round(x * ds - ox);
        f.DeviceTop = M.Round(y * ds - oy);
        (f.AnchorX, f.AnchorY, f.WorldX, f.WorldY) = (M.Round(ox), M.Round(oy), x, y);

        double ws = k / R.M; // world units per buffer pixel
        if (R.Empty)
        {
            f.Box = new RectD(x, y, x, y);
            f.Content = (0, 0, -1, -1);
            return;
        }
        double lx0 = (R.X0 - R.Ox) * ws, lx1 = (R.X1 + 1 - R.Ox) * ws;
        f.Box = face > 0
            ? new RectD(x + lx0, y + (R.Y0 - R.Oy) * ws, x + lx1, y + (R.Y1 + 1 - R.Oy) * ws)
            : new RectD(x - lx1, y + (R.Y0 - R.Oy) * ws, x - lx0, y + (R.Y1 + 1 - R.Oy) * ws);

        // Output-space bounds of the content.
        double cx0 = face > 0 ? ox + (R.X0 - R.Ox) * s : ox - (R.X1 + 1 - R.Ox) * s;
        double cx1 = face > 0 ? ox + (R.X1 + 1 - R.Ox) * s : ox - (R.X0 - R.Ox) * s;
        int u0 = Math.Max(0, (int)Math.Floor(cx0)), u1 = Math.Min(outW - 1, (int)Math.Ceiling(cx1));
        int v0 = Math.Max(0, (int)Math.Floor(R.Y0 * s + pad)), v1 = Math.Min(outH - 1, (int)Math.Ceiling((R.Y1 + 1) * s + pad));
        f.Content = (u0, v0, u1, v1);
        if (same) return;
        var src = R.Px; int W = R.W, H = R.H;
        var dst = f.Pixels;
        // Buffer x for an output x (mirrored when facing left); the buffer is centred on Ox, the frame on ox.
        double BufX(double u) => face > 0 ? (u - ox) / s + R.Ox : R.Ox - (u - ox) / s;

        if (!smooth)
        {
            // Every pixel becomes a block of q×q: one row of blocks is made, then repeated.
            int q = (int)s;
            for (int j = R.Y0; j <= R.Y1; j++)
            {
                var from = src.AsSpan(j * W, W);
                var row = dst.AsSpan(j * q * outW, outW);
                for (int i = R.X0; i <= R.X1; i++)
                    if (from[i] is not 0 and var c) row.Slice((face > 0 ? i : W - 1 - i) * q, q).Fill(c);
                var made = row[u0..(u1 + 1)];
                for (int n = 1; n < q; n++) made.CopyTo(dst.AsSpan((j * q + n) * outW + u0));
            }
            return;
        }

        if (Math.Abs(s - 1) < 1e-9 && ox == Math.Floor(ox))
        {
            // As big as it was drawn: a straight copy.
            int n = R.X1 - R.X0 + 1, u = (int)ox + (face > 0 ? R.X0 - R.Ox : R.Ox - 1 - R.X1);
            for (int j = R.Y0; j <= R.Y1; j++)
            {
                var row = dst.AsSpan((j + (int)pad) * outW + u, n);
                src.AsSpan(j * W + R.X0, n).CopyTo(row);
                if (face < 0) row.Reverse();
            }
        }
        else if (s < 1)
        {
            // Area average (box filter) — the anime buffer is drawn 4× and shrunk, which gives clean anti-aliasing.
            double inv = 1 / s;
            for (int v = v0; v <= v1; v++)
            {
                double sy0 = (v - pad) * inv, sy1 = sy0 + inv;
                for (int u = u0; u <= u1; u++)
                {
                    double bx0 = BufX(u), bx1 = BufX(u + 1);
                    if (bx0 > bx1) (bx0, bx1) = (bx1, bx0);
                    dst[v * outW + u] = AreaSample(src, W, H, bx0, sy0, bx1, sy1);
                }
            }
        }
        else
        {
            for (int v = v0; v <= v1; v++)
            {
                double sy = (v + .5 - pad) / s - .5;
                for (int u = u0; u <= u1; u++)
                    dst[v * outW + u] = Bilinear(src, W, H, BufX(u + .5) - .5, sy);
            }
        }
    }

    static uint AreaSample(uint[] src, int W, int H, double x0, double y0, double x1, double y1)
    {
        double a = 0, r = 0, g = 0, b = 0, area = (x1 - x0) * (y1 - y0);
        if (area <= 0) return 0;
        int i0 = Math.Max(0, (int)Math.Floor(x0)), i1 = Math.Min(W - 1, (int)Math.Ceiling(x1) - 1);
        int j0 = Math.Max(0, (int)Math.Floor(y0)), j1 = Math.Min(H - 1, (int)Math.Ceiling(y1) - 1);
        for (int j = j0; j <= j1; j++)
        {
            double wy = Math.Min(y1, j + 1) - Math.Max(y0, j);
            if (wy <= 0) continue;
            for (int i = i0; i <= i1; i++)
            {
                uint c = src[j * W + i];
                if (c == 0) continue;
                double w = (Math.Min(x1, i + 1) - Math.Max(x0, i)) * wy;
                if (w <= 0) continue;
                a += (c >> 24) * w; r += ((c >> 16) & 255) * w; g += ((c >> 8) & 255) * w; b += (c & 255) * w;
            }
        }
        if (a == 0) return 0;
        return Px.Pack(r / area + .5, g / area + .5, b / area + .5, a / area + .5);
    }

    static uint Bilinear(uint[] src, int W, int H, double x, double y)
    {
        int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
        double fx = x - i, fy = y - j;
        uint P(int ii, int jj) => ii < 0 || jj < 0 || ii >= W || jj >= H ? 0 : src[jj * W + ii];
        uint c00 = P(i, j), c10 = P(i + 1, j), c01 = P(i, j + 1), c11 = P(i + 1, j + 1);
        if ((c00 | c10 | c01 | c11) == 0) return 0;
        double Ch(int sh) =>
            (((c00 >> sh) & 255) * (1 - fx) + ((c10 >> sh) & 255) * fx) * (1 - fy) +
            (((c01 >> sh) & 255) * (1 - fx) + ((c11 >> sh) & 255) * fx) * fy;
        return Px.Pack(Ch(16) + .5, Ch(8) + .5, Ch(0) + .5, Ch(24) + .5);
    }
}
