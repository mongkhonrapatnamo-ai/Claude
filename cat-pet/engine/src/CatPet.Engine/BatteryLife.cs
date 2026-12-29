namespace CatPet.Engine;

/// <summary>
/// What the cat at the battery does all day. For the most part it keeps still, which costs nothing, and now and then it blinks, tilts its head,
/// yawns or wags its tail. On the home screen it lets itself down under the sign, and climbs up again from time to time to show its face.
/// </summary>
public sealed class BatteryLife(int? seed = null)
{
    /// <summary>Its face for a battery that is so full.</summary>
    public static BatteryPose Mood(int percent, bool charging) => charging ? BatteryPose.Kneading : percent switch
    {
        >= 80 => BatteryPose.Happy,
        >= 50 => BatteryPose.Awake,
        >= 20 => BatteryPose.Drowsy,
        > 10 => BatteryPose.Yawning,
        _ => BatteryPose.Asleep,
    };

    readonly Random _r = seed is { } s ? new Random(s) : new Random();
    readonly Queue<(int Picture, double For)> _act = new();
    double _last = double.NegativeInfinity, _next;

    /// <summary>On the home screen: it is up at the sign, on its way down, hangs, or is on its way up; since when, and how long that lasts.</summary>
    enum Way { Up, Down, Hangs, Climbs }
    Way _way;
    double _since, _stay;

    public BatteryPose Pose { get; private set; } = BatteryPose.Awake;
    /// <summary>The picture of its row (<see cref="BatteryArt"/>) that is to be seen.</summary>
    public int Picture { get; private set; }
    /// <summary>How far it has let itself down (1 = all the way, a little more while it swings).</summary>
    public double Lowered { get; private set; } = 1;
    /// <summary>It is on its way down or up: pictures are wanted as fast as the screen can show them.</summary>
    public bool Slides => _way is Way.Down or Way.Climbs;

    /// <summary>Goes on to a time (seconds). True when it looks different from before.</summary>
    /// <param name="home">There is room under the sign to hang down.</param>
    public bool Step(double now, BatteryPose mood, bool home)
    {
        var before = (Pose, Picture, Lowered);
        // When it was not seen for a while, what it was doing then is long over. A phone that is only busy for a moment does not count.
        bool anew = !(now - _last is >= 0 and < 3);
        _last = now;
        // Only a cat that is awake holds on to the sign.
        bool hangs = home && mood is BatteryPose.Happy or BatteryPose.Awake or BatteryPose.Drowsy;
        var way = _way;
        if (anew || !hangs) (_way, _since, _stay) = (Way.Up, now, 0);
        if (hangs && now - _since >= _stay)
            (_way, _since, _stay) = _way switch
            {
                Way.Up => (Way.Down, now, .6),
                Way.Down => (Way.Hangs, now, Between(28, 50)),
                Way.Hangs => (Way.Climbs, now, .45),
                _ => (Way.Up, now, Between(7, 11)),
            };
        double t = Slides ? Math.Clamp((now - _since) / _stay, 0, 1) - 1 : 0;
        // It drops a little too far and swings back.
        Lowered = _way == Way.Climbs ? 1 - (t + 1) * (t + 1) : 1 + (2.1 * t + 1.1) * t * t;
        var pose = _way == Way.Up ? mood : BatteryPose.Hanging;
        if (pose != Pose || anew)
        {
            Pose = pose; Picture = 0;
            _act.Clear();
            // It soon does something, so that one sees that it is awake.
            _next = now + (pose is BatteryPose.Kneading or BatteryPose.Yawning ? .25 : .9);
        }
        if (Slides && _way != way) { _act.Clear(); Kick(.07); Rest(2, 5); _next = now; }
        if (now - _next > 1) _next = now;
        while (now >= _next)
        {
            if (_act.Count == 0) Think();
            var (picture, last) = _act.Dequeue();
            Picture = picture; _next += last;
        }
        return before != (Pose, Picture, Lowered);
    }

    /// <summary>A finger touches the hanging cat: it kicks its feet.</summary>
    public void Touch()
    {
        if (_way != Way.Hangs) return;
        _act.Clear();
        for (int round = 0; round < 2; round++) Kick(.1);
        Rest(2, 4);
        _next = _last;
        // It does not climb away in the middle of it.
        _stay = Math.Max(_stay, _last - _since + 4);
    }

    double Between(double a, double b) => a + (b - a) * _r.NextDouble();
    void Do(int picture, double seconds) => _act.Enqueue((picture, seconds));
    void Rest(double least, double most) => Do(0, Between(least, most));
    void Kick(double each) { for (int i = 4; i < 12; i++) Do(i, each); }

    /// <summary>What it does next, and how long it is still after that.</summary>
    void Think()
    {
        double dice = _r.NextDouble();
        switch (Pose)
        {
            case BatteryPose.Awake:
                // It blinks, sometimes twice; or looks about once, which has a blink in it.
                if (dice < .78) { Do(14, .13); if (dice < .16) { Do(0, .16); Do(14, .12); } }
                else for (int i = 1; i < 14; i++) Do(i, i == 9 ? .13 : .21);
                Rest(2.5, 6.5);
                break;
            case BatteryPose.Happy:
                // It smiles with its eyes closed; so it opens them where others blink. Or it tilts its head to one side and to the other.
                if (dice < .55) Do(10, Between(.8, 1.5));
                else for (int i = 1; i < 10; i++) Do(i, .143);
                Rest(3.5, 8);
                break;
            case BatteryPose.Drowsy:
                // A slow blink, or it nods off for a moment.
                Do(1, dice < .7 ? Between(.3, .6) : Between(1.6, 2.6));
                Rest(2.5, 5.5);
                break;
            case BatteryPose.Yawning:
                Do(2, .15); Do(3, .15); Do(4, Between(2.4, 3)); Do(5, .15); Do(6, .15);
                Rest(1.8, 3);
                break;
            case BatteryPose.Kneading:
                for (int i = 1; i <= 36; i++) Do(i % 12, .111);
                Rest(2, 4);
                break;
            case BatteryPose.Hanging:
                // Its tail sways and an ear twitches; or it looks for a hold with its feet.
                if (dice < .8) { Do(1, .5); Do(2, .18); Do(3, .5); } else Kick(.1);
                Rest(3, 7);
                break;
            default:
                // Fast asleep, and the battery is nearly empty: nothing is drawn at all.
                Do(0, 600);
                break;
        }
    }
}
