using System.Text.Json;
using System.Text.RegularExpressions;

namespace CatPet.Engine;

/// <summary>
/// Sizes, shelves and pixel art of the cat furniture. Measured in decor pixels from the item's foot: x from the centre
/// (right = +), y up from the floor. One decor pixel is one art pixel of the built-in pixel cat (3 world units at size 1),
/// so the furniture matches the cats.
/// </summary>
internal static class DecorShapes
{
    public static (int W, int H) Size(DecorKind k) => k switch
    {
        DecorKind.CatTree => (56, 96),
        DecorKind.Bed => (44, 9),
        DecorKind.Box => (40, 22),
        DecorKind.Scratcher => (22, 40),
        DecorKind.XmasTree => (66, 101),
        DecorKind.Gift => (40, 27),
        DecorKind.Snowman => (38, 60),
        _ => (16, 21),
    };

    /// <summary>A snowman the user has built: the middle of each ball above the floor, and its height with the hat on.</summary>
    public static (double A, double B, double C) RolledAt(double[] r) => (r[0], r[0] + (r[0] + r[1]) * .8, r[0] + (r[0] + 2 * r[1] + r[2]) * .8);
    public static double RolledHeight(double[] r) => RolledAt(r).C + r[2] + 4;

    /// <summary>Shelves a cat can stand on: (x0, x1, height). The cat tree's go up in steps of 30 so a cat fits under the next.</summary>
    public static (int X0, int X1, int Y)[] Shelves(DecorKind k) => k switch
    {
        DecorKind.CatTree => [(-26, 0, 30), (0, 26, 60), (-22, 22, 90)],
        DecorKind.Bed => [(-20, 20, 4)],
        _ => [],
    };

    internal static readonly uint Outline = Hex("#3a2a22");

    static uint Hex(string hex)
    {
        var c = Rgb.Parse(hex);
        return 0xFF000000u | (uint)c.R << 16 | (uint)c.G << 8 | (uint)c.B;
    }

    /// <summary>A small pixel canvas in decor coordinates (x from the centre, y up from the floor), with a 1-pixel margin for the outline.</summary>
    internal sealed class Canvas
    {
        public readonly int W, H;
        public readonly uint[] Pixels;
        public Canvas(int w, int h) { W = w + 2; H = h + 2; Pixels = new uint[W * H]; }

        int Cx(int x) => x + (W - 2) / 2 + 1;
        int Cy(int y) => H - 2 - y;

        /// <summary>Fills x0..x1-1 by y0..y1-1 (y up).</summary>
        public void Rect(int x0, int y0, int x1, int y1, uint c)
        {
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++) Set(x, y, c);
        }

        public void Set(int x, int y, uint c)
        {
            int px = Cx(x), py = Cy(y);
            if (px >= 0 && py >= 0 && px < W && py < H) Pixels[py * W + px] = c;
        }

        /// <summary>The colour at (x, y); 0 = nothing there, or outside.</summary>
        public uint Get(int x, int y)
        {
            int px = Cx(x), py = Cy(y);
            return px >= 0 && py >= 0 && px < W && py < H ? Pixels[py * W + px] : 0;
        }

