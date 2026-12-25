using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using CatPet.Engine;
using Paint = Android.Graphics.Paint;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>
/// One picture or clip as it will be behind the icons, to be moved with a finger and made larger with two. Opened from the page for one of the
/// library, or from the share menu of any other app with a new one.
/// </summary>
[Activity(Name = "app.mewander.walls.FrameActivity", Label = "@string/share_wallpaper", Icon = "@mipmap/ic_launcher", ScreenOrientation = ScreenOrientation.Portrait, Exported = true, ExcludeFromRecents = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode)]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeTypes = ["image/*", "video/*"], Label = "@string/share_wallpaper")]
public sealed class FrameActivity : Activity
{
    public const string IdExtra = "id", NewExtra = "new";
    Library _l = null!;
    Ui _ui = null!;
    Shot? _shot;
    /// <summary>Where it was before this page was opened.</summary>
    (double X, double Y, double Zoom) _was;
    Bitmap? _pic;
    bool _new;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _l = Walls.Of(this);
        _ui = new Ui(this, dark: true);
        Window!.DecorView.SetBackgroundColor(Color.Black);
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) Window.NavigationBarContrastEnforced = false;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(35)) Window.SetDecorFitsSystemWindows(false);
            const int DarkSigns = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
            Window.InsetsController?.SetSystemBarsAppearance(0, DarkSigns);
        }
        // Rebuilt by the phone meanwhile: what was shared is in the library already.
        Start(state?.GetString(IdExtra));
    }

    protected override void OnSaveInstanceState(Bundle outState) { base.OnSaveInstanceState(outState); outState.PutString(IdExtra, _shot?.Id); }

    async void Start(string? again)
    {
        var wait = _ui.Column();
        wait.SetGravity(GravityFlags.Center);
        wait.AddView(new ProgressBar(this), new LinearLayout.LayoutParams(_ui.Dp(56), _ui.Dp(56)));
        SetContentView(wait);
        _new = Intent!.GetBooleanExtra(NewExtra, false) || Intent.Action == Intent.ActionSend;
        string? id = again ?? Intent.GetStringExtra(IdExtra);
        if (id is not null) _shot = _l.Shots.Find(s => s.Id == id);
        else if (Shared() is { } from)
        {
            var text = _ui.Text(Lang.T("Keeping it in the app…", "กำลังเก็บเข้าแอป…"), 16, _ui.Ink); text.Gravity = GravityFlags.Center;
            wait.AddView(text, _ui.Wide(12));
            var (added, why) = await Walls.Add(this, [from]);
            if (added.Count == 0) { Say(Walls.Say(why)); return; }
            _shot = added[0];
        }
        if (_shot is not { } shot) { Say(Walls.Say(Pictures.Trouble.Unreadable)); return; }
        _was = (shot.X, shot.Y, shot.Zoom);
        _pic = await Task.Run(() => Backdrop.Read(this, Walls.Where(this, shot), 3000));
        if (IsDestroyed) { _pic?.Recycle(); return; }
        if (_pic is null) { Say(Walls.Say(Pictures.Trouble.Unreadable)); return; }
        Show(shot, _pic);
    }

    Uri? Shared()
    {
        if (Intent!.Action != Intent.ActionSend) return null;
#pragma warning disable CA1422
        var from = OperatingSystem.IsAndroidVersionAtLeast(33) ? Intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(Uri))) as Uri : Intent.GetParcelableExtra(Intent.ExtraStream) as Uri;
