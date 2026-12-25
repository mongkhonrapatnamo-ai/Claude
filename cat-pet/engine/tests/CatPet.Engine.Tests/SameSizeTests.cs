using CatPet.Engine;
using Xunit;

namespace CatPet.Engine.Tests;

/// <summary>Cats of all models as big as each other (<see cref="CatWorld.SameSize"/>), and their portraits (<see cref="CatPortrait"/>).</summary>
public class SameSizeTests
{
    /// <summary>The packs that the phone app comes with.</summary>
    static List<ModelPack> Real()
    {
        if (Cat3dTests.Folder is null) return [];
        var dir = Path.Combine(Cat3dTests.Folder, "..", "3d", "with-climbing");
        return Directory.Exists(dir) ? [.. Directory.GetFiles(dir, "*.auracat").Order().Select(f => ModelPack.LoadZip(f))] : [];
    }

    static (CatWorld W, Cat C) Phone(ModelPack p, double grid = 2.625, double size = .8, bool same = true, int seed = 5)
    {
        var w = new CatWorld(seed, () => new DateTime(2026, 12, 24, 12, 0, 0)) { KeepInView = true, FollowCursor = false, SameSize = same, DeviceGrid = grid, Scale = size };
        w.Models.Add(p);
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 411, 891), new RectD(0, 0, 411, 843))]);
        var c = w.AddCat(new CatProfile { Model = p.Id, Curious = 1 }, 200);
        w.Place(c, 200, null, CatState.Sit);
        c.Needs.Energy = 95;
        return (w, c);
    }

    static double Stands(Cat c) => c.Model!.Tall.Stand * c.RenderK;

    [Theory]
    [InlineData(2)]
    [InlineData(2.625)]
    [InlineData(3)]
    [InlineData(3.5)]
    public void All_the_cats_of_the_phone_are_as_big_as_the_old_pixel_cat(double grid)
    {
        var packs = Real();
        if (packs.Count == 0) return;
        double old = Stands(Phone(packs.First(p => p.Id == "moji-ai"), grid).C);
        Assert.InRange(old, 80 * .9, 80 * 1.1);
        foreach (var p in packs)
        {
            var (_, c) = Phone(p, grid);
            // Pixel art can only be as near as half a pixel of the screen for each of its own; it goes by the old cat as it is drawn.
            double near = .5 / grid * p.Tall.Stand + .01;
            if (p.Smooth) Assert.Equal(80, Stands(c), 6);
            else Assert.InRange(Stands(c), old - near, old + near);
            Assert.InRange(Stands(c) / old, .88, 1.12);
            Assert.InRange(p.Tall.Climb * c.ClimbK, 75 - (p.Smooth ? 0 : near), 92 + .5 / grid * p.Tall.Climb + .01);
            Assert.InRange(p.Tall.Back * c.ClimbBackK, 75 - (p.Smooth ? 0 : near), 98 + .5 / grid * p.Tall.Back + .01);
            if (!p.Smooth) Assert.Equal(Math.Round(c.RenderK * grid), c.RenderK * grid, 9);
        }
    }

    [Fact]
    public void The_old_pixel_cat_keeps_its_size_and_the_computer_keeps_all_of_them()
    {
        foreach (var p in Real())
        {
            var (_, plain) = Phone(p, 1, 1, same: false);
            Assert.Equal(p.PixelSize, plain.RenderK, 9);
            Assert.Equal(3, plain.K, 9);
            Assert.Equal((plain.RenderK, plain.RenderK), (plain.ClimbK, plain.ClimbBackK));
            var (_, c) = Phone(p, 1000);
            Assert.InRange(c.K, 2.99, 3.01);                                      // they all walk as fast as before
            if (p.Id == "moji-ai") Assert.InRange(c.RenderK, 1.95, 2.1);
        }
    }

    [Fact]
    public void The_size_setting_works_for_every_model()
    {
        foreach (var p in Real())
        {
            double last = 0;
            foreach (double size in new[] { .5, .65, .8, .95, 1.1, 1.3, 1.5 })
            {
                double now = Stands(Phone(p, 2.625, size).C);
                Assert.True(p.Smooth ? now > last : now >= last, $"{p.Id} at {size}");
                last = now;
            }
            Assert.InRange(last / Stands(Phone(p, 2.625, .5).C), 2.3, 3.7);
        }
    }

    [Fact]
    public void A_climbing_cat_holds_on_to_the_wall_and_changes_its_size_in_small_steps()
    {
        foreach (var p in Real())
        {
            bool over = false;
            for (int seed = 1; seed <= 8 && !over; seed++)
            {
                var (w, c) = Phone(p, seed: seed);
                w.SetSurfaces([new Surface("shelf", SurfaceKind.Widget, 250, 411, 500)]);
                w.SetWalls([new ClimbWall("side", 250, 500, 843, -1, "shelf")]);
                w.Force(c, CatState.Climb);
                double was = c.RenderK;
                for (int i = 0; i < 3000 && !over; i++)
                {
                    w.Step(1 / 60.0);
                    var f = c.Render(2.625);
                    if (p.Smooth) Assert.InRange(c.DrawnK / was, .85, 1.18);
                    else Assert.InRange(Math.Abs(c.DrawnK - was) * 2.625, 0, 1.001);   // a pixel of the screen at most
                    was = c.DrawnK;
                    if (c.IsOnWall)
                    {
                        var (name, _, _) = w.AnimOf(c);
                        if (name is "climb" or "climbhold")
                        {
                            Assert.Equal(c.ClimbK, c.DrawnK, 9);
                            Assert.Equal(250, c.X + c.Facing * p.Climbs.Wall * c.DrawnK / p.Scale, 3);
                            Assert.InRange(f.Box.X1, 244, 262);                   // its paws are on it, as drawn
                        }
                        if (name == "climbup") Assert.Equal(500, c.Y - p.Climbs.UpLedge * c.DrawnK / p.Scale, 3);
                    }
                    else over = c.PlatformId == "shelf";
                }
            }
            Assert.True(over, $"{p.Id} never got up");
        }
    }

    [Fact]
    public void A_portrait_shows_the_coat_the_user_has_chosen()
    {
        foreach (var p in Real())
        {
            var own = new CatProfile { Model = p.Id, Name = "Cha Yen" };
            p.ApplyOwnColors(own);
            var white = new CatProfile { Model = p.Id, Name = "Semi" };
            CatProfile.Presets.First(q => { var t = new CatProfile(); q.Apply(t); return Rgb.Parse(t.Base) is { R: > 225, G: > 215, B: > 200 }; }).Apply(white);
            var a = CatPortrait.Of(p, own, 200, 168)!;
            var b = CatPortrait.Of(p, white, 200, 168)!;
            Assert.Equal((a.Width, a.Height), (b.Width, b.Height));
            Assert.True(a.Width <= 200 && a.Height <= 168 && (a.Width > 90 || a.Height > 80), $"{a.Width} x {a.Height}");
            var orange = new CatProfile { Model = p.Id, Base = "#e8893a", Second = "#fbe3c3" };
            var o = CatPortrait.Of(p, orange, 200, 168)!;
            Assert.True(Light(b) > Light(o) + 6, $"{p.Id}: {Light(o):0} and {Light(b):0}");
            Assert.NotEqual(a.Pixels, b.Pixels);
            // The name is not in the picture, and clothes are.
            var hat = white.Clone(); hat.Name = "x"; 
            Assert.Equal(b.Pixels, CatPortrait.Of(p, hat, 200, 168)!.Pixels);
            Assert.True(hat.Wear("christmas"));
            Assert.NotEqual(b.Pixels, CatPortrait.Of(p, hat, 200, 168)!.Pixels);
        }

        static double Light(Sprite s)
        {
            var on = s.Pixels.Where(c => c >> 24 > 200).ToList();
            return on.Average(c => ((c >> 16 & 255) + (c >> 8 & 255) + (c & 255)) / 3.0);
        }
    }

    [Fact]
    public void A_cat_in_the_world_takes_a_new_name_and_coat_at_once()
    {
        foreach (var p in Real())
        {
            var (w, c) = Phone(p);
            var look = c.Profile.Clone();
            uint[] Shown() => (uint[])c.Render(2.625).Pixels.Clone();
            var was = Shown();
            double stood = Stands(c);
            look.Name = "เซมิ"; look.Base = "#ffffff"; look.Second = "#dddddd";
            c.Profile = look;
            Assert.Equal("เซมิ", c.Profile.Name);
            Assert.NotEqual(was, Shown());
            Assert.Equal(stood, Stands(c), 9);
        }
    }
}
