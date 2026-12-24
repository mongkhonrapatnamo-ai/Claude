using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using CatPet.Engine;
using Orientation = Android.Widget.Orientation;
using Paint = Android.Graphics.Paint;
using Path = Android.Graphics.Path;

namespace Mewander;

/// <summary>
/// A picture of the home screen on which the user marks what snow is to lie on: draw round something or along its edge, rub out, tap to add
/// or take off, two fingers to come closer. It is used over the real home screen (<see cref="MarkService"/>) and for a screenshot
/// (<see cref="IconsActivity"/>).
/// </summary>
sealed class MarkEditor : LinearLayout
{
    /// <summary>What finds things in the picture: all at once, under a tap, and inside a line drawn round something.</summary>
    public sealed record Finder(IReadOnlyList<HomeMark> Found, Func<double, double, HomeMark?> At, Func<IReadOnlyList<V2>, HomeMark?> Inside);

    public event Action<IReadOnlyList<HomeMark>>? Saved;
    public event Action? Cancelled;

    readonly Ui _ui;
    readonly Board _board;
    readonly TextView _hint;
    readonly Finder _finder;
    readonly TextView[] _tools = new TextView[6];

    /// <param name="page">The page's number as people count (1 = the first), or 0 to leave it out.</param>
    /// <param name="density">Pixels of the picture for each dp of the screen.</param>
    /// <param name="before">What is marked there already; null = begin with what was found.</param>
    /// <param name="bottom">How much the phone's own buttons take at the bottom (screen pixels), <paramref name="top"/> its bar at the top.</param>
    public MarkEditor(Context c, Options o, Bitmap picture, float density, Finder finder, IEnumerable<HomeMark>? before, int page, int top, int bottom) : base(c)
    {
        _ui = new Ui(c, dark: true); _finder = finder;
        Orientation = Orientation.Vertical;
        SetBackgroundColor(_ui.Back);
        SetPadding(0, top, 0, bottom);
        _board = new Board(c, o, picture, density, finder, _ui.Teal);
        _board.Marks.Start(before ?? finder.Found);
        _board.Changed += Tell;
        AddView(_board, new LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));

        var low = _ui.Column();
        low.SetPadding(_ui.Dp(12), _ui.Dp(6), _ui.Dp(12), _ui.Dp(8));
        _hint = _ui.Text("", 13, _ui.Faint);
        _hint.Gravity = GravityFlags.Center; _hint.SetLines(2);
        low.AddView(_hint, _ui.Wide());
        var row = new LinearLayout(c);
        (int Icon, string Name, Action Do)[] all =
        [
            (Resource.Drawable.ic_pen, Lang.T("Draw", "วาด"), () => With(rub: false)),
            (Resource.Drawable.ic_rubber, Lang.T("Rub out", "ลบ"), () => With(rub: true)),
            (Resource.Drawable.ic_undo, Lang.T("Undo", "ย้อน"), () => { _board.Marks.Undo(); _board.Refresh(); }),
            (Resource.Drawable.ic_zoom, Lang.T("Zoom", "ซูม"), () => _board.Closer()),
            (Resource.Drawable.ic_find, Lang.T("Find", "หาให้"), () => { _board.Marks.Set(finder.Found); _board.Refresh(); }),
            (Resource.Drawable.ic_clear, Lang.T("Clear", "ล้าง"), () => { _board.Marks.Set([]); _board.Refresh(); }),
        ];
        for (int i = 0; i < all.Length; i++)
        {
            var (icon, name, act) = all[i];
            var t = _tools[i] = _ui.Text(name, 12, _ui.Ink);
            t.Gravity = GravityFlags.CenterHorizontal; t.SetSingleLine(true); t.SetPadding(0, _ui.Dp(7), 0, 0);
            var d = c.GetDrawable(icon)!; d.SetBounds(0, 0, _ui.Dp(26), _ui.Dp(26));
            t.SetCompoundDrawables(null, d, null, null);
            t.Click += (_, _) => act();
            row.AddView(t, new LayoutParams(0, _ui.Dp(58), 1) { LeftMargin = _ui.Dp(2), RightMargin = _ui.Dp(2) });
        }
        low.AddView(row, _ui.Wide(4));
        var last = new LinearLayout(c);
        last.AddView(_ui.Button(Lang.T("Cancel", "ยกเลิก"), false, () => Cancelled?.Invoke()), new LayoutParams(0, _ui.Dp(50), 1) { RightMargin = _ui.Dp(10) });
        last.AddView(_ui.Button(page > 0 ? Lang.T($"Save page {page}", $"บันทึกหน้า {page}") : Lang.T("Save", "บันทึก"), true, Save), new LayoutParams(0, _ui.Dp(50), 1.6f));
        low.AddView(last, _ui.Wide(6));
        AddView(low, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        With(rub: false);
    }

