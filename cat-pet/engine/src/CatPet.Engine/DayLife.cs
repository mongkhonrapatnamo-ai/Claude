namespace CatPet.Engine;

/// <summary>The parts of a cat's day. Cats are liveliest around sunrise and sunset, nap at midday and sleep through the night.</summary>
public enum DayPart
{
    /// <summary>06:00–10:00: up with a stretch, breakfast, a lively start.</summary>
    Morning,
    /// <summary>10:00–16:00: naps and lounging.</summary>
    Midday,
    /// <summary>16:00–20:00: the playful hours, with sudden sprints.</summary>
    Evening,
    /// <summary>20:00–23:00: winding down, washing and kneading.</summary>
    Night,
    /// <summary>23:00–06:00: asleep in bed, and quiet.</summary>
    LateNight,
}

/// <summary>Cats that live by the clock (<see cref="DayRhythm"/>).</summary>
public sealed partial class CatWorld
{
    bool _dayRhythm;
    DayPart? _part;
    DayPart? _forcedPart;
    /// <summary>What each cat is about to do because a new part of the day began, and when (world time).</summary>
    readonly Dictionary<Cat, double> _cues = [];
    bool _firstUp;

    /// <summary>
    /// Cats live by the local time: they wake with a stretch in the morning, nap at midday, race about in the evening and go to
    /// bed late at night, when they do not meow by themselves either. Playing, feeding and calling work at any hour.
    /// Off by default (hosts turn it on from a setting).
    /// </summary>
    public bool DayRhythm
    {
        get => _dayRhythm;
        set
        {
            if (value == _dayRhythm) return;
            _dayRhythm = value;
            _part = null;
            _cues.Clear();
        }
    }

    /// <summary>Acts as if it were this part of the day, to try one out from the settings page. Null = the real time.</summary>
    public DayPart? ForcedDayPart
    {
        get => _forcedPart;
        set => _forcedPart = value;
    }

    /// <summary>The part of the day it is now (or the <see cref="ForcedDayPart"/>).</summary>
    public DayPart DayPart => _forcedPart ?? PartAt(_clock());

    /// <summary>The part of the day at a local time.</summary>
    public static DayPart PartAt(DateTime time) => time.Hour switch
    {
        >= 6 and < 10 => DayPart.Morning,
        >= 10 and < 16 => DayPart.Midday,
        >= 16 and < 20 => DayPart.Evening,
        >= 20 and < 23 => DayPart.Night,
        _ => DayPart.LateNight,
    };

    /// <summary>The name of a part of the day and what cats do in it, in the current <see cref="Lang"/>.</summary>
    public static (string Name, string About) DescribeDayPart(DayPart part) => part switch
    {
        DayPart.Morning => (Lang.T("Morning", "เช้า"), Lang.T("Stretches, wants breakfast", "บิดขี้เกียจ รอข้าวเช้า")),
        DayPart.Midday => (Lang.T("Midday", "กลางวัน"), Lang.T("Naps and lounges", "งีบและนอนเล่น")),
        DayPart.Evening => (Lang.T("Evening", "เย็น"), Lang.T("Playful, runs about", "คึก วิ่งเล่น")),
        DayPart.Night => (Lang.T("Night", "ค่ำ"), Lang.T("Winds down, washes", "เริ่มง่วง เลียขน")),
        _ => (Lang.T("Late night", "ดึก"), Lang.T("Fast asleep, no meowing", "หลับสนิท ไม่ร้องกวน")),
    };

    /// <summary>How much more (or less) a cat wants to do something at this hour.</summary>
    double DayWish(CatState s, double w, Cat c)
    {
        if (!_dayRhythm || _part is not { } part) return w;
        var (morning, midday, evening, night, late) = s switch
        {
            CatState.Sleep => (.4, 1.3, .4, .8, 3.0),
            CatState.Loaf => (.7, 1.6, .7, 1.4, 1.5),
            CatState.Walk => (1.3, .8, 1.3, .8, .3),
            CatState.Run => (1.6, .4, 2.6, .5, .05),
            CatState.Tag => (1.4, .6, 2.0, .5, .03),
            CatState.Friend => (.9, 1.0, .9, 1.6, .5),
            CatState.Hunt => (1.5, .7, 1.8, .7, .1),
            CatState.JumpUp or CatState.Climb => (1.2, .8, 1.4, .8, .2),
            CatState.JumpDown => (1.1, .8, 1.2, .9, .4),
            CatState.Groom => (1.4, 1.0, .9, 1.8, .8),
            CatState.Stretch => (2.4, 1.0, 1.0, .8, .6),
            CatState.Yawn => (1.4, 1.0, .5, 2.0, 1.2),
            CatState.Meow => (1.3, .7, 1.1, .5, 0),
            CatState.Knead => (1.0, 1.0, .9, 1.9, .8),
            CatState.Scratch => (1.8, .8, 1.3, .7, .1),
            CatState.Nibble => (1.2, .9, 1.2, .8, .2),
            CatState.Play => (1.0, .8, 1.4, .9, .4),
            CatState.Follow => (1.2, .8, 1.3, .8, .2),
            CatState.Eat => (1.3, 1.0, 1.0, .9, .4),
            CatState.Snow => (1.5, .8, 1.5, .8, .1),
            CatState.Pointer or CatState.Press => (1.2, .8, 1.5, .8, .1),
            _ => (1.0, 1.0, 1.0, 1.0, 1.0),
        };
        w *= part switch { DayPart.Morning => morning, DayPart.Midday => midday, DayPart.Evening => evening, DayPart.Night => night, _ => late };
        // Rested cats sleep too when it is time for it.
        if (s == CatState.Sleep) w += part switch { DayPart.Midday => .3, DayPart.Night => .1, DayPart.LateNight => 3.2, _ => 0 } * (.5 + c.Profile.Lazy);
        return w;
    }

