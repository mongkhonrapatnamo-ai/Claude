namespace CatPet.Engine;

/// <summary>How the snow is drawn: pixel blocks like the pixel cats, or soft and round.</summary>
public enum SnowStyle { Pixel, Soft }

/// <summary>What the snow on widgets (<see cref="SurfaceKind.Widget"/>: on a phone also the icons) looks like.</summary>
public enum SnowCaps
{
    /// <summary>It lies along the edge, as on a window.</summary>
    None,
    /// <summary>A thick cap that hangs down over the front.</summary>
    Front,
    /// <summary>A cap for a picture that comes behind the icons, such as a wallpaper: it shows above them and round their shoulders.</summary>
    Behind,
}

/// <summary>One falling flake, in world units. Draw it on top of everything, on a layer clicks go through.</summary>
public sealed class SnowFlake
{
    public double X { get; internal set; }
    public double Y { get; internal set; }
    /// <summary>Width, 2..7.</summary>
    public double Size { get; internal set; }
    /// <summary>0 = far away, small and slow; 2 = near.</summary>
    public int Layer { get; internal set; }
    /// <summary>A six-pointed crystal instead of a dot (about one in twelve).</summary>
    public bool Crystal { get; internal set; }
    /// <summary>0..1.</summary>
    public double Alpha { get; internal set; }
    internal double Fall, Phase, Sway, Fresh;
    /// <summary>It settles on window tops; the others pass in front of them.</summary>
    internal bool Settles;
}

/// <summary>
/// The snow lying on one surface: a depth for every few units along it. Cats and toys press trails into it, and new snow fills
/// them again. Draw it with <see cref="Sprites.Snow(SnowBank, double)"/>: first the snow on windows and widgets, then the furniture, bowl and toys, then
/// the snow on the ground (<see cref="IsGround"/>), then the cats.
/// </summary>
public sealed class SnowBank
{
    internal SnowBank(string id, SurfaceKind kind) { Id = id; Kind = kind; }

    /// <summary>The surface it lies on (<see cref="Surface.Id"/>, or "ground:N").</summary>
    public string Id { get; }
    public SurfaceKind Kind { get; }
    /// <summary>On the ground: draw it over the furniture, so that stands in the snow. Snow on windows goes behind the furniture.</summary>
    public bool IsGround => Kind == SurfaceKind.Ground;
    /// <summary>The left end of the surface, and its line.</summary>
    public double X { get; internal set; }
    public double Y { get; internal set; }
    public double Width { get; internal set; }
    /// <summary>Goes up when the picture changes.</summary>
    public int Version { get; internal set; }

    /// <summary>World units per column.</summary>
    internal double Step = 3;
    /// <summary>Usual depth.</summary>
    internal double Deep;
    /// <summary>The depth of each column now, and the depth it fills up to.</summary>
    internal float[] H = [], Goal = [];
    /// <summary>Seconds since it began, and for how many more the snow comes back quickly because the user has wiped some away.</summary>
    internal double Age, Wiped;
    internal SnowStyle Style;
    /// <summary>A cap: how far it hangs down below the line, whether it is seen from behind, and what makes each one look different.</summary>
    internal double Hang;
    internal bool Behind;
    internal int Salt;
    /// <summary>The surface's own edge when it is not level (<see cref="Surface.Edge"/>), and how far it lies below <see cref="Y"/> at the middle of each column.</summary>
    internal float[]? Edge, Fall;
    int _look;

    /// <summary>How deep the snow is at x (0 outside).</summary>
    public double DepthAt(double x)
    {
        int i = (int)Math.Floor((x - X) / Step);
        return i >= 0 && i < H.Length ? H[i] : 0;
    }

    /// <summary>The height of the surface at x, which is <see cref="Y"/> unless its edge is not level (<see cref="Surface.Edge"/>).</summary>
    public double LineAt(double x) => Y + FallAt(x);

    double FallAt(double x) => Fall is null ? 0 : Span.Run(Fall, X + Step / 2, X + (Fall.Length - .5) * Step, x);

    /// <summary>The deepest it is anywhere.</summary>
    public double MaxDepth => H.Length == 0 ? 0 : H.Max();

    /// <summary>Counts a new version when some column looks different.</summary>
    internal void Touch()
    {
        double q = Style == SnowStyle.Pixel ? Step : .4;
        int look = H.Length;
        foreach (float h in H) look = look * 31 + (int)Math.Round(h / q);
        if (look == _look) return;
        _look = look;
        Version++;
    }

    // ------------------------------------------------------------------ painting

    static uint Hex(string s) { var c = Rgb.Parse(s); return 0xFF000000u | (uint)c.R << 16 | (uint)c.G << 8 | (uint)c.B; }
    static readonly uint Rim = Hex("#a9c1e4"), Top = Hex("#ffffff"), Bright = Hex("#f3f8ff"), Mid = Hex("#e3edfb"), Low = Hex("#d2e0f5"), Foot = Hex("#bccfeb");

    static uint Hash(int x, int y) => ((uint)(x * 374761393 + y * 668265263) ^ 0x2545F491u) * 1274126177u >> 15;

    /// <summary>Top of the snow above the line, in world units, at a device column (soft look: smoothed between columns).</summary>
    double SoftTop(double wx)
    {
        double u = (wx - X) / Step - .5;
        int i = (int)Math.Floor(u);
        double At(int k) => k < 0 || k >= H.Length ? 0 : (H[k] * 2 + (k > 0 ? H[k - 1] : H[k]) + (k + 1 < H.Length ? H[k + 1] : H[k])) / 4;
        double f = u - i; f = f * f * (3 - 2 * f);
        return At(i) * (1 - f) + At(i + 1) * f;
    }

    /// <summary>How <see cref="Paint"/> treats the picture: all of the snow, only over what is there (the paws of a cat standing in it),
    /// or a hole where the snow is (furniture in front of a cat, drawn after the snow).</summary>
    internal enum Mode { All, Over, Hole }

