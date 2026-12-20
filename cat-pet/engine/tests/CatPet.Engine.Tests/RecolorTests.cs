using System.Text;
using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>"shade" recolouring: a pack drawn by an AI with many shades takes any coat colour and keeps its shading.</summary>
public class RecolorTests
{
    // One test colour per group, plus a darker fur shade and a darker stripe shade.
    const uint Fur = 0xfa9b3f, FurDark = 0xdb702c, Stripe = 0xca5a17, StripeDark = 0x993611,
        White = 0xfdf4db, Eye = 0x2c7e1c, Line = 0x39090a, Collar = 0xc14034, Nose = 0xc98068;
    static readonly uint[] Colors = [Fur, Fur, Fur, FurDark, Stripe, Stripe, StripeDark, White, White, Eye, Line, Collar, Nose];

    static ModelPack ShadePack(string mode = "shade")
    {
        var cell = new Bitmap32(96, 80);
        for (int i = 0; i < Colors.Length; i++) cell[10 + i, 40] = 0xFF000000 | Colors[i];
        var json = $$$"""
            {"format":1,"id":"shady","name":"shady","animations":{"idle":{"sheet":"idle.png","frames":1}},
             "recolorMode":"{{{mode}}}",
             "recolor":{"#fa9b3f":"base","#db702c":"base-1","#ca5a17":"second","#993611":"second-2","#fdf4db":"white",
                        "#2c7e1c":"eye","#39090a":"outline","#c14034":"collar","#c98068":"nose"}}
            """;
        return ModelPack.FromFiles(new Dictionary<string, byte[]> { ["pack.json"] = Encoding.UTF8.GetBytes(json), ["idle.png"] = cell.ToPng() });
    }

    static CatProfile Own(ModelPack pack, Action<CatProfile>? change = null)
    {
        var p = new CatProfile { Model = pack.Id };
        pack.ApplyOwnColors(p);
        change?.Invoke(p);
        return p;
    }

    /// <summary>The recoloured colour of each test pixel, in the order of <see cref="Colors"/>.</summary>
    static uint[] Paint(ModelPack pack, CatProfile p)
    {
        var skin = new SpriteSkin(pack, new Palette(p), p);
        var f = skin.Frame(pack.Animations["idle"], 0);
        return Colors.Select((_, i) => f[40 * 96 + 10 + i] & 0xFFFFFF).ToArray();
    }

    static uint Hex(string s) => uint.Parse(s.TrimStart('#'), System.Globalization.NumberStyles.HexNumber);
    static double Luma(uint c) => .299 * (c >> 16 & 255) + .587 * (c >> 8 & 255) + .114 * (c & 255);
    static void Near(uint want, uint got, int tol = 2)
    {
        for (int sh = 0; sh <= 16; sh += 8)
            Assert.True(Math.Abs((int)(want >> sh & 255) - (int)(got >> sh & 255)) <= tol, $"want #{want:x6}, got #{got:x6}");
    }

    [Fact]
    public void OwnColoursAreTheMostUsedOfEachGroup()
    {
        var pack = ShadePack();
        Assert.Equal("shade", pack.RecolorMode);
        Assert.Equal(9, pack.Recolor.Count);   // every listed colour was accepted
        var own = pack.OwnColors();
        Assert.Equal(Fur, own["base"]);       // 3 pixels beat the one darker shade
        Assert.Equal(Stripe, own["second"]);
        Assert.Equal(Eye, own["eye"]);
        var p = Own(pack);
        Assert.Equal("#fa9b3f", p.Base);
        Assert.Equal("#2c7e1c", p.Eye);
        Assert.Equal("#2c7e1c", p.Eye2);
        Assert.Equal("#c14034", p.Collar);
    }

    [Fact]
    public void ACatInThePacksOwnColoursLooksExactlyLikeTheDrawing()
    {
        var pack = ShadePack();
        Assert.Equal(Colors, Paint(pack, Own(pack)));
        Assert.Equal("base", ModelPack.Group("base-2"));
        Assert.Equal("white", ModelPack.Group("white+1"));
        Assert.Equal("earinfar", ModelPack.Group("earinfar"));
    }

