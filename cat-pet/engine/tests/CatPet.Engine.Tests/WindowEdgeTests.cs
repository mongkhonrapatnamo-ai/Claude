using CatPet.Engine;

namespace CatPet.Engine.Tests;

public class WindowEdgeTests
{
    [Fact]
    public void Uncovered_window_gives_its_whole_top_edge()
    {
        var s = Assert.Single(WindowEdges.Visible([new WindowInfo("A", new RectD(100, 200, 600, 500))]));
        Assert.Equal(new Surface("A", SurfaceKind.Window, 100, 600, 200), s);
    }

    [Fact]
    public void Window_in_front_cuts_the_edge_and_widest_piece_keeps_the_id()
    {
        var list = WindowEdges.Visible([
            new WindowInfo("front", new RectD(250, 150, 330, 400)),
            new WindowInfo("back", new RectD(100, 200, 700, 500)),
        ]);
        var back = list.Where(s => s.Id.StartsWith("back")).OrderBy(s => s.X0).ToList();
        Assert.Equal(2, back.Count);
        Assert.Equal((100.0, 250.0), (back[0].X0, back[0].X1));
        Assert.Equal((330.0, 700.0), (back[1].X0, back[1].X1));
        Assert.Equal("back", back[1].Id);      // the widest piece
        Assert.Equal("back#0", back[0].Id);
    }

    [Fact]
    public void Windows_behind_or_below_the_edge_do_not_cut_it()
    {
        var list = WindowEdges.Visible([
            new WindowInfo("low", new RectD(0, 300, 1000, 900)),   // in front, but starts below A's edge
            new WindowInfo("A", new RectD(100, 200, 600, 500)),
            new WindowInfo("behind", new RectD(0, 0, 2000, 1000)), // behind A
        ]);
        Assert.Contains(list, s => s.Id == "A" && s.X0 == 100 && s.X1 == 600);
    }

    [Fact]
    public void Covered_and_narrow_pieces_and_non_standing_windows_are_dropped()
    {
        var list = WindowEdges.Visible([
            new WindowInfo("max", new RectD(0, 0, 1920, 1032), CanStandOn: false),
            new WindowInfo("A", new RectD(100, 200, 600, 500)),
        ]);
        Assert.Empty(list);
        list = WindowEdges.Visible([
            new WindowInfo("F", new RectD(120, 100, 590, 400)),
            new WindowInfo("A", new RectD(100, 200, 600, 500)),
        ]);
        Assert.DoesNotContain(list, s => s.Id.StartsWith("A"));
    }
}
