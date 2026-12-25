namespace CatPet.Engine;

/// <summary>An upright line that cats climb, seen from the side: the edge of a screen or of a page, or the side of a window.</summary>
/// <param name="Id">A stable name, such as "page:1" or "win:1234:left".</param>
/// <param name="X">Where it stands.</param>
/// <param name="Y0">Its top. Cats keep below it, unless there is a <paramref name="Ledge"/>.</param>
/// <param name="Y1">Its foot. A climb begins on any surface between the two that is close enough.</param>
/// <param name="Side">-1 = cats climb it on its left (it is to the right of them), +1 = on its right, 0 = on both sides.</param>
/// <param name="Ledge">The surface on top of it that a cat can pull itself up onto (a <see cref="Surface.Id"/>), if any.</param>
public readonly record struct ClimbWall(string Id, double X, double Y0, double Y1, int Side = 0, string? Ledge = null);

/// <summary>
/// Where the wall and the edge are in a pack's climbing poses, in cell pixels from its anchor: ahead of the cat, and above the line of
/// its paws. The six poses fit together with these, so that the cat stays where it is on the screen when one follows the other.
/// </summary>
internal sealed class ClimbFit
{
    /// <summary>It can climb a wall, and pull itself up at the end; the same seen from behind.</summary>
    public bool Side, SideUp, Back, BackUp;
    /// <summary>The wall while climbing, and while pulling itself up (behind the anchor by then).</summary>
    public double Wall, UpWall;
    /// <summary>How high the edge is above the anchor in the pose that goes over it.</summary>
    public double UpLedge, BackLedge;
    /// <summary>How far below that the anchor is when the climb turns into it: the head is higher up in the climbing pose.</summary>
    public double UpFrom, BackFrom;
    /// <summary>How far the pictures reach above the anchor.</summary>
    public double SideTop, BackTop;
    /// <summary>The way up in one loop of the climbing pose.</summary>
    public double SideStride = 33, BackStride = 33;

    public static ClimbFit Of(ModelPack p)
    {
        var f = new ClimbFit();
        SpriteAnimation? Get(string n) => p.IsSprite && p.Animations.TryGetValue(n, out var a) && a.Frames.Count > 0 ? a : null;
        double Ahead(double x) => p.Faces > 0 ? x - p.AnchorX : p.AnchorX - x;
        // The highest pixel of some frames, above the anchor.
        double Reach(SpriteAnimation a, int frames)
        {
            double most = 0;
            for (int i = 0; i < Math.Min(frames, a.Frames.Count); i++)
                if (a.Frames.FirstRow(i, p.CellW) is >= 0 and var y) most = Math.Max(most, p.AnchorY - y - (a.Offsets is { } o && i < o.Length ? o[i].Dy : 0));
            return most;
        }
        if (Get("climb") is { } c)
        {
            f.Side = true;
            double front = p.Faces > 0 ? 0 : p.CellW;
            if (c.Wall is null)
                for (int i = 0; i < c.Frames.Count; i++)
                {
                    var (x0, x1) = c.Frames.Columns(i, p.CellW);
                    if (x1 >= x0) front = p.Faces > 0 ? Math.Max(front, x1 + 1) : Math.Min(front, x0);
                }
            f.Wall = Ahead(c.Wall ?? front);
            f.SideTop = Reach(c, 99);
            f.SideStride = Math.Max(4, c.Stride ?? 33 * p.Scale / 3.0);
            if (Get("climbup") is { Wall: { } w, Ledge: { } l } up)
            {
                f.SideUp = true;
                f.UpWall = Ahead(w); f.UpLedge = p.AnchorY - l;
                f.UpFrom = Reach(c, 1) - Reach(up, 1);
            }
        }
        if (Get("climbback") is { } b)
        {
            f.Back = true;
            f.BackTop = Reach(b, 99);
            f.BackStride = Math.Max(4, b.Stride ?? 33 * p.Scale / 3.0);
            if (Get("climbbackup") is { Ledge: { } l } up)
            {
                f.BackUp = true;
                f.BackLedge = p.AnchorY - l;
                f.BackFrom = Reach(b, 1) - Reach(up, 1);
            }
        }
        return f;
    }
}

