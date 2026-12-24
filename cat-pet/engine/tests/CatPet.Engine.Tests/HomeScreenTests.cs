using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>A phone's home screen: finding the icons in a screenshot, snow on them, and cats that go from one to the next.</summary>
public class HomeScreenTests
{
    static double Centre(RectD r) => (r.X0 + r.X1) / 2;
    static bool Same(RectD a, RectD b, double s) => Math.Abs(Centre(a) - Centre(b)) < .13 * s && Math.Abs(a.Y0 - b.Y0) < .13 * s && Math.Abs(a.X1 - a.X0 - (b.X1 - b.X0)) < .22 * s;

    [Fact]
    public void Icons_and_bars_are_found_in_screenshots()
    {
        int framed = 0, seen = 0, plain = 0, plainSeen = 0, bars = 0, barsSeen = 0, found = 0, wrong = 0;
        var gate = new object();
        Parallel.For(0, 48, new ParallelOptions { MaxDegreeOfParallelism = 2 }, seed =>
        {
            var home = new FakeHome(seed, seed % 3 == 0 ? 5 : 4, busy: seed % 4 != 1);
            var pic = new HomePicture(home.Shot(), home.W, home.H);
            double s = home.Icons[0].Box.X1 - home.Icons[0].Box.X0;
            lock (gate)
            {
                foreach (var (box, frame) in home.Icons)
                {
                    bool ok = pic.Found.Any(f => Same(f, box, s));
                    if (frame) { framed++; if (ok) seen++; } else { plain++; if (ok) plainSeen++; }
                }
                foreach (var b in home.Bars) { bars++; if (pic.Found.Any(f => Same(f, b, s))) barsSeen++; }
                found += pic.Found.Count;
                wrong += pic.Found.Count(f => !home.Icons.Any(i => Same(f, i.Box, s)) && !home.Bars.Any(b => Same(f, b, s)));
            }
        });
        string all = $"framed {seen}/{framed}, without a frame {plainSeen}/{plain}, bars {barsSeen}/{bars}, wrong {wrong}/{found}";
        Assert.True(seen > framed * .98 && plainSeen > plain * .9 && barsSeen > bars * .7 && wrong < found * .04, all);
    }

    /// <summary>Northern lights, hills, a horizon: a wallpaper may have level edges from one side of the screen to the other. They are not things.</summary>
    [Fact]
    public void Bands_in_the_wallpaper_are_not_taken_for_bars()
    {
        int w = 540, h = 1170, bands = 0, icons = 0, seen = 0;
        for (int seed = 0; seed < 6; seed++)
        {
            var r = new Random(seed); var paper = new uint[w * h]; int y = 0;
            while (y < h)
            {
                int till = Math.Min(h, y + r.Next(70, 170)); uint c = 0xFF000000u | (uint)r.Next(0x1000000);
                for (; y < till; y++) Array.Fill(paper, c, y * w, w);
            }
            var home = new FakeHome(seed, wallpaper: paper);
            var pic = new HomePicture(home.Shot(), w, h);
            double s = home.Icons[0].Box.X1 - home.Icons[0].Box.X0;
            bands += pic.Found.Count(f => f.X0 < w * .02 && f.X1 > w * .98);
            foreach (var (box, framed) in home.Icons.Where(i => i.Framed)) { icons++; if (pic.Found.Any(f => Same(f, box, s))) seen++; }
        }
        Assert.True(bands == 0 && seen > icons * .8, $"bands {bands}, icons {seen}/{icons}");
    }

    [Fact]
    public void A_tap_finds_the_icon_meant_and_a_stroke_the_bar()
    {
        for (int seed = 0; seed < 6; seed++)
        {
            var home = new FakeHome(seed);
            var pic = new HomePicture(home.Shot(), home.W, home.H);
            double s = home.Icons[0].Box.X1 - home.Icons[0].Box.X0;
            foreach (var (box, framed) in home.Icons.Where(i => i.Framed))
                Assert.True(Same(pic.At(Centre(box) + s * .2, box.Y0 + s * .7), box, s), $"{seed} {box}");
            foreach (var b in home.Bars)
            {
                var r = pic.Bar(b.X0 + 12, b.X1 - 9, b.Y0 + 7);
                Assert.True(Math.Abs(r.Y0 - b.Y0) < 5 && Math.Abs(r.X0 - b.X0) < 18 && Math.Abs(r.X1 - b.X1) < 18, $"{seed} {b} {r}");
            }
        }
    }

    [Fact]
    public void A_picture_without_icons_gives_none_and_taps_still_work()
    {
        var px = new uint[540 * 1170]; Array.Fill(px, 0xFFF0F4FFu);
        var pic = new HomePicture(px, 540, 1170);
        Assert.Empty(pic.Found);
        var r = pic.At(200, 600);
        Assert.InRange(Centre(r), 199, 201); Assert.True(r.Y0 < 600 && r.Y1 > 600);
    }

    // ------------------------------------------------------------------ the cats and the snow on them

