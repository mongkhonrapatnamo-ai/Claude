using Android.Graphics;
using CatPet.Engine;
using Paint = Android.Graphics.Paint;

namespace Mewander;

/// <summary>Copies the engine's pictures (premultiplied 0xAARRGGBB) into Android bitmaps (R, G, B, A bytes).</summary>
static unsafe class Pixels
{
    /// <summary>Fills the whole bitmap from the part of the picture whose top left corner is at (x0, y0); outside the picture it is clear.</summary>
    public static void Copy(uint[] from, int fw, int fh, int x0, int y0, Bitmap to)
    {
        int w = to.Width, h = to.Height, stride = to.RowBytes / 4;
        var start = (uint*)to.LockPixels();
        if (start == null) return;
        try
        {
            int left = Math.Clamp(-x0, 0, w), right = Math.Clamp(fw - x0, left, w);
            for (int y = 0; y < h; y++)
            {
                var row = new Span<uint>(start + (long)y * stride, w);
                int sy = y + y0;
                if (sy < 0 || sy >= fh) { row.Clear(); continue; }
                row[..left].Clear(); row[right..].Clear();
                var src = from.AsSpan(sy * fw + left + x0, right - left);
                var dst = row[left..right];
                for (int i = 0; i < dst.Length; i++)
                {
                    uint c = src[i];
                    dst[i] = c & 0xFF00FF00u | c >> 16 & 0xFF | (c & 0xFF) << 16;
                }
            }
        }
        finally { to.UnlockPixels(); }
    }

    public static Bitmap New(int w, int h) => Bitmap.CreateBitmap(Math.Max(1, w), Math.Max(1, h), Bitmap.Config.Argb8888!);
}

/// <summary>What <see cref="Scene.Back"/> draws: on the home screen the wallpaper and the window over it share the work.</summary>
[Flags]
enum Layers { Flakes = 1, Furniture = 2, Rolled = 4, Bowl = 8, Ground = 16, Caps = 32, Still = Furniture | Rolled | Bowl | Ground | Caps }

/// <summary>
/// Draws what a <see cref="CatWorld"/> shows on an Android canvas whose units are screen pixels: everything behind the cats, speech and
/// name tags, and (for the page) the cats themselves. The order follows the engine's own guide.
/// </summary>
sealed class Scene(float density) : IDisposable
{
    readonly Paint _plain = new() { FilterBitmap = false }, _soft = new(PaintFlags.FilterBitmap), _flake = new() { FilterBitmap = false };
    readonly Paint _fill = new(PaintFlags.AntiAlias), _line = new(PaintFlags.AntiAlias) { StrokeWidth = 1.5f * density };
    readonly Paint _text = new(PaintFlags.AntiAlias | PaintFlags.SubpixelText) { TextAlign = Paint.Align.Center };
    readonly Dictionary<string, (object Key, double Scale, Bitmap Bmp, Sprite At)> _kept = [];
    readonly Dictionary<Cat, (int Version, Bitmap Bmp)> _cats = [];
    readonly Dictionary<Sprite, Bitmap> _flakes = [];
    readonly List<Bitmap> _pool = [];
    readonly Paint _body = new();
    (float From, float To, bool Soft, bool Ends) _bodyFor;
    int _used;

    /// <summary>Flakes on a bright picture are pale blue: white ones would not be seen.</summary>
    public bool Bright { set { if (value != _bright) { _bright = value; _flake.SetColorFilter(value ? new PorterDuffColorFilter(Color.Rgb(158, 194, 240), PorterDuff.Mode.Multiply!) : null); } } }
    bool _bright;

    /// <summary>The light of the place they are in: everything but the flakes and the fairy lights is multiplied by it.</summary>
    public Rgb Light
    {
        set
        {
            if (Math.Abs(value.R - _light.R) + Math.Abs(value.G - _light.G) + Math.Abs(value.B - _light.B) < 1) return;
            _light = value;
            _shade = value is { R: > 254, G: > 254, B: > 254 } ? null : new LightingColorFilter(Color.Rgb((int)value.R, (int)value.G, (int)value.B).ToArgb(), 0);
            foreach (var p in new[] { _plain, _soft, _body }) p.SetColorFilter(_shade);
        }
    }
    Rgb _light = new(255, 255, 255);
    ColorFilter? _shade;

