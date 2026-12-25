using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CatPet.Engine;

/// <summary>One animation of a sprite model: frames of one cell each, in order.</summary>
public sealed class SpriteAnimation
{
    public required string Name { get; init; }
    /// <summary>Premultiplied pixels, <see cref="ModelPack.CellW"/> × <see cref="ModelPack.CellH"/> each.</summary>
    public required FrameList Frames { get; init; }
    public double Fps { get; set; } = 8;
    public bool Loop { get; set; } = true;
    /// <summary>Optional per-frame times in milliseconds (same count as frames); overrides <see cref="Fps"/>.</summary>
    public double[]? Durations { get; set; }
    /// <summary>Distance in cell pixels the cat moves during one loop (walk and run), so feet do not slide.</summary>
    public double? Stride { get; set; }
    /// <summary>Per-frame shift in cell pixels, applied when drawing.</summary>
    public (int Dx, int Dy)[]? Offsets { get; set; }
    /// <summary>Optional per-frame head (x, y, angle) and neck (x, y) points for hats and scarves; one entry = all frames.</summary>
    public AttachPoint[]? Points { get; set; }
    /// <summary>In a climbing pose (<see cref="ModelPack.ClimbNames"/>): the column of the cell where the wall begins that the cat holds on to.</summary>
    public double? Wall { get; set; }
    /// <summary>In a pose that ends on top of something: the row of the cell with the edge the cat pulls itself up on.</summary>
    public double? Ledge { get; set; }
    /// <summary>Head spots found by <see cref="Outfit"/> when <see cref="Points"/> is empty, one per frame, filled on first use.</summary>
    internal Outfit.Spot?[]? Spots;

    public double LengthSeconds => Durations is { } d ? d.Sum() / 1000 : Frames.Count / Math.Max(.1, Fps);

    /// <summary>Frame index for <paramref name="t"/> seconds into the animation.</summary>
    public int FrameAt(double t)
    {
        int n = Frames.Count;
        if (n <= 1 || !double.IsFinite(t) || t < 0) return 0;
        if (Durations is { } d && d.Length == n)
        {
            double len = d.Sum() / 1000;
            if (len <= 0) return 0;
            double u = Loop ? t % len : Math.Min(t, len - 1e-9);
            for (int i = 0; i < n; i++) { u -= d[i] / 1000; if (u < 0) return i; }
            return n - 1;
        }
        long k = (long)Math.Floor(t * Math.Max(.1, Fps));
        return Loop ? (int)(k % n) : (int)Math.Min(n - 1, k);
    }

    /// <summary>Frame index for a position 0..1 through the animation.</summary>
    public int FrameAtPhase(double phase)
    {
        int n = Frames.Count;
        if (!double.IsFinite(phase)) return 0;
        phase -= Math.Floor(phase);
        return Math.Min(n - 1, (int)(phase * n));
    }
}

/// <summary>
/// Where the head and the neck are in a frame (cell pixels; degrees, clockwise). A head that looks up or back is turned more than the neck
/// under it: then the neck has an angle of its own.
/// </summary>
public readonly record struct AttachPoint(double HeadX, double HeadY, double HeadAngle, double NeckX, double NeckY, double? NeckAngle = null);

/// <summary>
/// A cat model: either a sprite model (frames from PNG sheets) or a shared look for the built-in drawn cat.
/// Format: cat-pet/MODEL-PACK.md. Loading never runs anything from the pack; only PNG, JSON, WAV and TXT files are accepted.
/// </summary>
public sealed partial class ModelPack
{
    public const int Format = 1;
    public const long MaxTotalBytes = 32L << 20;
    public const int MaxFiles = 200, MaxSheetSide = 4096, MaxFrames = 64, MaxSoundSeconds = 3;

    /// <summary>Animation names in the order the studio shows them.</summary>
    public static readonly string[] AnimationNames =
    [
        "idle", "walk", "run", "sit", "loaf", "sleep", "groom", "stretch", "yawn", "meow",
        "knead", "crouch", "jump", "bat", "eat", "lookup", "pet", "held",
    ];

    /// <summary>
    /// The climbing poses, which a pack may have besides those: up a wall seen from the side, holding on to it, over its edge, and the
    /// same seen from behind. A cat whose pack lacks them does not climb. Cats made in the studio do without them.
    /// </summary>
    public static readonly string[] ClimbNames = ["climb", "climbhold", "climbup", "climbback", "climbbackhold", "climbbackup"];

    /// <summary>Whether a pose may be in a pack at all.</summary>
    static bool IsPose(string name) => AnimationNames.Contains(name) || ClimbNames.Contains(name);

    /// <summary>What to show when a pack lacks an animation. Every chain ends at idle, which is the only required one.</summary>
    public static readonly IReadOnlyDictionary<string, string> Fallback = new Dictionary<string, string>
    {
        ["walk"] = "idle", ["run"] = "walk", ["sit"] = "idle", ["loaf"] = "sit", ["sleep"] = "loaf", ["groom"] = "sit",
        ["stretch"] = "idle", ["yawn"] = "sit", ["meow"] = "sit", ["knead"] = "loaf", ["crouch"] = "loaf",
        ["jump"] = "crouch", ["bat"] = "crouch", ["eat"] = "crouch", ["lookup"] = "sit", ["pet"] = "sit", ["held"] = "idle",
        ["climbhold"] = "climb", ["climbbackhold"] = "climbback",
    };

    /// <summary>Pose names for UI in the current <see cref="Lang"/>, keyed by animation name.</summary>
    public static IReadOnlyDictionary<string, string> PoseNames => Lang.IsThai ? ThaiNames : EnglishNames;

