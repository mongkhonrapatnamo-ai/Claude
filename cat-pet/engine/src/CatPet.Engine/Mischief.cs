namespace CatPet.Engine;

/// <summary>What pressing a button does (see <see cref="PrankTarget"/>).</summary>
public enum PrankKind
{
    /// <summary>A harmless button of the host itself, such as play/pause on a music widget.</summary>
    Press,
    /// <summary>The minimise button of a window.</summary>
    Minimize,
    /// <summary>The close button of a window, for apps the user has picked. The cat counts down from 3 first.</summary>
    Close,
}

/// <summary>
/// A button a cat may press: where it is now (<paramref name="Box"/>, world units) and what it does. The engine never presses
/// anything: the host acts when it gets <see cref="CatEventKind.Prank"/>.
/// </summary>
/// <param name="Id">Must stay the same while the button exists, e.g. "min:" + HWND.</param>
/// <param name="Name">What the user calls it (the app's name), for the warning before an app is closed.</param>
public sealed record PrankTarget(string Id, PrankKind Kind, RectD Box, string Name = "");

/// <summary>
/// Mischief: cats kick the mouse pointer about like a ball and press buttons. Off until the user turns it on.
/// Every frame the host calls <see cref="CatWorld.SetCursor"/> with the real mouse position, then <see cref="CatWorld.Step"/>,
/// then moves the mouse to <see cref="Pointer"/> when that is not null (move only, never click).
/// </summary>
public sealed class Mischief
{
    readonly CatWorld _world;
    double _often = .5;
    internal Mischief(CatWorld world) => _world = world;

    /// <summary>The main switch.</summary>
    public bool On { get; set; }
    /// <summary>Cats may kick the mouse pointer about while the user is not using the mouse.</summary>
    public bool PlayWithPointer { get; set; } = true;
    /// <summary>Cats may press the <see cref="PrankKind.Press"/> and <see cref="PrankKind.Minimize"/> buttons in <see cref="Targets"/>.</summary>
    public bool PressButtons { get; set; } = true;
    /// <summary>Cats may press the <see cref="PrankKind.Close"/> buttons in <see cref="Targets"/>, after a countdown.</summary>
    public bool CloseApps { get; set; }
    /// <summary>How often, 0 (now and then) to 1 (all the time).</summary>
    public double Often { get => _often; set => _often = double.IsFinite(value) ? M.Clamp(value, 0, 1) : .5; }

    /// <summary>
    /// The host sets this while the cats must keep their paws off: a game or anything in full screen is in front, the user has typed
    /// in the last few seconds, or holds a mouse button. Whatever is going on stops at once.
    /// </summary>
    public bool Busy { get; set; }

    /// <summary>
    /// Where the mouse pointer (its hot spot) belongs now that a cat has kicked it, in world units; null = it is the user's.
    /// It turns null as soon as the user moves the mouse or presses a button.
    /// </summary>
    public (double X, double Y)? Pointer => _world.PointerNow;

    /// <summary>The buttons there are now. Give the engine a new list when windows move, open or close (together with the surfaces).</summary>
    public IReadOnlyList<PrankTarget> Targets { get; private set; } = [];

    public void SetTargets(IEnumerable<PrankTarget> targets) =>
        Targets = [.. targets.Where(t => !string.IsNullOrEmpty(t.Id) && Enum.IsDefined(t.Kind) && double.IsFinite(t.Box.X0 + t.Box.X1 + t.Box.Y0 + t.Box.Y1))];

    /// <summary>The app a cat is about to close and the seconds left to stop it (<see cref="Stop"/>), or null.</summary>
    public (Cat Cat, PrankTarget Target, double Seconds)? Closing => _world.ClosingNow;

    /// <summary>The user says no (Esc, or a Stop button): the mouse is handed back, nothing gets pressed, and the cats behave for a while.</summary>
    public void Stop() => _world.StopMischief();

    /// <summary>Lets a cat kick the pointer right away, for a "try it" button. False when no cat can get at it.</summary>
    public bool TryPointer() => _world.TryPointer();

    /// <summary>Lets a cat go and press a button right away (one of this id, or any). False when no cat can get at it.</summary>
    public bool TryPress(string? id = null) => _world.TryPress(id);
}