    static readonly Color Ink = Color.Rgb(59, 38, 30), Paper = Color.Rgb(255, 252, 246);

    /// <summary>The part of the world that is seen (none given: all of it).</summary>
    (double X0, double X1)? _part;

    /// <summary>Call before drawing each picture of the screen.</summary>
    public void Begin() { _used = 0; _part = null; }

    /// <summary>
    /// The pages of the home screen are moving. Each picture has to be there in time, so nothing is painted anew that is only blinking or
    /// swaying; what is there already is shown as it is.
    /// </summary>
    public bool Still { get; set; }

    /// <summary>How much of the snow on icons that move with their page is to be seen (0 to 1).</summary>
    public double Clear { get; set; } = 1;

    /// <summary>For a canvas that is not at the size of the screen.</summary>
    public bool Zoomed { set => _plain.FilterBitmap = value; }

    /// <summary>The snow of a place that is no longer there.</summary>
    public void Forget(string bank) { if (_kept.Remove("s:" + bank, out var k)) k.Bmp.Recycle(); }

    /// <summary>What is drawn from now on is seen from this place of a world wider than the screen. Put the canvas back afterwards.</summary>
    public void Look(Canvas c, double from, double width)
    {
        _part = (from, from + width);
        c.Translate(-MathF.Round((float)(from * density)), 0);
    }

    bool Out(double x0, double x1) => _part is { } p && (x1 < p.X0 || x0 > p.X1);

    /// <summary>A bitmap to use until the next <see cref="Begin"/>.</summary>
    Bitmap Spare(int w, int h)
    {
        if (_used == _pool.Count) _pool.Add(Pixels.New(w, h));
        var b = _pool[_used];
        if (b.AllocationByteCount < w * h * 4) { b.Recycle(); b.Dispose(); b = _pool[_used] = Pixels.New(w, h); }
        else if (b.Width != w || b.Height != h) b.Reconfigure(w, h, Bitmap.Config.Argb8888!);
        _used++;
        return b;
    }

    void Put(Canvas c, Sprite s, double x, double y)
    {
        var (px, py) = s.DevicePosition(x, y, density);
        var b = Spare(s.Width, s.Height);
        Pixels.Copy(s.Pixels, s.Width, s.Height, 0, 0, b);
        c.DrawBitmap(b, px, py, _plain);
    }

    /// <summary>
    /// Draws a picture that seldom changes: made again only when <paramref name="key"/> does. It is made of blocks of
    /// <paramref name="unit"/> world units (0 = it is not): then the graphics chip can enlarge them, where it is able to without blurring them.
    /// </summary>
    void PutKept(Canvas c, string id, object key, Func<double, Sprite> make, double x, double y, double unit = 0)
    {
        double scale = unit > 0 && OperatingSystem.IsAndroidVersionAtLeast(31) ? 1 / unit : density;
        // A picture made of blocks and one that is not have different sizes: one must never be shown for the other.
        if (!_kept.TryGetValue(id, out var k) || k.Scale != scale || (!Still && !k.Key.Equals(key)))
        {
            var s = make(scale);
            if (k.Bmp is null || k.Bmp.Width != s.Width || k.Bmp.Height != s.Height) { k.Bmp?.Recycle(); k.Bmp = Pixels.New(s.Width, s.Height); }
            Pixels.Copy(s.Pixels, s.Width, s.Height, 0, 0, k.Bmp);
            _kept[id] = k = (key, scale, k.Bmp, s);
        }
        if (scale == density)
        {
            var (px, py) = k.At.DevicePosition(x, y, density);
            c.DrawBitmap(k.Bmp, px, py, _plain);
            return;
        }
        float zoom = (float)(density / scale);
        c.Save();
        c.Translate(MathF.Round((float)(x * density - k.At.AnchorX * zoom)), MathF.Round((float)(y * density - k.At.AnchorY * zoom)));
        c.Scale(zoom, zoom);
        c.DrawBitmap(k.Bmp, 0, 0, _plain);
        c.Restore();
    }