    /// <summary>Paints the snow into a picture whose top left pixel is at the device pixel (left, top).</summary>
    internal void Paint(uint[] px, int w, int h, int left, int top, double ds, Mode mode)
    {
        bool onlyOver = mode != Mode.All;
        if (H.Length == 0) return;
        int level = M.Round(Y * ds) - top, line = level, bottom = level + (int)Math.Ceiling(Lowest * ds);      // the row just below the snow
        int x0 = Math.Max(0, (int)Math.Floor(X * ds) - left - 1), x1 = Math.Min(w - 1, (int)Math.Ceiling((X + Width) * ds) - left + 1);
        // Which row of snow blocks, counted from the ground, each row of the picture is in.
        int above = Math.Clamp(line - (int)Math.Ceiling((MaxDepth / Step + 2) * Step * ds), 0, h);
        var rowOf = Style == SnowStyle.Pixel ? new int[Math.Max(0, Math.Min(bottom, h) - above)] : [];
        for (int i = 0; i < rowOf.Length; i++) rowOf[i] = (int)Math.Floor((line - (above + i) - .5) / ds / Step);
        for (int x = x0; x <= x1; x++)
        {
            double wx = (left + x + .5) / ds;
            if (Style == SnowStyle.Pixel)
            {
                int col = (int)Math.Floor((wx - X) / Step);
                if (col < 0 || col >= H.Length) continue;
                int n = (int)Math.Round(H[col] / Step);
                if (n <= 0) continue;
                int nl = col > 0 ? (int)Math.Round(H[col - 1] / Step) : 0, nr = col + 1 < H.Length ? (int)Math.Round(H[col + 1] / Step) : 0, down = Down(col);
                for (int y = above + rowOf.Length - 1; y >= above; y--)
                {
                    int row = rowOf[y - above] + down, q = n - 1 - row;
                    if (row < 0) continue;
                    if (q < -1) break;
                    int k = y * w + x;
                    if (onlyOver && px[k] >> 24 < 40) continue;
                    if (mode == Mode.Hole) { px[k] = 0; continue; }
                    uint c;
                    if (q == -1) c = Rim;
                    else if (row == 0 && n > 1 && Hang == 0) c = Foot;
                    else if (q == 0) c = nl > n + 1 || nr > n + 1 ? Mid : Top;
                    else
                    {
                        uint z = Hash(col, row) % 29;
                        c = q == 1 ? Bright : q == 2 ? Mid : Low;
                        if (z == 0) c = Top; else if (z == 1) c = Foot;
                    }
                    px[k] = c;
                }
                continue;
            }
            double t = SoftTop(wx);
            if (t < .3) continue;
            if (Fall is not null) line = level + M.Round(FallAt(wx) * ds);
            double tops = line - t * ds;
            for (int y = Math.Max(0, (int)Math.Floor(tops)); y < line && y < h; y++)
            {
                int k = y * w + x;
                if (onlyOver && px[k] >> 24 < 40) continue;
                if (mode == Mode.Hole) { if (y >= tops) px[k] = 0; continue; }
                double cover = Math.Clamp(y + 1 - tops, 0, 1), d = Math.Clamp((y + .5 - tops) / ds, 0, 30);
                double g = Math.Clamp(d / 15, 0, 1);
                double r = M.Lerp(255, 205, g), gg = M.Lerp(255, 220, g), b = M.Lerp(255, 244, g);
                if (d < 1.1) { r = M.Lerp(214, 255, d / 1.1); gg = M.Lerp(227, 255, d / 1.1); b = 250; }   // a fine edge, so it shows on white too
                uint a = (uint)Math.Round(255 * cover), ia = 255 - a, o = px[k];
                uint Ch(double v, int sh) => Math.Min(255u, (uint)(v * cover) + ((o >> sh & 255) * ia + 127) / 255) << sh;
                px[k] = Math.Min(255u, a + ((o >> 24) * ia + 127) / 255) << 24 | Ch(r, 16) | Ch(gg, 8) | Ch(b, 0);
            }
        }
    }

    /// <summary>How far down the edge reaches where there is snow, and by how many blocks a column lies lower than the highest place.</summary>
    double Lowest
    {
        get
        {
            double most = 0;
            if (Fall is { } f) for (int i = 0; i < f.Length && i < H.Length; i++) if (H[i] >= .3) most = Math.Max(most, f[i] + Step / 2);
            return most;
        }
    }
    int Down(int col) => Fall is { } f && col < f.Length ? (int)Math.Round(f[col] / Step) : 0;

    /// <summary>How far the cap hangs down at wx: in soft lobes in front of an icon, straight behind one. Not where the snow is gone.</summary>
    double HangAt(double wx)
    {
        double u = wx - X, end = Math.Min(u, Width - u);
        if (Hang <= 0 || end <= 0 || H.Length == 0) return 0;
        int i = Math.Clamp((int)(u / Step), 0, H.Length - 1);
        // Soft snow has no steps between its columns.
        double have = Style == SnowStyle.Pixel ? H[i] : SoftTop(wx);
        double e = Math.Min(1, end / (Behind ? 7 : 11)), lobe = Behind ? 1 : .3 + .7 * SnowField.Wave(u / 12, Salt + 17);
        // Down a slope it is the snow above that hangs over; there is little of it left there.
        if (Fall is not null) lobe *= M.Clamp(have / Math.Max(1, Deep * .6), 0, 1);
        return Hang * Math.Sqrt(1 - (1 - e) * (1 - e)) * lobe * M.Clamp(have / Math.Max(1, Goal[i] * .5), 0, 1);
    }

    static readonly Rgb SoftShade = Rgb.Parse("#bccdea"), Gloom = Rgb.Parse("#46598c");

    /// <summary>The part of a cap below the line, in a picture whose row <paramref name="line"/> is the first one below it.</summary>
    void PaintHang(uint[] px, int w, int h, int left, int line, double ds)
    {
        int level = line;
        for (int x = 0; x < w; x++)
        {
            double wx = (left + x + .5) / ds;
            if (Style == SnowStyle.Pixel)
            {
                int col = (int)Math.Floor((wx - X) / Step);
                if (col < 0 || col >= H.Length || Math.Round(H[col] / Step) < 1) continue;
                int k = (int)Math.Round(HangAt(X + (col + .5) * Step) / Step), down = Down(col);
                for (int y = line; y < h; y++)
                {
                    int row = (int)((y - line + .5) / ds / Step) - down;
                    if (row < 0) continue;
                    if (row > k) break;
                    px[y * w + x] = row == k ? Rim : row == k - 1 ? Foot : Hash(col, row + 40) % 7 == 0 ? Mid : Low;
                }
                continue;
            }
            double hang = HangAt(wx), t = SoftTop(wx);
            if (t < .3) continue;
            if (Fall is not null) line = level + M.Round(FallAt(wx) * ds);
            double end = line + hang * ds;
            for (int y = line; y < h; y++)
            {
                double cover = Math.Clamp(end - y, 0, 1), below = (y + .5 - end) / ds;
                if (cover <= 0 && (Behind || below > 3)) break;
                uint c = 0;
                // A little shade on the icon below it.
                if (!Behind && hang > 1 && below > -1) c = Px.Over(c, Gloom, .2 * Math.Clamp(1 - below / 3, 0, 1) * Math.Clamp((hang - 1) / 2.5, 0, 1));
                if (cover > 0)
                {
                    double g = Math.Clamp((t + (y + .5 - line) / ds) / 15, 0, 1), rim = Math.Clamp(1 + below / 2.4, 0, 1);
                    var snow = new Rgb((int)M.Lerp(255, 205, g), (int)M.Lerp(255, 220, g), (int)M.Lerp(255, 244, g));
                    c = Px.Over(c, new Rgb((int)M.Lerp(snow.R, SoftShade.R, rim), (int)M.Lerp(snow.G, SoftShade.G, rim), (int)M.Lerp(snow.B, SoftShade.B, rim)), cover);
                }
                px[y * w + x] = c;
            }
        }
    }

    /// <summary>
    /// Clears what lies below the line wherever there is snow: the bottom outline of paws and furniture would show under it.
    /// </summary>
    internal void CutBelow(uint[] px, int w, int h, int left, int top, double ds)
    {
        for (int x = 0; x < w; x++)
            if (DepthAt((left + x + .5) / ds) > Step * .5)
                for (int y = Math.Clamp(M.Round(LineAt((left + x + .5) / ds) * ds) - top, 0, h); y < h; y++) px[y * w + x] = 0;
    }

    Sprite? _sprite;
    (int Version, double Ds, double From, double Width, SnowStyle Style, double Frac, double Hang) _drawn;