    public static readonly IReadOnlyDictionary<string, string> EnglishNames = new Dictionary<string, string>
    {
        ["idle"] = "Standing", ["walk"] = "Walk", ["run"] = "Run", ["sit"] = "Sit", ["loaf"] = "Loaf", ["sleep"] = "Sleep",
        ["groom"] = "Groom", ["stretch"] = "Stretch", ["yawn"] = "Yawn", ["meow"] = "Meow", ["knead"] = "Knead",
        ["crouch"] = "Crouch", ["jump"] = "Jump", ["bat"] = "Swat", ["eat"] = "Eat", ["lookup"] = "Look up",
        ["pet"] = "Being petted", ["held"] = "Being held",
        ["climb"] = "Climb", ["climbhold"] = "Hold on to a wall", ["climbup"] = "Pull up onto an edge",
        ["climbback"] = "Climb, from behind", ["climbbackhold"] = "Hold on, from behind", ["climbbackup"] = "Pull up, from behind",
    };

    public static readonly IReadOnlyDictionary<string, string> ThaiNames = new Dictionary<string, string>
    {
        ["idle"] = "ยืนเฉย ๆ", ["walk"] = "เดิน", ["run"] = "วิ่ง", ["sit"] = "นั่ง", ["loaf"] = "หมอบ", ["sleep"] = "นอนหลับ",
        ["groom"] = "เลียขน", ["stretch"] = "บิดขี้เกียจ", ["yawn"] = "หาว", ["meow"] = "ร้องเหมียว", ["knead"] = "นวดแป้ง",
        ["crouch"] = "ซุ่ม", ["jump"] = "กระโดด", ["bat"] = "ตะปบ", ["eat"] = "กินข้าว", ["lookup"] = "นั่งเงยหน้า",
        ["pet"] = "ถูกลูบ", ["held"] = "ถูกอุ้ม",
        ["climb"] = "ปีน", ["climbhold"] = "เกาะผนัง", ["climbup"] = "ดึงตัวขึ้นขอบ",
        ["climbback"] = "ปีน (เห็นหลัง)", ["climbbackhold"] = "เกาะ (เห็นหลัง)", ["climbbackup"] = "ดึงตัวขึ้น (เห็นหลัง)",
    };

    /// <summary>Recolour targets: the coat colours have four toon shades (+1 light, 0 base, -1 shade, -2 deep).</summary>
    public static readonly string[] Slots =
    [
        "base+1", "base", "base-1", "base-2", "second+1", "second", "second-1", "second-2",
        "white+1", "white", "white-1", "white-2", "eye", "eye2", "nose", "collar", "acc", "outline", "earin", "earinfar",
    ];

    public static readonly string[] SoundNames = ["meow", "purr"];

    public string Id { get; set; } = "my-cat";
    public string Name { get; set; } = Lang.T("My cat", "แมวของฉัน");
    /// <summary>Optional Thai name ("name_th" in pack.json); <see cref="DisplayName"/> shows it when the language is Thai.</summary>
    public string NameTh { get; set; } = "";
    /// <summary>The name to show: <see cref="NameTh"/> when the language is Thai and it is set, otherwise <see cref="Name"/>.</summary>
    public string DisplayName => Lang.IsThai && NameTh.Length > 0 ? NameTh : Name;
    public string Author { get; set; } = "";
    public string License { get; set; } = "";
    /// <summary>"sprite" (frames) or "builtin" (a look for the drawn cat, in <see cref="Profile"/>).</summary>
    public string Kind { get; set; } = "sprite";
    /// <summary>Detail multiplier: a cell is 96·Scale × 80·Scale pixels (1 for pixel art, up to 4).</summary>
    public int Scale { get; private set; } = 1;
    public int CellW => Raster.ArtW * Scale;
    public int CellH => Raster.ArtH * Scale;
    /// <summary>The pixel in a cell where the paws touch the ground.</summary>
    public int AnchorX { get; set; } = Raster.ArtOx;
    public int AnchorY { get; set; } = Raster.ArtOy;
    /// <summary>False = crisp pixel art (scaled in whole blocks), true = smooth drawing.</summary>
    public bool Smooth { get; set; }
    /// <summary>+1 when the frames face right, -1 when they face left.</summary>
    public int Faces { get; set; } = 1;
    /// <summary>
    /// Screen size of one art pixel in DIPs at cat size 1 (the built-in cat uses 3). A pack drawn bigger than the
    /// built-in cat uses a smaller value so it appears about the same size; crisp packs round it to whole pixels.
    /// </summary>
    public double PixelSize { get; set; } = 3;
    public Dictionary<string, SpriteAnimation> Animations { get; } = [];
    /// <summary>Colour in the frames (0xRRGGBB) → slot name from <see cref="Slots"/>.</summary>
    public Dictionary<uint, string> Recolor { get; } = [];

    /// <summary>How <see cref="RecolorMode"/> may be set.</summary>
    public static readonly string[] RecolorModes = ["slot", "shade"];

    /// <summary>
    /// "slot": each listed colour becomes its slot's flat colour (packs made from the drawn cat). "shade": each listed colour
    /// keeps its own shading and moves along with its group (base, second, white, eye, nose, collar, outline, ...), so a pack
    /// drawn by an AI with many shades can still take any coat colour. The shade suffix (+1, -1, -2) is ignored in this mode.
    /// </summary>
    public string RecolorMode { get; set; } = "slot";

    /// <summary>The group of a slot: "base-1" → "base".</summary>
    public static string Group(string slot)
    {
        int i = slot.IndexOfAny(['+', '-']);
        return i > 0 && slot[..i] is "base" or "second" or "white" ? slot[..i] : slot;
    }

