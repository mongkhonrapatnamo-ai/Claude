namespace CatPet.Engine;

/// <summary>
/// What the user does with the snow. A quick swipe throws it up as powder; pushing it along packs it into a ball that grows with the snow
/// it picks up. A ball can be rolled on, thrown (at a cat too), and put on another one. Three of them are a snowman.
/// </summary>
public sealed partial class CatWorld
{
    /// <summary>Most loose snowballs and most snowmen the user can have; one more, and the oldest falls to powder.</summary>
    public const int MaxSnowballs = 6, MaxSnowmen = 3;

    /// <summary>Whether the pointer can wipe the snow and roll balls from it.</summary>
    public bool SnowPlay { get; set; } = true;

    /// <summary>The share of the snow wiped up that ends in the ball's cross-section.</summary>
    const double Packed = .55;
    /// <summary>A ball appears at this radius, stays together when let go from the next one on, and grows no further than the last (at size 1).</summary>
    const double Seed = 6, Holds = 8, Biggest = 26;

    sealed class Wiping { public required SnowBank Bank; public double X, T, Area; }
    Wiping? _wipe;

    /// <summary>
    /// The snow a press at this point takes hold of, or null. For hosts whose windows let clicks through: catch the press only where this,
    /// <see cref="HitTest"/>, <see cref="HitTestToy"/> or <see cref="HitTestSnowman"/> finds something.
    /// </summary>
    public SnowBank? HitTestSnow(double x, double y, bool isTouch = false)
    {
        if (!SnowPlay || !Snow.On) return null;
        foreach (var b in Snow.Banks)
        {
            if (x < b.X || x > b.X + b.Width) continue;
            // A finger is wide, and may start on a bare patch.
            double h = isTouch && b.IsGround ? Math.Max(b.DepthAt(x), b.Deep * .7) + 12 : b.DepthAt(x) + 3;
            double line = b.LineAt(x);
            if (h > 5 && y > line - h && y < line + (isTouch && b.IsGround ? 44 : 3)) return b;
        }
        return null;
    }

    void StartWipe(SnowBank b, double x, double t) => _wipe = new Wiping { Bank = b, X = x, T = t };

    void Wipe(PointerAction action, double x, double y, double t)
    {
        var w = _wipe!;
        if (action != PointerAction.Move || !Snow.Banks.Contains(w.Bank)) { _wipe = null; return; }
        var b = w.Bank;
        double nx = M.Clamp(x, b.X, b.X + b.Width), dx = nx - w.X;
        if (Math.Abs(dx) < 1) return;
        double speed = Math.Abs(dx) / Math.Max(t - w.T, 1e-3), kept = M.Clamp((1500 - speed) / 700, 0, 1);
        double took = Snow.Take(b, Math.Min(w.X, nx) - 5 * _scale, Math.Max(w.X, nx) + 5 * _scale);
        w.Area += took * kept * Packed;
        w.X = nx; w.T = t;
        if (took > 0) Flurry(nx, b.LineAt(nx) - 6, (int)M.Clamp(1 + took * (1.2 - kept) / 45, 1, 7), Math.Sign(dx) * Math.Min(30 + speed * .1, 170), 60 + Math.Min(speed * .06, 90), .9);
        double r = Math.Sqrt(w.Area / Math.PI);
        if (r < Seed * _scale) return;
        // Enough for a ball: from here on the pointer holds that.
        var ball = new Toy(ToyKind.Snowball, _nextToy++) { R = r, X = nx, Y = b.LineAt(nx) - r, IsHeld = true, Look = (int)Snow.Style, Px = 3 * _scale };
        _toys.Add(ball);
        _wipe = null;
        _toyDrag = new ToyDragInfo { Toy = ball, Sx = x, Sy = y, T0 = Time };
        _toyDrag.History.Add((t, x, y));
        Felt(.25);
    }

    /// <summary>For the host: something to feel in the finger or to hear, 0 (a tick) to 1 (a snowman is done).</summary>
    void Felt(double strength) => _events.Enqueue(new CatEvent(CatEventKind.Snow, null, strength));

    // ------------------------------------------------------------------ snowballs

    /// <summary>The ball that rests on this one, if any.</summary>
    Toy? OnTopOf(Toy t) => _toys.Find(s => s.Sits == t);

    static (double X, double Y) PlaceOn(Toy under, double r) => (under.X, under.Y - (under.R + r) * .8);

    /// <summary>A ball on top is a good deal smaller than the one below it.</summary>
    static double FitOn(Toy under, double r) => M.Clamp(r, under.R * .66, under.R * .8);

    /// <summary>The ball under the pointer that a held one would come to rest on.</summary>
    Toy? StackUnder(Toy s, double x, double y) => _toys.Find(t =>
        t != s && t.Kind == ToyKind.Snowball && !t.IsHeld && (t.Sits is not null || t.On is { IsGround: true }) && t.R > Holds * _scale && OnTopOf(t) is null
        && Math.Abs(x - t.X) < t.R * .9 + 10 && y < t.Y && y > t.Y - t.R * 2 - s.R * 2 - 46);

