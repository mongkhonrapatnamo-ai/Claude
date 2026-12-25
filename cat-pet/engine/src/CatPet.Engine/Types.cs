namespace CatPet.Engine;

/// <summary>What a cat is doing.</summary>
public enum CatState
{
    Idle, Walk, Run, Sit, Loaf, Sleep, Groom, Stretch, Yawn, Meow, Knead, Hunt,
    JumpUp, JumpDown, Eat, Play, Laser, Follow, Come, Pet, Held, Fall,
    /// <summary>Chasing, swatting and leaping at the feather wand on the cursor.</summary>
    Wand,
    /// <summary>On the way to a favourite spot (a bed, a box, the top of the cat tree); then does <see cref="Cat"/>'s next plan there.</summary>
    GoTo,
    /// <summary>Scratching the scratching post.</summary>
    Scratch,
    /// <summary>Nibbling the cat grass.</summary>
    Nibble,
    /// <summary>Swatting the glass balls on the Christmas tree until one falls off.</summary>
    Tree,
    /// <summary>Hiding in a present with the lid shut; then it pops out.</summary>
    Hide,
    /// <summary>Playing in the snow: catching flakes, diving in, digging.</summary>
    Snow,
    /// <summary>Kicking the mouse pointer about like a ball (<see cref="Mischief"/>).</summary>
    Pointer,
    /// <summary>Going to press a button it should not (<see cref="Mischief"/>).</summary>
    Press,
    /// <summary>Climbing a wall or straight up the screen, holding on there, and over the edge or down again (<see cref="CatWorld.SetWalls"/>, <see cref="CatWorld.ClimbsUp"/>).</summary>
    Climb,
    /// <summary>One of two cats that chase each other: stalking, running after the other, or away from it (<see cref="CatWorld.Sociable"/>).</summary>
    Tag,
    /// <summary>Two cats face to face, tapping at each other in play.</summary>
    Spar,
    /// <summary>Visiting another cat: nose to nose, rubbing heads, washing it.</summary>
    Friend,
    /// <summary>Sitting and following another cat's game with its eyes.</summary>
    Watch,
}

/// <summary>Kinds of walkable surface the host reports.</summary>
public enum SurfaceKind
{
    /// <summary>The floor of a monitor: normally the top of the taskbar (the bottom of the work area).</summary>
    Ground,
    /// <summary>The top edge of a visible, un-maximised application window.</summary>
    Window,
    /// <summary>The top edge of an Aura Desk widget.</summary>
    Widget,
    /// <summary>The top edge of the Aura Desk dock.</summary>
    Dock,
    /// <summary>The top edge of the Aura Desk island bar.</summary>
    Island,
    /// <summary>A shelf or cushion of cat furniture (<see cref="Decor"/>); made by the world, not reported by the host.</summary>
    Decor,
}

/// <summary>
/// A horizontal edge a cat can stand on, in world units (DIPs, y down). <paramref name="Id"/> must stay the same while the
/// surface exists (for a window, use its HWND): cats standing on it then move with it, and fall when it goes away.
/// </summary>
public sealed record Surface(string Id, SurfaceKind Kind, double X0, double X1, double Y, int Monitor = 0)
{
    /// <summary>
    /// For an edge that is not level, such as that of a round icon: how far it lies below Y at evenly spaced places from
    /// X0 to X1, the ends included. Snow follows it and gets thin where it is steep; cats stand where it is level enough. Null = it is level.
    /// Give the same array again while the shape stays the same.
    /// </summary>
    public float[]? Edge { get; init; }
}

/// <summary>One monitor, in world units. The ground is the bottom of <paramref name="WorkArea"/>.</summary>
public sealed record ScreenArea(int Index, RectD Bounds, RectD WorkArea);

/// <summary>A cat's needs, each 0..100.</summary>
public sealed class CatNeeds
{
    public double Energy { get; set; }
    public double Food { get; set; }
    public double Fun { get; set; }
    public double Love { get; set; }
}

public enum ParticleKind
{
    Z, Heart, Note, Dust,
    /// <summary>A clump of snow thrown up by a paw or falling off a bough.</summary>
    Snow,
    /// <summary>A coloured twinkle (a present popping open, a glass ball back on the tree).</summary>
    Spark,
    /// <summary>The breath of a cat in the cold.</summary>
    Breath,
}

