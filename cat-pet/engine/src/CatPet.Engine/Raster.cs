namespace CatPet.Engine;

/// <summary>Draw-order groups. A pixel's group decides where the inner outline goes.</summary>
internal static class Gr
{
    public const byte Tail = 1, LegF = 2, Body = 3, LegN = 4, Head = 5, Acc = 6, TailF = 7, Top = 8;
}

/// <summary>
/// Software rasteriser for one cat. The buffer is 96×80 art pixels (the prototype used 96×72; the extra rows keep a
/// long tail visible while the cat is held) times <see cref="M"/>
/// (1 for pixel art, 4 for the smooth anime look). Skeleton units map to M buffer pixels;
/// the skeleton origin (between the paws, on the ground) sits at (Ox, Oy) and Y points up.
/// </summary>
internal sealed class Raster
{
    public const int ArtW = 96, ArtH = 80, ArtOx = 48, ArtOy = 62;

    /// <summary>Extra rows at the top, for a hat that stands out above the cell.</summary>
    public readonly int Room;
    public readonly int M, W, H, Ox, Oy;
    /// <summary>The pixels: this raster's own, or a sprite frame that is shown as it is (then they must not be written to).</summary>
    public uint[] Px { get; private set; }
    readonly uint[] _own;
    readonly byte[] _g, _a;
    public int X0, X1, Y0, Y1;

    public Raster(int m, int room = 0)
    {
        M = m; Room = room; W = ArtW * m; H = ArtH * m + room; Ox = ArtOx * m; Oy = ArtOy * m + room;
        Px = _own = new uint[W * H]; _g = new byte[W * H]; _a = new byte[W * H];
        Clear();
    }

    public bool Empty => X1 < 0;

    /// <summary>The pixels are those of a sprite frame, which never change: the same array is the same picture.</summary>
    public bool ShowsFrame => Px != _own;

    /// <summary>
    /// Shows a sprite frame so that its pixel (ax, ay) is on the skeleton origin. <paramref name="b"/> is the part of it that is not
    /// clear (<see cref="BoundsOf"/>). A frame of this raster's size and origin is used as it is, any other is copied.
    /// </summary>
    public void Show(uint[] src, int w, int h, int ax, int ay, (int X0, int Y0, int X1, int Y1) b)
    {
        int dx = Ox - ax, dy = Oy - ay;
        if (dx == 0 && dy == 0 && w == W && h == H) Px = src;
        else
        {
            Clear();
            int x0 = Math.Max(b.X0, -dx), x1 = Math.Min(b.X1, W - 1 - dx);
            b = (x0, Math.Max(b.Y0, -dy), x1, Math.Min(b.Y1, H - 1 - dy));
            for (int j = b.Y0; j <= b.Y1 && x0 <= x1; j++) src.AsSpan(j * w + x0, x1 - x0 + 1).CopyTo(_own.AsSpan((j + dy) * W + x0 + dx));
        }
        if (b.X1 < b.X0 || b.Y1 < b.Y0) (X0, Y0, X1, Y1) = (int.MaxValue, int.MaxValue, -1, -1);
        else (X0, Y0, X1, Y1) = (b.X0 + dx, b.Y0 + dy, b.X1 + dx, b.Y1 + dy);
    }

    /// <summary>The smallest rectangle with everything that is not clear in it (inclusive); X1 &lt; X0 when all is clear.</summary>
    public static (int X0, int Y0, int X1, int Y1) BoundsOf(uint[] px, int w, int h)
    {
        int x0 = w, x1 = -1, y0 = h, y1 = -1;
        for (int y = 0; y < h; y++)
        {
            var row = px.AsSpan(y * w, w);
            int l = 0, r = w - 1;
            while (l < w && row[l] >> 24 == 0) l++;
            if (l == w) continue;
            while (row[r] >> 24 == 0) r--;
            x0 = Math.Min(x0, l); x1 = Math.Max(x1, r); y0 = Math.Min(y0, y); y1 = y;
        }
        return (x0, y0, x1, y1);
    }

    public void Clear()
    {
        Px = _own;
        Array.Clear(Px); Array.Clear(_g);
        X0 = int.MaxValue; X1 = -1; Y0 = int.MaxValue; Y1 = -1;
    }

    bool Range(double x0, double x1, double y0, double y1, out int i0, out int i1, out int j0, out int j1)
    {
        i0 = i1 = j0 = j1 = 0;
        if (!double.IsFinite(x0) || !double.IsFinite(x1) || !double.IsFinite(y0) || !double.IsFinite(y1)) return false;
        i0 = (int)Math.Max(0, Math.Floor(Ox + x0 * M));
        i1 = (int)Math.Min(W, Math.Ceiling(Ox + x1 * M) + 1);
        j0 = (int)Math.Max(0, Math.Floor(Oy - y1 * M));
        j1 = (int)Math.Min(H, Math.Ceiling(Oy - y0 * M) + 1);
        return i0 < i1 && j0 < j1;
    }

    void Put(int i, int j, uint c, byte g)
    {
        int k = j * W + i;
        Px[k] = c; _g[k] = g;
        if (i < X0) X0 = i;
        if (i > X1) X1 = i;
        if (j < Y0) Y0 = j;
        if (j > Y1) Y1 = j;
    }

