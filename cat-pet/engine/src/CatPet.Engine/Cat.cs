namespace CatPet.Engine;

/// <summary>One cat in a <see cref="CatWorld"/>. Positions are world units (DIPs, y down); (X, Y) is the point between its paws.</summary>
public sealed class Cat
{
    internal readonly CatWorld World;
    CatProfile _profile, _worn;

    internal Cat(CatWorld world, CatProfile profile, int id)
    {
        World = world;
        Id = id;
        _profile = _worn = profile.Sanitized();
        Refresh();
    }

    public int Id { get; }

    /// <summary>The look and personality. Setting it copies and cleans the value and redraws the cat.</summary>
    public CatProfile Profile
    {
        get => _profile;
        set { _profile = (value ?? CatProfile.DefaultMali()).Sanitized(); Refresh(); TagTime = 1.2; }
    }

    public CatState State { get; internal set; } = CatState.Idle;

    /// <summary>Thai label for the current activity, as in the prototype's status line.</summary>
    public string StateLabel => IsAirborne && State != CatState.Fall ? Lang.T("Jumping", "กระโดด") : Labels[(int)State];

    public CatNeeds Needs { get; } = new();
    public double X { get; internal set; }
    public double Y { get; internal set; }
    /// <summary>+1 facing right, -1 facing left.</summary>
    public int Facing { get; internal set; } = 1;
    public bool IsAirborne { get; internal set; }
    /// <summary>The surface the cat stands on, or null on the ground.</summary>
    public string? PlatformId { get; internal set; }
    public SpeechBubble? Bubble { get; internal set; }
    /// <summary>Hit box from the last render, in world units.</summary>
    public RectD? Box { get; internal set; }
    public bool IsPurring { get; internal set; }
    /// <summary>It holds on to a wall or to the screen, and stands on nothing.</summary>
    public bool IsOnWall => Wall is not null;
    /// <summary>The host should show the name tag (just selected, changed or hovered).</summary>
    public bool ShowName => TagTime > 0 || Hover > 0;
    /// <summary>Seconds left to show the name tag; set it to show the tag, e.g. when the user selects this cat.</summary>
    public double TagTime { get; set; }

    /// <summary>What each <see cref="CatState"/> looks like, in the current <see cref="Lang"/>.</summary>
    internal static string[] Labels => Lang.IsThai ? LabelsTh : LabelsEn;

    static readonly string[] LabelsEn =
    [
        "Looking around", "Wandering", "Zooming around", "Sitting", "Loafing", "Sleeping", "Grooming", "Stretching", "Yawning",
        "Meowing", "Kneading", "Stalking", "Jumping up", "Jumping down", "Eating", "Playing with a toy",
        "Chasing the laser", "Following the mouse", "Coming over", "Purring", "Being held", "Falling",
        "Playing with the wand", "Off to a favourite spot", "Scratching", "Nibbling cat grass",
        "Playing with the Christmas tree", "Hiding in the present", "Playing in the snow",
        "Kicking your mouse about", "Up to mischief", "Climbing",
        "Chasing a friend", "Play-fighting", "With a friend", "Watching",
    ];

    static readonly string[] LabelsTh =
    [
        "ยืนมองรอบ ๆ", "เดินเล่น", "วิ่งพล่าน", "นั่งพัก", "หมอบเป็นก้อนขนมปัง", "นอนหลับ", "เลียขน", "บิดขี้เกียจ", "หาว",
        "ร้องเหมียว", "นวดแป้ง ย่ำเท้าไปมา", "ซุ่มตะครุบ", "กระโดดขึ้น", "กระโดดลง", "กินข้าว", "เล่นของเล่น",
        "ไล่จุดเลเซอร์", "เดินตามเมาส์", "เดินมาหา", "อ้อน ครางครืด ๆ", "ถูกอุ้มอยู่", "ร่วงลงมา",
        "เล่นไม้ตกแมว", "ไปที่โปรด", "ลับเล็บ", "แทะหญ้าแมว",
        "เล่นต้นคริสต์มาส", "ซ่อนในกล่องของขวัญ", "เล่นหิมะ",
        "เตะเมาส์คุณเล่น", "กำลังซน แอบกดปุ่ม", "กำลังปีน",
        "วิ่งไล่กับเพื่อน", "ตบเล่นกับเพื่อน", "อยู่กับเพื่อน", "นั่งดูเพื่อน",
    ];