public sealed partial class CatWorld
{
    Mischief? _mischief;
    /// <summary>Cats up to no good: kicking the mouse pointer about, pressing buttons.</summary>
    public Mischief Mischief => _mischief ??= new Mischief(this);

    // ------------------------------------------------------------------ the pointer as a ball

    /// <summary>
    /// The arrow as a ball: its middle is 5 right of and 9 below the tip that <see cref="SetCursor"/> reports, and it stands 9 above the floor.
    /// </summary>
    const double TipX = 5, TipY = 9, ArrowR = 9;

    Toy? _ptr;
    /// <summary>When the first kick was, and the last one.</summary>
    double _ptr0, _ptrT;
    double _devX, _devY, _ptrRest = 15, _prankRest = 30;
    string? _lastPrank;

    double Seldom(double rare, double often) => Range(.7, 1.3) * M.Lerp(rare, often, Math.Pow(Mischief.Often, .7));
    /// <summary>How long the mouse must lie still before a cat takes an interest.</summary>
    double PointerIdle => M.Lerp(15, 4, Mischief.Often);

    bool PointerFree => _mischief is { On: true, PlayWithPointer: true, Busy: false } && !ReducedMotion && _curIn && !_curTouch
        && !Laser.On && !Wand.On && _drag is null && _toyDrag is null;

    internal (double X, double Y)? PointerNow => _ptr is { } p && PointerFree ? (p.X - TipX, p.Y - TipY) : null;

    double PtrX => _ptr?.X ?? _curX + TipX;
    double PtrY => _ptr?.Y ?? _curY + TipY;

    /// <summary>Highest a cat leaps for the pointer or a button: as high as it would jump onto a window, within reason.</summary>
    double PrankLeap(Cat c) => Math.Min(MaxJumpUp, c.K * 160);

    /// <summary>
    /// True while the mouse is just where a cat kicked it. Anything else is the user's hand, and the cats let go at once.
    /// (Rounding to whole pixels stays within 3 units; the small steps of a slow hand add up within a few frames.)
    /// </summary>
    bool StillKicked(double x, double y, bool present)
    {
        if (_ptr is not { } p) return false;
        double dx = x - (p.X - TipX), dy = y - (p.Y - TipY);
        // Whole pixels are up to one unit off. More than that in the same direction, frame after frame, is a hand moving slowly.
        static double Beyond(double v) => Math.Sign(v) * Math.Max(0, Math.Abs(v) - 1);
        _devX = _devX * .8 + Beyond(dx); _devY = _devY * .8 + Beyond(dy);
        if (present && dx * dx + dy * dy <= 9 && _devX * _devX + _devY * _devY <= 4) return true;
        ReleasePointer(byUser: true);
        return false;
    }

    void ReleasePointer(bool byUser)
    {
        _ptr = null; _devX = _devY = 0;
        _ptrRest = Time + Seldom(600, 45);
        foreach (var c in _cats)
        {
            if (c.State != CatState.Pointer || c.IsAirborne) continue;
            bool chase = byUser && FollowCursor && Rng.NextDouble() < .5;
            SetState(c, chase ? CatState.Follow : CatState.Sit);
            if (byUser && Rng.NextDouble() < .4) Say(c, Lang.IsThai ? Pick("แง้ว!", "เอาคืนมา~") : Pick("Hey!", "Mine~"));
        }
    }

    /// <summary>A paw hits the pointer: from now on it is a ball, until it lies still or the user takes it back.</summary>
    void KickPointer(Cat c, int dir, bool air)
    {
        if (_ptr is null)
        {
            _ptr = new Toy(ToyKind.Ball, -1) { X = _curX + TipX, Y = _curY + TipY, R = ArrowR };
            _ptr0 = Time;
        }
        _ptrT = Time;
        // Little taps and now and then a real kick.
        double hard = air || Rng.NextDouble() < .4 ? Range(.75, 1.15) : Range(.3, .6);
        _ptr.Vx = dir * 300 * hard;
        _ptr.Vy = -(air ? Range(40, 160) : 150 + 220 * hard);
        c.Data.N++; c.Data.Side = 0; c.Data.Cool = .3;
        c.Needs.Fun = Math.Min(100, c.Needs.Fun + 10);
        if (Rng.NextDouble() < .2) Meow(c, 1.2);
    }