    /// <summary>The falling flakes, crystals among them. There are only about ten different pictures, so each is made once.</summary>
    void Flakes(Canvas c, CatWorld w)
    {
        foreach (var f in w.Snow.Flakes)
        {
            if (Out(f.X - 12, f.X + 12)) continue;
            int alpha = (int)(255 * Math.Clamp(f.Alpha, 0, 1));
            if (alpha == 0) continue;
            var s = Sprites.Flake(f, w.Snow.Style, density);
            if (!_flakes.TryGetValue(s, out var b))
            {
                if (_flakes.Count > 60) { foreach (var old in _flakes.Values) old.Recycle(); _flakes.Clear(); }
                _flakes[s] = b = Pixels.New(s.Width, s.Height);
                Pixels.Copy(s.Pixels, s.Width, s.Height, 0, 0, b);
            }
            var (x, y) = s.DevicePosition(f.X, f.Y, density);
            _flake.Alpha = alpha;
            c.DrawBitmap(b, x, y, _flake);
        }
    }

    /// <summary>Fairy lights on a cable, hanging from the line y (world units).</summary>
    public void Lights(Canvas c, CatWorld w, double width, double y)
    {
        const double Size = .7;                                        // a little smaller than on a computer
        int blink = (int)(w.Time * 5);
        _plain.SetColorFilter(null);
        PutKept(c, "lights", (blink, width), s => Sprites.Lights(width / Size, s * Size, blink / 5.0), 0, y, 2 * Size);
        _plain.SetColorFilter(_shade);
    }

    /// <summary>Falling flakes, furniture, the bowl, and the snow lying about, as far as wanted.</summary>
    public void Back(Canvas c, CatWorld w, Layers what)
    {
        if (what.HasFlag(Layers.Flakes)) Flakes(c, w);
        int tick = (int)(w.Time * 8);
        foreach (var d in w.Furniture.Where(d => what.HasFlag(d.IsRolled ? Layers.Rolled : Layers.Furniture) && !Out(d.X - d.Width, d.X + d.Width)))
            PutKept(c, "d:" + d.Id, d.Shake > 0 || d.Open > 0 ? w.Time : tick, s => Sprites.DecorBack(d, s, w.Time), d.X, d.Y, d.Pixel);
        if (what.HasFlag(Layers.Bowl) && w.Bowl is { } bowl) PutKept(c, "bowl", (int)Math.Ceiling(bowl.Food * 40), s => Sprites.Bowl(bowl.Food, s), bowl.X, bowl.Y);
        foreach (var bank in w.Snow.Banks.Where(b => what.HasFlag(b.IsGround ? Layers.Ground : Layers.Caps) && !Out(b.X - 8, b.X + b.Width + 8)))
        {
            double unit = w.Snow.Style == SnowStyle.Pixel ? 3 * w.Scale : 0;
            const double Part = 2 * 96;
            if (_part is { } p && bank.Width > p.X1 - p.X0 + Part)
                // The long ground in parts, of which only those that are seen are painted, and none again when the pages move.
                for (double from = Math.Max(0, Math.Floor((p.X0 - bank.X) / Part)) * Part; from < bank.Width && bank.X + from < p.X1; from += Part)
                {
                    double x0 = bank.X + from + 1, x1 = x0 + Part - 2;
                    PutKept(c, $"s:{bank.Id}:{from}", (bank, bank.Version, bank.X, bank.Width), s => Sprites.Snow(bank, s, x0, x1), bank.X, bank.Y, unit);
                }
            else
            {
                if (Goes(bank)) _plain.Alpha = (int)(255 * Clear);
                PutKept(c, "s:" + bank.Id, (bank, bank.Version, bank.Width), s => Sprites.Snow(bank, s), bank.X, bank.Y, unit);
                _plain.Alpha = 255;
            }
        }
    }

    /// <summary>The snow on what stands on a page, not on the ground or in the lowest row, which stays where it is.</summary>
    static bool Goes(SnowBank bank) => !bank.IsGround && !bank.Id.StartsWith("dock");

    /// <summary>The snow on the icons of all pages, seen from <paramref name="view"/>; what is outside the screen is left out.</summary>
    public void Caps(Canvas c, CatWorld w, double view, double width)
    {
        foreach (var bank in w.Snow.Banks)
        {
            if (bank.IsGround) continue;
            double x = Goes(bank) ? bank.X - view + Launcher.Off(view, width, Launcher.PageOf(bank.Id)) : bank.X;
            if (x > width || x + bank.Width < 0) continue;
            if (Goes(bank)) _plain.Alpha = (int)(255 * Clear);
            PutKept(c, "s:" + bank.Id, (bank, bank.Version, bank.Width), s => Sprites.Snow(bank, s), x, bank.Y);
            _plain.Alpha = 255;
        }
    }

