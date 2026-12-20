using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using CatPet.Engine;

namespace CatPet.Engine.Tests;

public class ModelPackTests
{
    static ModelPack Moji() => ModelTools.ExportBuiltin(new CatProfile(), "moji-pixel", "โมจิ (พิกเซล)", "test");

    static byte[] Zip(params (string Name, byte[] Data)[] entries)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var (n, d) in entries)
                using (var s = z.CreateEntry(n).Open()) s.Write(d);
        return ms.ToArray();
    }

    static byte[] MinimalPackJson(string extra = "") => Encoding.UTF8.GetBytes(
        "{\"format\":1,\"id\":\"tiny\",\"name\":\"tiny\",\"animations\":{\"idle\":{\"sheet\":\"idle.png\",\"frames\":1}}" + extra + "}");

    static byte[] BlankCell() => new Bitmap32(96, 80).ToPng();

    // ---------------------------------------------------------------- PNG reader

    [Fact]
    public void PngRoundTripsOpaqueAndClearPixels()
    {
        var b = new Bitmap32(5, 3);
        b[0, 0] = 0xFFFF0000; b[4, 2] = 0xFF00FF00; b[2, 1] = 0xFF123456;
        var back = PngReader.Decode(b.ToPng());
        Assert.Equal(b.Pixels, back.Pixels);
    }

    static byte[] RawPng(int w, int h, int type, int depth, byte[][] rows, byte[]? plte = null, byte[]? trns = null)
    {
        static void Chunk(Stream s, string t, byte[] d)
        {
            var len = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(len, d.Length); s.Write(len);
            s.Write(Encoding.ASCII.GetBytes(t)); s.Write(d); s.Write(new byte[4]);
        }
        using var ms = new MemoryStream();
        ms.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, w); BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
        ihdr[8] = (byte)depth; ihdr[9] = (byte)type;
        Chunk(ms, "IHDR", ihdr);
        if (plte is not null) Chunk(ms, "PLTE", plte);
        if (trns is not null) Chunk(ms, "tRNS", trns);
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true))
            foreach (var r in rows) { z.WriteByte(1); /* Sub filter */ z.Write(r); }
        Chunk(ms, "IDAT", raw.ToArray());
        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    [Fact]
    public void PngReadsIndexedTwoBitWithTransparency()
    {
        // 4 pixels: indices 0,1,2,3 packed in one byte, stored with the Sub filter (byte - previous byte; one byte per row).
        byte[] row = [0b00_01_10_11];
        var png = RawPng(4, 1, 3, 2, [row], plte: [255, 0, 0, 0, 255, 0, 0, 0, 255, 9, 9, 9], trns: [255, 255, 255, 0]);
        var b = PngReader.Decode(png);
        Assert.Equal([0xFFFF0000u, 0xFF00FF00u, 0xFF0000FFu, 0u], b.Pixels);
    }

    [Fact]
    public void PngReadsGrayAndRgbSixteenBit()
    {
        var gray = PngReader.Decode(RawPng(2, 1, 0, 8, [[10, 20]]));   // Sub: 10, 10+20
        Assert.Equal([0xFF0A0A0Au, 0xFF1E1E1Eu], gray.Pixels);
        var rgb16 = PngReader.Decode(RawPng(1, 1, 2, 16, [[0xAB, 0, 0x12, 0, 0x34, 0]]));
        Assert.Equal(0xFFAB1234u, rgb16.Pixels[0]);
    }

    [Fact]
    public void PngRefusesHugeAndInterlacedImages()
    {
        var big = RawPng(5000, 1, 0, 8, [new byte[5000]]);
        Assert.Throws<PngReader.FormatException>(() => PngReader.Decode(big));
        var inter = RawPng(1, 1, 0, 8, [[0]]);
        inter[8 + 8 + 12] = 1; // interlace byte in IHDR
        Assert.Throws<PngReader.FormatException>(() => PngReader.Decode(inter));
        Assert.Throws<PngReader.FormatException>(() => PngReader.Decode([1, 2, 3]));
    }

    // ---------------------------------------------------------------- export and round trips

    [Fact]
    public void BuiltinExportHasEveryAnimationAndRecolourTable()
    {
        var p = Moji();
        Assert.Equal(ModelPack.AnimationNames.Order(), p.Animations.Keys.Order());
        Assert.Equal(8, p.Animations["walk"].Frames.Count);
        Assert.Equal(10, p.Animations["walk"].Stride);
        Assert.Contains("base", p.Recolor.Values);
        Assert.Contains("eye", p.Recolor.Values);
        Assert.DoesNotContain("eye2", p.Recolor.Values); // Moji's eyes match
        Assert.All(p.Animations.Values.SelectMany(a => a.Frames), f => Assert.Contains(f, c => c >> 24 != 0));
        Assert.NotNull(p.Preview);
    }

    [Fact]
    public void AnimeExportUsesSmoothLargeCells()
    {
        var p = ModelTools.ExportBuiltin(CatProfile.DefaultMali(), "mali", "มะลิ");
        Assert.Equal(4, p.Scale);
        Assert.True(p.Smooth);
        Assert.Equal(384 * 320, p.Animations["idle"].Frames[0].Length);
    }

    [Fact]
    public void FolderAndZipRoundTripKeepEverything()
    {
        var p = Moji();
        p.Animations["sit"].Durations = [100, 200, 300, 400];
        p.Animations["idle"].Offsets = [(1, 0), (0, 0), (0, -1), (2, 2)];
        var dir = Path.Combine(Path.GetTempPath(), "catpack-" + Guid.NewGuid().ToString("N"));
        try
        {
            p.SaveFolder(dir);
            var a = ModelPack.LoadFolder(dir);
            using var ms = new MemoryStream();
            p.SaveZip(ms);
            ms.Position = 0;
            var b = ModelPack.LoadZip(ms);
            foreach (var q in new[] { a, b })
            {
                Assert.Empty(q.Warnings);
                Assert.Equal(p.Id, q.Id);
                Assert.Equal(p.Name, q.Name);
                Assert.Equal(p.Author, q.Author);
                Assert.Equal(p.Recolor, q.Recolor);
                Assert.Equal(p.Animations.Keys.Order(), q.Animations.Keys.Order());
                foreach (var (n, an) in p.Animations)
                {
                    Assert.Equal(an.Frames.Count, q.Animations[n].Frames.Count);
                    for (int i = 0; i < an.Frames.Count; i++) Assert.Equal(an.Frames[i], q.Animations[n].Frames[i]);
                    Assert.Equal(an.Loop, q.Animations[n].Loop);
                    Assert.Equal(an.Stride, q.Animations[n].Stride);
                }
                Assert.Equal(p.Animations["sit"].Durations, q.Animations["sit"].Durations);
                Assert.Equal(p.Animations["idle"].Offsets, q.Animations["idle"].Offsets);
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void BuiltinKindPackSharesALook()
    {
        var look = CatProfile.DefaultMali();
        var p = new ModelPack { Kind = "builtin", Id = "mali-look", Name = "มะลิ", Profile = look };
        var files = p.ToFiles();
        var back = ModelPack.FromFiles(files);
        Assert.False(back.IsSprite);
        Assert.Equal(look.ToJson(), back.Profile!.ToJson());
        Assert.Throws<ArgumentException>(() => new CatWorld(1).Models.Add(back));
    }

    // ---------------------------------------------------------------- safety

    [Theory]
    [InlineData("../evil.png")]
    [InlineData("/abs.png")]
    [InlineData("a/b/c.png")]
    [InlineData("run.exe")]
    [InlineData("script.ps1")]
    [InlineData("c:evil.png")]
    [InlineData("bad name.png")]
    public void ZipRefusesUnsafeNamesAndTypes(string name)
    {
        var zip = Zip(("pack.json", MinimalPackJson()), ("idle.png", BlankCell()), (name, [1, 2, 3]));
        Assert.Throws<ModelPack.LoadException>(() => ModelPack.LoadZip(new MemoryStream(zip)));
    }

    [Fact]
    public void ZipSkipsJunkAndLooksInsideOneTopFolder()
    {
        var zip = Zip(("my-cat/pack.json", MinimalPackJson()), ("my-cat/idle.png", BlankCell()),
            ("__MACOSX/my-cat/._idle.png", [0]), ("my-cat/.DS_Store", [0]));
        var p = ModelPack.LoadZip(new MemoryStream(zip));
        Assert.Equal("tiny", p.Id);
        Assert.Single(p.Animations);
    }

    [Fact]
    public void ZipBombIsStoppedByRealByteCount()
    {
        var zip = Zip(("pack.json", MinimalPackJson()), ("idle.png", BlankCell()), ("big.txt", new byte[33 << 20]));
        Assert.True(zip.Length < 1 << 20);
        var e = Assert.Throws<ModelPack.LoadException>(() => ModelPack.LoadZip(new MemoryStream(zip)));
        Assert.Contains("32 MB", e.Message);
    }

    [Fact]
    public void BadPacksExplainWhatIsWrong()
    {
        Assert.Contains("pack.json", Assert.Throws<ModelPack.LoadException>(() => ModelPack.FromFiles(new Dictionary<string, byte[]>())).Message);
        var noIdle = new Dictionary<string, byte[]> { ["pack.json"] = Encoding.UTF8.GetBytes("{\"name\":\"x\",\"animations\":{}}") };
        Assert.Contains("idle", Assert.Throws<ModelPack.LoadException>(() => ModelPack.FromFiles(noIdle)).Message);
        var badCell = new Dictionary<string, byte[]> { ["pack.json"] = MinimalPackJson(",\"cell\":{\"w\":100,\"h\":80}"), ["idle.png"] = BlankCell() };
        Assert.Throws<ModelPack.LoadException>(() => ModelPack.FromFiles(badCell));
        var glb = new Dictionary<string, byte[]> { ["pack.json"] = MinimalPackJson(",\"kind\":\"model3d\"") };
        Assert.Contains("3D", Assert.Throws<ModelPack.LoadException>(() => ModelPack.FromFiles(glb)).Message);
        var notJson = new Dictionary<string, byte[]> { ["pack.json"] = "not json"u8.ToArray() };
        Assert.Throws<ModelPack.LoadException>(() => ModelPack.FromFiles(notJson));
    }

    [Fact]
    public void LenientPartsBecomeWarnings()
    {
        var files = new Dictionary<string, byte[]>
        {
            ["pack.json"] = Encoding.UTF8.GetBytes("""
                {"format":9,"id":"Bad ID!","name":"x","animations":{
                  "idle":{"sheet":"idle.png","frames":3,"fps":999},
                  "dance":{"sheet":"idle.png","frames":1},
                  "walk":{"sheet":"missing.png","frames":4}},
                 "recolor":{"#zzzzzz":"base","#ffffff":"nope","#000000":"outline"},
                 "sounds":{"meow":"meow.wav","bark":"x.wav"}}
                """),
            ["idle.png"] = new Bitmap32(96 * 2, 80).ToPng(),
            ["meow.wav"] = [1, 2, 3],
        };
        var p = ModelPack.FromFiles(files);
        Assert.Equal(2, p.Animations["idle"].Frames.Count); // only two cells fit
        Assert.Equal(60, p.Animations["idle"].Fps);
        Assert.Equal("bad-id", p.Id);
        Assert.Single(p.Recolor);
        Assert.Empty(p.Sounds);
        Assert.True(p.Warnings.Count >= 7, string.Join("\n", p.Warnings));
    }

    [Fact]
    public void FallbacksAlwaysEndAtIdle()
    {
        var p = ModelPack.FromFiles(new Dictionary<string, byte[]> { ["pack.json"] = MinimalPackJson(), ["idle.png"] = BlankCell() });
        foreach (var n in ModelPack.AnimationNames) Assert.Equal("idle", p.Resolve(n)!.Name);
        var moji = Moji();
        moji.Animations.Remove("run");
        moji.Animations.Remove("sleep");
        Assert.Equal("walk", moji.Resolve("run")!.Name);
        Assert.Equal("loaf", moji.Resolve("sleep")!.Name);
    }

    [Fact]
    public void FrameTimingFollowsFpsDurationsAndLoop()
    {
        var a = new SpriteAnimation { Name = "x", Frames = [new uint[1], new uint[1], new uint[1], new uint[1]], Fps = 4 };
        Assert.Equal(0, a.FrameAt(0));
        Assert.Equal(1, a.FrameAt(.3));
        Assert.Equal(1, a.FrameAt(1.3)); // looped
        a.Loop = false;
        Assert.Equal(3, a.FrameAt(9));
        a.Durations = [100, 100, 600, 200];
        Assert.Equal(2, a.FrameAt(.5));
        Assert.Equal(3, a.FrameAtPhase(.99));
        Assert.Equal(0, a.FrameAtPhase(1.0));
    }

    // ---------------------------------------------------------------- in the world

    [Fact]
    public void CatDrawsItsSpriteModelAndMirrorsIt()
    {
        var w = new CatWorld(3);
        var pack = Moji();
        w.Models.Add(pack);
        var prof = new CatProfile { Model = pack.Id };
        var cat = w.AddCat(prof);
        Assert.Same(pack, cat.Model);
        var f = cat.Render();
        Assert.Contains(f.Pixels, c => c >> 24 != 0);
        Assert.NotNull(cat.Box);
        var before = (uint[])f.Pixels.Clone();
        cat.Facing = -cat.Facing;
        Assert.NotEqual(before, cat.Render().Pixels);

        // Removing the model brings back the drawn cat.
        w.Models.Remove(pack.Id);
        Assert.Null(cat.Model);
        Assert.Contains(cat.Render().Pixels, c => c >> 24 != 0);
    }

    [Fact]
    public void SpriteFollowsProfileColours()
    {
        var w = new CatWorld(3);
        var pack = Moji();
        w.Models.Add(pack);
        var orange = Rgb.Parse("#f29a4a").Pack() & 0xFFFFFF;
        var blue = Rgb.Parse("#3d7bff").Pack() & 0xFFFFFF;
        var cat = w.AddCat(new CatProfile { Model = pack.Id });
        Assert.Contains(cat.Render().Pixels, c => (c & 0xFFFFFF) == orange);
        cat.Profile = new CatProfile { Model = pack.Id, Base = "#3d7bff" };
        var px = cat.Render().Pixels;
        Assert.DoesNotContain(px, c => c >> 24 != 0 && (c & 0xFFFFFF) == orange);
        Assert.Contains(px, c => (c & 0xFFFFFF) == blue);
    }

    [Fact]
    public void ProfileKeepsModelIdAndRejectsBadOnes()
    {
        Assert.Equal("moji-pixel", CatProfile.FromJson("{\"model\":\"moji-pixel\"}").Model);
        Assert.Equal("", CatProfile.FromJson("{\"model\":\"../x\"}").Model);
        Assert.Equal("", new CatProfile().Model);
        Assert.Contains("\"model\"", new CatProfile { Model = "a" }.ToJson());
    }

    [Fact]
    public void WalkFramesAdvanceWithDistanceNotTime()
    {
        var w = new CatWorld(5);
        var pack = Moji();
        w.Models.Add(pack);
        var cat = w.AddCat(new CatProfile { Model = pack.Id }, x: 200);
        w.SetCursor(1500, 900);
        w.Call();
        var seen = new HashSet<string>();
        var walkFrames = new HashSet<uint>();
        for (int i = 0; i < 300; i++)
        {
            w.Step(1 / 30.0);
            var (name, _, _) = w.AnimOf(cat);
            seen.Add(name);
            var px = cat.Render().Pixels;
            if (name is "walk" or "run") walkFrames.Add((uint)px.Aggregate(17, (h, c) => h * 31 + (int)c));
        }
        Assert.True(seen.Contains("walk") || seen.Contains("run"), string.Join(",", seen));
        Assert.True(walkFrames.Count >= 4, $"walk frames seen: {walkFrames.Count}");
        Assert.True(cat.Odo > 0);
    }

    // ---------------------------------------------------------------- AI import

    /// <summary>Pretends to be an image AI: stretches the guide to another size, adds noise to the magenta and blurs edges.</summary>
    static byte[] FakeAiRedraw(Bitmap32 guide, int w, int h, int seed)
    {
        var rng = new Random(seed);
        var o = new Bitmap32(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                uint c = guide[x * guide.Width / w, y * guide.Height / h];
                var (r, g, b, _) = PngReader.Unpack(c);
                int n() => rng.Next(-12, 13);
                if (r > 240 && g < 15 && b > 240) { r = 245 + n() / 3; g = 8 + Math.Abs(n()); b = 240 + n() / 3; }
                o[x, y] = PngReader.Pack(Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255), 255);
            }
        return o.ToPng();
    }

    [Fact]
    public void AiImportRebuildsFramesFromAStretchedNoisyGuide()
    {
        var moji = new CatProfile();
        var sheets = new Dictionary<string, byte[]>
        {
            ["1-move"] = FakeAiRedraw(ModelTools.GuideSheet(moji, "1-move"), 1344, 1100, 1),
            ["2-rest"] = FakeAiRedraw(ModelTools.GuideSheet(moji, "2-rest"), 1024, 1024, 2),
        };
        var (pack, rep) = ModelTools.ImportGuideSheets(sheets, moji, "moji-ai", "โมจิ AI");
        Assert.Equal(8, rep.Frames["walk"]);
        Assert.Equal(4, rep.Frames["run"]);
        Assert.Equal(4, rep.Frames["idle"]);
        Assert.Equal(4, rep.Frames["sleep"]);
        Assert.DoesNotContain(rep.Notes, n => n.Contains("could not find every grid line"));
        Assert.True(rep.Palette.Count <= 32);

        // Each frame should overlap the built-in frame it was drawn from.
        foreach (var name in new[] { "walk", "idle", "sit", "sleep" })
        {
            var a = BuiltinAnimations.Get(name);
            for (int i = 0; i < a.Frames; i++)
            {
                var refF = BuiltinAnimations.Render(moji.Sanitized(), a, i, 1);
                var got = pack.Animations[name].Frames[i];
                int both = 0, any = 0;
                for (int k = 0; k < got.Length; k++)
                {
                    bool g = got[k] >> 24 != 0, r = refF[k] >> 24 != 0;
                    if (g && r) both++;
                    if (g || r) any++;
                }
                Assert.True(both / (double)any > .8, $"{name} {i}: overlap {both / (double)any:0.00}");
                Assert.DoesNotContain(got, c => c >> 24 != 0 && (c & 0xFFFFFF) is var rgb && (rgb >> 16) > 200 && ((rgb >> 8) & 255) < 60 && (rgb & 255) > 200);
            }
        }
        // The result is a normal pack: it saves, loads and runs.
        var back = ModelPack.FromFiles(pack.ToFiles());
        Assert.DoesNotContain(back.Warnings, x => !x.StartsWith("Missing poses"));
    }

    [Fact]
    public void AiImportKeepsPinkThatIsNotBackground()
    {
        var mali = CatProfile.DefaultMali();
        mali.Style = "pixel";
        var (pack, _) = ModelTools.ImportGuideSheets(
            new Dictionary<string, byte[]> { ["2-rest"] = FakeAiRedraw(ModelTools.GuideSheet(mali, "2-rest"), 1200, 1000, 3) }, mali, "mali-ai", "มะลิ AI");
        // The flower on Mali's ear is pink (#ff5fa2): it must survive the background removal.
        var frames = pack.Animations["sit"].Frames;
        Assert.Contains(frames.SelectMany(f => f), c => c >> 24 != 0 && (c >> 16 & 255) > 230 && (c >> 8 & 255) is > 110 and < 190 && (c & 255) is > 150 and < 230);
        Assert.True(pack.Animations.ContainsKey("idle")); // borrowed so the pack is usable
    }

    [Fact]
    public void AiImportWithNoCatSaysSo()
    {
        var empty = new Bitmap32(800, 600);
        Array.Fill(empty.Pixels, 0xFFFF00FFu);
        Assert.Throws<ModelPack.LoadException>(() =>
            ModelTools.ImportGuideSheets(new Dictionary<string, byte[]> { ["1-move"] = empty.ToPng() }, new CatProfile(), "x", "x"));
    }

    /// <summary>
    /// Pretends to be ChatGPT: square cells, the cat drawn <paramref name="grow"/> times bigger (in its own pixels)
    /// with each of its pixels <paramref name="pitch"/> image pixels wide, a little off-centre.
    /// </summary>
    static byte[] FakeSquareRedraw(CatProfile prof, string sheet, double grow, int pitch, int cell)
    {
        var rows = BuiltinAnimations.Sheets.First(x => x.File == sheet).Rows;
        int gap = 4, w = gap + 4 * (cell + gap), h = gap + rows.Length * (cell + gap);
        var o = new Bitmap32(w, h);
        Array.Fill(o.Pixels, 0xFF2A2A33u);
        var p = prof.Sanitized(); p.Style = "pixel";
        for (int r = 0; r < rows.Length; r++)
        {
            var (a, start) = BuiltinAnimations.ParseRow(rows[r]);
            for (int c = 0; c < 4; c++)
            {
                int cx = gap + c * (cell + gap), cy = gap + r * (cell + gap);
                for (int y = 0; y < cell; y++) for (int x = 0; x < cell; x++) o[cx + x, cy + y] = 0xFFFF00FFu;
                int i = start + c;
                if (i >= a.Frames) continue;
                var f = BuiltinAnimations.Render(p, a, i, 1);
                int ox = cx + cell / 2 - (int)(48 * grow * pitch) + 3 * c, oy = cy + cell - 20 - (int)(62 * grow * pitch);
                for (int y = 0; y < (int)(80 * grow) * pitch; y++)
                    for (int x = 0; x < (int)(96 * grow) * pitch; x++)
                    {
                        int ax = (int)(x / pitch / grow), ay = (int)(y / pitch / grow);
                        uint v = f[ay * 96 + ax];
                        int tx = ox + x, ty = oy + y;
                        if (v >> 24 == 0 || tx < cx || ty < cy || tx >= cx + cell || ty >= cy + cell) continue;
                        o[tx, ty] = v;
                    }
            }
        }
        return o.ToPng();
    }

    [Fact]
    public void AiImportKeepsProportionsInSquareCellsAndKeepsScreenSize()
    {
        var moji = new CatProfile();
        var (pack, rep) = ModelTools.ImportGuideSheets(
            new Dictionary<string, byte[]> { ["1-move"] = FakeSquareRedraw(moji, "1-move", 1.5, 4, 300) }, moji, "sq", "sq");
        Assert.InRange(rep.SizeRatio, 1.35, 1.65);
        Assert.Equal(2, pack.PixelSize);              // 1.5× bigger cat drawn with 2-DIP pixels ≈ the old 3-DIP size
        Assert.Contains(rep.Notes, n => n.Contains("one AI pixel one cat pixel"));
        Assert.Equal(Math.Round(10 * rep.SizeRatio, 1), pack.Animations["walk"].Stride);

        static (int W, int H, int Bottom) Box(uint[] f)
        {
            int x0 = 96, y0 = 80, x1 = -1, y1 = -1;
            for (int y = 0; y < 80; y++) for (int x = 0; x < 96; x++)
                if (f[y * 96 + x] >> 24 != 0) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            return (x1 - x0 + 1, y1 - y0 + 1, y1);
        }
        var refIdle = Box(BuiltinAnimations.Render(moji.Sanitized(), BuiltinAnimations.Get("idle"), 0, 1));
        var got = Box(pack.Animations["idle"].Frames[0]);
        double aspectRef = refIdle.W / (double)refIdle.H, aspectGot = got.W / (double)got.H;
        Assert.InRange(aspectGot / aspectRef, .88, 1.12);  // not squashed by the square cells
        Assert.Equal(refIdle.Bottom, got.Bottom);           // feet on the ground line
    }

    [Fact]
    public void SheetsDrawnWithDifferentPixelSizesComeOutTheSameSize()
    {
        // ChatGPT's real sheets: same cat size (6.23 and 6.44 image px per built-in pixel), pixels 4 and 3 wide.
        var (c, key) = ModelTools.MatchSheets([(4.0, 6.23), (3.0, 6.44)]);
        Assert.Equal(0, key);
        Assert.Equal((4.0, false), (c[0].P!.Value, c[0].Matched));
        Assert.True(c[1].Matched);
        Assert.InRange(c[1].P!.Value, 4.1, 4.2);                  // shrunk more, to the first sheet's cat size

        // Within 6% of the same size: each sheet keeps its own pixels.
        (c, _) = ModelTools.MatchSheets([(4.0, 6.0), (3.0, 4.6)]);
        Assert.False(c[0].Matched || c[1].Matched);
        Assert.Equal(3.0, c[1].P);

        // The first measured sheet sets the size, even when a later one has coarser pixels; a sheet with no clear
        // pixels is sized to match.
        (c, key) = ModelTools.MatchSheets([(null, 7.0), (3.0, 6.44), (null, 9.0), (4.0, 6.23)]);
        Assert.Equal(1, key);
        Assert.False(c[1].Matched);
        Assert.True(c[0].Matched && c[2].Matched && c[3].Matched);
        Assert.InRange(c[0].P!.Value, 3.2, 3.3);
        Assert.InRange(c[2].P!.Value, 4.15, 4.25);
        Assert.InRange(c[3].P!.Value, 2.85, 2.95);

        // One sheet, or nothing measured: unchanged.
        Assert.Equal((3.0, false), ModelTools.MatchSheets([(3.0, 6.44)]).Choice[0] is var o ? (o.P!.Value, o.Matched) : default);
        Assert.Equal(-1, ModelTools.MatchSheets([(null, null), (null, 5.0)]).KeyIndex);
        Assert.Null(ModelTools.MatchSheets([(null, null), (null, 5.0)]).Choice[1].P);
    }

    [Fact]
    public void AiImportGivesEverySheetTheFirstSheetsCatSize()
    {
        // Sheet 2 drawn smaller with 3-px pixels; its outline comes out two pixels thick, so its pixel size reads as 6.
        // Shrinking it by 6 would make the sitting cat half the size of the walking one.
        var moji = new CatProfile();
        var (pack, rep) = ModelTools.ImportGuideSheets(new Dictionary<string, byte[]>
        {
            ["1-move"] = FakeSquareRedraw(moji, "1-move", 1.5, 4, 300),
            ["2-rest"] = FakeSquareRedraw(moji, "2-rest", 1.5, 3, 300),
        }, moji, "two", "two");
        Assert.Contains(rep.Notes, n => n.StartsWith("Sheet 1-move (Moving)") && n.Contains("one AI pixel one cat pixel"));
        Assert.InRange(rep.SizeRatio, 1.35, 1.65);
        static double Size(uint[] f) => Math.Sqrt(f.Count(v => v >> 24 != 0));
        var p = moji.Sanitized(); p.Style = "pixel";
        double walk = Size(pack.Animations["walk"].Frames[0]) / Size(BuiltinAnimations.Render(p, BuiltinAnimations.Get("walk"), 0, 1));
        double sit = Size(pack.Animations["sit"].Frames[0]) / Size(BuiltinAnimations.Render(p, BuiltinAnimations.Get("sit"), 0, 1));
        Assert.InRange(sit / walk, .92, 1.08);
    }

    [Fact]
    public void GridFindsARowWhoseCatsFillMostOfTheCell()
    {
        // Gemini's sheet 4: crouching cats cover most of row 1, leaving only 14% magenta on those lines.
        // At the first threshold the row splits in two (151 + 59 px); the importer used to keep only the top part.
        static double[] Lines(params (int Len, double Share)[] parts) => parts.SelectMany(p => Enumerable.Repeat(p.Share, p.Len)).ToArray();
        var f = Lines((4, 0), (151, .98), (60, .14), (2, .98), (4, 0), (212, .98), (4, 0), (212, .98), (4, 0), (212, .98), (4, 0));
        var runs = ModelTools.Runs(f, 4);
        Assert.NotNull(runs);
        Assert.Equal((4, 217), runs[0]);
        Assert.Equal(4, runs.Length);

        // Three cells when four are expected, or one cell far bigger than the rest: not a grid.
        Assert.Null(ModelTools.Runs(Lines((4, 0), (212, .98), (4, 0), (212, .98), (4, 0), (212, .98), (4, 0)), 4));
        Assert.Null(ModelTools.Runs(Lines((4, 0), (100, .98), (4, 0), (212, .98), (4, 0), (212, .98), (4, 0), (212, .98), (4, 0)), 4));
    }

    [Fact]
    public void SamplePacksInTheRepoLoadCleanly()
    {
        // The sample packs in design/cat/packs ship with Aura Desk; moji-ai becomes the default once it can sit and sleep.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "design", "cat", "packs"))) dir = dir.Parent;
        if (dir is null) return;   // engine copied without the repo (e.g. inside Aura Desk)
        var files = Directory.GetFiles(Path.Combine(dir.FullName, "design", "cat", "packs"), "*.auracat");
        Assert.NotEmpty(files);
        foreach (var f in files)
        {
            var pack = ModelPack.LoadZip(f);
            Assert.True(pack.Warnings.Count == 0, $"{Path.GetFileName(f)}: {string.Join(" / ", pack.Warnings)}");
            Assert.Equal(Path.GetFileNameWithoutExtension(f), pack.Id);
            if (pack.Kind == "sprite") Assert.Contains("idle", pack.Animations.Keys);
        }
        var ai = ModelPack.LoadZip(files.Single(f => Path.GetFileName(f) == "moji-ai.auracat"));
        Assert.Contains("sit", ai.Animations.Keys);
        Assert.Contains("sleep", ai.Animations.Keys);
    }

    [Fact]
    public void PixelSizeIsSavedAndSetsTheOnScreenSize()
    {
        var pack = Moji();
        pack.PixelSize = 2;
        var back = ModelPack.FromFiles(pack.ToFiles());
        Assert.Equal(2, back.PixelSize);
        var w = new CatWorld(1);
        w.Models.Add(back);
        var cat = w.AddCat(new CatProfile { Model = back.Id });
        Assert.Equal(96 * 2, cat.Render(1).Width);
        Assert.Equal(96 * 3, cat.Render(1.5).Width);
        Assert.Equal(3, cat.K);                            // but it moves like a cat of its on-screen size
        cat.Profile = new CatProfile();
        Assert.Equal(96 * 3, cat.Render(1).Width);         // the built-in cat keeps its own size
        Assert.Equal(3, cat.K);
    }
}
