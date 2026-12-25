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

    /// <summary>The pages, as the fingers have moved them.</summary>
    static readonly HomePages _pages = new();

    /// <summary>The page in front (0 = the first), and how far the pages are from their place while they move (dp, more = to the right).</summary>
    public static int Page => _pages.Page;
    public static double Slide => _pages.Page * _pages.Pitch - _pages.At;

    /// <summary>
    /// How much further apart the pages are than the screen is wide (dp), unless the user has set it. On Samsung's home screen they lie over
    /// one another a little: measured on a Galaxy A56. Others are not known.
    /// </summary>
    public static double Gap(Options o) => o.PageGap ?? (string.Equals(Build.Manufacturer, "samsung", StringComparison.OrdinalIgnoreCase) ? -15.6 : 0);

    /// <summary>
    /// The world of the cats has its pages side by side, each as wide as the screen. So while the pages move, their icons are not quite where
    /// they are in it, but this much further to the right, seen from <paramref name="view"/>.
    /// </summary>
    public static double Off(double view, double wide, int page) => page < 0 || _pages.Gap == 0 ? 0 : -_pages.Gap * Math.Clamp(view / wide - page, -1, 1);

    /// <summary>The page of a surface or its snow (see <see cref="Icons"/>); less than 0 = it is on none.</summary>
    public static int PageOf(string id) => id.Length > 2 && id[0] == 'p' && id.IndexOf(':') is > 1 and var end && int.TryParse(id.AsSpan(1, end - 1), out int page) ? page : -1;

    /// <summary>The pages move, with a finger or on their way to their place.</summary>
    public static bool Moving => _pages.Dragged || _pages.Gliding;
    /// <summary>A finger is on the home screen.</summary>
    public static bool Held => _pages.Down;
    /// <summary>One of the two: pictures are wanted as fast as the screen can show them.</summary>
    public static bool Busy => _pages.Down || _pages.Gliding;

    /// <summary>
    /// How much of the snow on the icons is to be seen (0 to 1). Another program moves the icons, so the snow can be a picture behind them;
    /// it gets fainter the faster they move, and is all there again when they arrive. It goes as well where a finger pulls beyond the ends,
    /// and comes softly with the icons when the user returns from an app.
    /// </summary>
    public static double Clear { get; private set; } = 1;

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

    /// <summary>When a finger last touched the home screen, when one last moved its pages, and which way (1 = on to the next, -1 = back).</summary>
    public static double Touched { get; private set; }
    public static double Swiped { get; private set; }
    public static int Way { get; private set; } = 1;

    /// <summary>
    /// When something was moved on the home screen by hand: held, drawn along and let go (0 = nothing since the snow was laid). What is known
    /// of the page may no longer fit then.
    /// </summary>
    public static double Arranged;
    /// <summary>The finger was held still before it moved, so it does not turn the page; and whether it was on something known.</summary>
    static bool _held, _drawn, _heldOn;

    static int _kept = -1;
    static Android.Content.ISharedPreferences Store(Android.Content.Context c) => c.GetSharedPreferences("launcher", Android.Content.FileCreationMode.Private)!;
    static int Boot(Android.Content.Context c) => Android.Provider.Settings.Global.GetInt(c.ContentResolver, "boot_count", -1);

    /// <summary>Writes down which page is in front. So it is known again when the app is started anew under the home screen, as after an update of it.</summary>
    public static void Keep(Android.Content.Context c)
    {
        if (_kept == Page) return;
        _kept = Page;
        Store(c).Edit()!.PutInt("page", Page)!.PutInt("boot", Boot(c))!.Apply();
    }

    /// <summary>The page that was in front when the app ended. After the phone itself was started anew it is the first.</summary>
    public static void Recall(Android.Content.Context c)
    {
        if (_kept >= 0) return;
        _kept = Boot(c) is >= 0 and var boot && Store(c).GetInt("boot", -1) == boot ? Math.Clamp(Store(c).GetInt("page", 0), 0, Options.MaxPages - 1) : 0;
        if (_kept > 0) Set(_kept);
    }

    /// <summary>The user says which page is in front.</summary>
    public static void Set(int page) { _pages.Count = Math.Max(_pages.Count, page + 1); _pages.Set(page); _under = null; }

    /// <summary>The feed to the left of the first page may be open; the phone tells where its pages are; its zoom tells nothing; the home screen is being arranged.</summary>
    static bool _aside, _tells, _noZoom, _pinched;
    static double _x0, _y0, _x, _y, _t0, _covered, _rest, _open, _asideAt, _homeAt, _zoom, _zoomAt, _span, _stepped, _shown, _offsetAt;
    static float _offset = float.NaN, _offsetStep;
    static VelocityTracker? _speed;

    /// <summary>The page that was in front when something opened over it: what moves then may be that and not the pages.</summary>
    static int? _under;
    /// <summary>The last tap, the one before, and the last swipe that turned a page, with the page before it.</summary>
    static (double X, double Y, double At, double Before) _tap;
    static (int From, double At) _turned;

    /// <summary>Something is over the icons: the list of apps, a folder, a menu. Forgotten after a while, in case it was a mistake.</summary>
    public static bool Covered => Now < _covered;

    /// <summary>Whether the pages with their icons are to be seen, also while they move.</summary>
    public static bool Open => !Covered && !(_aside && Now - _asideAt < 60) && Now > _open;

    /// <summary>Whether they are in their places as well.</summary>
    public static bool AtRest => Open && _pages.AtRest && Now > _rest;

    /// <summary>
    /// How far the left edge of the screen is from that of the first page (dp), as the home screen has it in the picture that is seen together
    /// with the one drawn now: by the wallpaper (see <see cref="Ready"/>), or in <paramref name="windows"/>, which the system shows just as late
    /// as those of the home screen. They are drawn at the very beginning, when the finger's last move may not have been heard of yet.
    /// </summary>
    public static double View(double width, bool windows = false) =>
        _pages.In(_frame - (windows ? 0 : _early + _later) * _every, windows) / _pages.Pitch * width;

    /// <summary>
    /// How long before it is seen a picture of the home screen has to be ready (seconds; Android 13 and later tell it, 0 = not known).
    /// </summary>
    public static double Budget;

    /// <summary>
    /// The system gives the home screen its time for each picture and shows it only then, even if it was ready long before. The picture of a
    /// wallpaper is shown as soon as it is ready. So it may be seen by a picture or two earlier than the icons drawn at the same time, and has to
    /// show where they were then. <paramref name="after"/>: how long after the beginning of this picture the wallpaper will be ready.
    /// </summary>
    public static void Ready(double after)
    {
        double by = Budget > 0 ? (Budget - after) / _every : 0;
        // Not to and fro when it is just between two.
        if (by < _early - .15 || by > _early + 1.15) _early = (int)Math.Clamp(Math.Floor(by), 0, 3);
    }
    static int _early, _later;

    /// <summary>The home button was pressed, or the home screen came back.</summary>
    public static void Shown(bool homeKey)
    {
        double now = Now;
        // From an app, the list of apps or a folder the button leads back to the page one was on. Only on the page itself it leads to the first.
        bool first = homeKey && Page != 0 && Paper is { Showing: true } && !Covered;
        // Only when something was in front of it: the cats need not leave the icons otherwise.
        if (Covered || _aside) _open = now + .35;
        if (Covered && homeKey && _under is { } page && page != Page) _pages.Set(page);
        _covered = 0; _aside = false; _under = null;
        if (!_pages.Down && !first) _pages.Set(Page);
        if (homeKey) _homeAt = now; else _shown = now;
        Diary.Note(homeKey ? "home key" : "shown", Page);
        if (!first) return;
        _pages.Go(0, now);
        Paper?.Hurry(); Cats?.Hurry();
    }

    /// <summary>
    /// The home screen went out of sight because an app came in front of it. What was tapped for it tells on which page the user really was.
    /// </summary>
    public static void Gone(Options o)
    {
        double now = Now;
        bool pulled = _pages.Down;
        _pages.Set(Page);
        if (now - _tap.At < 1.6 && _tap.At > _turned.At)
        {
            if (!On(o, Page, _tap.X, _tap.Y))
            {
                if (_under is { } page) _pages.Set(page);                          // from the list of apps or a folder
                else if (_tap.At - _tap.Before > 8 && Page < o.Pages.Count && o.Pages[Page].Count > 0)
                {
                    var on = Enumerable.Range(0, o.Pages.Count).Where(p => On(o, p, _tap.X, _tap.Y)).Take(2).ToArray();
                    if (on.Length == 1) _pages.Set(on[0]);
                }
            }
        }
        // Not a page was turned but something was opened by the swipe, such as the search bar.
        else if (now - _turned.At < 1 && !pulled) _pages.Set(_turned.From);
        _under = null;
        Diary.Note("gone", Page);
    }

    /// <summary>Whether something stands there on a page, or in the lowest row.</summary>
    static bool On(Options o, int page, double x, double y) =>
        o.Spots(page, _pages.Width).Any(s => x > s.X0 - 6 && x < s.X1 + 6 && y > s.Y0 - 4 && y < s.Y1 + (s.IsLine ? 60 : 22));

    /// <summary>
    /// The phone says that a tap was on nothing. So nothing was opened by it, nor was it a swipe. This may come before the finger's own touch
    /// has been taken in, or after it.
    /// </summary>
    public static void Nothing(double x, double y)
    {
        _nothing = (x, y, Now);
        if (Now - _tap.At < 1 && Covered && _zoom < .1) { _covered = 0; _under = null; }
        else if (Now - _turned.At < 1 && !_pages.Down) _pages.Set(_turned.From);
    }
    static (double X, double Y, double At) _nothing;

    public static void Cover(double seconds) { if (!Covered) _under = Page; _covered = Now + seconds; }

    /// <summary>
    /// The wallpaper is told how far it is from the icons: 0 = the home screen as it is, 1 = something is open over it. A phone that says
    /// something else right after its home button was pressed means something else by it, and is not listened to.
    /// </summary>
    public static void Zoom(double z)
    {
        _zoom = z; _zoomAt = Now;
        Diary.Note("zoom", z);
        if (_noZoom) return;
        if (z > .3) Cover(600); else if (z < .1 && Covered) { _covered = 0; _under = null; _open = Now + .1; }
    }

    /// <summary>
    /// Some home screens tell the wallpaper where their pages are (most do not, and give the same number all the time). What they tell follows
    /// the icons slowly, as it is meant for moving a picture in the distance; so the fingers are gone by all the same, and this is used only
    /// to know the page for certain once everything stands still.
    /// </summary>
    public static void Scrolled(float offset, float step)
    {
        if (offset == _offset && step == _offsetStep) return;
        Diary.Note("offset", offset, step);
        if (Check.Quiet) { _tells = false; Told = 0; return; }
        bool moved = !float.IsNaN(_offset);
        (_offset, _offsetStep, _offsetAt) = (offset, step, Now);
        if (step is not (> .02f and < .98f)) { _tells = false; Told = 0; return; }
        _tells |= moved;
        if (_tells) _pages.Count = Told = Math.Clamp((int)Math.Round(1 / step) + 1, 1, Options.MaxPages);
    }

    static void Correct()
    {
        if (!_tells || Busy || Covered || Now - _offsetAt < .3 || Now - _rest < .3) return;
        double at = _offset / _offsetStep; int page = (int)Math.Round(at);
        if (Math.Abs(at - page) > .03 || page == Page || page < 0 || page >= _pages.Count) return;
        Diary.Note("told", page, Page);
        _pages.Set(page);
    }

    /// <summary>The number of pages, if the phone tells it (0 = it does not).</summary>
    public static int Told { get; private set; }

    /// <summary>Takes in a touch on the home screen. True = it was a tap on none of the icons.</summary>
    public static bool Touch(MotionEvent e, double density, double width, Options o)
    {
        double t = OperatingSystem.IsAndroidVersionAtLeast(34) ? e.EventTimeNanos / 1e9 : e.EventTime / 1000.0 + .0005;
        int i = e.ActionIndex;
        double X(int finger) => e.GetX(finger) / density;
        double Y(int finger) => e.GetY(finger) / density;
        double Span() { double dx = X(0) - X(1), dy = Y(0) - Y(1); return Math.Sqrt(dx * dx + dy * dy); }
        Touched = Now;
        if (!_tells) _pages.Count = Marking ? Options.MaxPages : o.Pages.Count;
        _pages.Resize(width); _pages.Gap = Gap(o); _later = o.Later;
        if (e.ActionMasked != MotionEventActions.Move || Now - _wrote > .03) { _wrote = Now; Diary.Note(e.ActionMasked.ToString(), X(i), Y(i), e.PointerCount); }
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                (_x0, _y0, _x, _y, _t0, _pinched) = (X(0), Y(0), X(0), Y(0), t, false);
                _held = _drawn = false;
                _pages.Press(e.GetPointerId(0), _x0, _y0, t);
                (_speed ??= VelocityTracker.Obtain())?.Clear();
                _speed?.AddMovement(e); _heard = 0;
                Diary.Note("timing", Budget * 1000, _every * 1000, _early + _later * 10);
                if (_aside) { _aside = false; _open = Now + .3; }              // the feed keeps its touches to itself, so it is not open
                return false;
            case MotionEventActions.PointerDown:
                _speed?.AddMovement(e);
                if (e.PointerCount == 2) _span = Span();
                return false;
            case MotionEventActions.Move:
                if (!_pages.Down) return false;
                if (!_drawn && Math.Abs(X(0) - _x0) + Math.Abs(Y(0) - _y0) > HomePages.Slop)
                {
                    _drawn = true;
                    // Held first: now an icon goes along, not the page.
                    if (t - _t0 > ViewConfiguration.LongPressTimeout / 1000.0 && !Covered)
                    {
                        (_held, _heldOn) = (true, On(o, Page, _x0, _y0));
                        _pages.Cancel(t);
                        return false;
                    }
                }
                _speed?.AddMovement(e); _heard++;
                if (e.PointerCount > 1 && !_pinched && Span() is var span && span < _span * .75 && _span - span > 40)
                {
                    // Two fingers drawn together: the home screen is being arranged. Its pages go to their places.
                    _pinched = true;
                    _pages.Cancel(t);
                    Cover(12);
                    return false;
                }
                if (e.FindPointerIndex(_pages.Finger) is >= 0 and var at) Moved(X(at), Y(at));
                return false;
            case MotionEventActions.PointerUp:
                if (e.GetPointerId(i) == _pages.Finger)
                {
                    int other = i == 0 ? 1 : 0;
                    _pages.Change(e.GetPointerId(other), _x = X(other), _y = Y(other));
                    _speed?.Clear();
                }
                return false;
            case MotionEventActions.Cancel:
                // Some home screens hand an icon that is drawn along over to the system.
                if ((_held || (!_drawn && t - _t0 > ViewConfiguration.LongPressTimeout / 1000.0)) && On(o, Page, _x0, _y0)) Arranged = Now;
                _held = false;
                _pages.Cancel(t);
                return false;
            case MotionEventActions.Up:
            {
                if (_held)
                {
                    _held = false;
                    if (_heldOn && Math.Abs(X(0) - _x0) + Math.Abs(Y(0) - _y0) > 30) Arranged = Now;
                    return false;
                }
                if (!_pages.Down) return false;
                double x = X(0), y = Y(0), dy = y - _y0, pull = _pages.Pull, vx = 0;
                bool over = Covered, moved = _pages.Dragged;
                // The system leaves out moves that a busy phone has no time for, the last one at any rate.
                Moved(x, y);
                moved |= _pages.Dragged;
                if (_speed is { } v)
                {
                    v.AddMovement(e);
                    v.ComputeCurrentVelocity(1000, (float)(8000 * density));
                    vx = v.GetXVelocity(e.GetPointerId(0)) / density;
                }
                // So quick a flick that nothing was heard of it on the way.
                if (_heard == 0 && t - _t0 is > .01 and < .25) vx = (x - _x0) / (t - _t0);
                int was = Page;
                bool stayed = _pages.Stayed;
                int by = _pages.Release(x, y, t, vx, Math.Min(Now, t + .004));
                if (by != 0 && Now - _nothing.At < .5 && Math.Abs(_nothing.X - x) + Math.Abs(_nothing.Y - y) < 3) { _pages.Set(was); by = 0; }
                Diary.Note("up", vx, by, Page);
                if (moved)
                {
                    (Swiped, Way) = (Now, x < _x0 ? 1 : -1);
                    if (by != 0) _turned = (was, Now);
                    else if (was == 0 && !over && pull < 0 && (x - _x0 > width * .3 || vx > HomePages.Flick)) (_aside, _asideAt) = (true, Now);
                    return false;
                }
                if (stayed)
                {
                    if (dy < -50) Cover(25);                                    // the list of apps
                    else if (dy > 50 && over) Uncover(.4);
                    return false;
                }
                if (_pinched || e.PointerCount > 1) return false;
                _tap = (x, y, Now, _tap.At);
                if (t - _t0 > .45) Cover(8);                                    // a menu, or the home screen being arranged
                else if (over)
                {
                    // Closes what was open, or opens an app in it. If the pages were turned meanwhile and nothing stands here, it was not they that turned.
                    if (On(o, Page, x, y)) { _covered = 0; _open = Now + .5; } else Uncover(.5);
                }
                else if (On(o, Page, x, y)) Cover(20);                          // opens an app or a folder
                else return true;
                return false;
            }
        }
        return false;

        void Moved(double x, double y)
        {
            double was = Slide;
            _pages.Move(x, y, t);
            if (!Covered && !_pinched && (_pages.Dragged || _pages.Stayed)) Stroked?.Invoke(_x, _y, x, y, Slide - was);
            (_x, _y) = (x, y);
        }
    }
    static double _wrote;
    static int _heard;

    /// <summary>
    /// The screen shows a new picture at <paramref name="frame"/>. To be called for each one before it is drawn; the home screen draws its own at
    /// the same time.
    /// </summary>
    public static void Beat(double frame, double hertz)
    {
        if (frame <= _frame) return;
        double gap = frame - _frame;
        _every = hertz > 20 ? 1 / hertz : 1 / 60.0;
        // A phone may show more pictures than it says.
        if (gap > .004 && gap < _every * .75) _every = gap;
        _frame = frame;
        _pages.Beat(frame, _every);
    }
    static double _frame, _every = 1 / 60.0;

    /// <summary>What was open over the pages is closed: the page is the one from before.</summary>
    static void Uncover(double soon)
    {
        _covered = 0; _open = Now + soon;
        if (_under is { } page && page != Page) _pages.Set(page);
        _under = null;
    }

    /// <summary>Lets the pages glide to their place. Call for each picture, with the time at which it is to be seen.</summary>
    public static void Step(double t)
    {
        if (!_noZoom && _zoom > .3 && Now - _zoomAt > 1.5 && _zoomAt > _homeAt && _zoomAt - _homeAt < 1.5) { _noZoom = true; _covered = 0; }
        if (!Covered && _under is not null && !_pages.Down) _under = null;
        double dt = Math.Clamp(t - _stepped, 0, .1);
        _stepped = t;
        bool moving = _pages.Gliding;
        _pages.Step(t);
        if (moving && !_pages.Gliding) _rest = Now + .06;
        Correct();
        double to = Math.Clamp(1 - (Math.Abs(_pages.Speed) - 800) / 3000, .45, 1) * Math.Clamp(1 + (.03 - Math.Abs(_pages.Pull) / _pages.Width) / .12, 0, 1);
        // Gone at once, back softly.
        Clear += (to - Clear) * (1 - Math.Exp(-dt / (to < Clear ? .02 : .05)));
        if (Math.Abs(to - Clear) < .01) Clear = to;
        if (t - _shown < .4) Clear = Math.Min(Clear, Math.Clamp((t - _shown - .1) / .3, 0, 1));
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
