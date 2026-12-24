namespace CatPet.Engine;

/// <summary>
/// Finds the icons and widgets in a picture of a phone's home screen (a screenshot the user has chosen), so that snow can lie on them and
/// cats can sit there. Nothing is read: it only looks for frames of one size that stand in even rows, and for long bars.
/// <see cref="At"/> and <see cref="Bar"/> are for what the user adds by hand. All positions are in pixels of the given picture.
/// </summary>
public sealed class HomePicture
{
    /// <summary>The search works on a copy this many pixels wide, about one for each dp.</summary>
    const int Wide = 360;

    readonly int _w, _h;
    readonly double _zoom;
    /// <summary>How strong an edge is at each pixel, 0..1: lying ones (with their sums along the row) and standing ones (down the column).</summary>
    readonly float[] _lie, _stand;
    readonly double[] _lieSum, _standSum;
    readonly sbyte[] _sign;

    readonly List<RectD> _found = [];
    /// <summary>What was found: icons (square) and bars, without the user's help.</summary>
    public IReadOnlyList<RectD> Found => _found;

    /// <summary>The width of an icon, and the columns and rows they stand in (0 and empty when there is no grid to be seen).</summary>
    public double IconSize { get; private set; }
    double[] _cols = [], _rows = [];
    double _pitch;

    /// <summary>The picture as 0xAARRGGBB.</summary>
    public HomePicture(uint[] px, int width, int height)
    {
        if (width < 100 || height < 100 || px.Length < width * height) throw new ArgumentException("too small");
        _zoom = width / (double)Wide; _w = Wide; _h = (int)(height / _zoom);
        var rgb = new float[_w * _h * 3];
        for (int y = 0; y < _h; y++)
        {
            int y0 = (int)(y * _zoom), y1 = Math.Min(height, Math.Max(y0 + 1, (int)((y + 1) * _zoom)));
            for (int x = 0; x < _w; x++)
            {
                int x0 = (int)(x * _zoom), x1 = Math.Min(width, Math.Max(x0 + 1, (int)((x + 1) * _zoom)));
                float r = 0, g = 0, b = 0;
                for (int j = y0; j < y1; j++)
                    for (int i = x0; i < x1; i++) { uint c = px[j * width + i]; r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; }
                int k = (y * _w + x) * 3, n = (y1 - y0) * (x1 - x0);
                rgb[k] = r / n; rgb[k + 1] = g / n; rgb[k + 2] = b / n;
            }
        }
        _lie = new float[_w * _h]; _stand = new float[_w * _h]; _sign = new sbyte[_w * _h];
        for (int y = 1; y < _h - 1; y++)
            for (int x = 1; x < _w - 1; x++)
            {
                int k = y * _w + x;
                float v = 0, u = 0, s = 0;
                for (int c = 0; c < 3; c++)
                {
                    float dv = rgb[(k + _w) * 3 + c] - rgb[(k - _w) * 3 + c], du = rgb[(k + 1) * 3 + c] - rgb[(k - 1) * 3 + c];
                    v = Math.Max(v, Math.Abs(dv)); u = Math.Max(u, Math.Abs(du)); s += dv;
                }
                _lie[k] = Math.Min(1, v / 30); _stand[k] = Math.Min(1, u / 30);
                _sign[k] = (sbyte)Math.Sign(s);
            }
        _lieSum = new double[(_w + 1) * _h]; _standSum = new double[_w * (_h + 1)];
        for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
            {
                // An edge may be a pixel off.
                float l = _lie[y * _w + x], s = _stand[y * _w + x];
                if (y > 0) l = Math.Max(l, _lie[(y - 1) * _w + x]);
                if (y < _h - 1) l = Math.Max(l, _lie[(y + 1) * _w + x]);
                if (x > 0) s = Math.Max(s, _stand[y * _w + x - 1]);
                if (x < _w - 1) s = Math.Max(s, _stand[y * _w + x + 1]);
                _lieSum[y * (_w + 1) + x + 1] = _lieSum[y * (_w + 1) + x] + l;
                _standSum[(y + 1) * _w + x] = _standSum[y * _w + x] + s;
            }
        Search();
    }

