using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using CatPet.Engine;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>
/// For when the real home screen cannot be marked (<see cref="MarkService"/>): the user picks a screenshot of it, the app finds the icons
/// in that, and the rest is drawn by hand in the same way. The picture is only looked at here and is not kept.
/// </summary>
[Activity(Name = "app.mewander.cat.IconsActivity", ScreenOrientation = ScreenOrientation.Portrait, Exported = false,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public sealed class IconsActivity : Activity
{
    public const string PageExtra = "page";
    Options _o = null!;
    Ui _ui = null!;
    int _page;
    Bitmap? _picture;
    MarkEditor? _editor;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _o = Home.Options(this);
        _ui = new Ui(this, dark: true);
        _page = Math.Clamp(Intent!.GetIntExtra(PageExtra, 0), 0, _o.Pages.Count - 1);
        Window!.DecorView.SetBackgroundColor(_ui.Back);
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) Window.NavigationBarContrastEnforced = false;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            // Light signs on the phone's bars, whatever the theme: the page is dark.
            const int DarkSigns = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
            Window.InsetsController?.SetSystemBarsAppearance(0, DarkSigns);
        }
        if (Intent.Data is { } picture) Find(picture); else Finish();
    }

    /// <summary>Icons found in a picture alone: boxes of one size in even rows. The rest is up to the user.</summary>
    internal static MarkEditor.Finder Rough(Bitmap b, float density)
    {
        HomePicture? pic = null;
        try
        {
            var px = new int[b.Width * b.Height];
            b.GetPixels(px, 0, b.Width, 0, 0, b.Width, b.Height);
            pic = new HomePicture((uint[])(object)px, b.Width, b.Height);
        }
        catch (ArgumentException) { }
        HomeMark Mark(RectD r) { var d = new RectD(r.X0 / density, r.Y0 / density, r.X1 / density, r.Y1 / density); return HomeMark.FromBox(d, HomeMark.Corner(d)); }
        return new([.. (pic?.Found ?? []).Select(Mark)], (x, y) => pic is null ? null : Mark(pic.At(x * density, y * density)), _ => null);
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
        double wide = size.Width / (double)Resources!.DisplayMetrics!.Density;
        var (pic, found) = await Task.Run(() => Backdrop.Read(this, from, 2400) is { } b ? (b, Rough(b, (float)(b.Width / wide))) : ((Bitmap?)null, (MarkEditor.Finder?)null));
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
        _picture = pic;
        _editor = new MarkEditor(this, _o, pic, (float)(pic.Width / wide), found, _o.IsRough(_page) ? null : _o.Spots(_page, wide), _page + 1, 0, 0);
        _editor.Cancelled += Finish;
        _editor.Saved += marks =>
        {
            _o.Mark(_page, marks, wide, pic.Height / (double)pic.Width * wide);
            _o.Snow = true;
            Home.Save(this);
            Finish();
        };
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(35)) Window!.SetDecorFitsSystemWindows(false);
            _editor.SetOnApplyWindowInsetsListener(new MainActivity.Edges(0));
        }
        else _editor.SetFitsSystemWindows(true);
        SetContentView(_editor);
    }

    protected override void OnPause() { Check.Save(Window!.DecorView, "icons"); base.OnPause(); }
    protected override void OnDestroy() { _editor?.Close(); _picture?.Recycle(); base.OnDestroy(); }
}
