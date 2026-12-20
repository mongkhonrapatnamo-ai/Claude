namespace CatPet.Engine;

/// <summary>Makes sprite packs: from the built-in drawn cat, or from pose-guide sheets an image AI redrew.</summary>
public static class ModelTools
{
    /// <summary>
    /// Draws every animation of the built-in cat with this profile into a new sprite pack, as a starting point for editing.
    /// Pixel style gives crisp 96×80 cells; anime gives smooth 384×320 cells. The coat, eye, nose and collar colours
    /// are listed in the recolour table, so the pack still follows colour changes in the profile.
    /// </summary>
    public static ModelPack ExportBuiltin(CatProfile profile, string id, string name, string author = "")
    {
        var p = profile.Sanitized();
        int m = p.IsAnime ? 4 : 1;
        var pack = ModelPack.CreateSprite(id, name, m);
        pack.Author = author;
        pack.Smooth = p.IsAnime;
        var seen = new HashSet<uint>();
        foreach (var a in BuiltinAnimations.All)
        {
            var frames = new List<uint[]>(a.Frames);
            for (int i = 0; i < a.Frames; i++)
            {
                var f = BuiltinAnimations.Render(p, a, i, m);
                foreach (var c in f) if (c >> 24 == 255) seen.Add(c & 0xFFFFFF);
                frames.Add(f);
            }
            pack.Animations[a.Name] = new SpriteAnimation
            {
                Name = a.Name, Frames = frames, Fps = a.Fps, Loop = a.Loop, Stride = a.Stride > 0 ? a.Stride * m : null,
            };
        }
        var pal = new Palette(p);
        foreach (var slot in ModelPack.Slots)
        {
            if (slot == "eye2" && !p.Hetero) continue;
            if (slot == "collar" && !p.CollarOn) continue;
            if (slot == "acc" && p.Hat == "none" && !p.Scarf) continue;
            uint rgb = SpriteSkin.SlotColor(pal, slot) & 0xFFFFFF;
            if (seen.Contains(rgb)) pack.Recolor.TryAdd(rgb, slot);
        }
        pack.Preview = Preview(pack);
        return pack;
    }

    /// <summary>A small PNG of the first idle frame at twice the size (crisp for pixel packs).</summary>
    public static byte[] Preview(ModelPack pack)
    {
        var a = pack.Resolve("idle");
        if (a is null) return new Bitmap32(1, 1).ToPng();
        int w = pack.CellW, h = pack.CellH, s = pack.Scale == 1 ? 2 : 1;
        var b = new Bitmap32(w * s, h * s);
        var f = a.Frames[0];
        for (int y = 0; y < h * s; y++)
            for (int x = 0; x < w * s; x++)
                b.Pixels[y * w * s + x] = f[y / s * w + x / s];
        return b.ToPng();
    }