    /// <summary>Mean strength of the lying edge at y between x0 and x1, and of the standing edge at x between y0 and y1.</summary>
    double Lying(int y, double x0, double x1)
    {
        int a = Math.Clamp((int)Math.Round(x0), 0, _w), b = Math.Clamp((int)Math.Round(x1), 0, _w);
        return y < 0 || y >= _h || b <= a ? 0 : (_lieSum[y * (_w + 1) + b] - _lieSum[y * (_w + 1) + a]) / (b - a);
    }
    double Standing(int x, double y0, double y1)
    {
        int a = Math.Clamp((int)Math.Round(y0), 0, _h), b = Math.Clamp((int)Math.Round(y1), 0, _h);
        return x < 0 || x >= _w || b <= a ? 0 : (_standSum[b * _w + x] - _standSum[a * _w + x]) / (b - a);
    }

    /// <summary>
    /// How much it looks like the frame of an icon of size s, centred at cx with its upper edge at y: an edge on each side, along its
    /// straight part, and calm just outside.
    /// </summary>
    double Frame(double cx, int y, double s)
    {
        int l = (int)Math.Round(cx - s / 2), r = (int)Math.Round(cx + s / 2), b = (int)Math.Round(y + s);
        if (l < 1 || r >= _w - 1 || y < 1 || b >= _h - 1) return 0;
        double x0 = cx - s * .27, x1 = cx + s * .27, y0 = y + s * .23, y1 = y + s * .77;
        double top = Lying(y, x0, x1) - .5 * Lying(y - 5, x0, x1), bottom = Lying(b, x0, x1) - .5 * Lying(b + 5, x0, x1);
        double left = Standing(l, y0, y1) - .5 * Standing(l - 5, y0, y1), right = Standing(r, y0, y1) - .5 * Standing(r + 5, y0, y1);
        double low = Math.Min(Math.Min(top, bottom), Math.Min(left, right));
        return Math.Max(0, (top + bottom + left + right - low) / 3 * .6 + low * .4);
    }

    /// <summary>Something like a word below an icon: many upright strokes in one line, and calm above and below them.</summary>
    double Word(double cx, double under)
    {
        double best = 0;
        for (double x = cx - 24; x <= cx + 4; x += 4)
        {
            double sum = 0, round = 0;
            for (int i = 0; i < 20; i++)
            {
                sum += Standing((int)(x + i), under + 9, under + 18);
                round += Standing((int)(x + i), under + 2, under + 6) + Standing((int)(x + i), under + 24, under + 30);
            }
            best = Math.Max(best, (sum - round * .4) / 20);
        }
        return best;
    }

    static double Over(double f) => Math.Max(0, f - .34) * Math.Max(0, f - .34);

    void Search()
    {
        int from = (int)(_h * .05), dock = (int)(_h * .82), till = (int)(_h * .965);
        // The size and the columns that make the most frames: on every phone the columns stand evenly about the middle.
        double best = 0, size = 0, step = 0; int cols = 0;
        var frame = new double[_h];
        for (int s = (int)(_w * .115); s <= _w * .19; s++)
            for (int n = 3; n <= 6; n++)
                for (int d = (int)Math.Max(s * 1.12, _w * .5 / (n - 1)); d <= (_w - s - 6) / (double)(n - 1); d += 2)
                {
                    double sum = Rows(s, n, d, from, dock, frame, null);
                    if (sum > best) (best, size, cols, step) = (sum, s, n, d);
                }
        if (best < .05) { Bars(from, till); return; }
        // To the pixel.
        double b0 = 0, s0 = size, d0 = step;
        for (double s = s0 - 1; s <= s0 + 1; s++)
            for (double d = d0 - 2; d <= d0 + 2; d += .5)
            {
                double sum = Rows(s, cols, d, from, dock, frame, null);
                if (sum > b0) (b0, size, step) = (sum, s, d);
            }
        IconSize = size * _zoom;
        _cols = [.. Enumerable.Range(0, cols).Select(i => _w / 2.0 + (i - (cols - 1) / 2.0) * step)];
        var rows = new List<int>();
        Rows(size, cols, step, from, dock, frame, rows);
        rows.Sort();
        _rows = [.. rows.Select(y => (double)y)];
        _pitch = Pitch(rows, size);
        if (_pitch > 0)
        {
            // Rows of icons without a frame are where the distance between the others says.
            var all = new List<double>(_rows);
            double first = rows[0];
            for (double y = first - _pitch; y > from; y -= _pitch) all.Add(y);
            for (double y = first; y < dock - size * .4; y += _pitch) if (all.All(r => Math.Abs(r - y) > size * .5)) all.Add(y);
            all.Sort();
            _rows = [.. all];
        }
        foreach (double y in _rows)
            foreach (double x in _cols)
            {
                int top = Settle(x, y, size);
                double f = Frame(x, top, size);
                // A picture without a frame counts when there is something to see and a word below it.
                // The word must stand out, too: a drawing on the wallpaper is as full of strokes above and below that line.
                if (f > .5 || (f > .34 && Word(x, top + size) > .3) || (Busy(x, y, size) > .16 && Word(x, y + size) > .42))
                    _found.Add(new RectD(x - size / 2, f > .3 ? top : y, x + size / 2, (f > .3 ? top : y) + size));
            }
        Dock(dock, till, size);
        Bars(from, till);
        for (int i = 0; i < _found.Count; i++) _found[i] = Out(_found[i]);
    }

