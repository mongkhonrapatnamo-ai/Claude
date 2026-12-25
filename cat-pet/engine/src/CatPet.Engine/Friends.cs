namespace CatPet.Engine;

/// <summary>What two cats are doing with each other.</summary>
internal sealed class Game
{
    public enum Act
    {
        /// <summary>One creeps up on the other, crouches and wiggles, runs after it, and they tap at each other.</summary>
        Stalk, Wiggle, Chase, Spar,
        /// <summary>One walks over to the other, they sniff noses, rub heads, one washes the other, or they lie down side by side.</summary>
        Visit, Noses, Rub, Wash, Nap,
    }

    /// <summary>The one who is after the other, or who has come to visit it; and that other.</summary>
    public required Cat One, Two;
    public Act Now;
    /// <summary>Seconds in this act, and how long it lasts; world time at which it all began.</summary>
    public double T, Wait, Since;
    /// <summary>How often one still catches the other, and seconds until the one in front is out of breath.</summary>
    public int Rounds;
    public double Breath;

    public bool IsChase => Now <= Act.Spar;
    /// <summary>A speed both run by, whatever their build: this many body units a second for the quicker one of the two.</summary>
    public double Run(Cat c, double units) => Math.Max(One.K * One.Pace, Two.K * Two.Pace) * units / c.Pace;
    public Cat Other(Cat c) => c == One ? Two : One;
    public void Go(Act act, double wait = 0) { Now = act; T = 0; Wait = wait; }
}

/// <summary>Cats with one another (<see cref="Sociable"/>).</summary>
public sealed partial class CatWorld
{
    bool _sociable = true, _inGame;
    Game? _game;
    double _gameAt = -1;

    /// <summary>
    /// Cats do things together now and then: they stalk and chase each other in turns, tap at each other in play, visit, rub heads, wash one
    /// another and lie down side by side; others sit and watch. Off: each keeps to itself. With <see cref="ReducedMotion"/> they do not chase.
    /// </summary>
    public bool Sociable
    {
        get => _sociable;
        set { if (_sociable == value) return; _sociable = value; if (!value) EndGame(); }
    }

    /// <summary>
    /// Two cats chase each other now, also when they were asleep. One that is held, stroked, eating or up on a wall is left alone. False =
    /// there are no two that can.
    /// </summary>
    public bool PlayTogether()
    {
        if (_game is { IsChase: true }) return true;
        var can = _cats.Where(c => !c.IsAirborne && c.Wall is null && !c.Outside && Toward(c.X) == 0 && c.State is not (CatState.Held or CatState.Fall or CatState.Pet or CatState.Eat)).ToList();
        (Cat One, Cat Two)? pair = null;
        double best = double.MaxValue;
        foreach (var a in can)
            foreach (var b in can)
            {
                if (a == b || !Reaches(a, SurfOf(b))) continue;
                // Who is awake and playful begins, with the one nearest to it.
                double w = Math.Abs(a.X - b.X) + (a.State == CatState.Sleep ? 600 : 0) + (b.State == CatState.Sleep ? 300 : 0) + (b.InBox is null ? 0 : 200) - a.Profile.Play * 200 + Range(0, 120);
                if (w < best) (best, pair) = (w, (a, b));
            }
        if (pair is not { } p) return false;
        StartChase(p.One, p.Two);
        return true;
    }

    /// <summary>From one cat's middle to the other's when they stand nose to nose.</summary>
    static double Noses(Cat a, Cat b)
    {
        static double Half(Cat c) => Math.Min(c.Side * .93, c.Half * 1.35);
        return Half(a) + Half(b);
    }

    /// <summary>Awake and with nothing better to do, where the user sees it.</summary>
    bool IsFree(Cat c) => !c.IsAirborne && c.Wall is null && c.InBox is null && !c.Outside && Toward(c.X) == 0 && c.Needs.Energy > 25
        && c.State is CatState.Idle or CatState.Walk or CatState.Run or CatState.Sit or CatState.Loaf or CatState.Groom or CatState.Yawn or CatState.Meow
            or CatState.Knead or CatState.Follow or CatState.Hunt or CatState.Watch or CatState.Stretch;

