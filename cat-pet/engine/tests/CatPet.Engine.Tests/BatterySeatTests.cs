using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>The cat behind the phone's battery sign.</summary>
public class BatterySeatTests
{
    // A Galaxy A56, and what was measured on its screenshots.
    const int Wide = 1080, Bar = 100;
    const double Density = 2.625;
    static readonly (int, int) Cat = (125, 156);

    static BatterySeat Seat(bool mark = false, double right = 0, double down = 0, double size = 1) => BatterySeat.Of(Wide, Bar, Density, mark, right, down, size, Cat)!.Value;

    static uint[] Solid(uint c) { var px = new uint[125 * 156]; Array.Fill(px, c); return px; }

    [Fact]
    public void The_hole_lies_where_the_sign_of_the_phone_is()
    {
        var plain = Seat();
        Assert.Equal((971.0, 1034.0), (plain.SignX, plain.SignX + plain.SignWidth), Near(1));
        Assert.Equal((39.0, 76.0), (plain.SignY, plain.SignY + plain.SignHeight), Near(.5));
        // With a bolt or a leaf it grows to the left, and the cat goes along.
        var mark = Seat(mark: true);
        Assert.Equal((955.0, 1034.0), (mark.SignX, mark.SignX + mark.SignWidth), Near(1.5));
        Assert.Equal((plain.X - 16, plain.Y, plain.Width, plain.Height), (mark.X, mark.Y, mark.Width, mark.Height));
        // The bars of the signal, 13 pixels before the sign, are not covered.
        Assert.InRange(plain.SignX - plain.X, 5, 10);
    }

    static IEqualityComparer<(double, double)> Near(double by) => EqualityComparer<(double, double)>.Create((a, b) => Math.Abs(a.Item1 - b.Item1) <= by && Math.Abs(a.Item2 - b.Item2) <= by, _ => 0);

    [Fact]
    public void It_never_leaves_the_status_bar()
    {
        foreach (var (wide, bar, density) in new[] { (Wide, Bar, Density), (1080, 63, 2.625), (720, 48, 2.0), (1440, 145, 3.5), (1080, 131, 2.625), (360, 24, 1.0) })
            foreach (bool mark in new[] { false, true })
                for (double right = -BatterySeat.MostSide - 20; right <= BatterySeat.MostSide + 20; right += 10)
                    for (double down = -BatterySeat.MostUp - 4; down <= BatterySeat.MostUp + 4; down += 4)
                        foreach (double size in new[] { .1, .7, 1, 1.2, 9 })
                        {
                            var s = BatterySeat.Of(wide, bar, density, mark, right, down, size, Cat)!.Value;
                            Assert.True(s.X >= 0 && s.Y >= 0 && s.X + s.Width <= wide && s.Y + s.Height <= bar, $"{wide} x {bar} at {density}: {s}");
                            Assert.InRange(s.Width / (double)s.Height, .7, .9);
                        }
    }

    [Fact]
    public void Nothing_of_the_cat_shines_through_the_sign()
    {
        foreach (bool mark in new[] { false, true })
            foreach (double right in new[] { -30.0, -3, 0, 2 })
                foreach (double down in new[] { -6.0, 0, 5 })
                    foreach (double size in new[] { .7, 1, 1.2 })
                    {
                        var s = Seat(mark, right, down, size);
                        var px = s.Picture(Solid(0xFFFFFFFF), 125, 156);
                        Assert.Equal(s.Width * s.Height, px.Length);
                        double r = s.SignHeight / 2;
                        int inside = 0, seen = 0;
                        for (int y = 0; y < s.Height; y++)
                            for (int x = 0; x < s.Width; x++)
                            {
                                double cx = s.X + x + .5, cy = s.Y + y + .5, dx = cx - Math.Clamp(cx, s.SignX + r, s.SignX + s.SignWidth - r), dy = cy - s.SignY - r;
                                if (dx * dx + dy * dy < r * r) { inside++; Assert.Equal(0u, px[y * s.Width + x]); }
                                else if (dx * dx + dy * dy > (r + 5) * (r + 5)) { seen++; Assert.True(px[y * s.Width + x] >> 24 > 70); }
                            }
                        Assert.True(inside > 500 && seen > 300, $"{s}: {inside}, {seen}");
                    }
    }

    [Fact]
    public void Its_head_looks_out_over_the_sign_and_its_paws_and_tail_under_it()
    {
        if (Cat3dTests.Folder is null) return;
        var pack = ModelPack.LoadZip(Path.Combine(Cat3dTests.Folder, "saimai-smooth.auracat"));
        var sit = CatPortrait.Of(pack, new CatProfile { Model = pack.Id }, 125, 156)!;
        var px = new uint[sit.Width * sit.Height];
        for (int y = 0; y < sit.Height; y++) for (int x = 0; x < sit.Width; x++) px[y * sit.Width + x] = sit.Pixels[y * sit.Width + sit.Width - 1 - x];
        foreach (bool mark in new[] { false, true })
        {
            var s = Seat(mark);
            var cat = s.Picture(px, sit.Width, sit.Height);
            int Full(double y0, double y1) => Enumerable.Range(0, cat.Length).Count(i => cat[i] >> 24 > 200 && s.Y + i / s.Width >= y0 && s.Y + i / s.Width < y1);
            // Of the 5 600 pixels of the picture; the ears and the eyes alone are about 700.
            Assert.True(Full(0, s.SignY) > 800, $"head {Full(0, s.SignY)}");
            Assert.True(Full(s.SignY + s.SignHeight, Bar) > 200, $"paws and tail {Full(s.SignY + s.SignHeight, Bar)}");
            // Premultiplied: no colour is brighter than its cover.
            Assert.All(cat, c => Assert.True((c >> 16 & 255) <= c >> 24 && (c >> 8 & 255) <= c >> 24 && (c & 255) <= c >> 24));
        }
    }

    [Fact]
    public void The_sliders_move_the_cat_and_the_hole_together()
    {
        var a = Seat();
        var b = Seat(right: -10, down: 2);
        Assert.Equal((a.SignX - 26.25, a.SignY + 5.25), (b.SignX, b.SignY), Near(.01));
        Assert.Equal((a.X - 26.0, a.Y + 5.0), (b.X, b.Y), Near(1));
        var big = Seat(size: 1.2);
        Assert.Equal((a.SignX, a.SignY, a.SignWidth, a.SignHeight), (big.SignX, big.SignY, big.SignWidth, big.SignHeight));
        Assert.True(big.Height > a.Height * 1.17 && Seat(size: .7).Height < a.Height * .72);
    }

    [Fact]
    public void No_room_no_cat()
    {
        Assert.Null(BatterySeat.Of(Wide, 0, Density, false, 0, 0, 1, Cat));
        Assert.Null(BatterySeat.Of(0, Bar, Density, false, 0, 0, 1, Cat));
        Assert.Null(BatterySeat.Of(Wide, Bar, 0, false, 0, 0, 1, Cat));
        Assert.Null(BatterySeat.Of(Wide, Bar, Density, false, 0, 0, 1, (0, 0)));
    }
}
