using Android.Animation;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Views;
using Android.Views.Animations;
using Android.Widget;
using CatPet.Engine;
using Orientation = Android.Widget.Orientation;
using Paint = Android.Graphics.Paint;
using Path = Android.Graphics.Path;

namespace Mewander;

/// <summary>
/// A picture of the home screen on which the user marks what snow is to lie on: drag over things or draw round them, draw a ledge where
/// nothing stands, rub out, tap to add or take off. One finger does what is lit in the row of tools; two fingers move and enlarge the picture
/// at any time. It is used over the real home screen (<see cref="MarkService"/>) and for a screenshot (<see cref="IconsActivity"/>).
/// </summary>
sealed class MarkEditor : LinearLayout
{
    /// <summary>What finds things in the picture: all at once, under a tap, and inside a line drawn round something.</summary>
    public sealed record Finder(IReadOnlyList<HomeMark> Found, Func<double, double, HomeMark?> At, Func<IReadOnlyList<V2>, HomeMark?> Inside)
    {
        public static readonly Finder None = new([], (_, _) => null, _ => null);
    }

    enum Tool { Draw, Rub, Move }

    public event Action<IReadOnlyList<HomeMark>>? Saved;
    public event Action? Cancelled;

    readonly Ui _ui;
    readonly Board _board;
    readonly LinearLayout _low;
    readonly TextView _hint;
    readonly TextView[] _tools = new TextView[6];
    bool _closed;
    double _said;

    /// <param name="finder">It may still be looking: the picture is shown meanwhile.</param>
    /// <param name="before">What is marked there already; null = begin with what is found.</param>
    /// <param name="page">The page's number as people count (1 = the first), or 0 to leave it out.</param>
    /// <param name="density">Pixels of the picture for each dp of the screen.</param>
    /// <param name="real">The picture is what the screen shows at this moment: it lies there at first and then goes to its place here.</param>
    /// <param name="bottom">How much the phone's own buttons take at the bottom (screen pixels), <paramref name="top"/> its bar at the top.</param>
    public MarkEditor(Context c, Options o, Bitmap picture, float density, Task<Finder> finder, IReadOnlyList<HomeMark>? before, int page, int top, int bottom, bool real) : base(c)
    {
        _ui = new Ui(c, dark: true);
        Orientation = Orientation.Vertical;
        SetBackgroundColor(_ui.Back);
        SetPadding(0, top, 0, bottom);
        SetClipChildren(false); SetClipToPadding(false);
        _board = new Board(c, o, picture, density, _ui, real);
        _board.Changed += Tell;
        _board.Says += Say;
        AddView(_board, new LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));

        var low = _low = _ui.Column();
        low.SetPadding(_ui.Dp(12), _ui.Dp(6), _ui.Dp(12), _ui.Dp(8));
        _hint = _ui.Text("", 13, _ui.Faint);
        _hint.Gravity = GravityFlags.Center; _hint.SetMaxLines(2);
        // Always as high as two lines of Thai, so that nothing moves when the words change.
        low.AddView(_hint, _ui.Wide(0, (int)(_hint.TextSize * 3.1f)));
        var row = new LinearLayout(c);
        // What one finger does stands together, and one of the three is always lit. The others do something at once.
        var one = new LinearLayout(c) { Background = _ui.Round(_ui.Card, 16) };
        one.SetPadding(_ui.Dp(3), _ui.Dp(3), _ui.Dp(3), _ui.Dp(3));
        (int Icon, string Name, Action Do)[] all =
        [
            (Resource.Drawable.ic_pen, Lang.T("Draw", "วาด"), () => _board.With(Tool.Draw)),
            (Resource.Drawable.ic_rubber, Lang.T("Rub out", "ลบ"), () => _board.With(Tool.Rub)),
            (Resource.Drawable.ic_zoom, Lang.T("Zoom", "ซูม"), () => _board.With(Tool.Move)),
            (Resource.Drawable.ic_undo, Lang.T("Undo", "ย้อน"), () => _board.Alter(m => m.Undo())),
            (Resource.Drawable.ic_find, Lang.T("Find", "หาให้"), () => _board.Find()),
            (Resource.Drawable.ic_clear, Lang.T("Clear", "ล้าง"), () => _board.Alter(m => m.Set([]))),
        ];
        for (int i = 0; i < all.Length; i++)
        {
            var (icon, name, act) = all[i];
            var t = _tools[i] = _ui.Text(name, 12, _ui.Ink);
            t.Gravity = GravityFlags.CenterHorizontal; t.SetSingleLine(true); t.SetPadding(0, _ui.Dp(6), 0, 0);
            var d = c.GetDrawable(icon)!.Mutate(); d.SetBounds(0, 0, _ui.Dp(25), _ui.Dp(25));
            t.SetCompoundDrawables(null, d, null, null);
            t.Click += (_, _) => { if (_board.Ready) act(); };
            if (i < 3) one.AddView(t, new LayoutParams(0, _ui.Dp(54), 1)); else row.AddView(t, new LayoutParams(0, _ui.Dp(60), 1));
        }
        row.AddView(one, 0, new LayoutParams(0, _ui.Dp(60), 3.3f) { RightMargin = _ui.Dp(6) });
        low.AddView(row, _ui.Wide(4));
        var last = new LinearLayout(c);
        last.AddView(_ui.Button(Lang.T("Cancel", "ยกเลิก"), false, () => Cancelled?.Invoke()), new LayoutParams(0, _ui.Dp(50), 1) { RightMargin = _ui.Dp(10) });
        last.AddView(_ui.Button(page > 0 ? Lang.T($"Save page {page}", $"บันทึกหน้า {page}") : Lang.T("Save", "บันทึก"), true, () => { if (_board.Ready) Save(); }), new LayoutParams(0, _ui.Dp(50), 1.6f));
        low.AddView(last, _ui.Wide(6));
        AddView(low, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        if (real)
        {
            low.Alpha = 0; low.TranslationY = _ui.Dp(36);
            low.Animate()!.Alpha(1)!.TranslationY(0)!.SetStartDelay(90)!.SetDuration(240)!.Start();
        }
        Tell();
        Look(finder, before);
    }

