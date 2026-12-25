using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>Marking what is on a home screen: shapes of any form, drawn by a finger or cut out of two pictures, and snow and cats on them.</summary>
public class HomeMarkTests
{
    static List<V2> Round(double cx, double cy, double rx, double ry, int n = 40, double tremble = 0, int seed = 1)
    {
        var r = new Random(seed);
        return [.. Enumerable.Range(0, n + 1).Select(i => new V2(cx + rx * Math.Cos(i * 6.283 / n) + tremble * (r.NextDouble() - .5), cy + ry * Math.Sin(i * 6.283 / n) + tremble * (r.NextDouble() - .5)))];
    }

    static double Circle(double x, double cx, double cy, double r) => cy - Math.Sqrt(Math.Max(0, r * r - (x - cx) * (x - cx)));

    // ------------------------------------------------------------------ marks

    [Fact]
    public void What_is_drawn_round_something_becomes_its_shape()
    {
        var m = HomeMark.Drawn(Round(200, 300, 40, 30, tremble: 1.5))!;
        Assert.False(m.IsLine);
        Assert.InRange(m.X0, 158, 162); Assert.InRange(m.X1, 238, 242);
        Assert.InRange(m.TopAt(200), 268, 272); Assert.InRange(m.LowAt(200), 328, 332);
        Assert.InRange(m.TopAt(170), 276, 284);
        Assert.True(m.Holds(200, 300)); Assert.True(m.Holds(200, 262)); Assert.False(m.Holds(200, 345)); Assert.False(m.Holds(150, 300));
    }

    [Fact]
    public void What_is_drawn_along_something_becomes_a_line()
    {
        var m = HomeMark.Drawn([new(60, 200), new(100, 190), new(140, 189), new(180, 201)])!;
        Assert.True(m.IsLine);
        Assert.InRange(m.TopAt(120), 187, 193); Assert.InRange(m.X0, 59, 61); Assert.InRange(m.X1, 179, 181);
        // From right to left it is the same, and going back a little does no harm.
        var back = HomeMark.Drawn([new(180, 201), new(140, 189), new(150, 189), new(100, 190), new(60, 200)])!;
        Assert.True(back.IsLine);
        for (double x = 62; x < 178; x += 4) Assert.InRange(back.TopAt(x) - m.TopAt(x), -3.5, 1.5);
        Assert.Null(HomeMark.Drawn([new(60, 200), new(64, 201)]));
        Assert.Null(HomeMark.Drawn([new(60, 200), new(61, 300)]));
        Assert.Null(HomeMark.Drawn([new(60, 200)]));
    }

    [Fact]
    public void Marks_are_kept_as_numbers_and_old_boxes_are_still_understood()
    {
        foreach (var m in new[] { HomeMark.Drawn(Round(200, 300, 40, 30))!, HomeMark.Drawn([new(60, 200), new(100, 190), new(180, 201)])!, HomeMark.FromBox(new RectD(10, 20, 70, 80), 18) })
        {
            var again = HomeMark.Read(m.Write())!;
            Assert.Equal(m.IsLine, again.IsLine);
            for (double x = m.X0; x <= m.X1; x += 1.7) { Assert.InRange(again.TopAt(x) - m.TopAt(x), -.3, .3); Assert.InRange(again.LowAt(x) - m.LowAt(x), -.3, .3); }
        }
        var box = HomeMark.Read([20, 100, 80, 158])!;
        Assert.InRange(box.TopAt(50), 99.9, 100.1); Assert.InRange(box.LowAt(50), 157.9, 158.1); Assert.True(box.TopAt(21) > 104);
        Assert.Equal(20, box.X0, 3); Assert.Equal(80, box.X1, 3);
        foreach (var bad in new double[][] { [], [1], [1, 2, 3], [20, 100, 10, 158], [0, 0, 5, 1e9], [0, 2, 3, 4, double.NaN, 1, 1], [0, 2, 40, 10, 1, 1], [0, -2, 3, 10, 1, 1, 1], [0, 2, 3.5, 10, 1, 1, 1], [0, 2, 1e7, 10, 1, 1, 1] })
            Assert.Null(HomeMark.Read(bad));
    }

