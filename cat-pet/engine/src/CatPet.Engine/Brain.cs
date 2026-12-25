namespace CatPet.Engine;

/// <summary>The behaviour table from the prototype: enter / update / exit / land / pose per state, and the weighted chooser.</summary>
public sealed partial class CatWorld
{
    static readonly Dictionary<CatState, (double Min, double Max)> Durations = new()
    {
        [CatState.Idle] = (1.5, 4), [CatState.Sit] = (4, 10), [CatState.Loaf] = (6, 14), [CatState.Sleep] = (16, 36),
        [CatState.Groom] = (4, 8), [CatState.Stretch] = (2.8, 2.8), [CatState.Yawn] = (1.8, 1.8), [CatState.Meow] = (1.3, 1.3),
        [CatState.Knead] = (4, 7), [CatState.Follow] = (8, 14), [CatState.Scratch] = (3, 5), [CatState.Nibble] = (9, 15),
        [CatState.Hide] = (3.5, 8), [CatState.Snow] = (20, 20), [CatState.Watch] = (6, 15),
    };

    static bool HasDur(CatState s) => Durations.ContainsKey(s);

    static bool HasLand(CatState s) =>
        s is CatState.Hunt or CatState.JumpUp or CatState.JumpDown or CatState.Play or CatState.Laser or CatState.Fall
            or CatState.Wand or CatState.GoTo or CatState.Snow or CatState.Pointer or CatState.Press or CatState.Climb
            or CatState.Tag or CatState.Spar or CatState.Friend;

    internal void SetState(Cat c, CatState s)
    {
        if (c.Wall is not null && s != CatState.Climb)
        {
            // Off the wall first; what it wants to do comes when it has landed.
            if (s == CatState.Held) OffWall(c);
            else { Drop(c); c.KeepState = s != CatState.Fall; }
        }
        if (c.State == CatState.Hide && s != CatState.Hide) PopOut(c);
        if (c.InBox is { } bx && !InBoxOk(s)) LeaveBox(c, bx, hop: s is not (CatState.Held or CatState.Fall) && !c.IsAirborne);
        if (s != CatState.GoTo) c.IntoBox = null;
        Exit(c);
        c.State = s; c.T = 0; c.Data = new StateData(); c.Hop = null;
        c.Dur = Durations.TryGetValue(s, out var d) ? Range(d.Min, d.Max) * (s == CatState.Sleep ? SleepLength : 1) : 0;
        Enter(c);
    }

    void Next(Cat c)
    {
        if (c.After is CatState a) { c.After = null; Settle(c, a); }
        else Choose(c);
    }

    void Choose(Cat c)
    {
        if ((c.Outside || c.Lost > 0) && ComesAlong(c)) return;
        var n = c.Needs; var P = c.Profile;
        double calm = ReducedMotion ? .4 : 1;
        bool inBox = c.InBox is not null;
        var cur = c.PlatformId is null ? null : Plat(c.PlatformId);
        bool onDecor = cur?.Decor is not null, perch = cur is { Decor: null } && cur.Width < c.Half * 3;
        // When another one has just got up and gone, it stays where it is for now.
        double own = _cats.Exists(q => q != c && q.State is CatState.Walk or CatState.Run && q.T < 1.6 && !q.IsAirborne && SurfOf(q) == SurfOf(c)) ? .25 : 1;
        var o = new List<(CatState S, double W, Action? Go)>();
        void Add(CatState s, double w, Action? go = null)
        {
            w = DayWish(s, w, c);
            if (w <= 0) return;
            if (go is null && s == c.State) w *= .3;
            if (go is null && inBox && InBoxOk(s)) w *= 2.5; // a cat in a box likes to stay a while
            if (perch && s is CatState.Walk or CatState.Run or CatState.Hunt or CatState.Stretch) w *= .1; // no room for that on an icon
            o.Add((s, w, go));
        }
        Add(CatState.Sleep, Math.Pow((100 - n.Energy) / 100, 1.5) * 4 * (.5 + P.Lazy) * (_night ? 2 : 1));
        Add(CatState.Loaf, .5 * (.3 + P.Lazy)); Add(CatState.Sit, .9); Add(CatState.Idle, .5);
        Add(CatState.Walk, 1.4 * (.3 + P.Curious) * (.25 + n.Energy / 100) * calm * own);
        Add(CatState.Run, n.Energy > 55 ? .45 * P.Play * calm * own : 0);
        if (_cats.Count > 1 && Show(c) is not null) Add(CatState.Watch, 1.5 * (.4 + P.Curious));
        Add(CatState.Groom, .65); Add(CatState.Stretch, .25); Add(CatState.Yawn, .2 * (_night ? 2 : 1));
        Add(CatState.Meow, .5 * P.Talk + (n.Food < 30 ? 1.2 * P.Talk + .4 : 0));
        Add(CatState.Knead, .3 * P.Cuddle * (n.Love > 50 ? 1 : .4));
        Add(CatState.Hunt, .35 * P.Play * (n.Energy > 35 ? 1 : .2) * calm);
        if ((c.PlatformId is null || onDecor || Climbs) && !inBox && UpTargets(c).Count > 0)
            Add(CatState.JumpUp, (Climbs && !onDecor ? 1.9 : onDecor ? 1.1 : .55) * P.Curious * (n.Energy > 30 ? 1 : .3) * calm);
        if (!inBox && !onDecor && (_walls.Count > 0 || ClimbsUp) && ClimbPlaces(c).Count > 0)
            Add(CatState.Climb, 1.35 * (.25 + P.Curious) * (n.Energy > 30 ? 1 : .25) * calm);
        if (c.PlatformId is not null) Add(CatState.JumpDown, onDecor ? .3 : Climbs ? .22 : .6);
        else if (!inBox && DownSide(c) != 0) Add(CatState.JumpDown, .15 * calm);
        if (Bowl is { Food: > 0 }) Add(CatState.Eat, Math.Pow((100 - n.Food) / 100, 1.2) * 5);
        if (_toys.Count > 0) Add(CatState.Play, ((100 - n.Fun) / 100 + .2) * 3 * P.Play * (n.Energy > 20 ? 1 : .2));
        if (FollowCursor && CursorRecent(2) && !_cats.Exists(q => q != c && q.State == CatState.Follow)) Add(CatState.Follow, P.Cuddle * (n.Love < 70 ? 1.2 : .5));
        if (c.PlatformId is null && !inBox) AddSpots(c, Add, calm);
        if (c.InBox is { Kind: DecorKind.Gift }) Add(CatState.Hide, .9);
        if (!inBox && Snow.Playable(c)) Add(CatState.Snow, (Time - c.SnowT > 60 ? 1.6 : .5) * (.35 + P.Play) * (n.Energy > 25 ? 1 : .2) * calm);
        if (_mischief is not null) Add(CatState.Press, PrankWish(c) * calm);
        double r = Rng.NextDouble() * o.Sum(x => x.W);
        foreach (var (s, w, go) in o)
        {
            r -= w;
            if (r > 0) continue;
            if (go is not null) { go(); return; }
            // A cat about to nap often goes to its bed, box or the top of the cat tree first.
            if (s is CatState.Sleep or CatState.Loaf && c.PlatformId is null && !inBox && _decor.Count > 0 && RestSpot(c) is { } spot && Rng.NextDouble() < .75)
            {
                GoToSpot(c, spot.Dec, spot.SpanId, s);
                return;
            }
            Settle(c, s);
            return;
        }
        SetState(c, CatState.Sit);
    }