    public void Save() => Saved?.Invoke(_board.Marks.Now);

    /// <summary>The back key: first back to the whole picture, then out. True = it was used here.</summary>
    public bool Back() => _board.Whole();

    public void Close() => _board.Close();

    void With(bool rub) { _board.Rubbing = rub; Tell(); }

    void Tell()
    {
        for (int i = 0; i < _tools.Length; i++)
        {
            bool on = i == 0 ? !_board.Rubbing : i == 1 ? _board.Rubbing : i == 3 && _board.IsClose, off = (i == 2 && !_board.Marks.CanUndo) || (i == 4 && _finder.Found.Count == 0) || (i == 5 && _board.Marks.Now.Count == 0);
            var ink = on ? _ui.Teal : off ? Color.Argb(90, _ui.Faint.R, _ui.Faint.G, _ui.Faint.B) : _ui.Ink;
            _tools[i].SetTextColor(ink);
            _tools[i].CompoundDrawableTintList = ColorStateList.ValueOf(ink);
            _tools[i].Background = _ui.Round(on ? _ui.Soft : _ui.Back, 14, press: true);
            _tools[i].Selected = on; _tools[i].Enabled = !off;
        }
        int n = _board.Marks.Now.Count;
        string many = Lang.T($"{n} marked", $"{n} จุด");
        _hint.Text = _board.Rubbing
            ? Lang.T($"{many} · Rub over the snow you do not want, or tap a mark. Two fingers: zoom and move.", $"{many} · ถูตรงที่ไม่เอาหิมะ หรือแตะที่จุดนั้น ใช้สองนิ้วซูมและเลื่อนได้")
            : Lang.T($"{many} · Draw round a thing, or a line where snow should lie. Tap: on or off. Two fingers: zoom.", $"{many} · วาดวงรอบสิ่งที่ต้องการ หรือลากเส้นตรงที่อยากให้หิมะเกาะ แตะเพื่อใส่หรือเอาออก สองนิ้วคือซูม");
    }

    /// <summary>The picture with the marks and their snow.</summary>
    sealed class Board : View
    {
        public readonly HomeMarks Marks = new();
        public bool Rubbing;
        /// <summary>The marks, or how close the picture is, have changed.</summary>
        public event Action? Changed;

        readonly Bitmap _pic;
        readonly Finder _finder;
        /// <summary>Screen pixels, and pixels of the picture, for each dp.</summary>
        readonly float _dp, _density;
        readonly Paint _photo = new(PaintFlags.FilterBitmap), _p = new(PaintFlags.AntiAlias) { StrokeCap = Paint.Cap.Round, StrokeJoin = Paint.Join.Round };
        readonly Color _teal;
        readonly CatWorld _w = new() { ReducedMotion = true };
        readonly Scene _scene;
        readonly Dictionary<HomeMark, string> _ids = [];
        int _next;
        /// <summary>How the picture lies in the view: x = left + picture x * scale. <see cref="_fit"/> = the scale at which all of it is seen.</summary>
        float _left, _top, _scale = 1, _fit = 1;

        /// <summary>What the finger has drawn so far, in dp of the home screen.</summary>
        readonly List<V2> _path = [];
        bool _down, _moved, _pinch;
        float _x0, _y0, _px, _py, _far;

        public Board(Context c, Options o, Bitmap pic, float density, Finder finder, Color teal) : base(c)
        {
            _pic = pic; _density = density; _finder = finder; _teal = teal;
            _dp = c.Resources!.DisplayMetrics!.Density;
            _scene = new Scene(density) { Zoomed = true };
            double wide = pic.Width / (double)density, high = pic.Height / (double)density;
            _w.Scale = Math.Clamp(o.Size, .5, 2);
            _w.SetScreens([new ScreenArea(0, new RectD(0, 0, wide, high), new RectD(0, 0, wide, high))]);
            _w.Snow.Style = o.SoftSnow ? SnowStyle.Soft : SnowStyle.Pixel; _w.Snow.Caps = SnowCaps.Front; _w.Snow.Settled = true; _w.Snow.On = true;
        }

