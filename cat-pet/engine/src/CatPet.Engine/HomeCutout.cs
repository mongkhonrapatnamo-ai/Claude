namespace CatPet.Engine;

/// <summary>
/// Finds what stands on a phone's home screen, whatever its form, from two pictures of it: one in front of one plain colour, one in front of
/// another. Where the colour changes, nothing is in front of it. Nothing is read and nothing is recognised; only the outlines are taken.
/// </summary>
public sealed class HomeCutout
{
    /// <summary>What counts as something: well covered; or, for a pane of glass, anything that has an even edge, however little is to be seen of it.</summary>
    const float Solid = .45f, Glass = .13f, Clear = .05f;

    readonly int _w, _h;
    /// <summary>The size of a cell in dp. The search works on cells, not on pixels.</summary>
    readonly double _cell;
    readonly float[] _cover = [];

    /// <summary>Icons, bars and widgets, in dp, from the top down.</summary>
    public IReadOnlyList<HomeMark> Found { get; } = [];

    /// <summary>Whether the two pictures were what is needed: mostly two plain colours that differ. If not, nothing was found.</summary>
    public bool Good { get; }

    /// <param name="one">Two pictures of the same size, 0xAARRGGBB.</param>
    /// <param name="density">Pixels for each dp.</param>
    /// <param name="top">The height of the phone's own bars at the top and at the bottom, in dp: what is in them is left out.</param>
    public HomeCutout(uint[] one, uint[] two, int width, int height, double density, double top = 0, double bottom = 0)
    {
        if (width < 100 || height < 100 || !(density > 0) || one.Length < width * height || two.Length < width * height) throw new ArgumentException("too small");
        int f = Math.Max(1, (int)Math.Round(density / 1.5));
        (_w, _h, _cell) = (width / f, height / f, f / density);
        if (Plain(one, two, width * height) is not var (a, b)) return;
        double dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B, far = dr * dr + dg * dg + db * db;
        Good = true;
        _cover = new float[_w * _h];
        Parallel.For(0, _h, y =>
        {
            for (int x = 0; x < _w; x++)
            {
                int r = 0, g = 0, bl = 0;
                for (int j = y * f; j < (y + 1) * f; j++)
                    for (int i = j * width + x * f, end = i + f; i < end; i++)
                    {
                        uint p = one[i], q = two[i];
                        r += (int)(p >> 16 & 255) - (int)(q >> 16 & 255); g += (int)(p >> 8 & 255) - (int)(q >> 8 & 255); bl += (int)(p & 255) - (int)(q & 255);
                    }
                _cover[y * _w + x] = (float)M.Clamp(1 - (r * dr + g * dg + bl * db) / far / (f * f), 0, 1);
            }
        });
        Unveil();
        Found = Search(top, height / density - bottom);
    }

    /// <summary>The two plain colours, if the pictures are mostly these and they differ enough. This is quick; the search takes longer.</summary>
    static (Rgb, Rgb)? Plain(uint[] one, uint[] two, int n)
    {
        var (a, shareA) = Common(one, n); var (b, shareB) = Common(two, n);
        double dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        return dr * dr + dg * dg + db * db < 60 * 60 || Math.Min(shareA, shareB) < .2 ? null : (a, b);
    }

    /// <summary>Whether something can be found in two such pictures.</summary>
    public static bool Usable(uint[] one, uint[] two) => Plain(one, two, Math.Min(one.Length, two.Length)) is not null;

    /// <summary>The phone darkens the picture behind its bars with a veil from side to side. It is taken away: it is not something that stands there.</summary>
    void Unveil()
    {
        var row = new float[_w];
        for (int y = 0; y < _h; y++)
        {
            Array.Copy(_cover, y * _w, row, 0, _w);
            Array.Sort(row);
            float veil = row[_w / 25];
            if (veil is < .01f or > .9f) continue;
            for (int x = y * _w; x < (y + 1) * _w; x++) _cover[x] = Math.Max(0, (_cover[x] - veil) / (1 - veil));
        }
    }

