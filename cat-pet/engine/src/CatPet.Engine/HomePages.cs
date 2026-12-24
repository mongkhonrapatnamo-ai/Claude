namespace CatPet.Engine;

/// <summary>
/// Follows the pages of a phone's home screen from the fingers on it, as most phones do not tell a wallpaper where their pages are.
/// It goes by the same rules as Android's own home screen (the paged view of its launcher, which most makers build on): how far a finger
/// moves before the pages come along, which finger counts, when a page is turned, and how fast it glides to its place. Then snow and cats
/// stay on the icons. Lengths are in dp, times in seconds.
/// </summary>
public sealed class HomePages
{
    /// <summary>A finger that has moved less than this may still be a tap; a flick must have gone twice as far.</summary>
    public const double Slop = 8;
    /// <summary>From this speed on (dp per second) letting go is a flick.</summary>
    public const double Flick = 500;
    /// <summary>The time a page let go slowly takes to its place.</summary>
    public const double Settle = .75;
    const double Slow = 250, Least = 1500, Far = .4, TooFar = .33;

    /// <summary>The number of pages.</summary>
    public int Count { get => _count; set { _count = Math.Max(1, value); if (Page >= _count) Set(_count - 1); } }
    int _count = 1;

    /// <summary>The width of the screen.</summary>
    public double Width { get; private set; } = 360;

    /// <summary>
    /// How much further one page is from the next than the screen is wide. More than 0: there is a gap between them, as on Android's own home
    /// screen. Less than 0: their edges lie over one another, as on Samsung's. It is seen only while they move.
    /// </summary>
    public double Gap
    {
        get => _gap;
        set
        {
            if (value == _gap || !double.IsFinite(value) || Width + value < Width / 2) return;
            double k = (Width + value) / Pitch;
            (_raw, _from, _to, _gap) = (_raw * k, _from * k, _to * k, value);
        }
    }
    double _gap;

    /// <summary>How far one page is from the next.</summary>
    public double Pitch => Width + _gap;
    /// <summary>The width of a page itself. Where pages lie over one another, each keeps as much free at both sides.</summary>
    double Own => Width + 2 * Math.Min(0, _gap);

    /// <summary>Where the screen is in the row of pages: 1.5 = half way from the second page to the third.</summary>
    public double Place => At / Pitch;

    /// <summary>The page in front. While the pages glide it is the one they glide to.</summary>
    public int Page { get; private set; }

    double _raw, _speed, _from, _to, _start, _long, _seen;
    double _x0, _y0, _x, _y, _moved, _t;
    int _finger;
    bool _down, _drag, _glide, _stayed;

    /// <summary>How far the left edge of the screen is from that of the first page.</summary>
    public double At => Math.Clamp(_raw, 0, Last);
    /// <summary>How far a finger pulls beyond the first page (less than 0) or the last one.</summary>
    public double Pull => _raw - At;
    double Last => (Count - 1) * Pitch;

    /// <summary>A finger is on the home screen; it moves the pages.</summary>
    public bool Down => _down;
    public bool Dragged => _down && _drag;
    /// <summary>The finger went up or down first, so that the pages stay for as long as it is there.</summary>
    public bool Stayed => _stayed;
    public bool Gliding => _glide;
    /// <summary>All pages are in their places.</summary>
    public bool AtRest => !_glide && !Dragged && Math.Abs(_raw - Page * Pitch) < .5;
    /// <summary>How fast <see cref="At"/> grows (dp per second).</summary>
    public double Speed => Pull == 0 ? _speed : 0;

    /// <summary>The page is known from somewhere else.</summary>
    public void Set(int page)
    {
        Page = Math.Clamp(page, 0, Count - 1);
        _raw = Page * Pitch; _glide = _drag = false; _speed = 0;
    }

    /// <summary>The pages glide to this one, as with the home button.</summary>
    public void Go(int page, double t) { _drag = false; Snap(Math.Clamp(page, 0, Count - 1), Settle, t); }

    /// <summary>The screen has another size now: the page stays the same.</summary>
    public void Resize(double width)
    {
        if (width == Width || width <= 0) return;
        double k = (width + _gap) / Pitch;
        (_raw, _from, _to, Width) = (_raw * k, _from * k, _to * k, width);
    }

    /// <summary>The first finger comes down. Pages that are still gliding are caught by it and follow from there at once.</summary>
    public void Press(int finger, double x, double y, double t)
    {
        Step(t);
        (_finger, _x0, _y0, _x, _y, _moved, _t) = (finger, x, y, x, y, 0, t);
        _down = true; _stayed = false;
        _drag = _glide && Math.Abs(_to - _raw) >= Slop * 2 / 3;
        if (_glide) { _glide = false; if (!_drag) _raw = _to; }
        _seen = _raw; _speed = 0;
    }

