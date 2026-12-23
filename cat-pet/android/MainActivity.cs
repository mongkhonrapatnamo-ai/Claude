using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using CatPet.Engine;

namespace Mewander;

/// <summary>The app's only page: the cats in their room, the button that lets them out, and all settings below.</summary>
[Activity(Name = "app.mewander.cat.MainActivity", Label = "@string/app_name", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    WindowSoftInputMode = SoftInput.AdjustResize | SoftInput.StateHidden, ScreenOrientation = ScreenOrientation.Portrait,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public sealed class MainActivity : Activity
{
    /// <summary>Whether the page is being looked at.</summary>
    public static bool InFront { get; private set; }

    Options _o = null!;
    Ui _ui = null!;
    Voice _voice = null!;
    Stage _stage = null!;
    LinearLayout _page = null!, _cats = null!, _help = null!;
    Button _go = null!;
    ScrollView _scroll = null!;
    int _cat;
    bool _waiting, _building;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _o = Home.Options(this);
        _voice = new Voice(this);
        Build();
        Home.Changed += Changed;
    }

    protected override void OnResume()
    {
        base.OnResume();
        InFront = true;
        _stage.Go(true);
        ShowState();
        // Back from the system's settings with the permission: go on with what the user wanted.
        if (_waiting && CatService.Allowed(this)) { _waiting = false; LetOut(); }
    }

    protected override void OnPause() { InFront = false; _stage.Go(false); base.OnPause(); }

    protected override void OnDestroy()
    {
        Home.Changed -= Changed;
        _voice.Close();
        base.OnDestroy();
    }

    void Changed()
    {
        if (_building) return;
        _stage.Dressed = _cat;
        _stage.Refresh();
        ShowState();
    }

    void Save() => Home.Save(this);

    // ------------------------------------------------------------------ the page

    void Build()
    {
        _building = true;
        _ui = new Ui(this);
        Window!.DecorView.SetBackgroundColor(_ui.Back);
        // The page's own colour behind the phone's buttons, instead of a grey band.
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) Window.NavigationBarContrastEnforced = false;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            const int DarkIcons = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
            Window.InsetsController?.SetSystemBarsAppearance(_ui.Dark ? 0 : DarkIcons, DarkIcons);
        }
        var root = _ui.Column();
        root.SetPadding(_ui.Dp(16), 0, _ui.Dp(16), 0);
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            // From Android 15 on every page reaches under the phone's bars; before that it is asked for, so that all look the same.
            if (!OperatingSystem.IsAndroidVersionAtLeast(35)) Window.SetDecorFitsSystemWindows(false);
            root.SetOnApplyWindowInsetsListener(new Edges(_ui.Dp(16)));
        }
        else root.SetFitsSystemWindows(true);

        var head = new LinearLayout(this);
        head.SetGravity(GravityFlags.CenterVertical);
        var logo = new ImageView(this);
        logo.SetImageResource(Resource.Drawable.logo);
        head.AddView(logo, new LinearLayout.LayoutParams(_ui.Dp(36), _ui.Dp(36)) { RightMargin = _ui.Dp(10) });
        head.AddView(_ui.Text("Mewander", 22, _ui.Ink, bold: true), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        _ui.Chip(head, "EN", !Lang.IsThai, () => Speak(Lang.En));
        _ui.Chip(head, "ไทย", Lang.IsThai, () => Speak(Lang.Th));
        root.AddView(head, _ui.Wide(6, _ui.Dp(56)));

        var bar = new FrameLayout(this);
        _stage?.Go(false);
        _stage = new Stage(this, _o, _voice, _ui.Dark) { Dressed = _cat, Background = _ui.Round(_ui.Soft, 24) };
        _stage.Picked += i => { if (i == _cat) return; _cat = i; _stage.Dressed = i; ShowCats(); };
        bar.AddView(_stage, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, _ui.Dp(210)));
        root.AddView(bar, _ui.Wide(6));
        _go = _ui.Button("", true, () => { if (Home.IsOut) CatService.Stop(this); else LetOut(); });
        root.AddView(_go, _ui.Wide(12, _ui.Dp(54)));

        _scroll = new ScrollView(this) { VerticalScrollBarEnabled = false };
        _page = _ui.Column();
        _page.SetPadding(0, 0, 0, _ui.Dp(28));
        _scroll.AddView(_page);
        root.AddView(_scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1) { TopMargin = _ui.Dp(6) });

        _help = _ui.Column();
        _page.AddView(_help, _ui.Wide());
        // In the season (or with the theme on) its switch comes first, where one finds it.
        bool first = _o.Christmas || Options.InSeason;
        if (first) Christmas();
        _cats = _ui.Section(_page, Lang.T("My cats", "แมวของฉัน"));
        ShowCats();
        Settings();
        if (!first) Christmas();
        About();
        SetContentView(root);
        ShowState();
        _stage.Go(true);
        _building = false;
    }

    /// <summary>Keeps the page clear of the status bar, the camera hole, the phone's buttons and the keyboard.</summary>
    sealed class Edges(int side) : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var e = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
                v.SetPadding(side + e.Left, e.Top, side + e.Right, e.Bottom);
            }
            return insets;
        }
    }

    void Speak(string code)
    {
        if (_o.Language == code) return;
        foreach (var p in _o.Cats) p.Look.Name = CatProfile.NameIn(p.Look.Name, code);
        Lang.Code = _o.Language = code;
        Save();
        Build();
    }

    void ShowState()
    {
        _go.Text = Home.IsOut ? Lang.T("Bring them home", "เรียกแมวกลับเข้าแอป") : Lang.T("Let the cats out", "ปล่อยแมวออกมาเดินเล่น");
        _help.RemoveAllViews();
        if (CatService.Allowed(this)) return;
        var card = _ui.Column();
        card.Background = _ui.Round(_ui.Soft, 20);
        card.SetPadding(_ui.Dp(16), _ui.Dp(14), _ui.Dp(16), _ui.Dp(14));
        card.AddView(_ui.Text(Lang.T("One permission first", "ขออนุญาตก่อนหนึ่งอย่าง"), 16, _ui.Ink, bold: true));
        card.AddView(_ui.Text(Lang.T("To walk over other apps the cats need “Appear on top” (“Display over other apps” on some phones). Find Mewander in the list and turn it on.",
            "แมวจะเดินทับแอปอื่นได้ต้องเปิดสิทธิ์แสดงทับแอปอื่น (Samsung ภาษาอังกฤษเรียก “Appear on top”) กดปุ่มข้างล่าง หา Mewander ในรายการแล้วเปิดสวิตช์"), 14, _ui.Faint), _ui.Wide(4));
        card.AddView(_ui.Button(Lang.T("Open the setting", "เปิดหน้าตั้งค่า"), false, AskForOverlay), _ui.Wide(10));
        card.AddView(_ui.Text(Lang.T("The switch does not work and the phone says “Restricted setting”? Tap the button below, then ⋮ at the top right and “Allow restricted settings”, and come back to turn the switch on.",
            "ถ้าเปิดสวิตช์ไม่ได้ และขึ้นเตือนเรื่องการตั้งค่าที่จำกัด (Restricted setting) ให้กดปุ่มข้างล่าง แตะ ⋮ มุมขวาบน เลือกอนุญาตการตั้งค่าที่จำกัด (Allow restricted settings) แล้วกลับมาเปิดสวิตช์อีกครั้ง"), 13, _ui.Faint), _ui.Wide(12));
        card.AddView(_ui.Button(Lang.T("App info", "ข้อมูลแอป"), false, () => Open(Android.Provider.Settings.ActionApplicationDetailsSettings)), _ui.Wide(8));
        _help.AddView(card, _ui.Wide(14));
    }

    /// <summary>The cats, and everything about the look of the chosen one.</summary>
    void ShowCats()
    {
        _cat = Math.Clamp(_cat, 0, _o.Cats.Count - 1);
        var pet = _o.Cats[_cat];
        var look = pet.Look;
        _cats.RemoveAllViews();
        void Again(Action change) { change(); Save(); ShowCats(); }

        if (_o.Cats.Count > 1 || _o.Cats.Count < Options.MaxCats)
        {
            var row = _ui.Strip(_cats, 6);
            for (int i = 0; i < _o.Cats.Count; i++)
            {
                int k = i;
                _ui.Tile(row, Model(_o.Cats[i]).Picture, _o.Cats[i].Look.Name, i == _cat, () => { _cat = k; _stage.Dressed = k; ShowCats(); });
            }
            if (_o.Cats.Count < Options.MaxCats)
                _ui.Tile(row, 0, Lang.T("Add a cat", "เพิ่มแมว"), false, () => Again(() =>
                {
                    // One of a kind that is not there yet.
                    _o.Cats.Add(Models.NewCat(Models.All.FirstOrDefault(m => _o.Cats.All(p => p.Look.Model != m.Id)) ?? Models.All[0]));
                    _cat = _o.Cats.Count - 1;
                }));
        }

        _ui.Label(_cats, Lang.T("Name", "ชื่อ"));
        var name = new EditText(this) { Text = look.Name, TextSize = 17, Background = _ui.Round(_ui.Soft, 14), ImeOptions = ImeAction.Done };
        name.SetTextColor(_ui.Ink); name.SetSingleLine(true);
        name.SetFilters([new InputFilterLengthFilter(20)]);
        name.InputType = InputTypes.ClassText | InputTypes.TextFlagCapWords | InputTypes.TextFlagNoSuggestions;
        name.SetPadding(_ui.Dp(14), 0, _ui.Dp(14), 0);
        name.ContentDescription = Lang.T("Name", "ชื่อ");
        void Rename() { if (name.Text?.Trim() is { Length: > 0 } s && s != look.Name) { look.Name = s; Save(); } }
        name.FocusChange += (_, e) => { if (!e.HasFocus) Rename(); };
        name.EditorAction += (_, e) => { Rename(); e.Handled = false; };
        _cats.AddView(name, _ui.Wide(6, _ui.Dp(48)));

        _ui.Label(_cats, Lang.T("Model", "โมเดล"));
        var models = _ui.Strip(_cats);
        foreach (var m in Models.All)
            _ui.Tile(models, m.Picture, m.Label, look.Model == m.Id, () => Again(() =>
            {
                // A cat still called after its model takes the new model's name.
                if (Models.All.Any(e => look.Name == e.NameEn || look.Name == e.NameTh)) look.Name = Lang.T(m.NameEn, m.NameTh);
                look.Model = m.Id;
            }));

        _ui.Label(_cats, Lang.T("Coat", "สีขน"));
        var coats = _ui.Strip(_cats);
        _ui.Chip(coats, Lang.T("Its own", "สีเดิม"), pet.Own, () => Again(() => pet.Own = true));
        void Coat(string label, Action<CatProfile> put)
        {
            var p = new CatProfile(); put(p);
            bool on = !pet.Own && look.Base == p.Base && look.Second == p.Second;
            _ui.Swatch(coats, label, Color.ParseColor(p.Base), Color.ParseColor(p.Second), on, () => Again(() =>
            {
                // Eyes, nose and collar go back to the usual ones, then the coat goes on.
                var fresh = new CatProfile { Name = look.Name, Model = look.Model, Hat = look.Hat, Scarf = look.Scarf, Acc = look.Acc };
                put(fresh); pet.Look = fresh; pet.Own = false;
            }));
        }
        foreach (var (label, b, s) in CatProfile.Coats) Coat(label, p => { p.Base = b; p.Second = s; });
        foreach (var (label, apply) in CatProfile.Presets) Coat(label, apply);

        _ui.Label(_cats, _o.Christmas ? Lang.T("Outfit (the Christmas theme adds its own hats)", "ชุด (ธีมคริสต์มาสใส่หมวกให้เอง)") : Lang.T("Outfit", "ชุด"));
        var outfits = _ui.Strip(_cats);
        foreach (var o in CatProfile.Outfits) _ui.Chip(outfits, o.Name, look.Wearing == o.Key, () => Again(() => look.Wear(o.Key)));

        if (_o.Cats.Count > 1)
            _cats.AddView(_ui.Button(Lang.T($"Say goodbye to {look.Name}", $"เอา{look.Name}ออก"), false, () => Again(() => _o.Cats.RemoveAt(_cat))), _ui.Wide(16));
    }

    static Models.Entry Model(Pet p) => Models.All.FirstOrDefault(m => m.Id == p.Look.Model) ?? Models.All[0];

    void Christmas()
    {
        var s = _ui.Section(_page, Lang.T("Christmas and snow", "คริสต์มาสและหิมะ"));
        _ui.Toggle(s, Lang.T("Christmas theme", "ธีมคริสต์มาส"), Lang.T("Snow to wade through, a tree, a present and warm hats", "หิมะให้เดินลุย ต้นคริสต์มาส ของขวัญ และหมวกอุ่น ๆ"),
            _o.Christmas, v => { _o.Christmas = v; Save(); ShowCats(); });
        _ui.Toggle(s, Lang.T("Falling snow", "หิมะตก"), Lang.T("Over the whole screen", "ตกทั่วทั้งจอ"), _o.FallingSnow, v => { _o.FallingSnow = v; Save(); });
        _ui.Toggle(s, Lang.T("Fairy lights", "ไฟประดับ"), Lang.T("Along the top of the screen", "ที่ขอบบนของจอ"), _o.Lights, v => { _o.Lights = v; Save(); });
    }

    void Settings()
    {
        var s = _ui.Section(_page, Lang.T("Toys and home", "ของเล่นและบ้าน"));
        _ui.Toggle(s, Lang.T("Ball", "ลูกบอล"), Lang.T("Always out; throw it for them", "อยู่บนจอตลอด โยนให้แมวเล่นได้"), _o.Ball, v => { _o.Ball = v; Save(); });
        var balls = _ui.Strip(s);
        void Balls()
        {
            balls.RemoveAllViews();
            for (int i = 0; i < Sprites.BallLooks; i++) { int k = i; _ui.Chip(balls, Sprites.BallNames[i], _o.BallLook == i, () => { _o.BallLook = k; Save(); Balls(); }); }
        }
        Balls();
        _ui.Toggle(s, Lang.T("Cat tree", "คอนโดแมว"), null, _o.Tree, v => { _o.Tree = v; Save(); });
        _ui.Toggle(s, Lang.T("Cat grass", "หญ้าแมว"), null, _o.Grass, v => { _o.Grass = v; Save(); });

        s = _ui.Section(_page, Lang.T("On the screen", "บนหน้าจอ"));
        _ui.Slider(s, Lang.T("Size", "ขนาด"), 50, 150, (int)Math.Round(_o.Size * 100), v => v + "%", v => { _o.Size = v / 100.0; Save(); });
        _ui.Slider(s, Lang.T("Height above the bottom", "ความสูงจากขอบล่าง"), 0, 160, _o.Lift, v => v == 0 ? Lang.T("On the edge", "ชิดขอบ") : v.ToString(), v => { _o.Lift = v; Save(); });
        // Older phones do not say where the keyboard is or whether an app fills the screen.
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            _ui.Toggle(s, Lang.T("Up on the keyboard", "ขึ้นไปเดินบนคีย์บอร์ด"), Lang.T("While you type; off = they wait behind it", "ตอนพิมพ์ ถ้าปิดไว้ แมวจะรออยู่หลังคีย์บอร์ด"), _o.OnKeyboard, v => { _o.OnKeyboard = v; Save(); });
            _ui.Toggle(s, Lang.T("Hide in full-screen apps", "ซ่อนตอนแอปเต็มจอ"), Lang.T("Games and films", "เช่น เกมและหนัง"), _o.HideInFullScreen, v => { _o.HideInFullScreen = v; Save(); });
        }
        _ui.Toggle(s, Lang.T("Extra smooth", "ลื่นเป็นพิเศษ"), Lang.T("60 pictures a second; uses more battery", "60 ภาพต่อวินาที กินแบตมากขึ้น"), _o.Smooth, v => { _o.Smooth = v; Save(); });

        s = _ui.Section(_page, Lang.T("Sound and touch", "เสียงและการสั่น"));
        _ui.Toggle(s, Lang.T("Meow", "เสียงร้องเหมียว"), Lang.T("Quiet when the phone is on silent", "เงียบเองเมื่อเปิดโหมดเงียบ"), _o.Sounds, v => { _o.Sounds = v; Save(); });
        _ui.Toggle(s, Lang.T("Purr in your hand", "สั่นตามเสียงคราง"), Lang.T("Hold a finger on a cat to feel it", "แตะแมวค้างไว้แล้วจะรู้สึก"), _o.Purr, v => { _o.Purr = v; Save(); });

    }

    void About()
    {
        var s = _ui.Section(_page, Lang.T("Good to know", "ควรรู้"));
        foreach (var line in new[]
                 {
                     Lang.T("Tap a cat and it answers. Hold to stroke it. Drag to pick it up; let go and it lands on its feet.", "แตะแมวแล้วมันจะร้องตอบ แตะค้างคือลูบ ลากคืออุ้ม ปล่อยแล้วมันลงยืนเอง"),
                     Lang.T("Feed, call or put them away from the notification at the top of the phone.", "ให้อาหาร เรียก หรือเก็บแมวได้จากการแจ้งเตือนด้านบนของมือถือ"),
                     Lang.T("Some bank apps do not work while anything is shown on top of them. Put the cats away first.", "แอปธนาคารบางแอปไม่ให้ใช้ขณะมีอะไรแสดงทับอยู่ ให้เก็บแมวก่อน"),
                     Lang.T("If the phone sends the cats home by itself, set Mewander's battery use to Unrestricted in App info.", "ถ้ามือถือเก็บแมวเองบ่อย ๆ ให้เข้าข้อมูลแอป แล้วตั้งแบตเตอรี่ของ Mewander เป็น “ไม่จำกัด”"),
                     Lang.T("The app has no internet access. Everything stays on this phone.", "แอปนี้ไม่ใช้อินเทอร์เน็ต ข้อมูลทั้งหมดอยู่ในเครื่องนี้"),
                     Lang.T("Cats drawn with the help of AI.", "วาดแมวโดยใช้ AI ช่วย"),
                 })
            _ui.Label(s, "•  " + line, 8);
        s.AddView(_ui.Button(Lang.T("App info", "ข้อมูลแอป"), false, () => Open(Android.Provider.Settings.ActionApplicationDetailsSettings)), _ui.Wide(14));
    }

    // ------------------------------------------------------------------ letting them out

    void LetOut()
    {
        if (!CatService.Allowed(this)) { AskForOverlay(); return; }
        // Without this one the cats walk all the same, only the notification with their buttons stays hidden.
        if (OperatingSystem.IsAndroidVersionAtLeast(33) && CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted && !Asked)
        {
            Asked = true;
            RequestPermissions([Manifest.Permission.PostNotifications], 1);
            return;
        }
        CatService.Start(this);
    }

    bool Asked
    {
        get => GetSharedPreferences("mewander", FileCreationMode.Private)!.GetBoolean("asked", false);
        set => GetSharedPreferences("mewander", FileCreationMode.Private)!.Edit()!.PutBoolean("asked", value)!.Apply();
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == 1) CatService.Start(this);
    }

    void AskForOverlay()
    {
        _waiting = true;
        Open(Android.Provider.Settings.ActionManageOverlayPermission);
    }

    void Open(string page)
    {
        try { StartActivity(new Intent(page, Android.Net.Uri.Parse("package:" + PackageName))); }
        catch (ActivityNotFoundException) { StartActivity(new Intent(Android.Provider.Settings.ActionSettings)); }
    }
}
