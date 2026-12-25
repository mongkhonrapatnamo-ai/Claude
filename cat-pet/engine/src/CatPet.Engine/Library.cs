using System.Text.Json;
using System.Text.Json.Nodes;

namespace CatPet.Engine;

public enum ShotKind { Still, Moving, Clip }

/// <summary>One of the user's own pictures or clips for the wallpaper, and which part of it is to be seen.</summary>
public sealed class Shot(string id)
{
    public const double Closest = 6;
    public string Id => id;
    public ShotKind Kind;
    /// <summary>The place of the picture in the middle of the screen (0..1 across and down), and how close it is (1 = as much as fits).</summary>
    public double X = .5, Y = .5, Zoom = 1;
    /// <summary>The time of the day it is for, when the pictures follow the day (<see cref="Album.TimeOf"/>).</summary>
    public int Time = 1;
    /// <summary>How long a clip runs, in seconds.</summary>
    public double Length;

    /// <summary>Changes with everything that makes it look different.</summary>
    public string Key => FormattableString.Invariant($"{id}:{X:0.0000}:{Y:0.0000}:{Zoom:0.000}");

    public Shot Copy() => (Shot)MemberwiseClone();

    public JsonObject Write() => new()
    {
        ["id"] = id, ["kind"] = Kind.ToString(), ["x"] = Math.Round(X, 4), ["y"] = Math.Round(Y, 4), ["zoom"] = Math.Round(Zoom, 3), ["time"] = Time, ["length"] = Math.Round(Length, 1),
    };

    /// <summary>Null = it is not one. Whatever is odd in it becomes what it usually is.</summary>
    public static Shot? Read(JsonNode? from)
    {
        if (from is not JsonObject j || Text(j, "id") is not { Length: > 0 and <= 40 } id || !id.All(char.IsAsciiLetterOrDigit)) return null;
        double D(string k, double d, double lo, double hi) => j[k] is JsonValue v && v.TryGetValue(out double x) && double.IsFinite(x) ? Math.Clamp(x, lo, hi) : d;
        return new Shot(id)
        {
            Kind = Enum.TryParse(Text(j, "kind"), out ShotKind kind) && Enum.IsDefined(kind) ? kind : ShotKind.Still,
            X = D("x", .5, 0, 1), Y = D("y", .5, 0, 1), Zoom = D("zoom", 1, 1, Closest), Time = (int)D("time", 1, 0, 3), Length = D("length", 0, 0, 1e5),
        };
    }

    internal static string Text(JsonObject j, string k) => j[k] is JsonValue v && v.TryGetValue(out string? text) && text is not null ? text : "";
}

/// <summary>
/// The user's own pictures and clips, which of them are to be seen on the home screen and on the lock screen, and whether they take turns.
/// </summary>
public sealed class Library
{
    public const string Winter = "winter", Town = "town";
    public const int Most = 200;
    public enum Where { Both, Home, Lock }

    /// <summary>
    /// What is behind the icons, and on the lock screen ("" = the same): one of our own scenes (the winter night, or the harbour town in the
    /// light of the hour), or one of <see cref="Shots"/> by its <see cref="Shot.Id"/>.
    /// </summary>
    public string Back = Town, LockBack = "";
    public readonly List<Shot> Shots = [];
    public PictureTurn Turn;
    /// <summary>When the user chose what is to be seen, and how often the screen has gone off since. The turns are counted from there.</summary>
    public DateTime Since;
    public long Wakes;
    /// <summary>The weather in the harbour town; null = by season.</summary>
    public TownWeather? Weather;

    /// <summary>What is to be seen now. Kind is one of our own scenes, or "" with a shot.</summary>
    public (string Kind, Shot? Shot) Behind(bool locked, DateTime now)
    {
        string b = locked && LockBack != "" ? LockBack : Back;
        int at = b is Winter or Town ? -1 : Shots.FindIndex(s => s.Id == b);
        if (at < 0) return (b == Town ? Town : Winter, null);
        // The lock screen takes part in the turns unless it has a picture of its own.
        if (Turn != PictureTurn.Never && (!locked || LockBack == "")) at = Album.Pick(Turn, [.. Shots.Select(s => s.Time)], at, Since, Wakes, now);
        return ("", Shots[at]);
    }