    /// <summary>
    /// A pose-guide sheet ("1-move" … "5-people") for this cat, drawn as pixel art at 4× on magenta cells with a dark grid
    /// and a ground line: the picture to give an image AI to redraw. Works for any profile, so users can make guides for their own cat.
    /// </summary>
    public static Bitmap32 GuideSheet(CatProfile profile, string file)
    {
        const uint Key = 0xFFFF00FFu, Grid = 0xFF2A2A33u, Ground = 0xFFD000D0u;
        int Q = BuiltinAnimations.GuideScale, Gap = BuiltinAnimations.GuideGap, Cols = BuiltinAnimations.GuideCols;
        var sheetDef = BuiltinAnimations.Sheets.FirstOrDefault(s => s.File == file);
        if (sheetDef.Rows is null) throw new ArgumentException($"unknown guide sheet {file}", nameof(file));
        var p = profile.Sanitized();
        p.Style = "pixel";
        int cw = Raster.ArtW * Q, ch = Raster.ArtH * Q;
        var b = new Bitmap32(Gap + Cols * (cw + Gap), Gap + sheetDef.Rows.Length * (ch + Gap));
        Array.Fill(b.Pixels, Grid);
        void Fill(int x0, int y0, int x1, int y1, uint c)
        {
            for (int y = Math.Max(0, y0); y < Math.Min(b.Height, y1); y++)
                for (int x = Math.Max(0, x0); x < Math.Min(b.Width, x1); x++) b.Pixels[y * b.Width + x] = c;
        }
        for (int r = 0; r < sheetDef.Rows.Length; r++)
        {
            var (a, start) = BuiltinAnimations.ParseRow(sheetDef.Rows[r]);
            for (int c = 0; c < Cols; c++)
            {
                int x = Gap + c * (cw + Gap), y = Gap + r * (ch + Gap), i = start + c;
                Fill(x, y, x + cw, y + ch, Key);
                if (i >= a.Frames) continue;
                Fill(x, y + Raster.ArtOy * Q, x + cw, y + Raster.ArtOy * Q + 2, Ground);
                var f = BuiltinAnimations.Render(p, a, i, 1);
                for (int j = 0; j < Raster.ArtH; j++)
                    for (int k = 0; k < Raster.ArtW; k++)
                    {
                        uint s = f[j * Raster.ArtW + k], al = s >> 24;
                        if (al == 0) continue;
                        uint d = b.Pixels[(y + j * Q) * b.Width + x + k * Q], ia = 255 - al;
                        uint rr = Math.Min(255u, (s >> 16 & 255) + ((d >> 16 & 255) * ia + 127) / 255);
                        uint gg = Math.Min(255u, (s >> 8 & 255) + ((d >> 8 & 255) * ia + 127) / 255);
                        uint bb = Math.Min(255u, (s & 255) + ((d & 255) * ia + 127) / 255);
                        Fill(x + k * Q, y + j * Q, x + k * Q + Q, y + j * Q + Q, 0xFF000000u | rr << 16 | gg << 8 | bb);
                    }
            }
        }
        return b;
    }

    /// <summary>Guide sheet ids in order, with Thai titles.</summary>
    public static IReadOnlyList<(string File, string Thai)> GuideSheets => BuiltinAnimations.Sheets.Select(s => (s.File, s.Thai)).ToList();

    /// <summary>Notes from an import, in Thai, plus what was found.</summary>
    public sealed class ImportReport
    {
        public List<string> Notes { get; } = [];
        /// <summary>Frames found per animation.</summary>
        public Dictionary<string, int> Frames { get; } = [];
        /// <summary>The reduced palette (0xRRGGBB), for assigning recolour slots in the studio.</summary>
        public List<uint> Palette { get; } = [];
    }

