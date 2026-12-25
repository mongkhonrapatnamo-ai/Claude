using Android.Content;
using Android.Database;
using Android.Graphics;
using Android.OS;
using CatPet.Engine;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>
/// The library of the app for wallpapers (../walls), as far as the wallpaper of the cats needs it: what is chosen there, so that it can be
/// behind the cats and the snow. The files stay with that app and are opened there.
/// </summary>
static class Far
{
    static Library? _library;
    static Observer? _observer;
    static bool _asking;

    public static bool IsThere(Context c) => Family.IsThere(c, Family.Walls);

    static ISharedPreferences Kept(Context c) => (c.ApplicationContext ?? c).GetSharedPreferences("far", FileCreationMode.Private)!;

    /// <summary>What is chosen there, as far as it is known. Asks for it the first time.</summary>
    public static Library Library(Context c)
    {
        if (_library is { } l) return l;
        _library = CatPet.Engine.Library.Read(Kept(c).GetString("library", null));
        // How often the screen came on since then is counted here.
        if (Kept(c).GetLong("since", 0) == _library.Since.Ticks) _library.Wakes = Kept(c).GetLong("wakes", 0);
        Ask(c);
        return _library;
    }

    /// <summary>The screen went off once more.</summary>
    public static void Slept(Context c)
    {
        var l = Library(c);
        l.Wakes++;
        Kept(c).Edit()!.PutLong("since", l.Since.Ticks)!.PutLong("wakes", l.Wakes)!.Apply();
    }

    /// <summary>How often it went off since the picture was chosen, and when that was. For any thread.</summary>
    public static (long Wakes, long Since) SavedWakes(Context c) => (Kept(c).GetLong("wakes", 0), Kept(c).GetLong("since", 0));

    /// <summary>Asks the other app, on another thread: it may have to be started for that. From then on it says when something changes.</summary>
    public static void Ask(Context c)
    {
        c = c.ApplicationContext ?? c;
        if (_asking || !IsThere(c)) return;
        _asking = true;
        var main = new Handler(Looper.MainLooper!);
        if (_observer is null)
        {
            var o = new Observer(main, c);
            try { c.ContentResolver!.RegisterContentObserver(Family.Chosen, false, o); _observer = o; } catch (Java.Lang.Throwable e) { Android.Util.Log.Warn("Mewander", e.Message ?? ""); }
        }
        Task.Run(() =>
        {
            string? now = Family.Call(c, Family.WallsRoom, "library")?.GetString("library");
            main.Post(() =>
            {
                _asking = false;
                if (now is null) return;
                var was = _library;
                _library = CatPet.Engine.Library.Read(now);
                if (was is not null && was.Since == _library.Since) _library.Wakes = Math.Max(_library.Wakes, was.Wakes);
                Kept(c).Edit()!.PutString("library", now)!.Apply();
                Changed?.Invoke();
            });
        });
    }

    /// <summary>Something else is chosen there. Raised on the main thread.</summary>
    public static event Action? Changed;

    sealed class Observer(Handler main, Context c) : ContentObserver(main) { public override void OnChange(bool selfChange) => Ask(c); }

    public static Uri Find(Shot shot, bool still) => Uri.Parse($"content://{Family.WallsRoom}/{Pictures.Name(shot, still)}")!;
}

/// <summary>The door for the app for wallpapers: whether its library is what is behind the cats, and the wish that it should be.</summary>
[ContentProvider([Family.CatsRoom], Name = "app.mewander.cat.CatRoom", Exported = true)]
public sealed class CatRoom : Room
{
    public override Bundle? Call(string method, string? arg, Bundle? extras)
    {
        Ours();
        if (method is not ("state" or "walls") || Context is not { } c) return null;
        // The main thread may be busy for a while when this app has only just been started for this. Nobody is kept waiting for that.
        if (method == "walls")
        {
            _coming = true;
            new Handler(Looper.MainLooper!).Post(() => { Home.Options(c).Back = Options.Walls; Home.Save(c); Far.Ask(c); _coming = false; });
        }
        var b = new Bundle();
        b.PutBoolean("walls", _coming || Options.SavedBack(c) == Options.Walls);
        var (wakes, since) = Far.SavedWakes(c);
        b.PutLong("wakes", wakes); b.PutLong("since", since);
        return b;
    }
    /// <summary>The wish is known, but not saved yet.</summary>
    static volatile bool _coming;
}

/// <summary>What is behind the cats and the snow, as the user has chosen it here or in the app for wallpapers.</summary>
sealed class CatSights(Context c, Options o) : ISights
{
    public (string Kind, Shot? Shot) Behind(bool locked) => o.Back switch
    {
        Options.Town => (Library.Town, null),
        Options.Own when OwnPicture.Shot(c) is { } own => ("", own),
        Options.Walls => Far.Library(c).Behind(locked, DateTime.Now),
        _ => (Library.Winter, null),
    };

    public TownWeather Weather => o.Back == Options.Walls ? Far.Library(c).Weather ?? o.WeatherNow : o.WeatherNow;

    public Uri Find(Shot shot, bool still) => shot.Id.StartsWith(OwnPicture.Mark) ? Uri.FromFile(new Java.IO.File(OwnPicture.File(c)))! : Far.Find(shot, still);

    /// <summary>
    /// The screen went off. When it comes on again there may be another picture. The home screen and the lock screen may each have a wallpaper
    /// that hears of it; it counts once.
    /// </summary>
    public void Slept()
    {
        if (Mewander.Behind.Now - _slept < 2 || o.Back != Options.Walls || Far.Library(c).Turn != PictureTurn.Wake) return;
        _slept = Mewander.Behind.Now;
        Far.Slept(c);
    }
    static double _slept;
}

/// <summary>The one picture of the user's own that this app keeps itself.</summary>
static class OwnPicture
{
    public static string File(Context c) => System.IO.Path.Combine((c.ApplicationContext ?? c).FilesDir!.AbsolutePath, "backdrop.jpg");

    public const string Mark = "own";
    static readonly object _one = new();
    static Shot? _shot;
    static bool _looked;

    /// <summary>Null = there is none. Another one has another name, so that the wallpaper knows.</summary>
    public static Shot? Shot(Context c)
    {
        lock (_one)
        {
            if (!_looked) { _looked = true; _shot = System.IO.File.Exists(File(c)) ? new Shot(Mark + System.IO.File.GetLastWriteTimeUtc(File(c)).Ticks.ToString("x")) : null; }
            return _shot;
        }
    }

    /// <summary>Keeps a picture, cut to the shape of the screen. False = it cannot be read.</summary>
    public static bool Take(Context c, Uri from, int width, int height)
    {
        if (Pictures.Cut(c, from, new Shot("new"), width, height) is not { } pic) return false;
        try
        {
            using (var file = System.IO.File.Create(File(c) + ".new")) pic.Compress(Bitmap.CompressFormat.Jpeg!, 95, file);
            System.IO.File.Move(File(c) + ".new", File(c), overwrite: true);
            lock (_one) _looked = false;
            return true;
        }
        catch (System.IO.IOException) { return false; }
        finally { pic.Recycle(); }
    }
}
