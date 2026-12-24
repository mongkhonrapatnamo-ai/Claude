namespace CatPet.Engine;

/// <summary>
/// What the user means by a stroke of the finger over the picture of the home screen: the things it went over or round, an edge put right, or
/// a line of its own. Nobody draws exactly on a phone, so whatever is known to stand there counts more than the line itself.
/// </summary>
public sealed class MarkStroke
{
    public enum Kind
    {
        /// <summary>It means nothing here.</summary>
        Nothing,
        /// <summary>Only things that are marked already.</summary>
        Had,
        /// <summary>One thing or several, each with its own true outline.</summary>
        Things,
        /// <summary>Something that is not known: the line drawn round it counts.</summary>
        Shape,
        /// <summary>A line on which snow is to lie; along the edge of something marked it puts that edge right.</summary>
        Line,
    }

    public Kind What { get; }
    /// <summary>What it adds.</summary>
    public IReadOnlyList<HomeMark> Marks { get; }

    MarkStroke(Kind what, params IReadOnlyList<HomeMark> marks) { What = what; Marks = marks; }

    /// <summary>Icons and small bars are chosen as a whole; in something higher than this a line may be drawn across.</summary>
    const double Small = 96;

    /// <param name="path">Where the finger went, in dp of the home screen.</param>
    /// <param name="calm">How much a finger trembles here (dp): less on a picture that is enlarged.</param>
    /// <param name="found">The things that are known to stand there.</param>
    /// <param name="now">What is marked already.</param>
    /// <param name="at">Finds what is at a place, also what is not among the known things; null = only these (quick, for while the finger moves).</param>
    /// <param name="inside">Finds the outline of what is inside a line drawn round it.</param>
    public static MarkStroke Of(IReadOnlyList<V2> path, double calm, IReadOnlyList<HomeMark> found, IReadOnlyList<HomeMark> now,
        Func<double, double, HomeMark?>? at = null, Func<IReadOnlyList<V2>, HomeMark?>? inside = null)
    {
        var way = Evenly(path, Step);
        if (way.Count < 4) return new(Kind.Nothing);
        var line = HomeMark.Drawn(path, calm);
        if (line is { IsLine: false })
        {
            var held = found.Where(m => Within(m, path)).ToList();
            if (held.Count > 0) return New(held);
            return new(Kind.Shape, inside?.Invoke(path) ?? line);
        }
        double x0 = way.Min(p => p.X), x1 = way.Max(p => p.X), y0 = way.Min(p => p.Y), y1 = way.Max(p => p.Y);
        bool lies = line is not null && y1 - y0 < Math.Max(1.2 * (x1 - x0), 14);
        // What is marked counts with the edge it has now, which need not be the one that was found.
        var all = now.Where(m => !m.IsLine).Concat(found.Where(f => !now.Any(f.Replaces))).ToList();
        var over = all.Where(m => Through(m, way) >= .3 * Math.Min(m.Width, High(m))).ToList();
        var along = all.Where(m => !over.Contains(m) && Follows(m, way)).ToList();
        var touched = over.Concat(along).ToList();
        if (lies && touched.Count > 0)
        {
            // Mostly beside things: a line of its own that begins or ends at one.
            double shared = touched.Sum(m => Math.Max(0, Math.Min(x1, m.X1) - Math.Max(x0, m.X0)));
            if (x1 - x0 > 80 && shared < .3 * (x1 - x0)) return new(Kind.Line, line!);
            if (touched.Count == 1 && now.Contains(touched[0]))
            {
                var m = touched[0];
                if (over.Count == 0) return Apart(m, line!) > 3.5 ? new(Kind.Line, line!) : new(Kind.Had);
                if (High(m) > Small && line!.Y0 - m.Y0 > 20) return new(Kind.Line, line);
            }
        }
        if (touched.Count == 0 && at is not null)
        {
            // Something small, or something that was not found by itself.
            for (int i = 0; i < way.Count; i += 5)
            {
                if (touched.Any(m => m.Holds(way[i].X, way[i].Y, 0)) || at(way[i].X, way[i].Y) is not { } m || touched.Any(m.Replaces)) continue;
                // Not the words under an icon.
                if (m.Width >= 22 && High(m) >= 18 && (Through(m, way) >= .3 * Math.Min(m.Width, High(m)) || Follows(m, way))) touched.Add(m);
            }
        }
        if (touched.Count > 0) return New(touched);
        return lies ? new(Kind.Line, line!) : new(Kind.Nothing);

        // Those that are not marked yet.
        MarkStroke New(List<HomeMark> things) => things.Where(m => !now.Any(o => o == m || (!o.IsLine && m.Replaces(o)))).ToList() is { Count: > 0 } add ? new(Kind.Things, add) : new(Kind.Had);
    }