/// <summary>A short-lived effect (sleep Z, heart, music note, dust puff, snow, twinkle), in world units.</summary>
public sealed class Particle
{
    public ParticleKind Kind { get; internal set; }
    /// <summary>The cat that made it. Hosts with one window per cat can draw it into that cat's frame (<see cref="CatFrame.Draw"/>).</summary>
    public Cat? Owner { get; internal set; }
    public double X { get; internal set; }
    public double Y { get; internal set; }
    internal double Vx, Vy, G;
    /// <summary>Which colour a twinkle has (0..5).</summary>
    public int Tint { get; internal set; }
    public double Life { get; internal set; }
    public double MaxLife { get; internal set; }
    /// <summary>Size multiplier (about 0.6..1.2).</summary>
    public double Size { get; internal set; }
    public double Alpha => Math.Max(0, 1 - Life / MaxLife);
}

/// <summary>A speech bubble above a cat. Text is Thai; the host draws it.</summary>
public sealed class SpeechBubble
{
    public string Text { get; internal set; } = "";
    public double Age { get; internal set; }
    public double MaxAge { get; internal set; } = 1.8;
    public double Alpha => M.Clamp((MaxAge - Age) * 4, 0, 1);
}

public enum CatEventKind
{
    /// <summary>Play a meow; <see cref="CatEvent.Pitch"/> is the pitch factor for <see cref="SoundSynth.Meow"/>.</summary>
    Meow,
    /// <summary>At least one cat started purring (start the purr loop).</summary>
    PurrStart,
    /// <summary>No cat is purring any more (stop the purr loop).</summary>
    PurrStop,
    /// <summary>A cat said something (its <see cref="Cat.Bubble"/> is set).</summary>
    Said,
    /// <summary>
    /// A cat has its eye on the button <see cref="CatEvent.Target"/>. Before it closes an app there are 3 seconds to stop it:
    /// show the user a Stop button (<see cref="Mischief.Closing"/>, <see cref="Mischief.Stop"/>).
    /// </summary>
    PrankWarning,
    /// <summary>
    /// The user's hand packs, stacks or breaks snow: a tick to feel or a crunch to hear, as strong as <see cref="CatEvent.Pitch"/>
    /// (0..1; 1 = a snowman is done). There is no cat in this one.
    /// </summary>
    Snow,
    /// <summary>A cat has pressed <see cref="CatEvent.Target"/>: do now what that button does (close = ask the window to close, never kill it).</summary>
    Prank,
}

public readonly record struct CatEvent(CatEventKind Kind, Cat? Cat, double Pitch = 1, string? Text = null, PrankTarget? Target = null);

/// <summary>The food bowl, standing on the ground at (X, Y).</summary>
public sealed class Bowl
{
    public double X { get; internal set; }
    public double Y { get; internal set; }
    /// <summary>0..1.</summary>
    public double Food { get; internal set; }
    internal string SpanId = "";
}

public enum ToyKind
{
    /// <summary>Ball of yarn (ไหมพรม): rolls and bounces a little.</summary>
    Yarn,
    /// <summary>Bouncy ball (ลูกบอล): bounces high and rolls far.</summary>
    Ball,
    /// <summary>Toy mouse (หนูของเล่น): slides along and sometimes scurries off by itself.</summary>
    Mouse,
    /// <summary>A glass ball off the Christmas tree (ลูกบอลประดับต้นคริสต์มาส). It hangs itself back on the tree after a while.</summary>
    Bauble,
    /// <summary>A snowball the user has rolled (ก้อนหิมะ). <see cref="CatWorld.AddToy"/> does not make these; see <see cref="CatWorld.SnowPlay"/>.</summary>
    Snowball,
}

/// <summary>A toy on the desktop: centre (X, Y), radius R, rolling angle. Cats bat it; the user can pick it up and throw it.</summary>
public class Toy
{
    internal Toy(ToyKind kind, int id) { Kind = kind; Id = id; }
    public int Id { get; }
    public ToyKind Kind { get; }
    public double X { get; internal set; }
    public double Y { get; internal set; }
    public double Vx { get; internal set; }
    public double Vy { get; internal set; }
    public double R { get; internal set; } = 9;
    public double Angle { get; internal set; }
    /// <summary>True while the user holds it with the pointer.</summary>
    public bool IsHeld { get; internal set; }
    /// <summary>+1 or -1: which way a toy mouse faces.</summary>
    public int Facing { get; internal set; } = 1;
    /// <summary>Which colour a glass ball has (0..4), or how a bouncy ball looks (see <see cref="Sprites.BallLooks"/>).</summary>
    public int Look { get; internal set; }
    /// <summary>The ball that is always out (<see cref="CatWorld.KeepBall"/>).</summary>
    internal bool Kept;
    internal Span? On;
    internal double Scurry, Rest;
    /// <summary>The tree a glass ball belongs to, its place there, and the seconds until it goes back.</summary>
    internal Decor? Home;
    internal int HomeIndex;
    internal double Left;
    /// <summary>A snowball: the one it rests on, the one it is held over, seconds in which cats leave it alone, and that it has broken.</summary>
    internal Toy? Sits, Onto;
    internal double Calm, Px = 3;
    internal bool Gone;
}

