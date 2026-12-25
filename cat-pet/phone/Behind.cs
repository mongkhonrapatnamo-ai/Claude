using System.Runtime.Versioning;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using CatPet.Engine;
using Paint = Android.Graphics.Paint;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>Says what is to be seen behind the icons, and where the files are.</summary>
interface ISights
{
    /// <summary>One of our own scenes (<see cref="Library.Winter"/>, <see cref="Library.Town"/>), or "" with one of the user's.</summary>
    (string Kind, Shot? Shot) Behind(bool locked);
    TownWeather Weather { get; }
    Uri Find(Shot shot, bool still);
}

/// <summary>
/// What a wallpaper shows behind the icons: the winter night, the harbour town, or a picture or a clip of the user's, maybe another one on
/// the lock screen; and the soft change from one to the next. Files are opened on a thread of their own, so that turning the pages never
/// waits. Whatever moves stands still while it cannot be seen and while the phone saves its battery.
/// </summary>
/// <param name="home">False = it is only ever to be seen on the lock screen.</param>
sealed class Behind(Context ctx, ISights o, Func<bool> home) : IDisposable
{
    /// <summary>One of the things that can be there, opened.</summary>
    sealed class Sight(string key, Shot? shot = null)
    {
        public string Key => key;
        public Shot? Shot => shot;
        public Bitmap? Pic;
        public Harbour? Town;
        public AnimatedImageDrawable? Moving;
        public Clip? Clip;
        /// <summary>The winter night: made of blocks, with a ground line of its own.</summary>
        public bool Winter;
        public double Light;

        public void Stop() { if (Clip is { } c && OperatingSystem.IsAndroidVersionAtLeast(29)) { c.Dispose(); Clip = null; } }

        public void Close()
        {
            Stop();
            Pic?.Recycle(); Pic = null;
            Town?.Close(); Town = null;
            if (Moving is { } m && OperatingSystem.IsAndroidVersionAtLeast(28)) { m.Stop(); m.Dispose(); Moving = null; }
        }
    }

    const double Fade = .4;
    readonly Paint _blocks = new() { FilterBitmap = false }, _smooth = new(PaintFlags.FilterBitmap), _plain = new();
    readonly PowerManager? _power = ctx.GetSystemService(Context.PowerService) as PowerManager;
    readonly Handler _later = new(Looper.MainLooper!);
    readonly List<Sight> _there = [];
    Sight? _now, _was;
    Task<Sight?>? _opening;
    string? _failed;
    double _since, _told = -1, _savingAt, _beat, _askedAt;
    int _width, _height, _ground;
    bool _saving, _closed, _locked;
    /// <summary>What is wanted here, and on the other screen (the lock screen while the phone is in use, and the other way round).</summary>
    ((string Kind, Shot? Shot) What, string Key) _want, _other;

    /// <summary>Its colours are other ones than before: the phone chooses black or white for its clock and the names of the apps from them.</summary>
    public bool Recoloured;
    /// <summary>What it looks like now; null = nothing is there yet.</summary>
    public Bitmap? Picture => _now?.Town?.Pic ?? _now?.Pic;
    /// <summary>White flakes would not be seen before it.</summary>
    public bool Bright => _now is { Winter: false } s && (s.Town?.Light ?? s.Light) > .6;
    /// <summary>The light on what stands before it, as a colour to multiply by.</summary>
    public Rgb Shade => _now?.Town?.Shade ?? new(255, 255, 255);
    /// <summary>It is changing: pictures are wanted one after the other.</summary>
    public bool Changing => _was is not null;
    /// <summary>A clip or a moving picture is running: thirty pictures a second look right, fewer do not.</summary>
    public bool Playing => !_saving && _now is { } s && (s.Clip is not null || s.Moving is not null);
    /// <summary>How soon the next look at it is worth while, in seconds.</summary>
    public double Next => _was is not null || _opening is not null ? 0 : _now is null ? .1 : _saving && _now.Town is null ? .5 : _now.Moving is not null ? .033 : _now.Clip is not null ? .5 : _now.Town is not null ? .1 : .5;
    /// <summary>There is a new picture of a clip. Raised on another thread.</summary>
    public event Action? Arrived;
    void Told() => Arrived?.Invoke();

    /// <summary>The size of the screen, and how far down the ground line is at the lowest (pixels). What is there stays until it is there in that size.</summary>
    public void Resize(int width, int height, int ground) => (_width, _height, _ground, _askedAt) = (width, height, ground, double.NegativeInfinity);

    void Close(Sight s) { _there.Remove(s); if (_was == s) _was = null; s.Close(); }

    ((string Kind, Shot? Shot) What, string Key) Wanted(bool locked)
    {
        var what = o.Behind(locked);
        return (what, $"{what.Shot?.Key ?? what.Kind} {_width} {_height} {_ground}");
    }

