using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Service.Wallpaper;
using Android.Util;
using Android.Views;
using CatPet.Engine;
using Paint = Android.Graphics.Paint;
using Surface = CatPet.Engine.Surface;

namespace Mewander;

/// <summary>The live wallpaper, for the home screen and the lock screen.</summary>
[Service(Name = "app.mewander.cat.SnowWallpaper")]         // the rest is in AndroidManifest.xml
public sealed class SnowWallpaper : WallpaperService
{
    public override Engine OnCreateEngine() => new SnowPaper(this);

    /// <summary>Opens the system's page that shows the wallpaper and offers to set it. Android lets no app set one by itself.</summary>
    public static bool Offer(Activity from)
    {
        var ours = new Intent(WallpaperManager.ActionChangeLiveWallpaper).PutExtra(WallpaperManager.ExtraLiveWallpaperComponent, new ComponentName(from, "app.mewander.cat.SnowWallpaper"));
        foreach (var i in new[] { ours, new Intent(WallpaperManager.ActionLiveWallpaperChooser) })
            try { from.StartActivity(i); return true; }
            catch (ActivityNotFoundException) { }
        return false;
    }

    /// <summary>Whether it is the wallpaper of the home screen, and of the lock screen, now. From Android 14 on each may have its own.</summary>
    public static (bool Home, bool Lock) IsSet(Context c)
    {
        try
        {
            var wm = WallpaperManager.GetInstance(c);
            if (!OperatingSystem.IsAndroidVersionAtLeast(34)) return wm?.WallpaperInfo?.PackageName == c.PackageName ? (true, true) : (false, false);
            bool home = wm?.GetWallpaperInfo(WallpaperManagerFlags.System)?.PackageName == c.PackageName;
            // Without one of its own the lock screen shows that of the home screen.
            return (home, wm?.GetWallpaperId(WallpaperManagerFlags.Lock) is < 0 ? home : wm?.GetWallpaperInfo(WallpaperManagerFlags.Lock)?.PackageName == c.PackageName);
        }
        catch (Java.Lang.Exception) { return (false, false); }
    }

    /// <summary>
    /// Draws the winter behind the icons: the picture, falling snow, what stands on the ground, and the snow on the icons, which moves with
    /// them when the page is turned. While the cats are out it shows their world. When they are not, or the phone is locked, the cats
    /// themselves are drawn here as well.
    /// </summary>
    internal sealed class SnowPaper : App.Mewander.Cat.PaperEngine, Choreographer.IFrameCallback
    {
        readonly Context _ctx;
        readonly Options _o;
        readonly KeyguardManager? _guard;
        readonly PowerManager? _power;
        readonly Paint _blocks = new() { FilterBitmap = false }, _smooth = new(PaintFlags.FilterBitmap), _sky = new();
        readonly Frost _frost = new();
        /// <summary>The snow on the icons of every page, side by side. No cats here, so it keeps its shape while the pages move.</summary>
        readonly CatWorld _caps = new() { ReducedMotion = true };
        /// <summary>The cats' world while none are out on the screen, and how it lies on it.</summary>
        CatWorld? _own;
        HomeWorld? _ownAt;
        Scene? _scene;
        Bitmap? _pic, _ice;
        (string Back, int Version) _picFor = ("", -1);
        /// <summary>The harbour town, when it is what is behind the icons; and how bright it was when the phone was told its colours last.</summary>
        Harbour? _town;
        double _told = -1;
        int _iceSeen = -1, _width, _height;
        float _density;
        ScreenSize _screen;
        double _floor, _last, _asked, _capsAt, _hertz = 60;
        bool _running, _gone, _ownReady, _stale = true, _locked, _fast, _due;
        HomeButton? _button;
        /// <summary>Draws a picture as soon as the finger's last move has been taken in.</summary>
        readonly Handler _soon = new(Looper.MainLooper!);
        readonly Java.Lang.Runnable _picture;

        /// <summary>It can be seen now, as the phone's wallpaper (not in the system's page that offers it).</summary>
        public bool Showing => _running && !IsPreview;
        /// <summary>It is there for the home screen, not only for the lock screen.</summary>
        public bool ForHome => !OperatingSystem.IsAndroidVersionAtLeast(34) || ((int)WallpaperFlags & 1) != 0;