    void UpdateFriends(double dt)
    {
        if (_game is { } g)
        {
            g.T += dt; g.Breath -= dt;
            if (!_cats.Contains(g.One) || !_cats.Contains(g.Two)) EndGame();
            else if (g.IsChase && Time - g.Since > 34 && !g.One.IsAirborne && !g.Two.IsAirborne) Finish(g);
            return;
        }
        if (!_sociable || _cats.Count < 2) { _gameAt = -1; return; }
        if (_gameAt < 0) _gameAt = Time + Range(7, 16);
        if (Ambush(dt) || Time < _gameAt) return;
        // While there is something else to run after, or nobody is free: later.
        if ((Laser.On && Time - _curT < 9) || Wand.On || _ptr is not null || _toyDrag is not null || !Meet()) _gameAt = Time + Range(2, 6);
    }

    /// <summary>Two cats find each other: the livelier they are the more likely for a chase, and near ones rather than far ones.</summary>
    bool Meet()
    {
        var list = new List<(Cat One, Cat Two, bool Chase, double W)>();
        foreach (var a in _cats)
            foreach (var b in _cats)
            {
                if (a == b || !IsFree(a) || b.IsAirborne || b.Wall is not null || b.InBox is not null || b.Outside || Toward(b.X) != 0 || !Reaches(a, SurfOf(b))) continue;
                double near = 1 / (1 + Math.Abs(a.X - b.X) / (a.K * 260));
                if (!ReducedMotion && IsFree(b) && a.Profile.Play > .15 && b.Profile.Play > .1 && a.Needs.Energy > 30)
                    list.Add((a, b, true, near * DayWish(CatState.Tag, 1.6 * (.2 + a.Profile.Play) * (.4 + b.Profile.Play), a)));
                if (AtHome(b) && Seat(a, b, 1) is not null)
                    list.Add((a, b, false, near * DayWish(CatState.Friend, .9 * (.2 + a.Profile.Cuddle) * (.5 + b.Profile.Cuddle), a)));
            }
        double r = Rng.NextDouble() * list.Sum(q => q.W);
        foreach (var (a, b, chase, w) in list)
        {
            if (w <= 0 || (r -= w) > 0) continue;
            if (chase) StartChase(a, b); else StartVisit(a, b);
            return true;
        }
        return false;
    }

    /// <summary>A cat in a box or a present leaps out at another one that comes past.</summary>
    bool Ambush(double dt)
    {
        if (ReducedMotion || Time < _gameAt - 25) return false;
        foreach (var c in _cats)
        {
            if (c.InBox is not { Kind: DecorKind.Box or DecorKind.Gift } || c.State == CatState.Sleep || c.Profile.Play < .25 || c.Needs.Energy < 30 || c.T < 1) continue;
            foreach (var o in _cats)
            {
                double dx = c.X - o.X;
                if (o == c || !IsFree(o) || o.State is not (CatState.Walk or CatState.Run) || o.PlatformId is not null || Math.Abs(dx) > c.K * 52 || Math.Abs(dx) < c.K * 20 || Math.Sign(dx) != o.Facing) continue;
                if (Rng.NextDouble() > dt * 2.5 * c.Profile.Play) continue;
                StartChase(c, o);
                _game?.Go(Game.Act.Wiggle, .1);
                return true;
            }
        }
        return false;
    }

    /// <summary>Puts a cat into a state of the game without leaving that.</summary>
    void InGame(Cat c, CatState s)
    {
        c.After = null;
        _inGame = true;
        SetState(c, s);
        _inGame = false;
    }

    /// <summary>The game is over (<paramref name="left"/> has gone off to something else already): each goes on with something of its own.</summary>
    void EndGame(Cat? left = null)
    {
        if (_game is not { } g) return;
        _game = null;
        _gameAt = Time + Range(28, 65) * (!_dayRhythm ? 1 : _part switch { DayPart.Evening => .6, DayPart.Morning => .8, DayPart.Midday => 1.4, DayPart.LateNight => 5, _ => 1.2 });
        foreach (var c in new[] { g.One, g.Two })
        {
            c.With = null; c.Hop = null;
            if (c == left || !_cats.Contains(c) || c.IsAirborne || c.State is not (CatState.Tag or CatState.Spar or CatState.Friend)) continue;
            SetState(c, Pick(CatState.Sit, CatState.Idle, CatState.Groom));
        }
    }

    // ------------------------------------------------------------------ chasing

