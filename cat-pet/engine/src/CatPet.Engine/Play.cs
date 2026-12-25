namespace CatPet.Engine;

/// <summary>Toys (yarn, ball, toy mouse) the cats bat and the user throws, and the feather wand on the cursor.</summary>
public sealed partial class CatWorld
{
    /// <summary>Most toys on the desktop at once.</summary>
    public const int MaxToys = 6;

    readonly List<Toy> _toys = [];
    int _nextToy = 1;

    /// <summary>Every toy, oldest first.</summary>
    public IReadOnlyList<Toy> Toys => _toys;

    /// <summary>The ball of yarn, if one is out (<see cref="ToggleYarn"/>).</summary>
    public Yarn? Yarn => _toys.OfType<Yarn>().FirstOrDefault();

    /// <summary>The feather wand (<see cref="ToggleWand"/>). Draw <see cref="Sprites.Wand"/> when it is on and visible.</summary>
    public WandToy Wand { get; } = new();

    /// <summary>
    /// Drops a toy from the top of the screen at x (null = somewhere on the main screen). Playful cats come to play.
    /// Returns null when <see cref="MaxToys"/> are out already.
    /// </summary>
    public Toy? AddToy(ToyKind kind, double? x = null)
    {
        // Glass balls off the Christmas tree and the ball that is always out do not take up a place.
        if (_toys.Count(Counts) >= MaxToys || !Enum.IsDefined(kind) || kind == ToyKind.Snowball) return null;
        Toy t = kind == ToyKind.Yarn ? new Yarn(_nextToy++) : new Toy(kind, _nextToy++);
        t.R = kind switch { ToyKind.Ball => 8, ToyKind.Mouse => 7, ToyKind.Bauble => 7.5, _ => 9 };
        t.Look = kind switch { ToyKind.Bauble => Rng.Next(FestiveShapes.BaubleColors.Length), ToyKind.Ball => BallLook, _ => 0 };
        t.X = x is double v && double.IsFinite(v) ? M.Clamp(v, MinX + t.R, MaxX - t.R) : Range(Seen(.3), Seen(.7));
        t.Y = Top + 30;
        t.Vx = Range(-90, 90);
        t.Facing = t.Vx >= 0 ? 1 : -1;
        _toys.Add(t);
        InviteToPlay(1);
        return t;
    }

    static bool Counts(Toy t) => t.Home is null && !t.Kept && t.Kind != ToyKind.Snowball;

    public bool RemoveToy(Toy t)
    {
        if (_toyDrag?.Toy == t) _toyDrag = null;
        return _toys.Remove(t);
    }

    /// <summary>Puts every toy away (the wand and laser are separate).</summary>
    public void ClearToys()
    {
        _toyDrag = null;
        _toys.RemoveAll(t => !t.Kept);
    }

    /// <summary>Adds the ball of yarn, or takes it away if it is out.</summary>
    public void ToggleYarn()
    {
        if (Yarn is { } y) { RemoveToy(y); return; }
        if (_toys.Count(Counts) >= MaxToys) RemoveToy(_toys.First(Counts));
        AddToy(ToyKind.Yarn);
    }

    /// <summary>Turns the feather wand on or off. It hangs from the cursor; the laser goes off while it is on.</summary>
    public void ToggleWand()
    {
        Wand.On = !Wand.On;
        if (!Wand.On) { Wand.Visible = false; return; }
        if (Laser.On) ToggleLaser();
        double ax = _curIn ? _curX : Seen(.5), ay = _curIn ? _curY : PrimaryGround.Y - 300;
        Wand.AnchorX = ax; Wand.AnchorY = ay;
        Wand.X = ax; Wand.Y = ay + Wand.Length; Wand.Vx = Wand.Vy = 0;
        Wand.Visible = _curIn;
    }