        public SnowPaper(SnowWallpaper of) : base(of)
        {
            _ctx = of;
            _o = Home.Options(of);
            _guard = of.GetSystemService(Context.KeyguardService).JavaCast<KeyguardManager>();
            _power = of.GetSystemService(Context.PowerService).JavaCast<PowerManager>();
            _picture = new Java.Lang.Runnable(() =>
            {
                _due = false;
                if (!_running || _gone) return;
                PutView();
                Draw();
            });
        }

        public override void OnCreate(ISurfaceHolder? holder)
        {
            base.OnCreate(holder);
            SetTouchEventsEnabled(true);
            Home.Changed += Changed;
            Launcher.Stroked += Stroked;
            if (IsPreview) return;
            Launcher.Recall(_ctx);
#pragma warning disable CA1422                          // no longer for apps to send; the system still does
            var on = new IntentFilter(Intent.ActionCloseSystemDialogs);
#pragma warning restore CA1422
            _button = new HomeButton();
            if (OperatingSystem.IsAndroidVersionAtLeast(33)) _ctx.RegisterReceiver(_button, on, ReceiverFlags.Exported); else _ctx.RegisterReceiver(_button, on);
        }

        public override void OnDestroy()
        {
            _gone = true; _running = false;
            _soon.RemoveCallbacks(_picture);
            Home.Changed -= Changed;
            Launcher.Stroked -= Stroked;
            if (Launcher.Paper == this) Launcher.Paper = null;
            if (_button is not null) _ctx.UnregisterReceiver(_button);
            _scene?.Dispose(); _scene = null;
            _pic?.Recycle(); _pic = null;
            _ice?.Recycle(); _ice = null;
            _town?.Close(); _town = null;
            base.OnDestroy();
        }

        /// <summary>The system tells every app when it closes its own menus, and why: the home button is one reason, the list of open apps another.</summary>
        sealed class HomeButton : BroadcastReceiver
        {
            public override void OnReceive(Context? context, Intent? intent)
            {
                switch (intent?.GetStringExtra("reason"))
                {
                    case "homekey": Launcher.Shown(homeKey: true); break;
                    case "recentapps": Diary.Note("recents"); Launcher.Cover(20); break;
                }
            }
        }

        // ------------------------------------------------------------------ seen or not

        public override void OnVisibilityChanged(bool visible)
        {
            base.OnVisibilityChanged(visible);
            if (visible) Go(); else _running = false;
            if (!IsPreview && ForHome)
            {
                if (visible) Launcher.Shown(homeKey: false);
                // Not when the screen was only switched off.
                else if (!_locked && _power?.IsInteractive != false) Launcher.Gone(_o);
            }
            if (visible) Launcher.Cats?.Resume();
        }

        public override void OnSurfaceChanged(ISurfaceHolder? holder, Format format, int width, int height)
        {
            base.OnSurfaceChanged(holder, format, width, height);
            (_width, _height) = (width, height);
            float density = _ctx.Resources!.DisplayMetrics!.Density;
            if (density != _density || _scene is null) { _scene?.Dispose(); _scene = new Scene(_density = density); _picFor = ("", -1); }
            var at = OperatingSystem.IsAndroidVersionAtLeast(29) ? DisplayContext ?? _ctx : _ctx;
            try { _screen = ScreenSize.Of(at, at.GetSystemService(Context.WindowService).JavaCast<IWindowManager>()!); }
            catch (Java.Lang.Exception) { _screen = new(width, height, 0, 0, (int)(48 * density), (int)(28 * density)); }
            _stale = true;
            if (IsVisible) { Go(); Draw(); }
        }

        public override void OnSurfaceRedrawNeeded(ISurfaceHolder? holder) { base.OnSurfaceRedrawNeeded(holder); Draw(); }
        public override void OnSurfaceDestroyed(ISurfaceHolder? holder) { _running = false; base.OnSurfaceDestroyed(holder); }

        void Changed() { _stale = true; if (IsVisible) Go(); }

        /// <summary>Paints at once, as something else is to be seen now.</summary>
        public void Again() { if (IsVisible) { Go(); Draw(); Hurry(); } }

        void Go()
        {
            if (!IsPreview) Launcher.Paper = this;
            if (_running || _gone || _width == 0) return;
            _running = true; _last = 0; _asked = 0; _fast = true;
            Choreographer.Instance!.RemoveFrameCallback(this);
            Choreographer.Instance.PostFrameCallback(this);
        }

