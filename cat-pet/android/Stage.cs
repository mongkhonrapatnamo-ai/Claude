using Android.Content;
using Android.Graphics;
using Android.Views;
using CatPet.Engine;
using Paint = Android.Graphics.Paint;

namespace Mewander;

/// <summary>The little room at the top of the page: the user's cats as they are set up now. They can be touched like the ones outside.</summary>
sealed class Stage : View, Choreographer.IFrameCallback
{
    readonly Options _o;
    readonly CatWorld _w = new();
    Scene _scene;
    readonly Voice _voice;
    readonly float _screen;
    /// <summary>Screen pixels for each world unit. The room is seen from further away while tall furniture is in it.</summary>
    float _density;
    readonly Paint _sky = new(), _ground = new(PaintFlags.AntiAlias), _mark = new(PaintFlags.AntiAlias), _blocks = new() { FilterBitmap = false };
    /// <summary>The winter night of the theme (tools/make_art.py): one pixel for each block, and the ground line this many blocks above its lower edge.</summary>
    Bitmap? _night;
    const int NightGround = 24;
    readonly Color _top, _bottom;
    bool _on, _ready, _running;
    double _last;

    /// <summary>The cat being dressed, and a tap on another one.</summary>
    public int Dressed;
    /// <summary>The page of the home screen whose decorations stand in the room.</summary>
    public int Page;
    public event Action<int>? Picked;
    /// <summary>A cat was tapped: time to offer its toys.</summary>
    public event Action? Tapped;

    public Stage(Context c, Options o, Voice voice, bool dark) : base(c)
    {
        _o = o; _voice = voice;
        _screen = c.Resources!.DisplayMetrics!.Density;
        _density = Far;
        _scene = new Scene(_density);
        (_top, _bottom) = dark ? (Color.Rgb(28, 58, 66), Color.Rgb(20, 38, 46)) : (Color.Rgb(196, 232, 226), Color.Rgb(236, 247, 240));
        _ground.Color = dark ? Color.Rgb(43, 33, 27) : Color.Rgb(255, 236, 208);
        _mark.Color = Color.Rgb(232, 120, 48);
        ClipToOutline = true;
    }

