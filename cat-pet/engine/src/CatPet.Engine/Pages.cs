namespace CatPet.Engine;

/// <summary>What stays out while everything else is put away (<see cref="CatWorld.PackAway"/>).</summary>
/// <param name="Furniture">Whether a piece of furniture stays. Null = none does.</param>
/// <param name="Ball">The ball that is always out (<see cref="CatWorld.KeepBall"/>).</param>
/// <param name="Toys">The other toys.</param>
/// <param name="Bowl">The food bowl.</param>
/// <param name="Snow">The snow lying about, with the snowballs and snowmen made from it.</param>
/// <param name="Flakes">The falling snow.</param>
public sealed record Staying(Func<Decor, bool>? Furniture = null, bool Ball = false, bool Toys = false, bool Bowl = false, bool Snow = false, bool Flakes = false);

/// <summary>
/// A world wider than the screen, such as a phone's home screen with all its pages side by side: the user sees a part of it (<see cref="View"/>),
/// things stand on one page, and cats walk from page to page. And what happens when the user leaves it for something else.
/// </summary>
public sealed partial class CatWorld
{
    (double X0, double X1)? _view;

    /// <summary>
    /// The part of the world the user sees now. Null = all of it. Snow falls there, new toys and the bowl appear there, and cats that are
    /// left behind come after it when they feel like it.
    /// </summary>
    public (double X0, double X1)? View
    {
        get => _view;
        set
        {
            if (value is { } v && !(double.IsFinite(v.X0) && v.X1 - v.X0 >= 40 && double.IsFinite(v.X1))) return;
            if (value == _view) return;
            if (_view is { } old && value is { } now) Snow.Pan(now.X0 - old.X0);
            _view = value;
        }
    }

    /// <summary>The part of the main floor that is in view; all of it without a <see cref="View"/>.</summary>
    internal (double X0, double X1) FloorInView
    {
        get
        {
            var g = PrimaryGround;
            if (_view is not { } v) return (g.X0, g.X1);
            double a = Math.Max(g.X0, v.X0), b = Math.Min(g.X1, v.X1);
            return b - a >= 40 ? (a, b) : (g.X0, g.X1);
        }
    }

    /// <summary>A place on the floor in view, as a share of its width.</summary>
    double Seen(double at) { var (a, b) = FloorInView; return a + (b - a) * at; }

    /// <summary>Where the view is for something at x: 0 = it is in it, otherwise the way to go.</summary>
    int Toward(double x, double slack = 0) => _view is not { } v ? 0 : x < v.X0 - slack ? 1 : x > v.X1 + slack ? -1 : 0;

    /// <summary>Whether a cat would go to something at x for its own pleasure: not if it is pages away from where the user is.</summary>
    bool Close(double x) => _view is not { } v || Toward(x, (v.X1 - v.X0) * .3) == 0;

    // ------------------------------------------------------------------ cats left behind

    /// <summary>When a cat that the user has left behind has finished what it was doing, it often comes along. True = it does.</summary>
    bool ComesAlong(Cat c)
    {
        if (c.Outside) { SetState(c, CatState.Walk); return true; }
        if (_view is null || c.Lost < 3 || Rng.NextDouble() < .45) return false;
        SetState(c, CatState.Come);
        return true;
    }

    /// <summary>A place in view on the side a cat comes from.</summary>
    double WayIn(Cat c)
    {
        var (a, b) = FloorInView;
        double x = Range(.14, .55) * (b - a);
        return c.X < (a + b) / 2 ? a + x : b - x;
    }

    /// <summary>Where a cat runs to: the far side of what is in view, and now and then on past the edge.</summary>
    double RunTo(Cat c, Span s)
    {
        if (_view is not { } v || !s.IsGround) return c.X < (s.X0 + s.X1) / 2 ? s.X1 - 10 : s.X0 + 10;
        double on = Rng.NextDouble() < .3 ? (v.X1 - v.X0) * Range(.2, .5) : -10;
        return M.Clamp(c.X < (v.X0 + v.X1) / 2 ? v.X1 + on : v.X0 - on, s.X0 + 10, s.X1 - 10);
    }

    // ------------------------------------------------------------------ putting things away

    sealed class Stored
    {
        public Staying Stays = new();
        public readonly List<Decor> Furniture = [];
        public readonly List<Toy> Toys = [];
        public Bowl? Bowl;
        /// <summary>Cats on other pages, and the world time when each comes over.</summary>
        public readonly List<(Cat Cat, double At)> Cats = [];
    }
    Stored? _stored;

    /// <summary>True between <see cref="PackAway"/> and <see cref="Unpack"/>.</summary>
    public bool IsPacked => _stored is not null;