/// <summary>The ball of yarn from <see cref="CatWorld.ToggleYarn"/> (one of <see cref="CatWorld.Toys"/>).</summary>
public sealed class Yarn : Toy
{
    internal Yarn(int id) : base(ToyKind.Yarn, id) { }
}

/// <summary>
/// The feather wand (ไม้ตกแมว): a feather on a string hanging from the cursor. It swings as the cursor moves; cats chase,
/// swat and leap at it. (AnchorX, AnchorY) is the cursor, (X, Y) the feather.
/// </summary>
public sealed class WandToy
{
    public bool On { get; internal set; }
    public bool Visible { get; internal set; }
    public double AnchorX { get; internal set; }
    public double AnchorY { get; internal set; }
    public double X { get; internal set; }
    public double Y { get; internal set; }
    internal double Vx, Vy;
    /// <summary>String length in world units.</summary>
    public double Length { get; internal set; } = 70;
}

public enum DecorKind
{
    /// <summary>Cat tree / cat condo (คอนโดแมว): three shelves to climb, a cushion on top.</summary>
    CatTree,
    /// <summary>Cushion bed (เบาะนอน).</summary>
    Bed,
    /// <summary>Cardboard box (กล่องกระดาษ): cats climb in and sit with only the head showing.</summary>
    Box,
    /// <summary>Scratching post (ที่ลับเล็บ).</summary>
    Scratcher,
    /// <summary>Pot of cat grass (หญ้าแมว) to nibble.</summary>
    CatGrass,
    /// <summary>Christmas tree (ต้นคริสต์มาส): cats swat the glass balls off it and climb in among the boughs.</summary>
    XmasTree,
    /// <summary>Present (กล่องของขวัญ): a cat hides in it with the lid shut, then pops out.</summary>
    Gift,
    /// <summary>Snowman (ตุ๊กตาหิมะ) to sit with.</summary>
    Snowman,
}

/// <summary>
/// Cat furniture standing on a floor at (X, Y), X = centre. Size follows <see cref="CatWorld.Scale"/>: one decor pixel is
/// <see cref="Pixel"/> world units. Draw <see cref="Sprites.DecorBack"/> behind the cats and, when <see cref="Occupant"/> is set,
/// <see cref="Sprites.DecorFront"/> in front of them.
/// </summary>
public sealed class Decor
{
    internal Decor(string id, DecorKind kind, CatWorld? world = null) { Id = id; Kind = kind; World = world; }
    internal readonly CatWorld? World;
    public string Id { get; }
    public DecorKind Kind { get; }
    public double X { get; internal set; }
    public double Y { get; internal set; }
    /// <summary>World units per decor pixel (3 × the world's size setting).</summary>
    public double Pixel { get; internal set; } = 3;
    public double Width => (Balls is { } b ? 2 * b[0] + 2 : DecorShapes.Size(Kind).W) * Pixel;
    public double Height => (Balls is { } b ? DecorShapes.RolledHeight(b) : DecorShapes.Size(Kind).H) * Pixel;
    /// <summary>A snowman the user has built. It is not part of the saved layout, and melts when the snow is turned off.</summary>
    public bool IsRolled => Balls is not null;
    /// <summary>Its balls from the bottom up, as radii in decor pixels, how big the lowest was at first, and which hat and scarf it has.</summary>
    internal double[]? Balls;
    internal double Whole, Vy, PokeT;
    internal int Tint, Pokes;
    internal bool Soft;
    /// <summary>In the user's hand or falling, and falling.</summary>
    internal bool Aloft, Falls;
    /// <summary>The cat inside (box) or on the cushion (bed), if any.</summary>
    public Cat? Occupant { get; internal set; }
    /// <summary>1 right after a cat swats the grass or the tree, fading to 0. <see cref="Sprites.DecorBack"/> draws it.</summary>
    public double Shake { get; internal set; }
    /// <summary>The lid of a present: 0 shut, 1 open. <see cref="Sprites.DecorBack"/> draws it.</summary>
    public double Open { get; internal set; }
    /// <summary>Seconds the lid stays off after a cat has left.</summary>
    internal double Ajar;
    /// <summary>One bit for each glass ball that has fallen off the Christmas tree (see <see cref="FestiveShapes.Baubles"/>).</summary>
    internal int Fallen;
    internal readonly List<Span> Spans = [];
    internal int Monitor;
    /// <summary>Counts up with each new piece, so that the order stays the same when things are put away and brought back.</summary>
    internal int Order;
}