#pragma warning restore CA1422
        // Only what the other app hands over, never a file that it merely names.
        return from?.Scheme == ContentResolver.SchemeContent ? from : null;
    }

    void Say(string what) { Toast.MakeText(this, what, ToastLength.Long)!.Show(); Finish(); }

    void Show(Shot shot, Bitmap pic)
    {
        var all = new FrameLayout(this);
        all.AddView(new Framed(this, pic, shot, Resources!.DisplayMetrics!.Density), new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        var panel = _ui.Column();
        panel.Background = _ui.Round(Color.Argb(232, _ui.Card.R, _ui.Card.G, _ui.Card.B), 24);
        panel.SetPadding(_ui.Dp(14), _ui.Dp(12), _ui.Dp(14), _ui.Dp(14));
        var hint = _ui.Text(Lang.T("Move it with one finger, two make it larger", "ใช้นิ้วเดียวเลื่อน สองนิ้วขยาย"), 14, _ui.Faint);
        hint.Gravity = GravityFlags.CenterHorizontal;
        panel.AddView(hint, _ui.Wide());
        LinearLayout Row()
        {
            var row = new LinearLayout(this) { BaselineAligned = false };
            panel.AddView(row, _ui.Wide(10));
            return row;
        }
        void Add(LinearLayout row, string text, bool strong, Action click)
        {
            var b = _ui.Button(text, strong, click);
            b.SetMaxLines(2); b.SetPadding(_ui.Dp(6), 0, _ui.Dp(6), 0);
            b.SetAutoSizeTextTypeUniformWithConfiguration(11, 16, 1, (int)Android.Util.ComplexUnitType.Sp);
            row.AddView(b, new LinearLayout.LayoutParams(0, _ui.Dp(50), 1) { LeftMargin = row.ChildCount > 0 ? _ui.Dp(8) : 0 });
        }
        if (_new)
        {
            var to = Row();
            Add(to, Lang.T("Home screen", "หน้าหลัก"), false, () => Use(Library.Where.Home));
            Add(to, Lang.T("Lock screen", "หน้าล็อก"), false, () => Use(Library.Where.Lock));
            Add(to, Lang.T("Both", "ทั้งสองหน้า"), true, () => Use(Library.Where.Both));
            Add(Row(), _l.Turn == PictureTurn.Never ? Lang.T("Only keep it in the app", "เก็บไว้ในแอปก่อน ยังไม่ใช้") : Lang.T("Only keep it, its turn will come", "เก็บไว้ก่อน เดี๋ยวขึ้นเองตามรอบ"), false, () => Use(null));
        }
        else
        {
            var row = Row();
            Add(row, Lang.T("Cancel", "ยกเลิก"), false, () => { (shot.X, shot.Y, shot.Zoom) = _was; Finish(); });
            Add(row, Lang.T("Done", "เสร็จ"), true, () => Use(null));
        }
        var foot = new FrameLayout(this);
        foot.AddView(panel, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Bottom));
        if (OperatingSystem.IsAndroidVersionAtLeast(30)) foot.SetOnApplyWindowInsetsListener(new Edges(_ui.Dp(12), _ui.Dp(8)));
        else foot.SetFitsSystemWindows(true);
        all.AddView(foot, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        SetContentView(all);
    }

    /// <param name="where">Null = it is in use, or not, as before; only its place may have changed.</param>
    async void Use(Library.Where? where)
    {
        if (where is { } to) _l.Show(_shot!, to, DateTime.Now);
        Walls.Save(this);
        if (where is not null)
        {
            var by = (await Task.Run(() => Walls.By(this))).By;
            if (IsDestroyed) return;
            if (by == Walls.Shown.No)
            {
                Toast.MakeText(this, Lang.T("Now set the wallpaper once. After that, pictures change without this.", "ตั้งวอลเปเปอร์หนึ่งครั้ง จากนั้นเปลี่ยนรูปได้เลยไม่ต้องตั้งใหม่"), ToastLength.Long)!.Show();
                Papers.Offer(this, WallsPaper.Name);
            }
            // The page asks whether it is to be behind the cats.
            else if (by == Walls.Shown.CatsOther) StartActivity(new Intent(this, typeof(MainActivity)));
            else Toast.MakeText(this, Lang.T("It is your wallpaper now", "ใช้เป็นวอลเปเปอร์แล้ว"), ToastLength.Short)!.Show();
        }
        Finish();
    }

    protected override void OnPause() { Check.Save(Window!.DecorView, "frame"); base.OnPause(); }

    /// <summary>The picture over the whole screen, with a hint of a clock and of icons, to see what they will stand on.</summary>
    sealed class Framed(Context c, Bitmap pic, Shot shot, float density) : View(c)
    {
        readonly Paint _smooth = new(PaintFlags.FilterBitmap | PaintFlags.AntiAlias), _glass = new(PaintFlags.AntiAlias) { Color = Color.Argb(90, 255, 255, 255) }, _text = new(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center, Color = Color.Argb(190, 255, 255, 255) };
        int _fingers;
        double _x, _y, _far;

        protected override void OnDraw(Canvas canvas)
        {
            var part = Album.Part(pic.Width, pic.Height, Width, Height, shot.X, shot.Y, shot.Zoom);
            float k = (float)(Width / part.Width);
            canvas.Save();
            canvas.Translate((float)-part.X * k, (float)-part.Y * k);
            canvas.Scale(k, k);
            canvas.DrawBitmap(pic, 0, 0, _smooth);
            canvas.Restore();
            _text.TextSize = 56 * density; _text.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal));
            _text.SetShadowLayer(4 * density, 0, 0, Color.Argb(90, 0, 0, 0));
            canvas.DrawText(DateTime.Now.ToString("H:mm"), Width / 2f, Height * .17f, _text);
            float s = 52 * density;
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < 4; i++)
                {
                    float x = Width * (.125f + i * .25f) - s / 2, y = Height * (.46f + row * .11f);
                    canvas.DrawRoundRect(x, y, x + s, y + s, 15 * density, 15 * density, _glass);
                }
        }

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e is null) return false;
            int up = e.ActionMasked == MotionEventActions.PointerUp ? e.ActionIndex : -1, n = 0;
            double x = 0, y = 0, far = 0;
            for (int i = 0; i < e.PointerCount; i++) if (i != up) { x += e.GetX(i); y += e.GetY(i); n++; }
            if (n == 0) return true;
            x /= n; y /= n;
            for (int i = 0; i < e.PointerCount; i++) if (i != up) far += Math.Sqrt((e.GetX(i) - x) * (e.GetX(i) - x) + (e.GetY(i) - y) * (e.GetY(i) - y)) / n;
            // A finger more or less must not make the picture jump.
            if (e.ActionMasked == MotionEventActions.Move && n == _fingers) Move(x, y, x - _x, y - _y, n > 1 && _far > 20 && far > 20 ? far / _far : 1);
            (_fingers, _x, _y, _far) = (e.ActionMasked is MotionEventActions.Up or MotionEventActions.Cancel ? 0 : n, x, y, far);
            return true;
        }

        /// <summary>What was under the fingers stays under them.</summary>
        void Move(double x, double y, double dx, double dy, double by)
        {
            var was = Album.Part(pic.Width, pic.Height, Width, Height, shot.X, shot.Y, shot.Zoom);
            double k = Width / was.Width, zoom = Math.Clamp(shot.Zoom * by, 1, Shot.Closest), to = k * zoom / shot.Zoom;
            double px = was.X + (x - dx) / k, py = was.Y + (y - dy) / k;
            var now = Album.Part(pic.Width, pic.Height, Width, Height, (px + (Width / 2.0 - x) / to) / pic.Width, (py + (Height / 2.0 - y) / to) / pic.Height, zoom);
            (shot.X, shot.Y, shot.Zoom) = ((now.X + now.Width / 2) / pic.Width, (now.Y + now.Height / 2) / pic.Height, zoom);
            Invalidate();
        }
    }
}
