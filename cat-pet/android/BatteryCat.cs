using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Views;
using CatPet.Engine;

namespace Mewander;

/// <summary>
/// The cat behind the phone's battery sign (<see cref="BatterySeat"/>, <see cref="BatteryLife"/>), in a small window of its own. The window lies
/// wholly inside the status bar, but on the home screen the cat may hang down from the sign. The bar is in front of it: it draws its signs over
/// the cat and takes the touches there, so pulling it down works as ever. The window is not marked as one that cannot be touched, because
/// Android makes those see-through; so what hangs below the bar can be touched.
/// </summary>
sealed class BatteryCat : View
{
    readonly IWindowManager _wm;
    readonly Options _o;
    readonly WindowManagerLayoutParams _at;
    readonly BatteryLife _life = new();
    /// <summary>Looked after only while the cat is wanted.</summary>
    Power? _power;
    /// <summary>What the places are worked out for, one for each pose; null where there is no room for a cat.</summary>
    (int, int, float, bool, double, double, double)? _for;
    BatterySeat[]? _seats;
    /// <summary>The pictures as they come with the app: those of the pose that is to be seen, and of the one it changes with most often.</summary>
    readonly Dictionary<BatteryRow, uint[]> _rows = [];
    /// <summary>Those that have been made for the places so far, and one more that is made anew all the time while the cat slides.</summary>
    readonly Dictionary<(BatteryPose, int), Bitmap> _made = [];
    Bitmap? _slide;
    (Bitmap Picture, int X, int Y)? _now;
    bool _added;

    public BatteryCat(Context c, IWindowManager wm, Options o) : base(c)
    {
        (_wm, _o) = (wm, o);
        _at = OnTop.Params(1, 1, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal);
        _at.Title = "Mewander battery";
        ImportantForAccessibility = ImportantForAccessibility.No;
    }

    /// <summary>
    /// Shows it at the battery sign, if the user wants it. Called with every picture of the cats: as long as it keeps still nothing is done.
    /// </summary>
    /// <param name="seen">The sign is where it always is: not in a full-screen app, and not with the phone on its side.</param>
    /// <param name="home">The home screen is in front, with nothing over its icons.</param>
    /// <param name="now">The time of this picture, in seconds.</param>
    /// <returns>True while it slides: pictures are wanted as fast as the screen can show them.</returns>
    public bool Show(bool seen, bool home, double now, int screenWide, int barHigh, float density)
    {
        if (!_o.Battery || !seen) { Hide(); if (!_o.Battery) { EndTour(); _power?.Close(); _power = null; } return false; }
        _power ??= new Power(Context!);
        var @for = (screenWide, barHigh, density, _power.Mark, _o.BatteryRight, _o.BatteryDown, _o.BatterySize);
        bool moved = @for != _for;
        if (moved)
        {
            _for = @for;
            Forget();
            var seats = Enum.GetValues<BatteryPose>().Select(p => BatterySeat.Of(screenWide, barHigh, density, @for.Mark, _o.BatteryRight, _o.BatteryDown, _o.BatterySize, p)).OfType<BatterySeat>().ToArray();
            _seats = seats.Length > 0 ? seats : null;
        }
        if (_seats is null) { Hide(); return false; }
        var mood = BatteryLife.Mood(_power.Percent, _power.Charging);
        home &= _o.BatteryHangs;
        if (Tour(now) is { } shown) (mood, home) = shown == BatteryPose.Hanging ? (BatteryPose.Awake, true) : (shown, false);
        bool changed = _life.Step(now, mood, home) | moved | _now is null;
        if (changed)
        {
            var seat = _seats[(int)_life.Pose];
            // One window for all it does inside the bar, so that it does not have to move and change its picture at the same moment.
            int x = _seats.Min(s => s.X), wide = _seats.Max(s => s.X + s.Width) - x, high = _life.Pose == BatteryPose.Hanging ? Math.Max(barHigh, seat.Y + seat.Height) : barHigh;
            _now = (Picture(seat), seat.X - x, seat.Y);
            _drawn++;
            Invalidate();
            if (_at.X != x || _at.Width != wide || _at.Height != high)
            {
                (_at.X, _at.Y, _at.Width, _at.Height) = (x, 0, wide, high);
                if (_added) _wm.UpdateViewLayout(this, _at);
            }
        }
        if (!_added) _added = OnTop.Add(_wm, this, _at);
        if (Visibility != ViewStates.Visible) Visibility = ViewStates.Visible;
        return _life.Slides;
    }

    public void Hide()
    {
        if (Visibility != ViewStates.Gone) Visibility = ViewStates.Gone;
    }

    /// <summary>What it does, and how many pictures that has taken so far (for checking).</summary>
    public string State => Visibility != ViewStates.Visible || !_added ? "hidden" : FormattableString.Invariant($"{_life.Pose} {_life.Picture} down {_life.Lowered:0.00} at {_power?.Percent}% drawn {_drawn}");
    int _drawn;

