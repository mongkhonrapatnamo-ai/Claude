using System.Diagnostics;

namespace CatPet.Engine;

/// <summary>
/// The cats' world: surfaces to walk on, the cursor, toys, effects and the clock. The host feeds it screens, surfaces,
/// cursor and pointer input, calls <see cref="Step"/> every frame and draws each cat with <see cref="Cat.Render"/>.
/// Not thread-safe: use it from one thread (the UI thread).
/// </summary>
public sealed partial class CatWorld
{
    public const double Gravity = 2000;
    /// <summary>Advisory limit, the same as the prototype.</summary>
    public const int MaxCats = 4;

    internal readonly Random Rng;
    readonly Func<DateTime> _clock;
    readonly List<Cat> _cats = [];
    readonly List<Particle> _parts = [];
    readonly Queue<CatEvent> _events = new();
    List<Span> _grounds = [];
    readonly Dictionary<string, Span> _plats = [];
    Span[] _all = [];
    List<ScreenArea> _screens = [];
    List<Surface> _groundSurfaces = [];
    int _nextId = 1;
    bool _purring, _night;
    double _scale = 1;

    /// <param name="seed">Seed for all randomness (same seed + same inputs = same run). Null = random.</param>
    /// <param name="clock">Local time source for day/night; defaults to <see cref="DateTime.Now"/>.</param>
    public CatWorld(int? seed = null, Func<DateTime>? clock = null)
    {
        Rng = seed is int s ? new Random(s) : new Random();
        _clock = clock ?? (() => DateTime.Now);
        Models.Changed += id => { foreach (var c in _cats) if (c.Profile.Model == id) c.Refresh(); };
        SetScreens([new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, 1032))]);
    }

    /// <summary>Sprite models the cats can use (a cat picks one with <see cref="CatProfile.Model"/>).</summary>
    public ModelLibrary Models { get; } = new();

    /// <summary>World clock in seconds (advances only in <see cref="Step"/>).</summary>
    public double Time { get; private set; }
    public IReadOnlyList<Cat> Cats => _cats;
    public IReadOnlyList<Particle> Particles => _parts;
    public Bowl? Bowl { get; private set; }
    public LaserDot Laser { get; } = new();
    /// <summary>True while any cat purrs (also reported by PurrStart/PurrStop events).</summary>
    public bool IsPurring => _purring;
    /// <summary>Night is 20:00–06:00 local time: cats get sleepy sooner.</summary>
    public bool IsNight => _night;
    /// <summary>Fewer zoomies and no particles except sleep Zs (Windows "show animations" off).</summary>
    public bool ReducedMotion { get; set; }
    /// <summary>Whether cats sometimes walk after the mouse cursor.</summary>
    public bool FollowCursor { get; set; } = true;
    /// <summary>
    /// The highest leap of any cat (world units). No cat leaps higher than about four times its own height whatever this says; what is
    /// higher up it reaches by climbing (<see cref="SetWalls"/>, <see cref="ClimbsUp"/>) or by way of something in between.
    /// </summary>
    public double MaxJumpUp { get; set; } = 600;

    /// <summary>Global size multiplier for every cat (user setting), 0.5..2.</summary>
    public double Scale
    {
        get => _scale;
        set
        {
            _scale = M.Clamp(value, .5, 2);
            RelayoutDecor();
            RebuildAll();
            foreach (var c in _cats) c.Refresh();
        }
    }

    /// <summary>How tall every cat stands at size 1 while <see cref="SameSize"/> is on (world units).</summary>
    internal const double StandTall = 100;
    /// <summary>The same for the first pixel cat, in its own pixels.</summary>
    internal const double StandPixels = 39;
    bool _sameSize;
    double _grid = 1;

    /// <summary>
    /// Cats of all models are the same size. Otherwise each is as big as its own pictures make it, and some are drawn a good deal taller
    /// than others, on a wall above all.
    /// </summary>
    public bool SameSize
    {
        get => _sameSize;
        set { if (_sameSize == value) return; _sameSize = value; foreach (var c in _cats) c.Refresh(); }
    }

    /// <summary>
    /// Screen pixels for each world unit, for <see cref="SameSize"/>: pixel cats get the size nearest to it in which each of their pixels is
    /// a whole number of screen pixels. A host passes the device scale it draws them with.
    /// </summary>
    public double DeviceGrid
    {
        get => _grid;
        set { if (_grid == value || !(value > 0) || !double.IsFinite(value)) return; _grid = value; if (_sameSize) foreach (var c in _cats) c.Refresh(); }
    }

    /// <summary>A frame rate that is enough for what is happening: low when every cat rests and nothing moves.</summary>
    public int SuggestedFps
    {
        get
        {
            if (_toys.Any(t => (t.Home is null && !t.Kept) || t.IsHeld || Math.Abs(t.Vx) + Math.Abs(t.Vy) > 3) || _ptr is not null || Wand.On || Laser.On || _parts.Count > 0) return 60;
            foreach (var c in _cats)
                if (c.IsAirborne || c.State is not (CatState.Sleep or CatState.Loaf or CatState.Sit or CatState.Watch) || c.Bubble is not null) return 60;
            return Snow.IsMoving ? 30 : 20;
        }
    }

    /// <summary>Returns and clears the events since the last call (sounds to play, bubbles shown).</summary>
    public IReadOnlyList<CatEvent> DrainEvents()
    {
        var list = _events.ToArray();
        _events.Clear();
        return list;
    }

    // ------------------------------------------------------------------ cats

    /// <summary>Adds a cat. With <paramref name="dropIn"/> it falls in from above the screen, as in the prototype.</summary>
    public Cat AddCat(CatProfile profile, double? x = null, bool dropIn = false)
    {
        var c = new Cat(this, profile, _nextId++);
        var g = PrimaryGround;
        c.X = x ?? Range(Seen(.25), Seen(.75));
        c.Y = g.Y;
        c.Facing = Rng.NextDouble() < .5 ? 1 : -1;
        c.Needs.Energy = Range(60, 90); c.Needs.Food = Range(55, 85); c.Needs.Fun = Range(40, 70); c.Needs.Love = Range(50, 80);
        c.Blink = Range(1, 4); c.EarT = Range(2, 6);
        // Cats that arrive together do not all set off at the same moment.
        c.State = CatState.Idle; c.Dur = 2 + (c.Id - 1) * .618 % 1 * 3;
        _cats.Add(c);
        if (dropIn)
        {
            c.Y = Top - 40; c.IsAirborne = true; c.AirT = 0; c.Vy = 0;
            SetState(c, CatState.Fall);
        }
        return c;
    }

    public bool RemoveCat(Cat c)
    {
        if (_drag?.Cat == c) _drag = null;
        if (c.InBox is { } bx && bx.Occupant == c) bx.Occupant = null;
        c.InBox = c.IntoBox = null;
        if (c.With is not null) EndGame(c);
        if (_dotCat == c) _dotCat = null;
        bool ok = _cats.Remove(c) || _stored?.Cats.RemoveAll(q => q.Cat == c) > 0;
        UpdatePurr();
        return ok;
    }

    /// <summary>Puts a cat on a surface (e.g. restoring a saved layout). Unknown ids put it on the ground.</summary>
    public void Place(Cat c, double x, string? surfaceId = null, CatState state = CatState.Sit)
    {
        c.IsAirborne = false; c.Vx = c.Vy = c.Speed = 0; c.Wall = null;
        if (c.InBox is { } bx && bx.Occupant == c) bx.Occupant = null;
        c.InBox = c.IntoBox = null;
        if (surfaceId is not null && Plat(surfaceId) is { } s)
        {
            c.PlatformId = s.Id; c.X = M.Clamp(x, s.X0, s.X1); c.Y = s.At(c.X);
        }
        else
        {
            c.PlatformId = null; var g = GroundAt(x); c.X = M.Clamp(x, g.X0, g.X1); c.Y = g.Y;
        }
        SetState(c, state);
    }

    /// <summary>Starts or continues a state by hand (for testing or host features).</summary>
    public void Force(Cat c, CatState state) => SetState(c, state);

    // ------------------------------------------------------------------ surfaces

    /// <summary>Tells the world about the monitors. Grounds come from the work areas unless Ground surfaces are given.</summary>
    public void SetScreens(IEnumerable<ScreenArea> screens)
    {
        _screens = [.. screens];
        if (_screens.Count == 0) _screens = [new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, 1032))];
        RebuildGrounds();
    }

    /// <summary>
    /// Replaces the surfaces (window tops, widgets, dock, island; optionally Ground surfaces to override the work areas).
    /// Call it whenever they change, or every few frames. Cats on a surface that moved without changing width move with it;
    /// cats on a surface that is gone fall.
    /// </summary>
    public void SetSurfaces(IEnumerable<Surface> surfaces)
    {
        var old = new Dictionary<string, (double X0, double W)>();
        foreach (var p in _plats.Values) old[p.Id] = (p.EdgeX0, p.Width);
        _plats.Clear();
        var grounds = new List<Surface>();
        foreach (var s in surfaces)
        {
            if (!double.IsFinite(s.X0) || !double.IsFinite(s.X1) || !double.IsFinite(s.Y)) continue;
            double x0 = Math.Min(s.X0, s.X1), x1 = Math.Max(s.X0, s.X1);
            if (s.Kind == SurfaceKind.Ground) { grounds.Add(s with { X0 = x0, X1 = x1 }); continue; }
            if (string.IsNullOrEmpty(s.Id)) continue;
            if (s.Edge is { Length: > 1 } edge && x1 - x0 >= 12)
            {
                var shaped = new Span { Id = s.Id, Kind = s.Kind, Monitor = s.Monitor };
                shaped.Shape(edge, x0, x1, s.Y);
                _plats[s.Id] = shaped;
                continue;
            }
            if (x1 - x0 < 40) continue;
            _plats[s.Id] = new Span { Id = s.Id, Kind = s.Kind, EdgeX0 = x0, EdgeX1 = x1, X0 = x0 + 6, X1 = x1 - 6, Y = s.Y, Monitor = s.Monitor };
        }
        bool groundsChanged = grounds.Count != _groundSurfaces.Count || grounds.Where((g, i) => g != _groundSurfaces[i]).Any();
        _groundSurfaces = grounds;
        if (groundsChanged) RebuildGrounds(); else RebuildAll();
        foreach (var c in _cats)
        {
            if (c.PlatformId is null || c.IsAirborne) continue;
            if (_plats.TryGetValue(c.PlatformId, out var p) && old.TryGetValue(c.PlatformId, out var o) && Math.Abs(p.Width - o.W) < 1)
                c.X += p.EdgeX0 - o.X0;
        }
        foreach (var t in _toys)
            if (t.On is { IsGround: false } on) t.On = Plat(on.Id);
        Snow.Carry();
    }

    void RebuildGrounds()
    {
        var raw = _groundSurfaces.Count > 0
            ? _groundSurfaces.Select(g => (g.X0, g.X1, g.Y, g.Monitor)).ToList()
            : _screens.Select(s => (s.WorkArea.X0, s.WorkArea.X1, s.WorkArea.Y1, s.Index)).ToList();
        raw.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        var merged = new List<Span>();
        foreach (var (x0, x1, y, mon) in raw)
        {
            if (x1 - x0 < 1) continue;
            var last = merged.Count > 0 ? merged[^1] : null;
            if (last is not null && Math.Abs(last.Y - y) < 1 && x0 <= last.EdgeX1 + 1)
            {
                last.EdgeX1 = last.X1 = Math.Max(last.EdgeX1, x1);
                continue;
            }
            merged.Add(new Span { Id = "ground:" + mon, Kind = SurfaceKind.Ground, EdgeX0 = x0, EdgeX1 = x1, X0 = x0, X1 = x1, Y = y, Monitor = mon });
        }
        if (merged.Count == 0) merged.Add(new Span { Id = "ground:0", Kind = SurfaceKind.Ground, EdgeX0 = 0, EdgeX1 = 1920, X0 = 0, X1 = 1920, Y = 1032 });
        _grounds = merged;
        MinX = merged.Min(g => g.EdgeX0); MaxX = merged.Max(g => g.EdgeX1);
        Top = _screens.Count > 0 ? _screens.Min(s => s.Bounds.Y0) : merged.Min(g => g.Y) - 1080;
        RelayoutDecor();
        RebuildAll();
    }

    void RebuildAll()
    {
        _all = [.. _grounds, .. _plats.Values.Where(p => !p.Bare), .. _decorSpans.Values];
        var now = new HashCode();
        foreach (var s in _all) { now.Add(s.Id); now.Add(s.EdgeX0); now.Add(s.EdgeX1); now.Add(s.Y); }
        _layout = now.ToHashCode();
    }

    /// <summary>Differs when any surface has moved, come or gone (<see cref="Ways"/>).</summary>
    int _layout;

    /// <summary>Cats stay wholly on the screen instead of standing half out of it at the sides: for a narrow screen, such as a phone's.</summary>
    public bool KeepInView { get; set; }

    internal double MinX, MaxX, Top;
    /// <summary>Everything snow can lie on.</summary>
    internal IEnumerable<Span> Surfs => _all.Concat(_plats.Values.Where(p => p.Bare));
    internal Span PrimaryGround => _grounds.FirstOrDefault(g => g.Monitor == 0) ?? _grounds[0];

    /// <summary>The ground under x, or the nearest one.</summary>
    internal Span GroundAt(double x)
    {
        Span best = _grounds[0];
        double bd = double.MaxValue;
        foreach (var g in _grounds)
        {
            double d = x < g.EdgeX0 ? g.EdgeX0 - x : x > g.EdgeX1 ? x - g.EdgeX1 : 0;
            if (d < bd) { bd = d; best = g; }
        }
        return best;
    }

    internal Span? FindSpan(string? id) =>
        id is null ? null : Plat(id) ?? _grounds.FirstOrDefault(g => g.Id == id);

    internal Span SurfOf(Cat c) =>
        c.PlatformId is not null && Plat(c.PlatformId) is { } p ? p : GroundAt(c.X);

    internal double ScreenHeightAt(double x)
    {
        foreach (var s in _screens) if (x >= s.Bounds.X0 && x <= s.Bounds.X1) return s.Bounds.Height;
        return _screens.Count > 0 ? _screens[0].Bounds.Height : 1080;
    }

    // ------------------------------------------------------------------ cursor and pointer

    /// <summary>
    /// What counts as petting with the mouse: how far it strokes the cat (world units), the smallest movement that counts (a
    /// trembling hand or a rounded position is less), how long it stays on the cat, and how long a pause may last.
    /// </summary>
    const double StrokeLength = 26, StrokeStep = 4, StrokeTime = .3, StrokePause = .9;

    double _curX = -9999, _curY = -9999, _curT = -9, _strokeX, _strokeY;
    bool _curIn;
    bool _curTouch;

    sealed class DragInfo
    {
        public required Cat Cat;
        public bool Holding;
        public double Sx, Sy, T0;
        public readonly List<(double T, double X, double Y)> History = [];
    }
    DragInfo? _drag;
    static readonly double TickToSec = 1.0 / Stopwatch.Frequency;

    /// <summary>The global mouse position (call every frame, or on mouse moves). <paramref name="present"/> = false hides it from the cats.</summary>
    public void SetCursor(double x, double y, bool present = true)
    {
        if (StillKicked(x, y, present)) { _curX = x; _curY = y; return; }
        bool moved = Math.Abs(x - _curX) > .5 || Math.Abs(y - _curY) > .5;
        if (moved && present) Stroke(x, y);
        _curX = x; _curY = y; _curIn = present;
        if (moved) { _curT = Time; _curTouch = false; }
        if (Laser.On && present && _drag is null) { Laser.Visible = true; Laser.X = x; Laser.Y = y; }
    }

    /// <summary>
    /// The mouse moved to (x, y). Moving over a cat strokes it. Only that counts as petting: a cat that walks under a mouse
    /// lying still is not being petted, and goes on with what it was doing.
    /// </summary>
    void Stroke(double x, double y)
    {
        double dx = x - _strokeX, dy = y - _strokeY, way = Math.Sqrt(dx * dx + dy * dy);
        if (way < StrokeStep) return;
        _strokeX = x; _strokeY = y;
        if (!_curIn || _drag is not null || HitTest(x, y) is not { } c) return;
        if (Time - c.StrokeT > StrokePause) c.Stroked = 0;
        c.Stroked += Math.Min(40, way);        // one jump across the screen is not a stroke
        c.StrokeT = Time;
    }

    /// <summary>The cat under a world point (topmost first), using last frame's boxes.</summary>
    public Cat? HitTest(double x, double y)
    {
        for (int i = _cats.Count - 1; i >= 0; i--)
            if (_cats[i].Box is RectD b && b.Contains(x, y, 4)) return _cats[i];
        return null;
    }

    /// <summary>
    /// Pointer input in world units. Press on a cat to tap it (short), pet it (hold .45 s) or pick it up (drag 8+ units);
    /// release while dragging throws it. Returns true when the event was used (it hit a cat, or a drag is going on).
    /// </summary>
    /// <param name="time">Event time in seconds on any steady clock; null = now.</param>
    public bool Pointer(PointerAction action, double x, double y, bool isTouch = false, double? time = null)
    {
        double t = time ?? Stopwatch.GetTimestamp() * TickToSec;
        if (_ptr is not null)
        {
            // Windows also reports the moves the cats make. A button going down takes the mouse back at once.
            if (action == PointerAction.Move && StillKicked(x, y, true)) { _curX = x; _curY = y; return false; }
            if (_ptr is not null) ReleasePointer(byUser: true);
        }
        bool moved = Math.Abs(x - _curX) > .5 || Math.Abs(y - _curY) > .5;
        if (moved && action == PointerAction.Move) Stroke(x, y);
        _curX = x; _curY = y; _curIn = true; _curTouch = isTouch;
        if (moved || action == PointerAction.Down) _curT = Time;
        switch (action)
        {
            case PointerAction.Down:
            {
                // A press while an earlier drag never got its release (lost capture): put down what was held.
                if (_drag is { } old)
                {
                    _drag = null;
                    if (old.Holding && old.Cat.State == CatState.Held)
                    {
                        old.Cat.Ignore = null; old.Cat.AirT = 0; old.Cat.IsAirborne = true; old.Cat.Vx = old.Cat.Vy = 0;
                        SetState(old.Cat, CatState.Fall);
                    }
                }
                if (_toyDrag is not null) ToyPointer(PointerAction.Cancel, x, y, t);
                if (_manDrag is not null) SnowmanPointer(PointerAction.Cancel, x, y);
                _wipe = null;
                var c = HitTest(x, y);
                if (c is not null)
                {
                    _drag = new DragInfo { Cat = c, Sx = x, Sy = y, T0 = Time };
                    _drag.History.Add((t, x, y));
                    c.TagTime = 2;
                    return true;
                }
                if (GrabToy(x, y, isTouch, t) || GrabSnowman(x, y, isTouch)) return true;
                if (HitTestSnow(x, y, isTouch) is { } snow) { StartWipe(snow, x, t); return true; }
                if (Laser.On) { Laser.Visible = true; Laser.X = x; Laser.Y = y; }
                return false;
            }
            case PointerAction.Move:
            {
                if (Laser.On && _drag is null) { Laser.Visible = true; Laser.X = x; Laser.Y = y; }
                if (_toyDrag is not null) return ToyPointer(action, x, y, t);
                if (_manDrag is not null) { SnowmanPointer(action, x, y); return true; }
                if (_wipe is not null) { Wipe(action, x, y, t); return true; }
                if (_drag is null) return false;
                _drag.History.Add((t, x, y));
                while (_drag.History.Count > 2 && t - _drag.History[0].T > .1) _drag.History.RemoveAt(0);
                var c = _drag.Cat;
                if (!_drag.Holding && Math.Sqrt((x - _drag.Sx) * (x - _drag.Sx) + (y - _drag.Sy) * (y - _drag.Sy)) > 8)
                {
                    _drag.Holding = true;
                    c.IsAirborne = false; c.PlatformId = null;
                    SetState(c, CatState.Held);
                }
                if (_drag.Holding)
                {
                    c.X = M.Clamp(x, MinX + 10, MaxX - 10);
                    c.Y = M.Clamp(y + c.Hang, Top, GroundAt(c.X).Y);
                }
                return true;
            }
            default:
            {
                if (Laser.On && isTouch) Laser.Visible = false;
                if (_toyDrag is not null) return ToyPointer(action, x, y, t);
                if (_manDrag is not null) { SnowmanPointer(action, x, y); return true; }
                if (_wipe is not null) { Wipe(action, x, y, t); return true; }
                var d = _drag;
                _drag = null;
                if (d is null) return false;
                var c = d.Cat;
                if (!d.Holding)
                {
                    if (action == PointerAction.Up && Time - d.T0 < .45) TapCat(c);
                }
                else
                {
                    var (vx, vy) = Velocity(d.History);
                    if (vx * vx + vy * vy < 320 * 320 && Cling(c)) return true;
                    c.Ignore = null; c.AirT = 0; c.IsAirborne = true;
                    c.Vx = M.Clamp(vx * .5, -420, 420);
                    c.Vy = M.Clamp(vy * .5, -600, 300);
                    SetState(c, CatState.Fall);
                }
                return true;
            }
        }
    }

    static (double Vx, double Vy) Velocity(List<(double T, double X, double Y)> h)
    {
        if (h.Count < 2) return (0, 0);
        var a = h[0]; var b = h[^1];
        double dt = b.T - a.T;
        return dt < 1e-3 ? (0, 0) : ((b.X - a.X) / dt, (b.Y - a.Y) / dt);
    }

    void PetCat(Cat c)
    {
        c.PetT = Time;
        if (c.Wall is not null) return;      // it stays where it is, and likes it (StepClimb)
        if (c.State is not (CatState.Pet or CatState.Sleep or CatState.Held) && !c.IsAirborne) SetState(c, CatState.Pet);
    }

    void TapCat(Cat c)
    {
        c.Needs.Love = Math.Min(100, c.Needs.Love + 5);
        if (c.Wall is { } wall)
        {
            Say(c, Lang.IsThai ? Pick("เมี้ยว?", "เกาะอยู่~", "แง้ว!") : Pick("Mew?", "Hanging on~", "Mrrow!"));
            Meow(c, 1.15);
            if (wall.Step == Ascent.Stage.Climb) Hold(wall, Range(1.2, 2));
        }
        else if (c.State == CatState.Sleep) { Say(c, Lang.T("Mmm...", "งือ...")); SetState(c, CatState.Stretch); }
        else if (!c.IsAirborne) SetState(c, CatState.Meow);
    }

    // ------------------------------------------------------------------ commands

    public void Command(CatCommand cmd)
    {
        switch (cmd)
        {
            case CatCommand.Feed: Feed(); break;
            case CatCommand.ToggleYarn: ToggleYarn(); break;
            case CatCommand.ToggleLaser: ToggleLaser(); break;
            case CatCommand.Call: Call(); break;
            case CatCommand.ToggleWand: ToggleWand(); break;
            case CatCommand.AddBall: AddToy(ToyKind.Ball); break;
            case CatCommand.AddMouse: AddToy(ToyKind.Mouse); break;
            case CatCommand.ClearToys: ClearToys(); break;
            case CatCommand.PlayTogether: PlayTogether(); break;
        }
    }

    /// <summary>Fills the bowl (placed at <paramref name="x"/> on the ground, or near the left of the main screen) and calls hungry cats.</summary>
    public void Feed(double? x = null)
    {
        FetchAll();
        Serve(x);
    }

    void Serve(double? x)
    {
        var g = x is double xx ? GroundAt(xx) : PrimaryGround;
        double bx = M.Clamp(x ?? Seen(.16), g.X0 + 40, g.X1 - 40);
        Bowl = new Bowl { X = bx, Y = g.Y, Food = 1, SpanId = g.Id };
        int before = 0;
        foreach (var c in _cats.Where(c => c.Needs.Food < 85 && c.State is not (CatState.Sleep or CatState.Held) && !c.IsAirborne).OrderBy(c => Math.Abs(c.X - bx) + c.Needs.Food).ToArray())
        {
            // The hungriest and nearest first. The others look up, and then come too.
            SetState(c, CatState.Eat);
            if (before++ > 0) c.Data.Wait = Range(.2, .7) + before * Range(.2, .5);
        }
    }

    /// <summary>Takes the bowl away.</summary>
    public void RemoveBowl() => Bowl = null;

    /// <summary>Turns the laser dot on or off (the feather wand goes off while it is on).</summary>
    public void ToggleLaser()
    {
        Laser.On = !Laser.On;
        if (Laser.On && Wand.On) ToggleWand();
        if (!Laser.On) Laser.Visible = false;
        else if (_curIn) { Laser.Visible = true; Laser.X = _curX; Laser.Y = _curY; }
    }

    /// <summary>Calls every cat to the cursor (sleeping cats stretch first).</summary>
    public void Call()
    {
        FetchAll();
        foreach (var c in _cats)
        {
            c.CalledT = Time;
            if (c.State == CatState.Held || c.IsAirborne) continue;
            if (c.State == CatState.Sleep) { c.After = CatState.Come; SetState(c, CatState.Stretch); }
            else SetState(c, CatState.Come);
            // Each has to hear it first.
            if (_cats.Count > 1 && c.State == CatState.Come) c.Data.Wait = Range(.05, 1.3);
        }
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Most effects alive at once.</summary>
    const int MaxParticles = 160;

    internal double Range(double a, double b) => a + Rng.NextDouble() * (b - a);
    internal T Pick<T>(params T[] a) => a[Rng.Next(a.Length)];
    internal bool CursorRecent(double s) => _curIn && Time - _curT < s;
    internal double CurX => _curX;
    internal double CurY => _curY;

    internal void Say(Cat c, string txt)
    {
        c.Bubble = new SpeechBubble { Text = txt };
        _events.Enqueue(new CatEvent(CatEventKind.Said, c, 1, txt));
    }

    internal void Meow(Cat c, double p = 1)
    {
        double f0 = p * (1.3 - c.Profile.Size * .3) * Range(.92, 1.08);
        _events.Enqueue(new CatEvent(CatEventKind.Meow, c, f0));
    }

    internal void Puff(Cat c, ParticleKind kind)
    {
        if (ReducedMotion && kind != ParticleKind.Z) return;
        var b = c.BoxOrGuess;
        _parts.Add(new Particle
        {
            Kind = kind, Owner = c, X = (b.X0 + b.X1) / 2 + c.Facing * (b.X1 - b.X0) * .2 + Range(-6, 6), Y = b.Y0 + 8,
            Vx = Range(-8, 8), Vy = -Range(14, 26), MaxLife = kind == ParticleKind.Z ? 2.4 : 1.6, Size = Range(.8, 1.2),
        });
    }

    internal void Dust(Cat c)
    {
        if (ReducedMotion) return;
        _parts.Add(new Particle
        {
            Kind = ParticleKind.Dust, Owner = c, X = c.X - c.Facing * c.Half * .6, Y = c.Y - 3,
            Vx = -c.Facing * Range(10, 30), Vy = -Range(5, 20), MaxLife = .5, Size = Range(.6, 1.2),
        });
    }

    /// <summary>A small cloud before its mouth.</summary>
    internal void Breath(Cat c, double much)
    {
        if (_parts.Count >= MaxParticles) return;
        var b = c.BoxOrGuess;
        double high = b.Y1 - b.Y0;
        _parts.Add(new Particle
        {
            Kind = ParticleKind.Breath, Owner = c, X = c.Facing > 0 ? b.X1 + 1 : b.X0 - 1, Y = b.Y0 + high * (c.Moving > 0 ? .42 : .4),
            Vx = c.Facing * (13 + c.Moving * .3), Vy = -9, MaxLife = 1.25, Size = much * Scale,
        });
    }

    void UpdatePurr()
    {
        bool any = _cats.Any(c => c.IsPurring);
        if (any == _purring) return;
        _purring = any;
        _events.Enqueue(new CatEvent(any ? CatEventKind.PurrStart : CatEventKind.PurrStop, null));
    }

    // ------------------------------------------------------------------ main loop

    /// <summary>Advances the world by <paramref name="dt"/> seconds (split into steps of at most 50 ms; at most 0.5 s per call).</summary>
    public void Step(double dt)
    {
        if (!(dt > 0)) return;
        dt = Math.Min(dt, .5);
        _night = DayPart is DayPart.Night or DayPart.LateNight;
        while (dt > 1e-9)
        {
            double d = Math.Min(dt, .05);
            dt -= d;
            Time += d;
            Update(d);
        }
    }

    void Update(double dt)
    {
        if (Laser.On && Laser.Visible) NoticeDot(dt);
        if (Wand.On && Wand.Visible)
            foreach (var c in _cats)
            {
                if (c.State is CatState.Wand or CatState.Held or CatState.Fall or CatState.Pet or CatState.Eat || c.IsAirborne) continue;
                if (c.Needs.Energy < 25 || c.Profile.Play <= .15 || (c.State == CatState.Sleep && c.Needs.Energy < 50)) continue;
                // Cats notice it one by one; a cat resting in a box, a bed or up the cat tree takes longer to get up.
                bool comfy = c.State is CatState.Sleep or CatState.Loaf || c.InBox is not null || c.Wall is not null || Plat(c.PlatformId)?.Decor is not null;
                if (Rng.NextDouble() < dt * (comfy ? .25 : 2) * (.3 + c.Profile.Play)) SetState(c, CatState.Wand);
            }
        foreach (var t in _toys) StepToy(t, dt);
        UpdatePages(dt);
        UpdateDay(dt);
        UpdateFriends(dt);
        foreach (var c in _cats.ToArray()) StepCat(c, dt);
        UpdateMischief(dt);
        UpdateBall(dt);
        UpdateSnowPlay(dt);
        StepWand(dt);
        UpdateMeals(dt);
        UpdateGrass(dt);
        UpdateFestive(dt);
        UpdateOccupants();
        Snow.Step(dt);
        UpdateSeason();

        // With the dot or the feather at the mouse the user plays with them, and strokes nobody.
        var hov = _curIn && _drag is null && !_curTouch && _ptr is null && !Laser.On && !Wand.On ? HitTest(_curX, _curY) : null;
        foreach (var c in _cats)
        {
            if (c != hov) { c.Hover = 0; continue; }
            c.Hover += dt;
            if (c.Hover > StrokeTime && c.Stroked >= StrokeLength && Time - c.StrokeT < StrokePause) PetCat(c);
        }
        if (_drag is { Holding: false } dr && Time - dr.T0 > .45) PetCat(dr.Cat);

        for (int i = _parts.Count - 1; i >= 0; i--)
        {
            var p = _parts[i];
            p.Vy += p.G * dt;
            p.Life += dt; p.X += p.Vx * dt; p.Y += p.Vy * dt;
            if (p.Life >= p.MaxLife) _parts.RemoveAt(i);
        }
        foreach (var c in _cats)
            if (c.Bubble is { } b) { b.Age += dt; if (b.Age > b.MaxAge) c.Bubble = null; }
        UpdatePurr();
    }

    void StepCat(Cat c, double dt)
    {
        var n = c.Needs;
        bool active = c.State is CatState.Walk or CatState.Run or CatState.Play or CatState.Laser or CatState.Hunt
            or CatState.JumpUp or CatState.JumpDown or CatState.Follow or CatState.Come or CatState.Wand or CatState.GoTo
            or CatState.Scratch or CatState.Tree or CatState.Snow or CatState.Pointer or CatState.Press or CatState.Climb
            or CatState.Tag or CatState.Spar;
        n.Energy = M.Clamp(n.Energy - (active ? .5 : .1) * dt * (_night ? 1.25 : 1), 0, 100);
        n.Food = M.Clamp(n.Food - .09 * dt, 0, 100);
        n.Fun = M.Clamp(n.Fun - .2 * dt, 0, 100);
        n.Love = M.Clamp(n.Love - .06 * dt, 0, 100);
        c.Blink -= dt;
        if (c.Blink < 0) { c.BlinkT = .14; c.Blink = Range(2.5, 6); }
        c.BlinkT -= dt;
        c.EarT -= dt;
        if (c.EarT < 0) { c.Ear = 1; c.EarT = Range(3, 9); }
        c.Ear = Math.Max(0, c.Ear - dt * 5);
        if (c.TagTime > 0) c.TagTime -= dt;
        if (c.State == CatState.Sleep) c.IsPurring = Time - c.PetT < .4;
        if (CursorRecent(3) || _ptr is not null)
        {
            var b = c.BoxOrGuess;
            double cx = (b.X0 + b.X1) / 2, cy = b.Y0 + 10;
            c.Look = new V2(M.Clamp((_curX - cx) * c.Facing / 150, -1, 1), M.Clamp((_curY - cy) / 150, -1, 1));
        }
        else c.Look = new V2(.4, 0);
        if (c.State == CatState.Held) return;

        if (c.IsAirborne)
        {
            c.AirT += dt;
            double py = c.Y;
            // Along the true curve, however long a step is: a leap gets as high as it was meant to.
            c.X += c.Vx * dt; c.Y += (c.Vy + .5 * Gravity * dt) * dt; c.Vy += Gravity * dt;
            double side = KeepInView && !c.OffWall ? Math.Min(c.Side, (MaxX - MinX) / 2) : 10;
            // Dropped close to the edge it glides in instead of jumping there.
            double glide = KeepInView && !c.OffWall ? 420 * dt : side;
            if (c.X < MinX + side) { c.X = Math.Min(MinX + side, Math.Max(c.X, MinX + 10) + glide); c.Vx = Math.Abs(c.Vx) * .3; }
            if (c.X > MaxX - side) { c.X = Math.Max(MaxX - side, Math.Min(c.X, MaxX - 10) - glide); c.Vx = -Math.Abs(c.Vx) * .3; }
            if (c.Y < Top - 150) { c.Y = Top - 150; c.Vy = Math.Max(0, c.Vy); }
            if (c.IntoBox is { } ib && c.Vy > 0)
            {
                if (!_decor.Contains(ib) || (ib.Occupant is not null && ib.Occupant != c)) c.IntoBox = null;
                else if (c.Y >= ib.Y - BoxFloor(ib, c) && Math.Abs(c.X - ib.X) < ib.Width / 2) { EnterBox(c, ib); return; }
            }
            if (c.Vy > 0)
            {
                Span? best = null;
                foreach (var s in _all)
                {
                    if (s.Id == c.Ignore && c.AirT < c.IgnoreT) continue;
                    if (py <= s.At(c.X - c.Vx * dt) + .5 && c.Y >= s.At(c.X) && c.X >= s.X0 - 3 && c.X <= s.X1 + 3 && (best is null || s.Y < best.Y)) best = s;
                }
                if (best is not null) { Land(c, best); return; }
            }
            var g = GroundAt(c.X);
            if (c.Y >= g.Y && !(g.Id == c.Ignore && c.AirT < c.IgnoreT)) { c.X = M.Clamp(c.X, g.X0 + 1, g.X1 - 1); Land(c, g); }
            return;
        }

        if (c.Wall is { } climb) { StepClimb(c, climb, dt); return; }
        if (c.LandT > 0) c.LandT -= dt;
        if (c.InBox is { } box)
        {
            if (_decor.Contains(box))
            {
                double y = box.Y - BoxFloor(box, c);
                c.PlatformId = null; c.X = box.X;
                c.Y = box.Kind == DecorKind.XmasTree ? c.Y + M.Clamp(y - c.Y, -70 * dt, 70 * dt) : y;   // shuffles up or down among the boughs
            }
            else c.InBox = null;
        }
        if (c.InBox is null && c.PlatformId is not null)
        {
            if (Plat(c.PlatformId) is not { } p)
            {
                StartFall(c, c.PlatformId);
                return;
            }
            c.Y = p.At(c.X);
            if (c.X < p.EdgeX0 + 2 || c.X > p.EdgeX1 - 2) { StartFall(c, p.Id); return; }
        }
        if (c.PlatformId is null && c.InBox is null)
        {
            var g = GroundAt(c.X);
            c.Y = g.Y;
            if (c.Outside)
            {
                // On its way in from the next page.
                if (c.X > g.X0 + c.Side * .8 && c.X < g.X1 - c.Side * .8) c.Outside = false;
                else if (c.State is not (CatState.Walk or CatState.Run or CatState.Come or CatState.Eat)) SetState(c, CatState.Walk);
            }
            else if (c.X < g.X0 || c.X > g.X1) c.X = M.Clamp(c.X, g.X0 + 1, g.X1 - 1);
        }
        c.T += dt; c.Moving = 0;
        if (c.Skid > 0) c.Skid -= dt;
        bool done = Upd(c, dt);
        if (c.Moving <= 0 && c.Speed != 0) Coast(c, dt);
        c.Runs = c.Moving > c.K * (c.Runs ? 20 : 26);
        if (done || (HasDur(c.State) && c.T >= c.Dur)) Next(c);
    }

    void StartFall(Cat c, string? ignore)
    {
        c.Ignore = ignore; c.IgnoreT = .3; c.PlatformId = null; c.IsAirborne = true; c.Vx = 0; c.Vy = 0; c.AirT = 0; c.Speed = 0; c.Hop = null;
        if (!HasLand(c.State)) SetState(c, CatState.Fall);
    }

    void Land(Cat c, Span s)
    {
        c.IsAirborne = false; c.Y = s.At(c.X); c.PlatformId = s.IsGround ? null : s.Id;
        Snow.Land(c, s, c.Vy);
        c.Vx = 0; c.Vy = 0; c.LandT = .16; c.Ignore = null; c.IntoBox = null; c.OffWall = false;
        bool keep = c.KeepState;
        c.KeepState = false;
        if (keep) return;
        if (!HasLand(c.State) || OnLand(c)) Next(c);
    }

    /// <summary>
    /// How high above the floor a cat sits inside a box (on the folded flaps) or in the Christmas tree, so its face shows over the front.
    /// </summary>
    static double BoxFloor(Decor box, Cat c) => box.Kind != DecorKind.XmasTree ? 4 * box.Pixel
        : FestiveShapes.BoughLine * box.Pixel - (c.State is CatState.Loaf or CatState.Sleep or CatState.Knead ? 5.5 : 10) * c.K;

    void EnterBox(Cat c, Decor box)
    {
        c.IntoBox = null; c.IsAirborne = false; c.Vx = c.Vy = c.Speed = 0; c.Ignore = null; c.PlatformId = null;
        c.InBox = box; box.Occupant = c;
        c.X = box.X; c.Y = box.Y - BoxFloor(box, c); c.LandT = .16;
        if (box.Kind == DecorKind.XmasTree)
        {
            // It crashes in among the boughs; now and then that costs a glass ball.
            box.Shake = 1;
            Shed(box, 9);
            if (Rng.NextDouble() < .3) DropBall(box, LowBall(box, -c.Facing), -c.Facing);
        }
        if (c.State == CatState.GoTo) c.After = c.Data.Then ?? CatState.Sit;
        Next(c);
    }

    /// <summary>States a cat may do sitting in a box; any other makes it hop out first.</summary>
    static bool InBoxOk(CatState s) => s is CatState.Idle or CatState.Sit or CatState.Loaf or CatState.Sleep or CatState.Groom
        or CatState.Stretch or CatState.Yawn or CatState.Meow or CatState.Knead or CatState.Pet or CatState.Hide;

    internal void LeaveBox(Cat c, Decor box, bool hop)
    {
        c.InBox = null;
        if (box.Occupant == c) box.Occupant = null;
        c.NoBoxUntil = Time + 30;
        if (!hop) return;
        int side = Rng.NextDouble() < .5 ? -1 : 1;
        var g = GroundAt(box.X);
        double tx = M.Clamp(box.X + side * (box.Width / 2 + c.Half * .8), g.X0 + 10, g.X1 - 10);
        JumpTo(c, tx, g.Y, box.Kind == DecorKind.XmasTree ? .5 : .42);
        c.KeepState = true;
        if (box.Kind == DecorKind.XmasTree) { box.Shake = Math.Max(box.Shake, .7); Shed(box, 5); }
    }
}
