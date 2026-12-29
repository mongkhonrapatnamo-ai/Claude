using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Hardware.Input;
using Android.Runtime;
using Android.Util;
using Android.Views;
using CatPet.Engine;

namespace Mewander;

/// <summary>
/// The cats out on the screen, over whatever app is open. Each cat and ball has its own small window that can be touched. Behind them one
/// see-through window shows the snow, the furniture, the bowl and what the cats say; touches go through that one to the app.
/// On the home screen they also walk on the icons and from page to page, and the snow can be played with; there our wallpaper, when it is the
/// phone's, draws what belongs behind the icons (<see cref="SnowWallpaper.SnowPaper"/>).
/// </summary>
sealed class Roam : Java.Lang.Object, Choreographer.IFrameCallback
{
    readonly Context _ctx;
    readonly Options _o;
    readonly IWindowManager _wm;
    readonly Voice _voice;
    readonly CatWorld _w = new();
    readonly Dictionary<object, SpriteWindow> _sprites = [];
    readonly Background _back;
    readonly WindowManagerLayoutParams _backAt;
    readonly Probe _probe;
    /// <summary>An unseen strip over the snow on the ground of the home screen: it takes the touches that play with the snow.</summary>
    readonly Strip _strip;
    readonly WindowManagerLayoutParams _stripAt;
    readonly BatteryCat _battery;
    readonly KeyguardManager? _guard;
    readonly ActivityManager? _tasks;
    /// <summary>The phone is locked; its home screen is in front.</summary>
    bool _locked, _home, _stripOn, _hid;
    readonly HomeWorld _world;
    bool? _seesHome;
    double _asked;
    float _density;
    /// <summary>The screen in its own pixels, what the navigation bar takes of it at the bottom and at the sides, and the height of the keyboard.</summary>
    int _screenW, _screenH, _nav, _left, _right, _keys;
    double _floor, _floorTo, _last, _backTop;
    bool _running, _awake = true, _ready, _backOn, _closed, _statusSeen, _fullScreen;
    double _pictured;
    double _shrinkAt;
    readonly Report? _report = Log.IsLoggable("Mewander", LogPriority.Debug) ? new Report() : null;

    public Roam(Context c, Options o)
    {
        _o = o;
        _world = new HomeWorld(_w, o);
        // A context made for this kind of window knows the right screen.
        _ctx = OperatingSystem.IsAndroidVersionAtLeast(30)
            ? c.CreateDisplayContext(c.GetSystemService(Context.DisplayService).JavaCast<Android.Hardware.Display.DisplayManager>()!.GetDisplay(Display.DefaultDisplay)!)!
                .CreateWindowContext((int)WindowManagerTypes.ApplicationOverlay, null)
            : c;
        _wm = _ctx.GetSystemService(Context.WindowService).JavaCast<IWindowManager>()!;
        _voice = new Voice(_ctx);
        _back = new Background(_ctx, _w);
        // Android lets touches through to the app below only when the window over it is see-through enough.
        _backAt = OnTop.Params(1, 1, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchable);
        _backAt.Alpha = OperatingSystem.IsAndroidVersionAtLeast(31)
            ? Math.Min(1, _ctx.GetSystemService(Context.InputService).JavaCast<InputManager>()?.MaximumObscuringOpacityForTouch ?? .8f) : .92f;
        _backAt.Title = "Mewander background";
        _probe = new Probe(_ctx, this);
        _strip = new Strip(_ctx, this) { Visibility = ViewStates.Gone };
        _stripAt = OnTop.Params(1, 1, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal);
        _stripAt.Title = "Mewander snow";
        _barAt = OnTop.Params(1, 1, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal);
        _barAt.Title = "Mewander toys";
        _battery = new BatteryCat(_ctx, _wm, o);
        _guard = c.GetSystemService(Context.KeyguardService).JavaCast<KeyguardManager>();
        _tasks = c.GetSystemService(Context.ActivityService).JavaCast<ActivityManager>();
        Launcher.Cats = this;
        Launcher.Stroked += Stroked;
    }