    async void Look(Task<Finder> finder, IReadOnlyList<HomeMark>? before)
    {
        Finder found;
        try { found = await finder; }
        catch (Exception e) { Android.Util.Log.Warn("Mewander", "marking: " + e); found = Finder.None; }
        if (!_closed) _board.Start(found, before);
    }

    /// <summary>Hands over what is marked; before anything has been looked at there is nothing to save, and all stays as it was.</summary>
    public void Save() { if (_board.Ready) Saved?.Invoke(_board.Marks.Now); else Cancelled?.Invoke(); }

    /// <summary>The back key: first back to the whole picture, then out. True = it was used here.</summary>
    public bool Back() => _board.Whole();

    /// <summary>The picture goes back to where it came from; then <paramref name="gone"/> takes the page away.</summary>
    public void Leave(Action gone)
    {
        _low.Animate()!.Alpha(0)!.SetStartDelay(0)!.SetDuration(130)!.Start();
        _board.Leave(gone);
    }

    public void Close() { _closed = true; _board.Close(); }

    /// <summary>A word on what has just happened, for a moment.</summary>
    void Say(string s)
    {
        _said = Launcher.Now; _hint.Text = s; _hint.SetTextColor(_ui.Teal);
        _hint.PostDelayed(() => { if (!_closed && Launcher.Now - _said > 2.2) Tell(); }, 2300);
    }

    void Tell()
    {
        for (int i = 0; i < _tools.Length; i++)
        {
            bool on = i < 3 && (int)_board.Does == i, off = !_board.Ready || (i == 3 && !_board.Marks.CanUndo) || (i == 4 && _board.Found.Count == 0) || (i == 5 && _board.Marks.Now.Count == 0);
            var ink = on ? _ui.OnTeal : off ? Color.Argb(90, _ui.Faint.R, _ui.Faint.G, _ui.Faint.B) : _ui.Ink;
            _tools[i].SetTextColor(ink);
            _tools[i].CompoundDrawableTintList = ColorStateList.ValueOf(ink);
            _tools[i].Background = _ui.Round(on ? _ui.Teal : i < 3 ? _ui.Card : _ui.Back, 13, press: true);
            _tools[i].Selected = on; _tools[i].Enabled = !off;
        }
        _hint.SetTextColor(_ui.Faint);
        if (!_board.Ready) { _hint.Text = Lang.T("Looking for the icons…", "กำลังหาไอคอน…"); return; }
        int n = _board.Marks.Now.Count;
        string many = Lang.T($"{n} marked", $"{n} จุด");
        _hint.Text = many + " · " + _board.Does switch
        {
            Tool.Rub => Lang.T("Rub over the snow you do not want, or tap it.", "ถูตรงที่ไม่เอาหิมะ หรือแตะที่จุดนั้น"),
            Tool.Move => Lang.T("Drag to move, tap to come closer. Two fingers do this at any time.", "ลากเพื่อเลื่อน แตะเพื่อเข้าใกล้ ใช้สองนิ้วทำได้ตลอดเวลา"),
            _ => Lang.T("Drag over icons or draw round them. In an empty place a line is a ledge. Tap: on or off.", "ลากผ่านไอคอนหรือวาดวงรอบเพื่อเลือก ลากในที่ว่างคือทำขอบเอง แตะเพื่อใส่หรือเอาออก"),
        };
    }

    /// <summary>The picture with the marks and their snow, and the fingers on it.</summary>
    sealed class Board : FrameLayout
    {
        public readonly HomeMarks Marks = new();
        public Tool Does { get; private set; }
        /// <summary>The marks, the tool, or how close the picture is, have changed.</summary>
        public event Action? Changed;
        public event Action<string>? Says;
        /// <summary>What stands there is known.</summary>
        public bool Ready => _finder is not null;
        public IReadOnlyList<HomeMark> Found => _finder?.Found ?? [];