        /// <summary>A dark one-pixel outline around everything drawn so far.</summary>
        public void AddOutline()
        {
            var p = Pixels;
            var o = (uint[])p.Clone();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (p[y * W + x] != 0) continue;
                    bool edge = (x > 0 && p[y * W + x - 1] != 0) || (x < W - 1 && p[y * W + x + 1] != 0)
                             || (y > 0 && p[(y - 1) * W + x] != 0) || (y < H - 1 && p[(y + 1) * W + x] != 0);
                    if (edge) o[y * W + x] = Outline;
                }
            Array.Copy(o, p, o.Length);
        }

        /// <summary>Nearest-neighbour enlargement by f (one decor pixel = f device pixels). Anchor = foot centre.</summary>
        public Sprite ToSprite(double f)
        {
            if (!(f > 0)) f = 1;
            int w = Math.Max(1, (int)Math.Ceiling(W * f)), h = Math.Max(1, (int)Math.Ceiling(H * f));
            var o = new uint[w * h];
            for (int y = 0; y < h; y++)
            {
                int sy = Math.Min(H - 1, (int)(y / f));
                for (int x = 0; x < w; x++) o[y * w + x] = Pixels[sy * W + Math.Min(W - 1, (int)(x / f))];
            }
            return new Sprite { Pixels = o, Width = w, Height = h, AnchorX = ((W - 2) / 2 + 1) * f, AnchorY = (H - 1) * f };
        }
    }

    static readonly uint
        Carpet = Hex("#b89a7a"), CarpetHi = Hex("#d1b494"), Sisal = Hex("#d9b57a"), SisalDk = Hex("#b8935a"),
        Shelf = Hex("#8fa8c8"), ShelfHi = Hex("#aac0dc"), ShelfDk = Hex("#6f88a8"),
        Rim = Hex("#e88a8a"), RimHi = Hex("#f3a9a4"), Cushion = Hex("#f7dcc6"), CushionDk = Hex("#ebc8ab"),
        Pom = Hex("#ff6f91"), PomHi = Hex("#ffa0b6"), Thread = Hex("#6b5a4e"), Gold = Hex("#ffd34f"), GoldHi = Hex("#ffe89a"),
        BedRim = Hex("#6fa0d8"), BedRimHi = Hex("#91b9e8"), BedRimDk = Hex("#5585bd"),
        Card = Hex("#c99459"), CardHi = Hex("#ddb07a"), CardDk = Hex("#a8743f"), CardIn = Hex("#7a4f28"), Tape = Hex("#ead6ab"),
        Pot = Hex("#c8643c"), PotHi = Hex("#e07d52"), PotDk = Hex("#9c4a2a"), Soil = Hex("#5a3a28"),
        Grass = Hex("#5fbf4f"), GrassDk = Hex("#3f9a3a"), GrassHi = Hex("#8bd66c");

    /// <summary>The furniture behind the cats. <paramref name="time"/> swings the hanging toys, <paramref name="shake"/> (0..1) the grass.</summary>
    public static Canvas Back(DecorKind k, double time, double shake = 0)
    {
        if (k == DecorKind.XmasTree) return FestiveShapes.Tree(time, shake, 0, front: false);
        if (k == DecorKind.Gift) return FestiveShapes.Gift(time, shake, 0, front: false);
        if (k == DecorKind.Snowman) return FestiveShapes.Snowman(time, shake);
        var (w, h) = Size(k);
        var c = new Canvas(w, h);
        switch (k)
        {
            case DecorKind.CatTree:
            {
                c.Rect(-20, 0, 20, 4, Carpet); c.Rect(-20, 3, 20, 4, CarpetHi);
                for (int y = 4; y < 90; y++) { c.Rect(-3, y, 3, y + 1, y % 3 == 0 ? SisalDk : Sisal); }
                foreach (var (x0, x1, y) in Shelves(k).Take(2))
                {
                    c.Rect(x0, y - 4, x1, y, Shelf); c.Rect(x0, y - 1, x1, y, ShelfHi); c.Rect(x0, y - 4, x1, y - 3, ShelfDk);
                }
                // Cushioned top: a pink rim around a cream cushion the cat lies in.
                c.Rect(-22, 84, 22, 90, Shelf); c.Rect(-22, 84, 22, 85, ShelfDk);
                c.Rect(-21, 90, 21, 92, Cushion); c.Rect(-15, 90, 15, 91, CushionDk);
                c.Rect(-24, 89, -19, 94, Rim); c.Rect(19, 89, 24, 94, Rim); c.Rect(-24, 93, -19, 94, RimHi); c.Rect(19, 93, 24, 94, RimHi);
                Dangle(c, 23, 55, 12, time, Pom, PomHi);
                break;
            }
            case DecorKind.Bed:
                c.Rect(-22, 0, 22, 7, BedRim); c.Rect(-21, 6, 21, 7, BedRimHi); c.Rect(-22, 0, 22, 1, BedRimDk);
                c.Rect(-18, 2, 18, 5, Cushion); c.Rect(-18, 2, 18, 3, CushionDk);
                c.Rect(-22, 7, -17, 9, BedRim); c.Rect(17, 7, 22, 9, BedRim); c.Rect(-22, 8, -17, 9, BedRimHi); c.Rect(17, 8, 22, 9, BedRimHi);
                break;
            case DecorKind.Box:
                // Inside back wall and the far flap; the front panel is drawn by Front so a cat inside shows only its head.
                c.Rect(-18, 2, 18, 18, CardIn);
                c.Rect(-18, 18, 18, 20, CardDk);
                c.Rect(-20, 18, -13, 22, Card); c.Rect(13, 18, 20, 22, Card);
                DrawBoxFront(c);
                break;
            case DecorKind.Scratcher:
                c.Rect(-11, 0, 11, 4, Carpet); c.Rect(-11, 3, 11, 4, CarpetHi);
                for (int y = 4; y < 34; y++) c.Rect(-3, y, 3, y + 1, y % 3 == 0 ? SisalDk : Sisal);
                c.Rect(-6, 34, 6, 38, Shelf); c.Rect(-6, 37, 6, 38, ShelfHi);
                Dangle(c, 5, 34, 10, time, Gold, GoldHi);
                break;
            case DecorKind.CatGrass:
            {
                c.Rect(-7, 1, 7, 10, Pot); c.Rect(-6, 0, 6, 1, PotDk); c.Rect(-8, 8, 8, 10, PotHi); c.Rect(-5, 2, -3, 8, PotHi);
                c.Rect(-6, 10, 6, 11, Soil);
                int[] tall = [6, 9, 7, 10, 8, 9, 6, 8, 10, 7, 9, 6];
                for (int i = 0; i < 12; i++)
                {
                    int x = -6 + i, top = 11 + tall[i];
                    int sway = (int)Math.Round(Math.Sin(time * 1.3 + i) * .6 + shake * Math.Cos(time * 16 + i * .35) * 2.2);
                    for (int y = 11; y < top; y++) c.Set(x + (y > top - 3 ? sway : y > top - 6 ? sway / 2 : 0), y, i % 3 == 0 ? GrassDk : y > top - 3 ? GrassHi : Grass);
                }
                break;
            }
        }
        c.AddOutline();
        return c;
    }

    /// <summary>A piece of furniture as it is now: the balls left on the tree, the lid of the present.</summary>
    public static Canvas Back(Decor d, double time) => d.Kind switch
    {
        DecorKind.XmasTree => FestiveShapes.Tree(time, d.Shake, d.Fallen, front: false),
        DecorKind.Gift => FestiveShapes.Gift(time, d.Shake, d.Open, front: false),
        _ => d.Balls is { } b ? FestiveShapes.Rolled(b, d.Tint, time, d.Shake) : Back(d.Kind, time, d.Shake),
    };

    /// <summary>The part of it in front of a cat inside.</summary>
    public static Canvas? Front(Decor d, double time) => d.Kind switch
    {
        DecorKind.XmasTree => FestiveShapes.Tree(time, d.Shake, d.Fallen, front: true),
        DecorKind.Gift => FestiveShapes.Gift(time, d.Shake, d.Open, front: true),
        _ => Front(d.Kind),
    };

    /// <summary>The part drawn in front of the cats (the box has one that never changes).</summary>
    public static Canvas? Front(DecorKind k)
    {
        if (k != DecorKind.Box) return null;
        var (w, h) = Size(k);
        var c = new Canvas(w, h);
        DrawBoxFront(c);
        c.AddOutline();
        return c;
    }

    static void DrawBoxFront(Canvas c)
    {
        c.Rect(-20, 0, 20, 16, Card); c.Rect(-20, 15, 20, 16, CardHi); c.Rect(-20, 0, 20, 1, CardDk);
        c.Rect(-3, 0, 3, 16, Tape);
        c.Rect(-20, 16, -6, 18, CardHi); c.Rect(6, 16, 20, 18, CardHi);
        c.Rect(-15, 5, -8, 6, CardDk); c.Rect(9, 9, 15, 10, CardDk);
    }

    /// <summary>A pom-pom on a thread hanging from (x, y), swinging a little.</summary>
    static void Dangle(Canvas c, int x, int y, int len, double time, uint col, uint hi)
    {
        double a = Math.Sin(time * 2.1) * .35;
        for (int i = 1; i <= len; i++) c.Set(x + (int)Math.Round(Math.Sin(a) * i), y - i, Thread);
        int bx = x + (int)Math.Round(Math.Sin(a) * (len + 2)), by = y - len - 2;
        c.Rect(bx - 2, by - 1, bx + 2, by + 2, col); c.Rect(bx - 1, by - 2, bx + 1, by + 3, col); c.Set(bx - 1, by + 1, hi);
    }
}