    void StartChase(Cat one, Cat two)
    {
        EndGame();
        var g = _game = new Game { One = one, Two = two, Since = Time, Rounds = Rng.Next(2, 5) };
        one.With = g;
        g.Go(Game.Act.Stalk);
        InGame(one, CatState.Tag);
        one.Data.Side = Rng.NextDouble() < .3 ? 1 : 0;          // sometimes it does not creep, but goes straight for it
    }

    /// <summary>The other one sees it coming: a hop into the air, and off.</summary>
    void Startle(Game g, Cat o, Cat by)
    {
        o.With = g;
        InGame(o, CatState.Tag);
        g.Go(Game.Act.Chase); g.Breath = Range(2, 4.5);
        o.Needs.Energy = Math.Max(o.Needs.Energy, 35);
        if (o.IsAirborne) return;                               // out of its box already
        var s = SurfOf(o);
        int dir = by.X >= o.X ? 1 : -1;
        JumpTo(o, M.Clamp(o.X - dir * o.K * 5, s.X0 + 8, Math.Max(s.X0 + 8, s.X1 - 8)), o.Y, Range(.3, .36));
        o.Facing = dir;
        if (Rng.NextDouble() < .35) Say(o, Lang.IsThai ? Pick("อุ๊ย!", "เหวอ!", "แง้ว!") : Pick("Eek!", "Mrrp!", "Whoa!"));
    }

    /// <summary>In a chase or a play fight, per frame on a surface. True = this cat has had enough of it, or the game is gone.</summary>
    bool UpdGame(Cat c, double dt)
    {
        if (c.With is not { } g || g != _game) return true;
        var d = c.Data; var o = g.Other(c);
        d.Bat = Math.Max(0, d.Bat - dt); d.Cool = Math.Max(0, d.Cool - dt);
        c.Needs.Fun = Math.Min(100, c.Needs.Fun + dt * 2.5);
        return g.Now switch
        {
            Game.Act.Stalk => Stalk(g, c, o, dt),
            Game.Act.Wiggle => Wiggle(g, c, o, dt),
            Game.Act.Chase => c == g.One ? RunAfter(g, c, o, dt) : RunAway(g, c, o, dt),
            Game.Act.Spar => Tap(g, c, o, dt),
            _ => true,
        };
    }

    /// <summary>Whether a cat that is being stalked is still there to be pounced on.</summary>
    static bool IsPrey(Cat o) => o.Wall is null && o.State is not (CatState.Held or CatState.Fall or CatState.Pet or CatState.Eat or CatState.Come or CatState.Climb);

    /// <summary>Closer in stages, low and slow, and stock-still in between.</summary>
    bool Stalk(Game g, Cat c, Cat o, double dt)
    {
        var d = c.Data; var s = SurfOf(c);
        if (!IsPrey(o) || c.T > 18) return true;
        double dx = o.X - c.X, far = Math.Abs(dx), near = Noses(c, o) * 1.7;
        if (o.IsAirborne) { c.Facing = dx >= 0 ? 1 : -1; return false; }
        var so = SurfOf(o);
        if (so.Id != s.Id) return Travel(c, so, o.X - Math.Sign(dx) * near, c.K * 22, dt) == Trip.NoWay;
        if (far <= near + 12) { g.Go(Game.Act.Wiggle, Range(.5, 1.1)); c.Facing = dx >= 0 ? 1 : -1; return false; }
        if (d.Wait > 0) { d.Wait -= dt; c.Facing = dx >= 0 ? 1 : -1; return false; }
        double speed = d.Side == 1 ? 40 : far > near * 2.4 ? 22 : 8.5;
        Go(c, o.X - Math.Sign(dx) * near, c.K * speed, dt);
        if (d.Side == 0 && far < near * 2.2 && Rng.NextDouble() < dt * .8) d.Wait = Range(.35, .9);
        return false;
    }

    bool Wiggle(Game g, Cat c, Cat o, double dt)
    {
        var s = SurfOf(c);
        if (!IsPrey(o)) return true;
        double dx = o.X - c.X, far = Math.Abs(dx), nose = Noses(c, o);
        c.Facing = dx >= 0 ? 1 : -1;
        if (o.IsAirborne) return false;
        if (SurfOf(o).Id != s.Id || far > nose * 3.6) { g.Go(Game.Act.Stalk); return false; }
        if (g.T < g.Wait) return false;
        if (far > nose * 2.1) { Startle(g, o, c); return false; }       // it was about to get away: after it on foot
        double tx = M.Clamp(o.X - c.Facing * nose * .75, s.X0 + 8, Math.Max(s.X0 + 8, s.X1 - 8));
        JumpTo(c, tx, s.At(tx), Math.Max(.36, Math.Abs(tx - c.X) / (c.K * LeapSpeed)));
        c.Facing = dx >= 0 ? 1 : -1;
        Startle(g, o, c);
        c.Data.Wait = Range(.1, .3);
        return false;
    }

