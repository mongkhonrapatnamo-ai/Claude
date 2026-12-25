using Android.Content;
using CatPet.Engine;
using Uri = Android.Net.Uri;

namespace Mewander;

/// <summary>What the page, the wallpaper and the door to the cats share: the library, as it is kept on the phone.</summary>
static class Walls
{
    static Library? _library;
    static Context? _ctx;

    static ISharedPreferences Kept(Context c) => (c.ApplicationContext ?? c).GetSharedPreferences("walls", FileCreationMode.Private)!;

    /// <summary>What is chosen changed, or something was added. Raised on the main thread.</summary>
    public static event Action? Changed;

    public static Library Of(Context c)
    {
        if (_library is { } l) return l;
        _ctx = c.ApplicationContext ?? c;
        Lang.Code = Kept(c).GetString("language", "en") == "th" ? "th" : "en";
        _library = l = Library.Read(Kept(c).GetString("library", null));
        l.Mend(gone: s => !Pictures.Has(c, s));                 // e.g. on a new phone: the settings come along, the pictures do not
        return l;
    }

    /// <summary>As it was saved last, for other threads.</summary>
    public static string Written(Context c) => Kept(c).GetString("library", null) ?? new Library().Write().ToJsonString();

    public static void Save(Context c)
    {
        Kept(c).Edit()!.PutString("library", Of(c).Write().ToJsonString())!.Apply();
        Changed?.Invoke();
        try { c.ContentResolver!.NotifyChange(Family.Chosen, null); } catch (Java.Lang.Throwable) { }
    }

    /// <summary>
    /// The screen went off. When it comes on again there may be another picture. The home screen and the lock screen may each have a wallpaper
    /// that hears of it; it counts once.
    /// </summary>
    public static void Slept(Context c)
    {
        if (Behind.Now - _slept < 2 || Of(c) is not { Turn: PictureTurn.Wake } l) return;
        _slept = Behind.Now; l.Wakes++;
        Save(c);
    }
    static double _slept;

    public static void Speak(Context c, string code) { Lang.Code = code; Kept(c).Edit()!.PutString("language", code)!.Apply(); }

    // ------------------------------------------------------------------ new ones

    /// <summary>How many of those being added are done, and of how many. Null = nothing is being added.</summary>
    public static (int Done, int Of)? Adding { get; private set; }

    /// <summary>Takes pictures and clips into the library, one after the other. Those that cannot be opened are left out.</summary>
    public static async Task<(List<Shot> New, Pictures.Trouble Why)> Add(Context c, IReadOnlyList<Uri> from)
    {
        var l = Of(c);
        var added = new List<Shot>();
        var why = Pictures.Trouble.None;
        int before = Adding?.Done ?? 0;
        Adding = (before, (Adding?.Of ?? 0) + from.Count);
        Changed?.Invoke();
        try
        {
            foreach (var uri in from)
            {
                if (l.Shots.Count >= Library.Most) { why = Pictures.Trouble.NoRoom; break; }
                var (shot, trouble) = await Task.Run(() => Pictures.Keep(c, uri));
                if (shot is not null) { l.Add(shot); added.Add(shot); } else why = trouble;
                Adding = Adding is var (done, of) ? (done + 1, of) : null;
                Save(c);
            }
        }
        finally { Adding = null; Changed?.Invoke(); }
        return (added, why);
    }

    public static string Say(Pictures.Trouble why) => why == Pictures.Trouble.NoRoom
        ? Lang.T("There is not enough room on the phone, or the library is full", "ที่ว่างในเครื่องไม่พอ หรือคลังเต็มแล้ว")
        : Lang.T("This file cannot be opened", "เปิดไฟล์นี้ไม่ได้");

    // ------------------------------------------------------------------ who shows it

    /// <summary>Who shows the library on the home screen now: nobody yet, this app, the cats with their snow in front, or the cats with something else behind them.</summary>
    public enum Shown { No, Here, Cats, CatsOther }

    /// <summary>May take a while: asks the other app. With the cats, also how often the screen came on, which is counted there then.</summary>
    public static (Shown By, long Wakes) By(Context c)
    {
        if (Papers.IsSet(c, Family.Walls).Home) return (Shown.Here, -1);
        if (!Papers.IsSet(c, Family.Cats).Home) return (Shown.No, -1);
        // That app may have to be started first. When it does not answer in time it is asked once more.
        var said = Family.Call(c, Family.CatsRoom, "state") ?? Family.Call(c, Family.CatsRoom, "state");
        if (said?.GetBoolean("walls") != true) return (Shown.CatsOther, -1);
        return (Shown.Cats, said.GetLong("since", 0) == Of(c).Since.Ticks ? said.GetLong("wakes", -1) : -1);
    }

    /// <summary>What the wallpaper of this app asks.</summary>
    public sealed class Sights(Context c) : ISights
    {
        public (string Kind, Shot? Shot) Behind(bool locked) => Of(c).Behind(locked, DateTime.Now);
        // No snow of its own here, so snow only when the user wants it.
        public TownWeather Weather => Of(c).Weather ?? Town.WeatherAt(DateTime.Now, snow: DateTime.Now.Month is 12 or 1);
        public Uri Find(Shot shot, bool still) => Where(c, shot, still);
    }

    public static Uri Where(Context c, Shot shot, bool still = true) => Uri.FromFile(new Java.IO.File(Pictures.File(c, Pictures.Name(shot, still))))!;
}

/// <summary>The door for the cats: what is chosen, and the files.</summary>
[ContentProvider([Family.WallsRoom], Name = "app.mewander.walls.LibraryRoom", Exported = true)]
public sealed class LibraryRoom : Room
{
    public override Android.OS.Bundle? Call(string method, string? arg, Android.OS.Bundle? extras)
    {
        Ours();
        if (method != "library") return null;
        var b = new Android.OS.Bundle();
        b.PutString("library", Walls.Written(Context!));
        return b;
    }

    public override Android.OS.ParcelFileDescriptor? OpenFile(Uri uri, string mode)
    {
        Ours();
        string name = uri.LastPathSegment ?? "", id = name.EndsWith(Pictures.Still) ? name[..^Pictures.Still.Length] : name;
        if (mode != "r" || id.Length is 0 or > 40 || !id.All(char.IsAsciiLetterOrDigit)) throw new Java.IO.FileNotFoundException("no such picture");
        return Android.OS.ParcelFileDescriptor.Open(new Java.IO.File(Pictures.File(Context!, name)), Android.OS.ParcelFileMode.ReadOnly);
    }
}
