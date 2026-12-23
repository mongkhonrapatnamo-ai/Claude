namespace CatPet.Engine;

/// <summary>
/// A sprite pack's frames recoloured and dressed for one cat's profile. Each frame is made when it is first shown, so changing a cat's
/// colours or clothes is instant even for big packs, and only the frames shown lately are kept, so a cat takes little memory.
/// </summary>
internal sealed class SpriteSkin
{
    public readonly ModelPack Pack;
    /// <summary><see cref="ModelPack.EatReach"/>, worked out once per skin.</summary>
    public readonly int? EatReach;
    /// <summary>Rows added above the cell for the hat, so it is not cut off where the head is near the top (in a jump). Frames are this much higher than the pack's cells.</summary>
    public readonly int Room;
    /// <summary>The memory a cat's frames may take: all of them for a pixel pack, a few poses' worth for a big smooth one.</summary>
    const int MaxBytes = 12 << 20;
    readonly Dictionary<(string Name, int I), LinkedListNode<Made>> _frames = [];
    readonly LinkedList<Made> _lately = [];
    readonly record struct Made((string Name, int I) Key, uint[] Px, (int X0, int Y0, int X1, int Y1) Bounds);
    readonly Dictionary<uint, uint> _map, _cache = [];
    readonly CatProfile _profile;
    readonly Palette _pal;
    readonly bool _dressed;
    readonly uint _outline;

    public SpriteSkin(ModelPack pack, Palette pal, CatProfile profile)
    {
        Pack = pack;
        EatReach = pack.EatReach();
        _pal = pal;
        _profile = profile.Clone();
        _map = pack.RecolorMode == "shade" ? BuildShadeMap(pack, pal, profile) : BuildMap(pack, pal);
        _dressed = profile.Hat != "none" || profile.Scarf;
        _outline = _dressed ? Outline(pack, _map, pal) : 0;
        Room = _dressed ? Outfit.RoomFor(pack, profile.Hat) : 0;
    }

    /// <summary>The colour of the pack's own outline on this cat, so hats and scarves are drawn with the same line.</summary>
    static uint Outline(ModelPack pack, Dictionary<uint, uint> map, Palette pal)
    {
        foreach (var (rgb, slot) in pack.Recolor)
            if (slot == "outline") return 0xFF000000 | map.GetValueOrDefault(rgb, rgb);
        return pal.Outline;
    }

    /// <summary>The memory this cat's frames take now.</summary>
    internal long Bytes => _lately.Sum(f => (long)f.Px.Length * sizeof(uint));

    /// <summary>The frame as this cat shows it: CellW × (CellH + <see cref="Room"/>) pixels. They are not changed afterwards.</summary>
    public uint[] Frame(SpriteAnimation a, int i) => Frame(a, i, out _);

    /// <summary>The same, with the part of it that is not clear.</summary>
    public uint[] Frame(SpriteAnimation a, int i, out (int X0, int Y0, int X1, int Y1) bounds)
    {
        var key = (a.Name, i);
        if (_frames.TryGetValue(key, out var node))
        {
            if (node != _lately.First) { _lately.Remove(node); _lately.AddFirst(node); }
            bounds = node.Value.Bounds;
            return node.Value.Px;
        }
        var f = a.Frames.Read(i, _map.Count == 0 ? null : Recolored);
        if (_dressed) f = Outfit.Dress(Pack, a, i, _map.Count == 0 ? f : a.Frames[i], f, _profile, _pal, _outline, Room);
        bounds = Raster.BoundsOf(f, Pack.CellW, Pack.CellH + Room);
        _frames[key] = _lately.AddFirst(new Made(key, f, bounds));
        while (_lately.Count > 1 && (long)_lately.Count * f.Length * sizeof(uint) > MaxBytes) { _frames.Remove(_lately.Last!.Value.Key); _lately.RemoveLast(); }
        return f;
    }

    /// <summary>Slot colour from the cat's palette (premultiplied, opaque).</summary>
    internal static uint SlotColor(Palette pal, string slot) => slot switch
    {
        "base+1" => pal.B[0], "base" => pal.B[1], "base-1" => pal.B[2], "base-2" => pal.B[3],
        "second+1" => pal.S[0], "second" => pal.S[1], "second-1" => pal.S[2], "second-2" => pal.S[3],
        "white+1" => pal.W[0], "white" => pal.W[1], "white-1" => pal.W[2], "white-2" => pal.W[3],
        "eye" => pal.Eye.Pack(), "eye2" => pal.Eye2.Pack(), "nose" => pal.Nose.Pack(), "collar" => pal.Col.Pack(),
        "acc" => pal.Acc.Pack(), "outline" => pal.Outline, "earin" => pal.EarIn, "earinfar" => pal.EarInFar,
        _ => 0,
    };

    static Dictionary<uint, uint> BuildMap(ModelPack pack, Palette pal)
    {
        var map = new Dictionary<uint, uint>();
        foreach (var (rgb, slot) in pack.Recolor)
        {
            uint to = SlotColor(pal, slot) & 0xFFFFFF;
            if (to != rgb) map[rgb] = to;
        }
        return map;
    }

