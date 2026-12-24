using CatPet.Engine;
using Xunit;

namespace CatPet.Engine.Tests;

/// <summary>Cats that climb: up the edge of a screen, straight up onto what is above them, over the edge and down again.</summary>
public class ClimbTests
{
    const uint Fur = 0xFF806040;

    /// <summary>
    /// A cat of plain blocks with all the poses, laid out like the real ones: cells of 288 × 240, the anchor at (144, 186), a wall at
    /// column 186 while it climbs, and an edge at row 144 (from behind: 142) when it pulls itself up.
    /// </summary>
    static ModelPack Blocks(bool climbs = true, int faces = 1)
    {
        var p = ModelPack.CreateSprite("blocks", "Blocks", 3);
        p.AnchorX = 144; p.AnchorY = 186; p.PixelSize = 2; p.Faces = faces;
        uint[] Cell(int x0, int y0, int x1, int y1)
        {
            var px = new uint[p.CellW * p.CellH];
            for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) px[y * p.CellW + (faces > 0 ? x : p.CellW - 1 - x)] = Fur;
            return px;
        }
        double At(double x) => faces > 0 ? x : p.CellW - x;
        p.AnchorX = (int)At(144);
        foreach (var n in ModelPack.AnimationNames)
            p.Animations[n] = new SpriteAnimation { Name = n, Frames = [Cell(90, 110, 200, 186), Cell(92, 110, 198, 186)], Fps = 4 };
        if (!climbs) return p;
        void Pose(string n, int frames, double? wall, double? ledge, params int[] top)
        {
            var list = new FrameList();
            for (int i = 0; i < frames; i++) list.Add(Cell(120, top[Math.Min(i, top.Length - 1)], 180, top[Math.Min(i, top.Length - 1)] + 150));
            p.Animations[n] = new SpriteAnimation { Name = n, Frames = list, Fps = n.EndsWith("up") ? 5 : 10, Loop = !n.EndsWith("up"), Wall = wall is { } w ? At(w) : null, Ledge = ledge, Stride = n is "climb" or "climbback" ? 33 : null };
        }
        Pose("climb", 8, 186, null, 10); Pose("climbhold", 4, 186, null, 10); Pose("climbup", 4, 111, 144, 60, 40, 30, 36);
        Pose("climbback", 8, null, null, 32); Pose("climbbackhold", 4, null, null, 32); Pose("climbbackup", 4, null, 142, 68, 50, 40, 30);
        return p;
    }

    static (CatWorld W, Cat C) Phone(int seed, double x = 200, ModelPack? pack = null)
    {
        var w = new CatWorld(seed) { KeepInView = true, Scale = .8, Climbs = true };
        w.Models.Add(pack ?? Blocks());
        w.SetScreens([new ScreenArea(0, new RectD(0, 0, 411, 891), new RectD(0, 0, 411, 843))]);
        var c = w.AddCat(new CatProfile { Model = "blocks", Curious = 1 }, x);
        w.Place(c, x, null, CatState.Sit);
        c.Needs.Energy = 95;
        return (w, c);
    }

    /// <summary>One pixel of a cell on the screen.</summary>
    static double Unit(Cat c) => c.RenderK / c.Model!.Scale;

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void The_wall_and_the_edge_are_read_from_the_poses(int faces)
    {
        var f = Blocks(faces: faces).Climbs;
        Assert.True(f.Side && f.SideUp && f.Back && f.BackUp);
        Assert.Equal(42, f.Wall, 3); Assert.Equal(-33, f.UpWall, 3); Assert.Equal(42, f.UpLedge, 3); Assert.Equal(44, f.BackLedge, 3);
        Assert.Equal(50, f.UpFrom, 3); Assert.Equal(36, f.BackFrom, 3);
        Assert.Equal(176, f.SideTop, 3); Assert.Equal(154, f.BackTop, 3);
    }

    [Fact]
    public void The_climbing_poses_survive_saving_and_an_unknown_one_is_still_skipped()
    {
        var files = Blocks().ToFiles();
        var p = ModelPack.FromFiles(files);
        Assert.Empty(p.Warnings);
        Assert.Equal(ModelPack.AnimationNames.Length + ModelPack.ClimbNames.Length, p.Animations.Count);
        Assert.Equal(186, p.Animations["climb"].Wall);
        Assert.Equal(144, p.Animations["climbup"].Ledge);
        Assert.False(p.Animations["climbup"].Loop);
        Assert.True(p.Animations["climbback"].Loop);
        Assert.All(ModelPack.ClimbNames, n => Assert.True(ModelPack.EnglishNames.ContainsKey(n) && ModelPack.ThaiNames.ContainsKey(n)));
        files["pack.json"] = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(files["pack.json"]).Replace("\"climbhold\": {", "\"dance\": {"));
        Assert.Single(ModelPack.FromFiles(files).Warnings);
    }

    [Fact]
    public void Without_walls_or_poses_nobody_climbs()
    {
        var (w, c) = Phone(3);
        w.Force(c, CatState.Climb);
        w.Step(.05);
        Assert.NotEqual(CatState.Climb, c.State);
        (w, c) = Phone(3, pack: Blocks(climbs: false));
        w.ClimbsUp = true;
        w.SetWalls([new ClimbWall("edge", 411, 0, 843)]);
        Assert.False(w.CanClimb(c));
        for (int i = 0; i < 4000; i++) { w.Step(.05); Assert.False(c.IsOnWall); }
    }

    [Theory]
    [InlineData(411, 1)]
    [InlineData(0, -1)]
    public void A_cat_climbs_the_edge_of_the_screen_with_its_paws_on_it(double wall, int dir)
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            var (w, c) = Phone(seed);
            w.SetWalls([new ClimbWall("edge", wall, 0, 843, -dir)]);
            w.Force(c, CatState.Climb);
            bool up = false, landed = false;
            double top = 843, y = 843;
            for (int i = 0; i < 6000 && !landed; i++)
            {
                w.Step(1 / 60.0);
                if (!c.IsOnWall) { landed = up && !c.IsAirborne; y = c.Y; continue; }
                Assert.True(Math.Abs(c.Y - y) < 14, $"jumps from {y:0} to {c.Y:0}");
                y = c.Y;
                Assert.Equal(CatState.Climb, c.State);
                var (name, _, _) = w.AnimOf(c);
                Assert.Contains(name, new[] { "jump", "climb", "climbhold" });
                if (name == "jump") continue;
                up = true;
                Assert.Equal(dir, c.Facing);
                Assert.Equal(wall, c.X + dir * 42 * Unit(c), 3);
                top = Math.Min(top, c.Y - 176 * Unit(c));
                Assert.True(top > 0, "its head is above the screen");
            }
            Assert.True(landed, $"seed {seed}: {c.State} at {c.Y:0}");
            Assert.True(top < 790);
        }
    }

    [Fact]
    public void Straight_up_onto_an_icon_the_picture_never_jumps()
    {
        int over = 0;
        for (int seed = 1; seed <= 30; seed++)
        {
            var (w, c) = Phone(seed, 190);
            w.ClimbsUp = true;
            w.SetSurfaces([new Surface("icon", SurfaceKind.Widget, 170, 228, 520)]);
            w.Force(c, CatState.Climb);
            double head = 0; string last = "";
            for (int i = 0; i < 4000; i++)
            {
                w.Step(1 / 60.0);
                if (!c.IsOnWall) { if (last != "") break; continue; }
                var (name, _, phase) = w.AnimOf(c);
                // The highest pixel of the first frames, on the screen.
                double now = c.Y - (name switch { "climbback" or "climbbackhold" => 154, "climbbackup" => phase < .25 ? 118 : phase < .5 ? 136 : phase < .75 ? 146 : 156, _ => 0 }) * Unit(c);
                if (last is "climbback" or "climbbackhold" && name is "climbback" or "climbbackhold" or "climbbackup") Assert.True(Math.Abs(now - head) < 2.5, $"{last} → {name}: {head:0.0} → {now:0.0}");
                if (name == "climbbackup")
                {
                    over++;
                    Assert.Equal(520, c.Y - 44 * Unit(c), 3);
                }
                head = now; last = name;
            }
            if (last == "climbbackup") { Assert.Equal("icon", c.PlatformId); Assert.Equal(520, c.Y); }
        }
        Assert.True(over > 20 * 40, $"{over}");
    }

    [Fact]
    public void Straight_up_it_keeps_to_the_page_in_view()
    {
        int near = 0;
        for (int seed = 1; seed <= 30; seed++)
        {
            var (w, c) = Phone(seed, 400);
            w.ClimbsUp = true;
            w.SetScreens([new ScreenArea(0, new RectD(0, 0, 822, 891), new RectD(0, 0, 822, 843))]);
            w.View = (0, 411);
            w.Place(c, 400, null, CatState.Sit);
            w.Force(c, CatState.Climb);
            for (int i = 0; i < 2400 && c.State == CatState.Climb; i++)
            {
                w.Step(1 / 60.0);
                if (!c.IsOnWall) continue;
                Assert.InRange(c.X, 17, 411 - 17);                 // a cat seen from behind is about 40 wide
                if (c.X > 330) near++;
            }
        }
        Assert.True(near > 200, $"{near}");
    }

    [Fact]
    public void It_pulls_itself_up_onto_the_top_of_a_window()
    {
        var w = new CatWorld(5);
        w.Models.Add(Blocks());
        var c = w.AddCat(new CatProfile { Model = "blocks" }, 500);
        w.Place(c, 500, null, CatState.Sit);
        w.SetSurfaces([new Surface("win", SurfaceKind.Window, 700, 1300, 600)]);
        w.SetWalls([new ClimbWall("win:left", 700, 600, 1032, -1, "win")]);
        w.Force(c, CatState.Climb);
        bool over = false;
        for (int i = 0; i < 3000 && c.PlatformId is null; i++)
        {
            w.Step(1 / 60.0);
            if (!c.IsOnWall || w.AnimOf(c).Name != "climbup") continue;
            over = true;
            Assert.Equal(700, c.X - 33 * Unit(c), 3);
            Assert.Equal(600, c.Y - 42 * Unit(c), 3);
        }
        Assert.True(over);
        Assert.Equal("win", c.PlatformId);
        Assert.InRange(c.X, 706, 740);
    }

    [Fact]
    public void Petting_and_taps_leave_it_on_the_wall_a_call_brings_it_down()
    {
        var (w, c) = Phone(4);
        w.SetWalls([new ClimbWall("edge", 411, 0, 843, -1)]);
        w.Force(c, CatState.Climb);
        for (int i = 0; i < 2000 && !(c.IsOnWall && c.Y < 700); i++) w.Step(1 / 60.0);
        Assert.True(c.IsOnWall);
        c.Render(1);
        var b = c.Box!.Value;
        double x = (b.X0 + b.X1) / 2, y = (b.Y0 + b.Y1) / 2, at = c.Y;
        w.Pointer(PointerAction.Down, x, y, true, w.Time); w.Step(.05); w.Pointer(PointerAction.Up, x, y, true, w.Time);
        Assert.True(c.IsOnWall && c.State == CatState.Climb && c.Bubble is not null);
        w.Pointer(PointerAction.Down, x, y, true, w.Time);
        for (int i = 0; i < 60; i++) w.Step(1 / 60.0);
        Assert.True(c.IsOnWall && c.IsPurring);
        Assert.Contains(w.Particles, p => p.Kind == ParticleKind.Heart);
        w.Pointer(PointerAction.Up, x, y, true, w.Time);
        w.Call();
        Assert.True(!c.IsOnWall && c.IsAirborne);
        for (int i = 0; i < 90 && c.IsAirborne; i++) w.Step(1 / 60.0);
        Assert.Equal(CatState.Come, c.State);
        Assert.Equal(843, c.Y);
    }

    [Fact]
    public void Picked_up_and_let_go_of_at_the_edge_it_holds_on_there()
    {
        var (w, c) = Phone(6);
        w.SetWalls([new ClimbWall("edge", 411, 0, 843, -1)]);
        c.Render(1);
        void Carry(double tx, double ty)
        {
            c.Render(1);
            var b = c.Box!.Value;
            double x = (b.X0 + b.X1) / 2, y = (b.Y0 + b.Y1) / 2;
            w.Pointer(PointerAction.Down, x, y, true, w.Time);
            for (int i = 1; i <= 30; i++) { w.Step(1 / 60.0); w.Pointer(PointerAction.Move, M.Lerp(x, tx, i / 30.0), M.Lerp(y, ty, i / 30.0), true, w.Time); }
            for (int i = 0; i < 12; i++) { w.Step(1 / 60.0); w.Pointer(PointerAction.Move, tx, ty, true, w.Time); }
            Assert.Equal(CatState.Held, c.State);
            w.Pointer(PointerAction.Up, tx, ty, true, w.Time);
        }
        Carry(395, 400);
        Assert.True(c.IsOnWall && c.State == CatState.Climb);
        Assert.Equal(411, c.X + 42 * Unit(c), 3);
        w.Step(.5);
        Assert.True(c.IsOnWall);
        Carry(200, 400);                       // and off again, dropped in the middle
        Assert.True(!c.IsOnWall && c.State == CatState.Fall && c.IsAirborne);
        for (int i = 0; i < 300 && c.IsAirborne; i++) w.Step(1 / 60.0);
        Assert.Equal(843, c.Y);
    }

    [Fact]
    public void When_the_wall_or_the_icon_goes_it_lets_go()
    {
        var (w, c) = Phone(7);
        w.SetWalls([new ClimbWall("edge", 411, 0, 843, -1)]);
        w.Force(c, CatState.Climb);
        for (int i = 0; i < 2000 && !(c.IsOnWall && c.Y < 760); i++) w.Step(1 / 60.0);
        Assert.True(c.IsOnWall);
        w.SetWalls([]);
        w.Step(.02);
        Assert.True(!c.IsOnWall && c.State == CatState.Fall);

        (w, c) = Phone(8, 190);
        w.ClimbsUp = true;
        w.SetSurfaces([new Surface("icon", SurfaceKind.Widget, 170, 228, 420)]);
        for (int k = 0; k < 40 && !(c.IsOnWall && c.Wall!.Ledge is not null); k++) { w.Place(c, 190); w.Force(c, CatState.Climb); for (int i = 0; i < 200 && !c.IsOnWall; i++) w.Step(1 / 60.0); }
        Assert.Equal("icon", c.Wall!.Ledge);
        w.SetSurfaces([]);
        for (int i = 0; i < 6000 && (c.IsOnWall || c.IsAirborne); i++) w.Step(1 / 60.0);
        Assert.Equal(843, c.Y);
    }

    [Fact]
    public void On_a_screen_full_of_icons_cats_climb_now_and_then_by_themselves()
    {
        int climbs = 0, ledges = 0;
        double onWall = 0, total = 0;
        for (int seed = 1; seed <= 6; seed++)
        {
            var (w, c) = Phone(seed);
            w.ClimbsUp = true;
            w.SetWalls([new ClimbWall("l", 0, 0, 843, 1), new ClimbWall("r", 411, 0, 843, -1)]);
            w.SetSurfaces(Enumerable.Range(0, 20).Select(i => new Surface("icon" + i, SurfaceKind.Widget, 34 + i % 4 * 95, 92 + i % 4 * 95, 270 + i / 4 * 104)));
            bool was = false;
            for (int i = 0; i < 20 * 600; i++)
            {
                w.Step(.05);
                c.Needs.Energy = 80;
                Assert.InRange(c.X, 0, 411);
                Assert.InRange(c.Y, -100, 843);
                if (c.IsOnWall && !was) climbs++;
                if (was && !c.IsOnWall && c.PlatformId is not null) ledges++;
                was = c.IsOnWall;
                total += .05; if (was) onWall += .05;
            }
        }
        Assert.True(climbs > 40 && ledges > 10, $"{climbs} climbs, {ledges} onto something");
        Assert.InRange(onWall / total, .04, .5);
    }

    [Fact]
    public void The_real_cats_fit_together_too()
    {
        if (Cat3dTests.Folder is null) return;
        var dir = Path.Combine(Cat3dTests.Folder, "..", "3d", "with-climbing");
        if (!Directory.Exists(dir)) return;
        foreach (var file in Directory.GetFiles(dir, "*.auracat"))
        {
            var p = ModelPack.LoadZip(file);
            Assert.Empty(p.Warnings);
            var f = p.Climbs;
            Assert.True(f.Side && f.SideUp && f.Back && f.BackUp, file);
            // The pixel cat is drawn at a third of the size of the others.
            double k = p.Scale / 3.0;
            Assert.InRange(f.Wall / k, 38, 46); Assert.InRange(f.UpWall / k, -38, -28); Assert.InRange(f.UpLedge / k, 38, 46); Assert.InRange(f.BackLedge / k, 40, 48);
            Assert.InRange(f.UpFrom / k, 32, 62); Assert.InRange(f.BackFrom / k, 28, 44);
        }
    }

    [Fact]
    public void A_hat_leaves_the_face_of_a_climbing_cat_free()
    {
        // The head looks up at the wall: a hat straight on top of it would hang over the eyes.
        if (Cat3dTests.Folder is null) return;
        var dir = Path.Combine(Cat3dTests.Folder, "..", "3d", "with-climbing");
        if (!Directory.Exists(dir)) return;
        foreach (var file in Directory.GetFiles(dir, "*.auracat"))
        {
            var pack = ModelPack.LoadZip(file);
            var eyes = pack.Recolor.Where(kv => ModelPack.Group(kv.Value) == "eye").Select(kv => kv.Key).ToHashSet();
            foreach (string hat in CatProfile.Hats[1..])
            {
                var bare = new CatProfile { Model = pack.Id };
                pack.ApplyOwnColors(bare);
                var worn = new CatProfile { Model = pack.Id };
                pack.ApplyOwnColors(worn);
                (worn.Hat, worn.Scarf, worn.Acc) = (hat, true, "#3d7bff");
                SpriteSkin without = new(pack, new Palette(bare), bare), with = new(pack, new Palette(worn), worn);
                foreach (string name in new[] { "climb", "climbhold", "climbup" })
                    for (int i = 0; i < pack.Animations[name].Frames.Count; i++)
                    {
                        var a = pack.Animations[name];
                        uint[] own = a.Frames[i], f0 = without.Frame(a, i), f1 = with.Frame(a, i);
                        int w = pack.CellW, seen = 0, all = 0;
                        for (int q = 0; q < own.Length; q++)
                        {
                            if (own[q] >> 24 < 128 || !eyes.Contains(own[q] & 0xFFFFFF)) continue;
                            // The eye itself and the forehead right over it.
                            for (int k = 0; k <= 3; k++)
                            {
                                int p = q - k * pack.Scale * w;
                                all++;
                                if (f1[p + with.Room * w] == f0[p + without.Room * w]) seen++;
                            }
                        }
                        // None while it blinks.
                        Assert.True(seen >= all * .7, $"{pack.Id} {name} {i} {hat}: {seen} of {all} to be seen");
                    }
            }
        }
    }
}