        public bool IsClose => _scale > _fit * 1.05f;

        public void Refresh()
        {
            var now = Marks.Now;
            foreach (var gone in _ids.Keys.Where(m => !now.Contains(m)).ToList()) { _scene.Forget(_ids[gone]); _ids.Remove(gone); }
            foreach (var m in now) if (!_ids.ContainsKey(m)) _ids[m] = "m" + _next++;
            _w.SetSurfaces(now.Select(m => m.ToSurface(_ids[m])));
            _w.Step(1 / 60.0);
            Invalidate();
            Changed?.Invoke();
        }

        public void Close() => _scene.Dispose();

        // ------------------------------------------------------------------ near and far

        protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
        {
            base.OnSizeChanged(w, h, oldw, oldh);
            _fit = Math.Min((w - 8 * _dp) / _pic.Width, (h - 8 * _dp) / _pic.Height);
            _scale = _fit;
            Hold();
            Refresh();
        }

        /// <summary>Keeps the picture in the view.</summary>
        void Hold()
        {
            _scale = Math.Clamp(_scale, _fit, _fit * 8);
            float w = _pic.Width * _scale, h = _pic.Height * _scale;
            _left = w <= Width ? (Width - w) / 2 : Math.Clamp(_left, Width - w - 24 * _dp, 24 * _dp);
            _top = h <= Height ? (Height - h) / 2 : Math.Clamp(_top, Height - h - 24 * _dp, 24 * _dp);
        }

        void ZoomTo(float scale, float x, float y)
        {
            float to = Math.Clamp(scale, _fit, _fit * 8), k = to / _scale;
            _left = x - (x - _left) * k; _top = y - (y - _top) * k; _scale = to;
            Hold();
            Invalidate();
        }

        /// <summary>For those who do not use two fingers: closer and closer to where the last touch was, then back to the whole.</summary>
        public void Closer()
        {
            float at = _scale / _fit;
            if (at > 3.5f) { Whole(); return; }
            bool known = _x0 > 0 || _y0 > 0;
            float x = known ? _x0 : Width / 2f, y = known ? _y0 : Height / 2f, was = _scale;
            ZoomTo(_fit * (at < 1.6f ? 2 : 4), x, y);
            // The place comes to the middle, so that there is room round it.
            _left += Width / 2f - x; _top += Height / 2f - y;
            (_x0, _y0) = (Width / 2f, Height / 2f);
            Hold(); Invalidate();
            Changed?.Invoke();
        }

        public bool Whole()
        {
            if (!IsClose) return false;
            _scale = _fit; Hold(); Invalidate(); Changed?.Invoke();
            return true;
        }

        // ------------------------------------------------------------------ fingers