/// <summary>One climb of a cat, from the way to the foot of the wall to the edge or down again.</summary>
internal sealed class Ascent
{
    public enum Stage { Go, Ready, Leap, Climb, Hold, Over }

    public Stage Step;
    /// <summary>The wall it climbs, or null when it goes straight up, seen from behind.</summary>
    public string? Wall;
    /// <summary>+1 = the wall is to the right of the cat.</summary>
    public int Dir = 1;
    /// <summary>The surface it pulls itself up on at the end, if any.</summary>
    public string? Ledge;
    /// <summary>The wall, or the cat's own place on a climb straight up. And where it stands before it leaps.</summary>
    public double X, FootX;
    /// <summary>The surface it came from, and how far it climbs now (the height of its anchor).</summary>
    public double Foot, To;
    /// <summary>The way climbed, for the frames.</summary>
    public double Way;
    /// <summary>Seconds in this stage, and how long it lasts; where a leap began and how high it goes.</summary>
    public double T, Wait, FromX, FromY, First;
    /// <summary>How often it goes on to another height before it comes down.</summary>
    public int More;
    public bool Back => Wall is null;
}

/// <summary>
/// Cats that climb: up the walls of <see cref="SetWalls"/>, seen from the side, and with <see cref="ClimbsUp"/> straight up the screen,
/// seen from behind, onto what is above them. Only cats whose model has the poses do (<see cref="ModelPack.ClimbNames"/>).
/// </summary>
public sealed partial class CatWorld
{
    readonly Dictionary<string, ClimbWall> _walls = [];

    /// <summary>
    /// Replaces the walls to climb. A cat goes along with a wall that has moved a little, and lets go of one that is no longer there.
    /// </summary>
    public void SetWalls(IEnumerable<ClimbWall> walls)
    {
        _walls.Clear();
        foreach (var w in walls)
            if (!string.IsNullOrEmpty(w.Id) && double.IsFinite(w.X) && double.IsFinite(w.Y0) && double.IsFinite(w.Y1) && w.Y1 > w.Y0) _walls[w.Id] = w;
    }

    /// <summary>The walls there are now.</summary>
    public IReadOnlyCollection<ClimbWall> Walls => _walls.Values;

    /// <summary>
    /// Cats also climb straight up the screen: to a surface above them, or where there is none a little way up the picture and down again.
    /// </summary>
    public bool ClimbsUp { get; set; }

    /// <summary>Whether this cat's model has the poses for climbing.</summary>
    public bool CanClimb(Cat c) => c.Skin?.Pack.Climbs is { } f && (f.Side || f.Back);

    /// <summary>The anchor is at least so far above the floor on a wall (cell pixels), so that the tail hangs free.</summary>
    const double Low = 44;
    /// <summary>The longest leap from a platform to a wall beside it, and the longest climb straight up.</summary>
    const double WallGap = 64, Highest = 900;

    /// <summary>World units for a cell pixel of its climbing poses.</summary>
    static double ClimbUnit(Cat c, bool back) => (back ? c.ClimbBackK : c.ClimbK) / c.Skin!.Pack.Scale;