    [Fact]
    public void The_rubber_takes_away_what_it_goes_over()
    {
        var bar = HomeMark.FromBox(new RectD(20, 100, 320, 150), 20);
        Assert.Same(bar, Assert.Single(bar.Rubbed([new(100, 200), new(200, 200)], 10)));
        var two = bar.Rubbed([new(150, 60), new(150, 140)], 10);
        Assert.Equal(2, two.Count);
        Assert.InRange(two[0].X1, 137, 141); Assert.InRange(two[1].X0, 159, 163);
        Assert.InRange(two[1].TopAt(200), 99.9, 100.1);
        Assert.Empty(bar.Rubbed([new(10, 100), new(330, 100)], 12));
        // Its lower part may be crossed: a widget is large, and the snow lies at the top.
        var big = HomeMark.FromBox(new RectD(20, 100, 320, 400), 20);
        Assert.Same(big, Assert.Single(big.Rubbed([new(10, 300), new(330, 300)], 12)));
    }

    [Fact]
    public void Drawing_along_an_edge_puts_it_right()
    {
        var marks = new HomeMarks();
        marks.Start([HomeMark.FromBox(new RectD(20, 100, 80, 160), 18), HomeMark.FromBox(new RectD(110, 100, 170, 160), 18)]);
        marks.Draw(HomeMark.Drawn([new(22, 96), new(50, 92), new(79, 96)])!);
        Assert.Equal(2, marks.Now.Count);
        var m = marks.Now.Single(k => k.X0 < 100);
        Assert.InRange(m.TopAt(50), 90, 95); Assert.InRange(m.LowAt(50), 159, 161); Assert.False(m.IsLine);
        // Somewhere else it is a new one.
        marks.Draw(HomeMark.Drawn([new(200, 300), new(300, 300)])!);
        Assert.Equal(3, marks.Now.Count);
        // Across two neighbours: they become one.
        marks.Draw(HomeMark.Drawn([new(22, 98), new(168, 98)])!);
        Assert.Equal(2, marks.Now.Count);
        Assert.InRange(marks.Now.Max(k => k.Width), 140, 152);
        while (marks.CanUndo) marks.Undo();
        Assert.Equal(2, marks.Now.Count); Assert.InRange(marks.Now[0].TopAt(50), 99.9, 100.1);
    }

    [Fact]
    public void A_new_shape_takes_the_place_of_the_old_one()
    {
        var marks = new HomeMarks();
        marks.Start([HomeMark.FromBox(new RectD(20, 100, 80, 160), 18)]);
        marks.Draw(HomeMark.Drawn(Round(50, 130, 34, 34))!);
        Assert.InRange(Assert.Single(marks.Now).Width, 66, 70);
        Assert.False(marks.Take(200, 200));
        Assert.False(marks.Rub([new(300, 300)], 10));
        Assert.True(marks.Take(50, 130));
        Assert.Empty(marks.Now);
        marks.Undo(); Assert.Single(marks.Now);
        Assert.True(marks.Rub([new(20, 96), new(80, 96)], 12));
        Assert.Empty(marks.Now);
        marks.Undo(); marks.Undo(); Assert.Equal(60, Assert.Single(marks.Now).Width, 3); Assert.False(marks.CanUndo);
    }

    // ------------------------------------------------------------------ snow and cats on them