    /// <summary>
    /// Builds a pixel sprite pack from redrawn pose-guide sheets (keys "1-move" … "5-people", values PNG bytes; any
    /// subset). The image may be a different size from the guide: the grid is found from the magenta cells. Each cell
    /// loses its magenta background, is shrunk to 96×80, the colours are reduced to at most <paramref name="maxColors"/>,
    /// and each frame is moved so it lines up with the matching frame of the built-in cat drawn with
    /// <paramref name="reference"/> (feet on the same line, centred the same way).
    /// </summary>
    public static (ModelPack Pack, ImportReport Report) ImportGuideSheets(
        IReadOnlyDictionary<string, byte[]> sheets, CatProfile reference, string id, string name, int maxColors = 32)
    {
        var rep = new ImportReport();
        var pack = ModelPack.CreateSprite(id, name, 1);
        var refP = reference.Sanitized();
        refP.Style = "pixel";
        var frames = new Dictionary<string, uint[]?[]>();
        foreach (var (file, thai, rows) in BuiltinAnimations.Sheets)
        {
            if (!sheets.TryGetValue(file, out var bytes)) continue;
            Bitmap32 img;
            try { img = PngReader.Decode(bytes, 8192); }
            catch (PngReader.FormatException e) { rep.Notes.Add($"ภาพ {file} ({thai}): {e.Message}"); continue; }
            var (xs, ys, exact) = FindGrid(img, BuiltinAnimations.GuideCols, rows.Length);
            if (!exact) rep.Notes.Add($"ภาพ {file} ({thai}): หาเส้นแบ่งช่องไม่ครบ จึงแบ่งตามสัดส่วนของภาพต้นแบบ ควรตรวจทุกเฟรม");
            for (int r = 0; r < rows.Length; r++)
            {
                var (a, start) = BuiltinAnimations.ParseRow(rows[r]);
                if (!frames.TryGetValue(a.Name, out var list)) frames[a.Name] = list = new uint[]?[a.Frames];
                for (int c = 0; c < BuiltinAnimations.GuideCols; c++)
                {
                    int i = start + c;
                    if (i >= a.Frames) continue;
                    var (x0, x1) = xs[c];
                    var (y0, y1) = ys[r];
                    int inx = Math.Max(1, (x1 - x0) / 40), iny = Math.Max(1, (y1 - y0) / 40);
                    var cell = img.Crop(x0 + inx, y0 + iny, Math.Max(1, x1 - x0 - 2 * inx), Math.Max(1, y1 - y0 - 2 * iny));
                    RemoveBackground(cell);
                    var small = Shrink(cell, Raster.ArtW, Raster.ArtH);
                    list[i] = Count(small) < 30 ? null : small.Pixels;
                }
            }
        }

        var all = frames.Values.SelectMany(l => l).Where(f => f is not null).Select(f => f!).ToList();
        if (all.Count == 0) throw new ModelPack.LoadException("ไม่พบแมวในภาพที่นำเข้าเลย ตรวจว่าพื้นหลังยังเป็นสีชมพูม่วง (#FF00FF)");
        var palette = ReducePalette(all, Math.Clamp(maxColors, 2, 64));
        rep.Palette.AddRange(palette);

        foreach (var a in BuiltinAnimations.All)
        {
            if (!frames.TryGetValue(a.Name, out var list)) continue;
            var got = new List<uint[]>();
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] is not { } f) { rep.Notes.Add($"ท่า {ModelPack.ThaiNames[a.Name]} เฟรม {i + 1}: ช่องว่างหรือหาแมวไม่เจอ จึงข้ามเฟรมนี้"); continue; }
                var refF = BuiltinAnimations.Render(refP, a, i, 1);
                var (dx, dy, ratio) = Align(f, refF, Raster.ArtW, Raster.ArtH);
                if (ratio is < .75 or > 1.33) rep.Notes.Add($"ท่า {ModelPack.ThaiNames[a.Name]} เฟรม {i + 1}: ขนาดต่างจากต้นแบบมาก ({ratio:0.00} เท่า)");
                got.Add(Shift(f, Raster.ArtW, Raster.ArtH, dx, dy));
            }
            if (got.Count == 0) continue;
            pack.Animations[a.Name] = new SpriteAnimation
            {
                Name = a.Name, Frames = got, Fps = a.Fps, Loop = a.Loop, Stride = a.Stride > 0 ? a.Stride : null,
            };
            rep.Frames[a.Name] = got.Count;
        }
        if (!pack.Animations.ContainsKey("idle"))
        {
            // A pack needs idle; borrow the first frame of whatever came in (usually sit) so the import is still usable.
            var first = pack.Animations.Values.First();
            pack.Animations["idle"] = new SpriteAnimation { Name = "idle", Frames = [first.Frames[0]], Fps = 1 };
            rep.Notes.Add($"ยังไม่มีท่ายืนเฉย ๆ จึงใช้เฟรมแรกของท่า{ModelPack.ThaiNames[first.Name]}แทนไปก่อน");
        }
        pack.Preview = Preview(pack);
        return (pack, rep);
    }

    // ---------------------------------------------------------------- grid

    static bool IsKey(uint c)
    {
        var (r, g, b, a) = PngReader.Unpack(c);
        return a > 128 && Math.Min(r, b) - g > 70 && Math.Abs(r - b) < 90;
    }

    /// <summary>Cell spans along x and y. Exact = the magenta runs matched the expected counts.</summary>
    internal static ((int, int)[] Xs, (int, int)[] Ys, bool Exact) FindGrid(Bitmap32 img, int cols, int rows)
    {
        int w = img.Width, h = img.Height;
        var colF = new double[w];
        var rowF = new double[h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (IsKey(img.Pixels[y * w + x])) { colF[x]++; rowF[y]++; }
        for (int x = 0; x < w; x++) colF[x] /= h;
        for (int y = 0; y < h; y++) rowF[y] /= w;
        var xs = Runs(colF, cols);
        var ys = Runs(rowF, rows);
        bool exact = xs is not null && ys is not null;
        // Fallback: the guide's own proportions (gap 8, cell 384×320 at 4×) stretched to this image.
        int gw = BuiltinAnimations.GuideGap + cols * (Raster.ArtW * BuiltinAnimations.GuideScale + BuiltinAnimations.GuideGap);
        int gh = BuiltinAnimations.GuideGap + rows * (Raster.ArtH * BuiltinAnimations.GuideScale + BuiltinAnimations.GuideGap);
        xs ??= Enumerable.Range(0, cols).Select(c => Span(c, Raster.ArtW * BuiltinAnimations.GuideScale, gw, w)).ToArray();
        ys ??= Enumerable.Range(0, rows).Select(r => Span(r, Raster.ArtH * BuiltinAnimations.GuideScale, gh, h)).ToArray();
        return (xs, ys, exact);
    }

    static (int, int) Span(int i, int cell, int total, int size)
    {
        double s = size / (double)total;
        int a = BuiltinAnimations.GuideGap + i * (cell + BuiltinAnimations.GuideGap);
        return ((int)Math.Round(a * s), (int)Math.Round((a + cell) * s));
    }

    /// <summary>The n widest runs where the magenta share is high, left to right; null when there are fewer.</summary>
    static (int, int)[]? Runs(double[] f, int n)
    {
        double peak = f.Max();
        if (peak <= 0) return null;
        double th = peak * .25;
        var runs = new List<(int, int)>();
        int start = -1;
        for (int i = 0; i <= f.Length; i++)
        {
            bool on = i < f.Length && f[i] >= th;
            if (on && start < 0) start = i;
            else if (!on && start >= 0) { runs.Add((start, i)); start = -1; }
        }
        if (runs.Count < n) return null;
        var widest = runs.OrderByDescending(r => r.Item2 - r.Item1).Take(n).OrderBy(r => r.Item1).ToArray();
        int minW = widest.Min(r => r.Item2 - r.Item1), maxW = widest.Max(r => r.Item2 - r.Item1);
        return minW * 2 < maxW ? null : widest;
    }

    // ---------------------------------------------------------------- background

    /// <summary>Clears the magenta background: everything magenta joined to the edge, strong magenta anywhere, and the pink fringe.</summary>
    internal static void RemoveBackground(Bitmap32 img)
    {
        int w = img.Width, h = img.Height;
        var px = img.Pixels;
        var bg = new bool[w * h];
        var stack = new Stack<int>();
        void Seed(int x, int y) { int k = y * w + x; if (!bg[k] && IsKey(px[k])) { bg[k] = true; stack.Push(k); } }
        for (int x = 0; x < w; x++) { Seed(x, 0); Seed(x, h - 1); }
        for (int y = 0; y < h; y++) { Seed(0, y); Seed(w - 1, y); }
        while (stack.Count > 0)
        {
            int k = stack.Pop(), x = k % w, y = k / w;
            if (x > 0) Seed(x - 1, y);
            if (x < w - 1) Seed(x + 1, y);
            if (y > 0) Seed(x, y - 1);
            if (y < h - 1) Seed(x, y + 1);
        }
        for (int k = 0; k < px.Length; k++)
        {
            var (r, g, b, a) = PngReader.Unpack(px[k]);
            if (bg[k] || a < 128 || (Math.Min(r, b) - g > 120 && Math.Abs(r - b) < 60)) bg[k] = true;
        }
        // Edge pixels blended with the background keep a magenta tint: drop those that touch the background.
        var fringe = new List<int>();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int k = y * w + x;
                if (bg[k]) continue;
                var (r, g, b, _) = PngReader.Unpack(px[k]);
                if (Math.Min(r, b) - g <= 40) continue;
                if ((x > 0 && bg[k - 1]) || (x < w - 1 && bg[k + 1]) || (y > 0 && bg[k - w]) || (y < h - 1 && bg[k + w])) fringe.Add(k);
            }
        foreach (var k in fringe) bg[k] = true;
        for (int k = 0; k < px.Length; k++) if (bg[k]) px[k] = 0;
    }

    // ---------------------------------------------------------------- shrink and palette

    /// <summary>Shrinks to w×h: each target pixel takes the most common colour of its block, or stays clear when the block is mostly clear.</summary>
    internal static Bitmap32 Shrink(Bitmap32 src, int w, int h)
    {
        var dst = new Bitmap32(w, h);
        var bins = new Dictionary<int, (int N, long R, long G, long B)>();
        for (int y = 0; y < h; y++)
        {
            int sy0 = y * src.Height / h, sy1 = Math.Max(sy0 + 1, (y + 1) * src.Height / h);
            for (int x = 0; x < w; x++)
            {
                int sx0 = x * src.Width / w, sx1 = Math.Max(sx0 + 1, (x + 1) * src.Width / w);
                bins.Clear();
                int solid = 0, total = 0;
                for (int j = sy0; j < sy1; j++)
                    for (int i = sx0; i < sx1; i++)
                    {
                        total++;
                        uint c = src.Pixels[j * src.Width + i];
                        if (c >> 24 < 128) continue;
                        solid++;
                        var (r, g, b, _) = PngReader.Unpack(c);
                        int key = (r >> 4) << 8 | (g >> 4) << 4 | (b >> 4);
                        var v = bins.GetValueOrDefault(key);
                        bins[key] = (v.N + 1, v.R + r, v.G + g, v.B + b);
                    }
                if (solid * 2 < total || bins.Count == 0) continue;
                var best = bins.Values.MaxBy(v => v.N);
                dst.Pixels[y * w + x] = PngReader.Pack((int)(best.R / best.N), (int)(best.G / best.N), (int)(best.B / best.N), 255);
            }
        }
        return dst;
    }

    static int Count(Bitmap32 b) => b.Pixels.Count(c => c >> 24 != 0);

    /// <summary>Median-cut palette over all frames, then every pixel snaps to its nearest palette colour (in place).</summary>
    internal static List<uint> ReducePalette(List<uint[]> frames, int max)
    {
        var counts = new Dictionary<uint, int>();
        foreach (var f in frames)
            foreach (var c in f)
                if (c >> 24 != 0) counts[c & 0xFFFFFF] = counts.GetValueOrDefault(c & 0xFFFFFF) + 1;
        List<uint> pal;
        if (counts.Count <= max) pal = [.. counts.Keys];
        else
        {
            var boxes = new List<List<(uint C, int N)>> { counts.Select(kv => (kv.Key, kv.Value)).ToList() };
            while (boxes.Count < max)
            {
                var (box, ch) = boxes.Where(b => b.Count > 1).Select(b => (b, Widest(b))).OrderByDescending(t => t.Item2.Range).Select(t => (t.b, t.Item2.Ch)).FirstOrDefault();
                if (box is null) break;
                box.Sort((a, b) => Chan(a.C, ch).CompareTo(Chan(b.C, ch)));
                long half = box.Sum(e => (long)e.N) / 2, acc = 0;
                int cut = 1;
                for (int i = 0; i < box.Count - 1; i++) { acc += box[i].N; if (acc >= half) { cut = i + 1; break; } }
                boxes.Remove(box);
                boxes.Add(box.GetRange(0, cut));
                boxes.Add(box.GetRange(cut, box.Count - cut));
            }
            pal = boxes.Select(b =>
            {
                long n = b.Sum(e => (long)e.N), r = 0, g = 0, bl = 0;
                foreach (var (c, k) in b) { r += (c >> 16 & 255) * k; g += (c >> 8 & 255) * k; bl += (c & 255) * k; }
                return (uint)(r / n) << 16 | (uint)(g / n) << 8 | (uint)(bl / n);
            }).ToList();
        }
        var near = new Dictionary<uint, uint>();
        foreach (var f in frames)
            for (int i = 0; i < f.Length; i++)
            {
                uint c = f[i];
                if (c >> 24 == 0) continue;
                uint rgb = c & 0xFFFFFF;
                if (!near.TryGetValue(rgb, out var to))
                {
                    to = pal.MinBy(p => Dist(p, rgb));
                    near[rgb] = to;
                }
                f[i] = 0xFF000000u | to;
            }
        return pal;
    }

    static int Chan(uint c, int ch) => (int)(c >> (16 - 8 * ch) & 255);

    static (int Ch, int Range) Widest(List<(uint C, int N)> b)
    {
        int best = 0, range = -1;
        for (int ch = 0; ch < 3; ch++)
        {
            int lo = 255, hi = 0;
            foreach (var (c, _) in b) { int v = Chan(c, ch); lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            if (hi - lo > range) { range = hi - lo; best = ch; }
        }
        return (best, range);
    }

    static int Dist(uint a, uint b)
    {
        int dr = (int)(a >> 16 & 255) - (int)(b >> 16 & 255), dg = (int)(a >> 8 & 255) - (int)(b >> 8 & 255), db = (int)(a & 255) - (int)(b & 255);
        return 2 * dr * dr + 4 * dg * dg + 3 * db * db;
    }

    // ---------------------------------------------------------------- alignment

    static (int X0, int Y0, int X1, int Y1)? Bounds(uint[] f, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (f[y * w + x] >> 24 != 0) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        return x1 < 0 ? null : (x0, y0, x1, y1);
    }

    /// <summary>Shift that puts the frame's bottom on the reference's bottom and its centre on the reference's centre, and the size ratio.</summary>
    internal static (int Dx, int Dy, double Ratio) Align(uint[] f, uint[] reference, int w, int h)
    {
        if (Bounds(f, w, h) is not { } a || Bounds(reference, w, h) is not { } r) return (0, 0, 1);
        int dx = (int)Math.Round((r.X0 + r.X1) / 2.0 - (a.X0 + a.X1) / 2.0), dy = r.Y1 - a.Y1;
        double ratio = Math.Sqrt((a.X1 - a.X0 + 1.0) * (a.Y1 - a.Y0 + 1) / ((r.X1 - r.X0 + 1.0) * (r.Y1 - r.Y0 + 1)));
        return (dx, dy, ratio);
    }

    internal static uint[] Shift(uint[] f, int w, int h, int dx, int dy)
    {
        if (dx == 0 && dy == 0) return f;
        var o = new uint[f.Length];
        for (int y = 0; y < h; y++)
        {
            int sy = y - dy;
            if (sy < 0 || sy >= h) continue;
            for (int x = 0; x < w; x++)
            {
                int sx = x - dx;
                if (sx >= 0 && sx < w) o[y * w + x] = f[sy * w + sx];
            }
        }
        return o;
    }
}