    /// <summary>The colour there is most of, and what part of the picture has about that colour.</summary>
    static (Rgb C, double Share) Common(uint[] px, int n)
    {
        static int Bin(uint c) => (int)((c >> 19 & 31) << 10 | (c >> 11 & 31) << 5 | c >> 3 & 31);
        // Not every pixel is needed for that.
        int step = n > 600_000 ? 19 : 3;
        var count = new int[1 << 15];
        for (int i = 0; i < n; i += step) count[Bin(px[i])]++;
        int most = 0;
        for (int i = 1; i < count.Length; i++) if (count[i] > count[most]) most = i;
        double r = 0, g = 0, b = 0; int m = 0;
        for (int i = 0; i < n; i += step) if (Bin(px[i]) == most) { r += px[i] >> 16 & 255; g += px[i] >> 8 & 255; b += px[i] & 255; m++; }
        var c = new Rgb(r / m, g / m, b / m);
        int near = 0;
        for (int i = 0; i < n; i += step) if (Math.Abs((px[i] >> 16 & 255) - c.R) + Math.Abs((px[i] >> 8 & 255) - c.G) + Math.Abs((px[i] & 255) - c.B) < 24) near++;
        return (c, near / (n / (double)step));
    }

    /// <summary>Cells that hang together.</summary>
    sealed class Part
    {
        public int Id, X0, Y0, X1, Y1, Area, Dense;
        public int W => X1 - X0 + 1;
        public int H => Y1 - Y0 + 1;
    }

    List<HomeMark> Search(double top, double bottom)
    {
        int gap = Math.Max(1, (int)Math.Round(1.4 / _cell));
        var (thick, solids) = Parts(Solid, gap);
        bool Out(Part p) { double y = (p.Y0 + p.Y1 + 1) / 2.0 * _cell; return y < top || y > bottom; }
        var marks = new List<HomeMark>();
        var taken = new HashSet<int>();
        foreach (float least in new[] { Glass, Clear })
        {
            var (thin, panes) = Parts(least, 1);
            foreach (var p in panes)
            {
                if (Out(p) || (p.X0 * _cell < 2 && p.X1 >= _w - 2 / _cell)) continue;
                if (p.W * _cell < 40 || p.H * _cell < 26 || p.Area < .8 * p.W * p.H || p.Dense > .55 * p.Area) continue;
                if (marks.Any(m => m.X1 > p.X0 * _cell && m.X0 < (p.X1 + 1) * _cell && m.Y1 > p.Y0 * _cell && m.Y0 < (p.Y1 + 1) * _cell)) continue;
                var covers = new List<float>(p.Area);
                for (int y = p.Y0; y <= p.Y1; y++) for (int x = p.X0; x <= p.X1; x++) if (thin[y * _w + x] == p.Id) covers.Add(_cover[y * _w + x]);
                covers.Sort();
                float usual = covers[covers.Count / 2];
                // Hardly to be seen: only what is alike all over is a pane, a shadow is not.
                if (least < Glass && covers.Count(v => Math.Abs(v - usual) < .02f + .2f * usual) < .7 * covers.Count) continue;
                if (Outline(thin, p, usual / 2) is { } m) marks.Add(m);
                for (int y = p.Y0; y <= p.Y1; y++) for (int x = p.X0; x <= p.X1; x++) if (thick[y * _w + x] is var id && id != 0) taken.Add(id);
            }
        }
        var rest = new List<Part>();
        foreach (var p in solids) if (!Out(p) && !taken.Contains(p.Id)) rest.Add(p);
        marks.AddRange(Figures(rest));
        foreach (var p in rest)
            if ((p.W * _cell >= 26 && p.H * _cell >= 26) || (p.W * _cell >= 60 && p.H * _cell >= 20))
                if (Outline(thick, p, Solid) is { } m) marks.Add(m);
        Even(marks);
        return [.. marks.OrderBy(m => m.Y0).ThenBy(m => m.X0)];
    }

    // ------------------------------------------------------------------ what a finger means

    /// <summary>What is under a finger at (x, y) or just beside it, however small; null = only the wallpaper.</summary>
    public HomeMark? At(double x, double y)
    {
        if (!Good) return null;
        int cx = (int)(x / _cell), cy = (int)(y / _cell), reach = (int)Math.Ceiling(7 / _cell), from = -1;
        foreach (float least in new[] { Solid, Glass, Clear })
        {
            double near = double.MaxValue;
            for (int j = Math.Max(0, cy - reach); j <= Math.Min(_h - 1, cy + reach); j++)
                for (int i = Math.Max(0, cx - reach); i <= Math.Min(_w - 1, cx + reach); i++)
                    if (_cover[j * _w + i] >= least && (i - cx) * (i - cx) + (j - cy) * (j - cy) is var d && d < near) (near, from) = (d, j * _w + i);
            if (from < 0) continue;
            var (of, all) = Parts(least, Math.Max(1, (int)Math.Round(1.4 / _cell)));
            var p = all[of[from] - 1];
            if (p.W * _cell >= .97 * _w * _cell || p.W * _cell < HomeMark.Least) { from = -1; continue; }
            return Outline(of, p, least);
        }
        return null;
    }

