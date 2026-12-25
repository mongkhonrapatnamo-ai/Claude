namespace CatPet.Engine;

/// <summary>The next leap of a cat on its way to another surface (<see cref="CatWorld.Travel"/>).</summary>
internal sealed class Hop
{
    /// <summary>The surface it leaps from, the one it leaps to, and the one it wants to get to in the end.</summary>
    public string On = "", To = "", Goal = "";
    /// <summary>Where it takes off, and where it comes down.</summary>
    public double From, At;
    /// <summary>It is at that place and gathers itself; for how long already, and how long it takes.</summary>
    public bool Ready;
    public double T, Wait;
    /// <summary>World time at which it looks for the best way again.</summary>
    public double Until;
}

/// <summary>The surfaces a cat can get to by leaps from the one it is on: how far it is, and which one comes before it on the way.</summary>
internal sealed class Ways
{
    public string From = "";
    public int Layout;
    public double Up;
    public readonly Dictionary<string, (double Cost, string Before)> To = [];
}

/// <summary>
/// How cats move: on foot they gather speed, brake, and skid before they turn round; from one surface to another they leap as high and as far
/// as a cat can, and for more than that they go by what lies between.
/// </summary>
public sealed partial class CatWorld
{
    /// <summary>How fast a cat gathers speed, how hard it brakes, and how fast its first step is (in its K, per second).</summary>
    const double Gain = 150, Brake = 300, FirstStep = 5;
    /// <summary>How fast a leap carries it across at most, and how high the arc rises above the higher end of it (in its K).</summary>
    const double LeapSpeed = 95, LeapArc = 20;

    /// <summary>How a journey stands (<see cref="Travel"/>).</summary>
    internal enum Trip { There, Going, NoWay }

    /// <summary>
    /// The highest leap of a cat, from paws to paws: about four times its height, as for a real one. A cat that can climb here does the rest
    /// on a wall; one that cannot jumps a little higher.
    /// </summary>
    internal double LeapUp(Cat c) => Math.Min(MaxJumpUp, Climbs ? Leap : c.K * ((_walls.Count > 0 || ClimbsUp) && CanClimb(c) ? 90 : 130));

    /// <summary>How far across it leaps to a place that is higher by so much (below 0 = lower).</summary>
    internal static double LeapOver(Cat c, double rise) => c.K * LeapSpeed * AirTime(rise, c.K * LeapArc);

    /// <summary>
    /// Seconds in the air for a leap to a place that is higher by <paramref name="rise"/> (below 0 = lower), in an arc that goes
    /// <paramref name="over"/> above the higher end: its weight says how long that takes, so it neither shoots up nor floats.
    /// </summary>
    internal static double AirTime(double rise, double over) =>
        Math.Sqrt(2 * (Math.Max(0, rise) + over) / Gravity) + Math.Sqrt(2 * (Math.Max(0, -rise) + over) / Gravity);

    /// <summary>How close to the end of a surface a cat goes on foot.</summary>
    double Margin(Cat c, Span s) => !s.IsGround ? 4 : KeepInView ? c.Side : c.Half * .6;

    /// <summary>
    /// Goes toward tx on its surface; true when there. It gathers speed, and slows down in time to stop there. Out of a run the other way it
    /// skids first.
    /// </summary>
    internal bool Go(Cat c, double tx, double sp, double dt)
    {
        var s = SurfOf(c);
        double mg = Margin(c, s), lo = s.X0 + mg, hi = s.X1 - mg, k = c.K;
        tx = lo <= hi ? M.Clamp(tx, lo, hi) : (s.X0 + s.X1) / 2;
        double d = tx - c.X;
        if (Math.Abs(d) < 2 && Math.Abs(c.Speed) < k * 22) { c.Speed = 0; return true; }
        int dir = d > 0 ? 1 : -1;
        double v = c.Speed * dir;
        if (v < 0)
        {
            v = Math.Min(0, v + k * Brake * dt);
            Skid(c, -v, dt);
            Slide(c, s, dir * v * dt);
            c.Speed = dir * v;
            c.Moving = Math.Max(-v, .01);
            return false;
        }
        c.Facing = dir;
        double most = Math.Min(sp * c.Pace * Snow.Drag(c, s), Math.Sqrt(2 * k * Brake * Math.Abs(d)));
        bool late = v > most + k * 3;                        // too fast to stop there: it slides past
        v = v > most ? Math.Max(most, v - k * Brake * dt) : Math.Min(most, Math.Max(v + k * Gain * dt, k * FirstStep));
        double way = late ? v * dt : Math.Min(Math.Abs(d), v * dt);
        if (late) Skid(c, v, dt);
        Slide(c, s, dir * way);
        c.Speed = dir * v;
        c.Moving = v;
        c.Odo += way;
        return false;
    }

