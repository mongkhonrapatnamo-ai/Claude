using CatPet.Engine;
using Xunit;
using static CatPet.Engine.MarkStroke;

namespace CatPet.Engine.Tests;

/// <summary>What a stroke of the finger over the picture of the home screen means.</summary>
public class MarkStrokeTests
{
    static HomeMark Icon(double x, double y, double size = 58) => HomeMark.FromBox(new RectD(x, y, x + size, y + size), 18);
    /// <summary>Four icons in a row, a bar above them, and a large widget below.</summary>
    static readonly HomeMark[] Row = [.. Enumerable.Range(0, 4).Select(i => Icon(26 + i * 90, 300))];
    static readonly HomeMark Bar = HomeMark.FromBox(new RectD(20, 200, 340, 250), 24), Big = HomeMark.FromBox(new RectD(30, 420, 330, 620), 22);
    static readonly HomeMark[] All = [Bar, .. Row, Big];

    /// <summary>A finger that goes from place to place in straight lines and trembles.</summary>
    static List<V2> Way(double tremble, params (double X, double Y)[] to)
    {
        var v = new List<V2>(); var r = new Random(7);
        for (int i = 1; i < to.Length; i++)
        {
            int n = (int)Math.Max(2, Math.Sqrt(Math.Pow(to[i].X - to[i - 1].X, 2) + Math.Pow(to[i].Y - to[i - 1].Y, 2)) / 4);
            for (int k = i == 1 ? 0 : 1; k <= n; k++) v.Add(new V2(M.Lerp(to[i - 1].X, to[i].X, k / (double)n) + (r.NextDouble() - .5) * tremble, M.Lerp(to[i - 1].Y, to[i].Y, k / (double)n) + (r.NextDouble() - .5) * tremble));
        }
        return v;
    }

    static List<V2> Round(double x, double y, double rx, double ry, double from, double degrees) =>
        [.. Enumerable.Range(0, 41).Select(i => (from + degrees * i / 40) * Math.PI / 180).Select(a => new V2(x + rx * Math.Cos(a), y + ry * Math.Sin(a)))];

    [Fact]
    public void A_finger_that_goes_over_icons_chooses_each_of_them()
    {
        var marks = new HomeMarks();
        // Through the middle of three of them, and also only along their tops: the snow lies on the icons, not in between.
        foreach (double y in new[] { 331.0, 302 })
        {
            var s = MarkStroke.Of(Way(3, (40, y), (250, y + 3)), 4, All, marks.Now);
            Assert.Equal(Kind.Things, s.What);
            Assert.Equal(Row.Take(3), s.Marks);
            Assert.True(marks.Take(s));
            Assert.Equal(3, marks.Now.Count);
            marks.Undo();
            Assert.Empty(marks.Now);
        }
        // Down a column, too, although that is no line for snow.
        var down = MarkStroke.Of(Way(2, (60, 190), (57, 395)), 4, All, []);
        Assert.Equal([Bar, Row[0]], down.Marks);
        // Rubbing up and down on one.
        Assert.Equal([Row[1]], MarkStroke.Of(Way(2, (125, 312), (165, 318), (128, 326), (166, 333), (130, 341)), 4, All, []).Marks);
    }

    [Fact]
    public void Things_that_are_marked_stay_as_they_are()
    {
        Assert.Equal(Kind.Had, MarkStroke.Of(Way(3, (20, 331), (345, 333)), 4, All, All).What);
        // Along the edge it has: nobody draws it as well as it is.
        Assert.Equal(Kind.Had, MarkStroke.Of(Way(3, (30, 303), (80, 301)), 4, All, All).What);
        Assert.Equal(Kind.Had, MarkStroke.Of(Round(55, 329, 42, 40, 0, 360), 4, All, All).What);
        Assert.False(new HomeMarks().Take(MarkStroke.Of(Way(3, (20, 331), (345, 333)), 4, All, All)));
        // Only the one that is missing is added.
        Assert.Equal([Row[2]], MarkStroke.Of(Way(3, (20, 331), (345, 333)), 4, All, [.. All.Where(m => m != Row[2])]).Marks);
    }

