using Android.Content;
using Android.Content.PM;
using Android.Database;
using Android.OS;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>A door between the apps of this family. Only an app that is signed with the same key gets in; for all others there is nothing here.</summary>
public abstract class Room : ContentProvider
{
    protected void Ours()
    {
        int who = Binder.CallingUid;
        // 0 = signed with the same key.
        if (who != Process.MyUid() && (Context?.PackageManager is not { } pm || (int)pm.CheckSignatures(who, Process.MyUid()) != 0)) throw new Java.Lang.SecurityException("not for this app");
    }

    public override bool OnCreate() => true;
    public override string? GetType(Uri uri) => null;
    public override ICursor? Query(Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder) => null;
    public override Uri? Insert(Uri uri, ContentValues? values) => null;
    public override int Delete(Uri uri, string? selection, string[]? selectionArgs) => 0;
    public override int Update(Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;
}

/// <summary>What the two apps call each other by.</summary>
static class Family
{
    /// <summary>The app for wallpapers, and its room: <c>call "library"</c> gives what is chosen, and each file can be opened by its name.</summary>
    public const string Walls = "app.mewander.walls", WallsRoom = "app.mewander.walls.library";
    /// <summary>The cats, and their room: <c>call "state"</c> tells whether its wallpaper is there and what is in it, <c>call "walls"</c> puts the pictures of the other app into it.</summary>
    public const string Cats = "app.mewander.cat", CatsRoom = "app.mewander.cat.room";

    /// <summary>The app that saves clips and pictures from links. Only that one uses the internet. It is asked with this action and gives back what came.</summary>
    public const string Saver = "app.mewander.saver", FromLink = "app.mewander.saver.GET";

    public static Uri Chosen { get; } = Uri.Parse($"content://{WallsRoom}/chosen")!;

    /// <summary>
    /// Asks the other app. Null = it is not there, or does not answer. May take a while. It is asked as one that may go at any time ("unstable"):
    /// otherwise, when the phone ends or updates that app, it ends this one along with it, and with it the wallpaper.
    /// </summary>
    public static Bundle? Call(Context c, string room, string what, string? more = null)
    {
        ContentProviderClient? door = null;
        try { door = c.ContentResolver!.AcquireUnstableContentProviderClient(room); return door?.Call(what, more, null); }
        catch (Java.Lang.Throwable) { return null; }
        finally { door?.Close(); }
    }

    /// <summary>One of the files of the app for wallpapers, open without hanging on that app, for the same reason. Null = it is not one of those.</summary>
    public static ParcelFileDescriptor? Open(Context c, Uri file)
    {
        if (file.Scheme != ContentResolver.SchemeContent || file.Authority != WallsRoom) return null;
        var door = c.ContentResolver!.AcquireUnstableContentProviderClient(WallsRoom) ?? throw new Java.IO.FileNotFoundException(WallsRoom);
        try { return door.OpenFile(file, "r"); }
        finally { door.Close(); }
    }

    public static bool IsThere(Context c, string package)
    {
        try { return c.PackageManager!.GetApplicationInfo(package, 0) is { Enabled: true }; }
        catch (PackageManager.NameNotFoundException) { return false; }
    }
}