    /// <summary>Sleep lasts longer at night and at midday.</summary>
    double SleepLength => !_dayRhythm ? 1 : _part switch { DayPart.Midday => 1.5, DayPart.Night => 1.2, DayPart.LateNight => 4, _ => 1 };

    /// <summary>The bowl is filled less often while everyone is in bed.</summary>
    double MealGap => _dayRhythm && _part == DayPart.LateNight ? 4 : 1;

    void UpdateDay(double dt)
    {
        if (!_dayRhythm) return;
        var now = DayPart;
        if (now != _part)
        {
            _part = now;
            _cues.Clear();
            _firstUp = false;
            // Everyone reacts to the new part of the day, one after the other. (Midday comes by itself.)
            var (a, b) = now switch { DayPart.Morning => (4.0, 50.0), DayPart.Evening => (10.0, 90.0), DayPart.Night => (15.0, 120.0), DayPart.LateNight => (8.0, 90.0), _ => (0.0, 0.0) };
            if (b > 0)
            {
                int first = _cats.Count > 0 ? Rng.Next(_cats.Count) : 0;
                for (int i = 0; i < _cats.Count; i++) _cues[_cats[i]] = Time + (i == first ? a + Range(0, 4) : Range(a + 4, b));
            }
        }
        if (_cues.Count == 0) return;
        foreach (var c in _cues.Keys.ToArray())
        {
            if (!_cats.Contains(c)) { _cues.Remove(c); continue; }
            if (_cues[c] > Time) continue;
            // Busy or up in the air: a little later.
            if (!CanCue(c)) { _cues[c] = Time + Range(2, 6); continue; }
            _cues.Remove(c);
            Cue(c, now);
        }
    }

    static bool CanCue(Cat c) => !c.IsAirborne && c.State is CatState.Idle or CatState.Walk or CatState.Sit or CatState.Loaf or CatState.Sleep
        or CatState.Groom or CatState.Knead or CatState.Meow or CatState.Yawn or CatState.Stretch or CatState.Follow or CatState.Watch;

    void Cue(Cat c, DayPart part)
    {
        switch (part)
        {
            case DayPart.Morning:
                // Up with a long stretch and a yawn. The first one up says good morning and is keen on breakfast.
                SetState(c, CatState.Stretch);
                c.After = CatState.Yawn;
                c.Needs.Energy = Math.Max(c.Needs.Energy, Range(75, 95));
                c.Needs.Food = Math.Min(c.Needs.Food, Range(35, 60));
                if (!_firstUp)
                {
                    _firstUp = true;
                    Say(c, Lang.IsThai ? Pick("อรุณสวัสดิ์~", "เช้าแล้วเมี้ยว!") : Pick("Good morning~", "Morning, mew!"));
                    Meow(c);
                    if (_autoFeed) _mealIn = Math.Min(_mealIn, Range(12, 25));
                }
                else if (Rng.NextDouble() < .4) Say(c, Lang.T("Mmm... morning", "งือ... เช้าแล้ว"));
                break;
            case DayPart.Evening:
                // The famous evening sprint.
                if (c.State == CatState.Sleep) { SetState(c, CatState.Stretch); c.After = ReducedMotion ? null : CatState.Run; }
                else if (!ReducedMotion && c.InBox is null) SetState(c, CatState.Run);
                c.Needs.Energy = Math.Max(c.Needs.Energy, Range(60, 85));
                c.Needs.Fun = Math.Min(c.Needs.Fun, Range(20, 45));
                break;
            case DayPart.Night:
                if (c.State == CatState.Sleep) break;
                SetState(c, CatState.Yawn);
                c.After = CatState.Groom;
                break;
            case DayPart.LateNight:
                if (c.State == CatState.Sleep) break;
                if (Rng.NextDouble() < .6) Say(c, Lang.IsThai ? Pick("ง่วงแล้ว~", "ฝันดีนะ") : Pick("Sleepy...", "Good night~"));
                if (c.PlatformId is null && c.InBox is null && RestSpot(c) is { } spot) { GoToSpot(c, spot.Dec, spot.SpanId, CatState.Sleep); break; }
                SetState(c, CatState.Yawn);
                c.After = CatState.Sleep;
                break;
        }
    }
}