    /// <summary>The picture of the snow, or only of the part between two places of the world (a little more, so that it can be used again when they move).</summary>
    internal Sprite Sprite(double ds, double x0 = double.MinValue, double x1 = double.MaxValue)
    {
        const double block = 96;
        double a = x0 <= X ? 0 : Math.Min(Math.Floor((x0 - X) / block) * block, Width), b = x1 >= X + Width ? Width : Math.Max(a, Math.Min(Width, Math.Ceiling((x1 - X) / block) * block));
        int first = M.Round((X + a) * ds);
        int room = (int)Math.Ceiling((Deep * 1.7 + 4 * Step) * ds), w = (int)Math.Ceiling((b - a) * ds) + 2;
        int h = room + (Hang > 0 ? (int)Math.Ceiling((Hang + 2 * Step + 4) * ds) : 0) + (Fall is null ? 0 : (int)Math.Ceiling((Fall.Max() + Step) * ds));
        double frac = X * ds - M.Round(X * ds);
        var now = (Version, ds, a, Width, Style, Math.Round(frac, 3), Behind ? -Hang : Hang);
        if (_sprite is { } old && old.Width == w && old.Height == h && now == _drawn) return old;
        var px = _sprite is { } o && o.Pixels.Length == w * h ? o.Pixels : new uint[w * h];
        Array.Clear(px);
        // One column of margin; the bottom row is the row just above the line.
        Paint(px, w, h, first - 1, M.Round(Y * ds) - room, ds, Mode.All);
        if (Hang > 0) PaintHang(px, w, h, first - 1, room, ds);
        _drawn = now;
        return _sprite = new Sprite { Pixels = px, Width = w, Height = h, AnchorX = 1 + M.Round(X * ds) - first, AnchorY = room };
    }
}

/// <summary>
/// Snow on the desktop (<see cref="CatWorld.Snow"/>): flakes fall, snow settles on the ground and on window tops, and cats wade
/// through it, leaving trails that fill again. Turned off, the flakes fade in a second and the banks melt in about ten (on a phone,
/// where one goes to look whether it is gone, in two).
/// </summary>
public sealed class SnowField
{
    readonly CatWorld _w;
    readonly List<SnowFlake> _flakes = [];
    readonly Dictionary<string, SnowBank> _banks = [];
    bool _on, _lay;
    int _amount = Usual;
    double _depth = 1, _check;
    SnowStyle _style;

    internal SnowField(CatWorld world) => _w = world;

    /// <summary>Lets it snow, or stop.</summary>
    public bool On { get => _on; set { _on = value; _lay &= value; if (!value) _stored.Clear(); } }

    /// <summary>
    /// Has the snow lie there from the next step on, as after a long snowfall, instead of growing. For a program that starts with the
    /// snow already switched on.
    /// </summary>
    public void Lay() { if (_on) { _lay = true; Level = 1; } }

    /// <summary>The <see cref="Amount"/> of the Christmas clip.</summary>
    public const int Usual = 230;
    /// <summary>With <see cref="Amount"/> flakes on so many square units it looks as thick as in the clip.</summary>
    const double Area = 576000;
    const int MostFlakes = 2000;

    /// <summary>
    /// How thickly it falls, 50..400: at the usual 230 there is a flake for every 50 × 50 units, on a screen of any size (about 800 on
    /// 1920 × 1080). <see cref="Flakes"/> never holds more than 2000.
    /// </summary>
    public int Amount { get => _amount; set => _amount = Math.Clamp(value, 50, 400); }

    /// <summary>How deep the snow gets, 0.3..1.6 (1 = 18 units on the ground, 10 on windows).</summary>
    public double Depth
    {
        get => _depth;
        set { _depth = double.IsFinite(value) ? M.Clamp(value, .3, 1.6) : 1; foreach (var b in Everywhere) Shape(b); }
    }

    /// <summary>Pixel blocks (for the pixel cats) or a soft look.</summary>
    public SnowStyle Style { get => _style; set { if (_style == value) return; _style = value; foreach (var b in Everywhere) { b.Style = value; b.Version++; } } }

    /// <summary>How much higher the snow lies in the two corners of the ground, blown together there (world units, 0 = no drifts).</summary>
    public double Drifts { get => _drifts; set { _drifts = M.Clamp(value, 0, 120); foreach (var b in Everywhere) Shape(b); } }
    double _drifts;

    /// <summary>How the snow on widgets and icons is drawn. Caps are as thick as suits the width of the icon, whatever size the cats have.</summary>
    public SnowCaps Caps { get => _caps; set { if (_caps == value) return; _caps = value; foreach (var b in Everywhere) { Shape(b); b.Version++; } } }
    SnowCaps _caps;

    /// <summary>
    /// A surface that appears has its snow already, and one that goes takes it along, without powder: for a phone, whose icons come and go
    /// with the home screen.
    /// </summary>
    public bool Settled { get; set; }

    /// <summary>Whether it settles on windows, widgets, the dock and the island too, not only on the ground.</summary>
    public bool OnWindows { get; set; } = true;

    // ------------------------------------------------------------------ a moving view, and putting it away

    bool _noBanks, _noFlakes;
    readonly Dictionary<string, SnowBank> _stored = [];

    /// <summary>The snow that lies about, and what is put away for now.</summary>
    IEnumerable<SnowBank> Everywhere => _banks.Values.Concat(_stored.Values);

    /// <summary>The snow that lies about or falls is put away for a while (<see cref="CatWorld.PackAway"/>) and comes back with its trails.</summary>
    internal void PutAway(bool banks, bool flakes)
    {
        if (banks && !_noBanks)
        {
            foreach (var (id, b) in _banks) _stored[id] = b;
            _banks.Clear();
        }
        else if (!banks && _noBanks)
        {
            foreach (var (id, b) in _stored) _banks.TryAdd(id, b);
            _stored.Clear();
        }
        _noBanks = banks;
        if (flakes) _flakes.Clear();
        _noFlakes = flakes;
    }

    /// <summary>The view has moved over the world by this much. Flakes far away move less than the ground: they come along with the view a little.</summary>
    internal void Pan(double dx) { foreach (var f in _flakes) f.X += dx * f.Layer switch { 0 => .55, 1 => .3, _ => .08 }; }

    /// <summary>How heavily it is falling right now, 0..1.</summary>
    public double Level { get; private set; }

    public IReadOnlyList<SnowFlake> Flakes => _flakes;

    /// <summary>The snow lying about, one bank per surface.</summary>
    public IReadOnlyCollection<SnowBank> Banks => _banks.Values;

    /// <summary>True while flakes fall, or snow is growing or melting.</summary>
    public bool IsMoving => _flakes.Count > 0 || (_banks.Count > 0 && !_on);

    double DeepOn(SurfaceKind k) => _w.Scale * _depth * k switch { SurfaceKind.Ground => 18, SurfaceKind.Window => 10, SurfaceKind.Island => 6, _ => 9 };

    // ------------------------------------------------------------------ banks

    /// <summary>Seconds in which new snow reaches its depth.</summary>
    const double Quick = 13;

    internal static double Value(int i, int salt) => ((uint)(i * 374761393 + salt * 668265263) * 1274126177u >> 12 & 1023) / 1023.0;

    internal static double Wave(double x, int salt)
    {
        int i = (int)Math.Floor(x);
        double f = x - i; f = f * f * (3 - 2 * f);
        return Value(i, salt) * (1 - f) + Value(i + 1, salt) * f;
    }

