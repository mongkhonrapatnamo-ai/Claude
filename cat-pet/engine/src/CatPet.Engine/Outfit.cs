namespace CatPet.Engine;

/// <summary>
/// Hats and scarves for sprite models, drawn onto a pack's frames as pixel art. A pack may say where the head is
/// (<see cref="SpriteAnimation.Points"/>); when it does not, the spot between the ears is found from each frame's outline,
/// so every pack can be dressed, imported ones too.
/// </summary>
internal static partial class Outfit
{
    /// <summary>
    /// Where a hat sits in one frame: the spot between the ears in cell pixels and the head's turn (degrees, clockwise).
    /// Down = how far below it the middle of the head is (a head with its ears laid back is measured from higher up the forehead).
    /// </summary>
    /// Neck is the middle of the neck when the pack gives it, NeckAngle its turn when it is not that of the head.
    internal readonly record struct Spot(double X, double Y, double Angle, double Down = 9.5, (double X, double Y)? Neck = null, double? NeckAngle = null);

    // ------------------------------------------------------------------ hats as pixel art

    // A a L = the outfit colour, its shade and its light. W w = cream and its shade. G g = gold and its shade. B b = antler brown
    // and its shade. '.' = nothing. The bottom row sits on the head; Cx = the column that goes to the middle between the ears.
    sealed record Art(double Cx, double Sink, string[] Rows);

    static readonly Dictionary<string, Art> Hats = new()
    {
        ["santa"] = new(9.5, 2,
        [
            "......AAAA........",
            "....AALLAAAA......",
            "...AAAALLAAAA.....",
            ".WWaaAAALLAAAA....",
            "WWWWa.aAAALAAA....",
            "WWWw...aAAALAAA...",
            ".Ww....aAAAAAAA...",
            "......aaAAAAAAAa..",
            "....WWWWWWWWWWWW..",
            "...WWWWWWWWWWWWWW.",
            "....wwwwwwwwwwww..",
        ]),
        ["beanie"] = new(7, 2,
        [
            "......WWW......",
            ".....WWWWW.....",
            ".....WWWWw.....",
            "....AAwwwAA....",
            "...ALLAAAAAA...",
            "..ALLAAaAAaAA..",
            "..ALAAaAAaAAa..",
            "..AAAaAAaAAaa..",
            ".LLaLLaLLaLLaL.",
            ".LLaLLaLLaLLaL.",
            "..aaaaaaaaaaa..",
        ]),
        ["antlers"] = new(8, 1,
        [
            "B..B.........B..B",
            "B..B.........B..B",
            "BB.BB.B...B.BB.BB",
            ".BBBB.B...B.BBBB.",
            "...BBBB...BBBB...",
            ".....BB...BB.....",
            "......BB.BB......",
            "......bB.Bb......",
            "...LAAAAAAAAAA...",
            "...aaaaaaaaaaa...",
        ]),
        ["party"] = new(6, 2,
        [
            "......G......",
            "....G.G.G....",
            ".....GGG.....",
            "......A......",
            ".....LAA.....",
            ".....LAG.....",
            "....WWAAA....",
            "....LWWWa....",
            "...LAAAWWa...",
            "...GAAAAAa...",
            "..WWWAAGAAa..",
            "..LAWWWWAAa..",
            ".GGGGGGGGGGg.",
        ]),
        ["crown"] = new(6, 1.5,
        [
            "G.....G.....G",
            "GG...GGG...GG",
            "GGG.GGGGG.GGG",
            "GGGGGGGGGGGGg",
            "GGLGGGAGGGLGg",
            ".GGGGGGGGGGg.",
            "..ggggggggg..",
        ]),
        ["bow"] = new(9, 3,
        [
            "AAA.....AAA",
            "ALLA...ALLA",
            "ALLLAaALLLA",
            "AALAaaaALAA",
            "AAAAaaaAAAa",
            "AaaA.a.Aaaa",
            "aa.......aa",
        ]),
        ["flower"] = new(8, 4,
        [
            "..AAA.AAA..",
            ".ALLAAALLA.",
            ".ALLAAALLA.",
            "..AAGGGAA..",
            "AAAGGGGGAAA",
            "ALAGGgGGALA",
            "AAAAGGGAAAA",
            ".aAALAALAa.",
            "..aAA.AAa..",
        ]),
    };

