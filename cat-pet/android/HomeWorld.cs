using CatPet.Engine;

namespace Mewander;

/// <summary>Where the user is.</summary>
enum Place { Home, Locked, App }

/// <summary>
/// Lays a world out on the phone's screen. The pages of the home screen lie side by side in it, each as wide as the screen, with its own
/// icons and decorations; the screen is a view that moves over them when a page is turned, and the cats walk from one page to the next.
/// In an app the world is only as wide as the screen, and what belongs to the home screen stays there.
/// </summary>
sealed class HomeWorld(CatWorld w, Options o)
{
    Place _place;
    int _pages = 1;
    double _wide, _high, _top, _left, _right, _floor, _view;
    bool _icons, _again;
    (int Pages, double Wide, bool On) _iconsFor;
    List<CatPet.Engine.Surface> _onPages = [], _low = [];

    /// <summary>The left edge of the screen in the world.</summary>
    public double View => _view;
    /// <summary>The icons are there to walk on.</summary>
    public bool Icons => _icons;
    public Place Place => _place;

    /// <summary>
    /// Call for each picture, before the world's step: where the user is, the number of pages, how far the view is from the first one, whether
    /// the icons can be seen, and the screen (dp): its size, the lower edge of the status bar, what the bars take at the sides, and the ground.
    /// </summary>
    public void Show(Place place, int pages, double view, bool icons, double wide, double high, double top, double left, double right, double floor)
    {
        bool first = _wide == 0, turned = !first && wide != _wide;
        if (turned) { w.ScaleX(wide / _wide); _view *= wide / _wide; }
        // An app is in front of the page one was on.
        if (place == Place.App) view = Math.Clamp(Math.Round((_place == Place.App && !first ? _view : view) / wide), 0, pages - 1) * wide;
        bool anew = first || turned || pages != _pages, screens = anew || place != _place || view != _view && place == Place.App
            || (high, top, left, right, floor) != (_high, _top, _left, _right, _floor);
        bool pack = place == Place.App && !w.IsPacked, unpack = place != Place.App && w.IsPacked;
        double was = _view;
        (_place, _pages, _view, _wide, _high, _top, _left, _right, _floor) = (place, pages, view, wide, high, top, left, right, floor);
        if (pack) w.PackAway(Stays);
        if (screens) Screens(place == Place.App);
        w.View = (view, view + wide);
        if (unpack) w.Unpack();
        if (anew && !first) Around(Furnish);
        else if (view != was)
            foreach (var p in o.Pieces)
                if (p.Always && w.Furniture.FirstOrDefault(d => d.Id == p.Key) is { } d) w.MoveDecor(d, view + p.At(0) * wide);
        PutIcons(icons && place == Place.Home, view != was);
    }

    void PutIcons(bool on, bool moved)
    {
        if (_again || _iconsFor != (_pages, _wide, on))
        {
            _again = false; _icons = on; _iconsFor = (_pages, _wide, on);
            (_onPages, _low) = on ? Launcher.Icons(o, _pages, _wide, _high) : ([], []);
            w.Climbs = _onPages.Count + _low.Count > 0;
        }
        else if (!moved) return;
        // The lowest row stays on the screen while the pages move under it.
        w.SetSurfaces(_onPages.Select(s => Shifted(s, Launcher.Off(_view, _wide, Launcher.PageOf(s.Id)))).Concat(_low.Select(s => Shifted(s, _view))));

        static CatPet.Engine.Surface Shifted(CatPet.Engine.Surface s, double by) => by == 0 ? s : s with { X0 = s.X0 + by, X1 = s.X1 + by };
    }

    void Screens(bool one)
    {
        double x0 = one ? _view : 0, x1 = one ? _view + _wide : _pages * _wide;
        w.SetScreens([new ScreenArea(0, new RectD(x0, 0, x1, _high), new RectD(x0 + _left, 0, x1 - _right, _floor))]);
        int last = one ? 1 : _pages;
        w.ClimbsUp = o.ClimbScreen;
        w.SetWalls(!o.ClimbScreen ? [] : Enumerable.Range(0, last + 1).Select(i =>
            new ClimbWall("edge" + i, x0 + i * _wide + (i == 0 ? _left : i == last ? -_right : 0), _top, _floor, i == 0 ? 1 : i == last ? -1 : 0)));
    }

    /// <summary>What is to be seen in apps too.</summary>
    Staying Stays => new(d => o.Pieces.Any(p => p.Always && p.Key == d.Id), Ball: o.BallAlways, Snow: o.SnowAlways, Flakes: o.FlakesAlways);

    void Furnish() => o.Furnish(w, _pages, _wide, _view);

    /// <summary>Takes over changed options. Everything is out for a moment, so that what belongs to other pages is changed too.</summary>
    public void Apply(bool dropIn = true)
    {
        Around(() => { o.Apply(w, dropIn); Furnish(); });
        Screens(_place == Place.App);
        _again = true;
        PutIcons(_icons, false);
    }

    void Around(Action change)
    {
        bool packed = w.IsPacked;
        if (packed) { Screens(false); w.Unpack(); }
        change();
        if (packed) { w.PackAway(Stays); Screens(true); }
    }
}
