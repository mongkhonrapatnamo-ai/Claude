namespace CatPet.Engine;

/// <summary>What a cat is doing.</summary>
public enum CatState
{
    Idle, Walk, Run, Sit, Loaf, Sleep, Groom, Stretch, Yawn, Meow, Knead, Hunt,
    JumpUp, JumpDown, Eat, Play, Laser, Follow, Come, Pet, Held, Fall,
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
}

/// <summary>
/// A horizontal edge a cat can stand on, in world units (DIPs, y down). <paramref name="Id"/> must stay the same while the
/// surface exists (for a window, use its HWND): cats standing on it then move with it, and fall when it goes away.
/// </summary>
public sealed record Surface(string Id, SurfaceKind Kind, double X0, double X1, double Y, int Monitor = 0);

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

public enum ParticleKind { Z, Heart, Note, Dust }

/// <summary>A short-lived effect (sleep Z, heart, music note, dust puff), in world units.</summary>
public sealed class Particle
{
    public ParticleKind Kind { get; internal set; }
    /// <summary>The cat that made it. Hosts with one window per cat can draw it into that cat's frame (<see cref="CatFrame.Draw"/>).</summary>
    public Cat? Owner { get; internal set; }
    public double X { get; internal set; }
    public double Y { get; internal set; }
    internal double Vx, Vy;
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
}

public readonly record struct CatEvent(CatEventKind Kind, Cat? Cat, double Pitch = 1, string? Text = null);

/// <summary>The food bowl, standing on the ground at (X, Y).</summary>
public sealed class Bowl
{
    public double X { get; internal set; }
    public double Y { get; internal set; }
    /// <summary>0..1.</summary>
    public double Food { get; internal set; }
    internal string SpanId = "";
}

/// <summary>The ball of yarn: centre (X, Y), radius R, rolling angle.</summary>
public sealed class Yarn
{
    public double X { get; internal set; }
    public double Y { get; internal set; }
    public double Vx { get; internal set; }
    public double Vy { get; internal set; }
    public double R { get; internal set; } = 9;
    public double Angle { get; internal set; }
    internal Span? On;
}

/// <summary>The laser dot. When on, it follows the cursor.</summary>
public sealed class LaserDot
{
    public bool On { get; internal set; }
    public bool Visible { get; internal set; }
    public double X { get; internal set; }
    public double Y { get; internal set; }
}

public enum PointerAction { Down, Move, Up, Cancel }

public enum CatCommand { Feed, ToggleYarn, ToggleLaser, Call }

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
    public bool IsGround => Kind == SurfaceKind.Ground;
    public double Width => EdgeX1 - EdgeX0;
}
