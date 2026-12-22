using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace CatPet.Engine;

/// <summary>
/// Everything a user can customise about one cat. Serialises to the same JSON keys as the
/// browser prototype (cat-pet/index.html), so profiles can be copied between the two.
/// </summary>
public sealed partial class CatProfile
{
    public string Name { get; set; } = Lang.T("Cha Yen", "ชาเย็น");
    /// <summary>"pixel" or "anime".</summary>
    public string Style { get; set; } = "pixel";
    public string Base { get; set; } = "#f29a4a";
    public string Second { get; set; } = "#c2602a";
    public string White { get; set; } = "#fff7ec";
    /// <summary>solid, tabby, calico, tortie, siamese, tuxedo, spots.</summary>
    public string Pattern { get; set; } = "tabby";
    public double WhiteAmt { get; set; } = .32;
    public string Eye { get; set; } = "#7ccf6a";
    public string Eye2 { get; set; } = "#5aa8f0";
    public bool Hetero { get; set; }
    public string Nose { get; set; } = "#f39aa6";
    public double Size { get; set; } = 1;
    public double Chub { get; set; } = .5;
    public double Leg { get; set; } = .5;
    public double Tail { get; set; } = .55;
    public double Ear { get; set; } = .5;
    public bool CollarOn { get; set; } = true;
    public string Collar { get; set; } = "#e5484d";
    public bool Bell { get; set; } = true;
    public bool Scarf { get; set; }
    /// <summary>One of <see cref="Hats"/>. <see cref="Acc"/> is its colour, and the scarf's.</summary>
    public string Hat { get; set; } = "none";
    public string Acc { get; set; } = "#3d7bff";
    public double Play { get; set; } = .65;
    public double Lazy { get; set; } = .45;
    public double Cuddle { get; set; } = .6;
    public double Talk { get; set; } = .45;
    public double Curious { get; set; } = .6;
    public double Seed { get; set; } = 7;
    /// <summary>Id of a sprite model in <see cref="CatWorld.Models"/>; empty = the built-in drawn cat (see cat-pet/MODEL-PACK.md).</summary>
    public string Model { get; set; } = "";

    public static readonly string[] Patterns = ["solid", "tabby", "calico", "tortie", "siamese", "tuxedo", "spots"];
    public static readonly string[] Hats = ["none", "bow", "party", "flower", "crown", "santa", "antlers", "beanie"];
    public static readonly string[] Styles = ["pixel", "anime"];

    /// <summary>UI labels in the current <see cref="Lang"/>, keyed like <see cref="Patterns"/>, <see cref="Hats"/> and <see cref="Styles"/>.</summary>
    public static IReadOnlyDictionary<string, string> Labels => Lang.IsThai ? LabelsTh : LabelsEn;

    static readonly IReadOnlyDictionary<string, string> LabelsEn = new Dictionary<string, string>
    {
        ["solid"] = "Solid", ["tabby"] = "Tabby", ["calico"] = "Calico", ["tortie"] = "Tortoiseshell",
        ["siamese"] = "Pointed", ["tuxedo"] = "Tuxedo", ["spots"] = "Spotted",
        ["none"] = "None", ["bow"] = "Bow", ["party"] = "Party hat", ["flower"] = "Flower", ["crown"] = "Crown",
        ["santa"] = "Santa hat", ["antlers"] = "Reindeer antlers", ["beanie"] = "Winter beanie",
        ["pixel"] = "Pixel", ["anime"] = "Anime",
    };

    static readonly IReadOnlyDictionary<string, string> LabelsTh = new Dictionary<string, string>
    {
        ["solid"] = "สีเดียว", ["tabby"] = "ลายสลิด", ["calico"] = "สามสี", ["tortie"] = "กระดองเต่า",
        ["siamese"] = "แต้มสี", ["tuxedo"] = "ทักซิโด้", ["spots"] = "ลายจุด",
        ["none"] = "ไม่มี", ["bow"] = "โบว์", ["party"] = "หมวกปาร์ตี้", ["flower"] = "ดอกไม้", ["crown"] = "มงกุฎ",
        ["santa"] = "หมวกซานต้า", ["antlers"] = "เขากวาง", ["beanie"] = "หมวกไหมพรม",
        ["pixel"] = "พิกเซล", ["anime"] = "อนิเมะ",
    };