        readonly Bitmap _pic;
        readonly Ui _ui;
        readonly bool _real;
        /// <summary>Screen pixels, and pixels of the picture, for each dp.</summary>
        readonly float _dp, _density;
        readonly Sheet _sheet;
        readonly Pen _pen;
        readonly TextView _all;
        readonly CatWorld _w = new() { ReducedMotion = true };
        readonly Scene _scene;
        /// <summary>For each mark the name of its snow, its outline, and when it came.</summary>
        readonly Dictionary<HomeMark, (string Id, Path Line, double Born)> _known = [];
        Finder? _finder;
        int _next;
        /// <summary>How the picture lies in the view: x = left + picture x * scale. <see cref="_fit"/> = the scale at which all of it is seen.</summary>
        float _left, _top, _scale = 1, _fit = 1;
        /// <summary>0 = it lies where the real screen is, 1 = in its place here.</summary>
        float _open = 1;
        bool _shown, _leaving, _closed;
        /// <summary>The picture moves or changes at this moment: a change of its place, the light that goes down over it.</summary>
        ValueAnimator? _going, _light;

        public Board(Context c, Options o, Bitmap pic, float density, Ui ui, bool real) : base(c)
        {
            _pic = pic; _density = density; _ui = ui; _real = real;
            _dp = c.Resources!.DisplayMetrics!.Density;
            _pic.HasMipMap = true;
            _scene = new Scene(density) { Zoomed = true };
            double wide = pic.Width / (double)density, high = pic.Height / (double)density;
            _w.Scale = Math.Clamp(o.Size, .5, 2);
            _w.SetScreens([new ScreenArea(0, new RectD(0, 0, wide, high), new RectD(0, 0, wide, high))]);
            _w.Snow.Style = o.SoftSnow ? SnowStyle.Soft : SnowStyle.Pixel; _w.Snow.Caps = SnowCaps.Front; _w.Snow.Settled = true; _w.Snow.On = true;
            SetClipChildren(false);
            if (real) _open = 0;
            AddView(_sheet = new Sheet(c, this), new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            AddView(_pen = new Pen(c, this), new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            _all = ui.Text(Lang.T("Whole page", "ทั้งหน้า"), 14, ui.Ink, bold: true);
            _all.Background = ui.Round(ui.Soft, 20, press: true, edge: ui.Teal);
            _all.Gravity = GravityFlags.Center; _all.SetPadding(ui.Dp(16), 0, ui.Dp(16), 0); _all.SetMinHeight(ui.Dp(40));
            _all.Click += (_, _) => Whole();
            _all.Visibility = ViewStates.Gone;
            AddView(_all, new LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { Gravity = GravityFlags.Top | GravityFlags.Right, TopMargin = ui.Dp(8), RightMargin = ui.Dp(10) });
        }

        public void Start(Finder f, IReadOnlyList<HomeMark>? before)
        {
            _finder = f;
            Marks.Start(before ?? f.Found);
            Renew();
            Changed?.Invoke();
        }

        public void With(Tool t)
        {
            // Once more, or from the whole picture: closer at once, for those who do not use two fingers.
            if (t == Tool.Move && (Does == t || !IsClose)) Closer(Width / 2f, Height / 2f);
            Does = t;
            Changed?.Invoke();
        }

        public void Alter(Action<HomeMarks> how) { how(Marks); Renew(); Changed?.Invoke(); }

        public void Find() { Alter(m => m.Set(Found)); Shine(); }

        /// <summary>The marks are others now.</summary>
        void Renew()
        {
            var now = Marks.Now;
            foreach (var gone in _known.Keys.Where(m => !now.Contains(m)).ToList()) { _scene.Forget(_known[gone].Id); _known[gone].Line.Dispose(); _known.Remove(gone); }
            foreach (var m in now) if (!_known.ContainsKey(m)) _known[m] = ("m" + _next++, Outline(m), Launcher.Now);
            _w.SetSurfaces(now.Select(m => m.ToSurface(_known[m].Id)));
            _w.Step(1 / 60.0);
            _sheet.Fresh();
        }

        public void Close()
        {
            _closed = true;
            _going?.Cancel(); _light?.Cancel();
            _scene.Dispose();
            foreach (var k in _known.Values) k.Line.Dispose();
            _known.Clear();
        }

        // ------------------------------------------------------------------ coming and going

        protected override void OnLayout(bool changed, int l, int t, int r, int b)
        {
            base.OnLayout(changed, l, t, r, b);
            if (!changed || Width == 0) return;
            // Who has come closer stays there when only a little of the room changes.
            bool whole = !_shown || !IsClose;
            _fit = Math.Min((Width - 12 * _dp) / _pic.Width, (Height - 10 * _dp) / _pic.Height);
            if (whole) _scale = _fit;
            Hold();
            // A line that begins at the edge of the screen is a line, not the phone's way back.
            if (OperatingSystem.IsAndroidVersionAtLeast(29)) SystemGestureExclusionRects = [new Rect(0, 0, Width, Height)];
            _sheet.Fresh();
            if (_shown) return;
            _shown = true;
            if (_real) _going = Run(0, 1, 280, k => { _open = k; _sheet.Fresh(); });
            Shine();
        }

        /// <summary>Back to where the picture came from; then the real screen can be seen again without a jump.</summary>
        public void Leave(Action gone)
        {
            if (_leaving) return;
            _leaving = true;
            _pen.Drop(); _light?.Cancel(); (_beam, _lit) = (-1, 1);
            _all.Visibility = ViewStates.Gone;
            if (!_real || Width == 0) { gone(); return; }
            float from = _open;
            _going?.Cancel();
            _going = Run(from, 0, 220, k => { _open = k; _sheet.Fresh(); }, gone);
        }

        ValueAnimator Run(float from, float to, long ms, Action<float> step, Action? end = null, bool even = false)
        {
            var a = ValueAnimator.OfFloat(0, 1)!;
            a.SetDuration(ms);
            a.SetInterpolator(even ? new LinearInterpolator() : new PathInterpolator(.25f, .1f, .1f, 1));
            a.Update += (_, _) => { if (!_closed) step(from + (to - from) * a.AnimatedFraction); };
            // One that is stopped halfway has not come to its end.
            bool stopped = false;
            a.AnimationCancel += (_, _) => stopped = true;
            a.AnimationEnd += (_, _) => { if (!_closed && !stopped) end?.Invoke(); };
            a.Start();
            return a;
        }

        /// <summary>
        /// A light goes down over the picture; what it has passed is marked. As long as nothing is known yet it goes down again and again.
        /// </summary>
        void Shine()
        {
            _light?.Cancel();
            // On a phone that is set to show no animations.
            if (!ValueAnimator.AreAnimatorsEnabled()) { (_beam, _lit) = (-1, 1); _sheet.Fresh(); return; }
            bool known = Ready;
            _lit = known ? 0 : -1;
            _light = Run(0, 1, 620, k => { _beam = k; if (known) _lit = k; _sheet.Fresh(); }, () =>
            {
                _beam = -1;
                if (known) _lit = 1; else if (!_leaving) Shine();
                _sheet.Fresh();
            }, even: true);
        }
        /// <summary>Where the light is (-1 = there is none), and down to where the marks can be seen, as parts of the picture's height.</summary>
        float _beam = -1, _lit = 1;

        // ------------------------------------------------------------------ near and far

        public bool IsClose => _scale > _fit * 1.05f;

        /// <summary>The picture as it lies at this moment.</summary>
        (float Left, float Top, float Scale) At()
        {
            if (_open >= 1) return (_left, _top, _scale);
            GetLocationInWindow(_corner);
            float s = RootView!.Width / (float)_pic.Width;
            return (Between(-_corner[0], _left), Between(-_corner[1], _top), Between(s, _scale));
        }
        readonly int[] _corner = new int[2];
        float Between(float a, float b) => a + (b - a) * _open;

        /// <summary>Keeps the picture in the view.</summary>
        void Hold() => (_left, _top, _scale) = Held(_left, _top, _scale);

        (float, float, float) Held(float left, float top, float scale)
        {
            float s = Math.Clamp(scale, _fit, _fit * 8), w = _pic.Width * s, h = _pic.Height * s;
            return (MathF.Round(w <= Width ? (Width - w) / 2 : Math.Clamp(left, Width - w - 24 * _dp, 24 * _dp)),
                MathF.Round(h <= Height ? (Height - h) / 2 : Math.Clamp(top, Height - h - 24 * _dp, 24 * _dp)), s);
        }

        void ZoomTo(float scale, float x, float y)
        {
            float to = Math.Clamp(scale, _fit, _fit * 8), k = to / _scale;
            _left = x - (x - _left) * k; _top = y - (y - _top) * k; _scale = to;
            Hold();
            Moved();
        }

        void Moved()
        {
            _all.Visibility = IsClose && !_leaving ? ViewStates.Visible : ViewStates.Gone;
            _sheet.Fresh();
        }

        /// <summary>Goes there softly.</summary>
        void Fly((float Left, float Top, float Scale) to, long ms = 230)
        {
            _going?.Cancel();
            var (l, t, s) = (_left, _top, _scale);
            _going = Run(0, 1, ms, k => { (_left, _top, _scale) = (l + (to.Left - l) * k, t + (to.Top - t) * k, s + (to.Scale - s) * k); Moved(); });
        }

        /// <summary>Closer in two steps, the place that was tapped to the middle; then back to the whole.</summary>
        void Closer(float x, float y)
        {
            float at = _scale / _fit;
            if (at > 3.6f) { Whole(); return; }
            float to = _fit * (at < 1.7f ? 2.2f : 4.6f), k = to / _scale;
            Fly(Held(Width / 2f - (x - _left) * k, Height / 2f - (y - _top) * k, to));
        }

        public bool Whole()
        {
            if (!IsClose) return false;
            Fly(Held(0, 0, _fit));
            return true;
        }

        // ------------------------------------------------------------------ fingers

        enum Doing { Nothing, Line, Hand }
        Doing _doing;
        int _finger;
        float _x0, _y0, _px, _py, _far, _most;
        long _t0;
        VelocityTracker? _speed;

        /// <summary>Where the finger has gone, in dp of the home screen.</summary>
        readonly List<V2> _way = [];
        long _looked;

        V2 Place(float x, float y) => new((x - _left) / _scale / _density, (y - _top) / _scale / _density);
        /// <summary>The rubber is as large as a finger, so it is finer the closer the picture is; so is the trembling of the finger.</summary>
        double Rubber => 15 * _dp / _scale / _density;
        double Calm => 3.2 * _dp / _scale / _density;

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e is null) return false;
            if (!Ready || _leaving || _open < 1) return true;
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                    RequestUnbufferedDispatch(e);                       // each place of the finger as soon as it is known
                    _going?.Cancel();
                    (_finger, _x0, _y0, _t0, _most) = (e.GetPointerId(0), e.GetX(), e.GetY(), e.EventTime, 0);
                    if (Does == Tool.Move) { Take(e); break; }
                    _doing = Doing.Line; _way.Clear(); _way.Add(Place(_x0, _y0));
                    _pen.Begin(_x0, _y0, Does == Tool.Rub);
                    break;
                case MotionEventActions.PointerDown:
                    // A second finger moves the picture; but once a line is on its way, it is only the hand that has touched the screen.
                    if (_doing == Doing.Line && (_most < 28 * _dp || e.EventTime - _t0 < 180)) { _pen.Drop(); _way.Clear(); Take(e); }
                    else if (_doing == Doing.Hand) Take(e);
                    break;
                case MotionEventActions.Move:
                    if (_doing == Doing.Hand) { Move(e); break; }
                    if (_doing != Doing.Line || e.FindPointerIndex(_finger) is not (>= 0 and var i)) break;
                    for (int h = 0; h < e.HistorySize; h++) Go(e.GetHistoricalX(i, h), e.GetHistoricalY(i, h));
                    Go(e.GetX(i), e.GetY(i));
                    Foresee(e.EventTime);
                    break;
                case MotionEventActions.PointerUp:
                    if (_doing == Doing.Hand) Take(e);
                    else if (_doing == Doing.Line && e.GetPointerId(e.ActionIndex) == _finger) End(e, e.ActionIndex);
                    break;
                case MotionEventActions.Up:
                    if (_doing == Doing.Line) End(e, 0); else if (_doing == Doing.Hand) LetGo(e);
                    _doing = Doing.Nothing;
                    break;
                case MotionEventActions.Cancel:
                    // The phone wants the finger for something else. A long line was meant all the same.
                    if (_doing == Doing.Line && _most > 28 * _dp) End(null, 0); else _pen.Drop();
                    _way.Clear(); _doing = Doing.Nothing;
                    break;
            }
            return true;
        }