    /// <summary>
    /// The colours the pack was drawn in, per recolour group: the most used listed colour of each group (0xRRGGBB).
    /// With <see cref="RecolorMode"/> "shade", a cat whose profile has exactly these colours looks like the original drawing.
    /// </summary>
    public IReadOnlyDictionary<string, uint> OwnColors()
    {
        var pixels = new Dictionary<uint, long>();
        foreach (var a in Animations.Values) a.Frames.AddUses(pixels);
        var count = new Dictionary<uint, long>();
        foreach (var (c, n) in pixels)
        {
            if (c >> 24 == 0) continue;
            var (r, g, b, _) = PngReader.Unpack(c);
            uint rgb = (uint)(r << 16 | g << 8 | b);
            if (Recolor.ContainsKey(rgb)) count[rgb] = count.GetValueOrDefault(rgb) + n;
        }
        var best = new Dictionary<string, (uint Rgb, long N)>();
        foreach (var (rgb, slot) in Recolor)
        {
            var g = Group(slot);
            long n = count.GetValueOrDefault(rgb);
            if (!best.TryGetValue(g, out var b) || n > b.N) best[g] = (rgb, n);
        }
        return best.ToDictionary(kv => kv.Key, kv => kv.Value.Rgb);
    }

    double? _hatScale;
    int? _side;

    /// <summary>How far the cat reaches from its anchor to either side while it stands, sits or walks, in cell pixels.</summary>
    internal int Side
    {
        get
        {
            if (_side is { } v) return v;
            int most = 0;
            foreach (var name in new[] { "idle", "sit", "walk" })
                if (Animations.TryGetValue(name, out var a))
                    for (int i = 0; i < a.Frames.Count; i++)
                    {
                        var (x0, x1) = a.Frames.Columns(i, CellW);
                        int dx = a.Offsets is { } off && i < off.Length ? off[i].Dx : 0;
                        if (x1 >= x0) most = Math.Max(most, Math.Max(AnchorX - x0 - dx, x1 + 1 + dx - AnchorX));
                    }
            _side = most;
            return most;
        }
    }

    /// <summary>
    /// How much hats are resized for this pack, from the distance between the ear tips of its standing cat. They are drawn for
    /// 15 pixels; a pack within 20% of that keeps their exact pixels.
    /// </summary>
    internal double HatScale
    {
        get
        {
            if (_hatScale is { } v) return v;
            double k = Scale;
            foreach (var name in new[] { "idle", "sit" })
                if (Animations.TryGetValue(name, out var a) && a.Frames.Count > 0 && Outfit.EarsOf(this, a, 0) is > 0 and var ears) { k = ears / 15; break; }
            if (k is > .8 and < 1.25) k = 1;
            _hatScale = k;
            return k;
        }
    }

    (double, double, double)? _tall;
    /// <summary>
    /// How tall the cat is while it stands, and how much of the wall it takes up while it climbs, seen from the side and from behind, in art
    /// pixels (<see cref="CellH"/> / <see cref="Scale"/> of them in a cell). 0 = no such pose. For <see cref="CatWorld.SameSize"/>.
    /// </summary>
    internal (double Stand, double Climb, double Back) Tall
    {
        get
        {
            if (_tall is { } v) return v;
            double Most(string name, bool stands)
            {
                double most = 0;
                if (IsSprite && Animations.TryGetValue(name, out var a))
                    for (int i = 0; i < a.Frames.Count; i++)
                        if (a.Frames.FirstRow(i, CellW) is >= 0 and var y)
                            most = Math.Max(most, stands ? AnchorY - y - (a.Offsets is { } o && i < o.Length ? o[i].Dy : 0) : a.Frames.LastRow(i, CellW) + 1 - y);
                return most / Scale;
            }
            var tall = (Most("idle", true), Most("climb", false), Most("climbback", false));
            _tall = tall;
            return tall;
        }
    }

    ClimbFit? _climbs;
    /// <summary>Where wall and edge are in the climbing poses, worked out once.</summary>
    internal ClimbFit Climbs => _climbs ??= ClimbFit.Of(this);

    (double, double)? _build;
    /// <summary><see cref="Outfit.Build"/>, worked out once.</summary>
    internal (double Reach, double Head) Build => _build ??= Outfit.Build(this);

    /// <summary>
    /// How far the cat's mouth is in front of the anchor while eating, in cell pixels: the front-most pixel of the low part
    /// (head down) of the first eating frame. Null when the pack has no eating frames. The cat stands this far from its bowl.
    /// </summary>
    public int? EatReach()
    {
        var a = Resolve("eat");
        if (a is null || a.Frames.Count == 0) return null;
        var f = a.Frames[0];
        int dx = a.Offsets is { Length: > 0 } off ? off[0].Dx : 0, best = int.MinValue;
        for (int y = Math.Max(0, AnchorY - 16 * Scale); y <= Math.Min(CellH - 1, AnchorY); y++)
            for (int x = 0; x < CellW; x++)
                if (f[y * CellW + x] >> 24 != 0) best = Math.Max(best, Faces > 0 ? x + dx - AnchorX : AnchorX - x - dx);
        return best == int.MinValue ? null : best;
    }

    /// <summary>Sets the profile's colours to <see cref="OwnColors"/> (coat, stripes, white, eyes, nose, collar), e.g. for "original colours".</summary>
    public void ApplyOwnColors(CatProfile p) => ApplyOwnColors(p, OwnColors());

    internal static void ApplyOwnColors(CatProfile p, IReadOnlyDictionary<string, uint> own)
    {
        string Hex(uint c) => $"#{c & 0xFFFFFF:x6}";
        if (own.TryGetValue("base", out var b)) p.Base = Hex(b);
        if (own.TryGetValue("second", out var s)) p.Second = Hex(s);
        if (own.TryGetValue("white", out var w)) p.White = Hex(w);
        if (own.TryGetValue("eye", out var e)) { p.Eye = Hex(e); if (!own.ContainsKey("eye2")) p.Eye2 = Hex(e); }
        if (own.TryGetValue("eye2", out var e2)) p.Eye2 = Hex(e2);
        if (own.TryGetValue("nose", out var n)) p.Nose = Hex(n);
        if (own.TryGetValue("collar", out var c)) p.Collar = Hex(c);
    }