    const double Step = 2;

    static double High(HomeMark m) => m.Y1 - m.Y0;

    /// <summary>The same way with places at even distances.</summary>
    internal static List<V2> Evenly(IReadOnlyList<V2> path, double step)
    {
        var to = new List<V2>();
        if (path.Count == 0) return to;
        to.Add(path[0]);
        double left = step;
        for (int i = 1; i < path.Count; i++)
        {
            V2 a = path[i - 1], b = path[i];
            double far = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)), done = 0;
            while (far - done >= left)
            {
                done += left; left = step;
                to.Add(new V2(M.Lerp(a.X, b.X, done / far), M.Lerp(a.Y, b.Y, done / far)));
            }
            left -= far - done;
        }
        return to;
    }

    /// <summary>How far the finger went through the middle of it (dp).</summary>
    static double Through(HomeMark m, List<V2> way)
    {
        int n = 0;
        foreach (var p in way)
        {
            if (p.X < m.X0 + .1 * m.Width || p.X > m.X1 - .1 * m.Width) continue;
            double top = m.TopAt(p.X), low = m.LowAt(p.X);
            if (p.Y > top + .14 * (low - top) && p.Y < low) n++;
        }
        return n * Step;
    }

    /// <summary>Whether the finger went along its upper edge, for half of it at least.</summary>
    static bool Follows(HomeMark m, List<V2> way)
    {
        double from = double.MaxValue, to = double.MinValue; int near = 0, all = 0;
        double reach = M.Clamp(.16 * High(m), 7, 12);
        foreach (var p in way)
        {
            if (p.X < m.X0 || p.X > m.X1) continue;
            all++;
            // An edge falls away at the corners; nobody follows that.
            double y = Math.Min(m.TopAt(p.X), m.Y0 + 10);
            if (Math.Abs(p.Y - y) > reach) continue;
            near++; from = Math.Min(from, p.X); to = Math.Max(to, p.X);
        }
        return near > .7 * all && to - from > .5 * m.Width;
    }

    /// <summary>How far a line is from its upper edge on the whole, where both are.</summary>
    static double Apart(HomeMark m, HomeMark line)
    {
        double a = Math.Max(m.X0 + .15 * m.Width, line.X0), b = Math.Min(m.X1 - .15 * m.Width, line.X1), sum = 0; int n = 0;
        for (double x = a; x <= b; x += Step, n++) sum += Math.Abs(m.TopAt(x) - line.TopAt(x));
        return n == 0 ? 0 : sum / n;
    }

    /// <summary>Whether most of it is inside a line drawn round it.</summary>
    static bool Within(HomeMark m, IReadOnlyList<V2> round)
    {
        int n = 0, all = 0;
        for (int i = 1; i < 8; i++)
            for (int j = 1; j < 6; j++)
            {
                double x = m.X0 + m.Width * i / 8, top = m.TopAt(x), y = top + (m.LowAt(x) - top) * j / 6;
                bool on = false;
                for (int k = 0, l = round.Count - 1; k < round.Count; l = k++)
                    if (round[k].Y > y != round[l].Y > y && x < (round[l].X - round[k].X) * (y - round[k].Y) / (round[l].Y - round[k].Y) + round[k].X) on = !on;
                all++; if (on) n++;
            }
        return n > .6 * all;
    }
}