    /// <summary>"shade" mode: every listed colour moves from its group's own colour to the cat's colour, keeping its shading.</summary>
    static Dictionary<uint, uint> BuildShadeMap(ModelPack pack, Palette pal, CatProfile p)
    {
        var own = pack.OwnColors();
        // Outline and inner ears are worked out from other colours: they move the way the cat's own works them out.
        var ownProfile = p.Clone();
        ModelPack.ApplyOwnColors(ownProfile, own);
        var ownPal = new Palette(ownProfile);
        var map = new Dictionary<uint, uint>();
        foreach (var (rgb, slot) in pack.Recolor)
        {
            var g = ModelPack.Group(slot);
            uint from;
            if (g is "outline" or "earin" or "earinfar") from = SlotColor(ownPal, g) & 0xFFFFFF;
            else if (!own.TryGetValue(g, out from)) continue;
            uint to = ShadeTarget(g, pal, p) & 0xFFFFFF;
            if (to == from) continue;
            uint c = Shift(rgb, from, to);
            // Without stripes, their dark shades and the shading along them only stay faintly: at full strength they are brown
            // spots on a white or grey coat.
            if (p.Pattern is ("solid" or "siamese") && g is ("base" or "second") && slot.Contains('-')) c = Mix(c, to, .7);
            if (c != rgb) map[rgb] = c;
        }
        return map;
    }

    /// <summary>The cat's colour for a group. Stripes vanish for a plain coat, white patches for no white, the collar when it is off.</summary>
    static uint ShadeTarget(string group, Palette pal, CatProfile p) => group switch
    {
        "second" => p.Pattern is "solid" or "siamese" ? pal.B[1] : pal.S[1],
        "white" => p.WhiteAmt < .05 && p.Pattern != "tuxedo" ? pal.B[1] : pal.W[1],
        "collar" => p.CollarOn ? pal.Col.Pack() : pal.B[1],
        _ => SlotColor(pal, group),
    };

    /// <summary>
    /// Moves colour c the way <paramref name="from"/> moves to <paramref name="to"/> (in hue, saturation and lightness), so lighter
    /// and darker shades of the group stay lighter and darker. c = from gives exactly to.
    /// </summary>
    internal static uint Shift(uint c, uint from, uint to)
    {
        var (hc, sc, lc) = Hsl(c); var (hf, sf, lf) = Hsl(from); var (ht, st, lt) = Hsl(to);
        double h = ht + (hc - hf);
        h -= Math.Floor(h);
        double s = sf > .05 ? st * sc / sf : st + (sc - sf);
        double l = lc <= lf ? (lf > 1e-6 ? lt * lc / lf : lt) : lt + (1 - lt) * (lc - lf) / Math.Max(1e-6, 1 - lf);
        return FromHsl(h, Math.Clamp(s, 0, 1), Math.Clamp(l, 0, 1));
    }

    static uint Mix(uint a, uint b, double t)
    {
        uint Ch(int sh) => (uint)Math.Round((a >> sh & 255) * (1 - t) + (b >> sh & 255) * t) << sh;
        return Ch(16) | Ch(8) | Ch(0);
    }

    static (double H, double S, double L) Hsl(uint c)
    {
        double r = (c >> 16 & 255) / 255.0, g = (c >> 8 & 255) / 255.0, b = (c & 255) / 255.0;
        double mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), l = (mx + mn) / 2, d = mx - mn;
        if (d < 1e-9) return (0, 0, l);
        double s = l > .5 ? d / (2 - mx - mn) : d / (mx + mn);
        double h = mx == r ? (g - b) / d + (g < b ? 6 : 0) : mx == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h / 6, s, l);
    }

    static uint FromHsl(double h, double s, double l)
    {
        double q = l < .5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        double Ch(double t)
        {
            t -= Math.Floor(t);
            return t < 1 / 6.0 ? p + (q - p) * 6 * t : t < .5 ? q : t < 2 / 3.0 ? p + (q - p) * (2 / 3.0 - t) * 6 : p;
        }
        uint B(double v) => (uint)Math.Clamp((int)Math.Round(v * 255), 0, 255);
        return s < 1e-9 ? B(l) << 16 | B(l) << 8 | B(l) : B(Ch(h + 1 / 3.0)) << 16 | B(Ch(h)) << 8 | B(Ch(h - 1 / 3.0));
    }

    /// <summary>The colour this cat has in place of a colour of the pack, with the same alpha. Colours within 6 levels per channel count as a match.</summary>
    uint Recolored(uint c)
    {
        if (c >> 24 == 0) return c;
        if (_cache.TryGetValue(c, out var o)) return o;
        var (r, g, b, a) = PngReader.Unpack(c);
        o = c;
        int best = 6 * 3 + 1;
        foreach (var (k, v) in _map)
        {
            int dr = Math.Abs(r - (int)(k >> 16 & 255)), dg = Math.Abs(g - (int)(k >> 8 & 255)), db = Math.Abs(b - (int)(k & 255));
            if (dr > 6 || dg > 6 || db > 6 || dr + dg + db >= best) continue;
            best = dr + dg + db;
            o = PngReader.Pack((int)(v >> 16 & 255), (int)(v >> 8 & 255), (int)(v & 255), a);
        }
        return _cache[c] = o;
    }
}
