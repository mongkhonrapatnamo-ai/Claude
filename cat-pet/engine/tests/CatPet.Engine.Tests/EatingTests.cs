using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>The AI cat eats slowly from the bowl the program draws.</summary>
public class EatingTests
{
    static ModelPack? MojiAi()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "design", "cat", "packs", "moji-ai.auracat"))) dir = dir.Parent;
        return dir is null ? null : ModelPack.LoadZip(Path.Combine(dir.FullName, "design", "cat", "packs", "moji-ai.auracat"));
    }

    [Fact]
    public void TheAiCatEatsSlowly()
    {
        if (MojiAi() is not { } pack) return;   // engine copied without the repo (e.g. inside Aura Desk)
        var eat = pack.Animations["eat"];
        Assert.True(eat.Loop);
        Assert.NotNull(eat.Durations);
        Assert.All(eat.Durations!, ms => Assert.True(ms >= 300, $"{ms} ms is a frantic frame"));
        Assert.True(eat.Durations!.Sum() >= 3000, "one bite-and-chew loop takes at least 3 s");
        // No frame flips the tail: every frame curls it the same way, so only the head moves.
        Assert.True(pack.Warnings.Count == 0, string.Join(" / ", pack.Warnings));
    }

    [Fact]
    public void TheAiCatCrouchesAndNibblesCalmly()
    {
        if (MojiAi() is not { } pack) return;
        // The crouch (waiting to pounce) wiggles slowly with the head kept in place, not at 12 frames a second.
        var crouch = pack.Animations["crouch"];
        Assert.NotNull(crouch.Durations);
        Assert.All(crouch.Durations!, ms => Assert.True(ms >= 200));
        // Nibbling cat grass uses the eating pace too: frames change no faster than eating frames do.
        var w = new CatWorld(2);
        w.Models.Add(pack);
        var grass = w.AddDecor(DecorKind.CatGrass, 500)!;
        var cat = w.AddCat(new CatProfile { Model = pack.Id }, x: 380);
        w.GoToSpot(cat, grass, null, CatState.Nibble);
        int changes = 0, last = -1;
        double nibbling = 0;
        for (int i = 0; i < 60 * 12; i++)
        {
            w.Step(1 / 60.0);
            if (cat.State != CatState.Nibble) continue;
            nibbling += 1 / 60.0;
            var (name, t, _) = w.AnimOf(cat);
            int f = pack.Resolve(name)!.FrameAt(t);
            if (f != last) { changes++; last = f; }
        }
        Assert.True(nibbling > 3, $"nibbled for {nibbling:0.0} s");
        Assert.True(changes / nibbling < 3.5, $"{changes} frame changes in {nibbling:0.0} s");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void ASpriteCatEatsWithItsMouthOverTheBowl(int from)
    {
        if (MojiAi() is not { } pack) return;
        var w = new CatWorld(3);
        w.Models.Add(pack);
        var cat = w.AddCat(new CatProfile { Model = pack.Id }, x: 600 + from * 260);
        cat.Needs.Food = 10;
        w.Feed(600);
        var bowl = w.Bowl!;
        for (int i = 0; i < 60 * 20 && !(cat.State == CatState.Eat && cat.Data.At); i++) w.Step(1 / 60.0);
        Assert.Equal(CatState.Eat, cat.State);
        Assert.True(cat.Data.At, "the cat reached the bowl");
        Assert.Equal(from > 0 ? -1 : 1, cat.Facing);   // it faces the bowl

        // The front-most pixel of the low part of the cat (its chin while the head is down) is inside the bowl's top.
        var f = cat.Render(1);
        int feet = f.Height - 1;
        while (feet > 0 && !Enumerable.Range(0, f.Width).Any(x => f.Pixels[feet * f.Width + x] >> 24 != 0)) feet--;
        var low = Enumerable.Range(Math.Max(0, feet - 30), 31)
            .SelectMany(y => Enumerable.Range(0, f.Width).Where(x => f.Pixels[y * f.Width + x] >> 24 != 0)).ToList();
        double chin = f.Left + (cat.Facing > 0 ? low.Max() : low.Min());
        Assert.InRange(chin, bowl.X - 22, bowl.X + 22);
        Assert.True(Math.Abs(chin - bowl.X) > 2, "and does not poke through to the far side");
    }
}