    /// <summary>The stretch of a surface where cats play: what the user sees of it.</summary>
    (double Lo, double Hi) Stretch(Cat c, Span s)
    {
        double mg = Margin(c, s), lo = s.X0 + mg, hi = s.X1 - mg;
        if (_view is { } v && s.IsGround) (lo, hi) = (Math.Max(lo, v.X0 + c.Side), Math.Min(hi, v.X1 - c.Side));
        return lo <= hi ? (lo, hi) : ((s.X0 + s.X1) / 2, (s.X0 + s.X1) / 2);
    }

    /// <summary>The one in front: away from the other, over it when the way is blocked, up onto things and down again. Well ahead it turns round and waits.</summary>
    bool RunAway(Game g, Cat c, Cat h, double dt)
    {
        var d = c.Data; var s = SurfOf(c);
        bool same = !h.IsAirborne && SurfOf(h).Id == s.Id;
        double far = Math.Abs(h.X - c.X), nose = Noses(c, h);
        if (d.Wait > 0)
        {
            d.Wait -= dt;
            c.Facing = h.X >= c.X ? 1 : -1; d.LookUp = h.Y < c.Y - c.K * 30;
            // Off again in time, as long as it has the breath: when the other one is close, or gathers itself to leap over to it.
            bool comes = same ? far <= nose * 1.8 : g.Breath > 0 && h.Hop is { Ready: true } over && over.To == s.Id;
            if (d.Wait > 0 && !comes) return false;
            d.Wait = 0; d.At = false;
        }
        d.LookUp = false;
        if (!d.At) Escape(c, h, s);
        if (same && d.Target == s.Id && far < nose * 1.35 && far > nose * .3 && (d.Tx > c.X) == (h.X > c.X))
        {
            // Right over it.
            int dir = h.X > c.X ? 1 : -1;
            double tx = M.Clamp(h.X + dir * nose * .9, s.X0 + 8, Math.Max(s.X0 + 8, s.X1 - 8));
            if ((tx - h.X) * dir > nose * .4) { JumpTo(c, tx, s.At(tx), Math.Max(.58, Math.Abs(tx - c.X) / (c.K * 125))); Dust(c); return false; }
        }
        if (FindSpan(d.Target) is not { } to) { d.At = false; return false; }
        if (Rng.NextDouble() < dt * 6) Dust(c);
        if (Travel(c, to, d.Tx, g.Run(c, g.Breath > 0 ? 52 : 37), dt) == Trip.Going) return false;
        d.At = false;
        if (!same || far > nose * 2.4) d.Wait = Range(.4, 1.4);
        return false;
    }

    /// <summary>Where the one in front runs to next.</summary>
    void Escape(Cat c, Cat h, Span s)
    {
        var d = c.Data; double k = c.K;
        var (lo, hi) = Stretch(c, s);
        int away = c.X >= h.X ? 1 : -1;
        double room = away > 0 ? hi - c.X : c.X - lo, run = Range(k * 75, k * 200);
        d.At = true; d.Target = s.Id;
        if (Rng.NextDouble() < (s.IsGround ? .4 : .75))
        {
            // Up onto something near, over to the next thing, or down again.
            double up = LeapUp(c);
            var near = _all.Where(q => q != s && q.Width >= 56 && Toward((q.X0 + q.X1) / 2) == 0 && q.X0 - c.X < k * 110 && c.X - q.X1 < k * 110
                && Math.Abs(q.Y - s.Y) > 12 && CanLeap(c, s, q, up)).ToList();
            if (near.Count > 0)
            {
                var q = near[Rng.Next(near.Count)];
                var (a, b) = Stretch(c, q);
                d.Target = q.Id; d.Tx = M.Clamp(c.X + away * Range(k * 20, k * 70), a, b);
                return;
            }
        }
        d.Tx = room < k * 45 ? M.Clamp(c.X - away * (run + Math.Abs(h.X - c.X)), lo, hi) : c.X + away * Math.Min(room, run);
    }