    /// <summary>The toy under a world point (topmost first), with some slack for fingers.</summary>
    public Toy? HitTestToy(double x, double y, double slack = 6)
    {
        for (int i = _toys.Count - 1; i >= 0; i--)
        {
            var t = _toys[i];
            double dx = x - t.X, dy = y - t.Y, r = t.R + slack;
            if (dx * dx + dy * dy <= r * r) return t;
        }
        return null;
    }

    void InviteToPlay(double chance)
    {
        foreach (var c in _cats)
        {
            if (c.Profile.Play <= .3 || c.IsAirborne || c.Wall is not null) continue;
            if (c.State is CatState.Sleep or CatState.Held or CatState.Play or CatState.Wand or CatState.Laser or CatState.Eat or CatState.Pet or CatState.Tag or CatState.Spar) continue;
            if (Rng.NextDouble() >= chance) continue;
            SetState(c, CatState.Play);
            if (_cats.Count > 1) c.Data.Lag = Range(.05, 1.4);
        }
    }

    /// <summary>The toy a cat should go for: the nearest one nobody holds, else a held one to stare at.</summary>
    Toy? ToyFor(Cat c)
    {
        Toy? best = null;
        double bd = double.MaxValue;
        foreach (var t in _toys)
        {
            // Not what the user is building.
            if (t.Kind == ToyKind.Snowball && (t.Calm > 0 || t.Sits is not null || OnTopOf(t) is not null)) continue;
            if (!Close(t.X)) continue;
            double d = Math.Abs(t.X - c.X) + Math.Abs(t.Y - c.Y) * .5 + (t.IsHeld ? 5000 : 0);
            if (d < bd) { bd = d; best = t; }
        }
        return best;
    }

    // ------------------------------------------------------------------ toy physics

    void StepToy(Toy t, double dt)
    {
        if (t.IsHeld || t.Gone) return;
        bool snow = t.Kind == ToyKind.Snowball;
        if (snow && StepSnowball(t, dt)) return;
        bool mouse = t.Kind == ToyKind.Mouse;
        if (mouse)
        {
            // A wind-up mouse: now and then it scurries off by itself, more so when a cat has just batted it.
            if (t.Scurry > 0)
            {
                t.Scurry -= dt;
                if (t.On is not null && t.Vy == 0)
                {
                    if (Rng.NextDouble() < dt * .5) t.Facing = -t.Facing;
                    t.Vx = t.Facing * (190 + 50 * Math.Sin(Time * 9 + t.Id));
                }
            }
            else if (t.On is not null && Math.Abs(t.Vx) < 5)
            {
                t.Rest += dt;
                if (t.Rest > 7 && Rng.NextDouble() < dt * (ReducedMotion ? .03 : .12))
                {
                    t.Rest = 0; t.Scurry = Range(1, 2.2); t.Facing = Rng.NextDouble() < .5 ? -1 : 1;
                }
            }
        }
        double py = t.Y;
        // Along the true curve, however long a step is.
        t.X += t.Vx * dt; t.Y += (t.Vy + .5 * Gravity * dt) * dt; t.Vy += Gravity * dt;
        if (mouse) { if (Math.Abs(t.Vx) > 5) t.Facing = t.Vx > 0 ? 1 : -1; }
        else t.Angle += t.Vx * dt / t.R;
        Span? on = null;
        if (t.Vy >= 0)
        {
            Span? best = null;
            foreach (var s in _all)
                if (py + t.R <= s.At(t.X - t.Vx * dt) + 2 && t.Y + t.R >= s.At(t.X) && t.X > s.X0 - 2 && t.X < s.X1 + 2 && (best is null || s.Y < best.Y)) best = s;
            if (best is not null)
            {
                // How fast it really was when it touched: with few pictures a second it would otherwise never come to rest.
                // Each bounce takes some of its way along with it.
                if (t.Vy > 0 && t.On is null) t.Vx *= .9;
                double top = best.At(t.X) - t.R, hit = Math.Sqrt(Math.Max(0, t.Vy * t.Vy - 2 * Gravity * Math.Max(0, t.Y - top)));
                t.Y = top;
                t.Vy = t.Kind switch
                {
                    ToyKind.Ball => hit > 50 ? -hit * (t == _ptr ? .5 : .72) : 0,
                    ToyKind.Bauble => hit > 80 ? -hit * .45 : 0,
                    ToyKind.Mouse => hit > 190 ? -hit * .15 : 0,
                    ToyKind.Snowball => SnowballLands(t, hit),
                    _ => hit > 110 ? -hit * .35 : 0,
                };
                on = best;
            }
        }
        t.On = on;
        if (on is not null && t.Vy == 0 && !(mouse && t.Scurry > 0))
            t.Vx *= Math.Pow(t.Kind switch { ToyKind.Ball => t == _ptr ? .12 : .35, ToyKind.Mouse => .04, _ => .2 }, dt);
        double wall = t.Kind == ToyKind.Ball ? .8 : snow ? .3 : .6;
        if (snow && (t.X < MinX + t.R || t.X > MaxX - t.R) && Math.Abs(t.Vx) > 600) t.Gone = true;
        if (t.X < MinX + t.R) { t.X = MinX + t.R; t.Vx = Math.Abs(t.Vx) * wall; t.Facing = 1; }
        if (t.X > MaxX - t.R) { t.X = MaxX - t.R; t.Vx = -Math.Abs(t.Vx) * wall; t.Facing = -1; }
        var g = GroundAt(t.X);
        if (t.Y > g.Y - t.R) { t.Y = g.Y - t.R; t.Vy = 0; t.On = g; }
        if (t.Y < Top - 200) { t.Y = Top - 200; t.Vy = Math.Max(0, t.Vy); }
    }

