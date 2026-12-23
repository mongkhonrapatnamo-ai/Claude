using System.Collections.Concurrent;
using CatPet.Engine;
using Xunit;

namespace CatPet.Engine.Tests;

// One class for each cat, so that they are tested at the same time.
public class BualoySmoothTests() : Cat3dTests("bualoy-smooth");
public class SaimaiSmoothTests() : Cat3dTests("saimai-smooth");
public class KalamaeSmoothTests() : Cat3dTests("kalamae-smooth");
public class Bualoy3dTests() : Cat3dTests("bualoy-3d");

/// <summary>The pixel cat, whose pixels become blocks of whole screen pixels.</summary>
public class PixelPackTests
{
    [Theory]
    [InlineData(1, 1, 2)]
    [InlineData(-1, 1, 2)]
    [InlineData(1, 1.5, 3)]
    [InlineData(-1, 1.25, 3)]
    [InlineData(-1, .5, 1)]
    public void A_pixel_cat_is_made_of_whole_blocks(int face, double ds, int block)
    {
        if (Cat3dTests.Folder is null) return;
        var (_, c) = Cat3dTests.Standing("moji-ai", face);
        var f = c.Render(ds);
        Assert.Equal(96 * block, f.Width);
        var cell = new SpriteSkin(c.Model!, new Palette(c.Profile), c.Profile).Frame(c.Model!.Animations["sit"], 0);
        for (int v = 0; v < f.Height; v++)
            for (int u = 0; u < f.Width; u++)
                if (f.Pixels[v * f.Width + u] != Cat3dTests.Expected(c.Model, cell, f, u, v, face * c.Model.Faces, block)) Assert.Fail($"pixel {u},{v}");
    }
}

/// <summary>The 3D cats: smooth packs with all poses, dressed with rounded hats and a scarf.</summary>
public abstract class Cat3dTests(string name)
{
    static readonly ConcurrentDictionary<string, Lazy<ModelPack>> Loaded = new();
    /// <summary>Null when the engine is copied without the repo (e.g. inside Aura Desk).</summary>
    internal static readonly string? Folder = Find();

