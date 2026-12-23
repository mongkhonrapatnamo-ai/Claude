namespace CatPet.Engine;

/// <summary>
/// Snow and ice that cling to the edges of a screen: thick in the corners, a thin line along the sides. It creeps inward, can be wiped off
/// with a finger or the mouse, and creeps back. The picture has one pixel for each block: draw it enlarged by <see cref="Block"/> world
/// units from the top left corner of the screen, without smoothing, on a layer that touches go through.
/// </summary>
public sealed class Frost
{
    /// <summary>World units per block.</summary>
    public const double Block = 3;
    /// <summary>Seconds in which it reaches as far as it goes.</summary>
    const double Creep = 40;

    /// <summary>When each block freezes (0 = at the very edge, from 1 on never), and how frozen it is: 0..1, below 0 for the seconds until it starts again.</summary>
    float[] _at = [], _ice = [];
    /// <summary>How thick each row of blocks may be, 0..1.</summary>
    float[] _thin = [];
    byte[] _seen = [];
    double _level, _check;

    /// <summary>Freezes or thaws.</summary>
    public bool On { get; set; }
    public int Columns { get; private set; }
    public int Rows { get; private set; }
    /// <summary>Premultiplied 0xAARRGGBB, <see cref="Columns"/> × <see cref="Rows"/>.</summary>
    public uint[] Pixels { get; private set; } = [];
    /// <summary>Goes up when the picture changes.</summary>
    public int Version { get; private set; }

    /// <summary>Whether any of it is there.</summary>
    public bool Any => Array.Exists(_ice, i => i > 0);

    /// <summary>
    /// The screen, in world units. As far down as <paramref name="top"/> (a status bar) the ice is thin, so that the clock there stays
    /// readable; what lies below <paramref name="bottom"/>, where the snow lies, is left out.
    /// </summary>
    public void SetScreen(double width, double bottom, double top = 0)
    {
        int cols = Math.Max(1, (int)Math.Ceiling(width / Block)), rows = Math.Max(1, (int)Math.Ceiling(bottom / Block));
        Columns = cols; Rows = rows;
        _at = new float[cols * rows]; _ice = new float[cols * rows]; _seen = new byte[cols * rows]; Pixels = new uint[cols * rows]; _thin = new float[rows];
        for (int j = 0; j < rows; j++)
        {
            double y = (j + .5) * Block, u = top <= 0 ? 1 : M.Clamp((y - top * .6) / 52, 0, 1);
            _thin[j] = (float)(.3 + .7 * u * u * (3 - 2 * u));
            for (int i = 0; i < cols; i++)
            {
                double x = (i + .5) * Block, side = Math.Min(x, width - x);
                int salt = x < width - x ? 11 : 12;
                double low = Math.Max(0, bottom - (j + .5) * Block);
                double fromSide = (5 + 46 * Math.Exp(-y / 62) + 30 * Math.Exp(-low / 45)) * (.55 + .9 * SnowField.Wave(y / 21, salt));
                double fromTop = (4 + 40 * Math.Exp(-side / 66)) * (.55 + .9 * SnowField.Wave(x / 21, 13));
                _at[j * cols + i] = (float)(Math.Min(side / fromSide, y / fromTop) + (SnowField.Value(i * 53 + j * 977, 14) - .5) * .34);
            }
        }
        if (_level >= 1) Lay(); else Draw(force: true);
    }

    /// <summary>All of it is there at once, as after a cold night.</summary>
    public void Lay()
    {
        On = true; _level = 1;
        for (int k = 0; k < _ice.Length; k++) _ice[k] = _at[k] < 1 ? 1 : 0;
        Draw(force: true);
    }

    public void Step(double dt)
    {
        if (!(dt > 0) || _at.Length == 0) return;
        _level = On ? Math.Min(1, _level + dt / Creep) : Math.Max(0, _level - dt / 4);
        for (int k = 0; k < _ice.Length; k++)
        {
            if (_at[k] >= 1) continue;
            float ice = _ice[k];
            if (On ? _at[k] <= _level && ice < 1 : ice > 0) _ice[k] = On ? Math.Min(1, ice + (float)dt) : Math.Max(0, ice - (float)dt / 2);
        }
        _check -= dt;
        if (_check > 0) return;
        _check = .2;
        Draw();
    }

    /// <summary>Wipes along a line, <paramref name="r"/> units to each side. True = there was some. It is back in half a minute, from the edge inward.</summary>
    public bool Wipe(double x0, double y0, double x1, double y1, double r)
    {
        if (_at.Length == 0) return false;
        bool any = false;
        double dx = x1 - x0, dy = y1 - y0, len = dx * dx + dy * dy;
        int i0 = Math.Max(0, (int)((Math.Min(x0, x1) - r) / Block)), i1 = Math.Min(Columns - 1, (int)((Math.Max(x0, x1) + r) / Block));
        int j0 = Math.Max(0, (int)((Math.Min(y0, y1) - r) / Block)), j1 = Math.Min(Rows - 1, (int)((Math.Max(y0, y1) + r) / Block));
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                int k = j * Columns + i;
                if (_ice[k] <= 0) continue;
                double x = (i + .5) * Block - x0, y = (j + .5) * Block - y0, u = len > 0 ? M.Clamp((x * dx + y * dy) / len, 0, 1) : 0;
                double ex = x - u * dx, ey = y - u * dy;
                if (ex * ex + ey * ey > r * r) continue;
                _ice[k] = (float)-(5 + 24 * Math.Max(0, _at[k]));
                any = true;
            }
        if (any) Draw();
        return any;
    }

    static uint Ink(int r, int g, int b, float strength) => Ink(r, g, b, (int)strength);
    static uint Ink(int r, int g, int b, int a) => (uint)a << 24 | (uint)(r * a / 255) << 16 | (uint)(g * a / 255) << 8 | (uint)(b * a / 255);

    void Draw(bool force = false)
    {
        bool any = force;
        for (int k = 0; k < _ice.Length; k++)
        {
            byte step = (byte)Math.Round(Math.Clamp(_ice[k], 0, 1) * 3);
            if (step == _seen[k] && !force) continue;
            _seen[k] = step;
            // Cloudy, not like paint: every few blocks it lets a little more or less through.
            int col = k % Columns, row = k / Columns;
            float at = _at[k], ice = step * _thin[row] * (float)(.62 + .28 * SnowField.Wave(col / 5.0 + row / 9.0, 16) + .18 * SnowField.Wave(row / 4.0 - col / 11.0, 17));
            // Snow at the edge, then ice that becomes thinner, with loose crystals at the end of it.
            Pixels[k] = step == 0 || at > .74 && SnowField.Value(k, 15) < .42 ? 0
                : at < .4 ? Ink(255, 255, 255, 80 * ice) : at < .62 ? Ink(231, 241, 255, 72 * ice) : at < .82 ? Ink(200, 221, 248, 58 * ice) : Ink(190, 214, 246, 38 * ice);
            any = true;
        }
        if (any) Version++;
    }
}