    /// <summary>A cat bats the toy: how far it flies depends on the toy.</summary>
    void Kick(Cat c, Toy t)
    {
        switch (t.Kind)
        {
            case ToyKind.Ball:
                t.Vx = c.Facing * Range(180, 360); t.Vy = -Range(260, 520);
                break;
            case ToyKind.Snowball:
                // A big one only rolls on a little, and grows; a small one may fall apart.
                bool heavy = t.R > 14 * _scale;
                t.Vx = c.Facing * (heavy ? Range(60, 130) : Range(130, 260)); t.Vy = heavy ? 0 : -Range(70, 190);
                if (!heavy && Rng.NextDouble() < .18) { t.Gone = true; c.SnowOn = Math.Max(c.SnowOn, .5); }
                break;
            case ToyKind.Mouse:
                t.Vx = c.Facing * Range(160, 300); t.Vy = -Range(60, 160); t.Facing = c.Facing;
                if (Rng.NextDouble() < .5) { t.Scurry = Range(1, 2.4); t.Rest = 0; }
                break;
            default:
                t.Vx = c.Facing * Range(140, 300); t.Vy = -Range(120, 300);
                break;
        }
    }

    // ------------------------------------------------------------------ dragging and throwing toys

    sealed class ToyDragInfo
    {
        public required Toy Toy;
        public double Sx, Sy, T0;
        public readonly List<(double T, double X, double Y)> History = [];
    }
    ToyDragInfo? _toyDrag;

