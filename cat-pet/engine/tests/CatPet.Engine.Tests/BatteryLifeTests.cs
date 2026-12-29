using CatPet.Engine;

namespace CatPet.Engine.Tests;

/// <summary>What the cat at the phone's battery sign does over time.</summary>
public class BatteryLifeTests
{
    static readonly BatteryPose[] Moods = [BatteryPose.Happy, BatteryPose.Awake, BatteryPose.Drowsy, BatteryPose.Yawning, BatteryPose.Asleep, BatteryPose.Kneading];

    /// <summary>Everything that was drawn, as the phone draws it: twelve times a second, or as fast as it can while the cat slides.</summary>
    static List<(double At, BatteryPose Pose, int Picture, double Lowered)> Watch(BatteryLife life, double from, double to, BatteryPose mood, bool home)
    {
        var seen = new List<(double, BatteryPose, int, double)>();
        for (double t = from; t < to; t += life.Slides ? 1 / 60.0 : 1 / 12.0)
            if (life.Step(t, mood, home)) seen.Add((t, life.Pose, life.Picture, life.Lowered));
        return seen;
    }

    [Theory]
    [InlineData(100, BatteryPose.Happy)]
    [InlineData(80, BatteryPose.Happy)]
    [InlineData(79, BatteryPose.Awake)]
    [InlineData(50, BatteryPose.Awake)]
    [InlineData(49, BatteryPose.Drowsy)]
    [InlineData(20, BatteryPose.Drowsy)]
    [InlineData(19, BatteryPose.Yawning)]
    [InlineData(11, BatteryPose.Yawning)]
    [InlineData(10, BatteryPose.Asleep)]
    [InlineData(0, BatteryPose.Asleep)]
    public void Its_face_goes_with_the_battery(int percent, BatteryPose pose)
    {
        Assert.Equal(pose, BatteryLife.Mood(percent, charging: false));
        Assert.Equal(BatteryPose.Kneading, BatteryLife.Mood(percent, charging: true));
    }

    [Fact]
    public void In_an_app_it_only_ever_shows_that_face()
    {
        foreach (var mood in Moods)
        {
            var life = new BatteryLife(3);
            foreach (var s in Watch(life, 100, 700, mood, home: false))
            {
                Assert.Equal((mood, 1.0), (s.Pose, s.Lowered));
                Assert.InRange(s.Picture, 0, BatteryArt.Of(mood).Count - 1);
            }
            Assert.Equal(mood, life.Pose);
        }
    }

    [Fact]
    public void It_keeps_still_for_the_most_part()
    {
        // In ten minutes; the plan allows two percent of the battery in a day. Nothing at all is drawn when the battery is nearly empty.
        foreach (var (mood, most) in new[] { (BatteryPose.Happy, 700), (BatteryPose.Awake, 700), (BatteryPose.Drowsy, 300), (BatteryPose.Yawning, 700), (BatteryPose.Asleep, 1), (BatteryPose.Kneading, 3600) })
            foreach (int seed in new[] { 1, 2, 3 })
            {
                int n = Watch(new BatteryLife(seed), 0, 600, mood, home: false).Count;
                Assert.True(n <= most && (mood == BatteryPose.Asleep || n > 100), $"{mood}: {n}");
            }
        // On the home screen, with its climbing up and down.
        int home = Watch(new BatteryLife(4), 0, 600, BatteryPose.Awake, home: true).Count(s => s.Lowered == 1);
        Assert.InRange(home, 100, 900);
    }

    [Fact]
    public void It_blinks_quickly_and_now_and_then()
    {
        var blinks = new List<double>();
        double shut = -1;
        foreach (var s in Watch(new BatteryLife(5), 0, 300, BatteryPose.Awake, home: false))
            // On its own, and in the middle of looking about.
            if (s.Picture is 14 or 9) shut = s.At;
            else if (shut >= 0) { Assert.InRange(s.At - shut, .05, .25); blinks.Add(shut); shut = -1; }
        Assert.InRange(blinks.Count, 40, 100);
        Assert.InRange(blinks.Zip(blinks.Skip(1), (a, b) => b - a).Max(), 5, 10);
    }

    [Fact]
    public void A_tired_cat_yawns_for_about_half_of_the_time()
    {
        double wide = 0, t0 = 0; int was = 0;
        foreach (var s in Watch(new BatteryLife(6), 0, 600, BatteryPose.Yawning, home: true)) { if (was is >= 2 and <= 6) wide += s.At - t0; (was, t0) = (s.Picture, s.At); }
        Assert.InRange(wide / 600, .45, .65);
    }