    /// <summary>The rows in which these columns have the most frames, best first; returns how good they are together.</summary>
    double Rows(double s, int n, double d, int from, int to, double[] frame, List<int>? rows)
    {
        double left = _w / 2.0 - (n - 1) / 2.0 * d;
        for (int y = from; y < to; y++)
        {
            double sum = 0;
            for (int i = 0; i < n; i++) sum += Over(Frame(left + i * d, y, s));
            frame[y] = sum;
        }
        double total = 0;
        int gap = (int)(s * 1.3);
        for (int k = 0; k < 8; k++)
        {
            int at = from;
            for (int y = from; y < to; y++) if (frame[y] > frame[at]) at = y;
            if (frame[at] < .03) break;
            total += frame[at]; rows?.Add(at);
            Array.Clear(frame, Math.Max(from, at - gap), Math.Min(to, at + gap) - Math.Max(from, at - gap));
        }
        return total;
    }

    /// <summary>The distance between rows that fits those found, 0 = unknown.</summary>
    static double Pitch(List<int> rows, double size)
    {
        double best = 0, pitch = 0;
        for (int i = 0; i < rows.Count; i++)
            for (int j = i + 1; j < rows.Count; j++)
                for (int k = 1; k <= 5; k++)
                {
                    double p = (rows[j] - rows[i]) / (double)k;
                    if (p < size * 1.35 || p > size * 2.7) continue;
                    double hits = rows.Count(r => { double u = (r - rows[i]) / p; return Math.Abs(u - Math.Round(u)) * p < 3.5; }) - k * .01;
                    if (hits > best) (best, pitch) = (hits, p);
                }
        return pitch;
    }

    /// <summary>The best place for the frame close to where it should be.</summary>
    int Settle(double x, double y, double size)
    {
        int at = (int)Math.Round(y); double best = -1;
        for (int j = at - 4; j <= at + 4; j++) if (Frame(x, j, size) is var f && f > best) (best, at) = (f, j);
        return at;
    }

    double Busy(double x, double y, double s)
    {
        double sum = 0; int n = 0;
        for (double j = y + 2; j < y + s - 2; j += 2) { sum += Lying((int)j, x - s * .42, x + s * .42); n++; }
        return n == 0 ? 0 : sum / n;
    }