    /// <summary>Hats this file can draw (every entry of <see cref="CatProfile.Hats"/> but "none").</summary>
    internal static IEnumerable<string> Drawn => Hats.Keys;

    static readonly Rgb Cream = Rgb.Parse("#fff8ea"), Gold = Rgb.Parse("#f7c948"), Brown = Rgb.Parse("#9a6238");

    static uint Color(char c, Rgb acc) => c switch
    {
        'A' => acc.Pack(), 'a' => acc.Dark(.3).Pack(), 'L' => acc.Light(.35).Pack(),
        'W' => Cream.Pack(), 'w' => Cream.Dark(.18).Pack(),
        'G' => Gold.Pack(), 'g' => Gold.Dark(.3).Pack(),
        'B' => Brown.Pack(), 'b' => Brown.Dark(.3).Pack(),
        _ => 0,
    };

    // ------------------------------------------------------------------ dressing a frame

    /// <summary>
    /// The frame with the profile's scarf and hat drawn on (the same array when it wears neither). <paramref name="original"/> is
    /// the pack's own frame, used to find the collar; <paramref name="shown"/> is the recoloured one that is drawn on.
    /// </summary>
    public static uint[] Dress(ModelPack pack, SpriteAnimation a, int i, uint[] original, uint[] shown, CatProfile p, Palette pal, uint outline, int room = 0)
    {
        bool hat = Hats.ContainsKey(p.Hat);
        if (!hat && !p.Scarf) return shown;
        var spot = SpotOf(pack, a, i);
        var px = (uint[])shown.Clone();
        if (p.Scarf)
        {
            if (!pack.Smooth) DrawScarf(pack, a, i, original, px, spot, pal.Acc, outline);
            else if (spot is { } at) DrawSmoothScarf(pack, a, i, original, px, at, pal.Acc);
        }
        if (room > 0)
        {
            var higher = new uint[px.Length + room * pack.CellW];
            px.CopyTo(higher, room * pack.CellW);
            px = higher;
        }
        if (hat && spot is { } s)
        {
            s = s with { Y = s.Y + room };
            if (pack.Smooth) DrawSmoothHat(pack, px, p.Hat, s, pal.Acc);
            else DrawHat(pack, px, Hats[p.Hat], s, pal.Acc, outline);
        }
        return px;
    }

    /// <summary>How many rows above the cell a hat needs, so it is whole in every frame of the pack.</summary>
    public static int RoomFor(ModelPack pack, string hat)
    {
        if (!Hats.TryGetValue(hat, out var art)) return 0;
        double k = pack.HatScale, left, right, top;                               // the hat's box, from its spot
        if (pack.Smooth)
        {
            var parts = SmoothHat(hat, default);
            (left, right, top) = (parts.Min(q => q.Shape.X0), parts.Max(q => q.Shape.X1), parts.Min(q => q.Shape.Y0));
        }
        else (left, right, top) = (-art.Cx - 1, art.Rows[0].Length - art.Cx, art.Sink - art.Rows.Length - .5);
        double room = 0;
        foreach (var a in pack.Animations.Values)
            for (int i = 0; i < a.Frames.Count; i++)
            {
                if (SpotOf(pack, a, i) is not { } s) continue;
                double an = s.Angle * Math.PI / 180, up = Math.Min(left * pack.Faces * Math.Sin(an), right * pack.Faces * Math.Sin(an)) + top * Math.Cos(an);
                room = Math.Max(room, -(s.Y + up * k) + 1);
            }
        return Math.Min(pack.CellH, (int)Math.Ceiling(room));
    }