    [Fact]
    public void On_the_home_screen_it_lets_itself_down_and_climbs_up_for_a_look()
    {
        foreach (var mood in new[] { BatteryPose.Happy, BatteryPose.Awake, BatteryPose.Drowsy })
        {
            var life = new BatteryLife(7);
            Watch(life, 0, 5, mood, home: false);
            var seen = Watch(life, 5, 305, mood, home: true);
            // At once, and smoothly: it is down within a second.
            Assert.Equal(BatteryPose.Hanging, seen[0].Pose);
            Assert.True(seen[0].Lowered == 0 && seen.First(s => s.Lowered == 1).At < 5.8);
            Assert.True(seen.Zip(seen.Skip(1), (a, b) => a.Pose == b.Pose ? Math.Abs(a.Lowered - b.Lowered) : 0).Max() < .13);
            Assert.All(seen, s => Assert.InRange(s.Lowered, 0, 1.05));
            // Its face is up at the sign for a while and then it hangs again.
            var turns = seen.Zip(seen.Skip(1)).Where(p => p.First.Pose != p.Second.Pose).Select(p => (p.Second.At, p.Second.Pose)).ToList();
            Assert.InRange(turns.Count(t => t.Pose == mood), 4, 9);
            for (int i = 1; i < turns.Count; i++)
                if (turns[i].Pose == BatteryPose.Hanging) Assert.InRange(turns[i].At - turns[i - 1].At, 6.5, 11.5);
                else Assert.InRange(turns[i].At - turns[i - 1].At, 28, 52);
        }
    }

    [Fact]
    public void It_does_not_hang_when_it_warns_sleeps_or_kneads()
    {
        foreach (var mood in new[] { BatteryPose.Yawning, BatteryPose.Asleep, BatteryPose.Kneading })
            Assert.All(Watch(new BatteryLife(8), 0, 200, mood, home: true), s => Assert.Equal((mood, 1.0), (s.Pose, s.Lowered)));
        // Plugged in while it hangs: up at once.
        var life = new BatteryLife(8);
        Watch(life, 0, 10, BatteryPose.Drowsy, home: true);
        Assert.Equal(BatteryPose.Hanging, life.Pose);
        Assert.True(life.Step(10.1, BatteryPose.Kneading, home: true) && life is { Pose: BatteryPose.Kneading, Lowered: 1, Slides: false });
    }

    [Fact]
    public void It_is_out_of_the_way_as_soon_as_an_app_opens()
    {
        for (double when = .1; when < 60; when += 1.37)
        {
            var life = new BatteryLife(9);
            Watch(life, 0, when, BatteryPose.Awake, home: true);
            life.Step(when, BatteryPose.Awake, home: false);
            Assert.True(life is { Pose: BatteryPose.Awake, Lowered: 1, Slides: false }, $"after {when}: {life.Pose} {life.Lowered}");
        }
    }

    [Fact]
    public void A_touch_makes_it_kick_its_feet()
    {
        var life = new BatteryLife(10);
        Watch(life, 0, 2, BatteryPose.Happy, home: true);
        life.Touch();
        var kicks = Watch(life, 2, 3.5, BatteryPose.Happy, home: true);
        Assert.True(kicks.Count >= 13 && kicks.All(k => k.Picture is >= 4 and < 12 && k.Pose == BatteryPose.Hanging), string.Join(" ", kicks.Select(k => k.Picture)));
        // It is still down there for a while.
        Assert.All(Watch(life, 3.5, 5.5, BatteryPose.Happy, home: true), k => Assert.Equal((BatteryPose.Hanging, 1.0), (k.Pose, k.Lowered)));
        // In the bar the phone has the touches, so nothing comes of one there.
        var (a, b) = (new BatteryLife(12), new BatteryLife(12));
        Watch(a, 0, 3, BatteryPose.Happy, home: false); Watch(b, 0, 3, BatteryPose.Happy, home: false);
        a.Touch();
        Assert.Equal(Watch(b, 3, 30, BatteryPose.Happy, home: false), Watch(a, 3, 30, BatteryPose.Happy, home: false));
    }

    [Fact]
    public void A_phone_that_is_busy_for_a_moment_does_not_send_it_up_again()
    {
        var life = new BatteryLife(13);
        Watch(life, 0, 3, BatteryPose.Awake, home: true);
        for (double t = 4.4; t < 26; t += 1.6)
        {
            life.Step(t, BatteryPose.Awake, home: true);
            Assert.True(life is { Pose: BatteryPose.Hanging, Lowered: 1, Slides: false }, $"at {t}: {life.Pose} {life.Lowered}");
        }
    }

    [Fact]
    public void After_the_screen_was_off_nothing_is_made_up_for()
    {
        foreach (bool home in new[] { false, true })
        {
            var life = new BatteryLife(11);
            Watch(life, 0, 20, BatteryPose.Awake, home);
            life.Step(90000, BatteryPose.Awake, home);
            Assert.True(home ? life is { Pose: BatteryPose.Hanging, Lowered: 0 } : life is { Pose: BatteryPose.Awake, Picture: 0 });
            Assert.True(Watch(life, 90000.05, 90000.55, BatteryPose.Awake, home: false).Count <= 1);
        }
    }
}