    /// <summary>The wavy outline a bank fills up to; it thins out at the ends of windows.</summary>
    void Shape(SnowBank b)
    {
        b.Step = 3 * _w.Scale;
        bool cap = _caps != SnowCaps.None && b.Kind == SurfaceKind.Widget;
        b.Deep = cap ? M.Clamp(7 + b.Width * .05, 8, 18) * _depth : DeepOn(b.Kind);
        b.Behind = cap && _caps == SnowCaps.Behind;
        b.Hang = !cap ? 0 : b.Behind ? 14 : M.Clamp(4.4 + b.Width * .02, 5, 9);
        b.Style = _style;
        int n = Math.Max(1, (int)Math.Floor(b.Width / b.Step)), had = b.H.Length;
        if (had != n) Array.Resize(ref b.H, n);
        b.Goal = new float[n];
        b.Fall = b.Edge is not { } edge || n < 2 ? null : [.. Enumerable.Range(0, n).Select(i => (float)Span.Run(edge, 0, b.Width, (i + .5) * b.Step))];
        for (int i = 0; i < n; i++)
        {
            double x = i * 3 + (b.IsGround ? b.X / _w.Scale : 0), v = b.Deep * (.72 + .36 * Wave(x / 52, 3 + b.Salt) + .16 * (Wave(x / 15, 8 + b.Salt) - .5));
            if (b.Kind != SurfaceKind.Ground)
            {
                double end = (Math.Min(i, n - 1 - i) + .6) * 3 / 12;
                if (end < 1) v *= Math.Sqrt(end);
                if (b.Fall is { } fall) v *= Clings(fall, i, b.Step);
            }
            else if (_drifts > 0) v += _drifts * Math.Exp(-Math.Min(i, n - 1 - i) * 3 / 17.0) * (.8 + .4 * Wave(x / 9, 6));
            b.Goal[i] = (float)v;
            // A screen that became wider (a phone that is turned): it has snowed there too.
            if (had > 0 && i >= had && b.IsGround && b.Age >= Quick) b.H[i] = b.Goal[i];
        }
    }

    /// <summary>What part of the snow stays on the edge where it slopes: nearly all up to about 25°, next to nothing beyond 60°.</summary>
    static double Clings(float[] fall, int i, double step)
    {
        int a = Math.Max(0, i - 1), z = Math.Min(fall.Length - 1, i + 1);
        double slope = Math.Abs(fall[z] - fall[a]) / ((z - a) * step), k = slope / 1.05;
        return slope > 2.2 ? 0 : 1 / (1 + k * k * k * k);
    }

    internal void Step(double dt)
    {
        if (!_on && Level <= 0 && _banks.Count == 0) return;
        Level = _on ? Math.Min(1, Level + dt / 1.6) : Math.Max(0, Level - dt);
        if (!_noBanks) StepBanks(dt);
        if (_lay && _banks.Count > 0)
        {
            foreach (var b in _banks.Values) { Array.Copy(b.Goal, b.H, b.H.Length); b.Age = Quick; }
            _lay = false;
        }
        foreach (var c in _w.Cats) StepCat(c, dt);
        foreach (var t in _w.Toys) PressToy(t);
        Sweep(dt);
        StepFlakes(dt);
        // Several small changes a second are enough for the picture.
        _check -= dt;
        if (_check > 0) return;
        _check = 1 / 30.0;
        foreach (var b in _banks.Values) b.Touch();
    }

    void StepBanks(double dt)
    {
        var here = new HashSet<string>();
        if (_on)
            foreach (var s in _w.Surfs)
            {
                if (s.Decor is not null || (!s.IsGround && !OnWindows)) continue;
                here.Add(s.Id);
                if (!_banks.TryGetValue(s.Id, out var b))
                {
                    b = new SnowBank(s.Id, s.Kind) { X = s.LineX0, Y = s.Crest, Width = s.LineX1 - s.LineX0, Edge = s.Edge };
                    if (_caps != SnowCaps.None && s.Kind == SurfaceKind.Widget) foreach (char ch in s.Id) b.Salt = (b.Salt * 31 + ch) % 9973;
                    Shape(b);
                    if (_w.ReducedMotion || (Settled && !s.IsGround)) { Array.Copy(b.Goal, b.H, b.H.Length); b.Age = Quick; }
                    _banks[s.Id] = b;
                }
            }
        foreach (var b in _banks.Values.ToArray())
        {
            if (_w.FindSpan(b.Id) is not { } s || (!OnWindows && !s.IsGround))
            {
                // The window closed: its snow comes down as powder.
                if (!Settled) Spill(b, 1);
                _banks.Remove(b.Id);
                continue;
            }
            double dx = s.LineX0 - b.X, dy = s.Crest - b.Y, width = s.LineX1 - s.LineX0;
            bool resized = Math.Abs(width - b.Width) > .5 || Math.Abs(b.Step - 3 * _w.Scale) > 1e-9;
            if (!s.IsGround && Math.Abs(dx) + Math.Abs(dy) > 14 && b.MaxDepth > 3)
            {
                // Shaken off by a window that is dragged quickly.
                Spill(b, .35);
                for (int i = 0; i < b.H.Length; i++) b.H[i] *= .72f;
            }
            if (s.IsGround && b.H.Length > 0 && (resized || Math.Abs(dx) > .5))
            {
                // The floor begins somewhere else or is longer now: the trails stay where they are, and where it is new it has snowed too.
                var (h0, x0, step0) = (b.H, b.X, b.Step);
                b.X = s.EdgeX0; b.Width = s.Width; b.H = [];
                Shape(b);
                for (int i = 0; i < b.H.Length; i++)
                {
                    int j = (int)Math.Floor((b.X + (i + .5) * b.Step - x0) / step0);
                    b.H[i] = j >= 0 && j < h0.Length ? h0[j] : b.Age >= Quick ? b.Goal[i] : 0;
                }
                b.Version++;
                resized = false;
            }
            b.X = s.LineX0; b.Y = s.Crest; b.Width = width;
            if (!ReferenceEquals(b.Edge, s.Edge))
            {
                // It has another shape now.
                b.Edge = s.Edge; b.Version++;
                Shape(b);
                if (Settled) Array.Copy(b.Goal, b.H, b.H.Length);
            }
            else if (resized) Shape(b);
            b.Age += dt; b.Wiped -= dt;
            if (_on)
            {
                // Quickly at first, so that one sees at once that it has been switched on; later a trail takes about a minute to fill.
                double r = b.Deep * dt * (b.Age < Quick ? 1 / 9.0 : b.Wiped > 0 ? 1 / 20.0 : 1 / 46.0) * Math.Max(.3, Level);
                for (int i = 0; i < b.H.Length; i++)
                {
                    float h = b.H[i], g = b.Goal[i];
                    if (h < g) b.H[i] = Math.Min(g, h + (float)(r * (.55 + .9 * Value(i, 21))));
                    else if (h > g) b.H[i] = Math.Max(g, h - (float)(dt * 1.2));
                }
            }
            else
            {
                double r = b.Deep * dt / (Settled ? 2 : 10);
                bool any = false;
                for (int i = 0; i < b.H.Length; i++)
                {
                    b.H[i] = Math.Max(0, b.H[i] - (float)(r * (.7 + .7 * Value(i, 5))));
                    any |= b.H[i] > 0;
                }
                if (!any) _banks.Remove(b.Id);
            }
        }
    }