    /// <summary>
    /// Works out where hats and scarves go in every frame now instead of when the first cat puts one on, which takes a moment for a big
    /// pack. Can be called on another thread, before the pack is given to a world.
    /// </summary>
    public void Prepare()
    {
        if (!IsSprite) return;
        foreach (var hat in Outfit.Drawn) Outfit.RoomFor(this, hat);
        if (Smooth) _ = Build;
        _ = Side;
        _ = Tall;
    }

    /// <summary>WAV bytes by name (<see cref="SoundNames"/>).</summary>
    public Dictionary<string, byte[]> Sounds { get; } = [];
    public byte[]? Preview { get; set; }
    /// <summary>For <see cref="Kind"/> "builtin": the shared look.</summary>
    public CatProfile? Profile { get; set; }
    /// <summary>Thai notes about anything that was fixed or ignored while loading.</summary>
    public List<string> Warnings { get; } = [];

    public bool IsSprite => Kind == "sprite";

    /// <summary>The animation to play for <paramref name="name"/>, following <see cref="Fallback"/>.</summary>
    public SpriteAnimation? Resolve(string name)
    {
        for (int guard = 0; guard < 8 && name is not null; guard++)
        {
            if (Animations.TryGetValue(name, out var a)) return a;
            if (!Fallback.TryGetValue(name, out var next)) break;
            name = next;
        }
        return Animations.GetValueOrDefault("idle");
    }

    /// <summary>Makes an empty sprite pack with the given detail multiplier (1..4).</summary>
    public static ModelPack CreateSprite(string id, string name, int scale = 1)
    {
        var p = new ModelPack { Id = CleanId(id), Name = name };
        p.SetScale(scale);
        return p;
    }

    public void SetScale(int scale)
    {
        Scale = Math.Clamp(scale, 1, 4);
        AnchorX = Raster.ArtOx * Scale; AnchorY = Raster.ArtOy * Scale;
        if (Scale > 1) Smooth = true;
    }

    // ------------------------------------------------------------------ loading

    public sealed class LoadException(string message) : Exception(message);