    /// <summary>What was being opened on the other thread is there now.</summary>
    void Take()
    {
        if (_opening is not { IsCompleted: true } done) return;
        _opening = null;
        if (done is { IsCompletedSuccessfully: true, Result: { } s }) _there.Add(s);
    }

    /// <summary>Call before each picture of the screen. True = something else is to be seen than before.</summary>
    public bool Beat(double now, bool locked)
    {
        if (_closed || _width == 0) return false;
        if (now - _savingAt > 5 || now < _savingAt) { _savingAt = now; _saving = _power?.IsPowerSaveMode == true; }
        // It was out of sight: whatever there is to be seen now is there at once, without a change from what was there before.
        bool back = now - _beat > 1 || now < _beat, fresh = false;
        _beat = now; _hidden = false;
        Take();
        if (back || locked != _locked || now - _askedAt > .25)
        {
            _askedAt = now; _locked = locked;
            (_want, _other) = (Wanted(locked), Wanted(!locked));
        }
        if (_was is not null)
        {
            fresh = true;
            if (now - _since > Fade) { _was = null; Tidy(); }
        }
        if (_now?.Key != _want.Key)
        {
            // Where nothing is there yet it is not kept waiting, whatever it takes.
            if (_now is null && _there.All(s => s.Key != _want.Key) && Open(_want.What, _want.Key, _width, _height, _ground) is { } first) _there.Add(first);
            if (_there.Find(s => s.Key == _want.Key) is { } there)
            {
                // The town takes a moment before there is anything to be seen of it. What was there stays as long.
                if (there.Town is { Pic: null } soon && _now is not null && !soon.Beat(now, DateTime.Now, o.Weather)) return fresh;
                (_was, _now, _since) = (_now, there, back ? now - 2 * Fade : now);
                _told = -1; fresh = true;
            }
            else Begin(_want);
        }
        // That of the other screen is opened beforehand, so that it is there when the phone is locked or unlocked.
        else if (_other.Key != _want.Key && _was is null && _there.All(s => s.Key != _other.Key)) Begin(_other);
        if (_now is not { } sight) return fresh;
        fresh |= sight.Town?.Beat(now, DateTime.Now, o.Weather) == true;
        if (sight.Moving is { } moving && OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            if (_saving) moving.Stop(); else if (!moving.IsRunning) moving.Start();
            fresh |= !_saving;
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(29)) fresh |= Run(sight);
        double light = sight.Town is { } town ? town.Pic is null ? -1 : town.Light : sight.Light;
        if (light >= 0 && (Math.Abs(light - _told) > .12 || _told < 0)) { _told = light; Recoloured = true; }
        return fresh;
    }

    /// <summary>Only the clip that is to be seen plays. The phone has few video decoders, and other apps want them too.</summary>
    [SupportedOSPlatform("android29.0")]
    bool Run(Sight sight)
    {
        foreach (var s in _there) if (s != sight && s != _was) s.Stop();
        if (sight.Shot is not { Kind: ShotKind.Clip } shot) return false;
        if (_saving) { bool gone = sight.Clip is not null; sight.Stop(); return gone; }
        if (sight.Clip is null) { sight.Clip = new Clip(ctx, o.Find(shot, still: false), shot, _width, _height); sight.Clip.Arrived += Told; }
        sight.Clip.Play(true);
        return sight.Clip.Fresh();
    }