    /// <summary>
    /// Snow that is <see cref="Settled"/> goes with its surface at once, and none is shaken off: on a phone all icons move when a page is turned.
    /// </summary>
    internal void Carry()
    {
        if (!Settled) return;
        foreach (var b in _banks.Values)
            if (!b.IsGround && _w.FindSpan(b.Id) is { } s && Math.Abs(s.LineX1 - s.LineX0 - b.Width) < .5) { b.X = s.LineX0; b.Y = s.Crest; }
    }

    void Spill(SnowBank b, double part)
    {
        if (_w.ReducedMotion || b.MaxDepth < 1.5) return;
        int n = (int)Math.Min(26, b.Width / 22 * part + 2);
        for (int i = 0; i < n; i++)
        {
            double x = b.X + _w.Rng.NextDouble() * b.Width;
            _w.Flurry(x, b.LineAt(x) - 2, 1, 0, 20, .9);
        }
    }

    /// <summary>The bank a cat stands in: that of its surface, or for a cat in the air one its paws are passing through.</summary>
    SnowBank? BankOf(Cat c)
    {
        if (_banks.Count == 0 || c.Wall is not null) return null;
        if (!c.IsAirborne && c.State != CatState.Held) return _banks.GetValueOrDefault(_w.SurfOf(c).Id);
        SnowBank? best = null;
        foreach (var b in _banks.Values)
            if (c.X >= b.X && c.X <= b.X + b.Width && b.LineAt(c.X) is var line && c.Y <= line + 1 && c.Y > line - b.Deep * 1.4 && (best is null || b.Y < best.Y)) best = b;
        return best;
    }

    /// <summary>Lowers the snow between x0 and x1 toward a share of its usual depth.</summary>
    static void Press(SnowBank b, double x0, double x1, double keep, double most)
    {
        int i0 = Math.Max(0, (int)Math.Floor((x0 - b.X) / b.Step)), i1 = Math.Min(b.H.Length - 1, (int)Math.Floor((x1 - b.X) / b.Step));
        double mid = (x0 + x1) / 2, half = Math.Max(1, (x1 - x0) / 2);
        for (int i = i0; i <= i1; i++)
        {
            double u = Math.Abs(b.X + (i + .5) * b.Step - mid) / half;      // a trough with rounded sides
            double to = b.Goal[i] * M.Lerp(keep, Math.Min(1, keep + .35), Math.Max(0, u - .7) / .3);
            if (b.H[i] > to) b.H[i] = (float)Math.Max(to, b.H[i] - most);
        }
    }

    static void Heap(SnowBank b, double x0, double x1, double add, double over)
    {
        int i0 = Math.Max(0, (int)Math.Floor((x0 - b.X) / b.Step)), i1 = Math.Min(b.H.Length - 1, (int)Math.Floor((x1 - b.X) / b.Step));
        for (int i = i0; i <= i1; i++) b.H[i] = (float)Math.Min(Math.Max(b.H[i], b.Goal[i] + over), b.H[i] + add);
    }

    /// <summary>
    /// The user wipes the snow away between x0 and x1; where the edge is not level, only the snow at the heights y0 to y1. Returns how much
    /// there was (square units).
    /// </summary>
    internal double Take(SnowBank b, double x0, double x1, double y0 = double.MinValue, double y1 = double.MaxValue)
    {
        int i0 = Math.Max(0, (int)Math.Floor((x0 - b.X) / b.Step)), i1 = Math.Min(b.H.Length - 1, (int)Math.Floor((x1 - b.X) / b.Step));
        double sum = 0;
        for (int i = i0; i <= i1; i++)
        {
            float to = (float)(b.Deep * .08 * Value(i, 9));
            if (b.H[i] <= to || (b.Fall is { } f && (y1 < b.Y + f[i] - b.Deep || y0 > b.Y + f[i] + b.Hang))) continue;
            sum += (b.H[i] - to) * b.Step;
            b.H[i] = to;
        }
        if (sum > 0) b.Wiped = 45;
        return sum;
    }

    /// <summary>
    /// A finger or a hand goes along here and takes the snow with it that it touches, wherever that lies. True = there was some. For a
    /// host that is only told about touches that belong to something else, such as a wallpaper.
    /// </summary>
    public bool Brush(double x0, double y0, double x1, double y1, double r = 9)
    {
        if (!_on) return false;
        bool any = false;
        double lo = Math.Min(x0, x1) - r, hi = Math.Max(x0, x1) + r, a = Math.Min(y0, y1) - r, z = Math.Max(y0, y1) + r;
        foreach (var b in _banks.Values)
        {
            if (hi < b.X || lo > b.X + b.Width || z < b.Y - b.Deep || a > b.Y + b.Hang + (b.Fall is { } f ? f.Max() : 0)) continue;
            double took = Take(b, lo, hi, a, z), at = M.Clamp((x0 + x1) / 2, b.X, b.X + b.Width);
            if (took < 4) continue;
            any = true;
            _w.Flurry(at, b.LineAt(at) - 4, (int)M.Clamp(took / 40, 1, 6), Math.Sign(x1 - x0) * 55, 70, .9);
        }
        return any;
    }

    /// <summary>A broken snowball stays lying there as a small heap.</summary>
    internal void Scatter(double x, double y, double r)
    {
        foreach (var b in _banks.Values)
            if (Math.Abs(b.LineAt(x) - y) < 24 && x > b.X && x < b.X + b.Width) { Heap(b, x - r * 1.3, x + r * 1.3, r * .5, 6 * _w.Scale); return; }
    }

    /// <summary>One sees its breath: now and then while it rests, quickly while it runs and for a while after.</summary>
    void Breathe(Cat c, double dt)
    {
        c.Panting = Math.Clamp(c.Panting + (c.Moving > 120 || c.IsAirborne ? dt / 2.5 : -dt / 7), 0, 1);
        if (Level < .3 || _w.ReducedMotion || (c.BreathT -= dt) > 0) return;
        c.BreathT = (3.6 - 2.7 * c.Panting) * (.8 + .5 * Value((int)(_w.Time * 7), 77 + c.Id));
        if (c.IsHidden || c.Wall is not null || c.Sunk > 0 || c.State is CatState.Eat or CatState.Groom or CatState.Held or CatState.Snow) return;
        _w.Breath(c, c.State == CatState.Sleep ? .6 : 1);
    }

