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

    /// <summary>Whether it is the phone's wallpaper now.</summary>
    public static bool IsSet(Context c)
    {
        try { return WallpaperManager.GetInstance(c)?.WallpaperInfo?.PackageName == c.PackageName; }
        catch (Java.Lang.Exception) { return false; }
    }

    /// <summary>
    /// Draws the winter behind the icons: the picture, falling snow, what stands on the ground, and the snow on the icons, which moves with
    /// them when the page is turned. While the cats are out it shows their world. When they are not, or the phone is locked, the cats
    /// themselves are drawn here as well. (It is inside the service because Java wants it so.)
    /// </summary>
    internal sealed class SnowPaper : WallpaperService.Engine, Choreographer.IFrameCallback
    {
        readonly Context _ctx;
        readonly Options _o;
        readonly KeyguardManager? _guard;
        readonly Paint _blocks = new() { FilterBitmap = false }, _smooth = new(PaintFlags.FilterBitmap), _sky = new();
        readonly Frost _frost = new();
        /// <summary>The snow on the icons of every page, side by side. No cats here, so it keeps its shape while the pages move.</summary>
        readonly CatWorld _caps = new() { ReducedMotion = true };
        /// <summary>The cats' world while none are out on the screen.</summary>
        CatWorld? _own;
        Scene? _scene;
        Bitmap? _pic, _ice;
        (bool Own, int Version) _picFor = (false, -1);
        int _iceSeen = -1, _width, _height;
        float _density;
        ScreenSize _screen;
        double _floor, _last, _asked, _capsAt;
        bool _running, _gone, _ownReady, _stale = true, _locked;
        int _ownPage = -2;
        double _ownFloor;
        HomeButton? _button;

        /// <summary>It can be seen now, as the phone's wallpaper (not in the system's page that offers it).</summary>
        public bool Showing => _running && !IsPreview;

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

        void Go()
        {
            if (!IsPreview) Launcher.Paper = this;
            if (_running || _gone || _width == 0) return;
            _running = true; _last = 0; _asked = 0;
            Choreographer.Instance!.PostFrameCallback(this);
        }

        [System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
        public override void OnZoomChanged(float zoom) { base.OnZoomChanged(zoom); if (!IsPreview && !_locked) Launcher.Zoom(zoom); }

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
            if (_locked || IsPreview)
            {
                // Only some phones hand on the touches on the lock screen. Then the ice can be wiped off.
                if (e.ActionMasked == MotionEventActions.Move) _frost.Wipe(_wipeX, _wipeY, x, y, 15);
                (_wipeX, _wipeY) = (x, y);
                return;
            }
            if (Launcher.Touch(e.ActionMasked, x, y, t, _width / (double)_density, _o) && Launcher.Cats is null && _own is { } w && w.HitTest(x, y) is not null)
            {
                // A tap on a cat in the wallpaper. More than a tap would move the pages under it.
                w.Pointer(PointerAction.Down, x, y, true, t); w.Pointer(PointerAction.Up, x, y, true, t + .05);
            }
        }
        double _wipeX, _wipeY;

        void Stroked(double x0, double y0, double x1, double y1)
        {
            if (!Showing || _locked) return;
            _frost.Wipe(x0, y0, x1, y1, 13);
            if (!_o.PlaySnow) return;
            double shift = Launcher.Page * _width / _density;
            _caps.Snow.Brush(x0 + shift, y0, x1 + shift, y1);
            if (Launcher.Cats is null) _own?.Snow.Brush(x0, y0, x1, y1);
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
                var all = new List<Surface>();
                // The lowest row is the same on every page.
                int low = Enumerable.Range(0, pages).FirstOrDefault(p => _o.Spots(p, wide).Any(s => Launcher.IsDock(s, high)));
                for (int p = 0; p < pages; p++) all.AddRange(Launcher.Surfaces(_o, p, wide, high, 4, p * wide, dock: p == low));
                _caps.SetSurfaces(_o.OnIcons && _height > _width ? all : []);
                _caps.Step(1 / 60.0);
                Load();
                // The cats start anew with what has been changed, their models read first.
                if (_ownReady) { _own = null; _ownReady = false; }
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
            _o.Width = _width / (double)_density;
            _ownFloor = 0;
            PutScreen(w);
            _o.Apply(w, dropIn: false);
            _ownReady = true; _ownPage = -2;
        }

        void PutScreen(CatWorld w)
        {
            if (_ownFloor == _floor) return;
            _ownFloor = _floor;
            double wide = _width / (double)_density;
            w.SetScreens([new ScreenArea(0, new RectD(0, 0, wide, _height / (double)_density), new RectD(_screen.Left / (double)_density, 0, wide - _screen.Right / (double)_density, _floor))]);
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
            if (Launcher.Cats is not null) { if (_own is not null) { _own = null; _ownReady = false; } }
            else if (_own is null) Wake();
            else if (_ownReady)
            {
                PutScreen(_own);
                int page = !_locked && _o.OnIcons && _height > _width && (IsPreview || Launcher.AtRest) ? IsPreview ? 0 : Launcher.Page : -1;
                if (page != _ownPage)
                {
                    _ownPage = page;
                    var spots = page < 0 ? [] : Launcher.Surfaces(_o, page, _width / (double)_density, _height / (double)_density, 3);
                    _own.Climbs = spots.Count > 0;
                    _own.SetSurfaces(spots);
                }
                _own.Step(dt);
                _own.DrainEvents();
            }
            // Ice and wiped snow grow slowly.
            if ((_capsAt += dt) > .1) { _caps.Step(Math.Min(_capsAt, .1)); _frost.Step(_capsAt); _capsAt = 0; }
            Draw();
            if (_picture) Picture(now);
            bool quick = Launcher.Slide != 0 || (Launcher.Cats is null && _own is { SuggestedFps: >= 60 });
            if (quick && Launcher.Slide != 0) Choreographer.Instance!.PostFrameCallback(this);
            else Choreographer.Instance!.PostFrameCallbackDelayed(this, quick ? 24 : 32);
        }

        /// <summary>
        /// For checking on a phone: with "adb shell setprop log.tag.Mewander VERBOSE" it writes what is to be seen, without the icons, to
        /// Android/data/app.mewander.cat/files/screen.png every few seconds.
        /// </summary>
        readonly bool _picture = Log.IsLoggable("Mewander", LogPriority.Verbose);
        double _pictured;
        void Picture(double now)
        {
            if (now - _pictured < 4 || _ctx.GetExternalFilesDir(null)?.AbsolutePath is not { } dir) return;
            _pictured = now;
            using var b = Bitmap.CreateBitmap(_width, _height, Bitmap.Config.Argb8888!);
            using (var c = new Canvas(b)) { Paint(c); if (!_locked && !IsPreview) Launcher.Cats?.Paint(c); }
            string name = IsPreview ? "preview" : _locked ? "locked" : "screen";
            try { using var f = System.IO.File.Create(System.IO.Path.Combine(dir, name + ".png")); b.Compress(Bitmap.CompressFormat.Png!, 100, f); }
            catch (System.IO.IOException) { }
            b.Recycle();
            Log.Verbose("Mewander", FormattableString.Invariant($"{name} {_width}x{_height} floor {_floor:0} page {Launcher.Page} slide {Launcher.Slide:0} covered {Launcher.Covered} caps {_caps.Snow.Banks.Count} ice {_frost.Any} own cats {_own?.Cats.Count} flags {(OperatingSystem.IsAndroidVersionAtLeast(34) ? WallpaperFlags : 0)}"));
        }

        void Draw()
        {
            if (_scene is null || _gone || _width == 0 || SurfaceHolder?.Surface is not { IsValid: true } surface) return;
            Canvas? c = null;
            try
            {
                c = surface.LockHardwareCanvas();
                if (c is not null) Paint(c);
            }
            catch (Java.Lang.Exception e) when (e is Java.Lang.IllegalStateException or Java.Lang.IllegalArgumentException) { }
            finally
            {
                try { if (c is not null) surface.UnlockCanvasAndPost(c); }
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
            if (w is not null)
            {
                if (_o is { Christmas: true, Lights: true }) _scene.Lights(c, w, wide, _screen.Status / (double)_density);
                _scene.Back(c, w, Layers.Furniture | Layers.Ground | (_o.FallingSnow ? Layers.Flakes : 0) | (ownCats ? Layers.Bowl | Layers.Rolled : 0));
                _scene.Body(c, w, wide, _floor, high);
            }
            if (!_locked && _caps.Snow.Banks.Count > 0) Caps(c, wide);
            if (w is not null && ownCats)
            {
                _scene.Toys(c, w);
                _scene.Cats(c, w);
                _scene.Front(c, w, wide);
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
