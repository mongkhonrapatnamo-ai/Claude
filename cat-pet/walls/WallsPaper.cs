using Android.App;
using Android.Content;
using Android.OS;
using Android.Runtime;
using Android.Service.Wallpaper;
using Android.Views;

namespace Mewander;

/// <summary>
/// The live wallpaper of this app: only what is chosen in the library, without cats and snow. It draws when there is something new to be
/// seen: a clip as often as it has a new picture, the harbour town ten times a second, a picture once.
/// </summary>
[Service(Name = "app.mewander.walls.WallsPaper", Exported = true, Permission = "android.permission.BIND_WALLPAPER")]
public sealed class WallsPaper : WallpaperService
{
    public const string Name = "app.mewander.walls.WallsPaper";
    public override Engine OnCreateEngine() => new Paper(this);

    internal sealed class Paper : App.Mewander.Cat.PaperEngine
    {
        readonly Context _ctx;
        readonly Behind _behind;
        readonly KeyguardManager? _guard;
        readonly PowerManager? _power;
        readonly Handler _main = new(Looper.MainLooper!);
        readonly Java.Lang.Runnable _next, _new;
        ScreenOff? _off;
        int _width, _height, _floor;
        double _leaving, _asked;
        bool _seen, _gone, _locked;
        volatile bool _waits;

        bool ForHome => !OperatingSystem.IsAndroidVersionAtLeast(34) || ((int)WallpaperFlags & 1) != 0;

        public Paper(WallsPaper of) : base(of)
        {
            _ctx = of;
            _behind = new Behind(of, new Walls.Sights(of), () => ForHome);
            _guard = of.GetSystemService(KeyguardService) as KeyguardManager;
            _power = of.GetSystemService(PowerService) as PowerManager;
            _next = new Java.Lang.Runnable(() => Go());
            _new = new Java.Lang.Runnable(() => { _waits = false; Go(); });
            // A clip has a new picture: it is drawn at once, at most one waits.
            _behind.Arrived += () => { if (!_waits) { _waits = true; _main.Post(_new); } };
        }

        public override void OnCreate(ISurfaceHolder? holder)
        {
            base.OnCreate(holder);
            Walls.Of(_ctx);
            Walls.Changed += Changed;
            if (IsPreview) return;
            _off = new ScreenOff(() => Walls.Slept(_ctx));
            _ctx.RegisterReceiver(_off, new IntentFilter(Intent.ActionScreenOff));
        }

        sealed class ScreenOff(Action then) : BroadcastReceiver { public override void OnReceive(Context? context, Intent? intent) => then(); }

        public override void OnDestroy()
        {
            _gone = true; _seen = false;
            _main.RemoveCallbacks(_next); _main.RemoveCallbacks(_new);
            Walls.Changed -= Changed;
            if (_off is not null) _ctx.UnregisterReceiver(_off);
            _behind.Dispose();
            base.OnDestroy();
        }

        public override void OnSurfaceChanged(ISurfaceHolder? holder, Android.Graphics.Format format, int width, int height)
        {
            base.OnSurfaceChanged(holder, format, width, height);
            (_width, _height) = (width, height);
            var bar = 0;
            try { if ((OperatingSystem.IsAndroidVersionAtLeast(29) ? DisplayContext : _ctx)?.GetSystemService(WindowService).JavaCast<IWindowManager>() is { } wm) bar = ScreenSize.Of(_ctx, wm).Navigation; } catch (Java.Lang.Exception) { }
            _floor = Math.Max(height - bar, height / 2);
            _behind.Resize(width, height, _floor);
            Go(draw: true);
        }

        public override void OnSurfaceRedrawNeeded(ISurfaceHolder? holder) { base.OnSurfaceRedrawNeeded(holder); Go(draw: true); }

        public override void OnVisibilityChanged(bool visible)
        {
            base.OnVisibilityChanged(visible);
            _seen = visible;
            if (visible) { _asked = 0; Go(draw: true); }
            else { _main.RemoveCallbacks(_next); _behind.Hide(); }
        }

        /// <summary>The phone says that it is being unlocked before the lock screen is gone: the picture changes with it, not after it.</summary>
        public override Bundle? OnCommand(string? action, int x, int y, int z, Bundle? extras, bool resultRequested)
        {
            if (action == "android.wallpaper.keyguardgoingaway") { _leaving = Behind.Now; Soon(); }
            else if (action == "android.wallpaper.goingtosleep") _leaving = 0;
            return base.OnCommand(action, x, y, z, extras, resultRequested);
        }

        public override WallpaperColors? OnComputeColors()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(27)) return null;
            return _behind.Picture is { } pic ? WallpaperColors.FromBitmap(pic) : base.OnComputeColors();
        }

        /// <summary>Something else is chosen, or the next one's turn has come with the screen off.</summary>
        void Changed() { if (_seen) Soon(); else if (!_gone) _behind.Ahead(lockFirst: _power?.IsInteractive == false); }

        void Soon() { if (_seen && !_gone) { _main.RemoveCallbacks(_next); _main.Post(_next); } }

        void Go(bool draw = false)
        {
            if (_gone || _width == 0 || !_seen && !draw) return;
            _main.RemoveCallbacks(_next);
            double now = Behind.Now;
            if (now - _asked > .3) { _asked = now; _locked = _guard?.IsKeyguardLocked == true; }
            draw |= _behind.Beat(now, !IsPreview && (_locked && now - _leaving > 2 || !ForHome));
            if (draw) Draw(now);
            if (_behind.Recoloured) { _behind.Recoloured = false; if (OperatingSystem.IsAndroidVersionAtLeast(27)) NotifyColorsChanged(); }
            // Whether the phone is still locked is asked more often than whether another picture's turn has come.
            if (_seen) _main.PostDelayed(_next, (long)(Math.Clamp(_behind.Next, .008, _locked ? .15 : .5) * 1000));
        }

        void Draw(double now)
        {
            if (SurfaceHolder?.Surface is not { IsValid: true } surface) return;
            Android.Graphics.Canvas? c = null;
            try
            {
                c = surface.LockHardwareCanvas();
                if (c is not null) _behind.Draw(c, 255, _floor, now);
            }
            catch (Java.Lang.Exception e) when (e is Java.Lang.IllegalStateException or Java.Lang.IllegalArgumentException) { }
            finally { try { if (c is not null) surface.UnlockCanvasAndPost(c); } catch (Java.Lang.Exception) { } }
            if (Check.On) Check.Save(_ctx, IsPreview ? "preview" : _locked ? "locked" : "screen", _width, _height, k => _behind.Draw(k, 255, _floor, now));
        }
    }
}