    [Fact]
    public void A_line_round_things_chooses_them_even_if_it_is_not_quite_closed()
    {
        Assert.Equal([Row[1]], MarkStroke.Of(Round(145, 329, 41, 38, 20, 360), 4, All, []).Marks);
        Assert.Equal([Row[1], Row[2]], MarkStroke.Of(Round(190, 330, 88, 44, 100, 352), 4, All, []).Marks);
        var open = MarkStroke.Of(Round(145, 329, 41, 38, 250, 300), 4, All, []);
        Assert.Equal((Kind.Things, Row[1]), (open.What, open.Marks[0]));
        // Where nothing is known, what is found inside counts, and else the line itself.
        var own = Icon(100, 700, 30);
        Assert.Equal([own], MarkStroke.Of(Round(115, 715, 30, 28, 0, 360), 4, All, [], null, _ => own).Marks);
        var shape = MarkStroke.Of(Round(115, 715, 30, 28, 0, 360), 4, All, [], null, _ => null);
        Assert.Equal(Kind.Shape, shape.What);
        Assert.InRange(shape.Marks[0].Width, 54, 61);
        Assert.False(shape.Marks[0].IsLine);
    }

    [Fact]
    public void A_line_where_nothing_stands_is_drawn_freely_and_calmly()
    {
        var s = MarkStroke.Of(Way(5, (40, 270), (320, 280)), 4, All, All);
        Assert.Equal(Kind.Line, s.What);
        var line = s.Marks[0];
        Assert.InRange(line.X0, 36, 44); Assert.InRange(line.X1, 316, 324);
        for (double x = 50; x < 310; x += 5) Assert.InRange(line.TopAt(x), 270 + (x - 40) / 28 - 2, 270 + (x - 40) / 28 + 2);
        for (int i = 1; i < line.Top.Count; i++) Assert.True(Math.Abs(line.Top[i] - line.Top[i - 1]) < 1, "it trembles");
        // Nobody lays snow on a wall.
        Assert.Equal(Kind.Nothing, MarkStroke.Of(Way(3, (15, 640), (22, 760)), 4, All, All).What);
        // In a large widget that is marked there may be a line of its own, but across one that is not, that is meant.
        var across = MarkStroke.Of(Way(3, (60, 520), (300, 522)), 4, All, All);
        Assert.Equal(Kind.Line, across.What);
        Assert.Equal([Big], MarkStroke.Of(Way(3, (60, 520), (300, 522)), 4, All, []).Marks);
        // Most of it beside an icon.
        Assert.Equal(Kind.Line, MarkStroke.Of(Way(2, (10, 640), (300, 700)), 4, [Icon(270, 696)], []).What);
    }

    [Fact]
    public void An_edge_that_is_wrong_can_be_drawn_anew()
    {
        var marks = new HomeMarks(); marks.Start(All);
        var s = MarkStroke.Of(Way(2, (118, 292), (172, 292)), 3, All, marks.Now);
        Assert.Equal(Kind.Line, s.What);
        Assert.True(marks.Take(s));
        Assert.Equal(All.Length, marks.Now.Count);
        var now = marks.Now.Single(m => m.X0 < 145 && m.X1 > 145 && m.Y0 < 340 && m.Y1 > 340);
        Assert.InRange(now.TopAt(145), 290.5, 293.5);
        Assert.False(now.IsLine);
    }

    [Fact]
    public void Something_that_is_not_known_is_looked_for_under_the_finger()
    {
        var small = Icon(100, 700, 24); var word = HomeMark.FromBox(new RectD(95, 730, 130, 741), 2);
        HomeMark? At(double x, double y) => small.Holds(x, y, 0) ? small : word.Holds(x, y, 0) ? word : null;
        Assert.Equal([small], MarkStroke.Of(Way(1, (112, 690), (113, 750)), 4, All, [], At).Marks);
        Assert.Equal(Kind.Line, MarkStroke.Of(Way(1, (90, 736), (140, 736)), 4, All, [], At).What);
        Assert.Equal(Kind.Nothing, MarkStroke.Of([new V2(100, 100), new V2(102, 101)], 4, All, []).What);
    }

    [Fact]
    public void Rubbing_out_the_most_of_an_icon_takes_all_of_it()
    {
        Assert.Empty(Row[0].Rubbed(Way(0, (38, 310), (72, 312)), 9));
        // A small bit at its side leaves the rest, and a wide bar keeps both ends.
        Assert.Single(Row[0].Rubbed(Way(0, (26, 306), (30, 308)), 6));
        Assert.Equal(2, Bar.Rubbed(Way(0, (60, 202), (300, 202)), 8).Count);
    }
}