        void Go(float x, float y)
        {
            _most = Math.Max(_most, Math.Max(Math.Abs(x - _x0), Math.Abs(y - _y0)));
            if (!_pen.Go(x, y)) return;
            _way.Add(Place(x, y));
        }

        /// <summary>Shows while the finger still moves what will be chosen when it goes up.</summary>
        void Foresee(long now)
        {
            if (Does != Tool.Draw || _most < 6 * _dp || now - _looked < 45) return;
            _looked = now;
            var s = MarkStroke.Of(_way, Calm, Found, Marks.Now);
            var things = s.What == MarkStroke.Kind.Things ? s.Marks : [];
            if (things.Count > _pen.Chosen.Count) PerformHapticFeedback(FeedbackConstants.ClockTick);
            _pen.Chosen = things;
        }

        void End(MotionEvent? e, int i)
        {
            _doing = Doing.Nothing;
            if (e is not null) Go(e.GetX(i), e.GetY(i));
            long took = e is null ? 1000 : e.EventTime - _t0;
            _pen.Drop();
            if (_most < 5 * _dp || (_most < 10 * _dp && took < 400)) Tapped(Place(_x0, _y0));
            else if (Does == Tool.Rub) { if (Marks.Rub(_way, Rubber)) Renew(); }
            else
            {
                var s = MarkStroke.Of(_way, Calm, Found, Marks.Now, _finder!.At, _finder.Inside);
                if (Marks.Take(s)) Renew();
                else if (s.What == MarkStroke.Kind.Had) { Says?.Invoke(Lang.T("There is snow here already. Tap it to take it off.", "ตรงนี้มีหิมะอยู่แล้ว แตะที่จุดนั้นถ้าไม่เอา")); _way.Clear(); return; }
            }
            _way.Clear();
            Changed?.Invoke();
        }