/// <summary>Where a piece of furniture stands, for saving and loading the layout (see <see cref="CatWorld.SaveDecor"/>).</summary>
public sealed record DecorPlacement(string Id, DecorKind Kind, double X);

/// <summary>The laser dot. When on, it follows the cursor.</summary>
public sealed class LaserDot
{
    public bool On { get; internal set; }
    public bool Visible { get; internal set; }
    public double X { get; internal set; }
    public double Y { get; internal set; }
}

public enum PointerAction { Down, Move, Up, Cancel }

public enum CatCommand
{
    Feed, ToggleYarn, ToggleLaser, Call, ToggleWand, AddBall, AddMouse, ClearToys,
    /// <summary>Two cats chase each other now (<see cref="CatWorld.PlayTogether"/>).</summary>
    PlayTogether,
}

/// <summary>Internal walkable span: a platform, or a ground (several monitors at the same height are merged).</summary>
internal sealed class Span
{
    public required string Id;
    public SurfaceKind Kind;
    /// <summary>Walkable range.</summary>
    public double X0, X1;
    /// <summary>The real edges (a cat past EdgeX0+2 / EdgeX1-2 falls off a platform).</summary>
    public double EdgeX0, EdgeX1;
    public double Y;
    public int Monitor;
    /// <summary>The furniture this shelf belongs to (Kind = Decor), and which shelf it is (0 = lowest).</summary>
    public Decor? Decor;
    public int Level;
    public bool IsGround => Kind == SurfaceKind.Ground;
    public double Width => EdgeX1 - EdgeX0;

    /// <summary>The whole edge of a surface that is not level (<see cref="Surface.Edge"/>); the places above are then those of the stretch a cat can stand on.</summary>
    public float[]? Edge;
    double _line0, _line1, _crest;
    public double LineX0 => Edge is null ? EdgeX0 : _line0;
    public double LineX1 => Edge is null ? EdgeX1 : _line1;
    /// <summary>Its highest point; <see cref="Edge"/> counts down from here.</summary>
    public double Crest => Edge is null ? Y : _crest;
    /// <summary>Nowhere level enough to stand on: only snow lies there.</summary>
    public bool Bare;

    /// <summary>The height of the edge at x.</summary>
    public double At(double x) => Edge is null ? Y : _crest + Run(Edge, _line0, _line1, x);

    /// <summary>A value between those given at evenly spaced places from x0 to x1.</summary>
    internal static double Run(float[] v, double x0, double x1, double x)
    {
        double u = M.Clamp((x - x0) / Math.Max(1e-9, x1 - x0), 0, 1) * (v.Length - 1);
        int i = Math.Min((int)u, v.Length - 2);
        return v[i] + (v[i + 1] - v[i]) * (u - i);
    }

    /// <summary>Takes over an edge that is not level, and finds the widest stretch of it on which a cat can stand.</summary>
    public void Shape(float[] edge, double x0, double x1, double y)
    {
        const double Steep = .5, Reach = 3, Least = 20;
        (Edge, _line0, _line1, _crest) = (edge, x0, x1, y);
        double best = 0, from = double.NaN, a = 0, b = 0;
        for (double x = x0; ; x = Math.Min(x + 1, x1))
        {
            double l = Math.Max(x0, x - Reach), r = Math.Min(x1, x + Reach);
            bool level = Math.Abs(Run(edge, x0, x1, r) - Run(edge, x0, x1, l)) <= Steep * (r - l);
            if (level && double.IsNaN(from)) from = x;
            if (!double.IsNaN(from) && (!level || x >= x1))
            {
                if (x - from > best) (best, a, b) = (x - from, from, x);
                from = double.NaN;
            }
            if (x >= x1) break;
        }
        Bare = best < Least;
        // Where an edge simply ends, a cat keeps the same distance from there as on any other.
        X0 = a <= x0 ? a + 6 : a; X1 = b >= x1 ? b - 6 : b;
        EdgeX0 = Math.Max(x0, X0 - 8); EdgeX1 = Math.Min(x1, X1 + 8);
        Y = At((X0 + X1) / 2);
    }
}