    void Grow(Toy s, double area)
    {
        double r = Math.Min(Biggest * _scale, Math.Sqrt(s.R * s.R + area * Packed / Math.PI));
        s.R = Math.Max(s.R, r);
    }

    /// <summary>A ball that rolls by itself picks up snow as well.</summary>
    internal void Rolled(Toy s, double took) => Grow(s, took);

    void MoveSnowball(Toy s, double x, double y)
    {
        double ox = s.X, nx = M.Clamp(x, MinX + s.R, MaxX - s.R);
        s.Sits = null;
        // Over another ball it slips into its place there, so that one sees where it will go.
        if (StackUnder(s, x, y) is { } under)
        {
            (s.X, s.Y) = PlaceOn(under, FitOn(under, s.R));
            s.Onto = under;
            return;
        }
        s.Onto = null;
        // Low down it is pushed along the ground and picks up snow; higher up it is carried.
        if (Snow.Banks.FirstOrDefault(b => nx >= b.X && nx <= b.X + b.Width && y > b.LineAt(nx) - 2.2 * s.R - 12 && y < b.LineAt(nx) + (b.IsGround ? 1e4 : 12)) is { } snow)
        {
            double took = Snow.Take(snow, Math.Min(ox, nx) - s.R * .4, Math.Max(ox, nx) + s.R * .4);
            Grow(s, took);
            s.Angle += (nx - ox) / s.R;
            (s.X, s.Y) = (nx, snow.LineAt(nx) - s.R);
            if (took > 20) Flurry(nx + Math.Sign(nx - ox) * s.R, snow.LineAt(nx) - 5, 2, Math.Sign(nx - ox) * 50, 55, .7);
            return;
        }
        (s.X, s.Y) = (nx, M.Clamp(y, Top + s.R, GroundAt(nx).Y - s.R));
    }

    /// <summary>The user lets a ball go. True = it has found its place, false = it flies on like any toy.</summary>
    bool DropSnowball(Toy s)
    {
        s.Calm = 14;
        if (s.Onto is { } under && _toys.Contains(under) && OnTopOf(under) is null)
        {
            s.Onto = null;
            s.R = FitOn(under, s.R);
            s.Sits = under; under.Calm = 14;
            (s.X, s.Y) = PlaceOn(under, s.R);
            Flurry(s.X, s.Y + s.R * .7, 6, 0, 60, .8);
            if (under.Sits is { } lowest) BuildSnowman(lowest, under, s); else Felt(.5);
            return true;
        }
        s.Onto = null;
        if (s.R < Holds * _scale) { s.Gone = true; return true; }
        return false;
    }

    /// <summary>What a snowball does that other toys do not. True = it rests on another one.</summary>
    bool StepSnowball(Toy s, double dt)
    {
        s.Calm -= dt;
        if (!Snow.On) { s.R -= dt * 2.6 * _scale; if (s.R < 4 * _scale) s.Gone = true; }
        if (s.Sits is { } under)
        {
            if (_toys.Contains(under) && !under.Gone && !under.IsHeld && Math.Abs(under.Vx) < 40 && (under.On is not null || under.Sits is not null))
            {
                (s.X, s.Y) = PlaceOn(under, s.R);
                s.Vx = s.Vy = 0; s.On = null;
                return true;
            }
            s.Sits = null;
        }
        if (s.Vx * s.Vx + s.Vy * s.Vy < 330 * 330) return false;
        foreach (var c in _cats)
        {
            var b = c.BoxOrGuess;
            if (c.IsHidden || c.State == CatState.Held || c.SnowOn > .9 || s.X < b.X0 + 4 || s.X > b.X1 - 4 || s.Y + s.R * .7 < b.Y0 || s.Y > b.Y1) continue;
            // Splat! The cat has snow all over it, runs off and shakes it off.
            s.Gone = true;
            c.SnowOn = 1; c.SnowStay = .9;
            c.Bubble = null;
            Say(c, Lang.T("Brrr!", "หนาว!"));
            Meow(c, 1.3);
            if (!c.IsAirborne) { c.Facing = s.Vx >= 0 ? 1 : -1; SetState(c, CatState.Run); }
            break;
        }
        return false;
    }

    /// <summary>A flying ball meets the ground or the edge of the screen: a hard knock breaks it.</summary>
    double SnowballLands(Toy s, double speed)
    {
        if (speed > 900) { s.Gone = true; return 0; }
        return speed > 220 ? -speed * .12 : 0;
    }

    /// <summary>Falls to powder, which stays lying there.</summary>
    void Crumble(double x, double y, double r)
    {
        Flurry(x, y, (int)M.Clamp(r / _scale * .6, 4, 14), 0, 85, 1.05);
        if (Snow.On) Snow.Scatter(x, y + r, r);
        Felt(.4);
    }