    /// <summary>The one behind: after it wherever it goes, until it is close enough for a tap.</summary>
    bool RunAfter(Game g, Cat c, Cat r, double dt)
    {
        var d = c.Data; var s = SurfOf(c);
        double dx = r.X - c.X, far = Math.Abs(dx), k = c.K, nose = Noses(c, r);
        if (d.Wait > 0) { d.Wait -= dt; c.Facing = dx >= 0 ? 1 : -1; d.LookUp = false; return false; }
        if (r.IsAirborne) { d.Cr = 0; d.LookUp = false; if (c.Hop is null && far > nose) Go(c, r.X, g.Run(c, 46), dt); return false; }
        var sr = SurfOf(r);
        if (sr.Id != s.Id)
        {
            d.LookUp = false;
            if (Travel(c, sr, r.X - Math.Sign(dx) * nose * .8, g.Run(c, 48), dt) != Trip.NoWay) { d.Cr = 0; return false; }
            // Out of reach: it sits below and looks up for a while.
            c.Facing = dx >= 0 ? 1 : -1; d.LookUp = true;
            return (d.Cr += dt) > 3.5;
        }
        d.Cr = 0; d.LookUp = false; c.Hop = null;
        if (far < nose * 1.03) { Catch(g, c, r); return false; }
        if (g.Breath <= 0 && d.Cool <= 0 && far > nose * 1.2 && far < nose * 1.8 && Rng.NextDouble() < dt * 1.6)
        {
            // The last bit in one leap, to where the other one will be.
            d.Cool = 2.5;
            double air = .38, tx = r.X + (r.Moving > 0 ? r.Facing * r.Moving * air : 0) - Math.Sign(dx) * nose * .9;
            tx = M.Clamp(M.Clamp(tx, c.X - k * 48, c.X + k * 48), s.X0 + 8, Math.Max(s.X0 + 8, s.X1 - 8));
            JumpTo(c, tx, s.At(tx), Math.Max(air, Math.Abs(tx - c.X) / (k * 120)));
            return false;
        }
        if (Rng.NextDouble() < dt * 6) Dust(c);
        Go(c, r.X, g.Run(c, g.Breath > 0 ? 50 : 54), dt);
        return false;
    }

    /// <summary>Got it: a tap with the paw, often a little play fight, and then the other way round.</summary>
    void Catch(Game g, Cat c, Cat r)
    {
        g.Rounds--;
        bool fight = SurfOf(c).Width > Noses(c, r) * 1.6 && Rng.NextDouble() < .55;      // on something small there is no room for that
        g.Go(Game.Act.Spar, fight ? Range(1.8, 3.8) : .55);
        InGame(c, CatState.Spar); InGame(r, CatState.Spar);
        c.Facing = r.X >= c.X ? 1 : -1; r.Facing = -c.Facing;
        c.Data.Bat = .3; c.Data.Cool = Range(.5, .9);
        r.Data.Cool = fight ? Range(.35, .7) : 9;
        c.Needs.Fun = Math.Min(100, c.Needs.Fun + 10); r.Needs.Fun = Math.Min(100, r.Needs.Fun + 6);
        if (Rng.NextDouble() < .3) Meow(r, 1.2);
    }

    /// <summary>Face to face: taps, small hops back, and up on the hind legs now and then.</summary>
    bool Tap(Game g, Cat c, Cat o, double dt)
    {
        var d = c.Data; var s = SurfOf(c);
        if (o.IsAirborne || d.Bat > 0) return false;
        double dx = o.X - c.X, far = Math.Abs(dx), gap = Noses(c, o) * .95;
        bool apart = SurfOf(o).Id != s.Id || far > gap * 2.4;
        if (c == g.One && (apart || g.T >= g.Wait) && o.Data.Bat <= 0) { if (g.Rounds <= 0) Finish(g); else Swap(g); return false; }
        if (apart) return false;
        if (far > gap * 1.15) { Go(c, o.X - Math.Sign(dx) * gap, c.K * 16, dt); return false; }
        c.Facing = dx >= 0 ? 1 : -1;
        if (far < gap * .75 && Back(c, -c.Facing, gap - far)) return false;
        if (d.Cool > 0) return false;
        d.Bat = .3; d.Cool = Range(.5, 1.2); d.LookUp = Rng.NextDouble() < .4;
        if (Rng.NextDouble() < .35 && o.Data.Bat <= 0) Back(o, c.Facing, o.K * 8);
        return false;

        // A hop backwards, if there is room behind it.
        bool Back(Cat q, int dir, double by)
        {
            var sq = SurfOf(q); int face = q.Facing;
            double tx = M.Clamp(q.X + dir * Math.Max(by, q.K * 5), sq.X0 + 8, Math.Max(sq.X0 + 8, sq.X1 - 8));
            if ((tx - q.X) * dir < q.K * 4) return false;
            JumpTo(q, tx, sq.At(tx), .28);
            q.Facing = face;
            return true;
        }
    }