public sealed partial class CatWorld
{
    /// <summary>Most furniture at once.</summary>
    public const int MaxDecor = 12;

    /// <summary>How much there may be at once in this world: more than <see cref="MaxDecor"/> for one with several pages, each with its own.</summary>
    public int DecorLimit { get; set; } = MaxDecor;
    int _order;

    readonly List<Decor> _decor = [];
    readonly Dictionary<string, Span> _decorSpans = [];
    int _nextDecor = 1;
    static readonly Regex DecorId = new("^[a-z0-9-]{1,24}$", RegexOptions.CultureInvariant);

    /// <summary>The cat furniture, in the order it was added.</summary>
    public IReadOnlyList<Decor> Furniture => _decor;

    /// <summary>
    /// Puts a piece of furniture on the floor at x (null = a free place on the main screen). Returns null when there are
    /// already <see cref="MaxDecor"/>. Cats find it by themselves.
    /// </summary>
    public Decor? AddDecor(DecorKind kind, double? x = null, string? id = null)
    {
        if (_decor.Count(d => !IsSeasonal(d.Id) && !d.IsRolled) >= DecorLimit && !(id is not null && IsSeasonal(id)) || !Enum.IsDefined(kind)) return null;
        if (id is null || !DecorId.IsMatch(id) || _decor.Any(d => d.Id == id))
        {
            do id = "d" + _nextDecor++; while (_decor.Any(d => d.Id == id));
        }
        var dec = new Decor(id, kind, this) { X = x is double v && double.IsFinite(v) ? v : FreeDecorX(kind), Order = _order++ };
        _decor.Add(dec);
        LayoutDecor(dec);
        RebuildAll();
        return dec;
    }