    /// <summary>Along the surface, and not over its end.</summary>
    static void Slide(Cat c, Span s, double by) => c.X = M.Clamp(c.X + by, Math.Min(c.X, s.X0 + 1), Math.Max(c.X, s.X1 - 1));

    void Skid(Cat c, double v, double dt)
    {
        if (v < c.K * 20) return;
        c.Skid = .07;
        if (Rng.NextDouble() < dt * 18) Dust(c);
    }

    /// <summary>It has stopped running from one moment to the next: the last bit it slides.</summary>
    void Coast(Cat c, double dt)
    {
        int dir = Math.Sign(c.Speed);
        double v = Math.Max(0, Math.Abs(c.Speed) - c.K * Brake * 1.4 * dt);
        if (c.InBox is not null) v = 0;
        Skid(c, v, dt);
        Slide(c, SurfOf(c), dir * v * dt);
        c.Speed = dir * v;
    }

    internal void JumpTo(Cat c, double tx, double ty, double T)
    {
        c.Vx = (tx - c.X) / T;
        c.Vy = (ty - c.Y - .5 * Gravity * T * T) / T;
        c.Facing = tx >= c.X ? 1 : -1;
        // On the way down to something lower it passes its own surface; otherwise it comes down on that when it misses.
        c.Ignore = SurfOf(c) is var on && ty > on.Y + 6 ? on.Id : null;
        c.IgnoreT = Math.Max(.3, -2 * c.Vy / Gravity + .1);
        c.AirT = 0; c.IsAirborne = true; c.PlatformId = null;
        c.Speed = 0; c.Hop = null;
    }

    /// <summary>Leaps to a place in as low an arc as carries it across.</summary>
    internal void LeapTo(Cat c, double tx, double ty)
    {
        double rise = c.Y - ty, across = Math.Abs(tx - c.X), over = c.K * 4;
        while (over < c.K * LeapArc && across > c.K * LeapSpeed * .8 * AirTime(rise, over)) over += c.K;
        JumpTo(c, tx, ty, AirTime(rise, over));
    }

    // ------------------------------------------------------------------ from one surface to another

    /// <summary>Whether a cat can leap from one surface to another from some place on it.</summary>
    bool CanLeap(Cat c, Span a, Span b, double up)
    {
        if (a == b || b.Width < 40) return false;
        double rise = a.Y - b.Y;
        if (rise > (b.Decor is { } dec ? Math.Min(up, 40 * dec.Pixel) : up)) return false;
        double gap = Math.Max(0, Math.Max(b.EdgeX0 - a.EdgeX1, a.EdgeX0 - b.EdgeX1));
        return gap + Margin(c, a) + Inset(b) <= LeapOver(c, rise) * .9;
    }

    /// <summary>How far from its edge a cat comes down on a surface.</summary>
    static double Inset(Span s) => Math.Min(24, s.Width * .3);

    /// <summary>Everywhere this cat can get to. Worked out again when something has moved.</summary>
    Ways WaysOf(Cat c)
    {
        var cur = SurfOf(c);
        double up = LeapUp(c);
        if (c.Ways is { } old && old.From == cur.Id && old.Layout == _layout && old.Up == up) return old;
        var w = c.Ways = new Ways { From = cur.Id, Layout = _layout, Up = up };
        int n = _all.Length, start = Array.IndexOf(_all, cur);
        if (start < 0) return w;
        var cost = new double[n]; var before = new int[n]; var at = new double[n]; var done = new bool[n];
        Array.Fill(cost, double.MaxValue);
        cost[start] = 0; at[start] = c.X;
        while (true)
        {
            int a = -1;
            for (int i = 0; i < n; i++) if (!done[i] && cost[i] < double.MaxValue && (a < 0 || cost[i] < cost[a])) a = i;
            if (a < 0) return w;
            done[a] = true;
            if (a != start) w.To[_all[a].Id] = (cost[a], _all[before[a]].Id);
            for (int b = 0; b < n; b++)
            {
                if (done[b] || !CanLeap(c, _all[a], _all[b], up)) continue;
                double x = M.Clamp(at[a], _all[b].X0, _all[b].X1), sum = cost[a] + 150 + Math.Abs(x - at[a]) + Math.Abs(_all[a].Y - _all[b].Y) * .25;
                if (sum < cost[b]) (cost[b], before[b], at[b]) = (sum, a, x);
            }
        }
    }

