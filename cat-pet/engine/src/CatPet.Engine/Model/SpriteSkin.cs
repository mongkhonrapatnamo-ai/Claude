namespace CatPet.Engine;

/// <summary>A sprite pack's frames recoloured for one cat's profile colours (shared with the pack when nothing changes).</summary>
internal sealed class SpriteSkin
{
    public readonly ModelPack Pack;
    readonly Dictionary<string, List<uint[]>> _frames = [];

    public SpriteSkin(ModelPack pack, Palette pal)
    {
        Pack = pack;
        var map = BuildMap(pack, pal);
        foreach (var (name, a) in pack.Animations)
            _frames[name] = map.Count == 0 ? a.Frames : a.Frames.Select(f => Apply(f, map)).ToList();
    }

    public uint[] Frame(SpriteAnimation a, int i) => _frames.TryGetValue(a.Name, out var l) && i < l.Count ? l[i] : a.Frames[i];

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

    /// <summary>Replaces mapped colours, keeping each pixel's alpha. Colours within 6 levels per channel count as a match.</summary>
    static uint[] Apply(uint[] src, Dictionary<uint, uint> map)
    {
        var dst = (uint[])src.Clone();
        var cache = new Dictionary<uint, uint>();
        for (int i = 0; i < dst.Length; i++)
        {
            uint c = dst[i];
            if (c >> 24 == 0) continue;
            if (!cache.TryGetValue(c, out var o))
            {
                var (r, g, b, a) = PngReader.Unpack(c);
                o = c;
                int best = 6 * 3 + 1;
                foreach (var (k, v) in map)
                {
                    int dr = Math.Abs(r - (int)(k >> 16 & 255)), dg = Math.Abs(g - (int)(k >> 8 & 255)), db = Math.Abs(b - (int)(k & 255));
                    if (dr > 6 || dg > 6 || db > 6 || dr + dg + db >= best) continue;
                    best = dr + dg + db;
                    o = PngReader.Pack((int)(v >> 16 & 255), (int)(v >> 8 & 255), (int)(v & 255), a);
                }
                cache[c] = o;
            }
            dst[i] = o;
        }
        return dst;
    }
}