        void Tapped(V2 at)
        {
            bool hit = Marks.Take(at.X, at.Y);
            if (!hit && Does == Tool.Draw && (Found.FirstOrDefault(m => m.Holds(at.X, at.Y)) ?? _finder!.At(at.X, at.Y)) is { } m) { Marks.Put(m); hit = true; }
            if (!hit) return;
            PerformHapticFeedback(FeedbackConstants.ClockTick);
            Renew();
        }

        /// <summary>The fingers take hold of the picture, all that are down (but not the one that is going up).</summary>
        void Take(MotionEvent e)
        {
            _doing = Doing.Hand;
            (_px, _py, _far, _) = Middle(e);
            (_speed ??= VelocityTracker.Obtain())?.Clear();
        }

        (float X, float Y, float Far, int N) Middle(MotionEvent e)
        {
            int skip = e.ActionMasked == MotionEventActions.PointerUp ? e.ActionIndex : -1, n = 0;
            float x = 0, y = 0, far = 0;
            for (int i = 0; i < e.PointerCount; i++) if (i != skip) { x += e.GetX(i); y += e.GetY(i); n++; }
            x /= n; y /= n;
            for (int i = 0; i < e.PointerCount; i++) if (i != skip) far += MathF.Sqrt((e.GetX(i) - x) * (e.GetX(i) - x) + (e.GetY(i) - y) * (e.GetY(i) - y));
            return (x, y, far / n, n);
        }