    // ---- internal state (mirrors the prototype's cat object) ----
    internal Dims D;
    internal Palette Pal = null!;
    internal Raster Ras = null!;
    internal SpriteSkin? Skin;
    /// <summary>Distance walked in world units (drives walk and run frames of sprite models).</summary>
    internal double Odo;
    /// <summary>World units per art pixel for movement and size (K) and for drawing (RenderK; differs only for sprite packs).</summary>
    internal double K, RenderK, Half, Hang;
    /// <summary><see cref="RenderK"/> while it climbs, seen from the side and from behind: the same, unless <see cref="CatWorld.SameSize"/> is on.</summary>
    internal double ClimbK, ClimbBackK;
    /// <summary>What it was drawn with the last time.</summary>
    internal double DrawnK;
    /// <summary>World units for each art pixel of its model (<see cref="ModelPack.PixelSize"/> with all the sizes the user has set).</summary>
    public double PixelUnits => RenderK;
    /// <summary>How brisk it is: a playful cat walks faster than a lazy one, and no two of them keep step.</summary>
    internal double Pace = 1;
    /// <summary>How fast it goes along its surface now (world units a second, below 0 = to the left), and that it goes at a run.</summary>
    internal double Speed;
    internal bool Runs;
    /// <summary>Seconds for which it still brakes hard, out of a run.</summary>
    internal double Skid;
    /// <summary>The next leap on its way to another surface, and where it can get to from the one it is on.</summary>
    internal Hop? Hop;
    internal Ways? Ways;
    /// <summary>What it does together with another cat.</summary>
    internal Game? With;
    /// <summary>World time before which the laser dot leaves it cold.</summary>
    internal double DotRest = -99;
    /// <summary>
    /// Its own clock for all that goes round and round (breathing, the tail, licking): a little faster or slower than that of the others, so
    /// that they do not do it in time.
    /// </summary>
    internal double Tick => World.Time * (1 + (Id - 1) % 5 * .037) + (Id - 1) * 1.83;
    /// <summary>With <see cref="CatWorld.Climbs"/>: leaps still to come in a row, and where the last one began.</summary>
    internal int Leaps;
    internal string? LeptFrom;
    /// <summary>The climb it is on, while it holds on to something above the floor; it belongs to no surface then.</summary>
    internal Ascent? Wall;
    /// <summary>It has just leapt off a wall at the side of the screen, and may be closer to that than <see cref="CatWorld.KeepInView"/> allows.</summary>
    internal bool OffWall;
    /// <summary>Seconds since the user has last had it in view (<see cref="CatWorld.View"/>), and that it is still on its way in from the side.</summary>
    internal double Lost;
    internal bool Outside;
    /// <summary>World time when it was last called.</summary>
    internal double CalledT = -99;
    /// <summary>How far it reaches to either side of X, nose and tail included (world units).</summary>
    internal double Side;
    /// <summary>How far the mouse has stroked the cat lately, and when it last did.</summary>
    internal double Stroked, StrokeT = -9;
    internal double Vx, Vy, T, Dur, AirT, LandT, Blink, BlinkT, EarT, Ear, Hover, PetT = -9, Moving;
    internal V2 Look = new(.4, 0);
    internal CatState? After;
    internal string? Ignore;
    /// <summary>Seconds in the air for which it goes through that one.</summary>
    internal double IgnoreT;
    internal StateData Data = new();
    /// <summary>The box the cat sits in, and the box it is jumping into.</summary>
    /// <summary>The box, present or tree this cat is in. A host draws <see cref="Sprites.DecorFront"/> of it over the cat's picture.</summary>
    public Decor? InBox { get; internal set; }
    internal Decor? IntoBox;
    /// <summary>Keep the current state when the next landing happens (a hop out of a box).</summary>
    internal bool KeepState;
    /// <summary>World time before which the cat does not choose a box again.</summary>
    internal double NoBoxUntil = -99;
    /// <summary>World time the cat was last at the cat grass, and last played in the snow.</summary>
    internal double GrassT = -60, SnowT = -90;
    /// <summary>Snow that has settled on it (0..1), how deep it has dived in (world units), and where it left its last paw print (<see cref="Odo"/>).</summary>
    internal double SnowOn, Sunk, PrintAt;
    /// <summary>In the snow: how much out of breath it is (0..1), and seconds until one sees its breath again.</summary>
    internal double Panting, BreathT;
    /// <summary>For so long the snow stays on it, whatever it does: a snowball has just hit it.</summary>
    internal double SnowStay;
    /// <summary>Out of sight in a present with the lid shut.</summary>
    public bool IsHidden => State == CatState.Hide && T > .4 && InBox is { Kind: DecorKind.Gift };
    readonly CatFrame _frame = new();

