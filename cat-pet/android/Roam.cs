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
    float _density;
    /// <summary>The screen in its own pixels, what the navigation bar takes of it at the bottom and at the sides, and the height of the keyboard.</summary>
    int _screenW, _screenH, _nav, _left, _right, _keys;
    double _floor, _floorTo, _last, _backTop;
    bool _running, _awake = true, _ready, _backOn, _closed, _statusSeen, _fullScreen;
    double _shrinkAt;
    readonly Report? _report = Log.IsLoggable("Mewander", LogPriority.Debug) ? new Report() : null;

    public Roam(Context c, Options o)
    {
        _o = o;
        // A context made for this kind of window knows the right screen.
        _ctx = OperatingSystem.IsAndroidVersionAtLeast(30)
            ? c.CreateDisplayContext(c.GetSystemService(Context.DisplayService).JavaCast<Android.Hardware.Display.DisplayManager>()!.GetDisplay(Display.DefaultDisplay)!)!
                .CreateWindowContext((int)WindowManagerTypes.ApplicationOverlay, null)
            : c;
        _wm = _ctx.GetSystemService(Context.WindowService).JavaCast<IWindowManager>()!;
        _voice = new Voice(_ctx);
        _back = new Background(_ctx, _w, o);
        // Android lets touches through to the app below only when the window over it is see-through enough.
        _backAt = OnTop.Params(1, 1, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchable);
        _backAt.Alpha = OperatingSystem.IsAndroidVersionAtLeast(31)
            ? Math.Min(1, _ctx.GetSystemService(Context.InputService).JavaCast<InputManager>()?.MaximumObscuringOpacityForTouch ?? .8f) : .92f;
        _backAt.Title = "Mewander background";
        _probe = new Probe(_ctx, this);
    }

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
        _o.Width = _screenW / _density;
        _o.Apply(_w);
        SetFloor();
        Resume();
    }

    public void Feed() { if (_ready) _w.Feed(); Resume(); }
    public void Call() { if (!_ready) return; _w.SetCursor(_w.Cats[0].X < _o.Width / 2 ? _o.Width * .75 : _o.Width * .25, _floor - 60); _w.Call(); _w.SetCursor(0, 0, present: false); Resume(); }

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
            foreach (var s in _sprites.Values) s.Close();
            _sprites.Clear();
            _o.Width = _screenW / _density;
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
        if (_floor == 0) PutFloor(_floorTo);
    }

    void PutFloor(double y)
    {
        _floor = y;
        _w.SetScreens([new ScreenArea(0, new RectD(0, 0, _screenW / _density, _screenH / _density), new RectD(_left / _density, 0, (_screenW - _right) / _density, y))]);
    }

    bool Hidden => _fullScreen && _o.HideInFullScreen;

    // ------------------------------------------------------------------ the loop

    /// <summary>The screen went off or on: nothing runs while it is off.</summary>
    public void Awake(bool on)
    {
        _awake = on;
        if (on) Resume();
    }

    void Resume()
    {
        if (_running || _closed || !_ready || !_awake) return;
        if (Hidden) { HideAll(); return; }
        _running = true;
        _last = 0;
        Choreographer.Instance!.PostFrameCallback(this);
    }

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
        if (Math.Abs(_floorTo - _floor) > .5) PutFloor(_floor + (_floorTo - _floor) * Math.Min(1, dt * 14));
        else if (_floor != _floorTo) PutFloor(_floorTo);
        _report?.Begin();
        _w.Step(dt);
        _voice.Play(_w.DrainEvents(), _o, _w.IsPurring);
        _report?.Lap(0);
        ShowSprites();
        _report?.Lap(1);
        ShowBackground(now);
        _report?.Lap(2);
        _report?.Write(this, now);
        int want = _w.SuggestedFps, fps = want >= 60 ? (_o.Smooth ? 60 : 30) : _o.Smooth ? 20 : 12;
        // Falling flakes and floating letters are drawn at the same pace.
        if (fps < 24 && (_w.Particles.Count > 0 || Flakes)) fps = 24;
        float vsync = 1000 / Math.Max(30, _probe.Display?.RefreshRate ?? 60);
        Choreographer.Instance!.PostFrameCallbackDelayed(this, Math.Max(0, (long)(1000.0 / fps - vsync / 2)));
    }

    bool Flakes => _o.FallingSnow && _w.Snow.Flakes.Count > 0;

    void ShowSprites()
    {
        var gone = _sprites.Keys.Where(k => k is Cat c ? !_w.Cats.Contains(c) : !_w.Toys.Contains((Toy)k)).ToArray();
        foreach (var k in gone) { _sprites[k].Close(); _sprites.Remove(k); }
        foreach (var t in _w.Toys)
        {
            var win = Window(t);
            // Drawn again only while it rolls.
            var look = (t.R, t.Look, t.Angle, t.Facing, t.Vx);
            if (!look.Equals(win.Kept.Look)) win.Kept = (look, Sprites.Toy(t, _density), win.Kept.Version + 1);
            var s = win.Kept.Picture;
            var (x, y) = s.DevicePosition(t.X, t.Y, _density);
            win.Show(s.Pixels, s.Width, s.Height, (0, 0, s.Width - 1, s.Height - 1), 0, 0, x, y, 1, t.Kind, win.Kept.Version);
        }
        foreach (var c in _w.Cats)
        {
            double scale = Scene.Detail(c, _w, _density);
            _report?.Lap(1);
            var f = Scene.Frame(c, _w, scale);
            _report?.Lap(3);
            var win = Window(c);
            if (c.IsHidden) { win.Hide(); continue; }
            win.Show(f.Pixels, f.Width, f.Height, f.Content, f.AnchorX, f.AnchorY, f.WorldX * _density, f.WorldY * _density, (float)(_density / scale), (c.State, c.Facing), f.Version);
        }
    }

    SpriteWindow Window(object of)
    {
        if (_sprites.TryGetValue(of, out var s)) return s;
        return _sprites[of] = new SpriteWindow(_ctx, _wm, _density, Touch);
    }

    void Touch(PointerAction action, double x, double y, double time)
    {
        _voice.Finger = action is PointerAction.Down or PointerAction.Move;
        _w.Pointer(action, x, y, isTouch: true, time);
        Resume();
    }

    void ShowBackground(double now)
    {
        double reach = Flakes || _o is { Christmas: true, Lights: true } ? _screenH / (double)_density : Scene.Reach(_w, _floor);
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

    void HideAll()
    {
        foreach (var s in _sprites.Values) s.Hide();
        _back.Visibility = ViewStates.Gone;
        _voice.Quiet();
    }

    public void Close()
    {
        _closed = true;
        foreach (var s in _sprites.Values) s.Close();
        _sprites.Clear();
        if (_backOn) _wm.RemoveViewImmediate(_back);
        if (_probe.IsAttachedToWindow) _wm.RemoveViewImmediate(_probe);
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
            Log.Debug("Mewander", FormattableString.Invariant($"{cats} | toys {string.Join(' ', r._w.Toys.Select(t => $"{(int)(t.X * r._density)},{(int)(t.Y * r._density)}"))} | floor {(int)(r._floor * r._density)} keys {r._keys} full {r._fullScreen} back {(r._backOn && r._back.Visibility == ViewStates.Visible ? (int)(r._backTop * r._density) : -1)} | {_frames / Math.Max(.01, now - _told):0.0} fps, ms {_ms[0] / _frames:0.0} + {_ms[3] / _frames:0.0} + {_ms[1] / _frames:0.0} + {_ms[2] / _frames:0.0}"));
            _told = now; _frames = 0; Array.Clear(_ms);
        }
    }

    /// <summary>The see-through window behind the cats.</summary>
    sealed class Background(Context c, CatWorld w, Options o) : View(c)
    {
        Scene? _scene;
        float _density = 1;
        /// <summary>The top of this window on the screen, and the lower edge of the status bar, where the lights hang.</summary>
        public int Top0, Lights0;

        public void Use(float density) { _scene?.Dispose(); _scene = new Scene(density); _density = density; }

        protected override void OnDraw(Canvas canvas)
        {
            if (_scene is null) return;
            _scene.Begin();
            canvas.Translate(0, -Top0);
            if (o is { Christmas: true, Lights: true }) _scene.Lights(canvas, w, canvas.Width / (double)_density, Lights0 / (double)_density);
            _scene.Back(canvas, w, o.FallingSnow);
            _scene.Front(canvas, w, canvas.Width / _density);
        }

        public void Close() { _scene?.Dispose(); _scene = null; }
    }
}