    void UpdateSnowPlay(double dt)
    {
        var balls = _toys.Where(t => t.Kind == ToyKind.Snowball).ToList();
        if (balls.Count > 0)
        {
            var loose = balls.Where(t => !t.Gone && !t.IsHeld && t.Sits is null && OnTopOf(t) is null).ToList();
            for (int i = 0; i < loose.Count - MaxSnowballs; i++) loose[i].Gone = true;
            foreach (var t in balls.Where(t => t.Gone))
            {
                RemoveToy(t);
                Crumble(t.X, t.Y, t.R);
            }
        }
        var men = _decor.Where(d => d.IsRolled).ToList();
        for (int i = 0; i < men.Count; i++)
        {
            var d = men[i];
            d.PokeT -= dt; if (d.PokeT <= 0) d.Pokes = 0;
            if (i < men.Count - MaxSnowmen) d.Pokes = 3;
            if (!Snow.On)
            {
                // It melts away.
                for (int k = 0; k < 3; k++) d.Balls![k] *= Math.Pow(.9, dt);
                if (d.Balls![0] < d.Whole * .45) d.Pokes = 3;
            }
            if (d.Falls)
            {
                d.Vy += Gravity * dt; d.Y += d.Vy * dt;
                var g = GroundAt(d.X);
                if (d.Y >= g.Y)
                {
                    d.Falls = false; d.Aloft = false; d.Y = g.Y;
                    if (d.Vy > 620) d.Pokes = 3; else { d.Shake = 1; if (d.Vy > 150) Flurry(d.X, g.Y - 4, 6, 0, 70, .9); }
                }
            }
            if (d.Pokes < 3) continue;
            if (_manDrag?.Man == d) _manDrag = null;
            RemoveDecor(d);
            for (int k = 0; k < 3; k++) Crumble(d.X, d.Y - d.Height * (.2 + .3 * k), d.Balls![k] * d.Pixel);
        }
    }

    // ------------------------------------------------------------------ snowmen

    /// <summary>A snowman the user has built, under a point.</summary>
    public Decor? HitTestSnowman(double x, double y, double slack = 4) =>
        _decor.LastOrDefault(d => d.IsRolled && Math.Abs(x - d.X) < d.Balls![0] * d.Pixel + slack && y > d.Y - d.Height - slack && y < d.Y + slack);

    void BuildSnowman(Toy a, Toy b, Toy c)
    {
        double px = 3 * _scale;
        var man = new Decor("rolled-" + _nextDecor++, DecorKind.Snowman, this) { Order = _order++, X = a.X, Balls = [a.R / px, b.R / px, c.R / px], Whole = a.R / px, Tint = Rng.Next(3), Soft = Snow.Style == SnowStyle.Soft };
        foreach (var t in new[] { a, b, c }) RemoveToy(t);
        _decor.Add(man);
        LayoutDecor(man);
        RebuildAll();
        man.Shake = 1;
        Sparks(man.X, man.Y - man.Height * .6, 14, 130);
        Felt(1);
        // Someone has to look at it.
        if (_cats.Where(k => !k.IsAirborne && !k.IsHidden && k.State is not (CatState.Sleep or CatState.Held or CatState.Eat or CatState.Pet)).MinBy(k => Math.Abs(k.X - man.X)) is not { } cat) return;
        Say(cat, Lang.T("A snowman!", "ตุ๊กตาหิมะ!"));
        Puff(cat, ParticleKind.Heart);
        if (cat.PlatformId is null) GoToSpot(cat, man, null, CatState.Sit);
    }

    sealed class ManDrag { public required Decor Man; public double Dx, Dy, Sx, Sy, T0; public bool Moved; }
    ManDrag? _manDrag;

    bool GrabSnowman(double x, double y, bool isTouch)
    {
        if (HitTestSnowman(x, y, isTouch ? 10 : 3) is not { } d) return false;
        _manDrag = new ManDrag { Man = d, Dx = d.X - x, Dy = d.Y - y, Sx = x, Sy = y, T0 = Time };
        return true;
    }

    /// <summary>A tap makes a snowman wobble, three in a row make it fall apart. Dragged, it comes along; dropped from high up it breaks.</summary>
    void SnowmanPointer(PointerAction action, double x, double y)
    {
        var g = _manDrag!; var d = g.Man;
        if (!_decor.Contains(d)) { _manDrag = null; return; }
        if (action == PointerAction.Move)
        {
            g.Moved |= Math.Abs(x - g.Sx) + Math.Abs(y - g.Sy) > 8;
            if (!g.Moved) return;
            d.Aloft = true; d.Falls = false;
            double half = d.Width / 2;
            d.X = M.Clamp(x + g.Dx, MinX + half, MaxX - half);
            d.Y = M.Clamp(y + g.Dy, Top + d.Height, GroundAt(d.X).Y);
            return;
        }
        _manDrag = null;
        if (g.Moved) { d.Falls = true; d.Vy = 0; return; }
        if (action != PointerAction.Up || Time - g.T0 > .6) return;
        d.Shake = 1; d.Pokes++; d.PokeT = 2.5;
        Flurry(d.X, d.Y - d.Height * .8, 5, 0, 40, .8);
        Felt(.3);
    }
}