    /// <summary>The lowest row has its own columns, and no words.</summary>
    void Dock(int from, int till, double size)
    {
        double best = 0, d0 = 0; int n0 = 0, y0 = 0;
        for (int n = 2; n <= 6; n++)
            for (double d = size * 1.12; d <= Math.Min((_w - size - 6) / (n - 1), size * 2.6); d++)
            {
                double left = _w / 2.0 - (n - 1) / 2.0 * d;
                for (int y = from - (int)(size * .3); y < till - size; y++)
                {
                    double sum = 0;
                    for (int i = 0; i < n; i++) sum += Over(Frame(left + i * d, y, size));
                    if (sum > best) (best, d0, n0, y0) = (sum, d, n, y);
                }
            }
        if (best < .05) return;
        double l0 = _w / 2.0 - (n0 - 1) / 2.0 * d0;
        int seen = Enumerable.Range(0, n0).Count(i => Frame(l0 + i * d0, y0, size) > .42);
        for (int i = 0; i < n0; i++)
            // Between others there is one, too, even if it has no frame.
            if (Frame(l0 + i * d0, y0, size) > .42 || (seen >= 2 && Busy(l0 + i * d0, y0, size) > .1))
                _found.Add(new RectD(l0 + i * d0 - size / 2, y0, l0 + i * d0 + size / 2, y0 + size));
        _rows = [.. _rows.Where(r => r < y0 - size * 1.1), y0];
        _dock = [.. Enumerable.Range(0, n0).Select(i => l0 + i * d0)];
        _dockY = y0;
    }
    double[] _dock = [];
    double _dockY = double.MaxValue;

    // ------------------------------------------------------------------ bars

    /// <summary>Long level edges with another one below them: search bars, clocks with a frame, cards.</summary>
    void Bars(int from, int till)
    {
        var runs = new List<(int Y, int X0, int X1, double E)>();
        for (int y = from; y < till; y++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int start = -1, miss = 0, last = -1; double sum = 0;
                for (int x = 1; x < _w; x++)
                {
                    int k = y * _w + x;
                    bool on = x < _w - 1 && _lie[k] > .1 && _sign[k] == sign;
                    if (on) { if (start < 0) { start = x; sum = 0; } last = x; miss = 0; sum += _lie[k]; }
                    else if (start >= 0 && (++miss > 3 || x == _w - 1))
                    {
                        if (last - start > _w * .3) runs.Add((y, start, last, sum));
                        start = -1; miss = 0;
                    }
                }
            }
        // The strongest line of each group of neighbours.
        var lines = new List<(int Y, int X0, int X1, double E)>();
        foreach (var r in runs.OrderByDescending(r => r.E))
            if (!lines.Any(l => Math.Abs(l.Y - r.Y) < 5 && Math.Min(l.X1, r.X1) - Math.Max(l.X0, r.X0) > .5 * (r.X1 - r.X0))) lines.Add(r);
        lines.Sort((a, b) => a.Y.CompareTo(b.Y));
        var taken = new HashSet<int>();
        for (int i = 0; i < lines.Count; i++)
        {
            if (taken.Contains(i)) continue;
            var a = lines[i];
            for (int j = i + 1; j < lines.Count; j++)
            {
                var b = lines[j];
                if (b.Y - a.Y < 22) continue;
                if (b.Y - a.Y > _h * .45) break;
                if (Math.Abs(a.X0 - b.X0) > 16 || Math.Abs(a.X1 - b.X1) > 16) continue;
                float weak = (float)Math.Max(.12, .45 * a.E / (a.X1 - a.X0));
                int mid = (a.Y + b.Y) / 2, l = Corner(a.X0 + 4, -1, a.Y, mid, weak), r = Corner(a.X1 - 4, 1, a.Y, mid, weak);
                double y0 = a.Y + (b.Y - a.Y) * .35, y1 = a.Y + (b.Y - a.Y) * .65;
                if (!Upright(ref l, 1, y0, y1) || !Upright(ref r, -1, y0, y1)) continue;
                if (l < _w * .02 && r > _w * .98) continue;          // from edge to edge: a band in the wallpaper, not a thing on it
                var bar = new RectD(l, a.Y, r, b.Y);
                taken.Add(j);
                // What was taken for icons inside it was not.
                _found.RemoveAll(q => (q.X0 + q.X1) / 2 > bar.X0 && (q.X0 + q.X1) / 2 < bar.X1 && (q.Y0 + q.Y1) / 2 > bar.Y0 && (q.Y0 + q.Y1) / 2 < bar.Y1);
                if (!_found.Any(q => q.X1 - q.X0 > IconSize / _zoom * 1.4 && Math.Abs(q.Y0 - bar.Y0) < 20 && q.X0 < bar.X1 && q.X1 > bar.X0)) _found.Add(bar);
                break;
            }
        }
        if (IconSize == 0) for (int i = 0; i < _found.Count; i++) _found[i] = Out(_found[i]);
    }

