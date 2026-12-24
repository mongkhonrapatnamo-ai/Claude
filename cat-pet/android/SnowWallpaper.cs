using Android.App;
using Android.Content;
using Android.Graphics;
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
        readonly Paint _blocks = new() { FilterBitmap = false }, _smooth = new(PaintFlags.FilterBitmap), _sky = new();
        readonly Frost _frost = new();
        /// <summary>The snow on the icons of every page, side by side. No cats here, so it keeps its shape while the pages move.</summary>
        readonly CatWorld _caps = new() { ReducedMotion = true };
        /// <summary>The cats' world while none are out on the screen, and how it lies on it.</summary>
        CatWorld? _own;
        HomeWorld? _ownAt;
        Scene? _scene;
        Bitmap? _pic, _ice;
        (bool Own, int Version) _picFor = (false, -1);
        int _iceSeen = -1, _width, _height;
        float _density;
        ScreenSize _screen;
        double _floor, _last, _asked, _capsAt;
        bool _running, _gone, _ownReady, _stale = true, _locked;
        HomeButton? _button;

        /// <summary>It can be seen now, as the phone's wallpaper (not in the system's page that offers it).</summary>
        public bool Showing => _running && !IsPreview;
        /// <summary>It is there for the home screen, not only for the lock screen.</summary>
        public bool ForHome => !OperatingSystem.IsAndroidVersionAtLeast(34) || ((int)WallpaperFlags & 1) != 0;

        public SnowPaper(SnowWallpaper of) : base(of)
        {
            _ctx = of;
            _o = Home.Options(of);
            _guard = of.GetSystemService(Context.KeyguardService).JavaCast<KeyguardManager>();
        }

        public override void OnCreate(ISurfaceHolder? holder)
        {
            base.OnCreate(holder);
            SetTouchEventsEnabled(true);
            Home.Changed += Changed;
            Launcher.Stroked += Stroked;
            if (IsPreview) return;
#pragma warning disable CA1422                          // no longer for apps to send; the system still does
            var on = new IntentFilter(Intent.ActionCloseSystemDialogs);
#pragma warning restore CA1422
            _button = new HomeButton();
            if (OperatingSystem.IsAndroidVersionAtLeast(33)) _ctx.RegisterReceiver(_button, on, ReceiverFlags.Exported); else _ctx.RegisterReceiver(_button, on);
        }

        public override void OnDestroy()
        {
            _gone = true; _running = false;
            Home.Changed -= Changed;
            Launcher.Stroked -= Stroked;
            if (Launcher.Paper == this) Launcher.Paper = null;
            if (_button is not null) _ctx.UnregisterReceiver(_button);
            _scene?.Dispose(); _scene = null;
            _pic?.Recycle(); _pic = null;
            _ice?.Recycle(); _ice = null;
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
                    case "recentapps": Launcher.Cover(20); break;
                }
            }
        }

        // ------------------------------------------------------------------ seen or not

        public override void OnVisibilityChanged(bool visible)
        {
            base.OnVisibilityChanged(visible);
            if (visible) Go(); else _running = false;
            if (!IsPreview && visible) Launcher.Shown(homeKey: false);
            if (visible) Launcher.Cats?.Resume();
        }

        public override void OnSurfaceChanged(ISurfaceHolder? holder, Format format, int width, int height)
        {
            base.OnSurfaceChanged(holder, format, width, height);
            (_width, _height) = (width, height);
            float density = _ctx.Resources!.DisplayMetrics!.Density;
            if (density != _density || _scene is null) { _scene?.Dispose(); _scene = new Scene(_density = density); _picFor = (false, -1); }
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
        public void Again() { if (IsVisible) { Go(); Draw(); } }

        void Go()
        {
            if (!IsPreview) Launcher.Paper = this;
            if (_running || _gone || _width == 0) return;
            _running = true; _last = 0; _asked = 0;
            Choreographer.Instance!.PostFrameCallback(this);
        }

        [System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
        public override void OnZoomChanged(float zoom) { base.OnZoomChanged(zoom); if (!IsPreview && !_locked) Launcher.Zoom(zoom); }

        public override void OnOffsetsChanged(float x, float y, float stepX, float stepY, int pixelsX, int pixelsY)
        {
            base.OnOffsetsChanged(x, y, stepX, stepY, pixelsX, pixelsY);
            if (Check.On) Log.Verbose("Mewander", FormattableString.Invariant($"offsets {x:0.00} step {stepX:0.00}"));
            if (IsPreview || _density == 0) return;
            Launcher.Scrolled(x, stepX, _width / (double)_density);
            if (Launcher.Told <= _o.Pages.Count) return;
            while (Launcher.Told > _o.Pages.Count) _o.Pages.Add([]);
            Home.Save(_ctx);
        }

        public override WallpaperColors? OnComputeColors()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(27)) return null;
            // From these the phone chooses black or white for its clock and the names of the apps.
            Load();
            return _pic is null ? base.OnComputeColors() : WallpaperColors.FromBitmap(_pic);
        }

        // ------------------------------------------------------------------ fingers

        public override void OnTouchEvent(MotionEvent? e)
        {
            base.OnTouchEvent(e);
            if (e is null || _density == 0) return;
            double x = e.GetX() / _density, y = e.GetY() / _density, t = e.EventTime / 1000.0;
            if (Check.On) Log.Verbose("Mewander", FormattableString.Invariant($"finger {e.ActionMasked} {x:0},{y:0} page {Launcher.Page} slide {Launcher.Slide:0} covered {Launcher.Covered} open {Launcher.Open}"));
            if (_locked || IsPreview)
            {
                // Only some phones hand on the touches on the lock screen. Then the ice can be wiped off.
                if (e.ActionMasked == MotionEventActions.Move) _frost.Wipe(_wipeX, _wipeY, x, y, 15);
                (_wipeX, _wipeY) = (x, y);
                return;
            }
            if (Launcher.Touch(e.ActionMasked, x, y, t, _width / (double)_density, _o) && Launcher.Cats is null && _own is { } w && w.HitTest(x += _ownAt!.View, y) is not null)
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
            double shift = Launcher.View(_width / (double)_density);
            Launcher.Sweep(_caps, shift, x0, y0, x1, y1, along);
            // The lowest row lies on the first page there.
            if (y0 > _height / _density * .8) _caps.Snow.Brush(x0, y0, x1, y1);
            if (Launcher.Cats is null && _own is { } w) Launcher.Sweep(w, shift, x0, y0, x1, y1, along);
        }

        // ------------------------------------------------------------------ the picture

        CatWorld? World => Launcher.Cats is { Ready: true } r ? r.World : _ownReady ? _own : null;

        /// <summary>Takes over changed options and a changed screen.</summary>
        void Arrange()
        {
            double wide = _width / (double)_density, high = _height / (double)_density;
            double floor = Launcher.Cats is { Ready: true, Floor: > 0 } r ? r.Floor : (_screen.Height - _screen.Navigation) / (double)_density - _o.Lift;
            if (!_stale && Math.Abs(floor - _floor) < .5) return;
            bool moved = Math.Abs(floor - _floor) >= .5 || _frost.Columns != (int)Math.Ceiling(wide / Frost.Block);
            _floor = floor;
            if (moved) { bool was = _frost.Any; _frost.SetScreen(wide, floor, _screen.Status / (double)_density); if (!was && _o.Ice) _frost.Lay(); }
            _frost.On = _o.Ice;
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
            var want = (Own: _o.OwnPicture && System.IO.File.Exists(Backdrop.File(_ctx)), Backdrop.Version);
            if (want == _picFor && _pic is not null) return;
            var old = _pic;
            _pic = (want.Own ? BitmapFactory.DecodeFile(Backdrop.File(_ctx)) : null)
                ?? BitmapFactory.DecodeResource(_ctx.Resources, Resource.Drawable.winter_night, new BitmapFactory.Options { InScaled = false });
            _picFor = want;
            old?.Recycle();
            if (_scene is not null) _scene.Bright = want.Own && _pic is not null && Backdrop.Light(_pic) > .6;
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
            _ownAt!.Show(_locked ? Place.Locked : Place.Home, _o.Pages.Count, IsPreview ? 0 : Launcher.View(wide), _o.OnIcons && _height > _width && (IsPreview || Launcher.Open),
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
                _locked = _guard?.IsKeyguardLocked == true;
                // The loop of the cats stops now and then; here they are seen.
                Launcher.Cats?.Resume();
            }
            if (!IsPreview && !_locked) Launcher.Step();
            Arrange();
            if (Launcher.Cats is { } r) { r.Follow(); if (_own is not null) { _own = null; _ownAt = null; _ownReady = false; } }
            else if (_own is null) Wake();
            else if (_ownReady)
            {
                PutOwn();
                _own.Step(dt);
                _own.DrainEvents();
            }
            // Ice and wiped snow grow slowly.
            if ((_capsAt += dt) > .1) { _caps.Step(Math.Min(_capsAt, .1)); _frost.Step(_capsAt); _capsAt = 0; }
            Draw();
            if (Check.On) Picture(now);
            bool quick = Launcher.Slide != 0 || (Launcher.Cats is null && _own is { SuggestedFps: >= 60 });
            if (quick && Launcher.Slide != 0) Choreographer.Instance!.PostFrameCallback(this);
            else Choreographer.Instance!.PostFrameCallbackDelayed(this, quick ? 24 : 32);
        }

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
            Canvas? c = null;
            // While the user marks the icons it is only a background for a moment.
            var look = IsPreview || _locked ? Launcher.Look.All : Launcher.Want;
            try
            {
                c = surface.LockHardwareCanvas();
                if (c is null) return;
                if (look == Launcher.Look.All) Paint(c);
                else if (look == Launcher.Look.Bare) Sky(c);
                else c.DrawColor(look == Launcher.Look.Dark ? Color.Rgb(20, 30, 60) : Color.Rgb(120, 160, 200));
            }
            catch (Java.Lang.Exception e) when (e is Java.Lang.IllegalStateException or Java.Lang.IllegalArgumentException) { }
            finally
            {
                try { if (c is not null) { surface.UnlockCanvasAndPost(c); if (!IsPreview) Launcher.Painted = look; } }
                catch (Java.Lang.Exception) { _running = false; }
            }
        }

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

        void Sky(Canvas c)
        {
            if (_pic is null) { c.DrawColor(Color.Rgb(24, 36, 74)); return; }
            if (_picFor.Own)
            {
                float k = Math.Max(_width / (float)_pic.Width, _height / (float)_pic.Height), w = _pic.Width * k, h = _pic.Height * k;
                c.DrawBitmap(_pic, null, new RectF((_width - w) / 2, (_height - h) / 2, (_width + w) / 2, (_height + h) / 2), _smooth);
                return;
            }
            // The winter night: its own ground line comes to the ground.
            const int Under = 32;
            float floor = (float)_floor * _density, above = _pic.Height - Under, z = Math.Max(_width / (float)_pic.Width, floor / above), left = (_width - _pic.Width * z) / 2;
            c.DrawBitmap(_pic, null, new RectF(left, floor - above * z, left + _pic.Width * z, floor + Under * z), _blocks);
            if (floor + Under * z < _height) { _sky.Color = Color.Rgb(122, 150, 201); c.DrawRect(0, floor + Under * z, _width, _height, _sky); }
        }

        /// <summary>The snow on the icons, each page where a finger has moved it. The lowest row stays.</summary>
        void Caps(Canvas c, double wide)
        {
            int page = IsPreview ? 0 : Launcher.Page; double slide = IsPreview ? 0 : Launcher.Slide;
            _scene!.Caps(c, _caps, b => b.Id.StartsWith("dock") ? 0 : slide - page * wide, wide);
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