    static string? Find()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "design", "cat", "packs", "bualoy-smooth.auracat"))) d = d.Parent;
        return d is null ? null : Path.Combine(d.FullName, "design", "cat", "packs");
    }

    static ModelPack Pack(string name) => Loaded.GetOrAdd(name, n => new(() => ModelPack.LoadZip(Path.Combine(Folder!, n + ".auracat")))).Value;

    internal static CatProfile Own(ModelPack pack, Action<CatProfile>? change = null)
    {
        var p = new CatProfile { Model = pack.Id };
        pack.ApplyOwnColors(p);
        change?.Invoke(p);
        return p;
    }

    internal static SpriteSkin Skin(ModelPack pack, CatProfile p) => new(pack, new Palette(p), p);

    internal static IEnumerable<(SpriteAnimation A, int I)> Frames(ModelPack pack) =>
        pack.Animations.Values.SelectMany(a => Enumerable.Range(0, a.Frames.Count).Select(i => (a, i)));

    static HashSet<uint> Colors(ModelPack pack, string group) => pack.Recolor.Where(kv => ModelPack.Group(kv.Value) == group).Select(kv => kv.Key).ToHashSet();

    [Fact]
    public void Colours_are_counted_as_if_every_pixel_was_read()
    {
        if (Folder is null) return;
        var frames = Pack(name).Animations["walk"].Frames;
        var counted = new Dictionary<uint, long>();
        frames.AddUses(counted);
        var read = new Dictionary<uint, long>();
        foreach (var f in frames) foreach (uint c in f) if (c != 0) read[c] = read.GetValueOrDefault(c) + 1;
        counted.Remove(0);      // the clear rows round the cat are not kept
        Assert.Equal(read.OrderBy(kv => kv.Key), counted.OrderBy(kv => kv.Key));
    }

    /// <summary>What is on the screen at a pixel of the frame, looked up in the pack one pixel at a time.</summary>
    internal static uint Expected(ModelPack pack, uint[] cell, CatFrame f, int u, int v, int face, double s)
    {
        double x = (u + .5 - f.AnchorX) / s * face, y = (v + .5 - f.AnchorY) / s;
        int i = (int)Math.Floor(x) + pack.AnchorX, j = (int)Math.Floor(y) + pack.AnchorY;
        return i < 0 || j < 0 || i >= pack.CellW || j >= pack.CellH ? 0 : cell[j * pack.CellW + i];
    }

    [Theory]
    [InlineData(1, 1.5)]
    [InlineData(-1, 1.5)]
    public void At_its_own_size_a_cat_is_copied_exactly(int face, double ds)
    {
        if (Folder is null) return;
        var (w, c) = Standing(name, face);
        var f = c.Render(ds);       // 2 units a pixel, 3 pixels a cell pixel: at 150% it is drawn 1:1
        var cell = new SpriteSkin(c.Model!, new Palette(c.Profile), c.Profile).Frame(c.Model!.Animations["sit"], 0);
        for (int v = 0; v < f.Height; v++)
            for (int u = 0; u < f.Width; u++)
                if (f.Pixels[v * f.Width + u] != Expected(c.Model, cell, f, u, v, face * c.Model.Faces, 1)) Assert.Fail($"pixel {u},{v}");
    }

    /// <summary>A cat that sits on the first frame of its pose.</summary>
    internal static (CatWorld W, Cat C) Standing(string name, int face)
    {
        var w = new CatWorld(1);
        w.Models.Add(Pack(name));
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, 1032))]);
        var c = w.AddCat(Own(Pack(name)), 600);
        w.Place(c, 600, null, CatState.Sit);
        c.Facing = face;
        return (w, c);
    }

    [Fact]
    public void The_picture_is_made_again_only_when_it_changes()
    {
        if (Folder is null) return;
        var (_, c) = Standing(name, 1);
        var f = c.Render(1);
        int made = f.Version, left = f.DeviceLeft;
        var picture = f.Pixels.ToArray();
        c.X += 25;
        Assert.Equal(left + 25, c.Render(1).DeviceLeft);        // moved: the same picture elsewhere
        Assert.Equal(made, f.Version);
        Assert.Equal(c.X, f.WorldX);
        // Something drawn over it is there once, and gone the next time.
        Assert.True(f.Draw(Sprites.Particle(new Particle { Kind = ParticleKind.Heart, X = c.X, Y = c.Y - 40, MaxLife = 2, Size = 1 }), c.X, c.Y - 40));
        Assert.NotEqual(made, f.Version);
        Assert.NotEqual(picture, f.Pixels);
        c.Render(1);
        Assert.Equal(picture, f.Pixels);
        made = f.Version;
        c.Facing = -1;
        c.Render(1);
        Assert.NotEqual(made, f.Version);
        Assert.NotEqual(picture, f.Pixels);
    }

    [Fact]
    public void A_3D_cat_has_every_pose()
    {
        if (Folder is null) return;
        var p = Pack(name);
        Assert.True(p.Warnings.Count == 0, string.Join(" / ", p.Warnings));
        Assert.Equal(name, p.Id);
        Assert.NotEmpty(p.NameTh);
        Assert.True(p.Smooth);
        Assert.Equal(3, p.Scale);
        Assert.Equal(ModelPack.AnimationNames.Order(), p.Animations.Keys.Order());
        Assert.True(p.Animations["walk"].Frames.Count >= 12 && p.Animations["walk"].Stride > 0 && p.Animations["run"].Stride > 0);
        foreach (var a in p.Animations.Values) Assert.Equal(a.Frames.Count, a.Points?.Length);
        Assert.NotNull(p.EatReach());
        Assert.Equal(new[] { "base", "collar", "earin", "eye", "nose", "second", "white" }.Except(name.StartsWith("kalamae") ? ["white"] : []), p.OwnColors().Keys.Order());
    }

    [Fact]
    public void Every_hat_sits_whole_on_the_head_in_every_frame()
    {
        if (Folder is null) return;
        var pack = Pack(name);
        var eyes = Colors(pack, "eye");
        double k = pack.HatScale;
        Parallel.ForEach(CatProfile.Hats[1..], hat =>
        {
            var skin = Skin(pack, Own(pack, p => { p.Hat = hat; p.Acc = "#3d7bff"; }));
            int w = pack.CellW, h = pack.CellH + skin.Room;
            foreach (var (a, i) in Frames(pack))
            {
                var (before, after) = (a.Frames[i], skin.Frame(a, i));
                var at = $"{name} {hat} {a.Name} {i}";
                Assert.Equal(w * h, after.Length);
                var spot = Outfit.SpotOf(pack, a, i)!.Value;
                int n = 0, onCat = 0, seen = 0, hidden = 0;
                for (int q = 0; q < after.Length; q++)
                {
                    int b = q - skin.Room * w;
                    uint was = b >= 0 ? before[b] : 0;
                    if (was >> 24 != 0 && eyes.Contains(was & 0xFFFFFF)) { if (was == after[q]) seen++; else hidden++; }
                    if (was == after[q]) continue;
                    n++;
                    if (was >> 24 != 0) onCat++;
                    int x = q % w, y = q / w;
                    Assert.True(x > 0 && y > 0 && x < w - 1, $"{at}: cut off at the edge");
                    double dx = (x - spot.X) / k, dy = (y - skin.Room - spot.Y) / k;
                    Assert.True(dx * dx + dy * dy < 15 * 15 && dy < 9, $"{at}: painted {dx:0.0},{dy:0.0} from the head");
                }
                Assert.True(n > 45 * k * k, $"{at}: only {n} pixels");
                Assert.True(onCat > 8 * k * k, $"{at}: floats, {onCat} pixels on the cat");
                Assert.True(hidden <= seen, $"{at}: hides the eyes ({hidden} of {hidden + seen} pixels)");
            }
        });
    }

    [Fact]
    public void The_scarf_goes_round_the_neck_in_every_frame()
    {
        if (Folder is null) return;
        var pack = Pack(name);
        var (collar, eyes) = (Colors(pack, "collar"), Colors(pack, "eye"));
        var blue = Own(pack, p => { p.Scarf = true; p.Acc = "#3d7bff"; });
        var skin = Skin(pack, blue);
        double k = pack.HatScale;
        var (reach, tall) = pack.Build;
        Assert.InRange(reach, 6, 16);
        Assert.InRange(tall, 14, 24);
        Assert.Equal(0, skin.Room);                                                // no hat, no extra rows
        int w = pack.CellW;
        foreach (var (a, i) in Frames(pack))
        {
            var (before, after) = (a.Frames[i], skin.Frame(a, i));
            var at = $"{name} {a.Name} {i}";
            var neck = Outfit.SpotOf(pack, a, i)!.Value.Neck!.Value;
            int scarf = 0, onCat = 0, left = 0, low = 0, was = 0;
            for (int q = 0; q < after.Length; q++)
            {
                if (before[q] >> 24 != 0) was = q / w;
                if (after[q] >> 24 != 0) low = q / w;
                uint c = after[q] & 0xFFFFFF;
                if (after[q] >> 24 != 0 && collar.Contains(c)) left++;
                if (before[q] == after[q]) continue;
                Assert.False(eyes.Contains(before[q] & 0xFFFFFF), $"{at}: a scarf over the face");
                if ((c & 255) < 90 || (c & 255) < (c >> 16 & 255) + 40) continue;  // blue: the scarf, not its shadow
                scarf++;
                if (before[q] >> 24 != 0) onCat++;
                double dx = (q % w - neck.X) / k, dy = (q / w - neck.Y) / k;
                Assert.True(Math.Abs(dx) < reach + 4 && dy > -reach * 1.1 - 4 && dy < 14.5, $"{at}: scarf at {dx:0.0},{dy:0.0} from the neck");
            }
            Assert.True(scarf > 14 * k * k, $"{at}: hardly any scarf ({scarf} pixels)");
            Assert.True(onCat > scarf * .7, $"{at}: the scarf hangs beside the cat ({onCat} of {scarf} pixels on it)");
            Assert.True(left == 0, $"{at}: {left} pixels of the collar show");
            if (a.Name is not ("held" or "jump")) Assert.True(low <= Math.Max(was, pack.AnchorY) + 1, $"{at}: hangs below the floor");
        }
    }

    [Fact]
    public void One_colour_coats_show_no_lines()
    {
        if (Folder is null) return;
        var pack = Pack(name);
        foreach (var (coat, stripe) in new[] { ("#f4f1ea", "#d9d0c2"), ("#8f98a5", "#59606b"), ("#7a4a2a", "#4a2a15"), ("#302b33", "#18151b") })
        {
            var p = Own(pack, q => { q.Base = coat; q.Second = stripe; q.Pattern = "solid"; q.WhiteAmt = 0; });
            var skin = Skin(pack, p);
            var a = pack.Animations["idle"];
            var (own, shown) = (a.Frames[0], skin.Frame(a, 0));
            var (fur, line) = (Colors(pack, "base"), Colors(pack, "second"));
            // Where a stripe meets the coat there is no step in the picture: about the same as inside the coat.
            double edge = 0, inside = 0; int ne = 0, ni = 0;
            for (int q = 0; q + 1 < own.Length; q++)
            {
                uint l = own[q] & 0xFFFFFF, r = own[q + 1] & 0xFFFFFF;
                if (own[q] >> 24 != 255 || own[q + 1] >> 24 != 255) continue;
                double step = Enumerable.Range(0, 3).Max(c => Math.Abs((int)(shown[q] >> 8 * c & 255) - (int)(shown[q + 1] >> 8 * c & 255)));
                if (fur.Contains(l) && line.Contains(r) || line.Contains(l) && fur.Contains(r)) { edge += step; ne++; }
                else if (fur.Contains(l) && fur.Contains(r)) { inside += step; ni++; }
            }
            Assert.True(ne > 30 && ni > 1000, $"{name}: {ne} edges");
            Assert.True(edge / ne < (name == "bualoy-3d" ? 22 : 12), $"{name} {coat}: stripes still show, {edge / ne:0.0} levels at their edges, {inside / ni:0.0} inside the coat");
        }
    }

    [Fact]
    public void A_new_coat_leaves_nothing_of_the_old_one()
    {
        if (Folder is null) return;
        var pack = Pack(name);
        var green = Own(pack, p => { p.Base = "#3fae5a"; p.Second = "#1f6e38"; });
        var skin = Skin(pack, green);
        var coat = Colors(pack, "base").Concat(Colors(pack, "second")).ToHashSet();
        foreach (var (a, i) in Frames(pack).Where((_, q) => q % 3 == 0))
        {
            var (own, shown) = (a.Frames[i], skin.Frame(a, i));
            for (int q = 0; q < own.Length; q++)
            {
                Assert.Equal(own[q] >> 24, shown[q] >> 24);
                if (own[q] >> 24 != 255 || !coat.Contains(own[q] & 0xFFFFFF)) continue;
                uint c = shown[q];
                Assert.True((c >> 8 & 255) >= (c >> 16 & 255) && (c >> 8 & 255) >= (c & 255), $"{name} {a.Name} {i}: #{own[q] & 0xFFFFFF:x6} shows as #{c & 0xFFFFFF:x6} on a green cat");
            }
        }
    }

    [Fact]
    public void It_eats_with_its_mouth_over_the_bowl()
    {
        if (Folder is null) return;
        foreach (int from in new[] { -1, 1 })
        {
            var w = new CatWorld(3);
            w.Models.Add(Pack(name));
            var cat = w.AddCat(Own(Pack(name)), x: 600 + from * 260);
            cat.Needs.Food = 10;
            w.Feed(600);
            for (int i = 0; i < 60 * 20 && !(cat.State == CatState.Eat && cat.Data.At); i++) w.Step(1 / 60.0);
            Assert.True(cat is { State: CatState.Eat, Data.At: true }, "it reached the bowl");
            Assert.Equal(-from, cat.Facing);
            var f = cat.Render(1);
            var (x0, _, x1, y1) = f.Content;
            var low = from > 0 ? x1 : x0;
            for (int y = Math.Max(0, y1 - 30); y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (f.Pixels[y * f.Width + x] >> 24 > 127) low = from > 0 ? Math.Min(low, x) : Math.Max(low, x);
            double chin = f.Left + low;
            Assert.InRange(chin, w.Bowl!.X - 22, w.Bowl.X + 22);
        }
    }

    [Fact]
    public void A_hat_does_not_move_the_cat()
    {
        if (Folder is null) return;
        // The frame gets higher for a tall hat; the paws stay where they were on the screen.
        foreach (double ds in new[] { 1, 1.25, 1.5, 2 })
        {
            int[] Feet(string hat)
            {
                var w = new CatWorld(4);
                w.Models.Add(Pack(name));
                var cat = w.AddCat(Own(Pack(name), p => p.Hat = hat), x: 500);
                var f = cat.Render(ds);
                int y = f.Height - 1, x = 0;
                while (!Enumerable.Range(0, f.Width).Any(q => f.Pixels[y * f.Width + q] >> 24 > 127)) y--;
                while (f.Pixels[y * f.Width + x] >> 24 <= 127) x++;
                return [f.DeviceLeft + x, f.DeviceTop + y];
            }
            var (bare, tall) = (Feet("none"), Feet("party"));
            Assert.True(Math.Abs(bare[0] - tall[0]) <= 1 && Math.Abs(bare[1] - tall[1]) <= 1, $"{ds}: {bare[0]},{bare[1]} became {tall[0]},{tall[1]}");
        }
    }

    [Fact]
    public void Snow_settles_softly_on_its_back()
    {
        if (Folder is null) return;
        var w = new CatWorld(6);
        w.Models.Add(Pack(name));
        var cat = w.AddCat(Own(Pack(name)), x: 500);
        w.SetState(cat, CatState.Loaf);
        foreach (double ds in new[] { 1, 1.5, 2 })
        {
            var bare = (uint[])cat.Render(ds).Pixels.Clone();
            cat.SnowOn = 1;
            var f = cat.Render(ds);
            cat.SnowOn = 0;
            double unit = cat.RenderK * ds;
            int white = 0;
            for (int x = 0; x < f.Width; x++)
            {
                int top = 0;
                while (top < f.Height && bare[top * f.Width + x] >> 24 < 128) top++;
                for (int y = 0; y < f.Height; y++)
                {
                    int q = y * f.Width + x;
                    if (f.Pixels[q] == bare[q]) continue;
                    white++;
                    Assert.True(top < f.Height && y > top - unit * 1.5 - 2 && y < top + unit * 5, $"{ds}: snow at {x},{y}, the cat begins at {top}");
                }
            }
            Assert.True(white > 40 * ds * ds, $"{ds}: only {white} pixels of snow");
        }
    }

}

