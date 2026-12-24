using Android.App;
using Android.OS;
using Android.Views;
using CatPet.Engine;
using Surface = CatPet.Engine.Surface;

namespace Mewander;

/// <summary>
/// What the cats on the screen (<see cref="Roam"/>) and the live wallpaper (<see cref="SnowWallpaper.SnowPaper"/>) tell each other about the phone's home
/// screen. Both run in one process, on its main thread. A phone does not say which page of the home screen is shown or whether its list of
/// apps is open, but it lets a wallpaper feel the fingers on the home screen, and from these it can be told well enough.
/// </summary>
static class Launcher
{
    /// <summary>The cats out on the screen, and our wallpaper while it is the phone's.</summary>
    public static Roam? Cats;
    public static SnowWallpaper.SnowPaper? Paper;

    /// <summary>The page in front (0 = the first), and how far the pages are from their place while they move (dp, more = to the right).</summary>
    public static int Page { get; private set; }
    public static double Slide { get; private set; }

    /// <summary>
    /// Raised when a finger has moved over the home screen: from, to (dp), and how far it took the pages along. Where it turns the page it
    /// stays on the same spot of it.
    /// </summary>
    public static event Action<double, double, double, double, double>? Stroked;

    /// <summary>Sweeps the snow of a world with such a stroke, unless it turned the page. <paramref name="view"/> = the left edge of the screen.</summary>
    public static void Sweep(CatWorld w, double view, double x0, double y0, double x1, double y1, double along)
    {
        if (Math.Abs(x1 - x0 - along) >= Math.Abs(along)) w.Snow.Brush(x0 + along + view, y0, x1 + view, y1);
    }

    public static double Now => SystemClock.UptimeMillis() / 1000.0;

    // ------------------------------------------------------------------ while the user marks what stands there (MarkService)

    /// <summary>What the wallpaper shows: everything, only its picture, or one of two plain colours, before which everything else stands out.</summary>
    public enum Look { All, Bare, Dark, Light }

    /// <summary>What it is to show, and what it has put on the screen last.</summary>
    public static Look Want { get; private set; }
    public static Look Painted;

    public static void Ask(Look what) { Want = what; Paper?.Again(); }

    /// <summary>The user is marking: there may be more pages than are known, so all swipes count.</summary>
    public static bool Marking;

    /// <summary>The user says which page is in front.</summary>
    public static void Set(int page) { Page = Math.Clamp(page, 0, Options.MaxPages - 1); Slide = 0; }

    enum Way { Unknown, Across, Along, Many }
    static Way _way;
    /// <summary>A finger is down; the feed to the left of the first page may be open; the phone tells where its pages are; its zoom tells nothing.</summary>
    static bool _down, _aside, _tells, _noZoom;
    static double _x0, _y0, _x, _y, _t0, _from, _back, _covered, _rest, _open, _v, _vt, _asideAt, _homeAt, _zoom, _zoomAt, _width;
    static float _offset = float.NaN;

    /// <summary>Something is over the icons: the list of apps, a folder, a menu. Forgotten after a while, in case it was a mistake.</summary>
    public static bool Covered => Now < _covered;

    /// <summary>Whether the pages with their icons are to be seen, also while they move.</summary>
    public static bool Open => !Covered && !(_aside && Now - _asideAt < 60) && Now > _open;

    /// <summary>Whether they are in their places as well.</summary>
    public static bool AtRest => Open && Slide == 0 && !(_down && _way is Way.Across or Way.Many) && Now > _rest;

    /// <summary>How far the left edge of the screen is from that of the first page (dp).</summary>
    public static double View(double width) => Page * width - Slide;

    /// <summary>The home button was pressed, or the home screen came back.</summary>
    public static void Shown(bool homeKey)
    {
        double now = Now;
        // From an app, the list of apps or a folder the button leads back to the page one was on. Only on the page itself it leads to the first.
        bool first = homeKey && Page != 0 && Paper is { Showing: true } && !Covered && !_tells;
        // Only when something was in front of it: the cats need not leave the icons otherwise.
        if (Covered || _aside) _open = now + .35;
        _covered = 0; _down = _aside = false; Slide = 0;
        if (homeKey) _homeAt = now;
        if (first) Turn(0);
    }