        /// <summary>A finger has come down, or the pages begin to move: from now on a picture for every one the screen shows.</summary>
        public void Hurry()
        {
            if (!_running || _fast) return;
            _fast = true;
            Choreographer.Instance!.RemoveFrameCallback(this);
            Choreographer.Instance.PostFrameCallback(this);
        }

        [System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
        public override void OnZoomChanged(float zoom) { base.OnZoomChanged(zoom); if (!IsPreview && !_locked) Launcher.Zoom(zoom); }

        public override void OnOffsetsChanged(float x, float y, float stepX, float stepY, int pixelsX, int pixelsY)
        {
            base.OnOffsetsChanged(x, y, stepX, stepY, pixelsX, pixelsY);
            if (IsPreview || _density == 0) return;
            Launcher.Scrolled(x, stepX);
            if (Launcher.Told <= _o.Pages.Count) return;
            while (Launcher.Told > _o.Pages.Count) _o.Pages.Add([]);
            Home.Save(_ctx);
        }

        public override Bundle? OnCommand(string? action, int x, int y, int z, Bundle? extras, bool resultRequested)
        {
            if (!IsPreview && !_locked && _density > 0)
            {
                Diary.Note(action ?? "command", x / _density, y / _density);
                // The home screen itself says that it was tapped where nothing stands.
                if (action == WallpaperManager.CommandTap) Launcher.Nothing(x / (double)_density, y / (double)_density);
                else if (action == WallpaperManager.CommandDrop) Launcher.Arranged = Launcher.Now;
            }
            return base.OnCommand(action, x, y, z, extras, resultRequested);
        }

        public override WallpaperColors? OnComputeColors()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(27)) return null;
            // From these the phone chooses black or white for its clock and the names of the apps.
            Load();
            return (_town?.Pic ?? _pic) is { } pic ? WallpaperColors.FromBitmap(pic) : base.OnComputeColors();
        }

        // ------------------------------------------------------------------ fingers

        public override void OnTouchEvent(MotionEvent? e)
        {
            base.OnTouchEvent(e);
            if (e is null || _density == 0) return;
            double x = e.GetX() / _density, y = e.GetY() / _density, t = e.EventTime / 1000.0;
            if (_locked || IsPreview)
            {
                // Only some phones hand on the touches on the lock screen. Then the ice can be wiped off.
                if (e.ActionMasked == MotionEventActions.Move) _frost.Wipe(_wipeX, _wipeY, x, y, 15);
                (_wipeX, _wipeY) = (x, y);
                return;
            }
            bool tap = Launcher.Touch(e, _density, _width / (double)_density, _o);
            if (Launcher.Busy) { Hurry(); Launcher.Cats?.Hurry(); }
            if (tap && Launcher.Cats is null && _own is { } w && w.HitTest(x += _ownAt!.View, y) is not null)
            {
                // A tap on a cat in the wallpaper. More than a tap would move the pages under it.
                w.Pointer(PointerAction.Down, x, y, true, t); w.Pointer(PointerAction.Up, x, y, true, t + .05);
            }
        }
        double _wipeX, _wipeY;

        void Stroked(double x0, double y0, double x1, double y1, double along)
        {
            if (!Showing || _locked) return;
            _frost.Wipe(x0, y0, x1, y1, 13);
            if (!_o.PlaySnow) return;
            double shift = View;
            Launcher.Sweep(_caps, shift, x0, y0, x1, y1, along);
            // The lowest row lies on the first page there.
            if (y0 > _height / _density * .8) _caps.Snow.Brush(x0, y0, x1, y1);
            if (Launcher.Cats is null && _own is { } w) Launcher.Sweep(w, shift, x0, y0, x1, y1, along);
        }

        // ------------------------------------------------------------------ the picture

        CatWorld? World => Launcher.Cats is { Ready: true } r ? r.World : _ownReady ? _own : null;

        /// <summary>The left edge of the screen in the row of pages.</summary>
        double View => IsPreview ? 0 : Launcher.View(_width / (double)_density);

        /// <summary>The cats' world goes with the pages.</summary>
        void PutView()
        {
            // The graphics chip needs a moment as well.
            if (!IsPreview) Launcher.Ready(Java.Lang.JavaSystem.NanoTime() / 1e9 - _last + _takes + .0025);
            if (Launcher.Cats is { } r) r.Follow(); else if (_ownReady) PutOwn();
        }
        /// <summary>How long a picture takes to be drawn (seconds).</summary>
        double _takes = .004;