    static void DrawHat(ModelPack pack, uint[] px, Art art, Spot s, Rgb acc, uint outline)
    {
        int w = pack.CellW, h = px.Length / w;
        double k = pack.HatScale, ang = Math.Abs(s.Angle) < 9 ? 0 : s.Angle * Math.PI / 180, cs = Math.Cos(ang), sn = Math.Sin(ang);
        int rows = art.Rows.Length, cols = art.Rows[0].Length;
        var on = new uint[px.Length];
        double reach = (cols + rows) * k;
        // Whole-pixel anchor, so a hat keeps its exact pixels from frame to frame.
        double ax = Math.Floor(s.X) + .5, ay = Math.Floor(s.Y) + .5;
        Span<char> hit = stackalloc char[9];
        for (int y = Math.Max(0, (int)(ay - reach)); y < Math.Min(h, ay + reach); y++)
            for (int x = Math.Max(0, (int)(ax - reach)); x < Math.Min(w, ax + reach); x++)
            {
                // The most common colour of nine points in the pixel: clean edges when the hat is turned or resized.
                int n = 0;
                for (int q = 0; q < 9; q++)
                {
                    double ox = x + .5 + (q % 3 - 1) * .3 - ax, oy = y + .5 + (q / 3 - 1) * .3 - ay;
                    double u = (ox * cs + oy * sn) * pack.Faces / k + art.Cx + .5, v = (-ox * sn + oy * cs) / k + rows - .5 - art.Sink;
                    int c = (int)Math.Floor(u), r = (int)Math.Floor(v);
                    char ch = r >= 0 && r < rows && c >= 0 && c < cols ? art.Rows[r][c] : '.';
                    if (ch != '.') hit[n++] = ch;
                }
                if (n < 5) continue;
                char best = hit[0]; int bn = 0;
                for (int q = 0; q < n; q++) { int m = 0; for (int z = 0; z < n; z++) if (hit[z] == hit[q]) m++; if (m > bn) { bn = m; best = hit[q]; } }
                on[y * w + x] = Color(best, acc);
            }
        Paint(px, on, w, h, outline);
    }