    // What the wallpaper needs to draw the same scene.
    public CatWorld World => _w;
    public bool Ready => _ready;
    public double Floor => _floor;
    /// <summary>The left edge of the screen in the world of the cats.</summary>
    public double Left => _world.View;
    double Wide => _screenW / (double)_density;
    bool Paper => Launcher.Paper is { Showing: true };

    /// <summary>Lets the cats out: they drop in from above once their models are read.</summary>
    public async void Start()
    {
        Measure();
        // These two flags together put the keyboard in front of the cats, so that they never lie on its keys, and tell this window about it.
        var p = OnTop.Params(1, ViewGroup.LayoutParams.MatchParent, WindowManagerFlags.NotFocusable | WindowManagerFlags.AltFocusableIm | WindowManagerFlags.NotTouchable);
        p.Alpha = 0; p.SoftInputMode = SoftInput.AdjustResize; p.Title = "Mewander edges";
        if (!OnTop.Add(_wm, _probe, p)) return;
        // First of all, so that the cats' windows, which come later, are in front of it.
        _back.Visibility = ViewStates.Gone;
        _backOn = OnTop.Add(_wm, _back, _backAt);
        _stripOn = OnTop.Add(_wm, _strip, _stripAt);
        await Apply();
        if (_closed) return;
        _ready = true;
        Resume();
    }

    /// <summary>Takes over changed options, also while the cats walk.</summary>
    public async Task Apply()
    {
        try { await Models.Ready(_ctx, _w, _o.Cats); }
        catch (Exception e) when (e is ModelPack.LoadException or System.IO.IOException or Java.IO.IOException) { Log.Warn("Mewander", e.Message); }
        if (_closed) return;
        StopPlay();                     // the buttons' language may have changed
        SetFloor();
        LookAround(Launcher.Now);
        _world.Apply();
        Resume();
    }

    public void Feed() { if (_ready) _w.Feed(); Resume(); }
    /// <summary>All that the cat at the battery does, one after the other. Tells what is to be seen, and null at the end.</summary>
    public void ShowBattery(Action<BatteryPose?> say) { _battery.ShowAll(say); Resume(); }
    public void Call() { if (!_ready) return; _w.SetCursor(Left + Wide * (_w.Cats.Count > 0 && _w.Cats[0].X < Left + Wide / 2 ? .75 : .25), _floor - 60); _w.Call(); _w.SetCursor(0, 0, present: false); Resume(); }

    // ------------------------------------------------------------------ the screen