    /// <summary>
    /// The snow under the ground line, down to the edge of the screen (world units). It gets darker, so that the phone's buttons on it can be
    /// seen, white ones as well as black ones. Over apps and other wallpapers it only <paramref name="ends"/> there, softly.
    /// </summary>
    public void Body(Canvas c, CatWorld w, double width, double from, double to, bool ends = false)
    {
        if (ends) to = Math.Min(to, from + 16);
        if (to - from < 1 || w.Snow.Banks.FirstOrDefault(b => b.IsGround) is not { MaxDepth: > 1 } bank) return;
        float y0 = MathF.Round((float)from * density), y1 = (float)to * density, x1 = (float)width * density;
        if (_bodyFor != (y0, y1, w.Snow.Style == SnowStyle.Soft, ends))
        {
            _bodyFor = (y0, y1, w.Snow.Style == SnowStyle.Soft, ends);
            int[] colours = _bodyFor.Soft ? [Color.Rgb(205, 220, 244).ToArgb(), Color.Rgb(158, 182, 222).ToArgb(), Color.Rgb(126, 153, 204).ToArgb()]
                : [Color.Rgb(188, 207, 235).ToArgb(), Color.Rgb(143, 169, 214).ToArgb(), Color.Rgb(122, 150, 201).ToArgb()];
            if (ends) for (int i = 0; i < 3; i++) colours[i] = colours[0] & 0xFFFFFF | (i == 0 ? 235 : i == 1 ? 120 : 0) << 24;
            _body.SetShader(new LinearGradient(0, y0, 0, y1, colours, [0, .4f, 1], Shader.TileMode.Clamp!));
        }
        // It melts and grows with the snow above it.
        _body.Alpha = (int)(255 * Math.Clamp(bank.MaxDepth / 8, 0, 1));
        c.DrawRect(0, y0, x1, y1, _body);
    }

    /// <summary>What hangs from the finger: the feather wand, or the laser dot.</summary>
    public void Hand(Canvas c, CatWorld w)
    {
        if (w.Wand is { On: true, Visible: true } wand) Put(c, Sprites.Wand(wand, density), wand.AnchorX, wand.AnchorY);
        if (w.Laser is { On: true, Visible: true } dot) Put(c, Sprites.LaserDot(density), dot.X, dot.Y);
    }

    public void Toys(Canvas c, CatWorld w) { foreach (var t in w.Toys) if (!Out(t.X - 60, t.X + 60)) Put(c, Sprites.Toy(t, density), t.X, t.Y); }

    /// <summary>The cats with what stands in front of them (the page draws them here; on the screen each has its own window).</summary>
    public void Cats(Canvas c, CatWorld w)
    {
        foreach (var gone in _cats.Keys.Where(k => !w.Cats.Contains(k)).ToArray()) { _cats[gone].Bmp.Recycle(); _cats.Remove(gone); }
        w.DeviceGrid = density;
        foreach (var cat in w.Cats)
        {
            if (Out(cat.X - 160, cat.X + 160)) continue;
            double detail = Detail(cat, density);
            var f = Frame(cat, w, detail);
            var (x0, y0, x1, y1) = f.Content;
            if (x1 < x0) continue;
            if (!_cats.TryGetValue(cat, out var k) || k.Version != f.Version)
            {
                if (k.Bmp is null || k.Bmp.Width != f.Width || k.Bmp.Height != f.Height) { k.Bmp?.Recycle(); k.Bmp = Pixels.New(f.Width, f.Height); }
                Pixels.Copy(f.Pixels, f.Width, f.Height, 0, 0, k.Bmp);
                _cats[cat] = k = (f.Version, k.Bmp);
            }
            float zoom = (float)(density / detail);
            c.Save();
            c.Translate(MathF.Round((float)f.WorldX * density), MathF.Round((float)f.WorldY * density));
            c.Scale(zoom, zoom);
            c.DrawBitmap(k.Bmp, -f.AnchorX, -f.AnchorY, zoom > 1 ? _soft : _plain);
            c.Restore();
        }
    }