    /// <summary>
    /// Ready-made outfits in the current <see cref="Lang"/>: (key, name, hat, scarf, colour). <see cref="Wear"/> puts one on.
    /// </summary>
    public static (string Key, string Name, string Hat, bool Scarf, string Acc)[] Outfits =>
        [.. OutfitList.Select(o => (o.Key, Lang.T(o.En, o.Th), o.Hat, o.Scarf, o.Acc))];

    static readonly (string Key, string En, string Th, string Hat, bool Scarf, string Acc)[] OutfitList =
    [
        ("none", "No outfit", "ไม่แต่ง", "none", false, ""),
        ("christmas", "Christmas", "คริสต์มาส", "santa", true, "#d8343b"),
        ("reindeer", "Reindeer", "กวางเรนเดียร์", "antlers", true, "#2fa36b"),
        ("winter", "Winter", "หน้าหนาว", "beanie", true, "#3d7bff"),
        ("newyear", "New Year", "ปีใหม่", "party", false, "#7a4dff"),
        ("spring", "Flower", "ดอกไม้", "flower", false, "#ff5fa2"),
        ("ribbon", "Ribbon", "โบว์", "bow", false, "#ff5fa2"),
        ("royal", "Royal", "ราชา", "crown", true, "#a3245f"),
    ];

    /// <summary>Puts on one of <see cref="Outfits"/> by key (hat, scarf and their colour); the coat, collar and name stay. False = unknown key.</summary>
    public bool Wear(string key)
    {
        foreach (var o in OutfitList)
        {
            if (o.Key != key) continue;
            Hat = o.Hat; Scarf = o.Scarf;
            if (o.Acc.Length > 0) Acc = o.Acc;
            return true;
        }
        return false;
    }

    /// <summary>The key of the outfit this cat wears now, or null when it mixes its own.</summary>
    [JsonIgnore]
    public string? Wearing => OutfitList.Where(o => o.Hat == Hat && o.Scarf == Scarf && (o.Acc.Length == 0 || o.Acc.Equals(Acc, StringComparison.OrdinalIgnoreCase)))
        .Select(o => o.Key).FirstOrDefault();

    /// <summary>Ready-made coat colours: (name in the current <see cref="Lang"/>, base, second).</summary>
    public static (string Name, string Base, string Second)[] Coats => Lang.IsThai ? CoatsTh : CoatsEn;

    static readonly (string En, string Th, string Base, string Second)[] CoatList =
    [
        ("Orange", "ส้ม", "#f29a4a", "#c2602a"), ("Black", "ดำ", "#302b33", "#18151b"), ("White", "ขาว", "#f7f3ec", "#d9d0c2"),
        ("Grey", "เทา", "#9ca4ae", "#636a75"), ("Cream", "ครีม", "#f3d7a3", "#cfa96b"), ("Brown", "น้ำตาล", "#8c5b3d", "#583622"),
        ("Pink", "ชมพู", "#f6b3cf", "#d77ea6"), ("Blue", "ฟ้า", "#a9d3f5", "#6aa4d6"),
    ];
    static readonly (string Name, string Base, string Second)[] CoatsEn = [.. CoatList.Select(c => (c.En, c.Base, c.Second))];
    static readonly (string Name, string Base, string Second)[] CoatsTh = [.. CoatList.Select(c => (c.Th, c.Base, c.Second))];

    /// <summary>
    /// Names for new and random cats in the current <see cref="Lang"/>: Thai drinks and desserts, spelled in English
    /// letters or in Thai (the first four go with orange, white, black and pink coats). Both lists are in the same order.
    /// </summary>
    public static string[] Names => Lang.IsThai ? NamesTh : NamesEn;

    static readonly string[] NamesEn = ["Cha Yen", "Kati", "Oliang", "Nom Yen", "Anchan", "Thong Yod", "Chao Kuay", "Khao Niao", "Bai Toey", "Bua Loy", "Thong Yip", "Look Choob"];
    static readonly string[] NamesTh = ["ชาเย็น", "กะทิ", "โอเลี้ยง", "นมเย็น", "อัญชัน", "ทองหยอด", "เฉาก๊วย", "ข้าวเหนียว", "ใบเตย", "บัวลอย", "ทองหยิบ", "ลูกชุบ"];

