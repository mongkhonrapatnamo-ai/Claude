using CatPet.Engine;
using Xunit;
using Xunit.Abstractions;

namespace CatPet.Engine.Tests;

/// <summary>Cats that live by the clock.</summary>
public class DayLifeTests(ITestOutputHelper output)
{
    static (CatWorld World, Cat[] Cats, List<CatEvent> Heard) New(DateTime at, int seed = 5, int cats = 2, Action<CatWorld>? setup = null)
    {
        var start = at;
        CatWorld? w = null;
        w = new CatWorld(seed, () => start.AddSeconds(w?.Time ?? 0)) { DayRhythm = true, FollowCursor = false };
        setup?.Invoke(w);
        var list = Enumerable.Range(0, cats).Select(i => w.AddCat(new CatProfile { Name = "Cat" + i })).ToArray();
        return (w, list, []);
    }

    static void Run(CatWorld w, List<CatEvent> heard, double seconds, Action? each = null)
    {
        for (double t = 0; t < seconds; t += .05)
        {
            w.Step(.05);
            heard.AddRange(w.DrainEvents());
            each?.Invoke();
        }
    }

    static DateTime At(double hour) => new DateTime(2026, 12, 22).AddHours(hour);

    /// <summary>Share of the time spent in each state over 12 minutes, a few minutes into the part of the day, over several worlds.</summary>
    static Dictionary<CatState, double> Share(double hour, List<CatEvent> heard)
    {
        var n = new Dictionary<CatState, double>();
        double all = 0;
        foreach (int seed in new[] { 1, 2, 3, 4 })
        {
            var (w, cats, _) = New(At(hour), seed);
            Run(w, [], 180);
            Run(w, heard, 720, () => { foreach (var c in cats) { n[c.State] = n.GetValueOrDefault(c.State) + 1; all++; } });
        }
        foreach (var k in n.Keys.ToArray()) n[k] /= all;
        return n;
    }

    [Theory]
    [InlineData(5, 59, DayPart.LateNight)]
    [InlineData(6, 0, DayPart.Morning)]
    [InlineData(9, 59, DayPart.Morning)]
    [InlineData(10, 0, DayPart.Midday)]
    [InlineData(16, 0, DayPart.Evening)]
    [InlineData(20, 0, DayPart.Night)]
    [InlineData(23, 0, DayPart.LateNight)]
    [InlineData(0, 0, DayPart.LateNight)]
    public void The_day_has_five_parts(int h, int m, DayPart part) =>
        Assert.Equal(part, CatWorld.PartAt(new DateTime(2026, 12, 22, h, m, 0)));

    [Fact]
    public void Cats_sleep_at_night_and_are_lively_in_the_evening()
    {
        List<CatEvent> late = [], evening = [];
        var hours = new[] { ("morning", 7.0), ("midday", 12.0), ("evening", 17.0), ("night", 21.0), ("late", 1.0) };
        var share = hours.ToDictionary(h => h.Item1, h => Share(h.Item2, h.Item1 == "late" ? late : h.Item1 == "evening" ? evening : []));
        double S(string part, params CatState[] s) => s.Sum(x => share[part].GetValueOrDefault(x));
        foreach (var (name, _) in hours)
            output.WriteLine($"{name}: " + string.Join(", ", share[name].OrderByDescending(k => k.Value).Take(8).Select(k => $"{k.Key} {k.Value:P0}")));
        Assert.True(S("late", CatState.Sleep) > .7, $"late night asleep {S("late", CatState.Sleep):P0}");
        Assert.True(S("midday", CatState.Sleep) > S("evening", CatState.Sleep) + .1);
        Assert.InRange(S("evening", CatState.Sleep), 0, .2);
        Assert.InRange(S("morning", CatState.Sleep), 0, .25);
        CatState[] lively = [CatState.Run, CatState.Hunt, CatState.Walk, CatState.JumpUp, CatState.JumpDown];
        Assert.True(S("evening", lively) > 1.4 * S("midday", lively), $"evening {S("evening", lively):P0}, midday {S("midday", lively):P0}");
        Assert.True(S("evening", CatState.Run) > S("late", CatState.Run));
        Assert.DoesNotContain(late, e => e.Kind == CatEventKind.Meow);
        Assert.Contains(evening, e => e.Kind == CatEventKind.Meow);
    }