    /// <summary>Goes over to a state, and for one in which it stays where it is a few steps aside first, if it would hide another cat.</summary>
    void Settle(Cat c, CatState s)
    {
        bool stays = s is CatState.Sit or CatState.Groom or CatState.Loaf or CatState.Sleep or CatState.Knead or CatState.Idle;
        if (stays && c.State != CatState.Walk && c.InBox is null)
        {
            if (Aside(c, c.X) is var free && Math.Abs(free - c.X) > 6) { SetState(c, CatState.Walk); c.Data.Tx = free; c.After = s; return; }
            if (c.PlatformId is not null && Crowded(c)) { SetState(c, UpTargets(c).Count > 0 && Rng.NextDouble() < .7 ? CatState.JumpUp : CatState.JumpDown); return; }
        }
        SetState(c, s);
    }

    /// <summary>Another cat is on the same small place, which has no room for two.</summary>
    bool Crowded(Cat c) => _cats.Exists(o => o != c && !o.IsAirborne && o.Wall is null && o.InBox is null && o.State != CatState.Held
        && SurfOf(o) == SurfOf(c) && Math.Abs(o.X - c.X) < (c.Side + o.Side) * .45);

    /// <summary>
    /// The nearest place to <paramref name="x"/> on its surface where a cat neither hides another one that rests there, or is about to, nor
    /// is hidden by it. Where there is none it stays with that place.
    /// </summary>
    double Aside(Cat c, double x)
    {
        if (_cats.Count < 2) return x;
        var g = SurfOf(c);
        static double Place(Cat o) => o.State is CatState.Walk or CatState.Run ? o.Data.Tx : o.X;
        var others = _cats.Where(o => o != c && o.InBox is null && o.Wall is null && !o.IsAirborne && o.State != CatState.Held && SurfOf(o) == g)
            .Select(o => (X: Place(o), Room: (c.Side + o.Side) * .6)).ToList();
        bool Free(double at) => others.TrueForAll(o => Math.Abs(o.X - at) >= o.Room - .01);
        if (Free(x)) return x;
        double mg = g.IsGround ? c.Side : 4, lo = g.X0 + mg, hi = g.X1 - mg, best = x, way = double.MaxValue;
        if (_view is { } v && g.IsGround) (lo, hi) = (Math.Max(lo, v.X0 + c.Side), Math.Min(hi, v.X1 - c.Side));
        foreach (var o in others)
            foreach (double at in new[] { o.X - o.Room, o.X + o.Room })
                if (at >= lo && at <= hi && Math.Abs(at - x) < way && Free(at)) (best, way) = (at, Math.Abs(at - x));
        return best;
    }

    /// <summary>
    /// Cats go on from one platform to the next, up, down and across, instead of only coming back down: for a screen full of small ones,
    /// such as the icons on a phone.
    /// </summary>
    public bool Climbs { get; set; }
    /// <summary>With <see cref="Climbs"/>: the highest leap, and the widest gap between two platforms.</summary>
    const double Leap = 178, Gap = 92;

