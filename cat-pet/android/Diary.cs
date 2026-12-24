using System.Text;
using Android.Content;
using Android.OS;
using Android.Util;
using CatPet.Engine;

namespace Mewander;

/// <summary>
/// What the phone has told the wallpaper lately: fingers on the home screen, when it was seen, and how the pictures came along. Every maker's
/// home screen is a little different, and it can only be seen on the phone itself why the snow does not keep up with the icons there. The user
/// can copy this from the settings. It holds numbers only, nothing of a locked phone, and goes nowhere by itself.
/// </summary>
static class Diary
{
    static readonly (double At, string What, float A, float B, float C)[] _lines = new (double, string, float, float, float)[1500];
    static int _next;

    public static void Note(string what, double a = double.NaN, double b = double.NaN, double c = double.NaN)
    {
        _lines[_next++ % _lines.Length] = (Launcher.Now, what, (float)a, (float)b, (float)c);
        if (Check.Tells) Log.Debug("Mewander", Line(_lines[(_next - 1) % _lines.Length], 0));
    }

    /// <summary>Pictures of the wallpaper while the pages move: how many, the longest wait for one, and the longest it took to draw one.</summary>
    static int _pictures;
    static double _last, _wait, _work, _first;

    /// <summary>A picture was drawn while the pages move; <paramref name="ms"/> = how long that took.</summary>
    public static void Picture(double ms)
    {
        double now = Launcher.Now;
        if (_pictures == 0) (_first, _wait, _work) = (now, 0, 0); else _wait = Math.Max(_wait, now - _last);
        _last = now; _work = Math.Max(_work, ms); _pictures++;
    }

    /// <summary>The pages stand still again.</summary>
    public static void Rest()
    {
        if (_pictures > 1) Note("drawn", _pictures / Math.Max(.001, _last - _first), _wait * 1000, _work);
        _pictures = 0;
    }

    public static bool Any => _next > 0;

    public static string Text(Context c)
    {
        var s = new StringBuilder();
        var m = c.Resources!.DisplayMetrics!;
        s.Append(FormattableString.Invariant($"Mewander {c.PackageManager!.GetPackageInfo(c.PackageName!, 0)!.VersionName}, {Build.Manufacturer} {Build.Model}, Android {(int)Build.VERSION.SdkInt}, {m.WidthPixels / m.Density:0}x{m.HeightPixels / m.Density:0} dp x{m.Density:0.##}, page {Launcher.Page}\n"));
        double t0 = 0;
        for (int i = Math.Max(0, _next - _lines.Length); i < _next; i++)
        {
            var l = _lines[i % _lines.Length];
            if (t0 == 0) t0 = l.At;
            s.Append(Line(l, t0)).Append('\n');
        }
        return s.ToString();
    }

    static string Line((double At, string What, float A, float B, float C) l, double t0)
    {
        static string N(float v) => float.IsNaN(v) ? "" : FormattableString.Invariant($" {Math.Round(v, Math.Abs(v) < 10 ? 2 : 0)}");
        return FormattableString.Invariant($"{l.At - t0:0.000} {l.What}") + N(l.A) + N(l.B) + N(l.C);
    }
}