    /// <summary>Now the other one runs after it. The one that was caught needs a moment; the other is off at once.</summary>
    void Swap(Game g)
    {
        (g.One, g.Two) = (g.Two, g.One);
        g.Go(Game.Act.Chase); g.Breath = Range(2, 5);
        InGame(g.One, CatState.Tag); InGame(g.Two, CatState.Tag);
        g.One.Data.Wait = Range(.35, .85);
    }

    /// <summary>Enough: they stop where they are, and rest. Good friends finish nose to nose.</summary>
    void Finish(Game g)
    {
        var (a, b) = (g.One, g.Two);
        foreach (var c in new[] { a, b }) { c.Needs.Fun = Math.Min(100, c.Needs.Fun + 18); c.Needs.Love = Math.Min(100, c.Needs.Love + 6); }
        if (Rng.NextDouble() < .6) Say(a, Lang.IsThai ? Pick("ฮิฮิ~", "จับได้แล้ว!", "สนุกจัง!", "พอแล้ว~") : Pick("Hehe~", "Got you!", "Again!", "Phew~"));
        if (Rng.NextDouble() < .2 + .3 * (a.Profile.Cuddle + b.Profile.Cuddle) / 2 && SurfOf(a).Id == SurfOf(b).Id)
        {
            g.Go(Game.Act.Visit);
            InGame(a, CatState.Friend); InGame(b, CatState.Friend);
            return;
        }
        EndGame();
        // Not both the same, and not one on top of the other.
        SetState(a, Pick(CatState.Sit, CatState.Groom, CatState.Loaf));
        var also = a.State == CatState.Sit ? Pick(CatState.Loaf, CatState.Groom) : CatState.Sit;
        a.After = Pick<CatState?>(CatState.Groom, CatState.Loaf, null);
        if (!b.IsAirborne) Settle(b, also);
    }

    // ------------------------------------------------------------------ friends

    /// <summary>A cat that can be visited: at rest, also asleep.</summary>
    static bool AtHome(Cat o) => !o.IsAirborne && o.Wall is null && o.InBox is null
        && o.State is CatState.Idle or CatState.Sit or CatState.Loaf or CatState.Sleep or CatState.Groom or CatState.Knead or CatState.Yawn or CatState.Watch or CatState.Friend;

    /// <summary>The place next to a cat on its surface, so close as a share of their lengths, on the side from which the other comes if there is room.</summary>
    double? Seat(Cat c, Cat o, double close)
    {
        var s = SurfOf(o);
        var (lo, hi) = Stretch(c, s);
        double gap = Noses(c, o) * close;
        int side = c.X <= o.X ? -1 : 1;
        foreach (int q in new[] { side, -side })
            if (o.X + q * gap is var x && x >= lo && x <= hi) return x;
        return null;
    }

    internal void StartVisit(Cat one, Cat two)
    {
        EndGame();
        var g = _game = new Game { One = one, Two = two, Since = Time };
        one.With = g;
        g.Go(Game.Act.Visit);
        InGame(one, CatState.Friend);
    }