        void Move(MotionEvent e)
        {
            _speed?.AddMovement(e);
            var (x, y, far, n) = Middle(e);
            _most = Math.Max(_most, n > 1 ? 99 * _dp : Math.Max(Math.Abs(x - _x0), Math.Abs(y - _y0)));
            if (_most < 5 * _dp) return;
            _left += x - _px; _top += y - _py;
            ZoomTo(n > 1 && _far > 4 * _dp ? _scale * far / _far : _scale, x, y);
            (_px, _py, _far) = (x, y, far);
        }

        void LetGo(MotionEvent e)
        {
            if (_most < 10 * _dp && e.EventTime - _t0 < 400) { Closer(_x0, _y0); return; }
            if (!IsClose || _speed is not { } v) return;
            v.ComputeCurrentVelocity(1000, 6000 * _dp);
            float vx = v.XVelocity, vy = v.YVelocity;
            if (vx * vx + vy * vy > 90 * _dp * 90 * _dp) Fly(Held(_left + vx * .16f, _top + vy * .16f, _scale), 420);
        }

        // ------------------------------------------------------------------ the picture

        readonly Paint _p = new(PaintFlags.AntiAlias) { StrokeCap = Paint.Cap.Round, StrokeJoin = Paint.Join.Round };
        readonly Paint _photo = new(PaintFlags.FilterBitmap | PaintFlags.AntiAlias);

        /// <summary>The picture, its marks and their snow, on a canvas that is already moved and enlarged by <paramref name="scale"/>.</summary>
        void Show(Canvas c, float scale)
        {
            if (_photo.Shader is null) _photo.SetShader(new BitmapShader(_pic, Shader.TileMode.Clamp!, Shader.TileMode.Clamp!));
            float round = 16 * _dp / _fit * Math.Clamp(_open, 0, 1);
            c.DrawRoundRect(0, 0, _pic.Width, _pic.Height, round, round, _photo);
            if (!Ready || _lit <= 0) return;
            c.Save();
            if (_lit < 1) c.ClipRect(0, 0, _pic.Width, _lit * _pic.Height);
            // The lines go when the picture goes back; the snow stays.
            float lines = _leaving ? Math.Clamp(_open * 2 - 1, 0, 1) : 1;
            double now = Launcher.Now;
            if (lines > 0)
            {
                _p.SetStyle(Paint.Style.Stroke);
                foreach (var m in Marks.Now)
                {
                    var (_, line, born) = _known[m];
                    _p.StrokeWidth = 3.6f * _dp / scale; _p.Color = Color.Argb((int)(120 * lines), 10, 24, 40); c.DrawPath(line, _p);
                    _p.StrokeWidth = 1.8f * _dp / scale; _p.Color = Color.Argb((int)(255 * lines), _ui.Teal.R, _ui.Teal.G, _ui.Teal.B); c.DrawPath(line, _p);
                    // New ones light up: where the light has just passed, or just drawn.
                    double age = _lit < 1 ? (_lit - m.Y0 * _density / _pic.Height) * 1.6 : (now - born) / .35;
                    if (age is < 0 or > 1) continue;
                    _p.StrokeWidth = (float)(1.8 + 4 * age) * _dp / scale; _p.Color = Color.Argb((int)(230 * (1 - age) * lines), 235, 255, 252); c.DrawPath(line, _p);
                    if (_lit >= 1) _sheet.Soon();
                }
            }
            _scene.Begin();
            _scene.Caps(c, _w, 0, _pic.Width / (double)_density);
            c.Restore();
        }