    /// <summary>
    /// Higher surfaces within jumping range that overlap (roughly) the cat's current span. With <see cref="Climbs"/> also those beside it
    /// and a little lower.
    /// </summary>
    List<Span> UpTargets(Cat c)
    {
        var cur = SurfOf(c);
        var list = new List<Span>();
        foreach (var s in _all)
        {
            if (s == cur) continue;
            double rise = cur.Y - s.Y;
            if (Climbs && s.Decor is null)
            {
                double gap = Math.Max(s.EdgeX0 - cur.EdgeX1, cur.EdgeX0 - s.EdgeX1);
                if (s.IsGround || rise > Math.Min(Leap, MaxJumpUp) || rise < -Leap * .6 || gap > Gap || (gap < 0 && Math.Abs(rise) < 30) || s.Width < 40) continue;
                // Far across and far up at once is too much.
                if (gap > 0 && gap / Gap + Math.Max(0, rise) / Leap > 1.35) continue;
                list.Add(s);
                continue;
            }
            if (s.Decor is not null && !cur.IsGround && cur.Decor is null) continue;
            if (s.Decor is { } dec)
            {
                // Furniture is climbed one shelf at a time; a bed is a small hop.
                if (rise < 2 * dec.Pixel || rise > 40 * dec.Pixel) continue;
            }
            else if (s.Width < 60 || rise <= 40 || rise > LeapUp(c)) continue;
            if (s.EdgeX1 < cur.X0 - 80 || s.EdgeX0 > cur.X1 + 80) continue;
            list.Add(s);
        }
        return list;
    }

    /// <summary>The surface a cat would land on when dropping at x from height y (not its own).</summary>
    Span? SurfaceBelow(double x, double y, Span? exclude)
    {
        Span? best = null;
        foreach (var s in _all)
        {
            if (s == exclude || s.Y <= y + 10 || x < s.X0 || x > s.X1) continue;
            if (best is null || s.Y < best.Y) best = s;
        }
        if (best is null)
        {
            var g = GroundAt(x);
            if (g != exclude && g.Y > y + 10) best = g;
        }
        return best;
    }

    /// <summary>For a cat on a ground: -1/+1 when a lower ground lies just past that edge, else 0.</summary>
    int DownSide(Cat c)
    {
        var s = SurfOf(c);
        if (!s.IsGround) return c.X - s.EdgeX0 < s.EdgeX1 - c.X ? -1 : 1;
        bool l = SurfaceBelow(s.EdgeX0 - 60, s.Y, s) is not null && s.EdgeX0 - 60 > MinX;
        bool r = SurfaceBelow(s.EdgeX1 + 60, s.Y, s) is not null && s.EdgeX1 + 60 < MaxX;
        return l && r ? (c.X - s.EdgeX0 < s.EdgeX1 - c.X ? -1 : 1) : l ? -1 : r ? 1 : 0;
    }

    void Enter(Cat c)
    {
        var d = c.Data;
        switch (c.State)
        {
            case CatState.Walk:
                int way = Rng.NextDouble() < .5 ? -1 : 1;
                // Not side by side with another one.
                if (_cats.Exists(q => q != c && q.State == CatState.Walk && q.Facing == way && !q.IsAirborne && SurfOf(q) == SurfOf(c)) && Rng.NextDouble() < .8) way = -way;
                d.Tx = c.X + way * Range(60, 280);
                if (c.Outside) d.Tx = WayIn(c);
                else if (_view is { } v && c.Lost <= 0 && c.PlatformId is null)
                {
                    // Mostly it stays on this page. Now and then it takes a stroll to the next.
                    double to = Rng.NextDouble();
                    if (to < .2)
                    {
                        double far = (v.X1 - v.X0) * Range(.6, 1.1) * Math.Sign(d.Tx - c.X);
                        d.Tx = c.X + (c.X + far > MinX && c.X + far < MaxX ? far : -far);
                    }
                    else if (to < .6) d.Tx = M.Clamp(d.Tx, v.X0 + c.Side, v.X1 - c.Side);
                }
                d.Tx = Aside(c, d.Tx);
                break;
            case CatState.Run:
            {
                d.Tx = c.Outside ? WayIn(c) : Sprint(c);
                // Now and then it tears up and down.
                if (!c.Outside && c.Needs.Energy > 45 && Rng.NextDouble() < .2 + .4 * c.Profile.Play) d.N = Rng.Next(1, 4);
                c.After = Pick(CatState.Sit, CatState.Groom, CatState.Idle, CatState.Loaf);
                break;
            }
            case CatState.Sleep:
                c.After = Rng.NextDouble() < .7 ? Pick(CatState.Stretch, CatState.Yawn) : null;
                break;
            case CatState.Meow:
                Say(c, Lang.IsThai ? Pick("เมี้ยว~", "เหมียว!", "แง้ว", "เมี้ยวว") : Pick("Mew~", "Meow!", "Mrrow", "Meoww"));
                Meow(c);
                break;
            case CatState.Knead:
            case CatState.Pet:
                c.IsPurring = true;
                break;
            case CatState.Hunt:
                d.Wait = Range(1, 2.2);
                d.Tx = c.X + c.Facing * Range(50, 120);
                break;
            case CatState.JumpUp:
            {
                var ts = UpTargets(c);
                if (ts.Count == 0) { d.No = true; c.Leaps = 0; break; }
                if (Climbs)
                {
                    // Often several leaps one after the other, right across the screen, and not straight back.
                    d.LookUp = c.Leaps > 0;
                    c.Leaps = c.Leaps > 0 ? c.Leaps - 1 : Rng.NextDouble() < .6 ? Rng.Next(2, 6) : 0;
                    if (ts.Count > 1) ts.RemoveAll(s => s.Id == c.LeptFrom);
                    c.LeptFrom = SurfOf(c).Id;
                    if (c.Leaps > 0) c.After = CatState.JumpUp;
                }
                // Not where another cat is already, on something small.
                if (_cats.Count > 1 && ts.Exists(q => !Taken(q))) ts.RemoveAll(Taken);
                bool Taken(Span q) => q.Width < c.Side * 3 && _cats.Exists(o => o != c && o.PlatformId == q.Id && !o.IsAirborne);
                d.Target = ts[Rng.Next(ts.Count)].Id;
                break;
            }
            case CatState.JumpDown:
            {
                int side = DownSide(c);
                if (side == 0 && c.PlatformId is null) { d.No = true; break; }
                d.Side = side == 0 ? 1 : side;
                d.Target = SurfOf(c).Id;
                break;
            }
            case CatState.Play:
                d.N = 0; d.Max = (int)Range(3, 7); d.Bat = 0; d.Cool = 0;
                d.Toy = ToyFor(c);
                break;
            case CatState.Tree:
                d.Dec = DecorAt(c, DecorKind.XmasTree);
                d.Wait = Range(.6, 1.2); d.LookUp = true; d.Max = (int)Range(2, 5);
                break;
            case CatState.Hide:
                if (c.InBox is { Kind: DecorKind.Gift }) { d.Wait = Range(1, 1.8); break; }
                // Asked to hide somewhere else: off to a free present, if there is one.
                if (c.PlatformId is null && !c.IsAirborne && DecorNear(c, DecorKind.Gift).FirstOrDefault(b => b.Occupant is null && !Busy(b, c)) is { } gift)
                    GoToSpot(c, gift, null, CatState.Hide);
                break;
            case CatState.Snow:
                c.SnowT = Time;
                d.Max = (int)Range(2, 5); d.N = -1; d.Wait = Range(.2, .6);
                break;
            case CatState.Pointer:
                d.Max = (int)Range(5, 11); d.Wait = Range(1, 2);
                break;
            case CatState.Press:
                d.Target = PrankFor(c)?.Id;
                break;
            case CatState.Climb:
                d.Climb = c.Wall ?? PickClimb(c);
                break;
            case CatState.Come:
            {
                // By itself it only comes after the user to the page in view, without a word.
                d.No = c.Lost > 0 && Time - c.CalledT > 12;
                d.Tx = Aside(c, d.No || c.Outside ? WayIn(c) : CursorRecent(5) ? CurX : Seen(.5) + Range(-60, 60));
                break;
            }
            case CatState.Laser:
                d.Keen = Range(16, 34) * (.45 + c.Profile.Play); d.Sits = true; d.Lag = Range(.3, 1.2);
                break;
            case CatState.Watch:
                d.Lag = Range(.2, .6);
                break;
        }
    }

