using Android.Graphics;
using CatPet.Engine;

namespace Mewander;

/// <summary>
/// The engine's harbour town as a wallpaper, in the light of the real hour. It is painted on a thread of its own, ten times a second, into one
/// of two pictures while the other is shown, so that turning the pages never waits for it.
/// </summary>
sealed class Harbour
{
    readonly Town _town;
    readonly Bitmap[] _pics;
    int _shown;
    Task? _work;
    bool _closed;
    double _next, _hour = double.NaN;
    TownWeather _weather;
    (Rgb Shade, double Light, Color Top, Color Foot) _made;

    /// <summary>Screen pixels for each of its blocks.</summary>
    public int Cell { get; }
    /// <summary>The row of its ground line.</summary>
    public int Ground => _town.Ground;
    /// <summary>What is to be seen. Null until the first one is there.</summary>
    public Bitmap? Pic { get; private set; }
    /// <summary>The light on what stands before it, as a colour to multiply by.</summary>
    public Rgb Shade { get; private set; } = new(255, 255, 255);
    /// <summary>How bright it is, 0..1.</summary>
    public double Light { get; private set; }
    /// <summary>The colours at its upper and its lower edge.</summary>
    public Color Top { get; private set; } = Color.Rgb(20, 33, 74);
    public Color Foot { get; private set; } = Color.Rgb(22, 26, 44);

    static (int Cell, int Columns, int Above) Size(int width, int floor)
    {
        // Blocks as big as those of the clips on a phone held upright; smaller ones where there is less height.
        int cell = Math.Max(1, Math.Min((int)Math.Round(width / 270.0), floor / 300));
        return (cell, (width + cell - 1) / cell, (floor + cell - 1) / cell);
    }

    /// <param name="floor">How far down the screen the ground line is at the lowest (pixels).</param>
    public Harbour(int width, int floor)
    {
        (Cell, int columns, int above) = Size(width, floor);
        _town = new Town(columns, above);
        _pics = [Pixels.New(_town.Columns, _town.Rows), Pixels.New(_town.Columns, _town.Rows)];
    }

    /// <summary>Call before each picture of the screen. True = there is a new one of the town.</summary>
    public bool Beat(double now, DateTime clock, TownWeather weather)
    {
        bool fresh = false;
        if (_work is { IsCompleted: true } done)
        {
            _work = null;
            if (done.Exception is { } e) { Android.Util.Log.Warn("Mewander", e.InnerException?.Message ?? e.Message); _next = now + 5; return false; }
            _shown ^= 1;
            Pic = _pics[_shown];
            (Shade, Light, Top, Foot) = _made;
            fresh = true;
        }
        if (_work is null && (now >= _next || now < _next - 6))
        {
            _next = now + .1;
            var to = _pics[_shown ^ 1];
            _work = Task.Run(() => Paint(to, now, clock, weather));
        }
        return fresh;
    }

    void Paint(Bitmap to, double now, DateTime clock, TownWeather weather)
    {
        double hour = clock.TimeOfDay.TotalHours;
        // The light changes fast only while the sun rises and sets.
        if (double.IsNaN(_hour) || weather != _weather || Math.Abs(hour - _hour) > (hour is > 5 and < 7.5 or > 17 and < 19.6 ? .02 : .1))
        {
            _town.Moon = Town.MoonAt(clock.ToUniversalTime());
            _town.Set(hour, weather);
            (_hour, _weather) = (hour, weather);
        }
        _town.Step(now);
        var px = _town.Pixels;
        Pixels.Copy(px, _town.Columns, _town.Rows, 0, 0, to);
        long sum = 0; int n = 0;
        for (int i = 0; i < px.Length; i += 41, n++) { uint p = px[i]; sum += (p >> 16 & 255) * 30 + (p >> 8 & 255) * 59 + (p & 255) * 11; }
        uint foot = px[^1];
        for (int i = px.Length - _town.Columns; i < px.Length; i++) if ((px[i] >> 8 & 255) < (foot >> 8 & 255)) foot = px[i];
        _made = (_town.Shade, sum / 25500.0 / n, new Color((int)px[0]), new Color((int)foot));
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true; Pic = null;
        void Free() { foreach (var b in _pics) { b.Recycle(); b.Dispose(); } }
        if (_work is { IsCompleted: false } w) w.ContinueWith(_ => Free()); else Free();
    }

    /// <summary>A small picture of all of it as it is on a screen of this shape now.</summary>
    public static Bitmap Whole(int w, int h, DateTime clock, TownWeather weather)
    {
        int high = 270 * h / w;
        var town = new Town(270, Math.Max(300, high - Town.Under));
        town.Moon = Town.MoonAt(clock.ToUniversalTime());
        town.Set(clock.TimeOfDay.TotalHours, weather);
        town.Step(30);
        using var all = Pixels.New(270, high);
        Pixels.Copy(town.Pixels, town.Columns, town.Rows, 0, town.Rows - high, all);
        return Bitmap.CreateScaledBitmap(all, w, h, true)!;
    }

    /// <summary>A small picture of the place as it is now, <paramref name="blocks"/> wide, for the page where one chooses.</summary>
    public static Bitmap Sample(int w, int h, DateTime clock, TownWeather weather, int blocks = 100)
    {
        var town = new Town(270, 300);
        town.Moon = Town.MoonAt(clock.ToUniversalTime());
        town.Set(clock.TimeOfDay.TotalHours, weather);
        town.Step(30);
        int high = blocks * h / w;
        using var part = Pixels.New(blocks, high);
        Pixels.Copy(town.Pixels, town.Columns, town.Rows, 150, town.Ground - 90 - high, part);
        return Bitmap.CreateScaledBitmap(part, w, h, false)!;
    }
}