        /// <summary>The light on its way down.</summary>
        void Beam(Canvas c)
        {
            if (_beam < 0 || _leaving) return;
            float tall = 90 * _dp / _fit, y = _beam * (_pic.Height + tall * .3f);
            _shine ??= Light(tall);
            c.Save();
            c.ClipRect(0, 0, _pic.Width, _pic.Height);
            c.Translate(0, y - tall);
            c.DrawRect(0, 0, _pic.Width, tall, _shine);
            c.Restore();
        }
        Paint? _shine;

        Paint Light(float tall)
        {
            var p = new Paint();
            var t = _ui.Teal;
            p.SetShader(new LinearGradient(0, 0, 0, tall, [Color.Argb(0, t.R, t.G, t.B).ToArgb(), Color.Argb(90, t.R, t.G, t.B).ToArgb(), Color.Argb(210, 230, 255, 252).ToArgb(), Color.Argb(0, 255, 255, 255).ToArgb()], [0, .8f, .965f, 1], Shader.TileMode.Clamp!));
            return p;
        }

        /// <summary>The outline of a mark in the picture, as a soft line.</summary>
        Path Outline(HomeMark m)
        {
            var line = new Path();
            var v = new List<(float X, float Y)>();
            for (int i = 0; i < m.Top.Count; i++) v.Add(((float)(m.X0 + i * m.Step) * _density, m.Top[i] * _density));
            line.MoveTo(v[0].X, v[0].Y);
            Along(line, v);
            if (m.Low is not { } low) return line;
            v.Clear();
            for (int i = low.Count - 1; i >= 0; i--) v.Add(((float)(m.X0 + i * m.Step) * _density, low[i] * _density));
            line.LineTo(v[0].X, v[0].Y);
            Along(line, v);
            line.Close();
            return line;
        }

        static void Along(Path line, List<(float X, float Y)> v)
        {
            for (int i = 1; i < v.Count - 1; i++) line.QuadTo(v[i].X, v[i].Y, (v[i].X + v[i + 1].X) / 2, (v[i].Y + v[i + 1].Y) / 2);
            line.LineTo(v[^1].X, v[^1].Y);
        }

        /// <summary>
        /// The picture with its marks. It is painted anew only when it moves or changes; while the finger draws it stays as it is, and only what
        /// lies above it is painted.
        /// </summary>
        sealed class Sheet : View
        {
            readonly Board _b;
            public Sheet(Context c, Board b) : base(c) => _b = b;

            public void Fresh()
            {
                bool still = _b._open >= 1 && _b._beam < 0 && _b._going is not { IsRunning: true } && _b._doing != Doing.Hand;
                var kind = still ? LayerType.Hardware : LayerType.None;
                if (LayerType != kind) SetLayerType(kind, null);
                Invalidate();
            }

            public void Soon() => PostInvalidateOnAnimation();

            protected override void OnDraw(Canvas c)
            {
                if (_b._pic.IsRecycled || _b._closed) return;
                var (left, top, scale) = _b.At();
                c.Save();
                if (_b._open >= 1) c.ClipRect(0, 0, Width, Height);
                c.Translate(left, top); c.Scale(scale, scale);
                _b._photo.FilterBitmap = scale < 3;
                _b.Show(c, scale);
                _b.Beam(c);
                c.Restore();
            }
        }

        /// <summary>What the finger is drawing, what will be chosen by it, and a glass that shows what is under it.</summary>
        sealed class Pen : View
        {
            const int Piece = 14;
            readonly Board _b;
            readonly float _dp;
            /// <summary>The line in pieces: only the last one still grows, the others need not be thought of again.</summary>
            readonly List<Path> _pieces = [];
            readonly Path _ring = new();
            readonly Paint _p = new(PaintFlags.AntiAlias) { StrokeCap = Paint.Cap.Round, StrokeJoin = Paint.Join.Round };
            readonly Paint _wipe = new(PaintFlags.AntiAlias | PaintFlags.FilterBitmap) { StrokeCap = Paint.Cap.Round, StrokeJoin = Paint.Join.Round };
            BitmapShader? _under;
            float _x, _y, _x0, _y0, _glass, _pace;
            int _n;
            double _at, _drawn;
            bool _on, _moved, _rub;

            public IReadOnlyList<HomeMark> Chosen { get; set { if (field.Count == 0 && value.Count == 0) return; field = value; Invalidate(); } } = [];

            public Pen(Context c, Board b) : base(c) { _b = b; _dp = b._dp; }

            public void Begin(float x, float y, bool rub)
            {
                (_on, _moved, _rub, _glass, _pace, _n, _at) = (true, false, rub, 0, 0, 0, Launcher.Now);
                (_x, _y, _x0, _y0) = (x, y, x, y);
                Forget();
                var first = new Path(); first.MoveTo(x, y); _pieces.Add(first);
                if (!rub) return;
                _under ??= new BitmapShader(_b._pic, Shader.TileMode.Clamp!, Shader.TileMode.Clamp!);
                using var m = new Matrix(); m.SetScale(_b._scale, _b._scale); m.PostTranslate(_b._left, _b._top);
                _under.SetLocalMatrix(m);
                _wipe.SetShader(_under); _wipe.SetStyle(Paint.Style.Stroke);
                _wipe.StrokeWidth = 30 * _dp;
            }