    /// <summary>With a friend, per frame on a surface.</summary>
    bool UpdFriend(Cat c, double dt)
    {
        if (c.With is not { } g || g != _game) return true;
        var o = g.Other(c);
        bool one = c == g.One;
        if (g.Now == Game.Act.Visit)
        {
            if (!one) { EyesOn(c, o.X, dt); return false; }
            if (!AtHome(o)) return c.T > 1.5 || !IsPrey(o);         // it has got up: that was that
            bool asleep = o.State == CatState.Sleep;
            if (Seat(c, o, asleep ? .72 : 1) is not { } seat || c.T > 22) return true;
            var trip = Travel(c, SurfOf(o), seat, c.K * (Math.Abs(seat - c.X) > c.K * 130 ? 24 : 12), dt);
            if (trip != Trip.There) return trip == Trip.NoWay;
            c.Facing = o.X >= c.X ? 1 : -1;
            if (asleep) { LieDown(g); return false; }
            o.With = g;
            InGame(o, CatState.Friend);
            g.Go(Game.Act.Noses, Range(1, 1.8));
            return false;
        }
        c.Facing = o.X >= c.X ? 1 : -1;
        c.Needs.Love = Math.Min(100, c.Needs.Love + dt * 3);
        if (Math.Abs(o.X - c.X) > Noses(c, o) * 1.4 || Math.Abs(o.Y - c.Y) > 30) return true;
        if (g.Now is Game.Act.Rub or Game.Act.Wash)
        {
            c.IsPurring = g.Now == Game.Act.Rub || !one;
            if (Rng.NextDouble() < dt * .7) Puff(c, ParticleKind.Heart);
        }
        if (g.Now == Game.Act.Nap && one)
        {
            if (Seat(c, o, .72) is not { } bed || c.T > 6 || Go(c, bed, c.K * 8, dt)) LieDown(g);
            return false;
        }
        if (!one || g.T < g.Wait) return false;
        if (g.Now != Game.Act.Noses)
        {
            // Now the other way round, or they stay together for a nap.
            double q = Rng.NextDouble();
            if (g.Now == Game.Act.Wash && g.Rounds == 0 && q < .4) { g.Rounds = 1; (g.One, g.Two) = (g.Two, g.One); g.Go(Game.Act.Wash, Range(2.5, 5)); return false; }
            if (q < .75 - (c.Needs.Energy + o.Needs.Energy) / 400) { g.Go(Game.Act.Nap); c.T = 0; return false; }
            EndGame();
            SetState(c, Pick(CatState.Loaf, CatState.Sit)); SetState(o, Pick(CatState.Loaf, CatState.Groom, CatState.Sit));
            return false;
        }
        double r = Rng.NextDouble(), play = ReducedMotion ? 0 : .3 * c.Profile.Play;
        if (r < play) { StartChase(o, c); _game!.Go(Game.Act.Wiggle, Range(.4, .8)); return false; }
        if (r < play + .12) return true;                             // a sniff, and it turns away
        g.Go(r < .62 ? Game.Act.Rub : Game.Act.Wash, Range(2.6, 5));
        Puff(c, ParticleKind.Heart);
        return false;
    }

    /// <summary>Close together, and off to sleep.</summary>
    void LieDown(Game g)
    {
        var (a, b) = (g.One, g.Two);
        EndGame();
        Puff(a, ParticleKind.Heart);
        if (a.IsAirborne || b.IsAirborne) return;
        if (Rng.NextDouble() < .5) a.Facing = -a.Facing;             // back to back, or face to face
        SetState(a, CatState.Sleep);
        if (b.State != CatState.Sleep) SetState(b, Rng.NextDouble() < .6 ? CatState.Sleep : CatState.Loaf);
    }

    // ------------------------------------------------------------------ watching

    /// <summary>A cat close by that is worth watching.</summary>
    Cat? Show(Cat c)
    {
        Cat? best = null;
        double at = c.K * 330;
        foreach (var o in _cats)
        {
            if (o == c || Toward(o.X) != 0) continue;
            if (o != _dotCat && o.State is not (CatState.Tag or CatState.Spar or CatState.Wand or CatState.Play or CatState.Run or CatState.Pointer or CatState.Tree or CatState.Snow)) continue;
            double far = Math.Abs(o.X - c.X) + Math.Abs(o.Y - c.Y) * .5;
            if (far < at) (best, at) = (o, far);
        }
        return best;
    }

    /// <summary>Its head goes after the others; a paw goes out when one comes right past.</summary>
    bool UpdWatch(Cat c, double dt)
    {
        var d = c.Data;
        d.Bat = Math.Max(0, d.Bat - dt); d.Cool = Math.Max(0, d.Cool - dt);
        if (Show(c) is not { } o) return (d.Wait += dt) > 1.2;
        d.Wait = 0;
        d.LookUp = c.Y - o.Y > c.K * 30;
        EyesOn(c, o.X, dt);
        if (d.Bat <= 0 && d.Cool <= 0 && o.Moving > o.K * 25 && Math.Abs(o.Y - c.Y) < 20 && (o.X - c.X) * c.Facing is var ahead && ahead > 0 && ahead < c.Half * 1.7) { d.Bat = .3; d.Cool = 2; }
        return false;
    }
}