    float Far => _o.Christmas || _o.Snow || _o.Pieces.Any(p => p.IsOn(_o, Page) && p.Kind is DecorKind.CatTree or DecorKind.XmasTree or DecorKind.Snowman) ? _screen * .72f : _screen;
    double WorldW => Width / (double)_density;
    double WorldH => Height / (double)_density;
    double Floor => WorldH - 26 * _screen / _density;

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        _sky.SetShader(new LinearGradient(0, 0, 0, h, _top, _bottom, Shader.TileMode.Clamp!));
        Arrange();
        Refresh();
    }

    void Arrange() => _w.SetScreens([new ScreenArea(0, new RectD(0, 0, WorldW, WorldH), new RectD(0, 0, WorldW, Floor))]);

    /// <summary>Shows the options as they are now.</summary>
    public async void Refresh()
    {
        if (Width == 0) return;
        await Models.Ready(Context!, _w, _o.Cats);
        if (_density != Far)
        {
            _density = Far;
            _scene.Dispose();
            _scene = new Scene(_density);
            Arrange();
        }
        _o.Apply(_w, dropIn: _ready);
        _o.Furnish(_w, 1, WorldW, 0, Math.Min(Page, _o.Pages.Count - 1));
        _ready = true;
        Run();
    }

    Cat? _tap;
    double _tapX, _tapY, _tapT;

    /// <summary>A button of the <see cref="ToyBar"/>. Returns the wand or the laser when one of them is on now.</summary>
    public CatCommand? Toy(CatCommand what)
    {
        if (what == CatCommand.ClearToys)
        {
            if (_w.Wand.On) _w.ToggleWand(); else if (_w.Laser.On) _w.ToggleLaser(); else { _w.ClearToys(); _w.RemoveBowl(); }
        }
        else if (what == CatCommand.Feed) _w.Feed(_tap?.X);
        else _w.Command(what);
        return _w.Wand.On ? CatCommand.ToggleWand : _w.Laser.On ? CatCommand.ToggleLaser : null;
    }

    public void Go(bool on) { _on = on; if (on) Run(); else _voice.Quiet(); }

    void Run()
    {
        if (_running || !_on || !_ready) return;
        _running = true; _last = 0;
        Choreographer.Instance!.PostFrameCallback(this);
    }

    public void DoFrame(long nanos)
    {
        if (!_on) { _running = false; return; }
        double now = nanos / 1e9;
        _w.Step(_last == 0 ? 1 / 60.0 : Math.Clamp(now - _last, 0, .1));
        _last = now;
        _voice.Play(_w.DrainEvents(), _o, _w.IsPurring);
        Invalidate();
        Choreographer.Instance!.PostFrameCallbackDelayed(this, _w.SuggestedFps >= 60 ? 22 : 45);
    }

    protected override void OnDraw(Canvas canvas)
    {
        if (_o.Christmas || _o.Snow) Night(canvas);
        else
        {
            canvas.DrawRect(0, 0, Width, Height, _sky);
            canvas.DrawRect(0, (float)Floor * _density, Width, Height, _ground);
        }
        if (!_ready) return;
        _scene.Begin();
        if (_o is { Christmas: true, Lights: true }) _scene.Lights(canvas, _w, WorldW, 0);
        _scene.Back(canvas, _w, Layers.Still | (_o.FallingSnow ? Layers.Flakes : 0));
        _scene.Toys(canvas, _w);
        _scene.Cats(canvas, _w);
        _scene.Front(canvas, _w, WorldW);
        _scene.Hand(canvas, _w);
        // A dot under the cat being dressed.
        if (_w.Cats.Count > 1 && Dressed < _w.Cats.Count)
            canvas.DrawCircle((float)_w.Cats[Dressed].X * _density, Height - 13 * _screen, 4 * _screen, _mark);
    }

    /// <summary>The winter night, in whole screen pixels for each block, with its ground line on the floor.</summary>
    void Night(Canvas canvas)
    {
        _night ??= BitmapFactory.DecodeResource(Resources, Resource.Drawable.room_night, new BitmapFactory.Options { InScaled = false })!;
        int floor = (int)(Floor * _density), above = _night.Height - NightGround;
        int k = (int)Math.Ceiling(Math.Max(Width / (double)_night.Width, floor / (double)above));
        int x = (Width - _night.Width * k) / 2, y = floor - above * k;
        canvas.DrawBitmap(_night, null, new Rect(x, y, x + _night.Width * k, y + _night.Height * k), _blocks);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null || !_ready) return false;
        double x = e.GetX() / _density, y = e.GetY() / _density, t = e.EventTime / 1000.0;
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _tap = _w.HitTest(x, y);
                (_tapX, _tapY, _tapT) = (x, y, t);
                if (_tap is { } c) Picked?.Invoke(_w.Cats.ToList().IndexOf(c));
                if (!_w.Pointer(PointerAction.Down, x, y, true, t) && !_w.Wand.On && !_w.Laser.On) return false;
                Parent?.RequestDisallowInterceptTouchEvent(true);      // the page must not scroll while a cat is carried
                _voice.Finger = true;
                return true;
            case MotionEventActions.Move: _w.Pointer(PointerAction.Move, x, y, true, t); return true;
            case MotionEventActions.Up:
                _w.Pointer(PointerAction.Up, x, y, true, t); _voice.Finger = false;
                if (_tap is not null && t - _tapT < .45 && Math.Abs(x - _tapX) + Math.Abs(y - _tapY) < 8) Tapped?.Invoke();
                return true;
            case MotionEventActions.Cancel: _w.Pointer(PointerAction.Cancel, x, y, true, t); _voice.Finger = false; return true;
        }
        return true;
    }
}
