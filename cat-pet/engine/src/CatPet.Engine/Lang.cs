namespace CatPet.Engine;

/// <summary>
/// Language of the engine's own text: state labels, ready-made names, speech bubbles, pack warnings and import notes.
/// English ("en") is the default and "th" gives Thai. The host sets <see cref="Code"/> once from its language setting;
/// text is looked up each time it is read, so a change shows at once.
/// </summary>
public static class Lang
{
    public const string En = "en", Th = "th";

    static string code = En;
    static readonly AsyncLocal<string?> scoped = new();

    /// <summary>"en" or "th". Any value that starts with "th" (such as "th-TH") means Thai; anything else means English.</summary>
    public static string Code
    {
        get => scoped.Value ?? Volatile.Read(ref code);
        set => Volatile.Write(ref code, Normalize(value));
    }

    public static bool IsThai => Code == Th;

    /// <summary>The English or the Thai text, whichever matches the current language.</summary>
    public static string T(string en, string th) => IsThai ? th : en;

    /// <summary>
    /// Switches the language for the current flow of work only, until disposed: other threads keep <see cref="Code"/>.
    /// Meant for tests and one-off exports.
    /// </summary>
    public static IDisposable Use(string language)
    {
        var before = scoped.Value;
        scoped.Value = Normalize(language);
        return new Restore(before);
    }

    static string Normalize(string? value) =>
        value is not null && value.Trim().StartsWith(Th, StringComparison.OrdinalIgnoreCase) ? Th : En;

    sealed class Restore(string? before) : IDisposable
    {
        public void Dispose() => scoped.Value = before;
    }
}