    /// <summary>Draws the painted pixels with a one-pixel outline around them.</summary>
    static void Paint(uint[] px, uint[] on, int w, int h, uint outline)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (on[i] != 0) { px[i] = on[i]; continue; }
                if ((x > 0 && on[i - 1] != 0) || (x < w - 1 && on[i + 1] != 0) || (y > 0 && on[i - w] != 0) || (y < h - 1 && on[i + w] != 0)) px[i] = outline;
            }
    }

    // ------------------------------------------------------------------ scarf

    /// <summary>
    /// The scarf goes round the neck: a band along the lower back edge of the head, from under the chin to the nape, following the
    /// collar the artist drew wherever it shows, with an end hanging from the chest.
    /// </summary>
    static void DrawScarf(ModelPack pack, SpriteAnimation a, int i, uint[] original, uint[] px, Spot? spot, Rgb acc, uint outline)
    {
        if (spot is not { } sp) return;
        int w = pack.CellW, h = pack.CellH, s = pack.Scale;
        double k = pack.HatScale, an = Math.Abs(sp.Angle) < 9 ? 0 : sp.Angle * Math.PI / 180;
        // Distance from the middle of the head to the neck, per 10 degrees: 90 = under the chin, 180 = the back of the head.
        const int From = 60, To = 170, Step = 10;
        double cx = sp.X - Math.Sin(an) * sp.Down * k, cy = sp.Y + Math.Cos(an) * sp.Down * k;   // the middle of the head
        var sum = new double[(To - From) / Step + 1];
        var n = new int[sum.Length];
        var collar = new List<int>();
        var cols = pack.Recolor.Where(kv => kv.Value == "collar").Select(kv => kv.Key).ToHashSet();
        var dark = pack.Recolor.Keys.Where(c => !cols.Contains(c) && cols.Any(m => SameHue(c, m))).ToHashSet();   // the collar in shadow
        // Seen from behind the collar is close below the ears: then the scarf is a straight band over it. The same where the pack
        // says where the neck is.
        double nx = 0, ny = 0;
        int red = 0;
        if (sp.Neck is { } neck) (nx, ny, red) = (neck.X, neck.Y, 1);
        else
        {
            for (int q = 0; q < original.Length; q++)
            {
                if (original[q] >> 24 < 128 || !cols.Contains(original[q] & 0xFFFFFF)) continue;
                double dx = q % w + .5 - sp.X, dy = q / w + .5 - sp.Y, down = (dy * Math.Cos(an) - dx * Math.Sin(an)) / k, side = (dx * Math.Cos(an) + dy * Math.Sin(an)) / k;
                if (Math.Abs(side) > 7 || down is < 5 or > 20) continue;
                nx += q % w + .5; ny += q / w + .5; red++;
            }
            if (red >= 6 * s && (ny / red - sp.Y) * Math.Cos(an) - (nx / red - sp.X) * Math.Sin(an) < (sp.Down + 6) * k) { nx /= red; ny /= red; }
            else red = 0;
        }
        if (red > 0)
        {
            if (sp is { Neck: not null, NeckAngle: { } own }) an = Math.Abs(own) < 9 ? 0 : own * Math.PI / 180;
            DrawBand(pack, original, px, nx, ny, an, k, acc, outline);
            return;
        }
        for (int q = 0; q < original.Length && cols.Count > 0; q++)
        {
            uint c = original[q] & 0xFFFFFF;
            if (original[q] >> 24 < 128 || !(cols.Contains(c) || dark.Contains(c))) continue;
            double dx = (q % w + .5 - cx) * pack.Faces, dy = q / w + .5 - cy, r = Math.Sqrt(dx * dx + dy * dy) / k;
            double deg = (Math.Atan2(dy, dx) - an * pack.Faces) * 180 / Math.PI;
            if (r < (dark.Contains(c) ? 8 : 6.5) || r > 15 || deg < From - 15 || deg > To + 5) continue;   // a red mouth or tongue is nearer the middle
            collar.Add(q);
            int z = Math.Clamp((int)Math.Round((deg - From) / Step), 0, sum.Length - 1);
            sum[z] += r;
            n[z]++;
        }
        // Where the collar is hidden the band keeps to the nearest distance that is known, or to a usual neck.
        double Radius(double deg)
        {
            double at = (deg - From) / Step, wsum = .02, rsum = .02 * 11.5;
            for (int z = 0; z < sum.Length; z++)
                if (n[z] > 0) { double g = Math.Exp(-(z - at) * (z - at) / 2.2); wsum += g; rsum += g * sum[z] / n[z]; }
            return rsum / wsum;
        }
        uint A = acc.Pack(), D = acc.Dark(.3).Pack(), L = acc.Light(.35).Pack(), W = Cream.Pack();
        var on = new uint[px.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (px[y * w + x] >> 24 == 0) continue;
                double dx = (x + .5 - cx) * pack.Faces, dy = y + .5 - cy, deg = (Math.Atan2(dy, dx) - an * pack.Faces) * 180 / Math.PI;
                if (deg is < From or > To) continue;
                double off = Math.Sqrt(dx * dx + dy * dy) / k - Radius(deg);
                if (off is < -1.3 or > 2.4) continue;
                on[y * w + x] = off < -.4 ? L : off > 1.4 ? D : A;
            }
        foreach (int q in collar) if (on[q] == 0) on[q] = L;                       // nothing of the collar looks out from under it
        // The hanging end, from under the chin a little to the back. It blows back while the cat runs or jumps.
        double hang = (100 + an * pack.Faces * -180 / Math.PI * .5) * Math.PI / 180 + an * pack.Faces, hr = Radius(100) * k;
        double kx = cx + Math.Cos(hang) * hr * pack.Faces, ky = cy + Math.Sin(hang) * hr;
        double lean = a.Name is "run" or "jump" ? -1.1 : a.Name == "walk" ? -.3 + Math.Sin(i * 2 * Math.PI / Math.Max(1, a.Frames.Count)) * .15 : -.1;
        int len = 8 * s, wide = 4 * s;
        for (int r = 0; r < len; r++)
        {
            int x0 = (int)Math.Round(kx + lean * r * pack.Faces - wide / 2.0), y = (int)ky + s + r;
            if (y > pack.AnchorY - 1) break;                                       // it lies on the floor, not in it
            for (int c = 0; c < wide; c++)
            {
                int x = x0 + c;
                if (x < 0 || y < 0 || x >= w || y >= h) continue;
                int row = r / s, col = c / s;
                if (row == 7 && col % 2 == 1) continue;                            // fringe
                on[y * w + x] = row is 4 or 5 ? W : col == 3 ? D : A;
            }
        }
        Paint(px, on, w, h, outline);
    }

    /// <summary>A scarf as a straight band over the neck at (nx, ny), with its end hanging down from the middle.</summary>
    static void DrawBand(ModelPack pack, uint[] original, uint[] px, double nx, double ny, double an, double k, Rgb acc, uint outline)
    {
        int w = pack.CellW, h = pack.CellH, s = pack.Scale;
        uint A = acc.Pack(), D = acc.Dark(.3).Pack(), L = acc.Light(.35).Pack(), W = Cream.Pack();
        var on = new uint[px.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (original[y * w + x] >> 24 < 128) continue;
                double dx = x + .5 - nx, dy = y + .5 - ny, side = (dx * Math.Cos(an) + dy * Math.Sin(an)) / k, down = (dy * Math.Cos(an) - dx * Math.Sin(an)) / k;
                down += side * side * .03 - .6;                                    // the ends go up round the neck
                if (Math.Abs(side) > 6.5 || down is < -2 or > 2) continue;
                on[y * w + x] = down < -1 ? L : down > 1 ? D : A;
            }
        int x0 = (int)Math.Round(nx - 3.5 * s), y0 = (int)Math.Round(ny + 2 * s);
        for (int r = 0; r < 7 * s; r++)
            for (int c = 0; c < 4 * s; c++)
            {
                int x = x0 + c, y = y0 + r, row = r / s, col = c / s;
                if (x < 0 || y < 0 || x >= w || y >= h || (row == 6 && col % 2 == 1)) continue;
                on[y * w + x] = row is 3 or 4 ? W : col == 3 ? D : A;
            }
        Paint(px, on, w, h, outline);
    }

    /// <summary>Two saturated colours of nearly the same hue (within about 4 degrees), one lighter than the other.</summary>
    static bool SameHue(uint a, uint b)
    {
        static (double H, double S) Of(uint c)
        {
            double r = c >> 16 & 255, g = c >> 8 & 255, l = c & 255, mx = Math.Max(r, Math.Max(g, l)), mn = Math.Min(r, Math.Min(g, l)), d = mx - mn;
            if (d < 1) return (0, 0);
            double h = mx == r ? (g - l) / d : mx == g ? 2 + (l - r) / d : 4 + (r - g) / d;
            return (h * 60, d / mx);
        }
        var (ha, sa) = Of(a);
        var (hb, sb) = Of(b);
        double diff = Math.Abs(ha - hb);
        return sa > .5 && sb > .5 && (a >> 16 & 255) > 100 && Math.Min(diff, 360 - diff) < 4;
    }

    // ------------------------------------------------------------------ finding the head

    /// <summary>Where the head is in a frame: the pack's own point when it has one, otherwise found once and remembered.</summary>
    public static Spot? SpotOf(ModelPack pack, SpriteAnimation a, int i)
    {
        if (a.Points is { Length: > 0 } pts)
        {
            var q = pts[Math.Min(i, pts.Length - 1)];
            return new Spot(q.HeadX, q.HeadY, q.HeadAngle, Neck: q.NeckX != 0 || q.NeckY != 0 ? (q.NeckX, q.NeckY) : null, NeckAngle: q.NeckAngle);
        }
        if (a.Spots is null)
        {
            double far = 9 * pack.Scale;
            var found = a.Frames.Select(f => Find(pack, f, out _)).ToArray();
            if (!Steady(found, far)) found = Agree(pack, a, found, far);
            a.Spots = Steady(found, far) ? found : new Spot?[found.Length];
        }
        return i < a.Spots.Length ? a.Spots[i] : null;
    }

    /// <summary>
    /// A real head moves and turns little from one frame to the next. When the found spots jump about (a pose this cannot read, such
    /// as a cat climbing sideways), none of them is trusted: no hat is better than one on a paw. Such a pose needs "points" in the pack.
    /// </summary>
    static bool Steady(Spot?[] spots, double far)
    {
        if (spots.Any(s => s is null)) return false;
        double turn = spots.Max(s => s!.Value.Angle) - spots.Min(s => s!.Value.Angle);
        if (turn > 45) return false;
        for (int i = 1; i < spots.Length; i++)
        {
            var (p, q) = (spots[i - 1]!.Value, spots[i]!.Value);
            if (Math.Abs(p.X - q.X) > far || Math.Abs(p.Y - q.Y) > far * 1.6 || Math.Abs(p.Angle - q.Angle) > 35) return false;
        }
        return true;
    }

    /// <summary>When at least half of the frames agree on where the head is, the others are searched again near that place only.</summary>
    static Spot?[] Agree(ModelPack pack, SpriteAnimation a, Spot?[] found, double far)
    {
        static bool Near(Spot p, Spot q, double far) => Math.Abs(p.X - q.X) <= far && Math.Abs(p.Y - q.Y) <= far && Math.Abs(p.Angle - q.Angle) <= 22;
        Spot? mid = null;
        int most = 0;
        foreach (var s in found)
        {
            if (s is not { } p) continue;
            int n = found.Count(q => q is { } v && Near(p, v, far));
            if (n > most) (most, mid) = (n, p);
        }
        if (mid is not { } m || most * 2 < found.Length) return found;
        return [.. found.Select((s, i) => s is { } v && Near(m, v, far) ? s : Find(pack, a.Frames[i], out _, q => Near(m, q, far)))];
    }

    /// <summary>Distance between the ear tips in a frame (cell pixels), 0 when they were not found.</summary>
    internal static double EarsOf(ModelPack pack, SpriteAnimation a, int i)
    {
        Find(pack, a.Frames[i], out double ears);
        return ears;
    }

    /// <summary>
    /// The spot between the ears. The outline is searched for two ear tips with a dip between them and a head below, upright first
    /// and then with the frame turned in steps, so a tilted or climbing head is found too. Ears laid back (a cat held up) leave a
    /// flat top: then it is the middle of that.
    /// </summary>
    static Spot? Find(ModelPack pack, uint[] frame, out double ears, Func<Spot, bool>? ok = null)
    {
        const int W = Raster.ArtW, H = Raster.ArtH;
        int s = pack.Scale;
        ears = 0;
        var f = new uint[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) f[y * W + x] = frame[(y * s + s / 2) * pack.CellW + x * s + s / 2];
        (double Score, double X, double Y, double Angle, double Dx)? best = null;
        var turned = new uint[W * H];
        for (int deg = -50; deg <= 50; deg += 10)
        {
            double t = deg * Math.PI / 180, cs = Math.Cos(t), sn = Math.Sin(t);
            // turned = the frame turned back by deg, about the middle of the cell
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    double dx = x + .5 - W / 2.0, dy = y + .5 - H / 2.0;
                    int sx = (int)Math.Floor(dx * cs - dy * sn + W / 2.0), sy = (int)Math.Floor(dx * sn + dy * cs + H / 2.0);
                    turned[y * W + x] = sx >= 0 && sy >= 0 && sx < W && sy < H ? f[sy * W + sx] : 0;
                }
            Spot Back(double x, double y, double angle)
            {
                double ax = x - W / 2.0, ay = y - H / 2.0;
                return new Spot((ax * cs - ay * sn + W / 2.0) * s, (ax * sn + ay * cs + H / 2.0) * s, deg + angle);
            }
            if (Ears(turned, pack.Faces, ok is null ? null : (x, y, angle) => ok(Back(x, y, angle))) is not { } e) continue;
            double score = e.Score + Math.Abs(deg) * .045;
            if (best is { } b && b.Score <= score) continue;
            double ux = e.X - W / 2.0, uy = e.Y - H / 2.0;
            best = (score, ux * cs - uy * sn + W / 2.0, ux * sn + uy * cs + H / 2.0, deg + e.Angle, e.Dx);
        }
        if (best is { } r)
        {
            ears = r.Dx * s;
            return new Spot(r.X * s, r.Y * s, r.Angle);
        }
        return ok is null && FlatTop(f) is { } ft ? new Spot(ft.X * s, ft.Y * s, 0, 5) : null;
    }

    static int[] Tops(uint[] f)
    {
        var T = new int[Raster.ArtW];
        for (int x = 0; x < T.Length; x++)
        {
            int y = 0;
            while (y < Raster.ArtH && f[y * Raster.ArtW + x] >> 24 < 128) y++;
            T[x] = y;
        }
        return T;
    }

    /// <summary>The best pair of ear tips in an upright frame. Lower scores are better.</summary>
    static (double Score, double X, double Y, double Angle, double Dx)? Ears(uint[] f, int faces, Func<double, double, double, bool>? ok)
    {
        const int W = Raster.ArtW, H = Raster.ArtH;
        var T = Tops(f);
        int At(int x) => x < 0 || x >= W ? H : T[x];
        bool Paw(int x, int y)
        {
            // White fur right under the tip: a raised paw, not an ear.
            for (int k = 2; k <= 4; k++)
            {
                if (y + k >= H) return false;
                uint c = f[(y + k) * W + x];
                if ((c >> 16 & 255) > 232 && (c >> 8 & 255) > 212 && (c & 255) > 185) return true;
            }
            return false;
        }
        var tips = new List<(double X, int Y)>();
        for (int x = 1; x < W - 1; x++)
        {
            if (T[x] >= H) continue;
            int e = x;
            while (e + 1 < W && T[e + 1] == T[x]) e++;
            int l = 0, r = 0;
            for (int k = 1; k <= 4; k++) { l = Math.Max(l, At(x - k)); r = Math.Max(r, At(e + k)); }
            if (e - x <= 4 && l >= T[x] + 2 && r >= T[x] + 2 && Math.Min(At(x - 1), At(x - 2)) >= T[x] && Math.Min(At(e + 1), At(e + 2)) >= T[x]
                && !Paw((x + e) / 2, T[x])) tips.Add(((x + e) / 2.0, T[x]));
            x = e;
        }
        (double Score, double X, double Y, double Angle, double Dx)? best = null;
        for (int i = 0; i < tips.Count; i++)
            for (int j = i + 1; j < tips.Count; j++)
            {
                var (x1, y1) = tips[i];
                var (x2, y2) = tips[j];
                double dx = x2 - x1, dy = y2 - y1;
                if (dx is < 7 or > 22 || Math.Abs(dy) > dx * .55) continue;
                double dip = 0, sum = 0;
                int n = 0;
                bool gap = false;
                for (int k = (int)x1 + 2; k < (int)x2 - 1; k++)
                {
                    if (T[k] >= H) { gap = true; break; }
                    dip = Math.Max(dip, T[k] - (y1 + dy * (k - x1) / dx));
                    if (k >= x1 + dx * .3 && k <= x1 + dx * .7) { sum += T[k]; n++; }
                }
                if (gap || n == 0 || dip is < 1.5 or > 11) continue;
                // A head below: solid for a while under the middle.
                int m = (int)((x1 + x2) / 2), deep = 0;
                while (deep < 12 && T[m] + deep < H && f[(T[m] + deep) * W + m] >> 24 > 127) deep++;
                if (deep < 12) continue;
                double score = Math.Abs(dx - 15) * .35 + Math.Abs(dip - 5) * .5 + Math.Abs(dy) * .25 - (faces > 0 ? x2 : W - x1) * .02;
                if (best is { } b && b.Score <= score) continue;
                if (ok is not null && !ok((x1 + x2) / 2 + .5, sum / n, Math.Atan2(dy, dx) * 180 / Math.PI)) continue;
                best = (score, (x1 + x2) / 2 + .5, sum / n, Math.Atan2(dy, dx) * 180 / Math.PI, dx);
            }
        return best;
    }

    static (double X, double Y)? FlatTop(uint[] f)
    {
        var T = Tops(f);
        int top = T.Min();
        if (top >= Raster.ArtH) return null;
        int bestA = 0, bestN = 0;
        for (int x = 0; x < T.Length; x++)
        {
            int e = x;
            while (e < T.Length && T[e] <= top + 3) e++;
            if (e - x > bestN) { bestN = e - x; bestA = x; }
            x = e;
        }
        return bestN < 8 ? null : (bestA + bestN / 2.0, top + 1);
    }
}