    [Fact]
    public void EveryShadeFollowsTheNewCoatColour()
    {
        var pack = ShadePack();
        var black = Paint(pack, Own(pack, p => { p.Base = "#302b33"; p.Second = "#18151b"; }));
        Near(0x302b33, black[0]);
        Assert.True(Luma(black[3]) < Luma(black[0]), "the darker fur shade stays darker");
        Assert.True(Luma(black[10]) < 40, "outline stays dark");
        var white = Paint(pack, Own(pack, p => { p.Base = "#f7f3ec"; p.Second = "#d9d0c2"; }));
        Near(0xf7f3ec, white[0]);
        Assert.True(Luma(white[3]) < Luma(white[0]) && Luma(white[3]) > 150, "a white cat's shading is light grey, not orange");
        Assert.True(Luma(white[6]) < Luma(white[4]), "darker stripes stay darker");
        var pink = Paint(pack, Own(pack, p => p.Base = "#f6b3cf"));
        Near(0xf6b3cf, pink[0]);
        var (r, g, b) = (pink[3] >> 16 & 255, pink[3] >> 8 & 255, pink[3] & 255);
        Assert.True(r > g && b > g, $"pink shade #{pink[3]:x6} stays pink");
    }

    [Fact]
    public void PatternWhiteCollarAndEyesFollowTheProfile()
    {
        var pack = ShadePack();
        var tabby = Paint(pack, Own(pack, p => { p.Second = "#59606b"; p.Eye = "#5aa8f0"; p.Collar = "#3a7bd5"; }));
        Near(0x59606b, tabby[4]);
        Near(0x5aa8f0, tabby[9]);
        Near(0x3a7bd5, tabby[11]);
        Near(Fur, tabby[0], 0);

        var plain = Paint(pack, Own(pack, p => { p.Pattern = "solid"; p.WhiteAmt = 0; p.CollarOn = false; }));
        Near(Fur, plain[4]);      // no stripes: they take the fur colour
        Near(Fur, plain[7]);      // no white patches
        Near(Fur, plain[11]);     // no collar
        Assert.True(Luma(plain[6]) < Luma(plain[4]), "stripe shading stays as soft shading");

        var tux = Paint(pack, Own(pack, p => { p.Pattern = "tuxedo"; p.WhiteAmt = 0; p.White = "#ffffff"; }));
        Near(0xffffff, tux[7]);   // a tuxedo always keeps its white
    }

    [Fact]
    public void RecolorModeIsSavedAndCheckedOnLoad()
    {
        var pack = ShadePack();
        var back = ModelPack.FromFiles(pack.ToFiles());
        Assert.Equal("shade", back.RecolorMode);
        Assert.Equal(pack.Recolor, back.Recolor);
        var slot = ShadePack("slot");
        Assert.DoesNotContain("recolorMode", Encoding.UTF8.GetString(slot.ToFiles()["pack.json"]));
        var odd = ShadePack("rainbow");
        Assert.Equal("slot", odd.RecolorMode);
        Assert.Contains(odd.Warnings, w => w.Contains("rainbow"));
    }

    [Fact]
    public void TheAiCatChangesColourInTheWorld()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "design", "cat", "packs", "moji-ai.auracat"))) dir = dir.Parent;
        if (dir is null) return;   // engine copied without the repo (e.g. inside Aura Desk)
        var pack = ModelPack.LoadZip(Path.Combine(dir.FullName, "design", "cat", "packs", "moji-ai.auracat"));
        Assert.Equal("shade", pack.RecolorMode);
        foreach (var a in pack.Animations.Values)
            foreach (var f in a.Frames)
                foreach (var c in f)
                    if (c >> 24 == 255) Assert.True(pack.Recolor.ContainsKey(c & 0xFFFFFF), $"#{c & 0xFFFFFF:x6} has no group");
        Assert.Equal(Hex("#fa9b3f"), pack.OwnColors()["base"]);

        var w = new CatWorld(1);
        w.Models.Add(pack);
        var orange = w.AddCat(Own(pack));
        var black = w.AddCat(Own(pack, p => { p.Base = "#302b33"; p.Second = "#18151b"; }));
        double Mean(Cat c)
        {
            var f = c.Render(1);
            var opaque = f.Pixels.Where(px => px >> 24 == 255).ToList();
            Assert.NotEmpty(opaque);
            return opaque.Average(px => Luma(px));
        }
        Assert.True(Mean(black) < Mean(orange) - 40, "a black AI cat is clearly darker");
    }
}