    /// <summary>Where a run takes it: toward the other end, as far as one sprint goes.</summary>
    double Sprint(Cat c)
    {
        double most = c.K * Range(140, 300);
        return c.X + M.Clamp(RunTo(c, SurfOf(c)) - c.X, -most, most);
    }

    void Exit(Cat c)
    {
        if (c.State is CatState.Sleep or CatState.Knead or CatState.Pet or CatState.Climb or CatState.Friend) c.IsPurring = false;
        if (c.With is not null && !_inGame) EndGame(c);
        // Talked out of it (picked up, stroked, clicked): not again right away.
        if (c.State == CatState.Press && c.Data.N < Pressed) _prankRest = Math.Max(_prankRest, Time + 60);
    }

    /// <summary>Returns true when the state is done.</summary>
    bool OnLand(Cat c)
    {
        switch (c.State)
        {
            case CatState.Hunt:
                c.After = Pick(CatState.Sit, CatState.Groom, CatState.Idle);
                c.Needs.Fun = Math.Min(100, c.Needs.Fun + 6);
                return true;
            case CatState.Fall:
                c.After = Rng.NextDouble() < .5 ? CatState.Groom : Pick(CatState.Run, CatState.Sit, CatState.Idle);
                return true;
            case CatState.Play:
            case CatState.Laser:
                return false;
            case CatState.Tag:
            case CatState.Spar:
            case CatState.Friend:
                return c.With is null;                          // the game was over before it came down
            case CatState.Climb:
                c.After = Pick(CatState.Sit, CatState.Idle, CatState.Groom);
                return true;
            case CatState.Wand:
                c.Data.Cr = 0;
                return false;
            case CatState.Snow:
                Snow.Dived(c);
                return false;
            case CatState.Pointer:
                c.Data.Cr = 0;
                return false;
            case CatState.Press:
                c.Data.Jumped = false;
                return c.Data.N == Pressed;
            case CatState.GoTo:
            {
                var d = c.Data;
                d.At = false; d.Jumped = false; c.T = 0;
                if (d.Target is not null && c.PlatformId == d.Target) { c.After = d.Then ?? CatState.Sit; return true; }
                return false;
            }
            default:
                return true;
        }
    }