    static CatWorld World(params Surface[] on)
    {
        var w = new CatWorld(4) { ReducedMotion = true };
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 400, 800), new RectD(0, 0, 400, 760))]);
        w.Snow.On = true; w.Snow.Settled = true;
        w.SetSurfaces(on);
        return w;
    }

    [Theory]
    [InlineData(SnowStyle.Soft, SnowCaps.Behind)]
    [InlineData(SnowStyle.Soft, SnowCaps.Front)]
    [InlineData(SnowStyle.Pixel, SnowCaps.Behind)]
    [InlineData(SnowStyle.Pixel, SnowCaps.Front)]
    public void Snow_lies_along_the_edge_of_a_round_icon(SnowStyle style, SnowCaps caps)
    {
        var ball = HomeMark.Drawn(Round(200, 400, 45, 45, 80))!;
        var w = World();
        w.Snow.Style = style; w.Snow.Caps = caps;
        w.SetSurfaces([ball.ToSurface("a")]);
        w.Step(1 / 60.0);
        var b = w.Snow.Banks.Single(x => x.Id == "a");
        Assert.InRange(b.LineAt(200), 353, 357);
        Assert.InRange(b.LineAt(170), Circle(170, 200, 400, 45) - 3, Circle(170, 200, 400, 45) + 3);
        Assert.True(b.DepthAt(200) > 6 && b.DepthAt(157) < 3, $"{b.DepthAt(200)} {b.DepthAt(157)}");
        const double ds = 2;
        var s = Sprites.Snow(b, ds);
        var (left, top) = s.DevicePosition(b.X, b.Y, ds); int seen = 0;
        for (int x = 0; x < s.Width; x++)
        {
            double wx = (left + x + .5) / ds;
            int first = -1, last = -1;
            for (int y = 0; y < s.Height; y++) if ((s.Pixels[y * s.Width + x] >> 24) > 128) { if (first < 0) first = y; last = y; }
            if (first < 0) continue;
            seen++;
            // It begins above the edge and ends a little below it, wherever it is.
            double line = b.LineAt(wx);
            Assert.InRange((top + first) / ds, line - b.MaxDepth - 9, line + 6);
            Assert.InRange((top + last) / ds, line - 6, line + b.Hang + 9);
        }
        Assert.True(seen > 40 * ds, $"{seen}");
    }

    [Fact]
    public void Cats_stand_where_the_edge_is_level_and_not_on_a_steep_one()
    {
        // Wide and slightly bent, a round one, and a pointed one.
        var hill = HomeMark.Drawn([new(20, 300), new(80, 290), new(160, 284), new(240, 290), new(300, 300)])!;
        var peak = HomeMark.Drawn([new(300, 600), new(330, 540), new(360, 600)])!;
        var w = World(hill.ToSurface("hill"), peak.ToSurface("peak"));
        w.Climbs = true;
        w.Step(1 / 60.0);
        Assert.Equal(3, w.Snow.Banks.Count);                    // the ground, and snow on the peak too
        var c = w.AddCat(new CatProfile(), 160);
        w.Place(c, 160, "hill");
        for (int i = 0; i < 60 * 90; i++)
        {
            w.Step(1 / 60.0);
            if (c.IsAirborne || c.PlatformId is null) continue;
            Assert.Equal("hill", c.PlatformId);
            Assert.InRange(c.Y, hill.TopAt(c.X) - 1.5, hill.TopAt(c.X) + 1.5);
        }
    }

    [Fact]
    public void A_cat_that_falls_lands_on_the_edge_itself()
    {
        var hill = HomeMark.Drawn([new(20, 320), new(100, 300), new(180, 290), new(260, 300), new(340, 320)])!;
        var w = World(hill.ToSurface("hill"));
        w.Step(1 / 60.0);
        var c = w.AddCat(new CatProfile(), 100, dropIn: true);
        for (int i = 0; i < 60 * 6 && c.PlatformId is null; i++) w.Step(1 / 60.0);
        Assert.Equal("hill", c.PlatformId);
        Assert.InRange(c.Y, hill.TopAt(c.X) - 1.5, hill.TopAt(c.X) + 1.5);
    }

    [Fact]
    public void Snow_on_a_slope_is_wiped_only_where_the_finger_is()
    {
        var roof = HomeMark.Drawn([new(60, 400), new(200, 320), new(340, 400)])!;
        var w = World(roof.ToSurface("roof"));
        w.Step(1 / 60.0);
        var b = w.Snow.Banks.Single(x => x.Id == "roof");
        double left = b.DepthAt(100), mid = b.DepthAt(200);
        Assert.True(left > 2 && mid > 5, $"{left} {mid}");
        w.Snow.Brush(80, 700, 320, 700);                        // far below
        Assert.Equal(left, b.DepthAt(100), 3);
        w.Snow.Brush(80, roof.TopAt(200) - 3, 320, roof.TopAt(200) - 3);   // level, through the top only
        Assert.True(b.DepthAt(200) < mid * .4); Assert.True(b.DepthAt(100) > left * .9);
    }

    [Fact]
    public void Another_shape_for_the_same_place_gives_the_snow_another_form()
    {
        var w = World(HomeMark.FromBox(new RectD(100, 300, 160, 360), 20).ToSurface("a"));
        w.Step(1 / 60.0);
        var b = w.Snow.Banks.Single(x => x.Id == "a");
        int seen = b.Version; double was = b.LineAt(102);
        w.SetSurfaces([HomeMark.FromBox(new RectD(100, 300, 160, 360), 2).ToSurface("a")]);
        w.Step(1 / 60.0);
        Assert.Same(b, w.Snow.Banks.Single(x => x.Id == "a"));
        Assert.True(b.Version != seen && b.LineAt(102) < was - 2 && b.DepthAt(130) > 5);
    }

    // ------------------------------------------------------------------ finding them

    static readonly Rgb Dark = new(20, 30, 60), Light = new(120, 160, 200);

    static uint[] On(uint[] front, Rgb c)
    {
        var px = new uint[front.Length];
        for (int i = 0; i < px.Length; i++) px[i] = Mix(front[i], c);
        return px;
    }
    static uint Mix(uint f, Rgb c)
    {
        uint ia = 255 - (f >> 24);
        uint V(int sh, double b) => Math.Min(255, (f >> sh & 255) + ((uint)b * ia + 127) / 255) << sh;
        return 0xFF000000 | V(16, c.R) | V(8, c.G) | V(0, c.B);
    }

    [Fact]
    public void Everything_on_the_screen_is_cut_out_whatever_the_wallpaper()
    {
        int icons = 0, seen = 0, found = 0, wrong = 0; double worst = 0;
        for (int seed = 0; seed < 10; seed++)
        {
            var home = new FakeHome(seed, seed % 3 == 0 ? 5 : 4);
            var cut = new HomeCutout(On(home.Front, Dark), On(home.Front, Light), home.W, home.H, home.S, 30, 48);
            Assert.True(cut.Good);
            var want = home.Icons.Select(i => (Box: i.Box, i.Framed)).Concat(home.Bars.Select(b => (Box: b, Framed: true))).ToList();
            icons += want.Count; found += cut.Found.Count;
            bool Meant(HomeMark m, RectD r) => Math.Abs(m.X0 * home.S - r.X0) < 14 && Math.Abs(m.X1 * home.S - r.X1) < 14 && Math.Abs(m.Y0 * home.S - r.Y0) < 14;
            foreach (var (box, framed) in want)
            {
                if (cut.Found.FirstOrDefault(m => Meant(m, box)) is not { } m) continue;
                seen++;
                if (framed) worst = Math.Max(worst, Math.Max(Math.Abs(m.TopAt((m.X0 + m.X1) / 2) * home.S - box.Y0), Math.Max(Math.Abs(m.X0 * home.S - box.X0), Math.Abs(m.X1 * home.S - box.X1))));
            }
            wrong += cut.Found.Count(m => !want.Any(i => Meant(m, i.Box)));
        }
        Assert.True(seen == icons && wrong == 0 && worst < 2, $"{seen} of {icons}, wrong {wrong} of {found}, off by {worst:0.0} px");
    }

    /// <summary>A picture without anything in it, 2 pixels for each dp.</summary>
    static (uint[] Px, Painter P) Empty()
    {
        var px = new uint[720 * 1560]; var p = new Painter(px, 720, 1560);
        p.SetTransform(0, 0, 0, 2);
        return (px, p);
    }
    static HomeCutout Cut(uint[] front) => new(On(front, Dark), On(front, Light), 720, 1560, 2, 30, 48);

    static List<(double X, double Y)> Box(double x0, double y0, double x1, double y1, double r = 0)
    {
        if (r <= 0) return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)];
        return [.. Painter.ArcPoints(x1 - r, y0 + r, r, -Math.PI / 2, 0, 8), .. Painter.ArcPoints(x1 - r, y1 - r, r, 0, Math.PI / 2, 8),
            .. Painter.ArcPoints(x0 + r, y1 - r, r, Math.PI / 2, Math.PI, 8), .. Painter.ArcPoints(x0 + r, y0 + r, r, Math.PI, Math.PI * 1.5, 8)];
    }

    [Fact]
    public void Round_ones_panes_of_glass_and_clocks_are_found_as_they_are()
    {
        var (px, p) = Empty();
        var white = new Rgb(255, 255, 255);
        // The veil behind the phone's own bar, a clock, a pane with words on it, a round widget, words alone.
        for (int y = 0; y < 60; y++) p.FillPolygon(Box(0, y, 360, y + 1), new Rgb(0, 0, 0), .3 * (1 - y / 60.0));
        for (int i = 0; i < 4; i++) { double x = 90 + i * 40 + (i > 1 ? 24 : 0); p.LineWidth = 6; p.StrokePolyline([(x, 103), (x + 28, 103), (x + 28, 153), (x, 153), (x, 103)], white); }
        p.FillCircle(174, 118, 4, white); p.FillCircle(174, 140, 4, white);
        p.FillPolygon(Box(30, 220, 330, 330, 24), white, .22);
        for (int i = 0; i < 9; i++) p.StrokeLine(60 + i * 14, 250, 60 + i * 14, 264, white);
        p.FillCircle(100, 430, 50, new Rgb(200, 60, 60));
        p.LineWidth = 1.5; for (int i = 0; i < 9; i++) p.StrokeLine(220 + i * 8, 430, 220 + i * 8, 441, white);
        var found = Cut(px).Found;
        Assert.True(found.Count == 3, string.Join("; ", found.Select(m => $"{m.X0:0}..{m.X1:0} {m.Y0:0}..{m.Y1:0}")));
        var (clock, pane, ball) = (found[0], found[1], found[2]);
        Assert.InRange(clock.X0, 84, 90); Assert.InRange(clock.X1, 262, 268); Assert.InRange(clock.Y0, 98, 102);
        for (double x = 95; x < 260; x += 5) Assert.InRange(clock.TopAt(x), 98, 102);
        Assert.InRange(pane.X0, 29, 31.5); Assert.InRange(pane.X1, 328.5, 331); Assert.InRange(pane.TopAt(180), 219, 221); Assert.InRange(pane.TopAt(32), 226, 244);
        for (double x = 54; x < 146; x += 4) Assert.InRange(Math.Sqrt((x - 100) * (x - 100) + (ball.TopAt(x) - 430) * (ball.TopAt(x) - 430)), 48.8, 51.2);
    }

    /// <summary>A search bar of which one tenth is to be seen, with small signs in it, on a veil at the lower edge that gets darker.</summary>
    [Fact]
    public void A_bar_that_is_hardly_to_be_seen_is_found_too()
    {
        var (px, p) = Empty();
        var white = new Rgb(255, 255, 255);
        for (int y = 560; y < 780; y++) p.FillPolygon(Box(0, y, 360, y + 1), new Rgb(0, 0, 0), .4 * (y - 560) / 220.0);
        p.FillPolygon(Box(26, 602, 334, 646, 22), white, .1);
        p.FillCircle(48, 624, 10, new Rgb(230, 80, 60)); p.LineWidth = 2; p.StrokeLine(270, 614, 270, 634, white); p.StrokeLine(312, 614, 312, 634, white);
        p.FillPolygon(Box(150, 300, 206, 356, 19), new Rgb(60, 90, 180));
        var cut = Cut(px); var found = cut.Found;
        Assert.True(found.Count == 2, string.Join("; ", found.Select(m => $"{m.X0:0}..{m.X1:0} {m.Y0:0}..{m.Y1:0}")));
        var bar = found[1];
        Assert.InRange(bar.X0, 25, 28); Assert.InRange(bar.X1, 332, 335);
        for (double x = 60; x < 300; x += 10) { Assert.InRange(bar.TopAt(x), 601, 603); Assert.InRange(bar.LowAt(x), 645, 647); }
        // A tap on it, and a line round it, mean the bar and not only the sign in it.
        Assert.InRange(cut.At(180, 624)!.Width, 304, 309);
        Assert.InRange(cut.Inside(Round(180, 624, 172, 36))!.Width, 304, 309);
    }

    /// <summary>How often a line goes up and down again by more than a little.</summary>
    static int Bends(IReadOnlyList<float> v, double least)
    {
        int n = 0, way = 0; double from = v[0];
        foreach (double y in v)
        {
            if (way >= 0 && y > from || way <= 0 && y < from) { if (Math.Abs(y - from) > least && way == 0) way = Math.Sign(y - from); if (way != 0) from = y; }
            else if (Math.Abs(y - from) > least) { n++; way = -way; from = y; }
        }
        return n;
    }

    [Fact]
    public void An_icon_like_a_splash_gets_one_soft_line_over_the_whole_of_it()
    {
        var (px, p) = Empty();
        var pink = new Rgb(240, 150, 180);
        // A star with many thin points, two paws side by side, hair standing up.
        var star = Enumerable.Range(0, 18).Select(i => (i % 2 == 0 ? 28.0 : 17, i * Math.PI / 9 - Math.PI / 2)).Select(q => (80 + q.Item1 * Math.Cos(q.Item2), 200 + q.Item1 * Math.Sin(q.Item2))).ToList();
        p.FillPolygon(star, pink);
        p.FillEllipse(196, 200, 13, 27, pink); p.FillEllipse(224, 203, 13, 24, pink); p.FillCircle(210, 214, 16, pink);
        p.FillCircle(310, 208, 20, pink); p.LineWidth = 2; for (int i = -3; i <= 3; i++) p.StrokeLine(310 + i * 5, 200, 310 + i * 6, 176 + Math.Abs(i) * 3 + i % 2 * 4, pink);
        var found = Cut(px).Found;
        Assert.Equal(3, found.Count);
        foreach (var m in found)
        {
            Assert.InRange(Bends(m.Top, .6), 0, 3);
            Assert.InRange(Bends(m.Low!, .6), 0, 3);
            // No corners in the middle of it.
            for (int i = 4; i < m.Top.Count - 4; i++) Assert.True(Math.Abs(m.Top[i - 1] - 2 * m.Top[i] + m.Top[i + 1]) < 1.6, $"{m.X0:0}: {string.Join(' ', m.Top.Select(y => $"{y:0.0}"))}");
        }
        var paws = found.Single(m => m.X0 > 170 && m.X0 < 200);
        Assert.InRange(paws.TopAt(196), 172, 175); Assert.InRange(paws.TopAt(224), 178, 182);
        Assert.InRange(paws.TopAt(210), 174, 184);                                  // over the cleft, not into it (there it goes down to 198)
        // What is even stays as it is.
        var even = HomeMark.FromBox(new RectD(100, 100, 160, 160), 20);
        var same = even.Smoothed();
        for (int i = 0; i < even.Top.Count; i++) { Assert.Equal(even.Top[i], same.Top[i], 1f); Assert.Equal(even.Low![i], same.Low![i], 1f); }
    }

    [Fact]
    public void Snow_lies_in_one_soft_curve_on_an_icon_that_is_a_little_picture()
    {
        // The upper edges of a camera with its button, of a pair of headphones, and of something with two ears.
        (double X, double Y)[][] things =
        [
            [(0, 0), (2, -7), (6, -10.5), (32, -11.5), (34, -20), (37, -22.3), (41, -21.5), (43.5, -12), (49, -11), (52.7, -5)],
            [(0, 0), (6.7, -4.8), (14.3, -8.6), (20, -14.3), (29.5, -17.1), (37, -15.2), (42.9, -9.5), (52.4, -5.7), (59.4, -7.6)],
            [(0, 0), (6, -16), (16, -6), (40, -6), (50, -16), (56, 0)],
        ];
        foreach (var thing in things)
        {
            double wide = thing[^1].X; int n = (int)Math.Round(wide / 2);
            float Edge(int i)
            {
                double x = i * wide / n; int j = 1;
                while (j < thing.Length - 1 && thing[j].X < x) j++;
                return (float)(300 + thing[j - 1].Y + (thing[j].Y - thing[j - 1].Y) * (x - thing[j - 1].X) / (thing[j].X - thing[j - 1].X));
            }
            float[] top = [.. Enumerable.Range(0, n + 1).Select(Edge)];
            var m = HomeMark.FromEdges(100, wide / n, top, [.. top.Select(_ => 340f)])!;
            Assert.Equal(top, m.Top);                                                   // the thing itself keeps its form
            var lie = m.Lie;
            string all = string.Join(' ', lie.Select(y => $"{y:0.0}"));
            // Up and down again once, without a corner.
            int turns = 0, way = 0;
            for (int i = 1; i < lie.Count; i++) if (Math.Abs(lie[i] - lie[i - 1]) > .12 && Math.Sign(lie[i] - lie[i - 1]) is var s && s != way) { if (way != 0) turns++; way = s; }
            Assert.True(turns <= 1, all);
            for (int i = 1; i < lie.Count - 1; i++) Assert.True(Math.Abs(lie[i - 1] - 2 * lie[i] + lie[i + 1]) < .8, all);
            // The tips stick out of it.
            Assert.True(lie.Min() > m.Y0 + 2, all);
            var place = m.ToSurface("a", 20);
            Assert.Equal(lie.Min(), (float)place.Y, 2);
            Assert.Equal(120, place.X0, 6);
            Assert.Equal(lie[n / 2] - lie.Min(), place.Edge![n / 2], 2);
        }
        // What is even keeps its own edge, whether level, with round corners or round altogether; and so does a line.
        var ball = HomeMark.FromEdges(100, 2, [.. Enumerable.Range(0, 29).Select(i => (float)(300 - Math.Sqrt(Math.Max(0, 28 * 28 - (i * 2 - 28) * (i * 2 - 28)))))], [.. Enumerable.Repeat(300f, 29)])!;
        foreach (var even in new[] { HomeMark.FromBox(new RectD(100, 100, 160, 160), 20), HomeMark.FromBox(new RectD(20, 100, 390, 150), 24), HomeMark.FromBox(new RectD(20, 100, 380, 220), 0), ball })
            Assert.Equal(even.Top, even.Lie);
    }

    [Fact]
    public void The_number_of_messages_on_an_icon_does_not_count()
    {
        var (px, p) = Empty();
        for (int i = 0; i < 8; i++)
        {
            double x = 26 + i % 4 * 84, y = 200 + i / 4 * 110;
            p.FillPolygon(Box(x, y, x + 56, y + 56, 19), new Rgb(60 + i * 20, 90, 180));
            if (i is 2 or 5) p.FillCircle(x + 53, y + 4, 11, new Rgb(240, 90, 40));
        }
        var found = Cut(px).Found;
        Assert.Equal(8, found.Count);
        Assert.All(found, m => Assert.True(Math.Abs(m.Width - 56) < 1.5 && Math.Abs(m.Y1 - m.Y0 - 56) < 1.5, $"{m.X0} {m.Width} {m.Y0} {m.Y1}"));
        Assert.All(found, m => Assert.InRange(m.TopAt(m.X1 - 1) - m.Y0, 7, 20));
    }

    [Fact]
    public void A_line_round_something_means_the_thing_itself()
    {
        var (px, p) = Empty();
        var white = new Rgb(255, 255, 255);
        p.FillCircle(100, 300, 40, new Rgb(200, 60, 60)); p.LineWidth = 1.5; for (int i = 0; i < 9; i++) p.StrokeLine(66 + i * 9, 352, 66 + i * 9, 361, white);
        p.FillPolygon(Box(200, 280, 330, 340, 10), white, .25);
        p.FillPolygon(Box(60, 500, 100, 540, 6), white); p.FillPolygon(Box(120, 510, 160, 540, 6), white);
        var cut = Cut(px);
        // Loosely round a ball and the words below it, round a pane of glass, round two things at once.
        var ball = cut.Inside(Round(100, 312, 62, 66))!;
        Assert.InRange(ball.X0, 59, 61); Assert.InRange(ball.X1, 139, 141);
        for (double x = 66; x < 134; x += 4) Assert.InRange(ball.TopAt(x), Circle(x, 100, 300, 40) - 1.2, Circle(x, 100, 300, 40) + 1.2);
        var pane = cut.Inside(Round(265, 310, 95, 60))!;
        Assert.InRange(pane.X0, 198, 202); Assert.InRange(pane.TopAt(265), 278.5, 281.5);
        var two = cut.Inside(Round(110, 520, 75, 45))!;
        Assert.InRange(two.X0, 59, 61); Assert.InRange(two.X1, 159, 161); Assert.InRange(two.TopAt(80), 499, 501); Assert.InRange(two.TopAt(140), 509, 511); Assert.InRange(two.TopAt(110), 500, 512);
        // Where there is nothing, nothing is found; a part of something large is what was drawn.
        Assert.Null(cut.Inside(Round(300, 600, 40, 40)));
        var part = cut.Inside(Round(100, 310, 18, 18))!;
        Assert.InRange(part.X0, 80, 84); Assert.InRange(part.TopAt(100), 290, 294);
        // A tap finds what is there, also small things, and nothing on the bare wallpaper.
        Assert.InRange(cut.At(100, 300)!.Width, 79, 81); Assert.InRange(cut.At(265, 310)!.Width, 128, 132); Assert.Null(cut.At(300, 600));
        Assert.InRange(cut.At(65, 505)!.Width, 39, 41);
    }

    [Fact]
    public void Pictures_that_do_not_fit_give_nothing()
    {
        var home = new FakeHome(3);
        Assert.False(new HomeCutout(home.Shot(), home.Shot(), home.W, home.H, home.S).Good);
        Assert.False(new HomeCutout(On(home.Front, Dark), On(home.Front, Dark), home.W, home.H, home.S).Good);
        var none = new HomeCutout(home.Shot(), home.Shot(), home.W, home.H, home.S);
        Assert.Empty(none.Found); Assert.Null(none.At(100, 200)); Assert.Null(none.Inside(Round(100, 200, 50, 50)));
    }
}