            /// <summary>The finger is here now. False = that is where it was.</summary>
            public bool Go(float x, float y)
            {
                float dx = x - _x, dy = y - _y, d = MathF.Sqrt(dx * dx + dy * dy);
                if (!_on || d < 1) return false;
                // From middle to middle, with the places themselves as handles: a soft line.
                float mx = (_x + x) / 2, my = (_y + y) / 2;
                _pieces[^1].QuadTo(_x, _y, mx, my);
                if (++_n % Piece == 0) { var next = new Path(); next.MoveTo(mx, my); _pieces.Add(next); }
                double now = Launcher.Now;
                float speed = d / _dp / (float)Math.Max(.004, now - _at);
                _pace += (speed - _pace) * .2f; _at = now;
                (_x, _y) = (x, y);
                _moved |= MathF.Abs(x - _x0) + MathF.Abs(y - _y0) > 4 * _dp;
                Invalidate();
                return true;
            }

            public void Drop() { _on = false; Chosen = []; Forget(); Invalidate(); }

            void Forget() { foreach (var p in _pieces) p.Dispose(); _pieces.Clear(); }

            protected override void OnDraw(Canvas c)
            {
                if (!_on || !_moved || _b._closed || _b._pic.IsRecycled) return;
                Line(c);
                // The glass comes when the finger goes slowly or rests, as it does where it matters.
                double now = Launcher.Now, pace = _pace * Math.Exp(-(now - _at) / .15);
                float want = pace < 240 ? 1 : 0, step = (float)(1 - Math.Exp(-Math.Clamp(now - _drawn, .008, .1) / .06));
                _drawn = now;
                _glass += (want - _glass) * step;
                if (Math.Abs(want - _glass) > .02f || want == 0) PostInvalidateOnAnimation();
                if (_glass > .06f) Glass(c);
            }

            void Line(Canvas c)
            {
                if (Chosen.Count > 0)
                {
                    c.Save(); c.Translate(_b._left, _b._top); c.Scale(_b._scale, _b._scale);
                    var t = _b._ui.Teal;
                    foreach (var m in Chosen)
                    {
                        using var line = _b.Outline(m);
                        _p.SetStyle(Paint.Style.Fill); _p.Color = Color.Argb(80, t.R, t.G, t.B); c.DrawPath(line, _p);
                        _p.SetStyle(Paint.Style.Stroke); _p.StrokeWidth = 2.6f * _dp / _b._scale; _p.Color = Color.Rgb(235, 255, 252); c.DrawPath(line, _p);
                    }
                    c.Restore();
                }
                if (_rub)
                {
                    // Painted with the picture itself, so that marks and snow are gone where the finger has been.
                    foreach (var p in _pieces) c.DrawPath(p, _wipe);
                    c.DrawLine(_x, _y, _x + .1f, _y, _wipe);
                    _p.SetStyle(Paint.Style.Stroke); _p.StrokeWidth = 2 * _dp; _p.Color = Color.Argb(230, 255, 180, 120);
                    c.DrawCircle(_x, _y, 15 * _dp, _p);
                    return;
                }
                _p.SetStyle(Paint.Style.Stroke);
                _p.StrokeWidth = 5.6f * _dp; _p.Color = Color.Rgb(26, 34, 52);
                foreach (var p in _pieces) c.DrawPath(p, _p);
                _p.StrokeWidth = 3.4f * _dp; _p.Color = Color.Rgb(255, 214, 90);
                foreach (var p in _pieces) c.DrawPath(p, _p);
            }

            void Glass(Canvas c)
            {
                const float Larger = 1.9f;
                float r = 50 * _dp * _glass, away = 92 * _dp, gx = Math.Clamp(_x, 54 * _dp, Width - 54 * _dp), gy = _y - away;
                // No room above the finger: beside it.
                if (gy < 54 * _dp) (gx, gy) = (_x > Width / 2f ? _x - away : _x + away, Math.Max(54 * _dp, gy));
                _ring.Reset(); _ring.AddCircle(gx, gy, r, Path.Direction.Cw!);
                c.Save();
                c.ClipPath(_ring);
                c.DrawColor(_b._ui.Back);
                c.Translate(gx - _x * Larger, gy - _y * Larger); c.Scale(Larger, Larger);
                c.Save();
                c.Translate(_b._left, _b._top); c.Scale(_b._scale, _b._scale);
                _b.Show(c, _b._scale * Larger);
                c.Restore();
                Line(c);
                c.Restore();
                _p.SetStyle(Paint.Style.Stroke); _p.StrokeWidth = 5 * _dp; _p.Color = Color.Argb(110, 0, 0, 0); c.DrawCircle(gx, gy, r, _p);
                _p.StrokeWidth = 2.6f * _dp; _p.Color = Color.Rgb(255, 252, 246); c.DrawCircle(gx, gy, r, _p);
            }
        }
    }
}