    void Measure()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var m = _wm.MaximumWindowMetrics;
            (_screenW, _screenH) = (m.Bounds.Width(), m.Bounds.Height());
            var bar = m.WindowInsets.GetInsetsIgnoringVisibility(WindowInsets.Type.NavigationBars());
            (_left, _nav, _right) = (bar.Left, bar.Bottom, bar.Right);
            _back.Lights0 = m.WindowInsets.GetInsetsIgnoringVisibility(WindowInsets.Type.StatusBars()).Top;
        }
        else
        {
            var size = new Point();
#pragma warning disable CA1422
            _wm.DefaultDisplay!.GetRealSize(size);
#pragma warning restore CA1422
            (_screenW, _screenH) = (size.X, size.Y);
            int Height(string bar) => _ctx.Resources!.GetIdentifier(bar, "dimen", "android") is var id and not 0 ? _ctx.Resources.GetDimensionPixelSize(id) : 0;
            _nav = Height("navigation_bar_height");
            _back.Lights0 = Height("status_bar_height");
        }
        float density = _ctx.Resources!.DisplayMetrics!.Density;
        if (density != _density) _back.Use(_density = density);
    }

    /// <summary>
    /// The phone was turned, or its text or display size changed. For a moment afterwards the system still tells the old size, so it is
    /// asked again until it agrees with the height our own window was given.
    /// </summary>
    public void ScreenChanged(int again = 25)
    {
        if (_closed) return;
        var was = (_screenW, _screenH, _left, _right, _nav, _density);
        Measure();
        if (was != (_screenW, _screenH, _left, _right, _nav, _density))
        {
            StopPlay();
            foreach (var s in _sprites.Values) s.Close();
            _sprites.Clear();
            _floor = 0;
            SetFloor();
            Resume();
        }
        if (again > 0 && _probe.Height != _screenH) _probe.PostDelayed(() => ScreenChanged(again - 1), 120);
    }

    /// <summary>An unseen strip, one pixel wide and as high as the screen, that is told when the bars, the keyboard or the screen change.</summary>
    sealed class Probe(Context c, Roam roam) : View(c)
    {
        protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
        {
            base.OnSizeChanged(w, h, oldw, oldh);
            // Windows must not be added or removed while this one is being laid out.
            Post(() => roam.ScreenChanged());
        }

        public override WindowInsets? OnApplyWindowInsets(WindowInsets? insets)
        {
            if (insets is not null && OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                bool status = insets.IsVisible(WindowInsets.Type.StatusBars());
                roam._statusSeen |= status;
                roam._fullScreen = roam._statusSeen && !status;
                roam._keys = insets.IsVisible(WindowInsets.Type.Ime()) ? insets.GetInsets(WindowInsets.Type.Ime()).Bottom : 0;
                roam.SetFloor();
                roam.Resume();
            }
            return insets;
        }
    }

    void SetFloor()
    {
        int edge = _keys > _nav && _o.OnKeyboard ? _keys : _nav;
        _floorTo = (_screenH - edge) / (double)_density - _o.Lift;
        if (_floor == 0) _floor = _floorTo;
    }

    bool Hidden => _aside || (_fullScreen && _o.HideInFullScreen && !_locked && !Paper);

    /// <summary>Nothing of the cats is to be seen for a while: the user marks the icons.</summary>
    public void StandAside(bool on) { _aside = on; if (on) StopPlay(); Resume(); }
    bool _aside;

    // ------------------------------------------------------------------ the home screen

    /// <summary>
    /// Finds out whether the home screen is in front, and which part of it. Its decorations stay there when the user goes to an app; the
    /// cats come along.
    /// </summary>
    void LookAround(double now)
    {
        if (now - _asked > .24 || now < _asked)
        {
            _asked = now;
            _locked = _guard?.IsKeyguardLocked == true;
            _hertz = _probe.Display?.RefreshRate ?? 60;
            _seesHome = Launcher.InFront(_tasks, _ctx.PackageName!);
        }
        // Our own wallpaper knows at once when it is seen; without it the phone is asked now and then.
        bool ours = Launcher.Paper is { ForHome: true };
        _home = !_locked && !MainActivity.InFront && _screenH > _screenW && (ours ? Paper && _seesHome != false : _seesHome == true);
        Launcher.Beat(now, _hertz);
        Follow(windows: true);
    }

    /// <summary>
    /// Takes over where the pages of the home screen are now. Only our own wallpaper feels them being turned; without it the home screen
    /// is one page, and on a phone that does not even tell whether it is in front, what belongs there is to be seen everywhere.
    /// </summary>
    public void Follow(bool windows = false)
    {
        if (_floor == 0) return;
        bool ours = Launcher.Paper is { ForHome: true };
        var place = _locked ? Place.Locked : _home || (!ours && _seesHome is null) ? Place.Home : Place.App;
        _world.Show(place, ours ? _o.Pages.Count : 1, ours ? Launcher.View(Wide, windows) : 0, _home && _o.OnIcons && Launcher.Open,
            Wide, _screenH / (double)_density, _back.Lights0 / (double)_density, _left / (double)_density, _right / (double)_density, _floor);
    }

    /// <summary>A finger went over the home screen: it takes the snow on the icons with it.</summary>
    void Stroked(double x0, double y0, double x1, double y1, double along)
    {
        if (_home && _ready && _o.PlaySnow) Launcher.Sweep(_w, Left, x0, y0, x1, y1, along);
    }

    /// <summary>The strip that takes the touches on the snow. The app or icon under it gets none, so it is there on the home screen only.</summary>
    void ShowStrip()
    {
        const double High = 26;
        bool on = _stripOn && _home && _o.PlaySnow && _w.Snow.On && Launcher.AtRest;
        if (on)
        {
            // Not over the lowest icons.
            double top = _floor - High;
            foreach (var m in _o.Spots(Launcher.Page, Wide)) if (m.Y1 + (m.IsLine ? 56 : 0) is var y1 && y1 > top && y1 < _floor - 8) top = y1;
            int y = (int)(top * _density), h = (int)((_floor - top) * _density);
            if (_stripAt.Y != y || _stripAt.Height != h || _stripAt.Width != _screenW)
            {
                (_stripAt.Y, _stripAt.Width, _stripAt.Height) = (y, _screenW, h);
                _wm.UpdateViewLayout(_strip, _stripAt);
            }
        }
        if (!_strip.Held && _strip.Visibility != (on ? ViewStates.Visible : ViewStates.Gone)) _strip.Visibility = on ? ViewStates.Visible : ViewStates.Gone;
    }

    sealed class Strip(Context c, Roam roam) : View(c)
    {
        /// <summary>A finger is on it: it must not go away before that one does.</summary>
        public bool Held;

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e is null || SpriteWindow.Action(e) is not { } a) return true;
            Held = a is PointerAction.Down or PointerAction.Move;
            roam.Touch(a, e.RawX / roam._density, e.RawY / roam._density, e.EventTime / 1000.0);
            return true;
        }
    }

    // ------------------------------------------------------------------ the loop

    /// <summary>The screen went off or on: nothing runs while it is off.</summary>
    public void Awake(bool on)
    {
        _awake = on;
        _asked = 0;
        if (on) Resume();
    }

    public void Resume()
    {
        if (_running || _closed || !_ready || !_awake) return;
        if (Hidden) { HideAll(); return; }
        _running = _fast = true;
        _last = 0;
        Choreographer.Instance!.PostFrameCallback(this);
    }

    /// <summary>The pages of the home screen are about to move, and the cats with them.</summary>
    public void Hurry()
    {
        if (!_running || _fast) return;
        _fast = true;
        Choreographer.Instance!.RemoveFrameCallback(this);
        Choreographer.Instance.PostFrameCallback(this);
    }
    bool _fast;
    double _owed;
    /// <summary>How many pictures the screen shows in a second.</summary>
    float _hertz = 60;

    public void DoFrame(long nanos)
    {
        if (_closed || !_awake || Hidden)
        {
            _running = false;
            if (!_closed && Hidden) HideAll();
            return;
        }
        double now = nanos / 1e9, dt = _last == 0 ? 1 / 60.0 : Math.Clamp(now - _last, 0, .1);
        _last = now;
        _floor = Math.Abs(_floorTo - _floor) > .5 ? _floor + (_floorTo - _floor) * Math.Min(1, dt * 14) : _floorTo;
        LookAround(now);
        if (_locked)
        {
            // Android hides our windows while the phone is locked. The wallpaper goes on showing the cats, if it is ours.
            if (!_hid) { HideAll(); _hid = true; }
            if (!Paper) { _running = false; return; }
            _w.Step(dt);
            _w.DrainEvents();
            Choreographer.Instance!.PostFrameCallbackDelayed(this, _w.SuggestedFps >= 60 ? 24 : 42);
            return;
        }
        _hid = false;
        // Where the bar is hidden there is no battery sign, whether or not the other cats stay.
        bool slides = _battery.Show(!_fullScreen && _screenH > _screenW, _home && Launcher.Open, now, _screenW, _back.Lights0, _density);
        _report?.Begin();
        bool busy = _home && Launcher.Busy;
        _back.Still = _home && Launcher.Moving;
        // While the pages move, what the cats do is worked out less often, so that there is time to move everything along with every picture.
        if ((_owed += dt) > .03 || !_back.Still)
        {
            _w.Step(Math.Min(_owed, .1));
            _owed = 0;
            _voice.Play(_w.DrainEvents(), _o, _w.IsPurring);
            _report?.Lap(0);
            ShowSprites();
            _report?.Lap(1);
        }
        else foreach (var s in _sprites.Values) s.Slide(LeftEdge);
        ShowBackground(now);
        ShowStrip();
        WatchToys();
        _report?.Lap(2);
        _report?.Write(this, now);
        if (Check.On && _world.Place == Place.App && now - _pictured > 4)
        {
            _pictured = now;
            Check.Save(_ctx, "over-app", _screenW, _screenH, c => { c.DrawColor(Color.Rgb(246, 248, 250)); Paint(c); });
        }
        int want = _w.SuggestedFps, fps = want >= 60 ? (_o.Smooth ? 60 : 30) : _o.Smooth ? 20 : 12;
        // Falling flakes and floating letters are drawn at the same pace.
        if (fps < 24 && (_w.Particles.Count > 0 || Flakes)) fps = 24;
        // The cats go with the page under the finger.
        if (_fast = busy || slides) { Choreographer.Instance!.PostFrameCallback(this); return; }
        float vsync = 1000 / Math.Max(30, _hertz);
        Choreographer.Instance!.PostFrameCallbackDelayed(this, Math.Max(0, (long)(1000.0 / fps - vsync / 2)));
    }

    /// <summary>What our wallpaper draws is left out here.</summary>
    bool Behind => _home && Paper;
    bool Flakes => !Behind && _o.FallingSnow && _w.Snow.Flakes.Count > 0;
    bool Fairy => !Behind && _o is { Christmas: true, Lights: true } && (_o.LightsAlways || _world.Place != Place.App);

    /// <summary>Whether something in the world is on another page than the one on the screen: then its window is put away.</summary>
    bool Away(object of, double x, double reach)
    {
        if (x + reach > Left && x - reach < Left + Wide) return false;
        if (_sprites.TryGetValue(of, out var win)) win.Hide();
        return true;
    }

    /// <summary>The same whole pixels as the wallpaper moves its picture by.</summary>
    double LeftEdge => MathF.Round((float)(Left * _density));

    void ShowSprites()
    {
        var gone = _sprites.Keys.Where(k => k switch { Cat c => !_w.Cats.Contains(c), Decor d => !_w.Furniture.Contains(d), _ => !_w.Toys.Contains((Toy)k) }).ToArray();
        foreach (var k in gone) { _sprites[k].Close(); _sprites.Remove(k); }
        double left = LeftEdge;
        foreach (var t in _w.Toys)
        {
            if (Away(t, t.X, t.R + 40)) continue;
            var win = Window(t);
            // Drawn again only while it rolls.
            var look = (t.R, t.Look, t.Angle, t.Facing, t.Vx);
            if (!look.Equals(win.Kept.Look)) win.Kept = (look, Sprites.Toy(t, _density), win.Kept.Version + 1);
            var s = win.Kept.Picture;
            var (x, y) = s.DevicePosition(t.X, t.Y, _density);
            win.Show(s.Pixels, s.Width, s.Height, (0, 0, s.Width - 1, s.Height - 1), 0, 0, x, y, left, 1, t.Kind, win.Kept.Version);
        }
        // A snowman the user has built can be moved and knocked down, on the home screen. Over other apps it must not be in the way.
        foreach (var d in _w.Furniture)
        {
            if (!d.IsRolled || Away(d, d.X, d.Width)) continue;
            var win = Window(d);
            if (!_home) { win.Hide(); continue; }
            var look = (d.Height, d.Shake > 0 ? _w.Time : 0, d.Y);
            if (!look.Equals(win.Kept.Look)) win.Kept = (look, Sprites.DecorBack(d, _density, _w.Time), win.Kept.Version + 1);
            var s = win.Kept.Picture;
            var (x, y) = s.DevicePosition(d.X, d.Y, _density);
            win.Show(s.Pixels, s.Width, s.Height, (0, 0, s.Width - 1, s.Height - 1), 0, 0, x, y, left, 1, d.Kind, win.Kept.Version);
        }
        _w.DeviceGrid = _density;
        foreach (var c in _w.Cats)
        {
            if (Away(c, c.X, 120 * _o.Size + 20)) continue;
            double scale = Scene.Detail(c, _density);
            _report?.Lap(1);
            var f = Scene.Frame(c, _w, scale);
            _report?.Lap(3);
            var win = Window(c);
            if (c.IsHidden) { win.Hide(); continue; }
            win.Show(f.Pixels, f.Width, f.Height, f.Content, f.AnchorX, f.AnchorY, f.WorldX * _density, f.WorldY * _density, left, (float)(_density / scale), (c.State, c.Facing), f.Version);
        }
    }

    SpriteWindow Window(object of)
    {
        if (_sprites.TryGetValue(of, out var s)) return s;
        return _sprites[of] = new SpriteWindow(_ctx, _wm, _density, Touch);
    }

    void Touch(PointerAction action, double x, double y, double time)
    {
        x += Left;
        _voice.Finger = action is PointerAction.Down or PointerAction.Move;
        if (action == PointerAction.Down) (_tapped, _tapX, _tapY, _tapT) = (_w.HitTest(x, y), x, y, time);
        _w.Pointer(action, x, y, isTouch: true, time);
        if (action == PointerAction.Up && _tapped is { } cat && time - _tapT < .45 && Math.Abs(x - _tapX) + Math.Abs(y - _tapY) < 8 && _mat is null && _o.ToyButtons) ShowToys(cat);
        _matUntil = Launcher.Now + 15;
        Resume();
    }

    // ------------------------------------------------------------------ food and toys

    ToyBar? _bar;
    readonly WindowManagerLayoutParams _barAt;
    Mat? _mat;
    Cat? _tapped;
    double _tapX, _tapY, _tapT, _barUntil, _matUntil;

    /// <summary>The row of toys, over a cat, or at the top of the screen while the user plays with the wand or the laser.</summary>
    void ShowToys(Cat? over)
    {
        if (_bar is null)
        {
            _bar = new ToyBar(_ctx, Wide);
            _bar.Chosen += Choose;
            _bar.Cats = _w.Cats.Count;
            _bar.Measure(View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified), View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));
        }
        int w = _bar.MeasuredWidth, h = _bar.MeasuredHeight, low = _back.Lights0 + (int)(8 * _density);
        // Above what the cat says.
        (_barAt.X, _barAt.Y) = over?.Box is { } b
            ? (Math.Clamp((int)((b.CenterX - Left) * _density) - w / 2, 0, Math.Max(0, _screenW - w)), Math.Max(low, (int)((b.Y0 - 44) * _density) - h)) : ((_screenW - w) / 2, low);
        (_barAt.Width, _barAt.Height) = (w, h);
        if (!_bar.IsAttachedToWindow) { if (!OnTop.Add(_wm, _bar, _barAt)) return; }
        else _wm.UpdateViewLayout(_bar, _barAt);
        _barUntil = _mat is null ? Launcher.Now + 4.5 : double.MaxValue;
    }

    void HideToys()
    {
        if (_bar is { IsAttachedToWindow: true }) _wm.RemoveViewImmediate(_bar);
        _bar = null;
    }

    void Choose(CatCommand what)
    {
        _barUntil = Launcher.Now + 3;
        switch (what)
        {
            case CatCommand.ToggleWand or CatCommand.ToggleLaser:
                _w.Command(what);
                if (_w.Wand.On || _w.Laser.On) Play(); else StopPlay();
                break;
            case CatCommand.ClearToys:
                if (_mat is not null) { StopPlay(); break; }
                _w.ClearToys(); _w.RemoveBowl();
                HideToys();
                break;
            case CatCommand.Feed: _w.Feed(_tapped?.X); break;
            default: _w.Command(what); break;
        }
        Resume();
    }

    /// <summary>A sheet over the whole screen takes the finger that leads the wand or the laser dot. It goes by itself after a while.</summary>
    void Play()
    {
        _matUntil = Launcher.Now + 15;
        if (_mat is null)
        {
            _mat = new Mat(_ctx, this);
            var p = OnTop.Params(_screenW, _screenH, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal);
            p.Title = "Mewander play";
            if (!OnTop.Add(_wm, _mat, p)) { _mat = null; StopPlay(); return; }
            HideToys();                     // to come again in front of the sheet
        }
        ShowToys(null);
        if (_bar is not null) _bar.Playing = _w.Wand.On ? CatCommand.ToggleWand : CatCommand.ToggleLaser;
    }

    /// <summary>Puts the wand or the laser away. The home button and the list of open apps do it too.</summary>
    public void StopPlay()
    {
        if (_w.Wand.On) _w.ToggleWand();
        if (_w.Laser.On) _w.ToggleLaser();
        if (_mat is { } m) { _mat = null; _wm.RemoveViewImmediate(m); m.Close(); }
        HideToys();
    }

    void WatchToys()
    {
        double now = Launcher.Now;
        if (_mat is not null && !_mat.Held && now > _matUntil) StopPlay();
        if (_bar is not null && now > _barUntil) HideToys();
        _mat?.Invalidate();
    }

    sealed class Mat(Context c, Roam roam) : View(c)
    {
        readonly Scene _scene = new(roam._density);
        public bool Held;

        protected override void OnDraw(Canvas canvas) { _scene.Begin(); _scene.Look(canvas, roam.Left, roam.Wide); _scene.Hand(canvas, roam._w); }

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e is null || SpriteWindow.Action(e) is not { } a) return true;
            Held = a is PointerAction.Down or PointerAction.Move;
            roam.Touch(a, e.RawX / roam._density, e.RawY / roam._density, e.EventTime / 1000.0);
            return true;
        }

        public void Close() => _scene.Dispose();
    }

    void ShowBackground(double now)
    {
        _back.What = Behind ? Layers.Bowl | Layers.Caps : Layers.Furniture | Layers.Bowl | Layers.Ground | Layers.Caps | (_home ? 0 : Layers.Rolled) | (Flakes ? Layers.Flakes : 0);
        _back.Clear = _home ? Launcher.Clear : 1;
        _back.Fairy = Fairy; (_back.Floor, _back.Ends) = (Behind ? 0 : _floor, !_home); _back.From = Left;
        double reach = Flakes || Fairy || _world.Icons ? _screenH / (double)_density : Scene.Reach(_w, _floor, Left, Wide);
        if (reach <= 0)
        {
            if (_back.Visibility != ViewStates.Gone) _back.Visibility = ViewStates.Gone;
            return;
        }
        // In steps, and smaller again only after a while, so that the window seldom changes.
        double top = Math.Max(0, Math.Floor((_floor - reach) / 48) * 48);
        if (top > _backTop && now < _shrinkAt) top = _backTop; else if (top != _backTop) _shrinkAt = now + 3;
        int y = (int)(top * _density), h = _screenH - y;
        _back.Top0 = y;
        if (!_backOn) return;
        if (_backAt.Y != y || _backAt.Height != h || _backAt.Width != _screenW)
        {
            (_backAt.Y, _backAt.Width, _backAt.Height) = (y, _screenW, h);
            _wm.UpdateViewLayout(_back, _backAt);
        }
        _backTop = top;
        // The furniture and the snow must not hide the settings.
        float seen = MainActivity.InFront ? .25f : 1;
        if (_back.Alpha != seen) _back.Alpha = seen;
        if (_back.Visibility != ViewStates.Visible) _back.Visibility = ViewStates.Visible;
        _back.Invalidate();
    }

    /// <summary>For checking on a phone: draws our windows as they are now.</summary>
    public void Paint(Canvas c)
    {
        if (_back.Visibility == ViewStates.Visible)
        {
            c.SaveLayerAlpha(null, (int)(255 * _backAt.Alpha));
            c.Translate(0, _backAt.Y);
            _back.Draw(c);
            c.Restore();
        }
        foreach (var s in _sprites.Values) s.Paint(c);
        _mat?.Draw(c);
        _battery.Paint(c);
        if (_bar is { Width: > 0 }) { c.Save(); c.Translate(_barAt.X, _barAt.Y); _bar.Draw(c); c.Restore(); }
    }

    void HideAll()
    {
        StopPlay();
        foreach (var s in _sprites.Values) s.Hide();
        _back.Visibility = ViewStates.Gone;
        if (!_strip.Held) _strip.Visibility = ViewStates.Gone;
        _battery.Hide();
        _voice.Quiet();
    }

    public void Close()
    {
        _closed = true;
        StopPlay();
        if (Launcher.Cats == this) Launcher.Cats = null;
        Launcher.Stroked -= Stroked;
        foreach (var s in _sprites.Values) s.Close();
        _sprites.Clear();
        if (_backOn) _wm.RemoveViewImmediate(_back);
        if (_stripOn) _wm.RemoveViewImmediate(_strip);
        if (_probe.IsAttachedToWindow) _wm.RemoveViewImmediate(_probe);
        _battery.Close();
        _back.Close();
        _voice.Close();
    }

    /// <summary>
    /// For checking on a phone: "adb shell setprop log.tag.Mewander DEBUG" before the cats go out, then "adb logcat -s Mewander" tells twice
    /// a second what the cats do, how long a frame takes (thinking, drawing the cats, moving their windows, background) and how the screen is.
    /// </summary>
    sealed class Report
    {
        readonly double[] _ms = new double[4];
        long _at;
        int _frames;
        double _told;

        public void Begin() { _at = System.Diagnostics.Stopwatch.GetTimestamp(); _frames++; }
        public void Lap(int part) { long t = System.Diagnostics.Stopwatch.GetTimestamp(); _ms[part] += (t - _at) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; _at = t; }

        public void Write(Roam r, double now)
        {
            if (now - _told < .5) return;
            string cats = string.Join("; ", r._w.Cats.Select(c => $"{c.Profile.Name} {c.State} {(int)(c.X * r._density)},{(int)((c.Box is { } b ? (b.Y0 + b.Y1) / 2 : c.Y) * r._density)}"));
            Log.Debug("Mewander", FormattableString.Invariant($"{cats} | toys {string.Join(' ', r._w.Toys.Select(t => $"{(int)(t.X * r._density)},{(int)(t.Y * r._density)}"))} | {r._world.Place} view {(int)(r.Left * r._density)} of {r._o.Pages.Count} icons {r._world.Icons} walls {r._w.Walls.Count} things {r._w.Furniture.Count} asked {r._seesHome} paper {r.Paper} floor {(int)(r._floor * r._density)} keys {r._keys} full {r._fullScreen} battery {r._battery.State} back {(r._backOn && r._back.Visibility == ViewStates.Visible ? (int)(r._backTop * r._density) : -1)} | {_frames / Math.Max(.01, now - _told):0.0} fps, ms {_ms[0] / _frames:0.0} + {_ms[3] / _frames:0.0} + {_ms[1] / _frames:0.0} + {_ms[2] / _frames:0.0}"));
            _told = now; _frames = 0; Array.Clear(_ms);
        }
    }

    /// <summary>The see-through window behind the cats.</summary>
    sealed class Background(Context c, CatWorld w) : View(c)
    {
        Scene? _scene;
        float _density = 1;
        /// <summary>The top of this window on the screen, and the lower edge of the status bar, where the lights hang.</summary>
        public int Top0, Lights0;
        /// <summary>What to draw, and the ground line when the snow below it is wanted as well (0 = it is not), or only a soft end of it.</summary>
        public Layers What;
        public bool Fairy, Ends;
        public double Floor, From;
        /// <summary>See <see cref="Scene.Still"/> and <see cref="Scene.Clear"/>.</summary>
        public bool Still;
        public double Clear = 1;

        public void Use(float density) { _scene?.Dispose(); _scene = new Scene(density); _density = density; }

        protected override void OnDraw(Canvas canvas)
        {
            if (_scene is null) return;
            _scene.Begin();
            (_scene.Still, _scene.Clear) = (Still, Clear);
            canvas.Translate(0, -Top0);
            double wide = Width / (double)_density;
            if (Fairy) _scene.Lights(canvas, w, wide, Lights0 / (double)_density);
            if (Floor > 0) _scene.Body(canvas, w, wide, Floor, (Top0 + Height) / (double)_density, Ends);
            _scene.Look(canvas, From, wide);
            _scene.Back(canvas, w, What);
            _scene.Front(canvas, w, wide);
        }

        public void Close() { _scene?.Dispose(); _scene = null; }
    }
}