    /// <summary>What a cat could climb from where it stands, each with how much it would like to.</summary>
    List<(Ascent A, double W)> ClimbPlaces(Cat c)
    {
        var list = new List<(Ascent, double)>();
        if ((_walls.Count == 0 && !ClimbsUp) || !CanClimb(c)) return list;
        var f = c.Skin!.Pack.Climbs;
        double u = ClimbUnit(c, false), low = Low * u;
        var s = SurfOf(c);
        if (f.Side)
            foreach (var w in _walls.Values)
            {
                if (s.Y > w.Y1 + 30 || w.Ledge == s.Id) continue;
                foreach (int dir in new[] { -1, 1 })
                {
                    if (w.Side == dir) continue;
                    double stand = w.X - dir * Math.Max(f.Wall * u, c.Side * .9), lo = s.X0 + (s.IsGround ? 0 : 4), hi = s.X1 - (s.IsGround ? 0 : 4);
                    double foot = M.Clamp(stand, Math.Min(lo, hi), Math.Max(lo, hi)), gap = Math.Abs(foot - (w.X - dir * f.Wall * u));
                    if (Math.Abs(w.X - foot) > c.Side + WallGap || Math.Abs(w.X - c.X) > 620 || (dir > 0 ? foot > w.X : foot < w.X)) continue;
                    var a = new Ascent { Wall = w.Id, Dir = dir, X = w.X, FootX = foot, Foot = s.Y };
                    double top = w.Y0 + f.SideTop * u + 2, first = s.Y - low;
                    if (f.SideUp && w.Ledge is { } id && FindSpan(id) is { } l && !l.IsGround) { a.Ledge = id; top = Change(f, a, l, u); }
                    if (first - top < 34) continue;
                    a.To = a.Ledge is null ? M.Lerp(first, top, Math.Sqrt(Range(.1, 1))) : top;
                    list.Add((a, (a.Ledge is null ? 1 : 1.6) / (1 + Math.Abs(foot - c.X) / 260 + gap / 90)));
                }
            }
        if (!ClimbsUp || !f.Back) return list;
        u = ClimbUnit(c, true); low = Low * u;
        double x0 = s.X0 + 8, x1 = s.X1 - 8;
        if (KeepInView && s.IsGround) { x0 = Math.Max(x0, s.X0 + c.Side * .7); x1 = Math.Min(x1, s.X1 - c.Side * .7); }
        // Not half on the page beside the one in view.
        if (_view is { } v && s.IsGround && c.X > v.X0 && c.X < v.X1) { x0 = Math.Max(x0, v.X0 + c.Side * .7); x1 = Math.Min(x1, v.X1 - c.Side * .7); }
        if (x1 < x0) return list;
        int above = 0;
        if (f.BackUp)
            foreach (var p in _all)
            {
                if (p == s || p.IsGround || p.Decor is not null || p.Width < 44) continue;
                double rise = s.Y - p.Y, a0 = Math.Max(x0, p.X0 + 8), a1 = Math.Min(x1, p.X1 - 8);
                if (rise > Highest || a1 < a0) continue;
                double x = M.Clamp(c.X, a0, a1);
                if (Math.Abs(x - c.X) > 320) continue;
                var a = new Ascent { X = x, FootX = x, Foot = s.Y, Ledge = p.Id };
                a.To = Change(f, a, p, u);
                if (s.Y - low - a.To < 14) continue;
                above++;
                list.Add((a, 1.1 / (1 + rise / 170 + Math.Abs(x - c.X) / 260)));
            }
        double up = Top + f.BackTop * u + 6, from = s.Y - low;
        if (from - up < 60) return list;
        double free = M.Clamp(c.X + Range(-90, 90), x0, x1);
        list.Add((new Ascent { X = free, FootX = free, Foot = s.Y, To = M.Lerp(from, up, Range(.15, .8)) }, above == 0 ? .8 : .07));
        return list;
    }

    /// <summary>Where the anchor is when the climb turns into the pose that goes over the edge.</summary>
    static double Change(ClimbFit f, Ascent a, Span ledge, double u) =>
        ledge.At(M.Clamp(a.X, ledge.X0, ledge.X1)) + (a.Back ? f.BackLedge + Math.Max(0, f.BackFrom) : f.UpLedge + Math.Max(0, f.UpFrom)) * u;

