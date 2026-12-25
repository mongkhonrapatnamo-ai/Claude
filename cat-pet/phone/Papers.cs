using Android.App;
using Android.Content;

namespace Mewander;

/// <summary>Which live wallpaper the phone has, and the system's page to set one. There can be only one for a screen at a time.</summary>
static class Papers
{
    /// <summary>Opens the system's page with the wallpaper of this app, ready to be set. Only the user can do that.</summary>
    public static bool Offer(Activity from, string service)
    {
        var ours = new Intent(WallpaperManager.ActionChangeLiveWallpaper).PutExtra(WallpaperManager.ExtraLiveWallpaperComponent, new ComponentName(from, service));
        foreach (var i in new[] { ours, new Intent(WallpaperManager.ActionLiveWallpaperChooser) })
            try { from.StartActivity(i); return true; }
            catch (ActivityNotFoundException) { }
        return false;
    }

    /// <summary>Whether that of an app is on the home screen, and on the lock screen, now. From Android 14 on each may have its own.</summary>
    public static (bool Home, bool Lock) IsSet(Context c, string package)
    {
        try
        {
            var wm = WallpaperManager.GetInstance(c);
            if (!OperatingSystem.IsAndroidVersionAtLeast(34)) return wm?.WallpaperInfo?.PackageName == package ? (true, true) : (false, false);
            bool home = wm?.GetWallpaperInfo(WallpaperManagerFlags.System)?.PackageName == package;
            // Without one of its own the lock screen shows that of the home screen.
            return (home, wm?.GetWallpaperId(WallpaperManagerFlags.Lock) is < 0 ? home : wm?.GetWallpaperInfo(WallpaperManagerFlags.Lock)?.PackageName == package);
        }
        catch (Java.Lang.Exception) { return (false, false); }
    }
}