        /// <summary>Asks the system how much time it gives for a picture.</summary>
        [System.Runtime.Versioning.SupportedOSPlatform("android33.0")]
        sealed class Budget : Java.Lang.Object, Choreographer.IVsyncCallback
        {
            public static readonly Budget Ask = new();
            public void OnVsync(Choreographer.FrameData data)
            {
                double time = (data.PreferredFrameTimeline.DeadlineNanos - data.FrameTimeNanos) / 1e9;
                if (time is > .001 and < .1) Launcher.Budget = time;
            }
        }

        /// <summary>Takes over changed options and a changed screen.</summary>
        void Arrange()
        {
            double wide = _width / (double)_density, high = _height / (double)_density;
            double floor = Launcher.Cats is { Ready: true, Floor: > 0 } r ? r.Floor : (_screen.Height - _screen.Navigation) / (double)_density - _o.Lift;
            if (!_stale && Math.Abs(floor - _floor) < .5) return;
            bool moved = Math.Abs(floor - _floor) >= .5 || _frost.Columns != (int)Math.Ceiling(wide / Frost.Block);
            _floor = floor;
            if (moved) { bool was = _frost.Any; _frost.SetScreen(wide, floor, _screen.Status / (double)_density); if (!was && _o.Icy) _frost.Lay(); }
            _frost.On = _o.Icy;
            if (_stale)
            {
                _stale = false;
                int pages = _o.Pages.Count;
                _caps.Scale = Math.Clamp(_o.Size, .5, 2);
                _caps.Snow.On = _o.Snow; _caps.Snow.Style = _o.SoftSnow ? SnowStyle.Soft : SnowStyle.Pixel; _caps.Snow.Caps = SnowCaps.Behind; _caps.Snow.Settled = true;
                _caps.SetScreens([new ScreenArea(0, new RectD(0, 0, wide * pages, high), new RectD(0, 0, wide * pages, high))]);
                var (onPages, low) = _o.OnIcons && _height > _width ? Launcher.Icons(_o, pages, wide, high) : ([], []);
                _caps.SetSurfaces(onPages.Concat(low));
                _caps.Step(1 / 60.0);
                Load();
                // The cats start anew with what has been changed, their models read first.
                _own = null; _ownAt = null; _ownReady = false;
            }
        }

        void Load()
        {
            string back = _o.Back == Options.Own && !System.IO.File.Exists(Backdrop.File(_ctx)) ? Options.Winter : _o.Back;
            if (back == Options.Town)
            {
                if (_width == 0) return;
                int floor = Math.Max(_screen.Height - _screen.Navigation, _height / 2);
                if (_town is { } there && there.Fits(_width, floor)) return;
                there = _town!;
                _town = new Harbour(_width, floor);
                there?.Close();
                _pic?.Recycle(); _pic = null; _mean = null; _told = -1; _picFor = (back, -1);
                return;
            }
            if (_town is not null) { _town.Close(); _town = null; if (_scene is not null) _scene.Light = new(255, 255, 255); }
            var want = (back, Backdrop.Version);
            if (want == _picFor && _pic is not null) return;
            var old = _pic;
            _pic = (back == Options.Own ? BitmapFactory.DecodeFile(Backdrop.File(_ctx)) : null)
                ?? BitmapFactory.DecodeResource(_ctx.Resources, Resource.Drawable.winter_night, new BitmapFactory.Options { InScaled = false });
            _picFor = want; _mean = null;
            old?.Recycle();
            if (_scene is not null) _scene.Bright = back == Options.Own && _pic is not null && Backdrop.Light(_pic) > .6;
            if (OperatingSystem.IsAndroidVersionAtLeast(27)) NotifyColorsChanged();
        }

        /// <summary>The town goes on living, and the light in it falls on the cats and the snow as well.</summary>
        void Live(double now)
        {
            if (_town is not { } town || !town.Beat(now, DateTime.Now, _o.WeatherNow) || _scene is null) return;
            _scene.Light = town.Shade; _scene.Bright = town.Light > .6;
            if (Math.Abs(town.Light - _told) < .12) return;
            // The names of the apps are written in black or white according to this.
            _told = town.Light; _mean = null;
            if (OperatingSystem.IsAndroidVersionAtLeast(27)) NotifyColorsChanged();
        }

