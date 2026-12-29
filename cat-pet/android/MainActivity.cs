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

/// <summary>The app's only page: the cats in their room, the buttons that let them out and switch the snow on and off, and all settings below.</summary>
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
    /// <summary>What is said about the cat at the battery while the cats are in the app, while they are out, and while it cannot know the home screen.</summary>
    View? _batteryHome, _batteryOut, _batteryPaper;
    Button _go = null!, _snow = null!;
    Switch? _snowToo;
    ScrollView _scroll = null!;
    int _cat;
    bool _building;
    static bool _waiting;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _o = Home.Options(this);
        _voice = new Voice(this);
        Build();
        Home.Changed += Changed;
        Far.Changed += FarChanged;
    }

    protected override void OnResume()
    {
        base.OnResume();
        InFront = true;
        _stage.Go(true);
        ShowState();
        ShowHome();                 // the wallpaper may have been set meanwhile, or the icons marked
        ShowBattery();
        // Back from the system's settings with the permission: go on with what the user wanted.
        if (_marking > 0 && Launcher.Now - _marking < 300) { _waiting = false; Mark(anew: false, _markAuto); }
        else if (_waiting && CatService.Allowed(this)) { _waiting = false; LetOut(); }
    }

    protected override void OnPause()
    {
        InFront = false; _stage.Go(false);
        if (Check.On) { Check.Save(Window!.DecorView, "app"); Check.Save(_page, "settings"); }
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        Home.Changed -= Changed;
        Far.Changed -= FarChanged;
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
        // A tap on a cat brings up its food and toys, as it does outside.
        var toys = new ToyBar(this, Resources!.DisplayMetrics!.WidthPixels / (double)Resources.DisplayMetrics.Density - 32) { Visibility = ViewStates.Gone };
        bar.AddView(toys, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.CenterHorizontal) { TopMargin = _ui.Dp(8) });
        int turn = 0;
        void Toys(bool stay)
        {
            toys.Cats = _o.Cats.Count;
            toys.Visibility = ViewStates.Visible;
            int now = ++turn;
            if (!stay) toys.PostDelayed(() => { if (now == turn) toys.Visibility = ViewStates.Gone; }, 4500);
        }
        CatCommand? playing = null;
        _stage.Tapped += () => Toys(playing is not null);
        toys.Chosen += what => { toys.Playing = playing = _stage.Toy(what); Toys(playing is not null); };
        _go = _ui.Button("", true, () => { if (Home.IsOut) CatService.Stop(this); else LetOut(); });
        // Each for itself: it may snow without cats, and the cats may walk without snow.
        _snow = _ui.Button("", false, () => { _o.Snow = !_o.Snow; Save(); });
        // Both at the same height, even when their words are of different sizes.
        var two = new LinearLayout(this) { BaselineAligned = false };
        two.AddView(_go, new LinearLayout.LayoutParams(0, _ui.Dp(54), 1.6f));
        two.AddView(_snow, new LinearLayout.LayoutParams(0, _ui.Dp(54), 1) { LeftMargin = _ui.Dp(10) });
        foreach (var b in new[] { _go, _snow })
        {
            b.SetMaxLines(1); b.SetPadding(_ui.Dp(12), 0, _ui.Dp(12), 0);
            b.SetAutoSizeTextTypeUniformWithConfiguration(11, 17, 1, (int)Android.Util.ComplexUnitType.Sp);
        }
        root.AddView(two, _ui.Wide(12));

        _scroll = new ScrollView(this) { VerticalScrollBarEnabled = false };
        _page = _ui.Column();
        _page.SetPadding(0, 0, 0, _ui.Dp(28));
        _scroll.AddView(_page);
        root.AddView(_scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1) { TopMargin = _ui.Dp(6) });

        _help = _ui.Column();
        _page.AddView(_help, _ui.Wide());
        Battery();
        // In the season (or with the theme on) its switch comes first, where one finds it.
        bool first = _o.Christmas || Options.InSeason;
        _stage.Page = _decorPage;
        if (first) { Christmas(); HomeScreen(); Decorations(); }
        _cats = _ui.Section(_page, Lang.T("My cats", "แมวของฉัน"));
        ShowCats();
        if (!first) { HomeScreen(); Decorations(); }
        Settings();
        if (!first) Christmas();
        About();
        SetContentView(root);
        ShowState();
        _stage.Go(true);
        _building = false;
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
        _snow.Text = _o.Snow ? Lang.T("Snow off", "ปิดหิมะ") : Lang.T("Snow on", "เปิดหิมะ");
        _snow.ContentDescription = _o.Snow ? Lang.T("It is snowing. Turn all snow off", "หิมะเปิดอยู่ แตะเพื่อปิดหิมะทั้งหมด") : Lang.T("All snow is off. Turn it on", "หิมะปิดอยู่ แตะเพื่อเปิด");
        _ui.Fill(_snow, _o.Snow, Resource.Drawable.ic_snow);
        if (_snowToo is { } too && too.Checked != _o.Snow) too.Checked = _o.Snow;
        ShowBattery();
        _help.RemoveAllViews();
        var card = _ui.Column();
        card.Background = _ui.Round(_ui.Soft, 20);
        card.SetPadding(_ui.Dp(16), _ui.Dp(14), _ui.Dp(16), _ui.Dp(14));
        if (CatService.Allowed(this))
        {
            // Where one sees it at once, until it has been done: one button for the wallpaper and all the icons.
            if (!_o.Snow || (SnowWallpaper.IsSet(this).Home && _o.Pages.Any(p => p.Count > 0))) return;
            card.AddView(_ui.Text(Lang.T("Snow on your home screen", "ให้หิมะเกาะหน้าจอหลัก"), 16, _ui.Ink, bold: true));
            card.AddView(_ui.Text(Lang.T("One button for everything. After it you only swipe through your pages.", "ปุ่มเดียวจบ หลังกดแล้วแค่ปัดหน้าจอหลักไปทีละหน้า แอปหาไอคอนและวางหิมะให้เอง"), 14, _ui.Faint), _ui.Wide(4));
            card.AddView(_ui.Button(Lang.T("Set up the snow for me", "ตั้งหิมะให้อัตโนมัติ"), true, () => Mark(anew: true, auto: true)), _ui.Wide(10));
            _help.AddView(card, _ui.Wide(14));
            return;
        }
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

        Ui.Tiled? tile = null;
        if (_o.Cats.Count > 1 || _o.Cats.Count < Options.MaxCats)
        {
            var row = _ui.Strip(_cats, 6);
            for (int i = 0; i < _o.Cats.Count; i++)
            {
                int k = i;
                var one = _ui.Tile(row, Model(_o.Cats[i]).Picture, _o.Cats[i].Look.Name, i == _cat, () => { _cat = k; _stage.Dressed = k; ShowCats(); });
                if (i == _cat) tile = one;
                Portrait(one, _o.Cats[i]);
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
        Button? bye = null;
        string Bye() => Lang.T($"Say goodbye to {look.Name}", $"เอา {look.Name} ออก");
        // The name is taken over while it is typed: a tap elsewhere on the page does not take the focus away from the box, so there is no
        // other moment that surely comes. Everything on the page that says the name goes along.
        name.AfterTextChanged += (_, _) =>
        {
            if (name.Text?.Trim() is not { Length: > 0 } s || s == look.Name) return;
            look.Name = s;
            Save();
            tile?.Show(s);
            if (bye is not null) bye.Text = Bye();
        };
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
            _cats.AddView(bye = _ui.Button(Bye(), false, () => Again(() => _o.Cats.RemoveAt(_cat))), _ui.Wide(16));
    }

    /// <summary>The portraits that have been drawn, by what the cat looked like.</summary>
    readonly Dictionary<string, Android.Graphics.Bitmap> _portraits = [];

    /// <summary>Puts the cat as it looks now on its tile: its coat and clothes, not the picture that belongs to the model.</summary>
    async void Portrait(Ui.Tiled tile, Pet pet)
    {
        var look = pet.Look.Clone();
        look.Name = "";                                                   // it is not in the picture
        string key = (pet.Own ? "own " : "") + look.ToJson();
        if (!_portraits.TryGetValue(key, out var b))
        {
            b = await _ui.Picture(pet);
            if (b is null || IsDestroyed) return;
            if (_portraits.Count > 24) _portraits.Clear();
            _portraits[key] = b;
        }
        tile.Show(b);
    }

    static Models.Entry Model(Pet p) => Models.All.FirstOrDefault(m => m.Id == p.Look.Model) ?? Models.All[0];

    void Christmas()
    {
        var s = _ui.Section(_page, Lang.T("Christmas and snow", "คริสต์มาสและหิมะ"));
        _ui.Toggle(s, Lang.T("Christmas theme", "ธีมคริสต์มาส"), Lang.T("Snow to wade through, a tree, a present and warm hats", "หิมะให้เดินลุย ต้นคริสต์มาส ของขวัญ และหมวกอุ่น ๆ"),
            _o.Christmas, v => { _o.Christmas = v; Save(); ShowCats(); });
        // It goes along with the theme until it is set by itself.
        _snowToo = _ui.Toggle(s, Lang.T("All snow", "หิมะทั้งหมด"), Lang.T("Falling, on the ground, on the icons, and the ice. The same as the button at the top.", "หิมะตก หิมะบนพื้น บนไอคอน และน้ำแข็งขอบจอ เหมือนปุ่มข้างบน"),
            _o.Snow, v => { if (v == _o.Snow) return; _o.Snow = v; Save(); });
        _ui.Chip(_ui.Strip(s, 2), Lang.T("+ Snow button in the pull-down panel", "+ ปุ่มหิมะในแถบที่ปัดลงมา"), false, () =>
        {
            if (!SnowTile.Offer(this)) Toast.MakeText(this, Lang.T("Pull the panel down twice, tap the pencil, and drag “Mewander snow” into it.", "ปัดแถบด้านบนลงมาสองครั้ง แตะรูปดินสอ แล้วลาก “หิมะ Mewander” เข้าไป"), ToastLength.Long)!.Show();
        });
        Where(s, () => _o.SnowAlways, v => _o.SnowAlways = v);
        _ui.Toggle(s, Lang.T("Falling snow", "หิมะตก"), Lang.T("Over the whole screen", "ตกทั่วทั้งจอ"), _o.FallingSnow, v => { _o.FallingSnow = v; Save(); });
        Where(s, () => _o.FlakesAlways, v => _o.FlakesAlways = v);
        _ui.Toggle(s, Lang.T("Play with the snow", "เล่นหิมะด้วยนิ้ว"), Lang.T("Push it slowly to roll a ball, stack three for a snowman. Try it in the room above.", "ถูช้า ๆ ให้เป็นก้อน วางซ้อนกันสามก้อนได้ตุ๊กตาหิมะ ลองเล่นในห้องข้างบนได้เลย"), _o.PlaySnow, v => { _o.PlaySnow = v; Save(); });
        _ui.Toggle(s, Lang.T("Fairy lights", "ไฟประดับ"), Lang.T("Along the top of the screen", "ที่ขอบบนของจอ"), _o.Lights, v => { _o.Lights = v; Save(); });
        Where(s, () => _o.LightsAlways, v => _o.LightsAlways = v);
        _ui.Label(s, Lang.T("Look of the snow", "แบบของหิมะ"));
        var looks = _ui.Strip(s);
        void Looks()
        {
            looks.RemoveAllViews();
            _ui.Chip(looks, Lang.T("Soft", "นุ่มฟู"), _o.SoftSnow, () => { _o.SoftSnow = true; Save(); Looks(); });
            _ui.Chip(looks, Lang.T("Pixel blocks", "บล็อกพิกเซล"), !_o.SoftSnow, () => { _o.SoftSnow = false; Save(); Looks(); });
        }
        Looks();
    }

    /// <summary>Two buttons: something is to be seen on the home screen and the lock screen only, or over other apps as well.</summary>
    void Where(LinearLayout to, Func<bool> always, Action<bool> set)
    {
        var row = _ui.Strip(to, 2);
        void Show()
        {
            row.RemoveAllViews();
            _ui.Chip(row, Lang.T("Home + lock", "หน้าหลัก + ล็อก"), !always(), () => { set(false); Save(); Show(); });
            _ui.Chip(row, Lang.T("Always show", "แสดงตลอด"), always(), () => { set(true); Save(); Show(); });
        }
        Show();
    }

    // ------------------------------------------------------------------ decorations

    LinearLayout? _decor, _tiles;
    int _decorPage;

    void Decorations()
    {
        _decor = _ui.Section(_page, Lang.T("Decorations", "ของตกแต่ง"));
        _tiles = null;
        ShowDecor();
    }

    void ShowDecor()
    {
        if (_decor is not { } s) return;
        int shifted = (_tiles?.Parent as View)?.ScrollX ?? 0;
        s.RemoveAllViews();
        int page = _decorPage = Math.Clamp(_decorPage, 0, _o.Pages.Count - 1);
        _stage.Page = page;
        void Again() { Save(); ShowDecor(); }

        _ui.Label(s, Lang.T("They stand on the pages of your home screen and stay there when you swipe on, so every page has room of its own. The cats walk from page to page. The room above shows the page you choose.",
            "ของแต่ละชิ้นอยู่ประจำหน้าของมันบนหน้าจอหลัก ปัดไปหน้าอื่นก็ไม่ตามไป ทุกหน้าจึงมีที่ว่างของตัวเอง ส่วนแมวเดินข้ามหน้าได้ ห้องข้างบนแสดงหน้าที่เลือกอยู่"), 4);
        var pages = _ui.Strip(s);
        for (int i = 0; i < _o.Pages.Count; i++) { int k = i; _ui.Chip(pages, Lang.T($"Page {i + 1}", $"หน้า {i + 1}"), i == page, () => { _decorPage = _stage.Page = k; _stage.Refresh(); ShowDecor(); }); }
        if (_o.Pages.Count < Options.MaxPages) _ui.Chip(pages, Lang.T("+ page", "+ เพิ่มหน้า"), false, () => { _o.Pages.Add([]); _decorPage = _o.Pages.Count - 1; Again(); ShowHome(); });
        _tiles = _ui.Strip(s);
        foreach (var p in _o.Pieces)
            _ui.Tile(_tiles, _ui.Picture(p.Kind), p.Name, p.IsOn(_o, page), () => { p.Put(_o, page, !p.IsOn(_o, page)); Again(); });
        if (shifted > 0 && _tiles.Parent is View scroll) scroll.Post(() => scroll.ScrollX = shifted);
        foreach (var p in _o.Pieces.Where(p => p.IsOn(_o, page)))
        {
            _ui.Slider(s, p.Name, 0, 100, (int)Math.Round(p.At(page) * 100), v => v < 34 ? Lang.T("Left", "ซ้าย") : v > 66 ? Lang.T("Right", "ขวา") : Lang.T("Middle", "กลาง"), v => { p.Move(page, v / 100.0); Save(); });
            _ui.Toggle(s, Lang.T("Always show", "แสดงตลอด"), Lang.T("On every page, and over other apps too", "ขึ้นทุกหน้า และตอนเปิดแอปอื่นด้วย"), p.Always, v => { p.Always = v; Save(); });
        }
    }

    // ------------------------------------------------------------------ the home screen and the lock screen

    const int AskPicture = 11, AskScreenshot = 12, AskScreen = 13;
    LinearLayout? _home;
    static int _askedPage;

    void HomeScreen()
    {
        _home = _ui.Section(_page, Lang.T("Home and lock screen", "หน้าจอหลักและหน้าล็อก"));
        ShowHome();
    }

    void ShowHome()
    {
        if (_home is not { } s) return;
        s.RemoveAllViews();
        void Step(string n, string title, string about)
        {
            s.AddView(_ui.Text($"{n}  {title}".Trim(), 16, _ui.Ink, bold: true), _ui.Wide(14));
            s.AddView(_ui.Text(about, 13, _ui.Faint), _ui.Wide(2));
        }

        var (home, locked) = SnowWallpaper.IsSet(this);
        int marked = _o.Pages.Count(p => p.Count > 0);
        // What is there already and what is missing, so that nobody has to wonder why no snow is to be seen.
        void Line(bool good, string yes, string no) => s.AddView(_ui.Text(good ? "✓  " + yes : "✗  " + no, 14, good ? _ui.Teal : _ui.Warn, bold: !good), _ui.Wide(6));
        Line(home, Lang.T("Snowy wallpaper on the home screen", "วอลเปเปอร์หิมะอยู่บนหน้าจอหลักแล้ว"), Lang.T("Snowy wallpaper not on the home screen yet: use the button below", "ยังไม่ได้ตั้งวอลเปเปอร์หิมะบนหน้าจอหลัก กดปุ่มข้างล่างได้เลย"));
        Line(marked > 0, Lang.T($"Icons known on {marked} of {_o.Pages.Count} pages", $"รู้ตำแหน่งไอคอนแล้ว {marked} จาก {_o.Pages.Count} หน้า"), Lang.T("The app does not know your icons yet: use the button below", "แอปยังไม่รู้ตำแหน่งไอคอน กดปุ่มข้างล่างได้เลย"));
        if (!_o.Snow) Line(false, "", Lang.T("Snow is switched off: button at the top of this page", "ปิดหิมะอยู่ เปิดได้ที่ปุ่มบนสุดของหน้านี้"));
        if (!_o.OnIcons) Line(false, "", Lang.T("Snow on icons is switched off, see below", "ปิดหิมะบนไอคอนอยู่ เปิดได้ข้างล่าง"));
        if (home) Line(locked, Lang.T("Snowy wallpaper on the lock screen", "วอลเปเปอร์หิมะอยู่บนหน้าล็อกแล้ว"), Lang.T("Not on the lock screen: set it again and choose both screens", "หน้าล็อกยังไม่มี ตั้งอีกครั้งแล้วเลือกทั้งสองหน้าจอ"));

        Step("", Lang.T("All of it by itself", "ตั้งทั้งหมดให้อัตโนมัติ"),
            Lang.T("Press once. If the snowy wallpaper is not set yet, its page opens first: tap “Set as wallpaper”, then “Home and lock screens”. Then the phone asks whether to start recording or casting, its usual question: tap Start. After that only swipe through the pages of your home screen. The app finds icons, folders and widgets by itself, lays the snow and closes when it has seen every page. Nothing to draw, nothing to save. No picture is kept or sent.",
                "กดครั้งเดียว ถ้ายังไม่ได้ตั้งวอลเปเปอร์หิมะ หน้าตั้งจะเปิดขึ้นมาก่อน ให้กดตั้งเป็นวอลเปเปอร์ แล้วเลือก “หน้าจอหลักและหน้าจอล็อก” จากนั้นมือถือจะถามว่าจะบันทึกหรือแคสต์หน้าจอไหม เป็นคำถามปกติของเครื่อง ให้กดเริ่ม แล้วแค่ปัดหน้าจอหลักไปทีละหน้า แอปหาไอคอน โฟลเดอร์ และวิดเจ็ตเอง วางหิมะให้ แล้วปิดตัวเองเมื่อครบทุกหน้า ไม่ต้องวาด ไม่ต้องกดบันทึก ไม่เก็บและไม่ส่งภาพไปไหน"));
        s.AddView(_ui.Button(Lang.T("Set up the snow for me", "ตั้งหิมะให้อัตโนมัติ"), true, () => Mark(anew: true, auto: true)), _ui.Wide(10));
        _ui.Label(s, Lang.T("Moved some icons later? A small button comes up on the home screen: tap it, and the snow follows. Or press the one above again.",
            "ย้ายไอคอนทีหลัง จะมีปุ่มเล็ก ๆ ขึ้นบนหน้าจอหลัก แตะแล้วหิมะตามไปเอง หรือกดปุ่มข้างบนอีกครั้งก็ได้"), 8);
        if (_o.HasEarlier) _ui.Chip(_ui.Strip(s), Lang.T("Back to the marks from before", "กลับไปใช้ตำแหน่งก่อนหน้านี้"), false, () => { _o.TakeEarlier(); Save(); ShowHome(); ShowDecor(); });

        Step("", Lang.T("The wallpaper", "ภาพวอลเปเปอร์"),
            Lang.T("The phone tells only the wallpaper when the home screen is open and which page is shown. That is why the snow and the cats there need the one of this app.",
                "มือถือบอกเฉพาะวอลเปเปอร์ว่าหน้าจอหลักเปิดอยู่และอยู่หน้าไหน หิมะกับแมวบนหน้านั้นจึงต้องใช้วอลเปเปอร์ของแอปนี้"));
        Backs(s);
        s.AddView(_ui.Button(home ? Lang.T("Open the wallpaper page again", "เปิดหน้าตั้งวอลเปเปอร์อีกครั้ง") : Lang.T("Set as wallpaper", "ตั้งเป็นวอลเปเปอร์"), false, () => OfferPaper()), _ui.Wide(10));

        Step("", Lang.T("Or draw by hand", "หรือวาดเอง"),
            Lang.T("Your home screen opens with a small bar. Swipe to a page and tap “Draw this page”: the app finds icons, folders and widgets of any shape. Then draw more, rub out or zoom in as you like. The phone first asks whether to start recording or casting, its usual question: tap Start. The screen is read only when you tap “Draw this page”, and no picture is kept or sent.",
                "หน้าจอหลักจะเปิดขึ้นพร้อมแถบเล็ก ๆ ปัดไปหน้าที่ต้องการแล้วกด “วาดหน้านี้” แอปจะหาไอคอน โฟลเดอร์ และวิดเจ็ตให้ทุกรูปทรง จากนั้นวาดเพิ่ม ลบ หรือซูมได้ตามใจ ก่อนเริ่ม มือถือจะถามว่าจะบันทึกหรือแคสต์หน้าจอไหม เป็นคำถามปกติของเครื่อง ให้กดเริ่ม แอปอ่านหน้าจอเฉพาะตอนกด “วาดหน้านี้” ไม่เก็บและไม่ส่งภาพไปไหน"));
        s.AddView(_ui.Button(Lang.T("Open the home screen and draw", "เปิดหน้าจอหลักแล้ววาด"), false, () => Mark(anew: true, auto: false)), _ui.Wide(10));
        _ui.Label(s, Lang.T("Or use a screenshot of a page:", "หรือใช้ภาพแคปหน้าจอของแต่ละหน้าแทน:"), 14);
        var pages = _ui.Strip(s);
        for (int i = 0; i < _o.Pages.Count; i++)
        {
            int k = i, n = _o.IsRough(i) ? _o.Pages[i].Count : _o.Pages[i].Count + _o.Dock.Count;
            _ui.Chip(pages, Lang.T($"Page {i + 1}", $"หน้า {i + 1}") + (n > 0 ? Lang.T($": {n} ✓", $": {n} จุด ✓") : ""), n > 0, () => { _askedPage = k; Ask(AskScreenshot); });
        }
        if (_o.Pages.Count < Options.MaxPages) _ui.Chip(pages, Lang.T("+ another page", "+ เพิ่มหน้า"), false, () => { _o.Pages.Add([]); Save(); ShowHome(); ShowDecor(); });
        if (_o.Pages.Count > 1) _ui.Chip(pages, Lang.T("− last page", "− ลบหน้าสุดท้าย"), false, () => { _o.DropPage(); Save(); ShowHome(); ShowDecor(); });

        _ui.Toggle(s, Lang.T("Snow and cats on the icons", "หิมะและแมวบนไอคอน"), null, _o.OnIcons, v => { _o.OnIcons = v; Save(); });
        _ui.Toggle(s, Lang.T("Ice at the edges of the screen", "น้ำแข็งเกาะขอบจอ"), Lang.T("On the home screen and the lock screen", "ทั้งหน้าจอหลักและหน้าล็อก"), _o.Ice, v => { _o.Ice = v; Save(); });
        _ui.Label(s, Lang.T("On the lock screen the cats play by themselves. To stroke, carry or feed them, unlock the phone and let them out.",
            "บนหน้าล็อก แมวจะเล่นกันเองให้ดู ถ้าจะลูบ อุ้ม หรือให้อาหาร ให้ปลดล็อกแล้วปล่อยแมวออกมา"), 10);

        // Every maker's home screen turns its pages a little differently.
        _ui.Label(s, Lang.T("Does the snow not keep up with the icons? Swipe between the pages of the home screen for a while, come back, copy this and send it in the chat. It holds the times and places of your touches there, no pictures and no names of apps.",
            "หิมะตามไอคอนไม่ทันหรือ ให้ปัดหน้าจอหลักไปมาสักพัก กลับมากดปุ่มนี้ แล้ววางในแชท ในนั้นมีแค่เวลาและตำแหน่งที่นิ้วแตะบนหน้าจอหลัก ไม่มีภาพและไม่มีชื่อแอป"), 14);
        _ui.Chip(_ui.Strip(s), Lang.T("Copy how the pages moved", "คัดลอกบันทึกการปัดหน้า"), false, () =>
        {
            if (Diary.Any && GetSystemService(ClipboardService) is Android.Content.ClipboardManager board) board.PrimaryClip = ClipData.NewPlainText("Mewander", Diary.Text(this));
            Toast.MakeText(this, Diary.Any ? Lang.T("Copied", "คัดลอกแล้ว") : Lang.T("Nothing yet. Swipe on the home screen first.", "ยังไม่มีบันทึก ไปปัดหน้าจอหลักก่อน"), ToastLength.Short)!.Show();
        });
        Apart(s);
    }

    /// <summary>What can be behind the icons.</summary>
    void Backs(LinearLayout s)
    {
        void Take(string back) { _o.Back = back; Save(); ShowHome(); }
        var row = _ui.Strip(s);
        var town = _ui.Tile(row, Resource.Drawable.winter_night, Lang.T("Harbour town", "เมืองท่า"), _o.Back == Options.Town, () => Take(Options.Town));
        var night = _ui.Tile(row, Resource.Drawable.winter_night, Lang.T("Winter night", "คืนหิมะตก"), _o.Back == Options.Winter, () => Take(Options.Winter));
        Town(town); Winter(night);
        // The app for wallpapers has room for many, and for clips. What is chosen there can be behind the cats.
        bool there = Far.IsThere(this);
        if (there)
        {
            var walls = _ui.Tile(row, Resource.Drawable.winter_night, Lang.T("Walls app", "แอป Walls"), _o.Back == Options.Walls, () => { if (_o.Back != Options.Walls) { Take(Options.Walls); Far.Ask(this); } else OpenWalls(); });
            var (kind, shot) = Far.Library(this).Behind(false, DateTime.Now);
            if (shot is not null) Small(walls, shot); else if (kind == Library.Town) Town(walls); else Winter(walls);
        }
        var own = _ui.Tile(row, 0, Lang.T("My picture", "รูปของฉัน"), _o.Back == Options.Own, () => Ask(AskPicture));
        if (_o.Back == Options.Own && OwnPicture.Shot(this) is { } mine) Small(own, mine);
        if (_o.Back == Options.Walls && there) { _ui.Chip(_ui.Strip(s), Lang.T("Choose in Mewander Walls", "เลือกรูปหรือคลิปใน Mewander Walls"), false, OpenWalls); return; }
        if (!there) _ui.Label(s, Lang.T("For many pictures, GIFs and clips there is an app of its own: Mewander Walls. What is chosen there can be behind the cats and the snow.",
            "ถ้าอยากมีหลายรูป GIF หรือคลิปไว้เปลี่ยน มีแอปแยกชื่อ Mewander Walls รูปที่เลือกในนั้นอยู่หลังแมวและหิมะได้"), 8);
        if (_o.Back != Options.Town) return;
        _ui.Label(s, Lang.T("A harbour town by the sea. It is morning, day, evening and night there when it is here, and the moon is the real one. The weather:",
            "เมืองท่าริมทะเล เช้า กลางวัน เย็น และกลางคืนตรงกับเวลาจริง พระจันทร์ก็เป็นข้างขึ้นข้างแรมจริง เลือกอากาศได้:"), 10);
        var sky = _ui.Strip(s);
        void Air(string name, TownWeather? w) => _ui.Chip(sky, name, _o.Weather == w, () => { _o.Weather = w; Save(); ShowHome(); });
        Air(Lang.T("By season", "ตามฤดู"), null);
        Air(Lang.T("Clear", "ฟ้าโปร่ง"), TownWeather.Clear); Air(Lang.T("Snow", "หิมะ"), TownWeather.Snow);
        Air(Lang.T("Rain", "ฝน"), TownWeather.Rain); Air(Lang.T("Blossoms", "ดอกไม้บาน"), TownWeather.Blossom);
        if (_o.Weather is null) _ui.Label(s, Lang.T("By season: snow while the snow is on, blossoms in March and April, showers from May to October.",
            "ตามฤดู: มีหิมะเมื่อเปิดหิมะไว้ ดอกไม้บานเดือนมีนาคมถึงเมษายน ฝนตกเป็นช่วง ๆ เดือนพฤษภาคมถึงตุลาคม"), 8);
    }

    void FarChanged() { if (!IsDestroyed) ShowHome(); }
    void OpenWalls() { if (PackageManager!.GetLaunchIntentForPackage(Family.Walls) is { } open) StartActivity(open); }

    /// <summary>What a tile shows of a picture, opened beside the page.</summary>
    async void Small(Ui.Tiled tile, Shot shot)
    {
        var (w, h) = (_ui.Dp(76), _ui.Dp(64));
        var from = new CatSights(this, _o).Find(shot, still: true);
        if (await Task.Run(() => Pictures.Cut(this, from, shot, w, h)) is not { } pic) return;
        pic.Density = (int)Resources!.DisplayMetrics!.DensityDpi;
        tile.Show(pic);
    }

    void Winter(Ui.Tiled tile)
    {
        if (Backdrop.Winter(this, _ui.Dp(76), _ui.Dp(64)) is not { } pic) return;
        pic.Density = (int)Resources!.DisplayMetrics!.DensityDpi;
        tile.Show(pic);
    }

    /// <summary>The town as it is now, painted beside the page so that this opens at once.</summary>
    async void Town(Ui.Tiled tile)
    {
        var (w, h, now, air) = (_ui.Dp(76), _ui.Dp(64), DateTime.Now, _o.WeatherNow);
        var key = (air, now.Hour, now.Minute / 10, w);
        if (_townNow is not var (at, there) || at != key)
        {
            there = await Task.Run(() => Harbour.Sample(w, h, now, air));
            there.Density = (int)Resources!.DisplayMetrics!.DensityDpi;
            _townNow = (key, there);
        }
        tile.Show(there);
    }
    static ((TownWeather, int, int, int) At, Android.Graphics.Bitmap Pic)? _townNow;

    /// <summary>For home screens that show their pages a little earlier or later than is worked out, or have them further apart or closer together.</summary>
    void Apart(LinearLayout s)
    {
        _ui.Label(s, Lang.T("Is all the snow a little ahead of its icons, or behind them, for as long as you swipe? Then change its timing.",
            "ตลอดตอนที่ปัด หิมะทุกก้อนนำหน้าหรือตามหลังไอคอนนิดหนึ่งหรือเปล่า ถ้าใช่ ให้เลื่อนจังหวะตรงนี้"), 14);
        _ui.Slider(s, Lang.T("Timing of the snow", "จังหวะหิมะตอนปัด"), -3, 3, _o.Later,
            v => v == 0 ? Lang.T("Automatic", "อัตโนมัติ") : v > 0 ? Lang.T($"{v} later", $"ช้าลง {v} ขั้น") : Lang.T($"{-v} earlier", $"เร็วขึ้น {-v} ขั้น"), v => { _o.Later = v; Save(); });
        _ui.Label(s, Lang.T("Does the snow of the next page come in beside its icons while you swipe, and fit only when the page stands still? Then change this a little.",
            "ตอนกำลังปัด หิมะของหน้าถัดไปเยื้องจากไอคอน แล้วค่อยตรงตอนหยุดหรือเปล่า ถ้าใช่ ให้เลื่อนตรงนี้ทีละนิด"), 14);
        _ui.Slider(s, Lang.T("Distance between pages", "ระยะระหว่างหน้า"), -30, 30, (int)Math.Round(Launcher.Gap(_o)),
            v => (v > 0 ? "+" : "") + v + (_o.PageGap is null && v == (int)Math.Round(Launcher.Gap(_o)) ? Lang.T(" (usual)", " (ค่าของเครื่องนี้)") : ""), v => { _o.PageGap = v; Save(); });
    }

    bool OfferPaper()
    {
        bool there = SnowWallpaper.Offer(this);
        if (!there) Toast.MakeText(this, Lang.T("This phone has no live wallpapers", "เครื่องนี้ไม่รองรับวอลเปเปอร์เคลื่อนไหว"), ToastLength.Long)!.Show();
        return there;
    }

    /// <summary>
    /// Marking the real home screen: the wallpaper, the permission to show the bar over it, and the phone's own question come first, each
    /// only when it is missing. Coming back from one of them it goes on by itself.
    /// </summary>
    /// <param name="auto">The app finds everything by itself while the user turns the pages.</param>
    void Mark(bool anew, bool auto)
    {
        _markAuto = auto;
        bool paper = SnowWallpaper.IsSet(this).Home, over = CatService.Allowed(this);
        if (anew) _markPaper = _markOver = false;
        _marking = 0;
        if (!paper)
        {
            if (_markPaper) return;                     // it was offered and not taken
            _markPaper = true;
            Toast.MakeText(this, Lang.T("First set the snowy wallpaper for the home screen", "ตั้งวอลเปเปอร์หิมะบนหน้าจอหลักก่อน แล้วจะไปต่อให้เอง"), ToastLength.Long)!.Show();
            if (OfferPaper()) _marking = Launcher.Now;
            return;
        }
        if (!over)
        {
            if (_markOver) return;
            _markOver = true;
            Toast.MakeText(this, Lang.T("Turn on Mewander here, to show its bar over the home screen", "เปิดสวิตช์ Mewander เพื่อให้แสดงแถบบนหน้าจอหลักได้"), ToastLength.Long)!.Show();
            _marking = Launcher.Now;
            AskForOverlay();
            return;
        }
        try { if (MarkService.Question(this) is { } question) { StartActivityForResult(question, AskScreen); return; } }
        catch (ActivityNotFoundException) { }
        Toast.MakeText(this, Lang.T("This phone does not let apps read the screen. Use a screenshot.", "เครื่องนี้ไม่ให้แอปอ่านหน้าจอ ใช้ภาพแคปหน้าจอแทน"), ToastLength.Long)!.Show();
    }
    // The phone may close this page and build it anew on the way, as it does when a new wallpaper brings new colours. So these belong to no page.
    /// <summary>When the user was sent to one of the phone's own pages on the way (0 = not).</summary>
    static double _marking;
    static bool _markPaper, _markOver, _markAuto = true;

    void Ask(int what)
    {
        // The system's own picker hands over only the one picture that is tapped, so the app needs no permission.
        Intent? pick = OperatingSystem.IsAndroidVersionAtLeast(33) ? new Intent(Android.Provider.MediaStore.ActionPickImages).SetType("image/*") : null;
        if (pick?.ResolveActivity(PackageManager!) is null) pick = new Intent(Intent.ActionGetContent).SetType("image/*")!.AddCategory(Intent.CategoryOpenable);
        try { StartActivityForResult(pick, what); }
        catch (ActivityNotFoundException) { Toast.MakeText(this, Lang.T("No app to choose pictures with", "ไม่มีแอปสำหรับเลือกรูป"), ToastLength.Long)!.Show(); }
    }

    protected override async void OnActivityResult(int what, Result result, Intent? data)
    {
        base.OnActivityResult(what, result, data);
        if (what == AskScreen)
        {
            if (result != Result.Ok || data is null)
            {
                Toast.MakeText(this, Lang.T("Without that the app cannot see the page. A screenshot works too, see below.", "ถ้าไม่อนุญาต แอปจะมองไม่เห็นหน้าจอ ใช้ภาพแคปหน้าจอแทนได้ ดูปุ่มข้างล่าง"), ToastLength.Long)!.Show();
                return;
            }
            MarkService.Start(this, result, data, _markAuto ? MarkService.Way.Tour : MarkService.Way.Draw);
            StartActivity(new Intent(Intent.ActionMain).AddCategory(Intent.CategoryHome)!.SetFlags(ActivityFlags.NewTask));
            return;
        }
        if (result != Result.Ok || data?.Data is not { } picture) return;
        if (what == AskScreenshot)
        {
            StartActivity(new Intent(this, typeof(IconsActivity)).SetData(picture)!.AddFlags(ActivityFlags.GrantReadUriPermission)!.PutExtra(IconsActivity.PageExtra, _askedPage));
            return;
        }
        if (what != AskPicture) return;
        var size = ScreenSize.Of(this, WindowManager!);
        bool ok = await Task.Run(() => OwnPicture.Take(this, picture, size.Width, size.Height));
        if (!ok) { Toast.MakeText(this, Lang.T("This picture cannot be opened", "เปิดรูปนี้ไม่ได้"), ToastLength.Long)!.Show(); return; }
        _o.Back = Options.Own;
        Save(); ShowHome();
    }

    static string Said(BatteryPose pose) => pose switch
    {
        BatteryPose.Happy => Lang.T("80% and more: it smiles", "80% ขึ้นไป: ยิ้ม"),
        BatteryPose.Awake => Lang.T("50 to 79%: wide awake", "50 ถึง 79%: ตาโต"),
        BatteryPose.Drowsy => Lang.T("20 to 49%: drowsy", "20 ถึง 49%: ง่วง ตาปรือ"),
        BatteryPose.Yawning => Lang.T("11 to 19%: it yawns, time to charge", "11 ถึง 19%: หาว เตือนให้ชาร์จ"),
        BatteryPose.Asleep => Lang.T("10% and less: asleep on the battery", "10% ลงไป: หลับบนแบต"),
        BatteryPose.Kneading => Lang.T("Charging: it kneads the battery", "กำลังชาร์จ: นวดแบต"),
        _ => Lang.T("On the home screen: it hangs down", "บนหน้าโฮม: ห้อยตัวลงมา"),
    };

    void ShowBattery()
    {
        static void Seen(View? v, bool on) { if (v is not null) v.Visibility = on ? ViewStates.Visible : ViewStates.Gone; }
        Seen(_batteryHome, !Home.IsOut);
        Seen(_batteryOut, Home.IsOut);
        // Most phones tell only the wallpaper when the home screen is in front.
        Seen(_batteryPaper, _o.BatteryHangs && !SnowWallpaper.IsSet(this).Home && Launcher.InFront(GetSystemService(ActivityService) as ActivityManager, PackageName!) is null);
    }

    /// <summary>The cat behind the phone's battery sign: its switch, what it does, and where it sits. It can be seen at the top of this very page.</summary>
    void Battery()
    {
        var s = _ui.Section(_page, Lang.T("Cat at the battery", "แมวเฝ้าแบต"));
        var more = _ui.Column();
        void Show()
        {
            more.RemoveAllViews();
            _batteryHome = _batteryOut = _batteryPaper = null;
            if (!_o.Battery) return;
            LinearLayout Part() { var p = _ui.Column(); more.AddView(p, _ui.Wide()); return p; }
            var home = Part();
            _ui.Label(home, Lang.T("The cats are in the app now, and so is this one. Let them out and it comes up.", "ตอนนี้แมวอยู่ในแอป แมวเฝ้าแบตจึงยังไม่ขึ้น ปล่อยแมวออกมาก่อนแล้วมันจะโผล่มาเอง"), 4);
            home.AddView(_ui.Button(Lang.T("Let the cats out", "ปล่อยแมวออกมาเดินเล่น"), false, LetOut), _ui.Wide(8));
            var @out = Part();
            var said = _ui.Text("", 15, _ui.Teal, bold: true);
            said.Visibility = ViewStates.Gone;
            @out.AddView(_ui.Button(Lang.T("Show me all it does", "ดูครบทุกท่า"), false, () => Launcher.Cats?.ShowBattery(pose =>
            {
                said.Visibility = pose is null ? ViewStates.Gone : ViewStates.Visible;
                if (pose is { } p) said.Text = Said(p);
            })), _ui.Wide(8));
            @out.AddView(said, _ui.Wide(6));
            _ui.Toggle(more, Lang.T("Hang down on the home screen", "ห้อยตัวลงมาบนหน้าโฮม"), Lang.T("From 20% up it lets itself down under the battery, and climbs up now and then to show its face. Tap it and it kicks its feet. When an app opens it is back in the bar.",
                "ตอนแบต 20% ขึ้นไป แมวห้อยตัวลงมาใต้แบต แล้วปีนขึ้นไปโชว์หน้าเป็นพัก ๆ แตะแล้วมันถีบขา พอเปิดแอปก็กลับขึ้นไปอยู่ในแถบบน"), _o.BatteryHangs, v => { _o.BatteryHangs = v; Save(); ShowBattery(); });
            var paper = Part();
            _ui.Label(paper, Lang.T("Your phone tells only the wallpaper when the home screen is in front. So for this the home screen needs the wallpaper of this app.",
                "มือถือบอกเฉพาะวอลเปเปอร์ว่าหน้าโฮมเปิดอยู่ ถ้าอยากให้แมวห้อยตัว ต้องใช้วอลเปเปอร์ของแอปนี้บนหน้าโฮมด้วย"), 4);
            paper.AddView(_ui.Button(Lang.T("Set as wallpaper", "ตั้งเป็นวอลเปเปอร์"), false, () => OfferPaper()), _ui.Wide(8));
            (_batteryHome, _batteryOut, _batteryPaper) = (home, @out, paper);
            ShowBattery();
            _ui.Label(more, Lang.T("Look at the top right of the screen while you move it: the hole in the cat belongs exactly under the battery.", "ขยับแล้วดูผลได้เลยที่มุมขวาบนของจอ ให้ช่องว่างในตัวแมวตรงกับแบตพอดี"), 8);
            // One step is one pixel of this screen.
            float density = Resources!.DisplayMetrics!.Density;
            int side = (int)(BatterySeat.MostSide * density), up = (int)(BatterySeat.MostUp * density);
            static string At(int v, string less, string more) => v == 0 ? "0" : v < 0 ? $"{less} {-v}" : $"{more} {v}";
            var x = _ui.Fine(more, Lang.T("Left and right", "ซ้ายขวา"), ("←", Lang.T("A little to the left", "ไปทางซ้ายทีละนิด")), ("→", Lang.T("A little to the right", "ไปทางขวาทีละนิด")), -side, side,
                (int)Math.Round(_o.BatteryRight * density), v => At(v, Lang.T("left", "ซ้าย"), Lang.T("right", "ขวา")), v => _o.BatteryRight = v / (double)density, Save);
            var y = _ui.Fine(more, Lang.T("Up and down", "ขึ้นลง"), ("↑", Lang.T("A little up", "ขึ้นทีละนิด")), ("↓", Lang.T("A little down", "ลงทีละนิด")), -up, up,
                (int)Math.Round(_o.BatteryDown * density), v => At(v, Lang.T("up", "ขึ้น"), Lang.T("down", "ลง")), v => _o.BatteryDown = v / (double)density, Save);
            var size = _ui.Fine(more, Lang.T("Size", "ขนาด"), ("−", Lang.T("A little smaller", "เล็กลงทีละนิด")), ("+", Lang.T("A little bigger", "ใหญ่ขึ้นทีละนิด")), (int)Math.Round(BatterySeat.Smallest * 100), (int)Math.Round(BatterySeat.Biggest * 100),
                (int)Math.Round(_o.BatterySize * 100), v => v + "%", v => _o.BatterySize = v / 100.0, Save);
            more.AddView(_ui.Button(Lang.T("Back to the usual place", "กลับไปตำแหน่งเริ่มต้น"), false, () => { x(0); y(0); size(100); Save(); }), _ui.Wide(12));
        }
        _ui.Toggle(s, Lang.T("Behind the battery sign", "นั่งหลังไอคอนแบต"), Lang.T("Saimai sits in the bar at the top of the phone, and its face tells how full the battery is. It hides in full-screen apps, on the lock screen, with the phone on its side, and when the cats are put away.",
            "สายไหมนั่งอยู่บนแถบบนของมือถือ หน้าตาบอกว่าแบตเหลือเท่าไร ซ่อนเองตอนแอปเต็มจอ ตอนล็อกจอ ตอนหมุนจอแนวนอน และตอนเก็บแมว"), _o.Battery, v => { _o.Battery = v; Save(); Show(); });
        s.AddView(more, _ui.Wide());
        Show();
    }

    void Settings()
    {
        var s = _ui.Section(_page, Lang.T("Toys", "ของเล่น"));
        _ui.Toggle(s, Lang.T("Ball", "ลูกบอล"), Lang.T("Throw it for them", "โยนให้แมวเล่นได้"), _o.Ball, v => { _o.Ball = v; Save(); });
        Where(s, () => _o.BallAlways, v => _o.BallAlways = v);
        var balls = _ui.Strip(s);
        void Balls()
        {
            balls.RemoveAllViews();
            for (int i = 0; i < Sprites.BallLooks; i++) { int k = i; _ui.Chip(balls, Sprites.BallNames[i], _o.BallLook == i, () => { _o.BallLook = k; Save(); Balls(); }); }
        }
        Balls();
        _ui.Toggle(s, Lang.T("Toy buttons", "ปุ่มของเล่น"), Lang.T("Tap a cat: food, yarn, mouse, feather, laser and chase come up", "แตะแมวแล้วขึ้นมาให้เลือก: อาหาร ไหมพรม หนู ไม้ตกแมว เลเซอร์ ไล่กัน"), _o.ToyButtons, v => { _o.ToyButtons = v; Save(); });

        s = _ui.Section(_page, Lang.T("On the screen", "บนหน้าจอ"));
        _ui.Toggle(s, Lang.T("Climb the screen", "ปีนหน้าจอ"), Lang.T("Up its edges, onto the icons, and over the app you are using", "ปีนขอบจอ ปีนขึ้นไอคอน และปีนบนแอปที่เปิดเล่นอยู่"), _o.ClimbScreen, v => { _o.ClimbScreen = v; Save(); });
        _ui.Toggle(s, Lang.T("Cats play together", "แมวเล่นด้วยกัน"), Lang.T("With two or more: they chase each other, visit, wash and nap side by side", "เมื่อมีสองตัวขึ้นไป: วิ่งไล่กัน แวะหากัน เลียขนให้กัน และนอนข้างกัน"), _o.Friends, v => { _o.Friends = v; Save(); });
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
                     Lang.T("Tap a cat: it answers, and its food and toys come up. Hold to stroke it. Drag to pick it up; let go and it lands on its feet.", "แตะแมว มันจะร้องตอบ แล้วมีอาหารกับของเล่นขึ้นมาให้เลือก แตะค้างคือลูบ ลากคืออุ้ม ปล่อยแล้วมันลงยืนเอง"),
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