    static bool FreeForMischief(Cat c) => !c.IsAirborne && c.Needs.Energy >= 25 && c.Profile.Play > .15
        && c.State is CatState.Idle or CatState.Walk or CatState.Run or CatState.Sit or CatState.Loaf or CatState.Groom or CatState.Yawn
            or CatState.Meow or CatState.Follow or CatState.Hunt;

    /// <summary>Per step, after the cats: the kicked pointer flies and rolls, paws in the air hit things, and idle cats notice a mouse lying still.</summary>
    void UpdateMischief(double dt)
    {
        if (_mischief is null) return;
        if (_ptr is not null && !PointerFree) ReleasePointer(byUser: false);
        if (_ptr is { } p)
        {
            StepToy(p, dt);
            var scr = _screens.FirstOrDefault(s => _curX >= s.Bounds.X0 && _curX < s.Bounds.X1 && _curY >= s.Bounds.Y0 - 1 && _curY <= s.Bounds.Y1 + 1);
            if (scr is not null)
            {
                // It stays on its own monitor.
                double lo = scr.Bounds.X0 + TipX + 2, hi = scr.Bounds.X1 - 14;
                if (p.X < lo) { p.X = lo; p.Vx = Math.Abs(p.Vx) * .7; }
                if (p.X > hi) { p.X = hi; p.Vx = -Math.Abs(p.Vx) * .7; }
                if (p.Y < scr.Bounds.Y0 + TipY + 2) { p.Y = scr.Bounds.Y0 + TipY + 2; p.Vy = Math.Max(0, p.Vy); }
            }
        }
        foreach (var c in _cats)
        {
            if (!c.IsAirborne || c.Data.Cool > 0) continue;
            double top = c.Y - c.Hang * 1.25, mid = c.X + c.Facing * c.Half * .3, reach = c.Half * 1.1 + 6;
            if (c.State == CatState.Pointer && PointerFree && (_ptr is not null || Time - _curT > 1) && PtrY > top - 6 && PtrY < c.Y + 4 && Math.Abs(PtrX - mid) < reach)
                KickPointer(c, c.Facing, air: true);
            else if (c.State == CatState.Press && c.Data is { Jumped: true, N: Eyeing } && PranksFree && FindTarget(c.Data.Target) is { } t)
            {
                var (bx, by) = Middle(t);
                if (by > top - 6 && by < c.Y + 4 && Math.Abs(bx - mid) < reach) DoPrank(c, t);
            }
        }
        int players = _cats.Count(c => c.State == CatState.Pointer);
        if (_ptr is { } q)
        {
            bool still = q.On is not null && q.Vy == 0 && Math.Abs(q.Vx) < 6;
            if (players == 0 && (still || Time - _ptrT > 2.5)) { ReleasePointer(byUser: false); return; }
        }
        // A cat notices the mouse lying still; another one may join in while the game is young.
        bool ready = _ptr is not null ? players == 1 && Time - _ptr0 < 9 : players == 0 && PointerFree && Time >= _ptrRest && Time - _curT >= PointerIdle;
        if (!ready) return;
        foreach (var c in _cats)
        {
            if (!FreeForMischief(c)) continue;
            bool comfy = c.State == CatState.Loaf || c.InBox is not null || Plat(c.PlatformId)?.Decor is not null;
            if (Rng.NextDouble() >= dt * (comfy ? .03 : .14) * DayWish(CatState.Pointer, .3 + c.Profile.Play, c)) continue;
            if (Under(c, PtrX, PtrY) is null) continue;
            SetState(c, CatState.Pointer);
            break;
        }
    }

    internal bool TryPointer()
    {
        if (!PointerFree || _ptr is not null) return false;
        var c = _cats.Where(o => !o.IsAirborne && o.State is not (CatState.Held or CatState.Eat or CatState.Pet) && Under(o, PtrX, PtrY) is not null)
            .OrderBy(o => (o.State == CatState.Sleep ? 9999 : 0) + Math.Abs(o.X - PtrX)).FirstOrDefault();
        if (c is null) return false;
        SetState(c, CatState.Pointer);
        return true;
    }

    /// <summary>The surface to stand on to get at the point (x, y) above it, or null when this cat cannot.</summary>
    Span? Under(Cat c, double x, double y)
    {
        Span? best = null;
        double leap = PrankLeap(c) + c.Hang * .8;
        foreach (var s in _all)
        {
            if (x < s.X0 - 6 || x > s.X1 + 6 || s.Y < y - 2 || s.Y - y > leap || !CanGet(c, s, x)) continue;
            if (best is null || s.Y < best.Y) best = s;
        }
        return best;
    }