    /// <summary>
    /// Picture pixels for each world unit a cat is drawn with. The 3D cats are drawn at their own number of pixels and enlarged by the
    /// graphics chip, which costs the battery less.
    /// </summary>
    public static double Detail(Cat c, double density) =>
        c.Model is { Smooth: true } m ? Math.Min(density, Math.Max(1, m.Scale / c.PixelUnits)) : density;

    /// <summary>The cat's picture for now, with the front of the box or tree it is in.</summary>
    public static CatFrame Frame(Cat cat, CatWorld w, double scale)
    {
        var f = cat.Render(scale);
        if (w.Furniture.FirstOrDefault(d => d.Occupant == cat) is { } box && Sprites.DecorFront(box, scale, w.Time) is { } front) f.Draw(front, box.X, box.Y);
        return f;
    }

    /// <summary>Hearts, Zs, dust, and what the cats say.</summary>
    public void Front(Canvas c, CatWorld w, double width)
    {
        foreach (var p in w.Particles) if (!Out(p.X - 20, p.X + 20)) Put(c, Sprites.Particle(p, density), p.X, p.Y);
        foreach (var cat in w.Cats)
        {
            if (cat.Box is not { } b || Out(b.X0, b.X1)) continue;
            if (cat.Bubble is { } say) Tag(c, say.Text, b.CenterX, b.Y0 - 10, width, say.Alpha, bubble: true);
            else if (cat.TagTime > 0) Tag(c, cat.Profile.Name, b.CenterX, b.Y0 - 4, width, Math.Min(1, cat.TagTime * 3), bubble: false);
        }
    }

    void Tag(Canvas c, string text, double x, double bottom, double width, double alpha, bool bubble)
    {
        _text.TextSize = (bubble ? 14.5f : 12.5f) * density;
        float w = _text.MeasureText(text) + 22 * density, h = (bubble ? 28 : 22) * density, r = h / 2;
        float left = (float)(_part?.X0 ?? 0) * density + w / 2 + 4 * density;
        float cx = Math.Clamp((float)x * density, left, Math.Max(left, left + (float)width * density - w - 8 * density));
        float y1 = (float)bottom * density, y0 = y1 - h;
        int a = (int)(255 * Math.Clamp(alpha, 0, 1));
        _fill.Color = bubble ? Paper : Ink; _fill.Alpha = bubble ? a : a * 3 / 4;
        c.DrawRoundRect(cx - w / 2, y0, cx + w / 2, y1, r, r, _fill);
        if (bubble)
        {
            _line.Color = Ink; _line.Alpha = a; _line.SetStyle(Paint.Style.Stroke);
            c.DrawRoundRect(cx - w / 2, y0, cx + w / 2, y1, r, r, _line);
        }
        _text.Color = bubble ? Ink : Paper; _text.Alpha = a;
        c.DrawText(text, cx, (y0 + y1) / 2 - (_text.Ascent() + _text.Descent()) / 2, _text);
    }

    /// <summary>How high above the ground anything of <see cref="Back"/> and <see cref="Front"/> reaches now (world units), 0 = nothing to draw.</summary>
    public static double Reach(CatWorld w, double floor, double view, double wide)
    {
        double top = floor;
        foreach (var d in w.Furniture) if (d.X + d.Width > view && d.X - d.Width < view + wide) top = Math.Min(top, d.Y - d.Height - 12);
        if (w.Bowl is not null) top = Math.Min(top, floor - 26);
        foreach (var b in w.Snow.Banks) top = Math.Min(top, b.Y - b.MaxDepth - 6);
        foreach (var p in w.Particles) top = Math.Min(top, p.Y - 20);
        foreach (var c in w.Cats)
            if (c.Box is { } b && (c.Bubble is not null || c.TagTime > 0)) top = Math.Min(top, b.Y0 - 44);
        return floor - top;
    }

    public void Dispose()
    {
        foreach (var b in _pool.Concat(_kept.Values.Select(k => k.Bmp)).Concat(_cats.Values.Select(k => k.Bmp)).Concat(_flakes.Values)) { b.Recycle(); b.Dispose(); }
        _pool.Clear(); _kept.Clear(); _cats.Clear(); _flakes.Clear();
    }
}
