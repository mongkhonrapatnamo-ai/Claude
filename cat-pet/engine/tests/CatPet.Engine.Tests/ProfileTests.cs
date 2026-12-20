using CatPet.Engine;

namespace CatPet.Engine.Tests;

public class ProfileTests
{
    [Fact]
    public void Json_round_trip_keeps_every_field()
    {
        var p = CatProfile.Random(new Random(5));
        var back = CatProfile.FromJson(p.ToJson());
        Assert.Equal(p.ToJson(), back.ToJson());
    }

    [Fact]
    public void Json_uses_prototype_keys()
    {
        var json = new CatProfile().ToJson();
        foreach (var key in new[] { "\"name\"", "\"style\"", "\"base\"", "\"whiteAmt\"", "\"collarOn\"", "\"eye2\"", "\"curious\"", "\"seed\"" })
            Assert.Contains(key, json);
        Assert.DoesNotContain("isAnime", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"Cha Yen\"", json); // English is the default language
        Assert.Contains("ชาเย็น", new CatProfile { Name = "ชาเย็น" }.ToJson()); // Thai is written as is, not \u escapes
    }

    [Fact]
    public void Import_is_lenient_like_the_prototype()
    {
        var p = CatProfile.FromJson("""
            {"name":"ชื่อยาวมากเกินยี่สิบตัวอักษรแน่นอนเลยนะ","style":"3d","base":"red","second":"#12345","eye":"#AABBCC",
             "size":9,"chub":-3,"pattern":"zebra","hat":"crown","bell":"yes","play":0.25,"unknown":1,"seed":"x"}
            """);
        Assert.Equal(20, p.Name.Length);
        Assert.Equal("pixel", p.Style);
        Assert.Equal(new CatProfile().Base, p.Base);
        Assert.Equal(new CatProfile().Second, p.Second);
        Assert.Equal("#AABBCC", p.Eye);
        Assert.Equal(1.6, p.Size);
        Assert.Equal(0, p.Chub);
        Assert.Equal("tabby", p.Pattern);
        Assert.Equal("crown", p.Hat);
        Assert.True(p.Bell);
        Assert.Equal(.25, p.Play);
    }

    [Fact]
    public void Non_object_json_gives_default()
    {
        Assert.Equal(new CatProfile().ToJson(), CatProfile.FromJson("[1,2]").ToJson());
        Assert.Equal(new CatProfile().ToJson(), CatProfile.FromJson("null").ToJson());
    }

    [Fact]
    public void Presets_and_coats_are_complete()
    {
        Assert.Equal(8, CatProfile.Presets.Length);
        Assert.Equal(8, CatProfile.Coats.Length);
        Assert.Equal(12, CatProfile.Names.Length);
        foreach (var (name, apply) in CatProfile.Presets)
        {
            Assert.False(string.IsNullOrWhiteSpace(name));
            var p = new CatProfile();
            apply(p);
            Assert.Equal(p.ToJson(), p.Sanitized().ToJson());
        }
    }
}
