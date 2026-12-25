using Android.Content;
using Android.Graphics;
using Android.Util;
using Android.Views;

namespace Mewander;

/// <summary>
/// For looking at the app on a phone one cannot see: with "adb shell setprop log.tag.Mewander VERBOSE" (before it starts) it writes what it
/// shows as pictures to Android/data/app.mewander.cat/files. Otherwise nothing here does anything.
/// </summary>
static class Check
{
    public static readonly bool On = Log.IsLoggable("Mewander", LogPriority.Verbose);
    /// <summary>With DEBUG instead of VERBOSE it only writes in the log what it does.</summary>
    public static readonly bool Tells = Log.IsLoggable("Mewander", LogPriority.Debug);

    /// <summary>For trying out: as on phones whose home screen does not tell where its pages are (<c>setprop log.tag.MewanderQuiet DEBUG</c>).</summary>
    public static bool Quiet => Log.IsLoggable("MewanderQuiet", LogPriority.Debug);

    public static void Save(View? v, string name)
    {
        if (On && v is { Width: > 0, Height: > 0 }) Save(v.Context!, name, v.Width, v.Height, v.Draw);
    }

    public static void Save(Context ctx, string name, int width, int height, Action<Canvas> draw)
    {
        if (!On || ctx.GetExternalFilesDir(null)?.AbsolutePath is not { } dir) return;
        using var b = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!);
        using (var c = new Canvas(b)) draw(c);
        try { using var f = System.IO.File.Create(System.IO.Path.Combine(dir, name + ".png")); b.Compress(Bitmap.CompressFormat.Png!, 100, f); }
        catch (System.IO.IOException) { }
        b.Recycle();
    }
}
