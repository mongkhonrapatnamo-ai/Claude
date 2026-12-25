namespace CatPet.Engine;

/// <summary>
/// Something on a phone's home screen that snow can lie on: an icon, a bar, a widget of any shape, or only a line the user has drawn. Its
/// upper and its lower edge are known at evenly spaced places from its left end to its right end. Everything is in dp. It never changes:
/// what alters it gives a new one.
/// </summary>
public sealed class HomeMark
{
    /// <summary>About how far the places are apart at which the edges are known.</summary>
    const double Pitch = 2;
    /// <summary>Narrower than this it holds no snow.</summary>
    public const double Least = 12;

    readonly float[] _top;
    readonly float[]? _low;
    float[]? _edge;

    HomeMark(double x0, double step, float[] top, float[]? low)
    {
        X0 = x0; Step = step; _top = top; _low = low;
        Y0 = top.Min(); Y1 = (low ?? top).Max();
    }

    public double X0 { get; }
    public double X1 => X0 + Step * (_top.Length - 1);
    /// <summary>The highest point of the upper edge, and the lowest point there is.</summary>
    public double Y0 { get; }
    public double Y1 { get; }
    public double Step { get; }
    public double Width => X1 - X0;
    /// <summary>Only an edge: what is below it is not known.</summary>
    public bool IsLine => _low is null;
    public IReadOnlyList<float> Top => _top;
    public IReadOnlyList<float>? Low => _low;

    public double TopAt(double x) => Span.Run(_top, X0, X1, x);
    public double LowAt(double x) => Span.Run(_low ?? _top, X0, X1, x);

    /// <summary>Whether a finger here means this one: on it, or on the snow on it.</summary>
    public bool Holds(double x, double y, double slack = 4) =>
        x >= X0 - slack && x <= X1 + slack && y >= TopAt(x) - 12 - slack && y <= (IsLine ? TopAt(x) + 14 : LowAt(x)) + slack;

    // ------------------------------------------------------------------ making one

    /// <summary>A box with corners rounded like those of an icon.</summary>
    public static HomeMark FromBox(RectD r, double round)
    {
        double w = Math.Max(Least, r.Width), high = Math.Max(1, r.Height), c = M.Clamp(round, 0, Math.Min(w, high) / 2);
        int n = Math.Max(4, (int)Math.Round(w / Pitch));
        var top = new float[n + 1]; var low = new float[n + 1];
        for (int i = 0; i <= n; i++)
        {
            double d = Math.Min(i, n - i) * w / n, k = d >= c ? 0 : 1 - d / c;
            double fall = c * (1 - Math.Pow(Math.Max(0, 1 - Math.Pow(k, 2.5)), 1 / 2.5));
            top[i] = (float)(r.Y0 + fall); low[i] = (float)(r.Y0 + high - fall);
        }
        return new HomeMark(r.X0, w / n, top, low);
    }

    /// <summary>The corners an icon or a bar of this size usually has.</summary>
    public static double Corner(RectD r) => r.Width < 100 && r.Height > r.Width * .7 ? .34 * r.Width : Math.Min(24, r.Height / 2);

