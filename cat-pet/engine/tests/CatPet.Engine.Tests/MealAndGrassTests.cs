using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>The bowl that stays on the floor and fills by itself now and then, and cats playing with cat grass.</summary>
public class MealAndGrassTests
{
    static readonly DateTime Day = new(2026, 6, 1, 14, 0, 0);

    static CatWorld NewWorld(int seed = 1)
    {
        var w = new CatWorld(seed, () => Day);
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, 1032))]);
        return w;
    }

    static void Run(CatWorld w, double seconds, Action? each = null)
    {
        for (int i = 0; i < seconds * 30; i++) { w.Step(1 / 30.0); each?.Invoke(); }
    }

    [Fact]
    public void Without_auto_feed_there_is_no_bowl()
    {
        var w = NewWorld();
        w.AddCat(new CatProfile());
        Run(w, 60);
        Assert.Null(w.Bowl);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void With_auto_feed_the_bowl_shows_at_once_and_cats_eat_within_two_minutes(int seed)
    {
        var w = NewWorld(seed);
        w.AutoFeed = true;
        var a = w.AddCat(new CatProfile()); var b = w.AddCat(new CatProfile());
        a.Needs.Food = b.Needs.Food = 95;   // not even hungry
        a.Needs.Energy = b.Needs.Energy = 95;
        w.Step(1 / 30.0);
        Assert.NotNull(w.Bowl);
        double eating = 0;
        Run(w, 120, () => { if (w.Cats.Any(c => c.State == CatState.Eat && c.Data.At)) eating += 1 / 30.0; });
        Assert.True(eating > 5, $"ate for {eating:0.0} s");
        Assert.NotNull(w.Bowl);
    }

    [Fact]
    public void Meals_come_again_at_different_times()
    {
        var w = NewWorld(5);
        w.AutoFeed = true;
        w.AddCat(new CatProfile()); w.AddCat(new CatProfile());
        var meals = new List<double>();
        Bowl? last = null;
        Run(w, 45 * 60, () =>
        {
            foreach (var c in w.Cats) c.Needs.Energy = 80;
            if (w.Bowl is { Food: > .9 } b && !ReferenceEquals(b, last)) { last = b; meals.Add(w.Time); }
        });
        Assert.InRange(meals.Count, 5, 13);
        var gaps = meals.Zip(meals.Skip(1), (x, y) => y - x).ToList();
        Assert.True(gaps.Max() - gaps.Min() > 30, "gaps: " + string.Join(", ", gaps.Select(g => g.ToString("0"))));
    }

    [Fact]
    public void Sleeping_cats_are_not_woken_for_a_meal()
    {
        var w = NewWorld(2);
        w.AutoFeed = true;
        var c = w.AddCat(new CatProfile());
        Run(w, 180, () => { if (c.State != CatState.Sleep) w.Force(c, CatState.Sleep); });
        Assert.Equal(0, w.Bowl!.Food);
    }

    [Fact]
    public void The_bowl_stands_clear_of_furniture_and_follows_the_floor()
    {
        var w = NewWorld(4);
        w.AddDecor(DecorKind.Bed, 1920 * .16); w.AddDecor(DecorKind.CatTree, 480);
        w.AutoFeed = true;
        w.AddCat(new CatProfile());
        w.Step(1 / 30.0);
        Assert.All(w.Furniture, d => Assert.True(Math.Abs(d.X - w.Bowl!.X) > d.Width / 2 + 26, $"{d.Kind} at {d.X:0} covers the bowl at {w.Bowl!.X:0}"));
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1280, 720), new RectD(0, 0, 1280, 680))]);
        w.Step(1 / 30.0);
        Assert.Equal(680, w.Bowl!.Y);
        Assert.InRange(w.Bowl.X, 0, 1280);
    }

    [Fact]
    public void Turning_auto_feed_off_takes_its_bowl_away_but_not_one_the_user_filled()
    {
        var w = NewWorld();
        w.AddCat(new CatProfile());
        w.AutoFeed = true;
        w.Step(1 / 30.0);
        w.AutoFeed = false;
        Assert.Null(w.Bowl);
        w.AutoFeed = true;
        w.Feed(700);
        w.AutoFeed = false;
        Assert.NotNull(w.Bowl);
        Assert.Equal(700, w.Bowl!.X);
    }

    [Fact]
    public void A_meal_lasts_long_enough_to_see()
    {
        var w = NewWorld(3);
        var c = w.AddCat(new CatProfile(), x: 500);
        c.Needs.Food = 80;
        w.Feed(400);
        double eating = 0;
        Run(w, 40, () => { if (c.State == CatState.Eat && c.Data.At) eating += 1 / 30.0; });
        Assert.True(eating >= 6, $"ate for {eating:0.0} s");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Cats_play_with_the_grass_not_only_nibble(int seed)
    {
        var w = NewWorld(seed);
        var grass = w.AddDecor(DecorKind.CatGrass, 900)!;
        var c = w.AddCat(new CatProfile(), x: 700);
        w.GoToSpot(c, grass, null, CatState.Nibble);
        double at = 0, shake = 0;
        var seen = new HashSet<string>();
        for (int i = 0; i < 30 * 30 && !(at > 0 && c.State != CatState.Nibble); i++)
        {
            w.Step(1 / 30.0);
            shake = Math.Max(shake, grass.Shake);
            if (c.State != CatState.Nibble) continue;
            at += 1 / 30.0;
            seen.Add(w.AnimOf(c).Name);
        }
        Assert.True(at >= 9, $"stayed {at:0.0} s");
        Assert.Contains("eat", seen);
        Assert.Contains("bat", seen);
        Assert.True(shake > .5, "the grass moves when it is batted");
        Run(w, 5);
        if (c.State != CatState.Nibble) Assert.Equal(0, grass.Shake, 3);
    }

    [Fact]
    public void Cats_visit_the_grass_often()
    {
        int all = 0;
        for (int seed = 5; seed <= 8; seed++)
        {
            var w = NewWorld(seed);
            w.AddDecor(DecorKind.CatGrass, 900); w.AddDecor(DecorKind.Bed, 300); w.AddDecor(DecorKind.Box, 1500);
            var c = w.AddCat(new CatProfile());
            int visits = 0; bool was = false;
            Run(w, 30 * 60, () =>
            {
                c.Needs.Energy = 80;
                bool now = c.State == CatState.Nibble;
                if (now && !was) visits++;
                was = now;
            });
            Assert.InRange(visits, 3, 30);
            all += visits;
        }
        Assert.InRange(all / 4.0, 7, 20);
    }

    [Fact]
    public void Shaken_grass_is_drawn_differently()
    {
        var w = NewWorld();
        var g = w.AddDecor(DecorKind.CatGrass, 900)!;
        var still = Sprites.DecorBack(g, 1, 1.1).Pixels.ToArray();
        g.Shake = 1;
        Assert.NotEqual(still, Sprites.DecorBack(g, 1, 1.1).Pixels.ToArray());
    }
}