    Ascent? PickClimb(Cat c)
    {
        var ways = ClimbPlaces(c);
        if (ways.Count == 0) return null;
        double r = Rng.NextDouble() * ways.Sum(q => q.W);
        foreach (var (a, w) in ways)
            if ((r -= w) <= 0) { a.More = Rng.Next(3); return a; }
        return ways[^1].A;
    }

    /// <summary>On the way to the wall, per frame; true = given up.</summary>
    bool UpdClimb(Cat c, double dt)
    {
        if (c.Data.Climb is not { } a) return true;
        a.T += dt;
        if (a.Step == Ascent.Stage.Go)
        {
            if (Go(c, a.FootX, c.K * (Math.Abs(a.FootX - c.X) > 150 ? 34 : 14), dt))
            {
                a.Step = Ascent.Stage.Ready; a.T = 0; a.Wait = Range(.3, .6);
                if (!a.Back) c.Facing = a.Dir;
            }
            return a.T > 25;
        }
        if (a.T < a.Wait) return false;
        // Off the floor in one leap, and hold on.
        double u = ClimbUnit(c, a.Back);
        a.Foot = c.Y;
        a.First = Math.Max(a.To, c.Y - (Low + Range(14, 46)) * u);
        a.Step = Ascent.Stage.Leap; a.T = 0; a.FromX = c.X; a.FromY = c.Y;
        a.Wait = .24 + Math.Abs(OnWallX(c, a) - c.X) / 500;
        if (c.PlatformId is null) Flurry(c.X, c.Y - 4, Snow.On ? 5 : 0, 0, 60, .9);
        c.Wall = a; c.PlatformId = null; c.LandT = 0;
        return false;
    }

    static double OnWallX(Cat c, Ascent a) => a.Back ? a.X : a.X - a.Dir * c.Skin!.Pack.Climbs.Wall * ClimbUnit(c, false);

    /// <summary>A cat on a wall, per frame. It belongs to no surface here.</summary>
    void StepClimb(Cat c, Ascent a, double dt)
    {
        c.T += dt; a.T += dt; c.Moving = 0;
        if (c.Skin is null || !CanClimb(c)) { Slip(c); return; }
        var f = c.Skin.Pack.Climbs;
        double u = ClimbUnit(c, a.Back), top = Top + f.BackTop * u + 6;
        var ledge = Plat(a.Ledge);
        if (a.Wall is not null)
        {
            if (!_walls.TryGetValue(a.Wall, out var w) || Math.Abs(w.X - a.X) > 60) { Slip(c); return; }
            a.X = w.X; top = w.Y0 + f.SideTop * u + 2;
        }
        else if (ledge is not null && (a.X < ledge.EdgeX0 + 4 || a.X > ledge.EdgeX1 - 4)) ledge = null;
        if (ledge is null) a.Ledge = null;

        bool petted = Time - c.PetT < .7;
        c.IsPurring = petted;
        if (petted)
        {
            c.Needs.Love = Math.Min(100, c.Needs.Love + dt * 12);
            if (Rng.NextDouble() < dt * 2.2) Puff(c, ParticleKind.Heart);
            if (a.Step == Ascent.Stage.Climb) Hold(a, Range(.8, 1.6));
        }
        c.Needs.Fun = Math.Min(100, c.Needs.Fun + dt * 1.5);

        switch (a.Step)
        {
            case Ascent.Stage.Leap:
            {
                double t = Math.Min(1, a.T / a.Wait), up = 1 - (1 - t) * (1 - t);
                c.X = M.Lerp(a.FromX, OnWallX(c, a), t);
                c.Y = M.Lerp(a.FromY, a.First, up);
                if (t < 1) return;
                a.Step = Ascent.Stage.Climb; a.T = 0;
                return;
            }
            case Ascent.Stage.Climb:
            {
                c.X = OnWallX(c, a);
                if (ledge is not null) a.To = Change(f, a, ledge, u); else a.To = Math.Max(a.To, Math.Min(top, a.Foot - Low * u));
                double d = a.To - c.Y, way = Math.Min(Math.Abs(d), c.K * (d < 0 ? 15 : 11) * dt);
                c.Y += Math.Sign(d) * way;
                a.Way -= Math.Sign(d) * way;
                if (Math.Abs(a.To - c.Y) > .5)
                {
                    // Now and then it stops and looks round.
                    if (d < 0 && a.T > 1.2 && Rng.NextDouble() < dt * .3) Hold(a, Range(.7, 1.6));
                    return;
                }
                if (ledge is not null) { a.Step = Ascent.Stage.Over; a.T = 0; a.Wait = OverTime(c, a); OverEdge(c, a, f, ledge); return; }
                if (c.Y >= a.Foot - (Low + 2) * u) { Drop(c); return; }      // down again
                Hold(a, Range(1.2, 3.2));
                return;
            }
            case Ascent.Stage.Hold:
                c.X = OnWallX(c, a);
                if (a.T < a.Wait || petted) return;
                a.T = 0;
                if (ledge is not null || c.Y - a.To > 3) { a.Step = Ascent.Stage.Climb; return; }
                Onward(c, a, top, u);
                return;
            default:
            {
                if (ledge is null) { Slip(c); return; }
                OverEdge(c, a, f, ledge);
                if (a.T < a.Wait) return;
                c.Wall = null; c.PlatformId = ledge.Id;
                c.X = M.Clamp(c.X, ledge.X0, ledge.X1); c.Y = ledge.At(c.X);
                Snow.Land(c, ledge, 260);
                c.After = Pick(CatState.Sit, CatState.Idle, CatState.Groom, CatState.Loaf);
                Next(c);
                return;
            }
        }
    }

