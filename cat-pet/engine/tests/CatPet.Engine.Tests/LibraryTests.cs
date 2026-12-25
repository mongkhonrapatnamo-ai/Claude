using CatPet.Engine;

namespace CatPet.Engine.Tests;

public class LibraryTests
{
    static readonly DateTime Now = new(2026, 12, 25, 22, 10, 0);
    static Library Of(params string[] ids) { var l = new Library(); foreach (var id in ids) l.Add(new Shot(id)); return l; }
    static string See(Library l, bool locked, DateTime? at = null) => l.Behind(locked, at ?? Now) is var (kind, shot) ? shot?.Id ?? kind : "";

    [Fact]
    public void Shows_what_was_chosen_for_each_screen()
    {
        var l = Of("a", "b");
        Assert.Equal(Library.Town, See(l, false));
        l.Use("a", Library.Where.Both, Now);
        Assert.Equal(("a", "a"), (See(l, false), See(l, true)));
        // Another one on the home screen: the lock screen keeps what it had.
        l.Use("b", Library.Where.Home, Now);
        Assert.Equal(("b", "a"), (See(l, false), See(l, true)));
        l.Use(Library.Winter, Library.Where.Lock, Now);
        Assert.Equal(("b", Library.Winter), (See(l, false), See(l, true)));
        // The same on both is nothing of its own for the lock screen.
        l.Use("b", Library.Where.Lock, Now);
        Assert.Equal("", l.LockBack);
        l.Use("a", Library.Where.Lock, Now); l.Use("a", Library.Where.Home, Now);
        Assert.Equal(("a", ""), (l.Back, l.LockBack));
    }

    [Fact]
    public void Takes_turns_but_leaves_a_lock_screen_of_its_own_alone()
    {
        var l = Of("a", "b", "c");
        l.Use("b", Library.Where.Both, Now);
        l.Take(PictureTurn.Hour, Now);
        Assert.Equal(["b", "c", "a"], Enumerable.Range(0, 3).Select(i => See(l, false, Now.AddHours(i))));
        Assert.Equal("c", See(l, true, Now.AddHours(1)));
        l.Use("a", Library.Where.Lock, Now);
        Assert.Equal(("c", "a"), (See(l, false, Now.AddHours(1)), See(l, true, Now.AddHours(1))));
        l.Take(PictureTurn.Times, Now);
        Assert.Equal([0, 1, 3], l.Shots.Select(s => s.Time));
        Assert.Equal("c", See(l, false));
    }

    [Fact]
    public void Shows_a_new_one_at_once_although_the_hours_choose()
    {
        for (int day = 0; day < 4; day++)
            foreach (int hour in new[] { 2, 7, 12, 17, 22 })
                for (int others = 1; others < 14; others++)
                {
                    var l = Of([.. Enumerable.Range(0, others).Select(i => "a" + i)]);
                    l.Use("a0", Library.Where.Both, Now); l.Take(others > 1 ? PictureTurn.Times : PictureTurn.Never, Now);
                    var was = l.Shots.ToArray();
                    var at = Now.Date.AddDays(day).AddHours(hour);
                    var shot = new Shot("new");
                    l.Add(shot); l.Show(shot, Library.Where.Both, at);
                    Assert.Equal(("new", "new"), (See(l, false, at), See(l, true, at)));
                    // The others are all still there, in their order.
                    Assert.Equal(was, l.Shots.Where(s => s != shot));
                }
        // For the lock screen alone it needs no turn.
        var two = Of("a", "b", "c");
        two.Use("a", Library.Where.Both, Now); two.Take(PictureTurn.Times, Now);
        string home = See(two, false);
        two.Show(two.Shots[2], Library.Where.Lock, Now);
        Assert.Equal((home, "c"), (See(two, false), See(two, true)));
    }

    [Fact]
    public void Drops_one_wherever_it_was_used()
    {
        var l = Of("a", "b", "c");
        l.Use("b", Library.Where.Both, Now); l.Use("c", Library.Where.Lock, Now); l.Take(PictureTurn.Day, Now);
        l.Drop(l.Shots[1], Now);
        Assert.Equal(("c", ""), (l.Back, l.LockBack));                                       // the next one, and so the same on both
        Assert.Equal(PictureTurn.Day, l.Turn);
        l.Drop(l.Shots[1], Now);
        Assert.Equal(("a", PictureTurn.Never), (l.Back, l.Turn));
        l.Drop(l.Shots[0], Now); l.Drop(new Shot("x"), Now);
        Assert.Equal((Library.Town, 0), (l.Back, l.Shots.Count));
    }

    [Fact]
    public void Comes_back_as_it_was()
    {
        var l = Of("a", "b");
        (l.Shots[1].X, l.Shots[1].Zoom, l.Shots[1].Kind, l.Shots[1].Length) = (.25, 2.5, ShotKind.Clip, 12.3);
        l.Use("b", Library.Where.Both, Now); l.Take(PictureTurn.Wake, Now); l.Wakes = 3; l.Weather = TownWeather.Rain; l.LockBack = Library.Winter;
        var r = Library.Read(l.Write().ToJsonString());
        Assert.Equal(l.Write().ToJsonString(), r.Write().ToJsonString());
        Assert.Equal((l.Shots[1].Key, 12.3), (r.Shots[1].Key, r.Shots[1].Length));
        Assert.NotEqual(l.Shots[0].Key, l.Shots[1].Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("[1]")]
    [InlineData("""{"back":"gone","lockBack":7,"turn":"99","since":-4,"wakes":-1,"weather":"Fog","shots":[3,{"id":"../x"},{"id":""},null]}""")]
    public void Makes_do_with_whatever_it_reads(string? json)
    {
        var l = Library.Read(json);
        Assert.Equal((Library.Town, "", PictureTurn.Never, 0, 0L), (l.Back, l.LockBack, l.Turn, l.Shots.Count, l.Wakes));
        Assert.Null(l.Weather);
    }

    [Fact]
    public void Odd_places_become_usual_ones()
    {
        var l = Library.Read("""{"back":"a","turn":"Hour","shots":[{"id":"a","x":9,"y":-2,"zoom":100,"time":8,"kind":"Hologram"},{"id":"a"}]}""");
        var s = Assert.Single(l.Shots);
        Assert.Equal((1.0, 0.0, Shot.Closest, 3, ShotKind.Still), (s.X, s.Y, s.Zoom, s.Time, s.Kind));
        Assert.Equal(("a", PictureTurn.Never), (l.Back, l.Turn));
        l.Mend(gone: _ => true);
        Assert.Equal(Library.Town, l.Back);
    }
}