    internal void Refresh()
    {
        _worn = World.Dressed(this, _profile);
        D = Dims.Of(_profile);
        Pal = new Palette(_worn);
        var pack = World.Models.Get(_profile.Model);
        Skin = pack is { IsSprite: true } ? new SpriteSkin(pack, Pal, _worn) : null;
        bool smooth = Skin is { } sk ? sk.Pack.Smooth : _profile.IsAnime;
        int m = Skin is { } sk2 ? sk2.Pack.Scale : _profile.IsAnime ? 4 : 1;
        int room = Skin?.Room ?? 0;
        if (Ras is null || Ras.M != m || Ras.Room != room) Ras = new Raster(m, room);
        double sc = World.Scale;
        if (Skin is { } sp)
        {
            // Drawn at the pack's pixel size; moves and collides at the size it appears on screen, so a pack drawn
            // with smaller pixels (because its cat has more of them) walks as fast as the built-in cat.
            double px = sp.Pack.PixelSize;
            RenderK = smooth ? px * _profile.Size * sc : Math.Max(1, M.Round(px * _profile.Size * sc));
            K = RenderK * 3 / px;
            ClimbK = ClimbBackK = RenderK;
            if (World.SameSize && sp.Pack.Tall is { Stand: >= 8 } tall)
            {
                // Every cat stands as tall as the first pixel cat, however big it is in its own pictures, and takes up as much of a wall.
                double k = CatWorld.StandTall / tall.Stand * _profile.Size * sc;
                // Whole pixels leave that first cat a little taller or shorter; other pixel cats go by what it really is, or one could round up and the other down.
                if (!smooth) k = Snap(CatWorld.StandTall / CatWorld.StandPixels * _profile.Size * sc) * CatWorld.StandPixels / tall.Stand;
                RenderK = Snap(k);
                K = RenderK * tall.Stand / CatWorld.StandTall * 3.75;
                ClimbK = tall.Climb > 0 ? Snap(k * Math.Min(1, 1.15 * tall.Stand / tall.Climb)) : RenderK;
                ClimbBackK = tall.Back > 0 ? Snap(k * Math.Min(1, 1.225 * tall.Stand / tall.Back)) : RenderK;
            }
        }
        else ClimbK = ClimbBackK = RenderK = K = smooth ? 3 * _profile.Size * sc : Math.Max(2, M.Round(3 * _profile.Size * sc));
        Half = (D.Bl + D.Rh) * K;
        Pace = M.Clamp(1 + (_profile.Play - .5) * .16 - (_profile.Lazy - .5) * .14 + ((Id - 1) * .618 % 1 - .5) * .12, .84, 1.14);
        Side = Skin is { } wide ? wide.Pack.Side * RenderK / wide.Pack.Scale : Half * 1.75; // the drawn cat's tail while it walks
        Hang = (D.Ll * .75 + D.Rb * .6 + D.Bl * 1.7) * K;
    }

    /// <summary>Pixel art keeps whole pixels of the screen (<see cref="CatWorld.DeviceGrid"/>), so that it is as big as the cat believes.</summary>
    double Snap(double k) => Skin is { Pack.Smooth: false } ? Math.Max(1, M.Round(k * World.DeviceGrid)) / World.DeviceGrid : k;

    /// <summary>
    /// <see cref="RenderK"/> for this moment. On a wall it is that of the climbing poses; the cat gets there and back in a few steps, during
    /// the leap and with the pictures of pulling itself up, so that it does not change its size at once.
    /// </summary>
    internal double NowK
    {
        get
        {
            if (Wall is not { } a) return RenderK;
            double k = a.Back ? ClimbBackK : ClimbK;
            if (k == RenderK) return k;
            double part = a.T / Math.Max(.05, a.Wait);
            return a.Step switch
            {
                Ascent.Stage.Leap => Snap(M.Lerp(RenderK, k, Math.Min(1, Math.Floor(part * 4) / 4))),
                Ascent.Stage.Over => Snap(M.Lerp(k, RenderK, Math.Min(1, Math.Floor(part * 4) / 3))),
                _ => k,
            };
        }
    }