    /// <summary>Puts the cat where the pose that goes over the edge belongs: its anchor is beyond the wall already, and still below the edge.</summary>
    static void OverEdge(Cat c, Ascent a, ClimbFit f, Span ledge)
    {
        double u = c.NowK / c.Skin!.Pack.Scale;
        c.X = a.Back ? a.X : a.X - a.Dir * f.UpWall * u;
        c.Y = ledge.At(M.Clamp(a.X, ledge.X0, ledge.X1)) + (a.Back ? f.BackLedge : f.UpLedge) * u;
    }

    static double OverTime(Cat c, Ascent a) =>
        c.Skin!.Pack.Animations.TryGetValue(a.Back ? "climbbackup" : "climbup", out var o) ? M.Clamp(o.LengthSeconds, .3, 3) : .8;

    static void Hold(Ascent a, double time) { a.Step = Ascent.Stage.Hold; a.T = 0; a.Wait = time; }

    /// <summary>It has reached its height and looked round: on to another one, over to something beside it, down again, or it just lets go.</summary>
    void Onward(Cat c, Ascent a, double top, double u)
    {
        double low = a.Foot - Low * u, high = low - c.Y;
        if (a.More-- > 0 && low - top > 90 && Rng.NextDouble() < .7)
        {
            a.To = M.Lerp(low, top, Range(.1, 1));
            a.Step = Ascent.Stage.Climb;
            return;
        }
        double r = Rng.NextDouble();
        if (r < .55 && Beside(c, a) is { } p)
        {
            double inset = Math.Min(24, p.Width * .3), rise = c.Y - p.Y;
            double tx = M.Clamp(c.X - (a.Back ? 0 : a.Dir) * 60, p.EdgeX0 + inset, p.EdgeX1 - inset);
            OffWall(c);
            JumpTo(c, tx, p.Y, M.Clamp(.42 + Math.Max(0, rise) / 1100 + Math.Abs(tx - c.X) / 700, .42, .75));
            c.Ignore = null; c.OffWall = true;
            return;
        }
        if (r < .85 || high < 40) { a.To = low; a.Step = Ascent.Stage.Climb; return; }
        Slip(c);
    }