    /// <summary>Lets the pages glide until this one is in front.</summary>
    static void Turn(int page)
    {
        Slide += (page - Page) * _width;
        Page = page; _back = Slide; _t0 = Now;
    }

    public static void Cover(double seconds) => _covered = Now + seconds;

    /// <summary>
    /// The wallpaper is told how far it is from the icons: 0 = the home screen as it is, 1 = something is open over it. A phone that says
    /// something else right after its home button was pressed means something else by it, and is not listened to.
    /// </summary>
    public static void Zoom(double z)
    {
        _zoom = z; _zoomAt = Now;
        if (_noZoom) return;
        if (z > .3) Cover(600); else if (z < .1 && Covered) { _covered = 0; _open = Now + .1; }
    }

    /// <summary>Some home screens tell the wallpaper where their pages are (most do not, and give the same number all the time).</summary>
    public static void Scrolled(float offset, float step, double width)
    {
        _width = width;
        bool moved = !float.IsNaN(_offset) && offset != _offset;
        _offset = offset;
        if (step is not (> .02f and < .98f)) { _tells = false; return; }
        _tells |= moved;
        if (!_tells) return;
        Told = Math.Clamp((int)Math.Round(1 / step) + 1, 1, Options.MaxPages);
        double at = offset / step;
        Page = Math.Clamp((int)Math.Round(at), 0, Told - 1);
        double slide = (Page - at) * width;
        if (Math.Abs(slide) < 1) slide = 0;
        if (slide == 0 && Slide != 0) _rest = Now + .06;
        Slide = slide;
    }

    /// <summary>The number of pages, if the phone tells it (0 = it does not).</summary>
    public static int Told { get; private set; }

    /// <summary>Takes in a touch on the home screen (dp). True = it was a tap on none of the icons.</summary>
    public static bool Touch(MotionEventActions action, double x, double y, double t, double width, Options o)
    {
        int pages = Marking ? Options.MaxPages : o.Pages.Count;
        _width = width;
        switch (action)
        {
            case MotionEventActions.Down:
                (_x0, _y0, _x, _y, _t0, _from) = (x, y, x, y, t, Slide);
                (_way, _down, _v, _vt) = (Way.Unknown, true, 0, t);
                if (_aside) { _aside = false; _open = Now + .3; }              // the feed keeps its touches to itself, so it is not open
                return false;
            case MotionEventActions.PointerDown:
                // Two fingers: the home screen is being arranged.
                _way = Way.Many; Slide = 0; Cover(12);
                return false;
            case MotionEventActions.Move:
                if (_down) Moved();
                return false;
            case MotionEventActions.Up:
            case MotionEventActions.Cancel:
            {
                if (!_down) return false;
                bool up = action == MotionEventActions.Up, over = Covered;
                // The system leaves out moves that a busy phone has no time for, the last one at any rate.
                if (up) Moved();
                _down = false;
                double dy = y - _y0;
                if (_way == Way.Across && up && !over && Page == 0 && x - _x0 > width * .3) (_aside, _asideAt) = (true, Now);
                if (_way == Way.Across && pages > 1 && !over && !_tells)
                {
                    int turn = !up ? 0 : _v < -480 || Slide < -width * .4 ? 1 : _v > 480 || Slide > width * .4 ? -1 : 0;
                    Turn(Math.Clamp(Page + turn, 0, pages - 1));
                    _way = Way.Unknown;
                }
                else if (_way == Way.Along && up)
                {
                    if (dy < -50) Cover(25);                                    // the list of apps
                    else if (dy > 50 && over) { _covered = 0; _open = Now + .4; }
                }
                else if (_way == Way.Unknown && up)
                {
                    if (t - _t0 > .45) Cover(8);                                // a menu, or the home screen being arranged
                    else if (over) { _covered = 0; _open = Now + .5; }           // closes what was open
                    else if (o.Spots(Page, width).Any(s => x > s.X0 - 6 && x < s.X1 + 6 && y > s.Y0 - 4 && y < s.Y1 + (s.IsLine ? 60 : 22))) Cover(20);  // opens an app or a folder
                    else return true;
                }
                return false;
            }
        }
        return false;

        void Moved()
        {
            double dx = x - _x0, dy = y - _y0, was = Slide;
            if (_way == Way.Unknown && Math.Max(Math.Abs(dx), Math.Abs(dy)) > 9) _way = Math.Abs(dx) > Math.Abs(dy) ? Way.Across : Way.Along;
            // The speed of the last moments: a finger that has stopped does not throw the page.
            if (t > _vt) { _v += ((x - _x) / (t - _vt) - _v) * (1 - Math.Exp((_vt - t) / .03)); _vt = t; }
            if (_way == Way.Across && pages > 1 && !Covered && !_tells)
            {
                double to = _from + dx - Math.Sign(dx) * 9;
                // Past the last page they only give a little.
                if ((Page == 0 && to > 0) || (Page == pages - 1 && to < 0)) to *= .3;
                Slide = Math.Clamp(to, -width, width);
            }
            if (!Covered && _way is not (Way.Many or Way.Unknown)) Stroked?.Invoke(_x, _y, x, y, Slide - was);
            (_x, _y) = (x, y);
        }
    }

