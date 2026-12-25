using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Widget;
using CatPet.Engine;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>
/// The page: what is on the home screen and on the lock screen now, and everything that could be there. One tap changes it.
/// </summary>
[Activity(Name = "app.mewander.walls.MainActivity", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTop, WindowSoftInputMode = SoftInput.StateHidden,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
[IntentFilter([Intent.ActionSendMultiple], Categories = [Intent.CategoryDefault], DataMimeTypes = ["image/*", "video/*"], Label = "@string/share_library")]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeType = "text/plain", Label = "@string/share_link")]
public sealed class MainActivity : Activity
{
    const int AskPictures = 1, AskLink = 2;
    Ui _ui = null!;
    Library _l = null!;
    LinearLayout _card = null!, _phones = null!, _tools = null!, _shelf = null!, _turns = null!;
    Button _add = null!, _link = null!;
    ScreenSize _screen;
    /// <summary>Which screen the next tap is for.</summary>
    static Library.Where _to;
    static Walls.Shown? _by;
    /// <summary>The small pictures that are open already; and only two are opened at a time.</summary>
    static readonly Dictionary<string, Bitmap> _small = [];
    static readonly SemaphoreSlim _two = new(2);

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _l = Walls.Of(this);
        Build();
        Walls.Changed += Show;
        if (state is null) Receive(Intent);
    }

    protected override void OnNewIntent(Intent? intent) { base.OnNewIntent(intent); Receive(intent); }
    protected override void OnDestroy() { Walls.Changed -= Show; base.OnDestroy(); }
    protected override void OnResume()
    {
        base.OnResume();
        // Another one's turn may have come meanwhile.
        if (_marked != "" && Seen() is var now && _marked != $"{now.Home} {now.Lock}") { ShowPhones(); ShowShelf(); }
        AskWho();
    }
    protected override void OnPause() { Check.Save(Window!.DecorView, "page"); base.OnPause(); }

    public override void OnConfigurationChanged(Android.Content.Res.Configuration newConfig) { base.OnConfigurationChanged(newConfig); Build(); }

    async void AskWho()
    {
        var (by, wakes) = await Task.Run(() => Walls.By(this));
        if (IsDestroyed) return;
        if (wakes >= 0 && wakes != _l.Wakes && _l.Turn == PictureTurn.Wake) { _l.Wakes = wakes; ShowPhones(); ShowShelf(); }
        if (by == _by) return;
        _by = by;
        ShowCard();
    }

    // ------------------------------------------------------------------ the page

    void Build()
    {
        _ui = new Ui(this);
        _screen = ScreenSize.Of(this, WindowManager!);
        Window!.DecorView.SetBackgroundColor(_ui.Back);
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) Window.NavigationBarContrastEnforced = false;
        var root = new ScrollView(this) { VerticalScrollBarEnabled = false };
        var page = _ui.Column();
        root.AddView(page);
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(35)) Window.SetDecorFitsSystemWindows(false);
            root.SetOnApplyWindowInsetsListener(new Edges(_ui.Dp(16)));
        }
        else { root.SetFitsSystemWindows(true); page.SetPadding(_ui.Dp(16), 0, _ui.Dp(16), 0); }

        var head = new LinearLayout(this);
        head.SetGravity(GravityFlags.CenterVertical);
        var logo = new ImageView(this);
        logo.SetImageResource(Resource.Mipmap.ic_launcher);
        head.AddView(logo, new LinearLayout.LayoutParams(_ui.Dp(44), _ui.Dp(44)) { RightMargin = _ui.Dp(10) });
        var name = _ui.Text("Mewander Walls", 21, _ui.Ink, bold: true);
        name.SetMaxLines(1); name.SetAutoSizeTextTypeUniformWithConfiguration(14, 21, 1, (int)Android.Util.ComplexUnitType.Sp);
        head.AddView(name, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        void Language(string text, string code) => _ui.Chip(head, text, Lang.Code == code, () => { if (Lang.Code == code) return; Walls.Speak(this, code); Build(); });
        Language("EN", "en"); Language("ไทย", "th");
        page.AddView(head, _ui.Wide(10));

        page.AddView(_card = _ui.Column(), _ui.Wide());
        page.AddView(_phones = _ui.Column(), _ui.Wide(14));
        _add = _ui.Button("", true, Pick);
        _link = _ui.Button("", true, () => FromLink(null));
        var two = new LinearLayout(this) { BaselineAligned = false };
        two.AddView(_add, new LinearLayout.LayoutParams(0, _ui.Dp(54), 1.7f));
        two.AddView(_link, new LinearLayout.LayoutParams(0, _ui.Dp(54), 1) { LeftMargin = _ui.Dp(10) });
        foreach (var b in new[] { _add, _link })
        {
            b.SetMaxLines(1); b.SetPadding(_ui.Dp(10), 0, _ui.Dp(10), 0);
            b.SetAutoSizeTextTypeUniformWithConfiguration(11, 17, 1, (int)Android.Util.ComplexUnitType.Sp);
        }
        page.AddView(two, _ui.Wide(16));
        page.AddView(_tools = _ui.Column(), _ui.Wide());
        page.AddView(_shelf = _ui.Column(), _ui.Wide(16));
        page.AddView(_turns = _ui.Column(), _ui.Wide());
        page.AddView(new View(this), _ui.Wide(0, _ui.Dp(28)));
        SetContentView(root);
        Show();
    }

    void Show()
    {
        if (IsDestroyed) return;
        ShowCard(); ShowPhones(); ShowShelf(); ShowTurns();
        _add.Text = Walls.Adding is var (done, of) ? Lang.T($"Adding {done + 1} of {of}…", $"กำลังเก็บ {done + 1} จาก {of}…") : Lang.T("+ Add pictures or clips", "+ เพิ่มรูปหรือคลิป");
        _link.Text = Lang.T("From a link", "จากลิงก์");
        _add.Enabled = _link.Enabled = Walls.Adding is null;
        foreach (var key in _small.Keys.Where(k => k.Contains(':') && _l.Shots.All(s => !k.StartsWith(s.Id + ":"))).ToArray()) _small.Remove(key);
    }

    /// <summary>What is still to be done before anything is to be seen, or who shows it.</summary>
    void ShowCard()
    {
        _card.RemoveAllViews();
        if (_by is not { } by) return;
        var c = _ui.Column();
        c.Background = _ui.Round(_ui.Card, 20);
        c.SetPadding(_ui.Dp(16), _ui.Dp(12), _ui.Dp(16), _ui.Dp(14));
        void Say(bool good, string what) => c.AddView(_ui.Text((good ? "✓  " : "") + what, 15, good ? _ui.Teal : _ui.Ink), _ui.Wide());
        void Offer(string text, bool strong, Action click) => c.AddView(_ui.Button(text, strong, click), _ui.Wide(10));
        bool cats = Family.IsThere(this, Family.Cats);
        switch (by)
        {
            case Walls.Shown.No:
                Say(false, Lang.T("One step is left: set the wallpaper of this app once. After that a tap on a picture changes it, without that page.",
                    "เหลืออีกขั้นเดียว: ตั้งวอลเปเปอร์ของแอปนี้หนึ่งครั้ง จากนั้นแตะรูปไหนก็เปลี่ยนได้เลย ไม่ต้องตั้งใหม่"));
                Offer(Lang.T("Set as wallpaper", "ตั้งเป็นวอลเปเปอร์"), true, () => Papers.Offer(this, WallsPaper.Name));
                if (cats) Offer(Lang.T("With my cats and their snow (Mewander)", "แบบมีแมวและหิมะด้วย (Mewander)"), false, WithCats);
                break;
            case Walls.Shown.Here:
                Say(true, Lang.T("What you choose here is on your home screen", "รูปที่เลือกในนี้อยู่บนหน้าจอหลักแล้ว"));
                if (cats) Offer(Lang.T("Put my cats and their snow in front (Mewander)", "ให้แมวและหิมะมาอยู่ข้างหน้าด้วย (Mewander)"), false, WithCats);
                break;
            case Walls.Shown.Cats:
                Say(true, Lang.T("What you choose here is behind your cats and their snow", "รูปที่เลือกในนี้อยู่หลังแมวและหิมะของ Mewander แล้ว"));
                Offer(Lang.T("Without cats and snow", "แบบไม่มีแมวและหิมะ"), false, () => Papers.Offer(this, WallsPaper.Name));
                break;
            case Walls.Shown.CatsOther:
                Say(false, Lang.T("Your home screen shows Mewander with another picture. Put yours behind the cats and the snow?", "ตอนนี้หน้าจอหลักเป็นวอลเปเปอร์ของ Mewander ที่ใช้ภาพอื่น เอารูปในนี้ไปไว้หลังแมวและหิมะไหม"));
                Offer(Lang.T("Yes, behind the cats and the snow", "เอาไว้หลังแมวและหิมะ"), true, WithCats);
                Offer(Lang.T("No, without cats and snow", "ไม่เอา ใช้แบบไม่มีแมวและหิมะ"), false, () => Papers.Offer(this, WallsPaper.Name));
                break;
        }
        _card.AddView(c, _ui.Wide(12));
    }

    /// <summary>Tells the cats to show the library behind them, and opens the page for their wallpaper when it is not set yet.</summary>
    async void WithCats()
    {
        bool ok = await Task.Run(() => Family.Call(this, Family.CatsRoom, "walls")?.GetBoolean("walls") == true);
        if (IsDestroyed) return;
        if (!ok) { Toast.MakeText(this, Lang.T("Mewander has to be updated first", "ต้องอัปเดตแอป Mewander ก่อน"), ToastLength.Long)!.Show(); return; }
        if (!Papers.IsSet(this, Family.Cats).Home)
        {
            var page = new Intent(WallpaperManager.ActionChangeLiveWallpaper).PutExtra(WallpaperManager.ExtraLiveWallpaperComponent, new ComponentName(Family.Cats, "app.mewander.cat.SnowWallpaper"));
            try { StartActivity(page); } catch (ActivityNotFoundException) { }
        }
        else Toast.MakeText(this, Lang.T("It is behind the cats now", "อยู่หลังแมวแล้ว"), ToastLength.Short)!.Show();
        _by = null; AskWho();
    }

    // ------------------------------------------------------------------ the two screens

    void ShowPhones()
    {
        _phones.RemoveAllViews();
        var row = new LinearLayout(this);
        row.SetGravity(GravityFlags.CenterHorizontal);
        int w = _ui.Dp(116), h = Math.Min(w * _screen.Height / Math.Max(1, _screen.Width), _ui.Dp(262));
        void One(bool locked, string name)
        {
            var box = _ui.Column();
            box.SetGravity(GravityFlags.CenterHorizontal);
            var where = locked ? Library.Where.Lock : Library.Where.Home;
            bool on = _to == Library.Where.Both || _to == where;
            var phone = new Phone(this, _ui, locked, on);
            box.AddView(phone, new LinearLayout.LayoutParams(w, h));
            var t = _ui.Text(name, 14, on ? _ui.Teal : _ui.Faint, bold: on);
            t.Gravity = GravityFlags.CenterHorizontal;
            box.AddView(t, _ui.Wide(6));
            box.ContentDescription = name; box.Clickable = box.Focusable = true;
            box.Click += (_, _) => { _to = where; ShowPhones(); ShowShelf(); };
            row.AddView(box, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { LeftMargin = locked ? _ui.Dp(22) : 0 });
            var (kind, shot) = _l.Behind(locked, DateTime.Now);
            Look(kind, shot, w, h, phone.Show);
        }
        One(false, Lang.T("Home screen", "หน้าจอหลัก")); One(true, Lang.T("Lock screen", "หน้าล็อก"));
        _phones.AddView(row, _ui.Wide());

        var to = _ui.Strip(_phones, 12);
        void To(string name, Library.Where w) => _ui.Chip(to, name, _to == w, () => { _to = w; ShowPhones(); ShowShelf(); });
        To(Lang.T("Change both", "เปลี่ยนทั้งสองหน้า"), Library.Where.Both); To(Lang.T("Home screen only", "เฉพาะหน้าหลัก"), Library.Where.Home); To(Lang.T("Lock screen only", "เฉพาะหน้าล็อก"), Library.Where.Lock);

        _tools.RemoveAllViews();
        if (_l.Shots.Count == 0)
            _ui.Label(_tools, Lang.T("Photos, GIFs and video clips. They are kept in this app, so you can change back whenever you like. Nothing leaves the phone.",
                "ใส่ได้ทั้งรูป GIF และคลิปวิดีโอ แอปเก็บไว้ให้ เปลี่ยนกลับเมื่อไหร่ก็ได้ ไม่มีอะไรออกจากเครื่อง"), 8);
        if (Now() is { } chosen)
        {
            var more = _ui.Strip(_tools, 10);
            _ui.Chip(more, Lang.T("Move and zoom", "เลื่อนและซูม"), false, () => StartActivity(new Intent(this, typeof(FrameActivity)).PutExtra(FrameActivity.IdExtra, chosen.Id)));
            _ui.Chip(more, Lang.T("Remove from the app", "เอาออกจากแอป"), false, () => Remove(chosen));
        }
        if (Chosen() != Library.Town) return;
        _ui.Label(_tools, Lang.T("In the harbour town it is morning, day, evening and night when it is here, and the moon is the real one. The weather there:",
            "เมืองท่าเช้า กลางวัน เย็น และกลางคืนตรงกับเวลาจริง พระจันทร์ก็เป็นข้างขึ้นข้างแรมจริง เลือกอากาศได้:"), 10);
        var sky = _ui.Strip(_tools);
        void Air(string name, TownWeather? a) => _ui.Chip(sky, name, _l.Weather == a, () => { _l.Weather = a; Walls.Save(this); });
        Air(Lang.T("By season", "ตามฤดู"), null); Air(Lang.T("Clear", "ฟ้าโปร่ง"), TownWeather.Clear); Air(Lang.T("Snow", "หิมะ"), TownWeather.Snow);
        Air(Lang.T("Rain", "ฝน"), TownWeather.Rain); Air(Lang.T("Blossoms", "ดอกไม้บาน"), TownWeather.Blossom);
    }

    /// <summary>What was tapped last for the screen the next tap is for.</summary>
    string Chosen() => _to == Library.Where.Lock && _l.LockBack != "" ? _l.LockBack : _l.Back;
    /// <summary>The one to be moved or removed: that which is to be seen now; when the hours choose, the one that was tapped last.</summary>
    Shot? Now() => _l.Turn == PictureTurn.Times ? _l.Shots.Find(s => s.Id == Chosen()) : _l.Behind(_to == Library.Where.Lock, DateTime.Now).Shot;

    /// <summary>What is to be seen now on each of the two screens.</summary>
    (string Home, string Lock) Seen()
    {
        string One(bool locked) => _l.Behind(locked, DateTime.Now) is var (kind, shot) && shot is not null ? shot.Id : kind;
        return (One(false), One(true));
    }
    /// <summary>What the shelf says is to be seen now.</summary>
    string _marked = "";

    // ------------------------------------------------------------------ all there is

    string Time(int t) => t switch { 0 => Lang.T("Morning", "เช้า"), 1 => Lang.T("Day", "กลางวัน"), 2 => Lang.T("Evening", "เย็น"), _ => Lang.T("Night", "กลางคืน") };

    void ShowShelf()
    {
        _shelf.RemoveAllViews();
        const int Across = 3;
        int gap = _ui.Dp(8), wide = (Math.Min(Resources!.DisplayMetrics!.WidthPixels, _ui.Dp(640)) - 2 * _ui.Dp(16) - (Across - 1) * gap) / Across, high = wide * 3 / 2;
        LinearLayout? row = null;
        var seen = Seen();
        _marked = $"{seen.Home} {seen.Lock}";
        void Cell(string id, string name, string? badge, string kind, Shot? shot)
        {
            if (row is null || row.ChildCount == Across) { row = new LinearLayout(this); _shelf.AddView(row, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, high) { TopMargin = _shelf.ChildCount > 0 ? gap : 0 }); }
            bool home = seen.Home == id, locked = seen.Lock == id, on = home || locked;
            var box = new FrameLayout(this) { ContentDescription = name, Clickable = true, Focusable = true, ClipToOutline = true };
            box.Background = _ui.Round(_ui.Soft, 16);
            var img = new ImageView(this);
            img.SetScaleType(ImageView.ScaleType.CenterCrop);
            box.AddView(img, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            void Pill(string text, bool strong, GravityFlags at)
            {
                var t = _ui.Text(text, 12, strong ? _ui.OnTeal : Color.White, bold: true);
                t.Background = _ui.Round(strong ? _ui.Teal : Color.Argb(150, 20, 16, 30), 10);
                t.SetPadding(_ui.Dp(8), _ui.Dp(2), _ui.Dp(8), _ui.Dp(3));
                t.SetMaxLines(1); t.Ellipsize = TextUtils.TruncateAt.End;
                box.AddView(t, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, at) { LeftMargin = _ui.Dp(6), RightMargin = _ui.Dp(6), TopMargin = _ui.Dp(6), BottomMargin = _ui.Dp(6) });
            }
            if (on) Pill(home && locked ? Lang.T("Both", "ทั้งสองหน้า") : home ? Lang.T("Home", "หน้าหลัก") : Lang.T("Lock", "หน้าล็อก"), true, GravityFlags.Top | GravityFlags.Left);
            if (badge is not null) Pill(badge, false, GravityFlags.Bottom | GravityFlags.Left);
            // The edge, and what shows that it is touched, lie over the picture.
            box.Foreground = _ui.Round(Color.Transparent, 16, press: true, edge: on || _l.Turn == PictureTurn.Times && Chosen() == id ? _ui.Teal : null);
            box.Click += (_, _) => Use(id);
            row.AddView(box, new LinearLayout.LayoutParams(wide, high) { LeftMargin = row.ChildCount > 0 ? gap : 0 });
            Look(kind, shot, Math.Min(wide, 220), Math.Min(wide, 220) * 3 / 2, img.SetImageBitmap);
        }
        for (int i = _l.Shots.Count - 1; i >= 0; i--)
        {
            var s = _l.Shots[i];
            int seconds = Math.Max(1, (int)Math.Round(s.Length));
            string? kind = s.Kind == ShotKind.Clip ? $"▶ {seconds / 60}:{seconds % 60:00}" : s.Kind == ShotKind.Moving ? "GIF" : null;
            Cell(s.Id, s.Kind == ShotKind.Clip ? Lang.T($"Clip {i + 1}", $"คลิปที่ {i + 1}") : Lang.T($"Picture {i + 1}", $"รูปที่ {i + 1}"), _l.Turn == PictureTurn.Times ? Time(s.Time) : kind, "", s);
        }
        Cell(Library.Town, Lang.T("Harbour town", "เมืองท่า"), Lang.T("Harbour town", "เมืองท่า"), Library.Town, null);
        Cell(Library.Winter, Lang.T("Winter night", "คืนหิมะตก"), Lang.T("Winter night", "คืนหิมะตก"), Library.Winter, null);
    }

    /// <summary>A small picture of what it looks like on the screen, opened beside the page.</summary>
    async void Look(string kind, Shot? shot, int w, int h, Action<Bitmap> show)
    {
        var now = DateTime.Now;
        var air = new Walls.Sights(this).Weather;
        string key = shot is not null ? $"{shot.Key} {w} {h}" : kind == Library.Town ? $"{kind} {air} {now.Hour} {now.Minute / 10} {w} {h}" : $"{kind} {w} {h}";
        if (!_small.TryGetValue(key, out var pic))
        {
            await _two.WaitAsync();
            try { if (!_small.TryGetValue(key, out pic)) pic = await Task.Run(() => shot is not null ? Shelf.Small(this, shot, w, h) : kind == Library.Town ? Harbour.Whole(w, h, now, air) : Backdrop.Winter(this, w, h)); }
            finally { _two.Release(); }
            if (pic is null) return;
            _small[key] = pic;
        }
        if (!IsDestroyed) show(pic);
    }

    void Use(string id)
    {
        _l.Use(id, _to, DateTime.Now);
        Walls.Save(this);
        if (_by == Walls.Shown.No) { Toast.MakeText(this, Lang.T("Now set the wallpaper once", "ตั้งวอลเปเปอร์หนึ่งครั้งก่อน"), ToastLength.Short)!.Show(); Papers.Offer(this, WallsPaper.Name); }
        else if (_by == Walls.Shown.CatsOther)
            new AlertDialog.Builder(this)
                .SetMessage(Lang.T("Your home screen shows Mewander with another picture. Put yours behind the cats and the snow?", "ตอนนี้หน้าจอหลักเป็นวอลเปเปอร์ของ Mewander ที่ใช้ภาพอื่น เอารูปในนี้ไปไว้หลังแมวและหิมะไหม"))!
                .SetPositiveButton(Lang.T("Behind the cats", "ไว้หลังแมวและหิมะ"), (_, _) => WithCats())!
                .SetNegativeButton(Lang.T("Without cats", "แบบไม่มีแมว"), (_, _) => Papers.Offer(this, WallsPaper.Name))!.Show();
        else Toast.MakeText(this, _l.Turn == PictureTurn.Times && _l.Shots.Any(s => s.Id == id) ? Lang.T("Now say below what time it is for", "เลือกด้านล่างว่าใช้รูปนี้ตอนไหน") : Lang.T("Changed", "เปลี่ยนแล้ว"), ToastLength.Short)!.Show();
    }

    void Remove(Shot shot) => new AlertDialog.Builder(this)
        .SetMessage(Lang.T("Take this out of the app? The photo or clip itself stays in your gallery.", "เอาออกจากแอปไหม ไฟล์จริงในแกลเลอรียังอยู่"))!
        .SetPositiveButton(Lang.T("Take it out", "เอาออก"), (_, _) => { _l.Drop(shot, DateTime.Now); Walls.Save(this); Pictures.Drop(this, shot.Id); })!
        .SetNegativeButton(Lang.T("Cancel", "ยกเลิก"), (_, _) => { })!.Show();

    // ------------------------------------------------------------------ by themselves

    void ShowTurns()
    {
        _turns.RemoveAllViews();
        if (_l.Shots.Count < 2) return;
        var s = _ui.Section(_turns, Lang.T("Change by themselves", "ให้เปลี่ยนเอง"));
        var row = _ui.Strip(s, 6);
        void Turn(string name, PictureTurn t) => _ui.Chip(row, name, _l.Turn == t, () =>
        {
            _l.Take(t, DateTime.Now);
            // The turns begin with one of the user's own.
            if (t != PictureTurn.Never && _l.Back is Library.Town or Library.Winter) _l.Use(_l.Shots[^1].Id, Library.Where.Home, DateTime.Now);
            Walls.Save(this);
        });
        Turn(Lang.T("Off", "ปิด"), PictureTurn.Never); Turn(Lang.T("When the screen comes on", "ทุกครั้งที่เปิดจอ"), PictureTurn.Wake);
        Turn(Lang.T("Every hour", "ทุกชั่วโมง"), PictureTurn.Hour); Turn(Lang.T("Every day", "ทุกวัน"), PictureTurn.Day); Turn(Lang.T("Morning to night", "ตามเวลา เช้าถึงกลางคืน"), PictureTurn.Times);
        if (_l.Turn != PictureTurn.Times || Now() is not { } chosen) return;
        _ui.Label(s, Lang.T("Tap a picture above, then say what it is for:", "แตะรูปข้างบน แล้วเลือกว่าใช้ตอนไหน:"), 10);
        var at = _ui.Strip(s);
        for (int i = 0; i < 4; i++) { int k = i; _ui.Chip(at, Time(i), chosen.Time == i, () => { chosen.Time = k; Walls.Save(this); }); }
    }

    // ------------------------------------------------------------------ new ones

    /// <summary>The system's own picker: it hands over only what is tapped, so the app needs no permission.</summary>
    void Pick()
    {
        Intent? pick = null;
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            pick = new Intent(Android.Provider.MediaStore.ActionPickImages);
            int most = Math.Min(Math.Max(1, Library.Most - _l.Shots.Count), Android.Provider.MediaStore.PickImagesMaxLimit);
            if (most > 1) pick.PutExtra(Android.Provider.MediaStore.ExtraPickImagesMax, most);
            if (pick.ResolveActivity(PackageManager!) is null) pick = null;
        }
        pick ??= new Intent(Intent.ActionGetContent).SetType("*/*")!.AddCategory(Intent.CategoryOpenable)!.PutExtra(Intent.ExtraMimeTypes, (string[])["image/*", "video/*"])!.PutExtra(Intent.ExtraAllowMultiple, true)!;
        try { StartActivityForResult(pick, AskPictures); }
        catch (ActivityNotFoundException) { Toast.MakeText(this, Lang.T("No app to choose pictures with", "ไม่มีแอปให้เลือกรูป"), ToastLength.Long)!.Show(); }
    }

    protected override void OnActivityResult(int what, Result result, Intent? data)
    {
        base.OnActivityResult(what, result, data);
        if (what is not (AskPictures or AskLink) || result != Result.Ok) return;
        var all = new List<Uri>();
        if (data?.ClipData is { } clip) for (int i = 0; i < clip.ItemCount; i++) if (clip.GetItemAt(i)?.Uri is { } u) all.Add(u);
        if (all.Count == 0 && data?.Data is { } one) all.Add(one);
        Take(all);
    }

    /// <summary>
    /// A clip or a picture from a link. This app never goes to the internet: another one of the family does that, shows how far it is and hands over
    /// what came, which is then kept here like anything else.
    /// </summary>
    void FromLink(string? text)
    {
        var get = new Intent(Family.FromLink).SetPackage(Family.Saver)!.PutExtra("lang", Lang.Code)!;
        if (!string.IsNullOrWhiteSpace(text)) get.PutExtra(Intent.ExtraText, text);
        try { StartActivityForResult(get, AskLink); return; }
        catch (Java.Lang.Exception e) when (e is ActivityNotFoundException or Java.Lang.SecurityException) { }
        bool old = Family.IsThere(this, Family.Saver);
        new AlertDialog.Builder(this)
            .SetTitle(Lang.T("From a link", "โหลดจากลิงก์"))!
            .SetMessage(old
                ? Lang.T("Link Saver is on this phone, but it is an older version that cannot hand its clips over yet. Please install the newer one.", "ในเครื่องมี Link Saver แล้ว แต่เป็นรุ่นเก่าที่ยังส่งคลิปมาให้แอปนี้ไม่ได้ ติดตั้งรุ่นใหม่ก่อนนะ")
                : Lang.T("Clips and pictures from links are fetched by an app of its own, Link Saver, so that this one never needs the internet. Install it, then this button opens it, and what it fetches comes here by itself.",
                    "การโหลดจากลิงก์อยู่ในแอปแยกชื่อ Link Saver แอปวอลเปเปอร์จะได้ไม่ต้องต่ออินเทอร์เน็ต ติดตั้งแอปนั้นแล้วปุ่มนี้จะใช้ได้ คลิปที่โหลดเสร็จจะเข้ามาที่นี่เอง"))!
            .SetPositiveButton(Lang.T("OK", "ตกลง"), (_, _) => { })!
            .Show();
    }

    /// <summary>Several at once from the share menu of another app, or a link to fetch.</summary>
    void Receive(Intent? from)
    {
        if (from?.Action == Intent.ActionSend && from.GetStringExtra(Intent.ExtraText) is { } text) { from.SetAction(Intent.ActionMain); FromLink(text); return; }
        if (from?.Action != Intent.ActionSendMultiple) return;
#pragma warning disable CA1422
        var list = OperatingSystem.IsAndroidVersionAtLeast(33) ? from.GetParcelableArrayListExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(Uri))) : from.GetParcelableArrayListExtra(Intent.ExtraStream);
#pragma warning restore CA1422
        // Only what the other app hands over, never a file that it merely names.
        Take([.. (list ?? new List<object>()).Cast<object>().OfType<Uri>().Where(u => u.Scheme == ContentResolver.SchemeContent)]);
        from.SetAction(Intent.ActionMain);
    }

    async void Take(List<Uri> from)
    {
        if (from.Count == 0) return;
        var (added, why) = await Walls.Add(this, from);
        if (added.Count < from.Count) Toast.MakeText(this, Walls.Say(why), ToastLength.Long)!.Show();
        if (IsDestroyed || added.Count == 0) return;
        // One alone is put in its place at once. Of several, any can be chosen now.
        if (from.Count == 1) StartActivity(new Intent(this, typeof(FrameActivity)).PutExtra(FrameActivity.IdExtra, added[0].Id).PutExtra(FrameActivity.NewExtra, true));
        else Toast.MakeText(this, Lang.T($"{added.Count} added. Tap the one you want.", $"เก็บแล้ว {added.Count} รายการ แตะอันที่อยากใช้ได้เลย"), ToastLength.Long)!.Show();
    }
}
