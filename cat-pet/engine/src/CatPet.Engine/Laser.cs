namespace CatPet.Engine;

/// <summary>
/// Cats and the laser dot. Each notices it in its own time. One stalks it, wiggles, pounces and feels for it with a paw, while the others sit
/// and follow it with their eyes; then it is another one's turn. After a while they have had enough of it, sooner when it lies still.
/// </summary>
public sealed partial class CatWorld
{
    /// <summary>Whose turn it is, and the world time from which the next one may start.</summary>
    Cat? _dotCat;
    double _dotNext;

    /// <summary>One by one the cats see the dot: a playful one sooner than one that rests, and a dot that moves sooner than one that does not.</summary>
    void NoticeDot(double dt)
    {
        double lies = Time - _curT;
        if (lies > 20) return;                                  // it has not moved for so long: nothing to see
        bool moves = lies < .6;
        foreach (var c in _cats)
        {
            if (Time < c.DotRest || c.IsAirborne || c.Wall is not null || c.Needs.Energy < 12) continue;
            if (c.State is CatState.Laser or CatState.Held or CatState.Fall or CatState.Pet or CatState.Eat or CatState.Come) continue;
            if (c.State == CatState.Sleep && c.Needs.Energy < 50) continue;
            bool comfy = c.State is CatState.Sleep or CatState.Loaf || c.InBox is not null;
            if (Rng.NextDouble() < dt * (comfy ? .35 : 2.2) * (.3 + c.Profile.Play) * (moves ? 1 : .35)) SetState(c, CatState.Laser);
        }
    }

    /// <summary>After the dot, per frame on a surface. True when it has lost interest.</summary>
    bool UpdLaser(Cat c, double dt)
    {
        var d = c.Data; var n = c.Needs;
        if (!Laser.On) return true;
        d.Bat = Math.Max(0, d.Bat - dt);
        if (_dotCat is { } h && (h.State != CatState.Laser || !_cats.Contains(h))) _dotCat = null;
        bool mine = _dotCat == c;
        d.Keen -= dt * (!Laser.Visible ? 4 : Time - _curT > 1.5 ? 1.8 : 1);
        if ((d.Keen <= 0 && d.Bat <= 0) || n.Energy < 8)
        {
            if (mine) PassDot(c);
            c.DotRest = Time + Range(7, 18);
            c.After = Pick(CatState.Sit, CatState.Groom, CatState.Loaf, CatState.Idle);
            return true;
        }
        if (!Laser.Visible) { d.Sits = true; d.LookUp = false; return false; }
        n.Fun = Math.Min(100, n.Fun + dt * (mine ? 4 : 1));
        if (mine) { n.Energy = Math.Max(0, n.Energy - dt * .5); HuntDot(c, dt); return false; }
        if (_dotCat is null && Time >= _dotNext && d.Wait <= 0)
        {
            _dotCat = c;
            d.Max = Rng.Next(2, 5); d.Hunt = Range(8, 13); d.Cr = 0; d.Tx = Range(.3, .9); d.Target = null; d.At = d.No = false;
            return false;
        }
        WatchDot(c, dt);
        return false;
    }

    /// <summary>Its turn is over. Another one takes it, or it goes on itself after a rest.</summary>
    void PassDot(Cat c)
    {
        _dotCat = null;
        bool others = _cats.Any(o => o != c && o.State == CatState.Laser);
        _dotNext = Time + (others ? Range(.2, .9) : Range(.8, 2.4));
        c.Data.Wait = others ? Range(3, 6.5) : 0;
        c.Data.Lag = Range(.2, .8); c.Data.Cr = 0; c.Data.No = false; c.Data.Turn = 0;
        c.Hop = null;
    }

    /// <summary>Another cat is after the dot: this one sits, turns its head after it, and comes a little nearer when it gets too far away.</summary>
    void WatchDot(Cat c, double dt)
    {
        var d = c.Data;
        d.Wait -= dt;
        double dx = Laser.X - c.X, near = c.K * (58 + (c.Id * 17 + d.Side * 11) % 40);
        d.Sits = true;
        if (d.No)
        {
            if (Go(c, d.Tx, c.K * 19, dt) || Math.Abs(dx) < near * .8) { d.No = false; d.Lag = Range(.7, 2.4); d.Side++; }
            return;
        }
        d.LookUp = SurfOf(c).Y - Laser.Y > c.K * 30;
        EyesOn(c, Laser.X, dt);
        if (Math.Abs(dx) < near * 2.4) { d.Lag = Math.Max(d.Lag, .5); return; }
        if ((d.Lag -= dt) <= 0) { d.No = true; d.Tx = Aside(c, Laser.X - Math.Sign(dx) * near); }
    }