    /// <summary>
    /// What a finger has drawn: once round something (the ends come together), or along its upper edge. Null = too short to mean anything.
    /// </summary>
    /// <param name="calm">How much the finger trembles (dp): that much is taken out of the line.</param>
    public static HomeMark? Drawn(IReadOnlyList<V2> path, double calm = 0)
    {
        if (path.Count < 2) return null;
        if (calm > .2) path = Steady(path, calm);
        double x0 = path.Min(p => p.X), x1 = path.Max(p => p.X), y0 = path.Min(p => p.Y), y1 = path.Max(p => p.Y), w = x1 - x0, big = Math.Max(w, y1 - y0), way = 0;
        if (w < Least) return null;
        for (int i = 1; i < path.Count; i++) way += Far(path[i - 1], path[i]);
        bool round = IsRound(path, y1 - y0, way, big);
        int n = Math.Max(4, (int)Math.Round(w / Pitch));
        double step = w / n;
        var top = Enumerable.Repeat(float.MaxValue, n + 1).ToArray(); var low = Enumerable.Repeat(float.MinValue, n + 1).ToArray();
        void Along(V2 a, V2 b)
        {
            if (a.X > b.X) (a, b) = (b, a);
            int i0 = (int)Math.Ceiling((a.X - x0) / step - 1e-6), i1 = (int)Math.Floor((b.X - x0) / step + 1e-6);
            for (int i = Math.Max(0, i0); i <= Math.Min(n, i1); i++)
            {
                float y = (float)(b.X - a.X < 1e-9 ? a.Y : M.Lerp(a.Y, b.Y, M.Clamp((x0 + i * step - a.X) / (b.X - a.X), 0, 1)));
                top[i] = Math.Min(top[i], y); low[i] = Math.Max(low[i], y);
                if (b.X - a.X < 1e-9) { top[i] = Math.Min(top[i], (float)Math.Min(a.Y, b.Y)); low[i] = Math.Max(low[i], (float)Math.Max(a.Y, b.Y)); }
            }
        }
        for (int i = 1; i < path.Count; i++) Along(path[i - 1], path[i]);
        if (round) Along(path[^1], path[0]);
        for (int i = 1; i <= n; i++) if (top[i] == float.MaxValue) (top[i], low[i]) = (top[i - 1], low[i - 1]);
        for (int i = n - 1; i >= 0; i--) if (top[i] == float.MaxValue) (top[i], low[i]) = (top[i + 1], low[i + 1]);
        return new HomeMark(x0, step, Calm(top), round ? Calm(low) : null);
    }

    /// <summary>The ends come together, or it goes most of the way round its middle.</summary>
    static bool IsRound(IReadOnlyList<V2> path, double high, double way, double big)
    {
        if (high <= 10 || way <= 1.7 * big) return false;
        double open = Far(path[0], path[^1]);
        if (open < Math.Max(16, .34 * big)) return true;
        if (open > .7 * big) return false;
        double mx = (path.Min(p => p.X) + path.Max(p => p.X)) / 2, my = (path.Min(p => p.Y) + path.Max(p => p.Y)) / 2, turned = 0;
        for (int i = 1; i < path.Count; i++)
        {
            double ax = path[i - 1].X - mx, ay = path[i - 1].Y - my, bx = path[i].X - mx, by = path[i].Y - my;
            turned += Math.Atan2(ax * by - ay * bx, ax * bx + ay * by);
        }
        return Math.Abs(turned) > 285 * Math.PI / 180;
    }

    /// <summary>The same way without the trembling of the finger, as long as it was.</summary>
    static List<V2> Steady(IReadOnlyList<V2> path, double calm)
    {
        double step = M.Clamp(calm / 3, .4, 1.5);
        var v = MarkStroke.Evenly(path, step);
        if (Far(v[^1], path[^1]) > .01) v.Add(path[^1]);
        int n = v.Count, reach = (int)Math.Ceiling(2.5 * calm / step);
        if (n < 4) return v;
        var weight = Enumerable.Range(0, reach + 1).Select(i => Math.Exp(-.5 * (i * step / calm) * (i * step / calm))).ToArray();
        var to = new List<V2>(n + 2);
        for (int i = 0; i < n; i++)
        {
            double x = 0, y = 0, sum = 0;
            for (int j = Math.Max(0, i - reach); j <= Math.Min(n - 1, i + reach); j++) { double k = weight[Math.Abs(i - j)]; x += k * v[j].X; y += k * v[j].Y; sum += k; }
            to.Add(new V2(x / sum, y / sum));
        }
        // This has drawn the ends in a little: the line goes on to where the finger was, the way it goes there.
        V2 Beyond(V2 end, V2 before, V2 finger)
        {
            double far = Far(before, end);
            if (far < .01) return end;
            V2 d = new((end.X - before.X) / far, (end.Y - before.Y) / far);
            double on = Math.Max(0, (finger.X - end.X) * d.X + (finger.Y - end.Y) * d.Y);
            return new V2(end.X + d.X * on, end.Y + d.Y * on);
        }
        int back = Math.Min(n - 1, reach);
        V2 first = Beyond(to[0], to[back], v[0]), last = Beyond(to[^1], to[n - 1 - back], v[^1]);
        to.Insert(0, first); to.Add(last);
        return to;
    }