    /// <summary>The same name in the other language ("Cha Yen" ↔ "ชาเย็น"), or the name unchanged when it is not a ready-made one.</summary>
    public static string NameIn(string name, string language)
    {
        int i = Array.IndexOf(NamesEn, name);
        if (i < 0) i = Array.IndexOf(NamesTh, name);
        if (i < 0) return name;
        using var _ = Lang.Use(language);
        return Names[i];
    }

    /// <summary>Thai breed presets, named in the current <see cref="Lang"/>. Each only sets the look, never the name or personality.</summary>
    public static (string Name, Action<CatProfile> Apply)[] Presets => Lang.IsThai ? PresetsTh : PresetsEn;

    static readonly (string En, string Th, Action<CatProfile> Apply)[] PresetList =
    [
        ("Orange Tabby", "ส้มลายสลิด", p => p.Look("#f29a4a", "#c2602a", "#fff7ec", "tabby", .32, "#7ccf6a")),
        ("Siamese", "วิเชียรมาศ", p => p.Look("#f1e4cc", "#4b3428", "#fbf6ec", "siamese", 0, "#5aa8f0")),
        ("Khao Manee", "ขาวมณี", p => { p.Look("#f8f6f1", "#e3ddd2", "#ffffff", "solid", 0, "#f2c94c"); p.Eye2 = "#5aa8f0"; p.Hetero = true; }),
        ("Korat", "โคราช (สีสวาด)", p => p.Look("#8f9ba7", "#6b7682", "#e9edf1", "solid", 0, "#8fd16a")),
        ("Suphalak", "ศุภลักษณ์", p => p.Look("#8a5232", "#64391f", "#f3e6da", "solid", 0, "#e8b04a")),
        ("Tuxedo", "ดำทักซิโด้", p => p.Look("#2e2a31", "#18151b", "#fbfaf7", "tuxedo", .55, "#f2c94c")),
        ("Calico", "สามสี", p => p.Look("#f2994a", "#2e2a31", "#fffaf2", "calico", .4, "#e0b84a")),
        ("Spotted Grey", "เทาลายจุด", p => p.Look("#bcc2ca", "#59606b", "#f4f6f8", "spots", .2, "#7ccf6a")),
    ];
    static readonly (string Name, Action<CatProfile> Apply)[] PresetsEn = [.. PresetList.Select(p => (p.En, p.Apply))];
    static readonly (string Name, Action<CatProfile> Apply)[] PresetsTh = [.. PresetList.Select(p => (p.Th, p.Apply))];

    void Look(string b, string s, string w, string pattern, double white, string eye)
    {
        Base = b; Second = s; White = w; Pattern = pattern; WhiteAmt = white; Eye = eye; Hetero = false;
    }