    /// <summary>Whether a cat can get from where it is to a surface, on foot and by leaps.</summary>
    internal bool Reaches(Cat c, Span s) => SurfOf(c).Id == s.Id || WaysOf(c).To.ContainsKey(s.Id);

    /// <summary>The next leap on the way to x on another surface, or null when there is no way.</summary>
    Hop? Route(Cat c, Span cur, Span goal, double x)
    {
        var ways = WaysOf(c).To;
        if (!ways.ContainsKey(goal.Id)) return null;
        string first = goal.Id, then = goal.Id;
        while (ways[first].Before is var b && b != cur.Id) (then, first) = (first, b);
        if (FindSpan(first) is not { } to) return null;
        if (first != goal.Id && FindSpan(then) is { } q) x = M.Clamp(x, q.X0, q.X1);
        double rise = cur.Y - to.Y, reach = LeapOver(c, rise) * .9, inset = Inset(to), lo = to.EdgeX0 + inset, hi = to.EdgeX1 - inset;
        double mg = Margin(c, cur), a = cur.X0 + mg, z = Math.Max(cur.X1 - mg, a), land = M.Clamp(x, lo, hi), from = double.NaN;
        if (rise < -40 && !cur.IsGround)
        {
            // Down: from the end of what it is on, if that is not far.
            foreach (int side in land >= c.X ? new[] { 1, -1 } : [-1, 1])
            {
                double end = side > 0 ? cur.EdgeX1 - 8 : cur.EdgeX0 + 8, down = end + side * 55;
                if (Math.Abs(end - c.X) > 240 || down < lo || down > hi) continue;
                from = end;
                land = side > 0 ? M.Clamp(land, down, Math.Min(hi, end + reach * .8)) : M.Clamp(land, Math.Max(lo, end - reach * .8), down);
                break;
            }
        }
        if (double.IsNaN(from))
        {
            // From as near to where it is as it can.
            from = M.Clamp(M.Clamp(c.X, land - reach, land + reach), a, z);
            if (Math.Abs(from - land) > reach) land = M.Clamp(M.Clamp(land, from - reach, from + reach), lo, hi);
        }
        return new Hop { On = cur.Id, To = to.Id, Goal = goal.Id, From = from, At = land, Until = Time + .4 };
    }

    /// <summary>
    /// Takes a cat to x on a surface the way a cat goes there: on foot, and from one surface to the next by leaps it can make. Before each it
    /// stops and gathers itself.
    /// </summary>
    internal Trip Travel(Cat c, Span goal, double x, double speed, double dt)
    {
        var cur = SurfOf(c);
        if (cur.Id == goal.Id) { c.Hop = null; return Go(c, x, speed, dt) ? Trip.There : Trip.Going; }
        if (c.Hop is not { } h || h.On != cur.Id || FindSpan(h.To) is null || (!h.Ready && (h.Goal != goal.Id || Time > h.Until)))
        {
            h = c.Hop = Route(c, cur, goal, x);
            if (h is null) return Trip.NoWay;
        }
        var to = FindSpan(h.To)!;
        double rise = cur.Y - to.Y;
        if (!h.Ready)
        {
            if (!Go(c, h.From, speed, dt)) return Trip.Going;
            h.Ready = true; h.T = 0;
            h.Wait = Range(.14, .26) + Math.Abs(rise) / 1400;       // the higher it is, the longer it looks
        }
        c.Facing = h.At >= c.X ? 1 : -1;
        h.T += dt;
        if (h.T < h.Wait) return Trip.Going;
        double reach = LeapOver(c, rise), inset = Inset(to);
        double down = M.Clamp(M.Clamp(h.At, c.X - reach, c.X + reach), to.EdgeX0 + inset, to.EdgeX1 - inset);
        LeapTo(c, down, to.At(down));
        return Trip.Going;
    }
}
