using CatPet.Engine;
using Xunit;

namespace CatPet.Engine.Tests;

/// <summary>Hats and scarves on sprite models (the AI-drawn cat).</summary>
public class OutfitTests
{
    static string PackPath => Path.Combine(FindRoot(), "design", "cat", "packs", "moji-ai.auracat");

    static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "design", "cat", "packs"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("design/cat/packs");
    }

    internal static readonly ModelPack Pack = ModelPack.LoadZip(PackPath);

    static CatProfile Own(Action<CatProfile>? change = null)
    {
        var p = new CatProfile { Model = Pack.Id };
        Pack.ApplyOwnColors(p);
        change?.Invoke(p);
        return p;
    }

    static SpriteSkin Skin(ModelPack pack, CatProfile p) => new(pack, new Palette(p), p);

    public static TheoryData<string> AllHats()
    {
        var d = new TheoryData<string>();
        foreach (var h in CatProfile.Hats[1..]) d.Add(h);
        return d;
    }

    [Fact]
    public void Every_hat_in_the_list_can_be_drawn() =>
        Assert.Equal(CatProfile.Hats[1..].Order(), Outfit.Drawn.Order());

    [Fact]
    public void Without_an_outfit_the_frames_are_the_packs_own()
    {
        var skin = Skin(Pack, Own());
        foreach (var a in Pack.Animations.Values)
            for (int i = 0; i < a.Frames.Count; i++) Assert.Equal(a.Frames[i], skin.Frame(a, i));
    }

    [Theory]
    [MemberData(nameof(AllHats))]
    public void A_hat_sits_on_the_head_in_every_frame(string hat)
    {
        var skin = Skin(Pack, Own(p => { p.Hat = hat; p.Acc = "#3d7bff"; }));
        foreach (var a in Pack.Animations.Values)
            for (int i = 0; i < a.Frames.Count; i++)
            {
                var (before, after) = (a.Frames[i], skin.Frame(a, i));
                var spot = Outfit.SpotOf(Pack, a, i);
                Assert.True(spot is not null, $"{a.Name} {i}: no head found");
                int n = 0, onCat = 0;
                for (int k = 0; k < after.Length; k++)
                {
                    if (before[k] == after[k]) continue;
                    n++;
                    if (before[k] >> 24 != 0) onCat++;
                    double dx = k % Pack.CellW - spot!.Value.X, dy = k / Pack.CellW - spot.Value.Y;
                    Assert.True(Math.Abs(dx) < 15 && dy is > -18 and < 9, $"{a.Name} {i}: {hat} painted {dx:0},{dy:0} from the head");
                }
                Assert.True(n > 45, $"{a.Name} {i}: only {n} pixels of the {hat}");
                Assert.True(onCat >= 8, $"{a.Name} {i}: the {hat} floats ({onCat} pixels on the cat)");
            }
    }

    [Fact]
    public void A_hat_does_not_jump_about_between_frames()
    {
        foreach (var name in new[] { "idle", "walk", "sit", "loaf", "sleep", "held", "lookup" })
        {
            var a = Pack.Animations[name];
            for (int i = 1; i < a.Frames.Count; i++)
            {
                var (p, q) = (Outfit.SpotOf(Pack, a, i - 1)!.Value, Outfit.SpotOf(Pack, a, i)!.Value);
                Assert.True(Math.Abs(p.X - q.X) <= 3 && Math.Abs(p.Y - q.Y) <= 3, $"{name} {i}: from {p} to {q}");
            }
        }
    }

    [Fact]
    public void The_scarf_covers_the_collar_in_every_frame()
    {
        var collar = Pack.Recolor.Where(kv => kv.Value == "collar").Select(kv => kv.Key).ToHashSet();
        var skin = Skin(Pack, Own(p => { p.Scarf = true; p.Acc = "#3d7bff"; }));
        uint blue = new Palette(Own(p => p.Acc = "#3d7bff")).Acc.Pack();
        foreach (var a in Pack.Animations.Values)
            for (int i = 0; i < a.Frames.Count; i++)
            {
                var spot = Outfit.SpotOf(Pack, a, i)!.Value;
                var f = skin.Frame(a, i);
                Assert.True(f.Count(c => c == blue) >= 12, $"{a.Name} {i}: hardly any scarf");
                // Red that is left is a mouth or a stray pixel near the face, not a line of collar under the scarf.
                int left = 0;
                for (int k = 0; k < f.Length; k++)
                    if (f[k] >> 24 != 0 && collar.Contains(f[k] & 0xFFFFFF) && k / Pack.CellW > spot.Y + 14) left++;
                Assert.True(left <= 3, $"{a.Name} {i}: {left} collar pixels show");
            }
    }

    [Fact]
    public void The_scarf_never_hangs_below_the_floor()
    {
        var skin = Skin(Pack, Own(p => p.Scarf = true));
        foreach (var a in Pack.Animations.Values.Where(a => a.Name is not ("held" or "jump")))
            for (int i = 0; i < a.Frames.Count; i++)
            {
                int Low(uint[] f) { int k = f.Length - 1; while (f[k] >> 24 == 0) k--; return k / Pack.CellW; }
                Assert.True(Low(skin.Frame(a, i)) <= Math.Max(Low(a.Frames[i]), Pack.AnchorY) + 1, $"{a.Name} {i}");
            }
    }

    [Fact]
    public void Hats_take_the_accent_colour_and_keep_the_coat_colour()
    {
        var p = Own(q => { q.Hat = "beanie"; q.Acc = "#2fb37a"; q.Base = "#9ca4ae"; });
        var pal = new Palette(p);
        var f = Skin(Pack, p).Frame(Pack.Animations["sit"], 0);
        Assert.Contains(pal.Acc.Pack(), f);
        Assert.Contains(pal.B[1], f);
    }

    [Fact]
    public void A_pose_it_cannot_read_gets_no_hat_instead_of_a_misplaced_one()
    {
        var pack = ModelPack.LoadZip(PackPath);
        // The head on the left in one frame and on the right in the next: not a real movement.
        var sit = pack.Animations["sit"];
        var moved = new uint[sit.Frames[1].Length];
        for (int y = 0; y < pack.CellH; y++)
            for (int x = 0; x + 25 < pack.CellW; x++) moved[y * pack.CellW + x] = sit.Frames[1][y * pack.CellW + x + 25];
        sit.Frames[1] = moved;
        var skin = Skin(pack, Own(p => p.Hat = "santa"));
        for (int i = 0; i < 4; i++) Assert.Equal(sit.Frames[i], skin.Frame(sit, i));
        // The pack can say where the head is: then the hat goes there.
        sit.Points = [new AttachPoint(57, 27, 0, 0, 0), new AttachPoint(33, 28, 0, 0, 0), new AttachPoint(57, 28, 0, 0, 0), new AttachPoint(56, 28, 0, 0, 0)];
        skin = Skin(pack, Own(p => p.Hat = "santa"));
        for (int i = 0; i < 4; i++) Assert.NotEqual(sit.Frames[i], skin.Frame(sit, i));
    }

    [Fact]
    public void The_scarf_goes_where_the_pack_says_the_neck_is()
    {
        var pack = ModelPack.LoadZip(PackPath);
        var sit = pack.Animations["sit"];
        sit.Points = [new AttachPoint(57, 27, 0, 56, 45)];
        var p = Own(q => { q.Scarf = true; q.Acc = "#3d7bff"; });
        var f = Skin(pack, p).Frame(sit, 0);
        uint blue = new Palette(p).Acc.Pack();
        var at = Enumerable.Range(0, f.Length).Where(k => f[k] == blue).Select(k => (X: k % pack.CellW, Y: k / pack.CellW)).ToList();
        Assert.InRange(at.Count, 15, 80);
        Assert.All(at, q => Assert.True(Math.Abs(q.X - 56) <= 8 && q.Y is >= 41 and <= 56, $"scarf at {q}"));
    }

    [Fact]
    public void Ready_made_outfits_can_be_put_on_and_recognised()
    {
        foreach (var o in CatProfile.Outfits)
        {
            var p = Own(q => q.Name = "Test");
            string coat = p.Base;
            Assert.True(p.Wear(o.Key));
            Assert.Equal((o.Hat, o.Scarf, o.Key), (p.Hat, p.Scarf, p.Wearing));
            Assert.Equal((coat, "Test"), (p.Base, p.Name));
            Assert.Equal((p.Hat, p.Scarf, p.Acc), (p.Sanitized().Hat, p.Sanitized().Scarf, p.Sanitized().Acc));
        }
        var x = Own();
        Assert.False(x.Wear("nope"));
        x.Hat = "santa"; x.Acc = "#112233";
        Assert.Null(x.Wearing);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("th")]
    public void Every_hat_and_outfit_has_a_name(string lang)
    {
        using var _ = Lang.Use(lang);
        foreach (var h in CatProfile.Hats) Assert.True(CatProfile.Labels.ContainsKey(h), h);
        Assert.All(CatProfile.Outfits, o => Assert.NotEmpty(o.Name));
        Assert.Equal(CatProfile.Outfits.Length, CatProfile.Outfits.Select(o => o.Name).Distinct().Count());
    }

    [Fact]
    public void Drawn_cats_wear_every_hat_too()
    {
        foreach (var style in CatProfile.Styles)
        {
            var bare = CatPreview.Render(new CatProfile { Style = style }, "sit", .5);
            foreach (var hat in CatProfile.Hats[1..])
            {
                var f = CatPreview.Render(new CatProfile { Style = style, Hat = hat }, "sit", .5);
                Assert.False(f.Pixels.AsSpan().SequenceEqual(bare.Pixels), $"{style} {hat}");
            }
        }
    }
}