    static double Far(V2 a, V2 b) { var d = a - b; return Math.Sqrt(d.X * d.X + d.Y * d.Y); }

    /// <summary>Takes out the trembling of a finger, a little; steep parts stay as they are.</summary>
    static float[] Calm(float[] v)
    {
        var r = (float[])v.Clone();
        for (int i = 1; i < v.Length - 1; i++)
        {
            double sum = 0, n = 0;
            for (int j = Math.Max(0, i - 2); j <= Math.Min(v.Length - 1, i + 2); j++)
            {
                double k = 3 - Math.Abs(i - j), d = Math.Abs(v[j] - v[i]) / Pitch;
                k /= 1 + d * d / 9; sum += v[j] * k; n += k;
            }
            r[i] = (float)(sum / n);
        }
        return r;
    }

    /// <summary>From edges found in a picture, both given at every place from x0 on.</summary>
    public static HomeMark? FromEdges(double x0, double step, float[] top, float[]? low) =>
        top.Length < 3 || !(step > 0) || step * (top.Length - 1) < Least || (low is not null && low.Length != top.Length) ? null : new HomeMark(x0, step, top, low);

    // ------------------------------------------------------------------ altering it

    /// <summary>
    /// The same without what is too fine for snow: spikes are cut off and clefts bridged, as if a ball had been rolled over it and under it.
    /// Icons, bars and other even shapes stay as they are; one that is drawn like a splash gets one soft line over the whole of it.
    /// </summary>
    public HomeMark Smoothed()
    {
        // Fine steps: a ball that rolls round the end of a steep edge must not lift it.
        const int Fine = 4;
        double r = M.Clamp(.6 * Width, 8, 34), step = Step / Fine;
        int k = (int)Math.Floor(r / step), spike = Math.Max(1, (int)Math.Round(2.2 / step)), near = (int)Math.Round(7 / step);
        var ball = new double[k + 1];
        for (int d = 0; d <= k; d++) ball[d] = Math.Sqrt(Math.Max(0, r * r - d * step * d * step));
        var top = Rolled(_top, -1); var low = _low is null ? null : Rolled(_low, 1);
        if (low is not null) for (int i = 0; i < low.Length; i++) low[i] = Math.Max(low[i], top[i]);
        return new HomeMark(X0, Step, top, low);

        float[] Rolled(float[] edge, int outward)
        {
            int n = (edge.Length - 1) * Fine + 1;
            var h = new double[n];                                        // how far the edge stands out
            for (int i = 0; i < n; i++) h[i] = outward * (i % Fine == 0 ? edge[i / Fine] : M.Lerp(edge[i / Fine], edge[i / Fine + 1], i % Fine / (double)Fine));
            var cut = Slid(Slid(h, spike, -1), spike, 1);
            // The middle of the ball wherever it may be, also beyond both ends; then the lowest that it reaches down to from there.
            var over = new double[n + 2 * k];
            for (int j = 0; j < over.Length; j++)
            {
                double most = double.NegativeInfinity;
                for (int i = Math.Max(0, j - 2 * k); i <= Math.Min(n - 1, j); i++) most = Math.Max(most, cut[i] + ball[Math.Abs(j - k - i)]);
                over[j] = most;
            }
            var even = new double[n]; var changed = new double[n];
            for (int i = 0; i < n; i++)
            {
                double least = double.PositiveInfinity, steep = Math.Abs(h[Math.Min(n - 1, i + 1)] - h[Math.Max(0, i - 1)]) / 2;
                for (int d = -k; d <= k; d++) least = Math.Min(least, over[i + k + d] - ball[Math.Abs(d)]);
                // What is less than this comes from the steps, not from the thing.
                double by = least - h[i], slack = .25 + steep;
                even[i] = h[i] + Math.Sign(by) * Math.Max(0, Math.Abs(by) - slack);
                changed[i] = M.Clamp((Math.Abs(by) - slack) / .6, 0, 1);
            }
            // Where something was taken out the line is made soft; what was even before is left alone.
            var mask = Slid(changed, near, 1);
            for (int pass = 0; pass < 80; pass++)
            {
                double before = even[0];
                for (int i = 1; i < n - 1; i++) { double was = even[i]; even[i] = M.Lerp(was, (before + 2 * was + even[i + 1]) / 4, mask[i]); before = was; }
            }
            return [.. Enumerable.Range(0, edge.Length).Select(i => (float)(even[i * Fine] * outward))];
        }
    }