    /// <summary>A cat that sits turns to something that goes past it, a moment later than that does.</summary>
    void EyesOn(Cat c, double x, double dt)
    {
        var d = c.Data;
        int to = x >= c.X ? 1 : -1;
        if (to == c.Facing || Math.Abs(x - c.X) < c.K * 6) { d.Turn = 0; return; }
        if (d.Turn <= 0) d.Turn = Range(.15, .55);
        else if ((d.Turn -= dt) <= 0) { c.Facing = to; d.Turn = 0; }
    }

    /// <summary>
    /// The highest surface under a point that a cat can get to, and whether a leap from there takes it up to the point. Null = it can get to
    /// none that is below it.
    /// </summary>
    (Span S, bool Near)? Below(Cat c, double x, double y)
    {
        Span? best = null;
        foreach (var q in _all)
            if (x >= q.X0 - 6 && x <= q.X1 + 6 && q.Y >= y - 50 && (best is null || q.Y < best.Y) && Reaches(c, q)) best = q;
        return best is null ? null : (best, best.Y - y <= LeapHeight(c) + c.Hang * .8);
    }

    /// <summary>It is this cat's turn.</summary>
    void HuntDot(Cat c, double dt)
    {
        var d = c.Data; var s = SurfOf(c);
        double x = Laser.X, y = Laser.Y, dx = x - c.X, far = Math.Abs(dx), k = c.K;
        bool still = Time - _curT > .4;
        d.Sits = false; d.Hunt -= dt;
        if (d.Bat > 0) return;
        if (d.At)
        {
            // It has come down on it, or beside it: a paw feels for it.
            d.LookUp = false;
            if ((d.Lag -= dt) > 0) return;
            if (d.N-- > 0 && far < c.Half * 2 && Math.Abs(s.Y - y) < c.Hang * .8) { c.Facing = dx >= 0 ? 1 : -1; d.Bat = .3; d.Lag = Range(.35, .7); return; }
            d.At = false; d.Cr = 0;
            if (d.Max <= 0) { PassDot(c); return; }
        }
        if (d.Hunt <= 0 && c.Hop is null) { PassDot(c); return; }
        if (d.Target is null || Time > d.Look)
        {
            d.Look = Time + .2;
            var under = Below(c, x, y);
            d.Target = under?.S.Id ?? s.Id; d.Far = under is not { Near: true };
        }
        if (d.Target != s.Id)
        {
            d.Cr = 0; d.LookUp = false;
            if (FindSpan(d.Target) is not { } stage || Travel(c, stage, x - Math.Sign(dx) * k * 26, k * 44, dt) == Trip.NoWay) d.Target = null;
            return;
        }
        c.Hop = null;
        double h = s.Y - y, spring = k * 30;
        if (d.Far)
        {
            // Too high up: it stands below, stretches and hops.
            if (far > k * (d.LookUp ? 34 : 14) && !Go(c, x, k * (far > k * 60 ? 40 : 14), dt)) { d.LookUp = false; d.Cr = 0; return; }
            c.Facing = dx >= 0 ? 1 : -1; d.LookUp = true;
            d.Cr += dt;
            if (Rng.NextDouble() < dt * .07) Say(c, Lang.T("Ek ek", "แง้ก ๆ"));
            if (d.Cr < d.Tx + .7) return;
            Pounced();
            JumpTo(c, M.Clamp(c.X + c.Facing * k * 4, s.X0 + 8, Math.Max(s.X0 + 8, s.X1 - 8)), s.Y, Math.Sqrt(8 * LeapHeight(c) * Range(.3, .8) / Gravity));
            return;
        }
        d.LookUp = false;
        if (far > spring * (d.Cr > 0 ? 1.8 : 1.15))
        {
            // The nearer it is, and the quieter the dot, the more slowly it goes.
            d.Cr = 0;
            Go(c, x - Math.Sign(dx) * spring, k * (still && far < k * 78 ? 10 : 46), dt);
            return;
        }
        c.Facing = dx >= 0 ? 1 : -1;
        d.Cr += dt;
        if (d.Cr < d.Tx) return;
        Pounced();
        if (h > c.Hang * .9) { LeapAt(c, s, x, h); return; }
        double tx = M.Clamp(x - c.Facing * c.Half * .4, s.X0 + 8, Math.Max(s.X0 + 8, s.X1 - 8));
        JumpTo(c, tx, s.Y, Math.Max(.32, Math.Abs(tx - c.X) / (k * LeapSpeed)));

        void Pounced() { d.Cr = 0; d.Tx = Range(.3, 1); d.Max--; d.At = true; d.N = Rng.Next(4); d.Lag = Range(.12, .4); }
    }
}
