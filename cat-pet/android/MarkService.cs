using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Hardware.Display;
using Android.Media;
using Android.Media.Projection;
using Android.OS;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Widget;
using Android.Window;
using CatPet.Engine;

namespace Mewander;

/// <summary>
/// Marks what stands on the real home screen. A small bar lies over it while the user turns the pages. For each page the user wants to mark,
/// the wallpaper shows two plain colours for a moment; from the difference the outlines of everything in front of it follow. Then the user
/// puts them right on a still picture (<see cref="MarkEditor"/>). The screen is looked at only in that moment, and no picture is kept.
/// </summary>
[Service(Name = "app.mewander.cat.MarkService")]         // the rest is in AndroidManifest.xml
public sealed class MarkService : Service
{
    const string Finish = "app.mewander.cat.MARKED", Code = "code", Data = "data", Channel = "marking";

    Options _o = null!;
    Ui _ui = null!;
    IWindowManager _wm = null!;
    MediaProjection? _projection;
    VirtualDisplay? _display;
    ImageReader? _reader;
    Image? _newest;
    ScreenSize _size;
    float _density;
    LinearLayout? _bar;
    TextView? _page;
    Cover? _cover;
    MarkEditor? _editor;
    Bitmap? _picture;
    HomeButton? _button;
    bool _busy, _closed;
    int _marked;
    /// <summary>When the home screen was in sight last.</summary>
    double _seen;

    /// <summary>Asks the system's page whether the screen may be looked at. The answer goes to <see cref="Start"/>.</summary>
    public static Intent? Question(Context c)
    {
        var all = c.GetSystemService(MediaProjectionService).JavaCast<MediaProjectionManager>();
        // The whole screen, not a single app.
        return OperatingSystem.IsAndroidVersionAtLeast(34) ? all?.CreateScreenCaptureIntent(MediaProjectionConfig.CreateConfigForDefaultDisplay()) : all?.CreateScreenCaptureIntent();
    }