    /// <summary>Lets the pages glide to their place. Call for each picture.</summary>
    public static void Step()
    {
        if (!_noZoom && _zoom > .3 && Now - _zoomAt > 1.5 && _zoomAt > _homeAt && _zoomAt - _homeAt < 1.5) { _noZoom = true; _covered = 0; }
        if (_down || Slide == 0 || _tells) return;
        double u = Math.Clamp((Now - _t0) / .38, 0, 1), left = Math.Pow(1 - u, 3);
        Slide = u >= 1 ? 0 : _back * left;
        if (Slide == 0) _rest = Now + .06;
    }

    // ------------------------------------------------------------------ the icons as places for snow and cats

    /// <summary>Icons this far down (a part of the screen's height) belong to the lowest row, which stays when the pages move.</summary>
    const double DockFrom = .81;

    public static bool IsDock(HomeMark m, double height) => m.Y0 > height * DockFrom;

    /// <summary>
    /// What stands on all pages, side by side, as surfaces; and the lowest row, which is the same on every page, where it is on the screen.
    /// </summary>
    public static (List<Surface> OnPages, List<Surface> Low) Icons(Options o, int pages, double width, double height)
    {
        List<Surface> all = [], low = [];
        for (int p = 0; p < pages; p++)
        {
            int i = 0;
            bool dock = low.Count == 0;
            foreach (var m in o.Spots(p, width).OrderBy(m => m.X0))
                if (!IsDock(m, height)) all.Add(m.ToSurface($"p{p}:{i++}", p * width));
                else if (dock) low.Add(m.ToSurface($"dock:{low.Count}"));
        }
        return (all, low);
    }

    /// <summary>
    /// Whether the phone shows its home screen, as far as it tells other apps: null = it does not say, as all do from Android 14 on. Then
    /// only our own wallpaper knows it.
    /// </summary>
    public static bool? InFront(ActivityManager? tasks, string us)
    {
        if (tasks is null || !OperatingSystem.IsAndroidVersionAtLeast(32)) return null;
        try
        {
            // Other apps are told only about their own pages and the home screen.
#pragma warning disable CA1422, CS0618
            bool? home = null;
            // Some phones have a second home screen, for when they are joined to a large one.
            foreach (var t in tasks.GetRunningTasks(12) ?? [])
                if ((t.BaseActivity ?? t.TopActivity)?.PackageName is { } p && p != us) { if (t.IsVisible) return true; home = false; }
            return home;
#pragma warning restore CA1422, CS0618
        }
        catch (Java.Lang.Exception) { }
        return null;
    }
}