    public CatProfile Clone() => (CatProfile)MemberwiseClone();

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,47}$")]
    private static partial Regex ModelId();

    static readonly (string Key, double Min, double Max)[] Ranges =
    [
        ("whiteAmt", 0, 1), ("size", .6, 1.6), ("chub", 0, 1), ("leg", 0, 1), ("tail", 0, 1), ("ear", 0, 1),
        ("play", 0, 1), ("lazy", 0, 1), ("cuddle", 0, 1), ("talk", 0, 1), ("curious", 0, 1),
    ];

    /// <summary>
    /// Lenient import, like the prototype's clean(): unknown keys are ignored, bad values fall back
    /// to defaults, numbers are clamped. Never throws for well-formed JSON objects.
    /// </summary>
    public static CatProfile FromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return FromJson(doc.RootElement);
    }

    public static CatProfile FromJson(JsonElement e)
    {
        var p = new CatProfile();
        if (e.ValueKind != JsonValueKind.Object) return p;
        string? Str(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        bool? Bool(string k) => e.TryGetProperty(k, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
        double? Num(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : null;

        if (Str("name") is { } name) p.Name = name.Length > 20 ? name[..20] : name.Length == 0 ? p.Name : name;
        if (Str("style") is "pixel" or "anime") p.Style = Str("style")!;
        foreach (var (key, set) in new (string, Action<string>)[]
                 {
                     ("base", v => p.Base = v), ("second", v => p.Second = v), ("white", v => p.White = v), ("eye", v => p.Eye = v),
                     ("eye2", v => p.Eye2 = v), ("nose", v => p.Nose = v), ("collar", v => p.Collar = v), ("acc", v => p.Acc = v),
                 })
            if (Str(key) is { } c && HexColor().IsMatch(c)) set(c);

        foreach (var (key, min, max) in Ranges)
            if (Num(key) is { } d)
            {
                var v = Math.Clamp(d, min, max);
                switch (key)
                {
                    case "whiteAmt": p.WhiteAmt = v; break;
                    case "size": p.Size = v; break;
                    case "chub": p.Chub = v; break;
                    case "leg": p.Leg = v; break;
                    case "tail": p.Tail = v; break;
                    case "ear": p.Ear = v; break;
                    case "play": p.Play = v; break;
                    case "lazy": p.Lazy = v; break;
                    case "cuddle": p.Cuddle = v; break;
                    case "talk": p.Talk = v; break;
                    case "curious": p.Curious = v; break;
                }
            }

        if (Bool("hetero") is { } h) p.Hetero = h;
        if (Bool("collarOn") is { } co) p.CollarOn = co;
        if (Bool("bell") is { } b) p.Bell = b;
        if (Bool("scarf") is { } sc) p.Scarf = sc;
        if (Str("pattern") is { } pt && Patterns.Contains(pt)) p.Pattern = pt;
        if (Str("hat") is { } hat && Hats.Contains(hat)) p.Hat = hat;
        if (Num("seed") is { } seed) p.Seed = seed;
        if (Str("model") is { } model && ModelId().IsMatch(model)) p.Model = model;
        return p;
    }

    /// <summary>Returns a validated copy (clamps ranges, fixes unknown enums and bad colours).</summary>
    public CatProfile Sanitized() => FromJson(ToJson());

    /// <summary>A random but pleasant cat, like the prototype's "สุ่มแมว" button.</summary>
    public static CatProfile Random(Random? random = null)
    {
        var r = random ?? System.Random.Shared;
        double Rnd(double a, double b) => a + r.NextDouble() * (b - a);
        T Pick<T>(IReadOnlyList<T> xs) => xs[r.Next(xs.Count)];
        var p = new CatProfile();
        if (r.NextDouble() < .4) Pick(Presets).Apply(p);
        else
        {
            var c = Pick(Coats);
            p.Base = c.Base; p.Second = c.Second; p.Pattern = Pick(Patterns);
            p.WhiteAmt = r.NextDouble() < .5 ? 0 : Rnd(.15, .6);
            p.Eye = Pick(new[] { "#7ccf6a", "#f2c94c", "#5aa8f0", "#e8b04a", "#9fd0e8" });
            p.Hetero = r.NextDouble() < .12;
        }
        p.Name = Pick(Names);
        p.Style = r.NextDouble() < .5 ? "pixel" : "anime";
        p.Size = Rnd(.8, 1.2); p.Chub = Rnd(.15, .9); p.Leg = Rnd(.2, .8); p.Tail = Rnd(.3, .9); p.Ear = Rnd(.25, .8);
        p.CollarOn = r.NextDouble() < .6; p.Collar = Pick(new[] { "#e5484d", "#3d7bff", "#2fb37a", "#f2c94c", "#a35cff" });
        p.Bell = r.NextDouble() < .6; p.Scarf = r.NextDouble() < .15;
        p.Hat = r.NextDouble() < .35 ? Pick(Hats[1..]) : "none";
        p.Acc = Pick(new[] { "#3d7bff", "#ff5fa2", "#2fb37a", "#ff9f1c" });
        p.Play = Rnd(.2, 1); p.Lazy = Rnd(.1, .9); p.Cuddle = Rnd(.2, 1); p.Talk = Rnd(.1, .9); p.Curious = Rnd(.2, 1);
        p.Seed = r.Next(1, 99);
        return p;
    }

    /// <summary>The second default cat: white odd-eyed cat with a flower, named Kati (กะทิ in Thai; the method keeps its old name).</summary>
    public static CatProfile DefaultMali()
    {
        var p = new CatProfile();
        Presets[2].Apply(p);
        p.Name = Lang.T("Kati", "กะทิ"); p.Style = "anime"; p.Chub = .35; p.Leg = .6; p.Tail = .7; p.Hat = "flower"; p.Acc = "#ff5fa2";
        p.CollarOn = false; p.Bell = false; p.Lazy = .6; p.Seed = 21;
        return p;
    }

    [JsonIgnore] public bool IsAnime => Style == "anime";
}