    /// <summary>The picture that is to be seen now, made the first time it is wanted.</summary>
    Bitmap Picture(BatterySeat seat)
    {
        if (_life.Lowered != 1)
        {
            if (_slide is null || _slide.Width != seat.Width || _slide.Height != seat.Height) { Drop(_slide); _slide = Pixels.New(seat.Width, seat.Height); }
            Pixels.Copy(seat.Picture(Row(seat.Pose), _life.Picture, _life.Lowered), seat.Width, seat.Height, 0, 0, _slide);
            return _slide;
        }
        if (_made.TryGetValue((seat.Pose, _life.Picture), out var made)) return made;
        made = Pixels.New(seat.Width, seat.Height);
        Pixels.Copy(seat.Picture(Row(seat.Pose), _life.Picture), seat.Width, seat.Height, 0, 0, made);
        return _made[(seat.Pose, _life.Picture)] = made;
    }

    uint[] Row(BatteryPose pose)
    {
        var row = BatteryArt.Of(pose).Row;
        if (_rows.TryGetValue(row, out var px)) return px;
        foreach (var old in _rows.Keys.Where(r => r != BatteryRow.Hanging && row != BatteryRow.Hanging).ToArray()) _rows.Remove(old);
        using var b = BitmapFactory.DecodeResource(Resources, row switch
        {
            BatteryRow.Happy => Resource.Drawable.battery_happy,
            BatteryRow.Tired => Resource.Drawable.battery_tired,
            BatteryRow.Asleep => Resource.Drawable.battery_asleep,
            BatteryRow.Kneading => Resource.Drawable.battery_kneading,
            BatteryRow.Hanging => Resource.Drawable.battery_hanging,
            _ => Resource.Drawable.battery_awake,
        }, new BitmapFactory.Options { InScaled = false })!;
        px = Pixels.Read(b);
        b.Recycle();
        return _rows[row] = px;
    }

    static void Drop(Bitmap? b) { b?.Recycle(); b?.Dispose(); }

    /// <summary>The places have changed, and with them all pictures.</summary>
    void Forget()
    {
        _now = null;
        foreach (var b in _made.Values) Drop(b);
        _made.Clear();
        Drop(_slide); _slide = null;
    }

    protected override void OnDraw(Canvas canvas)
    {
        if (_now is var (picture, x, y)) canvas.DrawBitmap(picture, x, y, null);
    }

    /// <summary>Only what hangs below the bar is ever touched.</summary>
    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e?.ActionMasked == MotionEventActions.Down) { _life.Touch(); PerformHapticFeedback(FeedbackConstants.VirtualKey); }
        return true;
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
        EndTour();
        _power?.Close(); _power = null;
        Forget(); _for = null;
    }

    // ------------------------------------------------------------------ one pose after the other, for the user to see them all

    /// <summary>How long each is shown (seconds).</summary>
    const double Each = 3;
    double? _tour;
    Action<BatteryPose?>? _say;
    BatteryPose? _said;

    /// <summary>Shows all its poses once, whatever the battery is like. Tells which one is to be seen, and null at the end.</summary>
    public void ShowAll(Action<BatteryPose?> say) { EndTour(); (_tour, _say) = (double.NaN, say); }

    BatteryPose? Tour(double now)
    {
        if (_tour is not { } from) return null;
        if (double.IsNaN(from)) _tour = from = now;
        int i = (int)((now - from) / Each);
        if (i < 0 || i >= Enum.GetValues<BatteryPose>().Length) { EndTour(); return null; }
        if (_said != (BatteryPose)i) _say?.Invoke(_said = (BatteryPose)i);
        return _said;
    }

    void EndTour()
    {
        var say = _say;
        (_tour, _say, _said) = (null, null, null);
        say?.Invoke(null);
    }

    /// <summary>
    /// How full the battery is, and whether a bolt or a leaf stands beside the number. Android tells every app about charging and power saving; no
    /// permission is needed.
    /// </summary>
    sealed class Power : BroadcastReceiver
    {
        readonly Context _c;
        readonly PowerManager? _manager;
        bool _saving;

        public int Percent { get; private set; } = 50;
        public bool Charging { get; private set; }
        public bool Mark => Charging || _saving;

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
            int level = battery.GetIntExtra(BatteryManager.ExtraLevel, -1), of = battery.GetIntExtra(BatteryManager.ExtraScale, 100);
            if (level >= 0 && of > 0) Percent = (int)(level * 100L / of);
            var status = (BatteryStatus)battery.GetIntExtra(BatteryManager.ExtraStatus, 0);
            Charging = status == BatteryStatus.Charging || (status == BatteryStatus.Full && battery.GetIntExtra(BatteryManager.ExtraPlugged, 0) != 0);
        }

        public override void OnReceive(Context? context, Intent? intent) => Look(intent);

        public void Close() => _c.UnregisterReceiver(this);
    }
}