    bool ToyPointer(PointerAction action, double x, double y, double t)
    {
        var d = _toyDrag;
        if (d is null) return false;
        var toy = d.Toy;
        if (action == PointerAction.Move)
        {
            d.History.Add((t, x, y));
            while (d.History.Count > 2 && t - d.History[0].T > .1) d.History.RemoveAt(0);
            if (toy.Kind == ToyKind.Snowball) { MoveSnowball(toy, x, y); return true; }
            toy.X = M.Clamp(x, MinX + toy.R, MaxX - toy.R);
            toy.Y = M.Clamp(y, Top + toy.R, GroundAt(toy.X).Y - toy.R);
            return true;
        }
        _toyDrag = null;
        toy.IsHeld = false; toy.Vx = toy.Vy = 0;
        if (toy.Kind == ToyKind.Snowball && DropSnowball(toy)) return true;
        if (action != PointerAction.Up || !_toys.Contains(toy)) return true;
        var (vx, vy) = Velocity(d.History);
        bool flick = Math.Abs(x - d.Sx) + Math.Abs(y - d.Sy) < 6;
        if (flick) { if (toy.Kind != ToyKind.Snowball) { toy.Vx = Range(-80, 80); toy.Vy = -260; } }
        // A snowball that is only let go stays there, to build with.
        else if (toy.Kind != ToyKind.Snowball || vx * vx + vy * vy > 380 * 380) { toy.Vx = M.Clamp(vx * .7, -1100, 1100); toy.Vy = M.Clamp(vy * .7, -1300, 900); }
        if (toy.Kind == ToyKind.Mouse && Math.Abs(toy.Vx) > 5) toy.Facing = toy.Vx > 0 ? 1 : -1;
        InviteToPlay(.6);
        return true;
    }

    bool GrabToy(double x, double y, bool isTouch, double t)
    {
        var toy = HitTestToy(x, y, isTouch ? 14 : 6);
        if (toy is null) return false;
        _toyDrag = new ToyDragInfo { Toy = toy, Sx = x, Sy = y, T0 = Time };
        _toyDrag.History.Add((t, x, y));
        toy.IsHeld = true; toy.Vx = toy.Vy = 0; toy.Scurry = 0;
        return true;
    }

    // ------------------------------------------------------------------ the feather wand

    internal int WandHits;

    void StepWand(double dt)
    {
        var w = Wand;
        if (!w.On) return;
        if (_curIn) { w.AnchorX = _curX; w.AnchorY = _curY; }
        w.Visible = _curIn;
        double ox = w.X, oy = w.Y;
        w.Vy += Gravity * .45 * dt;
        double drag = Math.Pow(.35, dt);
        w.Vx *= drag; w.Vy *= drag;
        w.X += w.Vx * dt; w.Y += w.Vy * dt;
        // The string: never longer than its length; it goes slack when the feather is tossed up.
        double dx = w.X - w.AnchorX, dy = w.Y - w.AnchorY, len = Math.Sqrt(dx * dx + dy * dy);
        if (len > w.Length && len > 1e-6)
        {
            w.X = w.AnchorX + dx / len * w.Length;
            w.Y = w.AnchorY + dy / len * w.Length;
        }
        var g = GroundAt(w.X);
        if (w.Y > g.Y - 3) w.Y = g.Y - 3;
        w.X = M.Clamp(w.X, MinX + 2, MaxX - 2);
        w.Vx = M.Clamp((w.X - ox) / dt, -2500, 2500);
        w.Vy = M.Clamp((w.Y - oy) / dt, -2500, 2500);
        if (!w.Visible) return;

        // Paws and feather: a cat that touches it (in a leap or a swat) sends it flying.
        foreach (var c in _cats)
        {
            if (c.State != CatState.Wand || c.Data.Cool > 0) continue;
            if (!c.IsAirborne && c.Data.Bat <= 0) continue;
            double top = c.Y - c.Hang * (c.IsAirborne ? 1.25 : 1.0);
            double reach = c.Half * 1.1 + 6;
            if (w.Y < top - 6 || w.Y > c.Y + 4 || Math.Abs(w.X - (c.X + c.Facing * c.Half * .3)) > reach) continue;
            c.Data.Cool = .7;
            w.Vx = c.Facing * Range(250, 450) + c.Vx * .3;
            w.Vy = -Range(300, 550);
            WandHits++;
            c.Needs.Fun = Math.Min(100, c.Needs.Fun + 8);
            if (Rng.NextDouble() < .4) Puff(c, ParticleKind.Heart);
            if (Rng.NextDouble() < .2) Meow(c, 1.25);
        }
    }