    /// <summary>Whether a cat can get to x on a surface from where it is with one jump.</summary>
    bool CanGet(Cat c, Span s, double x)
    {
        var cur = SurfOf(c);
        return cur.Id == s.Id || (cur.Y - s.Y <= MaxJumpUp && Math.Abs(M.Clamp(x, cur.X0, cur.X1) - x) <= 170);
    }

    /// <summary>Takes a cat to x on a surface, with a jump up or down to it on the way. True once it stands there.</summary>
    bool GetTo(Cat c, Span s, double x, double speed, double dt)
    {
        var cur = SurfOf(c);
        if (s.X1 - s.X0 > 16) x = M.Clamp(x, s.X0 + 6, s.X1 - 6);
        if (cur.Id == s.Id) return Go(c, x, speed, dt);
        if (c.Data.Cool > 0) return false;
        int dir = Math.Sign(x - c.X); if (dir == 0) dir = c.Facing;
        if (Math.Abs(x - c.X) > 110 && !Go(c, x - dir * 80, speed, dt)) return false;
        c.Data.Cool = 1;
        bool up = s.Y < cur.Y;
        JumpTo(c, M.Clamp(x - dir * Range(10, 26), s.X0 + 6, Math.Max(s.X0 + 6, s.X1 - 6)), s.Y, up ? M.Clamp(.45 + (cur.Y - s.Y) / 1100, .45, .95) : .45);
        return false;
    }

    /// <summary>Stalks the pointer, leaps for it when it hangs high, then bats it back and forth.</summary>
    bool UpdPointer(Cat c, double dt)
    {
        var d = c.Data; var n = c.Needs;
        d.Bat = Math.Max(0, d.Bat - dt); d.Cool = Math.Max(0, d.Cool - dt);
        if (!PointerFree || (_ptr is null && (d.N > 0 || Time - _curT < 1)))
        {
            // Gone, or moving in the user's hand: worth a chase.
            if (_curIn && CursorRecent(1.5) && FollowCursor) c.After = CatState.Follow;
            return true;
        }
        n.Fun = Math.Min(100, n.Fun + dt * 3);
        double px = PtrX, py = PtrY;
        bool enough = d.N >= d.Max || (_ptr is not null && Time - _ptr0 > 15);
        if ((enough && d.Bat <= 0 && Math.Abs(_ptr?.Vx ?? 0) < 60) || c.T > 32)
        {
            c.Facing = px >= c.X ? 1 : -1;
            if (d.N > 0 && Rng.NextDouble() < .6) Say(c, Lang.IsThai ? Pick("ของฉัน~", "ฮิฮิ", "สนุกจัง!") : Pick("Mine~", "Hehe~", "Again!"));
            c.After = CatState.Sit;
            return true;
        }
        if (d.Bat > 0) return false;
        if (Under(c, px, py) is not { } stage)
        {
            // Out of reach: sits below it and complains.
            d.Cr = 0; d.LookUp = true;
            if (_ptr is not null) return false;                     // on its way down
            c.Facing = px >= c.X ? 1 : -1;
            if (d.Wait > 0 && (d.Wait -= dt) <= 0) Say(c, Lang.IsThai ? Pick("ลงมานะ~", "เอื้อมไม่ถึง~") : Pick("Come down~", "Can't reach~"));
            return c.T > 5;
        }
        var cur = SurfOf(c);
        if (cur.Id != stage.Id)
        {
            // It may only be passing over another surface: wait and see where it comes down.
            if (_ptr is { } fly && (fly.On is null || Math.Abs(fly.Vx) > 90)) { c.Facing = px >= c.X ? 1 : -1; if (Math.Abs(px - c.X) > c.Half * 2) Go(c, px, c.K * 60, dt); return false; }
            GetTo(c, stage, px, c.K * (_ptr is null ? 18 : 40), dt);
            return false;
        }
        double h = cur.Y - py;
        if (h < c.Hang * .9)
        {
            // Low: next to it, on the side from which a swat sends it where there is room (or to the other cat).
            if (d.Side == 0) d.Side = KickSide(c, cur, px);
            double reach = (c.D.Bl + c.D.Rh * 1.6) * c.K, stand = px - d.Side * reach;
            // Round it with a dash, slower for the last bit.
            double far = Math.Abs(stand - c.X), speed = _ptr is null ? 14 : far > 60 || Math.Abs(_ptr.Vx) > 60 ? 82 : 42;
            if (far > 7 && !Go(c, stand, c.K * speed, dt)) { d.Cr = 0; d.LookUp = false; return false; }
            int face = px >= c.X ? 1 : -1;
            c.Facing = face; d.LookUp = false;
            d.Cr += dt;
            if (d.Cr < (_ptr is null ? .8 : .08) || d.Cool > 0) return false;     // the first time it wiggles before it strikes
            d.Cr = 0; d.Bat = .3;
            if (Math.Abs(px - c.X) < reach + 30) KickPointer(c, face, air: false);
            return false;
        }
        if (_ptr is not null) { c.Facing = px >= c.X ? 1 : -1; d.LookUp = true; return false; }    // in the air: it will come down
        // High: right under it, a wiggle, and up.
        double under = px - c.Facing * c.Half * .3;
        if (Math.Abs(under - c.X) > 10 && !Go(c, under, c.K * 14, dt)) { d.Cr = 0; d.LookUp = false; return false; }
        d.LookUp = d.Cr < .5;
        d.Cr += dt;
        if (d.Cr > 1.1 && d.Cool <= 0) { d.Cr = 0; LeapAt(c, cur, px, h); }
        return false;
    }