    /// <summary>Moves furniture to x on the floor under it; cats on its shelves ride along, a cat inside a box stays inside.</summary>
    public void MoveDecor(Decor dec, double x)
    {
        if (!_decor.Contains(dec) || !double.IsFinite(x)) return;
        double ox = dec.X, oy = dec.Y;
        var ids = dec.Spans.Select(s => s.Id).ToHashSet();
        dec.X = x;
        LayoutDecor(dec);
        RebuildAll();
        double dx = dec.X - ox, dy = dec.Y - oy;
        foreach (var c in _cats)
        {
            if ((c.PlatformId is { } p && ids.Contains(p)) || c.InBox == dec)
            {
                c.X += dx;
                if (c.InBox == dec) c.Y += dy;
            }
        }
    }

    /// <summary>Takes furniture away: cats on its shelves fall, a cat in the box is left sitting on the floor.</summary>
    public bool RemoveDecor(Decor dec)
    {
        if (!_decor.Remove(dec)) return false;
        foreach (var s in dec.Spans) _decorSpans.Remove(s.Id);
        dec.Spans.Clear();
        foreach (var c in _cats) if (c.InBox == dec) c.InBox = null;
        dec.Occupant = null;
        RebuildAll();
        return true;
    }

    public void ClearDecor()
    {
        foreach (var d in _decor.ToArray()) RemoveDecor(d);
    }

    /// <summary>The layout to save (ids, kinds, places).</summary>
    public IReadOnlyList<DecorPlacement> SaveDecor() => _decor.Where(d => !d.IsRolled).Select(d => new DecorPlacement(d.Id, d.Kind, Math.Round(d.X, 1))).ToList();

