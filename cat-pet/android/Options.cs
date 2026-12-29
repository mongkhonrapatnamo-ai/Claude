using System.Globalization;
using System.Text.Json.Nodes;
using Android.Content;
using CatPet.Engine;

namespace Mewander;

/// <summary>One of the user's cats: its look, and whether it wears its model's own colours.</summary>
sealed class Pet
{
    public required CatProfile Look { get; set; }
    public bool Own { get; set; } = true;

    /// <summary>The look to show, once the model is there.</summary>
    public CatProfile Now(CatWorld w)
    {
        var p = Look.Clone();
        if (Own) w.Models.Get(p.Model)?.ApplyOwnColors(p);
        return p.Sanitized();
    }
}

/// <summary>One kind of decoration, and where the user has put it.</summary>
sealed class Piece(string key, DecorKind kind, double usual, string en, string th, bool xmas = false)
{
    public string Key => key;
    public DecorKind Kind => kind;
    public string Name => Lang.T(en, th);
    bool? _on;
    /// <summary>The home pages it stands on (0 = the first), each with its place there as a share of the width. Never empty.</summary>
    readonly SortedDictionary<int, double> _at = new() { [0] = usual };
    /// <summary>To be seen always: in the same place of the screen on every page, and over other apps too.</summary>
    public bool Always;

    /// <summary>Whether it is out at all. What belongs to Christmas comes and goes with the theme until the user says otherwise.</summary>
    public bool On(Options o) => _on ?? (xmas && o.Christmas);
    void Set(Options o, bool on) => _on = on == (xmas && o.Christmas) ? null : on;

    public bool IsOn(Options o, int page) => On(o) && (Always || _at.ContainsKey(page));
    public double At(int page) => _at.TryGetValue(page, out double x) ? x : _at.First().Value;
    public IEnumerable<int> Pages => _at.Keys;

    public void Move(int page, double at) => _at[Always ? _at.First().Key : page] = at;

    /// <summary>Puts it on a page, where there is most room, or takes it away from there.</summary>
    public void Put(Options o, int page, bool there)
    {
        if (there)
        {
            if (!On(o)) _at.Clear();
            _at[page] = o.Room(this, page, usual);
            Set(o, true);
            return;
        }
        if (Always || _at.Count == 1) { Set(o, false); Always = false; }
        else _at.Remove(page);
    }

    /// <summary>A page is no longer there: what stood only there moves to the one before.</summary>
    public void Drop(Options o, int page) { if (_at.Remove(page) && _at.Count == 0) _at[page - 1] = o.Room(this, page - 1, usual); }

    public JsonObject Write() => new()
    {
        ["on"] = _on is { } on ? JsonValue.Create(on) : null, ["always"] = Always,
        ["at"] = new JsonArray([.. _at.Select(p => new JsonArray(p.Key, Math.Round(p.Value, 3)))]),
    };

    public void Read(JsonObject j)
    {
        _on = j["on"] is JsonValue v && v.TryGetValue(out bool on) ? on : null;
        Always = j["always"] is JsonValue a && a.TryGetValue(out bool always) && always;
        var at = (j["at"] as JsonArray ?? []).OfType<JsonArray>().Where(p => p.Count == 2)
            .Select(p => (Page: p[0] is JsonValue n && n.TryGetValue(out int page) ? page : -1, X: p[1] is JsonValue m && m.TryGetValue(out double x) ? x : double.NaN))
            .Where(p => p.Page is >= 0 and < Options.MaxPages && p.X is >= 0 and <= 1).ToList();
        if (at.Count == 0) return;
        _at.Clear();
        foreach (var (page, x) in at) _at[page] = x;
    }

    /// <summary>From before there were pages: on or off, in its usual place.</summary>
    public void Was(bool on) { if (on) _on = true; }
}

/// <summary>Everything the user can set. Kept on the phone only (shared preferences); nothing is sent anywhere.</summary>
sealed class Options
{
    public const int MaxCats = 3;