        /// <summary>Gets a world of its own going when no cats are out.</summary>
        async void Wake()
        {
            var w = _own = new CatWorld();
            try { await Models.Ready(_ctx, w, _o.Cats); }
            catch (Exception e) when (e is ModelPack.LoadException or System.IO.IOException or Java.IO.IOException) { Log.Warn("Mewander", e.Message); }
            if (_gone || _own != w) return;
            _ownAt = new HomeWorld(w, _o);
            PutOwn();
            _ownAt.Apply(dropIn: false);
            _ownReady = true;
        }

        void PutOwn()
        {
            double wide = _width / (double)_density;
            _ownAt!.Show(_locked ? Place.Locked : Place.Home, _o.Pages.Count, View, _o.OnIcons && _height > _width && (IsPreview || Launcher.Open),
                wide, _height / (double)_density, _screen.Status / (double)_density, _screen.Left / (double)_density, _screen.Right / (double)_density, _floor);
        }

        public void DoFrame(long nanos)
        {
            if (!_running || _gone) return;
            double now = nanos / 1e9, dt = _last == 0 ? 1 / 60.0 : Math.Clamp(now - _last, 0, .1);
            _last = now;
            if (now - _asked > .3 || now < _asked)
            {
                _asked = now;
                if (OperatingSystem.IsAndroidVersionAtLeast(30)) _hertz = DisplayContext?.Display?.RefreshRate ?? 60;
                if (OperatingSystem.IsAndroidVersionAtLeast(33) && Launcher.Busy) Choreographer.Instance!.PostVsyncCallback(Budget.Ask);
                bool was = _locked;
                _locked = _guard?.IsKeyguardLocked == true;
                if (was && !_locked && !IsPreview && ForHome) Launcher.Shown(homeKey: false);
                // The loop of the cats stops now and then; here they are seen.
                Launcher.Cats?.Resume();
            }
            bool busy = false, moving = false;
            if (!IsPreview && !_locked) { Launcher.Beat(now, _hertz); Launcher.Step(now); (busy, moving) = (Launcher.Busy, Launcher.Moving); }
            if (_scene is not null) _scene.Still = moving;
            if (!moving) { Diary.Rest(); if (!IsPreview && !_locked && ForHome) Launcher.Keep(_ctx); }
            if (Launcher.Arranged > 0 && now - Launcher.Arranged > .9 && now - Launcher.Touched > .9 && Launcher.AtRest && !_locked && !IsPreview) Nudge.Offer(_ctx, _o);
            Arrange();
            Live(now);
            if (Launcher.Cats is not null) _own = null;
            if (_own is null) { _ownAt = null; _ownReady = false; if (Launcher.Cats is null) Wake(); }
            PutView();
            // While the pages move they get all the time there is.
            if (_ownReady && ((_ownOwed += dt) > .03 || !moving)) { _own!.Step(Math.Min(_ownOwed, .1)); _own.DrainEvents(); _ownOwed = 0; }
            // Ice and wiped snow grow slowly.
            if ((_capsAt += dt) > .1 && !moving) { _caps.Step(.1); _frost.Step(Math.Min(_capsAt, 1)); _capsAt = 0; }
            // The system hands on the finger's moves after this has run. The picture waits for them: then it shows the icons where they are,
            // not where they were a moment ago.
            if (busy && Launcher.Held)
            {
                if (!_due)
                {
                    _due = true;
                    var m = Message.Obtain(_soon, _picture)!;
                    m.Asynchronous = true;
                    _soon.SendMessage(m);
                }
            }
            else Draw();
            if (Check.On) Picture(now);
            _fast = busy |= Turning;
            if (busy) Choreographer.Instance!.PostFrameCallback(this);
            else Choreographer.Instance!.PostFrameCallbackDelayed(this, Launcher.Cats is null && _own is { SuggestedFps: >= 60 } ? 24 : 32);
        }
        double _ownOwed;