    /// <summary>For each place the most (sign 1) or the least (sign -1) within r of it.</summary>
    static double[] Slid(double[] v, int r, int sign)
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

    /// <summary>With this upper edge instead, given at the same places.</summary>
    internal HomeMark With(float[] top) => new(X0, Step, top, _low is null ? null : [.. _low.Select((l, i) => Math.Max(l, top[i]))]);

    public HomeMark Scaled(double k) => k == 1 ? this : new HomeMark(X0 * k, Step * k, [.. _top.Select(y => (float)(y * k))], _low is null ? null : [.. _low.Select(y => (float)(y * k))]);

    /// <summary>The part between two places of its row, or null when that is too narrow.</summary>
    HomeMark? Part(int from, int to) => (to - from) * Step < Least ? null : new HomeMark(X0 + from * Step, Step, _top[from..(to + 1)], _low?[from..(to + 1)]);

    /// <summary>What is left when a round rubber has gone along this path. The same one when it did not touch it.</summary>
    public IReadOnlyList<HomeMark> Rubbed(IReadOnlyList<V2> path, double r)
    {
        var gone = new bool[_top.Length];
        bool any = false;
        for (int i = 0; i < gone.Length; i++)
        {
            // The snow on it and the upper part of it are rubbed out, not the whole of a large widget.
            double x = X0 + i * Step, a = _top[i] - 10, b = Math.Min(_low?[i] ?? _top[i] + 6, _top[i] + 60);
            for (int j = 0; j < path.Count && !gone[i]; j++) gone[i] = Hits(path[Math.Max(0, j - 1)], path[j], x, a, Math.Max(a, b), r);
            any |= gone[i];
        }
        if (!any) return [this];
        var left = new List<HomeMark>();
        for (int i = 0; i < gone.Length; i++)
        {
            if (gone[i]) continue;
            int from = i;
            while (i + 1 < gone.Length && !gone[i + 1]) i++;
            if (Part(from, i) is { } part) left.Add(part);
        }
        // Rubbing over the most of an icon means all of it.
        return Width < 100 && left.Sum(m => m.Width) < .5 * Width ? [] : left;
    }

    /// <summary>Whether a circle going from p to q comes over the upright line at x between the heights a and b.</summary>
    static bool Hits(V2 p, V2 q, double x, double a, double b, double r)
    {
        int n = Math.Max(1, (int)(Far(p, q) / 3));
        for (int i = 0; i <= n; i++)
        {
            double px = M.Lerp(p.X, q.X, i / (double)n), py = M.Lerp(p.Y, q.Y, i / (double)n), dx = px - x, dy = py - M.Clamp(py, a, b);
            if (dx * dx + dy * dy < r * r) return true;
        }
        return false;
    }

    /// <summary>
    /// A line drawn along an edge that is marked already puts that right: where it goes, it counts, and beside it the edge stays as it was.
    /// Null = the two have nothing to do with each other.
    /// </summary>
    public HomeMark? Corrected(HomeMark line)
    {
        double a = Math.Max(X0, line.X0), b = Math.Min(X1, line.X1);
        if (b - a < Math.Min(8, .5 * Math.Min(Width, line.Width))) return null;
        double apart = 0; int m = 0;
        for (double x = a; x <= b; x += Pitch, m++) apart += Math.Abs(TopAt(x) - line.TopAt(x));
        if (apart / m > Math.Max(12, Math.Min(26, .4 * (Y1 - Y0)))) return null;
        // Only ends of some length are kept from the old one.
        double x0 = line.X0 - X0 >= Least ? X0 : line.X0, x1 = X1 - line.X1 >= Least ? X1 : line.X1;
        int n = Math.Max(4, (int)Math.Round((x1 - x0) / Pitch));
        double step = (x1 - x0) / n;
        var top = new float[n + 1]; var low = _low is null ? null : new float[n + 1];
        for (int i = 0; i <= n; i++)
        {
            double x = x0 + i * step, y = x >= line.X0 && x <= line.X1 ? line.TopAt(x) : TopAt(x);
            top[i] = (float)y;
            if (low is not null) low[i] = (float)Math.Max(y, LowAt(x));
        }
        return new HomeMark(x0, step, Calm(top), low);
    }

