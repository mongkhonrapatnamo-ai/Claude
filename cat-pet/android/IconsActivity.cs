using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Widget;
using CatPet.Engine;
using Paint = Android.Graphics.Paint;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>
/// Where the icons are: the user picks a screenshot of the home screen, the app finds the icons in it, and a finger puts right what is
/// wrong. Android tells no app where the icons of another one stand. The picture is only looked at here and is not kept.
/// </summary>
[Activity(Name = "app.mewander.cat.IconsActivity", ScreenOrientation = ScreenOrientation.Portrait, Exported = false,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public sealed class IconsActivity : Activity
{
    public const string PageExtra = "page";
    Options _o = null!;
    Ui _ui = null!;
    int _page;
    Marks? _marks;
    TextView _count = null!;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _o = Home.Options(this);
        _ui = new Ui(this);
        _page = Math.Clamp(Intent!.GetIntExtra(PageExtra, 0), 0, _o.Pages.Count - 1);
        Window!.DecorView.SetBackgroundColor(_ui.Back);
        if (Intent.Data is { } picture) Find(picture); else Finish();
    }

    async void Find(Uri from)
    {
        var wait = _ui.Column();
        wait.SetGravity(GravityFlags.Center);
        wait.AddView(new ProgressBar(this), new LinearLayout.LayoutParams(_ui.Dp(56), _ui.Dp(56)));
        var text = _ui.Text(Lang.T("Looking for the icons…", "กำลังหาไอคอน…"), 16, _ui.Ink); text.Gravity = GravityFlags.Center;
        wait.AddView(text, _ui.Wide(12));
        SetContentView(wait);
        var size = ScreenSize.Of(this, WindowManager!);
        var (pic, found) = await Task.Run(() =>
        {
            if (Backdrop.Read(this, from, 2400) is not { } b) return (null, null);
            var px = new int[b.Width * b.Height];
            b.GetPixels(px, 0, b.Width, 0, 0, b.Width, b.Height);
            try { return (b, new HomePicture((uint[])(object)px, b.Width, b.Height)); }
            catch (ArgumentException) { return ((Bitmap?)null, (HomePicture?)null); }
        });
        if (IsDestroyed) { pic?.Recycle(); return; }
        // A screenshot has the shape of the screen. Anything else would put the snow in wrong places.
        bool shape = pic is not null && Math.Abs(pic.Height / (double)pic.Width / (size.Height / (double)size.Width) - 1) < .025;
        if (pic is null || found is null || !shape)
        {
            Toast.MakeText(this, pic is null ? Lang.T("This picture cannot be opened", "เปิดรูปนี้ไม่ได้")
                : Lang.T("Choose a screenshot of this phone's home screen, not cut", "เลือกภาพแคปหน้าจอหลักของเครื่องนี้ แบบที่ไม่ได้ครอป"), ToastLength.Long)!.Show();
            pic?.Recycle();
            Finish();
            return;
        }
        Show(pic, found);
    }

    void Show(Bitmap pic, HomePicture found)
    {
        var root = _ui.Column();
        root.SetPadding(_ui.Dp(16), _ui.Dp(8), _ui.Dp(16), _ui.Dp(12));
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(35)) Window!.SetDecorFitsSystemWindows(false);
            root.SetOnApplyWindowInsetsListener(new MainActivity.Edges(_ui.Dp(16), _ui.Dp(8)));
        }
        else root.SetFitsSystemWindows(true);
        root.AddView(_ui.Text(_o.Pages.Count > 1 ? Lang.T($"Icons on page {_page + 1}", $"ไอคอนหน้าที่ {_page + 1}") : Lang.T("Your icons", "ไอคอนของคุณ"), 20, _ui.Ink, bold: true), _ui.Wide());
        root.AddView(_ui.Text(Lang.T("Snow will lie on everything marked. Tap an icon to add it or take it off. For a search bar or widget, drag a finger along its upper edge.",
            "หิมะจะเกาะทุกจุดที่มีกรอบ แตะไอคอนเพื่อเพิ่มหรือเอาออก ถ้าเป็นช่องค้นหาหรือวิดเจ็ต ให้ลากนิ้วไปตามขอบบนของมัน"), 14, _ui.Faint), _ui.Wide(2));
        _marks = new Marks(this, pic, found, _ui.Teal);
        _marks.Boxes.AddRange(found.Found);
        _marks.Moved += Count;
        root.AddView(_marks, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1) { TopMargin = _ui.Dp(8) });
        _count = _ui.Text("", 14, _ui.Faint); _count.Gravity = GravityFlags.Center;
        root.AddView(_count, _ui.Wide(6));
        var row = new LinearLayout(this);
        row.AddView(_ui.Button(Lang.T("Cancel", "ยกเลิก"), false, Finish), new LinearLayout.LayoutParams(0, _ui.Dp(52), 1) { RightMargin = _ui.Dp(10) });
        row.AddView(_ui.Button(Lang.T("Save", "บันทึก"), true, Save), new LinearLayout.LayoutParams(0, _ui.Dp(52), 1.6f));
        root.AddView(row, _ui.Wide(6));
        SetContentView(root);
        Count();
    }

    void Count() => _count.Text = Lang.T($"{_marks!.Boxes.Count} marked", $"ทำเครื่องหมายแล้ว {_marks.Boxes.Count} จุด");

    void Save()
    {
        var size = ScreenSize.Of(this, WindowManager!);
        float density = Resources!.DisplayMetrics!.Density;
        double wide = size.Width / density, k = wide / _marks!.Picture.Width;
        // Marks from another display size are brought to this one first.
        if (Math.Abs(_o.PagesFor - wide) > .5)
        {
            for (int p = 0; p < _o.Pages.Count; p++) _o.Pages[p] = [.. _o.Spots(p, wide)];
            _o.PagesFor = wide;
        }
        _o.Pages[_page] = [.. _marks.Boxes.Select(r => new RectD(r.X0 * k, r.Y0 * k, r.X1 * k, r.Y1 * k))];
        _o.OnIcons = true;
        Home.Save(this);
        Toast.MakeText(this, Lang.T("Saved. Look at your home screen.", "บันทึกแล้ว ลองกลับไปดูหน้าจอหลักได้เลย"), ToastLength.Long)!.Show();
        Finish();
    }

    protected override void OnPause() { Check.Save(Window!.DecorView, "icons"); base.OnPause(); }
    protected override void OnDestroy() { _marks?.Picture.Recycle(); base.OnDestroy(); }

    /// <summary>The screenshot with a frame, and some snow, on every place marked.</summary>
    sealed class Marks(Context c, Bitmap pic, HomePicture found, Color teal) : View(c)
    {
        public readonly Bitmap Picture = pic;
        /// <summary>In pixels of the picture.</summary>
        public readonly List<RectD> Boxes = [];
        public event Action? Moved;
        readonly float _density = c.Resources!.DisplayMetrics!.Density;
        readonly Paint _p = new(PaintFlags.AntiAlias | PaintFlags.FilterBitmap);
        float _k = 1, _left, _top, _x0, _y0, _x, _y;
        bool _drag, _down;

        protected override void OnDraw(Canvas canvas)
        {
            if (Picture.IsRecycled) return;
            _k = Math.Min(Width / (float)Picture.Width, Height / (float)Picture.Height);
            (_left, _top) = ((Width - Picture.Width * _k) / 2, (Height - Picture.Height * _k) / 2);
            canvas.DrawBitmap(Picture, null, new RectF(_left, _top, _left + Picture.Width * _k, _top + Picture.Height * _k), _p);
            foreach (var b in Boxes)
            {
                float x0 = _left + (float)b.X0 * _k, x1 = _left + (float)b.X1 * _k, y0 = _top + (float)b.Y0 * _k, y1 = _top + (float)b.Y1 * _k, r = Math.Min(12 * _density, (y1 - y0) / 3);
                _p.SetStyle(Paint.Style.Stroke); _p.StrokeWidth = 2 * _density; _p.Color = teal;
                canvas.DrawRoundRect(x0, y0, x1, y1, r, r, _p);
                _p.SetStyle(Paint.Style.Fill); _p.Color = Color.White;
                canvas.DrawRoundRect(x0 - _density, y0 - 5 * _density, x1 + _density, y0 + 3 * _density, 4 * _density, 4 * _density, _p);
                _p.SetStyle(Paint.Style.Stroke); _p.StrokeWidth = _density; _p.Color = Color.Argb(150, 120, 150, 200);
                canvas.DrawRoundRect(x0 - _density, y0 - 5 * _density, x1 + _density, y0 + 3 * _density, 4 * _density, 4 * _density, _p);
            }
            if (_drag)
            {
                _p.SetStyle(Paint.Style.Stroke); _p.StrokeWidth = 5 * _density; _p.Color = Color.Argb(190, teal.R, teal.G, teal.B); _p.StrokeCap = Paint.Cap.Round;
                canvas.DrawLine(_x0, _y0, _x, _y0, _p);
            }
            _p.SetStyle(Paint.Style.Fill); _p.Color = Color.White;
        }

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e is null) return false;
            float x = e.GetX(), y = e.GetY();
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down: (_x0, _y0, _x, _y, _drag, _down) = (x, y, x, y, false, true); return true;
                case MotionEventActions.Move:
                    (_x, _y) = (x, y);
                    if (_down && Math.Abs(x - _x0) > 14 * _density) _drag = true;
                    Invalidate();
                    return true;
                case MotionEventActions.Up when _down:
                {
                    _down = false;
                    double px = (_x0 - _left) / _k, py = (_y0 - _top) / _k, qx = (x - _left) / _k;
                    if (_drag && Math.Abs(x - _x0) > 40 * _density) Put(found.Bar(px, qx, py));
                    else if (Boxes.FindIndex(b => px >= b.X0 - 4 && px <= b.X1 + 4 && py >= b.Y0 - 8 && py <= b.Y1 + 4) is var i and >= 0) Boxes.RemoveAt(i);
                    else if (px >= 0 && px < Picture.Width && py >= 0 && py < Picture.Height) Put(found.At(px, py));
                    _drag = false;
                    Invalidate();
                    Moved?.Invoke();
                    return true;
                }
                case MotionEventActions.Cancel: _down = _drag = false; Invalidate(); return true;
            }
            return true;
        }

        void Put(RectD r)
        {
            // Only one at a place.
            Boxes.RemoveAll(b => Math.Min(b.X1, r.X1) - Math.Max(b.X0, r.X0) > .5 * Math.Min(b.Width, r.Width) && Math.Abs(b.Y0 - r.Y0) < .5 * Math.Min(b.Height, r.Height));
            Boxes.Add(r);
        }
    }
}