    /// <summary>Per-frame update for grounded cats. Returns true when the state is done.</summary>
    bool Upd(Cat c, double dt)
    {
        var d = c.Data; var n = c.Needs;
        switch (c.State)
        {
            case CatState.Walk:
                // It stops now and then to look about.
                if (d.Wait > 0) { d.Wait -= dt; return false; }
                if (c.T > 1 && !c.Outside && c.Lost <= 0 && Math.Abs(d.Tx - c.X) > c.K * 16 && Rng.NextDouble() < dt * .16) { d.Wait = Range(.6, 2.2); return false; }
                return Go(c, d.Tx, c.K * 12, dt);

            case CatState.Run:
                if (Rng.NextDouble() < dt * 8) Dust(c);
                if (d.N > 0 && Math.Abs(d.Tx - c.X) < c.K * 12)
                {
                    // Round it goes, and off the other way.
                    d.N--;
                    d.Tx = M.Lerp(c.X, Sprint(c), Range(.45, 1));
                }
                return Go(c, d.Tx, c.K * 50, dt);

            case CatState.Idle:
            case CatState.Sit:
                // Its head goes after a pointer that moves close by.
                if (CursorRecent(.4) && _ptr is null && Math.Abs(CurX - c.X) < c.K * 70 && Math.Abs(CurY - c.Y) < c.K * 90) EyesOn(c, CurX, dt);
                return false;

            case CatState.Sleep:
                n.Energy = Math.Min(100, n.Energy + dt * 4);
                if (Rng.NextDouble() < dt * .9) Puff(c, ParticleKind.Z);
                return false;

            case CatState.Knead:
                n.Love = Math.Min(100, n.Love + dt * 2);
                if (Rng.NextDouble() < dt * 1.5) Puff(c, ParticleKind.Note);
                return false;

            case CatState.Hunt:
                if (!d.Jumped && c.T > d.Wait)
                {
                    d.Jumped = true;
                    var s = SurfOf(c);
                    JumpTo(c, M.Clamp(d.Tx, s.X0 + 8, s.X1 - 8), s.Y, .42);
                }
                return false;

            case CatState.JumpUp:
            {
                if (d.No || FindSpan(d.Target) is not { } w) return true;
                double tx = w.Width > 48 ? M.Clamp(c.X, w.EdgeX0 + 24, w.EdgeX1 - 24) : (w.EdgeX0 + w.EdgeX1) / 2;
                if (d.Jumped) return false;
                if (!d.At)
                {
                    double gx = M.Clamp(tx + (c.X < (w.EdgeX0 + w.EdgeX1) / 2 ? -1 : 1) * 50, MinX + 10, MaxX - 10);
                    if (Go(c, gx, c.K * 16, dt)) { d.At = true; c.T = 0; }
                    return false;
                }
                c.Facing = (w.EdgeX0 + w.EdgeX1) / 2 > c.X ? 1 : -1;
                if (c.T > (Climbs && d.LookUp ? .16 : .3 + Math.Max(0, c.Y - w.Y) / 1500))
                {
                    d.Jumped = true;
                    double inset = Inset(w), down = M.Clamp(c.X + c.Facing * 60, w.EdgeX0 + inset, w.EdgeX1 - inset);
                    LeapTo(c, down, w.At(down));
                }
                return false;
            }

            case CatState.JumpDown:
            {
                if (d.No) return true;
                var w = SurfOf(c);
                if (w.Id != d.Target) return true;
                double ex = d.Side < 0 ? w.EdgeX0 + 10 : w.EdgeX1 - 10;
                if (!d.At)
                {
                    if (Go(c, ex, c.K * 14, dt)) { d.At = true; c.T = 0; c.Facing = d.Side; }
                    return false;
                }
                if (c.T > .3 && !d.Jumped)
                {
                    double lx = M.Clamp(ex + d.Side * Range(50, 90), MinX + 12, MaxX - 12);
                    var below = SurfaceBelow(lx, c.Y, w) ?? GroundAt(lx);
                    d.Jumped = true;
                    LeapTo(c, lx, below.At(lx));
                }
                return false;
            }

            case CatState.Eat:
            {
                if (Bowl is not { Food: > 0 } bowl) return true;
                if (d.Wait > 0) { d.Wait -= dt; return false; }
                if (c.PlatformId is not null) { SetState(c, CatState.JumpDown); c.After = CatState.Eat; return false; }
                if (GroundAt(c.X).Id != bowl.SpanId) return true;
                if (d.Side == 0)
                {
                    // Pick the near side of the bowl, or the other side if a cat already eats there.
                    d.Side = c.X < bowl.X ? -1 : 1;
                    bool Taken(int sd) => _cats.Any(o => o != c && o.State == CatState.Eat && o.Data.Side == sd);
                    if (Taken(d.Side) && !Taken(-d.Side)) d.Side = -d.Side;
                }
                int side = d.Side;
                // A model pack cat stands so its mouth is just inside the near rim of the bowl (the bowl's top is ±22 wide).
                double reach = c.Skin is { EatReach: { } r } sk ? r * c.RenderK / sk.Pack.Scale + 6 : (c.D.Bl + c.D.Rh * .9) * c.K;
                double tx = bowl.X + side * reach;
                if (!d.At)
                {
                    if (Go(c, tx, c.K * (Math.Abs(tx - c.X) > 150 ? 40 : 14), dt)) { d.At = true; c.T = 0; c.Facing = -side; }
                    return false;
                }
                n.Food = Math.Min(100, n.Food + dt * 6);
                bowl.Food = Math.Max(0, bowl.Food - dt * .04);
                if (Rng.NextDouble() < dt * .8) Puff(c, ParticleKind.Heart);
                if (!((n.Food >= 99 && c.T > 7) || c.T > 12)) return false;   // at least one and a half bite-and-chew loops
                if (c.After is null && Rng.NextDouble() < .6) c.After = CatState.Groom;   // a wash after the meal
                return true;
            }

            case CatState.Play:
            {
                if (d.Toy is not { } y || !_toys.Contains(y))
                {
                    d.Toy = ToyFor(c);
                    if (d.Toy is null) return true;
                    y = d.Toy;
                }
                var s = SurfOf(c);
                d.Cool = Math.Max(0, d.Cool - dt);
                if (d.Lag > 0)
                {
                    // It has seen it, but the others are not off all at the same moment.
                    d.Lag -= dt; d.LookUp = y.Y < c.Y - c.Hang;
                    EyesOn(c, y.X, dt);
                    return false;
                }
                if (y.IsHeld)
                {
                    // Watches the toy in the user's hand, ready to chase it.
                    d.Bat = 0; d.LookUp = true;
                    double hx = y.X - c.X;
                    if (Math.Abs(hx) > 160) Go(c, y.X - Math.Sign(hx) * 100, c.K * 30, dt);
                    else c.Facing = hx >= 0 ? 1 : -1;
                    return c.T > 25;
                }
                d.LookUp = false;
                if (!Close(y.X))
                {
                    // Gone, pages away from where the user is: it looks after it for a moment, and lets it go.
                    d.Bat = Math.Max(0, d.Bat - dt); c.Hop = null;
                    EyesOn(c, y.X, dt);
                    return (d.Wait += dt) > 1.6;
                }
                if (y.On is null && !s.IsGround && (y.X < s.X0 - 24 || y.X > s.X1 + 24))
                {
                    // It bounces about somewhere else: to be watched until it has come down.
                    d.Bat = Math.Max(0, d.Bat - dt);
                    d.LookUp = y.Y < c.Y - c.Hang;
                    EyesOn(c, y.X, dt);
                    return c.T > 25;
                }
                if (y.On is { } tg && tg.Id != s.Id)
                {
                    d.Bat = 0;
                    if (Travel(c, tg, y.X - Math.Sign(y.X - c.X) * c.K * 12, c.K * 40, dt) != Trip.NoWay) return c.T > 25;
                    // Where it cannot get to: it looks for a while.
                    c.Facing = y.X >= c.X ? 1 : -1; d.LookUp = y.Y < c.Y - c.Hang;
                    return (d.Wait += dt) > 4 || c.T > 25;
                }
                c.Hop = null;
                d.Bat = Math.Max(0, d.Bat - dt);
                double reach = (c.D.Bl + c.D.Rh * 1.6 + c.Id % 3 * 3) * c.K, dx = y.X - c.X; // a little apart per cat
                if (Math.Abs(dx) > reach + 6 && d.Bat <= 0)
                {
                    bool rolling = Math.Abs(y.Vx) > 40 && Math.Sign(y.Vx) == Math.Sign(dx); // running away: run after it
                    Go(c, y.X - Math.Sign(dx) * reach, c.K * (rolling ? 55 : Math.Abs(dx) > 140 ? 46 : 16), dt);
                    return c.T > 25;
                }
                c.Facing = dx > 0 ? 1 : -1;
                if (d.N >= d.Max && d.Bat <= 0) return true;
                if (d.Bat <= 0 && d.Cool <= 0 && Math.Abs(y.Y + y.R - c.Y) < 40)
                {
                    d.Bat = .3; d.N++;
                    d.Cool = Range(.35, 1.1);                   // crouches and looks at it before the next one
                    Kick(c, y);
                    n.Fun = Math.Min(100, n.Fun + 14);
                    if (Rng.NextDouble() < .3) Meow(c, 1.2);
                }
                return c.T > 25;
            }

            case CatState.Wand:
                return UpdWand(c, dt);

            case CatState.GoTo:
                return UpdGoTo(c, dt);

            case CatState.Scratch:
                n.Fun = Math.Min(100, n.Fun + dt * 3);
                return false;

            case CatState.Nibble:
                return UpdNibble(c, dt);

            case CatState.Tree:
                return UpdTree(c, dt);

            case CatState.Hide:
                return UpdHide(c, dt);

            case CatState.Snow:
                return UpdSnow(c, dt);

            case CatState.Pointer:
                return UpdPointer(c, dt);

            case CatState.Press:
                return UpdPress(c, dt);

            case CatState.Climb:
                return UpdClimb(c, dt);

            case CatState.Laser:
                return UpdLaser(c, dt);

            case CatState.Tag:
            case CatState.Spar:
                return UpdGame(c, dt);

            case CatState.Friend:
                return UpdFriend(c, dt);

            case CatState.Watch:
                return UpdWatch(c, dt);

            case CatState.Follow:
            {
                if (!CursorRecent(2.5)) return true;
                double dx = CurX - c.X, far = Math.Abs(dx), near = c.K * 12;
                if (d.At)
                {
                    // Sits next to it, and lets it get away a little before it gets up again.
                    EyesOn(c, CurX, dt);
                    if (far < c.K * 32) d.Wait = Range(.2, .7);
                    else if ((d.Wait -= dt) <= 0) d.At = false;
                    return false;
                }
                if (far <= near || Go(c, CurX - Math.Sign(dx) * near, c.K * (far > 200 ? 40 : 14), dt)) { d.At = true; d.Wait = Range(.2, .7); }
                return false;
            }

            case CatState.Come:
            {
                if (d.Wait > 0) { d.Wait -= dt; return false; }
                if (c.PlatformId is not null) { SetState(c, CatState.JumpDown); c.After = CatState.Come; return false; }
                if (!d.At)
                {
                    if (Go(c, d.Tx, c.K * (Math.Abs(d.Tx - c.X) > 120 ? 44 : 14), dt))
                    {
                        d.At = true; c.T = 0;
                        if (d.No) return true;
                        Say(c, Lang.T("Mew?", "เมี้ยว?"));
                        Meow(c);
                    }
                    return false;
                }
                return c.T > 2.2;
            }

            case CatState.Pet:
                n.Love = Math.Min(100, n.Love + dt * 12);
                if (Rng.NextDouble() < dt * 2.2) Puff(c, ParticleKind.Heart);
                if (Time - c.PetT > .7)
                {
                    c.After = Rng.NextDouble() < .35 ? CatState.Knead : Pick(CatState.Sit, CatState.Loaf, CatState.Groom);
                    return true;
                }
                return false;

            default:
                return false;
        }
    }