    /// <summary>The user has chosen what is to be seen. The screen they do not speak of stays as it is.</summary>
    public void Use(string back, Where where, DateTime now)
    {
        if (where == Where.Lock) { LockBack = back == Back && Turn == PictureTurn.Never ? "" : back; return; }
        if (where == Where.Both) LockBack = "";
        else if (LockBack == "" && back != Back) LockBack = Back;
        if (LockBack == back && Turn == PictureTurn.Never) LockBack = "";
        (Back, Since, Wakes) = (back, now, 0);
    }

    /// <summary>
    /// The user wants to see this one now, not only to choose it. When the hours of the day choose, it becomes one of this time of the day. Those of
    /// the same time have a day each, by their order, so it also gets the place whose day it is.
    /// </summary>
    public void Show(Shot shot, Where where, DateTime now)
    {
        Use(shot.Id, where, now);
        if (Turn != PictureTurn.Times || where == Where.Lock || Behind(false, now).Shot == shot) return;
        shot.Time = Album.TimeOf(now);
        Shots.Remove(shot);
        for (int at = Shots.Count; at >= 0; at--)
        {
            Shots.Insert(at, shot);
            if (at == 0 || Behind(false, now).Shot == shot) return;
            Shots.RemoveAt(at);
        }
    }

    /// <summary>A new one, with the time of the day it is for until the user says otherwise.</summary>
    public void Add(Shot shot)
    {
        Shots.Add(shot);
        shot.Time = Album.Usual(Shots.Count)[^1];
    }

    /// <summary>Takes one out, wherever it was used. What stood next to it takes its place.</summary>
    public void Drop(Shot shot, DateTime now)
    {
        int at = Shots.IndexOf(shot);
        if (at < 0) return;
        Shots.RemoveAt(at);
        if (LockBack == shot.Id) LockBack = "";
        if (Back == shot.Id) (Back, Since, Wakes) = (Shots.Count > 0 ? Shots[Math.Min(at, Shots.Count - 1)].Id : Town, now, 0);
        if (LockBack == Back) LockBack = "";
        if (Shots.Count < 2) Turn = PictureTurn.Never;
    }

    /// <summary>Changes when they begin to take turns, or no longer do.</summary>
    public void Take(PictureTurn turn, DateTime now)
    {
        if (turn == PictureTurn.Times && Turn != turn) { var usual = Album.Usual(Shots.Count); for (int i = 0; i < usual.Length; i++) Shots[i].Time = usual[i]; }
        (Turn, Since, Wakes) = (turn, now, 0);
    }

    public JsonObject Write() => new()
    {
        ["back"] = Back, ["lockBack"] = LockBack, ["turn"] = Turn.ToString(), ["since"] = Since.Ticks, ["wakes"] = Wakes, ["weather"] = Weather?.ToString(),
        ["shots"] = new JsonArray([.. Shots.Select(s => s.Write())]),
    };

    /// <summary>Whatever is odd or missing becomes what it usually is.</summary>
    public static Library Read(string? json)
    {
        var o = new Library();
        JsonObject? j = null;
        try { j = json is null ? null : JsonNode.Parse(json) as JsonObject; } catch (JsonException) { }
        if (j is null) return o;
        if (j["shots"] is JsonArray shots) o.Shots.AddRange(shots.Select(Shot.Read).OfType<Shot>().DistinctBy(s => s.Id).Take(Most));
        o.Back = Shot.Text(j, "back"); o.LockBack = Shot.Text(j, "lockBack");
        o.Turn = Enum.TryParse(Shot.Text(j, "turn"), out PictureTurn turn) && Enum.IsDefined(turn) ? turn : PictureTurn.Never;
        o.Weather = Enum.TryParse(Shot.Text(j, "weather"), out TownWeather w) && Enum.IsDefined(w) ? w : null;
        if (j["since"] is JsonValue since && since.TryGetValue(out long ticks) && ticks > 0 && ticks < DateTime.MaxValue.Ticks) o.Since = new DateTime(ticks);
        if (j["wakes"] is JsonValue wakes && wakes.TryGetValue(out long often)) o.Wakes = Math.Max(0, often);
        o.Mend();
        return o;
    }

    /// <summary>Forgets those for which <paramref name="gone"/> is true, and what is chosen but not there.</summary>
    public void Mend(Predicate<Shot>? gone = null)
    {
        if (gone is not null) Shots.RemoveAll(gone);
        bool Known(string b) => b is Winter or Town || Shots.Any(s => s.Id == b);
        if (!Known(Back)) Back = Town;
        if (LockBack != "" && !Known(LockBack)) LockBack = "";
        if (Shots.Count < 2) Turn = PictureTurn.Never;
    }
}
