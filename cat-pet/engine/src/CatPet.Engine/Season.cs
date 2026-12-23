namespace CatPet.Engine;

/// <summary>A set of decorations that one switch turns on and off (<see cref="CatWorld.Season"/>).</summary>
public enum Season
{
    None,
    /// <summary>Snow, a Christmas tree, a present, and cats in Santa hats, antlers and beanies.</summary>
    Christmas,
}

/// <summary>Seasonal themes. They never change what the user has set up: turned off, everything is as it was.</summary>
public sealed partial class CatWorld
{
    /// <summary>Ids of the furniture the Christmas theme puts out.</summary>
    public const string SeasonTree = "xmas-tree", SeasonGift = "xmas-gift";

    Season _season;
    bool _dressUp = true, _greeted;
    /// <summary>Where the user moved the theme's own furniture, for the next time it is turned on.</summary>
    readonly Dictionary<string, double> _seasonPlaces = [];

    /// <summary>
    /// The seasonal theme. Christmas makes it snow, puts out a tree and a present (movable like other furniture, on top of
    /// <see cref="MaxDecor"/>) and dresses the cats up. Turning it off takes only those away: the snow melts, and the cats' own
    /// clothes and the user's own furniture are untouched.
    /// </summary>
    public Season Season
    {
        get => _season;
        set
        {
            if (value == _season || !Enum.IsDefined(value)) return;
            _season = value;
            bool on = value == Season.Christmas;
            Snow.On = on;
            _greeted &= !on;
            if (!SeasonFurniture) { }
            else if (on)
            {
                PutOut(SeasonTree, DecorKind.XmasTree, .8);
                PutOut(SeasonGift, DecorKind.Gift, .69);
            }
            else
            {
                foreach (var d in _decor.Where(d => IsSeasonal(d.Id)).ToArray())
                {
                    _seasonPlaces[d.Id] = d.X;
                    RemoveDecor(d);
                }
            }
            foreach (var c in _cats) c.Refresh();
        }
    }

    /// <summary>
    /// Whether the theme puts out its tree and present by itself. Off for a host that has its own settings for them; set it before
    /// <see cref="Season"/>.
    /// </summary>
    public bool SeasonFurniture { get; set; } = true;

    /// <summary>Whether the theme dresses the cats up. The clothes from their own profiles come back when it is off.</summary>
    public bool SeasonOutfits
    {
        get => _dressUp;
        set
        {
            if (value == _dressUp) return;
            _dressUp = value;
            foreach (var c in _cats) c.Refresh();
        }
    }

    /// <summary>The theme that suits a date (Christmas from 10 December to 6 January), e.g. to suggest it in the settings page.</summary>
    public static Season SeasonAt(DateTime date) =>
        date is { Month: 12, Day: >= 10 } or { Month: 1, Day: <= 6 } ? Season.Christmas : Season.None;

    /// <summary>Whether a piece of furniture belongs to the theme (by its id).</summary>
    public static bool IsSeasonal(string id) => id is SeasonTree or SeasonGift;

    static readonly string[] SeasonWear = ["christmas", "reindeer", "winter", "christmas"];

    /// <summary>What a cat looks like now: its own profile, with the theme's clothes over it.</summary>
    internal CatProfile Dressed(Cat c, CatProfile own)
    {
        if (_season != Season.Christmas || !_dressUp || own.Hat is "santa" or "antlers" or "beanie") return own;
        var p = own.Clone();
        p.Wear(SeasonWear[(c.Id - 1) % SeasonWear.Length]);
        if (c.Id % SeasonWear.Length == 0) p.Acc = "#2fa36b";   // the fourth cat's Santa hat is green
        return p;
    }

    void PutOut(string id, DecorKind kind, double at)
    {
        if (_decor.Any(d => d.Id == id)) return;                // already in a loaded layout: it stays where it was saved
        var g = PrimaryGround;
        double w = DecorShapes.Size(kind).W * 3 * _scale;
        if (!_seasonPlaces.TryGetValue(id, out double x))
        {
            // Near the right end, clear of the user's own furniture and the bowl.
            double want = g.X0 + g.Width * at, best = double.MinValue;
            x = want;
            for (int i = 0; i <= 60; i++)
            {
                double q = want + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * g.Width / 60;
                if (q < g.X0 + w / 2 || q > g.X1 - w / 2) continue;
                double gap = _decor.Select(d => Math.Abs(d.X - q) - (d.Width + w) / 2).DefaultIfEmpty(1e9).Min();
                if (Bowl is { } b) gap = Math.Min(gap, Math.Abs(b.X - q) - w / 2 - 26);
                if (gap > best) { best = gap; x = q; }
                if (gap > 24 * _scale) break;
            }
        }
        var dec = new Decor(id, kind, this) { X = x, Order = _order++ };
        _decor.Add(dec);
        LayoutDecor(dec);
        RebuildAll();
    }

    /// <summary>The first free cat wishes everyone a merry Christmas a moment after the theme is turned on.</summary>
    void UpdateSeason()
    {
        if (_season != Season.Christmas || _greeted || Snow.Level < 1) return;
        if (_cats.FirstOrDefault(c => !c.IsAirborne && !c.IsHidden && c.State is not (CatState.Sleep or CatState.Held)) is not { } first) return;
        _greeted = true;
        Say(first, Lang.T("Merry Christmas~", "เมอร์รี่คริสต์มาส~"));
        Meow(first, 1.1);
    }
}
