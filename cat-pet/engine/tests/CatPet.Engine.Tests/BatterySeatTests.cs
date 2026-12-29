using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>Where the cat at the phone's battery sign sits, lies and hangs.</summary>
public class BatterySeatTests
{
    // A Galaxy A56, and what was measured on its screenshots.
    const int Wide = 1080, Bar = 100;
    const double Density = 2.625;
    static readonly BatteryPose[] Poses = Enum.GetValues<BatteryPose>(), InBar = [.. Poses.Where(p => p != BatteryPose.Hanging)];

    static BatterySeat Seat(BatteryPose pose = BatteryPose.Awake, bool mark = false, double right = 0, double down = 0, double size = 1) =>
        BatterySeat.Of(Wide, Bar, Density, mark, right, down, size, pose)!.Value;

    static uint[] Solid(BatteryPose pose) { var a = BatteryArt.Of(pose); var px = new uint[a.Width * a.Count * a.Height]; Array.Fill(px, 0xFFFFFFFF); return px; }

    /// <summary>The app's own pictures. Null where only the engine is there.</summary>
    internal static Bitmap32? Row(BatteryRow row)
    {
        if (Cat3dTests.Folder is null) return null;
        var file = Path.Combine(Cat3dTests.Folder, "..", "..", "..", "cat-pet", "android", "Resources", "drawable-nodpi", $"battery_{row.ToString().ToLowerInvariant()}.png");
        return File.Exists(file) ? PngReader.Decode(File.ReadAllBytes(file)) : null;
    }

    static IEqualityComparer<(double, double)> Near(double by) => EqualityComparer<(double, double)>.Create((a, b) => Math.Abs(a.Item1 - b.Item1) <= by && Math.Abs(a.Item2 - b.Item2) <= by, _ => 0);

    [Fact]
    public void The_hole_lies_where_the_sign_of_the_phone_is()
    {
        foreach (var pose in Poses)
        {
            var plain = Seat(pose);
            Assert.Equal((971.0, 1034.0), (plain.SignX, plain.SignX + plain.SignWidth), Near(1));
            Assert.Equal((39.0, 76.0), (plain.SignY, plain.SignY + plain.SignHeight), Near(.5));
            // With a bolt or a leaf it grows to the left.
            var mark = Seat(pose, mark: true);
            Assert.Equal((955.0, 1034.0), (mark.SignX, mark.SignX + mark.SignWidth), Near(1.5));
            // The sitting cat goes along with its left end, the others with its middle.
            double by = BatteryArt.Of(pose).AtX == 0 ? 15.75 : 7.875;
            Assert.Equal((plain.Left - by, plain.Top), (mark.Left, mark.Top), Near(.01));
            // The bars of the signal, 13 pixels before the sign, are not covered.
            Assert.True(plain.SignX - plain.X <= 13.5, $"{pose}: {plain}");
        }
    }

    [Fact]
    public void It_never_leaves_the_status_bar_unless_it_hangs()
    {
        foreach (var (wide, bar, density) in new[] { (Wide, Bar, Density), (1080, 63, 2.625), (720, 48, 2.0), (1440, 145, 3.5), (1080, 131, 2.625), (360, 24, 1.0) })
            foreach (bool mark in new[] { false, true })
                for (double right = -BatterySeat.MostSide - 20; right <= BatterySeat.MostSide + 20; right += 10)
                    for (double down = -BatterySeat.MostUp - 4; down <= BatterySeat.MostUp + 4; down += 4)
                        foreach (double size in new[] { .1, .7, 1, 1.2, 9 })
                            foreach (var pose in Poses)
                            {
                                var s = BatterySeat.Of(wide, bar, density, mark, right, down, size, pose)!.Value;
                                Assert.True(s.X >= 0 && s.Y >= 0 && s.X + s.Width <= wide, $"{pose}, {wide} x {bar} at {density}: {s}");
                                if (pose != BatteryPose.Hanging) Assert.True(s.Y + s.Height <= bar, $"{pose}, {wide} x {bar} at {density}: {s}");
                                else Assert.True(s.Y + s.Height <= bar + 50 * density, $"{wide} x {bar} at {density}: {s}");
                            }
    }

    [Fact]
    public void Nothing_of_the_cat_shines_through_the_sign()
    {
        foreach (var pose in Poses)
            foreach (bool mark in new[] { false, true })
                foreach (double right in new[] { -30.0, -3, 0, 2 })
                    foreach (double down in new[] { -6.0, 0, 5 })
                        foreach (double size in new[] { .7, 1, 1.2 })
                        {
                            var s = Seat(pose, mark, right, down, size);
                            var px = s.Picture(Solid(pose), 0);
                            Assert.Equal(s.Width * s.Height, px.Length);
                            double r = s.SignHeight / 2;
                            int seen = 0;
                            for (int y = 0; y < s.Height; y++)
                                for (int x = 0; x < s.Width; x++)
                                {
                                    double cx = s.X + x + .5, cy = s.Y + y + .5, dx = cx - Math.Clamp(cx, s.SignX + r, s.SignX + s.SignWidth - r), dy = cy - s.SignY - r;
                                    if (dx * dx + dy * dy < r * r) Assert.Equal(0u, px[y * s.Width + x]);
                                    else if (px[y * s.Width + x] >> 24 > 200) seen++;
                                }
                            Assert.True(seen > 600, $"{s}: {seen}");
                        }
    }