    void StepCat(Cat c, double dt)
    {
        bool rests = !c.IsAirborne && c.Moving <= 0 && c.State is CatState.Sit or CatState.Loaf or CatState.Sleep or CatState.Idle or CatState.Knead;
        if (c.SnowStay > 0) c.SnowStay -= dt;
        else if (rests && Level > .5 && !(_noBanks && _noFlakes) && !_w.ReducedMotion && c.InBox is not { Kind: DecorKind.Gift }) c.SnowOn = Math.Min(1, c.SnowOn + dt / 34);
        else if (c.SnowOn > 0 && (c.IsAirborne || c.Moving > 0 || !_on || c.State is CatState.Held or CatState.Pet or CatState.Stretch or CatState.Groom))
        {
            if (c.SnowOn > .3)
            {
                // Shakes it off.
                var box = c.BoxOrGuess;
                _w.Flurry((box.X0 + box.X1) / 2, box.Y0 + 14, (int)(c.SnowOn * 9), 0, 55, .8);
            }
            c.SnowOn = 0;
        }
        Breathe(c, dt);
        if (c.Sunk > 0) c.Sunk = Math.Max(0, c.Sunk - dt * 60);
        if (c.IsAirborne || c.Wall is not null || c.InBox is not null || c.State == CatState.Held || BankOf(c) is not { } b) return;

        double half = c.Half * .66, line = b.LineAt(c.X);
        bool lying = c.State is CatState.Loaf or CatState.Sleep;
        Press(b, c.X - half, c.X + half, lying ? .34 : .5, dt * 110);
        if (c.Moving <= 0) return;
        // A little wave in front, paw prints behind, and powder from the paws.
        double front = c.X + c.Facing * (half + 3);
        Heap(b, Math.Min(front, front + c.Facing * 9), Math.Max(front, front + c.Facing * 9), dt * 26, 3.5 * _w.Scale);
        double stride = c.K * (c.Runs ? 11 : 6.5);
        if (Math.Abs(c.Odo - c.PrintAt) < stride) return;
        c.PrintAt = c.Odo;
        double px = c.X - c.Facing * half * .55;
        Press(b, px - 2.5, px + 2.5, .2, 99);
        if (b.DepthAt(front) > 5)
            _w.Flurry(c.X + c.Facing * half * .7, line - b.DepthAt(front) * .6, c.Runs ? 3 : 1, -c.Facing * (c.Runs ? 60 : 22), c.Runs ? 95 : 48, .75);
    }

    /// <summary>The food bowl and a bed are too low to be seen in deep snow. Somebody has swept it away there.</summary>
    void Sweep(double dt)
    {
        if (_w.Bowl is { } bowl && _banks.TryGetValue(bowl.SpanId, out var at)) Press(at, bowl.X - 34, bowl.X + 34, .12, dt * 60);
        foreach (var d in _w.Furniture)
            if (d.Kind == DecorKind.Bed && _banks.TryGetValue(_w.GroundAt(d.X).Id, out var b) && Math.Abs(b.Y - d.Y) < 1)
                Press(b, d.X - d.Width * .5 - 7, d.X + d.Width * .5 + 7, .2, dt * 60);
    }

    void PressToy(Toy t)
    {
        if (t.IsHeld || t.On is not { } on || !_banks.TryGetValue(on.Id, out var b)) return;
        if (t.Kind == ToyKind.Snowball && Math.Abs(t.Vx) > 12) { _w.Rolled(t, Take(b, t.X - t.R * .4, t.X + t.R * .4) * .6); return; }
        double before = b.DepthAt(t.X);
        Press(b, t.X - t.R * 1.1, t.X + t.R * 1.1, .3, 99);
        if (Math.Abs(t.Vx) > 90 && before > 7 && _w.Rng.NextDouble() < .35) _w.Flurry(t.X, b.LineAt(t.X) - 6, 1, Math.Sign(t.Vx) * 20, 50, .6);
    }

    /// <summary>A cat lands in the snow: a crater with a rim, and powder all round.</summary>
    internal void Land(Cat c, Span s, double speed)
    {
        if (!_banks.TryGetValue(s.Id, out var b)) return;
        double deep = b.DepthAt(c.X), half = c.Half * .8, line = b.LineAt(c.X);
        Press(b, c.X - half, c.X + half, .3, 99);
        Heap(b, c.X - half - 9, c.X - half, 4, 5 * _w.Scale);
        Heap(b, c.X + half, c.X + half + 9, 4, 5 * _w.Scale);
        if (deep < 4) return;
        int n = (int)Math.Clamp(speed / 70, 3, 12);
        _w.Flurry(c.X - half * .7, line - deep * .5, n / 2, -34, 95, 1);
        _w.Flurry(c.X + half * .7, line - deep * .5, n - n / 2, 34, 95, 1);
    }

    /// <summary>A leap ends head first: the cat sinks in, and comes up again.</summary>
    internal void Dived(Cat c)
    {
        if (_banks.GetValueOrDefault(_w.SurfOf(c).Id) is not { } b || b.DepthAt(c.X) <= 0) return;
        c.Sunk = 13 * c.K / 3;
        _w.Flurry(c.X + c.Facing * c.Half * .5, b.LineAt(c.X) - 10, 8, c.Facing * 16, 120, 1.1);
    }

    /// <summary>Deep snow slows a cat down (1 = not at all); its own trail does not.</summary>
    internal double Drag(Cat c, Span s) =>
        _banks.Count > 0 && _banks.TryGetValue(s.Id, out var b) ? 1 - .3 * Math.Min(1, b.DepthAt(c.X + c.Facing * c.Half) / 18) : 1;

    /// <summary>Whether there is enough snow around a cat to play in.</summary>
    internal bool Playable(Cat c) =>
        _on && Level > .5 && !_w.ReducedMotion && _banks.TryGetValue(_w.SurfOf(c).Id, out var b) && b.Width > 160 && b.DepthAt(c.X + c.Facing * c.Half * 1.2) > b.Deep * .35;

    /// <summary>Digs at a point in front of a cat: the snow there goes down and flies up behind it.</summary>
    internal void Dig(Cat c)
    {
        if (_banks.GetValueOrDefault(_w.SurfOf(c).Id) is not { } b) return;
        double x = c.X + c.Facing * c.Half * .9;
        bool any = b.DepthAt(x) > 3;
        Press(b, x - 11, x + 11, .1, 5);
        Heap(b, Math.Min(x - c.Facing * 26, x - c.Facing * 14), Math.Max(x - c.Facing * 26, x - c.Facing * 14), 1.4, 7 * _w.Scale);
        if (any) _w.Flurry(x - c.Facing * 4, b.LineAt(x) - 8, 3, -c.Facing * 65, 115, .9);
    }

    /// <summary>Takes the flake nearest to a point out of the air. False = none within reach.</summary>
    internal bool Catch(double x, double y, double reach)
    {
        SnowFlake? best = null;
        double bd = reach * reach;
        foreach (var f in _flakes)
        {
            double d = (f.X - x) * (f.X - x) + (f.Y - y) * (f.Y - y);
            if (d < bd) { bd = d; best = f; }
        }
        if (best is null) return false;
        Respawn(best);
        return true;
    }

    // ------------------------------------------------------------------ on the cats

    /// <summary>
    /// Finishes a cat's picture for the snow: covers its paws where it stands in it, and puts what has settled on its back and head.
    /// </summary>
    internal void Cover(Cat c, CatFrame f)
    {
        if (c.SnowOn > .12) { f.Touch(); if (f.Smooth) SettleSoft(c, f); else Settle(c, f); }
        if (BankOf(c) is not { } b) return;
        f.Touch();
        b.Paint(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop, f.DeviceScale, SnowBank.Mode.Over);
        if (!c.IsAirborne) b.CutBelow(f.Pixels, f.Width, f.Height, f.DeviceLeft, f.DeviceTop, f.DeviceScale);
        if (c.Sunk <= 0) return;
        // Sunk in: nothing of it shows below the floor.
        int from = Math.Clamp(M.Round(b.LineAt(c.X) * f.DeviceScale) - f.DeviceTop, 0, f.Height) * f.Width;
        Array.Clear(f.Pixels, from, f.Pixels.Length - from);
    }