    /// <summary>Highest a cat leaps for the feather from where it stands (world units, feet to feet).</summary>
    double LeapHeight(Cat c) => Math.Min(c.K * 80, 300);

    /// <summary>Wand state, per frame on the ground: chase, swat when it is low, crouch and leap when it is above.</summary>
    bool UpdWand(Cat c, double dt)
    {
        var d = c.Data; var n = c.Needs; var w = Wand;
        if (!w.On) return true;
        n.Fun = Math.Min(100, n.Fun + dt * 3);
        n.Energy = Math.Max(0, n.Energy - dt * .6);
        d.Cool = Math.Max(0, d.Cool - dt);
        d.Bat = Math.Max(0, d.Bat - dt);
        if (n.Energy < 15) { c.After = CatState.Loaf; return true; }
        if (!w.Visible) { d.LookUp = false; d.Cr = 0; return false; }
        var s = SurfOf(c);
        double dx = w.X - c.X, h = s.Y - w.Y;

        // The feather is over another surface: go there (up onto a shelf or window, or down from one).
        if ((c.Hop is { } hop && FindSpan(hop.Goal) is { } goal ? goal : SurfaceUnder(w.X, w.Y)) is { } under && under.Id != s.Id && d.Bat <= 0
            && (c.Hop is not null || Math.Abs(under.Y - s.Y) > 20) && Travel(c, under, w.X - Math.Sign(dx) * c.K * 8, c.K * 40, dt) != Trip.NoWay)
        {
            d.Cr = 0; d.LookUp = false;
            return false;
        }
        c.Hop = null;

        // Several cats spread out a little around the feather instead of piling up.
        double spot = w.X + ((c.Id % 4) - 1.5) * c.K * 9, sx = spot - c.X;
        if (Math.Abs(sx) > c.K * 26 || (Math.Abs(dx) > c.K * 40 && Math.Abs(sx) > c.K * 4))
        {
            d.Cr = 0;
            d.LookUp = h > LeapHeight(c) + c.Hang;
            Go(c, spot - Math.Sign(sx) * c.K * 8, c.K * (Math.Abs(sx) > 200 ? 46 : 22), dt);
            return false;
        }
        c.Facing = dx > 0 ? 1 : -1;
        if (h < c.Hang * .9)
        {
            // Low enough to swat.
            d.Cr = 0; d.LookUp = false;
            if (d.Bat <= 0 && d.Cool <= 0) d.Bat = .3;
            return false;
        }
        if (h - c.Hang * .8 > LeapHeight(c))
        {
            d.Cr = 0; d.LookUp = true;
            if (Rng.NextDouble() < dt * .3) Say(c, Lang.IsThai ? Pick("แง้ว!", "เอื้อมไม่ถึง~") : Pick("Mrrow!", "Can't reach~"));
            return false;
        }
        d.LookUp = false;
        if (d.Cr <= 0) d.Tx = Range(.3, .95);       // not all at the same moment
        d.Cr += dt;
        if (d.Cr > d.Tx)
        {
            d.Cr = 0;
            double rise = Math.Max(c.K * 10, h - c.Hang * .8);
            double T = Math.Max(.34, Math.Sqrt(8 * rise / Gravity));
            JumpTo(c, M.Clamp(w.X, s.X0 + 8, s.X1 - 8), s.Y, T);
        }
        return false;
    }

    /// <summary>The surface just under a point (within 80 units), if any.</summary>
    Span? SurfaceUnder(double x, double y)
    {
        Span? best = null;
        foreach (var q in _all)
        {
            if (x < q.X0 || x > q.X1 || q.Y < y || q.Y - y > 80) continue;
            if (best is null || q.Y < best.Y) best = q;
        }
        return best;
    }
}