    public static ModelPack LoadFolder(string dir)
    {
        var files = new Dictionary<string, byte[]>();
        var root = Path.GetFullPath(dir);
        long total = 0;
        foreach (var path in Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System }))
        {
            var rel = Path.GetRelativePath(root, path).Replace('\\', '/');
            var key = CheckName(rel);
            if (key is null) continue;
            var len = new FileInfo(path).Length;
            total += len;
            if (total > MaxTotalBytes) throw new LoadException(Lang.T("The pack is bigger than 32 MB", "แพ็กใหญ่เกิน 32 MB"));
            if (files.Count >= MaxFiles) throw new LoadException(Lang.T($"The pack has more than {MaxFiles} files", $"แพ็กมีไฟล์เกิน {MaxFiles} ไฟล์"));
            if (!files.TryAdd(key, File.ReadAllBytes(path))) throw new LoadException(Lang.T($"Two files have the same name: {key}", $"มีไฟล์ชื่อซ้ำกัน: {key}"));
        }
        return FromFiles(files);
    }

    public static ModelPack LoadZip(string path)
    {
        using var fs = File.OpenRead(path);
        return LoadZip(fs);
    }

    /// <summary>Reads a .auracat (zip). Checks names (no zip slip), counts real bytes (no zip bombs) and file types.</summary>
    public static ModelPack LoadZip(Stream stream)
    {
        var files = new Dictionary<string, byte[]>();
        long total = 0;
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > MaxFiles * 2) throw new LoadException(Lang.T($"The pack has more than {MaxFiles} files", $"แพ็กมีไฟล์เกิน {MaxFiles} ไฟล์"));
            // A zip made by zipping the folder itself has everything inside one top folder: look through it.
            string prefix = "";
            if (!zip.Entries.Any(e => e.FullName.Equals("pack.json", StringComparison.OrdinalIgnoreCase)))
            {
                var tops = zip.Entries.Where(e => e.FullName.EndsWith("/pack.json", StringComparison.OrdinalIgnoreCase) && e.FullName.Count(ch => ch == '/') == 1).ToList();
                if (tops.Count == 1) prefix = tops[0].FullName[..(tops[0].FullName.Length - "pack.json".Length)];
            }
            foreach (var e in zip.Entries)
            {
                var full = e.FullName.Replace('\\', '/');
                if (full.EndsWith('/')) continue;
                if (prefix.Length > 0)
                {
                    if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { if (CheckName(full) is not null) throw new LoadException(Lang.T($"A file is outside the pack folder: {full}", $"ไฟล์อยู่นอกโฟลเดอร์ของแพ็ก: {full}")); continue; }
                    full = full[prefix.Length..];
                }
                var key = CheckName(full);
                if (key is null) continue;
                if (files.Count >= MaxFiles) throw new LoadException(Lang.T($"The pack has more than {MaxFiles} files", $"แพ็กมีไฟล์เกิน {MaxFiles} ไฟล์"));
                using var s = e.Open();
                using var ms = new MemoryStream();
                var buf = new byte[81920];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    total += n;
                    if (total > MaxTotalBytes) throw new LoadException(Lang.T("The pack is bigger than 32 MB when unpacked", "แพ็กใหญ่เกิน 32 MB เมื่อแตกไฟล์"));
                    ms.Write(buf, 0, n);
                }
                if (!files.TryAdd(key, ms.ToArray())) throw new LoadException(Lang.T($"Two files have the same name: {key}", $"มีไฟล์ชื่อซ้ำกัน: {key}"));
            }
        }
        catch (InvalidDataException) { throw new LoadException(Lang.T("The .auracat file is damaged or is not a zip", "ไฟล์ .auracat เสียหรือไม่ใช่ zip")); }
        return FromFiles(files);
    }

    [GeneratedRegex("^[a-z0-9_][a-z0-9_.-]{0,63}$")]
    private static partial Regex SafeSegment();

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,47}$")]
    private static partial Regex SafeId();

    static bool IsJunk(string path)
    {
        var lower = path.ToLowerInvariant();
        return lower.StartsWith("__macosx/") || lower.Split('/').Any(s => s.StartsWith('.')) || lower.EndsWith("thumbs.db") || lower.EndsWith("desktop.ini");
    }

    /// <summary>The lower-case key for a file inside a pack, null to skip it quietly, or throws when the pack must be refused.</summary>
    internal static string? CheckName(string rel)
    {
        // Path tricks are refused before anything is skipped as junk (".." also starts with a dot).
        if (rel.Length == 0 || rel.StartsWith('/') || rel.Contains(':') || rel.Contains('\0') || rel.Split('/').Any(s => s is "." or ".." or ""))
            throw new LoadException(Lang.T($"Unsafe file name in the pack: {rel}", $"ชื่อไฟล์ในแพ็กไม่ปลอดภัย: {rel}"));
        if (IsJunk(rel)) return null;
        var parts = rel.ToLowerInvariant().Split('/');
        if (parts.Length > 2) throw new LoadException(Lang.T($"The pack has folders more than 1 level deep: {rel}", $"แพ็กมีโฟลเดอร์ซ้อนเกิน 1 ชั้น: {rel}"));
        foreach (var s in parts)
            if (s is "." or ".." || !SafeSegment().IsMatch(s) || s.EndsWith('.'))
                throw new LoadException(Lang.T($"File names in a pack may only use a-z 0-9 - _ . : {rel}", $"ชื่อไฟล์ในแพ็กใช้ได้แค่ a-z 0-9 - _ . : {rel}"));
        var ext = Path.GetExtension(parts[^1]);
        if (ext is not (".png" or ".json" or ".wav" or ".txt"))
            throw new LoadException(Lang.T($"The pack has a file type that is not allowed ({rel}). Only PNG, JSON, WAV and TXT are allowed", $"แพ็กมีไฟล์ชนิดที่ไม่อนุญาต ({rel}) ใช้ได้แค่ PNG, JSON, WAV, TXT"));
        return string.Join('/', parts);
    }

    public static string CleanId(string? id)
    {
        var s = new string((id ?? "").ToLowerInvariant().Select(ch => ch is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' ? ch : '-').ToArray()).Trim('-', '_');
        if (s.Length > 48) s = s[..48];
        return SafeId().IsMatch(s) ? s : "cat-" + Math.Abs((id ?? "").GetHashCode() % 100000);
    }

    static readonly JsonDocumentOptions JsonOpts = new() { MaxDepth = 16, AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>Builds a pack from its files (lower-case relative path → bytes). Bad values are fixed and reported in <see cref="Warnings"/>.</summary>
    public static ModelPack FromFiles(IReadOnlyDictionary<string, byte[]> files)
    {
        if (!files.TryGetValue("pack.json", out var json)) throw new LoadException(Lang.T("pack.json is missing from the pack", "ไม่พบ pack.json ในแพ็ก"));
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json, JsonOpts); }
        catch (JsonException e) { throw new LoadException(Lang.T($"pack.json could not be read: {e.Message}", $"pack.json อ่านไม่ได้: {e.Message}")); }
        using var _ = doc;
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object) throw new LoadException(Lang.T("pack.json must be an object", "pack.json ต้องเป็น object"));

        var p = new ModelPack();
        var w = p.Warnings;
        int fmt = Int(r, "format") ?? 1;
        if (fmt > Format) w.Add(Lang.T($"This pack uses a newer format ({fmt}), so some parts may not show", $"แพ็กนี้ทำด้วยรูปแบบรุ่นใหม่กว่า ({fmt}) บางส่วนอาจไม่แสดง"));
        p.Name = Text(r, "name", 40) ?? Lang.T("Untitled", "ไม่มีชื่อ");
        var id = Str(r, "id");
        p.Id = CleanId(id ?? p.Name);
        if (id is not null && id != p.Id) w.Add(Lang.T($"Changed the id to \"{p.Id}\"", $"แก้ id เป็น \"{p.Id}\""));
        p.NameTh = Text(r, "name_th", 40) ?? "";
        p.Author = Text(r, "author", 60) ?? "";
        p.License = Text(r, "license", 120) ?? "";
        p.Kind = Str(r, "kind") switch
        {
            "builtin" => "builtin",
            "model3d" => throw new LoadException(Lang.T("3D models (.glb) are not supported in this version yet", "โมเดล 3D (.glb) ยังไม่รองรับในรุ่นนี้")),
            null or "sprite" => "sprite",
            var k => throw new LoadException(Lang.T($"Unknown model kind \"{k}\"", $"ไม่รู้จักชนิดโมเดล \"{k}\"")),
        };
        if (files.TryGetValue("preview.png", out var prev)) p.Preview = prev;

        if (p.Kind == "builtin")
        {
            if (!r.TryGetProperty("profile", out var prof) || prof.ValueKind != JsonValueKind.Object)
                throw new LoadException(Lang.T("A builtin pack needs a \"profile\"", "แพ็กชนิด builtin ต้องมี \"profile\""));
            p.Profile = CatProfile.FromJson(prof);
            p.Profile.Model = "";
            LoadSounds(p, r, files);
            return p;
        }

        // Cell size: 96×80 times 1..4.
        int scale = 1;
        if (r.TryGetProperty("cell", out var cell) && cell.ValueKind == JsonValueKind.Object)
        {
            int cw = Int(cell, "w") ?? Raster.ArtW, chh = Int(cell, "h") ?? Raster.ArtH;
            if (cw % Raster.ArtW == 0 && chh % Raster.ArtH == 0 && cw / Raster.ArtW == chh / Raster.ArtH && cw / Raster.ArtW is >= 1 and <= 4)
                scale = cw / Raster.ArtW;
            else throw new LoadException(Lang.T($"Cell size {cw}×{chh} is not allowed. It must be 96×80, 192×160, 288×240 or 384×320", $"ขนาดช่อง {cw}×{chh} ใช้ไม่ได้ ต้องเป็น 96×80, 192×160, 288×240 หรือ 384×320"));
        }
        p.SetScale(scale);
        if (r.TryGetProperty("anchor", out var an) && an.ValueKind == JsonValueKind.Object)
        {
            p.AnchorX = Math.Clamp(Int(an, "x") ?? p.AnchorX, 0, p.CellW - 1);
            p.AnchorY = Math.Clamp(Int(an, "y") ?? p.AnchorY, 0, p.CellH - 1);
        }
        if (Bool(r, "smooth") is { } sm) p.Smooth = sm;
        if (!p.Smooth && p.Scale > 1) { p.Smooth = true; w.Add(Lang.T("Cells bigger than 96×80 must be smooth, so smooth was turned on", "ช่องใหญ่กว่า 96×80 ต้องใช้แบบเรียบ (smooth) จึงเปลี่ยนให้")); }
        p.Faces = Str(r, "faces") == "left" ? -1 : 1;
        if (Num(r, "pixelSize") is { } ps) p.PixelSize = Math.Clamp(ps, .5, 8);

        var sheets = new Dictionary<string, Bitmap32>();
        if (r.TryGetProperty("animations", out var anims) && anims.ValueKind == JsonValueKind.Object)
        {
            foreach (var a in anims.EnumerateObject())
            {
                if (!IsPose(a.Name)) { w.Add(Lang.T($"Skipped the unknown pose \"{a.Name}\"", $"ข้ามท่าที่ไม่รู้จัก \"{a.Name}\"")); continue; }
                if (a.Value.ValueKind != JsonValueKind.Object) { w.Add(Lang.T($"Pose {a.Name}: must be an object", $"ท่า {a.Name}: ต้องเป็น object")); continue; }
                try { p.Animations[a.Name] = ReadAnim(p, a.Name, a.Value, files, sheets); }
                catch (LoadException e) { w.Add(Lang.T($"Pose {a.Name}: {e.Message}", $"ท่า {a.Name}: {e.Message}")); }
            }
        }
        if (!p.Animations.ContainsKey("idle")) throw new LoadException(Lang.T("A pack needs at least the idle (standing) pose", "แพ็กต้องมีท่า idle (ยืนเฉย ๆ) อย่างน้อยหนึ่งท่า"));
        var missing = new[] { "walk", "sit", "sleep" }.Where(n => !p.Animations.ContainsKey(n)).Select(n => PoseNames[n]).ToList();
        if (missing.Count > 0)
        {
            var list = string.Join(", ", missing);
            w.Add(Lang.T($"Missing poses: {list}. The closest poses are used instead", $"ยังไม่มีท่า {list} จะใช้ท่าใกล้เคียงแทน"));
        }

        if (r.TryGetProperty("recolor", out var rc) && rc.ValueKind == JsonValueKind.Object)
        {
            foreach (var e in rc.EnumerateObject())
            {
                if (p.Recolor.Count >= 64) { w.Add(Lang.T("The recolour table has more than 64 colours, so the rest were skipped", "ตารางเปลี่ยนสีเกิน 64 สี ส่วนที่เกินถูกข้าม")); break; }
                var slot = e.Value.ValueKind == JsonValueKind.String ? e.Value.GetString() : null;
                if (!TryHex(e.Name, out var rgb)) { w.Add(Lang.T($"The colour \"{e.Name}\" in the recolour table is not valid", $"สี \"{e.Name}\" ในตารางเปลี่ยนสีไม่ถูกต้อง")); continue; }
                if (slot is null || !Slots.Contains(slot)) { w.Add(Lang.T($"Unknown colour slot \"{slot}\"", $"ช่องสี \"{slot}\" ไม่รู้จัก")); continue; }
                p.Recolor[rgb] = slot;
            }
        }
        if (r.TryGetProperty("recolorMode", out var rm))
        {
            var mode = rm.ValueKind == JsonValueKind.String ? rm.GetString() : null;
            if (mode is not null && RecolorModes.Contains(mode)) p.RecolorMode = mode;
            else w.Add(Lang.T($"Unknown recolour mode \"{mode}\", so slot is used instead", $"วิธีเปลี่ยนสี \"{mode}\" ไม่รู้จัก ใช้แบบ slot แทน"));
        }
        LoadSounds(p, r, files);
        return p;
    }

    static SpriteAnimation ReadAnim(ModelPack p, string name, JsonElement a, IReadOnlyDictionary<string, byte[]> files, Dictionary<string, Bitmap32> sheets)
    {
        var sheetName = Str(a, "sheet")?.ToLowerInvariant() ?? throw new LoadException(Lang.T("No \"sheet\"", "ไม่มี \"sheet\""));
        if (!sheets.TryGetValue(sheetName, out var sheet))
        {
            if (!files.TryGetValue(sheetName, out var bytes) || !sheetName.EndsWith(".png")) throw new LoadException(Lang.T($"Picture {sheetName} was not found", $"ไม่พบภาพ {sheetName}"));
            try { sheet = PngReader.Decode(bytes, MaxSheetSide); }
            catch (PngReader.FormatException e) { throw new LoadException($"{sheetName}: {e.Message}"); }
            sheets[sheetName] = sheet;
        }
        int frames = Math.Clamp(Int(a, "frames") ?? 1, 1, MaxFrames);
        int row = Math.Max(0, Int(a, "row") ?? 0), gap = Math.Clamp(Int(a, "gap") ?? 0, 0, 64);
        int x0 = Math.Max(0, Int(a, "x") ?? 0), y0 = Math.Max(0, Int(a, "y") ?? row * (p.CellH + gap));
        int fit = (sheet.Width - x0 + gap) / (p.CellW + gap);
        if (y0 + p.CellH > sheet.Height || fit < 1) throw new LoadException(Lang.T($"Picture {sheetName} is smaller than the cells it should hold", $"ภาพ {sheetName} เล็กกว่าช่องที่ระบุ"));
        if (fit < frames) frames = fit;
        var list = new FrameList();
        var cell = new uint[p.CellW * p.CellH];
        for (int i = 0; i < frames; i++)
        {
            for (int y = 0; y < p.CellH; y++) sheet.Pixels.AsSpan((y0 + y) * sheet.Width + x0 + i * (p.CellW + gap), p.CellW).CopyTo(cell.AsSpan(y * p.CellW));
            list.Add(cell.AsSpan());
        }

        var anim = new SpriteAnimation
        {
            Name = name,
            Frames = list,
            Fps = Math.Clamp(Num(a, "fps") ?? 8, .5, 60),
            Loop = Bool(a, "loop") ?? name is not ("stretch" or "yawn" or "meow" or "jump" or "bat" or "climbup" or "climbbackup"),
        };
        if (a.TryGetProperty("durations", out var d) && d.ValueKind == JsonValueKind.Array)
        {
            var ms = d.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var x) && double.IsFinite(x) ? Math.Clamp(x, 10, 10000) : 125).ToArray();
            if (ms.Length == frames) anim.Durations = ms;
        }
        if (Num(a, "stride") is { } st && st > 0) anim.Stride = Math.Min(st, p.CellW * 4);
        if (ClimbNames.Contains(name))
        {
            if (Num(a, "wall") is { } wl) anim.Wall = Math.Clamp(wl, 0, p.CellW);
            if (Num(a, "ledge") is { } lg) anim.Ledge = Math.Clamp(lg, 0, p.CellH);
        }
        if (a.TryGetProperty("offsets", out var off) && off.ValueKind == JsonValueKind.Array)
        {
            var o = off.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Array && v.GetArrayLength() >= 2
                ? (Math.Clamp(IntOf(v[0]), -p.CellW, p.CellW), Math.Clamp(IntOf(v[1]), -p.CellH, p.CellH)) : (0, 0)).ToArray();
            if (o.Length == frames) anim.Offsets = o;
        }
        if (a.TryGetProperty("points", out var pts) && pts.ValueKind == JsonValueKind.Array)
        {
            var list2 = new List<AttachPoint>();
            foreach (var e in pts.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                double[] h = Arr(e, "head", 3), n = Arr(e, "neck", 3);
                bool turned = e.TryGetProperty("neck", out var nk) && nk.ValueKind == JsonValueKind.Array && nk.GetArrayLength() > 2;
                list2.Add(new AttachPoint(h[0], h[1], h[2], n[0], n[1], turned ? n[2] : null));
            }
            if (list2.Count == 1 || list2.Count == frames) anim.Points = [.. list2];
        }
        return anim;
    }

    static void LoadSounds(ModelPack p, JsonElement r, IReadOnlyDictionary<string, byte[]> files)
    {
        if (!r.TryGetProperty("sounds", out var snd) || snd.ValueKind != JsonValueKind.Object) return;
        foreach (var e in snd.EnumerateObject())
        {
            if (!SoundNames.Contains(e.Name)) { p.Warnings.Add(Lang.T($"Skipped the unknown sound \"{e.Name}\"", $"ข้ามเสียงที่ไม่รู้จัก \"{e.Name}\"")); continue; }
            var f = e.Value.ValueKind == JsonValueKind.String ? e.Value.GetString()!.ToLowerInvariant() : "";
            if (!files.TryGetValue(f, out var wav) || !f.EndsWith(".wav")) { p.Warnings.Add(Lang.T($"Sound file {f} was not found", $"ไม่พบไฟล์เสียง {f}")); continue; }
            var secs = WavSeconds(wav);
            if (secs is null) { p.Warnings.Add(Lang.T($"{f} is not a WAV file that can be read", $"{f} ไม่ใช่ไฟล์ WAV ที่อ่านได้")); continue; }
            if (secs > MaxSoundSeconds && e.Name != "purr") { p.Warnings.Add(Lang.T($"{f} is longer than {MaxSoundSeconds} seconds, so it is not used", $"{f} ยาวเกิน {MaxSoundSeconds} วินาที จึงไม่ใช้")); continue; }
            if (secs > 10) { p.Warnings.Add(Lang.T($"{f} is longer than 10 seconds, so it is not used", $"{f} ยาวเกิน 10 วินาที จึงไม่ใช้")); continue; }
            p.Sounds[e.Name] = wav;
        }
    }

    /// <summary>Length of a PCM WAV in seconds, or null when it is not one.</summary>
    internal static double? WavSeconds(byte[] b)
    {
        if (b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "WAVE") return null;
        int pos = 12, byteRate = 0;
        while (pos + 8 <= b.Length)
        {
            var id = Encoding.ASCII.GetString(b, pos, 4);
            int len = BitConverter.ToInt32(b, pos + 4);
            if (len < 0) return null;
            if (id == "fmt " && len >= 16 && pos + 8 + 12 <= b.Length) byteRate = BitConverter.ToInt32(b, pos + 8 + 8);
            if (id == "data") return byteRate > 0 ? Math.Min(len, b.Length - pos - 8) / (double)byteRate : null;
            pos += 8 + len + (len & 1);
        }
        return null;
    }

    // ------------------------------------------------------------------ saving

    /// <summary>The pack as files: one PNG per animation (frames left to right) and a fresh pack.json.</summary>
    public Dictionary<string, byte[]> ToFiles()
    {
        var files = new Dictionary<string, byte[]>();
        var anims = new Dictionary<string, object>();
        if (IsSprite)
        {
            foreach (var n in AnimationNames.Concat(ClimbNames))
            {
                if (!Animations.TryGetValue(n, out var a) || a.Frames.Count == 0) continue;
                var sheet = new Bitmap32(CellW * a.Frames.Count, CellH);
                int at = 0;
                foreach (var f in a.Frames)
                {
                    for (int y = 0; y < CellH; y++) Array.Copy(f, y * CellW, sheet.Pixels, y * sheet.Width + at * CellW, CellW);
                    at++;
                }
                files[n + ".png"] = sheet.ToPng();
                var o = new Dictionary<string, object> { ["sheet"] = n + ".png", ["frames"] = a.Frames.Count, ["loop"] = a.Loop };
                if (a.Durations is { } d) o["durations"] = d; else o["fps"] = Math.Round(a.Fps, 2);
                if (a.Stride is { } s) o["stride"] = Math.Round(s, 2);
                if (a.Wall is { } wl) o["wall"] = Math.Round(wl, 2);
                if (a.Ledge is { } lg) o["ledge"] = Math.Round(lg, 2);
                if (a.Offsets is { } off) o["offsets"] = off.Select(t => new[] { t.Dx, t.Dy });
                if (a.Points is { } pts)
                    o["points"] = pts.Select(q => new { head = new[] { q.HeadX, q.HeadY, q.HeadAngle }, neck = q.NeckAngle is { } turn ? new[] { q.NeckX, q.NeckY, turn } : [q.NeckX, q.NeckY] });
                anims[n] = o;
            }
        }
        var json = new Dictionary<string, object>
        {
            ["format"] = Format, ["id"] = Id, ["name"] = Name, ["author"] = Author, ["license"] = License, ["kind"] = Kind,
        };
        if (NameTh.Length > 0) json["name_th"] = NameTh;
        if (IsSprite)
        {
            json["cell"] = new { w = CellW, h = CellH };
            json["anchor"] = new { x = AnchorX, y = AnchorY };
            json["smooth"] = Smooth;
            json["faces"] = Faces > 0 ? "right" : "left";
            json["pixelSize"] = PixelSize;
            if (Recolor.Count > 0) json["recolor"] = Recolor.ToDictionary(kv => $"#{kv.Key:x6}", kv => kv.Value);
            if (RecolorMode != "slot") json["recolorMode"] = RecolorMode;
            json["animations"] = anims;
        }
        else if (Profile is not null) json["profile"] = JsonDocument.Parse(Profile.ToJson()).RootElement;
        if (Sounds.Count > 0)
        {
            json["sounds"] = Sounds.ToDictionary(kv => kv.Key, kv => $"sounds/{kv.Key}.wav");
            foreach (var (k, v) in Sounds) files[$"sounds/{k}.wav"] = v;
        }
        if (Preview is not null) files["preview.png"] = Preview;
        files["pack.json"] = JsonSerializer.SerializeToUtf8Bytes(json, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        return files;
    }

    public void SaveFolder(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var (k, v) in ToFiles())
        {
            var path = Path.Combine(dir, k.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, v);
        }
    }

    /// <summary>Writes a .auracat (zip).</summary>
    public void SaveZip(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (k, v) in ToFiles().OrderBy(kv => kv.Key != "pack.json"))
        {
            var e = zip.CreateEntry(k, k.EndsWith(".png") ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            using var s = e.Open();
            s.Write(v);
        }
    }

    public void SaveZip(string path)
    {
        using var fs = File.Create(path);
        SaveZip(fs);
    }

    // ------------------------------------------------------------------ JSON helpers

    static string? Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static string? Text(JsonElement e, string k, int max)
    {
        var s = Str(e, k)?.Trim();
        if (string.IsNullOrEmpty(s)) return null;
        s = new string(s.Where(ch => !char.IsControl(ch)).ToArray());
        return s.Length > max ? s[..max] : s;
    }

    static double? Num(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : null;

    static int? Int(JsonElement e, string k) => Num(e, k) is { } d ? (int)Math.Clamp(Math.Round(d), -1_000_000, 1_000_000) : null;

    static int IntOf(JsonElement v) => v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? (int)Math.Clamp(Math.Round(d), -10000, 10000) : 0;

    static bool? Bool(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    static double[] Arr(JsonElement e, string k, int n)
    {
        var r = new double[n];
        if (e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array)
            for (int i = 0; i < n && i < v.GetArrayLength(); i++)
                if (v[i].ValueKind == JsonValueKind.Number && v[i].TryGetDouble(out var d) && double.IsFinite(d)) r[i] = Math.Clamp(d, -10000, 10000);
        return r;
    }

    internal static bool TryHex(string s, out uint rgb)
    {
        rgb = 0;
        return s.Length == 7 && s[0] == '#' && uint.TryParse(s.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out rgb);
    }
}

/// <summary>The models a world knows about, by id. The built-in drawn cat needs no entry (id "").</summary>
public sealed class ModelLibrary
{
    readonly Dictionary<string, ModelPack> _packs = [];

    /// <summary>Raised when a pack is added, replaced or removed, so cats using it redraw.</summary>
    public event Action<string>? Changed;

    public IReadOnlyCollection<ModelPack> All => _packs.Values;

    /// <summary>Adds or replaces a sprite pack. Builtin packs are looks, not models: apply their Profile to a cat instead.</summary>
    public void Add(ModelPack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        if (!pack.IsSprite) throw new ArgumentException("only sprite packs are models; apply a builtin pack's Profile to the cat");
        _packs[pack.Id] = pack;
        Changed?.Invoke(pack.Id);
    }

    public bool Remove(string id)
    {
        if (!_packs.Remove(id)) return false;
        Changed?.Invoke(id);
        return true;
    }

    public ModelPack? Get(string? id) => string.IsNullOrEmpty(id) ? null : _packs.GetValueOrDefault(id);
}