    /// <summary>
    /// Draws the cat for the current moment. <paramref name="deviceScale"/> is the monitor's DPI scale (1.0 = 96 DPI).
    /// Returns a frame owned by this cat and reused on the next call.
    /// </summary>
    public CatFrame Render(double deviceScale = 1)
    {
        DrawnK = NowK;
        if (IsHidden && InBox is { } gift)
        {
            // Nothing to see but the present; clicking or stroking that finds the cat.
            Ras.Clear();
            Renderer.Compose(Ras, RenderK, Facing, X, Y, deviceScale, false, _frame);
            Box = _frame.Box = new RectD(gift.X - gift.Width / 2, gift.Y - gift.Height, gift.X + gift.Width / 2, gift.Y);
            return _frame;
        }
        if (Skin is { } skin)
        {
            var pack = skin.Pack;
            var (name, t, phase) = World.AnimOf(this);
            var anim = pack.Resolve(name)!;
            int i;
            if (phase is { } ph) i = anim.FrameAtPhase(ph);
            else if (anim.Stride is { } stride && name is "walk" or "run" && anim.Name is "walk" or "run")
                i = anim.FrameAtPhase(Odo / (stride * RenderK / pack.Scale));
            else i = anim.FrameAt(t);
            var (dx, dy) = anim.Offsets is { } off && i < off.Length ? off[i] : (0, 0);
            var px = skin.Frame(anim, i, out var bounds);
            Ras.Show(px, pack.CellW, pack.CellH + skin.Room, pack.AnchorX - dx, pack.AnchorY + skin.Room - dy, bounds);
            Renderer.Compose(Ras, DrawnK, Facing * pack.Faces, X, Y + Sunk, deviceScale, pack.Smooth, _frame);
            World.Snow.Cover(this, _frame);
            KeepInside();
            Box = _frame.Box;
            return _frame;
        }
        var pose = World.PoseOf(this);
        Renderer.Draw(Ras, _worn, D, Pal, pose);
        Renderer.Compose(Ras, K, Facing, X, Y + Sunk, deviceScale, _profile.IsAnime, _frame);
        World.Snow.Cover(this, _frame);
        KeepInside();
        Box = _frame.Box;
        return _frame;
    }

    /// <summary>Hides what would show through the walls of the box or present it is in (a tail, mostly).</summary>
    void KeepInside()
    {
        if (InBox is not { Kind: DecorKind.Box or DecorKind.Gift } b || IsAirborne) return;
        var (half, rim) = b.Kind == DecorKind.Box ? (20, 16) : (17, 15);
        _frame.CutWalls(b.X - half * b.Pixel, b.X + half * b.Pixel, b.Y - rim * b.Pixel);
    }

    /// <summary>The sprite model in use, or null for the built-in drawn cat.</summary>
    public ModelPack? Model => Skin?.Pack;

    /// <summary>Approximate box when no render has happened yet.</summary>
    internal RectD BoxOrGuess => Box ?? new RectD(X - Half, Y - Hang * 1.1, X + Half, Y);
}

internal sealed class StateData
{
    public double Tx, Wait, Bat, Cool, Cr;
    /// <summary>Seconds it stays interested, seconds left of its turn, until it reacts, until it turns round; world time of its next look.</summary>
    public double Keen, Hunt, Lag, Turn, Look;
    /// <summary>It sits instead of crouching while it stays where it is; what it is after is out of its reach.</summary>
    public bool Sits, Far;
    public bool Jumped, At, No, LookUp;
    public int N, Max, Side;
    public string? Target;
    /// <summary>The toy a playing cat is after.</summary>
    public Toy? Toy;
    /// <summary>The furniture a cat is going to, and what it does once there.</summary>
    public Decor? Dec;
    public CatState? Then;
    /// <summary>What a cat is going to climb.</summary>
    public Ascent? Climb;
}