    /// <summary>
    /// Fits a picture of furniture into the snow it stands in. For the part drawn in front of a cat (after the snow) the snow is cut
    /// out, so the snow in front of the furniture stays in view.
    /// </summary>
    internal void Fit(Decor d, Sprite s, double ds, bool front)
    {
        if (_banks.GetValueOrDefault(_w.GroundAt(d.X).Id) is not { } b) return;
        var (x, y) = s.DevicePosition(d.X, d.Y, ds);
        if (front) b.Paint(s.Pixels, s.Width, s.Height, x, y, ds, SnowBank.Mode.Hole);
        b.CutBelow(s.Pixels, s.Width, s.Height, x, y, ds);
    }

    static void Settle(Cat c, CatFrame f)
    {
        var (x0, y0, x1, y1) = f.Content;
        if (x1 < x0) return;
        double unit = Math.Max(1, c.DrawnK * f.DeviceScale);          // one art pixel on the screen
        int cols = (int)Math.Ceiling((x1 - x0 + 1) / unit);
        var top = new int[cols];
        for (int i = 0; i < cols; i++)
        {
            int x = Math.Min(x1, x0 + (int)((i + .5) * unit)), y = y0;
            while (y <= y1 && f.Pixels[y * f.Width + x] >> 24 < 200) y++;
            // Whiskers and ear tips are too thin to hold any.
            int run = 0;
            while (y + run <= y1 && run < unit * 5 && f.Pixels[(y + run) * f.Width + x] >> 24 >= 200) run++;
            top[i] = y > y1 || run < unit * 5 ? -1 : y;
        }
        for (int i = 1; i < cols - 1; i++)
        {
            if (top[i] < 0 || top[i - 1] < 0 || top[i + 1] < 0) continue;
            if (Math.Abs(top[i] - top[i - 1]) > unit * 1.6 || Math.Abs(top[i] - top[i + 1]) > unit * 1.6) continue;
            double n = c.SnowOn * 2.7 - 1.3 * Value(i, 40 + c.Id);
            int thick = (int)Math.Round(n);
            if (thick <= 0) continue;
            int a = Math.Max(0, (int)Math.Round(top[i] - unit * .6)), b = (int)Math.Round(top[i] + thick * unit);
            for (int y = a; y < b && y <= y1; y++)
                for (int x = x0 + (int)(i * unit); x < x0 + (int)((i + 1) * unit) && x < f.Width; x++)
                    f.Pixels[y * f.Width + x] = y >= b - unit * .6 && thick > 1 ? 0xFFDCE8F9u : 0xFFFFFFFFu;
        }
    }

    /// <summary>The same on a smoothly drawn cat: a soft cushion instead of steps.</summary>
    static void SettleSoft(Cat c, CatFrame f)
    {
        var (x0, y0, x1, y1) = f.Content;
        if (x1 < x0) return;
        double unit = Math.Max(1, c.DrawnK * f.DeviceScale);
        int n = x1 - x0 + 1, deep = (int)(unit * 5), r = Math.Max(1, (int)Math.Round(unit));
        var top = new double[n];
        for (int i = 0; i < n; i++)
        {
            int x = x0 + i, y = y0, run = 0;
            while (y <= y1 && f.Pixels[y * f.Width + x] >> 24 < 128) y++;
            while (y + run <= y1 && run < deep && f.Pixels[(y + run) * f.Width + x] >> 24 >= 128) run++;
            top[i] = y > y1 || run < deep ? -1 : y;
        }
        // It lies where the back is not too steep, thinner towards the ends of such a stretch.
        var thick = new double[n];
        bool Flat(int i) => i >= r && i < n - r && top[i] >= 0 && top[i - r] >= 0 && top[i + r] >= 0
            && Math.Abs(top[i] - top[i - r]) < unit * 1.5 && Math.Abs(top[i] - top[i + r]) < unit * 1.5;
        for (int i = 0, from = 0; i < n; i++)
        {
            if (!Flat(i)) { from = i + 1; continue; }
            int to = i;
            while (to + 1 < n && Flat(to + 1)) to++;
            for (; i <= to; i++)
                thick[i] = Math.Min(Math.Max(0, c.SnowOn * 2.6 - 1.1 * Wave(i / unit, 40 + c.Id)) * unit, Math.Min(i - from, to - i) * .6);
            from = i + 1;
        }
        double Mean(double[] v, int i, int reach, bool known)
        {
            double sum = 0; int m = 0;
            for (int j = Math.Max(0, i - reach); j <= Math.Min(n - 1, i + reach); j++) if (!known || (v[j] >= 0 && Math.Abs(v[j] - v[i]) < unit * 2)) { sum += v[j]; m++; }
            return m == 0 ? 0 : sum / m;
        }
        for (int i = 0; i < n; i++)
        {
            if (top[i] < 0 || thick[i] <= 0) continue;
            double t = Mean(thick, i, r, false);
            if (t < .4) continue;
            double y = Mean(top, i, r, true), a = y - Math.Min(t, unit) * .45, b = y + t * .8;
            for (int row = Math.Max(0, (int)Math.Floor(a)); row <= Math.Min(f.Height - 1, (int)Math.Floor(b)); row++)
            {
                double cover = Math.Min(row + 1, b) - Math.Max(row, a), low = Math.Clamp((row + .5 - (b - unit * 1.1)) / (unit * 1.1), 0, 1);
                if (cover > 0) f.Pixels[row * f.Width + x0 + i] = Px.Over(f.Pixels[row * f.Width + x0 + i], new Rgb(255 - 42 * low, 255 - 28 * low, 255 - 7 * low), cover);
            }
        }
    }

    // ------------------------------------------------------------------ flakes

    void StepFlakes(double dt)
    {
        if (_w.ReducedMotion || Level <= 0 || _noFlakes) { _flakes.Clear(); return; }
        var (left, right) = Sky;
        double w = Math.Max(100, right - left), floor = _w.PrimaryGround.Y, h = Math.Max(100, floor - _w.Top);
        int want = (int)Math.Round(Math.Min(MostFlakes, _amount * w * h / Area));
        while (_on && _flakes.Count < want)
        {
            var f = new SnowFlake();
            Respawn(f);
            f.Y = _w.Top + _w.Rng.NextDouble() * h * .96;
            f.Fresh = 0;
            _flakes.Add(f);
        }
        while (_flakes.Count > want) _flakes.RemoveAt(_flakes.Count - 1);
        double t = _w.Time, wind = 15 * Math.Sin(t * .13) + 8 * Math.Sin(t * .37 + 1);
        bool mouse = _w.CursorRecent(4);
        foreach (var f in _flakes)
        {
            f.Fresh = Math.Min(1, f.Fresh + dt * 1.4);
            double py = f.Y, near = .5 + .35 * f.Layer;
            f.X += (wind * near + Math.Sin(t * f.Sway + f.Phase) * 13 * near) * dt;
            f.Y += f.Fall * (.88 + .12 * Math.Sin(t * 1.1 + f.Phase)) * dt;
            if (mouse)
            {
                // It swirls round the mouse a little.
                double dx = f.X - _w.CurX, dy = f.Y - _w.CurY, d2 = dx * dx + dy * dy;
                if (d2 < 55 * 55 && d2 > 1) { double d = Math.Sqrt(d2), k = (1 - d / 55) * 95 * dt; f.X += dx / d * k; f.Y += dy / d * k * .5; }
            }
            if (f.X < left - 12) f.X += w + 24; else if (f.X > right + 12) f.X -= w + 24;
            if (f.X < left - 12 || f.X > right + 12) f.X = _w.Range(left, right);      // the view is somewhere else altogether
            f.Alpha = Level * f.Fresh * (f.Layer == 0 ? .6 : f.Layer == 1 ? .85 : 1);
            foreach (var b in _banks.Values)
            {
                if (f.X < b.X || f.X > b.X + b.Width || (!f.Settles && b.Kind != SurfaceKind.Ground)) continue;
                double top = b.LineAt(f.X) - b.DepthAt(f.X);
                if (py > top || f.Y < top) continue;
                int i = (int)((f.X - b.X) / b.Step);
                if (i >= 0 && i < b.H.Length && b.H[i] < b.Goal[i]) b.H[i] += (float)(.25 * f.Size);
                Respawn(f);
                break;
            }
            if (f.Y > _w.GroundAt(f.X).Y) Respawn(f);
        }
    }