    /// <summary>
    /// The user has gone round something with a finger: the true outline of what is inside that line. Null = there is nothing in it, so
    /// the line itself counts.
    /// </summary>
    public HomeMark? Inside(IReadOnlyList<V2> round)
    {
        if (!Good || round.Count < 3) return null;
        int x0 = Math.Max(0, (int)(round.Min(p => p.X) / _cell)), x1 = Math.Min(_w - 1, (int)(round.Max(p => p.X) / _cell)), y0 = Math.Max(0, (int)(round.Min(p => p.Y) / _cell)), y1 = Math.Min(_h - 1, (int)(round.Max(p => p.Y) / _cell));
        if (x1 <= x0 || y1 <= y0) return null;
        var inside = new bool[_w * _h]; int area = 0, solid = 0;
        for (int y = y0; y <= y1; y++)
        {
            double wy = (y + .5) * _cell;
            var cuts = new List<double>();
            for (int i = 0; i < round.Count; i++)
            {
                V2 a = round[i], b = round[(i + 1) % round.Count];
                if (a.Y <= wy != b.Y <= wy) cuts.Add(a.X + (wy - a.Y) / (b.Y - a.Y) * (b.X - a.X));
            }
            cuts.Sort();
            for (int i = 0; i + 1 < cuts.Count; i += 2)
                for (int x = Math.Max(x0, (int)Math.Ceiling(cuts[i] / _cell - .5)); x <= x1 && (x + .5) * _cell <= cuts[i + 1]; x++)
                    if (!inside[y * _w + x]) { inside[y * _w + x] = true; area++; if (_cover[y * _w + x] >= Solid) solid++; }
        }
        float least = solid > .12 * area ? Solid : Glass;
        int gap = Math.Max(1, (int)Math.Round(1.4 / _cell));
        var (of, all) = Parts(least, gap, inside);
        // Words under an icon are much less than the icon itself, and signs in a bar less than the bar.
        bool Much() => all.Count > 0 && all.Sum(p => p.Area) >= .06 * area;
        if (!Much() && least == Glass) (of, all) = Parts(least = Clear, gap, inside);
        if (!Much()) return null;
        int most = all.Max(p => p.Area);
        var kept = all.Where(p => p.Area >= .25 * most).ToList();
        if (kept.Count > 1)
        {
            var whole = new Part { Id = kept[0].Id, X0 = kept.Min(p => p.X0), X1 = kept.Max(p => p.X1), Y0 = kept.Min(p => p.Y0), Y1 = kept.Max(p => p.Y1) };
            var ids = kept.Select(p => p.Id).ToHashSet();
            for (int y = whole.Y0; y <= whole.Y1; y++) for (int x = whole.X0; x <= whole.X1; x++) if (ids.Contains(of[y * _w + x])) of[y * _w + x] = whole.Id;
            return Outline(of, whole, least);
        }
        return Outline(of, kept[0], least);
    }

    /// <summary>Everything covered at least this much, in parts; what is not further apart than <paramref name="gap"/> cells on both sides belongs together.</summary>
    (int[] Of, List<Part> All) Parts(float least, int gap, bool[]? within = null)
    {
        var on = new bool[_w * _h];
        for (int i = 0; i < on.Length; i++) on[i] = _cover[i] >= least && within?[i] != false;
        on = Grown(Grown(on, gap, true), gap, false);
        var of = new int[_w * _h]; var all = new List<Part>(); var todo = new Stack<int>();
        for (int i = 0; i < on.Length; i++)
        {
            if (!on[i] || of[i] != 0) continue;
            var p = new Part { Id = all.Count + 1, X0 = _w, Y0 = _h };
            all.Add(p); of[i] = p.Id; todo.Push(i);
            while (todo.Count > 0)
            {
                int k = todo.Pop(), x = k % _w, y = k / _w;
                p.X0 = Math.Min(p.X0, x); p.X1 = Math.Max(p.X1, x); p.Y0 = Math.Min(p.Y0, y); p.Y1 = Math.Max(p.Y1, y);
                p.Area++; if (_cover[k] >= Solid) p.Dense++;
                if (x > 0) Next(k - 1); if (x < _w - 1) Next(k + 1); if (y > 0) Next(k - _w); if (y < _h - 1) Next(k + _w);
            }
            void Next(int k) { if (on[k] && of[k] == 0) { of[k] = p.Id; todo.Push(k); } }
        }
        return (of, all);
    }