    /// <summary>Whether there is an upright edge here or a little further in; x becomes its place.</summary>
    bool Upright(ref int x, int inward, double y0, double y1)
    {
        double most = 0; int at = x;
        for (int i = -1; i < 6; i++) if (Standing(x + inward * i, y0, y1) is var s && s > most + .02) (most, at) = (s, x + inward * i);
        x = at;
        return most > .2;
    }

    /// <summary>
    /// Follows the outline of a bar from a point of its upper edge outward, round the corner, down to the middle of its side. Returns how
    /// far out it goes. An edge below <paramref name="weak"/> is not the bar's.
    /// </summary>
    int Corner(int x, int dir, int top, int mid, float weak)
    {
        int y = top, end = x, miss = 0;
        for (int k = x; k > 0 && k < _w - 1 && y < mid; k += dir)
        {
            int at = -1; float most = weak;
            // It may drop quickly where the corner becomes the side, but it does not go back up.
            for (int j = Math.Max(1, y - 1); j <= Math.Min(mid, y + 2 + Math.Abs(k - x) / 3); j++)
            {
                float e = Math.Max(_lie[j * _w + k], _stand[j * _w + k]);
                if (e > most * 1.6f || (at < 0 && e > most)) (most, at) = (e, j);
            }
            if (at < 0) { if (++miss > 1) break; continue; }
            miss = 0; end = k; y = Math.Max(y, at);
        }
        return end;
    }

    // ------------------------------------------------------------------ by hand

    RectD Out(RectD r) => new(r.X0 * _zoom, r.Y0 * _zoom, r.X1 * _zoom, r.Y1 * _zoom);

    /// <summary>The icon meant by a tap at this point: the frame round it, or else its place in the grid.</summary>
    public RectD At(double x, double y)
    {
        x /= _zoom; y /= _zoom;
        double s = IconSize > 0 ? IconSize / _zoom : _w * .145, best = 0, bx = 0, by = 0;
        for (double cx = x - s * .5; cx <= x + s * .5; cx++)
            for (int top = (int)(y - s); top <= y; top++)
            {
                // Nearer to the finger is better.
                double f = Frame(cx, top, s) - .0035 * (Math.Abs(cx - x) + Math.Abs(top + s / 2 - y));
                if (f > best) (best, bx, by) = (f, cx, top);
            }
        if (best < .3)
        {
            var cols = Math.Abs(y - _dockY - s / 2) < s ? _dock : _cols;
            bx = cols.Length > 0 && cols.MinBy(c => Math.Abs(c - x)) is var c && Math.Abs(c - x) < s * .7 ? c : x;
            by = _rows.Length > 0 && _rows.MinBy(r => Math.Abs(r + s / 2 - y)) is var r && Math.Abs(r + s / 2 - y) < s * .75 ? r : y - s / 2;
        }
        return Out(new RectD(bx - s / 2, by, bx + s / 2, by + s));
    }

    /// <summary>A bar whose upper edge the user has drawn a finger along, from x0 to x1 at about y.</summary>
    public RectD Bar(double x0, double x1, double y)
    {
        double a = Math.Min(x0, x1) / _zoom, b = Math.Max(x0, x1) / _zoom, mid = y / _zoom;
        int top = (int)mid; double best = .16;
        for (int j = (int)mid - 16; j <= mid + 16; j++)
            if (Lying(j, a + (b - a) * .15, b - (b - a) * .15) - .003 * Math.Abs(j - mid) is var e && e > best) (best, top) = (e, j);
        // Where the edge ends, if that is about where the finger was put down and lifted.
        double inside = Math.Min(28, (b - a) * .3);
        if (best > .2)
        {
            float weak = (float)Math.Max(.12, .45 * Lying(top, a + inside, b - inside));
            int l = Corner((int)(a + inside), -1, top, top + 24, weak), r = Corner((int)(b - inside), 1, top, top + 24, weak);
            if (Math.Abs(l - a) < 16) a = l;
            if (Math.Abs(r - b) < 16) b = r;
        }
        return Out(new RectD(a, top, Math.Max(b, a + 24), top + 40));
    }
}