    Pose? StatePose(Cat c)
    {
        var D = c.D; double now = c.Tick, t = c.T; var d = c.Data;
        if (c.Hop is { Ready: true } || c.Skid > 0) return Poses.Crouch(D, now, false);
        switch (c.State)
        {
            case CatState.Idle: return Poses.Stand(D, now, hy: Math.Sin(now * .8) * .3, tw: .16, tilt: Math.Sin(now * .6) * .08);
            case CatState.Sit: return Poses.Sit(D, now, tw: .06, hx: Math.Sin(now * .5) * .25);
            case CatState.Loaf: return Poses.Loaf(D, now, br: .02);
            case CatState.Sleep: return Poses.Loaf(D, now, br: .04, tw: .015, sleep: true);
            case CatState.Groom: return Poses.Groom(D, now, t);
            case CatState.Stretch: return Poses.Stretch(D, now, t / 2.8);
            case CatState.Yawn:
            {
                var p = Poses.Sit(D, now);
                double e = Math.Sin(Math.Min(1, t / 1.8) * Math.PI);
                p.Mouth = e; p.Tilt = e * .35; p.Eyes = e > .3 ? Eyes.Closed : Eyes.Open;
                return p;
            }
            case CatState.Meow:
            {
                var p = Poses.Sit(D, now);
                p.Mouth = Math.Max(0, Math.Sin(Math.Min(1, t / .7) * Math.PI)); p.Tilt = .22;
                return p;
            }
            case CatState.Knead: return Poses.Knead(D, now);
            case CatState.Hunt: return Poses.Crouch(D, now, c.T > d.Wait - .8);
            case CatState.JumpUp: return d.At && !d.Jumped ? Poses.Crouch(D, now, false) : null;
            case CatState.JumpDown: return d.At ? Poses.Crouch(D, now, false) : null;
            case CatState.Eat: return d.At ? Poses.Eat(D, now) : null;
            case CatState.Play:
                if (d.Bat > 0) return Poses.Bat(D, now, d.Bat);
                return c.Moving > 0 ? null : d.LookUp ? Poses.SitUp(D, now) : Poses.Crouch(D, now, true);
            case CatState.Wand:
                if (d.Bat > 0) return Poses.Bat(D, now, d.Bat);
                return c.Moving > 0 ? null : d.LookUp ? Poses.SitUp(D, now) : Poses.Crouch(D, now, d.Cr > .15);
            case CatState.GoTo: return d.At && !d.Jumped ? Poses.Crouch(D, now, false) : null;
            case CatState.Scratch: return Poses.Stretch(D, now, .16 + .06 * Math.Sin(t * 10));
            case CatState.Nibble:
                if (d.Bat > 0) return Poses.Bat(D, now, d.Bat);
                if (d.N == Batting) return Poses.Crouch(D, now, true);
                if (d.N != Rubbing) return Poses.Eat(D, now);
                goto case CatState.Pet;
            case CatState.Tree:
                return d.Bat > 0 ? Poses.Bat(D, now, d.Bat) : d.LookUp ? Poses.SitUp(D, now) : Poses.Crouch(D, now, true);
            case CatState.Hide: return Poses.Loaf(D, now);
            case CatState.Snow:
                if (d.Bat > 0) return Poses.Bat(D, now, d.Bat);
                return c.Moving > 0 ? null : d.LookUp ? Poses.SitUp(D, now) : Poses.Crouch(D, now, d.Side == 0);
            case CatState.Pointer:
            case CatState.Press:
                if (d.Bat > 0) return Poses.Bat(D, now, d.Bat);
                return c.Moving > 0 ? null : d.LookUp ? Poses.SitUp(D, now) : Poses.Crouch(D, now, true);
            case CatState.Laser:
            case CatState.Tag:
            case CatState.Spar:
                if (d.Bat > 0) return Poses.Bat(D, now, d.Bat);
                if (c.Moving > 0) return null;
                if (d.LookUp) return Poses.SitUp(D, now);
                if (d.Sits) return Poses.Sit(D, now, tw: .12);
                if (c.With is { Now: Game.Act.Chase } run && c == run.Two) return Poses.Stand(D, now, tw: .3);
                return Poses.Crouch(D, now, d.Cr > .15 || c.With is { Now: Game.Act.Wiggle });
            case CatState.Watch:
                if (d.Bat > 0) return Poses.Bat(D, now, d.Bat);
                return d.LookUp ? Poses.SitUp(D, now) : Poses.Sit(D, now, tw: .1);
            case CatState.Friend:
                if (c.Moving > 0) return null;
                if (c.With is not { } g) return Poses.Sit(D, now);
                if (g.Now == Game.Act.Wash) return c == g.One ? Poses.Groom(D, now, t) : Poses.Loaf(D, now, br: .03, sleep: true);
                if (g.Now == Game.Act.Rub) goto case CatState.Pet;
                return g.Now == Game.Act.Noses ? Poses.Stand(D, now, hy: -.6, tw: .12) : Poses.Sit(D, now, tw: .08);
            case CatState.Follow: return c.Moving > 0 ? null : Poses.SitUp(D, now);
            case CatState.Come: return d.At || d.Wait > 0 ? Poses.SitUp(D, now) : null;
            case CatState.Pet:
            {
                var p = Poses.Sit(D, now, tw: .04);
                p.Eyes = Eyes.Happy; p.Tilt = .12 + Math.Sin(now * 2) * .12;
                return p;
            }
            default: return null;
        }
    }

