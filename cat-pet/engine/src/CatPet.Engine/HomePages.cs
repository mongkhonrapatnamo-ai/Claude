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

    // ------------------------------------------------------------------ when the home screen looks at the finger

    /// <summary>For each picture the home screen looks where the finger was this long before it (seconds; Android's own number).</summary>
    public const double Late = .005;
    /// <summary>Two moves of a finger further apart than this say nothing of where it goes.</summary>
    const double Apart = .02;
    /// <summary>
    /// One of the moments at which the screen shows a new picture, the time from one to the next (0 = not known), and the time up to which no
    /// move of the finger can have been missed; and the time of the finger it saw last.
    /// </summary>
    double _frame, _every, _quiet, _looked;
    /// <summary>Where the finger was when it was last heard of, and the time before.</summary>
    (double X, double Y, double T) _now, _before;
    /// <summary>Where the pages were at the last moves of the finger that takes them along, the newest first.</summary>
    readonly (double T, double At)[] _way = new (double, double)[12];
    int _steps;

    /// <summary>
    /// The screen shows a new picture at <paramref name="frame"/>, and one every so many seconds. Told for each picture, before it is drawn, this
    /// lets the pages begin to move at the very moment the home screen lets them: it looks at the finger only once for each picture, while a
    /// wallpaper hears of every little move, or of only the last one after it was busy.
    /// </summary>
    public void Beat(double frame, double every)
    {
        if (frame <= _frame) return;
        bool next = every > 0 && frame - _frame < 1.5 * every;
        (_quiet, _frame, _every) = (_frame, frame, every);
        // The finger has stopped since it was heard of: the home screen sees it there now.
        if (_down && !_drag && !_stayed && next && frame - Late is var look && look >= _now.T)
        {
            double k = Ahead(look, _now.T, _before.T);
            _looked = look;
            Look(_now.X + (_now.X - _before.X) * k, _now.Y + (_now.Y - _before.Y) * k, look);
        }
    }

    /// <summary>
    /// Android sees a finger a little ahead of its last move, as if it went on: by which part of the way since the move before.
    /// </summary>
    static double Ahead(double look, double last, double before) =>
        last - before is >= .002 and <= Apart and var time && look - last < Apart ? Math.Min(look - last, Math.Min(time / 2, .008)) / time : 0;

    /// <summary>
    /// How far the left edge of the screen is from that of the first page in the picture the home screen draws at <paramref name="frame"/>. It may
    /// be one from a moment ago, or a coming one. <paramref name="guess"/>: the last moves may not have been heard of yet, as at the very
    /// beginning of a picture on a busy phone.
    /// </summary>
    public double In(double frame, bool guess = false)
    {
        double at;
        if (_glide && frame >= _start) at = OnTheWay(frame);
        else if (_steps > 0 && (_glide || Dragged))
        {
            double look = frame - Late, t = _way[0].T;
            if (look < t)
            {
                int i = 1;
                while (i < _steps && _way[i].T > look) i++;
                at = i == _steps ? _way[i - 1].At : _way[i].At + (_way[i - 1].At - _way[i].At) * (look - _way[i].T) / (_way[i - 1].T - _way[i].T);
            }
            else
            {
                at = _way[0].At;
                if (_drag && (guess || frame > _frame)) at += look - t < Apart * 2 ? _speed * Math.Min(look - t, .014) : 0;
                else if (_drag && _steps > 1) at += (at - _way[1].At) * Ahead(look, t, _way[1].T);
            }
        }
        else return At;
        return Math.Clamp(at, 0, Last);
    }

    double OnTheWay(double t) => _to + (_from - _to) * Math.Pow(1 - Math.Clamp((t - _start) / _long, 0, 1), 5);

    void Note(double t)
    {
        if (_steps > 0 && t <= _way[0].T) { _way[0].At = _raw; return; }
        Array.Copy(_way, 0, _way, 1, _way.Length - 1);
        _way[0] = (t, _raw);
        _steps = Math.Min(_steps + 1, _way.Length);
    }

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
        // Caught where they were in the last picture, not where they would be by now.
        Step(_every > 0 ? Math.Min(t, _frame) : t);
        (_finger, _x0, _y0, _x, _y, _moved, _t) = (finger, x, y, x, y, 0, t);
        _now = _before = (x, y, t); _steps = 0; _looked = 0;
        _down = true; _stayed = false;
        _drag = _glide && Math.Abs(_to - _raw) >= Slop * 2 / 3;
        if (_glide) { _glide = false; if (!_drag) _raw = _to; }
        _seen = _raw; _speed = 0;
        if (_drag) Note(t);
    }

    /// <summary>The finger that counts. Another one that comes down changes nothing.</summary>
    public int Finger => _finger;

    /// <summary>The finger that counts moves.</summary>
    public void Move(double x, double y, double t)
    {
        if (!_down) return;
        if (!_drag && !_stayed) { if (_every > 0) Between(x, y, t); else Look(x, y, t); }
        if (_drag) Along(x);
        _y = y;
        if (t > _t)
        {
            if (_drag) _speed += ((_raw - _seen) / (t - _t) - _speed) * (1 - Math.Exp((_t - t) / .02));
            (_seen, _t) = (_raw, t);
        }
        if (_drag) Note(t);
        if (t > _now.T) _before = _now;
        _now = (x, y, t);
    }

    /// <summary>What the home screen has seen of the finger since it was last heard of here: it went there evenly, as far as is known.</summary>
    void Between(double x, double y, double t)
    {
        // After a rest it has not been on its way all the time.
        double from = _quiet > _now.T + Apart / 2 ? Math.Min(_quiet, t - .001) : _now.T;
        // What it has seen by now does not count again, unless this comes too late.
        double first = t > _looked ? Math.Max(from, _looked) : from;
        double look = _frame - Late + Math.Floor((first - _frame + Late) / _every + 1 + 1e-6) * _every;
        // (Not every phone tells the time of a move more exactly than this.)
        for (int i = 0; look <= t + .0006 && i < 240 && !_drag && !_stayed; look += _every, i++)
        {
            double k = (look - from) / (t - from);
            Look(_now.X + (x - _now.X) * k, _now.Y + (y - _now.Y) * k, look);
        }
    }

    /// <summary>The home screen sees the finger there: does it take the pages along from now on?</summary>
    void Look(double x, double y, double t)
    {
        double dx = Math.Abs(x - _x0), dy = Math.Abs(y - _y0);
        // Up and down belong to the list of apps and the notifications.
        if (dy > Slop && dy > dx) { _stayed = true; return; }
        if (dx == 0 || Math.Atan(dy / dx) is var turn && turn > Math.PI / 3) return;
        // The steeper the way, the longer the pages wait: it may become a way up or down yet.
        double wait = Slop * (turn <= Math.PI / 6 ? 1 : 1 + 4 * Math.Sqrt((turn - Math.PI / 6) / (Math.PI / 6)));
        if (Math.Abs(x - _x) <= wait) return;
        _drag = true;
        _moved += Math.Abs(x - _x);
        _x = x;
        Note(t);
    }

    void Along(double x)
    {
        _moved += Math.Abs(x - _x);
        // One can pull no further than a page beyond the ends.
        _raw = Math.Clamp(_raw - (x - _x), -Width, Last + Width);
        _x = x;
    }

    /// <summary>The finger that counts goes up while another is still down: that one counts from now on, from where it is.</summary>
    public void Change(int finger, double x, double y)
    {
        (_finger, _x0, _y0, _x, _y) = (finger, x, y, x, y);
        _now = _before = (x, y, _now.T);
    }

    /// <summary>
    /// The last finger goes up, moving at <paramref name="speed"/> (dp per second, to the right more than 0). The pages glide to the next page, or
    /// back, from <paramref name="start"/> on (when this was heard of; usually a moment after <paramref name="t"/>). Returns by how many pages
    /// they were turned.
    /// </summary>
    public int Release(double x, double y, double t, double speed, double? start = null)
    {
        if (!_down) return 0;
        Move(x, y, t);
        // The last moves are handed on at once when the finger goes up.
        if (!_drag && !_stayed) { Look(x, y, t); if (_drag) Move(x, y, t); }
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
        double go = Math.Max(t, start ?? t);
        if (to < 0 || to >= Count || (!flick && !far)) { Snap(Nearest, Settle, go); return Page - was; }
        double time = Settle;
        if (Math.Abs(speed) >= Slow)
        {
            double half = Width / 2, way = Math.Min(1, Math.Abs(to * Pitch - _raw) / Width), dist = half + half * Math.Sin((way - .5) * .3 * Math.PI / 2);
            time = 4 * dist / Math.Max(Least, Math.Abs(speed));
        }
        Snap(to, time, go);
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
        _raw = OnTheWay(t);
        // The last pixels take long and nobody sees them move.
        if (u >= 1 || Math.Abs(_raw - _to) < .25) { _raw = _to; _glide = false; }
        _speed = _glide ? (_to - _from) * 5 / _long * Math.Pow(1 - u, 4) : 0;
    }
}
