using CatPet.Engine;
using Xunit;

namespace CatPet.Engine.Tests;

/// <summary>Going through the pages of a home screen: which page is it, and which was the last?</summary>
public class HomeTourTests
{
    const int W = 411 * 2, H = 891 * 2;

    /// <summary>A page whose icons stand in the same places as on all others; only their pictures differ. With a clock that goes on.</summary>
    static (uint[] Px, List<HomeMark> Marks) Page(int seed, int icons = 20, int minute = 0)
    {
        var px = new uint[W * H];
        for (int i = 0; i < px.Length; i++) px[i] = 0xFF203050u + (uint)(i / W / 20);
        var p = new Painter(px, W, H); p.SetTransform(0, 0, 0, 2);
        var r = new Random(seed); var marks = new List<HomeMark>();
        Rgb Any() => new(r.Next(256), r.Next(256), r.Next(256));
        for (int i = 0; i < icons; i++)
        {
            double x = 28 + i % 4 * 96, y = 120 + i / 4 * 104;
            p.FillPolygon([(x, y), (x + 58, y), (x + 58, y + 58), (x, y + 58)], i % 3 == 0 ? new Rgb(255, 255, 255) : Any());
            p.FillCircle(x + 20 + r.Next(18), y + 20 + r.Next(18), 12 + r.Next(8), Any());
            marks.Add(HomeMark.FromBox(new RectD(x, y, x + 58, y + 58), 14));
        }
        // One of them shows the time, another has got a message.
        if (icons > 0 && minute > 0) { p.FillCircle(28 + 40, 120 + 20 + minute % 9, 7, new Rgb(10, 10, 10)); p.FillCircle(28 + 96 + 54, 124, 9, new Rgb(240, 80, 40)); }
        return (px, marks);
    }
    static HomeFace Face(int seed, int icons = 20, int minute = 0) { var (px, marks) = Page(seed, icons, minute); return new HomeFace(px, W, H, 2, marks); }

    [Fact]
    public void A_page_is_known_by_its_looks_also_when_all_have_their_icons_in_the_same_places()
    {
        for (int a = 0; a < 6; a++)
        {
            Assert.True(Face(a).IsLike(Face(a, minute: 7)));
            Assert.True(Face(a).Shows(Page(a, minute: 4).Px, W, H, 2));
            for (int b = 0; b < 6; b++)
            {
                if (a == b) continue;
                Assert.False(Face(a).IsLike(Face(b)));
                Assert.False(Face(a).Shows(Page(b).Px, W, H, 2));
            }
        }
        Assert.False(Face(1).IsLike(Face(1, icons: 12)));
        Assert.True(Face(1, icons: 0).IsLike(Face(2, icons: 0)));
        Assert.False(Face(1, icons: 0).IsLike(Face(1)));
        Assert.False(Face(1).IsLike(Face(1, icons: 0)));
    }

    [Fact]
    public void All_pages_are_gone_through_until_there_is_no_more()
    {
        var tour = new HomeTour();
        for (int p = 0; p < 3; p++)
        {
            Assert.Equal((p, false, false), tour.Place(p, 1, Face(p)));
            tour.Add(p, Face(p));
        }
        Assert.Equal((2, true, true), tour.Place(3, 1, Face(2, minute: 3)));            // beyond the last there is nothing
        Assert.Equal((0, true, true), tour.Place(3, 1, Face(0)));                       // or it begins again
        Assert.Equal((3, 2), (tour.Count, tour.Last));
        Assert.Equal((3, false, false), tour.Place(3, 1, Face(3)));                     // there is one more after all
    }

    [Fact]
    public void A_swipe_that_was_taken_wrongly_is_put_right()
    {
        var tour = new HomeTour();
        tour.Add(0, Face(0)); tour.Add(1, Face(1)); tour.Add(2, Face(2));
        Assert.Equal((0, true, false), tour.Place(1, 1, Face(0)));                      // too weak: still the page from before
        Assert.Equal((2, true, false), tour.Place(1, 1, Face(2)));
        Assert.Equal((3, false, false), tour.Place(2, 1, Face(7)));                     // turned without our noticing
        var back = new HomeTour(); back.Add(2, Face(2)); back.Add(1, Face(1));
        Assert.Equal((0, false, false), back.Place(1, -1, Face(0)));
    }
}