    /// <summary>The home screen of <see cref="FakeHome"/> in dp, as the phone app sets it up.</summary>
    static (CatWorld W, List<Surface> Spots) Home(int seed = 3)
    {
        var home = new FakeHome(seed);
        var w = new CatWorld(seed, () => new DateTime(2026, 12, 24, 14, 0, 0)) { Scale = .8, KeepInView = true, Climbs = true, FollowCursor = false };
        double h = home.H / home.S;
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 411, h), new RectD(0, 0, 411, h - 48))]);
        var spots = home.Icons.Select(i => i.Box).Concat(home.Bars).Select((b, i) => new Surface("spot:" + i, SurfaceKind.Widget, b.X0 / home.S - 3, b.X1 / home.S + 3, b.Y0 / home.S)).ToList();
        w.SetSurfaces(spots);
        w.Snow.Caps = SnowCaps.Front; w.Snow.Settled = true; w.Snow.Style = SnowStyle.Soft;
        w.Snow.On = true;
        return (w, spots);
    }

    [Fact]
    public void Cats_go_all_over_the_home_screen()
    {
        var been = new HashSet<string>();
        double highest = 1e9;
        for (int seed = 1; seed <= 4; seed++)
        {
            var (w, spots) = Home(seed);
            var c = w.AddCat(new CatProfile { Curious = .7 }, x: 200);
            for (int i = 0; i < 5 * 60 * 30; i++)
            {
                c.Needs.Energy = 90; c.Needs.Food = 90;
                w.Step(1 / 30.0);
                Assert.InRange(c.X, 0, 411);
                if (c.PlatformId is { } id && !c.IsAirborne) { been.Add(seed + id); highest = Math.Min(highest, c.Y); }
            }
        }
        Assert.True(been.Count > 40 && highest < 260, $"{been.Count} places, up to {highest:0}");
    }

    [Fact]
    public void Without_climbing_a_cat_does_not_go_from_platform_to_platform()
    {
        var (w, _) = Home();
        w.Climbs = false;
        var c = w.AddCat(new CatProfile { Curious = 1 }, x: 200);
        string? was = null;
        for (int i = 0; i < 4 * 60 * 30; i++)
        {
            c.Needs.Energy = 90; c.Needs.Food = 90;
            w.Step(1 / 30.0);
            if (c.State == CatState.JumpUp) Assert.True(was is null || c.PlatformId is null || c.PlatformId == was);
            if (!c.IsAirborne) was = c.PlatformId;
        }
    }

    [Theory]
    [InlineData(SnowStyle.Soft)]
    [InlineData(SnowStyle.Pixel)]
    public void Caps_hang_over_the_icons_and_are_there_at_once(SnowStyle style)
    {
        var (w, spots) = Home();
        w.Snow.Style = style;
        w.Step(1 / 30.0);
        var caps = w.Snow.Banks.Where(b => !b.IsGround).ToList();
        Assert.Equal(spots.Count, caps.Count);
        foreach (var b in caps)
        {
            Assert.True(b.MaxDepth > 5, b.Id);
            var s = Sprites.Snow(b, 2);
            int below = 0, above = 0;
            for (int y = 0; y < s.Height; y++) for (int x = 0; x < s.Width; x++) if (s.Pixels[y * s.Width + x] >> 24 > 128) { if (y >= s.AnchorY) below++; else above++; }
            Assert.True(above > 400 && below > 100 && below < above, $"{b.Id}: {above} above, {below} below");
        }
        // Not all alike.
        Assert.True(caps.Select(b => Math.Round(b.MaxDepth, 2)).Distinct().Count() > 3);
        // Behind the icons they come down at the sides as well.
        w.Snow.Caps = SnowCaps.Behind;
        w.Step(1 / 30.0);
        var one = w.Snow.Banks.First(b => !b.IsGround);
        var sp = Sprites.Snow(one, 2);
        Assert.True(sp.Pixels[((int)sp.AnchorY + 16) * sp.Width + sp.Width / 2] >> 24 > 200);
        // Leaving the home screen makes no powder; coming back, the snow is there.
        w.SetSurfaces([]); w.Step(1 / 30.0);
        Assert.DoesNotContain(w.Particles, p => p.Kind == ParticleKind.Snow);
        Assert.DoesNotContain(w.Snow.Banks, b => !b.IsGround);
        w.SetSurfaces(spots); w.Step(1 / 30.0);
        Assert.All(w.Snow.Banks.Where(b => !b.IsGround), b => Assert.True(b.MaxDepth > 5));
    }

    [Fact]
    public void A_finger_brushes_the_snow_off_an_icon_and_it_comes_back()
    {
        var (w, spots) = Home();
        w.Step(1 / 30.0);
        var s = spots[0]; double mid = (s.X0 + s.X1) / 2;
        var b = w.Snow.Banks.Single(x => x.Id == s.Id);
        Assert.False(w.Snow.Brush(mid, s.Y + 40, mid, s.Y + 60));
        Assert.True(w.Snow.Brush(s.X0, s.Y - 3, s.X1, s.Y - 3));
        Assert.True(b.DepthAt(mid) < 2);
        Assert.NotEmpty(w.Particles);
        for (int i = 0; i < 40 * 30; i++) w.Step(1 / 30.0);
        Assert.True(b.DepthAt(mid) > 4);
    }
}
