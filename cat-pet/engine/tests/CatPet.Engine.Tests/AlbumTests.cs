using CatPet.Engine;

namespace CatPet.Engine.Tests;

public class AlbumTests
{
    static readonly DateTime Now = new(2026, 12, 25, 22, 10, 0);
    static int Pick(PictureTurn turn, int[] times, DateTime at, int chosen = 1, long wakes = 0) => Album.Pick(turn, times, chosen, Now, wakes, at);

    [Fact]
    public void Begins_with_the_one_that_was_tapped()
    {
        foreach (var turn in new[] { PictureTurn.Never, PictureTurn.Wake, PictureTurn.Hour, PictureTurn.Day }) Assert.Equal(1, Pick(turn, [0, 1, 2], Now));
        Assert.Equal(-1, Pick(PictureTurn.Hour, [], Now));
        Assert.Equal(0, Pick(PictureTurn.Never, [0], Now, chosen: 5));
    }

    [Fact]
    public void Takes_turns()
    {
        Assert.Equal(1, Pick(PictureTurn.Never, [0, 1, 2], Now.AddDays(9), wakes: 7));
        Assert.Equal([1, 2, 0, 1], Enumerable.Range(0, 4).Select(i => Pick(PictureTurn.Wake, [0, 1, 2], Now, wakes: i)));
        Assert.Equal([1, 2, 0, 1], Enumerable.Range(0, 4).Select(i => Pick(PictureTurn.Hour, [0, 1, 2], new DateTime(2026, 12, 25, 22, 0, 0).AddHours(i))));
        // Not at midnight, but in the morning.
        Assert.Equal(1, Pick(PictureTurn.Day, [0, 1, 2], Now.AddHours(4)));
        Assert.Equal(2, Pick(PictureTurn.Day, [0, 1, 2], Now.AddHours(8)));
    }

    [Fact]
    public void Follows_the_time_of_the_day()
    {
        var day = new DateTime(2026, 12, 25);
        Assert.Equal([3, 3, 0, 1, 1, 2, 3], new[] { 0, 4, 5, 10, 15, 16, 19 }.Select(h => Pick(PictureTurn.Times, [0, 1, 2, 3], day.AddHours(h))));
        // Where there is none for the time, the one before stays.
        Assert.Equal([1, 1, 0, 0], new[] { 2, 7, 12, 17 }.Select(h => Pick(PictureTurn.Times, Album.Usual(2), day.AddHours(h))));
        // Two for the same time change from day to day.
        Assert.NotEqual(Pick(PictureTurn.Times, [3, 3], Now), Pick(PictureTurn.Times, [3, 3], Now.AddDays(1)));
        Assert.Equal(Pick(PictureTurn.Times, [3, 3], Now), Pick(PictureTurn.Times, [3, 3], Now.AddHours(5)));
    }

    [Theory]
    [InlineData(4000, 3000, .5, .5, 1), InlineData(4000, 3000, 0, 1, 1), InlineData(1080, 2340, .5, .5, 1), InlineData(900, 6000, .9, .2, 2.5), InlineData(50, 50, .5, .5, .2)]
    public void Fills_the_screen_and_stays_inside(double w, double h, double x, double y, double zoom)
    {
        var p = Album.Part(w, h, 1080, 2340, x, y, zoom);
        Assert.True(p.X >= 0 && p.Y >= 0 && p.X + p.Width <= w + 1e-6 && p.Y + p.Height <= h + 1e-6);
        Assert.Equal(1080 / 2340.0, p.Width / p.Height, 6);
        // As much as fits, or as much closer as wanted.
        Assert.Equal(Math.Max(1080 / w, 2340 / h) * Math.Max(1, zoom), 1080 / p.Width, 6);
    }
}
