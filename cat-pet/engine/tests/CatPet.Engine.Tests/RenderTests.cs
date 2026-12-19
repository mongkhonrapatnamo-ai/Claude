using CatPet.Engine;

namespace CatPet.Engine.Tests;

public class RenderTests
{
    public static TheoryData<string, string> PoseCases()
    {
        var d = new TheoryData<string, string>();
        foreach (var style in CatProfile.Styles)
            foreach (var pose in PoseNames) d.Add(style, pose);
        return d;
    }

    static readonly string[] PoseNames =
        ["stand", "walk", "run", "sit", "loaf", "sleep", "groom", "stretchFront", "stretchBack", "knead", "crouch", "airUp", "airDown", "dangle", "eat", "bat", "sitUp"];

    static Pose Make(string name, Dims D) => name switch
    {
        "stand" => Poses.Stand(D, 0),
        "walk" => Poses.Walk(D, .3),
        "run" => Poses.Run(D, .3),
        "sit" => Poses.Sit(D, 0),
        "loaf" => Poses.Loaf(D, 0, br: .02),
        "sleep" => Poses.Loaf(D, 0, sleep: true),
        "groom" => Poses.Groom(D, .2, 1),
        "stretchFront" => Poses.Stretch(D, 0, .3),
        "stretchBack" => Poses.Stretch(D, 0, .7),
        "knead" => Poses.Knead(D, .4),
        "crouch" => Poses.Crouch(D, .1, true),
        "airUp" => Poses.Air(D, 0, 1),
        "airDown" => Poses.Air(D, 0, -1),
        "dangle" => Poses.Dangle(D, .5),
        "eat" => Poses.Eat(D, .1),
        "bat" => Poses.Bat(D, 0, .15),
        "sitUp" => Poses.SitUp(D, 0),
        _ => throw new ArgumentException(name),
    };

    [Theory]
    [MemberData(nameof(PoseCases))]
    public void Every_pose_draws_inside_the_buffer(string style, string pose)
    {
        foreach (var hat in CatProfile.Hats)
        {
            var p = new CatProfile { Style = style, Hat = hat, Size = 1.6, Chub = 1, Leg = 1, Tail = 1, Ear = 1, Scarf = hat == "bow" };
            var D = Dims.Of(p);
            var ras = new Raster(p.IsAnime ? 4 : 1);
            Renderer.Draw(ras, p, D, new Palette(p), Make(pose, D));
            Assert.False(ras.Empty);
            // Nothing should be clipped by the buffer edge (leave a 1-pixel margin for the outline).
            Assert.True(ras.X0 > 0 && ras.Y0 > 0 && ras.X1 < ras.W - 1 && ras.Y1 < ras.H - 1,
                $"{style}/{pose}/{hat} touches the edge: {ras.X0},{ras.Y0}-{ras.X1},{ras.Y1} of {ras.W}x{ras.H}");
            int opaque = ras.Px.Count(c => c >> 24 == 255);
            Assert.True(opaque > 150 * ras.M * ras.M, $"{style}/{pose} drew only {opaque} pixels");
        }
    }

    [Fact]
    public void Frame_size_is_fixed_and_box_follows_facing()
    {
        var world = new CatWorld(1);
        var cat = world.AddCat(new CatProfile(), x: 500);
        var a = cat.Render();
        int w = a.Width, h = a.Height;
        var boxRight = a.Box;
        cat.Facing = -1;
        var b = cat.Render();
        Assert.Equal(w, b.Width);
        Assert.Equal(h, b.Height);
        // Mirrored: the box flips around the cat's x.
        Assert.Equal(500 - (boxRight.X1 - 500), b.Box.X0, 6);
        Assert.Equal(boxRight.Y1, b.Box.Y1, 6);
        Assert.True(b.Box.Y1 <= cat.Y + 1e-6 + 3 * 2, "paws should be at the ground line");
    }