/// <summary>The frames of a big smooth pack take little memory.</summary>
public class FrameListTests
{
    [Fact]
    public void Frames_are_kept_small_and_come_back_exactly()
    {
        var rng = new Random(5);
        uint[] Make(int colours, int from, int to)
        {
            var px = new uint[96 * 80];
            for (int i = from; i < to; i++) px[i] = 0xFF000000 | (uint)rng.Next(colours) * 7919;
            return px;
        }
        var all = new List<uint[]> { Make(200, 500, 6000), Make(5000, 500, 6000), new uint[96 * 80], Make(3, 0, 96 * 80), Make(256, 40, 7000), Make(1, 7679, 7680) };
        FrameList frames = all;
        Assert.Equal(all.Count, frames.Count);
        for (int i = 0; i < all.Count; i++) Assert.Equal(all[i], frames[i]);
        Assert.Equal(all, frames.ToList());
        // A frame that was read is a copy; setting it changes the list.
        frames[0][1000] = 0xFF123456;
        Assert.Equal(all[0], frames[0]);
        frames[0] = all[1];
        Assert.Equal(all[1], frames[0]);
        FrameList literal = [all[3], all[4]];
        Assert.Equal(all[4], literal[1]);
    }

    [Fact]
    public void Several_3D_cats_take_little_memory()
    {
        if (Cat3dTests.Folder is null) return;
        var pack = ModelPack.LoadZip(Path.Combine(Cat3dTests.Folder, "saimai-smooth.auracat"));
        // A pack took 51 MB, and as much again for every cat with its own colours.
        double loaded = pack.Animations.Values.Sum(a => a.Frames.Bytes) / 1048576.0;
        Assert.InRange(loaded, 1, 9);
        var skins = new[] { "santa", "beanie", "none" }.Select(hat => Cat3dTests.Skin(pack, Cat3dTests.Own(pack, p => { p.Hat = hat; p.Scarf = hat != "none"; p.Base = "#7a4a2a"; }))).ToList();
        var once = new List<int>();
        foreach (var s in skins) foreach (var (a, i) in Cat3dTests.Frames(pack)) once.Add(Hash(s.Frame(a, i)));
        Assert.All(skins, s => Assert.InRange(s.Bytes / 1048576.0, 6, 12));
        // A frame that was dropped comes back the same.
        int n = 0;
        foreach (var s in skins) foreach (var (a, i) in Cat3dTests.Frames(pack)) Assert.Equal(once[n++], Hash(s.Frame(a, i)));
        // A frame that is still shown is not made again.
        var (walk, last) = (pack.Animations["walk"], skins[0]);
        var first = last.Frame(walk, 0);
        for (int i = 1; i < walk.Frames.Count; i++) last.Frame(walk, i);
        Assert.Same(first, last.Frame(walk, 0));
    }

    static int Hash(uint[] px)
    {
        var h = new HashCode();
        h.AddBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(px.AsSpan()));
        return h.ToHashCode();
    }
}