    /// <summary>Straight up at something h above the surface.</summary>
    void LeapAt(Cat c, Span s, double x, double h)
    {
        double rise = Math.Max(c.K * 10, h - c.Hang * .75);
        JumpTo(c, M.Clamp(x - c.Facing * c.Half * .3, s.X0 + 8, Math.Max(s.X0 + 8, s.X1 - 8)), s.Y, Math.Max(.34, Math.Sqrt(8 * rise / Gravity)));
    }

    /// <summary>Which way to send the pointer: away from a near edge, to a cat that plays along, else usually back where it came from.</summary>
    int KickSide(Cat c, Span s, double px)
    {
        double lo = s.X0, hi = s.X1;
        if (_screens.FirstOrDefault(q => px >= q.Bounds.X0 && px <= q.Bounds.X1) is { } scr) { lo = Math.Max(lo, scr.Bounds.X0); hi = Math.Min(hi, scr.Bounds.X1); }
        if (px - lo < 150) return 1;
        if (hi - px < 150) return -1;
        int from = px >= c.X ? 1 : -1;                              // the way it goes without walking round it
        if (_ptr is null) return from;
        if (_cats.FirstOrDefault(o => o != c && o.State == CatState.Pointer) is { } mate && Math.Abs(mate.X - px) > 60) return mate.X >= px ? 1 : -1;
        return Rng.NextDouble() < .6 ? -from : from;
    }

    // ------------------------------------------------------------------ pressing buttons

    const int Going = 0, Eyeing = 1, Swatting = 2, Pressed = 3;

    bool PranksFree => _mischief is { On: true, Busy: false } && _drag is null && _toyDrag is null;
    bool Allowed(PrankTarget t) => t.Kind == PrankKind.Close ? Mischief.CloseApps : Mischief.PressButtons;
    PrankTarget? FindTarget(string? id) => id is null ? null : Mischief.Targets.FirstOrDefault(t => t.Id == id) is { } t && Allowed(t) ? t : null;
    static (double X, double Y) Middle(PrankTarget t) => ((t.Box.X0 + t.Box.X1) / 2, (t.Box.Y0 + t.Box.Y1) / 2);

    internal (Cat, PrankTarget, double)? ClosingNow
    {
        get
        {
            foreach (var c in _cats)
                if (c.State == CatState.Press && c.Data.N == Eyeing && FindTarget(c.Data.Target) is { Kind: PrankKind.Close } t) return (c, t, Math.Max(0, c.Data.Wait));
            return null;
        }
    }