    /// <summary>
    /// The sprite animation for the cat's current moment, mirroring <see cref="PoseOf"/>: the name (fallbacks are the
    /// pack's job), seconds into it, and optionally a fixed position 0..1 (jumps follow the vertical speed, bats their swing).
    /// </summary>
    internal (string Name, double T, double? Phase) AnimOf(Cat c)
    {
        double now = c.Tick, t = c.T; var d = c.Data;
        if (c.State == CatState.Held) return ("held", now, null);
        if (c.Wall is { } climb && c.Skin is not null) return ClimbAnim(c, climb);
        if (c.IsAirborne) return ("jump", 0, c.Vy < -250 ? .3 : c.Vy > 250 ? .9 : .6);
        if (c.LandT > 0 || c.Skid > 0) return ("crouch", 0, 0);
        if (c.Hop is { Ready: true }) return ("jump", 0, 0);
        (string, double, double?)? s = c.State switch
        {
            CatState.Idle => ("idle", now, null),
            CatState.Sit => ("sit", now, null),
            CatState.Loaf => ("loaf", now, null),
            CatState.Sleep => ("sleep", now, null),
            CatState.Groom => ("groom", t, null),
            CatState.Stretch => ("stretch", 0, t / 2.8),
            CatState.Yawn => ("yawn", 0, Math.Min(.99, t / 1.8)),
            CatState.Meow => ("meow", 0, Math.Min(.99, t / .7)),
            CatState.Knead => ("knead", now, null),
            CatState.Hunt => ("crouch", now, null),
            CatState.JumpUp when d.At && !d.Jumped => ("jump", 0, 0),
            CatState.JumpDown when d.At => ("crouch", now, null),
            CatState.Climb when d.Climb is { Step: Ascent.Stage.Ready } => ("jump", 0, 0),
            CatState.Eat when d.At => ("eat", t + c.Id % 3 * 1.5, null),   // from the first bite; cats side by side keep their own rhythm
            CatState.Play when d.Bat > 0 => ("bat", 0, Math.Clamp(1 - d.Bat / .3, 0, .99)),
            CatState.Play when c.Moving <= 0 => (d.LookUp ? "lookup" : "crouch", now, null),
            CatState.Wand when d.Bat > 0 => ("bat", 0, Math.Clamp(1 - d.Bat / .3, 0, .99)),
            CatState.Wand when c.Moving <= 0 => (d.LookUp ? "lookup" : "crouch", now, null),
            CatState.GoTo when d.At && !d.Jumped => ("crouch", now, null),
            CatState.Scratch => ("stretch", 0, .25 + .12 * Math.Sin(t * 10)),
            CatState.Nibble when d.Bat > 0 => ("bat", 0, Math.Clamp(1 - d.Bat / .3, 0, .99)),
            CatState.Nibble when d.N == Batting => ("crouch", now, null),
            CatState.Nibble when d.N == Rubbing => ("pet", now, null),
            CatState.Nibble => ("eat", t + c.Id % 3 * 1.5, null),   // nibbles cat grass at the slow eating pace
            CatState.Tree when d.Bat > 0 => ("bat", 0, Math.Clamp(1 - d.Bat / .3, 0, .99)),
            CatState.Tree => (d.LookUp ? "lookup" : "crouch", now, null),
            CatState.Hide => ("loaf", now, null),
            CatState.Snow when d.Bat > 0 => ("bat", 0, Math.Clamp(1 - d.Bat / .3, 0, .99)),
            CatState.Snow when c.Moving <= 0 => (d.LookUp ? "lookup" : "crouch", now, null),
            CatState.Pointer or CatState.Press when d.Bat > 0 => ("bat", 0, Math.Clamp(1 - d.Bat / .3, 0, .99)),
            CatState.Pointer or CatState.Press when c.Moving <= 0 => (d.LookUp ? "lookup" : "crouch", now, null),
            CatState.Laser or CatState.Tag or CatState.Spar or CatState.Watch when d.Bat > 0 => ("bat", 0, Math.Clamp(1 - d.Bat / .3, 0, .99)),
            CatState.Tag when c.Moving <= 0 && !d.LookUp && c.With is { Now: Game.Act.Chase } run && c == run.Two => ("idle", now, null),
            CatState.Laser or CatState.Tag or CatState.Spar when c.Moving <= 0 => (d.LookUp ? "lookup" : d.Sits ? "sit" : "crouch", now, null),
            CatState.Watch => (d.LookUp ? "lookup" : "sit", now, null),
            CatState.Friend when c.Moving <= 0 => c.With?.Now switch
            {
                Game.Act.Wash => c == c.With.One ? ("groom", c.With.T, null) : ("loaf", now, null),
                Game.Act.Rub => ("pet", now, null),
                Game.Act.Noses => ("idle", now, null),
                _ => ("sit", now, null),
            },
            CatState.Follow when c.Moving <= 0 => ("lookup", now, null),
            CatState.Come when d.At || d.Wait > 0 => ("lookup", now, null),
            CatState.Pet => ("pet", now, null),
            _ => null,
        };
        if (s is { } v) return v;
        if (c.Moving > 0) return (c.Runs ? "run" : "walk", now, null);
        return ("idle", now, null);
    }

    internal Pose PoseOf(Cat c)
    {
        var D = c.D; double now = c.Tick;
        Pose p;
        if (c.State == CatState.Held) p = Poses.Dangle(D, now);
        else if (c.IsAirborne) p = Poses.Air(D, now, M.Clamp(-c.Vy / 900, -1, 1));
        else if (c.LandT > 0) p = Poses.Crouch(D, now, false);
        else p = StatePose(c) ?? (c.Moving > 0 ? (c.Runs ? Poses.Run(D, now) : Poses.Walk(D, now)) : Poses.Stand(D, now, tw: .15));
        if (p.Eyes == Eyes.Open && c.BlinkT > 0) p.Eyes = Eyes.Closed;
        p.Look = c.Look;
        p.EarTw = Math.Max(p.EarTw, c.Ear);
        return p;
    }
}