    public static void Start(Context c, Result answer, Intent data) =>
        c.StartForegroundService(new Intent(c, typeof(MarkService)).PutExtra(Code, (int)answer).PutExtra(Data, data));

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try { ShowNotification(); }
        catch (Java.Lang.Exception e) { Log.Warn("Mewander", "marking: " + e); StopSelf(); return StartCommandResult.NotSticky; }
        if (intent?.Action == Finish) { StopSelf(); return StartCommandResult.NotSticky; }
        if (_projection is null && !Begin(intent))
        {
            Say(Lang.T("The screen cannot be read. Use a screenshot instead.", "อ่านหน้าจอไม่ได้ ใช้ภาพแคปหน้าจอแทนได้"));
            StopSelf();
        }
        return StartCommandResult.NotSticky;
    }

    bool Begin(Intent? intent)
    {
#pragma warning disable CA1422, CS0618                  // the other way to read it is not there on older phones
        if (intent?.GetParcelableExtra(Data) is not Intent data || !CatService.Allowed(this)) return false;
#pragma warning restore CA1422, CS0618
        _o = Home.Options(this);
        _wm = GetSystemService(WindowService).JavaCast<IWindowManager>()!;
        try
        {
            _projection = GetSystemService(MediaProjectionService).JavaCast<MediaProjectionManager>()?.GetMediaProjection(intent.GetIntExtra(Code, 0), data);
            _projection?.RegisterCallback(new Ended(this), new Handler(Looper.MainLooper!));
        }
        catch (Java.Lang.Exception e) { Log.Warn("Mewander", "marking: " + e); }
        if (_projection is null) return false;
        _ui = new Ui(this);
        _size = ScreenSize.Of(this, _wm);
        _density = Resources!.DisplayMetrics!.Density;
        Launcher.Marking = true;
        Launcher.Cats?.StandAside(true);
#pragma warning disable CA1422                          // no longer for apps to send; the system still does
        var on = new IntentFilter(Intent.ActionCloseSystemDialogs);
#pragma warning restore CA1422
        _button = new HomeButton(this);
        if (OperatingSystem.IsAndroidVersionAtLeast(33)) RegisterReceiver(_button, on, ReceiverFlags.Exported); else RegisterReceiver(_button, on);
        ShowBar();
        return true;
    }

    public override void OnDestroy()
    {
        _closed = true;
        CloseEditor();
        if (_bar is not null) _wm.RemoveViewImmediate(_bar);
        _bar = null;
        if (_button is not null) UnregisterReceiver(_button);
        _button = null;
        bool was = Launcher.Marking;
        Launcher.Marking = false;
        Launcher.Ask(Launcher.Look.All);
        if (was)
        {
            if (Launcher.Page >= _o.Pages.Count) Launcher.Set(_o.Pages.Count - 1);
            Launcher.Cats?.StandAside(false);
        }
        _newest?.Close(); _newest = null;
        _display?.Release(); _display = null;
        _reader?.Close(); _reader = null;
        var p = _projection; _projection = null;
        p?.Stop();
        if (_marked > 0) Say(Launcher.Cats is null ? Lang.T("Done. The snow lies where you marked it. Let the cats out in the app and they come and sit there.", "เสร็จแล้ว หิมะเกาะตามที่วาดไว้ ปล่อยแมวในแอป แล้วมันจะขึ้นไปนั่งด้วย")
            : Lang.T("Done. The snow lies where you marked it.", "เสร็จแล้ว หิมะเกาะตามที่วาดไว้"));
        base.OnDestroy();
    }

    void Say(string s) => Toast.MakeText(this, s, ToastLength.Long)!.Show();

    /// <summary>The phone has ended it, e.g. because it was locked.</summary>
    sealed class Ended(MarkService of) : MediaProjection.Callback
    {
        public override void OnStop() { base.OnStop(); if (!of._closed && of._projection is not null) { of._projection = null; if (of._editor is null) of.StopSelf(); } }
    }

    /// <summary>Home while drawing: what has been drawn is kept.</summary>
    sealed class HomeButton(MarkService of) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent) { if (intent?.GetStringExtra("reason") is "homekey" or "recentapps") of._editor?.Save(); }
    }

    void ShowNotification()
    {
        var nm = GetSystemService(NotificationService).JavaCast<NotificationManager>()!;
        nm.CreateNotificationChannel(new NotificationChannel(Channel, Lang.T("Marking the home screen", "วาดตำแหน่งบนหน้าจอหลัก"), NotificationImportance.Low));
        var end = PendingIntent.GetService(this, 4, new Intent(this, typeof(MarkService)).SetAction(Finish), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var b = new Notification.Builder(this, Channel).SetSmallIcon(Resource.Drawable.ic_cat)!.SetOngoing(true)!.SetShowWhen(false)!.SetColor(unchecked((int)0xFF1E6E76))!
            .SetContentTitle(Lang.T("Marking what is on your home screen", "กำลังวาดตำแหน่งบนหน้าจอหลัก"))!
            .SetContentText(Lang.T("No picture is kept or sent.", "ไม่เก็บและไม่ส่งภาพไปไหน"))!
            .AddAction(new Notification.Action.Builder(Icon.CreateWithResource(this, Resource.Drawable.ic_cat), Lang.T("Finish", "เสร็จ"), end).Build()!)!;
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) StartForeground(2, b.Build()!, ForegroundService.TypeMediaProjection);
        else StartForeground(2, b.Build()!);
    }

    // ------------------------------------------------------------------ the bar over the home screen

    void ShowBar()
    {
        var bar = _bar = _ui.Column();
        bar.Background = _ui.Round(_ui.Card, 24, edge: _ui.Teal);
        bar.SetPadding(_ui.Dp(14), _ui.Dp(10), _ui.Dp(14), _ui.Dp(12));
        var how = _ui.Text(Lang.T("Swipe to the page you want, then tap Draw", "ปัดไปหน้าที่ต้องการ แล้วกดวาดหน้านี้"), 14, _ui.Faint);
        how.Gravity = GravityFlags.Center;
        bar.AddView(how, _ui.Wide());
        var pages = new LinearLayout(this);
        pages.SetGravity(GravityFlags.Center);
        void Turn(int by) { Launcher.Set(Launcher.Page + by); Number(); }
        pages.AddView(Small("‹", Lang.T("One page less", "ลดเลขหน้า"), () => Turn(-1)));
        _page = _ui.Text("", 17, _ui.Ink, bold: true);
        _page.Gravity = GravityFlags.Center;
        pages.AddView(_page, new LinearLayout.LayoutParams(_ui.Dp(150), _ui.Dp(44)));
        pages.AddView(Small("›", Lang.T("One page more", "เพิ่มเลขหน้า"), () => Turn(1)));
        bar.AddView(pages, _ui.Wide(4));
        var row = new LinearLayout(this);
        row.AddView(_ui.Button(Lang.T("Finish", "เสร็จ"), false, StopSelf), new LinearLayout.LayoutParams(0, _ui.Dp(50), 1) { RightMargin = _ui.Dp(10) });
        row.AddView(_ui.Button(Lang.T("Draw this page", "วาดหน้านี้"), true, DrawPage), new LinearLayout.LayoutParams(0, _ui.Dp(50), 1.7f));
        bar.AddView(row, _ui.Wide(6));
        int wide = Math.Min(_size.Width - _ui.Dp(32), _ui.Dp(340));
        var at = OnTop.Params(wide, ViewGroup.LayoutParams.WrapContent, WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchModal);
        (at.X, at.Y, at.Title) = ((_size.Width - wide) / 2, _size.Status + _ui.Dp(10), "Mewander marking");
        if (!OnTop.Add(_wm, bar, at)) { _bar = null; StopSelf(); return; }
        _seen = Launcher.Now;
        Follow();
    }

    TextView Small(string sign, string name, Action click)
    {
        var t = _ui.Text(sign, 22, _ui.Teal, bold: true);
        t.Gravity = GravityFlags.Center; t.ContentDescription = name; t.Background = _ui.Round(_ui.Soft, 22, press: true);
        t.LayoutParameters = new LinearLayout.LayoutParams(_ui.Dp(44), _ui.Dp(44));
        t.Click += (_, _) => click();
        return t;
    }

    /// <summary>
    /// The number goes along when the user turns the page. If it is ever wrong, the two arrows put it right. A while after the user has gone
    /// to another app it ends by itself: a bank's app may refuse to work as long as the screen can be read.
    /// </summary>
    void Follow()
    {
        if (_closed || _bar is not { } bar) return;
        if (_busy || _editor is not null || Launcher.Paper is { Showing: true }) _seen = Launcher.Now;
        else if (Launcher.Now - _seen > 15) { StopSelf(); return; }
        if (bar.Visibility == ViewStates.Visible) Number();
        bar.PostDelayed(Follow, 200);
    }

    void Number()
    {
        int p = Launcher.Page, n = p < _o.Pages.Count ? _o.Pages[p].Count : 0;
        string s = Lang.T($"Page {p + 1}", $"หน้า {p + 1}") + (n > 0 ? " ✓" : "");
        if (_page!.Text != s) _page.Text = s;
    }

    // ------------------------------------------------------------------ looking at the page

    async void DrawPage()
    {
        if (_busy || _editor is not null) return;
        if (Launcher.Paper is not { Showing: true, ForHome: true }) { Say(Lang.T("Open the home screen first", "เปิดหน้าจอหลักก่อน แล้วกดอีกครั้ง")); return; }
        _busy = true;
        int page = Launcher.Page;
        _bar!.Visibility = ViewStates.Gone;
        (Bitmap Picture, HomeCutout? Cut)? seen = null;
        try { seen = await LookAt(); }
        catch (Java.Lang.Exception e) { Log.Warn("Mewander", "marking: " + e); }
        _busy = false;
        Launcher.Ask(Launcher.Look.All);
        if (_closed) { seen?.Picture.Recycle(); return; }
        if (seen is not { } s)
        {
            _bar.Visibility = ViewStates.Visible;
            Say(Lang.T("The screen could not be read. Please try again.", "อ่านหน้าจอไม่สำเร็จ ลองกดอีกครั้ง"));
            return;
        }
        Edit(page, s.Picture, s.Cut);
    }

    /// <summary>The page as it is, and what stands on it. Null = the phone gave no pictures.</summary>
    async Task<(Bitmap, HomeCutout?)?> LookAt()
    {
        Connect(true);
        try
        {
            HomeCutout? cut = null;
            // A quick look is enough for most phones. A slow one gets more time.
            foreach (int wait in new[] { 140, 500, 1500 })
            {
                if (await Seen(Launcher.Look.Dark, wait) is not { } dark || await Seen(Launcher.Look.Light, wait) is not { } light) continue;
                cut = await Task.Run(() => new HomeCutout(dark, light, _size.Width, _size.Height, _density, _size.Status / (double)_density, _size.Navigation / (double)_density));
                if (Check.On) Log.Verbose("Mewander", $"marking: waited {wait}, good {cut.Good}, found {cut.Found.Count}");
                if (!cut.Good) { cut = null; continue; }
                for (int i = 0; i < 6; i++)
                    if (await Seen(Launcher.Look.Bare, wait) is { } real && !Still(real, light, dark)) return (Picture(real), cut);
            }
            // The wallpaper does not come through. Then the icons are looked for in the picture alone.
            return await Seen(Launcher.Look.Bare, 600) is { } last ? (Picture(last), cut) : null;
        }
        finally { Connect(false); }
    }

    /// <summary>Whether where the plain colour was it still is.</summary>
    static bool Still(uint[] real, uint[] light, uint[] dark)
    {
        static int Apart(uint a, uint b) => Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255)) + Math.Abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)) + Math.Abs((int)(a & 255) - (int)(b & 255));
        int bare = 0, same = 0;
        for (int i = 0; i < real.Length; i += 977) if (Apart(light[i], dark[i]) > 150) { bare++; if (Apart(real[i], light[i]) < 12) same++; }
        return same > bare * .7;
    }

    Bitmap Picture(uint[] px)
    {
        var b = Pixels.New(_size.Width, _size.Height);
        Pixels.Copy(px, _size.Width, _size.Height, 0, 0, b);
        return b;
    }

    /// <summary>The screen is copied to us only between these two calls.</summary>
    void Connect(bool on)
    {
        if (!on) { if (_display is not null) _display.Surface = null; _newest?.Close(); _newest = null; return; }
        if (_projection is null) return;
        if (_reader is null)
        {
            _reader = ImageReader.NewInstance(_size.Width, _size.Height, (ImageFormatType)1, 3);     // 1 = PixelFormat.RGBA_8888
            _reader!.SetOnImageAvailableListener(new Arrived(this), new Handler(Looper.MainLooper!));
        }
        if (_display is null)
            _display = _projection.CreateVirtualDisplay("Mewander marking", _size.Width, _size.Height, (int)Resources!.DisplayMetrics!.DensityDpi, (DisplayFlags)16, _reader!.Surface, null, null);     // 16 = auto mirror
        else _display.Surface = _reader!.Surface;
    }

    sealed class Arrived(MarkService of) : Java.Lang.Object, ImageReader.IOnImageAvailableListener
    {
        public void OnImageAvailable(ImageReader? reader)
        {
            if (of._closed || reader?.AcquireLatestImage() is not { } next) return;
            of._newest?.Close();
            of._newest = next;
        }
    }

    /// <summary>Has the wallpaper show something, and gives the screen as it is then (0xAARRGGBB).</summary>
    async Task<uint[]?> Seen(Launcher.Look what, int wait)
    {
        Launcher.Ask(what);
        for (int i = 0; i < 40 && Launcher.Painted != what; i++) await Task.Delay(25);
        await Task.Delay(wait);
        for (int i = 0; i < 40 && _newest is null; i++) await Task.Delay(25);
        return _closed || _newest is not { } img ? null : Copy(img, _size.Width, _size.Height);
    }

    static unsafe uint[]? Copy(Image img, int w, int h)
    {
        if (img.GetPlanes() is not [var plane, ..] || plane.Buffer is not { } buffer) return null;
        var from = (byte*)buffer.GetDirectBufferAddress();
        if (from == null) return null;
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
        {
            var row = (uint*)(from + (long)y * plane.RowStride);
            for (int x = 0; x < w; x++) { uint c = row[x]; px[y * w + x] = 0xFF000000u | c & 0xFF00 | c >> 16 & 0xFF | (c & 0xFF) << 16; }
        }
        return px;
    }

    // ------------------------------------------------------------------ drawing on it

    void Edit(int page, Bitmap picture, HomeCutout? cut)
    {
        double wide = _size.Width / (double)_density, high = _size.Height / (double)_density;
        _picture = picture;
        var finder = cut is not null ? new MarkEditor.Finder(cut.Found, cut.At, cut.Inside) : IconsActivity.Rough(picture, _density);
        _editor = new MarkEditor(this, _o, picture, _density, finder, _o.IsRough(page) ? null : _o.Spots(page, wide), page + 1, _size.Status, _size.Navigation);
        _editor.Cancelled += Shut;
        _editor.Saved += marks =>
        {
            _o.Mark(page, marks, wide, high);
            // Marked for the snow, so there is snow, also out of season.
            _o.Snow = true;
            Home.Save(this);
            _marked++;
            Shut();
        };
        _cover = new Cover(this, () => { if (_editor is { } e && !e.Back()) e.Save(); });
        _cover.AddView(_editor);
        var at = OnTop.Params(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent, 0);
        at.Title = "Mewander drawing";
        if (!OnTop.Add(_wm, _cover, at)) Shut();
    }

    void Shut()
    {
        CloseEditor();
        if (_projection is null) { StopSelf(); return; }        // ended meanwhile: another page needs to be asked for again
        if (_bar is not null) { _bar.Visibility = ViewStates.Visible; Number(); }
    }

    void CloseEditor()
    {
        if (_editor is null) return;
        if (Check.On) Check.Save(_cover, "marking");
        if (_cover is { IsAttachedToWindow: true }) _wm.RemoveViewImmediate(_cover);
        _editor.Close();
        _editor = null; _cover = null;
        _picture?.Recycle(); _picture = null;
    }

    /// <summary>Fills the screen, and takes the back key.</summary>
    sealed class Cover(Context c, Action back) : FrameLayout(c)
    {
        Back? _listener;

        protected override void OnAttachedToWindow()
        {
            base.OnAttachedToWindow();
            if (OperatingSystem.IsAndroidVersionAtLeast(33)) FindOnBackInvokedDispatcher()?.RegisterOnBackInvokedCallback(0, _listener = new Back(back));
        }

        protected override void OnDetachedFromWindow()
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(33) && _listener is not null) FindOnBackInvokedDispatcher()?.UnregisterOnBackInvokedCallback(_listener);
            _listener = null;
            base.OnDetachedFromWindow();
        }

        public override bool DispatchKeyEvent(KeyEvent? e)
        {
            if (e?.KeyCode != Keycode.Back) return base.DispatchKeyEvent(e);
            if (e.Action == KeyEventActions.Up && !e.IsCanceled) back();
            return true;
        }

        [System.Runtime.Versioning.SupportedOSPlatform("android33.0")]
        sealed class Back(Action back) : Java.Lang.Object, IOnBackInvokedCallback { public void OnBackInvoked() => back(); }
    }
}