    /// <summary>Whether this one takes the place of the other: they are about the same thing.</summary>
    public bool Replaces(HomeMark o)
    {
        double wide = Math.Min(X1, o.X1) - Math.Max(X0, o.X0), least = Math.Min(Width, o.Width);
        if (wide < .5 * least) return false;
        double high = Math.Min(Y1, o.Y1) - Math.Max(Y0, o.Y0), low = Math.Max(1, Math.Min(Y1 - Y0, o.Y1 - o.Y0));
        return IsLine || o.IsLine ? Math.Abs(Y0 - o.Y0) < 22 : high > .5 * low;
    }

    // ------------------------------------------------------------------ for the snow, and to keep it

    /// <summary>
    /// The line snow lies on, given at the same places as the upper edge. An even thing keeps its own edge, and so does a line drawn by hand.
    /// Many icons are little pictures, though (a camera with its button, a pair of headphones): snow does not climb every tip of them. What is
    /// narrow sticks out of it, and over the rest it lies in one soft curve.
    /// </summary>
    public IReadOnlyList<float> Lie => _lie ??= Lies();
    float[]? _lie;

    float[] Lies()
    {
        int n = _top.Length;
        if (IsLine || n < 9 || IsEven() || IsDome()) return _top;
        double w = Width;
        // Tips that are narrower than this are left out; in a wide widget only those of the size of an ear.
        int tip = Math.Max(1, (int)Math.Round(Math.Min(.21 * w, 13) / Step));
        var h = Slid(Slid([.. _top.Select(y => (double)-y)], tip, -1), tip, 1);
        // Soft, and at both ends it goes on the way it came there.
        double soft = Math.Min(.13 * w, 9) / Step; int far = Math.Min(n - 1, (int)Math.Ceiling(3 * soft));
        double At(int i) => i < 0 ? 2 * h[0] - h[-i] : i > n - 1 ? 2 * h[n - 1] - h[2 * (n - 1) - i] : h[i];
        var line = new float[n];
        for (int i = 0; i < n; i++)
        {
            double sum = 0, all = 0;
            for (int d = -far; d <= far; d++) { double k = Math.Exp(-.5 * d * d / (soft * soft)); sum += k * At(i + d); all += k; }
            line[i] = (float)-(sum / all);
        }
        return line;
    }

    /// <summary>Level from corner to corner, whether these are round or not: an icon of the usual kind, a bar, a widget.</summary>
    bool IsEven()
    {
        int n = _top.Length, a = (int)(n * .3), b = n - 1 - a;
        var mid = _top[a..(b + 1)].Order().ToArray();
        float level = mid[mid.Length / 2];
        if (mid[^1] - level > 1.3 || _top.Any(y => y < level - 1.3)) return false;
        // Towards the ends it only goes down.
        for (int i = b; i < n - 1; i++) if (_top[i + 1] < _top[i] - .8) return false;
        for (int i = a; i > 0; i--) if (_top[i - 1] < _top[i] - .8) return false;
        return true;
    }

    /// <summary>One round back without a tip or a hollow, like a ball.</summary>
    bool IsDome()
    {
        double Way(int i) => Math.Atan2(_top[i + 1] - _top[i], Step) * 180 / Math.PI;
        int over = Math.Max(1, (int)Math.Round(6 / Step));
        for (int i = 0; i + over < _top.Length - 1; i++)
        {
            double a = Way(i), b = Way(i + over);
            if (Math.Abs(a) < 62 && Math.Abs(b) < 62 && b - a is < -5 or > 27) return false;
        }
        return true;
    }

    /// <summary>As a place for snow and cats, moved sideways by <paramref name="dx"/>.</summary>
    public Surface ToSurface(string id, double dx = 0)
    {
        double crest = Lie.Min();
        return new(id, SurfaceKind.Widget, X0 + dx, X1 + dx, crest) { Edge = _edge ??= [.. Lie.Select(y => (float)(y - crest))] };
    }