    /// <summary>Replaces the furniture with a saved layout. Unknown kinds and bad places are skipped; at most <see cref="MaxDecor"/>.</summary>
    public void LoadDecor(IEnumerable<DecorPlacement>? items)
    {
        ClearDecor();
        foreach (var it in items ?? [])
        {
            if (it is null || !Enum.IsDefined(it.Kind) || !double.IsFinite(it.X)) continue;
            if (IsSeasonal(it.Id))
            {
                // The theme's own pieces: remember the place, and put them out only while the theme is on.
                _seasonPlaces[it.Id] = it.X;
                if (_season == Season.None) continue;
            }
            if (AddDecor(it.Kind, it.X, it.Id) is null) break;
        }
    }

    /// <summary>The layout as JSON, e.g. for the host's settings file: [{"Id":"d1","Kind":"CatTree","X":960}, ...].</summary>
    public static string DecorToJson(IEnumerable<DecorPlacement> items)
    {
        using var ms = new MemoryStream();
        using (var j = new Utf8JsonWriter(ms))
        {
            j.WriteStartArray();
            foreach (var it in items.Where(i => i is not null && Enum.IsDefined(i.Kind) && double.IsFinite(i.X)).Take(MaxDecor))
            {
                j.WriteStartObject();
                j.WriteString("Id", it.Id);
                j.WriteString("Kind", it.Kind.ToString());
                j.WriteNumber("X", Math.Round(it.X, 1));
                j.WriteEndObject();
            }
            j.WriteEndArray();
        }
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>
    /// Reads a layout saved by <see cref="DecorToJson"/>. Items with an unknown kind or a bad place are skipped, at most
    /// <see cref="MaxDecor"/> are kept, and anything unreadable gives an empty layout. Bad ids are replaced when loaded.
    /// </summary>
    public static IReadOnlyList<DecorPlacement> DecorFromJson(string? json)
    {
        var list = new List<DecorPlacement>();
        if (string.IsNullOrWhiteSpace(json) || json.Length > 16_000) return list;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 4 });
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                if (list.Count >= MaxDecor) break;
                if (e.ValueKind != JsonValueKind.Object) continue;
                if (!e.TryGetProperty("Kind", out var k) || k.ValueKind != JsonValueKind.String) continue;
                string? name = k.GetString();
                if (name is null || !Enum.GetNames<DecorKind>().Contains(name)) continue;
                var kind = Enum.Parse<DecorKind>(name);
                if (!e.TryGetProperty("X", out var xe) || xe.ValueKind != JsonValueKind.Number || !xe.TryGetDouble(out var x) || !double.IsFinite(x)) continue;
                string id = e.TryGetProperty("Id", out var ie) && ie.ValueKind == JsonValueKind.String ? ie.GetString() ?? "" : "";
                list.Add(new DecorPlacement(id, kind, x));
            }
        }
        catch (JsonException)
        {
            list.Clear();
        }
        return list;
    }

    /// <summary>A place on the main floor, away from other furniture and the edges.</summary>
    double FreeDecorX(DecorKind kind)
    {
        var g = FloorInView;
        double w = DecorShapes.Size(kind).W * 3 * _scale;
        double best = (g.X0 + g.X1) / 2, bestGap = -1;
        for (int i = 0; i < 24; i++)
        {
            double x = g.X0 + w + Rng.NextDouble() * Math.Max(1, g.X1 - g.X0 - 2 * w);
            double gap = _decor.Count == 0 ? 1e9 : _decor.Min(d => Math.Abs(d.X - x) - (d.Width + w) / 2);
            if (gap > bestGap) { bestGap = gap; best = x; }
        }
        return best;
    }

    /// <summary>Puts the item on the floor under it (inside its edges) and rebuilds its shelves.</summary>
    void LayoutDecor(Decor dec)
    {
        foreach (var s in dec.Spans) _decorSpans.Remove(s.Id);
        dec.Spans.Clear();
        dec.Pixel = 3 * _scale;
        var g = GroundAt(dec.X);
        double half = dec.Width / 2;
        dec.X = g.EdgeX1 - g.EdgeX0 > 2 * half ? M.Clamp(dec.X, g.EdgeX0 + half, g.EdgeX1 - half) : (g.EdgeX0 + g.EdgeX1) / 2;
        dec.Y = dec.Aloft ? Math.Min(dec.Y, g.Y) : g.Y;
        dec.Monitor = g.Monitor;
        var shelves = DecorShapes.Shelves(dec.Kind);
        for (int i = 0; i < shelves.Length; i++)
        {
            var (x0, x1, y) = shelves[i];
            var s = new Span
            {
                Id = $"decor:{dec.Id}:{i}", Kind = SurfaceKind.Decor, EdgeX0 = dec.X + x0 * dec.Pixel, EdgeX1 = dec.X + x1 * dec.Pixel,
                Y = dec.Y - y * dec.Pixel, Monitor = g.Monitor, Decor = dec, Level = i,
            };
            s.X0 = s.EdgeX0 + 4; s.X1 = s.EdgeX1 - 4;
            dec.Spans.Add(s);
            _decorSpans[s.Id] = s;
        }
    }

    void RelayoutDecor()
    {
        foreach (var d in _decor) LayoutDecor(d);
    }

    /// <summary>A platform reported by the host or a furniture shelf.</summary>
    internal Span? Plat(string? id) => id is null ? null : _plats.TryGetValue(id, out var p) ? p : _decorSpans.GetValueOrDefault(id);

    /// <summary>Furniture of a kind on the cat's floor, nearest first, within reach.</summary>
    IEnumerable<Decor> DecorNear(Cat c, DecorKind kind, double within = 1400)
    {
        var g = GroundAt(c.X);
        return _decor.Where(d => d.Kind == kind && GroundAt(d.X) == g && Math.Abs(d.X - c.X) < within && Close(d.X)).OrderBy(d => Math.Abs(d.X - c.X));
    }

    // ------------------------------------------------------------------ favourite spots

    /// <summary>Sends a cat to furniture: onto a shelf or bed (<paramref name="spanId"/>), or into a box / to a post or grass pot (null).</summary>
    internal void GoToSpot(Cat c, Decor dec, string? spanId, CatState then)
    {
        SetState(c, CatState.GoTo);
        c.Data.Dec = dec; c.Data.Target = spanId; c.Data.Then = then;
    }

    bool Busy(Decor dec, Cat c) => _cats.Any(o => o != c && (o.Data.Dec == dec && o.State is CatState.GoTo or CatState.Tree
        || o.State is CatState.Scratch or CatState.Nibble && Math.Abs(o.X - dec.X) < dec.Width * 1.5));

    bool SpanFree(string id, Cat c) => !_cats.Any(o => o != c && (o.PlatformId == id || o.State == CatState.GoTo && o.Data.Target == id));

    /// <summary>The choices furniture adds for a cat on the floor (weights as in <see cref="Choose"/>).</summary>
    void AddSpots(Cat c, Action<CatState, double, Action?> add, double calm)
    {
        if (_decor.Count == 0) return;
        var n = c.Needs; var P = c.Profile;
        if (DecorNear(c, DecorKind.CatTree).FirstOrDefault(t => t.Spans.Count > 0 && SpanFree(t.Spans[^1].Id, c)) is { } tree)
        {
            var then = Pick(CatState.Loaf, CatState.Sit, CatState.Groom, n.Energy < 60 ? CatState.Sleep : CatState.Loaf);
            add(CatState.GoTo, .45 * (.3 + P.Curious) * (n.Energy > 30 ? 1 : .3) * calm, () => GoToSpot(c, tree, tree.Spans[^1].Id, then));
        }
        if (DecorNear(c, DecorKind.Bed).FirstOrDefault(b => b.Spans.Count > 0 && SpanFree(b.Spans[0].Id, c)) is { } bed)
        {
            var then = n.Energy < 70 ? CatState.Sleep : Pick(CatState.Loaf, CatState.Knead);
            add(CatState.GoTo, .3 * (.5 + P.Lazy), () => GoToSpot(c, bed, bed.Spans[0].Id, then));
        }
        if (Time >= c.NoBoxUntil && DecorNear(c, DecorKind.Box).FirstOrDefault(b => b.Occupant is null && !Busy(b, c)) is { } box)
        {
            var then = Pick(CatState.Sit, CatState.Loaf, CatState.Sit, n.Energy < 50 ? CatState.Sleep : CatState.Loaf);
            add(CatState.GoTo, .5 * (.4 + P.Curious), () => GoToSpot(c, box, null, then));
        }
        if (Time >= c.NoBoxUntil && DecorNear(c, DecorKind.Gift).FirstOrDefault(b => b.Occupant is null && !Busy(b, c)) is { } gift)
        {
            var then = Pick(CatState.Hide, CatState.Hide, CatState.Sit, CatState.Loaf);
            add(CatState.GoTo, .6 * (.4 + P.Curious), () => GoToSpot(c, gift, null, then));
        }
        if (DecorNear(c, DecorKind.XmasTree).FirstOrDefault(t => !Busy(t, c)) is { } xmas)
        {
            add(CatState.GoTo, .7 * (.35 + P.Play) * (n.Energy > 25 ? 1 : .3) * calm, () => GoToSpot(c, xmas, null, CatState.Tree));
            if (Time >= c.NoBoxUntil && xmas.Occupant is null)
                add(CatState.GoTo, .45 * (.3 + P.Curious) * (n.Energy > 30 ? 1 : .3) * calm, () => GoToSpot(c, xmas, null, Pick(CatState.Sit, CatState.Sit, CatState.Loaf)));
        }
        if (DecorNear(c, DecorKind.Snowman).FirstOrDefault(d => !Busy(d, c)) is { } man)
            add(CatState.GoTo, .2 * (.4 + P.Curious), () => GoToSpot(c, man, null, Pick(CatState.Sit, CatState.Idle, CatState.Loaf)));
        if (DecorNear(c, DecorKind.Scratcher).FirstOrDefault(d => !Busy(d, c)) is { } post)
            add(CatState.GoTo, .35 * (.4 + P.Play) * calm, () => GoToSpot(c, post, null, CatState.Scratch));
        if (DecorNear(c, DecorKind.CatGrass).FirstOrDefault(d => !Busy(d, c)) is { } grass)
            add(CatState.GoTo, GrassWish(c), () => GoToSpot(c, grass, null, CatState.Nibble));
    }

    /// <summary>A free place to nap on this floor: a bed, a box or the top of a cat tree.</summary>
    (Decor Dec, string? SpanId)? RestSpot(Cat c)
    {
        var list = new List<(Decor, string?)>();
        foreach (var b in DecorNear(c, DecorKind.Bed)) if (b.Spans.Count > 0 && SpanFree(b.Spans[0].Id, c)) list.Add((b, b.Spans[0].Id));
        if (Time >= c.NoBoxUntil)
            foreach (var b in DecorNear(c, DecorKind.Box).Concat(DecorNear(c, DecorKind.Gift))) if (b.Occupant is null && !Busy(b, c)) list.Add((b, null));
        foreach (var t in DecorNear(c, DecorKind.CatTree)) if (t.Spans.Count > 0 && SpanFree(t.Spans[^1].Id, c)) list.Add((t, t.Spans[^1].Id));
        return list.Count == 0 ? null : list[Rng.Next(list.Count)];
    }

    /// <summary>GoTo, per frame on a surface: walk, crouch, hop (shelf by shelf up a cat tree). True when done or given up.</summary>
    bool UpdGoTo(Cat c, double dt)
    {
        var d = c.Data;
        d.Wait += dt;
        if (d.Dec is not { } dec || !_decor.Contains(dec) || d.Wait > 25) return true;
        if (d.Jumped) return false;
        var s = SurfOf(c);
        double far(double tx) => c.K * (Math.Abs(tx - c.X) > 150 ? 40 : 14);
        switch (dec.Kind)
        {
            case DecorKind.XmasTree when d.Then == CatState.Tree:
            {
                if (c.PlatformId is not null) return true;
                if (d.Side == 0)
                {
                    // The near side, or the other one when its low glass balls are gone.
                    d.Side = c.X < dec.X ? -1 : 1;
                    if (LowBall(dec, d.Side) < 0 && LowBall(dec, -d.Side) >= 0) d.Side = -d.Side;
                }
                int ball = LowBall(dec, d.Side);
                double tx = dec.X + d.Side * ((ball < 0 ? 24 : Math.Abs(FestiveShapes.Baubles[ball].X)) * dec.Pixel + (c.D.Bl + c.D.Rh * .7) * c.K);
                if (!Go(c, tx, far(tx), dt)) return false;
                c.Facing = -d.Side;
                c.After = d.Then;
                return true;
            }
            case DecorKind.Box:
            case DecorKind.Gift:
            case DecorKind.XmasTree:
            {
                if (c.InBox == dec) { c.After = d.Then; return true; }
                if ((dec.Occupant is not null && dec.Occupant != c) || c.PlatformId is not null) return true;
                bool tree = dec.Kind == DecorKind.XmasTree;
                int side = c.X < dec.X ? -1 : 1;
                double lx = dec.X + side * (dec.Width / 2 + c.Half * (tree ? .3 : .7));
                if (!d.At)
                {
                    if (Go(c, lx, far(lx), dt)) { d.At = true; c.T = 0; }
                    return false;
                }
                c.Facing = -side;
                if (c.T > (dec.Kind == DecorKind.Gift ? .55 : .35))
                {
                    d.Jumped = true;
                    JumpTo(c, dec.X, dec.Y - BoxFloor(dec, c), tree ? .55 : .42);
                    c.IntoBox = dec;
                }
                return false;
            }
            case DecorKind.Snowman:
            {
                if (c.PlatformId is not null) return true;
                int side = c.X < dec.X ? -1 : 1;
                double tx = dec.X + side * (dec.Width / 2 + c.Half * .8);
                if (!Go(c, tx, far(tx), dt)) return false;
                c.Facing = -side;
                c.After = d.Then;
                return true;
            }
            case DecorKind.Scratcher:
            case DecorKind.CatGrass:
            {
                if (c.PlatformId is not null) return true;
                int side = c.X < dec.X ? -1 : 1;
                double tx = dec.X + side * ((c.D.Bl + c.D.Rh * .9) * c.K + (dec.Kind == DecorKind.Scratcher ? 3 : 2) * dec.Pixel);
                if (!Go(c, tx, far(tx), dt)) return false;
                c.Facing = -side;
                c.After = d.Then;
                return true;
            }
            default:
            {
                if (Plat(d.Target) is not { } target) return true;
                if (c.PlatformId == target.Id) { c.After = d.Then; return true; }
                // The next shelf up: the lowest one above the cat within one hop, not above the goal.
                Span? next = null;
                foreach (var q in dec.Spans)
                {
                    double rise = s.Y - q.Y;
                    if (rise < 2 * dec.Pixel || rise > 40 * dec.Pixel || q.Y < target.Y - 1) continue;
                    if (next is null || q.Y > next.Y) next = q;
                }
                if (next is null) return true;
                double mid = (next.EdgeX0 + next.EdgeX1) / 2;
                int side = c.X < mid ? -1 : 1;
                double lx = side < 0 ? next.EdgeX0 - 24 : next.EdgeX1 + 24;
                if (!d.At)
                {
                    if (Go(c, lx, far(lx), dt)) { d.At = true; c.T = 0; }
                    return false;
                }
                c.Facing = mid > c.X ? 1 : -1;
                if (c.T > .35)
                {
                    d.Jumped = true;
                    double inset = Math.Min(12, next.Width * .25), up = s.Y - next.Y;
                    double T = up < 30 ? .3 : M.Clamp(.45 + up / 1100, .45, .75);
                    JumpTo(c, M.Clamp(c.X + c.Facing * 50, next.EdgeX0 + inset, next.EdgeX1 - inset), next.Y, T);
                }
                return false;
            }
        }
    }

    void UpdateOccupants()
    {
        foreach (var d in _decor)
        {
            if (d.Kind is DecorKind.Box or DecorKind.Gift or DecorKind.XmasTree)
            {
                if (d.Occupant is { } o && (o.InBox != d || !_cats.Contains(o))) d.Occupant = null;
            }
            else if (d.Kind == DecorKind.Bed)
            {
                string id = d.Spans.Count > 0 ? d.Spans[0].Id : "";
                d.Occupant = _cats.FirstOrDefault(c => c.PlatformId == id && !c.IsAirborne);
            }
        }
    }
}