    /// <summary>The finger that counts. Another one that comes down changes nothing.</summary>
    public int Finger => _finger;

    /// <summary>The finger that counts moves.</summary>
    public void Move(double x, double y, double t)
    {
        if (!_down) return;
        if (_drag) Along(x);
        else if (!_stayed)
        {
            double dx = Math.Abs(x - _x0), dy = Math.Abs(y - _y0);
            // Up and down belong to the list of apps and the notifications.
            if (dy > Slop && dy > dx) _stayed = true;
            else if (dx > 0 && Math.Atan(dy / dx) is var turn && turn <= Math.PI / 3)
            {
                // The steeper the way, the longer the pages wait: it may become a way up or down yet.
                double wait = Slop * (turn <= Math.PI / 6 ? 1 : 1 + 4 * Math.Sqrt((turn - Math.PI / 6) / (Math.PI / 6)));
                if (Math.Abs(x - _x) > wait)
                {
                    _drag = true;
                    _moved += Math.Abs(x - _x);
                    _x = x;
                }
            }
        }
        _y = y;
        if (t > _t)
        {
            if (_drag) _speed += ((_raw - _seen) / (t - _t) - _speed) * (1 - Math.Exp((_t - t) / .02));
            (_seen, _t) = (_raw, t);
        }
    }

    void Along(double x)
    {
        _moved += Math.Abs(x - _x);
        // One can pull no further than a page beyond the ends.
        _raw = Math.Clamp(_raw - (x - _x), -Width, Last + Width);
        _x = x;
    }

    /// <summary>The finger that counts goes up while another is still down: that one counts from now on, from where it is.</summary>
    public void Change(int finger, double x, double y) => (_finger, _x0, _y0, _x, _y) = (finger, x, y, x, y);

    /// <summary>
    /// The last finger goes up, moving at <paramref name="speed"/> (dp per second, to the right more than 0). The pages glide to the next page, or
    /// back. Returns by how many pages they were turned.
    /// </summary>
    public int Release(double x, double y, double t, double speed)
    {
        if (!_down) return 0;
        Move(x, y, t);
        _down = false;
        if (!_drag) return 0;
        _drag = false;
        double gone = x - _x0;
        bool flick = _moved > Slop * 2 && Math.Abs(speed) > Flick, far = Math.Abs(gone) > Own * Far;
        // Pulled far to one side and flicked to the other: back to where it was.
        bool back = flick && Math.Abs(gone) > Own * TooFar && Math.Sign(speed) != Math.Sign(gone);
        int was = Page, by = 0;
        if (flick) by = back ? 0 : speed > 0 ? -1 : 1; else if (far) by = gone > 0 ? -1 : 1;
        int to = Page + by;
        if (to < 0 || to >= Count || (!flick && !far)) { Snap(Nearest, Settle, t); return Page - was; }
        double time = Settle;
        if (Math.Abs(speed) >= Slow)
        {
            double half = Width / 2, way = Math.Min(1, Math.Abs(to * Pitch - _raw) / Width), dist = half + half * Math.Sin((way - .5) * .3 * Math.PI / 2);
            time = 4 * dist / Math.Max(Least, Math.Abs(speed));
        }
        Snap(to, time, t);
        return Page - was;
    }

    /// <summary>The system takes the touch away: to the nearest page.</summary>
    public void Cancel(double t)
    {
        if (!_down) return;
        _down = false;
        if (_drag) { _drag = false; Snap(Nearest, Settle, t); }
    }

    int Nearest => Math.Clamp((int)Math.Round(_raw / Pitch), 0, Count - 1);

    void Snap(int page, double time, double t)
    {
        Page = page;
        (_from, _to, _start, _long, _glide) = (_raw, page * Pitch, t, time, true);
        (_seen, _t) = (_raw, t);
        if (Math.Abs(_from - _to) < .5) { _raw = _to; _glide = false; _speed = 0; }
    }

    /// <summary>Lets the pages glide on. Call before each picture; <paramref name="t"/> is when it is to be seen.</summary>
    public void Step(double t)
    {
        if (!_glide) { if (!_down) _speed = 0; else if (t - _t > .05) _speed = 0; return; }
        double u = Math.Clamp((t - _start) / _long, 0, 1);
        _raw = _to + (_from - _to) * Math.Pow(1 - u, 5);
        // The last pixels take long and nobody sees them move.
        if (u >= 1 || Math.Abs(_raw - _to) < .25) { _raw = _to; _glide = false; }
        _speed = _glide ? (_to - _from) * 5 / _long * Math.Pow(1 - u, 4) : 0;
    }
}