    /// <summary>
    /// It can no longer be seen: everything stands still, and what will be wanted when the screen comes on is opened. After a while the video
    /// decoder is given back; the clip then begins anew, with the picture that stands there meanwhile.
    /// </summary>
    public void Hide()
    {
        if (_closed || _width == 0) return;
        _hidden = true;
        foreach (var s in _there)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(29)) s.Clip?.Play(false);
            if (OperatingSystem.IsAndroidVersionAtLeast(28)) s.Moving?.Stop();
        }
        _later.PostDelayed(() => { if (!_closed && Now - _beat > 6) foreach (var s in _there) s.Stop(); }, 7000);
        Ahead(lockFirst: true);
    }

    /// <summary>
    /// Something else was chosen, or its turn has come, while nobody sees it: opens what will be wanted, so that it is there at once when the
    /// home screen or the lock screen comes back.
    /// </summary>
    public void Ahead(bool lockFirst = false)
    {
        // While it is to be seen, Beat does this.
        if (_closed || _width == 0 || !_hidden) return;
        Take();
        bool both = home();
        (_want, _other) = (Wanted(lockFirst || !both), Wanted(!lockFirst || !both));
        if (_opening is null)
        {
            Tidy();
            if (_there.All(s => s.Key != _want.Key)) Begin(_want);
            else if (_there.All(s => s.Key != _other.Key)) Begin(_other);
        }
        if (_opening is null || _ahead) return;
        _ahead = true;
        _later.PostDelayed(() => { _ahead = false; Ahead(lockFirst); }, 150);
    }
    bool _ahead, _hidden = true;

    /// <summary>The time in seconds as <see cref="Beat"/> wants it.</summary>
    public static double Now => Java.Lang.JavaSystem.NanoTime() / 1e9;

    /// <summary>Opens one on the other thread, unless it is known to be of no use.</summary>
    void Begin(((string Kind, Shot? Shot) What, string Key) one)
    {
        if (_opening is not null || _failed == one.Key) return;
        var (w, h, g) = (_width, _height, _ground);
        _opening = Task.Run(() => { var s = Open(one.What, one.Key, w, h, g); if (s is null) _failed = one.Key; return s; });
    }

    Sight? Open((string Kind, Shot? Shot) what, string key, int width, int height, int ground)
    {
        if (what.Kind == Library.Town) return new Sight(key) { Town = new Harbour(width, ground) };
        if (what.Shot is { } shot && Pictures.Cut(ctx, o.Find(shot, still: true), shot, width, height) is { } pic)
            return new Sight(key, shot) { Pic = pic, Light = Backdrop.Light(pic), Moving = shot.Kind == ShotKind.Moving && OperatingSystem.IsAndroidVersionAtLeast(28) ? Pictures.Moving(ctx, o.Find(shot, still: false), shot, width, height) : null };
        // The winter night as well for a picture that cannot be opened: better than none.
        return BitmapFactory.DecodeResource(ctx.Resources, Resource.Drawable.winter_night, new BitmapFactory.Options { InScaled = false }) is { } night
            ? new Sight(key) { Pic = night, Winter = true, Light = .2 } : null;
    }

    /// <summary>Keeps only what may be wanted soon.</summary>
    void Tidy()
    {
        foreach (var s in _there.Where(s => s != _now && s != _was && s.Key != _want.Key && s.Key != _other.Key).ToArray()) Close(s);
    }

    /// <param name="floor">Where the cats walk (pixels).</param>
    /// <param name="moment">The time as for <see cref="Beat"/>.</param>
    public void Draw(Canvas c, int alpha, float floor, double moment)
    {
        double k = Math.Clamp((moment - _since) / Fade, 0, 1);
        if (_was is { } was && alpha == 255 && k < 1) { Draw(c, was, 255, floor); alpha = (int)(255 * k * k * (3 - 2 * k)); }
        if (_now is { } now) Draw(c, now, alpha, floor); else c.DrawColor(Color.Argb(alpha, 24, 36, 74));
    }

    void Draw(Canvas c, Sight s, int alpha, float floor)
    {
        void Fill(Color of, float y0, float y1) { _plain.Color = Color.Argb(alpha, of.R, of.G, of.B); c.DrawRect(0, y0, _width, y1, _plain); }
        _blocks.Alpha = _smooth.Alpha = alpha;
        if (s.Town is { } town)
        {
            if (town.Pic is not { } now) { Fill(town.Top, 0, _height); return; }
            // Its ground line comes to where the cats walk.
            float cell = town.Cell, top = MathF.Round(floor) - town.Ground * cell, end = top + now.Height * cell;
            c.DrawBitmap(now, null, new RectF(0, top, now.Width * cell, end), _blocks);
            if (top > 0) Fill(town.Top, 0, top);
            if (end < _height) Fill(town.Foot, end, _height);
        }
        else if (s.Winter && s.Pic is { } night)
        {
            const int Under = 32;
            float above = night.Height - Under, z = Math.Max(_width / (float)night.Width, floor / above), left = (_width - night.Width * z) / 2;
            c.DrawBitmap(night, null, new RectF(left, floor - above * z, left + night.Width * z, floor + Under * z), _blocks);
            if (floor + Under * z < _height) Fill(Color.Rgb(122, 150, 201), floor + Under * z, _height);
        }
        else if (s.Moving is { } moving && !_saving && c.IsHardwareAccelerated && OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            moving.SetBounds(0, 0, _width, _height);
            moving.SetAlpha(alpha);
            moving.Draw(c);
        }
        else if (s.Clip is { } clip && c.IsHardwareAccelerated && OperatingSystem.IsAndroidVersionAtLeast(29) && clip.Ready) clip.Draw(c, new RectF(0, 0, _width, _height), _smooth);
        else if (s.Pic is { } pic) c.DrawBitmap(pic, null, new RectF(0, 0, _width, _height), _smooth);
    }

    public void Dispose()
    {
        _closed = true; _now = _was = null; Arrived = null;
        foreach (var s in _there) s.Close();
        _there.Clear();
        _opening?.ContinueWith(t => { if (t.IsCompletedSuccessfully) t.Result?.Close(); });
    }
}