        V2 At(float x, float y) => new((x - _left) / _scale / _density, (y - _top) / _scale / _density);
        /// <summary>The rubber is as large as a finger, so it is finer the closer the picture is.</summary>
        double Rubber => 15 * _dp / _scale / _density;

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e is null) return false;
            float x = e.GetX(), y = e.GetY();
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                    (_x0, _y0, _down, _moved, _pinch) = (x, y, true, false, false);
                    _path.Clear(); _path.Add(At(x, y));
                    break;
                case MotionEventActions.PointerDown:
                    // A second finger: nothing is drawn, the picture moves.
                    _down = false; _path.Clear(); Pinch(e, start: true);
                    break;
                case MotionEventActions.PointerUp:
                    Pinch(e, start: true);
                    break;
                case MotionEventActions.Move when _pinch:
                    Pinch(e, start: false);
                    return true;
                case MotionEventActions.Move when _down:
                    if (!_moved && !Far(x, y)) return true;
                    _moved = true;
                    for (int i = 0; i < e.HistorySize; i++) _path.Add(At(e.GetHistoricalX(i), e.GetHistoricalY(i)));
                    _path.Add(At(x, y));
                    break;
                case MotionEventActions.Up when _down:
                    _down = false;
                    // A quick stroke may come without any step in between.
                    _moved |= Far(x, y);
                    if (_moved) { _path.Add(At(x, y)); Drawn(); } else Tapped(At(x, y));
                    _path.Clear();
                    Refresh();
                    return true;
                case MotionEventActions.Up:
                case MotionEventActions.Cancel:
                    _down = _pinch = false; _path.Clear();
                    Changed?.Invoke();
                    break;
            }
            Invalidate();
            return true;
        }

        /// <summary>Too far from where the finger came down for a tap.</summary>
        bool Far(float x, float y) => Math.Abs(x - _x0) + Math.Abs(y - _y0) >= 9 * _dp;

        void Pinch(MotionEvent e, bool start)
        {
            int skip = e.ActionMasked == MotionEventActions.PointerUp ? e.ActionIndex : -1, n = 0;
            float x = 0, y = 0, far = 0;
            for (int i = 0; i < e.PointerCount; i++) if (i != skip) { x += e.GetX(i); y += e.GetY(i); n++; }
            x /= n; y /= n;
            for (int i = 0; i < e.PointerCount; i++) if (i != skip) far += MathF.Sqrt((e.GetX(i) - x) * (e.GetX(i) - x) + (e.GetY(i) - y) * (e.GetY(i) - y));
            far /= n;
            if (!start)
            {
                _left += x - _px; _top += y - _py;
                ZoomTo(n > 1 && _far > 4 * _dp ? _scale * far / _far : _scale, x, y);
            }
            (_px, _py, _far, _pinch) = (x, y, far, true);
        }

        void Tapped(V2 at)
        {
            if (Marks.Take(at.X, at.Y) || Rubbing) return;
            if ((_finder.Found.FirstOrDefault(m => m.Holds(at.X, at.Y)) ?? _finder.At(at.X, at.Y)) is { } m) Marks.Put(m);
        }

        void Drawn()
        {
            if (Rubbing) { Marks.Rub(_path, Rubber); return; }
            if (HomeMark.Drawn(_path) is not { } m) return;
            // Round something: its own edge is meant. A line counts just as it was drawn.
            Marks.Draw(m.IsLine ? m : _finder.Inside(_path) ?? m);
        }

        // ------------------------------------------------------------------ the picture

        protected override void OnDraw(Canvas c)
        {
            if (_pic.IsRecycled) return;
            c.Save();
            c.Translate(_left, _top); c.Scale(_scale, _scale);
            _photo.FilterBitmap = _scale < 2;
            c.DrawBitmap(_pic, 0, 0, _photo);
            _p.SetStyle(Paint.Style.Stroke);
            foreach (var m in Marks.Now)
            {
                using var line = new Path();
                Edge(line, m, m.Top, false);
                if (m.Low is { } low) { Edge(line, m, low, true); line.Close(); }
                _p.StrokeWidth = 3.4f * _dp / _scale; _p.Color = Color.Argb(120, 10, 24, 40); c.DrawPath(line, _p);
                _p.StrokeWidth = 1.6f * _dp / _scale; _p.Color = _teal; c.DrawPath(line, _p);
            }
            _scene.Begin();
            _scene.Caps(c, _w, _ => 0, _pic.Width / (double)_density);
            if (_moved && _path.Count > 1)
            {
                using var line = new Path();
                line.MoveTo(Across(_path[0]), Down(_path[0]));
                foreach (var v in _path.Skip(1)) line.LineTo(Across(v), Down(v));
                if (Rubbing) { _p.StrokeWidth = 2 * (float)Rubber * _density; _p.Color = Color.Argb(120, 255, 150, 90); c.DrawPath(line, _p); }
                else
                {
                    _p.StrokeWidth = 6 * _dp / _scale; _p.Color = Color.Argb(150, 10, 24, 40); c.DrawPath(line, _p);
                    _p.StrokeWidth = 3.4f * _dp / _scale; _p.Color = Color.Rgb(255, 214, 90); c.DrawPath(line, _p);
                }
            }
            c.Restore();
        }

        float Across(V2 v) => (float)v.X * _density;
        float Down(V2 v) => (float)v.Y * _density;

        void Edge(Path line, HomeMark m, IReadOnlyList<float> y, bool back)
        {
            for (int i = 0; i < y.Count; i++)
            {
                int k = back ? y.Count - 1 - i : i;
                float px = (float)(m.X0 + k * m.Step) * _density, py = y[k] * _density;
                if (i == 0 && !back) line.MoveTo(px, py); else line.LineTo(px, py);
            }
        }
    }
}
