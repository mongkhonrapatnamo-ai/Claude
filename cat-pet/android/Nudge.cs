using Android.App;
using Android.Content;
using Android.OS;
using Android.Runtime;
using Android.Views;
using CatPet.Engine;

namespace Mewander;

/// <summary>
/// After something was moved on the home screen: a small button for a moment. A tap on it, and the page in front is looked at once more, so
/// that the snow lies on the icons again. Nobody has to open the app and begin anew for that.
/// </summary>
static class Nudge
{
    static View? _button;
    static IWindowManager? _wm;

    public static void Offer(Context c, Options o)
    {
        Launcher.Arranged = 0;
        // Only where there is snow on icons that could be in the wrong place now.
        if (_button is not null || Launcher.Marking || !o.Snow || !o.OnIcons || o.IsRough(Launcher.Page) || !CatService.Allowed(c)) return;
        _wm = c.GetSystemService(Context.WindowService).JavaCast<IWindowManager>()!;
        var (ui, size) = (new Ui(c), ScreenSize.Of(c, _wm));
        var t = ui.Text("❄  " + Lang.T("Moved something? Tap, and the snow follows", "ย้ายไอคอนใช่ไหม แตะให้หิมะตามไป"), 15, ui.Ink, bold: true);
        t.Gravity = GravityFlags.Center;
        t.Background = ui.Round(ui.Card, 24, press: true, edge: ui.Teal);
        t.SetPadding(ui.Dp(18), ui.Dp(12), ui.Dp(18), ui.Dp(12));
        t.Click += (_, _) =>
        {
            Away();
            try { c.StartActivity(new Intent(c, typeof(AskActivity)).SetFlags(ActivityFlags.NewTask)); }
            catch (Java.Lang.Exception e) { Android.Util.Log.Warn("Mewander", "asking: " + e); }
        };
        var at = OnTop.Params(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal);
        (at.Gravity, at.X, at.Y, at.Title) = (GravityFlags.Top | GravityFlags.CenterHorizontal, 0, size.Status + ui.Dp(10), "Mewander: icons moved");
        if (!OnTop.Add(_wm, t, at)) return;
        _button = t;
        t.Alpha = 0; t.TranslationY = -ui.Dp(12);
        t.Animate()!.Alpha(1)!.TranslationY(0)!.SetDuration(220)!.Start();
        // It goes when it is not wanted, and with the home screen.
        double until = Launcher.Now + 7;
        void Watch() { if (_button != t) return; if (Launcher.Now > until || Launcher.Paper is not { Showing: true }) Away(); else t.PostDelayed(Watch, 250); }
        t.PostDelayed(Watch, 250);
    }

    static void Away()
    {
        if (_button is not { } t) return;
        _button = null;
        t.Animate()!.Alpha(0)!.SetDuration(150)!.Start();
        t.PostDelayed(() => { if (t.IsAttachedToWindow) _wm!.RemoveViewImmediate(t); }, 170);
    }
}

/// <summary>Only asks the phone's own question whether the screen may be looked at, in front of the home screen as it stands there.</summary>
[Activity(Name = "app.mewander.cat.AskActivity", Exported = false, ExcludeFromRecents = true, TaskAffinity = "", Theme = "@android:style/Theme.Translucent.NoTitleBar",
    ConfigurationChanges = Android.Content.PM.ConfigChanges.Orientation | Android.Content.PM.ConfigChanges.ScreenSize | Android.Content.PM.ConfigChanges.UiMode)]
sealed class AskActivity : Activity
{
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        if (state is not null) return;                      // it is still being asked
        try { if (MarkService.Question(this) is { } question) { StartActivityForResult(question, 1); return; } }
        catch (ActivityNotFoundException) { }
        Finish();
    }

    protected override void OnActivityResult(int what, Result result, Intent? data)
    {
        base.OnActivityResult(what, result, data);
        if (result == Result.Ok && data is not null) MarkService.Start(this, result, data, MarkService.Way.Page);
        Finish();
    }
}