    /// <summary>
    /// Where a cat stands to press a button: on an edge just above it to reach down, or under it to reach or leap up. Null = it cannot.
    /// </summary>
    (Span S, double X, bool Leap, bool Up)? PressSpot(Cat c, PrankTarget t)
    {
        var (bx, by) = Middle(t);
        (Span S, double X, bool Leap, bool Up)? best = null;
        double cost = double.MaxValue, paw = (c.D.Bl + c.D.Rh * 1.3) * c.K;
        foreach (var s in _all)
        {
            if (bx < s.X0 - 8 || bx > s.X1 + 8) continue;
            double h = s.Y - by;
            bool down = h <= 0 && -h <= Math.Max(24, c.Hang * .55), leap = h > c.Hang * .9;
            if (!down && (h <= 0 || h > PrankLeap(c) + c.Hang * .75)) continue;
            if (!CanGet(c, s, bx)) continue;
            double w = down ? 0 : leap ? 200 + h : 60;
            if (w >= cost) continue;
            // From the side it comes from, unless there is no room to stand there.
            int side = c.X <= bx ? 1 : -1;
            double x = leap ? bx - side * c.Half * .3 : bx - side * paw;
            if (!leap && (x < s.X0 + 6 || x > s.X1 - 6)) { side = -side; x = bx - side * paw; if (x < s.X0 + 6 || x > s.X1 - 6) x = M.Clamp(x, s.X0 + 6, Math.Max(s.X0 + 6, s.X1 - 6)); }
            best = (s, x, leap, !down); cost = w;
        }
        return best;
    }

    /// <summary>A button this cat could press now (not the last one again, if there is another).</summary>
    PrankTarget? PrankFor(Cat c)
    {
        var can = Mischief.Targets.Where(t => Allowed(t) && PressSpot(c, t) is not null).ToList();
        if (can.Count > 1) can.RemoveAll(t => t.Id == _lastPrank);
        return can.Count == 0 ? null : can[Rng.Next(can.Count)];
    }

    double PrankWish(Cat c) => PranksFree && Time >= _prankRest && Mischief.Targets.Count > 0 && c.InBox is null && c.Needs.Energy >= 20
        && !_cats.Any(o => o.State == CatState.Press) ? .5 + c.Profile.Play : 0;

    internal bool TryPress(string? id)
    {
        if (!PranksFree || _cats.Any(o => o.State == CatState.Press)) return false;
        double Far(Cat c) => FindTarget(id) is { } t ? Math.Abs(Middle(t).X - c.X) + Math.Abs(Middle(t).Y - c.Y) : 0;
        foreach (var c in _cats.Where(o => !o.IsAirborne && o.State is not (CatState.Held or CatState.Eat or CatState.Pet or CatState.Pointer))
            .OrderBy(o => o.State == CatState.Sleep ? 1 : 0).ThenBy(Far).ToArray())
        {
            var t = id is null ? PrankFor(c) : FindTarget(id) is { } one && PressSpot(c, one) is not null ? one : null;
            if (t is null) continue;
            SetState(c, CatState.Press);
            c.Data.Target = t.Id;
            return true;
        }
        return false;
    }

    /// <summary>Goes to a button, eyes it (before closing an app it counts down), presses it with a paw, and is proud of itself.</summary>
    bool UpdPress(Cat c, double dt)
    {
        var d = c.Data;
        d.Bat = Math.Max(0, d.Bat - dt); d.Cool = Math.Max(0, d.Cool - dt);
        if (d.N == Pressed) return d.Bat <= 0 && (d.Wait -= dt) <= 0;
        if (!PranksFree || FindTarget(d.Target) is not { } t || PressSpot(c, t) is not { } spot) return true;
        switch (d.N)
        {
            case Going:
                if (c.T > 25) return true;
                if (!GetTo(c, spot.S, spot.X, c.K * 18, dt)) return false;
                d.N = Eyeing; d.Cr = 0; d.LookUp = spot.Up;
                d.Wait = t.Kind == PrankKind.Close ? 3 : Range(.8, 1.4); d.Max = 4;
                c.Facing = Middle(t).X >= c.X ? 1 : -1;
                _events.Enqueue(new CatEvent(CatEventKind.PrankWarning, c, 1, t.Name, t));
                return false;
            case Eyeing:
                // The window has moved: after it.
                if (SurfOf(c).Id != spot.S.Id || Math.Abs(spot.X - c.X) > 16) { d.N = Going; return false; }
                d.Wait -= dt;
                if (t.Kind == PrankKind.Close && (int)Math.Ceiling(d.Wait) is var left && left > 0 && left < d.Max)
                {
                    d.Max = left;
                    Say(c, left == 3 ? Lang.T("Closing it in 3...", "จะปิดละนะ 3...") : $"{left}...");
                }
                if (d.Wait > 0) return false;
                if (spot.Leap)
                {
                    if (d.Side++ > 2) return true;                 // three leaps and still missed
                    d.Jumped = true; d.Wait = .5;
                    LeapAt(c, spot.S, Middle(t).X, spot.S.Y - Middle(t).Y);
                    return false;
                }
                d.N = Swatting; d.Bat = .3;
                return false;
            default:
                if (d.Bat <= .15) DoPrank(c, t);
                return false;
        }
    }