    /// <summary>The user's cats. Never empty.</summary>
    public List<Pet> Cats { get; } = [];
    public string Language = Lang.En;
    /// <summary>Size of the cats and everything of theirs (1 = as on the computer).</summary>
    public double Size = .8;
    /// <summary>How far above the bottom of the screen they walk (dp), e.g. to keep clear of an app's own buttons.</summary>
    public int Lift;
    public bool Ball = true;
    public int BallLook;
    /// <summary>The decorations there are. Each stands on the pages of the home screen where the user wants it.</summary>
    public readonly Piece[] Pieces =
    [
        new("xmas-tree", DecorKind.XmasTree, .8, "Christmas tree", "ต้นคริสต์มาส", xmas: true),
        new("xmas-gift", DecorKind.Gift, .48, "Present", "กล่องของขวัญ", xmas: true),
        new("snowman", DecorKind.Snowman, .3, "Snowman", "ตุ๊กตาหิมะ"),
        new("tree", DecorKind.CatTree, .2, "Cat tree", "คอนโดแมว"),
        new("bed", DecorKind.Bed, .5, "Cat bed", "ที่นอนแมว"),
        new("box", DecorKind.Box, .7, "Box", "กล่องลัง"),
        new("scratcher", DecorKind.Scratcher, .4, "Scratching post", "ที่ลับเล็บ"),
        new("grass", DecorKind.CatGrass, .3, "Cat grass", "หญ้าแมว"),
    ];
    /// <summary>What is to be seen over other apps as well, and not only on the home screen and the lock screen.</summary>
    public bool BallAlways, SnowAlways, FlakesAlways, LightsAlways;
    /// <summary>Cats climb up the edges of the screen, the icons and the picture itself.</summary>
    public bool ClimbScreen = true;
    /// <summary>Two cats or more play with each other: they chase each other in turns, visit, wash each other and nap side by side.</summary>
    public bool Friends = true;
    /// <summary>The pixel cat has been added to the user's cats once.</summary>
    bool _pixel;
    bool? _christmas;
    /// <summary>The Christmas theme. Until the user says yes or no, it comes by itself on 10 December and goes after 6 January.</summary>
    public bool Christmas { get => _christmas ?? InSeason; set => _christmas = value; }
    public static bool InSeason => CatWorld.SeasonAt(DateTime.Now) == Season.Christmas;
    /// <summary>Parts of the theme: flakes over the whole screen, and fairy lights along its top.</summary>
    public bool FallingSnow = true, Lights = true;
    bool? _snow;
    /// <summary>
    /// The one switch for all of it: snow on the ground, on icons and falling, and the ice. It comes and goes with the theme unless the user
    /// has set it by itself.
    /// </summary>
    public bool Snow { get => _snow ?? Christmas; set => _snow = value; }
    /// <summary>Smooth snow, as in a photo, or blocks like the pixel cats; and whether a finger can push it, roll it and build with it.</summary>
    public bool SoftSnow = true, PlaySnow = true;
    /// <summary>A tap on a cat brings up the row with its food and toys.</summary>
    public bool ToyButtons = true;
    /// <summary>Snow and cats on the icons of the home screen, and ice at the edges of the screen (both with <see cref="SnowWallpaper"/>).</summary>
    public bool OnIcons = true, Ice = true;
    /// <summary>The ice goes with the snow.</summary>
    public bool Icy => Snow && Ice;
    /// <summary>How much further apart the pages of the home screen are than the screen is wide (dp). Null = as is usual for this phone.</summary>
    public double? PageGap;
    /// <summary>The snow goes with the pages by so many pictures later than is worked out for this phone (less than 0 = earlier).</summary>
    public int Later;
    /// <summary>
    /// What is behind the icons: the winter night, the harbour town in the light of the hour, a picture of the user's, or whatever is chosen
    /// in the app for wallpapers.
    /// </summary>
    public string Back = Winter;
    public const string Winter = "winter", Town = "town", Own = "own", Walls = "walls";
    /// <summary>The weather over the town. Null = as the season and the snow have it.</summary>
    public TownWeather? Weather;
    public TownWeather WeatherNow => Weather ?? CatPet.Engine.Town.WeatherAt(DateTime.Now, Snow);
    /// <summary>
    /// What stands on each page of the home screen (never empty), in dp on a screen <see cref="PagesFor"/> wide; and its lowest row, which
    /// is the same on every page.
    /// </summary>
    public readonly List<List<HomeMark>> Pages = [[]];
    public List<HomeMark> Dock = [];
    public double PagesFor = 360;
    /// <summary>Pages marked with a version that knew only boxes. The true forms are better, so such a page starts anew when it is opened.</summary>
    readonly HashSet<int> _boxes = [];
    public bool IsRough(int page) => _boxes.Contains(page) || page >= Pages.Count || Pages[page].Count == 0;
    public const int MaxPages = 9;
    /// <summary>What was marked before the app found everything by itself. So nothing that was drawn by hand is lost.</summary>
    (List<List<HomeMark>> Pages, List<HomeMark> Dock, double For)? _earlier;
    public bool HasEarlier => _earlier is not null;

