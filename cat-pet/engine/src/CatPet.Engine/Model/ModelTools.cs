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

    /// <summary>Guide sheet ids in order, with Thai titles (see <see cref="GuideSheetTitles"/> for the current language).</summary>
    public static IReadOnlyList<(string File, string Thai)> GuideSheets => BuiltinAnimations.Sheets.Select(s => (s.File, s.Thai)).ToList();

    /// <summary>Guide sheet ids in order, with titles in the current <see cref="Lang"/>.</summary>
    public static IReadOnlyList<(string File, string Title)> GuideSheetTitles =>
        BuiltinAnimations.Sheets.Select(s => (s.File, BuiltinAnimations.SheetTitle(s.File))).ToList();

    /// <summary>Notes from an import, in the current <see cref="Lang"/>, plus what was found.</summary>
    public sealed class ImportReport
    {
        public List<string> Notes { get; } = [];
        /// <summary>Frames found per animation.</summary>
        public Dictionary<string, int> Frames { get; } = [];
        /// <summary>The reduced palette (0xRRGGBB), for assigning recolour slots in the studio.</summary>
        public List<uint> Palette { get; } = [];
        /// <summary>Size of the redrawn cat compared with the built-in one (1 = same).</summary>
        public double SizeRatio { get; set; } = 1;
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
        var cuts = new Dictionary<string, Bitmap32?[]>();
        var refs = new Dictionary<(string, int), uint[]>();
        uint[] RefFrame(string anim, int i) =>
            refs.TryGetValue((anim, i), out var f) ? f : refs[(anim, i)] = BuiltinAnimations.Render(refP, BuiltinAnimations.Get(anim), i, 1);
        int fitW = Raster.ArtW - 2, fitH = Raster.ArtH - 2;
        var found = new List<(string File, string Title, List<(string Anim, int Index, Bitmap32 Cell)> Cells, double? Pitch, double Fit, double? Scale)>();
        foreach (var (file, _, rows) in BuiltinAnimations.Sheets)
        {
            var title = BuiltinAnimations.SheetTitle(file);
            if (!sheets.TryGetValue(file, out var bytes)) continue;
            Bitmap32 img;
            try { img = PngReader.Decode(bytes, 8192); }
            catch (PngReader.FormatException e) { rep.Notes.Add(Lang.T($"Sheet {file} ({title}): {e.Message}", $"ภาพ {file} ({title}): {e.Message}")); continue; }
            var (xs, ys, exact) = FindGrid(img, BuiltinAnimations.GuideCols, rows.Length);
            if (!exact) rep.Notes.Add(Lang.T(
                $"Sheet {file} ({title}): could not find every grid line, so the cells follow the guide's proportions. Check every frame",
                $"ภาพ {file} ({title}): หาเส้นแบ่งช่องไม่ครบ จึงแบ่งตามสัดส่วนของภาพต้นแบบ ควรตรวจทุกเฟรม"));
            var cells = new List<(string Anim, int Index, Bitmap32 Cell)>();
            for (int r = 0; r < rows.Length; r++)
            {
                var (a, start) = BuiltinAnimations.ParseRow(rows[r]);
                if (!cuts.ContainsKey(a.Name)) cuts[a.Name] = new Bitmap32?[a.Frames];
                for (int c = 0; c < BuiltinAnimations.GuideCols; c++)
                {
                    int i = start + c;
                    if (i >= a.Frames) continue;
                    var (x0, x1) = xs[c];
                    var (y0, y1) = ys[r];
                    int inx = Math.Max(1, (x1 - x0) / 40), iny = Math.Max(1, (y1 - y0) / 40);
                    var cell = img.Crop(x0 + inx, y0 + iny, Math.Max(1, x1 - x0 - 2 * inx), Math.Max(1, y1 - y0 - 2 * iny));
                    RemoveBackground(cell);
                    cells.Add((a.Name, i, cell));
                }
            }
            if (cells.Count == 0) continue;
            double fit = cells.Max(c => Math.Max(c.Cell.Width / (double)fitW, c.Cell.Height / (double)fitH));
            found.Add((file, title, cells, EstimatePitch(cells.Select(c => c.Cell).ToList()), fit, SheetScale(cells, RefFrame)));
        }

        // One AI pixel becomes one art pixel when the AI kept a pixel grid (found from the outline thickness);
        // otherwise the whole cell is fitted into the 96×80 canvas. The proportions are kept either way.
        // (Fine-tuning the pitch by edge alignment was tried: AI pixel grids drift too much for it to beat the outline measure.)
        // Sheets drawn separately can use different pixel sizes for a cat of the same size, so every sheet is brought to
        // one size compared with the built-in cat: the coarsest sheet keeps its pixels, finer ones are shrunk a bit more.
        var (choice, keyIndex) = MatchSheets(found.Select(s => (s.Pitch, s.Scale)).ToList());
        string unitSheet = keyIndex >= 0 ? found[keyIndex].File : "";
        for (int si = 0; si < found.Count; si++)
        {
            var (file, title, cells, est, fit, _) = found[si];
            double p = choice[si].P ?? fit;
            bool matched = choice[si].Matched, native = est is not null && !matched;
            List<Bitmap32?> got = [];
            bool squeezed = false;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                got = cells.Select(c => Trim(ShrinkBy(c.Cell, p))).ToList();
                int mw = got.Max(g => g?.Width ?? 0), mh = got.Max(g => g?.Height ?? 0);
                if (mw <= fitW && mh <= fitH) break;
                p *= Math.Max(mw / (double)fitW, mh / (double)fitH) * 1.02;
                native = false; squeezed = true;
            }
            rep.Notes.Add(native
                ? Lang.T($"Sheet {file} ({title}): the AI's pixels are about {p:0.0} px wide, so it was shrunk to make one AI pixel one cat pixel",
                         $"ภาพ {file} ({title}): พิกเซลของ AI กว้างประมาณ {p:0.0} จุด ย่อให้หนึ่งพิกเซลของ AI เป็นหนึ่งพิกเซลของแมว")
                : matched && !squeezed
                    ? est is null
                        ? Lang.T($"Sheet {file} ({title}): could not measure the AI's pixels, so it was shrunk {p:0.0}× to make the cat the same size as in sheet {unitSheet}",
                                 $"ภาพ {file} ({title}): หาขนาดพิกเซลของ AI ไม่ได้ จึงย่อ {p:0.0} เท่าให้แมวตัวเท่ากับในภาพ {unitSheet}")
                        : Lang.T($"Sheet {file} ({title}): the AI drew bigger or smaller pixels than in sheet {unitSheet} (about {est:0.0} px), so it was shrunk {p:0.0}× to keep the cat the same size in every sheet. Some small details may be lost",
                                 $"ภาพ {file} ({title}): AI วาดพิกเซลขนาดต่างจากภาพ {unitSheet} (ประมาณ {est:0.0} จุด) จึงย่อ {p:0.0} เท่าให้แมวตัวเท่ากันทุกภาพ รายละเอียดเล็ก ๆ อาจหายบ้าง")
                    : Lang.T($"Sheet {file} ({title}): the whole sheet was shrunk {p:0.0}× to fit the cat in its cells (same proportions)",
                             $"ภาพ {file} ({title}): ย่อทั้งภาพ {p:0.0} เท่าให้แมวพอดีช่อง (สัดส่วนเดิม)"));
            for (int k = 0; k < cells.Count; k++) cuts[cells[k].Anim][cells[k].Index] = got[k];
        }

        var all = cuts.Values.SelectMany(l => l).Where(f => f is not null).Select(f => f!.Pixels).ToList();
        if (all.Count == 0) throw new ModelPack.LoadException(Lang.T(
            "No cat was found in the imported pictures. Check that the background is still magenta (#FF00FF)",
            "ไม่พบแมวในภาพที่นำเข้าเลย ตรวจว่าพื้นหลังยังเป็นสีชมพูม่วง (#FF00FF)"));
        var palette = ReducePalette(all, Math.Clamp(maxColors, 2, 64));
        rep.Palette.AddRange(palette);

        // How much bigger the redrawn cat is than the built-in one (median over frames), to keep the on-screen size.
        var ratios = new List<double>();
        foreach (var (anim, list) in cuts)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] is not { } f) continue;
                if (Bounds(RefFrame(anim, i), Raster.ArtW, Raster.ArtH) is { } rb)
                    ratios.Add(Math.Sqrt(f.Width * (double)f.Height / ((rb.X1 - rb.X0 + 1.0) * (rb.Y1 - rb.Y0 + 1))));
            }
        }
        ratios.Sort();
        double ratio = ratios.Count > 0 ? ratios[ratios.Count / 2] : 1;
        pack.PixelSize = Math.Clamp(Math.Round(3 / ratio), 1, 4);
        rep.SizeRatio = ratio;
        if (Math.Abs(ratio - 1) > .15)
            rep.Notes.Add(Lang.T(
                $"The redrawn cat is {ratio:0.00}× the size of the guide cat, so the on-screen pixel size is set to {pack.PixelSize:0} (was 3) to keep it about the same size",
                $"แมวที่วาดใหม่ใหญ่เป็น {ratio:0.00} เท่าของต้นแบบ จึงตั้งขนาดพิกเซลบนจอเป็น {pack.PixelSize:0} (เดิม 3) ให้ตัวบนจอใกล้ขนาดเดิม"));

        foreach (var a in BuiltinAnimations.All)
        {
            if (!cuts.TryGetValue(a.Name, out var list)) continue;
            var frames = new List<uint[]>();
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] is not { } f)
                {
                    rep.Notes.Add(Lang.T($"Pose {ModelPack.PoseNames[a.Name]}, frame {i + 1}: the cell is empty or has no cat, so this frame was skipped",
                                         $"ท่า {ModelPack.PoseNames[a.Name]} เฟรม {i + 1}: ช่องว่างหรือหาแมวไม่เจอ จึงข้ามเฟรมนี้"));
                    continue;
                }
                frames.Add(Place(f, refs[(a.Name, i)]));
            }
            if (frames.Count == 0) continue;
            pack.Animations[a.Name] = new SpriteAnimation
            {
                Name = a.Name, Frames = frames, Fps = a.Fps, Loop = a.Loop, Stride = a.Stride > 0 ? Math.Round(a.Stride * ratio, 1) : null,
            };
            rep.Frames[a.Name] = frames.Count;
        }
        if (!pack.Animations.ContainsKey("idle"))
        {
            // A pack needs idle; borrow the first frame of whatever came in (usually sit) so the import is still usable.
            var first = pack.Animations.Values.First();
            pack.Animations["idle"] = new SpriteAnimation { Name = "idle", Frames = [first.Frames[0]], Fps = 1 };
            rep.Notes.Add(Lang.T($"There is no {ModelPack.PoseNames["idle"]} pose yet, so the first frame of {ModelPack.PoseNames[first.Name]} stands in for now",
                                 $"ยังไม่มีท่ายืนเฉย ๆ จึงใช้เฟรมแรกของท่า{ModelPack.PoseNames[first.Name]}แทนไปก่อน"));
        }
        pack.Preview = Preview(pack);
        return (pack, rep);
    }

    /// <summary>
    /// How much to shrink each sheet (null = fit the cell) so the cat comes out the same size in every sheet. Each sheet
    /// gives its AI pixel size (Pitch, null when unclear) and its image pixels per built-in-cat pixel (Scale). The first
    /// sheet in guide order with both sets the size and keeps one AI pixel per cat pixel: sheets are drawn and checked
    /// in that order, and a later sheet's pixel size can be misread (blurred JPEG, outlines drawn two pixels thick), so
    /// a later sheet never moves the first. Another sheet keeps its own pixels when that lands within 6% of the same
    /// size, and otherwise is shrunk to match (Matched). KeyIndex is the sheet that set the size, or -1.
    /// </summary>
    internal static ((double? P, bool Matched)[] Choice, int KeyIndex) MatchSheets(IReadOnlyList<(double? Pitch, double? Scale)> sheets)
    {
        var choice = sheets.Select(s => (s.Pitch, false)).ToArray();
        int key = -1;
        for (int i = 0; i < sheets.Count && key < 0; i++)
            if (sheets[i] is { Pitch: > 0, Scale: > 0 }) key = i;
        if (key < 0 || sheets.Count < 2) return (choice, key);
        double unit = sheets[key].Scale!.Value / sheets[key].Pitch!.Value;
        for (int i = 0; i < sheets.Count; i++)
        {
            if (i == key || sheets[i].Scale is not > 0) continue;
            double want = sheets[i].Scale!.Value / unit;
            if (sheets[i].Pitch is not { } p || Math.Abs(want / p - 1) > .06) choice[i] = (want, true);
        }
        return (choice, key);
    }

    /// <summary>
    /// How many image pixels of this sheet stand for one pixel of the built-in cat: the median, over the cells, of the
    /// cat's size in the image against the matching built-in frame. Null when no cell can be measured.
    /// </summary>
    static double? SheetScale(List<(string Anim, int Index, Bitmap32 Cell)> cells, Func<string, int, uint[]> refFrame)
    {
        var s = new List<double>();
        foreach (var (anim, i, cell) in cells)
        {
            if (Count(cell) < 30 || Bounds(cell.Pixels, cell.Width, cell.Height) is not { } cb) continue;
            if (Bounds(refFrame(anim, i), Raster.ArtW, Raster.ArtH) is not { } rb) continue;
            s.Add(Math.Sqrt((cb.X1 - cb.X0 + 1.0) * (cb.Y1 - cb.Y0 + 1) / ((rb.X1 - rb.X0 + 1.0) * (rb.Y1 - rb.Y0 + 1))));
        }
        if (s.Count == 0) return null;
        s.Sort();
        return s[s.Count / 2];
    }

    /// <summary>Puts a trimmed cat on a 96×80 canvas: same bottom as the built-in frame, centred on its centre.</summary>
    static uint[] Place(Bitmap32 cut, uint[] reference)
    {
        int W = Raster.ArtW, H = Raster.ArtH;
        var o = new uint[W * H];
        int x0, y0;
        if (Bounds(reference, W, H) is { } r)
        {
            x0 = (int)Math.Round((r.X0 + r.X1 + 1) / 2.0 - cut.Width / 2.0);
            y0 = r.Y1 + 1 - cut.Height;
        }
        else { x0 = (W - cut.Width) / 2; y0 = Raster.ArtOy - cut.Height; }
        x0 = Math.Clamp(x0, 0, Math.Max(0, W - cut.Width));
        y0 = Math.Clamp(y0, 0, Math.Max(0, H - cut.Height));
        for (int y = 0; y < cut.Height && y0 + y < H; y++)
            for (int x = 0; x < cut.Width && x0 + x < W; x++)
                o[(y0 + y) * W + x0 + x] = cut.Pixels[y * cut.Width + x];
        return o;
    }

    /// <summary>The smallest image holding every visible pixel, or null when almost nothing is left.</summary>
    static Bitmap32? Trim(Bitmap32 b)
    {
        if (Count(b) < 30 || Bounds(b.Pixels, b.Width, b.Height) is not { } r) return null;
        return b.Crop(r.X0, r.Y0, r.X1 - r.X0 + 1, r.Y1 - r.Y0 + 1);
    }

    // ---------------------------------------------------------------- AI pixel grid

    static bool IsOutline(uint c)
    {
        if (c >> 24 < 200) return false;
        var (r, g, b, _) = PngReader.Unpack(c);
        return r + g + b < 210;
    }

    /// <summary>The AI's pixel size, from how thick the dark outline is (most outlines are one pixel). Null when unclear.</summary>
    internal static double? EstimatePitch(List<Bitmap32> cells)
    {
        var hist = new int[24];
        foreach (var c in cells)
        {
            for (int y = 0; y < c.Height; y++)
            {
                int run = 0;
                for (int x = 0; x <= c.Width; x++)
                {
                    if (x < c.Width && IsOutline(c.Pixels[y * c.Width + x])) { run++; continue; }
                    if (run is > 0 and < 24) hist[run]++;
                    run = 0;
                }
            }
            for (int x = 0; x < c.Width; x++)
            {
                int run = 0;
                for (int y = 0; y <= c.Height; y++)
                {
                    if (y < c.Height && IsOutline(c.Pixels[y * c.Width + x])) { run++; continue; }
                    if (run is > 0 and < 24) hist[run]++;
                    run = 0;
                }
            }
        }
        int m = 2;
        for (int i = 2; i < 20; i++) if (hist[i] > hist[m]) m = i;
        long total = hist.Sum(v => (long)v);
        if (hist[m] < 80 || hist[m] < total * .15) return null;
        double num = 0, den = 0;
        for (int i = m - 1; i <= m + 1; i++) { num += i * (double)hist[i]; den += hist[i]; }
        return num / den;
    }

    /// <summary>Colour change between neighbouring columns (Axis 0) or rows (axis 1); index k = between k and k+1.</summary>
    static double[] Edges(Bitmap32 b, int axis)
    {
        int n = axis == 0 ? b.Width : b.Height, m = axis == 0 ? b.Height : b.Width;
        var e = new double[Math.Max(0, n - 1)];
        for (int k = 0; k < n - 1; k++)
        {
            double s = 0;
            for (int t = 0; t < m; t++)
            {
                uint c1 = axis == 0 ? b.Pixels[t * b.Width + k] : b.Pixels[k * b.Width + t];
                uint c2 = axis == 0 ? b.Pixels[t * b.Width + k + 1] : b.Pixels[(k + 1) * b.Width + t];
                if (c1 == c2) continue;
                s += Math.Abs((int)(c1 >> 24) - (int)(c2 >> 24)) + Math.Abs((int)(c1 >> 16 & 255) - (int)(c2 >> 16 & 255))
                   + Math.Abs((int)(c1 >> 8 & 255) - (int)(c2 >> 8 & 255)) + Math.Abs((int)(c1 & 255) - (int)(c2 & 255));
            }
            e[k] = s;
        }
        return e;
    }

    /// <summary>Best block offset for pitch p along one axis, and how strongly block borders sit on colour changes.</summary>
    static (double Offset, double Score) Phase(double[] e, double p)
    {
        double best = -1, bo = 0;
        for (double o = 0; o < p; o += .25)
        {
            double s = 0; int n = 0;
            for (double x = o + p; x < e.Length + 1; x += p) { int k = (int)Math.Floor(x) - 1; if (k >= 0 && k < e.Length) { s += e[k]; n++; } }
            if (n == 0) continue;
            s /= n;
            if (s > best) { best = s; bo = o; }
        }
        return (bo, Math.Max(0, best));
    }

    /// <summary>
    /// Shrinks by pitch p with the block grid shifted to sit on the AI's pixel borders. Each new pixel takes the most
    /// common colour from the middle of its block (edges of AI pixels are often blurred), or stays clear.
    /// </summary>
    internal static Bitmap32 ShrinkBy(Bitmap32 src, double p)
    {
        var (ox, _) = Phase(Edges(src, 0), p);
        var (oy, _) = Phase(Edges(src, 1), p);
        int w = Math.Max(1, (int)Math.Floor((src.Width - ox) / p)), h = Math.Max(1, (int)Math.Floor((src.Height - oy) / p));
        var dst = new Bitmap32(w, h);
        var bins = new Dictionary<int, (int N, long R, long G, long B)>();
        double inner = p >= 3 ? .25 : 0;   // skip the outer quarter of each block when blocks are big enough
        for (int y = 0; y < h; y++)
        {
            int sy0 = (int)Math.Floor(oy + (y + inner) * p), sy1 = Math.Max(sy0 + 1, (int)Math.Ceiling(oy + (y + 1 - inner) * p));
            for (int x = 0; x < w; x++)
            {
                int sx0 = (int)Math.Floor(ox + (x + inner) * p), sx1 = Math.Max(sx0 + 1, (int)Math.Ceiling(ox + (x + 1 - inner) * p));
                bins.Clear();
                int solid = 0, total = 0;
                for (int j = sy0; j < Math.Min(sy1, src.Height); j++)
                    for (int i = sx0; i < Math.Min(sx1, src.Width); i++)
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
                if (total == 0 || solid * 2 <= total || bins.Count == 0) continue;
                var best = bins.Values.MaxBy(v => v.N);
                dst.Pixels[y * w + x] = PngReader.Pack((int)(best.R / best.N), (int)(best.G / best.N), (int)(best.B / best.N), 255);
            }
        }
        return dst;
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

    /// <summary>
    /// The n cells along one axis, left to right, from the share of magenta per line; null when they can't be found.
    /// A cat that fills most of its cell's width leaves little magenta on its lines, which can split a cell in two at a
    /// high threshold, so lower thresholds are tried until the n widest runs look like one row of cells: about the same
    /// size (within 25% of their median) with nothing sizeable left over. Grid lines hold no magenta at all.
    /// </summary>
    internal static (int, int)[]? Runs(double[] f, int n)
    {
        double peak = f.Max();
        if (peak <= 0) return null;
        foreach (double share in new[] { .25, .1, .04 })
        {
            double th = peak * share;
            var runs = new List<(int, int)>();
            int start = -1;
            for (int i = 0; i <= f.Length; i++)
            {
                bool on = i < f.Length && f[i] >= th;
                if (on && start < 0) start = i;
                else if (!on && start >= 0) { runs.Add((start, i)); start = -1; }
            }
            if (runs.Count < n) continue;
            var byWidth = runs.OrderByDescending(r => r.Item2 - r.Item1).ToList();
            var widest = byWidth.Take(n).OrderBy(r => r.Item1).ToArray();
            var widths = widest.Select(r => (double)(r.Item2 - r.Item1)).OrderBy(v => v).ToArray();
            double median = widths[widths.Length / 2];
            bool even = widths[0] >= median * .8 && widths[^1] <= median * 1.25;
            bool nothingLeft = byWidth.Count == n || byWidth[n].Item2 - byWidth[n].Item1 < median * .25;
            if (even && nothingLeft) return widest;
        }
        return null;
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
}