    /// <summary>Makes what is on larger (or smaller) by r cells to all sides.</summary>
    bool[] Grown(bool[] on, int r, bool larger)
    {
        bool[] Pass(bool[] from, int step, int n, int lines, int next)
        {
            var to = new bool[from.Length];
            for (int l = 0; l < lines; l++)
            {
                int start = l * next, last = int.MinValue / 2;
                for (int i = 0; i < n; i++) { if (from[start + i * step] == larger) last = i; to[start + i * step] = i - last <= r == larger; }
                last = int.MaxValue / 2;
                for (int i = n - 1; i >= 0; i--) { if (from[start + i * step] == larger) last = i; if (last - i <= r) to[start + i * step] = larger; }
            }
            return to;
        }
        return Pass(Pass(on, 1, _w, _h, _w), _w, _h, _w, 1);
    }

    /// <summary>The upper and the lower edge of a part, each between the cells where the cover goes through <paramref name="at"/>.</summary>
    HomeMark? Outline(int[] of, Part p, float at)
    {
        var top = new double[p.W]; var low = new double[p.W];
        for (int x = p.X0; x <= p.X1; x++)
        {
            int a = p.Y0, b = p.Y1;
            while (a < b && !(of[a * _w + x] == p.Id && _cover[a * _w + x] >= at)) a++;
            while (b > a && !(of[b * _w + x] == p.Id && _cover[b * _w + x] >= at)) b--;
            bool none = of[a * _w + x] != p.Id;
            top[x - p.X0] = none ? double.NaN : a - Between(x, a, -1, at); low[x - p.X0] = none ? double.NaN : b + 1 + Between(x, b, 1, at);
        }
        Bridge(top); Bridge(low);
        // Narrow slits are bridged, and hairs do not count.
        int slit = Math.Max(1, (int)Math.Round(3 / _cell)), hair = Math.Max(1, (int)Math.Round(.8 / _cell));
        top = Slide(Slide(Slide(Slide(top, slit, -1), slit, 1), hair, 1), hair, -1);
        double wide = p.W * _cell;
        int n = Math.Max(4, (int)Math.Round(wide / 2));
        float[] At(double[] v) => [.. Enumerable.Range(0, n + 1).Select(i =>
        {
            double u = M.Clamp(i * wide / n / _cell - .5, 0, v.Length - 1); int k = Math.Min((int)u, Math.Max(0, v.Length - 2));
            return (float)((v.Length < 2 ? v[0] : v[k] + (v[k + 1] - v[k]) * (u - k)) * _cell);
        })];
        return HomeMark.FromEdges(p.X0 * _cell, wide / n, At(top), At(low))?.Smoothed();
    }

    /// <summary>Between two parts of one thing the edge goes straight across.</summary>
    static void Bridge(double[] v)
    {
        for (int i = 0, last = -1; i < v.Length; i++)
        {
            if (double.IsNaN(v[i])) continue;
            for (int j = last + 1; j < i; j++) v[j] = last < 0 ? v[i] : v[last] + (v[i] - v[last]) * (j - last) / (i - last);
            last = i;
        }
        for (int i = 1; i < v.Length; i++) if (double.IsNaN(v[i])) v[i] = v[i - 1];
    }

    /// <summary>How much of the next cell still belongs to it.</summary>
    double Between(int x, int y, int dy, float at)
    {
        int next = y + dy;
        if (next < 0 || next >= _h) return 0;
        double c = _cover[y * _w + x], o = _cover[next * _w + x];
        return c <= o || c < at ? 0 : M.Clamp((c - at) / (c - o) - .5, -.5, .5);
    }