    public void Remember()
    {
        if (Dock.Count > 0 || Pages.Any(p => p.Count > 0)) _earlier = ([.. Pages.Select(p => p.ToList())], [.. Dock], PagesFor);
    }

    /// <summary>Back to what was marked then; what there is now can be had back the same way.</summary>
    public void TakeEarlier()
    {
        if (_earlier is not var (pages, dock, wide)) return;
        Remember();
        while (Pages.Count > pages.Count) DropPage();
        while (Pages.Count < pages.Count) Pages.Add([]);
        for (int p = 0; p < pages.Count; p++) Pages[p] = pages[p];
        (Dock, PagesFor) = (dock, wide);
        _boxes.Clear();
    }

    /// <summary>Out of sight while an app fills the whole screen (games, films).</summary>
    public bool HideInFullScreen = true;
    /// <summary>Up on the keyboard while it is open, instead of behind it.</summary>
    public bool OnKeyboard;
    public bool Smooth;
    public bool Sounds = true, Purr = true;
    /// <summary>A still cat behind the phone's battery sign; how far it was moved from the usual place (dp), and its size (1 = as usual).</summary>
    public bool Battery;
    public double BatteryRight, BatteryDown, BatterySize = 1;
    /// <summary>It lets itself down under the sign while the home screen is in front.</summary>
    public bool BatteryHangs = true;

    static ISharedPreferences Store(Context c) => c.GetSharedPreferences("mewander", FileCreationMode.Private)!;

    public static Options Load(Context c)
    {
        var o = new Options();
        try { if (Store(c).GetString("options", null) is { } s && JsonNode.Parse(s) is JsonObject j) o.Read(j); }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        Lang.Code = o.Language;
        if (o.Cats.Count == 0) o.Cats.Add(Models.NewCat(Models.All[0]));
        if (!o._pixel && o.Cats.Count < MaxCats && o.Cats.All(p => p.Look.Model != Models.Pixel.Id)) o.Cats.Add(Models.NewCat(Models.Pixel));
        o._pixel = true;
        return o;
    }

    /// <summary>What was saved as being behind the icons, for any thread.</summary>
    public static string SavedBack(Context c)
    {
        try { return JsonNode.Parse(Store(c).GetString("options", null) ?? "{}")?["back"] is JsonValue v && v.TryGetValue(out string? back) ? back : Winter; }
        catch (System.Text.Json.JsonException) { return Winter; }
    }

    public void Save(Context c) => Store(c).Edit()!.PutString("options", Write().ToJsonString())!.Apply();

