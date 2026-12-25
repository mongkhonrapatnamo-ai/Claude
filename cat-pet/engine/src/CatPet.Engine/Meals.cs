namespace CatPet.Engine;

/// <summary>The bowl that stays out and fills by itself (<see cref="AutoFeed"/>), and what cats do at the cat grass.</summary>
public sealed partial class CatWorld
{
    bool _autoFeed;
    double _mealIn;
    /// <summary>The bowl <see cref="AutoFeed"/> put out (null when the user filled one with <see cref="Feed"/>).</summary>
    Bowl? _autoBowl;

    /// <summary>
    /// Keeps a bowl on the floor and fills it by itself: soon after it is turned on, then every 4 to 8 minutes. Cats that are
    /// awake and free come and eat; sleeping or playing cats are left alone. Off by default (hosts turn it on from a setting).
    /// </summary>
    public bool AutoFeed
    {
        get => _autoFeed;
        set
        {
            if (value == _autoFeed) return;
            _autoFeed = value;
            _mealIn = Range(12, 30);
            if (!value && Bowl is not null && Bowl == _autoBowl) Bowl = null;
            if (!value) _autoBowl = null;
        }
    }

    void UpdateMeals(double dt)
    {
        if (Bowl is { } b && _grounds.FirstOrDefault(g => g.Id == b.SpanId) is var under && (under is null || under.Y != b.Y || b.X < under.X0 || b.X > under.X1))
        {
            // The screens or the taskbar changed: put it back on a floor.
            var g = GroundAt(b.X);
            b.SpanId = g.Id; b.Y = g.Y; b.X = M.Clamp(b.X, Math.Min(g.X0 + 40, g.X1), Math.Max(g.X1 - 40, g.X0));
        }
        if (!_autoFeed || _cats.Count == 0 || _stored is { Stays.Bowl: false }) return;
        if (Bowl is null) PutBowl(PrimaryGround, 0);
        _mealIn -= dt;
        if (_mealIn > 0) return;

        var free = _cats.Where(CanCome).ToList();
        if (free.Count == 0) { _mealIn = Range(8, 15); return; }
        // Every free cat is on another monitor: serve it there. Furniture put on the bowl: move the bowl.
        var ground = _grounds.FirstOrDefault(g => g.Id == Bowl!.SpanId) ?? PrimaryGround;
        if (free.All(c => GroundAt(c.X).Id != ground.Id)) PutBowl(GroundAt(Pick(free.ToArray()).X), 0);
        else if (BowlGap(Bowl!.X, ground) < 0 || Toward(Bowl.X, -30) != 0) PutBowl(ground, 0);

        int first = Rng.Next(free.Count);
        for (int i = 0; i < free.Count; i++)
            if (i == first || Rng.NextDouble() < .7) free[i].Needs.Food = Math.Min(free[i].Needs.Food, Range(35, 60));
        Serve(Bowl!.X);
        _autoBowl = Bowl;
        _mealIn = Range(240, 480) * MealGap;
    }

    static bool CanCome(Cat c) => !c.IsAirborne && c.State is not (CatState.Sleep or CatState.Held or CatState.Fall or CatState.Pet
        or CatState.Laser or CatState.Wand or CatState.Play or CatState.Eat or CatState.Tag or CatState.Spar);

    void PutBowl(Span g, double food)
    {
        var (x0, x1) = g == PrimaryGround ? FloorInView : (g.X0, g.X1);
        double want = x0 + (x1 - x0) * .16, best = want, bestGap = double.MinValue;
        for (int i = 0; i <= 80; i++)
        {
            double x = want + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * (x1 - x0) * .02;
            if (x < x0 + 40 || x > x1 - 40) continue;
            double gap = BowlGap(x, g);
            if (gap > bestGap) { bestGap = gap; best = x; }
            if (gap > 90) break;   // room for a cat between the bowl and the furniture
        }
        Bowl = _autoBowl = new Bowl { X = best, Y = g.Y, Food = food, SpanId = g.Id };
    }

    /// <summary>Free space between the bowl's rim and the nearest furniture on that floor (below 0 = they overlap).</summary>
    double BowlGap(double x, Span g) =>
        _decor.Where(d => GroundAt(d.X) == g).Select(d => Math.Abs(d.X - x) - d.Width / 2 - 26).DefaultIfEmpty(1e9).Min();

    // ------------------------------------------------------------------ cat grass

    const int Nibbling = 0, Batting = 1, Rubbing = 2;

    /// <summary>How much a cat wants to go to the grass: always a little, a lot when it has not been there for a while.</summary>
    double GrassWish(Cat c) => .5 + (c.Needs.Food < 50 ? .25 : 0) + (Time - c.GrassT > 100 ? .9 : 0);

    /// <summary>At the grass: nibbles, swats the blades, rubs its face on them, and sometimes dashes off afterwards.</summary>
    bool UpdNibble(Cat c, double dt)
    {
        var n = c.Needs; var d = c.Data;
        c.GrassT = Time;
        n.Fun = Math.Min(100, n.Fun + dt * 2.5);
        n.Food = Math.Min(100, n.Food + dt * .8);
        d.Bat = Math.Max(0, d.Bat - dt); d.Cool = Math.Max(0, d.Cool - dt); d.Wait -= dt;
        if (d.Wait <= 0 && d.Bat <= 0)
        {
            // Nibble first, then swat, then anything but the same thing twice in a row.
            d.N = d.Max switch { 0 => Nibbling, 1 => Batting, _ => (d.N + 1 + Rng.Next(2)) % 3 };
            d.Max++;
            d.Wait = d.N switch { Nibbling => Range(2.6, 4.2), Batting => Range(1.2, 2.4), _ => Range(1.6, 2.6) };
            if (d.N == Rubbing) Puff(c, ParticleKind.Heart);
        }
        if (d.N == Batting && d.Bat <= 0 && d.Cool <= 0)
        {
            d.Bat = .3; d.Cool = Range(.5, .8);
            if (NearGrass(c) is { } g) g.Shake = 1;
        }
        else if (d.N != Batting && NearGrass(c) is { } g2) g2.Shake = Math.Max(g2.Shake, .3);   // a tug at the blades
        if (c.T >= c.Dur && Rng.NextDouble() < .35 && n.Energy > 40 && !ReducedMotion) c.After = CatState.Run;
        return false;
    }

    Decor? NearGrass(Cat c) => _decor.Where(d => d.Kind == DecorKind.CatGrass && Math.Abs(d.X - c.X) < d.Width / 2 + c.Half * 1.6)
        .MinBy(d => Math.Abs(d.X - c.X));

    void UpdateGrass(double dt)
    {
        foreach (var d in _decor) if (d.Shake > 0) d.Shake = Math.Max(0, d.Shake - dt * 1.4);
    }
}