    /// <summary>
    /// Clears the floor, because the user is looking at something else now: furniture, toys, bowl and snow go away, except for what
    /// <paramref name="stays"/>. They keep their places, and <see cref="Unpack"/> puts everything back. Cats outside the <see cref="View"/>
    /// stay behind where they are, asleep in their beds for example; those awake come over after a while. Make the world as narrow as the
    /// view after this, and wide again before <see cref="Unpack"/>. Can be called again to change what stays.
    /// </summary>
    public void PackAway(Staying stays)
    {
        bool first = _stored is null;
        var st = _stored ??= new Stored();
        st.Stays = stays;
        if (first && _view is not null)
        {
            var behind = _cats.Where(c => c.State != CatState.Held && Toward(c.X, c.Side * .4) != 0).ToList();
            bool alone = behind.Count == _cats.Count;
            foreach (var c in behind.OrderBy(c => Math.Min(Math.Abs(c.X - _view.Value.X0), Math.Abs(c.X - _view.Value.X1))))
            {
                double wait = c.State == CatState.Sleep ? Range(70, 240) : alone ? Range(1.5, 4) : Range(5, 40);
                if (c.State != CatState.Sleep) alone = false;
                _cats.Remove(c);
                st.Cats.Add((c, Time + wait));
            }
            foreach (var c in _cats) c.Outside = Toward(c.X) != 0 && !c.IsAirborne;      // half out of the picture: it comes in the rest of the way
        }
        bool Stays(Decor d) => stays.Furniture?.Invoke(d) ?? false;
        foreach (var d in _decor.Where(d => !Stays(d)).ToList())
        {
            if (_manDrag?.Man == d) _manDrag = null;
            d.Falls = false; d.Aloft = false;
            // Whoever is on it and in view stands on the floor now; a cat that stays behind keeps its place in it.
            var inside = st.Cats.Select(q => q.Cat).FirstOrDefault(c => c.InBox == d);
            RemoveDecor(d);
            d.Occupant = inside;
            st.Furniture.Add(d);
        }
        foreach (var d in st.Furniture.Where(Stays).ToList()) { st.Furniture.Remove(d); BringBack(d); }

        bool ToyStays(Toy t) => t.Kept ? stays.Ball : t.Kind == ToyKind.Snowball ? stays.Snow : stays.Toys;
        foreach (var t in _toys.Where(t => !ToyStays(t)).ToList())
        {
            RemoveToy(t);
            t.IsHeld = false; t.Vx = t.Vy = 0;
            st.Toys.Add(t);
        }
        foreach (var t in st.Toys.Where(ToyStays).ToList()) { st.Toys.Remove(t); _toys.Add(t); }
        if (!stays.Bowl) { st.Bowl = Bowl ?? st.Bowl; Bowl = null; }
        else if (st.Bowl is not null) { Bowl ??= st.Bowl; st.Bowl = null; }
        _wipe = null;
        Snow.PutAway(!stays.Snow, !stays.Flakes);
    }

    /// <summary>Puts everything back where it was. What the user has got out meanwhile stays.</summary>
    public void Unpack()
    {
        if (_stored is not { } st) return;
        _stored = null;
        foreach (var d in st.Furniture) BringBack(d);
        _decor.Sort((a, b) => a.Order.CompareTo(b.Order));
        _toys.InsertRange(0, st.Toys);
        Bowl ??= st.Bowl;
        foreach (var (c, _) in st.Cats) _cats.Add(c);
        _cats.Sort((a, b) => a.Id.CompareTo(b.Id));
        foreach (var c in _cats) c.Outside = false;
        Snow.PutAway(false, false);
    }

    void BringBack(Decor d)
    {
        var inside = d.Occupant;
        _decor.Add(d);
        LayoutDecor(d);
        RebuildAll();
        d.Occupant = inside;
    }

    /// <summary>Everyone who is on another page now comes over at once (they were called, or there is food).</summary>
    void FetchAll() { if (_stored is { } st) foreach (var (c, _) in st.Cats.ToArray()) Fetch(c); }

    void Fetch(Cat c)
    {
        if (_stored is not { } st || st.Cats.RemoveAll(q => q.Cat == c) == 0) return;
        if (c.InBox is { } b && b.Occupant == c) b.Occupant = null;
        c.InBox = c.IntoBox = null; c.Wall = null; c.PlatformId = null; c.IsAirborne = false; c.Vx = c.Vy = 0; c.LandT = 0;
        int from = c.X < (MinX + MaxX) / 2 ? -1 : 1;
        c.X = from < 0 ? MinX - c.Side - 4 : MaxX + c.Side + 4;
        c.Y = GroundAt(c.X).Y;
        c.Outside = true;
        _cats.Add(c);
        _cats.Sort((x, y) => x.Id.CompareTo(y.Id));
        SetState(c, CatState.Walk);
    }

    void UpdatePages(double dt)
    {
        foreach (var c in _cats) c.Lost = Toward(c.X) == 0 ? 0 : c.Lost + dt;
        if (_stored is { } st)
            foreach (var (c, at) in st.Cats.ToArray())
                if (Time >= at) Fetch(c);
    }

    /// <summary>The screen has become wider or narrower (a phone that is turned): everything keeps its place as a share of the width.</summary>
    public void ScaleX(double factor)
    {
        if (!(factor > .05 && factor < 20) || factor == 1) return;
        foreach (var c in _stored is { } s0 ? _cats.Concat(s0.Cats.Select(q => q.Cat)) : _cats) { c.X *= factor; if (c.Wall is { } a) { a.X *= factor; a.FromX *= factor; } }
        foreach (var t in _stored is { } s1 ? _toys.Concat(s1.Toys) : _toys) t.X *= factor;
        foreach (var d in _stored is { } s2 ? _decor.Concat(s2.Furniture) : _decor) d.X *= factor;
        if (Bowl is { } b) b.X *= factor;
        if (_stored?.Bowl is { } sb) sb.X *= factor;
        if (_view is { } v) _view = (v.X0 * factor, v.X1 * factor);
        RelayoutDecor();
        RebuildAll();
    }
}