    /// <summary>For each place the least (sign -1) or the most (sign 1) within r of it.</summary>
    static double[] Slide(double[] v, int r, int sign)
    {
        var to = new double[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            double best = v[i];
            for (int j = Math.Max(0, i - r); j <= Math.Min(v.Length - 1, i + r); j++) best = sign < 0 ? Math.Min(best, v[j]) : Math.Max(best, v[j]);
            to[i] = best;
        }
        return to;
    }

    /// <summary>Large figures in a row are a clock. They change, so the snow lies straight over all of them.</summary>
    List<HomeMark> Figures(List<Part> parts)
    {
        var clocks = new List<HomeMark>();
        var left = parts.Where(p => p.H * _cell is >= 18 and <= 150 && p.W < .85 * p.H).OrderBy(p => p.X0).ToList();
        while (left.Count > 0)
        {
            var row = new List<Part> { left[0] };
            left.RemoveAt(0);
            for (int i = 0; i < left.Count;)
            {
                Part a = row[^1], b = left[i];
                double high = Math.Max(a.H, b.H);
                if (Math.Abs(a.Y0 - b.Y0) < .22 * high && Math.Abs(a.Y1 - b.Y1) < .22 * high && b.X0 - a.X1 < .65 * high) { row.Add(b); left.RemoveAt(i); } else i++;
            }
            if (row.Count < 2) continue;
            var tops = row.Select(p => p.Y0).Order().ToList();
            var box = new RectD(row.Min(p => p.X0) * _cell, tops[tops.Count / 2] * _cell, (row.Max(p => p.X1) + 1) * _cell, (row.Max(p => p.Y1) + 1) * _cell);
            if (box.Width < 26) continue;
            clocks.Add(HomeMark.FromBox(box, 3));
            // What stands between them, such as the colon, belongs to it.
            parts.RemoveAll(p => (p.X0 + p.X1 + 1) / 2.0 * _cell is var x && (p.Y0 + p.Y1 + 1) / 2.0 * _cell is var y && box.Contains(x, y, 2));
        }
        return clocks;
    }

    /// <summary>
    /// The icons of a home screen are all alike. One that is, but for a bit that stands out at an upper corner, carries a small sign with the
    /// number of messages; that comes and goes, so the snow is laid as if it was not there.
    /// </summary>
    static void Even(List<HomeMark> marks)
    {
        const double Near = 1.3;
        const int Places = 33;
        static double High(HomeMark m) => m.Y1 - m.Y0;
        var icons = marks.Where(m => m.Width is > 34 and < 96 && m.Width / High(m) is > .8 and < 1.25).ToList();
        if (icons.Count < 4) return;
        var like = icons.Select(m => icons.Where(o => Math.Abs(o.Width - m.Width) < Near && Math.Abs(High(o) - High(m)) < Near).ToList()).MaxBy(l => l.Count)!;
        if (like.Count < Math.Max(3, icons.Count * .3)) return;
        static double Mid(IEnumerable<double> v) { var s = v.Order().ToList(); return s[s.Count / 2]; }
        double w = Mid(like.Select(m => m.Width)), h = Mid(like.Select(High));
        double[] Usual(Func<HomeMark, double, double> at) => [.. Enumerable.Range(0, Places).Select(i => Mid(like.Select(m => at(m, m.X0 + m.Width * i / (Places - 1)) - m.Y0)))];
        var top = Usual((m, x) => m.TopAt(x)); var low = Usual((m, x) => m.LowAt(x));
        for (int k = 0; k < marks.Count; k++)
        {
            var m = marks[k];
            if (like.Contains(m) || m.Width < w - Near || High(m) < h - Near || m.Width > w + 18 || High(m) > h + 18) continue;
            double y0 = m.Y1 - h, best = .45; double? at = null;
            foreach (double x0 in new[] { m.X0, m.X1 - w })
            {
                int fits = Enumerable.Range(0, Places).Count(i => Math.Abs(m.TopAt(x0 + w * i / (Places - 1)) - y0 - top[i]) < 1.6);
                if (fits > best * Places) (best, at) = (fits / (double)Places, x0);
            }
            if (at is { } x && HomeMark.FromEdges(x, w / (Places - 1), [.. top.Select(y => (float)(y0 + y))], [.. low.Select(y => (float)(y0 + y))]) is { } plain) marks[k] = plain;
        }
    }
}