        /// <summary>For <see cref="Check"/>: what is to be seen on the screen, without the icons, every few seconds.</summary>
        double _pictured;
        void Picture(double now)
        {
            if (now - _pictured < 4) return;
            _pictured = now;
            string name = IsPreview ? "preview" : _locked ? "locked" : "screen";
            Check.Save(_ctx, name, _width, _height, c => { Paint(c); if (!_locked && !IsPreview) Launcher.Cats?.Paint(c); });
            Log.Verbose("Mewander", FormattableString.Invariant($"{name} {_width}x{_height} floor {_floor:0} page {Launcher.Page} slide {Launcher.Slide:0} covered {Launcher.Covered} caps {_caps.Snow.Banks.Count} ice {_frost.Any} own cats {_own?.Cats.Count} flags {(OperatingSystem.IsAndroidVersionAtLeast(34) ? WallpaperFlags : 0)}"));
        }

        void Draw()
        {
            if (_scene is null || _gone || _width == 0 || SurfaceHolder?.Surface is not { IsValid: true } surface) return;
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            Canvas? c = null;
            // While the user marks the icons it is only a background for a moment.
            var look = IsPreview || _locked ? Launcher.Look.All : Launcher.Want;
            bool there = Turn(look);
            try
            {
                c = surface.LockHardwareCanvas();
                if (c is null) return;
                if (_veil < 1)
                {
                    if (_bare < 1) Paint(c);
                    if (_bare > 0) Sky(c, _bare);
                }
                if (_veil > 0) c.DrawColor(Color.Argb((int)Math.Round(_veil * 255), (int)_tint.R, (int)_tint.G, (int)_tint.B));
            }
            catch (Java.Lang.Exception e) when (e is Java.Lang.IllegalStateException or Java.Lang.IllegalArgumentException) { }
            finally
            {
                try { if (c is not null) { surface.UnlockCanvasAndPost(c); if (!IsPreview && there) Launcher.Painted = look; } }
                catch (Java.Lang.Exception) { _running = false; }
            }
            double took = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalSeconds;
            _takes += (Math.Min(took, .05) - _takes) * .15;
            if (_scene.Still) Diary.Picture(took * 1000);
        }

        /// <summary>
        /// What it shows while the user marks the icons: how much a plain colour covers it, which one, and how much of all but the picture is
        /// gone. It goes from one to the next softly, as if the picture took a breath.
        /// </summary>
        double _veil, _bare, _turnAt;
        Rgb _tint;
        Launcher.Look _look;
        (double Veil, double Bare, Rgb Tint) _was;
        const double Breath = .15;

        bool Turning => Launcher.Now - _turnAt < Breath + .1;

        /// <summary>One more step to a look. True = it is there.</summary>
        bool Turn(Launcher.Look to)
        {
            double now = Launcher.Now;
            bool plain = to is Launcher.Look.Dark or Launcher.Look.Light;
            if (to != _look)
            {
                (_look, _turnAt, _was) = (to, now, (_veil, _bare, _tint));
                // What is not to be seen may change at once.
                if (_veil <= 0) _was.Tint = Tint(to);
                if (_veil >= 1 && !plain) _was.Bare = to == Launcher.Look.Bare ? 1 : 0;
            }
            double k = Math.Clamp((now - _turnAt) / Breath, 0, 1), s = k * k * (3 - 2 * k);
            _veil = _was.Veil + ((plain ? 1 : 0) - _was.Veil) * s;
            if (!plain) _bare = _was.Bare + ((to == Launcher.Look.Bare ? 1 : 0) - _was.Bare) * s;
            if (plain) _tint = _was.Tint.Mix(Tint(to), s);
            return k >= 1;
        }

        /// <summary>The two plain colours are of the hue the picture has, one dark and one light.</summary>
        Rgb Tint(Launcher.Look look)
        {
            var m = _mean ??= (_town?.Pic ?? _pic) is { } pic ? Backdrop.Mean(pic) : new Rgb(60, 80, 130);
            double k = 255 / Math.Max(8, Math.Max(m.R, Math.Max(m.G, m.B)));
            var hue = new Rgb(Math.Min(255, m.R * k), Math.Min(255, m.G * k), Math.Min(255, m.B * k));
            if (look == Launcher.Look.Dark) return new Rgb(0, 0, 0).Mix(hue, .27);
            var pale = hue.Mix(new Rgb(255, 255, 255), .4);
            return new Rgb(pale.R * .76, pale.G * .76, pale.B * .76);
        }
        Rgb? _mean;