    void Read(JsonObject j)
    {
        bool B(string k, bool d) => j[k] is JsonValue v && v.TryGetValue(out bool b) ? b : d;
        double D(string k, double d, double lo, double hi) => j[k] is JsonValue v && v.TryGetValue(out double x) && double.IsFinite(x) ? Math.Clamp(x, lo, hi) : d;
        Language = j["language"] is JsonValue l && l.TryGetValue(out string? s) && s == Lang.Th ? Lang.Th : Lang.En;
        Size = D("size", Size, .5, 1.5); Lift = (int)D("lift", 0, 0, 240);
        Ball = B("ball", Ball); BallLook = (int)D("ballLook", 0, 0, Sprites.BallLooks - 1);
        BallAlways = B("ballAlways", false); SnowAlways = B("snowAlways", false); FlakesAlways = B("flakesAlways", false); LightsAlways = B("lightsAlways", false);
        ClimbScreen = B("climbScreen", true); Friends = B("friends", true); _pixel = B("pixel", false);
        if (j["pieces"] is JsonObject pieces) { foreach (var p in Pieces) if (pieces[p.Key] is JsonObject one) p.Read(one); }
        else { Pieces.First(p => p.Key == "tree").Was(B("catTree", false)); Pieces.First(p => p.Key == "grass").Was(B("grass", false)); }
        FallingSnow = B("fallingSnow", FallingSnow); Lights = B("lights", Lights);
        // Version 0.1 wrote "christmas": false without having asked, so only a yes from there counts.
        _christmas = j["theme"] is JsonValue t && t.TryGetValue(out bool theme) ? theme : B("christmas", false) ? true : null;
        HideInFullScreen = B("hideInFullScreen", HideInFullScreen); OnKeyboard = B("onKeyboard", OnKeyboard);
        Smooth = B("smooth", Smooth); Sounds = B("sounds", Sounds); Purr = B("purr", Purr);
        Battery = B("battery", false); BatteryHangs = B("batteryHangs", true); BatterySize = D("batterySize", 1, BatterySeat.Smallest, BatterySeat.Biggest);
        BatteryRight = D("batteryRight", 0, -BatterySeat.MostSide, BatterySeat.MostSide); BatteryDown = D("batteryDown", 0, -BatterySeat.MostUp, BatterySeat.MostUp);
        _snow = j["snow"] is JsonValue sn && sn.TryGetValue(out bool snow) ? snow : null;
        ToyButtons = B("toyButtons", ToyButtons); SoftSnow = B("softSnow", SoftSnow); PlaySnow = B("playSnow", PlaySnow); OnIcons = B("onIcons", OnIcons); Ice = B("ice", Ice); 
        // Before 0.9 there were only the winter night and one picture.
        Back = j["back"] is JsonValue back && back.TryGetValue(out string? behind) && behind is Winter or Town or Own or Walls ? behind! : B("ownPicture", false) ? Own : Winter;
        Weather = j["weather"] is JsonValue air && air.TryGetValue(out string? sky) && Enum.TryParse(sky, out TownWeather w) && Enum.IsDefined(w) ? w : null;
        PagesFor = D("pagesFor", PagesFor, 200, 2000);
        PageGap = D("pageGap", double.NaN, -40, 40) is var gap && double.IsNaN(gap) ? null : gap;
        Later = (int)D("later", 0, -3, 3);
        if (j["pages"] is JsonArray pages && pages.Count > 0)
        {
            Pages.Clear();
            foreach (var page in pages.Take(MaxPages))
            {
                if ((page as JsonArray ?? []).Any(r => r is JsonArray { Count: 4 })) _boxes.Add(Pages.Count);
                Pages.Add(Marks(page));
            }
        }
        Dock = Marks(j["dock"]);
        if (j["earlier"] is JsonObject before && before["pages"] is JsonArray { Count: > 0 } old)
            _earlier = ([.. old.Take(MaxPages).Select(Marks)], Marks(before["dock"]), before["for"] is JsonValue f && f.TryGetValue(out double wide) && wide is >= 200 and <= 2000 ? wide : PagesFor);
        // Outlines that were found with a version before 0.6 may be jagged. They are made even once, so that nothing needs to be looked for again.
        if (!B("even", false))
        {
            static HomeMark Even(HomeMark m) => m.IsLine ? m : m.Smoothed();
            for (int p = 0; p < Pages.Count; p++) if (!_boxes.Contains(p)) Pages[p] = [.. Pages[p].Select(Even)];
            Dock = [.. Dock.Select(Even)];
        }
        if (j["cats"] is JsonArray a)
            foreach (var n in a.Take(MaxCats))
                if (n?["look"] is JsonObject look)
                    Cats.Add(new Pet { Look = CatProfile.FromJson(look.ToJsonString()), Own = n["own"] is JsonValue v && v.TryGetValue(out bool own) && own });
    }

    static List<HomeMark> Marks(JsonNode? from)
    {
        var list = new List<HomeMark>();
        foreach (var r in (from as JsonArray ?? []).Take(80))
            if (r is JsonArray { Count: <= 4000 } a && a.All(v => v is JsonValue n && n.TryGetValue(out double _)) && HomeMark.Read([.. a.Select(v => v!.GetValue<double>())]) is { } m) list.Add(m);
        return list;
    }

    static JsonArray Marks(IEnumerable<HomeMark> marks) => new([.. marks.Select(m => new JsonArray([.. m.Write().Select(v => (JsonNode?)v)]))]);