    [Fact]
    public void The_pictures_of_the_app_are_as_the_engine_has_them()
    {
        foreach (var pose in Poses)
        {
            var a = BatteryArt.Of(pose);
            if (Row(a.Row) is not { } row) return;
            Assert.Equal((a.Width * a.Count, a.Height), (row.Width, row.Height));
            for (int i = 0; i < a.Count; i++)
            {
                // Every one has a cat in it, and none is cut off.
                int cat = 0;
                for (int y = 0; y < a.Height; y++)
                    for (int x = 0; x < a.Width; x++)
                    {
                        uint c = row.Pixels[y * row.Width + i * a.Width + x];
                        if (c >> 24 > 128) cat++;
                        if (x == 0 || y == 0 || x == a.Width - 1 || y == a.Height - 1) Assert.True(c == 0, $"{a.Row} {i} at {x}, {y}");
                    }
                Assert.True(cat > a.Width * a.Height / 4, $"{a.Row} {i}: {cat}");
            }
        }
    }

    [Fact]
    public void Its_face_looks_out_over_the_sign()
    {
        foreach (var pose in Poses)
            foreach (bool mark in new[] { false, true })
            {
                var a = BatteryArt.Of(pose);
                if (Row(a.Row) is not { } row) return;
                var s = Seat(pose, mark);
                for (int i = 0; i < a.Count; i++)
                {
                    var cat = s.Picture(row.Pixels, i);
                    int Full(double y0, double y1) => Enumerable.Range(0, cat.Length).Count(n => cat[n] >> 24 > 200 && s.Y + n / s.Width >= y0 && s.Y + n / s.Width < y1);
                    int over = Full(0, s.SignY), under = Full(s.SignY + s.SignHeight, 999), below = Full(Bar, 999);
                    string what = $"{pose} {i}, mark {mark}: {over} over the sign, {under} under it, {below} below the bar";
                    switch (pose)
                    {
                        case BatteryPose.Hanging: Assert.True(over == 0 && under > 2500 && below > 1500, what); break;
                        // On the sign, and nothing under it.
                        case BatteryPose.Asleep: Assert.True(over > 1000 && under == 0, what); break;
                        case BatteryPose.Kneading: Assert.True(over > 1300 && under == 0, what); break;
                        // Head over the sign, paws and tail under it.
                        default: Assert.True(over > 800 && under > 200 && below == 0, what); break;
                    }
                    // Premultiplied: no colour is brighter than its cover.
                    Assert.All(cat, c => Assert.True((c >> 16 & 255) <= c >> 24 && (c >> 8 & 255) <= c >> 24 && (c & 255) <= c >> 24));
                }
            }
    }

    [Fact]
    public void It_lets_itself_down_from_behind_the_sign()
    {
        foreach (bool mark in new[] { false, true })
            foreach (double size in new[] { .7, 1, 1.2 })
            {
                var s = Seat(BatteryPose.Hanging, mark, size: size);
                var row = Row(BatteryRow.Hanging)?.Pixels ?? Solid(BatteryPose.Hanging);
                double under = s.SignY + s.SignHeight, last = 0;
                for (double lowered = 0; lowered < 1.05; lowered += .05)
                {
                    var px = s.Picture(row, 0, lowered);
                    int lowest = Array.FindLastIndex(px, c => c >> 24 > 128), highest = Array.FindIndex(px, c => c >> 24 > 128);
                    if (lowered == 0) { Assert.True(lowest < 0); continue; }
                    // It comes out further and further, and only the paws ever reach up beside the sign.
                    double end = lowest < 0 ? under : s.Y + lowest / s.Width;
                    Assert.True(end >= last && end < s.Y + s.Height - 1, $"{lowered}: {end} after {last}");
                    last = end;
                    if (lowered < .69 && highest >= 0) Assert.True(s.Y + highest / s.Width >= under - 1, $"{lowered}: {highest / s.Width}");
                }
                Assert.InRange((last - under) / Density / size, 30, 38);
            }
    }

    [Fact]
    public void The_sliders_move_the_cat_and_the_hole_together()
    {
        foreach (var pose in Poses)
        {
            var a = Seat(pose);
            var b = Seat(pose, right: -10, down: 2);
            Assert.Equal((a.SignX - 26.25, a.SignY + 5.25), (b.SignX, b.SignY), Near(.01));
            Assert.Equal((a.Left - 26.25, a.Top + 5.25), (b.Left, b.Top), Near(1));
            var big = Seat(pose, size: 1.1);
            Assert.Equal((a.SignX, a.SignY, a.SignWidth, a.SignHeight), (big.SignX, big.SignY, big.SignWidth, big.SignHeight));
            Assert.Equal(1.1, big.Scale / a.Scale, 6);
            Assert.Equal(.7, Seat(pose, size: .7).Scale / a.Scale, 6);
        }
    }

    [Fact]
    public void No_room_no_cat()
    {
        foreach (var pose in Poses)
        {
            Assert.Null(BatterySeat.Of(Wide, 0, Density, false, 0, 0, 1, pose));
            Assert.Null(BatterySeat.Of(0, Bar, Density, false, 0, 0, 1, pose));
            Assert.Null(BatterySeat.Of(Wide, Bar, 0, false, 0, 0, 1, pose));
        }
        Assert.Throws<ArgumentException>(() => Seat().Picture(new uint[100], 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Seat().Picture(Solid(BatteryPose.Awake), 15));
    }
}