    [Theory]
    [InlineData("pixel", 1.0)]
    [InlineData("pixel", 1.5)]
    [InlineData("anime", 1.0)]
    [InlineData("anime", 1.25)]
    public void Device_scale_scales_the_frame(string style, double ds)
    {
        var world = new CatWorld(1);
        var cat = world.AddCat(new CatProfile { Style = style }, x: 400);
        var f1 = cat.Render(1);
        int w1 = f1.Width;
        var f = cat.Render(ds);
        // Pixel art keeps whole device pixels per art pixel, so its size may round by up to half an art pixel.
        double slack = style == "pixel" ? w1 / 3.0 * .5 + 1 : 8;
        Assert.InRange(f.Width, w1 * ds - slack, w1 * ds + slack);
        Assert.Equal(f.Width * f.Height, f.Pixels.Length);
        Assert.Contains(f.Pixels, c => c >> 24 == 255);
        var (x0, y0, x1, y1) = f.Content;
        Assert.True(x0 <= x1 && y0 <= y1);
        // The frame is placed so that the world point (X, Y) is at its centre-bottom area.
        Assert.InRange(cat.X * ds - f.DeviceLeft, f.Width / 2.0 - 1, f.Width / 2.0 + 1);
    }

    [Fact]
    public void Pixel_style_uses_whole_pixel_blocks()
    {
        var world = new CatWorld(1);
        var cat = world.AddCat(new CatProfile { Style = "pixel", Size = 1 }, x: 400);
        var f = cat.Render(1);
        // k = 3: every 3×3 block is a single colour.
        for (int y = 0; y + 2 < f.Height; y += 3)
            for (int x = 0; x + 2 < f.Width; x += 3)
            {
                uint c = f.Pixels[y * f.Width + x];
                Assert.Equal(c, f.Pixels[(y + 2) * f.Width + x + 2]);
            }
    }

    [Fact]
    public void Sprites_are_not_empty()
    {
        var w = new CatWorld(3);
        w.ToggleYarn();
        foreach (var s in new[] { Sprites.Bowl(1), Sprites.Bowl(0), Sprites.Yarn(w.Yarn!), Sprites.LaserDot(1.5) })
        {
            Assert.Equal(s.Width * s.Height, s.Pixels.Length);
            Assert.Contains(s.Pixels, c => c >> 24 > 128);
        }
        foreach (var kind in Enum.GetValues<ParticleKind>())
        {
            var q = new Particle { Kind = kind, MaxLife = 1, Size = 1 };
            var s = Sprites.Particle(q);
            Assert.Contains(s.Pixels, c => c >> 24 > 100);
        }
    }

    [Fact]
    public void Particles_can_be_drawn_into_their_cats_frame()
    {
        var w = new CatWorld(4);
        var c = w.AddCat(new CatProfile(), x: 600);
        w.Force(c, CatState.Sleep);
        c.Render();
        for (int i = 0; i < 600 && w.Particles.Count == 0; i++) w.Step(1 / 60.0);
        var z = Assert.Single(w.Particles);
        Assert.Same(c, z.Owner);
        var f = c.Render();
        int before = f.Pixels.Count(p => p >> 24 > 0);
        Assert.True(f.Draw(Sprites.Particle(z), z.X, z.Y));
        Assert.True(f.Pixels.Count(p => p >> 24 > 0) > before);
        Assert.False(f.Draw(Sprites.LaserDot(), z.X + 5000, z.Y));
    }

    [Fact]
    public void Png_and_wav_are_well_formed()
    {
        var png = Png.Encode(new uint[] { 0xFF102030, 0x80402010, 0, 0xFFFFFFFF }, 2, 2);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png[..8]);
        var meow = SoundSynth.Meow();
        Assert.Equal("RIFF"u8.ToArray(), meow[..4]);
        Assert.Equal(44 + (int)(SoundSynth.SampleRate * .6) * 2, meow.Length);
        Assert.Contains(meow.Skip(44), b => b != 0);
        var purr = SoundSynth.PurrLoop();
        Assert.Equal(44 + SoundSynth.SampleRate * 2 * 2, purr.Length);
        // Loud enough to hear but not clipping.
        var samples = Enumerable.Range(0, (purr.Length - 44) / 2).Select(i => Math.Abs((int)BitConverter.ToInt16(purr, 44 + i * 2))).ToArray();
        Assert.InRange(samples.Max(), 1500, 32767);
    }
}
