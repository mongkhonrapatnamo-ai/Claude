using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Views;
using CatPet.Engine;

namespace Mewander;

/// <summary>
/// A still cat behind the phone's battery sign (<see cref="BatterySeat"/>), in a small window of its own that lies wholly inside the status
/// bar. The bar is in front of it: it draws its signs over the cat and takes all touches, so pulling it down works as ever. The window is not
/// marked as one that cannot be touched, because Android makes those see-through.
/// </summary>
sealed class BatteryCat : View
{
    readonly IWindowManager _wm;
    readonly Options _o;
    readonly WindowManagerLayoutParams _at;
    /// <summary>Looked after only while the cat is wanted.</summary>
    Power? _power;
    (uint[] Pixels, int Width, int Height)? _cat;
    Bitmap? _bmp;
    /// <summary>What the picture in the window was made for.</summary>
    (int, int, float, bool, double, double, double)? _for;
    bool _added;

    public BatteryCat(Context c, IWindowManager wm, Options o) : base(c)
    {
        (_wm, _o) = (wm, o);
        _at = OnTop.Params(1, 1, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal);
        _at.Title = "Mewander battery";
    }

    /// <summary>
    /// Shows it at the battery sign, if the user wants it. Called with every picture of the cats: as long as nothing changes it does nothing.
    /// </summary>
    /// <param name="seen">The sign is where it always is: not in a full-screen app, and not with the phone on its side.</param>
    public void Show(bool seen, int screenWide, int barHigh, float density)
    {
        if (!_o.Battery || !seen) { Hide(); if (!_o.Battery) { _power?.Close(); _power = null; } return; }
        _power ??= new Power(Context!);
        var now = (screenWide, barHigh, density, _power.Mark, _o.BatteryRight, _o.BatteryDown, _o.BatterySize);
        if (now != _for)
        {
            _cat ??= Read();
            var (px, w, h) = _cat.Value;
            if (BatterySeat.Of(screenWide, barHigh, density, now.Mark, _o.BatteryRight, _o.BatteryDown, _o.BatterySize, (w, h)) is not { } seat) { Hide(); return; }
            _for = now;
            if (_bmp is null || _bmp.Width != seat.Width || _bmp.Height != seat.Height) { _bmp?.Recycle(); _bmp?.Dispose(); _bmp = Pixels.New(seat.Width, seat.Height); }
            Pixels.Copy(seat.Picture(px, w, h), seat.Width, seat.Height, 0, 0, _bmp);
            Invalidate();
            (_at.X, _at.Y, _at.Width, _at.Height) = (seat.X, seat.Y, seat.Width, seat.Height);
            if (_added) _wm.UpdateViewLayout(this, _at);
        }
        if (!_added) _added = OnTop.Add(_wm, this, _at);
        if (Visibility != ViewStates.Visible) Visibility = ViewStates.Visible;
    }

    public void Hide()
    {
        if (Visibility != ViewStates.Gone) Visibility = ViewStates.Gone;
    }

    (uint[], int, int) Read()
    {
        using var b = BitmapFactory.DecodeResource(Resources, Resource.Drawable.battery_cat, new BitmapFactory.Options { InScaled = false })!;
        int w = b.Width, h = b.Height;
        var px = new int[w * h];
        b.GetPixels(px, 0, w, 0, 0, w, h);
        b.Recycle();
        // Android gives the colours as they are; the engine mixes them already dimmed by how solid they are.
        return (Array.ConvertAll(px, v =>
        {
            uint c = (uint)v, a = c >> 24;
            uint Dim(int shift) => ((c >> shift & 255) * a + 127) / 255 << shift;
            return a << 24 | Dim(16) | Dim(8) | Dim(0);
        }), w, h);
    }

    protected override void OnDraw(Canvas canvas)
    {
        if (_bmp is not null) canvas.DrawBitmap(_bmp, 0, 0, null);
    }

    /// <summary>Draws it where it is on the screen (for checking).</summary>
    public void Paint(Canvas c)
    {
        if (!_added || Visibility != ViewStates.Visible) return;
        c.Save(); c.Translate(_at.X, _at.Y); Draw(c); c.Restore();
    }

    public void Close()
    {
        if (_added) _wm.RemoveViewImmediate(this);
        _added = false;
        _power?.Close(); _power = null;
        _bmp?.Recycle(); _bmp?.Dispose(); _bmp = null;
    }

    /// <summary>Whether a bolt or a leaf stands beside the number. Android tells every app about charging and power saving; no permission is needed.</summary>
    sealed class Power : BroadcastReceiver
    {
        readonly Context _c;
        readonly PowerManager? _manager;
        bool _charging, _saving;

        public bool Mark => _charging || _saving;

        public Power(Context c)
        {
            _c = c.ApplicationContext ?? c;
            _manager = _c.GetSystemService(Context.PowerService).JavaCast<PowerManager>();
            var on = new IntentFilter(Intent.ActionBatteryChanged);
            on.AddAction(PowerManager.ActionPowerSaveModeChanged);
            // What the battery does is told at once, and again whenever it changes.
            Look(OperatingSystem.IsAndroidVersionAtLeast(33) ? _c.RegisterReceiver(this, on, ReceiverFlags.NotExported) : _c.RegisterReceiver(this, on));
        }

        void Look(Intent? battery)
        {
            _saving = _manager?.IsPowerSaveMode == true;
            if (battery?.Action != Intent.ActionBatteryChanged) return;
            var status = (BatteryStatus)battery.GetIntExtra(BatteryManager.ExtraStatus, 0);
            _charging = status == BatteryStatus.Charging || (status == BatteryStatus.Full && battery.GetIntExtra(BatteryManager.ExtraPlugged, 0) != 0);
        }

        public override void OnReceive(Context? context, Intent? intent) => Look(intent);

        public void Close() => _c.UnregisterReceiver(this);
    }
}