    JsonObject Write() => new()
    {
        ["language"] = Language, ["size"] = Size, ["lift"] = Lift, ["ball"] = Ball, ["ballLook"] = BallLook,
        ["ballAlways"] = BallAlways, ["snowAlways"] = SnowAlways, ["flakesAlways"] = FlakesAlways, ["lightsAlways"] = LightsAlways, ["climbScreen"] = ClimbScreen, ["friends"] = Friends, ["pixel"] = _pixel,
        ["pieces"] = new JsonObject(Pieces.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Write()))),
        ["theme"] = _christmas is { } theme ? JsonValue.Create(theme) : null, ["fallingSnow"] = FallingSnow, ["lights"] = Lights,
        ["hideInFullScreen"] = HideInFullScreen, ["onKeyboard"] = OnKeyboard,
        ["smooth"] = Smooth, ["sounds"] = Sounds, ["purr"] = Purr,
        ["battery"] = Battery, ["batteryHangs"] = BatteryHangs, ["batteryRight"] = Math.Round(BatteryRight, 3), ["batteryDown"] = Math.Round(BatteryDown, 3), ["batterySize"] = Math.Round(BatterySize, 3),
        ["snow"] = _snow is { } snow ? JsonValue.Create(snow) : null, ["toyButtons"] = ToyButtons, ["softSnow"] = SoftSnow, ["playSnow"] = PlaySnow, ["onIcons"] = OnIcons, ["ice"] = Ice,
        ["back"] = Back, ["weather"] = Weather?.ToString(),
        ["pagesFor"] = Math.Round(PagesFor, 1), ["pageGap"] = PageGap is { } gap ? JsonValue.Create(gap) : null, ["later"] = Later,
        // A page that still has its old boxes keeps them as they were.
        ["pages"] = new JsonArray([.. Pages.Select((p, i) => _boxes.Contains(i) ? new JsonArray([.. p.Select(m => new JsonArray(Math.Round(m.X0, 1), Math.Round(m.Y0, 1), Math.Round(m.X1, 1), Math.Round(m.Y1, 1)))]) : Marks(p))]),
        ["dock"] = Marks(Dock), ["even"] = true,
        ["earlier"] = _earlier is var (pages, dock, wide) ? new JsonObject { ["pages"] = new JsonArray([.. pages.Select(Marks)]), ["dock"] = Marks(dock), ["for"] = Math.Round(wide, 1) } : null,
        ["cats"] = new JsonArray([.. Cats.Select(p => new JsonObject { ["own"] = p.Own, ["look"] = JsonNode.Parse(p.Look.ToJson()) })]),
    };

    /// <summary>What stands on a page of a screen this wide (dp), the lowest row included.</summary>
    public IEnumerable<HomeMark> Spots(int page, double width)
    {
        double k = Math.Abs(width / PagesFor - 1) < .002 ? 1 : width / PagesFor;
        return (page < 0 || page >= Pages.Count ? Dock : Pages[page].Concat(Dock)).Select(m => m.Scaled(k));
    }

    /// <summary>Takes over what the user has marked on a page, on a screen of this size (dp). There are as many pages then as are needed for it.</summary>
    public void Mark(int page, IEnumerable<HomeMark> marks, double wide, double high)
    {
        // Marks from another display size are brought to this one first.
        if (Math.Abs(PagesFor / wide - 1) > .002)
        {
            double k = wide / PagesFor;
            for (int p = 0; p < Pages.Count; p++) Pages[p] = [.. Pages[p].Select(m => m.Scaled(k))];
            Dock = [.. Dock.Select(m => m.Scaled(k))];
            PagesFor = wide;
        }
        while (Pages.Count <= page) Pages.Add([]);
        var all = marks.ToList();
        for (int p = 0; p < Pages.Count; p++) Pages[p].RemoveAll(m => Launcher.IsDock(m, high));
        Dock = [.. all.Where(m => Launcher.IsDock(m, high))];
        Pages[page] = [.. all.Where(m => !Launcher.IsDock(m, high))];
        _boxes.Remove(page);
        OnIcons = true;
    }

    public void DropPage()
    {
        if (Pages.Count < 2) return;
        foreach (var p in Pieces) p.Drop(this, Pages.Count - 1);
        Pages.RemoveAt(Pages.Count - 1);
        _boxes.Remove(Pages.Count);
    }

    /// <summary>The place on a page with most room for a piece; its usual one if that is free.</summary>
    public double Room(Piece piece, int page, double usual)
    {
        double Half(Piece p) => Sprites.DecorWidth(p.Kind) * Size / PagesFor / 2;
        var others = Pieces.Where(p => p != piece && p.IsOn(this, page)).Select(p => (X: p.At(page), Half: Half(p))).ToList();
        double Gap(double x) => others.Select(p => Math.Abs(p.X - x) - p.Half).DefaultIfEmpty(1).Min() - Half(piece);
        if (Gap(usual) > .01) return usual;
        double edge = Math.Min(.45, Half(piece));
        return Enumerable.Range(0, 41).Select(i => edge + (1 - 2 * edge) * i / 40).MaxBy(Gap);
    }

    /// <summary>
    /// Puts out the decorations in a world of so many pages, each this wide, seen from <paramref name="view"/>. With <paramref name="only"/>
    /// it is one room, with the things of that page.
    /// </summary>
    public void Furnish(CatWorld w, int pages, double wide, double view, int only = -1)
    {
        var want = new Dictionary<string, (DecorKind Kind, double X)>();
        foreach (var p in Pieces.Where(p => p.On(this)))
            if (p.Always) want[p.Key] = (p.Kind, view + p.At(0) * wide);
            else if (only >= 0) { if (p.IsOn(this, only)) want[p.Key] = (p.Kind, p.At(only) * wide); }
            else foreach (int page in p.Pages) if (Math.Min(page, pages - 1) is var q) want[q == 0 ? p.Key : $"{p.Key}-{q + 1}"] = (p.Kind, (q + p.At(page)) * wide);
        foreach (var d in w.Furniture.Where(d => !d.IsRolled && !want.ContainsKey(d.Id)).ToArray()) w.RemoveDecor(d);
        foreach (var (id, (kind, x)) in want)
            if (w.Furniture.FirstOrDefault(d => d.Id == id) is not { } d) w.AddDecor(kind, x, id);
            else if (Math.Abs(d.X - x) > .5) w.MoveDecor(d, x);
    }

    /// <summary>
    /// Makes a world match these options (its cats included), changing only what is different. Their models must be there. The decorations
    /// come with <see cref="Furnish"/>.
    /// </summary>
    public void Apply(CatWorld w, bool dropIn = true)
    {
        bool first = w.Cats.Count == 0;
        w.FollowCursor = false;
        w.KeepInView = true;
        // A cat of any model is as big as the others: on a phone the taller ones would fill half the screen.
        w.SameSize = true;
        w.Scale = Math.Clamp(Size, .5, 2);
        w.KeepBall = Ball; w.BallLook = BallLook;
        w.DecorLimit = 60; w.SeasonFurniture = false;
        w.Season = Christmas ? Season.Christmas : Season.None;
        w.Snow.On = Snow;
        w.Snow.Style = SoftSnow ? SnowStyle.Soft : SnowStyle.Pixel;
        w.Snow.Caps = SnowCaps.Front; w.Snow.Settled = true;
        w.SnowPlay = PlaySnow;
        w.Sociable = Friends;
        // The cats come out into the snow; switched on while they walk, one sees it fall and grow.
        if (first) w.Snow.Lay();
        while (w.Cats.Count > Cats.Count) w.RemoveCat(w.Cats[^1]);
        for (int i = 0; i < w.Cats.Count; i++)
            if (Cats[i].Now(w) is var p && w.Cats[i].Profile.ToJson() != p.ToJson()) w.Cats[i].Profile = p;
        while (w.Cats.Count < Cats.Count) w.AddCat(Cats[w.Cats.Count].Now(w), dropIn: dropIn);
    }
}

/// <summary>What the page and the service share.</summary>
static class Home
{
    static Options? _options;

    public static Options Options(Context c) => _options ??= Mewander.Options.Load(c.ApplicationContext ?? c);

    /// <summary>The cats are out on the screen.</summary>
    public static bool IsOut { get; private set; }

    /// <summary>The options changed, or the cats went out or came back. Raised on the main thread.</summary>
    public static event Action? Changed;

    public static void Save(Context c)
    {
        Options(c).Save(c);
        Changed?.Invoke();
    }

    public static void SetOut(bool on)
    {
        if (IsOut == on) return;
        IsOut = on;
        Changed?.Invoke();
    }
}
