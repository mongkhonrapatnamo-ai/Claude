using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Views;
using CatPet.Engine;

namespace Mewander;

/// <summary>
/// A small window just big enough for one cat or ball. It takes the touches on it; everything round it belongs to the app below.
/// </summary>
sealed class SpriteWindow : View
{
    readonly IWindowManager _wm;
    readonly WindowManagerLayoutParams _at;
    readonly Android.Graphics.Paint _paint = new(PaintFlags.FilterBitmap);
    readonly Action<PointerAction, double, double, double> _touch;
    readonly float _density;
    Bitmap? _bmp;
    /// <summary>The part of the world shown, in picture pixels from the anchor (the cat's paws).</summary>
    int _l, _t, _r, _b;
    object? _pose;
    float _zoom = 1;
    uint[] _shown = [];
    int _shownW;
    bool _added, _finger;

    public SpriteWindow(Context c, IWindowManager wm, float density, Action<PointerAction, double, double, double> touch) : base(c)
    {
        _wm = wm; _density = density; _touch = touch;
        _at = OnTop.Params(1, 1, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal);
        _at.Title = "Mewander";
    }

    /// <summary>
    /// Shows a picture whose content (x0, y0)-(x1, y1) is relative to the anchor at (ax, ay), all in picture pixels; one picture pixel is
    /// <paramref name="zoom"/> screen pixels. The window keeps its size while <paramref name="pose"/> stays the same, so that the picture
    /// does not jump about in it.
    /// </summary>
    public void Show(uint[] px, int w, int h, int left, int top, (int X0, int Y0, int X1, int Y1) content, int ax, int ay, float zoom, object pose)
    {
        if (content.X1 < content.X0) { Hide(); return; }
        int l = left + content.X0 - ax, t = top + content.Y0 - ay, r = left + content.X1 + 1 - ax, b = top + content.Y1 + 1 - ay;
        bool fits = l >= _l && t >= _t && r <= _r && b <= _b;
        if (!fits || !pose.Equals(_pose) || zoom != _zoom)
        {
            bool same = pose.Equals(_pose) && zoom == _zoom && _bmp is not null;
            const int Room = 6;
            (_l, _t, _r, _b) = same ? (Math.Min(_l, l - Room), Math.Min(_t, t - Room), Math.Max(_r, r + Room), Math.Max(_b, b)) : (l - Room, t - Room, r + Room, b);
            _pose = pose; _zoom = zoom;
            int bw = _r - _l, bh = _b - _t;
            if (_bmp is null || _bmp.Width != bw || _bmp.Height != bh)
            {
                if (_bmp is { } old && old.AllocationByteCount >= bw * bh * 4) old.Reconfigure(bw, bh, Bitmap.Config.Argb8888!);
                else { _bmp?.Recycle(); _bmp?.Dispose(); _bmp = Pixels.New(bw, bh); }
            }
            _shownW = 0;
        }
        // The same picture as last time (a sleeping cat between breaths) needs no drawing.
        int size = w * h, key = HashCode.Combine(w, left - ax, top - ay);
        if (_shownW != key || _shown.Length < size || !px.AsSpan(0, size).SequenceEqual(_shown.AsSpan(0, size)))
        {
            if (_shown.Length < size) _shown = new uint[size];
            px.AsSpan(0, size).CopyTo(_shown);
            _shownW = key;
            Pixels.Copy(px, w, h, ax + _l - left, ay + _t - top, _bmp!);
            Invalidate();
        }
        int x = (int)MathF.Round((ax + _l) * zoom), y = (int)MathF.Round((ay + _t) * zoom);
        int ww = (int)MathF.Ceiling((_r - _l) * zoom), wh = (int)MathF.Ceiling((_b - _t) * zoom);
        if (!_added)
        {
            (_at.X, _at.Y, _at.Width, _at.Height) = (x, y, ww, wh);
            _added = OnTop.Add(_wm, this, _at);
        }
        else if (_at.X != x || _at.Y != y || _at.Width != ww || _at.Height != wh)
        {
            (_at.X, _at.Y, _at.Width, _at.Height) = (x, y, ww, wh);
            _wm.UpdateViewLayout(this, _at);
        }
        if (Visibility != ViewStates.Visible) Visibility = ViewStates.Visible;
    }

    public void Hide()
    {
        // Not while a finger holds it: the window that got the touch must stay for the rest of it.
        if (!_finger && Visibility != ViewStates.Gone) Visibility = ViewStates.Gone;
    }

    protected override void OnDraw(Canvas canvas)
    {
        if (_bmp is null) return;
        canvas.Scale(_zoom, _zoom);
        canvas.DrawBitmap(_bmp, 0, 0, _paint);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null) return false;
        PointerAction? action = e.ActionMasked switch
        {
            MotionEventActions.Down => PointerAction.Down, MotionEventActions.Move => PointerAction.Move,
            MotionEventActions.Up => PointerAction.Up, MotionEventActions.Cancel => PointerAction.Cancel, _ => null,
        };
        if (action is not { } a) return true;
        _finger = a is PointerAction.Down or PointerAction.Move;
        _touch(a, e.RawX / _density, e.RawY / _density, e.EventTime / 1000.0);
        return true;
    }

    public void Close()
    {
        if (_added) _wm.RemoveViewImmediate(this);
        _added = false;
        _bmp?.Recycle(); _bmp?.Dispose(); _bmp = null;
    }
}

/// <summary>Settings all our windows share.</summary>
static class OnTop
{
    public static WindowManagerLayoutParams Params(int w, int h, WindowManagerFlags flags)
    {
        var p = new WindowManagerLayoutParams(w, h, 0, 0, WindowManagerTypes.ApplicationOverlay,
            flags | WindowManagerFlags.LayoutInScreen | WindowManagerFlags.LayoutNoLimits | WindowManagerFlags.HardwareAccelerated, Format.Translucent)
        { Gravity = GravityFlags.Top | GravityFlags.Left, WindowAnimations = 0 };
        if (OperatingSystem.IsAndroidVersionAtLeast(30)) { p.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.Always; p.FitInsetsTypes = 0; }
        else if (OperatingSystem.IsAndroidVersionAtLeast(28)) p.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;
        if (OperatingSystem.IsAndroidVersionAtLeast(34)) p.SetCanPlayMoveAnimation(false);
        else NoMoveAnimation(p);
        return p;
    }

    /// <summary>Before Android 14 the system glides windows to a new place unless this (unlisted) flag is set; a walking cat would lag behind.</summary>
    static void NoMoveAnimation(WindowManagerLayoutParams p)
    {
        try
        {
            var f = p.Class.GetField("privateFlags");
            f.SetInt(p, f.GetInt(p) | 0x40);
        }
        catch (Java.Lang.Exception) { }
    }

    /// <summary>Adds a window; false when the permission has been taken away meanwhile.</summary>
    public static bool Add(IWindowManager wm, View v, WindowManagerLayoutParams p)
    {
        try { wm.AddView(v, p); return true; }
        catch (Java.Lang.Exception e) when (e is WindowManagerBadTokenException or Java.Lang.SecurityException) { return false; }
    }
}