    /// <summary>All of it in a short row of numbers: where it begins, the distance between the places, how many there are, and the edges.</summary>
    public double[] Write()
    {
        var v = new List<double> { Math.Round(X0, 1), Math.Round(Step, 4), _top.Length, Math.Round(Y0, 1) };
        v.AddRange(_top.Select(y => Math.Round(y - Y0, 1)));
        if (_low is not null) v.AddRange(_low.Select(y => Math.Round(y - Y0, 1)));
        return [.. v];
    }

    /// <summary>What <see cref="Write"/> gave; four numbers are the two corners of a box, as older versions kept them. Null = something else.</summary>
    public static HomeMark? Read(IReadOnlyList<double> v)
    {
        if (v.Any(x => !double.IsFinite(x) || Math.Abs(x) > 8000)) return null;
        if (v.Count == 4) return v[2] - v[0] < Least || v[3] <= v[1] ? null : new RectD(v[0], v[1], v[2], v[3]) is var r ? FromBox(r, Corner(r)) : null;
        if (v.Count < 7 || v[1] <= .05 || v[2] != Math.Floor(v[2]) || v[2] < 3) return null;
        int n = (int)v[2];
        if (v.Count != 4 + n && v.Count != 4 + 2 * n) return null;
        float[] At(int from) => [.. Enumerable.Range(from, n).Select(i => (float)(v[3] + v[i]))];
        return FromEdges(v[0], v[1], At(4), v.Count == 4 + n ? null : At(4 + n));
    }
}

/// <summary>The marks of one page while the user works on them, with every step to go back.</summary>
public sealed class HomeMarks
{
    List<HomeMark> _now = [];
    readonly Stack<List<HomeMark>> _was = [];

    public IReadOnlyList<HomeMark> Now => _now;
    public bool CanUndo => _was.Count > 0;

    public void Start(IEnumerable<HomeMark> marks) { _now = [.. marks]; _was.Clear(); }

    void Change(List<HomeMark> to) { _was.Push(_now); _now = to; }

    public void Undo() { if (_was.Count > 0) _now = _was.Pop(); }

    /// <summary>All at once, e.g. those that were found.</summary>
    public void Set(IEnumerable<HomeMark> marks) => Change([.. marks]);

    /// <summary>Puts one in the place of those that mean the same thing.</summary>
    public void Put(HomeMark m) => Change([.. _now.Where(o => !m.Replaces(o)), m]);

    /// <summary>A line goes into the edges it was drawn along, or is one of its own; a shape takes the place of what was there.</summary>
    public void Draw(HomeMark m)
    {
        if (!m.IsLine) { Put(m); return; }
        var next = new List<HomeMark>();
        var line = m;
        // Along two neighbours at once: the line joins them.
        foreach (var o in _now) if (o.Corrected(line) is { } both) line = both; else next.Add(o);
        next.Add(line);
        Change(next);
    }

    /// <summary>Takes in a stroke of the finger, as one step to go back. False = nothing changes.</summary>
    public bool Take(MarkStroke s)
    {
        switch (s.What)
        {
            case MarkStroke.Kind.Things or MarkStroke.Kind.Shape: Change([.. _now.Where(o => !s.Marks.Any(m => m.Replaces(o))), .. s.Marks]); return true;
            case MarkStroke.Kind.Line: Draw(s.Marks[0]); return true;
            default: return false;
        }
    }

    /// <summary>Takes away the one at this point (the smallest, if there are several). False = there is none.</summary>
    public bool Take(double x, double y)
    {
        if (_now.Where(m => m.Holds(x, y)).MinBy(m => m.Width * (m.Y1 - m.Y0 + 20)) is not { } hit) return false;
        Change([.. _now.Where(m => m != hit)]);
        return true;
    }

    /// <summary>Rubs along a path. False = nothing was there.</summary>
    public bool Rub(IReadOnlyList<V2> path, double r)
    {
        var next = _now.SelectMany(m => m.Rubbed(path, r)).ToList();
        if (next.Count == _now.Count && next.Zip(_now).All(p => ReferenceEquals(p.First, p.Second))) return false;
        Change(next);
        return true;
    }
}
