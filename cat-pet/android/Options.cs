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
    public bool Grass, Tree;
    bool? _christmas;
    /// <summary>The Christmas theme. Until the user says yes or no, it comes by itself on 10 December and goes after 6 January.</summary>
    public bool Christmas { get => _christmas ?? InSeason; set => _christmas = value; }
    public static bool InSeason => CatWorld.SeasonAt(DateTime.Now) == Season.Christmas;
    /// <summary>Parts of the theme: flakes over the whole screen, and fairy lights along its top.</summary>
    public bool FallingSnow = true, Lights = true;
    bool? _snow;
    /// <summary>Snow on the ground, on icons and falling. It comes and goes with the theme unless the user has set it by itself.</summary>
    public bool Snow { get => _snow ?? Christmas; set => _snow = value; }
    /// <summary>Smooth snow, as in a photo, or blocks like the pixel cats; and whether a finger can push it, roll it and build with it.</summary>
    public bool SoftSnow = true, PlaySnow = true;
    /// <summary>A tap on a cat brings up the row with its food and toys.</summary>
    public bool ToyButtons = true;
    /// <summary>Snow and cats on the icons of the home screen, and ice at the edges of the screen (both with <see cref="SnowWallpaper"/>).</summary>
    public bool OnIcons = true, Ice = true;
    /// <summary>The wallpaper shows a picture of the user's (<see cref="Backdrop.File"/>) instead of the winter night.</summary>
    public bool OwnPicture;
    /// <summary>
    /// Where the icons and bars are, for each page of the home screen (never empty), in dp on a screen <see cref="PagesFor"/> wide.
    /// </summary>
    public readonly List<List<RectD>> Pages = [[]];
    public double PagesFor = 360;
    public const int MaxPages = 9;
    /// <summary>Out of sight while an app fills the whole screen (games, films).</summary>
    public bool HideInFullScreen = true;
    /// <summary>Up on the keyboard while it is open, instead of behind it.</summary>
    public bool OnKeyboard;
    public bool Smooth;
    public bool Sounds = true, Purr = true;

    static ISharedPreferences Store(Context c) => c.GetSharedPreferences("mewander", FileCreationMode.Private)!;

    public static Options Load(Context c)
    {
        var o = new Options();
        try { if (Store(c).GetString("options", null) is { } s && JsonNode.Parse(s) is JsonObject j) o.Read(j); }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        if (o.Cats.Count == 0) o.Cats.Add(Models.NewCat(Models.All[0]));
        Lang.Code = o.Language;
        return o;
    }

    public void Save(Context c) => Store(c).Edit()!.PutString("options", Write().ToJsonString())!.Apply();

    void Read(JsonObject j)
    {
        bool B(string k, bool d) => j[k] is JsonValue v && v.TryGetValue(out bool b) ? b : d;
        double D(string k, double d, double lo, double hi) => j[k] is JsonValue v && v.TryGetValue(out double x) && double.IsFinite(x) ? Math.Clamp(x, lo, hi) : d;
        Language = j["language"] is JsonValue l && l.TryGetValue(out string? s) && s == Lang.Th ? Lang.Th : Lang.En;
        Size = D("size", Size, .5, 1.5); Lift = (int)D("lift", 0, 0, 240);
        Ball = B("ball", Ball); BallLook = (int)D("ballLook", 0, 0, Sprites.BallLooks - 1);
        Grass = B("grass", Grass); Tree = B("catTree", Tree); FallingSnow = B("fallingSnow", FallingSnow); Lights = B("lights", Lights);
        // Version 0.1 wrote "christmas": false without having asked, so only a yes from there counts.
        _christmas = j["theme"] is JsonValue t && t.TryGetValue(out bool theme) ? theme : B("christmas", false) ? true : null;
        HideInFullScreen = B("hideInFullScreen", HideInFullScreen); OnKeyboard = B("onKeyboard", OnKeyboard);
        Smooth = B("smooth", Smooth); Sounds = B("sounds", Sounds); Purr = B("purr", Purr);
        _snow = j["snow"] is JsonValue sn && sn.TryGetValue(out bool snow) ? snow : null;
        ToyButtons = B("toyButtons", ToyButtons); SoftSnow = B("softSnow", SoftSnow); PlaySnow = B("playSnow", PlaySnow); OnIcons = B("onIcons", OnIcons); Ice = B("ice", Ice); OwnPicture = B("ownPicture", OwnPicture);
        PagesFor = D("pagesFor", PagesFor, 200, 2000);
        if (j["pages"] is JsonArray pages && pages.Count > 0)
        {
            Pages.Clear();
            foreach (var page in pages.Take(MaxPages))
            {
                var list = new List<RectD>();
                foreach (var r in (page as JsonArray ?? []).Take(60))
                    if (r is JsonArray { Count: 4 } box && box.All(v => v is JsonValue n && n.TryGetValue(out double x) && double.IsFinite(x) && Math.Abs(x) < 4000))
                        list.Add(new RectD(box[0]!.GetValue<double>(), box[1]!.GetValue<double>(), box[2]!.GetValue<double>(), box[3]!.GetValue<double>()));
                Pages.Add(list);
            }
        }
        if (j["cats"] is JsonArray a)
            foreach (var n in a.Take(MaxCats))
                if (n?["look"] is JsonObject look)
                    Cats.Add(new Pet { Look = CatProfile.FromJson(look.ToJsonString()), Own = n["own"] is JsonValue v && v.TryGetValue(out bool own) && own });
    }

    JsonObject Write() => new()
    {
        ["language"] = Language, ["size"] = Size, ["lift"] = Lift, ["ball"] = Ball, ["ballLook"] = BallLook, ["grass"] = Grass, ["catTree"] = Tree,
        ["theme"] = _christmas is { } theme ? JsonValue.Create(theme) : null, ["fallingSnow"] = FallingSnow, ["lights"] = Lights,
        ["hideInFullScreen"] = HideInFullScreen, ["onKeyboard"] = OnKeyboard,
        ["smooth"] = Smooth, ["sounds"] = Sounds, ["purr"] = Purr,
        ["snow"] = _snow is { } snow ? JsonValue.Create(snow) : null, ["toyButtons"] = ToyButtons, ["softSnow"] = SoftSnow, ["playSnow"] = PlaySnow, ["onIcons"] = OnIcons, ["ice"] = Ice, ["ownPicture"] = OwnPicture,
        ["pagesFor"] = Math.Round(PagesFor, 1),
        ["pages"] = new JsonArray([.. Pages.Select(p => new JsonArray([.. p.Select(r => new JsonArray(Math.Round(r.X0, 1), Math.Round(r.Y0, 1), Math.Round(r.X1, 1), Math.Round(r.Y1, 1)))]))]),
        ["cats"] = new JsonArray([.. Cats.Select(p => new JsonObject { ["own"] = p.Own, ["look"] = JsonNode.Parse(p.Look.ToJson()) })]),
    };

    /// <summary>The icons of a page on a screen this wide (dp).</summary>
    public IEnumerable<RectD> Spots(int page, double width)
    {
        double k = width / PagesFor;
        return page < 0 || page >= Pages.Count ? [] : Pages[page].Select(r => new RectD(r.X0 * k, r.Y0 * k, r.X1 * k, r.Y1 * k));
    }

    /// <summary>Width of the world the furniture is spread over (dp).</summary>
    public double Width = 360;

    /// <summary>Makes a world match these options (its cats included), changing only what is different. Their models must be there.</summary>
    public void Apply(CatWorld w, bool dropIn = true)
    {
        bool first = w.Cats.Count == 0;
        w.FollowCursor = false;
        w.KeepInView = true;
        w.Scale = Math.Clamp(Size, .5, 2);
        w.KeepBall = Ball; w.BallLook = BallLook;
        w.Season = Christmas ? Season.Christmas : Season.None;
        w.Snow.On = Snow;
        w.Snow.Style = SoftSnow ? SnowStyle.Soft : SnowStyle.Pixel;
        w.Snow.Caps = SnowCaps.Front; w.Snow.Settled = true;
        w.SnowPlay = PlaySnow;
        // The cats come out into the snow; switched on while they walk, one sees it fall and grow.
        if (first) w.Snow.Lay();
        Furnish(w, "grass", DecorKind.CatGrass, Grass, .3);
        Furnish(w, "tree", DecorKind.CatTree, Tree, .16);
        while (w.Cats.Count > Cats.Count) w.RemoveCat(w.Cats[^1]);
        for (int i = 0; i < w.Cats.Count; i++)
            if (Cats[i].Now(w) is var p && w.Cats[i].Profile.ToJson() != p.ToJson()) w.Cats[i].Profile = p;
        while (w.Cats.Count < Cats.Count) w.AddCat(Cats[w.Cats.Count].Now(w), dropIn: dropIn);
    }

    void Furnish(CatWorld w, string id, DecorKind kind, bool want, double at)
    {
        var have = w.Furniture.FirstOrDefault(d => d.Id == id);
        if (want && have is null) w.AddDecor(kind, Width * at, id);
        else if (!want && have is not null) w.RemoveDecor(have);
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
