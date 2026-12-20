using System.Text;
using System.Text.RegularExpressions;
using CatPet.Engine;

namespace CatPet.Engine.Tests;

// Tests only switch language with Lang.Use, which is scoped to the test, so tests running in parallel are not affected.
public partial class LangTests
{
    [GeneratedRegex("[\u0E00-\u0E7F]")] private static partial Regex ThaiRx();

    static bool HasThai(string s) => ThaiRx().IsMatch(s);

    [Fact]
    public void English_is_the_default()
    {
        Assert.Equal(Lang.En, Lang.Code);
        Assert.Equal("Cha Yen", new CatProfile().Name);
        Assert.Equal("Kati", CatProfile.DefaultMali().Name);
        Assert.Equal("Orange", CatProfile.Coats[0].Name);
        Assert.Equal("Siamese", CatProfile.Presets[1].Name);
        Assert.Equal("Tabby", CatProfile.Labels["tabby"]);
        Assert.Equal("Sit", ModelPack.PoseNames["sit"]);
        Assert.Equal("Moving", ModelTools.GuideSheetTitles[0].Title);
    }

    [Fact]
    public void Thai_is_an_option_and_Use_restores_the_language()
    {
        using (Lang.Use("th-TH"))
        {
            Assert.Equal(Lang.Th, Lang.Code);
            Assert.Equal("ชาเย็น", new CatProfile().Name);
            Assert.Equal("กะทิ", CatProfile.DefaultMali().Name);
            Assert.Equal("ส้ม", CatProfile.Coats[0].Name);
            Assert.Equal("วิเชียรมาศ", CatProfile.Presets[1].Name);
            Assert.Equal("ลายสลิด", CatProfile.Labels["tabby"]);
            Assert.Equal("นั่ง", ModelPack.PoseNames["sit"]);
            Assert.Equal("เคลื่อนที่", ModelTools.GuideSheetTitles[0].Title);
            using (Lang.Use("fr")) Assert.Equal(Lang.En, Lang.Code); // anything but Thai means English
            Assert.Equal(Lang.Th, Lang.Code);
        }
        Assert.Equal(Lang.En, Lang.Code);
    }

    [Fact]
    public void Both_languages_have_every_entry_in_the_same_order()
    {
        string[][] en, th;
        en = Lists();
        using (Lang.Use(Lang.Th)) th = Lists();
        for (int i = 0; i < en.Length; i++)
        {
            Assert.Equal(en[i].Length, th[i].Length);
            Assert.All(en[i], s => Assert.False(HasThai(s), s));
            Assert.All(th[i], s => Assert.True(HasThai(s), s));
        }
        Assert.Equal(Enum.GetValues<CatState>().Length, en[0].Length);
        // The colours and looks do not depend on the language.
        var a = new CatProfile(); CatProfile.Presets[4].Apply(a);
        var b = new CatProfile(); using (Lang.Use(Lang.Th)) CatProfile.Presets[4].Apply(b);
        b.Name = a.Name;
        Assert.Equal(a.ToJson(), b.ToJson());

        static string[][] Lists() =>
        [
            Cat.Labels, CatProfile.Names, [.. CatProfile.Coats.Select(c => c.Name)], [.. CatProfile.Presets.Select(p => p.Name)],
            [.. CatProfile.Patterns.Concat(CatProfile.Hats).Concat(CatProfile.Styles).Select(k => CatProfile.Labels[k])],
            [.. ModelPack.AnimationNames.Select(n => ModelPack.PoseNames[n])], [.. ModelTools.GuideSheetTitles.Select(s => s.Title)],
        ];
    }

    [Fact]
    public void Ready_made_names_translate_both_ways()
    {
        Assert.Equal("ชาเย็น", CatProfile.NameIn("Cha Yen", Lang.Th));
        Assert.Equal("Kati", CatProfile.NameIn("กะทิ", Lang.En));
        Assert.Equal("Look Choob", CatProfile.NameIn("ลูกชุบ", Lang.En));
        Assert.Equal("Mochi", CatProfile.NameIn("Mochi", Lang.Th)); // a name the user typed stays as it is
        Assert.Equal(Lang.En, Lang.Code);
    }

    [Fact]
    public void Pack_errors_and_warnings_follow_the_language()
    {
        var empty = new Dictionary<string, byte[]>();
        var en = Assert.Throws<ModelPack.LoadException>(() => ModelPack.FromFiles(empty));
        Assert.Equal("pack.json is missing from the pack", en.Message);
        using (Lang.Use(Lang.Th))
        {
            var th = Assert.Throws<ModelPack.LoadException>(() => ModelPack.FromFiles(empty));
            Assert.True(HasThai(th.Message));
        }

        var notPng = Assert.Throws<PngReader.FormatException>(() => PngReader.Decode([1, 2, 3], 64));
        Assert.Equal("This is not a PNG file", notPng.Message);
    }

    [Fact]
    public void A_pack_can_carry_a_Thai_name()
    {
        var pack = ModelTools.ExportBuiltin(new CatProfile(), "ai-cat", "AI Cat");
        Assert.Equal("AI Cat", pack.DisplayName);
        pack.NameTh = "แมว AI";
        var back = ModelPack.FromFiles(pack.ToFiles());
        Assert.Equal("แมว AI", back.NameTh);
        Assert.Equal("AI Cat", back.DisplayName);
        using (Lang.Use(Lang.Th)) Assert.Equal("แมว AI", back.DisplayName);
        Assert.Contains("\"name_th\"", Encoding.UTF8.GetString(pack.ToFiles()["pack.json"]));
        // Without a Thai name the file has no name_th, as before.
        Assert.DoesNotContain("name_th", Encoding.UTF8.GetString(ModelTools.ExportBuiltin(new CatProfile(), "x", "x").ToFiles()["pack.json"]));
    }
}