    /// <summary>Where it snows: over the whole world, or only where the user looks.</summary>
    (double X0, double X1) Sky => _w.View ?? (_w.MinX, _w.MaxX);

    void Respawn(SnowFlake f)
    {
        var r = _w.Rng;
        double u = r.NextDouble();
        f.Layer = u < .42 ? 0 : u < .8 ? 1 : 2;
        f.Size = f.Layer switch { 0 => _w.Range(2, 3), 1 => _w.Range(3, 4.4), _ => _w.Range(4.4, 6.6) };
        f.Fall = f.Layer switch { 0 => _w.Range(24, 38), 1 => _w.Range(42, 62), _ => _w.Range(70, 98) };
        f.Crystal = f.Layer == 2 && r.NextDouble() < .4;
        f.Settles = r.NextDouble() < .55;
        f.Phase = r.NextDouble() * 6.3; f.Sway = _w.Range(.6, 1.5);
        var (left, right) = Sky;
        f.X = _w.Range(left, right); f.Y = _w.Top - _w.Range(4, 40);
        f.Fresh = 1;
    }

    /// <summary>
    /// Draws every falling flake into a premultiplied 0xAARRGGBB picture whose top left corner is at the world point (left, top).
    /// For hosts that compose pictures themselves; others can draw <see cref="Flakes"/> with their own circles.
    /// </summary>
    public void DrawFlakes(uint[] pixels, int width, int height, double left, double top, double deviceScale)
    {
        foreach (var f in _flakes)
        {
            var s = Sprites.Flake(f, _style, deviceScale);
            var (sx, sy) = s.DevicePosition(f.X - left, f.Y - top, deviceScale);
            uint al = (uint)Math.Round(255 * Math.Clamp(f.Alpha, 0, 1));
            if (al == 0) continue;
            for (int j = Math.Max(0, -sy); j < s.Height && sy + j < height; j++)
                for (int i = Math.Max(0, -sx); i < s.Width && sx + i < width; i++)
                {
                    uint c = s.Pixels[j * s.Width + i];
                    if (c >> 24 == 0) continue;
                    uint a = ((c >> 24) * al + 127) / 255, ia = 255 - a;
                    int k = (sy + j) * width + sx + i;
                    uint d = pixels[k];
                    uint Ch(int sh) => Math.Min(255u, ((c >> sh & 255) * al + (d >> sh & 255) * ia + 127) / 255) << sh;
                    pixels[k] = Math.Min(255u, a + ((d >> 24) * ia + 127) / 255) << 24 | Ch(16) | Ch(8) | Ch(0);
                }
        }
    }
}

/// <summary>Playing in the snow.</summary>
public sealed partial class CatWorld
{
    SnowField? _snow;

    /// <summary>Snow: falling, lying on the ground and window tops, with cats wading through it. Off by default.</summary>
    public SnowField Snow => _snow ??= new SnowField(this);

    /// <summary>Clumps of snow flying from a point: sideways push and upward speed in units per second.</summary>
    internal void Flurry(double x, double y, int n, double push, double up, double size)
    {
        if (ReducedMotion) return;
        for (int i = 0; i < n && _parts.Count < MaxParticles; i++)
            _parts.Add(new Particle
            {
                Kind = ParticleKind.Snow, X = x + Range(-5, 5), Y = y + Range(-3, 3), Vx = push + Range(-22, 22), Vy = -up * Range(.5, 1.15), G = 420,
                MaxLife = Range(.4, .75), Size = size * Range(.55, 1.15),
            });
    }

    const int Catching = 0, Diving = 1, Digging = 2;

    /// <summary>In the snow: swats at falling flakes, dives in head first, digs a hole, then shakes itself.</summary>
    bool UpdSnow(Cat c, double dt)
    {
        var d = c.Data; var n = c.Needs;
        c.SnowT = Time;
        n.Fun = Math.Min(100, n.Fun + dt * 3); n.Energy = Math.Max(0, n.Energy - dt * .4);
        if (!Snow.Playable(c) && d.N < 0) return true;
        d.Bat = Math.Max(0, d.Bat - dt); d.Wait -= dt; d.Cool = Math.Max(0, d.Cool - dt);
        if (d.N == Diving && d.Jumped && c.T > .7) { d.Wait = 0; d.Jumped = false; }
        if (d.Wait <= 0 && d.Bat <= 0)
        {
            if (d.Max-- <= 0)
            {
                c.After = Pick(CatState.Groom, CatState.Sit, n.Energy > 45 ? CatState.Run : CatState.Sit);
                return true;
            }
            d.N = d.N < 0 ? Pick(Catching, Diving) : (d.N + 1 + Rng.Next(2)) % 3;
            d.Wait = d.N switch { Catching => Range(2.2, 3.4), Diving => 9, _ => Range(1.6, 2.6) };
            d.Cr = 0; d.Jumped = false; d.At = false; d.LookUp = d.N == Catching; d.Side = d.N == Diving ? 1 : 0;
            c.T = 0;
        }
        switch (d.N)
        {
            case Catching:
                // Watches the flakes, then a paw goes up.
                if (d.Bat <= 0 && d.Cool <= 0 && c.T > .7)
                {
                    d.Bat = .3; d.Cool = Range(.6, 1.1);
                    if (Snow.Catch(c.X + c.Facing * c.Half, c.Y - c.Hang * .8, 70)) Flurry(c.X + c.Facing * c.Half, c.Y - c.Hang * .8, 3, 0, 30, .6);
                    if (Rng.NextDouble() < .3) c.Facing = -c.Facing;
                }
                return false;
            case Diving:
                if (d.Jumped) return false;
                d.Cr += dt;
                if (d.Cr > .75)
                {
                    var s = SurfOf(c);
                    d.Jumped = true; c.T = 0;
                    double far = Range(60, 105), tx = c.X + c.Facing * far;
                    if (tx < s.X0 + 20 || tx > s.X1 - 20) tx = c.X - c.Facing * far;
                    JumpTo(c, M.Clamp(tx, s.X0 + 12, s.X1 - 12), s.Y, .5);
                }
                return false;
            default:
                if (d.Bat <= 0 && d.Cool <= 0) { d.Bat = .22; d.Cool = .3; Snow.Dig(c); }
                return false;
        }
    }
}