    [Fact]
    public void In_the_morning_everyone_gets_up_and_one_says_good_morning()
    {
        var (w, cats, heard) = New(At(5.98), cats: 3);
        foreach (var c in cats) w.Place(c, c.X, state: CatState.Sleep);
        Run(w, heard, 60);
        Assert.Equal(DayPart.LateNight, w.DayPart);
        foreach (var c in cats) w.Place(c, c.X, state: CatState.Sleep);
        heard.Clear();
        var up = new HashSet<Cat>();
        Run(w, heard, 90, () => { foreach (var c in cats) if (c.State == CatState.Stretch) up.Add(c); });
        Assert.Equal(DayPart.Morning, w.DayPart);
        Assert.Equal(3, up.Count);
        Assert.Contains(heard, e => e.Kind == CatEventKind.Said && e.Text!.Contains("orning"));
        Assert.Contains(heard, e => e.Kind == CatEventKind.Meow);
    }

    [Fact]
    public void Breakfast_is_served_after_getting_up()
    {
        var (w, cats, heard) = New(At(5.99), setup: w => w.AutoFeed = true);
        foreach (var c in cats) w.Place(c, c.X, state: CatState.Sleep);
        Run(w, heard, 40);
        bool ate = false;
        Run(w, heard, 120, () => ate |= cats.Any(c => c.State == CatState.Eat));
        Assert.True(ate);
    }

    [Fact]
    public void Late_at_night_a_cat_goes_to_its_bed()
    {
        int inBed = 0;
        foreach (int seed in new[] { 1, 2, 3 })
        {
            var (w, cats, heard) = New(At(22.99), seed, cats: 1, setup: w => w.AddDecor(DecorKind.Bed, 900));
            Run(w, heard, 40);
            bool there = false;
            Run(w, heard, 150, () => there |= cats[0].State == CatState.Sleep && cats[0].PlatformId is not null);
            if (there) inBed++;
        }
        Assert.True(inBed >= 2, $"{inBed} of 3 in bed");
    }

    [Fact]
    public void In_the_evening_there_is_a_sprint_but_not_with_reduced_motion()
    {
        bool Sprint(bool calm, int seed)
        {
            var (w, cats, heard) = New(At(15.99), seed, cats: 2, setup: w => w.ReducedMotion = calm);
            Run(w, heard, 36);
            foreach (var c in cats) w.Place(c, c.X, state: CatState.Sit);
            bool ran = false;
            Run(w, heard, 18, () => ran |= cats.Any(c => c.State == CatState.Run));
            return ran;
        }
        // Now and then both are busy with something, and a run of its own a cat may take at any time.
        int lively = Enumerable.Range(1, 10).Count(seed => Sprint(false, seed)), calm = Enumerable.Range(1, 10).Count(seed => Sprint(true, seed));
        Assert.True(lively >= 9 && calm <= 4, $"{lively} and {calm} of 10");
    }

    [Fact]
    public void Playing_works_in_the_middle_of_the_night()
    {
        var (w, cats, heard) = New(At(2), cats: 1);
        w.Place(cats[0], 900, state: CatState.Sleep);
        Run(w, heard, 60);
        w.Call();
        bool came = false;
        Run(w, heard, 20, () => came |= cats[0].State == CatState.Come);
        Assert.True(came);
    }

    [Fact]
    public void A_part_of_the_day_can_be_tried_out()
    {
        var (w, cats, heard) = New(At(12), cats: 1);
        Run(w, heard, 5);
        Assert.False(w.IsNight);
        w.ForcedDayPart = DayPart.LateNight;
        bool slept = false;
        Run(w, heard, 60, () => slept |= cats[0].State == CatState.Sleep);
        Assert.True(slept);
        Assert.True(w.IsNight);
        w.ForcedDayPart = null;
        Run(w, heard, 1);
        Assert.Equal(DayPart.Midday, w.DayPart);
        Assert.False(w.IsNight);
    }

    [Fact]
    public void It_is_off_until_the_host_turns_it_on()
    {
        var w = new CatWorld(1, () => At(6));
        Assert.False(w.DayRhythm);
        var c = w.AddCat(new CatProfile());
        w.Place(c, 900, state: CatState.Sleep);
        for (int i = 0; i < 200; i++) w.Step(.05);
        Assert.DoesNotContain(w.DrainEvents(), e => e.Kind == CatEventKind.Said && e.Text!.Contains("orning"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("th")]
    public void Every_part_has_a_name(string lang)
    {
        using var _ = Lang.Use(lang);
        var all = Enum.GetValues<DayPart>().Select(CatWorld.DescribeDayPart).ToList();
        Assert.All(all, p => { Assert.NotEmpty(p.Name); Assert.NotEmpty(p.About); });
        Assert.Equal(5, all.Select(p => p.Name).Distinct().Count());
    }
}
