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
    public static HomeMark? Drawn(IReadOnlyList<V2> path)
    {
        if (path.Count < 2) return null;
        double x0 = path.Min(p => p.X), x1 = path.Max(p => p.X), y0 = path.Min(p => p.Y), y1 = path.Max(p => p.Y), w = x1 - x0, big = Math.Max(w, y1 - y0), way = 0;
        if (w < Least) return null;
        for (int i = 1; i < path.Count; i++) way += Far(path[i - 1], path[i]);
        bool round = y1 - y0 > 10 && way > 1.7 * big && Far(path[0], path[^1]) < Math.Max(16, .34 * big);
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
        return left;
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

    /// <summary>As a place for snow and cats, moved sideways by <paramref name="dx"/>.</summary>
    public Surface ToSurface(string id, double dx = 0) =>
        new(id, SurfaceKind.Widget, X0 + dx, X1 + dx, Y0) { Edge = _edge ??= [.. _top.Select(y => (float)(y - Y0))] };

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