    /// <summary>A platform a cat on a wall can leap to.</summary>
    Span? Beside(Cat c, Ascent a)
    {
        var near = new List<Span>();
        foreach (var p in _all)
        {
            if (p.IsGround || p.Decor is not null || p.Width < 40) continue;
            double rise = c.Y - p.Y, gap = Math.Max(0, Math.Max(p.EdgeX0 - c.X, c.X - p.EdgeX1));
            if (rise > 90 || rise < -230 || gap > 150 || (!a.Back && a.Dir * (p.EdgeX0 + p.EdgeX1 - 2 * a.X) > 0)) continue;
            near.Add(p);
        }
        return near.Count == 0 ? null : near[Rng.Next(near.Count)];
    }

    /// <summary>It lets go of the wall. What follows says where it goes.</summary>
    static void OffWall(Cat c) { c.Wall = null; c.PlatformId = null; c.LandT = 0; }

    /// <summary>The last bit down to the floor.</summary>
    void Drop(Cat c)
    {
        int away = c.Wall is { Back: false } a ? -a.Dir : 0;
        OffWall(c);
        c.IsAirborne = true; c.AirT = 0; c.Vx = away * 46; c.Vy = 0; c.Ignore = null;
        if (away != 0 && Rng.NextDouble() < .6) c.Facing = away;
    }

    /// <summary>It loses its hold, or lets go high up.</summary>
    void Slip(Cat c)
    {
        Drop(c);
        SetState(c, CatState.Fall);
    }

    /// <summary>A cat the user lets go of at a wall holds on to it. False = there is none, or its model has no pose for that.</summary>
    bool Cling(Cat c)
    {
        if (_walls.Count == 0 || c.Skin?.Pack.Climbs is not { Side: true } f) return false;
        double u = ClimbUnit(c, false);
        foreach (var w in _walls.Values)
            foreach (int dir in new[] { -1, 1 })
            {
                double foot = GroundAt(c.X).Y, x = w.X - dir * f.Wall * u;
                if (w.Side == dir || Math.Abs(c.X - x) > 26 || c.Y > Math.Min(w.Y1, foot) - (Low + 10) * u || c.Y < w.Y0) continue;
                var a = new Ascent { Wall = w.Id, Dir = dir, X = w.X, FootX = x, Foot = Math.Min(w.Y1, foot), To = Math.Max(c.Y, w.Y0 + f.SideTop * u + 2), More = Rng.Next(2) };
                if (f.SideUp && w.Ledge is { } id && Plat(id) is { } l && Change(f, a, l, u) < c.Y) a.Ledge = id;
                SetState(c, CatState.Climb);
                c.Data.Climb = c.Wall = a;
                c.IsAirborne = false; c.PlatformId = null; c.Vx = c.Vy = 0; c.X = x; c.Y = a.To; c.Facing = dir;
                Hold(a, Range(1.5, 3));
                return true;
            }
        return false;
    }

    /// <summary>The pose of a cat that climbs, while it is off the floor: the name, the time in it, and a fixed position where there is one.</summary>
    static (string Name, double T, double? Phase) ClimbAnim(Cat c, Ascent a)
    {
        var p = c.Skin!.Pack;
        var f = p.Climbs;
        double u = ClimbUnit(c, a.Back);
        return a.Step switch
        {
            Ascent.Stage.Leap => ("jump", 0, .3),
            Ascent.Stage.Over => (a.Back ? "climbbackup" : "climbup", 0, Math.Min(.999, a.T / Math.Max(.05, a.Wait))),
            Ascent.Stage.Hold when p.Animations.ContainsKey(a.Back ? "climbbackhold" : "climbhold") => (a.Back ? "climbbackhold" : "climbhold", a.T, null),
            _ => (a.Back ? "climbback" : "climb", 0, a.Way / ((a.Back ? f.BackStride : f.SideStride) * u)),
        };
    }
}