    /// <summary>Capsule from a to b with radius r. f(t along, d across in -1..1, length) returns a colour or 0 to skip.</summary>
    public void Cap(V2 a, V2 b, double r, Func<double, double, double, uint> f, byte g)
    {
        if (!Range(Math.Min(a.X, b.X) - r, Math.Max(a.X, b.X) + r, Math.Min(a.Y, b.Y) - r, Math.Max(a.Y, b.Y) + r,
                out var i0, out var i1, out var j0, out var j1)) return;
        double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
        if (l2 == 0) l2 = 1e-6;
        double len = Math.Sqrt(l2), r2 = r * r;
        for (int j = j0; j < j1; j++)
        {
            double py = (Oy - j - .5) / M;
            for (int i = i0; i < i1; i++)
            {
                double px = (i - Ox + .5) / M;
                double t = ((px - a.X) * dx + (py - a.Y) * dy) / l2;
                t = t < 0 ? 0 : t > 1 ? 1 : t;
                double qx = a.X + t * dx - px, qy = a.Y + t * dy - py;
                if (qx * qx + qy * qy <= r2)
                {
                    var c = f(t, (dx * (py - a.Y) - dy * (px - a.X)) / len / r, len);
                    if (c != 0) Put(i, j, c, g);
                }
            }
        }
    }

    /// <summary>Disc. f(u, v) gets the unit-disc coordinates (Y up).</summary>
    public void Circ(V2 o, double r, Func<double, double, uint> f, byte g)
    {
        if (!Range(o.X - r, o.X + r, o.Y - r, o.Y + r, out var i0, out var i1, out var j0, out var j1)) return;
        for (int j = j0; j < j1; j++)
        {
            double py = (Oy - j - .5) / M;
            for (int i = i0; i < i1; i++)
            {
                double px = (i - Ox + .5) / M, u = (px - o.X) / r, v = (py - o.Y) / r;
                if (u * u + v * v <= 1)
                {
                    var c = f(u, v);
                    if (c != 0) Put(i, j, c, g);
                }
            }
        }
    }

    /// <summary>Triangle. f(w0, w1, w2) gets barycentric weights.</summary>
    public void Tri(V2 a, V2 b, V2 c, Func<double, double, double, uint> f, byte g)
    {
        if (!Range(Math.Min(a.X, Math.Min(b.X, c.X)), Math.Max(a.X, Math.Max(b.X, c.X)),
                Math.Min(a.Y, Math.Min(b.Y, c.Y)), Math.Max(a.Y, Math.Max(b.Y, c.Y)),
                out var i0, out var i1, out var j0, out var j1)) return;
        double ar = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (Math.Abs(ar) < 1e-6) return;
        for (int j = j0; j < j1; j++)
        {
            double py = (Oy - j - .5) / M;
            for (int i = i0; i < i1; i++)
            {
                double px = (i - Ox + .5) / M;
                double w0 = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) / ar;
                double w1 = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) / ar;
                double w2 = 1 - w0 - w1;
                if (w0 >= 0 && w1 >= 0 && w2 >= 0)
                {
                    var col = f(w0, w1, w2);
                    if (col != 0) Put(i, j, col, g);
                }
            }
        }
    }

    /// <summary>
    /// Inner lines where a part overlaps a part drawn earlier (darken by 0.66, <paramref name="ri"/> px),
    /// then an outer outline of <paramref name="ro"/> px in colour <paramref name="oc"/>.
    /// </summary>
    public void Finish(uint oc, int ro, int ri)
    {
        if (X1 < 0) return;
        if (ri > 0)
        {
            var marks = new List<int>();
            for (int j = Y0; j <= Y1; j++)
                for (int i = X0; i <= X1; i++)
                {
                    int k = j * W + i;
                    byte gk = _g[k];
                    if (gk == 0) continue;
                    bool hit = false;
                    for (int s = 1; s <= ri && !hit; s++)
                    {
                        int n0 = i >= s ? k - s : -1, n1 = i + s < W ? k + s : -1, n2 = j >= s ? k - s * W : -1, n3 = j + s < H ? k + s * W : -1;
                        hit = Lower(n0, gk) || Lower(n1, gk) || Lower(n2, gk) || Lower(n3, gk);
                    }
                    if (hit) marks.Add(k);
                }
            foreach (var k in marks)
            {
                uint c = Px[k];
                Px[k] = 0xFF000000u | ((uint)(((c >> 16) & 255) * .66) << 16) | ((uint)(((c >> 8) & 255) * .66) << 8) | (uint)((c & 255) * .66);
            }
        }

        int i0 = Math.Max(0, X0 - ro - 1), i1 = Math.Min(W - 1, X1 + ro + 1), j0 = Math.Max(0, Y0 - ro - 1), j1 = Math.Min(H - 1, Y1 + ro + 1);
        int ja = Math.Max(0, j0 - ro), jb = Math.Min(H - 1, j1 + ro);
        for (int j = ja; j <= jb; j++)
        {
            int r = j * W;
            for (int i = i0; i <= i1; i++)
            {
                byte v = 0;
                for (int d = -ro; d <= ro && v == 0; d++)
                {
                    int ii = i + d;
                    if (ii >= 0 && ii < W && _g[r + ii] != 0) v = 1;
                }
                _a[r + i] = v;
            }
        }
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                int k = j * W + i;
                if (_g[k] != 0) continue;
                bool v = false;
                for (int d = -ro; d <= ro && !v; d++)
                {
                    int jj = j + d;
                    if (jj >= ja && jj <= jb && _a[jj * W + i] != 0) v = true;
                }
                if (v) Px[k] = oc;
            }
        X0 = i0; X1 = i1; Y0 = j0; Y1 = j1;
    }

    bool Lower(int n, byte gk)
    {
        if (n < 0) return false;
        byte gn = _g[n];
        return gn != 0 && gn < gk;
    }

    /// <summary>Write one pixel directly (used by the pixel-art face, drawn after the outline).</summary>
    public void Set(int i, int j, uint c)
    {
        if (i >= 0 && j >= 0 && i < W && j < H) Px[j * W + i] = c;
    }
}