    /// <summary>The paw is on the button: tells the host.</summary>
    void DoPrank(Cat c, PrankTarget t)
    {
        c.Data.N = Pressed; c.Data.Wait = Range(.4, 1);
        _lastPrank = t.Id;
        _prankRest = Time + Seldom(900, 75) * (t.Kind == PrankKind.Close ? 2 : 1);
        c.Needs.Fun = Math.Min(100, c.Needs.Fun + 20);
        _events.Enqueue(new CatEvent(CatEventKind.Prank, c, 1, t.Name, t));
        if (t.Kind == PrankKind.Close) Say(c, Lang.IsThai ? Pick("บ๊ายบาย~", "ปิดแล้ว~", "อุ๊ปส์!") : Pick("Bye-bye~", "Oops!", "All gone~"));
        else if (Rng.NextDouble() < .65) Say(c, Lang.IsThai ? Pick("ฮิฮิ~", "อุ๊ปส์!", "กดแล้ว~") : Pick("Hehe~", "Oops!", "Boop!"));
        c.After = Pick(CatState.Run, CatState.Sit, CatState.Groom);
    }

    internal void StopMischief()
    {
        if (_ptr is not null) ReleasePointer(byUser: false);
        foreach (var c in _cats)
        {
            if (c.IsAirborne || !(c.State == CatState.Pointer || (c.State == CatState.Press && c.Data.N < Pressed))) continue;
            SetState(c, CatState.Sit);
            Say(c, Lang.T("Aww~", "อดเลย~"));
        }
        foreach (var c in _cats) if (c.IsAirborne && c.State == CatState.Press) c.Data.Target = null;
        _ptrRest = Math.Max(_ptrRest, Time + 120); _prankRest = Math.Max(_prankRest, Time + 180);
    }

    // ------------------------------------------------------------------ the ball that is always out

    Toy? _keptBall;
    double _ballT, _ballLost;
    int _ballLook;

    /// <summary>
    /// One big ball is always out: it drops in, and drops in again if it gets lost. It takes up no place among <see cref="MaxToys"/>, and
    /// <see cref="ClearToys"/> leaves it (turn this off to put it away).
    /// </summary>
    public bool KeepBall { get; set; }

    /// <summary>What new balls look like (0..<see cref="Sprites.BallLooks"/> - 1); also changes the ball that is always out.</summary>
    public int BallLook
    {
        get => _ballLook;
        set { _ballLook = M.Clamp(value, 0, Sprites.BallLooks - 1) is var v ? (int)v : 0; if (_keptBall is { } b) b.Look = _ballLook; }
    }

    void UpdateBall(double dt)
    {
        if (!KeepBall)
        {
            if (_keptBall is not null) { RemoveToy(_keptBall); _keptBall = null; }
            return;
        }
        if (_stored is { Stays.Ball: false }) return;
        if (_keptBall is { } b && _toys.Contains(b))
        {
            // Left behind on another page: after a while it drops in again where the user is.
            _ballT = 1;
            _ballLost = Toward(b.X, 20) == 0 || b.IsHeld ? 0 : _ballLost + dt;
            if (_ballLost > 9) { _ballLost = 0; b.X = Range(Seen(.3), Seen(.7)); b.Y = Top + 30; b.Vx = Range(-90, 90); b.Vy = 0; b.On = null; }
            return;
        }
        if ((_ballT -= dt) > 0) return;
        _keptBall = new Toy(ToyKind.Ball, _nextToy++) { R = 11, Look = _ballLook, Kept = true, X = Range(Seen(.3), Seen(.7)), Y = Top + 30, Vx = Range(-90, 90) };
        _toys.Insert(0, _keptBall);
        InviteToPlay(.5);
    }
}