        void Paint(Canvas c)
        {
            double wide = _width / (double)_density, high = _height / (double)_density;
            Arrange();
            Sky(c);
            _scene!.Begin();
            var w = World;
            bool ownCats = _locked || Launcher.Cats is null;
            double view = Launcher.Cats is { Ready: true } r ? r.Left : _ownAt?.View ?? 0;
            if (w is not null)
            {
                if (_o is { Christmas: true, Lights: true }) _scene.Lights(c, w, wide, _screen.Status / (double)_density);
                c.Save();
                _scene.Look(c, view, wide);
                _scene.Back(c, w, Layers.Furniture | Layers.Ground | (_o.FallingSnow ? Layers.Flakes : 0) | (ownCats ? Layers.Bowl | Layers.Rolled : 0));
                c.Restore();
                // Over the lower edge of the furniture, which stands a little deep.
                _scene.Body(c, w, wide, _floor, high);
            }
            if (!_locked && _caps.Snow.Banks.Count > 0) Caps(c, wide);
            if (w is not null && ownCats)
            {
                c.Save();
                _scene.Look(c, view, wide);
                _scene.Toys(c, w);
                _scene.Cats(c, w);
                _scene.Front(c, w, wide);
                c.Restore();
            }
            Ice(c);
        }

        void Sky(Canvas c, double much = 1)
        {
            int alpha = (int)Math.Round(255 * much);
            if (_town is { } town) { Seaside(c, town, alpha); return; }
            if (_pic is null) { c.DrawColor(Color.Argb(alpha, 24, 36, 74)); return; }
            _smooth.Alpha = _blocks.Alpha = alpha;
            Sky(c, alpha);
            _smooth.Alpha = _blocks.Alpha = 255;
        }

        /// <summary>The town, its ground line where the cats walk.</summary>
        void Seaside(Canvas c, Harbour town, int alpha)
        {
            Color On(Color of) => Color.Argb(alpha, of.R, of.G, of.B);
            if (town.Pic is not { } now) { c.DrawColor(On(town.Top)); return; }
            float cell = town.Cell, top = MathF.Round((float)_floor * _density) - town.Ground * cell, end = top + now.Height * cell;
            _blocks.Alpha = alpha;
            c.DrawBitmap(now, null, new RectF(0, top, now.Width * cell, end), _blocks);
            _blocks.Alpha = 255;
            if (top > 0) { _sky.Color = On(town.Top); c.DrawRect(0, 0, _width, top, _sky); }
            if (end < _height) { _sky.Color = On(town.Foot); c.DrawRect(0, end, _width, _height, _sky); }
        }

        void Sky(Canvas c, int alpha)
        {
            if (_picFor.Back == Options.Own)
            {
                float k = Math.Max(_width / (float)_pic!.Width, _height / (float)_pic.Height), w = _pic.Width * k, h = _pic.Height * k;
                c.DrawBitmap(_pic, null, new RectF((_width - w) / 2, (_height - h) / 2, (_width + w) / 2, (_height + h) / 2), _smooth);
                return;
            }
            // The winter night: its own ground line comes to the ground.
            const int Under = 32;
            float floor = (float)_floor * _density, above = _pic!.Height - Under, z = Math.Max(_width / (float)_pic.Width, floor / above), left = (_width - _pic.Width * z) / 2;
            c.DrawBitmap(_pic, null, new RectF(left, floor - above * z, left + _pic.Width * z, floor + Under * z), _blocks);
            if (floor + Under * z < _height) { _sky.Color = Color.Argb(alpha, 122, 150, 201); c.DrawRect(0, floor + Under * z, _width, _height, _sky); }
        }

        /// <summary>The snow on the icons, each page where a finger has moved it. The lowest row stays.</summary>
        void Caps(Canvas c, double wide)
        {
            _scene!.Clear = IsPreview ? 1 : Launcher.Clear;
            _scene.Caps(c, _caps, View, wide);
        }

        void Ice(Canvas c)
        {
            if (!_frost.Any) return;
            if (_frost.Version != _iceSeen || _ice is null)
            {
                _iceSeen = _frost.Version;
                if (_ice is null || _ice.Width != _frost.Columns || _ice.Height != _frost.Rows) { _ice?.Recycle(); _ice = Pixels.New(_frost.Columns, _frost.Rows); }
                Pixels.Copy(_frost.Pixels, _frost.Columns, _frost.Rows, 0, 0, _ice);
            }
            float k = (float)Frost.Block * _density;
            c.DrawBitmap(_ice, null, new RectF(0, 0, _ice.Width * k, _ice.Height * k), _o.SoftSnow ? _smooth : _blocks);
        }
    }
}
